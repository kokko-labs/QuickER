using AwesomeAssertions;
using QuickER.Model;
using QuickER.Tests.TestDoubles;
using QuickER.UndoRedo;
using QuickER.ViewModels;

namespace QuickER.Tests.Gui.UndoRedo;

internal static partial class UndoOperationRows
{
    /// <summary>追加中の列ペアの行の、先に選んで消す側と、リレーションの形</summary>
    private enum PendingSide
    {
        /// <summary>別の表の親の列</summary>
        Parent,

        /// <summary>別の表の子の列</summary>
        Child,

        /// <summary>自己参照の親の側の列</summary>
        SelfParent,

        /// <summary>自己参照の子の側の列</summary>
        SelfChild,
    }

    /// <summary>選んだ列が図から消える道</summary>
    private enum PendingColumnRemoval
    {
        /// <summary>列の削除のボタン</summary>
        Button,

        /// <summary>ツール remove_column</summary>
        Tool,

        /// <summary>列の追加の Undo</summary>
        UndoAdd,
    }

    /// <summary>
    /// 追加中の列ペアの行の片側だけを選び、その列が図から消えた後の行：消えた側の選択は外れ、もう片側を選んでも列ペアにならない
    /// </summary>
    /// <remarks>
    /// 消えた列の選択が残ると、もう片側を選んだときに図に無い列を指す列ペアが履歴へ入り、元に戻す・やり直すの後に保存した
    /// ファイルを開けなくなる（<see cref="SavedDocumentInvariant"/>）。列の追加の Undo は、追加した列が主キーでないので子の側だけ。
    /// </remarks>
    private static IEnumerable<UndoRow> PendingPairRows()
    {
        foreach (var side in Enum.GetValues<PendingSide>())
        {
            var isParentSide = side is PendingSide.Parent or PendingSide.SelfParent;

            foreach (var removal in Enum.GetValues<PendingColumnRemoval>())
            {
                if (removal == PendingColumnRemoval.UndoAdd && isParentSide)
                {
                    continue;
                }

                yield return Row(
                        $"relationship-pending-pair-{PendingId(side)}-column-gone-by-{PendingId(removal)}-does-not-complete",
                        "追加中の行で選んだ列が図から消えたら、もう片側を選んでも列ペアにならず、消えた側は未選択へ戻る"
                    )
                    .Diagram(() => PendingPairDiagram(side))
                    .Prepare(
                        "追加中の行の片側だけを選び、その列を図から消す",
                        vm => SelectThenRemove(vm, side, removal)
                    )
                    .Operate(
                        UndoEntry.Screen,
                        "追加中の行のもう片側を選ぶ",
                        vm => SelectPendingSide(vm, !isParentSide, isParentSide ? "F2" : "K2")
                    )
                    .NoHistory()
                    .Check(
                        UndoStage.Operated,
                        "追加中の行が残り、消えた側だけが未選択",
                        vm =>
                        {
                            var row = PendingPairRow(vm);
                            var (gone, chosen) = isParentSide
                                ? (row.SelectedSourceColumn, row.SelectedTargetColumn)
                                : (row.SelectedTargetColumn, row.SelectedSourceColumn);
                            gone.Should().BeNull();
                            chosen!.Name.Should().Be(isParentSide ? "F2" : "K2");
                            vm.Relationships[0].ColumnPairs.Should().ContainSingle();
                        }
                    );
            }

            yield return Row(
                    $"relationship-pending-pair-{PendingId(side)}-column-gone-then-refilled-completes",
                    "追加中の行で選んだ列が消えた後、両側を今ある列で埋め直すと、その列ペアだけが履歴に 1 件入る"
                )
                .Diagram(() => PendingPairDiagram(side))
                .Prepare(
                    "追加中の行の片側だけを選び、その列を図から消す",
                    vm => SelectThenRemove(vm, side, PendingColumnRemoval.Button)
                )
                .Operate(
                    UndoEntry.Screen,
                    "もう片側を選び、消えた側を別の列で選び直す",
                    vm =>
                    {
                        SelectPendingSide(vm, !isParentSide, isParentSide ? "F2" : "K2");
                        SelectPendingSide(vm, isParentSide, isParentSide ? "K3" : "F3");
                    }
                )
                .Commands(typeof(ChangeRelationshipColumnPairsCommand))
                .Check(
                    UndoStage.Redone,
                    "2 組目は選び直した列を指す",
                    vm =>
                        PairNames(vm.Relationships[0])
                            .Should()
                            .Equal("K1->F1", isParentSide ? "K3->F2" : "K2->F3")
                );

            ColumnViewModel? stale = null;

            yield return Row(
                    $"relationship-pending-pair-{PendingId(side)}-choosing-already-removed-column-does-not-complete",
                    "追加中の行のもう片側を選んだ後、既に図に無い列を選んでも列ペアにならない"
                )
                .Diagram(() => PendingPairDiagram(side))
                .Prepare(
                    "追加中の行を出し、列を 1 本消す",
                    vm =>
                    {
                        var relationship = vm.Relationships[0];
                        var owner = isParentSide ? relationship.Source : relationship.Target;
                        stale = owner.Columns.Single(c => c.Name == (isParentSide ? "K2" : "F2"));
                        vm.SelectedEntity = owner;
                        vm.RemoveColumnCommand.Execute(stale);
                        vm.AddRelationshipColumnPairSlotCommand.Execute(relationship);
                        vm.UndoRedo.Clear();
                    }
                )
                .Operate(
                    UndoEntry.Screen,
                    "もう片側を選び、消えた列を選ぶ（古い候補の選択）",
                    vm =>
                    {
                        SelectPendingSide(vm, !isParentSide, isParentSide ? "F3" : "K3");
                        var row = PendingPairRow(vm);

                        if (isParentSide)
                        {
                            row.SelectedSourceColumn = stale;
                        }
                        else
                        {
                            row.SelectedTargetColumn = stale;
                        }
                    }
                )
                .NoHistory()
                .Check(
                    UndoStage.Operated,
                    "列ペアは元の 1 組のまま",
                    vm => PairNames(vm.Relationships[0]).Should().Equal("K1->F1")
                );
        }
    }

    private static string PendingId(PendingSide side) =>
        side switch
        {
            PendingSide.Parent => "parent",
            PendingSide.Child => "child",
            PendingSide.SelfParent => "self-parent",
            PendingSide.SelfChild => "self-child",
            _ => throw new ArgumentOutOfRangeException(nameof(side), side, null),
        };

    private static string PendingId(PendingColumnRemoval removal) =>
        removal switch
        {
            PendingColumnRemoval.Button => "button",
            PendingColumnRemoval.Tool => "tool",
            PendingColumnRemoval.UndoAdd => "undo-add",
            _ => throw new ArgumentOutOfRangeException(nameof(removal), removal, null),
        };

    /// <summary>主キー (K1, K2, K3) の親と列 F1・F2・F3 の子（自己参照なら 1 表に両方）に、K1→F1 の外部キーを置いた図</summary>
    private static MainViewModel PendingPairDiagram(PendingSide side)
    {
        var vm = new MainViewModel(new StubDialogService());
        vm.DisableFileWatchingForTests();
        var parent = new Entity { TableName = "Parent" };
        var child = side is PendingSide.SelfParent or PendingSide.SelfChild
            ? parent
            : new Entity { TableName = "Child" };

        foreach (var name in new[] { "K1", "K2", "K3" })
        {
            parent.Columns.Add(
                new Column
                {
                    Name = name,
                    DataType = "int",
                    IsPrimaryKey = true,
                }
            );
        }

        foreach (var name in new[] { "F1", "F2", "F3" })
        {
            child.Columns.Add(new Column { Name = name, DataType = "int" });
        }

        var source = new EntityViewModel(parent);
        var target = ReferenceEquals(parent, child) ? source : new EntityViewModel(child);
        vm.Entities.Add(source);

        if (!ReferenceEquals(source, target))
        {
            vm.Entities.Add(target);
        }

        vm.Relationships.Add(
            new RelationshipViewModel(
                new Relationship
                {
                    SourceEntityId = source.Id,
                    TargetEntityId = target.Id,
                    Type = RelationshipType.OneToMany,
                    ColumnPairs =
                    [
                        new RelationshipColumnPair(
                            source.Columns.Single(column => column.Name == "K1").Id,
                            target.Columns.Single(column => column.Name == "F1").Id
                        ),
                    ],
                },
                source,
                target
            )
        );
        vm.UndoRedo.Clear();

        return vm;
    }

    /// <summary>追加中の行を出して片側だけを選び、選んだ列を指定の道で図から消す（履歴は空にする）</summary>
    private static void SelectThenRemove(
        MainViewModel vm,
        PendingSide side,
        PendingColumnRemoval removal
    )
    {
        var relationship = vm.Relationships[0];
        var isParentSide = side is PendingSide.Parent or PendingSide.SelfParent;
        var owner = isParentSide ? relationship.Source : relationship.Target;
        var name = isParentSide ? "K2" : "F2";
        vm.SelectedEntity = owner;

        if (removal == PendingColumnRemoval.UndoAdd)
        {
            vm.AddColumnCommand.Execute(null);
            name = owner.Columns[^1].Name;
        }

        vm.AddRelationshipColumnPairSlotCommand.Execute(relationship);
        SelectPendingSide(vm, isParentSide, name);

        switch (removal)
        {
            case PendingColumnRemoval.Button:
                vm.RemoveColumnCommand.Execute(owner.Columns.Single(c => c.Name == name));
                break;
            case PendingColumnRemoval.Tool:
                CallTool(
                    vm,
                    "remove_column",
                    new { table_name = owner.TableName, column_name = name }
                );
                break;
            case PendingColumnRemoval.UndoAdd:
                vm.UndoRedo.Undo();
                break;
        }

        owner.Columns.Should().NotContain(column => column.Name == name);
        vm.UndoRedo.Clear();
    }

    /// <summary>追加中の行（末尾の 1 行）</summary>
    private static RelationshipColumnPairViewModel PendingPairRow(MainViewModel vm)
    {
        var row = vm.Relationships[0].ColumnPairRows[^1];
        row.IsPendingSlot.Should().BeTrue("末尾は追加中の行のはず");

        return row;
    }

    /// <summary>追加中の行の片側で、名前の列を選ぶ</summary>
    private static void SelectPendingSide(MainViewModel vm, bool parentSide, string columnName)
    {
        var relationship = vm.Relationships[0];
        var row = relationship.ColumnPairRows[^1];

        if (parentSide)
        {
            row.SelectedSourceColumn = relationship.Source.Columns.Single(column =>
                column.Name == columnName
            );
        }
        else
        {
            row.SelectedTargetColumn = relationship.Target.Columns.Single(column =>
                column.Name == columnName
            );
        }
    }

    /// <summary>列ペアを「親列->子列」の名前で返す（図に無い列は Id のまま）</summary>
    private static List<string> PairNames(RelationshipViewModel relationship) =>
        relationship
            .SnapshotColumnPairs()
            .Select(pair =>
                $"{NameOrId(relationship.Source, pair.SourceColumnId)}->{NameOrId(relationship.Target, pair.TargetColumnId)}"
            )
            .ToList();

    private static string NameOrId(EntityViewModel entity, Guid id) =>
        entity.Columns.FirstOrDefault(column => column.Id == id)?.Name ?? id.ToString();
}
