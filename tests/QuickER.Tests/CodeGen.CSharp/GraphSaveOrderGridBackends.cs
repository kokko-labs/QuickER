using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using QuickER.Runtime.Sqlite;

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
/// <param name="Count">保存か一括の削除が答えた件数（断られたら 0）</param>
internal sealed record GridSave(
    string Answer,
    IReadOnlyList<int> Before,
    IReadOnlyList<int> After,
    string Stored,
    int Count
)
{
    /// <summary>保存が通ったか</summary>
    public bool IsAccepted => Answer == Accepted;

    /// <summary>通った保存の答え</summary>
    public const string Accepted = "accepted";
}

/// <summary>網の組を保存する SQLite と、保存の答えの読み方</summary>
/// <remarks>
/// SQLite は名前つきのメモリ内の DB で、接続を 1 本開いたままにして残す。1 組ごとに行を入れ直す。
/// </remarks>
internal abstract class GridDatabase : IDisposable
{
    /// <summary>EF Core が、文の順を決められないと断った答え</summary>
    public const string Circular = "circular";

    /// <summary>書く行が、同じ保存で消す行を新しく指すので、書く前に断った答え</summary>
    public const string RefusedReference = "refused-reference";

    private const int UniqueViolation = 2067;
    private const int ForeignKeyViolation = 787;

    private readonly SqliteConnection _kept;

    /// <summary>表を作る DDL を流し、空の DB を作る</summary>
    protected GridDatabase(string ddl)
    {
        _kept = new SqliteConnection(ConnectionString);
        _kept.Open();
        Execute(ddl);
    }

    protected string ConnectionString { get; } =
        $"Data Source=grid-{Guid.NewGuid():N};Mode=Memory;Cache=Shared;Foreign Keys=True";

    public void Dispose()
    {
        SqliteConnection.ClearPool(_kept);
        _kept.Dispose();
    }

    /// <summary>保存を流して答えの種類を読み、残った行を読み直す</summary>
    /// <param name="isWritten">行に文を流す保存か（流さない行のフックは記録から外す）</param>
    /// <param name="log">フックが呼ばれた行の記録</param>
    /// <param name="save">保存か一括の削除（件数を返す）</param>
    /// <param name="dump">残った行の読み方</param>
    protected static async Task<GridSave> ObserveAsync(
        Func<int, bool> isWritten,
        GridHookLog log,
        Func<Task<int>> save,
        Func<Task<string>> dump
    )
    {
        string answer;
        var count = 0;

        try
        {
            count = await save();
            answer = GridSave.Accepted;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            answer = AnswerOf(ex);
        }

        return new GridSave(answer, Written(log.Before), Written(log.After), await dump(), count);

        // 消す行の下の新しい行は、文を流さずにフックだけ走る
        int[] Written(IEnumerable<int> hooked) => [.. hooked.Where(isWritten)];
    }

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

    /// <summary>断りの例外を、答えの種類へ直す</summary>
    protected static string AnswerOf(Exception thrown)
    {
        for (var at = thrown; at is not null; at = at.InnerException)
        {
            SaveRefusalRows.Verify(at);

            switch (at)
            {
                case SqliteException { SqliteExtendedErrorCode: UniqueViolation }:
                    return "unique";
                case SqliteException { SqliteExtendedErrorCode: ForeignKeyViolation }:
                    return "foreign-key";
                case SaveConflictException:
                    return "no-row";
                case InvalidOperationException refusal when GridPlan.IsRefusedReference(refusal):
                    return RefusedReference;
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

/// <summary>網の組を、手書きの型を使う本物の Repository で保存する土台（外部キーの規則ごとに 1 つ作る）</summary>
/// <param name="rule">外部キーの規則</param>
/// <param name="ddl">規則の参照アクションを受けて、表を作る DDL を組む関数</param>
internal abstract class GridWorld(GridForeignKeyRule rule, Func<string, string> ddl)
    : GridDatabase(ddl(GridForeignKeyRules.ActionOf(rule)))
{
    protected GridForeignKeyRule Rule { get; } = rule;

    /// <summary>保存の前の行を入れ直し、組のグラフを 1 回保存する</summary>
    public abstract Task<GridSave> SaveAsync(
        GridBackend backend,
        GridCase gridCase,
        CancellationToken cancellationToken
    );

    /// <summary>行に文を流す保存か</summary>
    protected static Func<int, bool> IsWritten(GridCase gridCase) =>
        row => gridCase.StatementOf(row) is not null;

    /// <summary>
    /// 残った行を <see cref="GridStore.Dump"/> と同じ形で書く（キーは 1 から・番号は 0 から。大文字の綴りの名前には <c>^</c>、
    /// 末尾に空白のある名前には <c>_</c> を付ける）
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
                        $"{row.Key - 1}:{row.Name!.TrimEnd()[1..]}{(row.Name[0] == 'N' ? "^" : "")}{(row.Name[^1] == ' ' ? "_" : "")}:{(row.Above ?? 0) - 1}:{(row.Link ?? 0) - 1}"
                    )
                )
        );

    /// <summary>行の番号をキーへ直す（-1 は NULL）</summary>
    protected static int? KeyOrNull(int row) => row < 0 ? null : row + 1;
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

/// <summary>網の 1 つの表（<see cref="GridEntity"/>）を保存する</summary>
/// <param name="rule">外部キーの規則</param>
/// <param name="nameCollation">名前の列の照合順序（既定は綴りのまま比べる <c>BINARY</c>）</param>
internal sealed class GridBackends(GridForeignKeyRule rule, string nameCollation = "BINARY")
    : GridWorld(
        rule,
        action =>
            "CREATE TABLE grid_rows (row_id INTEGER PRIMARY KEY, "
            + $"name TEXT NOT NULL COLLATE {nameCollation} UNIQUE, "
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
            IsWritten(gridCase),
            log,
            async () =>
                (
                    await repository.SaveAsync(
                        GridPlan.RootsOf(gridCase),
                        cancellationToken: cancellationToken
                    )
                ).Count,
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
    internal sealed class GridContext<TRule>(DbContextOptions<GridContext<TRule>> options)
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
                    .WithOne(row => row.Above)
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
