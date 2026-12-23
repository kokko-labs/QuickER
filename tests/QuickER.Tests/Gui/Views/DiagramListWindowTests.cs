using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using AwesomeAssertions;
using QuickER.Behaviors;
using QuickER.Model;
using QuickER.Resources;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using QuickER.ViewModels;
using static QuickER.Tests.TestSupport.WpfApplicationTestSupport;

namespace QuickER.Tests.Gui.Views;

/// <summary>左のパネルのテーブルとリレーションの一覧を、実ウィンドウで検証するテストクラス</summary>
/// <remarks>
/// <para>
/// 一覧の中身（並び・絞り込み・名前）と、行を選んだときの ViewModel の動きは <c>DiagramListRowTests</c> が見る。
/// ここは、窓を出さないと決まらないもの（<see cref="ListBox"/> の選択・フォーカス・キー・仮想化・束縛・視点）だけを見る。
/// </para>
/// <para>
/// 行はどれも同じ図（<see cref="Diagram"/>）から始め、どの行の終わりにも、一覧の選択が図の主選択と一致することを表明する。
/// </para>
/// <para>
/// 結果がフォーカスに左右されるので並列に走らせない（<see cref="WindowActivationTestCollection"/>）。
/// </para>
/// </remarks>
[Collection(WindowActivationTestCollection.Name)]
public class DiagramListWindowTests
{
    private static readonly ScenarioTable<Action<ListWindow>> Table = new(
        EngineIds.DiagramEdit,
        Rows()
    );

    public static TheoryData<string> Ids() => Table.Ids();

    private static IEnumerable<ScenarioRow<Action<ListWindow>>> Rows()
    {
        // ---------------- 行を選ぶ ----------------

        yield return Row(
            "click-table-selects-and-centers",
            "テーブルの行を押すと、図で選ばれて画面の中央に来る。フォーカスは押した行に移る",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Click("Charlie");

                w.Vm.SelectedEntity.Should().BeSameAs(w.Entity("Charlie"));
                w.FocusedRow().Should().BeSameAs(w.Entity("Charlie"));
                w.ShouldBeCentered(w.Center("Charlie"));
            }
        );
        yield return Row(
            "click-relationship-selects-and-centers-label",
            "リレーションの行を押すと、図で選ばれて線のラベルが画面の中央に来る",
            w =>
            {
                w.Vm.OnEntityClicked(w.Entity("Alpha"));
                w.Open(ToolboxTab.Relationships);
                w.Click("Bravo");

                var relationship = w.Vm.Relationships.Single(r => r.Target.TableName == "Charlie");
                w.Vm.SelectedRelationship.Should().BeSameAs(relationship);
                w.Vm.SelectedEntity.Should().BeNull();
                w.ShouldBeCentered(new Point(relationship.LabelX, relationship.LabelY));
            }
        );
        yield return Row(
            "click-selected-row-again-recenters",
            "選択中の行をもう一度押すと、また中央に寄せる",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Click("Charlie");
                w.ScrollAway();
                w.Click("Charlie");

                w.ShouldBeCentered(w.Center("Charlie"));
            }
        );
        yield return Row(
            "enter-on-row-recenters",
            "行の上の Enter は、選択中の行をまた中央に寄せる",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Click("Charlie");
                w.ScrollAway();
                w.Press(Key.Enter);

                w.ShouldBeCentered(w.Center("Charlie"));
            }
        );
        yield return Row(
            "arrow-keys-move-selection-and-view",
            "上下キーで行を移ると、図の選択と視点が付いてくる",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Click("Alpha");
                w.Press(Key.Down);
                w.Vm.SelectedEntity.Should().BeSameAs(w.Entity("Bravo"));

                w.Press(Key.Down);
                w.Vm.SelectedEntity.Should().BeSameAs(w.Entity("Charlie"));
                w.ShouldBeCentered(w.Center("Charlie"));

                w.Press(Key.Up);
                w.Vm.SelectedEntity.Should().BeSameAs(w.Entity("Bravo"));
                w.ShouldBeCentered(w.Center("Bravo"));
            }
        );
        yield return Row(
            "held-arrow-key-centers-last-row-only",
            "上下キーを押し続けて視点の移動が追い付かないうちに行が進んでも、最後の行を中央に寄せる",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Click("Alpha");
                w.Hold(Key.Down, times: 2);

                w.Vm.SelectedEntity.Should().BeSameAs(w.Entity("Charlie"));
                w.ShouldBeCentered(w.Center("Charlie"));
            }
        );
        yield return Row(
            "diagram-selection-is-mirrored-to-list",
            "図で選んだテーブルの行が選ばれ、選択を外すとどの行も選ばれない。映すだけで、図の複数選択も視点も変えない",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.ScrollAway();
                var offset = w.ScrollOffset;
                w.Vm.OnEntityClicked(w.Entity("Bravo"));
                DoEvents();
                w.List.SelectedItem.Should().BeSameAs(w.Entity("Bravo"));
                w.ScrollOffset.Should().Be(offset, "図で選んだときは視点を動かさない");

                w.Vm.ToggleEntitySelection(w.Entity("Charlie"));
                DoEvents();
                w.List.SelectedItem.Should().BeSameAs(w.Vm.SelectedEntity);
                w.Entity("Bravo").IsSelected.Should().BeTrue("複数選択のまま");
                w.Entity("Charlie").IsSelected.Should().BeTrue("複数選択のまま");
                w.ScrollOffset.Should().Be(offset);

                w.Vm.OnCanvasClicked();
                w.List.SelectedItem.Should().BeNull();
            }
        );
        yield return Row(
            "opening-tab-mirrors-current-selection",
            "図で選んでからタブを開くと、その行が選ばれている",
            w =>
            {
                w.Vm.OnRelationshipClicked(w.Vm.Relationships[1]);
                w.Open(ToolboxTab.Relationships);

                ((RelationshipListItem)w.List.SelectedItem)
                    .Relationship.Should()
                    .BeSameAs(w.Vm.Relationships[1]);
            }
        );
        yield return Row(
            "multiple-selection-paints-every-selected-row",
            "複数選択では、主選択の行を濃く、ほかの選択中の行を薄く塗り、選んでいない行は塗らない",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Vm.OnEntityClicked(w.Entity("Alpha"));
                w.Entity("Bravo").IsSelected = true;
                DoEvents();

                var colors = new[] { "Alpha", "Bravo", "Charlie" }.Select(w.RowColor).ToList();
                colors.Should().OnlyHaveUniqueItems();
                colors[2].Should().Be(Colors.Transparent);
            }
        );

        // ---------------- 行が動く・消える ----------------

        yield return Row(
            "filter-hiding-selected-row-keeps-diagram-selection",
            "絞り込みで選択中の行が消えても図の選択は変わらず、行が戻るとまた選ばれる",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Click("Bravo");
                var selections = w.RecordSelections();

                w.Filter.Text = "Alpha";
                DoEvents();
                w.List.Items.Count.Should().Be(1);
                w.List.SelectedItem.Should().BeNull();
                w.Vm.SelectedEntity.Should().BeSameAs(w.Entity("Bravo"));

                w.Filter.Text = string.Empty;
                DoEvents();
                w.List.SelectedItem.Should().BeSameAs(w.Entity("Bravo"));
                selections.Should().BeEmpty("絞り込みは図の選択に触らない");
            }
        );
        yield return Row(
            "rename-moving-selected-row-keeps-selection",
            "改名で選択中の行が動いても、図の選択も行の選択も外れない",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Click("Alpha");
                var alpha = w.Entity("Alpha");
                var selections = w.RecordSelections();

                alpha.TableName = "Zulu";
                DoEvents();
                w.List.Items.IndexOf(alpha).Should().Be(2);
                w.List.SelectedItem.Should().BeSameAs(alpha);

                w.Vm.UndoCommand.Execute(null);
                DoEvents();
                w.List.Items.IndexOf(alpha).Should().Be(0);
                w.List.SelectedItem.Should().BeSameAs(alpha);
                selections.Should().BeEmpty("行の移動は図の選択に触らない");
            }
        );
        yield return Row(
            "rename-moving-relationship-row-keeps-selection",
            "親の改名でリレーションの選択中の行が動いても、図の選択も行の選択も外れない",
            w =>
            {
                w.Open(ToolboxTab.Relationships);
                w.Click("Alpha");
                var selected = w.List.SelectedItem;
                var selections = w.RecordSelections();

                w.Entity("Alpha").TableName = "Zulu";
                DoEvents();
                w.List.Items.IndexOf(selected).Should().Be(1);
                w.List.SelectedItem.Should().BeSameAs(selected);
                selections.Should().BeEmpty("行の移動は図の選択に触らない");
            }
        );

        // ---------------- 入力途中の値 ----------------

        yield return Row(
            "click-row-commits-pending-rename-and-selects-clicked-row",
            "入力途中の改名があるまま別の行を押すと、改名が確定して並びが変わっても、押した行が選ばれる",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Click("Alpha");
                var alpha = w.Entity("Alpha");
                w.TypeTableName("Zulu");

                w.Click("Bravo");

                alpha.TableName.Should().Be("Zulu", "入力途中の改名が確定する");
                w.Vm.SelectedEntity.Should().BeSameAs(w.Entity("Bravo"));
                w.FocusedRow().Should().BeSameAs(w.Entity("Bravo"));
            }
        );
        yield return Row(
            "keyboard-into-list-commits-pending-rename",
            "入力途中の改名があるままキーボードで一覧へ移って行を進めると、改名が確定してから進む",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Click("Alpha");
                var alpha = w.Entity("Alpha");
                w.TypeTableName("Bzz");

                w.Filter.Focus();
                DoEvents();
                alpha.TableName.Should().Be("Bzz", "欄を離れた時点で確定する");

                w.Press(Key.Down);
                w.FocusedRow().Should().BeSameAs(alpha, "選択中の行へ移る");
                w.Press(Key.Down);
                w.Vm.SelectedEntity.Should().BeSameAs(w.Entity("Charlie"));
                alpha.TableName.Should().Be("Bzz");
            }
        );
        yield return Row(
            "arrow-key-from-row-commits-pending-description",
            "行の上の上下キーで選択が移っても、直前に入力した説明は消えない",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Click("Alpha");
                var alpha = w.Entity("Alpha");
                w.TypeTableName("Alpha2");

                w.Row("Alpha").Focus();
                w.Press(Key.Down);

                alpha.TableName.Should().Be("Alpha2");
                w.Vm.SelectedEntity.Should().BeSameAs(w.Entity("Bravo"));
            }
        );

        // ---------------- キー ----------------

        yield return Row(
            "delete-and-ctrl-a-on-table-row-do-nothing",
            "テーブルの行の上の Delete と Ctrl+A は、図に効かない",
            w => AssertDestructiveKeysDoNothing(w, ToolboxTab.Tables)
        );
        yield return Row(
            "delete-and-ctrl-a-on-relationship-row-do-nothing",
            "リレーションの行の上の Delete と Ctrl+A は、図に効かない",
            w => AssertDestructiveKeysDoNothing(w, ToolboxTab.Relationships)
        );
        yield return Row(
            "filter-escape-clears-text-then-selection",
            "絞り込みの欄の Esc は文字を消し、文字が無ければ図の選択を外す",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Click("Alpha");
                w.Filter.Text = "Al";
                w.Filter.Focus();
                w.Press(Key.Escape);
                w.Vm.DiagramListFilter.Should().BeEmpty();
                w.Vm.SelectedEntity.Should().BeSameAs(w.Entity("Alpha"));

                w.Press(Key.Escape);
                w.Vm.SelectedEntity.Should().BeNull();
            }
        );
        yield return Row(
            "filter-delete-edits-text",
            "絞り込みの欄の Delete は文字を消すだけで、図に効かない",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Click("Alpha");
                w.Filter.Text = "Al";
                w.Filter.Focus();
                w.Filter.CaretIndex = 0;
                w.Press(Key.Delete);

                w.Vm.DiagramListFilter.Should().Be("l");
                w.Vm.Entities.Should().HaveCount(3);
            }
        );
        yield return Row(
            "filter-down-enters-list-at-first-row",
            "行を選んでいないとき、絞り込みの欄の ↓ は先頭の行へ移って選ぶ",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Filter.Focus();
                w.Press(Key.Down);

                w.FocusedRow().Should().BeSameAs(w.Entity("Alpha"));
                w.Vm.SelectedEntity.Should().BeSameAs(w.Entity("Alpha"));
            }
        );
        yield return Row(
            "clear-button-clears-filter",
            "欄の × を押すと絞り込みが消え、× と案内の文が入れ替わる",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Filter.Text = "Al";
                DoEvents();
                var button = w.ClearButton();
                button.IsVisible.Should().BeTrue();

                button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                DoEvents();
                w.Vm.DiagramListFilter.Should().BeEmpty();
                w.Filter.Text.Should().BeEmpty();
                button.IsVisible.Should().BeFalse();
                w.VisibleTexts().Should().Contain(Strings.DiagramList_TablesFilterHint);
            }
        );
        yield return Row(
            "space-on-row-reached-by-keyboard-stays-with-row",
            "上下キーで移った行の上の Space は、パンに使わない",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Click("Alpha");
                w.Press(Key.Down);
                w.PressAndCheckPan(Key.Space).Should().BeFalse();
                w.Vm.SelectedEntity.Should().BeSameAs(w.Entity("Bravo"));
            }
        );
        yield return Row(
            "space-on-clicked-row-pans",
            "押して選んだ行の上の Space は、パンに使う",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Click("Bravo");
                w.PressAndCheckPan(Key.Space).Should().BeTrue();
            }
        );
        yield return Row(
            "space-on-tab-header-pans",
            "Space を使わないタブの見出しの上の Space は、キーボードで移ってきてもパンに使う",
            w =>
            {
                w.Tabs.ItemContainerGenerator.ContainerFromIndex(0)
                    .Should()
                    .BeOfType<TabItem>()
                    .Which.Focus();
                w.Press(Key.Right);
                Keyboard.FocusedElement.Should().BeOfType<TabItem>();
                w.Vm.ToolboxTab.Should().Be(ToolboxTab.Tables, "矢印キーでタブが移る");
                w.PressAndCheckPan(Key.Space).Should().BeTrue();
            }
        );

        // ---------------- パネル ----------------

        yield return Row(
            "relationship-mode-hint-is-visible-in-every-tab-and-collapse-stops-mode",
            "作成モードの案内はどのタブでも見え、一覧で行を選んでもモードは続き、パネルを畳むと止まる",
            w =>
            {
                w.Vm.StartAddOneToManyCommand.Execute(null);

                foreach (var tab in Enum.GetValues<ToolboxTab>())
                {
                    w.Open(tab);
                    w.Hint.IsVisible.Should().BeTrue($"{tab} のタブでもキャンセルできる");
                }

                w.Open(ToolboxTab.Tables);
                w.Click("Alpha");
                w.Click("Bravo");
                w.Vm.IsRelationshipMode.Should().BeTrue();
                w.Vm.PendingRelationshipSource.Should().BeNull("一覧の行は始点にしない");
                w.Vm.Relationships.Should().HaveCount(2);

                w.Vm.IsToolboxVisible = false;
                DoEvents();
                w.Vm.IsRelationshipMode.Should().BeFalse();
            }
        );
        yield return Row(
            "collapse-moves-focus-out-of-list",
            "行にフォーカスがあるままパネルを畳むと、フォーカスがパネルの外へ移り、開き直すと選択中の行が選ばれている",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Click("Bravo");
                w.Vm.IsToolboxVisible = false;
                DoEvents();

                FocusManager.GetFocusedElement(w.Window).Should().BeAssignableTo<ScrollViewer>();
                w.List.Items.Count.Should().Be(0, "見えていない一覧は空");
                w.Vm.SelectedEntity.Should().BeSameAs(w.Entity("Bravo"));

                w.Vm.IsToolboxVisible = true;
                DoEvents();
                w.List.SelectedItem.Should().BeSameAs(w.Entity("Bravo"));
            }
        );
        yield return Row(
            "splitter-resizes-panel-within-range-and-survives-collapse",
            "境界を動かすとパネルの幅だけが変わって次の起動へ残る値になり、範囲で止まり、畳んで戻しても同じ幅になる",
            w =>
            {
                w.Splitter.Focus();
                w.Press(Key.Right);
                w.PanelWidth.Should().BeGreaterThan(MainViewModel.MinToolboxWidth);
                w.Vm.ToolboxWidth.Should().Be(w.PanelWidth);
                var widened = w.PanelWidth;

                w.Vm.IsToolboxVisible = false;
                DoEvents();
                w.PanelWidth.Should().Be(0);
                w.Vm.ToolboxWidth.Should().Be(widened, "畳んだ幅 0 は残さない");
                w.Splitter.IsVisible.Should().BeFalse();

                w.Vm.IsToolboxVisible = true;
                DoEvents();
                w.PanelWidth.Should().Be(widened);

                for (var i = 0; i < 60; i++)
                {
                    w.Splitter.Focus();
                    w.Press(Key.Right);
                }

                w.PanelWidth.Should().Be(MainViewModel.MaxToolboxWidth);
                w.Vm.ToolboxWidth.Should().Be(MainViewModel.MaxToolboxWidth);
            }
        );

        // ---------------- 表示 ----------------

        yield return Row(
            "rows-are-virtualized",
            "500 テーブルでも、作る行の入れ物は見えている分だけ",
            w =>
            {
                w.Load(
                    new ErDiagram
                    {
                        Entities =
                        [
                            .. Enumerable
                                .Range(0, 500)
                                .Select(i => new Entity { TableName = $"Table{i:000}" }),
                        ],
                    }
                );
                w.Open(ToolboxTab.Tables);
                w.List.Items.Count.Should().Be(500);
                Descendants<ListBoxItem>(w.List).Count().Should().BeInRange(5, 100);

                w.Vm.OnEntityClicked(w.Entity("Table400"));
                DoEvents();
                w.Row("Table400").IsVisible.Should().BeTrue("選んだ行まで送る");
                Descendants<ListBoxItem>(w.List).Count().Should().BeInRange(5, 100);
            }
        );
        yield return Row(
            "table-row-shows-name-and-one-line-description",
            "テーブルの行は名前と 1 行に畳んだ説明を出し、説明が無ければ 1 段にする",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.RowTexts("Alpha").Should().Equal("Alpha");
                w.RowTexts("Bravo").Should().Equal("Bravo", "first second");
                w.Row("Alpha").ActualHeight.Should().BeLessThan(w.Row("Bravo").ActualHeight);
                w.VisibleTexts().Should().Contain(string.Format(Strings.DiagramList_Count, 3));
            }
        );
        yield return Row(
            "relationship-row-shows-kind-name-and-logical-mark",
            "リレーションの行は種別の記号・名前・論理の印を出し、変更に付いてくる",
            w =>
            {
                w.Open(ToolboxTab.Relationships);
                w.RowTexts("Alpha").Should().Equal("Alpha", "│─≪", "Bravo", "FK_Own");
                w.RowTexts("Bravo").Should().Equal("Bravo", "│─≪", "Charlie", "(FK_Charlie_Bravo)");

                var second = w.Vm.Relationships[1];
                second.IsLogical = true;
                second.Type = RelationshipType.OneToOne;
                DoEvents();
                w.RowTexts("Bravo")
                    .Should()
                    .Equal(
                        "Bravo",
                        "│─│",
                        "Charlie",
                        Strings.DiagramList_LogicalMark,
                        Strings.DiagramList_NoConstraintName
                    );

                second.Type = RelationshipType.ManyToMany;
                DoEvents();
                w.RowTexts("Bravo").Should().Contain("≫─≪");
            }
        );
        yield return Row(
            "empty-text-is-shown-when-nothing-matches",
            "一致する行が無いと、件数と空の文を出す",
            w =>
            {
                w.Open(ToolboxTab.Tables);
                w.Filter.Text = "nothing";
                DoEvents();

                w.VisibleTexts()
                    .Should()
                    .Contain(string.Format(Strings.DiagramList_FilteredCount, 0, 3))
                    .And.Contain(Strings.DiagramList_NoMatchingTables);
            }
        );
    }

    private static ScenarioRow<Action<ListWindow>> Row(
        string id,
        string description,
        Action<ListWindow> act
    ) => new(id, null, description, act);

    [Theory(
        DisplayName = "一覧の行・キー・絞り込みが実ウィンドウで決めたとおりに動き、一覧の選択は図の主選択と一致する"
    )]
    [MemberData(nameof(Ids))]
    public void Row_BehavesInRealWindow(string id) =>
        RunInIsolatedWindow(
            (vm, window) =>
            {
                using var input = PhysicalInputKeys.Isolate();
                var listWindow = new ListWindow(vm, window, input);
                listWindow.Load(Diagram());

                Table[id].Input(listWindow);

                DoEvents();
                listWindow.ShouldMirrorDiagramSelection();
            }
        );

    /// <summary>最初の幅で、3 つのタブの見出しと絞り込みの欄の案内が、どちらの言語でも切れずに出る</summary>
    /// <param name="culture">画面の言語</param>
    /// <param name="relationshipsHeader">その言語の「リレーション」の見出し（言語が切り替わったことの確かめ）</param>
    [Theory(
        DisplayName = "左のパネルの最初の幅に、3 つのタブの見出しと絞り込みの欄の案内が切れずに収まる"
    )]
    [InlineData("en", "Relationships")]
    [InlineData("ja", "リレーション")]
    public void Texts_FitMinimumWidth(string culture, string relationshipsHeader)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);

        try
        {
            RunInIsolatedWindow(
                (vm, window) =>
                {
                    vm.ToolboxTab = ToolboxTab.Relationships;
                    DoEvents();
                    var tabs = (TabControl)window.FindName("ToolboxTabControl")!;
                    var last = (TabItem)tabs.Items[2]!;
                    last.Header.Should().Be(relationshipsHeader);

                    tabs.ActualWidth.Should().BeLessThanOrEqualTo(MainViewModel.MinToolboxWidth);
                    last.TranslatePoint(new Point(last.ActualWidth, 0), tabs)
                        .X.Should()
                        .BeLessThanOrEqualTo(tabs.ActualWidth);

                    foreach (var tab in new[] { ToolboxTab.Tables, ToolboxTab.Relationships })
                    {
                        vm.ToolboxTab = tab;
                        window.UpdateLayout();
                        DoEvents();
                        var hint = Descendants<TextBlock>(tabs)
                            .Single(block => block is { Name: "Hint", IsVisible: true });
                        var full = new TextBlock
                        {
                            Text = hint.Text,
                            FontSize = hint.FontSize,
                            FontFamily = hint.FontFamily,
                        };
                        full.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                        full.DesiredSize.Width.Should()
                            .BeLessThanOrEqualTo(
                                hint.ActualWidth,
                                $"案内「{hint.Text}」が切れない"
                            );
                    }
                }
            );
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>行を選んでから Delete と Ctrl+A を流し、図・選択・履歴が変わらないことを表明する</summary>
    private static void AssertDestructiveKeysDoNothing(ListWindow w, ToolboxTab tab)
    {
        w.Open(tab);
        w.Click("Alpha");
        w.Vm.UndoRedo.Clear();
        var selections = w.RecordSelections();

        w.Press(Key.Delete);
        w.PressWithControl(Key.A);

        w.Vm.Entities.Should().HaveCount(3);
        w.Vm.Relationships.Should().HaveCount(2);
        w.Vm.UndoRedo.CanUndo.Should().BeFalse();
        selections.Should().BeEmpty();
        w.Vm.Entities.Count(entity => entity.IsSelected).Should().BeLessThanOrEqualTo(1);

        // 同じ流し方の Ctrl+A が、一覧の外では図の全部を選ぶこと（キーが窓へ届いていることの確かめ）
        w.FocusCanvas();
        w.PressWithControl(Key.A);
        w.Vm.Entities.Should().OnlyContain(entity => entity.IsSelected);
    }

    /// <summary>
    /// Alpha → Bravo（名前つき）→ Charlie（名前なし）の図
    /// </summary>
    private static ErDiagram Diagram()
    {
        var tables = new[] { "Alpha", "Bravo", "Charlie" }
            .Select(name => new Entity
            {
                TableName = name,
                Description = name == "Bravo" ? "first\r\nsecond" : string.Empty,
                Columns =
                {
                    new Column
                    {
                        Name = "Id",
                        DataType = "int",
                        IsPrimaryKey = true,
                        IsNullable = false,
                    },
                    new Column { Name = "ParentId", DataType = "int" },
                },
            })
            .ToList();
        var diagram = new ErDiagram { Entities = [.. tables] };

        for (var i = 0; i < 2; i++)
        {
            diagram.Relationships.Add(
                new Relationship
                {
                    SourceEntityId = tables[i].Id,
                    TargetEntityId = tables[i + 1].Id,
                    Type = RelationshipType.OneToMany,
                    ConstraintName = i == 0 ? "FK_Own" : null,
                    ColumnPairs =
                    {
                        new RelationshipColumnPair
                        {
                            SourceColumnId = tables[i].Columns[0].Id,
                            TargetColumnId = tables[i + 1].Columns[1].Id,
                        },
                    },
                }
            );
        }

        return diagram;
    }

    /// <summary>視覚ツリーの子孫を、上から順に並べる</summary>
    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);

            if (child is T found)
            {
                yield return found;
            }

            foreach (var descendant in Descendants<T>(child))
            {
                yield return descendant;
            }
        }
    }

    /// <summary>左のパネルの一覧を操作する、表示済みのウィンドウ</summary>
    /// <param name="vm">主 ViewModel</param>
    /// <param name="window">表示済みのウィンドウ</param>
    /// <param name="input">実際のボタンと修飾キーを混ぜないためのスコープ</param>
    private sealed class ListWindow(
        MainViewModel vm,
        MainWindow window,
        PhysicalInputKeys.Isolation input
    )
    {
        public MainViewModel Vm => vm;

        public MainWindow Window => window;

        public TabControl Tabs => Find<TabControl>("ToolboxTabControl");

        public Border Hint => Find<Border>("RelationshipModeHintPanel");

        public GridSplitter Splitter => Find<GridSplitter>("ToolboxSplitter");

        public double PanelWidth => Find<ColumnDefinition>("ToolboxColumnDefinition").ActualWidth;

        /// <summary>開いているタブの一覧</summary>
        public ListBox List =>
            Find<ListBox>(
                vm.ToolboxTab == ToolboxTab.Relationships ? "RelationshipListBox" : "TableListBox"
            );

        /// <summary>開いているタブの絞り込みの欄</summary>
        public TextBox Filter => Descendants<TextBox>(Tabs).Single();

        private ScrollViewer Canvas => Find<ScrollViewer>("DiagramScrollViewer");

        /// <summary>キャンバスの表示の左上</summary>
        public Point ScrollOffset => new(Canvas.HorizontalOffset, Canvas.VerticalOffset);

        /// <summary>図を差し替え、Bravo と Charlie を、端まで送らずに中央へ寄せられる所へ離して置く</summary>
        public void Load(ErDiagram diagram)
        {
            vm.ReplaceDiagramFromModule(diagram);

            if (vm.Entities.FirstOrDefault(entity => entity.TableName == "Charlie") is { } charlie)
            {
                // いちばん外の Alpha がキャンバスを広げる（端の表は、スクロールの端で止まって中央に来ない）
                (vm.Entities[0].X, vm.Entities[0].Y) = (3600, 2600);
                (vm.Entities[1].X, vm.Entities[1].Y) = (2600, 1700);
                (charlie.X, charlie.Y) = (2000, 1500);
            }

            DoEvents();
        }

        public void Open(ToolboxTab tab)
        {
            vm.ToolboxTab = tab;
            window.UpdateLayout();
            DoEvents();
        }

        public EntityViewModel Entity(string name) =>
            vm.Entities.Single(entity => entity.TableName == name);

        public Point Center(string name)
        {
            var entity = Entity(name);

            return new Point(entity.X + entity.Width / 2, entity.Y + entity.DisplayHeight / 2);
        }

        /// <summary>テーブルの名前か、リレーションの親の名前がこの行の入れ物</summary>
        public ListBoxItem Row(string name)
        {
            var item = List.Items.Cast<object>().Single(row => NameOf(row) == name);

            return List
                .ItemContainerGenerator.ContainerFromItem(item)
                .Should()
                .BeOfType<ListBoxItem>($"「{name}」の行が見える所にある")
                .Which;
        }

        /// <summary>行に見えている文字（上から順）</summary>
        public IEnumerable<string> RowTexts(string name) => VisibleTextsIn(Row(name));

        /// <summary>左のパネルに見えている文字</summary>
        public IEnumerable<string> VisibleTexts() => VisibleTextsIn(Tabs);

        public Color RowColor(string name) =>
            ((SolidColorBrush)Descendants<Border>(Row(name)).First().Background).Color;

        public Button ClearButton() =>
            Descendants<Button>(Tabs).Single(button => Equals(button.Content, "×"));

        /// <summary>キーボードのフォーカスがある行（行でなければ失敗）</summary>
        public object FocusedRow() =>
            Keyboard.FocusedElement.Should().BeOfType<ListBoxItem>().Which.DataContext;

        /// <summary>図の主選択が変わるたびに、変わったプロパティの名前を足す一覧</summary>
        public List<string> RecordSelections()
        {
            var changes = new List<string>();
            vm.PropertyChanged += (_, e) =>
            {
                if (
                    e.PropertyName
                    is nameof(MainViewModel.SelectedEntity)
                        or nameof(MainViewModel.SelectedRelationship)
                )
                {
                    changes.Add(e.PropertyName);
                }
            };

            return changes;
        }

        /// <summary>行の文字の上で左ボタンを押して離す（トンネルとバブルを、製品と同じ順に流す）</summary>
        public void Click(string name)
        {
            input.WaitAndPin();
            UIElement target = Descendants<TextBlock>(Row(name)).First();
            var preview = MouseArgs(Mouse.PreviewMouseDownEvent);
            target.RaiseEvent(preview);

            if (!preview.Handled)
            {
                target.RaiseEvent(MouseArgs(Mouse.MouseDownEvent));
            }

            target.RaiseEvent(MouseArgs(Mouse.PreviewMouseUpEvent));
            target.RaiseEvent(MouseArgs(Mouse.MouseUpEvent));
            Mouse.Capture(null);
            DoEvents();
        }

        public void Press(Key key)
        {
            input.WaitAndPin();
            Send(key, Keyboard.PreviewKeyDownEvent);
            input.Pin();
            Send(key, Keyboard.PreviewKeyUpEvent);
            DoEvents();
        }

        /// <summary>キーを押し続ける（間に画面の処理を挟まず、続けて押す）</summary>
        public void Hold(Key key, int times)
        {
            input.WaitAndPin();

            for (var i = 0; i < times; i++)
            {
                Send(key, Keyboard.PreviewKeyDownEvent);
            }

            input.Pin();
            Send(key, Keyboard.PreviewKeyUpEvent);
            DoEvents();
        }

        public void PressWithControl(Key key)
        {
            input.WaitAndPin();
            PinnedInputKeyState.SetForTests(0xA2, down: true);
            Keyboard.Modifiers.Should().Be(ModifierKeys.Control);
            Send(key, Keyboard.PreviewKeyDownEvent);
            Send(key, Keyboard.PreviewKeyUpEvent);
            input.Pin();
            DoEvents();
        }

        /// <summary>キーを押している間にパン待機になったかを返し、離す</summary>
        public bool PressAndCheckPan(Key key)
        {
            input.WaitAndPin();
            Send(key, Keyboard.PreviewKeyDownEvent);
            var isPanActive = CanvasViewportBehavior.IsPanActive;
            input.Pin();
            Send(key, Keyboard.PreviewKeyUpEvent);
            DoEvents();

            return isPanActive;
        }

        /// <summary>プロパティパネルのテーブル名の欄に打ち、確定させずに残す</summary>
        public void TypeTableName(string text)
        {
            var box = Descendants<TextBox>(window)
                .Single(candidate =>
                    BindingOperations.GetBinding(candidate, TextBox.TextProperty)?.Path.Path
                    == "SelectedEntity.TableName"
                );
            box.Focus();
            box.Text = text;
            DoEvents();
            vm.SelectedEntity!.TableName.Should().NotBe(text, "まだ確定していない");
        }

        public void FocusCanvas()
        {
            Canvas.Focus().Should().BeTrue();
            DoEvents();
        }

        public void ScrollAway()
        {
            Canvas.ScrollToHorizontalOffset(0);
            Canvas.ScrollToVerticalOffset(0);
            DoEvents();
        }

        /// <summary>点（論理座標）がキャンバスの表示の中央にあることを表明する</summary>
        public void ShouldBeCentered(Point point)
        {
            var center = new Point(
                (Canvas.HorizontalOffset + Canvas.ViewportWidth / 2) / vm.ZoomLevel,
                (Canvas.VerticalOffset + Canvas.ViewportHeight / 2) / vm.ZoomLevel
            );

            center.X.Should().BeApproximately(point.X, 1);
            center.Y.Should().BeApproximately(point.Y, 1);
        }

        /// <summary>見えている一覧の選択が、図の主選択と一致することを表明する</summary>
        public void ShouldMirrorDiagramSelection()
        {
            if (!vm.IsToolboxVisible || vm.ToolboxTab == ToolboxTab.Tools)
            {
                return;
            }

            object? expected =
                vm.ToolboxTab == ToolboxTab.Tables
                    ? vm.TableListItems.SingleOrDefault(entity => entity == vm.SelectedEntity)
                    : vm.RelationshipListItems.SingleOrDefault(row =>
                        row.Relationship == vm.SelectedRelationship
                    );
            List.SelectedItem.Should().BeSameAs(expected);
        }

        private T Find<T>(string name) => (T)window.FindName(name)!;

        private static string NameOf(object row) =>
            row is EntityViewModel entity
                ? entity.TableName
                : ((RelationshipListItem)row).Relationship.Source.TableName;

        private static IEnumerable<string> VisibleTextsIn(DependencyObject root) =>
            Descendants<TextBlock>(root)
                .Where(block => block is { IsVisible: true, Text.Length: > 0 })
                .Select(block => block.Text);

        private static MouseButtonEventArgs MouseArgs(RoutedEvent routedEvent) =>
            new(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = routedEvent };

        private void Send(Key key, RoutedEvent routedEvent) =>
            InputManager.Current.ProcessInput(
                new KeyEventArgs(
                    Keyboard.PrimaryDevice,
                    PresentationSource.FromVisual(window)!,
                    0,
                    key
                )
                {
                    RoutedEvent = routedEvent,
                }
            );
    }
}
