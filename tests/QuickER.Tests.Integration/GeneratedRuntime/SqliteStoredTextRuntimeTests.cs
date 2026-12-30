using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.TestSupport;
using Xunit;
using Plain = QuickER.Tests.GeneratedTranslatorParityFixture;
using PlainEf = QuickER.Tests.GeneratedTranslatorParityEfCoreFixture;
using Wrapped = QuickER.Tests.GeneratedTranslatorParityVoFixture;
using WrappedEf = QuickER.Tests.GeneratedTranslatorParityEfCoreVoFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>保存された文字列の表（<see cref="SqliteStoredTextRows"/>）を、時間帯を決めて流す共通の部分</summary>
/// <remarks>
/// ローカルの時間帯はプロセスに 1 つなので、派生は単独で走るコレクション（<see cref="ProcessWideSettingTestCollection"/>）に入れる。
/// </remarks>
public abstract class SqliteStoredTextRuntimeTestsBase : IAsyncLifetime
{
    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly SqliteTempDatabase _db = SqliteTempDatabase.Create(lightJournal: true);
    private ServiceProvider? _provider;

    /// <summary>接続先の Repository と生 SQL の口を登録したコンテナを作る</summary>
    private protected abstract ServiceProvider CreateProvider(string connectionString);

    /// <summary>コンテナから受け皿を作る</summary>
    private protected abstract ISqliteStoredTextBackend CreateBackend(IServiceProvider services);

    /// <summary>表を作る</summary>
    public async ValueTask InitializeAsync()
    {
        await _db.ApplyDdlAsync(Plain.TranslatorParityFixtureDefinition.Build(), Ct);
        _provider = CreateProvider(_db.ReadWriteCreateConnectionString);
    }

    /// <summary>一時 DB を破棄する</summary>
    public async ValueTask DisposeAsync()
    {
        if (_provider is not null)
        {
            await _provider.DisposeAsync();
        }

        _db.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>表の 1 行を流す</summary>
    /// <param name="id">行の Id</param>
    /// <param name="zone">ローカルの時間帯の時差</param>
    [Theory(
        DisplayName = "[SQLite/保存された文字列] 日時と経過時間の列は、どの口でも、機械の時間帯に依らず同じ値に読むか断る"
    )]
    [MemberData(nameof(SqliteStoredTextRows.Cases), MemberType = typeof(SqliteStoredTextRows))]
    public async Task StoredTextRow_Holds(string id, string zone)
    {
        using var local = new LocalTimeZoneScope(SqliteStoredTextRows.Zones[zone]);
        await using var scope = _provider!.CreateAsyncScope();
        await SqliteStoredTextRows.Table[id].Input(CreateBackend(scope.ServiceProvider));
    }
}

/// <summary>保存された文字列の表を、QuickER 版・値オブジェクトなしへ流すテストクラス</summary>
[Trait("Category", "Integration")]
[Collection(ProcessWideSettingTestCollection.Name)]
[RuntimeCell(RuntimeFeatures.ValueConversion, RuntimeTarget.AdoSqlite)]
public sealed class ValueConversionAdoSqliteStoredTextPlainRuntimeTests
    : SqliteStoredTextRuntimeTestsBase
{
    private protected override ServiceProvider CreateProvider(string connectionString) =>
        TranslatorParityAdoSqliteRuntimeTests.BuildRepositoryProvider(connectionString);

    private protected override ISqliteStoredTextBackend CreateBackend(IServiceProvider services) =>
        new Backend(
            services.GetRequiredService<Plain.IProbeRepository>(),
            services.GetRequiredService<Plain.ISqlExecutor>()
        );

    private sealed class Backend(Plain.IProbeRepository repository, Plain.ISqlExecutor executor)
        : ISqliteStoredTextBackend
    {
        public IReadOnlySet<string> ProviderPaths { get; } =
            new HashSet<string>(StringComparer.Ordinal);

        public Task ExecuteAsync(string sql) =>
            executor.ExecuteSqlAsync(sql, cancellationToken: Ct);

        public IReadOnlyList<(
            string Path,
            Func<Task<IReadOnlyList<StoredTextRead>>> ReadAsync
        )> Paths() =>
            [
                ("GetById", async () => [Read((await repository.GetByIdAsync(1, Ct))!)]),
                ("GetAll", async () => [.. (await repository.GetAllAsync(Ct)).Select(Read)]),
                ("Query", async () => [.. (await repository.Query().ToListAsync(Ct)).Select(Read)]),
                (
                    "QueryBySql",
                    async () =>
                        [
                            .. (
                                await executor.QueryBySqlAsync<Plain.ProbeEntity>(
                                    "SELECT * FROM \"probes\"",
                                    cancellationToken: Ct
                                )
                            ).Select(Read),
                        ]
                ),
            ];

        public Task<IReadOnlyList<TResult>> ProjectAsync<TResult>(string sql) =>
            executor.QueryProjectionBySqlAsync<TResult>(sql, cancellationToken: Ct);

        public Task<TResult?> ScalarAsync<TResult>(string sql) =>
            executor.ExecuteScalarSqlAsync<TResult>(sql, cancellationToken: Ct);

        public async Task<int> CountByOffsetAsync(DateTimeOffset value)
        {
            return (
                await repository.Query().Where(row => row.AtOffset == value).ToListAsync(Ct)
            ).Count;
        }

        private static StoredTextRead Read(Plain.ProbeEntity entity) =>
            new(entity.AtOffset, entity.Clock);
    }
}

/// <summary>保存された文字列の表を、QuickER 版・値オブジェクトありへ流すテストクラス</summary>
[Trait("Category", "Integration")]
[Collection(ProcessWideSettingTestCollection.Name)]
[RuntimeCell(RuntimeFeatures.ValueConversion, RuntimeTarget.AdoSqlite)]
public sealed class ValueConversionAdoSqliteStoredTextRuntimeTests
    : SqliteStoredTextRuntimeTestsBase
{
    private protected override ServiceProvider CreateProvider(string connectionString) =>
        TranslatorParityAdoSqliteRuntimeTests.BuildValueObjectProvider(connectionString);

    private protected override ISqliteStoredTextBackend CreateBackend(IServiceProvider services) =>
        new Backend(
            services.GetRequiredService<Wrapped.IProbeRepository>(),
            services.GetRequiredService<Wrapped.ISqlExecutor>()
        );

    private sealed class Backend(Wrapped.IProbeRepository repository, Wrapped.ISqlExecutor executor)
        : ISqliteStoredTextBackend
    {
        public IReadOnlySet<string> ProviderPaths { get; } =
            new HashSet<string>(StringComparer.Ordinal);

        public Task ExecuteAsync(string sql) =>
            executor.ExecuteSqlAsync(sql, cancellationToken: Ct);

        public IReadOnlyList<(
            string Path,
            Func<Task<IReadOnlyList<StoredTextRead>>> ReadAsync
        )> Paths() =>
            [
                (
                    "GetById",
                    async () =>
                        [Read((await repository.GetByIdAsync(Wrapped.ProbeIdValue.Create(1), Ct))!)]
                ),
                ("GetAll", async () => [.. (await repository.GetAllAsync(Ct)).Select(Read)]),
                ("Query", async () => [.. (await repository.Query().ToListAsync(Ct)).Select(Read)]),
                (
                    "QueryBySql",
                    async () =>
                        [
                            .. (
                                await executor.QueryBySqlAsync<Wrapped.ProbeEntity>(
                                    "SELECT * FROM \"probes\"",
                                    cancellationToken: Ct
                                )
                            ).Select(Read),
                        ]
                ),
            ];

        public Task<IReadOnlyList<TResult>> ProjectAsync<TResult>(string sql) =>
            executor.QueryProjectionBySqlAsync<TResult>(sql, cancellationToken: Ct);

        public Task<TResult?> ScalarAsync<TResult>(string sql) =>
            executor.ExecuteScalarSqlAsync<TResult>(sql, cancellationToken: Ct);

        public async Task<int> CountByOffsetAsync(DateTimeOffset value)
        {
            var wrapped = Wrapped.AtOffsetValue.Create(value);
            return (
                await repository.Query().Where(row => row.AtOffset == wrapped).ToListAsync(Ct)
            ).Count;
        }

        private static StoredTextRead Read(Wrapped.ProbeEntity entity) =>
            new(entity.AtOffset?.Value, entity.Clock?.Value);
    }
}

/// <summary>保存された文字列の表を、EF Core 版・値オブジェクトなしへ流すテストクラス</summary>
[Trait("Category", "Integration")]
[Collection(ProcessWideSettingTestCollection.Name)]
[RuntimeCell(RuntimeFeatures.ValueConversion, RuntimeTarget.EfCoreSqlite)]
public sealed class ValueConversionEfCoreSqliteStoredTextPlainRuntimeTests
    : SqliteStoredTextRuntimeTestsBase
{
    private protected override ServiceProvider CreateProvider(string connectionString) =>
        PlainEf
            .GeneratedEfCoreRepositoryServiceCollectionExtensions.AddGeneratedEfCoreRepositories(
                new ServiceCollection(),
                options =>
                    TranslatorParityEfCoreSqliteRuntimeTests.ConfigureContext(
                        options,
                        connectionString
                    )
            )
            .BuildServiceProvider();

    private protected override ISqliteStoredTextBackend CreateBackend(IServiceProvider services) =>
        new Backend(
            services.GetRequiredService<PlainEf.IProbeRepository>(),
            services.GetRequiredService<PlainEf.ISqlExecutor>()
        );

    private sealed class Backend(PlainEf.IProbeRepository repository, PlainEf.ISqlExecutor executor)
        : ISqliteStoredTextBackend
    {
        public IReadOnlySet<string> ProviderPaths { get; } =
            new HashSet<string>(StringComparer.Ordinal) { "GetById", "GetAll", "Query" };

        public Task ExecuteAsync(string sql) =>
            executor.ExecuteSqlAsync(sql, cancellationToken: Ct);

        public IReadOnlyList<(
            string Path,
            Func<Task<IReadOnlyList<StoredTextRead>>> ReadAsync
        )> Paths() =>
            [
                ("GetById", async () => [Read((await repository.GetByIdAsync(1, Ct))!)]),
                ("GetAll", async () => [.. (await repository.GetAllAsync(Ct)).Select(Read)]),
                ("Query", async () => [.. (await repository.Query().ToListAsync(Ct)).Select(Read)]),
                (
                    "QueryBySql",
                    async () =>
                        [
                            .. (
                                await executor.QueryBySqlAsync<PlainEf.ProbeEntity>(
                                    "SELECT * FROM \"probes\"",
                                    cancellationToken: Ct
                                )
                            ).Select(Read),
                        ]
                ),
            ];

        public Task<IReadOnlyList<TResult>> ProjectAsync<TResult>(string sql) =>
            executor.QueryProjectionBySqlAsync<TResult>(sql, cancellationToken: Ct);

        public Task<TResult?> ScalarAsync<TResult>(string sql) =>
            executor.ExecuteScalarSqlAsync<TResult>(sql, cancellationToken: Ct);

        public async Task<int> CountByOffsetAsync(DateTimeOffset value)
        {
            return (
                await repository.Query().Where(row => row.AtOffset == value).ToListAsync(Ct)
            ).Count;
        }

        private static StoredTextRead Read(PlainEf.ProbeEntity entity) =>
            new(entity.AtOffset, entity.Clock);
    }
}

/// <summary>保存された文字列の表を、EF Core 版・値オブジェクトありへ流すテストクラス</summary>
[Trait("Category", "Integration")]
[Collection(ProcessWideSettingTestCollection.Name)]
[RuntimeCell(RuntimeFeatures.ValueConversion, RuntimeTarget.EfCoreSqlite)]
public sealed class ValueConversionEfCoreSqliteStoredTextRuntimeTests
    : SqliteStoredTextRuntimeTestsBase
{
    private protected override ServiceProvider CreateProvider(string connectionString) =>
        WrappedEf
            .GeneratedEfCoreRepositoryServiceCollectionExtensions.AddGeneratedEfCoreRepositories(
                new ServiceCollection(),
                options =>
                    TranslatorParityEfCoreSqliteRuntimeTests.ConfigureContext(
                        options,
                        connectionString
                    )
            )
            .BuildServiceProvider();

    private protected override ISqliteStoredTextBackend CreateBackend(IServiceProvider services) =>
        new Backend(
            services.GetRequiredService<WrappedEf.IProbeRepository>(),
            services.GetRequiredService<WrappedEf.ISqlExecutor>()
        );

    private sealed class Backend(
        WrappedEf.IProbeRepository repository,
        WrappedEf.ISqlExecutor executor
    ) : ISqliteStoredTextBackend
    {
        public IReadOnlySet<string> ProviderPaths { get; } =
            new HashSet<string>(StringComparer.Ordinal) { "GetById", "GetAll", "Query" };

        public Task ExecuteAsync(string sql) =>
            executor.ExecuteSqlAsync(sql, cancellationToken: Ct);

        public IReadOnlyList<(
            string Path,
            Func<Task<IReadOnlyList<StoredTextRead>>> ReadAsync
        )> Paths() =>
            [
                (
                    "GetById",
                    async () =>
                        [
                            Read(
                                (
                                    await repository.GetByIdAsync(
                                        WrappedEf.ProbeIdValue.Create(1),
                                        Ct
                                    )
                                )!
                            ),
                        ]
                ),
                ("GetAll", async () => [.. (await repository.GetAllAsync(Ct)).Select(Read)]),
                ("Query", async () => [.. (await repository.Query().ToListAsync(Ct)).Select(Read)]),
                (
                    "QueryBySql",
                    async () =>
                        [
                            .. (
                                await executor.QueryBySqlAsync<WrappedEf.ProbeEntity>(
                                    "SELECT * FROM \"probes\"",
                                    cancellationToken: Ct
                                )
                            ).Select(Read),
                        ]
                ),
            ];

        public Task<IReadOnlyList<TResult>> ProjectAsync<TResult>(string sql) =>
            executor.QueryProjectionBySqlAsync<TResult>(sql, cancellationToken: Ct);

        public Task<TResult?> ScalarAsync<TResult>(string sql) =>
            executor.ExecuteScalarSqlAsync<TResult>(sql, cancellationToken: Ct);

        public async Task<int> CountByOffsetAsync(DateTimeOffset value)
        {
            var wrapped = WrappedEf.AtOffsetValue.Create(value);
            return (
                await repository.Query().Where(row => row.AtOffset == wrapped).ToListAsync(Ct)
            ).Count;
        }

        private static StoredTextRead Read(WrappedEf.ProbeEntity entity) =>
            new(entity.AtOffset?.Value, entity.Clock?.Value);
    }
}
