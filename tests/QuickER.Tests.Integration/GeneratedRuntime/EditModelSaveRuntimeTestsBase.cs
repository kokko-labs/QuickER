using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.GeneratedConcurrencyFixture;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// EditModel で編集して保存し、マッパーの <c>AcceptSaved</c> で保存の結果を受け入れる流れを、実装先ごとに確かめる
/// テストの共通基底（ConcurrencyFixture＝rowversion 列・EditModel・Mapper・Save フック）
/// </summary>
/// <remarks>
/// <para>
/// 保存できた行は、版・DB が作った値・Save フックが書いた値を EditModel へ読み戻し、次の保存が正しい版で更新できる。
/// Save フックが飛ばした行は状態を残し、次の保存で試し直す。足してから削除の印を付けた子は保存に入らない。
/// </para>
/// <para>
/// 派生は、種を入れる処理と、<see cref="Hooks"/> を Save フックとして登録したリポジトリを用意するだけ。
/// 種は gadget 1「alpha」（メモ 10「first」・11「second」）と gadget 2「beta」（メモなし）。
/// </para>
/// </remarks>
public abstract class EditModelSaveRuntimeTestsBase
{
    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly GadgetMapper Mapper = new();

    /// <summary>派生が Save フックとして登録するフック（テストごとに振る舞いを決める）</summary>
    protected GadgetHooks Hooks { get; } = new();

    /// <summary>gadget のリポジトリ（リモート面＝どの実装先も持つ）</summary>
    protected abstract IGadgetRemoteRepository Gadgets { get; }

    /// <summary>メモのリポジトリ（リモート面）</summary>
    protected abstract IGadgetNoteRemoteRepository Notes { get; }

    /// <summary>フォルダのリポジトリ（リモート面。自分の表への外部キーと行バージョンを持つ）</summary>
    protected abstract IFolderRemoteRepository Folders { get; }

    /// <summary>保存先を空にして、種を入れる（<see cref="SeedAsync"/> を呼ぶ）</summary>
    protected abstract Task ResetAsync();

    /// <summary>gadget をメモつきで取得する</summary>
    protected abstract Task<GadgetEntity?> GetWithNotesAsync(int id);

    /// <summary>種を入れる（派生の <see cref="ResetAsync"/> が保存先を空にした後に呼ぶ）</summary>
    protected async Task SeedAsync()
    {
        await Gadgets.InsertAsync(NewGadget(1, "alpha"), Ct);
        await Gadgets.InsertAsync(NewGadget(2, "beta"), Ct);
        await Notes.InsertAsync(NewNote(10, 1, "first"), Ct);
        await Notes.InsertAsync(NewNote(11, 1, "second"), Ct);
    }

    private static GadgetEntity NewGadget(int id, string name) =>
        new() { GadgetId = GadgetIdValue.Create(id), Name = NameValue.Create(name) };

    private static GadgetNoteEntity NewNote(int noteId, int gadgetId, string note) =>
        new()
        {
            NoteId = NoteIdValue.Create(noteId),
            GadgetId = GadgetIdValue.Create(gadgetId),
            Note = NoteValue.Create(note),
        };

    /// <summary>キーと名前を打った新しい gadget</summary>
    protected static GadgetEditModel NewInput(int id, string name)
    {
        var editModel = Mapper.CreateEditModel();
        editModel.BindingGadgetId = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        editModel.BindingName = name;

        return editModel;
    }

    private async Task<string?> ReadNameAsync(int id) =>
        (await Gadgets.GetByIdAsync(GadgetIdValue.Create(id), Ct))?.Name.Value;

    /// <summary>保存先にメモの行があるか</summary>
    protected async Task<bool> NoteExistsAsync(int noteId) =>
        await Notes.GetByIdAsync(NoteIdValue.Create(noteId), Ct) is not null;

    [Fact(
        DisplayName = "EditModel の保存: 既存の行を AcceptSaved して続けて保存しても、2 回目が偽の競合にならない"
    )]
    public async Task ExistingRow_SecondSave_Succeeds()
    {
        await ResetAsync();
        var entity = (await Gadgets.GetByIdAsync(GadgetIdValue.Create(1), Ct))!;
        var editModel = Mapper.CreateEditModel(entity);

        editModel.BindingName = "first edit";
        Mapper.ApplyToEntity(editModel, entity, includeRemoved: true);
        await Gadgets.SaveAsync(entity, cancellationToken: Ct);
        Mapper.AcceptSaved(editModel, entity);

        editModel.RowState.Should().Be(RowState.Unchanged);
        editModel
            .RowVer!.Value.Should()
            .Equal(entity.RowVer!.Value, "保存で進んだ版が EditModel へ戻る");

        editModel.BindingName = "second edit";
        Mapper.ApplyToEntity(editModel, entity, includeRemoved: true);
        await Gadgets.SaveAsync(entity, cancellationToken: Ct);

        (await ReadNameAsync(1)).Should().Be("second edit");
    }

    [Fact(
        DisplayName = "EditModel の保存: 外部キーが輪になった自己参照の行を木で読み、続けて 2 回保存できる"
    )]
    public async Task SelfReferenceRing_LoadsAsTree_AndSavesTwice()
    {
        await ResetAsync();
        var mapper = new FolderMapper();

        for (var id = 1; id <= 3; id++)
        {
            await Folders.InsertAsync(
                new FolderEntity
                {
                    FolderId = FolderIdValue.Create(id),
                    Name = NameValue.Create("folder" + id),
                },
                Ct
            );
        }

        // 1 → 2 → 3 → 1 の輪を、外部キーの更新で作る
        for (var id = 1; id <= 3; id++)
        {
            var folder = (await Folders.GetByIdAsync(FolderIdValue.Create(id), Ct))!;
            folder.ParentId = FolderIdValue.Create(id == 1 ? 3 : id - 1);
            await Folders.UpdateAsync(folder, cancellationToken: Ct);
        }

        var rows = (await Folders.GetAllAsync(Ct)).ToDictionary(folder => folder.FolderId.Value);

        foreach (var row in rows.Values)
        {
            rows[row.ParentId!.Value].Folders.Add(row);
        }

        var root = mapper.CreateEditModel(rows[1]);
        root.Folders.Single().Folders.Single().Folders.Should().BeEmpty("輪は木で止まる");

        foreach (var round in new[] { "a", "b" })
        {
            root.BindingName = "first-" + round;
            root.Folders.Single().Folders.Single().BindingName = "last-" + round;
            var entity = mapper.CreateEntity(root, includeRemoved: true);
            await Folders.SaveAsync(entity, cancellationToken: Ct);
            mapper.AcceptSaved(root, entity);

            root.HasGraphChanges().Should().BeFalse("保存した行を受け入れた");
            (await Folders.GetAllAsync(Ct))
                .OrderBy(folder => folder.FolderId.Value)
                .Select(folder =>
                    $"{folder.FolderId.Value}<{folder.ParentId!.Value}:{folder.Name.Value}"
                )
                .Should()
                .Equal("1<3:first-" + round, "2<1:folder2", "3<2:last-" + round);
        }
    }

    [Fact(
        DisplayName = "EditModel の保存: 新しい行を AcceptSaved すると、作り直したエンティティで更新として保存できる"
    )]
    public async Task NewRow_SecondSave_UpdatesWithTheSavedVersion()
    {
        await ResetAsync();
        var editModel = NewInput(5, "new");

        var entity = Mapper.CreateEntity(editModel, includeRemoved: true);
        await Gadgets.SaveAsync(entity, cancellationToken: Ct);
        Mapper.AcceptSaved(editModel, entity);

        editModel.RowState.Should().Be(RowState.Unchanged);
        editModel.RowVer.Should().NotBeNull("保存で付いた版が EditModel へ戻る");

        editModel.BindingName = "renamed";
        await Gadgets.SaveAsync(
            Mapper.CreateEntity(editModel, includeRemoved: true),
            cancellationToken: Ct
        );

        (await ReadNameAsync(5)).Should().Be("renamed");
    }

    [Fact(
        DisplayName = "EditModel の保存: Save フックが飛ばした挿入は AcceptSaved の後も新しい行のまま残り、次の保存で入る"
    )]
    public async Task InsertSkippedByHook_StaysAddedAndIsRetried()
    {
        await ResetAsync();
        var editModel = NewInput(6, "skipped");
        Hooks.SkipInsertOfGadgets.Add(6);

        var entity = Mapper.CreateEntity(editModel, includeRemoved: true);
        await Gadgets.SaveAsync(entity, cancellationToken: Ct);
        Mapper.AcceptSaved(editModel, entity);

        editModel.RowState.Should().Be(RowState.Added, "フックが飛ばした行は保存されていない");
        (await ReadNameAsync(6)).Should().BeNull();

        Hooks.SkipInsertOfGadgets.Clear();
        await Gadgets.SaveAsync(
            Mapper.CreateEntity(editModel, includeRemoved: true),
            cancellationToken: Ct
        );

        (await ReadNameAsync(6)).Should().Be("skipped");
    }

    [Fact(
        DisplayName = "EditModel の保存: Save フックが飛ばした子の削除は、Remove でも MarkRemoved でも削除待ちのまま残る"
    )]
    public async Task ChildDeletionSkippedByHook_StaysPending()
    {
        await ResetAsync();
        var entity = (await GetWithNotesAsync(1))!;
        var editModel = Mapper.CreateEditModel(entity);
        var removed = editModel.GadgetNotes.Single(note => note.NoteId!.Value == 10);
        var marked = editModel.GadgetNotes.Single(note => note.NoteId!.Value == 11);
        editModel.GadgetNotes.Remove(removed);
        marked.MarkRemoved();
        Hooks.SkipDeleteOfNotes.UnionWith([10, 11]);

        Mapper.ApplyToEntity(editModel, entity, includeRemoved: true);
        await Gadgets.SaveAsync(entity, cancellationToken: Ct);
        Mapper.AcceptSaved(editModel, entity);

        editModel.GadgetNotes.RemovedItems.Should().Equal(removed);
        editModel.GadgetNotes.Should().Contain(marked);
        marked.IsRemoved.Should().BeTrue();
        (await NoteExistsAsync(10)).Should().BeTrue();
        (await NoteExistsAsync(11)).Should().BeTrue();

        // フックが通すようになれば、残っていた削除がそのまま保存される
        Hooks.SkipDeleteOfNotes.Clear();
        Mapper.ApplyToEntity(editModel, entity, includeRemoved: true);
        await Gadgets.SaveAsync(entity, cancellationToken: Ct);
        Mapper.AcceptSaved(editModel, entity);

        (await NoteExistsAsync(10)).Should().BeFalse();
        (await NoteExistsAsync(11)).Should().BeFalse();
        editModel.GadgetNotes.Should().BeEmpty();
        editModel.GadgetNotes.RemovedItems.Should().BeEmpty();
    }

    [Fact(
        DisplayName = "EditModel の保存: 足してから削除の印を付けた子は保存に入らず、AcceptSaved でコレクションから外れる"
    )]
    public async Task ChildAddedThenMarkedRemoved_IsLeftOutOfTheSave()
    {
        await ResetAsync();
        var entity = (await GetWithNotesAsync(1))!;
        var editModel = Mapper.CreateEditModel(entity);
        var added = new GadgetNoteMapper().CreateEditModel();
        editModel.GadgetNotes.Add(added);
        added.MarkRemoved();

        editModel.Validate().Should().BeTrue("削除の印の付いた行は検証の対象外");
        Mapper.ApplyToEntity(editModel, entity, includeRemoved: true);
        entity.GadgetNotes.Should().HaveCount(2, "足して消した子はエンティティのグラフに入らない");

        await Gadgets.SaveAsync(entity, cancellationToken: Ct);
        Mapper.AcceptSaved(editModel, entity);

        editModel.GadgetNotes.Should().NotContain(added);
        editModel.GadgetNotes.Should().HaveCount(2);
        (await NoteExistsAsync(10)).Should().BeTrue();
        (await NoteExistsAsync(11)).Should().BeTrue();
    }

    [Fact(
        DisplayName = "EditModel の保存: Before フックが書いた値は、AcceptSaved でエンティティから EditModel へ戻る"
    )]
    public async Task ValueWrittenByBeforeHook_ReachesTheEditModel()
    {
        await ResetAsync();
        var editModel = NewInput(8, "hooked");
        Hooks.InsertNameSuffix = "*";

        var entity = Mapper.CreateEntity(editModel, includeRemoved: true);
        await Gadgets.SaveAsync(entity, cancellationToken: Ct);
        Mapper.AcceptSaved(editModel, entity);

        editModel.Name!.Value.Should().Be(entity.Name.Value);
        editModel
            .BindingName.Should()
            .Be(entity.Name.Value, "入力の文字列も読み戻した値から作り直す");
        editModel.Name.Value.Should().Be("hooked*");
    }

    /// <summary>
    /// After フックが書き終えた行を直した保存：直した値が保存先に入り、エンティティの版は保存先の版と同じになる。版を取り違えると、
    /// 続く保存が偽の競合になる
    /// </summary>
    [Theory(
        DisplayName = "EditModel の保存: After フックが直した値は保存先に入り、AcceptSaved で EditModel へ戻り、続けて 2 回保存できる"
    )]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ValueWrittenByAfterHook_IsStoredAndTheNextSavesSucceed(bool newRow)
    {
        await ResetAsync();
        var id = newRow ? 9 : 1;
        var entity = newRow ? null : (await Gadgets.GetByIdAsync(GadgetIdValue.Create(id), Ct))!;
        var editModel = entity is null ? NewInput(id, "hooked") : Mapper.CreateEditModel(entity);
        Hooks.AfterNameSuffix = "+";

        foreach (var name in new[] { "first", "second", "third" })
        {
            editModel.BindingName = name;

            if (entity is null)
            {
                entity = Mapper.CreateEntity(editModel, includeRemoved: true);
            }
            else
            {
                Mapper.ApplyToEntity(editModel, entity, includeRemoved: true);
            }

            (await Gadgets.SaveAsync(entity, cancellationToken: Ct))
                .Count.Should()
                .Be(1, "書き直しは保存した行の数に数えない");
            Mapper.AcceptSaved(editModel, entity);

            var stored = (await Gadgets.GetByIdAsync(GadgetIdValue.Create(id), Ct))!;
            stored.Name.Value.Should().Be(name + "+", "After が直した値が保存先に入る");
            editModel.Name!.Value.Should().Be(name + "+");
            editModel.RowState.Should().Be(RowState.Unchanged);
            editModel.RowVer!.Value.Should().Equal(stored.RowVer.Value, "版は保存先の版と同じ");
        }
    }

    [Fact(
        DisplayName = "EditModel の保存: コレクションの AcceptSaved は、保存した行の版を戻し、削除した行の追跡を外す"
    )]
    public async Task Collection_AcceptSaved_ReadsBackVersionsAndReleasesDeletions()
    {
        await ResetAsync();
        var first = (await Gadgets.GetByIdAsync(GadgetIdValue.Create(1), Ct))!;
        var second = (await Gadgets.GetByIdAsync(GadgetIdValue.Create(2), Ct))!;
        var editModels = Mapper.CreateEditModels([first, second]);
        editModels[0].BindingName = "edited";
        editModels.Remove(editModels[1]);

        var entities = Mapper.CreateEntities(editModels, includeRemoved: true);
        await Gadgets.SaveAsync(entities, cancellationToken: Ct);
        Mapper.AcceptSaved(editModels, entities);

        editModels.Should().ContainSingle().Which.RowState.Should().Be(RowState.Unchanged);
        editModels.RemovedItems.Should().BeEmpty("削除は保存された");
        (await ReadNameAsync(2)).Should().BeNull();

        editModels[0].BindingName = "again";
        await Gadgets.SaveAsync(
            Mapper.CreateEntities(editModels, includeRemoved: true),
            cancellationToken: Ct
        );

        (await ReadNameAsync(1)).Should().Be("again");
    }

    [Fact(
        DisplayName = "EditModel の保存: 片方の一覧の保存で消した行は、もう片方の一覧の保存で戻らず、足し直すと子ごと入る"
    )]
    public async Task RowDeletedByOneList_DoesNotComeBackWithTheOther()
    {
        await ResetAsync();
        var first = (await GetWithNotesAsync(1))!;
        var second = (await GetWithNotesAsync(2))!;
        var all = Mapper.CreateEditModels([first, second]);
        var gone = all[0];
        var view = new EditModelCollection<GadgetEditModel>(all);

        view.Remove(gone);
        await SaveAndAcceptAsync(view);
        (await ReadNameAsync(1)).Should().BeNull();
        all.Should().Contain(gone);

        await SaveAndAcceptAsync(all);
        (await ReadNameAsync(1)).Should().BeNull("もう片方の一覧の保存は、消した行を戻さない");
        (await NoteExistsAsync(10)).Should().BeFalse();
        all.Should().NotContain(gone);

        // どちらの一覧からも去っているので、足し直すだけで新しい行になる
        all.Add(gone);
        gone.RowState.Should().Be(RowState.Added);
        await SaveAndAcceptAsync(all);
        (await ReadNameAsync(1)).Should().Be("alpha");
        (await NoteExistsAsync(10)).Should().BeTrue();
        (await NoteExistsAsync(11)).Should().BeTrue();
    }

    /// <summary>一覧を組み立てて保存し、受け入れる</summary>
    protected async Task SaveAndAcceptAsync(EditModelCollection<GadgetEditModel> list)
    {
        var entities = Mapper.CreateEntities(list, includeRemoved: true);
        await Gadgets.SaveAsync(entities, cancellationToken: Ct);
        Mapper.AcceptSaved(list, entities);
    }

    /// <summary>保存が書いた行の Entity への、<c>AcceptSaved</c> の前の触り方</summary>
    public enum RowTouch
    {
        /// <summary>触らない</summary>
        None,

        /// <summary>更新の印だけを付ける（列は変えない）</summary>
        MarkUpdated,

        /// <summary>列を変えて、更新の印を付ける</summary>
        EditColumn,

        /// <summary>削除の印を付ける</summary>
        MarkRemoved,

        /// <summary>挿入の印を付ける（保存先の行は、ほかの手が消した後）</summary>
        MarkAdded,
    }

    /// <summary>保存用に組み立てた後の、画面の側の行の触り方</summary>
    public enum ScreenEdit
    {
        /// <summary>触らない</summary>
        None,

        /// <summary>列を変える</summary>
        EditColumn,

        /// <summary>削除の印を付ける</summary>
        MarkRemoved,

        /// <summary>コレクションから外す（子だけ）</summary>
        TakeOff,

        /// <summary>コレクションから外し、受け入れの後に戻す（子だけ）</summary>
        TakeOffAndPutBack,
    }

    /// <summary>保存の後に触る形：新しい行か保存済みの行か × 根か子か × Entity の触り方 × 画面の側の触り方（コレクションから外すのは子だけ）× 次の保存の前に、ほかの手がその行を消すか（更新になる子だけ）</summary>
    public static TheoryData<bool, bool, RowTouch, ScreenEdit, bool> TouchedAfterSave()
    {
        var rows = new TheoryData<bool, bool, RowTouch, ScreenEdit, bool>();

        foreach (var newRow in new[] { true, false })
        {
            foreach (var asChild in new[] { true, false })
            {
                foreach (var touch in Enum.GetValues<RowTouch>())
                {
                    foreach (var screen in Enum.GetValues<ScreenEdit>())
                    {
                        if (
                            asChild
                            || screen is not (ScreenEdit.TakeOff or ScreenEdit.TakeOffAndPutBack)
                        )
                        {
                            rows.Add(newRow, asChild, touch, screen, false);
                        }

                        if (asChild && AcceptedState(touch, screen) == RowState.Updated)
                        {
                            rows.Add(newRow, asChild, touch, screen, true);
                        }
                    }
                }
            }
        }

        return rows;
    }

    [Theory(
        DisplayName = "EditModel の保存: 保存が書いた Entity と画面の行を AcceptSaved の前に触っても、書いた行として受け入れ、次の保存が触った分だけを書く"
    )]
    [MemberData(nameof(TouchedAfterSave))]
    public Task RowTouchedAfterSave_IsAcceptedAsWritten(
        bool newRow,
        bool asChild,
        RowTouch touch,
        ScreenEdit screen,
        bool deletedByOthers
    ) =>
        SaveTouchAcceptAndSaveAgainAsync(
            newRow,
            asChild,
            touch,
            screen,
            whileSaving: false,
            deletedByOthers
        );

    /// <summary>受け入れた後の行の状態（Entity の状態 × 画面の側の触り方。どちらの側でも消す印が勝ち、画面の値の編集は残る）</summary>
    private static RowState AcceptedState(RowTouch touch, ScreenEdit screen) =>
        (touch, screen) switch
        {
            (_, ScreenEdit.MarkRemoved or ScreenEdit.TakeOff) => RowState.Removed,
            // 外した行を戻すのは消す印の取り消しで、Entity の側の変更だけが残る。行は保存先にあるので、挿入の印も更新として残る
            (RowTouch.MarkRemoved or RowTouch.MarkAdded, ScreenEdit.TakeOffAndPutBack) =>
                RowState.Updated,
            (RowTouch.MarkRemoved, _) => RowState.Removed,
            (RowTouch.MarkAdded, _) => RowState.Added,
            (RowTouch.None, not ScreenEdit.EditColumn) => RowState.Unchanged,
            _ => RowState.Updated,
        };

    /// <summary>
    /// 1 行を編集して保存し、書かれた Entity と画面の行を触ってから受け入れ、もう 1 度保存する。書いた行を「フックが飛ばした行」と読むと、
    /// 新しい行は挿入し直し、保存済みの行は古い版で偽の競合になる。「削除を保存した行」と読むと、消していない行が保存先に残る
    /// </summary>
    /// <param name="newRow">新しい行か（偽は保存済みの行）</param>
    /// <param name="asChild">変更の無い gadget 1 の下のメモか（偽は根の gadget）</param>
    /// <param name="touch">Entity の触り方</param>
    /// <param name="screen">画面の側の触り方</param>
    /// <param name="whileSaving">保存の間（After フックの中）に触るか（偽は保存の後）</param>
    /// <param name="deletedByOthers">次の保存の前に、ほかの手がその行を保存先から消すか</param>
    protected async Task SaveTouchAcceptAndSaveAgainAsync(
        bool newRow,
        bool asChild,
        RowTouch touch,
        ScreenEdit screen,
        bool whileSaving,
        bool deletedByOthers = false
    )
    {
        await ResetAsync();
        var id =
            asChild ? (newRow ? 12 : 10)
            : newRow ? 5
            : 1;
        var (root, note) = await EditedRowAsync(id, newRow, asChild);
        EditModelBaseCore row = asChild ? note! : root;
        var entity = Mapper.CreateEntity(root, includeRemoved: true);
        var noteEntity = entity.GadgetNotes.SingleOrDefault(item => item.NoteId.Value == id);
        EntityBaseCore written = asChild ? noteEntity! : entity;

        void Touch()
        {
            switch (touch)
            {
                case RowTouch.MarkUpdated:
                    written.MarkUpdated();
                    break;
                case RowTouch.EditColumn when noteEntity is not null:
                    noteEntity.Note = NoteValue.Create("touched");
                    noteEntity.MarkUpdated();
                    break;
                case RowTouch.EditColumn:
                    entity.Name = NameValue.Create("touched");
                    entity.MarkUpdated();
                    break;
                case RowTouch.MarkRemoved:
                    written.MarkRemoved();
                    break;
                case RowTouch.MarkAdded:
                    written.MarkAdded();
                    break;
            }

            switch (screen)
            {
                case ScreenEdit.EditColumn when note is not null:
                    note.BindingNote = "screen";
                    break;
                case ScreenEdit.EditColumn:
                    root.BindingName = "screen";
                    break;
                case ScreenEdit.MarkRemoved:
                    row.MarkRemoved();
                    break;
                case ScreenEdit.TakeOff:
                case ScreenEdit.TakeOffAndPutBack:
                    root.GadgetNotes.Remove(note!);
                    break;
            }
        }

        Hooks.WhileSaving = whileSaving ? Touch : null;
        await Gadgets.SaveAsync(entity, cancellationToken: Ct);
        Hooks.WhileSaving = null;

        if (!whileSaving)
        {
            Touch();
        }

        var saved = (await ReadRowAsync(id, asChild))!.Value;
        saved.Value.Should().Be("edited", "1 回目の保存は、触る前の値を書く");

        Mapper.AcceptSaved(root, entity);

        root.GadgetNotes.RemovedItems.Should()
            .HaveCount(screen is ScreenEdit.TakeOff or ScreenEdit.TakeOffAndPutBack ? 1 : 0);

        if (screen == ScreenEdit.TakeOffAndPutBack)
        {
            root.GadgetNotes.Add(note!);
        }

        var state = AcceptedState(touch, screen);
        var expected =
            screen == ScreenEdit.EditColumn ? "screen"
            : touch == RowTouch.EditColumn ? "touched"
            : "edited";

        row.RowState.Should().Be(state);
        (asChild ? note!.Note!.Value : root.Name!.Value).Should().Be(expected);
        (asChild ? note!.RowVer : root.RowVer)!
            .Value.Should()
            .Equal(saved.RowVer, "保存が進めた版を読み戻す");

        if (state == RowState.Added)
        {
            // 挿入の印は、保存先に無い行を入れ直すときに付ける
            await DeleteRowAsync(id, asChild);
        }

        var again = Mapper.CreateEntity(root, includeRemoved: true);

        if (deletedByOthers)
        {
            // 更新のつもりの行が無くなっていれば、挿入し直さずに断る
            await DeleteRowAsync(id, asChild);
            AssertMissingRow(
                await Record.ExceptionAsync(() => Gadgets.SaveAsync(again, cancellationToken: Ct))
            );
            (await ReadRowAsync(id, asChild)).Should().BeNull("断った保存は何も書かない");
            return;
        }

        (await Gadgets.SaveAsync(again, cancellationToken: Ct))
            .Count.Should()
            .Be(state == RowState.Unchanged ? 0 : 1, "触った 1 行だけを書く");
        Mapper.AcceptSaved(root, again);

        (await ReadRowAsync(id, asChild))
            ?.Value.Should()
            .Be(state == RowState.Removed ? null : expected);
        (await ReadRowAsync(id, asChild)).HasValue.Should().Be(state != RowState.Removed);
        root.GadgetNotes.RemovedItems.Should().BeEmpty();

        if (state != RowState.Removed || asChild)
        {
            root.HasGraphChanges().Should().BeFalse("2 回目の保存で全部書いた");
        }
    }

    /// <summary>値を <c>edited</c> に変えた 1 行（根の gadget か、変更の無い gadget 1 の下のメモ）を持つ画面を作る</summary>
    private async Task<(GadgetEditModel Root, GadgetNoteEditModel? Note)> EditedRowAsync(
        int id,
        bool newRow,
        bool asChild
    )
    {
        if (!asChild)
        {
            var gadget = newRow
                ? NewInput(id, "edited")
                : Mapper.CreateEditModel(
                    (await Gadgets.GetByIdAsync(GadgetIdValue.Create(id), Ct))!
                );
            gadget.BindingName = "edited";

            return (gadget, null);
        }

        var root = Mapper.CreateEditModel((await GetWithNotesAsync(1))!);
        var note = root.GadgetNotes.SingleOrDefault(item => item.NoteId!.Value == id);

        if (note is null)
        {
            note = new GadgetNoteMapper().CreateEditModel();
            note.BindingNoteId = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            note.BindingGadgetId = "1";
            root.GadgetNotes.Add(note);
        }

        note.BindingNote = "edited";

        return (root, note);
    }

    /// <summary>保存先のメモか gadget の値と版を読む（無ければ null）</summary>
    private async Task<(string Value, byte[] RowVer)?> ReadRowAsync(int id, bool asChild)
    {
        if (asChild)
        {
            return await Notes.GetByIdAsync(NoteIdValue.Create(id), Ct) is { } note
                ? (note.Note.Value, note.RowVer.Value)
                : null;
        }

        return await Gadgets.GetByIdAsync(GadgetIdValue.Create(id), Ct) is { } gadget
            ? (gadget.Name.Value, gadget.RowVer.Value)
            : null;
    }

    private Task<bool> DeleteRowAsync(int id, bool asChild) =>
        asChild
            ? Notes.DeleteAsync(NoteIdValue.Create(id), Ct)
            : Gadgets.DeleteAsync(GadgetIdValue.Create(id), Ct);

    /// <summary>同じ Entity の 2 回目の保存が、1 回目に書いたメモをどう扱うか</summary>
    public enum SecondSave
    {
        /// <summary>子を歩かない（<c>CascadeSave = false</c>）</summary>
        WithoutChildren,

        /// <summary>Save フックがメモを飛ばす</summary>
        Skipped,

        /// <summary>書く前に失敗する</summary>
        Failed,

        /// <summary>メモを消す</summary>
        Deleted,

        /// <summary>親の gadget を、下のメモごと消す</summary>
        DeletedWithParent,
    }

    /// <summary>新しいメモか保存済みのメモか × 2 回目の保存がそのメモをどう扱うか</summary>
    public static MatrixTheoryData<bool, SecondSave> SavedTwice() =>
        new([true, false], Enum.GetValues<SecondSave>());

    /// <summary>
    /// 組み立てた Entity を受け入れずに 2 回保存する。2 回目がメモを書かなくても、1 回目に書いたことを忘れず、
    /// その後にメモの Entity へ入れた変更を次の保存へ残す（忘れると、新しい行は挿入し直し、保存済みの行は古い版で偽の競合になる）
    /// </summary>
    [Theory(
        DisplayName = "EditModel の保存: 同じ Entity を 2 回保存してから受け入れても、1 回目に書いた子の版と、その後の変更を失わない"
    )]
    [MemberData(nameof(SavedTwice))]
    public async Task SameEntitySavedTwice_KeepsWhatTheFirstSaveWrote(
        bool newRow,
        SecondSave second
    )
    {
        await ResetAsync();
        var id = newRow ? 12 : 10;
        var (root, note) = await EditedRowAsync(id, newRow, asChild: true);
        var entity = Mapper.CreateEntity(root, includeRemoved: true);
        var noteEntity = entity.GadgetNotes.Single(item => item.NoteId.Value == id);
        await Gadgets.SaveAsync(entity, cancellationToken: Ct);
        var saved = (await ReadRowAsync(id, asChild: true))!.Value;

        noteEntity.Note = NoteValue.Create("touched");
        noteEntity.MarkUpdated();
        entity.Name = NameValue.Create("renamed");
        entity.MarkUpdated();

        switch (second)
        {
            case SecondSave.WithoutChildren:
                await Gadgets.SaveAsync(entity, new SaveOptions { CascadeSave = false }, Ct);
                break;
            case SecondSave.Skipped:
                Hooks.BeforeNote = static _ => SaveHookDecision.Skip();
                await Gadgets.SaveAsync(entity, cancellationToken: Ct);
                break;
            case SecondSave.Failed:
                Hooks.BeforeNote = static _ => throw new InvalidOperationException("stop");
                (
                    await Record.ExceptionAsync(() =>
                        Gadgets.SaveAsync(entity, cancellationToken: Ct)
                    )
                )
                    .Should()
                    .NotBeNull();
                break;
            case SecondSave.Deleted:
                noteEntity.MarkRemoved();
                await Gadgets.SaveAsync(entity, cancellationToken: Ct);
                break;
            case SecondSave.DeletedWithParent:
                entity.MarkRemoved();
                await Gadgets.SaveAsync(entity, cancellationToken: Ct);
                break;
        }

        Hooks.BeforeNote = null;
        var deleted = second is SecondSave.Deleted or SecondSave.DeletedWithParent;
        noteEntity.IsKeptBySave.Should().Be(!deleted, "消した保存だけが、1 回目の印を変える");
        Mapper.AcceptSaved(root, entity);

        if (deleted)
        {
            note!.RowState.Should().Be(RowState.Added, "保存が消した行なので、入れ直す行になる");
        }
        else
        {
            note!.RowState.Should().Be(RowState.Updated);
            note.Note!.Value.Should().Be("touched");
            note.RowVer!.Value.Should().Equal(saved.RowVer);
        }

        // 同じ Entity へ組み立て直すと、前の保存の印は残らない
        Mapper.ApplyToEntity(root, entity, includeRemoved: true);
        entity.IsKeptBySave.Should().BeNull();
        entity.GadgetNotes.Should().OnlyContain(item => item.IsKeptBySave == null);
        await Gadgets.SaveAsync(entity, cancellationToken: Ct);
        Mapper.AcceptSaved(root, entity);

        (await ReadRowAsync(id, asChild: true))!
            .Value.Value.Should()
            .Be(deleted ? "edited" : "touched");
        (await ReadNameAsync(1))
            .Should()
            .Be(second == SecondSave.DeletedWithParent ? "alpha" : "renamed");
        root.HasGraphChanges().Should().BeFalse();
    }

    /// <summary>Save フックが、同じ保存のメモに付ける印</summary>
    public enum HookMark
    {
        /// <summary>書いたメモに、After が消す印を付ける</summary>
        WrittenThenRemoved,

        /// <summary>変更なしのメモを、gadget の Before が更新して書かせ、After が消す印を付ける</summary>
        UpdatedByBeforeThenRemoved,

        /// <summary>変更なしのメモを、gadget の Before が更新して書かせ、保存の後に Entity を変える</summary>
        UpdatedByBeforeThenTouched,

        /// <summary>変更なしで書かなかったメモに、gadget の After が消す印を付ける</summary>
        NotWrittenThenRemoved,
    }

    /// <summary>フックの印の付け方の全部</summary>
    public static TheoryData<HookMark> HookMarks() => [.. Enum.GetValues<HookMark>()];

    /// <summary>
    /// 消す印はフックが付けたもので、保存はメモを消していない。画面の行も消す印になり、次の保存がその版で消す
    /// </summary>
    [Theory(
        DisplayName = "EditModel の保存: Save フックが同じ保存のメモに付けた印は、画面の行へ届き、次の保存がそのとおりに書く"
    )]
    [MemberData(nameof(HookMarks))]
    public async Task RowMarkedByHook_IsAcceptedWithItsMark(HookMark mark)
    {
        await ResetAsync();
        var root = Mapper.CreateEditModel((await GetWithNotesAsync(1))!);
        var note = root.GadgetNotes.Single(item => item.NoteId!.Value == 10);
        root.BindingName = "edited";

        if (mark == HookMark.WrittenThenRemoved)
        {
            note.BindingNote = "edited";
        }

        var entity = Mapper.CreateEntity(root, includeRemoved: true);

        static GadgetNoteEntity NoteOf(GadgetEntity gadget) =>
            gadget.GadgetNotes.Single(item => item.NoteId.Value == 10);

        Hooks.BeforeGadget = mark
            is HookMark.UpdatedByBeforeThenRemoved
                or HookMark.UpdatedByBeforeThenTouched
            ? static gadget =>
            {
                NoteOf(gadget).Note = NoteValue.Create("hooked");
                NoteOf(gadget).MarkUpdated();
            }
            : null;
        Hooks.AfterGadget =
            mark == HookMark.UpdatedByBeforeThenTouched
                ? null
                : static gadget => NoteOf(gadget).MarkRemoved();
        await Gadgets.SaveAsync(entity, cancellationToken: Ct);
        Hooks.BeforeGadget = null;
        Hooks.AfterGadget = null;

        if (mark == HookMark.UpdatedByBeforeThenTouched)
        {
            NoteOf(entity).Note = NoteValue.Create("touched");
            NoteOf(entity).MarkUpdated();
        }

        var saved = (await ReadRowAsync(10, asChild: true))!.Value;
        saved
            .Value.Should()
            .Be(
                mark switch
                {
                    HookMark.WrittenThenRemoved => "edited",
                    HookMark.NotWrittenThenRemoved => "first",
                    _ => "hooked",
                }
            );

        Mapper.AcceptSaved(root, entity);

        var touched = mark == HookMark.UpdatedByBeforeThenTouched;
        note.RowState.Should().Be(touched ? RowState.Updated : RowState.Removed);
        note.RowVer!.Value.Should().Equal(saved.RowVer);

        var again = Mapper.CreateEntity(root, includeRemoved: true);
        (await Gadgets.SaveAsync(again, cancellationToken: Ct)).Count.Should().Be(1);
        Mapper.AcceptSaved(root, again);

        (await ReadRowAsync(10, asChild: true))?.Value.Should().Be(touched ? "touched" : null);
        (await NoteExistsAsync(10)).Should().Be(touched);
        root.HasGraphChanges().Should().BeFalse();
    }

    /// <summary>gadget の Before がメモの印を外して書かせず、After が付け直す印：新しいメモか保存済みのメモか × 付け直す印</summary>
    public static MatrixTheoryData<bool, RowState> MarkedAgain() =>
        new([true, false], [RowState.Added, RowState.Updated, RowState.Removed]);

    /// <summary>
    /// 保存が書かなかったメモも、画面の行は Entity の印のとおりになる。次の保存の結果は印のとおりで、
    /// 保存先に無いメモの更新と、保存先にあるメモの挿入は断られる（無い行の削除は、することが無いので通る）
    /// </summary>
    [Theory(
        DisplayName = "EditModel の保存: Save フックが印を外して書かせず、付け直したメモは、付け直した印のまま受け入れ、次の保存がその印で書く"
    )]
    [MemberData(nameof(MarkedAgain))]
    public async Task RowMarkedAgainWithoutBeingWritten_KeepsTheMark(bool newRow, RowState mark)
    {
        await ResetAsync();
        var id = newRow ? 12 : 10;
        var (root, note) = await EditedRowAsync(id, newRow, asChild: true);
        root.BindingName = "renamed";
        var entity = Mapper.CreateEntity(root, includeRemoved: true);
        GadgetNoteEntity NoteOf(GadgetEntity gadget) =>
            gadget.GadgetNotes.Single(item => item.NoteId.Value == id);

        Hooks.BeforeGadget = gadget => NoteOf(gadget).MarkUnchanged();
        Hooks.AfterGadget = gadget => NoteOf(gadget).RowState = mark;
        (await Gadgets.SaveAsync(entity, cancellationToken: Ct)).Count.Should().Be(1);
        Hooks.BeforeGadget = null;
        Hooks.AfterGadget = null;
        (await ReadRowAsync(id, asChild: true))
            ?.Value.Should()
            .Be(newRow ? null : "first", "gadget だけを書く");

        Mapper.AcceptSaved(root, entity);

        note!.RowState.Should().Be(mark);
        note.Note!.Value.Should().Be("edited");

        var again = Mapper.CreateEntity(root, includeRemoved: true);
        var failure = await Record.ExceptionAsync(() =>
            Gadgets.SaveAsync(again, cancellationToken: Ct)
        );
        var stored = (await ReadRowAsync(id, asChild: true))?.Value;

        switch (newRow, mark)
        {
            case (true, RowState.Added):
            case (false, RowState.Updated):
                failure.Should().BeNull();
                stored.Should().Be("edited");
                break;
            case (true, RowState.Removed) when RefusesMissingDeletion:
                AssertMissingRow(failure);
                stored.Should().BeNull();
                break;
            case (_, RowState.Removed):
                failure.Should().BeNull();
                stored.Should().BeNull();
                break;
            case (false, _):
                failure.Should().NotBeNull("保存先にある行の挿入は、主キーの重複になる");
                failure.Should().NotBeOfType<SaveConflictException>();
                stored.Should().Be("first");
                break;
            default:
                failure
                    .Should()
                    .BeOfType<SaveConflictException>("保存先に無い行の更新は、行が無い競合になる")
                    .Which.Reason.Should()
                    .Be(SaveConflictReason.NotFound);
                stored.Should().BeNull();
                break;
        }
    }

    /// <summary>保存が「残した」と答える行の形（gadget 1・メモ 10・gadget 2 と、その下のメモ 12）</summary>
    public enum KeptShape
    {
        /// <summary>変更のある根と、変更の無い根を 1 度に保存する</summary>
        UnchangedRoot,

        /// <summary>根だけを保存する（<c>CascadeSave = false</c>）</summary>
        WithoutCascadeSave,

        /// <summary>gadget 2 を、下の新しいメモを残して消す（<c>CascadeDelete = false</c>）</summary>
        WithoutCascadeDelete,

        /// <summary>gadget 2 を、下の新しいメモごと消す</summary>
        CascadeDelete,

        /// <summary>メモの更新をフックが飛ばす</summary>
        SkippedNote,
    }

    /// <summary>形 × 前の保存の印（まだ分からない・消した・残した）</summary>
    public static MatrixTheoryData<KeptShape, bool?> KeptShapes() =>
        new(Enum.GetValues<KeptShape>(), [null, false, true]);

    /// <summary>
    /// 書いた行は「残した」、消した行は「消した」にし、飛ばした行・歩かなかった行の印は前の保存のままにする。
    /// 書かずに残した行は「残した」にするが、前の保存が消した行だけは「消した」のままにする
    /// </summary>
    [Theory(
        DisplayName = "EditModel の保存: 保存は歩いた行に「残した」か「消した」の印を付け、書いていない行の「消した」は変えない"
    )]
    [MemberData(nameof(KeptShapes))]
    public async Task KeptMark_TellsTheRowsTheSaveReached(KeptShape shape, bool? markedBefore)
    {
        await ResetAsync();
        var kept = (await GetWithNotesAsync(1))!;
        var note = kept.GadgetNotes.Single(item => item.NoteId.Value == 10);
        var other = (await Gadgets.GetByIdAsync(GadgetIdValue.Create(2), Ct))!;
        var below = NewNote(12, 2, "below");
        kept.MarkUpdated();
        var options = new SaveOptions
        {
            CascadeSave = shape != KeptShape.WithoutCascadeSave,
            CascadeDelete = shape != KeptShape.WithoutCascadeDelete,
        };

        switch (shape)
        {
            case KeptShape.WithoutCascadeDelete:
            case KeptShape.CascadeDelete:
                below.MarkAdded();
                other.GadgetNotes.Add(below);
                other.MarkRemoved();
                break;
            case KeptShape.SkippedNote:
                note.MarkUpdated();
                Hooks.BeforeNote = static _ => SaveHookDecision.Skip();
                break;
        }

        EntityBaseCore[] rows = [kept, note, other, below];

        foreach (var row in rows)
        {
            row.IsKeptBySave = markedBefore;
        }

        await Gadgets.SaveAsync([kept, other], options, Ct);
        Hooks.BeforeNote = null;

        // 順に gadget 1（書いた）・メモ 10（変更なし）・gadget 2・メモ 12
        var before = markedBefore;
        var unwritten = markedBefore ?? true;
        bool?[] expected = shape switch
        {
            KeptShape.UnchangedRoot => [true, unwritten, before, before],
            KeptShape.WithoutCascadeSave => [true, before, before, before],
            KeptShape.WithoutCascadeDelete => [true, unwritten, false, before],
            KeptShape.CascadeDelete => [true, unwritten, false, false],
            _ => [true, before, before, before],
        };
        rows.Select(row => row.IsKeptBySave).Should().Equal(expected);
    }

    /// <summary>保存が消す行の置き場所</summary>
    public enum DeletedPlace
    {
        /// <summary>根の gadget</summary>
        Root,

        /// <summary>根の gadget の削除と一緒に消えるメモ</summary>
        NoteBelowRoot,

        /// <summary>消す印を付けて、コレクションに残したメモ</summary>
        MarkedNote,

        /// <summary>コレクションから外したメモ</summary>
        TakenOffNote,

        /// <summary>コレクションから外し、保存の後・受け入れの前に戻したメモ</summary>
        PutBackNote,

        /// <summary>コレクションから外し、保存の後・受け入れの前に別の gadget へ移して、消す印を付けたメモ</summary>
        MovedAndMarkedNote,
    }

    /// <summary>置き場所 × 保存の後に Entity へ付け直す印（Removed は外さない＝対照）</summary>
    public static MatrixTheoryData<DeletedPlace, RowState> UndoneDeletions() =>
        new(
            Enum.GetValues<DeletedPlace>(),
            [RowState.Removed, RowState.Unchanged, RowState.Updated, RowState.Added]
        );

    /// <summary>
    /// 保存が行を消したことは、Entity の印を後から外しても変わらない。残した行と読むと、コレクションへ戻したメモが、
    /// 保存先に無いまま「変更なし」で画面に残り、次の保存も書かない
    /// </summary>
    [Theory(
        DisplayName = "EditModel の保存: 保存が消した行は、受け入れの前に Entity の消す印を外しても、消えた行として受け入れる"
    )]
    [MemberData(nameof(UndoneDeletions))]
    public async Task DeletionUndoneOnEntity_IsStillAcceptedAsDeleted(
        DeletedPlace place,
        RowState markedAs
    )
    {
        await ResetAsync();
        var root = Mapper.CreateEditModel((await GetWithNotesAsync(1))!);
        var other = Mapper.CreateEditModel((await GetWithNotesAsync(2))!);
        var notes = root.GadgetNotes.Count;
        var note = root.GadgetNotes.Single(item => item.NoteId!.Value == 10);
        var rootDeleted = place is DeletedPlace.Root or DeletedPlace.NoteBelowRoot;
        var putBack = place == DeletedPlace.PutBackNote;

        if (rootDeleted)
        {
            root.MarkRemoved();
        }
        else if (place == DeletedPlace.MarkedNote)
        {
            note.MarkRemoved();
        }
        else
        {
            root.GadgetNotes.Remove(note);
        }

        var entity = Mapper.CreateEntity(root, includeRemoved: true);
        EntityBaseCore deleted =
            place == DeletedPlace.Root
                ? entity
                : entity.GadgetNotes.Single(item => item.NoteId.Value == 10);
        await Gadgets.SaveAsync(entity, cancellationToken: Ct);
        deleted.RowState = markedAs;

        if (putBack)
        {
            root.GadgetNotes.Add(note);
        }

        if (place == DeletedPlace.MovedAndMarkedNote)
        {
            MoveOnScreen(note, TakenOffRow.Moved, root, other);
            note.MarkRemoved();
        }

        Mapper.AcceptSaved(root, entity);

        other.GadgetNotes.Contains(note).Should().BeFalse("保存先に無い行に、消すものは無い");
        root.RowState.Should().Be(rootDeleted ? RowState.Removed : RowState.Unchanged);
        root.GadgetNotes.RemovedItems.Should().BeEmpty();
        root.GadgetNotes.Contains(note).Should().Be(rootDeleted || putBack);

        if (putBack)
        {
            note.RowState.Should().Be(RowState.Added, "保存先に無い行を画面へ戻した");
        }

        // 画面へ戻さなければ、書くものは残っていない（更新の印へ外していても、行が無い競合にならない）。
        // 消した根は Removed のまま残るが、もう無い行の削除は送らないので、無い行の削除を断る実装先も断らない
        await SaveAndAcceptAsync(root, expected: putBack ? 1 : 0);

        (await NoteExistsAsync(10)).Should().Be(putBack);
        (await ReadRowAsync(1, asChild: false)).HasValue.Should().Be(!rootDeleted);

        if (rootDeleted)
        {
            // 根を戻すと、一緒に消えた行ごと挿入し直す
            root.MarkAdded();
            await SaveAndAcceptAsync(root, expected: 1 + notes);
            (await NoteExistsAsync(10)).Should().BeTrue();
        }
    }

    private async Task SaveAndAcceptAsync(GadgetEditModel root, int expected)
    {
        var entity = Mapper.CreateEntity(root, includeRemoved: true);
        (await Gadgets.SaveAsync(entity, cancellationToken: Ct)).Count.Should().Be(expected);
        Mapper.AcceptSaved(root, entity);
    }

    /// <summary>コレクションから外したメモを 1 つだけ保存して消した後、根を保存する前に行へ呼ぶ口</summary>
    public enum RowSettled
    {
        /// <summary>何も呼ばない</summary>
        None,

        /// <summary>行自身の <c>AcceptChanges()</c></summary>
        AcceptChanges,

        /// <summary>行だけのマッパーの <c>AcceptSaved</c></summary>
        AcceptSaved,

        /// <summary>行自身の <c>MarkUnchanged()</c></summary>
        MarkUnchanged,

        /// <summary>行自身の <c>MarkAdded()</c></summary>
        MarkAdded,
    }

    /// <summary>行の受け入れ方 × 外したメモの画面での扱い（受け入れない口は、外したままの形だけ）</summary>
    /// <remarks>
    /// 受け入れずに画面へ戻した行は、消えたことを知らされていないので、店に無いまま変更なしになる。保存の結果を受け入れない使い方の
    /// 答えなので、ここでは流さない。
    /// </remarks>
    public static TheoryData<RowSettled, TakenOffRow> RowsSavedAlone()
    {
        var rows = new TheoryData<RowSettled, TakenOffRow>();

        foreach (var settled in Enum.GetValues<RowSettled>())
        {
            foreach (var screen in Enum.GetValues<TakenOffRow>())
            {
                if (
                    screen == TakenOffRow.Left
                    || settled is RowSettled.AcceptChanges or RowSettled.AcceptSaved
                )
                {
                    rows.Add(settled, screen);
                }
            }
        }

        return rows;
    }

    /// <summary>
    /// 外したメモを 1 つだけ保存して消してから、行の側で受け入れる形。受け入れた行の削除はもう済んでいるので、根の次の保存は
    /// 消しに行かず、画面へ戻せば挿入する。受け入れない口では削除の予定が残り、無い行の削除を断る実装先だけが断る
    /// </summary>
    [Theory(
        DisplayName = "EditModel の保存: 外したメモを 1 つだけ保存して消し、行の側で受け入れると、根の次の保存は消しに行かず、戻せば挿入する"
    )]
    [MemberData(nameof(RowsSavedAlone))]
    public async Task RemovedRowSavedAlone_IsSettledByItsOwnAcceptance(
        RowSettled settled,
        TakenOffRow screen
    )
    {
        await ResetAsync();
        var root = Mapper.CreateEditModel((await GetWithNotesAsync(1))!);
        var other = Mapper.CreateEditModel((await GetWithNotesAsync(2))!);
        var note = root.GadgetNotes.Single(item => item.NoteId!.Value == 10);
        root.GadgetNotes.Remove(note);
        var noteMapper = new GadgetNoteMapper();
        var noteEntity = noteMapper.CreateEntity(note, includeRemoved: true);
        (await Notes.SaveAsync(noteEntity, cancellationToken: Ct)).Count.Should().Be(1);
        (await NoteExistsAsync(10)).Should().BeFalse();

        switch (settled)
        {
            case RowSettled.AcceptChanges:
                note.AcceptChanges();
                break;
            case RowSettled.AcceptSaved:
                noteMapper.AcceptSaved(note, noteEntity);
                break;
            case RowSettled.MarkUnchanged:
                note.MarkUnchanged();
                break;
            case RowSettled.MarkAdded:
                note.MarkAdded();
                break;
        }

        var accepted = settled is RowSettled.AcceptChanges or RowSettled.AcceptSaved;
        note.RowState.Should().Be(RowState.Removed);
        root.GadgetNotes.RemovedItems.Should().HaveCount(accepted ? 0 : 1);

        MoveOnScreen(note, screen, root, other);

        if (!accepted)
        {
            var failure = await Record.ExceptionAsync(() =>
                Gadgets.SaveAsync(
                    Mapper.CreateEntity(root, includeRemoved: true),
                    cancellationToken: Ct
                )
            );

            if (RefusesMissingDeletion)
            {
                AssertMissingRow(failure);
            }
            else
            {
                failure.Should().BeNull();
            }

            (await NoteExistsAsync(10)).Should().BeFalse();
            return;
        }

        await SaveAndAcceptAsync(root, expected: screen == TakenOffRow.PutBack ? 1 : 0);
        await SaveAndAcceptAsync(other, expected: screen == TakenOffRow.Moved ? 1 : 0);
        (await NoteExistsAsync(10)).Should().Be(screen != TakenOffRow.Left);
        root.HasGraphChanges().Should().BeFalse();
        other.HasGraphChanges().Should().BeFalse();
    }

    /// <summary>新しい gadget のキーを打ってあるか × 捨てた側の一覧を先に保存するか</summary>
    public static MatrixTheoryData<bool, bool> DiscardedMoves() =>
        new([true, false], [true, false]);

    /// <summary>
    /// 保存済みのメモを新しい gadget へ移してから、その gadget を保存せずに捨てる形。メモの削除は元の gadget の保存に、読んだときの版と一緒に入り、
    /// 捨てた側の一覧の保存は何も書かない
    /// </summary>
    [Theory(
        DisplayName = "EditModel の保存: 保存済みのメモを新しい gadget へ移して捨てると、元の gadget の保存だけがメモを消す"
    )]
    [MemberData(nameof(DiscardedMoves))]
    public async Task RowMovedToDiscardedNewParent_IsDeletedByItsStoredParent(
        bool keyTyped,
        bool discardedFirst
    )
    {
        await ResetAsync();
        var home = Mapper.CreateEditModels([(await GetWithNotesAsync(1))!]);
        var screen = new EditModelCollection<GadgetEditModel>();
        var created = keyTyped ? NewInput(9, "discarded") : Mapper.CreateEditModel();
        created.IsAdded.Should().BeTrue();
        screen.Add(created);

        var note = home[0].GadgetNotes.Single(item => item.NoteId!.Value == 10);
        home[0].GadgetNotes.Remove(note);

        if (keyTyped)
        {
            note.BindingGadgetId = "9";
        }

        created.GadgetNotes.Add(note);
        screen.Remove(created);

        if (discardedFirst)
        {
            await SaveAndAcceptAsync(screen);
            (await NoteExistsAsync(10)).Should().BeTrue("捨てた側はメモを消さない");
        }

        await SaveAndAcceptAsync(home);
        (await NoteExistsAsync(10)).Should().BeFalse("元の gadget の保存がメモを消す");
        (await NoteExistsAsync(11)).Should().BeTrue();
        (await ReadNameAsync(9)).Should().BeNull();
        home.HasChanges.Should().BeFalse();
        screen.HasChanges.Should().BeFalse();

        home[0].BindingName = "again";
        await SaveAndAcceptAsync(home);
        (await ReadNameAsync(1)).Should().Be("again");
    }

    /// <summary>消した gadget を画面に残したまま編集するか × 全件必須の保存か</summary>
    public static MatrixTheoryData<bool, bool> DeletedRootsSavedAgain() =>
        new([false, true], [false, true]);

    /// <summary>
    /// 削除を保存して受け入れた gadget を、画面に残したままもう 1 度保存する形。間にほかの人が同じキーの行を入れ直していても、消しも書きもせず、
    /// 全件必須の保存も「行が無い」と断らない。もう一度入れるのは、新しい行だと言ったときだけ
    /// </summary>
    [Theory(
        DisplayName = "EditModel の保存: 消した gadget をもう 1 度保存しても、ほかの人が入れ直した行に触らず、全件必須でも断らない"
    )]
    [MemberData(nameof(DeletedRootsSavedAgain))]
    public async Task DeletedRootSavedAgain_LeavesTheRowPutBackByOthers(
        bool edited,
        bool requiresAll
    )
    {
        await ResetAsync();
        var options = new SaveOptions { RequireAllOperations = requiresAll };
        var root = Mapper.CreateEditModel((await GetWithNotesAsync(1))!);
        root.MarkRemoved();
        await SaveAndAcceptAsync(root, expected: 3);
        root.IsRemoved.Should().BeTrue();

        if (edited)
        {
            root.BindingName = "edited";
        }

        var missing = Mapper.CreateEntity(root, includeRemoved: true);
        (await Gadgets.SaveAsync(missing, options, Ct)).Count.Should().Be(0);
        Mapper.AcceptSaved(root, missing);

        await Gadgets.InsertAsync(NewGadget(1, "put back by others"), Ct);
        var again = Mapper.CreateEntity(root, includeRemoved: true);
        (await Gadgets.SaveAsync(again, options, Ct)).Count.Should().Be(0);
        Mapper.AcceptSaved(root, again);
        (await ReadNameAsync(1)).Should().Be("put back by others");
        root.IsRemoved.Should().BeTrue();

        await Gadgets.DeleteAsync(GadgetIdValue.Create(1), Ct);
        root.MarkAdded();
        await SaveAndAcceptAsync(root, expected: 3);
        (await ReadNameAsync(1)).Should().Be(edited ? "edited" : "alpha");
        (await NoteExistsAsync(10)).Should().BeTrue();
    }

    /// <summary>1 回目の保存が消したメモを、同じ Entity の 2 回目の保存がどう扱うか</summary>
    public enum SaveAfterDeletion
    {
        /// <summary>変更なしに戻したメモを歩くだけで、書かない</summary>
        Unchanged,

        /// <summary>挿入し直す</summary>
        Inserted,

        /// <summary>更新にして、保存先に無ければ挿入する（<c>InsertWhenUpdateMissing</c>）</summary>
        InsertedByUpdate,

        /// <summary>更新にしたメモが保存先に無く、失敗する</summary>
        Failed,

        /// <summary>更新にしたメモを Save フックが飛ばす</summary>
        Skipped,
    }

    /// <summary>コレクションから外したメモを、受け入れの前に画面でどうするか</summary>
    public enum TakenOffRow
    {
        /// <summary>外したまま</summary>
        Left,

        /// <summary>元のコレクションへ戻す</summary>
        PutBack,

        /// <summary>別の gadget のコレクションへ移す</summary>
        Moved,
    }

    /// <summary>2 回目の保存の扱い × 外したメモの画面での扱い</summary>
    public static MatrixTheoryData<SaveAfterDeletion, TakenOffRow> SavesAfterDeletion() =>
        new(Enum.GetValues<SaveAfterDeletion>(), Enum.GetValues<TakenOffRow>());

    /// <summary>
    /// 「消した」は、もう 1 度書いた保存だけが「残した」に変える。書かずに歩いた保存が変えると、保存先に無いメモが
    /// 「変更なし」で画面に残る
    /// </summary>
    [Theory(
        DisplayName = "EditModel の保存: 消した行を受け入れの前にもう 1 度保存しても、書き直した保存だけが行を残したことにする"
    )]
    [MemberData(nameof(SavesAfterDeletion))]
    public async Task DeletedRowSavedAgain_IsKeptOnlyWhenWritten(
        SaveAfterDeletion second,
        TakenOffRow screen
    )
    {
        await ResetAsync();
        var root = Mapper.CreateEditModel((await GetWithNotesAsync(1))!);
        var other = Mapper.CreateEditModel((await GetWithNotesAsync(2))!);
        var note = root.GadgetNotes.Single(item => item.NoteId!.Value == 10);
        root.GadgetNotes.Remove(note);
        var entity = Mapper.CreateEntity(root, includeRemoved: true);
        var noteEntity = entity.GadgetNotes.Single(item => item.NoteId.Value == 10);
        await Gadgets.SaveAsync(entity, cancellationToken: Ct);

        entity.GadgetNotes.Should().NotContain(noteEntity);
        entity.GadgetNotes.Add(noteEntity);
        entity.Name = NameValue.Create("renamed");
        entity.MarkUpdated();
        noteEntity.Note = NoteValue.Create("again");
        noteEntity.RowState = second switch
        {
            SaveAfterDeletion.Unchanged => RowState.Unchanged,
            SaveAfterDeletion.Inserted => RowState.Added,
            _ => RowState.Updated,
        };
        Hooks.BeforeNote =
            second == SaveAfterDeletion.Skipped ? static _ => SaveHookDecision.Skip() : null;
        var written = second is SaveAfterDeletion.Inserted or SaveAfterDeletion.InsertedByUpdate;
        var options = new SaveOptions
        {
            InsertWhenUpdateMissing = second == SaveAfterDeletion.InsertedByUpdate,
        };
        var failed = second == SaveAfterDeletion.Failed;
        var exception = await Record.ExceptionAsync(async () =>
            (await Gadgets.SaveAsync(entity, options, Ct)).Count.Should().Be(written ? 2 : 1)
        );
        Hooks.BeforeNote = null;

        if (failed)
        {
            exception
                .Should()
                .BeOfType<SaveConflictException>()
                .Which.Reason.Should()
                .Be(SaveConflictReason.NotFound);
        }
        else
        {
            exception.Should().BeNull();
        }

        noteEntity.IsKeptBySave.Should().Be(written);

        MoveOnScreen(note, screen, root, other);
        Mapper.AcceptSaved(root, entity);

        note.RowState.Should()
            .Be(
                (written, screen) switch
                {
                    (true, TakenOffRow.PutBack) => RowState.Unchanged,
                    (true, TakenOffRow.Left) => RowState.Removed,
                    (true, TakenOffRow.Moved) => RowState.Updated,
                    // 消えた行は、外したままなら「削除」のまま、画面へ戻してあれば挿入する
                    (false, TakenOffRow.Left) => RowState.Removed,
                    _ => RowState.Added,
                }
            );
        root.GadgetNotes.RemovedItems.Should()
            .HaveCount(written && screen == TakenOffRow.Left ? 1 : 0);

        // 失敗した保存は根の名前も書いていない。メモは、消えた行を戻したか、書いた行を外したときだけ書く
        var noteWrites = screen switch
        {
            TakenOffRow.Left => written ? 1 : 0,
            TakenOffRow.PutBack => written ? 0 : 1,
            _ => 0,
        };
        await SaveAndAcceptAsync(root, expected: (failed ? 1 : 0) + noteWrites);
        await SaveAndAcceptAsync(other, expected: screen == TakenOffRow.Moved ? 1 : 0);
        (await ReadNameAsync(1)).Should().Be("renamed");
        (await ReadRowAsync(10, asChild: true))?.Value.Should().Be(written ? "again" : "first");
        (await NoteExistsAsync(10)).Should().Be(screen != TakenOffRow.Left);
        root.HasGraphChanges().Should().BeFalse();
        other.HasGraphChanges().Should().BeFalse();
    }

    /// <summary>
    /// グラフ保存が、保存先にもう無い行の削除を競合として断るか
    /// （`docs/code-generation-saving.ja.md`「行の削除: `Remove()` と `MarkRemoved()`」の、行なし削除の非対称）
    /// </summary>
    protected virtual bool RefusesMissingDeletion => false;

    private static void AssertMissingRow(Exception? failure) =>
        failure
            .Should()
            .BeOfType<SaveConflictException>()
            .Which.Reason.Should()
            .Be(SaveConflictReason.NotFound);

    /// <summary>保存の後の行の印が、保存がどの行を書いたかを知っているか（リモートの応答は運ばない）</summary>
    protected virtual bool KnowsWrittenRows => true;

    /// <summary>外したメモの画面での扱い</summary>
    public static TheoryData<TakenOffRow> TakenOffRows() => new(Enum.GetValues<TakenOffRow>());

    /// <summary>
    /// 消したメモを挿入で送り直し、Before フックが印を外して書かせなかった形。直結は「消した」のままにする。リモートの応答は、
    /// 書いた行も印を外した行も「変更なし」と列の値で返すので、クライアントは書いた行とみなし、画面へ戻したメモを次の保存が書かない（既知の割り切り：`docs/code-generation-saving.ja.md`「EditModel の保存ワークフロー」）
    /// </summary>
    [Theory(
        DisplayName = "EditModel の保存: 消した行を挿入で送り直し、Before が印を外して書かせなかった形は、直結だけが消えた行として受け入れる"
    )]
    [MemberData(nameof(TakenOffRows))]
    public async Task DeletedRowSentAgainAndUnmarkedByHook_IsKnownOnlyOnDirectConnection(
        TakenOffRow screen
    )
    {
        await ResetAsync();
        var root = Mapper.CreateEditModel((await GetWithNotesAsync(1))!);
        var other = Mapper.CreateEditModel((await GetWithNotesAsync(2))!);
        var note = root.GadgetNotes.Single(item => item.NoteId!.Value == 10);
        root.GadgetNotes.Remove(note);
        var entity = Mapper.CreateEntity(root, includeRemoved: true);
        var noteEntity = entity.GadgetNotes.Single(item => item.NoteId.Value == 10);
        await Gadgets.SaveAsync(entity, cancellationToken: Ct);

        entity.GadgetNotes.Add(noteEntity);
        entity.Name = NameValue.Create("renamed");
        entity.MarkUpdated();
        noteEntity.RowState = RowState.Added;
        Hooks.BeforeGadget = static gadget =>
            gadget.GadgetNotes.Single(item => item.NoteId.Value == 10).MarkUnchanged();
        (await Gadgets.SaveAsync(entity, cancellationToken: Ct)).Count.Should().Be(1);
        Hooks.BeforeGadget = null;

        noteEntity.RowState.Should().Be(RowState.Unchanged);
        noteEntity.IsKeptBySave.Should().Be(!KnowsWrittenRows);
        (await NoteExistsAsync(10)).Should().BeFalse();

        MoveOnScreen(note, screen, root, other);
        Mapper.AcceptSaved(root, entity);

        note.RowState.Should()
            .Be(
                screen switch
                {
                    TakenOffRow.Left => RowState.Removed,
                    _ when KnowsWrittenRows => RowState.Added,
                    TakenOffRow.PutBack => RowState.Unchanged,
                    _ => RowState.Updated,
                }
            );

        await SaveAndAcceptAsync(
            root,
            expected: KnowsWrittenRows && screen == TakenOffRow.PutBack ? 1 : 0
        );
        var moved = await Record.ExceptionAsync(() =>
            SaveAndAcceptAsync(other, expected: screen == TakenOffRow.Moved ? 1 : 0)
        );

        if (!KnowsWrittenRows && screen == TakenOffRow.Moved)
        {
            moved
                .Should()
                .BeOfType<SaveConflictException>()
                .Which.Reason.Should()
                .Be(SaveConflictReason.NotFound);
        }
        else
        {
            moved.Should().BeNull();
        }

        (await NoteExistsAsync(10)).Should().Be(KnowsWrittenRows && screen != TakenOffRow.Left);
    }

    /// <summary>1 回目の保存を先に受け入れるか × 書かせないフックが飛ばすと返すか（偽は印を外す）</summary>
    public static MatrixTheoryData<bool, bool> WaysToSendDeletedRowAgain() =>
        new([false, true], [false, true]);

    /// <summary>
    /// 消したメモを画面へ戻し、挿入で送り直して、フックが書かせなかった形の避け方。飛ばすと返せば、どの実装先でも次の保存が挿入する。
    /// 印を外すと、先に受け入れていても、フックが「書くものは無い」と答えた行として受け入れる
    /// </summary>
    [Theory(
        DisplayName = "EditModel の保存: 消した行を送り直してフックが書かせないとき、飛ばすと返せば、次の保存がどの実装先でも挿入する"
    )]
    [MemberData(nameof(WaysToSendDeletedRowAgain))]
    public async Task DeletedRowSentAgainAndDeclined_IsInsertedLaterWhenSkipped(
        bool acceptsFirst,
        bool skips
    )
    {
        await ResetAsync();
        var root = Mapper.CreateEditModel((await GetWithNotesAsync(1))!);
        var note = root.GadgetNotes.Single(item => item.NoteId!.Value == 10);
        root.GadgetNotes.Remove(note);
        var entity = Mapper.CreateEntity(root, includeRemoved: true);
        var noteEntity = entity.GadgetNotes.Single(item => item.NoteId.Value == 10);
        await Gadgets.SaveAsync(entity, cancellationToken: Ct);

        if (acceptsFirst)
        {
            Mapper.AcceptSaved(root, entity);
            root.GadgetNotes.Add(note);
            note.RowState.Should().Be(RowState.Added);
            entity = Mapper.CreateEntity(root, includeRemoved: true);
        }
        else
        {
            entity.GadgetNotes.Add(noteEntity);
            noteEntity.RowState = RowState.Added;
        }

        entity.MarkUpdated();
        Hooks.BeforeNote = skips ? static _ => SaveHookDecision.Skip() : null;
        Hooks.BeforeGadget = skips
            ? null
            : static gadget =>
                gadget.GadgetNotes.Single(item => item.NoteId.Value == 10).MarkUnchanged();
        (await Gadgets.SaveAsync(entity, cancellationToken: Ct)).Count.Should().Be(1);
        Hooks.BeforeNote = null;
        Hooks.BeforeGadget = null;
        (await NoteExistsAsync(10)).Should().BeFalse();

        if (!acceptsFirst)
        {
            root.GadgetNotes.Add(note);
        }

        Mapper.AcceptSaved(root, entity);

        var isPending = skips || (!acceptsFirst && KnowsWrittenRows);
        note.RowState.Should().Be(isPending ? RowState.Added : RowState.Unchanged);
        await SaveAndAcceptAsync(root, expected: isPending ? 1 : 0);
        (await NoteExistsAsync(10)).Should().Be(isPending);
    }

    /// <summary>前の保存がメモを消して挿入し直したか × 外したメモの画面での扱い</summary>
    public static MatrixTheoryData<bool, TakenOffRow> SkippedDeletions() =>
        new([false, true], Enum.GetValues<TakenOffRow>());

    /// <summary>
    /// 飛ばした削除のメモは保存先に残っているので、消えた行と読まない。前の保存がメモを消し、次の保存が挿入し直していても同じ。
    /// ただし、挿入し直した後の削除の印は Entity の側だけが付けたもので、画面へ戻しても残り、次の保存が消す
    /// （残した行に After フックが付けた削除の印と、同じ扱い）
    /// </summary>
    [Theory(
        DisplayName = "EditModel の保存: フックが削除を飛ばした行は、前の保存が消して挿入し直した行でも、残っている行として受け入れる"
    )]
    [MemberData(nameof(SkippedDeletions))]
    public async Task SkippedDeletion_IsNotTakenForDeleted(bool deletedBefore, TakenOffRow screen)
    {
        await ResetAsync();
        var root = Mapper.CreateEditModel((await GetWithNotesAsync(1))!);
        var other = Mapper.CreateEditModel((await GetWithNotesAsync(2))!);
        var note = root.GadgetNotes.Single(item => item.NoteId!.Value == 10);
        root.GadgetNotes.Remove(note);
        var entity = Mapper.CreateEntity(root, includeRemoved: true);
        var noteEntity = entity.GadgetNotes.Single(item => item.NoteId.Value == 10);

        if (deletedBefore)
        {
            await Gadgets.SaveAsync(entity, cancellationToken: Ct);
            entity.GadgetNotes.Add(noteEntity);
            noteEntity.RowState = RowState.Added;
            (await Gadgets.SaveAsync(entity, cancellationToken: Ct)).Count.Should().Be(1);
            noteEntity.MarkRemoved();
        }

        Hooks.SkipDeleteOfNotes.Add(10);
        (await Gadgets.SaveAsync(entity, cancellationToken: Ct)).Skipped.Should().HaveCount(1);
        Hooks.SkipDeleteOfNotes.Clear();

        noteEntity.IsKeptBySave.Should().Be(deletedBefore ? true : null);
        (await NoteExistsAsync(10)).Should().BeTrue();

        MoveOnScreen(note, screen, root, other);
        Mapper.AcceptSaved(root, entity);

        note.RowState.Should()
            .Be(
                (deletedBefore, screen) switch
                {
                    (true, _) or (_, TakenOffRow.Left) => RowState.Removed,
                    (false, TakenOffRow.PutBack) => RowState.Unchanged,
                    _ => RowState.Updated,
                }
            );
        root.GadgetNotes.RemovedItems.Should().HaveCount(screen == TakenOffRow.Left ? 1 : 0);

        var deletes = deletedBefore || screen == TakenOffRow.Left;
        await SaveAndAcceptAsync(root, expected: deletes && screen != TakenOffRow.Moved ? 1 : 0);
        await SaveAndAcceptAsync(other, expected: screen == TakenOffRow.Moved ? 1 : 0);
        (await NoteExistsAsync(10)).Should().Be(!deletes);
    }

    /// <summary>コレクションから外したメモを、元のコレクションへ戻すか、別の gadget へ移す（移すときは外部キーも書き換える）</summary>
    private static void MoveOnScreen(
        GadgetNoteEditModel note,
        TakenOffRow screen,
        GadgetEditModel root,
        GadgetEditModel other
    )
    {
        if (screen != TakenOffRow.Left)
        {
            (screen == TakenOffRow.PutBack ? root : other).GadgetNotes.Add(note);
        }

        if (screen == TakenOffRow.Moved)
        {
            note.BindingGadgetId = "2";
        }
    }

    /// <summary>テストごとに振る舞いを決める Save フック（gadget の挿入を飛ばす・Before か After で名前に接尾辞を足す・メモの削除を飛ばす・保存の間に呼ぶ）</summary>
    protected sealed class GadgetHooks : ISaveHook<GadgetEntity>, ISaveHook<GadgetNoteEntity>
    {
        /// <summary>挿入を飛ばす gadget のキー</summary>
        public HashSet<int> SkipInsertOfGadgets { get; } = [];

        /// <summary>削除を飛ばすメモのキー</summary>
        public HashSet<int> SkipDeleteOfNotes { get; } = [];

        /// <summary>挿入する gadget の名前へ足す接尾辞（null は足さない）</summary>
        public string? InsertNameSuffix { get; set; }

        /// <summary>書き終えた gadget の名前へ After で足す接尾辞（null は足さない）</summary>
        public string? AfterNameSuffix { get; set; }

        /// <summary>行を書いた後・保存が終わる前に呼ぶ処理（null は呼ばない）</summary>
        public Action? WhileSaving { get; set; }

        /// <summary>gadget を書く前に呼ぶ処理（null は呼ばない）</summary>
        public Action<GadgetEntity>? BeforeGadget { get; set; }

        /// <summary>gadget を書いた後に呼ぶ処理（null は呼ばない）</summary>
        public Action<GadgetEntity>? AfterGadget { get; set; }

        /// <summary>メモを書くかの判断（null は書く）</summary>
        public Func<GadgetNoteEntity, SaveHookDecision>? BeforeNote { get; set; }

        public Task AfterSaveAsync(
            GadgetNoteEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            WhileSaving?.Invoke();

            return Task.CompletedTask;
        }

        public Task AfterSaveAsync(
            GadgetEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            WhileSaving?.Invoke();
            AfterGadget?.Invoke(entity);

            if (AfterNameSuffix is { } suffix && operation != SaveOperation.Delete)
            {
                entity.Name = NameValue.Create(entity.Name.Value + suffix);
                entity.MarkUpdated();
            }

            return Task.CompletedTask;
        }

        public Task<SaveHookDecision> BeforeSaveAsync(
            GadgetEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            BeforeGadget?.Invoke(entity);

            if (operation != SaveOperation.Insert)
            {
                return Task.FromResult(SaveHookDecision.Proceed);
            }

            if (SkipInsertOfGadgets.Contains(entity.GadgetId.Value))
            {
                return Task.FromResult(SaveHookDecision.Skip());
            }

            if (InsertNameSuffix is { } suffix)
            {
                entity.Name = NameValue.Create(entity.Name.Value + suffix);
            }

            return Task.FromResult(SaveHookDecision.Proceed);
        }

        public Task<SaveHookDecision> BeforeSaveAsync(
            GadgetNoteEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                operation != SaveOperation.Delete
                || !SkipDeleteOfNotes.Contains(entity.NoteId.Value)
                    ? BeforeNote?.Invoke(entity) ?? SaveHookDecision.Proceed
                    : SaveHookDecision.Skip()
            );
    }
}
