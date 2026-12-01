using System.Collections.Generic;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 一緒に取るナビゲーション（Include）を持つ名前付きクエリのシナリオ。リモート面の名前付きクエリで組むので 5 つの実装先
/// （直結の 3 つとリモートの 2 つ）で流れる。
/// </summary>
/// <remarks>
/// 形：親参照（外部キーあり・NULL の外部キー）・子の一覧（子の無い親は空）・両方・役割名の 2 本の親参照・自己参照の子の一覧・
/// 単一（該当なし＝null）・条件＋並び順＋ページング・結果 0 件。どの形も、逆向きのナビゲーション（読んだ親の子の一覧・読んだ子の
/// 親参照）は空のまま（EF Core の fix-up が埋めた分は実行器が戻す）。1 対 1 の子の Include は、この図に 1 対 1 のリレーションが
/// 無いので生成の行（<c>code-query-include-shapes-across-implementations</c>）だけが持つ。
/// </remarks>
public static partial class BackendParityScenarios
{
    private const string NamedAlice = "customers/1 name=Alice note='vip' code='K1' referrer=null";
    private const string NamedBob = "customers/2 name=Bob note=null code='K2' referrer=null";

    private static IEnumerable<ParityScenario> NamedQueryIncludeScenarios()
    {
        // 親参照の一覧：条件・注文の Id の順・ページング・0 件
        yield return new(
            "named-query-include-parent-list",
            Basic,
            [
                new NamedQueryIncludeOp(ParityNamedInclude.OrdersWithCustomer, 0m),
                ParityExpect.Outcome(
                    "named-include-parent-all",
                    "rows=["
                        + $"orders/10 customer=1 amount=100 memo='first' at=null paid=False parent=[{NamedAlice} back=0] | "
                        + $"orders/11 customer=1 amount=50 memo=null at=null paid=False parent=[{NamedAlice} back=0] | "
                        + $"orders/12 customer=2 amount=30 memo=null at=null paid=False parent=[{NamedBob} back=0]]"
                ),
                new NamedQueryIncludeOp(
                    ParityNamedInclude.OrdersWithCustomer,
                    40m,
                    Take: 1,
                    Skip: 1
                ),
                ParityExpect.Outcome(
                    "named-include-parent-condition-and-paging",
                    $"rows=[orders/11 customer=1 amount=50 memo=null at=null paid=False parent=[{NamedAlice} back=0]]"
                ),
                new NamedQueryIncludeOp(ParityNamedInclude.OrdersWithCustomer, 1000m),
                ParityExpect.Outcome("named-include-parent-no-rows", "rows=[]"),
            ]
        );

        // 単一：親参照と子の一覧（子の無い注文は空）・該当なしは null
        yield return new(
            "named-query-include-single-parent-and-children",
            Basic,
            [
                new NamedQueryIncludeOp(ParityNamedInclude.OrderWithCustomerAndLines, 10m),
                ParityExpect.Outcome(
                    "named-include-single-with-children",
                    $"orders/10 customer=1 amount=100 memo='first' at=null paid=False parent=[{NamedAlice} back=0] "
                        + "lines=[100(up=none),101(up=none)]"
                ),
                new NamedQueryIncludeOp(ParityNamedInclude.OrderWithCustomerAndLines, 11m),
                ParityExpect.Outcome(
                    "named-include-single-without-children",
                    $"orders/11 customer=1 amount=50 memo=null at=null paid=False parent=[{NamedAlice} back=0] lines=[]"
                ),
                new NamedQueryIncludeOp(ParityNamedInclude.OrderWithCustomerAndLines, 99m),
                ParityExpect.Outcome("named-include-single-missing", "null"),
            ]
        );

        // 子の一覧 2 本：注文と、紹介した顧客（自己参照）
        yield return new(
            "named-query-include-children-and-self-reference",
            [.. Basic, new SeedOp(new CustomerRow(3, "Carol", Referrer: 1))],
            [
                new NamedQueryIncludeOp(ParityNamedInclude.CustomersWithOrdersAndReferrals, 1m),
                ParityExpect.Outcome(
                    "named-include-children",
                    "rows=["
                        + $"{NamedAlice} orders=[10(up=none),11(up=none)] referrals=[3] | "
                        + $"{NamedBob} orders=[12(up=none)] referrals=[] | "
                        + "customers/3 name=Carol note=null code='K3' referrer=1 orders=[] referrals=[]]"
                ),
            ]
        );

        // 役割名の 2 本の親参照（owner は必須・watcher は NULL 許容）
        yield return new(
            "named-query-include-role-named-parents",
            [
                .. Basic,
                new SeedOp(new ContactRow(1, "a", 1, Watcher: 2)),
                new SeedOp(new ContactRow(2, "b", 2)),
            ],
            [
                new NamedQueryIncludeOp(ParityNamedInclude.ContactsWithOwnerAndWatcher, 1m),
                ParityExpect.Outcome(
                    "named-include-role-named-parents",
                    "rows=["
                        + "contacts/1 label='a' owner=1 watcher=2 backup=null fallback=null customer_code=null "
                        + $"owner=[{NamedAlice} back=0] watcher=[{NamedBob} back=0] | "
                        + "contacts/2 label='b' owner=2 watcher=null backup=null fallback=null customer_code=null "
                        + $"owner=[{NamedBob} back=0] watcher=none]"
                ),
            ]
        );
    }
}
