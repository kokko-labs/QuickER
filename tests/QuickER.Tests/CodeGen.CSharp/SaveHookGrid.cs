using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Runtime;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>手を入れる時点</summary>
internal enum HookTiming
{
    /// <summary>保存の前に、フックの外で</summary>
    ByHand,

    /// <summary>ある行の Before フックの中で</summary>
    Before,

    /// <summary>ある行の After フックの中で</summary>
    After,
}

/// <summary>入れる手</summary>
internal enum HookMove
{
    /// <summary>削除の印を付ける</summary>
    Remove,

    /// <summary>外部キーを入れていない新しい子を足す</summary>
    AddChild,

    /// <summary>主キーを、どの行も持たない値へ変える</summary>
    RekeyToFree,

    /// <summary>主キーを、グラフに無い保存済みの行の値へ変える</summary>
    RekeyToOther,

    /// <summary>値を変えて、更新の印を付ける</summary>
    EditMarked,

    /// <summary>値だけを変える</summary>
    Edit,

    /// <summary>印を外す（<see cref="SaveHookUnmarks"/> の組だけが使う）</summary>
    Unmark,

    /// <summary>新しい行の印を付ける（<see cref="SaveHookUnmarksTests"/> の、消した行に付ける行と、SQL Server の網だけが使う）</summary>
    MarkAdded,
}

/// <summary>変更の無い後ろの根の下に置く、親と食い違う外部キーを持つ変更なしの子</summary>
/// <remarks>変更のある根の下にあれば、保存は書く前に断る。変更の無い根は検査しないので、保存は通る。</remarks>
internal enum HookStray
{
    None,

    /// <summary>子を置き、手はその親（根）に入れる</summary>
    BelowTarget,

    /// <summary>子を置き、手はその子に入れる</summary>
    IsTarget,
}

/// <summary>手を入れる先の、フックが当たる行から見た場所</summary>
internal enum HookPlace
{
    /// <summary>フックが当たる根</summary>
    SelfRoot,

    /// <summary>フックが当たる子</summary>
    SelfChild,

    Parent,
    Child,
    EarlierSibling,
    LaterSibling,
    EarlierRoot,
    LaterRoot,
}

/// <summary>消える先の、隣にある行</summary>
internal enum HookNeighbour
{
    None,

    /// <summary>先の一意な値を取る新しい行が、先より前に並ぶ</summary>
    TakesCodeAhead,

    /// <summary>先の一意な値を取る新しい行が、先より後ろに並ぶ</summary>
    TakesCodeBehind,

    /// <summary>先の主キーと一意な値を取る新しい行が、先より前に並ぶ</summary>
    TakesKeyAhead,

    /// <summary>先の主キーと一意な値を取る新しい行が、先より後ろに並ぶ</summary>
    TakesKeyBehind,

    /// <summary>先の子が、前に並ぶ根の下へ移る</summary>
    ChildMovesAhead,

    /// <summary>先の子が、後ろに並ぶ根の下へ移る</summary>
    ChildMovesBehind,
}

/// <summary>型と表の形（手の組には効かないはずの条件）</summary>
/// <param name="KeyEquality">子の等しさを主キーで決めるか（偽は参照）</param>
/// <param name="Optional">子の外部キーが NULL を持てるか</param>
/// <param name="Cascade">外部キーが ON DELETE CASCADE か（偽は NO ACTION）</param>
/// <param name="Array">子を配列で持つか（偽は List）</param>
internal sealed record HookShape(bool KeyEquality, bool Optional, bool Cascade, bool Array)
{
    /// <summary>形の全部</summary>
    public static IReadOnlyList<HookShape> All { get; } =
    [
        .. Enumerable
            .Range(0, 16)
            .Select(bits => new HookShape(
                (bits & 1) != 0,
                (bits & 2) != 0,
                (bits & 4) != 0,
                (bits & 8) != 0
            )),
    ];

    public override string ToString() =>
        $"等しさ={(KeyEquality ? "キー" : "参照")} 外部キー={(Optional ? "NULL 可" : "NOT NULL")}・{(Cascade ? "CASCADE" : "NO ACTION")} 子={(Array ? "配列" : "List")}";
}

/// <summary>1 組</summary>
/// <param name="Timing">手を入れる時点</param>
/// <param name="Move">入れる手</param>
/// <param name="Operation">フックが当たる行の操作（保存の前に入れるときは使わない）</param>
/// <param name="Target">手を入れる先の行の操作</param>
/// <param name="Place">手を入れる先の場所</param>
/// <param name="Neighbour">隣の行</param>
/// <param name="Shape">型と表の形</param>
internal sealed record HookCase(
    HookTiming Timing,
    HookMove Move,
    SaveOperation Operation,
    RowState Target,
    HookPlace Place,
    HookNeighbour Neighbour,
    HookShape Shape
)
{
    /// <summary>足す行の形（<see cref="SaveHookAddedRows"/> の組だけが持つ）</summary>
    public HookAddedRow? Added { get; init; }

    /// <summary>手を入れたフックが、当たっている行の操作を飛ばすか</summary>
    public bool Skips { get; init; }

    /// <summary>フックの当たる新しい子の外部キーを入れずにおき、保存に埋めさせるか</summary>
    public bool LeavesForeignKey { get; init; }

    /// <summary>後ろの根の下に置く、親と食い違う子</summary>
    public HookStray Stray { get; init; }

    /// <summary>手を入れる先が根か</summary>
    public bool TargetIsRoot =>
        Place
            is HookPlace.SelfRoot
                or HookPlace.Parent
                or HookPlace.EarlierRoot
                or HookPlace.LaterRoot;

    /// <summary>フックが当たる行と先が同じか</summary>
    public bool IsSelf => Place is HookPlace.SelfRoot or HookPlace.SelfChild;

    /// <summary>先を消す保存か（先の親を消す保存を含む）</summary>
    public bool DeletesTarget =>
        Target == RowState.Removed
        || (Place == HookPlace.Child && Operation == SaveOperation.Delete);

    /// <summary>
    /// フックが走る時点で、保存が先の行を歩き終えているか（docs の順：新しい行と更新する行をグラフの順に、続いて削除する行）
    /// </summary>
    public bool IsPassed =>
        !DeletesTarget
        && (
            Operation == SaveOperation.Delete
            || Place
                is HookPlace.SelfRoot
                    or HookPlace.SelfChild
                    or HookPlace.Parent
                    or HookPlace.EarlierSibling
                    or HookPlace.EarlierRoot
        );

    /// <summary>手の付ける削除の印が、次の保存まで残るか</summary>
    public bool IsDeferredRemoval =>
        Move == HookMove.Remove
        && !DeletesTarget
        && (Timing == HookTiming.After || (Timing == HookTiming.Before && IsPassed));

    /// <summary>手の足す子が、次の保存まで残るか（歩き終えた親に足した子。親自身のフックは、子を歩く前に走る）</summary>
    public bool IsDeferredChild =>
        Move == HookMove.AddChild
        && !DeletesTarget
        && (Timing == HookTiming.After || (Timing == HookTiming.Before && IsPassed && !IsSelf));

    /// <summary>手の変えた値を書くのが、次の保存になるか（保存が書かない行に After で印を付けた形）</summary>
    public bool IsDeferredEdit =>
        Timing == HookTiming.After
        && Move == HookMove.EditMarked
        && !DeletesTarget
        && Target == RowState.Unchanged;

    /// <summary>1 回目の保存の後に、次の保存が書くものが残るか</summary>
    public bool LeavesWork => IsDeferredRemoval || IsDeferredChild || IsDeferredEdit;

    /// <summary>手が、保存の書かない行の値を、印を付けずに変えるか（その値は、どの保存も書かない）</summary>
    public bool LeavesUnsavedValue =>
        Move is HookMove.Edit or HookMove.RekeyToFree or HookMove.RekeyToOther
        && Target == RowState.Unchanged;

    /// <summary>手が主キーを変えるか</summary>
    public bool IsRekey => Move is HookMove.RekeyToFree or HookMove.RekeyToOther;

    /// <summary>Before が、保存済みの行の主キーを変えるか</summary>
    public bool RekeysStoredBefore =>
        IsRekey && Timing == HookTiming.Before && Target != RowState.Added;

    public override string ToString() =>
        $"{Timing}（{(Timing == HookTiming.ByHand ? "-" : Operation)}）が {Place}（{Target}）に {Move}・隣 {Neighbour}・{Shape}{(Added is null ? "" : $"・{Added}")}{(Skips ? "・飛ばす" : "")}{(LeavesForeignKey ? "・外部キーは保存が埋める" : "")}{(Stray == HookStray.None ? "" : $"・食い違う子 {Stray}")}";
}

/// <summary>Save フックが行を変える形の総当たり</summary>
/// <remarks>
/// 時点・手・操作・場所・隣は、どの種も成り立つ組を全部作る。型と表の形は 1 組に 1 つずつ順に割り当て、種ごとに 1 つずつずらす。
/// </remarks>
internal static class SaveHookGrid
{
    /// <summary>
    /// 種の決め方（夜間の 8 つで、どの組も、等しさ × 外部キーの NULL の可否 × 削除の規則の全部と 1 回ずつ当たる）
    /// </summary>
    public static SeedSettings Seeds { get; } =
        new("QUICKER_SAVE_HOOK_SEEDS", 1, 8, singleVariable: "QUICKER_SAVE_HOOK_SEED");

    /// <summary>種 1 つが作る組（フックを使わない組は、最初の種が形の全部を掛けて作る）</summary>
    public static IEnumerable<HookCase> CasesOf(int seed) =>
        Moves()
            .Where(move => move.Timing != HookTiming.ByHand)
            .Select(
                (move, index) =>
                    WithShape(move, HookShape.All[(index * 7 + seed - Seeds.FirstSeed) % 16])
            )
            .Concat(
                Moves()
                    .Where(move => move.Timing == HookTiming.ByHand && seed == Seeds.FirstSeed)
                    .SelectMany(move =>
                        HookShape
                            .All.Where(shape => !shape.Array || CanBeArray(move))
                            .Select(shape => WithShape(move, shape))
                    )
            );

    /// <summary>種の指紋の要約（生成器が作った組だけを読む）</summary>
    public static string Summary(int seed) =>
        string.Join('\n', CasesOf(seed).Select(hookCase => hookCase.ToString()));

    /// <summary>作らない実装先を除いた、この網の実装先（除く理由は <see cref="SaveHookGridNotGenerated"/>）</summary>
    public static IReadOnlyList<HookBackend> Backends { get; } =
    [HookBackend.AdoSqlite, HookBackend.InMemory, HookBackend.EfCoreSqlite, HookBackend.Remote];

    /// <summary>組に型と表の形を割り当てる（配列で持てない組は List にする）</summary>
    public static HookCase WithShape(HookCase move, HookShape shape) =>
        move with
        {
            Shape = CanBeArray(move) ? shape : shape with { Array = false },
        };

    /// <summary>子を配列で持てる組か（消す子を配列で持つ保存は、書く前に断られる。手で印を付ける子だけは作る）</summary>
    private static bool CanBeArray(HookCase hookCase) =>
        hookCase.TargetIsRoot
            ? hookCase.Place != HookPlace.Parent || hookCase.Operation != SaveOperation.Delete
            : hookCase.Target != RowState.Removed
                && (
                    hookCase.Place == HookPlace.Child || hookCase.Operation != SaveOperation.Delete
                );

    /// <summary>この網の手（印を外す手は、別の総当たり <see cref="SaveHookUnmarks"/> が受け持つ。新しい行の印を付ける手は、消した行に付ける行と SQL Server の網だけが使う）</summary>
    public static IReadOnlyList<HookMove> OwnMoves { get; } =
    [
        .. Enum.GetValues<HookMove>()
            .Where(move => move is not (HookMove.Unmark or HookMove.MarkAdded)),
    ];

    /// <summary>成り立つ手の全部（形は割り当てる前）</summary>
    public static IEnumerable<HookCase> Moves() => Moves(OwnMoves);

    /// <summary><paramref name="moves"/> の、成り立つ組の全部（形は割り当てる前）</summary>
    public static IEnumerable<HookCase> Moves(IReadOnlyList<HookMove> moves) =>
        from timing in Enum.GetValues<HookTiming>()
        from move in moves
        from operation in Enum.GetValues<SaveOperation>()
        from target in Enum.GetValues<RowState>()
        from place in Enum.GetValues<HookPlace>()
        from neighbour in Enum.GetValues<HookNeighbour>()
        let hookCase = new HookCase(
            timing,
            move,
            operation,
            target,
            place,
            neighbour,
            HookShape.All[0]
        )
        where IsBuilt(hookCase)
        select hookCase;

    private static bool IsBuilt(HookCase hookCase)
    {
        if (hookCase.Timing == HookTiming.ByHand)
        {
            // フックの当たる行が無いので、先の根か子だけを、操作の 1 つで作る
            if (!hookCase.IsSelf || hookCase.Operation != SaveOperation.Insert)
            {
                return false;
            }
        }
        else if (hookCase.IsSelf && hookCase.Target != StateOf(hookCase.Operation))
        {
            return false;
        }

        // 外す印の無い行には入れない（フックの外で外した形は、比べる相手として流す）
        if (
            hookCase.Move == HookMove.Unmark
            && (hookCase.Target == RowState.Unchanged || hookCase.Timing == HookTiming.ByHand)
        )
        {
            return false;
        }

        // 子は、それより下の行を持たない
        if (hookCase.Move == HookMove.AddChild && !hookCase.TargetIsRoot)
        {
            return false;
        }

        // 消す親の下の行に当たるのは、削除のフックだけ
        if (
            hookCase.Place == HookPlace.Parent
            && hookCase.Target == RowState.Removed
            && hookCase.Operation != SaveOperation.Delete
        )
        {
            return false;
        }

        // 先と、先の主キーを取る新しい行の両方が変更を持つグラフは、Before より前の検査が断る（行を 2 度書くことになるため）
        if (
            hookCase is
            {
                Timing: HookTiming.Before,
                Move: HookMove.Remove,
                Target: RowState.Updated,
                Neighbour: HookNeighbour.TakesKeyAhead or HookNeighbour.TakesKeyBehind
            }
        )
        {
            return false;
        }

        return hookCase.Neighbour switch
        {
            HookNeighbour.None => true,
            _ when hookCase.Target == RowState.Added => false,
            _ when hookCase.Move != HookMove.Remove && hookCase.Target != RowState.Removed => false,
            // 印が次の保存まで残る手では、先の値がまだ空いていない
            HookNeighbour.ChildMovesAhead or HookNeighbour.ChildMovesBehind =>
                hookCase.TargetIsRoot,
            _ when hookCase.Target != RowState.Removed && hookCase.IsDeferredRemoval => false,
            HookNeighbour.TakesCodeAhead or HookNeighbour.TakesCodeBehind => true,
            _ => !hookCase.TargetIsRoot,
        };
    }

    /// <summary>操作を起こす行の状態</summary>
    public static RowState StateOf(SaveOperation operation) =>
        operation switch
        {
            SaveOperation.Insert => RowState.Added,
            SaveOperation.Update => RowState.Updated,
            SaveOperation.Delete => RowState.Removed,
            _ => throw new InvalidOperationException($"知らない操作 {operation}"),
        };
}
