using System.IO;
using AwesomeAssertions;
using QuickER.Db.UI;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.Oracle;
using QuickER.Provider.PostgreSql;
using QuickER.Provider.SqlServer;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncOp;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncState;
using DbStrings = QuickER.Db.UI.Resources.Strings;

namespace QuickER.Tests.Db.UI.ImportSync;

/// <summary>DB が必ず断る変更を選んだままの実行と保存の行（要約と詳細の先頭で知らせることは、組の不変条件 28 が見る）</summary>
internal static partial class ImportSyncRows
{
    /// <summary>外部キーの両端の型を断る方言と、断られる型の組（子の今の型・親の型）</summary>
    private static readonly (
        string Id,
        Func<IDatabaseProvider> Create,
        string ChildType,
        string ParentType,
        bool KeepsEarlierChanges
    )[] StopDialects =
    [
        ("sqlserver", () => new SqlServerProvider(), "int", "bigint", false),
        ("postgresql", () => new PostgreSqlProvider(), "text", "integer", false),
        ("mysql", () => new MySqlProvider(), "int", "bigint", true),
        ("oracle", () => new OracleProvider(), "VARCHAR2(10)", "NUMBER(10)", true),
    ];

    /// <summary>子の列の型を親にそろえてから外部キーを足す図（列の変更は初めから選ばれないので、外部キーの追加が待つ）</summary>
    private static (
        SchemaImportResult Live,
        Entity[] Target,
        Relationship Added
    ) RefusedTypesScenario(string childType, string parentType)
    {
        var parent = TableOf("parent", Col("id", parentType, pk: true));
        var child = TableOf("child", Col("id", parentType, pk: true), Col("parent_id", childType));
        var changed = child.Clone(preserveId: true);
        changed.Columns[1].DataType = parentType;

        return (
            new SchemaImportResult
            {
                PrimaryKeyNames = [],
                AutoIncrementColumns = [],
                DatabaseObjects = [],
                Entities = [parent, child],
            },
            [parent.Clone(preserveId: true), changed],
            new Relationship
            {
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
                Type = RelationshipType.OneToMany,
                ColumnPairs = [new(parent.Columns[0].Id, child.Columns[1].Id)],
                ConstraintName = "FK_child_parent",
            }
        );
    }

    /// <summary>確認の詳細の先頭の段落（行ごと）</summary>
    private static string[] FirstParagraph(string details) =>
        details.ReplaceLineEndings("\n").Split("\n\n")[0].Split('\n');

    private static IEnumerable<ScenarioRow<ImportSyncCase>> SyncStopsRows()
    {
        foreach (var dialect in StopDialects)
        {
            yield return Row(
                $"sync-dialog-stops-names-refused-change-and-companion-{dialect.Id}",
                "型の合わない外部キーの追加だけを選んだ実行の確認は、断られる理由と、一緒に選べば通る列の変更を先頭に出し、承知すれば流す。列の変更も選ぶと出ない",
                [(SyncDiff, Select), (SyncDiff, Confirm)],
                async h =>
                {
                    var (live, target, added) = RefusedTypesScenario(
                        dialect.ChildType,
                        dialect.ParentType
                    );
                    var provider = ImportSyncHarness.SyncProvider(dialect.Create(), live);
                    var vm = h.CreateSync(provider, null, target, [added]);
                    h.AwaitedBy = item =>
                        item.Kind == SchemaDiffKind.AddForeignKey
                            ? vm.DiffItems.Where(i => i.Kind == SchemaDiffKind.AlterColumn)
                            : [];
                    await h.RefreshAsync(vm);
                    var add = vm.DiffItems.Single(i => i.Kind == SchemaDiffKind.AddForeignKey);
                    var alter = vm.DiffItems.Single(i => i.Kind == SchemaDiffKind.AlterColumn);
                    h.Choose(vm, add, true);
                    h.RefusedByDatabase = item => item == add && !alter.IsSelected;
                    h.Dialogs.ConfirmResult = false;

                    await h.ExecuteAsync(vm);

                    FirstParagraph(h.Dialogs.WarningConfirmDetailsMessages[^1].Details)
                        .Should()
                        .Equal([
                            DbStrings.SchemaSync_StopsHeader,
                            .. dialect.KeepsEarlierChanges
                                ? [DbStrings.SchemaSync_StopsKeepsEarlierChanges]
                                : Array.Empty<string>(),
                            $"  • {add.Description}",
                            "    "
                                + string.Format(
                                    DbStrings.SchemaSync_ReasonTypesRefused,
                                    $"child.parent_id {dialect.ChildType} → parent.id {dialect.ParentType}"
                                ),
                            "    " + DbStrings.SchemaSync_StopsPassesWith,
                            $"      - {alter.Description}",
                        ]);

                    h.Choose(vm, alter, true);
                    await h.ExecuteAsync(vm);
                    h.Dialogs.ConfirmResult = true;
                    h.Choose(vm, alter, false);
                    await h.ExecuteAsync(vm);

                    provider.Executor.Calls.Should().Be(1, "止まると知らせても、承知すれば流す");
                }
            );
        }

        yield return Row(
            "sync-dialog-stops-saved-in-english",
            "名前の重なる表の追加と表の削除を選んだ保存は、止まる変更を消える表より前に知らせ、ファイルの先頭にも、変更の名前まで英語で書く",
            [(SyncDiff, Save)],
            async h =>
            {
                using var folder = new TestTempFolder();
                var path = Path.Combine(folder.Path, "sync.sql");
                var (vm, _) = await OpenWaiting(h, alsoItems: true);
                h.Choose(vm, Change(vm, SchemaDiffKind.DropTable, "Items"), true);
                var add = Change(vm, SchemaDiffKind.AddTable, "NewOrders");
                h.Choose(vm, add, true);
                h.RefusedByDatabase = item => item == add;

                h.Save(vm, path).Should().BeTrue();

                SavedHeader(path)
                    .Should()
                    .ContainInConsecutiveOrder(
                        "-- The sync will stop if you run it as it is. The database does not accept the changes below. Clear them in the diff list.",
                        "--   • Create table [NewOrders] (3 columns)",
                        "--     The name \"UQ_keep\" is used by a constraint on table \"Orders\".",
                        "--     It is accepted if you also select:",
                        "--       - Drop table [Orders]"
                    )
                    .And.OnlyContain(line => !CjkText.Pattern.IsMatch(line));
            }
        );
    }
}
