using System;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QuickER.Runtime;
using QuickER.Runtime.EntityFrameworkCore;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>手書きの型を保存する、SQL Server の Repository（QuickER 版と EF Core 版）</summary>
internal static class HandwrittenSqlServerRepositories
{
    /// <summary>断られた保存の答え</summary>
    public static string AnswerOf(Exception thrown)
    {
        for (var at = thrown; at is not null; at = at.InnerException)
        {
            switch (at)
            {
                case SqlException { Number: 547 }:
                    return "foreign-key";
                case SqlException { Number: 2601 or 2627 }:
                    return "unique";
                case SaveConflictException conflict:
                    return $"conflict-{conflict.Reason}";
                case InvalidOperationException
                    when at.Message.Contains("circular dependency", StringComparison.Ordinal):
                    return "circular";
            }
        }

        return $"{thrown.GetType().Name}: {thrown.Message.Split('\n')[0].Trim()}";
    }

    /// <summary>QuickER 版</summary>
    public sealed class Ado<TEntity>(string connectionString)
        : QuickER.Runtime.SqlServer.SqlServerRepositoryCore<TEntity, int>(
            new QuickER.Runtime.SqlServer.SqlConnectionFactory(connectionString)
        )
        where TEntity : EntityBaseCore, new();

    /// <summary>EF Core 版</summary>
    public sealed class Ef<TEntity, TContext>(string connectionString)
        : EfCoreRepositoryCore<TEntity, int, TContext>(new Contexts<TContext>(connectionString))
        where TEntity : EntityBaseCore, new()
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
