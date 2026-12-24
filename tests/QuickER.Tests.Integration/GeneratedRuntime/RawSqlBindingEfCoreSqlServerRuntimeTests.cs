using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QuickER.Provider.SqlServer;
using QuickER.Tests.GeneratedFixture;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>生 SQL の表（<see cref="RawSqlBindingRows"/>）を、EF Core 版の SQL Server で流す派生</summary>
[Trait("Category", "Integration")]
[Collection(SqlServerContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(RuntimeFeatures.RawSqlBinding, RuntimeTarget.EfCoreSqlServer)]
public sealed class RawSqlBindingEfCoreSqlServerRuntimeTests(SqlServerContainerFixture fixture)
    : IDisposable
{
    private readonly RawSqlBindingSqlServerBackend _backend = new(
        RawSqlDialect.SqlServer,
        ct => CreateSchemaAsync(fixture, ct),
        services =>
            services.AddGeneratedEfCoreRepositories(options =>
                options.UseSqlServer(fixture.ConnectionString).IgnoreServiceProviderCacheLimit()
            )
    );

    /// <summary>表の 1 行を流す</summary>
    /// <param name="id">行の Id</param>
    [Theory(DisplayName = "[RawSql/EfCoreSqlServer] 生 SQL の引数と結果の表の行が成り立つ")]
    [MemberData(nameof(RawSqlBindingRows.SqlServerIds), MemberType = typeof(RawSqlBindingRows))]
    public Task RawSqlRow_Holds(string id) => RawSqlBindingRows.RunAsync(id, _backend);

    public void Dispose() => _backend.Dispose();

    /// <summary>スキーマを空にして、フィクスチャの図の表を作る（コンテナが使えなければ飛ばす）</summary>
    private static async Task CreateSchemaAsync(
        SqlServerContainerFixture fixture,
        CancellationToken ct
    )
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(ct);
        await fixture.ApplyDdlAsync(GeneratedFixtureDefinition.Build(), ct);
    }
}
