using System.IO;
using AwesomeAssertions;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.PostgreSql;
using QuickER.Provider.SqlServer;
using QuickER.Tests.TestDoubles;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncOp;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncState;
using DbStrings = QuickER.Db.UI.Resources.Strings;

namespace QuickER.Tests.Db.UI.ImportSync;

/// <summary>
/// 図のスキーマの名前を出す文（取込の完了・同期の実行と保存の確認・保存したファイル）と、スキーマが DB に無いとき・読む間に名前が変わったときの行
/// </summary>
internal static partial class ImportSyncRows
{
    /// <summary>図のスキーマの名前（どの行も同じ値）</summary>
    private const string DiagramSchema = "sales";

    /// <summary>方言ごとに、図のスキーマの名前を文へ出すか（スキーマの名前を図が持たない方言は、値があっても出さない）</summary>
    private static bool UsesDiagramSchema(string id) => id is "sqlserver" or "postgresql";

    /// <summary>修飾の無い表と、ほかのスキーマで修飾した表（<paramref name="added"/> は修飾の無い表へ足す列）</summary>
    private static Entity[] TablesInTwoSchemas(params Column[] added) =>
        [
            TableOf("Orders", [Col("Id", "INTEGER", pk: true), .. added]),
            TableOf("hr.Staff", Col("Id", "INTEGER", pk: true)),
        ];

    /// <summary>どの表にもインデックスを 1 つ置いた、取込が返す物の一覧</summary>
    private static SchemaTableObjects[] IndexOnEach(IEnumerable<Entity> tables) =>
        [.. tables.Select(table => new SchemaTableObjects(table, [Index("ix_a")]))];

    /// <summary>渡された一覧が控えたスキーマを「テーブルの名前: スキーマ」で、テーブルの並びのまま書く</summary>
    private static IEnumerable<string> ReadSchemas(
        IReadOnlyDictionary<Guid, TableDatabaseObjects> objects,
        IEnumerable<Entity> tables
    ) => tables.Select(table => $"{table.TableName}: {objects[table.Id].TableSchema ?? "-"}");

    /// <summary><see cref="TablesInTwoSchemas"/> を図のスキーマで読んだときに控えるスキーマ</summary>
    private static string[] ExpectedReadSchemas(string id) =>
        [$"Orders: {(UsesDiagramSchema(id) ? DiagramSchema : "-")}", "hr.Staff: -"];

    private static IEnumerable<ScenarioRow<ImportSyncCase>> DiagramSchemaRows() =>
        [
            Row(
                "import-table-schema-changed-while-reading-is-abandoned",
                "DB を読んでいる間に図のスキーマの名前が変わったら、確認を出さず、図を置き換えずに取りやめを知らせる",
                [(ImportClean, Fail)],
                async h =>
                {
                    var diagram = DiagramWith("Existing");
                    diagram.TableSchema = DiagramSchema;
                    var host = ImportSyncHarness.Host(diagram);
                    var provider = ImportSyncHarness.ImportProvider(ImportedEntities("Imported"));
                    provider.Importer.Behavior = () =>
                    {
                        var changed = DiagramWith("Existing");
                        changed.TableSchema = "hr";
                        host.Diagram = changed;
                        host.Revision++;
                        return Task.FromResult(provider.Importer.Result);
                    };
                    var presenter = ImportSyncHarness.Presenter(host);
                    presenter.Result = Picked(provider);

                    await h.RunImportAsync(host, presenter);

                    h.Dialogs.ConfirmMessages.Should().BeEmpty();
                    host.Replaced.Should().BeEmpty();
                    h.Dialogs.InformationMessages.Should()
                        .Equal(DbStrings.Db_ImportTableSchemaChanged);
                }
            ),
            .. SaveDialects.SelectMany(dialect =>
                new[]
                {
                    Row(
                        $"import-completed-names-table-schema-{dialect.Id}",
                        "取込の完了の知らせに、読んだスキーマを 1 行添える（スキーマの名前を図が持たない方言では添えない）",
                        [(ImportClean, Apply)],
                        async h =>
                        {
                            var diagram = DiagramWith("Existing");
                            diagram.TableSchema = DiagramSchema;
                            var host = ImportSyncHarness.Host(diagram);
                            var presenter = ImportSyncHarness.Presenter(host);
                            presenter.Result = Picked(
                                ImportSyncHarness.SyncProvider(
                                    dialect.Create(),
                                    AddColumnScenario().Live
                                )
                            );

                            await h.RunImportAsync(host, presenter);

                            h.Dialogs.InformationMessages.Should()
                                .Equal(
                                    UsesDiagramSchema(dialect.Id)
                                        ? DbStrings.Db_ImportCompleted
                                            + Environment.NewLine
                                            + string.Format(
                                                DbStrings.Db_TableSchemaLine,
                                                DiagramSchema
                                            )
                                        : DbStrings.Db_ImportCompleted
                                );
                        }
                    ),
                    Row(
                        $"import-database-objects-keep-table-schema-{dialect.Id}",
                        "取込が渡す物の一覧は、修飾の無い表にだけ読んだスキーマを控える（スキーマの名前を図が持たない方言では控えない）",
                        [(ImportClean, Apply)],
                        async h =>
                        {
                            var diagram = DiagramWith("Orders");
                            diagram.TableSchema = DiagramSchema;
                            var host = ImportSyncHarness.Host(diagram);
                            var presenter = ImportSyncHarness.Presenter(host);
                            var tables = TablesInTwoSchemas();
                            presenter.Result = Picked(
                                ImportSyncHarness
                                    .SyncProvider(dialect.Create())
                                    .Returning(tables, IndexOnEach(tables))
                            );

                            await h.RunImportAsync(host, presenter);

                            ReadSchemas(
                                    host.ReplacedObjects.Should().ContainSingle().Subject!,
                                    host.Replaced[0].Diagram.Entities
                                )
                                .Should()
                                .Equal(ExpectedReadSchemas(dialect.Id));
                        }
                    ),
                    Row(
                        $"sync-dialog-database-objects-keep-table-schema-{dialect.Id}",
                        "成功した同期が渡す物の一覧は、修飾の無い表にだけ読んだスキーマを控える（スキーマの名前を図が持たない方言では控えない）",
                        [(SyncDiff, Apply)],
                        async h =>
                        {
                            var target = TablesInTwoSchemas(Col("Name", "TEXT"));
                            var provider = ImportSyncHarness.SyncProvider(dialect.Create());
                            provider.Returning(TablesInTwoSchemas(), []);
                            var vm = h.CreateSync(
                                provider,
                                target: target,
                                tableSchema: DiagramSchema
                            );
                            await h.RefreshAsync(vm);
                            var synced = TablesInTwoSchemas(Col("Name", "TEXT"));
                            provider.Returning(synced, IndexOnEach(synced));

                            await h.ExecuteAsync(vm);

                            ReadSchemas(
                                    h.DatabaseObjects(vm).Should().ContainSingle().Subject,
                                    target
                                )
                                .Should()
                                .Equal(ExpectedReadSchemas(dialect.Id));
                        }
                    ),
                    Row(
                        $"sync-dialog-execute-confirm-names-table-schema-{dialect.Id}",
                        "実行の確認は、DB の名前の後ろに図のスキーマの名前を添える（スキーマの名前を図が持たない方言では添えない）",
                        [(SyncFresh, Confirm)],
                        async h =>
                        {
                            h.Dialogs.ConfirmResult = false;
                            var vm = h.CreateSync(
                                ImportSyncHarness.SyncProvider(dialect.Create()),
                                AllSettings(),
                                tableSchema: DiagramSchema
                            );
                            vm.ScriptPreview = "ALTER TABLE X ADD Y int NULL;";

                            await h.ExecuteAsync(vm);

                            // 確認に出す SQLite の名前はファイルのパスで、保存したファイルに書く名前と同じ（フォルダを持たない）
                            h.Dialogs.WarningConfirmMessages.Should()
                                .Equal(
                                    string.Format(
                                        DbStrings.SchemaSync_ExecuteConfirm,
                                        UsesDiagramSchema(dialect.Id)
                                            ? string.Format(
                                                DbStrings.SchemaSync_TargetWithSchema,
                                                dialect.ConnectedName,
                                                DiagramSchema
                                            )
                                            : dialect.ConnectedName
                                    )
                                );
                        }
                    ),
                    Row(
                        $"sync-dialog-save-names-table-schema-{dialect.Id}",
                        "保存したファイルは、比べた DB の名前の次の行に図のスキーマの名前を書く（スキーマの名前を図が持たない方言では書かない）",
                        [(SyncDiff, Save)],
                        async h =>
                        {
                            using var folder = new TestTempFolder();
                            var path = Path.Combine(folder.Path, "sync.sql");
                            var (live, target) = AddColumnScenario();
                            var vm = h.CreateSync(
                                ImportSyncHarness.SyncProvider(dialect.Create(), live),
                                AllSettings(),
                                target,
                                tableSchema: DiagramSchema
                            );
                            await h.RefreshAsync(vm);

                            h.Save(vm, path).Should().BeTrue();

                            h.Dialogs.WarningConfirmMessages.Should().BeEmpty();
                            h.Dialogs.WarningConfirmDetailsMessages.Should().BeEmpty();
                            var header = SavedHeader(path);
                            header[2]
                                .Should()
                                .Be($"-- Compared with database: {dialect.ConnectedName}");
                            header[3]
                                .Should()
                                .Be(
                                    UsesDiagramSchema(dialect.Id)
                                        ? $"-- Compared with schema: {DiagramSchema}"
                                        : "--"
                                );
                        }
                    ),
                }
            ),
            .. new (string Id, Func<IDatabaseProvider> Create)[]
            {
                ("sqlserver", () => new SqlServerProvider()),
                ("postgresql", () => new PostgreSqlProvider()),
            }.SelectMany(dialect =>
                new[]
                {
                    Row(
                        $"sync-dialog-destructive-confirms-name-table-schema-{dialect.Id}",
                        "破壊的変更を含むときも、実行の確認は DB の名前の後ろに、保存の確認は詳細の先頭に、図のスキーマの名前を出す",
                        [(SyncDiff, Confirm), (SyncDiff, Save)],
                        async h =>
                        {
                            var (live, target) = AlterColumnScenario("integer", "bigint");
                            h.Dialogs.ConfirmResult = false;
                            var vm = h.CreateSync(
                                ImportSyncHarness.SyncProvider(dialect.Create(), live),
                                AllSettings(),
                                target,
                                tableSchema: DiagramSchema
                            );
                            await h.RefreshAsync(vm);
                            vm
                                .DiffItems.Single(i => i.Kind == SchemaDiffKind.AlterColumn)
                                .IsSelected = true;

                            await h.ExecuteAsync(vm);
                            h.Save(vm, null).Should().BeFalse();

                            h.Dialogs.WarningConfirmMessages.Should()
                                .Equal(
                                    string.Format(
                                        DbStrings.SchemaSync_ExecuteConfirmDestructive,
                                        string.Format(
                                            DbStrings.SchemaSync_TargetWithSchema,
                                            "shop",
                                            DiagramSchema
                                        )
                                    )
                                );
                            var (message, details, _) = h
                                .Dialogs.WarningConfirmDetailsMessages.Should()
                                .ContainSingle()
                                .Subject;
                            message.Should().Be(DbStrings.SchemaSync_SaveConfirmDestructive);
                            details
                                .Should()
                                .Be(string.Format(DbStrings.Db_TableSchemaLine, DiagramSchema));
                        }
                    ),
                    Row(
                        $"sync-dialog-table-schema-missing-in-database-stops-{dialect.Id}",
                        "図のスキーマが DB に無ければ、差分もスクリプトも出さず、名前を挙げて知らせ、実行器を呼ばない",
                        [(SyncFresh, Fail)],
                        async h =>
                        {
                            var provider = ImportSyncHarness.SyncProvider(dialect.Create());
                            provider.Importer.Fail($"schema \"{DiagramSchema}\"");
                            var vm = h.CreateSync(
                                provider,
                                AllSettings(),
                                AddColumnScenario().Target,
                                tableSchema: DiagramSchema
                            );

                            await h.RefreshAsync(vm);

                            vm.StatusMessage.Should().Contain(DiagramSchema);
                            vm.DiffItems.Should().BeEmpty();
                            vm.ScriptPreview.Should().BeEmpty();

                            await h.ExecuteAsync(vm);
                            provider.Executor.Calls.Should().Be(0);
                        }
                    ),
                }
            ),
        ];

    /// <summary>どの方言の接続先も入れた接続設定</summary>
    private static DbConnectionSettings AllSettings() =>
        new()
        {
            Database = "shop",
            ServiceName = "SHOPPDB",
            FilePath = "shop.db",
        };
}
