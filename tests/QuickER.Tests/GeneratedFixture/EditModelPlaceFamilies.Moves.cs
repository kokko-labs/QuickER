using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>族「移動」：保存済みの行を別の親へ移す入口 × 先の親の状態 × 移した後に先の親へ当てる手</summary>
internal static partial class PlFamilies
{
    /// <summary>移す入口の因子</summary>
    public const string Entrance = "Entrance";

    /// <summary>先の親の因子</summary>
    public const string Destination = "Destination";

    /// <summary>移す時点の因子</summary>
    public const string When = "When";

    /// <summary>外部キーの因子</summary>
    public const string ForeignKey = "ForeignKey";

    /// <summary>移した後の手の因子</summary>
    public const string After = "After";

    /// <summary>受け入れの因子</summary>
    public const string Accept = "Accept";

    /// <summary>族「移動」</summary>
    public static PlFamily Moves { get; } =
        new(
            "EditModelMoves",
            [
                F(
                    Origin,
                    "移す行（下に行の無い注文・明細を持つ注文・明細・単一の子・自己参照の表の行）",
                    "order",
                    "order-with-lines",
                    "line",
                    "profile",
                    "self-reference"
                ),
                F(
                    Entrance,
                    "移す入口（remove-list＝外した行を別の一覧に入れ、その一覧ごと渡す・list-*＝元の一覧ごと・single-*＝単一の子の代入・load-add＝元の一覧を Clear で空にし、親を付けずに読み直した行を入れる。give-first＝先へ渡してから元を空ける・take-first＝元を先に空ける）",
                    "remove-add",
                    "add-remove",
                    "remove-add-range",
                    "remove-insert-range",
                    "remove-set-item",
                    "remove-all-add-range",
                    "clear-add-range",
                    "remove-list",
                    "list-give-first",
                    "list-take-first",
                    "single-give-first",
                    "single-take-first",
                    "load-add"
                ),
                F(
                    Destination,
                    "先の親（保存済み・保存していない新しい親・削除の印の親・削除を保存した親・削除の印ごと保存に出した新しい親）",
                    "stored",
                    "new",
                    "marked",
                    "deleted",
                    "discarded"
                ),
                F(
                    When,
                    "移す時点（組み立ての前・保存と受け入れの間・受け入れの後）",
                    "before-build",
                    "before-accept",
                    "after-accept"
                ),
                F(ForeignKey, "移した行の外部キー", "fixed", "forgotten"),
                F(
                    After,
                    "移した後の手（back＝元の親へ戻す。外部キーも直した列では元へ直す・revive＝先の親の削除をやめる・*-after-build＝保存と受け入れの間に当てる）",
                    "none",
                    "back",
                    "row-out",
                    "parent-remove",
                    "parent-mark",
                    "row-out-parent-remove",
                    "parent-remove-add",
                    "parent-remove-after-build",
                    "revive"
                ),
                F(
                    Accept,
                    "最初の保存の受け入れ",
                    "AcceptSaved",
                    "AcceptChanges",
                    "AcceptChangesOnly"
                ),
                F(
                    View,
                    "移す行を見せる、親の無い一覧（最後の保存を受け入れてから、その一覧だけを保存する）",
                    "none",
                    "before-move",
                    "after-move"
                ),
            ],
            [
                new FactorGroup(Origin, Entrance, Destination, After),
                new FactorGroup(Origin, Entrance, When, ForeignKey),
                new FactorGroup(Origin, Destination, When, After),
                new FactorGroup(Origin, Entrance, View, After),
            ],
            BuildMove
        );

    /// <summary>族「移動」の移す行</summary>
    /// <param name="World">世界の種類</param>
    /// <param name="Target">移す行</param>
    /// <param name="Group">元の一覧の全部の行（一覧ごと移す入口が移す）</param>
    /// <param name="Source">元の親</param>
    /// <param name="Stored">保存済みの先の親</param>
    /// <param name="StoredList">保存済みの先の親が居る一覧</param>
    /// <param name="StoredChild">保存済みの先の親の子（差し替えの相手）</param>
    /// <param name="Fresh">新しい先の親</param>
    /// <param name="FreshParent">新しい先の親の親</param>
    /// <param name="FreshList">新しい先の親を入れる一覧</param>
    /// <param name="Placeholder">新しい先の親で差し替えの相手にする、保存していない行</param>
    private sealed record MoveOrigin(
        PlWorldKind World,
        string Target,
        IReadOnlyList<string> Group,
        string Source,
        string Stored,
        string StoredList,
        string StoredChild,
        string Fresh,
        string? FreshParent,
        string FreshList,
        string Placeholder
    )
    {
        /// <summary>移す行の表</summary>
        public char Table => PlIds.TableOf(Target);
    }

    /// <summary>移す行の水準の中身</summary>
    private static MoveOrigin MoveOriginOf(string level) =>
        level switch
        {
            "line" => new(
                PlWorldKind.ThreeLevels,
                "l1000",
                ["l1000", "l1001"],
                "o100",
                "o400",
                "o:c4",
                "l4000",
                "o900",
                "c1",
                "o:c1",
                "l9000"
            ),
            "profile" => new(
                PlWorldKind.SingleChild,
                "p10",
                ["p10"],
                "c1",
                "c2",
                PlIds.Roots,
                "",
                "c3",
                null,
                PlIds.Roots,
                ""
            ),
            "self-reference" => new(
                PlWorldKind.SelfReference,
                "n3",
                ["n3", "n4"],
                "n2",
                "n5",
                "n:n1",
                "n50",
                "n9",
                "n1",
                "n:n1",
                "n90"
            ),
            _ => new(
                PlWorldKind.ThreeLevels,
                level == "order" ? "o101" : "o100",
                ["o100", "o101"],
                "c1",
                "c4",
                PlIds.Roots,
                "o400",
                "c3",
                null,
                PlIds.Roots,
                "o900"
            ),
        };

    /// <summary>割り当てから列を作る</summary>
    private static PlBuild? BuildMove(PlFamily family, IReadOnlyDictionary<string, string> of)
    {
        var origin = MoveOriginOf(of[Origin]);
        var after = of[After];
        var dying = of[Destination] is "marked" or "deleted" or "discarded";

        // 単一の子は代入の入口だけ、一覧の行は一覧の入口だけを持つ
        if (
            (of[Origin] == "profile")
            != of[Entrance].StartsWith("single-", StringComparison.Ordinal)
        )
        {
            return null;
        }

        // 親を付けずに読み込む口は 3 階層の世界だけが持つ。読み直す前に見せた一覧は、古いインスタンスだけを見せる別の形になる
        if (
            of[Entrance] == "load-add"
            && (origin.World != PlWorldKind.ThreeLevels || of[View] == "before-move")
        )
        {
            return null;
        }

        if (of[Entrance] == "load-add" && of[ForeignKey] == "forgotten")
        {
            return PlBuild.Excluded("forgotten-key-of-row-loaded-alone");
        }

        // 削除をやめるのは、消した先の親だけ。組み立ての後に外す手は、組み立ての前に移した列だけ
        if (
            (after == "revive" && !dying)
            || (after == "parent-remove-after-build" && of[When] != "before-build")
        )
        {
            return null;
        }

        // 削除の印だけの親は組み立ての前に、削除を保存した親は保存の後に移す（組み立ての前に移せば、印だけの親・移した後に印を付けた新しい
        // 親と同じ列になる）
        if (dying && (of[Destination] == "marked") != (of[When] == "before-build"))
        {
            return null;
        }

        // 消してある親にもう一度付ける印は何も変えない。削除を受け入れた親はもう一覧に居ないので、一覧から外す手が無い
        if (
            dying
            && (
                after == "parent-mark"
                || (
                    of[When] == "after-accept"
                    && after is "parent-remove" or "row-out-parent-remove" or "parent-remove-add"
                )
            )
        )
        {
            return null;
        }

        if (
            of[Accept] != "AcceptSaved"
            && (of[When] == "before-accept" || after == "parent-remove-after-build")
        )
        {
            return PlBuild.Excluded("accept-changes-after-later-change");
        }

        // 根だけの受け入れは、根の下にある先の親の保存も削除も受け入れない
        if (
            of[Accept] == "AcceptChangesOnly"
            && of[Origin] is "line" or "self-reference"
            && (of[Destination], of[When])
                is
                    ("new", "before-build")
                    or
                    ("deleted" or "discarded", "after-accept")
        )
        {
            return PlBuild.Excluded("accept-changes-only-leaves-rows-below");
        }

        var fresh = of[Destination] is "new" or "discarded";
        var parent = fresh ? origin.Fresh : origin.Stored;
        var parentList = fresh ? origin.FreshList : origin.StoredList;
        var rows = MovesWholeList(of[Entrance]) ? origin.Group : [origin.Target];
        var sourceList = PlIds.ChildList(origin.Table, origin.Source);
        var targetList =
            of[Entrance].StartsWith("list-", StringComparison.Ordinal) ? sourceList
            : of[Entrance] == "remove-list" ? sourceList + "/moved"
            : PlIds.ChildList(origin.Table, parent);
        var steps = new List<PlStep>();
        var move = new List<PlStep>();

        if (fresh)
        {
            // 消す新しい親は最初の保存の前に、消さない新しい親は移すときに作る
            (dying ? steps : move).AddRange([
                new(PlOp.NewRow, Row: parent, Parent: origin.FreshParent),
                new(PlOp.Add, parentList, parent),
            ]);
        }

        if (of[View] == "before-move")
        {
            move.Add(new(PlOp.NewListOf, PlIds.View1, Rows: rows));
        }

        move.AddRange(MoveHands(of[Entrance], origin, parent, sourceList, targetList, fresh));

        if (of[ForeignKey] == "fixed")
        {
            move.AddRange(
                rows.Select(row => new PlStep(PlOp.SetForeignKey, Row: row, Parent: parent))
            );
        }

        if (of[View] == "after-move")
        {
            move.Add(new(PlOp.NewListOf, PlIds.View1, Rows: rows));
        }

        var rowOut =
            of[Origin] == "profile"
                ? new PlStep(PlOp.ClearSingle, targetList, Parent: parent)
                : new PlStep(PlOp.Remove, targetList, origin.Target);
        var parentOut = new PlStep(PlOp.Remove, parentList, parent);

        switch (after)
        {
            case "back":
                move.AddRange(BackHands(of, origin, parent, sourceList, targetList, rows));
                break;
            case "row-out":
                move.Add(rowOut);
                break;
            case "parent-remove":
                move.Add(parentOut);
                break;
            case "parent-mark":
                move.Add(new(PlOp.MarkRemoved, Row: parent));
                break;
            case "row-out-parent-remove":
                move.AddRange([rowOut, parentOut]);
                break;
            case "parent-remove-add":
                move.AddRange([parentOut, new(PlOp.Add, parentList, parent)]);
                break;
            case "revive" when of[Destination] == "marked":
                move.Add(new(PlOp.MarkUnchanged, Row: parent));
                break;
        }

        var accept = AcceptStep(of[Accept]);

        if (dying)
        {
            steps.Add(new(PlOp.MarkRemoved, Row: parent));
        }

        switch (of[When])
        {
            case "before-build":
                steps.AddRange([.. move, new(PlOp.Save)]);

                if (after == "parent-remove-after-build")
                {
                    steps.Add(parentOut);
                }

                steps.Add(accept);
                break;
            case "before-accept":
                steps.AddRange([new(PlOp.Save), .. move, accept]);
                break;
            default:
                steps.AddRange([new(PlOp.Save), accept, .. move]);
                break;
        }

        var revived = of[Destination] is "deleted" or "discarded" && after == "revive";

        if (revived)
        {
            // 削除を保存に出した親は一覧を出ているので、入れ直してから新しい行として保存する
            steps.AddRange([new(PlOp.Add, parentList, parent), new(PlOp.MarkAdded, Row: parent)]);
        }

        steps.Add(new(PlOp.Save));

        if (of[View] != "none")
        {
            steps.AddRange([new(PlOp.AcceptSaved), new(PlOp.SaveList, PlIds.View1)]);
        }

        return new PlBuild(
            new PlRun(
                family,
                of,
                origin.World,
                origin.World == PlWorldKind.SelfReference ? "n1" : PlIds.Roots,
                revived ? parent : origin.Target,
                steps
            ),
            null
        );
    }

    /// <summary>移した行を、元の親へ戻す手</summary>
    private static IEnumerable<PlStep> BackHands(
        IReadOnlyDictionary<string, string> of,
        MoveOrigin origin,
        string parent,
        string source,
        string target,
        IReadOnlyList<string> rows
    )
    {
        if (of[Origin] == "profile")
        {
            yield return new(PlOp.ClearSingle, target, Parent: parent);
            yield return new(PlOp.AssignSingle, source, origin.Target, origin.Source);
        }

        // 一覧ごと渡した入口では、元の親は新しい空の一覧を持っている
        var home = of[Entrance].StartsWith("list-", StringComparison.Ordinal)
            ? source + "/new"
            : source;

        foreach (var row in rows)
        {
            if (of[Origin] != "profile")
            {
                yield return new(PlOp.Remove, target, row);
                yield return new(PlOp.Add, home, row);
            }

            if (of[ForeignKey] == "fixed")
            {
                yield return new(PlOp.SetForeignKey, Row: row, Parent: origin.Source);
            }
        }
    }

    /// <summary>元の一覧の全部の行を移す入口か</summary>
    private static bool MovesWholeList(string entrance) =>
        entrance.StartsWith("list-", StringComparison.Ordinal)
        || entrance is "remove-all-add-range" or "clear-add-range";

    /// <summary>移す入口が表す手</summary>
    private static IEnumerable<PlStep> MoveHands(
        string entrance,
        MoveOrigin origin,
        string parent,
        string source,
        string target,
        bool fresh
    )
    {
        var row = origin.Target;
        var remove = new PlStep(PlOp.Remove, source, row);
        var emptied = new PlStep(PlOp.AssignEmptyList, source + "/new", Parent: origin.Source);
        var give = new PlStep(PlOp.AssignList, source, Parent: parent);
        var assign = new PlStep(PlOp.AssignSingle, target, row, parent);
        var unassign = new PlStep(PlOp.ClearSingle, source, Parent: origin.Source);

        return entrance switch
        {
            "remove-add" => [remove, new(PlOp.Add, target, row)],
            "add-remove" => [new(PlOp.Add, target, row), remove],
            "remove-add-range" => [remove, new(PlOp.AddRange, target, Rows: [row])],
            "remove-insert-range" => [remove, new(PlOp.InsertRange, target, Rows: [row])],
            "remove-set-item" =>
            [
                .. fresh
                    ? new PlStep[]
                    {
                        new(PlOp.NewRow, Row: origin.Placeholder, Parent: parent),
                        new(PlOp.Add, target, origin.Placeholder),
                    }
                    : [],
                remove,
                new(
                    PlOp.SetItem,
                    target,
                    row,
                    Other: fresh ? origin.Placeholder : origin.StoredChild
                ),
            ],
            "remove-all-add-range" =>
            [
                new(PlOp.RemoveAll, source),
                new(PlOp.AddRange, target, Rows: origin.Group),
            ],
            "clear-add-range" =>
            [
                new(PlOp.Clear, source),
                new(PlOp.AddRange, target, Rows: origin.Group),
            ],
            "remove-list" =>
            [
                remove,
                new(PlOp.NewListOf, target, Rows: [row]),
                new(PlOp.AssignList, target, Parent: parent),
            ],
            "load-add" =>
            [
                new(PlOp.Clear, source),
                new(PlOp.LoadList, PlIds.Loaded, Rows: [row]),
                new(PlOp.Add, target, row),
            ],
            "list-give-first" => [give, emptied],
            "list-take-first" => [emptied, give],
            "single-give-first" => [assign, unassign],
            _ => [unassign, assign],
        };
    }

    /// <summary>受け入れの水準が表す手</summary>
    private static PlStep AcceptStep(string accept) =>
        new(
            accept switch
            {
                "AcceptSaved" => PlOp.AcceptSaved,
                "AcceptChanges" => PlOp.AcceptChanges,
                _ => PlOp.AcceptChangesOnly,
            }
        );
}
