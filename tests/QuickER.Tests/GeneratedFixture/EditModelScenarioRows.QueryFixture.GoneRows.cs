using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// em-saved-rows の、店に無い行の状態を、画面の途中で確かめる形：捨てた親の下の新しい行・消えた親の下の行・受け入れた後に外してある新しい行
/// </summary>
/// <remarks>
/// 居場所の列のエンジンは手を 1 つか 2 つだけ掛けて保存の後を見る。ここには、手が 3 つ以上要る形と、保存には出ず画面の状態にだけ
/// 出る答えを置く。
/// </remarks>
internal static partial class EditModelScenarioRows
{
    /// <summary>新しい注文 900 と明細 9000 を足した店の注文と明細</summary>
    private const string RowsWithNewOrder = "100>1 101>1 900>1 1000>100 1001>100 9000>900";

    /// <summary>新しい明細 9000 を注文 100 の下に足した店の注文と明細</summary>
    private const string RowsWithNewLine = "100>1 101>1 1000>100 1001>100 9000>100";

    private static IEnumerable<ScenarioRow<EditModelSavedRowsCase>> GoneRows() =>
        [
            Saved(
                "lost-row-states-asserted-stays-lost",
                "消した顧客の注文は、MarkUnchanged と Updated の代入では戻らず、顧客を戻すと明細ごと入る",
                SavedDeletionTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    desk.Root.MarkRemoved();
                    await desk.SaveRootAsync(desk.Root);

                    order.MarkUnchanged();
                    order.RowState.Should().Be(RowState.Removed);
                    order.RowState = RowState.Updated;
                    order.RowState.Should().Be(RowState.Removed);

                    desk.Root.MarkAdded();
                    order.RowState.Should().Be(RowState.Added);
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsAsLoaded);
                }
            ),
            Saved(
                "lost-row-taken-off-screen-comes-back-alone",
                "消した顧客の注文を Clear で画面から降ろし、注文だけの一覧へ入れると、明細ごと入る",
                SavedDeletionTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    desk.Root.MarkRemoved();
                    await desk.SaveRootAsync(desk.Root);
                    desk.Root.Orders.Clear();

                    var orders = Listed(order);
                    order.BindingCustomerId = "2";
                    order.IsAdded.Should().BeTrue();
                    await desk.SaveListAsync(orders);
                    (await desk.RowsAsync()).Should().Be("100>2 1000>100 1001>100");
                }
            ),
            Saved(
                "lost-rows-accepted-below-deleted-parent-stay",
                "消した顧客の注文の一覧だけを AcceptChanges しても、注文は一覧に残り、顧客を戻すと一緒に入る",
                SavedDeletionTag,
                async desk =>
                {
                    desk.Root.MarkRemoved();
                    await desk.SaveRootAsync(desk.Root);

                    desk.Root.Orders.AcceptChanges();
                    desk.Root.Orders.Should().HaveCount(2);
                    desk.Root.MarkAdded();
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsAsLoaded);
                }
            ),
            Saved(
                "deleted-row-moved-and-marked-before-accept-leaves",
                "顧客だけの保存が一緒に消した注文を、受け入れの前にほかの顧客の下へ移して消す印を付けると、受け入れがその一覧からも外す",
                SavedDeletionTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    var second = SecondCustomer(desk.Customers);
                    desk.Root.MarkRemoved();
                    var entity = desk.Mapper.CreateEntity(desk.Root, includeRemoved: true);
                    await desk.SaveAsync([entity]);

                    desk.Move(order, 2);
                    order.MarkRemoved();
                    desk.Mapper.AcceptSaved(desk.Root, entity);
                    order.IsRemoved.Should().BeTrue();
                    second.Orders.Should().BeEmpty();
                    second.HasGraphChanges().Should().BeFalse();
                }
            ),
            Saved(
                "deleted-row-put-below-discarded-parent-before-accept",
                "保存が消した明細を、受け入れの前に、外した新しい注文の下へ入れると入らず、その注文が消す予定でなくなると一緒に入る",
                SavedDeletionTag,
                async desk =>
                {
                    var (home, line) = (desk.Order(100), desk.Line(1000));
                    home.OrderLines.Remove(line);
                    var entities = desk.BuildAll();
                    await desk.SaveAsync(entities);

                    var fresh = EditModelOpQueryWorld.NewOrder(900, "n900");
                    var screen = Listed(fresh);
                    screen.Remove(fresh);
                    line.BindingOrderId = "900";
                    fresh.OrderLines.Add(line);
                    home.OrderLines.Clear();
                    desk.Mapper.AcceptSaved(desk.Customers, entities);
                    line.IsRemoved.Should().BeTrue();

                    screen.Clear();
                    await SaveOrderAsync(desk, fresh);
                    (await desk.RowsAsync()).Should().Be(RowsMovedTo900);
                }
            ),
            Saved(
                "deleted-root-built-again-has-nothing-to-save",
                "削除を保存した顧客をもう一度組み立てると、変更なしの顧客だけになり、下の注文は載らない",
                SavedDeletionTag,
                async desk =>
                {
                    desk.Root.MarkRemoved();
                    await desk.SaveRootAsync(desk.Root);

                    var entity = desk.Mapper.CreateEntity(desk.Root, includeRemoved: true);
                    entity.RowState.Should().Be(RowState.Unchanged);
                    entity.Orders.Should().BeEmpty();
                }
            ),
            Saved(
                "row-taken-out-of-deleted-root-is-deleted",
                "消した顧客の下へ移した注文を、移す前の一覧を Clear した後に手で外すと、消した顧客の保存が明細ごと消す",
                MoveRowTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    var second = SecondCustomer(desk.Customers);
                    desk.Move(order, 2);
                    await desk.SaveAllAsync();
                    desk.Root.MarkRemoved();
                    await desk.SaveRootAsync(desk.Root);

                    desk.Move(order, 1);
                    second.Orders.Clear();
                    (await desk.RowsAsync()).Should().Be("100>2 1000>100 1001>100");
                    desk.Root.Orders.Remove(order);
                    await desk.SaveRootAsync(desk.Root);
                    (await desk.RowsAsync()).Should().BeEmpty();
                }
            ),
            Saved(
                "row-put-below-deleted-root-keeps-its-own-save",
                "組み立てた注文を消した顧客の下へ移しても、消した顧客の受け入れは注文を決着させず、注文の入った保存の受け入れが決着させる",
                MoveRowTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    var second = SecondCustomer(desk.Customers);
                    desk.Move(order, 2);
                    await desk.SaveAllAsync();
                    desk.Root.MarkRemoved();
                    await desk.SaveRootAsync(desk.Root);

                    order.BindingMemo = "edited";
                    var entities = desk.BuildAll();
                    second.Orders.Remove(order);
                    desk.Root.Orders.Add(order);
                    second.Orders.Clear();
                    await desk.SaveRootAsync(desk.Root);

                    await desk.SaveAsync(entities);
                    desk.Mapper.AcceptSaved(desk.Customers, entities);
                    desk.Root.Orders.Clear();
                    second.Orders.Add(order);
                    order.RowState.Should().Be(RowState.Unchanged);
                    (await desk.MemoAsync(100)).Should().Be("edited");
                }
            ),
            Saved(
                "new-line-edit-cancelled-after-parent-discarded",
                "新しい明細の編集の間に新しい注文を捨てると、編集を取り消しても明細は入る行へ戻らない",
                SavedDeletionTag,
                async desk =>
                {
                    var (fresh, line) = AddNewOrder(desk);
                    var lines = Listed(line);
                    line.BeginEdit();
                    fresh.MarkRemoved();
                    line.CancelEdit();

                    line.IsRemoved.Should().BeTrue();
                    await SaveLinesAsync(desk, lines);
                    (await desk.RowsAsync()).Should().Be(RowsAsLoaded);
                }
            ),
            Saved(
                "new-order-taken-out-then-list-cleared-inserts-whole",
                "外した新しい注文は、一覧を Clear すると消す予定でなくなり、1 件だけの保存が新しい明細ごと入れる",
                SavedDeletionTag,
                async desk =>
                {
                    var (fresh, line) = AddNewOrder(desk);
                    desk.Root.Orders.Remove(fresh);
                    line.IsRemoved.Should().BeTrue();

                    desk.Root.Orders.Clear();
                    await SaveOrderAsync(desk, fresh);
                    (await desk.RowsAsync()).Should().Be(RowsWithNewOrder);
                }
            ),
            Saved(
                "new-customer-taken-out-then-list-cleared-leaves-marked-order",
                "外した新しい顧客の一覧を Clear して 1 件だけ保存すると、印のある新しい注文と、その下の明細は入らない",
                SavedDeletionTag,
                async desk =>
                {
                    var added = desk.AddCustomer(3);
                    var (fresh, line) = NewOrderWithLine();
                    added.Orders.Add(fresh);
                    var lines = Listed(line);
                    desk.Customers.Remove(added);
                    fresh.MarkRemoved();
                    desk.Customers.Clear();

                    desk.Mapper.CreateEntity(added, includeRemoved: true).Orders.Should().BeEmpty();
                    line.IsRemoved.Should().BeTrue();
                    await SaveLinesAsync(desk, lines);
                    (await desk.RowsAsync()).Should().Be(RowsAsLoaded);
                }
            ),
            Saved(
                "new-line-shown-moves-from-discarded-to-kept-parent",
                "見せる一覧にも居る新しい明細を、捨てた注文から残す注文の下へ移すと、入る行に戻る",
                MoveRowTag,
                async desk =>
                {
                    var (fresh, line) = AddNewOrder(desk);
                    var lines = Listed(line);
                    fresh.MarkRemoved();
                    fresh.OrderLines.Remove(line);
                    line.IsRemoved.Should().BeTrue();

                    line.BindingOrderId = "100";
                    desk.Order(100).OrderLines.Add(line);
                    line.IsAdded.Should().BeTrue();
                    lines.Should().Equal(line);
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsWithNewLine);
                }
            ),
            Saved(
                "new-line-taken-out-of-discarded-parent-is-new",
                "捨てた新しい注文から外した新しい明細は、捨てた注文と一緒の行ではなくなり、新しい行と読める",
                MoveRowTag,
                desk =>
                {
                    var (fresh, line) = AddNewOrder(desk);
                    fresh.MarkRemoved();
                    line.IsRemoved.Should().BeTrue();
                    fresh.OrderLines.Remove(line);
                    line.IsAdded.Should().BeTrue();
                    return Task.CompletedTask;
                }
            ),
            Saved(
                "new-row-remembered-by-given-list-follows-discarded-parent",
                "渡した一覧が外している新しい注文は、いま居る新しい顧客を捨てた後に、その一覧を Clear しても入る行へ戻らない",
                MoveRowTag,
                async desk =>
                {
                    var added = desk.AddCustomer(3);
                    var (fresh, _) = NewOrderWithLine();
                    added.Orders.Add(fresh);
                    var given = Listed(fresh);
                    desk.BuildAll();
                    given.Remove(fresh);
                    desk.Root.Orders = given;
                    fresh.IsRemoved.Should().BeTrue();

                    added.MarkRemoved();
                    given.Clear();
                    fresh.IsRemoved.Should().BeTrue();
                    await desk.SaveListAsync(Listed(fresh));
                    (await desk.RowsAsync()).Should().NotContain("900");
                }
            ),
            Saved(
                "new-row-remembered-by-discarded-parent-keeps-its-own",
                "残す注文の下に居る新しい明細は、それを外している一覧を渡した新しい注文を捨てても、一覧を Clear すると入る行に戻る",
                MoveRowTag,
                async desk =>
                {
                    var line = EditModelOpQueryWorld.NewLine(9000, "n9000", 100);
                    desk.Order(100).OrderLines.Add(line);
                    var given = Listed(line);
                    desk.BuildAll();
                    given.Remove(line);
                    var fresh = EditModelOpQueryWorld.NewOrder(900, "n900");
                    desk.Root.Orders.Add(fresh);
                    fresh.OrderLines = given;
                    line.IsRemoved.Should().BeTrue();

                    fresh.MarkRemoved();
                    given.Clear();
                    line.IsAdded.Should().BeTrue();
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsWithNewLine);
                }
            ),
            Saved(
                "new-row-marked-then-taken-out-keeps-its-mark",
                "消す印を付けてから外した新しい明細は、外した行を受け入れて足し直しても、捨てる行のまま",
                SavedDeletionTag,
                async desk =>
                {
                    var (line, lines) = AddBuiltLine(desk);
                    line.MarkRemoved();
                    lines.Remove(line);
                    lines.AcceptRemoved();
                    line.IsRemoved.Should().BeTrue();

                    lines.Add(line);
                    line.IsRemoved.Should().BeTrue();
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsAsLoaded);
                }
            ),
            Saved(
                "new-row-taken-out-while-shown-is-not-inserted",
                "見せる一覧にも居る新しい明細を注文から外し、外した行を受け入れると、見せる一覧の保存は明細を入れない",
                SavedDeletionTag,
                async desk =>
                {
                    var (line, lines) = AddBuiltLine(desk);
                    var shown = Listed(line);
                    lines.Remove(line);
                    lines.AcceptRemoved();

                    line.IsRemoved.Should().BeTrue();
                    await SaveLinesAsync(desk, shown);
                    (await desk.RowsAsync()).Should().Be(RowsAsLoaded);
                }
            ),
            Saved(
                "new-row-taken-out-after-failed-save-is-new",
                "失敗した保存で組み立てた新しい明細を外すと、次の保存が外した行を手放し、明細は新しい行と読める",
                SavedDeletionTag,
                async desk =>
                {
                    var (line, lines) = AddBuiltLine(desk);
                    lines.Remove(line);
                    line.IsRemoved.Should().BeTrue();

                    await desk.SaveAllAsync();
                    lines.RemovedItems.Should().BeEmpty();
                    line.IsAdded.Should().BeTrue();
                    (await desk.RowsAsync()).Should().Be(RowsAsLoaded);
                }
            ),
            Saved(
                "new-row-remembered-and-marked-is-not-built",
                "見せる一覧から外した新しい明細に、注文の側で消す印を付けても、見せる一覧の保存は、店に無い行の削除を持たない",
                SavedDeletionTag,
                desk =>
                {
                    var (line, _) = AddBuiltLine(desk);
                    var shown = Listed(line);
                    shown.Remove(line);
                    shown.RemovedItems.Should().Equal(line);
                    line.MarkRemoved();

                    new OrderLineMapper()
                        .CreateEntities(shown, includeRemoved: true)
                        .Should()
                        .BeEmpty();
                    return Task.CompletedTask;
                }
            ),
            Saved(
                "new-parent-discarded-accepted-lets-go-of-removed",
                "捨てる印の新しい顧客を受け入れると、その下で外していた新しい注文を、消す予定として持ち続けない",
                SavedDeletionTag,
                desk =>
                {
                    var added = desk.AddCustomer(3);
                    var (fresh, _) = NewOrderWithLine();
                    added.Orders.Add(fresh);
                    desk.BuildAll();
                    added.Orders.Remove(fresh);
                    added.Orders.RemovedItems.Should().Equal(fresh);

                    added.MarkRemoved();
                    added.AcceptChanges();
                    added.Orders.RemovedItems.Should().BeEmpty();
                    return Task.CompletedTask;
                }
            ),
        ];

    /// <summary>新しい注文 900 と、その下の新しい明細 9000</summary>
    private static (OrderEditModel Order, OrderLineEditModel Line) NewOrderWithLine()
    {
        var order = EditModelOpQueryWorld.NewOrder(900, "n900");
        var line = EditModelOpQueryWorld.NewLine(9000, "n9000", 900);
        order.OrderLines.Add(line);
        return (order, line);
    }

    /// <summary>新しい注文 900 と明細 9000 を、顧客 1 の下へ足す</summary>
    private static (OrderEditModel Order, OrderLineEditModel Line) AddNewOrder(
        EditModelSavedRowsDesk desk
    )
    {
        var added = NewOrderWithLine();
        desk.Root.Orders.Add(added.Order);
        return added;
    }

    /// <summary>注文 100 の下へ新しい明細 9000 を足し、保存用に組み立てる（保存はしない）</summary>
    private static (
        OrderLineEditModel Line,
        EditModelCollection<OrderLineEditModel> Lines
    ) AddBuiltLine(EditModelSavedRowsDesk desk)
    {
        var line = EditModelOpQueryWorld.NewLine(9000, "n9000", 100);
        var lines = desk.Order(100).OrderLines;
        lines.Add(line);
        desk.BuildAll();
        return (line, lines);
    }

    /// <summary>注文を 1 つだけ組み立てて保存し、受け入れる</summary>
    private static async Task SaveOrderAsync(EditModelSavedRowsDesk desk, OrderEditModel order)
    {
        var mapper = new OrderMapper();
        var entity = mapper.CreateEntity(order, includeRemoved: true);
        await new InMemoryOrderRepository(desk.Store).SaveAsync(
            [entity],
            cancellationToken: TestContext.Current.CancellationToken
        );
        mapper.AcceptSaved(order, entity);
    }

    /// <summary>明細の一覧を根として組み立てて保存し、受け入れる</summary>
    private static async Task SaveLinesAsync(
        EditModelSavedRowsDesk desk,
        EditModelCollection<OrderLineEditModel> lines
    )
    {
        var mapper = new OrderLineMapper();
        List<OrderLineEntity> entities = [.. mapper.CreateEntities(lines, includeRemoved: true)];
        await new InMemoryOrderLineRepository(desk.Store).SaveAsync(
            entities,
            cancellationToken: TestContext.Current.CancellationToken
        );
        mapper.AcceptSaved(lines, entities);
    }
}
