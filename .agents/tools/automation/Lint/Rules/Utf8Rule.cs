using System.Text;
using Automation.Context;

namespace Automation.Lint.Rules;

/// <summary>
/// テキストファイルが不正な UTF-8 バイト列を含んでいないことを検証する。
/// </summary>
public sealed class Utf8Rule : ILintRule
{
    private static readonly HashSet<string> TextExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".md", ".txt", ".json", ".yml", ".yaml",
        ".cs", ".csproj", ".sln", ".slnx", ".props", ".targets",
        ".xml", ".config", ".py", ".sh", ".ps1", ".cmd", ".bat",
    };

    private static readonly HashSet<string> TextFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".editorconfig",
        ".gitignore",
        ".gitattributes",
    };

    public string RuleId => "Utf8";
    public LintScope Scope => LintScope.QuickAndFull;

    public bool AppliesTo(string relativePath)
    {
        string fileName = Path.GetFileName(relativePath);
        if (TextFileNames.Contains(fileName))
        {
            return true;
        }

        string extension = Path.GetExtension(relativePath);
        return TextExtensions.Contains(extension);
    }

    public IEnumerable<LintViolation> Evaluate(LintTarget target)
    {
        byte[] bytes = File.ReadAllBytes(target.FullPath);

        try
        {
            ContextReader.StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException ex)
        {
            int lineNumber = CountLineNumber(bytes, ex.Index);
            return new[]
            {
                new LintViolation(
                    RelativePath: target.RelativePath,
                    LineNumber: lineNumber,
                    RuleId: RuleId,
                    Message: $"不正な UTF-8 バイト列が含まれています: {ex.Message}"),
            };
        }

        return Array.Empty<LintViolation>();
    }

    private static int CountLineNumber(byte[] bytes, int byteIndex)
    {
        int limit = Math.Clamp(byteIndex, min: 0, max: bytes.Length);
        int line = 1;

        for (int i = 0; i < limit; i++)
        {
            if (bytes[i] == (byte)'\n')
            {
                line++;
            }
        }

        return line;
    }
}
