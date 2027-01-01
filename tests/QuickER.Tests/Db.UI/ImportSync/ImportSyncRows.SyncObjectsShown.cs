using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using AwesomeAssertions;
using QuickER.Db.UI;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.Oracle;
using QuickER.Provider.PostgreSql;
using QuickER.Provider.Sqlite;
using QuickER.Provider.SqlServer;
using QuickER.Provider.Sync.Steps;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncOp;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncState;
using DbStrings = QuickER.Db.UI.Resources.Strings;
using ObjectStrings = QuickER.Provider.Resources.Strings;

namespace QuickER.Tests.Db.UI.ImportSync;

/// <summary>同期が変えるテーブルの、図に入らない設定を、実行前の確認と止まった後の知らせに出す行</summary>
/// <remarks>いちばん後ろに付くことと、ほかの知らせを変えないことは、不変条件 31 がどの行の手の後にも見る。</remarks>
internal static partial class ImportSyncRows
{
    private const string AppendedReason = "変えるテーブルの設定を、あるときだけ添える";

    /// <summary>5 方言と、その方言の整数の型</summary>
    private static readonly (string Id, Func<IDatabaseProvider> Create, string Type)[] Dialects =
    [
        ("sqlserver", () => new SqlServerProvider(), "int"),
        ("postgresql", () => new PostgreSqlProvider(), "integer"),
        ("mysql", () => new MySqlProvider(), "int"),
        ("oracle", () => new OracleProvider(), "NUMBER(10)"),
        ("sqlite", () => new SqliteProvider(), "INTEGER"),
    ];

    /// <summary>同期の場面（どのテーブルも列は id と code。図は、挙げたテーブルに列 added を足す）</summary>
    /// <param name="type">列の型</param>
    /// <param name="database">DB のテーブル</param>
    /// <param name="diagram">図のテーブル</param>
    /// <param name="changed">列を足すテーブル</param>
    /// <param name="objects">テーブルの名前ごとの設定（読めなかったときは <c>null</c>）</param>
    private static (SchemaImportResult Live, IReadOnlyList<Entity> Target) ObjectsWorld(
        string type,
        string[] database,
        string[] diagram,
        string[] changed,
        IReadOnlyDictionary<string, DatabaseObject[]>? objects
    )
    {
        return (
            ReadWith(type, database, [], objects),
            [.. diagram.Select(name => ObjectsTable(type, name, changed.Contains(name)))]
        );
    }

    /// <summary>DB の取込の結果（<paramref name="applied"/> は、列 added がもう在るテーブル）</summary>
    private static SchemaImportResult ReadWith(
        string type,
        string[] tables,
        string[] applied,
        IReadOnlyDictionary<string, DatabaseObject[]>? objects
    )
    {
        Entity[] entities =
        [
            .. tables.Select(name => ObjectsTable(type, name, applied.Contains(name))),
        ];

        return new SchemaImportResult
        {
            PrimaryKeyNames = [],
            AutoIncrementColumns = [],
            Entities = [.. entities],
            DatabaseObjects = objects is null
                ? null
                :
                [
                    .. entities
                        .Where(table => objects.ContainsKey(table.TableName))
                        .Select(table => new SchemaTableObjects(table, objects[table.TableName])),
                ],
        };
    }

    private static Entity ObjectsTable(string type, string name, bool added)
    {
        var table = TableOf(name, Col("id", type, pk: true), Col("code", type));

        if (added)
        {
            var column = Col("added", type);
            column.IsNullable = true;
            table.Columns.Add(column);
        }

        return table;
    }

    /// <summary>場面の同期のダイアログを開き、変更を全部選ぶ</summary>
    private static async Task<(
        SchemaSyncDialogViewModel Dialog,
        ImportSyncProvider Provider
    )> OpenObjects(
        ImportSyncHarness h,
        IDatabaseProvider dialect,
        (SchemaImportResult Live, IReadOnlyList<Entity> Target) world
    )
    {
        var provider = ImportSyncHarness.SyncProvider(dialect, world.Live);
        var vm = h.CreateSync(
            provider,
            new DbConnectionSettings
            {
                Database = "shop",
                ServiceName = "SHOP",
                FilePath = "shop.db",
            },
            world.Target
        );
        await h.RefreshAsync(vm);
        h.SelectAll(vm);
        return (vm, provider);
    }

    /// <summary>一覧に挙がったテーブルの見出しと設定の行（数の見出しと空行を除く）</summary>
    private static string[] Shown(string details)
    {
        var at = details.IndexOf(
            DbStrings.SchemaSync_TableObjectsHeader.Split("{0}")[0],
            StringComparison.Ordinal
        );

        return at < 0
            ? []
            :
            [
                .. details[at..]
                    .ReplaceLineEndings("\n")
                    .Split('\n')
                    .Skip(DbStrings.SchemaSync_TableObjectsHeader.Split('\n').Length)
                    .Where(line => line.Length > 0),
            ];
    }

    private static string TableLine(string name, int count) =>
        string.Format(DbStrings.SchemaSync_TableObjectsTable, name, count);

    private static string IndexLine(string name) =>
        $"  {ObjectStrings.DatabaseObjects_Index}: {name}";

    /// <summary>実行前の確認の行と、出さない所の行</summary>
    private static IEnumerable<ScenarioRow<ImportSyncCase>> SyncObjectConfirmRows() =>
        [
            .. new (string Language, string[] Expected)[]
            {
                (
                    "ja-JP",
                    [
                        "この同期が変えるテーブルには、次の設定があります（1 テーブル・9 件）。",
                        "図には入っていないので、差分にも出ません。",
                        "",
                        "orders（9 件）",
                        "  一意のインデックス: ux_code (code)",
                        "  インデックス: ix_code (code, 式) [一部の行だけ]",
                        "  トリガー: trg_a [無効]",
                        "  トリガー: trg b",
                        "  CHECK 制約: ck_code (code)",
                        "  既定値のある列: id, code",
                        "  取り込んでいないテーブルからの外部キー: fk_lines (other.lines から / order_id)",
                        "  無効になっている制約: fk_off (code)",
                    ]
                ),
                (
                    "en-US",
                    [
                        "The tables this sync changes have the following settings (1 table(s), 9 item(s)).",
                        "They are not in the diagram, so the differences do not show them.",
                        "",
                        "orders (9)",
                        "  Unique indexes: ux_code (code)",
                        "  Indexes: ix_code (code, expression) [Some rows only]",
                        "  Triggers: trg_a [Disabled]",
                        "  Triggers: trg b",
                        "  CHECK constraints: ck_code (code)",
                        "  Columns with a default value: id, code",
                        "  Foreign keys from tables outside the import: fk_lines (from other.lines / order_id)",
                        "  Disabled constraints: fk_off (code)",
                    ]
                ),
            }.Select(wording =>
                Row(
                    $"sync-dialog-objects-execute-every-kind-{wording.Language[..2]}",
                    "列を足すだけの同期でも、変えるテーブルの設定を種類の順に 1 件 1 行で添える（名前の中の改行は空白にする）",
                    [(SyncDiff, Confirm)],
                    async h =>
                    {
                        var previous = CultureInfo.CurrentUICulture;

                        try
                        {
                            CultureInfo.CurrentUICulture = new CultureInfo(wording.Language);
                            var (vm, _) = await OpenObjects(
                                h,
                                new SqlServerProvider(),
                                ObjectsWorld(
                                    "int",
                                    ["orders", "other"],
                                    ["orders", "other"],
                                    ["orders"],
                                    new Dictionary<string, DatabaseObject[]>
                                    {
                                        ["orders"] = EveryKind(),
                                        ["other"] = [Index("ix_other")],
                                    }
                                )
                            );
                            h.Dialogs.ConfirmResult = false;

                            await h.ExecuteAsync(vm);

                            h.Dialogs.WarningConfirmDetailsMessages.Should()
                                .ContainSingle(AppendedReason)
                                .Which.Details.ReplaceLineEndings("\n")
                                .Split('\n')
                                .Should()
                                .Equal(wording.Expected);
                        }
                        finally
                        {
                            CultureInfo.CurrentUICulture = previous;
                        }
                    }
                )
            ),
            .. Dialects.Select(dialect =>
                Row(
                    $"sync-dialog-objects-execute-{dialect.Id}",
                    "どの方言でも、変えるテーブル（消すテーブルを含む）の分だけを添える。CHECK 制約を読まない案内は SQLite だけに付く",
                    [(SyncDiff, Confirm)],
                    async h =>
                    {
                        var (vm, _) = await OpenObjects(
                            h,
                            dialect.Create(),
                            ObjectsWorld(
                                dialect.Type,
                                ["a", "b", "gone"],
                                ["a", "b", "added"],
                                ["b"],
                                IndexOn("a", "b", "gone")
                            )
                        );
                        h.Dialogs.ConfirmResult = false;

                        await h.ExecuteAsync(vm);

                        Shown(h.Dialogs.WarningConfirmDetailsMessages[^1].Details)
                            .Should()
                            .BeEquivalentTo([
                                TableLine("gone", 1),
                                IndexLine("ix_gone"),
                                TableLine("b", 1),
                                IndexLine("ix_b"),
                                .. dialect.Id == DialectNames.Sqlite
                                    ? [ObjectStrings.DatabaseObjects_SqliteCheckNotRead]
                                    : Array.Empty<string>(),
                            ]);
                    }
                )
            ),
            .. new (string Id, string Description, string[] Diagram, bool Read, string Expected)[]
            {
                (
                    "none",
                    "変えるテーブルに設定が無ければ、確認は 1 文のまま（変えないテーブルの設定は出さない）",
                    ["a", "other"],
                    true,
                    ""
                ),
                (
                    "unread",
                    "設定を読めなかったら、無いのではなく読めなかったと知らせる",
                    ["a", "other"],
                    false,
                    "unread"
                ),
                (
                    "unread-only-added-table",
                    "テーブルを足すだけの同期では、設定を読めなくても何も知らせない",
                    ["other", "new"],
                    false,
                    ""
                ),
            }.Select(state =>
                Row(
                    $"sync-dialog-objects-execute-{state.Id}",
                    state.Description,
                    [(SyncDiff, Confirm)],
                    async h =>
                    {
                        string[] database = state.Diagram.Contains("new")
                            ? ["other"]
                            : state.Diagram;
                        var (vm, _) = await OpenObjects(
                            h,
                            new SqlServerProvider(),
                            ObjectsWorld(
                                "int",
                                database,
                                state.Diagram,
                                ["a"],
                                state.Read ? IndexOn("other") : null
                            )
                        );
                        h.Dialogs.ConfirmResult = false;

                        await h.ExecuteAsync(vm);

                        if (state.Expected.Length == 0)
                        {
                            h.Dialogs.WarningConfirmMessages.Should().ContainSingle(AppendedReason);
                            h.Dialogs.WarningConfirmDetailsMessages.Should().BeEmpty();
                        }
                        else
                        {
                            h.Dialogs.WarningConfirmDetailsMessages.Should()
                                .ContainSingle()
                                .Which.Details.Should()
                                .Be(DbStrings.SchemaSync_TableObjectsUnread);
                        }
                    }
                )
            ),
            Row(
                "sync-dialog-objects-execute-wraps-default-columns",
                "既定値のある列の並びは、折り返さない欄の既定の幅に収まる所で改行し、列の名前を落とさない",
                [(SyncDiff, Confirm)],
                async h =>
                {
                    string[] columns =
                    [
                        .. Enumerable.Range(0, 12).Select(i => $"column_name_{i:00}"),
                        "受注の登録日時",
                        "最後に更新した人",
                    ];
                    var (vm, _) = await OpenObjects(
                        h,
                        new SqlServerProvider(),
                        ObjectsWorld(
                            "int",
                            ["a"],
                            ["a"],
                            ["a"],
                            new Dictionary<string, DatabaseObject[]>
                            {
                                ["a"] =
                                [
                                    new()
                                    {
                                        Kind = DatabaseObjectKind.ColumnDefault,
                                        Columns = columns,
                                    },
                                ],
                            }
                        )
                    );
                    h.Dialogs.ConfirmResult = false;

                    await h.ExecuteAsync(vm);

                    var lines = Shown(h.Dialogs.WarningConfirmDetailsMessages[^1].Details);
                    lines[0].Should().Be(TableLine("a", columns.Length));
                    lines
                        .Skip(1)
                        .Should()
                        .HaveCountGreaterThan(2)
                        .And.OnlyContain(line => line.Sum(c => c > 0xFF ? 2 : 1) <= 80);
                    string.Join(' ', lines.Skip(1).Select(line => line.Trim()))
                        .Should()
                        .Be(
                            $"{ObjectStrings.DatabaseObjects_ColumnDefault}: {string.Join(", ", columns)}"
                        );
                }
            ),
            Row(
                "sync-dialog-objects-tables-of-every-step",
                "計画の文の種類のどれからも、変えるテーブルを引ける（外部キーは子のテーブルだけ・作り直しは作り直すテーブル）",
                [(SyncDiff, Select)],
                _ =>
                {
                    Type[] types =
                    [
                        .. typeof(SyncStep)
                            .Assembly.GetTypes()
                            .Where(type => type.IsSubclassOf(typeof(SyncStep))),
                    ];
                    var changedTables = typeof(SchemaSyncDialogViewModel)
                        .Assembly.GetType("QuickER.Db.UI.TableObjectsText", throwOnError: true)!
                        .GetMethod("ChangedTables")!;

                    types.Should().HaveCount(15, "文の種類を足したら、変えるテーブルを決める");
                    types
                        .Select(type =>
                            $"{type.Name}: {string.Join(",", (IReadOnlyList<string>)changedTables.Invoke(null, [new SyncPlan { Steps = [StepNaming(type)] }])!)}"
                        )
                        .Should()
                        .BeEquivalentTo(types.Select(type => $"{type.Name}: changed"));
                }
            ),
            Row(
                "sync-dialog-objects-save-is-unchanged",
                "SQL の保存は、変えるテーブルに設定があっても確かめず、ファイルにも書かない",
                [(SyncDiff, Save)],
                async h =>
                {
                    using var folder = new TestTempFolder();
                    var path = Path.Combine(folder.Path, "sync.sql");
                    var (vm, _) = await OpenObjects(
                        h,
                        new SqlServerProvider(),
                        ObjectsWorld("int", ["a"], ["a"], ["a"], IndexOn("a"))
                    );

                    h.Save(vm, path).Should().BeTrue();

                    h.Dialogs.WarningConfirmMessages.Should().BeEmpty();
                    h.Dialogs.WarningConfirmDetailsMessages.Should().BeEmpty();
                    (await File.ReadAllTextAsync(path)).Should().NotContain("ix_a");
                }
            ),
            Row(
                "sync-dialog-objects-empty-script-is-unchanged",
                "流すスクリプトが無いときの知らせは、設定があっても変わらない",
                [(SyncDiff, Confirm)],
                async h =>
                {
                    var (vm, _) = await OpenObjects(
                        h,
                        new SqlServerProvider(),
                        ObjectsWorld("int", ["a"], ["a"], ["a"], IndexOn("a"))
                    );
                    h.DeselectAll(vm);

                    await h.ExecuteAsync(vm);

                    vm.StatusMessage.Should().Be(DbStrings.SchemaSync_NoScript);
                }
            ),
        ];

    /// <summary>止まった後の知らせの行</summary>
    private static IEnumerable<ScenarioRow<ImportSyncCase>> SyncObjectStoppedRows() =>
        [
            .. Dialects.Select(dialect =>
                Row(
                    $"sync-dialog-objects-stopped-{dialect.Id}",
                    "止まった同期の知らせは、流した計画が変えるテーブルの設定を、読み直した DB から引いて添える（読み直すと差分が残らなくても、テーブルは流す前の計画から取る）",
                    [(SyncDiff, Fail)],
                    async h =>
                    {
                        var (vm, provider) = await OpenObjects(
                            h,
                            dialect.Create(),
                            ObjectsWorld(
                                dialect.Type,
                                ["a", "b", "other"],
                                ["a", "b", "other"],
                                ["a", "b"],
                                IndexOn("a", "b", "other")
                            )
                        );
                        provider.Executor.Fail(
                            "statement 2 failed",
                            () =>
                                provider.Importer.Result = ReadWith(
                                    dialect.Type,
                                    ["a", "b", "other"],
                                    ["a", "b"],
                                    new Dictionary<string, DatabaseObject[]>
                                    {
                                        ["a"] = [Index("ix_reread")],
                                        ["other"] = [Index("ix_other")],
                                    }
                                )
                        );

                        await h.ExecuteAsync(vm);

                        vm.DiffItems.Should().BeEmpty("場面の前提：読み直すと差分が残らない");
                        var (message, details, _) = h
                            .Dialogs.ErrorDetailsMessages.Should()
                            .ContainSingle(AppendedReason)
                            .Which;
                        message.Should().Contain("statement 2 failed");
                        Shown(details)
                            .Take(2)
                            .Should()
                            .Equal(TableLine("a", 1), IndexLine("ix_reread"));
                        details.Should().NotContain("ix_b").And.NotContain("ix_other");
                    }
                )
            ),
            .. new (string Id, string Description, string[] After, string[] Shown)[]
            {
                (
                    "table-already-dropped",
                    "先にテーブルの削除が済んでから止まったら、無くなったテーブルの設定は出さない",
                    ["a"],
                    ["a"]
                ),
                (
                    "table-already-added",
                    "先にテーブルの追加が済んでから止まったら、足したテーブルに付いた設定も出す",
                    ["a", "gone", "new"],
                    ["a", "gone", "new"]
                ),
                (
                    "nothing-left",
                    "読み直した DB で、変えるテーブルに設定が無ければ、知らせは 1 文のまま",
                    ["other"],
                    []
                ),
            }.Select(state =>
                Row(
                    $"sync-dialog-objects-stopped-{state.Id}",
                    state.Description,
                    [(SyncDiff, Fail)],
                    async h =>
                    {
                        var (vm, provider) = await OpenObjects(
                            h,
                            new MySqlProvider(),
                            ObjectsWorld(
                                "int",
                                ["a", "gone"],
                                ["a", "new"],
                                ["a"],
                                IndexOn("a", "gone")
                            )
                        );
                        provider.Executor.Fail(
                            "statement 2 failed",
                            () =>
                                provider.Importer.Result = ReadWith(
                                    "int",
                                    state.After,
                                    [],
                                    IndexOn(state.After)
                                )
                        );

                        await h.ExecuteAsync(vm);

                        if (state.Shown.Length == 0)
                        {
                            h.Dialogs.ErrorMessages.Should().ContainSingle();
                            h.Dialogs.ErrorDetailsMessages.Should().BeEmpty();
                            return;
                        }

                        Shown(h.Dialogs.ErrorDetailsMessages.Should().ContainSingle().Which.Details)
                            .Should()
                            .BeEquivalentTo(
                                state.Shown.SelectMany(name =>
                                    new[] { TableLine(name, 1), IndexLine($"ix_{name}") }
                                )
                            );
                    }
                )
            ),
            .. new[] { "threw", "unreadable" }.Select(how =>
                Row(
                    $"sync-dialog-objects-stopped-{how}-is-unchanged",
                    how == "threw"
                        ? "実行器が例外で抜けたら（接続断など）、断られた文があったとは限らないので、設定を添えない"
                        : "止まった後に DB を読み直せなければ、流す前の設定を添えない",
                    [(SyncDiff, Fail)],
                    async h =>
                    {
                        var (vm, provider) = await OpenObjects(
                            h,
                            new MySqlProvider(),
                            ObjectsWorld("int", ["a"], ["a"], ["a"], IndexOn("a"))
                        );

                        if (how == "threw")
                        {
                            provider.Executor.Throw("connection lost");
                        }
                        else
                        {
                            provider.Executor.Fail(
                                "statement 2 failed",
                                () => provider.Importer.Fail("network down")
                            );
                        }

                        await h.ExecuteAsync(vm);

                        h.Dialogs.ErrorMessages.Should().ContainSingle();
                        h.Dialogs.ErrorDetailsMessages.Should().BeEmpty();
                    }
                )
            ),
            Row(
                "sync-dialog-objects-stopped-after-missing-constraints",
                "外れたままの制約があれば、その一覧の後ろに設定を添える。元に戻せなかった知らせには添えない",
                [(SyncDiff, Fail), (SyncMissing, Restore)],
                async h =>
                {
                    var sync = new StoppedSync(h)
                    {
                        Objects = name => name == "orders" ? [Index("ix_orders")] : [],
                    };
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName));
                    sync.Steps.Enqueue(_ => new SchemaSyncResult { Error = "refused" });

                    await sync.RunAsync(restore: true);

                    var details = sync.OfferedList();
                    Shown(details).Should().Equal(TableLine("orders", 1), IndexLine("ix_orders"));
                    details
                        .IndexOf(ForeignKeyName, StringComparison.Ordinal)
                        .Should()
                        .BeInRange(
                            0,
                            details.IndexOf(
                                DbStrings.SchemaSync_TableObjectsHeader.Split("{0}")[0],
                                StringComparison.Ordinal
                            )
                        );
                    Shown(h.Dialogs.ErrorDetailsMessages.Should().ContainSingle().Which.Details)
                        .Should()
                        .BeEmpty();
                }
            ),
        ];

    /// <summary>挙げたテーブルに、名前が <c>ix_テーブル</c> のインデックスを 1 つずつ置く</summary>
    private static Dictionary<string, DatabaseObject[]> IndexOn(params string[] tables) =>
        tables.ToDictionary(name => name, name => new[] { Index($"ix_{name}") });

    /// <summary>どの種類も、どの印も 1 つは持つ設定（既定値は 2 列＝2 件）</summary>
    private static DatabaseObject[] EveryKind() =>
        [
            new()
            {
                Kind = DatabaseObjectKind.Index,
                Name = "ix_code",
                Columns = ["code"],
                HasExpression = true,
                IsPartial = true,
            },
            new()
            {
                Kind = DatabaseObjectKind.Index,
                Name = "ux_code",
                Columns = ["code"],
                IsUnique = true,
            },
            new()
            {
                Kind = DatabaseObjectKind.Trigger,
                Name = "trg_a",
                IsDisabled = true,
            },
            new() { Kind = DatabaseObjectKind.Trigger, Name = "trg\nb" },
            new()
            {
                Kind = DatabaseObjectKind.CheckConstraint,
                Name = "ck_code",
                Columns = ["code"],
            },
            new() { Kind = DatabaseObjectKind.ColumnDefault, Columns = ["id", "code"] },
            new()
            {
                Kind = DatabaseObjectKind.InboundForeignKey,
                Name = "fk_lines",
                OtherTable = "other.lines",
                Columns = ["order_id"],
            },
            new()
            {
                Kind = DatabaseObjectKind.DisabledConstraint,
                Name = "fk_off",
                Columns = ["code"],
            },
        ];

    /// <summary>変えるテーブルの名前が changed で、外部キーの親の名前が parent の文を作る（ほかの値は持たない）</summary>
    private static SyncStep StepNaming(Type type)
    {
        var step = (SyncStep)RuntimeHelpers.GetUninitializedObject(type);

        foreach (
            var (name, value) in new (string, object)[]
            {
                ("TableName", "changed"),
                ("ChildTable", "changed"),
                ("ParentTable", "parent"),
                ("Rebuild", RebuildOfChanged()),
            }
        )
        {
            type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public)
                ?.SetValue(step, value);
        }

        return step;
    }

    private static TableRebuildPlan RebuildOfChanged()
    {
        var rebuild = (TableRebuildPlan)
            RuntimeHelpers.GetUninitializedObject(typeof(TableRebuildPlan));
        typeof(TableRebuildPlan)
            .GetProperty(nameof(TableRebuildPlan.TableName))!
            .SetValue(rebuild, "changed");
        return rebuild;
    }
}
