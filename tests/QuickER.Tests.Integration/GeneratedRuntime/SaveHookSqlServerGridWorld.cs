using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QuickER.Runtime;
using QuickER.Runtime.EntityFrameworkCore;
using QuickER.Runtime.InMemory;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>フックの網の世界の、SQL Server で保存する部分</summary>
/// <remarks>表は、流す側が外部キーの形ごとに作っておく（<see cref="HookSqlServerTables"/>）。</remarks>
internal sealed partial class HookWorld<TChild>
{
    private SqlConnection? _sqlServer;

    private async partial Task<DbConnection?> OpenOtherAsync(
        HookBackend backend,
        InMemoryDataStore store,
        CancellationToken cancellationToken
    )
    {
        if (backend is not (HookBackend.AdoSqlServer or HookBackend.EfCoreSqlServer))
        {
            return null;
        }

        if (_sqlServer is null)
        {
            _sqlServer = new SqlConnection(SqlServer);
            await _sqlServer.OpenAsync(cancellationToken);
        }

        return _sqlServer;
    }

    private partial IRemoteRepositoryCore<HookParent<TChild>, int> OtherRepository(
        HookBackend backend
    ) =>
        new Capturing(
            backend switch
            {
                HookBackend.AdoSqlServer => new SqlServerRepository(SqlServer, Hooks()),
                HookBackend.EfCoreSqlServer when _shape.Cascade => new EfCoreSqlServer<
                    Context<GridCascadeRule>
                >(SqlServer, Hooks()),
                HookBackend.EfCoreSqlServer => new EfCoreSqlServer<Context<GridClientRule>>(
                    SqlServer,
                    Hooks()
                ),
                _ => throw new InvalidOperationException($"知らない実装先 {backend}"),
            },
            this
        );

    private async partial ValueTask DisposeOthersAsync()
    {
        if (_sqlServer is not null)
        {
            await _sqlServer.DisposeAsync();
        }
    }

    private static partial string? OtherAnswerOf(Exception exception) =>
        exception switch
        {
            SqlException { Number: 2601 or 2627 } => "unique",
            SqlException { Number: 547 } => HookSave.ForeignKey,
            _ => null,
        };

    private sealed class SqlServerRepository(string connectionString, ISaveHookRegistry hooks)
        : QuickER.Runtime.SqlServer.SqlServerRepositoryCore<HookParent<TChild>, int>(
            new QuickER.Runtime.SqlServer.SqlConnectionFactory(connectionString),
            hooks
        );

    private sealed class EfCoreSqlServer<TContext>(string connectionString, ISaveHookRegistry hooks)
        : EfCoreRepositoryCore<HookParent<TChild>, int, TContext>(
            new Contexts<TContext>(connectionString),
            hooks
        )
        where TContext : DbContext;

    private sealed class Contexts<TContext>(string connectionString) : IDbContextFactory<TContext>
        where TContext : DbContext
    {
        private readonly DbContextOptions<TContext> _options =
            new DbContextOptionsBuilder<TContext>()
                .UseSqlServer(connectionString)
                .IgnoreServiceProviderCacheLimit()
                .Options;

        public TContext CreateDbContext() =>
            (TContext)Activator.CreateInstance(typeof(TContext), _options)!;
    }
}

/// <summary>フックの網の表を SQL Server に作る文</summary>
internal static class HookSqlServerTables
{
    /// <summary>外部キーの形に合う表を作る文</summary>
    public static string Create(HookShape shape) =>
        "CREATE TABLE parents (parent_id int NOT NULL PRIMARY KEY, code nvarchar(20) NOT NULL UNIQUE); "
        + $"CREATE TABLE children (child_id int NOT NULL PRIMARY KEY, parent_id int {(shape.Optional ? "NULL" : "NOT NULL")} "
        + $"REFERENCES parents (parent_id) ON DELETE {(shape.Cascade ? "CASCADE" : "NO ACTION")}, code nvarchar(20) NOT NULL UNIQUE)";
}
