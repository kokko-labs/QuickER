using QuickER.Model;

namespace QuickER.Provider;

/// <summary>SQL の <c>--</c> 行コメントへユーザーデータを載せるときのサニタイズを担う</summary>
/// <remarks>
/// <para>
/// 図の名前（テーブル名・列名・制約名）と説明は GUI の自由入力・DB 取込・DBML/Excel 取込・MCP/AI 経由の
/// 任意文字列であり、改行を含み得る。<c>--</c> は行末までを読み飛ばす行コメントなので、改行がそのまま乗ると
/// コメントが途中で終わり、2 行目以降が実行される SQL として解釈される（＝コメント行の突き破り）。
/// </para>
/// <para>
/// <c>--</c> 行コメントへユーザーデータを埋める箇所は DDL 生成・同期スクリプト生成の双方に散っているため、
/// 置換規則をここへ 1 本化する。enum 由来の固定文（セクション見出しの種別名など）は対象外でよい。
/// </para>
/// </remarks>
public static class SqlComment
{
    /// <summary>行コメントへ載せる文字列から改行・制御文字を取り除く（それぞれ空白 1 つへ畳む）</summary>
    /// <remarks>
    /// 改行（CR / LF）に加えて、端末やエディタで表示が壊れる制御文字（U+0000〜U+001F・U+007F）も空白へ畳む。
    /// タブも制御文字として空白 1 つになる。連続する制御文字は畳まず、1 文字につき空白 1 つへ置き換える
    /// （置換後の文字数が元と一致し、位置のずれで別の解釈が生まれないため）。<c>null</c> は空文字を返す。
    /// </remarks>
    public static string Sanitize(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        // 制御文字を 1 文字も含まない（大多数の）入力では新しい文字列を作らずそのまま返す
        if (!ContainsControlCharacter(text))
        {
            return text;
        }

        return string.Create(
            text.Length,
            text,
            static (destination, source) =>
            {
                for (var i = 0; i < source.Length; i++)
                {
                    destination[i] = NameControlCharacters.IsControlCharacter(source[i])
                        ? ' '
                        : source[i];
                }
            }
        );
    }

    /// <summary>文字列が改行・制御文字（U+0000〜U+001F・U+007F・U+0085・U+2028・U+2029）を含むか</summary>
    /// <remarks>
    /// 入口の名前検証（<see cref="SqlNameText"/>）とサニタイズが使う。集合の正本は Model の
    /// <see cref="NameControlCharacters"/>（C# 生成の生成前診断・ツールの入口の検査と同じ判定）。
    /// </remarks>
    public static bool ContainsControlCharacter(string? text) =>
        NameControlCharacters.Contains(text);
}
