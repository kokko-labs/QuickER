using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>族「外している間の手」：行の前の状態 × 外す手 × 外している間に行へ当てる手 × 戻す先 × 保存の時期</summary>
internal static partial class PlFamilies
{
    /// <summary>外す前の行の状態の因子</summary>
    public const string Before = "Before";

    /// <summary>外す手の因子</summary>
    public const string Out = "Out";

    /// <summary>行へ当てる手の因子</summary>
    public const string Hand = "Hand";

    /// <summary>戻す先の因子</summary>
    public const string Back = "Back";

    /// <summary>最初の保存の時期の因子</summary>
    public const string SaveAt = "SaveAt";

    /// <summary>族「外している間の手」</summary>
    public static PlFamily Aways { get; } =
        new(
            "EditModelAways",
            [
                F(
                    Origin,
                    "行の出どころ（明細を持つ注文・根の一覧の顧客・保存していない新しい注文・自己参照の表の行）",
                    "order",
                    "root",
                    "new-order",
                    "self-reference"
                ),
                F(
                    Before,
                    "外す前の行の状態（変更なしか新しい行・編集した・削除の印）",
                    "none",
                    "edited",
                    "marked"
                ),
                F(
                    Out,
                    "外す手（none＝一覧に置いたまま・*-shown＝親の無い一覧にも見せておく・row-remove-shown＝行の側の口で消す・*-released＝続けて、消すのを待つ一覧が保存せずに手放す）",
                    "none",
                    "remove",
                    "remove-shown",
                    "row-remove-shown",
                    "row-remove-shown-released"
                ),
                F(
                    Hand,
                    "行へ当てる手（assign-*＝RowState への代入・accept-changes＝行自身の AcceptChanges・edit-cancel-away＝外している間に編集を始めて取り消す・*-cancel-back＝戻した後に取り消す）",
                    "none",
                    "mark-added",
                    "mark-unchanged",
                    "mark-removed",
                    "assign-added",
                    "assign-unchanged",
                    "assign-updated",
                    "accept-changes",
                    "edit",
                    "edit-mark-removed",
                    "mark-removed-edit",
                    "edit-cancel-away",
                    "edit-cancel-back",
                    "edit-mark-added-cancel-back"
                ),
                F(
                    Back,
                    "戻す先（戻さない・外した一覧・別の親の一覧・親の無い一覧）",
                    "none",
                    "same",
                    "other",
                    "view"
                ),
                F(
                    SaveAt,
                    "最初の保存（戻した後・外す前に組み立てて戻した後に受け入れる・外す前に組み立てて戻す前に受け入れる・外した後に組み立てて戻した後に受け入れる・外した後に受け入れまで済ませる・外した後に行 1 つだけを保存して、その行を受け入れる）",
                    "after-back",
                    "built-before-out",
                    "accepted-before-back",
                    "built-away",
                    "accepted-away",
                    "row-saved-away"
                ),
            ],
            [new FactorGroup(Origin, Out, Hand, Back), new FactorGroup(Before, Hand, SaveAt)],
            BuildAway
        );

    /// <summary>族「外している間の手」の行の出どころ</summary>
    /// <param name="World">世界の種類</param>
    /// <param name="Root">保存する根</param>
    /// <param name="Target">対象の行</param>
    /// <param name="Parent">親の行（根は null）</param>
    /// <param name="List">対象の居る一覧</param>
    /// <param name="Other">別の親の行（根は null）</param>
    private sealed record AwayOrigin(
        PlWorldKind World,
        string Root,
        string Target,
        string? Parent,
        string List,
        string? Other
    );

    /// <summary>出どころの水準の中身</summary>
    private static AwayOrigin AwayOriginOf(string level) =>
        level switch
        {
            "order" => new(PlWorldKind.ThreeLevels, PlIds.Roots, "o100", "c1", "o:c1", "c4"),
            "root" => new(PlWorldKind.ThreeLevels, PlIds.Roots, "c4", null, PlIds.Roots, null),
            "new-order" => new(PlWorldKind.ThreeLevels, PlIds.Roots, "o900", "c1", "o:c1", "c4"),
            _ => new(PlWorldKind.SelfReference, "n1", "n3", "n2", "n:n2", "n5"),
        };

    /// <summary>割り当てから列を作る</summary>
    private static PlBuild? BuildAway(PlFamily family, IReadOnlyDictionary<string, string> of)
    {
        var origin = AwayOriginOf(of[Origin]);
        var isNew = of[Origin] == "new-order";
        var (before, leave, hand) = (of[Before], of[Out], of[Hand]);
        var (back, saveAt) = (of[Back], of[SaveAt]);
        var stays = leave == "none";

        // 外さない列は、戻す先も、外している間の保存も無い。手も無ければ何もしない列になる
        if (
            stays
            && (
                back != "none"
                || saveAt
                    is "built-away"
                        or "accepted-away"
                        or "row-saved-away"
                        or "accepted-before-back"
                || hand == "none"
            )
        )
        {
            return null;
        }

        // どの一覧にも居ない新しい行は捨てた行で、1 つだけを保存すれば、新しい行として書くと頼んだことになる
        if (isNew && saveAt == "row-saved-away")
        {
            return null;
        }

        // 戻さない列では、受け入れが戻す前か後かの違いが無い
        if (back == "none" && saveAt == "accepted-before-back")
        {
            return null;
        }

        // 編集を取り消す時点が 2 つに分かれるのは、外して戻す列だけ
        if (
            (stays && hand == "edit-cancel-away")
            || (!stays && back == "none" && hand.EndsWith("-cancel-back", StringComparison.Ordinal))
        )
        {
            return null;
        }

        // 新しい行の編集は状態を変えない。行の側の口が親の一覧から外すのは、一覧の Remove と同じ手になる。根には別の親が無い
        if (
            (isNew && before == "edited")
            || (
                leave.StartsWith("row-remove-shown", StringComparison.Ordinal)
                && origin.Parent is not null
            )
            || (back == "other" && origin.Other is null)
        )
        {
            return null;
        }

        var target = origin.Target;
        var steps = new List<PlStep>();

        if (isNew)
        {
            steps.AddRange([
                new(PlOp.NewRow, Row: target, Parent: origin.Parent),
                new(PlOp.Add, origin.List, target),
            ]);
        }

        if (before != "none")
        {
            steps.Add(new(before == "edited" ? PlOp.Edit : PlOp.MarkRemoved, Row: target));
        }

        if (leave.Contains("-shown", StringComparison.Ordinal))
        {
            steps.Add(new(PlOp.NewListOf, PlIds.View1, Rows: [target]));
        }

        if (saveAt is "built-before-out" or "accepted-before-back")
        {
            steps.Add(new(PlOp.Save));
        }

        if (!stays)
        {
            steps.Add(
                leave.StartsWith("row-remove-shown", StringComparison.Ordinal)
                    ? new(PlOp.RemoveFromParent, Row: target)
                    : new(PlOp.Remove, origin.List, target)
            );
        }

        if (leave.EndsWith("-released", StringComparison.Ordinal))
        {
            steps.Add(new(PlOp.AcceptRemoved, PlIds.View1));
        }

        if (saveAt is "built-away" or "accepted-away")
        {
            steps.Add(new(PlOp.Save));
        }

        if (saveAt == "accepted-away")
        {
            steps.Add(new(PlOp.AcceptSaved));
        }

        if (saveAt == "row-saved-away")
        {
            steps.Add(new(PlOp.SaveRow, Row: target));

            // 手が AcceptChanges の列は、その手で受け入れる
            if (hand != "accept-changes")
            {
                steps.Add(new(PlOp.AcceptSavedRow, Row: target));
            }
        }

        PlOp[] hands = hand switch
        {
            "none" => [],
            "mark-added" => [PlOp.MarkAdded],
            "mark-unchanged" => [PlOp.MarkUnchanged],
            "mark-removed" => [PlOp.MarkRemoved],
            "assign-added" => [PlOp.AssignAdded],
            "assign-unchanged" => [PlOp.AssignUnchanged],
            "assign-updated" => [PlOp.AssignUpdated],
            "accept-changes" => [PlOp.AcceptRowChanges],
            "edit" => [PlOp.Edit],
            "edit-mark-removed" => [PlOp.Edit, PlOp.MarkRemoved],
            "mark-removed-edit" => [PlOp.MarkRemoved, PlOp.Edit],
            "edit-cancel-away" => [PlOp.BeginEdit, PlOp.Edit, PlOp.CancelEdit],
            "edit-cancel-back" => [PlOp.BeginEdit, PlOp.Edit],
            _ => [PlOp.BeginEdit, PlOp.MarkAdded],
        };
        steps.AddRange(hands.Select(op => new PlStep(op, Row: target)));

        if (saveAt == "accepted-before-back")
        {
            steps.Add(new(PlOp.AcceptSaved));
        }

        switch (back)
        {
            case "same":
                steps.Add(new(PlOp.Add, origin.List, target));
                break;
            case "other":
                steps.Add(
                    new(PlOp.Add, PlIds.ChildList(PlIds.TableOf(target), origin.Other!), target)
                );
                break;
            case "view":
                steps.Add(new(PlOp.NewListOf, PlIds.View2, Rows: [target]));
                break;
        }

        if (hand.EndsWith("-cancel-back", StringComparison.Ordinal))
        {
            steps.Add(new(PlOp.CancelEdit, Row: target));
        }

        if (back == "other")
        {
            steps.Add(new(PlOp.SetForeignKey, Row: target, Parent: origin.Other));
        }

        if (saveAt is "built-before-out" or "built-away")
        {
            steps.Add(new(PlOp.AcceptSaved));
        }

        steps.AddRange([new(PlOp.Save), new(PlOp.AcceptSaved), new(PlOp.Save)]);
        return new PlBuild(
            new PlRun(
                family,
                of,
                origin.World,
                origin.Root,
                target,
                steps,
                AssertsAnotherState(of) ? "state-asserted-against-the-store" : null
            ),
            null
        );
    }

    /// <summary>行の状態を言い切る口が、店と違う状態を言い切る列か（手の並びだけで決まる）</summary>
    /// <remarks>
    /// 一覧が消すのを待つ行と、削除を保存した行では、言い切る口は店と違う状態を作れない（何もしないか、新しい行になる）ので含めない。
    /// </remarks>
    private static bool AssertsAnotherState(IReadOnlyDictionary<string, string> of)
    {
        var asserted = of[Hand] switch
        {
            "mark-added" or "assign-added" => "Added",
            "mark-unchanged" or "assign-unchanged" or "accept-changes" => "Unchanged",
            "assign-updated" => "Updated",
            _ => null,
        };
        var (isNew, saveAt) = (of[Origin] == "new-order", of[SaveAt]);

        // 親の無い一覧から外すか、保存していない新しい行を外しても、ほかの一覧に居る間は、消すのを待つ行にならない（その一覧の保存が書く）。
        // 待つ一覧が手放した行も、削除の印のある行に戻る
        var inPlace =
            of[Out] == "none"
            || (of[Origin] == "root" && of[Out] is "remove-shown" or "row-remove-shown-released")
            || (isNew && of[Out] == "remove-shown");

        var builtBefore = saveAt is "built-before-out" or "accepted-before-back";

        if (asserted is null || !inPlace)
        {
            return false;
        }

        if (isNew)
        {
            // 削除の印を付けた新しい行への Unchanged は、印を外すだけ（店の行を言い切らない）。印のある新しい行は保存に入らないので、
            // 先に保存していても店に無い
            return of[Before] == "marked"
                ? asserted == "Updated"
                : !builtBefore && asserted != "Added";
        }

        var deleted =
            saveAt is "built-away" or "accepted-away"
            // ほかの一覧に居る行は、削除の印があるときだけ、1 つだけの保存で消える
            || (saveAt == "row-saved-away" && (of[Out] != "remove-shown" || of[Before] == "marked"))
            || (builtBefore && of[Before] == "marked");
        return !deleted
            && (
                asserted == "Added"
                || (asserted == "Unchanged" && of[Before] == "edited" && saveAt == "after-back")
            );
    }
}
