using System.IO;
using System.Text.Json;
using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Documents;
using QuickER.Mcp.Tools;
using QuickER.Model;
using QuickER.Provider.SqlServer;
using QuickER.Services;
using QuickER.Tests.TestSupport;
using QuickER.ViewModels;

namespace QuickER.Tests.Mcp.Tools;

/// <summary>
/// 制約の既定名が、作成・表示の経路（GUI の手作成・内蔵チャットのツール・MCP のツール・DDL）で揃うことを検証するテストクラス
/// </summary>
/// <remarks>
/// <para>
/// GUI の手作成は <c>FK_{安全化した子}_{安全化した親}</c> を付けるのに、ツール 2 系統は素のテーブル名を連結していたため、
/// <c>dbo.Orders</c> のようなスキーマ付きの名前では作成経路によって制約名が割れていた。
/// 一意制約の合成名も同様に、DDL は安全化してから合成するのに、ツールの要約表示は素の名前から合成していた。
/// 規則は <see cref="ConstraintNames"/> と <see cref="UniqueConstraint.SynthesizeName"/> にまとめてある。
/// </para>
/// <para>
/// 既存の <c>ErDiagramToolHostParityTests</c> は 2 つのツールホストどうしを比べるので、両方が同じように素の連結へ
/// 戻っても緑のままになる。ここでは GUI の手作成と DDL を基準に、名前そのものを照合する。
/// </para>
/// </remarks>
public sealed class ConstraintNameCreationPathTests : IDisposable
{
    private const string Parent = "dbo.Customer";
    private const string Child = "dbo.Order";

    /// <summary>このテストで開いた MCP 側のセッション（図ファイルはテストの終わりまで使うので、後始末は Dispose で）</summary>
    private readonly List<FileToolHostSession> _fileSessions = [];

    public void Dispose()
    {
        foreach (var session in _fileSessions)
        {
            session.Dispose();
        }
    }

    /// <summary>親子 2 テーブル（子は一意制約の候補列 code を持つ）を作るツール呼び出し</summary>
    private static (string Tool, object Args)[] TableSteps() =>
        [
            ("add_entity", new { table_name = Parent }),
            (
                "add_column",
                new
                {
                    table_name = Parent,
                    column_name = "CustomerId",
                    data_type = "int",
                    is_primary_key = true,
                    is_nullable = false,
                }
            ),
            ("add_entity", new { table_name = Child }),
            (
                "add_column",
                new
                {
                    table_name = Child,
                    column_name = "OrderId",
                    data_type = "int",
                    is_primary_key = true,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = Child,
                    column_name = "CustomerId",
                    data_type = "int",
                    is_primary_key = false,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = Child,
                    column_name = "code",
                    data_type = "nvarchar(20)",
                    is_primary_key = false,
                    is_nullable = false,
                }
            ),
        ];

    private static (string Tool, object Args) AddRelationship() =>
        (
            "add_relationship",
            new
            {
                source_table = Parent,
                target_table = Child,
                relationship_type = "OneToMany",
            }
        );

    private static (string Tool, object Args) AddUnique() =>
        ("set_unique_constraint", new { table_name = Child, columns = new[] { "code" } });

    private static JsonElement Json(object args) => JsonSerializer.SerializeToElement(args);

    /// <summary>内蔵チャットのツールを実行した ViewModel を返す</summary>
    private static MainViewModel RunGuiTools(params (string Tool, object Args)[] steps)
    {
        var session = TwoHostToolHarness.OpenGui();

        foreach (var (tool, args) in steps)
        {
            session.Execute(tool, Json(args)).Success.Should().BeTrue($"GUI: {tool}");
        }

        return session.ViewModel;
    }

    /// <summary>MCP のツールを実行したファイルのパスを返す</summary>
    private string RunDocumentTools(params (string Tool, object Args)[] steps)
    {
        var session = TwoHostToolHarness.OpenFile("sqlserver");
        _fileSessions.Add(session);

        foreach (var (tool, args) in steps)
        {
            session.Execute(tool, Json(args)).Success.Should().BeTrue($"MCP: {tool}");
        }

        return session.FilePath;
    }

    [Fact(
        DisplayName = "スキーマ付きのテーブル名で、GUI の手作成・内蔵チャット・MCP が同じ外部キー名を付ける"
    )]
    public void ForeignKeyName_IsTheSameOnEveryCreationPath()
    {
        const string expected = "FK_dbo_Order_dbo_Customer";

        // GUI の手作成（リレーション作成モードで親 → 子の順にクリック）
        var manual = RunGuiTools(TableSteps());
        manual.StartAddOneToManyCommand.Execute(null);
        manual.OnEntityClicked(manual.Entities.Single(entity => entity.TableName == Parent));
        manual.OnEntityClicked(manual.Entities.Single(entity => entity.TableName == Child));

        // 内蔵チャット・MCP のツール
        var chat = RunGuiTools([.. TableSteps(), AddRelationship()]);
        var mcp = JsonStorageService
            .Load(RunDocumentTools([.. TableSteps(), AddRelationship()]))
            .Schema;

        manual.Relationships.Single().ConstraintName.Should().Be(expected, "GUI の手作成");
        chat.Relationships.Single().ConstraintName.Should().Be(expected, "内蔵チャットのツール");
        mcp.Relationships.Single().ConstraintName.Should().Be(expected, "MCP のツール");
    }

    /// <summary>
    /// 一意制約の名前を、ツールの要約が DDL と同じ名前で示すことを検証する。行は 2 つ＝ぶつからない図（安全化した合成名）と、
    /// 親の表の名前を持つ一意制約が子の合成名と同じ図（DDL も要約も番号つきの名前＝図全体で決めた名前）
    /// </summary>
    [Theory(
        DisplayName = "スキーマ付きのテーブル名で、ツールの要約が一意制約の名前を DDL と同じ名前で示す"
    )]
    [InlineData(false, "UQ_dbo_Order_code")]
    [InlineData(true, "UQ_dbo_Order_code_2")]
    public void UniqueConstraintName_InSummaryMatchesDdl(bool collides, string expected)
    {
        (string Tool, object Args)[] steps = collides
            ?
            [
                .. TableSteps(),
                (
                    "set_unique_constraint",
                    new
                    {
                        table_name = Parent,
                        columns = new[] { "CustomerId" },
                        name = "UQ_dbo_Order_code",
                    }
                ),
                AddUnique(),
            ]
            : [.. TableSteps(), AddUnique()];
        var chat = RunGuiTools(steps);
        var file = RunDocumentTools(steps);

        var ddl = new SqlServerDdlGenerator().Build(JsonStorageService.Load(file).Schema);

        ddl.Should().Contain($"[{expected}]", "DDL は安全化した名前で一意制約を作る");

        if (collides)
        {
            ddl.Should()
                .Contain("[UQ_dbo_Order_code] UNIQUE ([CustomerId])", "名前を持つ制約はそのまま");
            chat.Entities.Single(e => e.TableName == Child)
                .UniqueConstraints.Single()
                .ResolvedName.Should()
                .Be(expected, "プロパティパネルの名前のプレビュー");
        }

        ErDiagramDynamicTools
            .Execute("get_diagram_summary", Json(new { }), chat)
            .Result.Should()
            .Contain(expected, "内蔵チャットの要約");
        DocumentErDiagramToolHost
            .Execute("get_diagram_summary", file, Json(new { }), QueryTypeTokens.All)
            .Result.Should()
            .Contain(expected, "MCP の要約");
    }

    /// <summary>
    /// 既定名が別の組と同じになる 2 本目（子 <c>A_B</c>・親 <c>C</c> の後の、子 <c>A</c>・親 <c>B_C</c>＝どちらも
    /// <c>FK_A_B_C</c>）に、GUI の手作成・内蔵チャット・MCP が同じ一意な名前を付け、DDL の制約名が重複しないことを検証する
    /// </summary>
    [Fact(
        DisplayName = "別の組と既定名が同じになる外部キーに、GUI の手作成・内蔵チャット・MCP が同じ一意な名前を付ける"
    )]
    public void UniqueForeignKeyName_IsTheSameOnEveryCreationPath()
    {
        (string Tool, object Args)[] tables =
        [
            .. KeyedTable("C", "CId"),
            .. KeyedTable("A_B", "A_BId", "CId"),
            .. KeyedTable("B_C", "B_CId"),
            .. KeyedTable("A", "AId", "B_CId"),
        ];
        (string Tool, object Args)[] relationships =
        [
            (
                "add_relationship",
                new
                {
                    source_table = "C",
                    target_table = "A_B",
                    relationship_type = "OneToMany",
                }
            ),
            (
                "add_relationship",
                new
                {
                    source_table = "B_C",
                    target_table = "A",
                    relationship_type = "OneToMany",
                }
            ),
        ];
        string[] expected = ["FK_A_B_C", "FK_A_B_C_B_CId"];

        // GUI の手作成（リレーション作成モードで親 → 子の順にクリック）
        var manual = RunGuiTools(tables);

        foreach (var (parent, child) in new[] { ("C", "A_B"), ("B_C", "A") })
        {
            manual.StartAddOneToManyCommand.Execute(null);
            manual.OnEntityClicked(manual.Entities.Single(entity => entity.TableName == parent));
            manual.OnEntityClicked(manual.Entities.Single(entity => entity.TableName == child));
        }

        // 内蔵チャット・MCP のツール
        var chat = RunGuiTools([.. tables, .. relationships]);
        var mcp = JsonStorageService.Load(RunDocumentTools([.. tables, .. relationships])).Schema;

        manual
            .Relationships.Select(relationship => relationship.ConstraintName)
            .Should()
            .Equal(expected, "GUI の手作成");
        chat.Relationships.Select(relationship => relationship.ConstraintName)
            .Should()
            .Equal(expected, "内蔵チャットのツール");
        mcp.Relationships.Select(relationship => relationship.ConstraintName)
            .Should()
            .Equal(expected, "MCP のツール");

        var ddl = new SqlServerDdlGenerator().Build(manual.ToDiagramModel());

        foreach (var name in expected)
        {
            ddl.Should().Contain($"[{name}]", "DDL は付けた名前で外部キーを作る");
        }
    }

    /// <summary>int の主キー 1 列と、残りの int 列を持つテーブルを作るツール呼び出し</summary>
    private static (string Tool, object Args)[] KeyedTable(
        string tableName,
        string keyColumn,
        params string[] otherColumns
    ) =>
        [
            ("add_entity", new { table_name = tableName }),
            (
                "add_column",
                new
                {
                    table_name = tableName,
                    column_name = keyColumn,
                    data_type = "int",
                    is_primary_key = true,
                    is_nullable = false,
                }
            ),
            .. otherColumns.Select(column =>
                (
                    "add_column",
                    (object)
                        new
                        {
                            table_name = tableName,
                            column_name = column,
                            data_type = "int",
                            is_primary_key = false,
                            is_nullable = false,
                        }
                )
            ),
        ];

    /// <summary>
    /// ツールが衝突の判定に使う既存の制約名（<see cref="ConstraintNames.CollectExisting"/>）が、DDL が実際に付ける
    /// 名前と一致し、役割の違う 2 本目の外部キーが DDL でも別の名前になることを検証する
    /// </summary>
    [Fact(
        DisplayName = "スキーマ付きのテーブル名で、ツールが数える既存の制約名は DDL が付ける名前と一致する"
    )]
    public void ExistingConstraintNames_MatchDdl()
    {
        var file = RunDocumentTools([
            .. TableSteps(),
            (
                "add_column",
                new
                {
                    table_name = Child,
                    column_name = "ShipToCustomerId",
                    data_type = "int",
                    is_primary_key = false,
                    is_nullable = false,
                }
            ),
            AddRelationship(),
            (
                "add_relationship",
                new
                {
                    source_table = Parent,
                    source_columns = new[] { "CustomerId" },
                    target_table = Child,
                    target_columns = new[] { "ShipToCustomerId" },
                    relationship_type = "OneToMany",
                }
            ),
            AddUnique(),
        ]);
        var schema = JsonStorageService.Load(file).Schema;
        var ddl = new SqlServerDdlGenerator().Build(schema);
        var existing = ConstraintNames.CollectExisting(
            schema,
            IdentifierLengthLimits.ForDbms(schema.TargetDbms)
        );

        existing
            .Should()
            .BeEquivalentTo(
                "FK_dbo_Order_dbo_Customer",
                "FK_dbo_Order_dbo_Customer_ShipToCustomerId",
                "PK_dbo_Customer",
                "PK_dbo_Order",
                "UQ_dbo_Order_code"
            );

        foreach (var name in existing)
        {
            ddl.Should().Contain($"[{name}]", "ツールが数える名前は DDL が付ける名前と同じ");
        }
    }
}
