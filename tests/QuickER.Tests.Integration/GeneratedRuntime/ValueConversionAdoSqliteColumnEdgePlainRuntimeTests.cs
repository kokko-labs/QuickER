using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedSyncFixture;
using QuickER.Tests.GeneratedSyncFixture.Repositories.Sqlite;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>SQLite の列の端の値の表（<see cref="SqliteColumnEdgeRows"/>）を、値オブジェクトなしの構成の生成物へ流すテストクラス</summary>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.ValueConversion, RuntimeTarget.AdoSqlite)]
public sealed class ValueConversionAdoSqliteColumnEdgePlainRuntimeTests
    : IAsyncLifetime,
        ISqliteColumnEdgeBackend
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly SqliteTempDatabase _sqlite = SqliteTempDatabase.Create();

    private SqlConnectionFactory Connections => new(_sqlite.ReadWriteCreateConnectionString);

    private PlainEdgeRepository Edges => new(Connections);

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
    [Theory(
        DisplayName = "[SQLite/端の値] 値オブジェクトなし：エンティティの列は、どの口でも同じ値に読む"
    )]
    [MemberData(nameof(SqliteColumnEdgeRows.Ids), MemberType = typeof(SqliteColumnEdgeRows))]
    public Task ColumnEdgeRow_Holds(string id) => SqliteColumnEdgeRows.RunAsync(this, id);

    async Task ISqliteColumnEdgeBackend.InsertAsync(EdgeRow row) =>
        await Edges.InsertAsync(New(row), Ct);

    async Task ISqliteColumnEdgeBackend.SaveWithAfterHookAsync(
        EdgeRow row,
        bool stored,
        EdgeFlags flags
    )
    {
        var repository = new PlainEdgeRepository(
            Connections,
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
    private sealed class FlagsOnAfter(EdgeFlags flags) : ISaveHook<PlainEdgeEntity>
    {
        public Task AfterSaveAsync(
            PlainEdgeEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            entity.Flags = flags;

            return Task.CompletedTask;
        }
    }

    private static PlainEdgeEntity New(EdgeRow row) =>
        new()
        {
            Id = row.Id,
            Amount = row.Amount,
            WrappedAmount = row.WrappedAmount,
            Counter = row.Counter,
            WrappedCounter = row.WrappedCounter,
            Flags = row.Flags,
        };

    IReadOnlyList<(string Path, Func<Task<EdgeRow>> ReadAsync)> ISqliteColumnEdgeBackend.Paths(
        ulong id
    ) =>
        [
            ("GetById", async () => Read((await Edges.GetByIdAsync(id, Ct))!)),
            ("GetAll", async () => Read((await Edges.GetAllAsync(Ct)).Single())),
            (
                "ListKeys",
                async () =>
                    Read((await Edges.GetByIdAsync(id, Ct))!) with
                    {
                        Id = await ListedKeyAsync(),
                    }
            ),
            ("Query", async () => Read((await Edges.Query().ToListAsync(Ct)).Single())),
            (
                SqliteColumnEdgeRows.QueryBySqlPath,
                async () =>
                    Read(
                        (
                            await new SqlExecutor(Connections).QueryBySqlAsync<PlainEdgeEntity>(
                                SqliteColumnEdgeRows.SelectAll,
                                cancellationToken: Ct
                            )
                        ).Single()
                    )
            ),
        ];

    /// <summary>ローカルの行を読み書きする口の主キーの一覧の、ただ 1 つの値</summary>
    private async Task<ulong> ListedKeyAsync()
    {
        await using var connection = Connections.CreateConnection();
        await connection.OpenAsync(Ct);

        return (ulong)
            (
                await new SqliteLocalRowStore(Connections).ListKeysAsync<PlainEdgeEntity>(
                    connection,
                    Ct
                )
            ).Single();
    }

    Task<TResult?> ISqliteColumnEdgeBackend.ScalarAsync<TResult>(string sql)
        where TResult : default =>
        new SqlExecutor(Connections).ExecuteScalarSqlAsync<TResult>(sql, cancellationToken: Ct);

    Task<IReadOnlyList<TResult>> ISqliteColumnEdgeBackend.ProjectAsync<TResult>(string sql) =>
        new SqlExecutor(Connections).QueryProjectionBySqlAsync<TResult>(sql, cancellationToken: Ct);

    private static EdgeRow Read(PlainEdgeEntity entity) =>
        new(
            entity.Id,
            entity.Amount,
            entity.WrappedAmount,
            entity.Counter,
            entity.WrappedCounter,
            entity.Flags
        );
}

/// <summary>端の値を持つ手書きのエンティティ</summary>
[Table("column_edges")]
public sealed class PlainEdgeEntity : EntityBase
{
    [Key]
    [Column("id")]
    public ulong Id { get; set; }

    [Column("amount")]
    public decimal Amount { get; set; }

    [Column("wrapped_amount")]
    public decimal? WrappedAmount { get; set; }

    [Column("counter")]
    public ulong Counter { get; set; }

    [Column("wrapped_counter")]
    public ulong? WrappedCounter { get; set; }

    [Column("flags")]
    public EdgeFlags Flags { get; set; }
}

/// <summary>手書きのエンティティのリポジトリ</summary>
public sealed class PlainEdgeRepository(
    ISqlConnectionFactory connectionFactory,
    ISaveHookRegistry? saveHooks = null
) : SqliteRepository<PlainEdgeEntity, ulong>(connectionFactory, saveHooks);
