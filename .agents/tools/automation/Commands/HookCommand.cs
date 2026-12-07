using System.Text.Json;
using Automation.Context;
using Automation.Lint;
using Automation.Rules;

namespace Automation.Commands;

public enum HookHost
{
    Claude,
    Codex,
    Antigravity,
}

/// <summary>
/// 各ホストからの Hook 呼び出しを 1 回のプロセス起動で処理する司令塔。
/// stdin のイベント種別に応じて SessionStart（コンテキスト出力＋状態リセット）や
/// Tool 系イベント（パス別ルール照合・単一ファイル軽量 Lint・再ビルド案内）を振り分ける。
/// </summary>
public static class HookCommand
{
    private static readonly string[] ClaudeCodexPathKeys =
    {
        "file_path", "path", "notebook_path",
    };

    private static readonly string[] ClaudeCodexCommandKeys =
    {
        "command", "cmd", "patch", "input",
    };

    private static readonly string[] AntigravityPathKeys =
    {
        "Path", "TargetFile", "AbsolutePath", "SearchPath", "DirectoryPath", "path", "file_path",
    };

    private static readonly string[] AntigravityCommandKeys =
    {
        "CommandLine", "command",
    };

    /// <summary>
    /// 異常入力・内部エラー時もホストの作業を止めないよう終了コード 0 で警告のみ標準エラーへ出す。
    /// ただし SessionStart で project-context.md が読めない場合は非 0 で失敗を通知する。
    /// </summary>
    public static int Run(
        string repoRoot,
        string[] args,
        TextReader stdin,
        TextWriter stdout,
        TextWriter stderr)
    {
        if (string.IsNullOrWhiteSpace(repoRoot))
        {
            stderr.WriteLine("[hook] warn: repoRoot が空です");
            return Program.ExitSuccess;
        }

        if (!TryParseHost(args, out HookHost host))
        {
            stderr.WriteLine("[hook] error: --host <claude|codex|antigravity> を指定してください");
            return Program.ExitFailure;
        }

        try
        {
            string inputText = stdin.ReadToEnd();
            if (string.IsNullOrWhiteSpace(inputText))
            {
                return WriteEmptyIfAntigravity(host, stdout);
            }

            using JsonDocument document = JsonDocument.Parse(inputText);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                stderr.WriteLine("[hook] warn: hook 入力は JSON object で指定する");
                return WriteEmptyIfAntigravity(host, stdout);
            }

            return DispatchEvent(
                repoRoot: repoRoot,
                host: host,
                root: document.RootElement,
                stdout: stdout,
                stderr: stderr);
        }
        catch (Exception ex)
        {
            stderr.WriteLine($"[hook] warn: {FlattenMessage(ex.Message)}");
            return WriteEmptyIfAntigravity(host, stdout);
        }
    }

    public static bool TryParseHost(string[] args, out HookHost host)
    {
        host = default;

        for (int i = 0; i < args.Length - 1; i++)
        {
            if (!string.Equals(args[i], "--host", StringComparison.Ordinal))
            {
                continue;
            }

            switch (args[i + 1].ToLowerInvariant())
            {
                case "claude":
                    host = HookHost.Claude;
                    return true;

                case "codex":
                    host = HookHost.Codex;
                    return true;

                case "antigravity":
                    host = HookHost.Antigravity;
                    return true;

                default:
                    return false;
            }
        }

        return false;
    }

    private static int DispatchEvent(
        string repoRoot,
        HookHost host,
        JsonElement root,
        TextWriter stdout,
        TextWriter stderr)
    {
        string eventProperty = host == HookHost.Antigravity ? "hookEventName" : "hook_event_name";
        string? eventName = TryGetNonEmptyString(root, eventProperty);

        if (string.IsNullOrEmpty(eventName))
        {
            return WriteEmptyIfAntigravity(host, stdout);
        }

        switch (eventName)
        {
            case "SessionStart":
                return HandleSessionStart(
                    repoRoot: repoRoot,
                    host: host,
                    root: root,
                    stdout: stdout,
                    stderr: stderr);

            case "PreToolUse":
            case "PostToolUse":
                return HandleToolEvent(
                    repoRoot: repoRoot,
                    host: host,
                    eventName: eventName,
                    root: root,
                    stdout: stdout,
                    stderr: stderr);

            case "PreInvocation":
                if (host == HookHost.Antigravity)
                {
                    return HandlePreInvocation(
                        repoRoot: repoRoot,
                        root: root,
                        stdout: stdout,
                        stderr: stderr);
                }

                return Program.ExitSuccess;

            default:
                return WriteEmptyIfAntigravity(host, stdout);
        }
    }

    private static int HandleSessionStart(
        string repoRoot,
        HookHost host,
        JsonElement root,
        TextWriter stdout,
        TextWriter stderr)
    {
        if (!ContextReader.TryRead(repoRoot, out string content, out string errorMessage))
        {
            stderr.WriteLine($"[hook] error: {errorMessage}");
            return Program.ExitFailure;
        }

        try
        {
            ResetSessionStateIfNeeded(host, root, stderr);
        }
        catch (Exception ex)
        {
            stderr.WriteLine($"[hook] warn: セッション状態のリセットに失敗: {FlattenMessage(ex.Message)}");
        }

        if (host == HookHost.Antigravity)
        {
            WriteAntigravityInjectSteps(stdout, content);
            return Program.ExitSuccess;
        }

        stdout.Write(content);
        if (!content.EndsWith('\n'))
        {
            stdout.WriteLine();
        }

        return Program.ExitSuccess;
    }

    private static void ResetSessionStateIfNeeded(HookHost host, JsonElement root, TextWriter stderr)
    {
        string? source = TryGetNonEmptyString(root, "source");
        if (string.Equals(source, "resume", StringComparison.Ordinal))
        {
            return;
        }

        bool isAntigravity = host == HookHost.Antigravity;
        string idProperty = isAntigravity ? "conversationId" : "session_id";
        string? rawId = TryGetNonEmptyString(root, idProperty);

        if (string.IsNullOrEmpty(rawId))
        {
            stderr.WriteLine($"[hook] warn: {idProperty} が無い");
            return;
        }

        string sessionKey = isAntigravity ? "agy--" + rawId : rawId;
        bool includeSubagents = !isAntigravity;

        HookStateStore store = new HookStateStore();
        store.WithLock(() =>
        {
            store.CleanupExpired(TimeSpan.FromDays(RuleConstants.MaxStateAgeDays));
            store.Reset(sessionKey, includeSubagents);
        });
    }

    private static int HandleToolEvent(
        string repoRoot,
        HookHost host,
        string eventName,
        JsonElement root,
        TextWriter stdout,
        TextWriter stderr)
    {
        if (host == HookHost.Antigravity)
        {
            return HandleAntigravityToolEvent(
                repoRoot: repoRoot,
                eventName: eventName,
                root: root,
                stdout: stdout,
                stderr: stderr);
        }

        return HandleClaudeOrCodexToolEvent(
            repoRoot: repoRoot,
            eventName: eventName,
            root: root,
            stdout: stdout,
            stderr: stderr);
    }

    private static int HandleClaudeOrCodexToolEvent(
        string repoRoot,
        string eventName,
        JsonElement root,
        TextWriter stdout,
        TextWriter stderr)
    {
        ExtractClaudeCodexCandidates(
            repoRoot: repoRoot,
            root: root,
            paths: out List<string> paths,
            originalPaths: out List<string> originalPaths,
            commands: out List<string> commands,
            isEditTool: out bool isEditTool);

        if (paths.Count == 0 && commands.Count == 0)
        {
            return Program.ExitSuccess;
        }

        string? sessionId = TryGetNonEmptyString(root, "session_id");
        if (string.IsNullOrEmpty(sessionId))
        {
            stderr.WriteLine("[hook] warn: session_id が無い");
            return Program.ExitSuccess;
        }

        string? agentId = TryGetNonEmptyString(root, "agent_id");
        string contextKey = string.IsNullOrEmpty(agentId)
            ? sessionId
            : sessionId + "--" + agentId;

        IReadOnlyList<PathRuleEntry> matches = PathRuleMatcher.Match(
            repoRoot: repoRoot,
            relativePaths: paths,
            normalizedCommands: commands,
            stderr: stderr);

        bool isPostToolUse = string.Equals(eventName, "PostToolUse", StringComparison.Ordinal);
        List<string> extraMessages = CollectEditAndFreshnessMessages(
            repoRoot: repoRoot,
            relativePaths: originalPaths,
            isEditTool: isEditTool,
            isPostToolUse: isPostToolUse,
            stderr: stderr);

        HookStateStore store = new HookStateStore();
        List<string> outputSections = store.WithLock(() =>
        {
            store.CleanupExpired(TimeSpan.FromDays(RuleConstants.MaxStateAgeDays));
            HookState state = store.Load(contextKey);

            List<string> sections = new List<string>();
            HashSet<string> updatedInjected = new HashSet<string>(state.InjectedRuleKeys, StringComparer.Ordinal);
            bool stateChanged = false;

            foreach (PathRuleEntry entry in matches)
            {
                if (updatedInjected.Add(entry.NormalizedKey))
                {
                    sections.Add(entry.Body);
                    stateChanged = true;
                }
            }

            if (stateChanged)
            {
                HookState nextState = new HookState(
                    InjectedRuleKeys: updatedInjected,
                    PendingRuleKeys: state.PendingRuleKeys,
                    PendingMessages: state.PendingMessages);
                store.Save(contextKey, nextState);
            }

            sections.AddRange(extraMessages);
            return sections;
        });

        if (outputSections.Count == 0)
        {
            return Program.ExitSuccess;
        }

        string additionalContext = string.Join("\n\n", outputSections);
        string payload = JsonSerializer.Serialize(new
        {
            hookSpecificOutput = new
            {
                hookEventName = eventName,
                additionalContext,
            },
        });

        stdout.WriteLine(payload);
        return Program.ExitSuccess;
    }

    private static int HandleAntigravityToolEvent(
        string repoRoot,
        string eventName,
        JsonElement root,
        TextWriter stdout,
        TextWriter stderr)
    {
        string? conversationId = TryGetNonEmptyString(root, "conversationId");
        if (string.IsNullOrEmpty(conversationId))
        {
            stderr.WriteLine("[hook] warn: conversationId が無い");
            return WriteAntigravityEmpty(stdout);
        }

        ExtractAntigravityCandidates(
            repoRoot: repoRoot,
            root: root,
            paths: out List<string> paths,
            originalPaths: out List<string> originalPaths,
            commands: out List<string> commands,
            isEditTool: out bool isEditTool);

        if (paths.Count == 0 && commands.Count == 0)
        {
            return WriteAntigravityEmpty(stdout);
        }

        IReadOnlyList<PathRuleEntry> matches = PathRuleMatcher.Match(
            repoRoot: repoRoot,
            relativePaths: paths,
            normalizedCommands: commands,
            stderr: stderr);

        bool isPostToolUse = string.Equals(eventName, "PostToolUse", StringComparison.Ordinal);
        bool hasToolError = isPostToolUse && HasNonEmptyError(root);
        List<string> extraMessages = CollectEditAndFreshnessMessages(
            repoRoot: repoRoot,
            relativePaths: originalPaths,
            isEditTool: isEditTool && !hasToolError,
            isPostToolUse: isPostToolUse,
            stderr: stderr);

        string contextKey = "agy--" + conversationId;
        HookStateStore store = new HookStateStore();

        store.WithLock(() =>
        {
            store.CleanupExpired(TimeSpan.FromDays(RuleConstants.MaxStateAgeDays));
            HookState state = store.Load(contextKey);

            List<string> nextPendingKeys = new List<string>(state.PendingRuleKeys);
            bool changed = false;

            foreach (PathRuleEntry entry in matches)
            {
                if (!state.InjectedRuleKeys.Contains(entry.NormalizedKey)
                    && !nextPendingKeys.Contains(entry.NormalizedKey))
                {
                    nextPendingKeys.Add(entry.NormalizedKey);
                    changed = true;
                }
            }

            List<string> nextPendingMessages = new List<string>(state.PendingMessages);
            foreach (string message in extraMessages)
            {
                if (!nextPendingMessages.Contains(message))
                {
                    nextPendingMessages.Add(message);
                    changed = true;
                }
            }

            if (changed)
            {
                HookState nextState = new HookState(
                    InjectedRuleKeys: state.InjectedRuleKeys,
                    PendingRuleKeys: nextPendingKeys,
                    PendingMessages: nextPendingMessages);
                store.Save(contextKey, nextState);
            }
        });

        return WriteAntigravityEmpty(stdout);
    }

    private static int HandlePreInvocation(
        string repoRoot,
        JsonElement root,
        TextWriter stdout,
        TextWriter stderr)
    {
        string? conversationId = TryGetNonEmptyString(root, "conversationId");
        if (string.IsNullOrEmpty(conversationId))
        {
            stderr.WriteLine("[hook] warn: conversationId が無い");
            return WriteAntigravityEmpty(stdout);
        }

        string contextKey = "agy--" + conversationId;
        HookStateStore store = new HookStateStore();

        List<string> messages = store.WithLock(() =>
        {
            store.CleanupExpired(TimeSpan.FromDays(RuleConstants.MaxStateAgeDays));
            HookState state = store.Load(contextKey);

            if (state.PendingRuleKeys.Count == 0 && state.PendingMessages.Count == 0)
            {
                return new List<string>();
            }

            IReadOnlyList<PathRuleEntry> validRules = PathRuleMatcher.LoadValidRules(repoRoot, stderr);
            Dictionary<string, string> ruleBodies = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (PathRuleEntry rule in validRules)
            {
                ruleBodies[rule.NormalizedKey] = rule.Body;
            }

            List<string> result = new List<string>();
            HashSet<string> nextInjected = new HashSet<string>(state.InjectedRuleKeys, StringComparer.Ordinal);

            foreach (string pendingKey in state.PendingRuleKeys)
            {
                if (ruleBodies.TryGetValue(pendingKey, out string? body) && nextInjected.Add(pendingKey))
                {
                    result.Add(body);
                }
            }

            result.AddRange(state.PendingMessages);

            HookState clearedState = new HookState(
                InjectedRuleKeys: nextInjected,
                PendingRuleKeys: Array.Empty<string>(),
                PendingMessages: Array.Empty<string>());
            store.Save(contextKey, clearedState);

            return result;
        });

        if (messages.Count == 0)
        {
            return WriteAntigravityEmpty(stdout);
        }

        WriteAntigravityInjectSteps(stdout: stdout, message: string.Join("\n\n", messages));
        return Program.ExitSuccess;
    }

    private static List<string> CollectEditAndFreshnessMessages(
        string repoRoot,
        IReadOnlyList<string> relativePaths,
        bool isEditTool,
        bool isPostToolUse,
        TextWriter stderr)
    {
        List<string> messages = new List<string>();

        if (isPostToolUse && isEditTool && relativePaths.Count > 0)
        {
            IReadOnlyList<LintViolation> violations = LintRunner.RunQuick(
                repoRoot: repoRoot,
                relativePaths: relativePaths,
                stderr: stderr);
            if (violations.Count > 0)
            {
                List<string> lines = new List<string>(violations.Count);
                foreach (LintViolation violation in violations)
                {
                    lines.Add(violation.FormatLine());
                }

                messages.Add("[lint] 編集ファイルの軽量検査で指摘があります:\n" + string.Join('\n', lines));
            }
        }

        string? staleNotice = BuildFreshnessChecker.BuildRebuildNoticeIfStale(repoRoot);
        if (!string.IsNullOrEmpty(staleNotice))
        {
            messages.Add(staleNotice);
        }
        else if (isPostToolUse && isEditTool && BuildFreshnessChecker.ContainsToolsSource(relativePaths))
        {
            messages.Add($"[automation] .agents/tools/automation/ が編集されたため、再ビルドしてください: {BuildFreshnessChecker.RebuildCommand}");
        }

        return messages;
    }

    private static void ExtractClaudeCodexCandidates(
        string repoRoot,
        JsonElement root,
        out List<string> paths,
        out List<string> originalPaths,
        out List<string> commands,
        out bool isEditTool)
    {
        paths = new List<string>();
        originalPaths = new List<string>();
        commands = new List<string>();
        isEditTool = false;

        string rawToolName = TryGetNonEmptyString(root, "tool_name") ?? string.Empty;
        int dotIndex = rawToolName.LastIndexOf('.');
        string toolName = dotIndex >= 0 ? rawToolName.Substring(dotIndex + 1) : rawToolName;

        bool isPathTool = RuleConstants.ClaudeCodexPathTools.Contains(toolName);
        bool isCommandTool = RuleConstants.ClaudeCodexCommandTools.Contains(toolName);
        bool isApplyPatch = string.Equals(toolName, "apply_patch", StringComparison.Ordinal);
        isEditTool = RuleConstants.ClaudeCodexEditTools.Contains(toolName);

        if (!isPathTool && !isCommandTool)
        {
            return;
        }

        if (!root.TryGetProperty("tool_input", out JsonElement toolInput))
        {
            return;
        }

        string cwd = TryGetNonEmptyString(root, "cwd") ?? repoRoot;

        if (isApplyPatch && toolInput.ValueKind == JsonValueKind.String)
        {
            string? patchText = toolInput.GetString();
            if (!string.IsNullOrEmpty(patchText))
            {
                commands.Add(NormalizeCommandText(patchText));
                ExtractApplyPatchPaths(
                    patchText: patchText,
                    cwd: cwd,
                    repoRoot: repoRoot,
                    paths: paths,
                    originalPaths: originalPaths);
            }

            return;
        }

        if (toolInput.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("tool_input は object で指定する");
        }

        foreach (string key in ClaudeCodexPathKeys)
        {
            string? value = TryGetNonEmptyString(toolInput, key);
            if (!string.IsNullOrEmpty(value))
            {
                AddNormalizedPathPair(
                    value: value,
                    cwd: cwd,
                    repoRoot: repoRoot,
                    paths: paths,
                    originalPaths: originalPaths);
            }
        }

        if (isCommandTool)
        {
            foreach (string key in ClaudeCodexCommandKeys)
            {
                if (!toolInput.TryGetProperty(key, out JsonElement commandElement))
                {
                    continue;
                }

                string? commandText = ExtractCommandText(commandElement);
                if (!string.IsNullOrEmpty(commandText))
                {
                    commands.Add(NormalizeCommandText(commandText));
                    if (isApplyPatch)
                    {
                        ExtractApplyPatchPaths(
                            patchText: commandText,
                            cwd: cwd,
                            repoRoot: repoRoot,
                            paths: paths,
                            originalPaths: originalPaths);
                    }
                }
            }

            if (commands.Count > 0)
            {
                commands.Add(PathRuleMatcher.NormalizeRelativePath(value: ".", cwd: cwd, repoRoot: repoRoot));
            }
        }
    }

    private static void ExtractAntigravityCandidates(
        string repoRoot,
        JsonElement root,
        out List<string> paths,
        out List<string> originalPaths,
        out List<string> commands,
        out bool isEditTool)
    {
        paths = new List<string>();
        originalPaths = new List<string>();
        commands = new List<string>();
        isEditTool = false;

        if (!root.TryGetProperty("toolCall", out JsonElement toolCall)
            || toolCall.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        string toolName = TryGetNonEmptyString(toolCall, "name") ?? string.Empty;
        bool isPathTool = RuleConstants.AntigravityPathTools.Contains(toolName);
        bool isCommandTool = RuleConstants.AntigravityCommandTools.Contains(toolName);
        isEditTool = RuleConstants.AntigravityEditTools.Contains(toolName);

        if (!isPathTool && !isCommandTool)
        {
            return;
        }

        if (!toolCall.TryGetProperty("args", out JsonElement args)
            || args.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        string cwd = TryGetNonEmptyString(root, "cwd") ?? repoRoot;

        foreach (string key in AntigravityPathKeys)
        {
            string? value = TryGetNonEmptyString(args, key);
            if (!string.IsNullOrEmpty(value))
            {
                AddNormalizedPathPair(
                    value: value,
                    cwd: cwd,
                    repoRoot: repoRoot,
                    paths: paths,
                    originalPaths: originalPaths);
            }
        }

        if (isCommandTool)
        {
            foreach (string key in AntigravityCommandKeys)
            {
                string? commandText = TryGetNonEmptyString(args, key);
                if (!string.IsNullOrEmpty(commandText))
                {
                    commands.Add(NormalizeCommandText(commandText));
                }
            }

            if (commands.Count > 0)
            {
                commands.Add(PathRuleMatcher.NormalizeRelativePath(value: ".", cwd: cwd, repoRoot: repoRoot));
            }
        }
    }

    private static void AddNormalizedPathPair(
        string value,
        string cwd,
        string repoRoot,
        List<string> paths,
        List<string> originalPaths)
    {
        paths.Add(PathRuleMatcher.NormalizeRelativePath(value: value, cwd: cwd, repoRoot: repoRoot));
        originalPaths.Add(PathRuleMatcher.NormalizeRelativePathPreservingCase(value: value, cwd: cwd, repoRoot: repoRoot));
    }

    private static void ExtractApplyPatchPaths(
        string patchText,
        string cwd,
        string repoRoot,
        List<string> paths,
        List<string> originalPaths)
    {
        string[] prefixes =
        {
            "*** Update File:",
            "*** Add File:",
            "*** Move to:",
        };

        string[] lines = patchText.Split('\n');
        foreach (string rawLine in lines)
        {
            string line = rawLine.TrimEnd('\r');
            foreach (string prefix in prefixes)
            {
                if (!line.StartsWith(prefix, StringComparison.Ordinal))
                {
                    continue;
                }

                string targetPath = line.Substring(prefix.Length).Trim();
                if (!string.IsNullOrEmpty(targetPath))
                {
                    AddNormalizedPathPair(
                        value: targetPath,
                        cwd: cwd,
                        repoRoot: repoRoot,
                        paths: paths,
                        originalPaths: originalPaths);
                }

                break;
            }
        }
    }

    private static bool HasNonEmptyError(JsonElement root)
    {
        if (!root.TryGetProperty("error", out JsonElement errorElement))
        {
            return false;
        }

        switch (errorElement.ValueKind)
        {
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
            case JsonValueKind.False:
                return false;

            case JsonValueKind.String:
                return !string.IsNullOrWhiteSpace(errorElement.GetString());

            case JsonValueKind.Array:
                return errorElement.GetArrayLength() > 0;

            case JsonValueKind.Object:
                return errorElement.EnumerateObject().MoveNext();

            default:
                return true;
        }
    }

    private static string? ExtractCommandText(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.String)
        {
            return element.GetString();
        }

        if (element.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        List<string> parts = new List<string>();
        foreach (JsonElement item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            string? text = item.GetString();
            if (text is not null)
            {
                parts.Add(text);
            }
        }

        return string.Join(' ', parts);
    }

    private static string NormalizeCommandText(string value)
    {
        return value.Replace('\\', '/').ToLowerInvariant();
    }

    private static string? TryGetNonEmptyString(JsonElement obj, string propertyName)
    {
        if (!obj.TryGetProperty(propertyName, out JsonElement element)
            || element.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        string? value = element.GetString();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static void WriteAntigravityInjectSteps(TextWriter stdout, string message)
    {
        string payload = JsonSerializer.Serialize(new
        {
            injectSteps = new[]
            {
                new
                {
                    systemMessage = new
                    {
                        systemMessage = message,
                    },
                },
            },
        });

        stdout.WriteLine(payload);
    }

    private static int WriteEmptyIfAntigravity(HookHost host, TextWriter stdout)
    {
        if (host == HookHost.Antigravity)
        {
            stdout.WriteLine("{}");
        }

        return Program.ExitSuccess;
    }

    private static int WriteAntigravityEmpty(TextWriter stdout)
    {
        stdout.WriteLine("{}");
        return Program.ExitSuccess;
    }

    private static string FlattenMessage(string message)
    {
        return string.Join(' ', message.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
    }
}
