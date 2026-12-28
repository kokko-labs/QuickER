using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// em-saved-rows の、同じ行を持つ一覧を作り直す形と、選択の一覧にも入れる形：作り直した一覧から外した行は保存で消え、選択の一覧から
/// 外しただけの行は残る
/// </summary>
/// <remarks>
/// どちらの形も、外した時点では 2 つの一覧が同じ行を持ち、違いは後でどちらの一覧を保存するかにだけ現れる。居場所の列のエンジンは
/// 読み込んだ根の一覧だけを保存するので、作り直した一覧を保存する形はここが受け持つ。
/// </remarks>
internal static partial class EditModelScenarioRows
{
    private static readonly RowTag RebuiltListTag = RowTag.Ledger("editmodel-rebuilt-list");

    private static readonly RowTag SelectedListTag = RowTag.Ledger("r2mc2");

    /// <summary>注文 101 を消した店の注文と明細</summary>
    private const string RowsWithoutOrder101 = "100>1 1000>100 1001>100";

    private static IEnumerable<ScenarioRow<EditModelSavedRowsCase>> RebuiltListRows() =>
        [
            Saved(
                "rebuilt-root-list-removes",
                "根の一覧を、前の一覧を片づけずに作り直しても、新しい一覧から外した行は保存で消える",
                RebuiltListTag,
                desk => RemovesSecondCustomerAsync(desk, Rebuilt(desk.Customers))
            ),
            Saved(
                "rebuilt-root-list-removes-after-clear",
                "根の一覧を作り直した後に前の一覧を片づけても、新しい一覧から外した行は保存で消える",
                RebuiltListTag,
                desk =>
                {
                    var rebuilt = Rebuilt(desk.Customers);
                    desk.Customers.Clear();
                    return RemovesSecondCustomerAsync(desk, rebuilt);
                }
            ),
            Saved(
                "rebuilt-root-list-removes-from-snapshot",
                "行を控えて前の一覧を片づけてから作り直した根の一覧でも、外した行は保存で消える",
                RebuiltListTag,
                desk =>
                {
                    var rows = desk.Customers.ToArray();
                    desk.Customers.Clear();
                    return RemovesSecondCustomerAsync(desk, Rebuilt(rows));
                }
            ),
            Saved(
                "rebuilt-root-list-marks",
                "作り直した根の一覧の行に削除の印を付けて保存すると、店から消え、受け入れで一覧からも去る",
                RebuiltListTag,
                async desk =>
                {
                    var rebuilt = Rebuilt(desk.Customers);
                    var marked = SecondCustomer(rebuilt);
                    marked.MarkRemoved();

                    await desk.SaveListAsync(rebuilt);
                    (await desk.CustomersAsync()).Should().Be("1:s1");
                    rebuilt.Should().NotContain(marked);
                    rebuilt.HasChanges.Should().BeFalse();
                }
            ),
            Saved(
                "rebuilt-root-list-row-hands",
                "作り直した根の一覧では、行の側の並べ替えと取り外しが、新しい一覧に働く",
                RebuiltListTag,
                async desk =>
                {
                    var rebuilt = Rebuilt(desk.Customers);
                    var (first, second) = (rebuilt[0], rebuilt[1]);

                    first.MoveToNext().Should().BeTrue();
                    rebuilt.Should().Equal(second, first);
                    first.IndexInParent.Should().Be(1);

                    second.RemoveFromParent().Should().BeTrue();
                    rebuilt.Should().Equal(first);
                    await desk.SaveListAsync(rebuilt);
                    (await desk.CustomersAsync()).Should().Be("1:s1");
                    rebuilt.HasChanges.Should().BeFalse();
                }
            ),
            Saved(
                "rebuilt-root-list-accepts-update",
                "作り直した根の一覧の行を変えて保存し、受け入れると変更なしになり、次の保存は何も書かない",
                RebuiltListTag,
                async desk =>
                {
                    var rebuilt = Rebuilt(desk.Customers);
                    var edited = SecondCustomer(rebuilt);
                    edited.BindingName = "edited";

                    await desk.SaveListAsync(rebuilt);
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:edited");
                    edited.RowState.Should().Be(RowState.Unchanged);
                    rebuilt.HasChanges.Should().BeFalse();
                    desk.Mapper.CreateEntities(rebuilt, includeRemoved: true)
                        .Should()
                        .OnlyContain(entity => entity.RowState == RowState.Unchanged);
                }
            ),
            Saved(
                "rebuilt-child-list-removes",
                "子の一覧を作り直して親へ渡してから外した行は、保存で消える",
                RebuiltListTag,
                async desk =>
                {
                    var rebuilt = Rebuilt(desk.Root.Orders);
                    desk.Root.Orders = rebuilt;
                    rebuilt.Remove(Order101(rebuilt));

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsWithoutOrder101);
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
            Saved(
                "rebuilt-child-list-removed-before-assign",
                "子の一覧を作り直し、行を外してから親へ渡しても、外した行は保存で消える",
                RebuiltListTag,
                async desk =>
                {
                    var rebuilt = Rebuilt(desk.Root.Orders);
                    rebuilt.Remove(Order101(rebuilt));
                    desk.Root.Orders = rebuilt;

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsWithoutOrder101);
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
            Saved(
                "rebuilt-child-list-saved-as-roots",
                "子の一覧の行で作った一覧を、親へ渡さずに根の一覧として保存しても、外した行は消える",
                RebuiltListTag,
                async desk =>
                {
                    var rebuilt = Rebuilt(desk.Root.Orders);
                    rebuilt.Remove(Order101(rebuilt));

                    rebuilt.HasChanges.Should().BeTrue();
                    await desk.SaveListAsync(rebuilt);
                    (await desk.RowsAsync()).Should().Be(RowsWithoutOrder101);
                    rebuilt.HasChanges.Should().BeFalse();
                }
            ),
            Saved(
                "rebuilt-child-list-cleared-before-assign",
                "子の一覧を作り直し、前の一覧を片づけてから親へ渡しても、その後に外した行は保存で消える",
                RebuiltListTag,
                async desk =>
                {
                    var rebuilt = Rebuilt(desk.Root.Orders);
                    desk.Root.Orders.Clear();
                    desk.Root.Orders = rebuilt;
                    rebuilt.Remove(Order101(rebuilt));

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsWithoutOrder101);
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
            Saved(
                "selected-root-row-leaves-only-the-list",
                "根の行を選択の一覧にも入れ、選択の一覧から外しただけでは、根の一覧の保存は行を消さない",
                SelectedListTag,
                async desk =>
                {
                    var selected = new EditModelCollection<CustomerEditModel>
                    {
                        SecondCustomer(desk.Customers),
                    };
                    selected.RemoveAt(0);

                    await desk.SaveAllAsync();
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:s2");
                    desk.Customers.Should().HaveCount(2);
                }
            ),
        ];

    /// <summary>作り直した根の一覧から顧客 2 を外し、その一覧を保存すると店から消えることを確かめる</summary>
    private static async Task RemovesSecondCustomerAsync(
        EditModelSavedRowsDesk desk,
        EditModelCollection<CustomerEditModel> rebuilt
    )
    {
        rebuilt.Remove(SecondCustomer(rebuilt));

        rebuilt.HasChanges.Should().BeTrue();
        await desk.SaveListAsync(rebuilt);
        (await desk.CustomersAsync()).Should().Be("1:s1");
        rebuilt.HasChanges.Should().BeFalse();
    }

    /// <summary>同じ行を同じ順に持つ新しい一覧</summary>
    private static EditModelCollection<T> Rebuilt<T>(IEnumerable<T> rows)
        where T : EditModelBaseCore => new(rows);

    private static CustomerEditModel SecondCustomer(IEnumerable<CustomerEditModel> rows) =>
        rows.Single(row => row.CustomerId!.Value == 2);

    private static OrderEditModel Order101(IEnumerable<OrderEditModel> rows) =>
        rows.Single(row => row.OrderId!.Value == 101);
}
