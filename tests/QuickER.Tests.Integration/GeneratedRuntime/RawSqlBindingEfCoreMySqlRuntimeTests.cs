using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QuickER.Provider.MySql;
using QuickER.Tests.GeneratedPortableFixture;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>生 SQL の表（<see cref="RawSqlBindingRows"/>）を、EF Core 版の MySQL で流す派生</summary>
[Trait("Category", "Integration")]
[Collection(MySqlContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(RuntimeFeatures.RawSqlBinding, RuntimeTarget.EfCoreMySql)]
public sealed class RawSqlBindingEfCoreMySqlRuntimeTests(MySqlContainerFixture fixture)
    : IDisposable
{
    private readonly RawSqlBindingPortableBackend _backend = new(
        RawSqlDialect.MySql,
        ct => CreateSchemaAsync(fixture, ct),
        services =>
            services.AddGeneratedEfCoreRepositories(options =>
                options.UseMySQL(fixture.ConnectionString).IgnoreServiceProviderCacheLimit()
            )
    );

    /// <summary>表の 1 行を流す</summary>
    /// <param name="id">行の Id</param>
    [Theory(DisplayName = "[RawSql/EfCoreMySql] 生 SQL の引数と結果の表の行が成り立つ")]
    [MemberData(nameof(RawSqlBindingRows.MySqlIds), MemberType = typeof(RawSqlBindingRows))]
    public Task RawSqlRow_Holds(string id) => RawSqlBindingRows.RunAsync(id, _backend);

    public void Dispose() => _backend.Dispose();

    /// <summary>スキーマを空にして、フィクスチャの図の表を作る（コンテナが使えなければ飛ばす）</summary>
    private static async Task CreateSchemaAsync(MySqlContainerFixture fixture, CancellationToken ct)
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(ct);
        await fixture.ExecuteAsync(
            new MySqlDdlGenerator().Build(PortableFixtureDefinition.Build(PortableDialect.MySql)),
            ct
        );
    }
}
