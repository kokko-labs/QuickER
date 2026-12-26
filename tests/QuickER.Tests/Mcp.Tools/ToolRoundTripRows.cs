using System.Text.Json;
using System.Text.Json.Nodes;
using QuickER.Documents;
using QuickER.Model;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Mcp.Tools;

/// <summary>ツールの往復の表明（<see cref="ToolRoundTripTests"/>）の 1 行（Id と、ホストごとに流す本体）</summary>
/// <param name="Id">行の Id</param>
/// <param name="Run">本体（食い違いを <see cref="ToolRoundTripMismatchException"/> か <see cref="ToolAnswerUnreadableException"/> で知らせる）</param>
internal sealed record ToolRoundTripRow(string Id, Action<ToolHostKind> Run);

/// <summary>ツールの往復の表明が見つけた食い違い</summary>
/// <param name="message">食い違い</param>
internal sealed class ToolRoundTripMismatchException(string message) : Exception(message);

/// <summary>
/// ツールの往復の表明の行：答えの文だけを読んで書き戻すと図が変わらない・渡した値は図に入るか答えが名指しする・
/// ツールで作れるリレーションは示された名前で直して消せる
/// </summary>
/// <remarks>
/// <para>
/// 行はツールと引数の組み合わせを機械的に並べ、期待は行ごとに書かず 3 つの表明から決める。答えが引数を名指ししたかは、
/// 引数の綴り（<c>source_columns</c>・<c>condition</c> など）が答えに出るかで見る。綴りは両ホスト・どの表示言語でも同じ。
/// </para>
/// <para>図は行ごとに開き直すので、行は互いに影響しない。</para>
/// </remarks>
internal static partial class ToolRoundTripRows
{
    /// <summary>図の方言（生 SQL の行は、この方言とほかの方言の 2 つを持つ）</summary>
    private const string TargetDbms = "sqlite";

    /// <summary>全部の行</summary>
    public static IReadOnlyList<ToolRoundTripRow> All() =>
        [
            .. QueryRoundTripRows(),
            .. QueryKeepRows(),
            .. ListingRows(),
            .. OmissionRows(),
            .. DiagramRoundTripRows(),
            .. QueryAppliedRows(),
            .. RelationshipAppliedRows(),
            .. OtherAppliedRows(),
            .. SelectableRows(),
            .. SelectionNameRows(),
        ];

    /// <summary>
    /// Customer(Id PK, Name, Email) と Order(Id PK, CustomerId, BillingCustomerId, Total, Note)、Customer → Order の外部キー
    /// FK_Order_Customer を持つ図
    /// </summary>
    internal static ErDiagram BaseDiagram()
    {
        var customer = new Entity
        {
            TableName = "Customer",
            Columns =
            {
                Key("Id"),
                new Column { Name = "Name", DataType = "nvarchar(50)" },
                new Column { Name = "Email", DataType = "nvarchar(100)" },
            },
        };
        var order = new Entity
        {
            TableName = "Order",
            Columns =
            {
                Key("Id"),
                new Column
                {
                    Name = "CustomerId",
                    DataType = "int",
                    IsForeignKey = true,
                    IsNullable = false,
                },
                new Column { Name = "BillingCustomerId", DataType = "int" },
                new Column { Name = "Total", DataType = "decimal(10,2)" },
                new Column { Name = "Note", DataType = "nvarchar(50)" },
            },
        };

        return new ErDiagram
        {
            TargetDbms = TargetDbms,
            Entities = { customer, order },
            Relationships =
            {
                Link(
                    customer,
                    order,
                    "CustomerId",
                    RelationshipType.OneToMany,
                    "FK_Order_Customer"
                ),
            },
        };

        static Column Key(string name) =>
            new()
            {
                Name = name,
                DataType = "int",
                IsPrimaryKey = true,
                IsNullable = false,
            };
    }

    /// <summary>Customer の Id を参照するリレーションを作る（<paramref name="childColumn"/> が null なら列の対応を持たない）</summary>
    private static Relationship Link(
        Entity parent,
        Entity child,
        string? childColumn,
        RelationshipType type,
        string? name
    ) =>
        new()
        {
            SourceEntityId = parent.Id,
            TargetEntityId = child.Id,
            Type = type,
            ConstraintName = name,
            ColumnPairs = childColumn is null
                ? []
                :
                [
                    new RelationshipColumnPair(
                        parent.Columns.Single(column => column.Name == "Id").Id,
                        child.Columns.Single(column => column.Name == childColumn).Id
                    ),
                ],
        };

    /// <summary>図を開く</summary>
    /// <param name="host">ホスト</param>
    /// <param name="diagram">開く図</param>
    internal static ToolHostSession Open(ToolHostKind host, ErDiagram diagram)
    {
        var session = TwoHostToolHarness.OpenAligned(host, diagram.TargetDbms);
        session.EditSchema(schema =>
        {
            schema.Entities = diagram.Entities;
            schema.Relationships = diagram.Relationships;
            schema.Queries = diagram.Queries;
        });

        return session;
    }

    /// <summary>図の保存の形</summary>
    private static string Saved(ToolHostSession session) => Saved(session.Schema);

    private static string Saved(ErDiagram schema) =>
        JsonStorageService.ToJson(new DiagramDocument { Schema = schema, Layout = null });

    /// <summary>前提の呼び出し（成功しなければ行の誤り）</summary>
    internal static string Must(ToolHostSession session, string tool, JsonNode args)
    {
        var (result, success) = Call(session, tool, args);

        return success
            ? result
            : throw new InvalidOperationException(
                $"前提の {tool} が失敗した: {result}\n  引数: {args.ToJsonString()}"
            );
    }

    internal static (string Result, bool Success) Call(
        ToolHostSession session,
        string tool,
        JsonNode args
    )
    {
        using var document = JsonDocument.Parse(args.ToJsonString());

        return session.Execute(tool, document.RootElement.Clone());
    }

    /// <summary>答えが引数の綴りを語として含むか</summary>
    private static bool Names(string answer, string argument) =>
        System.Text.RegularExpressions.Regex.IsMatch(
            answer,
            $@"(?<![A-Za-z0-9_]){System.Text.RegularExpressions.Regex.Escape(argument)}(?![A-Za-z0-9_])",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant
        );

    /// <summary>食い違いがあれば 1 つの例外にする</summary>
    private static void ThrowIfAny(List<string> problems)
    {
        if (problems.Count > 0)
        {
            throw new ToolRoundTripMismatchException(string.Join("\n  ", problems));
        }
    }

    /// <summary>書き戻した後の図が元と同じで、図を書いていないことを確かめる</summary>
    private static void ExpectUnchanged(
        ToolHostSession session,
        string before,
        (string Result, bool Success) outcome,
        JsonNode args,
        List<string> problems
    )
    {
        if (!outcome.Success)
        {
            problems.Add($"書き戻しを断った: {outcome.Result}\n    引数: {args.ToJsonString()}");

            return;
        }

        var after = Saved(session);

        if (after != before)
        {
            problems.Add(
                $"書き戻しで図が変わった: {FirstDifference(before, after)}\n    引数: {args.ToJsonString()}"
            );
        }
        else if (session.WroteDiagram)
        {
            problems.Add("図は同じなのに、書いた（ファイルの更新か Undo の履歴）");
        }
    }

    /// <summary>最初に食い違う行</summary>
    private static string FirstDifference(string before, string after)
    {
        var left = before.Split('\n');
        var right = after.Split('\n');
        var index = Enumerable
            .Range(0, Math.Max(left.Length, right.Length))
            .First(i => left.ElementAtOrDefault(i) != right.ElementAtOrDefault(i));

        return $"「{left.ElementAtOrDefault(index)?.Trim()}」→「{right.ElementAtOrDefault(index)?.Trim()}」";
    }

    private static JsonObject With(JsonObject args, string name, JsonNode? value)
    {
        var copy = (JsonObject)args.DeepClone();
        copy[name] = value;

        return copy;
    }

    private static JsonObject Without(JsonObject args, params string[] names)
    {
        var copy = (JsonObject)args.DeepClone();

        foreach (var name in names)
        {
            copy.Remove(name);
        }

        return copy;
    }
}
