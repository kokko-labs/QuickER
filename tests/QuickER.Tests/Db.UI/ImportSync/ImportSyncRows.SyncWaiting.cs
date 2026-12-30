using AwesomeAssertions;
using QuickER.Db.UI;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.SqlServer;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncOp;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncState;

namespace QuickER.Tests.Db.UI.ImportSync;

/// <summary>ほかの変更を待つ追加の行（自動で選ぶのは待つ相手が全部選ばれたときだけであることは、組の不変条件 27 が見る）</summary>
internal static partial class ImportSyncRows
{
    /// <summary>
    /// 表 <c>NewOrders</c> の追加が、消える表 <c>Orders</c>・<c>Items</c> の一意制約の名前を 1 つずつ引き継ぐ図と DB
    /// </summary>
    /// <param name="alsoItems">2 つ目の表 <c>Items</c> の名前も引き継ぐか（偽なら <c>Items</c> は両方に残る）</param>
    private static (SchemaImportResult Live, Entity[] Target) WaitingAddScenario(bool alsoItems)
    {
        static Entity Keyed(string name, params string[] uniques)
        {
            var table = TableOf(name, Col("Id", "int", pk: true), Col("A", "int"), Col("B", "int"));

            for (var i = 0; i < uniques.Length; i++)
            {
                table.UniqueConstraints.Add(Unique(uniques[i], table.Columns[i + 1]));
            }

            return table;
        }

        var live = new SchemaImportResult
        {
            PrimaryKeyNames = [],
            AutoIncrementColumns = [],
            DatabaseObjects = [],
            Entities = [Keyed("Orders", "UQ_keep"), Keyed("Items", "UQ_items")],
        };

        return (
            live,
            alsoItems
                ? [Keyed("NewOrders", "UQ_keep", "UQ_items")]
                : [Keyed("NewOrders", "UQ_keep"), Keyed("Items", "UQ_items")]
        );
    }

    private static SchemaDiffItem Change(
        SchemaSyncDialogViewModel vm,
        SchemaDiffKind kind,
        string table
    ) => vm.DiffItems.Single(item => item.Kind == kind && item.TableName == table);

    /// <summary>待つ追加と、待つ相手の変更（組の不変条件 27 が読む）</summary>
    private static IEnumerable<SchemaDiffItem> AwaitedByNewOrders(
        SchemaSyncDialogViewModel vm,
        SchemaDiffItem item
    ) =>
        item.Kind == SchemaDiffKind.AddTable
            ? vm.DiffItems.Where(other => other.Kind == SchemaDiffKind.DropTable)
            : [];

    /// <summary>待つ追加のある差分を出す（手の <c>RemoveOrders</c> は、ほかの人が DB の表 <c>Orders</c> を消したことにする）</summary>
    private static async Task<(SchemaSyncDialogViewModel Vm, Action RemoveOrders)> OpenWaiting(
        ImportSyncHarness h,
        bool alsoItems = false
    )
    {
        var (live, target) = WaitingAddScenario(alsoItems);
        var provider = ImportSyncHarness.SyncProvider(new SqlServerProvider(), live);
        var vm = h.CreateSync(provider, null, target);
        h.AwaitedBy = item => AwaitedByNewOrders(vm, item);
        await h.RefreshAsync(vm);

        return (
            vm,
            () =>
                provider.Importer.Result = new SchemaImportResult
                {
                    PrimaryKeyNames = [],
                    AutoIncrementColumns = [],
                    DatabaseObjects = [],
                    Entities = [live.Entities[1]],
                }
        );
    }

    private static IEnumerable<ScenarioRow<ImportSyncCase>> SyncWaitingRows()
    {
        yield return Row(
            "sync-dialog-waiting-add-starts-unselected-and-is-selected-once-name-is-free",
            "一意制約の名前を保って名前を変えた表の追加は初めから外れていて、古い表が DB から消えた後の取り直しでは普通の追加として選ばれる",
            [(SyncDiff, Refresh)],
            async h =>
            {
                var (vm, removeOrders) = await OpenWaiting(h);
                Change(vm, SchemaDiffKind.AddTable, "NewOrders").IsSelected.Should().BeFalse();

                removeOrders();
                await h.RefreshAsync(vm);

                Change(vm, SchemaDiffKind.AddTable, "NewOrders").IsSelected.Should().BeTrue();
            }
        );
        yield return Row(
            "sync-dialog-waiting-add-follows-the-awaited-drop",
            "古い表の削除を選ぶと、待っていた追加も選ばれ、削除を外し直しても追加は選ばれたまま",
            [(SyncDiff, Select)],
            async h =>
            {
                var (vm, _) = await OpenWaiting(h);
                var add = Change(vm, SchemaDiffKind.AddTable, "NewOrders");
                var drop = Change(vm, SchemaDiffKind.DropTable, "Orders");
                add.IsSelected.Should().BeFalse();

                h.Choose(vm, drop, true);
                add.IsSelected.Should().BeTrue();

                h.Choose(vm, drop, false);
                add.IsSelected.Should().BeTrue();
            }
        );
        yield return Row(
            "sync-dialog-waiting-add-stays-until-every-awaited-change-is-selected",
            "2 つの表の名前を待つ追加は、片方の表の削除だけでは選ばれず、両方を選んで初めて選ばれる",
            [(SyncDiff, Select)],
            async h =>
            {
                var (vm, _) = await OpenWaiting(h, alsoItems: true);
                var add = Change(vm, SchemaDiffKind.AddTable, "NewOrders");
                add.IsSelected.Should().BeFalse();

                h.Choose(vm, Change(vm, SchemaDiffKind.DropTable, "Orders"), true);
                add.IsSelected.Should().BeFalse();

                h.Choose(vm, Change(vm, SchemaDiffKind.DropTable, "Items"), true);
                add.IsSelected.Should().BeTrue();
            }
        );
        yield return Row(
            "sync-dialog-waiting-add-deselected-by-user-does-not-follow",
            "利用者が外した追加は、待つ相手の削除を選んでも選ばれない",
            [(SyncDiff, Select)],
            async h =>
            {
                var (vm, _) = await OpenWaiting(h);
                var add = Change(vm, SchemaDiffKind.AddTable, "NewOrders");
                h.Choose(vm, add, true);
                h.Choose(vm, add, false);

                h.Choose(vm, Change(vm, SchemaDiffKind.DropTable, "Orders"), true);

                add.IsSelected.Should().BeFalse();
            }
        );
        yield return Row(
            "sync-dialog-deselect-all-keeps-waiting-add-off-after-name-is-free",
            "全解除の後は、待っていた追加も、名前が空いた後の取り直しで選ばれない",
            [(SyncDiff, Select), (SyncDiff, Refresh)],
            async h =>
            {
                var (vm, removeOrders) = await OpenWaiting(h);
                h.DeselectAll(vm);
                removeOrders();

                await h.RefreshAsync(vm);

                Change(vm, SchemaDiffKind.AddTable, "NewOrders").IsSelected.Should().BeFalse();
            }
        );
    }
}
