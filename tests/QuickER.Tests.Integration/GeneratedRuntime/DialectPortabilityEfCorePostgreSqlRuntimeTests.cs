using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Provider.PostgreSql;
using QuickER.Tests.GeneratedPortableFixture;
using QuickER.Tests.Integration;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 方言可搬な生成物（EF Core 版）を実 PostgreSQL（Testcontainers）で流す方言ランタイムテスト。
/// スキーマは <see cref="PostgreSqlDdlGenerator"/> の DDL、接続は <c>UseNpgsql</c> で構成する
/// </summary>
[Trait("Category", "Integration")]
[Collection(PostgreSqlContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(RuntimeFeatures.DialectPortability, RuntimeTarget.EfCorePostgreSql)]
[RuntimeCell(RuntimeFeatures.UserTrigger, RuntimeTarget.EfCorePostgreSql)]
public sealed class DialectPortabilityEfCorePostgreSqlRuntimeTests(
    PostgreSqlContainerFixture fixture
) : GeneratedEfCoreDialectRuntimeTestsBase, IDisposable
{
    private ServiceProvider? _provider;

    /// <summary>AddGeneratedEfCoreRepositories → UseNpgsql の DI 経路でリポジトリ群を解決する</summary>
    private ServiceProvider Provider() =>
        _provider ??= new ServiceCollection()
            .AddGeneratedEfCoreRepositories(options =>
                options.UseNpgsql(fixture.ConnectionString).IgnoreServiceProviderCacheLimit()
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
        var ddl = new PostgreSqlDdlGenerator().Build(
            PortableFixtureDefinition.Build(PortableDialect.PostgreSql)
        );
        await fixture.ExecuteAsync(ddl, Ct);
    }

    /// <summary>PostgreSQL は二重引用符で識別子を引用する</summary>
    protected override string Quote(string identifier) => $"\"{identifier}\"";

    /// <summary>PostgreSQL（Npgsql）は @ プレフィックスのプレースホルダを用いる</summary>
    protected override string Param(string name) => $"@{name}";

    /// <summary>PostgreSQL の監査の表（serial の連番と文字列の entry）</summary>
    protected override string UserAuditTableDdl =>
        "CREATE TABLE trigger_audit (seq serial PRIMARY KEY, entry text NOT NULL)";

    /// <summary>PostgreSQL のトリガーは関数を呼ぶ（TG_OP の頭文字と、削除は OLD・ほかは NEW のキーを書く）</summary>
    protected override IEnumerable<string> UserAuditTriggerDdl(string table, string key) =>
        [
            $"CREATE FUNCTION user_{table}_audit() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN "
                + $"INSERT INTO trigger_audit (entry) VALUES ('{table}:' || left(TG_OP, 1) || ':' || "
                + $"CASE WHEN TG_OP = 'DELETE' THEN OLD.{key} ELSE NEW.{key} END); RETURN NULL; END $$",
            $"CREATE TRIGGER user_{table}_audit AFTER INSERT OR UPDATE OR DELETE ON {table} "
                + $"FOR EACH ROW EXECUTE FUNCTION user_{table}_audit()",
        ];

    /// <summary>PostgreSQL の文字列の並びは照合順序 C（序数）で読む</summary>
    protected override string UserAuditReadSql =>
        "SELECT string_agg(entry, ',' ORDER BY entry COLLATE \"C\") FROM trigger_audit";

    public void Dispose() => _provider?.Dispose();
}
