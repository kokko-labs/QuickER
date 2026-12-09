using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.TestSupport;

/// <summary>
/// 簡易 DSL の条件の総当たりの生成器（<see cref="DslFuzzGenerator"/>）が作らない形の宣言。SQLite・MySQL（QuickER.Tests）と、SQL Server・
/// PostgreSQL・MySQL・Oracle（Integration の実 DB）の実装先が同じ生成器の入力を使う
/// </summary>
/// <remarks>
/// 純粋なデータ（Engines の型と BCL だけを参照する）。Integration にも <c>DslFuzz*.cs</c> の Compile のリンクで入る。
/// </remarks>
internal static class DslFuzzNotGenerated
{
    private static readonly string[] Feature = ["NamedQuery"];

    /// <summary>
    /// 作らない形の受け入れの根拠の範囲（値の束縛の領域の範囲の全体＝実装先 × 書き手 × 構成）。条件を外す印の置き場所と型の規則は
    /// 生成の段で決まり、実装先・書き手・構成に依らない
    /// </summary>
    private static readonly EvidenceScope WholeScope = EvidenceScope.All(
        ScopeBox.Of(
            ("target", ["AdoSqlServer", "AdoSqlite"]),
            ("writer", ["generated", "user-code"]),
            ("config", ["product-default", "driver-connection-option"])
        ),
        ScopeBox.Of(
            ("target", ["InMemory"]),
            ("writer", ["generated", "user-code"]),
            ("config", ["product-default"])
        ),
        ScopeBox.Of(
            (
                "target",
                [
                    "EfCoreSqlServer",
                    "EfCoreSqlite",
                    "EfCorePostgreSql",
                    "EfCoreMySql",
                    "EfCoreOracle",
                    "Remote",
                ]
            ),
            ("writer", ["generated", "user-code"]),
            (
                "config",
                [
                    "product-default",
                    "ef-core-version-default",
                    "ef-core-provider-option",
                    "driver-connection-option",
                ]
            )
        )
    );

    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            "DslFuzzGenerator",
            [
                ProtectionNames.EnginePart(EngineIds.Dsl, "SqliteMySql"),
                ProtectionNames.EnginePart(EngineIds.Dsl, "SqlServer"),
                ProtectionNames.EnginePart(EngineIds.Dsl, "PostgreSql"),
                ProtectionNames.EnginePart(EngineIds.Dsl, "MySql"),
                ProtectionNames.EnginePart(EngineIds.Dsl, "Oracle"),
            ],
            [
                NotGenerated
                    .Accepted(
                        "floating-nan-infinity",
                        "浮動小数点の列の NaN と無限大",
                        "docs の浮動小数点の既知の割り切り：SQL Server・MySQL と SQLite の EF Core 版は書き込みも比較もできず、PostgreSQL と Oracle は NaN を自分自身と等しく最大の値とみなす（C# の IEEE の比較と違う）",
                        "`Dsl/SqliteMySql`・`Dsl/SqlServer`・`Dsl/PostgreSql`・`Dsl/MySql`・`Dsl/Oracle`"
                    )
                    .InCells(
                        Feature,
                        "AdoSqlServer",
                        "AdoSqlite",
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle",
                        "InMemory"
                    ),
                NotGenerated
                    .Accepted(
                        "sqlite-single-columns",
                        "SQLite の単位の float（単精度）の列とパラメータ",
                        "SQLite の型マッパーは REAL アフィニティを double へ写し、単精度の型を持たない（型トークン float32 も REAL）。整数の列を float と比べる手書きの LINQ の割り切りは docs に書く",
                        "`Dialect/Types`"
                    )
                    .WithoutCell(
                        "SQLite の型マッパーは単精度の型を持たないので、SQLite のセルに単精度の列は無い"
                    ),
                NotGenerated
                    .Accepted(
                        "mysql-float-inexact-values",
                        "MySQL の単位の float の列の、単精度で丸まる値・6 桁を超える値・最大と最小、と、相方の整数の列の 2^24 の外の値",
                        "docs の既知の割り切り：MySQL の float の列は値を 6 桁に丸めて読み戻し、最大・最小を書けず、単精度で丸まる値の等値と IN が一致しない。MySQL の EF Core 版は整数の列と浮動小数点の値を丸めずに比べる",
                        "`Dsl/MySql`"
                    )
                    .InCells(Feature, "EfCoreMySql"),
                NotGenerated
                    .Accepted(
                        "oracle-number-float-columns",
                        "Oracle の単位の NUMBER 系 FLOAT の列",
                        "docs の既知の割り切り：EF Core 版が値を decimal へ変換して書くので 15 桁へ丸まり、非正規化数は 0 になり、decimal の範囲の外の値は書けない（2 進の値を持つ BINARY_DOUBLE の列で浮動小数点を流す）",
                        "`Dsl/Oracle`"
                    )
                    .InCells(Feature, "EfCoreOracle"),
                NotGenerated
                    .Accepted(
                        "mysql-datetimeoffset-columns",
                        "MySQL の単位の DateTimeOffset の列",
                        "MySQL の型マッパーは DateTimeOffset へ写す型を持たない（timestamp・datetime は DateTime へ写す）ので、MySQL の生成物に DateTimeOffset の列が現れない",
                        "`Dialect/Types`"
                    )
                    .WithoutCell(
                        "MySQL の型マッパーは DateTimeOffset へ写す型を持たないので、MySQL のセルにこの列は無い"
                    ),
                NotGenerated
                    .Accepted(
                        "datetimeoffset-offsets-beyond-dialect",
                        "SQLite の単位の時差の違う DateTimeOffset の値と、PostgreSQL の単位の時差 0 でない DateTimeOffset の値",
                        "docs の DateTimeOffset の既知の割り切り：SQLite は DateTimeOffset を TEXT で持ち、同じ時差の値どうしでだけ TEXT の比較が瞬間の比較と一致する。PostgreSQL の timestamptz は Npgsql が時差 0 でない値を書く・パラメータにするのを断る。SQLite の単位は時差をそろえた値、PostgreSQL の単位は時差 0 の値だけを作る（時差の混ざった値は SQL Server・Oracle の単位とインメモリが流す）",
                        "`Dsl/SqliteMySql`・`Dsl/PostgreSql`・`table:TranslatorParityPredicates`"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "EfCorePostgreSql"),
                NotGenerated
                    .Accepted(
                        "efcore-sqlite-datetimeoffset-ordering",
                        "EF Core（SQLite）での DateTimeOffset の列の順序比較と、DateTimeOffset の列での並び替え",
                        "EF Core の SQLite プロバイダは DateTimeOffset の大小の比較と並び替えを翻訳できず例外にする（Microsoft Learn の「SQLite Database Provider - Limitations」の Query limitations。docs の DateTimeOffset の既知の割り切り）ので、DslConditionFuzzTests の ExcludedOnEfCoreSqlite が EF Core（SQLite）で流さない。QuickER 版とインメモリは網羅の単位 coverage-sqlite-datetimeoffset-ordered で流す",
                        "`Dsl/SqliteMySql`"
                    )
                    .InCells(Feature, "EfCoreSqlite"),
                NotGenerated
                    .Accepted(
                        "postgresql-timetz-columns",
                        "PostgreSQL の単位の timetz（time with time zone）の列",
                        "docs の DateTimeOffset の既知の割り切り：timetz は日付を持たず（Npgsql は日付を書かず、読み戻した値の日付は 0001-01-02）、PostgreSQL は timetz を UTC の時刻で比べてから時差で比べるので、時差の違う同じ瞬間を等しいとしない。瞬間で比べる C# の意味と合わないので、総当たりの PostgreSQL の単位は timestamptz だけを持つ",
                        "`Dialect/Types`"
                    )
                    .InCells(Feature, "EfCorePostgreSql"),
                NotGenerated
                    .Accepted(
                        "oracle-timespan-columns",
                        "Oracle の単位の TimeSpan の列",
                        "Oracle の型マッパーは TimeSpan へ写す型を持たない（TIME の型が無く、INTERVAL DAY TO SECOND も TimeSpan に写さない）ので、Oracle の生成物に TimeSpan の列が現れない",
                        "`Dialect/Types`"
                    )
                    .WithoutCell(
                        "Oracle の型マッパーは TimeSpan へ写す型を持たないので、Oracle のセルにこの列は無い"
                    ),
                NotGenerated
                    .Accepted(
                        "timespan-beyond-column-range",
                        "TimeSpan の列の型の範囲の外の値との比較（SQLite のすべての実装先・SQL Server の EF Core 版・MySQL）と、PostgreSQL の time の列への範囲の外の値の書き込み",
                        "docs の TimeSpan の既知の割り切り：SQLite は TimeSpan を文字列で持ち 0〜24 時間未満の値どうしの順序比較だけが数の順と一致し、SQL Server の EF Core 版は time の列の範囲の外の値を送れず例外にし、MySQL は ±838:59:59 の外の値を端へ丸めて比べる。PostgreSQL の time の列は 0〜24:00:00 しか持たず、EF Core 版は範囲の外の値の書き込みを断る（docs の TimeSpan の既知の割り切り）ので行に書かない（範囲の外の値との比較は作る）。SQL Server の範囲の外の値は QuickER 版だけの網羅の単位 coverage-sqlserver-timespan-out-of-day が作る",
                        "`Dsl/SqliteMySql`・`Dsl/SqlServer`・`Dsl/MySql`・`Dsl/PostgreSql`"
                    )
                    .InCells(
                        Feature,
                        "AdoSqlite",
                        "EfCoreSqlite",
                        "InMemory",
                        "EfCoreSqlServer",
                        "EfCorePostgreSql",
                        "EfCoreMySql"
                    ),
                NotGenerated
                    .Accepted(
                        "efcore-sqlite-timespan-ordering",
                        "EF Core（SQLite）での TimeSpan の列の順序比較と、TimeSpan の列での並び替え",
                        "EF Core の SQLite プロバイダは TimeSpan の大小の比較と並び替えを翻訳できず例外にする（Microsoft Learn の「SQLite Database Provider - Limitations」の Query limitations。docs の TimeSpan の既知の割り切り）ので、DslConditionFuzzTests の ExcludedOnEfCoreSqlite が EF Core（SQLite）で流さない。QuickER 版とインメモリは網羅の単位 coverage-sqlite-timespan-ordered で流す",
                        "`Dsl/SqliteMySql`"
                    )
                    .InCells(Feature, "EfCoreSqlite"),
                NotGenerated
                    .Accepted(
                        "date-time-only-families",
                        "DateOnly・TimeOnly の列",
                        "型マッパーは DateOnly・TimeOnly を作らない（5 方言とも date は DateTime、time は TimeSpan。Oracle は TIME を持たない）。型の検査の族は寛容側の受け皿で、生成される列にもパラメータの型トークン（列と同じマッパーを通る）にも現れない",
                        "`Dialect/Types`"
                    )
                    .WithoutCell(
                        "5 方言の型マッパーは DateOnly・TimeOnly を作らないので、どのセルにもこの列は無い"
                    ),
                NotGenerated
                    .Accepted(
                        "binary-ordering-columns",
                        "バイナリの列での並び替え（主キーより前の並び）",
                        "docs は実装先をまたぐバイナリの並びを約束していない（SQL Server は短い側を 0x00 で詰めて比べる）",
                        "`Dsl/SqlServer`"
                    )
                    .InCells(
                        Feature,
                        "AdoSqlServer",
                        "AdoSqlite",
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle",
                        "InMemory"
                    ),
                NotGenerated
                    .Accepted(
                        "docs-unwritable-forms",
                        "文字列・Guid の順序比較・日時のリテラル・LIKE のリテラルの途中の % と _",
                        "docs と型の検査が書けないとする形で、総当たりは書ける組み合わせだけを作る（書けない形は生成時の診断が受け持つ）",
                        "`QueryConditionParserTests.Parse_LikeLiteral_Decomposes`・`CodegenConfig/Cases`（行 `diag-query-type-check-rejects-*`）"
                    )
                    .WithoutCell(
                        "簡易 DSL と型の検査が書けないとする形で、どのセルの名前付きクエリにも無い"
                    ),
                NotGenerated
                    .Accepted(
                        "rejected-integer-literal-in-composite",
                        "型の検査が断る原子（列の型の範囲の外と ulong を超える整数のリテラル・DateTime と DateTimeOffset の混在のパラメータ）を合成の条件に混ぜる",
                        "断る原子はクエリごと警告で飛ばすので、合成の条件に混ぜるとほかの原子を照合しなくなる。原子のクエリでだけ作り、飛ばされることを表明する",
                        "`Dsl/SqliteMySql`"
                    )
                    .InCells(
                        Feature,
                        "AdoSqlServer",
                        "AdoSqlite",
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle",
                        "InMemory"
                    ),
                NotGenerated
                    .Accepted(
                        "scalar-return",
                        "Scalar の戻り形",
                        "製品が簡易 DSL の Scalar を断る（クエリの定義の規則）。断ることは生成器と set_query の共有の規則が受け持つ",
                        "`QueryToolGenerationRuleTests.Violation_IsRejectedByGeneratorAndSetQuery`"
                    )
                    .WithoutCell(
                        "製品のクエリの定義の規則が簡易 DSL の Scalar を断るので、どのセルの名前付きクエリにも無い"
                    ),
                NotGenerated
                    .Accepted(
                        "name-variety",
                        "列名・表名の多様性",
                        "名前の形の網羅は名前の総当たりが受け持つ。総当たりの照合の対象は条件の意味で、名前の綴りに依らない",
                        "`Name/Entrances`"
                    )
                    .InCells(
                        Feature,
                        "AdoSqlServer",
                        "AdoSqlite",
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle",
                        "InMemory"
                    ),
                NotGenerated
                    .Accepted(
                        "string-order-columns",
                        "文字列の列での並び替え（主キーより前の並び）",
                        "docs は実装先をまたぐ文字列の並びを約束していない（インメモリは序数・SQL Server は照合順序＝docs のインメモリの節「実 DB との既知の乖離」）。主キーの GuidKey の並びは序数で比べる",
                        "`Dsl/SqliteMySql`"
                    )
                    .InCells(
                        Feature,
                        "AdoSqlServer",
                        "AdoSqlite",
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle",
                        "InMemory"
                    ),
                NotGenerated
                    .Accepted(
                        "out-of-type-values-on-value-objects",
                        "値オブジェクトの列と、列の型に入らない値（精度・スケールの外の decimal・整数を包む値オブジェクトへの decimal）",
                        "値オブジェクトの Create は精度・スケールの外の値を検証エラーにし（docs の値オブジェクトの節）、整数を包む値オブジェクトの列への decimal のパラメータは型の検査が断る。どちらも比べる前に断られるので、列の型に入らない値は値オブジェクトなしの単位でだけ作る",
                        "`table:ValueObjectScenarios`・`CodegenConfig/Cases`（行 `diag-query-type-check-rejects-*`）"
                    )
                    .WithoutCell(
                        "値オブジェクトの Create が列の型の外の値を断るので、値オブジェクトの列と比べる型の外の値はどのセルにも無い"
                    ),
                NotGenerated
                    .Pending(
                        "legacy-datetime-value-objects",
                        "SQL Server の datetime・smalldatetime の値オブジェクトの列と、列が読み戻せない値（刻みの外・範囲の外。null を含む値オブジェクトのリストを含む）",
                        "きっかけ待ち（SQL Server の datetime・smalldatetime の値オブジェクトの単位）",
                        "DateTime の値オブジェクトの Create は SQL Server の datetime・smalldatetime の範囲と刻みを検証しないので比べる前に断られず、束縛は値オブジェクトを外した生の値で値の型を選ぶ（値オブジェクトなしと同じ分岐）。網羅の単位 coverage-sqlserver-legacy-datetime は値オブジェクトを持たないので、値オブジェクトの列とその null を含むリストの形を作らない",
                        "`Dsl/SqlServer`"
                    )
                    .InCells(Feature, "AdoSqlServer", "EfCoreSqlServer"),
                NotGenerated
                    .Accepted(
                        "oracle-empty-string-in-not-null-columns",
                        "Oracle の単位の NOT NULL の文字列の列に入れる空文字列",
                        "Oracle は空文字列を NULL として持ち、NOT NULL の列への空文字列の挿入を断る（ORA-01400。docs の「大文字小文字・空白・日付部品」の節の Oracle の段落）。単位の行が入らず照合が始まらないので、NOT NULL の列の値のプールから空文字列を外す。NULL を許す列は空文字列を持ち、読み戻すと NULL になる形を照合する",
                        "`Dsl/Oracle`"
                    )
                    .WithoutCell(
                        "Oracle は空文字列を NULL として持ち NOT NULL の列への書き込みを断るので、Oracle のセルにこの値の行は無い"
                    ),
                NotGenerated
                    .Accepted(
                        "oracle-empty-binary-in-not-null-columns",
                        "Oracle の単位の NOT NULL のバイナリの列に入れる空の配列",
                        "Oracle は空のバイナリを NULL として持ち、NOT NULL の列への空の挿入を断る（docs の「大文字小文字・空白・日付部品」の節のバイナリの段落。空文字列と同じ）。単位の行が入らず照合が始まらないので、NOT NULL の列の値のプールから空の配列を外す。NULL を許す列は空の配列を持ち、読み戻すと NULL になる形を照合する",
                        "`Dsl/Oracle`"
                    )
                    .WithoutCell(
                        "Oracle は空のバイナリを NULL として持ち NOT NULL の列への書き込みを断るので、Oracle のセルにこの値の行は無い"
                    ),
                NotGenerated
                    .Accepted(
                        "postgresql-money-negative-literal",
                        "PostgreSQL の money の列と比べる負の数のリテラル",
                        "Npgsql の EF Core のプロバイダは負の定数を `-1::money` と書き、PostgreSQL は money の単項の負号を持たないので断る（42883。docs の「大文字小文字・空白・日付部品」の節の既知の割り切り）。負の値はパラメータで比べる（行の値・パラメータの値のプールは負の値を持つ）",
                        "`Dsl/PostgreSql`"
                    )
                    .InCells(Feature, "EfCorePostgreSql"),
                NotGenerated
                    .Accepted(
                        "omission-outside-top-level-and",
                        "条件を外す印のあるパラメータを NOT の下（NOT が包む AND・OR 群を含む）で使う条件と、置ける場所の規則に合わない OR 群（印のあるパラメータを使わない選択肢か、2 つ以上のパラメータを使う選択肢を持つもの）",
                        "docs の省略できるパラメータの段落：印のあるパラメータを置けるのは最も外側の AND の項（原子か OR 群）で、OR 群はどの選択肢もちょうど 1 つの印のあるパラメータを使う。"
                            + "NOT の下と規則に合わない OR 群では生成が警告してそのクエリだけを飛ばし、set_query とクエリ定義ダイアログが断る。比べる前に断られるので、生成器はこの形を作らない",
                        "`CodegenConfig/Cases`（行 `diag-query-optional-outside-top-level-and-warns-and-skips`・`diag-query-optional-or-alternative-without-omittable-warns-and-skips`・`diag-query-optional-or-alternative-multiple-parameters-warns-and-skips`）・`DiagramEdit/Tools`（行 `query-set-omittable-or-mixed-alternative-fails-sqlite`・`query-set-omittable-or-alternative-multiple-parameters-fails-sqlite`）"
                    )
                    .WithoutCell(
                        "生成がクエリを飛ばすので、NOT の下の印のあるパラメータと規則に合わない OR 群を持つ名前付きクエリはどのセルの生成物にも無い"
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "omission-or-group-in-seed-units",
                        "種の単位の、印のあるパラメータを選択肢に使う OR 群（種の単位は最も外側の AND の項そのものの原子のパラメータにだけ印を付ける）",
                        "docs の省略できるパラメータの段落：OR 群はどの選択肢もちょうど 1 つの印のあるパラメータを使う形だけが置ける。種の単位の合成の OR は選択肢がリテラル・"
                            + "2 つ以上のパラメータ・印の無いパラメータを含む形が大半で、印を付けると規則に合わずに断られる。規則に合う OR 群は網羅の単位の決まった形"
                            + "（DslFuzzGenerator.OmissionOrGroups の KQ の OR 群）が種に依らず作り、DslFuzzOmission.OrGroupTable の全組を網羅の単位で必須にする",
                        "`Dsl/SqliteMySql`・`Dsl/SqlServer`"
                    )
                    .WithoutCell(
                        "セルの担当の中で守りを外さない形：SQLite・SQL Server・MySQL の網羅の単位が同じ形の OR 群を流す"
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "empty-omission-on-list-or-non-string",
                        "「null か空文字列なら外す」の印を、リストのパラメータか、文字列でない（値オブジェクトの中身が文字列でないものを含む）スカラーのパラメータに付ける",
                        "docs の省略できるパラメータの段落：リストへの「null か空文字列なら外す」は生成の規則のエラーで、文字列でないスカラーへの印は"
                            + " CodeGen_Query_EmptyOmissionRequiresString の警告でそのクエリだけを飛ばす。比べる前に断られるので、生成器は文字列の列で型を決める"
                            + "スカラーのパラメータにだけこの印を付ける",
                        "`CodegenConfig/Cases`（行 `diag-query-optional-empty-on-non-string-column-warns-and-skips`）・`QueryToolGenerationRuleTests.Violation_IsRejectedByGeneratorAndSetQuery`"
                    )
                    .WithoutCell(
                        "生成がエラーにするかクエリを飛ばすので、この印のパラメータを持つ名前付きクエリはどのセルの生成物にも無い"
                    )
                    .Within(WholeScope),
            ]
        )
        {
            Area = "value-binding",
            Matrix = NotGeneratedMatrix.Runtime,
        };
}
