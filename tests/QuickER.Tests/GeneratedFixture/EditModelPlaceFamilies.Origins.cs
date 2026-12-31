using System;
using System.Collections.Generic;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>族「移す前の側」：保存済みの行を新しい親へ移してその親を消すときの、移す前の親の状態 × 保存する側</summary>
internal static partial class PlFamilies
{
    /// <summary>新しい親の置き場所の因子</summary>
    public const string Placement = "Placement";

    /// <summary>移す行の因子</summary>
    public const string Shape = "Shape";

    /// <summary>新しい親の主キーの因子</summary>
    public const string FreshKey = "FreshKey";

    /// <summary>新しい親を消す手の因子</summary>
    public const string Kill = "Kill";

    /// <summary>移す前の親への手の因子</summary>
    public const string Source = "Source";

    /// <summary>移す前の親への手の時点の因子</summary>
    public const string SourceAt = "SourceAt";

    /// <summary>保存する根の因子</summary>
    public const string SavedRoot = "SavedRoot";

    /// <summary>族「移す前の側」</summary>
    public static PlFamily Origins { get; } =
        new(
            "EditModelOrigins",
            [
                F(
                    Placement,
                    "新しい注文の置き場所（移す前の注文と同じ顧客・別の顧客）",
                    "same-customer",
                    "other-customer"
                ),
                F(
                    Shape,
                    "移す行（line＝保存済みの注文の明細・swapped＝自己参照の表の親子を入れ替えて、新しい行の下へ移す）",
                    "line",
                    "swapped"
                ),
                F(FreshKey, "新しい親の主キー（入力した・空のまま）", "typed", "empty"),
                F(
                    Kill,
                    "新しい親を消す手（remove＝一覧の Remove・mark＝MarkRemoved・from-parent＝行の RemoveFromParent・range＝RemoveRange・all＝RemoveAll・set-item＝別の新しい行との差し替え）",
                    "remove",
                    "mark",
                    "from-parent",
                    "range",
                    "all",
                    "set-item"
                ),
                F(
                    Source,
                    "移す前の側への手（deleted＝削除の受け入れまで済ませる・refused＝外した注文の保存を保存先が断る・clear＝明細の一覧を空にする・replace＝明細の一覧を差し替える・clear-orders＝顧客の注文の一覧を空にする・clear-orders-back＝空にしてから注文を戻す・replace-orders＝顧客の注文の一覧を差し替える）",
                    "none",
                    "mark",
                    "remove",
                    "deleted",
                    "refused",
                    "clear",
                    "replace",
                    "clear-orders",
                    "clear-orders-back",
                    "replace-orders"
                ),
                F(
                    SourceAt,
                    "移す前の側への手の時点（新しい親を消す前・後）",
                    "before-kill",
                    "after-kill"
                ),
                F(
                    SavedRoot,
                    "保存する根（顧客の一覧の全部・移す前の側の顧客だけ・移した先の側の顧客だけ）",
                    "all",
                    "source",
                    "destination"
                ),
            ],
            [new FactorGroup(Placement, Source, SourceAt, SavedRoot)],
            BuildOrigin
        );

    /// <summary>割り当てから列を作る</summary>
    private static PlBuild? BuildOrigin(PlFamily family, IReadOnlyDictionary<string, string> of)
    {
        var same = of[Placement] == "same-customer";
        var swapped = of[Shape] == "swapped";
        var source = of[Source];

        // 手が無ければ時点も無い。同じ顧客の下では、2 つの側を分けて保存できず、注文の一覧を空にするか差し替えると新しい注文も一緒に外れる
        if (
            (source == "none" && of[SourceAt] == "after-kill")
            || (
                same
                && (
                    of[SavedRoot] == "destination"
                    || source is "clear-orders" or "clear-orders-back" or "replace-orders"
                )
            )
        )
        {
            return null;
        }

        // 移す前の注文の削除を先に保存できるのは、新しい注文を別に保存する画面だけ。新しい注文を消した後なら、「一緒に外す」列と同じになる
        if (
            source == "deleted"
            && (same || of[SavedRoot] != "source" || of[SourceAt] == "after-kill")
        )
        {
            return null;
        }

        // 断られた保存は、新しい注文を組み立てない側だけを流す（組み立てた新しい注文は、消すと削除の予定になる別の形）
        if (source == "refused" && (same || of[SavedRoot] != "source"))
        {
            return null;
        }

        // 自己参照の形は、輪になる移し方だけを見る
        if (
            swapped
            && (
                !same
                || of[FreshKey] == "empty"
                || of[Kill] is not ("remove" or "mark")
                || source != "none"
                || of[SavedRoot] != "all"
            )
        )
        {
            return null;
        }

        var (fresh, freshParent) = swapped ? ("n9", "n1") : ("o900", same ? "c1" : "c4");
        var freshList = PlIds.ChildList(PlIds.TableOf(fresh), freshParent);
        var steps = new List<PlStep>
        {
            new(
                of[FreshKey] == "empty" ? PlOp.NewRowWithoutKey : PlOp.NewRow,
                Row: fresh,
                Parent: freshParent
            ),
            new(PlOp.Add, freshList, fresh),
        };

        if (swapped)
        {
            // n2 の子の n3 を新しい行の下へ移し、続けて n2 を n3 の下へ移す
            steps.AddRange([
                new(PlOp.Remove, "n:n2", "n3"),
                new(PlOp.Add, "n:n9", "n3"),
                new(PlOp.SetForeignKey, Row: "n3", Parent: "n9"),
                new(PlOp.Remove, "n:n1", "n2"),
                new(PlOp.Add, "n:n3", "n2"),
                new(PlOp.SetForeignKey, Row: "n2", Parent: "n3"),
            ]);
        }
        else
        {
            steps.AddRange([new(PlOp.Remove, "l:o100", "l1000"), new(PlOp.Add, "l:o900", "l1000")]);

            if (of[FreshKey] == "typed")
            {
                steps.Add(new(PlOp.SetForeignKey, Row: "l1000", Parent: fresh));
            }
        }

        PlStep[] sourceHand = source switch
        {
            "none" => [],
            "mark" => [new(PlOp.MarkRemoved, Row: "o100")],
            "remove" => [new(PlOp.Remove, "o:c1", "o100")],
            "deleted" => [new(PlOp.Remove, "o:c1", "o100"), new(PlOp.Save), new(PlOp.AcceptSaved)],
            "refused" => [new(PlOp.Remove, "o:c1", "o100"), new(PlOp.SaveRefused)],
            "clear" => [new(PlOp.Clear, "l:o100")],
            "replace" => [new(PlOp.AssignEmptyList, "l:o100/new", Parent: "o100")],
            "clear-orders" => [new(PlOp.Clear, "o:c1")],
            "clear-orders-back" => [new(PlOp.Clear, "o:c1"), new(PlOp.Add, "o:c1", "o100")],
            _ => [new(PlOp.AssignEmptyList, "o:c1/new", Parent: "c1")],
        };
        PlStep[] kill = of[Kill] switch
        {
            "mark" => [new(PlOp.MarkRemoved, Row: fresh)],
            "from-parent" => [new(PlOp.RemoveFromParent, Row: fresh)],
            "range" => [new(PlOp.RemoveRange, freshList, Rows: [fresh])],
            "all" => [new(PlOp.RemoveAll, freshList)],
            "set-item" =>
            [
                new(PlOp.NewRow, Row: "o901", Parent: freshParent),
                new(PlOp.SetItem, freshList, "o901", Other: fresh),
            ],
            _ => [new(PlOp.Remove, freshList, fresh)],
        };
        steps.AddRange(
            of[SourceAt] == "before-kill" ? [.. sourceHand, .. kill] : [.. kill, .. sourceHand]
        );
        steps.AddRange([new(PlOp.Save), new(PlOp.AcceptSaved), new(PlOp.Save)]);
        return new PlBuild(
            new PlRun(
                family,
                of,
                swapped ? PlWorldKind.SelfReference : PlWorldKind.ThreeLevels,
                swapped
                    ? "n1"
                    : of[SavedRoot] switch
                    {
                        "all" => PlIds.Roots,
                        "source" => "c1",
                        _ => "c4",
                    },
                swapped ? "n3" : "l1000",
                steps
            ),
            null
        );
    }
}
