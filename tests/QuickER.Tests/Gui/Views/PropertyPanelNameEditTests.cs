using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using AwesomeAssertions;
using QuickER.Model;
using QuickER.Resources;
using QuickER.ViewModels;
using static QuickER.Tests.TestSupport.WpfApplicationTestSupport;
using CodeGenStrings = QuickER.CodeGen.CSharp.Resources.Strings;

namespace QuickER.Tests.Gui.Views;

/// <summary>
/// プロパティパネルのテーブル名欄と列一覧のカラム名が、同じ名前（<see cref="SchemaNames.AreSame"/> の規則）がある書き換えと
/// 置けない名前を受け付けず、欄へ元の名前を戻してステータスバーで知らせる（変更履歴には残さない）ことを検証するテストクラス
/// </summary>
/// <remarks>
/// 入力欄の再表示は束縛の挙動（ソースが値を拒否したあとに入力欄が元の値へ戻るか）に依るため、実ウィンドウで確かめる
/// （<see cref="PropertyPanelMemoEditTests"/> と同じ流儀）。確定はキーボードフォーカスの移動に頼るので並列に走らせない。
/// </remarks>
[Collection(TestSupport.WindowActivationTestCollection.Name)]
public class PropertyPanelNameEditTests
{
    /// <summary>Orders と Items の 2 テーブルを置き、Items を選択する</summary>
    private static void SelectItems(MainViewModel vm, MainWindow window)
    {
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
                            new Column { Name = "Id", DataType = "int" },
                        },
                    },
                    new Entity
                    {
                        TableName = "Items",
                        Columns =
                        {
                            new Column { Name = "Id", DataType = "int" },
                        },
                    },
                },
            }
        );
        vm.SelectedEntity = vm.Entities[1];
        window.UpdateLayout();
        DoEvents();
    }

    [Theory(
        DisplayName = "テーブル名欄: 同じ名前のテーブルがある名前と置けない名前は書き換えず、欄を元に戻して通知する"
    )]
    [InlineData("  orders ", "Orders")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("dbo.", null)]
    public void TableNameEdit_RefusedIsRestored(string input, string? duplicate)
    {
        RunInIsolatedWindow(
            (vm, window) =>
            {
                SelectItems(vm, window);

                var tableNameBox = FindBoundTextBox(window, "SelectedEntity.TableName");
                var memoBox = FindBoundTextBox(window, "SelectedEntity.Memo");
                tableNameBox.Focus();
                DoEvents();

                tableNameBox.Text = input;
                memoBox.Focus();
                DoEvents();

                vm.SelectedEntity!.TableName.Should().Be("Items", "断る名前は受け付けない");
                tableNameBox.Text.Should().Be("Items", "断ったら入力欄は元の名前へ戻る");
                vm.StatusMessage.Should()
                    .Contain(
                        duplicate is null
                            ? string.Format(Strings.Status_TableNameRefused, string.Empty).Trim()
                            : string.Format(CodeGenStrings.NameInput_DuplicateTable, duplicate),
                        "どのテーブルと重複したか、変更しなかったことを知らせる"
                    );
                vm.UndoRedo.CanUndo.Should().BeFalse("断った書き換えは履歴に残さない");
            }
        );
    }

    [Theory(
        DisplayName = "列一覧のカラム名: 置けない名前は書き換えず、セルを元の表示に戻して通知する"
    )]
    [InlineData("")]
    [InlineData("   ")]
    public void ColumnNameCellEdit_RefusedIsRestored(string input)
    {
        RunInIsolatedWindow(
            (vm, window) =>
            {
                SelectItems(vm, window);

                var dataGrid = (DataGrid)window.FindName("ColumnsDataGrid")!;
                var nameColumn = dataGrid
                    .Columns.OfType<DataGridTextColumn>()
                    .Single(column =>
                        (column.Binding as Binding)?.Path.Path == nameof(ColumnViewModel.Name)
                    );
                dataGrid.CurrentCell = new DataGridCellInfo(dataGrid.Items[0], nameColumn);
                dataGrid.BeginEdit();
                DoEvents();

                var editor = FindVisualChildren<TextBox>(dataGrid).Single(box => box.IsVisible);
                editor.Text = input;
                dataGrid.CommitEdit(DataGridEditingUnit.Row, exitEditingMode: true);
                DoEvents();

                vm.SelectedEntity!.Columns[0].Name.Should().Be("Id", "断る名前は受け付けない");
                ((TextBlock)nameColumn.GetCellContent(dataGrid.Items[0])!)
                    .Text.Should()
                    .Be("Id", "断ったらセルの表示は元の名前へ戻る");
                vm.StatusMessage.Should()
                    .Be(
                        string.Format(
                            Strings.Status_ColumnNameRefused,
                            CodeGenStrings.NameInput_Empty,
                            "Items",
                            "Id"
                        )
                    );
                vm.UndoRedo.CanUndo.Should().BeFalse("断った書き換えは履歴に残さない");
            }
        );
    }

    [Fact(
        DisplayName = "テーブル名欄: 前後の空白は取り除いた名前で確定し、欄にも取り除いた形が出る（履歴は 1 回）"
    )]
    public void TableNameEdit_SurroundingSpacesAreTrimmed()
    {
        RunInIsolatedWindow(
            (vm, window) =>
            {
                SelectItems(vm, window);

                var tableNameBox = FindBoundTextBox(window, "SelectedEntity.TableName");
                var memoBox = FindBoundTextBox(window, "SelectedEntity.Memo");
                tableNameBox.Focus();
                DoEvents();

                tableNameBox.Text = "  Parts ";
                memoBox.Focus();
                DoEvents();

                vm.SelectedEntity!.TableName.Should().Be("Parts");
                tableNameBox.Text.Should().Be("Parts");

                vm.UndoCommand.Execute(null);
                DoEvents();

                vm.SelectedEntity.TableName.Should().Be("Items");
                vm.UndoRedo.CanUndo.Should().BeFalse();
            }
        );
    }

    /// <summary>束縛パスで入力欄を 1 つに特定する</summary>
    private static TextBox FindBoundTextBox(DependencyObject root, string path) =>
        FindVisualChildren<TextBox>(root)
            .Single(box =>
                BindingOperations.GetBinding(box, TextBox.TextProperty)?.Path.Path == path
            );

    /// <summary>ビジュアルツリーを深さ優先で辿り、指定型の子要素を列挙する</summary>
    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root)
        where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(root);

        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);

            if (child is T typed)
            {
                yield return typed;
            }

            foreach (var descendant in FindVisualChildren<T>(child))
            {
                yield return descendant;
            }
        }
    }
}
