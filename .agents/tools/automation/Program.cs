using System.Text;
using Automation.Commands;

namespace Automation;

/// <summary>
/// 外から呼ぶ CLI 入口。
/// 呼び出し経路で 2 つに分ける: hook（AI ホストからのイベント実行）と run（人間・AI・CI からの直接実行）。
/// </summary>
public static class Program
{
    public const int ExitSuccess = 0;
    public const int ExitFailure = 1;

    public static int Main(string[] args)
    {
        Console.InputEncoding = Encoding.UTF8;
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        if (args.Length == 0)
        {
            Console.Error.WriteLine("[automation] 入口を指定してください: hook --host <claude|codex|antigravity> | run <task> [args...]");
            return ExitFailure;
        }

        string repoRoot = ResolveRepoRoot();
        string entry = args[0];
        string[] restArgs = args[1..];

        switch (entry)
        {
            case "hook":
                return HookCommand.Run(
                    repoRoot: repoRoot,
                    args: restArgs,
                    stdin: Console.In,
                    stdout: Console.Out,
                    stderr: Console.Error);

            case "run":
                return RunCommand.Run(
                    repoRoot: repoRoot,
                    args: restArgs,
                    stdout: Console.Out,
                    stderr: Console.Error);

            default:
                Console.Error.WriteLine($"[automation] 未知の入口です: {entry}");
                return ExitFailure;
        }
    }

    /// <summary>
    /// 実行中のアセンブリ配置または現在ディレクトリから `.agents` を持つリポジトリルートを解決する。
    /// </summary>
    public static string ResolveRepoRoot(string? startDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(startDirectory))
        {
            string? resolved = FindRepoRootFrom(startDirectory);
            if (resolved is not null)
            {
                return resolved;
            }

            return Path.GetFullPath(startDirectory);
        }

        string? fromBase = FindRepoRootFrom(AppContext.BaseDirectory);
        if (fromBase is not null)
        {
            return fromBase;
        }

        string? fromCurrent = FindRepoRootFrom(Environment.CurrentDirectory);
        if (fromCurrent is not null)
        {
            return fromCurrent;
        }

        return Environment.CurrentDirectory;
    }

    private static string? FindRepoRootFrom(string? startDirectory)
    {
        if (string.IsNullOrWhiteSpace(startDirectory))
        {
            return null;
        }

        DirectoryInfo? current = new DirectoryInfo(Path.GetFullPath(startDirectory));

        while (current is not null)
        {
            string agentsDir = Path.Combine(current.FullName, ".agents");
            if (Directory.Exists(agentsDir))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        return null;
    }
}
