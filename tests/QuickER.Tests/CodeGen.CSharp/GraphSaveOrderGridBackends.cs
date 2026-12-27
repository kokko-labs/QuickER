using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using QuickER.Runtime;
using QuickER.Runtime.EntityFrameworkCore;
using QuickER.Runtime.InMemory;
using QuickER.Runtime.Sqlite;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>網の組を流す実装先</summary>
internal enum GridBackend
{
    /// <summary>QuickER 版（ADO.NET）の SQLite</summary>
    AdoSqlite,

    /// <summary>インメモリ</summary>
    InMemory,

    /// <summary>EF Core 版の SQLite</summary>
    EfCoreSqlite,
}

/// <summary>実装先の Repository に 1 組を保存させた結果</summary>
/// <param name="Answer">
/// 答え（<c>accepted</c>・<c>unique</c>・<c>foreign-key</c>・<c>no-row</c>・<c>circular</c>。ほかは例外の型と文言）
/// </param>
/// <param name="Before">Before フックが呼ばれた、文を流す行の番号（呼ばれた順）</param>
/// <param name="After">After フックが呼ばれた、文を流す行の番号（呼ばれた順）</param>
/// <param name="Stored">保存の後に残った行（<see cref="GridStore.Dump"/> と同じ形）</param>
internal sealed record GridSave(
    string Answer,
    IReadOnlyList<int> Before,
    IReadOnlyList<int> After,
    string Stored
)
{
    /// <summary>保存が通ったか</summary>
    public bool IsAccepted => Answer == Accepted;

    /// <summary>通った保存の答え</summary>
    public const string Accepted = "accepted";
}

/// <summary>網の組を、手書きの型を使う本物の Repository で保存する土台（外部キーの規則ごとに 1 つ作る）</summary>
/// <remarks>
/// SQLite は名前つきのメモリ内の DB で、接続を 1 本開いたままにして残す。1 組ごとに行を入れ直す。
/// </remarks>
internal abstract class GridWorld : IDisposable
{
    /// <summary>EF Core が、文の順を決められないと断った答え</summary>
    public const string Circular = "circular";

    private const int UniqueViolation = 2067;
    private const int ForeignKeyViolation = 787;

    private readonly SqliteConnection _kept;

    /// <summary>規則の参照アクションを受けて表を作る DDL を流し、空の DB を作る</summary>
    protected GridWorld(GridForeignKeyRule rule, Func<string, string> ddl)
    {
        Rule = rule;
        _kept = new SqliteConnection(ConnectionString);
        _kept.Open();
        Execute(
            ddl(
                rule switch
                {
                    GridForeignKeyRule.NoAction => "ON DELETE NO ACTION",
                    GridForeignKeyRule.Cascade => "ON DELETE CASCADE",
                    GridForeignKeyRule.SetNull => "ON DELETE SET NULL",
                    _ => throw new InvalidOperationException($"知らない規則 {rule}"),
                }
            )
        );
    }

    protected GridForeignKeyRule Rule { get; }

    protected string ConnectionString { get; } =
        $"Data Source=grid-{Guid.NewGuid():N};Mode=Memory;Cache=Shared;Foreign Keys=True";

    /// <summary>保存の前の行を入れ直し、組のグラフを 1 回保存する</summary>
    public abstract Task<GridSave> SaveAsync(
        GridBackend backend,
        GridCase gridCase,
        CancellationToken cancellationToken
    );

    public void Dispose()
    {
        SqliteConnection.ClearPool(_kept);
        _kept.Dispose();
    }

    /// <summary>保存を流して答えの種類を読み、残った行を読み直す</summary>
    protected static async Task<GridSave> ObserveAsync(
        GridCase gridCase,
        GridHookLog log,
        Func<Task> save,
        Func<Task<string>> dump
    )
    {
        string answer;

        try
        {
            await save();
            answer = GridSave.Accepted;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            answer = AnswerOf(ex);
        }

        return new GridSave(answer, Written(log.Before), Written(log.After), await dump());

        // 消す行の下の新しい行は、文を流さずにフックだけ走る
        int[] Written(IEnumerable<int> hooked) =>
            [.. hooked.Where(row => gridCase.StatementOf(row) is not null)];
    }

    /// <summary>
    /// 残った行を <see cref="GridStore.Dump"/> と同じ形で書く（キーは 1 から・番号は 0 から。大文字の綴りの名前には <c>^</c> を付ける）
    /// </summary>
    protected static string Dump(
        IEnumerable<(int Key, string? Name, int? Above, int? Link)> rows
    ) =>
        string.Join(
            " ",
            rows.OrderBy(row => row.Key)
                .Select(row =>
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{row.Key - 1}:{row.Name![1..]}{(row.Name[0] == 'N' ? "^" : "")}:{(row.Above ?? 0) - 1}:{(row.Link ?? 0) - 1}"
                    )
                )
        );

    /// <summary>行の番号をキーへ直す（-1 は NULL）</summary>
    protected static int? KeyOrNull(int row) => row < 0 ? null : row + 1;

    /// <summary>問い合わせの行を全部読む</summary>
    protected List<TRow> Query<TRow>(string sql, Func<SqliteDataReader, TRow> read)
    {
        using var command = _kept.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<TRow>();

        while (reader.Read())
        {
            rows.Add(read(reader));
        }

        return rows;
    }

    protected void Execute(string sql)
    {
        using var command = _kept.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static string AnswerOf(Exception thrown)
    {
        for (var at = thrown; at is not null; at = at.InnerException)
        {
            switch (at)
            {
                case SqliteException { SqliteExtendedErrorCode: UniqueViolation }:
                    return "unique";
                case SqliteException { SqliteExtendedErrorCode: ForeignKeyViolation }:
                    return "foreign-key";
                case SaveConflictException:
                    return "no-row";
                case InvalidOperationException when Says(at, "circular dependency"):
                    return Circular;
                case InvalidOperationException when Says(at, "violates the UNIQUE constraint"):
                    return "unique";
            }
        }

        return $"{thrown.GetType().Name}: {thrown.Message.Split('\n')[0].Trim()}";

        static bool Says(Exception thrown, string text) =>
            thrown.Message.Contains(text, StringComparison.Ordinal);
    }
}

/// <summary>フックが呼ばれた行の番号（前後に分け、呼ばれた順に記録する）</summary>
internal sealed class GridHookLog
{
    public List<int> Before { get; } = [];

    public List<int> After { get; } = [];
}

/// <summary>フックが呼ばれた行を記録する</summary>
internal sealed class GridRecorder<TEntity>(GridHookLog log, Func<TEntity, int> keyOf)
    : ISaveHook<TEntity>
    where TEntity : EntityBaseCore
{
    public Task<SaveHookDecision> BeforeSaveAsync(
        TEntity entity,
        SaveOperation operation,
        CancellationToken cancellationToken = default
    )
    {
        log.Before.Add(keyOf(entity) - 1);
        return Task.FromResult(SaveHookDecision.Proceed);
    }

    public Task AfterSaveAsync(
        TEntity entity,
        SaveOperation operation,
        ISaveHookContext context,
        CancellationToken cancellationToken = default
    )
    {
        log.After.Add(keyOf(entity) - 1);
        return Task.CompletedTask;
    }
}

/// <summary>EF Core の外部キーの設定（生成器と同じく、CASCADE のほかは ClientNoAction）</summary>
internal interface IGridDeleteRule
{
    static abstract DeleteBehavior Behavior { get; }
}

/// <summary>CASCADE の外部キーの設定</summary>
internal sealed class GridCascadeRule : IGridDeleteRule
{
    public static DeleteBehavior Behavior => DeleteBehavior.Cascade;
}

/// <summary>CASCADE のほかの外部キーの設定</summary>
internal sealed class GridClientRule : IGridDeleteRule
{
    public static DeleteBehavior Behavior => DeleteBehavior.ClientNoAction;
}

/// <summary>手書きの型の 3 つの実装先</summary>
internal static class HandwrittenRepositories
{
    public sealed class Ado<TEntity>(ISqlConnectionFactory factory, ISaveHookRegistry? hooks = null)
        : SqliteRepositoryCore<TEntity, int>(factory, hooks)
        where TEntity : EntityBaseCore, new();

    public sealed class Memory<TEntity>(InMemoryDataStore store, ISaveHookRegistry? hooks = null)
        : InMemoryRepositoryCore<TEntity, int>(store, hooks)
        where TEntity : EntityBaseCore, new();

    public sealed class Ef<TEntity, TContext>(
        string connectionString,
        ISaveHookRegistry? hooks = null
    )
        : EfCoreRepositoryCore<TEntity, int, TContext>(
            new Contexts<TContext>(connectionString),
            hooks
        )
        where TEntity : EntityBaseCore, new()
        where TContext : DbContext;

    private sealed class Contexts<TContext>(string connectionString) : IDbContextFactory<TContext>
        where TContext : DbContext
    {
        private readonly DbContextOptions<TContext> _options =
            new DbContextOptionsBuilder<TContext>()
                .UseSqlite(connectionString)
                .IgnoreServiceProviderCacheLimit()
                .Options;

        public TContext CreateDbContext() =>
            (TContext)Activator.CreateInstance(typeof(TContext), _options)!;
    }

    /// <summary>行の操作のメンバーを列から外す（生成したモデルと同じ）</summary>
    public static EntityTypeBuilder<TEntity> Plain<TEntity>(EntityTypeBuilder<TEntity> entity)
        where TEntity : EntityBaseCore
    {
        entity.Ignore(row => row.RowState);
        entity.Ignore(row => row.IsAdded);
        entity.Ignore(row => row.IsUpdated);
        entity.Ignore(row => row.IsRemoved);
        entity.Ignore(row => row.HasChanges);
        return entity;
    }
}

/// <summary>網の 1 つの表（<see cref="GridEntity"/>）を保存する</summary>
/// <param name="rule">外部キーの規則</param>
/// <param name="ignoresNameCase">DB の名前の列が、大文字小文字を区別せずに比べるか</param>
internal sealed class GridBackends(GridForeignKeyRule rule, bool ignoresNameCase = false)
    : GridWorld(
        rule,
        action =>
            "CREATE TABLE grid_rows (row_id INTEGER PRIMARY KEY, "
            + $"name TEXT NOT NULL{(ignoresNameCase ? " COLLATE NOCASE" : "")} UNIQUE, "
            + $"above_id INTEGER REFERENCES grid_rows (row_id) {action}, "
            + $"link_id INTEGER REFERENCES grid_rows (row_id) {action})"
    )
{
    public override async Task<GridSave> SaveAsync(
        GridBackend backend,
        GridCase gridCase,
        CancellationToken cancellationToken
    )
    {
        var log = new GridHookLog();
        var hooks = new SaveHookRegistry().Add(
            new GridRecorder<GridEntity>(log, entity => entity.RowId)
        );
        var store = new InMemoryDataStore();

        if (backend == GridBackend.InMemory)
        {
            await SeedAsync(store, gridCase, cancellationToken);
        }
        else
        {
            Seed(gridCase);
        }

        IRepositoryCore<GridEntity, int> repository = backend switch
        {
            GridBackend.AdoSqlite => new HandwrittenRepositories.Ado<GridEntity>(
                new SqlConnectionFactory(ConnectionString),
                hooks
            ),
            GridBackend.InMemory => new HandwrittenRepositories.Memory<GridEntity>(store, hooks),
            GridBackend.EfCoreSqlite when Rule == GridForeignKeyRule.Cascade =>
                new HandwrittenRepositories.Ef<GridEntity, GridContext<GridCascadeRule>>(
                    ConnectionString,
                    hooks
                ),
            GridBackend.EfCoreSqlite => new HandwrittenRepositories.Ef<
                GridEntity,
                GridContext<GridClientRule>
            >(ConnectionString, hooks),
            _ => throw new InvalidOperationException($"知らない実装先 {backend}"),
        };

        return await ObserveAsync(
            gridCase,
            log,
            () =>
                repository.SaveAsync(
                    GridPlan.RootsOf(gridCase),
                    cancellationToken: cancellationToken
                ),
            async () =>
                Dump(
                    (await repository.GetAllAsync(cancellationToken)).Select(row =>
                        (row.RowId, row.Name, row.AboveId, row.LinkId)
                    )
                )
        );
    }

    private static async Task SeedAsync(
        InMemoryDataStore store,
        GridCase gridCase,
        CancellationToken cancellationToken
    )
    {
        var repository = new HandwrittenRepositories.Memory<GridEntity>(store);

        for (var row = 0; row < gridCase.Rows.Count; row++)
        {
            if (gridCase.Rows[row] is { IsStored: true } stored)
            {
                await repository.InsertAsync(
                    new GridEntity
                    {
                        RowId = row + 1,
                        Name = GridPlan.NameText(row),
                        AboveId = KeyOrNull(stored.StoredAbove),
                        LinkId = KeyOrNull(stored.StoredLink),
                        RowState = RowState.Added,
                    },
                    cancellationToken
                );
            }
        }
    }

    /// <summary>前の組の行を消し、保存の前の行を入れる（参照は、全部の行を入れてから付ける）</summary>
    private void Seed(GridCase gridCase)
    {
        var sql = new List<string>
        {
            "UPDATE grid_rows SET above_id = NULL, link_id = NULL",
            "DELETE FROM grid_rows",
        };
        var references = new List<string>();

        for (var row = 0; row < gridCase.Rows.Count; row++)
        {
            if (gridCase.Rows[row] is not { IsStored: true } stored)
            {
                continue;
            }

            sql.Add(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"INSERT INTO grid_rows (row_id, name) VALUES ({row + 1}, '{GridPlan.NameText(row)}')"
                )
            );
            references.Add(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"UPDATE grid_rows SET above_id = NULLIF({stored.StoredAbove + 1}, 0), link_id = NULLIF({stored.StoredLink + 1}, 0) WHERE row_id = {row + 1}"
                )
            );
        }

        Execute(string.Join("; ", [.. sql, .. references]));
    }

    /// <summary>網の表の文脈（モデルは文脈の型ごとに控えられるので、設定ごとに型を分ける）</summary>
    private sealed class GridContext<TRule>(DbContextOptions<GridContext<TRule>> options)
        : DbContext(options)
        where TRule : IGridDeleteRule
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<GridEntity>(entity =>
            {
                HandwrittenRepositories.Plain(entity);
                entity.HasKey(row => row.RowId);
                entity.Property(row => row.RowId).ValueGeneratedNever();
                entity.HasIndex(row => row.Name).IsUnique();
                entity
                    .HasMany(row => row.Below)
                    .WithOne()
                    .HasForeignKey(row => row.AboveId)
                    .OnDelete(TRule.Behavior);
                entity
                    .HasOne(row => row.Link)
                    .WithMany()
                    .HasForeignKey(row => row.LinkId)
                    .OnDelete(TRule.Behavior);
            });
    }
}
