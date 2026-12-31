using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using QuickER.Runtime;
using QuickER.Runtime.EntityFrameworkCore;
using QuickER.Runtime.InMemory;
using QuickER.Runtime.Sqlite;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>保存が書く行の外部キーが、同じ保存で消す行を指す形の答えを、形・外部キーの規則・実装先ごとに固定するテストクラス</summary>
/// <remarks>
/// <para>
/// 新しく指す形（新しい行・この保存で外部キーを変えた行）は、どの規則でも、どの実装先も書く前に断る。前から指している行は
/// 参照アクションに任せるので、答えは規則ごとに分かれる（インメモリは外部キーを持たないので、どの規則でも値が残る）。
/// </para>
/// <para>
/// 行の並び・操作・深さの組み合わせは順の総当たり（<see cref="GraphSaveOrderGridBackendTests"/>）が流す。ここには、総当たりが
/// 作らない形（消す行の置き換え・フックの手・論理の外部キー・綴りの違い・保存先に無い行）と、HTTP 越しの答えを置く。
/// </para>
/// </remarks>
public sealed class GraphSaveDeletedReferenceTests(ITestOutputHelper output)
{
    /// <summary>行 a を消す保存で、行 w が a を指す形</summary>
    public enum Shape
    {
        /// <summary>新しい行が指す</summary>
        NewRow,

        /// <summary>更新する行が、空だった外部キーを a へ変える</summary>
        NewLink,

        /// <summary>更新する行が、b を指す外部キーを a へ変える</summary>
        MovedLink,

        /// <summary>更新する行が、前から指している</summary>
        KeptUpdated,

        /// <summary>変更なしの行が、前から指している</summary>
        KeptUnchanged,

        /// <summary>更新する行が保存先にもう無い</summary>
        GoneWriter,

        /// <summary>a を同じキーで作り直す保存の、新しい行が指す</summary>
        Replaced,

        /// <summary>a を同じキーで作り直す保存の、更新する行が a へ外部キーを変える</summary>
        ReplacedNewLink,

        /// <summary>a を、大文字小文字の違う綴りのキーで作り直す保存の、新しい行が a を指す</summary>
        ReplacedInOtherSpelling,

        /// <summary>a を作り直す行を、フックの Before が飛ばす</summary>
        ReplacementSkipped,

        /// <summary>a を作り直す行の Before が、自分の印を外す（聞いた行は、印を外しても書く）</summary>
        ReplacementUnmarked,

        /// <summary>新しい行が、DB に無い論理の外部キーで指す</summary>
        Logical,

        /// <summary>新しい行が、大文字小文字の違う綴りで指す（DB は同じ値とみなす）</summary>
        OtherSpelling,

        /// <summary>更新する行の Before が、外部キーを a へ変える</summary>
        HookNames,

        /// <summary>a を指すはずだった更新する行の Before が、外部キーを空にする</summary>
        HookLeaves,

        /// <summary>前から指す行の Before が、a に削除の印を付ける</summary>
        HookDeletesKept,

        /// <summary>外部キーを a へ変えた行の Before が、a に削除の印を付ける</summary>
        HookDeletesNamed,
    }

    private const string Refused = GridDatabase.RefusedReference;

    /// <summary>a を作り直す行の本文（残った行がどちらかを見分ける）</summary>
    private const string Again = "again";

    /// <summary>書く前に断る形</summary>
    private static readonly HashSet<Shape> _refused =
    [
        Shape.NewRow,
        Shape.NewLink,
        Shape.MovedLink,
        Shape.ReplacementSkipped,
        Shape.HookNames,
        Shape.HookDeletesNamed,
    ];

    /// <summary>規則と実装先に依らず通る形の、残る行</summary>
    private static readonly Dictionary<Shape, string> _accepted = new()
    {
        [Shape.Replaced] = "a! b w@a",
        [Shape.ReplacedNewLink] = "a! b w@a",
        [Shape.ReplacedInOtherSpelling] = "A! b w@a",
        [Shape.ReplacementUnmarked] = "a! b w@a",
        [Shape.Logical] = "b w~a",
        [Shape.HookLeaves] = "b w",
    };

    public static MatrixTheoryData<Shape, string> Cases { get; } =
        new(Enum.GetValues<Shape>(), Enum.GetNames<GridForeignKeyRule>());

    [Theory(
        DisplayName = "[保存の順] 同じ保存で消す行を新しく指す行は書く前に断り、前から指す行は参照アクションのとおりにする"
    )]
    [MemberData(nameof(Cases))]
    public async Task Save_AnswersReferencesToDeletedRows(Shape shape, string ruleName)
    {
        var rule = Enum.Parse<GridForeignKeyRule>(ruleName);
        using var log = SaveAnswerLog.Open($"deleted-reference-{shape}-{rule}");
        var problems = new List<string>();

        foreach (var backend in SaveHookGrid.Backends)
        {
            // 前後の手が別の根の行に届くのは、フックと利用者が同じインスタンスを持つときだけ
            if (
                backend == HookBackend.Remote
                && shape is Shape.HookDeletesKept or Shape.HookDeletesNamed
            )
            {
                continue;
            }

            var answer = await SaveAsync(backend, shape, rule);
            log.Write(() => ($"{backend}｜{shape}｜{rule}", answer, "", ""));
            output.WriteLine($"{backend}: {answer}");
            var id = $"{backend}-{shape}-{rule}";
            LostWriters.Run(
                id,
                () => answer.Should().Be(Expected(backend, shape, rule), id),
                problems
            );
        }

        KnownCaseLedger.ThrowIfAny(problems);
    }

    /// <summary>作り直す行を指す行が消えるのに、成功と答える組の既知の失敗</summary>
    private static readonly KnownCaseLedger LostWriters = new(
        EngineIds.GeneratedRuntime,
        [
            .. new[]
            {
                (Shape.Replaced, "[a! b]"),
                (Shape.ReplacedNewLink, "[a! b]"),
                (Shape.ReplacementUnmarked, "[a! b]"),
                (Shape.ReplacedInOtherSpelling, "[A! b]"),
            }.Select(lost =>
                KnownCaseLedger.Case(
                    $"{HookBackend.EfCoreSqlite}-{lost.Item1}-{GridForeignKeyRule.Cascade}",
                    "成功と答えたのに、作り直す行を指す行が消える（EF Core の置き換え）",
                    GraphSaveRedesignSlices.EfCore,
                    lost.Item2
                )
            ),
        ]
    );

    private static string Expected(HookBackend backend, Shape shape, GridForeignKeyRule rule)
    {
        var before = $"[{StoredRows(shape)}]";

        if (_refused.Contains(shape))
        {
            return backend == HookBackend.Remote ? $"remote-500 {before}" : $"{Refused} {before}";
        }

        if (_accepted.TryGetValue(shape, out var rows))
        {
            return $"accepted [{rows}]";
        }

        if (shape == Shape.GoneWriter)
        {
            return $"conflict-NotFound {before}";
        }

        if (backend == HookBackend.InMemory)
        {
            return $"accepted [b w@{(shape == Shape.OtherSpelling ? "A" : "a")}]";
        }

        // EF Core は、綴りの違う値が消す行を指すことを知らないので、消す文を先に送り、DB が後の行を断る
        if (backend == HookBackend.EfCoreSqlite && shape == Shape.OtherSpelling)
        {
            return $"foreign-key {before}";
        }

        return rule switch
        {
            GridForeignKeyRule.Cascade => "accepted [b]",
            GridForeignKeyRule.SetNull => "accepted [b w]",
            _ => $"{(backend == HookBackend.Remote ? "remote-500" : "foreign-key")} {before}",
        };
    }

    [Theory(
        DisplayName = "[保存の順] 消す行を新しく指す保存を断る文は、書く行・外部キー・消す行を名指しする"
    )]
    [InlineData(Shape.NewRow, "the Link of the new NoteEntity names NoteEntity with key 'a'")]
    [InlineData(Shape.NewLink, "the Link of NoteEntity with key 'w' names NoteEntity with key 'a'")]
    public async Task Save_NamesTheRowsItRefuses(Shape shape, string named)
    {
        var (roots, _) = Roots(shape);
        var store = new InMemoryDataStore();
        await SeedAsync(store, shape);

        var save = () => new HandwrittenRepositories.Memory<NoteEntity>(store).SaveAsync(roots);

        (await save.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should()
            .StartWith($"The graph cannot be saved: {named}, which the same save deletes")
            .And.EndWith("Set Link to a row that stays, or do not delete the row it names.");
        roots
            .Select(row => row.RowState)
            .Should()
            .Equal(Roots(shape).Roots.Select(row => row.RowState));
    }

    /// <summary>EF Core 版が読む回数</summary>
    /// <remarks>
    /// 保存先の外部キーは、消す行を指す更新する行があるときだけ 1 回読む。フックが後から消す行も、読む回数は、始めから消す
    /// 保存と同じになる。
    /// </remarks>
    [Fact(
        DisplayName = "[保存の順] EF Core 版が、フックの消す行のために保存先を読み足すのは、その行を指す行があるときの 1 回だけ"
    )]
    public async Task EfCore_ReadsUnknownForeignKeysOnce()
    {
        var withoutHooks = await ReadsAsync(Shape.KeptUpdated, hooks: false);
        var withHooks = await ReadsAsync(Shape.KeptUpdated, hooks: true);
        var markedByHook = await ReadsAsync(Shape.HookDeletesKept, hooks: true);
        output.WriteLine($"{withoutHooks} {withHooks} {markedByHook}");
        withoutHooks.Should().BePositive();
        withHooks.Should().Be(withoutHooks);
        markedByHook.Should().Be(withoutHooks);

        static async Task<int> ReadsAsync(Shape shape, bool hooks)
        {
            using var database = new Database(GridForeignKeyRule.SetNull, shape);
            var (roots, hook) = Roots(shape);
            var reads = new ReadCounter();
            await database
                .Counting(hooks ? new SaveHookRegistry().Add(hook) : null, reads)
                .SaveAsync(roots, cancellationToken: TestContext.Current.CancellationToken);
            return reads.Count;
        }
    }

    private static async Task<string> SaveAsync(
        HookBackend backend,
        Shape shape,
        GridForeignKeyRule rule
    )
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var database = new Database(rule, shape);
        var store = new InMemoryDataStore();
        await SeedAsync(store, shape);
        var (roots, hook) = Roots(shape);
        var hooks = new SaveHookRegistry().Add(hook);
        var memory = new HandwrittenRepositories.Memory<NoteEntity>(store, hooks);
        string answer;

        try
        {
            await (
                backend switch
                {
                    HookBackend.AdoSqlite => database.Ado(hooks).SaveAsync(roots),
                    HookBackend.InMemory => memory.SaveAsync(roots),
                    HookBackend.EfCoreSqlite => database.Ef(hooks).SaveAsync(roots),
                    HookBackend.Remote => HandwrittenRemote.SaveAsync(
                        database.Ado(hooks),
                        roots,
                        cancellationToken
                    ),
                    _ => throw new InvalidOperationException($"流さない実装先 {backend}"),
                }
            );
            answer = GridSave.Accepted;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            answer = Database.Answer(ex);
        }

        var rows =
            backend == HookBackend.InMemory
                ? await memory.GetAllAsync(cancellationToken)
                : database.Rows();
        return $"{answer} [{Dump(rows)}]";
    }

    /// <summary>保存の前の行（w は、保存先にある形だけ）</summary>
    private static NoteEntity[] Stored(Shape shape)
    {
        NoteEntity[] named = [new() { Note = "a" }, new() { Note = "b" }];

        return shape switch
        {
            Shape.NewRow
            or Shape.GoneWriter
            or Shape.Replaced
            or Shape.ReplacedInOtherSpelling
            or Shape.ReplacementSkipped
            or Shape.ReplacementUnmarked
            or Shape.Logical
            or Shape.OtherSpelling => named,
            Shape.NewLink or Shape.ReplacedNewLink or Shape.HookNames or Shape.HookDeletesNamed =>
            [
                .. named,
                new() { Note = "w" },
            ],
            Shape.MovedLink => [.. named, new() { Note = "w", Link = "b" }],
            Shape.KeptUpdated or Shape.KeptUnchanged or Shape.HookLeaves or Shape.HookDeletesKept =>
                [.. named, new() { Note = "w", Link = "a" }],
            _ => throw new InvalidOperationException($"知らない形 {shape}"),
        };
    }

    private static string StoredRows(Shape shape) => Dump(Stored(shape));

    /// <summary>保存する根と、保存に付けるフック（手を入れない形では何もしない）</summary>
    private static (NoteEntity[] Roots, NoteHook Hook) Roots(Shape shape)
    {
        var named = new NoteEntity
        {
            Note = "a",
            RowState = shape is Shape.HookDeletesKept or Shape.HookDeletesNamed
                ? RowState.Unchanged
                : RowState.Removed,
        };
        var writer = new NoteEntity
        {
            Note = "w",
            Text = "written",
            Link = shape switch
            {
                Shape.Logical or Shape.HookNames => null,
                Shape.OtherSpelling => "A",
                _ => "a",
            },
            Copy = shape == Shape.Logical ? "a" : null,
            RowState = shape switch
            {
                Shape.NewRow
                or Shape.Replaced
                or Shape.ReplacedInOtherSpelling
                or Shape.ReplacementSkipped
                or Shape.ReplacementUnmarked
                or Shape.Logical
                or Shape.OtherSpelling => RowState.Added,
                Shape.KeptUnchanged => RowState.Unchanged,
                _ => RowState.Updated,
            },
        };
        NoteEntity[] replacement = shape
            is Shape.Replaced
                or Shape.ReplacedNewLink
                or Shape.ReplacedInOtherSpelling
                or Shape.ReplacementSkipped
                or Shape.ReplacementUnmarked
            ?
            [
                new()
                {
                    Note = shape == Shape.ReplacedInOtherSpelling ? "A" : "a",
                    Text = Again,
                    RowState = RowState.Added,
                },
            ]
            : [];

        return (
            [writer, named, .. replacement],
            new NoteHook(
                (row, operation) =>
                {
                    if (row.Note == "w")
                    {
                        switch (shape)
                        {
                            case Shape.HookNames:
                                row.Link = "a";
                                break;
                            case Shape.HookLeaves:
                                row.Link = null;
                                break;
                            case Shape.HookDeletesKept or Shape.HookDeletesNamed:
                                named.MarkRemoved();
                                break;
                        }
                    }
                    else if (operation == SaveOperation.Insert)
                    {
                        switch (shape)
                        {
                            case Shape.ReplacementSkipped:
                                return SaveHookDecision.Skip("kept-out");
                            case Shape.ReplacementUnmarked:
                                row.MarkUnchanged();
                                break;
                        }
                    }

                    return SaveHookDecision.Proceed;
                }
            )
        );
    }

    private static string Dump(IEnumerable<NoteEntity> rows) =>
        string.Join(
            ' ',
            rows.OrderBy(row => row.Note, StringComparer.Ordinal)
                .Select(row =>
                    row.Note
                    + (row.Text == Again ? "!" : "")
                    + (row.Link is null ? "" : $"@{row.Link}")
                    + (row.Copy is null ? "" : $"~{row.Copy}")
                )
        );

    private static async Task SeedAsync(InMemoryDataStore store, Shape shape)
    {
        var repository = new HandwrittenRepositories.Memory<NoteEntity>(store);

        foreach (var row in Stored(shape))
        {
            row.RowState = RowState.Added;
            await repository.InsertAsync(row, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>自分の表を指す行（DB にある外部キーと、論理の外部キーを 1 本ずつ）</summary>
    [Table("notes")]
    private sealed class NoteEntity : EntityBaseCore
    {
        [Key]
        [Column("note")]
        public string Note { get; set; } = "";

        [Column("body")]
        public string Text { get; set; } = "";

        [Column("link")]
        public string? Link { get; set; }

        [Column("copy")]
        public string? Copy { get; set; }

        [NavigationReference("notes", "note", "notes", "link", false, false, true)]
        public NoteEntity? Linked { get; set; }

        [NavigationReference(
            "notes",
            "note",
            "notes",
            "copy",
            false,
            false,
            true,
            IsLogical = true
        )]
        public NoteEntity? Copied { get; set; }
    }

    /// <summary>Before で手を入れるフック</summary>
    private sealed class NoteHook(Func<NoteEntity, SaveOperation, SaveHookDecision> before)
        : ISaveHook<NoteEntity>
    {
        public Task<SaveHookDecision> BeforeSaveAsync(
            NoteEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(before(entity, operation));

        public Task AfterSaveAsync(
            NoteEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => Task.CompletedTask;
    }

    private sealed class Database : GridDatabase
    {
        private readonly bool _cascades;

        public Database(GridForeignKeyRule rule, Shape shape)
            : base(
                "CREATE TABLE notes (note TEXT PRIMARY KEY COLLATE NOCASE NOT NULL, body TEXT NOT NULL, "
                    + $"link TEXT COLLATE NOCASE REFERENCES notes (note) {GridForeignKeyRules.ActionOf(rule)}, copy TEXT)"
            )
        {
            _cascades = rule == GridForeignKeyRule.Cascade;

            foreach (var row in Stored(shape))
            {
                Execute(
                    $"INSERT INTO notes VALUES ('{row.Note}', '', {(row.Link is null ? "NULL" : $"'{row.Link}'")}, NULL)"
                );
            }
        }

        public HandwrittenRepositories.Ado<NoteEntity> Ado(ISaveHookRegistry hooks) =>
            new(new SqlConnectionFactory(ConnectionString), hooks);

        public IRepositoryCore<NoteEntity, int> Ef(ISaveHookRegistry hooks) =>
            _cascades
                ? new HandwrittenRepositories.Ef<NoteEntity, NoteContext<GridCascadeRule>>(
                    ConnectionString,
                    hooks
                )
                : new HandwrittenRepositories.Ef<NoteEntity, NoteContext<GridClientRule>>(
                    ConnectionString,
                    hooks
                );

        /// <summary>読む文を数える EF Core 版（<see cref="GridForeignKeyRule.SetNull"/> で使う）</summary>
        public IRepositoryCore<NoteEntity, int> Counting(
            ISaveHookRegistry? hooks,
            ReadCounter reads
        ) => new CountedRepository(new CountedContexts(ConnectionString, reads), hooks);

        public IReadOnlyList<NoteEntity> Rows() =>
            Query(
                "SELECT note, link, copy, body FROM notes",
                reader => new NoteEntity
                {
                    Note = reader.GetString(0),
                    Link = reader.IsDBNull(1) ? null : reader.GetString(1),
                    Copy = reader.IsDBNull(2) ? null : reader.GetString(2),
                    Text = reader.GetString(3),
                }
            );

        public static string Answer(Exception thrown) =>
            thrown switch
            {
                SaveConflictException conflict => $"conflict-{conflict.Reason}",
                RemoteRepositoryException remote => $"remote-{(int?)remote.StatusCode}",
                _ => AnswerOf(thrown),
            };
    }

    private sealed class CountedRepository(
        IDbContextFactory<NoteContext<GridClientRule>> contexts,
        ISaveHookRegistry? hooks
    ) : EfCoreRepositoryCore<NoteEntity, int, NoteContext<GridClientRule>>(contexts, hooks);

    private sealed class CountedContexts(string connectionString, IInterceptor interceptor)
        : IDbContextFactory<NoteContext<GridClientRule>>
    {
        public NoteContext<GridClientRule> CreateDbContext() =>
            new(
                new DbContextOptionsBuilder<NoteContext<GridClientRule>>()
                    .UseSqlite(connectionString)
                    .IgnoreServiceProviderCacheLimit()
                    .AddInterceptors(interceptor)
                    .Options
            );
    }

    /// <summary>読む文（<c>SELECT</c> で始まる文）を数える</summary>
    private sealed class ReadCounter : DbCommandInterceptor
    {
        public int Count { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            if (command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.Ordinal))
            {
                Count++;
            }

            return ValueTask.FromResult(result);
        }
    }

    /// <summary>表の文脈（モデルは文脈の型ごとに控えられるので、設定ごとに型を分ける）</summary>
    private sealed class NoteContext<TRule>(DbContextOptions<NoteContext<TRule>> options)
        : DbContext(options)
        where TRule : IGridDeleteRule
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var note = HandwrittenRepositories.Plain(modelBuilder.Entity<NoteEntity>());
            note.HasKey(row => row.Note);
            note.Ignore(row => row.Copied);
            note.HasOne(row => row.Linked)
                .WithMany()
                .HasForeignKey(row => row.Link)
                .OnDelete(TRule.Behavior);
        }
    }
}
