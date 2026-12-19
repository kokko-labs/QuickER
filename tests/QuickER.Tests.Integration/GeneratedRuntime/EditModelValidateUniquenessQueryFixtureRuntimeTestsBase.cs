using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedQueryFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// EditModel の照合糖衣の共通基底を、クエリフィクスチャの生成物（QuickER 版 SQLite とインメモリ）で流す中間の基底。
/// アダプタ（EditModel の組み立て・照合・親への追加）と共通のシードを持ち、派生は注文と顧客のリポジトリの作り方だけを差し込む
/// </summary>
public abstract class EditModelValidateUniquenessQueryFixtureRuntimeTestsBase
    : EditModelValidateUniquenessRuntimeTestsBase<OrderEditModel>
{
    /// <summary>実装先の顧客リポジトリ</summary>
    protected abstract ICustomerRepository Customers { get; }

    /// <summary>実装先の注文リポジトリ</summary>
    protected abstract IOrderRepository Orders { get; }

    /// <summary>空の保存先を作る（シードは基底の <see cref="SeedAsync"/> が入れる）</summary>
    protected abstract Task CreateStorageAsync();

    protected override decimal CustomCheckAmount => OrderUniquenessCustomCheck.ReservedAmount;

    protected override string? CustomCheckMessage => OrderUniquenessCustomCheck.Message;

    protected override async Task SetUpAsync()
    {
        await CreateStorageAsync();
        await SeedAsync();
    }

    /// <summary>顧客 1（Alice）と注文 10（顧客 1・100・apple pie）を入れる</summary>
    private async Task SeedAsync()
    {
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

    /// <summary>表の行がクエリフィクスチャの EditModel と実装先のリポジトリを操作する手</summary>
    private sealed class Driver(EditModelValidateUniquenessQueryFixtureRuntimeTestsBase test)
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
