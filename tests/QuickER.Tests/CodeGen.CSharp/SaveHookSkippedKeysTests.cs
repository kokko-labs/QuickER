using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using QuickER.Runtime.Sqlite;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>主キーが null の新しい行をフックが飛ばす保存を、4 つの実装先で検証するテストクラス</summary>
/// <remarks>
/// フックの網（<see cref="SaveHookGrid"/>）の行は、どれも 1 列の NOT NULL のキーを持つ。飛ばした行のキーは、飛ばした操作の報告・
/// 行の照合・書く順のどれもが読むので、null の形をここで流す。2 列のキーの表は、保存が対象にしない（実行時に断る）ので形を持たない。
/// </remarks>
public sealed class SaveHookSkippedKeysTests(ITestOutputHelper output)
{
    /// <summary>主キーが null を取り得る行</summary>
    [Table("tags")]
    private sealed class TagEntity : EntityBaseCore
    {
        [Key]
        [Column("tag")]
        public string? Tag { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }

    private const string Ddl = "CREATE TABLE tags (tag TEXT PRIMARY KEY, label TEXT NOT NULL)";

    /// <summary>飛ばす行の数 × 実装先</summary>
    public static MatrixTheoryData<int, string> Rows { get; } =
        new([1, 2], SaveHookGrid.Backends.Select(backend => backend.ToString()));

    [Theory(DisplayName = "[Save フック] 主キーが null の新しい行を飛ばしても、残りの行は書かれる")]
    [MemberData(nameof(Rows))]
    public async Task Save_WritesRowsBesideSkippedKeys(int nullKeys, string backendName)
    {
        var backend = Enum.Parse<HookBackend>(backendName);
        var actual = await SaveAsync(backend, nullKeys);
        output.WriteLine(actual);
        using var log = SaveAnswerLog.Open($"hooks-skipped-{nullKeys}-{backend}");
        log.Write(() => ($"{backend}｜{nullKeys}", actual, "", ""));
        actual.Should().Be($"1 件・飛ばした {nullKeys} [b=written]");
    }

    private static async Task<string> SaveAsync(HookBackend backend, int nullKeys)
    {
        TagEntity[] rows =
        [
            .. Enumerable
                .Range(0, nullKeys)
                .Select(_ => new TagEntity { Label = "skipped", RowState = RowState.Added }),
            new()
            {
                Tag = "b",
                Label = "written",
                RowState = RowState.Added,
            },
        ];
        var hooks = new SaveHookRegistry().Add<EntityBaseCore>(new SkippingHook());
        using var database = new Database();
        var memory = new HandwrittenRepositories.Memory<TagEntity>(new InMemoryDataStore(), hooks);
        var result = backend switch
        {
            HookBackend.AdoSqlite => await database.Ado(hooks).SaveAsync(rows),
            HookBackend.InMemory => await memory.SaveAsync(rows),
            HookBackend.EfCoreSqlite => await database.Ef(hooks).SaveAsync(rows),
            HookBackend.Remote => await HandwrittenRemote.SaveAsync(
                database.Ado(hooks),
                rows,
                TestContext.Current.CancellationToken
            ),
            _ => throw new InvalidOperationException($"流さない実装先 {backend}"),
        };
        var stored =
            backend == HookBackend.InMemory
                ? (await memory.GetAllAsync()).Select(row => $"{row.Tag}={row.Label}")
                : database.Read();
        return $"{result.Count} 件・飛ばした {result.Skipped.Count} [{string.Join(' ', stored)}]";
    }

    private sealed class Database() : GridDatabase(Ddl)
    {
        public HandwrittenRepositories.Ado<TagEntity> Ado(ISaveHookRegistry hooks) =>
            new(new SqlConnectionFactory(ConnectionString), hooks);

        public HandwrittenRepositories.Ef<TagEntity, Context> Ef(ISaveHookRegistry hooks) =>
            new(ConnectionString, hooks);

        public IEnumerable<string> Read() =>
            Query("SELECT tag || '=' || label FROM tags", reader => reader.GetString(0));
    }

    /// <summary>「skipped」の値を持つ行を飛ばすフック</summary>
    private sealed class SkippingHook : ISaveHook<EntityBaseCore>
    {
        public Task<SaveHookDecision> BeforeSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                entity is TagEntity { Label: "skipped" }
                    ? SaveHookDecision.Skip("not-now")
                    : SaveHookDecision.Proceed
            );

        public Task AfterSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => Task.CompletedTask;
    }

    /// <summary>表の文脈</summary>
    private sealed class Context(DbContextOptions<Context> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            HandwrittenRepositories.Plain(modelBuilder.Entity<TagEntity>()).HasKey(row => row.Tag);
        }
    }
}
