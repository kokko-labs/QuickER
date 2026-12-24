using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QuickER.Tests.GeneratedSqliteFixture;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>生 SQL の表（<see cref="RawSqlBindingRows"/>）を、EF Core 版の SQLite で流す派生</summary>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.RawSqlBinding, RuntimeTarget.EfCoreSqlite)]
public sealed class RawSqlBindingEfCoreSqliteRuntimeTests : IDisposable
{
    private readonly SqliteTempDatabase _db = SqliteTempDatabase.Create();
    private readonly RawSqlBindingSqliteBackend _backend;

    public RawSqlBindingEfCoreSqliteRuntimeTests() =>
        _backend = new(
            RawSqlDialect.Sqlite,
            async ct =>
            {
                await _db.ResetSchemaAsync(ct);
                await _db.ApplyDdlAsync(SqlitePortableFixtureDefinition.Build(), ct);
            },
            services =>
                services.AddGeneratedEfCoreRepositories(options =>
                    options
                        .UseSqlite(_db.ReadWriteCreateConnectionString)
                        .IgnoreServiceProviderCacheLimit()
                )
        );

    /// <summary>表の 1 行を流す</summary>
    /// <param name="id">行の Id</param>
    [Theory(DisplayName = "[RawSql/EfCoreSqlite] 生 SQL の引数と結果の表の行が成り立つ")]
    [MemberData(nameof(RawSqlBindingRows.SqliteIds), MemberType = typeof(RawSqlBindingRows))]
    public Task RawSqlRow_Holds(string id) => RawSqlBindingRows.RunAsync(id, _backend);

    public void Dispose()
    {
        _backend.Dispose();
        _db.Dispose();
    }
}
