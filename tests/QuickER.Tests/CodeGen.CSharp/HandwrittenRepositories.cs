using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using QuickER.Runtime;
using QuickER.Runtime.EntityFrameworkCore;
using QuickER.Runtime.InMemory;
using QuickER.Runtime.Sqlite;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>EF Core の外部キーの設定（生成器と同じく、CASCADE のほかは ClientNoAction）</summary>
internal interface IGridDeleteRule
{
    static abstract DeleteBehavior Behavior { get; }
}

/// <summary>CASCADE の外部キーの設定</summary>
internal sealed class GridCascadeRule : IGridDeleteRule
{
    public static DeleteBehavior Behavior => DeleteBehavior.Cascade;
}

/// <summary>CASCADE のほかの外部キーの設定</summary>
internal sealed class GridClientRule : IGridDeleteRule
{
    public static DeleteBehavior Behavior => DeleteBehavior.ClientNoAction;
}

/// <summary>手書きの型の 3 つの実装先</summary>
internal static class HandwrittenRepositories
{
    public sealed class Ado<TEntity>(ISqlConnectionFactory factory, ISaveHookRegistry? hooks = null)
        : SqliteRepositoryCore<TEntity, int>(factory, hooks)
        where TEntity : EntityBaseCore, new();

    public sealed class Memory<TEntity>(InMemoryDataStore store, ISaveHookRegistry? hooks = null)
        : InMemoryRepositoryCore<TEntity, int>(store, hooks)
        where TEntity : EntityBaseCore, new()
    {
        /// <summary>除外した無制限バイナリ列を読む（行が無いか NULL なら偽）</summary>
        public Task<bool> ReadBinaryAsync(
            string propertyName,
            int id,
            Stream destination,
            CancellationToken cancellationToken
        ) => ReadUnboundedBinaryColumnAsync(propertyName, id, destination, cancellationToken);
    }

    public sealed class Ef<TEntity, TContext>(
        string connectionString,
        ISaveHookRegistry? hooks = null
    )
        : EfCoreRepositoryCore<TEntity, int, TContext>(
            new Contexts<TContext>(connectionString),
            hooks
        )
        where TEntity : EntityBaseCore, new()
        where TContext : DbContext;

    private sealed class Contexts<TContext>(string connectionString) : IDbContextFactory<TContext>
        where TContext : DbContext
    {
        private readonly DbContextOptions<TContext> _options =
            new DbContextOptionsBuilder<TContext>()
                .UseSqlite(connectionString)
                .IgnoreServiceProviderCacheLimit()
                .Options;

        public TContext CreateDbContext() =>
            (TContext)Activator.CreateInstance(typeof(TContext), _options)!;
    }

    /// <summary>行の操作のメンバーを列から外す（生成したモデルと同じ）</summary>
    public static EntityTypeBuilder<TEntity> Plain<TEntity>(EntityTypeBuilder<TEntity> entity)
        where TEntity : EntityBaseCore
    {
        entity.Ignore(row => row.RowState);
        entity.Ignore(row => row.IsAdded);
        entity.Ignore(row => row.IsUpdated);
        entity.Ignore(row => row.IsRemoved);
        entity.Ignore(row => row.HasChanges);
        return entity;
    }
}
