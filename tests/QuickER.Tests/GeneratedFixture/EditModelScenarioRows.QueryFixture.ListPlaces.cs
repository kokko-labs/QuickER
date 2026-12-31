using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// em-saved-rows の、同じ行を 2 つ以上の一覧が持つ形：行の側の口が働く一覧・外した一覧へ戻したときの状態・保存する一覧ごとに消える行
/// </summary>
/// <remarks>
/// 居場所の列のエンジンは手を 3 つまでしか重ねず、組み立ててから保存に失敗した形と、一覧の回収は作らないので、ここが受け持つ。
/// </remarks>
internal static partial class EditModelScenarioRows
{
    private static IEnumerable<ScenarioRow<EditModelSavedRowsCase>> ListPlaceRows() =>
        [
            Saved(
                "row-hands-follow-the-last-list",
                "行の側の口は、まだ居る一覧のうち最後に入ったものに働き、そこから出ると前の一覧へ戻る",
                RebuiltListTag,
                async desk =>
                {
                    var (first, second) = (desk.Customers[0], SecondCustomer(desk.Customers));
                    var filtered = Listed(second);
                    var selected = Listed(second);
                    second.ParentCollection.Should().BeSameAs(selected);

                    selected.Clear();
                    second.ParentCollection.Should().BeSameAs(filtered);

                    filtered[0] = first;
                    second.ParentCollection.Should().BeSameAs(desk.Customers);
                    first.ParentCollection.Should().BeSameAs(filtered);

                    second.RemoveFromParent().Should().BeTrue();
                    desk.Customers.Should().Equal(first);
                    await desk.SaveAllAsync();
                    (await desk.CustomersAsync()).Should().Be("1:s1");
                }
            ),
            Saved(
                "thrown-away-lists-are-collected",
                "片づけずに捨てた一覧も、片づけた一覧も、行が生きているだけでは残らない",
                RebuiltListTag,
                desk =>
                {
                    var second = SecondCustomer(desk.Customers);
                    var thrownAway = ThrowAwayLists(second);
                    var last = Listed(second);

                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();

                    thrownAway.Should().OnlyContain(list => !list.IsAlive);
                    second.ParentCollection.Should().BeSameAs(last);
                    GC.KeepAlive(desk);
                    return Task.CompletedTask;
                }
            ),
            Saved(
                "last-list-stays-while-the-row-lives",
                "利用者が一覧を手放しても、最後に入った一覧は行が生きている間は残り、行の側の口が働く",
                RebuiltListTag,
                desk =>
                {
                    var second = SecondCustomer(desk.Customers);
                    var last = LetGoOfLastList(second);

                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();

                    last.IsAlive.Should().BeTrue();
                    ReferenceEquals(second.ParentCollection, last.Target).Should().BeTrue();
                    second.RemoveFromParent().Should().BeTrue();
                    second.ParentCollection.Should().BeSameAs(desk.Customers);
                    return Task.CompletedTask;
                }
            ),
            Saved(
                "marked-outside-then-put-back-in-view",
                "根の行を見せる一覧から外し、印を付けてから同じ一覧へ戻しても、行は根の一覧に居たままなので印は残り、次の保存が消す",
                SelectedListTag,
                async desk =>
                {
                    var second = SecondCustomer(desk.Customers);
                    var selected = Listed(second);

                    selected.Remove(second);
                    second.MarkRemoved();
                    selected.Add(second);
                    second.RowState.Should().Be(RowState.Removed);

                    await desk.SaveAllAsync();
                    (await desk.CustomersAsync()).Should().Be("1:s1");
                }
            ),
            Saved(
                "planned-deletion-survives-the-view",
                "親の一覧から外した行は、見せる一覧から外して戻しても、消えるまま",
                SelectedListTag,
                async desk =>
                {
                    var order = desk.Order(101);
                    var selected = Listed(order);

                    desk.Root.Orders.Remove(order);
                    selected.Remove(order);
                    selected.Add(order);
                    order.RowState.Should().Be(RowState.Removed);

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsWithoutOrder101);
                }
            ),
            Saved(
                "removed-then-put-back-in-parent",
                "親の一覧から外し、見せる一覧からも外してから、親の一覧へ戻すと、元の状態に戻る",
                SelectedListTag,
                async desk =>
                {
                    var before = await desk.RowsAsync();
                    var order = desk.Order(101);
                    var selected = Listed(order);

                    desk.Root.Orders.Remove(order);
                    selected.Remove(order);
                    desk.Root.Orders.Add(order);
                    order.RowState.Should().Be(RowState.Unchanged);

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(before);
                }
            ),
            Saved(
                "marked-before-removal-stays-marked",
                "印を付けてから親の一覧から外して戻した行は、消えるまま",
                SelectedListTag,
                async desk =>
                {
                    var order = desk.Order(101);

                    order.MarkRemoved();
                    desk.Root.Orders.Remove(order);
                    desk.Root.Orders.Add(order);
                    order.RowState.Should().Be(RowState.Removed);

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsWithoutOrder101);
                }
            ),
            Saved(
                "row-deletion-survives-the-root-list",
                "RemoveFromParent で消した根の行は、根の一覧から外して戻しても、消えるまま",
                SelectedListTag,
                async desk =>
                {
                    var second = SecondCustomer(desk.Customers);
                    var selected = Listed(second);

                    second.RemoveFromParent().Should().BeTrue();
                    selected.Should().BeEmpty();
                    desk.Customers.Remove(second);
                    desk.Customers.Add(second);
                    second.RowState.Should().Be(RowState.Removed);

                    await desk.SaveAllAsync();
                    (await desk.CustomersAsync()).Should().Be("1:s1");
                }
            ),
            Saved(
                "deletion-called-off-while-out",
                "RemoveFromParent で消した根の行を根の一覧からも外し、その間に見せる一覧を片づけると、根の一覧へ戻した行は残る",
                SelectedListTag,
                async desk =>
                {
                    var second = SecondCustomer(desk.Customers);
                    var selected = Listed(second);

                    second.RemoveFromParent().Should().BeTrue();
                    desk.Customers.Remove(second);
                    selected.Clear();
                    desk.Customers.Add(second);
                    second.RowState.Should().Be(RowState.Unchanged);

                    await desk.SaveAllAsync();
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:s2");
                }
            ),
            Saved(
                "accept-removed-ends-the-way-back",
                "外した行を AcceptRemoved で手放した一覧へ戻しても、外している間に付けた印は残り、保存で消える",
                SelectedListTag,
                async desk =>
                {
                    var second = SecondCustomer(desk.Customers);
                    var selected = Listed(second);

                    selected.Remove(second);
                    second.MarkRemoved();
                    selected.AcceptRemoved();
                    selected.Add(second);
                    second.RowState.Should().Be(RowState.Removed);

                    await desk.SaveAllAsync();
                    (await desk.CustomersAsync()).Should().Be("1:s1");
                }
            ),
            Saved(
                "released-rows-leave-before-marking",
                "外した行を手放すときは、最初の行の状態が変わったと知らせる時点で、一覧に外した行はもう残っていない（組み立てただけの新しい行は、手放すと新しい行へ戻る）",
                SelectedListTag,
                desk =>
                {
                    var customers = desk.Customers;
                    CustomerEditModel[] added = [desk.AddCustomer(8), desk.AddCustomer(9)];
                    var waiting = new List<int>();
                    desk.BuildAll();

                    foreach (var customer in added)
                    {
                        customers.Remove(customer);
                        customer.PropertyChanged += (_, args) =>
                        {
                            if (args.PropertyName == nameof(customer.RowState) && customer.IsAdded)
                            {
                                waiting.Add(customers.RemovedItems.Count);
                            }
                        };
                    }

                    customers.RemovedItems.Should().HaveCount(2);
                    customers.AcceptRemoved();
                    waiting.Should().Equal(0, 0);
                    return Task.CompletedTask;
                }
            ),
            Saved(
                "new-row-saved-while-out",
                "作り直した一覧から外している間に前の一覧で保存した新しい行へ印を付けると、戻しても印は残り、その一覧の保存が消す",
                RebuiltListTag,
                async desk =>
                {
                    var added = desk.AddCustomer(9);
                    var rebuilt = Rebuilt(desk.Customers);

                    rebuilt.Remove(added);
                    await desk.SaveAllAsync();
                    added.MarkRemoved();
                    rebuilt.Add(added);
                    added.RowState.Should().Be(RowState.Removed);

                    await desk.SaveListAsync(rebuilt);
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:s2");
                }
            ),
            Saved(
                "moved-row-goes-back-to-the-detached-list",
                "別の親へ移した行は、その親から外すと、差し替えで親を失った前の一覧へ戻る",
                RebuiltListTag,
                desk =>
                {
                    var order = desk.Order(101);
                    var detached = desk.Root.Orders;
                    var target = SecondCustomer(desk.Customers).Orders;

                    target.Add(order);
                    desk.Root.Orders = new EditModelCollection<OrderEditModel>();
                    order.ParentCollection.Should().BeSameAs(target);

                    target.Remove(order);
                    order.ParentCollection.Should().BeSameAs(detached);
                    return Task.CompletedTask;
                }
            ),
            Saved(
                "detached-list-comes-before-lists-shown-since",
                "差し替えで親を失った一覧は、その後に行を見せた一覧より前に入ったものとして扱う",
                RebuiltListTag,
                desk =>
                {
                    var order = desk.Order(101);
                    var detached = desk.Root.Orders;
                    var filtered = Listed(order);
                    var selected = Listed(order);

                    desk.Root.Orders = new EditModelCollection<OrderEditModel>();
                    order.ParentCollection.Should().BeSameAs(selected);

                    selected.Clear();
                    order.ParentCollection.Should().BeSameAs(filtered);

                    filtered.Clear();
                    order.ParentCollection.Should().BeSameAs(detached);
                    return Task.CompletedTask;
                }
            ),
            Saved(
                "collected-list-between-is-skipped",
                "間に入った一覧が回収されても、差し替えで親を失った一覧の順も、抜けた行が戻る先も変わらない",
                RebuiltListTag,
                desk =>
                {
                    var order = desk.Order(101);
                    var detached = desk.Root.Orders;
                    var filtered = Listed(order);
                    var collected = LetGoOfLastList(order);
                    var searched = Listed(order);
                    var selected = Listed(order);

                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                    collected.IsAlive.Should().BeFalse();

                    desk.Root.Orders = new EditModelCollection<OrderEditModel>();
                    order.ParentCollection.Should().BeSameAs(selected);

                    searched.Clear();
                    selected.Clear();
                    order.ParentCollection.Should().BeSameAs(filtered);

                    filtered.Clear();
                    order.ParentCollection.Should().BeSameAs(detached);
                    return Task.CompletedTask;
                }
            ),
            Saved(
                "list-given-a-parent-shows-no-more",
                "親を持った一覧から外した行は、まだ見せている別の一覧へ戻る",
                RebuiltListTag,
                desk =>
                {
                    var order = desk.Order(101);
                    var filtered = Listed(order);
                    var rebuilt = Rebuilt(desk.Root.Orders);

                    desk.Root.Orders = rebuilt;
                    order.ParentCollection.Should().BeSameAs(rebuilt);

                    rebuilt.Remove(order);
                    order.ParentCollection.Should().BeSameAs(filtered);
                    return Task.CompletedTask;
                }
            ),
            Saved(
                "same-row-put-back-in-place",
                "見せる一覧から外した行を、親の一覧の同じ位置へ入れ直しても、見せる一覧の保存で消える（入れ直してから外しても同じ）",
                SelectedListTag,
                async desk =>
                {
                    var (first, second) = (desk.Order(100), desk.Order(101));
                    var selected = new EditModelCollection<OrderEditModel>([first, second]);
                    var orders = desk.Root.Orders;

                    selected.Remove(first);
                    orders[orders.IndexOf(first)] = first;
                    orders[orders.IndexOf(second)] = second;
                    selected.Remove(second);
                    selected.RemovedItems.Should().Equal(first, second);
                    desk.Customers.HasChanges.Should().BeFalse();

                    await desk.SaveListAsync(selected);
                    (await desk.RowsAsync()).Should().BeEmpty();
                }
            ),
            Saved(
                "same-root-put-back-in-place",
                "根の一覧の同じ位置へ入れ直しても、行の側の口は最後に入った一覧に働き、一覧は差し替えの通知を 1 回だけ出す",
                SelectedListTag,
                desk =>
                {
                    var second = SecondCustomer(desk.Customers);
                    var selected = Listed(second);
                    var raised = new List<string>();
                    desk.Customers.CollectionChanged += (_, e) => raised.Add(e.Action.ToString());

                    desk.Customers[1] = second;
                    second.ParentCollection.Should().BeSameAs(selected);
                    raised.Should().Equal("Replace");

                    second.RemoveFromParent().Should().BeTrue();
                    selected.Should().BeEmpty();
                    desk.Customers.Should().Contain(second);
                    return Task.CompletedTask;
                }
            ),
            Saved(
                "moved-row-assigned-in-its-old-place-comes-back",
                "別の親へ移した行を、元の一覧のまだ見えている位置へ代入すると、元の親の下へ戻る",
                RebuiltListTag,
                desk =>
                {
                    var order = desk.Order(101);
                    var orders = desk.Root.Orders;

                    SecondCustomer(desk.Customers).Orders.Add(order);
                    order.ParentCollection.Should().NotBeSameAs(orders);

                    orders[orders.IndexOf(order)] = order;
                    order.ParentCollection.Should().BeSameAs(orders);
                    order.ParentModel.Should().BeSameAs(desk.Root);
                    return Task.CompletedTask;
                }
            ),
            Saved(
                "failed-view-save-leaves-the-row",
                "見せる一覧の保存が失敗してその一覧を捨てた後に、根を保存しても、外した行は店に残る",
                SelectedListTag,
                async desk =>
                {
                    var before = await desk.RowsAsync();
                    var order = desk.Order(101);
                    var selected = Listed(order);

                    selected.Remove(order);
                    new OrderMapper()
                        .CreateEntities(selected, includeRemoved: true)
                        .Should()
                        .ContainSingle(entity => entity.RowState == RowState.Removed);
                    order.RowState.Should().Be(RowState.Unchanged);

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(before);
                }
            ),
            Saved(
                "new-row-marked-while-out",
                "保存していない行を外し、印を付けてから同じ一覧へ戻すと、印の前の状態に戻り、保存が書く",
                RebuiltListTag,
                async desk =>
                {
                    var added = desk.AddCustomer(9);

                    desk.Customers.Remove(added);
                    added.MarkRemoved();
                    desk.Customers.Add(added);
                    added.RowState.Should().Be(RowState.Added);

                    await desk.SaveAllAsync();
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:s2 9:n9");
                }
            ),
            Saved(
                "new-row-marked-while-out-shown-in-view",
                "見せる一覧にも居る保存していない行へ、外している間に印を付けると、戻しても印は残り、保存は書かずに一覧から出す",
                SelectedListTag,
                async desk =>
                {
                    var added = desk.AddCustomer(9);
                    var selected = Listed(added);

                    desk.Customers.Remove(added);
                    added.MarkRemoved();
                    desk.Customers.Add(added);
                    added.RowState.Should().Be(RowState.Removed);
                    selected.Should().Equal(added);

                    await desk.SaveAllAsync();
                    desk.Customers.Should().NotContain(added);
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:s2");
                }
            ),
            Saved(
                "new-row-marked-while-out-put-in-another-list",
                "外してある、保存していない行への印は何もしないので、別の一覧へ入れると新しい行のままで、その一覧の保存が書く",
                RebuiltListTag,
                async desk =>
                {
                    var added = desk.AddCustomer(9);

                    desk.Customers.Remove(added);
                    added.MarkRemoved();
                    var other = Listed(added);
                    added.RowState.Should().Be(RowState.Added);

                    await desk.SaveListAsync(other);
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:s2 9:n9");
                }
            ),
            Saved(
                "new-row-leaves-a-rebuilt-list",
                "一度も組み立てていない新しい行は、作り直した一覧から外しても何も残らず、前の一覧の保存が書く",
                RebuiltListTag,
                async desk =>
                {
                    var added = desk.AddCustomer(9);
                    var rebuilt = Rebuilt(desk.Customers);

                    rebuilt.Remove(added);
                    rebuilt.HasChanges.Should().BeFalse();
                    await desk.SaveListAsync(rebuilt);
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:s2");

                    await desk.SaveAllAsync();
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:s2 9:n9");
                }
            ),
            Saved(
                "new-row-built-then-leaves-a-rebuilt-list",
                "組み立てたが保存に失敗した新しい行は、作り直した一覧の保存で消しも書きもせず、前の一覧の保存が書く",
                RebuiltListTag,
                async desk =>
                {
                    var added = desk.AddCustomer(9);
                    desk.BuildAll();
                    var rebuilt = Rebuilt(desk.Customers);

                    rebuilt.Remove(added);
                    added.RowState.Should().Be(RowState.Added);
                    await desk.SaveListAsync(rebuilt);
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:s2");
                    rebuilt.HasChanges.Should().BeFalse();

                    await desk.SaveAllAsync();
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:s2 9:n9");
                }
            ),
            Saved(
                "new-row-saved-then-leaves-a-rebuilt-list",
                "保存と受け入れの間に作り直した一覧から外した新しい行は、受け入れで保存済みになり、作り直した一覧の保存で消える",
                RebuiltListTag,
                async desk =>
                {
                    var added = desk.AddCustomer(9);
                    var entities = desk.BuildAll();
                    await desk.SaveAsync(entities);
                    var rebuilt = Rebuilt(desk.Customers);

                    rebuilt.Remove(added);
                    desk.Mapper.AcceptSaved(desk.Customers, entities);
                    added.RowState.Should().Be(RowState.Unchanged);
                    rebuilt.RemovedItems.Should().Equal(added);

                    await desk.SaveListAsync(rebuilt);
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:s2");
                }
            ),
            Saved(
                "new-row-accepted-then-leaves-a-rebuilt-list",
                "保存を受け入れた新しい行は、保存済みの行と同じく、作り直した一覧から外すとその保存で消える",
                RebuiltListTag,
                async desk =>
                {
                    var added = desk.AddCustomer(9);
                    await desk.SaveAllAsync();
                    var rebuilt = Rebuilt(desk.Customers);

                    rebuilt.Remove(added);
                    await desk.SaveListAsync(rebuilt);
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:s2");
                }
            ),
        ];

    /// <summary>行 1 つだけを持つ一覧</summary>
    private static EditModelCollection<T> Listed<T>(T row)
        where T : EditModelBaseCore => new() { row };

    /// <summary>行だけが指す、最後に入った一覧</summary>
    /// <remarks>
    /// 作った一覧を呼び出し側のスタックに残さないよう、インラインにしない。
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference LetGoOfLastList<T>(T row)
        where T : EditModelBaseCore => new(Listed(row));

    /// <summary>行を持つ一覧を、片づけずに捨てたものと、片づけてから捨てたもの</summary>
    /// <remarks>
    /// 作った一覧を呼び出し側のスタックに残さないよう、インラインにしない。
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static IReadOnlyList<WeakReference> ThrowAwayLists(CustomerEditModel row)
    {
        var cleared = Listed(row);
        cleared.Clear();
        return
        [
            new WeakReference(Listed(row)),
            new WeakReference(new EditModelCollection<CustomerEditModel>([row])),
            new WeakReference(cleared),
        ];
    }
}
