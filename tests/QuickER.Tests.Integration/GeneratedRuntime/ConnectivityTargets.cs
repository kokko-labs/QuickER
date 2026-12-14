using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Parity = QuickER.Tests.GeneratedBackendParitySqlServerFixture;
using Portable = QuickER.Tests.GeneratedPortableFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// DB に届かない失敗の行（<see cref="DatabaseConnectivityRows"/>）の派生が共有する、生成物ごとの判定の口・操作の呼び方・接続文字列
/// </summary>
/// <remarks>
/// <para>
/// 生成物は 2 つ：SQL Server の QuickER 版と EF Core 版は <c>BackendParitySqlServerFixture</c>、PostgreSQL・MySQL・Oracle の EF Core 版は
/// 方言に依らない <c>PortableFixture</c>（実 DB の方言のテストと同じ生成物）。どちらも判定の部品は同じテンプレートから出る。
/// </para>
/// <para>
/// 接続文字列は、ドライバの接続のタイムアウトを 2 秒にし、プールしない（行ごとに新しい接続を開き、失敗した接続をプールへ残さない）。
/// 資格情報は届かない宛先へ送るだけの値。
/// </para>
/// </remarks>
internal static class ConnectivityTargets
{
    /// <summary>BackendParitySqlServerFixture の判定の口</summary>
    public static ConnectivityJudge ParityJudge { get; } =
        new(
            Parity.RemoteConnectivity.IsUnreachable,
            exception => exception is Parity.WriteOutcomeUnknownException,
            Parity.DatabaseConnectionErrors.Contains
        );

    /// <summary>PortableFixture の判定の口</summary>
    public static ConnectivityJudge PortableJudge { get; } =
        new(
            Portable.RemoteConnectivity.IsUnreachable,
            exception => exception is Portable.WriteOutcomeUnknownException,
            Portable.DatabaseConnectionErrors.Contains
        );

    /// <summary>EF Core の再試行の戦略の回数と待ち（D5 の行）</summary>
    public const int RetryCount = 1;

    /// <summary>EF Core の再試行の戦略の待ちの上限</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(100);

    /// <summary>SQL Server の接続文字列</summary>
    public static string SqlServer(string host, int port) =>
        $"Server=tcp:{host},{port};Database=probe;User Id=probe;Password=probe;Encrypt=False;Connect Timeout=2;Pooling=False;ConnectRetryCount=0";

    /// <summary>PostgreSQL の接続文字列</summary>
    public static string PostgreSql(string host, int port) =>
        $"Host={host};Port={port};Username=probe;Password=probe;Database=probe;Timeout=2;Pooling=False";

    /// <summary>MySQL（MySql.Data）の接続文字列</summary>
    public static string MySqlData(string host, int port) =>
        $"Server={host};Port={port};User Id=probe;Password=probe;Database=probe;Connection Timeout=2;Pooling=False;SslMode=Disabled";

    /// <summary>MySQL（MySqlConnector）の接続文字列</summary>
    public static string MySqlConnector(string host, int port) =>
        $"Server={host};Port={port};User Id=probe;Password=probe;Database=probe;Connection Timeout=2;Pooling=False;SslMode=None";

    /// <summary>Oracle の接続文字列</summary>
    /// <param name="descriptorTimeouts">接続記述子に書くタイムアウト（空は書かない）</param>
    /// <param name="connectionTimeout">ODP.NET の接続のタイムアウト（秒）</param>
    public static string Oracle(
        string host,
        int port,
        string descriptorTimeouts = "",
        int connectionTimeout = 2
    ) =>
        $"User Id=probe;Password=probe;Data Source=(DESCRIPTION={descriptorTimeouts}(ADDRESS=(PROTOCOL=TCP)(HOST={host})(PORT={port}))(CONNECT_DATA=(SERVICE_NAME=probe)));Connection Timeout={connectionTimeout};Pooling=False";

    /// <summary>BackendParitySqlServerFixture の顧客のリポジトリで操作を流す</summary>
    public static Task RunAsync(
        Parity.ICustomerRepository repository,
        DatabaseOperation operation,
        CancellationToken ct
    ) =>
        operation switch
        {
            DatabaseOperation.GetAll => repository.GetAllAsync(ct),
            DatabaseOperation.Insert => repository.InsertAsync(
                new Parity.CustomerEntity
                {
                    CustomerId = 1,
                    Name = "probe",
                    Code = "probe",
                },
                ct
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, null),
        };

    /// <summary>PortableFixture の顧客のリポジトリで操作を流す</summary>
    public static Task RunAsync(
        Portable.ICustomerRepository repository,
        DatabaseOperation operation,
        CancellationToken ct
    ) =>
        operation switch
        {
            DatabaseOperation.GetAll => repository.GetAllAsync(ct),
            DatabaseOperation.Insert => repository.InsertAsync(
                new Portable.CustomerEntity
                {
                    CustomerId = Portable.CustomerIdValue.Create(1),
                    Name = Portable.NameValue.Create("probe"),
                },
                ct
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, null),
        };

    /// <summary>BackendParitySqlServerFixture の EF Core 版の顧客のリポジトリを DI の経路で組んで操作を流す</summary>
    public static async Task RunParityEfCoreAsync(
        Action<DbContextOptionsBuilder> configure,
        DatabaseOperation operation,
        CancellationToken ct
    )
    {
        await using var provider = Parity
            .GeneratedEfCoreRepositoryServiceCollectionExtensions.AddGeneratedEfCoreRepositories(
                new ServiceCollection(),
                configure
            )
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        await RunAsync(
            scope.ServiceProvider.GetRequiredService<Parity.ICustomerRepository>(),
            operation,
            ct
        );
    }

    /// <summary>PortableFixture の EF Core 版の顧客のリポジトリを DI の経路で組んで操作を流す</summary>
    public static async Task RunPortableEfCoreAsync(
        Action<DbContextOptionsBuilder> configure,
        DatabaseOperation operation,
        CancellationToken ct
    )
    {
        await using var provider = Portable
            .GeneratedEfCoreRepositoryServiceCollectionExtensions.AddGeneratedEfCoreRepositories(
                new ServiceCollection(),
                configure
            )
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        await RunAsync(
            scope.ServiceProvider.GetRequiredService<Portable.ICustomerRepository>(),
            operation,
            ct
        );
    }
}
