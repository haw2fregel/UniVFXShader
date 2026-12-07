namespace Automation.Lint;

/// <summary>
/// Lint ルールの実行範囲。QuickAndFull は編集直後の Hook 内検査と全体検査の両方で動く。
/// </summary>
public enum LintScope
{
    QuickAndFull,
    FullOnly,
}

public sealed record LintTarget(
    string RepoRoot,
    string RelativePath,
    string FullPath);

public sealed record LintViolation(
    string RelativePath,
    int LineNumber,
    string RuleId,
    string Message)
{
    /// <summary>
    /// 統一 1 行形式（path:line [RuleId] 理由）へ整形する。行番号なし（0 以下）の場合は行番号を省く。
    /// </summary>
    public string FormatLine()
    {
        string normalizedMessage = Message
            .Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace('\n', ' ')
            .Replace('\r', ' ');

        if (LineNumber > 0)
        {
            return $"{RelativePath}:{LineNumber} [{RuleId}] {normalizedMessage}";
        }

        return $"{RelativePath} [{RuleId}] {normalizedMessage}";
    }
}

/// <summary>
/// 新しい Lint ルールを追加する時の共通契約。
/// 実装クラスには公開の引数なしコンストラクターが必要。
/// Lint/Rules/ 配下に実装クラスを 1 ファイル置くと LintRunner が自動検出し、Hook・CLI・CI のすべてに反映される。
/// </summary>
public interface ILintRule
{
    string RuleId { get; }
    LintScope Scope { get; }
    bool AppliesTo(string relativePath);
    IEnumerable<LintViolation> Evaluate(LintTarget target);
}
