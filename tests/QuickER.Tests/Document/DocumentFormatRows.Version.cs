using System.Text.Json.Nodes;
using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Documents;
using QuickER.Model;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Document;

internal static partial class DocumentFormatRows
{
    /// <summary>将来版の判定（読み込んだ図の IsNewerFormat・上書き前の IsNewerFormatFile）</summary>
    private static IEnumerable<ScenarioRow<FormatCase>> VersionRows() =>
        [
            Row(
                "roundtrip-newer-version-sets-is-newer-format",
                "Load: CurrentVersion より新しいフォーマットは IsNewerFormat が true（新しい版を書いて読む）",
                new FormatCase
                {
                    Stage = FormatStage.RoundTrip,
                    Result = FormatResult.Loaded,
                    Document = () =>
                        new DiagramDocument { Version = DiagramDocument.CurrentVersion + 1 },
                    Expect = o => o.Loaded!.IsNewerFormat.Should().BeTrue(),
                }
            ),
            Row(
                "roundtrip-current-version-over-newer-file-clears-is-newer-format",
                "Load: CurrentVersion より新しいフォーマットは IsNewerFormat が true（新しい版のファイルへ現行版を上書きして読む）",
                new FormatCase
                {
                    Stage = FormatStage.RoundTrip,
                    Result = FormatResult.Loaded,
                    Prior = () =>
                        new DiagramDocument { Version = DiagramDocument.CurrentVersion + 1 },
                    Document = () => new DiagramDocument(),
                    Expect = o => o.Loaded!.IsNewerFormat.Should().BeFalse(),
                }
            ),
            VersionProbeRow(
                "versionprobe-missing-file-is-not-newer",
                "null＝ファイル無し",
                null,
                false
            ),
            VersionProbeRow("versionprobe-not-json-is-not-newer", "not json", "not json", false),
            VersionProbeRow(
                "versionprobe-no-version-key-is-not-newer",
                "Version キー無し",
                "{\"Schema\":{}}",
                false
            ),
            VersionProbeRow(
                "versionprobe-current-version-is-not-newer",
                "Version が 1",
                "{\"Version\":1}",
                false
            ),
            VersionProbeRow(
                "versionprobe-table-schema-version-is-not-newer",
                "Version が 2",
                "{\"Version\":2}",
                false
            ),
            VersionProbeRow(
                "versionprobe-future-number-is-newer",
                "Version が 3",
                "{\"Version\":3}",
                true
            ),
            VersionProbeRow(
                "versionprobe-future-string-is-newer",
                "Version が文字列の 2",
                "{\"Version\":\"2\"}",
                true
            ),
            VersionProbeRow(
                "versionprobe-future-float-is-newer",
                "Version が 2.0",
                "{\"Version\":2.0}",
                true
            ),
            VersionProbeRow(
                "versionprobe-null-version-is-newer",
                "Version が null",
                "{\"Version\":null}",
                true
            ),
            VersionProbeRow(
                "versionprobe-object-version-is-newer",
                "Version がオブジェクト",
                "{\"Version\":{}}",
                true
            ),
            VersionProbeRow(
                "versionprobe-array-version-is-newer",
                "Version が配列",
                "{\"Version\":[1]}",
                true
            ),
            // 書くバージョン × 図のスキーマの名前。キーは値があるときだけ書く
            WrittenVersionRow("none-from-1", "値の無い図", 1, null, 1),
            WrittenVersionRow("none-from-2", "値を空へ戻した図（読んだときは 2）", 2, null, 1),
            WrittenVersionRow("value-from-1", "値を入れた図（読んだときは 1）", 1, "sales", 2),
            WrittenVersionRow("value-from-2", "値のある図", 2, "sales", 2),
            WrittenVersionRow(
                "default-name",
                "既定のスキーマの名前を書いた図（空とは別の値）",
                1,
                "dbo",
                2
            ),
            WrittenVersionRow("none-from-3", "値の無い、この版より新しい図", 3, null, 3),
            WrittenVersionRow("value-from-3", "値のある、この版より新しい図", 3, "sales", 3),
            Row(
                "saveatomic-written-version-with-unsupported-dbms",
                "図のスキーマの名前は、名前を持たない DBMS へ切り替えた図でも残り、2 で書く",
                new FormatCase
                {
                    Stage = FormatStage.SaveAtomic,
                    Result = FormatResult.Written,
                    Document = () => SchemaDocument(1, "sales", DialectNames.MySql),
                    Expect = o => AssertWritten(o.FileText!, 2, "sales"),
                }
            ),
            Row(
                "savenew-written-version-with-table-schema",
                "SaveNew も、図のスキーマの名前を持つ図を 2 で書く",
                new FormatCase
                {
                    Stage = FormatStage.SaveNew,
                    Result = FormatResult.Written,
                    Document = () => SchemaDocument(1, "sales"),
                    Expect = o => AssertWritten(o.FileText!, 2, "sales"),
                }
            ),
            // 手で書いた JSON。値はそろえて読み、知らない版の値は 2 でなくても読む
            .. new (string Id, string Json, string? Stored)[]
            {
                ("absent", "", null),
                ("null", ", \"TableSchema\": null", null),
                ("empty", ", \"TableSchema\": \"\"", null),
                ("blank", ", \"TableSchema\": \"  \"", null),
                ("padded", ", \"TableSchema\": \" sales \"", "sales"),
                ("value", ", \"TableSchema\": \"sales\"", "sales"),
            }.Select(item =>
                Row(
                    $"load-table-schema-{item.Id}-in-version-1",
                    $"版 1 の JSON の図のスキーマの名前（{item.Id}）は、そろえて読み、書き戻すと版が値に合う",
                    new FormatCase
                    {
                        Stage = FormatStage.Load,
                        Result = FormatResult.Loaded,
                        Json =
                            "{\"Version\":1,\"Schema\":{\"Entities\":[],\"Relationships\":[]"
                            + item.Json
                            + "}}",
                        Expect = o =>
                        {
                            o.Loaded!.Schema.TableSchema.Should().Be(item.Stored);
                            AssertWritten(
                                JsonStorageService.ToJson(o.Loaded!),
                                item.Stored is null ? 1 : 2,
                                item.Stored
                            );
                        },
                    }
                )
            ),
        ];

    /// <summary>書くバージョンの 1 行（保存は渡された文書のバージョンを変えない）</summary>
    private static ScenarioRow<FormatCase> WrittenVersionRow(
        string id,
        string shape,
        int version,
        string? tableSchema,
        int expected
    ) =>
        Row(
            $"saveatomic-written-version-{id}",
            $"SaveAtomic: 書くバージョンは図のスキーマの名前で決まり、新しい版の番号は下げない（{shape}）",
            new FormatCase
            {
                Stage = FormatStage.SaveAtomic,
                Result = FormatResult.Written,
                Document = () => SchemaDocument(version, tableSchema),
                Expect = o =>
                {
                    AssertWritten(o.FileText!, expected, tableSchema);
                    o.Written!.Version.Should().Be(version, "保存は渡された文書を変えない");
                },
            }
        );

    /// <summary>図のスキーマの名前だけを持つ文書</summary>
    private static DiagramDocument SchemaDocument(
        int version,
        string? tableSchema,
        string dbms = DialectNames.SqlServer
    ) =>
        new()
        {
            Version = version,
            Schema = new ErDiagram { TargetDbms = dbms, TableSchema = tableSchema },
        };

    /// <summary>書いた JSON のバージョンと、図のスキーマの名前（無ければキーごと無い）を確かめる</summary>
    private static void AssertWritten(string json, int version, string? tableSchema)
    {
        var root = JsonNode.Parse(json)!.AsObject();
        root["Version"]!.GetValue<int>().Should().Be(version);
        var schema = root["Schema"]!.AsObject();
        schema.ContainsKey("TableSchema").Should().Be(tableSchema is not null);
        schema["TableSchema"]?.GetValue<string>().Should().Be(tableSchema);
    }

    /// <summary>版の判定の 1 行（content が null ならファイルを置かない）</summary>
    private static ScenarioRow<FormatCase> VersionProbeRow(
        string id,
        string shape,
        string? content,
        bool expected
    ) =>
        Row(
            id,
            $"IsNewerFormatFile: 将来版と解釈できない版だけを上書き注意の対象にする（{shape}）",
            new FormatCase
            {
                Stage = FormatStage.VersionProbe,
                Result = expected ? FormatResult.Newer : FormatResult.NotNewer,
                Json = content,
                Expect = o => o.IsNewer.Should().Be(expected),
            }
        );
}
