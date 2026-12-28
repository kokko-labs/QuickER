using AwesomeAssertions;
using QuickER.Db.UI;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.PostgreSql;
using QuickER.Provider.Sqlite;
using QuickER.Provider.SqlServer;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncOp;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncState;

namespace QuickER.Tests.Db.UI.ImportSync;

/// <summary>データベースにだけある物の一覧を図へ渡す行</summary>
/// <remarks>いつ渡し、いつ渡さないかは不変条件 21 がどの行の手の後にも見る。ここの行は、どのテーブルへ何を渡すかを見る。</remarks>
internal static partial class ImportSyncRows
{
    /// <summary>取込と同期のコマンドの行と、同期のダイアログの行</summary>
    private static IEnumerable<ScenarioRow<ImportSyncCase>> DatabaseObjectRows() =>
        [
            Row(
                "import-database-objects-use-ids-of-merged-diagram",
                "取り込んだ物の一覧を、図に残る表は図の側の Id・新しい表は取り込んだ Id で渡し、物の無い表は渡さない",
                [(ImportClean, Apply)],
                async h =>
                {
                    var current = DiagramWith("Orders");
                    var host = ImportSyncHarness.Host(current);
                    var presenter = ImportSyncHarness.Presenter(host);
                    var orders = TableOf("Orders", Col("Id", "int", pk: true));
                    var added = TableOf("Added", Col("Id", "int", pk: true));
                    var plain = TableOf("Plain", Col("Id", "int", pk: true));
                    presenter.Result = Picked(
                        ImportSyncHarness
                            .ImportProvider([orders, added, plain])
                            .Returning(
                                [orders, added, plain],
                                [new(orders, [Index("ix_a")]), new(added, [Index("ix_b")])]
                            )
                    );

                    await h.RunImportAsync(host, presenter);

                    var passed = host.ReplacedObjects.Should().ContainSingle().Subject!;
                    var replaced = host.Replaced[0].Diagram.Entities;
                    Names(passed, replaced).Should().Equal("Orders: ix_a", "Added: ix_b");
                    passed.Keys.Should().Contain(current.Entities[0].Id);
                    passed
                        .Values.Should()
                        .OnlyContain(table => table.Dbms == ImportSyncProvider.ImportOnlyName);
                }
            ),
            Row(
                "import-database-objects-unread-are-not-passed-as-empty",
                "一覧を読めなかった取込は、空の一覧でなく「読んでいない」を渡す（前の一覧を消さない）",
                [(ImportClean, Apply)],
                async h =>
                {
                    var host = ImportSyncHarness.Host(DiagramWith("Orders"));
                    var presenter = ImportSyncHarness.Presenter(host);
                    presenter.Result = Picked(
                        ImportSyncHarness
                            .ImportProvider([])
                            .Returning(ImportedEntities("Orders"), databaseObjects: null)
                    );

                    await h.RunImportAsync(host, presenter);

                    host.ReplacedObjects.Should().Equal([null]);
                }
            ),
            Row(
                "sync-command-passes-database-objects-while-diagram-is-unchanged",
                "同期のダイアログが読んだ物の一覧を、開いたときの図のままなら 2 回目も図へ渡す",
                [(SyncCommand, Apply)],
                h => RunSyncAndPass(h, _ => { }).UpdatedObjects.Should().HaveCount(2)
            ),
            Row(
                "sync-command-drops-database-objects-after-diagram-is-replaced",
                "同期のダイアログを開いている間に図が変わったら、前の図と組んだ物の一覧を渡さない",
                [(SyncCommand, Apply)],
                h =>
                    RunSyncAndPass(
                        h,
                        host =>
                        {
                            host.Diagram = DiagramWith("Reloaded");
                            host.Revision++;
                        }
                    )
                        .UpdatedObjects.Should()
                        .BeEmpty()
            ),
            .. new (string Id, IDatabaseProvider Provider, string DiagramName)[]
            {
                ("plain-name", new SqliteProvider(), "Orders"),
                ("default-schema-sqlserver", new SqlServerProvider(), "dbo.Orders"),
                ("default-schema-postgresql", new PostgreSqlProvider(), "public.Orders"),
            }.Select(item => SyncPassesRow(item.Id, item.Provider, item.DiagramName)),
            Row(
                "sync-dialog-database-objects-are-passed-on-every-commit",
                "差分が残って開いたままの同期のダイアログは、実行のたびに読み直した一覧を渡す",
                [(SyncDiff, Apply)],
                async h =>
                {
                    var (live, target) = AddColumnScenario();
                    var provider = ImportSyncHarness.SyncProvider(new SqliteProvider(), live);
                    provider.Returning(live.Entities, [new(live.Entities[0], [Index("ix_a")])]);
                    var vm = h.CreateSync(provider, target: target);
                    await h.RefreshAsync(vm);

                    await h.ExecuteAsync(vm);
                    provider.Returning(live.Entities, []);
                    await h.ExecuteAsync(vm);

                    h.DatabaseObjects(vm)
                        .Select(objects => string.Join("; ", Names(objects, target)))
                        .Should()
                        .Equal("Customer: ix_a", "");
                    h.Closes(vm).Should().BeEmpty("差分が残っている");
                }
            ),
            Row(
                "sync-dialog-database-objects-unread-after-commit-are-not-passed",
                "成功した同期の後の取り直しで一覧を読めなければ、図へ何も渡さない",
                [(SyncDiff, Apply)],
                async h =>
                {
                    var (live, target) = AddColumnScenario();
                    var provider = ImportSyncHarness.SyncProvider(new SqliteProvider(), live);
                    var vm = h.CreateSync(provider, target: target);
                    await h.RefreshAsync(vm);
                    provider.Returning(target, databaseObjects: null);

                    await h.ExecuteAsync(vm);

                    h.DatabaseObjects(vm).Should().BeEmpty();
                    h.Closes(vm).Should().Equal([true]);
                }
            ),
        ];

    /// <summary>成功して差分の無くなった同期が、図のテーブルの Id で一覧を渡す行（既定のスキーマを付けた名前も DB の表と組む）</summary>
    private static ScenarioRow<ImportSyncCase> SyncPassesRow(
        string id,
        IDatabaseProvider dialect,
        string diagramName
    ) =>
        Row(
            $"sync-dialog-database-objects-use-diagram-ids-{id}",
            $"成功した同期は、読み直した物の一覧を図のテーブル（{diagramName}）の Id で渡し、図に無い表の分は渡さない",
            [(SyncDiff, Apply)],
            async h =>
            {
                Column[] before = [Col("Id", "INTEGER", pk: true)];
                Column[] after = [Col("Id", "INTEGER", pk: true), Col("Name", "TEXT")];
                var provider = ImportSyncHarness.SyncProvider(dialect);
                provider.Returning([TableOf("Orders", before)], []);
                Entity[] target = [TableOf(diagramName, after)];
                var vm = h.CreateSync(provider, target: target);
                await h.RefreshAsync(vm);
                var synced = TableOf("Orders", after);
                var other = TableOf("OnlyInDatabase", before);
                provider.Returning(
                    [synced, other],
                    [new(synced, [Index("ix_a")]), new(other, [Index("ix_b")])]
                );

                await h.ExecuteAsync(vm);

                var passed = h.DatabaseObjects(vm).Should().ContainSingle().Subject;
                Names(passed, target).Should().Equal($"{diagramName}: ix_a");
                passed.Values.Single().Dbms.Should().Be(dialect.Name);
            }
        );

    /// <summary>同期のコマンドを流し、開いている間に図を変えてから、物の一覧を 2 回渡す</summary>
    private static ImportSyncHost RunSyncAndPass(
        ImportSyncHarness h,
        Action<ImportSyncHost> whileOpen
    )
    {
        var host = ImportSyncHarness.Host(
            DiagramWith("Orders"),
            target: SqlServerProvider.ProviderName
        );
        var presenter = ImportSyncHarness.Presenter(host);
        presenter.Result = new DbConnectionDialogResult(
            new DbConnectionSettings(),
            new SqlServerProvider()
        );
        var sync = ImportSyncHarness.SyncPresenter();
        sync.OnShow = pass =>
        {
            whileOpen(host);
            pass(new Dictionary<Guid, TableDatabaseObjects>());
            pass(new Dictionary<Guid, TableDatabaseObjects>());
        };

        h.RunSyncCommand(host, presenter, sync);

        return host;
    }

    /// <summary>次の取込の結果を差し替える</summary>
    private static ImportSyncProvider Returning(
        this ImportSyncProvider provider,
        IReadOnlyList<Entity> entities,
        IReadOnlyList<SchemaTableObjects>? databaseObjects
    )
    {
        provider.Importer.Result = new SchemaImportResult
        {
            PrimaryKeyNames = [],
            AutoIncrementColumns = [],
            DatabaseObjects = databaseObjects,
            Entities = entities,
        };
        return provider;
    }

    /// <summary>名前だけのインデックス</summary>
    private static DatabaseObject Index(string name) =>
        new() { Kind = DatabaseObjectKind.Index, Name = name };

    /// <summary>渡された一覧を「テーブルの名前: 物の名前」で、テーブルの並びのまま書く</summary>
    private static IEnumerable<string> Names(
        IReadOnlyDictionary<Guid, TableDatabaseObjects> objects,
        IEnumerable<Entity> tables
    ) =>
        tables
            .Where(table => objects.ContainsKey(table.Id))
            .Select(table =>
                $"{table.TableName}: {string.Join(",", objects[table.Id].Objects.Select(item => item.Name))}"
            );
}
