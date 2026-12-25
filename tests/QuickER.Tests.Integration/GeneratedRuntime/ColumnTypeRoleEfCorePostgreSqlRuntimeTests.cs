using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Provider.PostgreSql;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>列の型 × 列の役割の組の、EF Core 版の Repository と実 PostgreSQL での振る舞いを検証するテストクラス</summary>
/// <remarks>普段の組だけを流す（値オブジェクト・除外なしの構成の夜間の組は、QuickER 版 SQLite とインメモリが流す）。</remarks>
[Trait("Category", "Integration")]
[Collection(PostgreSqlContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(RuntimeFeatures.ColumnTypeRole, RuntimeTarget.EfCorePostgreSql)]
public sealed class ColumnTypeRoleEfCorePostgreSqlRuntimeTests(PostgreSqlContainerFixture fixture)
    : ColumnTypeRoleRuntimeTestsBase
{
    /// <summary>普段の組</summary>
    public static TheoryData<string> RegularIds() =>
        ColumnTypeRoleCells.RegularIds(RuntimeTarget.EfCorePostgreSql);

    private protected override RuntimeTarget Target => RuntimeTarget.EfCorePostgreSql;

    private protected override ColumnTypeRoleStoreTraits Traits { get; } =
        new(
            EvaluatesColumns: true,
            AssignsKeys: true,
            AssignsRowVersions: false,
            ExcludesUnbounded: false
        );

    [Theory(
        DisplayName = "[ColumnTypeRole/EF Core PostgreSQL] 型と役割の組は、保存・取得・事前チェック・複製・転送・EditModel が期待どおり"
    )]
    [MemberData(nameof(RegularIds))]
    public async Task Cell_BehavesAsItsRole(string id)
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        await RunAsync(id);
    }

    private protected override async Task<IServiceCollection> OpenAsync(
        ColumnRoleCell cell,
        Assembly assembly
    )
    {
        var token = TestContext.Current.CancellationToken;
        await fixture.ResetSchemaAsync(token);
        await fixture.ExecuteAsync(
            ColumnTypeRoleSchema.ForPostgreSql(new PostgreSqlDdlGenerator(), cell),
            token
        );
        Action<DbContextOptionsBuilder> configure = options =>
            options.UseNpgsql(fixture.ConnectionString).IgnoreServiceProviderCacheLimit();

        return ProbeKit.Services(assembly, "AddGeneratedEfCoreRepositories", configure);
    }
}
