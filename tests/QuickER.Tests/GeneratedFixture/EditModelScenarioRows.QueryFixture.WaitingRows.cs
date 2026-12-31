using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// em-saved-rows の、捨てた新しい注文から移す前の注文が明細を引き取り、消すのを待っている間に、もう 1 つの手を足す形
/// </summary>
/// <remarks>
/// 居場所の列のエンジンは、移して捨てた後に保存と戻す手だけを掛ける。待っている間の一覧の差し替え・画面からの降ろし・受け入れ・
/// 編集の取り消しと、新しい注文が画面に残ったまま捨てた扱いになる形は、ここが受け持つ。
/// </remarks>
internal static partial class EditModelScenarioRows
{
    /// <summary>明細 1000 を新しい注文 900 の下へ移した店の注文と明細</summary>
    private const string RowsMovedTo900 = "100>1 101>1 900>1 1000>900 1001>100";

    private static IEnumerable<ScenarioRow<EditModelSavedRowsCase>> WaitingRows() =>
        [
            Waits(
                "waiting-row-new-lines-cleared-stays",
                "捨てた新しい注文の明細の一覧を Clear で空にすると、画面から降ろした行として、明細は店に残る",
                RowsAsLoaded,
                (desk, fresh, _) =>
                {
                    desk.Root.Orders.Remove(fresh);
                    fresh.OrderLines.Clear();
                }
            ),
            Waits(
                "waiting-row-new-lines-replaced-stays",
                "捨てた新しい注文の明細の一覧を差し替えると、画面から降ろした行として、明細は店に残る",
                RowsAsLoaded,
                (desk, fresh, _) =>
                {
                    desk.Root.Orders.Remove(fresh);
                    fresh.OrderLines = [];
                }
            ),
            Waits(
                "waiting-row-taken-out-of-new-lines-then-cleared-stays",
                "新しい注文から外した明細を、注文を捨てた後にその一覧の Clear で外す前へ戻すと、明細は店に残る",
                RowsAsLoaded,
                (desk, fresh, line) =>
                {
                    fresh.OrderLines.Remove(line);
                    desk.Root.Orders.Remove(fresh);
                    fresh.OrderLines.Clear();
                }
            ),
            Waits(
                "waiting-row-home-lines-replaced-goes-with-new-parent",
                "捨てた後に移す前の一覧を差し替えてから新しい注文を戻すと、明細は新しい注文の下に保存される",
                RowsMovedTo900,
                (desk, fresh, _) =>
                {
                    desk.Root.Orders.Remove(fresh);
                    desk.Order(100).OrderLines = [];
                    desk.Root.Orders.Add(fresh);
                }
            ),
            Waits(
                "waiting-row-returned-to-cleared-home-deletes",
                "空にした移す前の一覧へ明細を戻し、もう 1 度新しい注文へ移して捨てると、明細は消える",
                RowsWithoutLine1000,
                (desk, fresh, line) =>
                {
                    var home = desk.Order(100);
                    home.OrderLines.Clear();
                    fresh.OrderLines.Remove(line);
                    line.BindingOrderId = "100";
                    home.OrderLines.Add(line);
                    home.OrderLines.Remove(line);
                    line.BindingOrderId = "900";
                    fresh.OrderLines.Add(line);
                    desk.Root.Orders.Remove(fresh);
                }
            ),
            Waits(
                "waiting-row-new-lines-accepted-still-deletes",
                "捨てた新しい注文の明細の一覧だけを AcceptChanges しても、明細は移す前の注文の保存が消す",
                RowsWithoutLine1000,
                (desk, fresh, _) =>
                {
                    desk.Root.Orders.Remove(fresh);
                    fresh.OrderLines.AcceptChanges();
                }
            ),
            Waits(
                "waiting-row-taken-out-of-new-lines-accepted-still-deletes",
                "新しい注文から外した明細は、注文を捨てた後にその一覧だけを AcceptChanges しても、移す前の注文の保存が消す",
                RowsWithoutLine1000,
                (desk, fresh, line) =>
                {
                    fresh.OrderLines.Remove(line);
                    desk.Root.Orders.Remove(fresh);
                    fresh.OrderLines.AcceptChanges();
                }
            ),
            Waits(
                "waiting-row-selected-in-two-lists-still-deletes",
                "捨てた新しい注文の明細が、多対多の選択の一覧 2 つにも選ばれていても、移す前の注文の保存が消し、選択の一覧では Removed と読む",
                RowsWithoutLine1000,
                (desk, fresh, line) =>
                {
                    EditModelCollection<OrderLineEditModel> selected = [line];
                    EditModelCollection<OrderLineEditModel> alsoSelected = [line];
                    desk.Root.Orders.Remove(fresh);
                    selected.Should().Equal(line);
                    alsoSelected.Should().Equal(line);
                    line.IsRemoved.Should().BeTrue();
                }
            ),
            Waits(
                "waiting-row-deselected-still-deletes",
                "捨てた新しい注文の明細を、多対多の選択の一覧の 1 つから外し、もう 1 つを空にしても、移す前の注文の保存が消す",
                RowsWithoutLine1000,
                (desk, fresh, line) =>
                {
                    EditModelCollection<OrderLineEditModel> selected = [line];
                    EditModelCollection<OrderLineEditModel> alsoSelected = [line];
                    desk.Root.Orders.Remove(fresh);
                    selected.Remove(line);
                    alsoSelected.Clear();
                    desk.Order(100).OrderLines.RemovedItems.Should().Equal(line);
                }
            ),
            Waits(
                "waiting-row-edit-of-new-parent-cancelled",
                "行の編集の途中で新しい注文に付けた削除の印を編集の取り消しで戻すと、明細は新しい注文の下に保存される",
                RowsMovedTo900,
                (desk, fresh, line) =>
                {
                    fresh.BeginEdit();
                    fresh.MarkRemoved();
                    desk.Order(100).OrderLines.RemovedItems.Should().Equal(line);
                    fresh.CancelEdit();
                }
            ),
            Saved(
                "waiting-row-new-parent-stored-meanwhile",
                "組み立ての後に明細を移して印を付けた新しい注文は、その保存の後に印を外すと、明細を下に持つ注文として保存される",
                MoveRowTag,
                async desk =>
                {
                    var fresh = EditModelOpQueryWorld.NewOrder(900, "n900");
                    desk.Root.Orders.Add(fresh);
                    var entities = desk.BuildAll();
                    var line = MoveLine(desk, fresh);
                    fresh.MarkRemoved();
                    desk.Order(100).OrderLines.RemovedItems.Should().Equal(line);

                    await desk.SaveAsync(entities);
                    desk.Mapper.AcceptSaved(desk.Customers, entities);
                    desk.Order(100).OrderLines.RemovedItems.Should().BeEmpty();

                    fresh.MarkUnchanged();
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsMovedTo900);
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
            Saved(
                "waiting-row-new-parent-removes-itself-from-one-of-two-lists",
                "親の無い 2 つの一覧に居る新しい注文が自分を外すと、明細は移す前の注文が消す",
                MoveRowTag,
                async desk =>
                {
                    var (_, _, line) = RemovedItself(desk);
                    desk.Order(100).OrderLines.RemovedItems.Should().Equal(line);

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsWithoutLine1000);
                }
            ),
            Saved(
                "waiting-row-list-that-removed-new-parent-cleared",
                "自分を外した新しい注文を、その一覧の Clear で外す前へ戻すと、明細は新しい注文の下に保存される",
                MoveRowTag,
                async desk =>
                {
                    var (owner, other, _) = RemovedItself(desk);
                    owner.Clear();
                    desk.Order(100).OrderLines.RemovedItems.Should().BeEmpty();

                    await desk.SaveListAsync(other);
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsMovedTo900);
                }
            ),
            Saved(
                "waiting-row-list-that-removed-new-parent-given-to-customer",
                "新しい注文を外した親の無い一覧を顧客に渡すと、注文は捨てた扱いになり、明細は移す前の注文が消す",
                MoveRowTag,
                async desk =>
                {
                    var fresh = EditModelOpQueryWorld.NewOrder(900, "n900");
                    desk.Root.Orders.Add(fresh);
                    var line = MoveLine(desk, fresh);
                    EditModelCollection<OrderEditModel> view = [fresh];
                    desk.BuildAll();
                    view.Remove(fresh);
                    desk.Order(100).OrderLines.RemovedItems.Should().BeEmpty();

                    desk.Customers[1].Orders = view;
                    fresh.IsRemoved.Should().BeTrue();
                    desk.Order(100).OrderLines.RemovedItems.Should().Equal(line);

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsWithoutLine1000);
                }
            ),
            Saved(
                "waiting-row-new-parent-screen-saved-first",
                "組み立てた後に捨てた新しい注文の画面だけを先に保存しても、明細は移す前の注文の次の保存が消す",
                MoveRowTag,
                async desk =>
                {
                    var fresh = EditModelOpQueryWorld.NewOrder(900, "n900");
                    EditModelCollection<OrderEditModel> screen = [fresh];
                    MoveLine(desk, fresh);
                    new OrderMapper().CreateEntities(screen, includeRemoved: true).ToList();
                    screen.Remove(fresh);

                    await desk.SaveListAsync(screen);
                    (await desk.RowsAsync()).Should().Be(RowsAsLoaded);

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsWithoutLine1000);
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
        ];

    /// <summary>明細 1000 を新しい注文 900 へ移してから手を打ち、全部を保存して、店と変更の有無を確かめる行</summary>
    /// <param name="id">行の Id</param>
    /// <param name="description">行の説明</param>
    /// <param name="expected">保存の後の店</param>
    /// <param name="hands">移した後の手（画面・新しい注文・明細を受ける）</param>
    private static ScenarioRow<EditModelSavedRowsCase> Waits(
        string id,
        string description,
        string expected,
        Action<EditModelSavedRowsDesk, OrderEditModel, OrderLineEditModel> hands
    ) =>
        Stays(
            id,
            description,
            expected,
            desk =>
            {
                var line = MoveToNewOrder(desk);
                hands(desk, desk.Order(900), line);
            }
        );

    /// <summary>保存用に組み立てたことのある新しい注文 900 を、親の無い 2 つの一覧に入れ、後の一覧から注文自身に外させる</summary>
    /// <returns>注文を外した一覧、注文を見せ続ける一覧、注文へ移した明細</returns>
    private static (
        EditModelCollection<OrderEditModel> Owner,
        EditModelCollection<OrderEditModel> Other,
        OrderLineEditModel Line
    ) RemovedItself(EditModelSavedRowsDesk desk)
    {
        var fresh = EditModelOpQueryWorld.NewOrder(900, "n900");
        EditModelCollection<OrderEditModel> other = [fresh];
        EditModelCollection<OrderEditModel> owner = [fresh];
        var line = MoveLine(desk, fresh);
        new OrderMapper().CreateEntities(other, includeRemoved: true).ToList();

        fresh.RemoveFromParent().Should().BeTrue();
        owner.Should().BeEmpty();
        other.Should().Equal(fresh);
        return (owner, other, line);
    }
}
