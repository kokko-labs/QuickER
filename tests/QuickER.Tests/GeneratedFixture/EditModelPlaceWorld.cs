using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の行 1 つ（フィクスチャの型を隠した口）</summary>
internal interface IPlRow
{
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
                Lists[step.List!] = LoadList(step.Rows!);
                return;
            case PlOp.NewRow:
                CreateRow(step.Row!, step.Parent);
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
            case PlOp.SetForeignKey:
                Rows[step.Row!].SetForeignKey(PlIds.KeyOf(step.Parent!));
                return;
            case PlOp.Edit:
                _edits++;
                Rows[step.Row!].Edit(PlOracle.EditedValue(_edits));
                return;
            case PlOp.Save:
                await SaveAsync();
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
            default:
                throw new ArgumentOutOfRangeException(nameof(step), step.Op, null);
        }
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

    /// <summary>一覧を親へ代入する</summary>
    protected abstract void AssignList(string parent, string list);

    /// <summary>単一の子を代入する（null なら空にする）</summary>
    protected abstract void AssignSingle(string parent, string? row);

    /// <summary>保存用に組み立てて保存する</summary>
    protected abstract Task SaveAsync();

    /// <summary>最後の保存を受け入れる</summary>
    protected abstract void AcceptSaved();

    /// <summary>一覧を保存用に組み立てて保存する</summary>
    protected abstract Task SaveListAsync(string list);

    /// <summary>一覧の最後の保存を受け入れる</summary>
    protected abstract void AcceptList(string list);

    /// <summary>根の <c>AcceptChanges</c> を呼ぶ</summary>
    protected abstract void AcceptChanges(bool includeChildren);
}
