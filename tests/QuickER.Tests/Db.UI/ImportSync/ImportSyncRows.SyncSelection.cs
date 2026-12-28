using AwesomeAssertions;
using QuickER.Db.UI;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.SqlServer;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncOp;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncState;
using DbStrings = QuickER.Db.UI.Resources.Strings;

namespace QuickER.Tests.Db.UI.ImportSync;

/// <summary>差分の取り直しの後の選択の行（外した変更が外れたままかは、組の不変条件 19 がどの行でも見る）</summary>
internal static partial class ImportSyncRows
{
    /// <summary>差分の取り直しが起きる道</summary>
    private enum RefetchBy
    {
        /// <summary>再計算のボタン</summary>
        Refresh,

        /// <summary>実行の失敗の後の取り直し</summary>
        ExecuteFailed,

        /// <summary>実行の例外の後の取り直し</summary>
        ExecuteThrew,

        /// <summary>コミットの後の取り直し</summary>
        Committed,

        /// <summary>失敗して一覧が空になった再計算の後の、成功した再計算</summary>
        FailedRefreshThenRefresh,

        /// <summary>コミットの後の取り直しが失敗して一覧が空になった後の、成功した再計算</summary>
        CommittedRefetchFailedThenRefresh,
    }

    /// <summary>
    /// 同じ種類の変更が、鍵の 1 つの部分（表・列・制約の名前・構成列・参照先の表）だけ違う形で並ぶ図と DB。
    /// 既定で外れている変更（列の削除・型の変更）も持つ
    /// </summary>
    private static (
        SchemaImportResult Live,
        Entity[] Target,
        Relationship[] Relationships
    ) ManyChangesScenario()
    {
        Entity Table(string name, params Column[] more) =>
            TableOf(name, [Col("Id", "int", pk: true), Col("A", "int"), Col("B", "int"), .. more]);

        var live = new SchemaImportResult
        {
            PrimaryKeyNames = [],
            AutoIncrementColumns = [],
            DatabaseObjects = [],
            Entities =
            [
                Table("P1"),
                Table("P2"),
                Table("T1", Col("Gone", "int"), Col("Kind", "int")),
                Table("T2"),
            ],
        };
        var parent1 = Table("P1");
        var parent2 = Table("P2");
        var table1 = Table(
            "T1",
            Col("Kind", "bigint"),
            Col("New1", "nvarchar(10)"),
            Col("New2", "nvarchar(10)")
        );
        var table2 = Table("T2", Col("New1", "nvarchar(10)"));
        table1.Description = "first table";
        table2.Description = "second table";
        table1.Columns[1].Description = "column A";
        table1.Columns[2].Description = "column B";
        // 型の変更（既定で外れている）と説明の変更（既定で選ばれている）が、同じ列に並ぶ
        table1.Columns[3].Description = "column Kind";
        table1.UniqueConstraints.Add(Unique("UQ_named", table1.Columns[1]));
        table1.UniqueConstraints.Add(Unique("UQ_other", table1.Columns[2]));
        table1.UniqueConstraints.Add(Unique(null, table1.Columns[1], table1.Columns[2]));

        return (
            live,
            [
                parent1,
                parent2,
                table1,
                table2,
                TableOf("N1", Col("Id", "int", pk: true)),
                Table("N2"),
            ],
            [
                ForeignKey(parent1, table1, 1, "FK_a"),
                ForeignKey(parent1, table1, 2, "FK_b"),
                ForeignKey(parent2, table1, 1, null),
                ForeignKey(parent1, table2, 1, null),
            ]
        );
    }

    private static UniqueConstraint Unique(string? name, params Column[] columns) =>
        new() { Name = name, ColumnIds = columns.Select(column => column.Id).ToList() };

    /// <summary>子の列 <paramref name="column"/> 番目から親の主キーへの外部キー</summary>
    private static Relationship ForeignKey(Entity parent, Entity child, int column, string? name) =>
        new()
        {
            SourceEntityId = parent.Id,
            TargetEntityId = child.Id,
            Type = RelationshipType.OneToMany,
            ColumnPairs = [new(parent.Columns[0].Id, child.Columns[column].Id)],
            ConstraintName = name,
        };

    /// <summary>差分を取り直させる（実行の道では、選んだ変更が 1 つも DB に入らなかったことにする）</summary>
    private static async Task RefetchAsync(
        ImportSyncHarness h,
        SchemaSyncDialogViewModel vm,
        ImportSyncProvider provider,
        RefetchBy by
    )
    {
        var importer = provider.Importer;

        switch (by)
        {
            case RefetchBy.ExecuteFailed:
                provider.Executor.Fail("boom");
                await h.ExecuteAsync(vm);
                break;
            case RefetchBy.ExecuteThrew:
                provider.Executor.Throw("connection lost");
                await h.ExecuteAsync(vm);
                break;
            case RefetchBy.Committed:
                await h.ExecuteAsync(vm);
                break;
            case RefetchBy.FailedRefreshThenRefresh:
                importer.Fail("network down");
                await h.RefreshAsync(vm);
                vm.DiffItems.Should().BeEmpty();
                importer.Behavior = null;
                await h.RefreshAsync(vm);
                break;
            case RefetchBy.CommittedRefetchFailedThenRefresh:
                importer.Fail("network down");
                await h.ExecuteAsync(vm);
                vm.DiffItems.Should().BeEmpty();
                importer.Behavior = null;
                await h.RefreshAsync(vm);
                break;
            default:
                await h.RefreshAsync(vm);
                break;
        }
    }

    private static IEnumerable<ScenarioRow<ImportSyncCase>> SyncSelectionRows()
    {
        foreach (var by in Enum.GetValues<RefetchBy>())
        {
            var slug = by switch
            {
                RefetchBy.Refresh => "refresh",
                RefetchBy.ExecuteFailed => "execute-failure",
                RefetchBy.ExecuteThrew => "execute-exception",
                RefetchBy.Committed => "commit",
                RefetchBy.FailedRefreshThenRefresh => "failed-refresh-and-refresh",
                _ => "commit-with-failed-refetch-and-refresh",
            };
            var touches = by is RefetchBy.Refresh or RefetchBy.FailedRefreshThenRefresh
                ? new[] { (SyncDiff, Select), (SyncDiff, Refresh) }
                : [(SyncDiff, Select), (SyncDiff, Refresh), (SyncDiff, Fail)];

            // 1 つおきに外す 2 通りで、鍵の 1 つの部分だけ違う変更の片方ずつを外す
            foreach (var odd in new[] { false, true })
            {
                yield return Row(
                    $"sync-dialog-deselected-{(odd ? "odd" : "even")}-changes-stay-deselected-after-{slug}",
                    "利用者が外した変更は、取り直しの後も外れたままで、外していない変更は選ばれたまま",
                    touches,
                    async h =>
                    {
                        var (live, target, relationships) = ManyChangesScenario();
                        var provider = ImportSyncHarness.SyncProvider(
                            new SqlServerProvider(),
                            live
                        );
                        var vm = h.CreateSync(provider, null, target, relationships);
                        await h.RefreshAsync(vm);
                        var selected = vm.DiffItems.Where(item => item.IsSelected).ToList();
                        selected.Count.Should().BeGreaterThan(12);
                        selected
                            .Select(item => item.Kind)
                            .Should()
                            .Contain([
                                SchemaDiffKind.AddTable,
                                SchemaDiffKind.AddColumn,
                                SchemaDiffKind.AddForeignKey,
                                SchemaDiffKind.AddUniqueConstraint,
                                SchemaDiffKind.SetTableDescription,
                                SchemaDiffKind.SetColumnDescription,
                            ]);

                        for (var i = odd ? 1 : 0; i < selected.Count; i += 2)
                        {
                            selected[i].IsSelected = false;
                        }

                        await RefetchAsync(h, vm, provider, by);

                        vm.DiffItems.Should().HaveCountGreaterThan(12);
                    }
                );
            }

            yield return Row(
                $"sync-dialog-deselect-all-then-one-back-stays-after-{slug}",
                "全解除の後に入れ直した変更だけが、取り直しの後も選ばれている",
                touches,
                async h =>
                {
                    var (live, target, relationships) = ManyChangesScenario();
                    var provider = ImportSyncHarness.SyncProvider(new SqlServerProvider(), live);
                    var vm = h.CreateSync(provider, null, target, relationships);
                    await h.RefreshAsync(vm);
                    h.DeselectAll(vm);
                    vm
                        .DiffItems.Single(item =>
                            item.Kind == SchemaDiffKind.AddTable && item.TableName == "N1"
                        )
                        .IsSelected = true;

                    await RefetchAsync(h, vm, provider, by);

                    vm.DiffItems.Where(item => item.IsSelected)
                        .Should()
                        .ContainSingle()
                        .Which.TableName.Should()
                        .Be("N1");
                }
            );
        }

        yield return Row(
            "sync-dialog-each-change-deselected-alone-stays-alone",
            "変更を 1 つだけ外して取り直すと、どの変更でも、その 1 つだけが外れている（同じ列から出る外部キー 2 本も、別々に覚える）",
            [(SyncDiff, Select), (SyncDiff, Refresh)],
            async h =>
            {
                var (live, target, relationships) = ManyChangesScenario();
                var vm = h.CreateSync(
                    ImportSyncHarness.SyncProvider(new SqlServerProvider(), live),
                    null,
                    target,
                    relationships
                );
                await h.RefreshAsync(vm);
                vm.DiffItems.Where(item => item.Kind == SchemaDiffKind.AddForeignKey)
                    .GroupBy(item => (item.TableName, item.ColumnName))
                    .Should()
                    .Contain(group => group.Count() > 1);
                var selected = Enumerable
                    .Range(0, vm.DiffItems.Count)
                    .Where(index => vm.DiffItems[index].IsSelected)
                    .ToList();

                foreach (var index in selected)
                {
                    vm.DiffItems[index].IsSelected = false;

                    await h.RefreshAsync(vm);

                    Enumerable
                        .Range(0, vm.DiffItems.Count)
                        .Where(other => vm.DiffItems[other].IsSelected)
                        .Should()
                        .Equal(selected.Where(other => other != index));
                    vm.DiffItems[index].IsSelected = true;
                }
            }
        );
        yield return Row(
            "sync-dialog-select-all-clears-deselected-changes",
            "全選択の後の取り直しは既定の選択に戻る（全選択で外した変更を入れ直し、既定で外れている破壊的な変更は引き継がない）",
            [(SyncDiff, Select), (SyncDiff, Refresh)],
            async h =>
            {
                var (live, target, relationships) = ManyChangesScenario();
                var vm = h.CreateSync(
                    ImportSyncHarness.SyncProvider(new SqlServerProvider(), live),
                    null,
                    target,
                    relationships
                );
                await h.RefreshAsync(vm);
                h.DeselectAll(vm);
                h.SelectAll(vm);

                await h.RefreshAsync(vm);

                vm.DiffItems.Where(item => item.IsSelected)
                    .Should()
                    .OnlyContain(item => !item.IsDestructive);
                vm.DiffItems.Where(item => !item.IsSelected)
                    .Should()
                    .OnlyContain(item => item.IsDestructive);
            }
        );
        yield return Row(
            "sync-dialog-change-off-by-default-is-not-counted-as-deselected",
            "既定で外れている型の変更は外したと数えず、一度入れて外した型の変更も、取り直しの後は既定どおり外れている",
            [(SyncDiff, Select), (SyncDiff, Refresh)],
            async h =>
            {
                var (live, target, relationships) = ManyChangesScenario();
                var vm = h.CreateSync(
                    ImportSyncHarness.SyncProvider(new SqlServerProvider(), live),
                    null,
                    target,
                    relationships
                );
                await h.RefreshAsync(vm);
                var alter = vm.DiffItems.Single(item => item.Kind == SchemaDiffKind.AlterColumn);
                alter.IsSelected.Should().BeFalse();
                alter.IsSelected = true;
                alter.IsSelected = false;

                await h.RefreshAsync(vm);

                vm.DiffItems.Where(item => !item.IsDestructive)
                    .Should()
                    .OnlyContain(item => item.IsSelected);
            }
        );
        yield return Row(
            "sync-dialog-deselected-change-whose-content-moved-stays-and-new-change-is-selected",
            "取り直しの間に DB の説明が変わっても外した説明の変更は外れたままで、新しく出た変更は既定どおり選ばれる",
            [(SyncDiff, Select), (SyncDiff, Refresh)],
            async h =>
            {
                var (live, target, relationships) = ManyChangesScenario();
                var provider = ImportSyncHarness.SyncProvider(new SqlServerProvider(), live);
                var vm = h.CreateSync(provider, null, target, relationships);
                await h.RefreshAsync(vm);
                vm
                    .DiffItems.Single(item =>
                        item.Kind == SchemaDiffKind.SetTableDescription && item.TableName == "T1"
                    )
                    .IsSelected = false;

                // ほかの人が DB の説明を書き、列を 1 本消した
                live.Entities[2].Description = "written by someone";
                live.Entities[3].Columns.RemoveAt(2);
                await h.RefreshAsync(vm);

                vm.DiffItems.Single(item =>
                        item.Kind == SchemaDiffKind.SetTableDescription && item.TableName == "T1"
                    )
                    .OldDescription.Should()
                    .Be("written by someone");
                vm.DiffItems.Single(item => item.TableName == "T2" && item.ColumnName == "B")
                    .IsSelected.Should()
                    .BeTrue();
            }
        );
        yield return Row(
            "sync-dialog-execute-with-every-change-excluded-tells-why",
            "選んだ変更を計画が全部外してスクリプトが空のとき、実行すると外した変更と理由をステータス行で知らせる",
            [(SyncDiff, Apply)],
            async h =>
            {
                var vm = h.CreateSync(
                    ImportSyncHarness.SyncProvider(new SqlServerProvider()),
                    null,
                    [TableOf("Hollow")]
                );
                await h.RefreshAsync(vm);
                vm.DiffItems.Should().ContainSingle().Which.IsSelected.Should().BeTrue();
                vm.ScriptPreview.Should().BeEmpty();

                await h.ExecuteAsync(vm);

                vm.StatusMessage.Should()
                    .StartWith(DbStrings.SchemaSync_NoScript)
                    .And.Contain("Hollow");
            }
        );
    }
}
