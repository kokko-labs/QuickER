using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using AwesomeAssertions;
using QuickER.Model;
using QuickER.ViewModels;
using QuickER.Views;
using static QuickER.Tests.TestSupport.WpfApplicationTestSupport;

namespace QuickER.Tests.Gui.Views;

/// <summary>検索オーバーレイ（候補リスト・置換の欄）を実ウィンドウで検証するテストクラス</summary>
/// <remarks>
/// 一覧の差し替えと選択の当て直しの順は ListBox の中の動きで決まり、ViewModel だけのテストでは食い違いが見えない。
/// </remarks>
[Collection(TestSupport.WindowActivationTestCollection.Name)]
public class SearchOverlayWindowTests
{
    /// <summary>30 テーブルの図（「Id」の一致はどのテーブルにも 2 件＝候補リストの見える範囲を越える）</summary>
    private static ErDiagram Diagram()
    {
        var diagram = new ErDiagram();

        for (var i = 0; i < 30; i++)
        {
            diagram.Entities.Add(
                new Entity
                {
                    TableName = "T" + i,
                    Columns =
                    {
                        new Column { Name = "Id" },
                        new Column { Name = "parent_id" },
                    },
                }
            );
        }

        return diagram;
    }

    [Fact(
        DisplayName = "候補リストは、入力・切り替え・Enter・名前の変更・Undo・まとめての削除・図の置き換えの後も、フォーカス中の結果の行だけを選び、見える範囲に入れる"
    )]
    public void ResultList_HighlightsCurrentMatchAfterEveryChange() =>
        RunInIsolatedWindow(
            (vm, window) =>
            {
                vm.ReplaceDiagramFromModule(Diagram());
                vm.OpenSearchCommand.Execute(null);
                var list = FindResultList(window);

                void Step(string name, string expectedCount, Action operate)
                {
                    operate();
                    window.UpdateLayout();
                    DoEvents();

                    vm.MatchCountText.Should().Be(expectedCount, name);
                    var selected = Enumerable
                        .Range(0, list.Items.Count)
                        .Where(index =>
                            list.ItemContainerGenerator.ContainerFromIndex(index)
                                is ListBoxItem { IsSelected: true }
                        )
                        .Select(index => $"{index + 1}/{list.Items.Count}");
                    selected.Should().Equal([expectedCount], "{0}: 選択中の行", name);
                }

                Step("入力", "1/60", () => vm.SearchQuery = "i");
                Step("続きの入力", "1/60", () => vm.SearchQuery = "id");
                Step("区別する", "1/30", () => vm.IsSearchCaseSensitive = true);
                Step("区別しない", "1/60", () => vm.IsSearchCaseSensitive = false);
                Step(
                    "Enter 40 回",
                    "41/60",
                    () =>
                    {
                        for (var i = 0; i < 40; i++)
                        {
                            vm.GoToNextMatchCommand.Execute(null);
                        }
                    }
                );
                Step("前の列の名前の変更", "40/59", () => vm.Entities[0].Columns[0].Name = "Code");
                Step("Undo", "41/60", () => vm.UndoCommand.Execute(null));
                Step(
                    "先頭の 2 テーブルの削除",
                    "37/56",
                    () =>
                    {
                        vm.SelectAllEntitiesCommand.Execute(null);

                        foreach (var entity in vm.Entities.Skip(2))
                        {
                            entity.IsSelected = false;
                        }

                        vm.DeleteSelectedCommand.Execute(null);
                    }
                );
                Step(
                    "図の置き換えの後の Enter",
                    "1/60",
                    () =>
                    {
                        vm.ReplaceDiagramFromModule(Diagram());
                        vm.GoToNextMatchCommand.Execute(null);
                    }
                );
            }
        );

    [Fact(
        DisplayName = "Ctrl+H は置換の欄を出して開き、開いている間に出した置換の欄は入力欄へフォーカスを移す。Enter で置き換え、Esc で閉じる"
    )]
    public void ReplaceFields_FocusAndKeys() =>
        RunInIsolatedWindow(
            (vm, window) =>
            {
                vm.ReplaceDiagramFromModule(Diagram());
                var search = (TextBox)window.FindName("SearchTextBox")!;
                var replacement = (TextBox)window.FindName("ReplacementTextBox")!;
                var ctrlH = window
                    .InputBindings.OfType<KeyBinding>()
                    .Single(binding => binding is { Key: Key.H, Modifiers: ModifierKeys.Control });

                ctrlH.Command.Execute(null);
                Flush(window);
                replacement.IsVisible.Should().BeTrue("置換の欄も一緒に出す");
                search.IsKeyboardFocused.Should().BeTrue("閉じていたカードは検索語から打ち始める");

                vm.IsReplaceVisible = false;
                Flush(window);
                replacement.IsVisible.Should().BeFalse();

                ctrlH.Command.Execute(null);
                Flush(window);
                replacement
                    .IsKeyboardFocused.Should()
                    .BeTrue("カードが開いていれば置き換える文字から打ち始める");

                search.Text = "Id";
                replacement.Text = "Key";
                vm.IsSearchCaseSensitive = true;
                PressKey(window, Key.Enter);
                vm.Entities[0].Columns[0].Name.Should().Be("Key", "Enter で 1 件だけ置き換える");
                vm.Entities[1].Columns[0].Name.Should().Be("Id");
                vm.MatchCountText.Should().Be("1/29");

                PressKey(window, Key.Escape);
                vm.IsSearchOverlayVisible.Should().BeFalse("置き換える文字の欄でも Esc で閉じる");
            }
        );

    [Theory(
        DisplayName = "名前を入力している途中で置換を始めると、入力は先に確定し、確定した名前を見せてから置き換える"
    )]
    [InlineData(false)]
    [InlineData(true)]
    public void PendingEdit_IsCommittedBeforeReplacing(bool inColumnGrid) =>
        RunInIsolatedWindow(
            (vm, window) =>
            {
                vm.ReplaceDiagramFromModule(
                    new ErDiagram
                    {
                        Entities =
                        {
                            new Entity
                            {
                                TableName = "Id",
                                Columns = { new Column { Name = "Id" } },
                            },
                        },
                    }
                );
                vm.SearchQuery = "Id";
                vm.ReplacementText = "Key";
                var entity = vm.Entities[0];
                vm.SelectedEntity = entity;
                Flush(window);

                if (inColumnGrid)
                {
                    var grid = (DataGrid)window.FindName("ColumnsDataGrid")!;
                    grid.CurrentCell = new DataGridCellInfo(
                        grid.Items[0],
                        grid.Columns.OfType<DataGridTextColumn>().First()
                    );
                    grid.BeginEdit();
                    Flush(window);
                    Type(FindAll<TextBox>(grid).Single(box => box.IsVisible));
                }
                else
                {
                    Type(
                        FindAll<TextBox>(window)
                            .Single(box =>
                                BindingOperations.GetBinding(box, TextBox.TextProperty)?.Path.Path
                                == "SelectedEntity.TableName"
                            )
                    );
                }

                string Edited() => inColumnGrid ? entity.Columns[0].Name : entity.TableName;
                Edited().Should().Be("Id", "まだ確定していない");

                vm.OpenReplaceCommand.Execute(null);
                Flush(window);
                Edited().Should().Be("OrderId", "フォーカスが移って確定する");

                ((TextBox)window.FindName("ReplacementTextBox")!).Focus();
                Flush(window);

                // 見せていた箇所の名前が変わったので、置き換えるまでに変わった後の名前を必ず一度見せる
                for (var i = 0; i < 4 && Edited() == "OrderId"; i++)
                {
                    PressKey(window, Key.Enter);
                }

                Edited().Should().Be("OrderKey", "入力した名前の一致した部分だけが変わる");

                void Type(TextBox box)
                {
                    box.Focus();
                    box.Text = "OrderId";
                    Flush(window);
                }
            }
        );

    [Fact(
        DisplayName = "候補リストは、長い名前の後ろの一致でも太字の部分を見える範囲に出し、収まる名前は省かない"
    )]
    public void ResultList_KeepsMatchedPartVisible() =>
        RunInIsolatedWindow(
            (vm, window) =>
            {
                const string LongName =
                    "CustomerPrimaryContactAddressIdentifierForCustomerInvoices";
                vm.ReplaceDiagramFromModule(
                    new ErDiagram
                    {
                        Entities =
                        {
                            new Entity
                            {
                                TableName = "Orders",
                                Columns =
                                {
                                    new Column { Name = "CustomerId" },
                                    new Column { Name = LongName },
                                },
                            },
                        },
                    }
                );
                vm.OpenSearchCommand.Execute(null);
                vm.SearchQuery = "Customer";
                Flush(window);

                var rows = FindAll<SearchMatchText>(FindResultList(window)).ToList();
                rows.Should().HaveCount(3);
                rows.Should()
                    .OnlyContain(row =>
                        row.MatchedText == "Customer" && row.MatchRight <= row.ActualWidth
                    );
                rows[0].DisplayedBeforeMatch.Should().Be("Orders (");
                rows[1].DisplayedBeforeMatch.Should().Be("Orders (");
                rows[2].DisplayedBeforeMatch.Should().StartWith("…").And.EndWith("For");
            }
        );

    private static void Flush(Window window)
    {
        window.UpdateLayout();
        DoEvents();
    }

    /// <summary>キーの押下と解放を、フォーカスのある要素へ流す（修飾キーは離れている状態に固定する）</summary>
    private static void PressKey(Window window, Key key)
    {
        var source = PresentationSource.FromVisual(window)!;
        using var input = TestSupport.PhysicalInputKeys.Isolate();
        input.WaitAndPin();

        foreach (
            var routedEvent in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.PreviewKeyUpEvent }
        )
        {
            InputManager.Current.ProcessInput(
                new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
                {
                    RoutedEvent = routedEvent,
                }
            );
            input.Pin();
        }

        Flush(window);
    }

    /// <summary>検索結果に結び付いた候補リストを、ビジュアルツリーから取り出す</summary>
    private static ListBox FindResultList(DependencyObject root) =>
        FindAll<ListBox>(root)
            .Single(list =>
                BindingOperations.GetBinding(list, ItemsControl.ItemsSourceProperty)?.Path.Path
                == nameof(MainViewModel.SearchResults)
            );

    /// <summary>ビジュアルツリーにある指定した型の要素を並べる</summary>
    private static IEnumerable<T> FindAll<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);

            if (child is T typed)
            {
                yield return typed;
            }

            foreach (var descendant in FindAll<T>(child))
            {
                yield return descendant;
            }
        }
    }
}
