using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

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

    /// <summary>JSON の文字列（前後の引用符を含む）にする。改行・タブ・引用符・逆斜線は JSON のエスケープで書き、日本語はそのまま書く</summary>
    /// <param name="text">埋め込む文（SQL の本文など）</param>
    /// <remarks>改行を畳むと中身が変わる文を、1 行のまま、読み手が元の文字へ戻せる形で書くときに使う。</remarks>
    public static string ToJsonString(string text) =>
        JsonSerializer.Serialize(text, JsonStringOptions);

    /// <summary>1 行の文はそのまま、改行を含む文と引用符で始まる文は JSON の文字列にする</summary>
    /// <param name="text">埋め込む文（クエリの説明・条件）</param>
    /// <remarks>
    /// 答えの文を読んで全体を書き戻すツールの項目に使う。改行を空白へ畳むと、書き戻しで改行が消える。引用符で始まる文も
    /// JSON にするのは、JSON で書いた文と見分けるため。
    /// </remarks>
    public static string ToSingleLineOrJson(string text) =>
        text.StartsWith('"') || !ReferenceEquals(ToSingleLine(text), text)
            ? ToJsonString(text)
            : text;

    private static readonly JsonSerializerOptions JsonStringOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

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
    /// <param name="relationshipNames">列ペアをクリアしたリレーションの名前（Model の <c>RelationshipSelectionNames.DescribeSince</c> の表記）</param>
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

    /// <summary>多対多にしたために外した列の対応と参照アクションを名指しする英語の 1 文（外したものが無ければ null）</summary>
    /// <param name="columnPairs">外した列の対応（<c>Id → CustomerId</c> の形。無ければ null）</param>
    /// <param name="onDelete">外した ON DELETE の SQL の表記（呼び出しの前が NO ACTION なら <c>NO ACTION</c>）</param>
    /// <param name="onUpdate">外した ON UPDATE の SQL の表記</param>
    /// <remarks>名指ししないと、種別だけを変えた呼び出しで外部キーの定義が黙って消え、元へ戻すための値も分からない。</remarks>
    public static string? DescribeManyToManyReset(
        string? columnPairs,
        string onDelete,
        string onUpdate
    )
    {
        var removed = new List<string>();

        if (columnPairs is not null)
        {
            removed.Add($"the column pairs ({columnPairs})");
        }

        if (onDelete != NoActionText)
        {
            removed.Add($"on delete {onDelete}");
        }

        if (onUpdate != NoActionText)
        {
            removed.Add($"on update {onUpdate}");
        }

        return removed.Count == 0
            ? null
            : $"Note: a ManyToMany relationship has no foreign key, so this call removed {string.Join(", ", removed)}.";
    }

    /// <summary>図に保存していない一意制約の名前（DDL が付ける名前）に添える英語の印（名前が保存されていれば空）</summary>
    /// <param name="storedName">図に保存された名前（無ければ null か空白）</param>
    /// <remarks>
    /// 両ホストの要約が名前の直後に書く。書かないと、合成した名前を <c>set_unique_constraint</c> へ書き戻したエージェントが、
    /// 名前の無い制約に名前を付ける。
    /// </remarks>
    public static string DescribeDefaultNameMark(string? storedName) =>
        string.IsNullOrWhiteSpace(storedName) ? " (default name)" : string.Empty;

    /// <summary><c>set_unique_constraint</c> が <c>name</c> を省いて再定義し、保存された名前が消えたことを知らせる英語の文（消えなければ null）</summary>
    /// <param name="givenName">渡された <c>name</c>（省略は null・空の文字列は消す指定なので知らせない）</param>
    /// <param name="storedName">再定義の前に保存されていた名前（無ければ null か空白）</param>
    public static string? DescribeOmittedUniqueConstraintName(
        string? givenName,
        string? storedName
    ) =>
        givenName is not null || string.IsNullOrWhiteSpace(storedName)
            ? null
            : $"Removed because this call did not give it: name ('{storedName}'). Only 'is_logical' is kept when omitted; give name again to keep it.";
}
