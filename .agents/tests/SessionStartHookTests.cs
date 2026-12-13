using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Automation.Commands;
using Automation.Context;
using Automation.Rules;
using Xunit;

namespace Automation.Tests;

[Collection("HookState")]
public sealed class SessionStartHookTests
{
    private const string ExpectedContext = "# Fixture project context\n\nShared tracked context.\n";
    private const string DocsRuleBody = "DOCS-RULE-MARKER";

    [Theory]
    [InlineData(HookHost.Claude, "claude")]
    [InlineData(HookHost.Codex, "codex")]
    public void ClaudeAndCodexSessionStartOutputsTrackedContextAndResetsState(HookHost host, string hostArg)
    {
        string repoRoot = CreateTempRepo(includeContext: true, includeSampleRule: true);
        try
        {
            string sessionId = NewSessionId();
            string toolJson = CreateToolEventJson(host, sessionId, repoRoot, "docs/guide/api.md");
            (int toolExit, string toolOut, string _) = RunHookCommand(repoRoot, hostArg, toolJson);
            Assert.Equal(Program.ExitSuccess, toolExit);
            Assert.Contains(DocsRuleBody, toolOut, StringComparison.Ordinal);

            Dictionary<string, string> before = SnapshotRepo(repoRoot);
            string startJson = CreateSessionStartJson(sessionId, repoRoot, "startup");

            (int startExit, string startOut, string startErr) = RunHookCommand(repoRoot, hostArg, startJson);

            Assert.Equal(Program.ExitSuccess, startExit);
            Assert.Equal(ExpectedContext, startOut);
            Assert.Equal(string.Empty, startErr);
            Assert.Equal(before, SnapshotRepo(repoRoot));

            (int afterExit, string afterOut, string _) = RunHookCommand(repoRoot, hostArg, toolJson);
            Assert.Equal(Program.ExitSuccess, afterExit);
            Assert.Contains(DocsRuleBody, afterOut, StringComparison.Ordinal);
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Theory]
    [InlineData("claude")]
    [InlineData("codex")]
    [InlineData("antigravity")]
    public void SessionStartReturnsNonZeroWhenContextFileIsMissing(string hostArg)
    {
        string repoRoot = CreateTempRepo(includeContext: false, includeSampleRule: false);
        try
        {
            Dictionary<string, string> before = SnapshotRepo(repoRoot);
            string sessionId = NewSessionId();
            string startJson = hostArg == "antigravity"
                ? CreateAntigravitySessionStartJson(sessionId, repoRoot)
                : CreateSessionStartJson(sessionId, repoRoot, "startup");

            (int exitCode, string _, string stderr) = RunHookCommand(repoRoot, hostArg, startJson);

            Assert.NotEqual(Program.ExitSuccess, exitCode);
            Assert.False(string.IsNullOrWhiteSpace(stderr));
            Assert.Equal(before, SnapshotRepo(repoRoot));
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Fact]
    public void AntigravitySessionStartOutputsInjectStepsAndResetsState()
    {
        string repoRoot = CreateTempRepo(includeContext: true, includeSampleRule: true);
        try
        {
            string conversationId = $"agy-{NewSessionId()}";
            string postToolJson = JsonSerializer.Serialize(new
            {
                conversationId = conversationId,
                hookEventName = "PostToolUse",
                cwd = repoRoot,
                toolCall = new
                {
                    id = "call-1",
                    name = "read_file",
                    args = new { Path = Path.Combine(repoRoot, "docs", "guide", "api.md") },
                },
            });

            (int postExit, string postOut, string _) = RunHookCommand(repoRoot, "antigravity", postToolJson);
            Assert.Equal(Program.ExitSuccess, postExit);
            Assert.Equal("{}", postOut.Trim());

            Dictionary<string, string> before = SnapshotRepo(repoRoot);
            string startJson = CreateAntigravitySessionStartJson(conversationId, repoRoot);

            (int startExit, string startOut, string startErr) = RunHookCommand(repoRoot, "antigravity", startJson);

            Assert.Equal(Program.ExitSuccess, startExit);
            Assert.Equal(string.Empty, startErr);
            Assert.Equal(before, SnapshotRepo(repoRoot));

            JsonNode? root = JsonNode.Parse(startOut);
            string? message = root?["injectSteps"]?[0]?["systemMessage"]?["systemMessage"]?.GetValue<string>();
            Assert.Equal(ExpectedContext, message);

            string preInvocationJson = JsonSerializer.Serialize(new
            {
                conversationId = conversationId,
                hookEventName = "PreInvocation",
                cwd = repoRoot,
            });
            (int preExit, string preOut, string _) = RunHookCommand(repoRoot, "antigravity", preInvocationJson);
            Assert.Equal(Program.ExitSuccess, preExit);
            Assert.Equal("{}", preOut.Trim());
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Fact]
    public void RunContextOutputsTrackedContextAndFailsWhenMissing()
    {
        string repoRoot = CreateTempRepo(includeContext: true, includeSampleRule: false);
        try
        {
            StringWriter stdout = new StringWriter();
            StringWriter stderr = new StringWriter();

            int exitCode = RunCommand.Run(repoRoot, new[] { "context" }, stdout, stderr);

            Assert.Equal(Program.ExitSuccess, exitCode);
            Assert.Equal(ExpectedContext, stdout.ToString());
            Assert.Equal(string.Empty, stderr.ToString());

            File.Delete(Path.Combine(repoRoot, ContextReader.ContextRelativePath.Replace('/', Path.DirectorySeparatorChar)));

            StringWriter missingOut = new StringWriter();
            StringWriter missingErr = new StringWriter();
            int missingExit = RunCommand.Run(repoRoot, new[] { "context" }, missingOut, missingErr);

            Assert.NotEqual(Program.ExitSuccess, missingExit);
            Assert.False(string.IsNullOrWhiteSpace(missingErr.ToString()));
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Theory]
    [InlineData(".claude/settings.json")]
    [InlineData(".codex/hooks.json")]
    [InlineData(".agents/hooks.json")]
    public void EveryDeclaredSessionStartCommandRunsCleanly(string declarationRelativePath)
    {
        string repoRoot = Program.ResolveRepoRoot();
        string fullPath = Path.Combine(repoRoot, declarationRelativePath.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(fullPath), $"宣言ファイルが見つかりません: {declarationRelativePath}");

        JsonNode? doc = JsonNode.Parse(File.ReadAllText(fullPath));
        Assert.NotNull(doc);

        List<string> commands = ExtractSessionStartCommands(doc, declarationRelativePath);
        Assert.NotEmpty(commands);

        bool isAntigravity = string.Equals(declarationRelativePath, ".agents/hooks.json", StringComparison.Ordinal);
        List<string> workingDirectories = isAntigravity
            ? new List<string> { Path.Combine(repoRoot, ".agents") }
            : new List<string> { repoRoot, Path.Combine(repoRoot, "docs") };

        string expectedContext = File.ReadAllText(
            Path.Combine(repoRoot, ContextReader.ContextRelativePath.Replace('/', Path.DirectorySeparatorChar)),
            Encoding.UTF8);

        foreach (string command in commands)
        {
            foreach (string cwd in workingDirectories)
            {
                bool usePowerShell = !isAntigravity;
                AssertDeclaredSessionStartCommand(
                    declarationRelativePath: declarationRelativePath,
                    command: command,
                    workingDirectory: cwd,
                    repoRoot: repoRoot,
                    isAntigravity: isAntigravity,
                    expectedContext: expectedContext,
                    usePowerShellOnWindows: usePowerShell,
                    environmentOverrides: null);
            }
        }
    }

    [Theory]
    [InlineData(".claude/settings.json")]
    [InlineData(".codex/hooks.json")]
    [InlineData(".agents/hooks.json")]
    public void SessionStartWithEmptyDotnetCliHomeOutputsPureContext(string declarationRelativePath)
    {
        string repoRoot = Program.ResolveRepoRoot();
        string fullPath = Path.Combine(repoRoot, declarationRelativePath.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(fullPath), $"宣言ファイルが見つかりません: {declarationRelativePath}");

        JsonNode? doc = JsonNode.Parse(File.ReadAllText(fullPath));
        Assert.NotNull(doc);

        List<string> commands = ExtractSessionStartCommands(doc, declarationRelativePath);
        Assert.NotEmpty(commands);

        bool isAntigravity = string.Equals(declarationRelativePath, ".agents/hooks.json", StringComparison.Ordinal);
        string cwd = isAntigravity ? Path.Combine(repoRoot, ".agents") : repoRoot;
        string expectedContext = File.ReadAllText(
            Path.Combine(repoRoot, ContextReader.ContextRelativePath.Replace('/', Path.DirectorySeparatorChar)),
            Encoding.UTF8);

        string emptyCliHome = Path.Combine(Path.GetTempPath(), $"automation-cli-home-{Guid.NewGuid():N}");
        Directory.CreateDirectory(emptyCliHome);

        try
        {
            Dictionary<string, string?> env = new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["DOTNET_CLI_HOME"] = emptyCliHome,
                // 一時ホームのツールディレクトリをユーザーの PATH に登録しない。
                ["DOTNET_ADD_GLOBAL_TOOLS_TO_PATH"] = "false",
            };

            foreach (string command in commands)
            {
                // 初回実行は SDK ウェルカムメッセージが stderr へ出ても stdout が純粋なコンテキスト/JSON であること
                AssertDeclaredSessionStartCommand(
                    declarationRelativePath: declarationRelativePath,
                    command: command,
                    workingDirectory: cwd,
                    repoRoot: repoRoot,
                    isAntigravity: isAntigravity,
                    expectedContext: expectedContext,
                    usePowerShellOnWindows: !isAntigravity,
                    environmentOverrides: env,
                    requireEmptyStderr: false);

                // 2 回目以降は stderr も空であること
                AssertDeclaredSessionStartCommand(
                    declarationRelativePath: declarationRelativePath,
                    command: command,
                    workingDirectory: cwd,
                    repoRoot: repoRoot,
                    isAntigravity: isAntigravity,
                    expectedContext: expectedContext,
                    usePowerShellOnWindows: !isAntigravity,
                    environmentOverrides: env,
                    requireEmptyStderr: true);
            }
        }
        finally
        {
            DeleteDirectorySafe(emptyCliHome);
        }
    }

    [Fact]
    public void SessionStartOutputsContextAndWarnsStderrWhenStateResetFails()
    {
        string repoRoot = CreateTempRepo(includeContext: true, includeSampleRule: false);
        string stateDir = Path.Combine(Path.GetTempPath(), "automation-hook-state");
        Directory.CreateDirectory(stateDir);
        string lockPath = Path.Combine(stateDir, ".lock");

        try
        {
            using FileStream lockStream = new FileStream(
                lockPath,
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.None);

            string sessionId = NewSessionId();
            string startJson = CreateSessionStartJson(sessionId, repoRoot, "startup");

            (int startExit, string startOut, string startErr) = RunHookCommand(repoRoot, "claude", startJson);

            Assert.Equal(Program.ExitSuccess, startExit);
            Assert.Equal(ExpectedContext.TrimEnd('\r', '\n'), startOut.TrimEnd('\r', '\n'));
            Assert.False(string.IsNullOrWhiteSpace(startErr));
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Fact]
    public async Task ConcurrentBuildAndHookExecutionDoesNotFailOnLockedOutput()
    {
        string stateDir = Path.Combine(Path.GetTempPath(), $"automation-lock-test-{Guid.NewGuid():N}");
        try
        {
            HookStateStore store = new HookStateStore(stateDir);
            const string key = "concurrent-key";
            store.Save(key, new HookState(new HashSet<string>(), Array.Empty<string>(), Array.Empty<string>()));

            Task[] lockTasks = new Task[8];
            for (int i = 0; i < lockTasks.Length; i++)
            {
                int index = i;
                lockTasks[i] = Task.Run(() =>
                {
                    store.WithLock(() =>
                    {
                        HookState current = store.Load(key);
                        HashSet<string> nextKeys = new HashSet<string>(current.InjectedRuleKeys, StringComparer.Ordinal)
                        {
                            $"rule-{index}",
                        };
                        store.Save(key, current with { InjectedRuleKeys = nextKeys });
                        return true;
                    });
                });
            }

            await Task.WhenAll(lockTasks);

            HookState finalState = store.Load(key);
            Assert.Equal(8, finalState.InjectedRuleKeys.Count);
        }
        finally
        {
            DeleteDirectorySafe(stateDir);
        }

        string repoRoot = Program.ResolveRepoRoot();
        string dllPath = Path.Combine(repoRoot, ".agents", "tools", "automation", "bin", "Release", "net10.0", "Automation.dll");
        if (!File.Exists(dllPath))
        {
            (int preBuildExit, string _, string preBuildErr) = ExecuteShellCommand(
                BuildFreshnessChecker.RebuildCommand,
                repoRoot,
                string.Empty);
            Assert.True(preBuildExit == 0, $"事前ビルド失敗: {preBuildErr}");
        }

        List<Task<(int ExitCode, string Stdout, string Stderr)>> processTasks = new List<Task<(int, string, string)>>();
        for (int i = 0; i < 4; i++)
        {
            string eventJson = CreateSessionStartJson($"concurrent-{NewSessionId()}", repoRoot, "startup");
            processTasks.Add(Task.Run(() =>
                ExecuteDotnetCommand(
                    workingDirectory: repoRoot,
                    stdinText: eventJson,
                    dllPath,
                    "hook",
                    "--host",
                    "claude")));
        }

        processTasks.Add(Task.Run(() =>
            ExecuteShellCommand(
                command: $"{BuildFreshnessChecker.RebuildCommand} --no-restore",
                workingDirectory: repoRoot,
                stdinText: string.Empty)));

        (int ExitCode, string Stdout, string Stderr)[] results = await Task.WhenAll(processTasks);
        foreach ((int exitCode, string _, string stderr) in results)
        {
            Assert.True(exitCode == 0, $"同時実行・再ビルド競合で失敗しました (exit {exitCode}): {stderr}");
        }
    }

    private static (int ExitCode, string Stdout, string Stderr) RunHookCommand(
        string repoRoot,
        string hostArg,
        string stdinJson)
    {
        StringReader stdin = new StringReader(stdinJson);
        StringWriter stdout = new StringWriter();
        StringWriter stderr = new StringWriter();

        int exitCode = HookCommand.Run(repoRoot, new[] { "--host", hostArg }, stdin, stdout, stderr);
        return (exitCode, stdout.ToString(), stderr.ToString());
    }

    private static void AssertDeclaredSessionStartCommand(
        string declarationRelativePath,
        string command,
        string workingDirectory,
        string repoRoot,
        bool isAntigravity,
        string expectedContext,
        bool usePowerShellOnWindows,
        IReadOnlyDictionary<string, string?>? environmentOverrides,
        bool requireEmptyStderr = true)
    {
        string sessionId = $"test-session-start-{NewSessionId()}";
        string eventJson = isAntigravity
            ? CreateAntigravitySessionStartJson(sessionId, repoRoot)
            : CreateSessionStartJson(sessionId, repoRoot, "startup");

        (int exitCode, string stdout, string stderr) = ExecuteShellCommand(
            command: command,
            workingDirectory: workingDirectory,
            stdinText: eventJson,
            usePowerShellOnWindows: usePowerShellOnWindows,
            environmentOverrides: environmentOverrides);

        Assert.True(
            exitCode == 0,
            $"{declarationRelativePath} ({workingDirectory}) の SessionStart コマンド '{command}' が exit {exitCode} で終了しました。stderr: {stderr}");

        if (requireEmptyStderr)
        {
            Assert.True(
                string.IsNullOrWhiteSpace(stderr),
                $"{declarationRelativePath} ({workingDirectory}) の SessionStart コマンド '{command}' が stderr に出力しました: {stderr}");
        }

        if (isAntigravity)
        {
            JsonNode? stdoutNode = JsonNode.Parse(stdout);
            string? injected = stdoutNode?["injectSteps"]?[0]?["systemMessage"]?["systemMessage"]?.GetValue<string>();
            Assert.Equal(expectedContext.TrimEnd('\r', '\n'), injected?.TrimEnd('\r', '\n'));
        }
        else
        {
            Assert.Equal(expectedContext.TrimEnd('\r', '\n'), stdout.TrimEnd('\r', '\n'));
        }
    }

    private static bool IsCommandAvailable(string executableName)
    {
        string? pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathEnv))
        {
            return false;
        }

        string[] extensions = OperatingSystem.IsWindows()
            ? new[] { ".exe", ".cmd", ".bat", string.Empty }
            : new[] { string.Empty };

        foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (string ext in extensions)
            {
                string candidate = Path.Combine(dir.Trim(), executableName + ext);
                if (File.Exists(candidate))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static (int ExitCode, string Stdout, string Stderr) ExecuteShellCommand(
        string command,
        string workingDirectory,
        string stdinText,
        bool usePowerShellOnWindows = false,
        IReadOnlyDictionary<string, string?>? environmentOverrides = null)
    {
        ProcessStartInfo startInfo = new ProcessStartInfo
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        if (OperatingSystem.IsWindows())
        {
            if (usePowerShellOnWindows)
            {
                startInfo.FileName = "pwsh";
                startInfo.ArgumentList.Add("-NoProfile");
                startInfo.ArgumentList.Add("-Command");
                startInfo.ArgumentList.Add(command);
            }
            else
            {
                startInfo.FileName = "cmd.exe";
                startInfo.Arguments = $"/c {command}";
            }
        }
        else
        {
            startInfo.FileName = "/bin/sh";
            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add(command);
        }

        if (environmentOverrides is not null)
        {
            foreach (KeyValuePair<string, string?> kvp in environmentOverrides)
            {
                startInfo.Environment[kvp.Key] = kvp.Value;
            }
        }

        return RunProcess(
            startInfo: startInfo,
            stdinText: stdinText,
            commandLabel: command);
    }

    private static (int ExitCode, string Stdout, string Stderr) ExecuteDotnetCommand(
        string workingDirectory,
        string stdinText,
        params string[] args)
    {
        ProcessStartInfo startInfo = new ProcessStartInfo
        {
            FileName = "dotnet",
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        foreach (string arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }

        return RunProcess(
            startInfo: startInfo,
            stdinText: stdinText,
            commandLabel: "dotnet " + string.Join(' ', args));
    }

    private static (int ExitCode, string Stdout, string Stderr) RunProcess(
        ProcessStartInfo startInfo,
        string stdinText,
        string commandLabel)
    {
        using Process? process = Process.Start(startInfo);
        Assert.NotNull(process);

        process.StandardInput.Write(stdinText);
        process.StandardInput.Close();

        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
        Task<string> stderrTask = process.StandardError.ReadToEndAsync();

        bool exited = process.WaitForExit(60000);
        if (!exited)
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            Task.WaitAll(new Task[] { stdoutTask, stderrTask }, millisecondsTimeout: 5000);
            Assert.Fail($"コマンドがタイムアウトしました: {commandLabel}");
        }

        Task.WaitAll(stdoutTask, stderrTask);
        return (process.ExitCode, stdoutTask.Result, stderrTask.Result);
    }

    private static List<string> ExtractSessionStartCommands(JsonNode doc, string declarationRelativePath)
    {
        List<JsonNode?> targets = new List<JsonNode?>();

        if (string.Equals(declarationRelativePath, ".agents/hooks.json", StringComparison.Ordinal))
        {
            if (doc is JsonObject rootObj)
            {
                foreach (KeyValuePair<string, JsonNode?> kvp in rootObj)
                {
                    if (kvp.Value is JsonObject entry)
                    {
                        bool isDisabled = entry["enabled"] is JsonValue enabledVal
                            && enabledVal.TryGetValue(out bool enabled)
                            && !enabled;
                        if (!isDisabled)
                        {
                            targets.Add(entry["SessionStart"]);
                        }
                    }
                }
            }
        }
        else
        {
            JsonObject? hooks = doc["hooks"] as JsonObject;
            if (hooks is not null)
            {
                targets.Add(hooks["SessionStart"]);
            }
        }

        List<string> commands = new List<string>();
        foreach (JsonNode? target in targets)
        {
            CollectCommandStrings(target, commands);
        }

        return commands;
    }

    private static void CollectCommandStrings(JsonNode? node, List<string> commands)
    {
        if (node is JsonObject obj)
        {
            if (obj["command"] is JsonValue cmdVal && cmdVal.TryGetValue(out string? command) && !string.IsNullOrWhiteSpace(command))
            {
                commands.Add(command);
            }

            foreach (KeyValuePair<string, JsonNode?> kvp in obj)
            {
                CollectCommandStrings(kvp.Value, commands);
            }
        }
        else if (node is JsonArray array)
        {
            foreach (JsonNode? item in array)
            {
                CollectCommandStrings(item, commands);
            }
        }
    }

    private static string CreateToolEventJson(HookHost host, string sessionId, string repoRoot, string relativePath)
    {
        string fullPath = Path.Combine(repoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

        if (host == HookHost.Codex)
        {
            return JsonSerializer.Serialize(new
            {
                session_id = sessionId,
                cwd = repoRoot,
                hook_event_name = "PreToolUse",
                tool_name = "Bash",
                tool_input = new { command = $"cat {relativePath}" },
                turn_id = "turn-1",
                tool_use_id = "call-1",
            });
        }

        return JsonSerializer.Serialize(new
        {
            session_id = sessionId,
            cwd = repoRoot,
            hook_event_name = "PostToolUse",
            tool_name = "Write",
            tool_input = new { file_path = fullPath },
        });
    }

    private static string CreateSessionStartJson(string sessionId, string repoRoot, string source)
    {
        return JsonSerializer.Serialize(new
        {
            session_id = sessionId,
            cwd = repoRoot,
            hook_event_name = "SessionStart",
            source = source,
        });
    }

    private static string CreateAntigravitySessionStartJson(string conversationId, string repoRoot)
    {
        return JsonSerializer.Serialize(new
        {
            conversationId = conversationId,
            workspacePaths = new[] { repoRoot },
            hookEventName = "SessionStart",
            cwd = repoRoot,
        });
    }

    private static string CreateTempRepo(bool includeContext, bool includeSampleRule)
    {
        string root = Path.Combine(Path.GetTempPath(), $"automation-session-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(root, ".agents"));

        if (includeContext)
        {
            string contextPath = Path.Combine(root, ContextReader.ContextRelativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(contextPath)!);
            File.WriteAllText(contextPath, ExpectedContext, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        if (includeSampleRule)
        {
            string rulePath = Path.Combine(root, ".agents", "rules", "docs-area.md");
            Directory.CreateDirectory(Path.GetDirectoryName(rulePath)!);
            string ruleContent = "---\npaths:\n  - docs/**/*.md\n---\n\n" + DocsRuleBody + "\n";
            File.WriteAllText(rulePath, ruleContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            string targetFile = Path.Combine(root, "docs", "guide", "api.md");
            Directory.CreateDirectory(Path.GetDirectoryName(targetFile)!);
            File.WriteAllText(targetFile, "# API\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        return root;
    }

    private static Dictionary<string, string> SnapshotRepo(string root)
    {
        Dictionary<string, string> snapshot = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            if (File.Exists(path))
            {
                snapshot[relative] = Convert.ToBase64String(File.ReadAllBytes(path));
            }
            else
            {
                snapshot[relative] = "<dir>";
            }
        }

        return snapshot;
    }

    private static string NewSessionId()
    {
        return Guid.NewGuid().ToString("N");
    }

    private static void DeleteDirectorySafe(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }
}
