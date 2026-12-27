using AwesomeAssertions;
using QuickER.Model;
using QuickER.UndoRedo;
using QuickER.ViewModels;
using CodeGenStrings = QuickER.CodeGen.CSharp.Resources.Strings;

namespace QuickER.Tests.Gui.UndoRedo;

internal static partial class UndoOperationRows
{
    /// <summary>
    /// リレーションの操作で、リレーションから作る C# の名前が列の名前とぶつかったら、操作は通してステータスバーで知らせる
    /// （Undo・Redo でぶつかりが戻ったときも知らせ、ぶつかりが消えたときと図の丸ごとの置き換えでは知らせない）
    /// </summary>
    private static IEnumerable<UndoRow> RelationshipNameClashRows()
    {
        yield return Row(
                "relationship-name-clash-add-warns-again-on-redo",
                "引いたリレーションの名前が列とぶつかると知らせ、Undo では知らせず、Redo でもう一度知らせる"
            )
            .Diagram(() => ClashDiagram())
            .Operate(
                UndoEntry.Screen,
                "UndoRedo.Execute(AddRelationshipCommand(customers → orders))",
                vm =>
                    vm.UndoRedo.Execute(
                        new AddRelationshipCommand(
                            vm,
                            new RelationshipViewModel(
                                ClashRelationship(vm.ToDiagramModel(), "ship_customer_id"),
                                TableNamed(vm, "customers"),
                                TableNamed(vm, "orders")
                            )
                        )
                    )
            )
            .Commands(typeof(AddRelationshipCommand))
            .Check(UndoStage.Operated, "ぶつかる列と表を名指しする", ExpectClash)
            .Check(UndoStage.Undone, "ぶつかりが消えても、新しく知らせない", ExpectNoNewStatus)
            .Check(UndoStage.Redone, "ぶつかりが戻ると、また知らせる", ExpectClashAgain);

        yield return Row(
                "relationship-name-clash-remove-one-of-two-warns",
                "2 本のうち 1 本を消して、残る 1 本の名前が列とぶつかると知らせる"
            )
            .Diagram(() => ClashDiagram("ship_customer_id", "bill_customer_id"))
            .Prepare(
                "2 本目のリレーションを選ぶ",
                vm => vm.OnRelationshipClicked(vm.Relationships[1])
            )
            .Operate(
                UndoEntry.Screen,
                "RemoveSelectedRelationshipCommand",
                vm => vm.RemoveSelectedRelationshipCommand.Execute(null)
            )
            .Commands(typeof(RemoveRelationshipCommand))
            .Check(UndoStage.Operated, "ぶつかる列と表を名指しする", ExpectClash)
            .Check(UndoStage.Undone, "ぶつかりが消えても、新しく知らせない", ExpectNoNewStatus)
            .Check(UndoStage.Redone, "ぶつかりが戻ると、また知らせる", ExpectClashAgain);

        yield return Row(
                "relationship-name-clash-remove-foreign-key-column-warns",
                "2 本のうち 1 本の外部キーの列を消して列ペアが無くなり、残る 1 本の名前が列とぶつかると知らせる"
            )
            .Diagram(() => ClashDiagram("ship_customer_id", "bill_customer_id"))
            .Prepare("orders を選ぶ", vm => vm.SelectedEntity = TableNamed(vm, "orders"))
            .Operate(
                UndoEntry.Screen,
                "RemoveColumnCommand（orders.bill_customer_id）",
                vm => vm.RemoveColumnCommand.Execute(SelectedColumnNamed(vm, "bill_customer_id"))
            )
            .Commands(typeof(RemoveColumnCommand))
            .Check(UndoStage.Operated, "ぶつかる列と表を名指しする", ExpectClash)
            .Check(UndoStage.Undone, "ぶつかりが消えても、新しく知らせない", ExpectNoNewStatus);

        yield return Row(
                "relationship-name-clash-type-change-warns",
                "2 本のうち 1 本を、名前を作らない多対多へ変えて、残る 1 本の名前が列とぶつかると知らせる"
            )
            .Diagram(() => ClashDiagram("ship_customer_id", "bill_customer_id"))
            .Operate(
                UndoEntry.Tracker,
                "Type = ManyToMany",
                vm => vm.Relationships[1].Type = RelationshipType.ManyToMany
            )
            .Commands(typeof(SnapshotChangeCommand))
            .Check(UndoStage.Operated, "ぶつかる列と表を名指しする", ExpectClash)
            .Check(UndoStage.Undone, "ぶつかりが消えても、新しく知らせない", ExpectNoNewStatus);

        yield return Row(
                "relationship-name-clash-column-pair-change-warns",
                "2 本のうち 1 本の子の列を変えて、リレーションの名前が列とぶつかると知らせる"
            )
            .Diagram(() => ClashDiagram("ship_customer_id", "bill_customer_id"))
            .Operate(
                UndoEntry.Screen,
                "SelectedTargetColumn = orders.gift_customer_id",
                vm =>
                    vm.Relationships[1].ColumnPairRows[0].SelectedTargetColumn = ColumnNamedIn(
                        TableNamed(vm, "orders"),
                        "gift_customer_id"
                    )
            )
            .Commands(typeof(ChangeRelationshipColumnPairsCommand))
            .Check(
                UndoStage.Operated,
                "ぶつかる列と表を名指しする",
                vm =>
                {
                    vm.StatusMessage.Should().Be(ClashMessage("gift_customer", "GiftCustomer"));
                    Remember(vm, "clash-generation", vm.StatusGenerationForTests);
                }
            )
            .Check(UndoStage.Undone, "ぶつかりが消えても、新しく知らせない", ExpectNoNewStatus);

        yield return Row(
                "relationship-name-clash-imported-does-not-warn",
                "ぶつかりを持つ図へ丸ごと置き換えても、その後に関わらない名前を変えても知らせない"
            )
            .Diagram(() => ClashDiagram("ship_customer_id"))
            .Prepare(
                "置き換えで知らせていないことを確かめる",
                vm => vm.StatusMessage.Should().NotBe(ClashMessage())
            )
            .Operate(
                UndoEntry.Tracker,
                "customers.name = note",
                vm => ColumnNamedIn(TableNamed(vm, "customers"), "name").Name = "note"
            )
            .Commands(typeof(PropertyChangeCommand))
            .Check(
                UndoStage.Operated,
                "前からあるぶつかりは知らせない",
                vm => vm.StatusMessage.Should().NotBe(ClashMessage())
            );
    }

    private static void ExpectClash(MainViewModel vm)
    {
        vm.StatusMessage.Should().Be(ClashMessage());
        Remember(vm, "clash-generation", vm.StatusGenerationForTests);
    }

    private static void ExpectNoNewStatus(MainViewModel vm) =>
        vm.StatusGenerationForTests.Should().Be(Recall<int>(vm, "clash-generation"));

    private static void ExpectClashAgain(MainViewModel vm)
    {
        vm.StatusMessage.Should().Be(ClashMessage());
        vm.StatusGenerationForTests.Should().BeGreaterThan(Recall<int>(vm, "clash-generation"));
    }

    /// <summary>orders の列と、customers とのリレーションの名前がぶつかる知らせの文</summary>
    /// <param name="column">ぶつかる列</param>
    /// <param name="name">ぶつかる C# の名前</param>
    private static string ClashMessage(string column = "customer", string name = "Customer") =>
        string.Format(
            CodeGenStrings.RelationshipName_ClashesWithColumn,
            "orders",
            column,
            "customers",
            name
        );

    /// <summary>
    /// customers（id・name）と orders（id・customer・ship_customer_id・bill_customer_id・gift_customer・gift_customer_id）の図を、開く・取込と同じ
    /// 丸ごとの置き換えで読み込む。リレーションが 1 本だけだと、その名前 Customer が列 customer とぶつかり、2 本のうち 1 本が
    /// gift_customer_id を使うと、その名前 GiftCustomer が列 gift_customer とぶつかる
    /// </summary>
    /// <param name="foreignKeys">customers へのリレーションの、orders 側の列（1 本につき 1 列）</param>
    private static MainViewModel ClashDiagram(params string[] foreignKeys)
    {
        var model = new ErDiagram
        {
            Entities =
            [
                ClashTable("customers", "name"),
                ClashTable(
                    "orders",
                    "customer",
                    "ship_customer_id",
                    "bill_customer_id",
                    "gift_customer",
                    "gift_customer_id"
                ),
            ],
        };
        model.Relationships.AddRange(
            foreignKeys.Select(foreignKey => ClashRelationship(model, foreignKey))
        );
        var vm = new MainViewModel();
        vm.ReplaceDiagramFromModule(model);

        return vm;
    }

    private static Entity ClashTable(string name, params string[] columns) =>
        new()
        {
            TableName = name,
            Columns =
            [
                new Column
                {
                    Name = "id",
                    DataType = "int",
                    IsPrimaryKey = true,
                },
                .. columns.Select(column => new Column { Name = column, DataType = "int" }),
            ],
        };

    private static Relationship ClashRelationship(ErDiagram model, string foreignKey)
    {
        var parent = model.Entities.Single(entity => entity.TableName == "customers");
        var child = model.Entities.Single(entity => entity.TableName == "orders");

        return new Relationship
        {
            SourceEntityId = parent.Id,
            TargetEntityId = child.Id,
            Type = RelationshipType.OneToMany,
            ColumnPairs =
            [
                new RelationshipColumnPair
                {
                    SourceColumnId = parent.Columns[0].Id,
                    TargetColumnId = child.Columns.Single(column => column.Name == foreignKey).Id,
                },
            ],
        };
    }
}
