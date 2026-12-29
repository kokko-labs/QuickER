using AwesomeAssertions;
using QuickER.Provider;
using QuickER.Provider.PostgreSql;
using QuickER.Provider.SqlServer;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncOp;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncState;

namespace QuickER.Tests.Db.UI.ImportSync;

/// <summary>既定のスキーマで修飾した表の名前（SQL Server の <c>dbo.</c>・PostgreSQL の <c>public.</c>）を持つ図の同期のダイアログの行</summary>
internal static partial class ImportSyncRows
{
    private static IEnumerable<ScenarioRow<ImportSyncCase>> SyncDefaultSchemaRows()
    {
        foreach (
            var (provider, schema) in new (IDatabaseProvider, string)[]
            {
                (new SqlServerProvider(), "dbo"),
                (new PostgreSqlProvider(), "public"),
            }
        )
        {
            yield return Row(
                $"sync-dialog-default-schema-name-{schema}-column-order-is-compared",
                "既定のスキーマで修飾した表も、DB の同じ表と列の並びを比べて違いを案内する",
                [(SyncDiff, Refresh)],
                async h =>
                {
                    var vm = h.CreateSync(
                        ImportSyncHarness.SyncProvider(
                            provider,
                            new SchemaImportResult
                            {
                                PrimaryKeyNames = [],
                                AutoIncrementColumns = [],
                                DatabaseObjects = [],
                                Entities =
                                [
                                    TableOf(
                                        "Orders",
                                        Col("Id", "int", pk: true),
                                        Col("A", "int"),
                                        Col("B", "int")
                                    ),
                                ],
                            }
                        ),
                        null,
                        [
                            TableOf(
                                $"{schema}.Orders",
                                Col("Id", "int", pk: true),
                                Col("B", "int"),
                                Col("A", "int")
                            ),
                        ]
                    );

                    await h.RefreshAsync(vm);

                    var item = vm.DiffItems.Should().ContainSingle().Subject;
                    item.Kind.Should().Be(SchemaDiffKind.RebuildTable);
                    item.TableName.Should().Be("Orders");
                }
            );
            yield return Row(
                $"sync-dialog-default-schema-name-{schema}-beside-plain-name-is-refused",
                "修飾した名前と修飾の無い名前の両方を持つ図は、差分を出さずに両方の名前をステータス行で知らせる",
                [(SyncDiff, Refresh)],
                async h =>
                {
                    var vm = h.CreateSync(
                        ImportSyncHarness.SyncProvider(
                            provider,
                            new SchemaImportResult
                            {
                                PrimaryKeyNames = [],
                                AutoIncrementColumns = [],
                                DatabaseObjects = [],
                                Entities = [TableOf("Orders", Col("Id", "int", pk: true))],
                            }
                        ),
                        null,
                        [
                            TableOf("Orders", Col("Id", "int", pk: true)),
                            TableOf($"{schema}.Orders", Col("Id", "int", pk: true)),
                        ]
                    );

                    await h.RefreshAsync(vm);

                    vm.DiffItems.Should().BeEmpty();
                    vm.ScriptPreview.Should().BeEmpty();
                    vm.StatusMessage.Should().Contain($"{schema}.Orders");
                }
            );
            yield return Row(
                $"sync-dialog-table-schema-reaches-import-and-diff-{schema}",
                "図のスキーマの名前が取込と差分の両方へ届き、その名前を付けた表を、取込が素の名前で返す表と組む",
                [(SyncDiff, Refresh)],
                async h =>
                {
                    var sync = ImportSyncHarness.SyncProvider(
                        provider,
                        new SchemaImportResult
                        {
                            PrimaryKeyNames = [],
                            AutoIncrementColumns = [],
                            DatabaseObjects = [],
                            Entities = [TableOf("Orders", Col("Id", "int", pk: true))],
                        }
                    );
                    var vm = h.CreateSync(
                        sync,
                        null,
                        [TableOf("app.Orders", Col("Id", "int", pk: true))],
                        tableSchema: "app"
                    );

                    await h.RefreshAsync(vm);

                    sync.Importer.LastTableSchema.Should().Be("app");
                    vm.DiffItems.Should().BeEmpty();
                }
            );
        }
    }
}
