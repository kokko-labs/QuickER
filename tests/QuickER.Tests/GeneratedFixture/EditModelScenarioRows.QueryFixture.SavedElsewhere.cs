using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// em-saved-rows の、同じ行を持つ一覧の片方が削除を保存した後の、もう片方の形：消した行は「削除」のまま残り、もう片方の保存で店へ戻らない
/// </summary>
/// <remarks>
/// もう片方の一覧に新しい行として残すと、消した直後の行を、その一覧の保存が挿入し直す。例外にならないので、店を見るまで気付けない。
/// 受け入れの口（Mapper の <c>AcceptSaved</c>・一覧の <c>AcceptChanges</c>・一覧の <c>AcceptRemoved</c>）で答えは変わらない。
/// </remarks>
internal static partial class EditModelScenarioRows
{
    private static readonly RowTag SavedElsewhereTag = RowTag.Ledger(
        "editmodel-deletion-saved-elsewhere"
    );

    /// <summary>注文 100 を明細ごと消した店の注文と明細</summary>
    private const string RowsWithoutOrder100 = "101>1";

    /// <summary>Mapper を通さずに保存を受け入れる一覧の口</summary>
    private static readonly string[] ListAcceptances = ["accept-changes", "accept-removed"];

    /// <summary>一覧の口で受け入れる</summary>
    /// <param name="acceptance"><see cref="ListAcceptances"/> の 1 つ</param>
    /// <param name="list">受け入れる一覧</param>
    private static void AcceptThrough<T>(string acceptance, EditModelCollection<T> list)
        where T : EditModelBaseCore
    {
        if (acceptance == "accept-changes")
        {
            list.AcceptChanges();
        }
        else
        {
            list.AcceptRemoved();
        }
    }

    private static IEnumerable<ScenarioRow<EditModelSavedRowsCase>> SavedElsewhereRows() =>
        [
            .. ListAcceptances.SelectMany(AcceptedElsewhereRows),
            DeletedInViewRow(
                "deletion-saved-in-view-stays-deleted",
                "選択の一覧から外してその一覧の保存で消した注文は、親の一覧に「削除」のまま残り、顧客の保存で店へ戻らずに親の一覧からも去る",
                mark: false
            ),
            DeletedInViewRow(
                "deletion-saved-in-view-stays-deleted-marked",
                "選択の一覧から外して削除の印も付けた注文も、選択の保存で消した後、顧客の保存で店へ戻らない",
                mark: true
            ),
            Saved(
                "deletion-saved-in-rebuilt-list-stays-deleted",
                "作り直した根の一覧から外してその一覧の保存で消した顧客は、作り直す前の一覧を保存しても、注文ごと店へ戻らない",
                SavedElsewhereTag,
                async desk =>
                {
                    var rebuilt = Rebuilt(desk.Customers);
                    rebuilt.Remove(desk.Root);

                    await desk.SaveListAsync(rebuilt);
                    (await desk.CustomersAsync()).Should().Be("2:s2");
                    desk.Customers.Should().Contain(desk.Root);

                    await desk.SaveAllAsync();
                    (await desk.CustomersAsync()).Should().Be("2:s2");
                    (await desk.RowsAsync()).Should().BeEmpty();
                    desk.Customers.Should().NotContain(desk.Root);
                }
            ),
            Saved(
                "deletion-saved-by-parent-stays-deleted-in-view",
                "親の一覧から外して顧客の保存で消した注文は、見せる一覧に「削除」のまま残り、見せる一覧の保存で店へ戻らない",
                SavedElsewhereTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    var selected = Listed(order);
                    desk.Root.Orders.Remove(order);

                    await desk.SaveAllAsync();
                    selected.Should().Equal(order);
                    order.IsRemoved.Should().BeTrue();

                    await desk.SaveListAsync(selected);
                    (await desk.RowsAsync()).Should().Be(RowsWithoutOrder100);
                    selected.Should().BeEmpty();
                }
            ),
            Saved(
                "grandchild-deletion-saved-stays-deleted-in-view",
                "注文から外して顧客の保存で消した明細は、見せる一覧に「削除」のまま残り、見せる一覧の組み立てに入らない",
                SavedElsewhereTag,
                async desk =>
                {
                    var line = desk.Line(1000);
                    var selected = Listed(line);
                    desk.Order(100).OrderLines.Remove(line);

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be("100>1 101>1 1001>100");
                    selected.Should().Equal(line);
                    line.IsRemoved.Should().BeTrue();
                    new OrderLineMapper()
                        .CreateEntities(selected, includeRemoved: true)
                        .Should()
                        .BeEmpty();
                }
            ),
            Saved(
                "deletion-saved-then-put-back-needs-mark",
                "選択の保存で消した注文を選択へ足し直しても、MarkAdded を付けるまでは例外も出ずに店へ入らず、付けると明細ごと 1 回だけ入る",
                SavedElsewhereTag,
                async desk =>
                {
                    var before = await desk.RowsAsync();
                    var order = desk.Order(100);
                    var selected = Listed(order);
                    selected.Remove(order);
                    await desk.SaveListAsync(selected);

                    selected.Add(order);
                    order.IsRemoved.Should().BeTrue();
                    await desk.SaveListAsync(selected);
                    (await desk.RowsAsync()).Should().Be(RowsWithoutOrder100);
                    selected.Should().BeEmpty();

                    selected.Add(order);
                    order.MarkAdded();
                    await desk.SaveListAsync(selected);
                    (await desk.RowsAsync()).Should().Be(before);

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(before);
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
            Saved(
                "deletion-saved-and-held-nowhere-goes-back",
                "どの一覧からも外した注文は、保存で消した後、足し直すだけで明細ごと入る",
                SavedElsewhereTag,
                async desk =>
                {
                    var before = await desk.RowsAsync();
                    var order = desk.Order(100);
                    var selected = Listed(order);
                    desk.Root.Orders.Remove(order);
                    selected.Remove(order);
                    await desk.SaveListAsync(selected);
                    (await desk.RowsAsync()).Should().Be(RowsWithoutOrder100);

                    desk.Root.Orders.Add(order);
                    order.IsAdded.Should().BeTrue();
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(before);
                }
            ),
            Saved(
                "deletion-saved-ends-the-row-edit",
                "選択から外してから行の編集を始めた注文を選択の保存で消すと、後の CancelEdit は「削除」を戻さない",
                SavedElsewhereTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    var selected = Listed(order);
                    selected.Remove(order);
                    order.BeginEdit();
                    await desk.SaveListAsync(selected);

                    order.CancelEdit();
                    order.IsRemoved.Should().BeTrue();
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsWithoutOrder100);
                }
            ),
            Saved(
                "deletion-saved-ends-the-row-edit-before-notifying",
                "削除を保存した注文が「削除」になったと知らせる時点で、行の編集はもう終わっていて、そこで CancelEdit を呼んでも店へ戻らない",
                SavedElsewhereTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    var selected = Listed(order);
                    selected.Remove(order);
                    order.BeginEdit();
                    order.PropertyChanged += (_, args) =>
                    {
                        if (args.PropertyName == nameof(order.RowState) && order.IsRemoved)
                        {
                            order.CancelEdit();
                        }
                    };

                    await desk.SaveListAsync(selected);
                    order.IsRemoved.Should().BeTrue();
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsWithoutOrder100);
                }
            ),
            Saved(
                "skipped-deletion-in-view-leaves-the-row",
                "作り直した一覧の保存で削除をフックが飛ばした顧客は、もう片方の一覧で変更なしのまま残り、店にも残る",
                SavedElsewhereTag,
                async desk =>
                {
                    var rebuilt = Rebuilt(desk.Customers);
                    var second = SecondCustomer(rebuilt);
                    rebuilt.Remove(second);
                    List<CustomerEntity> entities =
                    [
                        .. desk.Mapper.CreateEntities(rebuilt, includeRemoved: true),
                    ];
                    await desk.SaveAsync(entities, skipDeletes: true);
                    desk.Mapper.AcceptSaved(rebuilt, entities, _ => true);

                    rebuilt.RemovedItems.Should().Equal(second);
                    second.RowState.Should().Be(RowState.Unchanged);
                    await desk.SaveAllAsync();
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:s2");
                }
            ),
        ];

    /// <summary>一覧の口で保存を受け入れたときの、もう片方の一覧に残る行の答え</summary>
    /// <param name="acceptance"><see cref="ListAcceptances"/> の 1 つ</param>
    private static IEnumerable<ScenarioRow<EditModelSavedRowsCase>> AcceptedElsewhereRows(
        string acceptance
    ) =>
        [
            Saved(
                $"deletion-in-view-stays-deleted-{acceptance}",
                $"選択の一覧から外してその一覧の保存で消した注文は、選択の {acceptance} で受け入れても、顧客の保存で店へ戻らずに親の一覧からも去る",
                SavedElsewhereTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    var selected = Listed(order);
                    selected.Remove(order);

                    await desk.SaveListAsync(selected, () => AcceptThrough(acceptance, selected));
                    (await desk.RowsAsync()).Should().Be(RowsWithoutOrder100);
                    selected.RemovedItems.Should().BeEmpty();
                    desk.Root.Orders.Should().Contain(order);
                    order.IsRemoved.Should().BeTrue();

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsWithoutOrder100);
                    desk.Root.Orders.Should().NotContain(order);
                }
            ),
            Saved(
                $"deletion-by-parent-stays-deleted-{acceptance}",
                $"親の一覧から外して顧客の保存で消した注文は、親の側の {acceptance} で受け入れても、見せる一覧の保存で店へ戻らない（accept-changes は根から下の一覧へ降りる）",
                SavedElsewhereTag,
                async desk =>
                {
                    var order = desk.Order(100);
                    var selected = Listed(order);
                    desk.Root.Orders.Remove(order);

                    await desk.SaveAsync(desk.BuildAll());

                    if (acceptance == "accept-changes")
                    {
                        desk.Customers.AcceptChanges();
                    }
                    else
                    {
                        desk.Root.Orders.AcceptRemoved();
                    }

                    selected.Should().Equal(order);
                    order.IsRemoved.Should().BeTrue();

                    await desk.SaveListAsync(selected);
                    (await desk.RowsAsync()).Should().Be(RowsWithoutOrder100);
                    selected.Should().BeEmpty();
                }
            ),
            Saved(
                $"deletion-held-nowhere-goes-back-{acceptance}",
                $"どの一覧からも外した注文は、保存で消して {acceptance} で受け入れた後、足し直すだけで明細ごと入る",
                SavedElsewhereTag,
                async desk =>
                {
                    var before = await desk.RowsAsync();
                    var order = desk.Order(100);
                    var selected = Listed(order);
                    desk.Root.Orders.Remove(order);
                    selected.Remove(order);

                    await desk.SaveListAsync(selected, () => AcceptThrough(acceptance, selected));
                    (await desk.RowsAsync()).Should().Be(RowsWithoutOrder100);
                    desk.Root.Orders.Add(order);
                    order.IsAdded.Should().BeTrue();

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(before);
                }
            ),
            Saved(
                $"new-row-remembered-in-view-goes-on-{acceptance}",
                $"組み立ての後に作り直した一覧から外した新しい顧客は、その一覧の {acceptance} の後も新しい行のままで、もう片方の一覧の保存で入る",
                SavedElsewhereTag,
                async desk =>
                {
                    var added = desk.AddCustomer(9);
                    var rebuilt = Rebuilt(desk.Customers);
                    _ = desk.Mapper.CreateEntities(rebuilt, includeRemoved: true).ToList();
                    rebuilt.Remove(added);

                    AcceptThrough(acceptance, rebuilt);
                    rebuilt.RemovedItems.Should().BeEmpty();
                    added.IsAdded.Should().BeTrue();

                    await desk.SaveAllAsync();
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:s2 9:n9");
                }
            ),
        ];

    /// <summary>注文 100 を選択の一覧から外し、その一覧の保存で消してから、顧客を保存する</summary>
    private static ScenarioRow<EditModelSavedRowsCase> DeletedInViewRow(
        string id,
        string description,
        bool mark
    ) =>
        Saved(
            id,
            description,
            SavedElsewhereTag,
            async desk =>
            {
                var order = desk.Order(100);
                var selected = Listed(order);
                selected.Remove(order);

                if (mark)
                {
                    order.MarkRemoved();
                }

                await desk.SaveListAsync(selected);
                (await desk.RowsAsync()).Should().Be(RowsWithoutOrder100);
                desk.Root.Orders.Should().Contain(order);
                order.IsRemoved.Should().BeTrue();

                await desk.SaveAllAsync();
                (await desk.RowsAsync()).Should().Be(RowsWithoutOrder100);
                desk.Root.Orders.Should().NotContain(order);
                desk.Customers.HasChanges.Should().BeFalse();
            }
        );
}
