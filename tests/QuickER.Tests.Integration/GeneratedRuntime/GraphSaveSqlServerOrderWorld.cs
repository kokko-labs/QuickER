using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Linq.Expressions;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedConcurrencyFixture;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>書く順が答えを決めるグラフの形（注文の下に明細と出荷があり、出荷が明細を参照する）</summary>
public enum SaveOrderShape
{
    /// <summary>新しい出荷が、同じ保存の新しい明細を参照する</summary>
    NewShipmentOfNewLine,

    /// <summary>注文ごと消す出荷が、一緒に消す明細を参照している</summary>
    RemovedShipmentOfRemovedLine,

    /// <summary>消す出荷の名前を取る出荷が、消す明細から離れる</summary>
    TakerLeavesRemovedLine,

    /// <summary>出荷が、消す明細の名前を取る新しい明細を参照する</summary>
    ShipmentOfLineTakingRemovedName,

    /// <summary>新しい出荷が、消す明細と一緒に DB が消す変更なしの出荷の名前を取る（CASCADE だけ）</summary>
    TakesNameOfCascadedShipment,

    /// <summary>グラフ保存の対象から外したリレーションで明細を参照する出荷ごと、注文を一括の連鎖で消す</summary>
    BulkDeleteWithUnsavedLink,

    /// <summary>注文ごと消す出荷が、保存先では一緒に消す明細を参照し、手元では参照を外してある</summary>
    RemovedShipmentWithClearedLink,

    /// <summary>更新する出荷が、後ろの出荷が同じ保存で手放す名前を、大文字小文字だけ違う綴りで取る</summary>
    TakesFreedNameInOtherCase,

    /// <summary>更新する出荷が、後ろの出荷が同じ保存で手放す名前を、末尾の空白だけ違う綴りで取る</summary>
    TakesFreedNameWithTrailingSpace,

    /// <summary>名前の列が固定長（DB が空白で埋める）で、更新する出荷が、後ろの出荷が同じ保存で手放す名前を取る</summary>
    TakesFreedPaddedName,

    /// <summary>新しい出荷が、更新する明細の手放す名前を取る新しい明細を参照する</summary>
    NewShipmentOfLineTakingFreedName,
}

/// <summary>書く順の 1 組</summary>
/// <param name="Shape">グラフの形</param>
/// <param name="LinesFirst">明細のコレクションを、出荷より先に宣言した注文か</param>
/// <param name="Cascade">出荷から明細への外部キーが ON DELETE CASCADE か（偽は NO ACTION）</param>
public sealed record SaveOrderCase(SaveOrderShape Shape, bool LinesFirst, bool Cascade)
{
    /// <summary>ケースの名前</summary>
    public string Id =>
        $"{Shape}-{(LinesFirst ? "LinesFirst" : "ShipmentsFirst")}-{(Cascade ? "Cascade" : "NoAction")}";

    /// <summary>出荷の名前の列が固定長か</summary>
    public bool PadsNames => Shape == SaveOrderShape.TakesFreedPaddedName;

    /// <summary>流す組</summary>
    public static IReadOnlyList<SaveOrderCase> All { get; } =
    [
        .. from cascade in new[] { false, true }
        from shape in Enum.GetValues<SaveOrderShape>()
        from linesFirst in new[] { true, false }
        // NO ACTION では、変更なしの出荷が明細の削除を止めるのが正しい
        where cascade || shape != SaveOrderShape.TakesNameOfCascadedShipment
        select new SaveOrderCase(shape, linesFirst, cascade),
    ];
}

/// <summary>2 つの子の表を持つ注文</summary>
internal interface ISaveOrderRoot<TLine>
    where TLine : SaveOrderLineRow
{
    int RowId { get; set; }

    List<TLine> Lines { get; set; }

    List<SaveOrderShipment<TLine>> Shipments { get; set; }
}

/// <summary>明細のコレクションを先に持つ注文</summary>
[Table("orders")]
internal sealed class SaveOrderLinesFirst<TLine> : EntityBaseCore, ISaveOrderRoot<TLine>
    where TLine : SaveOrderLineRow
{
    [Key]
    [Column("row_id")]
    public int RowId { get; set; }

    [NavigationReference("orders", "row_id", "lines", "above_id", true, true, false)]
    public List<TLine> Lines { get; set; } = [];

    [NavigationReference("orders", "row_id", "shipments", "above_id", true, true, false)]
    public List<SaveOrderShipment<TLine>> Shipments { get; set; } = [];
}

/// <summary>出荷のコレクションを先に持つ注文</summary>
[Table("orders")]
internal sealed class SaveOrderShipmentsFirst<TLine> : EntityBaseCore, ISaveOrderRoot<TLine>
    where TLine : SaveOrderLineRow
{
    [Key]
    [Column("row_id")]
    public int RowId { get; set; }

    [NavigationReference("orders", "row_id", "shipments", "above_id", true, true, false)]
    public List<SaveOrderShipment<TLine>> Shipments { get; set; } = [];

    [NavigationReference("orders", "row_id", "lines", "above_id", true, true, false)]
    public List<TLine> Lines { get; set; } = [];
}

/// <summary>明細の列</summary>
internal abstract class SaveOrderLineRow : EntityBaseCore
{
    [Key]
    [Column("row_id")]
    public int RowId { get; set; }

    [Column("name")]
    public string Name { get; set; } = "";

    [Column("above_id")]
    public int AboveId { get; set; }
}

/// <summary>明細</summary>
[Table("lines")]
[UniqueConstraint("Name", Name = "UQ_lines_name")]
internal sealed class SaveOrderLine : SaveOrderLineRow
{
    [NavigationReference("lines", "row_id", "shipments", "link_id", true, true, false)]
    public List<SaveOrderShipment<SaveOrderLine>> Shipments { get; set; } = [];
}

/// <summary>出荷へのリレーションを、グラフ保存の対象から外した明細</summary>
[Table("lines")]
[UniqueConstraint("Name", Name = "UQ_lines_name")]
internal sealed class SaveOrderUnsavedLinkLine : SaveOrderLineRow
{
    [NavigationReference("lines", "row_id", "shipments", "link_id", true, false, false)]
    public List<SaveOrderShipment<SaveOrderUnsavedLinkLine>> Shipments { get; set; } = [];
}

/// <summary>明細を参照する出荷</summary>
[Table("shipments")]
[UniqueConstraint("Name", Name = "UQ_shipments_name")]
internal sealed class SaveOrderShipment<TLine> : EntityBaseCore
    where TLine : SaveOrderLineRow
{
    [Key]
    [Column("row_id")]
    public int RowId { get; set; }

    [Column("name")]
    public string Name { get; set; } = "";

    [Column("above_id")]
    public int AboveId { get; set; }

    [Column("link_id")]
    public int? LinkId { get; set; }

    [NavigationReference("lines", "row_id", "shipments", "link_id", false, false, true)]
    public TLine? Line { get; set; }
}

/// <summary>書く順の組を、手書きの型の Repository で SQL Server へ流す</summary>
/// <remarks>表の一意制約は、生成したエンティティと同じく型にも宣言する（宣言が無いと、保存は名前の受け渡しを知らずに順を決める）。</remarks>
internal static class SaveOrderWorld
{
    /// <summary>外部キーの規則ごとに表を作り直す</summary>
    public static async Task CreateTablesAsync(
        SqlServerContainerFixture fixture,
        bool cascade,
        bool padsNames,
        CancellationToken cancellationToken
    )
    {
        await fixture.ResetSchemaAsync(cancellationToken);
        await fixture.ExecuteAsync(
            "CREATE TABLE orders (row_id int NOT NULL PRIMARY KEY); "
                + "CREATE TABLE lines (row_id int NOT NULL PRIMARY KEY, name nvarchar(20) NOT NULL UNIQUE, above_id int NOT NULL REFERENCES orders (row_id)); "
                + $"CREATE TABLE shipments (row_id int NOT NULL PRIMARY KEY, name {(padsNames ? "nchar(4)" : "nvarchar(20)")} NOT NULL UNIQUE, above_id int NOT NULL REFERENCES orders (row_id), "
                + $"link_id int NULL REFERENCES lines (row_id) ON DELETE {(cascade ? "CASCADE" : "NO ACTION")})",
            cancellationToken
        );
    }

    /// <summary>行を入れ直して 1 組を流し、答えと残った行を書く</summary>
    public static Task<string> RunAsync(
        SqlServerContainerFixture fixture,
        TriggerGridBackend backend,
        SaveOrderCase orderCase,
        CancellationToken cancellationToken
    ) =>
        (orderCase.Shape == SaveOrderShape.BulkDeleteWithUnsavedLink, orderCase.LinesFirst) switch
        {
            (true, true) => new Session<
                SaveOrderLinesFirst<SaveOrderUnsavedLinkLine>,
                SaveOrderUnsavedLinkLine
            >(fixture, orderCase, cancellationToken).RunAsync(backend),
            (true, false) => new Session<
                SaveOrderShipmentsFirst<SaveOrderUnsavedLinkLine>,
                SaveOrderUnsavedLinkLine
            >(fixture, orderCase, cancellationToken).RunAsync(backend),
            (false, true) => new Session<SaveOrderLinesFirst<SaveOrderLine>, SaveOrderLine>(
                fixture,
                orderCase,
                cancellationToken
            ).RunAsync(backend),
            (false, false) => new Session<SaveOrderShipmentsFirst<SaveOrderLine>, SaveOrderLine>(
                fixture,
                orderCase,
                cancellationToken
            ).RunAsync(backend),
        };

    /// <summary>断られずに書き終えた組の答え（件数と残る行。手で書いた期待）</summary>
    public static string Expected(SaveOrderCase orderCase) =>
        orderCase.Shape switch
        {
            SaveOrderShape.NewShipmentOfNewLine => "3 [l21@2=a o2 s22@2:21=a]",
            SaveOrderShape.RemovedShipmentOfRemovedLine => "3 []",
            SaveOrderShape.TakerLeavesRemovedLine => "3 [o1 s13@1:=a]",
            SaveOrderShape.ShipmentOfLineTakingRemovedName => "3 [l14@1=a o1 s12@1:14=a]",
            SaveOrderShape.TakesNameOfCascadedShipment => "3 [o1 s13@1:=a]",
            SaveOrderShape.BulkDeleteWithUnsavedLink => "3 []",
            SaveOrderShape.RemovedShipmentWithClearedLink => "3 []",
            SaveOrderShape.TakesFreedNameInOtherCase => "2 [o1 s12@1:=B s13@1:=c]",
            SaveOrderShape.TakesFreedNameWithTrailingSpace => "2 [o1 s12@1:=b  s13@1:=c]",
            SaveOrderShape.NewShipmentOfLineTakingFreedName => "3 [l11@1=c l14@1=a o1 s12@1:14=a]",
            SaveOrderShape.TakesFreedPaddedName => "2 [o1 s12@1:=b    s13@1:=c   ]",
            _ => throw new ArgumentOutOfRangeException(nameof(orderCase)),
        };

    /// <summary>1 組を流す間の、親と明細の型を決めた手</summary>
    private sealed class Session<TOrder, TLine>(
        SqlServerContainerFixture fixture,
        SaveOrderCase orderCase,
        CancellationToken cancellationToken
    )
        where TOrder : EntityBaseCore, ISaveOrderRoot<TLine>, new()
        where TLine : SaveOrderLineRow, new()
    {
        private const string Route = "SaveOrder";

        /// <summary>注文 1 の条件（翻訳器はインターフェースのプロパティを列へ引けないので、注文の型のプロパティで組む）</summary>
        private static Expression<Func<TOrder, bool>> FirstOrder
        {
            get
            {
                var order = Expression.Parameter(typeof(TOrder), "order");
                return Expression.Lambda<Func<TOrder, bool>>(
                    Expression.Equal(
                        Expression.Property(order, nameof(ISaveOrderRoot<TLine>.RowId)),
                        Expression.Constant(1)
                    ),
                    order
                );
            }
        }

        public async Task<string> RunAsync(TriggerGridBackend backend)
        {
            await fixture.ExecuteAsync(
                "DELETE FROM shipments; DELETE FROM lines; DELETE FROM orders; " + SeedSql(),
                cancellationToken
            );

            switch (backend)
            {
                case TriggerGridBackend.Ado:
                    return await ObserveAsync(Ado());
                case TriggerGridBackend.EfCore:
                    return await ObserveAsync(EfCore());
                case TriggerGridBackend.RemoteAdo:
                    return await ObserveRemoteAsync(Ado());
                default:
                    return await ObserveRemoteAsync(EfCore());
            }
        }

        private Ado<TOrder> Ado() => new(new SqlConnectionFactory(fixture.ConnectionString));

        private IRepositoryCore<TOrder, int> EfCore() =>
            orderCase.Cascade
                ? new Ef<TOrder, Context<TOrder, TLine, CascadeRule>>(fixture.ConnectionString)
                : new Ef<TOrder, Context<TOrder, TLine, ClientRule>>(fixture.ConnectionString);

        private async Task<string> ObserveRemoteAsync(IRepositoryCore<TOrder, int> inner)
        {
            await using var server = await InProcessRemoteServer.StartAsync(
                services => services.AddSingleton(inner),
                app =>
                    RemoteServerEngine.MapCrud<TOrder, int, IRepositoryCore<TOrder, int>>(
                        app.MapGroup(RemotePaths.DefaultPrefix),
                        Route
                    ),
                cancellationToken
            );
            using var client = new HttpClient
            {
                BaseAddress = new Uri(server.BaseAddress(RemotePaths.DefaultPrefix) + "/"),
            };
            return await ObserveAsync(new Remote<TOrder>(client, Route));
        }

        private async Task<string> ObserveAsync(IRemoteRepositoryCore<TOrder, int> repository)
        {
            string answer;

            try
            {
                answer =
                    orderCase.Shape == SaveOrderShape.BulkDeleteWithUnsavedLink
                        ? $"{await ((IRepositoryCore<TOrder, int>)repository).Query().Where(FirstOrder).ExecuteDeleteAsync(cascadeDelete: true, cancellationToken)}"
                        : $"{(await repository.SaveAsync(Graph(), cancellationToken: cancellationToken)).Count}";
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                answer = AnswerOf(ex);
            }

            return $"{answer} [{await StoredAsync()}]";
        }

        private static string AnswerOf(Exception exception)
        {
            for (var at = exception; at is not null; at = at.InnerException)
            {
                switch (at)
                {
                    case SqlException { Number: 547 }:
                        return "foreign-key";
                    case SqlException { Number: 2601 or 2627 }:
                        return "unique";
                    case SaveConflictException conflict:
                        return $"conflict-{conflict.Reason}";
                    case RemoteRepositoryException remote:
                        return $"remote-{(int?)remote.StatusCode}";
                    case InvalidOperationException
                        when at.Message.Contains("circular dependency", StringComparison.Ordinal):
                        return "circular";
                }
            }

            return $"{exception.GetType().Name}: {exception.Message.Split('\n')[0].Trim()}";
        }

        private async Task<string> StoredAsync()
        {
            await using var connection = await fixture.OpenConnectionAsync(cancellationToken);
            await using var command = new SqlCommand(
                "SELECT STRING_AGG(x, N' ') WITHIN GROUP (ORDER BY x) FROM ("
                    + "SELECT CONCAT(N'o', row_id) AS x FROM orders "
                    + "UNION ALL SELECT CONCAT(N'l', row_id, N'@', above_id, N'=', name) FROM lines "
                    + "UNION ALL SELECT CONCAT(N's', row_id, N'@', above_id, N':', link_id, N'=', name) FROM shipments) d",
                connection
            );
            return await command.ExecuteScalarAsync(cancellationToken) as string ?? "";
        }

        private string SeedSql() =>
            orderCase.Shape switch
            {
                SaveOrderShape.NewShipmentOfNewLine => "",
                SaveOrderShape.NewShipmentOfLineTakingFreedName => Order1
                    + "INSERT INTO lines VALUES (11, N'a', 1)",
                SaveOrderShape.TakerLeavesRemovedLine => Order1
                    + "INSERT INTO lines VALUES (11, N'a', 1); "
                    + "INSERT INTO shipments VALUES (12, N'a', 1, NULL), (13, N'b', 1, 11)",
                SaveOrderShape.TakesFreedNameInOtherCase
                or SaveOrderShape.TakesFreedNameWithTrailingSpace
                or SaveOrderShape.TakesFreedPaddedName => Order1
                    + "INSERT INTO shipments VALUES (12, N'a', 1, NULL), (13, N'b', 1, NULL)",
                SaveOrderShape.ShipmentOfLineTakingRemovedName => Order1
                    + "INSERT INTO lines VALUES (11, N'a', 1); "
                    + "INSERT INTO shipments VALUES (12, N'a', 1, NULL)",
                _ => Order1
                    + "INSERT INTO lines VALUES (11, N'a', 1); "
                    + "INSERT INTO shipments VALUES (12, N'a', 1, 11)",
            };

        private const string Order1 = "INSERT INTO orders VALUES (1); ";

        private TOrder Graph() =>
            orderCase.Shape switch
            {
                SaveOrderShape.NewShipmentOfNewLine => Order(
                    2,
                    RowState.Added,
                    [Line(21, 2, "a", RowState.Added)],
                    [Shipment(22, 2, "a", 21, RowState.Added)]
                ),
                SaveOrderShape.RemovedShipmentOfRemovedLine => Order(
                    1,
                    RowState.Removed,
                    [Line(11, 1, "a", RowState.Removed)],
                    [Shipment(12, 1, "a", 11, RowState.Removed)]
                ),
                SaveOrderShape.TakerLeavesRemovedLine => Order(
                    1,
                    RowState.Unchanged,
                    [Line(11, 1, "a", RowState.Removed)],
                    [
                        Shipment(12, 1, "a", null, RowState.Removed),
                        Shipment(13, 1, "a", null, RowState.Updated),
                    ]
                ),
                SaveOrderShape.ShipmentOfLineTakingRemovedName => Order(
                    1,
                    RowState.Unchanged,
                    [Line(11, 1, "a", RowState.Removed), Line(14, 1, "a", RowState.Added)],
                    [Shipment(12, 1, "a", 14, RowState.Updated)]
                ),
                SaveOrderShape.TakesNameOfCascadedShipment => Order(
                    1,
                    RowState.Unchanged,
                    [Line(11, 1, "a", RowState.Removed)],
                    [
                        Shipment(12, 1, "a", 11, RowState.Unchanged),
                        Shipment(13, 1, "a", null, RowState.Added),
                    ]
                ),
                SaveOrderShape.RemovedShipmentWithClearedLink => Order(
                    1,
                    RowState.Removed,
                    [Line(11, 1, "a", RowState.Removed)],
                    [Shipment(12, 1, "a", null, RowState.Removed)]
                ),
                SaveOrderShape.NewShipmentOfLineTakingFreedName => Order(
                    1,
                    RowState.Unchanged,
                    [Line(14, 1, "a", RowState.Added), Line(11, 1, "c", RowState.Updated)],
                    [Shipment(12, 1, "a", 14, RowState.Added)]
                ),
                SaveOrderShape.TakesFreedNameInOtherCase => TakesFreedName("B"),
                SaveOrderShape.TakesFreedNameWithTrailingSpace => TakesFreedName("b "),
                SaveOrderShape.TakesFreedPaddedName => TakesFreedName("b"),
                _ => throw new InvalidOperationException($"グラフを持たない形 {orderCase.Shape}"),
            };

        /// <summary>出荷 12 が、後ろの出荷 13 の手放す名前（b）を取る</summary>
        private static TOrder TakesFreedName(string taken) =>
            Order(
                1,
                RowState.Unchanged,
                [],
                [
                    Shipment(12, 1, taken, null, RowState.Updated),
                    Shipment(13, 1, "c", null, RowState.Updated),
                ]
            );

        private static TOrder Order(
            int key,
            RowState state,
            List<TLine> lines,
            List<SaveOrderShipment<TLine>> shipments
        ) =>
            new()
            {
                RowId = key,
                Lines = lines,
                Shipments = shipments,
                RowState = state,
            };

        private static TLine Line(int key, int above, string name, RowState state) =>
            new()
            {
                RowId = key,
                AboveId = above,
                Name = name,
                RowState = state,
            };

        private static SaveOrderShipment<TLine> Shipment(
            int key,
            int above,
            string name,
            int? link,
            RowState state
        ) =>
            new()
            {
                RowId = key,
                AboveId = above,
                Name = name,
                LinkId = link,
                RowState = state,
            };
    }

    private sealed class Ado<TEntity>(ISqlConnectionFactory factory)
        : SqlServerRepositoryCore<TEntity, int>(factory)
        where TEntity : EntityBaseCore, new();

    private sealed class Remote<TEntity>(HttpClient client, string route)
        : HttpRemoteRepositoryCore<TEntity, int>(client, route)
        where TEntity : EntityBaseCore, new();

    private sealed class Ef<TEntity, TContext>(string connectionString)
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

    /// <summary>出荷から明細への外部キーの設定（生成器と同じく、CASCADE のほかは ClientNoAction）</summary>
    private interface ILinkRule
    {
        static abstract DeleteBehavior Behavior { get; }
    }

    private sealed class CascadeRule : ILinkRule
    {
        public static DeleteBehavior Behavior => DeleteBehavior.Cascade;
    }

    private sealed class ClientRule : ILinkRule
    {
        public static DeleteBehavior Behavior => DeleteBehavior.ClientNoAction;
    }

    /// <summary>文脈（モデルは文脈の型ごとに控えられるので、注文と設定ごとに型を分ける）</summary>
    private sealed class Context<TOrder, TLine, TRule>(
        DbContextOptions<Context<TOrder, TLine, TRule>> options
    ) : DbContext(options)
        where TOrder : EntityBaseCore, ISaveOrderRoot<TLine>
        where TLine : SaveOrderLineRow
        where TRule : ILinkRule
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var order = Plain(modelBuilder.Entity<TOrder>());
            order.Property(nameof(ISaveOrderRoot<TLine>.RowId)).ValueGeneratedNever();
            order
                .HasMany<TLine>(nameof(ISaveOrderRoot<TLine>.Lines))
                .WithOne()
                .HasForeignKey(row => row.AboveId)
                .OnDelete(DeleteBehavior.ClientNoAction);
            order
                .HasMany<SaveOrderShipment<TLine>>(nameof(ISaveOrderRoot<TLine>.Shipments))
                .WithOne()
                .HasForeignKey(row => row.AboveId)
                .OnDelete(DeleteBehavior.ClientNoAction);
            var line = Plain(modelBuilder.Entity<TLine>());
            line.Property(row => row.RowId).ValueGeneratedNever();
            line.HasIndex(row => row.Name).IsUnique();
            line.HasMany<SaveOrderShipment<TLine>>(nameof(SaveOrderLine.Shipments))
                .WithOne(row => row.Line)
                .HasForeignKey(row => row.LinkId)
                .OnDelete(TRule.Behavior);
            var shipment = Plain(modelBuilder.Entity<SaveOrderShipment<TLine>>());
            shipment.Property(row => row.RowId).ValueGeneratedNever();
            shipment.HasIndex(row => row.Name).IsUnique();
        }

        /// <summary>行の操作のメンバーを列から外す（生成したモデルと同じ）</summary>
        private static EntityTypeBuilder<TEntity> Plain<TEntity>(EntityTypeBuilder<TEntity> entity)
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
}
