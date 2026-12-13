using System.IO;
using QuickER.Model;

namespace QuickER.Tests.Cli;

/// <summary>DDL をファイルへ書く入口（<see cref="DdlEntranceRows"/> の入口の軸）</summary>
public enum DdlEntrance
{
    /// <summary>共有の書き方 <c>DdlScriptFile.Write</c> を直接呼ぶ（比べる相手）</summary>
    Direct,

    /// <summary>GUI の書き出し（<c>DiagramExportService.Export</c>・保存ダイアログで .sql を選ぶ）</summary>
    Gui,

    /// <summary>CLI の <c>quicker ddl</c>（プロセスの中で <c>CliApp.InvokeAsync</c>）</summary>
    Cli,

    /// <summary>MCP の <c>generate_ddl</c></summary>
    Mcp,
}

/// <summary>既にある出力先のファイルの形（CLI の上書きの判定の水準）</summary>
public enum DdlExistingFile
{
    /// <summary>ファイルが無い</summary>
    None,

    /// <summary>QuickER の DDL（BOM 付き・1 行目が目印）</summary>
    GeneratedWithBom,

    /// <summary>QuickER の DDL（BOM なし・1 行目が目印）</summary>
    GeneratedWithoutBom,

    /// <summary>1 行目が目印で、行末に空白がある</summary>
    GeneratedHeaderWithTrailingSpaces,

    /// <summary>1 行目が目印で、2 行目以降を手で直した</summary>
    GeneratedThenHandEdited,

    /// <summary>手で書いた SQL（1 行目が目印でない）</summary>
    HandWritten,

    /// <summary>空のファイル</summary>
    Empty,

    /// <summary>目印が 2 行目にある（1 行目は空行）</summary>
    HeaderOnSecondLine,

    /// <summary>1 行目が目印を大文字小文字だけ違えて書いたもの</summary>
    HeaderInOtherCase,

    /// <summary>1 行目が目印で始まり、後ろに文字が続く</summary>
    HeaderWithTrailingText,
}

/// <summary>出力先の方針の行の終わり方（CLI は終了コードと標準エラーの文・MCP は成否と結果の文）</summary>
public enum DdlOutputOutcome
{
    /// <summary>書いた（CLI は終了コード 0・MCP は成功・出力は直接の入口と同じバイト）</summary>
    Written,

    /// <summary>拡張子が .sql でない（CLI は終了コード 1）</summary>
    NotSql,

    /// <summary>出力先の親フォルダが無い（MCP だけ。CLI は作る）</summary>
    ParentMissing,

    /// <summary>QuickER の DDL でない既存のファイルの上書きを断った（CLI だけ・終了コード 2。MCP は上書きする）</summary>
    ExistsRefused,

    /// <summary>図のファイルが無い（CLI は終了コード 1）</summary>
    SchemaMissing,

    /// <summary>生成器が図を断った（CLI は終了コード 1）</summary>
    GenerationFailed,

    /// <summary>明示した方言が未対応（CLI は終了コード 1）</summary>
    UnknownProvider,

    /// <summary>図の対象 DBMS が未対応で方言の指定が無い（CLI は終了コード 1）</summary>
    DiagramDbmsUnsupported,
}

/// <summary>4 つの入口の共通の行（同じ図から同じバイトを書く・断る図ではどの入口も何も書かない）</summary>
/// <param name="Id">行の名前</param>
/// <param name="Description">行の説明</param>
/// <param name="Dialect">図の対象 DBMS</param>
/// <param name="Build">図を組む関数（引数は対象 DBMS）</param>
/// <param name="Entrances">流す入口（直接の入口は比べる相手として必ず流す）</param>
/// <param name="ExplicitProvider">CLI・MCP へ明示する方言（null は指定しない）</param>
/// <param name="NewerFormat">図のファイルをこの版より新しい形式で保存する（CLI・MCP が読む）</param>
/// <param name="Refused">生成器が図を断る（どの入口も失敗を報告し、既存の出力先を変えない）</param>
/// <param name="ExpectWarning">CLI・MCP が警告を出す</param>
public sealed record DdlEntranceRow(
    string Id,
    string Description,
    string Dialect,
    Func<string, ErDiagram> Build,
    IReadOnlyList<DdlEntrance> Entrances,
    string? ExplicitProvider = null,
    bool NewerFormat = false,
    bool Refused = false,
    bool ExpectWarning = false
)
{
    /// <inheritdoc/>
    public override string ToString() => Id;
}

/// <summary>出力先の方針の行（CLI の <c>quicker ddl</c> と MCP の <c>generate_ddl</c> の出力先の柵・上書きの判定・終わり方）</summary>
/// <param name="Id">行の名前（入口の前置き <c>cli-</c>・<c>mcp-</c> で始まる）</param>
/// <param name="Description">行の説明</param>
/// <param name="Entrance">流す入口（CLI か MCP）</param>
/// <param name="OutPath">出力先（一時フォルダからの相対パス）</param>
/// <param name="Existing">既にある出力先のファイルの形</param>
/// <param name="Outcome">終わり方</param>
/// <param name="Build">図を組む関数（null は図のファイルを置かない）</param>
/// <param name="Force"><c>--force</c> を付ける（CLI だけ）</param>
/// <param name="ExplicitProvider">明示する方言（CLI の <c>--provider</c>・MCP の <c>provider</c>。null は指定しない）</param>
public sealed record DdlOutputPolicyRow(
    string Id,
    string Description,
    DdlEntrance Entrance,
    string OutPath,
    DdlExistingFile Existing,
    DdlOutputOutcome Outcome,
    Func<ErDiagram>? Build,
    bool Force = false,
    string? ExplicitProvider = null
)
{
    /// <inheritdoc/>
    public override string ToString() => Id;
}

/// <summary>DDL の入口の表の行</summary>
/// <remarks>
/// <para>
/// 共通の行は、GUI の書き出し・CLI の <c>quicker ddl</c>・MCP の <c>generate_ddl</c> が、共有の書き方 <c>DdlScriptFile.Write</c>
/// と同じバイト（BOM 付き UTF-8・1 行目が目印・生成の日時なし）を書くことと、生成器が断る図ではどの入口も出力先を変えないことを、
/// 5 方言で見る。GUI は図のファイルを読まず方言を図の対象 DBMS から取るので、方言の違い・新しい形式の行には入れない。
/// </para>
/// <para>
/// 出力先の方針の行は、CLI と MCP の方針を同じ水準の隣の行に並べて見る。拡張子は両方とも .sql だけ。
/// 親フォルダは CLI が作り、MCP は掘らずに断る。既にあるファイルは、CLI が 1 行目が目印のときだけ上書きし（<c>--force</c> で
/// 上書き・断れば終了コード 2）、MCP はどの形も上書きする。図が無い・生成器が断る・未対応の方言では、どちらも何も書かない。
/// </para>
/// </remarks>
public static class DdlEntranceRows
{
    /// <summary>5 方言</summary>
    private static readonly string[] Dialects =
    [
        "sqlserver",
        "postgresql",
        "mysql",
        "oracle",
        "sqlite",
    ];

    private static readonly DdlEntrance[] All =
    [
        DdlEntrance.Direct,
        DdlEntrance.Gui,
        DdlEntrance.Cli,
        DdlEntrance.Mcp,
    ];

    /// <summary>出力先の方針の行を流す入口</summary>
    private static readonly DdlEntrance[] PolicyEntrances = [DdlEntrance.Cli, DdlEntrance.Mcp];

    private static readonly DdlEntrance[] FileReaders =
    [
        DdlEntrance.Direct,
        DdlEntrance.Cli,
        DdlEntrance.Mcp,
    ];

    /// <summary>共通の行</summary>
    public static IEnumerable<DdlEntranceRow> Common()
    {
        foreach (var dialect in Dialects)
        {
            yield return new(
                $"same-bytes-{dialect}",
                "4 つの入口が同じ図から同じバイトを書く",
                dialect,
                TwoTables,
                All
            );

            yield return new(
                $"refused-diagram-keeps-output-{dialect}",
                "生成器が断る図（列の無い表）では、どの入口も失敗を報告し、既にある出力先を変えない",
                dialect,
                WithTableWithoutColumns,
                All,
                Refused: true
            );
        }

        yield return new(
            "provider-differs-from-diagram",
            "明示した方言が図の対象 DBMS と違うと、CLI・MCP は警告して明示した方言の DDL を書く",
            "sqlite",
            TwoTables,
            FileReaders,
            ExplicitProvider: "postgresql",
            ExpectWarning: true
        );

        yield return new(
            "newer-format-diagram",
            "新しい形式の図は、CLI・MCP が警告して DDL を書く",
            "sqlserver",
            TwoTables,
            FileReaders,
            NewerFormat: true,
            ExpectWarning: true
        );
    }

    /// <summary>出力先の方針の行（CLI と MCP を同じ水準で隣に並べる）</summary>
    public static IEnumerable<DdlOutputPolicyRow> OutputPolicy()
    {
        Func<ErDiagram> diagram = () => TwoTables("sqlite");

        // 親フォルダ：CLI は作って書き、MCP は掘らずに断る
        yield return new(
            "cli-out-missing-parent-folder-is-created",
            "CLI は出力先の親フォルダが無ければ作って書く",
            DdlEntrance.Cli,
            Path.Combine("sub", "deeper", "schema.sql"),
            DdlExistingFile.None,
            DdlOutputOutcome.Written,
            diagram
        );
        yield return new(
            "mcp-out-missing-parent-folder-is-refused",
            "MCP は出力先の親フォルダが無ければ掘らずに断る",
            DdlEntrance.Mcp,
            Path.Combine("sub", "deeper", "schema.sql"),
            DdlExistingFile.None,
            DdlOutputOutcome.ParentMissing,
            diagram
        );

        // 拡張子：どちらの入口も .sql だけ（大文字小文字は区別しない）
        foreach (var entrance in PolicyEntrances)
        {
            var prefix = Prefix(entrance);

            yield return new(
                $"{prefix}-out-uppercase-extension-is-accepted",
                "拡張子は大文字小文字を区別しない",
                entrance,
                "schema.SQL",
                DdlExistingFile.None,
                DdlOutputOutcome.Written,
                diagram
            );
            yield return new(
                $"{prefix}-out-other-extension-is-refused",
                ".sql でない拡張子は断る",
                entrance,
                "schema.txt",
                DdlExistingFile.None,
                DdlOutputOutcome.NotSql,
                diagram
            );
            yield return new(
                $"{prefix}-out-without-extension-is-refused",
                "拡張子の無い出力先は断る",
                entrance,
                "schema",
                DdlExistingFile.None,
                DdlOutputOutcome.NotSql,
                diagram
            );
            yield return new(
                $"{prefix}-out-script-extension-over-hand-written-is-refused",
                "拡張子が違えば（スクリプトの拡張子も）、既にあるファイルに触れずに断る",
                entrance,
                "payload.ps1",
                DdlExistingFile.HandWritten,
                DdlOutputOutcome.NotSql,
                diagram
            );
        }

        // 既にあるファイルの形の水準：CLI が上書きするのは 1 行目が目印のときだけ、MCP はどの形も上書きする
        foreach (
            var (existing, cliOutcome) in new (DdlExistingFile, DdlOutputOutcome)[]
            {
                (DdlExistingFile.GeneratedWithBom, DdlOutputOutcome.Written),
                (DdlExistingFile.GeneratedWithoutBom, DdlOutputOutcome.Written),
                (DdlExistingFile.GeneratedHeaderWithTrailingSpaces, DdlOutputOutcome.Written),
                (DdlExistingFile.GeneratedThenHandEdited, DdlOutputOutcome.Written),
                (DdlExistingFile.HandWritten, DdlOutputOutcome.ExistsRefused),
                (DdlExistingFile.Empty, DdlOutputOutcome.ExistsRefused),
                (DdlExistingFile.HeaderOnSecondLine, DdlOutputOutcome.ExistsRefused),
                (DdlExistingFile.HeaderInOtherCase, DdlOutputOutcome.ExistsRefused),
                (DdlExistingFile.HeaderWithTrailingText, DdlOutputOutcome.ExistsRefused),
            }
        )
        {
            yield return new(
                $"cli-existing-{Kebab(existing)}",
                cliOutcome == DdlOutputOutcome.Written
                    ? "CLI は 1 行目が目印のファイルを上書きする"
                    : "CLI は 1 行目が目印でないファイルを --force なしでは上書きしない（終了コード 2）",
                DdlEntrance.Cli,
                "schema.sql",
                existing,
                cliOutcome,
                diagram
            );

            if (cliOutcome == DdlOutputOutcome.ExistsRefused)
            {
                yield return new(
                    $"cli-existing-{Kebab(existing)}-with-force",
                    "CLI は --force なら 1 行目が目印でないファイルも上書きする",
                    DdlEntrance.Cli,
                    "schema.sql",
                    existing,
                    DdlOutputOutcome.Written,
                    diagram,
                    Force: true
                );
            }

            yield return new(
                $"mcp-existing-{Kebab(existing)}",
                "MCP は 1 行目を見ずに上書きする",
                DdlEntrance.Mcp,
                "schema.sql",
                existing,
                DdlOutputOutcome.Written,
                diagram
            );
        }

        // 図と方言の誤り：どちらの入口も何も書かない
        foreach (var entrance in PolicyEntrances)
        {
            var prefix = Prefix(entrance);

            yield return new(
                $"{prefix}-schema-missing",
                "図のファイルが無ければ何も書かない",
                entrance,
                "schema.sql",
                DdlExistingFile.None,
                DdlOutputOutcome.SchemaMissing,
                null
            );
            yield return new(
                $"{prefix}-refused-diagram-keeps-generated-output",
                "生成器が図を断れば、上書きしてよい QuickER の DDL も元のまま残す",
                entrance,
                "schema.sql",
                DdlExistingFile.GeneratedWithBom,
                DdlOutputOutcome.GenerationFailed,
                () => WithTableWithoutColumns("sqlite")
            );
            yield return new(
                $"{prefix}-unknown-provider",
                "未対応の方言を明示すれば何も書かない",
                entrance,
                "schema.sql",
                DdlExistingFile.None,
                DdlOutputOutcome.UnknownProvider,
                diagram,
                ExplicitProvider: "db2"
            );
            yield return new(
                $"{prefix}-unsupported-diagram-dbms",
                "図の対象 DBMS が未対応で方言の指定が無ければ何も書かない",
                entrance,
                "schema.sql",
                DdlExistingFile.None,
                DdlOutputOutcome.DiagramDbmsUnsupported,
                () => TwoTables("db2")
            );
        }

        yield return new(
            "cli-refused-diagram-with-force-keeps-hand-written-output",
            "CLI は --force でも、生成器が図を断れば既にあるファイルを元のまま残す（終了コード 1）",
            DdlEntrance.Cli,
            "schema.sql",
            DdlExistingFile.HandWritten,
            DdlOutputOutcome.GenerationFailed,
            () => WithTableWithoutColumns("sqlite"),
            Force: true
        );
    }

    /// <summary>表 2 つ（主キー・NULL を許す列・NOT NULL の列）の図</summary>
    public static ErDiagram TwoTables(string dialect) =>
        new()
        {
            TargetDbms = dialect,
            Entities =
            [
                Table("customers", Column("id", "int", key: true), Column("name", "varchar(50)")),
                Table(
                    "orders",
                    Column("id", "int", key: true),
                    Column("customer_id", "int"),
                    Column("memo", "varchar(200)", nullable: true)
                ),
            ],
        };

    /// <summary>列の無い表を持つ図（5 方言の生成器が名指しして断る）</summary>
    public static ErDiagram WithTableWithoutColumns(string dialect)
    {
        var diagram = TwoTables(dialect);
        diagram.Entities.Add(Table("empty"));

        return diagram;
    }

    private static Entity Table(string name, params Column[] columns) =>
        new()
        {
            Id = Guid.NewGuid(),
            TableName = name,
            Columns = [.. columns],
        };

    private static Column Column(
        string name,
        string type,
        bool key = false,
        bool nullable = false
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            Name = name,
            DataType = type,
            IsPrimaryKey = key,
            IsNullable = nullable,
        };

    /// <summary>行の名前の入口の前置き</summary>
    private static string Prefix(DdlEntrance entrance) => entrance.ToString().ToLowerInvariant();

    private static string Kebab(DdlExistingFile existing) =>
        string.Concat(
                existing
                    .ToString()
                    .Select((c, i) => i > 0 && char.IsUpper(c) ? "-" + c : c.ToString())
            )
            .ToLowerInvariant();
}
