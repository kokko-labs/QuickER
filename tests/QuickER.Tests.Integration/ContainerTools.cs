using DotNet.Testcontainers.Containers;

namespace QuickER.Tests.Integration;

/// <summary>コンテナの中のデータベースの道具で、利用者と同じようにファイルを流す</summary>
internal static class ContainerTools
{
    /// <summary>ファイルをコンテナの中へ置いて道具を起動し、標準出力と標準エラーを返す</summary>
    /// <param name="container">コンテナ</param>
    /// <param name="file">ファイルの中身</param>
    /// <param name="path">コンテナの中の置き場所</param>
    /// <param name="command">道具と引数</param>
    /// <param name="ct">取り消し</param>
    public static async Task<string> RunFileAsync(
        IContainer container,
        byte[] file,
        string path,
        IList<string> command,
        CancellationToken ct
    )
    {
        await container.CopyAsync(file, path, ct: ct).ConfigureAwait(false);
        var result = await container.ExecAsync(command, ct).ConfigureAwait(false);
        return result.Stdout + result.Stderr;
    }
}
