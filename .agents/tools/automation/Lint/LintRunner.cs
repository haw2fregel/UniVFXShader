using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using Automation.Lint.Shared;

namespace Automation.Lint;

/// <summary>
/// ILintRule 実装をアセンブリ内から自動検出し、Hook 内の単一ファイル軽量検査・指定ファイル検査・全体検査を実行する。
/// </summary>
public static class LintRunner
{
    private static readonly HashSet<string> ExcludedDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".git",
        "bin",
        "obj",
        "node_modules",
        "TestResults",
        ".vs",
        ".idea",
    };

    public static IReadOnlyList<ILintRule> DiscoverRules()
    {
        return DiscoverRulesInternal(ruleErrors: null, stderr: null);
    }

    /// <summary>
    /// 編集されたファイル群に対して QuickAndFull スコープのルールだけを実行する（Hook 内部用）。
    /// </summary>
    public static IReadOnlyList<LintViolation> RunQuick(
        string repoRoot,
        IReadOnlyList<string> relativePaths,
        IReadOnlyList<ILintRule>? rules = null,
        TextWriter? stderr = null)
    {
        if (string.IsNullOrWhiteSpace(repoRoot) || relativePaths.Count == 0)
        {
            return Array.Empty<LintViolation>();
        }

        IReadOnlyList<ILintRule> allRules = rules ?? DiscoverRulesInternal(ruleErrors: null, stderr: stderr);
        List<ILintRule> quickRules = new List<ILintRule>();

        foreach (ILintRule rule in allRules)
        {
            if (rule.Scope == LintScope.QuickAndFull)
            {
                quickRules.Add(rule);
            }
        }

        List<LintTarget> targets = BuildTargetsFromPaths(
            repoRoot: repoRoot,
            paths: relativePaths,
            invalidTargetViolations: null);

        List<LintViolation> violations = EvaluateTargets(
            targets: targets,
            rules: quickRules,
            recordErrorsAsViolations: false,
            stderr: stderr).ToList();

        if (rules is null)
        {
            try
            {
                SharedLint.Inspect(repoRoot, targets, violations, full: false);
            }
            catch (Exception ex)
            {
                stderr?.WriteLine($"[lint] warn: {ex.Message}");
            }
        }

        return violations;
    }

    /// <summary>
    /// 手動指定されたファイル群に対して該当する全スコープのルールを実行する（lint &lt;path...&gt; 用）。
    /// </summary>
    public static IReadOnlyList<LintViolation> RunTargets(
        string repoRoot,
        IReadOnlyList<string> targetPaths,
        IReadOnlyList<ILintRule>? rules = null)
    {
        if (string.IsNullOrWhiteSpace(repoRoot) || targetPaths.Count == 0)
        {
            return Array.Empty<LintViolation>();
        }

        return RunManual(repoRoot, targetPaths, rules);
    }

    /// <summary>
    /// リポジトリ内の管理対象ファイル全体に対して全ルールを実行する（lint 引数なし・CI 用）。
    /// </summary>
    public static IReadOnlyList<LintViolation> RunFull(
        string repoRoot,
        IReadOnlyList<ILintRule>? rules = null)
    {
        if (string.IsNullOrWhiteSpace(repoRoot) || !Directory.Exists(repoRoot))
        {
            return Array.Empty<LintViolation>();
        }

        return RunManual(repoRoot, Array.Empty<string>(), rules);
    }

    internal static IReadOnlyList<LintViolation> RunManual(
        string repoRoot,
        IReadOnlyList<string> paths,
        IReadOnlyList<ILintRule>? rules = null,
        string? projectPath = null,
        TextWriter? fixes = null)
    {
        string root = Path.GetFullPath(repoRoot);
        bool full = paths.Count == 0;
        List<LintViolation> violations = new();
        IReadOnlyList<ILintRule> activeRules = rules ?? DiscoverRulesInternal(ruleErrors: violations, stderr: null);
        List<LintTarget> targets;
        if (full)
        {
            targets = CollectFullTargets(root);
            targets.Sort((left, right) => string.Compare(left.RelativePath, right.RelativePath, StringComparison.OrdinalIgnoreCase));
            targets.Insert(0, new LintTarget(RepoRoot: root, RelativePath: ".", FullPath: root));
        }
        else
        {
            targets = BuildTargetsFromPaths(root, paths, violations);
        }

        violations.AddRange(EvaluateTargets(
            targets: targets,
            rules: activeRules,
            recordErrorsAsViolations: true,
            stderr: null));

        if (rules is null)
        {
            SharedLint.Inspect(root, targets, violations, full, projectPath, fixes);
        }

        return violations;
    }

    private static IReadOnlyList<ILintRule> DiscoverRulesInternal(List<LintViolation>? ruleErrors, TextWriter? stderr)
    {
        Assembly assembly = typeof(LintRunner).Assembly;
        List<ILintRule> rules = new List<ILintRule>();

        foreach (Type type in assembly.GetTypes())
        {
            if (type.IsInterface || type.IsAbstract || !typeof(ILintRule).IsAssignableFrom(type))
            {
                continue;
            }

            try
            {
                if (Activator.CreateInstance(type) is ILintRule rule)
                {
                    rules.Add(rule);
                }
            }
            catch (Exception ex)
            {
                Exception actualEx = ex is TargetInvocationException tie && tie.InnerException is not null
                    ? tie.InnerException
                    : ex;

                if (ruleErrors is not null)
                {
                    ruleErrors.Add(new LintViolation(
                        RelativePath: type.FullName ?? type.Name,
                        LineNumber: 0,
                        RuleId: "LintRuleError",
                        Message: $"ルールの初期化に失敗しました ({actualEx.GetType().Name}): {actualEx.Message}"));
                }

                if (stderr is not null)
                {
                    stderr.WriteLine($"[lint] warn: ルールの初期化に失敗しました ({type.Name}, {actualEx.GetType().Name}): {actualEx.Message}");
                }
            }
        }

        rules.Sort((left, right) => string.Compare(left.RuleId, right.RuleId, StringComparison.Ordinal));
        return rules;
    }

    private static List<LintTarget> BuildTargetsFromPaths(
        string repoRoot,
        IReadOnlyList<string> paths,
        List<LintViolation>? invalidTargetViolations)
    {
        string normalizedRoot = Path.GetFullPath(repoRoot);
        List<LintTarget> targets = new List<LintTarget>();
        StringComparer pathComparer = OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;
        HashSet<string> seen = new HashSet<string>(pathComparer);

        foreach (string rawPath in paths)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                continue;
            }

            string fullPath = Path.IsPathRooted(rawPath)
                ? Path.GetFullPath(rawPath)
                : Path.GetFullPath(Path.Combine(normalizedRoot, rawPath));

            string relativePath = Path.GetRelativePath(relativeTo: normalizedRoot, path: fullPath).Replace('\\', '/');
            bool isOutsideRepo = Path.IsPathRooted(relativePath)
                || relativePath.StartsWith("../", StringComparison.Ordinal)
                || string.Equals(relativePath, "..", StringComparison.Ordinal);

            if (isOutsideRepo || !File.Exists(fullPath))
            {
                if (invalidTargetViolations is not null)
                {
                    invalidTargetViolations.Add(new LintViolation(
                        RelativePath: rawPath.Replace('\\', '/'),
                        LineNumber: 0,
                        RuleId: "Target",
                        Message: "対象ファイルが見つからない、またはリポジトリ外です"));
                }

                continue;
            }

            if (seen.Add(relativePath))
            {
                targets.Add(new LintTarget(RepoRoot: normalizedRoot, RelativePath: relativePath, FullPath: fullPath));
            }
        }

        return targets;
    }

    private static List<LintTarget> CollectFullTargets(string normalizedRoot)
    {
        if (TryCollectGitTargets(normalizedRoot, out List<LintTarget> gitTargets))
        {
            return gitTargets;
        }

        List<LintTarget> fsTargets = new List<LintTarget>();
        CollectRepoTargets(repoRoot: normalizedRoot, currentDir: normalizedRoot, targets: fsTargets);
        return fsTargets;
    }

    private static bool TryCollectGitTargets(string normalizedRoot, out List<LintTarget> targets)
    {
        targets = new List<LintTarget>();

        try
        {
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = "git",
                Arguments = "ls-files --cached --others --exclude-standard -z",
                WorkingDirectory = normalizedRoot,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
            };

            using Process? process = Process.Start(startInfo);
            if (process is null)
            {
                return false;
            }

            string output = process.StandardOutput.ReadToEnd();
            process.StandardError.ReadToEnd();
            process.WaitForExit();

            if (process.ExitCode != 0)
            {
                return false;
            }

            string[] entries = output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
            foreach (string entry in entries)
            {
                string relativePath = entry.Replace('\\', '/');
                string fullPath = Path.GetFullPath(Path.Combine(normalizedRoot, relativePath));
                if (!File.Exists(fullPath))
                {
                    continue;
                }

                targets.Add(new LintTarget(RepoRoot: normalizedRoot, RelativePath: relativePath, FullPath: fullPath));
            }

            return true;
        }
        catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException || ex is IOException)
        {
            return false;
        }
    }

    private static void CollectRepoTargets(string repoRoot, string currentDir, List<LintTarget> targets)
    {
        foreach (string file in Directory.EnumerateFiles(currentDir, "*", SearchOption.TopDirectoryOnly))
        {
            if (IsReparsePoint(file))
            {
                continue;
            }

            string relativePath = Path.GetRelativePath(relativeTo: repoRoot, path: file).Replace('\\', '/');
            targets.Add(new LintTarget(RepoRoot: repoRoot, RelativePath: relativePath, FullPath: file));
        }

        foreach (string subDir in Directory.EnumerateDirectories(currentDir, "*", SearchOption.TopDirectoryOnly))
        {
            string dirName = Path.GetFileName(subDir);
            if (ExcludedDirectories.Contains(dirName) || IsReparsePoint(subDir))
            {
                continue;
            }

            CollectRepoTargets(repoRoot: repoRoot, currentDir: subDir, targets: targets);
        }
    }

    private static bool IsReparsePoint(string path)
    {
        FileAttributes attributes = File.GetAttributes(path);
        return (attributes & FileAttributes.ReparsePoint) != 0;
    }

    private static IReadOnlyList<LintViolation> EvaluateTargets(
        IReadOnlyList<LintTarget> targets,
        IReadOnlyList<ILintRule> rules,
        bool recordErrorsAsViolations,
        TextWriter? stderr)
    {
        List<LintViolation> violations = new List<LintViolation>();

        foreach (LintTarget target in targets)
        {
            foreach (ILintRule rule in rules)
            {
                try
                {
                    if (!rule.AppliesTo(target.RelativePath))
                    {
                        continue;
                    }

                    foreach (LintViolation violation in rule.Evaluate(target))
                    {
                        violations.Add(violation);
                    }
                }
                catch (Exception ex)
                {
                    if (recordErrorsAsViolations)
                    {
                        violations.Add(new LintViolation(
                            RelativePath: target.RelativePath,
                            LineNumber: 0,
                            RuleId: rule.RuleId,
                            Message: $"ルール評価中に例外が発生しました ({ex.GetType().Name}): {ex.Message}"));
                    }

                    if (stderr is not null)
                    {
                        stderr.WriteLine($"[lint] warn: ルール評価に失敗しました ({rule.RuleId}, {target.RelativePath}, {ex.GetType().Name}): {ex.Message}");
                    }
                }
            }
        }

        return violations;
    }
}
