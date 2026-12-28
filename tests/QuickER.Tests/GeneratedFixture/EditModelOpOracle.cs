using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>判定役の行の形</summary>
internal enum EmRowKind
{
    /// <summary>根</summary>
    Root,

    /// <summary>コレクションの要素</summary>
    Element,

    /// <summary>単一の子</summary>
    Single,

    /// <summary>根のコレクション（画面の一覧。店の行を持たず、いつもグラフに入り、消す意図を持たない）</summary>
    List,
}

/// <summary>判定役の行の画面の上の場所</summary>
internal enum EmPlace
{
    /// <summary>画面にある（親のコレクションにある・単一の子として付いている）</summary>
    OnScreen,

    /// <summary>画面から外したが、削除の意図が残っている（保存済みの行を Remove・置き換えで外した）</summary>
    Tracked,

    /// <summary>画面から外し、削除の意図も無い（Clear・新しい行の取り外し・単一の子の null・削除の保存の後）</summary>
    Released,

    /// <summary>削除の印のまま保存と受け入れを終えて画面から去った（店に無い捨てる行。同じインスタンスを戻すと捨てる行のまま画面へ戻る）</summary>
    Departed,
}

/// <summary>判定役の最初の行</summary>
/// <param name="Id">行の Id（表とキー）</param>
/// <param name="Table">表の名前</param>
/// <param name="Key">主キー</param>
/// <param name="ParentId">親の行の Id（根は null）</param>
/// <param name="Kind">形</param>
/// <param name="Value">比べる列の値</param>
/// <param name="Stored">最初から店にあるか</param>
internal sealed record EmSeedRow(
    string Id,
    string Table,
    int Key,
    string? ParentId,
    EmRowKind Kind,
    string Value,
    bool Stored
);

/// <summary>判定役の最初の行と対象</summary>
/// <param name="Rows">最初の行（親を子より先に並べる）</param>
/// <param name="TargetId">対象の行の Id</param>
/// <param name="FreshTable">置き換えで作る新しい行の表</param>
/// <param name="ComparedTables">店と比べる表</param>
/// <param name="ChildId">子への手が当たる行の Id（子孫への手を持つ群は対象の子・根の群は根の注文。子への手を持たない群は null）</param>
/// <param name="GrandchildId">子孫への手が当たる対象の子の子の行の Id（子孫への手を持たない群は null）</param>
/// <param name="ParentComparedTable">店の値に親のキー（外部キー）を添えて比べる表（<see cref="ValueUnder"/>。無ければ null）</param>
/// <param name="MoveParentIds">対象を移す手が行き来する 2 つの親の行の Id（移す手を持たない群は null）</param>
internal sealed record EmLayout(
    IReadOnlyList<EmSeedRow> Rows,
    string TargetId,
    string FreshTable,
    IReadOnlyList<string> ComparedTables,
    string? ChildId = null,
    string? GrandchildId = null,
    string? ParentComparedTable = null,
    IReadOnlyList<string>? MoveParentIds = null
)
{
    /// <summary>親のキーを添えた値（親の間の移動を店の値の違いとして比べる）</summary>
    /// <param name="value">比べる列の値</param>
    /// <param name="parentKey">親のキー（外部キー）</param>
    public static string ValueUnder(string value, int parentKey) =>
        value + "@" + parentKey.ToString(CultureInfo.InvariantCulture);

    /// <summary>行の Id</summary>
    public static string IdOf(string table, int key) =>
        table + ":" + key.ToString(CultureInfo.InvariantCulture);
}

/// <summary>判定役の行（画面の意図）</summary>
internal sealed class EmRow
{
    /// <summary>行の Id</summary>
    public required string Id { get; init; }

    /// <summary>表の名前</summary>
    public required string Table { get; init; }

    /// <summary>主キー</summary>
    public required int Key { get; init; }

    /// <summary>親の行の Id（根は null。移す手が付け替える）</summary>
    public required string? ParentId { get; set; }

    /// <summary>形</summary>
    public required EmRowKind Kind { get; init; }

    /// <summary>画面が保存したい値</summary>
    public required string Value { get; set; }

    /// <summary>画面の上の場所</summary>
    public EmPlace Place { get; set; }

    /// <summary>削除の印を付けたか</summary>
    public bool Marked { get; set; }

    /// <summary>親の間を移してから、保存がまだ書いていないか</summary>
    public bool MovedUnsaved { get; set; }

    /// <summary>画面から外したときの削除の印（戻すとこれに戻る）</summary>
    public bool MarkedBeforeRemoval { get; set; }

    /// <summary>
    /// 店に無い行を画面から外したときの削除の印（同じコレクションへ戻すとこれに戻る。別のコレクションへ入れるか、コレクションを空に
    /// するか、受け入れが新しい行にすれば null で、外している間の印のまま残る）
    /// </summary>
    public bool? MarkedWhenTakenOff { get; set; }

    /// <summary>
    /// 受け入れが削除されたとみなした、店に残る行か（Before フックが削除を飛ばした単一の子：親の実体からは飛ばしたかが分からない。
    /// 組み立ての後に削除の印を取り消していれば、次の保存が挿入を試みる）
    /// </summary>
    public bool TakenAsDeleted { get; set; }

    /// <summary>写し</summary>
    public EmRow Clone() =>
        new()
        {
            Id = Id,
            Table = Table,
            Key = Key,
            ParentId = ParentId,
            Kind = Kind,
            Value = Value,
            Place = Place,
            Marked = Marked,
            MarkedBeforeRemoval = MarkedBeforeRemoval,
            MarkedWhenTakenOff = MarkedWhenTakenOff,
            TakenAsDeleted = TakenAsDeleted,
        };
}

/// <summary>保存の時点の行の判定（保存した実体が組み立てたときの画面の意図）</summary>
/// <param name="ParentId">組み立てたときの親の行の Id（根は null）</param>
/// <param name="Place">組み立てたときの場所</param>
/// <param name="Marked">組み立てたときの削除の印</param>
/// <param name="InGraph">組み立てた実体のグラフに入ったか（画面にあり、親もグラフに入った）</param>
/// <param name="Deleting">保存が行を消す意図か</param>
/// <param name="WasStored">保存の前に店にあったか</param>
/// <param name="DeletionSkipped">保存の Before フックが行の削除を飛ばしたか（消す意図の行を削除を飛ばす保存で保存し、その行を含む消す部分木の頂の行が店にあった）</param>
internal sealed record EmSnapshotRow(
    string? ParentId,
    EmPlace Place,
    bool Marked,
    bool InGraph,
    bool Deleting,
    bool WasStored,
    bool DeletionSkipped
);

/// <summary>
/// EditModel の操作の列の判定役（画面の意図のモデル）：最初の店の中身と、手の docs の意味だけから、保存の後に店にあるべき行と値を決める
/// </summary>
/// <remarks>
/// <para>
/// 手の意味（docs の EditModel の節）：編集は値を変える。MarkRemoved は削除の印。Remove・置き換えは保存済みの行なら削除の意図を残して
/// 画面から外し、新しい行なら何も残さず外す。同じインスタンスを同じコレクションへ戻すと、外している間に付けた印は消えて外す前の印へ戻る
/// （新しい行も同じ）。コレクションにある要素を同じインスタンスで
/// 戻す（Add）と断られ、何も変わらない。範囲の操作（AddRange・InsertRange）は、コレクションにある要素か同じインスタンスを 2 回含む並びを、
/// 何も入れる前に断る（重なりの無い並びは 1 つずつ入れるのと同じ）。インデクサで同じ位置へ自分自身を置き直すのは断られず、外して戻すのと同じく印も変更も
/// そのまま残る（開いていた行の編集は手放される）。Clear は画面を空にするだけで削除しない
/// （外していた行の印も外す前へ戻る）。外している間の編集は、画面の上の編集と同じく値の変更として残り、戻した後（Clear で手放した後も）の
/// 保存が書く（docs の Add し直しの段落）。BeginEdit…CancelEdit は間の編集を取り消し、間の取り外しは取り外しのまま残る。BeginEdit の後に
/// 開いたまま残した行の編集は、CancelEdit が BeginEdit の時点の値と印へ戻す（コレクションから外すと行の編集は手放され、取り消せなくなる）。開いた行の編集が無いときの CancelEdit は何もしない。
/// 単一の子の null は外すだけで削除しない。親を外すと子孫ごと削除の意図になる。根の削除の印は子孫ごと削除の意図になる。
/// もう一方の親へ移す手（外部キーを直して移した先へ Add する）は行の付け替えで、移した先で外す前の印へ戻り、元の親の下には削除の意図を残さない。
/// </para>
/// <para>
/// 保存（グラフ保存）：グラフに入った行のうち、削除の印の行と、画面から外して削除の意図が残る行と、削除する親の子孫を消す。
/// ほかのグラフの行は値を書く。グラフの外（画面の外の親の子孫・Clear で外した行）は触らない。Before フックが削除を飛ばす保存は、
/// 消す意図の行を消さず、書きもしない。
/// </para>
/// <para>
/// 受け入れ（docs の「After a confirmed save」と Mapper の AcceptSaved の XmlDoc）：削除を保存した Remove の行は子孫ごと新しい行になる
/// （戻すと挿入）。削除を保存した行（根・要素・単一の子）の下で Remove で外していた行も、追跡から外れて子孫ごと新しい行になる。
/// 削除を保存した印の要素は、店に無い捨てる行として画面から去る。その下の画面の行は新しい行に、印の付いた子孫は捨てる行に、
/// 下で外していた行は新しい行になる。去った要素を戻すと捨てる行のまま保存に入らず、MarkAdded すると印を外した新しい行として下の
/// 印の無い行ごと挿入する（印の付いた子孫は挿入しない）。印の単一の子と根は付いたまま残る（null を代入するまで）。印の付いた子孫は
/// 削除した親の下でも印のまま、店に無い捨てる新しい行としてコレクションに残り（親を戻しても挿入しない）、その下の行も店に無い。捨てる行を
/// MarkAdded すると、印を外した新しい行として下の印の無い行ごと挿入する。組み立てで削除した行の削除を、保存の前か受け入れの前に取り消した（戻した・行の編集を
/// 取り消した）行は、店から消えているので子孫ごと新しい行になる（次の保存が画面にある子孫ごと挿入する）。削除をフックが飛ばした行は
/// 受け入れの前のまま残り、その下で外していた保存済みの行も削除の意図を残したまま追跡される。削除を保存に入れた行（フックが飛ばした行も）の下で外した新しい行は、店に無いので削除の意図を持たない
/// （画面の外の新しい行のまま、戻すと挿入）。ただし単一の子は親の実体から飛ばしたかが分からないので削除されたとみなされ、下で外していた行の
/// 追跡も解かれ、削除を取り消していれば次の保存が店に残る行の挿入を試みて主キーで断られる。保存の後に加えた手は受け入れの後も残る。
/// 1 回の組み立てを 2 回に分けて保存して受け入れても、受け入れは渡された保存に入った行だけを決着させるので、1 回で保存したときと同じになる。
/// </para>
/// <para>
/// 開いた行の編集は、行を書いた保存・行の削除を保存した保存の受け入れで手放され、後の CancelEdit は何もしない（DB の行より前の値と状態へ
/// 戻さない）。削除をフックが飛ばした要素と、保存に入らなかった行（足して消した新しい行を含む）の編集は開いたまま残り、CancelEdit が戻す。
/// 削除を保存して付いたまま残る根・単一の子は、MarkAdded すると、去った要素を戻して MarkAdded したときと同じく、下の印の無い行ごと挿入する。
/// </para>
/// <para>
/// 入力の手（変換できない入力・昇格させない列の編集）は、確定値か行の状態を変えないので、画面の意図を変えない（保存の外の同じ入力と同じ）。
/// 保存用の組み立ての後に打った入力と、保存が投げた後の組み立て直しの前に打った変換できない入力（組み立ての写しが変換のエラーを持つ）は、
/// どちらも受け入れの後に入力文字列と変換のエラーが残る。受け入れの後の入力の列そのもの（入力文字列・入力のエラー・確定値・行の状態）は、
/// 判定役でなく、同じ手を受け入れの後に当てた列と比べる（<see cref="EmCheck.InputKept"/>）。
/// </para>
/// <para>
/// 受け入れの削除の取り消しと印の子孫の扱いは分岐の軸の台帳の項目 m6-nea1・m6-nea7 の、受け入れの後の入力の列と昇格は項目 m6-nea3・m6-nea4 の照らす先。
/// </para>
/// <para>
/// EditModel の RowState・IsEditing・コレクションの中身・組み立てた実体は読まない（判定役が製品の前提を写さない）。
/// </para>
/// </remarks>
internal sealed class EmOracle
{
    private readonly Dictionary<string, EmRow> _rows;
    private readonly EmLayout _layout;
    private int _edits;
    private int _nextFreshKey = FirstFreshKey;

    /// <summary>対象の行の編集が開いているか（BeginMark が開いたまま残した）</summary>
    private bool _editOpen;

    /// <summary>最後の受け入れの直前に、対象の行の編集が開いていたか（受け入れの後の CancelEdit を当てる列を決める）</summary>
    private bool _editOpenBeforeAccept;

    /// <summary>
    /// 開いている行の編集を、対象を画面から外している間に始めたか（受け入れの後の CancelEdit は作らない形 cancel-edit-begun-while-set-aside）
    /// </summary>
    private bool _editBegunOffScreen;

    /// <summary>行の編集を開いた時点の対象の値（CancelEdit がこれへ戻す）</summary>
    private string _editValue = "";

    /// <summary>行の編集を開いた時点の対象の削除の印（CancelEdit がこれへ戻す）</summary>
    private bool _editMarked;

    /// <summary>置き換えで作る新しい行の最初のキー</summary>
    public const int FirstFreshKey = 901;

    private EmOracle(EmLayout layout)
    {
        _layout = layout;
        _rows = new Dictionary<string, EmRow>(StringComparer.Ordinal);
        Store = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var seed in layout.Rows)
        {
            _rows[seed.Id] = new EmRow
            {
                Id = seed.Id,
                Table = seed.Table,
                Key = seed.Key,
                ParentId = seed.ParentId,
                Kind = seed.Kind,
                Value = seed.Value,
                Place = EmPlace.OnScreen,
            };

            if (seed.Stored)
            {
                Store[seed.Id] = StoredForm(_rows[seed.Id]);
            }
        }
    }

    /// <summary>行を保存したときの店の値（親のキーを添えて比べる表は <see cref="EmLayout.ValueUnder"/>、ほかは値のまま）</summary>
    private string StoredForm(EmRow row) =>
        row.Table == _layout.ParentComparedTable
            ? EmLayout.ValueUnder(row.Value, _rows[row.ParentId!].Key)
            : row.Value;

    /// <summary>店にあるべき行（行の Id → 値。根も含む）</summary>
    public Dictionary<string, string> Store { get; }

    /// <summary>対象の行</summary>
    public EmRow Target => _rows[_layout.TargetId];

    /// <summary>判定役を最初の状態で作る</summary>
    /// <param name="layout">最初の行</param>
    public static EmOracle Start(EmLayout layout) => new(layout);

    /// <summary>手の後に、画面の外にある戻せる行（受け入れの後の段 4 の戻しを決める）</summary>
    /// <param name="run">列（段 4 は見ない）</param>
    public static EmRestore RestoreAfterAccept(EmRun run) => AfterAccept(run).Restorable();

    /// <summary>
    /// 段 4 の戻しの後（戻しなしなら受け入れの後）に当てられる手（行の編集が開いたままか、受け入れの前に開いていた対象の CancelEdit・
    /// 画面にある店に無い印の対象の MarkAdded と、戻した対象に、子孫への手を持つ群の、捨てる新しい行の子の MarkAdded と画面にある子の取り外し）
    /// </summary>
    /// <param name="run">列（段 4 の戻しまでを当てる。戻しの後の手は見ない）</param>
    public static IReadOnlyList<EmMove> MovesAfterRestore(EmRun run)
    {
        var oracle = AfterAccept(run);
        oracle.Restore(run.Restore);
        var moves = new List<EmMove>();

        if (oracle._editOpenBeforeAccept && !oracle._editBegunOffScreen)
        {
            moves.Add(EmMove.CancelEdit);
        }

        if (oracle.IsDiscardedOnScreen(oracle.Target))
        {
            moves.Add(EmMove.MarkTargetAdded);
        }

        if (!run.Group.HasDescendantMoves || run.Restore != EmRestore.Target)
        {
            return moves;
        }

        var child = oracle._rows[run.Group.Layout.ChildId!];

        if (oracle.IsDiscardedOnScreen(child))
        {
            moves.Add(EmMove.MarkChildAdded);
        }

        if (child.Place == EmPlace.OnScreen)
        {
            moves.Add(EmMove.RemoveChild);
        }

        return moves;
    }

    /// <summary>
    /// 列の組み立てに対象の実体が入るか（画面にあって足して消した新しい行でないか、削除の意図を残して外してある。2 回に分ける保存は、
    /// 2 回目に保存する対象の実体がある列にだけ作る）
    /// </summary>
    /// <param name="run">列（段 1 と、失敗した保存の後の手だけを見る）</param>
    public static bool BuildsTarget(EmRun run)
    {
        var oracle = Start(run.Group.Layout);

        foreach (var move in run.Stage1)
        {
            oracle.Apply(move);
        }

        if (EditModelOpVocabulary.AfterFailure(run.Point) && run.Stage2Move != EmMove.None)
        {
            oracle.Apply(run.Stage2Move);
        }

        var target = oracle.Target;
        return target.Place == EmPlace.Tracked
            || (oracle.InGraph(target) && !oracle.IsDiscardedOnScreen(target));
    }

    /// <summary>どの世界の店にも画面にも無いキー（表明 13 の打ち直し）</summary>
    public const int AbsentKey = 777777;

    /// <summary>対象と同じ表のほかの行のキー（表明 13 の打ち直し。ほかの行が無い表は根のキーと重ならない 1）</summary>
    public int OtherKey() =>
        _rows
            .Values.Where(row => row.Table == Target.Table && row.Id != Target.Id)
            .Select(row => row.Key)
            .FirstOrDefault(Target.Key + 1);

    /// <summary>
    /// 対象のキーの打ち直しを保存が断るべきか：店にある行で、次の保存に入る（グラフに入るか、消す意図がある）。受け入れが削除された
    /// とみなした行は、店に残っていても次の保存が挿入する新しい行なので断らない
    /// </summary>
    public bool KeepsStoredKey() =>
        Store.ContainsKey(Target.Id)
        && !Target.TakenAsDeleted
        && (InGraph(Target) || Deleting(Target));

    /// <summary>行が画面にある捨てる行か（削除の印があり店に無い。削除を保存して付いたまま残る根・単一の子を含む）</summary>
    private bool IsDiscardedOnScreen(EmRow row) =>
        row.Place == EmPlace.OnScreen && row.Marked && !Store.ContainsKey(row.Id);

    /// <summary>列の段 1〜3 を当てた判定役（段 4 は当てない）</summary>
    private static EmOracle AfterAccept(EmRun run)
    {
        var oracle = Start(run.Group.Layout);

        foreach (var move in run.Stage1)
        {
            oracle.Apply(move);
        }

        // 位置 F の手は失敗した保存の後・保存する組み立ての前なので、段 1 の手と同じく保存に入る
        if (EditModelOpVocabulary.AfterFailure(run.Point) && run.Stage2Move != EmMove.None)
        {
            oracle.Apply(run.Stage2Move);
        }

        var snapshot = oracle.Save(SkipsDeletes(run));

        if (run.Point == EmPoint.BeforeAccept || run.Point == EmPoint.BeforeSave)
        {
            oracle.Apply(run.Stage2Move);
        }

        oracle.Accept(snapshot);
        return oracle;
    }

    /// <summary>変換できない入力の手が書く文字列（どの世界の入力の列の型にも変換できない）</summary>
    public const string UnconvertibleInput = "12x";

    /// <summary>昇格させない列の編集の手が書く値（注文の金額。最初の行・新しい行の金額と重ならない）</summary>
    public const string UnpromotedInput = "777";

    /// <summary>入力の手（変換できない入力・昇格させない列の編集）と、世界へ書かせる文字列</summary>
    /// <param name="move">入力の手</param>
    public static EmStep InputStep(EmMove move) =>
        move switch
        {
            EmMove.EditUnconvertible => new EmStep(move, Value: UnconvertibleInput),
            EmMove.EditUnpromoted => new EmStep(move, Value: UnpromotedInput),
            _ => throw new ArgumentOutOfRangeException(nameof(move), move, null),
        };

    /// <summary>入力の手か（段 2 の変換できない入力・昇格させない列の編集）</summary>
    /// <param name="move">手</param>
    public static bool IsInputMove(EmMove move) =>
        move is EmMove.EditUnconvertible or EmMove.EditUnpromoted;

    /// <summary>列の最初の保存が、Before フックが削除を飛ばす保存か</summary>
    /// <param name="run">列</param>
    public static bool SkipsDeletes(EmRun run) => run.Accept == EmAccept.AcceptSavedSkippingDeletes;

    /// <summary>手を当てる（段 1 と段 2。組み立てる手は何も変えない）</summary>
    /// <param name="move">手</param>
    /// <returns>手が作った値（編集の値か新しい行のキー。無ければ null）</returns>
    public EmStep Apply(EmMove move)
    {
        var target = Target;
        var single = target.Kind == EmRowKind.Single;

        switch (move)
        {
            case EmMove.None:
            case EmMove.DisplayBuild:
            case EmMove.SaveBuild:
                return new EmStep(move);
            case EmMove.EditUnconvertible:
            case EmMove.EditUnpromoted:
                // 入力の手は比べる列・削除の印・場所を変えない（変換できない入力は確定値を変えず、昇格させない列の編集は行の状態を
                // 変えない）。保存の外の同じ入力と同じく、店と変更の残りの意図は変わらない
                return InputStep(move);
            case EmMove.BeginEditCancel:
                // 開いている行の編集があれば、BeginEdit は何もせず CancelEdit がその編集ごと取り消す
                if (_editOpen)
                {
                    CancelOpenEdit();
                }

                return new EmStep(move);
            case EmMove.BeginMark:
                if (!_editOpen)
                {
                    _editOpen = true;
                    _editBegunOffScreen = target.Place != EmPlace.OnScreen;
                    _editValue = target.Value;
                    _editMarked = target.Marked;
                }

                target.Marked = true;
                return new EmStep(move);
            case EmMove.CancelEdit:
                // 開いている行の編集が無ければ何もしない手（CancelEdit は行の編集が開いていなければ何も変えない）
                if (_editOpen)
                {
                    CancelOpenEdit();
                }

                return new EmStep(move);
            case EmMove.Edit:
                _edits++;
                target.Value = "e" + _edits.ToString(CultureInfo.InvariantCulture);
                return new EmStep(move, Value: target.Value);
            case EmMove.MarkRemoved:
                target.Marked = true;
                return new EmStep(move);
            case EmMove.Remove when single:
            case EmMove.Detach:
                DetachSingle();
                return new EmStep(move);
            case EmMove.BeginDetachCancel:
                // null の代入は行の編集に触らないので、CancelEdit が開いている編集を取り消す
                if (_editOpen)
                {
                    CancelOpenEdit();
                }

                DetachSingle();
                return new EmStep(move);
            case EmMove.Remove:
            case EmMove.BeginRemoveCancel:
                if (target.Place == EmPlace.OnScreen)
                {
                    // コレクションから外すと行の編集は手放される（取り消さない）
                    _editOpen = false;
                    TakeOffScreen(target);
                }
                else if (move == EmMove.BeginRemoveCancel && _editOpen)
                {
                    // 外す要素が無いので、CancelEdit が開いている編集を取り消す
                    CancelOpenEdit();
                }

                return new EmStep(move);
            case EmMove.Replace:
            {
                var key = _nextFreshKey++;
                var fresh = new EmRow
                {
                    Id = EmLayout.IdOf(_layout.FreshTable, key),
                    Table = _layout.FreshTable,
                    Key = key,
                    ParentId = target.ParentId,
                    Kind = target.Kind,
                    Value = "f" + key.ToString(CultureInfo.InvariantCulture),
                    Place = EmPlace.OnScreen,
                };

                if (single)
                {
                    DetachSingle();
                }
                else
                {
                    if (target.Place != EmPlace.OnScreen)
                    {
                        throw new InvalidOperationException(
                            "置き換えは対象がコレクションにあるときだけ呼べる（次元表の isValid が外す）"
                        );
                    }

                    _editOpen = false;
                    TakeOffScreen(target);
                }

                _rows[fresh.Id] = fresh;
                return new EmStep(move, Value: fresh.Value, FreshKey: key);
            }
            case EmMove.InsertRangeTwice:
                // 同じインスタンスを 2 回並べた範囲は、コレクションにあれば持っている要素として、無ければ並びの中の重複として、
                // 何も入れる前に断られる
                return new EmStep(move, Refused: true);
            case EmMove.Restore:
            case EmMove.AddRangeRestore:
                // コレクションにある要素の Add と、それを含む範囲は断られ、何も変えない（単一の子の代入し直しは同じインスタンスを付け直すだけ）。
                // 重なりの無い範囲は 1 つずつの Add と同じく戻す
                if (target.Kind == EmRowKind.Element && target.Place == EmPlace.OnScreen)
                {
                    return new EmStep(move, Refused: true);
                }

                RestoreRow(target);
                return new EmStep(move);
            case EmMove.ReplaceWithSelf:
                if (target.Place != EmPlace.OnScreen)
                {
                    throw new InvalidOperationException(
                        "同じ位置への置き直しは対象がコレクションにあるときだけ呼べる（次元表の isValid が外す）"
                    );
                }

                // 外して同じインスタンスを戻すのと同じで、印も値もそのまま残り、開いていた行の編集だけが手放される
                _editOpen = false;
                TakeOffScreen(target);
                RestoreRow(target);
                return new EmStep(move);
            case EmMove.MoveToOtherParent:
            case EmMove.AddToOtherParentThenRemove:
            {
                // コレクションにあれば外し、もう一方の親へ外部キーを直して入れる（開いていた行の編集は確定する）。移した行は外す前の印へ戻る
                _editOpen = false;

                if (target.Place == EmPlace.OnScreen)
                {
                    TakeOffScreen(target);
                }

                target.ParentId = _layout.MoveParentIds!.Single(id => id != target.ParentId);
                target.MovedUnsaved = true;
                // 戻すのでなく別のコレクションへ入れるので、新しい行の、外している間の印は残る
                target.MarkedWhenTakenOff = null;
                RestoreRow(target);
                return new EmStep(move, Value: KeyText(_rows[target.ParentId]));
            }
            case EmMove.MarkTargetAdded:
                if (!IsDiscardedOnScreen(target))
                {
                    throw new InvalidOperationException(
                        $"{target.Id} は画面にある捨てる行でない（MarkAdded の手は判定役の MovesAfterRestore が捨てる行にだけ作る）"
                    );
                }

                // 捨てる行の印を外し、新しい行として挿入する（下の印の無い行も、対象がグラフに入るので挿入する）
                target.Marked = false;
                return new EmStep(move);
            case EmMove.Clear:
                if (target.Place == EmPlace.OnScreen)
                {
                    // 空にするコレクションにある要素の行の編集は手放される
                    _editOpen = false;
                }

                foreach (
                    var row in _rows.Values.Where(row =>
                        row.ParentId == target.ParentId
                        && row.Kind == EmRowKind.Element
                        && row.Place != EmPlace.Departed
                    )
                )
                {
                    // コレクションは外した行を手放すので、戻しても外す前の印へは戻らない
                    row.MarkedWhenTakenOff = null;

                    if (row.Place == EmPlace.Tracked)
                    {
                        row.Marked = row.MarkedBeforeRemoval;
                    }

                    row.Place = EmPlace.Released;
                }

                return new EmStep(move);
            case EmMove.RemoveParent:
            {
                // 外すのは最初の親（注文 100）。もう一方の親へ移した対象は画面に残る
                var parent = _rows[_layout.MoveParentIds![0]];

                if (parent.Place == EmPlace.OnScreen)
                {
                    TakeOffScreen(parent);
                }

                return new EmStep(move);
            }
            case EmMove.MarkChildRemoved:
                _rows[_layout.ChildId!].Marked = true;
                return new EmStep(move);
            case EmMove.MarkChildAndGrandchildRemoved:
                _rows[_layout.ChildId!].Marked = true;
                _rows[_layout.GrandchildId!].Marked = true;
                return new EmStep(move);
            case EmMove.MarkChildAdded:
            {
                var child = _rows[_layout.ChildId!];

                if (Store.ContainsKey(child.Id) || child.Place != EmPlace.OnScreen)
                {
                    throw new InvalidOperationException(
                        $"{child.Id} は捨てる新しい行でない（MarkAdded の手は判定役の MovesAfterRestore が捨てる新しい行にだけ作る）"
                    );
                }

                // 捨てる新しい行の印を外し、新しい行として挿入する（下の印の無い行も、親がグラフに入るので挿入する）
                child.Marked = false;
                return new EmStep(move);
            }
            case EmMove.RemoveChild:
            {
                var child = _rows[_layout.ChildId!];

                if (child.Place == EmPlace.OnScreen)
                {
                    TakeOffScreen(child);
                }

                return new EmStep(move);
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(move), move, null);
        }
    }

    /// <summary>保存する（グラフ保存の意図を店へ当て、組み立てた時点の判定を返す）</summary>
    /// <param name="skipDeletes">保存の Before フックが削除をすべて飛ばすか（消す意図の行は消さず、書きもしない）</param>
    public IReadOnlyDictionary<string, EmSnapshotRow> Save(bool skipDeletes = false)
    {
        var snapshot = new Dictionary<string, EmSnapshotRow>(StringComparer.Ordinal);

        foreach (var row in _rows.Values)
        {
            var deleting = Deleting(row);
            snapshot[row.Id] = new EmSnapshotRow(
                row.ParentId,
                row.Place,
                row.Marked,
                InGraph(row),
                deleting,
                Store.ContainsKey(row.Id),
                deleting && skipDeletes && DeletionTopStored(row)
            );
        }

        foreach (var row in _rows.Values)
        {
            var at = snapshot[row.Id];

            if (at.Deleting)
            {
                if (!at.DeletionSkipped)
                {
                    Store.Remove(row.Id);
                }
            }
            else if (at.InGraph)
            {
                Store[row.Id] = StoredForm(row);
            }
        }

        return snapshot;
    }

    /// <summary>次の保存が断られるべき行（受け入れが削除されたとみなした店に残る行で、次の保存が挿入する。無ければ null）</summary>
    public EmRow? ExpectedInsertRefusal() =>
        _rows.Values.FirstOrDefault(row =>
            row.TakenAsDeleted && InGraph(row) && !Deleting(row) && Store.ContainsKey(row.Id)
        );

    /// <summary>保存の結果を受け入れる（AcceptSaved・AcceptChanges。どちらも同じ意図）</summary>
    /// <param name="snapshot">保存した実体を組み立てた時点の判定</param>
    public void Accept(IReadOnlyDictionary<string, EmSnapshotRow> snapshot)
    {
        _editOpenBeforeAccept = _editOpen;

        if (EndsRowEdit(snapshot))
        {
            _editOpen = false;
        }

        foreach (var row in _rows.Values)
        {
            if (!snapshot.TryGetValue(row.Id, out var at))
            {
                continue;
            }

            if (!at.Deleting)
            {
                // 書いた行の変更の残りは、値の違いだけで決まる（保存の後の移動は、外部キーの違いとして残る）
                row.MovedUnsaved &= !at.InGraph;
                continue;
            }

            if (at.DeletionSkipped)
            {
                // 削除をフックが飛ばした行は受け入れの前のまま残る。単一の子は親の実体から飛ばしたかが分からず削除されたとみなされ、
                // 削除の印を取り消していれば新しい行として次の保存が挿入を試みる
                if (row.Kind == EmRowKind.Single && row.Place == EmPlace.OnScreen && !row.Marked)
                {
                    row.TakenAsDeleted = true;
                }

                // 削除されたとみなした単一の子の下で外していた行は、削除を保存した行の下と同じく追跡から外れて新しい行になる
                if (row.Place == EmPlace.Tracked && UnderDeletedSingle(row, snapshot))
                {
                    ReleaseAsNew(row);
                }

                continue;
            }

            if (at.Place == EmPlace.Tracked)
            {
                // 削除を保存した Remove の行：子孫ごと新しい行になる（戻すと挿入）。組み立ての後に印のまま戻した要素は、印の要素と同じく去る
                if (row.Place == EmPlace.Tracked)
                {
                    ReleaseAsNew(row);
                }
                else if (row.Place == EmPlace.OnScreen && row.Marked)
                {
                    row.Place = EmPlace.Departed;
                }
                else
                {
                    // 組み立ての後に印なしで戻した要素は画面に残り、子孫ごと新しい行になる
                    row.Marked = false;
                }
            }
            else if (at.Place == EmPlace.OnScreen && at.Marked)
            {
                if (row.Kind == EmRowKind.Element)
                {
                    if (row.Place == EmPlace.OnScreen)
                    {
                        // 組み立ての後に印を取り消した要素は画面に残り、子孫ごと新しい行になる。印のままの要素は、自分の削除を
                        // 保存したなら画面から去り、削除した親の下で消えたなら捨てる新しい行としてコレクションに残る（下の行も店に無い）
                        if (row.Marked && !snapshot[at.ParentId!].Deleting)
                        {
                            row.Place = EmPlace.Departed;
                        }
                    }
                    else if (at.WasStored && row.Place is EmPlace.Tracked or EmPlace.Released)
                    {
                        // 組み立ての後に外した印の保存済みの要素：削除は保存済みなので、戻すなら挿入（判定役が削除を当てた後に
                        // 外すので、店に無い行の取り外しとして Released になっている）。店に無かった新しい行は印のまま
                        ReleaseAsNew(row);
                    }
                }

                // 印の単一の子は付いたまま残る（docs：保存の後に null を代入する）
            }
            else if (row.Place == EmPlace.Tracked)
            {
                // 削除した親の子孫で、画面から外していた行：外したまま新しい行になる
                ReleaseAsNew(row);
            }
        }

        // 足して消した要素（印のある新しい行）は、画面の木にあれば受け入れで去る
        foreach (
            var row in _rows.Values.Where(row =>
                row.Kind == EmRowKind.Element
                && row.Marked
                && InGraph(row)
                && !Store.ContainsKey(row.Id)
            )
        )
        {
            row.Place = EmPlace.Departed;
        }
    }

    /// <summary>
    /// 受け入れが対象の行の編集を手放すか（保存が行を書いたか、行の削除を保存した。単一の子は、フックが飛ばした削除も保存したとみなす）
    /// </summary>
    private bool EndsRowEdit(IReadOnlyDictionary<string, EmSnapshotRow> snapshot)
    {
        if (!snapshot.TryGetValue(_layout.TargetId, out var at))
        {
            return false;
        }

        if (!at.Deleting)
        {
            return at.InGraph;
        }

        // 印の新しい行は保存に入らない（消した親の下にあれば、親と一緒に新しい行になる）
        var saved = at.WasStored || (at.ParentId is { } parentId && snapshot[parentId].Deleting);
        return saved && (!at.DeletionSkipped || Target.Kind == EmRowKind.Single);
    }

    /// <summary>行の祖先に、保存が消す意図だった単一の子があるか（受け入れはその削除を、フックが飛ばしたときも削除されたとみなす）</summary>
    private bool UnderDeletedSingle(EmRow row, IReadOnlyDictionary<string, EmSnapshotRow> snapshot)
    {
        for (var parentId = row.ParentId; parentId is not null; parentId = _rows[parentId].ParentId)
        {
            if (
                _rows[parentId].Kind == EmRowKind.Single
                && snapshot.TryGetValue(parentId, out var at)
                && at.Deleting
            )
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>画面の木に足して消した要素（印のある新しい行）があるか（どの受け入れでも去り、保存の結果を見ない）</summary>
    public bool HasDiscardedNewRow =>
        _rows.Values.Any(row =>
            row.Kind == EmRowKind.Element
            && row.Marked
            && InGraph(row)
            && !Store.ContainsKey(row.Id)
        );

    /// <summary>受け入れの後に変更が残っているべきか（画面の意図が店と違う行があるか。docs の例外：削除の印の単一の子と根は付いている間は残る）</summary>
    /// <remarks>
    /// <para>
    /// 店と違う行は、消す意図で店にある行と、グラフに入り消す意図の無い、店に無いか値の違う行。保存の間（組み立ての後）の手が残すのはこの形で、
    /// 次の保存がそれを書く。
    /// </para>
    /// <para>
    /// 受け入れが削除されたとみなした店に残る行（<see cref="EmRow.TakenAsDeleted"/>）は、店と値が同じでも次の保存が挿入する行として残る。
    /// 移した後に保存が書いていない行（<see cref="EmRow.MovedUnsaved"/>）は、元の親へ戻って店と値が同じになっても変更した行として残る
    /// （値を元の値へ打ち直しても Unchanged に戻らないのと同じ）。
    /// </para>
    /// </remarks>
    public bool Pending =>
        _rows.Values.Any(row =>
            (
                row.Kind is EmRowKind.Single or EmRowKind.Root
                && row.Place == EmPlace.OnScreen
                && row.Marked
            )
            || DiffersFromStore(row)
            || ((row.TakenAsDeleted || row.MovedUnsaved) && InGraph(row) && !Deleting(row))
        );

    /// <summary>行の画面の意図が店と違うか（消す意図で店にある・グラフに入り消す意図が無く、店に無いか値が違う。根のコレクションは店の行を持たない）</summary>
    private bool DiffersFromStore(EmRow row)
    {
        if (row.Kind == EmRowKind.List)
        {
            return false;
        }

        var stored = Store.TryGetValue(row.Id, out var value);

        if (Deleting(row))
        {
            return stored;
        }

        return InGraph(row) && (!stored || value != StoredForm(row));
    }

    /// <summary>画面の外にある戻せる行（外していた行・手放した行・受け入れで去った行）</summary>
    public EmRestore Restorable()
    {
        var target = Target;

        if (target.ParentId is { } parentId && _rows[parentId].Kind == EmRowKind.Element)
        {
            var parent = _rows[parentId];

            if (parent.Place != EmPlace.OnScreen)
            {
                return EmRestore.Parent;
            }
        }

        return target.Place != EmPlace.OnScreen ? EmRestore.Target : EmRestore.None;
    }

    /// <summary>段 4 の戻しを当てる</summary>
    /// <param name="restore">戻し</param>
    public void Restore(EmRestore restore)
    {
        switch (restore)
        {
            case EmRestore.None:
                return;
            case EmRestore.Parent:
                RestoreRow(_rows[Target.ParentId!]);
                return;
            case EmRestore.Target:
                RestoreRow(Target);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(restore), restore, null);
        }
    }

    /// <summary>比べる表の店の中身（表 → キー → 値）</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<int, string>> ComparedStore()
    {
        var result = new Dictionary<string, IReadOnlyDictionary<int, string>>(
            StringComparer.Ordinal
        );

        foreach (var table in _layout.ComparedTables)
        {
            result[table] = _rows
                .Values.Where(row => row.Table == table && Store.ContainsKey(row.Id))
                .ToDictionary(row => row.Key, row => Store[row.Id]);
        }

        return result;
    }

    /// <summary>行のキーの文字列</summary>
    private static string KeyText(EmRow row) => row.Key.ToString(CultureInfo.InvariantCulture);

    /// <summary>グラフに入るか（根か根のコレクションか、画面にあり親もグラフに入る）</summary>
    private bool InGraph(EmRow row) =>
        row.Kind is EmRowKind.Root or EmRowKind.List
        || (row.Place == EmPlace.OnScreen && InGraph(_rows[row.ParentId!]));

    /// <summary>保存が行を消す意図か（根は削除の印で消す。根のコレクションは消さない）</summary>
    private bool Deleting(EmRow row)
    {
        switch (row.Kind)
        {
            case EmRowKind.Root:
                return row.Marked;
            case EmRowKind.List:
                return false;
        }

        var parent = _rows[row.ParentId!];

        return (InGraph(row) && row.Marked)
            || (row.Place == EmPlace.Tracked && InGraph(parent))
            || (Deleting(parent) && row.Place is EmPlace.OnScreen or EmPlace.Tracked);
    }

    /// <summary>消す行を含む消す部分木の頂の行（親が消す意図でない行）が店にあるか（店に無い新しい行の削除は保存に届かず、フックが飛ばす削除が無い）</summary>
    private bool DeletionTopStored(EmRow row)
    {
        var top = row;

        while (top.ParentId is { } parentId && Deleting(_rows[parentId]))
        {
            top = _rows[top.ParentId!];
        }

        return Store.ContainsKey(top.Id);
    }

    /// <summary>画面の外の行を、削除を保存した後の新しい行にする（印も、外す前の印も残らない）</summary>
    private static void ReleaseAsNew(EmRow row)
    {
        row.Place = EmPlace.Released;
        row.Marked = false;
        row.MarkedWhenTakenOff = null;
    }

    /// <summary>行を画面から外す（保存済みなら削除の意図を残し、新しい行なら外す前の印だけを控える）</summary>
    private void TakeOffScreen(EmRow row)
    {
        if (Store.ContainsKey(row.Id))
        {
            row.MarkedBeforeRemoval = row.Marked;
            row.MarkedWhenTakenOff = null;
            row.Place = EmPlace.Tracked;
        }
        else
        {
            row.MarkedWhenTakenOff = row.Marked;
            row.Place = EmPlace.Released;
        }
    }

    /// <summary>画面の外の行を戻す（外した行は、店に無い新しい行も外す前の印へ戻り、受け入れで去った行は捨てる行のまま戻る）</summary>
    private void RestoreRow(EmRow row)
    {
        if (row.Kind == EmRowKind.Single)
        {
            if (row.Place == EmPlace.OnScreen)
            {
                return;
            }

            DetachSingle();
            row.Place = EmPlace.OnScreen;
            return;
        }

        switch (row.Place)
        {
            case EmPlace.Tracked:
                row.Marked = row.MarkedBeforeRemoval;
                row.Place = EmPlace.OnScreen;
                return;
            case EmPlace.Released:
            case EmPlace.Departed:
                row.Marked = row.MarkedWhenTakenOff ?? row.Marked;
                row.MarkedWhenTakenOff = null;
                row.Place = EmPlace.OnScreen;
                return;
            default:
                throw new InvalidOperationException(
                    $"{row.Id} は画面の外にない（{row.Place}）。コレクションにある要素の戻しは Apply が断りとして返す"
                );
        }
    }

    /// <summary>開いている行の編集を取り消す（対象の値と削除の印を、行の編集を開いた時点へ戻す）</summary>
    private void CancelOpenEdit()
    {
        Target.Value = _editValue;
        Target.Marked = _editMarked;
        _editOpen = false;
    }

    /// <summary>付いている単一の子を外す（削除しない）</summary>
    private void DetachSingle()
    {
        foreach (
            var row in _rows.Values.Where(row =>
                row.Kind == EmRowKind.Single && row.Place == EmPlace.OnScreen
            )
        )
        {
            row.Place = EmPlace.Released;
        }
    }
}

/// <summary>判定役が手に添えて製品の世界へ渡す値</summary>
/// <param name="Move">手</param>
/// <param name="Value">編集・新しい行の値、移す手の移した先の親のキー（無ければ null）</param>
/// <param name="FreshKey">置き換えの新しい行のキー（無ければ null）</param>
/// <param name="Refused">
/// 製品が断るべき手か（コレクションにある要素を同じインスタンスで戻す Add。世界の手は <see cref="InvalidOperationException"/> を投げ、
/// 何も変えない。判定役の状態も変えない）
/// </param>
internal sealed record EmStep(
    EmMove Move,
    string? Value = null,
    int? FreshKey = null,
    bool Refused = false
);
