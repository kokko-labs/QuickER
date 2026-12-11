using AwesomeAssertions;
using QuickER.Documents;
using QuickER.Model;
using QuickER.Resources;
using QuickER.UndoRedo;
using QuickER.ViewModels;

namespace QuickER.Tests.Gui.UndoRedo;

internal static partial class UndoOperationRows
{
    /// <summary>
    /// ほかの表の列から型を借りたパラメータ：列・表が外れたら、型を借りたクエリをステータスバーで名指しする
    /// （クエリは書き換えず、Undo で列・表が戻れば参照も生き返る。一緒に外れる表のクエリは名指ししない）
    /// </summary>
    private static IEnumerable<UndoRow> QueryParameterBorrowRows()
    {
        yield return Row(
                "query-borrowed-column-remove-warns-with-table-qualified-name",
                "型を借りられた列を削除すると、自分の表のクエリは名前で、型を借りたほかの表のクエリは「表.クエリ」で名指しし、同じ名前の自分の列を使うクエリは名指ししない"
            )
            .Diagram(BorrowedParameterDiagram)
            .Prepare("Customer を選ぶ", vm => vm.SelectedEntity = TableNamed(vm, "Customer"))
            .Operate(
                UndoEntry.Screen,
                "RemoveColumnCommand（Customer.CustomerId）",
                vm => vm.RemoveColumnCommand.Execute(SelectedColumnNamed(vm, "CustomerId"))
            )
            .Commands(typeof(RemoveColumnCommand))
            .Check(
                UndoStage.Operated,
                "ステータスが Customer のクエリ ById と Order.ByCustomer を名指しし、Order.ByOwnCustomer は名指ししない",
                vm =>
                    vm.StatusMessage.Should()
                        .Be(
                            string.Format(
                                Strings.Status_RemovedColumnStillReferencedByQueries,
                                "CustomerId",
                                "Order.ByCustomer, ById"
                            )
                        )
            )
            .Check(
                UndoStage.Undone,
                "借りたパラメータが戻った Customer の列へ解決する",
                vm =>
                    vm.Queries.Single(query => query.Name == "ByCustomer")
                        .Parameters.Single()
                        .SourceColumnId.Should()
                        .Be(ColumnNamedIn(TableNamed(vm, "Customer"), "CustomerId").Id)
            );

        yield return Row(
                "query-borrowed-table-remove-warns-and-undo-revives-references",
                "型を借りられた表を削除すると、型を借りたほかの表のクエリを名指しし（表と一緒に消えるクエリは名指ししない）、Undo で参照が生き返る"
            )
            .Diagram(BorrowedParameterDiagram)
            .Prepare("Customer を選ぶ", vm => vm.SelectedEntity = TableNamed(vm, "Customer"))
            .Operate(
                UndoEntry.Screen,
                "RemoveSelectedEntityCommand（Customer。Customer のクエリ ById はテーブルと一緒に取り除かれる）",
                vm => vm.RemoveSelectedEntityCommand.Execute(null)
            )
            .Commands(typeof(RemoveEntityCommand))
            .Check(
                UndoStage.Operated,
                "ステータスが Customer と Order.ByCustomer だけを名指しし、クエリは書き換えない",
                vm =>
                {
                    vm.StatusMessage.Should()
                        .Be(
                            string.Format(
                                Strings.Status_RemovedTableStillReferencedByQueries,
                                "Customer",
                                "Order.ByCustomer"
                            )
                        );
                    vm.Queries.Select(query => query.Name)
                        .Should()
                        .Equal("ByCustomer", "ByOwnCustomer");
                }
            )
            .Check(
                UndoStage.Undone,
                "Customer のクエリが戻り、借りたパラメータが戻った Customer の列へ解決する",
                vm =>
                {
                    vm.Queries.Select(query => query.Name)
                        .Should()
                        .Equal("ByCustomer", "ByOwnCustomer", "ById");
                    vm.Queries.Single(query => query.Name == "ByCustomer")
                        .Parameters.Single()
                        .SourceColumnId.Should()
                        .Be(ColumnNamedIn(TableNamed(vm, "Customer"), "CustomerId").Id);
                }
            )
            .Check(
                UndoStage.Redone,
                "Redo でも同じく名指しする",
                vm =>
                    vm.StatusMessage.Should()
                        .Be(
                            string.Format(
                                Strings.Status_RemovedTableStillReferencedByQueries,
                                "Customer",
                                "Order.ByCustomer"
                            )
                        )
            );

        yield return Row(
                "query-borrowed-tables-removed-together-do-not-warn",
                "型を借りたクエリの表と借りられた表をまとめて削除すると、どのクエリも残らないのでステータスを変えない"
            )
            .Diagram(BorrowedParameterDiagram)
            .Prepare(
                "全テーブルを選び、ステータスを控える",
                vm =>
                {
                    vm.SelectAllEntitiesCommand.Execute(null);
                    Remember(vm, "status", vm.StatusMessage);
                }
            )
            .Operate(
                UndoEntry.Screen,
                "RemoveSelectedEntityCommand（Order と Customer）",
                vm => vm.RemoveSelectedEntityCommand.Execute(null)
            )
            .Commands(typeof(GroupRemoveEntitiesCommand))
            .Check(
                UndoStage.Operated,
                "ステータスは操作の前のまま",
                vm => vm.StatusMessage.Should().Be(Recall<string>(vm, "status"))
            )
            .Check(
                UndoStage.Redone,
                "ステータスは操作の前のまま",
                vm => vm.StatusMessage.Should().Be(Recall<string>(vm, "status"))
            );

        yield return Row(
                "query-borrowed-two-tables-removed-together-warn-in-one-message",
                "型を借りられた表 2 つと借りられない表 1 つをまとめて削除すると、借りられた 2 つの表と型を借りたクエリを 1 つの文で名指しする（2 つの表から借りるクエリは 1 回・借りられない表は名指ししない）"
            )
            .Diagram(BorrowedParameterDiagram)
            .Prepare(
                "表 Region（RegionCode PK）と型を借りられない表 Memo と、Customer.CustomerId と Region.RegionCode の両方から型を借りる Order のクエリ ByCustomerAndRegion を足す",
                vm =>
                {
                    var regionCode = new Column
                    {
                        Name = "RegionCode",
                        DataType = "nvarchar(10)",
                        IsPrimaryKey = true,
                    };
                    vm.Entities.Add(
                        new EntityViewModel(
                            new Entity { TableName = "Region", Columns = { regionCode } },
                            new EntityLayout()
                        )
                    );
                    vm.Entities.Add(
                        new EntityViewModel(
                            new Entity
                            {
                                TableName = "Memo",
                                Columns =
                                {
                                    new Column { Name = "MemoId", DataType = "int" },
                                },
                            },
                            new EntityLayout()
                        )
                    );
                    vm.Queries.Add(
                        new QueryDefinition
                        {
                            EntityId = TableNamed(vm, "Order").Id,
                            Name = "ByCustomerAndRegion",
                            Parameters =
                            {
                                new QueryParameter
                                {
                                    Name = "customerId",
                                    SourceColumnId = ColumnNamedIn(
                                        TableNamed(vm, "Customer"),
                                        "CustomerId"
                                    ).Id,
                                },
                                new QueryParameter
                                {
                                    Name = "regionCode",
                                    SourceColumnId = regionCode.Id,
                                },
                            },
                        }
                    );
                }
            )
            .Operate(
                UndoEntry.Screen,
                "UndoRedo.Execute(GroupRemoveEntitiesCommand(Customer, Memo, Region))（コマンドを直接）",
                vm =>
                    vm.UndoRedo.Execute(
                        new GroupRemoveEntitiesCommand(
                            vm,
                            [
                                TableNamed(vm, "Customer"),
                                TableNamed(vm, "Memo"),
                                TableNamed(vm, "Region"),
                            ]
                        )
                    )
            )
            .Commands(typeof(GroupRemoveEntitiesCommand))
            .Check(
                UndoStage.Operated,
                "ステータスが 1 つの文で Customer・Region と Order.ByCustomer・Order.ByCustomerAndRegion を名指しする",
                vm =>
                    vm.StatusMessage.Should()
                        .Be(
                            string.Format(
                                Strings.Status_RemovedTablesStillReferencedByQueries,
                                "'Customer', 'Region'",
                                "Order.ByCustomer, Order.ByCustomerAndRegion"
                            )
                        )
            )
            .Check(
                UndoStage.Redone,
                "Redo でも同じ 1 つの文",
                vm =>
                    vm.StatusMessage.Should()
                        .Be(
                            string.Format(
                                Strings.Status_RemovedTablesStillReferencedByQueries,
                                "'Customer', 'Region'",
                                "Order.ByCustomer, Order.ByCustomerAndRegion"
                            )
                        )
            );

        yield return Row(
                "query-borrowed-table-add-undo-warns",
                "テーブルの追加を Undo して表が外れると、その列から型を借りたほかの表のクエリを名指しする"
            )
            .Diagram(BorrowFromAddedTableDiagram)
            .Operate(
                UndoEntry.Screen,
                "UndoRedo.Execute(AddEntityCommand(Region。列 RegionCode の Id は Order のクエリが先に借りている))",
                vm =>
                    vm.UndoRedo.Execute(
                        new AddEntityCommand(
                            vm,
                            new EntityViewModel(
                                new Entity
                                {
                                    TableName = "Region",
                                    Columns =
                                    {
                                        new Column
                                        {
                                            Id = RegionCodeColumnId,
                                            Name = "RegionCode",
                                            DataType = "nvarchar(10)",
                                            IsPrimaryKey = true,
                                        },
                                    },
                                },
                                new EntityLayout()
                            )
                        )
                    )
            )
            .Commands(typeof(AddEntityCommand))
            .Check(
                UndoStage.Operated,
                "テーブルを足しただけではクエリを名指ししない",
                vm => vm.StatusMessage.Should().NotContain("ByRegion")
            )
            .Check(
                UndoStage.Undone,
                "Undo で表が外れると、型を借りた Order.ByRegion を名指しする",
                vm =>
                    vm.StatusMessage.Should()
                        .Be(
                            string.Format(
                                Strings.Status_RemovedTableStillReferencedByQueries,
                                "Region",
                                "Order.ByRegion"
                            )
                        )
            );
    }

    /// <summary>
    /// Order(OrderId PK, CustomerId) と Customer(CustomerId PK) に、Customer.CustomerId から型を借りる Order のクエリ ByCustomer・
    /// 自分の Order.CustomerId を使う Order のクエリ ByOwnCustomer・Customer のクエリ ById を置いた図
    /// </summary>
    private static MainViewModel BorrowedParameterDiagram()
    {
        var vm = new MainViewModel();
        var orderCustomerId = new Column { Name = "CustomerId", DataType = "int" };
        var customerId = new Column
        {
            Name = "CustomerId",
            DataType = "int",
            IsPrimaryKey = true,
        };
        var order = new EntityViewModel(
            new Entity
            {
                TableName = "Order",
                Columns =
                {
                    new Column
                    {
                        Name = "OrderId",
                        DataType = "int",
                        IsPrimaryKey = true,
                    },
                    orderCustomerId,
                },
            },
            new EntityLayout()
        );
        var customer = new EntityViewModel(
            new Entity { TableName = "Customer", Columns = { customerId } },
            new EntityLayout()
        );
        vm.Entities.Add(order);
        vm.Entities.Add(customer);
        vm.Queries.Add(
            new QueryDefinition
            {
                EntityId = order.Id,
                Name = "ByCustomer",
                Parameters =
                {
                    new QueryParameter { Name = "customerId", SourceColumnId = customerId.Id },
                },
            }
        );
        vm.Queries.Add(
            new QueryDefinition
            {
                EntityId = order.Id,
                Name = "ByOwnCustomer",
                Parameters =
                {
                    new QueryParameter { Name = "customerId", SourceColumnId = orderCustomerId.Id },
                },
            }
        );
        vm.Queries.Add(
            new QueryDefinition
            {
                EntityId = customer.Id,
                Name = "ById",
                Parameters =
                {
                    new QueryParameter { Name = "id", SourceColumnId = customerId.Id },
                },
            }
        );

        return vm;
    }

    /// <summary><see cref="BorrowFromAddedTableDiagram"/> のクエリが型を借りる、まだ図に無い列 RegionCode の Id</summary>
    private static readonly Guid RegionCodeColumnId = new("4b8e2f61-0c3d-4a7e-b9d5-71a2c6e8f034");

    /// <summary>
    /// Order(OrderId PK) に、まだ図に無い列 RegionCode（<see cref="RegionCodeColumnId"/>）から型を借りるクエリ ByRegion を置いた図
    /// （テーブルを後から足し、その追加を Undo する経路を作る）
    /// </summary>
    private static MainViewModel BorrowFromAddedTableDiagram()
    {
        var vm = new MainViewModel();
        var order = new EntityViewModel(
            new Entity
            {
                TableName = "Order",
                Columns =
                {
                    new Column
                    {
                        Name = "OrderId",
                        DataType = "int",
                        IsPrimaryKey = true,
                    },
                },
            },
            new EntityLayout()
        );
        vm.Entities.Add(order);
        vm.Queries.Add(
            new QueryDefinition
            {
                EntityId = order.Id,
                Name = "ByRegion",
                Parameters =
                {
                    new QueryParameter { Name = "regionCode", SourceColumnId = RegionCodeColumnId },
                },
            }
        );

        return vm;
    }

    /// <summary>テーブルの中の名前の列</summary>
    private static ColumnViewModel ColumnNamedIn(EntityViewModel entity, string name) =>
        entity.Columns.Single(column => column.Name == name);
}
