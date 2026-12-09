using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace QuickER.Tests.GeneratedRemoteContractFixture;

// 名前付きクエリの manual／実装が生成されない実装先（EF Core の自由 SQL 分）を、
// 利用者がそうするのと同じ形（partial クラス）で実装する（クエリフィクスチャの見本と同一内容）。
// リモート契約生成でも実装クラスは全機能面（I{Entity}Repository）を実装するため、manual 実装の書き味は変わらない。

/// <summary>manual クエリ（SpecialLookup）のQuickER 版 Repository 側実装</summary>
public sealed partial class OrderRepository
{
    /// <summary>顧客IDに紐づく注文のうち最初の 1 件を返す（manual 実装の見本）</summary>
    public Task<OrderEntity?> SpecialLookupAsync(
        int customerId,
        CancellationToken cancellationToken = default
    ) =>
        Query()
            .Where(e => e.CustomerId == CustomerIdValue.Create(customerId))
            .OrderBy(e => e.OrderId)
            .FirstOrDefaultAsync(cancellationToken);
}

/// <summary>EF Core 実装で生成されないメンバー（自由 SQL 7 件＋manual 1 件）の partial 実装</summary>
public sealed partial class EfCoreOrderRepository
{
    /// <summary>最新（注文IDが最大）の注文を 1 件取得する（QuickER 側の自由 SQL と同じ意味論）</summary>
    public Task<OrderEntity?> FindTopRawAsync(CancellationToken cancellationToken = default) =>
        Query().OrderByDescending(e => e.OrderId).FirstOrDefaultAsync(cancellationToken);

    /// <summary>顧客IDに紐づく注文件数を取得する（QuickER 側の自由 SQL と同じ意味論）</summary>
    public Task<int> CountByCustomerRawAsync(
        int customerId,
        CancellationToken cancellationToken = default
    ) =>
        Query()
            .Where(e => e.CustomerId == CustomerIdValue.Create(customerId))
            .CountAsync(cancellationToken);

    /// <summary>顧客IDに紐づく注文のメモ一覧を取得する（QuickER 側の自由 SQL と同じ意味論）</summary>
    public async Task<IReadOnlyList<OrderMemoRow>> GetMemoRowsRawAsync(
        int customerId,
        CancellationToken cancellationToken = default
    )
    {
        var items = await Query()
            .Where(e => e.CustomerId == CustomerIdValue.Create(customerId))
            .OrderBy(e => e.OrderId)
            .ToListAsync(cancellationToken);
        return items
            .Select(e => new OrderMemoRow { OrderId = e.OrderId.Value, Memo = e.Memo?.Value })
            .ToList();
    }

    /// <summary>顧客IDに紐づく注文金額の合計（該当なしは null。QuickER 側の SUM と同じ意味論）</summary>
    public async Task<decimal?> SumAmountsAsync(
        int customerId,
        CancellationToken cancellationToken = default
    )
    {
        var items = await Query()
            .Where(e => e.CustomerId == CustomerIdValue.Create(customerId))
            .ToListAsync(cancellationToken);
        return items.Count == 0 ? null : items.Sum(e => e.Amount!.Value);
    }

    /// <summary>注文日時の最大（該当なしは null。QuickER 側の MAX と同じ意味論）</summary>
    public async Task<DateTime?> LatestPlacedAtAsync(CancellationToken cancellationToken = default)
    {
        var items = await Query().ToListAsync(cancellationToken);
        var placed = items
            .Where(e => e.PlacedAt is not null)
            .Select(e => e.PlacedAt!.Value)
            .ToList();
        return placed.Count == 0 ? null : placed.Max();
    }

    /// <summary>注文IDの一覧で注文を取得する（QuickER 側の自由 SQL と同じ意味論）</summary>
    public Task<IReadOnlyList<OrderEntity>> GetByIdsRawAsync(
        IReadOnlyList<int> ids,
        CancellationToken cancellationToken = default
    )
    {
        var idsValues = ids.Select(OrderIdValue.Create).ToList();
        return Query()
            .Where(e => idsValues.Contains(e.OrderId))
            .OrderBy(e => e.OrderId)
            .ToListAsync(cancellationToken);
    }

    /// <summary>顧客IDに紐づく注文のうち最初の 1 件を返す（manual 実装の見本）</summary>
    public Task<OrderEntity?> SpecialLookupAsync(
        int customerId,
        CancellationToken cancellationToken = default
    ) =>
        Query()
            .Where(e => e.CustomerId == CustomerIdValue.Create(customerId))
            .OrderBy(e => e.OrderId)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>null の引数の条件を外して注文を取得する（QuickER 側の自由 SQL の (@p IS NULL OR ...) と同じ意味論）</summary>
    public Task<IReadOnlyList<OrderEntity>> ListNullableRawAsync(
        int? customerId,
        string? keyword,
        MemoValue? memo,
        byte[]? tag,
        CancellationToken cancellationToken = default
    )
    {
        var query = Query();

        if (customerId is { } customer)
        {
            var customerValue = CustomerIdValue.Create(customer);
            query = query.Where(e => e.CustomerId == customerValue);
        }

        if (keyword is not null)
        {
            var keywordValue = MemoValue.Create(keyword);
            query = query.Where(e => e.Memo == keywordValue);
        }

        if (memo is not null)
        {
            query = query.Where(e => e.Memo == memo);
        }

        if (tag is not null)
        {
            // 生 SQL はメモの UTF-8（ASCII）のバイト列と比べる
            var tagValue = MemoValue.Create(System.Text.Encoding.UTF8.GetString(tag));
            query = query.Where(e => e.Memo == tagValue);
        }

        return query.OrderBy(e => e.OrderId).ToListAsync(cancellationToken);
    }
}
