using System.IO;
using AwesomeAssertions;
using QuickER.Db.UI;
using QuickER.Dialects;
using QuickER.Provider;
using QuickER.Provider.Sqlite;
using QuickER.Provider.SqlServer;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncOp;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncState;

namespace QuickER.Tests.Db.UI.ImportSync;

/// <summary>破壊的な変更の確認の行（要約と詳細の知らせは、組の不変条件 20 がどの行でも見る）</summary>
internal static partial class ImportSyncRows
{
    /// <summary>破壊的な変更の組み合わせ（選ぶ項目の種類）</summary>
    private static IEnumerable<(string Slug, SchemaDiffKind[] Kinds)> DestructiveSelections() =>
        [
            ("drop-table", [SchemaDiffKind.DropTable]),
            ("drop-column", [SchemaDiffKind.DropColumn]),
            ("type-change", [SchemaDiffKind.AlterColumn]),
            ("drop-table-and-type-change", [SchemaDiffKind.DropTable, SchemaDiffKind.AlterColumn]),
            (
                "drop-table-column-and-type-change",
                [SchemaDiffKind.DropTable, SchemaDiffKind.DropColumn, SchemaDiffKind.AlterColumn]
            ),
            ("nothing-destructive", []),
        ];

    /// <summary>作り直す方言（SQLite）と作り直さない方言（SQL Server）の、破壊的な変更の実行と保存の確認</summary>
    private static IEnumerable<ScenarioRow<ImportSyncCase>> SyncDestructiveRows()
    {
        foreach (var dialect in new[] { DialectNames.Sqlite, DialectNames.SqlServer })
        {
            foreach (var (slug, kinds) in DestructiveSelections())
            {
                foreach (var save in new[] { false, true })
                {
                    yield return Row(
                        $"sync-dialog-destructive-{(save ? "save" : "execute")}-{dialect}-{slug}-confirm-names-losses",
                        "破壊的な変更が残る確認は、作り直す表の有無に依らずそう知らせ、消える表・列を名指しする",
                        [(SyncDiff, Confirm), (SyncDiff, save ? Save : Apply)],
                        async h =>
                        {
                            using var folder = new TestTempFolder();
                            var vm = await DestructiveAsync(h, dialect, kinds);

                            if (save)
                            {
                                h.Save(vm, Path.Combine(folder.Path, "sync.sql")).Should().BeTrue();
                            }
                            else
                            {
                                await h.ExecuteAsync(vm);
                            }

                            if (kinds.Length == 0 && !save)
                            {
                                h.Dialogs.WarningConfirmMessages.Should().ContainSingle();
                            }
                        }
                    );
                }
            }
        }

        yield return Row(
            "sync-dialog-execute-column-drops-excluded-by-plan-are-not-listed-as-losses",
            "計画が外した列の削除（表に列が残らなくなる）は、消える列として数えず、残る表の削除だけを名指しする",
            [(SyncDiff, Confirm)],
            async h =>
            {
                var live = new SchemaImportResult
                {
                    PrimaryKeyNames = [],
                    AutoIncrementColumns = [],
                    DatabaseObjects = [],
                    Entities =
                    [
                        TableOf("Emptied", Col("A", "int"), Col("B", "int")),
                        TableOf("Old", Col("Id", "int", pk: true)),
                    ],
                };
                h.ExcludedByPlan = item => item.TableName == "Emptied";
                h.Dialogs.ConfirmResult = false;
                var vm = h.CreateSync(
                    ImportSyncHarness.SyncProvider(new SqlServerProvider(), live),
                    new DbConnectionSettings { Database = "shop" },
                    [TableOf("Emptied")]
                );
                await h.RefreshAsync(vm);
                h.SelectAll(vm);
                vm.ScriptPreview.Should().NotContain("DROP COLUMN");

                await h.ExecuteAsync(vm);

                var details = h
                    .Dialogs.WarningConfirmDetailsMessages.Should()
                    .ContainSingle()
                    .Which.Details;
                details.Should().NotContain("Emptied / A" + Environment.NewLine);
            }
        );

        // 逐次の DDL の方言は型の変更が 1 つの文で残り、作り直す方言はまとめた文の中に残る
        foreach (var dialect in new[] { DialectNames.SqlServer, DialectNames.Sqlite })
        {
            yield return Row(
                $"sync-dialog-execute-{dialect}-type-change-left-after-plan-drops-nullability-is-still-destructive",
                "計画が列の変更から NULL 許容化だけを外して型の変更を残すとき、確認は残った型の変更を破壊的な変更として知らせる",
                [(SyncDiff, Confirm)],
                async h =>
                {
                    var sqlite = dialect == DialectNames.Sqlite;
                    var number = sqlite ? "INTEGER" : "int";
                    var live = new SchemaImportResult
                    {
                        PrimaryKeyNames = [],
                        AutoIncrementColumns = [],
                        DatabaseObjects = [],
                        Entities =
                        [
                            TableOf(
                                "Item",
                                Col("Id", number, pk: true),
                                Col("Code", number, pk: true)
                            ),
                        ],
                    };
                    h.Dialogs.ConfirmResult = false;
                    var vm = h.CreateSync(
                        ImportSyncHarness.SyncProvider(
                            sqlite ? new SqliteProvider() : new SqlServerProvider(),
                            live
                        ),
                        new DbConnectionSettings { FilePath = "shop.db", Database = "shop" },
                        [
                            TableOf(
                                "Item",
                                Col("Id", number, pk: true),
                                Col("Code", sqlite ? "TEXT" : "bigint")
                            ),
                        ]
                    );
                    await h.RefreshAsync(vm);

                    // 主キーの変更は選ばない（NULL 許容化だけが計画から外れる）
                    foreach (var item in vm.DiffItems)
                    {
                        item.IsSelected = item.Kind == SchemaDiffKind.AlterColumn;
                    }

                    vm.ScriptPreview.Should()
                        .Contain(sqlite ? "\"Code\" TEXT NOT NULL" : "ALTER COLUMN [Code] bigint");

                    await h.ExecuteAsync(vm);
                }
            );
        }
    }

    /// <summary>Old を消し、Customer の Note を消し Age の型を変え、Fresh を足す差分のうち、指定した種類と追加を選んだダイアログ</summary>
    private static async Task<SchemaSyncDialogViewModel> DestructiveAsync(
        ImportSyncHarness h,
        string dialect,
        SchemaDiffKind[] kinds
    )
    {
        var sqlite = dialect == DialectNames.Sqlite;
        var number = sqlite ? "INTEGER" : "int";
        var text = sqlite ? "TEXT" : "nvarchar(20)";
        var live = new SchemaImportResult
        {
            PrimaryKeyNames = [],
            AutoIncrementColumns = [],
            DatabaseObjects = [],
            Entities =
            [
                TableOf(
                    "Customer",
                    Col("Id", number, pk: true),
                    Col("Age", number),
                    Col("Note", text)
                ),
                TableOf("Old", Col("Id", number, pk: true)),
            ],
        };
        var vm = h.CreateSync(
            ImportSyncHarness.SyncProvider(
                sqlite ? new SqliteProvider() : new SqlServerProvider(),
                live
            ),
            new DbConnectionSettings { FilePath = "shop.db", Database = "shop" },
            [
                TableOf("Customer", Col("Id", number, pk: true), Col("Age", text)),
                TableOf("Fresh", Col("Id", number, pk: true)),
            ]
        );
        await h.RefreshAsync(vm);

        foreach (var item in vm.DiffItems.Where(item => item.IsDestructive))
        {
            item.IsSelected = kinds.Contains(item.Kind);
        }

        vm.DiffItems.Where(item => item.IsSelected && item.IsDestructive)
            .Select(item => item.Kind)
            .Should()
            .BeEquivalentTo(kinds);
        vm.ScriptPreview.Should().NotBeEmpty();

        return vm;
    }
}
