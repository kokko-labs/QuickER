using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>一緒に取るナビゲーション（Include）を持つ名前付きクエリ（BackendParityFixtureDefinition の 4 本）</summary>
public enum ParityNamedInclude
{
    /// <summary>注文の一覧（金額の下限・注文の Id の順・ページング）＋顧客の親参照</summary>
    OrdersWithCustomer,

    /// <summary>注文 1 件＋顧客の親参照＋明細の子の一覧</summary>
    OrderWithCustomerAndLines,

    /// <summary>顧客の一覧（Id の下限・Id の順）＋注文の子の一覧＋紹介した顧客の子の一覧（自己参照）</summary>
    CustomersWithOrdersAndReferrals,

    /// <summary>連絡先の一覧（Id の下限・Id の順）＋owner と watcher の親参照（役割名・watcher は NULL 許容）</summary>
    ContactsWithOwnerAndWatcher,
}

/// <summary>
/// 名前付きクエリの Include をリモート面のリポジトリで呼ぶ（5 つの実装先で流れる）。戻り値は行ごとに、根の列・読んだ親の列・
/// 読んだ子のキー（キーの順に並べる）と、逆向きのナビゲーションの状態（読んだ親の子の一覧の数・読んだ子の親参照）を書く
/// </summary>
/// <remarks>
/// 逆向きのナビゲーションは、どの実装先も埋めない（EF Core の fix-up が埋めたものは実行器が戻す）。リモートは応答に親参照を載せる
/// 設定（<c>RemoteJson.WithParentReferences</c>）で読むので、親が届き、読んだ親の子の一覧は空のまま届く（通信に <c>[null]</c> が出ない）。
/// 子の一覧の並びは決まらないので並べ直して書く。読んだ行は置かない（比べるのは戻り値だけ）。
/// </remarks>
/// <param name="Query">呼ぶクエリ</param>
/// <param name="Argument">金額の下限（OrdersWithCustomer）・注文の Id（OrderWithCustomerAndLines）・Id の下限（ほか）</param>
/// <param name="Take">取る行の数（OrdersWithCustomer だけ）</param>
/// <param name="Skip">飛ばす行の数（OrdersWithCustomer だけ）</param>
public sealed record NamedQueryIncludeOp(
    ParityNamedInclude Query,
    decimal Argument,
    int Take = 100,
    int Skip = 0
) : ParityOp
{
    public override string Name => $"NamedQueryInclude:{Query}";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        switch (Query)
        {
            case ParityNamedInclude.OrdersWithCustomer:
                return Rows(
                    await backend.Orders.ListWithCustomerAsync(Argument, Take, Skip, ct),
                    order =>
                        $"{ParityFormat.Order(order, includeBlobs: false)} {Parent("parent", order.Customer, c => c.Orders.Count)}"
                );
            case ParityNamedInclude.OrderWithCustomerAndLines:
            {
                var order = await backend.Orders.FindWithCustomerAndLinesAsync((int)Argument, ct);

                return order is null
                    ? "null"
                    : $"{ParityFormat.Order(order, includeBlobs: false)} {Parent("parent", order.Customer, c => c.Orders.Count)} "
                        + $"lines=[{Children(order.OrderLines, l => l.LineId.Value, l => l.Order)}]";
            }
            case ParityNamedInclude.CustomersWithOrdersAndReferrals:
                return Rows(
                    await backend.Customers.ListWithOrdersAndReferralsAsync((int)Argument, ct),
                    customer =>
                        $"{ParityFormat.Customer(customer)} "
                        + $"orders=[{Children(customer.Orders, o => o.OrderId.Value, o => o.Customer)}] "
                        + $"referrals=[{string.Join(",", customer.Customers.Select(c => c.CustomerId.Value).Order())}]"
                );
            case ParityNamedInclude.ContactsWithOwnerAndWatcher:
                return Rows(
                    await backend.Contacts.ListWithOwnerAndWatcherAsync((int)Argument, ct),
                    contact =>
                        $"{ParityFormat.Contact(contact)} "
                        + $"{Parent("owner", contact.Owner, c => c.ContactsByOwner.Count)} "
                        + $"{Parent("watcher", contact.Watcher, c => c.ContactsByWatcher.Count)}"
                );
            default:
                throw new ArgumentOutOfRangeException(nameof(Query), Query, null);
        }
    }

    /// <summary>行を並びのまま書く（0 件は <c>rows=[]</c>）</summary>
    internal static string Rows<T>(IReadOnlyList<T> rows, Func<T, string> describe) =>
        $"rows=[{string.Join(" | ", rows.Select(describe))}]";

    /// <summary>読んだ親の列と、その親の逆向きの子の一覧の数（読まなかった親は <c>none</c>）</summary>
    internal static string Parent(
        string label,
        CustomerEntity? parent,
        Func<CustomerEntity, int> back
    ) =>
        parent is null
            ? $"{label}=none"
            : $"{label}=[{ParityFormat.Customer(parent)} back={back(parent)}]";

    /// <summary>読んだ子のキー（キーの順）と、子の親参照の有無（<c>up</c>）</summary>
    private static string Children<T>(
        IEnumerable<T> children,
        Func<T, int> key,
        Func<T, EntityBaseCore?> up
    ) =>
        string.Join(
            ",",
            children
                .OrderBy(key)
                .Select(child => $"{key(child)}(up={(up(child) is null ? "none" : "set")})")
        );
}
