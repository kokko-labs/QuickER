using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>族「受け入れの入口」：消した行を保存した後の、受け入れの口 × 下の行への手 × 戻し</summary>
internal static partial class PlFamilies
{
    /// <summary>保存する根と消す行の因子</summary>
    public const string RootKind = "Root";

    /// <summary>消す手の因子</summary>
    public const string Delete = "Delete";

    /// <summary>下の行への手の因子</summary>
    public const string Below = "Below";

    /// <summary>戻しの因子</summary>
    public const string Restore = "Restore";

    /// <summary>族「受け入れの入口」</summary>
    public static PlFamily Accepts { get; } =
        new(
            "EditModelAccepts",
            [
                F(
                    RootKind,
                    "保存する根と消す行（複数形＝根の一覧の 1 行を消す・単数形＝その行だけを保存する・profile＝顧客を保存して単一の子を消す）",
                    "customers",
                    "customers-childless",
                    "customers-with-profile",
                    "customer",
                    "customer-childless",
                    "customer-with-profile",
                    "order",
                    "profile"
                ),
                F(Delete, "消す手", "mark", "remove"),
                F(
                    Accept,
                    "受け入れの口（row＝消した単一の子自身の AcceptChanges）",
                    "AcceptSaved",
                    "AcceptChanges",
                    "AcceptChangesOnly",
                    "AcceptSaved+AcceptChanges",
                    "row",
                    "AcceptSaved+row"
                ),
                F(
                    Below,
                    "消した行の下への手（move-in＝保存済みの行をほかの親から移して入れる）",
                    "none",
                    "edit",
                    "mark",
                    "remove",
                    "move-in"
                ),
                F(When, "下への手の時点", "before-accept", "after-accept"),
                F(
                    Restore,
                    "戻し（mark-added＝受け入れの後に、一覧の行は入れ直してから MarkAdded・undo＝保存の後の受け入れの前に、削除をやめる）",
                    "none",
                    "mark-added",
                    "undo"
                ),
            ],
            [new FactorGroup(RootKind, Accept, Below, Restore)],
            BuildAccept
        );

    /// <summary>族「受け入れの入口」の根と消す行</summary>
    /// <param name="World">世界の種類</param>
    /// <param name="Root">保存する根</param>
    /// <param name="Target">消す行</param>
    /// <param name="Child">下の行（無ければ null）</param>
    /// <param name="ChildList">下の行の一覧（単一の子なら null）</param>
    /// <param name="Incoming">ほかの親から移して入れる行</param>
    /// <param name="IncomingList">移して入れる行の、元の一覧</param>
    private sealed record AcceptRoot(
        PlWorldKind World,
        string Root,
        string Target,
        string? Child,
        string? ChildList,
        string? Incoming,
        string? IncomingList
    );

    /// <summary>根の水準の中身</summary>
    private static AcceptRoot AcceptRootOf(string level) =>
        level switch
        {
            "customers" => new(
                PlWorldKind.ThreeLevels,
                PlIds.Roots,
                "c1",
                "o100",
                "o:c1",
                "o400",
                "o:c4"
            ),
            "customers-childless" => new(
                PlWorldKind.ThreeLevels,
                PlIds.Roots,
                "c2",
                null,
                null,
                "o101",
                "o:c1"
            ),
            "customers-with-profile" => new(
                PlWorldKind.SingleChild,
                PlIds.Roots,
                "c1",
                "p10",
                null,
                "o200",
                "o:c2"
            ),
            "customer" => new(PlWorldKind.ThreeLevels, "c1", "c1", "o100", "o:c1", "o400", "o:c4"),
            "customer-childless" => new(
                PlWorldKind.ThreeLevels,
                "c2",
                "c2",
                null,
                null,
                "o101",
                "o:c1"
            ),
            "customer-with-profile" => new(
                PlWorldKind.SingleChild,
                "c1",
                "c1",
                "p10",
                null,
                "o200",
                "o:c2"
            ),
            "order" => new(
                PlWorldKind.ThreeLevels,
                "o100",
                "o100",
                "l1000",
                "l:o100",
                "l4000",
                "l:o400"
            ),
            _ => new(PlWorldKind.SingleChild, "c1", "p10", null, null, null, null),
        };

    /// <summary>割り当てから列を作る</summary>
    private static PlBuild? BuildAccept(PlFamily family, IReadOnlyDictionary<string, string> of)
    {
        var root = AcceptRootOf(of[RootKind]);
        var single = of[RootKind] == "profile";
        var inList = root.Root == PlIds.Roots;
        var below = of[Below];
        var accept = of[Accept];

        // 一覧から外せるのは、根の一覧の行だけ
        if (of[Delete] == "remove" && !inList)
        {
            return null;
        }

        // 行自身の AcceptChanges を根の口と分けて呼べるのは、根でない行（単一の子）だけ
        if (accept.EndsWith("row", StringComparison.Ordinal) && !single)
        {
            return null;
        }

        if (
            (below == "move-in" && root.Incoming is null)
            || (below is "edit" or "mark" && root.Child is null)
            || (below == "remove" && root.ChildList is null)
        )
        {
            return null;
        }

        // 下への手が無ければ、その時点も無い
        if (below == "none" && of[When] == "before-accept")
        {
            return null;
        }

        if (
            accept != "AcceptSaved"
            && (of[Restore] == "undo" || (below != "none" && of[When] == "before-accept"))
        )
        {
            return PlBuild.Excluded("accept-changes-after-later-change");
        }

        PlStep[] hands = below switch
        {
            "edit" => [new(PlOp.Edit, Row: root.Child)],
            "mark" => [new(PlOp.MarkRemoved, Row: root.Child)],
            "remove" => [new(PlOp.Remove, root.ChildList, root.Child)],
            "move-in" =>
            [
                new(PlOp.Remove, root.IncomingList, root.Incoming),
                new(
                    PlOp.Add,
                    PlIds.ChildList(PlIds.TableOf(root.Incoming!), root.Target),
                    root.Incoming
                ),
                new(PlOp.SetForeignKey, Row: root.Incoming, Parent: root.Target),
            ],
            _ => [],
        };
        var row = new PlStep(PlOp.AcceptRowChanges, Row: root.Target);
        PlStep[] accepts = accept switch
        {
            "row" => [row],
            "AcceptSaved+row" => [new(PlOp.AcceptSaved), row],
            "AcceptSaved+AcceptChanges" => [new(PlOp.AcceptSaved), new(PlOp.AcceptChanges)],
            _ => [AcceptStep(accept)],
        };
        var steps = new List<PlStep>
        {
            of[Delete] == "mark"
                ? new(PlOp.MarkRemoved, Row: root.Target)
                : new(PlOp.Remove, PlIds.Roots, root.Target),
            new(PlOp.Save),
        };
        PlStep[] undo =
            of[Restore] != "undo" ? []
            : of[Delete] == "mark" ? [new(PlOp.MarkUnchanged, Row: root.Target)]
            : [new(PlOp.Add, PlIds.Roots, root.Target)];
        steps.AddRange(
            of[When] == "before-accept"
                ? [.. hands, .. undo, .. accepts]
                : [.. undo, .. accepts, .. hands]
        );

        if (of[Restore] == "mark-added")
        {
            if (inList)
            {
                steps.Add(new(PlOp.Add, PlIds.Roots, root.Target));
            }

            steps.Add(new(PlOp.MarkAdded, Row: root.Target));
        }

        steps.Add(new(PlOp.Save));
        return new PlBuild(new PlRun(family, of, root.World, root.Root, root.Target, steps), null);
    }
}
