using System.Diagnostics;
using System.Text;
using System.Xml.Linq;
using Automation.Commands;
using Automation.Lint;
using Xunit;

namespace Automation.Tests;

[Collection("HookState")]
public sealed class SharedLintTests : IDisposable
{
    private const string CSharpConfig = """{"csharp":["src"]}""";
    private const string Unbraced = "if (ready) Send();\n";
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("automation-shared-lint-");
    private readonly string _repoRoot;

    public SharedLintTests()
    {
        _repoRoot = _temp.CreateSubdirectory("repo").FullName;
        Directory.CreateDirectory(Path.Combine(_repoRoot, ".agents", "skills"));
        WriteUtf8(relativePath: ".agents/context/project-context.md", content: "# Fixture context\n");
    }

    public void Dispose()
    {
        _temp.Delete(recursive: true);
    }

    [Theory]
    [InlineData("if (ready) Send();", "if (ready) { Send(); }", true)]
    [InlineData("while (ready) Send();", "while (ready) { Send(); }", false)]
    [InlineData("for (int i = 0; i < 3; i++) Send();", "for (int i = 0; i < 3; i++) { Send(); }", false)]
    [InlineData("foreach (char c in text) Send();", "foreach (char c in text) { Send(); }", true)]
    [InlineData("if (a) A(); else if (b) B(); else C();", "if (a) { A(); } else if (b) { B(); } else { C(); }", false)]
    [InlineData("if (a) if (b) B(); else C();", "if (a) { if (b) { B(); } else { C(); } }", false)]
    [InlineData("if (a) { if (b) B(); }", "if (a) { if (b) { B(); } }", true)]
    [InlineData("if (a) B(); // keep", "if (a) { B(); // keep }", false)]
    public void FixOnlyAddsMissingBlocksAndConverges(string statement, string expected, bool bom)
    {
        WriteUtf8(relativePath: ".agents/lint.json", content: CSharpConfig);
        string newline = bom ? "\r\n" : "\n";
        string prefix = "string text = \"if (ready) Send();\";" + newline + "// while (ready) Stop();" + newline;
        string path = WriteUtf8(relativePath: "src/Send.cs", content: prefix + statement + newline, bom: bom);
        byte[] original = File.ReadAllBytes(path);

        string violations = Run(Program.ExitFailure, "lint");
        Assert.Contains("src/Send.cs:3 [CSharpBraces] ", violations, StringComparison.Ordinal);
        Assert.Equal(original, File.ReadAllBytes(path));

        Assert.Contains("src/Send.cs", Run(Program.ExitSuccess, "fix"), StringComparison.Ordinal);
        byte[] saved = File.ReadAllBytes(path);
        string source = File.ReadAllText(path);
        Assert.Equal(bom, saved.AsSpan().StartsWith(Encoding.UTF8.Preamble));
        Assert.Equal(source.ReplaceLineEndings(newline), source);
        Assert.StartsWith(prefix, source, StringComparison.Ordinal);
        Assert.Equal(expected, source[prefix.Length..].ReplaceLineEndings(""), ignoreAllWhiteSpace: true);

        Assert.Empty(Run(Program.ExitSuccess, "lint"));
        Assert.Empty(Run(Program.ExitSuccess, "fix"));
        Assert.Equal(saved, File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData("Send(); Stop();", "CSharpStatements")]
    [InlineData("int n = a ? 1 : b ? 2 : 3;", "CSharpConditional")]
    [InlineData("int n = count switch { _ => 0 };", "CSharpSwitch")]
    public void FixReportsRemainingViolationsAfterAddingBraces(string statement, string rule)
    {
        WriteUtf8(relativePath: ".agents/lint.json", content: CSharpConfig);
        string source = $$"""
            class Sender
            {
                void Run()
                {
                    if (ready) Send();
                    {{statement}}
                }
            }
            """;
        string path = WriteUtf8(relativePath: "src/Send.cs", content: source);

        string remaining = Run(Program.ExitFailure, "fix");

        Assert.Contains($"[{rule}]", remaining, StringComparison.Ordinal);
        Assert.DoesNotContain("[CSharpBraces]", remaining, StringComparison.Ordinal);
        Assert.Contains(statement, File.ReadAllText(path), StringComparison.Ordinal);
        Assert.DoesNotContain("[CSharpBraces]", Run(Program.ExitFailure, "lint"), StringComparison.Ordinal);
    }

    [Fact]
    public void QuickLintOnlyReportsSingleFileRulesAndNeverWrites()
    {
        WriteUtf8(relativePath: ".agents/lint.json", content: """{"csharp":["Assets"],"unity":true}""");
        string path = WriteUtf8(relativePath: "Assets/First.cs", content: Unbraced);
        WriteUtf8(relativePath: "Assets/Bad.asmdef", content: "{}");

        var findings = LintRunner.RunQuick(_repoRoot, ["Assets/First.cs", "Assets/Bad.asmdef"]);

        Assert.Contains(findings, v => v.RuleId == "CSharpBraces");
        Assert.Contains(findings, v => v.RuleId == "UnityAsmdef");
        Assert.DoesNotContain(findings, v => v.RuleId == "UnityMeta");
        Assert.Equal(Unbraced, File.ReadAllText(path));
    }

    [Theory]
    [InlineData("class C { void M(bool ready) {\nif (ready)\n#if EDITOR\n    Draw();\n#else\n    Run();\n#endif\n} void Draw() {} void Run() {} }")]
    [InlineData("class C { void M(bool a, bool b) {\nif (a)\n    if (b)\n        Draw();\n#if EDITOR\n    else\n        Run();\n#endif\n} void Draw() {} void Run() {} }")]
    public void FixStopsWhenAConditionalDirectiveSplitsTheBody(string source)
    {
        string first = WriteUtf8(relativePath: "src/First.cs", content: "class F { void M(bool ready) { " + Unbraced + "} void Send() {} }");
        string second = WriteProject(source, defineConstants: "EDITOR");

        Run(Program.ExitFailure, "fix");
        Assert.Equal(source, File.ReadAllText(second));

        Run(Program.ExitFailure, "fix", "--project", "Game.csproj");
        Assert.Contains("if (ready) Send();", File.ReadAllText(first), StringComparison.Ordinal);
        Assert.Equal(source, File.ReadAllText(second));
    }

    [Fact]
    public void ProjectSymbolsAreUsedForStyleInspectionAndBraceFixes()
    {
        const string source = """
            class EditorView
            {
                void Draw() { }
                void OnGUI(bool open)
                {
            #if UNITY_EDITOR
                    if (open) Draw();
            #endif
                }
            }
            """;
        string path = WriteProject(source, defineConstants: "UNITY_EDITOR");
        Assert.Empty(Run(Program.ExitSuccess, "lint"));

        Assert.Contains("[CSharpBraces]", Run(Program.ExitFailure, "lint", "--project", "Game.csproj"), StringComparison.Ordinal);
        Assert.Contains("src/Game.cs", Run(Program.ExitSuccess, "fix", "--project", "Game.csproj"), StringComparison.Ordinal);
        Assert.Equal(
            source.Replace("if (open) Draw();", "if (open) { Draw(); }").ReplaceLineEndings(" "),
            File.ReadAllText(path).ReplaceLineEndings(" "),
            ignoreAllWhiteSpace: true);
        Assert.Empty(Run(Program.ExitSuccess, "lint", "--project", "Game.csproj"));
    }

    [Theory]
    [InlineData("7.1", "Blend(1, 2, value);", "Match(1, false);")]
    [InlineData("7.2", "Blend(start: 1, end: 2, value);", "Match(1, false);")]
    [InlineData("9.0", "Blend(start: 1, end: 2, value);", "Match(1, false);")]
    [InlineData("13.0", "Blend(start: 1, end: 2, value);", "Match(1, false);")]
    [InlineData("14.0", "Blend(start: 1, end: 2, value);", "Match(count: 1, strict: false);")]
    public void LanguageVersionControlsNonTrailingNamesAndExpressionTrees(
        string langVersion,
        string expectedLeadingBlend,
        string expectedExpressionCall)
    {
        const string source = """
            using System;
            using System.Linq.Expressions;
            class Sample
            {
                static bool Match(int count, bool strict) { return strict; }
                static void Blend(int start, int end, int factor) { }
                void Run(int value)
                {
                    Blend(1, 2, value);
                    Blend(value, 1, 2);
                    Expression<Func<bool>> query = () => Match(1, false);
                    Func<bool> plain = () => Match(1, false);
                }
            }
            """;
        string path = WriteProject(source, langVersion: langVersion, includeExpressions: true);

        Run(Program.ExitSuccess, "fix", "--project", "Game.csproj");

        string saved = File.ReadAllText(path);
        Assert.Contains(expectedLeadingBlend, saved, StringComparison.Ordinal);
        Assert.Contains("Blend(value, end: 1, factor: 2);", saved, StringComparison.Ordinal);
        Assert.Contains("Expression<Func<bool>> query = () => " + expectedExpressionCall, saved, StringComparison.Ordinal);
        Assert.Contains("Func<bool> plain = () => Match(count: 1, strict: false);", saved, StringComparison.Ordinal);
        Assert.Empty(Run(Program.ExitSuccess, "lint", "--project", "Game.csproj"));
    }

    [Fact]
    public void ConfigAndExplicitFilesLimitWhichSourcesAreChanged()
    {
        WriteUtf8(relativePath: "src/First.cs", content: Unbraced);
        string second = WriteUtf8(relativePath: "src/Second.cs", content: Unbraced);
        string[] excluded =
        {
            "other/Outside.cs", "src/bin/Build.cs", "src/obj/Build.cs",
            "src/View.g.cs", "src/View.generated.cs", "src/View.designer.cs"
        };
        foreach (string path in excluded)
        {
            WriteUtf8(relativePath: path, content: Unbraced);
        }

        const string generated = "// <auto-generated />\n" + Unbraced;
        string generatedPath = WriteUtf8(relativePath: "src/Generated.cs", content: generated);
        Assert.Empty(Run(Program.ExitSuccess, "lint"));

        WriteUtf8(relativePath: ".agents/lint.json", content: CSharpConfig);
        string targeted = Run(Program.ExitFailure, "lint", "src/First.cs");
        Assert.Contains("src/First.cs:1 [CSharpBraces] ", targeted, StringComparison.Ordinal);
        Assert.DoesNotContain("src/Second.cs", targeted, StringComparison.Ordinal);
        Assert.Contains("src/First.cs", Run(Program.ExitSuccess, "fix", "src/First.cs"), StringComparison.Ordinal);
        Assert.Equal(Unbraced, File.ReadAllText(second));

        Assert.Contains("src/Second.cs", Run(Program.ExitSuccess, "fix"), StringComparison.Ordinal);
        Assert.Equal(generated, File.ReadAllText(generatedPath));
        foreach (string path in excluded)
        {
            Assert.Equal(Unbraced, File.ReadAllText(Path.Combine(_repoRoot, path)));
        }
    }

    [Theory]
    [InlineData("src/Broken.cs")]
    [InlineData("src/InvalidUtf8.cs")]
    [InlineData("src/Missing.cs")]
    [InlineData("../Outside.cs")]
    [InlineData("")]
    public void InvalidTargetLeavesEarlierFilesIntact(string target)
    {
        WriteUtf8(relativePath: ".agents/lint.json", content: CSharpConfig);
        string first = WriteUtf8(relativePath: "src/First.cs", content: Unbraced);
        if (target == "src/Broken.cs")
        {
            WriteUtf8(relativePath: target, content: "if (ready) {");
            Assert.Contains("[CSharpSyntax]", Run(Program.ExitFailure, "lint", target), StringComparison.Ordinal);
        }
        if (target == "src/InvalidUtf8.cs")
        {
            File.WriteAllBytes(Path.Combine(_repoRoot, target), new byte[] { 0xC3, 0x28 });
        }
        if (target == "../Outside.cs")
        {
            WriteUtf8(relativePath: target, content: Unbraced);
        }

        Run(Program.ExitFailure, "fix", "src/First.cs", target);

        Assert.Equal(Unbraced, File.ReadAllText(first));
    }

    [Theory]
    [InlineData("{\"csharp\":[\"src\"],\"unity\":\"true\"}")]
    [InlineData("{\"csharp\":[\"src\",\"..\"]}")]
    [InlineData("{\"csharp\":[\"src\"],\"csharp\":[\".\"]}")]
    [InlineData("{\"csharp\":[\"src\"],\"externalArgument\":true}")]
    public void InvalidConfigStopsFixBeforeWriting(string config)
    {
        WriteUtf8(relativePath: ".agents/lint.json", content: config);
        string first = WriteUtf8(relativePath: "src/First.cs", content: Unbraced);

        Run(Program.ExitFailure, "fix");

        Assert.Equal(Unbraced, File.ReadAllText(first));
    }

    [Fact]
    public void ExplicitProjectSuppliesParameterNames()
    {
        (string Before, string After)[] cases =
        [
            ("new Range(1, 2);", "new Range(min: 1, max: 2);"),
            ("Flags(false, true);", "Flags(isCanvas: false, isBRP: true);"),
            ("Slider(\"Hue\", 0, -1f, (+1f), flag);", "Slider(\"Hue\", index: 0, min: -1f, max: (+1f), flag);"),
            ("Fallback(null, default, default(string));", "Fallback(primary: null, secondary: default, tertiary: default(string));"),
            ("Set(3, y: 4, \"label\", \"a\", \"b\");", "Set(x: 3, y: 4, \"label\", \"a\", \"b\");"),
            ("Skip(1, last: 2);", "Skip(first: 1, last: 2);"),
            ("Skip(1);", "Skip(1);"),
            ("Open(path, path);", "Open(path, path);"),
            ("Draw(path, \"Texture\");", "Draw(path, \"Texture\");"),
            ("Toggle(path, true);", "Toggle(path, true);"),
            ("Gate(true, path, false);", "Gate(true, path, false);"),
            ("Pack(1, 2, 3);", "Pack(1, 2, 3);"),
            ("UseNamedConstants(Limit, Mode.Fast);", "UseNamedConstants(Limit, Mode.Fast);"),
        ];

        string BuildSource(Func<(string Before, string After), string> selector)
        {
            string statements = string.Join("\n        ", cases.Select(selector));
            return $$"""
                enum Mode { Normal, Fast }
                class Range
                {
                    const int Limit = 10;
                    public Range(int min, int max) { }
                    void Flags(bool isCanvas, bool isBRP) { }
                    void Slider(string label, int index, float min, float max, bool isCanvas) { }
                    void Fallback(string? primary, string? secondary, string? tertiary) { }
                    void Set(int x, int y, string label, params string[] tags) { }
                    void Skip(int first, int skipped = 0, int last = 0) { }
                    void Open(string left, string right) { }
                    void Draw(string property, string label) { }
                    void Toggle(string property, bool active) { }
                    void Gate(bool enter, string name, bool exit) { }
                    void Pack(int first, params int[] rest) { }
                    void UseNamedConstants(int limit, Mode mode) { }
                    void Run(string path, bool flag)
                    {
                        {{statements}}
                        "abc".Substring(0, 2);
                    }
                }
                """;
        }

        string source = BuildSource(row => row.Before);
        string expected = BuildSource(row => row.After);
        string path = WriteProject(source);
        Assert.Empty(Run(Program.ExitSuccess, "fix"));
        Assert.Equal(source, File.ReadAllText(path));

        string violations = Run(Program.ExitFailure, "lint", "--project", "Game.csproj");
        Assert.Contains("[CSharpNamedArguments]", violations, StringComparison.Ordinal);
        Assert.Equal(source, File.ReadAllText(path));

        Run(Program.ExitSuccess, "fix", "--project", "Game.csproj");
        Assert.Equal(expected, File.ReadAllText(path), ignoreAllWhiteSpace: true);
        Assert.Empty(Run(Program.ExitSuccess, "fix", "--project", "Game.csproj"));

        WriteUtf8(relativePath: ".agents/lint.json", content: """{"csharp":["src"],"externalArguments":true}""");
        Run(Program.ExitSuccess, "fix", "--project", "Game.csproj");
        expected = expected.Replace("Substring(0, 2)", "Substring(startIndex: 0, length: 2)");
        Assert.Equal(expected, File.ReadAllText(path), ignoreAllWhiteSpace: true);
    }

    [Fact]
    public void UnresolvedCallPreventsSavingEvenTheBraceFix()
    {
        const string source = "class Game { void Run(bool ready) { if (ready) Missing(1, 2); } }";
        string path = WriteProject(source);

        Run(Program.ExitFailure, "fix", "--project", "Game.csproj");

        Assert.Equal(source, File.ReadAllText(path));
    }

    [Theory]
    [InlineData("CallerArgumentExpression")]
    [InlineData("CallerLineNumber")]
    public void ImplicitArgumentChangesPreventWriting(string attribute)
    {
        string source;
        string explicitSource;
        if (attribute == "CallerArgumentExpression")
        {
            source = """
                using System.Runtime.CompilerServices;
                class Game
                {
                    bool Same(int left, int right) => left == right;
                    void Check(bool value, [CallerArgumentExpression("value")] string expression = "") { }
                    void Run() => Check(Same(1, 2));
                }
                """;
            explicitSource = source.Replace("Check(Same(1, 2))", """Check(Same(1, right: 2), expression: "manual")""");
        }
        else
        {
            source = """
                using System.Runtime.CompilerServices;
                class Game
                {
                    void Send() { }
                    void Trace([CallerLineNumber] int line = 0) { }
                    void Run(bool ready)
                    {
                        if (ready) Send(); // keep
                        Trace();
                    }
                }
                """;
            explicitSource = source.Replace("Trace();", "Trace(line: 42);");
        }

        string path = WriteProject(source);
        byte[] original = File.ReadAllBytes(path);
        Run(Program.ExitFailure, "fix", "--project", "Game.csproj");
        Assert.Equal(original, File.ReadAllBytes(path));

        WriteUtf8(relativePath: "src/Game.cs", content: explicitSource);
        Assert.Contains("src/Game.cs", Run(Program.ExitSuccess, "fix", "--project", "Game.csproj"), StringComparison.Ordinal);
        if (attribute == "CallerArgumentExpression")
        {
            string expected = explicitSource.Replace("Same(1, right: 2)", "Same(left: 1, right: 2)");
            Assert.Equal(expected, File.ReadAllText(path), ignoreAllWhiteSpace: true);
        }
        else
        {
            Assert.Contains("Trace(line: 42);", File.ReadAllText(path), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("lint")]
    [InlineData("fix")]
    public void ExplicitSourceOutsideProjectIsReportedBeforeWriting(string task)
    {
        const string source = "class Game { void Run(bool ready) { if (ready) Run(false); } }";
        string game = WriteProject(source);
        string other = WriteUtf8(relativePath: "src/Other.cs", content: "class Other { }");
        WriteUtf8(relativePath: "Other.csproj", content: """
            <Project>
              <ItemGroup>
                <Compile Include="src/Other.cs" />
              </ItemGroup>
            </Project>
            """);
        byte[] originalGame = File.ReadAllBytes(game);
        byte[] originalOther = File.ReadAllBytes(other);

        using StringWriter diagnostics = new StringWriter();
        string[] args = [task, "--project", "Game.csproj", "src/Game.cs", "src/Other.cs"];
        int exit = RunCommand.Run(_repoRoot, args, stdout: diagnostics, stderr: diagnostics);
        Assert.Equal(Program.ExitFailure, exit);
        Assert.Contains("Other.cs", diagnostics.ToString(), StringComparison.Ordinal);
        Assert.Equal(originalGame, File.ReadAllBytes(game));
        Assert.Equal(originalOther, File.ReadAllBytes(other));

        WriteUtf8(relativePath: "src/Game.cs", content: source.Replace("Run(false);", "{ Run(false); }"));
        Assert.Empty(Run(Program.ExitSuccess, task, "--project", "Game.csproj"));
        Assert.Equal(originalOther, File.ReadAllBytes(other));
    }

    [Fact]
    public async Task DebugBuildRejectsReleaseOnlyParameterNames()
    {
        static string Source(string debugParameters) => $$"""
            class Game
            {
            #if DEBUG
                void Set({{debugParameters}}) { }
            #else
                void Set(int left, int right) { }
            #endif
                void Run() => Set(1, 2);
            }
            """;

        WriteUtf8(relativePath: ".agents/lint.json", content: CSharpConfig);
        // パッケージ参照のないテスト用プロジェクトなので、SDK の参照パックだけで両構成を検証できる。
        WriteUtf8(relativePath: "Game.csproj", content: """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <SkipResolvePackageAssets>true</SkipResolvePackageAssets>
              </PropertyGroup>
            </Project>
            """);
        CopyAutomationCli();

        string[] incompatibleParameters =
        [
            "int start, int end",
            "int right, int left",
        ];
        foreach (string parameters in incompatibleParameters)
        {
            string path = WriteUtf8(relativePath: "src/Game.cs", content: Source(parameters));
            byte[] original = File.ReadAllBytes(path);

            var rejected = await RunSdkFix(Program.ExitFailure);
            Assert.Contains("Debug で自動修正を中止", rejected.Stderr, StringComparison.Ordinal);
            Assert.Empty(rejected.Stdout);
            Assert.Equal(original, File.ReadAllBytes(path));
        }

        string matching = Source("int left, int right");
        string game = WriteUtf8(relativePath: "src/Game.cs", content: matching);
        var applied = await RunSdkFix(Program.ExitSuccess);
        Assert.Contains("src/Game.cs", applied.Stdout, StringComparison.Ordinal);
        Assert.Empty(applied.Stderr);
        string expected = matching.Replace("Set(1, 2)", "Set(left: 1, right: 2)");
        Assert.Equal(expected, File.ReadAllText(game), ignoreAllWhiteSpace: true);

        byte[] saved = File.ReadAllBytes(game);
        var repeated = await RunSdkFix(Program.ExitSuccess);
        Assert.Empty(repeated.Stdout);
        Assert.Empty(repeated.Stderr);
        Assert.Equal(saved, File.ReadAllBytes(game));
    }

    [Fact]
    public void UnityChecksNeverGenerateOrChangeAssetIdentities()
    {
        const string meta = "fileFormatVersion: 2\nguid: 0123456789abcdef0123456789abcdef\n";
        WriteUtf8(relativePath: ".agents/lint.json", content: """{"unity":true}""");
        WriteUtf8(relativePath: "Assets/Samples~/Demo.asmdef", content: """{"name":"Demo","references":["Core"]}""");
        string original = WriteUtf8(relativePath: "Assets/Samples~/Demo.asmdef.meta", content: meta);
        Assert.Empty(Run(Program.ExitSuccess, "lint"));

        WriteUtf8(relativePath: "Assets/Samples~/Demo.cs", content: "class Demo { }\n");
        string duplicate = WriteUtf8(relativePath: "Assets/Samples~/Demo.cs.meta", content: meta);
        string missing = WriteUtf8(relativePath: "Assets/Samples~/New.txt", content: "new");
        const string orphanMeta = "guid: fedcba9876543210fedcba9876543210\n";
        string orphan = WriteUtf8(relativePath: "Assets/Old.txt.meta", content: orphanMeta);
        WriteUtf8(relativePath: "Assets/Icons/Icon.txt", content: "icon");
        const string badGuid = "guid: 0123456789abcdef0123456789abcdeg\nImporter:\n  guid: aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\n";
        string malformed = WriteUtf8(relativePath: "Assets/Icons/Icon.txt.meta", content: badGuid);

        string violations = Run(Program.ExitFailure, "lint");
        AssertDiagnostic(output: violations, pathPrefix: "Assets/Samples~/Demo.", rule: "UnityGuid");
        AssertDiagnostic(output: violations, pathPrefix: "Assets/Icons/Icon.txt.meta", rule: "UnityGuid");
        AssertDiagnostic(output: violations, pathPrefix: "Assets/Samples~/New.txt", rule: "UnityMeta");
        AssertDiagnostic(output: violations, pathPrefix: "Assets/Old.txt.meta", rule: "UnityMeta");
        AssertDiagnostic(output: violations, pathPrefix: "Assets/Icons", rule: "UnityMeta");

        Run(Program.ExitFailure, "fix");
        Assert.False(File.Exists(missing + ".meta"));
        Assert.False(File.Exists(Path.Combine(_repoRoot, "Assets/Icons.meta")));
        Assert.Equal(orphanMeta, File.ReadAllText(orphan));
        Assert.Equal(meta, File.ReadAllText(original));
        Assert.Equal(meta, File.ReadAllText(duplicate));
        Assert.Equal(badGuid, File.ReadAllText(malformed));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"name":""}""")]
    [InlineData("""{"name":"Demo","references":[1]}""")]
    public void TargetedAsmdefLintChecksJsonNameAndReferences(string content)
    {
        WriteUtf8(relativePath: ".agents/lint.json", content: """{"unity":true}""");
        const string path = "Assets/Demo.asmdef";
        WriteUtf8(relativePath: path, content: content);

        string violations = Run(Program.ExitFailure, "lint", path);

        AssertDiagnostic(output: violations, pathPrefix: path, rule: "UnityAsmdef");
    }

    private static void AssertDiagnostic(string output, string pathPrefix, string rule)
    {
        Assert.Contains(output.Split('\n'), line =>
            line.StartsWith(pathPrefix, StringComparison.Ordinal) && line.Contains($"[{rule}] ", StringComparison.Ordinal));
    }

    private string WriteProject(
        string source,
        string? langVersion = null,
        string? defineConstants = null,
        bool includeExpressions = false)
    {
        WriteUtf8(relativePath: ".agents/lint.json", content: CSharpConfig);
        XElement hint = new XElement("HintPath", typeof(object).Assembly.Location);
        string extraProps =
            (langVersion != null ? $"<LangVersion>{langVersion}</LangVersion>" : "")
            + (defineConstants != null ? $"<DefineConstants>{defineConstants}</DefineConstants>" : "");
        string extraRefs = "";
        if (includeExpressions)
        {
            XElement exprHint = new XElement("HintPath", typeof(System.Linq.Expressions.Expression<>).Assembly.Location);
            XElement runtimeHint = new XElement("HintPath", System.Reflection.Assembly.Load("System.Runtime").Location);
            extraRefs = $"""
                <Reference Include="System.Runtime">{runtimeHint}</Reference>
                <Reference Include="System.Linq.Expressions">{exprHint}</Reference>
                """;
        }

        string firstCompile = File.Exists(Path.Combine(_repoRoot, "src", "First.cs"))
            ? "<Compile Include=\"src/First.cs\" />"
            : "";

        WriteUtf8(relativePath: "Game.csproj", content: $"""
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
              <PropertyGroup>{extraProps}</PropertyGroup>
              <ItemGroup>
                <Compile Include="src/Game.cs" />
                {firstCompile}
                <Reference Include="System.Private.CoreLib">{hint}</Reference>
                {extraRefs}
              </ItemGroup>
            </Project>
            """);
        return WriteUtf8(relativePath: "src/Game.cs", content: source);
    }

    private void CopyAutomationCli()
    {
        // CLI は自身の配置先からリポジトリを探す。検査も書き込みもテスト用リポジトリで完結させる。
        string bin = Directory.CreateDirectory(Path.Combine(_repoRoot, ".agents", "bin")).FullName;
        string[] files =
        [
            "Automation.dll", "Automation.deps.json", "Automation.runtimeconfig.json",
            "Microsoft.CodeAnalysis.dll", "Microsoft.CodeAnalysis.CSharp.dll",
        ];
        foreach (string file in files)
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, file), Path.Combine(bin, file));
        }
    }

    private async Task<(string Stdout, string Stderr)> RunSdkFix(int expectedExitCode)
    {
        const string arguments = ".agents/bin/Automation.dll run fix --project Game.csproj";
        ProcessStartInfo start = new ProcessStartInfo
        {
            FileName = "dotnet",
            Arguments = arguments,
            WorkingDirectory = _repoRoot,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
        };
        start.Environment["DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE"] = "true";
        using Process? process = Process.Start(start);
        Assert.NotNull(process);
        process.StandardInput.Close();
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        try
        {
            await Task.WhenAll(process.WaitForExitAsync(), stdout, stderr).WaitAsync(TimeSpan.FromMinutes(1));
        }
        catch (TimeoutException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            }

            Assert.Fail($"dotnet {arguments} がタイムアウトしました。");
        }

        Assert.True(process.ExitCode == expectedExitCode, $"dotnet {arguments} (exit {process.ExitCode}): {await stdout}{await stderr}");
        return (await stdout, await stderr);
    }

    private string WriteUtf8(string relativePath, string content, bool bom = false)
    {
        string path = Path.Combine(_repoRoot, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: bom));
        return path;
    }

    private string Run(int expectedExitCode, params string[] args)
    {
        using StringWriter stdout = new StringWriter();
        using StringWriter stderr = new StringWriter();
        int exit = RunCommand.Run(_repoRoot, args, stdout, stderr);

        Assert.True(expectedExitCode == exit, $"Expected {expectedExitCode}, got {exit}. {stdout} {stderr}");
        if (exit == Program.ExitSuccess)
        {
            Assert.Empty(stderr.ToString());
        }
        else
        {
            Assert.False(string.IsNullOrWhiteSpace(stdout.ToString() + stderr.ToString()));
        }
        return stdout.ToString();
    }
}
