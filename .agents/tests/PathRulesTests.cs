using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Automation.Commands;
using Automation.Context;
using Automation.Rules;
using Xunit;

namespace Automation.Tests;

[Collection("HookState")]
public sealed class PathRulesTests
{
    private const string DocsBody = "DOCS-RULE-MARKER\n\nSecond body line of the docs rule.";
    private const string ConfigBody = "CONFIG-RULE-MARKER";
    private const string BrokenBody = "BROKEN-RULE-MARKER";

    private static readonly string[] ExistingFixtureFiles =
    {
        "docs/guide/api.md",
        "docs/guide/api.txt",
        "docs/guide/legacy.md",
        "notes/weekly.md",
        "config/app.yaml",
        "other/config/app.yaml",
        "readme-only/guide.md",
        "src/main.py",
    };

    [Theory]
    [InlineData("docs/guide/api.md", "docs/**/*.md", true)]
    [InlineData("notes/weekly.md", "notes/**/*.md", true)]
    [InlineData("DOCS\\Guide\\API.MD", "docs/**/*.md", true)]
    [InlineData("docs/decisions/0001-sample.md", "docs/decisions/**", true)]
    [InlineData("DOCS\\Decisions\\0001-sample.md", "docs/decisions/**", true)]
    [InlineData("src/app.cs", "docs/decisions/**", false)]
    [InlineData("../outside/file.md", "docs/**", false)]
    [InlineData("other/config/app.yaml", "config/**/*.yaml", false)]
    [InlineData("docs/guide/api.txt", "docs/**/*.md", false)]
    [InlineData("src/a/b.ts", "src/**/*.{ts,tsx}", true)]
    [InlineData("src/a/b.js", "src/**/*.{ts,tsx}", false)]
    [InlineData("", "docs/**", false)]
    [InlineData("pages/[id].md", "pages/[[]id[]].md", true)]
    [InlineData("b.txt", "[!a].txt", true)]
    [InlineData("a.txt", "[!a].txt", false)]
    [InlineData("^.txt", "[^a].txt", true)]
    [InlineData("a.txt", "[^a].txt", true)]
    [InlineData("b.txt", "[^a].txt", false)]
    public void GlobMatchNormalizesAndEvaluatesPatterns(string relativePath, string pattern, bool expected)
    {
        string normalizedPath = relativePath.Replace('\\', '/');
        bool actual = PathRuleMatcher.GlobMatch(
            normalizedRelativePath: normalizedPath,
            normalizedPattern: pattern);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("Write", "docs/guide/api.md", true)]
    [InlineData("Read", "notes/weekly.md", true)]
    [InlineData("Edit", "DOCS/GUIDE/API.MD", true)]
    [InlineData("Write", "docs/guide/api.txt", false)]
    [InlineData("Read", "other/config/app.yaml", false)]
    public void ClaudePostToolUseFileToolsMatchAndRespectRepoBoundary(
        string toolName,
        string relativePath,
        bool shouldInject)
    {
        string repoRoot = CreateTempRepo(includeBrokenRule: false);
        try
        {
            HashSet<string> before = SnapshotRepoPaths(repoRoot);
            string fullPath = Path.Combine(repoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
            string payload = CreateClaudeFileEvent(NewSessionId(), repoRoot, fullPath, toolName);

            (int exitCode, string stdout, string _) = RunHook(repoRoot, "claude", payload);

            Assert.Equal(Program.ExitSuccess, exitCode);
            if (shouldInject)
            {
                string context = ExtractAdditionalContext(stdout, "PostToolUse");
                Assert.Contains(DocsBody, context, StringComparison.Ordinal);
            }
            else
            {
                Assert.Equal(string.Empty, stdout.Trim());
            }

            Assert.Equal(before, SnapshotRepoPaths(repoRoot));
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Fact]
    public void ClaudePostToolUseInjectsMatchingRuleOnFileAndCommand()
    {
        string repoRoot = CreateTempRepo(includeBrokenRule: false);
        try
        {
            HashSet<string> before = SnapshotRepoPaths(repoRoot);
            string filePayload = CreateClaudeFileEvent(
                NewSessionId(),
                repoRoot,
                Path.Combine(repoRoot, "docs", "guide", "api.md"),
                "Edit");

            (int fileExit, string fileOut, string _) = RunHook(repoRoot, "claude", filePayload);
            Assert.Equal(Program.ExitSuccess, fileExit);
            Assert.Contains(DocsBody, ExtractAdditionalContext(fileOut, "PostToolUse"), StringComparison.Ordinal);

            string bashPayload = CreateClaudeBashEvent(NewSessionId(), repoRoot, "cat docs/guide/api.md");
            (int bashExit, string bashOut, string _) = RunHook(repoRoot, "claude", bashPayload);
            Assert.Equal(Program.ExitSuccess, bashExit);
            Assert.Contains(DocsBody, ExtractAdditionalContext(bashOut, "PostToolUse"), StringComparison.Ordinal);

            Assert.Equal(before, SnapshotRepoPaths(repoRoot));
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Fact]
    public void CodexPreToolUseInjectsOnBashAndApplyPatch()
    {
        string repoRoot = CreateTempRepo(includeBrokenRule: false);
        try
        {
            string bashPayload = CreateCodexEvent(NewSessionId(), repoRoot, "Bash", "cat docs/guide/api.md");
            (int bashExit, string bashOut, string _) = RunHook(repoRoot, "codex", bashPayload);
            Assert.Equal(Program.ExitSuccess, bashExit);
            Assert.Contains(DocsBody, ExtractAdditionalContext(bashOut, "PreToolUse"), StringComparison.Ordinal);

            string patch = "*** Begin Patch\n*** Add File: docs/guide/added.md\n*** End Patch\n";
            string patchPayload = CreateCodexEvent(NewSessionId(), repoRoot, "apply_patch", patch);
            (int patchExit, string patchOut, string _) = RunHook(repoRoot, "codex", patchPayload);
            Assert.Equal(Program.ExitSuccess, patchExit);
            Assert.Contains(DocsBody, ExtractAdditionalContext(patchOut, "PreToolUse"), StringComparison.Ordinal);
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Fact]
    public void AntigravityDefersInjectionToPreInvocationAndResetsOnSessionStart()
    {
        string repoRoot = CreateTempRepo(includeBrokenRule: false);
        try
        {
            string conversationId = $"agy-{NewSessionId()}";
            string postFile = CreateAntigravityFileEvent(
                conversationId,
                repoRoot,
                "read_file",
                Path.Combine(repoRoot, "docs", "guide", "api.md"));
            string preInvocation = JsonSerializer.Serialize(new
            {
                conversationId = conversationId,
                hookEventName = "PreInvocation",
                cwd = repoRoot,
            });
            string sessionStart = JsonSerializer.Serialize(new
            {
                conversationId = conversationId,
                hookEventName = "SessionStart",
                cwd = repoRoot,
            });

            (int postExit, string postOut, string _) = RunHook(repoRoot, "antigravity", postFile);
            Assert.Equal(Program.ExitSuccess, postExit);
            Assert.Equal("{}", postOut.Trim());

            (int preExit1, string preOut1, string _) = RunHook(repoRoot, "antigravity", preInvocation);
            Assert.Equal(Program.ExitSuccess, preExit1);
            Assert.Contains(DocsBody, ExtractAntigravityMessage(preOut1), StringComparison.Ordinal);

            (int preExit2, string preOut2, string _) = RunHook(repoRoot, "antigravity", preInvocation);
            Assert.Equal(Program.ExitSuccess, preExit2);
            Assert.Equal("{}", preOut2.Trim());

            (int startExit, string _, string _) = RunHook(repoRoot, "antigravity", sessionStart);
            Assert.Equal(Program.ExitSuccess, startExit);

            (int postExit2, string postOut2, string _) = RunHook(repoRoot, "antigravity", postFile);
            Assert.Equal(Program.ExitSuccess, postExit2);
            Assert.Equal("{}", postOut2.Trim());

            (int preExit3, string preOut3, string _) = RunHook(repoRoot, "antigravity", preInvocation);
            Assert.Equal(Program.ExitSuccess, preExit3);
            Assert.Contains(DocsBody, ExtractAntigravityMessage(preOut3), StringComparison.Ordinal);

            string runCmdConversation = $"agy-{NewSessionId()}";
            string postCmd = JsonSerializer.Serialize(new
            {
                conversationId = runCmdConversation,
                hookEventName = "PostToolUse",
                cwd = repoRoot,
                toolCall = new
                {
                    id = "call-2",
                    name = "run_command",
                    args = new { CommandLine = "python -c pass; ls docs/" },
                },
            });
            string preCmd = JsonSerializer.Serialize(new
            {
                conversationId = runCmdConversation,
                hookEventName = "PreInvocation",
                cwd = repoRoot,
            });

            (int cmdPostExit, string cmdPostOut, string _) = RunHook(repoRoot, "antigravity", postCmd);
            Assert.Equal(Program.ExitSuccess, cmdPostExit);
            Assert.Equal("{}", cmdPostOut.Trim());

            (int cmdPreExit, string cmdPreOut, string _) = RunHook(repoRoot, "antigravity", preCmd);
            Assert.Equal(Program.ExitSuccess, cmdPreExit);
            Assert.Contains(DocsBody, ExtractAntigravityMessage(cmdPreOut), StringComparison.Ordinal);
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Fact]
    public void SessionDeduplicatesAndIsolatesSubagentState()
    {
        string repoRoot = CreateTempRepo(includeBrokenRule: false);
        try
        {
            string session = NewSessionId();
            string docsEvent = CreateClaudeFileEvent(session, repoRoot, Path.Combine(repoRoot, "docs", "guide", "api.md"), "Write");
            string notesEvent = CreateClaudeFileEvent(session, repoRoot, Path.Combine(repoRoot, "notes", "weekly.md"), "Write");
            string configEvent = CreateClaudeFileEvent(session, repoRoot, Path.Combine(repoRoot, "config", "app.yaml"), "Write");

            (int firstExit, string firstOut, string _) = RunHook(repoRoot, "claude", docsEvent);
            Assert.Equal(Program.ExitSuccess, firstExit);
            Assert.Contains(DocsBody, ExtractAdditionalContext(firstOut, "PostToolUse"), StringComparison.Ordinal);

            (int secondExit, string secondOut, string _) = RunHook(repoRoot, "claude", notesEvent);
            Assert.Equal(Program.ExitSuccess, secondExit);
            Assert.Equal(string.Empty, secondOut.Trim());

            (int thirdExit, string thirdOut, string _) = RunHook(repoRoot, "claude", configEvent);
            Assert.Equal(Program.ExitSuccess, thirdExit);
            Assert.Contains(ConfigBody, ExtractAdditionalContext(thirdOut, "PostToolUse"), StringComparison.Ordinal);

            string subSession = NewSessionId();
            string subagentEvent = CreateClaudeFileEvent(
                subSession,
                repoRoot,
                Path.Combine(repoRoot, "docs", "guide", "api.md"),
                "Write",
                agentId: "seat-1");
            string mainEvent = CreateClaudeFileEvent(
                subSession,
                repoRoot,
                Path.Combine(repoRoot, "docs", "guide", "api.md"),
                "Write");

            (int sub1Exit, string sub1Out, string _) = RunHook(repoRoot, "claude", subagentEvent);
            Assert.Equal(Program.ExitSuccess, sub1Exit);
            Assert.Contains(DocsBody, ExtractAdditionalContext(sub1Out, "PostToolUse"), StringComparison.Ordinal);

            (int sub2Exit, string sub2Out, string _) = RunHook(repoRoot, "claude", subagentEvent);
            Assert.Equal(Program.ExitSuccess, sub2Exit);
            Assert.Equal(string.Empty, sub2Out.Trim());

            (int mainExit, string mainOut, string _) = RunHook(repoRoot, "claude", mainEvent);
            Assert.Equal(Program.ExitSuccess, mainExit);
            Assert.Contains(DocsBody, ExtractAdditionalContext(mainOut, "PostToolUse"), StringComparison.Ordinal);

            string compactStart = CreateSessionStartEvent(subSession, repoRoot, "compact");
            (int compactExit, string _, string _) = RunHook(repoRoot, "claude", compactStart);
            Assert.Equal(Program.ExitSuccess, compactExit);

            (int subAfterExit, string subAfterOut, string _) = RunHook(repoRoot, "claude", subagentEvent);
            Assert.Equal(Program.ExitSuccess, subAfterExit);
            Assert.Contains(DocsBody, ExtractAdditionalContext(subAfterOut, "PostToolUse"), StringComparison.Ordinal);
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Theory]
    [InlineData("compact", true)]
    [InlineData("startup", true)]
    [InlineData("clear", true)]
    [InlineData("resume", false)]
    public void SessionStartControlsReinjectionBySource(string source, bool reinjects)
    {
        string repoRoot = CreateTempRepo(includeBrokenRule: false);
        try
        {
            string session = NewSessionId();
            string fileEvent = CreateClaudeFileEvent(
                session,
                repoRoot,
                Path.Combine(repoRoot, "docs", "guide", "api.md"),
                "Write");

            (int firstExit, string firstOut, string _) = RunHook(repoRoot, "claude", fileEvent);
            Assert.Equal(Program.ExitSuccess, firstExit);
            Assert.Contains(DocsBody, ExtractAdditionalContext(firstOut, "PostToolUse"), StringComparison.Ordinal);

            string startEvent = CreateSessionStartEvent(session, repoRoot, source);
            (int startExit, string _, string _) = RunHook(repoRoot, "claude", startEvent);
            Assert.Equal(Program.ExitSuccess, startExit);

            (int afterExit, string afterOut, string _) = RunHook(repoRoot, "claude", fileEvent);
            Assert.Equal(Program.ExitSuccess, afterExit);
            if (reinjects)
            {
                Assert.Contains(DocsBody, ExtractAdditionalContext(afterOut, "PostToolUse"), StringComparison.Ordinal);
            }
            else
            {
                Assert.Equal(string.Empty, afterOut.Trim());
            }
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Fact]
    public void MalformedInputAndInvalidRuleFilesFailOpenWithZeroExit()
    {
        string repoRoot = CreateTempRepo(includeBrokenRule: true);
        try
        {
            (int badJsonExit, string badJsonOut, string _) = RunHook(repoRoot, "claude", "not json at all");
            Assert.Equal(Program.ExitSuccess, badJsonExit);
            Assert.Equal(string.Empty, badJsonOut.Trim());

            string fileEvent = CreateClaudeFileEvent(
                NewSessionId(),
                repoRoot,
                Path.Combine(repoRoot, "docs", "guide", "api.md"),
                "Write");
            (int exitCode, string stdout, string stderr) = RunHook(repoRoot, "claude", fileEvent);

            Assert.Equal(Program.ExitSuccess, exitCode);
            Assert.Contains(DocsBody, ExtractAdditionalContext(stdout, "PostToolUse"), StringComparison.Ordinal);
            Assert.DoesNotContain(BrokenBody, stdout, StringComparison.Ordinal);
            Assert.False(string.IsNullOrWhiteSpace(stderr));
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Fact]
    public void EveryRepoRuleFileFitsContextBudget()
    {
        string repoRoot = Program.ResolveRepoRoot();
        string rulesDir = Path.Combine(repoRoot, PathRuleMatcher.RulesRelativeDir.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(Directory.Exists(rulesDir), $"ルールディレクトリがありません: {rulesDir}");

        StringWriter stderr = new StringWriter();
        IReadOnlyList<PathRuleEntry> entries = PathRuleMatcher.LoadValidRules(repoRoot, stderr);
        Assert.Equal(string.Empty, stderr.ToString().Trim());

        List<string> ruleFiles = new List<string>();
        foreach (string file in Directory.EnumerateFiles(rulesDir, "*.md", SearchOption.TopDirectoryOnly))
        {
            if (!string.Equals(Path.GetFileName(file), "README.md", StringComparison.OrdinalIgnoreCase))
            {
                ruleFiles.Add(file);
            }
        }

        Assert.Equal(ruleFiles.Count, entries.Count);

        foreach (PathRuleEntry entry in entries)
        {
            int byteCount = Encoding.UTF8.GetByteCount(entry.Body);
            Assert.True(
                byteCount <= RuleConstants.RuleMaxBytes,
                $"ルール {entry.NormalizedKey} が RuleMaxBytes ({RuleConstants.RuleMaxBytes}) を超過: {byteCount} bytes");
        }
    }

    // 一致パターンは定義順・元の表記で並ぶことを確かめるため、Api-Area.md では並べ替えると順番が変わる大文字混じりの glob を定義している。
    [Theory]
    [InlineData("docs/guide/api.md", ".agents/rules/Api-Area.md: docs/guide/*.md, Docs/**/*.MD|.agents/rules/docs-area.md: docs/**/*.md")]
    [InlineData(".\\DOCS\\work\\..\\guide\\api.md", ".agents/rules/Api-Area.md: docs/guide/*.md, Docs/**/*.MD|.agents/rules/docs-area.md: docs/**/*.md")]
    [InlineData("src/Editor/Foo.cs", ".agents/rules/Api-Area.md: src/**/*.cs")]
    [InlineData("config/app.yaml", ".agents/rules/config-area.md: config/**/*.yaml")]
    [InlineData("<repo>/notes/weekly.md", ".agents/rules/docs-area.md: notes/**/*.md")]
    public void RunRulesListsMatchedRulesWithoutTouchingHookStateOrRepo(string path, string expectedLines)
    {
        string repoRoot = CreateTempRepo(includeBrokenRule: false);
        HookStateStore store = new HookStateStore();
        string contextKey = $"run-rules-test-{Guid.NewGuid():N}";
        try
        {
            WriteMixedCaseApiRule(repoRoot);
            string docsRuleKey = FindRuleKey(repoRoot, "docs-area.md");
            store.Save(
                contextKey,
                new HookState(
                    new HashSet<string>(StringComparer.Ordinal) { docsRuleKey },
                    Array.Empty<string>(),
                    Array.Empty<string>()));
            string stateFile = Path.Combine(Path.GetTempPath(), "automation-hook-state", contextKey + ".json");
            Assert.True(File.Exists(stateFile), $"テスト用の既読状態ファイルがありません: {stateFile}");
            string stateContentBefore = File.ReadAllText(stateFile);
            DateTime stateWriteTimeBefore = File.GetLastWriteTimeUtc(stateFile);
            HashSet<string> repoBefore = SnapshotRepoPaths(repoRoot);

            (int exitCode, string stdout, string _) = RunRules(repoRoot, ResolveRepoPlaceholder(repoRoot, path));

            Assert.Equal(Program.ExitSuccess, exitCode);
            Assert.Equal(expectedLines.Split('|'), ReadLines(stdout));
            Assert.Equal(repoBefore, SnapshotRepoPaths(repoRoot));
            Assert.Equal(stateContentBefore, File.ReadAllText(stateFile));
            Assert.Equal(stateWriteTimeBefore, File.GetLastWriteTimeUtc(stateFile));
        }
        finally
        {
            store.Reset(contextKey, includeSubagents: false);
            DeleteDirectorySafe(repoRoot);
        }
    }

    [Fact]
    public void RunRulesPrintsNothingForNoMatchAndPrefixesPathsWhenSeveralAreGiven()
    {
        string repoRoot = CreateTempRepo(includeBrokenRule: false);
        try
        {
            WriteMixedCaseApiRule(repoRoot);

            (int singleExit, string singleOut, string _) = RunRules(repoRoot, "src/main.py");
            Assert.Equal(Program.ExitSuccess, singleExit);
            Assert.Equal(string.Empty, singleOut);

            (int noneExit, string noneOut, string _) = RunRules(repoRoot, "src/main.py", "docs/guide/api.txt");
            Assert.Equal(Program.ExitSuccess, noneExit);
            Assert.Equal(string.Empty, noneOut);

            (int multiExit, string multiOut, string _) = RunRules(
                repoRoot,
                "src/main.py",
                Path.Combine(repoRoot, "docs", "guide", "api.md"),
                "notes/weekly.md",
                "src/Editor/Foo.cs");
            Assert.Equal(Program.ExitSuccess, multiExit);
            Assert.Equal(
                new[]
                {
                    "docs/guide/api.md -> .agents/rules/Api-Area.md: docs/guide/*.md, Docs/**/*.MD",
                    "docs/guide/api.md -> .agents/rules/docs-area.md: docs/**/*.md",
                    "notes/weekly.md -> .agents/rules/docs-area.md: notes/**/*.md",
                    "src/Editor/Foo.cs -> .agents/rules/Api-Area.md: src/**/*.cs",
                },
                ReadLines(multiOut));
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    // frontmatter 不正や不正 glob パターンが混在していても、複数パス照合で正常ルールは表示され、不正ルールごとの警告が 1 回だけ出ることを確かめる。
    [Fact]
    public void RunRulesWarnsOncePerBrokenRuleAndStillMatchesValidRulesAcrossMultiplePaths()
    {
        string repoRoot = CreateTempRepo(includeBrokenRule: true);
        try
        {
            WriteMixedCaseApiRule(repoRoot);
            WriteUtf8(
                Path.Combine(repoRoot, ".agents", "rules", "invalid-pattern.md"),
                "---\npaths:\n  - ../outside/**\n---\n\nINVALID-PATTERN-MARKER\n");

            (int exitCode, string stdout, string stderr) = RunRules(
                repoRoot,
                "docs/guide/api.md",
                "notes/weekly.md",
                "src/Editor/Foo.cs");

            Assert.Equal(Program.ExitSuccess, exitCode);
            Assert.Equal(
                new[]
                {
                    "docs/guide/api.md -> .agents/rules/Api-Area.md: docs/guide/*.md, Docs/**/*.MD",
                    "docs/guide/api.md -> .agents/rules/docs-area.md: docs/**/*.md",
                    "notes/weekly.md -> .agents/rules/docs-area.md: notes/**/*.md",
                    "src/Editor/Foo.cs -> .agents/rules/Api-Area.md: src/**/*.cs",
                },
                ReadLines(stdout));

            List<string> stderrLines = ReadLines(stderr);
            Assert.Single(stderrLines.FindAll(line => line.Contains("broken.md", StringComparison.Ordinal)));
            Assert.Single(stderrLines.FindAll(line => line.Contains("invalid-pattern.md", StringComparison.Ordinal)));
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    // Windows のドライブ省略パス（未作成ファイル含む）と、Unix（Linux / macOS）の大小文字違い別ディレクトリが意図どおりに判定されることを確かめる。
    [Fact]
    public void RunRulesHandlesDriveRelativeRootOnWindowsAndCaseSensitiveOutsideOnUnix()
    {
        string repoRoot = CreateTempRepo(includeBrokenRule: false);
        try
        {
            WriteMixedCaseApiRule(repoRoot);

            if (OperatingSystem.IsWindows())
            {
                string originalCwd = Environment.CurrentDirectory;
                try
                {
                    Environment.CurrentDirectory = repoRoot;
                    string fullRepoRoot = Path.GetFullPath(repoRoot);
                    string driveRoot = Path.GetPathRoot(fullRepoRoot)!;
                    string driveRelativePath = "\\" + Path.Combine(fullRepoRoot[driveRoot.Length..], "src", "Editor", "Foo.cs");
                    string fullVirtualPath = Path.Combine(fullRepoRoot, "src", "Editor", "Foo.cs");

                    (int relExit, string relOut, string _) = RunRules(fullRepoRoot, driveRelativePath);
                    (int fullExit, string fullOut, string _) = RunRules(fullRepoRoot, fullVirtualPath);

                    Assert.Equal(Program.ExitSuccess, relExit);
                    Assert.Equal(Program.ExitSuccess, fullExit);
                    Assert.Equal(fullOut, relOut);
                    Assert.Equal(new[] { ".agents/rules/Api-Area.md: src/**/*.cs" }, ReadLines(relOut));
                }
                finally
                {
                    Environment.CurrentDirectory = originalCwd;
                }
            }
            else
            {
                string flippedRoot = Path.Combine(
                    Path.GetDirectoryName(repoRoot)!,
                    Path.GetFileName(repoRoot)!.ToUpperInvariant());
                Assert.NotEqual(repoRoot, flippedRoot, StringComparer.Ordinal);

                (int exitCode, string stdout, string stderr) = RunRules(repoRoot, Path.Combine(flippedRoot, "src", "Editor", "Foo.cs"));
                Assert.Equal(Program.ExitFailure, exitCode);
                Assert.Equal(string.Empty, stdout);
                Assert.False(string.IsNullOrWhiteSpace(stderr));
            }
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    // ドライブ直下ルート境界と大小文字を区別するルート比較が破綻しないことを確かめる。
    [Fact]
    public void TryResolveRepoRelativePathRespectsRootBoundaryAndCaseSensitivity()
    {
        string rootDir = Path.GetPathRoot(Path.GetTempPath())!;
        string nestedUnderRoot = Path.Combine(rootDir, "src", "Editor", "Foo.cs");

        Assert.True(RunCommand.TryResolveRepoRelativePath(rootDir, nestedUnderRoot, out string relativeUnderRoot));
        Assert.Equal("src/Editor/Foo.cs", relativeUnderRoot);

        Assert.True(RunCommand.TryResolveRepoRelativePath(rootDir, rootDir, out string relativeAtRoot));
        Assert.Equal(string.Empty, relativeAtRoot);

        if (OperatingSystem.IsWindows())
        {
            string otherDrivePath = OtherDriveVirtualPath(rootDir);
            Assert.False(RunCommand.TryResolveRepoRelativePath(rootDir, otherDrivePath, out _));
        }

        string sampleRoot = Path.Combine(rootDir, "work", "project-alpha");
        string differentCaseTarget = Path.Combine(rootDir, "work", "PROJECT-ALPHA", "src", "Foo.cs");
        Assert.False(RunCommand.TryResolveRepoRelativePath(
            sampleRoot,
            differentCaseTarget,
            out _,
            pathComparison: StringComparison.Ordinal));
    }

    public static TheoryData<string[]> InvalidRulesArguments => new TheoryData<string[]>
    {
        new string[0],
        new[] { "" },
        new[] { "   " },
        new[] { "../outside/file.md" },
        new[] { "<outside>" },
        new[] { "docs/guide/api.md", "../outside/file.md" },
        new[] { "<outside>", "docs/guide/api.md" },
        new[] { "docs/guide/api.md", "" },
        new[] { "docs/guide/api.md", "<other-drive>" },
    };

    // 有効パスが先に来ても、その一致結果を出力してから失敗することがないよう、stdout が完全に空であることを確かめる。
    [Theory]
    [MemberData(nameof(InvalidRulesArguments))]
    public void RunRulesRejectsMissingBlankOrOutsidePathsBeforeAnyOutput(string[] paths)
    {
        string repoRoot = CreateTempRepo(includeBrokenRule: false);
        try
        {
            string outsidePath = Path.Combine(Path.GetTempPath(), $"automation-rules-outside-{Guid.NewGuid():N}", "file.md");
            string otherDrivePath = OtherDriveVirtualPath(repoRoot);
            string[] resolved = Array.ConvertAll(
                paths,
                p =>
                {
                    if (p == "<outside>")
                    {
                        return outsidePath;
                    }

                    return p == "<other-drive>" ? otherDrivePath : p;
                });

            (int exitCode, string stdout, string stderr) = RunRules(repoRoot, resolved);

            Assert.Equal(Program.ExitFailure, exitCode);
            Assert.Equal(string.Empty, stdout);
            Assert.False(string.IsNullOrWhiteSpace(stderr));
        }
        finally
        {
            DeleteDirectorySafe(repoRoot);
        }
    }

    private static (int ExitCode, string Stdout, string Stderr) RunRules(string repoRoot, params string[] paths)
    {
        StringWriter stdout = new StringWriter();
        StringWriter stderr = new StringWriter();

        string[] args = new string[paths.Length + 1];
        args[0] = "rules";
        paths.CopyTo(args, 1);

        int exitCode = RunCommand.Run(repoRoot, args, stdout, stderr);
        return (exitCode, stdout.ToString(), stderr.ToString());
    }

    private static string ResolveRepoPlaceholder(string repoRoot, string path)
    {
        const string placeholder = "<repo>/";
        return path.StartsWith(placeholder, StringComparison.Ordinal)
            ? Path.Combine(repoRoot, path[placeholder.Length..].Replace('/', Path.DirectorySeparatorChar))
            : path;
    }

    private static List<string> ReadLines(string text)
    {
        List<string> lines = new List<string>();
        using StringReader reader = new StringReader(text);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            lines.Add(line);
        }

        return lines;
    }

    private static void WriteMixedCaseApiRule(string repoRoot)
    {
        WriteUtf8(
            Path.Combine(repoRoot, ".agents", "rules", "Api-Area.md"),
            "---\npaths:\n  - docs/guide/*.md\n  - src/**/*.cs\n  - Docs/**/*.MD\n---\n\nAPI-RULE-MARKER\n");
    }

    private static string FindRuleKey(string repoRoot, string ruleFileName)
    {
        IReadOnlyList<PathRuleEntry> entries = PathRuleMatcher.LoadValidRules(repoRoot, new StringWriter());
        return Assert.Single(
            entries,
            entry => string.Equals(Path.GetFileName(entry.NormalizedKey), ruleFileName, StringComparison.OrdinalIgnoreCase))
            .NormalizedKey;
    }

    // Windows では repoRoot と別のドライブ文字、それ以外の OS ではリポジトリ外の絶対パスを返す。どちらも存在しない仮想パス。
    private static string OtherDriveVirtualPath(string repoRoot)
    {
        if (!OperatingSystem.IsWindows())
        {
            return $"/automation-rules-other-drive-{Guid.NewGuid():N}/outside/file.cs";
        }

        char repoDrive = char.ToUpperInvariant(Path.GetPathRoot(Path.GetFullPath(repoRoot))![0]);
        char otherDrive = repoDrive == 'Z' ? 'Y' : 'Z';
        return $"{otherDrive}:\\outside\\file.cs";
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

    private static string ExtractAntigravityMessage(string stdout)
    {
        JsonNode? root = JsonNode.Parse(stdout);
        string? message = root?["injectSteps"]?[0]?["systemMessage"]?["systemMessage"]?.GetValue<string>();
        Assert.NotNull(message);
        return message;
    }

    private static string CreateClaudeFileEvent(
        string sessionId,
        string repoRoot,
        string filePath,
        string toolName,
        string? agentId = null)
    {
        Dictionary<string, object?> payload = new Dictionary<string, object?>
        {
            ["session_id"] = sessionId,
            ["cwd"] = repoRoot,
            ["hook_event_name"] = "PostToolUse",
            ["tool_name"] = toolName,
            ["tool_input"] = new Dictionary<string, string> { ["file_path"] = filePath },
        };

        if (!string.IsNullOrWhiteSpace(agentId))
        {
            payload["agent_id"] = agentId;
        }

        return JsonSerializer.Serialize(payload);
    }

    private static string CreateClaudeBashEvent(string sessionId, string repoRoot, string command)
    {
        return JsonSerializer.Serialize(new
        {
            session_id = sessionId,
            cwd = repoRoot,
            hook_event_name = "PostToolUse",
            tool_name = "Bash",
            tool_input = new { command = command },
        });
    }

    private static string CreateCodexEvent(string sessionId, string repoRoot, string toolName, string command)
    {
        return JsonSerializer.Serialize(new
        {
            session_id = sessionId,
            cwd = repoRoot,
            hook_event_name = "PreToolUse",
            tool_name = toolName,
            tool_input = new { command = command },
            turn_id = "turn-1",
            tool_use_id = "call-1",
        });
    }

    private static string CreateSessionStartEvent(string sessionId, string repoRoot, string source)
    {
        return JsonSerializer.Serialize(new
        {
            session_id = sessionId,
            cwd = repoRoot,
            hook_event_name = "SessionStart",
            source = source,
        });
    }

    private static string CreateAntigravityFileEvent(
        string conversationId,
        string repoRoot,
        string toolName,
        string filePath)
    {
        return JsonSerializer.Serialize(new
        {
            conversationId = conversationId,
            hookEventName = "PostToolUse",
            cwd = repoRoot,
            toolCall = new
            {
                id = "call-1",
                name = toolName,
                args = new { Path = filePath },
            },
        });
    }

    private static string CreateTempRepo(bool includeBrokenRule)
    {
        string root = Path.Combine(Path.GetTempPath(), $"automation-rules-tests-{Guid.NewGuid():N}");
        string rulesDir = Path.Combine(root, ".agents", "rules");
        Directory.CreateDirectory(rulesDir);

        string contextPath = Path.Combine(root, ContextReader.ContextRelativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(contextPath)!);
        WriteUtf8(contextPath, "# Fixture context\n");

        WriteUtf8(
            Path.Combine(rulesDir, "docs-area.md"),
            "---\npaths:\n  - docs/**/*.md\n  - notes/**/*.md\ndescription: docs house rules\n---\n\n" + DocsBody + "\n");
        WriteUtf8(
            Path.Combine(rulesDir, "config-area.md"),
            "---\npaths:\n  - config/**/*.yaml\n---\n\n" + ConfigBody + "\n");

        if (includeBrokenRule)
        {
            WriteUtf8(
                Path.Combine(rulesDir, "broken.md"),
                "---\ndescription: broken\n---\n\n" + BrokenBody + "\n");
        }

        foreach (string relative in ExistingFixtureFiles)
        {
            string fullPath = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            WriteUtf8(fullPath, $"fixture content for {relative}\n");
        }

        return root;
    }

    private static HashSet<string> SnapshotRepoPaths(string root)
    {
        HashSet<string> paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (string entry in Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories))
        {
            paths.Add(Path.GetRelativePath(root, entry).Replace('\\', '/'));
        }

        return paths;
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
