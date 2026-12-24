using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>生 SQL の表のアダプタ（<c>QuickER.Tests.GeneratedFixture</c> の生成物）</summary>
/// <param name="dialect">流す先の方言</param>
/// <param name="createSchemaAsync">保存先を空にして、フィクスチャの図の表を作る</param>
/// <param name="register">リポジトリ群を DI へ登録する（接続文字列が決まった後に呼ぶ）</param>
internal sealed class RawSqlBindingSqlServerBackend(
    RawSqlDialect dialect,
    Func<CancellationToken, Task> createSchemaAsync,
    Func<IServiceCollection, IServiceCollection> register
) : IRawSqlBindingBackend, IDisposable
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private ServiceProvider? _provider;

    private ServiceProvider Provider =>
        _provider ??= register(new ServiceCollection()).BuildServiceProvider();

    private ISqlExecutor Executor => Provider.GetRequiredService<ISqlExecutor>();

    public RawSqlDialect Dialect => dialect;

    public async Task ResetAndSeedAsync()
    {
        await createSchemaAsync(Ct);

        await Customers.InsertAsync(NewCustomer(1, "Alice", 100m), Ct);
        await Customers.InsertAsync(NewCustomer(2, "Bob", 200m), Ct);
        await Customers.InsertAsync(NewCustomer(3, "Carol", 50m), Ct);

        var orders = Provider.GetRequiredService<IOrderRepository>();
        await orders.InsertAsync(NewOrder(10, 1, 100m), Ct);
        await orders.InsertAsync(NewOrder(11, 1, 50m), Ct);
        await orders.InsertAsync(NewOrder(12, 2, 200m), Ct);
    }

    private ICustomerRepository Customers => Provider.GetRequiredService<ICustomerRepository>();

    public async Task<IReadOnlyList<RawSqlCustomer>> QueryCustomersAsync(
        string sql,
        object? parameters
    ) => Read(await Executor.QueryBySqlAsync<CustomerEntity>(sql, parameters, Ct));

    public async Task<IReadOnlyList<RawSqlCustomer>> QueryCustomersByRepositoryAsync(
        string sql,
        object? parameters
    ) => Read(await Customers.QueryBySqlAsync(sql, parameters, Ct));

    public Task<TResult?> ScalarByRepositoryAsync<TResult>(string sql, object? parameters) =>
        Customers.ExecuteScalarSqlAsync<TResult>(sql, parameters, Ct);

    public Task<int> ExecuteByRepositoryAsync(string sql, object? parameters) =>
        Customers.ExecuteSqlAsync(sql, parameters, Ct);

    /// <summary>読んだ顧客を、生成物の型に依らない形へ直す</summary>
    private static IReadOnlyList<RawSqlCustomer> Read(IEnumerable<CustomerEntity> customers) =>
        [
            .. customers.Select(customer => new RawSqlCustomer(
                customer.CustomerId.Value,
                customer.Name.Value,
                customer.Balance?.Value,
                customer.RowState == RowState.Unchanged
            )),
        ];

    public Task<IReadOnlyList<TResult>> ProjectAsync<TResult>(string sql, object? parameters) =>
        Executor.QueryProjectionBySqlAsync<TResult>(sql, parameters, Ct);

    public async Task<IReadOnlyList<string>> ProjectNamesAsValueObjectsAsync(string sql) =>
        [
            .. (await Executor.QueryProjectionBySqlAsync<NameValue>(sql, null, Ct)).Select(name =>
                name.Value
            ),
        ];

    public Task<TResult?> ScalarAsync<TResult>(string sql, object? parameters) =>
        Executor.ExecuteScalarSqlAsync<TResult>(sql, parameters, Ct);

    public Task<int> ExecuteAsync(string sql, object? parameters) =>
        Executor.ExecuteSqlAsync(sql, parameters, Ct);

    public async Task<int> ExecuteInSaveHookAsync(string sql, object? parameters)
    {
        var hook = new ExecutingHook(sql, parameters);
        await using var provider = register(new ServiceCollection())
            .AddSaveHook(hook)
            .BuildServiceProvider();
        var customer = NewCustomer(9, "Zoe", balance: null);
        customer.MarkAdded();
        await provider
            .GetRequiredService<ICustomerRepository>()
            .SaveAsync(customer, cancellationToken: Ct);

        return hook.Affected ?? throw new InvalidOperationException("保存のフックが呼ばれていない");
    }

    public object BinaryValueObjectArguments(byte[]? value, int id) =>
        new RawSqlValueArguments<BytesValue?>(value is null ? null : BytesValue.Create(value), id);

    public void Dispose() => _provider?.Dispose();

    private static CustomerEntity NewCustomer(int id, string name, decimal? balance) =>
        new()
        {
            CustomerId = CustomerIdValue.Create(id),
            Name = NameValue.Create(name),
            Balance = balance is null ? null : BalanceValue.Create(balance.Value),
            IsActive = IsActiveValue.Create(true),
        };

    private static OrderEntity NewOrder(int orderId, int customerId, decimal amount) =>
        new()
        {
            OrderId = OrderIdValue.Create(orderId),
            CustomerId = CustomerIdValue.Create(customerId),
            Amount = AmountValue.Create(amount),
        };

    /// <summary>保存の後に 1 つの文を文脈から流すフック</summary>
    private sealed class ExecutingHook(string sql, object? parameters) : ISaveHook<CustomerEntity>
    {
        /// <summary>影響行数（呼ばれていなければ null）</summary>
        public int? Affected { get; private set; }

        public async Task AfterSaveAsync(
            CustomerEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => Affected = await context.ExecuteSqlAsync(sql, parameters, cancellationToken);
    }
}

/// <summary>バイト列を包む値オブジェクト（<c>QuickER.Tests.GeneratedFixture</c> の生成物の基底）</summary>
file sealed class BytesValue : ValueObjectBinaryBase<BytesValue>, IValueObject<BytesValue, byte[]>
{
    private BytesValue(byte[] value)
        : base(value) { }

    static BytesValue IValueObject<BytesValue, byte[]>.New(byte[] value) => new(value);
}
