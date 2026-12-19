using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedRemoteServiceFixture;
using QuickER.Tests.Integration;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// EditModel の照合糖衣（<c>ValidateUniquenessAsync</c>）を、リモート（HTTP クライアント＋in-process の Kestrel・サーバーは QuickER 版
/// Repository の SQLite）で検証する派生
/// </summary>
/// <remarks>
/// <para>
/// リモートサービスを生成した図では、EditModel の <c>ValidateUniquenessAsync</c> がリモートの面（<c>IOrderRemoteRepository</c>）を受け、
/// 重複チェックはユーザー定義のチェックも含めてサーバー側のリポジトリで走る。違反が HTTP を往復して同じ形でバインディングプロパティへ
/// 写ることを、基底の同じ表明で確かめる。
/// </para>
/// <para>
/// サーバーのユーザー定義のチェック（<c>RemoteServiceFixtureManualImplementations</c>）はメッセージを指定しないので、メッセージの優先は
/// 確かめない（<see cref="CustomCheckMessage"/> が null）。
/// </para>
/// </remarks>
[RuntimeCell(
    RuntimeFeatures.EditModelValidateUniqueness,
    RuntimeTarget.Remote,
    Server = RuntimeTarget.AdoSqlite
)]
[RuntimeCell(
    RuntimeFeatures.EditModelCheckReferences,
    RuntimeTarget.Remote,
    Server = RuntimeTarget.AdoSqlite
)]
[RuntimeCell(
    RuntimeFeatures.EditModelCollectionUniqueness,
    RuntimeTarget.Remote,
    Server = RuntimeTarget.AdoSqlite
)]
public sealed class EditModelValidateUniquenessRemoteAdoSqliteRuntimeTests
    : EditModelValidateUniquenessRuntimeTestsBase<OrderEditModel>
{
    /// <summary>サーバーが読み書きする一時ファイル DB</summary>
    private readonly SqliteTempDatabase _db = SqliteTempDatabase.Create();

    /// <summary>in-process 起動した Kestrel サーバー</summary>
    private InProcessRemoteServer? _server;

    /// <summary>HTTP クライアント実装を登録した DI コンテナ</summary>
    private ServiceProvider? _clientProvider;

    /// <summary>クライアント側の顧客リモート面</summary>
    private ICustomerRemoteRepository Customers =>
        _clientProvider!.GetRequiredService<ICustomerRemoteRepository>();

    /// <summary>クライアント側の注文リモート面</summary>
    private IOrderRemoteRepository Orders =>
        _clientProvider!.GetRequiredService<IOrderRemoteRepository>();

    protected override decimal CustomCheckAmount => OrderRepository.ReservedAmount;

    protected override string? CustomCheckMessage => null;

    protected override async Task SetUpAsync()
    {
        await _db.ApplyDdlAsync(RemoteServiceFixtureDefinition.Build(), Ct);

        _server = await InProcessRemoteServer.StartAsync(
            services =>
                services.AddGeneratedSqliteRepositories(_db.ReadWriteCreateConnectionString),
            app => app.MapGeneratedRemoteEndpoints(RemoteAccess.AllowAnonymous),
            Ct
        );

        _clientProvider = new ServiceCollection()
            .AddGeneratedHttpRemoteRepositories(_server.BaseAddress(RemotePaths.DefaultPrefix))
            .BuildServiceProvider();

        await Customers.InsertAsync(
            new CustomerEntity
            {
                CustomerId = CustomerIdValue.Create(1),
                Name = NameValue.Create("Alice"),
            },
            Ct
        );
        await Orders.InsertAsync(
            new OrderEntity
            {
                OrderId = OrderIdValue.Create(10),
                CustomerId = CustomerIdValue.Create(1),
                Amount = AmountValue.Create(100m),
                Memo = MemoValue.Create("apple pie"),
            },
            Ct
        );
    }

    protected override async Task TearDownAsync()
    {
        _clientProvider?.Dispose();

        if (_server is not null)
        {
            await _server.StopAsync(CancellationToken.None);
            await _server.DisposeAsync();
        }

        _db.Dispose();
    }

    protected override OrderEditModel NewOrder(
        string orderId,
        int customerId,
        decimal amount,
        string memo
    ) =>
        new()
        {
            BindingOrderId = orderId,
            BindingCustomerId = customerId.ToString(CultureInfo.InvariantCulture),
            BindingAmount = amount.ToString(CultureInfo.InvariantCulture),
            BindingMemo = memo,
        };

    protected override async Task<string> ValidateUniquenessAsync(OrderEditModel model) =>
        (await model.ValidateUniquenessAsync(Orders, Ct)).ToString();

    protected override void SetMemo(OrderEditModel model, string memo) => model.BindingMemo = memo;

    protected override bool HasOrderId(OrderEditModel model) => model.OrderId is not null;

    protected override Func<bool> AttachToNewCustomer(OrderEditModel model)
    {
        var customer = new CustomerEditModel { BindingCustomerId = "1", BindingName = "Alice" };
        customer.Orders.Add(model);

        return () => customer.Validate(includeChildren: true);
    }

    protected override EditModelRepositoryCheckDriver RepositoryChecks => new Driver(this);

    /// <summary>表の行がリモートサービスのフィクスチャの EditModel とリモートの面を操作する手</summary>
    private sealed class Driver(EditModelValidateUniquenessRemoteAdoSqliteRuntimeTests test)
        : EditModelRepositoryCheckDriver
    {
        public override decimal CustomCheckAmount => test.CustomCheckAmount;

        public override Task InsertCustomerAsync(int customerId, string name) =>
            test.Customers.InsertAsync(
                new CustomerEntity
                {
                    CustomerId = CustomerIdValue.Create(customerId),
                    Name = NameValue.Create(name),
                },
                Ct
            );

        public override Task InsertOrderAsync(
            int orderId,
            int customerId,
            decimal amount,
            string memo
        ) =>
            test.Orders.InsertAsync(
                new OrderEntity
                {
                    OrderId = OrderIdValue.Create(orderId),
                    CustomerId = CustomerIdValue.Create(customerId),
                    Amount = AmountValue.Create(amount),
                    Memo = MemoValue.Create(memo),
                },
                Ct
            );

        public override async Task<object> LoadCustomerAsync(int customerId)
        {
            var entity =
                await test.Customers.GetByIdAsync(CustomerIdValue.Create(customerId), Ct)
                ?? throw new InvalidOperationException($"顧客 {customerId} が保存先に無い");

            return new CustomerMapper().CreateEditModel(entity);
        }

        public override object NewCustomer(int customerId, string name)
        {
            var model = new CustomerMapper().CreateEditModel();
            model.BindingCustomerId = customerId.ToString(CultureInfo.InvariantCulture);
            model.BindingName = name;

            return model;
        }

        public override void SetCustomerId(object model, int customerId) =>
            ((CustomerEditModel)model).BindingCustomerId = customerId.ToString(
                CultureInfo.InvariantCulture
            );

        public override void SetCustomerName(object model, string name) =>
            ((CustomerEditModel)model).BindingName = name;

        public override void MarkRemoved(object model) => ((EditModelBaseCore)model).MarkRemoved();

        public override async Task SaveCustomerAsync(object model)
        {
            var editModel = (CustomerEditModel)model;
            var mapper = new CustomerMapper();
            var entity = mapper.CreateEntity(editModel, includeRemoved: true);
            await test.Customers.SaveAsync(entity, cancellationToken: Ct);
            mapper.AcceptSaved(editModel, entity);
        }

        public override async Task<IReadOnlyList<string>> CheckReferencesAsync(object model) =>
            Describe(await ((CustomerEditModel)model).CheckReferencesAsync(test.Customers, Ct));

        public override async Task<
            IReadOnlyList<EditModelReferenceAnswer>
        > CheckCollectionReferencesAsync(
            IReadOnlyList<object> models,
            IReadOnlyList<object> markRemoved,
            IReadOnlyList<object> removeFromCollection
        )
        {
            var collection = new EditModelCollection<CustomerEditModel>(
                models.Cast<CustomerEditModel>()
            );

            foreach (var model in markRemoved)
            {
                MarkRemoved(model);
            }

            foreach (var model in removeFromCollection)
            {
                collection.Remove((CustomerEditModel)model);
            }

            var found = await collection.CheckReferencesAsync(test.Customers, Ct);

            return found
                .Select(entry => new EditModelReferenceAnswer(
                    entry.Model,
                    Describe(entry.References)
                ))
                .ToList();
        }

        public override object NewOrder(
            string orderId,
            int customerId,
            decimal amount,
            string memo
        ) => test.NewOrder(orderId, customerId, amount, memo);

        public override async Task<string> ValidateUniquenessCollectionAsync(
            IReadOnlyList<object> models,
            IReadOnlyList<object> markRemoved
        )
        {
            var collection = new EditModelCollection<OrderEditModel>(models.Cast<OrderEditModel>());

            foreach (var model in markRemoved)
            {
                MarkRemoved(model);
            }

            return (await collection.ValidateUniquenessAsync(test.Orders, Ct)).ToString();
        }

        /// <summary>参照を「子の表(子の列,…)」の文字列にする</summary>
        private static List<string> Describe(IEnumerable<ForeignKeyReference> references) =>
            references
                .Select(reference =>
                    $"{reference.ChildTableName}({string.Join(",", reference.ChildPropertyNames)})"
                )
                .ToList();
    }
}
