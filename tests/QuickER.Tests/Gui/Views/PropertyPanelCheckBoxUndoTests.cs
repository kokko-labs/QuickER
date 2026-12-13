using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using AwesomeAssertions;
using QuickER.Model;
using QuickER.Services;
using QuickER.Tests.Gui.UndoRedo;
using QuickER.ViewModels;
using static QuickER.Tests.TestSupport.WpfApplicationTestSupport;

namespace QuickER.Tests.Gui.Views;

/// <summary>
/// プロパティパネルのチェックボックス（列一覧の NULL・リレーションと一意制約の論理の印・リレーションのグラフ保存の対象にしない印）を切り替えると、実ウィンドウの束縛を
/// 通って ViewModel へ届き、履歴に 1 件積まれ、Undo 1 回で元へ戻り Redo でまた変わることと、論理のリレーションの線が
/// キャンバスで破線になることを検証するテストクラス
/// </summary>
/// <remarks>
/// <para>
/// ViewModel 単体のテスト（<see cref="TrackedPropertyUndoExhaustiveTests"/>）では、XAML の束縛の
/// <c>Mode</c>・<c>UpdateSourceTrigger</c>・束縛先の名前の誤りを捕まえられない。WPF は解決できない束縛を無言で捨てるので、
/// 実ウィンドウを表示して、チェックボックスを切り替えるところから確かめる。
/// </para>
/// <para>
/// キャンバスの線の破線（<see cref="RelationshipViewModel.IsLineDashed"/> の DataTrigger）も XAML だけが持つので、
/// リレーションの行は切り替えの前後と Undo / Redo の後に、線本体か自己参照のループの <c>StrokeDashArray</c> を見る。
/// </para>
/// <para>
/// チェックボックスの <see cref="ToggleButton.IsChecked"/> をコードから切り替えるだけで、キーボードフォーカスも
/// キー入力も使わない（ウィンドウは画面外・非アクティブで表示する）ので、アクティブ化に左右されず、
/// <see cref="TestSupport.WindowActivationTestCollection"/> には入れない。
/// </para>
/// </remarks>
public class PropertyPanelCheckBoxUndoTests
{
    /// <summary>
    /// チェックボックス 1 つの行（選び方・チェックボックスの探し方・ViewModel の値・画面の線の表明）
    /// </summary>
    /// <param name="Id">行の名前</param>
    /// <param name="Select">チェックボックスを出す要素を選ぶ</param>
    /// <param name="Find">チェックボックスを取り出す</param>
    /// <param name="Read">チェックボックスに結んだ ViewModel の値を読む</param>
    /// <param name="AssertCanvas">ViewModel の値に対するキャンバスの表明（無ければ null）</param>
    /// <param name="AfterRedo">Redo の後に流す追加の表明（無ければ null）</param>
    public sealed record CheckBoxRow(
        string Id,
        Action<MainViewModel> Select,
        Func<MainWindow, MainViewModel, CheckBox> Find,
        Func<MainViewModel, bool> Read,
        Action<MainWindow, MainViewModel, bool>? AssertCanvas,
        Action<MainWindow, MainViewModel, CheckBox>? AfterRedo = null
    )
    {
        public override string ToString() => Id;
    }

    /// <summary>チェックボックスの行（列一覧の NULL・リレーションの論理の印〔線と自己参照のループ〕・リレーションのグラフ保存の対象にしない印・一意制約の論理の印・テーブルの同期の対象にしない印）</summary>
    public static TheoryData<CheckBoxRow> Rows =>
        new()
        {
            new CheckBoxRow(
                "column-nullable",
                vm => vm.SelectedEntity = Orders(vm),
                (window, vm) => FindNullableCheckBox(window, Memo(vm)),
                vm => Memo(vm).IsNullable,
                null
            ),
            new CheckBoxRow(
                "relationship-logical",
                vm => vm.SelectedRelationship = vm.Relationships[0],
                (window, _) => (CheckBox)window.FindName("RelationshipIsLogicalCheckBox")!,
                vm => vm.Relationships[0].IsLogical,
                (window, vm, dashed) =>
                {
                    AssertDash<Line>(window, vm.Relationships[0], dashed);
                    AssertKeyMark(window, OrdersColumn(vm, "CustomerId"), dashed);
                }
            ),
            new CheckBoxRow(
                "relationship-logical-self-loop",
                vm => vm.SelectedRelationship = vm.Relationships[1],
                (window, _) => (CheckBox)window.FindName("RelationshipIsLogicalCheckBox")!,
                vm => vm.Relationships[1].IsLogical,
                (window, vm, dashed) =>
                {
                    AssertDash<Ellipse>(window, vm.Relationships[1], dashed);
                    AssertKeyMark(window, OrdersColumn(vm, "ParentId"), dashed);
                }
            ),
            new CheckBoxRow(
                "relationship-exclude-from-graph-save",
                vm => vm.SelectedRelationship = vm.Relationships[0],
                (window, _) =>
                    (CheckBox)window.FindName("RelationshipExcludeFromGraphSaveCheckBox")!,
                vm => vm.Relationships[0].ExcludeFromGraphSave,
                // グラフ保存の対象にしない印は線の形を変えない（破線は論理の印だけ）
                (window, vm, _) => AssertDash<Line>(window, vm.Relationships[0], false),
                // 多対多に変えると印を付けられない（チェックボックスが無効になる）
                (window, vm, checkBox) =>
                {
                    vm.Relationships[0].Type = RelationshipType.ManyToMany;
                    window.UpdateLayout();
                    DoEvents();
                    checkBox.IsEnabled.Should().BeFalse("多対多のリレーションには印を付けられない");
                }
            ),
            new CheckBoxRow(
                "unique-constraint-logical",
                vm => vm.SelectedEntity = Orders(vm),
                (window, _) => FindUniqueConstraintCheckBox(window),
                vm => Orders(vm).UniqueConstraints[0].IsLogical,
                (window, vm, logical) => AssertKeyMark(window, Memo(vm), logical)
            ),
            new CheckBoxRow(
                "entity-exclude-from-sync",
                vm => vm.SelectedEntity = Orders(vm),
                (window, _) => (CheckBox)window.FindName("EntityExcludeFromSyncCheckBox")!,
                vm => Orders(vm).ExcludeFromSync,
                null
            ),
        };

    [Theory(
        DisplayName = "プロパティパネルのチェックボックスを切り替えると、履歴が 1 件積まれ、Undo 1 回で戻り、Redo でまた変わる"
    )]
    [MemberData(nameof(Rows))]
    public void CheckBox_Toggle_IsOneUndoEntry(CheckBoxRow row) =>
        UndoKnownFailures.Run(
            $"{nameof(CheckBox_Toggle_IsOneUndoEntry)}|{row.Id}",
            () =>
                RunInIsolatedWindow(
                    (vm, window) =>
                    {
                        vm.ReplaceDiagramFromModule(CreateDiagram());
                        row.Select(vm);
                        window.UpdateLayout();
                        DoEvents();

                        var initial = row.Read(vm);
                        var generation = vm.UndoRedo.ChangeGeneration;

                        var checkBox = row.Find(window, vm);
                        checkBox.IsChecked.Should().Be(initial, "束縛が現在の値を表示している");
                        row.AssertCanvas?.Invoke(window, vm, initial);

                        checkBox.IsChecked = !initial;
                        DoEvents();

                        row.Read(vm)
                            .Should()
                            .Be(!initial, "チェックボックスの操作が ViewModel へ届く");
                        vm.UndoRedo.CanUndo.Should().BeTrue("切り替えが履歴に積まれる");
                        vm.UndoRedo.ChangeGeneration.Should().BeGreaterThan(generation);
                        row.AssertCanvas?.Invoke(window, vm, !initial);

                        vm.UndoCommand.Execute(null);
                        DoEvents();

                        row.Read(vm).Should().Be(initial, "Undo 1 回で元に戻る");
                        checkBox.IsChecked.Should().Be(initial, "画面のチェックボックスも元に戻る");
                        vm.UndoRedo.CanUndo.Should().BeFalse("履歴は 1 件だけ");
                        row.AssertCanvas?.Invoke(window, vm, initial);

                        vm.RedoCommand.Execute(null);
                        DoEvents();

                        row.Read(vm).Should().Be(!initial, "Redo でまた変わる");
                        checkBox.IsChecked.Should().Be(!initial);
                        row.AssertCanvas?.Invoke(window, vm, !initial);
                        row.AfterRedo?.Invoke(window, vm, checkBox);
                    }
                )
        );

    /// <summary>
    /// 顧客 Customers・注文 Orders（説明の列 Memo に一意制約）と、Customers → Orders のリレーション・Orders の自己参照の図
    /// </summary>
    private static ErDiagram CreateDiagram()
    {
        var customers = new Entity
        {
            TableName = "Customers",
            Columns =
            {
                new Column
                {
                    Name = "Id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
            },
        };
        var orders = new Entity
        {
            TableName = "Orders",
            Columns =
            {
                new Column
                {
                    Name = "Id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Name = "Memo",
                    DataType = "nvarchar(50)",
                    IsNullable = true,
                },
                new Column
                {
                    Name = "CustomerId",
                    DataType = "int",
                    IsNullable = false,
                },
                new Column
                {
                    Name = "ParentId",
                    DataType = "int",
                    IsNullable = true,
                },
            },
        };
        orders.UniqueConstraints.Add(new UniqueConstraint { ColumnIds = { orders.Columns[1].Id } });

        return new ErDiagram
        {
            Entities = { customers, orders },
            Relationships =
            {
                new Relationship
                {
                    SourceEntityId = customers.Id,
                    TargetEntityId = orders.Id,
                    ColumnPairs = [new(customers.Columns[0].Id, orders.Columns[2].Id)],
                },
                new Relationship
                {
                    SourceEntityId = orders.Id,
                    TargetEntityId = orders.Id,
                    ColumnPairs = [new(orders.Columns[0].Id, orders.Columns[3].Id)],
                },
            },
        };
    }

    private static EntityViewModel Orders(MainViewModel vm) =>
        vm.Entities.Single(entity => entity.TableName == "Orders");

    private static ColumnViewModel Memo(MainViewModel vm) => OrdersColumn(vm, "Memo");

    private static ColumnViewModel OrdersColumn(MainViewModel vm, string name) =>
        Orders(vm).Columns.Single(column => column.Name == name);

    /// <summary>
    /// キャンバスのカードの列のキー標識（下線を束縛した TextBlock）の装いを表明する（論理なら標識の破線の下線と論理のツールチップ・本物なら無し）
    /// </summary>
    private static void AssertKeyMark(MainWindow window, ColumnViewModel column, bool logical)
    {
        window.UpdateLayout();
        DoEvents();

        var keyMark = FindDescendants<TextBlock>(window)
            .Single(candidate =>
                ReferenceEquals(candidate.DataContext, column)
                && BindingOperations.GetBindingExpression(
                    candidate,
                    TextBlock.TextDecorationsProperty
                )
                    is not null
            );

        keyMark.Text.Should().Be(column.KeyMarkText);

        if (logical)
        {
            keyMark
                .TextDecorations.Should()
                .BeSameAs(ColumnKeyMarkPalette.GetTextDecorations(column.KeyMark, isLogical: true));
            keyMark.ToolTip.Should().Be(column.KeyMarkToolTip).And.NotBeNull();
        }
        else
        {
            keyMark.TextDecorations.Should().BeNullOrEmpty("本物の制約の標識は下線を引かない");
            keyMark.ToolTip.Should().BeNull();
        }
    }

    /// <summary>
    /// キャンバスのリレーションの見える線（当たり判定の透明な線を除く）の破線を表明する（破線なら <see cref="RelationLineDash"/> の並び・実線なら空）
    /// </summary>
    private static void AssertDash<TShape>(
        MainWindow window,
        RelationshipViewModel relationship,
        bool dashed
    )
        where TShape : Shape
    {
        window.UpdateLayout();
        DoEvents();

        var shape = FindDescendants<TShape>(window)
            .Single(candidate =>
                ReferenceEquals(candidate.DataContext, relationship) && !candidate.IsHitTestVisible
            );

        if (dashed)
        {
            shape.StrokeDashArray.Should().Equal(RelationLineDash.StrokeDashArray);
        }
        else
        {
            shape.StrokeDashArray.Should().BeEmpty("本物のリレーションは実線");
        }
    }

    /// <summary>列一覧から、指定した列の NULL のチェックボックスを取り出す</summary>
    private static CheckBox FindNullableCheckBox(MainWindow window, ColumnViewModel column)
    {
        var dataGrid = (DataGrid)window.FindName("ColumnsDataGrid")!;
        var nullColumn = dataGrid.Columns.Single(c => c.Header is "NULL");

        // 行のセルが実体化されるまでレイアウトを回す
        dataGrid.UpdateLayout();
        DoEvents();
        dataGrid.ScrollIntoView(column);
        dataGrid.UpdateLayout();
        DoEvents();

        var content = nullColumn.GetCellContent(column);
        content.Should().NotBeNull("列一覧の NULL 列のセルが実体化されている");

        return FindDescendants<CheckBox>(content!).FirstOrDefault()
            ?? throw new InvalidOperationException("NULL 列のセルにチェックボックスが無い");
    }

    /// <summary>UNIQUE 制約カードの 1 つ目の制約から、論理の印のチェックボックスを取り出す</summary>
    private static CheckBox FindUniqueConstraintCheckBox(MainWindow window)
    {
        var items = (ItemsControl)window.FindName("UniqueConstraintsItems")!;
        var container = (FrameworkElement)items.ItemContainerGenerator.ContainerFromIndex(0)!;
        container.UpdateLayout();

        return FindDescendants<CheckBox>(container).Single();
    }

    /// <summary>ビジュアルツリーを深さ優先で辿り、指定型の子孫を列挙する（自分自身を含む）</summary>
    private static IEnumerable<T> FindDescendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        if (root is T self)
        {
            yield return self;
        }

        var count = VisualTreeHelper.GetChildrenCount(root);

        for (var i = 0; i < count; i++)
        {
            foreach (var descendant in FindDescendants<T>(VisualTreeHelper.GetChild(root, i)))
            {
                yield return descendant;
            }
        }
    }
}
