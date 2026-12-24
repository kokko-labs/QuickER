using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Provider.Sqlite;
using QuickER.Tests.GeneratedPortableFixture;
using QuickER.Tests.Integration;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 方言可搬な生成物（EF Core 版）を実 SQLite（一時ファイル DB・インプロセス）で流す方言ランタイムテスト。
/// スキーマは <see cref="SqliteDdlGenerator"/> の DDL、接続は <c>UseSqlite</c> で構成する
/// </summary>
/// <remarks>
/// <para>
/// 他方言（MySQL / PostgreSQL / Oracle）の派生と同じく <see cref="GeneratedEfCoreDialectRuntimeTestsBase"/> を
/// 再利用する。相違点は Docker / Testcontainers を使わず一時ファイル DB を使うこと（CI でも常時実行）。
/// 図の型表記は <see cref="PortableDialect.SqlServer"/>（int / varchar(50) / decimal(10,2)）を用いる。
/// SQLite の型カタログは SQL Server 表記を verbatim に受け付け、EF Core の <c>UseSqlite</c> も
/// これらの宣言型で正しく動作する。
/// </para>
/// <para>
/// EF Core の SQLite プロバイダは <c>decimal</c> を TEXT として格納し、サーバー側の <c>ORDER BY</c> /
/// 比較 / 集計を直接はサポートしないが（"SQLite does not support expressions of type 'decimal'"）、
/// 基底シナリオの decimal 比較・SUM は少量データではクライアント評価で成立する。実運用と同じ DI 経路で
/// 全シナリオが緑であることを確認する。
/// </para>
/// </remarks>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.DialectPortability, RuntimeTarget.EfCoreSqlite)]
public sealed class DialectPortabilityEfCoreSqliteRuntimeTests
    : GeneratedEfCoreDialectRuntimeTestsBase,
        IDisposable
{
    private readonly SqliteTempDatabase _db = SqliteTempDatabase.Create();
    private ServiceProvider? _provider;

    /// <summary>書き込み可能な接続文字列（EF Core はこの実ファイルへ読み書きする）</summary>
    private string ConnectionString => _db.ReadWriteCreateConnectionString;

    /// <summary>AddGeneratedEfCoreRepositories → UseSqlite の DI 経路でリポジトリ群を解決する</summary>
    private ServiceProvider Provider() =>
        _provider ??= new ServiceCollection()
            .AddGeneratedEfCoreRepositories(options =>
                options.UseSqlite(ConnectionString).IgnoreServiceProviderCacheLimit()
            )
            .BuildServiceProvider();

    protected override ICustomerRepository CreateCustomerRepository() =>
        Provider().GetRequiredService<ICustomerRepository>();

    protected override IOrderRepository CreateOrderRepository() =>
        Provider().GetRequiredService<IOrderRepository>();

    protected override ISqlExecutor CreateSqlExecutor() =>
        Provider().GetRequiredService<ISqlExecutor>();

    /// <summary>スキーマを初期化し、SQLite の DdlGenerator が生成した DDL でテーブルを作成する</summary>
    /// <remarks>
    /// 一時ファイル DB のため、既存テーブルを全 DROP してから作り直す。EF Core Migrations は使わない
    /// （EF Core は既存スキーマ接続専用という設計）。
    /// </remarks>
    protected override async Task ResetAndCreateSchemaAsync()
    {
        await _db.ResetSchemaAsync(Ct);
        await _db.ApplyDdlAsync(PortableFixtureDefinition.Build(PortableDialect.SqlServer), Ct);
    }

    /// <summary>SQLite は二重引用符で識別子を引用する</summary>
    protected override string Quote(string identifier) => $"\"{identifier}\"";

    /// <summary>SQLite（Microsoft.Data.Sqlite）は @ プレフィックスのプレースホルダを用いる</summary>
    protected override string Param(string name) => $"@{name}";

    /// <summary>SQLite の監査の表（AUTOINCREMENT の連番と文字列の entry）</summary>
    protected override string UserAuditTableDdl =>
        "CREATE TABLE trigger_audit (seq INTEGER PRIMARY KEY AUTOINCREMENT, entry TEXT NOT NULL)";

    /// <summary>SQLite のトリガーは 1 つの操作に 1 つ（挿入と更新は NEW、削除は OLD のキーを書く）</summary>
    protected override IEnumerable<string> UserAuditTriggerDdl(string table, string key) =>
        new[] { ("INSERT", "NEW"), ("UPDATE", "NEW"), ("DELETE", "OLD") }.Select(t =>
            $"CREATE TRIGGER user_{table}_{t.Item1} AFTER {t.Item1} ON {table} BEGIN "
            + $"INSERT INTO trigger_audit (entry) VALUES ('{table}:{t.Item1[0]}:' || {t.Item2}.{key}); END;"
        );

    /// <summary>SQLite の文字列の並びは序数（BINARY の照合順序）</summary>
    protected override string UserAuditReadSql =>
        "SELECT group_concat(entry, ',') FROM (SELECT entry FROM trigger_audit ORDER BY entry)";

    public void Dispose()
    {
        _provider?.Dispose();
        _db.Dispose();
    }
}
