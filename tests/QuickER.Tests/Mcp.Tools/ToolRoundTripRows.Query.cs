using System.Text.Json.Nodes;
using QuickER.Model;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Mcp.Tools;

/// <summary>名前付きクエリの往復・据え置き・渡した値の行</summary>
internal static partial class ToolRoundTripRows
{
    private const string QueryName = "Probe";

    private static readonly string[] Implementations = ["dsl", "sql", "manual"];

    private static readonly string[] Returns = ["list", "single", "count", "scalar", "projection"];

    /// <summary>1 バイトも変えずに往復させる SQL の本文（文字の種類ごと）</summary>
    private static readonly (string Id, string Body)[] SqlBodies =
    [
        ("lf", "SELECT *\nFROM \"Order\""),
        ("crlf", "SELECT *\r\nFROM \"Order\""),
        ("comment", "SELECT * -- all columns\nFROM \"Order\""),
        ("quotes", "SELECT 'it''s', \"Note\", `Total` FROM \"Order\""),
        ("backslash", "SELECT * FROM \"Order\" WHERE Note LIKE 'a\\_b\\\\n' ESCAPE '\\'"),
        ("tab", "SELECT\t*\tFROM \"Order\""),
        ("japanese", "SELECT * FROM \"Order\" WHERE Note = '注文'"),
        ("line-separator", "SELECT * FROM \"Order\" WHERE Note = 'a\u2028b\u2029c\u0085d'"),
        ("surrounding-space", "  SELECT * FROM \"Order\"\n"),
        ("fake-listing", "SELECT 1\n\n[Fake]\n  - Other: list, dsl\n      condition: 1"),
    ];

    /// <summary>実装方式と戻り形に、使える項目を全部付けた <c>set_query</c> の引数</summary>
    private static JsonObject FullQuery(string implementation, string returns)
    {
        var args = new JsonObject
        {
            ["table_name"] = "Order",
            ["query_name"] = QueryName,
            ["description"] = "Reads orders",
            ["returns"] = returns,
            ["implementation"] = implementation,
        };
        var parameters = new JsonArray(
            new JsonObject
            {
                ["name"] = "customer",
                ["source_table"] = "Customer",
                ["source_column"] = "Id",
            },
            new JsonObject
            {
                ["name"] = "billing",
                ["source_column"] = "BillingCustomerId",
                ["is_list"] = true,
            },
            new JsonObject { ["name"] = "min", ["type"] = "decimal(10,2)" }
        );
        args["parameters"] = parameters;

        if (implementation == "dsl")
        {
            parameters[2]!["omit_when"] = "null";
            parameters.Add(
                new JsonObject
                {
                    ["name"] = "note",
                    ["type"] = "string(50)",
                    ["omit_when"] = "null_or_empty",
                }
            );
            args["condition"] =
                "CustomerId = @customer AND BillingCustomerId IN @billing AND Total >= @min AND Note = @note";
        }
        else
        {
            parameters[2]!["allow_null"] = true;
        }

        if (implementation == "sql")
        {
            const string Where =
                "WHERE CustomerId = @customer AND BillingCustomerId IN (@billing) AND Total >= @min";
            args["sql"] = new JsonObject
            {
                ["sqlserver"] = $"SELECT *\nFROM [Order]\n{Where}",
                ["sqlite"] = $"SELECT * -- all\nFROM \"Order\"\n{Where}",
            };
        }

        if (implementation == "dsl" && returns is "list" or "single" or "projection")
        {
            args["order_by"] = new JsonArray(
                new JsonObject { ["column"] = "Total", ["descending"] = true },
                new JsonObject { ["column"] = "Id" }
            );
        }

        if (returns is "list" or "projection")
        {
            args["paging"] = true;
        }

        if (implementation == "dsl" && returns is "list" or "single")
        {
            args["includes"] = new JsonArray(
                new JsonObject { ["table"] = "Customer", ["end"] = "parent" }
            );
            args["include_graph"] = true;
        }

        if (returns == "scalar")
        {
            args["scalar_type"] = "decimal(18,2)";
        }

        if (returns == "projection")
        {
            var label = new JsonObject { ["name"] = "Label", ["is_nullable"] = false };

            if (implementation == "dsl")
            {
                label["source_column"] = "Note";
            }
            else
            {
                label["type"] = "string(50)";
            }

            args["result_type_name"] = "OrderRow";
            args["fields"] = new JsonArray(
                new JsonObject { ["name"] = "Amount", ["source_column"] = "Total" },
                new JsonObject
                {
                    ["name"] = "Customer",
                    ["source_column"] = "CustomerId",
                    ["is_nullable"] = true,
                },
                label
            );
        }

        return args;
    }

    /// <summary>使える項目を全部付けると断られる組（製品の規則＝スカラーは生 SQL か手動だけ、など）</summary>
    private static bool IsRefusedPair(string implementation, string returns) =>
        implementation == "dsl" && returns == "scalar";

    private static IEnumerable<JsonObject> FullQueries() =>
        from implementation in Implementations
        from returns in Returns
        where !IsRefusedPair(implementation, returns)
        select FullQuery(implementation, returns);

    private static IEnumerable<ToolRoundTripRow> QueryRoundTripRows()
    {
        foreach (var args in FullQueries())
        {
            yield return RoundTrip(
                $"query-round-trip-{args["implementation"]}-{args["returns"]}",
                args
            );
        }

        foreach (var (id, body) in SqlBodies)
        {
            yield return RoundTrip(
                $"query-round-trip-sql-body-{id}",
                new JsonObject
                {
                    ["table_name"] = "Order",
                    ["query_name"] = QueryName,
                    ["returns"] = "list",
                    ["implementation"] = "sql",
                    ["sql"] = new JsonObject { ["sqlite"] = body },
                }
            );
        }

        yield return RoundTrip(
            "query-round-trip-field-nullability",
            Without(FullQuery("manual", "projection"), "parameters")
        );
        yield return RoundTrip(
            "query-round-trip-multi-line-description",
            With(
                Without(FullQuery("dsl", "count"), "parameters", "condition"),
                "description",
                "First line\nSecond line"
            )
        );

        // 引用符で始まる説明は、そのまま出すと JSON の文字列と取り違える（全体が JSON の文字列の形・始まりだけの形）
        foreach (
            var (id, description) in new[] { ("whole", "\"a\\nb\""), ("start", "\"Open\" orders") }
        )
        {
            yield return RoundTrip(
                $"query-round-trip-quoted-description-{id}",
                With(
                    Without(FullQuery("dsl", "count"), "parameters", "condition"),
                    "description",
                    description
                )
            );
        }

        yield return RoundTrip(
            "query-round-trip-multi-line-condition",
            With(
                Without(FullQuery("dsl", "count"), "parameters"),
                "condition",
                "Total > 0\nAND Note IS NOT NULL"
            )
        );

        // 手で編集した図にだけ現れる、改行を含む値（ツールの入口は改行を断るか、図に無い名前として断る）
        foreach (var place in HandEditedPlaces.Keys)
        {
            yield return new(
                $"query-listing-line-break-in-{place}-stays-on-one-line",
                host => ExpectOneQueryListed(host, place)
            );
        }
    }

    /// <summary>手で編集して改行を入れる所</summary>
    private static readonly Dictionary<string, Action<ErDiagram>> HandEditedPlaces = new()
    {
        ["scalar-type"] = diagram => diagram.Queries[0].ScalarType += FakeQueryLine,
        ["parameter-type"] = diagram => diagram.Queries[0].Parameters[^1].Type += FakeQueryLine,
        ["field-type"] = diagram => diagram.Queries[0].Fields[^1].Type += FakeQueryLine,
        ["result-type"] = diagram => diagram.Queries[0].ResultTypeName += FakeQueryLine,
        ["order-by-column"] = diagram =>
            diagram.Entities[1].Columns.Single(column => column.Name == "Total").Name +=
                FakeQueryLine,
        ["sql-dialect"] = diagram => diagram.Queries[0].Sql["sqlite" + FakeQueryLine] = "SELECT 1",
    };

    private const string FakeQueryLine = "\n  - Fake: list, dsl";

    private static void ExpectOneQueryListed(ToolHostKind host, string place)
    {
        using var session = Open(host, BaseDiagram());
        Must(
            session,
            "set_query",
            place switch
            {
                "scalar-type" or "sql-dialect" => FullQuery("sql", "scalar"),
                "field-type" or "result-type" => FullQuery("manual", "projection"),
                _ => FullQuery("dsl", "list"),
            }
        );
        session.EditSchema(HandEditedPlaces[place]);

        var listing = Must(session, "list_queries", new JsonObject());
        var heads = listing
            .Split('\n')
            .Count(line => line.StartsWith("  - ", StringComparison.Ordinal));

        if (heads != 1)
        {
            throw new ToolRoundTripMismatchException(
                $"1 件のクエリが {heads} 件に読める: {listing}"
            );
        }
    }

    private static ToolRoundTripRow RoundTrip(string id, JsonObject definition) =>
        new(
            id,
            host =>
            {
                using var session = Open(host, BaseDiagram());
                Must(session, "set_query", definition);
                var before = Saved(session);
                var args = ReadQuery(session);
                var problems = new List<string>();
                ExpectUnchanged(session, before, Call(session, "set_query", args), args, problems);
                ThrowIfAny(problems);
            }
        );

    /// <summary>一覧から 1 件のクエリを読む。生 SQL なら、表とクエリを指した一覧で本文まで読む</summary>
    internal static JsonObject ReadQuery(ToolHostSession session)
    {
        var args = Single(Must(session, "list_queries", new JsonObject()));

        if (args["implementation"]!.GetValue<string>() != "sql")
        {
            return args;
        }

        var detail = Single(
            Must(
                session,
                "list_queries",
                new JsonObject
                {
                    ["table_name"] = args["table_name"]!.DeepClone(),
                    ["query_name"] = args["query_name"]!.DeepClone(),
                }
            )
        );

        return detail.ContainsKey("sql")
            ? detail
            : throw new ToolAnswerUnreadableException(
                "SQL の本文が、表とクエリを指した list_queries の答えに無い"
            );

        static JsonObject Single(string listing) =>
            ToolAnswerReader
                .Queries(listing)
                .Single(query => query["query_name"]!.GetValue<string>() == QueryName);
    }

    /// <summary>渡さなかった SQL と実装方式が残ること・消えた項目を答えが名指しすること</summary>
    private static IEnumerable<ToolRoundTripRow> QueryKeepRows()
    {
        foreach (var full in FullQueries())
        {
            // 説明だけを直すつもりで、必須の項目と説明だけを渡す（生 SQL はパラメータを宣言し直さないと検査に通らない）
            var minimal = Without(
                full,
                "implementation",
                "condition",
                "sql",
                "order_by",
                "paging",
                "includes",
                "include_graph"
            );
            minimal["description"] = "Changed";

            if (full["implementation"]!.GetValue<string>() != "sql")
            {
                minimal.Remove("parameters");
            }

            foreach (var field in minimal["fields"] as JsonArray ?? [])
            {
                ((JsonObject)field!).Remove("is_nullable");
            }

            yield return Keep(
                $"query-keep-description-only-{full["implementation"]}-{full["returns"]}",
                full,
                minimal,
                (before, after, answer, problems) =>
                {
                    ExpectKept(before, after, problems);
                    ExpectLostAreNamed(before, after, answer, problems);
                }
            );
        }

        var sql = FullQuery("sql", "list");
        var sqliteOnly = new JsonObject { ["sqlite"] = "SELECT * FROM \"Order\" WHERE Id > 0" };

        foreach (var given in new[] { "omitted", "sql" })
        {
            var partial = With(sql, "sql", sqliteOnly.DeepClone());

            if (given == "omitted")
            {
                partial.Remove("implementation");
            }

            yield return Keep(
                $"query-keep-one-dialect-given-implementation-{given}",
                sql,
                partial,
                (before, after, answer, problems) =>
                {
                    ExpectSql(
                        after,
                        problems,
                        ("sqlite", "SELECT * FROM \"Order\" WHERE Id > 0"),
                        ("sqlserver", before.Sql["sqlserver"])
                    );
                    ExpectNamed(answer, "sqlserver", "据え置いた方言", problems);
                }
            );
        }

        var plain = new JsonObject
        {
            ["table_name"] = "Order",
            ["query_name"] = QueryName,
            ["returns"] = "list",
            ["implementation"] = "sql",
            ["sql"] = sqliteOnly.DeepClone(),
        };
        yield return Keep(
            "query-keep-description-only-plain-sql-does-not-become-read-all",
            plain,
            With(Without(plain, "implementation", "sql"), "description", "Changed"),
            (before, after, _, problems) => ExpectKept(before, after, problems)
        );
        yield return Keep(
            "query-keep-empty-sql-object",
            sql,
            With(sql, "sql", new JsonObject()),
            (before, after, _, problems) => ExpectKept(before, after, problems)
        );
        yield return Keep(
            "query-keep-blank-sql-removes-the-dialect",
            sql,
            With(sql, "sql", new JsonObject { ["sqlserver"] = " " }),
            (before, after, answer, problems) =>
            {
                ExpectSql(after, problems, ("sqlite", before.Sql["sqlite"]));
                ExpectNamed(answer, "sqlserver", "消した方言", problems);
            }
        );
        yield return Keep(
            "query-keep-explicit-dsl-names-the-removed-sql",
            sql,
            With(Without(sql, "sql", "parameters", "paging"), "implementation", "dsl"),
            (_, after, answer, problems) =>
            {
                ExpectSql(after, problems);
                ExpectNamed(answer, "sqlserver", "消した方言", problems);
                ExpectNamed(answer, "sqlite", "消した方言", problems);
            }
        );
        yield return Keep(
            "query-keep-condition-without-implementation-keeps-sql",
            sql,
            With(Without(sql, "sql", "implementation"), "condition", "CustomerId = @customer"),
            (before, after, answer, problems) =>
            {
                ExpectKept(before, after, problems);
                ExpectNamed(answer, "condition", "使わない項目", problems);
            }
        );
        yield return new(
            "query-keep-stored-sql-with-undeclared-parameter-is-refused",
            host =>
            {
                using var session = Open(host, BaseDiagram());
                Must(session, "set_query", sql);
                var before = Saved(session);
                var (answer, success) = Call(
                    session,
                    "set_query",
                    Without(sql, "sql", "parameters")
                );
                var problems = new List<string>();

                if (success)
                {
                    problems.Add("据え置く SQL が使うパラメータの宣言が無いのに受け付けた");
                }

                if (Saved(session) != before)
                {
                    problems.Add("保存済みの SQL が変わった");
                }

                ExpectNamed(answer, "sqlserver", "検査に通らない保存済みの SQL の方言", problems);
                ThrowIfAny(problems);
            }
        );
        yield return new(
            "query-keep-new-query-defaults-to-dsl",
            host =>
            {
                using var session = Open(host, BaseDiagram());
                Must(session, "set_query", Without(FullQuery("dsl", "count"), "implementation"));

                if (session.Schema.Queries.Single().Implementation != QueryImplementationKind.Dsl)
                {
                    throw new ToolRoundTripMismatchException("新しいクエリの既定が dsl でない");
                }
            }
        );
    }

    private static ToolRoundTripRow Keep(
        string id,
        JsonObject definition,
        JsonObject rewrite,
        Action<QueryDefinition, QueryDefinition, string, List<string>> expect
    ) =>
        new(
            id,
            host =>
            {
                using var session = Open(host, BaseDiagram());
                Must(session, "set_query", definition);
                var before = session.Schema.Queries.Single();
                var (answer, success) = Call(session, "set_query", rewrite);

                if (!success)
                {
                    throw new ToolRoundTripMismatchException($"書き換えを断った: {answer}");
                }

                var problems = new List<string>();
                expect(before, session.Schema.Queries.Single(), answer, problems);
                ThrowIfAny(problems);
            }
        );

    private static void ExpectKept(
        QueryDefinition before,
        QueryDefinition after,
        List<string> problems
    )
    {
        if (after.Implementation != before.Implementation)
        {
            problems.Add(
                $"渡していない実装方式が変わった: {before.Implementation} → {after.Implementation}"
            );
        }

        ExpectSql(after, problems, [.. before.Sql.Select(pair => (pair.Key, pair.Value))]);
    }

    private static void ExpectSql(
        QueryDefinition after,
        List<string> problems,
        params (string Dialect, string Body)[] expected
    )
    {
        foreach (var (dialect, body) in expected)
        {
            if (!after.Sql.TryGetValue(dialect, out var actual))
            {
                problems.Add($"残るはずの SQL が消えた: {dialect}");
            }
            else if (actual != body)
            {
                problems.Add($"SQL が違う: {dialect}");
            }
        }

        foreach (var extra in after.Sql.Keys.Except(expected.Select(pair => pair.Dialect)))
        {
            problems.Add($"残らないはずの SQL がある: {extra}");
        }
    }

    private static void ExpectNamed(string answer, string word, string what, List<string> problems)
    {
        if (!Names(answer, word))
        {
            problems.Add($"答えが{what}を名指ししない: {word}（答え: {answer}）");
        }
    }

    /// <summary>前の定義にあって後の定義に無い項目を、答えが引数の綴りで名指しすること</summary>
    private static void ExpectLostAreNamed(
        QueryDefinition before,
        QueryDefinition after,
        string answer,
        List<string> problems
    )
    {
        (string Argument, bool Lost)[] items =
        [
            ("condition", before.Condition is not null && after.Condition is null),
            ("parameters", before.Parameters.Count > 0 && after.Parameters.Count == 0),
            ("order_by", before.OrderBy.Count > 0 && after.OrderBy.Count == 0),
            ("paging", before.HasPaging && !after.HasPaging),
            ("includes", before.Includes.Count > 0 && after.Includes.Count == 0),
            ("include_graph", before.IncludeGraph && !after.IncludeGraph),
            (
                "is_nullable",
                before.Fields.Any(field => field.IsNullable is not null)
                    && after.Fields.All(field => field.IsNullable is null)
            ),
        ];

        foreach (var (argument, _) in items.Where(item => item.Lost))
        {
            ExpectNamed(answer, argument, "消えた項目", problems);
        }
    }

    /// <summary>実装方式 × 戻り形に、使える組かに依らず項目を 1 つずつ渡し、入ったか・名指ししたか・断ったかを見る</summary>
    private static IEnumerable<ToolRoundTripRow> QueryAppliedRows()
    {
        // 印の組は実装方式で決まる（dsl は省略の印、sql・manual は null を許す印。リストは null を許せない）
        static JsonNode Parameters(string implementation, bool list)
        {
            var parameter = new JsonObject { ["name"] = "min", ["type"] = "decimal(10,2)" };

            if (list)
            {
                parameter["is_list"] = true;
            }

            if (implementation == "dsl")
            {
                parameter["omit_when"] = "null";
            }
            else if (!list)
            {
                parameter["allow_null"] = true;
            }

            return new JsonArray(parameter);
        }

        // 行の Id の末尾 → 渡す引数と値
        static IEnumerable<(string Item, string Argument, JsonNode Value)> Items(
            string implementation
        ) =>
            [
                ("condition", "condition", JsonValue.Create("Total > 0")),
                (
                    "sql",
                    "sql",
                    new JsonObject { ["sqlite"] = "SELECT 1", ["oracle"] = "SELECT 1 FROM dual" }
                ),
                ("parameters", "parameters", Parameters(implementation, list: false)),
                ("parameters-list", "parameters", Parameters(implementation, list: true)),
                (
                    "parameters-mixed-marks",
                    "parameters",
                    new JsonArray(
                        new JsonObject
                        {
                            ["name"] = "min",
                            ["type"] = "decimal(10,2)",
                            ["omit_when"] = "null",
                            ["allow_null"] = true,
                            ["is_list"] = true,
                        }
                    )
                ),
                (
                    "order_by",
                    "order_by",
                    new JsonArray(new JsonObject { ["column"] = "Total", ["descending"] = true })
                ),
                ("paging", "paging", JsonValue.Create(true)),
                ("scalar_type", "scalar_type", JsonValue.Create("int64")),
                ("result_type_name", "result_type_name", JsonValue.Create("Row")),
                (
                    "fields",
                    "fields",
                    new JsonArray(
                        new JsonObject
                        {
                            ["name"] = "Amount",
                            ["type"] = "int32",
                            ["is_nullable"] = true,
                        }
                    )
                ),
                (
                    "fields-from-column",
                    "fields",
                    new JsonArray(
                        new JsonObject
                        {
                            ["name"] = "Amount",
                            ["source_column"] = "Total",
                            ["is_nullable"] = false,
                        }
                    )
                ),
                ("includes", "includes", new JsonArray(new JsonObject { ["table"] = "Customer" })),
                ("include_graph", "include_graph", JsonValue.Create(true)),
            ];

        foreach (var implementation in Implementations)
        {
            foreach (var returns in Returns)
            {
                var required = new JsonObject
                {
                    ["table_name"] = "Order",
                    ["query_name"] = QueryName,
                    ["returns"] = returns,
                    ["implementation"] = implementation,
                };

                if (returns == "scalar")
                {
                    required["scalar_type"] = "int32";
                }

                if (returns == "projection")
                {
                    required["result_type_name"] = "OrderRow";
                    required["fields"] = new JsonArray(
                        new JsonObject { ["name"] = "Amount", ["source_column"] = "Total" }
                    );
                }

                foreach (var (item, argument, value) in Items(implementation))
                {
                    yield return Applied(
                        $"query-applied-{implementation}-{returns}-{item}",
                        "set_query",
                        With(required, argument, value)
                    );
                }
            }
        }
    }
}
