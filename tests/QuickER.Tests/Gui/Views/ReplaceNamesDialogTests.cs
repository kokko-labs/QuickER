using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AwesomeAssertions;
using QuickER.Model;
using QuickER.Tests.TestSupport;
using QuickER.ViewModels;
using QuickER.Views;

namespace QuickER.Tests.Gui.Views;

/// <summary>一括の置換の一覧の画面が開き、置換のボタンが選択に従い、列が幅に収まることを検証するテストクラス</summary>
/// <remarks>
/// 行の選択と理由は <c>NameReplacementTests</c> が受け持つ。XAML の読み込みと束縛はコンパイルでは確かめられないので、
/// 画面を 1 回組み立てる。Space はフォーカスのある要素へ流すので、並列に走らせない。
/// </remarks>
[Collection(WindowActivationTestCollection.Name)]
public class ReplaceNamesDialogTests
{
    [Fact(
        DisplayName = "一括の置換の一覧の画面が開き、1 行も選んでいなければ置換のボタンが押せない"
    )]
    public void Dialog_OpensAndButtonFollowsSelection() =>
        WpfApplicationTestSupport.RunSta(() =>
        {
            var entity = new EntityViewModel(
                new Entity { TableName = "Orders", Columns = { new Column { Name = "Id" } } }
            );
            var viewModel = new ReplaceNamesDialogViewModel(
                [entity],
                new ErDiagram { Entities = { entity.ToModel() } },
                "Id",
                "Key",
                false
            );
            var dialog = WpfApplicationTestSupport.LoadXamlComponent(() =>
                new ReplaceNamesDialog(viewModel)
            );
            var content = (FrameworkElement)dialog.Content;
            content.Measure(new Size(800, 600));
            content.Arrange(new Rect(0, 0, 800, 600));
            WpfApplicationTestSupport.DoEvents();

            var rows = (ListView)dialog.FindName("RowsListView")!;
            rows.Items.Count.Should().Be(1);
            var replace = LogicalTreeHelper
                .GetChildren((DependencyObject)dialog.Content)
                .OfType<DependencyObject>()
                .SelectMany(Descendants)
                .OfType<Button>()
                .Single(button => button.IsDefault);
            replace.IsEnabled.Should().BeTrue();

            viewModel.ClearAllCommand.Execute(null);
            WpfApplicationTestSupport.DoEvents();
            replace.IsEnabled.Should().BeFalse();
        });

    [Theory(
        DisplayName = "一覧の列は、縦のスクロールバーが出ていても幅に収まり、置けない理由の列が横スクロールの先に隠れない"
    )]
    [InlineData(640)]
    [InlineData(900)]
    [InlineData(1600)]
    public void Columns_FitWithoutHorizontalScroll(double width) =>
        WpfApplicationTestSupport.RunSta(() =>
        {
            var entity = new Entity { TableName = "Orders" };
            entity.Columns.AddRange(
                Enumerable.Range(0, 200).Select(index => new Column { Name = "Id" + index })
            );
            var dialog = WpfApplicationTestSupport.LoadXamlComponent(() =>
                new ReplaceNamesDialog(
                    new ReplaceNamesDialogViewModel(
                        [new EntityViewModel(entity)],
                        new ErDiagram { Entities = { entity } },
                        "Id",
                        "Key",
                        false
                    )
                )
            );
            width.Should().BeGreaterThanOrEqualTo(dialog.MinWidth);
            var content = (FrameworkElement)dialog.Content;
            content.Measure(new Size(width, 500));
            content.Arrange(new Rect(0, 0, width, 500));
            WpfApplicationTestSupport.DoEvents();
            content.UpdateLayout();

            var rows = (ListView)dialog.FindName("RowsListView")!;
            var scroll = FindVisual<ScrollViewer>(rows)!;
            scroll.ScrollableHeight.Should().BePositive("縦のスクロールバーが出る行の数で確かめる");
            scroll.ScrollableWidth.Should().Be(0);
            ((GridView)rows.View)
                .Columns.Sum(column => column.Width)
                .Should()
                .BeGreaterThan(scroll.ViewportWidth - 30, "残りの幅は使い切る");
        });

    [Fact(
        DisplayName = "Space は一覧で選択中の行のチェックをまとめて切り替え、チェックボックスの上ではその行だけを切り替える"
    )]
    public void Space_TogglesSelectedRows_OrOnlyFocusedCheckBox() =>
        WpfApplicationTestSupport.RunSta(() =>
        {
            using var input = PhysicalInputKeys.Isolate();
            var entity = new Entity { TableName = "Orders" };
            entity.Columns.AddRange(
                Enumerable.Range(0, 3).Select(index => new Column { Name = "Id" + index })
            );
            var viewModel = new ReplaceNamesDialogViewModel(
                [new EntityViewModel(entity)],
                new ErDiagram { Entities = { entity } },
                "Id",
                "Key",
                false
            );
            var dialog = WpfApplicationTestSupport.LoadXamlComponent(() =>
                new ReplaceNamesDialog(viewModel)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -4000,
                    Top = -4000,
                    ShowActivated = false,
                }
            );
            dialog.Show();

            try
            {
                WpfApplicationTestSupport.DoEvents();
                TestWindowActivation.ActivateWithinThread(dialog);
                var rows = (ListView)dialog.FindName("RowsListView")!;
                rows.SelectedItems.Add(viewModel.Rows[0]);
                rows.SelectedItems.Add(viewModel.Rows[1]);
                var item = (ListViewItem)rows.ItemContainerGenerator.ContainerFromIndex(0);
                item.Focus();
                WpfApplicationTestSupport.DoEvents();
                item.IsKeyboardFocused.Should().BeTrue("Space が行へ届く前提");

                PressSpace(input, dialog);
                Selected().Should().Equal([false, false, true], "一覧で選択中の 2 行を外す");
                PressSpace(input, dialog);
                Selected().Should().Equal([true, true, true], "もう一度押すと選び直す");

                var check = FindVisual<CheckBox>(item)!;
                check.Focus();
                WpfApplicationTestSupport.DoEvents();
                check.IsKeyboardFocused.Should().BeTrue("Space がチェックボックスへ届く前提");
                rows.SelectedItems.Count.Should().Be(2, "ほかの行も選択中のまま確かめる");

                PressSpace(input, dialog);
                Selected().Should().Equal([false, true, true], "フォーカスのある行だけを外す");
            }
            finally
            {
                dialog.Close();
            }

            bool[] Selected() => [.. viewModel.Rows.Select(row => row.IsSelected)];
        });

    /// <summary>Space の押下と解放を、フォーカスのある要素へ流す</summary>
    private static void PressSpace(PhysicalInputKeys.Isolation input, Window window)
    {
        var source = PresentationSource.FromVisual(window)!;
        input.WaitAndPin();

        foreach (
            var routedEvent in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.PreviewKeyUpEvent }
        )
        {
            InputManager.Current.ProcessInput(
                new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Space)
                {
                    RoutedEvent = routedEvent,
                }
            );
            input.Pin();
        }

        WpfApplicationTestSupport.DoEvents();
    }

    /// <summary>視覚ツリーの中で、最初に見つかる型の要素（無ければ null）</summary>
    private static T? FindVisual<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);

            if ((child as T ?? FindVisual<T>(child)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>論理ツリーの要素を、自分から順に並べる</summary>
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root) =>
        LogicalTreeHelper
            .GetChildren(root)
            .OfType<DependencyObject>()
            .SelectMany(Descendants)
            .Prepend(root);
}
