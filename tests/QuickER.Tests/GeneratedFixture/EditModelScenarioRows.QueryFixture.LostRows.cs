using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// em-saved-rows の、消した親の下に居た行が、受け入れの前か後に別の所へ行く形：戻した行は明細ごと店へ入り、戻していない行はどの一覧の保存でも店へ戻らない
/// </summary>
/// <remarks>
/// 居場所の列のエンジンは、消した親を 1 つ・下の行への手を 1 つだけ持つ。ここには、消した親が 2 つ要る形・移してから外す形・
/// 受け入れを 2 回通す形・読み込みのフックが行を置く形を置く。
/// </remarks>
internal static partial class EditModelScenarioRows
{
    /// <summary>顧客 1 を消す手</summary>
    private static readonly string[] RootDeletions = ["marked", "removed"];

    /// <summary>顧客 1 を消す</summary>
    /// <param name="desk">画面と店</param>
    /// <param name="deletion"><see cref="RootDeletions"/> の 1 つ</param>
    private static void DeleteRoot(EditModelSavedRowsDesk desk, string deletion)
    {
        if (deletion == "marked")
        {
            desk.Root.MarkRemoved();
        }
        else
        {
            desk.Customers.Remove(desk.Root);
        }
    }

    private static IEnumerable<ScenarioRow<EditModelSavedRowsCase>> LostRows() =>
        [
            .. RootDeletions.SelectMany(deletion =>
                new[] { false, true }.Select(shown => MovedThenTakenOutRow(deletion, shown))
            ),
            Saved(
                "lost-row-below-another-deleted-parent-stays-lost",
                "消した顧客の注文を、同じく消した顧客の下へ移しても戻らず、移した先を MarkAdded で戻すと、明細ごとその顧客の下へ入る",
                SavedDeletionTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    var second = SecondCustomer(desk.Customers);
                    desk.Root.MarkRemoved();
                    second.MarkRemoved();
                    await desk.SaveRootAsync(desk.Root);
                    await desk.SaveRootAsync(second);
                    (await desk.RowsAsync()).Should().BeEmpty();

                    desk.Move(order, 2);
                    await ShouldStayLostAsync(desk, order);

                    second.MarkAdded();
                    order.IsAdded.Should().BeTrue();
                    await desk.SaveRootAsync(second);
                    (await desk.RowsAsync()).Should().Be("100>2 1000>100 1001>100");
                }
            ),
            Saved(
                "lost-row-below-a-parent-out-of-its-list-stays-lost",
                "外して消した顧客の注文を、同じく外して消した顧客の下へ移しても戻らず、移した先を一覧へ戻すと、明細ごとその顧客の下へ入る",
                SavedDeletionTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    var second = SecondCustomer(desk.Customers);
                    desk.Customers.Remove(desk.Root);
                    desk.Customers.Remove(second);
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().BeEmpty();

                    desk.Root.Orders.Remove(order);
                    order.BindingCustomerId = "2";
                    second.Orders.Add(order);
                    await ShouldStayLostAsync(desk, order);

                    desk.Customers.Add(second);
                    order.IsAdded.Should().BeTrue();
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be("100>2 1000>100 1001>100");
                }
            ),
            Saved(
                "lost-row-shown-in-two-views-stays-lost",
                "消した顧客の注文は、顧客から外した後に見せる一覧が 2 つになっても戻らず、どちらの保存でも店へ入らない",
                SavedDeletionTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    var selected = Listed(order);
                    desk.Root.MarkRemoved();
                    await desk.SaveRootAsync(desk.Root);
                    desk.Root.Orders.Remove(order);

                    var searched = Listed(order);
                    order.IsRemoved.Should().BeTrue();
                    await desk.SaveListAsync(searched);
                    await desk.SaveListAsync(selected);
                    (await desk.RowsAsync()).Should().BeEmpty();
                }
            ),
            Saved(
                "deleted-root-accepted-twice-comes-back-whole",
                "消した顧客の削除を、1 件の受け入れと一覧の AcceptChanges の 2 回で受け入れても、足し直して MarkAdded を付けると、印の無い注文と明細が全部戻り、印のある注文は戻らない",
                SavedDeletionTag,
                async desk =>
                {
                    desk.Order(101).MarkRemoved();
                    desk.Root.MarkRemoved();
                    await desk.SaveRootAsync(desk.Root);
                    desk.Customers.AcceptChanges();
                    desk.Customers.Should().NotContain(desk.Root);

                    desk.Customers.Add(desk.Root);
                    desk.Root.MarkAdded();
                    await desk.SaveAllAsync();
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:s2");
                    (await desk.RowsAsync()).Should().Be("100>1 1000>100 1001>100");
                }
            ),
            Saved(
                "deleted-root-said-stored-stays-gone",
                "消した顧客と同じ行をほかの画面が店へ戻しても、MarkUnchanged は消した顧客を戻さず、次の保存は戻った行に触らない",
                SavedDeletionTag,
                async desk =>
                {
                    var stored = EditModelOpQueryStore.Load(desk.Store)[0];
                    var order = desk.Order(100);
                    var line = desk.Line(1000);
                    order.MarkRemoved();
                    desk.Root.MarkRemoved();
                    await desk.SaveRootAsync(desk.Root);
                    stored.MarkAdded(includeChildren: true);
                    await desk.SaveAsync([stored]);
                    (await desk.RowsAsync()).Should().Be("100>1 101>1 1000>100 1001>100");

                    desk.Root.MarkUnchanged();
                    desk.Root.IsRemoved.Should().BeTrue();
                    desk.Order(101).IsRemoved.Should().BeTrue();
                    order.IsRemoved.Should().BeTrue();
                    line.IsRemoved.Should().BeTrue();
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be("100>1 101>1 1000>100 1001>100");
                }
            ),
            Saved(
                "row-given-up-with-discarded-parent-keeps-its-lines",
                "単独で読み込んだ注文を新しい顧客の下へ入れて外し、その顧客を捨てると、店での親が分からないので注文は店に残り、明細は消えた行にならない",
                SavedDeletionTag,
                async desk =>
                {
                    var order = new EditModelSavedRowsDesk().Order(100);
                    order = new OrderMapper().CreateEditModel(
                        new OrderMapper().CreateEntity(order, includeRemoved: false)
                    );
                    var line = order.OrderLines.Single(line => line.BindingLineId == "1000");
                    desk.Root.Orders.Clear();
                    var added = desk.AddCustomer(3);
                    added.Orders.Add(order);
                    added.Orders.Remove(order);
                    added.MarkRemoved();
                    await desk.SaveAllAsync();

                    desk.Customers.Should().NotContain(added);
                    (await desk.RowsAsync()).Should().Contain("1000>100");
                    line.IsRemoved.Should().BeFalse();
                }
            ),
            Saved(
                "row-taken-out-of-discarded-parent-is-deleted",
                "新しい顧客の下へ移した注文を外してからその顧客を捨てても、元の顧客の保存が注文を明細ごと消す",
                MoveRowTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    var added = desk.AddCustomer(3);
                    desk.Move(order, 3);
                    added.Orders.Remove(order);
                    added.MarkRemoved();
                    desk.Root.Orders.RemovedItems.Should().Equal(order);
                    await desk.SaveAllAsync();

                    desk.Customers.Should().NotContain(added);
                    (await desk.RowsAsync()).Should().Be("101>1");
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
            Saved(
                "said-stored-while-set-aside-keeps-the-move",
                "移した先に残っている注文を、渡した一覧が外している間に MarkUnchanged しても、店での親は変わらない。外した印が消えると移動として保存に出て、外部キーを直していないので断られる",
                MoveRowTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    var second = SecondCustomer(desk.Customers);
                    desk.Root.Orders.Remove(order);
                    second.Orders.Add(order);

                    var all = Rebuilt(desk.Root.Orders.Concat(second.Orders));
                    all.Remove(order);
                    desk.Root.Orders = all;
                    order.IsRemoved.Should().BeTrue();
                    order.MarkUnchanged();
                    order.IsRemoved.Should().BeTrue();

                    all.Clear();
                    order.IsUpdated.Should().BeTrue();
                    await RefusedSaveAsync(desk, "OrderEntity", "100");
                }
            ),
            Saved(
                "placed-by-the-load-hook-is-not-stored-there",
                "読み込みのフックがほかの顧客の下へ置いた注文は、そこを店での親と覚えない。読み込みの後でもう一度そこへ移すと移動として保存に出て、外部キーを直していないので断られる",
                MoveRowTag,
                async desk =>
                {
                    var second = SecondCustomer(desk.Customers);
                    OrderEditModel? placed = null;
                    var loaded = OrderMapper.WithCreated(
                        order =>
                        {
                            if (order.OrderId!.Value == 100)
                            {
                                placed = order;
                                second.Orders.Add(order);
                            }
                        },
                        () => desk.Mapper.CreateEditModels(EditModelOpQueryStore.Load(desk.Store))
                    );

                    placed!.ParentModel.Should().BeSameAs(loaded[0]);
                    second.Orders.Remove(placed);
                    loaded[0].Orders.Remove(placed);
                    second.Orders.Add(placed);
                    placed.IsUpdated.Should().BeTrue();
                    await RefusedSaveAsync(desk, "OrderEntity", "100");
                }
            ),
        ];

    /// <summary>消して保存した顧客の注文を、受け入れの前にほかの顧客の下へ移し、そこからも外してから受け入れる</summary>
    /// <param name="deletion">顧客を消す手（<see cref="RootDeletions"/> の 1 つ）</param>
    /// <param name="shown">見せる一覧が注文を持ったままか（親の下へ足し直すのは頼み直しなので、持ったままでも入る）</param>
    private static ScenarioRow<EditModelSavedRowsCase> MovedThenTakenOutRow(
        string deletion,
        bool shown
    ) =>
        Saved(
            $"moved-then-taken-out-before-accept-{deletion}{(shown ? "-shown" : "")}",
            "消した顧客の注文を、受け入れの前にほかの顧客の下へ移してそこからも外すと、受け入れの後に足し直すだけで明細ごと入る"
                + (shown ? "（見せる一覧が持ったままでも同じ）" : ""),
            MoveRowTag,
            async desk =>
            {
                var order = desk.Order(100);
                var second = SecondCustomer(desk.Customers);
                var selected = shown ? Listed(order) : null;
                DeleteRoot(desk, deletion);
                var entities = desk.BuildAll();
                await desk.SaveAsync(entities);

                desk.Root.Orders.Remove(order);
                order.BindingCustomerId = "2";
                second.Orders.Add(order);
                second.Orders.Remove(order);
                desk.Mapper.AcceptSaved(desk.Customers, entities);
                (await desk.RowsAsync()).Should().BeEmpty();

                order.IsRemoved.Should().BeTrue();
                selected?.Should().Contain(order);

                second.Orders.Add(order);
                order.IsAdded.Should().BeTrue();
                await desk.SaveAllAsync();
                (await desk.RowsAsync()).Should().Be("100>2 1000>100 1001>100");
            }
        );

    /// <summary>注文が消えた行のままで、注文だけを見せる一覧の保存が店へ戻さないことを確かめる</summary>
    private static async Task ShouldStayLostAsync(EditModelSavedRowsDesk desk, OrderEditModel order)
    {
        order.IsRemoved.Should().BeTrue();
        var selected = Listed(order);
        await desk.SaveListAsync(selected);
        (await desk.RowsAsync()).Should().BeEmpty();
        selected.Clear();
    }
}

/// <summary>読み込みのフックで行を置くための、注文の Mapper の拡張</summary>
public sealed partial class OrderMapper
{
    /// <summary>注文の EditModel ができたときの手（並列のテストと混ざらないよう、スレッドごとに持つ）</summary>
    [ThreadStatic]
    private static Action<OrderEditModel>? _created;

    /// <summary>読み込みの間だけ、できた EditModel ごとに手を呼ぶ</summary>
    /// <param name="created">手</param>
    /// <param name="load">読み込み</param>
    internal static T WithCreated<T>(Action<OrderEditModel> created, Func<T> load)
    {
        _created = created;

        try
        {
            return load();
        }
        finally
        {
            _created = null;
        }
    }

    partial void OnEditModelCreated(OrderEditModel editModel) => _created?.Invoke(editModel);
}
