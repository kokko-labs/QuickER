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
/// 行の持ち主の一覧は 1 つ。親のある一覧があればそれ（複数なら後から入れたもの）、無ければ最初に入れた一覧。持ち主から外すと
/// 削除の予定になり、持ち主でない一覧から外しても・片づけても、予定は増えも減りもしない。外した行の持ち主は、戻すか片づけるまで、
/// 外した一覧のまま。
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

    /// <summary>一覧の行（入っている順）</summary>
    public IReadOnlyList<string> ItemsOf(string list) => [.. _lists[list].Items];

    /// <summary>行がどれかの一覧にあるか</summary>
    public bool IsHeld(string row) => _lists.Values.Any(held => held.Items.Contains(row));

    /// <summary>行を外して削除の予定にした一覧（予定が無ければ null）</summary>
    public string? TrackerOf(string row) => _rows[row].Tracker;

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
                    held.Items.RemoveAll(step.Rows!.Contains);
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
                // 保存していないので店は変わっていない。持ち主でない一覧の片づけで、予定は変わらない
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
                // 前の子は手放されるだけで、削除の予定にはならない
                ClearList(step.List!);
                Put(step.List!, step.Row!);
                return;
            case PlOp.ClearSingle:
                ClearList(step.List!);
                return;
            case PlOp.RemoveFromParent:
                if (
                    OwnerOf(step.Row!) is { } owner
                    && Holds(owner, step.Row!)
                    && !IsSingle(step.Row!)
                )
                {
                    TakeOut(owner, step.Row!);
                }

                return;
            case PlOp.MarkRemoved:
                _rows[step.Row!].Marked = true;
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
                _saved = PlanSave();
                _saved.ApplyTo(Store);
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

    /// <summary>行の持ち主の一覧（外して削除の予定にした行は、外した一覧）</summary>
    private string? OwnerOf(string row)
    {
        if (_rows[row].Tracker is { } tracker)
        {
            return tracker;
        }

        var holding = _lists.Where(list => list.Value.Items.Contains(row)).ToList();
        var parented = holding.Where(list => list.Value.Parent is not null).ToList();
        return parented.Count > 0 ? parented.MaxBy(list => list.Value.Entered[row]).Key
            : holding.Count > 0 ? holding.MinBy(list => list.Value.Entered[row]).Key
            : null;
    }

    /// <summary>行を一覧へ入れる（親の下へ入れるか、外した一覧へ戻すと、削除の予定が消える）</summary>
    private void Put(string list, string row)
    {
        var held = _lists[list];

        if (held.Items.Contains(row))
        {
            return;
        }

        if (_rows[row].Tracker is { } tracker && (held.Parent is not null || tracker == list))
        {
            CancelRemoval(row);
        }

        held.Items.Add(row);

        // 外した一覧へ戻した行は、入れた順番も元のまま
        if (held.Parent is not null || !held.Entered.ContainsKey(row))
        {
            held.Entered[row] = ++_sequence;
        }
    }

    /// <summary>行を一覧から外す（持ち主の一覧なら削除の予定にする）</summary>
    private void TakeOut(string list, string row)
    {
        var owner = OwnerOf(row);

        if (!_lists[list].Items.Remove(row))
        {
            return;
        }

        if (owner == list && _rows[row].Tracker is null)
        {
            _rows[row].MarkedBeforeRemoval = _rows[row].Marked;
            _rows[row].Tracker = list;
        }
    }

    /// <summary>一覧を空にする（中の行は手放し、この一覧が持つ削除の予定は消える）</summary>
    private void ClearList(string list)
    {
        _lists[list].Items.Clear();
        _lists[list].Entered.Clear();

        foreach (var id in _rows.Where(row => row.Value.Tracker == list).Select(row => row.Key))
        {
            CancelRemoval(id);
        }
    }

    /// <summary>削除の予定を取り消す（外す前の削除の印へ戻る）</summary>
    private void CancelRemoval(string row)
    {
        _rows[row].Tracker = null;
        _rows[row].Marked = _rows[row].MarkedBeforeRemoval;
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
            if (_rows[row].Tracker is not null)
            {
                CancelRemoval(row);
            }

            held.Entered[row] = ++_sequence;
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

            var takenOut = row.Tracker is not null;

            if (takenOut)
            {
                // 消えた行は店に無い。もう一度入れれば、下の行ごと新しい行として保存される
                CancelRemoval(id);
            }

            if ((row.Marked || takenOut) && id != _root && !IsSingle(id))
            {
                // 消えた行は、保存する一覧に見えていても一覧を出る。印で消した行は、MarkAdded を付けるまで保存されない
                foreach (var held in _lists.Values.Where(held => held.Items.Contains(id)))
                {
                    if (held.Parent is not null || ReferenceEquals(held, _lists[PlIds.Roots]))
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

        foreach (var row in held.Items.Where(row => list == PlIds.Roots || OwnerOf(row) == list))
        {
            Visit(row, held.Parent, deleting, plan);
        }

        foreach (var row in _rows.Where(row => row.Value.Tracker == list).Select(row => row.Key))
        {
            Visit(row, held.Parent, deleting: true, plan);
        }
    }

    /// <summary>行と、その下を辿る</summary>
    private void Visit(string id, string? parent, bool deleting, Plan plan)
    {
        var row = _rows[id];

        plan.Visited.Add(id);
        var deleted = deleting || row.Gone || row.Marked || row.Tracker is not null;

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

        /// <summary>外して削除の予定にした一覧</summary>
        public string? Tracker { get; set; }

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
