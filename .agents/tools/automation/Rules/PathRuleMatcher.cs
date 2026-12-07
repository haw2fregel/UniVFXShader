using System.Text;
using System.Text.RegularExpressions;
using Automation.Context;

namespace Automation.Rules;

/// <summary>
/// .agents/rules/*.md の frontmatter 解析と、対象パス・コマンドとの照合を担当する。
/// </summary>
public static class PathRuleMatcher
{
    public const string RulesRelativeDir = ".agents/rules";

    private static readonly Regex BraceGroupRegex = new Regex(
        @"\{([^{}]*,[^{}]*)\}",
        RegexOptions.Compiled);

    /// <summary>
    /// ルール本文から YAML frontmatter の paths 一覧と本文を分離する。
    /// 構造不正・paths 欠落時は例外を投げず警告を stderr へ出してスキップする。
    /// </summary>
    public static IReadOnlyList<PathRuleEntry> LoadValidRules(string repoRoot, TextWriter stderr)
    {
        List<PathRuleEntry> entries = new List<PathRuleEntry>();

        foreach (LoadedRule loaded in LoadValidRuleFiles(repoRoot, stderr))
        {
            entries.Add(loaded.Entry);
        }

        return entries;
    }

    /// <summary>
    /// LoadValidRules と同じ規則でルールを読み込み、元の表記のファイル名を添えて返す。
    /// PathRuleEntry.NormalizedKey は小文字化されているため、表示用のファイル名はここで保持する。
    /// </summary>
    private static IReadOnlyList<LoadedRule> LoadValidRuleFiles(string repoRoot, TextWriter stderr)
    {
        if (string.IsNullOrWhiteSpace(repoRoot))
        {
            return Array.Empty<LoadedRule>();
        }

        string rulesDir = Path.Combine(repoRoot, ".agents", "rules");
        if (!Directory.Exists(rulesDir))
        {
            return Array.Empty<LoadedRule>();
        }

        string[] ruleFiles = Directory.GetFiles(rulesDir, "*.md", SearchOption.TopDirectoryOnly);
        Array.Sort(ruleFiles, StringComparer.OrdinalIgnoreCase);

        List<LoadedRule> entries = new List<LoadedRule>();

        foreach (string ruleFile in ruleFiles)
        {
            string fileName = Path.GetFileName(ruleFile);
            if (string.Equals(fileName, "README.md", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                byte[] bytes = File.ReadAllBytes(ruleFile);
                string text = ContextReader.StrictUtf8.GetString(bytes);

                if (!TryParseRule(text, out List<string> patterns, out string body, out string? parseError))
                {
                    stderr.WriteLine($"[path-rules] warn: ルールを読み飛ばす: {fileName}: {parseError}");
                    continue;
                }

                if (patterns.Count == 0)
                {
                    stderr.WriteLine($"[path-rules] warn: ルールを読み飛ばす: {fileName}: frontmatter に paths が無い、または空");
                    continue;
                }

                string normalizedKey = NormalizeSlashesAndCase(Path.GetFullPath(ruleFile));
                entries.Add(new LoadedRule(fileName, new PathRuleEntry(normalizedKey, patterns, body)));
            }
            catch (Exception ex)
            {
                stderr.WriteLine($"[path-rules] warn: ルールを読み飛ばす: {fileName}: {ex.Message}");
            }
        }

        return entries;
    }

    public static IReadOnlyList<PathRuleEntry> Match(
        string repoRoot,
        IReadOnlyList<string> relativePaths,
        IReadOnlyList<string> normalizedCommands,
        TextWriter stderr)
    {
        if (relativePaths.Count == 0 && normalizedCommands.Count == 0)
        {
            return Array.Empty<PathRuleEntry>();
        }

        IReadOnlyList<PathRuleEntry> rules = LoadValidRules(repoRoot, stderr);
        List<PathRuleEntry> matches = new List<PathRuleEntry>();

        foreach (PathRuleEntry rule in rules)
        {
            if (TryMatchRule(
                rule: rule,
                relativePaths: relativePaths,
                normalizedCommands: normalizedCommands,
                matchedPatterns: null,
                invalidReason: out string? invalidReason))
            {
                matches.Add(rule);
                continue;
            }

            if (invalidReason is not null)
            {
                WriteInvalidRuleWarning(stderr, Path.GetFileName(rule.NormalizedKey), invalidReason);
            }
        }

        return matches;
    }

    /// <summary>
    /// 1 つのリポジトリ相対パスに対し、パス照合だけで一致するルールと一致した paths パターンを返す。
    /// コマンド照合と HookStateStore の読み書きは行わないため、セッションの既読状態に影響しない。
    /// 結果はルールのファイル名昇順、MatchedPatterns は元の表記・定義順。
    /// 不正なルールファイルや paths パターンは Match と同じく stderr に警告を出して読み飛ばす。
    /// </summary>
    public static IReadOnlyList<PathRuleMatch> MatchPathsDetailed(
        string repoRoot,
        string normalizedRelativePath,
        TextWriter stderr)
    {
        return MatchPathsDetailed(repoRoot, new[] { normalizedRelativePath }, stderr)[0];
    }

    /// <summary>
    /// 複数パス版。ルールの読み込みと不正ルール・不正パターンの警告はパス数にかかわらず 1 回だけ行う。
    /// 戻り値は normalizedRelativePaths と同じ順・同じ件数で、各要素は単一パス版と同じ内容になる。
    /// </summary>
    internal static IReadOnlyList<IReadOnlyList<PathRuleMatch>> MatchPathsDetailed(
        string repoRoot,
        IReadOnlyList<string> normalizedRelativePaths,
        TextWriter stderr)
    {
        List<PathRuleMatch>[] results = new List<PathRuleMatch>[normalizedRelativePaths.Count];
        for (int i = 0; i < results.Length; i++)
        {
            results[i] = new List<PathRuleMatch>();
        }

        if (results.Length == 0)
        {
            return results;
        }

        foreach (LoadedRule loaded in LoadValidRuleFiles(repoRoot, stderr))
        {
            string ruleRelativePath = $"{RulesRelativeDir}/{loaded.FileName}";

            for (int i = 0; i < normalizedRelativePaths.Count; i++)
            {
                string normalizedRelativePath = normalizedRelativePaths[i];
                if (string.IsNullOrEmpty(normalizedRelativePath))
                {
                    continue;
                }

                List<string> matchedPatterns = new List<string>();

                if (TryMatchRule(
                    rule: loaded.Entry,
                    relativePaths: new[] { normalizedRelativePath },
                    normalizedCommands: Array.Empty<string>(),
                    matchedPatterns: matchedPatterns,
                    invalidReason: out string? invalidReason))
                {
                    results[i].Add(new PathRuleMatch(ruleRelativePath, matchedPatterns));
                    continue;
                }

                // パターンの検証は照合するパスに依存しないため、不正なルールは 1 回警告して全パスで読み飛ばす
                if (invalidReason is not null)
                {
                    WriteInvalidRuleWarning(stderr, loaded.FileName, invalidReason);
                    break;
                }
            }
        }

        return results;
    }

    public static bool GlobMatch(string normalizedRelativePath, string normalizedPattern)
    {
        if (string.IsNullOrEmpty(normalizedRelativePath) || string.IsNullOrEmpty(normalizedPattern))
        {
            return false;
        }

        string path = NormalizeSlashesAndCase(normalizedRelativePath);
        if (path.StartsWith("../", StringComparison.Ordinal))
        {
            return false;
        }

        string pattern = NormalizeSlashesAndCase(normalizedPattern);
        string[] pathParts = path.Split('/');

        foreach (string expanded in ExpandBraces(pattern))
        {
            if (GlobMatchExpanded(pathParts, expanded))
            {
                return true;
            }
        }

        return false;
    }

    public static string NormalizeRelativePath(string value, string cwd, string repoRoot)
    {
        return NormalizeRelativePathCore(value: value, cwd: cwd, repoRoot: repoRoot, toLowerCase: true);
    }

    public static string NormalizeRelativePathPreservingCase(string value, string cwd, string repoRoot)
    {
        return NormalizeRelativePathCore(value: value, cwd: cwd, repoRoot: repoRoot, toLowerCase: false);
    }

    private static string NormalizeRelativePathCore(string value, string cwd, string repoRoot, bool toLowerCase)
    {
        string normalizedRepoRoot = toLowerCase
            ? NormalizeSlashesAndCase(repoRoot)
            : NormalizeSlashes(repoRoot);
        string root = TrimTrailingSlash(NormalizePosixPath(normalizedRepoRoot));

        string effectiveCwd = string.IsNullOrWhiteSpace(cwd) ? repoRoot : cwd;
        string baseDir = toLowerCase
            ? NormalizeSlashesAndCase(effectiveCwd)
            : NormalizeSlashes(effectiveCwd);

        if (!IsRootedPath(baseDir))
        {
            baseDir = JoinPosix(left: root, right: baseDir);
        }

        string path = toLowerCase
            ? NormalizeSlashesAndCase(value)
            : NormalizeSlashes(value);
        if (!IsRootedPath(path))
        {
            path = JoinPosix(left: baseDir, right: path);
        }

        path = TrimTrailingSlash(NormalizePosixPath(path));

        StringComparison comparison = toLowerCase
            ? StringComparison.Ordinal
            : StringComparison.OrdinalIgnoreCase;

        if (string.Equals(path, root, comparison))
        {
            return ".";
        }

        if (path.StartsWith(root + "/", comparison))
        {
            return path.Substring(root.Length + 1);
        }

        return "../" + path;
    }

    /// <summary>
    /// RuleFrontmatterRule 等からも frontmatter 解析を再利用できるように公開する。
    /// </summary>
    internal static bool TryParseRule(
        string text,
        out List<string> patterns,
        out string body,
        out string? errorMessage)
    {
        patterns = new List<string>();
        body = string.Empty;
        errorMessage = null;

        int pos = 0;
        if (!TryReadLine(text, ref pos, out string firstLine)
            || !string.Equals(firstLine.Trim(), "---", StringComparison.Ordinal))
        {
            errorMessage = "frontmatter に paths が無い、または空";
            return false;
        }

        bool inPaths = false;

        while (TryReadLine(text, ref pos, out string line))
        {
            string trimmed = line.Trim();

            if (string.Equals(trimmed, "---", StringComparison.Ordinal))
            {
                body = pos < text.Length ? text.Substring(pos) : string.Empty;
                return true;
            }

            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith('#'))
            {
                continue;
            }

            if (trimmed.StartsWith("paths:", StringComparison.Ordinal))
            {
                inPaths = true;
                string tail = trimmed.Substring("paths:".Length).Trim();

                if (tail.StartsWith('[') && tail.EndsWith(']'))
                {
                    if (!TryParseInlineList(tail.Substring(1, tail.Length - 2), patterns, out errorMessage))
                    {
                        return false;
                    }
                }
                else if (!string.IsNullOrEmpty(tail) && !tail.StartsWith('#'))
                {
                    errorMessage = "paths は glob のリストで指定する";
                    return false;
                }
            }
            else if (inPaths && trimmed.StartsWith("- ", StringComparison.Ordinal))
            {
                string pattern = Unquote(trimmed.Substring(2));
                if (!string.IsNullOrEmpty(pattern))
                {
                    patterns.Add(pattern);
                }
            }
            else
            {
                inPaths = false;
            }
        }

        errorMessage = "frontmatter の終端 --- が無い";
        return false;
    }

    internal static bool IsValidRepoRelativePattern(string rawPattern, out string normalizedPattern)
    {
        normalizedPattern = NormalizePosixPath(NormalizeSlashesAndCase(rawPattern));

        if (string.IsNullOrWhiteSpace(normalizedPattern) || IsRootedPath(normalizedPattern))
        {
            return false;
        }

        string[] segments = normalizedPattern.Split('/');
        foreach (string segment in segments)
        {
            if (string.Equals(segment, "..", StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// ルールの全 paths パターンを検証しながら照合する。1 つでも不正なパターンがあれば一致なしとして invalidReason を返す。
    /// matchedPatterns を渡した時は、一致したパターンを元の表記・定義順で追加する（不正時は内容を保証しない）。
    /// </summary>
    private static bool TryMatchRule(
        PathRuleEntry rule,
        IReadOnlyList<string> relativePaths,
        IReadOnlyList<string> normalizedCommands,
        List<string>? matchedPatterns,
        out string? invalidReason)
    {
        invalidReason = null;
        bool hit = false;

        foreach (string rawPattern in rule.Patterns)
        {
            if (!IsValidRepoRelativePattern(rawPattern, out string normalizedPattern))
            {
                invalidReason = "paths は repo-root 相対で指定する";
                return false;
            }

            foreach (string expanded in ExpandBraces(normalizedPattern))
            {
                if (IsPathHit(relativePaths, expanded) || IsCommandHit(normalizedCommands, expanded))
                {
                    hit = true;
                    matchedPatterns?.Add(rawPattern);
                    break;
                }
            }
        }

        return hit;
    }

    private static void WriteInvalidRuleWarning(TextWriter stderr, string fileName, string invalidReason)
    {
        stderr.WriteLine($"[path-rules] warn: ルールを読み飛ばす: {fileName}: {invalidReason}");
    }

    private sealed record LoadedRule(string FileName, PathRuleEntry Entry);

    private static bool IsPathHit(IReadOnlyList<string> relativePaths, string expandedPattern)
    {
        foreach (string rawPath in relativePaths)
        {
            string normalizedPath = NormalizeSlashesAndCase(rawPath);
            if (string.IsNullOrEmpty(normalizedPath) || normalizedPath.StartsWith("../", StringComparison.Ordinal))
            {
                continue;
            }

            if (GlobMatchExpanded(normalizedPath.Split('/'), expandedPattern))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsCommandHit(IReadOnlyList<string> normalizedCommands, string expandedPattern)
    {
        if (normalizedCommands.Count == 0)
        {
            return false;
        }

        string prefix = StaticPrefix(expandedPattern);

        foreach (string command in normalizedCommands)
        {
            if (command.Contains(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static string StaticPrefix(string pattern)
    {
        string[] parts = pattern.Split('/');

        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].IndexOfAny(['*', '?', '[']) >= 0)
            {
                return string.Join('/', parts, startIndex: 0, count: i);
            }
        }

        if (parts.Length <= 1)
        {
            return string.Empty;
        }

        return string.Join('/', parts, startIndex: 0, count: parts.Length - 1);
    }

    private static List<string> ExpandBraces(string pattern)
    {
        Match match = BraceGroupRegex.Match(pattern);
        if (!match.Success)
        {
            return new List<string> { pattern };
        }

        string prefix = pattern.Substring(0, match.Index);
        string suffix = pattern.Substring(match.Index + match.Length);
        string[] choices = match.Groups[1].Value.Split(',');
        List<string> results = new List<string>();

        foreach (string choice in choices)
        {
            foreach (string expanded in ExpandBraces(prefix + choice + suffix))
            {
                results.Add(expanded);
            }
        }

        return results;
    }

    private static bool GlobMatchExpanded(string[] pathParts, string expandedPattern)
    {
        string[] patternParts = expandedPattern.Split('/');
        bool?[,] memo = new bool?[pathParts.Length + 1, patternParts.Length + 1];

        return MatchSegments(
            pathParts: pathParts,
            pathIndex: 0,
            patternParts: patternParts,
            patternIndex: 0,
            memo: memo);
    }

    private static bool MatchSegments(
        string[] pathParts,
        int pathIndex,
        string[] patternParts,
        int patternIndex,
        bool?[,] memo)
    {
        bool? cached = memo[pathIndex, patternIndex];
        if (cached.HasValue)
        {
            return cached.Value;
        }

        bool result;

        if (patternIndex == patternParts.Length)
        {
            result = pathIndex == pathParts.Length;
        }
        else if (string.Equals(patternParts[patternIndex], "**", StringComparison.Ordinal))
        {
            result = MatchSegments(
                    pathParts: pathParts,
                    pathIndex: pathIndex,
                    patternParts: patternParts,
                    patternIndex: patternIndex + 1,
                    memo: memo)
                || (pathIndex < pathParts.Length
                    && MatchSegments(
                        pathParts: pathParts,
                        pathIndex: pathIndex + 1,
                        patternParts: patternParts,
                        patternIndex: patternIndex,
                        memo: memo));
        }
        else
        {
            result = pathIndex < pathParts.Length
                && SegmentGlobMatch(text: pathParts[pathIndex], pattern: patternParts[patternIndex])
                && MatchSegments(
                    pathParts: pathParts,
                    pathIndex: pathIndex + 1,
                    patternParts: patternParts,
                    patternIndex: patternIndex + 1,
                    memo: memo);
        }

        memo[pathIndex, patternIndex] = result;
        return result;
    }

    private static bool SegmentGlobMatch(string text, string pattern)
    {
        return MatchSegmentChars(
            text: text,
            textIndex: 0,
            pattern: pattern,
            patternIndex: 0);
    }

    private static bool MatchSegmentChars(string text, int textIndex, string pattern, int patternIndex)
    {
        while (patternIndex < pattern.Length)
        {
            char p = pattern[patternIndex];

            if (p == '*')
            {
                while (patternIndex + 1 < pattern.Length && pattern[patternIndex + 1] == '*')
                {
                    patternIndex++;
                }

                if (patternIndex + 1 == pattern.Length)
                {
                    return true;
                }

                for (int nextText = textIndex; nextText <= text.Length; nextText++)
                {
                    if (MatchSegmentChars(
                        text: text,
                        textIndex: nextText,
                        pattern: pattern,
                        patternIndex: patternIndex + 1))
                    {
                        return true;
                    }
                }

                return false;
            }

            if (p == '?')
            {
                if (textIndex >= text.Length)
                {
                    return false;
                }

                textIndex++;
                patternIndex++;
                continue;
            }

            if (p == '[')
            {
                if (textIndex >= text.Length)
                {
                    return false;
                }

                if (TryMatchCharClass(
                    ch: text[textIndex],
                    pattern: pattern,
                    openIndex: patternIndex,
                    nextPatternIndex: out int nextPatternIndex))
                {
                    textIndex++;
                    patternIndex = nextPatternIndex;
                    continue;
                }

                // 閉じ括弧がない不正な文字クラスはリテラル '[' として扱う（fnmatch 準拠）
                if (nextPatternIndex == -1 && text[textIndex] == '[')
                {
                    textIndex++;
                    patternIndex++;
                    continue;
                }

                return false;
            }

            if (textIndex >= text.Length || text[textIndex] != p)
            {
                return false;
            }

            textIndex++;
            patternIndex++;
        }

        return textIndex == text.Length;
    }

    private static bool TryMatchCharClass(char ch, string pattern, int openIndex, out int nextPatternIndex)
    {
        int i = openIndex + 1;
        bool negate = false;

        if (i < pattern.Length && pattern[i] == '!')
        {
            negate = true;
            i++;
        }

        int contentStart = i;
        if (i < pattern.Length && pattern[i] == ']')
        {
            i++;
        }

        while (i < pattern.Length && pattern[i] != ']')
        {
            i++;
        }

        if (i >= pattern.Length)
        {
            nextPatternIndex = -1;
            return false;
        }

        int closeIndex = i;
        nextPatternIndex = closeIndex + 1;

        bool matched = false;
        int pos = contentStart;

        while (pos < closeIndex)
        {
            if (pos + 2 < closeIndex && pattern[pos + 1] == '-')
            {
                char start = pattern[pos];
                char end = pattern[pos + 2];
                if (ch >= start && ch <= end)
                {
                    matched = true;
                }

                pos += 3;
                continue;
            }

            if (ch == pattern[pos])
            {
                matched = true;
            }

            pos++;
        }

        return negate ? !matched : matched;
    }

    private static bool TryParseInlineList(string inner, List<string> patterns, out string? errorMessage)
    {
        errorMessage = null;
        StringBuilder current = new StringBuilder();
        char? quote = null;

        foreach (char ch in inner)
        {
            if (quote.HasValue)
            {
                if (ch == quote.Value)
                {
                    quote = null;
                }
                else
                {
                    current.Append(ch);
                }

                continue;
            }

            if (ch == '"' || ch == '\'')
            {
                quote = ch;
                continue;
            }

            if (ch == ',')
            {
                string item = current.ToString().Trim();
                if (!string.IsNullOrEmpty(item))
                {
                    patterns.Add(item);
                }

                current.Clear();
                continue;
            }

            current.Append(ch);
        }

        if (quote.HasValue)
        {
            errorMessage = "paths の引用符が閉じていない";
            return false;
        }

        string lastItem = current.ToString().Trim();
        if (!string.IsNullOrEmpty(lastItem))
        {
            patterns.Add(lastItem);
        }

        return true;
    }

    private static string Unquote(string value)
    {
        string trimmed = value.Trim();

        if (trimmed.Length >= 2 && trimmed[0] == trimmed[^1] && (trimmed[0] == '"' || trimmed[0] == '\''))
        {
            return trimmed.Substring(1, trimmed.Length - 2);
        }

        int commentIndex = trimmed.IndexOf(" #", StringComparison.Ordinal);
        if (commentIndex >= 0)
        {
            return trimmed.Substring(0, commentIndex).TrimEnd();
        }

        return trimmed;
    }

    private static bool TryReadLine(string text, ref int position, out string line)
    {
        if (position >= text.Length)
        {
            line = string.Empty;
            return false;
        }

        int newlineIndex = text.IndexOfAny(['\r', '\n'], position);
        if (newlineIndex < 0)
        {
            line = text.Substring(position);
            position = text.Length;
            return true;
        }

        line = text.Substring(position, newlineIndex - position);

        if (text[newlineIndex] == '\r' && newlineIndex + 1 < text.Length && text[newlineIndex + 1] == '\n')
        {
            position = newlineIndex + 2;
        }
        else
        {
            position = newlineIndex + 1;
        }

        return true;
    }

    private static string NormalizeSlashes(string value)
    {
        return value.Replace('\\', '/');
    }

    private static string NormalizeSlashesAndCase(string value)
    {
        return value.Replace('\\', '/').ToLowerInvariant();
    }

    private static bool IsRootedPath(string normalizedPath)
    {
        if (normalizedPath.StartsWith('/'))
        {
            return true;
        }

        return normalizedPath.Length >= 3
            && char.IsLetter(normalizedPath[0])
            && normalizedPath[1] == ':'
            && normalizedPath[2] == '/';
    }

    private static string JoinPosix(string left, string right)
    {
        string trimmedLeft = TrimTrailingSlash(left);
        if (string.IsNullOrEmpty(trimmedLeft))
        {
            return right;
        }

        return trimmedLeft + "/" + right.TrimStart('/');
    }

    private static string TrimTrailingSlash(string path)
    {
        if (path.Length <= 1)
        {
            return path;
        }

        if (path.Length == 3 && path[1] == ':' && path[2] == '/')
        {
            return path;
        }

        return path.TrimEnd('/');
    }

    private static string NormalizePosixPath(string path)
    {
        string prefix = string.Empty;
        string rest = path;

        if (path.Length >= 3 && char.IsLetter(path[0]) && path[1] == ':' && path[2] == '/')
        {
            prefix = path.Substring(0, 3);
            rest = path.Substring(3);
        }
        else if (path.StartsWith("//", StringComparison.Ordinal))
        {
            prefix = "//";
            rest = path.Substring(2);
        }
        else if (path.StartsWith('/'))
        {
            prefix = "/";
            rest = path.Substring(1);
        }

        List<string> stack = new List<string>();
        string[] segments = rest.Split('/', StringSplitOptions.RemoveEmptyEntries);

        foreach (string segment in segments)
        {
            if (string.Equals(segment, ".", StringComparison.Ordinal))
            {
                continue;
            }

            if (string.Equals(segment, "..", StringComparison.Ordinal))
            {
                if (stack.Count > 0 && !string.Equals(stack[^1], "..", StringComparison.Ordinal))
                {
                    stack.RemoveAt(stack.Count - 1);
                }
                else if (string.IsNullOrEmpty(prefix))
                {
                    stack.Add("..");
                }

                continue;
            }

            stack.Add(segment);
        }

        if (stack.Count == 0)
        {
            return string.IsNullOrEmpty(prefix) ? "." : prefix;
        }

        return prefix + string.Join('/', stack);
    }
}
