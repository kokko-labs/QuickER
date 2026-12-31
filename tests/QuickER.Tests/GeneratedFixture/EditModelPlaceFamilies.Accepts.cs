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

    /// <summary>受け入れの前に保存したかの因子</summary>
    public const string Sent = "Sent";

    /// <summary>明細だけを見せる一覧の因子</summary>
    public const string LinesView = "LinesView";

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
                F(
                    Delete,
                    "消す手（none＝消さずに下の行を編集して保存する）",
                    "mark",
                    "remove",
                    "none"
                ),
                F(
                    Accept,
                    "受け入れの口（row＝消した単一の子自身の AcceptChanges・below-first＝根で組み立てた下の 1 行を先に受け入れてから、根を受け入れる）",
                    "AcceptSaved",
                    "AcceptChanges",
                    "AcceptChangesOnly",
                    "AcceptSaved+AcceptChanges",
                    "row",
                    "AcceptSaved+row",
                    "below-first"
                ),
                F(
                    Below,
                    "消した行の下への手（move-in＝保存済みの行をほかの親から移して入れる・load-in＝親を付けずに読み込んだ保存済みの行を入れる）",
                    "none",
                    "edit",
                    "mark",
                    "remove",
                    "move-in",
                    "load-in"
                ),
                F(
                    When,
                    "下への手の時点（below-first では、下の 1 行の受け入れの前・後）",
                    "before-accept",
                    "after-accept"
                ),
                F(
                    Restore,
                    "戻し（mark-added＝受け入れの後に、一覧の行は入れ直してから MarkAdded・put-back＝一覧へ入れ直すだけ・undo＝保存の後の受け入れの前に、削除をやめる・stays-*＝その場に残る消した行を、編集するか、書き換えたと言い切ってから、もう一度保存する）",
                    "none",
                    "mark-added",
                    "put-back",
                    "undo",
                    "stays-edited",
                    "stays-updated"
                ),
                F(
                    Sent,
                    "受け入れの前に保存したか（never＝保存せずに受け入れを呼び、その後で保存する）",
                    "saved",
                    "never"
                ),
                F(
                    LinesView,
                    "明細だけを見せる、親の無い一覧（shown＝最後の保存を受け入れてから、その一覧だけを保存する）",
                    "none",
                    "shown"
                ),
            ],
            [
                new FactorGroup(RootKind, Accept, Below, Restore),
                new FactorGroup(RootKind, Accept, LinesView),
                new FactorGroup(RootKind, Delete, Accept, Below, Sent),
            ],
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
        var shown = of[LinesView] == "shown";

        // 明細を持つのは、3 階層の世界の下の行のある根だけ
        if (shown && (root.World != PlWorldKind.ThreeLevels || root.Child is null))
        {
            return null;
        }

        if (of[Sent] == "never")
        {
            return BuildAcceptWithoutSave(family, of, root);
        }

        // 保存した列で消さないのは、下の 1 行を先に受け入れる順のためだけ
        if (of[Delete] == "none" || accept == "below-first")
        {
            return
                of[Delete] == "none"
                && accept == "below-first"
                && root.Child is { } child
                && PlIds.TableOf(child) == 'o'
                && below is not "move-in" and not "load-in"
                && of[Restore] == "none"
                && !shown
                && (below != "none" || of[When] == "after-accept")
                ? BuildBelowFirst(family, of, root, child)
                : null;
        }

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
            // 根の一覧を保存する列では、読み直す前の同じ行も画面に残って保存に出る。親を付けずに読み込む口は 3 階層の世界だけが持つ
            || (below == "load-in" && (inList || root.World != PlWorldKind.ThreeLevels))
            || (below is "edit" or "mark" && root.Child is null)
            || (below == "remove" && root.ChildList is null)
        )
        {
            return null;
        }

        // 入れ直す一覧があるのは一覧の行だけで、その場に残るのは、1 つだけ保存した根と単一の子だけ
        if (
            of[Restore] == "put-back" && !inList
            || (of[Restore].StartsWith("stays-", StringComparison.Ordinal) && inList)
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
            "load-in" =>
            [
                new(PlOp.LoadList, PlIds.Loaded, Rows: [root.Incoming!]),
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

        if (inList && of[Restore] is "mark-added" or "put-back")
        {
            steps.Add(new(PlOp.Add, PlIds.Roots, root.Target));
        }

        switch (of[Restore])
        {
            case "mark-added":
                steps.Add(new(PlOp.MarkAdded, Row: root.Target));
                break;
            case "stays-edited":
                steps.Add(new(PlOp.Edit, Row: root.Target));
                break;
            case "stays-updated":
                steps.Add(new(PlOp.AssignUpdated, Row: root.Target));
                break;
        }

        steps.Add(new(PlOp.Save));

        if (shown)
        {
            steps.Insert(0, new(PlOp.NewListOf, PlIds.View1, Rows: ["l1000"]));
            steps.AddRange([new(PlOp.AcceptSaved), new(PlOp.SaveList, PlIds.View1)]);
        }

        // 根だけの受け入れは、単一の子の削除を受け入れない。その子を書き換えたと言い切ると、店に無い行を在ると言うことになる
        var saysStored = single && accept == "AcceptChangesOnly" && of[Restore] == "stays-updated";
        return new PlBuild(
            new PlRun(
                family,
                of,
                root.World,
                root.Root,
                root.Target,
                steps,
                saysStored ? "state-asserted-against-the-store" : null
            ),
            null
        );
    }

    /// <summary>削除を保存せずに受け入れの口を呼び、その後で保存する列を作る</summary>
    /// <remarks>
    /// 保存に出していない削除があれば、受け入れは断られて何も変わらず、次の保存が消す。根だけの受け入れは、下の行の削除を見ない。
    /// </remarks>
    private static PlBuild? BuildAcceptWithoutSave(
        PlFamily family,
        IReadOnlyDictionary<string, string> of,
        AcceptRoot root
    )
    {
        var single = of[RootKind] == "profile";
        var inList = root.Root == PlIds.Roots;
        var (delete, accept, below) = (of[Delete], of[Accept], of[Below]);

        // 保存の結果を受け入れる口は、保存が無ければ呼べない。手は全部、受け入れの前に当てる
        if (
            accept is not ("AcceptChanges" or "AcceptChangesOnly" or "row")
            || (accept == "row" && !single)
            || of[When] != "before-accept"
            || of[Restore] != "none"
            || of[LinesView] != "none"
            || (delete == "remove" && !inList)
            || below is not ("none" or "mark" or "remove")
            || (below == "mark" && root.Child is null)
            || (below == "remove" && root.ChildList is null)
            || (delete == "none" && below == "none")
        )
        {
            return null;
        }

        var steps = new List<PlStep>();

        // 下の行を先に消しておく（後から親を消しても、断りの理由は親の削除のまま）
        if (below != "none")
        {
            steps.Add(
                below == "mark"
                    ? new(PlOp.MarkRemoved, Row: root.Child)
                    : new(PlOp.Remove, root.ChildList, root.Child)
            );
        }

        if (delete != "none")
        {
            steps.Add(
                delete == "mark"
                    ? new(PlOp.MarkRemoved, Row: root.Target)
                    : new(PlOp.Remove, PlIds.Roots, root.Target)
            );
        }

        steps.AddRange([
            accept == "row" ? new(PlOp.AcceptRowChanges, Row: root.Target) : AcceptStep(accept),
            new(PlOp.Save),
            new(PlOp.AcceptSaved),
            new(PlOp.Save),
        ]);
        return new PlBuild(new PlRun(family, of, root.World, root.Root, root.Target, steps), null);
    }

    /// <summary>根で組み立てて保存し、下の 1 行を先に、根を後に受け入れる列を作る</summary>
    private static PlBuild BuildBelowFirst(
        PlFamily family,
        IReadOnlyDictionary<string, string> of,
        AcceptRoot root,
        string child
    )
    {
        PlStep[] hands = of[Below] switch
        {
            "edit" => [new(PlOp.Edit, Row: child)],
            "mark" => [new(PlOp.MarkRemoved, Row: child)],
            "remove" => [new(PlOp.Remove, root.ChildList, child)],
            _ => [],
        };
        var first = new PlStep(PlOp.AcceptSavedRow, Row: child);
        PlStep[] steps =
        [
            new(PlOp.Edit, Row: child),
            new(PlOp.Save),
            .. of[When] == "before-accept" ? [.. hands, first] : (PlStep[])[first, .. hands],
            new(PlOp.AcceptSaved),
            new(PlOp.Save),
        ];
        return new PlBuild(new PlRun(family, of, root.World, root.Root, root.Target, steps), null);
    }
}
