using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QuickER.Provider.Oracle;
using QuickER.Tests.GeneratedPortableFixture;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>生 SQL の表（<see cref="RawSqlBindingRows"/>）を、EF Core 版の Oracle で流す派生</summary>
[Trait("Category", "Integration")]
[Collection(OracleContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(RuntimeFeatures.RawSqlBinding, RuntimeTarget.EfCoreOracle)]
public sealed class RawSqlBindingEfCoreOracleRuntimeTests(OracleContainerFixture fixture)
    : IDisposable
{
    private readonly RawSqlBindingPortableBackend _backend = new(
        RawSqlDialect.Oracle,
        ct => CreateSchemaAsync(fixture, ct),
        services =>
            services.AddGeneratedEfCoreRepositories(options =>
                options.UseOracle(fixture.ConnectionString).IgnoreServiceProviderCacheLimit()
            )
    );

    /// <summary>表の 1 行を流す</summary>
    /// <param name="id">行の Id</param>
    [Theory(DisplayName = "[RawSql/EfCoreOracle] 生 SQL の引数と結果の表の行が成り立つ")]
    [MemberData(nameof(RawSqlBindingRows.OracleIds), MemberType = typeof(RawSqlBindingRows))]
    public Task RawSqlRow_Holds(string id) => RawSqlBindingRows.RunAsync(id, _backend);

    public void Dispose() => _backend.Dispose();

    /// <summary>スキーマを空にして、フィクスチャの図の表を作る（コンテナが使えなければ飛ばす）</summary>
    private static async Task CreateSchemaAsync(
        OracleContainerFixture fixture,
        CancellationToken ct
    )
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(ct);
        await fixture.ExecuteAsync(
            new OracleDdlGenerator().Build(PortableFixtureDefinition.Build(PortableDialect.Oracle)),
            ct
        );
    }
}
