namespace QuickER.Tests.Mcp.Tools;

/// <summary>読んで書き戻すと図が変わると分かっていて、決まりとして変えない行の宣言</summary>
/// <remarks>
/// 直す予定の無い差なので、既知の失敗（<see cref="ToolRoundTripKnownFailures"/>）とは分ける。宣言した差が出なくなった行も
/// 赤にする（決まりが変わったら宣言を消す）。
/// </remarks>
internal static class ToolRoundTripSettledLosses
{
    /// <summary>差の 1 件</summary>
    /// <param name="Reason">変えない理由</param>
    /// <param name="Difference">食い違いの文に出る断片</param>
    internal sealed record Loss(string Reason, string Difference);

    /// <summary>行の Id → 差</summary>
    public static IReadOnlyDictionary<string, Loss> Rows { get; } =
        new Dictionary<string, Loss>(StringComparer.Ordinal)
        {
            ["primary-key-round-trip-implicit-order"] = new(
                "set_primary_key は並びを明示するツールで、順序を明示すると、その図では順序が固定される"
                    + "（src/QuickER.Model/CLAUDE.md「主キーの実効順」）。並びの中身は変わらない",
                "PrimaryKeyColumnIds"
            ),
            ["table-round-trip-multi-line-description"] = new(
                "要約はテーブルの説明の改行を空白へ畳む。set_entity_property は渡した項目だけを変えるので、"
                    + "description を渡さなければ改行は残る",
                "Buyers and payers"
            ),
            ["column-round-trip-multi-line-description"] = new(
                "要約は列の説明の改行を空白へ畳む。set_column_property は渡した項目だけを変えるので、"
                    + "description を渡さなければ改行は残る",
                "Full name"
            ),
        };

    /// <summary>宣言した行が、宣言した差だけを出すことを確かめて流す（宣言の無い行はそのまま流す）</summary>
    /// <param name="id">行の Id</param>
    /// <param name="body">行の本体</param>
    public static void Run(string id, Action body)
    {
        if (!Rows.TryGetValue(id, out var loss))
        {
            body();

            return;
        }

        try
        {
            body();
        }
        catch (ToolRoundTripMismatchException exception)
            when (exception.Message.Contains(loss.Difference, StringComparison.Ordinal))
        {
            return;
        }

        throw new ToolRoundTripMismatchException(
            $"決まりとして宣言した差（{loss.Difference}）が出なくなった。宣言を消す"
        );
    }
}
