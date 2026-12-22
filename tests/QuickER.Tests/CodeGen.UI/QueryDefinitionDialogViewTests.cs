using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using AwesomeAssertions;
using QuickER.CodeGen.UI;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.Oracle;
using QuickER.Provider.PostgreSql;
using QuickER.Provider.Sqlite;
using QuickER.Provider.SqlServer;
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
    /// クエリ未選択時は右ペインのフォーム（ScrollViewer）が非表示になり、追加した作成中のクエリは表示されることを検証する
    /// </summary>
    /// <remarks>
    /// XAML の DataTrigger（EditingQuery = null → Collapsed）による配線のため、VM テストでは守れない。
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

            // 追加すると、一覧に出さない作成中のクエリがフォームに出る（DataBind 優先度の反映を待つ）
            viewModel.AddQueryCommand.Execute(null);
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                () => { },
                System.Windows.Threading.DispatcherPriority.DataBind
            );

            viewModel.SelectedQuery.Should().BeNull("作成中のクエリは一覧で選ばない");
            viewModel.EditingQuery.Should().BeSameAs(viewModel.DraftQuery);
            formPane.Visibility.Should().Be(Visibility.Visible, "作成中のクエリはフォームに出す");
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

    /// <summary>選択の欄の幅の行の表（Id → 欄の AutomationId とカルチャ）</summary>
    private static readonly Dictionary<
        string,
        (string AutomationId, string Culture)
    > ChoiceWidthRows = new()
    {
        ["param-omit-when-en"] = ("QueryField_ParamOmitWhen", "en-US"),
        ["param-omit-when-ja"] = ("QueryField_ParamOmitWhen", "ja-JP"),
        ["param-source-column-en"] = ("QueryField_ParamSourceColumn", "en-US"),
        ["param-source-column-ja"] = ("QueryField_ParamSourceColumn", "ja-JP"),
        ["field-source-column-en"] = ("QueryField_FieldSourceColumn", "en-US"),
        ["field-source-column-ja"] = ("QueryField_FieldSourceColumn", "ja-JP"),
        ["param-type"] = ("QueryField_ParamTypeInput", "en-US"),
        ["field-type"] = ("QueryField_FieldTypeInput", "en-US"),
    };

    /// <summary>選択の欄の幅の行の Id</summary>
    public static TheoryData<string> ChoiceWidthRowIds => [.. ChoiceWidthRows.Keys];

    /// <summary>
    /// 選択の欄（パラメータの省略の印・パラメータの参照元列・射影フィールドの参照元列）に、そのカルチャの最も長い選択肢を
    /// 入れた ComboBox の望む幅が、ダイアログの欄の幅に収まることを検証する
    /// </summary>
    /// <remarks>
    /// <para>
    /// 選択肢の文はカルチャの resx から読み（省略の印の 3 つと「なし」）、列の選択肢は図の名前（パラメータはほかの表の列の
    /// <c>sales.customers.customer_name</c>＝スキーマで修飾した表の列を含む）を実ウィンドウの ComboBox から読む。測る ComboBox は実ウィンドウの欄と同じ
    /// スタイル・フォント・余白で作り、選んだ項目の幅で望む幅を出す（WPF の ComboBox は選択中の項目で幅を決める）。
    /// </para>
    /// <para>
    /// 選択肢の文を長くするか欄を狭めると、文が黙って切れる。スクリーンショットは次の変更を見張れないので、この表が見張る。
    /// </para>
    /// </remarks>
    [Theory(DisplayName = "選択の欄は、そのカルチャの最も長い選択肢が切れずに収まる幅を持つ")]
    [MemberData(nameof(ChoiceWidthRowIds))]
    public void ChoiceFields_FitLongestChoice(string id)
    {
        var (automationId, cultureName) = ChoiceWidthRows[id];
        var culture = new System.Globalization.CultureInfo(cultureName);
        var resources = QuickER.CodeGen.UI.Resources.Strings.ResourceManager;
        var none = resources.GetString("QueryDialog_FieldSourceNone", culture)!;

        WpfApplicationTestSupport.RunSta(() =>
        {
            var orders = new Entity { TableName = "orders" };
            var orderCustomer = new Column { Name = "customer_id", DataType = "int" };
            orders.Columns.Add(
                new Column
                {
                    Name = "order_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                }
            );
            orders.Columns.Add(orderCustomer);
            var customers = new Entity { TableName = "sales.customers" };
            customers.Columns.Add(
                new Column
                {
                    Name = "customer_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                }
            );
            customers.Columns.Add(
                new Column { Name = "customer_name", DataType = "nvarchar(100)" }
            );
            var query = new QueryDefinition
            {
                EntityId = orders.Id,
                Name = "Search",
                Returns = QueryReturnShape.Projection,
                ResultTypeName = "OrderRow",
                Condition = "customer_id = @customerId",
                Parameters =
                {
                    new QueryParameter { Name = "customerId", Type = "int32" },
                },
                Fields =
                {
                    new ProjectionField { Name = "CustomerId", SourceColumnId = orderCustomer.Id },
                },
            };
            var viewModel = new QueryDefinitionDialogViewModel(
                new ErDiagram { Entities = { orders, customers }, Queries = { query } }
            );

            // BAML ロードは並列テストと競合しないよう直列化する
            var dialog = WpfApplicationTestSupport.LoadXamlComponent(() =>
                new QueryDefinitionDialog(viewModel)
            );
            // 画面外・非アクティブで表示する（テンプレートの展開と欄の幅の解決のため。フォーカスには触らない）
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

                var field = FindByAutomationId(dialog, automationId)
                    .Should()
                    .ContainSingle()
                    .Which.Should()
                    .BeOfType<ComboBox>()
                    .Subject;
                IEnumerable<string> texts = automationId switch
                {
                    "QueryField_ParamOmitWhen" =>
                    [
                        resources.GetString("QueryDialog_ParamOmitNever", culture)!,
                        resources.GetString("QueryDialog_ParamOmitWhenNull", culture)!,
                        resources.GetString("QueryDialog_ParamOmitWhenNullOrEmpty", culture)!,
                    ],
                    "QueryField_ParamSourceColumn" =>
                    [
                        none,
                        .. viewModel
                            .SelectedQuery!.ParameterColumnChoices.Where(c => c.Id is not null)
                            .Select(c => c.Name),
                    ],
                    // 型の候補はカルチャに依らない（5 方言の候補の全部を入れてみる）
                    "QueryField_ParamTypeInput" or "QueryField_FieldTypeInput" =>
                        new IDatabaseProvider[]
                        {
                            new SqlServerProvider(),
                            new PostgreSqlProvider(),
                            new MySqlProvider(),
                            new OracleProvider(),
                            new SqliteProvider(),
                        }.SelectMany(QueryTypeTokenResolver.GetCandidates),
                    _ => [none, .. viewModel.SelectedQuery!.AvailableColumns.Select(c => c.Name)],
                };

                if (automationId == "QueryField_ParamSourceColumn")
                {
                    texts
                        .Should()
                        .Contain(
                            "sales.customers.customer_name",
                            "ほかの表の列を「表.列」で並べる前提"
                        );
                }

                var widths = texts
                    .Select(text => (Text: text, Width: DesiredWidth(field, text)))
                    .ToList();
                var widest = widths.MaxBy(entry => entry.Width);
                widest
                    .Width.Should()
                    .BeLessThanOrEqualTo(
                        field.ActualWidth,
                        $"行 {id} の最も長い選択肢「{widest.Text}」が欄の幅に収まる"
                    );
            }
            finally
            {
                dialog.Close();
            }
        });
    }

    /// <summary>クエリ一覧の下のボタンの並びの幅を見るカルチャ</summary>
    public static TheoryData<string> QueryListButtonCultures => ["en-US", "ja-JP"];

    /// <summary>使えない型の表示の行の Id</summary>
    public static TheoryData<string> TypeProblemRowIds => QueryDialogTypeProblemRows.Ids;

    /// <summary>
    /// 使えない型の理由が、その型の欄の下にだけ見え、理由が無い欄は場所を取らず、フッタの文が長くても確定と取消のボタンが
    /// 切れないことを、最小の幅の実ウィンドウで検証する
    /// </summary>
    /// <remarks>
    /// 判定は <c>QueryDefinitionDialogViewModelTests.TypeProblem_IsReportedWithoutBlockingOk</c> が同じ行で見て、ここは XAML の束縛
    /// （欄の取り違え・空の理由の行の余白）と配置を見る。
    /// </remarks>
    [Theory(DisplayName = "使えない型の理由は、その型の欄の下にだけ見える")]
    [MemberData(nameof(TypeProblemRowIds))]
    public void TypeProblem_IsShownUnderField(string id)
    {
        var row = QueryDialogTypeProblemRows.Rows[id];

        WpfApplicationTestSupport.RunSta(() =>
        {
            var viewModel = QueryDialogTypeProblemRows.Open(row);
            var dialog = WpfApplicationTestSupport.LoadXamlComponent(() =>
                new QueryDefinitionDialog(viewModel)
            );
            dialog.WindowStartupLocation = WindowStartupLocation.Manual;
            dialog.Left = -4000;
            dialog.Top = -4000;
            dialog.Width = dialog.MinWidth;
            dialog.ShowActivated = false;
            dialog.ShowInTaskbar = false;
            dialog.Show();

            try
            {
                row.Switch?.Invoke(viewModel.Queries.Single());
                dialog.UpdateLayout();
                WpfApplicationTestSupport.DoEvents();

                (string AutomationId, QueryTypeField Field)[] places =
                [
                    ("QueryField_ScalarTypeProblem", QueryTypeField.Scalar),
                    ("QueryField_FieldTypeProblem", QueryTypeField.ProjectionField),
                    ("QueryField_ParamTypeProblem", QueryTypeField.Parameter),
                    ("QueryField_ParamOmissionProblem", QueryTypeField.Omission),
                ];

                foreach (var (automationId, field) in places)
                {
                    var visible = FindByAutomationId(dialog, automationId)
                        .Cast<TextBlock>()
                        .Where(text => text.IsVisible)
                        .Select(text => text.Text)
                        .ToList();

                    visible
                        .Should()
                        .Equal(
                            row.AllShown.Contains(field)
                                ? [QueryDialogTypeProblemRows.ExpectedReason(field)]
                                : [],
                            automationId
                        );
                }

                var status = FindByAutomationId(dialog, "QueryDialog_Status")
                    .Should()
                    .ContainSingle()
                    .Which.Should()
                    .BeOfType<TextBlock>()
                    .Subject;

                if (row.CanOk)
                {
                    status.Text.Should().Be(QueryDialogTypeProblemRows.ExpectedStatus(row.Shown));
                }

                // 行：最小の幅でも、名前の欄に名前を読める幅が残る（残りの幅を受け取る欄なので、欄を広げるか足すと最初に潰れる）
                foreach (
                    var typeInput in FindByAutomationId(dialog, "QueryField_ParamTypeInput")
                        .Concat(FindByAutomationId(dialog, "QueryField_FieldTypeInput"))
                        .Where(input => input.IsVisible)
                )
                {
                    ((Grid)VisualTreeHelper.GetParent(typeInput))
                        .Children.OfType<TextBox>()
                        .Should()
                        .ContainSingle()
                        .Which.ActualWidth.Should()
                        .BeGreaterThan(150, "名前の欄の幅");
                }

                // フッタ：文は折り返し、ボタンは望む幅のまま右端に収まり、文と重ならない
                var footer = (DockPanel)VisualTreeHelper.GetParent(status);
                var buttons = footer.Children.OfType<StackPanel>().Single();
                if (row.Shown is not null)
                {
                    status
                        .ActualHeight.Should()
                        .BeGreaterThan(status.FontSize * 2, "文が折り返す長さである前提");
                }

                buttons
                    .ActualWidth.Should()
                    .BeGreaterThanOrEqualTo(
                        buttons.Children.OfType<Button>().Sum(button => button.DesiredSize.Width),
                        "ボタンが切れない"
                    );
                var buttonsLeft = buttons.TranslatePoint(new Point(0, 0), footer).X;
                (buttonsLeft + buttons.ActualWidth)
                    .Should()
                    .BeLessThanOrEqualTo(footer.ActualWidth + 0.5, "ボタンがフッタの中にある");
                (status.TranslatePoint(new Point(0, 0), footer).X + status.ActualWidth)
                    .Should()
                    .BeLessThanOrEqualTo(buttonsLeft + 0.5, "文がボタンに重ならない");
            }
            finally
            {
                dialog.Close();
            }
        });
    }

    /// <summary>
    /// クエリ一覧の下のボタンの並び（追加・削除・上へ・下へ）が、そのカルチャの文で左のペインの幅に収まることを検証する
    /// </summary>
    /// <remarks>
    /// <para>
    /// ボタンの文は表示したウィンドウのカルチャで決まるので、追加と削除の文をカルチャの resx の文へ置き換えてから測る
    /// （上へ・下へは矢印で、カルチャの文は ToolTip と読み上げの名前にだけ出る）。
    /// 比べるのはボタンごとの望む幅（余白を含む）の和。パネルの望む幅は、渡された欄の幅で頭打ちになるので、切れていても
    /// 欄の幅を超えない。
    /// </para>
    /// <para>
    /// ボタンを足すか文を長くしてペインの幅を超えると、下へのボタンが黙って切れて押せなくなる。
    /// </para>
    /// </remarks>
    [Theory(DisplayName = "クエリ一覧の下のボタンの並びは、そのカルチャの文で左のペインに収まる")]
    [MemberData(nameof(QueryListButtonCultures))]
    public void QueryListButtons_FitPane(string cultureName)
    {
        var culture = new System.Globalization.CultureInfo(cultureName);
        var resources = QuickER.CodeGen.UI.Resources.Strings.ResourceManager;

        WpfApplicationTestSupport.RunSta(() =>
        {
            var orders = new Entity { TableName = "orders" };
            var viewModel = new QueryDefinitionDialogViewModel(
                new ErDiagram
                {
                    Entities = { orders },
                    Queries =
                    {
                        new QueryDefinition { EntityId = orders.Id, Name = "Search" },
                    },
                }
            );
            var dialog = WpfApplicationTestSupport.LoadXamlComponent(() =>
                new QueryDefinitionDialog(viewModel)
            );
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

                var moveDown = FindByAutomationId(dialog, "QueryList_MoveDown")
                    .Should()
                    .ContainSingle()
                    .Which.Should()
                    .BeOfType<Button>()
                    .Subject;
                var buttons = (StackPanel)VisualTreeHelper.GetParent(moveDown);
                var pane = (FrameworkElement)VisualTreeHelper.GetParent(buttons);
                var texts = buttons
                    .Children.OfType<Button>()
                    .Select(button => button.Content as string)
                    .ToList();
                texts
                    .Should()
                    .Equal(
                        [
                            QuickER.CodeGen.UI.Resources.Strings.QueryDialog_Add,
                            QuickER.CodeGen.UI.Resources.Strings.QueryDialog_Remove,
                            "↑",
                            "↓",
                        ],
                        "並びは追加・削除・上へ・下へ"
                    );

                var buttonList = buttons.Children.OfType<Button>().ToList();
                buttonList[0].Content = resources.GetString("QueryDialog_Add", culture);
                buttonList[1].Content = resources.GetString("QueryDialog_Remove", culture);
                dialog.UpdateLayout();

                buttonList
                    .Sum(button => button.DesiredSize.Width)
                    .Should()
                    .BeLessThanOrEqualTo(
                        pane.ActualWidth,
                        $"{cultureName} のボタンの並びが左のペインに収まる"
                    );
            }
            finally
            {
                dialog.Close();
            }
        });
    }

    /// <summary>欄の ComboBox と同じスタイル・フォント・余白で、1 つの文を選んだ ComboBox が内容に合わせて取る幅を測る</summary>
    /// <remarks>
    /// <para>
    /// 測る ComboBox は、内容に幅を合わせる画面外のウィンドウの横並びのパネルに置いて表示する。ビジュアルツリーの外で測ると
    /// テンプレートが当たらず幅が 0 になり、どの欄も収まったことになる。
    /// </para>
    /// </remarks>
    private static double DesiredWidth(ComboBox field, string text)
    {
        var probe = new ComboBox
        {
            Style = field.Style,
            FontFamily = field.FontFamily,
            FontSize = field.FontSize,
            Padding = field.Padding,
            VerticalContentAlignment = field.VerticalContentAlignment,
        };
        probe.Items.Add(text);
        probe.SelectedIndex = 0;
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(probe);
        var window = new Window
        {
            Content = panel,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStyle = WindowStyle.None,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -4000,
            Top = -4000,
            ShowActivated = false,
            ShowInTaskbar = false,
        };
        window.Show();

        try
        {
            window.UpdateLayout();

            return probe.ActualWidth;
        }
        finally
        {
            window.Close();
        }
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
