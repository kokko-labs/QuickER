using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedFixture;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// EditModel の操作の列の 3 階層の世界（<c>QueryFixture.g.cs</c> の customers → orders → order_lines・インメモリ）。対象は注文か明細か根の顧客
/// </summary>
/// <remarks>
/// 最初の行は顧客 1・注文 100（明細 1000・1001）と 101。新しい対象は段 1 の前に足す（注文は顧客の、明細は注文 100 の子）。
/// </remarks>
internal sealed class EditModelOpQueryWorld : IEditModelOpWorld
{
    /// <summary>BeginEdit と CancelEdit の間に入れる値（取り消されるので保存に出ない）</summary>
    private const string CancelledValue = "cancelled";

    private readonly InMemoryDataStore _store = new();
    private readonly CustomerMapper _mapper = new();
    private readonly CustomerEditModel _root;
    private readonly OrderEditModel _order;
    private readonly OrderEditModel? _targetOrder;
    private readonly OrderLineEditModel? _targetLine;

    /// <summary>対象の明細が属する注文（注文 100。もう一方の親へ移す手が注文 100 と 101 の間で付け替える）</summary>
    private OrderEditModel _lineOrder;

    /// <summary>世界を作る</summary>
    /// <param name="targetTable">対象の表（注文・明細・顧客＝根）</param>
    /// <param name="newTarget">対象が新しい行か（根の対象は保存済みだけ）</param>
    public EditModelOpQueryWorld(string targetTable, bool newTarget)
    {
        EditModelOpQueryStore.Seed(_store);
        _root = _mapper.CreateEditModel(EditModelOpQueryStore.Load(_store).Single());
        _order = _root.Orders.Single(order => order.OrderId!.Value == 100);
        _lineOrder = _order;

        if (targetTable == EditModelOpGroups.Customers)
        {
            if (newTarget)
            {
                throw new ArgumentException("根の対象は保存済みの行だけ", nameof(newTarget));
            }
        }
        else if (targetTable == EditModelOpGroups.Lines)
        {
            _targetLine = newTarget
                ? NewLine(EditModelOpGroups.NewKey, "n900", orderKey: 100)
                : _order.OrderLines.Single(line => line.LineId!.Value == 1000);

            if (newTarget)
            {
                _order.OrderLines.Add(_targetLine);
            }
        }
        else
        {
            _targetOrder = newTarget ? NewOrder(EditModelOpGroups.NewKey, "n900") : _order;

            if (newTarget)
            {
                _root.Orders.Add(_targetOrder);
            }

            // 対象の注文の金額は行を昇格させない列（段 2 の昇格させない列の編集だけが確定値を変える）
            _targetOrder.UnpromotedProperties = [nameof(OrderEditModel.Amount)];
        }
    }

    /// <inheritdoc/>
    public IEnumerable<(string Name, object Item)> Subjects =>
        [
            ("根", _root),
            ("注文", _order),
            ("対象", (object?)_targetLine ?? (object?)_targetOrder ?? _root),
        ];

    /// <inheritdoc/>
    public void Apply(EmStep step)
    {
        // 孫の群の親を外す手と、根の群の注文 100 を外す手は、どちらも根のコレクションから注文 100 を外す
        if (step.Move is EmMove.RemoveParent or EmMove.RemoveChild)
        {
            _root.Orders.Remove(_order);
            return;
        }

        if (step.Move is EmMove.MoveToOtherParent or EmMove.AddToOtherParentThenRemove)
        {
            MoveLine(step.Value!, addFirst: step.Move == EmMove.AddToOtherParentThenRemove);
            return;
        }

        if (_targetLine is null && _targetOrder is null)
        {
            ApplyToRoot(step);
        }
        else if (_targetLine is not null)
        {
            EditModelOpCollection.Apply(
                _lineOrder.OrderLines,
                _targetLine,
                step,
                (line, value) => line.BindingItemName = value,
                (line, value) => line.BindingQuantity = value,
                key =>
                    NewLine(
                        key,
                        "f" + key.ToString(CultureInfo.InvariantCulture),
                        _lineOrder.OrderId!.Value
                    )
            );
        }
        else
        {
            EditModelOpCollection.Apply(
                _root.Orders,
                _targetOrder!,
                step,
                (order, value) => order.BindingMemo = value,
                (order, value) => order.BindingAmount = value,
                key => NewOrder(key, "f" + key.ToString(CultureInfo.InvariantCulture))
            );
        }
    }

    /// <inheritdoc/>
    /// <remarks>入力の列は、注文が金額・明細が数量・根の顧客が残高。</remarks>
    public EmInputObservation ObserveInput()
    {
        if (_targetLine is not null)
        {
            return EmInputObservation.Of(
                _targetLine,
                nameof(OrderLineEditModel.BindingQuantity),
                _targetLine.BindingQuantity,
                _targetLine.Quantity?.Value,
                _targetLine.RowState
            );
        }

        if (_targetOrder is not null)
        {
            return EmInputObservation.Of(
                _targetOrder,
                nameof(OrderEditModel.BindingAmount),
                _targetOrder.BindingAmount,
                _targetOrder.Amount?.Value,
                _targetOrder.RowState
            );
        }

        return EmInputObservation.Of(
            _root,
            nameof(CustomerEditModel.BindingBalance),
            _root.BindingBalance,
            _root.Balance?.Value,
            _root.RowState
        );
    }

    /// <summary>
    /// 対象の明細を、もう一方の注文へ移す（一覧にあれば外し、開いている行の編集を確定し、外部キーを直して移した先へ Add する）
    /// </summary>
    /// <param name="orderKey">移した先の注文のキー</param>
    /// <param name="addFirst">移した先へ足してから外すか</param>
    private void MoveLine(string orderKey, bool addFirst)
    {
        var line = _targetLine!;
        var left = _lineOrder;

        if (!addFirst)
        {
            left.OrderLines.Remove(line);
        }

        line.EndEdit();
        line.BindingOrderId = orderKey;
        _lineOrder = ReferenceEquals(_lineOrder, _order)
            ? _root.Orders.Single(order => order.OrderId!.Value == 101)
            : _order;
        _lineOrder.OrderLines.Add(line);

        if (addFirst)
        {
            left.OrderLines.Remove(line);
        }
    }

    /// <summary>根の顧客へ手を当てる（根の語彙：編集・削除の印・行の編集）</summary>
    private void ApplyToRoot(EmStep step)
    {
        switch (step.Move)
        {
            case EmMove.Edit:
                _root.BindingName = step.Value!;
                return;
            case EmMove.EditUnconvertible:
                _root.BindingBalance = step.Value!;
                return;
            case EmMove.MarkRemoved:
                _root.MarkRemoved();
                return;
            case EmMove.BeginEditCancel:
                _root.BeginEdit();
                _root.BindingName = CancelledValue;
                _root.CancelEdit();
                return;
            case EmMove.BeginMark:
                _root.BeginEdit();
                _root.MarkRemoved();
                return;
            case EmMove.CancelEdit:
                _root.CancelEdit();
                return;
            case EmMove.MarkTargetAdded:
                _root.MarkAdded();
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(step), step.Move, null);
        }
    }

    /// <inheritdoc/>
    public string TargetKeyInput
    {
        get =>
            _targetLine?.BindingLineId ?? _targetOrder?.BindingOrderId ?? _root.BindingCustomerId;
        set
        {
            if (_targetLine is not null)
            {
                _targetLine.BindingLineId = value;
            }
            else if (_targetOrder is not null)
            {
                _targetOrder.BindingOrderId = value;
            }
            else
            {
                _root.BindingCustomerId = value;
            }
        }
    }

    /// <inheritdoc/>
    public object BuildForSave() => _mapper.CreateEntity(_root, includeRemoved: true);

    /// <inheritdoc/>
    public void BuildForDisplay() => _mapper.CreateEntity(_root, includeRemoved: false);

    /// <inheritdoc/>
    public Task SaveAsync(object graph) =>
        new InMemoryCustomerRepository(_store).SaveAsync((CustomerEntity)graph);

    /// <inheritdoc/>
    public Task SaveFailingAsync(object graph, bool rejected) =>
        FailingSave.RunAsync(
            rejected,
            options =>
                new InMemoryCustomerRepository(
                    _store,
                    new SaveHookRegistry()
                        .Add(new ThrowingHook<CustomerEntity>(rejected))
                        .Add(new ThrowingHook<OrderEntity>(rejected))
                        .Add(new ThrowingHook<OrderLineEntity>(rejected))
                ).SaveAsync((CustomerEntity)graph, options)
        );

    /// <inheritdoc/>
    public Task SaveSkippingDeletesAsync(object graph) =>
        new InMemoryCustomerRepository(
            _store,
            new SaveHookRegistry()
                .Add(new SkippingDeleteHook<CustomerEntity>())
                .Add(new SkippingDeleteHook<OrderEntity>())
                .Add(new SkippingDeleteHook<OrderLineEntity>())
        ).SaveAsync((CustomerEntity)graph);

    /// <inheritdoc/>
    public IReadOnlyList<(string Table, int Key)> DeletionsIn(object graph)
    {
        var customer = (CustomerEntity)graph;
        var deletions = new List<(string Table, int Key)>();

        if (customer.IsRemoved)
        {
            deletions.Add((EditModelOpGroups.Customers, customer.CustomerId.Value));
        }

        foreach (var order in customer.Orders)
        {
            if (order.IsRemoved)
            {
                deletions.Add((EditModelOpGroups.Orders, order.OrderId.Value));
            }

            deletions.AddRange(
                order
                    .OrderLines.Where(line => line.IsRemoved)
                    .Select(line => (EditModelOpGroups.Lines, line.LineId.Value))
            );
        }

        return deletions;
    }

    /// <inheritdoc/>
    public void AcceptSaved(object graph, bool deletionsSkipped) =>
        _mapper.AcceptSaved(_root, (CustomerEntity)graph, deletionsSkipped);

    /// <inheritdoc/>
    public void AcceptChanges() => _root.AcceptChanges();

    /// <inheritdoc/>
    public void Restore(EmRestore restore)
    {
        switch (restore)
        {
            case EmRestore.None:
                return;
            case EmRestore.Parent:
                _root.Orders.Add(_order);
                return;
            case EmRestore.Target when _targetLine is not null:
                _lineOrder.OrderLines.Add(_targetLine);
                return;
            case EmRestore.Target:
                _root.Orders.Add(_targetOrder!);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(restore), restore, null);
        }
    }

    /// <inheritdoc/>
    public Task<IReadOnlyDictionary<string, IReadOnlyDictionary<int, string>>> ReadStoreAsync() =>
        EditModelOpQueryStore.ReadAsync(_store);

    /// <inheritdoc/>
    public Task<IReadOnlyDictionary<string, string?>> ReadParentsAsync() =>
        EditModelOpQueryStore.ReadParentsAsync(_store);

    /// <inheritdoc/>
    public bool HasGraphChanges() => _root.HasGraphChanges();

    /// <inheritdoc/>
    public IReadOnlyList<(string Table, int Key, bool IsRemoved)> RemovedItems()
    {
        var result = _root
            .Orders.RemovedItems.Select(order =>
                (EditModelOpGroups.Orders, order.OrderId!.Value, order.IsRemoved)
            )
            .ToList();
        var orders = _root
            .Orders.Concat(_root.Orders.RemovedItems)
            .Append(_order)
            .Distinct(ReferenceEqualityComparer.Instance)
            .Cast<OrderEditModel>();

        foreach (var order in orders)
        {
            result.AddRange(
                order.OrderLines.RemovedItems.Select(line =>
                    (EditModelOpGroups.Lines, line.LineId!.Value, line.IsRemoved)
                )
            );
        }

        return result;
    }

    /// <inheritdoc/>
    public IReadOnlyList<(string Table, int Key, bool Unchanged)> LiveRows()
    {
        var result = new List<(string Table, int Key, bool Unchanged)>();

        if (_root.IsRemoved)
        {
            return result;
        }

        result.Add((EditModelOpGroups.Customers, _root.CustomerId!.Value, !_root.HasChanges));

        foreach (var order in _root.Orders.Where(order => !order.IsRemoved))
        {
            result.Add((EditModelOpGroups.Orders, order.OrderId!.Value, !order.HasChanges));
            result.AddRange(
                order
                    .OrderLines.Where(line => !line.IsRemoved)
                    .Select(line => (EditModelOpGroups.Lines, line.LineId!.Value, !line.HasChanges))
            );
        }

        return result;
    }

    /// <summary>新しい注文の EditModel（金額はキーと同じ＝顧客と金額の一意制約が重ならない）</summary>
    internal static OrderEditModel NewOrder(int key, string memo, int customerKey = 1)
    {
        var order = new OrderMapper().CreateEditModel();
        var text = key.ToString(CultureInfo.InvariantCulture);
        order.BindingOrderId = text;
        order.BindingCustomerId = customerKey.ToString(CultureInfo.InvariantCulture);
        order.BindingAmount = text;
        order.BindingMemo = memo;
        return order;
    }

    /// <summary>新しい明細の EditModel</summary>
    internal static OrderLineEditModel NewLine(int key, string itemName, int orderKey)
    {
        var line = new OrderLineMapper().CreateEditModel();
        line.BindingLineId = key.ToString(CultureInfo.InvariantCulture);
        line.BindingOrderId = orderKey.ToString(CultureInfo.InvariantCulture);
        line.BindingItemName = itemName;
        line.BindingQuantity = "1";
        return line;
    }
}

/// <summary>
/// EditModel の操作の列の、根のコレクションの 3 階層の世界（<c>QueryFixture.g.cs</c> の customers → orders → order_lines・インメモリ）。
/// 対象は根のコレクションの要素の顧客で、Mapper の <c>CreateEditModels</c>・<c>CreateEntities</c>・コレクションの <c>AcceptSaved</c> で扱う
/// </summary>
/// <remarks>
/// 最初の行は 3 階層の世界と同じ顧客 1・注文 100〔明細 1000・1001〕と 101 に、子の無い顧客 2 を足したもの。子孫への手は注文 100 と
/// 明細 1000 に当てる。新しい対象の群は、保存していない顧客 900・注文 900・明細 900 を段 1 の前に足して対象にする。
/// </remarks>
internal sealed class EditModelOpCustomerListWorld : IEditModelOpWorld
{
    private readonly InMemoryDataStore _store = new();
    private readonly CustomerMapper _mapper = new();
    private readonly EditModelCollection<CustomerEditModel> _customers;
    private readonly CustomerEditModel _customer;
    private readonly OrderEditModel _order;
    private readonly OrderLineEditModel _line;

    /// <summary>世界を作る</summary>
    /// <param name="newTarget">対象が新しい顧客か</param>
    public EditModelOpCustomerListWorld(bool newTarget)
    {
        EditModelOpQueryStore.Seed(_store, withSecondCustomer: true);
        _customers = _mapper.CreateEditModels(EditModelOpQueryStore.Load(_store));

        if (newTarget)
        {
            const int key = EditModelOpGroups.NewKey;
            _customer = NewCustomer(key, "n900");
            _order = EditModelOpQueryWorld.NewOrder(key, "n900", customerKey: key);
            _line = EditModelOpQueryWorld.NewLine(key, "n900", orderKey: key);
            _order.OrderLines.Add(_line);
            _customer.Orders.Add(_order);
            _customers.Add(_customer);
            return;
        }

        _customer = _customers.Single(customer => customer.CustomerId!.Value == 1);
        _order = _customer.Orders.Single(order => order.OrderId!.Value == 100);
        _line = _order.OrderLines.Single(line => line.LineId!.Value == 1000);
    }

    /// <inheritdoc/>
    public bool RefusesStaleAccept => false;

    /// <inheritdoc/>
    public IEnumerable<(string Name, object Item)> Subjects =>
        [("根", _customers), ("対象", _customer), ("注文", _order), ("明細", _line)];

    /// <inheritdoc/>
    public void Apply(EmStep step)
    {
        switch (step.Move)
        {
            case EmMove.MarkChildRemoved:
                _order.MarkRemoved();
                return;
            case EmMove.MarkChildAndGrandchildRemoved:
                _order.MarkRemoved();
                _line.MarkRemoved();
                return;
            case EmMove.MarkChildAdded:
                _order.MarkAdded();
                return;
            case EmMove.RemoveChild:
                _customer.Orders.Remove(_order);
                return;
            default:
                EditModelOpCollection.Apply(
                    _customers,
                    _customer,
                    step,
                    (customer, value) => customer.BindingName = value,
                    (customer, value) => customer.BindingBalance = value,
                    key => NewCustomer(key, "f" + key.ToString(CultureInfo.InvariantCulture))
                );
                return;
        }
    }

    /// <inheritdoc/>
    /// <remarks>入力の列は顧客の残高。</remarks>
    public EmInputObservation ObserveInput() =>
        EmInputObservation.Of(
            _customer,
            nameof(CustomerEditModel.BindingBalance),
            _customer.BindingBalance,
            _customer.Balance?.Value,
            _customer.RowState
        );

    /// <inheritdoc/>
    public string TargetKeyInput
    {
        get => _customer.BindingCustomerId;
        set => _customer.BindingCustomerId = value;
    }

    /// <inheritdoc/>
    public object BuildForSave() => _mapper.CreateEntities(_customers, includeRemoved: true);

    /// <inheritdoc/>
    public void BuildForDisplay() => _mapper.CreateEntities(_customers, includeRemoved: false);

    /// <inheritdoc/>
    public Task SaveAsync(object graph) =>
        new InMemoryCustomerRepository(_store).SaveAsync((List<CustomerEntity>)graph);

    /// <inheritdoc/>
    public Task SaveFailingAsync(object graph, bool rejected) =>
        FailingSave.RunAsync(
            rejected,
            options =>
                new InMemoryCustomerRepository(
                    _store,
                    new SaveHookRegistry()
                        .Add(new ThrowingHook<CustomerEntity>(rejected))
                        .Add(new ThrowingHook<OrderEntity>(rejected))
                        .Add(new ThrowingHook<OrderLineEntity>(rejected))
                ).SaveAsync((List<CustomerEntity>)graph, options)
        );

    /// <inheritdoc/>
    public Task SaveSkippingDeletesAsync(object graph) =>
        new InMemoryCustomerRepository(
            _store,
            new SaveHookRegistry()
                .Add(new SkippingDeleteHook<CustomerEntity>())
                .Add(new SkippingDeleteHook<OrderEntity>())
                .Add(new SkippingDeleteHook<OrderLineEntity>())
        ).SaveAsync((List<CustomerEntity>)graph);

    /// <inheritdoc/>
    public IReadOnlyList<(string Table, int Key)> DeletionsIn(object graph)
    {
        var deletions = new List<(string Table, int Key)>();

        foreach (var customer in (List<CustomerEntity>)graph)
        {
            if (customer.IsRemoved)
            {
                deletions.Add((EditModelOpGroups.Customers, customer.CustomerId.Value));
            }

            foreach (var order in customer.Orders)
            {
                if (order.IsRemoved)
                {
                    deletions.Add((EditModelOpGroups.Orders, order.OrderId.Value));
                }

                deletions.AddRange(
                    order
                        .OrderLines.Where(line => line.IsRemoved)
                        .Select(line => (EditModelOpGroups.Lines, line.LineId.Value))
                );
            }
        }

        return deletions;
    }

    /// <inheritdoc/>
    /// <remarks>削除を飛ばす保存のフックはどの削除も飛ばすので、削除を飛ばした保存の受け入れはどの実体の削除も飛ばしたと渡す。</remarks>
    public void AcceptSaved(object graph, bool deletionsSkipped) =>
        _mapper.AcceptSaved(
            _customers,
            (List<CustomerEntity>)graph,
            deletionsSkipped ? static _ => true : null
        );

    /// <inheritdoc/>
    public (object Others, object Target) SplitByTarget(object graph)
    {
        var key = _customer.CustomerId!.Value;
        var byTarget = ((List<CustomerEntity>)graph).ToLookup(customer =>
            customer.CustomerId.Value == key
        );
        return (byTarget[false].ToList(), byTarget[true].ToList());
    }

    /// <inheritdoc/>
    public void AcceptChanges() => _customers.AcceptChanges();

    /// <inheritdoc/>
    public void Restore(EmRestore restore)
    {
        switch (restore)
        {
            case EmRestore.None:
                return;
            case EmRestore.Target:
                _customers.Add(_customer);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(restore), restore, null);
        }
    }

    /// <inheritdoc/>
    public Task<IReadOnlyDictionary<string, IReadOnlyDictionary<int, string>>> ReadStoreAsync() =>
        EditModelOpQueryStore.ReadAsync(_store);

    /// <inheritdoc/>
    public Task<IReadOnlyDictionary<string, string?>> ReadParentsAsync() =>
        EditModelOpQueryStore.ReadParentsAsync(_store);

    /// <inheritdoc/>
    /// <remarks>根のコレクションの <c>HasChanges</c>（削除の追跡か、要素の HasGraphChanges）。</remarks>
    public bool HasGraphChanges() => _customers.HasChanges;

    /// <inheritdoc/>
    public IReadOnlyList<(string Table, int Key, bool IsRemoved)> RemovedItems()
    {
        var result = _customers
            .RemovedItems.Select(customer =>
                (EditModelOpGroups.Customers, customer.CustomerId!.Value, customer.IsRemoved)
            )
            .ToList();
        var customers = _customers
            .Concat(_customers.RemovedItems)
            .Append(_customer)
            .Distinct(ReferenceEqualityComparer.Instance)
            .Cast<CustomerEditModel>()
            .ToList();

        foreach (var customer in customers)
        {
            result.AddRange(
                customer.Orders.RemovedItems.Select(order =>
                    (EditModelOpGroups.Orders, order.OrderId!.Value, order.IsRemoved)
                )
            );
        }

        var orders = customers
            .SelectMany(customer => customer.Orders.Concat(customer.Orders.RemovedItems))
            .Append(_order)
            .Distinct(ReferenceEqualityComparer.Instance)
            .Cast<OrderEditModel>();

        foreach (var order in orders)
        {
            result.AddRange(
                order.OrderLines.RemovedItems.Select(line =>
                    (EditModelOpGroups.Lines, line.LineId!.Value, line.IsRemoved)
                )
            );
        }

        return result;
    }

    /// <inheritdoc/>
    public IReadOnlyList<(string Table, int Key, bool Unchanged)> LiveRows()
    {
        var result = new List<(string Table, int Key, bool Unchanged)>();

        foreach (var customer in _customers.Where(customer => !customer.IsRemoved))
        {
            result.Add(
                (EditModelOpGroups.Customers, customer.CustomerId!.Value, !customer.HasChanges)
            );

            foreach (var order in customer.Orders.Where(order => !order.IsRemoved))
            {
                result.Add((EditModelOpGroups.Orders, order.OrderId!.Value, !order.HasChanges));
                result.AddRange(
                    order
                        .OrderLines.Where(line => !line.IsRemoved)
                        .Select(line =>
                            (EditModelOpGroups.Lines, line.LineId!.Value, !line.HasChanges)
                        )
                );
            }
        }

        return result;
    }

    /// <summary>新しい顧客の EditModel</summary>
    private static CustomerEditModel NewCustomer(int key, string name)
    {
        var customer = new CustomerMapper().CreateEditModel();
        customer.BindingCustomerId = key.ToString(CultureInfo.InvariantCulture);
        customer.BindingName = name;
        return customer;
    }
}

/// <summary>EditModel の操作の列の 3 階層の世界のストア（最初の行の書き込み・読み込み・読み直し。2 つの世界で共有する）</summary>
internal static class EditModelOpQueryStore
{
    /// <summary>最初の行をストアへ書く（顧客 1・注文 100〔明細 1000・1001〕と 101）</summary>
    /// <param name="store">ストア</param>
    /// <param name="withSecondCustomer">子の無い顧客 2 を足すか（根のコレクションの世界）</param>
    public static void Seed(InMemoryDataStore store, bool withSecondCustomer = false)
    {
        if (withSecondCustomer)
        {
            Put(
                store,
                new CustomerEntity
                {
                    CustomerId = CustomerIdValue.Create(2),
                    Name = NameValue.Create("s2"),
                }
            );
        }

        Put(
            store,
            new CustomerEntity
            {
                CustomerId = CustomerIdValue.Create(1),
                Name = NameValue.Create("s1"),
            }
        );

        foreach (var key in new[] { 100, 101 })
        {
            Put(
                store,
                new OrderEntity
                {
                    OrderId = OrderIdValue.Create(key),
                    CustomerId = CustomerIdValue.Create(1),
                    Memo = MemoValue.Create("s" + key.ToString(CultureInfo.InvariantCulture)),
                    Amount = AmountValue.Create(key),
                }
            );
        }

        foreach (var key in new[] { 1000, 1001 })
        {
            Put(
                store,
                new OrderLineEntity
                {
                    LineId = LineIdValue.Create(key),
                    OrderId = OrderIdValue.Create(100),
                    ItemName = ItemNameValue.Create(
                        "s" + key.ToString(CultureInfo.InvariantCulture)
                    ),
                    Quantity = QuantityValue.Create(1),
                }
            );
        }
    }

    /// <summary>ストアから顧客のグラフをキーの順に読み、全部を Unchanged にする</summary>
    /// <param name="store">ストア</param>
    public static List<CustomerEntity> Load(InMemoryDataStore store)
    {
        var customers = store
            .Snapshot<CustomerEntity>()
            .OrderBy(customer => customer.CustomerId.Value)
            .ToList();
        var lines = store.Snapshot<OrderLineEntity>();

        foreach (var order in store.Snapshot<OrderEntity>().OrderBy(order => order.OrderId.Value))
        {
            foreach (
                var line in lines
                    .Where(line => line.OrderId.Value == order.OrderId.Value)
                    .OrderBy(line => line.LineId.Value)
            )
            {
                order.OrderLines.Add(line);
                line.MarkUnchanged();
            }

            customers
                .Single(customer => customer.CustomerId.Value == order.CustomerId.Value)
                .Orders.Add(order);
            order.MarkUnchanged();
        }

        foreach (var customer in customers)
        {
            customer.MarkUnchanged();
        }

        return customers;
    }

    /// <summary>世界の全部の表を Repository の GetAll で読む（表 → キー → 値。明細の値には注文のキーを添える）</summary>
    /// <param name="store">ストア</param>
    public static async Task<
        IReadOnlyDictionary<string, IReadOnlyDictionary<int, string>>
    > ReadAsync(InMemoryDataStore store)
    {
        var customers = await new InMemoryCustomerRepository(store).GetAllAsync();
        var orders = await new InMemoryOrderRepository(store).GetAllAsync();
        var lines = await new InMemoryOrderLineRepository(store).GetAllAsync();
        return new Dictionary<string, IReadOnlyDictionary<int, string>>(StringComparer.Ordinal)
        {
            [EditModelOpGroups.Customers] = customers.ToDictionary(
                customer => customer.CustomerId.Value,
                customer => customer.Name.Value
            ),
            [EditModelOpGroups.Orders] = orders.ToDictionary(
                order => order.OrderId.Value,
                order => order.Memo?.Value ?? "(null)"
            ),
            [EditModelOpGroups.Lines] = lines.ToDictionary(
                line => line.LineId.Value,
                line => EmLayout.ValueUnder(line.ItemName.Value, line.OrderId.Value)
            ),
        };
    }

    /// <summary>世界の全部の行と、外部キーが指す親を読む</summary>
    /// <param name="store">ストア</param>
    public static async Task<IReadOnlyDictionary<string, string?>> ReadParentsAsync(
        InMemoryDataStore store
    )
    {
        var parents = new Dictionary<string, string?>(StringComparer.Ordinal);

        foreach (var customer in await new InMemoryCustomerRepository(store).GetAllAsync())
        {
            parents[EditModelAnswerObserver.NameOfRow(customer)] = null;
        }

        foreach (var order in await new InMemoryOrderRepository(store).GetAllAsync())
        {
            parents[EditModelAnswerObserver.NameOfRow(order)] = string.Create(
                CultureInfo.InvariantCulture,
                $"Customer{order.CustomerId.Value}"
            );
        }

        foreach (var line in await new InMemoryOrderLineRepository(store).GetAllAsync())
        {
            parents[EditModelAnswerObserver.NameOfRow(line)] = string.Create(
                CultureInfo.InvariantCulture,
                $"Order{line.OrderId.Value}"
            );
        }

        return parents;
    }

    /// <summary>行を新しい行としてストアへ書く（読み込みのシードと同じ形）</summary>
    private static void Put(InMemoryDataStore store, EntityBaseCore entity)
    {
        entity.MarkAdded();
        store.Put(entity);
    }
}

/// <summary>EditModel の操作の列の、コレクションの要素への手（3 階層の世界のフィクスチャの型で当てる）</summary>
internal static class EditModelOpCollection
{
    /// <summary>BeginEdit と CancelEdit の間に入れる値（取り消されるので保存に出ない）</summary>
    public const string CancelledValue = "cancelled";

    /// <summary>手を当てる</summary>
    /// <param name="collection">対象を持つコレクション</param>
    /// <param name="target">対象</param>
    /// <param name="step">手</param>
    /// <param name="edit">比べる列へ値を入力する</param>
    /// <param name="input">入力の列（入力の手が書く文字列でない列）へ値を入力する</param>
    /// <param name="fresh">置き換えの新しい行を作る（キー）</param>
    public static void Apply<T>(
        EditModelCollection<T> collection,
        T target,
        EmStep step,
        Action<T, string> edit,
        Action<T, string> input,
        Func<int, T> fresh
    )
        where T : EditModelBaseCore
    {
        switch (step.Move)
        {
            case EmMove.Edit:
                edit(target, step.Value!);
                return;
            case EmMove.EditUnconvertible:
            case EmMove.EditUnpromoted:
                input(target, step.Value!);
                return;
            case EmMove.MarkRemoved:
                target.MarkRemoved();
                return;
            case EmMove.Remove:
                collection.Remove(target);
                return;
            case EmMove.Replace:
            {
                var index = collection.IndexOf(target);

                if (index < 0)
                {
                    throw new InvalidOperationException("置き換える対象がコレクションに無い");
                }

                collection[index] = fresh(step.FreshKey!.Value);
                return;
            }
            case EmMove.ReplaceWithSelf:
            {
                var index = collection.IndexOf(target);

                if (index < 0)
                {
                    throw new InvalidOperationException("置き直す対象がコレクションに無い");
                }

                collection[index] = target;
                return;
            }
            case EmMove.Restore:
                collection.Add(target);
                return;
            case EmMove.AddRangeRestore:
                collection.AddRange([target]);
                return;
            case EmMove.InsertRangeTwice:
                collection.InsertRange(0, [target, target]);
                return;
            case EmMove.MarkTargetAdded:
                target.MarkAdded();
                return;
            case EmMove.Clear:
                collection.Clear();
                return;
            case EmMove.BeginEditCancel:
                target.BeginEdit();
                edit(target, CancelledValue);
                target.CancelEdit();
                return;
            case EmMove.BeginRemoveCancel:
                target.BeginEdit();
                collection.Remove(target);
                target.CancelEdit();
                return;
            case EmMove.BeginMark:
                target.BeginEdit();
                target.MarkRemoved();
                return;
            case EmMove.CancelEdit:
                target.CancelEdit();
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(step), step.Move, null);
        }
    }
}

/// <summary>
/// 書く行ごとに <see cref="EmInjectedSaveFailure"/> を投げる（位置 F）か、書く行ごとに断る（位置 R）Before フック（失敗した保存を作る）
/// </summary>
/// <typeparam name="TEntity">実体の型</typeparam>
/// <param name="rejected">断るか（位置 R）</param>
internal sealed class ThrowingHook<TEntity>(bool rejected) : ISaveHook<TEntity>
    where TEntity : EntityBaseCore
{
    /// <inheritdoc/>
    public Task<SaveHookDecision> BeforeSaveAsync(
        TEntity entity,
        SaveOperation operation,
        CancellationToken cancellationToken = default
    ) => rejected ? FailingSave.Decline() : throw new EmInjectedSaveFailure();
}

/// <summary>位置 F・R の失敗した保存の流し方</summary>
internal static class FailingSave
{
    /// <summary>流している保存で、断るフックが呼ばれたかの印（保存の流れの中だけで見える）</summary>
    private static readonly AsyncLocal<System.Runtime.CompilerServices.StrongBox<bool>?> Declined =
        new();

    /// <summary>断る（位置 R のフックの答え。流している保存に、断るフックが呼ばれたと印を付ける）</summary>
    public static Task<SaveHookDecision> Decline()
    {
        if (Declined.Value is { } declined)
        {
            declined.Value = true;
        }

        return Task.FromResult(SaveHookDecision.Skip("rejected"));
    }

    /// <summary>
    /// 保存を流す（位置 R は全件必須の引数で流し、断りを <see cref="EmRejectedSaveFailure"/> に包む。位置 F は既定の引数）
    /// </summary>
    /// <remarks>位置 R でフックが断ったのに保存が投げずに終わったら、断りが飛ばしに化けたとして <see cref="InvalidOperationException"/> を投げる。</remarks>
    /// <param name="rejected">位置 R か</param>
    /// <param name="save">引数を受けて保存する関数</param>
    public static async Task RunAsync(bool rejected, Func<SaveOptions?, Task<SaveResult>> save)
    {
        var declined = new System.Runtime.CompilerServices.StrongBox<bool>();
        Declined.Value = declined;

        try
        {
            await save(rejected ? new SaveOptions { RequireAllOperations = true } : null);
        }
        catch (SaveOperationRejectedException ex) when (rejected)
        {
            throw new EmRejectedSaveFailure(ex);
        }

        if (declined.Value)
        {
            throw new InvalidOperationException(
                "the save returned although a hook declined an operation under RequireAllOperations"
            );
        }
    }
}

/// <summary>削除の行を飛ばし（false を返す）、書き込みは通す Before フック（段 3 の削除を飛ばす保存を作る）</summary>
/// <typeparam name="TEntity">実体の型</typeparam>
internal sealed class SkippingDeleteHook<TEntity> : ISaveHook<TEntity>
    where TEntity : EntityBaseCore
{
    /// <inheritdoc/>
    public Task<SaveHookDecision> BeforeSaveAsync(
        TEntity entity,
        SaveOperation operation,
        CancellationToken cancellationToken = default
    ) =>
        Task.FromResult(
            operation != SaveOperation.Delete ? SaveHookDecision.Proceed : SaveHookDecision.Skip()
        );
}

/// <summary>
/// <see cref="OrderEditModel"/> のテスト用の、行を昇格させない列（EditModel の操作の列の段 2 の昇格させない列の編集）。列はインスタンスに
/// 持ち（列は並列に流れる）、既定の空の集合では基底へ任せるので、ほかのテストの振る舞いは変わらない
/// </summary>
public sealed partial class OrderEditModel
{
    /// <summary>確定値の変更で行を昇格させない確定値のプロパティ名（既定は空）</summary>
    internal IReadOnlyCollection<string> UnpromotedProperties { get; set; } = [];

    /// <inheritdoc />
    protected override bool ShouldMarkUpdated(string propertyName) =>
        !UnpromotedProperties.Contains(propertyName) && base.ShouldMarkUpdated(propertyName);
}
