using QuickER.Mcp.Tools;
using QuickER.Model;
using ChatStrings = QuickER.AI.Chat.Resources.Strings;

namespace QuickER.Tests.Mcp.Tools;

internal static partial class ToolScenarioRows
{
    /// <summary>
    /// customers（customer_id PK・referrer_id＝自己参照）と orders（customer_id・billing_customer_id）の図。
    /// リレーションは customers→orders の 2 本（FK_orders_customers・FK_orders_billing）と customers の自己参照
    /// （FK_customers_referrer）。方言は sqlite
    /// </summary>
    public static IEnumerable<(string Tool, object Args)> CustomersOrdersRelated =>
        [
            .. Orders,
            OrdersColumn("billing_customer_id", "int"),
            ("add_entity", new { table_name = "customers" }),
            (
                "add_column",
                new
                {
                    table_name = "customers",
                    column_name = "customer_id",
                    data_type = "int",
                    is_primary_key = true,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "customers",
                    column_name = "referrer_id",
                    data_type = "int",
                    is_primary_key = false,
                    is_nullable = true,
                }
            ),
            Relate("customers", "orders", "customer_id", "customer_id", "FK_orders_customers"),
            Relate(
                "customers",
                "orders",
                "customer_id",
                "billing_customer_id",
                "FK_orders_billing"
            ),
            Relate("customers", "customers", "customer_id", "referrer_id", "FK_customers_referrer"),
        ];

    private static (string Tool, object Args) Relate(
        string parent,
        string child,
        string parentColumn,
        string childColumn,
        string constraintName
    ) =>
        (
            "add_relationship",
            new
            {
                source_table = parent,
                target_table = child,
                relationship_type = "OneToMany",
                source_columns = new[] { parentColumn },
                target_columns = new[] { childColumn },
                constraint_name = constraintName,
            }
        );

    /// <summary>
    /// set_query の includes（相手の表と制約名からリレーションと端を引く・判定の正本 QueryIncludeRules の違反を断る）。
    /// 2 つのホストで同じ定義になり、断った呼び出しは図を変えない
    /// </summary>
    private static IEnumerable<ToolRow> QueryIncludeRows()
    {
        yield return IncludeRow(
            "query-set-includes-self-reference-is-child-collection-saves-sqlite",
            "set_query: 自己参照の表は自分の名前で子の一覧の端になり、保存する",
            "customers",
            new object[]
            {
                new { table = "orders", constraint_name = "FK_orders_customers" },
                new { table = "customers" },
            },
            e =>
                e.Ok()
                    .Wrote()
                    .Core.Status(QueryToolStatus.Success)
                    .Core.Errors()
                    .Schema.Kind(
                        "qdef",
                        "qdef customers.Find List id=* impl=Dsl scalar=- result=- cond=- params=() order=() paging=False fields=() sql=() desc=\"\" include=(customers->orders:Child,customers->customers:Child)"
                    )
        );

        foreach (var row in QueryIncludeEndRows())
        {
            yield return row;
        }

        yield return IncludeRow(
            "query-set-includes-chooses-relationship-by-constraint-name-sqlite",
            "set_query: 同じ 2 表の間に 2 本あれば constraint_name で選び、指定順に保存する",
            "orders",
            new object[]
            {
                new { table = "customers", constraint_name = "FK_orders_billing" },
                new { table = "customers", constraint_name = "fk_orders_customers" },
            },
            e =>
                e.Ok()
                    .Wrote()
                    .Core.Errors()
                    .Schema.Kind(
                        "qdef",
                        "qdef orders.Find List id=* impl=Dsl scalar=- result=- cond=- params=() order=() paging=False fields=() sql=() desc=\"\" include=(customers->orders:Parent,customers->orders:Parent)"
                    )
        );

        yield return IncludeRow(
            "query-set-includes-ambiguous-without-constraint-name-fails-sqlite",
            "set_query: 同じ 2 表の間に 2 本あるのに constraint_name が無ければ断る",
            "orders",
            new object[] { new { table = "customers" } },
            e =>
                e.Fails()
                    .Unchanged()
                    .Core.Status(QueryToolStatus.ValidationFailed)
                    .Core.Errors(QueryToolDiagnosticCode.IncludeAmbiguous)
        );

        yield return IncludeRow(
            "query-set-includes-unknown-constraint-name-fails-sqlite",
            "set_query: 相手の表とのリレーションに無い constraint_name は断る",
            "orders",
            new object[] { new { table = "customers", constraint_name = "FK_nope" } },
            e =>
                e.Fails()
                    .Unchanged()
                    .Core.Errors(QueryToolDiagnosticCode.IncludeRelationshipNotFound)
        );

        yield return IncludeRow(
            "query-set-includes-unrelated-table-fails-sqlite",
            "set_query: ナビゲーションでたどれない表（子から子・自己参照の無い表の自分）は断る",
            "orders",
            new object[] { new { table = "orders" } },
            e =>
                e.Fails()
                    .Unchanged()
                    .Core.Errors(QueryToolDiagnosticCode.IncludeRelationshipNotFound)
        );

        yield return IncludeRow(
            "query-set-includes-table-not-found-fails-sqlite",
            "set_query: 図に無い表は断る",
            "orders",
            new object[] { new { table = "nothing" } },
            e => e.Fails().Unchanged().Core.Errors(QueryToolDiagnosticCode.IncludeTableNotFound)
        );

        yield return IncludeRow(
            "query-set-includes-duplicate-fails-sqlite",
            "set_query: 同じナビゲーションを 2 回指定すると断る（判定は QueryIncludeRules の重複）",
            "customers",
            new object[] { new { table = "customers" }, new { table = "customers" } },
            e => e.Fails().Unchanged().Core.Errors(QueryToolDiagnosticCode.IncludeDuplicate)
        );

        yield return Row(
                "query-set-includes-related-key-not-single-fails-sqlite",
                "set_query: 主キーが 1 列でない表（複合主キーの子・主キーの無い子）への includes は、表ごとに名指しして断る"
                    + "（判定は QueryIncludeRules の RelatedKeyNotSingle。候補から引くと「リレーションが無い」に化ける）"
            )
            .Dialect("sqlite")
            .Base([
                .. CustomersOrdersRelated,
                ("add_entity", new { table_name = "order_items" }),
                KeyColumn("order_items", "order_id"),
                KeyColumn("order_items", "item_no"),
                ("add_entity", new { table_name = "order_logs" }),
                (
                    "add_column",
                    new
                    {
                        table_name = "order_logs",
                        column_name = "order_id",
                        data_type = "int",
                        is_primary_key = false,
                        is_nullable = false,
                    }
                ),
                Relate("orders", "order_items", "order_id", "order_id", "FK_order_items_orders"),
                Relate("orders", "order_logs", "order_id", "order_id", "FK_order_logs_orders"),
            ])
            .Call(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "orders",
                    query_name = "Find",
                    returns = "list",
                    includes = new[]
                    {
                        new { table = "order_items" },
                        new { table = "order_logs" },
                    },
                },
                e =>
                    e.Fails()
                        .Unchanged()
                        .Core.Errors(
                            QueryToolDiagnosticCode.IncludeRelatedKeyNotSingle,
                            QueryToolDiagnosticCode.IncludeRelatedKeyNotSingle
                        )
            );

        foreach (var (returns, implementation) in new[] { ("count", "dsl"), ("single", "manual") })
        {
            yield return Row(
                    $"query-set-includes-{returns}-{implementation}-unsupported-shape-fails-sqlite",
                    $"set_query: returns={returns}・implementation={implementation} の includes は断る（一覧・単一の簡易 DSL だけ）"
                )
                .Dialect("sqlite")
                .Base(CustomersOrdersRelated)
                .Call(
                    QueryToolCore.SetQueryToolName,
                    new
                    {
                        table_name = "orders",
                        query_name = "Find",
                        returns,
                        implementation,
                        includes = new[]
                        {
                            new { table = "customers", constraint_name = "FK_orders_customers" },
                        },
                    },
                    e =>
                        e.Fails()
                            .Unchanged()
                            .Core.Status(QueryToolStatus.ValidationFailed)
                            .Core.Errors(QueryToolDiagnosticCode.IncludeUnsupportedShape)
                );
        }

        // include_graph：一覧・単一の簡易 DSL で保存し（includes と重ねられる）、ほかの形は断る。省けば印を持たない
        yield return Row(
                "query-set-include-graph-with-includes-saves-sqlite",
                "set_query: include_graph は includes と重ねて保存する"
            )
            .Dialect("sqlite")
            .Base(CustomersOrdersRelated)
            .Call(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "customers",
                    query_name = "Find",
                    returns = "single",
                    include_graph = true,
                    includes = new[]
                    {
                        new { table = "orders", constraint_name = "FK_orders_customers" },
                    },
                },
                e =>
                    e.Ok()
                        .Wrote()
                        .Core.Status(QueryToolStatus.Success)
                        .Core.Errors()
                        .Schema.Kind(
                            "qdef",
                            "qdef customers.Find Single id=* impl=Dsl scalar=- result=- cond=- params=() order=() paging=False fields=() sql=() desc=\"\" include=(customers->orders:Child) include-graph"
                        )
            );

        yield return Row(
                "query-set-include-graph-false-is-not-stored-sqlite",
                "set_query: include_graph の false は印を持たない（省いたときと同じ）"
            )
            .Dialect("sqlite")
            .Base(CustomersOrdersRelated)
            .Call(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "orders",
                    query_name = "Find",
                    returns = "list",
                    include_graph = false,
                },
                e =>
                    e.Ok()
                        .Wrote()
                        .Core.Errors()
                        .Schema.Kind(
                            "qdef",
                            "qdef orders.Find List id=* impl=Dsl scalar=- result=- cond=- params=() order=() paging=False fields=() sql=() desc=\"\""
                        )
            );

        foreach (
            var (returns, implementation) in new[]
            {
                ("count", "dsl"),
                ("projection", "dsl"),
                ("list", "sql"),
                ("single", "manual"),
            }
        )
        {
            yield return Row(
                    $"query-set-include-graph-{returns}-{implementation}-unsupported-shape-fails-sqlite",
                    $"set_query: returns={returns}・implementation={implementation} の include_graph は断る（一覧・単一の簡易 DSL だけ）"
                )
                .Dialect("sqlite")
                .Base(CustomersOrdersRelated)
                .Call(
                    QueryToolCore.SetQueryToolName,
                    new
                    {
                        table_name = "orders",
                        query_name = "Find",
                        returns,
                        implementation,
                        include_graph = true,
                        sql = implementation == "sql"
                            ? new Dictionary<string, string> { ["sqlite"] = "SELECT * FROM orders" }
                            : null,
                        result_type_name = returns == "projection" ? "OrderRow" : null,
                        fields = returns == "projection"
                            ? new[] { new { name = "Id", source_column = "order_id" } }
                            : null,
                    },
                    e =>
                        e.Fails()
                            .Unchanged()
                            .Core.Status(QueryToolStatus.ValidationFailed)
                            .Core.Errors(QueryToolDiagnosticCode.IncludeGraphUnsupportedShape)
                );
        }

        yield return Row(
                "query-list-shows-include-graph-sqlite",
                "list_queries: IncludeGraph の印を一覧に出す"
            )
            .Dialect("sqlite")
            .Base(CustomersOrdersRelated)
            .Arrange(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "customers",
                    query_name = "Find",
                    returns = "list",
                    include_graph = true,
                }
            )
            .Call(
                QueryToolCore.ListQueriesToolName,
                new { },
                e =>
                    e.Ok()
                        .Core.Check(
                            "Find は IncludeGraph の印を持つ",
                            outcome =>
                                outcome.Listing?.Groups.SelectMany(g => g.Queries).Single()
                                    is { IncludeGraph: true }
                                    ? null
                                    : "IncludeGraph の印が一覧に無い"
                        )
            );

        yield return Row(
                "query-list-shows-includes-sqlite",
                "list_queries: Include を相手の表・端・制約名で一覧に出す"
            )
            .Dialect("sqlite")
            .Base(CustomersOrdersRelated)
            .Arrange(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "orders",
                    query_name = "Find",
                    returns = "single",
                    includes = new[]
                    {
                        new { table = "customers", constraint_name = "FK_orders_customers" },
                    },
                }
            )
            .Call(
                QueryToolCore.ListQueriesToolName,
                new { },
                e =>
                    e.Ok()
                        .Core.Check(
                            "Find の Include は customers・Parent・FK_orders_customers",
                            outcome =>
                                outcome.Listing?.Groups.SelectMany(g => g.Queries).Single().Includes
                                    is [
                                        {
                                            TableName: "customers",
                                            End: QueryIncludeEnd.Parent,
                                            ConstraintName: "FK_orders_customers",
                                        },
                                    ]
                                    ? null
                                    : "Include の要約が違う"
                        )
            );
    }

    /// <summary>
    /// set_query の includes の end（親・子の端の選び方）。自己参照は end で端を選び、省けば子になる。
    /// ほかのリレーションに合わない端を付けた指定と、知らない値は断る
    /// </summary>
    private static IEnumerable<ToolRow> QueryIncludeEndRows()
    {
        foreach (
            var (name, summary, includes, expected) in new (string, string, object[], string)[]
            {
                (
                    "parent",
                    "end=parent は親参照",
                    [new { table = "customers", end = "parent" }],
                    "customers->customers:Parent"
                ),
                (
                    "child",
                    "end=child は省いたときと同じ子の一覧",
                    [new { table = "customers", end = "child" }],
                    "customers->customers:Child"
                ),
                (
                    "both-ends",
                    "2 件で両方の端を指定順に",
                    [new { table = "customers", end = "parent" }, new { table = "customers" }],
                    "customers->customers:Parent,customers->customers:Child"
                ),
                (
                    "letter-case-and-spaces",
                    "end の大文字小文字と前後の空白は見ない",
                    [new { table = "customers", end = " Parent " }],
                    "customers->customers:Parent"
                ),
                (
                    "blank",
                    "空の end は省いたときと同じ",
                    [new { table = "customers", end = " " }],
                    "customers->customers:Child"
                ),
            }
        )
        {
            yield return IncludeRow(
                $"query-set-includes-end-self-reference-{name}-saves-sqlite",
                $"set_query: 自己参照の includes は、{summary}として保存する",
                "customers",
                includes,
                e => e.Ok().Wrote().Core.Errors().Schema.Kind("qdef", IncludeQuery(expected))
            );
        }

        yield return IncludeRow(
            "query-set-includes-end-matching-other-table-child-saves-sqlite",
            "set_query: 自己参照でない相手に合う端（child）を付けた includes は、省いたときと同じに保存する",
            "customers",
            [
                new
                {
                    table = "orders",
                    constraint_name = "FK_orders_customers",
                    end = "child",
                },
            ],
            e =>
                e.Ok()
                    .Wrote()
                    .Core.Errors()
                    .Schema.Kind("qdef", IncludeQuery("customers->orders:Child"))
        );

        yield return IncludeRow(
            "query-set-includes-end-matching-other-table-parent-saves-sqlite",
            "set_query: 自己参照でない相手に合う端（parent）を付けた includes は、省いたときと同じに保存する",
            "orders",
            [
                new
                {
                    table = "customers",
                    constraint_name = "FK_orders_customers",
                    end = "parent",
                },
            ],
            e =>
                e.Ok()
                    .Wrote()
                    .Core.Errors()
                    .Schema.Kind(
                        "qdef",
                        IncludeQuery("customers->orders:Parent")
                            .Replace("customers.Find", "orders.Find")
                    )
        );

        foreach (
            var (table, related, end) in new[]
            {
                ("customers", "orders", "parent"),
                ("orders", "customers", "child"),
            }
        )
        {
            yield return IncludeRow(
                $"query-set-includes-end-mismatch-{end}-fails-sqlite",
                $"set_query: 自己参照でない相手に合わない端（{end}）を付けた includes は、表と端を名指しして断る（2 本あっても曖昧とは言わない）",
                table,
                [new { table = related, end }],
                e =>
                    e.Fails()
                        .Unchanged()
                        .Core.Status(QueryToolStatus.ValidationFailed)
                        .Core.Errors(QueryToolDiagnosticCode.IncludeEndMismatch)
                        .ResultContainsByHost(
                            gui: string.Format(
                                ChatStrings.QueryTool_Diag_IncludeEndMismatch,
                                related,
                                end
                            ),
                            file: $"includes table '{related}' is not a {end} of this table"
                        )
            );
        }

        // 形の検査（ToolArgumentShape）は enum の値を見ないので、知らない値はツールが自分で断る
        foreach (
            var (table, related) in new[] { ("customers", "customers"), ("orders", "customers") }
        )
        {
            yield return IncludeRow(
                $"query-set-includes-end-unknown-value-on-{table}-fails-sqlite",
                "set_query: includes の end が parent・child のどちらでもなければ、自己参照かに依らず値を名指しして断る",
                table,
                [
                    new
                    {
                        table = related,
                        constraint_name = table == "orders"
                            ? "FK_orders_customers"
                            : "FK_customers_referrer",
                        end = "parents",
                    },
                ],
                e =>
                    e.Fails()
                        .Unchanged()
                        .Core.Status(QueryToolStatus.ValidationFailed)
                        .Core.Errors(QueryToolDiagnosticCode.IncludeInvalidEnd)
                        .ResultContainsByHost(
                            gui: string.Format(
                                ChatStrings.QueryTool_Diag_IncludeInvalidEnd,
                                related,
                                "parents"
                            ),
                            file: "end must be 'parent' or 'child' (got 'parents')"
                        )
            );
        }

        (string Tool, object Args)[] twoSelfReferences =
        [
            .. CustomersOrdersRelated,
            (
                "add_column",
                new
                {
                    table_name = "customers",
                    column_name = "billing_id",
                    data_type = "int",
                    is_primary_key = false,
                    is_nullable = true,
                }
            ),
            Relate("customers", "customers", "customer_id", "billing_id", "FK_customers_billing"),
        ];

        yield return Row(
                "query-set-includes-end-two-self-references-need-constraint-name-sqlite",
                "set_query: 自己参照が 2 本あれば、end を付けても constraint_name が要る"
            )
            .Dialect("sqlite")
            .Base(twoSelfReferences)
            .Call(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "customers",
                    query_name = "Find",
                    returns = "list",
                    includes = new[] { new { table = "customers", end = "parent" } },
                },
                e => e.Fails().Unchanged().Core.Errors(QueryToolDiagnosticCode.IncludeAmbiguous)
            );

        yield return Row(
                "query-set-includes-end-two-self-references-chosen-by-constraint-name-sqlite",
                "set_query: 2 本の自己参照は constraint_name と end の組で選び、一覧に端と制約名が出る"
            )
            .Dialect("sqlite")
            .Base(twoSelfReferences)
            .Arrange(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "customers",
                    query_name = "Find",
                    returns = "list",
                    includes = new[]
                    {
                        new
                        {
                            table = "customers",
                            constraint_name = "FK_customers_billing",
                            end = "parent",
                        },
                        new
                        {
                            table = "customers",
                            constraint_name = "FK_customers_referrer",
                            end = "child",
                        },
                    },
                }
            )
            .Call(
                QueryToolCore.ListQueriesToolName,
                new { },
                e =>
                    e.Ok()
                        .Core.Check(
                            "Find の Include は billing の親・referrer の子の順",
                            outcome =>
                                outcome.Listing?.Groups.SelectMany(g => g.Queries).Single().Includes
                                    is [
                                        {
                                            TableName: "customers",
                                            End: QueryIncludeEnd.Parent,
                                            ConstraintName: "FK_customers_billing",
                                        },
                                        {
                                            TableName: "customers",
                                            End: QueryIncludeEnd.Child,
                                            ConstraintName: "FK_customers_referrer",
                                        },
                                    ]
                                    ? null
                                    : "Include の要約が違う"
                        )
            );

        yield return Row(
                "query-set-includes-end-chooses-between-opposite-relationships-sqlite",
                "set_query: 同じ 2 表の間に向きの違うリレーションがあれば、end だけで選べる"
            )
            .Dialect("sqlite")
            .Base([
                .. CustomersOrdersRelated,
                (
                    "add_column",
                    new
                    {
                        table_name = "customers",
                        column_name = "last_order_id",
                        data_type = "int",
                        is_primary_key = false,
                        is_nullable = true,
                    }
                ),
                Relate(
                    "orders",
                    "customers",
                    "order_id",
                    "last_order_id",
                    "FK_customers_last_order"
                ),
            ])
            .Call(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "customers",
                    query_name = "Find",
                    returns = "list",
                    includes = new[] { new { table = "orders", end = "parent" } },
                },
                e =>
                    e.Ok()
                        .Wrote()
                        .Core.Errors()
                        .Schema.Kind("qdef", IncludeQuery("orders->customers:Parent"))
            );
    }

    /// <summary>customers の一覧の簡易 DSL のクエリ Find が、<paramref name="includes"/> の Include だけを持つ図の写し</summary>
    private static string IncludeQuery(string includes) =>
        $"qdef customers.Find List id=* impl=Dsl scalar=- result=- cond=- params=() order=() paging=False fields=() sql=() desc=\"\" include=({includes})";

    /// <summary>表 <paramref name="table"/> へ主キーの int の列を足す呼び出し</summary>
    private static (string Tool, object Args) KeyColumn(string table, string column) =>
        (
            "add_column",
            new
            {
                table_name = table,
                column_name = column,
                data_type = "int",
                is_primary_key = true,
                is_nullable = false,
            }
        );

    /// <summary>includes を持つ一覧の簡易 DSL のクエリ Find を、表 <paramref name="table"/> に定義する行</summary>
    private static ToolRow IncludeRow(
        string id,
        string description,
        string table,
        object[] includes,
        Action<ToolExpect> expect
    ) =>
        Row(id, description)
            .Dialect("sqlite")
            .Base(CustomersOrdersRelated)
            .Call(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = table,
                    query_name = "Find",
                    returns = "list",
                    includes,
                },
                expect
            );
}
