using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using AwesomeAssertions;
using QuickER.CodeGen.UI;
using QuickER.Model;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.CodeGen.UI;

/// <summary>
/// <see cref="QueryDefinitionDialog" /> の BAML 読み込み（InitializeComponent）とグループ化配線が
/// 例外を投げないことを検証する（XAML の StaticResource / RelativeSource 参照漏れの回帰防止）
/// </summary>
public class QueryDefinitionDialogViewTests
{
    /// <summary>STA スレッド上でダイアログを構築し、InitializeComponent が例外を投げないことを検証する</summary>
    [Fact(DisplayName = "QueryDefinitionDialog の InitializeComponent が例外を投げない")]
    public void InitializeComponent_DoesNotThrow()
    {
        WpfApplicationTestSupport.RunSta(() =>
        {
            var entity = new Entity { TableName = "Order" };
            entity.Columns.Add(new Column { Name = "CustomerId", DataType = "int" });
            var diagram = new ErDiagram
            {
                Entities = { entity },
                Queries =
                {
                    new QueryDefinition { EntityId = entity.Id, Name = "GetByCustomer" },
                },
            };

            var viewModel = new QueryDefinitionDialogViewModel(diagram);

            // BAML ロードは並列テストと競合しないよう直列化する
            var dialog = WpfApplicationTestSupport.LoadXamlComponent(() =>
                new QueryDefinitionDialog(viewModel)
            );

            dialog.ViewModel.Should().BeSameAs(viewModel);
        });
    }

    /// <summary>
    /// クエリ未選択時は右ペインのフォーム（ScrollViewer）が非表示になり、選択すると表示されることを検証する
    /// </summary>
    /// <remarks>
    /// XAML の DataTrigger（SelectedQuery = null → Collapsed）による配線のため、VM テストでは守れない。
    /// ビジュアルツリーを実体化して Visibility の解決値を確認する（空フォームへの入力を防ぐ回帰テスト）。
    /// </remarks>
    [Fact(DisplayName = "クエリ未選択時は右ペインのフォームが非表示になる")]
    public void FormPane_IsCollapsed_WhenNoQuerySelected()
    {
        WpfApplicationTestSupport.RunSta(() =>
        {
            var entity = new Entity { TableName = "Order" };
            entity.Columns.Add(new Column { Name = "CustomerId", DataType = "int" });
            // クエリ 0 件で開く＝初期状態は未選択
            var diagram = new ErDiagram { Entities = { entity } };

            var viewModel = new QueryDefinitionDialogViewModel(diagram);
            // BAML ロードは並列テストと競合しないよう直列化する
            var dialog = WpfApplicationTestSupport.LoadXamlComponent(() =>
                new QueryDefinitionDialog(viewModel)
            );

            // Window を Show せずに検証するため論理ツリーから探す（DataTrigger の Style は
            // DataContext 設定済みなら描画なしでも評価される）
            var formPane = FindFormScrollViewer(dialog);
            formPane.Should().NotBeNull("右ペインのフォーム ScrollViewer が存在する前提");

            viewModel.SelectedQuery.Should().BeNull("クエリ 0 件で開いたため未選択");
            formPane!.Visibility.Should().Be(Visibility.Collapsed, "未選択時はフォームを隠す");

            // クエリを追加すると自動選択され、フォームが表示される（DataBind 優先度の反映を待つ）
            viewModel.AddQueryCommand.Execute(null);
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                () => { },
                System.Windows.Threading.DispatcherPriority.DataBind
            );

            viewModel.SelectedQuery.Should().NotBeNull();
            formPane.Visibility.Should().Be(Visibility.Visible, "選択中はフォームを表示する");
        });
    }

    /// <summary>欄の表示の行（実装方式・戻り形と、欄の AutomationId ごとの表示されるか）</summary>
    public sealed record FieldVisibilityRow(
        QueryImplementationKind Implementation,
        QueryReturnShape Returns,
        IReadOnlyDictionary<string, bool> Shown
    );

    private const string OrderByField = "QueryField_OrderBy";
    private const string IncludeField = "QueryField_Include";
    private const string IncludeGraphField = "QueryField_IncludeGraph";
    private const string PagingField = "QueryField_Paging";
    private const string ProjectionField = "QueryField_Projection";
    private const string ScalarTypeField = "QueryField_ScalarType";
    private const string OmitWhenField = "QueryField_ParamOmitWhen";
    private const string AllowNullField = "QueryField_ParamAllowNull";

    /// <summary>欄ごとの表示されるかを、並び順・Include・ページング・射影・スカラーの型・省略の印・null を許すの順に受けて行を作る</summary>
    private static FieldVisibilityRow Shape(
        QueryImplementationKind implementation,
        QueryReturnShape returns,
        bool orderBy,
        bool include,
        bool paging,
        bool projection,
        bool scalarType,
        bool omitWhen,
        bool allowNull
    ) =>
        new(
            implementation,
            returns,
            new Dictionary<string, bool>
            {
                [OrderByField] = orderBy,
                [IncludeField] = include,
                [IncludeGraphField] = include,
                [PagingField] = paging,
                [ProjectionField] = projection,
                [ScalarTypeField] = scalarType,
                [OmitWhenField] = omitWhen,
                [AllowNullField] = allowNull,
            }
        );

    /// <summary>
    /// 欄の表示の行（どの 2 つの欄の組も、表示が食い違う行を 1 つ以上持つ）
    /// </summary>
    /// <remarks>
    /// 期待は <c>src/QuickER.CodeGen.UI/CLAUDE.md</c>「クエリ定義ダイアログの欄の表示と書き出し」の表示の条件を
    /// 値で書いたもので、VM の表示の印を読まない（束縛の取り違えを、同じ印から期待を作って見逃さないため）。
    /// 簡易 DSL の件数は、並び順・Include を簡易 DSL かどうか（<c>IsDslImplementation</c>）に結んだ取り違えを分ける。
    /// </remarks>
    private static readonly Dictionary<string, FieldVisibilityRow> FieldVisibilityRows = new()
    {
        ["dsl-list"] = Shape(
            QueryImplementationKind.Dsl,
            QueryReturnShape.List,
            orderBy: true,
            include: true,
            paging: true,
            projection: false,
            scalarType: false,
            omitWhen: true,
            allowNull: false
        ),
        ["dsl-single"] = Shape(
            QueryImplementationKind.Dsl,
            QueryReturnShape.Single,
            orderBy: true,
            include: true,
            paging: false,
            projection: false,
            scalarType: false,
            omitWhen: true,
            allowNull: false
        ),
        ["dsl-count"] = Shape(
            QueryImplementationKind.Dsl,
            QueryReturnShape.Count,
            orderBy: false,
            include: false,
            paging: false,
            projection: false,
            scalarType: false,
            omitWhen: true,
            allowNull: false
        ),
        ["dsl-projection"] = Shape(
            QueryImplementationKind.Dsl,
            QueryReturnShape.Projection,
            orderBy: true,
            include: false,
            paging: true,
            projection: true,
            scalarType: false,
            omitWhen: true,
            allowNull: false
        ),
        ["manual-list"] = Shape(
            QueryImplementationKind.Manual,
            QueryReturnShape.List,
            orderBy: false,
            include: false,
            paging: true,
            projection: false,
            scalarType: false,
            omitWhen: false,
            allowNull: true
        ),
        ["sql-count"] = Shape(
            QueryImplementationKind.Sql,
            QueryReturnShape.Count,
            orderBy: false,
            include: false,
            paging: false,
            projection: false,
            scalarType: false,
            omitWhen: false,
            allowNull: true
        ),
        ["sql-scalar"] = Shape(
            QueryImplementationKind.Sql,
            QueryReturnShape.Scalar,
            orderBy: false,
            include: false,
            paging: false,
            projection: false,
            scalarType: true,
            omitWhen: false,
            allowNull: true
        ),
    };

    /// <summary>欄の表示の行の Id</summary>
    public static TheoryData<string> FieldVisibilityRowIds => new(FieldVisibilityRows.Keys);

    /// <summary>
    /// 実装方式 × 戻り形の行ごとに、並び順・Include・ページング・射影・スカラーの型・省略の印・null を許すの
    /// 各欄の解決した Visibility が、その形で使える欄だけ Visible になることを検証する
    /// </summary>
    /// <remarks>
    /// <para>
    /// 欄の表示は XAML の Visibility の束縛で決まり、VM の表示の印のテスト
    /// （<c>QueryItemViewModelTests.Fields_ShownAndWrittenOnlyWhenUsable</c>）は束縛の取り違え
    /// （Include のカードをページングの印に結ぶなど）を見ない。
    /// </para>
    /// <para>
    /// 欄はフォームの DataTemplate とパラメータの行の DataTemplate の中にあるので、ダイアログを画面外・
    /// 非アクティブで表示してテンプレートを展開し、ビジュアルツリーから AutomationId で引く。
    /// 欄の要素がちょうど 1 つ見つかることも表明する（AutomationId を外すと赤）。
    /// </para>
    /// </remarks>
    [Theory(DisplayName = "クエリ定義ダイアログの欄はその形で使えるときだけ表示する")]
    [MemberData(nameof(FieldVisibilityRowIds))]
    public void Fields_AreVisibleOnlyWhenUsable(string id)
    {
        var row = FieldVisibilityRows[id];

        WpfApplicationTestSupport.RunSta(() =>
        {
            var entity = new Entity { TableName = "Order" };
            var customer = new Column { Name = "CustomerId", DataType = "int" };
            entity.Columns.Add(customer);
            var query = new QueryDefinition
            {
                EntityId = entity.Id,
                Name = "Search",
                Implementation = row.Implementation,
                Returns = row.Returns,
                Parameters =
                {
                    new QueryParameter { Name = "customerId", SourceColumnId = customer.Id },
                },
            };

            if (row.Implementation == QueryImplementationKind.Dsl)
            {
                query.Condition = "CustomerId = @customerId";
            }

            if (row.Implementation == QueryImplementationKind.Sql)
            {
                query.Sql["sqlserver"] =
                    "SELECT COUNT(*) FROM [Order] WHERE [CustomerId] = @customerId";
            }

            if (row.Returns == QueryReturnShape.Scalar)
            {
                query.ScalarType = "int";
            }

            var diagram = new ErDiagram { Entities = { entity }, Queries = { query } };
            var viewModel = new QueryDefinitionDialogViewModel(diagram);
            viewModel.SelectedQuery.Should().NotBeNull("クエリ 1 件で開くと先頭が選ばれる前提");

            // BAML ロードは並列テストと競合しないよう直列化する
            var dialog = WpfApplicationTestSupport.LoadXamlComponent(() =>
                new QueryDefinitionDialog(viewModel)
            );
            // 画面外・非アクティブで表示する（テンプレートの展開のため。フォーカスには触らない）
            dialog.WindowStartupLocation = WindowStartupLocation.Manual;
            dialog.Left = -4000;
            dialog.Top = -4000;
            dialog.ShowActivated = false;
            dialog.ShowInTaskbar = false;
            dialog.Show();

            try
            {
                dialog.UpdateLayout();
                WpfApplicationTestSupport.DoEvents();

                var problems = new List<string>();

                foreach (var (automationId, shown) in row.Shown)
                {
                    var found = FindByAutomationId(dialog, automationId);

                    if (found.Count != 1)
                    {
                        problems.Add($"{automationId}: {found.Count} 個見つかった（1 個の前提）");
                        continue;
                    }

                    var expected = shown ? Visibility.Visible : Visibility.Collapsed;

                    if (EffectiveVisibility(found[0], dialog) != expected)
                    {
                        problems.Add(
                            $"{automationId}: {EffectiveVisibility(found[0], dialog)}（期待は {expected}）"
                        );
                    }
                }

                problems.Should().BeEmpty($"行 {id} の欄の表示");
            }
            finally
            {
                dialog.Close();
            }
        });
    }

    /// <summary>ビジュアルツリーから AutomationId の一致する要素を全部探す</summary>
    private static List<UIElement> FindByAutomationId(DependencyObject root, string automationId)
    {
        var found = new List<UIElement>();
        var pending = new Stack<DependencyObject>();
        pending.Push(root);

        while (pending.Count > 0)
        {
            var current = pending.Pop();

            if (
                current is UIElement element
                && AutomationProperties.GetAutomationId(element) == automationId
            )
            {
                found.Add(element);
            }

            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(current); i++)
            {
                pending.Push(VisualTreeHelper.GetChild(current, i));
            }
        }

        return found;
    }

    /// <summary>要素が画面に出るときの Visibility（要素とダイアログまでの祖先のどれかが Visible でなければ、その値）</summary>
    /// <remarks>
    /// <para>
    /// 欄の中に置いた要素（Include のカードの中の IncludeGraph の印）は、自分の Visibility を持たずにカードの表示に従う。
    /// 祖先まで見ないと、印をカードの外へ出す取り違えを見逃す。
    /// </para>
    /// </remarks>
    private static Visibility EffectiveVisibility(UIElement element, DependencyObject root)
    {
        for (
            DependencyObject? current = element;
            current is not null;
            current = VisualTreeHelper.GetParent(current)
        )
        {
            if (current is UIElement ancestor && ancestor.Visibility != Visibility.Visible)
            {
                return ancestor.Visibility;
            }

            if (ReferenceEquals(current, root))
            {
                break;
            }
        }

        return Visibility.Visible;
    }

    /// <summary>右ペインのフォーム ScrollViewer（ContentControl を子に持つもの）を論理ツリーから探す</summary>
    private static ScrollViewer? FindFormScrollViewer(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is ScrollViewer viewer && viewer.Content is ContentControl)
            {
                return viewer;
            }

            if (
                child is DependencyObject dependency
                && FindFormScrollViewer(dependency) is { } found
            )
            {
                return found;
            }
        }

        return null;
    }
}
