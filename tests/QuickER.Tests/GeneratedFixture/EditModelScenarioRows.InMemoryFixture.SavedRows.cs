using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.GeneratedInMemoryFixture;

/// <summary>
/// em-saved-single-rows：単一のカスケード子（顧客のプロフィール）の、削除を保存した後の決着と、親の間の移動
/// </summary>
/// <remarks>
/// 手の組み合わせは操作の列のエンジンの単一の子の世界が総当たりで見る。ここには、その世界が持たない 2 つの根の間の移動と、
/// 一覧から外した行を単一の子にする形、親の <c>AcceptChanges</c> の後の手だけを置く。
/// </remarks>
internal static partial class EditModelScenarioRows
{
    private static readonly RowTag SavedDeletionTag = RowTag.Ledger(
        "editmodel-saved-deletion-settled"
    );

    private static readonly RowTag MoveRowTag = RowTag.Ledger("editmodel-move-between-parents");

    /// <summary>em-saved-single-rows：単一の子の決着と移動</summary>
    internal static ScenarioTable<EditModelSavedSingleCase> SavedSingles =>
        new(
            EngineIds.GeneratedRuntime,
            [
                Single(
                    "single-deleted-accept-changes-abandons-edit",
                    "単一の子の削除を保存した親の AcceptChanges も行の編集を打ち切り、後の CancelEdit は店に無い行を元の状態へ戻さない。MarkAdded で挿入できる",
                    SavedDeletionTag,
                    async desk =>
                    {
                        var profile = desk.First.CustomerProfile!;
                        profile.BeginEdit();
                        profile.MarkRemoved();
                        await desk.SaveAsync(desk.First);
                        desk.First.AcceptChanges();

                        profile.CancelEdit();
                        profile.IsRemoved.Should().BeTrue();
                        profile.MarkAdded();
                        await desk.SaveAsync(desk.First);

                        (await desk.ProfilesAsync()).Should().Be("10>1");
                    }
                ),
                Single(
                    "single-deletion-saved-in-view-stays-deleted",
                    "見せる一覧から外してその一覧の保存で消した単一の子は、親に「削除」のまま残り、親の保存で店へ戻らない。MarkAdded を付けると入る",
                    SavedDeletionTag,
                    async desk =>
                    {
                        var profile = desk.First.CustomerProfile!;
                        var selected = new EditModelCollection<CustomerProfileEditModel>
                        {
                            profile,
                        };
                        selected.Remove(profile);
                        await desk.SaveProfilesAsync(selected);
                        (await desk.ProfilesAsync()).Should().BeEmpty();
                        desk.First.CustomerProfile.Should().BeSameAs(profile);
                        profile.IsRemoved.Should().BeTrue();

                        await desk.SaveAndAcceptAsync(desk.First);
                        (await desk.ProfilesAsync()).Should().BeEmpty();

                        profile.MarkAdded();
                        await desk.SaveAndAcceptAsync(desk.First);
                        (await desk.ProfilesAsync()).Should().Be("10>1");
                    }
                ),
                .. new[] { "accept-changes", "accept-removed" }.Select(acceptance =>
                    Single(
                        $"single-deletion-in-view-stays-deleted-{acceptance}",
                        $"見せる一覧の保存で消した単一の子は、見せる一覧の {acceptance} で受け入れても、親に「削除」のまま残り、親の保存で店へ戻らない",
                        SavedDeletionTag,
                        async desk =>
                        {
                            var profile = desk.First.CustomerProfile!;
                            var selected = new EditModelCollection<CustomerProfileEditModel>
                            {
                                profile,
                            };
                            selected.Remove(profile);
                            await desk.SaveProfilesAsync(
                                selected,
                                acceptance == "accept-changes"
                                    ? () => selected.AcceptChanges()
                                    : selected.AcceptRemoved
                            );
                            (await desk.ProfilesAsync()).Should().BeEmpty();
                            profile.IsRemoved.Should().BeTrue();

                            await desk.SaveAndAcceptAsync(desk.First);
                            (await desk.ProfilesAsync()).Should().BeEmpty();
                        }
                    )
                ),
                Single(
                    "single-deletion-by-parent-stays-deleted-accept-changes",
                    "削除の印を付けて親の保存で消した単一の子は、親の AcceptChanges の後も見せる一覧に「削除」のまま残り、見せる一覧の保存で店へ戻らない",
                    SavedDeletionTag,
                    async desk =>
                    {
                        var profile = desk.First.CustomerProfile!;
                        var selected = new EditModelCollection<CustomerProfileEditModel>
                        {
                            profile,
                        };
                        profile.MarkRemoved();
                        await desk.SaveAsync(desk.First);
                        desk.First.AcceptChanges();
                        selected.Should().Equal(profile);
                        profile.IsRemoved.Should().BeTrue();

                        await desk.SaveProfilesAsync(selected);
                        (await desk.ProfilesAsync()).Should().BeEmpty();
                        selected.Should().BeEmpty();
                    }
                ),
                Single(
                    "single-moved-keeps-new-parent",
                    "単一の子を先に移した先へ代入してから元の親を null にしても、子の親は移した先のまま",
                    MoveRowTag,
                    async desk =>
                    {
                        var profile = desk.First.CustomerProfile!;
                        profile.BindingCustomerId = "2";
                        desk.Second.CustomerProfile = profile;
                        desk.First.CustomerProfile = null;

                        profile.ParentModel.Should().BeSameAs(desk.Second);
                        await desk.SaveAndAcceptAsync(desk.Second);
                        await desk.SaveAndAcceptAsync(desk.First);
                        (await desk.ProfilesAsync()).Should().Be("10>2");
                    }
                ),
                Single(
                    "single-moved-without-foreign-key-refused",
                    "外部キーを直さずに単一の子を別の親へ直に付け替えると、ほかに変更が無くても、保存は書く前に名指しで断られる",
                    MoveRowTag,
                    async desk =>
                    {
                        var profile = desk.First.CustomerProfile!;
                        desk.Second.CustomerProfile = profile;
                        desk.First.CustomerProfile = null;

                        profile.IsUpdated.Should().BeTrue();
                        var save = () => desk.SaveAsync(desk.Second);
                        (await save.Should().ThrowAsync<InvalidOperationException>())
                            .Which.Message.Should()
                            .ContainAll(
                                "The graph cannot be saved",
                                nameof(CustomerProfileEntity),
                                "10"
                            );
                        (await desk.ProfilesAsync()).Should().Be("10>1");
                    }
                ),
                Single(
                    "single-taken-from-parent-list-afterwards",
                    "親を持つ一覧の行を単一の子にしてから、一覧の外し方（Remove・置き換え・Clear）のどれで外しても、行は消えずに移した先で更新される",
                    MoveRowTag,
                    async _ =>
                    {
                        Action<
                            EditModelCollection<CustomerProfileEditModel>,
                            CustomerProfileEditModel
                        >[] leaves =
                        [
                            (list, row) => list.Remove(row),
                            (list, _) => list[0] = new CustomerProfileMapper().CreateEditModel(),
                            (list, _) => list.Clear(),
                        ];

                        foreach (var leave in leaves)
                        {
                            var desk = await EditModelSavedSingleDesk.CreateAsync();
                            var profile = desk.First.CustomerProfile!;
                            desk.First.CustomerProfile = null;
                            var list = new EditModelCollection<CustomerProfileEditModel>
                            {
                                profile,
                            };
                            list.OwnerModel = desk.First;

                            profile.BindingCustomerId = "2";
                            desk.Second.CustomerProfile = profile;
                            profile.ParentCollection.Should().BeNull();
                            leave(list, profile);

                            list.RemovedItems.Should().BeEmpty();
                            profile.ParentModel.Should().BeSameAs(desk.Second);
                            profile.IsUpdated.Should().BeTrue();
                            await desk.SaveAndAcceptAsync(desk.Second);
                            (await desk.ProfilesAsync()).Should().Be("10>2");
                        }
                    }
                ),
                Single(
                    "single-marked-then-moved-to-discarded-parent-stays",
                    "削除の印を付けた単一の子を新しい親へ移し、その親を保存せずに捨てると、消すのを待つ一覧が無いので、子は店に残る",
                    MoveRowTag,
                    async desk =>
                    {
                        var customers = new EditModelCollection<CustomerEditModel> { desk.First };
                        var fresh = desk.Mapper.CreateEditModel();
                        fresh.BindingCustomerId = "3";
                        fresh.BindingName = "n3";
                        fresh.IsAdded.Should().BeTrue();
                        customers.Add(fresh);

                        var profile = desk.First.CustomerProfile!;
                        profile.MarkRemoved();
                        desk.First.CustomerProfile = null;
                        profile.BindingCustomerId = "3";
                        fresh.CustomerProfile = profile;
                        customers.Remove(fresh);

                        await desk.SaveListAsync(customers);
                        (await desk.ProfilesAsync()).Should().Be("10>1");
                        profile.IsRemoved.Should().BeTrue();
                        customers.HasChanges.Should().BeFalse();
                    }
                ),
                Single(
                    "single-marked-then-cleared-before-save-stays",
                    "削除の印を付けた単一の子を、保存する前に null の代入で手放すと、子は店に残る。親の欄に置いたまま保存すれば消える",
                    MoveRowTag,
                    async desk =>
                    {
                        desk.First.CustomerProfile!.MarkRemoved();
                        desk.First.CustomerProfile = null;
                        await desk.SaveAndAcceptAsync(desk.First);
                        (await desk.ProfilesAsync()).Should().Be("10>1");
                        desk.First.HasGraphChanges().Should().BeFalse();

                        var kept = await EditModelSavedSingleDesk.CreateAsync();
                        kept.First.CustomerProfile!.MarkRemoved();
                        await kept.SaveAndAcceptAsync(kept.First);
                        kept.First.CustomerProfile = null;
                        (await kept.ProfilesAsync()).Should().BeEmpty();
                        kept.First.HasGraphChanges().Should().BeFalse();
                    }
                ),
                Single(
                    "single-replaced-clears-parent",
                    "元の親に付いたままの単一の子を null にすると、子の親も null になる",
                    MoveRowTag,
                    desk =>
                    {
                        var profile = desk.First.CustomerProfile!;
                        desk.First.CustomerProfile = null;

                        profile.ParentModel.Should().BeNull();
                        return Task.CompletedTask;
                    }
                ),
                Single(
                    "single-taken-from-list-cancels-removal",
                    "一覧から外した行を単一の子に代入すると、一覧の削除の追跡が解け、行は更新される",
                    MoveRowTag,
                    async desk =>
                    {
                        var profile = desk.First.CustomerProfile!;
                        desk.First.CustomerProfile = null;
                        var list = new EditModelCollection<CustomerProfileEditModel> { profile };
                        list.Remove(profile);
                        profile.IsRemoved.Should().BeTrue();

                        profile.BindingCustomerId = "2";
                        desk.Second.CustomerProfile = profile;

                        list.RemovedItems.Should().BeEmpty();
                        profile.IsUpdated.Should().BeTrue();
                        await desk.SaveAndAcceptAsync(desk.Second);
                        (await desk.ProfilesAsync()).Should().Be("10>2");
                    }
                ),
                Single(
                    "single-discarded-accept-changes-keeps-edit",
                    "足して消した新しい単一の子は保存に入らないので、親の AcceptChanges は行の編集を打ち切らず、CancelEdit で新しい行へ戻る",
                    SavedDeletionTag,
                    async desk =>
                    {
                        var profile = desk.AddProfile(desk.Second, 20);
                        profile.BeginEdit();
                        profile.MarkRemoved();
                        await desk.SaveAsync(desk.Second);
                        desk.Second.AcceptChanges();

                        profile.CancelEdit();
                        profile.IsAdded.Should().BeTrue();
                        await desk.SaveAndAcceptAsync(desk.Second);
                        (await desk.ProfilesAsync()).Should().Be("10>1 20>2");
                    }
                ),
                Single(
                    "single-below-deleted-root-mark-added",
                    "削除を保存した根を MarkAdded すると、単一の子も挿入する",
                    SavedDeletionTag,
                    async desk =>
                    {
                        desk.First.MarkRemoved();
                        await desk.SaveAndAcceptAsync(desk.First);
                        (await desk.ProfilesAsync()).Should().BeEmpty();

                        desk.First.MarkAdded();
                        desk.First.CustomerProfile!.IsAdded.Should().BeTrue();
                        await desk.SaveAndAcceptAsync(desk.First);
                        (await desk.ProfilesAsync()).Should().Be("10>1");
                    }
                ),
                Single(
                    "single-deletion-skipped-by-hook-is-retried",
                    "削除をフックが飛ばした単一の子は、消した行にならずに Removed のまま残り、次の保存が消す",
                    SavedDeletionTag,
                    async desk =>
                    {
                        var profile = desk.First.CustomerProfile!;
                        profile.MarkRemoved();
                        var entity = desk.Mapper.CreateEntity(desk.First, includeRemoved: true);
                        await desk.SaveEntityAsync(entity, skipDeletes: true);
                        desk.Mapper.AcceptSaved(desk.First, entity);
                        (await desk.ProfilesAsync()).Should().Be("10>1");
                        profile.IsRemoved.Should().BeTrue();

                        await desk.SaveAndAcceptAsync(desk.First);
                        (await desk.ProfilesAsync()).Should().BeEmpty();
                    }
                ),
                Single(
                    "single-put-below-deleted-root-is-not-built",
                    "保存済みの単一の子を、消した根の下へ移しても、消した根の保存には載らず、店に残る",
                    MoveRowTag,
                    async desk =>
                    {
                        var profile = desk.AddProfile(desk.Second, 20);
                        await desk.SaveAndAcceptAsync(desk.Second);
                        desk.First.MarkRemoved();
                        await desk.SaveAndAcceptAsync(desk.First);

                        desk.Second.CustomerProfile = null;
                        desk.First.CustomerProfile = profile;
                        var entity = desk.Mapper.CreateEntity(desk.First, includeRemoved: true);
                        entity.RowState.Should().Be(RowState.Unchanged);
                        entity.CustomerProfile.Should().BeNull();
                        await desk.SaveEntityAsync(entity);
                        (await desk.ProfilesAsync()).Should().Be("20>2");
                    }
                ),
                Single(
                    "single-below-accepted-removal-inserts",
                    "組み立てずに AcceptRemoved で削除を確定した根を戻すと、単一の子も挿入する行になる",
                    SavedDeletionTag,
                    desk =>
                    {
                        var customers = new EditModelCollection<CustomerEditModel> { desk.First };
                        customers.Remove(desk.First);
                        customers.AcceptRemoved();
                        customers.Add(desk.First);

                        desk.First.IsAdded.Should().BeTrue();
                        desk.First.CustomerProfile!.IsAdded.Should().BeTrue();
                        return Task.CompletedTask;
                    }
                ),
                Single(
                    "single-new-touched-after-save-then-marked-deletes",
                    "保存が挿入した単一の子の Entity に印を付け直し、画面では削除の印を付けても、保存先にある行として次の保存が消す",
                    SavedDeletionTag,
                    async desk =>
                    {
                        var profile = desk.AddProfile(desk.Second, 20);
                        var entity = desk.Mapper.CreateEntity(desk.Second, includeRemoved: true);
                        await desk.SaveEntityAsync(entity);
                        (await desk.ProfilesAsync()).Should().Be("10>1 20>2");

                        entity.CustomerProfile!.MarkUpdated();
                        profile.MarkRemoved();
                        desk.Mapper.AcceptSaved(desk.Second, entity);

                        await desk.SaveAndAcceptAsync(desk.Second);
                        (await desk.ProfilesAsync()).Should().Be("10>1");
                    }
                ),
                RootDeletedRow(
                    "single-moved-after-build-of-root-deletion-inserts",
                    "根の削除を組み立てた後に単一の子を別の根へ移すと、店から消えた子は新しい行になり、移した先の保存が挿入する",
                    undo: false
                ),
                RootDeletedRow(
                    "single-moved-after-build-of-undone-root-deletion-inserts",
                    "根の削除を組み立てた後に取り消し、単一の子を別の根へ移しても、店から消えた子は新しい行になる",
                    undo: true
                ),
                Single(
                    "single-attached-after-build-of-undone-root-deletion-updates",
                    "根の削除を組み立てた後に取り消し、よその単一の子を付けても、その子の行は店に残っているので更新する",
                    MoveRowTag,
                    async desk =>
                    {
                        desk.Second.MarkRemoved();
                        var entity = desk.Mapper.CreateEntity(desk.Second, includeRemoved: true);
                        desk.Second.MarkUnchanged();
                        var profile = desk.First.CustomerProfile!;
                        desk.First.CustomerProfile = null;
                        profile.BindingCustomerId = "2";
                        desk.Second.CustomerProfile = profile;
                        await desk.SaveEntityAsync(entity);
                        desk.Mapper.AcceptSaved(desk.Second, entity);

                        desk.Second.IsAdded.Should().BeTrue();
                        profile.IsUpdated.Should().BeTrue();
                        await desk.SaveAndAcceptAsync(desk.Second);
                        (await desk.ProfilesAsync()).Should().Be("10>2");
                    }
                ),
                Single(
                    "single-moved-after-build-of-skipped-root-deletion-forgets",
                    "根の削除をフックが飛ばすと、移した新しい単一の子は組み立ての記録を失い、一覧から外すとすぐに捨てられる",
                    MoveRowTag,
                    desk =>
                    {
                        var profile = desk.AddProfile(desk.Second, 20);
                        desk.Second.MarkRemoved();
                        var entity = desk.Mapper.CreateEntity(desk.Second, includeRemoved: true);
                        desk.Second.CustomerProfile = null;
                        var list = new EditModelCollection<CustomerProfileEditModel> { profile };
                        desk.Mapper.AcceptSaved(desk.Second, entity, deletionSkipped: true);

                        list.Remove(profile);
                        list.RemovedItems.Should().BeEmpty("どの保存もこの行を待っていない");
                        list.HasChanges.Should().BeFalse();
                        return Task.CompletedTask;
                    }
                ),
                MovedAfterBuildRow(
                    "single-moved-after-build-of-deletion-inserts",
                    "削除を組み立てた単一の子を別の根へ移すと、元の根の受け入れの後も移していない単一の子と同じく Removed のまま残り、MarkAdded した行を移した先の保存が挿入する",
                    delete: true
                ),
                MovedAfterBuildRow(
                    "single-moved-after-build-of-update-updates",
                    "更新を組み立てた単一の子を別の根へ移すと、移した先の受け入れでは決着せず、元の根の受け入れの後も、店での親と違う行として Updated のまま、移した先の保存が書く",
                    delete: false
                ),
            ]
        );

    /// <summary>根の削除を組み立てた後に単一の子を別の根へ移す行</summary>
    /// <param name="undo">組み立ての後に根の削除を取り消すか</param>
    private static ScenarioRow<EditModelSavedSingleCase> RootDeletedRow(
        string id,
        string description,
        bool undo
    ) =>
        Single(
            id,
            description,
            MoveRowTag,
            async desk =>
            {
                desk.First.MarkRemoved();
                var entity = desk.Mapper.CreateEntity(desk.First, includeRemoved: true);

                if (undo)
                {
                    desk.First.MarkUnchanged();
                }

                var profile = desk.First.CustomerProfile!;
                desk.First.CustomerProfile = null;
                profile.BindingCustomerId = "2";
                desk.Second.CustomerProfile = profile;
                await desk.SaveEntityAsync(entity);
                (await desk.ProfilesAsync()).Should().BeEmpty();
                desk.Mapper.AcceptSaved(desk.First, entity);

                profile.IsAdded.Should().BeTrue();
                await desk.SaveAndAcceptAsync(desk.Second);
                (await desk.ProfilesAsync()).Should().Be("10>2");
            }
        );

    /// <summary>組み立ての後に単一の子を別の根へ移し、移した先・元の順に受け入れる行</summary>
    private static ScenarioRow<EditModelSavedSingleCase> MovedAfterBuildRow(
        string id,
        string description,
        bool delete
    ) =>
        Single(
            id,
            description,
            MoveRowTag,
            async desk =>
            {
                var profile = desk.First.CustomerProfile!;
                profile.BindingBio = "edited";

                if (delete)
                {
                    profile.MarkRemoved();
                }

                var source = desk.Mapper.CreateEntity(desk.First, includeRemoved: true);
                var target = desk.Mapper.CreateEntity(desk.Second, includeRemoved: true);
                desk.First.CustomerProfile = null;
                desk.Second.CustomerProfile = profile;
                await desk.SaveEntityAsync(source);

                desk.Mapper.AcceptSaved(desk.Second, target);
                profile
                    .RowState.Should()
                    .Be(
                        delete ? RowState.Removed : RowState.Updated,
                        "移した先の保存はこの行を持たない"
                    );
                profile.IsDiscardedNewRow.Should().BeFalse();

                desk.Mapper.AcceptSaved(desk.First, source);

                if (delete)
                {
                    profile.IsRemoved.Should().BeTrue();
                    profile.MarkAdded();
                }
                else
                {
                    profile
                        .RowState.Should()
                        .Be(RowState.Updated, "店ではまだ元の根の下に在り、今の根と違う");
                }

                profile.BindingCustomerId = "2";
                await desk.SaveAndAcceptAsync(desk.Second);
                (await desk.ProfilesAsync()).Should().Be("10>2");
                desk.Second.HasGraphChanges().Should().BeFalse();
            }
        );

    private static ScenarioRow<EditModelSavedSingleCase> Single(
        string id,
        string description,
        RowTag tag,
        Func<EditModelSavedSingleDesk, Task> run
    ) =>
        new(
            id,
            null,
            description,
            new(async () => await run(await EditModelSavedSingleDesk.CreateAsync()))
        )
        {
            Tag = tag,
        };
}

/// <summary>em-saved-single-rows の入力（行ごとの手順と表明）</summary>
/// <param name="Run">手順と表明</param>
internal sealed record EditModelSavedSingleCase(Func<Task> Run);

/// <summary>em-saved-single-rows の画面と店（プロフィール 10 を持つ顧客 1 と、持たない顧客 2・インメモリ）</summary>
internal sealed class EditModelSavedSingleDesk
{
    private readonly InMemoryDataStore _store = new();

    private EditModelSavedSingleDesk()
    {
        First = Mapper.CreateEditModel(Customer(1, Profile()));
        Second = Mapper.CreateEditModel(Customer(2, null));
    }

    /// <summary>顧客の Mapper</summary>
    public CustomerMapper Mapper { get; } = new();

    /// <summary>プロフィールを持つ顧客</summary>
    public CustomerEditModel First { get; }

    /// <summary>プロフィールの無い顧客</summary>
    public CustomerEditModel Second { get; }

    /// <summary>最初の行を店へ書いた画面を作る</summary>
    public static async Task<EditModelSavedSingleDesk> CreateAsync()
    {
        var desk = new EditModelSavedSingleDesk();
        var cancellationToken = TestContext.Current.CancellationToken;
        var customers = new InMemoryCustomerRepository(desk._store);
        await customers.InsertAsync(Customer(1, null), cancellationToken);
        await customers.InsertAsync(Customer(2, null), cancellationToken);
        await new InMemoryCustomerProfileRepository(desk._store).InsertAsync(
            Profile(),
            cancellationToken
        );
        return desk;
    }

    /// <summary>新しいプロフィールを顧客に付ける</summary>
    public CustomerProfileEditModel AddProfile(CustomerEditModel customer, int id)
    {
        var profile = new CustomerProfileMapper().CreateEditModel();
        profile.BindingProfileId = id.ToString(CultureInfo.InvariantCulture);
        profile.BindingCustomerId = customer.BindingCustomerId;
        profile.BindingBio = "new";
        customer.CustomerProfile = profile;
        return profile;
    }

    /// <summary>実体を保存する（受け入れない）</summary>
    /// <param name="entity">保存する実体</param>
    /// <param name="skipDeletes">プロフィールの削除をフックが飛ばすか</param>
    public Task SaveEntityAsync(CustomerEntity entity, bool skipDeletes = false)
    {
        var repository = skipDeletes
            ? new InMemoryCustomerRepository(
                _store,
                new SaveHookRegistry().Add(new SkippingDeleteHook<CustomerProfileEntity>())
            )
            : new InMemoryCustomerRepository(_store);

        return repository.SaveAsync(
            entity,
            cancellationToken: TestContext.Current.CancellationToken
        );
    }

    /// <summary>組み立てて保存する（受け入れない）</summary>
    public Task SaveAsync(CustomerEditModel model) =>
        SaveEntityAsync(Mapper.CreateEntity(model, includeRemoved: true));

    /// <summary>プロフィールの一覧を根として組み立てて保存し、受け入れる</summary>
    /// <param name="list">プロフィールの一覧</param>
    /// <param name="accept">受け入れの手（null は Mapper の <c>AcceptSaved</c>）</param>
    public async Task SaveProfilesAsync(
        EditModelCollection<CustomerProfileEditModel> list,
        Action? accept = null
    )
    {
        var mapper = new CustomerProfileMapper();
        List<CustomerProfileEntity> entities =
        [
            .. mapper.CreateEntities(list, includeRemoved: true),
        ];
        await new InMemoryCustomerProfileRepository(_store).SaveAsync(
            entities,
            cancellationToken: TestContext.Current.CancellationToken
        );

        if (accept is null)
        {
            mapper.AcceptSaved(list, entities);
        }
        else
        {
            accept();
        }
    }

    /// <summary>組み立てて保存し、受け入れる</summary>
    public async Task SaveAndAcceptAsync(CustomerEditModel model)
    {
        var entity = Mapper.CreateEntity(model, includeRemoved: true);
        await SaveEntityAsync(entity);
        Mapper.AcceptSaved(model, entity);
    }

    /// <summary>顧客の一覧を根として組み立てて保存し、受け入れる</summary>
    public async Task SaveListAsync(EditModelCollection<CustomerEditModel> list)
    {
        List<CustomerEntity> entities = [.. Mapper.CreateEntities(list, includeRemoved: true)];
        await new InMemoryCustomerRepository(_store).SaveAsync(
            entities,
            cancellationToken: TestContext.Current.CancellationToken
        );
        Mapper.AcceptSaved(list, entities);
    }

    /// <summary>店のプロフィール（<c>番号&gt;顧客の番号</c>）</summary>
    public async Task<string> ProfilesAsync() =>
        string.Join(
            " ",
            (
                await new InMemoryCustomerProfileRepository(_store).GetAllAsync(
                    TestContext.Current.CancellationToken
                )
            )
                .OrderBy(row => row.ProfileId)
                .Select(row =>
                    row.ProfileId.ToString(CultureInfo.InvariantCulture)
                    + ">"
                    + row.CustomerId.ToString(CultureInfo.InvariantCulture)
                )
        );

    private static CustomerEntity Customer(int id, CustomerProfileEntity? profile)
    {
        var entity = new CustomerEntity
        {
            CustomerId = id,
            Name = "s" + id.ToString(CultureInfo.InvariantCulture),
            CustomerProfile = profile,
        };
        entity.MarkUnchanged();
        return entity;
    }

    private static CustomerProfileEntity Profile()
    {
        var entity = new CustomerProfileEntity
        {
            ProfileId = 10,
            CustomerId = 1,
            Bio = "bio",
        };
        entity.MarkUnchanged();
        return entity;
    }
}
