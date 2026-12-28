using System.Globalization;
using System.IO;
using AwesomeAssertions;
using QuickER.Db.UI;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.Oracle;
using QuickER.Provider.PostgreSql;
using QuickER.Provider.Sqlite;
using QuickER.Provider.SqlServer;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncOp;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncState;
using DbStrings = QuickER.Db.UI.Resources.Strings;

namespace QuickER.Tests.Db.UI.ImportSync;

internal static partial class ImportSyncRows
{
    /// <summary>
    /// 方言ごとの、手で流すときの注意に必ず入る語（注意の全文は方言の宣言が持つ）と、データベース名 <c>shop</c>・サービス名
    /// <c>SHOPPDB</c>・ファイル <c>shop.db</c> を全部入れた接続設定がつなぐ DB の名前
    /// </summary>
    private static readonly (
        string Id,
        Func<IDatabaseProvider> Create,
        string DisplayName,
        string ConnectedName,
        string[] Phrases
    )[] SaveDialects =
    [
        (
            "sqlserver",
            () => new SqlServerProvider(),
            "SQL Server",
            "shop",
            ["no transaction statements", "GO splits the script", "sqlcmd: -b", "sqlcmd: -I"]
        ),
        (
            "postgresql",
            () => new PostgreSqlProvider(),
            "PostgreSQL",
            "shop",
            ["no transaction statements", "psql: -1 -v ON_ERROR_STOP=1", "PGCLIENTENCODING=UTF8"]
        ),
        (
            "mysql",
            () => new MySqlProvider(),
            "MySQL",
            "shop",
            ["MySQL commits each DDL statement", "NO_BACKSLASH_ESCAPES"]
        ),
        (
            "oracle",
            () => new OracleProvider(),
            "Oracle",
            "SHOPPDB",
            [
                "Oracle commits each DDL statement",
                "WHENEVER SQLERROR EXIT",
                "SET DEFINE OFF",
                "SP2-0734",
            ]
        ),
        (
            "sqlite",
            () => new SqliteProvider(),
            "SQLite",
            "shop.db",
            ["Do not wrap this script in BEGIN", "Back up the database file", "sqlite3: -bail"]
        ),
    ];

    /// <summary>live と、Age の型を変えた目標（SQLite では作り直し、ほかの方言では破壊的変更だけ）</summary>
    private static (SchemaImportResult Live, Entity[] Target) AlterColumnScenario(
        string from,
        string to
    ) =>
        (
            new SchemaImportResult
            {
                PrimaryKeyNames = [],
                AutoIncrementColumns = [],
                DatabaseObjects = [],
                Entities = [TableOf("Customer", Col("Id", from, pk: true), Col("Age", from))],
            },
            [TableOf("Customer", Col("Id", from, pk: true), Col("Age", to))]
        );

    /// <summary>
    /// live の 2 表と、NOT NULL の子の列へ SET NULL の外部キーを足した目標（PostgreSQL では破壊的変更を含まず、警告だけが出る）
    /// </summary>
    private static (
        SchemaImportResult Live,
        Entity[] Target,
        Relationship Added
    ) WarningOnlyScenario()
    {
        var parent = TableOf("parent", Col("id", "integer", pk: true));
        var child = TableOf(
            "child",
            Col("id", "integer", pk: true),
            new Column
            {
                Name = "parent_id",
                DataType = "integer",
                IsNullable = false,
            }
        );

        return (
            new SchemaImportResult
            {
                PrimaryKeyNames = [],
                AutoIncrementColumns = [],
                DatabaseObjects = [],
                Entities = [parent, child],
            },
            [parent.Clone(preserveId: true), child.Clone(preserveId: true)],
            new Relationship
            {
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
                Type = RelationshipType.OneToMany,
                ColumnPairs = [new(parent.Columns[0].Id, child.Columns[1].Id)],
                ConstraintName = "FK_child_parent",
                OnDelete = ForeignKeyReferentialAction.SetNull,
            }
        );
    }

    /// <summary>作り直しを伴う差分を選んだ SQLite の同期のダイアログを作る</summary>
    private static async Task<SchemaSyncDialogViewModel> RebuildDialogAsync(ImportSyncHarness h)
    {
        var (live, target) = AlterColumnScenario("INTEGER", "TEXT");
        var vm = h.CreateSync(
            ImportSyncHarness.SyncProvider(new SqliteProvider(), live),
            new DbConnectionSettings { FilePath = "shop.db" },
            target
        );
        await h.RefreshAsync(vm);
        vm.DiffItems.Single(i => i.Kind == SchemaDiffKind.AlterColumn).IsSelected = true;

        return vm;
    }

    /// <summary>保存したファイルの先頭のコメントの行（最初の空行まで）</summary>
    private static string[] SavedHeader(string path) =>
        File.ReadAllText(path).Split("\r\n\r\n")[0].Split("\r\n");

    /// <summary>同期のダイアログのスクリプトの保存（確認・取り消し・失敗・最中・方言ごとの先頭のコメント）</summary>
    private static IEnumerable<ScenarioRow<ImportSyncCase>> SyncSaveRows() =>
        [
            .. SaveDialects.Select(dialect =>
                Row(
                    $"sync-dialog-save-writes-header-and-script-{dialect.Id}",
                    "警告の無いスクリプトは確認なしで保存でき、先頭のコメントが方言・比べた DB の名前・その方言の注意を英語で書く",
                    [(SyncDiff, Save)],
                    async h =>
                    {
                        using var folder = new TestTempFolder();
                        var path = Path.Combine(folder.Path, "sync.sql");
                        var (live, target) = AddColumnScenario();
                        var provider = ImportSyncHarness.SyncProvider(dialect.Create(), live);
                        var vm = h.CreateSync(
                            provider,
                            new DbConnectionSettings
                            {
                                Host = "secret-host",
                                UserId = "secret-user",
                                Password = "secret-password",
                                Database = "shop",
                                ServiceName = "SHOPPDB",
                                FilePath = @"C:\secret-folder\shop.db",
                            },
                            target
                        );
                        await h.RefreshAsync(vm);

                        h.Save(vm, path).Should().BeTrue();

                        h.Dialogs.WarningConfirmMessages.Should().BeEmpty();
                        h.Files.LastSaveInitialFileName.Should().Be("schema-sync.sql");
                        h.Dialogs.InformationMessages.Should()
                            .Equal(string.Format(DbStrings.SchemaSync_SaveSucceeded, path));
                        var header = SavedHeader(path);
                        var notes = provider.SyncScriptBuilder.ManualRunNotes.Comments;
                        header
                            .Should()
                            .Equal([
                                "-- Schema sync script generated by QuickER",
                                $"-- Database type: {dialect.DisplayName}",
                                $"-- Compared with database: {dialect.ConnectedName}",
                                "--",
                                "-- This script fits only the definition of the database it was compared with. If that definition has changed, compare again.",
                                .. notes.Select(note => $"-- {note}"),
                            ]);
                        string.Join("\n", notes).Should().ContainAll(dialect.Phrases);
                        // 先頭のコメントもクライアントが読む（SQL*Plus はコメントの中のアンパサンドも置換変数として読む）
                        notes.Should().OnlyContain(note => !note.Contains('&'));
                        header.Should().OnlyContain(line => !CjkText.Pattern.IsMatch(line));
                        File.ReadAllText(path).Should().NotContain("secret-");
                    }
                )
            ),
            Row(
                "sync-dialog-save-rebuild-confirms-with-tables",
                "作り直しを伴うスクリプトの保存は、作り直す表を詳細に並べて確かめ、同じ一覧をファイルの先頭にも書く",
                [(SyncDiff, Save)],
                async h =>
                {
                    using var folder = new TestTempFolder();
                    var path = Path.Combine(folder.Path, "sync.sql");
                    var vm = await RebuildDialogAsync(h);

                    h.Save(vm, path).Should().BeTrue();

                    var (message, details, _) = h
                        .Dialogs.WarningConfirmDetailsMessages.Should()
                        .ContainSingle()
                        .Subject;
                    message
                        .Should()
                        .Be(string.Format(DbStrings.SchemaSync_SaveConfirmRebuildDestructive, 1));
                    details
                        .Should()
                        .StartWith(DbStrings.SchemaSync_ExecuteConfirmRebuildTablesHeader);
                    SavedHeader(path)
                        .Should()
                        .ContainInOrder(
                            "-- This script contains destructive changes (drops or type changes).",
                            "--",
                            "--   • Customer"
                        );
                }
            ),
            Row(
                "sync-dialog-save-destructive-only-confirms",
                "作り直しも計画の警告も無い破壊的変更の保存は、詳細の無い確認を出し、ファイルの先頭にも書く",
                [(SyncDiff, Save)],
                async h =>
                {
                    using var folder = new TestTempFolder();
                    var path = Path.Combine(folder.Path, "sync.sql");
                    var (live, target) = AlterColumnScenario("int", "bigint");
                    var vm = h.CreateSync(
                        ImportSyncHarness.SyncProvider(new SqlServerProvider(), live),
                        new DbConnectionSettings { Database = "shop" },
                        target
                    );
                    await h.RefreshAsync(vm);
                    vm.DiffItems.Single(i => i.Kind == SchemaDiffKind.AlterColumn).IsSelected =
                        true;

                    h.Save(vm, path).Should().BeTrue();

                    h.Dialogs.WarningConfirmDetailsMessages.Should().BeEmpty();
                    h.Dialogs.WarningConfirmMessages.Should()
                        .Equal(DbStrings.SchemaSync_SaveConfirmDestructive);
                    SavedHeader(path)[^1]
                        .Should()
                        .Be("-- This script contains destructive changes (drops or type changes).");
                }
            ),
            Row(
                "sync-dialog-save-warnings-only-confirms",
                "破壊的変更の無い計画の警告だけでも保存の前に確かめ、ファイルの先頭に警告を英語で書く",
                [(SyncDiff, Save)],
                async h =>
                {
                    using var folder = new TestTempFolder();
                    var path = Path.Combine(folder.Path, "sync.sql");
                    var (live, target, added) = WarningOnlyScenario();
                    var vm = h.CreateSync(
                        ImportSyncHarness.SyncProvider(new PostgreSqlProvider(), live),
                        new DbConnectionSettings { Database = "shop" },
                        target,
                        [added]
                    );
                    await h.RefreshAsync(vm);

                    h.Save(vm, path).Should().BeTrue();

                    var (message, details, _) = h
                        .Dialogs.WarningConfirmDetailsMessages.Should()
                        .ContainSingle()
                        .Subject;
                    message.Should().Be(DbStrings.SchemaSync_SaveConfirmWarnings);
                    details.Should().Contain("FK_child_parent");
                    SavedHeader(path)
                        .Should()
                        .Contain(line => line.Contains("FK_child_parent"))
                        .And.NotContain(line => line.Contains("destructive"));
                }
            ),
            Row(
                "sync-dialog-save-new-table-on-rebuild-dialect-does-not-confirm",
                "再構築の方言の新しい表だけのスクリプトは、作り直しに数えず確認なしで保存する",
                [(SyncDiff, Save)],
                async h =>
                {
                    using var folder = new TestTempFolder();
                    var vm = h.CreateSync(
                        ImportSyncHarness.SyncProvider(new SqliteProvider()),
                        new DbConnectionSettings { FilePath = "shop.db" },
                        [TableOf("Customer", Col("Id", "INTEGER", pk: true))]
                    );
                    await h.RefreshAsync(vm);

                    h.Save(vm, Path.Combine(folder.Path, "sync.sql")).Should().BeTrue();

                    h.Dialogs.WarningConfirmMessages.Should().BeEmpty();
                    h.Dialogs.WarningConfirmDetailsMessages.Should().BeEmpty();
                }
            ),
            Row(
                "sync-dialog-save-declined-or-cancelled-keeps-existing-file",
                "確認を断るか保存先の選択を取り消すと、何も書かず何も知らせない",
                [(SyncDiff, Save)],
                async h =>
                {
                    using var folder = new TestTempFolder();
                    var path = Path.Combine(folder.Path, "sync.sql");
                    File.WriteAllText(path, "-- mine");
                    var vm = await RebuildDialogAsync(h);

                    h.Dialogs.ConfirmResult = false;
                    h.Save(vm, path).Should().BeFalse();
                    h.Files.SaveDialogCallCount.Should().Be(0);

                    h.Dialogs.ConfirmResult = true;
                    h.Save(vm, null).Should().BeFalse();
                    h.Files.SaveDialogCallCount.Should().Be(1);

                    File.ReadAllText(path).Should().Be("-- mine");
                    h.Dialogs.InformationMessages.Should().BeEmpty();
                }
            ),
            Row(
                "sync-dialog-save-failure-keeps-existing-file-and-reports",
                "書き込みに失敗したらモーダルで知らせて既存のファイルを元のまま残し、書けるようになれば上書きできる",
                [(SyncDiff, Save)],
                async h =>
                {
                    using var folder = new TestTempFolder();
                    var path = Path.Combine(folder.Path, "sync.sql");
                    File.WriteAllText(path, "-- mine");
                    var vm = await RebuildDialogAsync(h);

                    using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        h.Save(vm, path)
                            .Should()
                            .BeFalse("ほかのプロセスが掴んだファイルは置き換えられない");
                    }

                    h.Dialogs.ErrorMessages.Should()
                        .ContainSingle()
                        .Which.Should()
                        .StartWith(DbStrings.SchemaSync_SaveFailedMessage);
                    File.ReadAllText(path).Should().Be("-- mine");
                    Directory.GetFiles(folder.Path).Should().Equal(path);

                    h.Save(vm, path).Should().BeTrue();
                }
            ),
            Row(
                "sync-dialog-save-without-script-does-nothing",
                "スクリプトが空のとき（再計算の前・何も選んでいない・取り直しの失敗の後）は保存できず、直接呼んでも何もしない",
                [(SyncFresh, Save), (SyncDiff, Save)],
                async h =>
                {
                    using var folder = new TestTempFolder();
                    var path = Path.Combine(folder.Path, "sync.sql");
                    var (live, target) = AddColumnScenario();
                    var provider = ImportSyncHarness.SyncProvider(new SqliteProvider(), live);
                    var vm = h.CreateSync(
                        provider,
                        new DbConnectionSettings { FilePath = "shop.db" },
                        target
                    );

                    void CannotSave()
                    {
                        vm.SaveScriptCommand.CanExecute(null).Should().BeFalse();
                        h.Save(vm, path).Should().BeFalse();
                    }

                    CannotSave();

                    await h.RefreshAsync(vm);
                    vm.SaveScriptCommand.CanExecute(null).Should().BeTrue();

                    h.DeselectAll(vm);
                    CannotSave();

                    h.SelectAll(vm);
                    vm.SaveScriptCommand.CanExecute(null).Should().BeTrue();

                    provider.Importer.Fail("network down");
                    await h.RefreshAsync(vm);
                    CannotSave();

                    File.Exists(path).Should().BeFalse();
                }
            ),
            Row(
                "sync-dialog-save-while-busy-does-nothing",
                "再計算の最中と実行の最中は、画面にスクリプトが残っていても保存できず、直接呼んでも何もしない",
                [(SyncBusy, Save)],
                async h =>
                {
                    using var folder = new TestTempFolder();
                    var path = Path.Combine(folder.Path, "sync.sql");
                    var (live, target) = AddColumnScenario();
                    var provider = ImportSyncHarness.SyncProvider(new SqliteProvider(), live);
                    var vm = h.CreateSync(
                        provider,
                        new DbConnectionSettings { FilePath = "shop.db" },
                        target
                    );
                    await h.RefreshAsync(vm);

                    var reading = provider.Importer.Hold();
                    var refreshing = h.RefreshAsync(vm);
                    vm.IsBusy.Should().BeTrue();
                    h.Save(vm, path).Should().BeFalse();
                    reading.SetResult(live);
                    await refreshing.WaitAsync(
                        TimeSpan.FromSeconds(60),
                        TestContext.Current.CancellationToken
                    );

                    vm.ScriptPreview = "SELECT 1;";
                    var running = provider.Executor.Hold();
                    var executing = h.ExecuteAsync(vm);
                    await running.Started.Task.WaitAsync(
                        TimeSpan.FromSeconds(60),
                        TestContext.Current.CancellationToken
                    );
                    vm.IsExecuting.Should().BeTrue();
                    vm.ScriptPreview.Should().NotBeEmpty();
                    h.Save(vm, path).Should().BeFalse();
                    running.Release.SetResult();
                    await executing.WaitAsync(
                        TimeSpan.FromSeconds(60),
                        TestContext.Current.CancellationToken
                    );

                    File.Exists(path).Should().BeFalse();
                }
            ),
            Row(
                "sync-dialog-save-writes-what-was-confirmed",
                "確認が出ている間に選択が変わっても、確かめた時点のスクリプト・警告・破壊的変更の知らせをそろえて書く",
                [(SyncDiff, Save)],
                async h =>
                {
                    using var folder = new TestTempFolder();
                    var path = Path.Combine(folder.Path, "sync.sql");
                    var vm = await RebuildDialogAsync(h);
                    var confirmed = vm.ScriptPreview;
                    h.Dialogs.OnConfirmWarningDetails = () => h.DeselectAll(vm);

                    h.Save(vm, path).Should().BeTrue();

                    vm.ScriptPreview.Should().BeEmpty("確認の間に選択を外した");
                    File.ReadAllText(path).Should().EndWith(confirmed);
                    SavedHeader(path)
                        .Should()
                        .Contain(
                            "-- This script contains destructive changes (drops or type changes)."
                        )
                        .And.Contain("--   • Customer");
                }
            ),
            Row(
                "sync-dialog-save-database-name-with-line-breaks-stays-in-comment",
                "改行として読まれる文字を含む DB の名前も、コメントの 1 行に収まる",
                [(SyncDiff, Save)],
                async h =>
                {
                    using var folder = new TestTempFolder();
                    var path = Path.Combine(folder.Path, "sync.sql");
                    var (live, target) = AddColumnScenario();
                    var vm = h.CreateSync(
                        ImportSyncHarness.SyncProvider(new PostgreSqlProvider(), live),
                        new DbConnectionSettings
                        {
                            Database =
                                "shop\r\n\r\nDROP TABLE a;\rDROP TABLE b;\u2028DROP TABLE c;",
                        },
                        target
                    );
                    await h.RefreshAsync(vm);

                    h.Save(vm, path).Should().BeTrue();

                    SavedHeader(path)[2]
                        .Should()
                        .Be(
                            "-- Compared with database: shop    DROP TABLE a; DROP TABLE b; DROP TABLE c;"
                        );
                }
            ),
            Row(
                "sync-dialog-save-file-does-not-follow-display-language",
                "画面の確認は表示言語で出し、ファイルは表示言語に依らず同じ英語で書く。保存の後の表示言語は元のまま",
                [(SyncDiff, Save)],
                async h =>
                {
                    using var folder = new TestTempFolder();
                    var vm = await RebuildDialogAsync(h);
                    var previous = CultureInfo.CurrentUICulture;
                    var files = new List<byte[]>();

                    try
                    {
                        foreach (var language in new[] { "ja-JP", "en-US" })
                        {
                            var path = Path.Combine(folder.Path, $"{language}.sql");
                            CultureInfo.CurrentUICulture = new CultureInfo(language);

                            h.Save(vm, path).Should().BeTrue();

                            CultureInfo.CurrentUICulture.Name.Should().Be(language);
                            files.Add(File.ReadAllBytes(path));
                            SavedHeader(path)
                                .Should()
                                .OnlyContain(line => !CjkText.Pattern.IsMatch(line));
                        }
                    }
                    finally
                    {
                        CultureInfo.CurrentUICulture = previous;
                    }

                    files[0].Should().Equal(files[1]);
                    var shown = h.Dialogs.WarningConfirmDetailsMessages;
                    CjkText.Pattern.IsMatch(shown[0].Details).Should().BeTrue();
                    CjkText.Pattern.IsMatch(shown[1].Details).Should().BeFalse();
                }
            ),
        ];
}
