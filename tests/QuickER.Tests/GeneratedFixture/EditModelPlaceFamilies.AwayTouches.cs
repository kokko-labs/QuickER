using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>族「外した行と下の行への手」：行のキーか下の行へ当てる手 × 当てる時期 × 状態を言い切る口 × 戻すか × 保存の時期</summary>
internal static partial class PlFamilies
{
    /// <summary>行のキーか下の行へ当てる手の因子</summary>
    public const string Touch = "Touch";

    /// <summary>当てる時期の因子</summary>
    public const string TouchAt = "TouchAt";

    /// <summary>族「外した行と下の行への手」</summary>
    /// <remarks>
    /// 外してある行の口が、行の状態のほかに書くもの（保存した値の控え・下の行の状態・下の一覧の削除の予定）を見る。族「外している間の手」は
    /// 行自身の値だけを変えるので、口が状態のほかを進めても答えが変わらない。
    /// </remarks>
    public static PlFamily AwayTouches { get; } =
        new(
            "EditModelAwayTouches",
            [
                F(
                    Origin,
                    "行の出どころ（明細を持つ注文・注文を 2 つ持つ根の一覧の顧客・自己参照の表の行）",
                    "order",
                    "root",
                    "self-reference"
                ),
                F(
                    Out,
                    "外す手（remove-shown＝親の無い一覧にも見せておく）",
                    "remove",
                    "remove-shown"
                ),
                F(
                    Touch,
                    "行のキーか下の行へ当てる手（key＝行のキーを打ち替える・child-key＝下の行のキーを打ち替える・child-edited＝下の行を編集する・child-added＝下へ新しい行を足す・child-removed＝下の行を一覧から外す・child-marked＝下の行に削除の印を付ける）",
                    "none",
                    "key",
                    "child-key",
                    "child-edited",
                    "child-added",
                    "child-removed",
                    "child-marked"
                ),
                F(TouchAt, "手を当てる時期（外す前・外している間）", "before-out", "away"),
                F(
                    Hand,
                    "外している間に行へ呼ぶ口（accept-changes-only＝下へ下りない AcceptChanges）",
                    "none",
                    "mark-added",
                    "mark-unchanged",
                    "assign-updated",
                    "accept-changes",
                    "accept-changes-only"
                ),
                F(Back, "戻す先（戻さない・外した一覧）", "none", "same"),
                F(
                    SaveAt,
                    "最初の保存（戻した後・外した後に保存し、口を呼んで戻してから受け入れる）",
                    "after-back",
                    "built-away"
                ),
            ],
            [
                new FactorGroup(Origin, Out, Touch, Hand),
                new FactorGroup(Touch, TouchAt, Hand, Back, SaveAt),
            ],
            BuildAwayTouch
        );

    /// <summary>割り当てから列を作る</summary>
    private static PlBuild? BuildAwayTouch(PlFamily family, IReadOnlyDictionary<string, string> of)
    {
        var (world, root, target, list, child, added) = of[Origin] switch
        {
            "order" => (PlWorldKind.ThreeLevels, PlIds.Roots, "o100", "o:c1", "l1000", "l9000"),
            "root" => (PlWorldKind.ThreeLevels, PlIds.Roots, "c1", PlIds.Roots, "o100", "o900"),
            _ => (PlWorldKind.SelfReference, "n1", "n3", "n:n2", "n30", "n900"),
        };
        var (leave, touch, when) = (of[Out], of[Touch], of[TouchAt]);
        var (hand, saveAt) = (of[Hand], of[SaveAt]);

        // 根の一覧から外しても、ほかの一覧に居る間は、消すのを待つ行にならない。手が無ければ、当てる時期の違いも無い
        if (
            (of[Origin] == "root" && leave == "remove-shown") || (touch == "none" && when == "away")
        )
        {
            return null;
        }

        if (saveAt == "built-away" && when == "away" && touch is "key" or "child-key")
        {
            return PlBuild.Excluded("key-edited-after-saved-deletion");
        }

        var children = PlIds.ChildList(PlIds.TableOf(child), target);
        PlStep[] touches = touch switch
        {
            "none" => [],
            "key" => [new(PlOp.EditKey, Row: target)],
            "child-key" => [new(PlOp.EditKey, Row: child)],
            "child-edited" => [new(PlOp.Edit, Row: child)],
            "child-added" =>
            [
                new(PlOp.NewRow, Row: added, Parent: target),
                new(PlOp.Add, children, added),
            ],
            "child-removed" => [new(PlOp.Remove, children, child)],
            _ => [new(PlOp.MarkRemoved, Row: child)],
        };
        var steps = new List<PlStep>();

        if (leave == "remove-shown")
        {
            steps.Add(new(PlOp.NewListOf, PlIds.View1, Rows: [target]));
        }

        if (when == "before-out")
        {
            steps.AddRange(touches);
        }

        steps.Add(new(PlOp.Remove, list, target));

        if (saveAt == "built-away")
        {
            steps.Add(new(PlOp.Save));
        }

        if (when == "away")
        {
            steps.AddRange(touches);
        }

        PlOp[] hands = hand switch
        {
            "none" => [],
            "mark-added" => [PlOp.MarkAdded],
            "mark-unchanged" => [PlOp.MarkUnchanged],
            "assign-updated" => [PlOp.AssignUpdated],
            "accept-changes" => [PlOp.AcceptRowChanges],
            _ => [PlOp.AcceptRowChangesOnly],
        };
        steps.AddRange(hands.Select(op => new PlStep(op, Row: target)));

        if (of[Back] == "same")
        {
            steps.Add(new(PlOp.Add, list, target));
        }

        if (saveAt == "built-away")
        {
            steps.Add(new(PlOp.AcceptSaved));
        }

        steps.AddRange([new(PlOp.Save), new(PlOp.AcceptSaved), new(PlOp.Save)]);
        return new PlBuild(new PlRun(family, of, world, root, target, steps), null);
    }
}
