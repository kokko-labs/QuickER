using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 名前付きクエリの Include（注文＋顧客の親参照＋明細の子の一覧）で注文 1 行を読み、スロットの根に置く（リモート面の名前付きクエリで
/// 呼ぶので 5 つの実装先で流れる）。戻り値は <c>loaded</c> に読んだ親の列を添える
/// </summary>
/// <remarks>明細はキーの順に並べ直す（<see cref="LoadOrderWithLinesOp"/> と同じ理由）。</remarks>
/// <param name="Slot">置くスロット</param>
/// <param name="OrderId">注文の Id</param>
public sealed record LoadIncludedOrderOp(string Slot, int OrderId) : ParityOp
{
    public override string Name => "LoadIncludedOrder";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var order = await backend.Orders.FindWithCustomerAndLinesAsync(OrderId, ct);

        if (order is null)
        {
            backend.Slots.Remove(Slot);

            return "null";
        }

        var lines = order.OrderLines.OrderBy(l => l.LineId.Value).ToList();
        order.OrderLines.Clear();

        foreach (var line in lines)
        {
            order.OrderLines.Add(line);
        }

        backend.Slots[Slot] = order;

        return $"loaded {IncludedParentOp.Describe(order)}";
    }
}

/// <summary>スロットの根（注文）の外部キー（顧客）だけを書き換え、Updated にする（親参照はそのまま＝食い違う形を作る。Added の行は Added のまま）</summary>
/// <param name="Slot">スロット</param>
/// <param name="Customer">新しい顧客の Id</param>
public sealed record RetargetOrderOp(string Slot, int Customer) : ParityOp
{
    public override string Name => "RetargetOrder";

    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var order = (OrderEntity)Root(backend, Slot);
        order.CustomerId = CustomerIdValue.Create(Customer);

        if (order.RowState != RowState.Added)
        {
            order.MarkUpdated();
        }

        return Task.FromResult("retargeted");
    }
}

/// <summary>
/// 新しい注文（Added）を組み立て、親参照へ別のスロットの根（注文）が Include で持つ顧客の同じインスタンスを入れて、スロットの根に置く
/// （外部キーは <paramref name="Row"/> の値のまま）
/// </summary>
/// <param name="Slot">置くスロット</param>
/// <param name="Row">新しい注文</param>
/// <param name="ParentSlot">親の顧客を Include で持つ注文のスロット</param>
public sealed record NewOrderWithIncludedParentOp(string Slot, OrderRow Row, string ParentSlot)
    : ParityOp
{
    public override string Name => "NewOrderWithIncludedParent";

    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var parent =
            ((OrderEntity)Root(backend, ParentSlot)).Customer
            ?? throw new InvalidOperationException(
                $"Slot '{ParentSlot}' has no included customer."
            );
        var order = (OrderEntity)Row.Build();
        order.MarkAdded();
        order.Customer = parent;
        backend.Slots[Slot] = order;

        return Task.FromResult("built");
    }
}

/// <summary>スロットの根（注文）をリモート面の <c>InsertAsync</c> で挿入する（直接の CRUD）</summary>
/// <param name="Slot">スロット</param>
public sealed record InsertOrderRootOp(string Slot) : ParityOp
{
    public override string Name => "InsertOrderRoot";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        await backend.Orders.InsertAsync((OrderEntity)Root(backend, Slot), ct);

        return "inserted";
    }
}

/// <summary>
/// スロットの根（注文）の外部キーと、親参照の顧客の列・RowState・逆向きの子の一覧の数を書く（保存の後に親参照が変わったかを
/// 実装先どうしで比べる）
/// </summary>
/// <param name="Slot">スロット</param>
public sealed record IncludedParentOp(string Slot) : ParityOp
{
    public override string Name => "IncludedParent";

    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct) =>
        Task.FromResult(Describe((OrderEntity)Root(backend, Slot)));

    /// <summary>注文の外部キー・RowState と親参照（無ければ <c>none</c>）</summary>
    internal static string Describe(OrderEntity order) =>
        $"fk={order.CustomerId?.Value} state={order.RowState} "
        + (
            order.Customer is { } parent
                ? $"parent=[{ParityFormat.Customer(parent)} state={parent.RowState} back={parent.Orders.Count}]"
                : "parent=none"
        );
}
