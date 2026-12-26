using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Runtime;
using QuickER.Runtime.EntityFrameworkCore;
using QuickER.Tests.Provider;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>条件の言い換えの総当たりの EF Core 版が使う DbContext（生成の <c>QuickErDbContext</c> と同じ構成を手で書いたもの）</summary>
/// <remarks>
/// モデル・規約・インターセプターは、同じ図から生成したものと照合する（<c>ConditionRewriteGridTests.EfCoreContext_MatchesGeneratedContext</c>）。
/// </remarks>
public class RewriteContext : DbContext
{
    private const string SqlServerProviderName = "Microsoft.EntityFrameworkCore.SqlServer";
    private const string OracleProviderName = "Oracle.EntityFrameworkCore";

    /// <summary>構成を渡して作る</summary>
    /// <param name="options">構成</param>
    public RewriteContext(DbContextOptions<RewriteContext> options)
        : base(options) { }

    /// <summary>派生の型の構成を渡して作る</summary>
    /// <param name="options">構成</param>
    protected RewriteContext(DbContextOptions options)
        : base(options) { }

    /// <inheritdoc />
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);

        if (Database.ProviderName is SqlServerProviderName or OracleProviderName)
        {
            configurationBuilder.DefaultTypeMapping<decimal>().HasPrecision(38, 19);
        }
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var dialect = ConditionRewriteEfCore.DialectOf(Database.ProviderName);

        modelBuilder.Entity<RewriteEntity>(entity =>
        {
            entity.ToTable(ConditionRewriteTable.TableName);
            entity.HasKey(row => row.Id);
            IgnoreState(entity);
            entity.Property(row => row.Id).HasColumnName("id").IsRequired().ValueGeneratedNever();

            foreach (var column in ConditionRewriteTable.Columns)
            {
                if (ConditionRewriteEfCore.IsMissing(dialect, column))
                {
                    entity.Ignore(column.Name);
                    continue;
                }

                ConditionRewriteEfCore.Configure(
                    dialect,
                    column,
                    entity.Property(column.Type, column.Name).HasColumnName(column.ColumnName)
                );
            }

            entity
                .HasMany(row => row.RewriteNotes)
                .WithOne()
                .HasForeignKey(note => note.RewriteId)
                .OnDelete(DeleteBehavior.ClientNoAction);
        });

        modelBuilder.Entity<RewriteNoteEntity>(entity =>
        {
            entity.ToTable(ConditionRewriteTable.NoteTableName);
            entity.HasKey(note => note.NoteId);
            IgnoreState(entity);
            entity
                .Property(note => note.NoteId)
                .HasColumnName("note_id")
                .IsRequired()
                .ValueGeneratedNever();
            entity.Property(note => note.RewriteId).HasColumnName("rewrite_id").IsRequired();
        });

        if (Database.ProviderName == SqlServerProviderName)
        {
            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                entityType.SetAnnotation("SqlServer:UseSqlOutputClause", false);
            }
        }
    }

    private static void IgnoreState<TEntity>(
        Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<TEntity> entity
    )
        where TEntity : EntityBaseCore
    {
        entity.Ignore(row => row.RowState);
        entity.Ignore(row => row.IsAdded);
        entity.Ignore(row => row.IsUpdated);
        entity.Ignore(row => row.IsRemoved);
        entity.Ignore(row => row.HasChanges);
    }
}

/// <summary>値の並びを 1 本のパラメータで送る構成の <see cref="RewriteContext"/></summary>
/// <remarks>
/// EF Core は組み立てた SQL をモデルごとに使い回し、値の並びの送り方だけが違う構成を区別しない。型を分けないと、先に流した構成の SQL が
/// 使われ、この構成の組が実は 1 本のパラメータで送らないまま緑になる。
/// </remarks>
/// <param name="options">構成</param>
public sealed class RewriteOneParameterContext(DbContextOptions<RewriteOneParameterContext> options)
    : RewriteContext(options);

/// <summary>条件の言い換えの総当たりの EF Core 版の、方言ごとの列の構成と Repository の作り方</summary>
internal static class ConditionRewriteEfCore
{
    /// <summary>生成の登録（<c>AddGeneratedEfCoreRepositories</c>）が足すインターセプター</summary>
    public static IReadOnlyList<IInterceptor> Interceptors { get; } =
    [
        SqliteBusyTimeoutInterceptor.Instance,
        SqlServerQueryParameterInterceptor.Instance,
        SqlServerRowCountInterceptor.Instance,
        PostgreSqlQueryParameterInterceptor.Instance,
        HeldBackConnectionInterceptor.Instance,
    ];

    /// <summary>方言切替が列の型を写せず、表に無い列（方言・プロパティの名前）</summary>
    public static IReadOnlyList<(string Dialect, string Column)> MissingColumns { get; } =
    [(DialectNames.Oracle, nameof(RewriteEntity.Clock))];

    /// <summary>方言へ切り替えた図から生成すると、C# の型が手書きの表と変わる列（方言・プロパティの名前）</summary>
    public static IReadOnlyList<(string Dialect, string Column)> OtherClrTypes { get; } =
    [
        (DialectNames.Sqlite, nameof(RewriteEntity.Wide)),
        (DialectNames.PostgreSql, nameof(RewriteEntity.ByteA)),
        (DialectNames.MySql, nameof(RewriteEntity.AtOffset)),
        (DialectNames.Oracle, nameof(RewriteEntity.Uid)),
    ];

    /// <summary>切り替えた図の型のままでは、C# の型の値を読み書きできないか、シードの小数秒が落ちる列の、方言ごとの型</summary>
    /// <remarks>
    /// 利用者が手書きのエンティティで使う型。<c>ulong</c> は全部の値を持てる型にし（SQLite は図の <c>bigint</c> のまま、同じビットで持つ）、
    /// MySQL の <c>sbyte</c> はドライバーが <c>smallint</c> の列から読めないので <c>tinyint</c> にする。
    /// 日時は、方言が持てる桁まで広げる（桁を書かない <c>datetime2</c> から切り替えた型は、MySQL で秒まで、Oracle でマイクロ秒までしか持たない）。
    /// </remarks>
    public static IReadOnlyDictionary<(string Dialect, string Column), string> OwnTypes { get; } =
        new Dictionary<(string Dialect, string Column), string>
        {
            [(DialectNames.SqlServer, nameof(RewriteEntity.UlongA))] = "decimal(20,0)",
            [(DialectNames.PostgreSql, nameof(RewriteEntity.UlongA))] = "numeric(20,0)",
            [(DialectNames.MySql, nameof(RewriteEntity.UlongA))] = "bigint unsigned",
            [(DialectNames.MySql, nameof(RewriteEntity.SbyteA))] = "tinyint",
            [(DialectNames.MySql, nameof(RewriteEntity.At))] = "datetime(6)",
            [(DialectNames.MySql, nameof(RewriteEntity.LegacyAt))] = "datetime(6)",
            [(DialectNames.MySql, nameof(RewriteEntity.Clock))] = "time(6)",
            [(DialectNames.MySql, nameof(RewriteEntity.AtOffset))] = "timestamp(6)",
            [(DialectNames.Oracle, nameof(RewriteEntity.UlongA))] = "number(20,0)",
            [(DialectNames.Oracle, nameof(RewriteEntity.At))] = "timestamp(7)",
            [(DialectNames.Oracle, nameof(RewriteEntity.AtOffset))] = "timestamp(7) with time zone",
        };

    /// <summary>方言へ切り替えた図（型を写せない列は外す）</summary>
    /// <param name="dialect">方言</param>
    public static ErDiagram DiagramFor(string dialect)
    {
        var switched = DiagramDialectSwitch.Switch(
            ConditionRewriteTable.Diagram(),
            DialectTypeAxis.Get(DialectNames.SqlServer).Provider,
            DialectTypeAxis.Get(dialect).Provider
        );
        var missing = ConditionRewriteTable
            .Columns.Where(column => IsMissing(dialect, column))
            .Select(column => column.ColumnName)
            .ToHashSet();

        foreach (var entity in switched.Diagram.Entities)
        {
            entity.Columns.RemoveAll(column => missing.Contains(column.Name));

            foreach (var (own, type) in OwnTypes.Where(pair => pair.Key.Dialect == dialect))
            {
                var name = ConditionRewriteTable.Get(own.Column).ColumnName;

                foreach (var column in entity.Columns.Where(column => column.Name == name))
                {
                    column.DataType = type;
                }
            }
        }

        return switched.Diagram;
    }

    /// <summary>方言へ切り替えた図の DDL</summary>
    /// <param name="dialect">方言</param>
    public static string DdlFor(string dialect) =>
        DialectTypeAxis.Get(dialect).Provider.DdlGenerator.Build(DiagramFor(dialect));

    /// <summary>EF Core のプロバイダの名前から引いた方言</summary>
    /// <param name="providerName">プロバイダの名前</param>
    public static string DialectOf(string? providerName) =>
        providerName switch
        {
            "Microsoft.EntityFrameworkCore.SqlServer" => DialectNames.SqlServer,
            "Microsoft.EntityFrameworkCore.Sqlite" => DialectNames.Sqlite,
            "Npgsql.EntityFrameworkCore.PostgreSQL" => DialectNames.PostgreSql,
            "MySql.EntityFrameworkCore" => DialectNames.MySql,
            "Oracle.EntityFrameworkCore" => DialectNames.Oracle,
            _ => throw new ArgumentOutOfRangeException(nameof(providerName), providerName, null),
        };

    /// <summary>方言の表に無い列か</summary>
    /// <param name="dialect">方言</param>
    /// <param name="column">列</param>
    public static bool IsMissing(string dialect, RewriteColumn column) =>
        MissingColumns.Contains((dialect, column.Name));

    /// <summary>列の構成を、生成の <c>OnModelCreating</c> と同じ値で書く</summary>
    /// <param name="dialect">方言</param>
    /// <param name="column">列</param>
    /// <param name="property">構成の書き先</param>
    public static void Configure(
        string dialect,
        RewriteColumn column,
        Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder property
    )
    {
        if (!column.IsNullable)
        {
            property.IsRequired();
        }

        if (ColumnType(dialect, column.Name) is { } type)
        {
            property.HasColumnType(type);
        }

        switch (column.Name)
        {
            case nameof(RewriteEntity.Name):
                property.HasMaxLength(50);
                break;

            case nameof(RewriteEntity.Ansi):
                property.HasMaxLength(20);

                // PostgreSQL と MySQL の文字列の型は、どれも Unicode
                if (dialect is DialectNames.SqlServer or DialectNames.Sqlite or DialectNames.Oracle)
                {
                    property.IsUnicode(false);
                }

                break;

            case nameof(RewriteEntity.Code):
                property.HasMaxLength(4);
                break;

            case nameof(RewriteEntity.Price):
                property.HasPrecision(10, 2);
                break;

            case nameof(RewriteEntity.Fine):
                property.HasPrecision(18, 4);
                break;

            // money を持たない方言では decimal(19,4) の列になる
            case nameof(RewriteEntity.Cash)
                when dialect is DialectNames.MySql or DialectNames.Oracle:
                property.HasPrecision(19, 4);
                break;
        }
    }

    /// <summary>プロバイダの既定の対応で正しく書けない列だけに教える型</summary>
    private static string? ColumnType(string dialect, string column) =>
        (dialect, column) switch
        {
            (DialectNames.SqlServer or DialectNames.PostgreSql, nameof(RewriteEntity.Cash)) =>
                "money",
            (DialectNames.SqlServer, nameof(RewriteEntity.LegacyAt)) => "datetime",
            (DialectNames.SqlServer, nameof(RewriteEntity.SmallAt)) => "smalldatetime",
            (
                DialectNames.PostgreSql,
                nameof(RewriteEntity.At)
                    or nameof(RewriteEntity.LegacyAt)
                    or nameof(RewriteEntity.SmallAt)
            ) => "timestamp without time zone",
            (DialectNames.PostgreSql, nameof(RewriteEntity.Day)) => "date",
            (DialectNames.PostgreSql, nameof(RewriteEntity.Clock)) => "time",
            _ => null,
        };

    /// <summary>プロバイダを選んだ構成で、EF Core 版の Repository を作る</summary>
    /// <param name="configure">プロバイダと、テストの接続の設定</param>
    public static IRepositoryCore<RewriteEntity, int> CreateRepository(
        Action<DbContextOptionsBuilder> configure
    ) =>
        new Repository<RewriteContext>(
            new ContextFactory<RewriteContext>(
                Options<RewriteContext>(configure),
                options => new RewriteContext(options)
            )
        );

    /// <summary>値の並びを 1 本のパラメータで送る構成で、EF Core 版の Repository を作る</summary>
    /// <param name="configure">プロバイダ（値の並びの送り方を含む）と、テストの接続の設定</param>
    public static IRepositoryCore<RewriteEntity, int> CreateOneParameterRepository(
        Action<DbContextOptionsBuilder> configure
    ) =>
        new Repository<RewriteOneParameterContext>(
            new ContextFactory<RewriteOneParameterContext>(
                Options<RewriteOneParameterContext>(configure),
                options => new RewriteOneParameterContext(options)
            )
        );

    /// <summary>プロバイダを選んだ構成で、DbContext を作る</summary>
    /// <param name="configure">プロバイダと、テストの接続の設定</param>
    public static RewriteContext CreateContext(Action<DbContextOptionsBuilder> configure) =>
        new(Options<RewriteContext>(configure));

    private static DbContextOptions<TContext> Options<TContext>(
        Action<DbContextOptionsBuilder> configure
    )
        where TContext : DbContext
    {
        var builder = new DbContextOptionsBuilder<TContext>();
        configure(builder);
        builder.AddInterceptors(Interceptors);

        return builder.Options;
    }

    private sealed class ContextFactory<TContext>(
        DbContextOptions<TContext> options,
        Func<DbContextOptions<TContext>, TContext> create
    ) : IDbContextFactory<TContext>
        where TContext : DbContext
    {
        public TContext CreateDbContext() => create(options);
    }

    private sealed class Repository<TContext>(IDbContextFactory<TContext> contexts)
        : EfCoreRepositoryCore<RewriteEntity, int, TContext>(contexts)
        where TContext : DbContext;
}
