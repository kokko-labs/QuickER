using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedFixture;

namespace QuickER.Tests.GeneratedInMemoryFixture;

/// <summary>EditModel の居場所の列の、単一の子を持つ世界（<c>InMemoryFixture.g.cs</c> の customers → orders・customer_profiles・インメモリ）</summary>
/// <remarks>根は、顧客の一覧か、顧客 1 つ。</remarks>
internal sealed class PlSingleChildWorld : PlWorld
{
    private readonly InMemoryDataStore _store = new();
    private readonly CustomerMapper _mapper = new();
    private readonly EditModelCollection<CustomerEditModel> _customers;
    private object? _saved;

    /// <summary>世界を作る</summary>
    /// <param name="root">保存する根</param>
    public PlSingleChildWorld(string root)
        : base(root)
    {
        foreach (var seed in PlSeeds.Of(PlWorldKind.SingleChild))
        {
            var entity = NewEntity(seed);
            entity.MarkAdded();
            _store.Put(entity);
        }

        _customers = _mapper.CreateEditModels(Load());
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
                    rows.Add(PlIds.Customer(customer.CustomerId));
                    Walk(customer.Orders);
                    Walk(customer.CustomerProfile);
                    return;
                case OrderEntity order:
                    rows.Add(PlIds.Order(order.OrderId));
                    return;
                case CustomerProfileEntity profile:
                    rows.Add(PlIds.Profile(profile.ProfileId));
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
        var roots = Root == PlIds.Roots ? _customers.ToList() : [(CustomerEditModel)Model(Root)];

        foreach (var customer in roots)
        {
            var id = IdOf(customer);
            result.Add((id, null, false));
            result.AddRange(
                customer.Orders.Select(order => (IdOf(order), (string?)id, customer.IsRemoved))
            );

            if (customer.CustomerProfile is { } profile)
            {
                result.Add((IdOf(profile), id, customer.IsRemoved));
            }
        }

        return result;
    }

    /// <inheritdoc/>
    public override Task<IReadOnlyDictionary<string, PlStored>> ReadStoreAsync()
    {
        var rows = new Dictionary<string, PlStored>(StringComparer.Ordinal);

        foreach (var customer in _store.Snapshot<CustomerEntity>())
        {
            rows[PlIds.Customer(customer.CustomerId)] = new(null, customer.Name ?? "(null)");
        }

        foreach (var order in _store.Snapshot<OrderEntity>())
        {
            rows[PlIds.Order(order.OrderId)] = new(
                PlIds.Customer(order.CustomerId),
                PlOracle.SeedValue(PlIds.Order(order.OrderId))
            );
        }

        foreach (var profile in _store.Snapshot<CustomerProfileEntity>())
        {
            rows[PlIds.Profile(profile.ProfileId)] = new(
                PlIds.Customer(profile.CustomerId),
                profile.Bio ?? "(null)"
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
            'p' => Wrap(NewList<CustomerProfileEditModel>(rows)),
            _ => throw new ArgumentOutOfRangeException(nameof(table), table, null),
        };

    /// <inheritdoc/>
    protected override IPlList LoadList(IReadOnlyList<string> rows) =>
        throw new NotSupportedException("読み直した一覧は 3 階層の世界だけが作る");

    /// <inheritdoc/>
    protected override void CreateRow(string row, string? parent)
    {
        var key = PlIds.KeyOf(row).ToString(CultureInfo.InvariantCulture);
        var value = PlOracle.SeedValue(row);

        if (PlIds.TableOf(row) == 'c')
        {
            var customer = _mapper.CreateEditModel();
            customer.BindingCustomerId = key;
            customer.BindingName = value;
            Register(customer);
            return;
        }

        var profile = new CustomerProfileMapper().CreateEditModel();
        profile.BindingProfileId = key;
        profile.BindingCustomerId = PlIds.KeyOf(parent!).ToString(CultureInfo.InvariantCulture);
        profile.BindingBio = value;
        Register(profile);
    }

    /// <inheritdoc/>
    protected override void AssignList(string parent, string list) =>
        ((CustomerEditModel)Model(parent)).Orders = ((PlList<OrderEditModel>)Lists[list]).Inner;

    /// <inheritdoc/>
    protected override void AssignSingle(string parent, string? row) =>
        ((CustomerEditModel)Model(parent)).CustomerProfile = row is null
            ? null
            : (CustomerProfileEditModel)Model(row);

    /// <inheritdoc/>
    protected override async Task SaveAsync()
    {
        if (Root == PlIds.Roots)
        {
            var entities = _mapper.CreateEntities(_customers, includeRemoved: true);
            _saved = entities;
            await new InMemoryCustomerRepository(_store).SaveAsync(entities);
        }
        else
        {
            var entity = _mapper.CreateEntity((CustomerEditModel)Model(Root), includeRemoved: true);
            _saved = entity;
            await new InMemoryCustomerRepository(_store).SaveAsync(entity);
        }
    }

    /// <inheritdoc/>
    protected override void AcceptSaved()
    {
        if (_saved is List<CustomerEntity> entities)
        {
            _mapper.AcceptSaved(_customers, entities);
        }
        else
        {
            _mapper.AcceptSaved((CustomerEditModel)Model(Root), (CustomerEntity)_saved!);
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
            case PlList<CustomerProfileEditModel> rows:
                await SaveRowsAsync(
                    new CustomerProfileMapper().CreateEntities(rows.Inner, includeRemoved: true),
                    entities => new InMemoryCustomerProfileRepository(_store).SaveAsync(entities)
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
            case PlList<CustomerProfileEditModel> rows:
                new CustomerProfileMapper().AcceptSaved(
                    rows.Inner,
                    (List<CustomerProfileEntity>)_saved!
                );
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
            'c' => new CustomerEntity { CustomerId = key, Name = value },
            'o' => new OrderEntity
            {
                OrderId = key,
                CustomerId = PlIds.KeyOf(seed.Parent!),
                Amount = key,
            },
            _ => new CustomerProfileEntity
            {
                ProfileId = key,
                CustomerId = PlIds.KeyOf(seed.Parent!),
                Bio = value,
            },
        };
    }

    /// <summary>店から顧客のグラフを読み、全部を Unchanged にする</summary>
    private List<CustomerEntity> Load()
    {
        var customers = _store
            .Snapshot<CustomerEntity>()
            .OrderBy(customer => customer.CustomerId)
            .ToList();

        foreach (var customer in customers)
        {
            foreach (
                var order in _store
                    .Snapshot<OrderEntity>()
                    .Where(order => order.CustomerId == customer.CustomerId)
            )
            {
                customer.Orders.Add(order);
                order.MarkUnchanged();
            }

            customer.CustomerProfile = _store
                .Snapshot<CustomerProfileEntity>()
                .SingleOrDefault(profile => profile.CustomerId == customer.CustomerId);
            customer.CustomerProfile?.MarkUnchanged();
            customer.MarkUnchanged();
        }

        return customers;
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

                if (customer.CustomerProfile is { } child)
                {
                    Register(child);
                }

                return;
            case OrderEditModel order:
                Rows[id] = new PlRow(
                    model,
                    key => order.BindingCustomerId = key,
                    _ => throw new NotSupportedException("この世界の注文は編集しない")
                );
                return;
            case CustomerProfileEditModel profile:
                Rows[id] = new PlRow(
                    model,
                    key => profile.BindingCustomerId = key,
                    value => profile.BindingBio = value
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
    private static string IdOf(EditModelBaseCore model) =>
        model switch
        {
            CustomerEditModel customer => PlIds.Customer(customer.CustomerId!.Value),
            OrderEditModel order => PlIds.Order(order.OrderId!.Value),
            CustomerProfileEditModel profile => PlIds.Profile(profile.ProfileId!.Value),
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
