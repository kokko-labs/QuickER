using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>集約をまとめて読む印（IncludeGraph）を持つ名前付きクエリ（BackendParityFixtureDefinition の 3 本）</summary>
public enum ParityNamedIncludeGraph
{
    /// <summary>顧客 1 件＋集約（印だけ）</summary>
    CustomerWithGraph,

    /// <summary>顧客の一覧（Id の下限・Id の順）＋集約＋注文の Include（集約の節へ合流）＋メモの Include（グラフ保存の外の子）</summary>
    CustomersWithGraphAndNotes,

    /// <summary>注文 1 件＋集約（明細）＋顧客の親参照の Include</summary>
    OrderWithGraphAndCustomer,
}

/// <summary>
/// 集約をまとめて読む印の名前付きクエリをリモート面のリポジトリで呼ぶ（5 つの実装先で流れる）。戻り値は行ごとに、根の列と、
/// 読んだ子・孫のキー（キーの順）と親参照の有無（<c>up</c>）、読まない一覧（紹介した顧客・メモ）の中身、根の親参照の列を書く
/// </summary>
/// <remarks>
/// <para>
/// 顧客の集約は、注文 → 明細の 2 段と、連絡先の一覧 5 本（owner・watcher・backup・fallback・customer_code）。自己参照の紹介の一覧は
/// 辿らず、グラフ保存の対象にしないメモは Include で選んだときだけ読む。子・孫の親参照（根への逆参照）は、どの実装先も埋めない
/// （EF Core の fix-up が埋めたものは実行器が木の外として戻す。リモートは親参照を運ばない）。
/// </para>
/// <para>
/// <paramref name="IncludeBlobs"/> のときだけ、読んだ注文の除外 blob（<c>payload</c>・<c>thumb</c>）を書く。EF Core は除外列も読む
/// （docs に書いてある違い）ので、blob を書く形は基準と比べず実装先ごとの期待で表明する。リモートはサーバーが読んでも応答から
/// 除外列を取り除く（取り除きは集約の子・孫も歩く）ので、未取得（null）で届く。
/// </para>
/// </remarks>
/// <param name="Query">呼ぶクエリ</param>
/// <param name="Argument">顧客の Id（CustomerWithGraph）・Id の下限（CustomersWithGraphAndNotes）・注文の Id（OrderWithGraphAndCustomer）</param>
/// <param name="IncludeBlobs">読んだ注文の除外 blob を戻り値に書くか</param>
public sealed record NamedQueryIncludeGraphOp(
    ParityNamedIncludeGraph Query,
    int Argument,
    bool IncludeBlobs = false
) : ParityOp
{
    public override string Name => $"NamedQueryIncludeGraph:{Query}{(IncludeBlobs ? ":blob" : "")}";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        switch (Query)
        {
            case ParityNamedIncludeGraph.CustomerWithGraph:
            {
                var customer = await backend.Customers.FindWithGraphAsync(Argument, ct);

                return customer is null ? "null" : Aggregate(customer);
            }
            case ParityNamedIncludeGraph.CustomersWithGraphAndNotes:
                return NamedQueryIncludeOp.Rows(
                    await backend.Customers.ListWithGraphAndNotesAsync(Argument, ct),
                    customer =>
                        $"{Aggregate(customer)} notes=[{Keys(customer.CustomerNotes, n => n.NoteId.Value, n => n.Customer)}]"
                );
            case ParityNamedIncludeGraph.OrderWithGraphAndCustomer:
            {
                var order = await backend.Orders.FindWithGraphAndCustomerAsync(Argument, ct);

                return order is null
                    ? "null"
                    : $"{Order(order)} "
                        + NamedQueryIncludeOp.Parent("parent", order.Customer, c => c.Orders.Count);
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(Query), Query, null);
        }
    }

    /// <summary>顧客の列と集約（注文と明細・連絡先の一覧 5 本）と、辿らない紹介の一覧</summary>
    private string Aggregate(CustomerEntity customer) =>
        $"{ParityFormat.Customer(customer)} "
        + $"orders=[{string.Join(",", customer.Orders.OrderBy(o => o.OrderId.Value).Select(o => $"({Order(o)} up={Up(o.Customer)})"))}] "
        + $"owner=[{Contacts(customer.ContactsByOwner, c => c.Owner)}] "
        + $"watcher=[{Contacts(customer.ContactsByWatcher, c => c.Watcher)}] "
        + $"backup=[{Contacts(customer.ContactsByBackup, c => c.Backup)}] "
        + $"fallback=[{Contacts(customer.ContactsByFallback, c => c.Fallback)}] "
        + $"code=[{Contacts(customer.ContactsByCustomerCodeCustomer, c => c.CustomerCodeCustomer)}] "
        + $"referrals=[{string.Join(",", customer.Customers.Select(c => c.CustomerId.Value).Order())}]";

    /// <summary>注文の列と、読んだ明細（キーの順・親参照の有無）</summary>
    private string Order(OrderEntity order) =>
        $"{ParityFormat.Order(order, IncludeBlobs)} "
        + $"lines=[{Keys(order.OrderLines, l => l.LineId.Value, l => l.Order)}]";

    /// <summary>連絡先の一覧（キーの順・その一覧の親参照の有無）</summary>
    private static string Contacts(
        IEnumerable<ContactEntity> contacts,
        Func<ContactEntity, CustomerEntity?> up
    ) => Keys(contacts, c => c.ContactId.Value, up);

    /// <summary>行のキー（キーの順）と親参照の有無（<c>up</c>）</summary>
    private static string Keys<T>(
        IEnumerable<T> rows,
        Func<T, int> key,
        Func<T, EntityBaseCore?> up
    ) => string.Join(",", rows.OrderBy(key).Select(row => $"{key(row)}(up={Up(up(row))})"));

    private static string Up(EntityBaseCore? parent) => parent is null ? "none" : "set";
}
