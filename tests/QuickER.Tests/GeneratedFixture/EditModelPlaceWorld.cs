using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の行 1 つ（フィクスチャの型を隠した口）</summary>
internal interface IPlRow
{
    /// <summary>EditModel の実体</summary>
    object Source { get; }

    /// <summary>行の状態の名前（Added・Updated・Removed・Unchanged）</summary>
    string State { get; }

    /// <summary><c>RemoveFromParent</c> を呼ぶ</summary>
    void RemoveFromParent();

    /// <summary><c>MarkRemoved</c> を呼ぶ</summary>
    void MarkRemoved();

    /// <summary><c>MarkAdded</c> を呼ぶ</summary>
    void MarkAdded();

    /// <summary><c>MarkUnchanged</c> を呼ぶ</summary>
    void MarkUnchanged();

    /// <summary><c>RowState</c> へ代入する</summary>
    /// <param name="state">状態の名前</param>
    void AssignState(string state);

    /// <summary><c>BeginEdit</c> を呼ぶ</summary>
    void BeginEdit();

    /// <summary><c>CancelEdit</c> を呼ぶ</summary>
    void CancelEdit();

    /// <summary><c>AcceptChanges</c> を呼ぶ</summary>
    /// <param name="includeChildren">子へ下りるか</param>
    void AcceptChanges(bool includeChildren);

    /// <summary>外部キーを別の親へ直す</summary>
    void SetForeignKey(int parentKey);

    /// <summary>比べる列へ値を入力する</summary>
    void Edit(string value);
}

/// <summary>EditModel の一覧 1 つ（フィクスチャの型を隠した口。行は Id で渡す）</summary>
internal interface IPlList
{
    /// <summary>一覧の実体</summary>
    object Source { get; }

    /// <summary>行の Id（入っている順）</summary>
    IReadOnlyList<string> Rows { get; }

    /// <summary>削除の予定の行の Id（<c>RemovedItems</c>）</summary>
    IReadOnlyList<string> RemovedRows { get; }

    /// <summary>保存する変更があるか（<c>HasChanges</c>）</summary>
    bool HasChanges { get; }

    /// <summary><c>Add</c></summary>
    void Add(string row);

    /// <summary><c>AddRange</c></summary>
    void AddRange(IReadOnlyList<string> rows);

    /// <summary>先頭への <c>InsertRange</c></summary>
    void InsertRange(IReadOnlyList<string> rows);

    /// <summary>インデクサでの差し替え</summary>
    void SetItem(string old, string row);

    /// <summary><c>Remove</c></summary>
    void Remove(string row);

    /// <summary>隣り合う行の <c>RemoveRange</c></summary>
    /// <param name="first">先頭の行</param>
    /// <param name="count">行の数</param>
    void RemoveRange(string first, int count);

    /// <summary><c>RemoveAll</c></summary>
    void RemoveAll();

    /// <summary><c>Clear</c></summary>
    void Clear();

    /// <summary><c>AcceptRemoved</c></summary>
    void AcceptRemoved();
}

/// <summary>EditModel の居場所の列の世界（手を実際の EditModel とインメモリの Repository へ当てる。フィクスチャごとの部分は派生が持つ）</summary>
/// <remarks>
/// 一覧と行を Id で引く。子の一覧の Id は最初の親で決まり、まるごと別の親へ渡しても変わらない。
/// </remarks>
internal abstract class PlWorld
{
    private int _edits;

    // 読み直した行の、前の実体（ほかの行が店での親として覚えていることがある）
    private readonly Dictionary<object, string> _replaced = new(ReferenceEqualityComparer.Instance);

    /// <summary>保存する根</summary>
    protected string Root { get; }

    /// <summary>一覧（Id → 一覧）</summary>
    protected Dictionary<string, IPlList> Lists { get; } = new(StringComparer.Ordinal);

    /// <summary>行（Id → 行）</summary>
    protected Dictionary<string, IPlRow> Rows { get; } = new(StringComparer.Ordinal);

    /// <summary>世界を作る</summary>
    /// <param name="root">保存する根</param>
    protected PlWorld(string root) => Root = root;

    /// <summary>世界を作る</summary>
    /// <param name="kind">世界の種類</param>
    /// <param name="root">保存する根</param>
    public static PlWorld Create(PlWorldKind kind, string root) =>
        kind switch
        {
            PlWorldKind.ThreeLevels => new GeneratedQueryFixture.PlThreeLevelWorld(root),
            PlWorldKind.SingleChild => new GeneratedInMemoryFixture.PlSingleChildWorld(root),
            _ => new GeneratedQueryFixture.PlSelfReferenceWorld(root),
        };

    /// <summary>手を当てる</summary>
    /// <param name="step">手</param>
    public async Task ApplyAsync(PlStep step)
    {
        switch (step.Op)
        {
            case PlOp.NewList:
                Lists[step.List!] = CreateList(PlIds.TableOf(step.Row!), null);
                return;
            case PlOp.NewListOf:
                Lists[step.List!] = CreateList(PlIds.TableOf(step.Rows![0]), step.Rows);
                return;
            case PlOp.LoadList:
                foreach (var row in step.Rows!)
                {
                    _replaced[Rows[row].Source] = row;
                }

                Lists[step.List!] = LoadList(step.Rows!);
                return;
            case PlOp.NewRow:
                CreateRow(step.Row!, step.Parent);
                return;
            case PlOp.NewRowWithoutKey:
                CreateRowWithoutKey(step.Row!, step.Parent!);
                return;
            case PlOp.Add:
                // 既にある行の足し直しは製品が断る。判定役と同じく何もしない手とみなし、一覧の食い違いは店の違いとして見る
                if (!Lists[step.List!].Rows.Contains(step.Row!))
                {
                    Lists[step.List!].Add(step.Row!);
                }

                return;
            case PlOp.AddRange:
                Lists[step.List!].AddRange(step.Rows!);
                return;
            case PlOp.InsertRange:
                Lists[step.List!].InsertRange(step.Rows!);
                return;
            case PlOp.SetItem:
                if (Lists[step.List!].Rows.Contains(step.Other!))
                {
                    Lists[step.List!].SetItem(step.Other!, step.Row!);
                }

                return;
            case PlOp.Remove:
                Lists[step.List!].Remove(step.Row!);
                return;
            case PlOp.RemoveRange:
                var rows = Lists[step.List!].Rows.ToList();
                var range = rows.Where(step.Rows!.Contains).ToList();

                if (range.Count > 0)
                {
                    // 離れた行を渡すと、判定役と違う行を外してしまう
                    if (!range.SequenceEqual(rows.Skip(rows.IndexOf(range[0])).Take(range.Count)))
                    {
                        throw new ArgumentException($"隣り合っていない行: {step.Describe()}");
                    }

                    Lists[step.List!].RemoveRange(range[0], range.Count);
                }

                return;
            case PlOp.RemoveAll:
                Lists[step.List!].RemoveAll();
                return;
            case PlOp.Clear:
                Lists[step.List!].Clear();
                return;
            case PlOp.AcceptRemoved:
                Lists[step.List!].AcceptRemoved();
                return;
            case PlOp.AssignList:
                AssignList(step.Parent!, step.List!);
                return;
            case PlOp.AssignEmptyList:
                Lists[step.List!] = CreateList(step.List![0], null);
                AssignList(step.Parent!, step.List!);
                return;
            case PlOp.AssignSingle:
                AssignSingle(step.Parent!, step.Row!);
                return;
            case PlOp.ClearSingle:
                AssignSingle(step.Parent!, null);
                return;
            case PlOp.RemoveFromParent:
                Rows[step.Row!].RemoveFromParent();
                return;
            case PlOp.MarkRemoved:
                Rows[step.Row!].MarkRemoved();
                return;
            case PlOp.MarkAdded:
                Rows[step.Row!].MarkAdded();
                return;
            case PlOp.MarkUnchanged:
                Rows[step.Row!].MarkUnchanged();
                return;
            case PlOp.AssignAdded:
                Rows[step.Row!].AssignState("Added");
                return;
            case PlOp.AssignUnchanged:
                Rows[step.Row!].AssignState("Unchanged");
                return;
            case PlOp.AssignUpdated:
                Rows[step.Row!].AssignState("Updated");
                return;
            case PlOp.BeginEdit:
                Rows[step.Row!].BeginEdit();
                return;
            case PlOp.CancelEdit:
                Rows[step.Row!].CancelEdit();
                return;
            case PlOp.SetForeignKey:
                Rows[step.Row!].SetForeignKey(PlIds.KeyOf(step.Parent!));
                return;
            case PlOp.Edit:
                _edits++;
                Rows[step.Row!].Edit(PlOracle.EditedValue(_edits));
                return;
            case PlOp.EditKey:
                EditKey(step.Row!, PlOracle.EditedKey(step.Row!));
                return;
            case PlOp.Save:
                await SaveAsync();
                return;
            case PlOp.SaveRefused:
                BuildForSave();
                return;
            case PlOp.AcceptSaved:
                AcceptSaved();
                return;
            case PlOp.SaveList:
                await SaveListAsync(step.List!);
                return;
            case PlOp.AcceptList:
                AcceptList(step.List!);
                return;
            case PlOp.AcceptChanges:
            case PlOp.AcceptChangesOnly:
                AcceptChanges(step.Op == PlOp.AcceptChanges);
                return;
            case PlOp.AcceptRowChanges:
                Rows[step.Row!].AcceptChanges(includeChildren: true);
                return;
            case PlOp.AcceptRowChangesOnly:
                Rows[step.Row!].AcceptChanges(includeChildren: false);
                return;
            case PlOp.SaveRow:
                await SaveRowAsync(step.Row!);
                return;
            case PlOp.AcceptSavedRow:
                AcceptSavedRow(step.Row!);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(step), step.Op, null);
        }
    }

    /// <summary>全部の行が覚えている、店の行と店での親（親は行の Id。分からなければ null）</summary>
    public IReadOnlyList<(string Row, bool IsStored, string? Parent)> StoredRows()
    {
        var names = NamesOfRows();
        return
        [
            .. Rows.Select(row =>
            {
                var stored = EditModelStoredRow.Of(row.Value.Source);
                return (
                    row.Key,
                    stored.IsStored,
                    stored.Parent is { } parent ? names[parent] : null
                );
            }),
        ];
    }

    /// <summary>根から辿れる行と、どれかの一覧が削除の予定として覚えている行と、その下の行の Id</summary>
    public IReadOnlyList<string> RowsOnScreen() =>
        WithRowsBelow(
            VisibleRows()
                .Select(row => row.Row)
                .Concat(Lists.Values.SelectMany(list => list.RemovedRows))
        );

    /// <summary>行の Id と実体と、状態の読み口</summary>
    public IEnumerable<(string Row, object Model, Func<string> State)> RowModels() =>
        Rows.Select(row => (row.Key, row.Value.Source, (Func<string>)(() => row.Value.State)));

    /// <summary>一覧が削除の予定として覚えている行と、その下の行の Id</summary>
    /// <param name="list">一覧の Id</param>
    public IReadOnlyList<string> RemovedFrom(string list) => WithRowsBelow(Lists[list].RemovedRows);

    /// <summary>根の行と、根の一覧から外した行とその下の行の Id</summary>
    public IReadOnlyList<string> RootRows() =>
        [
            .. VisibleRows().Where(row => row.Parent is null).Select(row => row.Row),
            .. Lists.TryGetValue(PlIds.Roots, out var roots)
                ? WithRowsBelow(roots.RemovedRows)
                : [],
        ];

    /// <summary>行と、画面でその下に居る行の Id</summary>
    /// <param name="rows">行の Id（世界に無い Id は数えない）</param>
    public IReadOnlyList<string> WithRowsBelow(IEnumerable<string> rows)
    {
        var tops = rows.Where(Rows.ContainsKey)
            .Select(row => Rows[row].Source)
            .ToHashSet(ReferenceEqualityComparer.Instance);
        return [.. Rows.Where(other => IsAtOrBelow(other.Value.Source)).Select(other => other.Key)];

        bool IsAtOrBelow(object model)
        {
            for (
                object? current = model;
                current is not null;
                current = EditModelStoredRow.ParentOf(current)
            )
            {
                if (tops.Contains(current))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>EditModel の実体 → 行の Id（読み直す前の古い実体も引ける）</summary>
    private Dictionary<object, string> NamesOfRows()
    {
        var names = new Dictionary<object, string>(_replaced, ReferenceEqualityComparer.Instance);

        foreach (var (id, row) in Rows)
        {
            names[row.Source] = id;
        }

        return names;
    }

    /// <summary>どれかの一覧の <c>RemovedItems</c> にあるのに、Removed でない行（一覧と行。見せる一覧も親の一覧も見る）</summary>
    public IReadOnlyList<(string List, string Row, string State)> TrackedButNotRemoved() =>
        [
            .. Lists
                .SelectMany(list =>
                    list.Value.RemovedRows.Select(row => (List: list.Key, Row: row))
                )
                .Select(tracked => (tracked.List, tracked.Row, State: Rows[tracked.Row].State))
                .Where(tracked => tracked.State != "Removed")
                .Order(),
        ];

    /// <summary>一覧ごとの、見えている行と <c>RemovedItems</c>（どちらも Id の順）と <c>HasChanges</c></summary>
    public IReadOnlyList<(
        string List,
        IReadOnlyList<string> Shown,
        IReadOnlyList<string> Removed,
        bool HasChanges
    )> ListStates() =>
        [
            .. Lists
                .OrderBy(list => list.Key, StringComparer.Ordinal)
                .Select(list =>
                    (
                        list.Key,
                        (IReadOnlyList<string>)[.. list.Value.Rows.Order(StringComparer.Ordinal)],
                        (IReadOnlyList<string>)
                            [.. list.Value.RemovedRows.Order(StringComparer.Ordinal)],
                        list.Value.HasChanges
                    )
                ),
        ];

    /// <summary><c>Removed</c> の行（Id の順）</summary>
    public IReadOnlyList<string> RemovedStateRows() =>
        [
            .. Rows.Where(row => row.Value.State == "Removed")
                .Select(row => row.Key)
                .Order(StringComparer.Ordinal),
        ];

    /// <summary>行の状態の名前</summary>
    /// <param name="row">行の Id</param>
    public string StateOf(string row) => Rows[row].State;

    /// <summary>行と一覧の実体（名前つき。答えの書き出し <see cref="EditModelAnswers"/> が読む）</summary>
    public IEnumerable<(string Name, object Item)> Subjects =>
        Rows.Select(row => (row.Key, row.Value.Source))
            .Concat(Lists.Select(list => (list.Key, list.Value.Source)));

    /// <summary>最後に保存用に組み立てた Entity（根か並び。まだ無ければ null）</summary>
    public abstract object? SavedGraph { get; }

    /// <summary>最後に組み立てた Entity の木にある行の Id（木をたどった順。主キーが空の行は除く）</summary>
    public abstract IReadOnlyList<string> SavedRows();

    /// <summary>根（一覧か 1 つの行）に、保存する変更が残っているか</summary>
    public abstract bool HasChanges();

    /// <summary>画面の行を、根から辿って並べる（行・画面の親・削除の印の行の下か）</summary>
    public abstract IReadOnlyList<(string Row, string? Parent, bool UnderRemoved)> VisibleRows();

    /// <summary>店の中身を読み直す</summary>
    public abstract Task<IReadOnlyDictionary<string, PlStored>> ReadStoreAsync();

    /// <summary>表の一覧を作る（<paramref name="rows"/> があれば、その並びを渡すコンストラクタで作る）</summary>
    protected abstract IPlList CreateList(char table, IReadOnlyList<string>? rows);

    /// <summary>行を読み直して一覧にする（<see cref="Rows"/> も読み直した行へ替える）</summary>
    protected abstract IPlList LoadList(IReadOnlyList<string> rows);

    /// <summary>新しい行を作って登録する</summary>
    protected abstract void CreateRow(string row, string? parent);

    /// <summary>新しい行を、主キーを空のまま作って登録する</summary>
    protected virtual void CreateRowWithoutKey(string row, string parent) =>
        throw new NotSupportedException("主キーが空の行は 3 階層の世界の注文だけが作る");

    /// <summary>行の主キーを打ち替える（行の Id は元のまま）</summary>
    /// <param name="row">行の Id</param>
    /// <param name="key">打ち替えるキー</param>
    protected virtual void EditKey(string row, int key) =>
        throw new NotSupportedException("キーの打ち替えは、単一の子を持たない世界だけが作る");

    /// <summary>Entity を、行の EditModel へ <c>ApplyToEditModel</c> で読み込む</summary>
    /// <param name="row">行の Id</param>
    /// <param name="load">読み込む Entity</param>
    public virtual void ReloadRow(string row, PlLoad load) =>
        throw new NotSupportedException("行の読み込み直しは 3 階層の世界の顧客と注文だけが作る");

    /// <summary>行 1 つだけを保存用に組み立てて保存する</summary>
    /// <param name="row">行の Id</param>
    protected virtual Task SaveRowAsync(string row) =>
        throw new NotSupportedException("行 1 つだけの保存は、単一の子を持たない世界だけが作る");

    /// <summary>行 1 つだけの保存を受け入れる（根から保存した後なら、その行の分だけ）</summary>
    /// <param name="row">行の Id</param>
    protected virtual void AcceptSavedRow(string row) =>
        throw new NotSupportedException(
            "行 1 つだけの受け入れは、単一の子を持たない世界だけが作る"
        );

    /// <summary>一覧を親へ代入する</summary>
    protected abstract void AssignList(string parent, string list);

    /// <summary>単一の子を代入する（null なら空にする）</summary>
    protected abstract void AssignSingle(string parent, string? row);

    /// <summary>保存用に組み立てて保存する</summary>
    protected abstract Task SaveAsync();

    /// <summary>根を保存用に組み立てるだけで、保存しない</summary>
    protected virtual void BuildForSave() =>
        throw new NotSupportedException("この世界は、断られた保存を流さない");

    /// <summary>最後の保存を受け入れる</summary>
    protected abstract void AcceptSaved();

    /// <summary>一覧を保存用に組み立てて保存する</summary>
    protected abstract Task SaveListAsync(string list);

    /// <summary>一覧の最後の保存を受け入れる</summary>
    protected abstract void AcceptList(string list);

    /// <summary>根の <c>AcceptChanges</c> を呼ぶ</summary>
    protected abstract void AcceptChanges(bool includeChildren);
}
