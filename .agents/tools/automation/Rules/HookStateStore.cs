using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Automation.Rules;

/// <summary>
/// セッションごとの既読ルール・保留メッセージを OS 一時ディレクトリに保存し、リポジトリ内を汚さない。
/// 同時起動する Hook 同士の上書きを防ぐためファイルロックで更新を直列化する。
/// </summary>
public sealed class HookStateStore
{
    private static readonly Regex SafeKeyRegex = new Regex(
        "^[A-Za-z0-9_-]+$",
        RegexOptions.Compiled);

    private static readonly Regex ReservedWindowsNameRegex = new Regex(
        "^(con|prn|aux|nul|com[0-9]|lpt[0-9])$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly string _stateDirectory;

    public HookStateStore(string? stateDirectory = null)
    {
        _stateDirectory = string.IsNullOrWhiteSpace(stateDirectory)
            ? Path.Combine(Path.GetTempPath(), "automation-hook-state")
            : stateDirectory;
    }

    public void WithLock(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        WithLock(() =>
        {
            action();
            return true;
        });
    }

    public TResult WithLock<TResult>(Func<TResult> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        Directory.CreateDirectory(_stateDirectory);
        string lockPath = Path.Combine(_stateDirectory, ".lock");

        using FileStream lockStream = AcquireLockStream(lockPath);
        return action();
    }

    public HookState Load(string contextKey)
    {
        if (string.IsNullOrWhiteSpace(contextKey))
        {
            throw new ArgumentException("contextKey が空です", nameof(contextKey));
        }

        string path = GetStateFilePath(contextKey);
        if (!File.Exists(path))
        {
            return EmptyState();
        }

        string json = File.ReadAllText(path: path, encoding: Encoding.UTF8);
        PersistedState? persisted = JsonSerializer.Deserialize<PersistedState>(json);
        if (persisted is null || persisted.Injected is null)
        {
            throw new InvalidDataException("状態ファイルの形式が不正です");
        }

        HashSet<string> injected = new HashSet<string>(persisted.Injected, StringComparer.Ordinal);
        IReadOnlyList<string> pendingKeys = (IReadOnlyList<string>?)persisted.Pending ?? Array.Empty<string>();
        IReadOnlyList<string> pendingMessages = (IReadOnlyList<string>?)persisted.PendingMessages ?? Array.Empty<string>();

        File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
        return new HookState(injected, pendingKeys, pendingMessages);
    }

    public void Save(string contextKey, HookState state)
    {
        if (string.IsNullOrWhiteSpace(contextKey))
        {
            throw new ArgumentException("contextKey が空です", nameof(contextKey));
        }

        ArgumentNullException.ThrowIfNull(state);

        Directory.CreateDirectory(_stateDirectory);
        string safeKey = GetSafeKey(contextKey);
        string targetPath = Path.Combine(_stateDirectory, safeKey + ".json");
        string tempPath = Path.Combine(_stateDirectory, $"{safeKey}.{Guid.NewGuid():N}.tmp");

        List<string> sortedInjected = new List<string>(state.InjectedRuleKeys);
        sortedInjected.Sort(StringComparer.Ordinal);

        PersistedState payload = new PersistedState
        {
            Injected = sortedInjected,
            Pending = DeduplicatePreservingOrder(state.PendingRuleKeys),
            PendingMessages = DeduplicatePreservingOrder(state.PendingMessages),
        };

        string json = JsonSerializer.Serialize(payload);

        try
        {
            File.WriteAllText(
                path: tempPath,
                contents: json,
                encoding: new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(sourceFileName: tempPath, destFileName: targetPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    /// <summary>
    /// セッションのリセット時に本体状態と配下のサブエージェント状態ファイルをまとめて削除する。
    /// </summary>
    public void Reset(string sessionKey, bool includeSubagents)
    {
        if (string.IsNullOrWhiteSpace(sessionKey))
        {
            throw new ArgumentException("sessionKey が空です", nameof(sessionKey));
        }

        string safeKey = GetSafeKey(sessionKey);
        string mainPath = Path.Combine(_stateDirectory, safeKey + ".json");
        DeleteIfExists(mainPath);

        if (!includeSubagents || !Directory.Exists(_stateDirectory))
        {
            return;
        }

        string[] subagentFiles = Directory.GetFiles(_stateDirectory, safeKey + "--*.json", SearchOption.TopDirectoryOnly);
        foreach (string subagentFile in subagentFiles)
        {
            DeleteIfExists(subagentFile);
        }
    }

    public void CleanupExpired(TimeSpan maxAge)
    {
        if (!Directory.Exists(_stateDirectory))
        {
            return;
        }

        DateTime cutoffUtc = DateTime.UtcNow - maxAge;
        string[] stateFiles = Directory.GetFiles(_stateDirectory, "*.json", SearchOption.TopDirectoryOnly);

        foreach (string file in stateFiles)
        {
            try
            {
                if (File.GetLastWriteTimeUtc(file) < cutoffUtc)
                {
                    File.Delete(file);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private string GetStateFilePath(string contextKey)
    {
        return Path.Combine(_stateDirectory, GetSafeKey(contextKey) + ".json");
    }

    private static string GetSafeKey(string rawKey)
    {
        if (!rawKey.Contains("--", StringComparison.Ordinal))
        {
            return GetSafeSingleKey(rawKey);
        }

        // セッション ID とサブエージェント ID を個別に安全化し、Reset の "--*.json" 検索と一致させる
        string[] parts = rawKey.Split("--");
        for (int i = 0; i < parts.Length; i++)
        {
            parts[i] = GetSafeSingleKey(parts[i]);
        }

        return string.Join("--", parts);
    }

    private static string GetSafeSingleKey(string rawPart)
    {
        if (SafeKeyRegex.IsMatch(rawPart) && !ReservedWindowsNameRegex.IsMatch(rawPart))
        {
            return rawPart;
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(rawPart));
        return Convert.ToHexStringLower(hash);
    }

    private static FileStream AcquireLockStream(string lockPath)
    {
        const int maxWaitMs = 5000;
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(maxWaitMs);

        while (true)
        {
            try
            {
                return new FileStream(
                    lockPath,
                    FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.None);
            }
            catch (IOException) when (DateTime.UtcNow < deadline)
            {
                Thread.Sleep(15);
            }
        }
    }

    private static HookState EmptyState()
    {
        return new HookState(
            InjectedRuleKeys: new HashSet<string>(StringComparer.Ordinal),
            PendingRuleKeys: Array.Empty<string>(),
            PendingMessages: Array.Empty<string>());
    }

    private static List<string> DeduplicatePreservingOrder(IReadOnlyList<string> items)
    {
        List<string> result = new List<string>();
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (string item in items)
        {
            if (seen.Add(item))
            {
                result.Add(item);
            }
        }

        return result;
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private sealed class PersistedState
    {
        public List<string>? Injected { get; set; }
        public List<string>? Pending { get; set; }
        public List<string>? PendingMessages { get; set; }
    }
}
