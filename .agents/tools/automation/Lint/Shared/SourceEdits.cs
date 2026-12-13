using System.Text;

namespace Automation.Lint.Shared;

/// <summary>
/// 元のバイト列と照合して編集の競合を検出する。BOM と既存の改行を維持する。
/// </summary>
internal sealed record SourceEdit(string FullPath, byte[] Original, string Replacement)
{
    internal static IReadOnlyList<string> Apply(IReadOnlyList<SourceEdit> edits)
    {
        if (edits.Count == 0)
        {
            return [];
        }

        foreach (SourceEdit edit in edits)
        {
            edit.VerifyContents(edit.FullPath, edit.Original);
        }

        var files = new List<(SourceEdit Edit, string Temp, string Backup)>(edits.Count);
        int replaced = 0;
        try
        {
            foreach (SourceEdit edit in edits)
            {
                string directory = Path.GetDirectoryName(edit.FullPath)!;
                string temp = Path.Combine(path1: directory, path2: $".{Guid.NewGuid():N}.tmp");
                using FileStream output = File.Open(temp, FileMode.CreateNew, FileAccess.Write);
                files.Add((edit, temp, temp + ".bak"));

                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(output.SafeFileHandle, File.GetUnixFileMode(edit.FullPath));
                }

                output.Write(edit.GetReplacementBytes());
            }

            foreach (var file in files)
            {
                file.Edit.VerifyContents(file.Edit.FullPath, file.Edit.Original);
                File.Replace(
                    sourceFileName: file.Temp,
                    destinationFileName: file.Edit.FullPath,
                    destinationBackupFileName: file.Backup);
                replaced++;
                file.Edit.VerifyContents(file.Backup, file.Edit.Original);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            var failures = new List<string>();
            for (int i = replaced - 1; i >= 0; i--)
            {
                var file = files[i];
                try
                {
                    file.Edit.VerifyContents(file.Edit.FullPath, file.Edit.GetReplacementBytes());
                    File.Move(sourceFileName: file.Backup, destFileName: file.Edit.FullPath, overwrite: true);
                }
                catch (Exception restoreError) when (restoreError is IOException or UnauthorizedAccessException)
                {
                    failures.Add($"{file.Edit.FullPath} を復元できません。退避先は {file.Backup} です。{restoreError.Message}");
                }
            }

            if (failures.Count > 0)
            {
                throw new IOException(error.Message + Environment.NewLine + string.Join(Environment.NewLine, failures), error);
            }

            throw;
        }
        finally
        {
            for (int i = replaced; i < files.Count; i++)
            {
                File.Delete(files[i].Temp);
            }
        }

        // 全ファイルの置換が確定した後の退避ファイル削除失敗は、保存失敗と区別して呼び出し元へ返す。
        var leftoverBackups = new List<string>();
        foreach (var file in files)
        {
            try
            {
                File.Delete(file.Backup);
            }
            catch (Exception cleanupError) when (cleanupError is IOException or UnauthorizedAccessException)
            {
                leftoverBackups.Add($"{file.Backup} ({cleanupError.Message})");
            }
        }

        return leftoverBackups;
    }

    private void VerifyContents(string path, byte[] expected)
    {
        if ((File.GetAttributes(path) & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != 0)
        {
            throw new IOException($"{FullPath} は読み取り専用またはリンクのため修正できません。");
        }

        if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(expected))
        {
            throw new IOException($"{FullPath} は検査中に変更されました。");
        }
    }

    private byte[] GetReplacementBytes()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(Replacement);
        if (Original.AsSpan().StartsWith(Encoding.UTF8.Preamble))
        {
            return [.. Encoding.UTF8.Preamble, .. bytes];
        }

        return bytes;
    }
}
