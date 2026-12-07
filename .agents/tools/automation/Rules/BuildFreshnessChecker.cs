using System.Reflection;

namespace Automation.Rules;

/// <summary>
/// .agents/tools/ 配下のソースが実行中バイナリより新しいか、またはファイル構成が変化したかを判定し、再ビルド案内文を生成する。
/// ビルド自体は行わず、現在の実行版に未反映である事実と再ビルドコマンドだけを伝える。
/// </summary>
public static class BuildFreshnessChecker
{
    public const string RebuildCommand = "dotnet build ./.agents/tools/automation/Automation.csproj -c Release -v q";
    public const string SourceManifestMetadataKey = "AutomationSourceManifest";

    /// <summary>
    /// 実行中アセンブリの更新時刻より新しいビルド入力（.cs / .csproj / .props / .targets）が存在するか、
    /// ビルド時の入力ファイル一覧から追加・削除があれば案内文を返す。最新なら null。
    /// </summary>
    public static string? BuildRebuildNoticeIfStale(
        string repoRoot,
        DateTimeOffset? assemblyTimestampUtc = null,
        IReadOnlyCollection<string>? expectedSourcePaths = null)
    {
        if (string.IsNullOrWhiteSpace(repoRoot))
        {
            return null;
        }

        string toolsDir = Path.Combine(repoRoot, ".agents", "tools", "automation");
        if (!Directory.Exists(toolsDir))
        {
            return null;
        }

        DateTimeOffset? threshold = ResolveAssemblyTimestampUtc(assemblyTimestampUtc);
        if (!threshold.HasValue)
        {
            return null;
        }

        if (HasNewerSourceFile(toolsDir, threshold.Value.UtcDateTime))
        {
            return $"[automation] .agents/tools/automation/ のソースが実行中バイナリより新しいため、再ビルドしてください: {RebuildCommand}";
        }

        IReadOnlyCollection<string>? manifest = expectedSourcePaths;
        if (manifest is null && !assemblyTimestampUtc.HasValue)
        {
            manifest = LoadEmbeddedSourceManifest();
        }

        if (manifest is not null && HasSourceManifestMismatch(toolsDir, manifest))
        {
            return $"[automation] .agents/tools/automation/ のソース構成が実行中バイナリと異なるため、再ビルドしてください: {RebuildCommand}";
        }

        return null;
    }

    /// <summary>
    /// 編集された相対パス一覧に、再ビルド対象の Automation ビルド入力（.cs / .csproj / .props / .targets、全階層の bin・obj 除く）が含まれるかを判定する。
    /// </summary>
    public static bool ContainsToolsSource(IReadOnlyList<string> relativePaths)
    {
        foreach (string path in relativePaths)
        {
            if (!path.StartsWith(RuleConstants.ToolsSourcePrefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!IsSourceExtension(path))
            {
                continue;
            }

            string remainder = path[RuleConstants.ToolsSourcePrefix.Length..];
            if (HasIgnoredDirectorySegment(remainder))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private static DateTimeOffset? ResolveAssemblyTimestampUtc(DateTimeOffset? assemblyTimestampUtc)
    {
        if (assemblyTimestampUtc.HasValue)
        {
            return assemblyTimestampUtc.Value;
        }

        string location = typeof(BuildFreshnessChecker).Assembly.Location;
        if (string.IsNullOrWhiteSpace(location) || !File.Exists(location))
        {
            return null;
        }

        return new DateTimeOffset(File.GetLastWriteTimeUtc(location), TimeSpan.Zero);
    }

    private static IReadOnlyCollection<string>? LoadEmbeddedSourceManifest()
    {
        foreach (AssemblyMetadataAttribute attr in typeof(BuildFreshnessChecker).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
        {
            if (!string.Equals(attr.Key, SourceManifestMetadataKey, StringComparison.Ordinal))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(attr.Value))
            {
                return Array.Empty<string>();
            }

            string[] entries = attr.Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            for (int i = 0; i < entries.Length; i++)
            {
                entries[i] = entries[i].Replace('\\', '/');
            }

            return entries;
        }

        return null;
    }

    private static bool HasSourceManifestMismatch(string toolsDir, IReadOnlyCollection<string> expectedPaths)
    {
        HashSet<string> expected = new HashSet<string>(expectedPaths, StringComparer.OrdinalIgnoreCase);
        HashSet<string> actual = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        CollectSourceRelativePaths(baseDir: toolsDir, currentDir: toolsDir, results: actual);
        return !expected.SetEquals(actual);
    }

    private static void CollectSourceRelativePaths(string baseDir, string currentDir, HashSet<string> results)
    {
        foreach (string file in Directory.EnumerateFiles(currentDir, "*", SearchOption.TopDirectoryOnly))
        {
            if (!IsSourceExtension(file))
            {
                continue;
            }

            string relativePath = Path.GetRelativePath(relativeTo: baseDir, path: file).Replace('\\', '/');
            results.Add(relativePath);
        }

        foreach (string subDir in Directory.EnumerateDirectories(currentDir, "*", SearchOption.TopDirectoryOnly))
        {
            string name = Path.GetFileName(subDir);
            if (string.Equals(name, "bin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "obj", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            CollectSourceRelativePaths(baseDir: baseDir, currentDir: subDir, results: results);
        }
    }

    private static bool HasNewerSourceFile(string directory, DateTime thresholdUtc)
    {
        foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly))
        {
            if (!IsSourceExtension(file))
            {
                continue;
            }

            if (File.GetLastWriteTimeUtc(file) > thresholdUtc)
            {
                return true;
            }
        }

        foreach (string subDir in Directory.EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly))
        {
            string name = Path.GetFileName(subDir);
            if (string.Equals(name, "bin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "obj", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (HasNewerSourceFile(subDir, thresholdUtc))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasIgnoredDirectorySegment(string relativePathUnderTools)
    {
        string[] segments = relativePathUnderTools.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
        // 末尾はファイル名のため、親ディレクトリ部分だけを対象にする
        for (int i = 0; i < segments.Length - 1; i++)
        {
            if (string.Equals(segments[i], "bin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(segments[i], "obj", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSourceExtension(string path)
    {
        return path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".props", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".targets", StringComparison.OrdinalIgnoreCase);
    }
}
