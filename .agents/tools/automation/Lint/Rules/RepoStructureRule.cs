using Automation.Context;

namespace Automation.Lint.Rules;

/// <summary>
/// リポジトリの必須構造（.agents/skills/ ディレクトリと project-context.md）が存在することを検証する。
/// </summary>
public sealed class RepoStructureRule : ILintRule
{
    public string RuleId => "RepoStructure";
    public LintScope Scope => LintScope.FullOnly;

    public bool AppliesTo(string relativePath)
    {
        return string.Equals(relativePath, ".", StringComparison.Ordinal);
    }

    public IEnumerable<LintViolation> Evaluate(LintTarget target)
    {
        List<LintViolation> violations = new List<LintViolation>();

        string skillsDir = Path.Combine(target.RepoRoot, ".agents", "skills");
        if (!Directory.Exists(skillsDir))
        {
            violations.Add(new LintViolation(
                RelativePath: ".agents/skills",
                LineNumber: 0,
                RuleId: RuleId,
                Message: "必須ディレクトリ .agents/skills/ が見つかりません"));
        }

        string contextPath = Path.Combine(
            target.RepoRoot,
            ContextReader.ContextRelativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(contextPath))
        {
            violations.Add(new LintViolation(
                RelativePath: ContextReader.ContextRelativePath,
                LineNumber: 0,
                RuleId: RuleId,
                Message: $"必須ファイル {ContextReader.ContextRelativePath} が見つかりません"));
        }

        return violations;
    }
}
