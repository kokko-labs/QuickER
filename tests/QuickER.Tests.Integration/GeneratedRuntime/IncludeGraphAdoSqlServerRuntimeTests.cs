using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedUniquenessSqlServerFixture;
using QuickER.Tests.Integration;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// グラフ取得糖衣のランタイムスイートを<b>QuickER 版 Repository（SQL Server 方言）</b>で実 SQL Server
/// （Testcontainers・Docker 依存）に流す派生
/// </summary>
/// <remarks>
/// <para>
/// 入力は <see cref="UniquenessSqlServerFixtureDefinition"/>（クエリフィクスチャと同一の図を SQL Server 方言で
/// 生成したもの）。SQL Server の Include は<b>単一クエリ＋FOR JSON</b>で、SQLite のマルチクエリとも
/// EF Core の変換とも別実装である。とくに入れ子 JSON は「同名のプロパティが後勝ちで潰れる」形の壊れ方をするため、
/// 3 階層目まで組み立てられることは実 SQL Server でしか確かめられない。
/// </para>
/// <para>
/// 型がフィクスチャごとに別 namespace になるため、アダプタはクエリフィクスチャ側と同じ内容を SQL Server 版の型で
/// 書き下す（<see cref="UniquenessCheckAdoSqlServerRuntimeTests"/> と同じ流儀）。
/// </para>
/// <para>Docker 不在時は <see cref="SqlServerContainerFixture"/> の検出でスキップされる。</para>
/// </remarks>
[Collection(SqlServerContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(RuntimeFeatures.IncludeGraph, RuntimeTarget.AdoSqlServer)]
public sealed class IncludeGraphAdoSqlServerRuntimeTests(SqlServerContainerFixture fixture)
    : IncludeGraphRuntimeTestsBase<CustomerEntity, OrderEntity, OrderLineEntity>,
        IAsyncLifetime
{
    /// <summary>共有する SQL Server コンテナ</summary>
    private readonly SqlServerContainerFixture _fixture = fixture;

    /// <summary>QuickER の SQL Server リポジトリ群を登録した DI コンテナ</summary>
    private ServiceProvider _provider = null!;

    /// <summary>Docker の有無を判定し、リポジトリ DI を構築する</summary>
    public ValueTask InitializeAsync()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.UnavailableReason);

        _provider = new ServiceCollection()
            .AddGeneratedSqlServerRepositories(_fixture.ConnectionString)
            .BuildServiceProvider();

        return ValueTask.CompletedTask;
    }

    /// <summary>DI コンテナを破棄する</summary>
    public ValueTask DisposeAsync()
    {
        _provider?.Dispose();

        return ValueTask.CompletedTask;
    }

    /// <summary>顧客リポジトリを解決する</summary>
    private ICustomerRepository Customers() => _provider.GetRequiredService<ICustomerRepository>();

    /// <summary>注文リポジトリを解決する</summary>
    private IOrderRepository Orders() => _provider.GetRequiredService<IOrderRepository>();

    /// <summary>注文明細リポジトリを解決する</summary>
    private IOrderLineRepository OrderLines() =>
        _provider.GetRequiredService<IOrderLineRepository>();

    protected override async Task ResetAndSeedAsync()
    {
        await _fixture.ResetSchemaAsync(Ct);
        await _fixture.ApplyDdlAsync(UniquenessSqlServerFixtureDefinition.Build(), Ct);

        await Customers().InsertAsync(NewCustomer(1, "Alice"), Ct);
        await Customers().InsertAsync(NewCustomer(2, "Bob"), Ct);
        await Customers().InsertAsync(NewCustomer(3, "Carol"), Ct);

        await Orders().InsertAsync(NewOrder(10, 1, 100m, "apple pie"), Ct);
        await Orders().InsertAsync(NewOrder(11, 1, 50m, null), Ct);
        await Orders().InsertAsync(NewOrder(12, 2, 30m, "banana"), Ct);

        await OrderLines().InsertAsync(NewLine(100, 10, "pen", 2), Ct);
        await OrderLines().InsertAsync(NewLine(101, 10, "ink", 5), Ct);
        await OrderLines().InsertAsync(NewLine(102, 12, "mug", 1), Ct);
    }

    /// <summary>顧客エンティティを組み立てる</summary>
    private static CustomerEntity NewCustomer(int id, string name) =>
        new() { CustomerId = CustomerIdValue.Create(id), Name = NameValue.Create(name) };

    /// <summary>注文エンティティを組み立てる</summary>
    private static OrderEntity NewOrder(
        int orderId,
        int customerId,
        decimal amount,
        string? memo
    ) =>
        new()
        {
            OrderId = OrderIdValue.Create(orderId),
            CustomerId = CustomerIdValue.Create(customerId),
            Amount = AmountValue.Create(amount),
            Memo = memo is null ? null : MemoValue.Create(memo),
        };

    /// <summary>注文明細エンティティを組み立てる</summary>
    private static OrderLineEntity NewLine(
        int lineId,
        int orderId,
        string itemName,
        int quantity
    ) =>
        new()
        {
            LineId = LineIdValue.Create(lineId),
            OrderId = OrderIdValue.Create(orderId),
            ItemName = ItemNameValue.Create(itemName),
            Quantity = QuantityValue.Create(quantity),
        };

    protected override Task<CustomerEntity?> FetchCustomerWithGraphAsync(int customerId) =>
        Customers().Query().IncludeGraph().GetByIdAsync(CustomerIdValue.Create(customerId), Ct);

    protected override Task<CustomerEntity?> FetchCustomerByIdThroughIncludeChainAsync(
        int customerId
    ) =>
        Customers()
            .Query()
            .Include(customer => customer.Orders)
            .GetByIdAsync(CustomerIdValue.Create(customerId), Ct);

    protected override Task<CustomerEntity?> FetchCustomerWithManualIncludeAsync(int customerId)
    {
        var key = CustomerIdValue.Create(customerId);

        return Customers()
            .Query()
            .Include(customer => customer.Orders)
                .ThenInclude(order => order.OrderLines)
            .Where(customer => customer.CustomerId == key)
            .FirstOrDefaultAsync(Ct);
    }

    protected override async Task<
        IReadOnlyList<CustomerEntity>
    > FetchAllCustomersWithGraphAsync() => await Customers().Query().IncludeGraph().ToListAsync(Ct);

    protected override async Task<
        IReadOnlyList<OrderLineEntity>
    > FetchAllOrderLinesWithGraphAsync() =>
        await OrderLines().Query().IncludeGraph().ToListAsync(Ct);

    protected override GraphCustomerRow Project(CustomerEntity customer) =>
        new(
            customer.CustomerId.Value,
            customer.Name.Value,
            customer.RowState.ToString(),
            OrdersOf(customer)
                .Select(order => new GraphOrderRow(
                    order.OrderId.Value,
                    order.Amount.Value,
                    order.Memo?.Value,
                    order.RowState.ToString(),
                    LinesOf(order)
                        .Select(line => new GraphLineRow(
                            line.LineId.Value,
                            line.ItemName.Value,
                            line.Quantity.Value,
                            line.RowState.ToString()
                        ))
                        .ToList()
                ))
                .ToList()
        );

    protected override int LineIdOf(OrderLineEntity line) => line.LineId.Value;

    protected override IReadOnlyList<OrderEntity> OrdersOf(CustomerEntity customer) =>
        customer.Orders.OrderBy(order => order.OrderId.Value).ToList();

    protected override IReadOnlyList<OrderLineEntity> LinesOf(OrderEntity order) =>
        order.OrderLines.OrderBy(line => line.LineId.Value).ToList();

    protected override void AddLine(OrderEntity order, int lineId, string itemName, int quantity)
    {
        var line = NewLine(lineId, order.OrderId.Value, itemName, quantity);
        line.MarkAdded();
        order.OrderLines.Add(line);
    }

    protected override void ChangeLineQuantity(OrderLineEntity line, int quantity)
    {
        line.Quantity = QuantityValue.Create(quantity);
        line.MarkUpdated();
    }

    protected override void RemoveLine(OrderLineEntity line) => line.MarkRemoved();

    protected override async Task<int> SaveCustomerAsync(CustomerEntity customer) =>
        (await Customers().SaveAsync(customer, cancellationToken: Ct)).Count;

    protected override Task<OrderEntity?> FetchOrderWithGraphAndParentAsync(int orderId) =>
        Orders()
            .Query()
            .IncludeGraph()
            .Include(order => order.Customer)
            .GetByIdAsync(OrderIdValue.Create(orderId), Ct);

    protected override string? CustomerNameOf(OrderEntity order) => order.Customer?.Name.Value;

    /// <summary>10. 兄弟分岐の Include（ルートのテーブルへ戻る枝を含む＝EF Core には無い面）</summary>
    [Fact(
        DisplayName = "[IncludeGraph] 10: 兄弟分岐の Include で両方の ThenInclude が載る (sqlserver)"
    )]
    public Task BranchedInclude_KeepsEveryBranch() => AssertBranchedIncludeKeepsEveryBranchAsync();

    /// <summary>11. IncludeGraph の共有ツリーが後続の ThenInclude で汚れない</summary>
    [Fact(
        DisplayName = "[IncludeGraph] 11: IncludeGraph の共有ツリーは後続の ThenInclude で汚れない (sqlserver)"
    )]
    public Task IncludeGraph_SharedTreeIsNotMutatedByLaterThenInclude() =>
        AssertIncludeGraphSharedTreeIsNotMutatedAsync();

    protected override Task<CustomerEntity?> FetchCustomerWithReorderedRedundantIncludeAsync(
        int customerId
    ) =>
        Customers()
            .Query()
            .Include(customer => customer.Orders)
            .Include(customer => customer.Orders)
                .ThenInclude(order => order.OrderLines)
            .GetByIdAsync(CustomerIdValue.Create(customerId), Ct);

    protected override Task<CustomerEntity?> FetchCustomerWithBranchedIncludeAsync(
        int customerId
    ) =>
        Customers()
            .Query()
            .Include(customer => customer.Orders)
                .ThenInclude(order => order.OrderLines)
            .Include(customer => customer.Orders)
                .ThenInclude(order => order.Customer)
            .GetByIdAsync(CustomerIdValue.Create(customerId), Ct);

    protected override Task<CustomerEntity?> FetchCustomerWithRedundantIncludeAsync(
        int customerId
    ) =>
        Customers()
            .Query()
            .Include(customer => customer.Orders)
                .ThenInclude(order => order.OrderLines)
            .Include(customer => customer.Orders)
            .GetByIdAsync(CustomerIdValue.Create(customerId), Ct);

    protected override Task<CustomerEntity?> FetchCustomerWithGraphAndBranchedParentAsync(
        int customerId
    ) =>
        Customers()
            .Query()
            .IncludeGraph()
            .Include(customer => customer.Orders)
                .ThenInclude(order => order.Customer)
            .GetByIdAsync(CustomerIdValue.Create(customerId), Ct);

    /// <summary>
    /// 12. 値オブジェクトの検証に通らない格納値（最大長 50 の memo に 60 文字）を読むと、プレーン SELECT の
    /// GetById と Include の無い Query()・FOR JSON の Include のルートと Include 先の子のどれでも、列名を名指しした
    /// InvalidOperationException になる。FOR JSON の経路は共有の値オブジェクト変換器を通るため、従来は値オブジェクトの
    /// 型しか分からない例外だった
    /// </summary>
    [Fact(
        DisplayName = "[IncludeGraph] 12: 値オブジェクトが拒む格納値は GetById・Query()・Include のルートと先でも列名つきの例外になる (sqlserver)"
    )]
    public async Task StoredValueRejectedByValueObject_NamesTheColumn()
    {
        await ResetAndSeedAsync();

        // 図（最大 50）より広くなった DB の列を模して、値オブジェクトが拒む長さの値を入れる
        await _fixture.ExecuteAsync("ALTER TABLE orders ALTER COLUMN memo nvarchar(100) NULL;", Ct);
        await _fixture.ExecuteAsync(
            $"UPDATE orders SET memo = N'{new string('x', 60)}' WHERE order_id = 10;",
            Ct
        );

        var reads = new (string Path, Func<Task> Read)[]
        {
            ("GetById", async () => await Orders().GetByIdAsync(OrderIdValue.Create(10), Ct)),
            ("Query()", async () => await Orders().Query().ToListAsync(Ct)),
            (
                "Include のルート",
                async () => await Orders().Query().Include(order => order.Customer).ToListAsync(Ct)
            ),
            (
                "Include 先",
                async () =>
                    await Customers()
                        .Query()
                        .Include(customer => customer.Orders)
                        .GetByIdAsync(CustomerIdValue.Create(1), Ct)
            ),
        };

        foreach (var (path, read) in reads)
        {
            var failure = (
                await read.Should().ThrowExactlyAsync<InvalidOperationException>(path)
            ).Which;
            failure.Message.Should().Contain("'memo'", path).And.Contain("OrderEntity.Memo", path);
            failure.InnerException.Should().BeOfType<ValueObjectValidationException>(path);
        }
    }
}
