using QuickER.Mcp.Tools;

namespace QuickER.Tests.Mcp.Tools;

internal static partial class ToolScenarioRows
{
    /// <summary>
    /// 図の編集で使えなくなった Include の名指し（両ホストが呼び出しの前後で同じ判定 QueryIncludeBreaks を通す）。
    /// Include を持つクエリは orders.Find（customers の親参照・条件で customer_id を参照）と customers.WithOrders（orders の子の一覧）。
    /// どちらも FK_orders_customers を辿る
    /// </summary>
    private static IEnumerable<ToolRow> QueryIncludeBreakRows()
    {
        const string ParentInclude = "orders.Find includes customers (parent, FK_orders_customers)";
        const string ChildInclude =
            "customers.WithOrders includes orders (child, FK_orders_customers)";
        const string Removed = "the relationship was removed";

        yield return IncludeBreakRow(
                "query-include-break-relationship-remove-names-both-ends-sqlite",
                "remove_relationship: 辿るリレーションを消すと、親参照と子の一覧の Include を理由つきで名指しし、クエリは書き換えない"
            )
            .Call(
                "remove_relationship",
                RemoveRelationshipArgs("customers", "orders", "FK_orders_customers"),
                e =>
                    e.Ok()
                        .Result.Contains(
                            $"Named queries can no longer use these includes: {ParentInclude}: {Removed}; {ChildInclude}: {Removed}. Fix them with set_query."
                        )
                        .Schema.Count("qdef orders.Find * include=(*)", 1)
                        .Schema.Count("qdef customers.WithOrders * include=(*)", 1)
            );

        yield return IncludeBreakRow(
                "query-include-break-column-remove-clears-pairs-after-column-note-sqlite",
                "remove_column: 列ペアの列を消すと、列の削除の注意文の後ろに、ナビゲーションを作らなくなった Include を名指しする"
            )
            .Call(
                "remove_column",
                new { table_name = "orders", column_name = "customer_id" },
                e =>
                    e.Ok()
                        .Result.Like(
                            $"*still refer to the removed column 'customer_id': Find (condition). Fix them with set_query or remove them with remove_query. Named queries can no longer use these includes: {ParentInclude}: the relationship no longer makes a navigation*; {ChildInclude}: the relationship no longer makes a navigation*. Fix them with set_query."
                        )
            );

        yield return IncludeBreakRow(
                "query-include-break-primary-key-composite-names-related-key-sqlite",
                "set_primary_key: 辿った先の表の主キーを 2 列にすると、その表へ辿る Include だけを名指しする（相手の表の主キーが 1 列の Include は名指ししない）"
            )
            .Call(
                "set_primary_key",
                new { table_name = "customers", columns = new[] { "customer_id", "referrer_id" } },
                e =>
                    e.Ok()
                        .Result.Contains(
                            $"Named queries can no longer use these includes: {ParentInclude}: table 'customers' no longer has a single-column primary key. Fix them with set_query."
                        )
                        .Result.Absent("customers.WithOrders includes")
            );

        yield return IncludeBreakRow(
                "query-include-break-table-remove-skips-queries-removed-with-table-sqlite",
                "remove_entity: 表を消すと、ほかの表のクエリの Include を名指しし、表と一緒に消えるクエリは名指ししない"
            )
            .Call(
                "remove_entity",
                new { table_name = "orders" },
                e =>
                    e.Ok()
                        .Result.Contains(
                            $"Named queries can no longer use these includes: {ChildInclude}: {Removed}. Fix them with set_query."
                        )
                        .Result.Absent("orders.Find includes")
            );

        yield return IncludeBreakRow(
                "query-include-break-already-broken-is-not-repeated-sqlite",
                "前の呼び出しで使えなくなった Include は、関係の無い次の呼び出しで繰り返し名指ししない（使える Include が残る図で、前の時点を見ずに今使えない Include を全部名指しすると赤）"
            )
            .Arrange(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "orders",
                    query_name = "ByBilling",
                    returns = "list",
                    includes = new[]
                    {
                        new { table = "customers", constraint_name = "FK_orders_billing" },
                    },
                }
            )
            .Arrange(
                "remove_relationship",
                RemoveRelationshipArgs("customers", "orders", "FK_orders_customers")
            )
            .Call(
                "add_column",
                new
                {
                    table_name = "customers",
                    column_name = "memo",
                    data_type = "nvarchar(50)",
                    is_primary_key = false,
                    is_nullable = true,
                },
                e => e.Ok().Result.Absent("can no longer use")
            );

        yield return IncludeBreakRow(
                "query-include-break-set-relationship-type-many-to-many-names-includes-sqlite",
                "set_relationship_property: 辿るリレーションを多対多へ変えると、ナビゲーションを作らなくなった親参照と子の一覧の Include を名指しする"
            )
            .Call(
                "set_relationship_property",
                new
                {
                    source_table = "customers",
                    target_table = "orders",
                    constraint_name = "FK_orders_customers",
                    relationship_type = "ManyToMany",
                },
                e =>
                    e.Ok()
                        .Result.Like(
                            $"*Named queries can no longer use these includes: {ParentInclude}: the relationship no longer makes a navigation*; {ChildInclude}: the relationship no longer makes a navigation*. Fix them with set_query."
                        )
                        .Schema.Count("qdef orders.Find * include=(*)", 1)
            );

        yield return IncludeBreakRow(
                "query-include-break-other-relationship-change-adds-no-note-sqlite",
                "Include が辿らないリレーションを消しても、Include の注意文を足さない"
            )
            .Call(
                "remove_relationship",
                RemoveRelationshipArgs("customers", "orders", "FK_orders_billing"),
                e => e.Ok().Result.Absent("can no longer use")
            );
    }

    /// <summary>Include を持つクエリ 2 本を定義した <see cref="CustomersOrdersRelated"/> の図の行</summary>
    private static ToolRow IncludeBreakRow(string id, string description) =>
        Row(id, description)
            .Dialect("sqlite")
            .Base(CustomersOrdersRelated)
            .Arrange(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "orders",
                    query_name = "Find",
                    returns = "list",
                    condition = "customer_id = 1",
                    includes = new[]
                    {
                        new { table = "customers", constraint_name = "FK_orders_customers" },
                    },
                }
            )
            .Arrange(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "customers",
                    query_name = "WithOrders",
                    returns = "list",
                    includes = new[]
                    {
                        new { table = "orders", constraint_name = "FK_orders_customers" },
                    },
                }
            );
}
