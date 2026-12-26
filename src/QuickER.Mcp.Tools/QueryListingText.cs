using QuickER.Mcp;
using QuickER.Model;

namespace QuickER.Mcp.Tools;

/// <summary><c>list_queries</c> の答えのうち、表示言語に依らず <c>set_query</c> の引数と同じ綴りで書く部分</summary>
/// <remarks>
/// AI は一覧の文を読んで <c>set_query</c> の引数を組むので、印・端・SQL は引数の綴りで書き、見出しの言葉だけを表示言語にする。
/// 英語の整形（<see cref="QueryToolEnglishFormatter"/>）と内蔵チャットの整形（<c>QueryToolLocalizedFormatter</c>）が共有する。
/// </remarks>
public static class QueryListingText
{
    /// <summary>パラメータの印（前に空白を付けて並べる・無ければ空）</summary>
    public static string ParameterMarks(QueryListingParameter parameter) =>
        (parameter.IsList ? " (list)" : string.Empty)
        + parameter.OmitWhen switch
        {
            QueryParameterOmission.WhenNull => " (omit_when: null)",
            QueryParameterOmission.WhenNullOrEmpty => " (omit_when: null_or_empty)",
            _ => string.Empty,
        }
        + (parameter.AllowNull ? " (allow_null)" : string.Empty);

    /// <summary>射影のフィールドの NULL の指定（指定が無い＝自動なら空）</summary>
    public static string FieldMarks(QueryListingField field) =>
        field.IsNullable switch
        {
            true => " (is_nullable: true)",
            false => " (is_nullable: false)",
            null => string.Empty,
        };

    /// <summary>並び順の向き（降順なら <c> desc</c>・昇順なら空）</summary>
    public static string Direction(QueryListingOrder ordering) =>
        ordering.Descending ? " desc" : string.Empty;

    /// <summary>Include の端（引数 <c>end</c> の値）</summary>
    public static string End(QueryListingInclude include) =>
        include.End == QueryIncludeEnd.Parent ? "parent" : "child";

    /// <summary>1 つの方言の SQL の本文の行（字下げと改行は含まない）</summary>
    /// <remarks>
    /// 本文は JSON の文字列で書く。改行を空白へ畳むと <c>--</c> のコメントが後ろの行を飲み込んで SQL が変わり、そのまま書くと
    /// 続きの行が別のクエリに読める。
    /// </remarks>
    public static string SqlBody(QueryListingSql sql) =>
        ToolResponseText.ToSingleLine(
            $"sql {sql.Dialect}: {ToolResponseText.ToJsonString(sql.Body)}"
        );
}
