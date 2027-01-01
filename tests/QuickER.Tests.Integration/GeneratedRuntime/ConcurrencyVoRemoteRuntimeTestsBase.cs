using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedConcurrencyFixture;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 楽観排他のランタイムスイートを <b>rowversion 列 × 値オブジェクト</b>の図で、<b>実 HTTP のリモート 3 階層</b>へ
/// 流す派生の共通部（Kestrel を 127.0.0.1 の空きポートで in-process 起動し、クライアントは生成された HTTP リモート実装だけを使う）
/// </summary>
/// <remarks>
/// <para>
/// 版は列の値（<c>Values</c>・<c>Saved</c>）が転送の設定（<c>RemoteJson.Options</c>）で直列化して運ぶので、VO 有効時は
/// 版の列も値オブジェクトのまま往復する。基底 <see cref="ConcurrencyRuntimeTestsBase{TEntity, TConflictException}"/> の
/// シナリオ（子の表も版を持つ親子のグラフ保存を含む）が緑になること自体が、その往復の実証になる。
/// </para>
/// <para>
/// 派生は、サーバーの DI（どの実装先のリポジトリを置くか）と、保存先を空にする処理だけを差し込む。
/// 「他者による更新」は、別に取得した最新のインスタンスをリモート越しに更新して作る（手元のインスタンスの版は古いまま残る）。
/// </para>
/// </remarks>
public abstract class ConcurrencyVoRemoteRuntimeTestsBase
    : ConcurrencyRemoteRuntimeTestsBase<GadgetEntity, SaveConflictException>
{
    /// <summary>サーバー側の DI に、リモート面を転送するリポジトリを登録する</summary>
    protected abstract void RegisterRepositories(IServiceCollection services);

    /// <summary>リポジトリと、削除の印を外すフックを登録する</summary>
    protected sealed override void RegisterServerServices(IServiceCollection services)
    {
        RegisterRepositories(services);
        services.AddSingleton<ISaveHook<FolderEntity>, KeepRemovedChildren>();
    }

    /// <summary>保存先を空にする（テストごとに空で起動するサーバーなら何もしない）</summary>
    protected abstract Task ClearStoreAsync();

    protected override void MapRemoteEndpoints(WebApplication app) =>
        app.MapGeneratedRemoteEndpoints(RemoteAccess.AllowAnonymous);

    protected override string RemotePathPrefix => RemotePaths.DefaultPrefix;

    protected override void RegisterClientServices(
        IServiceCollection services,
        Func<IServiceProvider, HttpClient> httpClientFactory
    ) => services.AddGeneratedHttpRemoteRepositories(httpClientFactory);

    /// <summary>クライアント側の gadget リモート面を解決する</summary>
    private IGadgetRemoteRepository Gadgets => Client<IGadgetRemoteRepository>();

    /// <summary>クライアント側のメモリモート面を解決する</summary>
    private IGadgetNoteRemoteRepository Notes => Client<IGadgetNoteRemoteRepository>();

    /// <summary>クライアント側のフォルダのリモート面を解決する</summary>
    private IFolderRemoteRepository Folders => Client<IFolderRemoteRepository>();

    /// <summary>中立表現の楽観排他ポリシーを、このフィクスチャの <c>ConcurrencyMode</c> へ翻訳する</summary>
    private static ConcurrencyMode Translate(ConcurrencyChoice choice) =>
        choice switch
        {
            ConcurrencyChoice.Optimistic => ConcurrencyMode.Optimistic,
            ConcurrencyChoice.ForceOverwrite => ConcurrencyMode.ForceOverwrite,
            _ => (ConcurrencyMode)99,
        };

    /// <summary>保存先を空にしてから、リモート経由でシードを投入する</summary>
    protected override async Task ResetAndSeedAsync()
    {
        await ClearStoreAsync();
        await Gadgets.InsertAsync(NewEntity(SeededRootId, "alpha"), Ct);
        await Gadgets.InsertAsync(NewEntity(SeededChildlessRootId, "beta"), Ct);
        await Notes.InsertAsync(NewNote(SeededChildId, SeededRootId, "first"), Ct);
    }

    /// <summary>gadget を組み立てる（キー・名前とも VO へ包む）</summary>
    protected override GadgetEntity NewEntity(int id, string title) =>
        new() { GadgetId = GadgetIdValue.Create(id), Name = NameValue.Create(title) };

    /// <summary>メモ（子）を組み立てる</summary>
    private static GadgetNoteEntity NewNote(int noteId, int gadgetId, string note) =>
        new()
        {
            NoteId = NoteIdValue.Create(noteId),
            GadgetId = GadgetIdValue.Create(gadgetId),
            Note = NoteValue.Create(note),
        };

    protected override Task InsertAsync(GadgetEntity entity) => Gadgets.InsertAsync(entity, Ct);

    protected override Task<GadgetEntity?> GetAsync(int id) =>
        Gadgets.GetByIdAsync(GadgetIdValue.Create(id), Ct);

    /// <summary>リモート面は <c>Query()</c> を持たないため、親と子を別々に取得してグラフを組み立てる</summary>
    protected override async Task<GadgetEntity?> GetWithChildrenAsync(int id)
    {
        var root = await GetAsync(id);

        if (root is null)
        {
            return null;
        }

        var child = await Notes.GetByIdAsync(NoteIdValue.Create(SeededChildId), Ct);

        if (child is not null)
        {
            root.GadgetNotes.Add(child);
        }

        return root;
    }

    protected override string GetTitle(GadgetEntity entity) => entity.Name.Value;

    protected override void SetTitle(GadgetEntity entity, string title) =>
        entity.Name = NameValue.Create(title);

    protected override byte[]? GetRowVersion(GadgetEntity entity) => entity.RowVer?.Value;

    protected override void SetRowVersion(GadgetEntity entity, byte[] rowVersion) =>
        entity.RowVer = RowVerValue.Create(rowVersion);

    protected override void MarkAdded(GadgetEntity entity) => entity.MarkAdded();

    protected override void MarkUpdated(GadgetEntity entity) => entity.MarkUpdated();

    protected override void MarkRemoved(GadgetEntity entity) => entity.MarkRemoved();

    protected override Task<bool> UpdateAsync(
        GadgetEntity entity,
        ConcurrencyChoice mode = ConcurrencyChoice.Optimistic
    ) => Gadgets.UpdateAsync(entity, Translate(mode), Ct);

    protected override async Task<int> SaveAsync(
        GadgetEntity entity,
        ConcurrencyChoice mode = ConcurrencyChoice.Optimistic,
        bool insertWhenUpdateMissing = false
    ) =>
        (
            await Gadgets.SaveAsync(
                entity,
                new SaveOptions
                {
                    InsertWhenUpdateMissing = insertWhenUpdateMissing,
                    Mode = Translate(mode),
                },
                cancellationToken: Ct
            )
        ).Count;

    /// <summary>別途取得した最新インスタンス経由で更新する（手元のインスタンスの版は古いまま残る）</summary>
    protected override async Task BumpByAnotherUserAsync(int id, string title)
    {
        var fresh = await GetAsync(id);
        fresh.Should().NotBeNull();

        fresh!.Name = NameValue.Create(title);
        (await Gadgets.UpdateAsync(fresh, cancellationToken: Ct)).Should().BeTrue();
    }

    protected override void EditFirstChild(GadgetEntity root, string note)
    {
        var child = root.GadgetNotes.First();
        child.Note = NoteValue.Create(note);
        child.MarkUpdated();
    }

    protected override void AttachNewChild(GadgetEntity root, int childId, string note)
    {
        var child = NewNote(childId, root.GadgetId.Value, note);
        child.MarkAdded();
        root.GadgetNotes.Add(child);
    }

    protected override bool IsGraphUnchanged(GadgetEntity root) =>
        root.RowState == RowState.Unchanged
        && root.GadgetNotes.All(note => note.RowState == RowState.Unchanged);

    protected override async Task<int> SaveManyAsync(IReadOnlyList<GadgetEntity> roots) =>
        (await Gadgets.SaveAsync(roots, cancellationToken: Ct)).Count;

    protected override (string Reason, string? EntityTypeName, string? Key) Describe(
        SaveConflictException exception
    ) => (exception.Reason.ToString(), exception.EntityTypeName, exception.Key);

    protected override async Task<string?> ReadChildNoteAsync(int noteId) =>
        (await Notes.GetByIdAsync(NoteIdValue.Create(noteId), Ct))?.Note.Value;

    /// <summary>
    /// 削除の印で送った行をサーバーの Before が更新へ戻しても、その下の書かれた行は状態も版も手元へ届き、次の保存が偽の競合にならない
    /// </summary>
    /// <remarks>
    /// フォルダ 1（更新）→ フォルダ 2（削除の印）→ フォルダ 3（更新）。フォルダ 1 の Before がフォルダ 2 の印を外す
    /// （<see cref="KeepRemovedChildren"/>）ので、削除が子へ広がらない保存でも、サーバーはフォルダ 3 まで書く。
    /// </remarks>
    [Theory(
        DisplayName = "リモート: サーバーのフックが削除の印を外した行の下も、書かれた行の版が届き、次の保存が競合しない"
    )]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Save_HookKeepsRemovedParent_NextSaveDoesNotConflict(bool cascadeDelete)
    {
        await ClearStoreAsync();
        var leaf = NewFolder(3, 2);
        var middle = NewFolder(2, 1, leaf);
        var root = NewFolder(1, null, middle);
        (await Folders.SaveAsync(root, cancellationToken: Ct)).Count.Should().Be(3);
        root.Name = NameValue.Create(KeepRemovedChildren.FolderName);
        root.MarkUpdated();
        middle.MarkRemoved();
        leaf.Name = NameValue.Create("first");
        leaf.MarkUpdated();

        var result = await Folders.SaveAsync(
            root,
            new SaveOptions { CascadeDelete = cascadeDelete },
            cancellationToken: Ct
        );

        result.Count.Should().Be(3);
        leaf.RowState.Should().Be(RowState.Unchanged);

        leaf.Name = NameValue.Create("second");
        leaf.MarkUpdated();
        (await Folders.SaveAsync(root, cancellationToken: Ct)).Count.Should().Be(1);
        (await Folders.GetByIdAsync(FolderIdValue.Create(3), Ct))!.Name.Value.Should().Be("second");
    }

    /// <summary>
    /// 変更なしの子 2 段を連れた削除の応答は、子の値を運ばない：消えた子（印のある根だけが値を持つ）も、フックが根の削除を飛ばして
    /// 保存が届かなかった子も、クライアントの結果には出ないので応答の本文で見る
    /// </summary>
    /// <param name="skip">フックが根の削除を飛ばすか（子へ広げない削除にする）</param>
    [Theory(DisplayName = "リモート: 削除の応答は、触っていない子の値を運ばない")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Save_DeletionResponse_LeavesOutUntouchedChildren(bool skip)
    {
        await ClearStoreAsync();
        var root = NewFolder(1, null, NewFolder(2, 1, NewFolder(3, 2)));
        root.Name = NameValue.Create(skip ? KeepRemovedChildren.SkippedName : "plain");
        (await Folders.SaveAsync(root, cancellationToken: Ct)).Count.Should().Be(3);
        root.MarkRemoved();
        using var http = new HttpClient();

        using var response = await http.PostAsJsonAsync(
            $"{BaseUrl}{RemotePathPrefix}/Folder/Save",
            new RemoteSaveRequest<FolderEntity>(
                root,
                CascadeSave: true,
                CascadeDelete: !skip,
                InsertWhenUpdateMissing: false
            ),
            RemoteJson.Options,
            Ct
        );

        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<RemoteSaveResult>(
            RemoteJson.Options,
            Ct
        );
        result!.Affected.Should().Be(skip ? 0 : 3);
        result
            .Rows!.Select(row => row.Outcome)
            .Should()
            .Equal(
                skip
                    ?
                    [
                        RemoteRowOutcome.LeftAlone,
                        RemoteRowOutcome.NotReached,
                        RemoteRowOutcome.NotReached,
                    ]
                    : [RemoteRowOutcome.Deleted, RemoteRowOutcome.Deleted, RemoteRowOutcome.Deleted]
            );
        result.Rows!.Select(row => row.Values is not null).Should().Equal(true, false, false);
    }

    /// <summary>新しいフォルダを組み立てる</summary>
    private static FolderEntity NewFolder(int id, int? parentId, params FolderEntity[] children)
    {
        var folder = new FolderEntity
        {
            FolderId = FolderIdValue.Create(id),
            Name = NameValue.Create("seed"),
            ParentId = parentId is { } parent ? FolderIdValue.Create(parent) : null,
            Folders = new List<FolderEntity>(children),
        };
        folder.MarkAdded();
        return folder;
    }

    /// <summary>
    /// 名前が <see cref="FolderName"/> のフォルダを更新するとき、削除の印のある子を更新へ戻し、名前が <see cref="SkippedName"/> の
    /// フォルダの削除を飛ばすフック
    /// </summary>
    private sealed class KeepRemovedChildren : ISaveHook<FolderEntity>
    {
        /// <summary>印を外すフォルダの名前</summary>
        public const string FolderName = "keep-children";

        /// <summary>削除を飛ばすフォルダの名前</summary>
        public const string SkippedName = "skip-deletion";

        public Task<SaveHookDecision> BeforeSaveAsync(
            FolderEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            if (operation == SaveOperation.Update && entity.Name.Value == FolderName)
            {
                foreach (var child in entity.Folders.Where(child => child.IsRemoved))
                {
                    child.RowState = RowState.Updated;
                }
            }

            return Task.FromResult(
                operation == SaveOperation.Delete && entity.Name.Value == SkippedName
                    ? SaveHookDecision.Skip("kept")
                    : SaveHookDecision.Proceed
            );
        }
    }
}
