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

    /// <summary>外部キーの直し忘れで断られるはずの行（<see cref="WouldRefuse"/> が偽なら null）</summary>
    public string? RefusedRow => PlanSave().Refused;

    /// <summary>いま保存すると、外部キーの直し忘れで断られるはずか</summary>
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

    /// <summary>行が <c>Removed</c> でよいか（利用者が印を付けたか、削除の予定か、削除を保存した後）</summary>
    public bool MayBeRemoved(string row) => _rows[row].IsDeleted || _rows[row].Dead;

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
                return;
            case PlOp.NewRow:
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
                ClearList(step.List!);
                return;
            case PlOp.AcceptRemoved:
                // 保存していないので店は変わっていない。この一覧の分だけが消え、行の状態は変わらない
                foreach (var row in TrackedBy(step.List!))
                {
                    Drop(step.List!, row);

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
                _rows[step.Row!].Marked = false;
                return;
            case PlOp.MarkAdded:
                _rows[step.Row!].Marked = false;
                _rows[step.Row!].Gone = false;
                return;
            case PlOp.SetForeignKey:
                _rows[step.Row!].ForeignKey = step.Parent;
                return;
            case PlOp.Edit:
                _edits++;
                _rows[step.Row!].Value = EditedValue(_edits);
                return;
            case PlOp.Save:
                _savedList = null;
                _saved = PlanSave();
                _saved.ApplyTo(Store);
                return;
            case PlOp.SaveList:
                _savedList = step.List;
                _saved = new Plan();
                VisitList(step.List!, deleting: false, _saved);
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
                AcceptGone(step.Row!);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(step), step.Op, null);
        }
    }

    /// <summary>編集の手が書く値（<paramref name="number"/> 回目）</summary>
    public static string EditedValue(int number) =>
        "e" + number.ToString(CultureInfo.InvariantCulture);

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

        if (moved)
        {
            return;
        }

        NoteOut(list, row, hadParent: place is not null);

        // 一度も保存に出していない新しい行は、消す相手の行が店に無い。ほかの一覧がまだ持っていれば、外しても何も残らず、
        // その一覧を保存すれば書かれる
        var stored = Store.ContainsKey(row) || _saved?.Written.ContainsKey(row) == true;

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
        intent.Marked = true;
        intent.MarkedBeforeRemoval |= intent.Planned && intent.Trackers.Count == 0;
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

        foreach (var id in saved.Deleted)
        {
            var row = _rows[id];
            row.Dead = true;

            var takenOut = row.Planned;

            // 消えた行は店に無い。もう一度入れれば、下の行ごと新しい行として保存される
            row.LastOutOf = null;
            row.Trackers.Clear();
            row.DeletedBy.Clear();
            SettlePlan(id);

            if (row.Marked || takenOut)
            {
                // 消えた行は、保存した一覧と、その下の一覧を出る（保存していない見せる一覧には残る）。印で消した行は、MarkAdded を
                // 付けるまで保存されない
                foreach (var held in _lists.Values.Where(held => held.Items.Contains(id)))
                {
                    if (LeavesOnAccept(id, held, saved))
                    {
                        held.Items.Remove(id);
                        held.Entered.Remove(id);
                    }
                }
            }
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

        return plan;
    }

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

        plan.Visited.Add(id);
        var deleted = deleting || row.Gone || row.IsDeleted;

        if (deleted)
        {
            plan.Deleted.Add(id);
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

        /// <summary>行自身が削除を待っているか（印か、削除の予定）</summary>
        public bool IsDeleted => Marked || Planned;

        /// <summary>削除を保存したか</summary>
        public bool Dead { get; set; }

        /// <summary>店の行が消えた後に、削除の印まで消えたか</summary>
        public bool Gone { get; set; }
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

        /// <summary>書く行</summary>
        public Dictionary<string, PlStored> Written { get; } = new(StringComparer.Ordinal);

        /// <summary>外部キーの直し忘れで断る行</summary>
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
