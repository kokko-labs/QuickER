using System.Text;

namespace QuickER.Mcp;

/// <summary>
/// ツールの応答へ利用者の文を埋め込むときの共通処理（MCP のツールホストと内蔵チャットのツールが共有する）
/// </summary>
public static class ToolResponseText
{
    /// <summary>改行を空白 1 つへ畳み、文を 1 行にする</summary>
    /// <param name="text">埋め込む文（表・列の説明など）</param>
    /// <returns>改行（CR LF の組は 1 つ・CR・LF・U+0085・U+2028・U+2029）をそれぞれ空白 1 つへ置き換えた文</returns>
    /// <remarks>
    /// 要約は「1 行が 1 件の記録」の形で、説明は見出しの下の 1 行や列の行の末尾に置く。改行をそのまま残すと、説明の続きが行頭に出て
    /// 偽の見出しや偽の列の行に読める。改行の前後の空白は残し、ほかの文字は変えない。
    /// </remarks>
    public static string ToSingleLine(string text)
    {
        if (text.AsSpan().IndexOfAny("\r\n\u0085\u2028\u2029") < 0)
        {
            return text;
        }

        var sb = new StringBuilder(text.Length);

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            switch (c)
            {
                case '\r':
                    sb.Append(' ');

                    // CR LF の組は 1 つの改行として畳む
                    if (i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }

                    break;
                case '\n' or '\u0085' or '\u2028' or '\u2029':
                    sb.Append(' ');
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// リレーションの名前の英語の表記（保存された名前はそのまま・名前が無ければ DDL が付ける名前に <c>(default name)</c> を添える・
    /// 外部キーを作らない名前の無い関係は <c>(unnamed)</c>）
    /// </summary>
    /// <param name="constraintName">図に保存された制約名（無ければ null か空白）</param>
    /// <param name="defaultName">DDL が付ける名前（外部キーを作らなければ null）</param>
    public static string DescribeRelationshipName(string? constraintName, string? defaultName) =>
        !string.IsNullOrWhiteSpace(constraintName) ? constraintName
        : defaultName is not null ? $"{defaultName} (default name)"
        : "(unnamed)";

    /// <summary>要約のリレーションの行に足す参照アクションの英語の表記（NO ACTION の句は書かない・どちらも NO ACTION なら空）</summary>
    /// <param name="onDelete">ON DELETE の SQL の表記（<c>CASCADE</c> など）</param>
    /// <param name="onUpdate">ON UPDATE の SQL の表記</param>
    /// <remarks>
    /// 両ホストの <c>get_diagram_summary</c> が列ペアの後ろ・<c>logical</c> の前に書く（<c>, on delete CASCADE, on update SET NULL</c>）。
    /// 書かないと、エージェントは <c>add_relationship</c>・<c>set_relationship_property</c> で付けた参照アクションを確かめられない。
    /// </remarks>
    public static string DescribeReferentialActions(string onDelete, string onUpdate) =>
        (onDelete == NoActionText ? string.Empty : $", on delete {onDelete}")
        + (onUpdate == NoActionText ? string.Empty : $", on update {onUpdate}");

    /// <summary>参照アクションの既定（NO ACTION）の SQL の表記</summary>
    private const string NoActionText = "NO ACTION";

    /// <summary>
    /// 列の削除で列ペアをすべてクリアしたリレーションを名指しする英語の 1 文（クリアしたものが無ければ null）
    /// </summary>
    /// <param name="tableName">削除した列のテーブル名</param>
    /// <param name="columnName">削除した列の名前</param>
    /// <param name="relationshipNames">列ペアをクリアしたリレーションの名前（<see cref="DescribeRelationshipName"/> の表記）</param>
    /// <remarks>
    /// 削除した列を子・親のどちらかの端に含むリレーションは、残りのペアだけの意味の違う外部キーへ縮めずに列ペアを全部外す。
    /// 列ペアの無いリレーションは外部キーを作らないので、名指ししないと DDL・同期から外部キーが黙って消える。
    /// </remarks>
    public static string? DescribeClearedColumnPairs(
        string tableName,
        string columnName,
        IReadOnlyList<string> relationshipNames
    ) =>
        relationshipNames.Count == 0
            ? null
            : $"Cleared all column pairs of the relationships that used the removed column '{columnName}' of table '{tableName}': {string.Join(", ", relationshipNames)}. They create no foreign key; give them column pairs again with set_relationship_property.";
}
