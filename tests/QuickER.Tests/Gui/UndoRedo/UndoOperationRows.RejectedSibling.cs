using AwesomeAssertions;
using QuickER.Model;
using QuickER.ViewModels;

namespace QuickER.Tests.Gui.UndoRedo;

internal static partial class UndoOperationRows
{
    /// <summary>同じ列ペアになる編集の入口</summary>
    private enum SiblingPairEntry
    {
        /// <summary>確定した行の列を選び直す</summary>
        EditRow,

        /// <summary>追加中の行の両側を選ぶ</summary>
        CompleteSlot,

        /// <summary>行を 1 つ消す</summary>
        RemoveRow,
    }

    /// <summary>
    /// 同じ親子のほかのリレーションと同じ列ペアになる編集を断る行の全組（相手が本物・論理 × 名前あり・なし × 編集の入口 3 つ）
    /// </summary>
    /// <remarks>
    /// 相手は制約名か、DDL が付ける名前か、どちらも無ければ（名前の無い論理のリレーションは DDL に出ない）親と子の表の名前で名指しする。
    /// </remarks>
    private static IEnumerable<UndoRow> RejectedSiblingRows()
    {
        foreach (var logical in new[] { false, true })
        {
            foreach (var named in new[] { true, false })
            {
                foreach (var entry in Enum.GetValues<SiblingPairEntry>())
                {
                    yield return Row(
                            $"relationship-same-pairs-as-{(logical ? "logical" : "real")}-{(named ? "named" : "unnamed")}-sibling-by-{SiblingId(entry)}-is-rejected",
                            "同じ親子のほかのリレーションと同じ列ペアになる編集は、相手の種類と名前の有無に依らず断り、相手を名指しする"
                        )
                        .Diagram(() => OrderLineShipmentDiagram("OrderId", "LineNo", "AltLineNo"))
                        .Prepare(
                            "相手のリレーションと、あと 1 手で同じ列ペアになるリレーションを置く",
                            vm => PrepareSibling(vm, logical, named, entry)
                        )
                        .Operate(
                            UndoEntry.Screen,
                            "2 本目を相手と同じ列ペアにする",
                            vm => EditToSiblingPairs(vm, entry)
                        )
                        .NoHistory()
                        .Check(
                            UndoStage.Operated,
                            "ステータスバーが相手を名指しする",
                            vm =>
                            {
                                if (named)
                                {
                                    vm.StatusMessage.Should().Contain("FK_Sibling");
                                }
                                else if (logical)
                                {
                                    vm.StatusMessage.Should()
                                        .MatchRegex("OrderLine.*→.*Shipment")
                                        .And.NotContain("FK_");
                                }
                                else
                                {
                                    vm.StatusMessage.Should().Contain("FK_Shipment_OrderLine");
                                }
                            }
                        );
                }
            }
        }
    }

    private static string SiblingId(SiblingPairEntry entry) =>
        entry switch
        {
            SiblingPairEntry.EditRow => "edit",
            SiblingPairEntry.CompleteSlot => "slot",
            SiblingPairEntry.RemoveRow => "remove",
            _ => throw new ArgumentOutOfRangeException(nameof(entry), entry, null),
        };

    /// <summary>相手（1 本目）と、入口の 1 手で相手と同じ列ペアになる 2 本目を置く</summary>
    private static void PrepareSibling(
        MainViewModel vm,
        bool logical,
        bool named,
        SiblingPairEntry entry
    )
    {
        if (entry == SiblingPairEntry.RemoveRow)
        {
            LinkPairs(vm, ("OrderId", "OrderId"));
            LinkPairs(vm, ("OrderId", "OrderId"), ("LineNo", "LineNo"));
        }
        else
        {
            LinkPairs(vm, ("OrderId", "OrderId"), ("LineNo", "LineNo"));
            LinkPairs(
                vm,
                entry == SiblingPairEntry.EditRow
                    ? [("OrderId", "OrderId"), ("LineNo", "AltLineNo")]
                    : [("OrderId", "OrderId")]
            );
        }

        vm.Relationships[0].IsLogical = logical;
        vm.Relationships[0].ConstraintName = named ? "FK_Sibling" : null;
        vm.UndoRedo.Clear();
    }

    /// <summary>2 本目を、入口の 1 手で相手と同じ列ペアにする</summary>
    private static void EditToSiblingPairs(MainViewModel vm, SiblingPairEntry entry)
    {
        var relationship = vm.Relationships[1];

        switch (entry)
        {
            case SiblingPairEntry.EditRow:
                relationship.ColumnPairRows[1].SelectedTargetColumn = ChildColumn(vm, "LineNo");
                break;
            case SiblingPairEntry.CompleteSlot:
                vm.AddRelationshipColumnPairSlotCommand.Execute(relationship);
                relationship.ColumnPairRows[1].SelectedSourceColumn = vm.Entities[0]
                    .Columns.Single(column => column.Name == "LineNo");
                relationship.ColumnPairRows[1].SelectedTargetColumn = ChildColumn(vm, "LineNo");
                break;
            case SiblingPairEntry.RemoveRow:
                vm.RemoveRelationshipColumnPairCommand.Execute(relationship.ColumnPairRows[1]);
                break;
        }
    }
}
