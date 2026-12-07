using System.Text;

namespace Automation.Context;

/// <summary>
/// リポジトリの状態を変えずに共有コンテキスト（.agents/context/project-context.md）を読み込む。
/// </summary>
public static class ContextReader
{
    public const string ContextRelativePath = ".agents/context/project-context.md";

    internal static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    /// <summary>
    /// 読み込みに失敗した場合は例外ではなく false とエラー文を返す。
    /// </summary>
    public static bool TryRead(string repoRoot, out string content, out string errorMessage)
    {
        content = string.Empty;
        errorMessage = string.Empty;

        if (string.IsNullOrWhiteSpace(repoRoot))
        {
            errorMessage = "repoRoot が空です";
            return false;
        }

        string contextPath = Path.Combine(repoRoot, ".agents", "context", "project-context.md");

        try
        {
            byte[] bytes = File.ReadAllBytes(contextPath);
            content = StrictUtf8.GetString(bytes);
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = $"project context を出力できない: {contextPath}: {ex.Message}";
            return false;
        }
    }
}
