using QuickER.Mcp.Tools;
using ChatStrings = QuickER.AI.Chat.Resources.Strings;

namespace QuickER.Tests.Mcp.Tools;

internal static partial class ToolScenarioRows
{
    /// <summary>
    /// orders に customers（customer_id PK・name）と sales.regions（region_code PK）を足した図
    /// （パラメータがほかの表の列から型を借りる行の前提・方言は sqlite）
    /// </summary>
    private static IEnumerable<(string Tool, object Args)> OrdersWithLookups =>
        [
            .. Orders,
            ("add_entity", new { table_name = "customers" }),
            (
                "add_column",
                new
                {
                    table_name = "customers",
                    column_name = "customer_id",
                    data_type = "int",
                    is_primary_key = true,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "customers",
                    column_name = "name",
                    data_type = "nvarchar(50)",
                }
            ),
            ("add_entity", new { table_name = "sales.regions" }),
            (
                "add_column",
                new
                {
                    table_name = "sales.regions",
                    column_name = "region_code",
                    data_type = "nvarchar(10)",
                    is_primary_key = true,
                }
            ),
        ];

    /// <summary>
    /// set_query の source_table（パラメータがほかの表の列から型を借りる）と、list_queries の借りた表の表示
    /// （範囲の正本は <c>QueryParameterSources</c>。両ホスト）
    /// </summary>
    private static IEnumerable<ToolRow> QueryParameterBorrowRows()
    {
        // 表名の照合は table_name と同じ（大文字小文字・前後の空白を無視・スキーマで修飾した名前もそのまま引く）
        yield return Row(
                "query-set-parameter-source-table-borrows-other-table-column-sqlite",
                "set_query: パラメータの source_table が名指す表の列から型を借りて保存する（スキーマ修飾の表名・大文字小文字違いも引く）"
            )
            .Dialect("sqlite")
            .Base(OrdersWithLookups)
            .Call(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "orders",
                    query_name = "ByCustomerAndRegion",
                    returns = "list",
                    condition = "customer_id = @customerId AND memo = @regionCode",
                    parameters = new object[]
                    {
                        new
                        {
                            name = "customerId",
                            source_column = "customer_id",
                            source_table = " Customers ",
                        },
                        new
                        {
                            name = "regionCode",
                            source_column = "region_code",
                            source_table = "sales.regions",
                        },
                    },
                },
                e =>
                    e.Ok()
                        .Wrote()
                        .Core.Errors()
                        .Schema.Kind(
                            "qdef",
                            "qdef orders.ByCustomerAndRegion List id=* impl=Dsl scalar=- result=- cond=\"customer_id = @customerId AND memo = @regionCode\" params=(customerId:-@customers.customer_id,regionCode:-@sales.regions.region_code) order=() paging=False fields=() sql=() desc=\"\""
                        )
            );

        // source_table を省けば今どおりクエリの表の列（同じ名前の列がほかの表にあっても借りない）
        yield return Row(
                "query-set-parameter-source-table-omitted-uses-query-table-sqlite",
                "set_query: source_table を省いたパラメータは、ほかの表に同じ名前の列があってもクエリの表の列を参照する"
            )
            .Dialect("sqlite")
            .Base(OrdersWithLookups)
            .Call(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "orders",
                    query_name = "ByCustomer",
                    returns = "list",
                    condition = "customer_id = @customerId",
                    parameters = new[]
                    {
                        new { name = "customerId", source_column = "customer_id" },
                    },
                },
                e =>
                    e.Ok()
                        .Wrote()
                        .Core.Errors()
                        .Schema.Kind(
                            "qdef",
                            "qdef orders.ByCustomer List id=* impl=Dsl scalar=- result=- cond=\"customer_id = @customerId\" params=(customerId:-@customer_id) order=() paging=False fields=() sql=() desc=\"\""
                        )
            );

        yield return QueryValidationRow(
            "query-set-parameter-source-table-not-found-fails-sqlite",
            "set_query: パラメータの source_table が図に無ければ、表名を名指しして保存拒否",
            new
            {
                table_name = "orders",
                query_name = "X",
                returns = "list",
                parameters = new[]
                {
                    new
                    {
                        name = "p",
                        source_column = "customer_id",
                        source_table = "no_such_table",
                    },
                },
            },
            QueryToolDiagnosticCode.ParameterSourceTableNotFound,
            e =>
                e.ResultContainsByHost(
                    gui: string.Format(
                        ChatStrings.QueryTool_Diag_ParameterSourceTableNotFound,
                        "p",
                        "no_such_table"
                    ),
                    file: "source_table 'no_such_table' not found"
                )
        );

        // クエリの表にある列でも、source_table の表に無ければ断る（列は source_table の表で引く）
        yield return Row(
                "query-set-parameter-source-table-column-not-found-fails-sqlite",
                "set_query: source_column が source_table の表に無ければ、その表を名指しして保存拒否（クエリの表にある列でも断る）"
            )
            .Dialect("sqlite")
            .Base(OrdersWithLookups)
            .Call(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "orders",
                    query_name = "X",
                    returns = "list",
                    parameters = new[]
                    {
                        new
                        {
                            name = "p",
                            source_column = "amount",
                            source_table = "customers",
                        },
                    },
                },
                e =>
                    e.Fails()
                        .Unchanged()
                        .Core.Status(QueryToolStatus.ValidationFailed)
                        .CoreErrorsContain(QueryToolDiagnosticCode.ParameterSourceColumnNotFound)
                        .ResultContainsByHost(
                            gui: string.Format(
                                ChatStrings.QueryTool_Diag_ParameterSourceColumnNotFound,
                                "p",
                                "amount",
                                "customers"
                            ),
                            file: "source_column 'amount' not found in table 'customers'"
                        )
            );

        yield return QueryValidationRow(
            "query-set-parameter-source-table-without-column-fails-sqlite",
            "set_query: source_column の無い source_table（type と組む）は保存拒否",
            new
            {
                table_name = "orders",
                query_name = "X",
                returns = "list",
                parameters = new[]
                {
                    new
                    {
                        name = "p",
                        type = "int32",
                        source_table = "orders",
                    },
                },
            },
            QueryToolDiagnosticCode.ParameterSourceTableWithoutColumn,
            e =>
                e.ResultContainsByHost(
                    gui: string.Format(
                        ChatStrings.QueryTool_Diag_ParameterSourceTableWithoutColumn,
                        "p"
                    ),
                    file: "source_table requires source_column"
                )
        );

        // 射影フィールドはクエリの表の列だけを写すので、source_table を断る（クエリの表を名指しても断る）
        yield return QueryValidationRow(
            "query-set-projection-field-source-table-fails-sqlite",
            "set_query: 射影フィールドの source_table は保存拒否",
            new
            {
                table_name = "orders",
                query_name = "X",
                returns = "projection",
                result_type_name = "OrderRow",
                fields = new[]
                {
                    new
                    {
                        name = "OrderId",
                        source_column = "order_id",
                        source_table = "orders",
                    },
                },
            },
            QueryToolDiagnosticCode.ProjectionFieldSourceTableNotAccepted,
            e =>
                e.ResultContainsByHost(
                    gui: string.Format(
                        ChatStrings.QueryTool_Diag_ProjectionFieldSourceTableNotAccepted,
                        "OrderId"
                    ),
                    file: "source_table is not accepted"
                )
        );

        // 一覧は、ほかの表の列から借りたパラメータだけ「表.列」で書く（クエリの表の列は列名だけ）
        yield return Row(
                "query-list-borrowed-parameter-shows-table-sqlite",
                "list_queries: ほかの表の列から型を借りたパラメータに表名を添え、クエリの表の列のパラメータは列名だけを示す"
            )
            .Dialect("sqlite")
            .Base(OrdersWithLookups)
            .Arrange(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "orders",
                    query_name = "ByCustomer",
                    returns = "list",
                    condition = "customer_id = @customerId AND amount = @amount",
                    parameters = new object[]
                    {
                        new
                        {
                            name = "customerId",
                            source_column = "customer_id",
                            source_table = "customers",
                        },
                        new { name = "amount", source_column = "amount" },
                    },
                }
            )
            .Call(
                QueryToolCore.ListQueriesToolName,
                new { },
                e =>
                    e.Ok()
                        .ResultContainsByHost(
                            gui: string.Format(
                                ChatStrings.QueryTool_ColumnRef,
                                "customers.customer_id"
                            ),
                            file: "column customers.customer_id"
                        )
                        .ResultContainsByHost(
                            gui: string.Format(ChatStrings.QueryTool_ColumnRef, "amount"),
                            file: "column amount"
                        )
                        .Core.Check(
                            "パラメータの借りた表は customers・なし、列名は customer_id・amount",
                            outcome =>
                            {
                                var parameters = outcome
                                    .Listing?.Groups.SelectMany(g => g.Queries)
                                    .Single()
                                    .Parameters;

                                return
                                    parameters is not null
                                    && parameters
                                        .Select(p => (p.SourceTableName, p.ColumnName))
                                        .SequenceEqual([
                                            ("customers", "customer_id"),
                                            (null, "amount"),
                                        ])
                                    ? null
                                    : "パラメータの借りた表と列名の要約が違う";
                            }
                        )
            );

        // 列の削除：ほかの表のクエリが型を借りたパラメータも名指しする（同じ名前の列を自分の表で使うクエリは名指ししない）
        yield return Row(
                "query-borrowed-column-remove-names-other-table-query-sqlite",
                "remove_column: 削除した列から型を借りるほかの表のクエリを「表.クエリ」で名指しし、自分の表の同じ名前の列を使うクエリは名指ししない"
            )
            .Dialect("sqlite")
            .Base(OrdersWithLookups)
            .Arrange(QueryToolCore.SetQueryToolName, BorrowingOrdersQuery)
            .Arrange(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "orders",
                    query_name = "ByOwnCustomer",
                    returns = "list",
                    condition = "customer_id = @customerId",
                    parameters = new[]
                    {
                        new { name = "customerId", source_column = "customer_id" },
                    },
                }
            )
            .Call(
                "remove_column",
                new { table_name = "customers", column_name = "customer_id" },
                e =>
                    e.Ok()
                        .Result.Contains(
                            "Named queries on other tables use the removed column 'customers.customer_id' as a parameter type: orders.ByCustomer (parameter 'customerId'). Fix them with set_query or remove them with remove_query."
                        )
                        .Result.Absent("ByOwnCustomer", "Named queries on table 'customers'")
            );

        // 自分の表のクエリとほかの表のクエリの両方：自分の表の文が先、ほかの表の文が後
        yield return Row(
                "query-borrowed-column-remove-names-own-and-other-table-queries-sqlite",
                "remove_column: 自分の表のクエリの文の後ろに、型を借りたほかの表のクエリの文を続ける"
            )
            .Dialect("sqlite")
            .Base(OrdersWithLookups)
            .Arrange(QueryToolCore.SetQueryToolName, BorrowingOrdersQuery)
            .Arrange(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "customers",
                    query_name = "ById",
                    returns = "single",
                    condition = "customer_id = @id",
                    parameters = new[] { new { name = "id", source_column = "customer_id" } },
                }
            )
            .Call(
                "remove_column",
                new { table_name = "customers", column_name = "customer_id" },
                e =>
                    e.Ok()
                        .Result.Contains(
                            "Named queries on table 'customers' still refer to the removed column 'customer_id': ById (parameter 'id', condition). Named queries on other tables use it as a parameter type: orders.ByCustomer (parameter 'customerId'). Fix them with set_query or remove them with remove_query."
                        )
            );

        // 表の削除：その表の列から型を借りるほかの表のクエリを名指しする（表と一緒に消すその表のクエリは数えない）
        yield return Row(
                "query-borrowed-table-remove-names-other-table-query-sqlite",
                "remove_entity: 削除した表の列から型を借りるほかの表のクエリを名指しし、表と一緒に消すその表のクエリは名指ししない"
            )
            .Dialect("sqlite")
            .Base(OrdersWithLookups)
            .Arrange(QueryToolCore.SetQueryToolName, BorrowingOrdersQuery)
            .Arrange(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "customers",
                    query_name = "ById",
                    returns = "single",
                    condition = "customer_id = @id",
                    parameters = new[] { new { name = "id", source_column = "customer_id" } },
                }
            )
            .Call(
                "remove_entity",
                new { table_name = "customers" },
                e =>
                    e.Ok()
                        .Result.Contains(
                            "Named queries on other tables use columns of the removed table 'customers' as parameter types: orders.ByCustomer (parameter 'customerId'). Fix them with set_query or remove them with remove_query."
                        )
                        .Result.Absent("customers.ById", "(parameter 'id')")
                        .Schema.Kind("qdef", "qdef orders.ByCustomer *")
            );

        // 型を借りるクエリが無ければ、表の削除の応答は今のまま
        yield return Row(
                "query-borrowed-table-remove-without-borrowing-adds-no-note-sqlite",
                "remove_entity: 削除した表の列から型を借りるクエリが無ければ、パラメータの型の文を足さない"
            )
            .Dialect("sqlite")
            .Base(OrdersWithLookups)
            .Arrange(QueryToolCore.SetQueryToolName, BorrowingOrdersQuery)
            .Call(
                "remove_entity",
                new { table_name = "sales.regions" },
                e => e.Ok().Result.Absent("parameter type")
            );
    }

    /// <summary>orders のクエリ ByCustomer（パラメータ customerId が customers.customer_id から型を借りる）</summary>
    private static object BorrowingOrdersQuery =>
        new
        {
            table_name = "orders",
            query_name = "ByCustomer",
            returns = "list",
            condition = "customer_id = @customerId",
            parameters = new[]
            {
                new
                {
                    name = "customerId",
                    source_column = "customer_id",
                    source_table = "customers",
                },
            },
        };
}
