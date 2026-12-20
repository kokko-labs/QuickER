using AwesomeAssertions;
using QuickER.Model;
using QuickER.UndoRedo;
using QuickER.ViewModels;

namespace QuickER.Tests.Gui.UndoRedo;

internal static partial class UndoOperationRows
{
    /// <summary>
    /// 内蔵チャットのツール set_relationship_property の入口：1 回の呼び出しが、変える面の数に依らず 1 履歴になり、Undo 1 回で全部が戻る
    /// </summary>
    /// <remarks>
    /// <para>
    /// 当て方は <c>MainViewModel.ApplyRelationshipRedefinition</c>。変える面が 1 つなら画面の編集と同じ履歴
    /// （種別＝変更追跡の種別の切り替えの <see cref="SnapshotChangeCommand"/>・列ペア＝<see cref="ChangeRelationshipColumnPairsCommand"/>・
    /// ほか＝<see cref="PropertyChangeCommand"/>）、2 つ以上なら <see cref="SnapshotChangeCommand"/> 1 つ。
    /// </para>
    /// <para>
    /// 図は <see cref="ToolDiagram"/>（Parent.Id → Child.ParentId の FK_Child_Parent）。
    /// </para>
    /// </remarks>
    private static IEnumerable<UndoRow> ToolSetRelationshipRows()
    {
        yield return Row(
                "tool-set-relationship-property-type-only-pushes-grouped-type-change",
                "ツール set_relationship_property の種別だけの変更は画面の種別の切り替えと同じ SnapshotChangeCommand を 1 件積み、Undo で戻る"
            )
            .Diagram(ToolDiagram)
            .Operate(
                UndoEntry.Tool,
                "set_relationship_property（FK_Child_Parent を OneToOne へ）",
                vm =>
                    CallTool(
                        vm,
                        "set_relationship_property",
                        ChildParentArgs(("relationship_type", "OneToOne"))
                    )
            )
            .Commands(typeof(SnapshotChangeCommand))
            .Check(
                UndoStage.Operated,
                "種別が変わる",
                vm => vm.Relationships.Single().Type.Should().Be(RelationshipType.OneToOne)
            )
            .Check(
                UndoStage.Undone,
                "種別が戻る",
                vm => vm.Relationships.Single().Type.Should().Be(RelationshipType.OneToMany)
            );

        yield return Row(
                "tool-set-relationship-property-column-pairs-only-pushes-column-pairs-command",
                "ツール set_relationship_property の列ペアだけの変更は画面の行の選択と同じ ChangeRelationshipColumnPairsCommand を 1 件積み、Undo で列ペアと印が戻る"
            )
            .Diagram(ToolDiagram)
            .Operate(
                UndoEntry.Tool,
                "set_relationship_property（FK_Child_Parent の子列を AltParentId へ）",
                vm =>
                    CallTool(
                        vm,
                        "set_relationship_property",
                        ChildParentArgs(
                            ("source_columns", new[] { "Id" }),
                            ("target_columns", new[] { "AltParentId" })
                        )
                    )
            )
            .Commands(typeof(ChangeRelationshipColumnPairsCommand))
            .Check(
                UndoStage.Operated,
                "子列が AltParentId へ移り、印も移る",
                vm =>
                {
                    ChildColumnNames(vm).Should().Equal("AltParentId");
                    ColumnNamed(vm, "Child", "AltParentId").IsForeignKey.Should().BeTrue();
                    ColumnNamed(vm, "Child", "ParentId").IsForeignKey.Should().BeFalse();
                }
            )
            .Check(
                UndoStage.Undone,
                "子列と印が戻る",
                vm =>
                {
                    ChildColumnNames(vm).Should().Equal("ParentId");
                    ColumnNamed(vm, "Child", "ParentId").IsForeignKey.Should().BeTrue();
                    ColumnNamed(vm, "Child", "AltParentId").IsForeignKey.Should().BeFalse();
                }
            );

        foreach (
            var (shape, property, value) in new (string Shape, string Property, object Value)[]
            {
                ("on-delete", "on_delete", "CASCADE"),
                ("on-update", "on_update", "SET NULL"),
                ("logical", "is_logical", true),
                ("graph-save", "exclude_from_graph_save", true),
                ("constraint-name", "new_constraint_name", "FK_Child_Owner"),
            }
        )
        {
            yield return Row(
                    $"tool-set-relationship-property-{shape}-only-pushes-one-property-change",
                    $"ツール set_relationship_property の {property} だけの変更は追跡の PropertyChangeCommand を 1 件積み、Undo で戻る"
                )
                .Diagram(ToolDiagram)
                .Operate(
                    UndoEntry.Tool,
                    $"set_relationship_property（FK_Child_Parent の {property}）",
                    vm =>
                        CallTool(
                            vm,
                            "set_relationship_property",
                            ChildParentArgs((property, value))
                        )
                )
                .Commands(typeof(PropertyChangeCommand))
                .Check(
                    UndoStage.Undone,
                    "全部の面が元の値へ戻る",
                    vm => RelationshipFaces(vm).Should().Be(OriginalFaces)
                );
        }

        // 2 つ以上の面を変える呼び出しは SnapshotChangeCommand 1 つ。子列になる列に手で付けた外部キーの印は Undo で戻る
        yield return Row(
                "tool-set-relationship-property-several-properties-push-one-snapshot",
                "ツール set_relationship_property が種別・列ペア・参照アクション・印・制約名をまとめて変えるなら SnapshotChangeCommand を 1 件積み、Undo 1 回で全部と手で付けた外部キーの印が戻る"
            )
            .Diagram(ToolDiagram)
            .Prepare(
                "Child.AltParentId に手で外部キーの印を付ける（履歴に積まずに）",
                vm =>
                {
                    vm.ChangeTrackerForTests.RunWithoutTracking(() =>
                        ColumnNamed(vm, "Child", "AltParentId").IsForeignKey = true
                    );
                    vm.UndoRedo.Clear();
                }
            )
            .Operate(
                UndoEntry.Tool,
                "set_relationship_property（OneToOne・子列 AltParentId・CASCADE・論理・グラフ保存の外・FK_Child_Owner）",
                vm =>
                    CallTool(
                        vm,
                        "set_relationship_property",
                        ChildParentArgs(
                            ("relationship_type", "OneToOne"),
                            ("source_columns", new[] { "Id" }),
                            ("target_columns", new[] { "AltParentId" }),
                            ("on_delete", "CASCADE"),
                            ("on_update", "SET DEFAULT"),
                            ("is_logical", true),
                            ("exclude_from_graph_save", true),
                            ("new_constraint_name", "FK_Child_Owner")
                        )
                    )
            )
            .Commands(typeof(SnapshotChangeCommand))
            .Check(
                UndoStage.Operated,
                "全部の面が変わり、子列でなくなった ParentId の印が外れる",
                vm =>
                {
                    RelationshipFaces(vm)
                        .Should()
                        .Be("OneToOne|AltParentId|FK_Child_Owner|Cascade|SetDefault|True|True");
                    ColumnNamed(vm, "Child", "ParentId").IsForeignKey.Should().BeFalse();
                }
            )
            .Check(
                UndoStage.Undone,
                "全部の面と、手で付けた AltParentId の印が戻る",
                vm =>
                {
                    RelationshipFaces(vm).Should().Be(OriginalFaces);
                    ColumnNamed(vm, "Child", "AltParentId").IsForeignKey.Should().BeTrue();
                    ColumnNamed(vm, "Child", "ParentId").IsForeignKey.Should().BeTrue();
                }
            )
            .Check(
                UndoStage.Redone,
                "Redo で全部の面が変わった状態へ戻る",
                vm =>
                    RelationshipFaces(vm)
                        .Should()
                        .Be("OneToOne|AltParentId|FK_Child_Owner|Cascade|SetDefault|True|True")
            );

        // 多対多への切り替えは列ペアと参照アクションを連動で外す（面に数えないので、ほかを変えなければ種別の 1 履歴）
        yield return Row(
                "tool-set-relationship-property-to-many-to-many-pushes-grouped-type-change",
                "ツール set_relationship_property で多対多へ変えると、列ペアと参照アクションの連動ごと種別の SnapshotChangeCommand 1 件になり、Undo で全部が戻る"
            )
            .Diagram(ToolDiagram)
            .Prepare(
                "FK_Child_Parent の ON DELETE を CASCADE にする（履歴に積まずに）",
                vm =>
                {
                    vm.ChangeTrackerForTests.RunWithoutTracking(() =>
                        vm.Relationships.Single().OnDelete = ForeignKeyReferentialAction.Cascade
                    );
                    vm.UndoRedo.Clear();
                }
            )
            .Operate(
                UndoEntry.Tool,
                "set_relationship_property（FK_Child_Parent を ManyToMany へ）",
                vm =>
                    CallTool(
                        vm,
                        "set_relationship_property",
                        ChildParentArgs(("relationship_type", "ManyToMany"))
                    )
            )
            .Commands(typeof(SnapshotChangeCommand))
            .Check(
                UndoStage.Operated,
                "列ペアが空・参照アクションが NO ACTION になる",
                vm =>
                    RelationshipFaces(vm)
                        .Should()
                        .Be("ManyToMany||FK_Child_Parent|NoAction|NoAction|False|False")
            )
            .Check(
                UndoStage.Undone,
                "列ペアと ON DELETE が戻る",
                vm =>
                    RelationshipFaces(vm)
                        .Should()
                        .Be("OneToMany|ParentId|FK_Child_Parent|Cascade|NoAction|False|False")
            );

        // 何も変えない呼び出しは履歴を積まない
        yield return Row(
                "tool-set-relationship-property-same-values-pushes-no-history",
                "ツール set_relationship_property で今と同じ値だけを指定すると履歴を積まない"
            )
            .Diagram(ToolDiagram)
            .Operate(
                UndoEntry.Tool,
                "set_relationship_property（FK_Child_Parent に今と同じ値）",
                vm =>
                    CallTool(
                        vm,
                        "set_relationship_property",
                        ChildParentArgs(
                            ("relationship_type", "OneToMany"),
                            ("on_delete", "NO ACTION"),
                            ("is_logical", false),
                            ("new_constraint_name", "FK_Child_Parent")
                        )
                    )
            )
            .NoHistory();
    }

    /// <summary>元の図の FK_Child_Parent の面（<see cref="RelationshipFaces"/> の形）</summary>
    private const string OriginalFaces =
        "OneToMany|ParentId|FK_Child_Parent|NoAction|NoAction|False|False";

    /// <summary>FK_Child_Parent（Parent → Child）の set_relationship_property の引数</summary>
    private static Dictionary<string, object> ChildParentArgs(
        params (string Name, object Value)[] properties
    )
    {
        var args = new Dictionary<string, object>
        {
            ["source_table"] = "Parent",
            ["target_table"] = "Child",
        };

        foreach (var (name, value) in properties)
        {
            args[name] = value;
        }

        return args;
    }

    /// <summary>唯一のリレーションの子列の名前（列ペアの宣言順）</summary>
    private static List<string> ChildColumnNames(MainViewModel vm)
    {
        var relationship = vm.Relationships.Single();

        return relationship
            .SnapshotColumnPairs()
            .Select(pair =>
                relationship.Target.Columns.Single(column => column.Id == pair.TargetColumnId).Name
            )
            .ToList();
    }

    /// <summary>唯一のリレーションの面（種別|子列|制約名|ON DELETE|ON UPDATE|論理|グラフ保存の外）</summary>
    private static string RelationshipFaces(MainViewModel vm)
    {
        var relationship = vm.Relationships.Single();

        return string.Join(
            "|",
            relationship.Type,
            string.Join(",", ChildColumnNames(vm)),
            relationship.ConstraintName,
            relationship.OnDelete,
            relationship.OnUpdate,
            relationship.IsLogical,
            relationship.ExcludeFromGraphSave
        );
    }
}
