using System.IO;
using QuickER.Dialects;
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

    /// <summary>QuickER の DDL（1 行目が目印で、最初の文が接続を整える文）</summary>
    GeneratedWithSetupStatement,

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

    /// <summary>同期のダイアログが保存した同期スクリプト（QuickER が書いたが、DDL の目印ではない）</summary>
    SavedSyncScript,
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

/// <summary>方言を切り替える行（CLI・MCP に図と違う方言を明示し、GUI で対象 DBMS を切り替えて書き出した DDL と比べる）</summary>
/// <param name="Id">行の名前</param>
/// <param name="Description">行の説明</param>
/// <param name="From">図の方言（GUI はこの方言で図を開き、型を書く）</param>
/// <param name="To">CLI・MCP に明示する方言（GUI はこの方言へ切り替える）</param>
/// <param name="DiagramTargetDbms">図のファイルに書く対象 DBMS（空の行は空・空白だけ。ほかは <paramref name="From"/>）</param>
/// <param name="Build">図の作り方（引数は図の方言。省けば <see cref="DdlEntranceRows.AllTypes"/>）</param>
public sealed record DdlDialectSwitchRow(
    string Id,
    string Description,
    string From,
    string To,
    string DiagramTargetDbms,
    Func<string, ErDiagram>? Build = null
)
{
    /// <summary>行の図を作る</summary>
    public ErDiagram BuildDiagram() => (Build ?? DdlEntranceRows.AllTypes)(From);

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

            // SQLite は制約名を比べないので、制約名の重なる図を断らない
            if (dialect != DialectNames.Sqlite)
            {
                yield return new(
                    $"refused-constraint-names-keeps-output-{dialect}",
                    "制約名の重なる図（同じ表の一意制約 2 つ）でも、どの入口も重なる名前と表を名指しして失敗を報告し、既にある出力先を変えない",
                    dialect,
                    WithCollidingConstraintNames,
                    All,
                    Refused: true
                );
            }

            // SQLite は型の無い列を作れるので断らない
            if (dialect != DialectNames.Sqlite)
            {
                yield return new(
                    $"refused-column-without-type-keeps-output-{dialect}",
                    "型の無い列を持つ図では、どの入口も表と列を名指しして失敗を報告し、既にある出力先を変えない",
                    dialect,
                    WithColumnWithoutType,
                    All,
                    Refused: true
                );
            }

            // 決まった並びに無い 2 語以上の型は、2 語以上の型を引用符で書く SQLite だけが書く
            yield return new(
                dialect == DialectNames.Sqlite
                    ? $"same-bytes-multi-word-type-{dialect}"
                    : $"refused-unlisted-type-keeps-output-{dialect}",
                "決まった並びに無い 2 語以上の型の図では、SQLite はどの入口も同じバイトを書き、ほかの方言はどの入口も列を名指しして失敗を報告する",
                dialect,
                WithMultiWordType,
                All,
                Refused: dialect != DialectNames.Sqlite
            );

            // 判定に渡す方言は、図の方言でなく書き出す方言
            if (dialect != DialectNames.Sqlite)
            {
                yield return new(
                    $"refused-unlisted-type-of-sqlite-diagram-to-{dialect}",
                    "変換できない 2 語以上の型を持つ SQLite の図を、ほかの方言を明示して書くと、CLI・MCP は列を名指しして失敗を報告し、既にある出力先を変えない",
                    DialectNames.Sqlite,
                    WithMultiWordType,
                    FileReaders,
                    ExplicitProvider: dialect,
                    Refused: true
                );
            }

            // 図と同じ方言を、大文字と前後の空白を混ぜて明示しても、省いたときと 1 バイトも変わらず警告もしない
            yield return new(
                $"same-explicit-provider-{dialect}",
                "図と同じ方言を大文字と前後の空白を混ぜて明示すると、CLI・MCP は型を変換せず警告もしない",
                dialect,
                TwoTables,
                FileReaders,
                ExplicitProvider: $"  {dialect.ToUpperInvariant()} "
            );
        }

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

    /// <summary>方言を切り替える行（5 方言の順序つきの組の全部・採番の略記だけを持つ図・対象 DBMS が空か空白だけの図）</summary>
    public static IEnumerable<DdlDialectSwitchRow> DialectSwitch()
    {
        foreach (var from in Dialects)
        {
            foreach (var to in Dialects.Where(to => to != from))
            {
                yield return new(
                    $"switch-{from}-to-{to}",
                    "図と違う方言の DDL は、GUI で対象 DBMS を切り替えて書き出した DDL と同じバイトで、変換を名指しする",
                    from,
                    to,
                    from
                );
            }
        }

        // 採番の略記の列だけを持つ図：ほかの名指しが無くても、GUI は確認を出し、CLI・MCP は列を名指しする
        foreach (var from in Dialects.Where(dialect => AutoNumberSpellings(dialect).Count > 0))
        {
            foreach (var to in Dialects.Where(to => to != from))
            {
                yield return new(
                    $"switch-auto-number-only-{from}-to-{to}",
                    "採番の略記（serial など）の列は、採番の無い整数へ変換し、自動採番が無くなる列として名指しする",
                    from,
                    to,
                    from,
                    AutoNumberColumnsOnly
                );
            }
        }

        // 対象 DBMS が空の図は sqlserver の図として読む（sqlserver を明示すれば変換しない）
        foreach (var to in Dialects)
        {
            yield return new(
                $"empty-target-dbms-to-{to}",
                "対象 DBMS が空の図は sqlserver の図として変換する",
                "sqlserver",
                to,
                string.Empty
            );
        }

        yield return new(
            "blank-target-dbms-to-postgresql",
            "対象 DBMS が空白だけの図も sqlserver の図として変換する",
            "sqlserver",
            "postgresql",
            "  "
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
                (DdlExistingFile.GeneratedWithSetupStatement, DdlOutputOutcome.Written),
                (DdlExistingFile.GeneratedHeaderWithTrailingSpaces, DdlOutputOutcome.Written),
                (DdlExistingFile.GeneratedThenHandEdited, DdlOutputOutcome.Written),
                (DdlExistingFile.HandWritten, DdlOutputOutcome.ExistsRefused),
                (DdlExistingFile.Empty, DdlOutputOutcome.ExistsRefused),
                (DdlExistingFile.HeaderOnSecondLine, DdlOutputOutcome.ExistsRefused),
                (DdlExistingFile.HeaderInOtherCase, DdlOutputOutcome.ExistsRefused),
                (DdlExistingFile.HeaderWithTrailingText, DdlOutputOutcome.ExistsRefused),
                (DdlExistingFile.SavedSyncScript, DdlOutputOutcome.ExistsRefused),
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

        // 接続を整える文が入る MySQL のファイル：文の無い DDL と有る DDL のどちらの上にも書く
        foreach (var entrance in PolicyEntrances)
        {
            foreach (
                var existing in new[]
                {
                    DdlExistingFile.GeneratedWithBom,
                    DdlExistingFile.GeneratedWithSetupStatement,
                }
            )
            {
                yield return new(
                    $"{Prefix(entrance)}-mysql-over-{Kebab(existing)}",
                    "MySQL の DDL は、接続を整える文の有る DDL にも無い DDL にも上書きする",
                    entrance,
                    "schema.sql",
                    existing,
                    DdlOutputOutcome.Written,
                    () => TwoTables("mysql")
                );
            }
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
            yield return new(
                $"{prefix}-unsupported-diagram-dbms-explicit-provider",
                "図の対象 DBMS が未対応なら、方言を明示しても型の変換の元が分からないので何も書かない",
                entrance,
                "schema.sql",
                DdlExistingFile.None,
                DdlOutputOutcome.DiagramDbmsUnsupported,
                () => TwoTables("db2"),
                ExplicitProvider: "sqlite"
            );
        }

        // 図と違う方言を明示しても、上書きの判定・終わり方は同じ方言のときと変わらない
        yield return new(
            "cli-existing-generated-with-bom-dialect-switch",
            "CLI は図と違う方言でも 1 行目が目印のファイルを上書きする（型を変換した写しから書く）",
            DdlEntrance.Cli,
            "schema.sql",
            DdlExistingFile.GeneratedWithBom,
            DdlOutputOutcome.Written,
            diagram,
            ExplicitProvider: "postgresql"
        );
        yield return new(
            "cli-existing-hand-written-dialect-switch",
            "CLI は図と違う方言でも 1 行目が目印でないファイルを --force なしでは上書きしない（終了コード 2）",
            DdlEntrance.Cli,
            "schema.sql",
            DdlExistingFile.HandWritten,
            DdlOutputOutcome.ExistsRefused,
            diagram,
            ExplicitProvider: "postgresql"
        );
        yield return new(
            "mcp-existing-hand-written-dialect-switch",
            "MCP は図と違う方言でも 1 行目を見ずに上書きする（型を変換した写しから書く）",
            DdlEntrance.Mcp,
            "schema.sql",
            DdlExistingFile.HandWritten,
            DdlOutputOutcome.Written,
            diagram,
            ExplicitProvider: "postgresql"
        );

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

    /// <summary>方言の型カタログの全部の型と端の型の列・関連・一意制約・主キーの順序・論理の制約・説明を持つ図</summary>
    /// <remarks>
    /// <para>
    /// 方言の切替の写しが DDL の読むものを落とすと、方言を切り替える行が GUI の書き出しとのバイトの差で赤になるように、
    /// 関連（列ペアと参照アクション）・一意制約・主キーの順序（宣言の逆）・論理の一意制約と論理の関連・表と列の説明を持たせる。
    /// 採番の印は、その方言が持てるときだけ付ける（持てない方言へ切り替える行で印を外す）。
    /// </para>
    /// <para>
    /// 型は、方言の型カタログの全部の型（子の表の NOT NULL の列）と、端の型（<see cref="EdgeTypes"/>＝行バージョン・
    /// 変換できない型・桁の上限を付ける型）。親の表は NULL 許容の行バージョンの列も持つ（NOT NULL を外さない側）。
    /// </para>
    /// </remarks>
    /// <param name="dialect">図の方言</param>
    public static ErDiagram AllTypes(string dialect)
    {
        var catalog = QuickER.Cli.GenerationExecutor.ResolveProvider(dialect).TypeCatalog;
        var keyType = catalog.DefaultDataType;
        var codeType =
            catalog.DataTypes.FirstOrDefault(type =>
                type.Contains("char", StringComparison.OrdinalIgnoreCase)
            ) ?? catalog.DefaultDataType;

        var parentId = Column("id", keyType, key: true);
        parentId.IsIdentity = QuickER.Provider.IdentityColumnMarks.CanBeHeldBy(dialect);
        var parentCode = Column("code", codeType);
        parentCode.Description = "Business code";
        var parentMemo = Column("memo", codeType, nullable: true);
        var parents = Table("parents", parentId, parentCode, parentMemo);
        parents.Description = "Parent rows";

        foreach (var (type, index) in EdgeTypes(dialect).Select((type, index) => (type, index)))
        {
            parents.Columns.Add(Column($"n{index:00}", type, nullable: true));
        }

        parents.UniqueConstraints.Add(
            new UniqueConstraint { Name = "UQ_parents_code", ColumnIds = [parentCode.Id] }
        );
        parents.UniqueConstraints.Add(
            new UniqueConstraint
            {
                Name = "UQ_parents_memo",
                ColumnIds = [parentMemo.Id],
                IsLogical = true,
            }
        );

        var childParentId = Column("parent_id", keyType, key: true);
        childParentId.IsForeignKey = true;
        var childSeq = Column("seq", keyType, key: true);
        var childCodeRef = Column("code_ref", codeType, nullable: true);
        childCodeRef.IsForeignKey = true;
        var children = Table("children", childParentId, childSeq, childCodeRef);
        children.PrimaryKeyColumnIds = [childSeq.Id, childParentId.Id];

        foreach (var (type, index) in catalog.DataTypes.Select((type, index) => (type, index)))
        {
            children.Columns.Add(Column($"t{index:00}", type));
        }

        foreach (var (type, index) in EdgeTypes(dialect).Select((type, index) => (type, index)))
        {
            children.Columns.Add(Column($"e{index:00}", type));
        }

        return new ErDiagram
        {
            TargetDbms = dialect,
            Entities = [parents, children],
            Relationships =
            [
                new Relationship
                {
                    SourceEntityId = parents.Id,
                    TargetEntityId = children.Id,
                    ConstraintName = "FK_children_parents",
                    OnDelete = ForeignKeyReferentialAction.Cascade,
                    ColumnPairs = [new RelationshipColumnPair(parentId.Id, childParentId.Id)],
                },
                new Relationship
                {
                    SourceEntityId = parents.Id,
                    TargetEntityId = children.Id,
                    ConstraintName = "FK_children_code",
                    IsLogical = true,
                    ColumnPairs = [new RelationshipColumnPair(parentCode.Id, childCodeRef.Id)],
                },
            ],
        };
    }

    /// <summary>
    /// 方言の端の型（行バージョン・型カタログが読めない型・ほかの方言の上限を超える型・精度の上限なしの整数・採番の略記）
    /// </summary>
    /// <param name="dialect">図の方言</param>
    public static IReadOnlyList<string> EdgeTypes(string dialect) =>
        dialect switch
        {
            "sqlserver" => ["rowversion", "sql_variant", "nvarchar(4000)"],
            "postgresql" => ["tsvector", "varchar(20000)", .. AutoNumberSpellings(dialect)],
            "mysql" => ["geometry", "varchar(16000)", .. AutoNumberSpellings(dialect)],
            "oracle" => ["INTEGER", "NUMBER(*,0)", "SDO_GEOMETRY"],
            "sqlite" => ["weird_type"],
            _ => throw new ArgumentOutOfRangeException(nameof(dialect), dialect, null),
        };

    /// <summary>方言の採番の略記（DB が整数の列と採番を作る型の綴り。無い方言は空）</summary>
    /// <param name="dialect">図の方言</param>
    public static IReadOnlyList<string> AutoNumberSpellings(string dialect) =>
        dialect switch
        {
            "postgresql" => ["serial", "BIGSERIAL", "smallserial", "serial2", "serial4", "serial8"],
            "mysql" => ["serial"],
            _ => [],
        };

    /// <summary>整数の主キーと、採番の略記ごとに 1 列を持つ図</summary>
    private static ErDiagram AutoNumberColumnsOnly(string dialect) =>
        new()
        {
            TargetDbms = dialect,
            Entities =
            [
                Table(
                    "tickets",
                    [
                        Column("id", "int", key: true),
                        .. AutoNumberSpellings(dialect)
                            .Select((type, index) => Column($"s{index:00}", type)),
                    ]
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

    /// <summary>型の無い列を持つ図（型の無い列を作れない 4 方言の生成器が名指しして断る）</summary>
    private static ErDiagram WithColumnWithoutType(string dialect)
    {
        var diagram = TwoTables(dialect);
        diagram.Entities[0].Columns.Add(Column("memo", ""));

        return diagram;
    }

    /// <summary>決まった並びに無い 2 語以上の型の列を持つ図</summary>
    private static ErDiagram WithMultiWordType(string dialect)
    {
        var diagram = TwoTables(dialect);
        diagram.Entities[0].Columns.Add(Column("memo", "my custom type"));

        return diagram;
    }

    /// <summary>同じ表の 2 つの一意制約が同じ名前の図</summary>
    private static ErDiagram WithCollidingConstraintNames(string dialect)
    {
        var diagram = TwoTables(dialect);
        var type = diagram.Entities[0].Columns[0].DataType;
        var table = Table(
            "twins",
            Column("id", type, key: true),
            Column("a", type),
            Column("b", type)
        );
        table.UniqueConstraints.AddRange(
            table
                .Columns.Skip(1)
                .Select(column => new UniqueConstraint
                {
                    Name = "uq_twin",
                    ColumnIds = [column.Id],
                })
        );
        diagram.Entities.Add(table);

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
