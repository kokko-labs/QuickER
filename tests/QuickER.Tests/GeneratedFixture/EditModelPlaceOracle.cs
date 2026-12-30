using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>店の行 1 つ（外部キーと値）</summary>
/// <param name="Parent">外部キーが指す親の行の Id（根は null）</param>
/// <param name="Value">比べる列の値</param>
internal sealed record PlStored(string? Parent, string Value);

/// <summary>
/// EditModel の居場所の列の判定役：どの一覧に行があり、利用者がどれを消したかという、画面の意図だけのモデル
/// </summary>
/// <remarks>
/// <para>
/// 製品の状態（<c>Owner</c>・<c>ParentModel</c>・<c>RowState</c>・<c>RemovedItems</c>）は読まない。店の中身は、手の並びと次の決まり
/// だけから決める。
/// </para>
/// <para>
/// 親のある一覧から外した行と、どこにも居なくなった行は、削除の予定（<c>Removed</c>）になる。親の無い一覧から外した行が、ほかにも居る
/// ときは、外した一覧が「自分を保存したら消す行」として覚えるだけで、行は変わらない。後から親の下へ入った行を、先に見せていた一覧から
/// 外しても何も残らない。一覧へ戻すか、外した一覧を片づけると、その一覧の分だけが消える。
/// </para>
/// <para>
/// 行の側の口は、親のある一覧に働く。無ければ、まだ居る一覧のうち最後に入れたものに働く。親のある行の状態は、親の一覧だけが変える。
/// 状態を変える一覧へ、最後に外した一覧として戻した行は、保存していない新しい行も含めて、外す直前の状態に戻る。
/// </para>
/// <para>
/// 親を消すと、その下の行も一緒に消える（親が保存していない新しい行でも同じ）。削除した親の下へ後から移した行も、親を戻さずに保存すれば
/// 一緒に消える。画面に出ている行は保存の後に店にあり、
/// 消した行は店に無く、どちらでもない行（手放した行・保存に入らない一覧の行）は店のまま変わらない。
/// </para>
/// </remarks>
internal sealed class PlOracle
{
    private readonly Dictionary<string, Row> _rows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Held> _lists = new(StringComparer.Ordinal);
    private readonly string _root;
    private int _sequence;
    private int _edits;
    private Plan? _saved;
    private string? _savedList;
    private string? _savedRow;

    /// <summary>最初の行から始める</summary>
    /// <param name="world">世界の種類</param>
    /// <param name="root">保存する根</param>
    public PlOracle(PlWorldKind world, string root)
    {
        _root = root;
        _lists[PlIds.Roots] = new Held(null);

        foreach (var seed in PlSeeds.Of(world))
        {
            AddRow(seed.Id, seed.Parent);
            Put(
                seed.Parent is null
                    ? PlIds.Roots
                    : PlIds.ChildList(PlIds.TableOf(seed.Id), seed.Parent),
                seed.Id
            );
            Store[seed.Id] = new PlStored(seed.Parent, SeedValue(seed.Id));
        }
    }

    /// <summary>店の中身（保存の手が書き換える）</summary>
    public Dictionary<string, PlStored> Store { get; } = new(StringComparer.Ordinal);

    /// <summary>外部キーの直し忘れかキーの打ち替えで断られるはずの行（<see cref="WouldRefuse"/> が偽なら null）</summary>
    public string? RefusedRow => PlanSave().Refused;

    /// <summary>いま保存すると、外部キーの直し忘れかキーの打ち替えで断られるはずか</summary>
    public bool WouldRefuse => RefusedRow is not null;

    /// <summary>
    /// 受け入れた後に「変更なし」になるのが仕様の行（削除した根へ <c>AcceptChanges</c> を呼んだときの、その根だけ）
    /// </summary>
    public string? AcceptedDeletedRoot { get; private set; }

    /// <summary>最初の行の値</summary>
    public static string SeedValue(string row) =>
        "s" + PlIds.KeyOf(row).ToString(CultureInfo.InvariantCulture);

    /// <summary>一覧が行を持つか</summary>
    public bool Holds(string list, string row) =>
        _lists.TryGetValue(list, out var held) && held.Items.Contains(row);

    /// <summary>一覧に、読み直す前の古いインスタンスが残っているか（画面には見えるが、キーで見分ける判定役は行に数えない）</summary>
    public bool HasOldRows(string list) => _lists[list].HasOldRows;

    /// <summary>一覧の行（入っている順）</summary>
    public IReadOnlyList<string> ItemsOf(string list) => [.. _lists[list].Items];

    /// <summary>行がどれかの一覧にあるか</summary>
    public bool IsHeld(string row) => _lists.Values.Any(held => held.Items.Contains(row));

    /// <summary>一覧が削除の対象として持つはずの行（<c>RemovedItems</c>。並びは Id の順）</summary>
    public IReadOnlyList<string> TrackedBy(string list) =>
        [
            .. _rows
                .Where(row => row.Value.Trackers.Contains(list))
                .Select(row => row.Key)
                .Order(StringComparer.Ordinal),
        ];

    /// <summary>一覧に、その一覧を保存すると書くか消す行があるはずか</summary>
    public bool ListHasChanges(string list) =>
        TrackedBy(list).Count > 0
        || _lists[list].Items.Any(row => _rows[row].IsDeleted || !Store.ContainsKey(row));

    /// <summary>行が <c>Removed</c> でよいか（利用者が印を付けたか、削除の予定か、削除を保存した後か、上の行の削除が済んだと利用者が言った後）</summary>
    public bool MayBeRemoved(string row)
    {
        if (_rows[row].IsDeleted || _rows[row].Dead)
        {
            return true;
        }

        for (var at = ParentOnScreen(row); at is not null; at = ParentOnScreen(at))
        {
            if (_rows[at].SaidDeleted && !IsHeld(at))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>上の行と一緒に消え、その行がまだ戻っていない行（どの一覧に見えていても <c>Removed</c> のはず。並びは Id の順）</summary>
    public IReadOnlyList<string> LostRows() =>
        [
            .. _rows
                .Where(row => row.Value.Lost)
                .Select(row => row.Key)
                .Order(StringComparer.Ordinal),
        ];

    /// <summary>何も書き換えておらず、店での親の下に居る行（並びは Id の順）</summary>
    /// <remarks>
    /// 書き換えて元へ戻した行と、状態を言い切った行と、店での親が画面から分からない行は数えない。
    /// </remarks>
    public IReadOnlyList<string> UntouchedRowsAtHome() =>
        [
            .. _rows
                .Where(row =>
                    row.Value is { Touched: false, SaidState: false, LoadedAlone: false }
                    && IsHeld(row.Key)
                    && Store.TryGetValue(row.Key, out var stored)
                    && stored.Parent == ParentOnScreen(row.Key)
                )
                .Select(row => row.Key)
                .Order(StringComparer.Ordinal),
        ];

    /// <summary>受け入れた削除で、上の行と一緒に消えた行を覚える（利用者がどちらかの行の状態を言い切っていれば、何も言わない）</summary>
    /// <param name="erased">この受け入れで初めて片づいた、店から消えた行</param>
    private void LoseRowsBelow(IReadOnlyList<string> erased)
    {
        foreach (var id in erased)
        {
            _rows[id].Lost =
                !_rows[id].SaidState
                && ParentOnScreen(id) is { } above
                && _rows[above] is { Dead: true, SaidState: false }
                && !Store.ContainsKey(above);
        }
    }

    /// <summary>上の行が戻ったか、上の行から離れた行は、もう一緒に消えた行ではない（その後に上の行がまた外れても、次に消えるまで戻らない）</summary>
    private void ReviveLostRows()
    {
        // 戻った行の下に、また戻る行が居る
        while (
            _rows.FirstOrDefault(row => row.Value.Lost && IsBackAbove(row.Key)) is { Key: { } id }
        )
        {
            _rows[id].Lost = false;
        }
    }

    /// <summary>上の行が、次の保存で挿入される所にあるか（1 つだけ保存した根は一覧に居ないので、その場に残ったまま戻らない）</summary>
    private bool IsBackAbove(string row) =>
        ParentOnScreen(row) is not { } above
        || (IsHeld(above) && _rows[above] is { Gone: false, IsDeleted: false, Lost: false });

    /// <summary>利用者が、行の状態を言い切った（下の行は、一緒に消えた行ではなくなる）</summary>
    private void SayState(string row)
    {
        _rows[row].SaidState = true;

        foreach (var id in _rows.Keys.Where(id => id == row || IsOnScreenBelow(id, row)))
        {
            _rows[id].Lost = false;
        }
    }

    /// <summary>いま保存した後に店にあるはずの行</summary>
    public IReadOnlyDictionary<string, PlStored> Expected()
    {
        var expected = new Dictionary<string, PlStored>(Store, StringComparer.Ordinal);
        PlanSave().ApplyTo(expected);
        return expected;
    }

    /// <summary>手を当てる</summary>
    /// <param name="step">手</param>
    public void Apply(PlStep step)
    {
        ApplyStep(step);
        ReviveLostRows();
    }

    private void ApplyStep(PlStep step)
    {
        switch (step.Op)
        {
            case PlOp.NewList:
                _lists[step.List!] = new Held(null);
                return;
            case PlOp.NewListOf:
                _lists[step.List!] = new Held(null);
                PutAll(step);
                return;
            case PlOp.LoadList:
                // 読み直した行は新しいインスタンスで、前の一覧にあった行とは別になる（画面の行はどれもキーで見分ける）
                foreach (var held in _lists.Values)
                {
                    held.HasOldRows |= held.Items.RemoveAll(step.Rows!.Contains) > 0;
                }

                _lists[step.List!] = new Held(null);
                PutAll(step);

                foreach (var row in step.Rows!)
                {
                    _rows[row].LoadedAlone = true;
                }

                return;
            case PlOp.NewRow:
                AddRow(step.Row!, step.Parent);
                return;
            case PlOp.NewRowWithoutKey:
                // 主キーが空のままの行は、消す列だけが作る（保存に出れば書けない）
                AddRow(step.Row!, step.Parent);
                return;
            case PlOp.Add:
                Put(step.List!, step.Row!);
                return;
            case PlOp.AddRange:
            case PlOp.InsertRange:
                PutAll(step);
                return;
            case PlOp.SetItem:
                if (!Holds(step.List!, step.Other!))
                {
                    return;
                }

                TakeOut(step.List!, step.Other!);
                Put(step.List!, step.Row!);
                return;
            case PlOp.Remove:
                TakeOut(step.List!, step.Row!);
                return;
            case PlOp.RemoveRange:
                foreach (var row in step.Rows!)
                {
                    TakeOut(step.List!, row);
                }

                return;
            case PlOp.RemoveAll:
                foreach (var row in ItemsOf(step.List!))
                {
                    TakeOut(step.List!, row);
                }

                return;
            case PlOp.Clear:
                LoseHome(step.List!);
                ClearList(step.List!);
                return;
            case PlOp.AcceptRemoved:
                // 保存していないので店は変わっていない。この一覧の分だけが消え、行の状態は変わらない
                foreach (var row in TrackedBy(step.List!))
                {
                    Drop(step.List!, row);
                    _rows[row].SaidDeleted = true;

                    if (_rows[row].LastOutOf == step.List)
                    {
                        _rows[row].LastOutOf = null;
                    }

                    if (_rows[row].Trackers.Count == 0 && _rows[row].Planned)
                    {
                        (_rows[row].Planned, _rows[row].Marked) = (false, IsHeld(row));
                    }
                }

                return;
            case PlOp.AssignList:
                DetachChildren(step.Parent!, PlIds.TableOf(_lists[step.List!].Items[0]));
                Attach(step.List!, step.Parent!);
                return;
            case PlOp.AssignEmptyList:
                LoseHome(PlIds.ChildList(step.List![0], step.Parent!));
                DetachChildren(step.Parent!, step.List![0]);
                _lists[step.List] = new Held(step.Parent);
                return;
            case PlOp.AssignSingle:
                // いまの子を入れ直しても何も起きない
                if (Holds(step.List!, step.Row!))
                {
                    return;
                }

                // 前の子は手放されるだけで、削除の予定にはならない
                ClearList(step.List!);
                Put(step.List!, step.Row!);
                return;
            case PlOp.ClearSingle:
                ClearList(step.List!);
                return;
            case PlOp.RemoveFromParent:
                if (OwnHandsListOf(step.Row!) is { } hands && !IsSingleSlot(hands))
                {
                    // 行そのものを消す口なので、ほかの一覧に残っていても削除の予定になる
                    TakeOut(hands, step.Row!, deletes: true);
                }

                return;
            case PlOp.MarkRemoved:
                MarkDeleted(_rows[step.Row!]);
                return;
            case PlOp.MarkUnchanged:
            case PlOp.AssignUnchanged:
            case PlOp.AssignUpdated:
                // 一覧が消すのを待つ行の状態は、戻すか片づけるまで動かない。一覧に置いたまま印だけが付いた行は、どの口でも印が消える
                // （RowState = Updated も同じ。Mark の口と対になるのは、ほかの 3 つの状態だけ）
                if (!AwaitsRemoval(step.Row!))
                {
                    SayState(step.Row!);
                    Unmark(_rows[step.Row!]);
                }

                // 外してある行への Updated の代入は、行を変えたとだけ伝える（戻した行は、次の保存が書く）
                _rows[step.Row!].Touched |= step.Op == PlOp.AssignUpdated;
                return;
            case PlOp.MarkAdded:
            case PlOp.AssignAdded:
                if (!AwaitsRemoval(step.Row!))
                {
                    SayState(step.Row!);
                    Unmark(_rows[step.Row!]);
                    _rows[step.Row!].Gone = false;
                    // 保存が消した後・受け入れの前なら、受け入れがこの言い分を残す
                    _rows[step.Row!].SaidNew = _saved?.Erased.Contains(step.Row!) == true;
                }

                return;
            case PlOp.BeginEdit:
                _rows[step.Row!].Editing ??= new Edited(_rows[step.Row!]);
                return;
            case PlOp.CancelEdit:
                if (_rows[step.Row!] is { Editing: { } before } canceled)
                {
                    // 戻るのは、入力した値と、行の側の口が変えたもの（印と、店に無いと言い切ったか）だけ。どの一覧に居るか・どの一覧が消すのを待つかは、取り消しでは変わらない
                    (canceled.Value, canceled.ForeignKey) = (before.Value, before.ForeignKey);
                    canceled.KeyEdited = before.KeyEdited;
                    (canceled.Marked, canceled.Gone, canceled.SaidNew) = (
                        before.Marked,
                        before.Gone,
                        before.SaidNew
                    );
                    canceled.Editing = null;
                }

                return;
            case PlOp.SetForeignKey:
                _rows[step.Row!].ForeignKey = step.Parent;
                _rows[step.Row!].Touched = true;
                return;
            case PlOp.Edit:
                _edits++;
                _rows[step.Row!].Value = EditedValue(_edits);
                _rows[step.Row!].Touched = true;
                return;
            case PlOp.EditKey:
                _rows[step.Row!].KeyEdited = true;
                _rows[step.Row!].Touched = true;
                return;
            case PlOp.Save:
                (_savedList, _savedRow) = (null, null);
                _saved = PlanSave();
                _saved.ApplyTo(Store);
                return;
            case PlOp.SaveList:
                (_savedList, _savedRow) = (step.List, null);
                _saved = new Plan { OfList = true };
                VisitList(step.List!, deleting: false, _saved);
                TakeOver(_saved);
                _saved.ApplyTo(Store);
                return;
            case PlOp.SaveRow:
                (_savedList, _savedRow) = (null, step.Row);
                _saved = new Plan();
                Visit(step.Row!, null, deleting: false, _saved);
                TakeOver(_saved);
                _saved.ApplyTo(Store);
                return;
            case PlOp.AcceptList:
                Accept(PlOp.AcceptSaved);
                return;
            case PlOp.AcceptSaved:
            case PlOp.AcceptChanges:
            case PlOp.AcceptChangesOnly:
                Accept(step.Op);
                return;
            case PlOp.AcceptRowChanges:
            case PlOp.AcceptRowChangesOnly:
                // 保存が消した行を一覧がまだ待っていれば、行の保存を受け入れたのと同じになる
                if (AwaitsRemoval(step.Row!) && _saved?.Erased.Contains(step.Row!) == true)
                {
                    Accept(PlOp.AcceptSaved);
                }
                else
                {
                    // 一覧が消すのを待つ行のほかは、保存していない削除の印も消える
                    if (!AwaitsRemoval(step.Row!))
                    {
                        SayState(step.Row!);
                        Unmark(_rows[step.Row!]);
                    }

                    AcceptGone(step.Row!);
                }

                return;
            case PlOp.AcceptSavedRow:
                // 根から保存した後に、書いた行だけを先に受け入れても、画面の意図は変わらない
                if (_savedRow == step.Row)
                {
                    Accept(PlOp.AcceptSaved);
                }

                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(step), step.Op, null);
        }
    }

    /// <summary>編集の手が書く値（<paramref name="number"/> 回目）</summary>
    public static string EditedValue(int number) =>
        "e" + number.ToString(CultureInfo.InvariantCulture);

    /// <summary>キーを打ち替える手が書くキー（どの行のキーとも重ならない）</summary>
    /// <param name="row">行の Id（打ち替えた後も変わらない）</param>
    public static int EditedKey(string row) => PlIds.KeyOf(row) + 70000;

    /// <summary>単一の子の行か</summary>
    private static bool IsSingle(string row) => PlIds.TableOf(row) == 'p';

    /// <summary>単一の子の置き場所か（一覧ではないので、行の側の口が働かない）</summary>
    private bool IsSingleSlot(string list) => _lists[list].Parent is not null && list[0] == 'p';

    /// <summary>行を足す（子の一覧の置き場所も作る）</summary>
    private void AddRow(string id, string? foreignKey)
    {
        _rows[id] = new Row(foreignKey) { Value = SeedValue(id) };
        var children = PlIds.TableOf(id) switch
        {
            'c' => "op",
            'o' => "l",
            'n' => "n",
            _ => "",
        };

        foreach (var table in children)
        {
            _lists[PlIds.ChildList(table, id)] = new Held(id);
        }
    }

    /// <summary>並びの行を順に入れる</summary>
    private void PutAll(PlStep step)
    {
        foreach (var row in step.Rows!)
        {
            Put(step.List!, row);
        }
    }

    /// <summary>行が居る、親のある一覧（複数なら後から入れたもの。無ければ null）</summary>
    private string? PlaceOf(string row)
    {
        var parented = _lists
            .Where(list => list.Value.Parent is not null && list.Value.Items.Contains(row))
            .ToList();
        return parented.Count > 0 ? parented.MaxBy(list => list.Value.Entered[row]).Key : null;
    }

    /// <summary>行の側の口（<c>RemoveFromParent</c>・並べ替え）が働く一覧：親のある一覧があればそれ、無ければ最後に入れた一覧</summary>
    private string? OwnHandsListOf(string row) =>
        PlaceOf(row)
        ?? (
            _lists
                .Where(list => list.Value.Items.Contains(row))
                .OrderByDescending(list => list.Value.Entered[row])
                .Select(list => list.Key)
                .FirstOrDefault()
        );

    /// <summary>行が、ある一覧のほかの一覧にもあるか</summary>
    public bool IsHeldBesides(string list, string row) =>
        _lists.Any(held => held.Key != list && held.Value.Items.Contains(row));

    /// <summary>行を一覧へ入れる（親の下へ入れるか、外した一覧へ戻すと、削除の予定が消える）</summary>
    private void Put(string list, string row)
    {
        var held = _lists[list];

        if (held.Items.Contains(row))
        {
            return;
        }

        held.Items.Add(row);
        held.Entered[row] = ++_sequence;

        var intent = _rows[row];
        var back = intent.LastOutOf == list;

        if (held.Parent is not null)
        {
            PlaceBelow(row);
            intent.Marked = back ? intent.BeforeLastOut.Marked : intent.Marked;
            intent.LastOutOf = null;
            return;
        }

        if (back)
        {
            Drop(list, row);
            // 外している間に付けた削除の印は、ここで消える。修正の区切り「row-state-answers」では、ほかの一覧も見せている行
            // （root × remove-shown × mark-removed・edit-mark-removed・mark-removed-edit × same）の印が残るように変わる
            Restore(intent);
            intent.LastOutOf = null;
        }
        else if (
            intent.PlannedBy == list
            || intent.Trackers.Contains(list)
            || intent.Trackers.Count == 0
        )
        {
            // 覚えている一覧の無い予定は、まだ保存していない新しい行の分だけ。どの一覧へ入れても消える
            Release(list, row);
        }
    }

    /// <summary>最後に外した一覧へ戻った行を、外す直前の状態へ戻す</summary>
    /// <remarks>
    /// 外す前からあった削除の予定は、予定にした一覧がまだ覚えている間だけ続く。片づけられていれば、予定になる前の印へ戻る。
    /// </remarks>
    private static void Restore(Row intent)
    {
        var before = intent.BeforeLastOut;

        if (before.Planned && intent.Planned && intent.PlannedBy == before.PlannedBy)
        {
            intent.Marked = before.Marked;
            return;
        }

        (intent.Planned, intent.PlannedBy) = (false, null);
        intent.Marked = before.Planned ? before.MarkedBeforeRemoval : before.Marked;
    }

    /// <summary>行が親の下へ入った（待っていた削除は全部消え、先に見せていた一覧は行の居場所でなくなる）</summary>
    private void PlaceBelow(string row)
    {
        _rows[row].PlacedAt = ++_sequence;
        _rows[row].Trackers.Clear();
        _rows[row].DeletedBy.Clear();
        SettlePlan(row);
    }

    /// <summary>行を一覧から外す</summary>
    /// <param name="list">一覧</param>
    /// <param name="row">行</param>
    /// <param name="deletes">ほかの一覧に残っていても削除の予定にするか</param>
    private void TakeOut(string list, string row, bool deletes = false)
    {
        var held = _lists[list];
        var place = PlaceOf(row);

        if (!held.Items.Contains(row))
        {
            return;
        }

        // 後から別の親の下へ入った行は、移っただけ
        var moved =
            place is not null
            && place != list
            && (held.Parent is not null || _rows[row].PlacedAt > held.Entered[row]);
        held.Items.Remove(row);
        // 外すと、その行の編集は終わる（取り消しは後から届いても何も戻さない）
        _rows[row].Editing = null;

        if (moved)
        {
            return;
        }

        NoteOut(list, row, hadParent: place is not null);

        // 一度も保存に出していない新しい行は、消す相手の行が店に無い。ほかの一覧がまだ持っていれば、外しても何も残らず、
        // その一覧を保存すれば書かれる。保存が消したことは、受け入れるまで画面に届かないので、店に行がある間と同じに扱う
        var stored =
            Store.ContainsKey(row)
            || _saved?.Written.ContainsKey(row) == true
            || (!_rows[row].Dead && _saved?.Erased.Contains(row) == true);

        if (stored && !_rows[row].Trackers.Contains(list))
        {
            _rows[row].Trackers.Add(list);
        }

        if (stored && deletes)
        {
            _rows[row].DeletedBy.Add(list);
        }

        if (!IsHeld(row) || (stored && (deletes || held.Parent is not null)))
        {
            PlanRemoval(list, row);
        }
    }

    /// <summary>行の状態を変える一覧から外したことを、外す直前の状態と一緒に控える</summary>
    /// <remarks>
    /// 親のある行（親の一覧に居たか、最後に外した一覧に親がある行）の状態は、親の一覧だけが変える。親の無い一覧から外しても控えない。
    /// </remarks>
    private void NoteOut(string list, string row, bool hadParent)
    {
        var intent = _rows[row];
        hadParent |= intent.LastOutOf is { } lastOut && _lists[lastOut].Parent is not null;

        if (_lists[list].Parent is not null || !hadParent)
        {
            intent.LastOutOf = list;
            intent.BeforeLastOut = (
                intent.Marked,
                intent.MarkedBeforeRemoval,
                intent.Planned,
                intent.PlannedBy
            );
        }
    }

    /// <summary>行に削除の印を付ける</summary>
    /// <remarks>
    /// どこにも居ない新しい行には取り消す削除が無いので、外した一覧とは別の一覧へ入れても、外している間の印は残る。外した一覧へ
    /// 戻したときに消えるのは、保存済みの行と同じ（<see cref="Restore"/>）。
    /// </remarks>
    private static void MarkDeleted(Row intent)
    {
        (intent.Marked, intent.SaidNew) = (true, false);
        intent.MarkedBeforeRemoval |= intent.Planned && intent.Trackers.Count == 0;
    }

    /// <summary>行の削除の印を外す（どこにも居ない新しい行では、別の一覧へ入れたときに戻す印も外す）</summary>
    private static void Unmark(Row intent)
    {
        intent.Marked = false;
        intent.MarkedBeforeRemoval &= !(intent.Planned && intent.Trackers.Count == 0);
    }

    /// <summary>行を削除の予定にする（外す前の印を控える）</summary>
    private void PlanRemoval(string list, string row)
    {
        if (!_rows[row].Planned)
        {
            _rows[row].MarkedBeforeRemoval = _rows[row].Marked;
            _rows[row].Planned = true;
            _rows[row].PlannedBy = list;
        }
    }

    /// <summary>一覧が、外した行を手放す（戻したか、一覧を片づけた）</summary>
    private void Release(string list, string row)
    {
        Drop(list, row);
        SettlePlan(row);
    }

    /// <summary>一覧が覚えていた分だけを消す（予定にした一覧なら、予定はほかの覚えている一覧が引き継ぐ）</summary>
    private void Drop(string list, string row)
    {
        var intent = _rows[row];
        intent.Trackers.Remove(list);
        intent.DeletedBy.Remove(list);

        if (intent.PlannedBy == list)
        {
            intent.PlannedBy = intent.Trackers.FirstOrDefault();
        }
    }

    /// <summary>削除の予定を続ける一覧が無くなった行を、外す前の印へ戻す</summary>
    /// <remarks>
    /// 続けるのは、親のある一覧の分と、行の側の口で消した分と、行がどこにも居ない間の分。ほかに居る行の、親の無い一覧の分は、
    /// 覚えているだけに戻る。
    /// </remarks>
    private void SettlePlan(string row)
    {
        var intent = _rows[row];

        if (
            intent.Planned
            && (
                intent.Trackers.Count == 0
                || (
                    IsHeld(row)
                    && intent.DeletedBy.Count == 0
                    && intent.Trackers.All(tracker => _lists[tracker].Parent is null)
                )
            )
        )
        {
            (intent.Planned, intent.PlannedBy) = (false, null);
            intent.Marked = intent.MarkedBeforeRemoval;
        }
    }

    /// <summary>一覧を空にする（中の行は手放し、この一覧が持つ削除の予定は消える）</summary>
    private void ClearList(string list)
    {
        var cleared = ItemsOf(list);

        foreach (var row in cleared)
        {
            _rows[row].Editing = null;
        }

        _lists[list].Items.Clear();
        _lists[list].Entered.Clear();

        foreach (var intent in _rows.Values.Where(intent => intent.LastOutOf == list))
        {
            intent.LastOutOf = null;
        }

        // 覚えていた一覧があるまま、どこにも居なくなった行は、削除の予定になる
        foreach (var row in cleared.Where(row => !IsHeld(row) && _rows[row].Trackers.Count > 0))
        {
            PlanRemoval(_rows[row].Trackers[0], row);
        }

        foreach (
            var (row, _) in _rows
                .Where(row => row.Value.PlannedBy == list || row.Value.Trackers.Contains(list))
                .ToList()
        )
        {
            Release(list, row);
        }
    }

    /// <summary>親の今の子の一覧を親から離す（別の親へ渡した後なら何もしない）</summary>
    private void DetachChildren(string parent, char table)
    {
        foreach (
            var list in _lists.Where(list =>
                list.Value.Parent == parent && list.Value.Table(list.Key) == table
            )
        )
        {
            list.Value.Parent = null;
        }
    }

    /// <summary>一覧をまるごと親の下へ入れる（中の行は、いま入れたのと同じになる）</summary>
    private void Attach(string list, string parent)
    {
        var held = _lists[list];
        held.Parent = parent;

        foreach (var row in held.Items)
        {
            held.Entered[row] = ++_sequence;
            PlaceBelow(row);
        }

        foreach (var row in TrackedBy(list))
        {
            PlanRemoval(list, row);
        }
    }

    /// <summary>保存を受け入れる</summary>
    private void Accept(PlOp entrance)
    {
        var saved = _saved ?? throw new InvalidOperationException("受け入れは保存の後にだけ置ける");

        foreach (var id in saved.Written.Keys)
        {
            (_rows[id].Editing, _rows[id].HomeLost) = (null, false);
            // 親の下で書けば、次からは店での親が分かる
            _rows[id].LoadedAlone &= ParentOnScreen(id) is null;
        }

        var lost = new List<string>();

        foreach (var id in saved.Deleted)
        {
            var row = _rows[id];
            var settledBefore = row.Dead;
            row.Dead = true;
            // 受け入れが、言い切った状態を本当の結果で上書きする（保存の後・受け入れの前に新しい行だと言い切った行だけは、言い分が残る）
            row.SaidState = row.SaidNew;

            var takenOut = row.Planned || row.Trackers.Count > 0;
            var held = IsHeld(id);
            var erased = saved.Erased.Contains(id);

            // 捨てる新しい行は保存に入っていない。受け入れより先に、保存した画面から外してあれば、受け入れは触らず、行の編集も続く
            if (
                erased
                || id == _root
                || IsSingle(id)
                || _lists.Values.Any(list =>
                    list.Items.Contains(id) && LeavesOnAccept(id, list, saved)
                )
            )
            {
                row.Editing = null;
            }

            if (erased)
            {
                // 消えた行は店に無い。もう一度入れれば、下の行ごと新しい行として保存される
                row.LastOutOf = null;
                row.Trackers.Clear();
                row.DeletedBy.Clear();
                SettlePlan(id);
            }

            if (row.Marked || takenOut)
            {
                // 消えた行は、保存した一覧と、その下の一覧を出る（保存していない見せる一覧には残る）。印で消した行は、MarkAdded を
                // 付けるまで保存されない
                foreach (var list in _lists.Values.Where(list => list.Items.Contains(id)))
                {
                    if (LeavesOnAccept(id, list, saved))
                    {
                        list.Items.Remove(id);
                        list.Entered.Remove(id);
                    }
                }
            }

            if (erased && takenOut)
            {
                // 外して消した行は、外す前の印に依らず新しい行へ戻る。どれかの一覧に見えたまま消えた行だけは、MarkAdded を付けるまで保存されない
                // （受け入れより先に付けてあれば、もう付いている）
                (row.Marked, row.Gone) = (false, held && !row.SaidNew);
            }
            else if (erased && !row.Marked && !settledBefore)
            {
                // 保存の後に画面へ戻した行は、受け入れより先に行自身の AcceptChanges を呼んでいても、新しい行になる
                row.Gone = false;
            }

            row.SaidNew = false;

            if (erased && !settledBefore)
            {
                lost.Add(id);
            }
        }

        // AcceptChanges は保存を見ないので、一緒に消えた行のことを言わない
        if (entrance == PlOp.AcceptSaved)
        {
            LoseRowsBelow(lost);
        }

        if (
            entrance != PlOp.AcceptSaved
            && _root != PlIds.Roots
            && saved.Deleted.Contains(_root)
            && _rows[_root].Marked
        )
        {
            AcceptGone(_root);
            AcceptedDeletedRoot = _root;
        }
    }

    /// <summary>消えた行が、受け入れで一覧を出るか（保存した一覧と、保存した行の下の一覧だけ。単一の子と、1 つだけ保存した根は、その場に残る）</summary>
    private bool LeavesOnAccept(string row, Held held, Plan saved)
    {
        if (_savedRow is { } alone)
        {
            // 1 つだけ保存した行は、どの一覧にも見えたまま残る（保存していない一覧から出す理由が無い）
            return row != alone
                && !IsSingle(row)
                && held.Parent is { } above
                && saved.Visited.Contains(above);
        }

        if (_savedList is { } list)
        {
            return ReferenceEquals(held, _lists[list])
                || (!IsSingle(row) && held.Parent is { } parent && saved.Visited.Contains(parent));
        }

        return row != _root
            && !IsSingle(row)
            && (held.Parent is not null || ReferenceEquals(held, _lists[PlIds.Roots]));
    }

    /// <summary>店に行の無い行を <c>AcceptChanges</c> で受け入れる（MarkAdded を付けるまで、画面にあっても保存に入らない）</summary>
    private void AcceptGone(string row)
    {
        if (!Store.ContainsKey(row))
        {
            _rows[row].Marked = false;
            _rows[row].Gone = true;
        }
    }

    /// <summary>いまの画面を保存したときに、消す行・書く行・断る行</summary>
    private Plan PlanSave()
    {
        var plan = new Plan();

        if (_root != PlIds.Roots)
        {
            Visit(_root, null, deleting: false, plan);
        }
        else
        {
            VisitList(PlIds.Roots, deleting: false, plan);
        }

        // 削除を保存して画面を出た親の下へ後から移した行も、親を戻さない限り一緒に消える
        foreach (
            var list in _lists
                .Where(list => list.Value.Parent is { } parent && _rows[parent].Dead)
                .ToList()
        )
        {
            if (!plan.Visited.Contains(list.Value.Parent!))
            {
                VisitList(list.Key, deleting: true, plan);
            }
        }

        // 消した新しい親が、この保存の外にあっても、下の保存済みの行は、移す前の親を含むこの保存が消す
        foreach (
            var id in _rows
                .Keys.Where(id => Store.ContainsKey(id) && !plan.Visited.Contains(id))
                .Where(id => ParentOnScreen(id) is { } parent && IsDiscarded(parent))
        )
        {
            plan.Orphans.Enqueue(id);
        }

        TakeOver(plan);
        return plan;
    }

    /// <summary>画面での親（どの親の下にも居なければ null）</summary>
    private string? ParentOnScreen(string row) =>
        PlaceOf(row) is { } place ? _lists[place].Parent : null;

    /// <summary>店に無いまま捨てる行か（自分か、店に無い先祖が、削除を待っている）</summary>
    private bool IsDiscarded(string row)
    {
        for (var at = row; at is not null && !Store.ContainsKey(at); at = ParentOnScreen(at))
        {
            if (_rows[at].IsDeleted)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>店に無い親と一緒に消える保存済みの行を、店での親が引き取って消す</summary>
    /// <remarks>
    /// <para>
    /// 店に無い親（保存していない新しい行・削除を保存した行）を消しても、保存に出る削除は無い。その下に居た保存済みの行は、枝ごとに一番上の行を、
    /// 移す前の親から外したのと同じに扱う。消すのは、移す前の親を含む保存だけ。
    /// </para>
    /// <para>
    /// 引き取らずに店へ残るのは、移す前の親がもう店に無いとき、移した後に移す前の一覧を <c>Clear</c> か差し替えで空にしたとき、移す前の親が
    /// いまその行の下に居るとき（引き取ると親子が輪になる）。
    /// </para>
    /// </remarks>
    private void TakeOver(Plan plan)
    {
        // 引き取った行の下に、また引き取る行が見つかることがある
        while (plan.Orphans.TryDequeue(out var id))
        {
            if (
                !plan.Visited.Contains(id)
                && Store[id].Parent is { } home
                && !_rows[id].HomeLost
                && Store.ContainsKey(home)
                && plan.Visited.Contains(home)
                && !IsOnScreenBelow(home, id)
            )
            {
                Visit(id, home, deleting: true, plan);
            }
        }
    }

    /// <summary>行が、画面で別の行の下に居るか</summary>
    private bool IsOnScreenBelow(string row, string ancestor)
    {
        for (var at = ParentOnScreen(row); at is not null; at = ParentOnScreen(at))
        {
            if (at == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>移した行が居なくなった後に、移す前の一覧を <c>Clear</c> か差し替えで空にした（その一覧は、もう引き取らない）</summary>
    /// <param name="list">空にする一覧</param>
    private void LoseHome(string list)
    {
        if (!_lists.TryGetValue(list, out var held) || held.Parent is not { } parent)
        {
            return;
        }

        foreach (
            var (id, row) in _rows.Where(row =>
                Store.TryGetValue(row.Key, out var stored)
                && stored.Parent == parent
                && PlIds.TableOf(row.Key) == list[0]
            )
        )
        {
            row.HomeLost |= !held.Items.Contains(id);
        }
    }

    /// <summary>一覧が、行を消すのを待っているか（どの一覧も覚えていない新しい行は、待つ相手が無い）</summary>
    private bool AwaitsRemoval(string row) => _rows[row] is { Planned: true, Trackers.Count: > 0 };

    /// <summary>一覧の行と、一覧が削除の予定として持つ行を辿る</summary>
    private void VisitList(string list, bool deleting, Plan plan)
    {
        var held = _lists[list];

        foreach (var row in held.Items.Where(row => held.Parent is null || PlaceOf(row) == list))
        {
            Visit(row, held.Parent, deleting, plan);
        }

        foreach (
            var (row, _) in _rows.Where(row =>
                row.Value.PlannedBy == list || row.Value.Trackers.Contains(list)
            )
        )
        {
            Visit(row, held.Parent, deleting: true, plan);
        }
    }

    /// <summary>行と、その下を辿る</summary>
    private void Visit(string id, string? parent, bool deleting, Plan plan)
    {
        var row = _rows[id];

        // 店に無い親と一緒に消える保存済みの行は、店での親が引き取るかを後で決める。親を付けずに読み込んだ行は、引き取る側が画面に無いので、
        // いま居る親と一緒に消える
        if (
            deleting
            && parent is not null
            && !row.LoadedAlone
            && Store.ContainsKey(id)
            && !Store.ContainsKey(parent)
        )
        {
            plan.Orphans.Enqueue(id);
            return;
        }

        var deleted = deleting || row.Gone || row.IsDeleted;

        // 削除を保存した行は、根から見える所へ戻していなければ、見せる一覧に残っていても書かない
        if (!deleted && plan.OfList && row.Dead && !PlanSave().Written.ContainsKey(id))
        {
            return;
        }

        plan.Visited.Add(id);

        // 保存は行をキーで探すので、店にある行のキーを打ち替えれば、書く行も消す行も断る
        if (row.KeyEdited && Store.ContainsKey(id))
        {
            plan.Refused ??= id;
        }

        if (deleted)
        {
            plan.Deleted.Add(id);

            if (Store.ContainsKey(id))
            {
                plan.Erased.Add(id);
            }
        }
        else
        {
            plan.Written[id] = new PlStored(row.ForeignKey, row.Value);

            if (parent is not null && row.ForeignKey != parent)
            {
                plan.Refused ??= id;
            }
        }

        foreach (
            var list in _lists
                .Where(list => list.Value.Parent == id)
                .Select(list => list.Key)
                .ToList()
        )
        {
            VisitList(list, deleted, plan);
        }
    }

    /// <summary>行の意図</summary>
    private sealed class Row(string? foreignKey)
    {
        /// <summary>画面の外部キーが指す親</summary>
        public string? ForeignKey { get; set; } = foreignKey;

        /// <summary>画面の値</summary>
        public required string Value { get; set; }

        /// <summary>キーを打ち替えたか</summary>
        public bool KeyEdited { get; set; }

        /// <summary>削除の印があるか</summary>
        public bool Marked { get; set; }

        /// <summary>一覧から外したときの削除の印（戻すとこれに戻る）</summary>
        public bool MarkedBeforeRemoval { get; set; }

        /// <summary>行を外し、削除の対象として持つ一覧（外した順）</summary>
        public List<string> Trackers { get; } = [];

        /// <summary>行の側の口（<c>RemoveFromParent</c>）で消したときに、外した一覧</summary>
        public HashSet<string> DeletedBy { get; } = new(StringComparer.Ordinal);

        /// <summary>行の状態を変える一覧のうち、最後に外したもの（そこへ戻すか、親の下へ入れば null）</summary>
        public string? LastOutOf { get; set; }

        /// <summary>最後に外す直前の状態</summary>
        public (
            bool Marked,
            bool MarkedBeforeRemoval,
            bool Planned,
            string? PlannedBy
        ) BeforeLastOut { get; set; }

        /// <summary>外したことで削除の予定になっているか</summary>
        public bool Planned { get; set; }

        /// <summary>削除の予定にした一覧</summary>
        public string? PlannedBy { get; set; }

        /// <summary>最後に親の下へ入った順番</summary>
        public int PlacedAt { get; set; }

        /// <summary>始めた編集を取り消したときに戻すもの（編集していなければ null）</summary>
        public Edited? Editing { get; set; }

        /// <summary>移した後に、移す前の一覧を空にしたか（消しても引き取られない）</summary>
        public bool HomeLost { get; set; }

        /// <summary>親を付けずに読み込んだ行か（店での親が画面から分からない）</summary>
        public bool LoadedAlone { get; set; }

        /// <summary>行自身が削除を待っているか（印か、削除の予定）</summary>
        public bool IsDeleted => Marked || Planned;

        /// <summary>削除を保存したか</summary>
        public bool Dead { get; set; }

        /// <summary>店の行が消えた後に、削除の印まで消えたか</summary>
        public bool Gone { get; set; }

        /// <summary>保存が行を消した後・受け入れの前に、新しい行だと言い切ったか（<c>MarkAdded</c>）</summary>
        public bool SaidNew { get; set; }

        /// <summary>利用者が、値か外部キーかキーを書いたことがあるか（元の値へ戻しても消えない）</summary>
        public bool Touched { get; set; }

        /// <summary>利用者が、状態を言い切ったか（削除の保存を受け入れると消える）</summary>
        public bool SaidState { get; set; }

        /// <summary>上の行と一緒に消えて、上の行がまだ戻っていないか</summary>
        public bool Lost { get; set; }

        /// <summary>削除が済んだと、利用者が言ったか（外した一覧の <c>AcceptRemoved</c>）</summary>
        public bool SaidDeleted { get; set; }
    }

    /// <summary>編集を始めたときの、入力した値と削除の印</summary>
    private sealed class Edited(Row row)
    {
        /// <summary>外部キー</summary>
        public string? ForeignKey { get; } = row.ForeignKey;

        /// <summary>値</summary>
        public string Value { get; } = row.Value;

        /// <summary>キーを打ち替えたか</summary>
        public bool KeyEdited { get; } = row.KeyEdited;

        /// <summary>削除の印</summary>
        public bool Marked { get; } = row.Marked;

        /// <summary>店の行が消えた後に、削除の印まで消えたか</summary>
        public bool Gone { get; } = row.Gone;

        /// <summary>保存が行を消した後・受け入れの前に、新しい行だと言い切ったか</summary>
        public bool SaidNew { get; } = row.SaidNew;
    }

    /// <summary>一覧の中身</summary>
    private sealed class Held(string? parent)
    {
        /// <summary>一覧の親の行</summary>
        public string? Parent { get; set; } = parent;

        /// <summary>行（入っている順）</summary>
        public List<string> Items { get; } = [];

        /// <summary>読み直す前の古いインスタンスが残っているか</summary>
        public bool HasOldRows { get; set; }

        /// <summary>行を入れた順番</summary>
        public Dictionary<string, int> Entered { get; } = new(StringComparer.Ordinal);

        /// <summary>行の表の頭文字（空の一覧は Id の頭文字）</summary>
        public char Table(string id) => Items.Count > 0 ? PlIds.TableOf(Items[0]) : id[0];
    }

    /// <summary>保存の意図</summary>
    private sealed class Plan
    {
        /// <summary>辿った行</summary>
        public HashSet<string> Visited { get; } = new(StringComparer.Ordinal);

        /// <summary>消す行</summary>
        public HashSet<string> Deleted { get; } = new(StringComparer.Ordinal);

        /// <summary>消す行のうち、店にある行（一度も保存していない新しい行は、捨てるだけ）</summary>
        public HashSet<string> Erased { get; } = new(StringComparer.Ordinal);

        /// <summary>書く行</summary>
        public Dictionary<string, PlStored> Written { get; } = new(StringComparer.Ordinal);

        /// <summary>根でなく、見せる一覧の保存か</summary>
        public bool OfList { get; init; }

        /// <summary>店に無い親と一緒に消える、保存済みの行（枝ごとの一番上の行）</summary>
        public Queue<string> Orphans { get; } = new();

        /// <summary>外部キーの直し忘れかキーの打ち替えで断る行</summary>
        public string? Refused { get; set; }

        /// <summary>店へ当てる</summary>
        public void ApplyTo(Dictionary<string, PlStored> store)
        {
            foreach (var id in Deleted)
            {
                store.Remove(id);
            }

            foreach (var (id, stored) in Written)
            {
                store[id] = stored;
            }
        }
    }
}
