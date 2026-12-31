using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.Integration.GeneratedRuntime;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.GeneratedBinaryFixture;

/// <summary>
/// 楽観排他のランタイムスイートを<b>インメモリ Repository</b>で実行する派生（実 DB を使わないため Docker 不要＝CI 常時実行）
/// </summary>
/// <remarks>
/// <para>
/// インメモリは DB を持たないため、ストアが単調増加する 8 バイトの擬似版番号を採番して SQL Server の rowversion を
/// 模す。バックエンド非依存のシナリオは基底 <see cref="ConcurrencyRuntimeTestsBase{TEntity, TConflictException}"/> が
/// 持ち、本クラスはインメモリ固有の<b>copy-on-write ステージング</b>の意味論——保存単位の all-or-nothing・
/// After がロック外で走っている間の並行更新・公開時検証の順序（存否→版）・版を持たない型の後勝ち——を検証する。
/// </para>
/// <para>
/// 「他者による更新」は、同じストアを共有する別のリポジトリインスタンス経由で更新して作る
/// （ストアは取得のたびに複製を返すため、手元のインスタンスの版は古いまま残る）。
/// </para>
/// <para>
/// 除外列（payload / thumb）は値を持ったままだと UPDATE が拒否される既存仕様のため、本テストは一貫して
/// 未取得状態（null / 空配列）のまま扱う。
/// </para>
/// </remarks>
[RuntimeCell(RuntimeFeatures.Concurrency, RuntimeTarget.InMemory)]
public sealed class ConcurrencyInMemoryRuntimeTests
    : ConcurrencyRuntimeTestsBase<DocumentEntity, SaveConflictException>
{
    /// <summary>基底のシナリオが共有するインメモリストア（実 DB のファイルに相当する永続点）</summary>
    private readonly InMemoryDataStore _store = new();

    /// <summary>文書リポジトリ（シード済みストアを共有する）</summary>
    private InMemoryDocumentRepository Documents => new(_store);

    /// <summary>メモリポジトリ（シード済みストアを共有する）</summary>
    private InMemoryDocumentNoteRepository Notes => new(_store);

    /// <summary>中立表現の楽観排他ポリシーを、このフィクスチャの <c>ConcurrencyMode</c> へ翻訳する</summary>
    private static ConcurrencyMode Translate(ConcurrencyChoice choice) =>
        choice switch
        {
            ConcurrencyChoice.Optimistic => ConcurrencyMode.Optimistic,
            ConcurrencyChoice.ForceOverwrite => ConcurrencyMode.ForceOverwrite,
            _ => (ConcurrencyMode)99,
        };

    protected override async Task ResetAndSeedAsync()
    {
        _store.Clear();

        await Documents.InsertAsync(NewEntity(SeededRootId, "alpha"), Ct);
        await Documents.InsertAsync(NewEntity(SeededChildlessRootId, "beta"), Ct);
        await Notes.InsertAsync(
            new DocumentNoteEntity
            {
                NoteId = SeededChildId,
                DocumentId = SeededRootId,
                Note = "first",
            },
            Ct
        );
    }

    protected override DocumentEntity NewEntity(int id, string title) =>
        new()
        {
            DocumentId = id,
            Title = title,
            Thumb = [],
        };

    protected override Task InsertAsync(DocumentEntity entity) => Documents.InsertAsync(entity, Ct);

    protected override Task<DocumentEntity?> GetAsync(int id) => Documents.GetByIdAsync(id, Ct);

    protected override Task<DocumentEntity?> GetWithChildrenAsync(int id) =>
        Documents
            .Query()
            .Where(d => d.DocumentId == id)
            .Include(d => d.DocumentNotes)
            .FirstOrDefaultAsync(Ct);

    protected override string GetTitle(DocumentEntity entity) => entity.Title;

    protected override void SetTitle(DocumentEntity entity, string title) => entity.Title = title;

    protected override byte[]? GetRowVersion(DocumentEntity entity) => entity.RowVer;

    protected override void SetRowVersion(DocumentEntity entity, byte[] rowVersion) =>
        entity.RowVer = rowVersion;

    protected override void MarkAdded(DocumentEntity entity) => entity.MarkAdded();

    protected override void MarkUpdated(DocumentEntity entity) => entity.MarkUpdated();

    protected override void MarkRemoved(DocumentEntity entity) => entity.MarkRemoved();

    protected override Task<bool> UpdateAsync(
        DocumentEntity entity,
        ConcurrencyChoice mode = ConcurrencyChoice.Optimistic
    ) => Documents.UpdateAsync(entity, Translate(mode), Ct);

    protected override async Task<int> SaveAsync(
        DocumentEntity entity,
        ConcurrencyChoice mode = ConcurrencyChoice.Optimistic,
        bool insertWhenUpdateMissing = false
    ) =>
        (
            await Documents.SaveAsync(
                entity,
                new SaveOptions
                {
                    InsertWhenUpdateMissing = insertWhenUpdateMissing,
                    Mode = Translate(mode),
                },
                cancellationToken: Ct
            )
        ).Count;

    /// <summary>同じストアを共有する別インスタンス経由で更新する（手元のインスタンスの版は古いまま残る）</summary>
    protected override async Task BumpByAnotherUserAsync(int id, string title)
    {
        var other = Documents;
        var row = await other.GetByIdAsync(id, Ct);
        row.Should().NotBeNull();

        row!.Title = title;
        (await other.UpdateAsync(row, cancellationToken: Ct)).Should().BeTrue();
    }

    protected override void EditFirstChild(DocumentEntity root, string note)
    {
        var child = root.DocumentNotes.First();
        child.Note = note;
        child.MarkUpdated();
    }

    protected override void AttachNewChild(DocumentEntity root, int childId, string note)
    {
        var child = new DocumentNoteEntity
        {
            NoteId = childId,
            DocumentId = root.DocumentId,
            Note = note,
        };
        child.MarkAdded();
        root.DocumentNotes.Add(child);
    }

    protected override bool IsGraphUnchanged(DocumentEntity root) =>
        root.RowState == RowState.Unchanged
        && root.DocumentNotes.All(note => note.RowState == RowState.Unchanged);

    protected override async Task<int> SaveManyAsync(IReadOnlyList<DocumentEntity> roots) =>
        (await Documents.SaveAsync(roots, cancellationToken: Ct)).Count;

    protected override (string Reason, string? EntityTypeName, string? Key) Describe(
        SaveConflictException exception
    ) => (exception.Reason.ToString(), exception.EntityTypeName, exception.Key);

    protected override async Task<string?> ReadChildNoteAsync(int noteId) =>
        (await Notes.GetByIdAsync(noteId, Ct))?.Note;

    // ── InMemory 固有 1: 版を持たない型 ──

    /// <summary>rowversion 列を持たない型（document_notes）は版チェックの対象外＝取得せずに更新できる</summary>
    [Fact(DisplayName = "[Concurrency/InMemory] rowversion 列のない型は版チェックの対象外になる")]
    public async Task TypeWithoutRowVersion_IsNotGuarded()
    {
        await ResetAndSeedAsync();

        // 取得せずに組み立てたインスタンス（版を持ちようがない）でも更新は通る
        var detached = new DocumentNoteEntity
        {
            NoteId = SeededChildId,
            DocumentId = SeededRootId,
            Note = "rewritten",
        };

        (await Notes.UpdateAsync(detached, cancellationToken: Ct)).Should().BeTrue();
        (await ReadChildNoteAsync(SeededChildId)).Should().Be("rewritten");
    }

    // ── InMemory 固有 2: copy-on-write ステージングによる保存単位の all-or-nothing ──

    /// <summary>
    /// グラフ保存の途中で競合が起きると、それより前に適用済みの書き込み（親の更新・別ルートの追加）も巻き戻る。
    /// ストアだけでなく<b>呼び出し元エンティティの版</b>も保存前のまま残るため、競合の原因を直してそのまま再保存できる
    /// </summary>
    [Fact(
        DisplayName = "[Concurrency/InMemory] SaveAsync: 途中競合はストアも呼び出し元の版も保存前へ戻す"
    )]
    public async Task SaveAsync_MidGraphConflict_RollsBackEarlierWrites()
    {
        await ResetAndSeedAsync();

        var stale = await Documents.GetByIdAsync(SeededRootId, Ct);

        // 他者が先に更新して stale の版を古くする
        await BumpByAnotherUserAsync(SeededRootId, "by-another-user");

        // 版が新しいルート（新規挿入）と、版が古いルート（文書 1）を 1 回の保存単位にまとめる
        var fresh = NewEntity(9, "inserted-in-same-unit");
        fresh.MarkAdded();

        var staleVersion = stale!.RowVer;
        stale.Title = "by-me";
        stale.MarkUpdated();

        var act = async () => await Documents.SaveAsync([fresh, stale], cancellationToken: Ct);
        await act.Should().ThrowAsync<SaveConflictException>();

        // 競合より前に適用された INSERT も巻き戻る（部分適用が残らない）
        (await Documents.GetByIdAsync(9, Ct))
            .Should()
            .BeNull("競合 1 件で保存単位ごと巻き戻る");
        (await ReadTitleAsync(SeededRootId))
            .Should()
            .Be("by-another-user", "競合した行は先勝ちのまま");

        // 呼び出し元エンティティの版も保存前のまま＝幻の版が残らない
        stale.RowVer.Should().Equal(staleVersion, "失敗した保存は新しい版を配らない");
        fresh.RowVer.Should().BeNull("巻き戻された INSERT の版も配られない");

        // 競合の原因（古い版）を解消すれば、同じインスタンスでそのまま再保存できる
        stale.RowVer = (await Documents.GetByIdAsync(SeededRootId, Ct))!.RowVer;
        stale.MarkUpdated();
        fresh.MarkAdded();
        (await Documents.SaveAsync([fresh, stale], cancellationToken: Ct)).Count.Should().Be(2);
        (await ReadTitleAsync(SeededRootId)).Should().Be("by-me");
        (await Documents.GetByIdAsync(9, Ct)).Should().NotBeNull();
        (await ReadChildNoteAsync(SeededChildId))
            .Should()
            .Be("first", "無関係な行は影響を受けない");
    }

    /// <summary>
    /// After フックが例外を投げると保存フェーズごと巻き戻り、ストアも呼び出し元エンティティの版も保存前へ戻る
    /// （幻の版が残ると、同じインスタンスの再保存が偽の競合になる）
    /// </summary>
    [Fact(
        DisplayName = "[Concurrency/InMemory] SaveAsync: After 例外でストアも版も巻き戻り再保存できる"
    )]
    public async Task SaveAsync_AfterThrows_RollsBackStoreAndRowVersion()
    {
        await ResetAndSeedAsync();

        var hook = new RowVersionCapturingHook();
        var documents = new InMemoryDocumentRepository(_store, new SaveHookRegistry().Add(hook));

        var document = await documents.GetByIdAsync(SeededRootId, Ct);
        var beforeSave = document!.RowVer;
        beforeSave.Should().NotBeNull("取得時点で版が読める");

        document.Title = "by-me";
        document.MarkUpdated();

        var act = async () => await documents.SaveAsync(document, cancellationToken: Ct);
        (await act.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*after-boom*");

        document.RowVer.Should().Equal(beforeSave, "巻き戻された保存は新しい版を配らない");
        (await ReadTitleAsync(SeededRootId)).Should().Be("alpha", "行の更新も巻き戻る");

        // 幻の版が残っていれば、同一インスタンスのこの再保存は偽の競合になる
        hook.ThrowOnAfter = false;
        (await documents.SaveAsync(document, cancellationToken: Ct)).Count.Should().Be(1);

        document.RowVer.Should().NotEqual(beforeSave, "成功後は新しい版が反映される");
        (await ReadTitleAsync(SeededRootId)).Should().Be("by-me");
    }

    /// <summary>After フックが見る版は「保存前の版」（新しい版は全フェーズ成功後に配られる＝コミット前の見え方）</summary>
    [Fact(DisplayName = "[Concurrency/InMemory] SaveAsync: After はコミット前の旧版を見る")]
    public async Task SaveAsync_AfterHook_SeesPreSaveRowVersion()
    {
        await ResetAndSeedAsync();

        var hook = new RowVersionCapturingHook { ThrowOnAfter = false };
        var documents = new InMemoryDocumentRepository(_store, new SaveHookRegistry().Add(hook));

        var document = await documents.GetByIdAsync(SeededRootId, Ct);
        var beforeSave = document!.RowVer;

        document.Title = "by-me";
        document.MarkUpdated();
        (await documents.SaveAsync(document, cancellationToken: Ct)).Count.Should().Be(1);

        hook.SeenRowVersion.Should()
            .Equal(beforeSave, "After はコミット前に走るので保存前の版が見える");
        document.RowVer.Should().NotEqual(beforeSave, "保存が完了した時点で新しい版が反映される");
    }

    // ── InMemory 固有 3: copy-on-write の公開（After がロック外で走っている間の並行更新） ──

    /// <summary>
    /// After フックの待機中に別インスタンスが同じ行を正常更新し、その後 After が例外を投げても、
    /// <b>他者の更新は消えない</b>（保存は 1 度もストアへ書いていないため、失敗しても巻き戻すものが無い）
    /// </summary>
    /// <remarks>
    /// 旧実装（undo ジャーナル）は失敗時に「保存前のスナップショット」を無条件で書き戻していたため、
    /// After 待機中に割り込んだ他者の更新をまるごと消していた。
    /// </remarks>
    [Fact(
        DisplayName = "[Concurrency/InMemory] SaveAsync: After 例外の失敗は並行更新を巻き添えにしない"
    )]
    public async Task SaveAsync_AfterThrows_LeavesConcurrentUpdateIntact()
    {
        await ResetAndSeedAsync();

        var hook = new GatedAfterHook<DocumentEntity> { ThrowOnAfter = true };
        var documents = new InMemoryDocumentRepository(_store, new SaveHookRegistry().Add(hook));
        var other = Documents;

        var mine = await documents.GetByIdAsync(SeededRootId, Ct);
        var beforeSave = mine!.RowVer;
        mine.Title = "by-me";
        mine.MarkUpdated();

        // After に入った時点では保存はまだ 1 バイトもストアへ書いていない
        var saving = documents.SaveAsync(mine, cancellationToken: Ct);
        await hook.Entered.Task;

        // 別インスタンスの正常な更新（ストアの現在値は保存前のままなので成立する）
        var theirs = await other.GetByIdAsync(SeededRootId, Ct);
        theirs!.Title = "by-another-user";
        (await other.UpdateAsync(theirs, cancellationToken: Ct))
            .Should()
            .BeTrue("公開前なので他者から見た行は保存前のまま＝更新が通る");

        hook.Release.TrySetResult();
        var act = async () => await saving;
        (await act.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*after-boom*");

        var stored = await other.GetByIdAsync(SeededRootId, Ct);
        stored!.Title.Should().Be("by-another-user", "失敗した保存は他者の更新を消さない");
        stored.RowVer.Should().Equal(theirs.RowVer, "他者が受け取った版もそのまま有効なまま残る");
        mine.RowVer.Should().Equal(beforeSave, "失敗した保存は新しい版を配らない");
    }

    /// <summary>
    /// After フックの待機中に別インスタンスが同じ行を更新すると、After が正常終了しても公開時の検証で
    /// <c>SaveConflictException</c> になる（並行更新は無傷のまま残る）
    /// </summary>
    [Fact(
        DisplayName = "[Concurrency/InMemory] SaveAsync: After 待機中の並行更新は公開時に競合として弾かれる"
    )]
    public async Task SaveAsync_ConcurrentUpdateDuringAfter_IsRejectedAtPublish()
    {
        await ResetAndSeedAsync();

        var hook = new GatedAfterHook<DocumentEntity>();
        var documents = new InMemoryDocumentRepository(_store, new SaveHookRegistry().Add(hook));
        var other = Documents;

        var mine = await documents.GetByIdAsync(SeededRootId, Ct);
        var beforeSave = mine!.RowVer;
        mine.Title = "by-me";
        mine.MarkUpdated();

        var saving = documents.SaveAsync(mine, cancellationToken: Ct);
        await hook.Entered.Task;

        var theirs = await other.GetByIdAsync(SeededRootId, Ct);
        theirs!.Title = "by-another-user";
        (await other.UpdateAsync(theirs, cancellationToken: Ct)).Should().BeTrue();

        hook.Release.TrySetResult();
        var act = async () => await saving;

        await act.Should()
            .ThrowAsync<SaveConflictException>()
            .WithMessage(
                ConflictMessage,
                "保存フェーズを通過した後でも、公開時に他者の書き込みを検出する"
            );

        (await ReadTitleAsync(SeededRootId))
            .Should()
            .Be("by-another-user", "競合した保存は並行更新を上書きしない");
        mine.RowVer.Should().Equal(beforeSave, "公開されなかった保存は新しい版を配らない");
    }

    /// <summary>
    /// rowversion 列を持たない型は公開時検証の対象外＝After 待機中に並行更新があっても競合にならず、
    /// 保存が後勝ち（last-write-wins）で公開される
    /// </summary>
    [Fact(
        DisplayName = "[Concurrency/InMemory] SaveAsync: rowversion なしの型は公開時検証の対象外（後勝ち）"
    )]
    public async Task SaveAsync_TypeWithoutRowVersion_IsNotVerifiedAtPublish()
    {
        await ResetAndSeedAsync();

        var hook = new GatedAfterHook<DocumentNoteEntity>();
        var notes = new InMemoryDocumentNoteRepository(
            _store,
            new SaveHookRegistry().Add<DocumentNoteEntity>(hook)
        );
        var other = Notes;

        var mine = await notes.GetByIdAsync(SeededChildId, Ct);
        mine!.Note = "by-me";
        mine.MarkUpdated();

        var saving = notes.SaveAsync(mine, cancellationToken: Ct);
        await hook.Entered.Task;

        var theirs = await other.GetByIdAsync(SeededChildId, Ct);
        theirs!.Note = "by-another-user";
        (await other.UpdateAsync(theirs, cancellationToken: Ct)).Should().BeTrue();

        hook.Release.TrySetResult();
        (await saving).Count.Should().Be(1, "版を持たない型は公開時検証を行わない＝競合にならない");

        (await ReadChildNoteAsync(SeededChildId))
            .Should()
            .Be("by-me", "版のない型の契約どおり後勝ちで公開される");
    }

    /// <summary>
    /// 後勝ちは「復活」までは含まない: After 待機中に他者が行を<b>削除</b>すると、版を持たない型でも
    /// <c>SaveConflictException</c>（<see cref="SaveConflictReason.NotFound"/>）になる
    /// </summary>
    /// <remarks>
    /// 黙って staged 更新を捨てると「戻り値 1 件・エンティティは Unchanged・ストアに行なし」という、保存できたと
    /// 報告しながら行が存在しない組合せが成立してしまう（実 DB の UPDATE は対象行が無ければ 0 行更新で終わる）。
    /// </remarks>
    [Fact(
        DisplayName = "[Concurrency/InMemory] SaveAsync: After 待機中の他者削除は NotFound の競合になる"
    )]
    public async Task SaveAsync_RowDeletedDuringAfter_IsRejectedAsNotFound()
    {
        await ResetAndSeedAsync();

        var hook = new GatedAfterHook<DocumentNoteEntity>();
        var notes = new InMemoryDocumentNoteRepository(
            _store,
            new SaveHookRegistry().Add<DocumentNoteEntity>(hook)
        );
        var other = Notes;

        var mine = await notes.GetByIdAsync(SeededChildId, Ct);
        mine!.Note = "by-me";
        mine.MarkUpdated();

        var saving = notes.SaveAsync(mine, cancellationToken: Ct);
        await hook.Entered.Task;

        (await other.DeleteAsync(SeededChildId, Ct)).Should().BeTrue();

        hook.Release.TrySetResult();
        var act = async () => await saving;

        (await act.Should().ThrowAsync<SaveConflictException>())
            .Which.Reason.Should()
            .Be(
                SaveConflictReason.NotFound,
                "消えた行への更新は「保存できた」ではなく行なしの競合として報告される"
            );

        (await ReadChildNoteAsync(SeededChildId)).Should().BeNull("削除された行は復活しない");
        mine.RowState.Should().Be(RowState.Updated, "失敗した保存は RowState を確定させない");
    }

    /// <summary>
    /// 保存が取り込んだ時点で存在しなかった行への削除は、公開時に適用しない。After 待機中に他者が同じキーへ
    /// 挿入した行は、この保存が見た行ではないので残る（実 DB の DELETE は実行した時点で 0 行に終わっている）
    /// </summary>
    [Fact(
        DisplayName = "[Concurrency/InMemory] SaveAsync: 存在しなかった行への削除は、待機中に他者が入れた行を消さない"
    )]
    public async Task SaveAsync_DeleteOfAbsentRow_KeepsRowInsertedDuringAfter()
    {
        await ResetAndSeedAsync();

        var hook = new GatedAfterHook<DocumentNoteEntity>();
        var notes = new InMemoryDocumentNoteRepository(
            _store,
            new SaveHookRegistry().Add<DocumentNoteEntity>(hook)
        );
        var other = Notes;

        var ghost = new DocumentNoteEntity
        {
            NoteId = 777,
            DocumentId = SeededRootId,
            Note = "ghost",
            RowState = RowState.Removed,
        };

        var saving = notes.SaveAsync(ghost, cancellationToken: Ct);
        await hook.Entered.Task;

        await other.InsertAsync(
            new DocumentNoteEntity
            {
                NoteId = 777,
                DocumentId = SeededRootId,
                Note = "theirs",
            },
            Ct
        );

        hook.Release.TrySetResult();
        (await saving).Count.Should().Be(0, "取り込んだ時点で行が無かったので削除した行は無い");

        (await ReadChildNoteAsync(777))
            .Should()
            .Be("theirs", "この保存が見ていない他者の行は消さない");
    }

    /// <summary>
    /// 版を持つ型でも同じ。存在しなかった行への削除は競合（Modified）にもならず、他者の行も消さない
    /// </summary>
    [Fact(
        DisplayName = "[Concurrency/InMemory] SaveAsync: 版あり型でも存在しなかった行への削除は競合にせず他者の行を残す"
    )]
    public async Task SaveAsync_VersionedDeleteOfAbsentRow_IsNotAConflict()
    {
        await ResetAndSeedAsync();

        var hook = new GatedAfterHook<DocumentEntity>();
        var documents = new InMemoryDocumentRepository(_store, new SaveHookRegistry().Add(hook));
        var other = Documents;

        var ghost = NewEntity(900, "ghost");
        ghost.RowState = RowState.Removed;

        var saving = documents.SaveAsync(ghost, cancellationToken: Ct);
        await hook.Entered.Task;

        await other.InsertAsync(NewEntity(900, "theirs"), Ct);

        hook.Release.TrySetResult();
        (await saving).Count.Should().Be(0, "取り込んだ時点で行が無い削除は、版を比べる相手も無い");

        (await GetAsync(900))!
            .Title.Should()
            .Be("theirs", "この保存が見ていない他者の行は消さない");
    }

    /// <summary>
    /// 同じ保存単位の中で、同じキーの削除と挿入を並べると、削除が先に走り、新しい行が残る（リストの並びに依らない）。
    /// 削除する行の主キーを取る新しい行は削除の後に書く（<c>GraphSaveOrder</c>）。キーは取り込み時に無いので、削除は
    /// 何もしない（取り込み時に行が無かった削除は検証も適用もしない＝上の 2 件と同じ扱い）
    /// </summary>
    [Theory(
        DisplayName = "[Concurrency/InMemory] SaveAsync: 同じ保存で同じキーを削除して足すと、並びに依らず新しい行が残る"
    )]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveAsync_RemoveAndAddSameKeyInOneSave_KeepsNewRow(bool addedFirst)
    {
        await ResetAndSeedAsync();

        (
            await Notes.SaveAsync(
                addedFirst
                    ? [Transient(RowState.Added), Transient(RowState.Removed)]
                    : [Transient(RowState.Removed), Transient(RowState.Added)],
                cancellationToken: Ct
            )
        )
            .Count.Should()
            .Be(1, "行の無い削除は数えず、挿入の 1 行だけを数える");

        (await ReadChildNoteAsync(778))
            .Should()
            .Be("transient", "削除が先に走り、挿入した行が残る");

        static DocumentNoteEntity Transient(RowState state) =>
            new()
            {
                NoteId = 778,
                DocumentId = SeededRootId,
                Note = "transient",
                RowState = state,
            };
    }

    /// <summary>
    /// 版を持つ型でも同じ状況は <see cref="SaveConflictReason.NotFound"/>。存否の判定は版の比較より先に
    /// 行うため、分類は版の有無に依らず揃う
    /// </summary>
    /// <remarks>
    /// 旧実装は版比較が先で、版を持つ型に限って <see cref="SaveConflictReason.Modified"/> を返していた
    /// （消えた行に対して版を比べても何も言えないうえ、再取得しても行が無いので「再読込して再試行」という
    /// 指示が空振りする）。SQL Server が UPDATE 0 行のとき実在確認で「消えた」と「変わった」を分ける二分と
    /// 同じ意味論へ揃えた。
    /// </remarks>
    [Fact(
        DisplayName = "[Concurrency/InMemory] SaveAsync: 版あり型の他者削除も NotFound（版の有無で分類が割れない）"
    )]
    public async Task SaveAsync_VersionedRowDeletedDuringAfter_ReportsNotFound()
    {
        await ResetAndSeedAsync();

        var hook = new GatedAfterHook<DocumentEntity>();
        var documents = new InMemoryDocumentRepository(_store, new SaveHookRegistry().Add(hook));
        var other = Documents;

        var mine = await documents.GetByIdAsync(SeededChildlessRootId, Ct);
        mine!.Title = "by-me";
        mine.MarkUpdated();

        var saving = documents.SaveAsync(mine, cancellationToken: Ct);
        await hook.Entered.Task;

        (await other.DeleteAsync(SeededChildlessRootId, Ct)).Should().BeTrue();

        hook.Release.TrySetResult();
        var act = async () => await saving;

        (await act.Should().ThrowAsync<SaveConflictException>())
            .Which.Reason.Should()
            .Be(
                SaveConflictReason.NotFound,
                "版を持っていても、無くなった行への更新は「変更された」ではなく「無くなった」"
            );

        (await GetAsync(SeededChildlessRootId)).Should().BeNull("削除された行は復活しない");
        mine.RowState.Should().Be(RowState.Updated, "失敗した保存は RowState を確定させない");
    }

    /// <summary>
    /// After が同じ行へ blob を書くと版がもう一段進むが、呼び出し元エンティティには
    /// <b>公開された最終版</b>が反映される（保存フェーズ時点の版を配ると、次の保存が偽の競合になる）
    /// </summary>
    [Fact(
        DisplayName = "[Concurrency/InMemory] SaveAsync: After の blob 書き込み後の最終版が呼び出し元へ反映される"
    )]
    public async Task SaveAsync_AfterWritesBinaryColumn_HandsBackPublishedRowVersion()
    {
        await ResetAndSeedAsync();

        var payload = new byte[128];
        new Random(3).NextBytes(payload);

        var documents = new InMemoryDocumentRepository(
            _store,
            new SaveHookRegistry().Add(new BinaryWritingHook(payload))
        );
        var plain = Documents;

        var document = await documents.GetByIdAsync(SeededRootId, Ct);
        document!.Title = "by-me";
        document.MarkUpdated();
        (await documents.SaveAsync(document, cancellationToken: Ct)).Count.Should().Be(1);

        var stored = await plain
            .Query()
            .Where(d => d.DocumentId == SeededRootId)
            .WithUnboundedBinary()
            .FirstOrDefaultAsync(Ct);
        stored!.Payload.Should().Equal(payload, "After が書いた blob が公開されている");
        stored.Title.Should().Be("by-me", "保存フェーズの更新も同じ単位で公開される");
        document
            .RowVer.Should()
            .Equal(stored.RowVer, "呼び出し元の版は blob 書き込み後の最終版と一致する");

        // 古い版を配っていれば、この再保存は偽の競合になる
        document.Title = "again";
        document.MarkUpdated();
        (await documents.SaveAsync(document, cancellationToken: Ct))
            .Count.Should()
            .Be(1, "反映された版はそのまま次の保存に使える（再取得不要）");
    }

    /// <summary>
    /// 値オブジェクトを生成しない図でも、After の blob の書き込みは、主キーの列（int）の型と違う整数・decimal のキーを値で比べて行を見つけ、
    /// 値の違うキーは行に当てず、別の種類のキーは断る
    /// </summary>
    /// <remarks>
    /// 型 × 値の全部の組は、値オブジェクトを生成する図で実装先どうしの一致のシナリオ（<c>hook-write-key-type-*</c>）が流す。キーを開く
    /// コードは値オブジェクトの有無で別に生成されるので、ここは答えの種類ごとに 1 つを流す。
    /// </remarks>
    [Theory(
        DisplayName = "[Concurrency/InMemory] SaveAsync: After の blob の書き込みとストアの Find は、列の型と違うキーを値で比べる"
    )]
    [InlineData("long", "True")]
    [InlineData("decimal", "True")]
    [InlineData("long-out-of-range", "False")]
    [InlineData("text", "ArgumentException")]
    public async Task SaveAsync_AfterWritesBinaryColumn_KeyOfOtherType_ComparesByValue(
        string keyKind,
        string expected
    )
    {
        await ResetAndSeedAsync();

        object key = keyKind switch
        {
            "long" => (long)SeededRootId,
            "decimal" => (decimal)SeededRootId,
            "long-out-of-range" => (1L << 32) + SeededRootId,
            _ => "1",
        };
        byte[] payload = [7, 8, 9];
        var hook = new KeyedBinaryWritingHook(key, payload);
        var documents = new InMemoryDocumentRepository(_store, new SaveHookRegistry().Add(hook));
        var before = await ReadPayloadAsync();

        var document = await documents.GetByIdAsync(SeededRootId, Ct);
        document!.Title = "by-me";
        document.MarkUpdated();
        await documents.SaveAsync(document, cancellationToken: Ct);

        hook.Answer.Should().Be(expected);
        (await ReadPayloadAsync()).Should().Equal(expected == "True" ? payload : before);

        // ストアの公開の口も同じキーで同じ行を見つける
        var find = () => _store.Find<DocumentEntity>(key);

        if (expected == nameof(ArgumentException))
        {
            find.Should().Throw<ArgumentException>().WithParameterName("key");
        }
        else
        {
            (find() is not null).Should().Be(expected == "True");
        }

        async Task<byte[]?> ReadPayloadAsync() =>
            (
                await Documents
                    .Query()
                    .Where(d => d.DocumentId == SeededRootId)
                    .WithUnboundedBinary()
                    .FirstOrDefaultAsync(Ct)
            )!.Payload;
    }

    /// <summary>After 待機中の他者の書き込みと、保存が書く列・書かない列の公開の結果</summary>
    /// <remarks>
    /// <para>
    /// 保存の形 <paramref name="shape"/> は 3 つ。<c>hook-blob</c>＝題名を更新し、After が同じ行の除外 blob（payload）を書く。
    /// <c>hook-blob-other-row</c>＝題名を更新し、After が保存の書かない別の行の blob だけを書く（その行は列 1 つだけの書き込み）。
    /// <c>update-preserving-blob</c>＝blob を読まずに題名だけを更新する。他者の手 <paramref name="other"/> は、After が書く行への
    /// 題名の更新（<c>title</c>）・blob の書き込み（<c>blob</c>）・行の削除（<c>delete</c>）。
    /// </para>
    /// <para>
    /// ForceOverwrite の後勝ちは列ごと：保存が書いた列（題名・After が書いた blob）は保存の値、書かなかった列（blob を読まない
    /// 更新の payload・blob だけを書いた行の題名）は公開の時点のストアの値になる。行が消えていれば NotFound。Optimistic は
    /// 他者の変更を版で見つけて Modified（削除は NotFound）で断り、他者の書き込みを残す。
    /// </para>
    /// </remarks>
    [Theory(
        DisplayName = "[Concurrency/InMemory] SaveAsync: After 待機中の他者の書き込みと、保存が書かない列"
    )]
    [MemberData(nameof(WriteDuringAfterCases))]
    public async Task SaveAsync_WriteDuringAfter_KeepsColumnsTheSaveDidNotWrite(
        string shape,
        string other,
        ConcurrencyChoice mode
    )
    {
        await ResetAndSeedAsync();
        var plain = Documents;

        // 他者が書く行（After が blob を書く行）と、その行の種の題名
        var (target, seededTitle) =
            shape == "hook-blob-other-row"
                ? (SeededRootId, "alpha")
                : (SeededChildlessRootId, "beta");
        (await plain.WritePayloadAsync(target, new MemoryStream([1, 1]), cancellationToken: Ct))
            .Should()
            .BeTrue();

        var hook = new GatedBinaryWritingHook(
            shape == "update-preserving-blob" ? null : [9, 9],
            shape == "hook-blob-other-row" ? target : null
        );
        var documents = new InMemoryDocumentRepository(_store, new SaveHookRegistry().Add(hook));

        var mine = await documents.GetByIdAsync(SeededChildlessRootId, Ct);
        mine!.Title = "by-me";
        mine.MarkUpdated();

        var saving = documents.SaveAsync(
            mine,
            new SaveOptions { Mode = Translate(mode) },
            cancellationToken: Ct
        );
        await hook.Entered.Task;

        switch (other)
        {
            case "title":
                await BumpByAnotherUserAsync(target, "by-another-user");
                break;
            case "blob":
                (
                    await plain.WritePayloadAsync(
                        target,
                        new MemoryStream([7, 7]),
                        cancellationToken: Ct
                    )
                )
                    .Should()
                    .BeTrue();
                break;
            case "delete":
                (await plain.DeleteAsync(target, Ct)).Should().BeTrue();
                break;
        }

        hook.Release.TrySetResult();
        var act = async () => await saving;

        if (other == "delete" || mode == ConcurrencyChoice.Optimistic)
        {
            (await act.Should().ThrowAsync<SaveConflictException>())
                .Which.Reason.Should()
                .Be(other == "delete" ? SaveConflictReason.NotFound : SaveConflictReason.Modified);
            var left = await ReadStoredAsync(target);

            if (other == "delete")
            {
                left.Should().BeNull("断った保存は行を復活させない");
            }
            else
            {
                left!.Title.Should().Be(other == "title" ? "by-another-user" : seededTitle);
            }

            (await ReadStoredAsync(SeededChildlessRootId))
                ?.Title.Should()
                .NotBe("by-me", "断った保存は何も書かない");
            return;
        }

        await act.Should().NotThrowAsync();
        var saved = await ReadStoredAsync(SeededChildlessRootId);
        saved!.Title.Should().Be("by-me", "保存が書いた列は、他者が書いていても保存の値");
        mine.RowVer.Should().Equal(saved.RowVer, "呼び出し元へは公開された版が渡る");

        var stored = await ReadStoredAsync(target);
        stored!
            .Title.Should()
            .Be(
                shape == "hook-blob-other-row"
                    ? (other == "title" ? "by-another-user" : seededTitle)
                    : "by-me",
                "blob だけを書いた行の題名は、公開の時点のストアの値"
            );
        stored
            .Payload.Should()
            .Equal(
                shape == "update-preserving-blob" && other == "blob" ? [7, 7]
                    : shape == "update-preserving-blob" ? [1, 1]
                    : [9, 9],
                "After が書いた blob は保存の値、保存が書かない blob は公開の時点のストアの値"
            );

        async Task<DocumentEntity?> ReadStoredAsync(int id) =>
            await plain
                .Query()
                .Where(d => d.DocumentId == id)
                .WithUnboundedBinary()
                .FirstOrDefaultAsync(Ct);
    }

    /// <summary><see cref="SaveAsync_WriteDuringAfter_KeepsColumnsTheSaveDidNotWrite"/> の行（保存の形 × 他者の手 × 版の扱いの全積）</summary>
    public static TheoryData<string, string, ConcurrencyChoice> WriteDuringAfterCases()
    {
        var data = new TheoryData<string, string, ConcurrencyChoice>();

        foreach (
            var shape in new[] { "hook-blob", "hook-blob-other-row", "update-preserving-blob" }
        )
        {
            foreach (var other in new[] { "title", "blob", "delete" })
            {
                foreach (
                    var mode in new[]
                    {
                        ConcurrencyChoice.Optimistic,
                        ConcurrencyChoice.ForceOverwrite,
                    }
                )
                {
                    data.Add(shape, other, mode);
                }
            }
        }

        return data;
    }

    /// <summary>同じ保存で同じキーを消して入れ直す間に他者が行を消すと、削除が 0 行に当たって挿入が新しい行を書く（全件必須なら削除の NotFound）</summary>
    [Theory(
        DisplayName = "[Concurrency/InMemory] SaveAsync: 消して入れ直す保存の After 待機中の他者削除"
    )]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveAsync_RemoveAndAddSameKey_RowDeletedDuringAfter(bool requireAll)
    {
        await ResetAndSeedAsync();

        var hook = new GatedAfterHook<DocumentNoteEntity>();
        var notes = new InMemoryDocumentNoteRepository(
            _store,
            new SaveHookRegistry().Add<DocumentNoteEntity>(hook)
        );

        var saving = notes.SaveAsync(
            [Transient(RowState.Removed), Transient(RowState.Added)],
            new SaveOptions { RequireAllOperations = requireAll },
            cancellationToken: Ct
        );
        await hook.Entered.Task;

        (await Notes.DeleteAsync(SeededChildId, Ct)).Should().BeTrue();

        hook.Release.TrySetResult();
        var act = async () => await saving;

        if (requireAll)
        {
            (await act.Should().ThrowAsync<SaveConflictException>())
                .Which.Reason.Should()
                .Be(SaveConflictReason.NotFound, "全件必須の削除は 0 行に当たると断る");
            (await ReadChildNoteAsync(SeededChildId)).Should().BeNull("断った保存は行を足さない");
            return;
        }

        await act.Should().NotThrowAsync("削除は 0 行に当たり、挿入は新しい行を書く");
        (await ReadChildNoteAsync(SeededChildId)).Should().Be("transient");

        static DocumentNoteEntity Transient(RowState state) =>
            new()
            {
                NoteId = SeededChildId,
                DocumentId = SeededRootId,
                Note = "transient",
                RowState = state,
            };
    }

    /// <summary>
    /// After で合図を出してからテスト側の解放を待つ Save フック（ロック外で走る After の最中に、
    /// 別スレッドの更新を決定的に差し込むためのゲート）
    /// </summary>
    private sealed class GatedAfterHook<TEntity> : ISaveHook<TEntity>
        where TEntity : EntityBase
    {
        /// <summary>After に到達したことを知らせる合図</summary>
        public TaskCompletionSource Entered { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>After を先へ進めてよいことをテスト側が知らせる合図</summary>
        public TaskCompletionSource Release { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>解放されたあとに例外を投げるか</summary>
        public bool ThrowOnAfter { get; init; }

        public async Task AfterSaveAsync(
            TEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            Entered.TrySetResult();
            await Release.Task;

            if (ThrowOnAfter)
            {
                throw new InvalidOperationException("after-boom");
            }
        }
    }

    /// <summary>After で除外列 blob を書き込む Save フック（保存フェーズの後に版がもう一段進む経路の再現用）</summary>
    private sealed class BinaryWritingHook(byte[] payload) : ISaveHook<DocumentEntity>
    {
        public async Task AfterSaveAsync(
            DocumentEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) =>
            await context.WriteBinaryColumnAsync(
                nameof(DocumentEntity.Payload),
                entity.DocumentId,
                new MemoryStream(payload),
                cancellationToken: cancellationToken
            );
    }

    /// <summary>After で、渡されたキー（型を問わない）の行の除外列 blob を書き、答え（戻り値か例外の型の名前）を控える Save フック</summary>
    private sealed class KeyedBinaryWritingHook(object key, byte[] payload)
        : ISaveHook<DocumentEntity>
    {
        /// <summary>書き込みの答え</summary>
        public string? Answer { get; private set; }

        public async Task AfterSaveAsync(
            DocumentEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            try
            {
                var written = await context.WriteBinaryColumnAsync(
                    nameof(DocumentEntity.Payload),
                    key,
                    new MemoryStream(payload),
                    cancellationToken: cancellationToken
                );
                Answer = written.ToString();
            }
            catch (ArgumentException exception)
            {
                Answer = exception.GetType().Name;
            }
        }
    }

    /// <summary>After で除外 blob を書いて（<c>null</c> なら書かずに。書く行は <c>targetId</c>、省けば保存した行）合図を出し、テスト側の解放を待つ Save フック</summary>
    private sealed class GatedBinaryWritingHook(byte[]? payload, int? targetId = null)
        : ISaveHook<DocumentEntity>
    {
        /// <summary>After に到達したことを知らせる合図</summary>
        public TaskCompletionSource Entered { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>After を先へ進めてよいことをテスト側が知らせる合図</summary>
        public TaskCompletionSource Release { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task AfterSaveAsync(
            DocumentEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            if (payload is not null)
            {
                await context.WriteBinaryColumnAsync(
                    nameof(DocumentEntity.Payload),
                    targetId ?? entity.DocumentId,
                    new MemoryStream(payload),
                    cancellationToken: cancellationToken
                );
            }

            Entered.TrySetResult();
            await Release.Task;
        }
    }

    /// <summary>After が見た版を記録し、任意で例外を投げる Save フック（版の反映タイミング検証用）</summary>
    private sealed class RowVersionCapturingHook : ISaveHook<DocumentEntity>
    {
        /// <summary>After で例外を投げるか（true の間は保存が丸ごと巻き戻る）</summary>
        public bool ThrowOnAfter { get; set; } = true;

        /// <summary>After が呼ばれた時点でエンティティが持っていた版</summary>
        public byte[]? SeenRowVersion { get; private set; }

        public Task AfterSaveAsync(
            DocumentEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            SeenRowVersion = entity.RowVer;

            if (ThrowOnAfter)
            {
                throw new InvalidOperationException("after-boom");
            }

            return Task.CompletedTask;
        }
    }
}
