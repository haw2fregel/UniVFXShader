using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Automation.Commands;
using Automation.Context;
using Microsoft.CodeAnalysis.CSharp;

namespace Automation.Lint.Shared;

/// <summary>
/// 設定がない複製先では既存ルールだけを使う。対象はリポジトリ相対のディレクトリで指定する。
/// </summary>
internal sealed class LintSettings
{
    internal const string SettingsPath = ".agents/lint.json";

    [JsonPropertyName("csharp")]
    public string[] CSharp { get; init; } = [];
    public bool Unity { get; init; }
    public bool ExternalArguments { get; init; }

    internal static LintSettings Read(string repoRoot)
    {
        string file = Path.Combine(repoRoot, SettingsPath);
        if (!File.Exists(file))
        {
            return new LintSettings();
        }

        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            AllowDuplicateProperties = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectNullableAnnotations = true,
        };
        using FileStream stream = File.OpenRead(file);
        LintSettings settings;
        try
        {
            settings = JsonSerializer.Deserialize<LintSettings>(stream, options)
                ?? throw new InvalidDataException($"{SettingsPath} にオブジェクトを指定してください。");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"{SettingsPath} の設定が不正です。{ex.Message}", ex);
        }

        for (int i = 0; i < settings.CSharp.Length; i++)
        {
            string path = settings.CSharp[i];
            if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path)
                || path.Replace('\\', '/').Split('/').Contains("..")
                || !RunCommand.TryResolveRepoRelativePath(repoRoot, path, out string directory))
            {
                throw new InvalidDataException($"{SettingsPath} の csharp にはリポジトリ内のディレクトリを指定してください。");
            }

            settings.CSharp[i] = directory.Length == 0 ? "." : directory;
        }

        return settings;
    }

    internal bool IncludesSource(string relativePath)
    {
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return relativePath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            && CSharp.Any(root => root == "." || relativePath.StartsWith(root + "/", comparison))
            && !relativePath.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase)
            && !relativePath.EndsWith(".generated.cs", StringComparison.OrdinalIgnoreCase)
            && !relativePath.EndsWith(".designer.cs", StringComparison.OrdinalIgnoreCase)
            && !relativePath.Split('/').Any(part => part.Equals("bin", StringComparison.OrdinalIgnoreCase)
                || part.Equals("obj", StringComparison.OrdinalIgnoreCase) || part.Equals(".git", StringComparison.OrdinalIgnoreCase));
    }
}

internal static class SharedLint
{
    /// <summary>
    /// lint は読み取り専用。fix は指定された C# ソースを事前検査し、修正後も残る指摘を返す。
    /// 引数の名前付けには、利用者が明示したプロジェクトの型情報を使う。
    /// </summary>
    internal static int Run(string repoRoot, string[] args, bool fix, TextWriter stdout, TextWriter stderr)
    {
        try
        {
            string? project = null;
            List<string> paths = new();
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (arg == "--project")
                {
                    if (project != null || ++i == args.Length || Path.IsPathRooted(args[i])
                        || !RunCommand.TryResolveRepoRelativePath(repoRoot, args[i], out string relative)
                        || !relative.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
                        || !File.Exists(Path.Combine(repoRoot, relative)))
                    {
                        throw new InvalidDataException("--project にはリポジトリ内の .csproj を一つ指定してください。");
                    }

                    RequireRegularPath(repoRoot, relative);
                    project = relative;
                }
                else if (string.IsNullOrWhiteSpace(arg) || arg.StartsWith("--", StringComparison.Ordinal))
                {
                    throw new InvalidDataException($"対象ファイルまたはオプションが不正です。{arg}");
                }
                else
                {
                    paths.Add(arg);
                }
            }

            var violations = LintRunner.RunManual(repoRoot, paths, projectPath: project, fixes: fix ? stdout : null);
            foreach (LintViolation violation in violations)
            {
                stdout.WriteLine(violation.FormatLine());
            }

            return violations.Count == 0 ? Program.ExitSuccess : Program.ExitFailure;
        }
        catch (Exception ex)
        {
            stderr.WriteLine($"[run] error: {ex.Message}");
            return Program.ExitFailure;
        }
    }

    internal static void Inspect(
        string repoRoot,
        IReadOnlyList<LintTarget> targets,
        List<LintViolation> violations,
        bool full,
        string? projectPath = null,
        TextWriter? fixes = null)
    {
        LintSettings settings = LintSettings.Read(repoRoot);
        if (settings.Unity)
        {
            violations.AddRange(UnityAssets.Inspect(targets, full));
        }

        if (settings.CSharp.Length == 0)
        {
            if (projectPath != null)
            {
                throw new InvalidDataException($"{LintSettings.SettingsPath} の csharp で検査対象を指定してください。");
            }

            return;
        }

        var sources = new Dictionary<string, string>();
        var originals = new Dictionary<string, (string FullPath, byte[] Bytes)>();
        foreach (LintTarget target in targets)
        {
            string path = target.RelativePath;
            if (!settings.IncludesSource(path) || sources.ContainsKey(path)
                || violations.Any(v => v.RelativePath == path && v.RuleId == "Utf8"))
            {
                continue;
            }

            RequireRegularPath(repoRoot, path);
            if (!OperatingSystem.IsWindows() && target.FullPath.Contains('\\'))
            {
                throw new InvalidDataException($"バックスラッシュを含むファイル名は扱えません。{path}");
            }

            byte[] bytes = File.ReadAllBytes(target.FullPath);
            int offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
            string source = ContextReader.StrictUtf8.GetString(bytes.AsSpan(offset));
            if (SyntaxFactory.ParseLeadingTrivia(source).ToFullString().Contains("<auto-generated", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            sources.Add(path, source);
            if (fixes != null)
            {
                originals.Add(path, (target.FullPath, bytes));
            }
        }

        if (violations.Any(v => v.RuleId is "Target" or "Utf8" or "LintRuleError"))
        {
            return;
        }

        if (projectPath != null && !full)
        {
            foreach (LintTarget target in targets)
            {
                string path = target.RelativePath;
                if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && !sources.ContainsKey(path))
                {
                    throw new InvalidDataException($"{path} は C# の検査対象外です。設定と生成ファイルの除外条件を確認してください。");
                }
            }
        }

        ProjectScope? scope = projectPath != null
            ? NamedArguments.LoadScope(repoRoot, projectPath, sources.Keys, explicitPaths: !full)
            : null;

        CSharpParseOptions? ParseOptionsFor(string relativePath)
        {
            return scope != null && scope.IncludedFiles.Contains(Path.GetFullPath(relativePath, repoRoot))
                ? scope.ParseOptions
                : null;
        }

        foreach ((string path, string source) in sources)
        {
            violations.AddRange(CSharpStyle.Inspect(path, source, ParseOptionsFor(path)));
        }

        if (violations.Any(v => v.RuleId == "CSharpSyntax"))
        {
            return;
        }

        Dictionary<string, string>? changes = null;
        if (fixes != null)
        {
            changes = new();
            foreach (string path in violations.Where(v => v.RuleId == "CSharpBraces").Select(v => v.RelativePath).Distinct())
            {
                if (scope != null && !scope.IncludedFiles.Contains(Path.GetFullPath(path, repoRoot)))
                {
                    continue;
                }

                try
                {
                    changes[path] = CSharpStyle.AddBraces(sources[path], ParseOptionsFor(path));
                }
                catch (InvalidDataException ex)
                {
                    throw new InvalidDataException($"{path}: {ex.Message}", ex);
                }
            }
        }

        if (scope != null)
        {
            NamedArguments.Analyze(
                repoRoot,
                scope,
                sources,
                violations,
                externalArguments: settings.ExternalArguments,
                changes);
        }

        if (fixes != null && changes != null)
        {
            SaveChanges(changes, originals, violations, fixes, ParseOptionsFor);
        }
    }

    private static void SaveChanges(
        Dictionary<string, string> changes,
        Dictionary<string, (string FullPath, byte[] Bytes)> originals,
        List<LintViolation> violations,
        TextWriter fixes,
        Func<string, CSharpParseOptions?> parseOptionsFor)
    {
        // 行番号は修正後のソースに合わせる。すべての対象を検査し終えてから保存する。
        List<SourceEdit> edits = new();
        foreach ((string path, string source) in changes)
        {
            var original = originals[path];
            violations.RemoveAll(v => v.RelativePath == path && v.RuleId is
                "CSharpBraces" or "CSharpStatements" or "CSharpConditional" or "CSharpSwitch" or "CSharpNamedArguments");
            violations.AddRange(CSharpStyle.Inspect(path, source, parseOptionsFor(path)));
            edits.Add(new SourceEdit(original.FullPath, original.Bytes, source));
        }

        if (violations.Any(v => v.RuleId == "CSharpSyntax"))
        {
            return;
        }

        IReadOnlyList<string> leftoverBackups = SourceEdit.Apply(edits);
        foreach (string path in changes.Keys)
        {
            fixes.WriteLine($"[fix] {path}");
        }

        if (leftoverBackups.Count > 0)
        {
            throw new IOException("修正は保存されましたが、退避ファイルを削除できませんでした: " + string.Join(", ", leftoverBackups));
        }
    }

    private static void RequireRegularPath(string repoRoot, string relative)
    {
        string current = repoRoot;
        foreach (string part in relative.Split('/'))
        {
            current = Path.Combine(current, part);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException($"リンクを通るパスは対象にできません。{relative}");
            }
        }
    }
}
