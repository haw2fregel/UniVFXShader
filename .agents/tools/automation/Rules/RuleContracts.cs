namespace Automation.Rules;

/// <summary>
/// 3 ホスト共通のツール名・境界定数とデータ型。
/// </summary>
public static class RuleConstants
{
    public const int MaxStateAgeDays = 7;
    public const int RuleMaxBytes = 24000;
    public const string ToolsSourcePrefix = ".agents/tools/automation/";

    public static readonly IReadOnlySet<string> ClaudeCodexPathTools = new HashSet<string>(StringComparer.Ordinal)
    {
        "Read", "Write", "Edit", "MultiEdit", "Glob", "Grep", "NotebookEdit",
    };

    public static readonly IReadOnlySet<string> ClaudeCodexEditTools = new HashSet<string>(StringComparer.Ordinal)
    {
        "Write", "Edit", "MultiEdit", "NotebookEdit", "apply_patch",
    };

    public static readonly IReadOnlySet<string> ClaudeCodexCommandTools = new HashSet<string>(StringComparer.Ordinal)
    {
        "Bash", "exec_command", "shell", "shell_command", "apply_patch",
    };

    public static readonly IReadOnlySet<string> AntigravityPathTools = new HashSet<string>(StringComparer.Ordinal)
    {
        "read_file", "write_file", "edit_file",
        "view_file", "view_file_outline", "view_code_item",
        "write_to_file", "replace_file_content", "multi_replace_file_content",
        "grep_search", "find_by_name", "list_dir",
    };

    public static readonly IReadOnlySet<string> AntigravityEditTools = new HashSet<string>(StringComparer.Ordinal)
    {
        "write_file", "edit_file", "write_to_file", "replace_file_content", "multi_replace_file_content",
    };

    public static readonly IReadOnlySet<string> AntigravityCommandTools = new HashSet<string>(StringComparer.Ordinal)
    {
        "run_command",
    };
}

public sealed record PathRuleEntry(
    string NormalizedKey,
    IReadOnlyList<string> Patterns,
    string Body);

/// <summary>
/// パス照合だけで一致したルールと、そのルール内で一致した paths パターン（元の表記・定義順）。
/// </summary>
public sealed record PathRuleMatch(
    string RuleRelativePath,
    IReadOnlyList<string> MatchedPatterns);

public sealed record HookState(
    IReadOnlySet<string> InjectedRuleKeys,
    IReadOnlyList<string> PendingRuleKeys,
    IReadOnlyList<string> PendingMessages);
