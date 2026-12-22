using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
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

    /// <summary>行 Id（<see cref="QueryDialogOperationRows"/>）</summary>
    public static TheoryData<string> OperationRowIds => QueryDialogOperationRows.RowIds;

    /// <summary>
    /// 操作の列の行ごとに、実体化した Window の ListBox が、表ごとのグループを表の名前の順に出し、見出しが表の名前で、
    /// 同じ表の中は一覧の並びで、操作の後も ListBox の選択が VM の選択と同じで、上へ・下へのボタンの押せるかが VM と同じであることを検証する
    /// </summary>
    /// <remarks>
    /// <para>
    /// 一覧の並べ方（グループの鍵・<see cref="QueryDefinitionDialogViewModel.QueryListOrder"/> の当て方・ライブのグループ）は
    /// コードビハインドが組むので、VM の行（<c>QueryDefinitionDialogViewModelTests.Operations_KeepListOrderAndResult</c>）では守れない。
    /// 視覚ツリーを上から歩いて、グループの見出しの TextBlock と ListBoxItem を出た順に読む。
    /// </para>
    /// <para>
    /// グループの鍵を表の名前へ戻すと行 <c>open-groups-in-table-name-order</c>（同じ名前の 2 つの Beta が 1 つのグループになる）が、
    /// 並べ方を外すと開いた直後の並びが、ライブのグループを外すと行 <c>entity-change-joins-group-at-list-position</c> が赤になる。
    /// OK の操作は当てない（モードレスで開くので閉じられない）。
    /// </para>
    /// <para>
    /// 上へ・下へで動かす操作の間は、VM の選択が一度も null にならない（コードビハインドの選択の復元に頼らずに選択が残る）ことも見る。
    /// 入れ替えを「消して足す」形にすると、ListBox が選択を外して復元が働き、赤になる。
    /// ボタンの <c>IsEnabled</c> は、XAML のコマンドの束縛の取り違えと、入れ替え・選択の後の通知の漏れで赤になる。
    /// </para>
    /// <para>
    /// 右ペインは、各操作の後に編集中のクエリを出し、表の欄のほか（名前・説明・実装方式）は表が図の表のときだけ使えることを見る。
    /// 表は右ペインの ComboBox で選び、右ペインの対象が変わらない操作（作成中のクエリが一覧へ入るときを含む）ではフォームが作り直されないことも見る。
    /// 選択の復元が作成中のクエリを考えないと、「追加」の後に前のクエリが選び直されて行の表明が赤になる。
    /// </para>
    /// </remarks>
    [Theory(
        DisplayName = "実ウィンドウのクエリ一覧は表の名前の順のグループで、操作の後も選択が残る"
    )]
    [MemberData(nameof(OperationRowIds))]
    public void Operations_ShowInRealizedList(string id)
    {
        WpfApplicationTestSupport.RunSta(() =>
        {
            var row = QueryDialogOperationRows.Rows[id];
            var fixture = new QueryDialogOperationRows.Fixture(row);
            var viewModel = new QueryDefinitionDialogViewModel(
                fixture.Diagram,
                new QuickER.Provider.SqlServer.SqlServerProvider()
            );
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
                var list = dialog.QueryList;

                var moveUp = (Button)FindByAutomationId(dialog, "QueryList_MoveUp");
                var moveDown = (Button)FindByAutomationId(dialog, "QueryList_MoveDown");
                var selectionLost = false;
                viewModel.PropertyChanged += (_, e) =>
                {
                    if (
                        e.PropertyName == nameof(QueryDefinitionDialogViewModel.SelectedQuery)
                        && viewModel.SelectedQuery is null
                    )
                    {
                        selectionLost = true;
                    }
                };

                foreach (var op in row.Ops.Where(op => op is not QueryDialogOperationRows.Ok))
                {
                    selectionLost = false;
                    var editingBefore = viewModel.EditingQuery;
                    var entityFieldBefore = FormFields(dialog, "QueryField_Entity")
                        .SingleOrDefault();

                    if (op is QueryDialogOperationRows.SetEntity setEntity)
                    {
                        // 表は右ペインの ComboBox で選ぶ（作成中のクエリが一覧へ入るのは、この選択の束縛の書き戻しの中）
                        ((ComboBox)entityFieldBefore!).SelectedValue = fixture.EntityIdOf(
                            setEntity.Table
                        );
                    }
                    else if (op is QueryDialogOperationRows.MoveRow moveRow)
                    {
                        // 行のボタンを押す（一覧・向き・行の結び付けの取り違えは VM の行では見えない）
                        var index = QueryDialogOperationRows
                            .RowsOf(viewModel.EditingQuery!, moveRow.List)
                            .IndexOf(
                                QueryDialogOperationRows.FindRow(
                                    viewModel.EditingQuery!,
                                    moveRow.List,
                                    moveRow.Label
                                )
                            );
                        var button = RowMoveButtons(dialog, moveRow.List, moveRow.Up)[index];
                        button.IsEnabled.Should().BeTrue($"{op}：ボタンを押せる");
                        moveRow.Apply(
                            viewModel,
                            () =>
                            {
                                button.Command.Execute(button.CommandParameter);
                                DoEvents();
                            }
                        );

                        // 行の欄は作り直されず、押したボタンが行と一緒に動く（キーボードで続けて押せる）
                        RowMoveButtons(dialog, moveRow.List, moveRow.Up)
                            .Should()
                            .Contain(button, $"{op}：押したボタンが残る");
                    }
                    else
                    {
                        op.Apply(viewModel, fixture);
                    }

                    DoEvents();
                    AssertRowMoveButtons(dialog, viewModel.EditingQuery, op.ToString());
                    list.SelectedItem.Should().BeSameAs(viewModel.SelectedQuery, op.ToString());
                    AssertForm(dialog, viewModel, op.ToString());

                    if (
                        editingBefore is not null
                        && ReferenceEquals(editingBefore, viewModel.EditingQuery)
                    )
                    {
                        // 右ペインの対象が同じなら、フォームは作り直されない（作成中のクエリが一覧へ入るときも同じ ComboBox のまま）
                        FormFields(dialog, "QueryField_Entity")
                            .Should()
                            .ContainSingle()
                            .Which.Should()
                            .BeSameAs(entityFieldBefore, $"{op}：フォームを作り直さない");
                    }

                    moveUp
                        .IsEnabled.Should()
                        .Be(viewModel.MoveQueryUpCommand.CanExecute(null), $"{op}：上へのボタン");
                    moveDown
                        .IsEnabled.Should()
                        .Be(viewModel.MoveQueryDownCommand.CanExecute(null), $"{op}：下へのボタン");

                    if (op.MovesWithinList)
                    {
                        // 選択の復元（コードビハインド）に頼らず、動かす間に選択が一度も外れない
                        selectionLost.Should().BeFalse($"{op}：動かす間も選択が残る");
                    }
                }

                ShownList(list).Should().Equal(ExpectedShownList(row.Display));
            }
            finally
            {
                dialog.Close();
                DoEvents();
            }
        });
    }

    /// <summary>右ペインの一覧の、表示中の上へか下へのボタン（行の表示の順）</summary>
    private static List<Button> RowMoveButtons(
        DependencyObject dialog,
        QueryDialogOperationRows.RowList list,
        bool up
    ) =>
        VisualDescendants<Button>(dialog)
            .Where(button =>
                button.IsVisible
                && System.Windows.Automation.AutomationProperties.GetAutomationId(button)
                    == $"QueryRow_{list}{(up ? "Up" : "Down")}"
            )
            .OrderBy(button => button.TranslatePoint(new Point(0, 0), (UIElement)dialog).Y)
            .ToList();

    /// <summary>射影のクエリの 3 つの一覧で、行ごとの上へ・下へのボタンが表示の位置どおりに押せることを見る</summary>
    private static void AssertRowMoveButtons(
        DependencyObject dialog,
        QueryItemViewModel? query,
        string step
    )
    {
        if (query is not { ReturnsProjection: true })
        {
            return;
        }

        foreach (var list in Enum.GetValues<QueryDialogOperationRows.RowList>())
        {
            var rows = QueryDialogOperationRows.RowsOf(query, list);

            foreach (var up in new[] { true, false })
            {
                var buttons = RowMoveButtons(dialog, list, up);
                buttons
                    .Select(button => button.DataContext)
                    .Should()
                    .Equal(rows, $"{step}：{list} の行の表示の順");
                buttons
                    .Select(button => button.IsEnabled)
                    .Should()
                    .Equal(
                        rows.Select((_, index) => up ? index > 0 : index < rows.Count - 1),
                        $"{step}：{list} の{(up ? "上へ" : "下へ")}のボタン"
                    );
            }
        }
    }

    /// <summary>
    /// ListBox の表示（「グループの番号:見出し/クエリ名」を出た順。番号はグループが変わるたびに 1 つ進む）
    /// </summary>
    private static List<string> ShownList(ListBox list)
    {
        var shown = new List<string>();
        var groupIndex = -1;
        var header = string.Empty;

        foreach (var element in VisualDescendants<FrameworkElement>(list))
        {
            if (element is TextBlock { DataContext: CollectionViewGroup } headerText)
            {
                groupIndex++;
                header = headerText.Text;
            }
            else if (element is ListBoxItem { DataContext: QueryItemViewModel query })
            {
                shown.Add($"{groupIndex}:{header}/{query.Name}");
            }
        }

        return shown;
    }

    /// <summary>
    /// 行の表示の期待を <see cref="ShownList"/> の形へ直す（札の「@番号」は見出しに出ない・図に無い表の見出しは空・札が変わるたびにグループが進む）
    /// </summary>
    private static List<string> ExpectedShownList(string[] display)
    {
        var expected = new List<string>();
        var groupIndex = -1;
        string? previousLabel = null;

        foreach (var entry in display)
        {
            var label = entry[..entry.IndexOf('/')];
            var name = entry[(entry.IndexOf('/') + 1)..];

            if (label != previousLabel)
            {
                groupIndex++;
                previousLabel = label;
            }

            var header = label.StartsWith('?') ? string.Empty : label.Split('@')[0];
            expected.Add($"{groupIndex}:{header}/{name}");
        }

        return expected;
    }

    /// <summary>右ペインのフォームの、AutomationId で名指しした要素（フォームが空なら無い）</summary>
    private static List<FrameworkElement> FormFields(DependencyObject root, string automationId) =>
        VisualDescendants<FrameworkElement>(root)
            .Where(element =>
                System.Windows.Automation.AutomationProperties.GetAutomationId(element)
                == automationId
            )
            .ToList();

    /// <summary>
    /// 右ペインのフォームが編集中のクエリを出し、表の欄はいつも使え、名前・説明・実装方式は表が図の表のときだけ使えることを表明する
    /// </summary>
    private static void AssertForm(
        DependencyObject root,
        QueryDefinitionDialogViewModel viewModel,
        string step
    )
    {
        var editing = viewModel.EditingQuery;

        if (editing is null)
        {
            // 対象が null になってもテンプレートの要素は残る（DataContext が null）ので、見えないことを見る
            FormFields(root, "QueryField_Entity")
                .Should()
                .OnlyContain(element => !element.IsVisible, $"{step}：右ペインは空");
            return;
        }

        var entity = FormFields(root, "QueryField_Entity").Should().ContainSingle().Subject;
        entity.IsVisible.Should().BeTrue($"{step}：フォームが見える");
        entity.DataContext.Should().BeSameAs(editing, $"{step}：フォームは編集中のクエリ");
        entity.IsEnabled.Should().BeTrue($"{step}：表の欄はいつも使える");
        var name = (TextBox)
            FormFields(root, "QueryField_MethodName").Should().ContainSingle().Subject;
        name.Text.Should().Be(editing.Name, $"{step}：名前の欄は編集中のクエリの名前");

        foreach (
            var automationId in new[]
            {
                "QueryField_MethodName",
                "QueryField_Description",
                "QueryField_ImplementationDsl",
            }
        )
        {
            FormFields(root, automationId)
                .Should()
                .ContainSingle()
                .Which.IsEnabled.Should()
                .Be(
                    editing.IsEntityResolved,
                    $"{step}：{automationId} は表が図の表のときだけ使える"
                );
        }
    }

    /// <summary>AutomationId で名指しした要素を視覚ツリーからちょうど 1 つ引く</summary>
    private static FrameworkElement FindByAutomationId(
        DependencyObject root,
        string automationId
    ) =>
        VisualDescendants<FrameworkElement>(root)
            .Should()
            .ContainSingle(element =>
                System.Windows.Automation.AutomationProperties.GetAutomationId(element)
                == automationId
            )
            .Subject;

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
