using System.Text;
using System.Text.Json;
using Automation.Context;

namespace Automation.Lint.Shared;

internal static class UnityAssets
{
    /// <summary>
    /// 全体検査時に Assets のファイルとフォルダに対応する .meta と GUID を照合する。
    /// Unity が読み込みを保留する Samples~ フォルダ自身には .meta を求めない。
    /// </summary>
    internal static IReadOnlyList<LintViolation> Inspect(IReadOnlyList<LintTarget> targets, bool full)
    {
        List<LintViolation> violations = new();
        Dictionary<Guid, string>? guidOwners = full ? new() : null;
        List<LintTarget> assets = targets.Where(IsAsset).ToList();

        foreach (LintTarget target in assets)
        {
            string path = target.RelativePath;
            bool isMeta = path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase);
            if (!isMeta && !path.EndsWith(".asmdef", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                byte[] bytes = File.ReadAllBytes(target.FullPath);
                string text = ContextReader.StrictUtf8.GetString(bytes).TrimStart('\uFEFF');
                if (isMeta)
                {
                    InspectGuid(path, text, guidOwners, violations);
                }
                else
                {
                    InspectAsmdef(path, text, violations);
                }
            }
            catch (DecoderFallbackException)
            {
                violations.Add(new LintViolation(path, 0, RuleId: "Utf8", Message: "不正な UTF-8 バイト列が含まれています"));
            }
            catch (JsonException ex)
            {
                int line = (int)(ex.LineNumber ?? 0) + 1;
                violations.Add(new LintViolation(path, line, RuleId: "UnityAsmdef", Message: $"JSON 構文エラー: {ex.Message}"));
            }
        }

        if (full)
        {
            InspectPairs(assets, violations);
        }

        return violations;
    }

    private static bool IsAsset(LintTarget target)
    {
        string path = target.RelativePath;
        if (!path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) || path.Contains("/.", StringComparison.Ordinal))
        {
            return false;
        }

        if (path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^5];
        }

        return !path.EndsWith('~')
            && !path.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
            && !path.EndsWith("/CVS", StringComparison.OrdinalIgnoreCase)
            && !path.Contains("/CVS/", StringComparison.OrdinalIgnoreCase);
    }

    private static void InspectAsmdef(string path, string text, List<LintViolation> violations)
    {
        using JsonDocument document = JsonDocument.Parse(text);
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("name", out JsonElement name)
            || name.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(name.GetString()))
        {
            violations.Add(new LintViolation(path, 0, RuleId: "UnityAsmdef", Message: "name に空でないアセンブリ名を指定してください"));
            return;
        }

        if (!root.TryGetProperty("references", out JsonElement references))
        {
            return;
        }

        if (references.ValueKind != JsonValueKind.Array
            || references.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String))
        {
            violations.Add(new LintViolation(path, 0, RuleId: "UnityAsmdef", Message: "references は文字列の配列で指定してください"));
        }
    }

    private static void InspectGuid(
        string path,
        string text,
        Dictionary<Guid, string>? guidOwners,
        List<LintViolation> violations)
    {
        using StringReader reader = new(text);
        int lineNumber = 0;
        int guidLine = 0;
        Guid guid = default;
        while (reader.ReadLine() is string line)
        {
            lineNumber++;
            if (!line.StartsWith("guid:", StringComparison.Ordinal))
            {
                continue;
            }

            ReadOnlySpan<char> value = line.AsSpan("guid:".Length).Trim();
            if (guidLine != 0 || !Guid.TryParseExact(input: value, format: "N", out guid))
            {
                violations.Add(new LintViolation(path, lineNumber, RuleId: "UnityGuid", Message: "最上位の guid には 32 桁の 16 進数を一つだけ指定してください"));
                return;
            }

            guidLine = lineNumber;
        }

        if (guidLine == 0)
        {
            violations.Add(new LintViolation(path, 0, RuleId: "UnityGuid", Message: "最上位の guid がありません"));
            return;
        }

        if (guidOwners != null && !guidOwners.TryAdd(guid, path))
        {
            violations.Add(new LintViolation(path, guidLine, RuleId: "UnityGuid", Message: $"guid が {guidOwners[guid]} と重複しています"));
        }
    }

    private static void InspectPairs(List<LintTarget> targets, List<LintViolation> violations)
    {
        StringComparer comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        HashSet<string> assets = new(comparer);
        Dictionary<string, LintTarget> metadata = new(comparer);
        foreach (LintTarget target in targets)
        {
            string path = target.RelativePath;
            if (path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
            {
                metadata[path[..^5]] = target;
            }
            else
            {
                assets.Add(path);
            }

            int slash = path.LastIndexOf('/');
            while (slash > "Assets".Length)
            {
                string folder = path[..slash];
                if (!folder.EndsWith('~') && !assets.Add(folder))
                {
                    break;
                }

                slash = folder.LastIndexOf('/');
            }
        }

        foreach (string path in assets)
        {
            if (!metadata.ContainsKey(path))
            {
                violations.Add(new LintViolation(path, 0, RuleId: "UnityMeta", Message: $"対応する {path}.meta がありません"));
            }
        }

        foreach ((string path, LintTarget meta) in metadata)
        {
            if (!assets.Contains(path) && !Directory.Exists(meta.FullPath[..^5]))
            {
                violations.Add(new LintViolation(meta.RelativePath, 0, RuleId: "UnityMeta", Message: $"対応するファイルまたはフォルダ {path} がありません"));
            }
        }
    }
}
