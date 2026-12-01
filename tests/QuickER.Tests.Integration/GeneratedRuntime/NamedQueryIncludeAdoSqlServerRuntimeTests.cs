using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedUniquenessSqlServerFixture;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 名前付きクエリの一緒に取るナビゲーション（Include）を、QuickER 版 Repository（SQL Server 方言）で実 SQL Server
/// （Testcontainers・Docker 依存）に流す。答え（親参照・子の一覧・並び順・ページング・該当なし）と、1 回のクエリが SQL を
/// ちょうど 1 本だけ流すこと（FOR JSON の 1 文で親と子を読む）を見る。
/// </summary>
/// <remarks>
/// 実装先どうしの一致のエンジン（<c>named-query-include-*</c>）は SQLite 方言の図で流すので、SQL Server の FOR JSON の読み込みは
/// ここだけが持つ（文の数は SQL Server の生成物にしか無い性質で、エンジンの比べ方に載らない）。入力は
/// <see cref="UniquenessSqlServerFixtureDefinition"/>（クエリフィクスチャの図＝<c>GetByCustomerWithCustomer</c> と
/// <c>FindWithCustomerAndLines</c> を SQL Server 方言で生成したもの）。文は <see cref="BindingParameterCapture"/>
/// （SqlClient の診断の通知・流れの範囲だけを集める）で数える。
/// </remarks>
[Collection(SqlServerContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(RuntimeFeatures.NamedQueryInclude, RuntimeTarget.AdoSqlServer)]
public sealed class NamedQueryIncludeAdoSqlServerRuntimeTests(SqlServerContainerFixture fixture)
    : IAsyncLifetime
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly SqlServerContainerFixture _fixture = fixture;
    private ServiceProvider _provider = null!;

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.UnavailableReason);

        _provider = new ServiceCollection()
            .AddGeneratedSqlServerRepositories(_fixture.ConnectionString)
            .BuildServiceProvider();

        await _fixture.ResetSchemaAsync(Ct);
        await _fixture.ApplyDdlAsync(UniquenessSqlServerFixtureDefinition.Build(), Ct);

        var customers = _provider.GetRequiredService<ICustomerRepository>();
        var orders = _provider.GetRequiredService<IOrderRepository>();
        var lines = _provider.GetRequiredService<IOrderLineRepository>();

        await customers.InsertAsync(Customer(1, "Alice"), Ct);
        await customers.InsertAsync(Customer(2, "Bob"), Ct);
        await orders.InsertAsync(Order(10, 1, 100m), Ct);
        await orders.InsertAsync(Order(11, 1, 50m), Ct);
        await orders.InsertAsync(Order(12, 2, 30m), Ct);
        await lines.InsertAsync(Line(100, 10, "pen"), Ct);
        await lines.InsertAsync(Line(101, 10, "ink"), Ct);
    }

    public ValueTask DisposeAsync()
    {
        _provider?.Dispose();

        return ValueTask.CompletedTask;
    }

    private IOrderRepository Orders() => _provider.GetRequiredService<IOrderRepository>();

    /// <summary>親参照の一覧：並び順（注文の Id の降順）とページングのとおりに、各行に親が載り、文は 1 本</summary>
    [Fact]
    public async Task ListWithParent_LoadsParentsInOneStatement()
    {
        using var capture = BindingParameterCapture.Begin();
        var all = await Orders().GetByCustomerWithCustomerAsync(1, take: 10, cancellationToken: Ct);
        var allTexts = capture.CommandTexts.Count;
        var page = await Orders().GetByCustomerWithCustomerAsync(1, take: 1, skip: 1, Ct);

        all.Select(o => o.OrderId.Value).Should().Equal(11, 10);
        all.Should().OnlyContain(o => o.Customer != null && o.Customer.Name.Value == "Alice");
        // 逆向きのナビゲーション（読んだ親の子の一覧）は埋めない
        all.Should().OnlyContain(o => o.Customer.Orders.Count == 0);
        page.Select(o => o.OrderId.Value).Should().Equal(10);
        page[0].Customer.CustomerId.Value.Should().Be(1);
        allTexts.Should().Be(1, "Include の一覧は FOR JSON の 1 文で親まで読む");
        capture.CommandTexts.Should().HaveCount(2);
    }

    /// <summary>単一：親参照と子の一覧（子の無い注文は空）を 1 本の文で読み、該当なしは null</summary>
    [Fact]
    public async Task SingleWithParentAndChildren_LoadsBothInOneStatement()
    {
        using var capture = BindingParameterCapture.Begin();
        var withLines = await Orders().FindWithCustomerAndLinesAsync(10, Ct);
        var withLinesTexts = capture.CommandTexts.Count;
        var withoutLines = await Orders().FindWithCustomerAndLinesAsync(11, Ct);
        var missing = await Orders().FindWithCustomerAndLinesAsync(99, Ct);

        withLines.Should().NotBeNull();
        withLines!.Customer.Name.Value.Should().Be("Alice");
        withLines.Customer.Orders.Should().BeEmpty();
        withLines.OrderLines.Select(l => l.LineId.Value).Order().Should().Equal(100, 101);
        withLines.OrderLines.Should().OnlyContain(l => l.Order == null);
        withoutLines!.Customer.CustomerId.Value.Should().Be(1);
        withoutLines.OrderLines.Should().BeEmpty();
        missing.Should().BeNull();
        withLinesTexts.Should().Be(1, "親参照と子の一覧の Include は FOR JSON の 1 文で読む");
        capture.CommandTexts.Should().HaveCount(3);
    }

    private static CustomerEntity Customer(int id, string name) =>
        new() { CustomerId = CustomerIdValue.Create(id), Name = NameValue.Create(name) };

    private static OrderEntity Order(int id, int customer, decimal amount) =>
        new()
        {
            OrderId = OrderIdValue.Create(id),
            CustomerId = CustomerIdValue.Create(customer),
            Amount = AmountValue.Create(amount),
            // memo は一意制約（UQ_orders_memo）を持つので行ごとに変える
            Memo = MemoValue.Create($"m{id}"),
        };

    private static OrderLineEntity Line(int id, int order, string item) =>
        new()
        {
            LineId = LineIdValue.Create(id),
            OrderId = OrderIdValue.Create(order),
            ItemName = ItemNameValue.Create(item),
            Quantity = QuantityValue.Create(1),
        };
}
