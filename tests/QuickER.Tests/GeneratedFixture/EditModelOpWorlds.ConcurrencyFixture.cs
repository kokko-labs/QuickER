using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedFixture;

namespace QuickER.Tests.GeneratedConcurrencyFixture;

/// <summary>
/// EditModel の操作の列の版つきの世界（<c>ConcurrencyFixture.g.cs</c> の gadgets → gadget_notes・インメモリのストアが版を照合する）。対象はノート
/// </summary>
/// <remarks>
/// 最初の行はガジェット 1・ノート 10 と 11。新しい対象は段 1 の前に足す。2 回目の保存は受け入れが読み戻した版で照合されるので、
/// 版を読み戻さない受け入れは偽の競合として保存の違反になる。
/// </remarks>
internal sealed class EditModelOpNoteWorld : IEditModelOpWorld
{
    private readonly InMemoryDataStore _store = new();
    private readonly GadgetMapper _mapper = new();
    private readonly GadgetEditModel _root;
    private readonly GadgetNoteEditModel _target;

    /// <summary>世界を作る</summary>
    /// <param name="newTarget">対象が新しい行か</param>
    public EditModelOpNoteWorld(bool newTarget)
    {
        Seed();
        _root = _mapper.CreateEditModel(Load());
        _target = newTarget
            ? NewNote(EditModelOpGroups.NewKey, "n900")
            : _root.GadgetNotes.Single(note => note.NoteId!.Value == 10);

        if (newTarget)
        {
            _root.GadgetNotes.Add(_target);
        }
    }

    /// <inheritdoc/>
    public IEnumerable<(string Name, object Item)> Subjects => [("根", _root), ("対象", _target)];

    /// <inheritdoc/>
    public void Apply(EmStep step) =>
        EditModelOpCollection.Apply(
            _root.GadgetNotes,
            _target,
            step,
            (note, value) => note.BindingNote = value,
            (note, value) => note.BindingGadgetId = value,
            key => NewNote(key, "f" + key.ToString(CultureInfo.InvariantCulture))
        );

    /// <inheritdoc/>
    /// <remarks>入力の列はノートのガジェット（外部キー。変換できない入力は確定値を変えないので親を付け替えない）。</remarks>
    public EmInputObservation ObserveInput() =>
        EmInputObservation.Of(
            _target,
            nameof(GadgetNoteEditModel.BindingGadgetId),
            _target.BindingGadgetId,
            _target.GadgetId?.Value,
            _target.RowState
        );

    /// <inheritdoc/>
    public string TargetKeyInput
    {
        get => _target.BindingNoteId;
        set => _target.BindingNoteId = value;
    }

    /// <inheritdoc/>
    public object BuildForSave() => _mapper.CreateEntity(_root, includeRemoved: true);

    /// <inheritdoc/>
    public void BuildForDisplay() => _mapper.CreateEntity(_root, includeRemoved: false);

    /// <inheritdoc/>
    public Task SaveAsync(object graph) =>
        new InMemoryGadgetRepository(_store).SaveAsync((GadgetEntity)graph);

    /// <inheritdoc/>
    public Task SaveFailingAsync(object graph, bool rejected) =>
        FailingSave.RunAsync(
            rejected,
            options =>
                new InMemoryGadgetRepository(
                    _store,
                    new SaveHookRegistry()
                        .Add(new ThrowingHook<GadgetEntity>(rejected))
                        .Add(new ThrowingHook<GadgetNoteEntity>(rejected))
                ).SaveAsync((GadgetEntity)graph, options)
        );

    /// <inheritdoc/>
    public Task SaveSkippingDeletesAsync(object graph) =>
        new InMemoryGadgetRepository(
            _store,
            new SaveHookRegistry()
                .Add(new SkippingDeleteHook<GadgetEntity>())
                .Add(new SkippingDeleteHook<GadgetNoteEntity>())
        ).SaveAsync((GadgetEntity)graph);

    /// <inheritdoc/>
    public IReadOnlyList<(string Table, int Key)> DeletionsIn(object graph) =>
        ((GadgetEntity)graph)
            .GadgetNotes.Where(note => note.IsRemoved)
            .Select(note => (EditModelOpGroups.Notes, note.NoteId.Value))
            .ToList();

    /// <inheritdoc/>
    public void AcceptSaved(object graph, bool deletionsSkipped) =>
        _mapper.AcceptSaved(_root, (GadgetEntity)graph, deletionsSkipped);

    /// <inheritdoc/>
    public void AcceptChanges() => _root.AcceptChanges();

    /// <inheritdoc/>
    public void Restore(EmRestore restore)
    {
        switch (restore)
        {
            case EmRestore.None:
                return;
            case EmRestore.Target:
                _root.GadgetNotes.Add(_target);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(restore), restore, null);
        }
    }

    /// <inheritdoc/>
    public async Task<
        IReadOnlyDictionary<string, IReadOnlyDictionary<int, string>>
    > ReadStoreAsync()
    {
        var gadgets = await new InMemoryGadgetRepository(_store).GetAllAsync();
        var notes = await new InMemoryGadgetNoteRepository(_store).GetAllAsync();
        return new Dictionary<string, IReadOnlyDictionary<int, string>>(StringComparer.Ordinal)
        {
            [EditModelOpGroups.Gadgets] = gadgets.ToDictionary(
                gadget => gadget.GadgetId.Value,
                gadget => gadget.Name.Value
            ),
            [EditModelOpGroups.Notes] = notes.ToDictionary(
                note => note.NoteId.Value,
                note => note.Note.Value
            ),
        };
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, string?>> ReadParentsAsync()
    {
        var parents = new Dictionary<string, string?>(StringComparer.Ordinal);

        foreach (var gadget in await new InMemoryGadgetRepository(_store).GetAllAsync())
        {
            parents[EditModelAnswerObserver.NameOfRow(gadget)] = null;
        }

        foreach (var note in await new InMemoryGadgetNoteRepository(_store).GetAllAsync())
        {
            parents[EditModelAnswerObserver.NameOfRow(note)] = string.Create(
                CultureInfo.InvariantCulture,
                $"Gadget{note.GadgetId.Value}"
            );
        }

        return parents;
    }

    /// <inheritdoc/>
    public bool HasGraphChanges() => _root.HasGraphChanges();

    /// <inheritdoc/>
    public IReadOnlyList<(string Table, int Key, bool IsRemoved)> RemovedItems() =>
        _root
            .GadgetNotes.RemovedItems.Select(note =>
                (EditModelOpGroups.Notes, note.NoteId!.Value, note.IsRemoved)
            )
            .ToList();

    /// <inheritdoc/>
    public IReadOnlyList<(string Table, int Key, bool Unchanged)> LiveRows() =>
        _root.IsRemoved
            ? []
            :
            [
                (EditModelOpGroups.Gadgets, _root.GadgetId!.Value, !_root.HasChanges),
                .. _root
                    .GadgetNotes.Where(note => !note.IsRemoved)
                    .Select(note =>
                        (EditModelOpGroups.Notes, note.NoteId!.Value, !note.HasChanges)
                    ),
            ];

    /// <summary>最初の行をストアへ書く（版はストアが刻む）</summary>
    private void Seed()
    {
        Put(
            new GadgetEntity
            {
                GadgetId = GadgetIdValue.Create(1),
                Name = NameValue.Create("s1"),
                RowVer = RowVerValue.Create(new byte[8]),
            }
        );

        foreach (var key in new[] { 10, 11 })
        {
            Put(
                new GadgetNoteEntity
                {
                    NoteId = NoteIdValue.Create(key),
                    GadgetId = GadgetIdValue.Create(1),
                    Note = NoteValue.Create("s" + key.ToString(CultureInfo.InvariantCulture)),
                    RowVer = RowVerValue.Create(new byte[8]),
                }
            );
        }
    }

    /// <summary>行を新しい行としてストアへ書く（読み込みのシードと同じ形）</summary>
    private void Put(EntityBaseCore entity)
    {
        entity.MarkAdded();
        _store.Put(entity);
    }

    /// <summary>ストアからガジェットのグラフを読み、全部を Unchanged にする</summary>
    private GadgetEntity Load()
    {
        var gadget = _store.Snapshot<GadgetEntity>().Single();

        foreach (var note in _store.Snapshot<GadgetNoteEntity>().OrderBy(note => note.NoteId.Value))
        {
            gadget.GadgetNotes.Add(note);
            note.MarkUnchanged();
        }

        gadget.MarkUnchanged();
        return gadget;
    }

    /// <summary>新しいノートの EditModel（ガジェット 1 の子）</summary>
    private static GadgetNoteEditModel NewNote(int key, string text)
    {
        var note = new GadgetNoteMapper().CreateEditModel();
        note.BindingNoteId = key.ToString(CultureInfo.InvariantCulture);
        note.BindingGadgetId = "1";
        note.BindingNote = text;
        return note;
    }
}

/// <summary>EditModel の操作の列の、コレクションの要素への手（版つきの世界のフィクスチャの型で当てる。フィクスチャごとに EditModelCollection の型が違うので、3 階層の世界の同じ関数を写す）</summary>
internal static class EditModelOpCollection
{
    /// <summary>BeginEdit と CancelEdit の間に入れる値（取り消されるので保存に出ない）</summary>
    public const string CancelledValue = "cancelled";

    /// <summary>手を当てる</summary>
    /// <param name="collection">対象を持つコレクション</param>
    /// <param name="target">対象</param>
    /// <param name="step">手</param>
    /// <param name="edit">比べる列へ値を入力する</param>
    /// <param name="input">入力の列（入力の手が書く文字列でない列）へ値を入力する</param>
    /// <param name="fresh">置き換えの新しい行を作る（キー）</param>
    public static void Apply<T>(
        EditModelCollection<T> collection,
        T target,
        EmStep step,
        Action<T, string> edit,
        Action<T, string> input,
        Func<int, T> fresh
    )
        where T : EditModelBaseCore
    {
        switch (step.Move)
        {
            case EmMove.Edit:
                edit(target, step.Value!);
                return;
            case EmMove.EditUnconvertible:
            case EmMove.EditUnpromoted:
                input(target, step.Value!);
                return;
            case EmMove.MarkRemoved:
                target.MarkRemoved();
                return;
            case EmMove.Remove:
                collection.Remove(target);
                return;
            case EmMove.Replace:
            {
                var index = collection.IndexOf(target);

                if (index < 0)
                {
                    throw new InvalidOperationException("置き換える対象がコレクションに無い");
                }

                collection[index] = fresh(step.FreshKey!.Value);
                return;
            }
            case EmMove.ReplaceWithSelf:
            {
                var index = collection.IndexOf(target);

                if (index < 0)
                {
                    throw new InvalidOperationException("置き直す対象がコレクションに無い");
                }

                collection[index] = target;
                return;
            }
            case EmMove.Restore:
                collection.Add(target);
                return;
            case EmMove.AddRangeRestore:
                collection.AddRange([target]);
                return;
            case EmMove.InsertRangeTwice:
                collection.InsertRange(0, [target, target]);
                return;
            case EmMove.MarkTargetAdded:
                target.MarkAdded();
                return;
            case EmMove.Clear:
                collection.Clear();
                return;
            case EmMove.BeginEditCancel:
                target.BeginEdit();
                edit(target, CancelledValue);
                target.CancelEdit();
                return;
            case EmMove.BeginRemoveCancel:
                target.BeginEdit();
                collection.Remove(target);
                target.CancelEdit();
                return;
            case EmMove.BeginMark:
                target.BeginEdit();
                target.MarkRemoved();
                return;
            case EmMove.CancelEdit:
                target.CancelEdit();
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(step), step.Move, null);
        }
    }
}

/// <summary>
/// 書く行ごとに <see cref="EmInjectedSaveFailure"/> を投げる（位置 F）か、書く行ごとに断る（位置 R）Before フック（失敗した保存を作る）
/// </summary>
/// <typeparam name="TEntity">実体の型</typeparam>
/// <param name="rejected">断るか（位置 R）</param>
internal sealed class ThrowingHook<TEntity>(bool rejected) : ISaveHook<TEntity>
    where TEntity : EntityBaseCore
{
    /// <inheritdoc/>
    public Task<SaveHookDecision> BeforeSaveAsync(
        TEntity entity,
        SaveOperation operation,
        CancellationToken cancellationToken = default
    ) => rejected ? FailingSave.Decline() : throw new EmInjectedSaveFailure();
}

/// <summary>位置 F・R の失敗した保存の流し方</summary>
internal static class FailingSave
{
    /// <summary>流している保存で、断るフックが呼ばれたかの印（保存の流れの中だけで見える）</summary>
    private static readonly AsyncLocal<System.Runtime.CompilerServices.StrongBox<bool>?> Declined =
        new();

    /// <summary>断る（位置 R のフックの答え。流している保存に、断るフックが呼ばれたと印を付ける）</summary>
    public static Task<SaveHookDecision> Decline()
    {
        if (Declined.Value is { } declined)
        {
            declined.Value = true;
        }

        return Task.FromResult(SaveHookDecision.Skip("rejected"));
    }

    /// <summary>
    /// 保存を流す（位置 R は全件必須の引数で流し、断りを <see cref="EmRejectedSaveFailure"/> に包む。位置 F は既定の引数）
    /// </summary>
    /// <remarks>位置 R でフックが断ったのに保存が投げずに終わったら、断りが飛ばしに化けたとして <see cref="InvalidOperationException"/> を投げる。</remarks>
    /// <param name="rejected">位置 R か</param>
    /// <param name="save">引数を受けて保存する関数</param>
    public static async Task RunAsync(bool rejected, Func<SaveOptions?, Task<SaveResult>> save)
    {
        var declined = new System.Runtime.CompilerServices.StrongBox<bool>();
        Declined.Value = declined;

        try
        {
            await save(rejected ? new SaveOptions { RequireAllOperations = true } : null);
        }
        catch (SaveOperationRejectedException ex) when (rejected)
        {
            throw new EmRejectedSaveFailure(ex);
        }

        if (declined.Value)
        {
            throw new InvalidOperationException(
                "the save returned although a hook declined an operation under RequireAllOperations"
            );
        }
    }
}

/// <summary>削除の行を飛ばし（false を返す）、書き込みは通す Before フック（段 3 の削除を飛ばす保存を作る）</summary>
/// <typeparam name="TEntity">実体の型</typeparam>
internal sealed class SkippingDeleteHook<TEntity> : ISaveHook<TEntity>
    where TEntity : EntityBaseCore
{
    /// <inheritdoc/>
    public Task<SaveHookDecision> BeforeSaveAsync(
        TEntity entity,
        SaveOperation operation,
        CancellationToken cancellationToken = default
    ) =>
        Task.FromResult(
            operation != SaveOperation.Delete ? SaveHookDecision.Proceed : SaveHookDecision.Skip()
        );
}
