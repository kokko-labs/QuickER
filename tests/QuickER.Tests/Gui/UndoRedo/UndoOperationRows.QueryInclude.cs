using AwesomeAssertions;
using QuickER.Model;
using QuickER.Resources;
using QuickER.UndoRedo;
using QuickER.ViewModels;

namespace QuickER.Tests.Gui.UndoRedo;

internal static partial class UndoOperationRows
{
    /// <summary>Customer の Id（<see cref="IncludeDiagram"/>）</summary>
    private static readonly Guid IncludeCustomerId = new("0f1c6a52-8d3e-4b71-a9c2-5e7d3b14f801");

    /// <summary>Order の Id（<see cref="IncludeDiagram"/>）</summary>
    private static readonly Guid IncludeOrderId = new("0f1c6a52-8d3e-4b71-a9c2-5e7d3b14f802");

    /// <summary>Customer → Order のリレーションの Id（<see cref="IncludeDiagram"/>）</summary>
    private static readonly Guid IncludeRelationshipId = new(
        "0f1c6a52-8d3e-4b71-a9c2-5e7d3b14f803"
    );

    /// <summary>Include を持つクエリ 2 本が、どちらも使える図での名指し（クエリの並び順）</summary>
    private const string BothIncludes = "Order.ByCustomer (Customer), Customer.WithOrders (Order)";

    /// <summary>
    /// 図の編集で使えなくなった名前付きクエリの Include を、履歴の世代が進むたびにステータスバーで名指しする
    /// （クエリは書き換えず、削除の Undo では知らせず、追加の Undo では知らせる。図の丸ごとの置き換えでは知らせない）
    /// </summary>
    private static IEnumerable<UndoRow> QueryIncludeBreakRows()
    {
        yield return Row(
                "query-include-relationship-remove-warns-and-undo-does-not",
                "Include が辿るリレーションを消すと、両端のクエリの Include を名指しし、Undo で使えるように戻っても知らせない"
            )
            .Diagram(() => IncludeDiagram(withRelationship: true))
            .Prepare(
                "リレーションを選ぶ",
                vm => vm.OnRelationshipClicked(vm.Relationships.Single())
            )
            .Operate(
                UndoEntry.Screen,
                "RemoveSelectedRelationshipCommand",
                vm => vm.RemoveSelectedRelationshipCommand.Execute(null)
            )
            .Commands(typeof(RemoveRelationshipCommand))
            .Check(
                UndoStage.Operated,
                "ステータスが 2 本のクエリの Include を名指しし、クエリの Include は残る",
                vm =>
                {
                    vm.StatusMessage.Should().Be(IncludeMessage(BothIncludes));
                    vm.Queries.Should().OnlyContain(query => query.Includes.Count == 1);
                    Remember(vm, "status", vm.StatusMessage);
                    Remember(vm, "status-generation", vm.StatusGenerationForTests);
                }
            )
            .Check(
                UndoStage.Undone,
                "Undo で Include が使えるように戻っても、新しく知らせない",
                vm => vm.StatusGenerationForTests.Should().Be(Recall<int>(vm, "status-generation"))
            )
            .Check(
                UndoStage.Redone,
                "Redo でもう一度使えなくなると、また名指しする",
                vm =>
                {
                    vm.StatusMessage.Should().Be(IncludeMessage(BothIncludes));
                    vm.StatusGenerationForTests.Should()
                        .BeGreaterThan(Recall<int>(vm, "status-generation"));
                }
            );

        yield return Row(
                "query-include-relationship-add-undo-warns",
                "Include が先に指していたリレーションを足すと知らせず、その追加を Undo して使えなくなると名指しする"
            )
            .Diagram(() => IncludeDiagram(withRelationship: false))
            .Operate(
                UndoEntry.Screen,
                "UndoRedo.Execute(AddRelationshipCommand(Customer → Order・Include が指す Id))",
                vm =>
                    vm.UndoRedo.Execute(
                        new AddRelationshipCommand(
                            vm,
                            new RelationshipViewModel(
                                IncludeRelationship(),
                                TableNamed(vm, "Customer"),
                                TableNamed(vm, "Order")
                            )
                        )
                    )
            )
            .Commands(typeof(AddRelationshipCommand))
            .Check(
                UndoStage.Operated,
                "使えるようになっただけでは知らせない",
                vm => vm.StatusMessage.Should().NotContainAny("ByCustomer", "WithOrders")
            )
            .Check(
                UndoStage.Undone,
                "Undo でリレーションが外れると、2 本のクエリの Include を名指しする",
                vm => vm.StatusMessage.Should().Be(IncludeMessage(BothIncludes))
            );

        yield return Row(
                "query-include-column-remove-joins-column-message",
                "列ペアの列を消すと、列の削除のクエリの参照の文の後ろに、使えなくなった Include を 1 つの文で続け、Undo では知らせない"
            )
            .Diagram(() => IncludeDiagram(withRelationship: true))
            .Prepare("Order を選ぶ", vm => vm.SelectedEntity = TableNamed(vm, "Order"))
            .Operate(
                UndoEntry.Screen,
                "RemoveColumnCommand（Order.CustomerId。ByCustomer の条件が参照し、列ペアの子の列）",
                vm => vm.RemoveColumnCommand.Execute(SelectedColumnNamed(vm, "CustomerId"))
            )
            .Commands(typeof(RemoveColumnCommand))
            .Check(
                UndoStage.Operated,
                "列の削除の文と Include の文が 1 つの通知になる",
                vm =>
                {
                    vm.StatusMessage.Should()
                        .Be(
                            string.Format(
                                Strings.Status_RemovedColumnStillReferencedByQueries,
                                "CustomerId",
                                "ByCustomer"
                            )
                                + " "
                                + IncludeMessage(BothIncludes)
                        );
                    Remember(vm, "status-generation", vm.StatusGenerationForTests);
                }
            )
            .Check(
                UndoStage.Undone,
                "Undo で列ペアが戻っても、新しく知らせない",
                vm => vm.StatusGenerationForTests.Should().Be(Recall<int>(vm, "status-generation"))
            );

        yield return Row(
                "query-include-primary-key-composite-warns-only-reaching-include",
                "辿った先の表の主キーを 2 列にすると、その表へ辿る Include だけを名指しする"
            )
            .Diagram(() => IncludeDiagram(withRelationship: true))
            .Operate(
                UndoEntry.Tracker,
                "Customer.ReferrerCode.IsPrimaryKey = true",
                vm => ColumnNamedIn(TableNamed(vm, "Customer"), "ReferrerCode").IsPrimaryKey = true
            )
            .Commands(typeof(SnapshotChangeCommand))
            .Check(
                UndoStage.Operated,
                "Customer へ辿る Order.ByCustomer だけを名指しする",
                vm => vm.StatusMessage.Should().Be(IncludeMessage("Order.ByCustomer (Customer)"))
            );

        yield return Row(
                "query-include-type-many-to-many-warns",
                "リレーションの種別を多対多へ変えると、ナビゲーションを作らなくなった Include を名指しする"
            )
            .Diagram(() => IncludeDiagram(withRelationship: true))
            .Operate(
                UndoEntry.Tracker,
                "Type = ManyToMany",
                vm => vm.Relationships[0].Type = RelationshipType.ManyToMany
            )
            .Commands(typeof(SnapshotChangeCommand))
            .Check(
                UndoStage.Operated,
                "2 本のクエリの Include を名指しする",
                vm => vm.StatusMessage.Should().Be(IncludeMessage(BothIncludes))
            );

        yield return Row(
                "query-include-table-remove-skips-queries-removed-with-table",
                "表を消すと、ほかの表のクエリの Include を名指しし、表と一緒に消えるクエリは名指ししない"
            )
            .Diagram(() => IncludeDiagram(withRelationship: true))
            .Prepare("Customer を選ぶ", vm => vm.SelectedEntity = TableNamed(vm, "Customer"))
            .Operate(
                UndoEntry.Screen,
                "RemoveSelectedEntityCommand（Customer。Customer のクエリ WithOrders は表と一緒に取り除かれる）",
                vm => vm.RemoveSelectedEntityCommand.Execute(null)
            )
            .Commands(typeof(RemoveEntityCommand))
            .Check(
                UndoStage.Operated,
                "Order.ByCustomer だけを名指しする",
                vm => vm.StatusMessage.Should().Be(IncludeMessage("Order.ByCustomer (Customer)"))
            );

        yield return Row(
                "query-include-tool-remove-relationship-warns-on-status-bar-too",
                "内蔵チャットのツールでリレーションを消しても、名前の上限と同じく、ツールの応答に加えてステータスバーでも名指しする"
            )
            .Diagram(() => IncludeDiagram(withRelationship: true))
            .Operate(
                UndoEntry.Tool,
                "remove_relationship（Customer → Order）",
                vm =>
                    CallTool(
                        vm,
                        "remove_relationship",
                        new { source_table = "Customer", target_table = "Order" }
                    )
            )
            .Commands(typeof(RemoveRelationshipCommand))
            .Check(
                UndoStage.Operated,
                "2 本のクエリの Include を名指しする",
                vm => vm.StatusMessage.Should().Be(IncludeMessage(BothIncludes))
            );

        yield return Row(
                "query-include-diagram-replace-does-not-warn-and-rebases",
                "使えた Include が使えない図へ丸ごと置き換えても知らせず、置き換えの後の最初の操作でも前の図の Include を名指ししない"
            )
            .Diagram(() => IncludeDiagram(withRelationship: true))
            .Prepare(
                "同じクエリの Id のまま、リレーションの無い図へ丸ごと置き換え、ステータスに Include の名指しが無いことを確かめる",
                vm =>
                {
                    vm.ReplaceDiagramFromModule(IncludeModel(withRelationship: false));
                    vm.StatusMessage.Should().NotContainAny("ByCustomer", "WithOrders");
                }
            )
            .Operate(UndoEntry.Screen, "AddEntityCommand", vm => vm.AddEntityCommand.Execute(null))
            .Commands(typeof(AddEntityCommand))
            .Check(
                UndoStage.Operated,
                "置き換えの後の最初の操作でも、前の図で使えた Include を名指ししない",
                vm => vm.StatusMessage.Should().NotContainAny("ByCustomer", "WithOrders")
            );

        yield return Row(
                "query-include-diagram-replace-failure-rebases-on-remaining-diagram",
                "丸ごとの置き換えが途中で例外になっても、残った図で使える Include を控え直し、その後の編集で切れた Include を名指しする"
            )
            .Diagram(() => IncludeDiagram(withRelationship: true))
            .Prepare(
                "Include が辿るリレーションを足した後で例外になる図（2 本目のリレーションの列ペアが null）へ置き換え、残った図のリレーションを選ぶ",
                vm =>
                {
                    var broken = IncludeModel(withRelationship: true);
                    broken.Relationships.Add(
                        new Relationship
                        {
                            Id = new("0f1c6a52-8d3e-4b71-a9c2-5e7d3b14f804"),
                            SourceEntityId = IncludeCustomerId,
                            TargetEntityId = IncludeOrderId,
                            Type = RelationshipType.OneToMany,
                            ColumnPairs = null!,
                        }
                    );
                    var replace = () => vm.ReplaceDiagramFromModule(broken);
                    replace.Should().Throw<ArgumentNullException>();
                    vm.Relationships.Should().ContainSingle();
                    vm.OnRelationshipClicked(vm.Relationships.Single());
                }
            )
            .Operate(
                UndoEntry.Screen,
                "RemoveSelectedRelationshipCommand",
                vm => vm.RemoveSelectedRelationshipCommand.Execute(null)
            )
            .Commands(typeof(RemoveRelationshipCommand))
            .Check(
                UndoStage.Operated,
                "失敗した置き換えの後の編集でも、2 本のクエリの Include を名指しする",
                vm => vm.StatusMessage.Should().Be(IncludeMessage(BothIncludes))
            );
    }

    /// <summary>使えなくなった Include の通知の文</summary>
    private static string IncludeMessage(string items) =>
        string.Format(Strings.Status_QueryIncludesNoLongerUsable, items);

    /// <summary>
    /// Customer（CustomerId PK・ReferrerCode）→ Order（OrderId PK・CustomerId）の 1 対多（<see cref="IncludeRelationshipId"/>）と、
    /// それを辿るクエリ Order.ByCustomer（親参照・条件が CustomerId を参照）と Customer.WithOrders（子の一覧）の図を、
    /// 開く・取込と同じ丸ごとの置き換えで読み込む
    /// </summary>
    /// <param name="withRelationship">リレーションを図に置くか（偽ならクエリの Include は図に無いリレーションを指す）</param>
    private static MainViewModel IncludeDiagram(bool withRelationship)
    {
        var vm = new MainViewModel();
        vm.ReplaceDiagramFromModule(IncludeModel(withRelationship));
        return vm;
    }

    /// <summary><see cref="IncludeDiagram"/> の意味モデル（表・列・リレーション・クエリの Id は呼ぶたびに同じ）</summary>
    private static ErDiagram IncludeModel(bool withRelationship) =>
        new()
        {
            Entities =
            {
                new Entity
                {
                    Id = IncludeCustomerId,
                    TableName = "Customer",
                    Columns =
                    {
                        new Column
                        {
                            Id = new("0f1c6a52-8d3e-4b71-a9c2-5e7d3b14f811"),
                            Name = "CustomerId",
                            DataType = "int",
                            IsPrimaryKey = true,
                        },
                        new Column
                        {
                            Id = new("0f1c6a52-8d3e-4b71-a9c2-5e7d3b14f812"),
                            Name = "ReferrerCode",
                            DataType = "int",
                        },
                    },
                },
                new Entity
                {
                    Id = IncludeOrderId,
                    TableName = "Order",
                    Columns =
                    {
                        new Column
                        {
                            Id = new("0f1c6a52-8d3e-4b71-a9c2-5e7d3b14f821"),
                            Name = "OrderId",
                            DataType = "int",
                            IsPrimaryKey = true,
                        },
                        new Column
                        {
                            Id = new("0f1c6a52-8d3e-4b71-a9c2-5e7d3b14f822"),
                            Name = "CustomerId",
                            DataType = "int",
                        },
                    },
                },
            },
            Relationships = withRelationship ? [IncludeRelationship()] : [],
            Queries =
            {
                new QueryDefinition
                {
                    Id = new("0f1c6a52-8d3e-4b71-a9c2-5e7d3b14f831"),
                    EntityId = IncludeOrderId,
                    Name = "ByCustomer",
                    Condition = "CustomerId = 1",
                    Includes =
                    {
                        new QueryInclude
                        {
                            RelationshipId = IncludeRelationshipId,
                            End = QueryIncludeEnd.Parent,
                        },
                    },
                },
                new QueryDefinition
                {
                    Id = new("0f1c6a52-8d3e-4b71-a9c2-5e7d3b14f832"),
                    EntityId = IncludeCustomerId,
                    Name = "WithOrders",
                    Includes =
                    {
                        new QueryInclude
                        {
                            RelationshipId = IncludeRelationshipId,
                            End = QueryIncludeEnd.Child,
                        },
                    },
                },
            },
        };

    /// <summary>Customer.CustomerId → Order.CustomerId の 1 対多（Id は <see cref="IncludeRelationshipId"/>）</summary>
    private static Relationship IncludeRelationship() =>
        new()
        {
            Id = IncludeRelationshipId,
            SourceEntityId = IncludeCustomerId,
            TargetEntityId = IncludeOrderId,
            Type = RelationshipType.OneToMany,
            ColumnPairs =
            {
                new RelationshipColumnPair
                {
                    SourceColumnId = new("0f1c6a52-8d3e-4b71-a9c2-5e7d3b14f811"),
                    TargetColumnId = new("0f1c6a52-8d3e-4b71-a9c2-5e7d3b14f822"),
                },
            },
        };
}
