using AwesomeAssertions;
using QuickER.Documents;
using QuickER.Model;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Document;

internal static partial class DocumentFormatRows
{
    /// <summary>
    /// 計算列・採番列の印の往復と、印のキーの無い JSON の読み込み
    /// </summary>
    /// <remarks>
    /// <see cref="DiagramDocument.Version"/> は据え置き（1 のまま）。印のキーの無い JSON はプロパティ欠落＝
    /// <c>false</c> として読め、失われるのは「書き込みから外す」指定だけ（列そのものは残る）。
    /// <c>bool</c> なので明示的な <c>null</c> は System.Text.Json が型不一致として拒否する（修復口がない）。
    /// </remarks>
    private static IEnumerable<ScenarioRow<FormatCase>> ColumnFlagRows() =>
        [
            Row(
                "roundtrip-computed-column-flag-preserved",
                "Save → Load で計算列フラグが往復する",
                new FormatCase
                {
                    Stage = FormatStage.RoundTrip,
                    Result = FormatResult.Loaded,
                    Document = () =>
                        FlagDocument(
                            new Column
                            {
                                Name = "qty",
                                DataType = "int",
                                IsComputed = false,
                            },
                            new Column
                            {
                                Name = "total",
                                DataType = "decimal(21,2)",
                                IsComputed = true,
                            }
                        ),
                    Expect = o =>
                    {
                        var loadedEntity = o.Loaded!.Schema.Entities.Should().ContainSingle().Which;
                        loadedEntity.Columns.Select(c => c.IsComputed).Should().Equal(false, true);
                    },
                }
            ),
            Row(
                "load-json-without-is-computed-yields-false",
                "IsComputed の無い JSON は false として読める",
                new FormatCase
                {
                    Stage = FormatStage.Load,
                    Result = FormatResult.Loaded,
                    Json = ColumnFlagJsonWithoutFlags(),
                    Expect = o =>
                    {
                        var column = o.Loaded!.Schema.Entities.Should()
                            .ContainSingle()
                            .Which.Columns.Should()
                            .ContainSingle()
                            .Which;
                        // 列そのものは残り、落ちるのは「書き込みから外す」指定だけ
                        column.Name.Should().Be("total");
                        column.IsComputed.Should().BeFalse();
                    },
                }
            ),
            Row(
                "tryload-explicit-null-is-computed-rejected-as-invalid-json",
                "明示的な null の IsComputed は読込を拒否する",
                new FormatCase
                {
                    Stage = FormatStage.TryLoad,
                    Result = FormatResult.InvalidJson,
                    Json = NullColumnFlagJson("IsComputed"),
                    Expect = o => o.Error.Should().Be(DocumentLoadError.InvalidJson),
                }
            ),
            Row(
                "roundtrip-identity-column-flag-preserved",
                "Save → Load で DB が採番する列の印が往復する",
                new FormatCase
                {
                    Stage = FormatStage.RoundTrip,
                    Result = FormatResult.Loaded,
                    Document = () =>
                        FlagDocument(
                            new Column
                            {
                                Name = "qty",
                                DataType = "int",
                                IsIdentity = false,
                            },
                            new Column
                            {
                                Name = "total",
                                DataType = "decimal(21,2)",
                                IsIdentity = true,
                            }
                        ),
                    Expect = o =>
                    {
                        var loadedEntity = o.Loaded!.Schema.Entities.Should().ContainSingle().Which;
                        loadedEntity.Columns.Select(c => c.IsIdentity).Should().Equal(false, true);
                    },
                }
            ),
            Row(
                "load-json-without-is-identity-yields-false",
                "IsIdentity の無い JSON は false として読める",
                new FormatCase
                {
                    Stage = FormatStage.Load,
                    Result = FormatResult.Loaded,
                    Json = ColumnFlagJsonWithoutFlags(),
                    Expect = o =>
                    {
                        var column = o.Loaded!.Schema.Entities.Should()
                            .ContainSingle()
                            .Which.Columns.Should()
                            .ContainSingle()
                            .Which;
                        // 列そのものは残り、落ちるのは「書き込みから外す」指定だけ
                        column.Name.Should().Be("total");
                        column.IsIdentity.Should().BeFalse();
                    },
                }
            ),
            Row(
                "tryload-explicit-null-is-identity-rejected-as-invalid-json",
                "明示的な null の IsIdentity は読込を拒否する",
                new FormatCase
                {
                    Stage = FormatStage.TryLoad,
                    Result = FormatResult.InvalidJson,
                    Json = NullColumnFlagJson("IsIdentity"),
                    Expect = o => o.Error.Should().Be(DocumentLoadError.InvalidJson),
                }
            ),
        ];

    /// <summary>
    /// 論理の制約（<see cref="Relationship.IsLogical"/>・<see cref="UniqueConstraint.IsLogical"/>）の往復と、印のキーの無い JSON の読み込み
    /// </summary>
    /// <remarks>
    /// <see cref="DiagramDocument.Version"/> は据え置き（1 のまま）。印は <c>true</c> のときだけ書き、キーの無い JSON は <c>false</c>
    /// （DB に作る本物の制約）として読める。失われるのは「DB に作らない」指定だけ（関係・一意制約そのものは残る）。
    /// <c>bool</c> なので明示的な <c>null</c> は System.Text.Json が型不一致として拒否する（計算列の印と同じ）。
    /// </remarks>
    private static IEnumerable<ScenarioRow<FormatCase>> LogicalConstraintRows() =>
        [
            Row(
                "roundtrip-logical-constraint-flags-preserved-and-false-omitted",
                "Save → Load で論理の印が往復し、ファイルには true の印だけが書かれる（false は省く）",
                new FormatCase
                {
                    Stage = FormatStage.RoundTrip,
                    Result = FormatResult.Loaded,
                    Document = () => LogicalConstraintDocument(),
                    Expect = o =>
                    {
                        var shop = o.Loaded!.Schema.Entities.Single(e => e.TableName == "Shop");
                        shop.UniqueConstraints.Select(c => c.IsLogical).Should().Equal(false, true);
                        o.Loaded.Schema.Relationships.Select(r => r.IsLogical)
                            .Should()
                            .Equal(false, true);
                        // 本物の制約（false）はキーを書かず、論理の制約だけが印を持つ
                        o.FileText.Should().NotContain("\"IsLogical\": false");
                        System
                            .Text.RegularExpressions.Regex.Count(o.FileText!, "\"IsLogical\": true")
                            .Should()
                            .Be(2);
                    },
                }
            ),
            Row(
                "load-json-without-is-logical-yields-false",
                "IsLogical の無い JSON は、リレーション・一意制約とも false（DB に作る）として読める",
                new FormatCase
                {
                    Stage = FormatStage.Load,
                    Result = FormatResult.Loaded,
                    Json = LogicalConstraintJson(relationshipFlag: null, uniqueFlag: null),
                    Expect = o =>
                    {
                        // 関係・一意制約そのものは残り、落ちるのは「DB に作らない」指定だけ
                        o.Loaded!.Schema.Relationships.Should()
                            .ContainSingle()
                            .Which.IsLogical.Should()
                            .BeFalse();
                        o.Loaded.Schema.Entities.SelectMany(e => e.UniqueConstraints)
                            .Should()
                            .ContainSingle()
                            .Which.IsLogical.Should()
                            .BeFalse();
                    },
                }
            ),
            Row(
                "tryload-explicit-null-is-logical-on-relationship-rejected-as-invalid-json",
                "リレーションの明示的な null の IsLogical は読込を拒否する",
                new FormatCase
                {
                    Stage = FormatStage.TryLoad,
                    Result = FormatResult.InvalidJson,
                    Json = LogicalConstraintJson(relationshipFlag: "null", uniqueFlag: null),
                    Expect = o => o.Error.Should().Be(DocumentLoadError.InvalidJson),
                }
            ),
            Row(
                "tryload-explicit-null-is-logical-on-unique-constraint-rejected-as-invalid-json",
                "一意制約の明示的な null の IsLogical は読込を拒否する",
                new FormatCase
                {
                    Stage = FormatStage.TryLoad,
                    Result = FormatResult.InvalidJson,
                    Json = LogicalConstraintJson(relationshipFlag: null, uniqueFlag: "null"),
                    Expect = o => o.Error.Should().Be(DocumentLoadError.InvalidJson),
                }
            ),
        ];

    /// <summary>
    /// グラフ保存の対象にしない印（<see cref="Relationship.ExcludeFromGraphSave"/>）の往復と、印のキーの無い JSON の読み込み
    /// </summary>
    /// <remarks>
    /// <see cref="DiagramDocument.Version"/> は据え置き（1 のまま）。印は <c>true</c> のときだけ書き、キーの無い JSON は <c>false</c>
    /// （グラフ保存の対象）として読める。<c>bool</c> なので明示的な <c>null</c> は System.Text.Json が型不一致として拒否する
    /// （論理の印と同じ）。
    /// </remarks>
    private static IEnumerable<ScenarioRow<FormatCase>> GraphSaveExclusionRows() =>
        [
            Row(
                "roundtrip-graph-save-exclusion-flag-preserved-and-false-omitted",
                "Save → Load でグラフ保存の対象にしない印が往復し、ファイルには true の印だけが書かれる（false は省く）",
                new FormatCase
                {
                    Stage = FormatStage.RoundTrip,
                    Result = FormatResult.Loaded,
                    Document = () => GraphSaveExclusionDocument(),
                    Expect = o =>
                    {
                        o.Loaded!.Schema.Relationships.Select(r => r.ExcludeFromGraphSave)
                            .Should()
                            .Equal(false, true);
                        o.FileText.Should().NotContain("\"ExcludeFromGraphSave\": false");
                        System
                            .Text.RegularExpressions.Regex.Count(
                                o.FileText!,
                                "\"ExcludeFromGraphSave\": true"
                            )
                            .Should()
                            .Be(1);
                    },
                }
            ),
            Row(
                "load-json-without-exclude-from-graph-save-yields-false",
                "ExcludeFromGraphSave の無い JSON は、リレーションを false（グラフ保存の対象）として読める",
                new FormatCase
                {
                    Stage = FormatStage.Load,
                    Result = FormatResult.Loaded,
                    Json = LogicalConstraintJson(relationshipFlag: null, uniqueFlag: null),
                    Expect = o =>
                        o.Loaded!.Schema.Relationships.Should()
                            .ContainSingle()
                            .Which.ExcludeFromGraphSave.Should()
                            .BeFalse(),
                }
            ),
            Row(
                "load-json-with-exclude-from-graph-save-true-yields-true",
                "ExcludeFromGraphSave が true の JSON は、リレーションを true として読める（論理の印とは別に持つ）",
                new FormatCase
                {
                    Stage = FormatStage.Load,
                    Result = FormatResult.Loaded,
                    Json = LogicalConstraintJson(
                        relationshipFlag: null,
                        uniqueFlag: null,
                        graphSaveFlag: "true"
                    ),
                    Expect = o =>
                    {
                        var relationship = o.Loaded!.Schema.Relationships.Should()
                            .ContainSingle()
                            .Subject;
                        relationship.ExcludeFromGraphSave.Should().BeTrue();
                        relationship.IsLogical.Should().BeFalse();
                    },
                }
            ),
            Row(
                "tryload-explicit-null-exclude-from-graph-save-rejected-as-invalid-json",
                "リレーションの明示的な null の ExcludeFromGraphSave は読込を拒否する",
                new FormatCase
                {
                    Stage = FormatStage.TryLoad,
                    Result = FormatResult.InvalidJson,
                    Json = LogicalConstraintJson(
                        relationshipFlag: null,
                        uniqueFlag: null,
                        graphSaveFlag: "null"
                    ),
                    Expect = o => o.Error.Should().Be(DocumentLoadError.InvalidJson),
                }
            ),
        ];

    /// <summary>
    /// 同期の対象にしない印（<see cref="Entity.ExcludeFromSync"/>）の往復と、印のキーの無い JSON の読み込み
    /// </summary>
    /// <remarks>
    /// <see cref="DiagramDocument.Version"/> は据え置き（1 のまま）。印は <c>true</c> のときだけ書き、キーの無い JSON は <c>false</c>
    /// （同期の対象）として読める。<c>bool</c> なので明示的な <c>null</c> は System.Text.Json が型不一致として拒否する
    /// （グラフ保存の対象にしない印と同じ）。
    /// </remarks>
    private static IEnumerable<ScenarioRow<FormatCase>> SyncExclusionRows() =>
        [
            Row(
                "roundtrip-sync-exclusion-flag-preserved-and-false-omitted",
                "Save → Load で同期の対象にしない印が往復し、ファイルには true の印だけが書かれる（false は省く）",
                new FormatCase
                {
                    Stage = FormatStage.RoundTrip,
                    Result = FormatResult.Loaded,
                    Document = () => SyncExclusionDocument(),
                    Expect = o =>
                    {
                        o.Loaded!.Schema.Entities.Select(e => e.ExcludeFromSync)
                            .Should()
                            .Equal(false, true);
                        o.FileText.Should().NotContain("\"ExcludeFromSync\": false");
                        System
                            .Text.RegularExpressions.Regex.Count(
                                o.FileText!,
                                "\"ExcludeFromSync\": true"
                            )
                            .Should()
                            .Be(1);
                    },
                }
            ),
            Row(
                "load-json-without-exclude-from-sync-yields-false",
                "ExcludeFromSync の無い JSON は、テーブルを false（同期の対象）として読める",
                new FormatCase
                {
                    Stage = FormatStage.Load,
                    Result = FormatResult.Loaded,
                    Json = LogicalConstraintJson(relationshipFlag: null, uniqueFlag: null),
                    Expect = o =>
                        o.Loaded!.Schema.Entities.Select(e => e.ExcludeFromSync)
                            .Should()
                            .Equal(false, false),
                }
            ),
            Row(
                "load-json-with-exclude-from-sync-true-yields-true",
                "ExcludeFromSync が true の JSON は、そのテーブルだけを true として読める",
                new FormatCase
                {
                    Stage = FormatStage.Load,
                    Result = FormatResult.Loaded,
                    Json = LogicalConstraintJson(
                        relationshipFlag: null,
                        uniqueFlag: null,
                        syncFlag: "true"
                    ),
                    Expect = o =>
                        o.Loaded!.Schema.Entities.Select(e => e.ExcludeFromSync)
                            .Should()
                            .Equal(false, true),
                }
            ),
            Row(
                "tryload-explicit-null-exclude-from-sync-rejected-as-invalid-json",
                "テーブルの明示的な null の ExcludeFromSync は読込を拒否する",
                new FormatCase
                {
                    Stage = FormatStage.TryLoad,
                    Result = FormatResult.InvalidJson,
                    Json = LogicalConstraintJson(
                        relationshipFlag: null,
                        uniqueFlag: null,
                        syncFlag: "null"
                    ),
                    Expect = o => o.Error.Should().Be(DocumentLoadError.InvalidJson),
                }
            ),
        ];

    /// <summary>同期の対象のテーブルと対象にしないテーブルを 1 つずつ持つ図（Owner は対象・Shop は対象にしない）</summary>
    private static DiagramDocument SyncExclusionDocument()
    {
        var document = LogicalConstraintDocument();
        document.Schema.Entities[1].ExcludeFromSync = true;
        return document;
    }

    /// <summary>グラフ保存の対象のリレーションと対象にしないリレーションを 1 本ずつ持つ図（Owner → Shop の 2 本）</summary>
    private static DiagramDocument GraphSaveExclusionDocument()
    {
        var document = LogicalConstraintDocument();

        foreach (var relationship in document.Schema.Relationships)
        {
            relationship.IsLogical = false;
        }

        document.Schema.Relationships[1].ExcludeFromGraphSave = true;
        return document;
    }

    /// <summary>本物と論理の一意制約・リレーションを 1 つずつ持つ図（Owner → Shop の 2 本・Shop の一意制約 2 つ）</summary>
    private static DiagramDocument LogicalConstraintDocument()
    {
        var ownerId = new Column
        {
            Name = "Id",
            DataType = "int",
            IsPrimaryKey = true,
        };
        var owner = new Entity { TableName = "Owner", Columns = { ownerId } };
        var code = new Column { Name = "Code", DataType = "int" };
        var ownerRef = new Column { Name = "OwnerId", DataType = "int" };
        var managerRef = new Column { Name = "ManagerId", DataType = "int" };
        var shop = new Entity
        {
            TableName = "Shop",
            Columns = { code, ownerRef, managerRef },
            UniqueConstraints =
            {
                new UniqueConstraint { ColumnIds = [code.Id] },
                new UniqueConstraint { ColumnIds = [ownerRef.Id], IsLogical = true },
            },
        };

        return new DiagramDocument
        {
            Schema = new ErDiagram
            {
                Entities = { owner, shop },
                Relationships =
                {
                    new Relationship
                    {
                        SourceEntityId = owner.Id,
                        TargetEntityId = shop.Id,
                        ColumnPairs = [new(ownerId.Id, ownerRef.Id)],
                    },
                    new Relationship
                    {
                        SourceEntityId = owner.Id,
                        TargetEntityId = shop.Id,
                        ColumnPairs = [new(ownerId.Id, managerRef.Id)],
                        IsLogical = true,
                    },
                },
            },
        };
    }

    /// <summary>
    /// リレーション 1 本と一意制約 1 つを持つ JSON（<paramref name="relationshipFlag"/>・<paramref name="uniqueFlag"/> が null なら
    /// IsLogical のキーを書かず、そうでなければその JSON の値を書く）
    /// </summary>
    /// <param name="graphSaveFlag">リレーションの ExcludeFromGraphSave の JSON の値（null ならキーを書かない）</param>
    /// <param name="syncFlag">Shop のテーブルの ExcludeFromSync の JSON の値（null ならキーを書かない）</param>
    private static string LogicalConstraintJson(
        string? relationshipFlag,
        string? uniqueFlag,
        string? graphSaveFlag = null,
        string? syncFlag = null
    )
    {
        var shopSyncProperty = syncFlag is null ? "" : $"\"ExcludeFromSync\": {syncFlag},";
        var relationshipProperty =
            (relationshipFlag is null ? "" : $", \"IsLogical\": {relationshipFlag}")
            + (graphSaveFlag is null ? "" : $", \"ExcludeFromGraphSave\": {graphSaveFlag}");
        var uniqueProperty = uniqueFlag is null ? "" : $", \"IsLogical\": {uniqueFlag}";

        return $$"""
            {
              "Version": 1,
              "Schema": {
                "TargetDbms": "sqlserver",
                "Entities": [
                  {
                    "Id": "11111111-1111-1111-1111-111111111111",
                    "TableName": "Owner",
                    "Columns": [
                      { "Id": "22222222-2222-2222-2222-222222222222", "Name": "Id", "DataType": "int", "IsPrimaryKey": true }
                    ]
                  },
                  {
                    "Id": "33333333-3333-3333-3333-333333333333",
                    "TableName": "Shop",{{shopSyncProperty}}
                    "Columns": [
                      { "Id": "44444444-4444-4444-4444-444444444444", "Name": "OwnerId", "DataType": "int" }
                    ],
                    "UniqueConstraints": [
                      { "Id": "55555555-5555-5555-5555-555555555555", "ColumnIds": ["44444444-4444-4444-4444-444444444444"]{{uniqueProperty}} }
                    ]
                  }
                ],
                "Relationships": [
                  {
                    "Id": "66666666-6666-6666-6666-666666666666",
                    "SourceEntityId": "11111111-1111-1111-1111-111111111111",
                    "TargetEntityId": "33333333-3333-3333-3333-333333333333",
                    "ColumnPairs": [
                      { "SourceColumnId": "22222222-2222-2222-2222-222222222222", "TargetColumnId": "44444444-4444-4444-4444-444444444444" }
                    ]{{relationshipProperty}}
                  }
                ]
              }
            }
            """;
    }

    /// <summary>Items テーブルに指定の列を持たせた図</summary>
    private static DiagramDocument FlagDocument(params Column[] columns)
    {
        var entity = new Entity { TableName = "Items" };

        foreach (var column in columns)
        {
            entity.Columns.Add(column);
        }

        return new DiagramDocument { Schema = new ErDiagram { Entities = { entity } } };
    }

    /// <summary>印のプロパティを持たない JSON（total 列 1 本）</summary>
    private static string ColumnFlagJsonWithoutFlags() =>
        """
            {
              "Version": 1,
              "Schema": {
                "TargetDbms": "sqlserver",
                "Entities": [
                  {
                    "Id": "11111111-1111-1111-1111-111111111111",
                    "TableName": "Items",
                    "Columns": [
                      { "Id": "22222222-2222-2222-2222-222222222222", "Name": "total", "DataType": "decimal(21,2)" }
                    ]
                  }
                ],
                "Relationships": []
              }
            }
            """;

    /// <summary>印のプロパティに明示的な null を書いた JSON（total 列 1 本）</summary>
    private static string NullColumnFlagJson(string property) =>
        $$"""
            {
              "Version": 1,
              "Schema": {
                "TargetDbms": "sqlserver",
                "Entities": [
                  {
                    "Id": "11111111-1111-1111-1111-111111111111",
                    "TableName": "Items",
                    "Columns": [
                      { "Id": "22222222-2222-2222-2222-222222222222", "Name": "total", "DataType": "int", "{{property}}": null }
                    ]
                  }
                ],
                "Relationships": []
              }
            }
            """;

    /// <summary>
    /// 名前付きクエリのパラメータの省略の印（<see cref="QueryParameter.OmitWhen"/>）の往復と、印のキーの無い JSON・知らない名前の読み込み
    /// </summary>
    /// <remarks>
    /// <para><see cref="DiagramDocument.Version"/> は据え置き（1 のまま）。印は <see cref="QueryParameterOmission.Never"/> でないときだけ名前で書き、
    /// キーの無い JSON は <see cref="QueryParameterOmission.Never"/>（条件の項を外さない）として読める。</para>
    /// <para>知らない名前は列挙の変換器が型不一致として拒否する（ほかの列挙のプロパティと同じ）。</para>
    /// </remarks>
    private static IEnumerable<ScenarioRow<FormatCase>> QueryParameterOmissionRows() =>
        [
            Row(
                "roundtrip-query-parameter-omission-preserved-and-never-omitted",
                "Save → Load で省略の印が往復し、ファイルには Never でない印だけが名前で書かれる",
                new FormatCase
                {
                    Stage = FormatStage.RoundTrip,
                    Result = FormatResult.Loaded,
                    Document = () => QueryParameterOmissionDocument(),
                    Expect = o =>
                    {
                        o.Loaded!.Schema.Queries.Should()
                            .ContainSingle()
                            .Which.Parameters.Select(p => p.OmitWhen)
                            .Should()
                            .Equal(
                                QueryParameterOmission.Never,
                                QueryParameterOmission.WhenNull,
                                QueryParameterOmission.WhenNullOrEmpty
                            );
                        // Never はキーを書かず、ほかの 2 つは数でなく名前で書く
                        o.FileText.Should().NotContain("\"Never\"");
                        o.FileText.Should().Contain("\"OmitWhen\": \"WhenNull\"");
                        o.FileText.Should().Contain("\"OmitWhen\": \"WhenNullOrEmpty\"");
                        System
                            .Text.RegularExpressions.Regex.Count(o.FileText!, "\"OmitWhen\"")
                            .Should()
                            .Be(2);
                    },
                }
            ),
            Row(
                "load-json-without-omit-when-yields-never",
                "OmitWhen の無い JSON のパラメータは Never（条件の項を外さない）として読める",
                new FormatCase
                {
                    Stage = FormatStage.Load,
                    Result = FormatResult.Loaded,
                    Json = QueryParameterOmissionJson(omitWhen: null),
                    Expect = o =>
                        o.Loaded!.Schema.Queries.Should()
                            .ContainSingle()
                            .Which.Parameters.Should()
                            .ContainSingle()
                            .Which.OmitWhen.Should()
                            .Be(QueryParameterOmission.Never),
                }
            ),
            Row(
                "tryload-unknown-omit-when-name-rejected-as-invalid-json",
                "知らない名前の OmitWhen は読込を拒否する",
                new FormatCase
                {
                    Stage = FormatStage.TryLoad,
                    Result = FormatResult.InvalidJson,
                    Json = QueryParameterOmissionJson(omitWhen: "\"WhenEmpty\""),
                    Expect = o => o.Error.Should().Be(DocumentLoadError.InvalidJson),
                }
            ),
        ];

    /// <summary>省略の印の 3 つの値のパラメータを 1 つずつ持つクエリの図（Orders の FindOrders）</summary>
    private static DiagramDocument QueryParameterOmissionDocument()
    {
        var orders = new Entity
        {
            TableName = "Orders",
            Columns =
            {
                new Column
                {
                    Name = "Id",
                    DataType = "int",
                    IsPrimaryKey = true,
                },
            },
        };
        var query = new QueryDefinition
        {
            EntityId = orders.Id,
            Name = "FindOrders",
            Condition = "Id = @id AND Id >= @minId AND Id <> @code",
            Parameters =
            {
                new QueryParameter { Name = "id", Type = "int" },
                new QueryParameter
                {
                    Name = "minId",
                    Type = "int",
                    OmitWhen = QueryParameterOmission.WhenNull,
                },
                new QueryParameter
                {
                    Name = "code",
                    Type = "int",
                    OmitWhen = QueryParameterOmission.WhenNullOrEmpty,
                },
            },
        };

        return SchemaOnly(new ErDiagram { Entities = { orders }, Queries = { query } });
    }

    /// <summary>パラメータ 1 つのクエリを持つ JSON（<paramref name="omitWhen"/> が null なら OmitWhen のキーを書かない）</summary>
    /// <param name="omitWhen">OmitWhen の値の JSON の綴り</param>
    private static string QueryParameterOmissionJson(string? omitWhen)
    {
        var member = omitWhen is null ? "" : $", \"OmitWhen\": {omitWhen}";

        return $$"""
            {
              "Version": 1,
              "Schema": {
                "Entities": [
                  {
                    "Id": "11111111-0000-0000-0000-000000000001",
                    "TableName": "Orders",
                    "Columns": [
                      { "Id": "11111111-0000-0000-0000-000000000002", "Name": "Id", "DataType": "int" }
                    ]
                  }
                ],
                "Queries": [
                  {
                    "EntityId": "11111111-0000-0000-0000-000000000001",
                    "Name": "FindOrders",
                    "Parameters": [ { "Name": "minId", "Type": "int"{{member}} } ]
                  }
                ]
              }
            }
            """;
    }

    /// <summary>
    /// 名前付きクエリのパラメータの null を許す印（<see cref="QueryParameter.AllowNull"/>）の往復と、印のキーの無い JSON の読み込み
    /// </summary>
    /// <remarks>
    /// <para><see cref="DiagramDocument.Version"/> は据え置き（1 のまま）。印は真のときだけ書き、キーの無い JSON は偽として読める。</para>
    /// </remarks>
    private static IEnumerable<ScenarioRow<FormatCase>> QueryParameterAllowNullRows() =>
        [
            Row(
                "roundtrip-query-parameter-allow-null-preserved-and-false-omitted",
                "Save → Load で null を許す印が往復し、ファイルには真の印だけが書かれる",
                new FormatCase
                {
                    Stage = FormatStage.RoundTrip,
                    Result = FormatResult.Loaded,
                    Document = () => QueryParameterAllowNullDocument(),
                    Expect = o =>
                    {
                        o.Loaded!.Schema.Queries.Should()
                            .ContainSingle()
                            .Which.Parameters.Select(p => p.AllowNull)
                            .Should()
                            .Equal(false, true);
                        o.FileText.Should().Contain("\"AllowNull\": true");
                        o.FileText.Should().NotContain("\"AllowNull\": false");
                        System
                            .Text.RegularExpressions.Regex.Count(o.FileText!, "\"AllowNull\"")
                            .Should()
                            .Be(1);
                    },
                }
            ),
            Row(
                "load-json-without-allow-null-yields-false",
                "AllowNull の無い JSON のパラメータは null を許さないとして読める",
                new FormatCase
                {
                    Stage = FormatStage.Load,
                    Result = FormatResult.Loaded,
                    Json = QueryParameterOmissionJson(omitWhen: null),
                    Expect = o =>
                        o.Loaded!.Schema.Queries.Should()
                            .ContainSingle()
                            .Which.Parameters.Should()
                            .ContainSingle()
                            .Which.AllowNull.Should()
                            .BeFalse(),
                }
            ),
        ];

    /// <summary>null を許さないパラメータと許すパラメータを 1 つずつ持つ生 SQL のクエリの図（Orders の FindOrders）</summary>
    private static DiagramDocument QueryParameterAllowNullDocument()
    {
        var orders = new Entity
        {
            TableName = "Orders",
            Columns =
            {
                new Column
                {
                    Name = "Id",
                    DataType = "int",
                    IsPrimaryKey = true,
                },
            },
        };
        var query = new QueryDefinition
        {
            EntityId = orders.Id,
            Name = "FindOrders",
            Implementation = QueryImplementationKind.Sql,
            Sql =
            {
                ["sqlite"] =
                    "SELECT * FROM Orders WHERE Id >= @minId AND (@maxId IS NULL OR Id <= @maxId)",
            },
            Parameters =
            {
                new QueryParameter { Name = "minId", Type = "int" },
                new QueryParameter
                {
                    Name = "maxId",
                    Type = "int",
                    AllowNull = true,
                },
            },
        };

        return SchemaOnly(new ErDiagram { Entities = { orders }, Queries = { query } });
    }

    /// <summary>
    /// 名前付きクエリの集約をまとめて読む印（<see cref="QueryDefinition.IncludeGraph"/>）の往復と、印のキーの無い JSON の読み込み
    /// </summary>
    /// <remarks>
    /// <para><see cref="DiagramDocument.Version"/> は据え置き（1 のまま）。印は真のときだけ書き、キーの無い JSON は偽として読める。</para>
    /// </remarks>
    private static IEnumerable<ScenarioRow<FormatCase>> QueryIncludeGraphRows() =>
        [
            Row(
                "roundtrip-query-include-graph-preserved-and-false-omitted",
                "Save → Load で集約をまとめて読む印が往復し、ファイルには真の印だけが書かれる",
                new FormatCase
                {
                    Stage = FormatStage.RoundTrip,
                    Result = FormatResult.Loaded,
                    Document = () => QueryIncludeGraphDocument(),
                    Expect = o =>
                    {
                        o.Loaded!.Schema.Queries.Select(q => q.IncludeGraph)
                            .Should()
                            .Equal(true, false);
                        o.FileText.Should().Contain("\"IncludeGraph\": true");
                        o.FileText.Should().NotContain("\"IncludeGraph\": false");
                        System
                            .Text.RegularExpressions.Regex.Count(o.FileText!, "\"IncludeGraph\"")
                            .Should()
                            .Be(1);
                    },
                }
            ),
            Row(
                "load-json-without-include-graph-yields-false",
                "IncludeGraph の無い JSON のクエリは集約を読まないとして読める",
                new FormatCase
                {
                    Stage = FormatStage.Load,
                    Result = FormatResult.Loaded,
                    Json = QueryParameterOmissionJson(omitWhen: null),
                    Expect = o =>
                        o.Loaded!.Schema.Queries.Should()
                            .ContainSingle()
                            .Which.IncludeGraph.Should()
                            .BeFalse(),
                }
            ),
        ];

    /// <summary>印のある一覧のクエリと印の無い一覧のクエリを 1 つずつ持つ図（Orders の ListWithGraph・ListPlain）</summary>
    private static DiagramDocument QueryIncludeGraphDocument()
    {
        var orders = new Entity
        {
            TableName = "Orders",
            Columns =
            {
                new Column
                {
                    Name = "Id",
                    DataType = "int",
                    IsPrimaryKey = true,
                },
            },
        };

        QueryDefinition List(string name, bool includeGraph) =>
            new()
            {
                EntityId = orders.Id,
                Name = name,
                Returns = QueryReturnShape.List,
                IncludeGraph = includeGraph,
            };

        return SchemaOnly(
            new ErDiagram
            {
                Entities = { orders },
                Queries = { List("ListWithGraph", true), List("ListPlain", false) },
            }
        );
    }

    /// <summary>
    /// 主キーの順序と一意制約の往復と、そのキーの無い JSON の読み込み
    /// </summary>
    /// <remarks>
    /// <see cref="DiagramDocument.Version"/> は据え置き（1 のまま）で、キーの無い JSON は
    /// プロパティ欠落＝空リスト（＝列宣言順）として読める。
    /// </remarks>
    private static IEnumerable<ScenarioRow<FormatCase>> KeyOrderAndUniqueRows() =>
        [
            Row(
                "roundtrip-primary-key-order-preserved",
                "Save → Load で主キーの順序が往復する",
                new FormatCase
                {
                    Stage = FormatStage.RoundTrip,
                    Result = FormatResult.Loaded,
                    Document = () =>
                    {
                        var a = new Column
                        {
                            Name = "a",
                            DataType = "int",
                            IsPrimaryKey = true,
                        };
                        var b = new Column
                        {
                            Name = "b",
                            DataType = "int",
                            IsPrimaryKey = true,
                        };
                        var entity = new Entity
                        {
                            TableName = "Pair",
                            Columns = { a, b },
                            // 列宣言順（a → b）とは逆の主キー順
                            PrimaryKeyColumnIds = [b.Id, a.Id],
                        };

                        return new DiagramDocument
                        {
                            Schema = new ErDiagram { Entities = { entity } },
                        };
                    },
                    Expect = o =>
                    {
                        var a = o.Written!.Schema.Entities[0].Columns[0];
                        var b = o.Written.Schema.Entities[0].Columns[1];

                        var loadedEntity = o.Loaded!.Schema.Entities.Should().ContainSingle().Which;
                        loadedEntity.PrimaryKeyColumnIds.Should().Equal(b.Id, a.Id);
                        loadedEntity
                            .GetPrimaryKeyColumnsInOrder()
                            .Select(c => c.Name)
                            .Should()
                            .Equal("b", "a");
                    },
                }
            ),
            Row(
                "load-json-without-primary-key-column-ids-yields-empty-list",
                "PrimaryKeyColumnIds の無い JSON は空リストとして読める",
                new FormatCase
                {
                    Stage = FormatStage.Load,
                    Result = FormatResult.Loaded,
                    Json = """
                    {
                      "Version": 1,
                      "Schema": {
                        "TargetDbms": "sqlserver",
                        "Entities": [
                          {
                            "Id": "11111111-1111-1111-1111-111111111111",
                            "TableName": "Pair",
                            "Columns": [
                              { "Id": "22222222-2222-2222-2222-222222222222", "Name": "a", "DataType": "int", "IsPrimaryKey": true },
                              { "Id": "33333333-3333-3333-3333-333333333333", "Name": "b", "DataType": "int", "IsPrimaryKey": true }
                            ]
                          }
                        ],
                        "Relationships": []
                      }
                    }
                    """,
                    Expect = o =>
                    {
                        var entity = o.Loaded!.Schema.Entities.Should().ContainSingle().Which;
                        entity.PrimaryKeyColumnIds.Should().NotBeNull();
                        entity.PrimaryKeyColumnIds.Should().BeEmpty();
                        // 順序指定が無いので列宣言順がそのまま実効順になる
                        entity
                            .GetPrimaryKeyColumnsInOrder()
                            .Select(c => c.Name)
                            .Should()
                            .Equal("a", "b");
                    },
                }
            ),
            Row(
                "load-explicit-null-primary-key-column-ids-normalized",
                "明示的な null の PrimaryKeyColumnIds は空リストへ修復される",
                new FormatCase
                {
                    Stage = FormatStage.Load,
                    Result = FormatResult.Loaded,
                    Json = """
                    {
                      "Version": 1,
                      "Schema": {
                        "TargetDbms": "sqlserver",
                        "Entities": [
                          {
                            "Id": "11111111-1111-1111-1111-111111111111",
                            "TableName": "A",
                            "Columns": [],
                            "PrimaryKeyColumnIds": null
                          }
                        ],
                        "Relationships": []
                      }
                    }
                    """,
                    Expect = o =>
                        o.Loaded!.Schema.Entities.Should()
                            .ContainSingle()
                            .Which.PrimaryKeyColumnIds.Should()
                            .BeEmpty(),
                }
            ),
            Row(
                "roundtrip-unique-constraints-preserved",
                "Save → Load で一意制約（名前・構成列・宣言順）が往復する",
                new FormatCase
                {
                    Stage = FormatStage.RoundTrip,
                    Result = FormatResult.Loaded,
                    Document = () =>
                    {
                        var code = new Column { Name = "Code", DataType = "nvarchar(20)" };
                        var region = new Column { Name = "Region", DataType = "nvarchar(10)" };
                        var entity = new Entity { TableName = "Shop", Columns = { code, region } };

                        var named = new UniqueConstraint
                        {
                            Name = "UQ_Shop_Code",
                            ColumnIds = [code.Id],
                        };
                        // 名前なし（SQLite 取込のように自動名しか無いケース）＋複合列
                        var unnamed = new UniqueConstraint
                        {
                            Name = null,
                            ColumnIds = [region.Id, code.Id],
                        };
                        entity.UniqueConstraints.Add(named);
                        entity.UniqueConstraints.Add(unnamed);

                        return new DiagramDocument
                        {
                            Schema = new ErDiagram { Entities = { entity } },
                        };
                    },
                    Expect = o =>
                    {
                        var writtenEntity = o.Written!.Schema.Entities[0];
                        var code = writtenEntity.Columns[0];
                        var region = writtenEntity.Columns[1];
                        var named = writtenEntity.UniqueConstraints[0];

                        var loadedEntity = o.Loaded!.Schema.Entities.Should().ContainSingle().Which;
                        loadedEntity.UniqueConstraints.Should().HaveCount(2);

                        var loadedNamed = loadedEntity.UniqueConstraints[0];
                        loadedNamed.Id.Should().Be(named.Id);
                        loadedNamed.Name.Should().Be("UQ_Shop_Code");
                        loadedNamed.ColumnIds.Should().Equal(code.Id);

                        var loadedUnnamed = loadedEntity.UniqueConstraints[1];
                        loadedUnnamed.Name.Should().BeNull();
                        // 宣言順（Region → Code）が維持される
                        loadedUnnamed.ColumnIds.Should().Equal(region.Id, code.Id);
                    },
                }
            ),
            Row(
                "load-json-without-unique-constraints-yields-empty-list",
                "UniqueConstraints の無い JSON は空リストとして読める",
                new FormatCase
                {
                    Stage = FormatStage.Load,
                    Result = FormatResult.Loaded,
                    Json = """
                    {
                      "Version": 1,
                      "Schema": {
                        "TargetDbms": "sqlserver",
                        "Entities": [
                          {
                            "Id": "11111111-1111-1111-1111-111111111111",
                            "TableName": "Shop",
                            "Columns": [
                              { "Id": "22222222-2222-2222-2222-222222222222", "Name": "Code", "DataType": "int" }
                            ]
                          }
                        ],
                        "Relationships": []
                      }
                    }
                    """,
                    Expect = o =>
                    {
                        var entity = o.Loaded!.Schema.Entities.Should().ContainSingle().Which;
                        entity.UniqueConstraints.Should().NotBeNull();
                        entity.UniqueConstraints.Should().BeEmpty();
                    },
                }
            ),
            Row(
                "load-explicit-nulls-unique-constraints-and-column-ids-normalized",
                "明示的な null の UniqueConstraints / ColumnIds は空リストへ修復される",
                new FormatCase
                {
                    Stage = FormatStage.Load,
                    Result = FormatResult.Loaded,
                    Json = """
                    {
                      "Version": 1,
                      "Schema": {
                        "TargetDbms": "sqlserver",
                        "Entities": [
                          {
                            "Id": "11111111-1111-1111-1111-111111111111",
                            "TableName": "A",
                            "Columns": [],
                            "UniqueConstraints": null
                          },
                          {
                            "Id": "33333333-3333-3333-3333-333333333333",
                            "TableName": "B",
                            "Columns": [],
                            "UniqueConstraints": [
                              { "Id": "44444444-4444-4444-4444-444444444444", "ColumnIds": null }
                            ]
                          }
                        ],
                        "Relationships": []
                      }
                    }
                    """,
                    Expect = o =>
                    {
                        o.Loaded!.Schema.Entities[0].UniqueConstraints.Should().BeEmpty();
                        o.Loaded.Schema.Entities[1]
                            .UniqueConstraints.Should()
                            .ContainSingle()
                            .Which.ColumnIds.Should()
                            .BeEmpty();
                    },
                }
            ),
        ];
}
