using AwesomeAssertions;
using QuickER.Model;
using QuickER.Resources;
using QuickER.Tests.TestDoubles;
using QuickER.UndoRedo;
using QuickER.ViewModels;

namespace QuickER.Tests.Gui.UndoRedo;

internal static partial class UndoOperationRows
{
    /// <summary>
    /// 同じ親と子の 2 本目のリレーション：作成モードは既存の外部キーの子列を避けて 2 本目を作り、列ペアの編集は同じ親子のほかの
    /// リレーションと同じ列ペアの集合（並びを問わない）になる差し替えだけを断る（判定は <see cref="Relationship.FindSameForeignKey"/>）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 断った編集は履歴も図も変えず、行の選択を正本へ戻し、相手の制約名（DDL が付ける名前）をステータスバーで名指しする。
    /// 断らない対照は、兄弟の集合の一部になる編集と、列ペアの無い兄弟と並ぶ編集。
    /// </para>
    /// <para>
    /// 列ペアを持つ多対多の兄弟は、画面の ViewModel が列ペアを落とすので作れない。手で編集した図のファイルの形は、ツールの行
    /// <c>validation-relationship-same-columns-as-many-to-many-with-pairs-is-allowed</c> が受ける。
    /// </para>
    /// </remarks>
    private static IEnumerable<UndoRow> SecondRelationshipRows()
    {
        // ---------------- 作成モード ----------------

        yield return Row(
                "relationship-mode-second-same-direction-takes-next-unused-column",
                "同じ親子の 2 本目を作成モードで作れ、既定の列ペアは 1 本目が使う子列を避けて次の候補を引く"
            )
            .Diagram(UserOrderDiagram)
            .Prepare(
                "User から Order へ 1 本目を作る（EntryUserId を引く）",
                vm =>
                {
                    CreateOneToMany(vm);
                    vm.Relationships[0]
                        .ColumnPairs.Should()
                        .ContainSingle()
                        .Which.TargetColumnId.Should()
                        .Be(ChildColumn(vm, "EntryUserId").Id);
                }
            )
            .Operate(
                UndoEntry.Screen,
                "StartAddOneToManyCommand → User → Order（2 本目）",
                vm => CreateOneToMany(vm)
            )
            .Commands(typeof(AddRelationshipCommand))
            .Check(
                UndoStage.Operated,
                "2 本目は UpdateUserId を引き、両方の子列に外部キーの印が付く",
                vm =>
                {
                    vm.Relationships.Should().HaveCount(2);
                    vm.Relationships[1]
                        .ColumnPairs.Should()
                        .ContainSingle()
                        .Which.TargetColumnId.Should()
                        .Be(ChildColumn(vm, "UpdateUserId").Id);
                    ChildColumn(vm, "EntryUserId").IsForeignKey.Should().BeTrue();
                    ChildColumn(vm, "UpdateUserId").IsForeignKey.Should().BeTrue();
                }
            )
            .Check(
                UndoStage.Undone,
                "2 本目だけが消え、UpdateUserId の外部キーの印が外れる",
                vm =>
                {
                    vm.Relationships.Should().ContainSingle();
                    ChildColumn(vm, "UpdateUserId").IsForeignKey.Should().BeFalse();
                }
            );

        yield return Row(
                "relationship-mode-second-same-direction-without-candidate-has-empty-pairs",
                "引き当てられる子列が残っていない同じ親子のリレーションは、列ペアなしで作る"
            )
            .Diagram(UserOrderDiagram)
            .Prepare(
                "User から Order へ 2 本作る（EntryUserId と UpdateUserId を使い切る）",
                vm =>
                {
                    CreateOneToMany(vm);
                    CreateOneToMany(vm);
                }
            )
            .Operate(
                UndoEntry.Screen,
                "StartAddOneToManyCommand → User → Order（3 本目）",
                vm => CreateOneToMany(vm)
            )
            .Commands(typeof(AddRelationshipCommand))
            .Check(
                UndoStage.Operated,
                "3 本目は列ペアも列ペアの行も持たない",
                vm =>
                {
                    vm.Relationships.Should().HaveCount(3);
                    vm.Relationships[2].ColumnPairs.Should().BeEmpty();
                    vm.Relationships[2].ColumnPairRows.Should().BeEmpty();
                }
            );

        yield return Row(
                "relationship-mode-second-self-reference-and-other-type",
                "自己参照の 2 本目を別の種別（1 対 1）で作れ、1 本目が使う子列を避ける"
            )
            .Diagram(EmployeeDiagram)
            .Prepare(
                "Employee の自己参照の 1 対多を作る（ManagerEmployeeId を引く）",
                vm =>
                {
                    CreateSelfReference(vm, isOneToOne: false);
                    vm.Relationships[0]
                        .ColumnPairs.Should()
                        .ContainSingle()
                        .Which.TargetColumnId.Should()
                        .Be(EmployeeColumn(vm, "ManagerEmployeeId").Id);
                }
            )
            .Operate(
                UndoEntry.Screen,
                "StartAddOneToOneCommand → Employee → Employee（2 本目）",
                vm => CreateSelfReference(vm, isOneToOne: true)
            )
            .Commands(typeof(AddRelationshipCommand))
            .Check(
                UndoStage.Operated,
                "2 本目は 1 対 1 で MentorEmployeeId を引く",
                vm =>
                {
                    vm.Relationships.Should().HaveCount(2);
                    vm.Relationships[1].Type.Should().Be(RelationshipType.OneToOne);
                    vm.Relationships[1]
                        .ColumnPairs.Should()
                        .ContainSingle()
                        .Which.TargetColumnId.Should()
                        .Be(EmployeeColumn(vm, "MentorEmployeeId").Id);
                }
            );

        yield return Row(
                "relationship-mode-second-opposite-direction",
                "同じ 2 表の逆向きの 2 本目を作成モードで作れ、組の基準（1 本目）と逆向きの印が付く"
            )
            .Diagram(UserOrderDiagram)
            .Prepare("User から Order へ 1 本目を作る", vm => CreateOneToMany(vm))
            .Operate(
                UndoEntry.Screen,
                "StartAddOneToManyCommand → Order → User（逆向きの 2 本目）",
                vm =>
                {
                    vm.StartAddOneToManyCommand.Execute(null);
                    vm.OnEntityClicked(vm.Entities[1]);
                    vm.OnEntityClicked(vm.Entities[0]);
                }
            )
            .Commands(typeof(AddRelationshipCommand))
            .Check(
                UndoStage.Operated,
                "2 本目は Order から User へ向き、番号 1 で、基準の 1 本目と逆向き",
                vm =>
                {
                    vm.Relationships.Should().HaveCount(2);
                    vm.Relationships[1].Source.TableName.Should().Be("Order");
                    vm.Relationships[1].LaneIndex.Should().Be(1);
                    vm.Relationships[1].LaneReversed.Should().BeTrue();
                    vm.Relationships[0].LaneReversed.Should().BeFalse();
                }
            )
            .Check(
                UndoStage.Undone,
                "2 本目だけが消え、1 本目は本数 1 に戻る",
                vm =>
                {
                    vm.Relationships.Should().ContainSingle();
                    vm.Relationships[0].LaneCount.Should().Be(1);
                }
            );

        // ---------------- 列ペアの編集 ----------------

        yield return Row(
                "relationship-column-pair-edit-to-sibling-set-is-rejected",
                "同じ親子のほかのリレーションと同じ列ペアになる子列の選び直しは断り、行の選択を戻して相手の制約名を知らせる"
            )
            .Diagram(UserOrderDiagram)
            .Prepare(
                "User から Order へ 2 本作り（EntryUserId・UpdateUserId）、履歴を空にする",
                vm =>
                {
                    CreateOneToMany(vm);
                    CreateOneToMany(vm);
                    vm.UndoRedo.Clear();
                }
            )
            .Operate(
                UndoEntry.Screen,
                "2 本目の行の子列を EntryUserId へ選び直す",
                vm =>
                    vm.Relationships[1].ColumnPairRows[0].SelectedTargetColumn = ChildColumn(
                        vm,
                        "EntryUserId"
                    )
            )
            .NoHistory()
            .Check(
                UndoStage.Operated,
                "行の選択が UpdateUserId へ戻り、1 本目の制約名を名指しする",
                vm =>
                {
                    var row = vm.Relationships[1].ColumnPairRows.Should().ContainSingle().Subject;
                    row.SelectedTargetColumn.Should().BeSameAs(ChildColumn(vm, "UpdateUserId"));
                    vm.StatusMessage.Should()
                        .Be(
                            string.Format(
                                Strings.Status_RelationshipColumnPairsRejected,
                                vm.Relationships[0].ConstraintName
                            )
                        );
                }
            );

        yield return Row(
                "relationship-column-pair-edit-composite-other-order-is-rejected",
                "並びだけが違う同じ列ペアの集合になる複合外部キーの編集も断り、名前の無い相手は DDL が付ける既定名で名指しする"
            )
            .Diagram(() => OrderLineShipmentDiagram("OrderId", "LineNo", "AltOrderId"))
            .Prepare(
                "名前の無い (OrderId, LineNo) の兄弟と、(LineNo, AltOrderId) のリレーションを置く",
                vm =>
                {
                    LinkPairs(vm, ("OrderId", "OrderId"), ("LineNo", "LineNo"));
                    LinkPairs(vm, ("LineNo", "LineNo"), ("OrderId", "AltOrderId"));
                    vm.UndoRedo.Clear();
                }
            )
            .Operate(
                UndoEntry.Screen,
                "2 本目の 2 行目の子列を OrderId へ選び直す（集合が兄弟と同じになる）",
                vm =>
                    vm.Relationships[1].ColumnPairRows[1].SelectedTargetColumn = ChildColumn(
                        vm,
                        "OrderId"
                    )
            )
            .NoHistory()
            .Check(
                UndoStage.Operated,
                "行の選択が AltOrderId へ戻り、兄弟を既定名 FK_Shipment_OrderLine で名指しする",
                vm =>
                {
                    vm.Relationships[1]
                        .ColumnPairRows[1]
                        .SelectedTargetColumn.Should()
                        .BeSameAs(ChildColumn(vm, "AltOrderId"));
                    vm.StatusMessage.Should()
                        .Be(
                            string.Format(
                                Strings.Status_RelationshipColumnPairsRejected,
                                "FK_Shipment_OrderLine"
                            )
                        );
                }
            );

        yield return Row(
                "relationship-column-pair-slot-completing-sibling-set-is-rejected",
                "空スロットの両側を選んで兄弟と同じ列ペアの集合になるときは断り、空スロットは選択を外した空スロットのまま残す"
            )
            .Diagram(() => OrderLineShipmentDiagram("OrderId", "LineNo"))
            .Prepare(
                "(OrderId, LineNo) の兄弟と、(OrderId) だけのリレーションを置く",
                vm =>
                {
                    LinkPairs(vm, ("OrderId", "OrderId"), ("LineNo", "LineNo"));
                    LinkPairs(vm, ("OrderId", "OrderId"));
                    vm.UndoRedo.Clear();
                }
            )
            .Operate(
                UndoEntry.Screen,
                "2 本目に空スロットを出し、親列 LineNo・子列 LineNo を選ぶ",
                vm =>
                {
                    var relationship = vm.Relationships[1];
                    vm.AddRelationshipColumnPairSlotCommand.Execute(relationship);
                    var slot = relationship.ColumnPairRows[1];
                    slot.SelectedSourceColumn = vm.Entities[0]
                        .Columns.Single(column => column.Name == "LineNo");
                    slot.SelectedTargetColumn = ChildColumn(vm, "LineNo");
                }
            )
            .NoHistory()
            .Check(
                UndoStage.Operated,
                "列ペアは 1 組のまま、2 行目は選択の無い空スロットとして残る",
                vm =>
                {
                    var relationship = vm.Relationships[1];
                    relationship.ColumnPairs.Should().ContainSingle();
                    relationship.ColumnPairRows.Should().HaveCount(2);
                    relationship.ColumnPairRows[1].IsPendingSlot.Should().BeTrue();
                    relationship.ColumnPairRows[1].SelectedSourceColumn.Should().BeNull();
                    relationship.ColumnPairRows[1].SelectedTargetColumn.Should().BeNull();
                    vm.StatusMessage.Should().Contain("FK_Shipment_OrderLine");
                }
            );

        yield return Row(
                "relationship-column-pair-edit-to-subset-of-sibling-is-allowed",
                "兄弟の列ペアの集合の一部にしかならない編集は別の外部キーなので通す（集合の一致だけを断る）"
            )
            .Diagram(() => OrderLineShipmentDiagram("OrderId", "LineNo", "AltLineNo"))
            .Prepare(
                "(OrderId, LineNo) の兄弟と、(OrderId, AltLineNo) のリレーションを置く",
                vm =>
                {
                    LinkPairs(vm, ("OrderId", "OrderId"), ("LineNo", "LineNo"));
                    LinkPairs(vm, ("OrderId", "OrderId"), ("LineNo", "AltLineNo"));
                    vm.UndoRedo.Clear();
                }
            )
            .Operate(
                UndoEntry.Screen,
                "RemoveRelationshipColumnPairCommand（2 本目の 2 行目）＝(OrderId) だけにする",
                vm =>
                    vm.RemoveRelationshipColumnPairCommand.Execute(
                        vm.Relationships[1].ColumnPairRows[1]
                    )
            )
            .Commands(typeof(ChangeRelationshipColumnPairsCommand))
            .Check(
                UndoStage.Operated,
                "2 本目は (OrderId) の 1 組になる",
                vm => vm.Relationships[1].ColumnPairs.Should().ContainSingle()
            );

        yield return Row(
                "relationship-column-pair-remove-last-with-empty-sibling-is-allowed",
                "列ペアの無い兄弟がいても、最後の列ペアを外して列ペアの無いリレーションにする編集は通す"
            )
            .Diagram(UserOrderDiagram)
            .Prepare(
                "User から Order へ 3 本作り（3 本目は列ペアなし）、履歴を空にする",
                vm =>
                {
                    CreateOneToMany(vm);
                    CreateOneToMany(vm);
                    CreateOneToMany(vm);
                    vm.Relationships[2].ColumnPairs.Should().BeEmpty();
                    vm.UndoRedo.Clear();
                }
            )
            .Operate(
                UndoEntry.Screen,
                "RemoveRelationshipColumnPairCommand（2 本目の唯一の行）",
                vm =>
                    vm.RemoveRelationshipColumnPairCommand.Execute(
                        vm.Relationships[1].ColumnPairRows[0]
                    )
            )
            .Commands(typeof(ChangeRelationshipColumnPairsCommand))
            .Check(
                UndoStage.Operated,
                "2 本目も列ペアの無いリレーションになり、UpdateUserId の外部キーの印が外れる",
                vm =>
                {
                    vm.Relationships[1].ColumnPairs.Should().BeEmpty();
                    ChildColumn(vm, "UpdateUserId").IsForeignKey.Should().BeFalse();
                }
            );
    }

    /// <summary>主キー UserId の User と、User を指しうる列 EntryUserId・UpdateUserId を持つ Order</summary>
    private static MainViewModel UserOrderDiagram()
    {
        var vm = new MainViewModel(new StubDialogService());
        vm.DisableFileWatchingForTests();
        vm.Entities.Add(
            new EntityViewModel(
                new Entity
                {
                    TableName = "User",
                    Columns =
                    {
                        new Column
                        {
                            Name = "UserId",
                            DataType = "int",
                            IsPrimaryKey = true,
                        },
                    },
                }
            )
        );
        vm.Entities.Add(
            new EntityViewModel(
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
                        new Column { Name = "EntryUserId", DataType = "int" },
                        new Column { Name = "UpdateUserId", DataType = "int" },
                    },
                }
            )
        );
        vm.UndoRedo.Clear();

        return vm;
    }

    /// <summary>主キー EmployeeId と、自分自身を指しうる列 ManagerEmployeeId・MentorEmployeeId を持つ Employee</summary>
    private static MainViewModel EmployeeDiagram()
    {
        var vm = new MainViewModel(new StubDialogService());
        vm.DisableFileWatchingForTests();
        vm.Entities.Add(
            new EntityViewModel(
                new Entity
                {
                    TableName = "Employee",
                    Columns =
                    {
                        new Column
                        {
                            Name = "EmployeeId",
                            DataType = "int",
                            IsPrimaryKey = true,
                        },
                        new Column { Name = "ManagerEmployeeId", DataType = "int" },
                        new Column { Name = "MentorEmployeeId", DataType = "int" },
                    },
                }
            )
        );
        vm.UndoRedo.Clear();

        return vm;
    }

    /// <summary>リレーション作成モードで、先頭のテーブルからそれ自身へ自己参照のリレーションを作る</summary>
    private static void CreateSelfReference(MainViewModel vm, bool isOneToOne)
    {
        (isOneToOne ? vm.StartAddOneToOneCommand : vm.StartAddOneToManyCommand).Execute(null);
        vm.OnEntityClicked(vm.Entities[0]);
        vm.OnEntityClicked(vm.Entities[0]);
    }

    /// <summary>Employee の列を名前で引く</summary>
    private static ColumnViewModel EmployeeColumn(MainViewModel vm, string name) =>
        vm.Entities[0].Columns.Single(column => column.Name == name);

    /// <summary>先頭のテーブルから 2 番目のテーブルへ、名前の無い 1 対多のリレーションを列ペア（親列名, 子列名）つきで置く</summary>
    private static void LinkPairs(MainViewModel vm, params (string Parent, string Child)[] pairs)
    {
        var parent = vm.Entities[0];
        var child = vm.Entities[1];
        var model = new Relationship
        {
            SourceEntityId = parent.Id,
            TargetEntityId = child.Id,
            Type = RelationshipType.OneToMany,
            ColumnPairs = pairs
                .Select(pair => new RelationshipColumnPair(
                    parent.Columns.Single(column => column.Name == pair.Parent).Id,
                    child.Columns.Single(column => column.Name == pair.Child).Id
                ))
                .ToList(),
        };
        vm.Relationships.Add(new RelationshipViewModel(model, parent, child));
    }
}
