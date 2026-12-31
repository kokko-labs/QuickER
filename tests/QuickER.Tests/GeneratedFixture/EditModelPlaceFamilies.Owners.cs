using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>族「持ち主」：1 つの行が居る一覧の数 × 外す手の順 × 片づけ</summary>
internal static partial class PlFamilies
{
    /// <summary>行の出どころの因子（族「持ち主」と族「移動」）</summary>
    public const string Origin = "Origin";

    /// <summary>見せる一覧の因子</summary>
    public const string View = "View";

    /// <summary>見せる時点の因子</summary>
    public const string Shown = "Shown";

    /// <summary>外す手の 1 手目の因子</summary>
    public const string Out1 = "Out1";

    /// <summary>外す手の 2 手目の因子</summary>
    public const string Out2 = "Out2";

    /// <summary>片づけの因子</summary>
    public const string Cleanup = "Cleanup";

    /// <summary>保存する一覧の因子（族「持ち主」）</summary>
    public const string SavedList = "SavedList";

    /// <summary>外す手の水準（V＝見せる一覧・W＝見せる一覧の 2 つ目・P＝親の一覧か根の一覧・R＝行）</summary>
    private static readonly string[] OutLevels =
    [
        "none",
        "V.Remove",
        "V.RemoveAll",
        "V.RemoveRange",
        "V.SetItem",
        "V.Clear",
        "W.Remove",
        "P.Remove",
        "P.RemoveAll",
        "P.RemoveRange",
        "P.SetItem",
        "P.Clear",
        "R.RemoveFromParent",
        "R.MarkRemoved",
    ];

    /// <summary>族「持ち主」</summary>
    public static PlFamily Owners { get; } =
        new(
            "EditModelPlaces",
            [
                F(
                    Origin,
                    "行の出どころ（親の一覧・その下の一覧・根の一覧・読み直して親へ渡した一覧・保存していない新しい行・単一の子）",
                    "order",
                    "line",
                    "root",
                    "loaded",
                    "new-order",
                    "profile"
                ),
                F(View, "行を見せる、親の無い一覧", "none", "add", "constructor", "two"),
                F(Shown, "見せる時点（親へ渡す前・後）", "before", "after"),
                F(Out1, "外す手の 1 手目", OutLevels),
                F(Out2, "外す手の 2 手目", OutLevels),
                F(
                    Cleanup,
                    "片づけ",
                    "none",
                    "V.Clear",
                    "V.Add",
                    "V.AcceptRemoved",
                    "W.Clear",
                    "P.Add",
                    "P.AcceptRemoved"
                ),
                F(SavedList, "保存する一覧（根・見せる一覧の 1 つ目）", "root", "view"),
            ],
            [new FactorGroup(Origin, View, Out1, Out2, Cleanup)],
            BuildOwner
        );

    /// <summary>族「持ち主」の行の出どころ</summary>
    /// <param name="World">世界の種類</param>
    /// <param name="Target">対象の行</param>
    /// <param name="List">持ち主の一覧（単一の子は置き場所）</param>
    /// <param name="Parent">親の行（根は null）</param>
    /// <param name="Sibling">見せる一覧で対象と差し替える行</param>
    /// <param name="FreshKey">持ち主の一覧で対象と差し替える新しい行のキー（2 手目は 1 を足す）</param>
    /// <param name="Range">持ち主の一覧から範囲で外す、隣り合う行（対象を含む 2 行以上。単一の子は空）</param>
    private sealed record OwnerOrigin(
        PlWorldKind World,
        string Target,
        string List,
        string? Parent,
        string Sibling,
        int FreshKey,
        IReadOnlyList<string> Range
    );

    /// <summary>出どころの水準の中身</summary>
    private static OwnerOrigin OwnerOriginOf(string level) =>
        level switch
        {
            "order" => new(
                PlWorldKind.ThreeLevels,
                "o101",
                "o:c1",
                "c1",
                "o100",
                901,
                ["o100", "o101"]
            ),
            "line" => new(
                PlWorldKind.ThreeLevels,
                "l1000",
                "l:o100",
                "o100",
                "l1001",
                1901,
                ["l1000", "l1001"]
            ),
            "root" => new(PlWorldKind.ThreeLevels, "c4", PlIds.Roots, null, "c2", 91, ["c2", "c4"]),
            "loaded" => new(
                PlWorldKind.ThreeLevels,
                "o101",
                PlIds.Loaded,
                "c1",
                "o100",
                901,
                ["o100", "o101"]
            ),
            "new-order" => new(
                PlWorldKind.ThreeLevels,
                "o900",
                "o:c1",
                "c1",
                "o100",
                901,
                ["o100", "o101", "o900"]
            ),
            _ => new(PlWorldKind.SingleChild, "p10", "p:c1", "c1", "p90", 0, []),
        };

    /// <summary>割り当てから列を作る</summary>
    private static PlBuild? BuildOwner(PlFamily family, IReadOnlyDictionary<string, string> of)
    {
        var origin = OwnerOriginOf(of[Origin]);
        var single = of[Origin] == "profile";
        string[] hands = [of[Out1], of[Out2], of[Cleanup]];

        // 手が 1 つの列は 2 手目を none にする。見せる一覧が無ければ、見せる時点も見せる一覧への手も無い
        if (
            (hands[0] == "none" && hands[1] != "none")
            || (of[View] == "none" && (of[Shown] == "before" || of[SavedList] == "view"))
            || (
                of[View] == "none"
                && hands.Any(hand => hand.StartsWith("V.", StringComparison.Ordinal))
            )
            || (
                of[View] != "two"
                && hands.Any(hand => hand.StartsWith("W.", StringComparison.Ordinal))
            )
        )
        {
            return null;
        }

        // 親へ渡す前に見せられるのは、渡す前の行を手に持てる出どころだけ（単一の子は、いったん親から手放して付け直す）
        if (of[Shown] == "before" && of[Origin] is not ("loaded" or "new-order" or "profile"))
        {
            return null;
        }

        // 単一の子の置き場所は一覧でないので、外す口は null の代入（Clear とみなす）だけ
        if (
            single
            && hands.Any(hand =>
                hand
                    is "P.Remove"
                        or "P.RemoveAll"
                        or "P.RemoveRange"
                        or "P.SetItem"
                        or "P.AcceptRemoved"
            )
        )
        {
            return null;
        }

        var steps = new List<PlStep>();
        var place = new PlStep(
            single ? PlOp.AssignSingle : PlOp.Add,
            origin.List,
            origin.Target,
            single ? origin.Parent : null
        );

        switch (of[Origin])
        {
            case "loaded":
                steps.Add(new(PlOp.LoadList, PlIds.Loaded, Rows: ["o100", "o101"]));
                break;
            case "new-order":
                steps.Add(new(PlOp.NewRow, Row: origin.Target, Parent: origin.Parent));
                break;
            case "profile" when of[Shown] == "before":
                steps.Add(new(PlOp.ClearSingle, origin.List, Parent: origin.Parent));
                break;
        }

        if (of[Shown] == "before")
        {
            steps.AddRange(Show(of[View], [origin.Target]));
        }

        switch (of[Origin])
        {
            case "loaded":
                steps.Add(new(PlOp.AssignList, PlIds.Loaded, Parent: origin.Parent));
                break;
            case "new-order":
            case "profile" when of[Shown] == "before":
                steps.Add(place);
                break;
        }

        if (of[Shown] == "after")
        {
            steps.AddRange(Show(of[View], [origin.Target]));
        }

        for (var i = 0; i < hands.Length; i++)
        {
            steps.AddRange(OwnerHand(hands[i], origin, place, single, i));
        }

        // 同じ行を持つ 2 つの一覧を両方とも保存する使い方は決まりの外なので、見せる一覧を保存した列は、その受け入れで終わる
        steps.AddRange(
            of[SavedList] == "view"
                ? [new(PlOp.SaveList, PlIds.View1), new(PlOp.AcceptList, PlIds.View1)]
                : [new(PlOp.Save), new(PlOp.AcceptSaved), new(PlOp.Save)]
        );
        return new PlBuild(
            new PlRun(family, of, origin.World, PlIds.Roots, origin.Target, steps),
            null
        );
    }

    /// <summary>行を見せる手</summary>
    /// <param name="view">見せる一覧の水準</param>
    /// <param name="rows">見せる行</param>
    private static IEnumerable<PlStep> Show(string view, IReadOnlyList<string> rows) =>
        view switch
        {
            "none" => [],
            "constructor" => [new(PlOp.NewListOf, PlIds.View1, Rows: rows)],
            "add" => ShowByAdd(PlIds.View1, rows),
            _ => [.. ShowByAdd(PlIds.View1, rows), .. ShowByAdd(PlIds.View2, rows)],
        };

    /// <summary>空の一覧を作り、行を 1 つずつ足して見せる手</summary>
    private static IEnumerable<PlStep> ShowByAdd(string list, IReadOnlyList<string> rows) =>
        [new(PlOp.NewList, list, rows[0]), .. rows.Select(row => new PlStep(PlOp.Add, list, row))];

    /// <summary>外す手と片づけの水準が表す手</summary>
    private static IEnumerable<PlStep> OwnerHand(
        string hand,
        OwnerOrigin origin,
        PlStep place,
        bool single,
        int position
    )
    {
        var target = origin.Target;

        if (hand == "none")
        {
            return [];
        }

        if (hand.StartsWith("R.", StringComparison.Ordinal))
        {
            return
            [
                new(
                    hand == "R.MarkRemoved" ? PlOp.MarkRemoved : PlOp.RemoveFromParent,
                    Row: target
                ),
            ];
        }

        var list = hand[0] switch
        {
            'V' => PlIds.View1,
            'W' => PlIds.View2,
            _ => origin.List,
        };

        switch (hand[2..])
        {
            case "Remove":
                return [new(PlOp.Remove, list, target)];
            case "RemoveAll":
                return [new(PlOp.RemoveAll, list)];
            case "RemoveRange":
                return
                [
                    new(PlOp.RemoveRange, list, Rows: hand[0] == 'P' ? origin.Range : [target]),
                ];
            case "AcceptRemoved":
                return [new(PlOp.AcceptRemoved, list)];
            case "Clear":
                return
                [
                    single && hand[0] == 'P'
                        ? new(PlOp.ClearSingle, list, Parent: origin.Parent)
                        : new(PlOp.Clear, list),
                ];
            case "Add":
                return [hand[0] == 'P' ? place : new(PlOp.Add, list, target)];
            case "SetItem" when hand[0] == 'V' && single:
                // 単一の子には兄弟が無いので、どこにも属さない新しい行と差し替える
                return
                [
                    .. position == 0
                        ? new PlStep[] { new(PlOp.NewRow, Row: origin.Sibling, Parent: "c2") }
                        : [],
                    .. position == 0
                        ? new PlStep[] { new(PlOp.SetItem, list, origin.Sibling, Other: target) }
                        :
                        [
                            new(PlOp.NewRow, Row: "p91", Parent: "c2"),
                            new(PlOp.SetItem, list, "p91", Other: target),
                        ],
                ];
            case "SetItem" when hand[0] == 'V':
                return [new(PlOp.SetItem, list, origin.Sibling, Other: target)];
            default:
                var fresh = $"{PlIds.TableOf(target)}{origin.FreshKey + position}";
                return
                [
                    new(PlOp.NewRow, Row: fresh, Parent: origin.Parent),
                    new(PlOp.SetItem, list, fresh, Other: target),
                ];
        }
    }
}
