using System.Text.Json.Nodes;
using QuickER.Model;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Mcp.Tools;

/// <summary>答えの文から読める引数の集まりと、表示言語に依らない印の照合</summary>
internal static partial class ToolRoundTripRows
{
    /// <summary>読んだ定義を書き戻すツール</summary>
    public static IReadOnlyList<string> WriteBackTools { get; } =
    [
        "set_entity_property",
        "set_column_property",
        "set_relationship_property",
        "set_primary_key",
        "set_unique_constraint",
        "set_query",
    ];

    /// <summary>答えの文から実際に組めた引数の位置（全部の項目を付けた図とクエリを読む）</summary>
    /// <param name="host">ホスト</param>
    public static IReadOnlySet<string> ReadablePaths(ToolHostKind host)
    {
        var paths = new HashSet<string>(StringComparer.Ordinal);
        var diagram = BaseDiagram();
        diagram
            .Entities[0]
            .UniqueConstraints.Add(
                new UniqueConstraint
                {
                    Name = "UQ_Email",
                    ColumnIds = [Column(diagram, "Customer", "Email").Id],
                }
            );

        using (var session = Open(host, diagram))
        {
            foreach (
                var (tool, args) in ToolAnswerReader.Diagram(
                    Must(session, "get_diagram_summary", new JsonObject())
                )
            )
            {
                Collect(args, tool + ".");
            }
        }

        foreach (var definition in FullQueries().Concat(FullQueries().Select(WithoutMarks)))
        {
            using var session = Open(host, BaseDiagram());
            Must(session, "set_query", definition);

            try
            {
                Collect(ReadQuery(session), "set_query.");
            }
            catch (ToolAnswerUnreadableException)
            {
                // 読めない行は往復の行が赤にする。ここでは読めた項目だけを集める
            }
        }

        return paths;

        void Collect(JsonObject args, string prefix)
        {
            foreach (var (name, value) in args)
            {
                if (value is JsonArray items && items.All(item => item is JsonObject))
                {
                    foreach (var item in items)
                    {
                        Collect(item!.AsObject(), $"{prefix}{name}[].");
                    }
                }
                else
                {
                    paths.Add(prefix + name);
                }
            }
        }
    }

    /// <summary>パラメータの印を外した形（読めない印が 1 つあっても、ほかの項目が読めるかを確かめるため）</summary>
    private static JsonObject WithoutMarks(JsonObject definition)
    {
        foreach (var parameter in definition["parameters"]!.AsArray())
        {
            parameter!.AsObject().Remove("omit_when");
            parameter.AsObject().Remove("allow_null");
        }

        return definition;
    }

    /// <summary>今の表示言語の一覧に、引数の綴りの印と Include の端がそのまま出ることを確かめる</summary>
    /// <param name="host">ホスト</param>
    public static void ExpectArgumentSpellings(ToolHostKind host)
    {
        var problems = new List<string>();

        foreach (
            var (implementation, returns, spellings) in new[]
            {
                (
                    "dsl",
                    "list",
                    new[]
                    {
                        "(list)",
                        "(omit_when: null)",
                        "(omit_when: null_or_empty)",
                        "Total desc",
                        "(parent, FK_Order_Customer)",
                    }
                ),
                (
                    "manual",
                    "projection",
                    ["(allow_null)", "(is_nullable: true)", "(is_nullable: false)"]
                ),
            }
        )
        {
            using var session = Open(host, BaseDiagram());
            Must(session, "set_query", FullQuery(implementation, returns));
            var listing = Must(session, "list_queries", new JsonObject());

            problems.AddRange(
                spellings
                    .Where(spelling => !listing.Contains(spelling, StringComparison.Ordinal))
                    .Select(spelling => $"引数の綴りの「{spelling}」が一覧に無い: {listing}")
            );
        }

        ThrowIfAny(problems);
    }
}
