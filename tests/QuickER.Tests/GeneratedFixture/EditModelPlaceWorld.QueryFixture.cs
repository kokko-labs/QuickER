using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedFixture;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>EditModel の居場所の列の 3 階層の世界（<c>QueryFixture.g.cs</c> の customers → orders → order_lines・インメモリ）</summary>
/// <remarks>根は、顧客の一覧か、顧客 1 つか、注文 1 つ（注文を自分の Mapper で保存する）。</remarks>
internal sealed class PlThreeLevelWorld : PlWorld
{
    private readonly InMemoryDataStore _store = new();
    private readonly EditModelCollection<CustomerEditModel> _customers;

    // キーから Id を作れない行（主キーが空の行と、キーを打ち替えた行）の Id
    private readonly Dictionary<EditModelBaseCore, string> _named = new(
        ReferenceEqualityComparer.Instance
    );
    private object? _saved;

    /// <summary>世界を作る</summary>
    /// <param name="root">保存する根</param>
    public PlThreeLevelWorld(string root)
        : base(root)
    {
        foreach (var seed in PlSeeds.Of(PlWorldKind.ThreeLevels))
        {
            var entity = NewEntity(seed);
            entity.MarkAdded();
            _store.Put(entity);
        }

        _customers = new CustomerMapper().CreateEditModels(EditModelOpQueryStore.Load(_store));
        Lists[PlIds.Roots] = Wrap(_customers);

        foreach (var customer in _customers)
        {
            Register(customer);
        }
    }

    /// <inheritdoc/>
    public override object? SavedGraph => _saved;

    /// <inheritdoc/>
    public override IReadOnlyList<string> SavedRows()
    {
        var rows = new List<string>();
        Walk(_saved);
        return rows;

        void Walk(object? entity)
        {
            switch (entity)
            {
                case System.Collections.IEnumerable entities:
                    foreach (var item in entities)
                    {
                        Walk(item);
                    }

                    return;
                case CustomerEntity customer:
                    rows.Add(PlIds.Customer(customer.CustomerId.Value));
                    Walk(customer.Orders);
                    return;
                case OrderEntity order:
                    // 主キーが空の新しい注文は、行の Id を言えない
                    if (order.OrderId is { } key)
                    {
                        rows.Add(PlIds.Order(key.Value));
                    }

                    Walk(order.OrderLines);
                    return;
                case OrderLineEntity line:
                    rows.Add(PlIds.Line(line.LineId.Value));
                    return;
            }
        }
    }

    /// <inheritdoc/>
    public override bool HasChanges() =>
        Root == PlIds.Roots ? _customers.HasChanges : Model(Root).HasGraphChanges();

    /// <inheritdoc/>
    public override IReadOnlyList<(string Row, string? Parent, bool UnderRemoved)> VisibleRows()
    {
        var result = new List<(string, string?, bool)>();

        if (Root == PlIds.Roots)
        {
            foreach (var customer in _customers)
            {
                AddCustomer(customer);
            }
        }
        else if (PlIds.TableOf(Root) == 'c')
        {
            AddCustomer((CustomerEditModel)Model(Root));
        }
        else
        {
            AddOrder((OrderEditModel)Model(Root), null, underRemoved: false);
        }

        return result;

        void AddCustomer(CustomerEditModel customer)
        {
            result.Add((IdOf(customer), null, false));

            foreach (var order in customer.Orders)
            {
                AddOrder(order, IdOf(customer), customer.IsRemoved);
            }
        }

        void AddOrder(OrderEditModel order, string? parent, bool underRemoved)
        {
            result.Add((IdOf(order), parent, underRemoved));
            result.AddRange(
                order.OrderLines.Select(line =>
                    (IdOf(line), (string?)IdOf(order), underRemoved || order.IsRemoved)
                )
            );
        }
    }

    /// <inheritdoc/>
    public override Task<IReadOnlyDictionary<string, PlStored>> ReadStoreAsync()
    {
        var rows = new Dictionary<string, PlStored>(StringComparer.Ordinal);

        foreach (var customer in _store.Snapshot<CustomerEntity>())
        {
            rows[PlIds.Customer(customer.CustomerId.Value)] = new(null, customer.Name.Value);
        }

        foreach (var order in _store.Snapshot<OrderEntity>())
        {
            rows[PlIds.Order(order.OrderId.Value)] = new(
                PlIds.Customer(order.CustomerId.Value),
                order.Memo?.Value ?? "(null)"
            );
        }

        foreach (var line in _store.Snapshot<OrderLineEntity>())
        {
            rows[PlIds.Line(line.LineId.Value)] = new(
                PlIds.Order(line.OrderId.Value),
                line.ItemName.Value
            );
        }

        return Task.FromResult<IReadOnlyDictionary<string, PlStored>>(rows);
    }

    /// <inheritdoc/>
    protected override IPlList CreateList(char table, IReadOnlyList<string>? rows) =>
        table switch
        {
            'c' => Wrap(NewList<CustomerEditModel>(rows)),
            'o' => Wrap(NewList<OrderEditModel>(rows)),
            'l' => Wrap(NewList<OrderLineEditModel>(rows)),
            _ => throw new ArgumentOutOfRangeException(nameof(table), table, null),
        };

    /// <inheritdoc/>
    protected override IPlList LoadList(IReadOnlyList<string> rows)
    {
        var orders = EditModelOpQueryStore.Load(_store).SelectMany(customer => customer.Orders);

        if (PlIds.TableOf(rows[0]) == 'l')
        {
            var lines = new OrderLineMapper().CreateEditModels(
                orders
                    .SelectMany(order => order.OrderLines)
                    .Where(line => rows.Contains(PlIds.Line(line.LineId.Value)))
            );

            foreach (var line in lines)
            {
                Register(line);
            }

            return Wrap(lines);
        }

        var entities = orders.Where(order => rows.Contains(PlIds.Order(order.OrderId.Value)));
        var loaded = new OrderMapper().CreateEditModels(entities);

        foreach (var order in loaded)
        {
            Register(order);
        }

        return Wrap(loaded);
    }

    /// <inheritdoc/>
    protected override void CreateRow(string row, string? parent)
    {
        var (key, value) = (PlIds.KeyOf(row), PlOracle.SeedValue(row));

        switch (PlIds.TableOf(row))
        {
            case 'c':
                var customer = new CustomerMapper().CreateEditModel();
                customer.BindingCustomerId = key.ToString(CultureInfo.InvariantCulture);
                customer.BindingName = value;
                Register(customer);
                return;
            case 'o':
                Register(EditModelOpQueryWorld.NewOrder(key, value, PlIds.KeyOf(parent!)));
                return;
            default:
                Register(EditModelOpQueryWorld.NewLine(key, value, PlIds.KeyOf(parent!)));
                return;
        }
    }

    /// <inheritdoc/>
    protected override void CreateRowWithoutKey(string row, string parent)
    {
        var order = new OrderMapper().CreateEditModel();
        order.BindingCustomerId = PlIds.KeyOf(parent).ToString(CultureInfo.InvariantCulture);
        order.BindingMemo = PlOracle.SeedValue(row);
        _named[order] = row;
        Register(order);
    }

    /// <inheritdoc/>
    protected override void EditKey(string row, int key)
    {
        var (model, text) = (Model(row), key.ToString(CultureInfo.InvariantCulture));
        _named[model] = row;

        switch (model)
        {
            case CustomerEditModel customer:
                customer.BindingCustomerId = text;
                return;
            case OrderEditModel order:
                order.BindingOrderId = text;
                return;
            case OrderLineEditModel line:
                line.BindingLineId = text;
                return;
        }
    }

    /// <inheritdoc/>
    public override void ReloadRow(string row, PlLoad load)
    {
        var key = PlIds.KeyOf(row) + (load == PlLoad.Other ? 5000 : 0);
        var state = load == PlLoad.New ? RowState.Added : RowState.Unchanged;

        if (Model(row) is CustomerEditModel customer)
        {
            var entity = new CustomerEntity
            {
                CustomerId = CustomerIdValue.Create(key),
                Name = customer.Name!,
                RowState = state,
            };
            new CustomerMapper().ApplyToEditModel(entity, customer);
            return;
        }

        var order = (OrderEditModel)Model(row);
        new OrderMapper().ApplyToEditModel(
            new OrderEntity
            {
                OrderId = OrderIdValue.Create(key),
                CustomerId = order.CustomerId!,
                RowState = state,
            },
            order
        );
    }

    /// <inheritdoc/>
    protected override async Task SaveRowAsync(string row)
    {
        if (Model(row) is CustomerEditModel customer)
        {
            var entity = new CustomerMapper().CreateEntity(customer, includeRemoved: true);
            _saved = entity;
            await new InMemoryCustomerRepository(_store).SaveAsync(entity);
        }
        else
        {
            var entity = new OrderMapper().CreateEntity(
                (OrderEditModel)Model(row),
                includeRemoved: true
            );
            _saved = entity;
            await new InMemoryOrderRepository(_store).SaveAsync(entity);
        }
    }

    /// <inheritdoc/>
    protected override void AcceptSavedRow(string row)
    {
        switch (_saved)
        {
            case OrderEntity saved:
                new OrderMapper().AcceptSaved((OrderEditModel)Model(row), saved);
                return;
            case CustomerEntity saved when PlIds.Customer(saved.CustomerId.Value) == row:
                new CustomerMapper().AcceptSaved((CustomerEditModel)Model(row), saved);
                return;
        }

        var customers = _saved as IEnumerable<CustomerEntity> ?? [(CustomerEntity)_saved!];
        var order = customers
            .SelectMany(customer => customer.Orders)
            .Single(order => PlIds.Order(order.OrderId.Value) == row);
        new OrderMapper().AcceptSaved((OrderEditModel)Model(row), order);
    }

    /// <inheritdoc/>
    protected override void AssignList(string parent, string list)
    {
        if (Model(parent) is CustomerEditModel customer)
        {
            customer.Orders = ((PlList<OrderEditModel>)Lists[list]).Inner;
        }
        else
        {
            ((OrderEditModel)Model(parent)).OrderLines = (
                (PlList<OrderLineEditModel>)Lists[list]
            ).Inner;
        }
    }

    /// <inheritdoc/>
    protected override void AssignSingle(string parent, string? row) =>
        throw new NotSupportedException("3 階層の世界は単一の子を持たない");

    /// <inheritdoc/>
    protected override async Task SaveAsync()
    {
        if (Root == PlIds.Roots)
        {
            var entities = new CustomerMapper().CreateEntities(_customers, includeRemoved: true);
            _saved = entities;
            await new InMemoryCustomerRepository(_store).SaveAsync(entities);
        }
        else
        {
            await SaveRowAsync(Root);
        }
    }

    /// <inheritdoc/>
    protected override void BuildForSave() =>
        _ = new CustomerMapper().CreateEntity((CustomerEditModel)Model(Root), includeRemoved: true);

    /// <inheritdoc/>
    protected override void AcceptSaved()
    {
        switch (_saved)
        {
            case List<CustomerEntity> entities:
                new CustomerMapper().AcceptSaved(_customers, entities);
                return;
            case CustomerEntity customer:
                new CustomerMapper().AcceptSaved((CustomerEditModel)Model(Root), customer);
                return;
            default:
                new OrderMapper().AcceptSaved((OrderEditModel)Model(Root), (OrderEntity)_saved!);
                return;
        }
    }

    /// <inheritdoc/>
    protected override async Task SaveListAsync(string list)
    {
        switch (Lists[list])
        {
            case PlList<CustomerEditModel> rows:
                await SaveRowsAsync(
                    new CustomerMapper().CreateEntities(rows.Inner, includeRemoved: true),
                    entities => new InMemoryCustomerRepository(_store).SaveAsync(entities)
                );
                return;
            case PlList<OrderEditModel> rows:
                await SaveRowsAsync(
                    new OrderMapper().CreateEntities(rows.Inner, includeRemoved: true),
                    entities => new InMemoryOrderRepository(_store).SaveAsync(entities)
                );
                return;
            case PlList<OrderLineEditModel> rows:
                await SaveRowsAsync(
                    new OrderLineMapper().CreateEntities(rows.Inner, includeRemoved: true),
                    entities => new InMemoryOrderLineRepository(_store).SaveAsync(entities)
                );
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(list), list, null);
        }
    }

    /// <summary>組み立てた実体を控えて保存する（保存が断られても、控えは残る）</summary>
    private Task SaveRowsAsync<T>(List<T> entities, Func<List<T>, Task> save)
    {
        _saved = entities;
        return save(entities);
    }

    /// <inheritdoc/>
    protected override void AcceptList(string list)
    {
        switch (Lists[list])
        {
            case PlList<CustomerEditModel> rows:
                new CustomerMapper().AcceptSaved(rows.Inner, (List<CustomerEntity>)_saved!);
                return;
            case PlList<OrderEditModel> rows:
                new OrderMapper().AcceptSaved(rows.Inner, (List<OrderEntity>)_saved!);
                return;
            case PlList<OrderLineEditModel> rows:
                new OrderLineMapper().AcceptSaved(rows.Inner, (List<OrderLineEntity>)_saved!);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(list), list, null);
        }
    }

    /// <inheritdoc/>
    protected override void AcceptChanges(bool includeChildren)
    {
        if (Root == PlIds.Roots)
        {
            _customers.AcceptChanges(includeChildren);
        }
        else
        {
            Model(Root).AcceptChanges(includeChildren);
        }
    }

    /// <summary>最初の行の実体</summary>
    private static EntityBaseCore NewEntity(PlSeedRow seed)
    {
        var (key, value) = (PlIds.KeyOf(seed.Id), PlOracle.SeedValue(seed.Id));
        return PlIds.TableOf(seed.Id) switch
        {
            'c' => new CustomerEntity
            {
                CustomerId = CustomerIdValue.Create(key),
                Name = NameValue.Create(value),
            },
            'o' => new OrderEntity
            {
                OrderId = OrderIdValue.Create(key),
                CustomerId = CustomerIdValue.Create(PlIds.KeyOf(seed.Parent!)),
                Memo = MemoValue.Create(value),
                Amount = AmountValue.Create(key),
            },
            _ => new OrderLineEntity
            {
                LineId = LineIdValue.Create(key),
                OrderId = OrderIdValue.Create(PlIds.KeyOf(seed.Parent!)),
                ItemName = ItemNameValue.Create(value),
                Quantity = QuantityValue.Create(1),
            },
        };
    }

    /// <summary>行と、その下を登録する</summary>
    private void Register(EditModelBaseCore model)
    {
        var id = IdOf(model);

        switch (model)
        {
            case CustomerEditModel customer:
                Rows[id] = new PlRow(model, _ => { }, value => customer.BindingName = value);
                Lists[PlIds.ChildList('o', id)] = Wrap(customer.Orders);

                foreach (var order in customer.Orders)
                {
                    Register(order);
                }

                return;
            case OrderEditModel order:
                Rows[id] = new PlRow(
                    model,
                    key => order.BindingCustomerId = key,
                    value => order.BindingMemo = value
                );
                Lists[PlIds.ChildList('l', id)] = Wrap(order.OrderLines);

                foreach (var line in order.OrderLines)
                {
                    Register(line);
                }

                return;
            case OrderLineEditModel line:
                Rows[id] = new PlRow(
                    model,
                    key => line.BindingOrderId = key,
                    value => line.BindingItemName = value
                );
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(model), model, null);
        }
    }

    /// <summary>行の EditModel</summary>
    private EditModelBaseCore Model(string row) => ((PlRow)Rows[row]).Model;

    /// <summary>一覧を口に包む</summary>
    private PlList<T> Wrap<T>(EditModelCollection<T> list)
        where T : EditModelBaseCore => new(list, row => (T)Model(row), IdOf);

    /// <summary>一覧を作る</summary>
    private EditModelCollection<T> NewList<T>(IReadOnlyList<string>? rows)
        where T : EditModelBaseCore =>
        rows is null ? [] : new EditModelCollection<T>(rows.Select(row => (T)Model(row)));

    /// <summary>EditModel の行の Id</summary>
    private string IdOf(EditModelBaseCore model) =>
        model switch
        {
            _ when _named.TryGetValue(model, out var row) => row,
            CustomerEditModel customer => PlIds.Customer(customer.CustomerId!.Value),
            OrderEditModel order => PlIds.Order(order.OrderId!.Value),
            OrderLineEditModel line => PlIds.Line(line.LineId!.Value),
            _ => throw new ArgumentOutOfRangeException(nameof(model), model, null),
        };
}

/// <summary>一覧の口（フィクスチャの <see cref="EditModelCollection{T}"/> を、行の Id で操作する）</summary>
/// <param name="list">一覧</param>
/// <param name="rowOf">行の Id から EditModel を引く</param>
/// <param name="idOf">EditModel から行の Id を作る</param>
internal sealed class PlList<T>(
    EditModelCollection<T> list,
    Func<string, T> rowOf,
    Func<T, string> idOf
) : IPlList
    where T : EditModelBaseCore
{
    /// <summary>一覧</summary>
    public EditModelCollection<T> Inner => list;

    /// <inheritdoc/>
    public object Source => list;

    /// <inheritdoc/>
    public IReadOnlyList<string> Rows => [.. list.Select(idOf)];

    /// <inheritdoc/>
    public IReadOnlyList<string> RemovedRows => [.. list.RemovedItems.Select(idOf)];

    /// <inheritdoc/>
    public bool HasChanges => list.HasChanges;

    /// <inheritdoc/>
    public void Add(string row) => list.Add(rowOf(row));

    /// <inheritdoc/>
    public void AddRange(IReadOnlyList<string> rows) => list.AddRange(rows.Select(rowOf));

    /// <inheritdoc/>
    public void InsertRange(IReadOnlyList<string> rows) => list.InsertRange(0, rows.Select(rowOf));

    /// <inheritdoc/>
    public void SetItem(string old, string row) => list[list.IndexOf(rowOf(old))] = rowOf(row);

    /// <inheritdoc/>
    public void Remove(string row) => list.Remove(rowOf(row));

    /// <inheritdoc/>
    public void RemoveRange(string first, int count) =>
        list.RemoveRange(list.IndexOf(rowOf(first)), count);

    /// <inheritdoc/>
    public void RemoveAll() => list.RemoveAll();

    /// <inheritdoc/>
    public void Clear() => list.Clear();

    /// <inheritdoc/>
    public void AcceptRemoved() => list.AcceptRemoved();
}

/// <summary>行の口</summary>
/// <param name="model">EditModel</param>
/// <param name="setForeignKey">外部キーの入力</param>
/// <param name="edit">比べる列の入力</param>
internal sealed class PlRow(
    EditModelBaseCore model,
    Action<string> setForeignKey,
    Action<string> edit
) : IPlRow
{
    /// <summary>EditModel</summary>
    public EditModelBaseCore Model => model;

    /// <inheritdoc/>
    public object Source => model;

    /// <inheritdoc/>
    public string State => model.RowState.ToString();

    /// <inheritdoc/>
    public void RemoveFromParent() => model.RemoveFromParent();

    /// <inheritdoc/>
    public void MarkRemoved() => model.MarkRemoved();

    /// <inheritdoc/>
    public void MarkAdded() => model.MarkAdded();

    /// <inheritdoc/>
    public void MarkUnchanged() => model.MarkUnchanged();

    /// <inheritdoc/>
    public void AssignState(string state) => model.RowState = Enum.Parse<RowState>(state);

    /// <inheritdoc/>
    public void BeginEdit() => model.BeginEdit();

    /// <inheritdoc/>
    public void CancelEdit() => model.CancelEdit();

    /// <inheritdoc/>
    public void AcceptChanges(bool includeChildren) => model.AcceptChanges(includeChildren);

    /// <inheritdoc/>
    public void SetForeignKey(int parentKey) =>
        setForeignKey(parentKey.ToString(CultureInfo.InvariantCulture));

    /// <inheritdoc/>
    public void Edit(string value) => edit(value);
}
