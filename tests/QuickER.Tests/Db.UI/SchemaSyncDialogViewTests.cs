using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using AwesomeAssertions;
using QuickER.Db.UI;
using QuickER.Db.UI.Resources;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.SqlServer;
using QuickER.Tests.Db.UI.ImportSync;
using QuickER.Tests.TestDoubles;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Db.UI;

/// <summary>
/// <see cref="SchemaSyncDialog"/> の BAML 読み込み（InitializeComponent）が成功することを検証する。
/// 共有テーマ辞書（DialogTheme.xaml）のマージが pack URI で解決でき、
/// PrimaryButton / SecondaryButton などの StaticResource 参照が漏れなく解決することを保証する
/// </summary>
public class SchemaSyncDialogViewTests
{
    /// <summary>SQL Server プロバイダ（同期スクリプト生成に用いる）</summary>
    private static readonly IDatabaseProvider Provider = new SqlServerProvider();

    /// <summary>STA スレッド上でダイアログを構築し、InitializeComponent が例外を投げないことを検証する</summary>
    [Fact(DisplayName = "SchemaSyncDialog の InitializeComponent が例外を投げない")]
    public void InitializeComponent_DoesNotThrow()
    {
        WpfApplicationTestSupport.RunSta(() =>
        {
            // 差分は空・DB 接続もしない（Window を Show しないため Loaded の Refresh は発火しない）
            var viewModel = new SchemaSyncDialogViewModel(
                Provider,
                new DbConnectionSettings(),
                tableSchema: null,
                [],
                [],
                _ => { }
            );

            // BAML ロードは並列テストと競合しないよう直列化する
            var dialog = WpfApplicationTestSupport.LoadXamlComponent(() =>
                new SchemaSyncDialog(viewModel)
            );

            dialog.ViewModel.Should().BeSameAs(viewModel);

            // 保存のボタンが保存のコマンドへ結ばれ、スクリプトの有無と最中かどうかでボタンの有効・無効が変わる
            var save = LogicalDescendants<Button>(dialog)
                .Single(button => Equals(button.Content, Strings.SchemaSync_Save));
            // 表示しないウィンドウのバインディングは遅れて結ばれるので、結ぶ仕事が済むのを待つ
            dialog.Dispatcher.Invoke(() => { }, DispatcherPriority.DataBind);
            save.Command.Should().BeSameAs(viewModel.SaveScriptCommand);
            save.IsEnabled.Should().BeFalse();
            viewModel.ScriptPreview = "SELECT 1;";
            save.IsEnabled.Should().BeTrue();
            viewModel.IsBusy = true;
            save.IsEnabled.Should().BeFalse();
            viewModel.IsBusy = false;

            // 同じ文字の「戻す SQL を保存」が 2 つ並ぶので、何を戻す SQL かを説明で分ける
            LogicalDescendants<Button>(dialog)
                .Where(button => Equals(button.Content, Strings.SchemaSync_SaveRestoreSql))
                .Select(button => (button.Command, button.ToolTip))
                .Should()
                .BeEquivalentTo<(System.Windows.Input.ICommand, object)>([
                    (
                        viewModel.Restore.SaveMissingCommand,
                        Strings.SchemaSync_SaveMissingSqlToolTip
                    ),
                    (
                        viewModel.Restore.SavePlannedCommand,
                        Strings.SchemaSync_SaveRestoreSqlToolTip
                    ),
                ]);

            var changes = LogicalDescendants<ListBox>(dialog).Single();
            changes.IsEnabled.Should().BeTrue();
            viewModel.IsBusy = true;
            changes.IsEnabled.Should().BeFalse("最中は差分の選択を変えられない");
            viewModel.IsBusy = false;
            changes.IsEnabled.Should().BeTrue();
            save.IsEnabled.Should().BeTrue();
        });
    }

    /// <summary>論理ツリーの子孫のうち、指定した型のもの</summary>
    private static IEnumerable<T> LogicalDescendants<T>(DependencyObject root)
        where T : DependencyObject =>
        LogicalTreeHelper
            .GetChildren(root)
            .OfType<DependencyObject>()
            .SelectMany(child => LogicalDescendants<T>(child).Concat(child is T hit ? [hit] : []));

    /// <summary>空の取込結果をすぐ返すフェイクインポーター（表示時の再計算で DB へ接続しない）</summary>
    private sealed class EmptySchemaImporter : ISchemaImporter
    {
        public Task<SchemaImportResult> ImportAsync(
            string connectionString,
            string? tableSchema,
            int commandTimeoutSeconds,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                new SchemaImportResult
                {
                    PrimaryKeyNames = [],
                    AutoIncrementColumns = [],
                    DatabaseObjects = [],
                }
            );
    }

    /// <summary>取込だけをフェイクへ差し替えた SQL Server プロバイダ</summary>
    private sealed class OfflineProvider : IDatabaseProvider
    {
        private readonly SqlServerProvider _inner = new();

        public string Name => _inner.Name;

        public string DisplayName => _inner.DisplayName;

        public int? DefaultPort => _inner.DefaultPort;

        public ISchemaImporter SchemaImporter { get; } = new EmptySchemaImporter();

        public IColumnTypeMapper TypeMapper => _inner.TypeMapper;

        public ITypeCatalog TypeCatalog => _inner.TypeCatalog;

        public ISyncScriptBuilder SyncScriptBuilder => _inner.SyncScriptBuilder;

        public SyncDialectCapabilities GetSyncCapabilities(string? tableSchema) =>
            _inner.GetSyncCapabilities(tableSchema);

        public ISchemaSyncExecutor SyncExecutor => _inner.SyncExecutor;

        public IDdlGenerator DdlGenerator => _inner.DdlGenerator;

        public string BuildConnectionString(DbConnectionSettings settings) => "Offline";

        public string GetDatabaseName(DbConnectionSettings settings) => settings.Database;
    }

    /// <summary>
    /// 差分一覧は、初めから選ばない追加の下に理由と待つ相手を出し、選ばれたら消す。理由の無い変更の下には何も出さない。
    /// 種類の列には、どの種類の名前も切れずに収まる
    /// </summary>
    [Fact(
        DisplayName = "SchemaSyncDialog の差分一覧は、初めから選ばない追加の理由と待つ相手を出す"
    )]
    public void DiffList_ShowsWhyAdditionIsNotSelected()
    {
        WpfApplicationTestSupport.RunSta(() =>
        {
            var live = TableOf("orders", "int");
            live.UniqueConstraints.Add(
                new UniqueConstraint { Name = "UQ_keep", ColumnIds = [live.Columns[0].Id] }
            );
            var target = TableOf("new_orders", "int");
            target.UniqueConstraints.Add(
                new UniqueConstraint { Name = "UQ_keep", ColumnIds = [target.Columns[0].Id] }
            );
            var viewModel = new SchemaSyncDialogViewModel(
                ImportSyncHarness.SyncProvider(
                    new SqlServerProvider(),
                    new SchemaImportResult
                    {
                        PrimaryKeyNames = [],
                        AutoIncrementColumns = [],
                        DatabaseObjects = [],
                        Entities = [live],
                    }
                ),
                new DbConnectionSettings(),
                tableSchema: null,
                [target],
                [],
                _ => { },
                new StubDialogService()
            );
            viewModel.RefreshCommand.ExecuteAsync(null).IsCompleted.Should().BeTrue();
            var dialog = WpfApplicationTestSupport.LoadXamlComponent(() =>
                new SchemaSyncDialog(viewModel)
            );
            var list = LogicalDescendants<ListBox>(dialog).Single();
            var add = viewModel.DiffItems.Single(i => i.Kind == SchemaDiffKind.AddTable);
            var drop = viewModel.DiffItems.Single(i => i.Kind == SchemaDiffKind.DropTable);

            ScrollViewer
                .GetHorizontalScrollBarVisibility(list)
                .Should()
                .Be(ScrollBarVisibility.Disabled, "理由は一覧の幅で折り返し、右端で切れない");
            HoldText(add)
                .Should()
                .Be(
                    string.Join(
                        Environment.NewLine,
                        string.Format(Strings.SchemaSync_ReasonNameHeld, "UQ_keep", "orders"),
                        string.Format(Strings.SchemaSync_HoldWaitsFor, drop.Description)
                    )
                );
            HoldText(drop).Should().BeNull();
            drop.IsSelected = true;
            HoldText(add).Should().BeNull("待つ相手を選ぶと、追加も選ばれる");

            var kind = (TextBlock)list.ItemTemplate.FindName("KindText", RowOf(add));
            var columnWidth = kind.Width;
            kind.Width = double.NaN;
            Enum.GetValues<SchemaDiffKind>()
                .Where(k => WidthOf(k) > columnWidth)
                .Should()
                .BeEmpty("種類の列（幅 {0}）で名前が切れない", columnWidth);

            double WidthOf(SchemaDiffKind value)
            {
                kind.Text = value.ToString();
                kind.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return kind.DesiredSize.Width;
            }

            // 見えている理由の文を返す
            string? HoldText(SchemaDiffItem item)
            {
                var text = (TextBlock)list.ItemTemplate.FindName("HoldText", RowOf(item));

                return text.Visibility == Visibility.Visible ? text.Text : null;
            }

            // 項目の行を、一覧のテンプレートと文字の大きさで組む
            ContentPresenter RowOf(SchemaDiffItem item)
            {
                var row = new ContentPresenter
                {
                    Content = item,
                    ContentTemplate = list.ItemTemplate,
                };
                TextElement.SetFontFamily(row, list.FontFamily);
                TextElement.SetFontSize(row, list.FontSize);
                row.ApplyTemplate();
                row.Dispatcher.Invoke(() => { }, DispatcherPriority.DataBind);

                return row;
            }
        });
    }

    /// <summary>
    /// 同期の実行中は × ボタン（Window.Close）でも閉じない（1-9 #9）
    /// </summary>
    /// <remarks>閉じると呼び出し側へ制御が戻り、DDL の実行がダイアログの外で走り続ける。</remarks>
    [Fact(DisplayName = "SchemaSyncDialog は同期の実行中は閉じない")]
    public void Close_WhileExecuting_IsCancelled()
    {
        WpfApplicationTestSupport.RunSta(() =>
        {
            var viewModel = new SchemaSyncDialogViewModel(
                new OfflineProvider(),
                new DbConnectionSettings(),
                tableSchema: null,
                [],
                [],
                _ => { }
            );
            var dialog = WpfApplicationTestSupport.LoadXamlComponent(() =>
                new SchemaSyncDialog(viewModel)
            );
            dialog.ShowActivated = false;
            dialog.Show();

            try
            {
                viewModel.IsExecuting = true;
                dialog.Close();
                dialog.IsVisible.Should().BeTrue("実行中は閉じない");

                viewModel.IsExecuting = false;
                dialog.Close();
                dialog.IsVisible.Should().BeFalse("実行が終われば閉じられる");
            }
            finally
            {
                viewModel.IsExecuting = false;

                if (dialog.IsVisible)
                {
                    dialog.Close();
                }
            }
        });
    }

    /// <summary>
    /// 閉じるボタンと × のどちらで閉じても、止まった同期の後の確認は 1 度だけ聞き、断れば閉じない
    /// </summary>
    /// <remarks>
    /// 閉じるボタンは Esc の口（IsCancel）でもあるので、ボタンのコマンドと、窓を閉じるときの確認で 2 度聞きうる。
    /// </remarks>
    [Theory(DisplayName = "SchemaSyncDialog は止まった同期の後、閉じる前に 1 度だけ聞く")]
    [InlineData(true)]
    [InlineData(false)]
    public void Close_AfterStoppedSync_AsksOnce(bool byButton)
    {
        WpfApplicationTestSupport.RunSta(() =>
        {
            var provider = ImportSyncHarness.SyncProvider(
                new MySqlProvider(),
                new SchemaImportResult
                {
                    PrimaryKeyNames = [],
                    AutoIncrementColumns = [],
                    DatabaseObjects = [],
                    Entities = [TableOf("customers", "int")],
                }
            );
            var dialogs = new StubDialogService { ConfirmResult = true };
            var viewModel = new SchemaSyncDialogViewModel(
                provider,
                new DbConnectionSettings { Database = "shop" },
                tableSchema: null,
                [TableOf("customers", "bigint")],
                [],
                _ => { },
                dialogs
            );
            var dialog = WpfApplicationTestSupport.LoadXamlComponent(() =>
                new SchemaSyncDialog(viewModel)
            );
            dialog.ShowActivated = false;
            var (before, declined, stillOpen) = (0, 0, false);

            async Task StopAndCloseAsync()
            {
                try
                {
                    await viewModel.RefreshCommand.ExecuteAsync(null);
                    viewModel.SelectAllCommand.Execute(null);
                    provider.Executor.OnCalled = () => provider.Importer.Fail("network down");
                    provider.Executor.Fail("boom");
                    await viewModel.ExecuteCommand.ExecuteAsync(null);
                    before = dialogs.WarningConfirmMessages.Count;
                    dialogs.ConfirmResult = false;
                    await CloseAsync();
                    declined = dialogs.WarningConfirmMessages.Count - before;
                    stillOpen = dialog.IsVisible;
                    dialogs.ConfirmResult = true;
                    await CloseAsync();
                }
                finally
                {
                    dialogs.ConfirmResult = true;

                    if (dialog.IsVisible)
                    {
                        dialog.Close();
                    }
                }
            }

            async Task CloseAsync()
            {
                if (byButton)
                {
                    var close = LogicalDescendants<Button>(dialog)
                        .Single(button => button.IsCancel);
                    ((IInvokeProvider)new ButtonAutomationPeer(close)).Invoke();
                }
                else
                {
                    dialog.Close();
                }

                // ボタンの押下は後から届くので、済むのを待つ
                await dialog.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
            }

            var steps = Task.CompletedTask;
            dialog.ContentRendered += (_, _) => steps = StopAndCloseAsync();
            dialog.ShowDialog();

            // 窓が閉じた後の続きは届かない（この糸はもう知らせを回さない）ので待たず、途中で投げた例外だけを見る
            steps.Exception.Should().BeNull();
            var accepted = dialogs.WarningConfirmMessages.Count - before - declined;
            (declined, stillOpen, accepted).Should().Be((1, true, 1));
        });
    }

    private static Entity TableOf(string name, string type) =>
        new()
        {
            TableName = name,
            Columns =
            [
                new Column
                {
                    Name = "id",
                    DataType = type,
                    IsPrimaryKey = true,
                },
            ],
        };
}
