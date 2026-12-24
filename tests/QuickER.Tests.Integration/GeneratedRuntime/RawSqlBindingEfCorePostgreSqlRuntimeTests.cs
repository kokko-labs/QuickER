using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QuickER.Provider.PostgreSql;
using QuickER.Tests.GeneratedPortableFixture;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>生 SQL の表（<see cref="RawSqlBindingRows"/>）を、EF Core 版の PostgreSQL で流す派生</summary>
[Trait("Category", "Integration")]
[Collection(PostgreSqlContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(RuntimeFeatures.RawSqlBinding, RuntimeTarget.EfCorePostgreSql)]
public sealed class RawSqlBindingEfCorePostgreSqlRuntimeTests(PostgreSqlContainerFixture fixture)
    : IDisposable
{
    private readonly RawSqlBindingPortableBackend _backend = new(
        RawSqlDialect.PostgreSql,
        ct => CreateSchemaAsync(fixture, ct),
        services =>
            services.AddGeneratedEfCoreRepositories(options =>
                options.UseNpgsql(fixture.ConnectionString).IgnoreServiceProviderCacheLimit()
            )
    );

    /// <summary>表の 1 行を流す</summary>
    /// <param name="id">行の Id</param>
    [Theory(DisplayName = "[RawSql/EfCorePostgreSql] 生 SQL の引数と結果の表の行が成り立つ")]
    [MemberData(nameof(RawSqlBindingRows.PostgreSqlIds), MemberType = typeof(RawSqlBindingRows))]
    public Task RawSqlRow_Holds(string id) => RawSqlBindingRows.RunAsync(id, _backend);

    public void Dispose() => _backend.Dispose();

    /// <summary>スキーマを空にして、フィクスチャの図の表を作る（コンテナが使えなければ飛ばす）</summary>
    private static async Task CreateSchemaAsync(
        PostgreSqlContainerFixture fixture,
        CancellationToken ct
    )
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(ct);
        await fixture.ExecuteAsync(
            new PostgreSqlDdlGenerator().Build(
                PortableFixtureDefinition.Build(PortableDialect.PostgreSql)
            ),
            ct
        );
    }
}
