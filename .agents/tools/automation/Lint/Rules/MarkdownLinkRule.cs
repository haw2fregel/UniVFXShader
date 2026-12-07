using System.Text;
using System.Text.RegularExpressions;
using Automation.Context;

namespace Automation.Lint.Rules;

/// <summary>
/// Markdown 内の相対リンク先ファイル・ディレクトリがリポジトリ内に実在することを検証する。
/// 複数ファイルにまたがるため全体・指定ファイル検査（FullOnly）でのみ実行する。
/// </summary>
public sealed class MarkdownLinkRule : ILintRule
{
    private static readonly Regex InlineCodeRegex = new Regex(
        @"`[^`]*`",
        RegexOptions.Compiled);

    private static readonly string[] ExternalPrefixes =
    {
        "http://",
        "https://",
        "mailto:",
        "tel:",
        "data:",
    };

    public string RuleId => "MarkdownLink";
    public LintScope Scope => LintScope.FullOnly;

    public bool AppliesTo(string relativePath)
    {
        return relativePath.EndsWith(".md", StringComparison.OrdinalIgnoreCase);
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
            return Array.Empty<LintViolation>();
        }

        List<LintViolation> violations = new List<LintViolation>();
        string? sourceDirectory = Path.GetDirectoryName(target.FullPath);
        string[] lines = text.Split('\n');
        char? activeFenceChar = null;
        int activeFenceLength = 0;

        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index].TrimEnd('\r');
            string trimmed = line.TrimStart();

            if (activeFenceChar.HasValue)
            {
                if (IsClosingFence(trimmed, activeFenceChar.Value, activeFenceLength))
                {
                    activeFenceChar = null;
                    activeFenceLength = 0;
                }

                continue;
            }

            if (TryGetOpeningFence(trimmed, out char fenceChar, out int fenceLength))
            {
                activeFenceChar = fenceChar;
                activeFenceLength = fenceLength;
                continue;
            }

            string lineWithoutInlineCode = InlineCodeRegex.Replace(input: line, replacement: string.Empty);

            foreach (string rawTarget in ExtractLinkTargets(lineWithoutInlineCode))
            {
                string unwrappedTarget = UnwrapAngleBrackets(rawTarget);
                if (IsExternalOrAnchorOnly(unwrappedTarget))
                {
                    continue;
                }

                string pathPart = StripQueryAndFragment(unwrappedTarget);
                if (string.IsNullOrEmpty(pathPart))
                {
                    continue;
                }

                if (!TargetExistsInsideRepo(
                    repoRoot: target.RepoRoot,
                    sourceDirectory: sourceDirectory,
                    relativeOrRootedPath: pathPart))
                {
                    violations.Add(new LintViolation(
                        RelativePath: target.RelativePath,
                        LineNumber: index + 1,
                        RuleId: RuleId,
                        Message: $"リンク先が存在しません: {unwrappedTarget}"));
                }
            }
        }

        return violations;
    }

    private static bool TryGetOpeningFence(string trimmedLine, out char fenceChar, out int fenceLength)
    {
        fenceChar = default;
        fenceLength = 0;

        if (trimmedLine.Length < 3)
        {
            return false;
        }

        char first = trimmedLine[0];
        if (first != '`' && first != '~')
        {
            return false;
        }

        int count = 0;
        while (count < trimmedLine.Length && trimmedLine[count] == first)
        {
            count++;
        }

        if (count < 3)
        {
            return false;
        }

        fenceChar = first;
        fenceLength = count;
        return true;
    }

    private static bool IsClosingFence(string trimmedLine, char fenceChar, int minLength)
    {
        int count = 0;
        while (count < trimmedLine.Length && trimmedLine[count] == fenceChar)
        {
            count++;
        }

        if (count < minLength)
        {
            return false;
        }

        for (int i = count; i < trimmedLine.Length; i++)
        {
            if (!char.IsWhiteSpace(trimmedLine[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static IReadOnlyList<string> ExtractLinkTargets(string line)
    {
        List<string> targets = new List<string>();
        int index = 0;

        while (index < line.Length)
        {
            int openBracket = line.IndexOf('[', index);
            if (openBracket < 0)
            {
                break;
            }

            int closeBracket = line.IndexOf(']', openBracket + 1);
            if (closeBracket < 0)
            {
                break;
            }

            if (closeBracket + 1 >= line.Length || line[closeBracket + 1] != '(')
            {
                index = closeBracket + 1;
                continue;
            }

            int pos = closeBracket + 2;
            while (pos < line.Length && char.IsWhiteSpace(line[pos]))
            {
                pos++;
            }

            if (pos >= line.Length)
            {
                break;
            }

            if (line[pos] == '<')
            {
                int closeAngle = line.IndexOf('>', pos + 1);
                if (closeAngle < 0)
                {
                    index = pos + 1;
                    continue;
                }

                int closeParen = line.IndexOf(')', closeAngle + 1);
                if (closeParen < 0)
                {
                    index = closeAngle + 1;
                    continue;
                }

                string targetText = line.Substring(pos, closeAngle - pos + 1);
                targets.Add(targetText);
                index = closeParen + 1;
                continue;
            }

            int targetStart = pos;
            int parenDepth = 0;
            int targetEnd = -1;
            int closingParen = -1;

            while (pos < line.Length)
            {
                char ch = line[pos];

                if (ch == '(')
                {
                    parenDepth++;
                    pos++;
                    continue;
                }

                if (ch == ')')
                {
                    if (parenDepth == 0)
                    {
                        targetEnd = pos;
                        closingParen = pos;
                        break;
                    }

                    parenDepth--;
                    pos++;
                    continue;
                }

                if (char.IsWhiteSpace(ch) && parenDepth == 0)
                {
                    targetEnd = pos;
                    closingParen = line.IndexOf(')', pos + 1);
                    break;
                }

                pos++;
            }

            if (targetEnd > targetStart && closingParen >= 0)
            {
                targets.Add(line.Substring(targetStart, targetEnd - targetStart));
                index = closingParen + 1;
            }
            else
            {
                index = closeBracket + 2;
            }
        }

        return targets;
    }

    private static string UnwrapAngleBrackets(string rawTarget)
    {
        string trimmed = rawTarget.Trim();
        if (trimmed.StartsWith('<') && trimmed.EndsWith('>') && trimmed.Length >= 2)
        {
            return trimmed.Substring(1, trimmed.Length - 2).Trim();
        }

        return trimmed;
    }

    private static bool IsExternalOrAnchorOnly(string rawTarget)
    {
        if (rawTarget.StartsWith('#'))
        {
            return true;
        }

        foreach (string prefix in ExternalPrefixes)
        {
            if (rawTarget.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string StripQueryAndFragment(string rawTarget)
    {
        string cleaned = rawTarget.Trim();
        if (cleaned.StartsWith('<') && cleaned.EndsWith('>') && cleaned.Length >= 2)
        {
            cleaned = cleaned.Substring(1, cleaned.Length - 2);
        }

        int hashIndex = cleaned.IndexOf('#');
        if (hashIndex >= 0)
        {
            cleaned = cleaned.Substring(0, hashIndex);
        }

        int queryIndex = cleaned.IndexOf('?');
        if (queryIndex >= 0)
        {
            cleaned = cleaned.Substring(0, queryIndex);
        }

        try
        {
            return Uri.UnescapeDataString(cleaned);
        }
        catch (UriFormatException)
        {
            return cleaned;
        }
    }

    private static bool TargetExistsInsideRepo(string repoRoot, string? sourceDirectory, string relativeOrRootedPath)
    {
        string normalizedRoot = Path.GetFullPath(repoRoot);
        string baseDir = relativeOrRootedPath.StartsWith('/')
            ? normalizedRoot
            : (sourceDirectory ?? normalizedRoot);

        string trimmed = relativeOrRootedPath.TrimStart('/');
        string fullPath = Path.GetFullPath(Path.Combine(baseDir, trimmed));
        string relativeToRepo = Path.GetRelativePath(relativeTo: normalizedRoot, path: fullPath).Replace('\\', '/');

        if (Path.IsPathRooted(relativeToRepo)
            || string.Equals(relativeToRepo, "..", StringComparison.Ordinal)
            || relativeToRepo.StartsWith("../", StringComparison.Ordinal))
        {
            return false;
        }

        return File.Exists(fullPath) || Directory.Exists(fullPath);
    }
}
