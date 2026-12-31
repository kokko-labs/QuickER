using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の居場所の列の 1 手（一覧と行への公開の操作と、保存の 3 段）</summary>
internal enum PlOp
{
    /// <summary>親の無い一覧を、空で作る</summary>
    NewList,

    /// <summary>親の無い一覧を、行の並びを渡すコンストラクタで作る（行は <see cref="PlStep.Rows"/>）</summary>
    NewListOf,

    /// <summary>保存済みの行を読み直し、親の無い一覧に入れる（行のインスタンスは読み直したものに替わる）</summary>
    LoadList,

    /// <summary>新しい行を作る（どの一覧にも入れない）</summary>
    NewRow,

    /// <summary>新しい行を、主キーを空のまま作る（どの一覧にも入れない）</summary>
    NewRowWithoutKey,

    /// <summary>一覧へ <c>Add</c> で足す</summary>
    Add,

    /// <summary>一覧へ <c>AddRange</c> で足す</summary>
    AddRange,

    /// <summary>一覧の先頭へ <c>InsertRange</c> で足す</summary>
    InsertRange,

    /// <summary>一覧の要素をインデクサで別の行へ差し替える（差し替わる行は <see cref="PlStep.Other"/>）</summary>
    SetItem,

    /// <summary>一覧から <c>Remove</c> で外す</summary>
    Remove,

    /// <summary>一覧から、隣り合う行（<see cref="PlStep.Rows"/> のうち、いま居るもの）を <c>RemoveRange</c> で外す</summary>
    RemoveRange,

    /// <summary>一覧から <c>RemoveAll</c> で全部を外す</summary>
    RemoveAll,

    /// <summary>一覧を <c>Clear</c> で空にする</summary>
    Clear,

    /// <summary>一覧の <c>AcceptRemoved</c> を呼ぶ（保存はしていない）</summary>
    AcceptRemoved,

    /// <summary>一覧をまるごと親へ代入する</summary>
    AssignList,

    /// <summary>親へ新しい空の一覧を代入する（作る一覧の Id は <see cref="PlStep.List"/>）</summary>
    AssignEmptyList,

    /// <summary>単一の子を代入する</summary>
    AssignSingle,

    /// <summary>単一の子へ null を代入する</summary>
    ClearSingle,

    /// <summary>行の <c>RemoveFromParent</c> を呼ぶ</summary>
    RemoveFromParent,

    /// <summary>行に <c>MarkRemoved</c> を付ける</summary>
    MarkRemoved,

    /// <summary>行に <c>MarkAdded</c> を付ける</summary>
    MarkAdded,

    /// <summary>行に <c>MarkUnchanged</c> を付ける（保存していない削除の印を外す）</summary>
    MarkUnchanged,

    /// <summary>行の <c>RowState</c> へ <c>Added</c> を代入する</summary>
    AssignAdded,

    /// <summary>行の <c>RowState</c> へ <c>Unchanged</c> を代入する</summary>
    AssignUnchanged,

    /// <summary>行の <c>RowState</c> へ <c>Updated</c> を代入する</summary>
    AssignUpdated,

    /// <summary>行の <c>BeginEdit</c> を呼ぶ</summary>
    BeginEdit,

    /// <summary>行の <c>CancelEdit</c> を呼ぶ</summary>
    CancelEdit,

    /// <summary>行の外部キーを別の親へ直す</summary>
    SetForeignKey,

    /// <summary>行の値を編集する</summary>
    Edit,

    /// <summary>行の主キーを、どの行も使っていないキーへ打ち替える</summary>
    EditKey,

    /// <summary>保存用に組み立てて保存する</summary>
    Save,

    /// <summary>保存を <c>AcceptSaved</c> で受け入れる</summary>
    AcceptSaved,

    /// <summary>保存用に組み立てたが、保存先が断って何も書かない（受け入れは呼ばない）</summary>
    SaveRefused,

    /// <summary>根でなく、見せる一覧を保存用に組み立てて保存する</summary>
    SaveList,

    /// <summary>行 1 つだけを保存用に組み立てて保存する</summary>
    SaveRow,

    /// <summary>見せる一覧の保存を <c>AcceptSaved</c> で受け入れる</summary>
    AcceptList,

    /// <summary>根（一覧か 1 つの行）の <c>AcceptChanges()</c> で受け入れる</summary>
    AcceptChanges,

    /// <summary>根（一覧か 1 つの行）の <c>AcceptChanges(false)</c> で受け入れる</summary>
    AcceptChangesOnly,

    /// <summary>根の下の行自身の <c>AcceptChanges()</c> で受け入れる</summary>
    AcceptRowChanges,

    /// <summary>根の下の行自身の <c>AcceptChanges(false)</c> で受け入れる</summary>
    AcceptRowChangesOnly,

    /// <summary>行 1 つだけを、その行の Entity と一緒に <c>AcceptSaved</c> へ渡して受け入れる</summary>
    AcceptSavedRow,
}

/// <summary>1 手と、その相手</summary>
/// <param name="Op">手</param>
/// <param name="List">一覧の Id</param>
/// <param name="Row">行の Id</param>
/// <param name="Parent">親の行の Id</param>
/// <param name="Other">差し替わる行の Id</param>
/// <param name="Rows">行の Id の並び</param>
internal sealed record PlStep(
    PlOp Op,
    string? List = null,
    string? Row = null,
    string? Parent = null,
    string? Other = null,
    IReadOnlyList<string>? Rows = null
)
{
    /// <summary>報告に出す短い表記</summary>
    public string Describe() =>
        Op
        + "("
        + string.Join(
            ",",
            new[] { List, Row, Parent, Other, Rows is null ? null : string.Join("+", Rows) }.Where(
                part => part is not null
            )
        )
        + ")";
}

/// <summary>行と一覧の Id の決まり（行は表の頭文字とキー・一覧は表の名前と親の行の Id）</summary>
internal static class PlIds
{
    /// <summary>根の一覧（顧客。親を持たない）</summary>
    public const string Roots = "roots";

    /// <summary>見せる一覧の 1 つ目</summary>
    public const string View1 = "view1";

    /// <summary>見せる一覧の 2 つ目</summary>
    public const string View2 = "view2";

    /// <summary>別に読んだ一覧</summary>
    public const string Loaded = "loaded";

    /// <summary>顧客の行</summary>
    public static string Customer(int key) => Id('c', key);

    /// <summary>注文の行</summary>
    public static string Order(int key) => Id('o', key);

    /// <summary>明細の行</summary>
    public static string Line(int key) => Id('l', key);

    /// <summary>プロフィールの行（顧客の単一の子）</summary>
    public static string Profile(int key) => Id('p', key);

    /// <summary>自己参照の表の行</summary>
    public static string Node(int key) => Id('n', key);

    /// <summary>行の子の一覧の Id（<paramref name="table"/> は子の表の頭文字。単一の子の置き場所も 1 行だけの一覧とみなす）</summary>
    public static string ChildList(char table, string parent) => $"{table}:{parent}";

    /// <summary>行の表の頭文字</summary>
    public static char TableOf(string row) => row[0];

    /// <summary>行のキー</summary>
    public static int KeyOf(string row) => int.Parse(row.AsSpan(1), CultureInfo.InvariantCulture);

    /// <summary>頭文字とキーから Id を作る</summary>
    private static string Id(char table, int key) =>
        table + key.ToString(CultureInfo.InvariantCulture);
}

/// <summary>最初の行 1 つ</summary>
/// <param name="Id">行の Id</param>
/// <param name="Parent">親の行の Id（根は null）</param>
internal sealed record PlSeedRow(string Id, string? Parent);

/// <summary>世界の種類</summary>
internal enum PlWorldKind
{
    /// <summary>3 階層の世界（顧客 → 注文 → 明細）</summary>
    ThreeLevels,

    /// <summary>単一の子を持つ世界（顧客 → 注文・プロフィール）</summary>
    SingleChild,

    /// <summary>自己参照の世界（行が、同じ型の行の子の一覧に入る木）</summary>
    SelfReference,
}

/// <summary>世界の最初の行（店と画面の両方に、この順で並ぶ）</summary>
internal static class PlSeeds
{
    /// <summary>世界の最初の行</summary>
    /// <param name="world">世界の種類</param>
    public static IReadOnlyList<PlSeedRow> Of(PlWorldKind world) =>
        world switch
        {
            PlWorldKind.ThreeLevels =>
            [
                new("c1", null),
                new("c2", null),
                new("c4", null),
                new("o100", "c1"),
                new("o101", "c1"),
                new("o400", "c4"),
                new("l1000", "o100"),
                new("l1001", "o100"),
                new("l4000", "o400"),
            ],
            PlWorldKind.SingleChild =>
            [
                new("c1", null),
                new("c2", null),
                new("o100", "c1"),
                new("o200", "c2"),
                new("p10", "c1"),
            ],
            _ =>
            [
                new("n1", null),
                new("n2", "n1"),
                new("n3", "n2"),
                new("n4", "n2"),
                new("n5", "n1"),
                new("n30", "n3"),
                new("n50", "n5"),
            ],
        };
}

/// <summary>族の 1 つの列（因子の割り当てと、それを表す手の並び）</summary>
/// <param name="Family">族</param>
/// <param name="Assignment">因子の割り当て</param>
/// <param name="World">世界の種類</param>
/// <param name="Root">保存する根（<see cref="PlIds.Roots"/>＝根の一覧・行の Id＝その行だけ）</param>
/// <param name="Target">対象の行（戻した行の下が戻ったかを見る基点）</param>
/// <param name="Steps">手</param>
/// <param name="NotAsserted">流すが店と突き合わせない理由の、作らない形の宣言の Id（突き合わせるなら null）</param>
internal sealed record PlRun(
    PlFamily Family,
    IReadOnlyDictionary<string, string> Assignment,
    PlWorldKind World,
    string Root,
    string Target,
    IReadOnlyList<PlStep> Steps,
    string? NotAsserted = null
)
{
    /// <summary>報告に出す列の Id（因子の水準を並べたもの）</summary>
    public string Id =>
        string.Join("/", Family.Table.Factors.Select(factor => Assignment[factor.Name]));

    /// <summary>対象を戻す手（戻した行の下の行が戻るかを見る列か）</summary>
    public bool RestoresTarget =>
        (
            Family != PlFamilies.Aways
            && Family != PlFamilies.AwayTouches
            && Steps.Any(step => step.Op == PlOp.MarkAdded && step.Row == Target)
        )
        || Assignment.GetValueOrDefault(PlFamilies.Restore) == "undo";
}
