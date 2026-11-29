using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration;

/// <summary>
/// 分岐の軸の台帳と領域の標準の軸の一覧（宣言だけ。照合は <see cref="BranchAxisLedgerChecks"/> と両アセンブリの台帳のテスト）
/// </summary>
/// <remarks>
/// <para>
/// 直し残しの指摘 1 つを 1 項目にし、受け入れを「行 1 本」でなく「生成の表の入力の水準＋領域の標準の軸への答え」で持つ
/// （tests/QuickER.Tests/TestSupport/CLAUDE.md「分岐の軸の台帳と新しい行の札」）。
/// </para>
/// <para>
/// 軸は水準の一覧を持ち、水準は照らす先（生成の表の水準・総当たりの生成器の形・決まった形の行）か、照らす先が無い理由を持つ。
/// 交差させる答えは、軸のどの水準も入れる（水準の Id）か入れない（理由）のちょうど一方にする。範囲の軸（方言の宣言・実装先）は
/// 領域の範囲の名前をそのまま水準にする。
/// </para>
/// <para>
/// 純粋なデータ（Engines の型と BCL だけを参照する）。QuickER.Tests へ逆向きに Compile のリンクで入り、結び済みの判定役の実在を
/// CLAUDE.md の照合と同じ関数で見る（作らない形の宣言と同じ形）。このファイルは CLAUDE.md の照合の行 Id の本文から名前で外す。
/// </para>
/// </remarks>
internal static class BranchAxisLedgerEntries
{
    /// <summary>領域の標準の軸の一覧の Id：値の束縛</summary>
    public const string ValueBinding = "value-binding";

    /// <summary>領域の標準の軸の一覧の Id：同期の計画</summary>
    public const string SyncPlan = "sync-plan";

    /// <summary>領域の標準の軸の一覧の Id：同期のエンジン</summary>
    public const string SyncEngine = "sync-engine";

    /// <summary>領域の標準の軸の一覧の Id：SQLite の判定</summary>
    public const string SqliteJudgment = "sqlite-judgment";

    /// <summary>札の対象の表の名前：同期のエンジンの決まった形の行</summary>
    public const string EngineFixedRows = "SyncEngineFixedRows";

    /// <summary>札の対象の表の名前：トリガーの記録の表</summary>
    public const string RecordingRows = "SyncTriggerRecordingRows";

    /// <summary>札の対象の表の名前：トリガーの守りの表</summary>
    public const string GuardRows = "SyncTriggerGuardRows";

    /// <summary>札の対象の表の名前：同期のモデルの網羅の行</summary>
    public const string ModelCoverageRows = "SyncModelCoverageRows";

    /// <summary>札の対象の表の名前：同期のモデルの手で書いた決定的なシナリオ</summary>
    public const string ModelScenarios = "SyncModelScenarios";

    /// <summary>同期の計画の形の行の台帳の部分の名前</summary>
    public const string ShapeTable = "SyncPlan/ShapeRows";

    /// <summary>同期計画の総当たりの生成器の台帳の部分の名前</summary>
    public const string FuzzPart = "SyncPlan/Fuzz";

    /// <summary>値の束縛の生成の表の台帳の部分の名前</summary>
    public const string BindingTable = "GeneratedRuntime/TranslatorParityBindings";

    /// <summary>札の対象の表の名前：同期の期待の行</summary>
    public const string ExpectationRows = "SyncPlanExpectationRows";

    /// <summary>札の対象の表の名前：形の行の必ず含む行（どれも普段の実 DB でも流れる）</summary>
    public const string ShapeRequiredRows = "SyncPlanShapeRows.RequiredRows";

    /// <summary>札の対象の表の名前：述語の表</summary>
    public const string PredicateRows = "TranslatorParityPredicateRows";

    /// <summary>札の対象の表の名前：同期の計画の網羅の行（網でも流す手で書いた行）</summary>
    public const string CoverageRows = "SyncPlanCoverageRows";

    /// <summary>後の修正の区切り：同期の計画の直し残し（4 回目の効果測定）</summary>
    public const string SyncPlanSlice = "区切り「同期の計画の直し残し（4 回目の効果測定）」";

    /// <summary>後の修正の区切り：値の束縛と翻訳器の直し残し（4 回目の効果測定）</summary>
    public const string BindingSlice = "区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」";

    /// <summary>後の修正の区切り：SQLite の判定と取込（4 回目の効果測定）</summary>
    public const string SqliteSlice = "区切り「SQLite の判定と取込の直し残し（4 回目の効果測定）」";

    /// <summary>後の修正の区切り：同期エンジンの直し残し</summary>
    public const string SyncEngineSlice = "区切り「同期エンジンの直し残し」";

    /// <summary>後の修正の区切り：EF Core 版だけの空き（QuickER 版を先にする方針で、きっかけを待つ）</summary>
    public const string EfCoreTriggerSlice = "きっかけ待ち（EF Core だけの空き）";

    /// <summary>同期のエンジンの領域の範囲の名前（同期のモデルの転送 SyncModelTransport の名前。Integration のテストが列挙と照らす）</summary>
    private static readonly string[] SyncTransports =
    [
        "Direct",
        "Http",
        "SqlServer",
        "SqlServerHttp",
    ];

    /// <summary>同期の計画の領域の範囲の名前（製品の方言名。Integration のテストが DialectNames.All と照らす）</summary>
    private static readonly string[] Dialects =
    [
        "sqlserver",
        "postgresql",
        "mysql",
        "oracle",
        "sqlite",
    ];

    /// <summary>値の束縛の領域の範囲の名前（実装先の正本 RuntimeTarget の名前。Integration のテストが列挙と照らす）</summary>
    private static readonly string[] RuntimeTargets =
    [
        "AdoSqlServer",
        "AdoSqlite",
        "EfCoreSqlServer",
        "EfCoreSqlite",
        "EfCorePostgreSql",
        "EfCoreMySql",
        "EfCoreOracle",
        "InMemory",
        "Remote",
    ];

    /// <summary>領域の標準の軸の一覧</summary>
    public static IReadOnlyList<StandardAxisArea> Areas { get; } =
    [
        new(
            ValueBinding,
            "値の束縛（式の翻訳・パラメータの型・インターセプター）",
            [
                new(
                    "column-type",
                    "列の型",
                    "直した分岐が見る列の型の隣の型（date と datetime・整数の幅・decimal と money・文字列の Unicode）は何か",
                    [
                        Level("date", "date", Bind("ColumnType", "date")),
                        Level("datetime2", "datetime2", Bind("ColumnType", "datetime2")),
                        Level(
                            "datetime",
                            "datetime（1/300 秒の刻み）",
                            Bind("ColumnType", "datetime")
                        ),
                        Level(
                            "smalldatetime",
                            "smalldatetime（分の刻み）",
                            Bind("ColumnType", "smalldatetime")
                        ),
                        Level(
                            "time",
                            "time（範囲の外の TimeSpan）",
                            Predicate("time-out-of-day-equals")
                        ),
                        Level("int", "int", Bind("ColumnType", "int")),
                        Level("bigint", "bigint", Bind("ColumnType", "bigint")),
                        Level(
                            "decimal",
                            "decimal（精度とスケール）",
                            Bind("ColumnType", "decimal")
                        ),
                        NotCreatedLevel(
                            "money",
                            "money・smallmoney",
                            LevelReason.Pending(
                                BindingSlice,
                                "money・smallmoney の列は値の束縛の生成の表と述語の表の図に無い（簡易 DSL の総当たりの網羅の単位 coverage-sqlserver-money だけが持つ＝札の外）"
                            )
                        ),
                        Level("bit", "bit（NULL 許容の bool）", Bind("ColumnType", "bit")),
                        Level(
                            "string",
                            "文字列（Unicode と非 Unicode）",
                            Predicate("varchar-equals-ascii")
                        ),
                        Level("binary", "バイナリ", Predicate("binary-equals-value")),
                        NotCreatedLevel(
                            "floating",
                            "浮動小数点の列（float・real・double）",
                            LevelReason.Pending(
                                BindingSlice,
                                "浮動小数点の列は値の束縛の生成の表と述語の表の図に無い（簡易 DSL の総当たりの浮動小数点の単位だけが持つ＝札の外。4XT1・4XT2 の再現の形）"
                            )
                        ),
                    ]
                ),
                new(
                    "value-pool",
                    "値のプール",
                    "値の端の水準（DateTimeKind・端数・刻みの外・範囲の端・ASCII の外）のどれで答えが変わるか",
                    [
                        Level(
                            "datetime-kind",
                            "DateTimeKind（Utc・Local）",
                            Bind("DateTimeKind", "utc"),
                            Bind("DateTimeKind", "local")
                        ),
                        Level(
                            "time-of-day",
                            "時刻つき・その日の最後の tick",
                            Bind("ValuePool", "time-of-day"),
                            Bind("ValuePool", "tick-before-midnight")
                        ),
                        Level(
                            "off-step",
                            "列の刻みの外（1/300 秒・分）",
                            Bind("ValuePool", "between-legacy-read-backs"),
                            Bind("ValuePool", "small-rounds-up")
                        ),
                        Level(
                            "range-edge",
                            "範囲の端と外",
                            Bind("ValuePool", "before-sql-datetime-min"),
                            Bind("ValuePool", "type-min"),
                            Bind("ValuePool", "beyond-column-range")
                        ),
                        Level(
                            "fraction",
                            "端数（小数部・桁の外）",
                            Bind("ValuePool", "fraction"),
                            Bind("ValuePool", "beyond-precision")
                        ),
                        Level(
                            "integral-decimal",
                            "整数の値の decimal",
                            Bind("ValuePool", "integral-decimal")
                        ),
                        Level(
                            "changed-by-cast",
                            "型変換で値が変わる値",
                            Bind("ValuePool", "fraction-cut-by-cast"),
                            Bind("ValuePool", "beyond-cast-range")
                        ),
                        Level(
                            "non-ascii",
                            "ASCII の外の文字",
                            Predicate("varchar-equals-non-ascii")
                        ),
                        Level("bool", "bool の値", Bind("ValuePool", "bool-true")),
                        Level(
                            "null-value",
                            "NULL の行・null の値・null を含むリスト",
                            Predicate("null-variable-equals"),
                            Predicate("in-list-with-null")
                        ),
                        NotCreatedLevel(
                            "beyond-single-precision",
                            "単精度で正確でない double",
                            LevelReason.Pending(
                                BindingSlice,
                                "単精度の列（real・float）と比べる単精度で正確でない double は値の束縛の生成の表と述語の表の図に無い（簡易 DSL の総当たりの因子 ValueFit の beyond-precision だけが持つ）"
                            )
                        ),
                    ]
                ),
                new(
                    "value-count",
                    "値の数",
                    "単一の値とリスト（IN・NOT IN・配列のパラメータ）で同じ分岐を通るか",
                    [
                        Level("single", "単一の値", Bind("ValueCount", "single")),
                        Level("list", "List", Bind("ValueCount", "list")),
                        Level("array", "配列", Bind("ValueCount", "array")),
                    ]
                ),
                new(
                    "value-shape",
                    "値の形",
                    "比べる値の式の形（定数・捕捉した変数・メソッド呼び出し・ラムダを含む式・型変換）で同じ分岐を通るか",
                    [
                        Level("captured", "捕捉した変数", Bind("ValueShape", "captured")),
                        Level("constant", "定数", Bind("ValueShape", "constant")),
                        Level("method-call", "メソッド呼び出し", Bind("ValueShape", "method-call")),
                        Level("lambda", "ラムダを含む式", Bind("ValueShape", "lambda")),
                        Level(
                            "narrowing-cast",
                            "値の側の明示の型変換",
                            Bind("ValueShape", "narrowing-cast")
                        ),
                        Level(
                            "implicit-char",
                            "char の暗黙の変換",
                            Bind("ValueShape", "implicit-char")
                        ),
                        Level(
                            "immutable-array",
                            "値型のコレクションの Contains",
                            Bind("ValueShape", "immutable-array")
                        ),
                    ]
                ),
                new(
                    "column-shape",
                    "列の側の形",
                    "列の側の式の形（素の列・日付部品・型変換・値オブジェクト・ナビゲーション）で同じ分岐を通るか",
                    [
                        Level("plain", "素の列", Bind("ColumnShape", "plain")),
                        Level(
                            "preserving-conversion",
                            "値を保つ明示の変換",
                            Bind("ColumnShape", "preserving-conversion")
                        ),
                        Level("date-part", "日付部品", Bind("ColumnShape", "date-part")),
                        Level(
                            "narrowing-cast",
                            "値を変える明示の変換",
                            Bind("ColumnShape", "narrowing-cast")
                        ),
                        Level(
                            "sign-cast",
                            "符号だけの変換",
                            Bind("ColumnShape", "uint-cast"),
                            Bind("ColumnShape", "ulong-cast")
                        ),
                        NotCreatedLevel(
                            "value-object",
                            "値オブジェクトの列",
                            LevelReason.Pending(
                                BindingSlice,
                                "値の束縛の生成の表の図は値オブジェクトを持たない（4 回目の効果測定の 4XT2＝値オブジェクトの列の比べ方で漏れた道）"
                            )
                        ),
                        NotCreatedLevel(
                            "navigation",
                            "ナビゲーション",
                            LevelReason.Accepted(
                                "ナビゲーションは列でないので翻訳器が翻訳不能として断り、値を束縛する分岐に入らない（src/QuickER.Runtime/CLAUDE.md「式の翻訳と NULL 補償」）"
                            )
                        ),
                        Level(
                            "column-to-column",
                            "列どうしの比べ（比べる相手が別の列）",
                            Predicate("int-column-greater-decimal-column"),
                            Predicate("string-column-not-contains-column")
                        ),
                        NotCreatedLevel(
                            "no-sql-column-type",
                            "[SqlColumnType] の無い列（手書きの [Column] のプロパティ）",
                            LevelReason.Pending(
                                BindingSlice,
                                "[SqlColumnType] の無い手書きの [Column] の列は述語の表と値の束縛の生成の表の図に無い（4XB2。翻訳器の変換の表の行 equals-object-unsealed-receiver-compares だけが持ち、照らす先に使える表の外）"
                            )
                        ),
                    ]
                ),
                new(
                    "comparison",
                    "比べ方",
                    "等値・順序・IN・否定・文字列一致のどれで答えが変わるか",
                    [
                        Level("equal", "等値", Bind("Comparison", "equal")),
                        Level("not-equal", "否定の等値", Bind("Comparison", "not-equal")),
                        Level(
                            "ordering",
                            "順序（<・>=・<=・>）",
                            Bind("Comparison", "less"),
                            Bind("Comparison", "greater-or-equal"),
                            Bind("Comparison", "less-or-equal"),
                            Bind("Comparison", "greater")
                        ),
                        Level("in", "IN", Bind("Comparison", "in")),
                        Level("not-in", "NOT IN", Bind("Comparison", "not-in")),
                        Level(
                            "string-match",
                            "文字列一致",
                            Predicate("varchar-contains-non-ascii-variable")
                        ),
                        Level(
                            "equals-method",
                            "Equals のメソッドの形（x.Col.Equals(v)・Equals(object)）",
                            Predicate("int-key-equals-object-long"),
                            Predicate("nullable-int-equals-object-int")
                        ),
                    ]
                ),
                new(
                    "query-path",
                    "クエリの経路",
                    "LinqQuery・ExecuteDelete・ExecuteUpdate・SaveChanges のどの経路で同じ値が束縛されるか",
                    [
                        Level("query", "LinqQuery", Bind("QueryPath", "query")),
                        Level(
                            "execute-delete",
                            "ExecuteDelete",
                            Bind("QueryPath", "execute-delete")
                        ),
                        Level(
                            "execute-update",
                            "ExecuteUpdate の WHERE",
                            Bind("QueryPath", "execute-update")
                        ),
                        NotCreatedLevel(
                            "save-changes",
                            "SaveChanges",
                            LevelReason.Accepted(
                                "SaveChanges は比べる値を束縛しない（書く値の束縛で、インターセプターも SaveChanges を変えない＝src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md「SQL Server のクエリのパラメータの型」）"
                            )
                        ),
                    ]
                ),
                new(
                    "condition-source",
                    "条件の出どころ",
                    "比べる条件を簡易 DSL の発行器が書くか、利用者が手で書いた LINQ かで、同じ分岐を通るか（発行器の条件は名前付きクエリの Query() の条件だけに出る）",
                    [
                        NotCreatedLevel(
                            "dsl-emitter",
                            "簡易 DSL の発行器が書く条件",
                            LevelReason.Pending(
                                BindingSlice,
                                "簡易 DSL の総当たり（DslConditionFuzzTests と Integration の NamedQueryDslConditionFuzz*）が発行器の条件を流すが、その単位は札の対象の表でないので照らす先にできない（決めること 13 の札の外の道）"
                            )
                        ),
                        Level(
                            "hand-written-linq",
                            "手で書いた LINQ の条件",
                            Bind("QueryPath", "query"),
                            Predicate("null-variable-equals")
                        ),
                    ]
                ),
                new(
                    "backend",
                    "実装先",
                    "QuickER 版・EF Core 版の 5 方言・インメモリ・リモートのどれが同じ分岐を持つか",
                    [],
                    LevelsFromTargets: true
                ),
            ],
            RuntimeTargets
        ),
        new(
            SyncPlan,
            "同期の計画（差分・選択・組み立て・評価）",
            [
                new(
                    "dialect-declaration",
                    "方言の宣言",
                    "直した分岐が読む方言の宣言ごとに、真の方言と偽の方言で答えが変わる水準はあるか",
                    [],
                    RequiresDeclarationCheck: true,
                    LevelsFromTargets: true
                ),
                new(
                    "step-origin",
                    "文の由来",
                    "選んだ項目・暗黙の外し直しと付け直し・再構築・外部キーの作り直し（列・参照アクション・親の表）のどの由来の文で同じ判定が要るか",
                    [
                        Level("selected", "選んだ項目の文", Shape("TypeChange", "ChildOnly")),
                        Level(
                            "implicit-fk",
                            "暗黙の外部キーの外し直しと付け直し",
                            Shape("ReferencingFks", "1")
                        ),
                        Level(
                            "implicit-pk",
                            "主キーの変更の外し直し",
                            Shape("PkChange", "Reorder")
                        ),
                        Level(
                            "implicit-unique",
                            "一意制約の外し直し",
                            Shape("TypeChange", "UniqueColumn")
                        ),
                        Level(
                            "collateral-fk",
                            "巻き添えの外部キーの作り直し",
                            Shape("CollateralFk", "AlterOtherForeignKey")
                        ),
                        Level(
                            "table-rebuild",
                            "テーブルの再構築",
                            Expect("plan-rebuild-alter-column-synthesizes-definition")
                        ),
                        Level(
                            "fk-alter-columns",
                            "外部キーの作り直し（列の違い）",
                            Fuzz("fk-key-kind-swap")
                        ),
                        Level(
                            "fk-alter-action",
                            "外部キーの作り直し（参照アクションの違い）",
                            Expect("realdb-fk-referential-action-change-selected-rebuilds")
                        ),
                        Level(
                            "fk-alter-parent",
                            "外部キーの作り直し（親の表の違い）",
                            Fuzz("fk-parent-retarget")
                        ),
                    ]
                ),
                new(
                    "data",
                    "データ",
                    "行あり・NULL・重複・親の無い値のどれで文が断られうるか",
                    [
                        Level("no-rows", "行 0 の表", Shape("TypeChange", "BothEndsKindChange")),
                        Level(
                            "distinct",
                            "値がどれも違う行",
                            Shape("UniqueColumnData", "Distinct")
                        ),
                        Level(
                            "partial-null-repeats",
                            "一部が NULL の重複",
                            Shape("UniqueColumnData", "NullRepeats"),
                            Fuzz("null-data-widened-unique")
                        ),
                        Level(
                            "composite-null",
                            "複合のキーの下の NULL",
                            Shape("UniqueColumnData", "CompositeNullRepeats"),
                            Shape("UniqueColumnData", "CompositePartialNull")
                        ),
                        Level("duplicate", "重複", Fuzz("duplicate-data")),
                        Level("null", "NULL", Fuzz("null-data")),
                        Level(
                            "orphan",
                            "親の無い値",
                            Shape("AddedForeignKey", "OrphanChild"),
                            Fuzz("orphan-fk-add")
                        ),
                        Level(
                            "longer-than-new-length",
                            "新しい長さより長い値",
                            Fuzz("shorten-below-data")
                        ),
                    ]
                ),
                new(
                    "referential-action",
                    "参照アクション",
                    "外部キーの ON DELETE / ON UPDATE（NO ACTION・CASCADE・SET NULL・SET DEFAULT）で判定が変わるか",
                    [
                        Level("no-action", "NO ACTION", Shape("ChildOnDelete", "NoAction")),
                        Level("cascade", "CASCADE", Shape("ChildOnDelete", "Cascade")),
                        Level("set-null", "SET NULL", Shape("ChildOnDelete", "SetNull")),
                        Level("set-default", "SET DEFAULT", Shape("ChildOnDelete", "SetDefault")),
                        Level(
                            "on-update",
                            "ON UPDATE の参照アクション",
                            Fuzz("set-default-not-null-child"),
                            LevelTarget.Row(CoverageRows, "coverage-sqlserver-fk-actions-Default")
                        ),
                    ]
                ),
                new(
                    "key-kind",
                    "キーの種類",
                    "参照先・変えるキーが主キーか一意制約か・主キーの宣言の形（複合・rowid の別名・DESC・WITHOUT ROWID）で判定が変わるか",
                    [
                        Level("primary-key", "主キー", Shape("ReferencedKey", "PrimaryKey")),
                        Level("unique", "一意制約", Shape("ReferencedKey", "Unique")),
                        Level("no-key", "キーなし", Shape("UniqueMultiplicity", "0")),
                        Level(
                            "composite",
                            "複合のキー",
                            Fuzz("composite-pk"),
                            Fuzz("multi-column-unique")
                        ),
                        Level(
                            "rowid-alias",
                            "rowid の別名の主キー",
                            Expect("realdb-sqlite-rowid-alias-key-move-without-null-commits")
                        ),
                        NotCreatedLevel(
                            "desc-key",
                            "DESC の主キー・一意制約",
                            LevelReason.Pending(
                                SqliteSlice,
                                "DESC を宣言したキーは生成器も期待の行も作らない（4 回目の効果測定で SQLite の主キーの宣言の形が漏れた道）"
                            )
                        ),
                        NotCreatedLevel(
                            "without-rowid",
                            "WITHOUT ROWID の表",
                            LevelReason.Pending(
                                SqliteSlice,
                                "WITHOUT ROWID の表は生成器も期待の行も作らない（4 回目の効果測定で SQLite の主キーの宣言の形が漏れた道）"
                            )
                        ),
                        NotCreatedLevel(
                            "unnamed-unique-twin",
                            "名前の無い一意制約の双子（列の並び違いを含む）",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "名前の無い一意制約の双子は生成器も期待の行も作らない（4PA1・4PC3。作らない形の宣言 duplicate-unique-column-sets の入力が広すぎる）"
                            )
                        ),
                    ]
                ),
                new(
                    "column-change",
                    "列の変更の種類",
                    "型の種類の変更・文字列の長さだけ・整数の幅・精度とスケール・NULL 許容だけ・列の削除のどれで判定が変わるか",
                    [
                        Level(
                            "type-kind",
                            "型の種類の変更",
                            Shape("TypeChange", "ChildKindChange"),
                            Shape("TypeChange", "BothEndsKindChange")
                        ),
                        Level(
                            "integer-width",
                            "整数の幅",
                            Shape("TypeChange", "DivergentEnds"),
                            Shape("ForeignKeyTypes", "Wider")
                        ),
                        Level(
                            "string-length",
                            "文字列の長さだけ",
                            Shape("TypeChange", "DivergentEndsStringLength"),
                            Shape("TypeChange", "DivergentEndsStringLengthAcrossPrefix"),
                            Shape("TypeChange", "DivergentEndsStringLengthInBand"),
                            Shape("TypeChange", "DivergentEndsStringLengthLatin1")
                        ),
                        Level(
                            "fixed-variable-swap",
                            "固定長と可変長の入れ替え",
                            Fuzz("type-fixed-variable-swap")
                        ),
                        Level(
                            "precision-scale",
                            "精度とスケール",
                            Fuzz("precision-decrease"),
                            Fuzz("type-decimal-scale-change")
                        ),
                        Level(
                            "nullability",
                            "NULL 許容だけ",
                            Shape("TypeChange", "ChildNullability")
                        ),
                        Level("not-null", "NOT NULL 化", Shape("TypeChange", "ChildNotNull")),
                        Level(
                            "drop-column",
                            "列の削除",
                            Fuzz("drop-pk-column-alone"),
                            Fuzz("drop-unique-member-alone")
                        ),
                        NotCreatedLevel(
                            "drop-column-read-by-generated",
                            "生成列が読む列の削除",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "生成列が読む列を消す形は生成器も期待の行も作らない（4 回目の効果測定の漏れた道で、列の削除の隣の形）"
                            )
                        ),
                        Level(
                            "type-spelling-only",
                            "宣言の型の綴りだけの変更（INT と INTEGER・同じ型の別の綴り）",
                            Expect("realdb-sqlite-rowid-alias-type-change-of-key-with-null-fails"),
                            Expect(
                                "plan-type-mismatch-equivalent-notation-uses-dialect-normalization"
                            )
                        ),
                    ]
                ),
                new(
                    "name-scope",
                    "名前の範囲",
                    "名前の重なりを判定する範囲（同じ表・同じスキーマの別の表・別のスキーマ・方言の名前の範囲）のどれで判定が変わるか",
                    [
                        Level(
                            "same-table",
                            "同じ表の中",
                            Expect(
                                "realdb-name-collision-fk-named-like-unique-on-other-column-of-same-table-default-selection"
                            )
                        ),
                        Level(
                            "other-table",
                            "同じスキーマの別の表",
                            Fuzz("fk-moved-to-other-child"),
                            Fuzz("unique-moved-to-other-table")
                        ),
                        Level(
                            "other-schema",
                            "別のスキーマの同じ名前の表",
                            Fuzz("other-schema-same-name")
                        ),
                        NotCreatedLevel(
                            "other-schema-named-constraint",
                            "別のスキーマの表の名前つきの制約",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "生成器の形 other-schema-same-name は名前つきの制約を持たない（4 回目の効果測定の 4PB2 の本当の抜け＝生成器の水準の不足）"
                            )
                        ),
                        Level(
                            "dialect-scope",
                            "方言の名前の範囲（ConstraintNameScope）",
                            Expect(
                                "realdb-name-collision-uq-moved-to-other-table-default-selection"
                            )
                        ),
                        Level(
                            "delimited-name",
                            "ドット・区切り文字を含む名前",
                            Expect(
                                "plan-arrange-fk-pair-set-with-delimiter-in-column-names-is-a-changed-definition"
                            ),
                            Fuzz("symbol-name")
                        ),
                    ]
                ),
            ],
            Dialects
        ),
        new(
            SyncEngine,
            "同期のエンジン（送信・適用・洗い替え・ローカルの変更の記録）",
            [
                new(
                    "statement",
                    "文の組み立て方",
                    "端末の書き込みがどの組み立て方（Repository の 1 行・グラフ保存・一括挿入・生の SQL・キーと blob を 1 つの文・1 つの文で複数行・Stream・記録させない書き込み）で来たときに同じ答えになるか",
                    [
                        Level(
                            "repository-row",
                            "Repository の 1 行の書き込み",
                            Recording("int-key-update")
                        ),
                        Level(
                            "graph-save",
                            "グラフ保存",
                            Recording("graph-save-insert-update-delete")
                        ),
                        Level(
                            "bulk-insert",
                            "一括挿入",
                            Recording("bulk-insert-records-each-row-with-blob-columns")
                        ),
                        Level("raw-sql", "生の SQL", Recording("raw-sql-insert-update-delete")),
                        Level(
                            "key-and-blob-in-one-statement",
                            "キーと blob を 1 つの文で書く",
                            Recording(
                                "primary-key-change-blob-to-new-key-key-and-blob-in-one-statement"
                            )
                        ),
                        Level(
                            "rows-in-one-statement",
                            "1 つの文で複数行",
                            Recording("primary-key-change-blob-two-rows-in-one-statement-key-only"),
                            Recording("delete-all-without-condition")
                        ),
                        Level(
                            "stream",
                            "Stream の書き込み",
                            Recording("stream-write-names-blob-column")
                        ),
                        Level(
                            "untracked",
                            "記録させない書き込み",
                            EngineFixed("untracked-write-holds-off-other-writers-until-commit")
                        ),
                        Level(
                            "inside-save-hook",
                            "Save フックの中の書き込み",
                            Recording("save-hook-blob-write")
                        ),
                    ]
                ),
                new(
                    "timing",
                    "操作の時点",
                    "端末・サーバーの書き込みが実行のどの時点（最初の同期の前・取得の後で適用の前・塊の間・サーバーへの書き込みの後で決着の前・洗い替えの取得の途中・降ろした後）に来たときに同じ答えになるか",
                    [
                        Level(
                            "before-first-sync",
                            "最初の同期の前",
                            EngineFixed(
                                "stateless-row-update-before-first-sync-is-reported-as-duplicate-on-server"
                            )
                        ),
                        Level(
                            "between-fetch-and-apply",
                            "取得の後で適用の前",
                            EngineFixed("chunk-row-gone-after-keys-stays-until-next-sync")
                        ),
                        Level(
                            "between-chunks",
                            "塊の間",
                            EngineFixed(
                                "chunk-unsent-edit-between-chunks-kept-then-serverwins-restores"
                            )
                        ),
                        Level(
                            "after-server-write-before-settle",
                            "サーバーへの書き込みの後で決着の前",
                            EngineFixed(
                                "failure-after-server-write-before-settle-is-reported-until-local-wins"
                            )
                        ),
                        Level(
                            "during-refresh-fetch",
                            "洗い替えの取得の途中",
                            EngineFixed(
                                "refresh-over-row-limit-with-change-written-during-fetch-is-refused"
                            )
                        ),
                        Level(
                            "after-download",
                            "降ろした後（降ろす前に読んだ実体）",
                            EngineFixed(
                                "stale-entity-saved-after-download-collect-reports-modified-on-server"
                            )
                        ),
                    ]
                ),
                new(
                    "intermediate-state",
                    "途中の状態",
                    "行や端末がどの途中の状態（未送信・写し待ちの blob・捨てた変更・保留した行・失敗した実行の後・残った適用中の印）にあるときに同じ答えになるか",
                    [
                        Level(
                            "unsent",
                            "未送信の行",
                            EngineFixed("pending-list-names-unsent-rows")
                        ),
                        Level(
                            "owed-blob",
                            "写し待ちの blob",
                            Recording(
                                "primary-key-change-owed-blob-to-new-key-carries-owed-from-old-key"
                            )
                        ),
                        Level(
                            "discarded",
                            "捨てた変更",
                            EngineFixed("pending-discard-delete-brings-row-back")
                        ),
                        Level(
                            "held",
                            "保留した行",
                            EngineFixed(
                                "apply-held-parent-present-locally-does-not-hold-its-children"
                            )
                        ),
                        Level(
                            "after-failed-run",
                            "失敗した実行の後",
                            EngineFixed(
                                "chunk-failure-between-chunks-keeps-first-chunk-and-next-sync-resumes"
                            )
                        ),
                        Level(
                            "applying-flag-left",
                            "残った適用中の印",
                            Guard("applying-flag-left-set-is-cleared-on-fast-path-open")
                        ),
                    ]
                ),
                new(
                    "transport",
                    "転送",
                    "直結・HTTP・実 SQL Server・HTTP × 実 SQL Server のどの転送で同じ答えになるか",
                    [],
                    LevelsFromTargets: true
                ),
                new(
                    "policy-mode",
                    "ポリシーとモード",
                    "どのポリシーとモード（Collect・ServerWins・LocalWins・後勝ち・洗い替え・送信だけと受信だけ）で同じ答えになるか",
                    [
                        Level(
                            "collect",
                            "Collect",
                            EngineFixed(
                                "chunk-stale-row-then-fetch-failure-then-device-edit-collect-reports-conflict"
                            )
                        ),
                        Level(
                            "server-wins",
                            "ServerWins",
                            EngineFixed(
                                "discard-update-by-serverwins-sync-kept-on-server-then-write-same-key-uploads"
                            )
                        ),
                        Level(
                            "local-wins",
                            "LocalWins",
                            EngineFixed(
                                "chunk-unsent-edit-between-chunks-kept-then-localwins-uploads"
                            )
                        ),
                        Level(
                            "last-write-wins",
                            "後勝ち",
                            Scenario("lww-duplicate-key-on-server-overwrites")
                        ),
                        Level(
                            "refresh",
                            "洗い替え",
                            EngineFixed("refresh-and-sync-leave-nothing-to-fetch-again")
                        ),
                        Level(
                            "one-way",
                            "送信だけ・受信だけ",
                            EngineFixed(
                                "pending-discard-row-unchanged-on-server-is-read-back-download-only"
                            ),
                            EngineFixed(
                                "pending-discard-row-unchanged-on-server-is-read-back-upload-only"
                            )
                        ),
                    ]
                ),
                new(
                    "table-shape",
                    "表の形",
                    "どの表の形（整数・文字列・日時・値オブジェクトのキー・除外した無制限バイナリ列・版なし・自己参照・表どうしの循環）で同じ答えになるか",
                    [
                        Level("int-key", "整数のキー", Recording("int-key-insert")),
                        Level("text-key", "文字列のキー", Recording("text-key-versionless-insert")),
                        Level("datetime-key", "日時のキー", Recording("datetime-key-insert")),
                        Level(
                            "value-object-key",
                            "値オブジェクトのキー",
                            Recording("value-object-key-insert")
                        ),
                        Level(
                            "blob-columns",
                            "除外した無制限バイナリ列",
                            Recording("blob-table-insert-names-all-blob-columns")
                        ),
                        Level(
                            "versionless",
                            "版なしの表",
                            Recording("versionless-child-insert-and-delete")
                        ),
                        Level("self-reference", "自己参照", Scenario("12-selfref-propagation")),
                        Level(
                            "cross-table-cycle",
                            "表どうしの循環",
                            Scenario("cycle-pin-to-new-item-uploads-in-rounds")
                        ),
                    ]
                ),
            ],
            SyncTransports
        ),
        new(
            SqliteJudgment,
            "SQLite の判定（取込と同期の原文・計画の段のビュー・トリガー・索引・DB の外の物）",
            [
                new(
                    "object-kind",
                    "物の種類",
                    "判定がどの物（表・ビュー・トリガー・索引・式の索引・部分索引・生成列・UPSERT の的のキー）を相手にするときに同じ答えになるか",
                    [
                        Level(
                            "table",
                            "表の原文",
                            Expect("realdb-schema-text-table-pragma-is-not-run")
                        ),
                        Level(
                            "view",
                            "ビュー",
                            Expect("realdb-grid-uncopyable-column-collation-view-add-column")
                        ),
                        Level(
                            "trigger",
                            "トリガー",
                            Expect("realdb-grid-uncopyable-column-collation-trigger-add-column")
                        ),
                        Level(
                            "index",
                            "索引",
                            Expect("realdb-grid-uncopyable-column-collation-plain-index-add-column")
                        ),
                        Level(
                            "expression-index",
                            "式の索引",
                            Expect(
                                "realdb-grid-uncopyable-column-collation-expression-index-add-column"
                            )
                        ),
                        Level(
                            "partial-index",
                            "部分索引",
                            Expect(
                                "realdb-grid-uncopyable-column-collation-partial-index-add-column"
                            )
                        ),
                        Level(
                            "generated-column",
                            "生成列",
                            Expect(
                                "realdb-external-function-virtual-generated-column-rebuild-is-excluded"
                            )
                        ),
                        Level(
                            "upsert-target",
                            "UPSERT の的のキー",
                            Expect("realdb-trigger-upsert-target-dropped-by-same-sync-rolls-back")
                        ),
                    ]
                ),
                new(
                    "copyability",
                    "写せるか",
                    "表の原文をスキーマの写しへ写せるか（写せる・列の COLLATE・CHECK・生成列が DB の外の物を使う）で同じ答えになるか",
                    [
                        Level(
                            "copyable",
                            "写せる",
                            Expect("realdb-view-select-star-drop-column-is-not-named")
                        ),
                        Level(
                            "column-collation",
                            "列の COLLATE が DB の外",
                            Expect("realdb-grid-uncopyable-column-collation-plain-index-add-column")
                        ),
                        Level(
                            "check-function",
                            "CHECK が DB の外の関数",
                            Expect("realdb-grid-uncopyable-check-function-plain-index-add-column")
                        ),
                        Level(
                            "stored-generated-function",
                            "格納の生成列が DB の外の関数",
                            Expect(
                                "realdb-grid-uncopyable-stored-generated-function-plain-index-add-column"
                            )
                        ),
                        Level(
                            "index-collation",
                            "索引が DB の外の照合順序",
                            Expect("realdb-external-collation-index-blocks-other-table-rebuild")
                        ),
                    ]
                ),
                new(
                    "name-form",
                    "名前の形",
                    "依存の物が読む列・表の名前の形（そのまま・前後の空白・大文字小文字だけ違う双子・ASCII の外）で同じ答えになるか",
                    [
                        Level(
                            "plain",
                            "そのままの名前",
                            Expect("realdb-grid-uncopyable-column-collation-view-add-column")
                        ),
                        Level(
                            "padded",
                            "前後に空白",
                            Expect(
                                "realdb-grid-name-form-padded-column-view-add-column-is-not-named"
                            )
                        ),
                        Level(
                            "case-twin",
                            "大文字小文字だけ違う双子",
                            Expect(
                                "realdb-grid-name-form-case-twin-discarded-view-add-column-is-not-named"
                            ),
                            Expect(
                                "realdb-grid-name-form-case-twin-kept-view-add-column-is-not-named"
                            )
                        ),
                        Level(
                            "non-ascii",
                            "ASCII の外",
                            Expect(
                                "realdb-grid-name-form-non-ascii-column-view-add-column-is-not-named"
                            )
                        ),
                        Level(
                            "non-ascii-case-twin-object-name",
                            "表名・索引名の ASCII の外の大文字小文字だけ違う双子（依存の物が読む列の名前の双子は case-twin の水準で、この水準は表と索引の名前の双子）",
                            Expect(
                                "realdb-grid-case-twin-table-trigger-writes-dropped-table-drop-table-is-named"
                            )
                        ),
                    ]
                ),
                new(
                    "change",
                    "変更の種類",
                    "依存の物の判定を動かす同期の変更（列の追加・読む列の削除・ほかの列の削除・ほかの列の型の変更・表の削除・表をまたぐ補う変更）のどれで同じ答えになるか",
                    [
                        Level(
                            "add-column",
                            "列の追加",
                            Expect("realdb-grid-uncopyable-column-collation-plain-index-add-column")
                        ),
                        Level(
                            "drop-read-column",
                            "読む列の削除",
                            Expect(
                                "realdb-grid-uncopyable-column-collation-plain-index-drop-read-column"
                            )
                        ),
                        Level(
                            "drop-other-column",
                            "ほかの列の削除",
                            Expect(
                                "realdb-grid-uncopyable-column-collation-plain-index-drop-other-column"
                            )
                        ),
                        Level(
                            "type-change-other-column",
                            "ほかの列の型の変更",
                            Expect(
                                "realdb-grid-upsert-key-nocase-unique-target-with-collate-type-change-other-column-rolls-back"
                            )
                        ),
                        Level(
                            "drop-table",
                            "表の削除",
                            Expect(
                                "realdb-grid-case-twin-table-trigger-writes-dropped-table-drop-table-is-named"
                            )
                        ),
                        Level(
                            "compensating-across-tables",
                            "表をまたいで補う変更",
                            Expect(
                                "realdb-view-compensating-change-across-tables-is-not-named-for-unrelated-break"
                            )
                        ),
                    ]
                ),
                new(
                    "timing",
                    "操作の時点",
                    "依存の物が読むキー・表をいつ作るか（同期の前から在る・同じ同期のキーの変更で作る・同じ同期で消える）で同じ答えになるか",
                    [
                        Level(
                            "existing-before-sync",
                            "同期の前から在る",
                            Expect(
                                "realdb-grid-upsert-key-nocase-unique-target-with-collate-add-column-is-not-named"
                            )
                        ),
                        Level(
                            "made-by-same-sync",
                            "同じ同期のキーの変更で作る",
                            Expect("realdb-trigger-upsert-target-dropped-by-same-sync-rolls-back")
                        ),
                        Level(
                            "dropped-in-same-sync",
                            "同じ同期で消える",
                            Expect(
                                "realdb-external-collation-index-table-dropped-in-same-sync-still-blocks"
                            )
                        ),
                    ]
                ),
                new(
                    "trailing-statement",
                    "後ろに続く文",
                    "DB の定義の原文の後ろにどの文（無い・ATTACH・VACUUM INTO・ほかの表の DROP・INSERT・UPDATE・PRAGMA・閉じないコメント）が続くときに同じ答えになるか",
                    [
                        Level(
                            "none",
                            "無い（正規の原文）",
                            Expect(
                                "realdb-schema-text-legitimate-table-literal-quoted-identifier-and-comments-with-semicolons-is-run"
                            )
                        ),
                        Level(
                            "attach",
                            "ATTACH",
                            Expect("realdb-schema-text-table-attach-new-file-is-not-run")
                        ),
                        Level(
                            "vacuum-into",
                            "VACUUM INTO",
                            Expect("realdb-schema-text-table-vacuum-into-is-not-run")
                        ),
                        Level(
                            "write-other-table",
                            "ほかの表の DROP・INSERT・UPDATE",
                            Expect("realdb-schema-text-table-drop-other-table-is-not-run"),
                            Expect("realdb-schema-text-table-insert-other-table-is-not-run")
                        ),
                        Level(
                            "pragma",
                            "PRAGMA",
                            Expect("realdb-schema-text-table-pragma-is-not-run")
                        ),
                        Level(
                            "open-comment",
                            "閉じないコメント",
                            Expect("realdb-schema-text-table-open-block-comment-is-not-run")
                        ),
                    ]
                ),
                new(
                    "key-collation",
                    "キーの照合順序と種類",
                    "UPSERT の的のキーの照合順序（NOCASE・RTRIM）とキーの種類（主キー・一意制約・一意索引・部分一意索引）と的の COLLATE の有無で同じ答えになるか",
                    [
                        Level(
                            "primary-key",
                            "主キー",
                            Expect(
                                "realdb-grid-upsert-key-nocase-primary-key-target-with-collate-add-column-is-not-named"
                            )
                        ),
                        Level(
                            "unique",
                            "一意制約",
                            Expect(
                                "realdb-grid-upsert-key-nocase-unique-target-with-collate-add-column-is-not-named"
                            )
                        ),
                        Level(
                            "unique-index",
                            "一意索引",
                            Expect(
                                "realdb-grid-upsert-key-nocase-unique-index-target-with-collate-add-column-is-not-named"
                            )
                        ),
                        Level(
                            "partial-unique-index",
                            "部分一意索引",
                            Expect(
                                "realdb-grid-upsert-key-nocase-partial-unique-index-target-with-collate-add-column-is-not-named"
                            )
                        ),
                        Level(
                            "rtrim",
                            "RTRIM の照合順序",
                            Expect(
                                "realdb-grid-upsert-key-rtrim-unique-target-with-collate-add-column-is-not-named"
                            )
                        ),
                        Level(
                            "without-target-collate",
                            "的の COLLATE なし",
                            Expect(
                                "realdb-grid-upsert-key-nocase-unique-target-without-collate-add-column-is-not-named"
                            )
                        ),
                    ]
                ),
            ],
            ["sqlite"]
        ),
    ];

    /// <summary>台帳の項目</summary>
    public static IReadOnlyList<BranchAxisItem> Items { get; } =
    [
        // 修正 AH（f6fa8c66）の前寄せ：外部キーの両端を別々の型へ変え（子は互換の範囲で広げ、親は互換でない型へ）、表 d の外部キーを
        // 作り直す。同期後の両端で「必ず断られる」と判定して、先頭の位置では通る子の変更を前寄せしていた（P5-2 の本番 PA1・Oracle）。
        // 配線の確かめのための結び済み・修正済みの項目（MySQL の隣の枝は PE1）
        new(
            "ah-move-first",
            "前寄せが先頭の位置で通る子の変更を移し、断られる親の変更を元の位置に残して、先に外した外部キーが消えたまま残った（修正 AH・Oracle）",
            SyncPlan,
            BranchAxisStatus.BoundFixed,
            Plan: null,
            new BranchBinding(
                ShapeTable,
                [
                    new("TypeChange", "DivergentEnds"),
                    new("ReferencingFks", "1"),
                    new("CollateralFk", "AlterOtherForeignKey"),
                ],
                "ah-move-first-divergent-ends",
                ["oracle"],
                "moved-first-plan",
                []
            ),
            "`SyncPlan/ShapeRows`（静的な規則 M1）",
            [
                AxisAnswer.Range(
                    "dialect-declaration",
                    Reads(
                        "SyncDialectCapabilities.TransactionalDdl",
                        "偽の方言（MySQL・Oracle）だけが前寄せを持ち、真の方言の計画に前寄せは無い",
                        ShapeRequired("ah-move-first-divergent-ends")
                    ),
                    Reads(
                        "SyncDialectCapabilities.AlterColumnRequiresForeignKeyRebuild",
                        "偽の Oracle は外部キーを外さずに列を変えるので両端の型で判定し、真の MySQL は外し直すので判定が変わる（MySQL の文字列の長さだけの変更は項目 pe1）",
                        ShapeRequired("ah-move-first-divergent-ends")
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    In("selected", "collateral-fk"),
                    [
                        Out(
                            "implicit-fk",
                            Accept(
                                "前寄せの型の判定は選んだ列の変更を移すかだけを決め、暗黙の外部キーの付け直しは前寄せの組の外（項目 pe1 が受ける）"
                            )
                        ),
                        Out(
                            "implicit-pk",
                            Accept(
                                "主キーの変更の外し直しは前寄せの型の判定を通らない（前寄せは列の変更とキーの削除だけを移す）"
                            )
                        ),
                        Out(
                            "implicit-unique",
                            Accept(
                                "一意制約の外し直しの前寄せは修正 AH2 のキーの削除の組で、型の判定の分岐と別"
                            )
                        ),
                        Out(
                            "table-rebuild",
                            Accept(
                                "再構築の方言（SQLite）は前寄せを持たない（DDL がトランザクションの中で流れる）"
                            )
                        ),
                        Out(
                            "fk-alter-columns",
                            Accept(
                                "外部キーの列の違いの作り直しは前寄せの型の判定を読まない（巻き添えの作り直しの形は collateral-fk）"
                            )
                        ),
                        Out(
                            "fk-alter-action",
                            Accept(
                                "参照アクションの違いは表 d の外部キーを作り直させる手段で、collateral-fk の水準と同じ文になる"
                            )
                        ),
                        Out(
                            "fk-alter-parent",
                            Accept(
                                "親の表の付け替えは前寄せの型の判定を読まない（型の食い違いの除外が受ける）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "data",
                    "前寄せの型の判定は列の型だけを読み行の値を読まない（既存の行で断られる文は項目 pa1 の領域）"
                ),
                AxisAnswer.Irrelevant(
                    "referential-action",
                    "参照アクションは表 d の外部キーを作り直させる手段で、前寄せの型の判定は参照アクションを読まない"
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    In("primary-key", "unique"),
                    [
                        Out(
                            "unnamed-unique-twin",
                            Accept(
                                "前寄せの型の判定は一意制約の身元を読まず、名前の無い双子でも判定が変わらない"
                            )
                        ),
                        Out(
                            "no-key",
                            Accept(
                                "前寄せの型の判定は外部キーの組の型を読み、参照先のキーが無い形は外部キーを作れない"
                            )
                        ),
                        Out(
                            "composite",
                            Accept(
                                "形の行の親の主キーは (id, k) の複合で、primary-key の水準が複合のキーを含む"
                            )
                        ),
                        Out(
                            "rowid-alias",
                            Accept("rowid の別名は SQLite だけの形で、SQLite は前寄せを持たない")
                        ),
                        Out(
                            "desc-key",
                            Accept("DESC の宣言は SQLite の取込の形で、SQLite は前寄せを持たない")
                        ),
                        Out(
                            "without-rowid",
                            Accept("WITHOUT ROWID は SQLite だけの形で、SQLite は前寄せを持たない")
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-change",
                    In("integer-width", "type-kind"),
                    [
                        Out(
                            "type-spelling-only",
                            Accept(
                                "綴りだけの変更は AreSameType で同じ型とみなし、前寄せの型の判定に入らない"
                            )
                        ),
                        Out(
                            "string-length",
                            Accept(
                                "文字列の長さだけの変更は外し直しの方言（MySQL）の腕で、項目 pe1 が受ける（Oracle は外部キーを外さずに伸ばす変更を受ける）"
                            )
                        ),
                        Out(
                            "fixed-variable-swap",
                            Accept(
                                "固定長と可変長の入れ替えは前寄せの組の型の判定で互換でない型への変更の一つで、type-kind の水準が同じ腕を通る"
                            )
                        ),
                        Out(
                            "precision-scale",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "外部キーの両端の小数の精度とスケールの変更は形の行に無い（4 回目の効果測定の 4PE2＝Oracle の小数の精度の変更を作らなかった）"
                            )
                        ),
                        Out(
                            "nullability",
                            Accept(
                                "NULL 許容だけの変更は型の食い違いに数えない（IsMismatchedUnacceptedPair）ので前寄せの型の判定に入らない"
                            )
                        ),
                        Out(
                            "not-null",
                            Accept(
                                "NOT NULL 化の前寄せは SET NULL の子の列の腕（R11・MySQL）で、型の判定の分岐と別"
                            )
                        ),
                        Out(
                            "drop-column",
                            Accept(
                                "列の削除は前寄せの型の判定を通らない（キーの削除の組は修正 AH2）"
                            )
                        ),
                        Out(
                            "drop-column-read-by-generated",
                            Accept("生成列が読む列の削除は前寄せの型の判定を通らない")
                        ),
                    ],
                    with: [new("ReferencingFks", "1")]
                ),
                AxisAnswer.Irrelevant(
                    "name-scope",
                    "前寄せの型の判定は制約の名前を読まない（名前の重なりは選択の除外の規則が受ける）"
                ),
            ],
            FixedIn: null
        ),
        // ---- 3 回目の効果測定（2026-11-26・quicker-notes の reviews/review-measure3-2026-11-26.md）の直し残し。再現パッチは
        // reviews/review-measure3-repro/ ----
        BoundFixed(
            "pa1",
            "Oracle の HoldsInLiveRows が、NULL 許容の列の live の一意制約を含む複合の一意制約を「既存の行で断られない」と証明し、追加が ORA-02299 で断られたとき前後で外した外部キーが名指しされずに消える（修正 G1a の直し残し・再現は v4-plan-ab-repro.patch）",
            new BranchBinding(
                ShapeTable,
                [
                    new("ExplicitOp", "WidenUnique"),
                    new("UniqueColumnData", "NullRepeats"),
                    new("UniqueMultiplicity", "1"),
                    new("CollateralFk", "AlterOtherForeignKey"),
                ],
                "pa1-widen-unique-over-null-rows",
                ["oracle"],
                "row-dependent-named-widened-unique",
                [
                    new(
                        "sqlserver",
                        "SQL Server は一意制約の列の NULL どうしを重なりとみなし、u の一意制約の下に NULL を 2 行持てない（2 行目の INSERT で断る）",
                        "SyncPlanFuzzDialect.UniqueAllowsRepeatedNull"
                    ),
                ]
            ),
            "`SyncPlan/ShapeRows`（静的な規則 R10・D9）",
            AxisAnswer.Range(
                "dialect-declaration",
                Decl(
                    "SyncDialectCapabilities.UniqueConstraintComparesPartiallyNullKeys",
                    "2026-11-26 の実測で Oracle が真（ORA-02299）、PostgreSQL・MySQL・SQLite は偽（受ける）。判定役は測った事実 SyncPlanFuzzDialect.UniqueComparesPartiallyNullKeys を読み、製品の宣言を読まない"
                ),
                Reads(
                    "SyncDialectCapabilities.TransactionalDdl",
                    "偽の方言（MySQL・Oracle）だけで、断られた追加の前に外した制約が消えたまま残る（D9 が宣言を読む）",
                    ShapeRequired("pa1-widen-unique-over-null-rows")
                )
            ),
            AxisAnswer.Cross(
                "step-origin",
                In("selected", "collateral-fk", "implicit-pk"),
                [
                    Out(
                        "implicit-fk",
                        Accept(
                            "断られうる文の証明は選んだ一意制約の追加の前後で外す制約を数え、暗黙の外部キーの付け直しは collateral-fk と同じ文で受ける"
                        )
                    ),
                    Out(
                        "implicit-unique",
                        Accept(
                            "一意制約の外し直しは一意制約を足す文の証明を通らない（足す側の証明だけが対象）"
                        )
                    ),
                    Out(
                        "table-rebuild",
                        Accept(
                            "再構築の方言（SQLite）は既存の行で断られうる文の名指しを持たない（DDL がトランザクションの中で流れる）"
                        )
                    ),
                    Out(
                        "fk-alter-columns",
                        Accept("外部キーの列の違いの作り直しは一意制約の追加の証明を読まない")
                    ),
                    Out(
                        "fk-alter-action",
                        Accept(
                            "参照アクションの違いは表 d の外部キーを作り直させる手段で、collateral-fk の水準と同じ文になる"
                        )
                    ),
                    Out(
                        "fk-alter-parent",
                        Accept("親の表の付け替えは一意制約の追加の証明を読まない")
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "data",
                In("distinct", "partial-null-repeats", "composite-null", "no-rows"),
                [
                    Out(
                        "duplicate",
                        Accept(
                            "値の重複そのものは証明に使わない live のキーが無い形で、名指しの対照は生成器の duplicate-data の水準が持つ"
                        )
                    ),
                    Out(
                        "null",
                        Accept("NULL だけの形は一意制約の追加でなく NOT NULL 化の証明で、別の腕")
                    ),
                    Out(
                        "orphan",
                        Accept("親の無い値は外部キーの追加の腕で、一意制約の追加の証明を通らない")
                    ),
                    Out(
                        "longer-than-new-length",
                        Accept("長さの縮小は列の変更の腕で、一意制約の追加の証明を通らない")
                    ),
                ]
            ),
            AxisAnswer.Irrelevant(
                "referential-action",
                "参照アクションは巻き添えの外部キーを作り直させる手段で、断られうる文の証明は参照アクションを読まない"
            ),
            AxisAnswer.Cross(
                "key-kind",
                In("unique", "no-key", "primary-key", "composite"),
                [
                    Out(
                        "unnamed-unique-twin",
                        Accept(
                            "断られうる文の証明は含む側のキーの列集合で比べ、名前の無い双子の身元を読まない"
                        )
                    ),
                    Out(
                        "rowid-alias",
                        Accept(
                            "rowid の別名は SQLite だけの形で、SQLite は断られうる文の名指しを持たない"
                        )
                    ),
                    Out(
                        "desc-key",
                        Accept(
                            "DESC の宣言は SQLite の取込の形で、SQLite は断られうる文の名指しを持たない"
                        )
                    ),
                    Out(
                        "without-rowid",
                        Accept(
                            "WITHOUT ROWID は SQLite だけの形で、SQLite は断られうる文の名指しを持たない"
                        )
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "column-change",
                In("nullability", "integer-width"),
                [
                    Out(
                        "type-spelling-only",
                        Accept("綴りだけの変更は一意制約の追加の証明を変えない")
                    ),
                    Out(
                        "type-kind",
                        Accept(
                            "断られうる文の証明は含む側のキーの構成列の NULL 許容を読み、同じ計画の型の種類の変更は証明を変えない"
                        )
                    ),
                    Out(
                        "string-length",
                        Accept("文字列の長さの変更は一意制約の追加の証明を変えない")
                    ),
                    Out(
                        "fixed-variable-swap",
                        Accept("固定長と可変長の入れ替えは一意制約の追加の証明を変えない")
                    ),
                    Out(
                        "precision-scale",
                        Accept("精度とスケールの変更は一意制約の追加の証明を変えない")
                    ),
                    Out(
                        "not-null",
                        Accept(
                            "NOT NULL 化は既存の行で断られうる別の文で、名指しの形は期待の行 plan-row-dependent-change-pk-onto-all-nullable-unique-names-only-not-null"
                        )
                    ),
                    Out("drop-column", Accept("列の削除は一意制約の追加の証明を通らない")),
                    Out(
                        "drop-column-read-by-generated",
                        Accept("生成列が読む列の削除は一意制約の追加の証明を通らない")
                    ),
                ]
            ),
            AxisAnswer.Irrelevant(
                "name-scope",
                "断られうる文の証明は制約の列集合で比べ、名前を読まない"
            )
        ),
        BoundFixed(
            "pe1",
            "MySQL の前寄せ（AlterColumnRefusal）が外部キー単位の同期後の両端で「必ず断られる」と判定し、MySQL が受ける子の端の文字列の長さだけの変更を前寄せする。断られる親の変更が後ろに残り、その間に外した別の外部キーが名指しされずに消える（修正 AH の直し残し・再現は v5-plan-cde-repro.patch）",
            new BranchBinding(
                ShapeTable,
                [
                    new("TypeChange", "DivergentEndsStringLength"),
                    new("ReferencingFks", "1"),
                    new("CollateralFk", "AlterOtherForeignKey"),
                ],
                "pe1-divergent-ends-string-length",
                ["mysql"],
                "moved-first-parent-change",
                []
            ),
            "`SyncPlan/ShapeRows`（静的な規則 M1・D9・R2）",
            AxisAnswer.Range(
                "dialect-declaration",
                Decl(
                    "SyncDialectCapabilities.ForeignKeyColumnWidening",
                    "2026-11-26 の実測で MySQL は長さの頭のバイト数が変わらないときだけ受け（WithinLengthPrefix）、SQL Server は断り（Refused）、PostgreSQL・Oracle は受ける（Accepted）。判定役 R2 は測った事実 SyncPlanFuzzDialect.AcceptsForeignKeyColumnChangeInPlace を読み、製品の宣言を読まない"
                ),
                Reads(
                    "SyncDialectCapabilities.AlterColumnRequiresForeignKeyRebuild",
                    "真の方言（SQL Server・MySQL）は外部キー単位の同期後の両端で判定し、偽の方言（Oracle・PostgreSQL・SQLite）は組の相手の端の今の型で判定する（修正 AH は偽の側だけを直した）",
                    ShapeRequired("pe1-divergent-ends-string-length")
                ),
                Reads(
                    "SyncDialectCapabilities.TransactionalDdl",
                    "偽の方言（MySQL・Oracle）だけが前寄せする",
                    ShapeRequired("pe1-divergent-ends-string-length")
                )
            ),
            AxisAnswer.Cross(
                "step-origin",
                In("selected", "implicit-fk", "collateral-fk"),
                [
                    Out(
                        "implicit-pk",
                        Accept(
                            "主キーの変更の外し直しは前寄せの型の判定を通らない（前寄せは列の変更とキーの削除だけを移す）"
                        )
                    ),
                    Out(
                        "implicit-unique",
                        Accept(
                            "一意制約の外し直しの前寄せは修正 AH2 のキーの削除の組で、型の判定の分岐と別"
                        )
                    ),
                    Out(
                        "table-rebuild",
                        Accept(
                            "再構築の方言（SQLite）は前寄せを持たない（DDL がトランザクションの中で流れる）"
                        )
                    ),
                    Out(
                        "fk-alter-columns",
                        Accept(
                            "外部キーの列の違いの作り直しは前寄せの型の判定を読まない（巻き添えの作り直しの形は collateral-fk）"
                        )
                    ),
                    Out(
                        "fk-alter-action",
                        Accept(
                            "参照アクションの違いは表 d の外部キーを作り直させる手段で、collateral-fk の水準と同じ文になる"
                        )
                    ),
                    Out(
                        "fk-alter-parent",
                        Accept(
                            "親の表の付け替えは前寄せの型の判定を読まない（型の食い違いの除外が受ける）"
                        )
                    ),
                ]
            ),
            AxisAnswer.Irrelevant(
                "data",
                "前寄せの型の判定は列の型だけを読み行の値を読まない（実測でも行の有無で結果は変わらなかった。既存の行で断られる文は項目 pa1 の領域）"
            ),
            AxisAnswer.Irrelevant(
                "referential-action",
                "参照アクションは巻き添えの外部キーを作り直させる手段で、前寄せの型の判定は参照アクションを読まない"
            ),
            AxisAnswer.Cross(
                "key-kind",
                In("primary-key", "unique"),
                [
                    Out(
                        "unnamed-unique-twin",
                        Accept(
                            "前寄せの型の判定は一意制約の身元を読まず、名前の無い双子でも判定が変わらない"
                        )
                    ),
                    Out(
                        "no-key",
                        Accept(
                            "前寄せの型の判定は外部キーの組の型を読み、参照先のキーが無い形は外部キーを作れない"
                        )
                    ),
                    Out(
                        "composite",
                        Accept(
                            "形の行の親の主キーは (id, k) の複合で、primary-key の水準が複合のキーを含む"
                        )
                    ),
                    Out(
                        "rowid-alias",
                        Accept("rowid の別名は SQLite だけの形で、SQLite は前寄せを持たない")
                    ),
                    Out(
                        "desc-key",
                        Accept("DESC の宣言は SQLite の取込の形で、SQLite は前寄せを持たない")
                    ),
                    Out(
                        "without-rowid",
                        Accept("WITHOUT ROWID は SQLite だけの形で、SQLite は前寄せを持たない")
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "column-change",
                In("integer-width", "string-length"),
                [
                    Out(
                        "type-spelling-only",
                        Accept(
                            "綴りだけの変更は AreSameType で同じ型とみなし、前寄せの型の判定に入らない"
                        )
                    ),
                    Out(
                        "type-kind",
                        Accept(
                            "型の種類の変更は外し直しの方言のどちらでも必ず断られる文で、前寄せの受ける・断るの判定を変えない"
                        )
                    ),
                    Out(
                        "fixed-variable-swap",
                        Accept(
                            "固定長と可変長の入れ替えは文字集合の変更と同じく必ず断られる文に数える（保守側）"
                        )
                    ),
                    Out(
                        "precision-scale",
                        LevelReason.Pending(
                            SyncPlanSlice,
                            "外部キーの両端の小数の精度とスケールの変更は形の行に無い（4 回目の効果測定の 4PE2 と同じ漏れた道）"
                        )
                    ),
                    Out(
                        "nullability",
                        Accept(
                            "NULL 許容だけの変更は型の食い違いに数えない（IsMismatchedUnacceptedPair）ので前寄せの型の判定に入らない"
                        )
                    ),
                    Out(
                        "not-null",
                        Accept(
                            "NOT NULL 化の前寄せは SET NULL の子の列の腕（R11・MySQL）で、型の判定の分岐と別"
                        )
                    ),
                    Out(
                        "drop-column",
                        Accept("列の削除は前寄せの型の判定を通らない（キーの削除の組は修正 AH2）")
                    ),
                    Out(
                        "drop-column-read-by-generated",
                        Accept("生成列が読む列の削除は前寄せの型の判定を通らない")
                    ),
                ],
                with: [new("ReferencingFks", "1")]
            ),
            AxisAnswer.Irrelevant(
                "name-scope",
                "前寄せの型の判定は制約の名前を読まない（名前の重なりは選択の除外の規則が受ける）"
            )
        ),
        BoundFixed(
            "pe3",
            "SQL Server で、live の SET DEFAULT の外部キーの子の列（NULL 許容・DEFAULT なし）を NOT NULL にすると、暗黙の付け直しが Msg 1760 で断られるのに警告が出ない（区切り EL の直し残し＝規則は選んだ外部キーの追加だけを見る・再現は v5-plan-cde-repro.patch）",
            new BranchBinding(
                ShapeTable,
                [new("TypeChange", "ChildNotNull"), new("ChildOnDelete", "SetDefault")],
                "pe3-live-set-default-child-not-null",
                ["sqlserver"],
                "set-default-readd-warned",
                [
                    new(
                        "mysql",
                        "MySQL は SET DEFAULT の外部キーを作らない（製品は実効値へ畳む）",
                        "SyncDialectCapabilities.SupportsSetDefaultAction"
                    ),
                    new(
                        "oracle",
                        "Oracle は SET DEFAULT の外部キーを作らない（製品は実効値へ畳む）",
                        "SyncDialectCapabilities.SupportsSetDefaultAction"
                    ),
                ]
            ),
            "`SyncPlan/ShapeRows`（静的な規則 R13）",
            AxisAnswer.Range(
                "dialect-declaration",
                Decl(
                    "SyncDialectCapabilities.SetDefaultRequiresColumnDefault",
                    "真の SQL Server だけが付け直しを Msg 1760 で断り（2026-11-26 の実測。列に DEFAULT 制約があれば受ける）、偽の PostgreSQL・SQLite は作る。判定役 R13 は測った事実 SyncPlanFuzzDialect.RefusesSetDefaultOnNotNullColumnWithoutDefault を読む"
                ),
                Reads(
                    "SyncDialectCapabilities.SupportsSetDefaultAction",
                    "偽の方言（MySQL・Oracle）は SET DEFAULT を作らないので、この形が出ない（判定役は実効の参照アクションを製品の EffectiveOnDelete で読む）",
                    ShapeRequired("pe3-live-set-default-child-not-null")
                )
            ),
            AxisAnswer.Cross(
                "step-origin",
                In("selected", "implicit-fk", "implicit-pk"),
                [
                    Out(
                        "implicit-unique",
                        Accept("一意制約の外し直しは外部キーの付け直しの警告の腕を通らない")
                    ),
                    Out(
                        "collateral-fk",
                        Accept(
                            "巻き添えの作り直しは CASCADE への変更で、SET DEFAULT の付け直しにならない"
                        )
                    ),
                    Out(
                        "table-rebuild",
                        Accept(
                            "再構築の方言（SQLite）は SET DEFAULT の列の既定値を要らない（SetDefaultRequiresColumnDefault が偽）"
                        )
                    ),
                    Out(
                        "fk-alter-columns",
                        Accept(
                            "外部キーの列の違いの作り直しは選んだ外部キーの追加の腕と同じ警告を通る（selected の水準）"
                        )
                    ),
                    Out(
                        "fk-alter-action",
                        Accept(
                            "参照アクションを SET DEFAULT へ変える作り直しは選んだ外部キーの追加の腕と同じ警告を通る（selected の水準）"
                        )
                    ),
                    Out(
                        "fk-alter-parent",
                        Accept(
                            "親の表の付け替えは選んだ外部キーの追加の腕と同じ警告を通る（selected の水準）"
                        )
                    ),
                ]
            ),
            AxisAnswer.Irrelevant(
                "data",
                "Msg 1760 は外部キーを作る時点の宣言の検査で、行の値に依らずに断られる（実測でも行の有無で結果は変わらなかった）"
            ),
            AxisAnswer.Cross(
                "referential-action",
                In("set-default", "no-action", "set-null", "cascade", "on-update"),
                []
            ),
            AxisAnswer.Cross(
                "key-kind",
                In("primary-key", "unique"),
                [
                    Out(
                        "unnamed-unique-twin",
                        Accept(
                            "SET DEFAULT の警告は子の列の NULL 許容と既定値だけを読み、一意制約を読まない"
                        )
                    ),
                    Out(
                        "no-key",
                        Accept(
                            "外部キーの付け直しは参照先のキーを要り、キーなしの形は外部キーを作れない"
                        )
                    ),
                    Out(
                        "composite",
                        Accept(
                            "形の行の親の主キーは (id, k) の複合で、primary-key の水準が複合のキーを含む"
                        )
                    ),
                    Out(
                        "rowid-alias",
                        Accept("rowid の別名は SQLite だけの形で、SQLite は列の既定値を要らない")
                    ),
                    Out(
                        "desc-key",
                        Accept("DESC の宣言は SQLite の取込の形で、SQLite は列の既定値を要らない")
                    ),
                    Out(
                        "without-rowid",
                        Accept("WITHOUT ROWID は SQLite だけの形で、SQLite は列の既定値を要らない")
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "column-change",
                In("not-null", "nullability"),
                [
                    Out(
                        "type-spelling-only",
                        Accept("綴りだけの変更は NOT NULL 化を伴わず、Msg 1760 の検査に掛からない")
                    ),
                    Out(
                        "type-kind",
                        Accept(
                            "子の列の型の変更は NOT NULL 化を伴わない限り Msg 1760 の検査に掛からない"
                        )
                    ),
                    Out(
                        "integer-width",
                        Accept(
                            "子の列の幅の変更は NOT NULL 化を伴わない限り Msg 1760 の検査に掛からない"
                        )
                    ),
                    Out(
                        "string-length",
                        Accept(
                            "子の列の長さの変更は NOT NULL 化を伴わない限り Msg 1760 の検査に掛からない"
                        )
                    ),
                    Out(
                        "fixed-variable-swap",
                        Accept(
                            "固定長と可変長の入れ替えは NOT NULL 化を伴わない限り Msg 1760 の検査に掛からない"
                        )
                    ),
                    Out(
                        "precision-scale",
                        Accept(
                            "精度とスケールの変更は NOT NULL 化を伴わない限り Msg 1760 の検査に掛からない"
                        )
                    ),
                    Out(
                        "drop-column",
                        Accept("子の列の削除は外部キーごと消え、付け直しが起きない")
                    ),
                    Out(
                        "drop-column-read-by-generated",
                        Accept("生成列が読む列の削除は外部キーの付け直しの警告を通らない")
                    ),
                ]
            ),
            AxisAnswer.Irrelevant(
                "name-scope",
                "SET DEFAULT の警告は子の列の NULL 許容と既定値を読み、制約の名前を読まない"
            )
        ),
        BoundFixed(
            "ha1",
            "PostgreSQL の EF Core 版で、date の列と Kind=Utc の時刻つき DateTime を比べると、インターセプターが timestamp で送り直し、Npgsql が ArgumentException で断る（区切り D3 の直し残し・再現は v7-efcore-repro.patch）",
            ValueBinding,
            new BranchBinding(
                BindingTable,
                [new("ColumnType", "date"), new("DateTimeKind", "utc")],
                "ha1-date-less-utc-time-of-day",
                ["EfCorePostgreSql"],
                "utc-date-parameter-sent-without-kind",
                []
            ),
            EfCoreBindingJudge,
            AxisAnswer.Cross(
                "column-type",
                In("date", "datetime2", "datetime", "smalldatetime"),
                [
                    Out("floating", Accept("浮動小数点の列は日時の値と比べない")),
                    .. NonDateTimeColumns("Kind は日時の値だけが持つ"),
                ]
            ),
            AxisAnswer.Cross(
                "value-pool",
                In("datetime-kind", "time-of-day"),
                [
                    Out("beyond-single-precision", Accept("単精度の値は日時の値でない")),
                    Out(
                        "null-value",
                        Accept(
                            "インターセプターは値が DateTime のときだけ送り直し、null の値を読まない（_08_EfCore.scriban の PostgreSqlQueryParameterInterceptor の parameter.Value is DateTime）"
                        )
                    ),
                    .. NonKindPools("直した分岐はパラメータの値の Kind を外すかだけを決め"),
                ]
            ),
            AxisAnswer.Cross("value-count", In("single", "list", "array"), []),
            AxisAnswer.Cross(
                "value-shape",
                In("captured", "constant", "method-call"),
                [
                    Out(
                        "lambda",
                        Accept(
                            "ラムダを含む式は SQLite の整数と decimal の書き換えの腕（項目 ha4）で、Kind を外す分岐を変えない"
                        )
                    ),
                    Out(
                        "narrowing-cast",
                        Accept("値の側の明示の型変換は数の値の形で、日時の値に当たらない")
                    ),
                    Out(
                        "implicit-char",
                        Accept("char の暗黙の変換は整数の列の値の形で、日時の値に当たらない")
                    ),
                    Out(
                        "immutable-array",
                        Accept(
                            "ImmutableArray の Contains は数の列の値の形として足した水準で、日時の値と組まない（isValid）"
                        )
                    ),
                ]
            ),
            AxisAnswer.Irrelevant(
                "column-shape",
                "直す分岐はパラメータの値と型だけを読み、列の側の式の形を読まない（列の側の形は項目 xb1）"
            ),
            AxisAnswer.Cross(
                "comparison",
                In("equal", "not-equal", "ordering", "in", "not-in"),
                [
                    Out(
                        "equals-method",
                        LevelReason.Pending(
                            EfCoreTriggerSlice,
                            "Equals のメソッドの形の date の値をインターセプターが送り直すかは確かめていない"
                        )
                    ),
                    Out(
                        "string-match",
                        Accept("文字列一致は文字列の列の比べ方で、日時の値に当たらない")
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "query-path",
                In("query", "execute-delete", "execute-update"),
                [
                    Out(
                        "save-changes",
                        Accept("SaveChanges は比べる値を束縛しない（インターセプターも変えない）")
                    ),
                ]
            ),
            BothConditionSources(
                "PostgreSQL の EF Core 版の date のインターセプター（名前付きクエリも Query() の条件）"
            ),
            AxisAnswer.Range("backend")
        ),
        BoundFixed(
            "ha2",
            "PostgreSQL の EF Core 版で、date の列への DateTime の IN のリストは配列のパラメータなので送り直されず、時刻が落ちて C# と違う行を返す（区切り D3 の直し残し＝time の枝はリストを扱うが date の枝は扱わない・再現は v7-efcore-repro.patch）",
            ValueBinding,
            new BranchBinding(
                BindingTable,
                [new("ColumnType", "date"), new("ValueCount", "list")],
                "ha2-date-in-list-time-of-day",
                ["EfCorePostgreSql"],
                "date-list-sent-as-timestamp-array",
                []
            ),
            EfCoreBindingJudge,
            AxisAnswer.Cross(
                "column-type",
                In("date", "datetime2", "time"),
                [
                    Out("floating", Accept("浮動小数点の列は日時の値と比べない")),
                    Out(
                        "datetime",
                        Accept(
                            "datetime の列は SQL Server の型で、PostgreSQL のインターセプターの date の枝と別の腕（SQL Server のインターセプターの写し）"
                        )
                    ),
                    Out(
                        "smalldatetime",
                        Accept(
                            "smalldatetime の列は SQL Server の型で、PostgreSQL のインターセプターの date の枝と別の腕"
                        )
                    ),
                    .. NonDateTimeColumns("リストの送り直しは日時の列のパラメータの腕で", "time"),
                ]
            ),
            AxisAnswer.Cross(
                "value-pool",
                In("time-of-day", "datetime-kind"),
                [
                    Out("beyond-single-precision", Accept("単精度の値は日時の値でない")),
                    Out(
                        "null-value",
                        Accept(
                            "リストの送り直しは時刻つきの要素を date is { } value で探し、null の要素は時刻を持たない（_08_EfCore.scriban の PostgreSqlQueryParameterInterceptor の date[] の枝）"
                        )
                    ),
                    .. NonKindPools("直した分岐はリストの要素が時刻つきかだけを見"),
                ]
            ),
            AxisAnswer.Cross("value-count", In("single", "list", "array"), []),
            AxisAnswer.Cross(
                "value-shape",
                In("captured", "constant"),
                [
                    Out(
                        "method-call",
                        Accept(
                            "メソッド呼び出しで作るリストは捕捉したリストと同じパラメータになり、別の腕を通らない"
                        )
                    ),
                    Out(
                        "lambda",
                        Accept(
                            "ラムダを含む式は SQLite の整数と decimal の書き換えの腕（項目 ha4）で、リストの送り直しを変えない"
                        )
                    ),
                    Out(
                        "narrowing-cast",
                        Accept("値の側の明示の型変換は数の値の形で、日時の値に当たらない")
                    ),
                    Out(
                        "implicit-char",
                        Accept("char の暗黙の変換は整数の列の値の形で、日時の値に当たらない")
                    ),
                    Out(
                        "immutable-array",
                        Accept(
                            "ImmutableArray の Contains は数の列の値の形として足した水準で、日時の値と組まない（isValid）"
                        )
                    ),
                ]
            ),
            AxisAnswer.Irrelevant(
                "column-shape",
                "直す分岐はパラメータの値と型だけを読み、列の側の式の形を読まない（列の側の形は項目 xb1）"
            ),
            AxisAnswer.Cross(
                "comparison",
                In("in", "not-in", "equal"),
                [
                    Out(
                        "equals-method",
                        LevelReason.Pending(
                            EfCoreTriggerSlice,
                            "Equals のメソッドの形の date の値をインターセプターが送り直すかは確かめていない"
                        )
                    ),
                    Out(
                        "not-equal",
                        Accept(
                            "単一の値の否定は単一の値の date の枝で、リストの腕でない（equal が対照）"
                        )
                    ),
                    Out("ordering", Accept("順序の比べ方はリストを持てない")),
                    Out(
                        "string-match",
                        Accept("文字列一致は文字列の列の比べ方で、日時の値に当たらない")
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "query-path",
                In("query", "execute-delete", "execute-update"),
                [
                    Out(
                        "save-changes",
                        Accept("SaveChanges は比べる値を束縛しない（インターセプターも変えない）")
                    ),
                ]
            ),
            BothConditionSources(
                "PostgreSQL の EF Core 版の date のリストの送り直し（名前付きクエリの IN のリスト）"
            ),
            AxisAnswer.Range("backend")
        ),
        BoundFixed(
            "ha4",
            "SQLite の EF Core 版で、比べる値の式がラムダを含むと IsRowFree が行に依ると数えて書き換えを飛ばし、整数の列と decimal の値の IN が C# の 3 行に対して 0 行を返す（区切り CT の直し残し・再現は v7-efcore-repro.patch）",
            ValueBinding,
            new BranchBinding(
                BindingTable,
                [new("ValueShape", "lambda"), new("ValuePool", "integral-decimal")],
                "ha4-int-in-decimal-lambda-list",
                ["EfCoreSqlite"],
                "row-free-lambda-rewritten",
                []
            ),
            EfCoreBindingJudge,
            AxisAnswer.Cross(
                "column-type",
                In("int", "bigint", "decimal"),
                [
                    Out(
                        "floating",
                        Accept(
                            "C# は浮動小数点の列と decimal の値を暗黙に比べられず、整数と decimal の書き換えに当たらない"
                        )
                    ),
                    .. NonNumericColumns("書き換えは整数の列と decimal の値の等値で"),
                ]
            ),
            AxisAnswer.Cross(
                "value-pool",
                In("integral-decimal", "fraction"),
                [
                    Out(
                        "beyond-single-precision",
                        Accept(
                            "単精度で正確でない double は decimal の値でなく、整数と decimal の書き換えに当たらない"
                        )
                    ),
                    Out(
                        "null-value",
                        LevelReason.Pending(
                            EfCoreTriggerSlice,
                            "null を含む decimal のリストを整数の列と比べる書き換えは行に無い"
                        )
                    ),
                    Out(
                        "datetime-kind",
                        Accept("Kind は日時の値だけが持ち、整数と decimal の書き換えに当たらない")
                    ),
                    Out(
                        "time-of-day",
                        Accept("時刻の値は日時の値で、整数と decimal の書き換えに当たらない")
                    ),
                    Out(
                        "off-step",
                        Accept("日時の刻みの外は日時の値で、整数と decimal の書き換えに当たらない")
                    ),
                    Out(
                        "range-edge",
                        Accept(
                            "書き換えは値が整数の decimal かだけを見て、範囲の端で分岐しない（P1 の行が範囲の外を受ける）"
                        )
                    ),
                    Out(
                        "changed-by-cast",
                        Accept(
                            "型変換で値が変わる値は項目 xt4 の腕で、書き換えの行に依るかの判定を変えない"
                        )
                    ),
                    Out(
                        "non-ascii",
                        Accept(
                            "ASCII の外の文字は文字列の値で、整数と decimal の書き換えに当たらない"
                        )
                    ),
                    Out(
                        "bool",
                        Accept(
                            "bool の値は bool の列だけと組み、整数と decimal の書き換えに当たらない"
                        )
                    ),
                ]
            ),
            AxisAnswer.Cross("value-count", In("single", "list", "array"), []),
            AxisAnswer.Cross(
                "value-shape",
                In("captured", "constant", "method-call", "lambda", "immutable-array"),
                [
                    Out(
                        "narrowing-cast",
                        Accept("値の側の明示の型変換は項目 xt4 の腕で、行に依るかの判定を変えない")
                    ),
                    Out(
                        "implicit-char",
                        Accept("char の値は整数へ広がり、decimal の値の書き換えに当たらない")
                    ),
                ]
            ),
            AxisAnswer.Irrelevant(
                "column-shape",
                "書き換えは列の側を素の列としてだけ読み、列の側の式の形を読まない（列の側の形は項目 xt4）"
            ),
            AxisAnswer.Cross(
                "comparison",
                In("equal", "in", "ordering"),
                [
                    Out(
                        "equals-method",
                        LevelReason.Pending(
                            EfCoreTriggerSlice,
                            "Equals のメソッドの形の整数と decimal の等値を書き換えるかは確かめていない"
                        )
                    ),
                    Out(
                        "not-equal",
                        Accept("否定の等値は等値と同じ書き換えの腕を通る（equal が受ける）")
                    ),
                    Out("not-in", Accept("NOT IN は IN と同じ書き換えの腕を通る（in が受ける）")),
                    Out(
                        "string-match",
                        Accept("文字列一致は文字列の列の比べ方で、数の値に当たらない")
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "query-path",
                In("query", "execute-delete", "execute-update"),
                [
                    Out(
                        "save-changes",
                        Accept(
                            "SaveChanges は比べる値を束縛しない（書き換えは Query の条件の 1 か所）"
                        )
                    ),
                ]
            ),
            HandWrittenOnly(
                "発行器は値の変換のラムダを持ち上げた局所変数（LiftList）に入れ、条件の式の中にラムダを残さない（src/QuickER.CodeGen.CSharp/Queries/QueryConditionCSharpEmitter.cs）"
            ),
            AxisAnswer.Range("backend")
        ),
        BoundFixed(
            "xb1",
            "SQL Server の QuickER 版で、日付部品（.Date）との比較は列名が取れないので値が AddWithValue に落ち、DateTime が datetime で束縛されて 1/300 秒へ丸められる（1753 年より前は例外）（修正 G2 の直し残し・再現は v10-xbind-xtranslator-repro.patch）",
            ValueBinding,
            new BranchBinding(
                BindingTable,
                [new("ColumnShape", "date-part")],
                "xb1-date-part-equal-tick-before-midnight",
                ["AdoSqlServer"],
                "date-part-value-bound-as-datetime2",
                []
            ),
            QuickErBindingJudge,
            AxisAnswer.Cross(
                "column-type",
                In("datetime", "datetime2", "date", "smalldatetime"),
                [
                    Out("floating", Accept("浮動小数点の列は日時の値と比べない")),
                    .. NonDateTimeColumns("日付部品は日時の列だけが持つ"),
                ]
            ),
            AxisAnswer.Cross(
                "value-pool",
                In("off-step", "range-edge", "time-of-day"),
                [
                    Out("beyond-single-precision", Accept("単精度の値は日時の値でない")),
                    Out(
                        "null-value",
                        Accept(
                            "値の側の null は翻訳器が束縛の型の分岐の前に IS NULL へ補償する（src/QuickER.Runtime/CLAUDE.md「式の翻訳と NULL 補償」）"
                        )
                    ),
                    Out(
                        "datetime-kind",
                        Accept(
                            "QuickER 版の SQL Server は Kind を見ずに束縛し、日付部品の束縛の型を変えない"
                        )
                    ),
                    .. NumericPools("日付部品と比べる値は日時の値で"),
                ]
            ),
            AxisAnswer.Cross("value-count", In("single", "list", "array"), []),
            AxisAnswer.Cross(
                "value-shape",
                In("captured", "constant", "method-call"),
                [
                    Out(
                        "lambda",
                        Accept(
                            "ラムダを含む式は EF Core 版の書き換えの腕で、QuickER 版の束縛の型を変えない"
                        )
                    ),
                    Out(
                        "narrowing-cast",
                        Accept("値の側の明示の型変換は数の値の形で、日時の値に当たらない")
                    ),
                    Out(
                        "implicit-char",
                        Accept("char の暗黙の変換は整数の列の値の形で、日時の値に当たらない")
                    ),
                    Out(
                        "immutable-array",
                        Accept(
                            "ImmutableArray の Contains は数の列の値の形として足した水準で、日時の値と組まない（isValid）"
                        )
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "column-shape",
                In("plain", "date-part", "preserving-conversion"),
                [
                    Out(
                        "no-sql-column-type",
                        LevelReason.Pending(
                            BindingSlice,
                            "[SqlColumnType] の無い列の日付部品と比べる値が AddWithValue に落ちる形（4XB2・review-measure4）は行に無い"
                        )
                    ),
                    Out(
                        "column-to-column",
                        Accept(
                            "列どうしの比べは値を束縛せず、日付部品と比べる値の束縛の型に当たらない"
                        )
                    ),
                    Out(
                        "narrowing-cast",
                        Accept("値を変える明示の変換は数の列の形で、日時の列に当たらない")
                    ),
                    Out(
                        "sign-cast",
                        Accept("符号だけの変換は整数の列の形で、日時の列に当たらない")
                    ),
                    Out(
                        "value-object",
                        LevelReason.Pending(
                            BindingSlice,
                            "値オブジェクトの日時の列の日付部品は生成の表の図に無い（4XT2 と同じ漏れた道）"
                        )
                    ),
                    Out(
                        "navigation",
                        Accept("ナビゲーションは翻訳器が翻訳不能として断り、束縛の分岐に入らない")
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "comparison",
                In("equal", "not-equal", "ordering", "in", "not-in"),
                [
                    Out(
                        "equals-method",
                        LevelReason.Pending(
                            BindingSlice,
                            "日付部品の Equals のメソッドの形が datetime2 の束縛を通るかは行に無い"
                        )
                    ),
                    Out(
                        "string-match",
                        Accept("文字列一致は文字列の列の比べ方で、日時の値に当たらない")
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "query-path",
                In("query", "execute-delete"),
                [
                    Out(
                        "execute-update",
                        Accept(
                            "QuickER 版に ExecuteUpdate の経路は無い（指摘のセルの範囲は QuickER 版。EF Core 版の ExecuteUpdate は束縛の型を変えない対照）"
                        )
                    ),
                    Out("save-changes", Accept("SaveChanges は比べる値を束縛しない")),
                ]
            ),
            HandWrittenOnly(
                "発行器は日付部品を書かない（src/QuickER.CodeGen.CSharp/Queries/QueryConditionCSharpEmitter.cs に日付部品のメンバーの出力が無い）"
            ),
            AxisAnswer.Range("backend")
        ),
        BoundFixed(
            "xt4",
            "式の翻訳器が値を変える明示の型変換を黙って外す（値の側の (int)ratio は小数のまま束縛し、列の側の (byte)x.Id は変換なしの列と比べる）。SQLite・SQL Server の QuickER 版が C# と違う行を返す（前からある新規・再現は v10-xbind-xtranslator-repro.patch）",
            ValueBinding,
            new BranchBinding(
                BindingTable,
                [new("ValueShape", "narrowing-cast"), new("ValuePool", "fraction-cut-by-cast")],
                "xt4-value-narrowing-cast-equal",
                ["AdoSqlite", "AdoSqlServer"],
                "narrowing-cast-honoured",
                []
            ),
            QuickErBindingJudge,
            AxisAnswer.Cross(
                "column-type",
                In("int", "bigint", "decimal"),
                [
                    Out(
                        "floating",
                        LevelReason.Pending(
                            BindingSlice,
                            "浮動小数点の列の値を変える変換（(int)x.Ratio）は図に無い"
                        )
                    ),
                    .. NonNumericColumns("値を変える型変換は数の値と数の列の組で"),
                ]
            ),
            AxisAnswer.Cross(
                "value-pool",
                In("changed-by-cast", "fraction", "range-edge"),
                [
                    Out(
                        "beyond-single-precision",
                        LevelReason.Pending(
                            BindingSlice,
                            "単精度で正確でない double を値の側の変換で float へ縮める形は図に無い"
                        )
                    ),
                    Out(
                        "null-value",
                        Accept(
                            "値の側の null は翻訳器が IS NULL へ補償し、値を変える変換の分岐に入らない（src/QuickER.Runtime/CLAUDE.md「式の翻訳と NULL 補償」）"
                        )
                    ),
                    Out(
                        "datetime-kind",
                        Accept("Kind は日時の値だけが持ち、数の型変換に当たらない")
                    ),
                    Out("time-of-day", Accept("時刻の値は日時の値で、数の型変換に当たらない")),
                    Out("off-step", Accept("日時の刻みの外は日時の値で、数の型変換に当たらない")),
                    Out(
                        "integral-decimal",
                        Accept(
                            "整数の値の decimal は型変換で値が変わらない側で、changed-by-cast の対照と同じ腕"
                        )
                    ),
                    Out(
                        "non-ascii",
                        Accept("ASCII の外の文字は文字列の値で、数の型変換に当たらない")
                    ),
                    Out("bool", Accept("bool の値は bool の列だけと組み、数の型変換に当たらない")),
                ]
            ),
            AxisAnswer.Cross("value-count", In("single", "list", "array"), []),
            AxisAnswer.Cross(
                "value-shape",
                In("narrowing-cast", "captured"),
                [
                    Out(
                        "constant",
                        Accept("定数の型変換はコンパイラが畳み、式の木に変換が残らない")
                    ),
                    Out(
                        "method-call",
                        Accept("メソッド呼び出しの値は事前評価され、値の側の変換の腕と同じ")
                    ),
                    Out(
                        "lambda",
                        Accept(
                            "ラムダを含む式は EF Core 版の書き換えの腕で、翻訳器の型変換を変えない"
                        )
                    ),
                    Out(
                        "implicit-char",
                        Accept("char の暗黙の変換は広げる変換で値を変えない（XB3 の行が受ける）")
                    ),
                    Out(
                        "immutable-array",
                        Accept("ImmutableArray の Contains はリストの要素の変換を持たない")
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "column-shape",
                In("narrowing-cast", "sign-cast", "plain", "preserving-conversion"),
                [
                    Out(
                        "no-sql-column-type",
                        LevelReason.Pending(
                            BindingSlice,
                            "QuickER 版の束縛は [SqlColumnType] から列の型を読み、手書きの [Column] の列で型変換する形は行に無い"
                        )
                    ),
                    Out(
                        "column-to-column",
                        Accept(
                            "列どうしの比べは値を束縛せず、値の側の変換に当たらない（列の側の変換は名指しで断る）"
                        )
                    ),
                    Out("date-part", Accept("日付部品は日時の列の形で、数の型変換に当たらない")),
                    Out(
                        "value-object",
                        LevelReason.Pending(
                            BindingSlice,
                            "値オブジェクトの数の列の型変換は生成の表の図に無い（4XT2 と同じ漏れた道）"
                        )
                    ),
                    Out(
                        "navigation",
                        Accept("ナビゲーションは翻訳器が翻訳不能として断り、型変換の分岐に入らない")
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "comparison",
                In("equal", "ordering", "in", "not-equal", "not-in"),
                [
                    Out(
                        "equals-method",
                        LevelReason.Pending(
                            BindingSlice,
                            "型変換した値の Equals のメソッドの形は行に無い"
                        )
                    ),
                    Out(
                        "string-match",
                        Accept("文字列一致は文字列の列の比べ方で、数の型変換に当たらない")
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "query-path",
                In("query", "execute-delete"),
                [
                    Out(
                        "execute-update",
                        Accept(
                            "QuickER 版に ExecuteUpdate の経路は無い（指摘のセルの範囲は QuickER 版。EF Core 版の ExecuteUpdate は束縛の型を変えない対照）"
                        )
                    ),
                    Out("save-changes", Accept("SaveChanges は比べる値を束縛しない")),
                ]
            ),
            HandWrittenOnly(
                "発行器が書く変換は NULL 許容へ持ち上げる Cast<T?>() だけで、値を変える明示の型変換を書かない（src/QuickER.CodeGen.CSharp/Queries/QueryConditionCSharpEmitter.cs）"
            ),
            AxisAnswer.Range("backend")
        ),
        .. AnswerOnlyItems,
    ];

    // ---- 答えだけの項目：レビューの指摘の札（ReviewFinding）を持っていた行を台帳へ移したもの（3 回目の効果測定
    // reviews/review-measure3-2026-11-26.md・4 回目の効果測定 reviews/review-measure4-2026-11-28.md・値のプールの正本の区切りの P1）。
    // 直した行は台帳の札（RowTag.Ledger）で項目を名指しし、交差させなかった隣の水準は Pending の区切りに残す ----

    /// <summary>答えだけの項目（式の本体で返す＝静的な初期化の順に依らない）</summary>
    private static IEnumerable<BranchAxisItem> AnswerOnlyItems =>
        [
            .. SqliteJudgmentAnswerOnlyItems,
            .. SyncPlanAnswerOnlyItems,
            .. BindingAnswerOnlyItems,
            .. PastFixSyncPlanItems,
            .. PastFixBindingItems,
            .. PastFixSyncEngineItems,
            .. M4SyncEngineLowItems,
            .. M4SqliteLowItems,
        ];

    /// <summary>4 回目の効果測定の SQLite の判定の低の項目（区切り「小さな直し」）</summary>
    private static IEnumerable<BranchAxisItem> M4SqliteLowItems =>
        [
            SqliteAnswerOnly(
                "4xs3",
                "4 回目の効果測定の 4XS3：計画の段の判定が、表ごとのトリガーの基準・同期の前に作れた索引の名前・壊れる索引の名前の重なりの除き・使える照合順序の名前を Unicode の OrdinalIgnoreCase で照らしていた（SQLite は ASCII だけ畳む）。SQLite の照合の比較器（SqliteIdentifier.NameComparer）に寄せた。観測できるのは壊れる索引の名前の重なりだけで、ほかの 3 つは製品の流れでは答えが変わらない（トリガーの基準は同期の前後で同じに共有され、作れなかった索引の表は作り直しを止める物の除外が先に外し、使える照合順序の名前はどれも ASCII で、OrdinalIgnoreCase は ASCII の外の文字を ASCII の文字へ畳まない）",
                AxisAnswer.Cross(
                    "object-kind",
                    In("index"),
                    [
                        .. OutEach(
                            Accept(
                                "名前の照合は索引の名前と照合順序の名前の集合で、ほかの物の判定は名前の集合を引かない（トリガーの基準は表名で引くが、同期の前後で同じに共有される）"
                            ),
                            "table",
                            "view",
                            "trigger",
                            "expression-index",
                            "partial-index",
                            "generated-column",
                            "upsert-target"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "copyability",
                    In("copyable"),
                    [
                        .. OutEach(
                            Accept(
                                "写せない表の索引の名前も同じ集合で引き、比較器は 1 つ（名前だけの表の索引は作れた索引の集合に同じ比較器で入る）"
                            ),
                            "column-collation",
                            "check-function",
                            "stored-generated-function"
                        ),
                        Out(
                            "index-collation",
                            Accept(
                                "使える照合順序の名前（組み込みと Microsoft.Data.Sqlite の登録）はどれも ASCII で、OrdinalIgnoreCase は ASCII の外の文字を ASCII の文字へ畳まないので、比較器の違いで答えが変わらない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "name-form",
                    In("non-ascii-case-twin-object-name"),
                    [
                        Out("plain", Accept("そのままの名前は比較器に依らず同じ答え")),
                        Out(
                            "padded",
                            Accept(
                                "前後の空白は SQLite でも OrdinalIgnoreCase でも別の名前で、比較器の違いが出ない"
                            )
                        ),
                        Out(
                            "case-twin",
                            Accept(
                                "ASCII の大文字小文字だけの双子は SQLite と OrdinalIgnoreCase のどちらも同じ名前とみなし、比較器の違いが出ない"
                            )
                        ),
                        Out(
                            "non-ascii",
                            Accept(
                                "双子でない ASCII の外の名前は、どの比較器でもその名前自身にだけ当たる"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "change",
                    In("drop-read-column"),
                    [
                        .. OutEach(
                            Accept(
                                "壊れる索引の名前の重なりは、索引を壊す変更＝読む列の削除でだけ並ぶ（列の追加・型の変更・表の削除は索引を壊さない）"
                            ),
                            "add-column",
                            "drop-other-column",
                            "type-change-other-column",
                            "drop-table",
                            "compensating-across-tables"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "timing",
                    In("existing-before-sync"),
                    [
                        .. OutEach(
                            Accept(
                                "名前の集合は DB の今の物から作り、同じ同期で作る・消す物は名前の集合に入らない"
                            ),
                            "made-by-same-sync",
                            "dropped-in-same-sync"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "後ろに続く文は原文の判定（項目 4xs1）の軸で、名前の照合に関係しない"
                ),
                AxisAnswer.Irrelevant(
                    "key-collation",
                    "UPSERT の的のキーの判定は名前の集合を引かない"
                )
            ),
            SqliteAnswerOnly(
                "4xs4",
                "4 回目の効果測定の 4XS4：作り直しを止める物を集める所（SqliteRebuildBlockers）が、取り込まなかった大文字小文字だけ違う双子の表の索引の物を綴りのまま返し、計画が SchemaNames の規則で取り込んだ双子の物とみなしていた（局所の物は止めなくてよい作り直しを止め、大域の物は止めるべき作り直しを止めなかった）。取り込んだ表と綴りのまま突き合わせ、取り込まなかった表の局所の物は捨て、大域の物は取り込んだ表ごとの局所の物へ広げる",
                AxisAnswer.Cross(
                    "object-kind",
                    In("index"),
                    [
                        Out(
                            "generated-column",
                            Accept(
                                "仮想の生成列の物は取り込んだ表だけを読む（表の一覧から集める）ので、取り込まなかった表の物を作らない"
                            )
                        ),
                        .. OutEach(
                            Accept("作り直しを止める物は索引と生成列だけ"),
                            "table",
                            "view",
                            "trigger",
                            "upsert-target"
                        ),
                        .. OutEach(
                            Accept(
                                "式の索引・部分索引も索引の 1 つとして同じ突き合わせを通る（局所の物の作り方は索引の種類に依らない）"
                            ),
                            "expression-index",
                            "partial-index"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "copyability",
                    In("copyable", "index-collation"),
                    [
                        .. OutEach(
                            Accept(
                                "取り込んだかどうかの突き合わせは表の名前だけで、表の原文が写せるかに依らない"
                            ),
                            "column-collation",
                            "check-function",
                            "stored-generated-function"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "name-form",
                    In("non-ascii-case-twin-object-name"),
                    [
                        Out(
                            "plain",
                            Accept(
                                "双子の無い表は取り込んだ表と綴りが同じで、突き合わせが変わらない"
                            )
                        ),
                        Out(
                            "padded",
                            Accept(
                                "前後に空白のある表名は同期に届かない（src/QuickER.Provider.Sqlite/CLAUDE.md「計画の段のビュー・トリガー・索引の判定」）"
                            )
                        ),
                        Out(
                            "case-twin",
                            Accept(
                                "SQLite は ASCII の大文字小文字だけ違う表を同じ名前とみなして作れないので、表名の ASCII の双子は無い（列名の双子は表の物の突き合わせに関係しない）"
                            )
                        ),
                        Out(
                            "non-ascii",
                            Accept("双子でない名前は取り込んだ表の綴りとそのまま一致する")
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "change",
                    In("type-change-other-column"),
                    [
                        .. OutEach(
                            Accept(
                                "作り直しを止める物はどの作り直しも同じに止め、作り直さない変更は止めない（列の追加・表の削除は realdb-external-* の既存の行）"
                            ),
                            "add-column",
                            "drop-read-column",
                            "drop-other-column",
                            "drop-table",
                            "compensating-across-tables"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "timing",
                    In("existing-before-sync"),
                    [
                        .. OutEach(
                            Accept("作り直しを止める物は取込の時点の DB の物から作る"),
                            "made-by-same-sync",
                            "dropped-in-same-sync"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "後ろに続く文は原文の判定（項目 4xs1）の軸で、作り直しを止める物の突き合わせに関係しない"
                ),
                AxisAnswer.Irrelevant(
                    "key-collation",
                    "UPSERT の的のキーの判定は作り直しを止める物を読まない"
                )
            ),
        ];

    /// <summary>後の修正の区切り：除外した無制限バイナリ列を 2 本以上持つ表の同期（どの同期のフィクスチャも 1 本だけ）</summary>
    public const string MultiBlobColumnsSlice =
        "きっかけ待ち（除外した無制限バイナリ列を 2 本以上持つ表の同期）";

    /// <summary>端末の SQLite の判定で転送に依らない項目の、直結のほかの転送を入れない理由</summary>
    private static IEnumerable<RangeExclusion> NonDirectTransportsExcluded(string why) =>
        new[] { "Http", "SqlServer", "SqlServerHttp" }.Select(target => new RangeExclusion(
            target,
            Accept(why)
        ));

    // ---- 答えだけの項目：4 回目の効果測定の同期のエンジンの低（区切り「小さな直し」）。文書だけの直し（4A6・4D7）は分岐を
    // 持たないので項目を作らない ----

    /// <summary>4 回目の効果測定の同期のエンジンの低の項目</summary>
    private static IEnumerable<BranchAxisItem> M4SyncEngineLowItems =>
        [
            AnswerOnly(
                "4a8",
                "4 回目の効果測定の 4A8：開くたびの確認（SyncLocalTrackingGuard.Check）が DbException だけを InvalidOperationException に包み、XmlDoc の約束と食い違っていた。DbException でない例外（読んだ値の型の違い）も包み、取り消しは包まない（3 つの腕：DbException・そのほか・取り消し）",
                SyncEngine,
                ["Direct"],
                [
                    .. NonDirectTransportsExcluded(
                        "開くたびの確認は端末の SQLite の接続を開く処理で、転送に依らない（直結が代表）"
                    ),
                ],
                AxisAnswer.Irrelevant(
                    "statement",
                    "確認は接続を開く処理で、端末の書き込みの組み立て方を読まない"
                ),
                AxisAnswer.Irrelevant("timing", "確認は接続を開くたびに走り、実行の時点を読まない"),
                AxisAnswer.Cross(
                    "intermediate-state",
                    In("applying-flag-left"),
                    [
                        .. OutEach(
                            Accept(
                                "確認が読むのは状態の表の印と DB の定義だけで、行ごとの状態（未送信・写し待ち・捨てた・保留・失敗の後）を読まない"
                            ),
                            "unsent",
                            "owed-blob",
                            "discarded",
                            "held",
                            "after-failed-run"
                        ),
                    ]
                ),
                AxisAnswer.Range("transport"),
                AxisAnswer.Irrelevant("policy-mode", "確認はポリシーとモードを読まない"),
                AxisAnswer.Irrelevant(
                    "table-shape",
                    "例外の包み方は確認の出口の 1 か所で、表の形を読まない"
                )
            ),
            AnswerOnly(
                "4b8",
                "4 回目の効果測定の 4B8：送信（SendAsync）が OperationCanceledException を全部素通しし、HttpClient の時間切れ（頼んでいない取り消し）が巡のやり直しと断られた理由の照会を飛ばしていた。呼び出し側の取り消しだけを素通しし、ほかは書き込みの失敗にする（断られた理由をサーバーの状態で確かめ、説明がつけば競合として報告し、つかなければ元の例外で終える。腕：頼んでいない取り消し × 説明あり・なし、頼んだ取り消し）",
                SyncEngine,
                ["Direct"],
                [
                    .. NonDirectTransportsExcluded(
                        "分類は例外の型と呼び出し側のトークンだけを読み、転送に依らない。HTTP の時間切れは HttpClient が呼び出し側のトークンでない取り消しとして返す形で、直結の失敗の口で同じ例外を作る"
                    ),
                ],
                AxisAnswer.Irrelevant(
                    "statement",
                    "送信の失敗の分類は、端末の書き込みの組み立て方を読まない"
                ),
                AxisAnswer.Irrelevant(
                    "timing",
                    "失敗はサーバーへの書き込みの中で起き、分類は例外とトークンだけを読む"
                ),
                AxisAnswer.Cross(
                    "intermediate-state",
                    In("unsent", "after-failed-run"),
                    [
                        .. OutEach(
                            Accept(
                                "送信の失敗の分類は行の途中の状態を読まない（どの行も同じ catch）"
                            ),
                            "owed-blob",
                            "discarded",
                            "held",
                            "applying-flag-left"
                        ),
                    ]
                ),
                AxisAnswer.Range("transport"),
                AxisAnswer.Cross(
                    "policy-mode",
                    In("collect"),
                    [
                        .. OutEach(
                            Accept(
                                "強制の書き込み（ServerWins の決着・LocalWins・後勝ち）も送信の同じ try の中で、同じ catch を通る"
                            ),
                            "server-wins",
                            "local-wins",
                            "last-write-wins"
                        ),
                        Out("refresh", Accept("洗い替えは送信しない")),
                        Out("one-way", Accept("送信だけの実行も同じ送信の関数を通る")),
                    ]
                ),
                AxisAnswer.Cross(
                    "table-shape",
                    In("int-key"),
                    [
                        .. OutEach(
                            Accept("分類はキーの型と表の形を読まない（どの表も同じ catch）"),
                            "text-key",
                            "datetime-key",
                            "value-object-key",
                            "blob-columns",
                            "versionless",
                            "self-reference",
                            "cross-table-cycle"
                        ),
                    ]
                )
            ),
            AnswerOnly(
                "4c8",
                "4 回目の効果測定の 4C8：blob を送る前の仮の記録（RecordInterimAsync）が BEGIN IMMEDIATE の外の自動コミット 2 段で、2 段目（上書きが残す写し待ちの列）の前の失敗で版だけが記録されていた。1 つのトランザクションにした。2 段目は除外した無制限バイナリ列を 2 本以上持つ表の上書きでしか走らず、どの同期のフィクスチャも 1 本なので、どの行も届かない（作らない形の宣言 multiple-unbounded-binary-columns-per-table）",
                SyncEngine,
                ["Direct"],
                [
                    .. NonDirectTransportsExcluded(
                        "仮の記録は端末の行の状態の表の書き込みで、転送に依らない（直結が代表）"
                    ),
                ],
                AxisAnswer.Irrelevant(
                    "statement",
                    "仮の記録は送信の側の書き込みで、端末の書き込みの組み立て方を読まない"
                ),
                AxisAnswer.Cross(
                    "timing",
                    In(),
                    [
                        Out(
                            "after-server-write-before-settle",
                            LevelReason.Pending(
                                MultiBlobColumnsSlice,
                                "仮の記録の 2 段の間の失敗は、列の一部だけを送る上書き（除外 blob の列が 2 本以上の表）でしか起きない"
                            )
                        ),
                        .. OutEach(
                            Accept("仮の記録は送信の中だけで書かれ、ほかの時点を読まない"),
                            "before-first-sync",
                            "between-fetch-and-apply",
                            "between-chunks",
                            "during-refresh-fetch",
                            "after-download"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "intermediate-state",
                    "仮の記録は送った行の版と写し待ちの列を書き、行の途中の状態で分岐しない"
                ),
                AxisAnswer.Range("transport"),
                AxisAnswer.Cross(
                    "policy-mode",
                    In(),
                    [
                        .. OutEach(
                            LevelReason.Pending(
                                MultiBlobColumnsSlice,
                                "2 段目は上書きの送信（強制の書き込み）が blob の列の一部だけを送るときに走り、届く表の形が無い"
                            ),
                            "server-wins",
                            "local-wins",
                            "last-write-wins"
                        ),
                        Out("collect", Accept("Collect は上書きせず、2 段目の写し待ちを作らない")),
                        Out("refresh", Accept("洗い替えは送信しない")),
                        Out(
                            "one-way",
                            Accept("送信だけの実行は同じ送信の関数を通り、ポリシーの水準が受ける")
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "table-shape",
                    In(),
                    [
                        Out(
                            "blob-columns",
                            LevelReason.Pending(
                                MultiBlobColumnsSlice,
                                "除外した無制限バイナリ列を 2 本以上持つ表のフィクスチャが無い（同期のフィクスチャはどれも 1 本）"
                            )
                        ),
                        .. OutEach(
                            Accept("仮の記録は blob の列を持つ表でしか走らない"),
                            "int-key",
                            "text-key",
                            "datetime-key",
                            "value-object-key",
                            "versionless",
                            "self-reference",
                            "cross-table-cycle"
                        ),
                    ]
                )
            ),
            AnswerOnly(
                "4c9",
                "4 回目の効果測定の 4C9：受信なしの実行（UploadAsync）で、ServerWins が捨てた行のうちサーバーに無い行は端末に残る（削除伝搬を流さない）のに、XmlDoc と docs は消えると書いていた。文書を振る舞いに合わせ、行で固定した",
                SyncEngine,
                ["Direct"],
                [
                    .. NonDirectTransportsExcluded(
                        "サーバーに無い行の決着（SettleDiscardsWithoutServerRowAsync）は端末の状態の表の書き込みで、転送に依らない（直結が代表）"
                    ),
                ],
                AxisAnswer.Irrelevant(
                    "statement",
                    "決着は行の状態の表を読み、端末の書き込みの組み立て方を読まない"
                ),
                AxisAnswer.Irrelevant(
                    "timing",
                    "決着は送信の後の 1 か所で、実行の途中の時点を読まない（決着の前の書き込みは discard-gone-*-before-settle-* が持つ）"
                ),
                AxisAnswer.Cross(
                    "intermediate-state",
                    In("discarded"),
                    [
                        .. OutEach(
                            Accept("決着は捨てる行だけを相手にし、ほかの途中の状態を読まない"),
                            "unsent",
                            "owed-blob",
                            "held",
                            "after-failed-run",
                            "applying-flag-left"
                        ),
                    ]
                ),
                AxisAnswer.Range("transport"),
                AxisAnswer.Cross(
                    "policy-mode",
                    In("server-wins", "one-way"),
                    [
                        Out(
                            "collect",
                            Accept(
                                "捨てる口の印を Collect の受信なしの実行が持ち越すときも、同じ決着の関数を通る（src/QuickER.Runtime.Sync/CLAUDE.md「送信」）"
                            )
                        ),
                        Out("local-wins", Accept("LocalWins は変更を捨てない")),
                        Out(
                            "last-write-wins",
                            Accept(
                                "後勝ち＋ServerWins の決着も同じ関数を通り、ポリシーの違いは捨てる行の選び方だけ"
                            )
                        ),
                        Out(
                            "refresh",
                            Accept(
                                "洗い替えはサーバーに無い行を端末から消す（docs の洗い替えの節）。受信なしの実行と別の道"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "table-shape",
                    In("int-key", "blob-columns"),
                    [
                        .. OutEach(
                            Accept(
                                "決着は行の状態の表のキーの生の値で行を選び、キーの型と表の関係を読まない"
                            ),
                            "text-key",
                            "datetime-key",
                            "value-object-key",
                            "versionless",
                            "self-reference",
                            "cross-table-cycle"
                        ),
                    ]
                )
            ),
        ];

    // ---- 答えだけの項目：過去の修正と古い修正の隣の枝（区切り「軸と水準の点検」のフェーズ 2・決めること 10・11）。どの項目も 4 回目の
    // 効果測定の漏れが出た枝（漏れが無ければ修正の主な枝）だけを答え、答えた枝と答えない枝を指摘の文に書く ----

    /// <summary>暗黙コミットの方言（MySQL・Oracle）だけを照らす項目の、トランザクションの方言を入れない理由</summary>
    private static IReadOnlyList<RangeExclusion> TransactionalDialectsExcluded(string why) =>
        [
            .. new[] { "sqlserver", "postgresql", "sqlite" }.Select(target => new RangeExclusion(
                target,
                Accept(why),
                "SyncDialectCapabilities.TransactionalDdl"
            )),
        ];

    /// <summary>実装先を同じ理由で入れない（値の束縛の照らす範囲の外）</summary>
    private static IEnumerable<RangeExclusion> ExcludeTargets(
        LevelReason reason,
        string? basis,
        params string[] targets
    ) => targets.Select(target => new RangeExclusion(target, reason, basis));

    /// <summary>リモートを入れない理由（式木を転送しない）</summary>
    private static RangeExclusion RemoteExcluded =>
        new(
            "Remote",
            Accept(
                "Query() はリモート面に無く式木はサーバーへ転送されないので、翻訳器とインターセプターの分岐をリモートの実装先が持たない"
            ),
            "tests/QuickER.Tests.Integration/GeneratedRuntime/runtime-matrix.md「`TranslatorParity`」"
        );

    /// <summary>過去の修正の同期の計画の領域の項目</summary>
    private static IEnumerable<BranchAxisItem> PastFixSyncPlanItems =>
        [
            AnswerOnly(
                "fix-a",
                "修正 A（9817ac7c）の、同じ列集合の一意制約の双子を（表・DB の名前・列集合）の照合キー 1 つで照らし、片方だけを外せるようにした枝を答える。同じコミットの外部キーの多重集合・前寄せ・外部キーの追加の並び・Oracle の主キーへの付け替えの枝は答えない（漏れ 4PA1＝名前の無い双子が同じ ID になる形は review-measure4）",
                SyncPlan,
                ["sqlserver", "postgresql", "mysql", "sqlite"],
                [
                    new(
                        "oracle",
                        LevelReason.Pending(
                            SyncPlanSlice,
                            "Oracle は同じ列の並びの一意制約を 2 つ持てない（ORA-02261＝tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md「生成器と方言の宣言」）が、列の並びだけが違う双子を持てるかは確かめていない（棚卸しの未決の問い Q7）"
                        )
                    ),
                ],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Decl(
                        "SyncDialectCapabilities.AlterColumnRequiresKeyConstraintRebuild",
                        "真の SQL Server だけが列の変更の前後で一意制約を外して付け直し、照合キーの写しの 1 つがこの腕。偽の方言は付け直しの写しを通らない"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    In("selected", "implicit-unique"),
                    [
                        Out(
                            "table-rebuild",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "SQLite の再構築の合成の双子の照合キーの照らす先は SQLite の期待の行だけで、範囲の逐次 DDL の方言で流れない"
                            )
                        ),
                        Out(
                            "implicit-fk",
                            Accept(
                                "照合キーは一意制約のもので、外部キーの多重集合は同じコミットの別の腕"
                            )
                        ),
                        Out(
                            "implicit-pk",
                            Accept(
                                "主キーの変更の外し直しは一意制約の照合キーを読まない（主キーが置き換える一意制約は別の述語 IsReplacedByPrimaryKey）"
                            )
                        ),
                        .. OutEach(
                            Accept("外部キーの作り直しは一意制約の照合キーを通らない"),
                            "collateral-fk",
                            "fk-alter-columns",
                            "fk-alter-action",
                            "fk-alter-parent"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "data",
                    "照合キーは表・名前・列集合だけを読み、行の値を読まない"
                ),
                AxisAnswer.Irrelevant("referential-action", "照合キーは参照アクションを読まない"),
                AxisAnswer.Cross(
                    "key-kind",
                    In("unique", "composite"),
                    [
                        Out(
                            "unnamed-unique-twin",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "名前の無い双子は名前が空で UniqueConstraintId.Of が同じ身元を作り、片方の削除だけを選ぶと両方消える形（4PA1）は行に無い"
                            )
                        ),
                        Out("primary-key", Accept("主キーは表に 1 つで双子にならない")),
                        Out("no-key", Accept("キーの無い表に照合する一意制約は無い")),
                        Out(
                            "rowid-alias",
                            Accept("rowid の別名は主キーの宣言の形で、一意制約の双子と別")
                        ),
                        Out(
                            "desc-key",
                            LevelReason.Pending(
                                SqliteSlice,
                                "DESC を宣言した一意制約と同じ列の一意制約の双子は生成器も期待の行も作らない"
                            )
                        ),
                        Out("without-rowid", Accept("表の形は一意制約の照合キーを変えない")),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-change",
                    In("drop-column", "type-kind"),
                    [
                        Out(
                            "type-spelling-only",
                            Accept("綴りだけの変更は差分に出ず、一意制約の付け直しの腕に入らない")
                        ),
                        .. OutEach(
                            Accept(
                                "SQL Server の付け直しは一意制約の構成列の列の変更なら種類を問わず同じ腕（Msg 5074）で、type-kind が受ける"
                            ),
                            "integer-width",
                            "string-length",
                            "fixed-variable-swap",
                            "precision-scale",
                            "nullability",
                            "not-null"
                        ),
                        Out(
                            "drop-column-read-by-generated",
                            Accept("生成列が読む列の削除は一意制約の照合キーを通らない")
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "name-scope",
                    In("same-table"),
                    [
                        Out(
                            "delimited-name",
                            Accept(
                                "照合キーは表・名前・列集合を別々の成分で持ち、名前を区切り文字でつながない（src/QuickER.Provider/Sync/State/SchemaIds.cs の UniqueConstraintId）"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "照合キーは表を成分に持つので、別の表・別のスキーマの同じ名前と混ざらない"
                            ),
                            "other-table",
                            "other-schema",
                            "other-schema-named-constraint"
                        ),
                        Out("dialect-scope", Accept("照合キーは名前の範囲の宣言を読まない")),
                    ]
                )
            ),
            AnswerOnly(
                "fix-ah",
                "修正 AH（f6fa8c66）の、暗黙コミットの方言の外部キーの追加の並び（そのまま付け直す → 定義を変えて作り直す → 新しい外部キー → 候補キーを証明できない）の枝（PB1）を答える。前寄せの型の判定（PA1）は項目 ah-move-first・pe1 が答え、列が空でないと通らない変更の名指し（PB3）・差分の名前の綴り（F1）・図だけの計算列（F2・F3）・名前の段と列集合の段の重なり（F4）・SQLite の再構築の喪失（PC1）は答えない（漏れ 4PD1 は review-measure4）",
                SyncPlan,
                ["mysql", "oracle"],
                TransactionalDialectsExcluded(
                    "トランザクションの方言は外部キーの追加を並べ替えない（出力のバイト不変）"
                ),
                AxisAnswer.Range(
                    "dialect-declaration",
                    Reads(
                        "SyncDialectCapabilities.TransactionalDdl",
                        "偽の方言（MySQL・Oracle）だけが外部キーの追加を並べ替え、真の方言の計画は並びを変えない（D9 の並びが宣言を読む）",
                        ShapeRequired("ah-readd-order-orphan-child")
                    ),
                    Decl(
                        "SyncDialectCapabilities.SupportsOnUpdateAction",
                        "真の MySQL は ON UPDATE をそのまま付け直すかの身元に持ち、偽の Oracle は持たない"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    In(
                        "selected",
                        "implicit-fk",
                        "implicit-pk",
                        "collateral-fk",
                        "fk-alter-columns"
                    ),
                    [
                        Out(
                            "fk-alter-action",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "参照アクションだけを変える作り直しの照らす先（期待の行）は MySQL・Oracle で流れない（巻き添えの作り直し collateral-fk は形の行で流れる）"
                            )
                        ),
                        Out(
                            "fk-alter-parent",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "親の表だけを変える作り直しを「そのまま付け直す」に数える形（4PD1）。形の行の OrphanChild は新しい外部キーだけで、生成器の形 fk-parent-retarget は親の無い値と組まない"
                            )
                        ),
                        Out(
                            "implicit-unique",
                            Accept("一意制約の付け直しは外部キーの追加の並びに入らない")
                        ),
                        Out(
                            "table-rebuild",
                            Accept(
                                "再構築の方言（SQLite）は範囲の外で、外部キーの追加を並べ替えない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "data",
                    In("orphan", "no-rows"),
                    [
                        .. OutEach(
                            Accept(
                                "外部キーの追加の並びは親の無い値で断られる危険だけを順位にし、ほかの行の形は外部キーの追加を断らない"
                            ),
                            "distinct",
                            "partial-null-repeats",
                            "composite-null",
                            "duplicate",
                            "null",
                            "longer-than-new-length"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "referential-action",
                    In("no-action", "cascade", "set-null"),
                    [
                        Out(
                            "set-default",
                            Accept(
                                "範囲の方言（MySQL・Oracle）は SET DEFAULT の外部キーを作らない（SupportsSetDefaultAction が偽）"
                            )
                        ),
                        Out(
                            "on-update",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "ON UPDATE だけを変える作り直しを「そのまま付け直す」か「定義を変える」かに数える形は形の行・期待の行に無い（MySQL だけが ON UPDATE を持つ）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    In("primary-key", "unique", "composite"),
                    [
                        Out(
                            "unnamed-unique-twin",
                            Accept("外部キーの追加の並びは一意制約の双子の身元を読まない")
                        ),
                        Out("no-key", Accept("参照先のキーが無い外部キーは作れない")),
                        .. OutEach(
                            Accept(
                                "SQLite の主キーの宣言の形で、SQLite は範囲の外（並べ替えない）"
                            ),
                            "rowid-alias",
                            "desc-key",
                            "without-rowid"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "column-change",
                    "順位は外部キーの身元（子の表・実効名・列ペアの集合・参照アクション）と候補キーの証明だけで決め、列の変更の種類を読まない"
                ),
                AxisAnswer.Irrelevant(
                    "name-scope",
                    "順位の身元は実効名の一致を見るが、名前の重なりの範囲は判定しない（名前の重なりは選択の除外の規則）"
                )
            ),
            AnswerOnly(
                "fix-g1a",
                "区切り G1a（294a8e7d）の、暗黙コミットの方言で既存の行で断られうる文の前後で外して付け直す制約を全部名指しする枝を答える。同じコミットの SQLite の実行器の読み切り（E1・SqliteScripts）は答えない（漏れ 4PE3＝生成列が読む列の削除を断られうる文に数えない形は review-measure4）",
                SyncPlan,
                ["mysql", "oracle"],
                TransactionalDialectsExcluded(
                    "DDL がトランザクションの中で流れ、断られれば巻き戻るので外した制約が消えたまま残らない"
                ),
                AxisAnswer.Range(
                    "dialect-declaration",
                    Reads(
                        "SyncDialectCapabilities.TransactionalDdl",
                        "偽の方言（MySQL・Oracle）だけで断られた文の前に外した制約が消えたまま残る（D9 が宣言を読む）",
                        ShapeRequired("pa1-widen-unique-over-null-rows")
                    ),
                    Decl(
                        "SyncDialectCapabilities.AlterColumnBlockedByComputedColumn",
                        "真の Oracle は計算列のある表の列の変更を断られうる文に数え、偽の MySQL は数えない"
                    ),
                    Decl(
                        "SyncDialectCapabilities.AddNotNullColumnRequiresEmptyTable",
                        "真の Oracle は行のある表への NOT NULL の列の追加を断られうる文に数え、偽の MySQL は数えない"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    In(
                        "selected",
                        "implicit-fk",
                        "implicit-pk",
                        "implicit-unique",
                        "collateral-fk"
                    ),
                    [
                        Out("table-rebuild", Accept("再構築の方言（SQLite）は範囲の外")),
                        .. OutEach(
                            Accept(
                                "作り直しの外部キーは、断られうる文の前後で外す制約として collateral-fk と同じ数え方を通る"
                            ),
                            "fk-alter-columns",
                            "fk-alter-action",
                            "fk-alter-parent"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "data",
                    In(
                        "no-rows",
                        "distinct",
                        "partial-null-repeats",
                        "composite-null",
                        "duplicate",
                        "null",
                        "longer-than-new-length"
                    ),
                    [
                        Out(
                            "orphan",
                            Accept(
                                "親の無い値で断られる外部キーの追加は外部キーの追加の並び（項目 fix-ah）の腕で、この名指しの一覧に入らない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "referential-action",
                    In("no-action", "set-null"),
                    [
                        Out(
                            "set-default",
                            Accept(
                                "範囲の方言（MySQL・Oracle）は SET DEFAULT の外部キーを作らない（SupportsSetDefaultAction が偽）"
                            )
                        ),
                        .. OutEach(
                            Accept("CASCADE と ON UPDATE は既存の行で断られる文を作らない"),
                            "cascade",
                            "on-update"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    In("primary-key", "unique", "composite", "no-key"),
                    [
                        Out(
                            "unnamed-unique-twin",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "前後で外す一意制約の名指しも同じ身元（UniqueConstraintId）で組み、名前の無い双子が同じ身元になる形は行に無い"
                            )
                        ),
                        .. OutEach(
                            Accept("SQLite の主キーの宣言の形で、SQLite は範囲の外"),
                            "rowid-alias",
                            "desc-key",
                            "without-rowid"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-change",
                    In(
                        "not-null",
                        "type-kind",
                        "integer-width",
                        "string-length",
                        "precision-scale",
                        "fixed-variable-swap"
                    ),
                    [
                        Out(
                            "type-spelling-only",
                            Accept("綴りだけの変更は既存の行で断られうる文にならない")
                        ),
                        Out("nullability", Accept("NULL 許容化は既存の行で断られない")),
                        Out(
                            "drop-column",
                            Accept("列の削除は既存の行で断られない（生成列が読む列は次の水準）")
                        ),
                        Out(
                            "drop-column-read-by-generated",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "生成列が読む列の削除を断られうる文に数えない形（4PE3）。生成器が計算列の読む列を削除の候補から外す"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "name-scope",
                    "名指しは制約の身元で行い、名前の重なりの範囲を判定しない"
                )
            ),
            AnswerOnly(
                "fix-el",
                "区切り EL（96dbf520）の、後ろの 5 つの除外（列が残らない表の列の削除・取込が捨てた物と DB の外の定義で作り直せない表・型の食い違う外部キー・NOT NULL の列への SET NULL）を何も外れなくなる周の中へ入れた枝を答える。SQL Server の SET DEFAULT の警告を同期後の NULL 許容で読む枝は項目 pe3 が答え、この項目は答えない",
                SyncPlan,
                Dialects,
                [],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Decl(
                        "SyncDialectCapabilities.SetNullRequiresNullableChildColumn",
                        "真の方言は NOT NULL の列への SET NULL を周の中で外し、偽の方言は周の後に警告だけを積む"
                    ),
                    Decl(
                        "SyncDialectCapabilities.AllowsDuplicateForeignKeyDefinitions",
                        "偽の Oracle は同じ定義の外部キーの追加を周の中で外し、真の方言は外さない"
                    ),
                    Decl(
                        "SyncDialectCapabilities.ConstraintNameScope",
                        "名前の範囲がスキーマの方言は別の表の同じ名前の制約を周の中で外し、表の中の方言は外さない"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    In("selected", "fk-alter-columns", "implicit-pk"),
                    [
                        Out(
                            "table-rebuild",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "作り直せない表の除外の照らす先は SQLite の期待の行だけで、範囲の逐次 DDL の方言で流れない"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "除外の周は選んだ項目だけを外し、暗黙の文は組み立てが周の後に足す"
                            ),
                            "implicit-fk",
                            "implicit-unique",
                            "collateral-fk"
                        ),
                        .. OutEach(
                            Accept(
                                "型の食い違いの除外は作り直しの理由を問わず同じ規則で、fk-alter-columns が受ける"
                            ),
                            "fk-alter-action",
                            "fk-alter-parent"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant("data", "除外の規則は行の値を読まない"),
                AxisAnswer.Cross(
                    "referential-action",
                    In("set-null", "no-action"),
                    [
                        .. OutEach(
                            Accept("除外の周の規則は CASCADE・ON UPDATE を読まない"),
                            "cascade",
                            "on-update"
                        ),
                        Out(
                            "set-default",
                            Accept(
                                "SET DEFAULT の警告は同期後の NULL 許容の枝で、項目 pe3 が答える"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    In("primary-key", "unique"),
                    [
                        Out(
                            "unnamed-unique-twin",
                            Accept(
                                "名前の重なりの除外は名前のある制約だけを数え、名前の無い双子は判定に入らない"
                            )
                        ),
                        .. OutEach(
                            Accept("除外の規則はキーの列の数を読まない"),
                            "no-key",
                            "composite"
                        ),
                        .. OutEach(
                            Accept(
                                "作り直せない表の除外は取込の警告と DB の外の定義を読み、主キーの宣言の形を読まない"
                            ),
                            "rowid-alias",
                            "desc-key",
                            "without-rowid"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-change",
                    In("drop-column", "type-kind"),
                    [
                        Out(
                            "type-spelling-only",
                            Accept(
                                "型の食い違いの除外は AreSameType で比べ、綴りだけの違いを数えない（期待の行 plan-type-mismatch-equivalent-notation-uses-dialect-normalization は SQL Server だけで流れる）"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "型の食い違いの除外は種類を問わず同じ判定（IsMismatchedUnacceptedPair）で type-kind が受ける"
                            ),
                            "integer-width",
                            "string-length",
                            "fixed-variable-swap",
                            "precision-scale"
                        ),
                        .. OutEach(
                            Accept(
                                "NOT NULL の列への SET NULL は参照アクションの set-null が受ける"
                            ),
                            "nullability",
                            "not-null"
                        ),
                        Out(
                            "drop-column-read-by-generated",
                            Accept("生成列が読む列の削除は除外の規則を通らない")
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "name-scope",
                    In("delimited-name", "same-table", "other-table", "dialect-scope"),
                    [
                        Out(
                            "other-schema",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "周の中で外れた項目と別のスキーマの同じ名前の制約の重なりを判定する形は行に無い（4PB2 の隣）"
                            )
                        ),
                        Out(
                            "other-schema-named-constraint",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "生成器の形 other-schema-same-name は名前つきの制約を持たない（4PB2 の本当の抜けと同じ生成器の水準の不足）"
                            )
                        ),
                    ]
                )
            ),
            AnswerOnly(
                "fix-sq",
                "区切り SQ（acc12357）の、SQLite の再構築で同期後に rowid の別名になり live では別名でなかった写す列の NULL を移送の前に断る枝を答える（入口は主キーの付与・移動・INTEGER への型の変更・複合の主キーの縮小の 4 つ。漏れ 4PC5＝live の INTEGER PRIMARY KEY DESC を別名と取り違える形は review-measure4）",
                SyncPlan,
                ["sqlite"],
                [
                    .. new[] { "sqlserver", "postgresql", "mysql", "oracle" }.Select(
                        target => new RangeExclusion(
                            target,
                            Accept(
                                "主キーの列は NOT NULL で断るので NULL を採番の値へ置き換えない（宣言が常に偽）"
                            ),
                            "SyncDialectCapabilities.SingleColumnPrimaryKeyReplacesNull"
                        )
                    ),
                ],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Decl(
                        "SyncDialectCapabilities.SingleColumnPrimaryKeyReplacesNull",
                        "真の SQLite だけが単一列の INTEGER の主キーで NULL を採番の値へ置き換え、偽の方言は NOT NULL で断る"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    In("table-rebuild"),
                    [
                        Out(
                            "selected",
                            Accept("SQLite の選んだ項目は再構築へ畳まれ、table-rebuild が受ける")
                        ),
                        .. OutEach(
                            Accept(
                                "SQLite は暗黙の外し直しを持たず、外部キーの変更も再構築の合成で行う"
                            ),
                            "implicit-fk",
                            "implicit-pk",
                            "implicit-unique",
                            "collateral-fk",
                            "fk-alter-columns",
                            "fk-alter-action",
                            "fk-alter-parent"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "data",
                    In("null", "no-rows", "distinct"),
                    [
                        .. OutEach(
                            Accept(
                                "ガードは写す列の NULL の有無だけを見る（重複は新しい主キーの UNIQUE の検査が断る別の失敗）"
                            ),
                            "partial-null-repeats",
                            "composite-null",
                            "duplicate"
                        ),
                        .. OutEach(
                            Accept("親の無い値と長さはガードの判定に入らない"),
                            "orphan",
                            "longer-than-new-length"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant("referential-action", "ガードは参照アクションを読まない"),
                AxisAnswer.Cross(
                    "key-kind",
                    In("rowid-alias", "primary-key", "composite", "no-key"),
                    [
                        Out(
                            "unnamed-unique-twin",
                            Accept(
                                "rowid の別名のガードは主キーだけを読み、一意制約の双子を読まない"
                            )
                        ),
                        Out("unique", Accept("一意制約は rowid の別名にならない")),
                        Out(
                            "desc-key",
                            LevelReason.Pending(
                                SqliteSlice,
                                "DESC の主キーを別名と取り違える形（4PC5）。生成器は QuickER の DDL で live を作るので DESC を書けない"
                            )
                        ),
                        Out(
                            "without-rowid",
                            LevelReason.Pending(
                                SqliteSlice,
                                "WITHOUT ROWID の表は rowid を持たず、ガードの判定に入るかを確かめる行が無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-change",
                    In("type-spelling-only", "type-kind"),
                    [
                        .. OutEach(
                            Accept(
                                "別名になるかは宣言の型の綴りと主キーの形だけで決まり、ほかの列の変更はガードの判定に入らない"
                            ),
                            "integer-width",
                            "string-length",
                            "fixed-variable-swap",
                            "precision-scale",
                            "nullability",
                            "not-null",
                            "drop-column",
                            "drop-column-read-by-generated"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant("name-scope", "ガードは制約の名前を読まない")
            ),
            AnswerOnly(
                "old-da03e75",
                "da03e75e の、同じ外部キーを支えうる一意制約を 2 つ以上外すとき UniqueConstraintDropMayBreakForeignKey を同じ値で重ねない枝を答える。同じ警告の Detail の形（区切り c が子の表.外部キー名にした枝・漏れ 4PE5 は review-measure4）は答えない",
                SyncPlan,
                Dialects,
                [],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Decl(
                        "SyncDialectCapabilities.ForeignKeyRequiresLeadingIndex",
                        "真の MySQL は外部キーの先頭の列を並べるキーも支えうるとみなし、偽の方言は同じ列の集合のキーだけを支えうるとみなす"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    In("selected", "implicit-unique"),
                    [
                        .. OutEach(
                            Accept("警告は一意制約の削除だけから作る"),
                            "implicit-fk",
                            "implicit-pk",
                            "collateral-fk",
                            "fk-alter-columns",
                            "fk-alter-action",
                            "fk-alter-parent"
                        ),
                        Out(
                            "table-rebuild",
                            Accept(
                                "再構築の候補キーの喪失は別の規則（ForeignKeysLosingCandidateKeyByTableRebuild）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant("data", "警告の重ね方は行を読まない"),
                AxisAnswer.Irrelevant(
                    "referential-action",
                    "警告の重ね方は参照アクションを読まない"
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    In("unique", "composite"),
                    [
                        Out(
                            "unnamed-unique-twin",
                            Accept("警告の重ね方は警告の値で重ね、外す一意制約の身元を読まない")
                        ),
                        Out("primary-key", Accept("主キーの削除の警告は別の種別")),
                        Out("no-key", Accept("外部キーを支えるキーが無い形は警告を作らない")),
                        .. OutEach(
                            Accept("一意制約の削除の警告は主キーの宣言の形を読まない"),
                            "rowid-alias",
                            "desc-key",
                            "without-rowid"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-change",
                    In("drop-column"),
                    [
                        Out(
                            "type-spelling-only",
                            Accept("綴りだけの変更は一意制約の削除を起こさない")
                        ),
                        .. OutEach(
                            Accept("警告は一意制約の削除の原因（列ごと消えるか）だけを読む"),
                            "type-kind",
                            "integer-width",
                            "string-length",
                            "fixed-variable-swap",
                            "precision-scale",
                            "nullability",
                            "not-null",
                            "drop-column-read-by-generated"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "name-scope",
                    In("same-table", "other-table", "dialect-scope"),
                    [
                        Out(
                            "delimited-name",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "警告の重ね方は Detail の値で重ねるので、ドットを含む名前で別の外部キーの警告が同じ値に畳まれる形（4PE5）は行に無い"
                            )
                        ),
                        Out(
                            "other-schema",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "別のスキーマの子の同じ名前の外部キーを親の表と名前で 1 件に畳まないかは行に無い"
                            )
                        ),
                        Out(
                            "other-schema-named-constraint",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "生成器の形 other-schema-same-name は名前つきの制約を持たない（4PB2 の本当の抜けと同じ生成器の水準の不足）"
                            )
                        ),
                    ]
                )
            ),
        ];

    /// <summary>過去の修正の値の束縛の領域の項目</summary>
    private static IEnumerable<BranchAxisItem> PastFixBindingItems =>
        [
            AnswerOnly(
                "fix-d3",
                "区切り D3（65a951d8）の、PostgreSQL の EF Core 版で値オブジェクトの IN の null を書き換える枝（D6・NpgsqlValueObjectListNulls）を答える。PostgreSQL の date のインターセプター（D1）は項目 ha1・ha2 が、Oracle の既定の decimal（D3）は項目 fix-ct が答え、money の HasColumnType と SQL Server の money の条件（D12・D13）は答えない（漏れ 4HA2＝値の式を 2 回評価する形は review-measure4）",
                ValueBinding,
                ["EfCorePostgreSql"],
                [
                    .. ExcludeTargets(
                        Accept("書き換えは EF Core の実行器の ApplyPredicates だけにある"),
                        null,
                        "AdoSqlServer",
                        "AdoSqlite",
                        "InMemory"
                    ),
                    .. ExcludeTargets(
                        Accept(
                            "書き換えは Npgsql の接続のときだけ（配列のパラメータの要素ごとに値オブジェクトの変換を当てるのは Npgsql）"
                        ),
                        "src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md「PostgreSQL の値オブジェクトの IN の null」",
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCoreMySql",
                        "EfCoreOracle"
                    ),
                    RemoteExcluded,
                ],
                AxisAnswer.Irrelevant(
                    "column-type",
                    "書き換えは値オブジェクトかと要素の null の有無だけを見て、内包型を読まない"
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    In("null-value"),
                    [
                        .. OutEach(
                            Accept("書き換えは要素の null の有無だけを見て、値の端を読まない"),
                            "datetime-kind",
                            "time-of-day",
                            "off-step",
                            "range-edge",
                            "fraction",
                            "integral-decimal",
                            "changed-by-cast",
                            "non-ascii",
                            "bool",
                            "beyond-single-precision"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-count",
                    In("list", "array"),
                    [Out("single", Accept("単一の値は Contains でなく書き換えに入らない"))]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    In("captured", "constant", "lambda"),
                    [
                        Out(
                            "method-call",
                            LevelReason.Pending(
                                EfCoreTriggerSlice,
                                "値オブジェクトの IN の書き換えが値の式を 2 回評価する形（4HA2）"
                            )
                        ),
                        Out(
                            "immutable-array",
                            LevelReason.Pending(
                                EfCoreTriggerSlice,
                                "値オブジェクトの ImmutableArray が MemoryExtensions.Contains に結び付く形を書き換えるかは確かめていない"
                            )
                        ),
                        .. OutEach(
                            Accept("値オブジェクトのリストに値の側の数の変換は無い"),
                            "narrowing-cast",
                            "implicit-char"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    [],
                    [
                        Out(
                            "no-sql-column-type",
                            Accept("EF Core 版は [SqlColumnType] を読まずモデルの列の型で束縛する")
                        ),
                        Out(
                            "column-to-column",
                            Accept("書き換えは値のコレクションの Contains だけに掛かる")
                        ),
                        Out(
                            "value-object",
                            LevelReason.Pending(
                                BindingSlice,
                                "書き換えが掛かる値オブジェクトの列は値の束縛の生成の表の図に無い（4XT2 と同じ漏れた道）"
                            )
                        ),
                        .. OutEach(
                            Accept("書き換えは値オブジェクトの列だけに掛かる"),
                            "plain",
                            "preserving-conversion",
                            "date-part",
                            "narrowing-cast",
                            "sign-cast",
                            "navigation"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("in", "not-in"),
                    [
                        Out("equals-method", Accept("書き換えは Contains だけに掛かる")),
                        .. OutEach(
                            Accept("書き換えは Contains だけに掛かる"),
                            "equal",
                            "not-equal",
                            "ordering",
                            "string-match"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query", "execute-delete"),
                    [
                        Out(
                            "execute-update",
                            LevelReason.Pending(
                                EfCoreTriggerSlice,
                                "ExecuteUpdate の WHERE が ApplyPredicates の書き換えを通るかは docs・行に無い"
                            )
                        ),
                        Out("save-changes", SaveChangesBindsNoComparison),
                    ]
                ),
                BothConditionSources(
                    "値オブジェクトの IN の null の書き換え（null を含むリストの形）"
                ),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "fix-ct",
                "区切り CT（f1cdd9e1）の、SQL Server（区切り D3 で Oracle も）の生成 DbContext の既定の decimal を decimal(38,19) にする規約の枝を答える。SQLite の整数と decimal の等値の書き換えの枝は項目 ha4 が答え、この項目は答えない",
                ValueBinding,
                ["EfCoreSqlServer", "EfCoreOracle"],
                [
                    .. ExcludeTargets(
                        Accept("規約は Database.ProviderName が SQL Server と Oracle のときだけ"),
                        "src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md「SQL Server と Oracle の既定の decimal の型」",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql"
                    ),
                    .. ExcludeTargets(
                        Accept("DbContext の規約は EF Core 版だけにある"),
                        null,
                        "AdoSqlServer",
                        "AdoSqlite",
                        "InMemory"
                    ),
                    RemoteExcluded,
                ],
                AxisAnswer.Cross(
                    "column-type",
                    In("bigint", "int", "decimal"),
                    [
                        Out(
                            "floating",
                            Accept(
                                "C# は浮動小数点の列と decimal の値を暗黙に比べられず、規約の CAST に当たらない"
                            )
                        ),
                        Out(
                            "money",
                            LevelReason.Pending(
                                BindingSlice,
                                "money・smallmoney の列は生成の表と述語の表の図に無い（軸の水準の Pending を引き継ぐ）"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "規約は decimal へ広げる比較の CAST の型で、日時・bool・文字列・バイナリの列は decimal へ広げない"
                            ),
                            "date",
                            "datetime2",
                            "datetime",
                            "smalldatetime",
                            "time",
                            "bit",
                            "string",
                            "binary"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    In("range-edge", "fraction", "integral-decimal"),
                    [
                        Out(
                            "beyond-single-precision",
                            Accept("浮動小数点の値は decimal へ広げる比較にならない")
                        ),
                        Out(
                            "null-value",
                            LevelReason.Pending(
                                EfCoreTriggerSlice,
                                "EF Core 版で null の decimal の値と比べる条件が規約の CAST の型を通らないかは確かめていない"
                            )
                        ),
                        Out(
                            "changed-by-cast",
                            Accept("型変換で値が変わる値は翻訳器の変換の腕（項目 xt4）")
                        ),
                        .. OutEach(
                            Accept("日時・文字列・bool の値は decimal の比較にならない"),
                            "datetime-kind",
                            "time-of-day",
                            "off-step",
                            "non-ascii",
                            "bool"
                        ),
                    ]
                ),
                AxisAnswer.Cross("value-count", In("single", "list", "array"), []),
                AxisAnswer.Cross(
                    "value-shape",
                    In("captured", "constant"),
                    [
                        Out(
                            "method-call",
                            Accept(
                                "メソッド呼び出しの値は事前評価されてパラメータになり captured と同じ"
                            )
                        ),
                        Out("lambda", Accept("ラムダを含む式は SQLite の書き換えの腕（項目 ha4）")),
                        .. OutEach(
                            Accept("規約は CAST の型だけを変え、値の式の形を読まない"),
                            "narrowing-cast",
                            "implicit-char",
                            "immutable-array"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain", "preserving-conversion"),
                    [
                        Out(
                            "no-sql-column-type",
                            Accept("EF Core 版は [SqlColumnType] を読まずモデルの列の型で束縛する")
                        ),
                        Out(
                            "column-to-column",
                            Accept(
                                "整数の列と decimal の列の比べは相手の列の型へ CAST するので規約で直らない（docs の既知の割り切り）"
                            )
                        ),
                        .. OutEach(
                            LevelReason.Pending(
                                EfCoreTriggerSlice,
                                "EF Core 版は列の側の縮める変換・符号だけの変換を折り返さない（efcore-narrowing-column-cast）"
                            ),
                            "narrowing-cast",
                            "sign-cast"
                        ),
                        Out("date-part", Accept("日付部品は日時の列の形で、decimal へ広げない")),
                        Out(
                            "value-object",
                            LevelReason.Pending(
                                BindingSlice,
                                "値オブジェクトの列の Fluent の桁指定は規約と別の腕で、値の束縛の生成の表の図に無い"
                            )
                        ),
                        Out("navigation", Accept("ナビゲーションは翻訳不能として断る")),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("equal", "not-equal", "ordering", "in", "not-in"),
                    [
                        Out(
                            "equals-method",
                            LevelReason.Pending(
                                EfCoreTriggerSlice,
                                "bigint の列の Equals(decimal) の CAST の型は確かめていない"
                            )
                        ),
                        Out(
                            "string-match",
                            Accept("文字列一致は文字列の列の比べ方で、decimal へ広げない")
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query", "execute-delete", "execute-update"),
                    [
                        Out(
                            "save-changes",
                            Accept(
                                "規約はプロパティの列の型を変えず、SaveChanges は比べる値を束縛しない"
                            )
                        ),
                    ]
                ),
                BothConditionSources("bigint の列と decimal の型トークンのパラメータの比べ"),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "fix-0924",
                "2026-09-24 の修正（6595de86）の、NULL 許容の値オブジェクトの列への順序比較に簡易 DSL の発行器が「列が NULL でない」を足す枝（Q3）を答える。同じコミットのほかの約 40 項目の枝は答えない（漏れ 4XT2＝手書きの LINQ の同じ形を翻訳器が col < @p にする形は review-measure4）",
                ValueBinding,
                [.. RuntimeTargets.Where(target => target != "Remote")],
                [RemoteExcluded],
                AxisAnswer.Irrelevant(
                    "column-type",
                    "発行器は値オブジェクトの列の順序比較の形だけで前提を足し、内包型を読まない"
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    In("null-value"),
                    [
                        .. OutEach(
                            Accept("前提は NULL の行のためで、比べる値の端を読まない"),
                            "datetime-kind",
                            "time-of-day",
                            "off-step",
                            "range-edge",
                            "fraction",
                            "integral-decimal",
                            "changed-by-cast",
                            "non-ascii",
                            "bool",
                            "beyond-single-precision"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-count",
                    In("single"),
                    [.. OutEach(Accept("IN は順序比較でなく、前提の腕に入らない"), "list", "array")]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    In("captured", "constant"),
                    [
                        Out(
                            "method-call",
                            Accept("メソッド呼び出しの値は事前評価され captured と同じ")
                        ),
                        .. OutEach(
                            Accept("値オブジェクトの順序比較の値の形に当たらない"),
                            "lambda",
                            "narrowing-cast",
                            "implicit-char",
                            "immutable-array"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain"),
                    [
                        Out(
                            "no-sql-column-type",
                            Accept(
                                "発行器は生成した値オブジェクトの列の条件だけを書き、手書きの [Column] の列の条件を発行しない"
                            )
                        ),
                        Out(
                            "column-to-column",
                            Accept(
                                "発行器の前提は値と比べる順序比較に足し、列どうしの比べを書かない"
                            )
                        ),
                        Out(
                            "value-object",
                            LevelReason.Pending(
                                BindingSlice,
                                "値の束縛の生成の表の図は値オブジェクトを持たない（4XT2）"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "値オブジェクトの列の形でない（plain は NULL 許容の素の列の対照）"
                            ),
                            "preserving-conversion",
                            "date-part",
                            "narrowing-cast",
                            "sign-cast"
                        ),
                        Out("navigation", Accept("ナビゲーションは翻訳不能として断る")),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("ordering"),
                    [
                        Out(
                            "equals-method",
                            Accept(
                                "発行器は簡易 DSL の順序比較にだけ前提を足し、Equals のメソッドの形を書かない"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "等値の NULL の補償は翻訳器の別の腕（src/QuickER.Runtime/CLAUDE.md「式の翻訳と NULL 補償」）"
                            ),
                            "equal",
                            "not-equal"
                        ),
                        .. OutEach(Accept("IN・NOT IN は順序比較でない"), "in", "not-in"),
                        Out("string-match", Accept("文字列一致の NULL 許容の連言は別の不変条件")),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query", "execute-delete"),
                    [
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                    ]
                ),
                AxisAnswer.Cross(
                    "condition-source",
                    [],
                    [
                        Out(
                            "dsl-emitter",
                            LevelReason.Pending(
                                BindingSlice,
                                "直した枝は発行器の条件の前提だが、簡易 DSL の総当たりの単位は札の対象の表でないので照らす先にできない（決めること 13 の札の外の道）"
                            )
                        ),
                        Out(
                            "hand-written-linq",
                            LevelReason.Pending(
                                BindingSlice,
                                "手で書いた LINQ の同じ形（NULL 許容の値オブジェクトの列の順序比較）を翻訳器が col < @p にして NULL の行を落とす形（4XT2・review-measure4）は、値オブジェクトを持たない述語の表・値の束縛の生成の表に無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "old-ac0aecc",
                "区切り SD（ac0aecc4）の、datetime・smalldatetime の列と比べる値の束縛（QuickER 版の QueryValueFits の枝と、EF Core 版の SqlServerQueryParameterInterceptor の写し）の枝を答える。EF Core 版の保存の丸め（F1・F2）は書く値の規則で、比べる値の束縛の外なので答えない",
                ValueBinding,
                ["AdoSqlServer", "EfCoreSqlServer"],
                [
                    .. ExcludeTargets(
                        Accept(
                            "datetime・smalldatetime は SQL Server の型（SQLite の型マッパーは smalldatetime を string に写す）"
                        ),
                        null,
                        "AdoSqlite",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle"
                    ),
                    .. ExcludeTargets(
                        Accept("インメモリは C# の意味論そのもので、束縛を持たない"),
                        null,
                        "InMemory"
                    ),
                    RemoteExcluded,
                ],
                AxisAnswer.Cross(
                    "column-type",
                    In("datetime", "smalldatetime", "datetime2", "date"),
                    [
                        Out("floating", Accept("浮動小数点の列は日時の値と比べない")),
                        .. OutEach(
                            Accept("datetime・smalldatetime の枝は日時の列だけが持つ"),
                            "time",
                            "int",
                            "bigint",
                            "decimal",
                            "money",
                            "bit",
                            "string",
                            "binary"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    In("off-step", "range-edge", "time-of-day"),
                    [
                        Out("beyond-single-precision", Accept("単精度の値は日時の値でない")),
                        Out(
                            "null-value",
                            LevelReason.Pending(
                                EfCoreTriggerSlice,
                                "QuickER 版は値の側の null を IS NULL へ補償する（src/QuickER.Runtime/CLAUDE.md「式の翻訳と NULL 補償」）が、範囲の EF Core 版のインターセプターが null の値を datetime の枝に通さないかは確かめていない"
                            )
                        ),
                        Out("datetime-kind", Accept("SQL Server の束縛は Kind を読まない")),
                        .. OutEach(
                            Accept("日時の値でない値は datetime の枝に当たらない"),
                            "fraction",
                            "integral-decimal",
                            "changed-by-cast",
                            "non-ascii",
                            "bool"
                        ),
                    ]
                ),
                AxisAnswer.Cross("value-count", In("single", "list", "array"), []),
                AxisAnswer.Cross(
                    "value-shape",
                    In("captured"),
                    [
                        Out(
                            "constant",
                            LevelReason.Pending(
                                EfCoreTriggerSlice,
                                "EF Core 版は DateTime の定数をリテラルで書きインターセプターを通らない見込みで、定数 × datetime の行で確かめていない"
                            )
                        ),
                        Out(
                            "method-call",
                            Accept("メソッド呼び出しの値は事前評価され captured と同じ")
                        ),
                        Out(
                            "immutable-array",
                            Accept(
                                "ImmutableArray の Contains は List の IN と同じ束縛の腕で、list の水準が受ける"
                            )
                        ),
                        Out("lambda", Accept("ラムダを含む式は SQLite の書き換えの腕")),
                        .. OutEach(
                            Accept("値を変える型変換と char の暗黙の変換は数の値の形"),
                            "narrowing-cast",
                            "implicit-char"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain", "date-part"),
                    [
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                BindingSlice,
                                "QueryValueFits は [SqlColumnType] から列の型を読み、手書きの [Column] の datetime の列の形は行に無い（4XB2 の隣）"
                            )
                        ),
                        Out(
                            "column-to-column",
                            Accept("列どうしの比べは値を束縛せず、datetime の束縛の枝に入らない")
                        ),
                        Out(
                            "preserving-conversion",
                            Accept("値を保つ明示の変換は数の列の形（isValid）")
                        ),
                        .. OutEach(
                            Accept("値を変える変換と符号だけの変換は数の列の形"),
                            "narrowing-cast",
                            "sign-cast"
                        ),
                        Out(
                            "value-object",
                            LevelReason.Pending(
                                BindingSlice,
                                "値オブジェクトの datetime の列は値の束縛の生成の表の図に無い（4XT2 と同じ漏れた道）"
                            )
                        ),
                        Out("navigation", Accept("ナビゲーションは翻訳不能として断る")),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("equal", "not-equal", "ordering", "in", "not-in"),
                    [
                        Out(
                            "equals-method",
                            LevelReason.Pending(
                                BindingSlice,
                                "Equals のメソッドの形が datetime・smalldatetime の束縛の枝を通るかは行に無い（4XT4 の隣）"
                            )
                        ),
                        Out(
                            "string-match",
                            Accept("文字列一致は文字列の列の比べ方で、日時の値に当たらない")
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query", "execute-delete"),
                    [
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                    ]
                ),
                BothConditionSources(
                    "datetime・smalldatetime の列と比べる値の束縛（網羅の単位 coverage-sqlserver-legacy-datetime）"
                ),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "old-758cbbf",
                "区切り DF（758cbbf0）の、浮動小数点の比較を C# にそろえる枝（SQL Server の real の列と比べる double・整数の列と浮動小数点の値の束縛・SQLite の AsFloatingColumn と浮動小数点の列と比べる long・PostgreSQL の EF Core 版の float のリテラルの持ち上げ）を答える。Equals のメソッドの形がこれらの補いを通らない枝（漏れ 4XT4 は review-measure4）は答えない",
                ValueBinding,
                ["AdoSqlServer", "AdoSqlite", "EfCorePostgreSql"],
                [
                    new(
                        "EfCoreSqlServer",
                        Accept(
                            "EF Core は整数・浮動小数点の値を C# の型で送るので、もとから C# と同じ答え（枝を足さない）"
                        )
                    ),
                    new(
                        "EfCoreSqlite",
                        Accept("SQLite に単精度の型が無い（docs の既知の割り切り F6）")
                    ),
                    new("EfCoreMySql", Accept("float の列の比べ方は docs の既知の割り切り F8")),
                    new("EfCoreOracle", Accept("NUMBER 系の FLOAT は docs の既知の割り切り F9")),
                    new("InMemory", Accept("インメモリは C# の意味論そのもので、束縛を持たない")),
                    RemoteExcluded,
                ],
                AxisAnswer.Cross(
                    "column-type",
                    In("int", "bigint"),
                    [
                        Out(
                            "floating",
                            LevelReason.Pending(
                                BindingSlice,
                                "real・float・double の列と比べる値の束縛（SQL Server の real の列・SQLite の浮動小数点の列と long）は値の束縛の生成の表と述語の表の図に無い（簡易 DSL の総当たりだけが持つ）"
                            )
                        ),
                        Out(
                            "decimal",
                            Accept(
                                "decimal の列と double の値は QueryValueFits の decimal の枝で別"
                            )
                        ),
                        .. OutEach(
                            Accept("数の列でない列は浮動小数点の値と比べない"),
                            "date",
                            "datetime2",
                            "datetime",
                            "smalldatetime",
                            "time",
                            "money",
                            "bit",
                            "string",
                            "binary"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    In("range-edge", "fraction"),
                    [
                        Out(
                            "beyond-single-precision",
                            LevelReason.Pending(
                                BindingSlice,
                                "real の列と比べる単精度で正確でない double（QueryValueFits の real の枝）は値の束縛の生成の表と述語の表の図に無い"
                            )
                        ),
                        Out(
                            "null-value",
                            LevelReason.Pending(
                                EfCoreTriggerSlice,
                                "QuickER 版は値の側の null を IS NULL へ補償する（src/QuickER.Runtime/CLAUDE.md「式の翻訳と NULL 補償」）が、範囲の EF Core 版（PostgreSQL の float のリテラルの持ち上げ）の null の値の扱いは確かめていない"
                            )
                        ),
                        Out("integral-decimal", Accept("decimal の値の腕（項目 p1）")),
                        Out("changed-by-cast", Accept("値の側の変換は項目 xt4 の腕")),
                        .. OutEach(
                            Accept("日時・文字列・bool の値は浮動小数点の比較にならない"),
                            "datetime-kind",
                            "time-of-day",
                            "off-step",
                            "non-ascii",
                            "bool"
                        ),
                    ]
                ),
                AxisAnswer.Cross("value-count", In("single", "list", "array"), []),
                AxisAnswer.Cross(
                    "value-shape",
                    In("captured", "constant", "narrowing-cast"),
                    [
                        Out(
                            "method-call",
                            Accept("メソッド呼び出しの値は事前評価され captured と同じ")
                        ),
                        Out("lambda", Accept("ラムダを含む式は EF Core の SQLite の書き換えの腕")),
                        Out(
                            "implicit-char",
                            Accept("char は整数の値で、浮動小数点の束縛の腕に当たらない")
                        ),
                        Out("immutable-array", Accept("ImmutableArray は配列と同じ IN の組み立て")),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain", "preserving-conversion"),
                    [
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                BindingSlice,
                                "QuickER 版の浮動小数点の束縛は [SqlColumnType] から列の型を読み、手書きの [Column] の列の形は行に無い"
                            )
                        ),
                        Out(
                            "column-to-column",
                            LevelReason.Pending(
                                BindingSlice,
                                "整数の列と浮動小数点の列の比べ（SQLite の AsFloatingColumn の列どうしの腕）は行に無い"
                            )
                        ),
                        Out("date-part", Accept("日付部品は日時の列の形")),
                        .. OutEach(
                            Accept("列の側の値を変える変換は名指しで断る（項目 xt4）"),
                            "narrowing-cast",
                            "sign-cast"
                        ),
                        Out(
                            "value-object",
                            LevelReason.Pending(
                                BindingSlice,
                                "値オブジェクトの数の列と浮動小数点の値は値の束縛の生成の表の図に無い（4XT2 と同じ漏れた道）"
                            )
                        ),
                        Out("navigation", Accept("ナビゲーションは翻訳不能として断る")),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("equal", "not-equal", "ordering", "in", "not-in"),
                    [
                        Out(
                            "equals-method",
                            LevelReason.Pending(
                                BindingSlice,
                                "Equals のメソッドの形が浮動小数点の補い（AsFloatingColumn ほか）を通らない形（4XT4・review-measure4）は行に無い"
                            )
                        ),
                        Out("string-match", Accept("文字列一致は文字列の列の比べ方")),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query", "execute-delete"),
                    [
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                    ]
                ),
                BothConditionSources("浮動小数点の比べ（総当たりの浮動小数点の単位）"),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "old-ebaa63d",
                "区切り TS（ebaa63df）の、SQL Server の QuickER 版で time の列と範囲の外の TimeSpan（負の値・1 日以上）の比較を C# の答えの条件へ畳む枝を答える。Equals のメソッドの形がこの畳みを通らない枝（漏れ 4XT4 は review-measure4）は答えない",
                ValueBinding,
                ["AdoSqlServer"],
                [
                    new(
                        "EfCoreSqlServer",
                        Accept(
                            "SqlClient が time のパラメータの範囲の外を断り、比べられるほかの型が無い（docs の既知の割り切り）"
                        )
                    ),
                    new(
                        "EfCorePostgreSql",
                        Accept(
                            "PostgreSQL のインターセプターの time の枝（範囲の外は値の型の interval で送る）が受ける"
                        )
                    ),
                    new(
                        "AdoSqlite",
                        Accept("SQLite は TimeSpan を文字列で持つ（docs の既知の割り切り T1）")
                    ),
                    new(
                        "EfCoreSqlite",
                        Accept(
                            "SQLite の EF Core 版は TimeSpan の順序比較を断る（docs の既知の割り切り T2）"
                        )
                    ),
                    new(
                        "EfCoreMySql",
                        Accept("MySQL は ±838:59:59 の外を端へ丸める（docs の既知の割り切り T4）")
                    ),
                    new("EfCoreOracle", Accept("Oracle の型マッパーに TimeSpan へ写す型が無い")),
                    new("InMemory", Accept("インメモリは C# の意味論そのもので、畳む枝を持たない")),
                    RemoteExcluded,
                ],
                AxisAnswer.Cross(
                    "column-type",
                    In("time"),
                    [
                        Out("floating", Accept("範囲の外の TimeSpan の畳みは time の列だけが持つ")),
                        .. OutEach(
                            Accept("範囲の外の TimeSpan の畳みは time の列だけが持つ"),
                            "date",
                            "datetime2",
                            "datetime",
                            "smalldatetime",
                            "int",
                            "bigint",
                            "decimal",
                            "money",
                            "bit",
                            "string",
                            "binary"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    In("range-edge"),
                    [
                        Out("beyond-single-precision", Accept("単精度の値は TimeSpan の値でない")),
                        Out(
                            "null-value",
                            Accept(
                                "値の側の null は翻訳器が IS NULL へ補償し、範囲の外の TimeSpan の畳みに入らない（src/QuickER.Runtime/CLAUDE.md「式の翻訳と NULL 補償」）"
                            )
                        ),
                        .. OutEach(
                            Accept("DateTime の値の端で、TimeSpan の値でない"),
                            "datetime-kind",
                            "time-of-day",
                            "off-step"
                        ),
                        .. OutEach(
                            Accept("TimeSpan の値でない"),
                            "fraction",
                            "integral-decimal",
                            "changed-by-cast",
                            "non-ascii",
                            "bool"
                        ),
                    ]
                ),
                AxisAnswer.Cross("value-count", In("single", "list", "array"), []),
                AxisAnswer.Cross(
                    "value-shape",
                    In("captured", "constant"),
                    [
                        Out(
                            "method-call",
                            Accept("メソッド呼び出しの値は事前評価され captured と同じ")
                        ),
                        .. OutEach(
                            Accept("TimeSpan の値の形に当たらない"),
                            "lambda",
                            "narrowing-cast",
                            "implicit-char",
                            "immutable-array"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain"),
                    [
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                BindingSlice,
                                "範囲の外の TimeSpan の畳みは [SqlColumnType] の time を読み、手書きの [Column] の列の形は行に無い"
                            )
                        ),
                        Out(
                            "column-to-column",
                            Accept(
                                "time の列どうしの比べは値を束縛せず、範囲の外の TimeSpan の畳みに入らない"
                            )
                        ),
                        Out(
                            "preserving-conversion",
                            Accept("time の列の値を保つ変換は無い（Nullable への持ち上げは外す）")
                        ),
                        Out(
                            "date-part",
                            LevelReason.Pending(
                                BindingSlice,
                                "日付部品 TimeOfDay と範囲の外の TimeSpan の比較は行に無い"
                            )
                        ),
                        .. OutEach(
                            Accept("値を変える変換と符号だけの変換は数の列の形"),
                            "narrowing-cast",
                            "sign-cast"
                        ),
                        Out(
                            "value-object",
                            LevelReason.Pending(
                                BindingSlice,
                                "値オブジェクトの time の列は値の束縛の生成の表の図に無い（4XT2 と同じ漏れた道）"
                            )
                        ),
                        Out("navigation", Accept("ナビゲーションは翻訳不能として断る")),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("equal", "not-equal", "ordering", "in", "not-in"),
                    [
                        Out(
                            "equals-method",
                            LevelReason.Pending(
                                BindingSlice,
                                "Equals のメソッドの形が範囲の外の TimeSpan の畳みを通らない形（4XT4・review-measure4）は行に無い"
                            )
                        ),
                        Out("string-match", Accept("文字列一致は文字列の列の比べ方")),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query", "execute-delete"),
                    [
                        Out("execute-update", Accept("QuickER 版に ExecuteUpdate の経路は無い")),
                        Out("save-changes", SaveChangesBindsNoComparison),
                    ]
                ),
                BothConditionSources(
                    "time の列と範囲の外の TimeSpan の畳み（網羅の単位 coverage-sqlserver-timespan-out-of-day）"
                ),
                AxisAnswer.Range("backend")
            ),
        ];

    /// <summary>古い修正の同期のエンジンの領域の項目</summary>
    private static IEnumerable<BranchAxisItem> PastFixSyncEngineItems =>
        [
            AnswerOnly(
                "old-07e46b1",
                "双方向同期のエンジンの置き換え（07e46b14）の、Save フックの After の文脈の blob の書き込みを観測者でなく記録のトリガーで記録する形にした枝（_06 の部分）を答える。エンジン全体の置き換えのほかの枝は答えない（今の同期のエンジンの軸そのものが受ける）",
                SyncEngine,
                ["Direct"],
                [
                    .. new[] { "Http", "SqlServer", "SqlServerHttp" }.Select(
                        target => new RangeExclusion(
                            target,
                            Accept(
                                "記録は端末の SQLite のトリガーで決まり、転送に依らない（直結が代表）"
                            )
                        )
                    ),
                ],
                AxisAnswer.Cross(
                    "statement",
                    In("inside-save-hook", "graph-save", "stream"),
                    [
                        .. OutEach(
                            Accept(
                                "Save フックはグラフ保存の 2 形態だけで発火する（src/QuickER.Runtime/CLAUDE.md「Save フック」）"
                            ),
                            "repository-row",
                            "bulk-insert"
                        ),
                        Out(
                            "raw-sql",
                            Accept("今の行はフックの外の生の SQL で、フックの書き込みの腕と別")
                        ),
                        .. OutEach(
                            Accept("フックの書き込みは 1 行 1 列の Stream"),
                            "key-and-blob-in-one-statement",
                            "rows-in-one-statement"
                        ),
                        Out("untracked", Accept("記録させない書き込みは別の口")),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "timing",
                    "フックの書き込みは保存と同じトランザクションの中で記録され、同期の実行の時点を読まない"
                ),
                AxisAnswer.Cross(
                    "intermediate-state",
                    In("unsent"),
                    [
                        Out(
                            "owed-blob",
                            LevelReason.Pending(
                                SyncEngineSlice,
                                "写し待ちの blob を持つ行へフックが blob を書く形は記録の表に無い（4A1 の「写し待ち × 同じ文」の隣）"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "記録のトリガーは行の状態の表の未送信の印を立てるだけで、捨てた・保留・失敗の後の状態を読まない"
                            ),
                            "discarded",
                            "held",
                            "after-failed-run"
                        ),
                        Out("applying-flag-left", Accept("残った適用中の印は開くたびの確認が戻す")),
                    ]
                ),
                AxisAnswer.Range("transport"),
                AxisAnswer.Irrelevant("policy-mode", "記録はポリシーとモードを読まない"),
                AxisAnswer.Cross(
                    "table-shape",
                    In("blob-columns", "int-key"),
                    [
                        .. OutEach(
                            Accept("列のトリガーの名指しはキーの型と表の関係に依らない"),
                            "text-key",
                            "datetime-key",
                            "value-object-key",
                            "versionless",
                            "self-reference",
                            "cross-table-cycle"
                        ),
                    ]
                )
            ),
        ];

    /// <summary>SQLite の判定の領域の答えだけの項目</summary>
    private static IEnumerable<BranchAxisItem> SqliteJudgmentAnswerOnlyItems =>
        [
            SqliteAnswerOnly(
                "4xs1",
                "SQLite の取込・計画の写し・再構築の同期スクリプト・実行器のトリガーの判定が sqlite_master の原文を丸ごと流し、writable_schema で後ろに足した ATTACH・VACUUM INTO・ほかの表への書き込みが取込だけで実行された（review-measure4 v7・区切り XS1 で直した）",
                AxisAnswer.Cross(
                    "object-kind",
                    In("table", "view", "trigger", "index", "partial-index"),
                    [
                        Out(
                            "expression-index",
                            Accept(
                                "式の索引の原文も索引の原文と同じく 1 つの CREATE 文かだけで判定し、式の形で分岐しない（index の水準と同じ腕）"
                            )
                        ),
                        Out(
                            "generated-column",
                            Accept(
                                "生成列は表の原文の一部で、表の原文の判定（table の水準）と同じ文を通る"
                            )
                        ),
                        Out(
                            "upsert-target",
                            Accept(
                                "UPSERT の的はトリガーの原文の中の句で、原文の判定はトリガーの原文として 1 回だけ見る（trigger の水準）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "copyability",
                    "原文の判定（SqliteSchemaText）は原文を読む所で 1 つの CREATE 文かだけを見て、写しへ写せるか（DB の外の照合順序・関数）を読まない"
                ),
                AxisAnswer.Irrelevant(
                    "name-form",
                    "原文の判定は文の区切りだけを読み、依存の物が読む名前の形を読まない（引用した識別子の中のセミコロンは正規の原文の行が対照で持つ）"
                ),
                AxisAnswer.Cross(
                    "change",
                    In("add-column", "type-change-other-column"),
                    [
                        Out(
                            "drop-read-column",
                            Accept(
                                "列の削除も作り直しで、型の変更と同じ再構築の同期スクリプトの経路を通る（判定は原文を読む所の 1 回）"
                            )
                        ),
                        Out(
                            "drop-other-column",
                            Accept(
                                "ほかの列の削除も作り直しで、型の変更と同じ再構築の同期スクリプトの経路を通る（判定は原文を読む所の 1 回）"
                            )
                        ),
                        Out(
                            "drop-table",
                            Accept(
                                "表の削除は原文を流さない（写しも作り直しも作らない）ので、判定の後ろに原文を流す経路が無い"
                            )
                        ),
                        Out(
                            "compensating-across-tables",
                            Accept(
                                "表をまたいで補う変更はビューの計画全体の判定の形で、原文の判定は変更の組を読まない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "timing",
                    "判定するのは同期の前から DB に在る物の原文だけで、同じ同期で作る物は QuickER の DDL が書くので判定の相手でない"
                ),
                AxisAnswer.Cross(
                    "trailing-statement",
                    In(
                        "none",
                        "attach",
                        "vacuum-into",
                        "write-other-table",
                        "pragma",
                        "open-comment"
                    ),
                    []
                ),
                AxisAnswer.Irrelevant(
                    "key-collation",
                    "原文の判定は UPSERT の的のキーの照合順序と種類を読まない"
                )
            ),
            SqliteAnswerOnly(
                "4xs2",
                "計画の段の写しが同期の前のトリガー・ビューを DB の索引を作る前に測り、一意索引を的にする UPSERT のトリガーを前から壊れていると数えて、トリガーが読む列の削除を名指しせず実行器が同期全体を巻き戻した（review-measure4 v7・区切り d の退行）",
                AxisAnswer.Cross(
                    "object-kind",
                    In("trigger", "upsert-target", "index", "partial-index", "expression-index"),
                    [
                        Out(
                            "table",
                            Accept(
                                "判定の相手は表へ書くトリガーと的のキーの索引で、表の原文は写しで先に作る"
                            )
                        ),
                        Out(
                            "view",
                            Accept(
                                "ビューは索引の有無で読めるかが変わらず、索引を作る時点で答えが変わらない"
                            )
                        ),
                        Out(
                            "generated-column",
                            Accept("生成列は表の原文の中で表と一緒に作り、作る時点を索引と分けない")
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "copyability",
                    In("copyable"),
                    [
                        .. OutEach(
                            LevelReason.Pending(
                                SqliteSlice,
                                "写せない表（名前だけの表で置く表）の一意索引を的にする UPSERT のトリガーを同期の前に測る行が無い"
                            ),
                            "column-collation",
                            "check-function",
                            "stored-generated-function"
                        ),
                        Out(
                            "index-collation",
                            Accept(
                                "DB の外の照合順序・関数の索引は同期の前に写しで作れず数えない（src/QuickER.Provider.Sqlite/CLAUDE.md「計画の段のビュー・トリガー・索引の判定」）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "name-form",
                    "トリガーを測る時点（索引を作った後）は名前の形を読まない（名前の形は項目 xs2）"
                ),
                AxisAnswer.Cross(
                    "change",
                    In(
                        "add-column",
                        "drop-read-column",
                        "drop-other-column",
                        "type-change-other-column"
                    ),
                    [
                        Out(
                            "drop-table",
                            LevelReason.Pending(
                                SqliteSlice,
                                "的のキーの表を消す形（同じ同期で消える一意索引を的にするトリガー）は表 H の行に無い"
                            )
                        ),
                        Out(
                            "compensating-across-tables",
                            Accept(
                                "表をまたいで補う変更はビューの計画全体と表ごとの判定の突き合わせ（項目 pc1）で、測る時点と別"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "timing",
                    In("existing-before-sync"),
                    [
                        Out(
                            "made-by-same-sync",
                            Accept(
                                "同じ同期のキーの変更で作る的は同期の後の状態の判定で、同期の前の状態を測る時点の分岐を通らない"
                            )
                        ),
                        Out(
                            "dropped-in-same-sync",
                            LevelReason.Pending(
                                SqliteSlice,
                                "同じ同期で消える一意索引を的にするトリガー（前の状態の測る時点と後の状態の消え方の組）は表 H の行に無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "後ろに続く文は原文の判定（項目 4xs1）の軸で、正規の原文だけを使う表 H の判定の時点に関係しない"
                ),
                AxisAnswer.Cross(
                    "key-collation",
                    In(
                        "unique-index",
                        "partial-unique-index",
                        "unique",
                        "rtrim",
                        "without-target-collate"
                    ),
                    [
                        Out(
                            "primary-key",
                            Accept(
                                "主キーは表を作る文の中で表と一緒に作り、索引を作る時点の前後で答えが変わらない（表 D の主キーの行が項目 xs4 の対照で持つ）"
                            )
                        ),
                    ]
                )
            ),
            SqliteAnswerOnly(
                "xs1",
                "写しの DB に置けない表（列の COLLATE・CHECK・格納の生成列が DB の外の物を使う）の索引が局所の判定から抜け、DB の外の照合順序・関数を書いた索引のある表の作り直しが外されずに名指しなしで巻き戻った（review-measure3 v6）",
                AxisAnswer.Cross(
                    "object-kind",
                    In("index", "expression-index", "partial-index"),
                    [
                        Out(
                            "table",
                            Accept(
                                "作り直しを止めるのは表の索引で、表の原文そのものは写せない表として名前だけで置く（copyability の軸）"
                            )
                        ),
                        Out(
                            "view",
                            Accept(
                                "ビューは表の作り直しを止めない（写せない表の上のビューは読めるかの判定の側で、項目 xs3）"
                            )
                        ),
                        Out(
                            "trigger",
                            Accept(
                                "トリガーは表の作り直しを止めない（写せない表の上のトリガーは発火できるかの判定の側で、項目 xs3）"
                            )
                        ),
                        Out(
                            "generated-column",
                            Accept(
                                "関数の仮想の生成列は表の作り直しを全部外す別の腕（SqliteRebuildBlockers の生成列）で、索引の局所の判定と別"
                            )
                        ),
                        Out(
                            "upsert-target",
                            Accept(
                                "UPSERT の的は作り直しを止める判定の相手でない（トリガーの判定の側）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "copyability",
                    In(
                        "column-collation",
                        "check-function",
                        "stored-generated-function",
                        "copyable",
                        "index-collation"
                    ),
                    []
                ),
                AxisAnswer.Irrelevant(
                    "name-form",
                    "作り直しを止める判定は索引が使う照合順序・関数を見て、名前の形を読まない（名前の形は項目 xs2）"
                ),
                AxisAnswer.Cross(
                    "change",
                    In("type-change-other-column"),
                    [
                        Out(
                            "add-column",
                            Accept(
                                "列の追加は作り直さない（列の追加の文）ので、作り直しを止める判定を通らない"
                            )
                        ),
                        Out(
                            "drop-read-column",
                            LevelReason.Pending(
                                SqliteSlice,
                                "DB の外の照合順序・関数の索引が読む列を消す作り直しは表 A の行に無い（表 A は読まない列の型の変更だけ）"
                            )
                        ),
                        Out(
                            "drop-other-column",
                            Accept(
                                "ほかの列の削除も作り直しで、型の変更と同じく作り直しを止める判定を通る（type-change-other-column の水準が同じ腕）"
                            )
                        ),
                        Out(
                            "drop-table",
                            Accept("表の削除は作り直さず、作り直しを止める判定を通らない")
                        ),
                        Out(
                            "compensating-across-tables",
                            Accept(
                                "表をまたいで補う変更はビューの計画全体の判定の形で、作り直しを止める判定は変更の組を読まない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "timing",
                    In("existing-before-sync"),
                    [
                        Out(
                            "made-by-same-sync",
                            Accept(
                                "同じ同期で作る索引は QuickER の DDL が書き、DB の外の照合順序・関数を使わない"
                            )
                        ),
                        Out(
                            "dropped-in-same-sync",
                            Accept(
                                "同じ同期で消える表は作り直さないので、その表の作り直しを止める局所の判定を通らない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "後ろに続く文は原文の判定（項目 4xs1）の軸で、正規の原文の表 A の判定に関係しない"
                ),
                AxisAnswer.Irrelevant(
                    "key-collation",
                    "作り直しを止める判定は UPSERT の的のキーを読まない"
                )
            ),
            SqliteAnswerOnly(
                "xs2",
                "置き換えの表を図の名前（前後の空白を除いた名前・大文字小文字のぶつかりで捨てた列が無い）で作るので、DB の綴りで読むビュー・トリガー・索引を偽に壊れると数え、列の追加を外した（review-measure3 v6）",
                AxisAnswer.Cross(
                    "object-kind",
                    In("view", "trigger", "index"),
                    [
                        Out(
                            "table",
                            Accept(
                                "名前の形で置き換えるのは表の写しで、判定の相手はその上のビュー・トリガー・索引"
                            )
                        ),
                        .. OutEach(
                            LevelReason.Pending(
                                SqliteSlice,
                                "名前の形の列（前後の空白・大文字小文字だけ違う双子・ASCII の外）を読む式の索引・部分索引・生成列・UPSERT の的は表 C の行に無い"
                            ),
                            "expression-index",
                            "partial-index",
                            "generated-column",
                            "upsert-target"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "copyability",
                    In("copyable"),
                    [
                        .. OutEach(
                            LevelReason.Pending(
                                SqliteSlice,
                                "写せない表（名前だけの表で置く表）の名前の形の列を読む物は表 C の行に無い"
                            ),
                            "column-collation",
                            "check-function",
                            "stored-generated-function"
                        ),
                        Out(
                            "index-collation",
                            Accept(
                                "DB の外の照合順序・関数の索引は同期の前に写しで作れず数えない（src/QuickER.Provider.Sqlite/CLAUDE.md「計画の段のビュー・トリガー・索引の判定」）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "name-form",
                    In("plain", "padded", "case-twin", "non-ascii"),
                    [
                        Out(
                            "non-ascii-case-twin-object-name",
                            LevelReason.Pending(
                                SqliteSlice,
                                "大文字小文字だけ違う表名・索引名の双子を置き換えの表の名前で写す形は表 C の行に無い（表 C の双子は列名）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "change",
                    In("add-column", "drop-other-column"),
                    [
                        Out(
                            "drop-read-column",
                            LevelReason.Pending(
                                SqliteSlice,
                                "名前の形の列そのものを消す形は表 C の行に無い"
                            )
                        ),
                        Out(
                            "type-change-other-column",
                            Accept(
                                "ほかの列の型の変更は作り直しで、drop-other-column と同じく取込が捨てた物のある表の作り直しの外れ方を通る"
                            )
                        ),
                        Out(
                            "drop-table",
                            Accept("表の削除は置き換えの表を作らず、名前の綴りの写し方を通らない")
                        ),
                        Out(
                            "compensating-across-tables",
                            Accept(
                                "表をまたいで補う変更はビューの計画全体の判定の形で、置き換えの表の名前の綴りと別"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "timing",
                    "置き換えの表の名前の綴りは同期の前から在る物を写すときだけに決まり、依存の物を作る時点で分岐しない"
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "後ろに続く文は原文の判定（項目 4xs1）の軸で、正規の原文の表 C の判定に関係しない"
                ),
                AxisAnswer.Irrelevant(
                    "key-collation",
                    "置き換えの表の名前の綴りは UPSERT の的のキーの照合順序と種類で変わらない（照合順序の写しは項目 xs4）"
                )
            ),
            SqliteAnswerOnly(
                "xs3",
                "写せない表（列の COLLATE が DB の外）の普通の索引が読む列を消すと、計画の段が判定せず名指しなしに同期が巻き戻った（review-measure3 v6・XS1 と同じく写せない表を名前だけの表で写す直し）",
                AxisAnswer.Cross(
                    "object-kind",
                    In("index", "expression-index", "partial-index", "view", "trigger"),
                    [
                        Out(
                            "table",
                            Accept(
                                "写せない表そのものは名前だけの表で置き、判定の相手はその上の依存の物"
                            )
                        ),
                        Out(
                            "generated-column",
                            Accept(
                                "格納の生成列は写せない原因の 1 つ（copyability の軸の stored-generated-function）で、依存の物でない"
                            )
                        ),
                        Out(
                            "upsert-target",
                            LevelReason.Pending(
                                SqliteSlice,
                                "写せない表の列を UPSERT の的にするトリガーは表 B の行に無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "copyability",
                    In(
                        "column-collation",
                        "check-function",
                        "stored-generated-function",
                        "copyable"
                    ),
                    [
                        Out(
                            "index-collation",
                            Accept(
                                "DB の外の照合順序の索引は作り直しを止める別の判定（項目 xs1）で、名前だけの表で置く写せない原因でない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "name-form",
                    "名前だけの表の上の判定は DB の綴りのまま置き、名前の形で分岐しない（名前の形は項目 xs2）"
                ),
                AxisAnswer.Cross(
                    "change",
                    In("drop-read-column", "drop-other-column", "add-column"),
                    [
                        Out(
                            "type-change-other-column",
                            Accept(
                                "ほかの列の型の変更は作り直しで、drop-other-column と同じ名前だけの表の上の判定を通る"
                            )
                        ),
                        Out(
                            "drop-table",
                            LevelReason.Pending(
                                SqliteSlice,
                                "写せない表を消す形と、その表を読むビュー・トリガーの組は表 B の行に無い"
                            )
                        ),
                        Out(
                            "compensating-across-tables",
                            Accept(
                                "表をまたいで補う変更はビューの計画全体の判定の形で、写せない表の上のビューは計画の段で判定しない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "timing",
                    "名前だけの表の上の判定は同期の前から在る物を測り、依存の物を作る時点で分岐しない"
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "後ろに続く文は原文の判定（項目 4xs1）の軸で、正規の原文の表 B の判定に関係しない"
                ),
                AxisAnswer.Irrelevant(
                    "key-collation",
                    "名前だけの表の上の判定は UPSERT の的のキーを読まない"
                )
            ),
            SqliteAnswerOnly(
                "xs4",
                "写したキーが照合順序を失い、ON CONFLICT の的に COLLATE を書いた UPSERT のトリガーを偽に壊れると数えて、列の追加を外した（review-measure3 v6）",
                AxisAnswer.Cross(
                    "object-kind",
                    In("trigger", "upsert-target"),
                    [
                        Out(
                            "table",
                            Accept(
                                "キーの照合順序を写すのは写しの表のキーで、判定の相手はそのキーを的にするトリガー"
                            )
                        ),
                        Out(
                            "view",
                            Accept(
                                "ビューは UPSERT の的を持たず、キーの照合順序で読めるかが変わらない"
                            )
                        ),
                        Out(
                            "index",
                            Accept(
                                "一意索引を的にする形は同じ表 D の行を項目 4xs2 が受ける（4 回目の効果測定で足したキーの種類）"
                            )
                        ),
                        Out(
                            "partial-index",
                            Accept(
                                "部分一意索引を的にする形は同じ表 D の行を項目 4xs2 が受ける（4 回目の効果測定で足したキーの種類）"
                            )
                        ),
                        .. OutEach(
                            LevelReason.Pending(
                                SqliteSlice,
                                "照合順序つきの式の一意索引・生成列のキーを的にする形は表 D の行に無い（表 H の式の索引は照合順序を持たない）"
                            ),
                            "expression-index",
                            "generated-column"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "copyability",
                    In("copyable"),
                    [
                        .. OutEach(
                            LevelReason.Pending(
                                SqliteSlice,
                                "写せない表（DB の外の照合順序・関数を使う表）のキーを的にするトリガーは表 D の行に無い（表 D の照合順序は NOCASE・RTRIM の組み込み）"
                            ),
                            "column-collation",
                            "check-function",
                            "stored-generated-function"
                        ),
                        Out(
                            "index-collation",
                            Accept(
                                "DB の外の照合順序・関数の索引は同期の前に写しで作れず数えない（src/QuickER.Provider.Sqlite/CLAUDE.md「計画の段のビュー・トリガー・索引の判定」）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "name-form",
                    "キーの照合順序の写し方は名前の形を読まない（名前の綴りの写し方は項目 xs2）"
                ),
                AxisAnswer.Cross(
                    "change",
                    In("add-column", "drop-other-column", "type-change-other-column"),
                    [
                        Out(
                            "drop-read-column",
                            LevelReason.Pending(
                                SqliteSlice,
                                "照合順序つきのキーの列そのものを消す形は表 D の行に無い"
                            )
                        ),
                        Out(
                            "drop-table",
                            Accept(
                                "的のキーの表を消すとトリガーは本当に壊れ、照合順序を写すかで答えが変わらない"
                            )
                        ),
                        Out(
                            "compensating-across-tables",
                            Accept(
                                "表をまたいで補う変更はビューの計画全体の判定の形で、キーの照合順序の写し方と別"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "timing",
                    In("existing-before-sync"),
                    [
                        Out(
                            "made-by-same-sync",
                            LevelReason.Pending(
                                SqliteSlice,
                                "同じ同期のキーの変更で作る照合順序つきのキーを的にするトリガーは表 D の行に無い"
                            )
                        ),
                        Out(
                            "dropped-in-same-sync",
                            Accept(
                                "同じ同期で消えるキーを的にするトリガーは本当に壊れ、照合順序を写すかで答えが変わらない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "後ろに続く文は原文の判定（項目 4xs1）の軸で、正規の原文の表 D の判定に関係しない"
                ),
                AxisAnswer.Cross(
                    "key-collation",
                    In("primary-key", "unique", "rtrim", "without-target-collate"),
                    [
                        Out(
                            "unique-index",
                            Accept("一意索引の的は同じ表 D の行を項目 4xs2 が受ける")
                        ),
                        Out(
                            "partial-unique-index",
                            Accept("部分一意索引の的は同じ表 D の行を項目 4xs2 が受ける")
                        ),
                    ]
                )
            ),
            SqliteAnswerOnly(
                "xs5",
                "消した表のトリガーを外す絞り込みが SchemaNames で表名を比べ、SQLite の規則（ASCII の外を畳まない）と食い違って、大文字小文字だけ違う表名の捨てた表のトリガーを外した（review-measure3 v6）",
                AxisAnswer.Cross(
                    "object-kind",
                    In("trigger"),
                    [
                        Out(
                            "table",
                            Accept("絞り込みは消した表のトリガーを外す判定で、相手はトリガーだけ")
                        ),
                        Out(
                            "view",
                            LevelReason.Pending(
                                SqliteSlice,
                                "大文字小文字だけ違う表名のビューが消した表を読む形は表 E の行に無い"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "索引と生成列は同じ表の上にあり表と一緒に消えるので、消した表のトリガーの絞り込みの相手にならない"
                            ),
                            "index",
                            "expression-index",
                            "partial-index",
                            "generated-column"
                        ),
                        Out(
                            "upsert-target",
                            Accept(
                                "UPSERT の的はトリガーの中の句で、trigger の水準と同じ絞り込みを通る"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "copyability",
                    "絞り込みは表名だけを比べ、表を写しへ写せるかを読まない"
                ),
                AxisAnswer.Cross(
                    "name-form",
                    In("non-ascii-case-twin-object-name", "plain", "case-twin", "non-ascii"),
                    [
                        Out(
                            "padded",
                            LevelReason.Pending(
                                SqliteSlice,
                                "前後に空白のある表名の双子のトリガーは表 E の行に無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "change",
                    In("drop-table"),
                    [
                        .. OutEach(
                            Accept(
                                "列の変更は表を消さず、消した表のトリガーを外す絞り込みを通らない"
                            ),
                            "add-column",
                            "drop-read-column",
                            "drop-other-column",
                            "type-change-other-column"
                        ),
                        Out(
                            "compensating-across-tables",
                            Accept(
                                "表をまたいで補う変更はビューの計画全体の判定の形で、消した表の絞り込みと別"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "timing",
                    In("dropped-in-same-sync", "existing-before-sync"),
                    [
                        Out(
                            "made-by-same-sync",
                            Accept("同じ同期で作る表は QuickER の DDL が書き、トリガーを持たない")
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "後ろに続く文は原文の判定（項目 4xs1）の軸で、正規の原文の表 E の判定に関係しない"
                ),
                AxisAnswer.Irrelevant(
                    "key-collation",
                    "消した表のトリガーの絞り込みは UPSERT の的のキーを読まない"
                )
            ),
            SqliteAnswerOnly(
                "xs10",
                "計画の段の写しの接続が外部キーを検査し、実行器（foreign_keys=OFF）と食い違って、暗黙の外部キーの削除で作り直す子へ書くトリガーを壊れると数え、親の表の削除を外した（review-measure3 v6・区切り d で見つけた形）",
                AxisAnswer.Cross(
                    "object-kind",
                    In("trigger", "upsert-target"),
                    [
                        Out("table", Accept("判定の相手は子の表へ書く物で、表の原文は写しで作る")),
                        Out(
                            "view",
                            Accept("ビューは読むだけで、写しの接続の外部キーの検査に当たらない")
                        ),
                        .. OutEach(
                            Accept(
                                "索引と生成列は書き込みをせず、写しの接続の外部キーの検査に当たらない"
                            ),
                            "index",
                            "expression-index",
                            "partial-index",
                            "generated-column"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "copyability",
                    "写しの接続の外部キーの検査の設定は、表を写しへ写せるかで変わらない"
                ),
                AxisAnswer.Irrelevant(
                    "name-form",
                    "写しの接続の外部キーの検査の設定は名前の形を読まない"
                ),
                AxisAnswer.Cross(
                    "change",
                    In("drop-table", "add-column"),
                    [
                        .. OutEach(
                            Accept(
                                "子の列の変更は子を作り直す理由が増えるだけで、写しの接続の外部キーの検査の設定を変えない（drop-table と同じ写しの接続を通る）"
                            ),
                            "drop-read-column",
                            "drop-other-column",
                            "type-change-other-column"
                        ),
                        Out(
                            "compensating-across-tables",
                            Accept(
                                "表をまたいで補う変更はビューの計画全体の判定の形で、写しの接続の設定と別"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "timing",
                    In("dropped-in-same-sync", "existing-before-sync"),
                    [
                        Out(
                            "made-by-same-sync",
                            Accept(
                                "同じ同期で作る表は外部キーの参照先が消えず、写しの接続の検査に当たらない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "後ろに続く文は原文の判定（項目 4xs1）の軸で、正規の原文の行の判定に関係しない"
                ),
                AxisAnswer.Irrelevant(
                    "key-collation",
                    "外部キーの検査の設定は UPSERT の的のキーの照合順序を読まない（的の COLLATE で答えが変わる形は作り直しの照合順序の落とし方で、項目 xs4）"
                )
            ),
            SqliteAnswerOnly(
                "pc1",
                "計画全体で何かが壊れると、表ごとの単独の判定で壊れると出た表を全部外し（全体の結果と突き合わせない）、表をまたいで打ち消し合う変更を偽の警告つきで外した（review-measure3 v5）",
                AxisAnswer.Cross(
                    "object-kind",
                    In("view"),
                    [
                        Out("table", Accept("判定の相手は表を読む依存の物で、表そのものでない")),
                        Out(
                            "trigger",
                            LevelReason.Pending(
                                SqliteSlice,
                                "表をまたいで打ち消し合う変更とトリガーの組は行に無い（表ごとの判定と計画全体の突き合わせはビュー・トリガー・索引の 3 つが共有する）"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "索引と生成列は 1 つの表の上にあり、表をまたいで打ち消し合う変更を持たない"
                            ),
                            "index",
                            "expression-index",
                            "partial-index",
                            "generated-column"
                        ),
                        Out(
                            "upsert-target",
                            Accept(
                                "UPSERT の的はトリガーの中の句で、trigger の水準と同じ突き合わせを通る"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "copyability",
                    In("copyable"),
                    [
                        .. OutEach(
                            Accept(
                                "写せない表の上のビュー・トリガーは計画の段で判定しない（src/QuickER.Provider.Sqlite/CLAUDE.md「計画の段のビュー・トリガー・索引の判定」）"
                            ),
                            "column-collation",
                            "check-function",
                            "stored-generated-function"
                        ),
                        Out(
                            "index-collation",
                            Accept(
                                "DB の外の照合順序・関数の索引は同期の前に写しで作れず数えない（src/QuickER.Provider.Sqlite/CLAUDE.md「計画の段のビュー・トリガー・索引の判定」）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "name-form",
                    "突き合わせは表ごとの判定と計画全体の結果の組み合わせで、名前の形を読まない"
                ),
                AxisAnswer.Cross(
                    "change",
                    In("compensating-across-tables", "add-column", "drop-read-column"),
                    [
                        Out(
                            "drop-other-column",
                            Accept(
                                "ビューが読まない列の削除はビューを壊さず、突き合わせる壊れる判定を作らない"
                            )
                        ),
                        Out(
                            "type-change-other-column",
                            Accept(
                                "ほかの列の型の変更はビューの読めるかを変えず、突き合わせる壊れる判定を作らない"
                            )
                        ),
                        Out(
                            "drop-table",
                            LevelReason.Pending(
                                SqliteSlice,
                                "表をまたいで打ち消す変更に表の削除を組む形は行に無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "timing",
                    "突き合わせは同期の前から在るビューを計画全体と表ごとに試すだけで、作る時点で分岐しない"
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "後ろに続く文は原文の判定（項目 4xs1）の軸で、正規の原文の行の判定に関係しない"
                ),
                AxisAnswer.Irrelevant(
                    "key-collation",
                    "ビューの突き合わせは UPSERT の的のキーを読まない"
                )
            ),
            SqliteAnswerOnly(
                "pc6",
                "取込が捨てた物のある表 2 つが消す親の表・列を参照しても、守る表の警告が最初の子しか名指ししなかった（review-measure3 v5）",
                AxisAnswer.Cross(
                    "object-kind",
                    In("table"),
                    [
                        .. OutEach(
                            Accept(
                                "守る表の判定は取込が捨てた物のある表だけを相手にし、ビュー・トリガー・索引・生成列を読まない"
                            ),
                            "view",
                            "trigger",
                            "index",
                            "expression-index",
                            "partial-index",
                            "generated-column",
                            "upsert-target"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "copyability",
                    "守る表は取込が捨てた物（範囲の外の外部キー）のある表で、写しへ写せるか（DB の外の照合順序・関数）と別の原因"
                ),
                AxisAnswer.Irrelevant(
                    "name-form",
                    "守る表の名指しは子の表の数だけ積む規則で、名前の形を読まない"
                ),
                AxisAnswer.Cross(
                    "change",
                    In("drop-table", "drop-read-column"),
                    [
                        Out(
                            "add-column",
                            Accept("列の追加は外部キーの端を消さず、守る表の作り直しを起こさない")
                        ),
                        Out(
                            "drop-other-column",
                            Accept("参照されない列の削除は守る表の外部キーの端を消さない")
                        ),
                        Out(
                            "type-change-other-column",
                            LevelReason.Pending(
                                SqliteSlice,
                                "親の参照される列の型の変更で守る表 2 つを作り直す形は行に無い"
                            )
                        ),
                        Out(
                            "compensating-across-tables",
                            Accept(
                                "表をまたいで補う変更はビューの計画全体の判定の形で、守る表の名指しと別"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "timing",
                    "守る表の名指しは取込の結果から決まり、依存の物を作る時点で分岐しない"
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "後ろに続く文は原文の判定（項目 4xs1）の軸で、正規の原文の行の判定に関係しない"
                ),
                AxisAnswer.Irrelevant(
                    "key-collation",
                    "守る表の名指しは UPSERT の的のキーを読まない"
                )
            ),
        ];

    /// <summary>同期の計画の領域の答えだけの項目</summary>
    private static IEnumerable<BranchAxisItem> SyncPlanAnswerOnlyItems =>
        [
            AnswerOnly(
                "pb1",
                "Oracle で、新しい主キーと同じ列集合になって暗黙に外す live の一意制約を残る制約に数え、同じ名前の一意制約の追加を偽の理由で外した（review-measure3 v4）",
                SyncPlan,
                Dialects,
                [],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Reads(
                        "SyncDialectCapabilities.SupportsUniqueConstraintOnPrimaryKey",
                        "偽の方言（Oracle・SQLite）では主キーが同じ列集合の一意制約を置き換えて暗黙に外すので残る制約に数えず、真の方言（SQL Server・PostgreSQL・MySQL）は一意制約が残る（R9 が宣言を読む）",
                        ExpectRow("realdb-create-table-unique-on-primary-key-columns-added-by-sync")
                    ),
                    Decl(
                        "SyncDialectCapabilities.ConstraintNameScope",
                        "名前の範囲で別の表の一意制約と重なる方言（SQL Server・PostgreSQL）は追加を外して名指しし、重ならない方言（MySQL・SQLite）は外さない。判定役の R4 は宣言を読まず、方言名から名前の範囲を組む独立の写し（SyncPlanStaticRules.cs の CheckName）で判定する"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    In("selected", "implicit-unique"),
                    [
                        Out(
                            "implicit-fk",
                            Accept(
                                "主キーが置き換える一意制約の数え方（PostSyncDifferenceItems.IsReplacedByPrimaryKey）は一意制約の腕で、外部キーの暗黙の付け直しを通らない"
                            )
                        ),
                        Out(
                            "implicit-pk",
                            Accept(
                                "主キーの変更の外し直しは外部キーを外して付け直す文で、残る一意制約の数え方と別"
                            )
                        ),
                        Out(
                            "collateral-fk",
                            Accept(
                                "巻き添えの外部キーの作り直しは一意制約の名前の重なりの数え方を通らない"
                            )
                        ),
                        Out(
                            "table-rebuild",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "再構築の方言で主キーの変更と同じ名前の一意制約の追加を組む形の照らす先が、範囲の全方言で流れない"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "外部キーの作り直しは一意制約の名前の重なりの数え方を通らない（外部キーの名前の重なりは R4・R12 の別の腕）"
                            ),
                            "fk-alter-columns",
                            "fk-alter-action",
                            "fk-alter-parent"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "data",
                    "残る制約の数え方は制約の定義と名前だけを読み、行の値を読まない"
                ),
                AxisAnswer.Irrelevant(
                    "referential-action",
                    "外部キーを持たない形で、残る一意制約の数え方は参照アクションを読まない"
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    In("primary-key", "unique"),
                    [
                        Out(
                            "unnamed-unique-twin",
                            Accept(
                                "主キーが置き換える一意制約は列集合で決め、名前の無い双子は名前の重なりを作らない"
                            )
                        ),
                        Out("no-key", Accept("主キーの無い表は主キーが一意制約を置き換えない")),
                        Out(
                            "composite",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "複合の主キーが置き換える複合の一意制約と同じ名前の一意制約の追加は行に無い"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "SQLite の主キーの宣言の形（rowid の別名・DESC・WITHOUT ROWID）は主キーと同じ列集合の一意制約の判定を変えない"
                            ),
                            "rowid-alias",
                            "desc-key",
                            "without-rowid"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-change",
                    In("drop-column"),
                    [
                        Out(
                            "type-spelling-only",
                            Accept("綴りだけの変更は残る制約の数え方に入らない")
                        ),
                        .. OutEach(
                            Accept(
                                "列の変更は残る制約の数え方に入らない（列が残らない表の列の削除の除外だけが残る制約を変える＝期待の行 realdb-name-collision-unique-with-excluded-last-column-drop）"
                            ),
                            "type-kind",
                            "integer-width",
                            "string-length",
                            "fixed-variable-swap",
                            "precision-scale",
                            "nullability",
                            "not-null",
                            "drop-column-read-by-generated"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "name-scope",
                    In("other-table", "dialect-scope"),
                    [
                        Out(
                            "delimited-name",
                            Accept(
                                "名前の重なりは名前全体を SchemaNames.AreSame で比べ、名前を区切り文字で分けない（src/QuickER.Provider/Sync/Selection/RemainingLiveConstraints.cs の 132・139 行）"
                            )
                        ),
                        Out(
                            "same-table",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "主キーが置き換える一意制約と同じ名前の一意制約を同じ表へ足す形は行に無い"
                            )
                        ),
                        Out(
                            "other-schema",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "主キーが置き換える一意制約と同じ名前の一意制約を別のスキーマの表へ足す形は行に無い"
                            )
                        ),
                        Out(
                            "other-schema-named-constraint",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "生成器の形 other-schema-same-name は名前つきの制約を持たない（4PB2 の本当の抜けと同じ生成器の水準の不足）"
                            )
                        ),
                    ]
                )
            ),
            AnswerOnly(
                "pd1",
                "外部キーの列の組の集合のキー（ForeignKeyAddOrder の PairSet）を区切り文字だけでつなぎ、区切り文字を含む列名の作り直しを「そのまま付け直す」と取り違えて、暗黙コミットの方言の外部キーの追加の並びを誤った（review-measure3 v5）",
                SyncPlan,
                Dialects,
                [],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Reads(
                        "SyncDialectCapabilities.TransactionalDdl",
                        "偽の方言（MySQL・Oracle）だけが外部キーの追加を並べ替え、列の組の集合の比べ方で並びが変わる（D9 の並びが宣言を読む）",
                        ShapeRequired("ah-readd-order-orphan-child")
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    In("implicit-pk", "fk-alter-columns"),
                    [
                        Out(
                            "selected",
                            Accept(
                                "新しい外部キーの追加は外す外部キーを持たず、列の組の集合を比べる相手が無い"
                            )
                        ),
                        Out(
                            "implicit-fk",
                            Accept(
                                "列の変更の暗黙の付け直しは列の組の集合を変えずに付け直すので、つなぎ方の比べで並びが変わらない"
                            )
                        ),
                        Out(
                            "implicit-unique",
                            Accept("一意制約の外し直しは外部キーの追加の並びの比べを通らない")
                        ),
                        Out(
                            "collateral-fk",
                            Accept(
                                "参照アクションだけ違う作り直しは列の組の集合が同じで、つなぎ方の比べに当たらない"
                            )
                        ),
                        Out(
                            "table-rebuild",
                            Accept(
                                "再構築の方言（SQLite）は外部キーの追加を並べ替えない（DDL がトランザクションの中で流れる）"
                            )
                        ),
                        Out(
                            "fk-alter-action",
                            Accept(
                                "参照アクションだけ違う作り直しは列の組の集合が同じで、つなぎ方の比べに当たらない"
                            )
                        ),
                        Out(
                            "fk-alter-parent",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "区切り文字を含む列名で親の表を付け替える作り直しは行に無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "data",
                    "外部キーの追加の並べ替えは列の組の集合だけを比べ、行の値を読まない（親の無い値で断られる並びは形の行 ah-readd-order-orphan-child）"
                ),
                AxisAnswer.Irrelevant(
                    "referential-action",
                    "列の組の集合のつなぎ方は参照アクションを読まない"
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    In("unique", "composite", "primary-key"),
                    [
                        Out(
                            "unnamed-unique-twin",
                            Accept(
                                "外部キーの追加の並べ替えは外部キーの身元だけを読み、一意制約の双子を読まない"
                            )
                        ),
                        Out(
                            "no-key",
                            Accept("外部キーは参照先のキーを要り、キーなしの形は作れない")
                        ),
                        .. OutEach(
                            Accept(
                                "SQLite の主キーの宣言の形で、SQLite は外部キーの追加を並べ替えない"
                            ),
                            "rowid-alias",
                            "desc-key",
                            "without-rowid"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "column-change",
                    "列の変更を持たない形で、並べ替えは外部キーの列の組だけを読む"
                ),
                AxisAnswer.Cross(
                    "name-scope",
                    In("delimited-name"),
                    [
                        .. OutEach(
                            Accept(
                                "列の組の集合のつなぎ方は名前の重なりの範囲を判定しない（区切り文字を含む名前の水準だけが分岐を通る）"
                            ),
                            "same-table",
                            "other-table",
                            "other-schema",
                            "other-schema-named-constraint",
                            "dialect-scope"
                        ),
                    ]
                )
            ),
            AnswerOnly(
                "pe4",
                "一意制約の削除が別の子の表の同じ名前の外部キー 2 本を壊しうるとき、警告の Detail が外部キーの名前だけで 1 件に畳まれた（review-measure3 v5）",
                SyncPlan,
                [DialectNamesPostgreSql, DialectNamesSqlite],
                [
                    new(
                        "sqlserver",
                        Accept(
                            "外部キーの名前がスキーマで一意で、別の表に同じ名前の外部キーを持てない"
                        ),
                        "SyncDialectCapabilities.ConstraintNameScope"
                    ),
                    new(
                        "mysql",
                        Accept(
                            "外部キーの名前がスキーマで一意で、別の表に同じ名前の外部キーを持てない"
                        ),
                        "SyncDialectCapabilities.ConstraintNameScope"
                    ),
                    new(
                        "oracle",
                        Accept(
                            "制約の名前がスキーマで一意で、別の表に同じ名前の外部キーを持てない"
                        ),
                        "SyncDialectCapabilities.ConstraintNameScope"
                    ),
                ],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Decl(
                        "SyncDialectCapabilities.ConstraintNameScope",
                        "外部キーの名前が表の中の範囲の方言（PostgreSQL・SQLite）だけが別の表に同じ名前の外部キーを持ち、警告を子の表ごとに分ける。判定役の R4 は宣言を読まず、方言名から名前の範囲を組む独立の写し（SyncPlanStaticRules.cs の CheckName）で判定する"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    In("selected"),
                    [
                        Out(
                            "implicit-fk",
                            Accept(
                                "警告は選んだ一意制約の削除が壊しうる外部キーを名指しし、暗黙の付け直しの名指しと別の規則"
                            )
                        ),
                        Out(
                            "implicit-pk",
                            Accept(
                                "主キーの変更の外し直しは外部キーを付け直し、一意制約の削除の警告を出さない"
                            )
                        ),
                        Out(
                            "implicit-unique",
                            Accept(
                                "暗黙の一意制約の外し直しは付け直すので、壊しうる外部キーの警告を出さない"
                            )
                        ),
                        Out(
                            "collateral-fk",
                            Accept("巻き添えの外部キーの作り直しは一意制約の削除の警告の相手でない")
                        ),
                        Out(
                            "table-rebuild",
                            Accept(
                                "警告の規則（UniqueConstraintDropsBreakingForeignKeys）は文の由来を読まず、再構築の方言でも同じ選んだ項目から積む（selected の水準が同じ腕）"
                            )
                        ),
                        .. OutEach(
                            Accept("外部キーの作り直しは一意制約の削除の警告の相手でない"),
                            "fk-alter-columns",
                            "fk-alter-action",
                            "fk-alter-parent"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "data",
                    "警告の Detail は外部キーの子の表と名前だけを書き、行の値を読まない"
                ),
                AxisAnswer.Irrelevant(
                    "referential-action",
                    "警告の Detail は外部キーの子の表と名前だけを書き、参照アクションを読まない"
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    In("unique"),
                    [
                        Out(
                            "unnamed-unique-twin",
                            Accept(
                                "警告の Detail は外部キーを名指しし、外す一意制約の身元を読まない"
                            )
                        ),
                        Out(
                            "primary-key",
                            Accept(
                                "主キーの削除が壊しうる外部キーは主キーの変更の外し直しの別の文で、一意制約の削除の警告の Detail を通らない"
                            )
                        ),
                        Out("no-key", Accept("キーの無い形は一意制約の削除を持たない")),
                        Out(
                            "composite",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "複合の一意制約の削除が同じ名前の外部キー 2 本を壊しうる形は行に無い"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "SQLite の主キーの宣言の形（rowid の別名・DESC・WITHOUT ROWID）は一意制約の削除の警告を変えない"
                            ),
                            "rowid-alias",
                            "desc-key",
                            "without-rowid"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "column-change",
                    "列の変更を持たない形で、警告の Detail は列を読まない"
                ),
                AxisAnswer.Cross(
                    "name-scope",
                    In("other-table", "dialect-scope"),
                    [
                        Out(
                            "delimited-name",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "警告の Detail を子の表と外部キー名を区切り文字だけでつないで作り、ドットを含む名前が別の警告と同じ値に畳まれる形（4PE5）は行に無い"
                            )
                        ),
                        Out("same-table", Accept("同じ表に同じ名前の外部キーを 2 本持てない")),
                        Out(
                            "other-schema",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "別のスキーマの子の表の同じ名前の外部キーは行に無い"
                            )
                        ),
                        Out(
                            "other-schema-named-constraint",
                            LevelReason.Pending(
                                SyncPlanSlice,
                                "生成器の形 other-schema-same-name は名前つきの制約を持たない（4PB2 の本当の抜けと同じ生成器の水準の不足）"
                            )
                        ),
                    ]
                )
            ),
        ];

    /// <summary>値の束縛の領域の答えだけの項目</summary>
    private static IEnumerable<BranchAxisItem> BindingAnswerOnlyItems =>
        [
            BindingAnswerOnly(
                "xt1",
                "列どうしの文字列一致の否定（!x.Name.Contains(x.Other)）を翻訳器の IN の判定が取り、NotSupportedException になった（review-measure3 v10）",
                AxisAnswer.Cross(
                    "column-type",
                    In("string"),
                    [
                        Out("floating", Accept("列どうしの文字列一致は文字列の列だけが持つ")),
                        .. OutEach(
                            Accept(
                                "列どうしの文字列一致は文字列の列だけが持ち、ほかの列の型に当たらない"
                            ),
                            [.. ColumnTypeLevels.Except(["string"])]
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "value-pool",
                    "列どうしの比べで値を束縛せず、値のプールの値を持たない"
                ),
                AxisAnswer.Irrelevant(
                    "value-count",
                    "列どうしの文字列一致は値のリストを持たない（取り違えた IN の判定は Contains の名前だけを見る）"
                ),
                AxisAnswer.Irrelevant("value-shape", "比べる相手は列で、値の側の式を持たない"),
                AxisAnswer.Cross(
                    "column-shape",
                    In("column-to-column", "plain"),
                    [
                        Out(
                            "no-sql-column-type",
                            Accept("列どうしの文字列一致は値を束縛せず、列の型の宣言を読まない")
                        ),
                        Out(
                            "preserving-conversion",
                            LevelReason.Pending(
                                BindingSlice,
                                "列どうしの文字列一致の片方を値を保つ変換で包む形は述語の表に無い"
                            )
                        ),
                        Out(
                            "date-part",
                            Accept("日付部品は日時の列の形で、文字列一致に当たらない")
                        ),
                        Out(
                            "narrowing-cast",
                            Accept("値を変える明示の変換は数の列の形で、文字列一致に当たらない")
                        ),
                        Out(
                            "sign-cast",
                            Accept("符号だけの変換は整数の列の形で、文字列一致に当たらない")
                        ),
                        Out(
                            "value-object",
                            LevelReason.Pending(
                                BindingSlice,
                                "値オブジェクトの文字列の列どうしの文字列一致の否定は述語の表の図に無い（4XT2 と同じ漏れた道）"
                            )
                        ),
                        Out(
                            "navigation",
                            Accept(
                                "ナビゲーションは翻訳器が翻訳不能として断り、文字列一致の分岐に入らない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("string-match"),
                    [
                        Out(
                            "equals-method",
                            Accept(
                                "否定の IN の判定は Contains の名前だけで、Equals のメソッドの形を取らない"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "等値・順序の比べは IN の判定を通らない（取り違えるのは Contains の名前の判定だけ）"
                            ),
                            "equal",
                            "not-equal",
                            "ordering"
                        ),
                        .. OutEach(
                            Accept(
                                "値のリストの IN・NOT IN は列どうしの Contains と別の形で、既存の IN の行が持つ"
                            ),
                            "in",
                            "not-in"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query"),
                    [
                        Out(
                            "execute-delete",
                            LevelReason.Pending(
                                BindingSlice,
                                "列どうしの文字列一致の否定を ExecuteDelete の条件で流す行は述語の表に無い"
                            )
                        ),
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                    ]
                ),
                HandWrittenOnly(
                    "発行器は列と値（リテラル・パラメータ）を比べ、列どうしの文字列一致を書かない"
                ),
                AxisAnswer.Range("backend")
            ),
            BindingAnswerOnly(
                "xt2",
                "Equals(object) の形が、引数の実行時の型が列の型と違っても col = @p に翻訳し、C# が常に偽になる形で行を返した（review-measure3 v10）",
                AxisAnswer.Cross(
                    "column-type",
                    In("int"),
                    [
                        Out(
                            "floating",
                            LevelReason.Pending(
                                BindingSlice,
                                "浮動小数点の列の Equals(object) と型の違う値は述語の表に無い"
                            )
                        ),
                        .. OutEach(
                            LevelReason.Pending(
                                BindingSlice,
                                "int のほかの列の型の Equals(object) と型の違う値（畳みは列の型と引数の実行時の型の比べで、どの列の型にもある）は述語の表に無い"
                            ),
                            [.. ColumnTypeLevels.Except(["int"])]
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "value-pool",
                    "常に偽へ畳むかは引数の実行時の型だけで決まり、値の端を読まない"
                ),
                AxisAnswer.Cross(
                    "value-count",
                    In("single"),
                    [
                        .. OutEach(
                            LevelReason.Pending(
                                BindingSlice,
                                "object の要素のリスト・配列の Contains が実行時の型を見ない形（4XT5・review-measure4）は述語の表に無い"
                            ),
                            "list",
                            "array"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    In("constant"),
                    [
                        .. OutEach(
                            LevelReason.Pending(
                                BindingSlice,
                                "捕捉した変数・メソッド呼び出し・char の値を Equals(object) へ渡す行は述語の表に無い"
                            ),
                            "captured",
                            "method-call",
                            "implicit-char"
                        ),
                        Out(
                            "lambda",
                            Accept(
                                "ラムダを含む式は SQLite の EF Core 版の書き換えの腕（項目 ha4）で、翻訳器の Equals(object) の畳みを変えない"
                            )
                        ),
                        Out(
                            "narrowing-cast",
                            Accept(
                                "値の側の型変換は引数の型を決める前の式で、畳むかは変換した後の実行時の型で同じく比べる"
                            )
                        ),
                        Out(
                            "immutable-array",
                            Accept(
                                "ImmutableArray の Contains はリストの形で、Equals(object) を持たない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain", "preserving-conversion"),
                    [
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                BindingSlice,
                                "[SqlColumnType] の無い封印されていない型の列は翻訳器の変換の表の行 equals-object-unsealed-receiver-compares だけが持ち、照らす先に使える表の外"
                            )
                        ),
                        Out(
                            "column-to-column",
                            LevelReason.Pending(
                                BindingSlice,
                                "列どうしの Equals(object) が実行時の型を見ない形（4XT5・review-measure4）は行に無い"
                            )
                        ),
                        .. OutEach(
                            LevelReason.Pending(
                                BindingSlice,
                                "日付部品・値を変える変換・符号だけの変換の受け手の Equals(object) は述語の表に無い"
                            ),
                            "date-part",
                            "narrowing-cast",
                            "sign-cast"
                        ),
                        Out(
                            "value-object",
                            LevelReason.Pending(
                                BindingSlice,
                                "値オブジェクトの列の Equals(object) は述語の表の図に無い（4XT2 と同じ漏れた道）"
                            )
                        ),
                        Out(
                            "navigation",
                            Accept(
                                "ナビゲーションは翻訳器が翻訳不能として断り、Equals(object) の分岐に入らない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("equals-method", "equal", "not-equal"),
                    [
                        Out(
                            "ordering",
                            Accept("Equals(object) は等値だけで、順序の比べを持たない")
                        ),
                        .. OutEach(
                            Accept("IN・NOT IN は Contains の形で、Equals(object) を通らない"),
                            "in",
                            "not-in"
                        ),
                        Out(
                            "string-match",
                            Accept("文字列一致は Equals(object) と別のメソッドの翻訳")
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query"),
                    [
                        Out(
                            "execute-delete",
                            LevelReason.Pending(
                                BindingSlice,
                                "Equals(object) の畳みを ExecuteDelete の条件で流す行は述語の表に無い"
                            )
                        ),
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                    ]
                ),
                HandWrittenOnly(
                    "発行器は等値を演算子で書き、Equals の呼び出しを書かない（src/QuickER.CodeGen.CSharp/Queries/QueryConditionCSharpEmitter.cs に Equals( の出力が無い）"
                ),
                AxisAnswer.Range("backend")
            ),
            BindingAnswerOnly(
                "xt5",
                "NULL 許容の bool の列の .Value 越しの値を素の述語・並び替えのキーに使えなかった（review-measure3 v10）",
                AxisAnswer.Cross(
                    "column-type",
                    In("bit"),
                    [
                        Out(
                            "floating",
                            Accept("NULL 許容の bool の列の .Value の分岐は bit の列だけが持つ")
                        ),
                        .. OutEach(
                            Accept(
                                "NULL 許容の bool の列の .Value の分岐は bool の列（bit）だけが持つ"
                            ),
                            [.. ColumnTypeLevels.Except(["bit"])]
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    In("bool"),
                    [
                        Out("beyond-single-precision", Accept("bool の列と組むのは bool の値だけ")),
                        Out(
                            "null-value",
                            Accept(
                                ".Value の述語は x.Flag != null のガードで NULL の行を外し、null の値を比べない（述語の表の行 nullable-bool-value）"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "bool の列と組むのは bool の値だけ（値の束縛の生成の表の isValid）"
                            ),
                            "datetime-kind",
                            "time-of-day",
                            "off-step",
                            "range-edge",
                            "fraction",
                            "integral-decimal",
                            "changed-by-cast",
                            "non-ascii"
                        ),
                    ],
                    with: [BitColumn]
                ),
                AxisAnswer.Cross(
                    "value-count",
                    In("single", "list", "array"),
                    [],
                    with: [BitColumn]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    In("captured", "constant", "method-call"),
                    [
                        Out(
                            "lambda",
                            Accept(
                                "ラムダを含む式は SQLite の EF Core 版の整数と decimal の書き換えの腕で、bool の値と組まない"
                            )
                        ),
                        Out("narrowing-cast", Accept("値を変える型変換は数の値の形（isValid）")),
                        Out(
                            "implicit-char",
                            Accept("char の暗黙の変換は整数の列の値の形（isValid）")
                        ),
                        Out(
                            "immutable-array",
                            LevelReason.Pending(
                                BindingSlice,
                                "bool の値の ImmutableArray の Contains を bit の列で流す行は、値の束縛の生成の表の網羅の配列が QuickER 版・インメモリで流す行に無い（EF Core 版だけが持つ）"
                            )
                        ),
                    ],
                    with: [BitColumn]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain"),
                    [
                        Out(
                            "no-sql-column-type",
                            Accept(".Value の述語は col = 1 へ訳し、値を束縛しない")
                        ),
                        Out(
                            "column-to-column",
                            Accept(".Value の述語は列 1 本で、列どうしの比べに当たらない")
                        ),
                        Out(
                            "preserving-conversion",
                            Accept("値を保つ明示の変換は数の列の形（isValid）")
                        ),
                        Out("date-part", Accept("日付部品は日時の列の形で、bool の列に当たらない")),
                        Out(
                            "narrowing-cast",
                            Accept("値を変える明示の変換は数の列の形（isValid）")
                        ),
                        Out("sign-cast", Accept("符号だけの変換は整数の列の形（isValid）")),
                        Out(
                            "value-object",
                            LevelReason.Pending(
                                BindingSlice,
                                "値オブジェクトの bool の列は生成の表の図に無い（4XT2 と同じ漏れた道）"
                            )
                        ),
                        Out(
                            "navigation",
                            Accept(
                                "ナビゲーションは翻訳器が翻訳不能として断り、.Value の分岐に入らない"
                            )
                        ),
                    ],
                    with: [BitColumn]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("equal", "not-equal", "in", "not-in"),
                    [
                        Out(
                            "equals-method",
                            LevelReason.Pending(
                                BindingSlice,
                                "NULL 許容の bool の列の .Value の Equals のメソッドの形は行に無い"
                            )
                        ),
                        Out(
                            "ordering",
                            Accept(
                                "bool は順序で比べられない（C# の bool に < は無い）。並び替えのキーの .Value は述語の表の行が持つ"
                            )
                        ),
                        Out(
                            "string-match",
                            Accept("文字列一致は文字列の列の比べ方で、bool の列に当たらない")
                        ),
                    ],
                    with: [BitColumn]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query", "execute-delete"),
                    [
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                    ],
                    with: [BitColumn]
                ),
                HandWrittenOnly(
                    "発行器は bool の列をパラメータとの等値で書き、.Value の素の述語と並び替えのキーを書かない"
                ),
                AxisAnswer.Range("backend")
            ),
            BindingAnswerOnly(
                "xb3",
                "整数の列と char の値の比較が AddWithValue(char) へ落ち、SQL Server は nvarchar の変換の失敗、SQLite は TEXT として 0 行になった（review-measure3 v10）",
                AxisAnswer.Cross(
                    "column-type",
                    In("int", "bigint"),
                    [
                        Out(
                            "floating",
                            LevelReason.Pending(
                                BindingSlice,
                                "浮動小数点の列と char の値（C# は char を浮動小数点へ広げる）は図に無い"
                            )
                        ),
                        Out(
                            "decimal",
                            LevelReason.Pending(
                                BindingSlice,
                                "decimal の列と char の値（C# は char を decimal へ暗黙に広げる）は値の束縛の生成の表の isValid が組まない"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "char の暗黙の変換は整数・decimal の列の上にしか無く、ほかの列の型に当たらない"
                            ),
                            [.. ColumnTypeLevels.Except(["int", "bigint", "decimal"])]
                        ),
                    ],
                    with: [ImplicitCharValue]
                ),
                AxisAnswer.Irrelevant(
                    "value-pool",
                    "char の暗黙の変換は値を広げるだけで変えず、値の端（範囲・端数・刻み）で束縛の型が変わらない"
                ),
                AxisAnswer.Cross(
                    "value-count",
                    In("single"),
                    [
                        .. OutEach(
                            Accept(
                                "char のリストを整数の並びとして Contains に渡すことは C# で書けない"
                            ),
                            "list",
                            "array"
                        ),
                    ],
                    with: [ImplicitCharValue]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    In("implicit-char", "captured", "constant"),
                    [
                        Out(
                            "method-call",
                            LevelReason.Pending(
                                BindingSlice,
                                "char を返すメソッド呼び出しの値を整数の列と比べる形は生成の表に無い"
                            )
                        ),
                        Out(
                            "lambda",
                            Accept(
                                "ラムダを含む式は SQLite の EF Core 版の書き換えの腕で、char の値の束縛を変えない"
                            )
                        ),
                        Out(
                            "narrowing-cast",
                            Accept(
                                "値の側の縮める変換は char を広げる変換と同じ因子の別の水準（isValid）"
                            )
                        ),
                        Out(
                            "immutable-array",
                            Accept(
                                "ImmutableArray の Contains はリストの形で、char の値と組まない（isValid）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain", "preserving-conversion", "sign-cast"),
                    [
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                BindingSlice,
                                "QuickER 版の束縛は [SqlColumnType] から列の型を読み、手書きの [Column] の整数の列と char の値の形は行に無い"
                            )
                        ),
                        Out(
                            "column-to-column",
                            Accept("char の値は値の側の形で、列どうしの比べに当たらない")
                        ),
                        Out(
                            "narrowing-cast",
                            Accept(
                                "列の側の縮める変換は縮める変換の値のプールと組み、char の値と組めない（isValid）"
                            )
                        ),
                        Out("date-part", Accept("日付部品は日時の列の形で、整数の列に当たらない")),
                        Out(
                            "value-object",
                            LevelReason.Pending(
                                BindingSlice,
                                "値オブジェクトの整数の列と char の値は生成の表の図に無い（4XT2 と同じ漏れた道）"
                            )
                        ),
                        Out(
                            "navigation",
                            Accept(
                                "ナビゲーションは翻訳器が翻訳不能として断り、束縛の分岐に入らない"
                            )
                        ),
                    ],
                    with: [ImplicitCharValue]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("equal", "ordering"),
                    [
                        Out(
                            "equals-method",
                            Accept("char の値の Equals(object) は実行時の型が違う畳み（項目 xt2）")
                        ),
                        Out(
                            "not-equal",
                            LevelReason.Pending(
                                BindingSlice,
                                "整数の列と char の値の != は、値の束縛の生成の表の網羅の配列が QuickER 版・インメモリで流す行に無い（EF Core 版だけが持つ）"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "char のリストを整数の並びとして Contains に渡すことは C# で書けない"
                            ),
                            "in",
                            "not-in"
                        ),
                        Out(
                            "string-match",
                            Accept("文字列一致は文字列の列の比べ方で、整数の列に当たらない")
                        ),
                    ],
                    with: [ImplicitCharValue]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query", "execute-delete"),
                    [
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                    ],
                    with: [ImplicitCharValue]
                ),
                HandWrittenOnly("簡易 DSL に char の型は無く、発行器は char の値を書かない"),
                AxisAnswer.Range("backend")
            ),
            BindingAnswerOnly(
                "xb4",
                "varbinary(n) の列に宣言長を超え超過が 0x00 だけの値を書くと切って保存されるのに、クエリは切らない値と DATALENGTH で比べ、書いた値で見つからなかった（review-measure3 v10）",
                AxisAnswer.Cross(
                    "column-type",
                    In("binary"),
                    [
                        Out("floating", Accept("保存の形へ切る規則はバイナリの列だけが持つ")),
                        .. OutEach(
                            Accept(
                                "保存の形へ切る規則はバイナリの列だけが持ち、ほかの列の型に当たらない"
                            ),
                            [.. ColumnTypeLevels.Except(["binary"])]
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "value-pool",
                    "超えた分が 0x00 だけかは値のプールの水準に無いバイナリの値の形で、述語の表の行（超過の中身）が並べる"
                ),
                AxisAnswer.Cross(
                    "value-count",
                    In("single", "list"),
                    [
                        Out(
                            "array",
                            LevelReason.Pending(
                                BindingSlice,
                                "超えた分が 0x00 だけの値の配列の IN は述語の表に無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    In("captured"),
                    [
                        Out(
                            "constant",
                            Accept("バイナリの値は C# の定数にならない（配列は定数にできない）")
                        ),
                        .. OutEach(
                            LevelReason.Pending(
                                BindingSlice,
                                "メソッド呼び出し・ImmutableArray で渡す超えた分が 0x00 だけの値は述語の表に無い"
                            ),
                            "method-call",
                            "immutable-array"
                        ),
                        Out(
                            "lambda",
                            Accept(
                                "ラムダを含む式は SQLite の EF Core 版の整数と decimal の書き換えの腕で、バイナリの値に当たらない"
                            )
                        ),
                        Out(
                            "narrowing-cast",
                            Accept("値を変える型変換は数の値の形で、バイナリの値に当たらない")
                        ),
                        Out(
                            "implicit-char",
                            Accept(
                                "char の暗黙の変換は整数の列の値の形で、バイナリの値に当たらない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain"),
                    [
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                BindingSlice,
                                "保存の形へ切る規則は [SqlColumnType] の長さを読み、手書きの [Column] のバイナリの列の形は行に無い"
                            )
                        ),
                        Out(
                            "column-to-column",
                            Accept("保存の形へ切るのは比べる値で、列どうしの比べは値を持たない")
                        ),
                        .. OutEach(
                            Accept(
                                "バイナリの列に値を保つ変換・日付部品・値を変える変換・符号だけの変換は無い"
                            ),
                            "preserving-conversion",
                            "date-part",
                            "narrowing-cast",
                            "sign-cast"
                        ),
                        Out(
                            "value-object",
                            LevelReason.Pending(
                                BindingSlice,
                                "値オブジェクトのバイナリの列は述語の表の図に無い（4XT2 と同じ漏れた道）"
                            )
                        ),
                        Out(
                            "navigation",
                            Accept(
                                "ナビゲーションは翻訳器が翻訳不能として断り、束縛の分岐に入らない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("equal", "not-equal", "in"),
                    [
                        Out(
                            "equals-method",
                            LevelReason.Pending(
                                BindingSlice,
                                "バイナリの列の Equals のメソッドの形が保存の形へ切る規則を通るかは行に無い"
                            )
                        ),
                        Out(
                            "not-in",
                            Accept(
                                "NOT IN の否定は既存の行 binary-not-in-list が持ち、要素を保存の形へ切る関数は IN と同じ"
                            )
                        ),
                        Out(
                            "ordering",
                            Accept("バイナリは順序で比べられない（C# の byte[] に < は無い）")
                        ),
                        Out(
                            "string-match",
                            Accept("文字列一致は文字列の列の比べ方で、バイナリの列に当たらない")
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query"),
                    [
                        Out(
                            "execute-delete",
                            LevelReason.Pending(
                                BindingSlice,
                                "超えた分が 0x00 だけの値を ExecuteDelete の条件で流す行は述語の表に無い"
                            )
                        ),
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                    ]
                ),
                BothConditionSources("バイナリの列とパラメータの比べ（総当たりの族の単位）"),
                AxisAnswer.Range("backend")
            ),
            BindingAnswerOnly(
                "ha3",
                "SQLite の EF Core 版の整数と decimal の書き換えが、値型のコレクション（ImmutableArray<decimal?>）の Contains を IEnumerable へ通さず ArgumentException になった（review-measure3 v7）",
                AxisAnswer.Cross(
                    "column-type",
                    In("int", "bigint", "decimal"),
                    [
                        Out(
                            "floating",
                            Accept(
                                "C# は浮動小数点の列と decimal の値を暗黙に比べられず、整数と decimal の書き換えに当たらない"
                            )
                        ),
                        .. NonNumericColumns("書き換えは整数の列と decimal の値の等値で"),
                    ],
                    with: [ImmutableArrayValue]
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    In("integral-decimal", "fraction"),
                    [
                        Out(
                            "beyond-single-precision",
                            Accept(
                                "単精度で正確でない double は decimal の値でなく、整数と decimal の書き換えに当たらない"
                            )
                        ),
                        Out(
                            "null-value",
                            LevelReason.Pending(
                                EfCoreTriggerSlice,
                                "null を含む ImmutableArray<decimal?> の Contains（HA3 の再現の形）は行に無い"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "日時・文字列・bool の値は整数と decimal の書き換えに当たらない"
                            ),
                            "datetime-kind",
                            "time-of-day",
                            "off-step",
                            "non-ascii",
                            "bool"
                        ),
                        Out(
                            "range-edge",
                            Accept(
                                "書き換えは値が整数の decimal かだけを見て、範囲の端で分岐しない（P1 の行が範囲の外を受ける）"
                            )
                        ),
                        Out(
                            "changed-by-cast",
                            Accept(
                                "型変換で値が変わる値は項目 xt4 の腕で、値型のコレクションの通し方を変えない"
                            )
                        ),
                    ],
                    with: [ImmutableArrayValue]
                ),
                AxisAnswer.Cross(
                    "value-count",
                    In("list"),
                    [
                        Out("single", Accept("単一の値は Contains を持たない")),
                        Out(
                            "array",
                            Accept(
                                "配列の静的な Contains（Enumerable.Contains の呼び出しの形）は既存の配列の水準が受け持つ"
                            )
                        ),
                    ],
                    with: [ImmutableArrayValue]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    In("immutable-array"),
                    [
                        .. OutEach(
                            Accept(
                                "値型のコレクションの腕は ImmutableArray の Contains の形だけで、ほかの値の形は既存の水準が受ける"
                            ),
                            "captured",
                            "constant",
                            "method-call",
                            "lambda",
                            "narrowing-cast",
                            "implicit-char"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain", "preserving-conversion", "sign-cast"),
                    [
                        Out(
                            "no-sql-column-type",
                            Accept("EF Core 版は [SqlColumnType] を読まずモデルの列の型で束縛する")
                        ),
                        Out(
                            "column-to-column",
                            Accept("書き換えは値のコレクションの Contains だけに掛かる")
                        ),
                        Out(
                            "date-part",
                            Accept(
                                "日付部品は日時の列の形で、整数と decimal の書き換えに当たらない"
                            )
                        ),
                        Out(
                            "narrowing-cast",
                            Accept(
                                "列の側の縮める変換は縮める変換の値のプールと組み、書き換えの値と別（isValid）"
                            )
                        ),
                        Out(
                            "value-object",
                            LevelReason.Pending(
                                BindingSlice,
                                "値オブジェクトの数の列の ImmutableArray の Contains は生成の表の図に無い（4XT2 と同じ漏れた道）"
                            )
                        ),
                        Out(
                            "navigation",
                            Accept(
                                "ナビゲーションは翻訳器が翻訳不能として断り、書き換えの分岐に入らない"
                            )
                        ),
                    ],
                    with: [ImmutableArrayValue]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("in", "not-in"),
                    [
                        Out("equals-method", Accept("書き換えは Contains だけに掛かる")),
                        .. OutEach(
                            Accept(
                                "ImmutableArray の Contains は IN・NOT IN とだけ組む（isValid）"
                            ),
                            "equal",
                            "not-equal",
                            "ordering"
                        ),
                        Out(
                            "string-match",
                            Accept("文字列一致は文字列の列の比べ方で、数の値に当たらない")
                        ),
                    ],
                    with: [ImmutableArrayValue]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query", "execute-delete"),
                    [
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                    ],
                    with: [ImmutableArrayValue]
                ),
                HandWrittenOnly(
                    "発行器は IN のリストを ToList() で List へ持ち上げ、ImmutableArray を書かない（src/QuickER.CodeGen.CSharp/Queries/QueryConditionCSharpEmitter.cs の LiftList）"
                ),
                AxisAnswer.Range("backend")
            ),
            BindingAnswerOnly(
                "p1",
                "QuickER 版の SQLite で、整数の列と比べる decimal の値が REAL へ丸まり、long の範囲の外・2^53 を超える整数の間の小数が隣の行に当たった（値のプールの正本の区切りのフェーズ 3a で止めた指摘）",
                AxisAnswer.Cross(
                    "column-type",
                    In("int", "bigint"),
                    [
                        Out(
                            "floating",
                            Accept(
                                "C# は浮動小数点の列と decimal の値を暗黙に比べられず、decimal の値の束縛に当たらない"
                            )
                        ),
                        Out(
                            "decimal",
                            Accept(
                                "decimal の列と decimal の値は REAL へ丸めない（整数の列だけを decimal へ広げて比べる腕）"
                            )
                        ),
                        .. NonNumericColumns("decimal の値の束縛は数の列の比べで"),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    In("range-edge", "fraction", "integral-decimal"),
                    [
                        Out(
                            "beyond-single-precision",
                            Accept(
                                "単精度で正確でない double は decimal の値でなく、REAL へ丸める decimal の束縛と別の腕（項目 old-758cbbf）"
                            )
                        ),
                        Out(
                            "null-value",
                            LevelReason.Pending(
                                EfCoreTriggerSlice,
                                "QuickER 版は値の側の null を IS NULL へ補償する（src/QuickER.Runtime/CLAUDE.md「式の翻訳と NULL 補償」）が、範囲の EF Core 版で null の decimal の値を整数の列と比べる形は確かめていない"
                            )
                        ),
                        .. OutEach(
                            Accept("日時・文字列・bool の値は decimal の値の束縛に当たらない"),
                            "datetime-kind",
                            "time-of-day",
                            "off-step",
                            "non-ascii",
                            "bool"
                        ),
                        Out(
                            "changed-by-cast",
                            Accept(
                                "型変換で値が変わる値は値の側の縮める変換（項目 xt4）で、decimal の値の束縛と別"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross("value-count", In("single", "list", "array"), []),
                AxisAnswer.Cross(
                    "value-shape",
                    In("captured", "constant", "method-call"),
                    [
                        Out(
                            "lambda",
                            Accept(
                                "ラムダを含む式は SQLite の EF Core 版の書き換えの腕（項目 ha4）で、QuickER 版の束縛を変えない"
                            )
                        ),
                        Out(
                            "narrowing-cast",
                            Accept(
                                "縮める変換の値は縮める変換の値のプールと組み、decimal の値の束縛と別（isValid）"
                            )
                        ),
                        Out("implicit-char", Accept("char の値は整数へ広がり、decimal の値でない")),
                        Out(
                            "immutable-array",
                            LevelReason.Pending(
                                BindingSlice,
                                "P1 の必ず含む行と述語の表の行に、整数の列と REAL へ丸めると行に重なる decimal の値の ImmutableArray の Contains は無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain", "preserving-conversion", "sign-cast"),
                    [
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                BindingSlice,
                                "QuickER 版の SQLite の束縛は列の型の宣言を読み、手書きの [Column] の整数の列と decimal の値の形は行に無い"
                            )
                        ),
                        Out(
                            "column-to-column",
                            Accept(
                                "列どうしの比べは値を束縛せず、decimal の値を畳む分岐に入らない（整数の列と decimal の列は述語の表の行 int-column-greater-decimal-column が受ける）"
                            )
                        ),
                        Out(
                            "date-part",
                            Accept("日付部品は日時の列の形で、decimal の値の束縛に当たらない")
                        ),
                        Out(
                            "narrowing-cast",
                            Accept(
                                "列の側の縮める変換は縮める変換の値のプールと組み、decimal の値の束縛と別（isValid）"
                            )
                        ),
                        Out(
                            "value-object",
                            LevelReason.Pending(
                                BindingSlice,
                                "値オブジェクトの整数の列と decimal の値は生成の表の図に無い（4XT2 と同じ漏れた道）"
                            )
                        ),
                        Out(
                            "navigation",
                            Accept(
                                "ナビゲーションは翻訳器が翻訳不能として断り、束縛の分岐に入らない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("equal", "not-equal", "ordering", "in", "not-in"),
                    [
                        Out(
                            "equals-method",
                            LevelReason.Pending(
                                BindingSlice,
                                "Equals のメソッドの形が == の補い（IntegralDecimalComparison）を通らない形（4XT4・review-measure4）は行に無い"
                            )
                        ),
                        Out(
                            "string-match",
                            Accept("文字列一致は文字列の列の比べ方で、数の値に当たらない")
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query", "execute-delete"),
                    [
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                    ]
                ),
                BothConditionSources(
                    "整数の列と decimal の値の束縛（総当たりの bigint と decimal のパラメータの単位）"
                ),
                AxisAnswer.Range("backend")
            ),
        ];

    /// <summary>値の束縛の領域の列の型の水準（答えだけの項目が入れない水準を並べる）</summary>
    private static string[] ColumnTypeLevels =>
        [
            "date",
            "datetime2",
            "datetime",
            "smalldatetime",
            "time",
            "int",
            "bigint",
            "decimal",
            "money",
            "bit",
            "string",
            "binary",
        ];

    /// <summary>交差の相手：bool の列（XT5）</summary>
    private static LevelRef BitColumn => new("ColumnType", "bit");

    /// <summary>交差の相手：char の暗黙の変換の値（XB3）</summary>
    private static LevelRef ImplicitCharValue => new("ValueShape", "implicit-char");

    /// <summary>交差の相手：ImmutableArray の Contains（HA3）</summary>
    private static LevelRef ImmutableArrayValue => new("ValueShape", "immutable-array");

    /// <summary>ExecuteUpdate の経路を入れない理由（答えだけの項目の照らす範囲は QuickER 版・インメモリを含む）</summary>
    private static LevelReason ExecuteUpdateOutOfRange =>
        Accept(
            "ExecuteUpdate は EF Core 版だけの経路で、照らす範囲の QuickER 版・インメモリに無い（EF Core 版の ExecuteUpdate の WHERE は ExecuteDelete と同じ束縛の腕）"
        );

    /// <summary>SaveChanges の経路を入れない理由</summary>
    private static LevelReason SaveChangesBindsNoComparison =>
        Accept("SaveChanges は比べる値を束縛しない（書く値の束縛で、インターセプターも変えない）");

    /// <summary>方言名（PE4 の照らす範囲）</summary>
    private const string DialectNamesPostgreSql = "postgresql";

    /// <summary>方言名（PE4 の照らす範囲）</summary>
    private const string DialectNamesSqlite = "sqlite";

    /// <summary>SQLite の判定の領域の答えだけの項目（照らす範囲は SQLite だけで、領域の範囲の名前に入れない名前は無い）</summary>
    private static BranchAxisItem SqliteAnswerOnly(
        string id,
        string finding,
        params AxisAnswer[] answers
    ) => AnswerOnly(id, finding, SqliteJudgment, ["sqlite"], [], answers);

    /// <summary>
    /// 値の束縛の領域の答えだけの項目（照らす範囲は述語の表と値の束縛の生成の表が流す 8 つの実装先。リモートは式木を転送しないので入れない）
    /// </summary>
    private static BranchAxisItem BindingAnswerOnly(
        string id,
        string finding,
        params AxisAnswer[] answers
    ) =>
        AnswerOnly(
            id,
            finding,
            ValueBinding,
            [.. RuntimeTargets.Where(target => target != "Remote")],
            [
                new(
                    "Remote",
                    Accept(
                        "Query() はリモート面に無く式木はサーバーへ転送されないので、翻訳器とインターセプターの分岐をリモートの実装先が持たない"
                    ),
                    "tests/QuickER.Tests.Integration/GeneratedRuntime/runtime-matrix.md「`TranslatorParity`」"
                ),
            ],
            answers
        );

    /// <summary>
    /// 条件の出どころの答え：手で書いた LINQ を入れ、簡易 DSL の発行器の条件も同じ分岐を通るが照らす先にできないので Pending で入れない
    /// </summary>
    /// <param name="branch">発行器の条件も通る分岐</param>
    private static AxisAnswer BothConditionSources(string branch) =>
        AxisAnswer.Cross(
            "condition-source",
            In("hand-written-linq"),
            [
                Out(
                    "dsl-emitter",
                    LevelReason.Pending(
                        BindingSlice,
                        $"簡易 DSL の発行器の条件も{branch}を通るが、簡易 DSL の総当たりの単位は札の対象の表でないので照らす先にできない（決めること 13 の札の外の道）"
                    )
                ),
            ]
        );

    /// <summary>条件の出どころの答え：手で書いた LINQ だけが分岐に入る形を書ける（発行器はその形を書かない）</summary>
    /// <param name="why">発行器がその形を書かない理由</param>
    private static AxisAnswer HandWrittenOnly(string why) =>
        AxisAnswer.Cross(
            "condition-source",
            In("hand-written-linq"),
            [Out("dsl-emitter", Accept(why))]
        );

    /// <summary>同じ理由で入れない水準を並べる</summary>
    private static IEnumerable<LevelExclusion> OutEach(
        LevelReason reason,
        params string[] levels
    ) => levels.Select(level => Out(level, reason));

    /// <summary>QuickER 版・インメモリの指摘のセルの判定役（値の束縛の生成の表と、指摘のセルの照合）</summary>
    private const string QuickErBindingJudge =
        "`GeneratedRuntime/TranslatorParityBindings`（`TranslatorParityRuntimeTestsBase.LedgerCells_FollowStatus`・`TranslatorParityRuntimeTestsBase.Binding_MatchesCSharp`）";

    /// <summary>EF Core 版の指摘のセルの判定役（値の束縛の生成の表と、指摘のセルの照合）</summary>
    private const string EfCoreBindingJudge =
        "`GeneratedRuntime/TranslatorParityBindings`（`TranslatorParityEfCoreRuntimeTestsBase.LedgerCells_FollowStatus`・`TranslatorParityEfCoreRuntimeTestsBase.Binding_MatchesCSharp`）";

    /// <summary>照らす先が無い水準</summary>
    private static AxisLevel NotCreatedLevel(string id, string name, LevelReason reason) =>
        new(id, name, [], reason);

    /// <summary>照らす先を持つ水準</summary>
    private static AxisLevel Level(string id, string name, params LevelTarget[] targets) =>
        new(id, name, targets);

    /// <summary>照らす先：形の行の水準</summary>
    private static LevelTarget Shape(string factor, string level) =>
        LevelTarget.Generated(ShapeTable, factor, level);

    /// <summary>照らす先：値の束縛の生成の表の水準</summary>
    private static LevelTarget Bind(string factor, string level) =>
        LevelTarget.Generated(BindingTable, factor, level);

    /// <summary>照らす先：同期計画の総当たりの生成器の形</summary>
    private static LevelTarget Fuzz(string shape) => LevelTarget.Fuzz(FuzzPart, shape);

    /// <summary>照らす先：同期の期待の行</summary>
    private static LevelTarget Expect(string row) => LevelTarget.Row(ExpectationRows, row);

    /// <summary>照らす先：同期のエンジンの決まった形の行</summary>
    private static LevelTarget EngineFixed(string row) => LevelTarget.Row(EngineFixedRows, row);

    /// <summary>照らす先：トリガーの記録の表の行</summary>
    private static LevelTarget Recording(string row) => LevelTarget.Row(RecordingRows, row);

    /// <summary>照らす先：トリガーの守りの表の行</summary>
    private static LevelTarget Guard(string row) => LevelTarget.Row(GuardRows, row);

    /// <summary>照らす先：同期のモデルの手で書いた決定的なシナリオ</summary>
    private static LevelTarget Scenario(string row) => LevelTarget.Row(ModelScenarios, row);

    /// <summary>照らす先：述語の表の行</summary>
    private static LevelTarget Predicate(string row) => LevelTarget.Row(PredicateRows, row);

    /// <summary>実 DB の段を持つ期待の行（判定役の独立の行＝実 DB の答えで照らす）</summary>
    private static RowRef ExpectRow(string row) => new(ExpectationRows, row);

    /// <summary>形の行の必ず含む行（判定役の独立の行＝普段の実 DB でも流れる）</summary>
    private static RowRef ShapeRequired(string row) => new(ShapeRequiredRows, row);

    /// <summary>入れる水準</summary>
    private static IReadOnlyList<LevelInclusion> In(params string[] levels) =>
        [.. levels.Select(level => new LevelInclusion(level, []))];

    /// <summary>入れない水準</summary>
    private static LevelExclusion Out(string level, LevelReason reason) => new(level, reason);

    /// <summary>事実で関係しない理由</summary>
    private static LevelReason Accept(string reason) => LevelReason.Accepted(reason);

    /// <summary>判定役が読まない宣言の点検</summary>
    private static DeclarationCheck Decl(string member, string levels) =>
        new(member, levels, false);

    /// <summary>判定役が読む宣言の点検（実 DB の行か独立の写しの行を名指しする）</summary>
    private static DeclarationCheck Reads(string member, string levels, RowRef witness) =>
        new(member, levels, true, witness);

    /// <summary>日時の値の分岐で、数・bool・文字列・バイナリの列を入れない</summary>
    private static IEnumerable<LevelExclusion> NonDateTimeColumns(
        string why,
        params string[] except
    ) =>
        new[] { "int", "bigint", "decimal", "money", "bit", "string", "binary", "time" }
            .Except(except, StringComparer.Ordinal)
            .Select(level =>
                Out(level, Accept($"{why}、日時でない列（{level}）と比べる値は日時の値にならない"))
            );

    /// <summary>数の値の分岐で、日時・bool・文字列・バイナリの列を入れない</summary>
    private static IEnumerable<LevelExclusion> NonNumericColumns(string why) =>
        new[]
        {
            "date",
            "datetime2",
            "datetime",
            "smalldatetime",
            "time",
            "money",
            "bit",
            "string",
            "binary",
        }.Select(level =>
            Out(level, Accept($"{why}、数でない列（{level}）は数の値と比べられない（isValid）"))
        );

    /// <summary>日時の値の分岐で、数・文字列・bool の値のプールを入れない</summary>
    private static IEnumerable<LevelExclusion> NumericPools(string why) =>
        new[] { "fraction", "integral-decimal", "changed-by-cast", "non-ascii", "bool" }.Select(
            level =>
                Out(
                    level,
                    Accept($"{why}、日時でない値のプール（{level}）は日時の列と組まない（isValid）")
                )
        );

    /// <summary>Kind と時刻の分岐で、刻み・範囲の端・数・文字列・bool の値のプールを入れない</summary>
    private static IEnumerable<LevelExclusion> NonKindPools(string why) =>
        new[]
        {
            ("off-step", "列の刻みの外"),
            ("range-edge", "範囲の端"),
            ("fraction", "数の端数"),
            ("integral-decimal", "整数の値の decimal"),
            ("changed-by-cast", "型変換で値が変わる数"),
            ("non-ascii", "ASCII の外の文字"),
            ("bool", "bool の値"),
        }.Select(pair => Out(pair.Item1, Accept($"{why}、{pair.Item2}で分岐しない")));

    /// <summary>答えだけの項目（低の指摘・過去の修正。照らす範囲と、領域の範囲の名前のうち範囲に入れない名前の理由を持つ）</summary>
    private static BranchAxisItem AnswerOnly(
        string id,
        string finding,
        string area,
        IReadOnlyList<string> range,
        IReadOnlyList<RangeExclusion> rangeExclusions,
        params AxisAnswer[] answers
    ) =>
        new(id, finding, area, BranchAxisStatus.AnswerOnly, null, null, "", answers, null)
        {
            Range = range,
            RangeExclusions = rangeExclusions,
        };

    /// <summary>結び済み・修正済みの項目（同期の計画の領域・区切り c で直した）</summary>
    private static BranchAxisItem BoundFixed(
        string id,
        string finding,
        BranchBinding binding,
        string judge,
        params AxisAnswer[] answers
    ) => BoundFixed(id, finding, SyncPlan, binding, judge, answers);

    /// <summary>結び済み・修正済みの項目（領域を名指す。値の束縛の領域は区切り a で直した）</summary>
    private static BranchAxisItem BoundFixed(
        string id,
        string finding,
        string area,
        BranchBinding binding,
        string judge,
        params AxisAnswer[] answers
    ) => new(id, finding, area, BranchAxisStatus.BoundFixed, null, binding, judge, answers, null);
}
