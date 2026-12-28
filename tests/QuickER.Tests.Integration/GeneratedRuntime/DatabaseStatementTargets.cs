using System;
using System.Data.Common;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Oracle.ManagedDataAccess.Client;
using QuickER.Tests.TestSupport;
using Parity = QuickER.Tests.GeneratedBackendParitySqlServerFixture;
using Portable = QuickER.Tests.GeneratedPortableFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>DB に届いた後の失敗の行の操作の宛先</summary>
/// <param name="ConnectionString">操作が使う接続文字列（中継越しかコンテナへ直接）</param>
/// <param name="CommandTimeout">EF Core の構成に渡すコマンドのタイムアウト（秒・null は渡さない）</param>
/// <param name="ResetRelay">中継の両側をリセットする（Save フックの文脈の行がフックの中で呼ぶ）</param>
/// <param name="UserConnection">利用者が開いた接続（U1。DbContext に渡す）</param>
/// <param name="Marker">行の目印（<see cref="StatementDatabase.NewMarker"/>。接続文字列に書けない Oracle が、開いた接続に付ける）</param>
/// <param name="FailCommit">COMMIT の前にテストのインターセプターが網の形の例外を投げるか（Oracle の C1）</param>
internal sealed record StatementTarget(
    string ConnectionString,
    int? CommandTimeout,
    Action ResetRelay,
    DbConnection? UserConnection,
    string Marker,
    bool FailCommit
);

/// <summary>DB に届いた後の失敗の行の操作を、生成の Repository で流す</summary>
/// <remarks>
/// <para>
/// 生成物は DB に届かない失敗の行（<see cref="ConnectivityTargets"/>）と同じ 2 つ：SQL Server の QuickER 版と EF Core 版は
/// <c>BackendParitySqlServerFixture</c>、PostgreSQL・MySQL・Oracle の EF Core 版は <c>PortableFixture</c>。
/// </para>
/// <para>
/// EF Core 版の <c>SaveAsync</c> は、何もしない Save フックを登録して明示のトランザクションの経路（COMMIT を自分で送る経路）を通す。
/// フックが無い保存は暗黙のトランザクションの SaveChanges 1 回で、送った後の失敗を COMMIT の前か後か分けられないので包む側に倒す
/// （生成のランタイムの仕様）。この表の保存の行は明示のトランザクションの中の失敗と COMMIT の失敗を見る。
/// </para>
/// </remarks>
internal static class DatabaseStatementTargets
{
    /// <summary>行の操作を 1 回流す</summary>
    /// <param name="input">行の入力</param>
    /// <param name="target">宛先</param>
    /// <param name="ct">取り消し</param>
    public static Task RunAsync(
        DatabaseStatementCase input,
        StatementTarget target,
        CancellationToken ct
    ) =>
        input.Driver switch
        {
            DatabaseDriver.SqlClientAdo => RunAdoAsync(input.Operation, target, ct),
            DatabaseDriver.SqlClientEfCore => RunParityEfCoreAsync(input.Operation, target, ct),
            DatabaseDriver.NpgsqlEfCore
            or DatabaseDriver.MySqlDataEfCore
            or DatabaseDriver.OracleEfCore => RunPortableEfCoreAsync(
                input.Driver,
                input.Operation,
                target,
                ct
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(input), input.Driver, null),
        };

    private static Parity.CustomerEntity ParityCustomer() =>
        new()
        {
            CustomerId = StatementDatabase.Key,
            Name = "probe",
            Code = "probe",
        };

    private static Portable.CustomerEntity PortableCustomer() =>
        new()
        {
            CustomerId = Portable.CustomerIdValue.Create(StatementDatabase.Key),
            Name = Portable.NameValue.Create("probe"),
        };

    /// <summary>QuickER 版 Repository（SQL Server）で流す</summary>
    private static async Task RunAdoAsync(
        DatabaseStatementOperation operation,
        StatementTarget target,
        CancellationToken ct
    )
    {
        var factory = new Parity.SqlConnectionFactory(target.ConnectionString);

        switch (operation)
        {
            case DatabaseStatementOperation.Insert:
                await new Parity.CustomerRepository(factory).InsertAsync(ParityCustomer(), ct);
                break;
            case DatabaseStatementOperation.Save:
            {
                var customer = ParityCustomer();
                customer.MarkAdded();
                await new Parity.CustomerRepository(factory).SaveAsync(customer, null, ct);
                break;
            }
            case DatabaseStatementOperation.HookExecuteSql:
            {
                var hooks = new Parity.SaveHookRegistry().Add<Parity.CustomerEntity>(
                    new ResettingExecuteSqlHook(target.ResetRelay)
                );
                var customer = ParityCustomer();
                customer.MarkAdded();
                await new Parity.CustomerRepository(factory, hooks).SaveAsync(customer, null, ct);
                break;
            }
            case DatabaseStatementOperation.HookThrow:
            {
                var hooks = new Parity.SaveHookRegistry().Add<Parity.CustomerEntity>(
                    new ResettingThrowingHook(target.ResetRelay)
                );
                var customer = ParityCustomer();
                customer.MarkAdded();
                await new Parity.CustomerRepository(factory, hooks).SaveAsync(customer, null, ct);
                break;
            }
            case DatabaseStatementOperation.HookWriteBinary:
            {
                var hooks = new Parity.SaveHookRegistry().Add<Parity.ValueProbeEntity>(
                    new ResettingWriteBinaryHook(target.ResetRelay)
                );
                var probe = new Parity.ValueProbeEntity { ProbeId = StatementDatabase.Key };
                probe.MarkAdded();
                await new Parity.ValueProbeRepository(factory, hooks).SaveAsync(probe, null, ct);
                break;
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(operation), operation, null);
        }
    }

    /// <summary>EF Core 版 Repository（SQL Server）を DI の経路で組んで流す</summary>
    private static async Task RunParityEfCoreAsync(
        DatabaseStatementOperation operation,
        StatementTarget target,
        CancellationToken ct
    )
    {
        var services =
            Parity.GeneratedEfCoreRepositoryServiceCollectionExtensions.AddGeneratedEfCoreRepositories(
                new ServiceCollection(),
                options =>
                {
                    Action<Microsoft.EntityFrameworkCore.Infrastructure.SqlServerDbContextOptionsBuilder> configure =
                        sql =>
                        {
                            if (target.CommandTimeout is { } seconds)
                            {
                                sql.CommandTimeout(seconds);
                            }
                        };
                    if (target.UserConnection is { } connection)
                    {
                        options
                            .UseSqlServer(connection, configure)
                            .IgnoreServiceProviderCacheLimit();
                    }
                    else
                    {
                        options
                            .UseSqlServer(target.ConnectionString, configure)
                            .IgnoreServiceProviderCacheLimit();
                    }
                }
            );

        if (operation == DatabaseStatementOperation.Save)
        {
            services.AddSingleton<Parity.ISaveHook<Parity.CustomerEntity>>(new NoOpParityHook());
        }

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<Parity.ICustomerRepository>();

        switch (operation)
        {
            case DatabaseStatementOperation.Insert:
                await repository.InsertAsync(ParityCustomer(), ct);
                break;
            case DatabaseStatementOperation.Save:
            {
                var customer = ParityCustomer();
                customer.MarkAdded();
                await repository.SaveAsync(customer, null, ct);
                break;
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(operation), operation, null);
        }
    }

    /// <summary>EF Core 版 Repository（PostgreSQL・MySQL・Oracle）を DI の経路で組んで流す</summary>
    private static async Task RunPortableEfCoreAsync(
        DatabaseDriver driver,
        DatabaseStatementOperation operation,
        StatementTarget target,
        CancellationToken ct
    )
    {
        var services =
            Portable.GeneratedEfCoreRepositoryServiceCollectionExtensions.AddGeneratedEfCoreRepositories(
                new ServiceCollection(),
                options =>
                {
                    var configured = driver switch
                    {
                        DatabaseDriver.NpgsqlEfCore => options
                            .UseNpgsql(
                                target.ConnectionString,
                                npgsql =>
                                {
                                    if (target.CommandTimeout is { } seconds)
                                    {
                                        npgsql.CommandTimeout(seconds);
                                    }
                                }
                            )
                            .IgnoreServiceProviderCacheLimit(),
                        DatabaseDriver.MySqlDataEfCore => options
                            .UseMySQL(
                                target.ConnectionString,
                                mysql =>
                                {
                                    if (target.CommandTimeout is { } seconds)
                                    {
                                        mysql.CommandTimeout(seconds);
                                    }
                                }
                            )
                            .IgnoreServiceProviderCacheLimit(),
                        DatabaseDriver.OracleEfCore => options
                            .UseOracle(
                                target.ConnectionString,
                                oracle =>
                                {
                                    if (target.CommandTimeout is { } seconds)
                                    {
                                        oracle.CommandTimeout(seconds);
                                    }
                                }
                            )
                            .IgnoreServiceProviderCacheLimit()
                            .AddInterceptors(new OracleMarkerInterceptor(target.Marker)),
                        _ => throw new ArgumentOutOfRangeException(nameof(driver), driver, null),
                    };

                    if (target.FailCommit)
                    {
                        configured.AddInterceptors(new CommitFailingInterceptor());
                    }
                }
            );

        if (operation == DatabaseStatementOperation.Save)
        {
            services.AddSingleton<Portable.ISaveHook<Portable.CustomerEntity>>(
                new NoOpPortableHook()
            );
        }

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<Portable.ICustomerRepository>();

        switch (operation)
        {
            case DatabaseStatementOperation.Insert:
                await repository.InsertAsync(PortableCustomer(), ct);
                break;
            case DatabaseStatementOperation.Save:
            {
                var customer = PortableCustomer();
                customer.MarkAdded();
                await repository.SaveAsync(customer, null, ct);
                break;
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(operation), operation, null);
        }
    }

    /// <summary>何もしない Save フック（EF Core 版の保存を明示のトランザクションの経路へ入れる）</summary>
    private sealed class NoOpParityHook : Parity.ISaveHook<Parity.CustomerEntity>;

    /// <summary>何もしない Save フック（PortableFixture）</summary>
    private sealed class NoOpPortableHook : Portable.ISaveHook<Portable.CustomerEntity>;

    /// <summary>After のフックの中で中継をリセットしてから、文脈の <c>ExecuteSqlAsync</c> を呼ぶフック</summary>
    private sealed class ResettingExecuteSqlHook(Action resetRelay)
        : Parity.ISaveHook<Parity.CustomerEntity>
    {
        public async Task AfterSaveAsync(
            Parity.CustomerEntity entity,
            Parity.SaveOperation operation,
            Parity.ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            resetRelay();
            await context.ExecuteSqlAsync(
                "UPDATE customers SET note = N'hook' WHERE customer_id = @Id",
                new { Id = entity.CustomerId },
                cancellationToken
            );
        }
    }

    /// <summary>H2 のフックが投げる例外の文（呼び出し側へ届いた失敗がフックの例外そのものかを見分ける）</summary>
    public const string HookFailureMessage =
        "The test hook failed after the relay reset the connection.";

    /// <summary>After のフックの中で中継をリセットしてから、文脈を使わずに網の形の例外を投げるフック</summary>
    /// <remarks>
    /// H2 の行は、Save フックが投げた例外が、切れた接続の上の巻き戻しと破棄を経ても、そのまま呼び出し側へ届くという振る舞いを
    /// 表明する。破棄の例外が元の例外を置き換える窓は SqlClient の中の競争で、この行では決定的に作れない（その守りは
    /// <c>SourceRuleTests</c> の規則 <c>template-transaction-using</c> と <c>SqlTransactionRollbackTests</c> の
    /// <c>DisposeQuietlyAsync</c> の行）。
    /// </remarks>
    private sealed class ResettingThrowingHook(Action resetRelay)
        : Parity.ISaveHook<Parity.CustomerEntity>
    {
        public Task AfterSaveAsync(
            Parity.CustomerEntity entity,
            Parity.SaveOperation operation,
            Parity.ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            resetRelay();
            throw new IOException(
                HookFailureMessage,
                new SocketException((int)SocketError.ConnectionReset)
            );
        }
    }

    /// <summary>After のフックの中で中継をリセットしてから、文脈の <c>WriteBinaryColumnAsync</c> を呼ぶフック</summary>
    private sealed class ResettingWriteBinaryHook(Action resetRelay)
        : Parity.ISaveHook<Parity.ValueProbeEntity>
    {
        public async Task AfterSaveAsync(
            Parity.ValueProbeEntity entity,
            Parity.SaveOperation operation,
            Parity.ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            resetRelay();
            await using var payload = new MemoryStream([1, 2, 3, 4]);
            await context.WriteBinaryColumnAsync(
                nameof(Parity.ValueProbeEntity.Payload),
                entity.ProbeId,
                payload,
                null,
                cancellationToken
            );
        }
    }

    /// <summary>開き終わった Oracle の接続の <c>ClientId</c> に行の目印を入れるインターセプター</summary>
    /// <remarks>観測がこの目印で絞る（<see cref="OracleStatementDatabase"/>）。目印は次の要求と一緒に届くので、往復は増えない。</remarks>
    private sealed class OracleMarkerInterceptor(string marker) : DbConnectionInterceptor
    {
        public override Task ConnectionOpenedAsync(
            DbConnection connection,
            ConnectionEndEventData eventData,
            CancellationToken cancellationToken = default
        )
        {
            ((OracleConnection)connection).ClientId = marker;
            return Task.CompletedTask;
        }
    }

    /// <summary>COMMIT の前に網の形の例外（接続のリセットの <see cref="SocketException"/> を内側に持つ <see cref="IOException"/>）を投げるインターセプター</summary>
    /// <remarks>ODP.NET の COMMIT は文の綴りで送られず中継で見分けられないので、Oracle の C1 はこの合成で起こす。</remarks>
    private sealed class CommitFailingInterceptor : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default
        ) =>
            throw new IOException(
                "The test interceptor reset the connection before the COMMIT.",
                new SocketException((int)SocketError.ConnectionReset)
            );
    }
}
