using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.TestSupport;

/// <summary>
/// 新しい行の札と減るだけの写し（<see cref="ScenarioRowBaseline"/>）の自己検査：架空の表と写しで、札の無い新しい行・種別の無い理由・
/// 台帳に無い Id・写しに無い表を名指しし、書き直しの中身が Id を足さないことと、整った入力を通すことを確かめる
/// </summary>
public sealed class ScenarioRowBaselineTests
{
    private const string Reason = "既存の水準の答えの変わらない側を並べる対照の行（自己検査）";

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Recorded =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["t"] = ["a", "b"],
        };

    private static BaselineTable Table(params BaselineEntry[] entries) => new("t", entries);

    private static BaselineEntry Entry(string id, RowTag? tag = null) => new(id, tag);

    /// <summary>照合の行（ラベル → 表・写し・問題に含まれるべき断片。断片が null なら問題 0）</summary>
    private static readonly Dictionary<
        string,
        (
            IReadOnlyList<BaselineTable> Tables,
            IReadOnlyDictionary<string, IReadOnlyList<string>> Baseline,
            string? Expected
        )
    > CheckRows = new(StringComparer.Ordinal)
    {
        ["same-rows"] = ([Table(Entry("a"), Entry("b"))], Recorded, null),
        ["new-row-with-ledger-id"] = (
            [Table(Entry("a"), Entry("b"), Entry("c", RowTag.Ledger("known")))],
            Recorded,
            null
        ),
        ["new-row-with-kinded-reason"] = (
            [Table(Entry("a"), Entry("c", RowTag.Control("a", Reason)))],
            Recorded,
            null
        ),
        ["new-row-control-without-control-of"] = (
            [Table(Entry("a"), Entry("c", RowTag.Reason(RowTagKind.ExistingLevelControl, Reason)))],
            Recorded,
            "対照の札に照らす既存の行 Id か水準（ControlOf）が無い"
        ),
        ["new-row-control-of-missing-id"] = (
            [Table(Entry("a"), Entry("c", RowTag.Control("zz", Reason)))],
            Recorded,
            "対照の札が照らす zz は同じ表のほかの Id でない"
        ),
        ["new-row-control-of-itself"] = (
            [Table(Entry("a"), Entry("c", RowTag.Control("c", Reason)))],
            Recorded,
            "対照の札が照らす c は同じ表のほかの Id でない"
        ),
        ["new-row-control-of-other-table-id"] = (
            [
                Table(Entry("a"), Entry("c", RowTag.Control("x", Reason))),
                new BaselineTable("u", [Entry("x")]),
            ],
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                ["t"] = ["a"],
                ["u"] = ["x"],
            },
            "対照の札が照らす x は同じ表のほかの Id でない"
        ),
        ["new-row-control-of-on-other-kind"] = (
            [
                Table(
                    Entry("a"),
                    Entry(
                        "c",
                        RowTag.Reason(RowTagKind.NewFeature, Reason) with
                        {
                            ControlOf = "a",
                        }
                    )
                ),
            ],
            Recorded,
            "照らす行（ControlOf）を持てるのは対照の札だけ"
        ),
        ["new-row-without-tag"] = (
            [Table(Entry("a"), Entry("b"), Entry("c"))],
            Recorded,
            "写しに無い行 c に札が無い"
        ),
        ["new-row-reason-without-kind"] = (
            [Table(Entry("a"), Entry("c", new RowTag(RowTagKind.Unspecified, Reason)))],
            Recorded,
            "札の種別が無い"
        ),
        ["new-row-vague-reason"] = (
            [Table(Entry("a"), Entry("c", RowTag.Reason(RowTagKind.NewFeature, "TBD")))],
            Recorded,
            "札の理由が具体的でない"
        ),
        ["new-row-with-review-finding"] = (
            [
                Table(
                    Entry("a"),
                    Entry(
                        "c",
                        RowTag.Reason(
                            RowTagKind.ReviewFinding,
                            "PB1（review-measure3 v4）：Oracle だけの暗黙の削除の数え方。軸は既存の名前の重なりの行が受ける（自己検査）"
                        )
                    )
                ),
            ],
            Recorded,
            "写しに無い行の札にレビューの指摘（ReviewFinding）は使えない"
        ),
        ["new-row-review-finding-without-record-number"] = (
            [
                Table(
                    Entry("a"),
                    Entry(
                        "c",
                        RowTag.Reason(
                            RowTagKind.ReviewFinding,
                            "Oracle だけの暗黙の削除の数え方。軸は既存の名前の重なりの行が受ける（自己検査）"
                        )
                    )
                ),
            ],
            Recorded,
            "レビューの指摘の札の理由が「指摘の番号（記録）：軸を水準で交差させない理由」の形でない"
        ),
        // 番号が回の数字で始まる指摘（4 回目の効果測定の 4XS1）も通す。数字だけの番号は断る
        ["new-row-review-finding-with-round-prefixed-number"] = (
            [
                Table(
                    Entry("a"),
                    Entry(
                        "c",
                        RowTag.Reason(
                            RowTagKind.ReviewFinding,
                            "4XS1（review-measure4 v7）：高・台帳の対象外の領域。軸は表の因子で交差（自己検査）"
                        )
                    )
                ),
            ],
            Recorded,
            "写しに無い行の札にレビューの指摘（ReviewFinding）は使えない"
        ),
        ["new-row-review-finding-with-digits-only-number"] = (
            [
                Table(
                    Entry("a"),
                    Entry(
                        "c",
                        RowTag.Reason(
                            RowTagKind.ReviewFinding,
                            "41（review-measure4 v7）：番号に英字が無い（自己検査）"
                        )
                    )
                ),
            ],
            Recorded,
            "レビューの指摘の札の理由が「指摘の番号（記録）：軸を水準で交差させない理由」の形でない"
        ),
        ["new-row-review-finding-without-axis-reason"] = (
            [
                Table(
                    Entry("a"),
                    Entry(
                        "c",
                        RowTag.Reason(RowTagKind.ReviewFinding, "PB1（review-measure3 v4）：")
                    )
                ),
            ],
            Recorded,
            "レビューの指摘の札の理由が「指摘の番号（記録）：軸を水準で交差させない理由」の形でない"
        ),
        // 写しにある古い行のレビューの指摘の札は対象の外（緑のまま）
        ["old-row-with-review-finding-stays"] = (
            [
                Table(
                    Entry(
                        "a",
                        RowTag.Reason(
                            RowTagKind.ReviewFinding,
                            "PB1（review-measure3 v4）：写しにある古い行の札（自己検査）"
                        )
                    ),
                    Entry("b")
                ),
            ],
            Recorded,
            null
        ),
        ["new-row-unknown-ledger-id"] = (
            [Table(Entry("a"), Entry("c", RowTag.Ledger("missing")))],
            Recorded,
            "台帳に無い項目の Id missing"
        ),
        ["new-row-exclusion-without-reason"] = (
            [Table(Entry("a"), Entry("c", RowTag.Ledger("known").Except("oracle", " ")))],
            Recorded,
            "外す方言・実装先 oracle の理由が空"
        ),
        ["table-missing-from-baseline"] = (
            [Table(Entry("a")), new BaselineTable("u", [Entry("x")])],
            Recorded,
            "u: 写しに表が無い"
        ),
        ["baseline-table-not-listed"] = (
            [Table(Entry("a"))],
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                ["t"] = ["a"],
                ["old"] = ["x"],
            },
            "写しの表 old が札の対象の表の一覧に無い"
        ),
        ["duplicate-id"] = ([Table(Entry("a"), Entry("a"))], Recorded, "Id a が重複している"),
    };

    public static TheoryData<string> CheckLabels => [.. CheckRows.Keys];

    [Theory(DisplayName = "[札] 照合は札の無い新しい行と壊れた札を名指しし、整った表を通す")]
    [MemberData(nameof(CheckLabels))]
    public void Check_ReportsUntaggedRows(string label)
    {
        var (tables, baseline, expected) = CheckRows[label];
        var problems = ScenarioRowBaseline.Check(tables, baseline, id => id == "known").Problems;

        if (expected is null)
        {
            problems.Should().BeEmpty();
        }
        else
        {
            problems
                .Should()
                .Contain(problem => problem.Contains(expected, StringComparison.Ordinal));
        }
    }

    /// <summary>書き直しの中身の行（ラベル → 表・写し・書き直しの中身の期待＝表の名前 → Id）</summary>
    private static readonly Dictionary<
        string,
        (
            IReadOnlyList<BaselineTable> Tables,
            IReadOnlyDictionary<string, IReadOnlyList<string>> Baseline,
            IReadOnlyDictionary<string, string[]> Kept
        )
    > KeptRows = new(StringComparer.Ordinal)
    {
        // 消えた行は落ちる
        ["removed-row-is-dropped"] = (
            [Table(Entry("b"))],
            Recorded,
            new Dictionary<string, string[]> { ["t"] = ["b"] }
        ),
        // 足した行（札つきでも）は書き直しで写しに入らない
        ["new-row-is-not-added"] = (
            [Table(Entry("a"), Entry("b"), Entry("c", RowTag.Ledger("known")))],
            Recorded,
            new Dictionary<string, string[]> { ["t"] = ["a", "b"] }
        ),
        // 写しから表の項目を消しても、書き直しはその表を書き戻さない
        ["table-missing-from-baseline-is-not-written"] = (
            [Table(Entry("a")), new BaselineTable("u", [Entry("x")])],
            Recorded,
            new Dictionary<string, string[]> { ["t"] = ["a"] }
        ),
    };

    public static TheoryData<string> KeptLabels => [.. KeptRows.Keys];

    [Theory(DisplayName = "[札] 書き直しの中身は写しの今もある Id だけで、Id も表も足さない")]
    [MemberData(nameof(KeptLabels))]
    public void Kept_OnlyDropsIds(string label)
    {
        var (tables, baseline, kept) = KeptRows[label];
        var result = ScenarioRowBaseline.Check(tables, baseline, id => id == "known");

        result.Kept.Keys.Should().BeEquivalentTo(kept.Keys);

        foreach (var (name, ids) in kept)
        {
            result.Kept[name].Should().Equal(ids);
        }
    }

    [Fact(DisplayName = "[札] 出力は写しに無い行の数を台帳と理由に分け、写しは読み書きで往復する")]
    public void Summary_CountsLedgerAndReasons_AndBaselineRoundTrips()
    {
        var result = ScenarioRowBaseline.Check(
            [
                Table(
                    Entry("a"),
                    Entry("c", RowTag.Ledger("known")),
                    Entry("d", RowTag.Reason(RowTagKind.Rename, Reason)),
                    Entry("e")
                ),
            ],
            Recorded,
            id => id == "known"
        );

        result.Summary().Should().StartWith("写しに無い行 3 本（台帳 1・理由 1）");
        result.Summary().Should().Contain("t e: 札なし");

        var text = ScenarioRowBaseline.Render(Recorded);
        text.Should().NotContain("\r");
        ScenarioRowBaseline.Parse(text)["t"].Should().Equal("a", "b");
    }
}
