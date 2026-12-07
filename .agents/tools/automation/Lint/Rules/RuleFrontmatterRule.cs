using System.Text;
using Automation.Context;
using Automation.Rules;

namespace Automation.Lint.Rules;

/// <summary>
/// .agents/rules/*.md が有効な frontmatter（空でない repo-root 相対の paths）とサイズ上限を満たすことを検証する。
/// </summary>
public sealed class RuleFrontmatterRule : ILintRule
{
    public string RuleId => "RuleFrontmatter";
    public LintScope Scope => LintScope.QuickAndFull;

    public bool AppliesTo(string relativePath)
    {
        if (!relativePath.StartsWith(".agents/rules/", StringComparison.OrdinalIgnoreCase)
            || !relativePath.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string fileName = relativePath.Substring(".agents/rules/".Length);
        if (fileName.Contains('/'))
        {
            return false;
        }

        return !string.Equals(fileName, "README.md", StringComparison.OrdinalIgnoreCase);
    }

    public IEnumerable<LintViolation> Evaluate(LintTarget target)
    {
        byte[] bytes = File.ReadAllBytes(target.FullPath);
        List<LintViolation> violations = new List<LintViolation>();

        string text;

        try
        {
            text = ContextReader.StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            // 不正な UTF-8 は Utf8Rule 側で報告する
            return violations;
        }

        if (!PathRuleMatcher.TryParseRule(text, out List<string> patterns, out string body, out string? parseError))
        {
            violations.Add(new LintViolation(
                RelativePath: target.RelativePath,
                LineNumber: 1,
                RuleId: RuleId,
                Message: parseError ?? "frontmatter の形式が不正です"));
            return violations;
        }

        int bodyBytes = Encoding.UTF8.GetByteCount(body);
        if (bodyBytes > RuleConstants.RuleMaxBytes)
        {
            violations.Add(new LintViolation(
                RelativePath: target.RelativePath,
                LineNumber: 1,
                RuleId: RuleId,
                Message: $"ルール本文サイズが上限 ({RuleConstants.RuleMaxBytes} bytes) を超えています: {bodyBytes} bytes"));
        }

        if (patterns.Count == 0)
        {
            violations.Add(new LintViolation(
                RelativePath: target.RelativePath,
                LineNumber: 1,
                RuleId: RuleId,
                Message: "frontmatter に paths が無い、または空です"));
            return violations;
        }

        foreach (string pattern in patterns)
        {
            if (!PathRuleMatcher.IsValidRepoRelativePattern(pattern, out _))
            {
                violations.Add(new LintViolation(
                    RelativePath: target.RelativePath,
                    LineNumber: 1,
                    RuleId: RuleId,
                    Message: $"paths は repo-root 相対で指定してください: {pattern}"));
            }
        }

        return violations;
    }
}
