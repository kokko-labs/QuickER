using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Provider.MySql;
using QuickER.Tests.GeneratedPortableFixture;
using QuickER.Tests.Integration;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 方言可搬な生成物（EF Core 版）を実 MySQL（Testcontainers）で流す方言ランタイムテスト。
/// スキーマは <see cref="MySqlDdlGenerator"/> の DDL、接続は <c>UseMySQL</c> で構成する
/// </summary>
[Trait("Category", "Integration")]
[Collection(MySqlContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(RuntimeFeatures.DialectPortability, RuntimeTarget.EfCoreMySql)]
[RuntimeCell(RuntimeFeatures.UserTrigger, RuntimeTarget.EfCoreMySql)]
public sealed class DialectPortabilityEfCoreMySqlRuntimeTests(MySqlContainerFixture fixture)
    : GeneratedEfCoreDialectRuntimeTestsBase,
        IDisposable
{
    private ServiceProvider? _provider;

    /// <summary>AddGeneratedEfCoreRepositories → UseMySQL の DI 経路でリポジトリ群を解決する</summary>
    private ServiceProvider Provider() =>
        _provider ??= new ServiceCollection()
            .AddGeneratedEfCoreRepositories(options =>
                options.UseMySQL(fixture.ConnectionString).IgnoreServiceProviderCacheLimit()
            )
            .BuildServiceProvider();

    protected override ICustomerRepository CreateCustomerRepository() =>
        Provider().GetRequiredService<ICustomerRepository>();

    protected override IOrderRepository CreateOrderRepository() =>
        Provider().GetRequiredService<IOrderRepository>();

    protected override ISqlExecutor CreateSqlExecutor() =>
        Provider().GetRequiredService<ISqlExecutor>();

    protected override async Task ResetAndCreateSchemaAsync()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        var ddl = new MySqlDdlGenerator().Build(
            PortableFixtureDefinition.Build(PortableDialect.MySql)
        );
        await fixture.ExecuteAsync(ddl, Ct);
    }

    /// <summary>MySQL はバッククォートで識別子を引用する</summary>
    protected override string Quote(string identifier) => $"`{identifier}`";

    /// <summary>MySQL（MySqlConnector）は @ プレフィックスのプレースホルダを用いる</summary>
    protected override string Param(string name) => $"@{name}";

    /// <summary>MySQL の監査の表（AUTO_INCREMENT の連番と文字列の entry）</summary>
    protected override string UserAuditTableDdl =>
        "CREATE TABLE trigger_audit (seq int AUTO_INCREMENT PRIMARY KEY, entry varchar(100) NOT NULL)";

    /// <summary>MySQL のトリガーは 1 つの操作に 1 つ（挿入と更新は NEW、削除は OLD のキーを書く）</summary>
    protected override IEnumerable<string> UserAuditTriggerDdl(string table, string key) =>
        new[] { ("INSERT", "NEW"), ("UPDATE", "NEW"), ("DELETE", "OLD") }.Select(t =>
            $"CREATE TRIGGER user_{table}_{t.Item1} AFTER {t.Item1} ON {table} FOR EACH ROW "
            + $"INSERT INTO trigger_audit (entry) VALUES (CONCAT('{table}:{t.Item1[0]}:', {t.Item2}.{key}))"
        );

    /// <summary>MySQL の文字列の並びはバイト列（序数）で読む</summary>
    protected override string UserAuditReadSql =>
        "SELECT GROUP_CONCAT(entry ORDER BY CAST(entry AS BINARY) SEPARATOR ',') FROM trigger_audit";

    /// <summary>監査の表とトリガーは root で作る（バイナリログが有効だと、SUPER を持たない利用者のトリガーの作成を MySQL が 1419 で断る）</summary>
    protected override Task ExecuteUserTriggerDdlAsync(string statement) =>
        fixture.ExecuteAsRootAsync(statement, Ct);

    public void Dispose() => _provider?.Dispose();
}
