using System.IO;
using System.Security.Cryptography;
using System.Text;
using QuickER.Platform;

namespace QuickER.AI.Mock;

/// <summary>モックフォルダ直下の設計書（<see cref="MockDesignDocExporter.FileName"/>）の由来</summary>
internal enum MockDesignDocOrigin
{
    /// <summary>ファイルが無い</summary>
    Absent,

    /// <summary>QuickER が書いたまま</summary>
    Own,

    /// <summary>QuickER が書いた後に変えられた</summary>
    Edited,

    /// <summary>QuickER が書いた記録が無い（利用者が置いた物・記録を持たない版が書いた物）</summary>
    Foreign,
}

/// <summary>
/// モックフォルダ直下の設計書の由来の判定と書き込み。最後に書いた内容のハッシュ（<see cref="MockManifest.DesignDocHash"/>）と
/// 今の中身を照らして、QuickER が書いたままかを見分ける
/// </summary>
/// <remarks>
/// <c>README.md</c> は利用者も使う名前なので、有無だけでは QuickER の物か決められない。画面の保存・削除に追う自動の更新と
/// 「設計書出力」ボタンのどちらも、ここの判定と書き込みを通す。
/// </remarks>
internal static class MockDesignDocFile
{
    /// <summary>設計書のフルパス</summary>
    public static string PathOf(MockFolderStore store) =>
        Path.Combine(store.Folder, MockDesignDocExporter.FileName);

    /// <summary>今のファイルの由来</summary>
    /// <param name="store">対象のモックフォルダ</param>
    /// <param name="markdown">これから書く内容（今の中身と同じなら、失う物が無いので <see cref="MockDesignDocOrigin.Own"/>）</param>
    public static MockDesignDocOrigin Inspect(MockFolderStore store, string markdown)
    {
        var path = PathOf(store);

        if (!File.Exists(path))
        {
            return MockDesignDocOrigin.Absent;
        }

        var current = HashOf(File.ReadAllText(path));
        var recorded = store.Manifest.DesignDocHash;

        if (current == HashOf(markdown) || current == recorded)
        {
            return MockDesignDocOrigin.Own;
        }

        return recorded is null ? MockDesignDocOrigin.Foreign : MockDesignDocOrigin.Edited;
    }

    /// <summary>設計書を書き、書いた内容を <c>mock.json</c> へ記録する（BOM なし UTF-8・改行はエクスポータのまま）</summary>
    /// <remarks>
    /// 記録に失敗すると、次からは <see cref="MockDesignDocOrigin.Edited"/> か <see cref="MockDesignDocOrigin.Foreign"/> と判定する
    /// （確認なしに上書きしない側）。
    /// </remarks>
    /// <param name="store">対象のモックフォルダ</param>
    /// <param name="markdown">書く内容</param>
    /// <param name="origin">
    /// <see cref="Inspect"/> の答え。<see cref="MockDesignDocOrigin.Absent"/> なら置き換えない書き込みで作る
    /// （判定の後に現れた利用者のファイルを上書きしない）
    /// </param>
    public static void Write(MockFolderStore store, string markdown, MockDesignDocOrigin origin)
    {
        if (origin is MockDesignDocOrigin.Absent)
        {
            AtomicFile.CreateText(PathOf(store), markdown, TextEncodings.Utf8NoBomLenient);
        }
        else
        {
            AtomicFile.WriteAllText(PathOf(store), markdown, TextEncodings.Utf8NoBomLenient);
        }

        store.RecordDesignDoc(HashOf(markdown));
    }

    /// <summary>内容のハッシュ（改行を LF にそろえてから計算する＝git の改行の変換だけでは変えられたとみなさない）</summary>
    private static string HashOf(string content) =>
        Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(content.ReplaceLineEndings("\n")))
        );
}
