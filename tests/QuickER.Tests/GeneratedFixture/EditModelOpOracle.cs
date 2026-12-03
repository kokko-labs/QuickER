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

    /// <summary>削除の印のまま保存と受け入れを終えて画面から去った（戻さない）</summary>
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
internal sealed record EmLayout(
    IReadOnlyList<EmSeedRow> Rows,
    string TargetId,
    string FreshTable,
    IReadOnlyList<string> ComparedTables
)
{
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

    /// <summary>親の行の Id（根は null）</summary>
    public required string? ParentId { get; init; }

    /// <summary>形</summary>
    public required EmRowKind Kind { get; init; }

    /// <summary>画面が保存したい値</summary>
    public required string Value { get; set; }

    /// <summary>画面の上の場所</summary>
    public EmPlace Place { get; set; }

    /// <summary>削除の印を付けたか</summary>
    public bool Marked { get; set; }

    /// <summary>画面から外したときの削除の印（戻すとこれに戻る）</summary>
    public bool MarkedBeforeRemoval { get; set; }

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
        };
}

/// <summary>保存の時点の行の判定（保存した実体が組み立てたときの画面の意図）</summary>
/// <param name="Place">組み立てたときの場所</param>
/// <param name="Marked">組み立てたときの削除の印</param>
/// <param name="InGraph">組み立てた実体のグラフに入ったか（画面にあり、親もグラフに入った）</param>
/// <param name="Deleting">保存が行を消す意図か</param>
/// <param name="WasStored">保存の前に店にあったか</param>
internal sealed record EmSnapshotRow(
    EmPlace Place,
    bool Marked,
    bool InGraph,
    bool Deleting,
    bool WasStored
);

/// <summary>
/// EditModel の操作の列の判定役（画面の意図のモデル）：最初の店の中身と、手の docs の意味だけから、保存の後に店にあるべき行と値を決める
/// </summary>
/// <remarks>
/// <para>
/// 手の意味（docs の EditModel の節）：編集は値を変える。MarkRemoved は削除の印。Remove・置き換えは保存済みの行なら削除の意図を残して
/// 画面から外し、新しい行なら何も残さず外す。同じインスタンスを戻すと外す前の印へ戻る。Clear は画面を空にするだけで削除しない
/// （外していた行の印も外す前へ戻る）。BeginEdit…CancelEdit は間の編集を取り消し、間の取り外しは取り外しのまま残る。単一の子の null は
/// 外すだけで削除しない。親を外すと子孫ごと削除の意図になる。
/// </para>
/// <para>
/// 保存（グラフ保存）：グラフに入った行のうち、削除の印の行と、画面から外して削除の意図が残る行と、削除する親の子孫を消す。
/// ほかのグラフの行は値を書く。グラフの外（画面の外の親の子孫・Clear で外した行）は触らない。
/// </para>
/// <para>
/// 受け入れ（docs の「After a confirmed save」）：削除を保存した Remove の行は子孫ごと新しい行になり（戻すと挿入）、削除を保存した
/// 印の要素は画面から去り、印の単一の子は付いたまま残る（null を代入するまで）。印の付いた子孫は削除した親の下でも印のまま
/// （親を戻しても挿入しない）。保存の後に加えた手は受け入れの後も残る。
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
                Store[seed.Id] = seed.Value;
            }
        }
    }

    /// <summary>店にあるべき行（行の Id → 値。根も含む）</summary>
    public Dictionary<string, string> Store { get; }

    /// <summary>対象の行</summary>
    public EmRow Target => _rows[_layout.TargetId];

    /// <summary>判定役を最初の状態で作る</summary>
    /// <param name="layout">最初の行</param>
    public static EmOracle Start(EmLayout layout) => new(layout);

    /// <summary>手の後に、画面の外にある戻せる行（受け入れの後の段 4 の戻しを決める）</summary>
    /// <param name="run">列（段 4 は見ない）</param>
    public static EmRestore RestoreAfterAccept(EmRun run)
    {
        var oracle = Start(run.Group.Layout);

        foreach (var move in run.Stage1)
        {
            oracle.Apply(move);
        }

        // 位置 F の手は失敗した保存の後・保存する組み立ての前なので、段 1 の手と同じく保存に入る
        if (run.Point == EmPoint.AfterFailedSave && run.Stage2Move != EmMove.None)
        {
            oracle.Apply(run.Stage2Move);
        }

        var snapshot = oracle.Save();

        if (run.Point == EmPoint.BeforeAccept || run.Point == EmPoint.BeforeSave)
        {
            oracle.Apply(run.Stage2Move);
        }

        oracle.Accept(snapshot);
        return oracle.Restorable();
    }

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
            case EmMove.BeginEditCancel:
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
            case EmMove.BeginDetachCancel:
                DetachSingle();
                return new EmStep(move);
            case EmMove.Remove:
            case EmMove.BeginRemoveCancel:
                if (target.Place == EmPlace.OnScreen)
                {
                    TakeOffScreen(target);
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

                    TakeOffScreen(target);
                }

                _rows[fresh.Id] = fresh;
                return new EmStep(move, Value: fresh.Value, FreshKey: key);
            }
            case EmMove.Restore:
                RestoreRow(target);
                return new EmStep(move);
            case EmMove.Clear:
                foreach (
                    var row in _rows.Values.Where(row =>
                        row.ParentId == target.ParentId
                        && row.Kind == EmRowKind.Element
                        && row.Place is EmPlace.OnScreen or EmPlace.Tracked
                    )
                )
                {
                    if (row.Place == EmPlace.Tracked)
                    {
                        row.Marked = row.MarkedBeforeRemoval;
                    }

                    row.Place = EmPlace.Released;
                }

                return new EmStep(move);
            case EmMove.RemoveParent:
            {
                var parent = _rows[target.ParentId!];

                if (parent.Place == EmPlace.OnScreen)
                {
                    TakeOffScreen(parent);
                }

                return new EmStep(move);
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(move), move, null);
        }
    }

    /// <summary>保存する（グラフ保存の意図を店へ当て、組み立てた時点の判定を返す）</summary>
    public IReadOnlyDictionary<string, EmSnapshotRow> Save()
    {
        var snapshot = new Dictionary<string, EmSnapshotRow>(StringComparer.Ordinal);

        foreach (var row in _rows.Values)
        {
            snapshot[row.Id] = new EmSnapshotRow(
                row.Place,
                row.Marked,
                InGraph(row),
                Deleting(row),
                Store.ContainsKey(row.Id)
            );
        }

        foreach (var row in _rows.Values.Where(row => row.Kind != EmRowKind.Root))
        {
            var at = snapshot[row.Id];

            if (at.Deleting)
            {
                Store.Remove(row.Id);
            }
            else if (at.InGraph)
            {
                Store[row.Id] = row.Value;
            }
        }

        return snapshot;
    }

    /// <summary>保存の結果を受け入れる（AcceptSaved・AcceptChanges。どちらも同じ意図）</summary>
    /// <param name="snapshot">保存した実体を組み立てた時点の判定</param>
    public void Accept(IReadOnlyDictionary<string, EmSnapshotRow> snapshot)
    {
        foreach (var row in _rows.Values.Where(row => row.Kind != EmRowKind.Root))
        {
            if (!snapshot.TryGetValue(row.Id, out var at) || !at.Deleting)
            {
                continue;
            }

            if (at.Place == EmPlace.Tracked)
            {
                // 削除を保存した Remove の行：子孫ごと新しい行になる（戻すと挿入）
                if (row.Place == EmPlace.Tracked)
                {
                    row.Place = EmPlace.Released;
                }

                row.Marked = false;
            }
            else if (at.Place == EmPlace.OnScreen && at.Marked)
            {
                if (row.Kind == EmRowKind.Element)
                {
                    if (row.Place == EmPlace.OnScreen)
                    {
                        row.Place = EmPlace.Departed;
                    }
                    else if (at.WasStored && row.Place is EmPlace.Tracked or EmPlace.Released)
                    {
                        // 組み立ての後に外した印の保存済みの要素：削除は保存済みなので、戻すなら挿入（判定役が削除を当てた後に
                        // 外すので、店に無い行の取り外しとして Released になっている）。店に無かった新しい行は印のまま
                        row.Place = EmPlace.Released;
                        row.Marked = false;
                    }
                }

                // 印の単一の子は付いたまま残る（docs：保存の後に null を代入する）
            }
            else if (row.Place == EmPlace.Tracked)
            {
                // 削除した親の子孫で、画面から外していた行：外したまま新しい行になる
                row.Place = EmPlace.Released;
                row.Marked = false;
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

    /// <summary>画面の木に足して消した要素（印のある新しい行）があるか（どの受け入れでも去り、保存の結果を見ない）</summary>
    public bool HasDiscardedNewRow =>
        _rows.Values.Any(row =>
            row.Kind == EmRowKind.Element
            && row.Marked
            && InGraph(row)
            && !Store.ContainsKey(row.Id)
        );

    /// <summary>受け入れの後に変更が残っているべきか（画面の意図が店と違う行があるか。docs の例外：削除の印の単一の子は付いている間は残る）</summary>
    /// <remarks>
    /// 店と違う行は、消す意図で店にある行と、グラフに入り消す意図の無い、店に無いか値の違う行。保存の間（組み立ての後）の手が残すのはこの形で、
    /// 次の保存がそれを書く。
    /// </remarks>
    public bool Pending =>
        _rows.Values.Any(row =>
            (row.Kind == EmRowKind.Single && row.Place == EmPlace.OnScreen && row.Marked)
            || (row.Kind != EmRowKind.Root && DiffersFromStore(row))
        );

    /// <summary>行の画面の意図が店と違うか（消す意図で店にある・グラフに入り消す意図が無く、店に無いか値が違う）</summary>
    private bool DiffersFromStore(EmRow row)
    {
        var stored = Store.TryGetValue(row.Id, out var value);

        if (Deleting(row))
        {
            return stored;
        }

        return InGraph(row) && (!stored || value != row.Value);
    }

    /// <summary>画面の外にある戻せる行</summary>
    public EmRestore Restorable()
    {
        var target = Target;

        if (target.ParentId is { } parentId && _rows[parentId].Kind == EmRowKind.Element)
        {
            var parent = _rows[parentId];

            if (parent.Place is EmPlace.Tracked or EmPlace.Released)
            {
                return EmRestore.Parent;
            }
        }

        return target.Place is EmPlace.Tracked or EmPlace.Released
            ? EmRestore.Target
            : EmRestore.None;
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

    /// <summary>グラフに入るか（根か、画面にあり親もグラフに入る）</summary>
    private bool InGraph(EmRow row) =>
        row.Kind == EmRowKind.Root
        || (row.Place == EmPlace.OnScreen && InGraph(_rows[row.ParentId!]));

    /// <summary>保存が行を消す意図か</summary>
    private bool Deleting(EmRow row)
    {
        if (row.Kind == EmRowKind.Root)
        {
            return false;
        }

        var parent = _rows[row.ParentId!];

        return (InGraph(row) && row.Marked)
            || (row.Place == EmPlace.Tracked && InGraph(parent))
            || (Deleting(parent) && row.Place is EmPlace.OnScreen or EmPlace.Tracked);
    }

    /// <summary>行を画面から外す（保存済みなら削除の意図を残し、新しい行なら何も残さない）</summary>
    private void TakeOffScreen(EmRow row)
    {
        if (Store.ContainsKey(row.Id))
        {
            row.MarkedBeforeRemoval = row.Marked;
            row.Place = EmPlace.Tracked;
        }
        else
        {
            row.Place = EmPlace.Released;
        }
    }

    /// <summary>画面の外の行を戻す（外していた行は外す前の印へ戻る）</summary>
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
                row.Place = EmPlace.OnScreen;
                return;
            default:
                throw new InvalidOperationException(
                    $"{row.Id} は画面の外にない（{row.Place}）。コレクションにある行を戻す手は作らない形の宣言 restore-while-in-collection"
                );
        }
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
/// <param name="Value">編集・新しい行の値（無ければ null）</param>
/// <param name="FreshKey">置き換えの新しい行のキー（無ければ null）</param>
internal sealed record EmStep(EmMove Move, string? Value = null, int? FreshKey = null);
