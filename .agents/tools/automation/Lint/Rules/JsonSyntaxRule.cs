using System.Text;
using System.Text.Json;
using Automation.Context;

namespace Automation.Lint.Rules;

/// <summary>
/// JSON ファイルが構文エラーなく解析できることを検証する。
/// </summary>
public sealed class JsonSyntaxRule : ILintRule
{
    public string RuleId => "JsonSyntax";
    public LintScope Scope => LintScope.QuickAndFull;

    public bool AppliesTo(string relativePath)
    {
        return relativePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
    }

    public IEnumerable<LintViolation> Evaluate(LintTarget target)
    {
        string text;

        try
        {
            byte[] bytes = File.ReadAllBytes(target.FullPath);
            text = ContextReader.StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            // 不正な UTF-8 は Utf8Rule 側で報告するため重複させない
            return Array.Empty<LintViolation>();
        }

        try
        {
            JsonDocumentOptions options = new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Disallow,
                AllowTrailingCommas = false,
            };

            using JsonDocument document = JsonDocument.Parse(text, options);
            return Array.Empty<LintViolation>();
        }
        catch (JsonException ex)
        {
            int lineNumber = ex.LineNumber.HasValue ? (int)ex.LineNumber.Value + 1 : 1;
            return new[]
            {
                new LintViolation(
                    RelativePath: target.RelativePath,
                    LineNumber: lineNumber,
                    RuleId: RuleId,
                    Message: $"JSON 構文エラー: {ex.Message}"),
            };
        }
    }
}
