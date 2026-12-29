using System.IO;
using AwesomeAssertions;
using QuickER.Db.UI;
using QuickER.Documents;
using QuickER.Gui.Abstractions;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Services;
using QuickER.Tests.TestDoubles;
using QuickER.Tests.TestSupport;
using QuickER.ViewModels;

namespace QuickER.Tests.Gui.ViewModels;

/// <summary>機能モジュールの口（<see cref="MainViewModelErDiagramHost"/>）から渡された、データベースにだけある物の一覧の扱いを検証するテストクラス</summary>
/// <remarks>
/// 行は、一覧を持つ表 1 つ（Orders）と持たない表 1 つ（Plain）の図をファイルから開いた（未保存でない）状態から始める。
/// 図の置き換えと一緒に渡す口と、一覧だけを差し替える口の両方を同じ表で流す。
/// </remarks>
public class DatabaseObjectHostTests
{
    private static readonly Guid Orders = new("66666666-0000-0000-0000-000000000001");
    private static readonly Guid Plain = new("66666666-0000-0000-0000-000000000002");
    private static readonly Guid Added = new("66666666-0000-0000-0000-000000000003");

    /// <summary>開いた図の Orders が持つ一覧の 1 件目（比べ方の行が 1 項目ずつ変える元）</summary>
    private static DatabaseObject First =>
        new()
        {
            Kind = DatabaseObjectKind.Index,
            Name = "ix_code",
            Columns = ["Code", "Tenant"],
        };

    /// <summary>開いた図の Orders が持つ一覧の 2 件目</summary>
    private static DatabaseObject Second =>
        new() { Kind = DatabaseObjectKind.Trigger, Name = "tr_audit" };

    /// <summary>1 つの行</summary>
    /// <param name="Act">口への操作（差し替えと一緒に、差し替えた後に図が持つはずの一覧を返す）</param>
    /// <param name="Dirty">未保存になるか</param>
    /// <param name="KeepsRevision">図の世代が変わらないか（一覧だけの差し替えは図を変えない）</param>
    private sealed record Case(
        Func<MainViewModelErDiagramHost, IReadOnlyDictionary<Guid, TableDatabaseObjects>> Act,
        bool Dirty,
        bool KeepsRevision
    );

    private static Dictionary<string, Case> Cases
    {
        get
        {
            var cases = new Dictionary<string, Case>(StringComparer.Ordinal)
            {
                // 読んでいない（C# のリバース）か、読めなかった取込：前の一覧を、残る表の分だけ引き継ぐ
                ["replace-with-null-keeps-objects-of-remaining-tables"] = Replaces(
                    [Orders, Added],
                    null,
                    Opened
                ),
                ["replace-with-null-drops-objects-of-removed-table"] = Replaces([Added], null, []),
                // 読んで 1 つも無かった取込：前の一覧を消す
                ["replace-with-empty-clears-objects"] = Replaces([Orders, Plain], [], []),
                ["replace-with-objects-takes-the-passed-objects"] = Replaces(
                    [Orders, Added],
                    ListFor(Added, [Second]),
                    ListFor(Added, [Second])
                ),
                // 日時だけが新しい取り直し：新しい日時を見せるが、未保存にしない
                ["update-with-newer-date-only-stays-clean"] = Updates(
                    ListFor(Orders, [First, Second], day: 9),
                    dirty: false
                ),
                ["update-with-empty-clears-objects"] = Updates([], dirty: true),
                ["update-moves-objects-to-another-table"] = Updates(
                    ListFor(Plain, [First, Second]),
                    dirty: true
                ),
                ["update-for-unknown-table-only-clears-the-rest"] = new Case(
                    host =>
                    {
                        host.UpdateDatabaseObjects(ListFor(Added, [First]));
                        return new Dictionary<Guid, TableDatabaseObjects>();
                    },
                    Dirty: true,
                    KeepsRevision: true
                ),
                ["update-with-other-dbms"] = Updates(
                    ListFor(Orders, [First, Second], dbms: "mysql"),
                    dirty: true
                ),
                ["update-with-other-table-schema"] = Updates(
                    ListFor(Orders, [First, Second], tableSchema: "sales"),
                    dirty: true
                ),
                ["update-with-other-order"] = Updates(
                    ListFor(Orders, [Second, First]),
                    dirty: true
                ),
                ["update-with-one-object-less"] = Updates(ListFor(Orders, [First]), dirty: true),
            };

            // 物の項目を 1 つずつ変える（どの項目の違いも、図のファイルの中身の違い）
            foreach (
                var (name, changed) in new (string, DatabaseObject)[]
                {
                    ("kind", First with { Kind = DatabaseObjectKind.CheckConstraint }),
                    ("name-case", First with { Name = "IX_CODE" }),
                    ("column-order", First with { Columns = ["Tenant", "Code"] }),
                    ("column-case", First with { Columns = ["code", "Tenant"] }),
                    ("unique", First with { IsUnique = true }),
                    ("partial", First with { IsPartial = true }),
                    ("expression", First with { HasExpression = true }),
                    ("disabled", First with { IsDisabled = true }),
                    ("other-table", First with { OtherTable = "other.lines" }),
                }
            )
            {
                cases[$"update-with-other-{name}"] = Updates(
                    ListFor(Orders, [changed, Second]),
                    dirty: true
                );
            }

            return cases;
        }
    }

    /// <summary>行の名前</summary>
    public static TheoryData<string> CaseNames => [.. Cases.Keys];

    /// <summary>行を流し、図の一覧・未保存・世代・Undo の履歴と、自動保存・保存・配置なしの書き出しに書かれた一覧を確かめる</summary>
    [Theory(DisplayName = "機能モジュールが渡した、データベースにだけある物の一覧")]
    [MemberData(nameof(CaseNames))]
    public void HostCall_UpdatesObjects(string name)
    {
        var item = Cases[name];
        using var folder = new TestTempFolder();
        var path = Path.Combine(folder.Path, "diagram.json");
        var autoSave = Path.Combine(folder.Path, "last_diagram.json");
        JsonStorageService.SaveAtomic(path, OpenedDocument());
        var files = new SteppingFileDialogService { OpenResult = new FileDialogResult(path, 1) };
        using var vm = new MainViewModel(new StubDialogService(), files: files);
        vm.UsePersistenceForTests(new GuiAppSettingsStore(folder.Path), autoSave);
        vm.DisableFileWatchingForTests();
        vm.OpenCommand.Execute(null);
        vm.IsDirty.Should().BeFalse("開いた直後");
        var host = new MainViewModelErDiagramHost(vm);
        var revision = host.DiagramRevision;

        var expected = item.Act(host);

        Difference(expected, vm.ToDocument().DatabaseObjects).Should().BeNull();
        vm.IsDirty.Should().Be(item.Dirty);
        (host.DiagramRevision == revision).Should().Be(item.KeepsRevision);
        vm.UndoRedo.CanUndo.Should().BeFalse("一覧は Undo の対象でない");

        if (!item.KeepsRevision)
        {
            // 図の置き換えは終了のときに自動保存する。一覧だけの差し替えは、その場で自動保存する
            vm.AutoSave();
        }

        if (item.Dirty)
        {
            Difference(expected, JsonStorageService.Load(autoSave).DatabaseObjects)
                .Should()
                .BeNull("未保存にした変更は自動保存にも残る");
        }

        vm.SaveCommand.Execute(null);
        vm.IsDirty.Should().BeFalse("保存で未保存の印が消える");
        Difference(expected, JsonStorageService.Load(path).DatabaseObjects).Should().BeNull();

        // 配置なしの書き出しは、図の意味だけを渡すファイルなので一覧を書かない
        var exported = Path.Combine(folder.Path, "schema.json");
        files.SaveResult = new FileDialogResult(exported, 4);
        vm.ExportDiagramCommand.Execute(null);
        JsonStorageService.Load(exported).DatabaseObjects.Should().BeNull();
    }

    /// <summary>
    /// 同期のダイアログを開いている間に外部の変更で図が読み直されたら、前の図と組んだ一覧を当てない。変わらなければ当てる
    /// </summary>
    /// <remarks>
    /// 未保存でない図は外部の変更を確認なしに読み直すので、モーダルの入れ子のメッセージループの中で図が入れ替わる。
    /// </remarks>
    [Theory(DisplayName = "同期の後に読んだ一覧は、ダイアログの間に読み直された図へ当てない")]
    [InlineData(false)]
    [InlineData(true)]
    public void SyncUpdate_AfterExternalReload_IsDropped(bool reloadWhileOpen)
    {
        using var folder = new TestTempFolder();
        var path = Path.Combine(folder.Path, "diagram.json");
        JsonStorageService.SaveAtomic(path, OpenedDocument());
        var files = new SteppingFileDialogService { OpenResult = new FileDialogResult(path, 1) };
        using var vm = new MainViewModel(new StubDialogService(), files: files);
        vm.UsePersistenceForTests(
            new GuiAppSettingsStore(folder.Path),
            Path.Combine(folder.Path, "last_diagram.json")
        );
        vm.DisableFileWatchingForTests();
        vm.OpenCommand.Execute(null);
        var host = new MainViewModelErDiagramHost(vm);
        var passed = ListFor(Orders, [Second], day: 9);
        var presenter = new Presenter(onDatabaseRead =>
        {
            if (reloadWhileOpen)
            {
                var changed = OpenedDocument();
                changed.Schema.Entities.Add(Table(Added));
                JsonStorageService.SaveAtomic(path, changed);
                vm.RaiseExternalChangeForTests(
                    DocumentFileChangeKind.Modified,
                    DocumentContentHash.TryCompute(path)
                );
                vm.Entities.Should().HaveCount(3, "確認なしに読み直した");
            }

            onDatabaseRead(passed);
        });

        new DbSyncCommandService(host, presenter, presenter).Run();

        Difference(reloadWhileOpen ? Opened : passed, vm.ToDocument().DatabaseObjects)
            .Should()
            .BeNull();
        vm.IsDirty.Should().Be(!reloadWhileOpen);
    }

    /// <summary>接続を確定し、同期のダイアログの代わりに渡された処理を走らせる偽物</summary>
    private sealed class Presenter(
        Action<Action<IReadOnlyDictionary<Guid, TableDatabaseObjects>>> whileOpen
    ) : IDbConnectionDialogPresenter, ISchemaSyncDialogPresenter
    {
        public DbConnectionDialogResult? Show(
            DbConnectionDialogMode mode,
            IDatabaseProvider? fixedProvider = null,
            string? title = null,
            bool allowSqliteFileCreation = false
        ) => new(new DbConnectionSettings(), fixedProvider!);

        public void Show(
            IDatabaseProvider provider,
            DbConnectionSettings settings,
            string? tableSchema,
            IReadOnlyList<Entity> entities,
            IReadOnlyList<Relationship> relationships,
            Action<IReadOnlyDictionary<Guid, TableDatabaseObjects>> onDatabaseRead
        ) => whileOpen(onDatabaseRead);
    }

    /// <summary>図を置き換える行</summary>
    private static Case Replaces(
        Guid[] tables,
        Dictionary<Guid, TableDatabaseObjects>? passed,
        Dictionary<Guid, TableDatabaseObjects> expected
    ) =>
        new(
            host =>
            {
                var diagram = new ErDiagram { TargetDbms = "sqlserver" };
                diagram.Entities.AddRange(tables.Select(Table));
                host.ReplaceDiagram(diagram, passed);
                return expected;
            },
            Dirty: true,
            KeepsRevision: false
        );

    /// <summary>一覧だけを差し替える行（図は渡された一覧をそのまま持つ）</summary>
    private static Case Updates(Dictionary<Guid, TableDatabaseObjects> passed, bool dirty) =>
        new(
            host =>
            {
                host.UpdateDatabaseObjects(passed);
                return passed;
            },
            dirty,
            KeepsRevision: true
        );

    private static string? Difference(
        IReadOnlyDictionary<Guid, TableDatabaseObjects> expected,
        IReadOnlyDictionary<Guid, TableDatabaseObjects>? actual
    ) => DatabaseObjectSamples.Difference(expected, actual);

    /// <summary>開いた図の一覧</summary>
    private static Dictionary<Guid, TableDatabaseObjects> Opened =>
        ListFor(Orders, [First, Second]);

    /// <summary>1 つの表の一覧</summary>
    private static Dictionary<Guid, TableDatabaseObjects> ListFor(
        Guid table,
        DatabaseObject[] objects,
        string dbms = "sqlserver",
        int day = 2,
        string? tableSchema = null
    ) =>
        new()
        {
            [table] = new()
            {
                ReadAt = new DateTimeOffset(2026, 1, day, 3, 4, 5, TimeSpan.Zero),
                Dbms = dbms,
                TableSchema = tableSchema,
                Objects = objects,
            },
        };

    private static Entity Table(Guid id) =>
        new()
        {
            Id = id,
            TableName =
                id == Orders ? "Orders"
                : id == Plain ? "Plain"
                : "Added",
        };

    private static DiagramDocument OpenedDocument() =>
        new()
        {
            Schema = new ErDiagram
            {
                TargetDbms = "sqlserver",
                Entities = { Table(Orders), Table(Plain) },
            },
            DatabaseObjects = Opened,
        };
}
