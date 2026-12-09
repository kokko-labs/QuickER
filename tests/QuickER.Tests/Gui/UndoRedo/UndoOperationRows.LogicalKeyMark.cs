using AwesomeAssertions;
using QuickER.Model;
using QuickER.Resources;
using QuickER.Services;
using QuickER.UndoRedo;
using QuickER.ViewModels;

namespace QuickER.Tests.Gui.UndoRedo;

internal static partial class UndoOperationRows
{
    /// <summary>
    /// カードのキー標識の論理の装い：リレーション・一意制約の論理の印の切り替え・論理と本物が混ざる子の列・一意制約の構成列の変更・
    /// 論理のリレーションの削除で、標識の装いが図に追従する（どの段でも <see cref="LogicalKeyMarkInvariant"/> が当たる）
    /// </summary>
    private static IEnumerable<UndoRow> LogicalKeyMarkRows()
    {
        yield return Row(
                "logical-key-mark-relationship-logical-toggle",
                "リレーションの論理の印を入れると子の列の FK の標識が論理の装いになり、Undo で戻る"
            )
            .Diagram(() => NamedConstraintsDiagram())
            .Operate(
                UndoEntry.Tracker,
                "FK_Order_Customer の IsLogical = true（リレーションの編集のチェックボックス）",
                vm => vm.Relationships[0].IsLogical = true
            )
            .Commands(typeof(PropertyChangeCommand))
            .Check(
                UndoStage.Operated,
                "CustomerId の FK の標識が論理の装い（下線・ツールチップ）になる",
                vm =>
                    ExpectLogicalMark(ColumnOf(vm, "Order", "CustomerId"), ColumnKeyMark.ForeignKey)
            )
            .Check(
                UndoStage.Undone,
                "CustomerId の FK の標識が本物の装いへ戻る",
                vm => ExpectRealMark(ColumnOf(vm, "Order", "CustomerId"), ColumnKeyMark.ForeignKey)
            );

        yield return Row(
                "logical-key-mark-unique-logical-toggle",
                "一意制約の論理の印を入れると構成列の UQ の標識が論理の装いになり、Undo で戻る"
            )
            .Diagram(() => NamedConstraintsDiagram())
            .Operate(
                UndoEntry.Tracker,
                "UQ_Order_Code の IsLogical = true（UNIQUE 制約カードのチェックボックス）",
                vm => TableNamed(vm, "Order").UniqueConstraints[0].IsLogical = true
            )
            .Commands(typeof(PropertyChangeCommand))
            .Check(
                UndoStage.Operated,
                "Code の UQ の標識が論理の装いになる",
                vm => ExpectLogicalMark(ColumnOf(vm, "Order", "Code"), ColumnKeyMark.Unique)
            )
            .Check(
                UndoStage.Undone,
                "Code の UQ の標識が本物の装いへ戻る",
                vm => ExpectRealMark(ColumnOf(vm, "Order", "Code"), ColumnKeyMark.Unique)
            );

        yield return Row(
                "logical-key-mark-mixed-real-and-logical-relationships",
                "同じ子の列に論理と本物のリレーションが混ざる間は本物の装いで、残りも論理にすると論理の装いになる"
            )
            .Diagram(() => DiagramWithSecondForeignKey(NamedConstraintsDiagram(logical: true)))
            .Check(
                UndoStage.Undone,
                "論理と本物が混ざる CustomerId は本物の装い",
                vm => ExpectRealMark(ColumnOf(vm, "Order", "CustomerId"), ColumnKeyMark.ForeignKey)
            )
            .Operate(
                UndoEntry.Tracker,
                "本物の FK_Order_Customer_2 の IsLogical = true",
                vm => vm.Relationships[1].IsLogical = true
            )
            .Commands(typeof(PropertyChangeCommand))
            .Check(
                UndoStage.Operated,
                "子の列のリレーションが全部論理になり、論理の装いになる",
                vm =>
                    ExpectLogicalMark(ColumnOf(vm, "Order", "CustomerId"), ColumnKeyMark.ForeignKey)
            );

        yield return Row(
                "logical-key-mark-unique-member-change-moves-logical-state",
                "論理の一意制約の構成列を選び直すと、論理の状態が新しい構成列へ移る"
            )
            .Diagram(() => NamedConstraintsDiagram(logical: true))
            .Operate(
                UndoEntry.Screen,
                "UQ_Order_Code の構成列の行で Code を CustomerId へ選び直す",
                vm =>
                    TableNamed(vm, "Order").UniqueConstraints[0].Members[0].SelectedColumn =
                        ColumnOf(vm, "Order", "CustomerId")
            )
            .Commands(typeof(ChangeUniqueConstraintColumnsCommand))
            .Check(
                UndoStage.Operated,
                "Code は構成列でなくなり標識が消え、CustomerId は論理の一意制約の構成列になる",
                vm =>
                {
                    ColumnOf(vm, "Order", "Code").KeyMark.Should().Be(ColumnKeyMark.None);
                    ColumnOf(vm, "Order", "Code").KeyMarkTextDecorations.Should().BeNull();
                    ColumnOf(vm, "Order", "CustomerId")
                        .IsLogicalOnlyUniqueConstraintMember.Should()
                        .BeTrue();
                }
            )
            .Check(
                UndoStage.Undone,
                "Code の UQ の標識が論理の装いへ戻る",
                vm => ExpectLogicalMark(ColumnOf(vm, "Order", "Code"), ColumnKeyMark.Unique)
            );

        yield return Row(
                "logical-key-mark-logical-relationship-remove-and-undo",
                "論理のリレーションを削除すると FK の標識が消え、Undo で論理の装いのまま戻る"
            )
            .Diagram(() => NamedConstraintsDiagram(logical: true))
            .Prepare(
                "論理のリレーションをクリックして選ぶ",
                vm => vm.OnRelationshipClicked(vm.Relationships[0])
            )
            .Operate(
                UndoEntry.Screen,
                "DeleteSelectedCommand（リレーション選択中）",
                vm => vm.DeleteSelectedCommand.Execute(null)
            )
            .Commands(typeof(RemoveRelationshipCommand))
            .Check(
                UndoStage.Operated,
                "CustomerId の標識が消える",
                vm =>
                {
                    var column = ColumnOf(vm, "Order", "CustomerId");
                    column.KeyMark.Should().Be(ColumnKeyMark.None);
                    column.IsLogicalOnlyForeignKey.Should().BeFalse();
                }
            )
            .Check(
                UndoStage.Undone,
                "CustomerId の FK の標識が論理の装いで戻る",
                vm =>
                    ExpectLogicalMark(ColumnOf(vm, "Order", "CustomerId"), ColumnKeyMark.ForeignKey)
            );
    }

    /// <summary>表の列（名前で引く）</summary>
    private static ColumnViewModel ColumnOf(MainViewModel vm, string table, string column) =>
        TableNamed(vm, table).Columns.Single(candidate => candidate.Name == column);

    /// <summary>論理の装いの標識（破線の下線・論理のツールチップ）</summary>
    private static void ExpectLogicalMark(ColumnViewModel column, ColumnKeyMark mark)
    {
        column.KeyMark.Should().Be(mark);
        column.KeyMarkIsLogical.Should().BeTrue();
        column
            .KeyMarkTextDecorations.Should()
            .BeSameAs(ColumnKeyMarkPalette.GetTextDecorations(mark, isLogical: true));
        column
            .KeyMarkToolTip.Should()
            .Be(
                mark == ColumnKeyMark.ForeignKey
                    ? Strings.KeyMark_LogicalForeignKey_ToolTip
                    : Strings.KeyMark_LogicalUnique_ToolTip
            );
    }

    /// <summary>本物の装いの標識（下線もツールチップも無い）</summary>
    private static void ExpectRealMark(ColumnViewModel column, ColumnKeyMark mark)
    {
        column.KeyMark.Should().Be(mark);
        column.KeyMarkIsLogical.Should().BeFalse();
        column.KeyMarkTextDecorations.Should().BeNull();
        column.KeyMarkToolTip.Should().BeNull();
    }

    /// <summary>
    /// <see cref="NamedConstraintsDiagram"/> の図に、同じ列ペア（Customer.Id → Order.CustomerId）の本物の外部キー
    /// FK_Order_Customer_2 を足した図
    /// </summary>
    private static MainViewModel DiagramWithSecondForeignKey(MainViewModel vm)
    {
        var customer = TableNamed(vm, "Customer");
        var order = TableNamed(vm, "Order");
        vm.Relationships.Add(
            new RelationshipViewModel(
                new Relationship
                {
                    SourceEntityId = customer.Id,
                    TargetEntityId = order.Id,
                    Type = RelationshipType.OneToMany,
                    ColumnPairs =
                    {
                        new RelationshipColumnPair(
                            customer.Columns[0].Id,
                            ColumnOf(vm, "Order", "CustomerId").Id
                        ),
                    },
                    ConstraintName = "FK_Order_Customer_2",
                },
                customer,
                order
            )
        );
        vm.UndoRedo.Clear();

        return vm;
    }
}
