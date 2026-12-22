using QuickER.Mcp.Tools;
using ChatStrings = QuickER.AI.Chat.Resources.Strings;

namespace QuickER.Tests.Mcp.Tools;

internal static partial class ToolScenarioRows
{
    /// <summary>set_query が警告つきで保存する（使われない入力・方式に合わない入力）</summary>
    private static IEnumerable<ToolRow> QueryWarningRows()
    {
        // 警告のパラメータ名は応答の構造にだけあるので Core.Check で見る
        yield return Row(
                "query-set-dsl-unused-parameter-warns-structured-sqlite",
                "SetQuery: DSL の宣言済み未使用パラメータは警告付きで成功する"
            )
            .Dialect("sqlite")
            .Base(Orders)
            .Call(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "orders",
                    query_name = "GetByCustomer",
                    returns = "list",
                    condition = "customer_id = @customerId",
                    parameters = new[]
                    {
                        new { name = "customerId", type = "int32" },
                        new { name = "unused", type = "int32" },
                    },
                },
                e =>
                    e.Ok()
                        .Wrote()
                        .Core.Warnings(QueryToolDiagnosticCode.ParameterUnusedInCondition)
                        .Core.Check(
                            "警告のパラメータ名は unused",
                            outcome =>
                                outcome.Warnings.Single().Name == "unused"
                                    ? null
                                    : $"名前が {outcome.Warnings.Single().Name}"
                        )
                        .Schema.Kind("qdef", "qdef orders.GetByCustomer *")
            );

        yield return Row(
                "query-set-dsl-unused-parameter-warns-sqlite",
                "set_query: DSL の宣言済み未使用パラメータは警告付きで保存継続"
            )
            .Dialect("sqlite")
            .Base(Orders)
            .Call(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "orders",
                    query_name = "X",
                    returns = "list",
                    condition = "customer_id = @customerId",
                    parameters = new[]
                    {
                        new { name = "customerId", type = "int32" },
                        new { name = "unused", type = "int32" },
                    },
                },
                e =>
                    e.Ok()
                        .Wrote()
                        .Result.Contains("unused")
                        .ResultContainsByHost(
                            gui: string.Format(
                                ChatStrings.QueryTool_Warning,
                                string.Format(
                                    ChatStrings.QueryTool_Diag_ParameterUnusedInCondition,
                                    "unused"
                                )
                            ),
                            file: "Warning"
                        )
                        .Schema.Kind("qdef", "qdef orders.X *")
            );

        // 警告の方言と描画前の文は応答の構造にだけあるので Core.Check で見る
        yield return Row(
                "query-set-raw-sql-unused-parameter-warns-structured-sqlite",
                "SetQuery: 生 SQL の未使用パラメータは方言付き警告で成功する"
            )
            .Dialect("sqlite")
            .Base(Orders)
            .Call(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "orders",
                    query_name = "ListSql",
                    returns = "list",
                    implementation = "sql",
                    sql = new Dictionary<string, string> { ["sqlite"] = "SELECT * FROM orders" },
                    parameters = new[] { new { name = "unused", type = "int32" } },
                },
                e =>
                    e.Ok()
                        .Wrote()
                        .Core.Warnings(QueryToolDiagnosticCode.RawSqlDiagnostic)
                        .Core.Check(
                            "警告は方言 sqlite・描画前の文があり英語で描ける",
                            outcome =>
                                outcome.Warnings.Single()
                                    is { Dialect: "sqlite", DetailText: { } text }
                                && !string.IsNullOrWhiteSpace(text.FormatEnglish())
                                    ? null
                                    : $"警告が {outcome.Warnings.Single()}"
                        )
                        .Schema.Kind("qdef", "qdef orders.ListSql *")
            );

        yield return Row(
                "query-set-raw-sql-unused-parameter-warns-sqlite",
                "set_query: 生 SQL の未使用パラメータは警告付きで保存継続"
            )
            .Dialect("sqlite")
            .Base(Orders)
            .Call(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "orders",
                    query_name = "X",
                    returns = "list",
                    implementation = "sql",
                    sql = new Dictionary<string, string> { ["sqlite"] = "SELECT * FROM orders" },
                    parameters = new[] { new { name = "unused", type = "int32" } },
                },
                e =>
                    e.Ok()
                        .Wrote()
                        .ResultContainsByHost(
                            gui: ChatStrings.QueryTool_Warning.Replace("{0}", string.Empty).Trim(),
                            file: "Warning"
                        )
                        .Schema.Kind("qdef", "qdef orders.X *")
            );

        // 警告の Detail（渡した方式）は応答の構造にだけあるので Core.Check で見る
        foreach (var implementation in new[] { "dsl", "manual" })
        {
            yield return Row(
                    $"query-set-sql-for-other-implementation-is-dropped-with-warning-{implementation}-sqlite",
                    "SetQuery: sql 方式以外で渡した SQL は保存せず警告する"
                )
                .Dialect("sqlite")
                .Base(Orders)
                .Call(
                    QueryToolCore.SetQueryToolName,
                    new
                    {
                        table_name = "orders",
                        query_name = "ListAll",
                        returns = "list",
                        implementation,
                        sql = new Dictionary<string, string>
                        {
                            ["sqlite"] = "SELECT * FROM orders",
                        },
                    },
                    e =>
                        e.Ok()
                            .Wrote()
                            .Core.Warnings(QueryToolDiagnosticCode.SqlIgnoredForImplementation)
                            .Core.Check(
                                $"警告の Detail は {implementation}",
                                outcome =>
                                    outcome.Warnings.Single().Detail == implementation
                                        ? null
                                        : $"Detail が {outcome.Warnings.Single().Detail}"
                            )
                            .Schema.Kind("qdef", "qdef orders.ListAll * sql=() *")
                );
        }

        foreach (var implementation in new[] { "sql", "manual" })
        {
            yield return Row(
                    $"query-set-condition-for-other-implementation-warns-{implementation}-sqlite",
                    "SetQuery: dsl 方式以外で渡した condition は警告する（保存しないのは従来どおり）"
                )
                .Dialect("sqlite")
                .Base(Orders)
                .Call(
                    QueryToolCore.SetQueryToolName,
                    new
                    {
                        table_name = "orders",
                        query_name = "ListAll",
                        returns = "list",
                        implementation,
                        condition = "customer_id = 1",
                        sql = new Dictionary<string, string>
                        {
                            ["sqlite"] = "SELECT * FROM orders",
                        },
                    },
                    e =>
                        e.Ok()
                            .Wrote()
                            .CoreWarningsContain(
                                QueryToolDiagnosticCode.ConditionIgnoredForImplementation
                            )
                            .Core.Check(
                                $"condition の警告の Detail は {implementation}",
                                outcome =>
                                    outcome
                                        .Warnings.Single(warning =>
                                            warning.Code
                                            == QueryToolDiagnosticCode.ConditionIgnoredForImplementation
                                        )
                                        .Detail == implementation
                                        ? null
                                        : "Detail が違う"
                            )
                            .Schema.Kind("qdef", "qdef orders.ListAll * cond=- *")
                );
        }

        foreach (
            var (shape, sql) in new (string Shape, string? Sql)[]
            {
                ("missing", null),
                ("blank", "   "),
            }
        )
        {
            object args = sql is null
                ? new
                {
                    table_name = "orders",
                    query_name = "ListAll",
                    returns = "list",
                    implementation = "sql",
                }
                : new
                {
                    table_name = "orders",
                    query_name = "ListAll",
                    returns = "list",
                    implementation = "sql",
                    sql = new Dictionary<string, string> { ["sqlite"] = sql },
                };

            yield return Row(
                    $"query-set-sql-implementation-without-sql-warns-{shape}-sqlite",
                    "SetQuery: sql 方式で中身のある SQL が無ければ全方言が手動実装になる旨を警告する"
                )
                .Dialect("sqlite")
                .Base(Orders)
                .Call(
                    QueryToolCore.SetQueryToolName,
                    args,
                    e =>
                        e.Ok()
                            .Wrote()
                            .CoreWarningsContain(
                                QueryToolDiagnosticCode.SqlImplementationWithoutSql
                            )
                );
        }

        foreach (var row in QueryUnusableTypeRows().Concat(QueryEmptyOmissionRows()))
        {
            yield return row;
        }

        yield return Row(
                "query-set-blank-sql-is-not-saved-sqlite",
                "SetQuery: 空白だけの SQL は保存せず、中身のある方言の SQL だけを保存する"
            )
            .Dialect("sqlite")
            .Base(Orders)
            .Call(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "orders",
                    query_name = "ListAll",
                    returns = "list",
                    implementation = "sql",
                    sql = new Dictionary<string, string>
                    {
                        ["sqlite"] = "  \r\n ",
                        ["sqlserver"] = "SELECT 1",
                    },
                },
                e =>
                    e.Ok()
                        .Wrote()
                        .Schema.Kind("qdef", "qdef orders.ListAll * sql=(sqlserver=\"SELECT 1\") *")
            );

        yield return Row(
                "query-set-matching-inputs-no-implementation-warnings-sqlite",
                "SetQuery: 方式に合った入力では実装方式の警告を出さず SQL を保存する"
            )
            .Dialect("sqlite")
            .Base(Orders)
            .Call(
                QueryToolCore.SetQueryToolName,
                new
                {
                    table_name = "orders",
                    query_name = "ListAll",
                    returns = "list",
                    implementation = "sql",
                    sql = new Dictionary<string, string> { ["sqlite"] = "SELECT * FROM orders" },
                },
                e =>
                    e.Ok()
                        .Wrote()
                        .Core.Warnings()
                        .Schema.Kind("qdef", "qdef orders.ListAll * sql=(sqlite=\"*\") *")
            );
    }

    /// <summary>
    /// 文字列でない型のパラメータの omit_when の null_or_empty だけを警告で名指しし、印のまま保存する
    /// （生成が飛ばすことは <c>CodegenConfig/Cases</c> の行 <c>diag-query-optional-empty-on-non-string-column-warns-and-skips</c> が見る）
    /// </summary>
    private static IEnumerable<ToolRow> QueryEmptyOmissionRows()
    {
        foreach (
            var (dialect, unusable, integer) in new[]
            {
                ("sqlserver", "int", "int"),
                ("sqlite", "String", "int"),
                ("postgresql", "rowversion", "integer"),
                ("mysql", "varchar(20)", "int"),
                ("oracle", "time", "number(10)"),
            }
        )
        {
            // 1 つの呼び出しに知らせる形と知らせない形を並べ、知らせる形だけが名指しされること
            yield return Row(
                    $"query-set-empty-omission-on-non-string-warns-{dialect}",
                    "SetQuery: 文字列でない型（型トークン・クエリの表の列・ほかの表の列）の null_or_empty だけを警告で名指しして保存する"
                )
                .Dialect(dialect)
                .Base([
                    .. OrdersWithLookups,
                    OrdersColumn("quantity", integer),
                    (
                        "add_column",
                        new
                        {
                            table_name = "customers",
                            column_name = "points",
                            data_type = integer,
                        }
                    ),
                ])
                .Call(
                    QueryToolCore.SetQueryToolName,
                    new
                    {
                        table_name = "orders",
                        query_name = "X",
                        returns = "list",
                        condition = "quantity = @token AND quantity = @borrowed AND quantity = @other"
                            + " AND amount = @onlyNull AND amount = @always"
                            + " AND memo = @text AND memo = @memo AND memo = @region AND memo = @unusable",
                        parameters = new object[]
                        {
                            Omit("token", "int32"),
                            Borrow("borrowed", "quantity", "orders"),
                            Borrow("other", "points", "customers"),
                            new
                            {
                                name = "onlyNull",
                                type = "decimal(10,2)",
                                omit_when = "null",
                            },
                            new { name = "always", type = "decimal(10,2)" },
                            Omit("text", "string(50)"),
                            Borrow("memo", "memo", "orders"),
                            Borrow("region", "region_code", "sales.regions"),
                            // 使えない型は型の警告だけで、印の警告を重ねない
                            Omit("unusable", unusable),
                        },
                    },
                    e =>
                        e.Ok()
                            .Wrote()
                            .Core.Warnings(
                                QueryToolDiagnosticCode.ParameterTypeUnusable,
                                QueryToolDiagnosticCode.ParameterEmptyOmissionUnusable,
                                QueryToolDiagnosticCode.ParameterEmptyOmissionUnusable,
                                QueryToolDiagnosticCode.ParameterEmptyOmissionUnusable
                            )
                            .Core.Check(
                                "警告の名前は unusable・token・borrowed・other",
                                outcome =>
                                    outcome
                                        .Warnings.Select(warning => warning.Name)
                                        .SequenceEqual(["unusable", "token", "borrowed", "other"])
                                        ? null
                                        : $"名前が {string.Join(", ", outcome.Warnings.Select(warning => warning.Name))}"
                            )
                            .ResultContainsByHost(
                                gui: string.Format(
                                    ChatStrings.QueryTool_Diag_ParameterEmptyOmissionUnusable,
                                    "token",
                                    "int"
                                ),
                                file: "Parameter 'token': omit_when 'null_or_empty' works only for a string, but this parameter's C# type is 'int'"
                            )
                            .Schema.Kind("qdef", "qdef orders.X *")
                );
        }

        static object Omit(string name, string type) =>
            new
            {
                name,
                type,
                omit_when = "null_or_empty",
            };

        static object Borrow(string name, string column, string table) =>
            new
            {
                name,
                source_column = column,
                source_table = table,
                omit_when = "null_or_empty",
            };
    }

    /// <summary>
    /// 図の方言で使えない型トークンを、型の置き場所ごとの警告で知らせて、書かれた綴りのまま保存する
    /// （型が使えるかの判定そのものは方言の型の表が見る。ここは置き場所・方言の伝わり方・保存の有無を見る）
    /// </summary>
    private static IEnumerable<ToolRow> QueryUnusableTypeRows()
    {
        // 置き場所ごと。1 つの呼び出しに使える型・借りた列・使えない型を並べ、使えない型だけが名指しされること
        foreach (
            var (dialect, bad, alternative) in new[]
            {
                ("sqlserver", "int", "int32"),
                ("sqlite", "String", "string"),
                ("postgresql", "rowversion", null),
                ("mysql", "varchar(20)", "string(20)"),
                ("oracle", "time", null),
            }
        )
        {
            yield return UnusableType(
                $"query-set-parameter-type-unusable-warns-{dialect}",
                "SetQuery: 使えない型のパラメータだけを警告で名指しして保存する",
                dialect,
                bad,
                alternative,
                QueryToolDiagnosticCode.ParameterTypeUnusable,
                "p",
                new
                {
                    table_name = "orders",
                    query_name = "X",
                    returns = "list",
                    implementation = "manual",
                    parameters = new object[]
                    {
                        new { name = "usable", type = "int32" },
                        new { name = "p", type = bad },
                        new { name = "borrowed", source_column = "customer_id" },
                    },
                }
            );
            yield return UnusableType(
                $"query-set-field-type-unusable-warns-{dialect}",
                "SetQuery: 使えない型の射影フィールドだけを警告で名指しして保存する",
                dialect,
                bad,
                alternative,
                QueryToolDiagnosticCode.ProjectionFieldTypeUnusable,
                "F",
                new
                {
                    table_name = "orders",
                    query_name = "X",
                    returns = "projection",
                    implementation = "manual",
                    result_type_name = "XRow",
                    fields = new object[]
                    {
                        new { name = "Usable", type = "int32" },
                        new { name = "F", type = bad },
                        new { name = "Borrowed", source_column = "customer_id" },
                    },
                }
            );
            yield return UnusableType(
                $"query-set-scalar-type-unusable-warns-{dialect}",
                "SetQuery: 使えないスカラーの型を警告して保存する",
                dialect,
                bad,
                alternative,
                QueryToolDiagnosticCode.ScalarTypeUnusable,
                null,
                new
                {
                    table_name = "orders",
                    query_name = "X",
                    returns = "scalar",
                    implementation = "manual",
                    scalar_type = bad,
                }
            );
        }

        // 同じ定義をもう一度送ると、警告は出すが図は書かない
        var definition = new
        {
            table_name = "orders",
            query_name = "X",
            returns = "scalar",
            implementation = "manual",
            scalar_type = "int",
        };
        yield return Row(
                "query-set-unusable-type-same-definition-warns-without-writing-sqlserver",
                "SetQuery: 使えない型を含む同じ定義を送り直すと、警告は出すが図を書かない"
            )
            .Dialect("sqlserver")
            .Base(Orders)
            .Arrange(QueryToolCore.SetQueryToolName, definition)
            .Call(
                QueryToolCore.SetQueryToolName,
                definition,
                e =>
                    e.Ok()
                        .Unchanged()
                        .Core.WasUpdate(true)
                        .Core.Warnings(QueryToolDiagnosticCode.ScalarTypeUnusable)
                        .Result.Contains("'int32'")
            );

        ToolRow UnusableType(
            string id,
            string description,
            string dialect,
            string bad,
            string? alternative,
            QueryToolDiagnosticCode code,
            string? name,
            object args
        ) =>
            Row(id, description)
                .Dialect(dialect)
                .Base(Orders)
                .Call(
                    QueryToolCore.SetQueryToolName,
                    args,
                    e =>
                        e.Ok()
                            .Wrote()
                            .Core.Warnings(code)
                            .Core.Check(
                                $"警告の名前は {name ?? "なし"}",
                                outcome =>
                                    outcome.Warnings.Single().Name == name
                                        ? null
                                        : $"名前が {outcome.Warnings.Single().Name}"
                            )
                            .Result.Contains($"'{bad}'", $"'{alternative ?? bad}'")
                            .ResultContainsByHost(
                                gui: UnusableTypeSuffix(code),
                                file: "The query was saved, but C# code generation stops with an error until the type is fixed."
                            )
                            .Schema.Contains($"qdef orders.X *{bad}*")
                );

        // 内蔵チャットの文の、理由の後ろの部分（UI の言語に追従する）
        static string UnusableTypeSuffix(QueryToolDiagnosticCode code) =>
            (
                code switch
                {
                    QueryToolDiagnosticCode.ParameterTypeUnusable =>
                        ChatStrings.QueryTool_Diag_ParameterTypeUnusable,
                    QueryToolDiagnosticCode.ProjectionFieldTypeUnusable =>
                        ChatStrings.QueryTool_Diag_ProjectionFieldTypeUnusable,
                    _ => ChatStrings.QueryTool_Diag_ScalarTypeUnusable,
                }
            )
                .Split('}')
                .Last()
                .Trim();
    }
}
