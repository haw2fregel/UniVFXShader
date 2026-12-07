using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Automation.Commands;
using Automation.Context;
using Automation.Lint;
using Automation.Rules;
using Xunit;

namespace Automation.Tests;

[Collection("HookState")]
public sealed class LintCommandTests
{
    [Fact]
    public void DiscoversAllBuiltInRulesAutomatically()
    {
        IReadOnlyList<ILintRule> rules = LintRunner.DiscoverRules();

        Dictionary<string, LintScope> byId = new Dictionary<string, LintScope>(StringComparer.Ordinal);
        foreach (ILintRule rule in rules)
        {
            byId[rule.RuleId] = rule.Scope;
        }

        Assert.Equal(LintScope.QuickAndFull, Assert.Contains("Utf8", (IReadOnlyDictionary<string, LintScope>)byId));
        Assert.Equal(LintScope.QuickAndFull, Assert.Contains("JsonSyntax", (IReadOnlyDictionary<string, LintScope>)byId));
        Assert.Equal(LintScope.QuickAndFull, Assert.Contains("RuleFrontmatter", (IReadOnlyDictionary<string, LintScope>)byId));
        Assert.Equal(LintScope.FullOnly, Assert.Contains("MarkdownLink", (IReadOnlyDictionary<string, LintScope>)byId));
        Assert.Equal(LintScope.FullOnly, Assert.Contains("RepoStructure", (IReadOnlyDictionary<string, LintScope>)byId));
    }

    [Fact]
    public void FormatsViolationAsSingleLineAndStaysSilentWhenClean()
    {
        LintViolation withLine = new LintViolation("docs/a.md", 12, "JsonSyntax", "invalid json");
        Assert.Equal("docs/a.md:12 [JsonSyntax] invalid json", withLine.FormatLine());

        LintViolation withoutLine = new LintViolation("broken.txt", 0, "Utf8", "invalid utf8");
        Assert.Equal("broken.txt [Utf8] invalid utf8", withoutLine.FormatLine());

        LintViolation multiLine = new LintViolation("a.cs", 1, "Test", "理由\n詳細");
        string formattedMultiLine = multiLine.FormatLine();
        Assert.DoesNotContain("\n", formattedMultiLine, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", formattedMultiLine, StringComparison.Ordinal);
        Assert.StartsWith("a.cs:1 [Test] ", formattedMultiLine, StringComparison.Ordinal);
        Assert.Contains("理由", formattedMultiLine, StringComparison.Ordinal);
        Assert.Contains("詳細", formattedMultiLine, StringComparison.Ordinal);

        string repoRoot = CreateTempRepo();
        try
        {
            Directory.CreateDirectory(Path.Combine(repoRoot, ".agents", "skills"));
            WriteUtf8(Path.Combine(repoRoot, ".agents", "context", "project-context.md"), "# context\n");

            StringWriter cleanOut = new StringWriter();
            StringWriter cleanErr = new StringWriter();
            int cleanExit = RunCommand.Run(repoRoot, new[] { "lint" }, cleanOut, cleanErr);

            Assert.Equal(Program.ExitSuccess, cleanExit);
            Assert.Equal(string.Empty, cleanOut.ToString());
            Assert.Equal(string.Empty, cleanErr.ToString());

            WriteUtf8(Path.Combine(repoRoot, "broken.json"), "{ invalid");

            StringWriter dirtyOut = new StringWriter();
            StringWriter dirtyErr = new StringWriter();
            int dirtyExit = RunCommand.Run(repoRoot, new[] { "lint" }, dirtyOut, dirtyErr);

            Assert.Equal(Program.ExitFailure, dirtyExit);
            string[] lines = dirtyOut.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.Single(lines);
            Assert.StartsWith("broken.json", lines[0], StringComparison.Ordinal);
            Assert.Contains("[JsonSyntax]", lines[0], StringComparison.Ordinal);
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Theory]
    [InlineData("Utf8", "broken.txt")]
    [InlineData("JsonSyntax", "broken.json")]
    [InlineData("RuleFrontmatter", ".agents/rules/broken.md")]
    public void QuickLintCatchesSingleFileViolations(string expectedRuleId, string fixtureFile)
    {
        string repoRoot = CreateTempRepo();
        try
        {
            string fullPath = Path.Combine(repoRoot, fixtureFile.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

            if (string.Equals(expectedRuleId, "Utf8", StringComparison.Ordinal))
            {
                File.WriteAllBytes(fullPath, new byte[] { 0xFF, 0xFE, 0x80 });
            }
            else if (string.Equals(expectedRuleId, "JsonSyntax", StringComparison.Ordinal))
            {
                WriteUtf8(fullPath, "{ invalid json");
            }
            else
            {
                WriteUtf8(fullPath, "---\ndescription: missing paths\n---\n\nbody\n");
            }

            IReadOnlyList<LintViolation> violations = LintRunner.RunQuick(repoRoot, new[] { fixtureFile });

            Assert.Contains(
                violations,
                v => string.Equals(v.RuleId, expectedRuleId, StringComparison.Ordinal)
                    && string.Equals(v.RelativePath, fixtureFile, StringComparison.Ordinal));
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Fact]
    public void FullAndTargetLintDetectBrokenRelativeMarkdownLinksOnlyOutsideQuickScope()
    {
        string repoRoot = CreateTempRepo();
        try
        {
            const string relativePath = "docs/guide.md";
            string fullPath = Path.Combine(repoRoot, "docs", "guide.md");
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            WriteUtf8(fullPath, "# Guide\n\nSee [missing](./missing.md).\n");

            IReadOnlyList<LintViolation> quickViolations = LintRunner.RunQuick(repoRoot, new[] { relativePath });
            Assert.DoesNotContain(
                quickViolations,
                v => string.Equals(v.RuleId, "MarkdownLink", StringComparison.Ordinal));

            IReadOnlyList<LintViolation> targetViolations = LintRunner.RunTargets(repoRoot, new[] { relativePath });
            Assert.Contains(
                targetViolations,
                v => string.Equals(v.RuleId, "MarkdownLink", StringComparison.Ordinal)
                    && string.Equals(v.RelativePath, relativePath, StringComparison.Ordinal));

            IReadOnlyList<LintViolation> fullViolations = LintRunner.RunFull(repoRoot);
            Assert.Contains(
                fullViolations,
                v => string.Equals(v.RuleId, "MarkdownLink", StringComparison.Ordinal)
                    && string.Equals(v.RelativePath, relativePath, StringComparison.Ordinal));
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Fact]
    public void BuildFreshnessCheckerDetectsStaleAndFreshSources()
    {
        string repoRoot = CreateTempRepo();
        try
        {
            string sourcePath = Path.Combine(repoRoot, ".agents", "tools", "automation", "Program.cs");
            Directory.CreateDirectory(Path.GetDirectoryName(sourcePath)!);
            WriteUtf8(sourcePath, "namespace Automation; public static class Program {}\n");

            DateTimeOffset olderAssemblyTime = DateTimeOffset.UtcNow.AddMinutes(-10);
            File.SetLastWriteTimeUtc(sourcePath, DateTime.UtcNow);
            string? staleNotice = BuildFreshnessChecker.BuildRebuildNoticeIfStale(repoRoot, olderAssemblyTime);
            Assert.NotNull(staleNotice);
            Assert.Contains(BuildFreshnessChecker.RebuildCommand, staleNotice, StringComparison.Ordinal);

            DateTimeOffset newerAssemblyTime = DateTimeOffset.UtcNow.AddMinutes(10);
            string? freshNotice = BuildFreshnessChecker.BuildRebuildNoticeIfStale(repoRoot, newerAssemblyTime);
            Assert.Null(freshNotice);
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    // README.md 等の文書や全階層の bin/obj 配下の編集で誤って再ビルド通知が出ないことと、.props/.targets 等のビルド入力を拾うことを確かめる。
    [Theory]
    [InlineData(".agents/tools/automation/Program.cs", true)]
    [InlineData(".agents/tools/automation/Automation.csproj", true)]
    [InlineData(".agents/tools/automation/Directory.Build.props", true)]
    [InlineData(".agents/tools/automation/Custom.targets", true)]
    [InlineData(".agents/tools/automation/Rules/BuildFreshnessChecker.cs", true)]
    [InlineData(".agents/tools/automation/README.md", false)]
    [InlineData(".agents/tools/automation/bin/Release/net10.0/Temp.cs", false)]
    [InlineData(".agents/tools/automation/obj/Debug/net10.0/Generated.cs", false)]
    [InlineData(".agents/tools/automation/Sub/obj/Debug/Generated.cs", false)]
    [InlineData(".agents/tools/automation/Sub/bin/Release/Temp.props", false)]
    [InlineData("src/Program.cs", false)]
    public void ContainsToolsSourceMatchesOnlyAutomationSourceFiles(string relativePath, bool expected)
    {
        Assert.Equal(expected, BuildFreshnessChecker.ContainsToolsSource(new[] { relativePath }));
    }

    [Fact]
    public void HookNotifiesRebuildWhenToolsSourceIsEditedAcrossThreeHosts()
    {
        string repoRoot = CreateTempRepo();
        try
        {
            string sourcePath = Path.Combine(repoRoot, ".agents", "tools", "automation", "Program.cs");
            Directory.CreateDirectory(Path.GetDirectoryName(sourcePath)!);
            WriteUtf8(sourcePath, "namespace Automation; public static class Program {}\n");
            File.SetLastWriteTimeUtc(sourcePath, DateTime.UtcNow.AddMinutes(5));

            string claudeEdit = JsonSerializer.Serialize(new
            {
                session_id = NewSessionId(),
                cwd = repoRoot,
                hook_event_name = "PostToolUse",
                tool_name = "Edit",
                tool_input = new { file_path = sourcePath },
            });
            (int claudeExit, string claudeOut, string _) = RunHook(repoRoot, "claude", claudeEdit);
            Assert.Equal(Program.ExitSuccess, claudeExit);
            Assert.Contains(
                BuildFreshnessChecker.RebuildCommand,
                ExtractAdditionalContext(claudeOut, "PostToolUse"),
                StringComparison.Ordinal);

            string codexPostEdit = JsonSerializer.Serialize(new
            {
                session_id = NewSessionId(),
                cwd = repoRoot,
                hook_event_name = "PostToolUse",
                tool_name = "apply_patch",
                tool_input = new
                {
                    command = "*** Begin Patch\n*** Update File: .agents/tools/automation/Program.cs\n*** End Patch\n",
                },
            });
            (int codexPostExit, string codexPostOut, string _) = RunHook(repoRoot, "codex", codexPostEdit);
            Assert.Equal(Program.ExitSuccess, codexPostExit);
            Assert.Contains(
                BuildFreshnessChecker.RebuildCommand,
                ExtractAdditionalContext(codexPostOut, "PostToolUse"),
                StringComparison.Ordinal);

            string codexPreFallback = JsonSerializer.Serialize(new
            {
                session_id = NewSessionId(),
                cwd = repoRoot,
                hook_event_name = "PreToolUse",
                tool_name = "Bash",
                tool_input = new { command = "git status" },
            });
            (int codexPreExit, string codexPreOut, string _) = RunHook(repoRoot, "codex", codexPreFallback);
            Assert.Equal(Program.ExitSuccess, codexPreExit);
            Assert.Contains(
                BuildFreshnessChecker.RebuildCommand,
                ExtractAdditionalContext(codexPreOut, "PreToolUse"),
                StringComparison.Ordinal);

            string conversationId = $"agy-{NewSessionId()}";
            string agyPostEdit = JsonSerializer.Serialize(new
            {
                conversationId = conversationId,
                hookEventName = "PostToolUse",
                cwd = repoRoot,
                toolCall = new
                {
                    id = "call-1",
                    name = "edit_file",
                    args = new { Path = sourcePath },
                },
            });
            (int agyPostExit, string agyPostOut, string _) = RunHook(repoRoot, "antigravity", agyPostEdit);
            Assert.Equal(Program.ExitSuccess, agyPostExit);
            Assert.Equal("{}", agyPostOut.Trim());

            string agyPreInvocation = JsonSerializer.Serialize(new
            {
                conversationId = conversationId,
                hookEventName = "PreInvocation",
                cwd = repoRoot,
            });
            (int agyPreExit, string agyPreOut, string _) = RunHook(repoRoot, "antigravity", agyPreInvocation);
            Assert.Equal(Program.ExitSuccess, agyPreExit);
            JsonNode? agyNode = JsonNode.Parse(agyPreOut);
            string? agyMessage = agyNode?["injectSteps"]?[0]?["systemMessage"]?["systemMessage"]?.GetValue<string>();
            Assert.NotNull(agyMessage);
            Assert.Contains(BuildFreshnessChecker.RebuildCommand, agyMessage, StringComparison.Ordinal);
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Theory]
    [InlineData("*** Update File: broken.json", "broken.json")]
    [InlineData("*** Add File: added.json", "added.json")]
    [InlineData("*** Move to: moved.json", "moved.json")]
    public void CodexApplyPatchPostToolUseRunsQuickLintWhenBuildIsFresh(string patchHeader, string targetRelativePath)
    {
        string repoRoot = CreateTempRepo();
        try
        {
            string fullPath = Path.Combine(repoRoot, targetRelativePath.Replace('/', Path.DirectorySeparatorChar));
            WriteUtf8(fullPath, "{ invalid json");

            string codexPostEdit = JsonSerializer.Serialize(new
            {
                session_id = NewSessionId(),
                cwd = repoRoot,
                hook_event_name = "PostToolUse",
                tool_name = "apply_patch",
                tool_input = new
                {
                    command = $"*** Begin Patch\n{patchHeader}\n*** End Patch\n",
                },
            });

            (int exitCode, string stdout, string _) = RunHook(repoRoot, "codex", codexPostEdit);
            Assert.Equal(Program.ExitSuccess, exitCode);

            string context = ExtractAdditionalContext(stdout, "PostToolUse");
            Assert.Contains("[JsonSyntax]", context, StringComparison.Ordinal);
            Assert.Contains(targetRelativePath, context, StringComparison.Ordinal);
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Fact]
    public void QuickLintPreservesOriginalCasingInEditedFilePath()
    {
        string repoRoot = CreateTempRepo();
        try
        {
            string fullPath = Path.Combine(repoRoot, "Assets", "Config.json");
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            WriteUtf8(fullPath, "{ invalid json");

            string claudeEdit = JsonSerializer.Serialize(new
            {
                session_id = NewSessionId(),
                cwd = repoRoot,
                hook_event_name = "PostToolUse",
                tool_name = "Edit",
                tool_input = new { file_path = fullPath },
            });

            (int exitCode, string stdout, string _) = RunHook(repoRoot, "claude", claudeEdit);
            Assert.Equal(Program.ExitSuccess, exitCode);

            string context = ExtractAdditionalContext(stdout, "PostToolUse");
            Assert.Contains("Assets/Config.json", context, StringComparison.Ordinal);
            Assert.Contains("[JsonSyntax]", context, StringComparison.Ordinal);
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Fact]
    public void RunLintWithNonExistentTargetFailsAndReportsTargetPath()
    {
        string repoRoot = CreateTempRepo();
        try
        {
            const string missingPath = "docs/does-not-exist.md";
            StringWriter stdout = new StringWriter();
            StringWriter stderr = new StringWriter();

            int exitCode = RunCommand.Run(repoRoot, new[] { "lint", missingPath }, stdout, stderr);

            Assert.NotEqual(Program.ExitSuccess, exitCode);
            Assert.Contains(missingPath, stdout.ToString() + stderr.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Fact]
    public void MarkdownLinkRuleAllowsParenthesizedTargetsAngleBracketUrlsAndFourBacktickFences()
    {
        string repoRoot = CreateTempRepo();
        try
        {
            string targetFile = Path.Combine(repoRoot, "docs", "guide(v2).md");
            Directory.CreateDirectory(Path.GetDirectoryName(targetFile)!);
            WriteUtf8(targetFile, "# Guide v2\n");

            string indexPath = Path.Combine(repoRoot, "index.md");
            string markdown = string.Join(
                '\n',
                "# Index",
                string.Empty,
                "- [手順](docs/guide(v2).md)",
                "- [upstream](<https://example.com>)",
                string.Empty,
                "````markdown",
                "```",
                "```",
                "[sample](./non-existent-in-4-backtick.md)",
                "````",
                string.Empty);
            WriteUtf8(indexPath, markdown);

            IReadOnlyList<LintViolation> violations = LintRunner.RunTargets(repoRoot, new[] { "index.md" });

            Assert.DoesNotContain(
                violations,
                v => string.Equals(v.RuleId, "MarkdownLink", StringComparison.Ordinal));
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Fact]
    public void RuleFrontmatterRuleIgnoresSubdirectoriesAndChecksBodyBytesLimit()
    {
        string repoRoot = CreateTempRepo();
        try
        {
            string nestedRulePath = Path.Combine(repoRoot, ".agents", "rules", "examples", "guide.md");
            Directory.CreateDirectory(Path.GetDirectoryName(nestedRulePath)!);
            WriteUtf8(nestedRulePath, "no frontmatter here\n");

            IReadOnlyList<LintViolation> nestedViolations = LintRunner.RunQuick(
                repoRoot,
                new[] { ".agents/rules/examples/guide.md" });
            Assert.DoesNotContain(
                nestedViolations,
                v => string.Equals(v.RuleId, "RuleFrontmatter", StringComparison.Ordinal));

            string boundaryRulePath = Path.Combine(repoRoot, ".agents", "rules", "boundary.md");
            const string frontmatter = "---\npaths:\n  - docs/**\n---\n";
            Assert.Equal(27, Encoding.UTF8.GetByteCount(frontmatter));

            string body = new string('a', 23990);
            Assert.Equal(24017, Encoding.UTF8.GetByteCount(frontmatter + body));
            WriteUtf8(boundaryRulePath, frontmatter + body);

            IReadOnlyList<LintViolation> boundaryViolations = LintRunner.RunQuick(
                repoRoot,
                new[] { ".agents/rules/boundary.md" });
            Assert.DoesNotContain(
                boundaryViolations,
                v => string.Equals(v.RuleId, "RuleFrontmatter", StringComparison.Ordinal));
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Fact]
    public void BuildFreshnessCheckerDetectsStaleWhenSourceFileIsDeleted()
    {
        string repoRoot = CreateTempRepo();
        try
        {
            string toolsDir = Path.Combine(repoRoot, ".agents", "tools", "automation");
            Directory.CreateDirectory(toolsDir);

            string programPath = Path.Combine(toolsDir, "Program.cs");
            string deletedPath = Path.Combine(toolsDir, "DeletedTarget.cs");
            WriteUtf8(programPath, "namespace Automation; public static class Program {}\n");
            WriteUtf8(deletedPath, "namespace Automation; public static class DeletedTarget {}\n");

            DateTime pastTime = DateTime.UtcNow.AddMinutes(-10);
            File.SetLastWriteTimeUtc(programPath, pastTime);
            File.SetLastWriteTimeUtc(deletedPath, pastTime);
            Directory.SetLastWriteTimeUtc(toolsDir, pastTime);

            DateTimeOffset assemblyTime = DateTimeOffset.UtcNow.AddMinutes(-5);
            string[] expectedSources = new[] { "Program.cs", "DeletedTarget.cs" };
            Assert.Null(BuildFreshnessChecker.BuildRebuildNoticeIfStale(repoRoot, assemblyTime, expectedSources));

            File.Delete(deletedPath);

            string? staleNotice = BuildFreshnessChecker.BuildRebuildNoticeIfStale(repoRoot, assemblyTime, expectedSources);
            Assert.NotNull(staleNotice);
            Assert.Contains(BuildFreshnessChecker.RebuildCommand, staleNotice, StringComparison.Ordinal);
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Fact]
    public void AntigravityPostToolUseWithErrorSkipsQuickLintAndNotice()
    {
        string repoRoot = CreateTempRepo();
        try
        {
            string brokenPath = Path.Combine(repoRoot, "broken.json");
            WriteUtf8(brokenPath, "{ invalid json");

            string conversationId = $"agy-{NewSessionId()}";
            string agyPostEditWithError = JsonSerializer.Serialize(new
            {
                conversationId = conversationId,
                hookEventName = "PostToolUse",
                cwd = repoRoot,
                error = "permission denied",
                toolCall = new
                {
                    id = "call-err-1",
                    name = "edit_file",
                    args = new { Path = brokenPath },
                },
            });

            (int postExit, string postOut, string _) = RunHook(repoRoot, "antigravity", agyPostEditWithError);
            Assert.Equal(Program.ExitSuccess, postExit);
            Assert.Equal("{}", postOut.Trim());

            string agyPreInvocation = JsonSerializer.Serialize(new
            {
                conversationId = conversationId,
                hookEventName = "PreInvocation",
                cwd = repoRoot,
            });
            (int preExit, string preOut, string _) = RunHook(repoRoot, "antigravity", agyPreInvocation);
            Assert.Equal(Program.ExitSuccess, preExit);
            Assert.Equal("{}", preOut.Trim());
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    private static (int ExitCode, string Stdout, string Stderr) RunHook(string repoRoot, string host, string stdinJson)
    {
        StringReader stdin = new StringReader(stdinJson);
        StringWriter stdout = new StringWriter();
        StringWriter stderr = new StringWriter();

        int exitCode = HookCommand.Run(repoRoot, new[] { "--host", host }, stdin, stdout, stderr);
        return (exitCode, stdout.ToString(), stderr.ToString());
    }

    private static string ExtractAdditionalContext(string stdout, string expectedEvent)
    {
        Assert.False(string.IsNullOrWhiteSpace(stdout), "stdout に注入 JSON が出力されるはず");
        JsonNode? root = JsonNode.Parse(stdout);
        JsonObject? specific = root?["hookSpecificOutput"] as JsonObject;
        Assert.NotNull(specific);
        Assert.Equal(expectedEvent, specific["hookEventName"]?.GetValue<string>());

        string? context = specific["additionalContext"]?.GetValue<string>();
        Assert.NotNull(context);
        return context;
    }

    private static string CreateTempRepo()
    {
        string root = Path.Combine(Path.GetTempPath(), $"automation-lint-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(root, ".agents"));

        string contextPath = Path.Combine(root, ContextReader.ContextRelativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(contextPath)!);
        WriteUtf8(contextPath, "# Fixture context\n");

        return root;
    }

    private static void WriteUtf8(string path, string content)
    {
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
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
