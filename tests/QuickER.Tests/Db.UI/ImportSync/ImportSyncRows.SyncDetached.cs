using System.IO;
using AwesomeAssertions;
using QuickER.Db.UI;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.Oracle;
using QuickER.Provider.SqlServer;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncOp;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncState;
using DbStrings = QuickER.Db.UI.Resources.Strings;

namespace QuickER.Tests.Db.UI.ImportSync;

/// <summary>同期が外す制約の知らせの行（位置・件数・ファイルとの一致は、組の不変条件 29 が見る）</summary>
internal static partial class ImportSyncRows
{
    /// <summary>行き先の違う制約を 1 つずつ持つ DB と、その全部を変える図（説明は行き先ごとの期待の側にある）</summary>
    /// <param name="key">外部キーの両端の列の、今の型</param>
    /// <param name="changedKey">外部キーの両端の列の、図の型（外部キーを張ったままでは変えられない組）</param>
    /// <param name="text">ほかの列の型</param>
    /// <param name="diagram">図の側か</param>
    private static SchemaImportResult DetachedWorld(
        string key,
        string changedKey,
        string text,
        bool diagram
    )
    {
        var customers = TableOf("customers", Col("id", diagram ? changedKey : key, pk: true));
        var staff = TableOf("staff", Col("id", key, pk: true));
        var orders = TableOf(
            "orders",
            Col("no", key, pk: true),
            Col("customer_id", diagram ? changedKey : key),
            Col("staff_id", key),
            Col("code", text),
            Col("shop", text)
        );
        var tags = TableOf("tags", Col("id", key, pk: !diagram), Col("name", text, pk: diagram));
        orders.UniqueConstraints.Add(
            new UniqueConstraint
            {
                Name = "uq_code",
                ColumnIds = diagram
                    ? [orders.Columns[3].Id, orders.Columns[4].Id]
                    : [orders.Columns[3].Id],
            }
        );
        tags.UniqueConstraints.Add(
            new UniqueConstraint { Name = "uq_name", ColumnIds = [tags.Columns[1].Id] }
        );

        if (!diagram)
        {
            var old = Col("old_no", text);
            orders.Columns.Add(old);
            orders.UniqueConstraints.Add(
                new UniqueConstraint { Name = "uq_old_no", ColumnIds = [old.Id] }
            );
        }

        return new SchemaImportResult
        {
            PrimaryKeyNames = [],
            AutoIncrementColumns = [],
            DatabaseObjects = [],
            Entities = [customers, staff, orders, tags],
            Relationships =
            [
                Reference(customers, orders.Columns[1], "fk_customer"),
                Reference(staff, orders.Columns[2], diagram ? "fk_clerk" : "fk_staff"),
            ],
        };

        Relationship Reference(Entity parent, Column child, string name) =>
            new()
            {
                SourceEntityId = parent.Id,
                TargetEntityId = orders.Id,
                Type = RelationshipType.OneToMany,
                ColumnPairs = [new(parent.Columns[0].Id, child.Id)],
                ConstraintName = name,
            };
    }

    /// <summary>行き先の違う制約を全部変える同期のダイアログを作り、一意制約 <c>uq_old_no</c> の削除のほかを全部選ぶ</summary>
    private static async Task<SchemaSyncDialogViewModel> OpenDetached(
        ImportSyncHarness h,
        IDatabaseProvider dialect
    )
    {
        var (key, changedKey, text) = dialect.Name switch
        {
            DialectNames.Oracle => ("VARCHAR2(10)", "NUMBER(10)", "VARCHAR2(20)"),
            DialectNames.MySql => ("int", "bigint", "varchar(20)"),
            _ => ("int", "bigint", "nvarchar(20)"),
        };
        var target = DetachedWorld(key, changedKey, text, diagram: true);
        var vm = h.CreateSync(
            ImportSyncHarness.SyncProvider(
                dialect,
                DetachedWorld(key, changedKey, text, diagram: false)
            ),
            new DbConnectionSettings { Database = "shop", ServiceName = "SHOP" },
            target.Entities,
            target.Relationships
        );
        // Oracle は同じ定義の外部キーを 2 本持てないので、名前を変えた追加は、元の名前の削除を待つ
        h.AwaitedBy = item =>
            dialect.Name == DialectNames.Oracle && item.Kind == SchemaDiffKind.AddForeignKey
                ? vm.DiffItems.Where(i => i.Kind == SchemaDiffKind.DropForeignKey)
                : [];
        await h.RefreshAsync(vm);
        h.SelectAll(vm);
        // 削除を選んだ一意制約は知らせに入らないので、列の削除だけを選んで、列と一緒に消えるようにする
        h.Choose(
            vm,
            vm.DiffItems.Single(i =>
                i.Kind == SchemaDiffKind.DropUniqueConstraint
                && i.UniqueConstraintName == "uq_old_no"
            ),
            false
        );
        return vm;
    }

    /// <summary>同期が外す制約の知らせ（行き先ごとの文・保存の確認・ほかの段落との並び）</summary>
    private static IEnumerable<ScenarioRow<ImportSyncCase>> SyncDetachedRows() =>
        [
            .. new (string Id, Func<IDatabaseProvider> Create, string[] NotAddedBack)[]
            {
                // MySQL は主キーと同じ列の一意制約を持てるので、uq_name は外さない
                (
                    "mysql",
                    () => new MySqlProvider(),
                    [
                        "--   • orders.uq_old_no — UNIQUE (old_no) (will be removed with its column or table)",
                    ]
                ),
                (
                    "oracle",
                    () => new OracleProvider(),
                    [
                        "--   • tags.uq_name — UNIQUE (name) (will be replaced by the new primary key)",
                        "--   • orders.uq_old_no — UNIQUE (old_no) (will be removed with its column or table)",
                    ]
                ),
            }.Select(dialect =>
                Row(
                    $"sync-dialog-detached-names-every-fate-{dialect.Id}",
                    "保存する SQL の先頭は、外す制約を、付け直す・変えて付け直す・付け直さないに分けて、名前と定義つきで全部挙げる",
                    [(SyncDiff, Save), (SyncDiff, Confirm)],
                    async h =>
                    {
                        using var folder = new TestTempFolder();
                        var path = Path.Combine(folder.Path, "sync.sql");
                        var vm = await OpenDetached(h, dialect.Create());

                        h.Save(vm, path).Should().BeTrue();

                        SavedHeader(path)
                            .SkipWhile(line => !line.Contains("removes the constraints"))
                            .Should()
                            .Equal([
                                "-- This script removes the constraints below.",
                                "-- If it stops partway, some of them may stay removed.",
                                "-- Before you run it, also save the restore script with \"Save Restore SQL\".",
                                "--",
                                "-- Added back later (1):",
                                "--   • orders.fk_customer — FOREIGN KEY (customer_id) → customers (id)",
                                "--",
                                "-- Added back with a new name or definition (3):",
                                "--   • orders.fk_staff — FOREIGN KEY (staff_id) → staff (id)",
                                "--   • orders.uq_code — UNIQUE (code)",
                                "--   • tags — PRIMARY KEY (id)",
                                "--",
                                $"-- Not added back ({dialect.NotAddedBack.Length}):",
                                .. dialect.NotAddedBack,
                            ]);
                        h.Dialogs.ConfirmResult = false;
                        await h.ExecuteAsync(vm);
                        h.Dialogs.WarningConfirmDetailsMessages[^1]
                            .Details.Should()
                            .Contain(DbStrings.SchemaSync_DetachedByExecute)
                            .And.Contain("orders.fk_customer — FOREIGN KEY");
                    }
                )
            ),
            Row(
                "sync-dialog-detached-not-announced-when-rolled-back",
                "失敗すると全部が巻き戻る方言では、同じ制約を外して付け直しても、保存と実行の確認で知らせない",
                [(SyncDiff, Save), (SyncDiff, Confirm)],
                async h =>
                {
                    using var folder = new TestTempFolder();
                    var path = Path.Combine(folder.Path, "sync.sql");
                    var vm = await OpenDetached(h, new SqlServerProvider());
                    vm.Restore.SavePlannedCommand.CanExecute(null)
                        .Should()
                        .BeTrue("場面の前提：同期が制約を外す");

                    h.Save(vm, path).Should().BeTrue();
                    await h.ExecuteAsync(vm);

                    SavedHeader(path)
                        .Should()
                        .NotContain(line => line.Contains("removes the constraints"));
                    h.Dialogs.WarningConfirmDetailsMessages[^1]
                        .Details.Should()
                        .NotContain(DbStrings.SchemaSync_DetachedByExecute);
                }
            ),
            Row(
                "sync-dialog-detached-below-stops-and-missing",
                "前の同期で外れたままの制約があり、次の同期も止まるときの確認は、止まる変更 → 外れたままの制約 → 外す制約の順に知らせる",
                [(SyncMissing, Confirm)],
                async h =>
                {
                    var sync = new StoppedSync(h, diagramForeignKeyName: "fk_orders_buyers");
                    sync.Steps.Enqueue(sync.StopsAfterDropping(UniqueName));
                    await sync.RunAsync(restore: false);
                    var alter = sync.Dialog.DiffItems.First(i =>
                        i.Kind == SchemaDiffKind.AlterColumn
                    );
                    h.SelectAll(sync.Dialog);
                    h.Choose(sync.Dialog, alter, false);
                    h.RefusedByDatabase = item => item.Kind == SchemaDiffKind.AddForeignKey;
                    h.Dialogs.ConfirmResult = false;

                    await h.ExecuteAsync(sync.Dialog);

                    var details = h.Dialogs.WarningConfirmDetailsMessages[^1].Details;
                    string[] headers =
                    [
                        DbStrings.SchemaSync_StopsHeader,
                        DbStrings.SchemaSync_ExecuteConfirmMissing,
                        DbStrings.SchemaSync_DetachedByExecute,
                    ];
                    headers
                        .Select(header => details.IndexOf(header, StringComparison.Ordinal))
                        .Should()
                        .NotContain(-1)
                        .And.BeInAscendingOrder();
                }
            ),
        ];
}
