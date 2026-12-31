using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// em-saved-rows：保存の受け入れが、渡された保存に入った行だけを決着させる形（1 件ずつの保存と受け入れ・削除を保存した根・
/// 親の間の移動）。画面の後の保存が店へ書く結果で確かめる
/// </summary>
/// <remarks>
/// <para>
/// 最初の行は操作の列の根のコレクションの世界と同じ（顧客 1・注文 100〔明細 1000・1001〕と 101、子の無い顧客 2）。手の組み合わせは
/// 操作の列のエンジンが総当たりで見る。ここには、エンジンの世界が持たない形（別の根の下への移動・入口ごとの移動・一覧の差し替え・
/// 行を 1 つだけ組み立てた保存・読み直し）だけを置く。
/// </para>
/// </remarks>
internal static partial class EditModelScenarioRows
{
    private static readonly RowTag AcceptSavedOnlyTag = RowTag.Ledger(
        "editmodel-accept-only-saved-rows"
    );

    private static readonly RowTag SavedDeletionTag = RowTag.Ledger(
        "editmodel-saved-deletion-settled"
    );

    private static readonly RowTag MoveRowTag = RowTag.Ledger("editmodel-move-between-parents");

    /// <summary>em-saved-rows：受け入れが保存に入った行だけを決着させること・削除を保存した行・親の間の移動・一覧の作り直し・保存済みの行の主キーの打ち直し</summary>
    internal static ScenarioTable<EditModelSavedRowsCase> SavedRows =>
        new(
            EngineIds.GeneratedRuntime,
            [
                .. AcceptOnlySavedRows(),
                .. SavedDeletionRows(),
                .. MoveRows(),
                .. MoveAfterBuildRows(),
                .. RebuiltListRows(),
                .. ListPlaceRows(),
                .. SavedElsewhereRows(),
                .. ReloadedCopyRows(),
                .. MovedRowStaysRows(),
                .. WaitingRows(),
                .. LostRows(),
                .. GoneRows(),
                .. StoredKeyRows(),
            ]
        );

    private static IEnumerable<ScenarioRow<EditModelSavedRowsCase>> AcceptOnlySavedRows() =>
        [
            OneByOneRow("one-by-one-tracked-new", "外した新しい行", 3, remove: true),
            OneByOneRow("one-by-one-marked-new", "削除の印を付けた新しい行", 3, remove: false),
            OneByOneRow("one-by-one-tracked-stored", "外した保存済みの行", 2, remove: true),
            OneByOneRow(
                "one-by-one-marked-stored",
                "削除の印を付けた保存済みの行",
                2,
                remove: false
            ),
            Saved(
                "one-by-one-unsaved-new-row-leaves-with-its-own-save",
                "保存のフックが挿入を飛ばした新しい行に組み立ての後で削除の印を付けると、その行の受け入れで一覧から去る（待つ保存がもう無い）",
                AcceptSavedOnlyTag,
                async desk =>
                {
                    var added = desk.AddCustomer(3);
                    var entities = desk.BuildAll();
                    added.MarkRemoved();

                    desk.Mapper.AcceptSaved(desk.Customers, [entities[0]]);
                    desk.Customers.Should().Contain(added, "自分の保存の結果をまだ聞いていない");

                    desk.Mapper.AcceptSaved(desk.Customers, entities);
                    desk.Customers.Should().NotContain(added);
                    desk.Customers.HasChanges.Should().BeFalse();
                    await desk.SaveAllAsync();
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:s2");
                }
            ),
            Saved(
                "rebuild-left-out-new-row-leaves",
                "投げた保存の後に削除の印を付け、組み立て直しが外した新しい行は、前の組み立ての記録が残っていても、ほかの行の受け入れで一覧から去る",
                AcceptSavedOnlyTag,
                async desk =>
                {
                    var added = desk.AddCustomer(3);
                    desk.BuildAll();
                    added.MarkRemoved();
                    var retry = desk.BuildAll();
                    retry.Should().HaveCount(2, "捨てる新しい行は組み立てに入らない");

                    await desk.SaveAsync([retry[0]]);
                    desk.Mapper.AcceptSaved(desk.Customers, [retry[0]]);

                    desk.Customers.Should().NotContain(added);
                }
            ),
            Saved(
                "rebuild-left-out-tracked-new-row-leaves",
                "投げた保存の後に外し、組み立て直しが入れなかった新しい行は、削除の追跡からも去る",
                AcceptSavedOnlyTag,
                async desk =>
                {
                    var added = desk.AddCustomer(3);
                    desk.BuildAll();
                    desk.Customers.Remove(added);
                    var retry = desk.BuildAll();
                    retry.Should().HaveCount(2);

                    await desk.SaveAsync(retry);
                    desk.Mapper.AcceptSaved(desk.Customers, retry);

                    desk.Customers.RemovedItems.Should().BeEmpty();
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
            SkippedDeletionRow(
                "skipped-marked-deletion-releases-new-row-below",
                "削除の印の行の削除をフックが飛ばすと、その下で外した新しい行は追跡から去り、行は印のまま残る",
                (customers, customer) => customer.MarkRemoved()
            ),
            SkippedDeletionRow(
                "skipped-tracked-deletion-releases-new-row-below",
                "外した行の削除をフックが飛ばすと、その下で外した新しい行は追跡から去り、行は外したまま残る",
                (customers, customer) => customers.Remove(customer)
            ),
            Saved(
                "skipped-tracked-deletion-built-alone-releases-new-row-below",
                "外した行を 1 つだけ組み立てた削除をフックが飛ばしても、一覧の受け入れは、その下で外した新しい行を追跡から放す",
                AcceptSavedOnlyTag,
                async desk =>
                {
                    var root = desk.Root;
                    var order = EditModelOpQueryWorld.NewOrder(900, "n900");
                    root.Orders.Add(order);
                    desk.Customers.Remove(root);
                    var entity = desk.Mapper.CreateEntity(root, includeRemoved: true);
                    root.Orders.Remove(order);
                    await desk.SaveAsync([entity], skipDeletes: true);
                    desk.Mapper.AcceptSaved(desk.Customers, [entity], static _ => true);

                    root.Orders.RemovedItems.Should().BeEmpty();
                    desk.Customers.RemovedItems.Should().Equal(root);
                }
            ),
            Saved(
                "skipped-root-deletion-releases-new-row-below-tracked",
                "根の削除をフックが飛ばすと、外して待つ行の下で外した新しい行も追跡から去る",
                AcceptSavedOnlyTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    var line = EditModelOpQueryWorld.NewLine(1900, "n1900", 100);
                    order.OrderLines.Add(line);
                    desk.Root.Orders.Remove(order);
                    desk.Root.MarkRemoved();
                    var entities = desk.BuildAll();
                    order.OrderLines.Remove(line);
                    await desk.SaveAsync(entities, skipDeletes: true);
                    desk.Mapper.AcceptSaved(desk.Customers, entities, static _ => true);

                    order.OrderLines.RemovedItems.Should().BeEmpty();
                    desk.Root.Orders.RemovedItems.Should().Equal(order);
                }
            ),
            Saved(
                "built-alone-then-removed-settles",
                "1 つだけ組み立てて保存した行をその後で外しても、一覧の受け入れで決着し、戻すと変更なしになる",
                AcceptSavedOnlyTag,
                async desk =>
                {
                    desk.Root.BindingName = "edited";
                    var entity = desk.Mapper.CreateEntity(desk.Root, includeRemoved: true);
                    desk.Customers.Remove(desk.Root);
                    await desk.SaveAsync([entity]);
                    desk.Mapper.AcceptSaved(desk.Customers, [entity]);
                    desk.Customers.RemovedItems.Should().Equal(desk.Root);

                    desk.Customers.Add(desk.Root);
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
            Saved(
                "cleared-after-build-settles-one-by-one",
                "組み立ての後に Clear した行も、1 件ずつの保存ごとに、自分の保存の受け入れで決着する",
                AcceptSavedOnlyTag,
                async desk =>
                {
                    var added = desk.AddCustomer(3);
                    var entities = desk.BuildAll();
                    desk.Customers.Clear();

                    foreach (var entity in entities)
                    {
                        added.IsAdded.Should().BeTrue();
                        await desk.SaveAsync([entity]);
                        desk.Mapper.AcceptSaved(desk.Customers, [entity]);
                    }

                    added.RowState.Should().Be(RowState.Unchanged);
                }
            ),
            Saved(
                "marked-then-removed-after-build-keeps-mark",
                "組み立ての後に削除の印を付けてから外した行は、保存の受け入れの後に戻しても印のままで、次の保存が消す",
                AcceptSavedOnlyTag,
                async desk =>
                {
                    var order = desk.Order(101);
                    order.BindingMemo = "edited";
                    var entities = desk.BuildAll();
                    order.MarkRemoved();
                    desk.Root.Orders.Remove(order);
                    await desk.SaveAsync(entities);
                    desk.Mapper.AcceptSaved(desk.Customers, entities);
                    desk.Root.Orders.Add(order);

                    order.IsRemoved.Should().BeTrue();
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be("100>1 1000>100 1001>100");
                }
            ),
            Saved(
                "put-back-by-handler-during-accept",
                "受け入れが行を外す通知の中で画面の処理が、削除を保存した別の行を戻しても、受け入れは終わり、戻した行は新しい行になる",
                AcceptSavedOnlyTag,
                async desk =>
                {
                    var tracked = desk.Root;
                    desk.Customers.Remove(tracked);
                    desk.Customers[0].MarkRemoved();
                    var entities = desk.BuildAll();
                    await desk.SaveAsync(entities);
                    desk.Customers.CollectionChanged += (_, change) =>
                    {
                        if (change.OldItems is not null)
                        {
                            desk.Customers.Add(tracked);
                        }
                    };
                    desk.Mapper.AcceptSaved(desk.Customers, entities);

                    desk.Customers.Should().Equal(tracked);
                    tracked.IsAdded.Should().BeTrue();
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be("100>1 101>1 1000>100 1001>100");
                }
            ),
        ];

    private static IEnumerable<ScenarioRow<EditModelSavedRowsCase>> SavedDeletionRows() =>
        [
            Saved(
                "deleted-root-mark-added-inserts-below",
                "削除を保存した根を MarkAdded すると、下の行も挿入する。印の付いた孫は挿入しない",
                SavedDeletionTag,
                async desk =>
                {
                    var root = desk.Root;
                    desk.Line(1001).MarkRemoved();
                    root.MarkRemoved();
                    await desk.SaveRootAsync(root);
                    (await desk.RowsAsync()).Should().BeEmpty();

                    root.MarkAdded();
                    await desk.SaveRootAsync(root);

                    (await desk.RowsAsync()).Should().Be("100>1 101>1 1000>100");
                }
            ),
            Saved(
                "deleted-root-set-aside-below-released",
                "削除を保存した根の下で外していた行は追跡から去り、MarkAdded した根の保存に削除として出ない",
                SavedDeletionTag,
                async desk =>
                {
                    var root = desk.Root;
                    var order = desk.Order(101);
                    root.Orders.Remove(order);
                    root.MarkRemoved();
                    await desk.SaveRootAsync(root);

                    root.Orders.RemovedItems.Should().BeEmpty();
                    order.IsRemoved.Should().BeTrue();
                    root.MarkAdded();
                    await desk.SaveRootAsync(root);

                    (await desk.RowsAsync()).Should().Be("100>1 1000>100 1001>100");
                }
            ),
            Saved(
                "deleted-root-reloaded-forgets",
                "削除を保存した根へ行を読み直すと（変更なしの実体・削除の印の実体）、MarkAdded は読んだ下の行の状態を変えない",
                SavedDeletionTag,
                async _ =>
                {
                    foreach (var marked in new[] { false, true })
                    {
                        var desk = new EditModelSavedRowsDesk();
                        var root = desk.Root;
                        root.MarkRemoved();
                        await desk.SaveRootAsync(root);

                        var entity = EditModelOpQueryStore.Load(new EditModelSavedRowsDesk().Store)[
                            0
                        ];

                        if (marked)
                        {
                            entity.MarkRemoved();
                        }

                        desk.Mapper.ApplyToEditModel(entity, root);
                        root.MarkAdded();

                        root.Orders.Should()
                            .OnlyContain(order => order.RowState == RowState.Unchanged);
                    }
                }
            ),
            Saved(
                "deleted-root-unchanged-is-ignored",
                "削除を保存した根への MarkUnchanged は何もせず、その後の MarkAdded は下の行ごと新しい行にする",
                SavedDeletionTag,
                async desk =>
                {
                    var root = desk.Root;
                    root.MarkRemoved();
                    await desk.SaveRootAsync(root);

                    root.MarkUnchanged();
                    root.IsRemoved.Should().BeTrue();
                    root.MarkAdded();

                    root.Orders.Should().OnlyContain(order => order.RowState == RowState.Added);
                }
            ),
            Saved(
                "unsaved-deletion-mark-added-leaves-below",
                "削除をまだ保存していない根の MarkAdded は、下の行の状態を変えない",
                SavedDeletionTag,
                desk =>
                {
                    desk.Root.MarkRemoved();
                    desk.Root.MarkAdded();

                    desk.Root.Orders.Should()
                        .OnlyContain(order => order.RowState == RowState.Unchanged);
                    return Task.CompletedTask;
                }
            ),
            Saved(
                "failed-save-then-accept-changes-forgets-the-deletion",
                "削除を組み立てた後の AcceptChanges は、保存に失敗していても通り、削除の予定を手放す（行は店に残る。成功した保存の後にだけ呼ぶ口）",
                SavedDeletionTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    desk.Root.Orders.Remove(order);
                    desk.Root.Invoking(root => root.AcceptChanges())
                        .Should()
                        .Throw<InvalidOperationException>();
                    desk.Root.Orders.RemovedItems.Should().Equal(order);

                    // 組み立てた削除は、保存先へ届いていない
                    desk.BuildAll();
                    desk.Root.AcceptChanges();
                    desk.Root.Orders.RemovedItems.Should().BeEmpty();
                    order.IsRemoved.Should().BeTrue();

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be("100>1 101>1 1000>100 1001>100");
                }
            ),
            Saved(
                "deleted-row-saved-alone-leaves-tracking",
                "外した行を 1 つだけ組み立てて削除を保存すると、一覧の追跡からも去り、一覧の次の保存は削除を組み立てない",
                SavedDeletionTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    desk.Root.Orders.Remove(order);
                    var mapper = new OrderMapper();
                    var entity = mapper.CreateEntity(order, includeRemoved: true);
                    await new InMemoryOrderRepository(desk.Store).SaveAsync(
                        entity,
                        cancellationToken: TestContext.Current.CancellationToken
                    );
                    mapper.AcceptSaved(order, entity);

                    desk.Root.Orders.RemovedItems.Should().BeEmpty();
                    order.IsRemoved.Should().BeTrue();
                    desk.Root.HasGraphChanges().Should().BeFalse();

                    desk.Root.Orders.Add(order);
                    await desk.SaveRootAsync(desk.Root);
                    (await desk.RowsAsync()).Should().Be("100>1 101>1 1000>100 1001>100");
                }
            ),
        ];

    /// <summary>移した行を親へ入れる入口</summary>
    private static IReadOnlyList<(
        string Entry,
        Action<CustomerEditModel, OrderEditModel> Put
    )> MoveEntries =>
        [
            ("Add", (holder, row) => holder.Orders.Add(row)),
            ("Insert", (holder, row) => holder.Orders.Insert(0, row)),
            ("AddRange", (holder, row) => holder.Orders.AddRange([row])),
            ("InsertRange", (holder, row) => holder.Orders.InsertRange(0, [row])),
            (
                "Indexer",
                (holder, row) =>
                {
                    holder.Orders.Add(EditModelOpQueryWorld.NewOrder(990, "placeholder", 2));
                    holder.Orders[0] = row;
                }
            ),
            (
                "SetList",
                (holder, row) => holder.Orders = new EditModelCollection<OrderEditModel> { row }
            ),
        ];

    /// <summary>移す行を元の親から離す手（先に外す形と、移した先へ足してから外す形）</summary>
    /// <remarks><c>Rows</c> は、両方の親を保存した後の店の注文と明細（置き換えは新しい注文 980 を元の親に残す）。</remarks>
    private static IReadOnlyList<(
        string Leave,
        bool AddFirst,
        Action<CustomerEditModel, OrderEditModel> Take,
        string Rows
    )> MoveLeaves =>
        [
            ("Remove", false, (left, row) => left.Orders.Remove(row), MovedRows),
            ("AddFirst+Remove", true, (left, row) => left.Orders.Remove(row), MovedRows),
            (
                "AddFirst+Indexer",
                true,
                (left, row) =>
                    left.Orders[left.Orders.IndexOf(row)] = EditModelOpQueryWorld.NewOrder(
                        980,
                        "n980"
                    ),
                "100>1 101>2 980>1 1000>100 1001>100"
            ),
            ("AddFirst+Clear", true, (left, _) => left.Orders.Clear(), MovedRows),
            (
                "AddFirst+SetList",
                true,
                (left, _) => left.Orders = new EditModelCollection<OrderEditModel>(),
                MovedRows
            ),
        ];

    /// <summary>注文 101 だけを顧客 2 へ移した店の注文と明細</summary>
    private const string MovedRows = "100>1 101>2 1000>100 1001>100";

    private static IEnumerable<ScenarioRow<EditModelSavedRowsCase>> MoveRows() =>
        [
            MoveOrderRow("move-saved-target-first", "移した先だけを先に保存", [1, 0]),
            MoveOrderRow("move-saved-source-first", "元の親を先に保存", [0, 1]),
            MoveOrderRow("move-saved-together", "両方の親を 1 回で保存", null),
            Saved(
                "move-keeps-edits-and-mark",
                "外す前の編集と削除の印は、移した先で外す前の状態へ戻る（編集した行は更新・印の行は削除）",
                MoveRowTag,
                async desk =>
                {
                    var edited = desk.Order(100);
                    var marked = desk.Order(101);
                    edited.BindingMemo = "edited";
                    marked.MarkRemoved();
                    desk.Move(edited, 2);
                    desk.Move(marked, 2);

                    edited.IsUpdated.Should().BeTrue();
                    marked.IsRemoved.Should().BeTrue();
                    await desk.SaveAllAsync();

                    (await desk.RowsAsync()).Should().Be("100>2 1000>100 1001>100");
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
            Saved(
                "move-without-foreign-key-refused",
                "外部キーを直さずに移した行の保存は、ほかに変更が無くても、書く前に名指しで断られ、店は変わらない",
                MoveRowTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    desk.Root.Orders.Remove(order);
                    desk.Customers[1].Orders.Add(order);

                    await RefusedSaveAsync(desk, nameof(OrderEntity), "100");
                }
            ),
            Saved(
                "move-added-first-without-foreign-key-refused",
                "外部キーを直さずに移した先へ足してから外した行の保存も、どの入口・外し方でも、書く前に名指しで断られる",
                MoveRowTag,
                async _ =>
                {
                    foreach (var (_, put) in MoveEntries)
                    {
                        foreach (var (_, _, take, _) in MoveLeaves.Where(leave => leave.AddFirst))
                        {
                            var desk = new EditModelSavedRowsDesk();
                            var order = desk.Order(101);
                            put(desk.Customers[1], order);
                            take(desk.Root, order);

                            await RefusedSaveAsync(desk, nameof(OrderEntity), "101");
                        }
                    }
                }
            ),
            Saved(
                "move-added-first-kept-in-both-refused",
                "移した先へ足しただけで元の親から外していない行の保存は、同じ行を 2 回書くことになるので、書く前に名指しで断られる",
                MoveRowTag,
                async desk =>
                {
                    var order = desk.Order(101);
                    order.BindingCustomerId = "2";
                    desk.Customers[1].Orders.Add(order);

                    await RefusedSaveAsync(desk, nameof(OrderEntity), "101");

                    // 断られた後に元の親から外せば、移動として保存できる
                    desk.Root.Orders.Remove(order);
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(MovedRows);
                }
            ),
            Saved(
                "shown-in-parentless-list-first-leaves-only-the-list",
                "親の無い一覧に見せていた行を親の下へ入れた後に、その一覧から外しても、行は消えずに親の下に残る",
                MoveRowTag,
                async desk =>
                {
                    var order = desk.Order(101);
                    desk.Root.Orders.Remove(order);
                    var bin = new EditModelCollection<OrderEditModel> { order };
                    order.BindingCustomerId = "2";
                    desk.Customers[1].Orders.Add(order);
                    bin.Remove(order);

                    bin.RemovedItems.Should().BeEmpty();
                    order.ParentModel.Should().BeSameAs(desk.Customers[1]);
                    order.ParentCollection.Should().BeSameAs(desk.Customers[1].Orders);
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(MovedRows);
                }
            ),
            Saved(
                "shown-in-parentless-list-too-is-still-deleted",
                "親の下の行を親の無い一覧にも見せているだけなら、親の一覧から外すと今までどおり削除として保存する",
                MoveRowTag,
                async desk =>
                {
                    var order = desk.Order(101);
                    var view = new EditModelCollection<OrderEditModel> { order };
                    desk.Root.Orders.Remove(order);

                    view.Should().Equal(order);
                    desk.Root.Orders.RemovedItems.Should().Equal(order);
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be("100>1 1000>100 1001>100");
                }
            ),
            Saved(
                "move-whole-list-to-other-parent",
                "子の一覧を同じインスタンスのまま別の親へ渡し、元の親へ新しい一覧を入れても、行は移した先の親の下に残る",
                MoveRowTag,
                async desk =>
                {
                    var orders = desk.Root.Orders;
                    desk.Customers[1].Orders = orders;
                    desk.Root.Orders = new EditModelCollection<OrderEditModel>();
                    orders[0].BindingCustomerId = "2";
                    orders[1].BindingCustomerId = "2";

                    orders
                        .Should()
                        .OnlyContain(row => ReferenceEquals(row.ParentModel, desk.Customers[1]));
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be("100>2 101>2 1000>100 1001>100");
                }
            ),
            Saved(
                "move-back-to-same-parent-is-unchanged",
                "外した行を同じ親へ戻すと、一覧を差し替えていても、親の無い一覧を通っていても、変更なしへ戻る（移動ではない）",
                MoveRowTag,
                desk =>
                {
                    var order = desk.Order(100);
                    desk.Root.Orders.Remove(order);
                    desk.Root.Orders.Add(order);
                    order.RowState.Should().Be(RowState.Unchanged);

                    var kept = desk.Order(101);
                    desk.Root.Orders.Remove(order);
                    desk.Root.Orders.Remove(kept);
                    desk.Root.Orders = new EditModelCollection<OrderEditModel> { order, kept };

                    desk.Root.Orders.Should()
                        .OnlyContain(row => row.RowState == RowState.Unchanged);
                    desk.Customers.HasChanges.Should().BeFalse();

                    desk.Root.Orders.Remove(order);
                    var bin = new EditModelCollection<OrderEditModel> { order };
                    bin.Remove(order);
                    desk.Root.Orders.Add(order);
                    order.RowState.Should().Be(RowState.Unchanged);
                    return Task.CompletedTask;
                }
            ),
            Saved(
                "move-below-new-parent",
                "保存していない新しい親（キーを入力済み）の下へ、外部キーを直して移すと、親の挿入と行の更新になる",
                MoveRowTag,
                async desk =>
                {
                    desk.AddCustomer(3);
                    desk.Move(desk.Order(100), 3);
                    await desk.SaveAllAsync();

                    (await desk.RowsAsync()).Should().Be("100>3 101>1 1000>100 1001>100");
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
            Saved(
                "move-below-new-parent-without-foreign-key-refused",
                "保存済みの行を新しい親の下へ移して外部キーを直さないと、親のキーは入らず（埋めるのは新しい行だけ）名指しで断られる",
                MoveRowTag,
                async desk =>
                {
                    var added = desk.AddCustomer(3);
                    var order = desk.Order(100);
                    desk.Root.Orders.Remove(order);
                    added.Orders.Add(order);

                    await RefusedSaveAsync(desk, nameof(OrderEntity), "100");
                }
            ),
            Saved(
                "move-below-new-parent-key-unset-refused",
                "キーを入力していない新しい親の下へ移すと、組み立てか保存が書く前に断り、店は変わらない",
                MoveRowTag,
                async desk =>
                {
                    var added = desk.Mapper.CreateEditModel();
                    added.BindingName = "n";
                    desk.Customers.Add(added);
                    var order = desk.Order(100);
                    desk.Root.Orders.Remove(order);
                    added.Orders.Add(order);
                    var before = await desk.RowsAsync();

                    var save = desk.SaveAllAsync;

                    await save.Should().ThrowAsync<Exception>();
                    (await desk.RowsAsync()).Should().Be(before);
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:s2");
                }
            ),
            Saved(
                "move-then-cancel-edit",
                "移した先で始めた行の編集を取り消しても、行は移した先に残り、移す前の値で更新される",
                MoveRowTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    desk.Move(order, 2);
                    order.BeginEdit();
                    order.BindingMemo = "cancelled";
                    order.CancelEdit();
                    order.IsRemoved.Should().BeFalse();
                    await desk.SaveAllAsync();

                    (await desk.RowsAsync()).Should().Be("100>2 101>1 1000>100 1001>100");
                    (await desk.MemoAsync(100)).Should().Be("s100");
                }
            ),
            Saved(
                "move-then-remove-again",
                "移した先から外すと、移した先だけが追跡し、削除は 1 回だけ保存される",
                MoveRowTag,
                async desk =>
                {
                    var order = desk.Order(101);
                    desk.Move(order, 2);
                    desk.Customers[1].Orders.Remove(order);

                    desk.Root.Orders.RemovedItems.Should().BeEmpty();
                    desk.Customers[1].Orders.RemovedItems.Should().Equal(order);
                    await desk.SaveAllAsync();

                    (await desk.RowsAsync()).Should().Be("100>1 1000>100 1001>100");
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
            Saved(
                "move-refused-keeps-tracking",
                "移した先が断る手（同じ行を 2 回含む範囲・同じ行を 2 回含む一覧）は、どちらの入口でも元の追跡と行の状態を変えない",
                MoveRowTag,
                async desk =>
                {
                    var order = desk.Order(101);
                    desk.Root.Orders.Remove(order);
                    var target = desk.Customers[1];
                    var list = target.Orders;

                    foreach (
                        var put in new Action[]
                        {
                            () => list.AddRange([order, order]),
                            () => list.InsertRange(0, [order, order]),
                            () =>
                                target.Orders = new EditModelCollection<OrderEditModel>([
                                    order,
                                    order,
                                ]),
                        }
                    )
                    {
                        put.Should().Throw<InvalidOperationException>();
                        desk.Root.Orders.RemovedItems.Should().Equal(order);
                        order.IsRemoved.Should().BeTrue();
                        target.Orders.Should().BeSameAs(list).And.BeEmpty();
                    }

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be("100>1 1000>100 1001>100");
                }
            ),
            Saved(
                "move-refused-ring-keeps-tracking",
                "輪になるので断る手は、どの入口でも、外した行の追跡と状態を変えない",
                MoveRowTag,
                desk =>
                {
                    foreach (var (entry, put) in RingEntries)
                    {
                        // 1 の下から外した 2 を、2 の下の 3 の一覧へ入れる（2 が自分の下に来る）
                        var root = LoadedTree(Node(1, null, Node(2, 1, Node(3, 2, Node(4, 3)))));
                        var taken = root.Nodes[0];
                        var holder = taken.Nodes[0];
                        root.Nodes.Remove(taken);

                        Refused(() => put(holder, taken), entry);

                        root.Nodes.RemovedItems.Should().Equal([taken], entry);
                        taken.IsRemoved.Should().BeTrue(entry);
                        root.Nodes.Add(taken);
                        root.HasGraphChanges().Should().BeFalse(entry);
                    }

                    return Task.CompletedTask;
                }
            ),
            Saved(
                "removed-row-in-parentless-list-still-waits",
                "外した行を親の無い一覧に見せても、元の親の削除は待ったままで、保存は行を消す",
                MoveRowTag,
                async desk =>
                {
                    var order = desk.Order(101);
                    desk.Root.Orders.Remove(order);
                    var bin = new EditModelCollection<OrderEditModel> { order };

                    desk.Root.Orders.RemovedItems.Should().Equal(order);
                    order.IsRemoved.Should().BeTrue();
                    await desk.SaveAllAsync();

                    (await desk.RowsAsync()).Should().Be("100>1 1000>100 1001>100");
                    bin.Remove(order);
                }
            ),
            Saved(
                "removed-from-parentless-list-moves-from-both",
                "親の無い一覧からも外した行を親へ入れると、どちらの一覧の追跡も解け、行は更新される",
                MoveRowTag,
                async desk =>
                {
                    var order = desk.Order(101);
                    desk.Root.Orders.Remove(order);
                    var bin = new EditModelCollection<OrderEditModel> { order };
                    bin.Remove(order);

                    order.BindingCustomerId = "2";
                    desk.Customers[1].Orders.Add(order);

                    desk.Root.Orders.RemovedItems.Should().BeEmpty();
                    bin.RemovedItems.Should().BeEmpty();
                    order.IsUpdated.Should().BeTrue();
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be("100>1 101>2 1000>100 1001>100");
                }
            ),
        ];

    private static IEnumerable<ScenarioRow<EditModelSavedRowsCase>> MoveAfterBuildRows() =>
        [
            Saved(
                "move-after-build-of-deletion-inserts",
                "外した行の削除を組み立てた後に別の根の下へ移すと、削除を保存した元の根の受け入れで新しい行になり、移した先の保存が挿入する",
                MoveRowTag,
                async desk =>
                {
                    var order = desk.Order(101);
                    desk.Root.Orders.Remove(order);
                    var entity = desk.Mapper.CreateEntity(desk.Root, includeRemoved: true);
                    order.BindingCustomerId = "2";
                    desk.Customers[1].Orders.Add(order);
                    await desk.SaveAsync([entity]);
                    desk.Mapper.AcceptSaved(desk.Root, entity);

                    order.IsAdded.Should().BeTrue();
                    await desk.SaveRootAsync(desk.Customers[1]);
                    (await desk.RowsAsync()).Should().Be("100>1 101>2 1000>100 1001>100");
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
            Saved(
                "move-after-build-of-skipped-deletion-updates",
                "移した行の元の根での削除をフックが飛ばすと、行は店に残るので、移した先の保存が更新する",
                MoveRowTag,
                async desk =>
                {
                    var order = desk.Order(101);
                    desk.Root.Orders.Remove(order);
                    var entity = desk.Mapper.CreateEntity(desk.Root, includeRemoved: true);
                    order.BindingCustomerId = "2";
                    desk.Customers[1].Orders.Add(order);
                    await desk.SaveAsync([entity], skipDeletes: true);
                    desk.Mapper.AcceptSaved(desk.Root, entity, deletionSkipped: true);

                    order.IsUpdated.Should().BeTrue();
                    await desk.SaveRootAsync(desk.Customers[1]);
                    (await desk.RowsAsync()).Should().Be("100>1 101>2 1000>100 1001>100");
                }
            ),
            Saved(
                "move-after-build-of-insert-updates",
                "新しい行の挿入を組み立てた後に別の根の下へ移すと、元の根の受け入れで保存済みの行になり、移した先の保存が更新する",
                MoveRowTag,
                async desk =>
                {
                    var order = EditModelOpQueryWorld.NewOrder(900, "n900");
                    desk.Root.Orders.Add(order);
                    var entity = desk.Mapper.CreateEntity(desk.Root, includeRemoved: true);
                    desk.Move(order, 2);
                    await desk.SaveAsync([entity]);
                    desk.Mapper.AcceptSaved(desk.Root, entity);

                    order.IsUpdated.Should().BeTrue();
                    await desk.SaveRootAsync(desk.Customers[1]);
                    (await desk.RowsAsync()).Should().Be("100>1 101>1 900>2 1000>100 1001>100");
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
            Saved(
                "move-after-build-other-parent-accept-waits",
                "組み立ての後に移した行は、移した先の根の受け入れでは決着せず、組み立てた元の根の受け入れで決着する",
                MoveRowTag,
                async desk =>
                {
                    var order = desk.Order(101);
                    var target = desk.Customers[1];
                    desk.Root.Orders.Remove(order);
                    var source = desk.Mapper.CreateEntity(desk.Root, includeRemoved: true);
                    var other = desk.Mapper.CreateEntity(target, includeRemoved: true);
                    order.BindingCustomerId = "2";
                    target.Orders.Add(order);
                    await desk.SaveAsync([source]);

                    desk.Mapper.AcceptSaved(target, other);
                    order.IsUpdated.Should().BeTrue("移した先の保存はこの行を持たない");

                    desk.Mapper.AcceptSaved(desk.Root, source);
                    order.IsAdded.Should().BeTrue();
                }
            ),
            Saved(
                "move-after-build-marked-new-place-leaves",
                "削除を組み立てた行を移した先で削除の印にすると、元の根の受け入れで移した先の一覧から去る（消す行が店に無い）",
                MoveRowTag,
                async desk =>
                {
                    var order = desk.Order(101);
                    desk.Root.Orders.Remove(order);
                    var entity = desk.Mapper.CreateEntity(desk.Root, includeRemoved: true);
                    desk.Customers[1].Orders.Add(order);
                    order.MarkRemoved();
                    await desk.SaveAsync([entity]);
                    desk.Mapper.AcceptSaved(desk.Root, entity);

                    desk.Customers[1].Orders.Should().BeEmpty();
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
            Saved(
                "removed-again-after-build-leaves-tracking",
                "削除を組み立てた行を移した先からも外すと、元の根の受け入れで移した先の追跡からも去る",
                MoveRowTag,
                async desk =>
                {
                    var order = desk.Order(101);
                    desk.Root.Orders.Remove(order);
                    var entity = desk.Mapper.CreateEntity(desk.Root, includeRemoved: true);
                    desk.Customers[1].Orders.Add(order);
                    desk.Customers[1].Orders.Remove(order);
                    await desk.SaveAsync([entity]);
                    desk.Mapper.AcceptSaved(desk.Root, entity);

                    desk.Customers[1].Orders.RemovedItems.Should().BeEmpty();
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
            RootDeletedMoveRow(
                "move-after-build-of-root-deletion-inserts",
                "根の削除を組み立てた後に下の行を別の根へ移すと、店から消えた行は新しい行になり、移した先の保存が挿入する",
                skipped: false
            ),
            RootDeletedMoveRow(
                "move-after-build-of-skipped-root-deletion-updates",
                "根の削除をフックが飛ばすと、別の根へ移した行は店に残るので、移した先の保存が更新する",
                skipped: true
            ),
            Saved(
                "new-row-moved-after-build-of-skipped-root-deletion-forgets",
                "根の削除をフックが飛ばすと、移した新しい行は組み立ての記録を失い、移した先から外すとすぐに捨てられる",
                MoveRowTag,
                async desk =>
                {
                    var order = EditModelOpQueryWorld.NewOrder(900, "n900");
                    desk.Root.Orders.Add(order);
                    desk.Root.MarkRemoved();
                    var entity = desk.Mapper.CreateEntity(desk.Root, includeRemoved: true);
                    desk.Move(order, 2);
                    await desk.SaveAsync([entity], skipDeletes: true);
                    desk.Mapper.AcceptSaved(desk.Root, entity, deletionSkipped: true);

                    desk.Customers[1].Orders.Remove(order);
                    desk.Customers[1].Orders.RemovedItems.Should().BeEmpty();
                    desk.Customers[1].HasGraphChanges().Should().BeFalse();
                }
            ),
            Saved(
                "moved-in-after-build-of-undone-root-deletion-keeps-stored",
                "根の削除を組み立てた後に取り消し、よその行を下へ入れると（一覧はそのまま・差し替え）、店に残るその行は更新か削除のまま、根だけが新しい行になる",
                MoveRowTag,
                async _ =>
                {
                    foreach (var replace in new[] { false, true })
                    {
                        var desk = new EditModelSavedRowsDesk();
                        var target = desk.Customers[1];
                        var (kept, gone) = (desk.Order(100), desk.Order(101));
                        target.MarkRemoved();
                        var entity = desk.Mapper.CreateEntity(target, includeRemoved: true);
                        target.MarkUnchanged();

                        if (replace)
                        {
                            target.Orders = new EditModelCollection<OrderEditModel>();
                        }

                        desk.Move(kept, 2);
                        desk.Move(gone, 2);
                        target.Orders.Remove(gone);
                        await desk.SaveAsync([entity]);
                        desk.Mapper.AcceptSaved(target, entity);

                        target.IsAdded.Should().BeTrue();
                        kept.IsUpdated.Should().BeTrue();
                        target.Orders.RemovedItems.Should().Equal(gone);
                        await desk.SaveAllAsync();
                        (await desk.RowsAsync()).Should().Be("100>2 1000>100 1001>100");
                    }
                }
            ),
            Saved(
                "list-replaced-after-build-unsaved-new-row-leaves",
                "組み立てた新しい行を差し替えた一覧へ入れて削除の印を付けると、行を書かなかった保存の受け入れで一覧から去る",
                MoveRowTag,
                desk =>
                {
                    var order = EditModelOpQueryWorld.NewOrder(900, "n900");
                    desk.Root.Orders.Add(order);
                    var entity = desk.Mapper.CreateEntity(desk.Root, includeRemoved: true);
                    desk.Root.Orders = new EditModelCollection<OrderEditModel> { order };
                    order.MarkRemoved();
                    desk.Mapper.AcceptSaved(desk.Root, entity);

                    desk.Root.Orders.Should().BeEmpty();
                    return Task.CompletedTask;
                }
            ),
            ReplaceListRow(
                "list-replaced-after-build-settles",
                "組み立ての後に子の一覧を差し替えても、保存した行は、新しい一覧へ入れた行も外へ出た行も、受け入れで決着する",
                deleteRoot: false
            ),
            ReplaceListRow(
                "list-replaced-after-build-of-deletion-settles",
                "根の削除を組み立てた後に子の一覧を差し替えても、根と一緒に店から消えた行は、一覧に居る間は Removed になり、一覧の外へ出た行は新しい行になる",
                deleteRoot: true
            ),
            ReplaceListRow(
                "list-replaced-after-build-of-undone-deletion-settles",
                "根の削除を組み立てた後に取り消して子の一覧を差し替えても、店から消えた行はどれも新しい行になる",
                deleteRoot: true,
                undo: true
            ),
        ];

    /// <summary>根の削除を組み立てた後に注文 101 を別の根へ移し、移した先の保存の後の店を見る行</summary>
    /// <param name="skipped">削除をフックが飛ばすか</param>
    private static ScenarioRow<EditModelSavedRowsCase> RootDeletedMoveRow(
        string id,
        string description,
        bool skipped
    ) =>
        Saved(
            id,
            description,
            MoveRowTag,
            async desk =>
            {
                var order = desk.Order(101);
                desk.Root.MarkRemoved();
                var entity = desk.Mapper.CreateEntity(desk.Root, includeRemoved: true);
                desk.Move(order, 2);
                await desk.SaveAsync([entity], skipDeletes: skipped);
                desk.Mapper.AcceptSaved(desk.Root, entity, deletionSkipped: skipped);

                order.RowState.Should().Be(skipped ? RowState.Updated : RowState.Added);
                await desk.SaveRootAsync(desk.Customers[1]);
                (await desk.RowsAsync())
                    .Should()
                    .Be(skipped ? "100>1 101>2 1000>100 1001>100" : "101>2");
            }
        );

    /// <summary>3 件を 1 回で組み立てて 1 件ずつ保存・受け入れし、間に外すか印を付けた行が、自分の保存の後の削除として残る行</summary>
    private static ScenarioRow<EditModelSavedRowsCase> OneByOneRow(
        string id,
        string target,
        int key,
        bool remove
    ) =>
        Saved(
            id,
            $"1 回の組み立てを 1 件ずつ保存して受け入れる間に、{target}は、ほかの行の受け入れで決着せず、自分の保存の後に次の保存が消す",
            AcceptSavedOnlyTag,
            async desk =>
            {
                desk.AddCustomer(3);
                desk.Customers[1].BindingName = "edited";
                var row = desk.Customers.Single(customer => customer.CustomerId!.Value == key);
                var entities = desk.BuildAll();

                if (remove)
                {
                    desk.Customers.Remove(row);
                }
                else
                {
                    row.MarkRemoved();
                }

                foreach (var entity in entities.OrderBy(entity => entity.CustomerId.Value == key))
                {
                    await desk.SaveAsync([entity]);
                    desk.Mapper.AcceptSaved(desk.Customers, [entity]);

                    row.IsRemoved.Should().BeTrue();
                    desk.Customers.HasChanges.Should().BeTrue("削除はまだ保存していない");
                    (
                        remove
                            ? desk.Customers.RemovedItems
                            : (IEnumerable<CustomerEditModel>)desk.Customers
                    )
                        .Should()
                        .Contain(row);
                }

                (await desk.CustomersAsync()).Should().Contain($"{key}:");
                await desk.SaveAllAsync();

                (await desk.CustomersAsync()).Should().Be(key == 3 ? "1:s1 2:edited" : "1:s1 3:n3");
                desk.Customers.HasChanges.Should().BeFalse();
            }
        );

    /// <summary>組み立ての後に下の新しい行を外し、上の行の削除をフックが飛ばした受け入れの行</summary>
    private static ScenarioRow<EditModelSavedRowsCase> SkippedDeletionRow(
        string id,
        string description,
        Action<EditModelCollection<CustomerEditModel>, CustomerEditModel> delete
    ) =>
        Saved(
            id,
            description,
            AcceptSavedOnlyTag,
            async desk =>
            {
                var root = desk.Root;
                var order = EditModelOpQueryWorld.NewOrder(900, "n900");
                root.Orders.Add(order);
                delete(desk.Customers, root);
                var entities = desk.BuildAll();
                root.Orders.Remove(order);
                await desk.SaveAsync(entities, skipDeletes: true);
                desk.Mapper.AcceptSaved(desk.Customers, entities, static _ => true);

                root.Orders.RemovedItems.Should().BeEmpty("新しい行は店に無い");
                root.IsRemoved.Should().BeTrue("削除はまだ保存していない");
                await desk.SaveAllAsync();
                (await desk.CustomersAsync()).Should().Be("2:s2");
                (await desk.RowsAsync()).Should().BeEmpty();
            }
        );

    /// <summary>どの外し方・入口で移しても、両方の親の保存の後に、行が移した先にだけある行</summary>
    /// <param name="order">保存する親の順（null は 1 回で保存）</param>
    private static ScenarioRow<EditModelSavedRowsCase> MoveOrderRow(
        string id,
        string description,
        IReadOnlyList<int>? order
    ) =>
        Saved(
            id,
            $"行を別の根の下へ移して{description}すると、行は消えずに移した先の外部キーで更新される（外し方 5 つ × 入口 6 つ）",
            MoveRowTag,
            async _ =>
            {
                foreach (
                    var ((entry, put), (leave, addFirst, take, rows)) in MoveEntries.SelectMany(
                        _ => MoveLeaves,
                        (put, leave) => (put, leave)
                    )
                )
                {
                    var by = entry + " / " + leave;
                    var desk = new EditModelSavedRowsDesk();
                    var row = desk.Order(101);

                    if (!addFirst)
                    {
                        take(desk.Root, row);
                    }

                    row.BindingCustomerId = "2";
                    put(desk.Customers[1], row);

                    if (addFirst)
                    {
                        take(desk.Root, row);
                    }

                    desk.Root.Orders.Should().NotContain(row, by);
                    desk.Root.Orders.RemovedItems.Should().BeEmpty(by);
                    row.ParentCollection.Should().BeSameAs(desk.Customers[1].Orders, by);
                    row.ParentModel.Should().BeSameAs(desk.Customers[1], by);
                    row.IsUpdated.Should().BeTrue(by);

                    if (order is null)
                    {
                        await desk.SaveAllAsync();
                    }
                    else
                    {
                        foreach (var index in order)
                        {
                            await desk.SaveRootAsync(desk.Customers[index]);
                        }
                    }

                    (await desk.RowsAsync()).Should().Be(rows, by);
                    desk.Customers.HasChanges.Should().BeFalse(by);
                }
            }
        );

    /// <summary>組み立ての後に子の一覧を差し替え、注文 100 だけを新しい一覧へ入れて受け入れる行</summary>
    private static ScenarioRow<EditModelSavedRowsCase> ReplaceListRow(
        string id,
        string description,
        bool deleteRoot,
        bool undo = false
    ) =>
        Saved(
            id,
            description,
            MoveRowTag,
            async desk =>
            {
                var root = desk.Root;
                var (kept, gone) = (desk.Order(100), desk.Order(101));
                kept.BindingMemo = "kept";
                gone.BindingMemo = "gone";

                if (deleteRoot)
                {
                    root.MarkRemoved();
                }

                var entity = desk.Mapper.CreateEntity(root, includeRemoved: true);

                if (undo)
                {
                    root.MarkUnchanged();
                }

                root.Orders.Clear();
                root.Orders = new EditModelCollection<OrderEditModel> { kept };
                await desk.SaveAsync([entity]);
                desk.Mapper.AcceptSaved(root, entity);

                var expected = deleteRoot ? RowState.Added : RowState.Unchanged;
                kept.RowState.Should().Be(deleteRoot && !undo ? RowState.Removed : expected);
                gone.RowState.Should().Be(expected);
            }
        );

    /// <summary>全部の親の保存が、行の名前とキーを名指しして書く前に断られることを確かめる</summary>
    private static async Task RefusedSaveAsync(
        EditModelSavedRowsDesk desk,
        string entityName,
        string key
    )
    {
        var before = await desk.RowsAsync();
        var save = desk.SaveAllAsync;

        (await save.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should()
            .ContainAll("The graph cannot be saved", entityName, key);
        (await desk.RowsAsync()).Should().Be(before);
    }

    private static ScenarioRow<EditModelSavedRowsCase> Saved(
        string id,
        string description,
        RowTag tag,
        Func<EditModelSavedRowsDesk, Task> run
    ) => new(id, null, description, new(() => run(new EditModelSavedRowsDesk()))) { Tag = tag };
}

/// <summary>em-saved-rows の入力（行ごとの手順と表明）</summary>
/// <param name="Run">手順と表明</param>
internal sealed record EditModelSavedRowsCase(Func<Task> Run);

/// <summary>em-saved-rows の画面と店（根のコレクションの世界と同じ最初の行・インメモリ）</summary>
internal sealed class EditModelSavedRowsDesk
{
    /// <summary>最初の行を店へ書き、画面へ読み込む</summary>
    public EditModelSavedRowsDesk()
    {
        EditModelOpQueryStore.Seed(Store, withSecondCustomer: true);
        Customers = Mapper.CreateEditModels(EditModelOpQueryStore.Load(Store));
        Root = Customers[0];
    }

    /// <summary>店</summary>
    public InMemoryDataStore Store { get; } = new();

    /// <summary>顧客の Mapper</summary>
    public CustomerMapper Mapper { get; } = new();

    /// <summary>根のコレクション（顧客 1・2）</summary>
    public EditModelCollection<CustomerEditModel> Customers { get; }

    /// <summary>顧客 1</summary>
    public CustomerEditModel Root { get; }

    /// <summary>顧客 1 の注文</summary>
    public OrderEditModel Order(int key) =>
        Root.Orders.Single(order => order.OrderId!.Value == key);

    /// <summary>注文 100 の明細</summary>
    public OrderLineEditModel Line(int key) =>
        Order(100).OrderLines.Single(line => line.LineId!.Value == key);

    /// <summary>新しい顧客を根のコレクションへ足す</summary>
    public CustomerEditModel AddCustomer(int key)
    {
        var customer = Mapper.CreateEditModel();
        customer.BindingCustomerId = Text(key);
        customer.BindingName = "n" + Text(key);
        Customers.Add(customer);
        return customer;
    }

    /// <summary>注文を今の親から外し、外部キーを直して別の顧客の下へ入れる</summary>
    public void Move(OrderEditModel order, int customerKey)
    {
        order.ParentCollection!.Remove(order);
        order.BindingCustomerId = Text(customerKey);
        Customers.Single(customer => customer.CustomerId!.Value == customerKey).Orders.Add(order);
    }

    /// <summary>根のコレクションの全部を保存用に組み立てる</summary>
    public List<CustomerEntity> BuildAll() =>
        [.. Mapper.CreateEntities(Customers, includeRemoved: true)];

    /// <summary>実体を保存する（受け入れない）</summary>
    public Task SaveAsync(IEnumerable<CustomerEntity> entities, bool skipDeletes = false)
    {
        var repository = skipDeletes
            ? new InMemoryCustomerRepository(
                Store,
                new SaveHookRegistry()
                    .Add(new SkippingDeleteHook<CustomerEntity>())
                    .Add(new SkippingDeleteHook<OrderEntity>())
                    .Add(new SkippingDeleteHook<OrderLineEntity>())
            )
            : new InMemoryCustomerRepository(Store);

        return repository.SaveAsync(
            entities,
            cancellationToken: TestContext.Current.CancellationToken
        );
    }

    /// <summary>根のコレクションの全部を組み立てて保存し、受け入れる</summary>
    public Task SaveAllAsync() => SaveListAsync(Customers);

    /// <summary>顧客の一覧を根として組み立てて保存し、受け入れる</summary>
    public async Task SaveListAsync(EditModelCollection<CustomerEditModel> list)
    {
        List<CustomerEntity> entities = [.. Mapper.CreateEntities(list, includeRemoved: true)];
        await SaveAsync(entities);
        Mapper.AcceptSaved(list, entities);
    }

    /// <summary>注文の一覧を根として組み立てて保存し、受け入れる</summary>
    /// <param name="list">注文の一覧</param>
    /// <param name="accept">受け入れの手（null は Mapper の <c>AcceptSaved</c>）</param>
    public async Task SaveListAsync(EditModelCollection<OrderEditModel> list, Action? accept = null)
    {
        var mapper = new OrderMapper();
        List<OrderEntity> entities = [.. mapper.CreateEntities(list, includeRemoved: true)];
        await new InMemoryOrderRepository(Store).SaveAsync(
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

    /// <summary>顧客を 1 つだけ組み立てて保存し、受け入れる</summary>
    public async Task SaveRootAsync(CustomerEditModel customer)
    {
        var entity = Mapper.CreateEntity(customer, includeRemoved: true);
        await SaveAsync([entity]);
        Mapper.AcceptSaved(customer, entity);
    }

    /// <summary>店の顧客（<c>番号:名前</c>。番号の順）</summary>
    public async Task<string> CustomersAsync() =>
        string.Join(
            " ",
            (
                await new InMemoryCustomerRepository(Store).GetAllAsync(
                    TestContext.Current.CancellationToken
                )
            )
                .OrderBy(row => row.CustomerId.Value)
                .Select(row => $"{Text(row.CustomerId.Value)}:{row.Name.Value}")
        );

    /// <summary>店の注文と明細（<c>番号&gt;親の番号</c>。番号の順）</summary>
    public async Task<string> RowsAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var orders = await new InMemoryOrderRepository(Store).GetAllAsync(cancellationToken);
        var lines = await new InMemoryOrderLineRepository(Store).GetAllAsync(cancellationToken);

        return string.Join(
            " ",
            orders
                .Select(row => (Key: row.OrderId.Value, Parent: row.CustomerId.Value))
                .OrderBy(row => row.Key)
                .Concat(
                    lines
                        .Select(row => (Key: row.LineId.Value, Parent: row.OrderId.Value))
                        .OrderBy(row => row.Key)
                )
                .Select(row => $"{Text(row.Key)}>{Text(row.Parent)}")
        );
    }

    /// <summary>店の明細の品名（行が無ければ null）</summary>
    public async Task<string?> ItemNameAsync(int key) =>
        (
            await new InMemoryOrderLineRepository(Store).GetByIdAsync(
                LineIdValue.Create(key),
                TestContext.Current.CancellationToken
            )
        )
            ?.ItemName
            ?.Value;

    /// <summary>店の注文のメモ</summary>
    public async Task<string?> MemoAsync(int key) =>
        (
            await new InMemoryOrderRepository(Store).GetByIdAsync(
                OrderIdValue.Create(key),
                TestContext.Current.CancellationToken
            )
        )
            ?.Memo
            ?.Value;

    private static string Text(int key) => key.ToString(CultureInfo.InvariantCulture);
}
