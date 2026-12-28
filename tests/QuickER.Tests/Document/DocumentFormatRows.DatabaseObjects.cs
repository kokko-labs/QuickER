using AwesomeAssertions;
using QuickER.Documents;
using QuickER.Model;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Document;

internal static partial class DocumentFormatRows
{
    /// <summary>データベースにだけある物の一覧（図に在るテーブルの分だけを書く・無ければキーを書かない・欠けても断らない）</summary>
    private static IEnumerable<ScenarioRow<FormatCase>> DatabaseObjectRows() =>
        [
            Row(
                "roundtrip-database-objects-every-kind-and-flag-restored",
                "全部の種類と印を持つ一覧が、日時・DBMS・並びまで往復する",
                new FormatCase
                {
                    Stage = FormatStage.RoundTrip,
                    Result = FormatResult.Loaded,
                    Document = () => ObjectDocument(ObjectsOf(EveryObject)),
                    Expect = o =>
                        DatabaseObjectSamples
                            .Difference(ObjectsOf(EveryObject), o.Loaded!.DatabaseObjects)
                            .Should()
                            .BeNull(),
                }
            ),
            Row(
                "saveatomic-database-objects-written-form",
                "一覧は図の後ろに、付いた印と空でない列だけを書く（一覧のほかの文字は、一覧の無い図と同じ）",
                new FormatCase
                {
                    Stage = FormatStage.SaveAtomic,
                    Result = FormatResult.Written,
                    Document = () =>
                        ObjectDocument(
                            ObjectsOf([
                                new()
                                {
                                    Kind = DatabaseObjectKind.Index,
                                    Name = "ux_code",
                                    Columns = ["Code"],
                                    IsUnique = true,
                                },
                                new() { Kind = DatabaseObjectKind.Trigger, Name = "tr_audit" },
                            ])
                        ),
                    Expect = o => Lf(o.FileText!).Should().Be(PlainObjectHead + Lf(WrittenObjects)),
                }
            ),
            .. new (
                string Id,
                string Description,
                Func<Dictionary<Guid, TableDatabaseObjects>?> Objects
            )[]
            {
                ("absent", "一覧を持たない", () => null),
                ("empty", "空の一覧を持つ", () => []),
                ("table-without-objects", "物の無いテーブルだけを持つ", () => ObjectsOf([])),
                (
                    "table-not-in-diagram",
                    "図に無いテーブルの分だけを持つ",
                    () => new() { [IdOf(9)] = DatabaseObjectSamples.Of(IdOf(9)) }
                ),
            }.Select(item =>
                Row(
                    $"saveatomic-database-objects-{item.Id}-writes-no-key",
                    $"{item.Description}図は、キーを書かない（ファイルのバイトは一覧の無い図と同じ）",
                    new FormatCase
                    {
                        Stage = FormatStage.SaveAtomic,
                        Result = FormatResult.Written,
                        Document = () => ObjectDocument(item.Objects()),
                        Expect = o =>
                        {
                            Lf(o.FileText!).Should().Be(Lf(PlainObjectJson));
                            DatabaseObjectSamples
                                .Difference(item.Objects(), o.Written!.DatabaseObjects)
                                .Should()
                                .BeNull("保存は渡された文書を変えない");
                        },
                    }
                )
            ),
            Row(
                "roundtrip-database-objects-of-removed-table-not-written",
                "図に無いテーブルの分は書かず、図に在るテーブルの分は残す",
                new FormatCase
                {
                    Stage = FormatStage.RoundTrip,
                    Result = FormatResult.Loaded,
                    Document = () =>
                    {
                        var objects = ObjectsOf(EveryObject);
                        objects[IdOf(9)] = DatabaseObjectSamples.Of(IdOf(9));
                        return ObjectDocument(objects);
                    },
                    Expect = o => o.Loaded!.DatabaseObjects!.Keys.Should().Equal(IdOf(1)),
                }
            ),
            Row(
                "load-json-without-database-objects-yields-null",
                "一覧の無い JSON は、DB から取り込んでいない図として読む",
                new FormatCase
                {
                    Stage = FormatStage.Load,
                    Result = FormatResult.Loaded,
                    Json = PlainObjectJson,
                    Expect = o => o.Loaded!.DatabaseObjects.Should().BeNull(),
                }
            ),
            .. new (string Id, string Description, string Json, string[] Expected)[]
            {
                ("null", "明示の null", "null", []),
                ("null-table", "null のテーブル", $$"""{ "{{IdOf(1)}}": null }""", []),
                ("null-dbms", "null の DBMS", TableJson("""{ "Kind": "Trigger" }""", "null"), []),
                (
                    "missing-read-at",
                    "日時の欠けたテーブル",
                    $$"""{ "{{IdOf(1)}}": { "Dbms": "mysql", "Objects": [ { "Kind": "Trigger", "Name": "t" } ] } }""",
                    []
                ),
                (
                    "default-read-at",
                    "日時が既定の値（西暦 1 年）のテーブル",
                    $$"""{ "{{IdOf(1)}}": { "ReadAt": "0001-01-01T00:00:00+00:00", "Dbms": "mysql", "Objects": [ { "Kind": "Trigger", "Name": "t" } ] } }""",
                    []
                ),
                (
                    "missing-dbms",
                    "DBMS の欠けたテーブル",
                    $$"""{ "{{IdOf(1)}}": { "ReadAt": "2026-01-02T03:04:05Z", "Objects": [ { "Kind": "Trigger", "Name": "t" } ] } }""",
                    []
                ),
                (
                    "missing-objects",
                    "物の一覧の欠けたテーブル",
                    $$"""{ "{{IdOf(1)}}": { "ReadAt": "2026-01-02T03:04:05Z", "Dbms": "mysql" } }""",
                    []
                ),
                (
                    "missing-kind",
                    "種類の欠けた物",
                    TableJson("""{ "Name": "x" }, { "Kind": "Trigger", "Name": "t" }"""),
                    ["Trigger t []"]
                ),
                (
                    "null-objects",
                    "null の一覧",
                    $$"""{ "{{IdOf(1)}}": { "ReadAt": "2026-01-02T03:04:05Z", "Dbms": "mysql", "Objects": null } }""",
                    []
                ),
                (
                    "null-object",
                    "一覧の中の null",
                    TableJson("""null, { "Kind": "Trigger", "Name": "t" }"""),
                    ["Trigger t []"]
                ),
                (
                    "null-columns",
                    "null の列の一覧",
                    TableJson("""{ "Kind": "Trigger", "Name": "t", "Columns": null }"""),
                    ["Trigger t []"]
                ),
                (
                    "null-column",
                    "列の一覧の中の null",
                    TableJson("""{ "Kind": "Index", "Name": "i", "Columns": [ null, "A" ] }"""),
                    ["Index i [A]"]
                ),
                (
                    "default-without-columns",
                    "列の無い既定値",
                    TableJson(
                        """{ "Kind": "ColumnDefault" }, { "Kind": "Trigger", "Name": "t" }"""
                    ),
                    ["Trigger t []"]
                ),
                (
                    "unknown-kind-beside-known",
                    "知らない種類と知っている種類の並び",
                    TableJson(
                        """{ "Kind": "FullTextIndex", "Name": "f" }, { "Kind": "Trigger", "Name": "t" }"""
                    ),
                    ["Trigger t []"]
                ),
                (
                    "unknown-key",
                    "知らないキー",
                    TableJson("""{ "Kind": "Trigger", "Name": "t", "Timing": "after" }"""),
                    ["Trigger t []"]
                ),
                (
                    "table-not-in-diagram",
                    "図に無いテーブルの分",
                    TableJson("""{ "Kind": "Trigger", "Name": "t" }""", id: IdOf(9)),
                    ["Trigger t []"]
                ),
            }.Select(item =>
                Row(
                    $"tryload-database-objects-{item.Id}-loads",
                    $"一覧の{item.Description}は、図を断らずに読む",
                    new FormatCase
                    {
                        Stage = FormatStage.TryLoad,
                        Result = FormatResult.Loaded,
                        Json = $$"""{{PlainObjectHead}}, "DatabaseObjects": {{item.Json}} }""",
                        Expect = o =>
                        {
                            o.Loaded!.Schema.Entities.Should().ContainSingle();
                            (o.Loaded.DatabaseObjects ?? [])
                                .SelectMany(table => table.Value.Objects)
                                .Select(found =>
                                    $"{found.Kind} {found.Name} [{string.Join(",", found.Columns)}]"
                                )
                                .Should()
                                .Equal(item.Expected);
                        },
                    }
                )
            ),
            .. new (string Id, string Description, string Json)[]
            {
                ("null-read-at", "null の日時", ReadAtJson("null")),
                ("text-read-at", "日時として読めない文字列の日時", ReadAtJson("\"yesterday\"")),
                ("number-read-at", "数の日時", ReadAtJson("0")),
                ("number-dbms", "数の DBMS", TableJson("""{ "Kind": "Trigger" }""", "0")),
                (
                    "text-objects",
                    "文字列の一覧",
                    $$"""{ "{{IdOf(1)}}": { "ReadAt": "2026-01-02T03:04:05Z", "Dbms": "mysql", "Objects": "" } }"""
                ),
                ("null-kind", "null の種類", TableJson("""{ "Kind": null, "Name": "t" }""")),
                ("number-kind", "数の種類", TableJson("""{ "Kind": 0, "Name": "t" }""")),
            }.Select(item =>
                Row(
                    $"tryload-database-objects-{item.Id}-rejected",
                    $"一覧の{item.Description}は、型の合わない JSON として図ごと断る",
                    new FormatCase
                    {
                        Stage = FormatStage.TryLoad,
                        Result = FormatResult.InvalidJson,
                        Json = $$"""{{PlainObjectHead}}, "DatabaseObjects": {{item.Json}} }""",
                        Expect = o => o.Error.Should().Be(DocumentLoadError.InvalidJson),
                    }
                )
            ),
        ];

    /// <summary>全部の種類と、全部の印が 1 度は付く物の並び</summary>
    private static DatabaseObject[] EveryObject =>
        [
            new()
            {
                Kind = DatabaseObjectKind.Index,
                Name = "ux_code",
                Columns = ["Code", "Tenant"],
                IsUnique = true,
                IsPartial = true,
            },
            new()
            {
                Kind = DatabaseObjectKind.Index,
                Name = "ix_lower",
                HasExpression = true,
                IsDisabled = true,
            },
            new() { Kind = DatabaseObjectKind.Trigger, Name = "tr_監査" },
            new()
            {
                Kind = DatabaseObjectKind.CheckConstraint,
                Name = "ck_code",
                Columns = ["Code"],
            },
            new() { Kind = DatabaseObjectKind.ColumnDefault, Columns = ["Code"] },
            new()
            {
                Kind = DatabaseObjectKind.InboundForeignKey,
                Name = "fk_lines",
                OtherTable = "other.lines",
            },
            new() { Kind = DatabaseObjectKind.DisabledConstraint, Name = "fk_off" },
        ];

    /// <summary>表 1 つ（<see cref="IdOf"/>(1)）の一覧</summary>
    private static Dictionary<Guid, TableDatabaseObjects> ObjectsOf(
        IReadOnlyList<DatabaseObject> objects
    ) =>
        new()
        {
            [IdOf(1)] = new()
            {
                ReadAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
                Dbms = "mysql",
                Objects = objects,
            },
        };

    /// <summary>表 1 つと一覧を持つ図（<see cref="PlainObjectJson"/> と同じ図）</summary>
    private static DiagramDocument ObjectDocument(
        Dictionary<Guid, TableDatabaseObjects>? databaseObjects
    )
    {
        var document = SchemaOnly(
            new ErDiagram { Entities = { IdEntity(IdOf(1), "Orders", IdOf(2), "Code") } }
        );
        document.DatabaseObjects = databaseObjects;
        return document;
    }

    /// <summary>表 1 つの一覧の JSON（<paramref name="objects"/> は配列の中身）</summary>
    private static string TableJson(string objects, string dbms = "\"mysql\"", Guid? id = null) =>
        $$"""{ "{{id ?? IdOf(1)}}": { "ReadAt": "2026-01-02T03:04:05Z", "Dbms": {{dbms}}, "Objects": [ {{objects}} ] } }""";

    /// <summary>日時の値だけを差し替えた一覧の JSON</summary>
    private static string ReadAtJson(string readAt) =>
        $$"""{ "{{IdOf(1)}}": { "ReadAt": {{readAt}}, "Dbms": "mysql", "Objects": [ { "Kind": "Trigger", "Name": "t" } ] } }""";

    /// <summary>改行を LF へそろえる（ファイルの改行は環境の改行）</summary>
    private static string Lf(string text) => text.ReplaceLineEndings("\n");

    /// <summary>一覧の無い図のファイルの全文</summary>
    private const string PlainObjectJson = """
        {
          "Version": 1,
          "Schema": {
            "TargetDbms": "sqlserver",
            "Entities": [
              {
                "Id": "44444444-0000-0000-0000-000000000001",
                "TableName": "Orders",
                "Memo": "",
                "Description": "",
                "Columns": [
                  {
                    "Id": "44444444-0000-0000-0000-000000000002",
                    "Name": "Code",
                    "DataType": "int",
                    "IsPrimaryKey": false,
                    "IsForeignKey": false,
                    "IsNullable": true,
                    "Description": "",
                    "IsComputed": false,
                    "IsIdentity": false
                  }
                ],
                "UniqueConstraints": [],
                "PrimaryKeyColumnIds": []
              }
            ],
            "Relationships": [],
            "Queries": []
          }
        }
        """;

    /// <summary><see cref="PlainObjectJson"/> の、最後の改行と <c>}</c> より前</summary>
    private static string PlainObjectHead => Lf(PlainObjectJson)[..^2];

    /// <summary>一覧を持つ図のファイルの、<see cref="PlainObjectHead"/> より後ろの全文</summary>
    private const string WrittenObjects = """
        ,
          "DatabaseObjects": {
            "44444444-0000-0000-0000-000000000001": {
              "ReadAt": "2026-01-02T03:04:05+00:00",
              "Dbms": "mysql",
              "Objects": [
                {
                  "Kind": "Index",
                  "Name": "ux_code",
                  "Columns": [
                    "Code"
                  ],
                  "IsUnique": true
                },
                {
                  "Kind": "Trigger",
                  "Name": "tr_audit"
                }
              ]
            }
          }
        }
        """;
}
