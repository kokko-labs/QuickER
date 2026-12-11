using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace QuickER.Tests.GeneratedQueryFixture;

// 名前付きクエリの manual／実装が生成されない実装先（EF Core の自由 SQL 分）を、
// 利用者がそうするのと同じ形（partial クラス）で実装する。
// 実装漏れはこのテストプロジェクトのコンパイルエラーとして検出される＝統一規則の実証を兼ねる。

/// <summary>
/// 重複事前チェックのユーザー定義フック（<c>CollectCustomUniquenessChecks</c>）の共有実装
/// </summary>
/// <remarks>
/// 図の UNIQUE 制約では表せない業務ルールを足す拡張点の見本で、金額 999 を「予約済み」として弾く。
/// QuickER 版・EF Core 版・リモートのサーバー側実装が同じデリゲートを共有する（実装先ごとの写経を避ける）。
/// </remarks>
public static class OrderUniquenessCustomCheck
{
    /// <summary>予約済みとして弾く金額</summary>
    public const decimal ReservedAmount = 999m;

    /// <summary>ユーザー定義チェックが返す制約名</summary>
    public const string ConstraintName = "CUSTOM_reserved_amount";

    /// <summary>ユーザー定義チェックが返す固定メッセージ（<c>UniquenessViolation.Message</c> の優先を検証する）</summary>
    public const string Message = "The amount 999 is reserved.";

    /// <summary>金額が予約済みなら違反を返すチェック（該当しなければ null）</summary>
    public static Task<UniquenessViolation?> CheckAsync(
        OrderEntity entity,
        CancellationToken cancellationToken
    ) =>
        Task.FromResult<UniquenessViolation?>(
            entity.Amount is { Value: ReservedAmount }
                ? new UniquenessViolation(
                    ConstraintName,
                    new[] { nameof(OrderEntity.Amount) },
                    Message
                )
                : null
        );
}

/// <summary>
/// 参照の照会のユーザー定義フック（<c>CollectCustomReferenceChecks</c>）の共有実装
/// </summary>
/// <remarks>
/// 図の外部キーでは表せない参照を足す拡張点の見本で、名前が <see cref="KeeperName"/> の顧客に参照を返す（主キーでない列を読む）。
/// QuickER 版・EF Core 版・インメモリの顧客のリポジトリが同じデリゲートを共有する。EditModel の参照チェックが照会する Entity を
/// 保存先の行の値で組むこと（名前を編集しても読み込んだ名前で数える）を、実装先ごとに確かめるのに使う。
/// </remarks>
public static class CustomerReferenceCustomCheck
{
    /// <summary>参照を返す顧客の名前</summary>
    public const string KeeperName = "Keeper";

    /// <summary>フックが返す参照の子の表の名前</summary>
    public const string ChildTableName = "ledger";

    /// <summary>フックが返す参照の文言</summary>
    public const string Message = "kept for the ledger";

    /// <summary>名前が <see cref="KeeperName"/> の顧客なら参照を返すチェック（該当しなければ null）</summary>
    public static Task<ForeignKeyReference?> CheckAsync(
        CustomerEntity entity,
        CancellationToken cancellationToken
    ) =>
        Task.FromResult<ForeignKeyReference?>(
            entity.Name is { Value: KeeperName }
                ? new ForeignKeyReference(
                    null,
                    ChildTableName,
                    new string[0],
                    new[] { nameof(CustomerEntity.CustomerId) },
                    Message: Message
                )
                : null
        );
}

/// <summary>QuickER 版の顧客のリポジトリの参照の照会のフック</summary>
public sealed partial class CustomerRepository
{
    /// <summary>ユーザー定義の参照の照会を登録する</summary>
    partial void CollectCustomReferenceChecks(ref List<ReferenceCheck<CustomerEntity>>? checks) =>
        (checks ??= new List<ReferenceCheck<CustomerEntity>>()).Add(
            CustomerReferenceCustomCheck.CheckAsync
        );
}

/// <summary>EF Core 版の顧客のリポジトリの参照の照会のフック</summary>
public sealed partial class EfCoreCustomerRepository
{
    /// <summary>ユーザー定義の参照の照会を登録する</summary>
    partial void CollectCustomReferenceChecks(ref List<ReferenceCheck<CustomerEntity>>? checks) =>
        (checks ??= new List<ReferenceCheck<CustomerEntity>>()).Add(
            CustomerReferenceCustomCheck.CheckAsync
        );
}

/// <summary>インメモリの顧客のリポジトリの参照の照会のフック</summary>
public sealed partial class InMemoryCustomerRepository
{
    /// <summary>ユーザー定義の参照の照会を登録する</summary>
    partial void CollectCustomReferenceChecks(ref List<ReferenceCheck<CustomerEntity>>? checks) =>
        (checks ??= new List<ReferenceCheck<CustomerEntity>>()).Add(
            CustomerReferenceCustomCheck.CheckAsync
        );
}

/// <summary>manual クエリ（SpecialLookup）とユーザー定義重複チェックのQuickER 版 Repository 側実装</summary>
public sealed partial class OrderRepository
{
    /// <summary>ユーザー定義の重複チェックを登録する（拡張点 partial の実装見本）</summary>
    partial void CollectCustomUniquenessChecks(ref List<UniquenessCheck<OrderEntity>>? checks) =>
        (checks ??= new List<UniquenessCheck<OrderEntity>>()).Add(
            OrderUniquenessCustomCheck.CheckAsync
        );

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
    /// <summary>ユーザー定義の重複チェックを登録する（QuickER 版と同一のデリゲートを共有する）</summary>
    partial void CollectCustomUniquenessChecks(ref List<UniquenessCheck<OrderEntity>>? checks) =>
        (checks ??= new List<UniquenessCheck<OrderEntity>>()).Add(
            OrderUniquenessCustomCheck.CheckAsync
        );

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
    ) =>
        OrderNullableRawFilter
            .Apply(Query(), customerId, keyword, memo, tag)
            .ToListAsync(cancellationToken);
}

/// <summary>インメモリ実装で生成されないメンバー（自由 SQL 7 件＋manual 1 件）の partial 実装</summary>
/// <remarks>
/// インメモリは方言ではないため自由 SQL のクエリも manual 扱い（契約宣言のみ生成）になる＝統一規則
/// 「SQL（または DSL 共有本体）が与えられていない実装先は手動実装」の実証。意味論は EF Core 側の partial 実装と
/// 同じで、名前付きクエリのランタイムスイートは DSL 部だけをインメモリでも流す
/// （自由 SQL 部は SQL 文そのものの検証なので、SQL を持たないインメモリには対象が無い）。
/// </remarks>
public sealed partial class InMemoryOrderRepository
{
    /// <summary>ユーザー定義の重複チェックを登録する（QuickER 版・EF Core 版と同一のデリゲートを共有する）</summary>
    partial void CollectCustomUniquenessChecks(ref List<UniquenessCheck<OrderEntity>>? checks) =>
        (checks ??= new List<UniquenessCheck<OrderEntity>>()).Add(
            OrderUniquenessCustomCheck.CheckAsync
        );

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
    ) =>
        OrderNullableRawFilter
            .Apply(Query(), customerId, keyword, memo, tag)
            .ToListAsync(cancellationToken);
}

/// <summary>ListNullableRaw の手動実装の条件（EF Core 版・インメモリ版が共有する。引数が null の条件は外す）</summary>
internal static class OrderNullableRawFilter
{
    /// <summary>引数が null でない条件だけを足し、注文 ID の順に並べる</summary>
    public static SqlQuery<OrderEntity> Apply(
        SqlQuery<OrderEntity> query,
        int? customerId,
        string? keyword,
        MemoValue? memo,
        byte[]? tag
    )
    {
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

        return query.OrderBy(e => e.OrderId);
    }
}
