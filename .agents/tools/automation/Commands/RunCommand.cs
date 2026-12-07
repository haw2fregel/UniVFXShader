using Automation.Context;
using Automation.Lint;
using Automation.Rules;

namespace Automation.Commands;

/// <summary>
/// 人間・AI・CI から直接タスクを指定して実行する入口（例: run lint [path...] / run context / run rules &lt;path...&gt;）。
/// 共通モジュール（Context / Rules / Lint）をイベント JSON なしで直接呼び出す。
/// </summary>
public static class RunCommand
{
    public static int Run(
        string repoRoot,
        string[] args,
        TextWriter stdout,
        TextWriter stderr)
    {
        if (string.IsNullOrWhiteSpace(repoRoot))
        {
            stderr.WriteLine("[run] error: repoRoot が空です");
            return Program.ExitFailure;
        }

        if (args.Length == 0)
        {
            stderr.WriteLine("[run] error: タスクを指定してください: lint [path...] | context | rules <path...>");
            return Program.ExitFailure;
        }

        string task = args[0];
        string[] taskArgs = args[1..];

        switch (task)
        {
            case "lint":
                return RunLint(repoRoot, taskArgs, stdout);

            case "context":
                return RunContext(repoRoot: repoRoot, stdout: stdout, stderr: stderr);

            case "rules":
                return RunRules(repoRoot: repoRoot, targetPaths: taskArgs, stdout: stdout, stderr: stderr);

            default:
                stderr.WriteLine($"[run] error: 未知のタスクです: {task}");
                return Program.ExitFailure;
        }
    }

    private static int RunLint(string repoRoot, string[] targetPaths, TextWriter stdout)
    {
        IReadOnlyList<LintViolation> violations = targetPaths.Length == 0
            ? LintRunner.RunFull(repoRoot)
            : LintRunner.RunTargets(repoRoot, targetPaths);

        if (violations.Count == 0)
        {
            return Program.ExitSuccess;
        }

        foreach (LintViolation violation in violations)
        {
            stdout.WriteLine(violation.FormatLine());
        }

        return Program.ExitFailure;
    }

    /// <summary>
    /// 指定パスにパス照合で一致するルールと paths パターンを表示する。コマンド照合と既読状態には触れない。
    /// 全引数を先に検証し、パス無し・空白のみ・リポジトリ外のパスが 1 つでもあれば stdout へ何も出さずに失敗する。
    /// </summary>
    private static int RunRules(string repoRoot, string[] targetPaths, TextWriter stdout, TextWriter stderr)
    {
        if (targetPaths.Length == 0)
        {
            stderr.WriteLine("[run] error: rules には照合するパスを 1 つ以上指定してください: rules <path...>");
            return Program.ExitFailure;
        }

        List<string> normalizedPaths = new List<string>();
        bool hasInvalidPath = false;

        foreach (string targetPath in targetPaths)
        {
            if (string.IsNullOrWhiteSpace(targetPath))
            {
                stderr.WriteLine("[run] error: rules に空のパスは指定できません");
                hasInvalidPath = true;
                continue;
            }

            if (!TryResolveRepoRelativePath(repoRoot, targetPath, out string normalized))
            {
                stderr.WriteLine($"[run] error: リポジトリ外のパスは指定できません: {targetPath}");
                hasInvalidPath = true;
                continue;
            }

            normalizedPaths.Add(normalized);
        }

        if (hasInvalidPath)
        {
            return Program.ExitFailure;
        }

        bool showPath = normalizedPaths.Count > 1;
        IReadOnlyList<IReadOnlyList<PathRuleMatch>> matchesPerPath =
            PathRuleMatcher.MatchPathsDetailed(repoRoot, normalizedPaths, stderr);

        for (int i = 0; i < normalizedPaths.Count; i++)
        {
            string normalizedPath = normalizedPaths[i];

            foreach (PathRuleMatch match in matchesPerPath[i])
            {
                string line = $"{match.RuleRelativePath}: {string.Join(", ", match.MatchedPatterns)}";
                stdout.WriteLine(showPath ? $"{normalizedPath} -> {line}" : line);
            }
        }

        return Program.ExitSuccess;
    }

    /// <summary>
    /// 入力パスをリポジトリルート基準で正規化し、リポジトリ内に属する場合のみスラッシュ区切りの相対パスを返す。
    /// ルート付きパスは実行環境のパス規則（Windows のドライブ省略パスは現在のドライブ基準）で解決する。
    /// </summary>
    public static bool TryResolveRepoRelativePath(
        string repoRoot,
        string rawPath,
        out string relativePath,
        StringComparison? pathComparison = null)
    {
        relativePath = string.Empty;

        string fullRoot;
        string fullTarget;
        try
        {
            fullRoot = Path.GetFullPath(repoRoot);
            string normalizedInput = OperatingSystem.IsWindows()
                ? rawPath
                : rawPath.Replace('\\', '/');
            fullTarget = Path.IsPathRooted(normalizedInput)
                ? Path.GetFullPath(normalizedInput)
                : Path.GetFullPath(normalizedInput, fullRoot);
        }
        catch (Exception)
        {
            return false;
        }

        string trimmedRoot = TrimTrailingDirectorySeparators(fullRoot);
        string trimmedTarget = TrimTrailingDirectorySeparators(fullTarget);
        StringComparison comparison = pathComparison
            ?? (OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal);

        if (string.Equals(trimmedTarget, trimmedRoot, comparison))
        {
            relativePath = string.Empty;
            return true;
        }

        string rootPrefix = trimmedRoot.EndsWith(Path.DirectorySeparatorChar)
            ? trimmedRoot
            : trimmedRoot + Path.DirectorySeparatorChar;

        if (!fullTarget.StartsWith(rootPrefix, comparison))
        {
            return false;
        }

        relativePath = fullTarget[rootPrefix.Length..].Replace('\\', '/').TrimEnd('/');
        return true;
    }

    private static string TrimTrailingDirectorySeparators(string fullPath)
    {
        string? pathRoot = Path.GetPathRoot(fullPath);
        if (!string.IsNullOrEmpty(pathRoot) && string.Equals(fullPath, pathRoot, StringComparison.Ordinal))
        {
            return fullPath;
        }

        string trimmed = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (string.IsNullOrEmpty(trimmed) && !string.IsNullOrEmpty(pathRoot))
        {
            return pathRoot;
        }

        return trimmed;
    }

    private static int RunContext(string repoRoot, TextWriter stdout, TextWriter stderr)
    {
        if (!ContextReader.TryRead(repoRoot, out string content, out string errorMessage))
        {
            stderr.WriteLine($"[run] error: {errorMessage}");
            return Program.ExitFailure;
        }

        stdout.Write(content);
        if (!content.EndsWith('\n'))
        {
            stdout.WriteLine();
        }

        return Program.ExitSuccess;
    }
}
