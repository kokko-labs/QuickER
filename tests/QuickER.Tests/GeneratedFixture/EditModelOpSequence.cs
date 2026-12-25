using System;
using System.Collections.Generic;
using System.Linq;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の操作の列のエンジンの手（画面が対象の行へ加える操作）</summary>
/// <remarks>
/// <para>
/// 段 1（組み立ての前）の手は、コレクションの群が <see cref="Edit"/>・<see cref="MarkRemoved"/>・<see cref="Remove"/>・
/// <see cref="Replace"/>・<see cref="ReplaceWithSelf"/>・<see cref="Restore"/>・<see cref="AddRangeRestore"/>・<see cref="InsertRangeTwice"/>・
/// <see cref="Clear"/>・<see cref="BeginEditCancel"/>・
/// <see cref="BeginRemoveCancel"/>・<see cref="BeginMark"/>（孫の群は <see cref="RemoveParent"/>・<see cref="MoveToOtherParent"/>・<see cref="AddToOtherParentThenRemove"/> も）、単一の子の群が <see cref="Edit"/>・
/// <see cref="MarkRemoved"/>・<see cref="Detach"/>・<see cref="Replace"/>・<see cref="Restore"/>・<see cref="BeginEditCancel"/>・
/// <see cref="BeginDetachCancel"/>・<see cref="BeginMark"/>、根の群が <see cref="Edit"/>・<see cref="MarkRemoved"/>・
/// <see cref="BeginEditCancel"/>・<see cref="BeginMark"/>・<see cref="RemoveChild"/>（根の注文 100 を外す）。
/// コレクションにある対象への <see cref="Restore"/>・<see cref="AddRangeRestore"/> と、いつもの <see cref="InsertRangeTwice"/> は断られる手
/// （判定役が断りを期待し、ランナーが何も変わらないことを確かめる）。外した対象への <see cref="AddRangeRestore"/> は、重なりの無い範囲が
/// 断られずに通る対照になる。
/// 子孫を持つ要素の群（根のコレクションの顧客）は、コレクションの群の手に <see cref="MarkChildRemoved"/>・
/// <see cref="MarkChildAndGrandchildRemoved"/> を足す（子孫の削除の印で、戻した部分木の最初の形を決める）。
/// </para>
/// <para>
/// 段 2（組み立てと保存の間・保存と受け入れの間）の手は <see cref="DisplayBuild"/>・<see cref="SaveBuild"/>・<see cref="Edit"/>・
/// <see cref="MarkRemoved"/>・<see cref="Remove"/>（単一の子の群は null の代入）・<see cref="Restore"/>・<see cref="CancelEdit"/>
/// （根の群は外す手と戻す手を持たない）・<see cref="EditUnconvertible"/>・<see cref="EditUnpromoted"/>（昇格させない列を持つ群だけ）・
/// <see cref="MoveToOtherParent"/>・<see cref="AddToOtherParentThenRemove"/>（孫の群だけ）。
/// 位置 F・R（保存が投げた後）は、組み立てる手と昇格させない列の編集の代わりに <see cref="Clear"/>（コレクションの群だけ）と
/// <see cref="BeginEditCancel"/> を持ち、変換できない入力は組み立て直しの前の入力として持つ。
/// </para>
/// <para>
/// 段 4 の戻しの後の手は、戻した対象が捨てる行のときの <see cref="MarkTargetAdded"/> と、子孫を持つ要素の群だけが持つ
/// <see cref="MarkChildAdded"/>・<see cref="RemoveChild"/>（戻した対象の子へ当てる）。画面に残る対象には、戻しなしで、受け入れの時点で
/// 行の編集が開いていた列の <see cref="CancelEdit"/> と、削除を保存した根・単一の子の <see cref="MarkTargetAdded"/> を当てる。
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

    /// <summary>BeginEdit → MarkRemoved（行の編集を開いたまま残す）</summary>
    BeginMark,

    /// <summary>開いている行の編集を CancelEdit で取り消す（段 2 の手。開いた行の編集が無ければ何もしない）</summary>
    CancelEdit,

    /// <summary>表示用の組み立て（includeRemoved: false。作った実体は捨てる）</summary>
    DisplayBuild,

    /// <summary>保存用の組み立てをもう一度（組み立てと保存の間なら新しい実体を保存する・保存と受け入れの間なら捨てる）</summary>
    SaveBuild,

    /// <summary>対象の子（顧客の注文 100）に削除の印（段 1 の手）</summary>
    MarkChildRemoved,

    /// <summary>対象の子（顧客の注文 100）とその子（明細 1000）に削除の印（段 1 の手）</summary>
    MarkChildAndGrandchildRemoved,

    /// <summary>対象の子に MarkAdded（段 4 の戻しの後の手。捨てる新しい行になった子を挿入し直す）</summary>
    MarkChildAdded,

    /// <summary>対象の子を親のコレクションから外す（段 4 の戻しの後の手。根の群は段 1 の手で、根の注文 100 を外す）</summary>
    RemoveChild,

    /// <summary>
    /// 対象の入力の列（文字列でない列）の Binding へ変換できない文字列を書く（段 2 の位置 A・B の手と、位置 F・R の組み立て直しの前の手。
    /// 確定値は据え置き・変換のエラーが付く）
    /// </summary>
    EditUnconvertible,

    /// <summary>
    /// 対象の行を昇格させない列（ShouldMarkUpdated が偽の列）の確定値を Binding で変える（段 2 の位置 A・B の手。昇格させない列を持つ群だけ）
    /// </summary>
    EditUnpromoted,

    /// <summary>コレクションにある対象を、インデクサで同じ位置へ置き直す（段 1 の手。対象がコレクションにあるときだけ呼べる）</summary>
    ReplaceWithSelf,

    /// <summary>
    /// 対象に MarkAdded（段 4 の手。捨てる行として戻った対象と、削除を保存して画面に残る根・単一の子を、下の印の無い行ごと挿入し直す）
    /// </summary>
    MarkTargetAdded,

    /// <summary>
    /// 対象だけの並びを AddRange で戻す（段 1 の手。コレクションにある対象は断られ、外した対象は <see cref="Restore"/> と同じく戻る）
    /// </summary>
    AddRangeRestore,

    /// <summary>対象を 2 回並べた並びを InsertRange で先頭へ入れる（段 1 の手。対象がコレクションにあってもなくても断られる）</summary>
    InsertRangeTwice,

    /// <summary>
    /// 対象をもう一方の親（注文 100 と 101）へ移す（段 1・段 2 の手。コレクションにあれば外し、外部キーを直して移した先へ Add する）
    /// </summary>
    MoveToOtherParent,

    /// <summary>
    /// 対象をもう一方の親へ先に足し、その後で元の親のコレクションから外す（<see cref="MoveToOtherParent"/> と同じ結果になる。段 1・段 2 の手）
    /// </summary>
    AddToOtherParentThenRemove,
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

    /// <summary>
    /// 保存用の組み立ての後に、全件必須の保存（<c>RequireAllOperations</c>）を Before フックが断り、手を置いて保存用に組み立て直す
    /// （位置 F と同じ流れで、失敗の種類だけが違う）
    /// </summary>
    AfterRejectedSave,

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

    /// <summary>
    /// 保存の Before フックが削除をすべて飛ばし（書き込みは通す）、Mapper の AcceptSaved で受け入れる（根の削除を飛ばしたことは
    /// AcceptSaved の引数で渡す）
    /// </summary>
    AcceptSavedSkippingDeletes,

    /// <summary>
    /// 1 回の組み立てを 2 回に分けて保存する：対象でない要素の実体を先に保存して AcceptSaved で受け入れ、その後に対象の実体を保存して
    /// AcceptSaved で受け入れる（根のコレクションの群だけ。段 2 の位置 B の手は、2 回目の保存と受け入れの間に置く）
    /// </summary>
    AcceptSavedInTwoSaves,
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

    /// <summary>根（Mapper の根の AcceptSaved で受け入れる行そのもの）</summary>
    Root,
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
    /// <summary>対象の子孫への手（段 1 の子孫の削除の印と、段 4 の戻しの後の手）を持つか（根のコレクションの顧客の群）</summary>
    public bool HasDescendantMoves { get; init; }

    /// <summary>
    /// 対象の型が行を昇格させない列（手書きの partial が ShouldMarkUpdated を偽にする列）を持ち、段 2 の
    /// <see cref="EmMove.EditUnpromoted"/> を持つか（3 階層の世界の注文の群）
    /// </summary>
    public bool HasUnpromotedColumn { get; init; }

    /// <summary>根のコレクションの群か（段 3 の <see cref="EmAccept.AcceptSavedInTwoSaves"/> を持つ）</summary>
    public bool IsRootCollection { get; init; }

    /// <summary>生成器が必ず作る列の Id（作らなくなると群のテストが名指しで赤にする）</summary>
    public IReadOnlyList<string> RequiredRunIds { get; init; } = [];

    /// <summary>段 1 の手の語彙</summary>
    public IReadOnlyList<EmMove> Stage1Vocabulary =>
        TargetKind switch
        {
            EmTargetKind.Single => EditModelOpVocabulary.Single,
            EmTargetKind.Root => EditModelOpVocabulary.Root,
            _ when HasParentMove => EditModelOpVocabulary.Grandchild,
            _ when HasDescendantMoves => EditModelOpVocabulary.ElementWithDescendants,
            _ => EditModelOpVocabulary.Collection,
        };

    /// <inheritdoc/>
    public override string ToString() => Id;
}

/// <summary>段の手の語彙</summary>
internal static class EditModelOpVocabulary
{
    /// <summary>保存が投げた後に手を置いて組み立て直す位置か（位置 F と位置 R。どちらも失敗した保存は何も書かない）</summary>
    public static bool AfterFailure(EmPoint point) =>
        point is EmPoint.AfterFailedSave or EmPoint.AfterRejectedSave;

    /// <summary>コレクションの要素の段 1 の手</summary>
    public static IReadOnlyList<EmMove> Collection { get; } =
    [
        EmMove.Edit,
        EmMove.MarkRemoved,
        EmMove.Remove,
        EmMove.Replace,
        EmMove.ReplaceWithSelf,
        EmMove.Restore,
        EmMove.AddRangeRestore,
        EmMove.InsertRangeTwice,
        EmMove.Clear,
        EmMove.BeginEditCancel,
        EmMove.BeginRemoveCancel,
        EmMove.BeginMark,
    ];

    /// <summary>孫の段 1 の手（要素の手に、親を外す手ともう一方の親へ移す手を足す）</summary>
    public static IReadOnlyList<EmMove> Grandchild { get; } =
    [
        .. Collection,
        EmMove.RemoveParent,
        EmMove.MoveToOtherParent,
        EmMove.AddToOtherParentThenRemove,
    ];

    /// <summary>子孫を持つ要素の段 1 の手（要素の手に子孫の削除の印を足す）</summary>
    public static IReadOnlyList<EmMove> ElementWithDescendants { get; } =
    [.. Collection, EmMove.MarkChildRemoved, EmMove.MarkChildAndGrandchildRemoved];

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
        EmMove.BeginMark,
    ];

    /// <summary>
    /// 根の段 1 の手（根は外すコレクションも付け直すナビゲーションも持たない。根の注文 100 を外す手で、削除の印の根の下に追跡中の行を作る）
    /// </summary>
    public static IReadOnlyList<EmMove> Root { get; } =
    [EmMove.Edit, EmMove.MarkRemoved, EmMove.BeginEditCancel, EmMove.BeginMark, EmMove.RemoveChild];

    /// <summary>
    /// 段 2 の位置 A・B の手（<see cref="EmMove.Remove"/> は単一の子の群では null の代入。<see cref="EmMove.EditUnpromoted"/> は
    /// 昇格させない列を持つ群だけ、<see cref="EmMove.MoveToOtherParent"/>・<see cref="EmMove.AddToOtherParentThenRemove"/> は孫の群だけ）
    /// </summary>
    public static IReadOnlyList<EmMove> Stage2 { get; } =
    [
        EmMove.DisplayBuild,
        EmMove.SaveBuild,
        EmMove.Edit,
        EmMove.MarkRemoved,
        EmMove.Remove,
        EmMove.Restore,
        EmMove.CancelEdit,
        EmMove.EditUnconvertible,
        EmMove.EditUnpromoted,
        EmMove.MoveToOtherParent,
        EmMove.AddToOtherParentThenRemove,
    ];

    /// <summary>位置 F（保存が投げた後・組み立て直す前）の手（手なしは組み立て直すだけ。組み立て直しは位置 F に含まれる）</summary>
    /// <remarks>
    /// 位置 F の手は保存に入る組み立ての前に置くので、段 1 の 2 手に続く 3 手目になる。<see cref="EmMove.Clear"/> と
    /// <see cref="EmMove.BeginEditCancel"/> は、段 1 の 2 手で外して編集した行（外している間の編集の印を持つ行）を、Clear で手放す形と、
    /// 行の編集を開いて取り消す形を作る（Clear はコレクションの群だけ）。<see cref="EmMove.EditUnconvertible"/> は、保存する組み立て
    /// （組み立て直し）の前に打った変換できない入力で、組み立ての写しが変換のエラーを持つ形を作る（後に組み立て直しだけが続くので、
    /// 受け入れの後の入力の列を保存の外の同じ入力と比べられる）。
    /// </remarks>
    public static IReadOnlyList<EmMove> AfterFailedSave { get; } =
    [
        EmMove.None,
        EmMove.Edit,
        EmMove.MarkRemoved,
        EmMove.Remove,
        EmMove.Restore,
        EmMove.CancelEdit,
        EmMove.Clear,
        EmMove.BeginEditCancel,
        EmMove.EditUnconvertible,
        EmMove.MoveToOtherParent,
    ];

    /// <summary>
    /// 行を変える段 2 の手か（比べる列・削除の印・画面の上の場所を変える手。組み立てる手と、行の状態を変えない入力の手＝変換できない
    /// 入力・昇格させない列の編集は含めない）
    /// </summary>
    public static bool Mutates(EmMove move) =>
        move
            is EmMove.Edit
                or EmMove.MarkRemoved
                or EmMove.Remove
                or EmMove.Restore
                or EmMove.CancelEdit
                or EmMove.MoveToOtherParent
                or EmMove.AddToOtherParentThenRemove;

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
            EmMove.BeginMark => "BM",
            EmMove.CancelEdit => "CE",
            EmMove.DisplayBuild => "DB",
            EmMove.SaveBuild => "SB",
            EmMove.MarkChildRemoved => "MC",
            EmMove.MarkChildAndGrandchildRemoved => "MS",
            EmMove.MarkChildAdded => "MA",
            EmMove.RemoveChild => "RC",
            EmMove.EditUnconvertible => "UC",
            EmMove.EditUnpromoted => "NP",
            EmMove.ReplaceWithSelf => "RT",
            EmMove.MarkTargetAdded => "MT",
            EmMove.AddRangeRestore => "AR",
            EmMove.InsertRangeTwice => "IT",
            EmMove.MoveToOtherParent => "MV",
            EmMove.AddToOtherParentThenRemove => "MF",
            _ => throw new ArgumentOutOfRangeException(nameof(move), move, null),
        };

    /// <summary>段 2 の水準の名前（none か、位置 A＝保存の前・F＝保存が投げた後・R＝全件必須の保存が断られた後・B＝受け入れの前と手）</summary>
    public static string Stage2LevelOf(EmPoint point, EmMove move) =>
        point switch
        {
            EmPoint.None => "none",
            EmPoint.BeforeSave => "A-" + LevelOf(move),
            EmPoint.AfterFailedSave => "F-" + LevelOf(move),
            EmPoint.AfterRejectedSave => "R-" + LevelOf(move),
            EmPoint.BeforeAccept => "B-" + LevelOf(move),
            _ => throw new ArgumentOutOfRangeException(nameof(point), point, null),
        };

    /// <summary>段 4 の水準の名前（戻しの名前か、戻しの名前とカンマと戻しの後の手）</summary>
    public static string Stage4LevelOf(EmRestore restore, EmMove afterRestore) =>
        afterRestore == EmMove.None ? restore.ToString() : restore + "," + LevelOf(afterRestore);
}

/// <summary>EditModel の操作の列 1 本</summary>
/// <param name="Group">群</param>
/// <param name="Move1">段 1 の 1 手目</param>
/// <param name="Move2">段 1 の 2 手目</param>
/// <param name="Point">段 2 の位置</param>
/// <param name="Stage2Move">段 2 の手</param>
/// <param name="Accept">段 3 の受け入れ</param>
/// <param name="Restore">段 4 の戻し</param>
/// <param name="AfterRestore">段 4 の戻しの後の手（戻しなしなら受け入れの後の手。手なしは <see cref="EmMove.None"/>）</param>
internal sealed record EmRun(
    EmGroup Group,
    EmMove Move1,
    EmMove Move2,
    EmPoint Point,
    EmMove Stage2Move,
    EmAccept Accept,
    EmRestore Restore,
    EmMove AfterRestore = EmMove.None
)
{
    /// <summary>列の Id（群/段 1/段 2/段 3/段 4。段 4 の戻しの後の手は段 4 の後ろにカンマで続ける）</summary>
    public string Id =>
        string.Join(
            '/',
            Group.Id,
            Move1 == EmMove.None ? "none"
                : Move2 == EmMove.None ? EditModelOpVocabulary.LevelOf(Move1)
                : EditModelOpVocabulary.LevelOf(Move1) + "," + EditModelOpVocabulary.LevelOf(Move2),
            EditModelOpVocabulary.Stage2LevelOf(Point, Stage2Move),
            Accept.ToString(),
            Stage4Level
        );

    /// <summary>段 4 の水準（戻しの名前。戻しの後の手はカンマで続ける）</summary>
    public string Stage4Level => EditModelOpVocabulary.Stage4LevelOf(Restore, AfterRestore);

    /// <summary>段 1 の手（手なしを除く）</summary>
    public IEnumerable<EmMove> Stage1 => new[] { Move1, Move2 }.Where(move => move != EmMove.None);

    /// <summary>段 2 が行を変える手か</summary>
    public bool Stage2Mutates => Point != EmPoint.None && EditModelOpVocabulary.Mutates(Stage2Move);

    /// <summary>次元表の割り当て（段 4 の戻しとその後の手は因子に入れない＝受け入れの後の形で決まる）</summary>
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

    /// <summary>台帳の照らす先の表の割り当て（次元表の割り当てに段 4 を足したもの）</summary>
    public IReadOnlyDictionary<string, string> LedgerAssignment =>
        new Dictionary<string, string>(Assignment, StringComparer.Ordinal)
        {
            [EditModelOpDimensions.Stage4Factor] = Stage4Level,
        };

    /// <inheritdoc/>
    public override string ToString() => Id;
}

/// <summary>
/// EditModel の操作の列の生成器（種を使わない決定的な総当たり）：群ごとに、段 1 の 0〜2 手 × 段 2 × 段 3 の全積から、
/// 次元表の <c>isValid</c>（型として呼べない組）と作らない形の宣言（<see cref="EditModelOpSequenceNotGenerated"/>）に当たる組を外し、
/// 段 4 は判定役が受け入れの後に画面の外の行があると答えた列だけ戻しの列を足し（受け入れが断られる列には足さない）、対象を戻した列と、対象が
/// 画面に残る列に、判定役が当てられると答えた手（<see cref="EmOracle.MovesAfterRestore"/>）の列を足す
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
        .. EditModelOpVocabulary.AfterFailedSave.Select(move => (EmPoint.AfterRejectedSave, move)),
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

                        // 受け入れが断られる列（保存した実体が最後の組み立てでない）は段 4 を持たない（作らない形 restore-after-refused-accept）
                        if (RefusesAccept(run))
                        {
                            continue;
                        }

                        var restored = run with { Restore = EmOracle.RestoreAfterAccept(run) };

                        if (restored.Restore != EmRestore.None)
                        {
                            yield return restored;
                        }

                        // 段 4 の手（対象と、子孫への手を持つ群の対象の子への手）は、対象が画面にある列（戻した列と、残った列）だけに足す
                        if (restored.Restore != EmRestore.Parent)
                        {
                            foreach (var after in EmOracle.MovesAfterRestore(restored))
                            {
                                yield return restored with
                                {
                                    AfterRestore = after,
                                };
                            }
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// 列の受け入れが断られるか（受け入れの前に保存用の組み立てをもう一度行い、Mapper の AcceptSaved で受け入れる。保存した実体が
    /// 最後の組み立てでないので、ランナーは断りの確認で列を止める）
    /// </summary>
    /// <param name="run">列</param>
    public static bool RefusesAccept(EmRun run) =>
        run.Point == EmPoint.BeforeAccept
        && run.Stage2Move == EmMove.SaveBuild
        && run.Accept != EmAccept.AcceptChanges;
}
