using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedFixture;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// EditModel の操作の列の 3 階層の世界（<c>QueryFixture.g.cs</c> の customers → orders → order_lines・インメモリ）。対象は注文か明細
/// </summary>
/// <remarks>
/// 最初の行は顧客 1・注文 100（明細 1000・1001）と 101。新しい対象は段 1 の前に足す（注文は顧客の、明細は注文 100 の子）。
/// </remarks>
internal sealed class EditModelOpQueryWorld : IEditModelOpWorld
{
    private readonly InMemoryDataStore _store = new();
    private readonly CustomerMapper _mapper = new();
    private readonly CustomerEditModel _root;
    private readonly OrderEditModel _order;
    private readonly OrderEditModel? _targetOrder;
    private readonly OrderLineEditModel? _targetLine;

    /// <summary>世界を作る</summary>
    /// <param name="lineTarget">対象が明細か（偽は注文）</param>
    /// <param name="newTarget">対象が新しい行か</param>
    public EditModelOpQueryWorld(bool lineTarget, bool newTarget)
    {
        Seed();
        _root = _mapper.CreateEditModel(Load());
        _order = _root.Orders.Single(order => order.OrderId!.Value == 100);

        if (lineTarget)
        {
            _targetLine = newTarget
                ? NewLine(EditModelOpGroups.NewKey, "n900")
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
        }
    }

    /// <inheritdoc/>
    public void Apply(EmStep step)
    {
        if (step.Move == EmMove.RemoveParent)
        {
            _root.Orders.Remove(_order);
            return;
        }

        if (_targetLine is not null)
        {
            EditModelOpCollection.Apply(
                _order.OrderLines,
                _targetLine,
                step,
                (line, value) => line.BindingItemName = value,
                key => NewLine(key, "f" + key.ToString(CultureInfo.InvariantCulture))
            );
        }
        else
        {
            EditModelOpCollection.Apply(
                _root.Orders,
                _targetOrder!,
                step,
                (order, value) => order.BindingMemo = value,
                key => NewOrder(key, "f" + key.ToString(CultureInfo.InvariantCulture))
            );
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
    public Task SaveFailingAsync(object graph) =>
        new InMemoryCustomerRepository(
            _store,
            new SaveHookRegistry()
                .Add(new ThrowingHook<CustomerEntity>())
                .Add(new ThrowingHook<OrderEntity>())
                .Add(new ThrowingHook<OrderLineEntity>())
        ).SaveAsync((CustomerEntity)graph);

    /// <inheritdoc/>
    public IReadOnlyList<(string Table, int Key)> DeletionsIn(object graph)
    {
        var deletions = new List<(string Table, int Key)>();

        foreach (var order in ((CustomerEntity)graph).Orders)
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
    public void AcceptSaved(object graph) => _mapper.AcceptSaved(_root, (CustomerEntity)graph);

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
                _order.OrderLines.Add(_targetLine);
                return;
            case EmRestore.Target:
                _root.Orders.Add(_targetOrder!);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(restore), restore, null);
        }
    }

    /// <inheritdoc/>
    public async Task<
        IReadOnlyDictionary<string, IReadOnlyDictionary<int, string>>
    > ReadStoreAsync()
    {
        var orders = await new InMemoryOrderRepository(_store).GetAllAsync();
        var lines = await new InMemoryOrderLineRepository(_store).GetAllAsync();
        return new Dictionary<string, IReadOnlyDictionary<int, string>>(StringComparer.Ordinal)
        {
            [EditModelOpGroups.Orders] = orders.ToDictionary(
                order => order.OrderId.Value,
                order => order.Memo?.Value ?? "(null)"
            ),
            [EditModelOpGroups.Lines] = lines.ToDictionary(
                line => line.LineId.Value,
                line => line.ItemName.Value
            ),
        };
    }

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

    /// <summary>最初の行をストアへ書く</summary>
    private void Seed()
    {
        Put(
            new CustomerEntity
            {
                CustomerId = CustomerIdValue.Create(1),
                Name = NameValue.Create("s1"),
            }
        );

        foreach (var key in new[] { 100, 101 })
        {
            Put(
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

    /// <summary>行を新しい行としてストアへ書く（読み込みのシードと同じ形）</summary>
    private void Put(EntityBaseCore entity)
    {
        entity.MarkAdded();
        _store.Put(entity);
    }

    /// <summary>ストアから顧客のグラフを読み、全部を Unchanged にする</summary>
    private CustomerEntity Load()
    {
        var customer = _store.Snapshot<CustomerEntity>().Single();
        var lines = _store.Snapshot<OrderLineEntity>();

        foreach (var order in _store.Snapshot<OrderEntity>().OrderBy(order => order.OrderId.Value))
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

            customer.Orders.Add(order);
            order.MarkUnchanged();
        }

        customer.MarkUnchanged();
        return customer;
    }

    /// <summary>新しい注文の EditModel（金額はキーと同じ＝顧客と金額の一意制約が重ならない）</summary>
    private static OrderEditModel NewOrder(int key, string memo)
    {
        var order = new OrderMapper().CreateEditModel();
        var text = key.ToString(CultureInfo.InvariantCulture);
        order.BindingOrderId = text;
        order.BindingCustomerId = "1";
        order.BindingAmount = text;
        order.BindingMemo = memo;
        return order;
    }

    /// <summary>新しい明細の EditModel（注文 100 の子）</summary>
    private static OrderLineEditModel NewLine(int key, string itemName)
    {
        var line = new OrderLineMapper().CreateEditModel();
        line.BindingLineId = key.ToString(CultureInfo.InvariantCulture);
        line.BindingOrderId = "100";
        line.BindingItemName = itemName;
        line.BindingQuantity = "1";
        return line;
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
    /// <param name="fresh">置き換えの新しい行を作る（キー）</param>
    public static void Apply<T>(
        EditModelCollection<T> collection,
        T target,
        EmStep step,
        Action<T, string> edit,
        Func<int, T> fresh
    )
        where T : EditModelBaseCore
    {
        switch (step.Move)
        {
            case EmMove.Edit:
                edit(target, step.Value!);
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
            case EmMove.Restore:
                collection.Add(target);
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
            default:
                throw new ArgumentOutOfRangeException(nameof(step), step.Move, null);
        }
    }
}

/// <summary>書く行ごとに <see cref="EmInjectedSaveFailure"/> を投げる Before フック（位置 F の失敗した保存を作る）</summary>
/// <typeparam name="TEntity">実体の型</typeparam>
internal sealed class ThrowingHook<TEntity> : ISaveHook<TEntity>
    where TEntity : EntityBaseCore
{
    /// <inheritdoc/>
    public Task<bool> BeforeSaveAsync(
        TEntity entity,
        SaveOperation operation,
        CancellationToken cancellationToken = default
    ) => throw new EmInjectedSaveFailure();
}
