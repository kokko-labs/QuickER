using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：カスケードの一括削除（文字列のキー・主キーでない列を参照する子・孫）とグラフ保存を SQLite で動かし、消した行・書いた値と、
/// 流した文の並びを確かめる
/// </summary>
/// <remarks>
/// <para>
/// 実装先どうしの一致（<c>BackendParityRuntimeTests</c>）は保存先の結果しか比べない。文が余分に流れても結果は同じなので、文の並びは
/// ここで見る：After フックが何も直さない保存は、フックの無い保存と同じ文だけを流す。
/// </para>
/// <para>
/// 図は groups（文字列の主キーと一意な code）← items（code を参照する）← notes（items の主キーを参照する）。
/// </para>
/// </remarks>
internal static partial class CodegenCases
{
    private static IEnumerable<ScenarioRow<CodegenCase>> WriteStatementRows()
    {
        yield return new ScenarioRow<CodegenCase>(
            "exec-cascade-delete-and-save-statements",
            null,
            "カスケードの一括削除は、大文字小文字か末尾の空白だけが違うキーの行を残し、主キーでない列を参照する子と孫まで消す（3 実装先で同じ）。"
                + "QuickER 版と EF Core 版のグラフ保存は、After フックが何も直さなければフックの無い保存と同じ文だけを流し、直した行だけをもう 1 度書く",
            new CodegenCase(
                WriteStatement_Diagram,
                new CodeGenerationOptions
                {
                    RootNamespace = "Test.Ns",
                    GenerateRepositories = true,
                    RepositoryDialects = [DialectNames.Sqlite],
                    GenerateInMemoryRepositories = true,
                    GenerateEfCoreRepositories = true,
                },
                DialectNames.Sqlite,
                DiagnosticExpectation.Exact([
                    ExpectedDiagnostic.Info(
                        nameof(Strings.CodeGen_Info_NonCanonicalTypeSpellingColumns)
                    ),
                ]),
                Compile: true,
                ExtraSources: [WriteStatement_ProbeSource()],
                Exec:
                [
                    WriteStatement_CascadeDelete(),
                    WriteStatement_Save(),
                    WriteStatement_Remove(),
                    WriteStatement_FailedSave(),
                    WriteStatement_RekeyedDelete(),
                ]
            )
        );
    }

    private static ErDiagram WriteStatement_Diagram()
    {
        var groups = new Entity { TableName = "groups" };
        MapperDisplay_Column(groups, "group_key", "TEXT", key: true);
        var code = MapperDisplay_Column(groups, "code", "TEXT");
        groups.UniqueConstraints.Add(new UniqueConstraint { ColumnIds = [code.Id] });
        MapperDisplay_Column(groups, "title", "TEXT");

        var items = new Entity { TableName = "items" };
        var itemKey = MapperDisplay_Column(items, "item_key", "TEXT", key: true);
        var groupCode = MapperDisplay_Column(items, "group_code", "TEXT");
        MapperDisplay_Column(items, "title", "TEXT");

        var notes = new Entity { TableName = "notes" };
        MapperDisplay_Column(notes, "note_key", "TEXT", key: true);
        var noteItem = MapperDisplay_Column(notes, "item_key", "TEXT");
        MapperDisplay_Column(notes, "title", "TEXT");

        return new ErDiagram
        {
            TargetDbms = DialectNames.Sqlite,
            Entities = { groups, items, notes },
            Relationships =
            {
                MapperDisplay_Relationship(groups, code, items, groupCode),
                MapperDisplay_Relationship(items, itemKey, notes, noteItem),
            },
        };
    }

    /// <summary>生成物の型をそのまま使う検証コード（条件式とフックは反射で組めないので、生成物と一緒にコンパイルする）</summary>
    private static GeneratedFile WriteStatement_ProbeSource() =>
        new()
        {
            FileName = "WriteStatementProbe.cs",
            Content = """
                #pragma warning disable CS1591

                using System;
                using System.Collections.Generic;
                using System.Linq;
                using System.Threading;
                using System.Threading.Tasks;

                namespace Test.Ns;

                public sealed class WriteStatementHook : ISaveHook<GroupEntity>, ISaveHook<ItemEntity>, ISaveHook<NoteEntity>
                {
                    public bool Edits { get; set; }

                    public bool WritesItself { get; set; }

                    public string Failure { get; set; } = "";

                    public ItemEntity? Rekeyed { get; set; }

                    public CancellationTokenSource Cancellation { get; } = new();

                    public Task<SaveHookDecision> BeforeSaveAsync(ItemEntity entity, SaveOperation operation, CancellationToken cancellationToken = default)
                    {
                        if (Failure == "reassign")
                        {
                            entity.GroupCode = "mine";
                            throw new InvalidOperationException(Failure);
                        }

                        return Task.FromResult(SaveHookDecision.Proceed);
                    }

                    public async Task AfterSaveAsync(ItemEntity entity, SaveOperation operation, ISaveHookContext context, CancellationToken cancellationToken = default)
                    {
                        if (WritesItself)
                        {
                            await context.ExecuteSqlAsync("UPDATE items SET title = 'edited'", null, cancellationToken);
                        }

                        if (Edits)
                        {
                            entity.Title = "edited";
                            entity.MarkUpdated();
                        }

                        if (Rekeyed is not null && !ReferenceEquals(Rekeyed, entity))
                        {
                            Rekeyed.ItemKey = "gone";
                        }

                        if (Failure == "cancel")
                        {
                            Cancellation.Cancel();
                            cancellationToken.ThrowIfCancellationRequested();
                        }

                        if (Failure == "commit")
                        {
                            // The violation is reported by the COMMIT
                            await context.ExecuteSqlAsync("PRAGMA defer_foreign_keys = ON", null, cancellationToken);
                            await context.ExecuteSqlAsync("INSERT INTO notes (note_key, item_key, title) VALUES ('orphan', 'nowhere', 't')", null, cancellationToken);
                        }
                    }
                }

                public static class WriteStatementProbe
                {
                    private static readonly string[] Keys = ["k1", "K1", "k1 ", "k2"];

                    private static GroupEntity Graph(int index)
                    {
                        var group = new GroupEntity { GroupKey = Keys[index], Code = "c" + index, Title = "t" };
                        var item = new ItemEntity { ItemKey = "i" + index, GroupCode = "c" + index, Title = "t" };
                        var note = new NoteEntity { NoteKey = "n" + index, ItemKey = "i" + index, Title = "t" };
                        group.MarkAdded();
                        item.MarkAdded();
                        note.MarkAdded();
                        item.Notes.Add(note);
                        group.Items.Add(item);
                        return group;
                    }

                    private static async Task<string> StateAsync(IGroupRepository groups, IItemRepository items, INoteRepository notes) =>
                        string.Join(
                            ",",
                            (await groups.GetAllAsync()).Select(g => "[" + g.GroupKey + "]" + g.Title)
                                .Concat((await items.GetAllAsync()).Select(i => i.ItemKey + i.Title))
                                .Concat((await notes.GetAllAsync()).Select(n => n.NoteKey + n.Title))
                                .Order(StringComparer.Ordinal)
                        );

                    public static async Task<string> DeleteAsync(
                        IGroupRepository groups, IItemRepository items, INoteRepository notes, Action start, Func<string> statements)
                    {
                        var lines = new List<string>();
                        await groups.SaveAsync(Enumerable.Range(0, Keys.Length).Select(Graph).ToList());

                        async Task Run(string name, Func<Task<int>> delete)
                        {
                            start();
                            var rows = await delete();
                            lines.Add($"{name} rows={rows} {statements()}");
                            lines.Add(await StateAsync(groups, items, notes));
                        }

                        await Run("leaf", () => notes.Query().Where(n => n.NoteKey == "n3").ExecuteDeleteAsync(cascadeDelete: true));
                        await Run("one", () => groups.Query().Where(g => g.Code == "c0").ExecuteDeleteAsync(cascadeDelete: true));
                        await Run("none", () => groups.Query().Where(g => g.Code == "c0").ExecuteDeleteAsync(cascadeDelete: true));
                        await Run("all", () => groups.Query().ExecuteDeleteAsync(cascadeDelete: true));
                        return string.Join("\n", lines);
                    }

                    private static string KeysOf(GroupEntity group)
                    {
                        var item = group.Items.Single();
                        var note = item.Notes.Single();
                        return $"item={(string.IsNullOrEmpty(item.GroupCode) ? "unset" : item.GroupCode)} note={(string.IsNullOrEmpty(note.ItemKey) ? "unset" : note.ItemKey)}";
                    }

                    public static async Task<string> FailAsync(
                        IGroupRepository groups, IItemRepository items, INoteRepository notes, WriteStatementHook hook, string failure)
                    {
                        var group = Graph(3);
                        group.Items.Single().GroupCode = null!;
                        group.Items.Single().Notes.Single().ItemKey = null!;
                        hook.Failure = failure;
                        string thrown;

                        try
                        {
                            thrown = "rows=" + (await groups.SaveAsync(group, cancellationToken: hook.Cancellation.Token)).Count;
                        }
                        catch (Exception exception)
                        {
                            thrown = exception is OperationCanceledException ? "canceled" : "throws";
                        }

                        var failed = $"{thrown} {KeysOf(group)} [{await StateAsync(groups, items, notes)}]";
                        hook.Failure = "";

                        if (failure == "reassign")
                        {
                            return failed;
                        }

                        var rows = (await groups.SaveAsync(group)).Count;
                        return $"{failed}\nrows={rows} {KeysOf(group)} [{await StateAsync(groups, items, notes)}]";
                    }

                    public static async Task<string> RekeyAsync(
                        IGroupRepository groups, IItemRepository items, INoteRepository notes, WriteStatementHook hook)
                    {
                        var graphs = new[] { Graph(0), Graph(3) };

                        foreach (var graph in graphs)
                        {
                            graph.Items.Single().Notes.Clear();
                        }

                        await groups.SaveAsync(graphs);
                        var rows = graphs.Select(graph => graph.Items.Single()).ToList();
                        rows.ForEach(row => row.MarkRemoved());
                        hook.Rekeyed = rows[1];
                        string outcome;

                        try
                        {
                            outcome = "rows=" + (await items.SaveAsync(rows, new SaveOptions { RequireAllOperations = true })).Count;
                        }
                        catch (SaveConflictException exception)
                        {
                            outcome = exception.Reason + " " + exception.Key;
                        }

                        return $"{outcome} [{await StateAsync(groups, items, notes)}]";
                    }

                    public static async Task<string> RemoveAsync(
                        IGroupRepository groups, IItemRepository items, INoteRepository notes, Action start, Func<string> statements)
                    {
                        var lines = new List<string>();
                        var graphs = new[] { Graph(0), Graph(3) };
                        await groups.SaveAsync(graphs);

                        foreach (var graph in graphs)
                        {
                            graph.MarkRemoved();
                            graph.Items.Single().MarkRemoved();
                            graph.Items.Single().Notes.Single().MarkRemoved();
                            start();
                            var rows = (await groups.SaveAsync(graph, new SaveOptions { RequireAllOperations = lines.Count > 0 })).Count;
                            lines.Add($"rows={rows} {statements()}");
                        }

                        return string.Join("\n", lines) + "\n" + await StateAsync(groups, items, notes);
                    }

                    public static async Task<string> SaveAsync(
                        IGroupRepository groups, IItemRepository items, INoteRepository notes, Action start, Func<string> statements)
                    {
                        var group = Graph(3);
                        start();
                        var inserted = (await groups.SaveAsync(group)).Count;
                        var insert = statements();
                        group.Title = "u";
                        group.MarkUpdated();
                        group.Items.Single().Title = "u";
                        group.Items.Single().MarkUpdated();
                        group.Items.Single().Notes.Single().Title = "u";
                        group.Items.Single().Notes.Single().MarkUpdated();
                        start();
                        var updated = (await groups.SaveAsync(group)).Count;
                        var update = statements();
                        return $"rows={inserted} {insert}\nrows={updated} {update}\n{await StateAsync(groups, items, notes)}";
                    }
                }
                """,
        };

    /// <summary>実装先ごとの、流した文を控えられる DI の組み立て</summary>
    private static ServiceProvider WriteStatement_Services(
        System.Reflection.Assembly assembly,
        string store,
        string connectionString,
        StatementTrace trace,
        object? hook
    )
    {
        var services = store switch
        {
            "Sqlite" => ProbeKit.Services(
                assembly,
                "AddGeneratedSqliteRepositories",
                connectionString
            ),
            "InMemory" => ProbeKit.Services(assembly, "AddGeneratedInMemoryRepositories", false),
            _ => ProbeKit.Services(
                assembly,
                "AddGeneratedEfCoreRepositories",
                new Action<DbContextOptionsBuilder>(options =>
                    options
                        .UseSqlite(connectionString)
                        .IgnoreServiceProviderCacheLimit()
                        .AddInterceptors(trace)
                )
            ),
        };

        if (store == "Sqlite")
        {
            var contract = ProbeKit.Type(assembly, "ISqlConnectionFactory");
            var factory = TracingFactoryProxy.Create(
                contract,
                ProbeKit.Create(ProbeKit.Type(assembly, "SqlConnectionFactory"), connectionString),
                trace
            );
            services.AddSingleton(contract, factory);
        }

        if (hook is not null)
        {
            ProbeKit
                .Type(assembly, "SaveHookServiceCollectionExtensions")
                .GetMethods()
                .Single(method =>
                    method.Name == "AddSaveHook"
                    && !method.IsGenericMethod
                    && method.GetParameters().Length == 2
                )
                .Invoke(null, [services, hook]);
        }

        return services.BuildServiceProvider();
    }

    private static string WriteStatement_Run(
        System.Reflection.Assembly assembly,
        string method,
        string store,
        object? hook,
        params object[] arguments
    )
    {
        var trace = new StatementTrace();

        return ProbeKit
            .WithSqlite(
                assembly,
                WriteStatement_Diagram(),
                (_, connectionString) =>
                {
                    using var provider = WriteStatement_Services(
                        assembly,
                        store,
                        connectionString,
                        trace,
                        hook
                    );
                    using var scope = provider.CreateScope();

                    object Repository(string name) =>
                        scope.ServiceProvider.GetRequiredService(ProbeKit.Type(assembly, name));

                    var result = (string)
                        ProbeKit.Await(
                            ProbeKit.CallStatic(
                                ProbeKit.Type(assembly, "WriteStatementProbe"),
                                method,
                                [
                                    Repository("IGroupRepository"),
                                    Repository("IItemRepository"),
                                    Repository("INoteRepository"),
                                    .. (arguments.Length > 0)
                                        ? arguments
                                        : new object[]
                                        {
                                            (Action)trace.Start,
                                            (Func<string>)trace.Take,
                                        },
                                ]
                            )
                        )!;

                    return Task.FromResult<IEnumerable<string>>([result]);
                }
            )
            .Single();
    }

    private static IEnumerable<string> WriteStatement_Compare(
        string name,
        string actual,
        params string[] expected
    )
    {
        var joined = string.Join("\n", expected);

        return actual == joined ? [] : [$"{name}:\n{actual}\n期待:\n{joined}"];
    }

    /// <summary>
    /// 子の無い表・1 行（綴りの近いキーの行を残す）・0 行・条件なしの順に、カスケードの一括削除を流す。QuickER 版は、キーを控える表を
    /// 毎回片づける（残っていれば次の CREATE が失敗する）
    /// </summary>
    private static ExecCheck WriteStatement_CascadeDelete() =>
        new(
            "cascade-delete-rows-and-statements",
            assembly =>
            {
                const string keysTable = "quicker_deleted_keys";
                var cascade =
                    $"CREATE {keysTable}; DELETE notes; DELETE items; DELETE groups; DROP {keysTable}";
                const string afterLeaf = "[K1]t,[k1 ]t,[k1]t,[k2]t,i0t,i1t,i2t,i3t,n0t,n1t,n2t";
                const string afterOne = "[K1]t,[k1 ]t,[k2]t,i1t,i2t,i3t,n1t,n2t";

                string[] Expected(string leaf, string each) =>
                    [
                        $"leaf rows=1 {leaf}",
                        afterLeaf,
                        $"one rows=3 {each}",
                        afterOne,
                        $"none rows=0 {each}",
                        afterOne,
                        $"all rows=8 {each}",
                        "",
                    ];

                // EF Core 版の文の並びは CrudParityEfCoreSqliteExecuteDeleteRuntimeTests が受け持つので、行だけを比べる
                static string WithoutStatements(string text) =>
                    string.Join(
                        "\n",
                        text.Split('\n')
                            .Select(line =>
                                line.Contains(" rows=", StringComparison.Ordinal)
                                    ? string.Join(' ', line.Split(' ').Take(2)) + " -"
                                    : line
                            )
                    );

                return
                [
                    .. WriteStatement_Compare(
                        "Sqlite",
                        WriteStatement_Run(assembly, "DeleteAsync", "Sqlite", null),
                        Expected("DELETE notes", cascade)
                    ),
                    .. new[] { "InMemory", "EfCore" }.SelectMany(store =>
                        WriteStatement_Compare(
                            store,
                            WithoutStatements(
                                WriteStatement_Run(assembly, "DeleteAsync", store, null)
                            ),
                            Expected("-", "-")
                        )
                    ),
                ];
            }
        );

    /// <summary>親・子・孫の挿入と更新を、フックなし・何も直さない After・子を直す After・同じ値を自分の SQL でも書く After で流し、文の並びと保存先の値を比べる</summary>
    private static ExecCheck WriteStatement_Save() =>
        new(
            "save-statements-with-quiet-and-editing-hooks",
            assembly =>
            {
                const string inserts = "INSERT groups; INSERT items; INSERT notes";
                const string updates = "UPDATE groups; UPDATE items; UPDATE notes";
                // 書き直しは保存先の行を読み、値の違う列だけを書く（フックが自分の SQL で書いた列へ重ねない）
                const string rewrite = "SELECT items; UPDATE items";
                var problems = new List<string>();

                object Hook(bool edits, bool writesItself = false)
                {
                    var hook = ProbeKit.Create(ProbeKit.Type(assembly, "WriteStatementHook"));
                    ProbeKit.Set(hook, "Edits", edits);
                    ProbeKit.Set(hook, "WritesItself", writesItself);
                    return hook;
                }

                foreach (
                    var (store, before) in new[]
                    {
                        // 書く順を決めるために、代替キー（items が参照する groups.code）の保存先の値と、それを指す外部キーの値を先に読む
                        ("Sqlite", "SELECT groups; SELECT items; "),
                        // EF Core 版は、代替キーを自分で書くための読みがもう 1 つ続く
                        ("EfCore", "SELECT groups; SELECT items; SELECT groups; "),
                    }
                )
                {
                    foreach (var hook in new[] { null, Hook(edits: false) })
                    {
                        problems.AddRange(
                            WriteStatement_Compare(
                                $"{store}（{(hook is null ? "フックなし" : "何も直さないフック")}）",
                                WriteStatement_Run(assembly, "SaveAsync", store, hook),
                                $"rows=3 {inserts}",
                                $"rows=3 {before}{updates}",
                                "[k2]u,i3u,n3u"
                            )
                        );
                    }

                    problems.AddRange(
                        WriteStatement_Compare(
                            $"{store}（子を直すフック）",
                            WriteStatement_Run(assembly, "SaveAsync", store, Hook(edits: true)),
                            $"rows=3 {inserts}; {rewrite}",
                            $"rows=3 {before}{updates}; {rewrite}",
                            "[k2]u,i3edited,n3u"
                        )
                    );

                    // フックが自分の SQL で書いた列は、手元の行にも同じ値を入れていれば、読むだけでもう 1 度は書かない。QuickER 版の
                    // After は行ごと、EF Core 版の After は全部の行の後
                    string WithOwnSql(string statements) =>
                        store == "Sqlite"
                            ? statements.Replace(
                                " items;",
                                " items; UPDATE items;",
                                StringComparison.Ordinal
                            ) + "; SELECT items"
                            : $"{statements}; UPDATE items; SELECT items";

                    problems.AddRange(
                        WriteStatement_Compare(
                            $"{store}（同じ値を自分の SQL でも書くフック）",
                            WriteStatement_Run(
                                assembly,
                                "SaveAsync",
                                store,
                                Hook(edits: true, writesItself: true)
                            ),
                            $"rows=3 {WithOwnSql(inserts)}",
                            $"rows=3 {before}{WithOwnSql(updates)}",
                            "[k2]u,i3edited,n3u"
                        )
                    );
                }

                return problems;
            }
        );

    /// <summary>親・子・孫を消す保存の文の並び（QuickER 版は、書く順のために外部キーが指す代替キーを読む。行の有無を先に読むのは全件必須のときだけで、始めに消す行は読まない）</summary>
    private static ExecCheck WriteStatement_Remove() =>
        new(
            "delete-statements-with-and-without-require-all",
            assembly =>
                WriteStatement_Compare(
                    "Sqlite",
                    WriteStatement_Run(assembly, "RemoveAsync", "Sqlite", null),
                    "rows=3 SELECT groups; DELETE notes; DELETE items; DELETE groups",
                    "rows=3 SELECT groups; SELECT items; SELECT groups; DELETE notes; DELETE items; DELETE groups",
                    ""
                )
        );

    /// <summary>
    /// 失敗した保存の後の、保存が自動で入れた外部キー：コミットの失敗・取り消しの後は未設定へ戻り、やり直した保存がまた入れる。
    /// 入れた後にフックが書き換えた値は残る
    /// </summary>
    private static ExecCheck WriteStatement_FailedSave() =>
        new(
            "failed-save-foreign-keys",
            assembly =>
            {
                const string retried = "rows=3 item=c3 note=i3 [[k2]t,i3t,n3t]";

                return
                [
                    .. from row in new (string Failure, string[] Expected)[]
                    {
                        ("commit", ["throws item=unset note=unset []", retried]),
                        ("cancel", ["canceled item=unset note=unset []", retried]),
                        ("reassign", ["throws item=mine note=unset []"]),
                    }
                    from store in new[] { "Sqlite", "EfCore", "InMemory" }
                    // インメモリはフックの SQL を受けないので、コミットの失敗を作れない
                    where row.Failure != "commit" || store != "InMemory"
                    let hook = ProbeKit.Create(ProbeKit.Type(assembly, "WriteStatementHook"))
                    from problem in WriteStatement_Compare(
                        $"{store}（{row.Failure}）",
                        WriteStatement_Run(assembly, "FailAsync", store, hook, hook, row.Failure),
                        row.Expected
                    )
                    select problem,
                ];
            }
        );

    /// <summary>
    /// 全件必須の削除の途中で、After フックがまだ消していない行の主キーを書き換えた保存は、行が無い競合で巻き戻る（始めに読んだのは前の
    /// キーの行なので、自分の書き込みが消した行とはみなさない。書いた直後に After を呼ぶ QuickER 版だけで起きる）
    /// </summary>
    private static ExecCheck WriteStatement_RekeyedDelete() =>
        new(
            "delete-of-row-rekeyed-by-hook",
            assembly =>
            {
                var hook = ProbeKit.Create(ProbeKit.Type(assembly, "WriteStatementHook"));

                return
                [
                    .. WriteStatement_Compare(
                        "Sqlite",
                        WriteStatement_Run(assembly, "RekeyAsync", "Sqlite", hook, hook),
                        "NotFound gone [[k1]t,[k2]t,i0t,i3t]"
                    ),
                ];
            }
        );

    /// <summary>SQLite の接続が流した文を、文の種類と表の名前で控える（EF Core の接続はインターセプター、QuickER 版は接続ファクトリの包みで受ける）</summary>
    private sealed class StatementTrace : DbConnectionInterceptor
    {
        private readonly List<string> _statements = [];

        public void Start() => _statements.Clear();

        public string Take() => string.Join("; ", _statements);

        /// <summary>開いた接続に、文の始まりごとに呼ばれる手を付ける</summary>
        public void Attach(SqliteConnection connection) =>
            SQLitePCL.raw.sqlite3_trace(connection.Handle, (_, sql) => Add(sql), null);

        public override void ConnectionOpened(
            System.Data.Common.DbConnection connection,
            ConnectionEndEventData eventData
        ) => Attach((SqliteConnection)connection);

        public override Task ConnectionOpenedAsync(
            System.Data.Common.DbConnection connection,
            ConnectionEndEventData eventData,
            CancellationToken cancellationToken = default
        )
        {
            Attach((SqliteConnection)connection);
            return Task.CompletedTask;
        }

        private void Add(string sql)
        {
            var match = System.Text.RegularExpressions.Regex.Match(
                sql,
                """^\s*(?:(INSERT) INTO|(UPDATE)|(DELETE) FROM|(CREATE) TABLE|(DROP) TABLE|(SELECT)\b.*?\bFROM)\s+(?:temp\.)?"?(\w+)""",
                System.Text.RegularExpressions.RegexOptions.Singleline
            );

            if (match.Success)
            {
                var kind = match.Groups.Values.Skip(1).First(group => group.Success).Value;
                _statements.Add($"{kind} {match.Groups[7].Value}");
            }
        }
    }

    /// <summary>生成物の <c>ISqlConnectionFactory</c> を包み、開いた接続へ <see cref="StatementTrace"/> を付ける</summary>
    private class TracingFactoryProxy : System.Reflection.DispatchProxy
    {
        private object _inner = null!;
        private StatementTrace _trace = null!;

        public static object Create(Type contract, object inner, StatementTrace trace)
        {
            var proxy = Create(contract, typeof(TracingFactoryProxy));
            ((TracingFactoryProxy)proxy)._inner = inner;
            ((TracingFactoryProxy)proxy)._trace = trace;
            return proxy;
        }

        protected override object? Invoke(
            System.Reflection.MethodInfo? targetMethod,
            object?[]? args
        )
        {
            var connection = (SqliteConnection)targetMethod!.Invoke(_inner, args)!;
            connection.StateChange += (_, change) =>
            {
                if (change.CurrentState == System.Data.ConnectionState.Open)
                {
                    _trace.Attach(connection);
                }
            };
            return connection;
        }
    }
}
