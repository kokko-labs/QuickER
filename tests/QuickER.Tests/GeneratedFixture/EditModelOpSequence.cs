using System;
using System.Collections.Generic;
using System.Linq;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の操作の列のエンジンの手（画面が対象の行へ加える操作）</summary>
/// <remarks>
/// <para>
/// 段 1（組み立ての前）の手は、コレクションの群が <see cref="Edit"/>・<see cref="MarkRemoved"/>・<see cref="Remove"/>・
/// <see cref="Replace"/>・<see cref="Restore"/>・<see cref="Clear"/>・<see cref="BeginEditCancel"/>・<see cref="BeginRemoveCancel"/>
/// （孫の群は <see cref="RemoveParent"/> も）、単一の子の群が <see cref="Edit"/>・<see cref="MarkRemoved"/>・<see cref="Detach"/>・
/// <see cref="Replace"/>・<see cref="Restore"/>・<see cref="BeginEditCancel"/>・<see cref="BeginDetachCancel"/>。
/// </para>
/// <para>
/// 段 2（組み立てと保存の間・保存と受け入れの間）の手は <see cref="DisplayBuild"/>・<see cref="SaveBuild"/>・<see cref="Edit"/>・
/// <see cref="MarkRemoved"/>・<see cref="Remove"/>（単一の子の群は null の代入）。
/// </para>
/// </remarks>
internal enum EmMove
{
    /// <summary>手なし</summary>
    None,

    /// <summary>編集（Binding の入力で値を変える）</summary>
    Edit,

    /// <summary>削除の印（MarkRemoved）</summary>
    MarkRemoved,

    /// <summary>コレクションから外す（Remove）</summary>
    Remove,

    /// <summary>置き換え（コレクションはインデクサで新しい行へ、単一の子は新しい行の代入）</summary>
    Replace,

    /// <summary>戻す（取り外した同じインスタンスを Add・単一の子は代入し直す）</summary>
    Restore,

    /// <summary>コレクションを空にする（Clear）</summary>
    Clear,

    /// <summary>BeginEdit → 編集 → CancelEdit</summary>
    BeginEditCancel,

    /// <summary>BeginEdit → Remove → CancelEdit</summary>
    BeginRemoveCancel,

    /// <summary>親をコレクションから外す（孫の群だけ）</summary>
    RemoveParent,

    /// <summary>単一の子のナビゲーションへ null を代入する</summary>
    Detach,

    /// <summary>BeginEdit → null の代入 → CancelEdit</summary>
    BeginDetachCancel,

    /// <summary>表示用の組み立て（includeRemoved: false。作った実体は捨てる）</summary>
    DisplayBuild,

    /// <summary>保存用の組み立てをもう一度（組み立てと保存の間なら新しい実体を保存する・保存と受け入れの間なら捨てる）</summary>
    SaveBuild,
}

/// <summary>段 2 の手を置く位置</summary>
internal enum EmPoint
{
    /// <summary>段 2 の手なし</summary>
    None,

    /// <summary>保存用の組み立てと保存の間</summary>
    BeforeSave,

    /// <summary>保存用の組み立ての後に保存が投げ、手を置いて保存用に組み立て直す（組み立て直したグラフを保存して受け入れる）</summary>
    AfterFailedSave,

    /// <summary>保存と受け入れの間</summary>
    BeforeAccept,
}

/// <summary>段 3 の受け入れの手</summary>
internal enum EmAccept
{
    /// <summary>Mapper の AcceptSaved（保存した実体を渡す）</summary>
    AcceptSaved,

    /// <summary>根の AcceptChanges（全部を受け入れる）</summary>
    AcceptChanges,
}

/// <summary>段 4（受け入れの後）の戻し</summary>
internal enum EmRestore
{
    /// <summary>戻さない</summary>
    None,

    /// <summary>画面の外にある親（孫の群の注文）を Add し直す</summary>
    Parent,

    /// <summary>画面の外にある対象を Add し直す（単一の子は代入し直す）</summary>
    Target,
}

/// <summary>群の対象の形</summary>
internal enum EmTargetKind
{
    /// <summary>コレクションの要素</summary>
    Element,

    /// <summary>単一の子</summary>
    Single,
}

/// <summary>EditModel の操作の列の群（世界・対象・行の出どころ）</summary>
/// <param name="Id">群の Id（次元表の因子 Group の水準）</param>
/// <param name="TargetKind">対象の形</param>
/// <param name="NewOrigin">対象が新しい行か（偽は保存済みの行）</param>
/// <param name="HasParentMove">親を外す手を持つか（孫の群）</param>
/// <param name="Layout">判定役の最初の行（店の中身と画面の木）</param>
/// <param name="CreateWorld">製品の世界を作る（新しいストアに最初の行を書いて読み、対象を用意する）</param>
internal sealed record EmGroup(
    string Id,
    EmTargetKind TargetKind,
    bool NewOrigin,
    bool HasParentMove,
    EmLayout Layout,
    Func<IEditModelOpWorld> CreateWorld
)
{
    /// <summary>段 1 の手の語彙</summary>
    public IReadOnlyList<EmMove> Stage1Vocabulary =>
        TargetKind == EmTargetKind.Single ? EditModelOpVocabulary.Single
        : HasParentMove ? EditModelOpVocabulary.Grandchild
        : EditModelOpVocabulary.Collection;

    /// <inheritdoc/>
    public override string ToString() => Id;
}

/// <summary>段の手の語彙</summary>
internal static class EditModelOpVocabulary
{
    /// <summary>コレクションの要素の段 1 の手</summary>
    public static IReadOnlyList<EmMove> Collection { get; } =
    [
        EmMove.Edit,
        EmMove.MarkRemoved,
        EmMove.Remove,
        EmMove.Replace,
        EmMove.Restore,
        EmMove.Clear,
        EmMove.BeginEditCancel,
        EmMove.BeginRemoveCancel,
    ];

    /// <summary>孫の段 1 の手（要素の手に親を外す手を足す）</summary>
    public static IReadOnlyList<EmMove> Grandchild { get; } = [.. Collection, EmMove.RemoveParent];

    /// <summary>単一の子の段 1 の手</summary>
    public static IReadOnlyList<EmMove> Single { get; } =
    [
        EmMove.Edit,
        EmMove.MarkRemoved,
        EmMove.Detach,
        EmMove.Replace,
        EmMove.Restore,
        EmMove.BeginEditCancel,
        EmMove.BeginDetachCancel,
    ];

    /// <summary>段 2 の手（<see cref="EmMove.Remove"/> は単一の子の群では null の代入）</summary>
    public static IReadOnlyList<EmMove> Stage2 { get; } =
    [EmMove.DisplayBuild, EmMove.SaveBuild, EmMove.Edit, EmMove.MarkRemoved, EmMove.Remove];

    /// <summary>位置 F（保存が投げた後・組み立て直す前）の手（手なしは組み立て直すだけ。組み立て直しは位置 F に含まれる）</summary>
    public static IReadOnlyList<EmMove> AfterFailedSave { get; } =
    [EmMove.None, EmMove.Edit, EmMove.MarkRemoved, EmMove.Remove];

    /// <summary>行を変える段 2 の手か（組み立てる手は行を変えない）</summary>
    public static bool Mutates(EmMove move) =>
        move is EmMove.Edit or EmMove.MarkRemoved or EmMove.Remove;

    /// <summary>次元表の水準の名前</summary>
    public static string LevelOf(EmMove move) =>
        move switch
        {
            EmMove.None => "none",
            EmMove.Edit => "ED",
            EmMove.MarkRemoved => "MR",
            EmMove.Remove => "RM",
            EmMove.Replace => "RP",
            EmMove.Restore => "RS",
            EmMove.Clear => "CL",
            EmMove.BeginEditCancel => "BE",
            EmMove.BeginRemoveCancel => "BR",
            EmMove.RemoveParent => "PR",
            EmMove.Detach => "NL",
            EmMove.BeginDetachCancel => "BN",
            EmMove.DisplayBuild => "DB",
            EmMove.SaveBuild => "SB",
            _ => throw new ArgumentOutOfRangeException(nameof(move), move, null),
        };

    /// <summary>段 2 の水準の名前（none か、位置 A＝保存の前・F＝保存が投げた後・B＝受け入れの前と手）</summary>
    public static string Stage2LevelOf(EmPoint point, EmMove move) =>
        point switch
        {
            EmPoint.None => "none",
            EmPoint.BeforeSave => "A-" + LevelOf(move),
            EmPoint.AfterFailedSave => "F-" + LevelOf(move),
            EmPoint.BeforeAccept => "B-" + LevelOf(move),
            _ => throw new ArgumentOutOfRangeException(nameof(point), point, null),
        };
}

/// <summary>EditModel の操作の列 1 本</summary>
/// <param name="Group">群</param>
/// <param name="Move1">段 1 の 1 手目</param>
/// <param name="Move2">段 1 の 2 手目</param>
/// <param name="Point">段 2 の位置</param>
/// <param name="Stage2Move">段 2 の手</param>
/// <param name="Accept">段 3 の受け入れ</param>
/// <param name="Restore">段 4 の戻し</param>
internal sealed record EmRun(
    EmGroup Group,
    EmMove Move1,
    EmMove Move2,
    EmPoint Point,
    EmMove Stage2Move,
    EmAccept Accept,
    EmRestore Restore
)
{
    /// <summary>列の Id（群/段 1/段 2/段 3/段 4）</summary>
    public string Id =>
        string.Join(
            '/',
            Group.Id,
            Move1 == EmMove.None ? "none"
                : Move2 == EmMove.None ? EditModelOpVocabulary.LevelOf(Move1)
                : EditModelOpVocabulary.LevelOf(Move1) + "," + EditModelOpVocabulary.LevelOf(Move2),
            EditModelOpVocabulary.Stage2LevelOf(Point, Stage2Move),
            Accept.ToString(),
            Restore.ToString()
        );

    /// <summary>段 1 の手（手なしを除く）</summary>
    public IEnumerable<EmMove> Stage1 => new[] { Move1, Move2 }.Where(move => move != EmMove.None);

    /// <summary>段 2 が行を変える手か</summary>
    public bool Stage2Mutates => Point != EmPoint.None && EditModelOpVocabulary.Mutates(Stage2Move);

    /// <summary>次元表の割り当て（段 4 の戻しは因子に入れない＝受け入れの後の形で決まる）</summary>
    public IReadOnlyDictionary<string, string> Assignment =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [EditModelOpDimensions.GroupFactor] = Group.Id,
            [EditModelOpDimensions.Move1Factor] = EditModelOpVocabulary.LevelOf(Move1),
            [EditModelOpDimensions.Move2Factor] = EditModelOpVocabulary.LevelOf(Move2),
            [EditModelOpDimensions.Stage2Factor] = EditModelOpVocabulary.Stage2LevelOf(
                Point,
                Stage2Move
            ),
            [EditModelOpDimensions.AcceptFactor] = Accept.ToString(),
        };

    /// <inheritdoc/>
    public override string ToString() => Id;
}

/// <summary>
/// EditModel の操作の列の生成器（種を使わない決定的な総当たり）：群ごとに、段 1 の 0〜2 手 × 段 2 × 段 3 の全積から、
/// 次元表の <c>isValid</c>（型として呼べない組）と作らない形の宣言（<see cref="EditModelOpSequenceNotGenerated"/>）に当たる組を外し、
/// 段 4 は判定役が受け入れの後に画面の外の行があると答えた列だけ戻しの列を足す
/// </summary>
internal static class EditModelOpSequence
{
    /// <summary>段 2 の手（位置と手。手なしを先頭に置く）</summary>
    public static IReadOnlyList<(EmPoint Point, EmMove Move)> Stage2Options { get; } =
    [
        (EmPoint.None, EmMove.None),
        .. EditModelOpVocabulary.Stage2.Select(move => (EmPoint.BeforeSave, move)),
        .. EditModelOpVocabulary.Stage2.Select(move => (EmPoint.BeforeAccept, move)),
        .. EditModelOpVocabulary.AfterFailedSave.Select(move => (EmPoint.AfterFailedSave, move)),
    ];

    /// <summary>群の列を作る</summary>
    /// <param name="group">群</param>
    public static IEnumerable<EmRun> Runs(EmGroup group)
    {
        var moves = new List<EmMove> { EmMove.None };
        moves.AddRange(group.Stage1Vocabulary);

        foreach (var move1 in moves)
        {
            foreach (var move2 in moves)
            {
                foreach (var (point, stage2) in Stage2Options)
                {
                    foreach (var accept in Enum.GetValues<EmAccept>())
                    {
                        var run = new EmRun(
                            group,
                            move1,
                            move2,
                            point,
                            stage2,
                            accept,
                            EmRestore.None
                        );

                        if (!EditModelOpDimensions.Table.IsValid(run.Assignment))
                        {
                            continue;
                        }

                        if (EditModelOpDimensions.ExclusionOf(run.Assignment) is not null)
                        {
                            continue;
                        }

                        yield return run;

                        var restore = EmOracle.RestoreAfterAccept(run);

                        if (restore != EmRestore.None)
                        {
                            yield return run with
                            {
                                Restore = restore,
                            };
                        }
                    }
                }
            }
        }
    }
}
