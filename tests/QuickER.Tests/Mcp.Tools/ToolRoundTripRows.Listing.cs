using System.Text.Json.Nodes;
using QuickER.Model;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Mcp.Tools;

/// <summary><c>list_queries</c> の絞り込みと、手で編集した図の SQL の方言・保存済みの定義を書き換えないことの行</summary>
internal static partial class ToolRoundTripRows
{
    /// <summary>Order に Probe（生 SQL）と Other（件数）、Customer に Names を持つ図の一覧の行</summary>
    private static IEnumerable<ToolRoundTripRow> ListingRows()
    {
        yield return Listing(
            "query-list-all-shows-sizes-only",
            [],
            success: true,
            contains: ["sqlite", "sqlserver", "table_name and query_name", "Other", "Names"],
            absent: ["SELECT"]
        );
        yield return Listing(
            "query-list-table-narrows-without-sql",
            new() { ["table_name"] = "order" },
            success: true,
            contains: ["Probe", "Other", "sqlserver"],
            absent: ["Names", "SELECT"]
        );
        yield return Listing(
            "query-list-query-shows-sql",
            new() { ["table_name"] = "order", ["query_name"] = " probe " },
            success: true,
            contains: ["Probe", "sql sqlite: \"SELECT", "sql sqlserver: \"SELECT"],
            absent: ["Names", "Other", "table_name and query_name"]
        );
        yield return Listing(
            "query-list-blank-names-are-omitted-names",
            new() { ["table_name"] = " ", ["query_name"] = "" },
            success: true,
            contains: ["Probe", "Other", "Names"],
            absent: ["SELECT"]
        );
        yield return Listing(
            "query-list-query-without-table-is-refused",
            new() { ["query_name"] = "Probe" },
            success: false,
            contains: ["table_name", "query_name"],
            absent: ["SELECT"]
        );
        yield return Listing(
            "query-list-unknown-table-is-refused",
            new() { ["table_name"] = "Ghost" },
            success: false,
            contains: ["Ghost"],
            absent: ["Probe"]
        );
        yield return Listing(
            "query-list-unknown-query-is-refused",
            new() { ["table_name"] = "Customer", ["query_name"] = "Probe" },
            success: false,
            contains: ["Customer", "Probe"],
            absent: ["SELECT"]
        );
        yield return new("query-list-orphan-does-not-suggest-reading-sql", ExpectOrphanListed);

        foreach (var key in new[] { "SQLite", "db2" })
        {
            yield return new(
                $"query-keep-hand-edited-dialect-{key}",
                host => ExpectHandEditedDialectKept(host, key)
            );
        }

        yield return new("query-keep-does-not-touch-the-previous-definition", ExpectOldUntouched);
    }

    private static ToolHostSession OpenListed(ToolHostKind host)
    {
        var session = Open(host, BaseDiagram());
        Must(session, "set_query", FullQuery("sql", "list"));
        Must(
            session,
            "set_query",
            new JsonObject
            {
                ["table_name"] = "Order",
                ["query_name"] = "Other",
                ["returns"] = "count",
            }
        );
        Must(
            session,
            "set_query",
            new JsonObject
            {
                ["table_name"] = "Customer",
                ["query_name"] = "Names",
                ["returns"] = "list",
            }
        );

        return session;
    }

    private static ToolRoundTripRow Listing(
        string id,
        JsonObject args,
        bool success,
        string[] contains,
        string[] absent
    ) =>
        new(
            id,
            host =>
            {
                using var session = OpenListed(host);
                var (answer, succeeded) = Call(session, "list_queries", args);
                var problems = new List<string>();

                if (succeeded != success)
                {
                    problems.Add($"成否が違う（成功 {succeeded}）: {answer}");
                }

                if (session.WroteDiagram)
                {
                    problems.Add("読むだけの呼び出しが図を書いた");
                }

                problems.AddRange(
                    contains
                        .Where(word => !answer.Contains(word, StringComparison.Ordinal))
                        .Select(word => $"「{word}」が答えに無い: {answer}")
                );
                problems.AddRange(
                    absent
                        .Where(word => answer.Contains(word, StringComparison.Ordinal))
                        .Select(word => $"「{word}」が答えにある: {answer}")
                );
                ThrowIfAny(problems);
            }
        );

    /// <summary>表が図に無いクエリは、表の名前で指せないので SQL の読み方を案内しない</summary>
    private static void ExpectOrphanListed(ToolHostKind host)
    {
        using var session = Open(host, BaseDiagram());
        session.AddQueryToSchema(
            new QueryDefinition
            {
                EntityId = Guid.NewGuid(),
                Name = QueryName,
                Implementation = QueryImplementationKind.Sql,
                Sql = { ["sqlite"] = "SELECT 1" },
            }
        );
        var answer = Must(session, "list_queries", new JsonObject());

        if (
            !answer.Contains("sqlite (8", StringComparison.Ordinal)
            || answer.Contains("table_name", StringComparison.Ordinal)
        )
        {
            throw new ToolRoundTripMismatchException($"表の無いクエリの SQL の行が違う: {answer}");
        }
    }

    private static void AddQueryToSchema(this ToolHostSession session, QueryDefinition query) =>
        session.EditSchema(diagram => diagram.Queries.Add(query));

    /// <summary>手で編集した図の方言のキーは、説明だけの書き換えで残る（製品の綴りと違う同じ方言は、渡せば置き換わる）</summary>
    private static void ExpectHandEditedDialectKept(ToolHostKind host, string key)
    {
        using var session = Open(host, BaseDiagram());
        var definition = new JsonObject
        {
            ["table_name"] = "Order",
            ["query_name"] = QueryName,
            ["returns"] = "list",
            ["implementation"] = "sql",
            ["sql"] = new JsonObject { ["sqlserver"] = "SELECT 1" },
        };
        Must(session, "set_query", definition);
        session.EditSchema(diagram => diagram.Queries[0].Sql[key] = "SELECT 2");

        var problems = new List<string>();
        var rewrite = With(Without(definition, "sql", "implementation"), "description", "Changed");
        ExpectNamed(Must(session, "set_query", rewrite), key, "据え置いた方言", problems);
        ExpectSql(
            session.Schema.Queries.Single(),
            problems,
            ("sqlserver", "SELECT 1"),
            (key, "SELECT 2")
        );

        if (key == "SQLite")
        {
            Must(
                session,
                "set_query",
                With(rewrite, "sql", new JsonObject { ["sqlite"] = "SELECT 3" })
            );
            ExpectSql(
                session.Schema.Queries.Single(),
                problems,
                ("sqlserver", "SELECT 1"),
                ("sqlite", "SELECT 3")
            );
        }

        ThrowIfAny(problems);
    }

    /// <summary>
    /// 書き換えは、前の定義の物（GUI の図の写しは定義を共有する）を変えずに新しい定義へ差し替える
    /// </summary>
    private static void ExpectOldUntouched(ToolHostKind host)
    {
        using var session = Open(host, BaseDiagram());
        Must(session, "set_query", FullQuery("sql", "list"));
        var old = session.Schema.Queries.Single();
        var before = new Dictionary<string, string>(old.Sql);
        Must(
            session,
            "set_query",
            With(
                FullQuery("sql", "list"),
                "sql",
                new JsonObject { ["sqlite"] = "SELECT 1", ["sqlserver"] = "" }
            )
        );

        var problems = new List<string>();
        ExpectSql(old, problems, [.. before.Select(pair => (pair.Key, pair.Value))]);
        ExpectSql(session.Schema.Queries.Single(), problems, ("sqlite", "SELECT 1"));
        ThrowIfAny(problems);
    }
}
