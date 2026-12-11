using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AwesomeAssertions;
using QuickER.CodeGen.UI;
using QuickER.Model;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.CodeGen.UI;

/// <summary>
/// 実体化した Window 上でクエリのエンティティを変更しても、例外にならず選択が維持されることを検証する
/// </summary>
/// <remarks>
/// エンティティ変更は EntityName の変更としてライブグループへ伝わり、項目が別グループへ再配置される。
/// このとき ListBox の選択が解除されて SelectedQuery が null になり「編集中のフォームが消える」不具合が
/// あった（コードビハインドの選択復元で修正）。ライブグループと選択の相互作用は VM テスト・論理ツリーでは
/// 実体化されないため、Window を Show（画面外・非アクティブ）して検証する。
/// 同じ実体化した Window で、パラメータ行の印のコンボボックスが VM の印と両方向に結ばれていることも確かめる
/// （XAML の束縛は VM テストでは守れない）。
/// パラメータの参照元列の ComboBox が、ほかの表の列を選べ、表を切り替えても借りた列の選択を保つことも確かめる。
/// </remarks>
public class QueryDefinitionDialogEntityChangeViewTests
{
    [Fact(DisplayName = "エンティティ変更（ライブグループ再配置）でも例外にならず選択が維持される")]
    public void ChangingEntity_WithRealizedWindow_KeepsSelection()
    {
        WpfApplicationTestSupport.RunSta(() =>
        {
            var order = new Entity { TableName = "Order" };
            var customerCol = new Column
            {
                Name = "CustomerId",
                DataType = "int",
                IsPrimaryKey = true,
                IsNullable = false,
            };
            var amountCol = new Column { Name = "Amount", DataType = "decimal(12,2)" };
            order.Columns.Add(customerCol);
            order.Columns.Add(amountCol);

            var product = new Entity { TableName = "Product" };
            product.Columns.Add(
                new Column
                {
                    Name = "ProductId",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                }
            );

            var diagram = new ErDiagram
            {
                Entities = { order, product },
                Queries =
                {
                    new QueryDefinition
                    {
                        EntityId = order.Id,
                        Name = "GetByCustomer",
                        Condition = "CustomerId = @customerId",
                        Parameters =
                        {
                            new QueryParameter
                            {
                                Name = "customerId",
                                Type = "int32",
                                OmitWhen = QueryParameterOmission.WhenNull,
                            },
                            new QueryParameter
                            {
                                Name = "typedCustomer",
                                SourceColumnId = customerCol.Id,
                            },
                        },
                        OrderBy =
                        {
                            new QueryOrdering { ColumnId = amountCol.Id, Descending = true },
                        },
                        HasPaging = true,
                    },
                },
            };

            var viewModel = new QueryDefinitionDialogViewModel(diagram);
            // 画面外・非アクティブで Show する（ライブグループと選択の実配線を実体化するため）。
            // BAML ロードは並列テストと競合しないよう直列化する
            var dialog = WpfApplicationTestSupport.LoadXamlComponent(() =>
                new QueryDefinitionDialog(viewModel)
                {
                    WindowStartupLocation = System.Windows.WindowStartupLocation.Manual,
                    Left = -4000,
                    Top = -4000,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                }
            );

            try
            {
                dialog.Show();
                DoEvents();

                var query = viewModel.SelectedQuery!;
                query.Should().NotBeNull();

                // パラメータ行の印の選択は、実 UI のコンボボックスと VM の印の両方向に結ばれている
                var parameter = query.Parameters[0];
                var omission = RowComboBox(dialog, parameter, "QueryField_ParamOmitWhen");
                omission.SelectedValue.Should().Be(QueryParameterOmission.WhenNull);
                omission.SelectedIndex = 2;
                parameter.OmitWhen.Should().Be(QueryParameterOmission.WhenNullOrEmpty);
                parameter.OmitWhen = QueryParameterOmission.Never;
                DoEvents();
                omission.SelectedValue.Should().Be(QueryParameterOmission.Never);

                // パラメータの参照元列は実 UI でほかの表の列を選べ、表を切り替えても実 UI の選択が借りた列のまま残る
                // （選択肢を作り直すと ComboBox が null を書き戻して参照が消える）
                var productIdColumn = product.Columns.Single();
                var source = RowComboBox(dialog, parameter, "QueryField_ParamSourceColumn");
                source.SelectedValue = productIdColumn.Id;
                parameter.SourceColumnId.Should().Be(productIdColumn.Id);
                var typedCustomer = query.Parameters[1];
                var typedSource = RowComboBox(
                    dialog,
                    typedCustomer,
                    "QueryField_ParamSourceColumn"
                );
                typedSource.SelectedValue.Should().Be(customerCol.Id);

                // 実 UI（ライブグループ・バインディング実体化済み）の上でエンティティを変更する
                query.EntityId = product.Id;
                DoEvents();

                // 再配置後も選択が維持され、編集フォームの対象が失われない
                viewModel
                    .SelectedQuery.Should()
                    .BeSameAs(query, "再配置による選択解除は復元される");

                // 列参照の掃除と選択肢の入れ替えも実 UI 上で機能する
                query.AvailableColumns.Select(c => c.Name).Should().Equal("ProductId");
                query.OrderBy.Should().BeEmpty();
                query.IsConditionValid.Should().BeFalse("旧エンティティの列参照は診断で表面化する");

                parameter.SourceColumnId.Should().Be(productIdColumn.Id);
                source.SelectedValue.Should().Be(productIdColumn.Id);
                ((ParameterColumnChoice)source.SelectedItem).Name.Should().Be("ProductId");
                typedCustomer.SourceColumnId.Should().Be(customerCol.Id);
                typedSource.SelectedValue.Should().Be(customerCol.Id);
                ((ParameterColumnChoice)typedSource.SelectedItem)
                    .Name.Should()
                    .Be("Order.CustomerId");
            }
            finally
            {
                dialog.Close();
                DoEvents();
            }
        });
    }

    /// <summary>パラメータ行の、AutomationId で名指しした ComboBox を引く</summary>
    private static ComboBox RowComboBox(
        DependencyObject root,
        QueryParameterViewModel parameter,
        string automationId
    ) =>
        VisualDescendants<ComboBox>(root)
            .Should()
            .ContainSingle(c =>
                ReferenceEquals(c.DataContext, parameter)
                && System.Windows.Automation.AutomationProperties.GetAutomationId(c) == automationId
            )
            .Subject;

    /// <summary>視覚ツリーの子孫から指定の型の要素を深さ優先で集める</summary>
    private static IEnumerable<T> VisualDescendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);

            if (child is T match)
            {
                yield return match;
            }

            foreach (var descendant in VisualDescendants<T>(child))
            {
                yield return descendant;
            }
        }
    }

    /// <summary>ディスパッチャキューを Background 優先度まで排出する（ライブグループ再配置・選択復元の反映）</summary>
    private static void DoEvents()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(
            DispatcherPriority.Background,
            () => frame.Continue = false
        );
        Dispatcher.PushFrame(frame);
    }
}
