using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using AwesomeAssertions;
using QuickER.Model;
using QuickER.Services;
using QuickER.ViewModels;
using static QuickER.Tests.TestSupport.WpfApplicationTestSupport;

namespace QuickER.Tests.Gui.Views;

/// <summary>
/// 左のツールボックス・右のプロパティパネルの表示トグルが、実ウィンドウの列レイアウトと
/// フォーカスへ正しく効くことを検証するテストクラス
/// </summary>
/// <remarks>
/// ビヘイビア単体（<see cref="Gui.Behaviors.CollapsibleColumnBehaviorTests"/>）が正しくても、
/// XAML の添付が漏れていれば列は畳まれない。WPF は解決できない束縛を無言で捨てるため、
/// 実ウィンドウを表示して「VM のトグル → 実際に幅 0」まで通す。
/// フォーカスの移動を表明するテストを含むので、ほかのテストのウィンドウにアクティブを奪われないよう
/// 並列に走らせない（<see cref="TestSupport.WindowActivationTestCollection"/>）。
/// </remarks>
[Collection(TestSupport.WindowActivationTestCollection.Name)]
public class PanelVisibilityTests
{
    /// <summary>ツールボックスの列</summary>
    private const int ToolboxColumn = 0;

    /// <summary>キャンバスの列</summary>
    private const int CanvasColumn = 1;

    /// <summary>プロパティパネルとの境界にある GridSplitter の列</summary>
    private const int SplitterColumn = 2;

    /// <summary>プロパティパネルの列</summary>
    private const int PropertyPanelColumn = 3;

    [Fact(DisplayName = "パネルの表示トグルが列幅と要素の可視性へ届く")]
    public void PanelToggles_CollapseColumns()
    {
        RunInIsolatedWindow(
            (vm, window) =>
            {
                var grid = (Grid)window.FindName("MainContentGrid")!;

                ColumnWidth(grid, ToolboxColumn).Should().Be(200);
                ColumnWidth(grid, PropertyPanelColumn).Should().BeGreaterThan(0);
                var fullCanvasWidth = ColumnWidth(grid, CanvasColumn);

                vm.IsToolboxVisible = false;
                vm.IsPropertyPanelVisible = false;
                window.UpdateLayout();

                ColumnWidth(grid, ToolboxColumn).Should().Be(0);
                ColumnWidth(grid, SplitterColumn).Should().Be(0);
                ColumnWidth(grid, PropertyPanelColumn).Should().Be(0);
                ColumnWidth(grid, CanvasColumn).Should().BeGreaterThan(fullCanvasWidth);

                // 0 幅の列に子が残るとフォーカス・タブ移動が隠れたパネルへ入るため、中身も畳む
                ChildInColumn(grid, ToolboxColumn).Visibility.Should().Be(Visibility.Collapsed);
                ChildInColumn(grid, SplitterColumn).Visibility.Should().Be(Visibility.Collapsed);
                ChildInColumn(grid, PropertyPanelColumn)
                    .Visibility.Should()
                    .Be(Visibility.Collapsed);

                vm.IsToolboxVisible = true;
                vm.IsPropertyPanelVisible = true;
                window.UpdateLayout();

                ColumnWidth(grid, ToolboxColumn).Should().Be(200);
                ColumnWidth(grid, SplitterColumn).Should().Be(5);
                ColumnWidth(grid, PropertyPanelColumn).Should().BeGreaterThan(0);
                ChildInColumn(grid, ToolboxColumn).Visibility.Should().Be(Visibility.Visible);
            }
        );
    }

    [Fact(DisplayName = "前回畳んだ状態は、起動直後のレイアウトへ復元される")]
    public void CollapsedState_IsRestoredOnStartup()
    {
        RunInIsolatedWindow(
            (vm, window) =>
            {
                var grid = (Grid)window.FindName("MainContentGrid")!;

                vm.IsToolboxVisible.Should().BeFalse();
                vm.IsPropertyPanelVisible.Should().BeFalse();

                ColumnWidth(grid, ToolboxColumn).Should().Be(0);
                ColumnWidth(grid, PropertyPanelColumn).Should().Be(0);
            },
            seed: folder =>
                new GuiAppSettingsStore(folder).Save(
                    new GuiAppSettings
                    {
                        Panels = new PanelVisibilitySettings
                        {
                            IsToolboxVisible = false,
                            IsPropertyPanelVisible = false,
                        },
                    }
                )
        );
    }

    /// <summary>
    /// 左右のパネルの幅は、畳んだまま起動しても復元され、開いたときにその幅になり、境界を動かした幅だけが次の起動へ残る
    /// </summary>
    /// <remarks>右のパネルの幅には上限が無い。窓に収まらない幅を戻しても、境界は窓の中に残り、狭い幅へ戻せる。</remarks>
    /// <param name="isToolbox">左のパネルか（偽なら右のプロパティパネル）</param>
    /// <param name="isVisible">パネルを開いたまま終わったか</param>
    /// <param name="width">前回の幅</param>
    /// <param name="windowWidth">窓の幅</param>
    [Theory(
        DisplayName = "左右のパネルの前回の幅は、畳んだ起動でも復元され、動かした幅だけが次の起動へ残る"
    )]
    [InlineData(true, true, 320, 1880)]
    [InlineData(true, false, 320, 1880)]
    [InlineData(false, true, 720, 1880)]
    [InlineData(false, false, 720, 1880)]
    [InlineData(false, true, 2400, 1880)]
    [InlineData(false, false, 1400, 900)]
    public void PanelWidth_IsRestoredOnStartup(
        bool isToolbox,
        bool isVisible,
        double width,
        double windowWidth
    )
    {
        var column = isToolbox ? ToolboxColumn : PropertyPanelColumn;

        RunInIsolatedWindow(
            (vm, window) =>
            {
                double Saved() => isToolbox ? vm.ToolboxWidth : vm.PropertyPanelWidth;

                void Show(bool visible)
                {
                    if (isToolbox)
                    {
                        vm.IsToolboxVisible = visible;
                    }
                    else
                    {
                        vm.IsPropertyPanelVisible = visible;
                    }

                    window.UpdateLayout();
                }

                window.Width = windowWidth;
                window.UpdateLayout();
                var grid = (Grid)window.FindName("MainContentGrid")!;
                ColumnWidth(grid, column).Should().Be(isVisible ? width : 0);
                Saved().Should().Be(width, "起動しただけでは変わらない");

                Show(true);
                ColumnWidth(grid, column).Should().Be(width);
                Saved().Should().Be(width);

                // 境界は窓の中に残っているので、狭い幅へ戻せる
                var splitter = grid
                    .Children.OfType<GridSplitter>()
                    .Single(candidate =>
                        Grid.GetColumn(candidate) == (isToolbox ? CanvasColumn : SplitterColumn)
                    );
                splitter
                    .TranslatePoint(new Point(splitter.ActualWidth, 0), grid)
                    .X.Should()
                    .BeLessThan(window.ActualWidth);
                DragSplitter(splitter, isToolbox ? -40 : 40);
                window.UpdateLayout();
                ColumnWidth(grid, column).Should().Be(width - 40);
                Saved().Should().Be(width - 40);

                Show(false);
                ColumnWidth(grid, column).Should().Be(0);
                Saved().Should().Be(width - 40, "畳んだ幅 0 は残さない");

                Show(true);
                ColumnWidth(grid, column).Should().Be(width - 40);
                Saved().Should().Be(width - 40);

                DragSplitter(splitter, isToolbox ? -5000 : 5000);
                window.UpdateLayout();
                var minimum = isToolbox
                    ? MainViewModel.MinToolboxWidth
                    : MainViewModel.MinPropertyPanelWidth;
                ColumnWidth(grid, column).Should().Be(minimum, "境界は下限で止まる");
                Saved().Should().Be(minimum);
            },
            seed: folder =>
            {
                var panels = new PanelVisibilitySettings
                {
                    IsToolboxVisible = !isToolbox || isVisible,
                    IsPropertyPanelVisible = isToolbox || isVisible,
                };

                if (isToolbox)
                {
                    panels.ToolboxWidth = width;
                }
                else
                {
                    panels.PropertyPanelWidth = width;
                }

                new GuiAppSettingsStore(folder).Save(new GuiAppSettings { Panels = panels });
            }
        );
    }

    /// <summary>
    /// 入力途中（LostFocus 待ち）のままプロパティパネルを畳んでも、入力がモデルへ確定することを検証する
    /// </summary>
    /// <remarks>
    /// <para>
    /// プロパティパネルの入力欄は 7 本とも <c>UpdateSourceTrigger=LostFocus</c> で、確定はフォーカスが
    /// 外れた瞬間に起きる。ところが <see cref="UIElement.Visibility"/> を Collapsed にしても
    /// 論理フォーカス（<see cref="FocusManager"/> が保持する要素）は入力欄に残るため、
    /// <see cref="UIElement.LostFocus"/> が発火せず束縛が確定しない。
    /// </para>
    /// <para>
    /// 放置すると「パネルには打ち替えた文字列が出ているのにモデルは旧値」という食い違いが残り、
    /// 別のエンティティを選んだ時点で入力が黙って消える（保存されるのは旧値）。
    /// ツールバー経由ではボタンへフォーカスが移って先に確定するため、この経路は F9 / F10 だけで起きる。
    /// </para>
    /// </remarks>
    [Fact(DisplayName = "入力途中でプロパティパネルを畳んでも、入力はモデルへ確定する")]
    public void CollapsingPropertyPanel_CommitsPendingEdit()
    {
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
                                TableName = "Original",
                                Columns =
                                {
                                    new Column { Name = "Id", DataType = "int" },
                                },
                            },
                        },
                    }
                );
                vm.SelectedEntity = vm.Entities[0];
                window.UpdateLayout();
                DoEvents();

                var tableNameBox = FindBoundTextBox(window, "SelectedEntity.TableName");
                tableNameBox.Focus();
                DoEvents();
                tableNameBox
                    .IsKeyboardFocused.Should()
                    .BeTrue("入力欄にフォーカスがある状態を作る");

                // 入力中＝LostFocus 待ちで、この時点ではまだモデルへ入らない
                tableNameBox.Text = "Renamed";
                DoEvents();
                vm.SelectedEntity!.TableName.Should().Be("Original");

                vm.IsPropertyPanelVisible = false;
                window.UpdateLayout();
                DoEvents();

                vm.SelectedEntity.TableName.Should()
                    .Be("Renamed", "畳む操作で入力が捨てられてはいけない");
                BindingOperations
                    .GetBindingExpression(tableNameBox, TextBox.TextProperty)!
                    .IsDirty.Should()
                    .BeFalse("束縛が未確定のまま残ると、次の選択で打ち替えた文字列ごと消える");
            }
        );
    }

    /// <summary>
    /// 列グリッドのセル編集中にプロパティパネルを畳んでも、入力がモデルへ確定することを検証する
    /// </summary>
    /// <remarks>
    /// 単票の入力欄（<see cref="CollapsingPropertyPanel_CommitsPendingEdit"/>）と同じ機構だが、
    /// こちらは <see cref="DataGrid"/> 自身のセル確定も噛むため、経路として別に固定する。
    /// </remarks>
    [Fact(DisplayName = "列グリッドのセル編集中に畳んでも、入力はモデルへ確定する")]
    public void CollapsingPropertyPanel_CommitsPendingCellEdit()
    {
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
                                TableName = "Orders",
                                Columns =
                                {
                                    new Column { Name = "OldName", DataType = "int" },
                                },
                            },
                        },
                    }
                );
                vm.SelectedEntity = vm.Entities[0];
                window.UpdateLayout();
                DoEvents();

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
                editor.Focus();
                editor.Text = "NewName";
                DoEvents();
                vm.SelectedEntity!.Columns[0].Name.Should().Be("OldName");

                vm.IsPropertyPanelVisible = false;
                window.UpdateLayout();
                DoEvents();

                vm.SelectedEntity.Columns[0]
                    .Name.Should()
                    .Be("NewName", "セル編集中に畳んでも入力を捨ててはいけない");
            }
        );
    }

    /// <summary>
    /// 全画面のときだけツールバー右端に終了ボタンが出て、押すとウィンドウが閉じることを検証する
    /// </summary>
    /// <remarks>
    /// 全画面ではタイトルバーごと隠れるため × が無い。その代わりを務めるので、押したときの経路は
    /// <see cref="Window.Close"/>（＝自動保存を通る）に揃える。確認は出さない（元の × が出さないため）。
    /// このテストは <c>Closing</c> を取り消して実際には閉じない（後始末はヘルパーに任せる）。
    /// </remarks>
    [Fact(DisplayName = "全画面表示: 終了ボタンは全画面のときだけ出て、押すと閉じる経路を通る")]
    public void FullScreen_ExitButton_IsShownAndClosesWindow()
    {
        RunInIsolatedWindow(
            (vm, window) =>
            {
                var exitButton = (Button)window.FindName("ExitAppButton")!;

                exitButton
                    .Visibility.Should()
                    .Be(Visibility.Collapsed, "通常表示では × が出ている");

                vm.IsFullScreen = true;
                DoEvents();
                exitButton.Visibility.Should().Be(Visibility.Visible);

                var closing = 0;
                void Cancel(object? sender, CancelEventArgs e)
                {
                    closing++;
                    e.Cancel = true;
                }

                window.Closing += Cancel;

                try
                {
                    exitButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, exitButton));
                    DoEvents();
                }
                finally
                {
                    window.Closing -= Cancel;
                }

                closing.Should().Be(1, "タイトルバーの × と同じく Closing（自動保存）を通る");

                // タブ順には入れない。ツールバーへ Tab を入れた一撃目が「終了」になると、
                // 確認を出さない設計と相まって Space / Enter でそのままアプリが終わる。
                // タイトルバーの × はクライアント領域のタブ順に入らないので、そこへ揃える
                exitButton.IsTabStop.Should().BeFalse();

                var firstToolbarButton = FindVisualChildren<Button>(window)
                    .First(button => ReferenceEquals(button.Command, vm.NewDiagramCommand));
                firstToolbarButton.Focus();
                DoEvents();
                firstToolbarButton.MoveFocus(
                    new TraversalRequest(FocusNavigationDirection.Previous)
                );
                DoEvents();

                Keyboard
                    .FocusedElement.Should()
                    .NotBeSameAs(exitButton, "ツールバーの手前へ戻っても終了ボタンには止まらない");

                vm.IsFullScreen = false;
                DoEvents();
                exitButton.Visibility.Should().Be(Visibility.Collapsed);
            }
        );
    }

    /// <summary>全画面の切替で「表示」グループのポップアップが閉じることを検証する</summary>
    /// <remarks>
    /// ポップアップは開いた時点の画面座標に留まりウィンドウへ追従しない（実機で確認）。閉じないと、
    /// ツールバーから全画面にした直後にポップアップだけが画面の真ん中へ取り残される。
    /// 他の 5 トグルは連続操作のため開いたままにするので、ここだけ意図的に非対称。
    /// </remarks>
    [Fact(DisplayName = "全画面表示: 切り替えると表示グループのポップアップは閉じる")]
    public void FullScreen_ClosesViewGroupPopup()
    {
        RunInIsolatedWindow(
            (vm, window) =>
            {
                var groupToggle = (ToggleButton)window.FindName("ViewGroupToggle")!;
                var popup = (Popup)window.FindName("ViewPopup")!;

                groupToggle.IsChecked = true;
                DoEvents();
                popup.IsOpen.Should().BeTrue();

                vm.IsFullScreen = true;
                DoEvents();

                popup.IsOpen.Should().BeFalse("ウィンドウの形が変わるので開いたままにしない");

                vm.IsFullScreen = false;
                DoEvents();
            }
        );
    }

    /// <summary>
    /// 全画面へ入るときに「いったん通常サイズを経由してから最大化する」順序そのものを固定する
    /// </summary>
    /// <remarks>
    /// <para>
    /// 最大化のまま枠だけ外すとタスクバーが前面に残る（実測＝クライアント領域が作業領域どまりの
    /// 2562x1394 になり、経由ありの 2560x1440 と食い違う）。ところが<b>最終状態はどちらも
    /// <c>None</c> / <c>Maximized</c> で同じ</b>なので、状態だけを見る表明では経由の有無を見分けられない。
    /// </para>
    /// <para>
    /// <see cref="Window.StateChanged"/> は状態の代入に対して同期的に発火するため、その並びを
    /// 表明すれば順序を固定できる。経由を省いた実装ではこのイベントが 1 度も起きない。
    /// 画面の解像度に依存しないので CI でも成立する。
    /// </para>
    /// </remarks>
    [Fact(DisplayName = "全画面表示: 最大化からでも通常サイズを経由してから最大化する")]
    public void FullScreen_FromMaximized_GoesThroughNormalState()
    {
        RunInIsolatedWindow(
            (vm, window) =>
            {
                var originalStyle = window.WindowStyle;
                var states = new List<(WindowState State, WindowStyle Style)>();
                window.StateChanged += (_, _) =>
                    states.Add((window.WindowState, window.WindowStyle));

                window.WindowState = WindowState.Maximized;
                DoEvents();
                states.Clear();

                vm.IsFullScreen = true;
                DoEvents();

                // 最大化のまま枠だけ外す実装だと StateChanged は 1 度も起きない
                states
                    .Should()
                    .Equal(
                        (WindowState.Normal, originalStyle),
                        (WindowState.Maximized, WindowStyle.None)
                    );
            }
        );
    }

    /// <summary>最小化しても全画面表示は解除されず、復帰すると全画面へ戻ることを検証する</summary>
    /// <remarks>
    /// 外部要因での解除（<see cref="FullScreen_WhenRestoredExternally_ExitsAndRestoresChrome"/>）の条件を
    /// 「最大化でない」で書くと最小化まで拾ってしまい、Win+D で一度デスクトップを見て戻っただけで
    /// 全画面が解ける。最小化の意味は「いったん引っ込める」で、掴んで動かせないウィンドウも残らない。
    /// </remarks>
    [Fact(DisplayName = "全画面表示: 最小化では解除されず、復帰しても全画面のまま")]
    public void FullScreen_WhenMinimized_StaysFullScreen()
    {
        RunInIsolatedWindow(
            (vm, window) =>
            {
                vm.IsFullScreen = true;
                DoEvents();

                window.WindowState = WindowState.Minimized;
                DoEvents();

                vm.IsFullScreen.Should().BeTrue("最小化は「最大化をやめる」操作ではない");
                window.WindowStyle.Should().Be(WindowStyle.None);

                // 最小化からの復帰は最小化前の状態へ戻る（SW_RESTORE の意味論）。
                // 二重起動時の Program.ActivateMainWindow は Normal を代入するので、その形で確かめる
                // （ネイティブ側の復帰が先に解決するため StateChanged は Maximized で届き、
                // ハンドラは Normal を一度も観測しない＝全画面が解けない）
                window.WindowState = WindowState.Normal;
                DoEvents();

                vm.IsFullScreen.Should().BeTrue();
                window.WindowStyle.Should().Be(WindowStyle.None);
                window.WindowState.Should().Be(WindowState.Maximized);

                vm.IsFullScreen = false;
                DoEvents();
            }
        );
    }

    /// <summary>
    /// 全画面中に外部要因で最大化が解けたら、枠を戻して全画面もやめることを検証する
    /// </summary>
    /// <remarks>
    /// Win+Down やシステムメニューの「元のサイズに戻す」は <c>SC_RESTORE</c> を送るため全画面中でも
    /// 最大化が解ける。放置すると枠が無いまま通常サイズ＝タイトルバーが無く掴んで動かせないウィンドウが
    /// 残る。状態は利用者の操作結果（通常サイズ）を尊重し、戻すのは枠だけにする。
    /// </remarks>
    [Fact(DisplayName = "全画面表示: 外部要因で最大化が解けたら枠を戻して全画面もやめる")]
    public void FullScreen_WhenRestoredExternally_ExitsAndRestoresChrome()
    {
        RunInIsolatedWindow(
            (vm, window) =>
            {
                var originalStyle = window.WindowStyle;

                vm.IsFullScreen = true;
                DoEvents();
                window.WindowStyle.Should().Be(WindowStyle.None);

                // SC_RESTORE 相当（Win+Down・システムメニュー）
                window.WindowState = WindowState.Normal;
                DoEvents();

                vm.IsFullScreen.Should().BeFalse("枠なしのまま通常サイズで取り残さない");
                window.WindowStyle.Should().Be(originalStyle);
                window.WindowState.Should().Be(WindowState.Normal, "最大化をやめる操作を覆さない");
            }
        );
    }

    /// <summary>全画面表示の切替が、ウィンドウの枠と状態へ届き、解除で元へ戻ることを検証する</summary>
    /// <remarks>
    /// <para>
    /// 全画面は ViewModel からは触れないウィンドウの枠の話で、コードビハインドが
    /// <c>WindowStyle</c> / <c>WindowState</c> を当てる。束縛や配線ではないぶん、
    /// 適用そのものが抜け落ちても VM テストでは緑のままになる。
    /// </para>
    /// <para>
    /// すでに最大化されている状態から枠だけ外すとタスクバーが前面に残るため、実装は通常サイズを
    /// 経由してから最大化する。最大化で入った場合に解除後も最大化へ戻ることを併せて固定する。
    /// </para>
    /// </remarks>
    [Fact(DisplayName = "全画面表示: 枠を外して最大化し、解除で元の枠と状態へ戻る")]
    public void FullScreen_TogglesWindowChrome()
    {
        RunInIsolatedWindow(
            (vm, window) =>
            {
                var originalStyle = window.WindowStyle;
                window.WindowState.Should().Be(WindowState.Normal);

                vm.IsFullScreen = true;
                DoEvents();

                window.WindowStyle.Should().Be(WindowStyle.None);
                window.WindowState.Should().Be(WindowState.Maximized);

                vm.IsFullScreen = false;
                DoEvents();

                window.WindowStyle.Should().Be(originalStyle);
                window.WindowState.Should().Be(WindowState.Normal);

                // 最大化した状態から入ったときは、解除で最大化へ戻る
                window.WindowState = WindowState.Maximized;
                DoEvents();

                vm.IsFullScreen = true;
                DoEvents();
                window.WindowStyle.Should().Be(WindowStyle.None);
                window.WindowState.Should().Be(WindowState.Maximized);

                vm.IsFullScreen = false;
                DoEvents();
                window.WindowStyle.Should().Be(originalStyle);
                window.WindowState.Should().Be(WindowState.Maximized);
            }
        );
    }

    /// <summary>境界をマウスで横へ動かしたのと同じ Thumb のイベントを流す</summary>
    private static void DragSplitter(GridSplitter splitter, double delta)
    {
        splitter.RaiseEvent(new DragStartedEventArgs(0, 0));
        splitter.RaiseEvent(new DragDeltaEventArgs(delta, 0));
        splitter.RaiseEvent(new DragCompletedEventArgs(delta, 0, false));
    }

    /// <summary>指定列の実幅</summary>
    private static double ColumnWidth(Grid grid, int column) =>
        grid.ColumnDefinitions[column].ActualWidth;

    /// <summary>指定列に置かれた直接の子要素</summary>
    private static UIElement ChildInColumn(Grid grid, int column) =>
        grid.Children.Cast<UIElement>().Single(child => Grid.GetColumn(child) == column);

    /// <summary>指定した束縛パスを Text に持つ TextBox を、ビジュアルツリーから 1 つだけ取り出す</summary>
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
