using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QuickER.Tests.GeneratedPortableFixture;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>SQLite の列の端の値の表（<see cref="SqliteColumnEdgeRows"/>）を、EF Core の構成の生成物へ流すテストクラス</summary>
/// <remarks>DbSet の読み取りは EF Core のもので、生 SQL のエンティティ取得だけが生成物の行の読み取りを通る。</remarks>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.ValueConversion, RuntimeTarget.EfCoreSqlite)]
public sealed class ValueConversionEfCoreSqliteColumnEdgeRuntimeTests
    : IAsyncLifetime,
        ISqliteColumnEdgeBackend
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly SqliteTempDatabase _sqlite = SqliteTempDatabase.Create();

    private EfCoreEdgeContextFactory Contexts => new(_sqlite.ReadWriteCreateConnectionString);

    private EfCoreSqlExecutor<EfCoreEdgeContext> Executor => new(Contexts);

    /// <summary>表を作る</summary>
    public async ValueTask InitializeAsync() =>
        await _sqlite.ApplyDdlAsync(SqliteColumnEdgeRows.Ddl, Ct);

    /// <summary>一時 DB を破棄する</summary>
    public ValueTask DisposeAsync()
    {
        _sqlite.Dispose();

        return ValueTask.CompletedTask;
    }

    /// <summary>表の 1 行を流す</summary>
    /// <param name="id">行の Id</param>
    [Theory(DisplayName = "[EF Core SQLite/端の値] エンティティの列は、どの口でも同じ値に読む")]
    [MemberData(nameof(SqliteColumnEdgeRows.Ids), MemberType = typeof(SqliteColumnEdgeRows))]
    public Task ColumnEdgeRow_Holds(string id) => SqliteColumnEdgeRows.RunAsync(this, id);

    async Task ISqliteColumnEdgeBackend.InsertAsync(EdgeRow row)
    {
        await using var context = Contexts.CreateDbContext();
        context.Edges.Add(New(row));
        await context.SaveChangesAsync(Ct);
    }

    async Task ISqliteColumnEdgeBackend.SaveWithAfterHookAsync(
        EdgeRow row,
        bool stored,
        EdgeFlags flags
    )
    {
        var repository = new EfCoreEdgeRepository(
            Contexts,
            new SaveHookRegistry().Add(new FlagsOnAfter(flags))
        );

        if (stored)
        {
            var read = (await repository.GetByIdAsync(row.Id, Ct))!;
            read.MarkUpdated();
            await repository.SaveAsync(read, cancellationToken: Ct);

            return;
        }

        var added = New(row);
        added.MarkAdded();
        await repository.SaveAsync(added, cancellationToken: Ct);
    }

    /// <summary>書いた後に <c>flags</c> の列だけを変えるフック</summary>
    private sealed class FlagsOnAfter(EdgeFlags flags) : ISaveHook<EfCoreEdgeEntity>
    {
        public Task AfterSaveAsync(
            EfCoreEdgeEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            entity.Flags = flags;

            return Task.CompletedTask;
        }
    }

    private static EfCoreEdgeEntity New(EdgeRow row) =>
        new()
        {
            Id = row.Id,
            Amount = row.Amount,
            WrappedAmount = row.WrappedAmount is { } amount
                ? EfCoreEdgeAmount.Create(amount)
                : null,
            Counter = row.Counter,
            WrappedCounter = row.WrappedCounter is { } counter
                ? EfCoreEdgeCounter.Create(counter)
                : null,
            Flags = row.Flags,
        };

    IReadOnlyList<(string Path, Func<Task<EdgeRow>> ReadAsync)> ISqliteColumnEdgeBackend.Paths(
        ulong id
    ) =>
        [
            ("DbSet", () => ReadDbSetAsync(id)),
            (
                SqliteColumnEdgeRows.QueryBySqlPath,
                async () =>
                    Read(
                        (
                            await Executor.QueryBySqlAsync<EfCoreEdgeEntity>(
                                SqliteColumnEdgeRows.SelectAll,
                                cancellationToken: Ct
                            )
                        ).Single()
                    )
            ),
        ];

    private async Task<EdgeRow> ReadDbSetAsync(ulong id)
    {
        await using var context = Contexts.CreateDbContext();

        return Read(await context.Edges.AsNoTracking().SingleAsync(e => e.Id == id, Ct));
    }

    Task<TResult?> ISqliteColumnEdgeBackend.ScalarAsync<TResult>(string sql)
        where TResult : default =>
        Executor.ExecuteScalarSqlAsync<TResult>(sql, cancellationToken: Ct);

    Task<IReadOnlyList<TResult>> ISqliteColumnEdgeBackend.ProjectAsync<TResult>(string sql) =>
        Executor.QueryProjectionBySqlAsync<TResult>(sql, cancellationToken: Ct);

    private static EdgeRow Read(EfCoreEdgeEntity entity) =>
        new(
            entity.Id,
            entity.Amount,
            entity.WrappedAmount?.Value,
            entity.Counter,
            entity.WrappedCounter?.Value,
            entity.Flags
        );
}

/// <summary>端の値を持つ手書きのエンティティ</summary>
[Table("column_edges")]
public sealed class EfCoreEdgeEntity : EntityBase
{
    [Key]
    [Column("id")]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public ulong Id { get; set; }

    [Column("amount")]
    public decimal Amount { get; set; }

    [Column("wrapped_amount")]
    public EfCoreEdgeAmount? WrappedAmount { get; set; }

    [Column("counter")]
    public ulong Counter { get; set; }

    [Column("wrapped_counter")]
    public EfCoreEdgeCounter? WrappedCounter { get; set; }

    [Column("flags")]
    public EdgeFlags Flags { get; set; }
}

/// <summary>手書きのエンティティだけを持つ DbContext</summary>
public sealed class EfCoreEdgeContext(DbContextOptions<EfCoreEdgeContext> options)
    : DbContext(options)
{
    /// <summary>端の値の表</summary>
    public DbSet<EfCoreEdgeEntity> Edges => Set<EfCoreEdgeEntity>();

    /// <summary>基底のメンバーを外し、値オブジェクトを中身の列へ写す</summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<EfCoreEdgeEntity>(entity =>
        {
            entity.Ignore(e => e.RowState);
            entity
                .Property(e => e.WrappedAmount)
                .HasConversion(value => value!.Value, stored => EfCoreEdgeAmount.Create(stored));
            entity
                .Property(e => e.WrappedCounter)
                .HasConversion(value => value!.Value, stored => EfCoreEdgeCounter.Create(stored));
        });
}

/// <summary><see cref="EfCoreEdgeContext"/> を SQLite の一時 DB へ向けて作る</summary>
/// <param name="connectionString">接続文字列</param>
public sealed class EfCoreEdgeContextFactory(string connectionString)
    : IDbContextFactory<EfCoreEdgeContext>
{
    /// <inheritdoc />
    public EfCoreEdgeContext CreateDbContext() =>
        new(
            new DbContextOptionsBuilder<EfCoreEdgeContext>()
                .UseSqlite(connectionString)
                .IgnoreServiceProviderCacheLimit()
                .Options
        );
}

/// <summary>手書きのエンティティのリポジトリ</summary>
public sealed class EfCoreEdgeRepository(
    IDbContextFactory<EfCoreEdgeContext> contextFactory,
    ISaveHookRegistry? saveHooks = null
) : EfCoreRepository<EfCoreEdgeEntity, ulong, EfCoreEdgeContext>(contextFactory, saveHooks);

/// <summary>decimal を包む手書きの値オブジェクト</summary>
public sealed class EfCoreEdgeAmount
    : ValueObjectOrderedBase<EfCoreEdgeAmount, decimal>,
        IValueObject<EfCoreEdgeAmount, decimal>
{
    private EfCoreEdgeAmount(decimal value)
        : base(value) { }

    static EfCoreEdgeAmount IValueObject<EfCoreEdgeAmount, decimal>.New(decimal value) =>
        new(value);
}

/// <summary>ulong を包む手書きの値オブジェクト</summary>
public sealed class EfCoreEdgeCounter
    : ValueObjectOrderedBase<EfCoreEdgeCounter, ulong>,
        IValueObject<EfCoreEdgeCounter, ulong>
{
    private EfCoreEdgeCounter(ulong value)
        : base(value) { }

    static EfCoreEdgeCounter IValueObject<EfCoreEdgeCounter, ulong>.New(ulong value) => new(value);
}
