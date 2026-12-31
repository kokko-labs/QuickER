using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// em-saved-rows の、保存済みの明細を新しい注文へ移してからその注文を捨てても、明細が店に残る形（移す前の注文が消すのを待てない形）
/// </summary>
/// <remarks>
/// 居場所の列のエンジンの族「移す前の側」が、移す前の親の状態と保存する側を掛けて見る。ここには、使い方の説明が残る形として挙げる手順を、
/// そのまま 1 行ずつ置く。
/// </remarks>
internal static partial class EditModelScenarioRows
{
    private static IEnumerable<ScenarioRow<EditModelSavedRowsCase>> MovedRowStaysRows() =>
        [
            Stays(
                "discarded-move-parent-never-shown-stays",
                "どの一覧にも入れていない新しい注文へ明細を移すと、捨てたと決められないので、明細は店に残る",
                RowsAsLoaded,
                desk => MoveLine(desk, EditModelOpQueryWorld.NewOrder(900, "n900"))
            ),
            Saved(
                "discarded-move-home-not-saved-stays",
                "移した先の画面だけを保存し、移す前の注文の画面を保存せずに閉じると、明細は店に残る",
                MoveRowTag,
                async desk =>
                {
                    var screen = new EditModelCollection<OrderEditModel>();
                    var fresh = EditModelOpQueryWorld.NewOrder(900, "n900");
                    screen.Add(fresh);
                    MoveLine(desk, fresh);
                    screen.Remove(fresh);

                    await desk.SaveListAsync(screen);
                    (await desk.RowsAsync()).Should().Be(RowsAsLoaded);
                    screen.HasChanges.Should().BeFalse();
                }
            ),
            Stays(
                "discarded-move-lines-cleared-stays",
                "移す前の注文の明細の一覧を Clear で空にしてから新しい注文を捨てると、画面から降ろした行として、明細は店に残る",
                RowsAsLoaded,
                desk =>
                {
                    var home = desk.Order(100);
                    MoveToNewOrder(desk);
                    home.OrderLines.Clear();
                    desk.Root.Orders.Remove(desk.Order(900));
                }
            ),
            Stays(
                "discarded-move-lines-replaced-stays",
                "移す前の注文の明細の一覧を差し替えてから新しい注文を捨てると、画面から降ろした行として、明細は店に残る",
                RowsAsLoaded,
                desk =>
                {
                    var home = desk.Order(100);
                    MoveToNewOrder(desk);
                    home.OrderLines = [];
                    desk.Root.Orders.Remove(desk.Order(900));
                }
            ),
            Saved(
                "discarded-move-home-taken-off-screen-waits",
                "移す前の注文を Clear で画面から降ろしている間は、明細は店に残る。注文を画面へ戻した保存が消す",
                MoveRowTag,
                async desk =>
                {
                    var home = desk.Order(100);
                    var fresh = EditModelOpQueryWorld.NewOrder(900, "n900");
                    desk.Customers[1].Orders.Add(fresh);
                    MoveLine(desk, fresh);
                    desk.Root.Orders.Clear();
                    desk.Customers[1].Orders.Remove(fresh);

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsAsLoaded);

                    desk.Root.Orders.Add(home);
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsWithoutLine1000);
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
            Saved(
                "discarded-move-home-already-deleted-stays",
                "移す前の顧客の削除を先に保存してから新しい顧客を捨てると、引き取る顧客がもう無いので、注文は下の明細ごと店に残る",
                MoveRowTag,
                async desk =>
                {
                    var screen = new EditModelCollection<CustomerEditModel>();
                    var fresh = desk.Mapper.CreateEditModel();
                    fresh.BindingCustomerId = "9";
                    fresh.BindingName = "n9";
                    screen.Add(fresh);

                    var order = desk.Order(100);
                    desk.Root.Orders.Remove(order);
                    order.BindingCustomerId = "9";
                    fresh.Orders.Add(order);
                    desk.Customers.Remove(desk.Root);
                    await desk.SaveAllAsync();

                    screen.Remove(fresh);
                    desk.Root.Orders.RemovedItems.Should().BeEmpty();
                    await desk.SaveListAsync(screen);
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be("100>1 1000>100 1001>100");
                    screen.HasChanges.Should().BeFalse();
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
            SwappedWithParentRow("discarded-move-swapped-with-parent-stays", discardsFirst: false),
            SwappedWithParentRow(
                "discarded-move-parent-put-below-later-stays",
                discardsFirst: true
            ),
        ];

    /// <summary>移した行の下へ、移す前の親を入れる行（新しい親は、その前か後に捨てる）</summary>
    /// <param name="id">行の Id</param>
    /// <param name="discardsFirst">新しい親を、移す前の親を下へ入れる前に捨てるか</param>
    private static ScenarioRow<EditModelSavedRowsCase> SwappedWithParentRow(
        string id,
        bool discardsFirst
    ) =>
        Saved(
            id,
            discardsFirst
                ? "新しい親を捨てた後に、移す前の親をその行の下へ入れると、引き取りが解け、どちらも、下の行ごと店に残る"
                : "親子を入れ替えてから新しい親を捨てると、移す前の親がその行の下に居るので引き取れず、どちらも、下の行ごと店に残る",
            MoveRowTag,
            async desk =>
            {
                var cancellationToken = TestContext.Current.CancellationToken;
                var repository = new InMemoryNodeRepository(desk.Store);
                await repository.BulkInsertAsync(
                    [Node(1, null), Node(2, 1), Node(3, 2), Node(4, 1)],
                    cancellationToken
                );
                var mapper = new NodeMapper();
                var nodes = mapper.CreateEditModels([
                    Node(1, null, Node(2, 1, Node(3, 2)), Node(4, 1)),
                ]);
                var parent = nodes[0];
                var child = parent.Nodes.Single(node => node.NodeId!.Value == 2);
                var fresh = mapper.CreateEditModel();
                fresh.BindingNodeId = "9";
                fresh.BindingLabel = "n9";
                nodes.Add(fresh);

                parent.Nodes.Remove(child);
                child.BindingParentNodeId = "9";
                fresh.Nodes.Add(child);

                if (discardsFirst)
                {
                    nodes.Remove(fresh);
                    parent.Nodes.RemovedItems.Should().Equal(child);
                }

                nodes.Remove(parent);
                parent.BindingParentNodeId = "2";
                child.Nodes.Add(parent);

                if (!discardsFirst)
                {
                    nodes.Remove(fresh);
                }

                parent.Nodes.RemovedItems.Should().BeEmpty();

                List<NodeEntity> entities = [.. mapper.CreateEntities(nodes, includeRemoved: true)];
                await repository.SaveAsync(entities, cancellationToken: cancellationToken);
                mapper.AcceptSaved(nodes, entities);
                (await repository.GetAllAsync(cancellationToken))
                    .OrderBy(node => node.NodeId.Value)
                    .Select(node => (node.NodeId.Value, node.ParentNodeId?.Value))
                    .Should()
                    .Equal((1, null), (2, 1), (3, 2), (4, 1));
                nodes.HasChanges.Should().BeFalse();
            }
        );

    /// <summary>手の後に全部を保存し、店と変更の有無を確かめる行</summary>
    /// <param name="id">行の Id</param>
    /// <param name="description">行の説明</param>
    /// <param name="expected">保存の後の店</param>
    /// <param name="hands">移して捨てるまでの手</param>
    private static ScenarioRow<EditModelSavedRowsCase> Stays(
        string id,
        string description,
        string expected,
        Action<EditModelSavedRowsDesk> hands
    ) =>
        Saved(
            id,
            description,
            MoveRowTag,
            async desk =>
            {
                hands(desk);
                await desk.SaveAllAsync();
                (await desk.RowsAsync()).Should().Be(expected);
                desk.Customers.HasChanges.Should().BeFalse();
            }
        );

    /// <summary>保存済みの明細 1000 を、外部キーを直して別の注文の下へ移す</summary>
    private static OrderLineEditModel MoveLine(EditModelSavedRowsDesk desk, OrderEditModel order)
    {
        var line = desk.Line(1000);
        desk.Order(100).OrderLines.Remove(line);
        line.BindingOrderId = order.BindingOrderId;
        order.OrderLines.Add(line);
        return line;
    }
}
