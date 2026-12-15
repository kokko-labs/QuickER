using System.Text.Json.Nodes;
using AwesomeAssertions;
using QuickER.Documents;
using QuickER.Model;

namespace QuickER.Tests.Document;

/// <summary>
/// <see cref="JsonStorageService.QueriesToJson"/> が、クエリの一覧の違いを図ファイル全体の直列化（<see cref="JsonStorageService.ToJson"/>）と
/// 同じ答えで見分けることを検証するテストクラス
/// </summary>
/// <remarks>
/// <para>
/// 行ごとに基準の一覧と 1 か所だけ変えた一覧を作り、2 つの直列化の一致が同じ答えで、それが行の期待と一致することを見る。
/// MCP の変更系ツールは何も変えない呼び出しを文書全体の <see cref="JsonStorageService.ToJson"/> の前後で見分け、
/// クエリ定義ダイアログと内蔵チャットの <c>set_query</c> は <see cref="JsonStorageService.QueriesToJson"/>
/// （<c>IErDiagramHost.QueriesSavedForm</c>）の前後で見分けるので、2 つが割れると同じ呼び出しで GUI と MCP の答えが割れる。
/// </para>
/// <para>
/// 比べる値が保存の形そのものなので、モデルに保存の項目を足せば比べる値にも入る。行は主な項目と並びの違いに絞る。
/// 生 SQL の辞書の方言の並びだけの違いは、保存すると並びが変わるので「違う」とする（行 <c>sql-dialect-order</c>）。
/// </para>
/// </remarks>
public sealed class QueriesSavedFormTests
{
    /// <summary>行（基準の一覧を変える手と、変えた後も同じとみなすか）</summary>
    /// <param name="Change">基準の一覧を変える手</param>
    /// <param name="Same">変えた後も同じとみなすか</param>
    public sealed record Row(Action<List<QueryDefinition>> Change, bool Same);

    private static readonly Guid EntityId = Guid.Parse("8b0c3c1e-0f0e-4a43-9d5b-6d1f6d2a0001");

    private static readonly Guid ColumnId = Guid.Parse("8b0c3c1e-0f0e-4a43-9d5b-6d1f6d2a0002");

    private static readonly Guid RelationshipId = Guid.Parse(
        "8b0c3c1e-0f0e-4a43-9d5b-6d1f6d2a0003"
    );

    /// <summary>行の表</summary>
    private static readonly IReadOnlyDictionary<string, Row> Rows = new Dictionary<string, Row>
    {
        ["separate-instances-same-content"] = new(_ => { }, Same: true),
        // 名前の前後の空白はモデルの setter が除くので、保存の形も同じ
        ["name-with-surrounding-spaces"] = new(q => q[0].Name = " ByCustomer ", Same: true),
        ["id"] = new(q => q[0].Id = Guid.NewGuid(), Same: false),
        ["entity-id"] = new(q => q[0].EntityId = Guid.NewGuid(), Same: false),
        ["name"] = new(q => q[0].Name = "ByCustomer2", Same: false),
        ["description"] = new(q => q[0].Description = "edited", Same: false),
        ["returns"] = new(q => q[0].Returns = QueryReturnShape.Single, Same: false),
        ["implementation"] = new(
            q => q[0].Implementation = QueryImplementationKind.Manual,
            Same: false
        ),
        ["scalar-type"] = new(q => q[1].ScalarType = "int64", Same: false),
        ["condition"] = new(q => q[0].Condition = "CustomerId <> @customerId", Same: false),
        ["has-paging"] = new(q => q[0].HasPaging = false, Same: false),
        ["result-type-name"] = new(q => q[0].ResultTypeName = "OtherRow", Same: false),
        ["include-graph"] = new(q => q[0].IncludeGraph = false, Same: false),
        ["sql-value"] = new(q => q[1].Sql["sqlite"] = "SELECT 2", Same: false),
        ["sql-added-dialect"] = new(q => q[1].Sql["postgresql"] = "SELECT 1", Same: false),
        ["sql-dialect-order"] = new(
            q =>
                q[1].Sql = new Dictionary<string, string>
                {
                    ["sqlite"] = "SELECT 1",
                    ["sqlserver"] = "SELECT 1",
                },
            Same: false
        ),
        ["parameter-name"] = new(q => q[0].Parameters[0].Name = "other", Same: false),
        ["parameter-type"] = new(q => q[0].Parameters[0].Type = "int64", Same: false),
        ["parameter-is-list"] = new(q => q[0].Parameters[0].IsList = true, Same: false),
        ["parameter-source-column"] = new(
            q => q[0].Parameters[0].SourceColumnId = ColumnId,
            Same: false
        ),
        ["parameter-omit-when"] = new(
            q => q[0].Parameters[0].OmitWhen = QueryParameterOmission.WhenNull,
            Same: false
        ),
        ["parameter-allow-null"] = new(q => q[1].Parameters[0].AllowNull = false, Same: false),
        ["parameter-added"] = new(
            q => q[0].Parameters.Add(new QueryParameter { Name = "more", Type = "int32" }),
            Same: false
        ),
        ["ordering-descending"] = new(q => q[0].OrderBy[0].Descending = false, Same: false),
        ["ordering-column"] = new(q => q[0].OrderBy[0].ColumnId = Guid.NewGuid(), Same: false),
        ["field-name"] = new(q => q[0].Fields[0].Name = "Other", Same: false),
        ["field-is-nullable"] = new(q => q[0].Fields[0].IsNullable = true, Same: false),
        ["include-end"] = new(q => q[0].Includes[0].End = QueryIncludeEnd.Child, Same: false),
        ["include-relationship"] = new(
            q => q[0].Includes[0].RelationshipId = Guid.NewGuid(),
            Same: false
        ),
        ["queries-reordered"] = new(q => q.Reverse(), Same: false),
        ["query-added"] = new(
            q => q.Add(new QueryDefinition { EntityId = EntityId, Name = "More" }),
            Same: false
        ),
        ["query-removed"] = new(q => q.RemoveAt(1), Same: false),
    };

    /// <summary>行の Id</summary>
    public static TheoryData<string> RowIds => new(Rows.Keys);

    /// <summary>
    /// 行ごとに、<see cref="JsonStorageService.QueriesToJson"/> の一致と、一覧を入れた文書の
    /// <see cref="JsonStorageService.ToJson"/> の一致が同じ答えで、行の期待と一致することを検証する
    /// </summary>
    /// <remarks>
    /// <para>
    /// クエリの部分に効く直列化の設定（列挙の名前・null の省略など）を <see cref="JsonStorageService.QueriesToJson"/> が
    /// 文書の直列化と違う形で持つと、2 つの答えが割れる行が赤になる。
    /// </para>
    /// <para>
    /// 答えが割れない設定の違い（列挙を名前でなく数で書くなど）も、変えた後の一覧の保存の形が文書の中のクエリの部分と
    /// 同じ JSON でなくなるので赤になる（空白の違いは比べない）。
    /// </para>
    /// </remarks>
    [Theory(
        DisplayName = "クエリの一覧の保存の形は、図ファイル全体の直列化と同じ答えで違いを見分ける"
    )]
    [MemberData(nameof(RowIds))]
    public void QueriesToJson_AgreesWithDocumentJson(string id)
    {
        var row = Rows[id];
        var before = Baseline();
        var after = Baseline();
        row.Change(after);

        var sameQueries = string.Equals(
            JsonStorageService.QueriesToJson(before),
            JsonStorageService.QueriesToJson(after),
            StringComparison.Ordinal
        );
        var sameDocument = string.Equals(
            JsonStorageService.ToJson(Document(before)),
            JsonStorageService.ToJson(Document(after)),
            StringComparison.Ordinal
        );

        sameQueries.Should().Be(sameDocument);
        sameQueries.Should().Be(row.Same);

        var queriesPart = JsonNode.Parse(JsonStorageService.ToJson(Document(after)))!["Schema"]![
            "Queries"
        ];
        JsonNode
            .DeepEquals(JsonNode.Parse(JsonStorageService.QueriesToJson(after)), queriesPart)
            .Should()
            .BeTrue();
    }

    /// <summary>
    /// 一覧を写した文字列は写した時点の値で、写した後に定義をその場で書き換えても動かないことを検証する
    /// </summary>
    [Fact(DisplayName = "クエリの一覧の保存の形は、写した後の定義の書き換えで動かない")]
    public void QueriesToJson_IsSnapshot()
    {
        var queries = Baseline();
        var before = JsonStorageService.QueriesToJson(queries);

        queries[0].Condition = "CustomerId <> @customerId";

        JsonStorageService.QueriesToJson(queries).Should().NotBe(before);
        JsonStorageService.QueriesToJson(Baseline()).Should().Be(before);
    }

    /// <summary>基準の一覧（行が変える項目を、既定と違う値で全部持つ）</summary>
    private static List<QueryDefinition> Baseline() =>
        [
            new QueryDefinition
            {
                Id = Guid.Parse("8b0c3c1e-0f0e-4a43-9d5b-6d1f6d2a0011"),
                EntityId = EntityId,
                Name = "ByCustomer",
                Description = "orders of a customer",
                Returns = QueryReturnShape.Projection,
                Condition = "CustomerId = @customerId",
                HasPaging = true,
                ResultTypeName = "OrderRow",
                IncludeGraph = true,
                Parameters = [new QueryParameter { Name = "customerId", Type = "int32" }],
                OrderBy = [new QueryOrdering { ColumnId = ColumnId, Descending = true }],
                Fields = [new ProjectionField { Name = "Customer", SourceColumnId = ColumnId }],
                Includes = [new QueryInclude { RelationshipId = RelationshipId }],
            },
            new QueryDefinition
            {
                Id = Guid.Parse("8b0c3c1e-0f0e-4a43-9d5b-6d1f6d2a0012"),
                EntityId = EntityId,
                Name = "CountByCustomer",
                Returns = QueryReturnShape.Scalar,
                ScalarType = "int32",
                Implementation = QueryImplementationKind.Sql,
                Parameters =
                [
                    new QueryParameter
                    {
                        Name = "customerId",
                        Type = "int32",
                        AllowNull = true,
                    },
                ],
                Sql = new Dictionary<string, string>
                {
                    ["sqlserver"] = "SELECT 1",
                    ["sqlite"] = "SELECT 1",
                },
            },
        ];

    /// <summary>一覧だけを持つ文書（ほかの値は既定のまま）</summary>
    private static DiagramDocument Document(List<QueryDefinition> queries) =>
        new() { Schema = new ErDiagram { Queries = queries } };
}
