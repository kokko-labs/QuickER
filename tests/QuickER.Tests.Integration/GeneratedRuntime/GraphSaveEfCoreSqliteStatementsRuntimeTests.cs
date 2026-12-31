using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedBackendParityFixture;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// EF Core 版のグラフ保存が送る文の並びを検証するテストクラス（一意制約を持つ表。実ファイルの SQLite・Docker 不要）
/// </summary>
/// <remarks>
/// 保存の前に読む文は、ほかの行が手放す一意な値を取りうる保存にだけ足す。答えだけを見る一致のシナリオでは、
/// 普通の保存に余分な照会が増えても緑のままなので、文の並びをここで固定する。
/// </remarks>
[RuntimeCell(RuntimeFeatures.GraphSave, RuntimeTarget.EfCoreSqlite)]
public sealed class GraphSaveEfCoreSqliteStatementsRuntimeTests : System.IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly SqliteTempDatabase _db = SqliteTempDatabase.Create();
    private readonly CommandRecorder _recorder = new();
    private ServiceProvider? _provider;

    public void Dispose()
    {
        _provider?.Dispose();
        _db.Dispose();
    }

    /// <summary>保存の形ごとの、送る文の並び（動詞と表の名前）</summary>
    /// <remarks>種は顧客 1（Alice）・2（Bob）・4（Dan）・5（Eve）と、顧客 4 の注文 20。</remarks>
    public static TheoryData<string, string[]> Shapes() =>
        new()
        {
            // 1 行だけの更新は、代替キーの変更を知るための 1 回だけ読む
            { "update-one", ["SELECT customers", "UPDATE customers"] },
            // 同じ表の 2 行の更新は、手放す値を知るために、更新する行を読む
            {
                "update-two",
                [
                    "SELECT customers",
                    "SELECT customers",
                    "SELECT customers",
                    "SELECT customers",
                    "SELECT customers",
                    "SELECT customers",
                    "UPDATE customers",
                    "UPDATE customers",
                ]
            },
            // 消す行の手元の値が保存先と同じ（普通の保存）。顧客は顧客を指すので、更新する行の外部キーも読む
            {
                "update-one-delete-one",
                [
                    "SELECT customers",
                    "SELECT customers",
                    "SELECT customers",
                    "SELECT customers",
                    "DELETE customers",
                    "UPDATE customers",
                ]
            },
            // 更新する行が、消す行の手元の値（保存先と同じ）を取る
            {
                "update-takes-held-value-of-deleted",
                [
                    "SELECT customers",
                    "SELECT customers",
                    "SELECT customers",
                    "SELECT customers",
                    "DELETE customers",
                    "UPDATE customers",
                ]
            },
            // 更新する行が、消す行の保存先の値（手元の値と違う）を取り、消す行の子は別の親へ移る
            {
                "update-takes-stored-value-of-deleted",
                [
                    "SELECT customers",
                    "SELECT orders",
                    "SELECT customers",
                    "SELECT customers",
                    "SELECT customers",
                    "SELECT orders",
                    "UPDATE orders",
                    "DELETE customers",
                    "UPDATE customers",
                ]
            },
            // 更新の無い保存（フックも無いので、明示のトランザクションを張らない道）。新しい行が、消す行の保存先の値を取り、消す行の子も消す
            {
                "insert-takes-stored-value-of-deleted",
                ["SELECT customers", "DELETE orders", "DELETE customers", "INSERT customers"]
            },
        };

    [Theory(DisplayName = "EF Core のグラフ保存: 保存の形ごとに、送る文の並びが決まっている")]
    [MemberData(nameof(Shapes))]
    public async Task Save_SendsTheseStatements(string shape, string[] expected)
    {
        await _db.ResetSchemaAsync(Ct);
        await _db.ApplyDdlAsync(BackendParityFixtureDefinition.Build(), Ct);
        _provider = new ServiceCollection()
            .AddGeneratedEfCoreRepositories(options =>
                options
                    .UseSqlite(_db.ReadWriteCreateConnectionString)
                    .IgnoreServiceProviderCacheLimit()
                    .AddInterceptors(_recorder)
            )
            .BuildServiceProvider();
        var customers = _provider.GetRequiredService<ICustomerRepository>();
        var orders = _provider.GetRequiredService<IOrderRepository>();

        foreach (var (id, name) in new[] { (1, "Alice"), (2, "Bob"), (4, "Dan"), (5, "Eve") })
        {
            await customers.InsertAsync(Customer(id, name), Ct);
        }

        await orders.InsertAsync(Order(4), Ct);

        List<CustomerEntity> roots = shape switch
        {
            "update-one" => [Updated(2, "Bobby")],
            "update-two" => [Updated(1, "Alicia"), Updated(2, "Bobby")],
            "update-one-delete-one" => [Updated(2, "Bobby"), Deleted(5, "Eve")],
            "update-takes-held-value-of-deleted" => [Updated(2, "Eve"), Deleted(5, "Eve")],
            "update-takes-stored-value-of-deleted" =>
            [
                Updated(2, "Dan"),
                Deleted(4, "Don"),
                MovedTo(5, "Eve"),
            ],
            _ => [Added(6, "Dan"), DeletedWithOrder(4, "Don")],
        };
        _recorder.Statements.Clear();

        await customers.SaveAsync(roots, cancellationToken: Ct);

        _recorder.Statements.Should().Equal(expected);
    }

    private static CustomerEntity Customer(int id, string name) =>
        new()
        {
            CustomerId = CustomerIdValue.Create(id),
            Name = NameValue.Create(name),
            Code = CodeValue.Create("c" + id),
        };

    private static CustomerEntity Updated(int id, string name)
    {
        var customer = Customer(id, name);
        customer.MarkUpdated();

        return customer;
    }

    private static CustomerEntity Deleted(int id, string name)
    {
        var customer = Customer(id, name);
        customer.MarkRemoved();

        return customer;
    }

    private static CustomerEntity Added(int id, string name)
    {
        var customer = Customer(id, name);
        customer.MarkAdded();

        return customer;
    }

    /// <summary>注文 20 と一緒に消す顧客</summary>
    private static CustomerEntity DeletedWithOrder(int id, string name)
    {
        var customer = Deleted(id, name);
        var order = Order(id);
        order.MarkRemoved();
        customer.Orders.Add(order);

        return customer;
    }

    /// <summary>注文 20 を子に持つ、変更の無い顧客</summary>
    private static CustomerEntity MovedTo(int id, string name)
    {
        var customer = Customer(id, name);
        var order = Order(id);
        order.MarkUpdated();
        customer.Orders.Add(order);

        return customer;
    }

    private static OrderEntity Order(int customerId) =>
        new()
        {
            OrderId = OrderIdValue.Create(20),
            CustomerId = CustomerIdValue.Create(customerId),
            Amount = AmountValue.Create(20m),
            IsPaid = IsPaidValue.Create(false),
            Thumb = ThumbValue.Create([1]),
        };

    /// <summary>送られた文を、動詞と表の名前で記録するインターセプター</summary>
    private sealed class CommandRecorder : DbCommandInterceptor
    {
        public List<string> Statements { get; } = [];

        private static readonly Regex Statement = new(
            """^\s*(?:(SELECT)[\s\S]*?FROM|(INSERT) INTO|(UPDATE)|(DELETE) FROM)\s+"(\w+)"""
        );

        private void Record(DbCommand command)
        {
            var match = Statement.Match(command.CommandText);

            if (match.Success)
            {
                var verb = match.Groups.Cast<Group>().Skip(1).First(group => group.Success).Value;
                Statements.Add($"{verb} {match.Groups[5].Value}");
            }
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            Record(command);

            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            Record(command);

            return ValueTask.FromResult(result);
        }
    }
}
