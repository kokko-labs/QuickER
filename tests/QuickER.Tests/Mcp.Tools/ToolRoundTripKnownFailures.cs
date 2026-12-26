using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Mcp.Tools;

/// <summary>ツールの往復の表明（<see cref="ToolRoundTripTests"/>）の既知の失敗と、答えの文から読めない引数の宣言</summary>
/// <remarks>直したら消す。項目は <c>{行の Id}/{ホスト}</c> ごとに 1 件（<see cref="KnownCaseLedger.Case"/> で作る）。</remarks>
internal static class ToolRoundTripKnownFailures
{
    /// <summary>既知の失敗</summary>
    public static IReadOnlyList<KnownEntry> Entries { get; } = [];

    /// <summary>書けるのに答えの文から読めない引数と、その理由</summary>
    public static IReadOnlyDictionary<string, string> UnreadableArguments { get; } =
        new Dictionary<string, string>
        {
            ["set_entity_property.new_table_name"] = "改名の引数。いまの名前は table_name で読める",
            ["set_entity_property.memo"] =
                "要約はメモを出さない。set_entity_property は渡した項目だけを変えるので、渡さなければ残る",
        };

    /// <summary>省いた書き換えの行を持たない引数と、その理由</summary>
    public static IReadOnlyDictionary<string, string> NotOmitted { get; } =
        new Dictionary<string, string>
        {
            ["set_entity_property.new_table_name"] = "改名の引数。省けば改名しないだけ",
            ["set_relationship_property.new_constraint_name"] = "改名の引数。省けば改名しないだけ",
        };

    /// <summary>改行を受け付けて図へ入れる引数と、書き戻しでの扱い</summary>
    public static IReadOnlyDictionary<string, string> LineBreakArguments { get; } =
        new Dictionary<string, string>
        {
            ["add_entity.description"] = "要約は空白へ畳む（ToolRoundTripSettledLosses）",
            ["add_column.description"] = "要約は空白へ畳む（ToolRoundTripSettledLosses）",
            ["set_entity_property.description"] = "要約は空白へ畳む（ToolRoundTripSettledLosses）",
            ["set_entity_property.memo"] = "要約はメモを出さない（UnreadableArguments）",
            ["set_column_property.description"] = "要約は空白へ畳む（ToolRoundTripSettledLosses）",
            ["set_query.description"] = "一覧は JSON の文字列で書く",
            ["set_query.condition"] = "一覧は JSON の文字列で書く",
            ["set_query.sql"] = "一覧は JSON の文字列で書く",
        };
}
