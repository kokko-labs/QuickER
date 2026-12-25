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
    /// <summary>領域の標準の軸の一覧の Id：生 SQL の引数と結果</summary>
    public const string RawSql = "raw-sql";

    /// <summary>札の対象の表の名前：生 SQL の引数と結果の行（実 DB の答え）</summary>
    public const string RawSqlRows = "RawSqlBindingRows";

    /// <summary>札の対象の表の名前：生 SQL のドライバのコマンドの形の行</summary>
    public const string RawSqlCommands = "RawSqlCommandRows";

    /// <summary>札の対象の表の名前：SQLite の列の端の値の行（読む口ごとの答え）</summary>
    public const string SqliteColumnEdge = "SqliteColumnEdgeRows";

    /// <summary>札の対象の表の名前：SQL Server の文字列の列の値を送るパラメータの型の行</summary>
    public const string SqlServerTextParameter = "SqlServerTextParameterRows";

    /// <summary>札の対象の表の名前：SQL Server の照合順序ごとの文字列の書き込みの行（実 DB の答え）</summary>
    public const string SqlServerCodePageText = "SqlServerCodePageTextRows";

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

    /// <summary>札の対象の表の名前：2 つめの文脈の接続の持ち主の表（DB に接続しない）</summary>
    public const string HeldBackRows = "HeldBackOwnershipRows";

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
    public const string EfCoreTriggerSlice = NotGeneratedPolicies.QuickErFirstSlice;

    /// <summary>
    /// Oracle の前寄せの型の判定の項目（ah-move-first・m4-pe2）が、外部キーの端の計算列を入れない理由（製品の事実と 2026-11-30 の実測）
    /// </summary>
    private const string OracleComputedFkEndReason =
        "Oracle は計算列の型の変更を選べない案内の項目にする（宣言 SupportsComputedColumnTypeChange が偽＝src/QuickER.Provider.Oracle/OracleProvider.cs の 62 行・src/QuickER.Provider/SchemaDiffService.cs の 629 行）ので、前寄せする列の変更は計算列に当たらない。相手の端の計算列は今の型を普通の列と同じく読み、2026-11-30 の実測（Oracle 23）で、仮想列を参照する外部キーの子の NUMBER(10,2) → (12,2) は張ったまま受け、VARCHAR2 への変更は ORA-02267 で断る（普通の列の親と同じ）";

    /// <summary>
    /// 後の修正の区切り：簡易 DSL の総当たりの単位（札の対象の表でない）を照らす先にする（発行器の条件・単精度で正確でない double は
    /// 簡易 DSL の総当たりの単位だけが持つ）
    /// </summary>
    public const string DslUnitSlice = "区切り「簡易 DSL の総当たりの単位を照らす先にする」";

    /// <summary>
    /// 後の修正の区切り：[SqlColumnType] の無い手書きの [Column] の列（4XB2。属性の無い列の比べる値は AddWithValue へ落ちる。生成した列には
    /// 必ず属性があり、手書きの列だけの形なので、きっかけを待つ）
    /// </summary>
    public const string NoSqlColumnTypeTriggerSlice =
        "きっかけ待ち（4XB2・属性の無い手書きの [Column] が AddWithValue へ落ちる）";

    /// <summary>
    /// 後の修正の区切り：値オブジェクトの列を述語の表へ入れる（値の束縛の生成の表の列の型に無い文字列の列の値オブジェクトの形）
    /// </summary>
    public const string ValueObjectPredicateSlice =
        "区切り「値オブジェクトの列を述語の表へ入れる」";

    /// <summary>
    /// 後の修正の区切り：money の列を値の束縛の項目の交差の相手と組む（money の水準はこの区切りで作れるようにしたが、項目の交差の相手
    /// 〔ImmutableArray の値・char の暗黙の変換・値を変える型変換〕と組む行は網羅の配列に無く、必ず含む行を足して実 DB で確かめる）
    /// </summary>
    public const string MoneyColumnSlice = "区切り「money の列を値の束縛の項目の交差の相手と組む」";

    /// <summary>領域：EF Core（グラフ保存・文脈と接続の貸し出し）</summary>
    public const string EfCore = "ef-core";

    /// <summary>領域：生成サーバーの OpenAPI の説明書</summary>
    public const string OpenApi = "openapi";

    /// <summary>領域：生成の EditModel（行の編集・受け入れ・組み立て）</summary>
    public const string EditModel = "editmodel";

    /// <summary>領域：生成のナビゲーションの形（関係の形ごとの生成と実行）</summary>
    public const string Navigation = "navigation";

    /// <summary>OpenAPI の領域の範囲の名前（説明書は生成サーバーが出すので、実装先の正本 RuntimeTarget のリモートの名前 1 つ）</summary>
    public const string OpenApiTarget = "Remote";

    /// <summary>EditModel の領域の範囲の名前（EditModel は実装先に依らずクライアントの側で動くので、名前は 1 つ）</summary>
    public const string EditModelTarget = "EditModel";

    /// <summary>照らす先の生成の表：EditModel の操作の列のエンジン（QuickER.Tests の台帳の部分の名前）</summary>
    public const string EditModelOpsTable = "GeneratedRuntime/EditModelOps";

    /// <summary>照らす先の決まった形の行の表：EditModel のシナリオの表（QuickER.Tests の札の対象の表の名前）</summary>
    public const string EditModelScenarioRows = "EditModelScenarios";

    /// <summary>
    /// QuickER.Tests で照らす照らす先の出どころ（生成の表の部分と決まった形の行の表の名前）。ほかの出どころは Integration で照らす
    /// </summary>
    /// <remarks>
    /// QuickER.Tests は Integration の表を参照できず、Integration は QuickER.Tests の表を参照できないので、照らす先を出どころの名前で
    /// 2 つのアセンブリに分ける（照合は両方とも <see cref="BranchAxisLedgerChecks.LevelTargetProblems"/>）。ここに書いた名前は
    /// QuickER.Tests の出どころに実在し、Integration の出どころに無い。
    /// </remarks>
    public static IReadOnlyList<string> QuickErTestsTargetTables { get; } =
    [EditModelOpsTable, EditModelScenarioRows];

    /// <summary>修正の区切り：翻訳器（値の束縛の後から足した軸の未点検と、作れていない水準を答える）</summary>
    public const string FixTranslatorSlice = "修正の区切り「翻訳器」";

    /// <summary>区切り：台帳の EF Core の Pending の解除（EF Core 版だけの空きのうち、利用者のコードの形と EF Core の照らす先を確かめる）</summary>
    public const string EfCorePendingReleaseSlice = "区切り「台帳の EF Core の Pending の解除」";

    /// <summary>修正の区切り：SQLite・EditModel・OpenAPI（その 3 つの領域の後から足した軸の未点検と、作れていない水準を答える）</summary>
    public const string FixSqliteEditModelOpenApiSlice =
        "修正の区切り「SQLite・EditModel・OpenAPI」";

    /// <summary>
    /// 区切り：生成の構成の行を台帳の照らす先にする（生成の構成の行〔CodegenCaseTests〕と生成コードの通信の照合を台帳が照らす表に載せ、OpenAPI と生成の診断の水準を作る・未起動）
    /// </summary>
    public const string CodegenRowsTargetSlice = "区切り「生成の構成の行を台帳の照らす先にする」";

    /// <summary>
    /// 区切り：BackendParity の表を台帳の照らす先にする（実装先どうしの一致のシナリオ・SQL Server の own-write のケースを台帳が照らす表に載せ、EF Core とナビゲーションの形の領域の水準を作る・未起動）
    /// </summary>
    public const string BackendParityTargetSlice =
        "区切り「BackendParity の表を台帳の照らす先にする」";

    /// <summary>
    /// 後の区切り：BackendParity の世界の拡張（外部キーを含む一意制約を持つカスケードの子の表・主キーが複数列のカスケードの子の表を図に足し、
    /// 書く順と整合の検査の実装先どうしの一致を流す。作らない形の宣言 <c>unique-child-unfilled-foreign-key</c>・<c>composite-key-cascade-child</c> と同じ受け手）
    /// </summary>
    public const string BackendParityWorldSlice = "後の区切り（BackendParity の世界の拡張）";

    /// <summary>EF Core の領域の範囲の名前（実装先の正本 RuntimeTarget のうち EF Core 版の 5 つ。Integration のテストが列挙と照らす）</summary>
    private static readonly string[] EfCoreTargets =
    [
        "EfCoreSqlServer",
        "EfCoreSqlite",
        "EfCorePostgreSql",
        "EfCoreMySql",
        "EfCoreOracle",
    ];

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

    /// <summary>
    /// 値の束縛の領域の範囲の全体（実装先 × 書き手 × 構成）。値は文字通りに全部を列挙する（範囲の名前の配列を使い回すと、配列に値を足した
    /// とき古い主張が黙って新しい値まで覆う）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 構成は 4 つ：製品の既定・EF Core の版の既定・EF Core のプロバイダのオプション・ADO のドライバの接続のオプション（Microsoft.Data.Sqlite
    /// の <c>Foreign Keys</c>・<c>Default Timeout</c>・<c>Pooling</c>、SqlClient の接続の設定）。リモートはサーバーが QuickER 版・EF Core 版の
    /// どちらでもあるので、全部の構成が成り立つ。
    /// </para>
    /// </remarks>
    private static readonly ScopeUniverse ValueBindingUniverse = new(
        [
            new(
                "target",
                "実装先",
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
                ]
            )
            {
                Canonical = "RuntimeTarget",
            },
            new("writer", "書き手", ["generated", "user-code"])
            {
                NoCanonicalReason =
                    "書き手は生成コードか利用者が書いたコードかのテストの区分で、製品に列挙は無い",
            },
            new(
                "config",
                "構成",
                [
                    "product-default",
                    "ef-core-version-default",
                    "ef-core-provider-option",
                    "driver-connection-option",
                ]
            )
            {
                NoCanonicalReason =
                    "構成は製品の既定・EF Core の版の既定・EF Core のプロバイダのオプション・ADO のドライバの接続のオプションのテストの区分で、製品に列挙は無い",
            },
        ],
        [
            new(
                ScopeBox.Of(
                    ("target", ["AdoSqlServer", "AdoSqlite", "InMemory"]),
                    ("writer", ["generated", "user-code"]),
                    ("config", ["ef-core-version-default", "ef-core-provider-option"])
                ),
                "QuickER 版（ADO）とインメモリの実装先は EF Core を使わないので、EF Core の版の既定と EF Core のプロバイダのオプションの構成を持たない"
            ),
            new(
                ScopeBox.Of(
                    ("target", ["InMemory"]),
                    ("writer", ["generated", "user-code"]),
                    ("config", ["driver-connection-option"])
                ),
                "インメモリの実装先は DB に接続しないので、ADO のドライバの接続のオプションの構成を持たない"
            ),
        ]
    );

    /// <summary>
    /// 翻訳器の主張（関係ない・入れない）の根拠の範囲（述語の表と値の束縛の生成の表が流す箱を確かめ、EF Core 版の利用者のコードと EF Core の構成は覆わない）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 確かめた箱：QuickER 版（ADO）の 2 つは生成と利用者のコード（値オブジェクトの手書きの部品・利用者の型の行）を製品の既定と同じ接続の文字列で流す。
    /// インメモリは同じ行を C# の評価で流す。EF Core 版の 5 つは素の図の行（生成のコード）を同じ接続の文字列で流し、主張が EF Core 版に当たらない理由
    /// （翻訳器を通らない）を同じ行の結果で照らす。全実装先が条件を入れる共通の入口（<c>SqlQuery.Where</c> の文字列一致の null のパターンのガード）の主張は、
    /// EF Core 版の 5 つでもガードを通る同じ行の結果で照らす。リモートは照らす範囲に入れない名前の Accepted（Query() はリモート面に無い）で、分岐そのものを持たない。
    /// </para>
    /// <para>
    /// 覆わない箱：EF Core 版の利用者のコードの形（値オブジェクトの列を EF Core 版で生成しない＝作らない形 efcore-value-object-columns）と、EF Core の版の
    /// 既定・プロバイダのオプションの構成（構成の既定の軸の持ち分）。
    /// </para>
    /// </remarks>
    private static readonly EvidenceScope TranslatorClaimScope = new(
        [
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
                ("target", [.. EfCoreTargets]),
                ("writer", ["generated"]),
                ("config", ["product-default", "driver-connection-option"])
            ),
            ScopeBox.Of(
                ("target", ["Remote"]),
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
            ),
        ],
        [
            new(
                ScopeBox.Of(
                    ("target", [.. EfCoreTargets]),
                    ("writer", ["user-code"]),
                    (
                        "config",
                        [
                            "product-default",
                            "ef-core-version-default",
                            "ef-core-provider-option",
                            "driver-connection-option",
                        ]
                    )
                ),
                LevelReason.Pending(
                    EfCorePendingReleaseSlice,
                    "EF Core 版の利用者のコードの形（値オブジェクトの手書きの部品・利用者の型）を流す行が無いので、EF Core 版の同じ行の結果で確かめる"
                )
            ),
            new(
                ScopeBox.Of(
                    ("target", [.. EfCoreTargets]),
                    ("writer", ["generated"]),
                    ("config", ["ef-core-version-default", "ef-core-provider-option"])
                ),
                LevelReason.Pending(
                    EfCorePendingReleaseSlice,
                    "述語の表は EF Core の版の既定とプロバイダのオプションを変えた構成で流さないので、構成の既定の軸の水準として確かめる"
                )
            ),
        ]
    );

    /// <summary>
    /// 値の束縛の領域の範囲の全体を確かめた範囲（照らす範囲に入れない名前のリモートの主張のように、実装先・書き手・構成のどれでも同じ答えの主張に使う）
    /// </summary>
    private static readonly EvidenceScope ValueBindingWholeScope = EvidenceScope.All(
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

    /// <summary>同期の計画の領域の範囲の全体（方言 × 型の系統 × 位置 × 断られるとみなす文の数）</summary>
    private static readonly ScopeUniverse SyncPlanUniverse = new(
        [
            new("dialect", "方言", ["sqlserver", "postgresql", "mysql", "oracle", "sqlite"])
            {
                Canonical = "DialectNames.All",
            },
            new("type-family", "型の系統", ["measured", "unmeasured"])
            {
                NoCanonicalReason =
                    "型の系統は取込が事実（列の最大バイト数など）を測る型か測らない型かのテストの区分で、製品に列挙は無い",
            },
            new("position", "位置", ["parent", "child"])
            {
                NoCanonicalReason =
                    "位置は外部キーの親の端か子の端かのテストの区分で、製品に列挙は無い",
            },
            new("presumed", "断られるとみなす文の数", ["at-most-one", "two-or-more"])
            {
                NoCanonicalReason =
                    "前寄せの判定が断られるとみなす文（等級 Presumed）を計画に幾つ持つかのテストの区分で、製品に列挙は無い",
            },
        ],
        []
    );

    /// <summary>同期のエンジンの領域の範囲の全体（転送 × 行の出どころ）</summary>
    private static readonly ScopeUniverse SyncEngineUniverse = new(
        [
            new("transport", "転送", ["Direct", "Http", "SqlServer", "SqlServerHttp"])
            {
                Canonical = "SyncModelTransport",
            },
            new(
                "row-origin",
                "行の出どころ",
                ["downloaded", "discarded-read-by-key", "unsent", "engine-written"]
            )
            {
                NoCanonicalReason =
                    "行の出どころは端末の行がどの経路で書かれたかのテストの区分（エンジンの状態の表の印の組み合わせ）で、製品に列挙は無い",
            },
        ],
        []
    );

    /// <summary>SQLite の判定の領域の範囲の全体（接続 × 文。取込の接続は計画の DDL を流さない）</summary>
    private static readonly ScopeUniverse SqliteJudgmentUniverse = new(
        [
            new("connection", "接続", ["plan-copy", "executor", "import"])
            {
                NoCanonicalReason =
                    "接続は QuickER が SQLite を開く経路（計画の写し・同期の実行器・取込）のテストの区分で、製品に列挙は無い",
            },
            new("statement", "文", ["plan-ddl", "catalog-text", "pragma"])
            {
                NoCanonicalReason =
                    "文は流す文の出どころ（計画の DDL・DB の定義の原文・PRAGMA）のテストの区分で、製品に列挙は無い",
            },
        ],
        [
            new(
                ScopeBox.Of(("connection", ["import"]), ("statement", ["plan-ddl"])),
                "取込の接続はカタログを読むだけで、同期の計画の DDL を流さない"
            ),
        ]
    );

    /// <summary>EF Core の領域の範囲の全体（実装先 × 構成）</summary>
    private static readonly ScopeUniverse EfCoreUniverse = new(
        [
            new(
                "target",
                "実装先",
                [
                    "EfCoreSqlServer",
                    "EfCoreSqlite",
                    "EfCorePostgreSql",
                    "EfCoreMySql",
                    "EfCoreOracle",
                ]
            )
            {
                Canonical = "RuntimeTarget.EfCore",
            },
            new(
                "config",
                "構成",
                ["product-default", "ef-core-version-default", "ef-core-provider-option"]
            )
            {
                NoCanonicalReason =
                    "構成は生成の DbContext の既定・EF Core の版が決める既定・利用者がプロバイダに渡すオプションのテストの区分で、製品に列挙は無い",
            },
        ],
        []
    );

    /// <summary>OpenAPI の領域の範囲の全体（説明書の作り方 × サーバーの裏の実装先）</summary>
    private static readonly ScopeUniverse OpenApiUniverse = new(
        [
            new("document", "説明書", ["with-transform", "without-transform"])
            {
                NoCanonicalReason =
                    "説明書は生成の変換（AddGeneratedRemoteOpenApi）を足したか足さないかのテストの区分で、製品に列挙は無い",
            },
            new("server", "サーバーの裏", ["quicker", "ef-core"])
            {
                NoCanonicalReason =
                    "サーバーの裏は生成サーバーが QuickER 版・EF Core 版のどちらのリポジトリを使うかのテストの区分で、製品に列挙は無い",
            },
        ],
        []
    );

    /// <summary>EditModel の領域の範囲の全体（組み立て × 呼び出し手）</summary>
    private static readonly ScopeUniverse EditModelUniverse = new(
        [
            new("build", "組み立て", ["display-build", "save-build"])
            {
                NoCanonicalReason =
                    "組み立ては Mapper が表示用・保存用のどちらで EditModel を組んだかのテストの区分で、製品に列挙は無い",
            },
            new("caller", "呼び出し手", ["data-binding", "code"])
            {
                NoCanonicalReason =
                    "呼び出し手は WPF のデータバインディング（IEditableObject）か利用者のコードかのテストの区分で、製品に列挙は無い",
            },
        ],
        []
    );

    /// <summary>ナビゲーションの形の領域の範囲の全体（実装先 × 操作）</summary>
    private static readonly ScopeUniverse NavigationUniverse = new(
        [
            new(
                "target",
                "実装先",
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
                ]
            )
            {
                Canonical = "RuntimeTarget",
            },
            new("operation", "操作", ["generate", "include", "graph-save"])
            {
                NoCanonicalReason =
                    "操作は生成（コンパイル）・Include の取得・グラフ保存のテストの区分で、製品に列挙は無い",
            },
        ],
        []
    );

    /// <summary>生 SQL の口を持つ実装先（インメモリとリモートは生 SQL を受けない）</summary>
    private static readonly string[] RawSqlTargets =
    [
        "AdoSqlServer",
        "AdoSqlite",
        "EfCoreSqlServer",
        "EfCoreSqlite",
        "EfCorePostgreSql",
        "EfCoreMySql",
        "EfCoreOracle",
    ];

    /// <summary>生 SQL の領域の範囲の全体（実装先 × 引数の結びと結果の読み取り）</summary>
    private static readonly ScopeUniverse RawSqlUniverse = new(
        [
            new("target", "実装先", RawSqlTargets) { Canonical = "RuntimeTarget.RawSql" },
            new("side", "面", ["arguments", "results"])
            {
                NoCanonicalReason =
                    "面は RawSqlMapper の 2 つの仕事（引数をコマンドへ結ぶ・結果の行を読む）の区分で、製品に列挙は無い",
            },
        ],
        []
    );

    /// <summary>生 SQL の領域の全体で確かめた範囲（どの実装先も同じ <c>RawSqlMapper</c> を通る）</summary>
    private static EvidenceScope RawSqlWholeScope =>
        EvidenceScope.All(
            ScopeBox.Of(("target", RawSqlTargets), ("side", ["arguments", "results"]))
        );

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
                        Level(
                            "money",
                            "money（小数 4 桁。smallmoney は簡易 DSL の総当たりの網羅の単位が持つ）",
                            Bind("ColumnType", "money")
                        ),
                        Level("bit", "bit（NULL 許容の bool）", Bind("ColumnType", "bit")),
                        Level(
                            "string",
                            "文字列（Unicode と非 Unicode）",
                            Predicate("varchar-equals-ascii")
                        ),
                        Level("binary", "バイナリ", Predicate("binary-equals-value")),
                        Level(
                            "floating",
                            "浮動小数点の列（float＝double。real は簡易 DSL の総当たりの浮動小数点の単位が持つ）",
                            Bind("ColumnType", "float")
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
                            Predicate("varchar-equals-non-ascii"),
                            Predicate("whitespace-collation-name"),
                            Predicate("whitespace-collation-code"),
                            Predicate("whitespace-collation-ansi")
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
                                DslUnitSlice,
                                "単精度の列（real）と比べる単精度で正確でない double は、値の束縛の生成の表と述語の表の図に無い（マルチターゲットの図は real を持てない＝CodeGen_Error_TypeMismatch。簡易 DSL の総当たりの因子 ValueFit の beyond-precision だけが持つ）"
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
                    "比べる値の式の形（定数・捕捉した変数・メソッド呼び出し・ラムダを含む式・型変換・値型のコレクション・比較器を持つ集合・要素の型が object の並び・自前の Contains を持つ利用者の型）で同じ分岐を通るか",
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
                        Level(
                            "comparer-set",
                            "既定でない比較器を持つ集合（HashSet）のインスタンスの Contains",
                            Bind("ValueShape", "comparer-set")
                        ),
                        Level(
                            "boxed",
                            "要素の静的な型が object の並び（配列・List<object>）の Contains",
                            Bind("ValueShape", "boxed")
                        ),
                        Level(
                            "user-contains-receiver",
                            "自前の Contains を持つ利用者の型",
                            Predicate("contains-receiver-user-collection"),
                            Predicate("contains-receiver-user-contains-method"),
                            Predicate("user-extension-contains-static"),
                            Predicate("contains-receiver-array-list-overriding-contains"),
                            Predicate("contains-receiver-sorted-set-overriding-contains"),
                            Predicate("contains-receiver-list-explicit-contains-static"),
                            Predicate("user-decimal-tolerance-contains-int-column")
                        ),
                        Level(
                            "json-collection",
                            "1 本のパラメータで送る値のリスト（EF.Parameter。SQL Server は OPENJSON の JSON）",
                            Bind("ValueShape", "json-collection")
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
                        Level(
                            "value-object",
                            "値オブジェクトの列と、その中の値（.Value）",
                            Bind("ColumnShape", "value-object"),
                            Bind("ColumnShape", "value-object-value")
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
                        Level(
                            "computed-integer",
                            "条件式で作った整数の式（式の中に整数と decimal の比べを持つ）",
                            Predicate("int-conditional-with-decimal-equality-equals-decimal"),
                            Predicate("decimal-list-contains-int-conditional-with-decimal-equality")
                        ),
                        NotCreatedLevel(
                            "no-sql-column-type",
                            "[SqlColumnType] の無い列（手書きの [Column] のプロパティ）",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "[SqlColumnType] の無い手書きの [Column] の列は述語の表と値の束縛の生成の表の図に無い（4XB2。生成した列には必ず属性があり、手書きの列だけの形。翻訳器の変換の表の行 equals-object-unsealed-receiver-compares だけが持ち、照らす先に使える表の外）"
                            )
                        ),
                    ]
                ),
                new(
                    "comparison",
                    "比べ方",
                    "等値・順序・IN・否定・文字列一致・型つきの Equals のメソッドの形（x.Col.Equals(v)）・Equals(object)（x.Col.Equals((object)v)）のどれで答えが変わるか",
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
                            "型つきの Equals のメソッドの形（x.Col.Equals(v)。値は比べる型へそろえる）",
                            Bind("Comparison", "equals-method")
                        ),
                        Level(
                            "equals-object",
                            "Equals(object)（x.Col.Equals((object)v)。値は実行時の型のまま箱に入れる）",
                            Bind("Comparison", "equals-object"),
                            Predicate("int-key-equals-object-long"),
                            Predicate("nullable-int-equals-object-int")
                        ),
                    ]
                ),
                new(
                    "query-path",
                    "クエリの経路",
                    "LinqQuery・Include のある取得（SQL Server の QuickER 版は FOR JSON の経路）・ExecuteDelete・ExecuteUpdate・SaveChanges のどの経路で同じ値が束縛され、同じ並び・選択リストになるか",
                    [
                        Level("query", "LinqQuery", Bind("QueryPath", "query")),
                        Level(
                            "query-include",
                            "Include のある取得（SQL Server の QuickER 版は FOR JSON の経路で選択リストを組む）",
                            Predicate("ordering-ratio-include")
                        ),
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
                                DslUnitSlice,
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
                // 後から足した 4 軸（書き手・否定と短絡・構成の既定・ドライバ）。既存の項目の答えは未点検（UncheckedIn）で、
                // 写し scope-baseline.json の種類 unchecked にだけ置く
                new(
                    "writer",
                    "書き手",
                    "比べる式の演算子・比べ方を誰が書いたか（生成の値オブジェクト・利用者の partial・基底の演算子・Equals の上書き・変換の演算子・比較子・StringComparison の引数）で、同じ分岐を通るか",
                    [
                        Level(
                            "generated",
                            "生成の値オブジェクトの演算子",
                            Predicate("vo-ratio-negated-greater")
                        ),
                        Level(
                            "user-partial",
                            "利用者が partial に手で書いた演算子",
                            Predicate("vo-name-user-less-operator"),
                            Predicate("vo-is-active-user-not-operator"),
                            Predicate("vo-xy-user-equality-value"),
                            Predicate("vo-xy-user-equality-null-variable"),
                            Predicate("vo-xy-user-equals-string")
                        ),
                        Level(
                            "base-operator",
                            "基底の型が持つ演算子",
                            Predicate("vo-ratio-user-ordered-raw-less"),
                            Predicate("vo-ratio-user-ordered-raw-greater-negated")
                        ),
                        Level(
                            "equals-override",
                            "Equals を上書きした型",
                            Predicate("vo-group-user-equals-operator"),
                            Predicate("vo-group-user-equals-method"),
                            Predicate("vo-group-user-equals-list-contains"),
                            Predicate("vo-ansi-base-only-equals-method")
                        ),
                        Level(
                            "conversion-operator",
                            "利用者が定義した変換の演算子",
                            Predicate("vo-name-user-bool"),
                            Predicate("vo-name-user-bool-double-not"),
                            Predicate("contains-receiver-user-conversion-to-list"),
                            Predicate("user-conversion-date-part-fiscal-year")
                        ),
                        Level(
                            "comparer",
                            "比較子を渡す Contains",
                            Predicate("comparer-set-not-contains"),
                            Bind("ValueShape", "comparer-set"),
                            Predicate("comparer-contravariant-object-comparer-contains"),
                            Predicate("comparer-sorted-object-set-contains"),
                            Predicate("comparer-default-int-comparer-contains"),
                            Predicate("comparer-user-comparable-default-contains")
                        ),
                        Level(
                            "string-comparison-argument",
                            "引数の StringComparison を読む書き手",
                            Predicate("equals-method-string-columns-ignore-case"),
                            Predicate("string-equals-ordinal-upper-case"),
                            Predicate("string-equals-ordinal-ignore-case-upper-case"),
                            Predicate("static-string-equals-ordinal-ignore-case-upper-case"),
                            Predicate("equals-ignore-case-negated-value"),
                            Predicate("equals-ignore-case-negated-null-variable"),
                            Predicate("equals-ignore-case-negated-group-column")
                        ),
                    ]
                )
                {
                    UncheckedIn = FixTranslatorSlice,
                },
                new(
                    "negation",
                    "否定と短絡",
                    "直した分岐が、肯定・否定（NOT NULL の列と NULL 許容の列）・null の変数との短絡（v == null || … の左と右）のどれで同じ答えになるか",
                    [
                        Level("affirmative", "肯定", Predicate("value-equals")),
                        Level(
                            "negated",
                            "否定（NOT NULL の列）",
                            Predicate("relational-negated-greater-not-null-column")
                        ),
                        Level(
                            "negated-nullable",
                            "否定（NULL 許容の列）",
                            Predicate("decimal-negated-greater-guarded"),
                            Predicate("vo-ratio-negated-greater"),
                            Predicate("nullable-decimal-negated-greater-value"),
                            Predicate("nullable-int-negated-greater"),
                            Predicate("nullable-double-negated-greater"),
                            Predicate("nullable-datetime-negated-less"),
                            Predicate("nullable-columns-negated-greater"),
                            Predicate("nullable-decimal-negated-greater-value-on-left"),
                            Predicate("nullable-decimal-columns-negated-greater")
                        ),
                        Level(
                            "short-circuit-left",
                            "null の変数との短絡の左（v == null || x.A == v）",
                            Predicate("string-match-guard-contains-or-null-left-null"),
                            Predicate("string-match-guard-starts-with-or-null-left-null"),
                            Predicate("string-match-guard-ends-with-or-null-left-null"),
                            Predicate("string-match-guard-contains-or-null-left-value"),
                            Predicate("string-match-guard-contains-is-null-or-empty-null"),
                            Predicate("string-match-guard-contains-left-associative-or-null"),
                            Predicate("string-match-guard-contains-left-associative-or-value")
                        ),
                        Level(
                            "short-circuit-right",
                            "null の変数との短絡の右（x.A == v || v == null）",
                            Predicate("string-match-guard-contains-or-null-right-value")
                        ),
                    ]
                )
                {
                    UncheckedIn = FixTranslatorSlice,
                },
                new(
                    "config-default",
                    "構成の既定",
                    "直した分岐が、EF Core とドライバの構成の既定（EF Core の版の既定・パラメータのコレクションの展開と JSON・プールした文脈の作り方・データソース）のどれで同じ答えになるか",
                    [
                        NotCreatedLevel(
                            "ef-core-version-default",
                            "EF Core の版の既定",
                            ConfigPending("版ごとに既定の変わる EF Core の設定で同じクエリ")
                        ),
                        NotCreatedLevel(
                            "collection-expand",
                            "パラメータのコレクションを定数へ展開する構成",
                            ConfigPending("パラメータのコレクションを定数へ展開する構成の IN")
                        ),
                        NotCreatedLevel(
                            "collection-json",
                            "パラメータのコレクションを JSON で送る構成",
                            ConfigPending(
                                "パラメータのコレクションを JSON の 1 つのパラメータで送る構成の IN"
                            )
                        ),
                        NotCreatedLevel(
                            "pooled-factory",
                            "プールした文脈の作り方",
                            ConfigPending("プールした文脈のファクトリで作った文脈のクエリ")
                        ),
                        NotCreatedLevel(
                            "data-source",
                            "データソースから作る接続",
                            ConfigPending("ドライバのデータソースから作った接続の同じクエリ")
                        ),
                    ]
                )
                {
                    UncheckedIn = EfCorePendingReleaseSlice,
                },
                new(
                    "driver",
                    "ドライバ",
                    "直した分岐が読むドライバの性質（パラメータの型の推定・接続のイベントとプロパティ）が、SqlClient・Npgsql・Pomelo・ODP.NET・Microsoft.Data.Sqlite のどれで同じか",
                    [
                        // SqlClient の性質：time のパラメータが 0〜24 時間の外の TimeSpan を送れない・文字列のパラメータの型の推定（nvarchar）
                        Level(
                            "sqlclient",
                            "Microsoft.Data.SqlClient",
                            Predicate("time-out-of-day-equals"),
                            Predicate("varchar-equals-non-ascii")
                        ),
                        Level(
                            "npgsql",
                            "Npgsql",
                            LevelTarget.Row(
                                HeldBackRows,
                                "npgsql-connection-string-pooled-added-once"
                            )
                        ),
                        NotCreatedLevel(
                            "pomelo",
                            "Pomelo（MySqlConnector）",
                            DriverPending(EfCorePendingReleaseSlice, "Pomelo（MySqlConnector）")
                        ),
                        NotCreatedLevel(
                            "odp-net",
                            "ODP.NET",
                            DriverPending(EfCorePendingReleaseSlice, "ODP.NET")
                        ),
                        // Microsoft.Data.Sqlite の性質：decimal を TEXT で束縛する（整数の列と比べる decimal の値を long で束縛し直す腕）
                        Level(
                            "microsoft-data-sqlite",
                            "Microsoft.Data.Sqlite",
                            Predicate("ulong-beyond-long-decimal-less"),
                            Predicate("int-key-sign-cast-equals-decimal-sign-boundary")
                        ),
                    ]
                )
                {
                    UncheckedIn = FixTranslatorSlice,
                },
                new(
                    "backend",
                    "実装先",
                    "QuickER 版・EF Core 版の 5 方言・インメモリ・リモートのどれが同じ分岐を持つか",
                    [],
                    LevelsFromTargets: true
                ),
            ],
            RuntimeTargets
        )
        {
            Universe = ValueBindingUniverse,
        },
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
                            Expect("realdb-fk-referential-action-change-selected-rebuilds"),
                            Expect(
                                "plan-arrange-fk-action-only-rebuild-before-parent-retarget-names-retarget"
                            )
                        ),
                        Level(
                            "fk-alter-parent",
                            "外部キーの作り直し（親の表の違い）",
                            Fuzz("fk-parent-retarget"),
                            Shape("CollateralFk", "RetargetParent")
                        ),
                        Level(
                            "unique-alter-renamed",
                            "名前の変わる・名前の無い形への一意制約の作り直し",
                            Expect(
                                "plan-move-first-key-drop-group-renamed-rebuild-two-readded-keeps-one-rebuild-mysql"
                            ),
                            Expect(
                                "plan-move-first-key-drop-group-renamed-rebuild-drop-last-mysql"
                            ),
                            Expect(
                                "plan-move-first-key-drop-group-two-renamed-rebuilds-keeps-one-rebuild-mysql"
                            ),
                            Expect(
                                "plan-row-dependent-change-renamed-unique-rebuild-before-later-refusable-is-not-named"
                            )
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
                            LevelTarget.Row(CoverageRows, "coverage-sqlserver-fk-actions-Default"),
                            Expect(
                                "plan-arrange-fk-action-only-rebuild-before-parent-retarget-names-retarget"
                            )
                        ),
                    ]
                ),
                new(
                    "key-kind",
                    "キーの種類",
                    "参照先・変えるキーが主キーか一意制約か・主キーの宣言の形（複合・rowid の別名・DESC・WITHOUT ROWID）・キーが計算列を含むかで判定が変わるか",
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
                        Level(
                            "desc-key",
                            "DESC の主キー・一意制約",
                            Expect(
                                "realdb-sqlite-rowid-alias-desc-column-key-with-null-rebuild-fails"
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
                        Level(
                            "unnamed-unique-twin",
                            "名前の無い一意制約の双子（列の並び違いを含む）",
                            Expect("plan-uq-unnamed-twin-drop-of-a-b-keeps-b-a")
                        ),
                        Level(
                            "computed-key",
                            "計算列を含むキー",
                            Fuzz("pk-onto-computed"),
                            Expect("plan-pk-change-onto-computed-column-nullable-virtual"),
                            Expect("plan-pk-change-onto-computed-column-nullable-stored"),
                            Expect("plan-pk-change-onto-computed-column-not-null-stored"),
                            Expect("plan-pk-change-onto-computed-column-not-null-virtual")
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
                            Fuzz("type-decimal-scale-change"),
                            Shape("TypeChange", "DivergentEndsDecimalPrecision")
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
                        Level(
                            "drop-column-read-by-generated",
                            "生成列が読む列の削除",
                            Expect(
                                "plan-row-dependent-change-drop-computed-source-names-collateral-fk"
                            ),
                            Fuzz("computed-source-drop"),
                            LevelTarget.Row(
                                CoverageRows,
                                "coverage-sqlserver-computed-source-drop-collateral-fk-All"
                            ),
                            LevelTarget.Row(
                                CoverageRows,
                                "coverage-postgresql-computed-source-drop-collateral-fk-All"
                            ),
                            LevelTarget.Row(
                                CoverageRows,
                                "coverage-mysql-computed-source-drop-collateral-fk-All"
                            ),
                            LevelTarget.Row(
                                CoverageRows,
                                "coverage-oracle-computed-source-drop-collateral-fk-All"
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
                        Level(
                            "other-schema-named-constraint",
                            "別のスキーマの表の名前つきの制約",
                            Expect(
                                "realdb-name-collision-uq-add-named-like-unique-in-other-schema-sqlserver"
                            ),
                            Fuzz("other-schema-named-constraint")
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
                // 後から足した軸。項目の答えは DirectionPositionAnswers が 1 つの表に持つ
                new(
                    "direction-position",
                    "向きと位置",
                    "直した分岐が、外部キーの親の側・子の側の変更と、キーの先頭の列・途中の列の変更のどれで同じ答えになるか",
                    [
                        Level(
                            "parent-side",
                            "外部キーの親の側の列の変更",
                            Shape("TypeChange", "ParentOnly")
                        ),
                        Level(
                            "child-side",
                            "外部キーの子の側の列の変更",
                            Shape("TypeChange", "ChildOnly")
                        ),
                        Level(
                            "key-head",
                            "キーの先頭の列",
                            Expect("realdb-mysql-pk-reorder-with-fk-on-leading-column")
                        ),
                        Level(
                            "key-middle",
                            "キーの途中の列",
                            Expect(
                                "plan-move-first-child-side-unique-fk-column-in-middle-unreaddable-mysql"
                            )
                        ),
                    ]
                ),
            ],
            Dialects
        )
        {
            Universe = SyncPlanUniverse,
        },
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
                new(
                    "local-schema",
                    "端末の DB のエンジンの外の物",
                    "端末の DB に、エンジンの外の物（同期しない表・その実行で除外した表の行がエンジンの親を参照する・適用と関わらない表の外部キーの検査が断られる・適用と関わる表の外部キーの検査が断られる）があるときに同じ答えになるか",
                    [
                        Level(
                            "unsynced-referrer",
                            "同期しない表・除外した表の行がエンジンの親を参照する",
                            EngineFixed(
                                "unique-reference-local-table-single-holds-parent-until-reference-released"
                            )
                        ),
                        Level(
                            "unrelated-broken-fk",
                            "適用と関わらない表の外部キーの検査が断られる（親の列が一意でない）",
                            EngineFixed("fk-mismatch-unrelated-table-sync-single-applies")
                        ),
                        Level(
                            "related-broken-fk",
                            "適用と関わる表（エンジンの表か、それを参照する表）の外部キーの検査が断られる",
                            EngineFixed("fk-mismatch-engine-table-sync-single-refuses-naming-table")
                        ),
                    ]
                ),
                // 後から足した軸。項目の答えは RowOriginAnswers が 1 つの表に持つ
                new(
                    "row-origin",
                    "行の出どころ",
                    "直した分岐が、端末の行がどこから来たか（同期が降ろした行・捨てた変更をキーで読み直した行・未送信の行）のどれで同じ答えになるか",
                    [
                        Level(
                            "downloaded",
                            "同期が降ろした行",
                            EngineFixed(
                                "stale-entity-saved-after-download-collect-reports-modified-on-server"
                            )
                        ),
                        Level(
                            "discarded-read-by-key",
                            "捨てた変更をキーで読み直した行",
                            EngineFixed("pending-discard-row-unchanged-on-server-is-read-back-sync")
                        ),
                        Level(
                            "unsent",
                            "未送信の行",
                            EngineFixed("pending-list-names-unsent-rows")
                        ),
                    ]
                ),
            ],
            SyncTransports
        )
        {
            Universe = SyncEngineUniverse,
        },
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
                        Level(
                            "reorder-columns",
                            "列の並べ替え",
                            Expect(
                                "realdb-grid-positional-listed-star-view-reorder-columns-is-named"
                            )
                        ),
                        Level(
                            "rename-middle-column",
                            "真ん中の列の名前の変更（削除と追加）",
                            Expect(
                                "realdb-grid-positional-listed-star-view-rename-middle-column-is-named"
                            )
                        ),
                        Level(
                            "rename-last-column",
                            "末尾の列の名前の変更（削除と追加）",
                            Expect(
                                "realdb-grid-positional-listed-star-view-rename-last-column-is-not-named"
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
                new(
                    "import-discard",
                    "取込が捨てる表の中の物",
                    "取込が表の中の物をどの形で捨てたとき（捨てない・前後の空白だけ違う列名の後着の列・ドットを含む表への外部キー・無い表への外部キー・無い列への外部キー・捨てた双子の表への外部キー・捨てた双子の列への外部キー）に同じ答えになるか",
                    [
                        Level("none", "捨てない", Expect("realdb-rebuild-alter-fk-replaces-fk")),
                        Level(
                            "collided-column",
                            "前後の空白だけ違う列名の後着の列",
                            Expect(
                                "realdb-rebuild-skipped-when-import-discarded-collided-column-type-change"
                            )
                        ),
                        Level(
                            "fk-to-dotted-table",
                            "ドットを含む表への外部キー",
                            Expect(
                                "realdb-rebuild-skipped-when-import-discarded-fk-to-dotted-table-type-change"
                            )
                        ),
                        Level(
                            "fk-to-missing-table",
                            "無い表への外部キー",
                            Expect(
                                "realdb-rebuild-skipped-when-import-discarded-fk-to-missing-table-type-change"
                            )
                        ),
                        Level(
                            "fk-to-missing-column",
                            "親の表にある無い列への外部キー",
                            Expect(
                                "realdb-rebuild-skipped-when-import-discarded-fk-to-missing-column-type-change"
                            )
                        ),
                        Level(
                            "fk-to-case-twin-table",
                            "大文字小文字（ASCII の外）だけ違う双子の、捨てた表への外部キー",
                            Expect(
                                "realdb-rebuild-skipped-when-import-discarded-fk-to-case-twin-table-type-change"
                            )
                        ),
                        Level(
                            "fk-to-case-twin-column",
                            "大文字小文字（ASCII の外）だけ違う双子の、捨てた列への外部キー",
                            Expect(
                                "realdb-rebuild-skipped-when-import-discarded-fk-to-case-twin-column-type-change"
                            )
                        ),
                        Level(
                            "fk-to-case-twin-column-composite",
                            "複合の外部キーの 2 列目だけが、大文字小文字（ASCII の外）だけ違う双子の捨てた列を参照する（1 列目は解ける）",
                            Expect(
                                "realdb-rebuild-skipped-when-import-discarded-fk-to-case-twin-column-composite-type-change"
                            )
                        ),
                    ]
                ),
                new(
                    "table-option",
                    "表のオプション",
                    "直した分岐が、表のオプション（無い・STRICT・WITHOUT ROWID）のどれの表を相手にするときに同じ答えになるか（文ごとの扱いは軸 table-option-statement、STRICT の表へ足す列の型は行 realdb-grid-table-option-*-add-*-column-* の型の水準が照らす）",
                    [
                        Level(
                            "none",
                            "無い",
                            Expect(
                                "realdb-grid-table-option-none-positional-view-add-column-is-named"
                            )
                        ),
                        Level(
                            "strict",
                            "STRICT",
                            Expect(
                                "realdb-grid-table-option-strict-positional-view-add-column-is-named"
                            )
                        ),
                        Level(
                            "without-rowid",
                            "WITHOUT ROWID",
                            Expect(
                                "realdb-grid-table-option-without-rowid-positional-view-add-column-is-named"
                            )
                        ),
                    ]
                ),
                new(
                    "reference-form",
                    "読み方",
                    "依存の物が表の列を名前で読み書きするか、位置で読む（列の並びを書いた SELECT *・INSERT … SELECT *）か、位置で書く（列の並びの無い INSERT）かで同じ答えになるか",
                    [
                        Level(
                            "by-name",
                            "名前で読み書きする",
                            Expect(
                                "realdb-grid-positional-by-name-star-view-reorder-columns-is-not-named"
                            ),
                            Expect(
                                "realdb-grid-positional-insert-with-column-list-reorder-columns-is-not-named"
                            )
                        ),
                        Level(
                            "positional-read",
                            "位置で読む",
                            Expect(
                                "realdb-grid-positional-listed-star-view-reorder-columns-is-named"
                            ),
                            Expect(
                                "realdb-grid-positional-insert-select-star-reorder-columns-is-named"
                            )
                        ),
                        Level(
                            "positional-write",
                            "位置で書く",
                            Expect(
                                "realdb-grid-positional-insert-without-column-list-reorder-columns-is-named"
                            )
                        ),
                    ]
                ),
                new(
                    "existing-problem",
                    "DB に前から在る問題",
                    "同期の前から DB に在る問題（無い・外部キーの違反の行・親の列が一意でない外部キー・親のキーが DB の外の照合順序を使う外部キー・読めないビュー・発火できないトリガー）のどれがあるときに同じ答えになるか",
                    [
                        Level("none", "無い", Expect("realdb-rebuild-alter-fk-replaces-fk")),
                        Level(
                            "fk-violation",
                            "外部キーの違反の行",
                            Expect("realdb-existing-fk-violations-unrelated-add-column-succeeds")
                        ),
                        Level(
                            "fk-parent-not-unique",
                            "親の列が一意でない外部キー（その子の表の外部キーの検査が断られる）",
                            Expect(
                                "realdb-existing-fk-parent-not-unique-unrelated-add-column-succeeds"
                            )
                        ),
                        Level(
                            "fk-check-needs-external-collation",
                            "親のキーが DB の外の照合順序を使う外部キー（その子の表の外部キーの検査が断られる）",
                            Expect(
                                "realdb-existing-fk-parent-external-collation-pk-unrelated-add-column-succeeds"
                            )
                        ),
                        Level(
                            "broken-view",
                            "読めないビュー",
                            Expect("realdb-view-already-broken-is-not-named")
                        ),
                        Level(
                            "broken-trigger",
                            "発火できないトリガー",
                            Expect("realdb-trigger-already-broken-is-not-named")
                        ),
                    ]
                ),
                // 後から足した軸。既存の項目の答えは未点検（UncheckedIn）で、写し scope-baseline.json の種類 unchecked にだけ置く
                new(
                    "table-option-statement",
                    "文ごとの表のオプション",
                    "直した分岐が、表のオプション（STRICT・WITHOUT ROWID）の表を相手にする文（作り直し・列の追加・依存の物の判定）のどれで同じ答えになるか",
                    [
                        Level(
                            "strict-rebuild",
                            "STRICT の表の作り直し",
                            Expect(
                                "realdb-grid-table-option-strict-rebuild-with-add-datetime-column-is-not-named"
                            )
                        ),
                        Level(
                            "strict-add-column",
                            "STRICT の表の列の追加",
                            Expect(
                                "realdb-grid-table-option-strict-positional-view-add-column-is-named"
                            ),
                            Expect(
                                "realdb-grid-table-option-strict-positional-trigger-add-column-is-named"
                            )
                        ),
                        Level(
                            "strict-dependents",
                            "STRICT の表の上の依存の物の判定",
                            Expect(
                                "realdb-grid-table-option-strict-positional-view-drop-read-column-is-named"
                            ),
                            Expect(
                                "realdb-grid-table-option-strict-read-view-add-column-is-not-named"
                            )
                        ),
                        Level(
                            "without-rowid-rebuild",
                            "WITHOUT ROWID の表の作り直し",
                            Expect(
                                "realdb-grid-table-option-without-rowid-rebuild-with-add-datetime-column-is-not-named"
                            )
                        ),
                        Level(
                            "without-rowid-add-column",
                            "WITHOUT ROWID の表の列の追加",
                            Expect(
                                "realdb-grid-table-option-without-rowid-positional-view-add-column-is-named"
                            ),
                            Expect(
                                "realdb-grid-table-option-without-rowid-positional-trigger-add-column-is-named"
                            )
                        ),
                        Level(
                            "without-rowid-dependents",
                            "WITHOUT ROWID の表の上の依存の物の判定",
                            Expect(
                                "realdb-grid-table-option-without-rowid-positional-view-drop-read-column-is-named"
                            ),
                            Expect(
                                "realdb-grid-table-option-without-rowid-read-view-add-column-is-not-named"
                            )
                        ),
                    ]
                )
                {
                    UncheckedIn = FixSqliteEditModelOpenApiSlice,
                },
            ],
            ["sqlite"]
        )
        {
            Universe = SqliteJudgmentUniverse,
        },
        // 後から足した 4 領域は骨組み（範囲の名前・範囲の全体・軸と水準）から始める。照らす先の無い水準は、その水準を作る区切りの Pending にする
        // （OpenAPI は照らす行が台帳の照らす表に無いので、生成の構成の行を照らす先にする区切り）
        new(
            EfCore,
            "EF Core（グラフ保存・文脈と接続の貸し出し）",
            [
                new(
                    "graph-save",
                    "グラフ保存の手",
                    "直した分岐の隣の保存の手（挿入・更新・削除・ナビゲーションの付け替え・代替キーの変更・フックが決めるキー）は何か",
                    [
                        EfCorePending(
                            "insert",
                            "新しい行の挿入",
                            "グラフ保存の新しい行は、生成器の手 InsertOp・NewRootOp（Added）と決まった形のシナリオが流す"
                        ),
                        EfCorePending(
                            "update",
                            "行の更新",
                            "グラフ保存の変わった行は、生成器の保存の手（グラフの形 TakesReleasedName を含む）と、シナリオ graph-updated-rows-take-unique-values-released-in-chain-against-keys・SQL Server の own-write-* のケースが流す"
                        ),
                        EfCorePending(
                            "delete",
                            "行の削除（カスケード）",
                            "グラフ保存の削除とカスケードは、生成器の手 DeleteOp と、シナリオ alternate-key-stale-force-overwrite-graph-delete・alternate-key-code-stale-force-overwrite-graph-delete が流す"
                        ),
                        EfCorePending(
                            "navigation-fixup",
                            "外部キーとナビゲーションの付け替え（fix-up の形）",
                            "EF Core の fix-up が外部キーとナビゲーションを書き換えうる形は、生成器のグラフの形 ContactOtherParent・ContactSameParentTwice・ReferrerHeld と、employees の self-reference-* のシナリオが流す"
                        ),
                        EfCorePending(
                            "alternate-key-change",
                            "変わった代替キー",
                            "EF Core 版 Repository が自分で書く代替キーは、alternate-key-* のシナリオと SQL Server の own-write-alternate-key-* のケース（読んだ後に子の行が消えた own-write-*-child-gone-* を含む）が流す"
                        ),
                        EfCorePending(
                            "hook-assigned-key",
                            "Before のフックが決めるキー",
                            "フックの後に登録する新しい行のキーは、表 BackendParityHookAssignedKeys の行（n2-hook-assigned-keys-reach-new-children ほか）が流す"
                        ),
                    ]
                ),
                new(
                    "context-lease",
                    "文脈と接続の貸し出し",
                    "直した分岐が文脈・接続をどう借りるか（プールするファクトリ・利用者の接続・実行戦略のやり直し・利用者のトランザクション）",
                    [
                        Level(
                            "pooled-context-factory",
                            "プールする DbContext のファクトリ",
                            LevelTarget.Row(HeldBackRows, "connection-string-pooled")
                        ),
                        Level(
                            "user-connection",
                            "利用者が渡した接続",
                            LevelTarget.Row(HeldBackRows, "passed-not-owned-pooled")
                        ),
                        EfCorePending(
                            "execution-strategy-retry",
                            "実行戦略のやり直し",
                            "やり直しの試行ごとのトランザクションの張り直しは、BackendParity の EF Core の SQLite の実装先が差し込む実行戦略（BackendParityBackend の RetryingStrategy）の下の保存の手が流す"
                        ),
                        NotCreatedLevel(
                            "user-transaction",
                            "利用者のトランザクションの中",
                            LevelReason.Pending(
                                EfCorePendingReleaseSlice,
                                "利用者が始めたトランザクションへ参加する EF Core 版の保存を流す行は、BackendParity・SQL Server の own-write のケース・接続の持ち主の表のどれにも無い（どれも Repository が自分でトランザクションを張る）"
                            )
                        ),
                    ]
                ),
                new(
                    "relationship-shape",
                    "関係の形",
                    "直した分岐の隣の関係の形（1:N・1:1・自己参照・同じ組の外部キー 2 本）は何か",
                    [
                        EfCorePending(
                            "one-to-many",
                            "1:N",
                            "1:N の関係のグラフ保存は、customers・orders・order_lines の生成器の手とシナリオが流す"
                        ),
                        EfCorePending(
                            "one-to-one",
                            "1:1",
                            "BackendParity の図の 1:1 は employees の自己参照の successor だけで、別の表どうしの 1:1 のグラフ保存を流す行は無い"
                        ),
                        EfCorePending(
                            "self-reference",
                            "自己参照",
                            "自己参照の関係のグラフ保存は、customers の referrer の手（グラフの形 ReferrerHeld）と employees の self-reference-* のシナリオが流す"
                        ),
                        EfCorePending(
                            "two-fks-same-pair",
                            "同じ組の外部キー 2 本",
                            "同じ親と子を結ぶ 2 本の外部キーのグラフ保存は、contacts から customers への 3 本の外部キー（ParityContactRelation の Owner・Watcher・Backup）の手と employees の manager・mentor のシナリオが流す"
                        ),
                    ]
                ),
                new(
                    "backend",
                    "実装先",
                    "EF Core 版の 5 方言のどれが同じ分岐を持つか",
                    [],
                    LevelsFromTargets: true
                ),
            ],
            EfCoreTargets
        )
        {
            Universe = EfCoreUniverse,
        },
        new(
            OpenApi,
            "生成サーバーの OpenAPI の説明書",
            [
                new(
                    "scalar-type",
                    "スカラーの型",
                    "直した分岐の隣のスカラーの型（日時・時差つきの日時・decimal・Guid・列挙・バイナリ・値オブジェクト）は何か",
                    [
                        OpenApiPending("datetime", "DateTime", "DateTime のスカラーの format"),
                        OpenApiPending(
                            "datetimeoffset",
                            "DateTimeOffset",
                            "DateTimeOffset のスカラーの format"
                        ),
                        OpenApiPending("decimal", "decimal", "decimal のスカラーの型と format"),
                        OpenApiPending("guid", "Guid", "Guid のスカラーの format"),
                        OpenApiPending("enum", "列挙", "列挙の名前の一覧"),
                        OpenApiPending("binary", "バイナリ", "バイナリの列の型と format"),
                        OpenApiPending(
                            "value-object",
                            "値オブジェクト",
                            "値オブジェクトの中身のスカラー"
                        ),
                    ]
                ),
                new(
                    "operation-kind",
                    "操作の種類",
                    "直した分岐の隣の操作（主キーの操作・名前付きクエリ・保存・バイナリ転送）は何か",
                    [
                        OpenApiPending("crud", "主キーの操作", "主キーで読む・消す操作の説明"),
                        OpenApiPending(
                            "named-query",
                            "名前付きクエリ",
                            "名前付きクエリの引数と応答の説明"
                        ),
                        OpenApiPending("save", "保存", "保存の要求と応答の説明"),
                        OpenApiPending(
                            "binary-transfer",
                            "バイナリ転送",
                            "バイナリ転送のエンドポイントの説明"
                        ),
                    ]
                ),
            ],
            [OpenApiTarget]
        )
        {
            Universe = OpenApiUniverse,
        },
        new(
            EditModel,
            "生成の EditModel（行の編集・受け入れ・組み立て）",
            [
                new(
                    "operation-sequence",
                    "操作の並び",
                    "直した分岐の前後の操作（読み込み・編集・取り消し・保存の受け入れ・取り外し・組み立て直し）は何か",
                    [
                        Level(
                            "load",
                            "読み込み",
                            LevelTarget.Row(EditModelScenarioRows, "load-abandons")
                        ),
                        Level(
                            "edit",
                            "行の編集",
                            LevelTarget.Generated(EditModelOpsTable, "Move1", "ED")
                        ),
                        Level(
                            "cancel-edit",
                            "取り消し",
                            LevelTarget.Generated(EditModelOpsTable, "Stage2", "A-CE")
                        ),
                        Level(
                            "accept-saved",
                            "保存の受け入れ",
                            LevelTarget.Generated(EditModelOpsTable, "Accept", "AcceptSaved")
                        ),
                        Level(
                            "remove",
                            "取り外し",
                            LevelTarget.Generated(EditModelOpsTable, "Move1", "RM")
                        ),
                        Level(
                            "rebuild",
                            "組み立て直し",
                            LevelTarget.Generated(EditModelOpsTable, "Stage2", "F-none")
                        ),
                    ]
                ),
                new(
                    "crossing",
                    "跨ぐもの",
                    "直した分岐の操作が何を跨ぐか（同じ組み立ての中・組み立てを跨ぐ・戻しを跨ぐ）",
                    [
                        Level(
                            "within-build",
                            "同じ組み立ての中",
                            LevelTarget.Generated(EditModelOpsTable, "Stage2", "none")
                        ),
                        Level(
                            "across-build",
                            "組み立てを跨ぐ",
                            LevelTarget.Generated(EditModelOpsTable, "Stage2", "A-CE"),
                            LevelTarget.Generated(EditModelOpsTable, "Stage2", "A-RS")
                        ),
                        Level(
                            "across-restore",
                            "戻しを跨ぐ",
                            LevelTarget.Generated(EditModelOpsTable, "Stage4", "Target,MA"),
                            LevelTarget.Generated(EditModelOpsTable, "Stage4", "Target,RC")
                        ),
                    ]
                ),
            ],
            [EditModelTarget]
        )
        {
            Universe = EditModelUniverse,
        },
        new(
            Navigation,
            "生成のナビゲーションの形",
            [
                new(
                    "relationship-shape",
                    "関係の形",
                    "直した分岐の隣の関係の形（1:N・1:1・自己参照・同じ組の外部キー 2 本）は何か",
                    [
                        NavigationPending(
                            "one-to-many",
                            "1:N",
                            "1:N の関係の図は、customers・orders・order_lines の生成器の手とシナリオが流す"
                        ),
                        NavigationPending(
                            "one-to-one",
                            "1:1",
                            "別の表どうしの 1:1 の関係の図はできた（customers の customer_profiles。生成器の 1 対 1 の子の列とシナリオ one-to-one-* が Include・グラフ保存・カスケードの削除を流し、自己参照の 1:1 は employees の successor が流す）。残るのは BackendParity の表を台帳の結べる表に足すことだけ"
                        ),
                        NavigationPending(
                            "self-reference",
                            "自己参照",
                            "自己参照の関係の図は、customers の referrer と employees の manager・mentor のシナリオ（self-reference-include ほか）が流す"
                        ),
                        NavigationPending(
                            "self-reference-one-to-one",
                            "自己参照の 1:1",
                            "自己参照の 1:1 の関係の図は、employees の successor のシナリオ self-reference-include-children-and-one-to-one・self-reference-one-to-one-graph-save が流す"
                        ),
                        NavigationPending(
                            "two-fks-same-pair",
                            "同じ組の外部キー 2 本",
                            "同じ親と子を結ぶ 2 本の外部キーの図は、contacts から customers への 3 本の外部キー（Owner・Watcher・Backup）と employees の manager・mentor のシナリオが流す"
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
        )
        {
            Universe = NavigationUniverse,
        },
        new(
            RawSql,
            "生 SQL の引数と結果・列の値の読み書き（RawSqlMapper・EntitySaveMetadata）",
            [
                new(
                    "entry",
                    "口",
                    "引数を受ける口（エンティティの取得・射影・単一値・実行・Repository の口・保存のフックの中）のどれで同じ結び方になるか",
                    [
                        Level("entity", "エンティティの取得", RawRow("arguments-reversed-entity")),
                        Level("projection", "射影", RawRow("arguments-reversed-projection")),
                        Level("scalar", "単一値", RawRow("arguments-reversed-scalar")),
                        Level("execute", "実行", RawRow("arguments-reversed-execute")),
                        Level(
                            "repository",
                            "Repository の口",
                            RawRow("arguments-reversed-repository")
                        ),
                        Level(
                            "save-hook",
                            "保存のフックの中の実行",
                            RawRow("arguments-reversed-save-hook")
                        ),
                    ]
                ),
                new(
                    "argument-use",
                    "引数の使われ方",
                    "引数が SQL に現れる形（宣言と逆の順・同じ名前を 2 回・現れない・一覧・空の一覧・展開した名前のぶつかり）のどれで同じ答えになるか",
                    [
                        Level("reversed", "宣言と逆の順", RawRow("arguments-reversed-entity")),
                        Level("repeated", "同じ名前を 2 回", RawRow("arguments-same-name-twice")),
                        Level(
                            "unused",
                            "SQL に現れない",
                            RawRow("arguments-not-in-sql-are-ignored")
                        ),
                        Level("list", "一覧", RawRow("list-expands-in-parentheses")),
                        Level("empty-list", "空の一覧", RawRow("list-empty-matches-nothing")),
                        Level(
                            "name-collision",
                            "展開した名前のぶつかり",
                            RawRow("list-names-do-not-collide")
                        ),
                    ]
                ),
                new(
                    "argument-value",
                    "引数の値",
                    "引数の値（値あり・型ごとの null・バイト列の null・値オブジェクトの null・一覧の要素の null・ulong の範囲の端）のどれで答えが変わるか",
                    [
                        Level("value", "値あり", RawRow("arguments-in-sql-order")),
                        Level(
                            "null-scalar",
                            "バイト列でない型の null",
                            RawRow("null-string-argument"),
                            RawRow("null-int-argument"),
                            RawRow("null-long-argument"),
                            RawRow("null-decimal-argument"),
                            RawRow("null-double-argument"),
                            RawRow("null-datetime-argument")
                        ),
                        Level("null-binary", "バイト列の null", RawRow("null-binary-argument")),
                        Level(
                            "null-value-object",
                            "バイト列の値オブジェクトの null",
                            RawRow("null-binary-value-object")
                        ),
                        Level(
                            "null-list-element",
                            "バイト列の一覧の null の要素",
                            RawRow("null-binary-list-element")
                        ),
                        Level(
                            "ulong-beyond-long",
                            "long を超える ulong",
                            RawRow("sqlite-ulong-beyond-long-is-refused"),
                            RawCommand("sqlserver-ulong-beyond-long-is-decimal"),
                            RawCommand("mysql-ulong-beyond-long-is-sent-as-is")
                        ),
                        Level(
                            "ulong-within-long",
                            "long に入る ulong",
                            RawRow("sqlite-ulong-within-long-is-bound")
                        ),
                    ]
                ),
                new(
                    "member-shape",
                    "引数と射影の型の形",
                    "引数と射影の型のプロパティの形（1 つだけ・型を変えて隠した・隠した側に書けない・上書きした）のどれで同じプロパティを選ぶか",
                    [
                        Level("plain", "同じ名前が 1 つだけ", RawRow("arguments-in-sql-order")),
                        Level(
                            "hidden-argument",
                            "引数の型を変えて隠した（new）",
                            RawRow("shape-hidden-argument-uses-derived")
                        ),
                        Level(
                            "overridden-argument",
                            "引数を上書きした（override）",
                            RawRow("shape-overridden-argument")
                        ),
                        Level(
                            "hidden-projection",
                            "射影の型を変えて隠した（new）",
                            RawRow("shape-hidden-projection-fills-derived")
                        ),
                        Level(
                            "read-only-hiding",
                            "隠した派生の側に書けない射影",
                            RawRow("shape-read-only-hiding-projection-fills-base")
                        ),
                    ]
                ),
                new(
                    "result-column",
                    "結果の列の名前",
                    "結果の列の名前（同じ名前が 2 つ・大文字小文字だけ違う列と綴りの同じ列・大文字小文字だけ違う 2 つ）のどれで同じ列を選ぶか",
                    [
                        Level(
                            "same-spelling-twice",
                            "同じ名前が 2 つ",
                            RawRow("shape-duplicate-column-entity-same-spelling"),
                            RawRow("shape-duplicate-column-projection-same-spelling")
                        ),
                        Level(
                            "exact-after-case-variant",
                            "大文字小文字だけ違う列の後に綴りの同じ列",
                            RawRow("shape-duplicate-column-entity-exact-spelling-wins"),
                            RawRow("shape-duplicate-column-projection-exact-spelling-wins")
                        ),
                        Level(
                            "case-variants-only",
                            "大文字小文字だけ違う 2 つ",
                            RawRow("shape-duplicate-column-entity-no-exact-spelling"),
                            RawRow("shape-duplicate-column-projection-no-exact-spelling")
                        ),
                    ]
                ),
                new(
                    "column-value",
                    "列の値",
                    "列へ書いて読み戻す値（ulong・decimal・コードページの文字列の、範囲の中と外）のどれで値が変わるか",
                    [
                        Level(
                            "ulong-within-long",
                            "long に入る ulong",
                            EdgeRowTarget("ulong-zero"),
                            EdgeRowTarget("ulong-long-max")
                        ),
                        Level(
                            "ulong-beyond-long",
                            "long を超える ulong（主キー・列・値オブジェクト・列挙）",
                            EdgeRowTarget("ulong-beyond-long"),
                            EdgeRowTarget("ulong-ulong-max")
                        ),
                        Level(
                            "decimal-within-15-digits",
                            "15 桁までの decimal",
                            EdgeRowTarget("decimal-one-digit"),
                            EdgeRowTarget("decimal-fifteen-digits")
                        ),
                        Level(
                            "decimal-beyond-15-digits",
                            "15 桁を超える decimal",
                            EdgeRowTarget("decimal-sixteen-digits"),
                            EdgeRowTarget("decimal-seventeen-digits"),
                            EdgeRowTarget("decimal-longer-than-round-trip")
                        ),
                        Level(
                            "computed-number",
                            "列でない式の数（集計・引き算）",
                            EdgeRowTarget("projection-and-scalar-round-decimal"),
                            EdgeRowTarget("projection-and-scalar-refuse-negative-as-ulong")
                        ),
                        Level("null", "NULL", EdgeRowTarget("null-columns")),
                        Level(
                            "ascii-text",
                            "コードページの文字列の列の ASCII だけの値",
                            TextParameterTarget("varchar-ascii"),
                            TextParameterTarget("char-ascii"),
                            TextParameterTarget("text-ascii")
                        ),
                        Level(
                            "non-ascii-text",
                            "コードページの文字列の列の ASCII の外の文字",
                            TextParameterTarget("varchar-non-ascii"),
                            TextParameterTarget("char-non-ascii"),
                            TextParameterTarget("text-non-ascii"),
                            CodePageTarget("japanese-insert"),
                            CodePageTarget("utf8-insert")
                        ),
                        Level(
                            "non-ascii-text-over-4000",
                            "nvarchar の上限を超える ASCII の外の文字",
                            TextParameterTarget("varchar-8000-at-4000"),
                            TextParameterTarget("varchar-8000-over-4000")
                        ),
                    ]
                ),
                new(
                    "backend",
                    "実装先",
                    "QuickER 版の 2 つと EF Core 版の 5 方言のどれが同じ分岐を持つか",
                    [],
                    LevelsFromTargets: true
                ),
            ],
            RawSqlTargets
        )
        {
            Universe = RawSqlUniverse,
        },
    ];

    /// <summary>台帳の項目（後から足した軸の答えを当てる前。答えは <see cref="DirectionPositionAnswers"/> が持つ）</summary>
    private static IReadOnlyList<BranchAxisItem> ItemsBeforeLaterAxisAnswers { get; } =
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
                            "unique-alter-renamed",
                            Accept(
                                "名前の変わる一意制約の作り直しの前寄せはキーの削除の組（項目 m5-key-drop-group）で、型の判定の分岐と別"
                            )
                        ),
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
                                "一意制約の外し直しの前寄せはキーの削除の組（項目 m5-key-drop-group）で、型の判定の分岐と別"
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
                        Out("computed-key", Accept(OracleComputedFkEndReason)),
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
                    In("integer-width", "type-kind", "precision-scale"),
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
                                "列の削除は前寄せの型の判定を通らない（キーの削除の組は項目 m5-key-drop-group）"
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
                        "unique-alter-renamed",
                        Accept(
                            "作り直しの追加も選んだ一意制約の追加と同じ証明（PlanFacts.HoldsInLiveRows）を通り、名前の有無は証明を変えない"
                        )
                    ),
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
                In("unique", "no-key", "primary-key", "composite", "computed-key"),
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
                        "unique-alter-renamed",
                        Accept(
                            "名前の変わる一意制約の作り直しは列の型を変えず、前寄せの型の判定（WidensForeignKeyColumnInPlace）を通らない"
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
                            "一意制約の外し直しの前寄せはキーの削除の組（項目 m5-key-drop-group）で、型の判定の分岐と別"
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
                        "computed-key",
                        Accept(
                            "2026-11-30 の実測（mysql:8.4）で、MySQL の外部キーは仮想の生成列を使えず（3733）、STORED の生成列を端に持つ外部キーは普通の列と同じく、長さの頭のバイト数を変えずに伸ばす変更を外部キーを張ったまま受け、頭のバイト数をまたぐ変更を断る（子は 1832・親は 1833）。前寄せの判定（WidensForeignKeyColumnInPlace）が列が計算列かを読まなくても答えが変わらない"
                        )
                    ),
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
                In("integer-width", "string-length", "precision-scale"),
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
                            "列の削除は前寄せの型の判定を通らない（キーの削除の組は項目 m5-key-drop-group）"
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
            )
        ),
        BoundFixed(
            "pe3",
            "SQL Server で、live の SET DEFAULT の外部キーの子の列（NULL 許容・DEFAULT なし）を NOT NULL にすると、暗黙の付け直しが Msg 1762 で断られるのに警告が出ない（区切り EL の直し残し＝規則は選んだ外部キーの追加だけを見る・再現は v5-plan-cde-repro.patch）",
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
                    "真の SQL Server だけが付け直しを Msg 1762 で断り（2026-11-26 の実測。列に DEFAULT 制約があれば受ける）、偽の PostgreSQL・SQLite は作る。判定役 R13 は測った事実 SyncPlanFuzzDialect.RefusesSetDefaultOnNotNullColumnWithoutDefault を読む"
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
                        "unique-alter-renamed",
                        Accept(
                            "一意制約の作り直しは外部キーの参照アクションと子の列の NULL 許容を変えず、SET DEFAULT の警告の腕に入らない"
                        )
                    ),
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
                "Msg 1762 は外部キーを作る時点の宣言の検査で、行の値に依らずに断られる（実測でも行の有無で結果は変わらなかった）",
                SyncPlanWholeScope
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
                        "computed-key",
                        Accept(
                            "SET DEFAULT の警告は子の列の NULL 許容と既定値だけを読み、参照先のキーの列が計算列かを読まない（参照先のキーの列は付け直しの文の定義を変えない）"
                        )
                    ),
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
                        Accept("綴りだけの変更は NOT NULL 化を伴わず、Msg 1762 の検査に掛からない")
                            .Within(SyncPlanWholeScope)
                    ),
                    Out(
                        "type-kind",
                        Accept(
                                "子の列の型の変更は NOT NULL 化を伴わない限り Msg 1762 の検査に掛からない"
                            )
                            .Within(SyncPlanWholeScope)
                    ),
                    Out(
                        "integer-width",
                        Accept(
                                "子の列の幅の変更は NOT NULL 化を伴わない限り Msg 1762 の検査に掛からない"
                            )
                            .Within(SyncPlanWholeScope)
                    ),
                    Out(
                        "string-length",
                        Accept(
                                "子の列の長さの変更は NOT NULL 化を伴わない限り Msg 1762 の検査に掛からない"
                            )
                            .Within(SyncPlanWholeScope)
                    ),
                    Out(
                        "fixed-variable-swap",
                        Accept(
                                "固定長と可変長の入れ替えは NOT NULL 化を伴わない限り Msg 1762 の検査に掛からない"
                            )
                            .Within(SyncPlanWholeScope)
                    ),
                    Out(
                        "precision-scale",
                        Accept(
                                "精度とスケールの変更は NOT NULL 化を伴わない限り Msg 1762 の検査に掛からない"
                            )
                            .Within(SyncPlanWholeScope)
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
        // ---- 4 回目の効果測定の直し残しのうち、形の行に結んだもの（結び済み・修正済み）。
        // 再現パッチは reviews/review-measure4-repro/v2-plan-cde-repro.patch ----
        BoundFixed(
            "m4-pd1",
            "暗黙コミットの方言の外部キーの追加の並び（ForeignKeyAddOrder.Risk）が、外す文と付ける文を子の表と実効名で組み、列の組の集合と参照アクションだけを比べて親の表を比べない。同じ名前・同じ列名のまま親の表だけを変える作り直しを「そのまま付け直す」（順位 0）に数え、主キーの変更の付け直しより前に並べうる。新しい親に無い値で断られると、後ろの付け直しが走らずに外部キーが消える（修正 AH の直し残し・再現は v2-plan-cde-repro.patch の repro-v2-4pd1-*）",
            new BranchBinding(
                ShapeTable,
                [
                    new("CollateralFk", "RetargetParent"),
                    new("PkChange", "Reorder"),
                    new("ReferencingFks", "1"),
                ],
                "m4-pd1-reorder-retarget-parent",
                ["mysql", "oracle"],
                "readd-before-changed-definition",
                []
            ),
            "`SyncPlan/ShapeRows`（静的な規則 D9）",
            AxisAnswer.Range(
                "dialect-declaration",
                Reads(
                    "SyncDialectCapabilities.TransactionalDdl",
                    "偽の方言（MySQL・Oracle）だけが外部キーを付ける文を断られうる順に並べ、断られた文の後ろの付け直しが走らずに外部キーが消えたまま残る（D9 の並びと D9 が宣言を読む）。真の方言は失敗で巻き戻る",
                    ShapeRequired("m4-pd1-reorder-retarget-parent")
                ),
                Decl(
                    "SyncDialectCapabilities.SupportsOnUpdateAction",
                    "真の MySQL は ON UPDATE をそのまま付け直すかの身元に持ち、偽の Oracle は持たない（判定役は参照アクションを定義に含めない）"
                )
            ),
            AxisAnswer.Cross(
                "step-origin",
                In(
                    "fk-alter-parent",
                    "selected",
                    "implicit-fk",
                    "implicit-pk",
                    "collateral-fk",
                    "fk-alter-columns",
                    "fk-alter-action"
                ),
                [
                    Out(
                        "unique-alter-renamed",
                        Accept(
                            "一意制約の作り直しは外部キーを付ける文を作らず、外部キーの追加の並びの段を変えない"
                        )
                    ),
                    Out(
                        "implicit-unique",
                        Accept(
                            "一意制約の付け直しは外部キーを付ける文の並び（ForeignKeyAddOrder）に入らない"
                        )
                    ),
                    Out(
                        "table-rebuild",
                        Accept(
                            "再構築の方言（SQLite）は DDL がトランザクションの中で流れ、外部キーを付ける文を並べ替えない（TransactionalDdl が真）"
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
                            "外部キーを付ける文はデータでは新しい親・新しい列の組に無い値でだけ断られ、ほかの行の形は外部キーを付ける文を断らない（NULL を含む組はどの方言も検査しない）"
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
                In("no-action", "cascade", "set-null", "on-update"),
                [
                    Out(
                        "set-default",
                        Accept(
                            "範囲の方言（MySQL・Oracle）は SET DEFAULT の外部キーを作らない（SupportsSetDefaultAction が偽）"
                        )
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "key-kind",
                In("primary-key", "unique", "composite"),
                [
                    Out(
                        "computed-key",
                        Accept(
                            "外部キーを付ける文の順位は外部キーの身元（子の表・実効名）と定義（親の表・列の組の集合・参照アクション）と候補キーの証明だけで決め、参照先のキーの列が計算列かを読まない（新しい外部キーはどの順位の付け直しより後ろに並ぶ）"
                        )
                    ),
                    Out(
                        "unnamed-unique-twin",
                        Accept(
                            "外部キーを付ける文の並びは一意制約の双子の身元を読まない（名前の無い一意制約は SQLite の取込だけが作り、SQLite は範囲の外）"
                        )
                    ),
                    Out("no-key", Accept("参照先のキーが無い外部キーは作れない（静的な規則 R5）")),
                    .. OutEach(
                        Accept(
                            "SQLite の主キーの宣言の形で、SQLite は範囲の外（外部キーを付ける文を並べ替えない）"
                        ),
                        "rowid-alias",
                        "desc-key",
                        "without-rowid"
                    ),
                ]
            ),
            AxisAnswer.Irrelevant(
                "column-change",
                "外部キーを付ける文の順位は外部キーの身元（子の表・実効名）と定義（親の表・列の組の集合・参照アクション）と候補キーの証明だけで決め、列の変更の種類を読まない"
            ),
            AxisAnswer.Irrelevant(
                "name-scope",
                "外す文と付ける文は子の表と実効名で組み、親の表は名前の同一性（SchemaNames）で比べる。名前の重なりの範囲は判定しない（名前の重なりは選択の除外の規則 R4 が受ける）"
            )
        ),
        BoundFixed(
            "m4-pe2",
            "外部キーを外し直さない方言の前寄せ（Refusals.AlterColumnRefusal の !AreForeignKeyCompatibleTypes(newType, other.LiveType) の枝）が、保守側の宣言で「必ず断られる」と判定し、Oracle が外部キーを張ったまま受ける子の小数の精度の変更（decimal(10,2) → (12,2)）を前寄せする。断られる親の変更（NUMBER → VARCHAR2）が後ろに残り、子の列の型だけが変わったまま残る（その間に外した制約は消えたまま残る。修正 AH の直し残し・再現は v2-plan-cde-repro.patch の repro-v2-4pe2-*）",
            new BranchBinding(
                ShapeTable,
                [
                    new("TypeChange", "DivergentEndsDecimalPrecision"),
                    new("ReferencingFks", "1"),
                    new("CollateralFk", "AlterOtherForeignKey"),
                ],
                "m4-pe2-divergent-ends-decimal-precision",
                ["oracle"],
                "moved-first-parent-change",
                []
            ),
            "`SyncPlan/ShapeRows`（静的な規則 M1）",
            AxisAnswer.Range(
                "dialect-declaration",
                Reads(
                    "SyncDialectCapabilities.AreForeignKeyCompatibleTypes",
                    "Oracle の宣言は精度の違う NUMBER の組を偽（保守側）とするが、2026-11-29 の実測で Oracle・PostgreSQL は子の decimal(10,2) → (12,2) を外部キーを張ったまま受け、親を文字列にする変更は断る（ORA-02267・42804）。判定役 R7 は宣言が偽で測った事実（SyncPlanFuzzDialect.RefusesForeignKeyTypes）が断る組だけを予言する",
                    ShapeRequired("m4-pe2-divergent-ends-decimal-precision")
                ),
                Reads(
                    "SyncDialectCapabilities.AlterColumnRequiresForeignKeyRebuild",
                    "偽の Oracle・PostgreSQL は外部キーを外さずに列を変えるので組の相手の端の今の型で判定し、真の MySQL・SQL Server は外し直す（MySQL は子の小数の精度の変更も 1832 で断る＝2026-11-29 の実測）。判定役 R2 が宣言を読む",
                    ShapeRequired("m4-pe2-divergent-ends-decimal-precision")
                ),
                Decl(
                    "SyncDialectCapabilities.IncompatibleForeignKeyTypeVerdict",
                    "製品の前寄せの型の判定が読む 3 値の宣言（断る・受ける・分からない）。Oracle は測った組だけを断る・受けると答え（精度の違う NUMBER どうしは受ける・ほかは分からない）、PostgreSQL は測った系統の組を断る・受けると答えて測っていない系統は分からない、SQL Server は並べられない組をどれも断り、MySQL は char・varchar どうしを受け、測った組（int と decimal の両向き・varchar と int・double と decimal・int unsigned と int）を断り、小数どうしとほかは分からない（2026-11-30 の実測）、SQLite はどれも受ける。"
                        + "分からない組は前寄せの等級 Presumed で、必ず断られる文（Certain）が無いときだけ前寄せする。判定役は製品の宣言を読まず、同じ事実の独立の写し（SyncPlanFuzzDialect.RefusesForeignKeyTypes）で予言する。宣言と事実の一致は SyncPlanFuzzOracleTests.ProductRefusesForeignKeyTypes_MatchesMeasuredFacts と ProductDeclaration_FollowsMeasurementsAndLeavesUnmeasuredUnknown が、Oracle の測った組は ProductOracleDeclaration_ClaimsOnlyPairsOfMeasuredRows と実 DB の ForeignKeyTypeVerdicts_HoldOnRealDatabase が照らす。"
                        + "断られるとみなす文が 2 つ以上あり必ず断られる文が無い計画は、製品が前寄せしなかった文の前後を ConstraintRebuildAroundPresumedRefusal で名指しし（期待の行 plan-name-around-presumed-refusal-*）、生成器がこの形を作らないことを作らない形の Pending SyncPlanFuzzGenerator/unmeasured-fk-type-pair-moved-first が名指す"
                ),
                Reads(
                    "SyncDialectCapabilities.TransactionalDdl",
                    "偽の方言（MySQL・Oracle）だけが前寄せし、断られた文の前に外した制約が消えたまま残る（D9 が宣言を読む）",
                    ShapeRequired("m4-pe2-divergent-ends-decimal-precision")
                )
            ),
            AxisAnswer.Cross(
                "step-origin",
                In("selected", "collateral-fk"),
                [
                    Out(
                        "unique-alter-renamed",
                        Accept(
                            "名前の変わる一意制約の作り直しは列の型を変えず、外し直さない方言の前寄せの型の判定を通らない"
                        )
                    ),
                    Out(
                        "implicit-fk",
                        Accept(
                            "前寄せの型の判定は選んだ列の変更を移すかだけを決め、暗黙の外部キーの付け直しは前寄せの組の外（外し直しの方言の腕は項目 pe1 が受ける）"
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
                            "一意制約の外し直しの前寄せはキーの削除の組（項目 m5-key-drop-group）で、型の判定の分岐と別"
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
                "前寄せの型の判定は列の型だけを読み行の値を読まない（行 0 の表でも行のある表でも判定は同じ。既存の行で断られる文は項目 pa1 の領域）"
            ),
            AxisAnswer.Irrelevant(
                "referential-action",
                "参照アクションは表 d の外部キーを作り直させる手段で、前寄せの型の判定は参照アクションを読まない"
            ),
            AxisAnswer.Cross(
                "key-kind",
                In("primary-key", "unique"),
                [
                    Out("computed-key", Accept(OracleComputedFkEndReason)),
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
                In("precision-scale", "integer-width", "string-length", "type-kind"),
                [
                    Out(
                        "type-spelling-only",
                        Accept(
                            "綴りだけの変更は AreSameType で同じ型とみなし、前寄せの型の判定に入らない"
                        )
                    ),
                    Out(
                        "fixed-variable-swap",
                        Accept(
                            "固定長と可変長の入れ替えは前寄せの組の型の判定で互換でない型への変更の一つで、type-kind の水準が同じ腕を通る"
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
                            "列の削除は前寄せの型の判定を通らない（キーの削除の組は項目 m5-key-drop-group）"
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
                In("captured", "constant", "method-call", "json-collection"),
                [
                    UserContainsSameListArm("date のパラメータを送り直す判定"),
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
                    EfCoreComparerSetPending("date のパラメータの送り直し"),
                    EfCoreBoxedPending("date のパラメータの送り直し"),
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
                        "equals-object",
                        LevelReason.Pending(
                            EfCoreTriggerSlice,
                            "Equals(object) の date の値（型が同じなら比べる）をインターセプターが送り直すかは確かめていない"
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
                    IncludeKeepsWhere,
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
                In("captured", "constant", "json-collection"),
                [
                    UserContainsSameListArm("date のパラメータを送り直す判定"),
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
                    EfCoreComparerSetPending("date のパラメータの送り直し"),
                    EfCoreBoxedPending("date のパラメータの送り直し"),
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
                        "equals-object",
                        LevelReason.Pending(
                            EfCoreTriggerSlice,
                            "Equals(object) の date の値（型が同じなら比べる）をインターセプターが送り直すかは確かめていない"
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
                    IncludeKeepsWhere,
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
                    MoneyLater("ラムダを含む値の式の IN"),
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
                In(
                    "captured",
                    "constant",
                    "method-call",
                    "lambda",
                    "immutable-array",
                    "json-collection",
                    "user-contains-receiver"
                ),
                [
                    Out(
                        "narrowing-cast",
                        Accept("値の側の明示の型変換は項目 xt4 の腕で、行に依るかの判定を変えない")
                    ),
                    Out(
                        "implicit-char",
                        Accept("char の値は整数へ広がり、decimal の値の書き換えに当たらない")
                    ),
                    EfCoreComparerSetPending("整数と decimal の等値の書き換え"),
                    EfCoreBoxedPending("整数と decimal の等値の書き換え"),
                ]
            ),
            AxisAnswer.Cross(
                "column-shape",
                In(
                    "plain",
                    "preserving-conversion",
                    "narrowing-cast",
                    "sign-cast",
                    "computed-integer",
                    "value-object",
                    "date-part"
                ),
                [
                    Out(
                        "navigation",
                        AcceptAll(
                            "ナビゲーションの値は整数でないので、項目の分岐の入口（整数を decimal へ広げた等値・IN）にならない"
                        )
                    ),
                    Out(
                        "column-to-column",
                        AcceptAll(
                            "項目の書き換え（SqliteIntegralDecimalEquality）は相手が行に依らない値の等値・IN だけを書き換え（PredicateExpressionParts.IsRowFree）、比べる相手が列の形は書き換えない。ほかの実装先は項目の分岐を通らない"
                        )
                    ),
                    Out(
                        "no-sql-column-type",
                        AcceptAll(
                            "項目の書き換えは EF Core のモデルの式の型（整数を decimal へ広げる変換）だけを読み、[SqlColumnType] を読まない。ほかの実装先は項目の分岐を通らない"
                        )
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "comparison",
                In("equal", "in", "ordering"),
                [
                    Out(
                        "equals-method",
                        LevelReason.Pending(
                            EfCoreTriggerSlice,
                            "Equals のメソッドの形の整数と decimal の等値を書き換えるかは確かめていない（SQLite の EF Core 版は TEXT で比べる＝指摘 efcore-sqlite-equals-decimal-text）"
                        )
                    ),
                    Out(
                        "equals-object",
                        LevelReason.Pending(
                            EfCoreTriggerSlice,
                            "整数の列の Equals(object) と decimal の値（C# は実行時の型が違うので常に偽）を EF Core 版の SQLite が畳むかは確かめていない"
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
                    IncludeKeepsWhere,
                ]
            ),
            HandWrittenOnly(
                "発行器は値の変換のラムダを持ち上げた局所変数（LiftList）に入れ、条件の式の中にラムダを残さない（src/QuickER.CodeGen.CSharp/Queries/QueryConditionCSharpEmitter.cs）"
            ),
            AxisAnswer.Range("backend")
        ),
        BoundFixed(
            "m6-json-collection",
            "SQL Server の EF Core 版で、1 本の JSON のパラメータで送る値の並び（EF.Parameter・パラメータのコレクションを JSON で送る構成）は OPENJSON の WITH の列の型で要素を変換するので、列の型に入らない要素（桁の外の decimal・money の範囲と小数 4 桁の外・datetime の刻みの外・非 Unicode の列と比べる ASCII の外の文字）が丸められるか化けて C# と違う行を返す。スカラーのパラメータを値の型で束縛し直すインターセプターは JSON のパラメータを扱わない（6S2H04）。直した後に、時差の無い要素を機械の時間帯で読んで UTC より進んだ機械で暦の最初の時間の要素を外せず OPENJSON の datetime の変換で断られる誤り（API レビューの指摘 #6）と、長さが 4000 を超える Unicode でない型の並びを同じ長さの nvarchar へ広げて SQL Server に断られる誤り（指摘 #9）が残っていた。区切り F-a2 のフェーズ 3 で、時差を文字として切り離して時刻を書かれたまま読み、4000 を超える型を nvarchar(max) へ広げるようにした（単体の表 table:SqlServerQueryParameters の行 json-datetime-calendar-*・json-*-non-ascii-is-read-as-nvarchar*・json-varchar4001-ascii-keeps-with-type。暦の最初の行は JST の機械でだけ直す前に赤）。並びの値を読む形の指摘 #5 は項目 m6api-a2-json-value-read",
            ValueBinding,
            new BranchBinding(
                BindingTable,
                [new("ValueShape", "json-collection")],
                "m6-json-decimal-in-json-list-beyond-precision",
                ["EfCoreSqlServer"],
                "json-collection-column-type-honoured",
                [
                    .. new[] { "AdoSqlServer", "AdoSqlite", "InMemory" }.Select(
                        target => new AbsentTarget(
                            target,
                            "EF.Parameter は EF Core の関数で、生成の QuickER 版・インメモリのコードは EF Core を参照しないので、1 本の JSON のパラメータで送る値の並びを書けない（作らない形 json-collection-outside-efcore）",
                            "TranslatorParityBindingRows.RunsOn"
                        )
                    ),
                ]
            ),
            EfCoreBindingJudge,
            AxisAnswer.Cross(
                "column-type",
                In(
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
                    "floating"
                ),
                []
            ),
            AxisAnswer.Cross(
                "value-pool",
                In(
                    "datetime-kind",
                    "time-of-day",
                    "off-step",
                    "range-edge",
                    "fraction",
                    "integral-decimal",
                    "changed-by-cast",
                    "non-ascii",
                    "bool",
                    "null-value"
                ),
                [
                    Out(
                        "beyond-single-precision",
                        LevelReason.Pending(
                            DslUnitSlice,
                            "WITH の型が real になる並び（real の列と比べる単精度で正確でない double）は、値の束縛の生成の表と述語の表の図に real の列が無いので作れない（マルチターゲットの図は real を持てない＝CodeGen_Error_TypeMismatch。簡易 DSL の総当たりの因子 ValueFit の beyond-precision だけが持ち、その単位は値の並びを JSON で送らない）"
                        )
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "value-count",
                In("list", "array"),
                [
                    Out(
                        "single",
                        AcceptAll(
                            "単一の値には並びが無く、JSON のパラメータを作らない（生成の表の isValid）"
                        )
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "value-shape",
                In("json-collection"),
                [
                    .. OutEach(
                        AcceptAll(
                            "項目の分岐は SQL Server の EF Core 版（リモートの EF Core のサーバーを含む）が送る 1 本の JSON のパラメータの要素と OPENJSON の WITH の型だけを読み、並びをどの値の形で書いたかを読まない。製品の既定の構成（EF Core 10）は捕捉した変数・メソッド呼び出し・ラムダを含む式・ImmutableArray・比較器の集合・object の並び・利用者の型の受け手の要素を要素ごとのパラメータで送り、定数を SQL のリテラルに書き、単一の値（値の側の変換・char の暗黙の変換）は並びを持たない。JSON で送る構成（EF Core 8・9 の既定・UseParameterizedCollectionMode）でこれらの並びが通る腕は、構成の既定の水準 collection-json と同じ腕で、その水準が照らす。QuickER 版・インメモリとほかの方言の EF Core 版はこの分岐を通らない"
                        ),
                        "captured",
                        "constant",
                        "method-call",
                        "lambda",
                        "narrowing-cast",
                        "implicit-char",
                        "immutable-array",
                        "comparer-set",
                        "boxed",
                        "user-contains-receiver"
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "column-shape",
                In(
                    "plain",
                    "preserving-conversion",
                    "date-part",
                    "narrowing-cast",
                    "sign-cast",
                    "computed-integer"
                ),
                [
                    EfCoreValueObjectPending(
                        "OPENJSON の WITH の型は値オブジェクトの列でも EF Core のモデルの列の型で決まる"
                    ),
                    Out(
                        "navigation",
                        AcceptAll(
                            "ナビゲーションは列でないので、JSON のパラメータの要素を変換する WITH の型を持たない（EF Core の翻訳はナビゲーションと値の並びの Contains を値の束縛にしない）"
                        )
                    ),
                    Out(
                        "column-to-column",
                        AcceptAll(
                            "列どうしの比べは比べる値の並びを持たず、JSON のパラメータを作らない"
                        )
                    ),
                    Out(
                        "no-sql-column-type",
                        AcceptAll(
                            "[SqlColumnType] の有無は QuickER 版の束縛の型の決め方で、EF Core 版の WITH の型は属性を読まずに EF Core のモデルの列の型（生成 DbContext の Fluent と規約）で決まるので、項目の分岐（SQL Server の EF Core 版の JSON のパラメータ）は素の列と同じ腕。QuickER 版・インメモリはこの分岐を通らない"
                        )
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "comparison",
                In("in", "not-in"),
                [
                    .. OutEach(
                        AcceptAll(
                            "この項目の腕（列の型に入らない要素を外す）は並びを IN・NOT IN で読むときだけ働き、比べ方の演算子・Equals・文字列一致の単一の比較は並びを持たない。並びの値を読む形（Any・All・Count・Max の中の比べ方）は要素を外さずに断る別の腕で、項目 m6api-a2-json-value-read が受ける（生成の表は並びを Contains でだけ作る＝isValid）"
                        ),
                        "equal",
                        "not-equal",
                        "ordering",
                        "string-match",
                        "equals-method",
                        "equals-object"
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "query-path",
                In("query", "execute-delete", "execute-update"),
                [
                    Out(
                        "save-changes",
                        AcceptAll(
                            "SaveChanges は比べる値を束縛しない（インターセプターも変えない）"
                        )
                    ),
                    Out("query-include", AcceptAll(IncludeKeepsWhereReason)),
                ]
            ),
            BothConditionSources(
                "SQL Server の EF Core 版の JSON のパラメータの WITH の型（構成の既定 collection-json の名前付きクエリのリストも）"
            ),
            AxisAnswer.Irrelevant(
                "writer",
                "直す分岐は SQL Server の EF Core 版（リモートの EF Core のサーバーを含む）が送る JSON のパラメータの要素とコマンドの文の OPENJSON の WITH の型だけを読み、比べる式の演算子・比べ方を誰が書いたか（生成のコード・利用者のコード）を読まない。QuickER 版・インメモリとほかの方言の EF Core 版はこの分岐を通らない",
                ValueBindingAll
            ),
            AxisAnswer.Irrelevant(
                "negation",
                "直す分岐（SQL Server の EF Core 版の JSON のパラメータ）はパラメータの要素と WITH の型を読み、条件の否定・短絡を読まない（NOT IN は同じ IN の副問い合わせに NOT が付くだけで同じ腕。All の NOT EXISTS は並びの値を読む形で、項目 m6api-a2-json-value-read が受ける）。QuickER 版・インメモリとほかの方言の EF Core 版はこの分岐を通らない",
                ValueBindingAll
            ),
            AxisAnswer.Cross(
                "config-default",
                [],
                [
                    Out(
                        "collection-json",
                        LevelReason.Pending(
                            EfCorePendingReleaseSlice,
                            "パラメータのコレクションを JSON で送る構成（UseParameterizedCollectionMode）の IN も同じ OPENJSON の WITH の型を同じインターセプターの腕で通る（インターセプターの表の JSON の行は、送り方の構成に依らずコマンドの形で確かめる）が、軸の水準 collection-json は構成を流す実装先を持たず照らす先が無い（水準の定義の Pending と同じ区切り）"
                        )
                    ),
                    Out(
                        "ef-core-version-default",
                        AcceptAll(
                            "版の既定でパラメータのコレクションを JSON で送る EF Core（8・9）の IN は、水準 collection-json と同じ OPENJSON の WITH の型を同じインターセプターが見る腕で、その水準が照らす。製品の既定の EF Core 10（Directory.Packages.props）は要素ごとのパラメータで送り、項目の分岐に入らない。QuickER 版・インメモリとほかの方言の EF Core 版はこの分岐を通らない"
                        )
                    ),
                    Out(
                        "collection-expand",
                        AcceptAll(
                            "定数へ展開する構成は値を SQL のリテラルに書き、JSON のパラメータを作らない（定数の値は値の形 constant）"
                        )
                    ),
                    Out(
                        "pooled-factory",
                        AcceptAll(
                            "インターセプターは AddGeneratedEfCoreRepositories が文脈のオプションへ足し（_08_EfCore.scriban）、プールした文脈もオプションごと使い回すので、コマンドごとに文脈の作り方を読まずに同じインターセプターが走る。QuickER 版・インメモリは文脈を持たず、この分岐を通らない"
                        )
                    ),
                    Out(
                        "data-source",
                        AcceptAll(
                            "データソースから作る接続は Npgsql の構成（NpgsqlDataSource）で、項目の分岐を持つ SQL Server の EF Core 版（Microsoft.Data.SqlClient）に無い。ほかの実装先はこの分岐を通らない"
                        )
                    ),
                ]
            ),
            AxisAnswer.Irrelevant(
                "driver",
                "項目の分岐は SQL Server の EF Core 版（リモートの EF Core のサーバーを含む）のインターセプターだけにあり、そこでドライバは Microsoft.Data.SqlClient の 1 つに決まる。QuickER 版・インメモリとほかの方言の EF Core 版はこの分岐を通らない",
                ValueBindingAll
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
                    QuickErArmJsonCollection,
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
                    ComparerSetSameInArm(
                        "日付部品と比べる要素の束縛の型（BuildInClause の要素ごとの AddParameter）"
                    ),
                    BoxedSameInArm(
                        "日付部品と比べる要素の束縛の型（BuildInClause の要素ごとの AddParameter）"
                    ),
                    ScopedOut(
                        "user-contains-receiver",
                        "自前の Contains を持つ利用者の型の受け手は受け手の判定（項目 tl2）で決まり、許可リストの中の受け手の要素は BuildInClause の要素ごとの AddParameter で list の水準と同じ型で束縛する"
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "column-shape",
                In("plain", "date-part", "preserving-conversion"),
                [
                    QuickErArmComputedInteger,
                    Out(
                        "no-sql-column-type",
                        LevelReason.Pending(
                            NoSqlColumnTypeTriggerSlice,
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
                        Accept(
                            "値オブジェクトの日時の列の日付部品は、TryColumnNameCore の値オブジェクトの枝が .Value を外して列名を返し、TryGetDatePart はその列名から CAST を組む（_05_QueryPipeline.scriban の TryColumnNameCore・TryGetDatePart）ので、比べる値の束縛の型は素の列の日付部品と同じ腕で決まる"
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
                In(
                    "equal",
                    "not-equal",
                    "ordering",
                    "in",
                    "not-in",
                    "equals-method",
                    "equals-object"
                ),
                [
                    Out(
                        "string-match",
                        Accept("文字列一致は文字列の列の比べ方で、日時の値に当たらない")
                    ),
                ],
                with: [new("ColumnShape", "date-part")]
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
                    IncludeKeepsWhere,
                ]
            ),
            HandWrittenOnly(
                "発行器は日付部品を書かない（src/QuickER.CodeGen.CSharp/Queries/QueryConditionCSharpEmitter.cs に日付部品のメンバーの出力が無い）"
            ),
            ScopedIrrelevant(
                "writer",
                "QuickER 版の SQL Server の日付部品と比べる値の束縛の型は、比べる相手の宣言型（.Date の DateTime）と列の型（[SqlColumnType]）で決まり、比べる演算子の書き手を読まない（利用者の変換の演算子を通した日付部品は列の側の変換の腕＝項目 xt4）。インメモリは束縛を持たず、EF Core 版は EF Core が束縛する"
            ),
            ScopedIrrelevant(
                "negation",
                "QuickER 版の束縛の型は比べる値の側で決まり、否定と null の変数との短絡は比べた条件を包むだけで束縛を変えない（同じ AddParameter の口）。インメモリは束縛を持たず、EF Core 版は EF Core が束縛する"
            ),
            AxisAnswer.Cross(
                "driver",
                [InWith("sqlclient", Bind("ColumnShape", "date-part"))],
                [
                    ScopedOut(
                        "microsoft-data-sqlite",
                        "Microsoft.Data.Sqlite は DateTime を文字列で束縛し、AddWithValue の datetime の推定と 1/300 秒の丸めを持たない（照らす範囲は AdoSqlServer）"
                    ),
                    .. EfCoreDriversOut(
                        "照らす範囲は AdoSqlServer で、EF Core 版の日付部品の束縛は EF Core のプロバイダが型を決める"
                    ),
                ]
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
                In("int", "bigint", "decimal", "floating"),
                [
                    MoneyLater("値を変える型変換"),
                    .. NonNumericColumns("値を変える型変換は数の値と数の列の組で"),
                ]
            ),
            AxisAnswer.Cross(
                "value-pool",
                [
                    .. In("changed-by-cast", "fraction"),
                    // 整数の列の型・long の範囲の外の値（int の上限の 1 つ上・long の上限の 1 つ上・ulong の最大）を、SQLite の QuickER 版は
                    // 列の元の型の範囲で C# の答えへ畳み、範囲の中は long で束縛する
                    InRows(
                        "range-edge",
                        "ulong-beyond-long-decimal-less",
                        "ulong-beyond-long-decimal-in",
                        "ulong-value-decimal-equals-beyond-long",
                        "ulong-value-decimal-not-equals-max",
                        "ulong-value-decimal-less-beyond-int",
                        "ulong-value-decimal-greater-or-equal-beyond-long",
                        "ulong-value-decimal-value-on-left",
                        "long-value-int-column-equals-beyond-int",
                        "long-value-int-column-not-equals-beyond-int",
                        "long-value-int-column-less-beyond-int",
                        "long-value-int-column-in"
                    ),
                ],
                [
                    Out(
                        "beyond-single-precision",
                        LevelReason.Pending(
                            DslUnitSlice,
                            "単精度で正確でない double を値の側の変換で float へ縮める形は、値の束縛の生成の表の図に無い（real の列は簡易 DSL の総当たりの単位だけが持つ）"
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
                    QuickErArmJsonCollection,
                    Out(
                        "constant",
                        Accept("定数の型変換はコンパイラが畳み、式の木に変換が残らない")
                    ),
                    Out(
                        "method-call",
                        Accept("メソッド呼び出しの値は事前評価され、値の側の変換の腕と同じ")
                    ),
                    ScopedOut(
                        "lambda",
                        "ラムダを含む値の式は QuickER 版の EvaluateValue が式ごと C# で評価してから束縛し、値を変える変換は評価の中で C# の意味のまま済む（メソッド呼び出しの腕と同じ）。インメモリは C# の式を評価し、EF Core 版は EF Core が値の式をパラメータへ評価する"
                    ),
                    ScopedOut(
                        "user-contains-receiver",
                        "自前の Contains を持つ利用者の型の受け手は TryGetIn の受け手の判定の腕（項目 tl2・4xt5）で、値を変える変換の腕（EvaluateValue・ColumnConversionsSql）に入らない"
                    ),
                    Out(
                        "implicit-char",
                        Accept("char の暗黙の変換は広げる変換で値を変えない（XB3 の行が受ける）")
                    ),
                    Out(
                        "immutable-array",
                        Accept("ImmutableArray の Contains はリストの要素の変換を持たない")
                    ),
                    .. OutEach(
                        Accept(
                            "比較器を持つ集合・要素の型が object の並びの要素は C# が集合を作るときに変換済みで、TryGetIn は集合を評価して要素を束縛するだけ（_05_QueryPipeline.scriban の TryGetIn）なので、値の側の変換の腕（EvaluateValue）に入らない"
                        ),
                        "comparer-set",
                        "boxed"
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "column-shape",
                [
                    InRows("narrowing-cast", "column-datetime-to-offset-greater-or-equal"),
                    InRows(
                        "sign-cast",
                        "ulong-beyond-long-sign-cast-less",
                        "ulong-beyond-long-sign-cast-in",
                        "ulong-value-sign-cast-equals-hit",
                        "ulong-value-sign-cast-equals-max",
                        "ulong-value-sign-cast-not-equals-beyond-long",
                        "ulong-value-sign-cast-greater-beyond-long",
                        "ulong-value-sign-cast-less-or-equal-in-uint"
                    ),
                    InRows("plain"),
                    // 整数の列の側の (float) は値を保つ変換の腕を通り、SQL Server は CAST(列 AS real) で単精度へ丸め、SQLite は (double)(float) の
                    // 2 段を名指しで断る。単独の (float) は SQLite で REAL で比べて割れる（docs/code-generation.md「Letter case, whitespace, and
                    // date parts」の浮動小数点の既知の割り切り）
                    InRows(
                        "preserving-conversion",
                        "wide-column-double-of-float-equals",
                        "bigint-column-double-of-float-equals",
                        "wide-column-float-equals"
                    ),
                    InRows("date-part", "user-conversion-date-part-fiscal-year"),
                ],
                [
                    QuickErArmComputedInteger,
                    Out(
                        "no-sql-column-type",
                        LevelReason.Pending(
                            NoSqlColumnTypeTriggerSlice,
                            "QuickER 版の束縛は [SqlColumnType] から列の型を読み、手書きの [Column] の列で型変換する形は行に無い"
                        )
                    ),
                    Out(
                        "column-to-column",
                        Accept(
                            "列どうしの比べは値を束縛せず、値の側の変換に当たらない（列の側の変換は名指しで断る）"
                        )
                    ),
                    ScopedOut(
                        "value-object",
                        "QuickER 版は値オブジェクトの数の列の .Value を TryColumnNameCore の値オブジェクトの枝が外して列名を返し、列の側の変換（ColumnConversionsSql）は素の列と同じ腕を通る（_05_QueryPipeline.scriban の TryColumnNameCore）。値の側の変換は値オブジェクトへ暗黙に変換できず書けない（isValid）。インメモリは C# の式を評価し、EF Core 版は値オブジェクトの列を値の変換で写して EF Core が翻訳する"
                    ),
                    Out(
                        "navigation",
                        Accept("ナビゲーションは翻訳器が翻訳不能として断り、型変換の分岐に入らない")
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "comparison",
                In(
                    "equal",
                    "ordering",
                    "in",
                    "not-equal",
                    "not-in",
                    "equals-method",
                    "equals-object"
                ),
                [
                    Out(
                        "string-match",
                        Accept("文字列一致は文字列の列の比べ方で、数の型変換に当たらない")
                    ),
                ],
                with: [new("ValueShape", "narrowing-cast")]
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
                    IncludeKeepsWhere,
                ]
            ),
            HandWrittenOnly(
                "発行器が書く変換は NULL 許容へ持ち上げる Cast<T?>() だけで、値を変える明示の型変換を書かない（src/QuickER.CodeGen.CSharp/Queries/QueryConditionCSharpEmitter.cs）"
            ),
            AxisAnswer.Cross(
                "writer",
                [
                    InRows(
                        "conversion-operator",
                        "vo-xy-user-conversion-to-string",
                        "vo-xy-user-conversion-to-string-like"
                    ),
                ],
                [
                    .. ScopedOutEach(
                        "変換の腕（値の側の EvaluateValue・列の側の ColumnConversionsSql）は変換の種類（値と型を保つ・数の変換・それ以外）だけを見て、比べる演算子と Equals の書き手を読まない（値オブジェクトの列の .Value は column-shape の value-object の腕）",
                        "generated",
                        "user-partial",
                        "base-operator",
                        "equals-override",
                        "comparer",
                        "string-comparison-argument"
                    ),
                ]
            ),
            ScopedIrrelevant(
                "negation",
                "QuickER 版の値を変える変換は、比べる値（EvaluateValue）と列の SQL（ColumnConversionsSql）を作る段で決まり、否定と null の変数との短絡はできた比較を包むだけで変換を読まない。インメモリは C# の式を評価し、EF Core 版は EF Core が翻訳する"
            ),
            AxisAnswer.Cross(
                "driver",
                [
                    InWith("sqlclient", Bind("ValueShape", "narrowing-cast")),
                    InWith(
                        "microsoft-data-sqlite",
                        Bind("ValueShape", "narrowing-cast"),
                        Predicate("int-key-sign-cast-equals-decimal-sign-boundary"),
                        Predicate("ulong-value-decimal-equals-hit"),
                        Predicate("ulong-value-decimal-equals-beyond-long"),
                        Predicate("ulong-beyond-long-decimal-in"),
                        Predicate("ulong-value-sign-cast-equals-max"),
                        Predicate("ulong-beyond-long-sign-cast-in")
                    ),
                ],
                [
                    .. EfCoreDriversOut(
                        "照らす範囲は QuickER 版の 2 つで、EF Core 版の型変換は EF Core のプロバイダが翻訳する"
                    ),
                ]
            ),
            AxisAnswer.Range("backend")
        ),
        .. BindingM4Items,
        .. AnswerOnlyItems,
    ];

    /// <summary>台帳の項目（後から足した軸の答えを当てたもの）</summary>
    public static IReadOnlyList<BranchAxisItem> Items { get; } =
        WithLaterAxisAnswers(
            WithLaterAxisAnswers(ItemsBeforeLaterAxisAnswers, DirectionPositionAnswers),
            RowOriginAnswers
        );

    /// <summary>同期のエンジンの領域の軸 row-origin（行の出どころ）の答え（修正の区切り「同期」が答えた）</summary>
    private static IReadOnlyDictionary<string, AxisAnswer> RowOriginAnswers =>
        new Dictionary<string, AxisAnswer>(StringComparer.Ordinal)
        {
            ["4a8"] = AxisAnswer.Irrelevant(
                "row-origin",
                "開くたびの確認は状態の表の印と DB の定義だけを読み、同期する表の行を読まない",
                SyncEngineWholeScope
            ),
            ["4b8"] = AxisAnswer.Cross(
                "row-origin",
                In("unsent"),
                [
                    .. new[] { "downloaded", "discarded-read-by-key" }.Select(level =>
                        Out(
                            level,
                            Accept(
                                    "送信の失敗の分類は送る行（未送信の行）の書き込みの catch で、降ろした行と捨てる行をサーバーへ書かない"
                                )
                                .Within(SyncEngineWholeScope)
                        )
                    ),
                ]
            ),
            ["4c8"] = AxisAnswer.Cross(
                "row-origin",
                In(),
                [
                    Out(
                        "unsent",
                        LevelReason.Pending(
                            MultiBlobColumnsSlice,
                            "仮の記録の 2 段目は、除外した無制限バイナリ列を 2 本以上持つ表の上書きの送信でしか走らず、届く表の形が無い"
                        )
                    ),
                    .. new[] { "downloaded", "discarded-read-by-key" }.Select(level =>
                        Out(
                            level,
                            Accept("仮の記録は送る行にだけ書き、降ろした行と捨てる行には書かない")
                                .Within(SyncEngineWholeScope)
                        )
                    ),
                ]
            ),
            ["4c9"] = AxisAnswer.Cross(
                "row-origin",
                [
                    InWith(
                        "discarded-read-by-key",
                        EngineFixed(
                            "discard-update-by-serverwins-upload-only-gone-on-server-keeps-row-until-next-download"
                        )
                    ),
                ],
                [
                    Out(
                        "downloaded",
                        Accept(
                                "降ろした行はサーバーに行があるので、サーバーに無い捨てる行の決着の対象にならない"
                            )
                            .Within(SyncEngineWholeScope)
                    ),
                    Out(
                        "unsent",
                        Accept("決着は捨てる行だけを相手にし、未送信のまま残る行を読まない")
                            .Within(SyncEngineWholeScope)
                    ),
                ]
            ),
            ["m5-sync-fk-check"] = AxisAnswer.Irrelevant(
                "row-origin",
                "検査は main の表の外部キーを子の表ごとに読み、違反の行がどこから来たかを読まない（出どころで分けるのは検査の後の SpareParent）",
                SyncEngineWholeScope
            ),
            ["old-07e46b1"] = AxisAnswer.Cross(
                "row-origin",
                In("unsent"),
                [
                    .. new[] { "downloaded", "discarded-read-by-key" }.Select(level =>
                        Out(
                            level,
                            Accept(
                                    "Save フックの blob の書き込みを記録するのは端末の書き込みのトリガーで、適用が書く行（降ろした行・捨てる行）は適用中の印で記録しない"
                                )
                                .Within(SyncEngineWholeScope)
                        )
                    ),
                ]
            ),
        };

    /// <summary>項目に、後から足した軸の答えを足す（答えの表の項目が一覧に無ければ例外）</summary>
    /// <param name="items">後から足した軸の答えを当てる前の項目</param>
    /// <param name="answers">項目の Id → 足す答え</param>
    /// <remarks>
    /// <para>
    /// 後から足した軸の答えは、軸ごとに 1 つの表に並べる。項目の側へ散らすと、どの項目の答えが残っているかを軸の単位で読めない。
    /// 答えの表の Id が一覧に無いときは、答えを黙って捨てずに名指しで止める（項目の改名で答えが未点検へ戻るのを防ぐ）。
    /// </para>
    /// </remarks>
    private static IReadOnlyList<BranchAxisItem> WithLaterAxisAnswers(
        IReadOnlyList<BranchAxisItem> items,
        IReadOnlyDictionary<string, AxisAnswer> answers
    )
    {
        var missing = answers.Keys.Where(id => items.All(item => item.Id != id)).ToList();

        if (missing.Count > 0)
        {
            throw new InvalidOperationException(
                $"後から足した軸の答えの項目が台帳に無い: {string.Join(", ", missing)}"
            );
        }

        return
        [
            .. items.Select(item =>
                answers.TryGetValue(item.Id, out var answer)
                    ? item with
                    {
                        Answers = [.. item.Answers, answer],
                    }
                    : item
            ),
        ];
    }

    /// <summary>同期の計画の領域の範囲の全体を確かめた範囲（方言 × 型の系統 × 位置 × 断られるとみなす文の数の全部）</summary>
    private static EvidenceScope SyncPlanWholeScope =>
        EvidenceScope.All(
            ScopeBox.Of(
                ("dialect", ["sqlserver", "postgresql", "mysql", "oracle", "sqlite"]),
                ("type-family", ["measured", "unmeasured"]),
                ("position", ["parent", "child"]),
                ("presumed", ["at-most-one", "two-or-more"])
            )
        );

    /// <summary>同期の計画の領域の軸 direction-position（向きと位置）の答え（修正の区切り「同期」が答えた）</summary>
    private static IReadOnlyDictionary<string, AxisAnswer> DirectionPositionAnswers =>
        new Dictionary<string, AxisAnswer>(StringComparer.Ordinal)
        {
            ["ah-move-first"] = TypeRefusalDirectionPosition(),
            ["pe1"] = TypeRefusalDirectionPosition(),
            ["m4-pe2"] = TypeRefusalDirectionPosition(),
            ["m5-pe1"] = KeyDropDirectionPosition(),
            ["m5-key-drop-group"] = KeyDropDirectionPosition(
                Expect("plan-move-first-child-side-two-readded-keeps-one-rebuild-mysql")
            ),
            ["pa1"] = DirectionPositionIrrelevant(
                "既存の行で断られない証明（HoldsInLiveRows）は一意制約の列集合と構成列の NULL 許容だけを読み、外部キーの親の側・子の側の変更と、キーの中の列の位置で分岐しない"
            ),
            ["pe3"] = DirectionPositionIrrelevant(
                "判定は SET DEFAULT の外部キーの子の列の同期後の NULL 許容と DB の既定値だけを読む子の側だけの規則で、親の側の列の変更とキーの中の列の位置で分岐しない"
            ),
            ["m4-pd1"] = DirectionPositionIrrelevant(
                "外部キーの追加の順位は外す文と付ける文の身元（子の表・実効名）と定義（親の表・列の組の集合・参照アクション）で決め、どちらの端の列を変えたかとキーの中の列の位置を読まない"
            ),
            ["fix-a"] = DirectionPositionIrrelevant(
                "一意制約の照合キーは表・DB の名前・列集合で、外部キーの向きもキーの中の列の位置も読まない"
            ),
            ["fix-ah"] = DirectionPositionIrrelevant(
                "外部キーの追加の並びは外す文と付ける文の身元と定義の比べで段を決め、どちらの端の列を変えたかとキーの中の列の位置を読まない（前寄せの型の判定は項目 ah-move-first・pe1 が答える）"
            ),
            ["fix-g1a"] = DirectionPositionIrrelevant(
                "前後の名指しは文の並びを歩いた制約の身元で外す文と付ける文を組み、外部キーのどちらの端の変更か・キーの中の列の位置で分岐しない"
            ),
            ["tn-type-spelling"] = DirectionPositionIrrelevant(
                "型の比較は両側へ同じ正規化を当てる対称な判定で、外部キーのどちらの端の綴りかとキーの中の列の位置を読まない"
            ),
            ["fix-el"] = DirectionPositionIrrelevant(
                "除外の周は規則の表を順に回して取り下げを当てるだけで、外部キーの向きとキーの中の列の位置を読まない"
            ),
            ["fix-sq"] = DirectionPositionIrrelevant(
                "rowid の別名の判定は同期後の主キーが宣言の型 INTEGER の単一列かだけを読み、外部キーの向きを読まない。複合の主キーは別名を持たないので、キーの途中の列の形は無い"
            ),
            ["old-da03e75"] = DirectionPositionIrrelevant(
                "警告を重ねるかは警告の種別と値で決め、外部キーの向きとキーの中の列の位置を読まない"
            ),
            ["pb1"] = DirectionPositionIrrelevant(
                "主キーが置き換える一意制約の判定は一意制約と新しい主キーの列の並びの全体を比べ、外部キーの向きとキーの中の列の位置で分岐しない"
            ),
            ["pd1"] = DirectionPositionIrrelevant(
                "列の組の集合のキーは列の組を並べ替えて組むので、どちらの端の列を変えたかとキーの中の列の位置を読まない"
            ),
            ["pe4"] = DirectionPositionIrrelevant(
                "警告の Detail は子の表と外部キーの名前で組み、外部キーの向きとキーの中の列の位置を読まない"
            ),
            ["nt1-computed-type-pk-nullability"] = DirectionPositionIrrelevant(
                "計算列の型の変更の項目は列が主キーに入るかと DB の NULL 許容だけを読み、外部キーの向きとキーの中の列の位置で分岐しない"
            ),
            ["m4-pa1"] = DirectionPositionIrrelevant(
                "一意制約の身元は表と実効名（名前の無いものは列の並びの合成名）で、外部キーの向きを読まず、列の並びは全体で比べる（先頭か途中かで分岐しない）"
            ),
            ["m4-pc5"] = DirectionPositionIrrelevant(
                "rowid の別名の判定は live の列の制約の宣言（INTEGER PRIMARY KEY と DESC）だけを読み、外部キーの向きを読まない。別名は単一列の主キーだけなので、キーの途中の列の形は無い"
            ),
            ["m4-pb2"] = DirectionPositionIrrelevant(
                "名前の重なりの範囲は制約の名前と表のスキーマだけで決め、外部キーの向きとキーの中の列の位置を読まない"
            ),
            ["g2-default-pk-name"] = DirectionPositionIrrelevant(
                "既定の主キー名は表名だけから作り、外部キーの向きとキーの中の列の位置を読まない"
            ),
            ["a1-name-casing"] = DirectionPositionIrrelevant(
                "制約名が重なるかは名前の綴りと表・種類だけで決め、外部キーの向きとキーの中の列の位置を読まない"
            ),
            ["a1-held-names"] = DirectionPositionIrrelevant(
                "DB にある名前との重なりは制約の名前・表・種類と文の順だけで決め、外部キーの向きとキーの中の列の位置を読まない"
            ),
            ["e16-diagram-names"] = AxisAnswer.Cross(
                "direction-position",
                // MySQL は、子の列を先頭に持つキーがある外部キーに自分の名前の索引を作らない
                [
                    InWith(
                        "child-side",
                        Expect("plan-diagram-constraint-name-unique-and-foreign-key-same-table")
                    ),
                    InWith(
                        "key-head",
                        Expect("plan-diagram-constraint-name-unique-and-foreign-key-on-its-index")
                    ),
                ],
                [
                    Out(
                        "parent-side",
                        Accept(
                                "重なりは制約を作る子の表の名前とキーだけで決め、親の表のキーを読まない"
                            )
                            .Within(SyncPlanWholeScope)
                    ),
                    Out(
                        "key-middle",
                        Accept(
                                "キーの途中にある列は外部キーの索引の代わりにならず、キーの無い列と同じ腕（UniqueConstraintNaming.LeadsWith が偽）を通る"
                            )
                            .Within(SyncPlanWholeScope)
                    ),
                ]
            ),
            ["e53-fk-replacement"] = AxisAnswer.Cross(
                "direction-position",
                [
                    InWith("parent-side", Expect("plan-fk-replacement-parent-type-changed")),
                    InWith("child-side", Expect("plan-fk-replacement-child-type-changed")),
                ],
                [
                    .. OutEach(
                        Accept(
                                "組は列の組の対応の集合で決め、キーの中の列の位置を読まない（並びの違いは plan-fk-replacement-composite-pairs-in-other-order が受ける）"
                            )
                            .Within(SyncPlanWholeScope),
                        "key-head",
                        "key-middle"
                    ),
                ]
            ),
            ["e59-unique-replacement"] = DirectionPositionIrrelevant(
                "一意性は列の集合の全体で比べ、外部キーの向きとキーの中の列の位置を読まない"
            ),
            ["m4-pb1"] = DirectionPositionIrrelevant(
                "主キーへ入れる列の判定は列が計算列か・NULL 許容かだけを読み、外部キーの向きとキーの中の列の位置で分岐しない"
            ),
            ["m4-pe3"] = DirectionPositionIrrelevant(
                "計算列が読む列の削除は列と計算列の式の依存だけで判定し、外部キーの向きとキーの中の列の位置を読まない"
            ),
            ["m4-pc1"] = DirectionPositionIrrelevant(
                "ビュー・トリガー・索引の判定は作り直す表の集合と取込の判定器だけを読み、外部キーの向きとキーの中の列の位置で分岐しない"
            ),
            ["m4-pe5"] = DirectionPositionIrrelevant(
                "警告を重ねるかは警告の種別と値の組で決め、外部キーの向きとキーの中の列の位置を読まない"
            ),
        };

    /// <summary>direction-position に関係ない答え（範囲の全体を確かめた）</summary>
    /// <param name="reason">関係ない理由</param>
    private static AxisAnswer DirectionPositionIrrelevant(string reason) =>
        AxisAnswer.Irrelevant("direction-position", reason, SyncPlanWholeScope);

    /// <summary>
    /// 前寄せの型の判定（Refusals.AlterColumnRefusal）の direction-position の答え：親の側・子の側の変更を入れ、キーの先頭・途中は入れない
    /// </summary>
    private static AxisAnswer TypeRefusalDirectionPosition() =>
        AxisAnswer.Cross(
            "direction-position",
            In("parent-side", "child-side"),
            [
                .. new[] { "key-head", "key-middle" }.Select(level =>
                    Out(
                        level,
                        Accept(
                                "型の判定は残す外部キーの列の型の組だけを読み、列がキーの先頭か途中かを読まない（キーの削除の判定は項目 m5-pe1 が答える）"
                            )
                            .Within(SyncPlanWholeScope)
                    )
                ),
            ]
        );

    /// <summary>
    /// 前寄せのキーの削除の判定（Refusals.KeyDropRefusal）の direction-position の答え：親の端のキー・子の端のキー・外部キーの列を先頭と途中に持つ
    /// キーを全部入れる（MySQL と Oracle の両方で流す行を足す）
    /// </summary>
    /// <param name="childSide">子の側の水準に足す照らす先</param>
    private static AxisAnswer KeyDropDirectionPosition(params LevelTarget[] childSide) =>
        AxisAnswer.Cross(
            "direction-position",
            [
                InWith(
                    "parent-side",
                    Expect("plan-move-first-key-drop-bound-pk-under-remaining-unique-oracle"),
                    Expect("plan-move-first-key-drop-leading-index-out-of-order-mysql")
                ),
                InWith(
                    "child-side",
                    [
                        Expect("plan-move-first-child-side-unique-alone-unreaddable-mysql"),
                        Expect("plan-child-side-key-drop-unique-alone-oracle"),
                        .. childSide,
                    ]
                ),
                InWith("key-head", Expect("plan-child-side-key-drop-unique-alone-oracle")),
                InWith(
                    "key-middle",
                    Expect("plan-child-side-key-drop-unique-fk-column-in-middle-oracle")
                ),
            ],
            []
        );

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
            .. M5SyncEngineItems,
            .. M6EditModelItems,
            .. M6ApiA1EditModelItems,
            .. EditModelParentReferenceItems,
            .. EditModelRingItems,
            .. EditModelSavedRowsItems,
            .. M6OpenApiItems,
            .. OpenApiDualVersionItems,
            .. M6IncludeItems,
            .. M6ApiA1NavigationItems,
            .. M6SyncEngineItems,
            .. M6EfCoreItems,
            .. SelfReferenceWriteItems,
            .. RawSqlItems,
            .. ColumnValueItems,
        ];

    /// <summary>生 SQL の引数と結果の項目（区切り「生 SQL と値の読み書き」）</summary>
    private static IEnumerable<BranchAxisItem> RawSqlItems =>
        [
            RawSqlAnswerOnly(
                "m7-cb1-oracle-bind-by-name",
                "7 回目の効果測定の 7CB1：生 SQL の引数を ODP.NET の既定（位置で結ぶ）のまま渡していたので、Oracle だけ、宣言の順が SQL に現れる順と違うと値が入れ替わり、現れない引数と 2 回現れる名前で断られていた。OracleCommand なら名前で結び、SQL に現れる引数だけを渡すように直した",
                ["EfCoreOracle"],
                "名前の結び方を切り替えるのは OracleCommand だけで、ほかのドライバは既定で名前で結び、余分な引数を断らない（対照の行 arguments-* が同じ入力を流す）",
                AxisAnswer.Cross("entry", In(RawSqlEntries), []),
                AxisAnswer.Cross(
                    "argument-use",
                    In("reversed", "repeated", "unused", "list", "empty-list", "name-collision"),
                    []
                ),
                AxisAnswer.Cross(
                    "argument-value",
                    In(
                        "value",
                        "null-scalar",
                        "null-binary",
                        "null-value-object",
                        "null-list-element"
                    ),
                    RawSqlOut(
                        "結ぶ相手は引数の名前だけで決まり、値の大きさを読まない",
                        "ulong-beyond-long",
                        "ulong-within-long"
                    )
                ),
                AxisAnswer.Cross(
                    "member-shape",
                    In("plain", "hidden-argument", "overridden-argument"),
                    RawSqlOut(
                        "射影の型は結果の読み取りの側で、引数の結び方を通らない",
                        "hidden-projection",
                        "read-only-hiding"
                    )
                )
            ),
            RawSqlAnswerOnly(
                "m7-cb4-oracle-colon-marker",
                "7 回目の効果測定の 7CB4：一覧の引数の展開と使われた名前の判定が @ の目印だけを読み、Oracle の :名前 の一覧を展開しなかった。Oracle だけ :名前 を読み、文字列・q の引用・引用識別子・コメントの中は読まない（@ は DB リンクなので読まない）",
                ["EfCoreOracle"],
                "目印に : を使うドライバは OracleCommand だけで、ほかの方言の目印 @ の読み方は変えていない（コマンドの形の行 *-list-expands-with-at-marker が対照）",
                AxisAnswer.Irrelevant(
                    "entry",
                    "目印を読むのはどの口も通る RawSqlMapper の 1 か所で、口ごとの分岐は無い",
                    RawSqlWholeScope
                ),
                AxisAnswer.Cross(
                    "argument-use",
                    [
                        new("list", [RawCommand("oracle-literals-and-comments-are-kept")]),
                        .. In("reversed", "repeated", "unused", "empty-list", "name-collision"),
                    ],
                    []
                ),
                AxisAnswer.Cross(
                    "argument-value",
                    In("value", "null-list-element"),
                    RawSqlOut(
                        "目印の読み方は SQL の文と、値が一覧かどうかだけを読み、単一の値の中身を読まない",
                        "null-scalar",
                        "null-binary",
                        "null-value-object",
                        "ulong-beyond-long",
                        "ulong-within-long"
                    )
                ),
                AxisAnswer.Irrelevant(
                    "member-shape",
                    "目印は選んだ後のプロパティの名前とだけ比べ、どの型が宣言したかを読まない",
                    RawSqlWholeScope
                )
            ),
            RawSqlAnswerOnly(
                "m7-cb5-sqlserver-null-binary",
                "7 回目の効果測定の 7CB5：SQL Server の生 SQL に byte[] の null を渡すと、型の無い null が nvarchar で送られ、varbinary の列への書き込みが暗黙の変換で断られていた。宣言した型が byte[]（値オブジェクトの中身・一覧の要素も）の null は varbinary(max) で送るように直した",
                ["AdoSqlServer", "EfCoreSqlServer"],
                "型の無い null を nvarchar で送るのは SqlClient だけで、ほかのドライバはバイト列の列へ型の無い null を書ける（対照の行 null-binary-argument が同じ入力を流す）",
                AxisAnswer.Irrelevant(
                    "entry",
                    "null の型を付けるのはどの口も通る RawSqlMapper の 1 か所で、口ごとの分岐は無い",
                    RawSqlWholeScope
                ),
                AxisAnswer.Cross(
                    "argument-use",
                    In("reversed", "list"),
                    RawSqlOut(
                        "null の型は引数の宣言の型だけで決まり、SQL に何回現れるか・現れるかを読まない",
                        "repeated",
                        "unused",
                        "empty-list",
                        "name-collision"
                    )
                ),
                AxisAnswer.Cross(
                    "argument-value",
                    In(
                        "value",
                        "null-scalar",
                        "null-binary",
                        "null-value-object",
                        "null-list-element",
                        "ulong-beyond-long"
                    ),
                    RawSqlOut(
                        "null でない値は型を付け直す腕を通らず、long に入る ulong は decimal で送る（ulong-beyond-long と同じ腕）",
                        "ulong-within-long"
                    )
                ),
                AxisAnswer.Irrelevant(
                    "member-shape",
                    "型は選んだ後のプロパティの宣言の型で決まり、どの型が宣言したかを読まない",
                    RawSqlWholeScope
                )
            ),
            RawSqlAnswerOnly(
                "m7-cb8-hidden-member",
                "7 回目の効果測定の 7CB8：引数と射影の型が基底のプロパティを型を変えて隠す（new）と、同じ名前が 2 つ取れて、引数は同じ名前のパラメータが 2 つになり、射影は基底の側へ書いて派生の側が空のままだった。読める／書けるものに絞ってから、最も派生した型の宣言だけを使うように直した",
                RawSqlTargets,
                null,
                AxisAnswer.Irrelevant(
                    "entry",
                    "引数のプロパティの一覧はどの口も同じ GetBindableProperties から取り、射影の側は射影の口だけが通る",
                    RawSqlWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "argument-use",
                    "プロパティを選ぶのは SQL を読む前で、SQL に現れる形を読まない",
                    RawSqlWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "argument-value",
                    "プロパティは型の宣言だけで選び、値を読まない",
                    RawSqlWholeScope
                ),
                AxisAnswer.Cross(
                    "member-shape",
                    In(
                        "plain",
                        "hidden-argument",
                        "overridden-argument",
                        "hidden-projection",
                        "read-only-hiding"
                    ),
                    []
                )
            ),
            RawSqlAnswerOnly(
                "m7-cb9-sqlite-ulong-beyond-long",
                "7 回目の効果測定の 7CB9：SQLite の生 SQL に long を超える ulong を渡すと、ドライバが同じビットの負の整数で送り、比べる条件が黙って違う答えになっていた。値と逃げ道を書いた NotSupportedException で断るように直した",
                ["AdoSqlite", "EfCoreSqlite"],
                "ulong を同じビットの long で送るのは Microsoft.Data.Sqlite だけで、SQL Server は decimal、MySQL はそのまま送る（コマンドの形の行 sqlserver-ulong-beyond-long-is-decimal・mysql-ulong-beyond-long-is-sent-as-is が対照）",
                AxisAnswer.Irrelevant(
                    "entry",
                    "ulong を断るのはどの口も通る RawSqlMapper の 1 か所で、口ごとの分岐は無い",
                    RawSqlWholeScope
                ),
                AxisAnswer.Cross(
                    "argument-use",
                    In("reversed", "list"),
                    RawSqlOut(
                        "断るかは値だけで決まり、SQL に何回現れるか・現れるかを読まない",
                        "repeated",
                        "unused",
                        "empty-list",
                        "name-collision"
                    )
                ),
                AxisAnswer.Cross(
                    "argument-value",
                    In("ulong-beyond-long", "ulong-within-long"),
                    RawSqlOut(
                        "元の型が ulong の値だけが腕に入り、null とほかの型の値は入らない",
                        "value",
                        "null-scalar",
                        "null-binary",
                        "null-value-object",
                        "null-list-element"
                    )
                ),
                AxisAnswer.Irrelevant(
                    "member-shape",
                    "断るかは選んだ後のプロパティの値だけで決まり、どの型が宣言したかを読まない",
                    RawSqlWholeScope
                )
            ),
        ];

    /// <summary>列の値の読み書きの項目（区切り「生 SQL と値の読み書き」）</summary>
    private static IEnumerable<BranchAxisItem> ColumnValueItems =>
        [
            RawSqlAnswerOnly(
                "m7-sm1-sqlite-ulong-column",
                "7 回目の効果測定の 7SM1：SQLite の ulong の列に long を超える値を保存すると、ドライバが同じビットの負の long で書き、読み戻しの変換が範囲の外として断るので、その行を二度と読めなかった。エンティティの列と主キーの一覧の読み戻しで、同じビットの ulong に戻すように直した（射影と単一値は、列か式かが分からないので断るまま）",
                ["AdoSqlite", "EfCoreSqlite"],
                "ulong を同じビットの long で書くのは Microsoft.Data.Sqlite だけで、ほかのドライバの ulong の列は符号なしか decimal で返る",
                [
                    AxisAnswer.Cross(
                        "entry",
                        In("entity", "projection", "scalar"),
                        RawSqlOut(
                            "Repository の口はエンティティの取得と同じ行の読み取りで、実行と保存のフックは行を読まない",
                            "execute",
                            "repository",
                            "save-hook"
                        )
                    ),
                    AxisAnswer.Cross(
                        "column-value",
                        In("ulong-within-long", "ulong-beyond-long", "computed-number", "null"),
                        RawSqlOut(
                            "戻すのは負の long を読んだ ulong の列だけで、ほかの型の列は腕に入らない",
                            "decimal-within-15-digits",
                            "decimal-beyond-15-digits",
                            "ascii-text",
                            "non-ascii-text",
                            "non-ascii-text-over-4000"
                        )
                    ),
                    AxisAnswer.Irrelevant(
                        "result-column",
                        "戻すのは列を選んだ後の値で、列の名前を読まない",
                        RawSqlWholeScope
                    ),
                    .. NoRawSqlArguments("読み戻しの変換だけを直し、引数の結び方を通らない"),
                ]
            ),
            RawSqlAnswerOnly(
                "m7-sm2-sqlite-decimal-digits",
                "7 回目の効果測定の 7SM2：SQLite の decimal の列を、GetById と GetAll はドライバの GetDecimal（17 桁）で、値オブジェクトありの Query・Include と生 SQL のエンティティ取得は double からの変換（15 桁に丸める）で読み、同じ行の値が口ごとに違った。Query・Include は同じ行の読み取りへ揃え、生 SQL のエンティティの列は GetDecimal で読むように直した（射影と単一値は 15 桁に丸めるまま）",
                ["AdoSqlite", "EfCoreSqlite"],
                "decimal の列を double で返すのは Microsoft.Data.Sqlite だけで、ほかのドライバは decimal の列を decimal で返す",
                [
                    AxisAnswer.Cross(
                        "entry",
                        In("entity", "projection", "scalar"),
                        RawSqlOut(
                            "Repository の口はエンティティの取得と同じ行の読み取りで、実行と保存のフックは行を読まない",
                            "execute",
                            "repository",
                            "save-hook"
                        )
                    ),
                    AxisAnswer.Cross(
                        "column-value",
                        In(
                            "decimal-within-15-digits",
                            "decimal-beyond-15-digits",
                            "computed-number",
                            "null"
                        ),
                        RawSqlOut(
                            "GetDecimal で読むのは double を読んだ decimal の列だけで、ほかの型の列は腕に入らない",
                            "ulong-within-long",
                            "ulong-beyond-long",
                            "ascii-text",
                            "non-ascii-text",
                            "non-ascii-text-over-4000"
                        )
                    ),
                    AxisAnswer.Irrelevant(
                        "result-column",
                        "読み直すのは列を選んだ後の値で、列の名前を読まない",
                        RawSqlWholeScope
                    ),
                    .. NoRawSqlArguments("読み戻しの変換だけを直し、引数の結び方を通らない"),
                ]
            ),
            AnswerOnly(
                "m7-sm3-sqlserver-code-page-text",
                "7 回目の効果測定の 7SM3：QuickER 版の SQL Server は varchar・char・text の列の値をクライアントのコードページで送るので、日本語や UTF-8 の照合順序の列が表せる文字も、サーバーに届く前に ? へ置き換わって保存され、その文字のキーで引けなかった。ASCII の外の文字を含む値だけ nvarchar で送り、4,000 字を超えるなら nvarchar(max) にするように直した（書き込みとキーの条件。ASCII だけの値は列の型のまま）",
                RawSql,
                ["AdoSqlServer"],
                [
                    new(
                        "EfCoreSqlServer",
                        LevelReason.Pending(
                            EfCoreTriggerSlice,
                            "EF Core の SQL Server のプロバイダも Unicode でない列の値を SaveChanges で varchar として送り、同じ文字が ? になる。QuickER 版を先に直し、EF Core 版は docs で知らせる"
                        )
                    ),
                    .. RawSqlTargets
                        .Except(["AdoSqlServer", "EfCoreSqlServer"])
                        .Select(target => new RangeExclusion(
                            target,
                            Accept(
                                    "文字列をクライアントのコードページで送るのは SqlClient の varchar・char・text のパラメータだけで、ほかのドライバは Unicode で送る"
                                )
                                .Within(RawSqlWholeScope)
                        )),
                ],
                [
                    AxisAnswer.Irrelevant(
                        "entry",
                        "直したのは生成の書き込みとキーの条件のパラメータで、利用者の書いた SQL の文字列の引数は前から nvarchar で送る",
                        RawSqlWholeScope
                    ),
                    AxisAnswer.Cross(
                        "column-value",
                        In("ascii-text", "non-ascii-text", "non-ascii-text-over-4000"),
                        RawSqlOut(
                            "型を替えるのは varchar・char・text の列の文字列だけで、数の列と NULL は列の型のまま送る（NULL の対照は行 varchar-null）",
                            "ulong-within-long",
                            "ulong-beyond-long",
                            "decimal-within-15-digits",
                            "decimal-beyond-15-digits",
                            "computed-number",
                            "null"
                        )
                    ),
                    AxisAnswer.Irrelevant(
                        "result-column",
                        "書き込みとキーの条件のパラメータだけを直し、結果の列を読まない",
                        RawSqlWholeScope
                    ),
                    .. NoRawSqlArguments(
                        "直したのは列の値のパラメータで、利用者の書いた SQL の引数の結び方を通らない"
                    ),
                    AxisAnswer.Range("backend"),
                ]
            ),
            RawSqlAnswerOnly(
                "m7-sm9-duplicate-column",
                "7 回目の効果測定の 7SM9：生 SQL の結果に同じ名前の列が 2 つあると、エンティティの列はドライバの GetOrdinal に任せて、方言ごとに先の列・後の列・例外に割れ、射影は後の列で上書きしていた。どちらも、綴りの同じ先の列を採り、無ければ大文字小文字だけ違う先の列を採るように直した",
                RawSqlTargets,
                null,
                [
                    AxisAnswer.Cross(
                        "entry",
                        In("entity", "projection"),
                        RawSqlOut(
                            "単一値は最初の列だけを読み、Repository の口はエンティティの取得と同じ行の読み取りで、実行と保存のフックは結果を読まない",
                            "scalar",
                            "execute",
                            "repository",
                            "save-hook"
                        )
                    ),
                    AxisAnswer.Cross(
                        "result-column",
                        In("same-spelling-twice", "exact-after-case-variant", "case-variants-only"),
                        []
                    ),
                    AxisAnswer.Irrelevant(
                        "column-value",
                        "列は名前だけで選び、値を読まない",
                        RawSqlWholeScope
                    ),
                    .. NoRawSqlArguments("結果の列の選び方だけを直し、引数の結び方を通らない"),
                ]
            ),
        ];

    /// <summary>生 SQL の口の軸の水準の全部</summary>
    private static string[] RawSqlEntries =>
        ["entity", "projection", "scalar", "execute", "repository", "save-hook"];

    /// <summary>生 SQL の領域の答えだけの項目（範囲に入れない実装先はどれも同じ理由）</summary>
    /// <param name="id">項目の Id</param>
    /// <param name="finding">指摘の文</param>
    /// <param name="range">照らす実装先</param>
    /// <param name="outside">範囲に入れない理由（範囲が全部のときは null）</param>
    /// <param name="answers">実装先の軸を除く軸の答え</param>
    private static BranchAxisItem RawSqlAnswerOnly(
        string id,
        string finding,
        string[] range,
        string? outside,
        params AxisAnswer[] answers
    ) =>
        AnswerOnly(
            id,
            finding,
            RawSql,
            range,
            [
                .. RawSqlTargets
                    .Except(range)
                    .Select(target => new RangeExclusion(
                        target,
                        Accept(outside!).Within(RawSqlWholeScope),
                        "tests/QuickER.Tests.Integration/GeneratedRuntime/runtime-matrix.md「`RawSqlBinding`」"
                    )),
            ],
            [
                .. answers,
                .. RawSqlArgumentDefaults.Where(answer =>
                    answers.All(given => given.Axis != answer.Axis)
                ),
                AxisAnswer.Range("backend"),
            ]
        );

    /// <summary>引数だけを直した項目の、結果の列と列の値の軸の答え（項目が自分で答えた軸には当てない）</summary>
    private static AxisAnswer[] RawSqlArgumentDefaults =>
        [
            AxisAnswer.Irrelevant(
                "result-column",
                "直したのは引数か射影のプロパティの選び方で、結果の列の名前の引き方を通らない",
                RawSqlWholeScope
            ),
            AxisAnswer.Irrelevant(
                "column-value",
                "直したのは利用者の書いた SQL へ渡す引数か射影のプロパティの選び方で、列の値の読み書きを通らない",
                RawSqlWholeScope
            ),
        ];

    /// <summary>引数を持たない直しの、引数の軸 3 つの答え</summary>
    /// <param name="reason">引数の軸に関係ない理由</param>
    private static AxisAnswer[] NoRawSqlArguments(string reason) =>
        [
            AxisAnswer.Irrelevant("argument-use", reason, RawSqlWholeScope),
            AxisAnswer.Irrelevant("argument-value", reason, RawSqlWholeScope),
            AxisAnswer.Irrelevant("member-shape", reason, RawSqlWholeScope),
        ];

    /// <summary>照らす先：SQLite の列の端の値の行</summary>
    private static LevelTarget EdgeRowTarget(string rowId) =>
        LevelTarget.Row(SqliteColumnEdge, rowId);

    /// <summary>照らす先：SQL Server の文字列の列の値を送るパラメータの型の行</summary>
    private static LevelTarget TextParameterTarget(string rowId) =>
        LevelTarget.Row(SqlServerTextParameter, rowId);

    /// <summary>照らす先：SQL Server の照合順序ごとの文字列の書き込みの行</summary>
    private static LevelTarget CodePageTarget(string rowId) =>
        LevelTarget.Row(SqlServerCodePageText, rowId);

    /// <summary>生 SQL の領域の全体で確かめた、事実で入れない水準</summary>
    /// <param name="reason">入れない理由</param>
    /// <param name="levels">水準の Id</param>
    private static IReadOnlyList<LevelExclusion> RawSqlOut(string reason, params string[] levels) =>
        [.. OutEach(Accept(reason).Within(RawSqlWholeScope), levels)];

    /// <summary>照らす先：生 SQL の引数と結果の行</summary>
    private static LevelTarget RawRow(string rowId) => LevelTarget.Row(RawSqlRows, rowId);

    /// <summary>照らす先：生 SQL のコマンドの形の行</summary>
    private static LevelTarget RawCommand(string rowId) => LevelTarget.Row(RawSqlCommands, rowId);

    /// <summary>自分自身を指す行の書き込みの項目（区切り「生成コードの小さな直し」）</summary>
    private static IEnumerable<BranchAxisItem> SelfReferenceWriteItems =>
        [
            AnswerOnly(
                "own-alternate-key-reference",
                "EF Core 版は変わった代替キーを SaveChanges の前に自分の UPDATE で書くので、自己参照の外部キーが自分の代替キーを指す行では、その UPDATE の時点で外部キーが無くなった値を指して断られた（1 つの UPDATE で書く QuickER 版は通す）。同じ UPDATE で外部キーも古いキーから外し、その間の値を列の形で選ぶ（腕：外部キーが 1 本の列は新しいキー・別の外部キーも使う列は NULL・その列が NOT NULL か一意なら保存する値・保存する値が古いキーのままなら外さない・外部キーの列自身も代替キーなら保存する値だけを書く・ほかの表の代替キーと自分の主キーを参照する外部キーは対象にしない）。残る差は、保存する値を先に書く列が同じ保存で挿入する行を指す形で、EF Core 版だけが断る（docs の EF Core モード）",
                EfCore,
                [.. EfCoreTargets],
                [],
                AxisAnswer.Cross(
                    "graph-save",
                    In(),
                    [
                        Out(
                            "alternate-key-change",
                            BackendParityPending(
                                "直した腕と残る差は、シナリオ own-key-*（表 anchors。外部キーの列の形 7 つ × 前に指していた行 × 書いた後に指す行 × UpdateAsync・グラフ保存）が流す"
                            )
                        ),
                        Out(
                            "insert",
                            BackendParityPending(
                                "同じ保存で挿入する行を指す形は、シナリオ own-key-*-to-new-row-save-many が流す（共有の列が NOT NULL か一意の 2 形は EF Core 版だけが断ることを固定する）"
                            )
                        ),
                        Out(
                            "update",
                            BackendParityPending(
                                "代替キーを変えない更新は外部キーを外す腕に入らない。自分を指す行のほかの列の更新は、シナリオ self-reference-own-row-* が流す"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                    "外部キーを外す腕は、更新の登録の行の変わった代替キーがあるときだけ走り、削除する行は通らない"
                                )
                                .Within(EfCoreWholeScope),
                            "delete"
                        ),
                        .. OutEach(
                            BackendParityPending(
                                "外部キーの保存する値は変更検出とフックの後の Entry の今の値で読み、誰が決めたかを読まない。自分の代替キーを指す行の外部キーかキーを、fix-up かフックが決める行は無い"
                            ),
                            "navigation-fixup",
                            "hook-assigned-key"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "context-lease",
                    "代替キーの UPDATE へ足す外部キーの列はモデルと保存先の値と今の値だけで決まり、文脈・接続をどう借りたかを読まない",
                    EfCoreWholeScope
                ),
                AxisAnswer.Cross(
                    "relationship-shape",
                    In(),
                    [
                        Out(
                            "self-reference",
                            BackendParityPending(
                                "直した腕は、anchors の自己参照の 1:N（near_code・home_code・link_code・base_code・tail_code）のシナリオ own-key-* が流す"
                            )
                        ),
                        Out(
                            "one-to-one",
                            BackendParityPending(
                                "1:1（一意な外部キー）の自己参照は、anchors の solo_code（別の外部キーも使う一意な列）と pair_code（代替キーでもある列）のシナリオ own-key-solo-*・own-key-pair-* が流す。別の表への 1:1 は、参照先の表が自分の表の外部キーだけを対象にするので、外部キーを外す腕を通らない"
                            )
                        ),
                        Out(
                            "two-fks-same-pair",
                            BackendParityPending(
                                "同じ表を指す外部キー 7 本は anchors が持ち、own-key-* の行 2 は pair_code と、軸の列のもう 1 本を同時に自分へ向ける（pair_code は代替キーでもある列）。代替キーでない 2 本を同時に自分へ向ける行は無い"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                    "外部キーを外す腕は、参照先の表が自分の表の外部キーだけを対象にし、別の表への関係は通らない"
                                )
                                .Within(EfCoreWholeScope),
                            "one-to-many"
                        ),
                    ]
                ),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "remote-row-request-self-child",
                "1 行だけを扱う 4 つの口（Insert・Update・CheckUniqueness・CheckReferences）の要求が子の一覧も運び、自分自身を子に持つ自己参照の行では一覧の要素が null になって、説明書のスキーマに合わなかった。4 つの口はナビゲーションを書かない設定（RemoteJson.RowOnly）で要求を書く（腕：4 つの口それぞれ・子を運ぶグラフ保存）",
                OpenApi,
                [OpenApiTarget],
                [],
                AxisAnswer.Irrelevant(
                    "scalar-type",
                    "要求の設定はナビゲーションのプロパティを外すかだけを決め、列の型を読まない",
                    OpenApiWholeScope
                ),
                AxisAnswer.Cross(
                    "operation-kind",
                    In(),
                    [
                        Out(
                            "crud",
                            BackendParityPending(
                                "直した腕は、シナリオ self-reference-filled-*（挿入・更新・一意と参照の照会 × 子のコレクションの形）が、実装先 Remote の通信の照合で流す"
                            )
                        ),
                        Out(
                            "save",
                            BackendParityPending(
                                "子を運ぶ腕は、注文と明細のグラフ保存のシナリオが流す。自分の下に自分を持つグラフの保存は、本文の写し（RemoteEntityGraph.ToSend）をシナリオ ring-* が流す"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                    "名前付きクエリの要求は引数だけを、バイナリの転送はバイト列だけを運び、エンティティを運ばない"
                                )
                                .Within(OpenApiWholeScope),
                            "named-query",
                            "binary-transfer"
                        ),
                    ]
                )
            ),
        ];

    // ---- 答えだけの項目：6 回目の効果測定の EF Core（区切り「6 回目の修正：EF Core」）。照らす先は DB に接続しない
    // HeldBackOwnershipRows（ドライバ × 作り方 × 貸し出しの形）----

    /// <summary>6 回目の効果測定の EF Core の項目</summary>
    private static IEnumerable<BranchAxisItem> M6EfCoreItems =>
        [
            AnswerOnly(
                "m6-held-back-own-connection",
                "6 回目の効果測定の 6HB2：削除する行の代替キーを取る保存の 2 つめの文脈（HeldBackContext）は、戻すときに元の接続の出どころで腕を分け、文脈が持つ接続を EF Core が破棄したかを Component.Disposed で見ていた。Npgsql と ODP.NET は破棄で Disposed を鳴らさないので、プールするファクトリの次の貸し出しが破棄済みの接続で ObjectDisposedException になり、渡した接続を文脈に持たせる形（contextOwnsConnection: true）は 5 つのドライバとも破棄されたまま戻っていた。接続のインターセプター HeldBackConnectionInterceptor（AddGeneratedEfCoreRepositories が足す）が、差し替えの間だけその文脈の接続の破棄を止めて EF Core が破棄を頼んだか（＝持ち主か）を返し、元の接続そのものを元の持ち主で戻す。インターセプターが無い構成は今の腕のまま（docs の既知の制限。腕：インターセプターがある文脈・無い文脈・同じ接続を渡すファクトリ）",
                EfCore,
                [.. EfCoreTargets],
                [],
                AxisAnswer.Irrelevant(
                    "graph-save",
                    "接続の戻し方は 2 つめの文脈を作るときと戻すときの 1 か所で、その文脈が書く保存の手（挿入・更新・削除・付け替え・代替キー・フックのキー）を読まない",
                    EfCoreWholeScope
                ),
                AxisAnswer.Cross(
                    "context-lease",
                    In("pooled-context-factory", "user-connection"),
                    [
                        Out(
                            "execution-strategy-retry",
                            Accept(
                                    "やり直しの試行は試行ごとに 2 つめの文脈を借りて戻す（HeldBackContextAsync は実行戦略の ExecuteAsync の中で呼ぶ）ので、戻した後に同じファクトリから借り直す形は、プールの行の次の貸し出しと続けて 2 回の保存の行（同じ文脈をもう一度差し替える）と同じ腕を通る"
                                )
                                .Within(EfCoreWholeScope)
                        ),
                        Out(
                            "user-transaction",
                            Accept(
                                    "戻し方はトランザクションを UseTransaction(null) で外してから接続の持ち主だけを読み、どのトランザクションに参加していたかで分岐しない"
                                )
                                .Within(EfCoreWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "relationship-shape",
                    "接続の戻し方は文脈と接続だけを読み、保存する行の関係の形を読まない",
                    EfCoreWholeScope
                ),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "m6-own-write-excluded-blob",
                "6 回目の効果測定の 6S2H15：EF Core 版 Repository の変わった代替キーを自分で書く段（WriteOwnColumnsAsync）は、書く行を今の State == Modified で選んでいた。リモートのサーバーでは除外した無制限バイナリ列を持つ行が KeepStoredUnboundedBinaries で Unchanged へ落ちるので、保存のやり直し（同じ保存のほかの行が消えていて insertWhenUpdateMissing で挿入へ切り替える試行）でその行の代替キーを書かず、子の行が新しい代替キーを参照できずに保存が断られた。書く行を登録（TrackedOperation の Update）で選ぶ（WritesOwnColumns(TrackedOperation)。腕：登録が Update の行・それ以外の登録・リモートの要求の中と外）。消えた行を挿入へ切り替えるか（ResolveConcurrencyFailureAsync）も同じ登録の判定（UpdatesRow）で決める（腕：Modified の行・前の試行で Unchanged へ落ちた行・削除・もう挿入へ切り替えた行・insertWhenUpdateMissing なし）",
                EfCore,
                [.. EfCoreTargets],
                [],
                AxisAnswer.Cross(
                    "graph-save",
                    In(),
                    [
                        Out(
                            "alternate-key-change",
                            BackendParityPending(
                                "直した腕は、ConcurrencyFixture の表 manuals（代替キー code と除外した無制限バイナリ列 body を持ち、子 manual_pages が code を参照する）の SQL Server の own-write-alternate-key-and-excluded-blob-* のケース（子の行が消えた own-write-alternate-key-and-excluded-blob-child-gone-* と、試行の間に親の行も消えた own-write-alternate-key-and-excluded-blob-gone-between-attempts-*、試行の間に同じ保存が削除する行が消えた own-write-*-deleted-gone-between-attempts-* を含む）が、リモートの EF Core と QuickER 版のサーバーで流す"
                            )
                        ),
                        Out(
                            "update",
                            BackendParityPending(
                                "登録が Update の行を書く腕は、SQL Server の own-write-* のケースが単発の更新とグラフ保存の経路で流す"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                    "自分で書く行は登録が Update の行だけで（WritesOwnColumns(TrackedOperation) が Operation を見る）、挿入・削除の登録、フックが決めたキーの新しい行の登録は選ばない。fix-up は登録の種類を変えない"
                                )
                                .Within(EfCoreWholeScope),
                            "insert",
                            "delete",
                            "navigation-fixup",
                            "hook-assigned-key"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "context-lease",
                    "書く行の選び方は保存の文脈の登録の一覧だけを読み、文脈・接続をどう借りたかを読まない",
                    EfCoreWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "relationship-shape",
                    "書く行の選び方は行の登録と表の代替キー・書く列だけを読み、表どうしの関係の形を読まない",
                    EfCoreWholeScope
                ),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "m6-fixup-consistent-graph",
                "6 回目の効果測定の 6S2H20：EF Core 版のグラフ保存の登録（TrackNode・TrackDeletedNode）は、子を親のコレクションから登録のたびにたどっていた。外部キーとナビゲーションが食い違わないグラフでも、片方の親のコレクションだけに置いた子や自己参照の外部キーが 2 本ある子では、先の登録の fix-up が別の親のコレクションへ子を書き足し、Save フックの回数と順が QuickER 版と割れた。子の並びを登録の前に写し（NavigationSnapshot.ChildrenOf）、登録の fix-up より前の並びでたどる（腕：保存する子・削除する子・写しの無い親）",
                EfCore,
                [.. EfCoreTargets],
                [],
                AxisAnswer.Cross(
                    "graph-save",
                    In(),
                    [
                        Out(
                            "navigation-fixup",
                            BackendParityPending(
                                "直した腕は、生成器のグラフの形 ContactOtherParent・ContactSameParentTwice・ReferrerHeld（網羅の行で必須）と employees の self-reference-* のシナリオが流す"
                            )
                        ),
                        .. OutEach(
                            BackendParityPending(
                                "子の並びの写しは保存の手に依らずどの行の登録でも先に取るので、挿入・更新・削除・代替キー・フックのキーの行も同じ腕を通る。その行は生成器の保存の手とシナリオが流す"
                            ),
                            "insert",
                            "update",
                            "delete",
                            "alternate-key-change",
                            "hook-assigned-key"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "context-lease",
                    "子の並びの写しは登録の前にメモリのグラフから取り、文脈・接続をどう借りたかを読まない",
                    EfCoreWholeScope
                ),
                AxisAnswer.Cross(
                    "relationship-shape",
                    In(),
                    [
                        Out(
                            "two-fks-same-pair",
                            BackendParityPending(
                                "同じ親と子を結ぶ複数の外部キーは、contacts から customers への 3 本の外部キー（グラフの形 ContactOtherParent・ContactSameParentTwice）と employees の manager・mentor のシナリオが流す"
                            )
                        ),
                        Out(
                            "self-reference",
                            BackendParityPending(
                                "自己参照は、customers の referrer（グラフの形 ReferrerHeld）と employees の self-reference-* のシナリオが流す"
                            )
                        ),
                        Out(
                            "one-to-many",
                            BackendParityPending(
                                "1:N は、customers・orders・order_lines の生成器の手とシナリオが流す"
                            )
                        ),
                        Out(
                            "one-to-one",
                            BackendParityPending(
                                "BackendParity の図の 1:1 は employees の自己参照の successor だけで、別の表どうしの 1:1 のグラフ保存を流す行は無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "m6-update-takes-released-unique",
                "4 回目の効果測定の 4HB4：EF Core 版のグラフ保存は、同じ保存の更新する行が、先に渡した更新する行の手放す一意な値（customers.name）を取る形を、EF Core の SaveChanges の並びのまま書き、一意制約に断られた（作らない形 update-takes-unique-value-released-by-earlier-update の Pending）。SaveChanges の前に、一意な値を取る更新の行を手放す行の後へ並べて書く（AdoptReleasedUniqueValuesAsync。腕：値を取る更新・削除する行の値を取る更新の既存の腕・取り合わない更新）",
                EfCore,
                [.. EfCoreTargets],
                [],
                AxisAnswer.Cross(
                    "graph-save",
                    In(),
                    [
                        Out(
                            "update",
                            BackendParityPending(
                                "直した腕は、生成器のグラフの形 TakesReleasedName と、シナリオ graph-updated-rows-take-unique-values-released-in-chain-against-keys が流す"
                            )
                        ),
                        Out(
                            "delete",
                            BackendParityPending(
                                "削除する行の手放す値を取る更新（隣の既存の腕）は、alternate-key-taken-from-deleted-* のシナリオが流す"
                            )
                        ),
                        Out(
                            "alternate-key-change",
                            BackendParityPending(
                                "代替キーの値の受け渡しは、alternate-key-taken-by-update・alternate-key-swap-* のシナリオが流す"
                            )
                        ),
                        Out(
                            "insert",
                            BackendParityPending(
                                "更新する行の手放す値を新しい行が取る形は、alternate-key-new-takes-released-* のシナリオが流す"
                            )
                        ),
                        Out(
                            "hook-assigned-key",
                            BackendParityPending(
                                "Before のフックが書き換える一意な値は、h1-hook-rewrites-alternate-key・h1-hook-rewrites-referenced-alternate-key のシナリオが流す"
                            )
                        ),
                        Out(
                            "navigation-fixup",
                            Accept(
                                    "並べ替えは同じ表の更新する行の一意な値の今の値と DB の値だけを読み、ナビゲーションと外部キーの付け替えを読まない"
                                )
                                .Within(EfCoreWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "context-lease",
                    "並べ替えは保存の文脈の SaveChanges の中で行い、文脈・接続をどう借りたかを読まない（実行戦略のやり直しでは試行ごとに並べ直す）",
                    EfCoreWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "relationship-shape",
                    "一意な値の受け渡しは同じ表の行どうしの並びで、表どうしの関係の形を読まない",
                    EfCoreWholeScope
                ),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "m6-force-delete-alternate-key-changed",
                "4 回目の効果測定の 4HB2：EF Core 版の ForceOverwrite の保存は、行が消えたかを確かめた行（IsRowGoneAsync）の元の値を DB の値で置き換えていた。他者が代替キー code を変えた行を削除すると、元の値のキーの列まで DB の値になり、削除の文が別の行を指すか断られた（作らない形 force-overwrite-delete-of-row-whose-alternate-key-changed の Pending）。削除の行はキーの列を除いた値だけを DB の値に採る（AdoptStoredValuesOfDeletion。腕：削除の行・削除でない行・キーの列とキーでない列）",
                EfCore,
                [.. EfCoreTargets],
                [],
                AxisAnswer.Cross(
                    "graph-save",
                    In(),
                    [
                        .. OutEach(
                            BackendParityPending(
                                "直した腕は、シナリオ alternate-key-code-stale-force-overwrite-graph-delete・alternate-key-stale-force-overwrite-graph-delete と、他者が code を変える他者の変更の水準が流す"
                            ),
                            "delete",
                            "alternate-key-change"
                        ),
                        Out(
                            "update",
                            BackendParityPending(
                                "削除でない行（今までどおり DB の値を全部採る腕）は、シナリオ alternate-key-code-stale-force-overwrite-update・alternate-key-stale-force-overwrite-graph-save が流す"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                    "行が消えたかの確かめは ForceOverwrite の更新・削除の登録の行だけを読み、挿入とフックが決めたキーの新しい行・fix-up の付け替えはこの腕を通らない"
                                )
                                .Within(EfCoreWholeScope),
                            "insert",
                            "navigation-fixup",
                            "hook-assigned-key"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "context-lease",
                    "元の値の採り方は行の登録と DB から読んだ値だけを読み、文脈・接続をどう借りたかを読まない",
                    EfCoreWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "relationship-shape",
                    "元の値の採り方は 1 つの行のキーの列とキーでない列を分けるだけで、表どうしの関係の形を読まない",
                    EfCoreWholeScope
                ),
                AxisAnswer.Range("backend")
            ),
            // ナビゲーションの形の領域の最初の項目（同じ区切り「6 回目の修正：EF Core」の直し）
            AnswerOnly(
                "m6-self-one-to-one",
                "6 回目の効果測定の 6S2H01：生成 DbContext の 1:1 の構成は、自己参照の 1:1 でも HasOne(親側のナビゲーション).WithOne(子側) と別の表の 1:1 の向きで書き、EF Core がどちらを依存側とみなすかが逆になって、Include の読み取りと保存のナビゲーションが QuickER 版と割れた。自己参照の 1:1 は HasOne<自分>().WithOne(生成したナビゲーション).HasForeignKey<自分>(外部キー) と向きを明示する（生成モデルの IsSelfReference。腕：自己参照の 1:1・別の表の 1:1・1:N）",
                Navigation,
                RuntimeTargets,
                [],
                AxisAnswer.Cross(
                    "relationship-shape",
                    In(),
                    [
                        Out(
                            "self-reference-one-to-one",
                            BackendParityPending(
                                "直した腕は、employees の successor のシナリオ self-reference-include-children-and-one-to-one・self-reference-one-to-one-graph-save が、QuickER 版・EF Core 版・インメモリ・リモートで流す"
                            )
                        ),
                        Out(
                            "self-reference",
                            BackendParityPending(
                                "自己参照の 1:N の腕は、employees の manager・mentor と customers の referrer のシナリオ（self-reference-include ほか）が流す"
                            )
                        ),
                        Out(
                            "two-fks-same-pair",
                            BackendParityPending(
                                "同じ組の外部キー 2 本は、employees の manager・mentor（自己参照）と contacts から customers への 3 本の外部キーのシナリオが流す"
                            )
                        ),
                        .. OutEach(
                            LevelReason.Pending(
                                CodegenRowsTargetSlice,
                                "別の表の 1:N・1:1 の腕の綴りは生成の構成の行 model-efcore-relationship-one-to-many-other-table・model-efcore-relationship-one-to-one-other-table が固定するが、生成の構成の行は台帳の照らす表に無い"
                            ),
                            "one-to-many",
                            "one-to-one"
                        ),
                    ]
                ),
                AxisAnswer.Range("backend")
            ),
        ];

    /// <summary>EF Core の領域の範囲の全体を確かめた範囲（実装先 × 構成の全部）</summary>
    private static EvidenceScope EfCoreWholeScope =>
        EvidenceScope.All(
            ScopeBox.Of(
                ("target", [.. EfCoreTargets]),
                (
                    "config",
                    ["product-default", "ef-core-version-default", "ef-core-provider-option"]
                )
            )
        );

    /// <summary>6 回目の効果測定の名前付きクエリの Include の項目（区切り「SQLite・EditModel・OpenAPI」）</summary>
    private static IEnumerable<BranchAxisItem> M6IncludeItems =>
        [
            AnswerOnly(
                "m6-ni2",
                "6 回目の効果測定 6NI2（と 5NI4）：名前付きクエリの Include の端が合わない警告が「表はその端に無い」と書き、辿る端とクエリの表のいる端を取り違えて読めた（orders のクエリで customers → orders の子の端を指すと、orders は子の端にいる）。ダイアログ・docs も同じ言い回しで、日本語の警告には列挙の名前 Parent・Child がそのまま出ていた。警告・ダイアログ・docs を「クエリの表が相手の端に無いので辿れない」へ直し、端を UI の言語の語で書く（腕：生成の Include の警告 3 種〔端が合わない・辿った先の主キーが 1 列でない・重複〕の端の語と、端が合わない警告・ダイアログの文言）",
                Navigation,
                RuntimeTargets,
                [],
                AxisAnswer.Cross(
                    "relationship-shape",
                    In(),
                    [
                        .. OutEach(
                            LevelReason.Pending(
                                CodegenRowsTargetSlice,
                                "端が合わない・辿った先の主キーが 1 列でない・重複の警告は、親と子の端を持つ関係の形で出る。照らすのは生成の構成の行 diag-query-include-end-mismatch・diag-query-include-duplicate・diag-query-include-related-key-not-single で、台帳の照らす表に無い"
                            ),
                            "one-to-many",
                            "one-to-one",
                            "two-fks-same-pair"
                        ),
                        .. OutEach(
                            LevelReason.Pending(
                                CodegenRowsTargetSlice,
                                "自己参照は親と子の両方の端を持ち、クエリの表がいつも両端にいるので端が合わない警告に当たらないが、同じ端の重複と辿った先の主キーの警告は端の語を通る。両方の端の Include が使える形は生成の構成の行が照らすが、自己参照の Include の警告を流す行はまだ無い"
                            ),
                            "self-reference",
                            "self-reference-one-to-one"
                        ),
                    ]
                ),
                AxisAnswer.Range("backend")
            ),
        ];

    /// <summary>6 回目の効果測定の OpenAPI の項目（区切り「SQLite・EditModel・OpenAPI」）</summary>
    private static IEnumerable<BranchAxisItem> M6OpenApiItems =>
        [
            AnswerOnly(
                "m6-no2",
                "6 回目の効果測定 6NO2：名前付きクエリの Scalar が DateTime を返す操作の応答の説明が date-time の format のまま残り、生成の通信は時差の無い日時を書くので、説明書から作ったクライアントの format の検証が応答を断っていた（通信の照合の図に DateTime の Scalar が無く見逃していた）。生成の操作の応答の根が生成の型でないとき、操作の変換が結果の型で DateTime の format を外す（腕：操作の変換の応答の型の走査・根が DateTime の枝と、それ以外の型を変えない枝）",
                OpenApi,
                [OpenApiTarget],
                [],
                AxisAnswer.Cross(
                    "scalar-type",
                    In(),
                    [
                        Out(
                            "datetime",
                            LevelReason.Pending(
                                CodegenRowsTargetSlice,
                                "直した枝（根が DateTime の応答の format を外す）で、照らすのは生成テキストの行 exec-remote-json-wire-shape・exec-remote-json-wire-shape-value-objects と RemoteServiceRuntimeTestsBase の通信の照合（LatestPlacedAt）で、どちらも台帳の照らす表に無い"
                            )
                        ),
                        Out(
                            "datetimeoffset",
                            LevelReason.Pending(
                                CodegenRowsTargetSlice,
                                "隣の枝（根が DateTimeOffset の応答は date-time を保つ）で、照らすのは同じ生成テキストの行（LatestPromisedAt）で、台帳の照らす表に無い"
                            )
                        ),
                        Out(
                            "decimal",
                            LevelReason.Pending(
                                CodegenRowsTargetSlice,
                                "根が decimal の応答（SumAmounts）は変換が型を変えない枝を通り、照らすのは通信の照合で、台帳の照らす表に無い"
                            )
                        ),
                        Out(
                            "guid",
                            LevelReason.Pending(
                                CodegenRowsTargetSlice,
                                "根が Guid の応答は変換が型を変えない枝を通る（ホストの uuid の format は通信の文字列で通る）が、Guid を返す Scalar を流す図がまだ無い"
                            )
                        ),
                        Out(
                            "binary",
                            LevelReason.Pending(
                                CodegenRowsTargetSlice,
                                "根がバイト配列の応答は変換が型を変えない枝を通る（ホストの byte の format は検証の知らない形式）が、バイナリを返す Scalar を流す図がまだ無い"
                            )
                        ),
                        Out(
                            "enum",
                            Accept(
                                    "Scalar の戻りは型の名前（ScalarType）が決める素の C# の型で、列挙を返す名前付きクエリの操作は無い"
                                )
                                .Within(OpenApiWholeScope)
                        ),
                        Out(
                            "value-object",
                            Accept(
                                    "Scalar の戻りは型の名前（ScalarType）が決める素の C# の型で、値オブジェクトで包まない（値オブジェクトの列の応答の根はエンティティで、生成の型の変換が受け持つ）"
                                )
                                .Within(OpenApiWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "operation-kind",
                    In(),
                    [
                        Out(
                            "named-query",
                            LevelReason.Pending(
                                CodegenRowsTargetSlice,
                                "直した枝は名前付きクエリの Scalar の応答で、照らすのは生成テキストの行と通信の照合で、台帳の照らす表に無い"
                            )
                        ),
                        .. OutEach(
                            LevelReason.Pending(
                                CodegenRowsTargetSlice,
                                "変換は生成の操作のどの応答の型も走査し、根が DateTime でなければ変えない枝を通る。説明書の全体に DateTimeOffset の位置の外の date-time が無いことを生成テキストの行が照らすが、台帳の照らす表に無い"
                            ),
                            "crud",
                            "save",
                            "binary-transfer"
                        ),
                    ]
                )
            ),
        ];

    /// <summary>OpenAPI の変換を Microsoft.OpenApi 2.x と 3.x の両方で動かす項目（区切り「OpenAPI の 2.x・3.x 両対応」）</summary>
    private static IEnumerable<BranchAxisItem> OpenApiDualVersionItems =>
        [
            AnswerOnly(
                "openapi-v3-compile",
                "OpenAPI の変換（OpenApi.g.cs）が Microsoft.OpenApi 2.x（AspNetCore.OpenApi 10.0.x）でしかコンパイルできず、.NET 11 の 3.x では媒体型の値が読み取り専用のインターフェイス（IOpenApiMediaType）になって 4 件のエラーで止まっていた。媒体型の列挙を型推論のヘルパーにし、書き込む経路はインラインの媒体型だけを扱い（3.x の参照の媒体型は書き換えない）、ASP.NET Core 11 が NULL 許容のスカラーの結果を null と値の oneOf で書くので DateTime の date-time を値の選択肢からも外す（腕：応答と要求の本文の列挙 3 か所・200 の本文の取り方 2 つ・oneOf の値の選択肢の format。3.x のホストが作る説明書の中身は CI で確かめられない）",
                OpenApi,
                [OpenApiTarget],
                [],
                AxisAnswer.Cross(
                    "scalar-type",
                    In(),
                    [
                        Out(
                            "datetime",
                            LevelReason.Pending(
                                CodegenRowsTargetSlice,
                                "直した oneOf の腕（DateTime? の結果の date-time を値の選択肢からも外す）で、照らすのは OpenApiDocumentDriftTests の関係（ホストの形の書き換え）と生成の構成の行の 3.x のコンパイルの段で、どちらも台帳の照らす表に無い"
                            )
                        ),
                        Out(
                            "datetimeoffset",
                            LevelReason.Pending(
                                CodegenRowsTargetSlice,
                                "隣の枝（DateTimeOffset は oneOf の値の選択肢でも date-time を保つ＝format を外すかの判定は型の 1 か所）で、照らすのは同じ承認テストの関係で、台帳の照らす表に無い"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                    "直したのは媒体型の列挙・200 の本文の取り方と、DateTime の format を外す枝だけで、ほかのスカラーの型で分かれる書き方が無い（3.x のコンパイルの段の 2 行がスカラーの型に依らず全部の書き方を通る）。変換なしの説明書は OpenApi.g.cs を使わない"
                                )
                                .Within(OpenApiWholeScope),
                            "decimal",
                            "guid",
                            "enum",
                            "binary",
                            "value-object"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "operation-kind",
                    In(),
                    [
                        Out(
                            "named-query",
                            LevelReason.Pending(
                                CodegenRowsTargetSlice,
                                "oneOf の腕が当たる NULL 許容のスカラーの結果は名前付きクエリの Scalar で、照らすのは OpenApiDocumentDriftTests の関係と生成の構成の行の 3.x のコンパイルの段で、台帳の照らす表に無い"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                    "媒体型の列挙と 200 の本文の取り方は操作の種類で分かれず、OpenApi.g.cs の固定のコードはテンプレートの分岐を持たないので、3.x のコンパイルの段の 1 回のコンパイルが全部の操作の書き方を通る。oneOf の腕はスカラーの結果だけに当たる。変換なしの説明書は OpenApi.g.cs を使わない"
                                )
                                .Within(OpenApiWholeScope),
                            "crud",
                            "save",
                            "binary-transfer"
                        ),
                    ]
                )
            ),
        ];

    /// <summary>6 回目の効果測定の EditModel の項目（区切り「SQLite・EditModel・OpenAPI」）</summary>
    private static IEnumerable<BranchAxisItem> M6EditModelItems =>
        [
            EditModelAnswerOnly(
                "m6-nea1",
                "6 回目の効果測定 6NEA1：保存用の組み立ての後に削除を取り消す（取り外した同じインスタンスを Add し直す・BeginEdit を跨いだ CancelEdit。根でも）と、保存は行を消すのに受け入れ（AcceptSaved）が Entity の削除の印だけを見て何もせず、行が店に無いまま Unchanged で画面に残っていた。組み立ての後に削除を取り消した EditModel は記録を捨てて Added（次の保存で挿入し直す）にし、Save フックが削除を飛ばした行は利用者が deletionSkipped で伝えて Unchanged に残す（腕：子のコレクション・根・根のコレクションの既定と引数つき。単独の子は削除を保存したとみなす既知の制限）",
                AxisAnswer.Cross(
                    "operation-sequence",
                    In("edit", "cancel-edit", "accept-saved", "remove", "rebuild"),
                    [
                        Out(
                            "load",
                            Accept(
                                    "読み込みは Entity の値で EditModel を作り直す入口で、受け入れが読む組み立ての記録と削除の取り消しの枝を通らない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "crossing",
                    In("within-build", "across-build"),
                    [
                        Out(
                            "across-restore",
                            Accept(
                                    "6NEA1 の腕は受け入れの前に削除を取り消す枝で、削除を保存して受け入れた後に戻す枝（削除を保存した行を足して消した行と同じ状態にする）は通らない（その枝は項目 m6-nea7）"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                )
            ),
            EditModelAnswerOnly(
                "m6-nea7",
                "6 回目の効果測定 6NEA7（bb5c77c5 の直し残し）：削除を保存した顧客を戻すと、削除の印の注文は足して消した行と同じ状態になるが、その下の明細は前の状態のまま残り、注文を MarkAdded して保存すると明細は店に無いのに Unchanged で画面に残っていた。削除を保存した行を戻すとき、印の付いた子孫の下の部分木も同じ状態にし、印の子孫を MarkAdded すると下の印の無い行も挿入する（腕：MarkDescendantAdded の削除の印の枝。台帳より前の候補 cand-bb5c77c5-editmodel-below-removed-descendant を項目にした）",
                AxisAnswer.Cross(
                    "operation-sequence",
                    In("accept-saved", "remove"),
                    [
                        Out(
                            "load",
                            Accept(
                                    "読み込みは Entity の値で EditModel を作り直す入口で、受け入れの後に戻す子孫の枝を通らない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "edit",
                            Accept(
                                    "戻すときの子孫の枝は行の状態と削除の印と組み立ての記録だけを読み、列の値を読まない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "cancel-edit",
                            Accept(
                                    "戻すときの子孫の枝は受け入れの後の手で、行の編集の写しを読まない（取り消しは受け入れの前の手）"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "rebuild",
                            Accept(
                                    "保存が投げた後は受け入れが走らず削除を保存しないので、削除を保存した行を戻す枝に入らない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "crossing",
                    In("within-build", "across-restore"),
                    [
                        Out(
                            "across-build",
                            Accept(
                                    "組み立てと保存の間の手は受け入れの前に削除を取り消す枝（項目 m6-nea1）で、削除を保存して受け入れた後の戻しを通らない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                )
            ),
            EditModelAnswerOnly(
                "m6-nea3",
                "6 回目の効果測定 6NEA3（低）：保存用の組み立ての後に打った変換できない入力（確定値は据え置き・変換のエラーが付く）は、受け入れの読み戻し（RevertInput）で入力文字列も変換のエラーも黙って消えていた。組み立ての写しに入力文字列も取り、受け入れは組み立ての後に変わった入力文字列をバインディングのプロパティへ書き直す（変換のエラーを付け直す。行の状態は確定値の編集だけで決まる）。組み立ての前（保存が投げた後の組み立て直しの前を含む）に打った変換できない入力も、組み立ての写しが変換のエラーを持ち、受け入れの時点でまだ変換のエラーがあれば入力文字列と変換のエラーを残す（保存する値は確定値・行の状態は変えない）（腕：Mapper の AcceptSaved の書いた行の戻しの、組み立ての後の入力と組み立ての時点で変換できなかった入力の書き直し）",
                AxisAnswer.Cross(
                    "operation-sequence",
                    In("edit", "accept-saved", "remove", "rebuild"),
                    [
                        Out(
                            "load",
                            Accept(
                                    "読み込みは Entity の値で入力を作り直す入口で、受け入れが組み立ての後の入力を書き直す枝を通らない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "cancel-edit",
                            Accept(
                                    "行の編集の取り消しは入力を確定値から作り直す入口で、受け入れが組み立ての写しと比べる枝を通らない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "crossing",
                    In("within-build", "across-build"),
                    [
                        Out(
                            "across-restore",
                            Accept(
                                    "入力の書き直しは受け入れの中の手で、受け入れの後の戻しとその後の手を通らない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                )
            ),
            EditModelAnswerOnly(
                "m6-nea4",
                "6 回目の効果測定 6NEA4（低）：受け入れが組み立ての後の編集を戻した行を、ShouldMarkUpdated を見ずに Updated にしていた（偽を返す列だけを編集した行も Updated）。戻した列のどれかで ShouldMarkUpdated が真のときだけ Updated にする（保存の外の編集と同じ）（腕：Mapper の AcceptSaved の書いた行の戻し）",
                AxisAnswer.Cross(
                    "operation-sequence",
                    In("edit", "accept-saved"),
                    [
                        Out(
                            "load",
                            Accept(
                                    "読み込みは行の状態を Entity から写す入口で、受け入れが戻した編集で行を上げる枝を通らない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "cancel-edit",
                            Accept(
                                    "行の編集の取り消しは確定値を写しへ戻すので、受け入れが戻す編集が残らない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "remove",
                            Accept(
                                    "Removed のまま書いた行は戻した編集に依らず Removed に残り、ShouldMarkUpdated の判定を読まない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "rebuild",
                            Accept(
                                    "保存が投げた後の編集は組み立て直しの写しに入り、受け入れが戻す編集にならない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "crossing",
                    In("across-build"),
                    [
                        Out(
                            "within-build",
                            Accept("組み立ての前の編集は保存が書き、受け入れが戻す編集にならない")
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "across-restore",
                            Accept(
                                    "戻した編集で行を上げる判定は受け入れの中の手で、受け入れの後の戻しを通らない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                )
            ),
            EditModelAnswerOnly(
                "m6-neb4",
                "6 回目の効果測定 6NEB4（低）：RevertInput（読み込み・CancelEdit・受け入れの読み戻しが通る）は列のバインディングの名前の枠だけを消し、OnValidate のフックが列でない名前に置いたエラーが残って HasErrors が真のままだった。RevertInput は列でない名前の枠も消す（腕：RevertCore の後の ClearRemainingInputErrors）",
                AxisAnswer.Cross(
                    "operation-sequence",
                    In("load", "cancel-edit"),
                    [
                        Out(
                            "accept-saved",
                            Accept(
                                    "受け入れの読み戻しは読み込みと同じ RevertInput（RevertCore）を通り、枠を消すのは RevertCore の後の 1 か所"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "edit",
                            Accept(
                                    "列でない名前の枠を消すのは RevertInput の入口だけで、編集は RevertInput を通らない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "remove",
                            Accept("取り外しは RevertInput を通らず、エラーの枠に触らない")
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "rebuild",
                            Accept("組み立て直しは RevertInput を通らず、エラーの枠に触らない")
                                .Within(EditModelWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "crossing",
                    "枠を消すのは 1 つのモデルの RevertInput の中で、組み立て・受け入れ・戻しを跨ぐかを読まない",
                    EditModelWholeScope
                )
            ),
        ];

    /// <summary>EditModel の親参照の通知の項目（区切り「EditModel の小さな直し 3 件」）</summary>
    private static IEnumerable<BranchAxisItem> EditModelParentReferenceItems =>
        [
            EditModelAnswerOnly(
                "editmodel-parent-nav-notify",
                "EditModel の親参照のナビゲーション（Include で読んだ親を載せる表示用のプロパティ）は自動プロパティで、変更の通知を出さず、同じ EditModel へ別の親を読み直しても画面の表示が古い親のまま残っていた。単数の子と同じ形（同じインスタンスなら何もしない・違えば代入して通知する。ParentModel は書かない）にした（腕：親参照の setter の 2 つ＝同じインスタンス・違うインスタンス）。点検：生成の EditModel の読み書きできる公開のプロパティ（RowState・列の確定値・Binding・子コレクション・単数の子・親参照）のうち、通知を出さないものは親参照のほかに無い（Owner・OwnerModel は所有者の基盤で、入れ替わると ParentCollection と ParentModel の通知が出る）",
                AxisAnswer.Cross(
                    "operation-sequence",
                    In("load"),
                    [
                        Out(
                            "edit",
                            Accept(
                                    "行の編集は列の確定値と入力だけを書き、親参照を書かない（親参照へ書くのは読み込みの CompleteLoad と利用者のコードだけ）"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "cancel-edit",
                            Accept(
                                    "行の編集の写し（EditModelColumns）は列だけを持ち、取り消しは親参照を戻さない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "accept-saved",
                            Accept(
                                    "保存の受け入れは列だけを読み戻し（LoadSavedColumns）、CompleteLoad を通らないので親参照を書かない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "remove",
                            Accept("取り外しは行の状態と所有者だけを変え、親参照を書かない")
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "rebuild",
                            Accept(
                                    "組み立て（ApplyToEntity・CreateDisplayEntity）は親参照を読むだけで、EditModel の親参照を書かない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "crossing",
                    "親参照の setter は代入の前後の参照だけを比べ、組み立て・受け入れ・戻しのどれを跨いだかを読まない（組み立てと受け入れは親参照を書かない）",
                    EditModelWholeScope
                )
            ),
        ];

    /// <summary>自己参照の輪と、2 段以上の親参照の項目（区切り「EditModel の輪と生成コードの残り」）</summary>
    private static IEnumerable<BranchAxisItem> EditModelRingItems =>
        [
            EditModelAnswerOnly(
                "editmodel-load-ring",
                "自分か自分の上の行を子に持つ実体（自己参照の外部キーが輪になった行を外部キーでつないだグラフ）を読み込むと、子の読み込みが終わらずプロセスごと落ちた。読み込みの文脈（EditModelLoadContext）が今読んでいる行までの道の実体を持ち、道の上の実体を子として読まないようにした（腕：子の一覧の CreateEditModels・1 対 1 の子の LoadChildEditModel・親参照の下で道を新しく始める LoadParentEditModel・例外で終わったときに道から外す finally。行は em-ring の load-*。1 対 1 と値オブジェクトなしは CodegenCases の exec-edit-model-rings*）",
                AxisAnswer.Cross(
                    "operation-sequence",
                    In("load"),
                    [
                        Out(
                            "edit",
                            Accept("行の編集は列の確定値と入力だけを書き、子を実体から読まない")
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "cancel-edit",
                            Accept(
                                    "行の編集の写し（EditModelColumns）は列だけを持ち、子を実体から読まない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "accept-saved",
                            Accept(
                                    "保存の受け入れは列だけを読み戻し（LoadSavedColumns）、CompleteLoad を通らないので、子を実体から読まない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "remove",
                            Accept("取り外しは行の状態と所有者だけを変え、子を実体から読まない")
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "rebuild",
                            Accept(
                                    "組み立て（ApplyToEntity・CreateDisplayEntity）は EditModel を読むだけで、子を実体から読まない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "crossing",
                    "読み込みの道は 1 回の読み込みの引数だけが持ち、組み立ての記録・受け入れ・戻しのどれも読まない",
                    EditModelWholeScope
                )
            ),
            EditModelAnswerOnly(
                "editmodel-refuse-ring",
                "行を自分の下へ入れる手が通り、できた輪の上で検証・変更の判定・組み立て・受け入れが終わらずプロセスごと落ちた。Remove で外した行も次の保存が削除する行として歩かれるので、上下の入れ替え（外して、外した行の下へ入れる）でも輪になる。入れる時点で、入れる行の下（外した行と、足した子を含む）を辿って断るようにした（腕：InsertItem・SetItem・範囲の挿入の前の確かめ・SetChildren・SetChild の入口 5 つと、RefuseRowAbove の自分自身・どこにも入っていない行の近道・足した子の使用中の印、HoldsBelow の外した行・子を持てない行。行は em-ring の ring-*。SetChild と足した子は CodegenCases の exec-edit-model-rings*）",
                AxisAnswer.Cross(
                    "operation-sequence",
                    In("remove", "accept-saved"),
                    [
                        Out(
                            "load",
                            Accept(
                                    "読み込みは新しい EditModel だけを組み、入れる行の下に読み先の EditModel が居ることは無い（実体の輪は項目 editmodel-load-ring が木にする）"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "edit",
                            Accept(
                                    "断りは EditModel の持ち方（一覧の要素・外した行・1 対 1 の子・足した子）だけを読み、列の値と外部キーを読まない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "cancel-edit",
                            Accept(
                                    "行の編集の取り消しは列の値と行の状態だけを戻し、一覧の要素と外した行を変えない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "rebuild",
                            Accept(
                                    "保存が投げた後の組み立て直しは一覧の要素と外した行を変えない（外した新しい行を残すかは組み立ての記録が決め、crossing の across-build が照らす）"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "crossing",
                    In("within-build", "across-build"),
                    [
                        Out(
                            "across-restore",
                            Accept(
                                    "受け入れの後に戻した行は一覧の要素で、戻す前と同じ枝（一覧の要素を辿る）で見る"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                )
            ),
            EditModelAnswerOnly(
                "editmodel-parent-fill",
                "1 回の読み込みで同じ親が、親の親を持つ実体と持たない実体の両方で届くと（2 段以上の Include）、共有する EditModel が先に着いた実体だけから組まれ、親の親が欠けた。共有に当たったとき、実体ごとに 1 回、まだ null の親参照だけを外部キーが合うときに補うようにした（腕：LoadParentEditModel の共有に当たった枝と実体ごとに 1 回の印、生成の FillParents の外部キーの確かめと null の確かめ。キーがまだ無い親は表に載らず、新しい親子を両方向につないだ実体の読み込みが終わらずプロセスごと落ちたので、実体の参照で載せて共有するようにした。親を読んでいる途中で補った親の親を、その親の読み込みの残りが null で消したのも、先に消してから読む順にした。行は em-parent の parent-grandparent-*・parent-unkeyed-*・parent-children-stay-first。2 本の外部キーと実装先の Include は CodegenCases の exec-edit-model-rings*）",
                AxisAnswer.Cross(
                    "operation-sequence",
                    In("load"),
                    [
                        Out(
                            "edit",
                            Accept("行の編集は列の確定値と入力だけを書き、親参照を書かない")
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "cancel-edit",
                            Accept(
                                    "行の編集の写し（EditModelColumns）は列だけを持ち、親参照を書かない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "accept-saved",
                            Accept(
                                    "保存の受け入れは列だけを読み戻し（LoadSavedColumns）、CompleteLoad を通らないので、親参照を書かない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "remove",
                            Accept("取り外しは行の状態と所有者だけを変え、親参照を書かない")
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "rebuild",
                            Accept(
                                    "組み立て（ApplyToEntity・CreateDisplayEntity）は EditModel を読むだけで、親参照を書かない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "crossing",
                    "補いは 1 回の読み込みの表（EditModelLoadContext）と親の外部キーだけを読む（組み立てと受け入れは親参照を書かない）",
                    EditModelWholeScope
                )
            ),
        ];

    /// <summary>保存に入った行だけの受け入れ・削除を保存した行・親の間の移動の項目（区切り「EditModel の保存済みの行」）</summary>
    private static IEnumerable<BranchAxisItem> EditModelSavedRowsItems =>
        [
            EditModelAnswerOnly(
                "editmodel-accept-only-saved-rows",
                "1 回で組み立てた行を 1 件ずつ保存して受け入れると、まだ保存していない新しい行を間に外すか削除の印を付けたとき、ほかの行の受け入れがその行を捨て、後から保存した行が店に残って画面から消えた。捨てる新しい行として去るのを、組み立ての記録が無い・最後の組み立てが外した・渡された保存に入ったのどれかのときだけにした（腕：コレクションの AcceptSaved の Discarded の 3 つの条件、受け入れの後の記録が残る行・残らない行、印のまま削除を飛ばされた行の受け入れ。列は customer-collection-* の AcceptSavedInTwoSaves、行は em-saved-rows の one-by-one-*・rebuild-left-out-*・skipped-*）",
                AxisAnswer.Cross(
                    "operation-sequence",
                    In("edit", "cancel-edit", "accept-saved", "remove", "rebuild"),
                    [
                        Out(
                            "load",
                            Accept(
                                    "読み込みは組み立ての記録を消して行を保存済みか新しい行にする入口で、記録の有無で分かれる受け入れの枝を通らない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "crossing",
                    In("within-build", "across-build", "across-restore"),
                    []
                )
            ),
            EditModelAnswerOnly(
                "editmodel-saved-deletion-settled",
                "削除を保存して画面に残る根・単一の子は、開いた行の編集を打ち切らず、後の CancelEdit が店に無い行を変更なしで画面へ戻し、MarkAdded は自分だけを新しい行にして下の行を更新のまま残し、次の保存が競合で失敗した。親の AcceptChanges は消えた行の保存先の値を覚えたままで、参照チェックが店に無い行を照会した。残る行の決着を 1 か所（SettleSavedDeletion）にし、行の編集の打ち切り・保存先の値と記録の忘却・下の追跡の解放をそろえ、後の MarkAdded が下の行ごと挿入するようにした（腕：AcceptSaved の削除の 4 つの枝＝飛ばした・追跡中・Removed のまま・取り消し済み、単一の子の AcceptChanges、RowState の setter と MarkAdded の印の有無、読み直し・ほかの状態で印を忘れる枝。列は root-saved・profile-saved の段 4 の CE・MT、行は deleted-root-*・single-deleted-*・accept-changes-on-deleted-root-forgets）",
                AxisAnswer.Cross(
                    "operation-sequence",
                    In("load", "edit", "cancel-edit", "accept-saved", "remove", "rebuild"),
                    []
                ),
                AxisAnswer.Cross(
                    "crossing",
                    In("within-build", "across-build", "across-restore"),
                    []
                )
            ),
            EditModelAnswerOnly(
                "editmodel-move-between-parents",
                "一覧から外した行を別の親の一覧へ入れても、元の一覧の削除の追跡と Removed の状態が残り、移した先も元も行を削除として組み立てて行が消えた。行が自分を追跡する一覧を知り、親を持つ場所へ入れるときに追跡を全部解いて外す前の状態へ戻すようにした。組み立ての後に移した行は、組み立てた場所（一覧か単一の子の印）を覚え、その場所の受け入れだけが決着させる。単一の子を先に移してから元の親を null にすると、移した先の親まで消えていたのも直した。先に移した先へ足してから元の一覧から外すと、移した行が削除として消えたのも、元の一覧が別の場所へ移った行を手放すだけにして直し、外部キーを直さない移動は行を更新の印にして保存が名指しで断るようにした（腕：IsHeldElsewhere の別の親・同じ親の別の一覧・親の無い一覧に見せただけの行、SetChildren の外れる一覧がもう別の親の下にある枝、外し方 5 つ＝Remove・置き換え・Clear・一覧の差し替え・追跡しない外し方、StaysElsewhere と SetParentModel の更新の印。CancelRemovals を呼ぶ入口＝InsertItem・SetItem・親を得た一覧・SetChild、親の無い一覧、SettleMovedRows を呼ぶ 4 か所＝受け入れ・差し替えた一覧・削除した親・下の追跡の解放、SettleTakenRow の追跡中・画面の行・捨てる行。列は line-* の MV・MF、行は move-*・shown-in-*・list-replaced-*・single-moved-*・single-taken-* と、CodegenCases の exec-edit-model-rings* の edit-model-two-lists-of-one-parent）",
                AxisAnswer.Cross(
                    "operation-sequence",
                    In("edit", "cancel-edit", "accept-saved", "remove", "rebuild"),
                    [
                        Out(
                            "load",
                            Accept(
                                    "読み込みは新しい一覧へ新しい EditModel を入れるか、親を組み直すだけで、ほかの一覧が追跡している行を入れない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "crossing",
                    In("within-build", "across-build", "across-restore"),
                    []
                )
            ),
            EditModelAnswerOnly(
                "editmodel-stored-key-edited",
                "保存済みの行の主キーを画面でほかの行のキーへ打ち直すと、保存がほかの行を黙って書き換えるか消した。主キーは UPDATE の SET に入らず行を探すのに使われるので、保存用の組み立てが型・列・元の値・今の値を名指して断り、Validate が同じ列の入力欄のエラーにするようにした。値が変わったかの判定を ConfirmedValueEquals の 1 か所にし、DateTimeOffset の時差だけの編集が捨てられていたのも直した（腕：HasStoredRow の新しい行・MarkAdded の行・捨てる新しい行、IsEditedKey の主キーでない列・バイナリの内容・時差、RefuseEditedKey の削除の印の行と複数の列、ValidateSelf の必須のエラーが先の枝、ConfirmedValueEquals を呼ぶ setter・EditsMadeSinceApplied・RestoreEditsMadeSinceApplied の 3 か所と値オブジェクトの中、AcceptBindingInput の画面に出ていた文字列〔FindStoredKeyInput の保存済みでない行・キーでない列・正規化の後に違う入力・読み込みと RevertInput の間〕。画面に出ていた文字列は、前後の空白や 2 桁の年のように変換が元の値を作れなくても、保存済みのキーそのものへ戻す。列は全部の群の表明 13、行は em-saved-rows の key-edited-* と CodegenCases の exec-edit-model-stored-values*）",
                AxisAnswer.Cross(
                    "operation-sequence",
                    In("load", "edit", "cancel-edit", "accept-saved", "remove", "rebuild"),
                    []
                ),
                AxisAnswer.Cross(
                    "crossing",
                    In("within-build", "across-build", "across-restore"),
                    []
                )
            ),
        ];

    /// <summary>6 回目の効果測定の API の指摘の EditModel の項目（修正の区切り F-a1「EditModel・保存・インメモリ」）</summary>
    private static IEnumerable<BranchAxisItem> M6ApiA1EditModelItems =>
        [
            EditModelAnswerOnly(
                "m6api-a1-accept-restore-input",
                "6 回目の効果測定の API の指摘 #1：受け入れ（Mapper の AcceptSaved）が組み立ての後に変わった入力文字列をバインディングの setter に通して戻し、変換した値が読み戻した確定値（保存のフックが DB に書いた値）や OnConfirmedValueChanged が書いた確定値を上書きしていた（行は Unchanged のまま DB と食い違う）。戻す入力を変換した値が戻した確定値と違えば確定値を採り入力を値から作り直し、変換できない入力と同じ値になる別の綴りは入力のまま残す（腕：RestoreEditsMadeSinceApplied の入力を戻す腕の値が違う・変換できない・同じ値の 3 つ。行は em-row-edit の accept-saved-input-*）",
                AxisAnswer.Cross(
                    "operation-sequence",
                    In("edit", "accept-saved"),
                    [
                        Out(
                            "load",
                            Accept(
                                    "読み込みは Entity の値で入力を作り直す入口で、受け入れが組み立ての後の入力を戻す枝を通らない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "cancel-edit",
                            Accept(
                                    "行の編集の取り消しは入力を確定値から作り直す入口で、受け入れが組み立ての写しと比べて入力を戻す枝を通らない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "remove",
                            Accept(
                                    "入力を戻す腕は変換した値と確定値だけを比べ、行の状態と削除の印を読まない（削除の印の行の状態は受け入れの後の別の判定）"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "rebuild",
                            Accept(
                                    "保存が投げた後の入力は組み立て直しの写しに入り、受け入れが戻す入力にならない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "crossing",
                    In("across-build"),
                    [
                        Out(
                            "within-build",
                            Accept(
                                    "組み立ての前に打った入力は組み立ての写しが持ち、受け入れが戻す入力にならない（変換できない入力の読み戻しは項目 m6-nea3 が照らす）"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "across-restore",
                            Accept(
                                    "入力を戻すのは受け入れの中の手で、受け入れの後の戻しとその後の手を通らない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                )
            ),
            EditModelAnswerOnly(
                "m6api-a1-undo-delete-abandon-edit",
                "6 回目の効果測定の API の指摘 #7：削除を保存した行を挿入し直す受け入れ（組み立ての後に削除を取り消した行・削除を保存した外した要素・その下の子孫）が行の編集を打ち切らず、受け入れの後の CancelEdit が BeginEdit の時点の行の状態へ戻して Added（削除の印の子孫は捨てる新しい行の印）が消え、次の保存が行を挿入しなかった。部分木を挿入し直す入口は状態を変える前に行の編集を打ち切る（腕：MarkSubtreeAdded の先頭・MarkDescendantAdded の削除の印の枝の先頭。行は em-row-edit の undo-delete-*）",
                AxisAnswer.Cross(
                    "operation-sequence",
                    In("cancel-edit", "accept-saved", "remove"),
                    [
                        Out(
                            "load",
                            Accept(
                                    "読み込みは自分で行の編集を打ち切る入口で、削除を保存した行を挿入し直す枝を通らない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "edit",
                            Accept("打ち切りは行の編集の印と行の状態だけを読み、列の値を読まない")
                                .Within(EditModelWholeScope)
                        ),
                        Out(
                            "rebuild",
                            Accept(
                                    "保存が投げた後は受け入れが走らず削除を保存しないので、削除を保存した行を挿入し直す枝に入らない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "crossing",
                    In("across-build", "across-restore"),
                    [
                        Out(
                            "within-build",
                            Accept(
                                    "組み立ての前の削除の取り消しは保存に入らず、削除を保存した行を挿入し直す枝に入らない"
                                )
                                .Within(EditModelWholeScope)
                        ),
                    ]
                )
            ),
        ];

    /// <summary>ナビゲーションの形の領域の範囲の全体を確かめた範囲（実装先 × 操作の全部）</summary>
    private static EvidenceScope NavigationWholeScope =>
        EvidenceScope.All(
            ScopeBox.Of(
                (
                    "target",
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
                    ]
                ),
                ("operation", ["generate", "include", "graph-save"])
            )
        );

    /// <summary>6 回目の効果測定の API の指摘のグラフ保存の項目（修正の区切り F-a1「EditModel・保存・インメモリ」）</summary>
    private static IEnumerable<BranchAxisItem> M6ApiA1NavigationItems =>
        [
            AnswerOnly(
                "m6api-a1-delete-added-under-removed",
                "6 回目の効果測定の API の指摘 D1：QuickER 版とインメモリのグラフ保存の削除の歩き（DeleteGraphAsync・DeleteGraph）は、削除する親の下の新しい行（Added）にも主キーで DELETE（インメモリは店からの削除）を送り、同じキーの行が同じ保存の別の親の下・グラフの外にあるとその行を消すか、SQL Server の版つきの表で偽の競合になった。削除の歩きは Added の行の削除を送らず、Save フックは今までどおり鳴らす。EF Core 版の TrackDeletedNode はもとから Added を登録しない（腕：DeleteGraphAsync の Added の飛ばし・DeleteGraph の Added の飛ばし）",
                Navigation,
                RuntimeTargets,
                [],
                AxisAnswer.Cross(
                    "relationship-shape",
                    In(),
                    [
                        Out(
                            "one-to-many",
                            BackendParityPending(
                                "直した腕は、注文の下の明細（orders・order_lines の 1:N）で組むシナリオ graph-delete-added-under-removed-* が、同じキーの行の在りか（別の親の下の新しい行・グラフの外の既存の行・無し）と根の順で、QuickER 版・EF Core 版・インメモリ・リモートのフックの列まで比べて流す（SQL Server の版つきのケース delete-added-note-under-removed-gadget は BackendParitySqlServerRuntimeTests）"
                            )
                        ),
                        .. OutEach(
                            BackendParityPending(
                                "Added の飛ばしは削除の歩きが行の状態だけを読み、関係の形で分岐しないが、この関係の形の削除する親の下に新しい行を置くシナリオは無い"
                            ),
                            "one-to-one",
                            "self-reference",
                            "self-reference-one-to-one",
                            "two-fks-same-pair"
                        ),
                    ]
                ),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "m6api-a1-hold-back-unfilled-fk",
                "6 回目の効果測定の API の指摘 D2：グラフ保存の書く順（GraphSaveOrder.For）は、新しい行を削除の後へ回すかを一意な値で判定するとき、新しい行の未設定の外部キーをそのままの値（既定値）で読み、保存が親の値で埋めた後に削除する行の一意な値と重なる形を見落として、一意制約に断られた。書く順の判定は整合の検査（GraphConsistency.Check）の埋めの一覧を受け取り、未設定の外部キーを親のキーで読む。親のキーを親の Before フックが決める形は計画の時点で分からず、未設定のまま数える（src/QuickER.Runtime/CLAUDE.md「書く順」・docs の制限。腕：埋めの一覧にある外部キー・無い外部キー・設定済みの外部キー）",
                Navigation,
                RuntimeTargets,
                [],
                AxisAnswer.Cross(
                    "relationship-shape",
                    In(),
                    [
                        Out(
                            "one-to-many",
                            LevelReason.Pending(
                                BackendParityWorldSlice,
                                "直した腕は手書きのエンティティの書く順の判定の行 GraphSaveOrderTests.HoldBack_ReadsUnsetForeignKeyFromParent（行 hold-back-unfilled-fk-*＝一意制約に外部キーを含む・含まない × 外部キーの未設定・設定済み × 親の既存・新しい）が受け持つが、その行は台帳の照らす表に無い。実装先どうしの一致は作らない形 unique-child-unfilled-foreign-key の Pending（BackendParity の世界に UNIQUE(親の外部キー, code) のカスケードの子の表が無い）"
                            )
                        ),
                        .. OutEach(
                            LevelReason.Pending(
                                BackendParityWorldSlice,
                                "埋めの一覧は外部キーの列ペアごとに親の値を引き、関係の形で分岐しないが、この関係の形で外部キーを含む一意制約を持つ子の表は、手書きのエンティティにも BackendParity の世界にも無い"
                            ),
                            "one-to-one",
                            "self-reference",
                            "self-reference-one-to-one",
                            "two-fks-same-pair"
                        ),
                    ]
                ),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "m6api-a1-second-arrival-deleted",
                "6 回目の効果測定の API の指摘 D19：整合の検査の歩き（GraphConsistency の Collect）は、同じインスタンスに 2 本目の道で届いたとき何もせず、先に保存の道で届いたインスタンスに後から削除の道で届いても削除する行に数えなかった。根の順で同じ行を 2 回書くグラフを断るかが変わり（[R,A,B] は断り [A,R,B] は通る）、通った形は実装先ごとに保存の結果が割れた。2 本目の道が削除の道なら削除する行に数え、カスケード削除ならその下を削除の道で歩き直す（腕：削除の道の 2 本目の到着・カスケード削除の歩き直し）",
                Navigation,
                RuntimeTargets,
                [],
                AxisAnswer.Cross(
                    "relationship-shape",
                    In(),
                    [
                        Out(
                            "self-reference",
                            BackendParityPending(
                                "直した腕は、顧客の紹介先（customers の referrer の自己参照）で同じ顧客へ削除の道と保存の道で届かせ、同じキーの別のインスタンスを足すシナリオ n3-unchanged-instance-*-other-*（道の順・別のインスタンスの変更・根の位置）が流す"
                            )
                        ),
                        .. OutEach(
                            BackendParityPending(
                                "2 本目の到着の腕は道の種類だけを読み、関係の形で分岐しないが、この関係の形の 2 本の道で同じインスタンスへ削除の道と保存の道で届くシナリオは無い"
                            ),
                            "one-to-many",
                            "one-to-one",
                            "self-reference-one-to-one",
                            "two-fks-same-pair"
                        ),
                    ]
                ),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "graph-save-row-below-itself",
                "自己参照の表で、行の子の一覧の下に自分と同じ実体があるグラフ（GetAllAsync の一覧を外部キーでつないで木に組むとできる）の保存と MarkAdded(includeChildren: true) が、カスケードの子を直に読んで再帰し、スタックを使い切ってプロセスごと落ちていた。歩きは GraphSaveWalk を通し、今たどっている道の上にある行だけを飛ばす（腕：変更の有無・書く順の計画 3 つと一意な値の部品の歩き・QuickER 版とインメモリと EF Core の書く歩き・削除の部分木・代替キーを取る行の下・保存の後の受け入れ・リモートのクライアントとサーバーの行の並び・本文の写し・無制限バイナリ列の番・MarkAdded）",
                Navigation,
                RuntimeTargets,
                [],
                AxisAnswer.Cross(
                    "relationship-shape",
                    In(),
                    [
                        .. OutEach(
                            BackendParityPending(
                                "直した腕は、社員（employees の上司・指導役・後継の自己参照）の一覧を木に組んで保存するシナリオ ring-*（輪の形 × 変えた行 × 保存の引数 × 保存の口）が流す"
                            ),
                            "self-reference",
                            "self-reference-one-to-one",
                            "two-fks-same-pair"
                        ),
                        .. OutEach(
                            BackendParityPending(
                                "歩きは行の実体だけを比べ、関係の形で分岐しないが、互いに参照する 2 つの表をまたいで自分の下に自分を持つシナリオは無い"
                            ),
                            "one-to-many",
                            "one-to-one"
                        ),
                    ]
                ),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "m6api-a1-composite-key-shape",
                "6 回目の効果測定の API の指摘 D20：書く順と整合の検査（GraphSaveOrder の ResolveUniqueGroups・GraphConsistency の Shape）は行のキーを最初の [Key] の列だけで数え、主キーが複数列の子の表で最初の列だけ同じ 2 行を同じ行とみなして断るか、書く順を誤った。行のキーを全 [Key] の組（CompositeKey）にする（腕：Shape のキー・ResolveUniqueGroups のキー）",
                Navigation,
                [.. EfCoreTargets],
                [
                    .. new[] { "AdoSqlServer", "AdoSqlite", "InMemory" }.Select(
                        target => new RangeExclusion(
                            target,
                            Accept(
                                    "QuickER 版とインメモリは主キーが 1 列の行しか扱わず（EntitySaveMetadata.For・InMemoryDataStore.KeyOf が複合主キーを断る）、主キーが複数列の子を持つグラフ保存は書く前に断られて、組のキーの腕に届かない"
                                )
                                .Within(NavigationWholeScope)
                        )
                    ),
                    new(
                        "Remote",
                        Accept(
                                "リモートのサーバーの保存はサーバーの Repository の保存で、EF Core 版のサーバーなら EF Core 版の範囲が代表し、QuickER 版のサーバーは複合主キーの行を書く前に断る"
                            )
                            .Within(NavigationWholeScope)
                    ),
                ],
                AxisAnswer.Cross(
                    "relationship-shape",
                    In(),
                    [
                        Out(
                            "one-to-many",
                            LevelReason.Pending(
                                BackendParityWorldSlice,
                                "直した腕は手書きのエンティティの判定の行 GraphSaveOrderTests.HoldBack_ComparesTheWholeKey（行 composite-key-hold-back-*）・SameRows_CompareTheWholeKey（行 composite-key-same-rows-*）が、キーの形（1 列・複合で最初の列だけ同じ・全部同じ）で受け持つが、その行は台帳の照らす表に無い。実装先どうしの一致は作らない形 composite-key-cascade-child の Pending（BackendParity の世界の主キーは全部 1 列）"
                            )
                        ),
                        .. OutEach(
                            LevelReason.Pending(
                                BackendParityWorldSlice,
                                "組のキーは行の [Key] だけを読み、関係の形で分岐しないが、この関係の形の主キーが複数列の子の表は、手書きのエンティティにも BackendParity の世界にも無い"
                            ),
                            "one-to-one",
                            "self-reference",
                            "self-reference-one-to-one",
                            "two-fks-same-pair"
                        ),
                    ]
                ),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "m6api-a1-readonly-collection-removed",
                "6 回目の効果測定の API の指摘 D25：保存で残る親が、項目を外せないコレクション（配列・ReadOnlyCollection<T> など ICollection<T>.IsReadOnly のもの）に削除の印の子を持つと、保存が DB の行を消した後に削除した子を外せず（RemoveDeletedChildren）、実装先ごとに例外の出どころと DB に残る結果が割れた。整合の検査（GraphConsistency.Check）が書く前に名指しの InvalidOperationException で断る（腕：配列・読み取り専用のコレクション・削除の印の無い子）",
                Navigation,
                RuntimeTargets,
                [],
                AxisAnswer.Cross(
                    "relationship-shape",
                    In(),
                    [
                        Out(
                            "one-to-many",
                            BackendParityPending(
                                "直した腕は、注文の明細（orders・order_lines の 1:N）のコレクションを差し替えるシナリオ graph-readonly-collection-*（List・配列・ReadOnlyCollection × 削除の印の子・更新だけの子）が流す"
                            )
                        ),
                        .. OutEach(
                            BackendParityPending(
                                "断りはコレクションの子の側だけで、1:1 と自己参照の 1:1 の単一の子はコレクションに入らない。自己参照の 1:N と同じ組の外部キー 2 本の子のコレクションは同じ判定を通るが、そのコレクションを差し替えるシナリオは無い"
                            ),
                            "one-to-one",
                            "self-reference",
                            "self-reference-one-to-one",
                            "two-fks-same-pair"
                        ),
                    ]
                ),
                AxisAnswer.Range("backend")
            ),
        ];

    /// <summary>同期のエンジンの領域の範囲の全体を確かめた範囲（転送 × 行の出どころの全部）</summary>
    private static EvidenceScope SyncEngineWholeScope =>
        EvidenceScope.All(
            ScopeBox.Of(
                ("transport", ["Direct", "Http", "SqlServer", "SqlServerHttp"]),
                ("row-origin", ["downloaded", "discarded-read-by-key", "unsent", "engine-written"])
            )
        );

    /// <summary>6 回目の効果測定の同期のエンジンの項目（修正の区切り「同期」）</summary>
    private static IEnumerable<BranchAxisItem> M6SyncEngineItems =>
        [
            AnswerOnly(
                "m6-d5",
                "6 回目の効果測定の 6D5：保留した行を参照する行の推移的な保留（HoldRowsReferringToHeldAsync）が取得した行だけを歩き、ServerWins で捨てる行のうちサーバーから主キーで読んだ行（WriteRowsAsync の捨てる行の枝が書く）を子の索引にも親の候補にも入れていなかった。捨てる行の鎖は試行ごとに 1 段しか保留されず、深さ 200 を超える鎖は試行の上限で毎回止まった。主キーで読む捨てる行の集め方を 1 つの関数（DiscardsReadByKey）にし、書く側と歩く側が同じ関数を通す（腕：子の索引に入れる・親の候補に入れる・取得した行と混ざった鎖）",
                SyncEngine,
                ["Direct"],
                [
                    .. new[] { "Http", "SqlServer", "SqlServerHttp" }.Select(
                        target => new RangeExclusion(
                            target,
                            Accept(
                                    "保留の歩きは端末の SQLite の適用の中で、試行が書いた行とその外部キー（ParentsOf）だけを読み、転送に依らない（捨てる行のサーバーの行は差分ソースの主キーの読み取りで来るが、歩きは来た行の値だけを読む。直結が代表）"
                                )
                                .Within(SyncEngineWholeScope)
                        )
                    ),
                ],
                AxisAnswer.Irrelevant(
                    "statement",
                    "保留の歩きは適用が書いた行の外部キーだけを読み、捨てる前の端末の書き込みの組み立て方を読まない",
                    SyncEngineWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "timing",
                    "保留の歩きは適用のトランザクションを巻き戻した後の 1 か所で走り、実行の途中の書き込みの時点を読まない",
                    SyncEngineWholeScope
                ),
                AxisAnswer.Cross(
                    "intermediate-state",
                    [
                        InWith(
                            "discarded",
                            EngineFixed(
                                "apply-attempts-discard-chain-root-held-depth-250-stay-constant"
                            )
                        ),
                        InWith(
                            "held",
                            EngineFixed(
                                "apply-attempts-discard-chain-with-fetched-tail-depth-50-stay-constant"
                            )
                        ),
                    ],
                    [
                        Out(
                            "unsent",
                            Accept(
                                    "未送信の行は適用が書かずに残すので、試行が書いた行に入らず鎖を作らない"
                                )
                                .Within(SyncEngineWholeScope)
                        ),
                        Out(
                            "owed-blob",
                            Accept("歩きは外部キーの値だけを読み、写し待ちの blob の列を読まない")
                                .Within(SyncEngineWholeScope)
                        ),
                        Out(
                            "after-failed-run",
                            Accept(
                                    "歩きはその試行で書いた行（ApplyAttempt.Written）だけを読み、前の実行の結果を読まない"
                                )
                                .Within(SyncEngineWholeScope)
                        ),
                        Out(
                            "applying-flag-left",
                            Accept("残った適用中の印は開くたびの確認が戻し、歩きは読まない")
                                .Within(SyncEngineWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Range("transport"),
                AxisAnswer.Cross(
                    "policy-mode",
                    In("collect"),
                    [
                        .. new[] { "server-wins", "last-write-wins" }.Select(level =>
                            Out(
                                level,
                                Accept(
                                        "ServerWins が送信で捨てると決めた行も、捨てる口が印を立てた行と同じ捨てる行の一覧（sw_seq）に入り、同じ DownloadOnceAsync が主キーで読んで同じ ApplyAsync の歩きへ渡す"
                                    )
                                    .Within(SyncEngineWholeScope)
                            )
                        ),
                        Out(
                            "local-wins",
                            Accept(
                                    "LocalWins は変更を捨てない（捨てる口が立てた印の行だけが捨てる行になり、Collect と同じ道）"
                                )
                                .Within(SyncEngineWholeScope)
                        ),
                        Out(
                            "refresh",
                            Accept(
                                    "洗い替えは捨てる行を主キーで読まない（DownloadOnceAsync はサーバーの行を null にし、塊の経路は取得した行を使う）。取得した行の鎖は変える前と同じ歩きが受ける"
                                )
                                .Within(SyncEngineWholeScope)
                        ),
                        Out(
                            "one-way",
                            Accept(
                                    "受信だけの実行も同じ DownloadOnceAsync と ApplyAsync を通る（送信だけの実行は適用しない）"
                                )
                                .Within(SyncEngineWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "table-shape",
                    In("self-reference"),
                    [
                        .. new[]
                        {
                            "int-key",
                            "text-key",
                            "datetime-key",
                            "value-object-key",
                            "blob-columns",
                            "versionless",
                        }.Select(level =>
                            Out(
                                level,
                                Accept(
                                        "歩きはキーのテキストと外部キーの値（ParentsOf）だけを読み、キーの型・blob の列・版の有無で分岐しない"
                                    )
                                    .Within(SyncEngineWholeScope)
                            )
                        ),
                        Out(
                            "cross-table-cycle",
                            Accept(
                                    "表をまたぐ参照も同じ ParentsOf で同じ子の索引に入り、表を区別せずに歩く（表をまたぐ深い鎖は同期のモデルの deep-* の行が同じ歩きで流す）"
                                )
                                .Within(SyncEngineWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "local-schema",
                    "歩きはエンジンの記述子の外部キーだけを読み、端末の DB のエンジンの外の表を読まない（外の表の参照で名指された親は SpareParent が保留にする）",
                    SyncEngineWholeScope
                ),
                AxisAnswer.Cross(
                    "row-origin",
                    [
                        InWith(
                            "downloaded",
                            EngineFixed(
                                "apply-attempts-discard-chain-with-fetched-tail-depth-50-stay-constant"
                            )
                        ),
                        InWith(
                            "discarded-read-by-key",
                            EngineFixed(
                                "apply-attempts-discard-chain-root-held-depth-50-stay-constant"
                            ),
                            EngineFixed(
                                "apply-attempts-discard-chain-root-held-depth-250-stay-constant"
                            )
                        ),
                    ],
                    [
                        Out(
                            "unsent",
                            Accept(
                                    "鎖になるのは適用が書く行（降ろした行と、捨てる行をキーで読んだ行）だけ。未送信の行は適用が書かずに残し、エンジンが送信で書いた行は適用の前に決着して試行が書いた行に入らない"
                                )
                                .Within(SyncEngineWholeScope)
                        ),
                    ]
                )
            ),
        ];

    /// <summary>5 回目の効果測定の同期のエンジンの項目（区切り「同期エンジンの外部キーの検査を子の表ごとに」）</summary>
    private static IEnumerable<BranchAxisItem> M5SyncEngineItems =>
        [
            AnswerOnly(
                "m5-sync-fk-check",
                "5 回目の効果測定：適用の外部キーの検査（ForeignKeyViolationsAsync）が DB 全体の PRAGMA foreign_key_check を流し、端末の DB の無関係な表の外部キーが「foreign key mismatch」で断られると、どの同期も受信も洗い替えも止まっていた。main の全部の表を子の表ごとに検査し、断られた表は、エンジンの表かエンジンの表を参照する表なら表を名指しした例外にし、ほかは飛ばす（腕：無関係な表を飛ばす・エンジンの表・ほかの外部キーでエンジンの表を参照する表・断られた外部キーでエンジンの表を参照する表）",
                SyncEngine,
                ["Direct"],
                [
                    .. NonDirectTransportsExcluded(
                        "外部キーの検査は端末の SQLite の読み取りで、転送に依らない（直結が代表）"
                    ),
                ],
                AxisAnswer.Irrelevant(
                    "statement",
                    "検査は適用の終わりに DB の表を読み、端末の書き込みの組み立て方を読まない"
                ),
                AxisAnswer.Irrelevant(
                    "timing",
                    "検査は適用のトランザクションの中で走り、実行の途中の書き込みの時点を読まない"
                ),
                AxisAnswer.Cross(
                    "intermediate-state",
                    In("held", "after-failed-run"),
                    [
                        .. OutEach(
                            Accept("検査は DB の表の外部キーだけを読み、行ごとの状態を読まない"),
                            "unsent",
                            "owed-blob",
                            "discarded",
                            "applying-flag-left"
                        ),
                    ]
                ),
                AxisAnswer.Range("transport"),
                AxisAnswer.Cross(
                    "policy-mode",
                    In("collect", "refresh", "one-way"),
                    [
                        .. OutEach(
                            Accept(
                                "ポリシーは送信の段の決着だけを変え、適用は同じ ApplyAsync の検査を通る"
                            ),
                            "server-wins",
                            "local-wins",
                            "last-write-wins"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "table-shape",
                    "検査は main の全部の表を子の表として読み、同期する表の形で分岐しない"
                ),
                AxisAnswer.Cross(
                    "local-schema",
                    In("unsynced-referrer", "unrelated-broken-fk", "related-broken-fk"),
                    []
                )
            ),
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
                ReferenceFormIrrelevant,
                AxisAnswer.Cross(
                    "change",
                    In("drop-read-column"),
                    [
                        .. PositionShiftChangesOut,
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
                ),
                AxisAnswer.Irrelevant(
                    "import-discard",
                    "名前の照合の比較器は依存の物の名前の集合を引き、取込が捨てた物（取込警告）を読まない"
                ),
                AxisAnswer.Irrelevant(
                    "table-option",
                    "名前の照合の比較器は依存の物・索引・照合順序の名前を引き、表のオプションで比べ方が変わらない"
                ),
                ExistingProblemIrrelevant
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
                ReferenceFormIrrelevant,
                AxisAnswer.Cross(
                    "change",
                    In("type-change-other-column"),
                    [
                        .. PositionShiftChangesOut,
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
                ),
                AxisAnswer.Irrelevant(
                    "import-discard",
                    "作り直しを止める物（SqliteRebuildBlockers）は取込警告と別の入力で、取込が捨てた物の水準で集め方が変わらない（両方を持つ表は規則の表の順で取込が捨てた物が名指しする＝期待の行 realdb-selection-order-rebuild-of-table-discarded-and-blocked-is-named-as-import-discarded）"
                ),
                AxisAnswer.Irrelevant(
                    "table-option",
                    "作り直しを止める物は索引・生成列の原文から集め、表のオプションを読まない"
                ),
                ExistingProblemIrrelevant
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
                ),
                AxisAnswer.Irrelevant(
                    "local-schema",
                    "確認は状態の表と同期する表のトリガーだけを読み、エンジンの外の表とその外部キーを読まない"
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
                ),
                AxisAnswer.Irrelevant(
                    "local-schema",
                    "送信の失敗の分類はサーバーへの書き込みの例外とサーバーの状態を読み、端末の DB のエンジンの外の表を読まない"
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
                ),
                AxisAnswer.Irrelevant(
                    "local-schema",
                    "仮の記録は行の状態の表だけを書き、端末の DB のエンジンの外の表を読まない"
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
                ),
                AxisAnswer.Irrelevant(
                    "local-schema",
                    "決着は行の状態の表と同期する表の行だけを読み書きし、端末の DB のエンジンの外の表を読まない"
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

    // ---- 結び済みの項目：4 回目の効果測定の値の束縛と翻訳器の直し残し（reviews/review-measure4-2026-11-28.md の節
    // 「v4-xbind-xtranslator の仕分け」）。区切り fix-binding-m4 のフェーズ 1 で生成の表に水準と指摘のセルを足して結び、フェーズ 2 で直した ----

    /// <summary>値の束縛の 4 回目の効果測定の結び済みの項目（式の本体で返す＝静的な初期化の順に依らない）</summary>
    private static IEnumerable<BranchAxisItem> BindingM4Items =>
        [
            BoundFixed(
                "4xt2",
                "NULL 許容の値オブジェクトの列の順序比較（手書きの LINQ）を翻訳器が col < @p にし、C# の値オブジェクトの順序の演算子（null を最小とみなす）が当てる NULL の行を SQL の 3 値で外す（4XT2・修正 6595de86 が簡易 DSL の発行器の側だけ直した直し残し）。EF Core 版の 5 方言の同じ形は、生成の表の既知の失敗の Pending efcore-value-object-ordering-nulls と、述語の表の手書きの演算子の行の Pending efcore-value-object-hand-written-operator が受ける（直す区切りは区切り「台帳の EF Core の Pending の解除」）",
                ValueBinding,
                new BranchBinding(
                    BindingTable,
                    [new("ColumnShape", "value-object"), new("Comparison", "less")],
                    "4xt2-vo-ratio-less-value",
                    ["AdoSqlServer", "AdoSqlite"],
                    "vo-ordering-null-as-smallest",
                    []
                ),
                QuickErBindingJudge,
                AxisAnswer.Cross(
                    "column-type",
                    In(
                        "floating",
                        "decimal",
                        "money",
                        "date",
                        "datetime2",
                        "datetime",
                        "smalldatetime"
                    ),
                    [
                        .. OutEach(
                            Accept(
                                "順序の演算子の null の扱いは内包型に依らない ValueObjectComparisons.CompareOrdered の 1 か所（_01_ValueObjects.scriban）で、値オブジェクトのフィクスチャ（TranslatorParityVoFixtureDefinition）は probes の列だけを値オブジェクトにし、int・bigint・time の列を持たない。同じ腕を decimal・浮動小数点・日時の列が照らす"
                            ),
                            "int",
                            "bigint",
                            "time"
                        ),
                        .. OutEach(
                            Accept(
                                "順序の演算子を持つのは数と日時の値オブジェクト（ValueObjectOrderedBase）だけで、bool・文字列・バイナリの値オブジェクトに < は無い"
                            ),
                            "bit",
                            "string",
                            "binary"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    [InWith("null-value", Bind("ValuePool", "null-value-object"))],
                    [
                        .. OutEach(
                            Accept(
                                "null を最小とみなすかは比べる値が null かだけで決まり（CompareOrdered）、null でない値の端を読まない"
                            ),
                            "datetime-kind",
                            "time-of-day",
                            "off-step",
                            "range-edge",
                            "fraction",
                            "integral-decimal",
                            "changed-by-cast",
                            "non-ascii",
                            "bool"
                        ),
                        Out(
                            "beyond-single-precision",
                            Accept(
                                "単精度の値は null の扱いに当たらない（値が null かだけで決まる）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-count",
                    In("single"),
                    [
                        .. OutEach(
                            Accept(
                                "順序の演算子は単一の値とだけ組む（リストを < で比べられない＝isValid）"
                            ),
                            "list",
                            "array"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    In("captured"),
                    [
                        QuickErArmJsonCollection,
                        .. OutEach(
                            Accept(
                                "値の側は Evaluate が評価してから比べ（_05_QueryPipeline.scriban の EvaluateValue）、null の扱いは評価した値が null かだけで決まるので、値の式の形を読まない"
                            ),
                            "constant",
                            "method-call",
                            "lambda"
                        ),
                        .. OutEach(
                            Accept(
                                "数・char の値から値オブジェクトへの暗黙の変換は無い（isValid）"
                            ),
                            "narrowing-cast",
                            "implicit-char"
                        ),
                        .. OutEach(
                            Accept("コレクションの Contains は順序の演算子でない"),
                            "immutable-array",
                            "comparer-set",
                            "boxed"
                        ),
                        ScopedOut(
                            "user-contains-receiver",
                            "自前の Contains を持つ利用者の型の受け手は Contains の受け手の判定（項目 tl2）で、順序の演算子を通らない"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("value-object"),
                    [
                        QuickErArmComputedInteger,
                        Out(
                            "plain",
                            Accept(
                                "値オブジェクトでない列の順序比較は、C# も null と比べず（Nullable の < は null で偽）SQL の 3 値と同じ答えで、null を最小とみなすのは値オブジェクトの演算子だけ（CompareOrdered）"
                            )
                        ),
                        .. OutEach(
                            Accept("値オブジェクトの列は列の側の変換を持たない（isValid）"),
                            "preserving-conversion",
                            "narrowing-cast",
                            "sign-cast"
                        ),
                        Out(
                            "date-part",
                            Accept(
                                "日付部品は値オブジェクトの .Value を外した DateTime の比べで、値オブジェクトの順序の演算子を通らない"
                            )
                        ),
                        Out(
                            "column-to-column",
                            LevelReason.Pending(
                                ValueObjectPredicateSlice,
                                "値オブジェクトの別々の列どうしの順序比較（片方だけが NULL の行の null の扱い）は、値オブジェクトのフィクスチャに同じ値オブジェクトの型の列が 2 本無いので作れない（同じ列どうしは述語の表の行 vo-ratio-column-* が照らす）"
                            )
                        ),
                        Out(
                            "navigation",
                            Accept(
                                "ナビゲーションは翻訳器が翻訳不能として断り、順序の比較に入らない"
                            )
                        ),
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "手書きの [Column] の値オブジェクトの列の順序比較は、述語の表と生成の表の図に無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    [
                        .. In("ordering"),
                        InRows(
                            "equal",
                            "vo-bin-generated-equals-value",
                            "vo-xy-user-equality-value",
                            "vo-xy-user-equality-null-variable",
                            "vo-group-user-equals-operator",
                            "vo-ansi-base-only-equals-operator"
                        ),
                        InRows(
                            "not-equal",
                            "vo-xy-user-equality-not-equals-value",
                            "vo-xy-user-equality-not-equals-null-variable"
                        ),
                        InRows(
                            "equals-method",
                            "vo-group-user-equals-method",
                            "vo-ansi-base-only-equals-method"
                        ),
                        InRows(
                            "equals-object",
                            "vo-group-user-equals-object",
                            "vo-ratio-equals-object"
                        ),
                    ],
                    [
                        .. OutEach(Accept("IN・NOT IN は順序の比較でない"), "in", "not-in"),
                        Out("string-match", Accept("文字列一致は順序の比較でない")),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query", "execute-delete"),
                    [
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                        IncludeKeepsWhere,
                    ]
                ),
                HandWrittenOnly(
                    "発行器は NULL 許容の値オブジェクトの列の順序比較に「列が NULL でない」を足す（修正 6595de86・項目 fix-0924）ので、null を最小とみなして NULL の行に当てる形を書かない"
                ),
                AxisAnswer.Cross(
                    "writer",
                    [
                        InRows(
                            "generated",
                            "vo-bin-generated-equals-value",
                            "vo-bin-generated-list-contains"
                        ),
                        InRows("user-partial"),
                        InRows(
                            "base-operator",
                            "vo-ratio-user-ordered-raw-greater",
                            "vo-ratio-user-ordered-raw-less-negated"
                        ),
                        InRows("equals-override"),
                    ],
                    [
                        ScopedOut(
                            "conversion-operator",
                            "利用者の変換の演算子を値の側に置くと、QuickER 版の SQL Server・SQLite の翻訳器は VisitComparison で値を EvaluateValue に渡し、値を保たない変換（利用者の変換を含む）を書いたとおりに C# で評価してから、捕捉した値と同じ値オブジェクトの順序の腕（ValueObjectOrdering）で訳す。列の側に置くと ClassifyConversion が Opaque に分け、ColumnConversionsSql が変換を名指しして断る。値の側の変換を書いたとおりに評価する形は値の束縛の生成の表の行 xt4-value-narrowing-cast-equal・xt4-value-narrowing-cast-in-list、列の側の利用者の変換の断りは行 vo-xy-user-conversion-to-string・user-conversion-date-part-fiscal-year が固定する。インメモリは C# の式を評価し、EF Core 版は QuickER 版の翻訳器を通らない"
                        ),
                        ScopedOut(
                            "comparer",
                            "比較子は Contains の受け手が持つもので、順序の演算子でない（項目 4xt3）"
                        ),
                        ScopedOut(
                            "string-comparison-argument",
                            "StringComparison は Equals のメソッドの引数で、順序の演算子でない（項目 4xt4）"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "negation",
                    [
                        InRows("affirmative"),
                        InRows(
                            "negated-nullable",
                            "vo-ratio-user-ordered-raw-less-negated",
                            "vo-ratio-user-ordered-raw-greater-negated"
                        ),
                    ],
                    [
                        ScopedOut(
                            "negated",
                            "NOT NULL の列の否定は NULL の行を持たず、null を最小とみなす扱いに当たらない（値オブジェクトの列の否定は negated-nullable）"
                        ),
                        .. ShortCircuitFoldOut(
                            "値オブジェクトの列の順序比較",
                            ShortCircuitNullValue
                        ),
                    ]
                ),
                ScopedIrrelevant(
                    "driver",
                    "QuickER 版の null の扱いは翻訳器が組む条件（IS NULL の補い）で決まり、ドライバの性質を読まない（比べる値は内包型の列の型で束縛する）。インメモリは C# の演算子を評価し、EF Core 版は値オブジェクトの列を流さない"
                ),
                AxisAnswer.Range("backend")
            ),
            BoundFixed(
                "4xt3",
                "既定でない比較器を渡した集合（HashSet）のインスタンスの Contains を、翻訳器が比較器を見ずに値の IN にし、C# が比較器で等しいとみなす行を落とす（4XT3。静的な Contains の 3 引数の形は比較器があれば断る）。中身の比較器へ委ねる包み（dict.AsReadOnly().Keys・SortedList<,>.Keys・ReadOnlySet<T>）は比較器を読めずに素の IN にしていた（黙って違う行を返す）。この区切りでは直さず、区切り「QuickER 版の翻訳の取り残し」で答える Contains の許可リストにして直した（項目 tl2）",
                ValueBinding,
                new BranchBinding(
                    BindingTable,
                    [new("ValueShape", "comparer-set")],
                    "4xt3-int-in-comparer-set",
                    ["AdoSqlite", "AdoSqlServer"],
                    "comparer-set-refused",
                    []
                ),
                QuickErBindingJudge,
                AxisAnswer.Cross(
                    "column-type",
                    In(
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
                        "floating"
                    ),
                    []
                ),
                ScopedIrrelevant(
                    "value-pool",
                    "QuickER 版の SQL Server・SQLite の翻訳器が IN にするか名指しで断るかは、受け手の型（System.Linq の演算子の結果は断る）と比較器の型（既定の等値と、値の順で比べる型の Comparer<T>.Default だけを既定とみなす）だけで決まり（_05_QueryPipeline.scriban の ContainsComparer・IsDefaultComparer）、要素の値の端を読まない。インメモリは C# の Contains を評価し、EF Core 版は受け手の比較器を見ずに値の IN にするか翻訳できない式として断り、どちらも要素の値の端で分かれない"
                ),
                AxisAnswer.Cross(
                    "value-count",
                    In("list"),
                    [
                        Out("single", Accept("単一の値は Contains を持たない")),
                        ScopedOut(
                            "array",
                            "配列は比較器を持たない。静的な Contains の 3 引数の形に渡した比較器は、QuickER 版の SQL Server・SQLite の翻訳器が既定の比較器と認めるもの（null・既定の等値・値の順で比べる型の Comparer<T>.Default）のほかを名指しで断る（_05_QueryPipeline.scriban の RefuseComparer・IsDefaultComparer）ので、比較器の腕は集合のインスタンスの Contains と同じ（行 comparer-default-int-comparer-static-null-comparer-contains・comparer-sorted-object-set-static-null-comparer-contains）。インメモリは C# の Contains を評価し、EF Core 版の生成のコードは比較器が null の静的な 3 引数の Contains を翻訳できない式として断る（同じ 2 行）"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    [
                        // 値の順で比べる型の Comparer<T>.Default は IN、そのほかの既定の順序の比較器は名指しで断る
                        InRows(
                            "comparer-set",
                            "comparer-contravariant-object-comparer-contains",
                            "comparer-sorted-object-set-contains",
                            "comparer-default-int-comparer-contains",
                            "comparer-user-comparable-default-contains",
                            "comparer-default-date-comparer-contains",
                            "comparer-default-enum-comparer-contains",
                            "comparer-default-bool-comparer-contains",
                            "comparer-default-offset-comparer-contains",
                            "comparer-default-clock-comparer-contains",
                            "comparer-default-string-sorted-set-contains",
                            "vo-ratio-sorted-set-contains"
                        ),
                        // System.Linq の演算子の結果は名指しで断り、受け手そのものが返る演算子（Cast・Concat・OfType）は受け手で決まる
                        InRows(
                            "captured",
                            "contains-receiver-linq-comparer-order-by",
                            "contains-receiver-linq-comparer-distinct",
                            "contains-receiver-linq-comparer-where",
                            "contains-receiver-linq-default-order-by",
                            "contains-receiver-linq-default-reverse",
                            "contains-receiver-linq-default-distinct",
                            "contains-receiver-linq-comparer-union",
                            "contains-receiver-linq-default-union",
                            "contains-receiver-linq-comparer-append",
                            "contains-receiver-linq-default-append",
                            "contains-receiver-linq-comparer-prepend",
                            "contains-receiver-linq-default-prepend",
                            "contains-receiver-linq-comparer-default-if-empty",
                            "contains-receiver-linq-default-default-if-empty",
                            "contains-receiver-linq-default-cast",
                            "contains-receiver-linq-default-concat",
                            "contains-receiver-linq-default-where",
                            "contains-receiver-linq-comparer-select",
                            "contains-receiver-linq-default-select",
                            "contains-receiver-linq-comparer-skip",
                            "contains-receiver-linq-default-skip",
                            "contains-receiver-linq-comparer-take",
                            "contains-receiver-linq-default-take",
                            "contains-receiver-linq-default-of-type"
                        ),
                    ],
                    [
                        QuickErArmJsonCollection,
                        ScopedOut(
                            "user-contains-receiver",
                            "答える Contains が利用者の型の受け手は、許可リストの外として受け手の判定（項目 tl2）が比較器を読む前に断る"
                        ),
                        .. ScopedOutEach(
                            "比較器を持たない値と ImmutableArray は既定の等値で比べ、QuickER 版の SQL Server・SQLite の IN と C# の答えが同じ（比較器を読むのは受け手の判定 ContainsComparer で、受け手の比較器の型だけで決まる＝_05_QueryPipeline.scriban）。インメモリは C# の Contains を評価し、EF Core 版は QuickER 版の受け手の判定を通らず、EF Core が翻訳する",
                            "constant",
                            "method-call",
                            "lambda",
                            "narrowing-cast",
                            "implicit-char",
                            "immutable-array"
                        ),
                        Out(
                            "boxed",
                            Accept(
                                "要素の型が object の並びは比較器を持たない（要素の実行時の型を見ない形は項目 4xt5）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain", "preserving-conversion", "date-part", "sign-cast", "value-object"),
                    [
                        QuickErArmComputedInteger,
                        Out(
                            "narrowing-cast",
                            Accept(
                                "列の側の値を変える変換は翻訳器が名指しで断り（_05_QueryPipeline.scriban の ColumnConversionsSql）、比較器の腕に入らない"
                            )
                        ),
                        Out(
                            "column-to-column",
                            Accept("列どうしの比べは集合の Contains にならない")
                        ),
                        Out(
                            "navigation",
                            Accept(
                                "ナビゲーションは翻訳器が翻訳不能として断り、IN の分岐に入らない"
                            )
                        ),
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "手書きの [Column] の列と比較器を持つ集合は、述語の表と生成の表の図に無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("in", "not-in"),
                    [
                        .. OutEach(
                            Accept(
                                "比較器を持つ集合の Contains は IN・NOT IN とだけ組む（isValid）"
                            ),
                            "equal",
                            "not-equal",
                            "ordering",
                            "string-match",
                            "equals-method",
                            "equals-object"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query", "execute-delete"),
                    [
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                        IncludeKeepsWhere,
                    ]
                ),
                HandWrittenOnly(
                    "発行器は IN のリストを ToList() で List へ持ち上げ（src/QuickER.CodeGen.CSharp/Queries/QueryConditionCSharpEmitter.cs の LiftList）、比較器を持つ集合を書かない"
                ),
                AxisAnswer.Cross(
                    "writer",
                    [
                        // 静的な 3 引数の null の比較器は集合の比較器で決まり、受け手そのものが返る LINQ の演算子は受け手の比較器で断る
                        InRows(
                            "comparer",
                            "comparer-user-comparable-default-contains",
                            "contains-receiver-linq-comparer-reverse",
                            "comparer-sorted-object-set-static-null-comparer-contains",
                            "comparer-default-int-comparer-static-null-comparer-contains",
                            "contains-receiver-linq-comparer-cast",
                            "contains-receiver-linq-comparer-concat",
                            "contains-receiver-linq-comparer-of-type"
                        ),
                        InRows("equals-override", "vo-group-user-equals-hash-set-contains"),
                    ],
                    [
                        .. ScopedOutEach(
                            "比較器の腕は集合が持つ比較器（既定の比較器と認める型か、名指しで断るか）だけで決まり、要素の型の演算子を読まない（Equals の上書きは既定の比較器が呼ぶので水準 equals-override で照らす）",
                            "generated",
                            "user-partial",
                            "base-operator"
                        ),
                        ScopedOut(
                            "conversion-operator",
                            "受け手を利用者の変換の演算子で集合にすると、QuickER 版の SQL Server・SQLite の翻訳器は UnwrapCollection で変換を外さず（外すのは透過の変換と .NET の span の変換だけ）、BuildInClause が受け手を書いたとおりに評価した集合の Contains を ContainsComparer で読み、既定でない比較器を RefuseComparer が名指しして断る。受け手の利用者の変換を評価する形は行 contains-receiver-user-conversion-to-list、評価した集合の比較器の断りは行 comparer-sorted-set-contains・comparer-set-not-contains が固定する。インメモリは C# の式を評価し、EF Core 版は QuickER 版の翻訳器を通らない"
                        ),
                        ScopedOut(
                            "string-comparison-argument",
                            "StringComparison は Equals のメソッドの引数で、集合の比較器の腕に当たらない（項目 4xt4）"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "negation",
                    [InRows("affirmative"), InRows("negated", "comparer-set-not-contains")],
                    [
                        ScopedOut(
                            "negated-nullable",
                            "比較器を持つ集合の Contains の否定は、QuickER 版の SQL Server・SQLite の翻訳器で、Not の腕が BuildInClause を negate つきで呼び、BuildInClause は否定と列の NULL 許容を読む前に、答える Contains の比較器（ContainsComparer）を RefuseComparer が名指しして断るので、NULL 許容の列でも NOT NULL の列の否定と同じ断りになる。否定の断りは行 comparer-set-not-contains が固定する。インメモリは C# の式を評価し、EF Core 版は QuickER 版の翻訳器を通らない"
                        ),
                        .. ShortCircuitFoldOut(
                            "比較器を持つ集合の Contains",
                            ShortCircuitNullReceiver
                        ),
                    ]
                ),
                ScopedIrrelevant(
                    "driver",
                    "QuickER 版の比較器の腕は受け手の型と集合の比較器の型で決まり（System.Linq の演算子の結果と、既定の比較器と認めない比較器は名指しで断る）、ドライバの性質を読まない（IN の要素の束縛は列の型の腕）。インメモリは C# の Contains を評価し、EF Core 版は比較器を見ずに値の IN にするか翻訳できない式として断る"
                ),
                AxisAnswer.Range("backend")
            ),
            BoundFixed(
                "4xt4",
                "Equals のメソッドの形（x.Col.Equals(v)）が == の方言の補い（SQL Server の範囲の外の TimeSpan の畳み・SQLite の AsFloatingColumn と IntegralDecimalComparison）を通らず、日付部品を受け手にした Equals は翻訳器が断る（4XT4・区切り TS・DF・値のプールの P1 の直し残し）。引数の側の日付部品（x.At.Year.Equals(x.Other.Year)）は引数を列だけで読むので断っていた（== の形は訳せる。退行でない取り残し）。この区切りでは直さず、区切り「QuickER 版の翻訳の取り残し」で引数も OperandSql で読んで == へ組み直して直した（項目 tl3）",
                ValueBinding,
                new BranchBinding(
                    BindingTable,
                    [new("ColumnShape", "date-part"), new("Comparison", "equals-method")],
                    "4xt4-date-equals-method-date-part",
                    ["AdoSqlite", "AdoSqlServer"],
                    "equals-routed-as-comparison",
                    []
                ),
                QuickErBindingJudge,
                AxisAnswer.Cross(
                    "column-type",
                    [
                        .. In(
                            "date",
                            "datetime2",
                            "datetime",
                            "smalldatetime",
                            "int",
                            "bigint",
                            "decimal",
                            "money",
                            "floating",
                            "bit",
                            "string"
                        ),
                        InWith("time", Predicate("time-out-of-day-equals-method")),
                        InRows(
                            "binary",
                            "binary-equals-method-value",
                            "binary-not-equals-method-value",
                            "binary-fixed-equals-method-short-value"
                        ),
                    ],
                    []
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    [
                        .. In(
                            "range-edge",
                            "integral-decimal",
                            "off-step",
                            "time-of-day",
                            "fraction"
                        ),
                        // 序数の比べ方は訳し（SQL Server は列の照合順序で比べる＝docs/code-generation-queries.md「Letter case, whitespace, and date parts」の
                        // 照合順序の既知の割り切り）、カルチャの比べ方は名指しで断る
                        InRows(
                            "non-ascii",
                            "string-equals-ordinal-ignore-case-soft-hyphen",
                            "string-equals-ordinal-ignore-case-decomposed",
                            "string-equals-current-culture-soft-hyphen",
                            "string-equals-current-culture-decomposed",
                            "string-equals-invariant-culture-soft-hyphen",
                            "string-equals-invariant-culture-decomposed",
                            "string-equals-current-culture-ignore-case-soft-hyphen",
                            "string-equals-current-culture-ignore-case-decomposed",
                            "string-equals-invariant-culture-ignore-case-soft-hyphen",
                            "string-equals-invariant-culture-ignore-case-decomposed"
                        ),
                    ],
                    [
                        Out(
                            "datetime-kind",
                            Accept(
                                "QuickER 版の SQL Server・SQLite の束縛は Kind を読まず、Equals も == も同じ AddParameter で束縛する"
                            )
                        ),
                        Out(
                            "changed-by-cast",
                            Accept(
                                "値の側の変換は Equals の引数も Evaluate が変換ごと評価する（_05_QueryPipeline.scriban の TryGetEquals の Evaluate(eqArg)・項目 xt4）"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "文字列・bool の値の束縛は AddParameter の 1 か所で、Equals も == も同じ口を通り、方言の補い（範囲の外の TimeSpan・浮動小数点・整数と decimal）を持たない"
                            ),
                            "bool"
                        ),
                        Out(
                            "null-value",
                            AcceptAll(
                                "null の値の Equals は == と別の腕で決まる（QuickER 版は束縛せずに受け手の型で決める _05_QueryPipeline.scriban の EqualsComparison の IsNullValue、インメモリは C# の評価、EF Core 版は EF Core の翻訳）。項目 m6api-a2-equals-null-sensitive が照らす"
                            )
                        ),
                        Out(
                            "beyond-single-precision",
                            LevelReason.Pending(
                                DslUnitSlice,
                                "real の列の Equals と単精度で正確でない double は、値の束縛の生成の表の図に無い（簡易 DSL の総当たりの単位だけが持つ）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-count",
                    In("single"),
                    [
                        .. OutEach(
                            Accept("Equals は単一の値だけを受ける（isValid）"),
                            "list",
                            "array"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    In("captured", "constant", "method-call"),
                    [
                        QuickErArmJsonCollection,
                        Out(
                            "lambda",
                            Accept(
                                "ラムダを含む値は Evaluate が評価してから Equals の引数になり、captured と同じ腕（_05_QueryPipeline.scriban の TryGetEquals）"
                            )
                        ),
                        Out(
                            "narrowing-cast",
                            Accept(
                                "値の側の変換は Evaluate が変換ごと評価する（_05_QueryPipeline.scriban の TryGetEquals の Evaluate(eqArg)・項目 xt4）"
                            )
                        ),
                        Out(
                            "implicit-char",
                            Accept(
                                "char の値は型つきの Equals(int) でコンパイラが int へ変換した引数になり、Evaluate が変換ごと評価する（項目 xb3）"
                            )
                        ),
                        .. OutEach(
                            Accept("コレクションの Contains は Equals のメソッドの形でない"),
                            "immutable-array",
                            "comparer-set",
                            "boxed"
                        ),
                        ScopedOut(
                            "user-contains-receiver",
                            "自前の Contains を持つ利用者の型の受け手は Contains の受け手の判定（項目 tl2）で、Equals のメソッドの形でない"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain", "preserving-conversion", "date-part", "sign-cast", "value-object"),
                    [
                        QuickErArmComputedInteger,
                        Out(
                            "narrowing-cast",
                            Accept(
                                "列の側の値を変える変換は翻訳器が名指しで断る（_05_QueryPipeline.scriban の ColumnConversionsSql・項目 xt4）"
                            )
                        ),
                        Out(
                            "column-to-column",
                            Accept(
                                "列どうしの Equals は a = b で、NULL の扱いは docs の既知の割り切り（_05_QueryPipeline.scriban の VisitComparison の remarks。x.A != x.B と書けば補いを通る）"
                            )
                        ),
                        Out(
                            "navigation",
                            Accept(
                                "ナビゲーションは翻訳器が翻訳不能として断り、Equals の分岐に入らない"
                            )
                        ),
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "手書きの [Column] の列の Equals のメソッドの形は、述語の表と生成の表の図に無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("equals-method", "equals-object", "equal", "not-equal"),
                    [
                        .. OutEach(
                            Accept("Equals は等値だけで、順序・IN・文字列一致の形を持たない"),
                            "ordering",
                            "in",
                            "not-in",
                            "string-match"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query", "execute-delete"),
                    [
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                        IncludeKeepsWhere,
                    ]
                ),
                HandWrittenOnly(
                    "発行器は等値を演算子で書き、Equals の呼び出しを書かない（src/QuickER.CodeGen.CSharp/Queries/QueryConditionCSharpEmitter.cs に Equals( の出力が無い）"
                ),
                AxisAnswer.Cross(
                    "writer",
                    [
                        InRows("generated", "vo-ratio-equals-method"),
                        // カルチャの StringComparison（CurrentCulture・InvariantCulture とその IgnoreCase）は名指しで断る
                        InRows(
                            "string-comparison-argument",
                            "string-equals-ordinal-ignore-case-decomposed",
                            "static-string-equals-ordinal-upper-case",
                            "string-equals-current-culture-soft-hyphen",
                            "string-equals-current-culture-decomposed",
                            "string-equals-current-culture-upper-case",
                            "string-equals-invariant-culture-soft-hyphen",
                            "string-equals-invariant-culture-decomposed",
                            "string-equals-invariant-culture-upper-case",
                            "string-equals-current-culture-ignore-case-soft-hyphen",
                            "string-equals-current-culture-ignore-case-decomposed",
                            "string-equals-current-culture-ignore-case-upper-case",
                            "string-equals-invariant-culture-ignore-case-soft-hyphen",
                            "string-equals-invariant-culture-ignore-case-decomposed",
                            "string-equals-invariant-culture-ignore-case-upper-case"
                        ),
                        InRows("user-partial", "vo-xy-user-equals-string-negated"),
                        InRows(
                            "equals-override",
                            "vo-group-user-equals-method",
                            "vo-ansi-base-only-equals-method"
                        ),
                    ],
                    [
                        ScopedOut(
                            "base-operator",
                            "Equals のメソッドの形は順序の演算子を通らない（基底の順序の演算子は項目 4xt2）"
                        ),
                        ScopedOut(
                            "comparer",
                            "比較子は Contains の受け手が持つもので、Equals のメソッドの形に当たらない（項目 4xt3）"
                        ),
                        ScopedOut(
                            "conversion-operator",
                            "利用者の変換の演算子を Equals の引数に置くと、QuickER 版の SQL Server・SQLite の翻訳器は EqualsComparison で引数を Evaluate に渡して書いたとおりに C# で評価し、捕捉した値と同じ Equals の腕で訳す。受け手に置くと、TryGetEquals が受け手を OperandSql で読み、ClassifyConversion の Opaque の変換を ColumnConversionsSql が名指しして断る。値の側の変換を書いたとおりに評価する形は値の束縛の生成の表の行 xt4-value-narrowing-cast-equal、列の側の利用者の変換の断りは行 vo-xy-user-conversion-to-string・user-conversion-date-part-fiscal-year が固定する。インメモリは C# の式を評価し、EF Core 版は QuickER 版の翻訳器を通らない"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "negation",
                    [
                        InRows("affirmative"),
                        InRows("negated", "vo-xy-user-equals-string-negated"),
                        // 否定の腕も同じ比べ方の判定を通る（NULL 許容の Name を != null で守った行。序数は訳し、カルチャは名指しで断る）
                        InRows(
                            "negated-nullable",
                            "equals-method-nullable-columns-negated",
                            "string-equals-ordinal-negated-soft-hyphen",
                            "string-equals-ordinal-ignore-case-negated-soft-hyphen",
                            "string-equals-current-culture-negated-soft-hyphen",
                            "string-equals-invariant-culture-negated-soft-hyphen",
                            "string-equals-current-culture-ignore-case-negated-soft-hyphen",
                            "string-equals-invariant-culture-ignore-case-negated-soft-hyphen"
                        ),
                    ],
                    [.. ShortCircuitFoldOut("Equals のメソッドの形", ShortCircuitNullValue)]
                ),
                AxisAnswer.Cross(
                    "driver",
                    [
                        InRows("sqlclient", "time-out-of-day-equals-method"),
                        InRows("microsoft-data-sqlite"),
                    ],
                    [
                        .. EfCoreDriversOut(
                            "照らす範囲は QuickER 版の 2 つで、EF Core 版の Equals は EF Core が翻訳して QuickER 版の方言の補いを通らない"
                        ),
                    ]
                ),
                AxisAnswer.Range("backend")
            ),
            BoundFixed(
                "4xt5",
                "要素の静的な型が object の並びの Contains と、自分の列を広げた Equals(object) を、実行時の型を見ずに値の比較へ翻訳する（4XT5・xt2 の直し残し）。区切り fix-binding-m4 のフェーズ 2 の直し（型の違う要素を飛ばす）で、受け手を列挙しても比べる値が出ない Contains（ILookup・KeyedCollection・非ジェネリックの辞書の Contains(key)）の要素が全部飛び、前は例外で止まっていた形が黙って 1 = 0 になる退行が生じた。フェーズ 3 で、受け手が IEnumerable<引数の型>（か非ジェネリックの IList）を実装するときだけ IN にし、ほかは翻訳できない式として断るようにして直した（受け手の形の水準 contains-receiver-*）",
                ValueBinding,
                new BranchBinding(
                    BindingTable,
                    [new("ValueShape", "boxed")],
                    "xt2-object-array-other-type",
                    ["AdoSqlite", "AdoSqlServer"],
                    "boxed-element-type-respected",
                    []
                ),
                QuickErBindingJudge,
                AxisAnswer.Cross(
                    "column-type",
                    In("int", "bigint", "decimal", "money", "floating", "bit"),
                    [
                        .. OutEach(
                            LevelReason.Accepted(
                                "日時の列の object の並びは同じ型の DateTime を並べる。同じ瞬間を表す実行時の型の違う値をどの実装先も同じに比べる型が無く、要素の実行時の型を見ない分岐は TryGetIn の 1 か所で列の型の腕を持たないので、数と bool の列の違う型の要素で照らす",
                                "TranslatorParityBindingRows/boxed-datetime-other-type"
                            ),
                            "date",
                            "datetime2",
                            "datetime",
                            "smalldatetime"
                        ),
                        .. OutEach(
                            Accept(
                                "要素の実行時の型を見ない分岐は TryGetIn・BuildInClause の 1 か所で列の型の腕を持たず（_05_QueryPipeline.scriban の TryGetIn）、生成の表の図に無い time・文字列・バイナリの列でも同じ腕を通る"
                            ),
                            "time",
                            "string",
                            "binary"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "value-pool",
                    "等しいとみなすかは要素の実行時の型と列の CLR 型の違いだけで決まり、値の端を読まない"
                ),
                AxisAnswer.Cross(
                    "value-count",
                    In("list", "array"),
                    [
                        Out(
                            "single",
                            Accept("要素の型が object の並びは Contains の形だけ（isValid）")
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    [
                        InRows(
                            "boxed",
                            "boxed-value-type-equals-self",
                            "boxed-value-type-list-contains-other-type"
                        ),
                        InRows("user-contains-receiver", "contains-receiver-array-list-subclass"),
                    ],
                    [
                        QuickErArmJsonCollection,
                        .. OutEach(
                            Accept(
                                "要素の静的な型が列の型の並び・値は、コンパイラが要素を列の型へそろえるので実行時の型が違わない"
                            ),
                            "captured",
                            "constant",
                            "method-call",
                            "lambda",
                            "narrowing-cast",
                            "implicit-char",
                            "immutable-array"
                        ),
                        Out(
                            "comparer-set",
                            Accept("比較器を持つ集合の形は項目 4xt3（要素の型は列の型）")
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    [
                        .. In("plain", "preserving-conversion", "sign-cast", "value-object"),
                        InWith(
                            "column-to-column",
                            Predicate("int-key-equals-object-own-column-widened")
                        ),
                    ],
                    [
                        QuickErArmComputedInteger,
                        Out(
                            "date-part",
                            Accept(
                                "日付部品は日時の値で、object の並びの日時は同じ型の DateTime を並べる（作らない形 boxed-datetime-other-type）"
                            )
                        ),
                        Out(
                            "narrowing-cast",
                            Accept(
                                "列の側の値を変える変換は翻訳器が名指しで断る（_05_QueryPipeline.scriban の ColumnConversionsSql）"
                            )
                        ),
                        Out(
                            "navigation",
                            Accept(
                                "ナビゲーションは翻訳器が翻訳不能として断り、IN の分岐に入らない"
                            )
                        ),
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "封印されていない型の手書きの [Column] の列（IsOtherTypeForEqualsObject が畳まない）と object の並びは、述語の表と生成の表の図に無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("in", "not-in", "equals-object"),
                    [
                        .. OutEach(
                            Accept(
                                "== と型つきの Equals はコンパイラが値を列の型へそろえ、実行時の型が違わない（実行時の型を見ないのは object の並びの Contains と列どうしの Equals(object) の腕だけ）"
                            ),
                            "equal",
                            "not-equal",
                            "equals-method"
                        ),
                        .. OutEach(
                            Accept("順序と文字列一致は object の並びも Equals(object) も持たない"),
                            "ordering",
                            "string-match"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query", "execute-delete"),
                    [
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                        IncludeKeepsWhere,
                    ]
                ),
                HandWrittenOnly(
                    "発行器は IN のリストを要素の型つきの List へ持ち上げ（src/QuickER.CodeGen.CSharp/Queries/QueryConditionCSharpEmitter.cs の LiftList）、object の並びと Equals を書かない"
                ),
                AxisAnswer.Cross(
                    "writer",
                    [
                        InRows(
                            "generated",
                            "boxed-value-type-equals-self",
                            "vo-boxed-list-contains-generated-other-type"
                        ),
                        InRows("equals-override", "boxed-list-contains-user-equals-element"),
                    ],
                    [
                        ScopedOut(
                            "user-partial",
                            "利用者が partial に書いた演算子は object の並びの Contains と Equals(object) が呼ばず（既定の等値は Equals）、要素の判定は要素の実行時の型と列の型で決まる"
                        ),
                        ScopedOut(
                            "base-operator",
                            "基底の型の順序の演算子は Contains と Equals(object) が呼ばない"
                        ),
                        ScopedOut(
                            "conversion-operator",
                            "並びの式は、要素を作る利用者の変換も受け手を変える利用者の変換も、QuickER 版の SQL Server・SQLite の翻訳器で UnwrapCollection が外さず、BuildInClause が Evaluate で書いたとおりに C# で評価してから、評価した要素を捕捉した並びの要素と同じく 1 つずつ実行時の型と null で読む（要素の型が Equals を上書きした形は水準 equals-override）。受け手の利用者の変換を評価する形は行 contains-receiver-user-conversion-to-list、評価した要素の読み方は行 boxed-list-contains-other-type・boxed-array-with-null-contains が固定する。インメモリは C# の式を評価し、EF Core 版は QuickER 版の翻訳器を通らない"
                        ),
                        ScopedOut(
                            "comparer",
                            "比較器を持つ集合の Contains は項目 4xt3 の腕で、要素の型が object の並びの腕に当たらない"
                        ),
                        ScopedOut(
                            "string-comparison-argument",
                            "StringComparison を渡すのは Equals(string, StringComparison) で、Equals(object) の要素の型の腕に当たらない（項目 4xt4）"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "negation",
                    [InRows("affirmative")],
                    [
                        .. ScopedOutEach(
                            "要素の型が object の並びの Contains の否定は、QuickER 版の SQL Server・SQLite の翻訳器で、Not の腕が BuildInClause を negate つきで呼ぶ。BuildInClause は否定でない形と同じく、項目の型が sealed なら実行時の型の違う要素をパラメータにせずに飛ばし、null の要素を hasNull に畳んでから、残った要素と (hasNull, negate) の枝で NOT IN と列の IS NULL の補償・NOT IN と IS NOT NULL・IS NOT NULL 単独・1 = 1 を決める。要素が全部飛んだ並びは空の並びと同じ枝に入り、NOT IN の IS NULL の補償は NOT NULL の列では成り立たないだけ。要素の飛ばし方は行 boxed-list-contains-other-type・boxed-array-with-null-contains、否定の枝は行 not-in-list・not-in-list-with-null・not-in-list-only-null・not-in-list-empty が固定する。インメモリは C# の式を評価し、EF Core 版は QuickER 版の翻訳器を通らない",
                            "negated",
                            "negated-nullable"
                        ),
                        .. ShortCircuitFoldOut(
                            "要素の型が object の並びの Contains",
                            ShortCircuitNullReceiver
                        ),
                    ]
                ),
                ScopedIrrelevant(
                    "driver",
                    "QuickER 版の要素の実行時の型の判定は束縛の前に決まり（型の違う要素を飛ばす＝_05_QueryPipeline.scriban の BuildInClause）、ドライバの性質を読まない。インメモリは C# の Contains を評価し、EF Core 版は EF Core が翻訳する"
                ),
                AxisAnswer.Range("backend")
            ),
        ];

    /// <summary>過去の修正の同期の計画の領域の項目</summary>
    private static IEnumerable<BranchAxisItem> PastFixSyncPlanItems =>
        [
            AnswerOnly(
                "fix-a",
                "修正 A（9817ac7c）の、同じ列集合の一意制約の双子を（表・DB の名前・列集合）の照合キー 1 つで照らし、片方だけを外せるようにした枝を答える。同じコミットの外部キーの多重集合・前寄せ・外部キーの追加の並び・Oracle の主キーへの付け替えの枝は答えない（漏れ 4PA1＝名前の無い双子が同じ ID になる形は review-measure4）",
                SyncPlan,
                ["sqlserver", "postgresql", "mysql", "oracle", "sqlite"],
                [],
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
                            "unique-alter-renamed",
                            Accept(
                                "作り直しを展開した削除は DB の制約の名前で照合キーを引くので、図の名前が変わっても外す身元は変わらない"
                            )
                        ),
                        Out(
                            "table-rebuild",
                            Accept(
                                "テーブル再構築の文の由来は SQLite だけ（TableRebuildDialects.Requires＝src/QuickER.Provider/Sync/TableRebuilds/TableRebuildDialects.cs の 12 行）で、範囲の逐次 DDL の方言に無い。SQLite の再構築の合成の双子は名前の無い双子になり（取込が一意制約の名前を持ち帰らない）、項目 m4-pa1 の期待の行 plan-uq-unnamed-twin-* が SQLite で流す"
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
                            "computed-key",
                            Accept(
                                "一意制約の照合キーは表・DB の名前・列集合で組み、列が計算列かを読まない（DB も一意制約の身元を列の種類で分けない）"
                            )
                        ),
                        Out(
                            "unnamed-unique-twin",
                            Accept(
                                "名前の無い一意制約は SQLite の取込だけが作り（逐次 DDL の 4 方言の取込は制約名を持ち帰る。SQLite の UNIQUE 句は sqlite_autoindex の自動名しか持たないので、取込は名前を null で持ち帰る＝src/QuickER.Provider.Sqlite/SqliteSchemaImporter.cs の 811 行）、範囲の逐次 DDL の方言の照合キーは名前のある双子だけを見る（期待の行 realdb-uq-named-twin-reordered-* が 4 方言で流す）。SQLite の名前の無い双子は項目 m4-pa1 の期待の行 plan-uq-unnamed-twin-* が流す"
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
                                "DESC を宣言した一意制約と同じ列の一意制約の双子は生成器も期待の行も作らない（取込は向きを持ち帰らないので、DESC の一意制約と同じ並びの一意制約は名前の無い同じ並びの 2 つになる。DESC の照らす先の行は主キーの rowid の別名の判定で、一意制約の双子を照らさない）"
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
                        "fk-alter-columns",
                        "fk-alter-parent",
                        // 照らす先の期待の行 plan-arrange-fk-action-only-rebuild-before-parent-retarget-names-retarget が
                        // MySQL・Oracle で参照アクションだけの作り直しを段 1 に並べる
                        "fk-alter-action"
                    ),
                    [
                        Out(
                            "unique-alter-renamed",
                            Accept(
                                "一意制約の作り直しは外部キーを付ける文を作らず、外部キーの追加の並びの段を変えない"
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
                    // on-update の照らす先の期待の行 plan-arrange-fk-action-only-rebuild-before-parent-retarget-names-retarget は、ON UPDATE だけを
                    // 変える作り直し（fk_fd_cu）を MySQL で段 1 に数え、ON UPDATE を持たない Oracle は畳んで差分にしない
                    In("no-action", "cascade", "set-null", "on-update"),
                    [
                        Out(
                            "set-default",
                            Accept(
                                "範囲の方言（MySQL・Oracle）は SET DEFAULT の外部キーを作らない（SupportsSetDefaultAction が偽）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    In("primary-key", "unique", "composite"),
                    [
                        Out(
                            "computed-key",
                            Accept(
                                "外部キーの追加の並びは外部キーの身元と定義と候補キーの証明だけで決め、参照先のキーの列が計算列かを読まない（新しい外部キーはどの付け直しより後ろに並ぶ）"
                            )
                        ),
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
                        Out(
                            "unique-alter-renamed",
                            Accept(
                                "名前の変わる作り直しの外す文と付ける文は同じ対（SyncStep.Pair）を持ち、前後の名指しの範囲を対で決める枝は項目 m5-key-drop-group が答える"
                            )
                        ),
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
                    In("primary-key", "unique", "composite", "no-key", "computed-key"),
                    [
                        Out(
                            "unnamed-unique-twin",
                            Accept(
                                "名前の無い一意制約は SQLite の取込だけが作り（src/QuickER.Model/CLAUDE.md「一意制約」）、SQLite は範囲の外（再構築の方言で前後の名指しを持たない）"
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
                        "fixed-variable-swap",
                        "drop-column-read-by-generated"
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
                            "unique-alter-renamed",
                            Accept(
                                "周の中の 5 つの除外はどれも一意制約の作り直しの名前を読まない（作り直しの展開は周の後）"
                            )
                        ),
                        Out(
                            "table-rebuild",
                            Accept(
                                "テーブル再構築の文の由来は SQLite だけ（TableRebuildDialects.Requires＝src/QuickER.Provider/Sync/TableRebuilds/TableRebuildDialects.cs の 12 行）で、範囲の逐次 DDL の方言に無い。SQLite の作り直せない表の除外の周は期待の行 realdb-rebuild-skipped-when-import-discarded-* が SQLite で流す"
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
                            "computed-key",
                            Accept(
                                "除外の周は規則の表の順と取り下げの当て方だけを決め、キーの列が計算列かを読まない（各規則の判定は規則の項目が答える）"
                            )
                        ),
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
                    [
                        .. In("delimited-name", "same-table", "other-table", "dialect-scope"),
                        // 列が残らない表の列の削除（周の中で外れる）と、別のスキーマの同じ名前の表への同じ名前の一意制約の追加を組む網の行
                        // （5 方言）と、同じスキーマ sb の中の対照の行
                        InWith(
                            "other-schema",
                            Expect(
                                "plan-name-collision-unique-with-excluded-last-column-drop-in-other-schema-same-table-name"
                            )
                        ),
                        InWith(
                            "other-schema-named-constraint",
                            Expect(
                                "plan-name-collision-unique-with-excluded-last-column-drop-in-other-schema-same-table-name"
                            ),
                            Expect(
                                "plan-name-collision-unique-with-excluded-last-column-drop-within-other-schema"
                            )
                        ),
                    ],
                    []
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
                            "unique-alter-renamed",
                            Accept(
                                "SQLite は一意制約の作り直しを再構築へ畳み、rowid の別名の判定は主キーだけを読む"
                            )
                        ),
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
                    In("rowid-alias", "primary-key", "composite", "no-key", "desc-key"),
                    [
                        Out(
                            "computed-key",
                            Accept(
                                "SQLite は生成列を PRIMARY KEY に入れられず（SQLite の CREATE TABLE の生成列の制限）、製品の再構築は生成列を普通の列として作り直す（docs/database.md「Modeling fidelity」）ので、rowid の別名へ写す列が計算列になる形が無い"
                            )
                        ),
                        Out(
                            "unnamed-unique-twin",
                            Accept(
                                "rowid の別名のガードは主キーだけを読み、一意制約の双子を読まない"
                            )
                        ),
                        Out("unique", Accept("一意制約は rowid の別名にならない")),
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
                        Out(
                            "unique-alter-renamed",
                            Accept(
                                "警告を同じ値で重ねない枝は外部キーの身元ごとに 1 件を返す形で、どの削除の文が支えを外したか（名前の変わる作り直しか）を読まない"
                            )
                        ),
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
                            "computed-key",
                            Accept(
                                "警告を同じ値で重ねないかは警告の値（表と Detail）だけで決まり、キーの列が計算列かを読まない"
                            )
                        ),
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
                    [
                        .. In("same-table", "other-table", "dialect-scope"),
                        // 4PE5 の期待の行（5 方言）：子の表 pe5_a.pe5_b（別のスキーマ）の名前つきの外部キー pe5_c と、子の表 pe5_a の外部キー
                        // pe5_b.pe5_c（ドットを含む名前）の警告が、同じ Detail でも外部キーごとに 1 件ずつ出る（規則が外部キー 1 本につき 1 件を返し、
                        // 値で重ねない）
                        InWith(
                            "delimited-name",
                            Expect(
                                "plan-warning-unique-drop-may-break-fk-delimited-names-with-same-detail-named-per-fk"
                            )
                        ),
                        InWith(
                            "other-schema",
                            Expect(
                                "plan-warning-unique-drop-may-break-fk-delimited-names-with-same-detail-named-per-fk"
                            )
                        ),
                        InWith(
                            "other-schema-named-constraint",
                            Expect(
                                "plan-warning-unique-drop-may-break-fk-delimited-names-with-same-detail-named-per-fk"
                            )
                        ),
                    ],
                    []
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
                    In(
                        "captured",
                        "constant",
                        "lambda",
                        "json-collection",
                        "user-contains-receiver"
                    ),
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
                        EfCoreComparerSetPending("値オブジェクトの IN の null の書き換え"),
                        EfCoreBoxedPending("値オブジェクトの IN の null の書き換え"),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    [],
                    [
                        Out(
                            "computed-integer",
                            AcceptAll(
                                "項目の分岐（PostgreSQL の EF Core 版の書き換え NpgsqlValueObjectListNulls）は列の側が値オブジェクトの列の Contains にだけ当たり、条件式で作った整数の式は値オブジェクトの列でないので書き換えに入らない。ほかの実装先（QuickER 版・インメモリ・ほかの EF Core 版・リモート）は項目の分岐を通らない"
                            )
                        ),
                        Out(
                            "no-sql-column-type",
                            Accept("EF Core 版は [SqlColumnType] を読まずモデルの列の型で束縛する")
                        ),
                        Out(
                            "column-to-column",
                            Accept("書き換えは値のコレクションの Contains だけに掛かる")
                        ),
                        EfCoreValueObjectPending(
                            "書き換えが掛かるのは PostgreSQL の EF Core 版の値オブジェクトの列だけ"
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
                            "string-match",
                            "equals-object"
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
                        IncludeKeepsWhere,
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
                    In("bigint", "int", "decimal", "money"),
                    [
                        Out(
                            "floating",
                            Accept(
                                "C# は浮動小数点の列と decimal の値を暗黙に比べられず、規約の CAST に当たらない"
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
                    In("captured", "constant", "json-collection"),
                    [
                        UserContainsSameListArm("decimal へ広げる比較の CAST の型"),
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
                        EfCoreComparerSetPending("decimal へ広げる比較の CAST の型"),
                        EfCoreBoxedPending("decimal へ広げる比較の CAST の型"),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain", "preserving-conversion", "computed-integer"),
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
                        EfCoreValueObjectPending(
                            "値オブジェクトの列の Fluent の桁指定は規約と別の腕で、EF Core 版の値オブジェクトの列で照らす"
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
                            "equals-object",
                            LevelReason.Pending(
                                EfCoreTriggerSlice,
                                "bigint の列の Equals(object) と decimal の値（C# は実行時の型が違うので常に偽）を EF Core 版がどう訳すかは確かめていない"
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
                        IncludeKeepsWhere,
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
                        DslEmitterNeverWrites(
                            "json-collection",
                            "EF.Parameter で 1 本のパラメータにしたリスト"
                        ),
                        Out(
                            "method-call",
                            Accept("メソッド呼び出しの値は事前評価され captured と同じ")
                        ),
                        .. OutEach(
                            Accept("値オブジェクトの順序比較の値の形に当たらない"),
                            "lambda",
                            "narrowing-cast",
                            "implicit-char",
                            "immutable-array",
                            "comparer-set",
                            "boxed"
                        ),
                        ScopedOut(
                            "user-contains-receiver",
                            "発行器は IN を宣言したパラメータのリストで書き、利用者の型の受け手の Contains を書かない（順序比較の前提の腕に入らない）"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain"),
                    [
                        DslEmitterNeverWrites("computed-integer", "列を読む条件式"),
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
                        EfCoreValueObjectPending(
                            "NULL 許容の値オブジェクトの列の順序比較は QuickER 版・インメモリでは生成の表の水準 value-object と項目 4xt2 の指摘のセルが照らす"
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
                        .. OutEach(
                            Accept(
                                "発行器は簡易 DSL の順序比較にだけ前提を足し、Equals のメソッドの形を書かない"
                            ),
                            "equals-method",
                            "equals-object"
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
                        IncludeKeepsWhere,
                    ]
                ),
                AxisAnswer.Cross(
                    "condition-source",
                    [
                        InWith(
                            "hand-written-linq",
                            Bind("ColumnShape", "value-object"),
                            Bind("ValuePool", "null-value-object")
                        ),
                    ],
                    [
                        Out(
                            "dsl-emitter",
                            LevelReason.Pending(
                                DslUnitSlice,
                                "直した枝は発行器の条件の前提だが、簡易 DSL の総当たりの単位は札の対象の表でないので照らす先にできない（決めること 13 の札の外の道）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "writer",
                    [],
                    [
                        Out(
                            "generated",
                            LevelReason.Pending(
                                DslUnitSlice,
                                "発行器が前提を足す順序比較は生成の値オブジェクトの演算子を通るが、発行器の出力を流す簡易 DSL の総当たりの単位は札の対象の表でないので照らす先にできない"
                            )
                        ),
                        .. ScopedOutEach(
                            "発行器は生成した値オブジェクトの列の条件だけを書き（列名・演算子・値）、利用者が書いた演算子・Equals・変換の演算子・比較子・StringComparison を通す条件を発行しない（src/QuickER.CodeGen.CSharp/Queries/QueryConditionCSharpEmitter.cs）",
                            "user-partial",
                            "base-operator",
                            "equals-override",
                            "conversion-operator",
                            "comparer",
                            "string-comparison-argument"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "negation",
                    [InRows("affirmative")],
                    [
                        .. OutEach(
                            LevelReason.Pending(
                                DslUnitSlice,
                                "発行器は否定した順序比較の前提を NULL 許容の列で「列が NULL か否定」（access == null || !(…)）へ変えて書き、その出力を流す簡易 DSL の総当たりの単位は札の対象の表でないので照らす先にできない"
                            ),
                            "negated",
                            "negated-nullable"
                        ),
                        .. ScopedOutEach(
                            "発行器は列の NULL の判定（access == null || ・access != null &&）だけを書き、null の変数との短絡を書かない（QueryConditionCSharpEmitter.cs）",
                            "short-circuit-left",
                            "short-circuit-right"
                        ),
                    ]
                ),
                ScopedIrrelevant(
                    "driver",
                    "発行器の前提は C# のラムダの形で決まり、束縛とドライバの性質を読まない（束縛は QuickER 版の翻訳器と EF Core のプロバイダの腕）"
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
                        JsonCollectionOutsideQuickEr(
                            "SQL Server の EF Core 版の 1 本の JSON のパラメータ（OPENJSON の WITH の型）は項目 m6-json-collection が照らす"
                        ),
                        UserContainsSameListArm("datetime の列と比べる値の束縛"),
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
                        ScopedOut(
                            "lambda",
                            "ラムダを含む値の式（captured.Select(p => p).First() など）は行に依らないので、QuickER 版の SQL Server の翻訳器は EvaluateValue が式ごと C# で評価した値を captured と同じ QueryValueFits の枝で束縛し、EF Core 版の SQL Server は EF Core が評価した値をパラメータで送り（定数・メソッド呼び出しと違ってリテラルにしない）、SqlServerQueryParameterInterceptor が captured と同じ枝で読む。datetime・smalldatetime の束縛の枝は captured の水準が受ける。QuickER 版の SQLite・インメモリ・ほかの EF Core 版は datetime・smalldatetime の束縛の枝を持たない（インメモリは C# の式をそのまま評価し束縛を持たない）"
                        ),
                        .. OutEach(
                            Accept("値を変える型変換と char の暗黙の変換は数の値の形"),
                            "narrowing-cast",
                            "implicit-char"
                        ),
                        EfCoreComparerSetPending("datetime・smalldatetime の列と比べる要素の束縛"),
                        EfCoreBoxedPending("datetime・smalldatetime の列と比べる要素の束縛"),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain", "date-part"),
                    [
                        Out(
                            "computed-integer",
                            AcceptAll(
                                "項目の分岐（SQL Server の datetime・smalldatetime の列と比べる値の束縛）は datetime の列と比べる値にだけ当たり、条件式で作った整数の式は整数の値で datetime の列と比べない（値の束縛の生成の表の isValid と同じ）。QuickER 版の翻訳器は列を読む条件式を断り、インメモリは C# のまま評価し、ほかの実装先は項目の分岐を通らない"
                            )
                        ),
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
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
                        EfCoreValueObjectPending(
                            "値オブジェクトの datetime・smalldatetime の列の束縛は、QuickER 版では生成の表の水準 value-object の列の型 datetime・smalldatetime が照らす"
                        ),
                        Out("navigation", Accept("ナビゲーションは翻訳不能として断る")),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In(
                        "equal",
                        "not-equal",
                        "ordering",
                        "in",
                        "not-in",
                        "equals-method",
                        "equals-object"
                    ),
                    [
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
                        IncludeKeepsWhere,
                    ]
                ),
                BothConditionSources(
                    "datetime・smalldatetime の列と比べる値の束縛（網羅の単位 coverage-sqlserver-legacy-datetime）"
                ),
                ScopedIrrelevant(
                    "writer",
                    "datetime・smalldatetime の束縛の型は、比べる値と列の型（QuickER 版の QueryValueFits・EF Core 版の SqlServerQueryParameterInterceptor）で決まり、比べる演算子の書き手を読まない（利用者の演算子は翻訳器の演算子の腕＝項目 4xt2）"
                ),
                ScopedIrrelevant(
                    "negation",
                    "datetime・smalldatetime の束縛の型は比べる値の側で決まり、否定と null の変数との短絡は比べた条件を包むだけで束縛を変えない"
                ),
                AxisAnswer.Cross(
                    "driver",
                    [
                        InWith(
                            "sqlclient",
                            Bind("ColumnType", "datetime"),
                            Bind("ColumnType", "smalldatetime")
                        ),
                    ],
                    [
                        ScopedOut(
                            "microsoft-data-sqlite",
                            "datetime・smalldatetime は SQL Server の型で、照らす範囲は SQL Server の 2 つ（SQLite の型マッパーは smalldatetime を string に写す）"
                        ),
                        .. EfCoreDriversOut(
                            "照らす範囲は SQL Server の 2 つで、どちらも SqlClient が束縛する"
                        ),
                    ]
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
                    In("int", "bigint", "floating"),
                    [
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
                            "bit",
                            "string",
                            "binary"
                        ),
                        Out(
                            "money",
                            Accept(
                                "money の列は C# の decimal の列で、decimal と浮動小数点の値は C# で暗黙に比べられない（コンパイルできない）"
                            )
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
                                DslUnitSlice,
                                "real の列と比べる単精度で正確でない double（QueryValueFits の real の枝）は、値の束縛の生成の表と述語の表の図に無い（マルチターゲットの図は real を持てない。簡易 DSL の総当たりの因子 ValueFit の beyond-precision が持つ）"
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
                        ScopedOut(
                            "lambda",
                            "ラムダを含む値の式（captured.Select(p => p).First() など）は行に依らないので、QuickER 版の SQL Server・SQLite の翻訳器は EvaluateValue が式ごと C# で評価した値を captured と同じ枝（SQL Server の QueryValueFits の real・整数の判定、SQLite の AsFloatingColumn と浮動小数点の列と比べる long）で束縛し、EF Core 版の PostgreSQL は EF Core が評価した値を値の型のパラメータで送る（float のリテラルの持ち上げは簡易 DSL の発行器が書く数のリテラルだけに掛かり、パラメータには掛からない）。浮動小数点の比較の枝は captured の水準が受ける。インメモリは C# の式をそのまま評価し束縛を持たず、ほかの EF Core 版はこの枝を持たない"
                        ),
                        Out(
                            "implicit-char",
                            Accept("char は整数の値で、浮動小数点の束縛の腕に当たらない")
                        ),
                        Out("immutable-array", Accept("ImmutableArray は配列と同じ IN の組み立て")),
                        EfCoreComparerSetPending("浮動小数点の値の束縛"),
                        EfCoreBoxedPending("浮動小数点の値の束縛"),
                        ScopedOut(
                            "user-contains-receiver",
                            "自前の Contains を持つ利用者の型の受け手は、翻訳器が許可リストの外として名指しで断るか、要素を評価して同じ IN の組み立てへ回し（受け手の判定は項目 tl2・4xt5）、この枝は要素の束縛の後ろで受け手の型を読まない"
                        ),
                        .. OutEach(
                            AcceptAll(
                                "項目の QuickER 版の腕（SQL Server・SQLite の浮動小数点の束縛）は翻訳器の内側にあり、翻訳器は EF.Parameter の式と許可リストの外の受け手を断るので届かない。PostgreSQL の EF Core 版の腕は簡易 DSL の発行器の float のリテラルの持ち上げで、発行器は EF.Parameter も利用者の型の受け手も書かない。ほかの実装先（インメモリ・ほかの EF Core 版・リモート）は項目の分岐を通らない"
                            ),
                            "json-collection"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    [
                        .. In("plain", "preserving-conversion"),
                        InWith("column-to-column", Predicate("int-key-less-ratio-column")),
                    ],
                    [
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "QuickER 版の浮動小数点の束縛は [SqlColumnType] から列の型を読み、手書きの [Column] の列の形は行に無い"
                            )
                        ),
                        Out("date-part", Accept("日付部品は日時の列の形")),
                        .. OutEach(
                            Accept("列の側の値を変える変換は名指しで断る（項目 xt4）"),
                            "narrowing-cast",
                            "sign-cast"
                        ),
                        Out(
                            "computed-integer",
                            AcceptAll(
                                "項目の QuickER 版の腕は翻訳器の内側にあり、翻訳器は列を読む条件式・算術を断るので届かない。PostgreSQL の EF Core 版の腕は簡易 DSL の発行器の float のリテラルの持ち上げで、発行器は条件式を書かない。ほかの実装先（インメモリ・ほかの EF Core 版・リモート）は項目の分岐を通らない"
                            )
                        ),
                        EfCoreValueObjectPending(
                            "値オブジェクトの浮動小数点の列の束縛は、QuickER 版では生成の表の水準 value-object の列の型 float が照らす"
                        ),
                        Out("navigation", Accept("ナビゲーションは翻訳不能として断る")),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("equal", "not-equal", "ordering", "in", "not-in", "equals-method"),
                    [
                        Out(
                            "equals-object",
                            Accept(
                                "整数の列の Equals(object) と浮動小数点の値は実行時の型が違うので IsOtherTypeForEqualsObject が常に偽へ畳み（_05_QueryPipeline.scriban の IsOtherTypeForEqualsObject）、浮動小数点の補いに入らない。型の同じ値は型つきの Equals と同じ AddParameter の腕（equals-method が受ける）"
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
                        IncludeKeepsWhere,
                    ]
                ),
                BothConditionSources("浮動小数点の比べ（総当たりの浮動小数点の単位）"),
                ScopedIrrelevant(
                    "writer",
                    "浮動小数点の比べ方の補い（QuickER 版の束縛の型と AsFloatingColumn、PostgreSQL の EF Core 版の float のリテラルの持ち上げ）は比べる値と列の型で決まり、比べる演算子の書き手を読まない（利用者の演算子は翻訳器の演算子の腕＝項目 4xt2、Equals のメソッドの形は項目 4xt4）。インメモリは C# の式を評価する"
                ),
                ScopedIrrelevant(
                    "negation",
                    "浮動小数点の補いは比べる値の束縛と列の SQL を作る段で決まり、否定と null の変数との短絡はできた比較を包むだけで補いを変えない。インメモリは C# の式を評価する"
                ),
                AxisAnswer.Cross(
                    "driver",
                    [
                        InWith("sqlclient", Bind("ColumnType", "float")),
                        InWith("microsoft-data-sqlite", Bind("ColumnType", "float")),
                    ],
                    [
                        .. EfCoreDriversOut(
                            "PostgreSQL の EF Core 版の float のリテラルの持ち上げは、Npgsql が float の局所変数を real で送る性質を読む"
                        ),
                    ]
                ),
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
                        QuickErArmJsonCollection,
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
                        ComparerSetSameInArm(
                            "範囲の外の TimeSpan の要素を飛ばす畳み（BuildInClause の OutOfDayTimeSpan）"
                        ),
                        BoxedSameInArm(
                            "範囲の外の TimeSpan の要素を飛ばす畳み（BuildInClause の OutOfDayTimeSpan）"
                        ),
                        ScopedOut(
                            "user-contains-receiver",
                            "自前の Contains を持つ利用者の型の受け手は、翻訳器が許可リストの外として名指しで断るか、要素を評価して同じ IN の組み立てへ回し（受け手の判定は項目 tl2・4xt5）、この枝は要素の束縛の後ろで受け手の型を読まない"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain"),
                    [
                        QuickErArmComputedInteger,
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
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
                            Accept(
                                "日付部品に TimeOfDay は無く（_05_QueryPipeline.scriban の TryGetDatePart の switch は Year〜Date だけ）、x.Col.TimeOfDay は範囲の外の TimeSpan の畳みに入る前に翻訳不能として断る"
                            )
                        ),
                        .. OutEach(
                            Accept("値を変える変換と符号だけの変換は数の列の形"),
                            "narrowing-cast",
                            "sign-cast"
                        ),
                        Out(
                            "value-object",
                            Accept(
                                "値オブジェクトの time の値は OutOfDayTimeSpan が SqlParameterValue.Unwrap で外してから範囲を見る（_05_QueryPipeline.scriban の OutOfDayTimeSpan）ので、素の TimeSpan と同じ畳みの腕を通る"
                            )
                        ),
                        Out("navigation", Accept("ナビゲーションは翻訳不能として断る")),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    [
                        .. In("equal", "not-equal", "ordering", "in", "not-in", "equals-object"),
                        InWith("equals-method", Predicate("time-out-of-day-equals-method")),
                    ],
                    [Out("string-match", Accept("文字列一致は文字列の列の比べ方"))]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query", "execute-delete"),
                    [
                        Out("execute-update", Accept("QuickER 版に ExecuteUpdate の経路は無い")),
                        Out("save-changes", SaveChangesBindsNoComparison),
                        IncludeKeepsWhere,
                    ]
                ),
                BothConditionSources(
                    "time の列と範囲の外の TimeSpan の畳み（網羅の単位 coverage-sqlserver-timespan-out-of-day）"
                ),
                ScopedIrrelevant(
                    "writer",
                    "QuickER 版の time の畳みは比べる値（範囲の外の TimeSpan か）と列の宣言型（[SqlColumnType] の time）で決まり、比べる演算子の書き手を読まない（利用者の演算子は翻訳器の演算子の腕＝項目 4xt2、Equals のメソッドの形は項目 4xt4）。インメモリは C# の式を評価し、EF Core 版は EF Core が翻訳する"
                ),
                AxisAnswer.Cross(
                    "negation",
                    [
                        InRows("affirmative"),
                        InRows(
                            "negated-nullable",
                            "time-out-of-day-negated-equals",
                            "time-out-of-day-not-in-only"
                        ),
                    ],
                    [
                        ScopedOut(
                            "negated",
                            "NOT NULL の time の列と範囲の外の TimeSpan の比較の否定は、QuickER 版の SQL Server の翻訳器で、等値なら VisitComparison が == と != を入れ替えてから OperatorComparison の畳み（FoldOutOfDayComparison）を通し、順序なら持ち上げない順序の否定として NegatedOrdering が NOT (OperatorComparison) で包む。畳みの答えは 1 = 0・1 = 1・col IS NOT NULL のどれかで、どの行でも真か偽になり UNKNOWN にならないので、NOT (...) は C# の否定と同じ行を返す。畳みの答えは行 time-out-of-day-equals・time-out-of-day-not-equals-negative・time-out-of-day-less・time-out-of-day-greater、持ち上げない順序の否定の NOT (...) は行 relational-negated-greater-not-null-column、否定と畳みの組は行 time-out-of-day-negated-equals が固定する。インメモリは C# の式を評価し、EF Core 版は QuickER 版の翻訳器を通らない"
                        ),
                        .. ShortCircuitFoldOut(
                            "time の列と範囲の外の TimeSpan の比較",
                            ShortCircuitNullValue
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "driver",
                    [InRows("sqlclient", "time-out-of-day-less", "time-out-of-day-in-mixed")],
                    [
                        ScopedOut(
                            "microsoft-data-sqlite",
                            "SQLite は TimeSpan を文字列で持ち（docs の既知の割り切り T1）、Microsoft.Data.Sqlite に time のパラメータの範囲は無い（照らす範囲は AdoSqlServer）"
                        ),
                        .. EfCoreDriversOut(
                            "照らす範囲は AdoSqlServer で、EF Core 版の time の比べ方は各プロバイダとドライバが決める"
                        ),
                    ]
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
                ),
                AxisAnswer.Irrelevant(
                    "local-schema",
                    "記録はトリガーが同期する表の書き込みで行い、端末の DB のエンジンの外の表を読まない"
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
                ReferenceFormIrrelevant,
                AxisAnswer.Cross(
                    "change",
                    In("add-column", "type-change-other-column"),
                    [
                        .. PositionShiftChangesOut,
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
                ),
                AxisAnswer.Irrelevant(
                    "import-discard",
                    "原文の判定は 1 つの CREATE 文かを見る規則で、取込が表の中の物を捨てたかを読まない"
                ),
                AxisAnswer.Irrelevant(
                    "table-option",
                    "原文の判定は 1 つの CREATE 文かを見る規則で、表の後ろのオプション（STRICT・WITHOUT ROWID）も CREATE 文の一部として同じに通る（表 I の行 realdb-grid-table-option-* は STRICT・WITHOUT ROWID の表を取り込んで同期する）"
                ),
                ExistingProblemIrrelevant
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
                ReferenceFormIrrelevant,
                AxisAnswer.Cross(
                    "change",
                    In(
                        "add-column",
                        "drop-read-column",
                        "drop-other-column",
                        "type-change-other-column"
                    ),
                    [
                        .. PositionShiftChangesOut,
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
                ),
                AxisAnswer.Irrelevant(
                    "import-discard",
                    "依存の物の判定は写しの DB で試す形で取込警告を読まず、守る表を作り直す項目は先回りの並びの中で守る表の規則が外す（期待の行 realdb-protected-import-discarded-table-add-column-is-not-judged-as-rebuilt）"
                ),
                AxisAnswer.Irrelevant(
                    "table-option",
                    "UPSERT の的のキーを作る時点の腕は写しで索引を作る順で、表のオプションを読まない（写しの文が表のオプションで断られる腕は項目 m5-xs1）"
                ),
                ExistingProblemIrrelevant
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
                ReferenceFormIrrelevant,
                AxisAnswer.Cross(
                    "change",
                    In("type-change-other-column"),
                    [
                        .. PositionShiftChangesOut,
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
                ),
                AxisAnswer.Irrelevant(
                    "import-discard",
                    "依存の物の判定は写しの DB で試す形で取込警告を読まず、守る表を作り直す項目は先回りの並びの中で守る表の規則が外す（期待の行 realdb-protected-import-discarded-table-add-column-is-not-judged-as-rebuilt）"
                ),
                AxisAnswer.Irrelevant(
                    "table-option",
                    "写せない表は名前だけの表で置き、表のオプションを写さない（写しの列の追加の文の型の腕は項目 m5-xs1）"
                ),
                ExistingProblemIrrelevant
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
                ReferenceFormIrrelevant,
                AxisAnswer.Cross(
                    "change",
                    In("add-column", "drop-other-column"),
                    [
                        .. PositionShiftChangesOut,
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
                ),
                AxisAnswer.Irrelevant(
                    "import-discard",
                    "依存の物の判定は写しの DB で試す形で取込警告を読まず、守る表を作り直す項目は先回りの並びの中で守る表の規則が外す（期待の行 realdb-protected-import-discarded-table-add-column-is-not-judged-as-rebuilt）"
                ),
                AxisAnswer.Irrelevant(
                    "table-option",
                    "名前の形の照らし方（SchemaNames で DB の綴りに戻す）は列名の腕で、表のオプションで変わらない（写しの文が表のオプションで断られる腕は項目 m5-xs1）"
                ),
                ExistingProblemIrrelevant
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
                ReferenceFormIrrelevant,
                AxisAnswer.Cross(
                    "change",
                    In("drop-read-column", "drop-other-column", "add-column"),
                    [
                        .. PositionShiftChangesOut,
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
                ),
                AxisAnswer.Irrelevant(
                    "import-discard",
                    "依存の物の判定は写しの DB で試す形で取込警告を読まず、守る表を作り直す項目は先回りの並びの中で守る表の規則が外す（期待の行 realdb-protected-import-discarded-table-add-column-is-not-judged-as-rebuilt）"
                ),
                AxisAnswer.Irrelevant(
                    "table-option",
                    "写せない表は名前だけの表で置き、表のオプションを写さない（写しの列の追加の文の型の腕は項目 m5-xs1）"
                ),
                ExistingProblemIrrelevant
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
                ReferenceFormIrrelevant,
                AxisAnswer.Cross(
                    "change",
                    In("add-column", "drop-other-column", "type-change-other-column"),
                    [
                        .. PositionShiftChangesOut,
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
                ),
                AxisAnswer.Irrelevant(
                    "import-discard",
                    "依存の物の判定は写しの DB で試す形で取込警告を読まず、守る表を作り直す項目は先回りの並びの中で守る表の規則が外す（期待の行 realdb-protected-import-discarded-table-add-column-is-not-judged-as-rebuilt）"
                ),
                AxisAnswer.Irrelevant(
                    "table-option",
                    "置き換えの表へ写すキーは PRAGMA から読む主キー・一意制約で、表のオプションを読まない"
                ),
                ExistingProblemIrrelevant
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
                ReferenceFormIrrelevant,
                AxisAnswer.Cross(
                    "change",
                    In("drop-table"),
                    [
                        .. PositionShiftChangesOut,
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
                ),
                AxisAnswer.Irrelevant(
                    "import-discard",
                    "消した表のトリガーの絞り込みは表名の比べ方の規則で、取込が表の中の物を捨てたかを読まない"
                ),
                AxisAnswer.Irrelevant(
                    "table-option",
                    "消した表のトリガーの絞り込みは表名の比べ方の規則で、表のオプションを読まない"
                ),
                ExistingProblemIrrelevant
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
                ReferenceFormIrrelevant,
                AxisAnswer.Cross(
                    "change",
                    In("drop-table", "add-column"),
                    [
                        .. PositionShiftChangesOut,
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
                ),
                AxisAnswer.Irrelevant(
                    "import-discard",
                    "依存の物の判定は写しの DB で試す形で取込警告を読まず、守る表を作り直す項目は先回りの並びの中で守る表の規則が外す（期待の行 realdb-protected-import-discarded-table-add-column-is-not-judged-as-rebuilt）"
                ),
                AxisAnswer.Irrelevant(
                    "table-option",
                    "写しの接続の外部キーの検査の切り方は接続の PRAGMA で、表のオプションを読まない"
                ),
                ExistingProblemIrrelevant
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
                ReferenceFormIrrelevant,
                AxisAnswer.Cross(
                    "change",
                    In("compensating-across-tables", "add-column", "drop-read-column"),
                    [
                        .. PositionShiftChangesOut,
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
                ),
                AxisAnswer.Irrelevant(
                    "import-discard",
                    "依存の物の判定は写しの DB で試す形で取込警告を読まず、守る表を作り直す項目は先回りの並びの中で守る表の規則が外す（期待の行 realdb-protected-import-discarded-table-add-column-is-not-judged-as-rebuilt）"
                ),
                AxisAnswer.Irrelevant(
                    "table-option",
                    "表ごとの結果を計画全体の結果と突き合わせる規則は判定器の答えだけを読み、表のオプションを読まない"
                ),
                ExistingProblemIrrelevant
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
                ReferenceFormIrrelevant,
                AxisAnswer.Cross(
                    "change",
                    In("drop-table", "drop-read-column"),
                    [
                        .. PositionShiftChangesOut,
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
                ),
                AxisAnswer.Cross(
                    "import-discard",
                    In("fk-to-missing-table"),
                    [
                        Out(
                            "none",
                            Accept("捨てた物の無い表は守る表でなく、名指しの規則を通らない")
                        ),
                        .. OutEach(
                            Accept(
                                "守る表ごとに名指しする規則は、表を守る理由になった取込警告の種別に依らず同じ関数を通る（種別ごとの守る表の入り方は項目 m5-xsb1 と既存の捨てる物の水準の行が照らす）"
                            ),
                            "collided-column",
                            "fk-to-dotted-table",
                            "fk-to-missing-column",
                            "fk-to-case-twin-table",
                            "fk-to-case-twin-column",
                            "fk-to-case-twin-column-composite"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "table-option",
                    "守る表の名指しは取込警告から決まり、表のオプションを読まない"
                ),
                ExistingProblemIrrelevant
            ),
            SqliteAnswerOnly(
                "m5-xsb1",
                "5 回目の効果測定の 5XSB1：SQLite の取込が、大文字小文字（ASCII の外）だけ違う双子の捨てた表への外部キーと、親の列を解決できない外部キー（捨てた双子の列・無い列）を告げずに飛ばし、計画が子の表の作り直しを止めずに DB の外部キーを黙って消した。どちらも子の表に ForeignKeyToExcludedTable を積み、守る表として作り直しを止める。複合の外部キーは構成列を 1 列でも解けなければどの列もリレーションにしない（解けた列だけのリレーションを図に入れない）",
                AxisAnswer.Cross(
                    "object-kind",
                    In("table"),
                    [
                        .. OutEach(
                            Accept(
                                "取込の外部キーの告知は表の外部キーの一覧（pragma_foreign_key_list）だけを相手にし、ビュー・トリガー・索引・生成列・UPSERT の的を読まない"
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
                    "告知はカタログの外部キーの一覧から決まり、表を写しの DB へ写さない"
                ),
                AxisAnswer.Cross(
                    "name-form",
                    In("case-twin", "non-ascii-case-twin-object-name"),
                    [
                        Out(
                            "plain",
                            Accept(
                                "そのままの名前の参照先は取り込んだ表・列に結ばれてリレーションになり、告知の腕を通らない"
                            )
                        ),
                        Out(
                            "padded",
                            Accept(
                                "前後の空白だけ違う双子の表・列への参照も、辞書の照合でだけ一致する表の腕と親の列を解決できない腕（同じ 2 つの腕）を通り、腕は双子の表・列の水準が照らす"
                            )
                        ),
                        Out(
                            "non-ascii",
                            Accept(
                                "双子でない ASCII の外の名前は SQLite と同じ規則で引けてリレーションになり、告知の腕を通らない"
                            )
                        ),
                    ]
                ),
                ReferenceFormIrrelevant,
                AxisAnswer.Cross(
                    "change",
                    In("type-change-other-column", "drop-other-column"),
                    [
                        .. PositionShiftChangesOut,
                        Out(
                            "add-column",
                            Accept(
                                "列の追加は表を作り直さないので、守る表でも外さない（守る表の規則は作り直す項目だけを外す）"
                            )
                        ),
                        Out(
                            "drop-read-column",
                            Accept(
                                "読む列は依存の物（ビュー・トリガー・索引）の判定の水準で、守る表の規則は列が読まれるかに依らず作り直す項目を外す"
                            )
                        ),
                        Out(
                            "drop-table",
                            Accept(
                                "守る表自身の削除は外さない。消す親の表から守る表を名指しする形は項目 pc6 の水準"
                            )
                        ),
                        Out(
                            "compensating-across-tables",
                            Accept(
                                "表をまたいで補う変更はビューの計画全体の判定の形で、守る表の規則と別"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "timing",
                    "告知は取込の結果から決まり、依存の物を作る時点で分岐しない"
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "後ろに続く文は原文の判定（項目 4xs1）の軸で、外部キーの一覧の読み方に関係しない"
                ),
                AxisAnswer.Irrelevant(
                    "key-collation",
                    "取込の外部キーの告知は UPSERT の的のキーを読まない"
                ),
                AxisAnswer.Cross(
                    "import-discard",
                    In(
                        "fk-to-missing-column",
                        "fk-to-case-twin-table",
                        "fk-to-case-twin-column",
                        "fk-to-case-twin-column-composite"
                    ),
                    [
                        Out("none", Accept("捨てた物の無い表は告知せず、作り直しを止めない")),
                        .. OutEach(
                            Accept(
                                "既存の告知（ColumnNameCollision・ForeignKeyToExcludedTable・ForeignKeyOutsideScope）で守る表になり、この項目の 2 つの腕を通らない"
                            ),
                            "collided-column",
                            "fk-to-dotted-table",
                            "fk-to-missing-table"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "table-option",
                    "外部キーの告知はカタログの外部キーの一覧（pragma_foreign_key_list）から決まり、表のオプションを読まない"
                ),
                ExistingProblemIrrelevant
            ),
            SqliteAnswerOnly(
                "m5-xs1",
                "5 回目の効果測定の 5XS1：計画の段の写しの DB が STRICT の表への列の追加を型の無い ADD COLUMN で試し、STRICT が断った文を捨てて「壊れない」と答え、列の並びを書いた SELECT * のビュー・列の並びの無い INSERT のトリガーを名指しせずに実行器が同期全体を巻き戻した。写しの列の追加の型を ANY にし、写しで表を変える文が断られた表は、その表を読む・書くビュー・トリガーとその表のトリガーを全部壊れると数える（保守側）",
                AxisAnswer.Cross(
                    "object-kind",
                    In("view", "trigger"),
                    [
                        Out(
                            "table",
                            Accept(
                                "腕の相手は表の上のビュー・トリガーで、表そのものは写しで変える側（断られた表は写しで消す）"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "写しの文が断られた表の索引の数え方は変えない（消した表の索引は作り直さないので数えない）。断られた置き換えの索引を数える形は後で扱う候補（5XS3・低）"
                            ),
                            "index",
                            "expression-index",
                            "partial-index"
                        ),
                        Out(
                            "generated-column",
                            Accept(
                                "生成列は作り直しを止める物の判定（項目 4xs4・xs1）で、写しのビュー・トリガーの判定と別"
                            )
                        ),
                        Out(
                            "upsert-target",
                            Accept(
                                "UPSERT の的のキーは置き換えの表へ写すキーの腕（項目 xs4・4xs2）で、写しの文が断られるかに依らない"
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
                                "写せない表は名前だけの表（表のオプションを持たない）で置くので、列の追加の文が STRICT で断られない。その上のビュー・トリガーは判定しない割り切り（項目 xs3）"
                            ),
                            "column-collation",
                            "check-function",
                            "stored-generated-function",
                            "index-collation"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "name-form",
                    In("plain"),
                    [
                        .. OutEach(
                            Accept(
                                "列の追加の文の型と断られた表の扱いは列の名前の形で分岐しない（名前の照らし方は項目 xs2 の水準の行が照らす）"
                            ),
                            "padded",
                            "case-twin",
                            "non-ascii",
                            "non-ascii-case-twin-object-name"
                        ),
                    ]
                ),
                ReferenceFormAll,
                AxisAnswer.Cross(
                    "change",
                    In("add-column", "drop-read-column", "drop-other-column"),
                    [
                        .. PositionShiftChangesOut,
                        Out(
                            "type-change-other-column",
                            Accept(
                                "型の変更は列の名前の集合を変えず、判定器へ渡らない（PlanFacts.IsColumnNameSetChange）"
                            )
                        ),
                        Out(
                            "drop-table",
                            Accept(
                                "表の削除は写しで DROP TABLE を流すだけで、断られる文の腕（列の追加・置き換え）を通らない"
                            )
                        ),
                        Out(
                            "compensating-across-tables",
                            Accept(
                                "表をまたいで補う変更は計画全体の結果との突き合わせ（項目 pc1）で、写しの文が断られるかに依らない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "timing",
                    In("existing-before-sync"),
                    [
                        .. OutEach(
                            Accept(
                                "同じ同期のキーの変更で作る・同じ同期で消える物は写しに置かない（実行器の前後の比較が拾う形と、作り直しを止める物の形）で、写しの文の腕と別"
                            ),
                            "made-by-same-sync",
                            "dropped-in-same-sync"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "後ろに続く文は原文の判定（項目 4xs1）の軸で、写しの文の型と断られた表の扱いに関係しない"
                ),
                AxisAnswer.Irrelevant(
                    "key-collation",
                    "置き換えの表へ写すキーの照合順序（項目 xs4）は、写しの文が断られるかの腕を通らない"
                ),
                AxisAnswer.Irrelevant(
                    "import-discard",
                    "写しの判定は取込警告を読まず、守る表を作り直す項目は先回りの並びの中で守る表の規則が外す"
                ),
                AxisAnswer.Cross("table-option", In("none", "strict", "without-rowid"), []),
                ExistingProblemIrrelevant
            ),
            SqliteAnswerOnly(
                "m5-pc1",
                "5 回目の効果測定の 5PC1：計画の段の判定はビュー・トリガーが読めなくなるかだけを試し、列の数を変えずに残る列の位置を動かす変更（並べ替え・真ん中の列の名前の変更）を、位置で読み書きするビュー・トリガー（列の並びを書いた SELECT *・列の並びの無い INSERT・INSERT … SELECT *）が読めるまま別の列を指す形で通した。位置が動く表（PostSyncSchema.ColumnShiftedTables）を、写しで列を 1 本足すと壊れる物（ILiveDependentCheck.PositionalDependentsOf）に照らし、あればその表の列の削除・追加・列順の変更を外して TableChangeShiftsPositionalDependent で名指しする。表をまたいで列の数が打ち消し合う変更（ある表の列の削除と別の表の列の追加）は、計画全体の同期後の形で別の列を読むようになるビュー（ILiveDependentCheck.ViewsReadingOtherColumnsAfter）を聞き、そのビューを位置で読む変わる表を原因にする",
                AxisAnswer.Cross(
                    "object-kind",
                    In("view", "trigger"),
                    [
                        Out(
                            "table",
                            Accept(
                                "腕の相手は表を位置で読み書きするビュー・トリガーで、表そのものは位置を動かす側"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "索引は列を名前で読む（列の並び・式・WHERE）ので、位置を動かしても別の列を指さない（読む列を消す変更は項目 xs1・xs3 の腕）"
                            ),
                            "index",
                            "expression-index",
                            "partial-index"
                        ),
                        Out(
                            "generated-column",
                            Accept(
                                "生成列の式は列を名前で読み、作り直しを止める物の判定（項目 4xs4・xs1）の腕"
                            )
                        ),
                        Out(
                            "upsert-target",
                            Accept(
                                "UPSERT の的のキーは名前で書き、置き換えの表へ写すキーの腕（項目 xs4・4xs2）で、位置の判定を通らない"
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
                                "写せない表は写しに無く、列を足す文で表が変わらないので、その上の物は数えない。その上の物は同期の前から写しで読めない割り切り（項目 xs3）"
                            ),
                            "column-collation",
                            "check-function",
                            "stored-generated-function",
                            "index-collation"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "name-form",
                    In("plain"),
                    [
                        .. OutEach(
                            Accept(
                                "位置が動くかは同期後の列の並びの番号の比べ（SchemaNames の規則）で決まり、位置で読み書きする物は写しで足す列の名前（表に無い名前を選ぶ）だけで決まるので、名前の形で分岐しない（名前の照らし方は項目 xs2 の水準の行が照らす）"
                            ),
                            "padded",
                            "case-twin",
                            "non-ascii",
                            "non-ascii-case-twin-object-name"
                        ),
                    ]
                ),
                ReferenceFormAll,
                AxisAnswer.Cross(
                    "change",
                    In(
                        "reorder-columns",
                        "rename-middle-column",
                        "rename-last-column",
                        "compensating-across-tables"
                    ),
                    [
                        .. OutEach(
                            Accept(
                                "表の中で列の数を変える変更は位置で読み書きする物を読めなくし、規則の表で前のビューの規則（項目 m5-xs1 ほか）が名指しする。位置の規則はその後の並びで判定する（ほかの表の変更と打ち消し合う形は水準 compensating-across-tables）"
                            ),
                            "add-column",
                            "drop-read-column",
                            "drop-other-column"
                        ),
                        Out(
                            "type-change-other-column",
                            Accept(
                                "型の変更は列の位置を動かさず、位置の規則は外さない（並べ替えと一緒の形で、型の変更だけを流すことを表 J の reorder-columns-with-type-change が照らす）"
                            )
                        ),
                        Out(
                            "drop-table",
                            Accept(
                                "表の削除を選んだ表は位置が動く表に数えない（PostSyncSchema.ColumnShiftedTables）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "timing",
                    In("existing-before-sync"),
                    [
                        .. OutEach(
                            Accept(
                                "写しは同期の前から在る物だけを置く。同じ同期で作る・消える物は位置の判定に入らない"
                            ),
                            "made-by-same-sync",
                            "dropped-in-same-sync"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "後ろに続く文は原文の判定（項目 4xs1）の軸で、位置の判定に関係しない"
                ),
                AxisAnswer.Irrelevant(
                    "key-collation",
                    "位置の判定は写しの表を置き換えず列を足すだけなので、キーの照合順序の腕（項目 xs4）を通らない"
                ),
                AxisAnswer.Irrelevant(
                    "import-discard",
                    "位置の判定は取込警告を読まない（守る表を作り直す項目は規則の表で後ろの守る表の規則が外し、両方に当たる項目は位置の規則が名指しする）"
                ),
                AxisAnswer.Cross(
                    "table-option",
                    In("none"),
                    [
                        .. OutEach(
                            Accept(
                                    "位置の判定は写しで型 ANY の列を足して試すので、表のオプションで写しの文が断られない（写しの文が断られる腕は項目 m5-xs1 の水準が照らす）。STRICT の表へ断られる型の列を足す同期の文は、規則の表で後ろの規則が外して名指しする（項目 m6-xsb6）ので、位置の規則の答えは表のオプションで変わらない"
                                )
                                .Within(SqliteWholeScope),
                            "strict",
                            "without-rowid"
                        ),
                    ]
                ),
                ExistingProblemIrrelevant
            ),
            SqliteAnswerOnly(
                "m5-xsb3",
                "5 回目の効果測定の 5XSB3：SQLite の同期の実行器とスクリプトが外部キーの違反を DB 全体の PRAGMA foreign_key_check で数え、親の列が一意でない外部キーが 1 つある DB で、その検査が foreign key mismatch で断られて無関係な同期まで巻き戻った。実行器は子の表ごとに検査し、同期の前から検査が断られる子の表を前後の比較から外し、同期の前に検査できて後で断られる表（同期で作った表を含む）は SQLite の例外で巻き戻す。スクリプトは DB 全体の検査の文を出さず、表ごとの検査を注釈で勧める。6 回目の効果測定の 6XSB1：親のキー（主キー・一意制約・一意の索引）が DB の外で登録した照合順序を使う外部キーの子の表は、実行器の接続でも検査が no such collation sequence（SQLITE_ERROR_MISSING_COLLSEQ）で断られ、無関係な同期まで巻き戻った。実行器はこの断りも同期の前から断られる子の表として前後の比較から外す",
                AxisAnswer.Cross(
                    "object-kind",
                    In("table"),
                    [
                        .. OutEach(
                            Accept(
                                "外部キーの検査は表の外部キーだけを読み、ビュー・トリガー・索引・生成列・UPSERT の的を相手にしない（読めないビュー・発火できないトリガーの前後の比較は実行器の別の部品）"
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
                    "実行器は利用者の DB の接続で検査し、計画の段の写しの DB を使わない。原文で写せない表（DB の外の照合順序・関数）の外部キーは、実行器の接続でも照合順序を持たないので検査が断られ、前から在る問題の水準 fk-check-needs-external-collation の腕を通る",
                    SqliteExecutorCheckScope
                ),
                AxisAnswer.Cross(
                    "name-form",
                    In("plain", "non-ascii-case-twin-object-name"),
                    [
                        Out(
                            "padded",
                            Accept(
                                "前後の空白だけ違う表名は SQLite でも別の表で、検査が断られた表の集まりの比べ方（SqliteIdentifier.NameComparer）も別の表として扱う。比べ方の腕は ASCII の外の双子の水準が照らす"
                            )
                        ),
                        Out(
                            "case-twin",
                            Accept(
                                "依存の物が読む列の名前の双子の水準で、外部キーの検査は表ごとに走り列名を比べない"
                            )
                        ),
                        Out(
                            "non-ascii",
                            Accept(
                                "双子でない ASCII の外の表名は比べ方で取り違える相手が無く、双子の水準と同じ比べ方を通る"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "reference-form",
                    "外部キーの検査は依存の物を読まず、依存の物が列を名前で読むか位置で読み書きするかで分岐しない"
                ),
                AxisAnswer.Irrelevant(
                    "change",
                    "実行器はスクリプトを流した後に子の表ごとの違反を同期の前と比べ、変更の種類を読まない"
                ),
                AxisAnswer.Cross(
                    "timing",
                    In("existing-before-sync", "made-by-same-sync"),
                    [
                        Out(
                            "dropped-in-same-sync",
                            Accept(
                                "同じ同期で消える表は同期の後の表の一覧（pragma_table_list）に無く、後の検査を通らない（前の検査の数は比べる相手が無いので数えない）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "後ろに続く文は原文の判定（項目 4xs1）の軸で、外部キーの検査に関係しない"
                ),
                AxisAnswer.Irrelevant(
                    "key-collation",
                    "軸の水準は UPSERT の的のキーの照合順序で、外部キーの検査は UPSERT の的を読まない。外部キーの親のキーの照合順序（主キー・一意制約・一意の索引 × DB の外の照合順序）は前から在る問題の水準 fk-check-needs-external-collation の行が照らす",
                    SqliteExecutorCheckScope
                ),
                AxisAnswer.Irrelevant(
                    "import-discard",
                    "実行器の検査は取込警告を読まず、表の一覧と検査の答えだけで決まる。取込が捨てた外部キー（無い列への外部キーを含む）の子の表は、検査が断られれば前から在る問題の水準 fk-parent-not-unique と同じ腕を通る"
                ),
                AxisAnswer.Irrelevant(
                    "table-option",
                    "表ごとの外部キーの検査（PRAGMA foreign_key_check(表)）は表のオプションで分岐しない"
                ),
                AxisAnswer.Cross(
                    "existing-problem",
                    In(
                        "none",
                        "fk-violation",
                        "fk-parent-not-unique",
                        "fk-check-needs-external-collation"
                    ),
                    [
                        .. OutEach(
                            Accept(
                                "読めないビュー・発火できないトリガーの前後の比較は実行器の別の部品（行 realdb-view-already-broken-is-not-named・realdb-trigger-already-broken-is-not-named）で、外部キーの検査の腕と別"
                            ),
                            "broken-view",
                            "broken-trigger"
                        ),
                    ]
                )
            ),
            SqliteAnswerOnly(
                "m6-xsb6",
                "6 回目の効果測定の 6XSB6：STRICT の表は列の宣言の型が INT・INTEGER・REAL・TEXT・BLOB・ANY でない列の ALTER TABLE … ADD COLUMN を断るのに、計画は図の型の表記のまま列の追加を流し、同期全体が巻き戻った（DATETIME・NVARCHAR(50)・DECIMAL(10,2)・INT(10) など）。取込が STRICT の表を事実（ITableColumnTypeRestriction）として持ち帰り、計画の除外の周の規則 ExcludeAddColumnsRefusedByTableTypes が、作り直さない表への断られる型の列の追加を外して AddColumnTypeRefusedByTable で名指しする（作り直しは STRICT を落として表を作るので外さない）",
                AxisAnswer.Cross(
                    "object-kind",
                    In("table"),
                    [
                        .. OutEach(
                            Accept(
                                    "規則は表の STRICT の事実と、選んだ列の追加の項目の図の型の表記だけを読み、ビュー・トリガー・索引・生成列・UPSERT の的を読まない（依存の物が列の追加で壊れる腕は依存の物の規則の項目 m5-xs1・m5-pc1）"
                                )
                                .Within(SqliteWholeScope),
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
                    "規則は計画の段の写しの DB を使わず、取込が PRAGMA table_list の strict の列から持ち帰る事実だけを読む。原文で写せない表（DB の外の照合順序・関数）も PRAGMA table_list は STRICT を返すので、同じ事実になる",
                    SqliteWholeScope
                ),
                AxisAnswer.Cross(
                    "name-form",
                    In("plain"),
                    [
                        Out(
                            "padded",
                            Accept(
                                    "前後に空白のある表名の表は DDL・同期の入口が断り、計画の規則へ届かない。前後に空白のある型の表記も同じ入口（SqlTypeText）が断るので、判定は空白を除かない"
                                )
                                .Within(SqliteWholeScope)
                        ),
                        Out(
                            "case-twin",
                            Accept(
                                    "規則は足す列の名前を比べず、列の追加の項目の型の表記だけを判定に使う（大文字小文字だけ違う双子の列は判定に効かない）"
                                )
                                .Within(SqliteWholeScope)
                        ),
                        Out(
                            "non-ascii",
                            Accept(
                                    "事実の表名は DB の綴りで、項目の表名は取り込んだ図の同じ綴りなので、ASCII の外の表名も SchemaNames の規則で同じ表に当たる（比べ方に食い違う相手が無い）"
                                )
                                .Within(SqliteWholeScope)
                        ),
                        Out(
                            "non-ascii-case-twin-object-name",
                            Accept(
                                    "取込は名前の衝突で捨てた双子の表を事実に入れない（SqliteSchemaImporter が取り込んだ表だけを STRICT の表に積む）ので、捨てた双子の STRICT が取り込んだ表の列の追加を外さない"
                                )
                                .Within(SqliteWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "reference-form",
                    "規則は依存の物を読まず、依存の物が列を名前で読むか位置で読み書きするかで分岐しない。位置で読み書きする物のある表の列の追加は、規則の表で前の位置の規則が先に外す",
                    SqliteWholeScope
                ),
                AxisAnswer.Cross(
                    "change",
                    In("add-column"),
                    [
                        .. OutEach(
                            Accept(
                                    "列の削除・型の変更・列順と名前の変更は表を作り直し、作り直しは STRICT を落として新しい表を作る（TableRebuildDropsColumnAttribute が告げる）ので、規則は作り直す表の列の追加を外さない（行 realdb-grid-table-option-strict-rebuild-with-add-datetime-column-is-not-named）"
                                )
                                .Within(SqliteWholeScope),
                            "drop-read-column",
                            "drop-other-column",
                            "type-change-other-column",
                            "reorder-columns",
                            "rename-middle-column",
                            "rename-last-column"
                        ),
                        Out(
                            "drop-table",
                            Accept(
                                    "表の削除は列を足さない。同じ同期で消す表へ列を足す項目は差分が作らない"
                                )
                                .Within(SqliteWholeScope)
                        ),
                        Out(
                            "compensating-across-tables",
                            Accept(
                                    "規則は表ごとに列の追加の項目を判定し、ほかの表の変更を読まない。表をまたぐ打ち消しの列の追加の側は水準 add-column と同じ腕を通る"
                                )
                                .Within(SqliteWholeScope)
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
                                    "同じ同期で作る表は図から作り、DDL は STRICT を書かないので型を限らない（取込の事実にも無い）"
                                )
                                .Within(SqliteWholeScope)
                        ),
                        Out(
                            "dropped-in-same-sync",
                            Accept(
                                    "同じ同期で消す表は列の追加の項目を持たない（差分は消す表の列を足さない）"
                                )
                                .Within(SqliteWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "規則は DB の定義の原文を読まず、PRAGMA table_list の strict の列から持ち帰る事実だけを読む。原文が 1 つの CREATE 文でない表も、PRAGMA が STRICT を返せば同じ事実になる",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "key-collation",
                    "規則は UPSERT の的のキーを読まず、足す列の型の表記と表の STRICT の事実だけで決まる",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "import-discard",
                    "規則は取込警告を読まない。取込が物を捨てた表は作り直しを守る規則が作り直しの項目を外すが、列の追加は作り直さずに流れるので、STRICT の表なら同じく規則が判定する",
                    SqliteWholeScope
                ),
                AxisAnswer.Cross(
                    "table-option",
                    [
                        InWith(
                            "none",
                            Expect("realdb-grid-table-option-none-add-datetime-column-is-not-named")
                        ),
                        InWith(
                            "strict",
                            Expect("realdb-grid-table-option-strict-add-datetime-column-is-named")
                        ),
                        InWith(
                            "without-rowid",
                            Expect(
                                "realdb-grid-table-option-without-rowid-add-datetime-column-is-not-named"
                            )
                        ),
                    ],
                    []
                ),
                AxisAnswer.Irrelevant(
                    "existing-problem",
                    "規則は行のデータ・外部キーの違反・ビューとトリガーの状態を読まず、取込の STRICT の事実と足す列の型の表記だけで決まる",
                    SqliteWholeScope
                ),
                AxisAnswer.Cross(
                    "table-option-statement",
                    [
                        InWith(
                            "strict-add-column",
                            Expect(
                                "realdb-grid-table-option-strict-add-int-with-argument-column-is-named"
                            )
                        ),
                        InWith(
                            "without-rowid-add-column",
                            Expect(
                                "realdb-grid-table-option-without-rowid-add-int-with-argument-column-is-not-named"
                            )
                        ),
                        .. In("strict-rebuild", "without-rowid-rebuild"),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "依存の物の判定は写しの DB で型 ANY の列を足して試すので足す列の型を見ず、規則の表で前の依存の物の規則が外した列の追加はこの規則に届かない"
                                )
                                .Within(SqliteWholeScope),
                            "strict-dependents",
                            "without-rowid-dependents"
                        ),
                    ]
                )
            ),
            SqliteAnswerOnly(
                "g2-rebuild-temp-name",
                "区切り G2 の項目 4：SQLite の作り直しの一時表の名前が固定の接尾辞（{表}_quicker_rebuild）で、その名前の利用者の表が DB にあると、作り直しが表の作成で断られて同期全体が警告なしに巻き戻った（計画の段の写しは同じ名前で置き換えるので、依存の物がある表では偽の名指しで読まない列の削除まで外した）。一時の名前を双方向同期の補助の物の前置きの下（SyncAuxiliaryNames.RebuildTable＝quicker_sync_rebuild_{表}）で作り、同期スクリプトと写しは作り直す表の一時の名前 1 つだけを先に DROP TABLE IF EXISTS で消す",
                AxisAnswer.Cross(
                    "object-kind",
                    In("table", "view", "trigger"),
                    [
                        .. OutEach(
                            Accept(
                                    "索引は作り直しの後に原文で作り直し、一時の名前を読まない。写しの索引の判定は置き換えた表の索引を原文で作り直すだけで、一時の名前の表の索引を数えない"
                                )
                                .Within(SqliteWholeScope),
                            "index",
                            "expression-index",
                            "partial-index"
                        ),
                        .. OutEach(
                            Accept(
                                    "一時の名前と DROP は作り直す表の名前だけから作り、列の種類（生成列）とキー（UPSERT の的）を読まない"
                                )
                                .Within(SqliteWholeScope),
                            "generated-column",
                            "upsert-target"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "copyability",
                    "一時の名前と DROP は表の名前だけで決まり、表の原文を読まない。原文で写せない表も、写しは名前だけの表を同じ置き換えの文（SqliteLiveDependentCheck の置き換え）で置き換える",
                    SqliteWholeScope
                ),
                AxisAnswer.Cross(
                    "name-form",
                    In("plain"),
                    [
                        Out(
                            "padded",
                            Accept(
                                    "前後に空白のある表名は DDL・同期の入口が断り、作り直しに届かない"
                                )
                                .Within(SqliteWholeScope)
                        ),
                        Out(
                            "case-twin",
                            Accept(
                                    "列の名前の双子は一時の名前に効かない（一時の名前は表の名前だけから作る）"
                                )
                                .Within(SqliteWholeScope)
                        ),
                        Out(
                            "non-ascii",
                            Accept(
                                    "前置きを足した名前を 1 つの識別子として引用する（SqliteIdentifier.QuoteSimple）ので、ASCII の外の表名も同じ道を通る。SQLite の識別子の長さに上限は無い"
                                )
                                .Within(SqliteWholeScope)
                        ),
                        Out(
                            "non-ascii-case-twin-object-name",
                            Accept(
                                    "取込が捨てた双子の表は作り直さない。SQLite は ASCII の外の大文字小文字を畳まないので、作り直す表の一時の名前の DROP は双子の一時の名前の表を消さない"
                                )
                                .Within(SqliteWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "reference-form",
                    "一時の名前と DROP は依存の物を読まず、依存の物が列を名前で読むか位置で読み書きするかで分岐しない",
                    SqliteWholeScope
                ),
                AxisAnswer.Cross(
                    "change",
                    In("drop-read-column", "drop-other-column"),
                    [
                        Out(
                            "add-column",
                            Accept(
                                    "作り直さない表の列の追加は ADD COLUMN で流し、一時の名前を使わない（写しも同じ）"
                                )
                                .Within(SqliteWholeScope)
                        ),
                        .. OutEach(
                            Accept(
                                    "作り直しの文の組み立て（SqliteSyncScriptBuilder の作り直しのブロック）は変更の種類を読まずに同じ一時の名前と DROP を出し、写しの置き換えも同じ文を通る。列の削除の水準と同じ道"
                                )
                                .Within(SqliteWholeScope),
                            "type-change-other-column",
                            "reorder-columns",
                            "rename-middle-column",
                            "rename-last-column",
                            "compensating-across-tables"
                        ),
                        Out(
                            "drop-table",
                            Accept(
                                    "表の削除は作り直さず DROP TABLE だけを流し、一時の名前を使わない"
                                )
                                .Within(SqliteWholeScope)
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
                                    "同じ同期で作る表は作り直さず CREATE TABLE で作り、一時の名前を使わない"
                                )
                                .Within(SqliteWholeScope)
                        ),
                        Out(
                            "dropped-in-same-sync",
                            Accept("同じ同期で消す表は作り直さない").Within(SqliteWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "DROP は一時の名前だけを書き、DB の定義の原文を読まない。前置きの下の表は取込が告知せずに外す（その原文の判定は項目 4xs1）",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "key-collation",
                    "一時の名前と DROP は UPSERT の的のキーを読まない",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "import-discard",
                    "一時の名前と DROP は取込警告を読まない。取込が物を捨てた表は作り直す項目が外れ、一時の名前を使わない",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "table-option",
                    "一時の名前と DROP は表のオプションを読まない（作り直しは表のオプションを落として新しい表を作り、TableRebuildDropsColumnAttribute が告げる）",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "existing-problem",
                    "一時の名前と DROP は行のデータ・外部キーの違反・ビューとトリガーの状態を読まない",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "table-option-statement",
                    "一時の名前と DROP は表のオプションとその文を読まない",
                    SqliteWholeScope
                )
            ),
            SqliteAnswerOnly(
                "g2-fk-uncheckable-parent-key",
                "区切り G2：SQLite の同期の実行器は同期の前に外部キーを検査できた子の表を同期の後も検査するので、同期がそうした子の表へ、親のキー（主キー・一意制約・一意の索引）が DB の外の照合順序を使う外部キーを足すと、後の検査が断られて名指しなしに同期全体が巻き戻った。取込が親のキーを事実（UncheckableParentKeys）として持ち帰り、計画の規則（ExcludeForeignKeysToUncheckableParentKeys・除外の周の単調な並び）がその外部キーの追加・作り直しを外して ForeignKeyToUncheckableParentKey で名指しする（足す表の外部キーは表の追加を外す。前から検査が断られる子の表は外さない。親の表を作り直す形も外す＝作らない形の Pending）",
                AxisAnswer.Cross(
                    "object-kind",
                    [
                        InWith(
                            "table",
                            Expect(
                                "realdb-fk-to-external-collation-parent-pk-existing-child-add-fk-is-excluded-and-named"
                            )
                        ),
                        InWith(
                            "index",
                            Expect(
                                "realdb-fk-to-external-collation-parent-unique-index-added-table-with-fk-is-excluded-and-named"
                            )
                        ),
                    ],
                    [
                        Out(
                            "expression-index",
                            Accept(
                                    "式の列を持つ一意の索引は外部キーの親のキーにならないので、取込が事実にしない（SqliteImportFidelityIntegrationTests の行 expression-unique-index）"
                                )
                                .Within(SqliteWholeScope)
                        ),
                        Out(
                            "partial-index",
                            Accept(
                                    "部分の一意の索引は外部キーの親のキーにならないので、取込が事実にしない（SqliteImportFidelityIntegrationTests の行 partial-unique-index）"
                                )
                                .Within(SqliteWholeScope)
                        ),
                        .. OutEach(
                            Accept(
                                    "規則は外部キーの項目と親のキーの事実だけを読み、ビュー・トリガー・生成列・UPSERT の的を読まない"
                                )
                                .Within(SqliteWholeScope),
                            "view",
                            "trigger",
                            "generated-column",
                            "upsert-target"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "copyability",
                    [
                        InWith(
                            "copyable",
                            Expect(
                                "realdb-fk-to-external-collation-parent-control-nocase-existing-child-add-fk-commits"
                            )
                        ),
                        InWith(
                            "column-collation",
                            Expect(
                                "realdb-fk-to-external-collation-parent-inline-unique-existing-child-add-fk-is-excluded-and-named"
                            )
                        ),
                        InWith(
                            "index-collation",
                            Expect(
                                "realdb-fk-to-external-collation-parent-index-collate-added-table-with-fk-is-excluded-and-named"
                            )
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "DB の外の関数は親のキーの照合順序を決めず、取込の事実はキーの列の照合順序だけを見る"
                                )
                                .Within(SqliteWholeScope),
                            "check-function",
                            "stored-generated-function"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "name-form",
                    In("plain"),
                    [
                        Out(
                            "padded",
                            Accept(
                                    "前後に空白のある表名・列名は DDL・同期の入口が断り、計画に届かない"
                                )
                                .Within(SqliteWholeScope)
                        ),
                        .. OutEach(
                            Accept(
                                    "事実は取り込んだ表の名前で持ち、規則は SchemaNames の規則で表と列の集合を比べる。取込が捨てた双子の表は事実に入らず、捨てた双子の列の索引の事実は残した列のキーと同じとみなして外す（保守側（除外））"
                                )
                                .Within(SqliteWholeScope),
                            "case-twin",
                            "non-ascii",
                            "non-ascii-case-twin-object-name"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "reference-form",
                    "規則は依存の物を読まず、依存の物が列を名前で読むか位置で読み書きするかで分岐しない",
                    SqliteWholeScope
                ),
                AxisAnswer.Cross(
                    "change",
                    [
                        InWith(
                            "add-column",
                            Expect(
                                "realdb-fk-to-external-collation-parent-pk-existing-child-add-fk-is-excluded-and-named"
                            )
                        ),
                        InWith(
                            "type-change-other-column",
                            Expect(
                                "realdb-fk-to-external-collation-parent-pk-with-parent-rebuild-is-excluded-and-named"
                            )
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "規則は外部キーの追加・作り直しの項目と親のキーの事実だけを読み、同じ同期のほかの変更の種類で分岐しない（列の追加と親の表の作り直しの水準が照らす）"
                                )
                                .Within(SqliteWholeScope),
                            "drop-read-column",
                            "drop-other-column",
                            "reorder-columns",
                            "rename-middle-column",
                            "rename-last-column",
                            "compensating-across-tables",
                            "drop-table"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "timing",
                    [
                        InWith(
                            "existing-before-sync",
                            Expect(
                                "realdb-fk-to-external-collation-parent-pk-existing-child-add-fk-is-excluded-and-named"
                            )
                        ),
                        InWith(
                            "made-by-same-sync",
                            Expect(
                                "realdb-fk-to-external-collation-parent-pk-added-table-with-fk-is-excluded-and-named"
                            ),
                            Expect(
                                "realdb-fk-to-external-collation-parent-pk-added-table-dependents-are-excluded-and-named"
                            )
                        ),
                    ],
                    [
                        Out(
                            "dropped-in-same-sync",
                            Accept(
                                    "同じ同期で消す表へ外部キーを足す項目は、選んでいない変更を前提にする項目として依存の除外が外す"
                                )
                                .Within(SqliteWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "取込の事実は PRAGMA（index_list・index_xinfo・collation_list）だけから作り、DB の定義の原文を流さない",
                    SqliteWholeScope
                ),
                AxisAnswer.Cross(
                    "key-collation",
                    [
                        InWith(
                            "primary-key",
                            Expect(
                                "realdb-fk-to-external-collation-parent-pk-existing-child-add-fk-is-excluded-and-named"
                            )
                        ),
                        InWith(
                            "unique",
                            Expect(
                                "realdb-fk-to-external-collation-parent-inline-unique-added-table-with-fk-is-excluded-and-named"
                            )
                        ),
                        InWith(
                            "unique-index",
                            Expect(
                                "realdb-fk-to-external-collation-parent-unique-index-added-table-with-fk-is-excluded-and-named"
                            )
                        ),
                    ],
                    [
                        Out(
                            "partial-unique-index",
                            Accept(
                                    "部分の一意の索引は外部キーの親のキーにならないので、取込が事実にしない（SqliteImportFidelityIntegrationTests の行 partial-unique-index）"
                                )
                                .Within(SqliteWholeScope)
                        ),
                        .. OutEach(
                            Accept(
                                    "組み込みの照合順序（NOCASE・RTRIM）は実行器の接続にあるので事実にならない（対照の行 realdb-fk-to-external-collation-parent-control-nocase-*）。UPSERT の的の COLLATE は親のキーに効かない"
                                )
                                .Within(SqliteWholeScope),
                            "rtrim",
                            "without-target-collate"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "import-discard",
                    "事実は取り込んだ表の一意の索引だけから作り、取込警告を読まない。取込が捨てた表は図に無く、外部キーの親にならない",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "table-option",
                    "事実と規則は表のオプションを読まない（STRICT・WITHOUT ROWID の表も一意の索引のキーの照合順序で決まる）",
                    SqliteWholeScope
                ),
                AxisAnswer.Cross(
                    "existing-problem",
                    [
                        InWith(
                            "none",
                            Expect(
                                "realdb-fk-to-external-collation-parent-pk-existing-child-add-fk-is-excluded-and-named"
                            )
                        ),
                        InWith(
                            "fk-check-needs-external-collation",
                            Expect(
                                "realdb-fk-to-external-collation-parent-pk-uncheckable-child-add-fk-commits"
                            )
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "規則は親のキーの照合順序の事実と子の表の DB の外部キーだけを読み、行の違反・一意でない親・ビュー・トリガーの状態を読まない（そうした問題の実行器の扱いは項目 m5-xsb3）"
                                )
                                .Within(SqliteWholeScope),
                            "fk-violation",
                            "fk-parent-not-unique",
                            "broken-view",
                            "broken-trigger"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "table-option-statement",
                    "事実と規則は表のオプションとその文を読まない",
                    SqliteWholeScope
                )
            ),
            SqliteAnswerOnly(
                "m6-xsb4",
                "6 回目の効果測定の 6XSB4：SQLite の取込が補助オブジェクト（索引・トリガー）を名前の順で読み、作り直しがその順で作り直したので、同じ表・同じ時点のトリガーの発火の順（SQLite は後に作ったものから発火させる）が、作った順と名前の順が逆の 2 つで入れ替わった。取込を作られた順（sqlite_master の rowid の順。計画の段の写しの DependentObjectsSql と同じ）で読む",
                AxisAnswer.Cross(
                    "object-kind",
                    In("trigger", "index", "expression-index", "partial-index"),
                    [
                        Out(
                            "table",
                            Accept(
                                    "表は補助オブジェクトに入らず、作り直しが図と live の列から作る（表を作る順は作り直しの組み立てが決める）"
                                )
                                .Within(SqliteWholeScope)
                        ),
                        Out(
                            "view",
                            Accept(
                                    "ビューは取り込まず補助オブジェクトに入らない。作り直しはビューを作り直さず、計画の段の写しはビューを作られた順の DependentObjectsSql で読む"
                                )
                                .Within(SqliteWholeScope)
                        ),
                        .. OutEach(
                            Accept(
                                    "生成列は表の列の定義で、UPSERT の的は索引・制約のキーを読む判定で、どちらも補助オブジェクトを作り直す順を読まない"
                                )
                                .Within(SqliteWholeScope),
                            "generated-column",
                            "upsert-target"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "copyability",
                    "順は sqlite_master の rowid だけで決まり、計画の段の写しの DB へ写せるかを読まない",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "name-form",
                    "順は名前を比べずに作られた順（rowid）で決まるので、前後の空白・大文字小文字だけ違う双子・ASCII の外の名前のどれでも同じ答えになる",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "reference-form",
                    "順は補助オブジェクトが列を名前で読むか位置で読み書きするかを読まない",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "change",
                    "順は取込が決め、作り直す変更（列の削除・型の変更・列順と名前の変更）はどれも同じ取込の順で補助オブジェクトを作り直す。作り直さない変更は補助オブジェクトを作り直さない",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "timing",
                    "順は同期の前の DB の sqlite_master から決まる。同じ同期で作る表・消す表の補助オブジェクトは取込に無い",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "1 つの CREATE 文でない原文は順に依らず補助オブジェクトから外し（SqliteSchemaText）、残る物の相対の順は変わらない",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "key-collation",
                    "順は索引のキーの照合順序を読まない",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "import-discard",
                    "捨てた表の補助オブジェクトは順に依らず外し、残る物の相対の順は変わらない",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "table-option",
                    "順は表のオプションを読まない。STRICT・WITHOUT ROWID の表の作り直しも同じ取込の順で補助オブジェクトを作り直す",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "existing-problem",
                    "順は行のデータ・外部キーの違反・ビューとトリガーの状態を読まない",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "table-option-statement",
                    "順は表のオプションとその文を読まない",
                    SqliteWholeScope
                )
            ),
            SqliteAnswerOnly(
                "m6-xsb7",
                "6 回目の効果測定の 6XSB7：SQLite の取込が、取り込まなかった親への外部キーを告げ分けるとき、図の名前の規則（Unicode の大文字小文字を畳み、前後の空白を除く）で取り込んだ表の辞書を引き、取り込んだ表と ASCII の外の大文字小文字・前後の空白だけ違う DB に無い親を「外した表への参照」（ForeignKeyToExcludedTable）と告げた。名前の衝突で捨てた双子を外した表の一覧へ入れ、DB にあるかを SQLite と同じ規則（ASCII だけ畳む）で引き、DB に無い親は範囲の外（ForeignKeyOutsideScope）と告げる",
                AxisAnswer.Cross(
                    "object-kind",
                    In("table"),
                    [
                        Out(
                            "view",
                            Accept(
                                    "ビューを親にする外部キーも外した表の一覧を同じ比べ方（SqliteNameEquals）で引く腕を通り、腕は捨てた双子の表の水準が照らす"
                                )
                                .Within(SqliteWholeScope)
                        ),
                        .. OutEach(
                            Accept(
                                    "告げ分けは表の外部キーの一覧（pragma_foreign_key_list）の親の表名だけを読み、トリガー・索引・生成列・UPSERT の的を読まない"
                                )
                                .Within(SqliteWholeScope),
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
                    "告げ分けはカタログの外部キーの一覧と取込の結果から決まり、表を写しの DB へ写さない",
                    SqliteWholeScope
                ),
                AxisAnswer.Cross(
                    "name-form",
                    In(
                        "plain",
                        "padded",
                        "case-twin",
                        "non-ascii",
                        "non-ascii-case-twin-object-name"
                    ),
                    []
                ),
                AxisAnswer.Irrelevant(
                    "reference-form",
                    "告げ分けは依存の物を読まない",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "change",
                    "告げ分けは取込の結果から決まり、同期の変更の種類で分岐しない（どちらの告知も子の表を守る表にする）",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "timing",
                    "告げ分けは同期の前の DB の取込で決まり、依存の物を作る時点で分岐しない",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "trailing-statement",
                    "後ろに続く文は原文の判定（項目 4xs1）の軸で、外部キーの一覧の親の表名の引き方に関係しない",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "key-collation",
                    "告げ分けは UPSERT の的のキーを読まない",
                    SqliteWholeScope
                ),
                AxisAnswer.Cross(
                    "import-discard",
                    In("fk-to-missing-table", "fk-to-case-twin-table", "fk-to-dotted-table"),
                    [
                        Out(
                            "none",
                            Accept(
                                    "取り込んだ親への外部キーはリレーションになり、告げ分けの腕を通らない"
                                )
                                .Within(SqliteWholeScope)
                        ),
                        .. OutEach(
                            Accept(
                                    "親の表を引けた後の列の解決の腕（TryResolveParentColumns）と列の衝突の告知で、親の表の告げ分けの腕を通らない"
                                )
                                .Within(SqliteWholeScope),
                            "collided-column",
                            "fk-to-missing-column",
                            "fk-to-case-twin-column",
                            "fk-to-case-twin-column-composite"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "table-option",
                    "告げ分けは外部キーの一覧の親の表名と外した表の一覧から決まり、表のオプションを読まない",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "existing-problem",
                    "告げ分けは行のデータ・外部キーの違反を読まず、カタログの外部キーの一覧だけを読む",
                    SqliteWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "table-option-statement",
                    "告げ分けは表のオプションとその文を読まない",
                    SqliteWholeScope
                )
            ),
        ];

    /// <summary>同期の計画の領域の答えだけの項目</summary>
    private static IEnumerable<BranchAxisItem> SyncPlanAnswerOnlyItems =>
        [
            AnswerOnly(
                "tn-type-spelling",
                "図に書いた型の別名・省いた長さ・空白が取込の表記と一致せず、同期しても差分が残り、片端だけの別の綴りで外部キーが張られず、長さを変えると MySQL の national 系の綴りが断られるか照合順序が消えた",
                SyncPlan,
                Dialects,
                [],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Decl(
                        "SyncDialectCapabilities.NormalizeTypeNotation",
                        "方言ごとの正規化が型の別名・省いた引数・空白を取込の表記へ寄せ、差分・外部キーの両端の型の比較・外部キーの型の組の判定がこの宣言だけを通して比べる。どの方言の綴りも、型の表の正規化の行と実 DB の閉包（*TypeNotationIntegrationTests）が照らす"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    In("selected"),
                    [
                        Out(
                            "table-rebuild",
                            Accept(
                                    "再構築は図の綴りのまま新しい表を作り、型の比較は差分の段で済んでいる"
                                )
                                .Within(SyncPlanWholeScope)
                        ),
                        .. OutEach(
                            Accept("型の比較は 2 つの表記だけを読み、文の由来を読まない")
                                .Within(SyncPlanWholeScope),
                            "implicit-fk",
                            "implicit-pk",
                            "implicit-unique",
                            "collateral-fk",
                            "fk-alter-columns",
                            "fk-alter-action",
                            "fk-alter-parent",
                            "unique-alter-renamed"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "data",
                    "型の比較も書く型の選び方も、行の値を読まない",
                    SyncPlanWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "referential-action",
                    "型の比較は参照アクションを読まない",
                    SyncPlanWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "key-kind",
                    "型の比較は 2 つの表記だけを読み、列がどのキーに入るかを読まない",
                    SyncPlanWholeScope
                ),
                AxisAnswer.Cross(
                    "column-change",
                    [
                        InWith(
                            "type-spelling-only",
                            Expect("realdb-fk-add-respelled-type-pg-integer-int4"),
                            Expect("realdb-fk-add-respelled-type-mysql-int-int4"),
                            Expect("realdb-fk-add-respelled-type-oracle-number-scale-zero"),
                            Expect("realdb-fk-add-respelled-type-sqlserver-int-integer")
                        ),
                        .. In("string-length", "type-kind"),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "綴りをそろえた後の比較は一致か不一致かだけで、数値の幅・精度の違いで分岐しない（照合順序を保つ枝は文字列型だけを通る）"
                                )
                                .Within(SyncPlanWholeScope),
                            "integer-width",
                            "fixed-variable-swap",
                            "precision-scale"
                        ),
                        .. OutEach(
                            Accept("型の表記を読まない変更").Within(SyncPlanWholeScope),
                            "nullability",
                            "not-null",
                            "drop-column",
                            "drop-column-read-by-generated"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "name-scope",
                    "型の比較は制約の名前を読まない",
                    SyncPlanWholeScope
                )
            ),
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
                        "偽の方言（Oracle・SQLite）では主キーが同じ列を同じ並びで持つ一意制約を置き換えて暗黙に外すので残る制約に数えず、真の方言（SQL Server・PostgreSQL・MySQL）は一意制約が残る（R9 が宣言を読む）。並びの違う一意制約は、5 方言とも主キーと別の制約として持つ（Oracle 23 のコンテナ・SQLite 3.49 の実ファイルで 2026-11-30 に確認）ので、宣言に依らず置き換えない（期待の行 uq-order-pk-change-onto-reordered-unique-keeps-unique）。外部キーを支えうるキー（PlanFacts.CanSupportForeignKey）は列集合のまま残す（多めに数えても余分な警告・外し直しが出るだけ）。残るキーが支えるか（前寄せのキーの削除）は 2026-12-03 のコンテナでの実測の宣言 ForeignKeySupportAfterKeyDrop で読む：Oracle 23・PostgreSQL 16 は外部キーを列集合の同じキー 1 つ（作った順で決まる）へ、SQL Server 2022 は並びまで同じキー 1 つへ結び、結んだキーの削除はほかのキーが残っても断る（ORA-02273・依存のエラー・Msg 3725）。MySQL 8.4 は結ばず、既定（restrict_fk_on_non_standard_key=ON）では参照する列と列も並びも同じ一意キーが 1 つ残れば通す（長いキー・一意でない索引しか残らなければ 1553）。前寄せを流すのは暗黙コミットの MySQL・Oracle だけで、Oracle は結んだキーを取込の事実で読む（項目 m5-pe1）",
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
                            "unique-alter-renamed",
                            Accept(
                                "名前の変わる作り直しの追加も同じ名前の重なりの判定（RemainingLiveConstraints）を通り、主キーが置き換える一意制約を残る制約に数えない枝は名前の変わり方に依らない"
                            )
                        ),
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
                            Accept(
                                "テーブル再構築の方言は SQLite だけ（TableRebuildDialects.Requires＝src/QuickER.Provider/Sync/TableRebuilds/TableRebuildDialects.cs の 12 行）で、SQLite は制約名を保存しない（名前の範囲 None＝src/QuickER.Provider.Sqlite/SqliteProvider.cs の 75 行）ので、残る一意制約との名前の重なりの判定が掛からない"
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
                    [
                        .. In("primary-key", "unique"),
                        // 複合の主キーが置き換える複合の一意制約と同じ名前の一意制約を別の表へ足す網の行（5 方言）
                        InWith(
                            "composite",
                            Expect(
                                "plan-name-collision-composite-unique-named-like-unique-replaced-by-composite-pk-pk-change-and-add"
                            )
                        ),
                        // 列の並びだけが違う一意制約（主キーとも）は、5 方言とも別の制約として持つので、差分・残る一意制約・主キーが
                        // 置き換える一意制約・表の作成が省く一意制約のどれも並びで比べる（実 DB の段は 5 方言）
                        InWith(
                            "unnamed-unique-twin",
                            Expect("uq-order-unnamed-reordered-vs-live-is-alter"),
                            Expect("uq-order-named-reordered-columns-is-alter"),
                            Expect("uq-order-reordered-twin-add-while-live-stays"),
                            Expect("uq-order-reordered-from-pk-is-created"),
                            Expect("uq-order-reordered-from-staying-pk-is-not-excluded"),
                            Expect("uq-order-pk-change-onto-reordered-unique-keeps-unique"),
                            Expect(
                                "uq-order-new-table-unique-reordered-from-pk-counts-for-name-collision"
                            ),
                            // 外部キーを支えうるキーは列集合のまま（並びで比べると、並び違いの一意制約の削除の名指しが消える）
                            Expect("uq-order-drop-of-reordered-unique-under-fk-warns"),
                            // 同期計画の生成器の一意制約の列の並びの水準（網で 5 方言・静的な規則 W4 と組む）
                            Fuzz("unique-reorder-unnamed"),
                            Fuzz("reordered-unique-twin-add"),
                            Fuzz("unique-reordered-from-pk")
                        ),
                    ],
                    [
                        Out(
                            "computed-key",
                            Accept(
                                "主キーが置き換える一意制約の数え方は列の並びだけで比べ（列が計算列かを読まない）、Oracle は仮想列を含む主キー・一意制約も受ける（実測の探り Q1・期待の行 plan-pk-change-onto-computed-column-nullable-virtual の Oracle はコミットする）"
                            )
                        ),
                        Out("no-key", Accept("主キーの無い表は主キーが一意制約を置き換えない")),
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
                    [
                        .. In("other-table", "dialect-scope"),
                        // 主キーが置き換える一意制約と同じ名前の一意制約を、別のスキーマの同じ名前の表へ足す網の行（5 方言）と、同じスキーマ sb の
                        // 中の対照の行
                        InWith(
                            "other-schema",
                            Expect(
                                "plan-name-collision-unique-named-like-unique-replaced-by-pk-in-other-schema-same-table-name"
                            )
                        ),
                        InWith(
                            "other-schema-named-constraint",
                            Expect(
                                "plan-name-collision-unique-named-like-unique-replaced-by-pk-in-other-schema-same-table-name"
                            ),
                            Expect(
                                "plan-name-collision-unique-named-like-unique-replaced-by-pk-within-other-schema"
                            )
                        ),
                    ],
                    [
                        Out(
                            "delimited-name",
                            Accept(
                                "名前の重なりは名前全体を SchemaNames.AreSame で比べ、名前を区切り文字で分けない（src/QuickER.Provider/Sync/Selection/RemainingLiveConstraints.cs の 132・139 行）"
                            )
                        ),
                        Out(
                            "same-table",
                            Accept(
                                "同じ表の同じ名前の一意制約の削除と追加は、差分が 1 つの作り直し（AlterUniqueConstraint）へ畳み（SchemaDiffService.PairUniqueConstraintAlters＝src/QuickER.Provider/SchemaDiffService.cs の 893 行）、作り直しが外す一意制約は展開した並びの外す一意制約に入って残る制約に数えない（src/QuickER.Provider/Sync/Selection/RemainingLiveConstraints.cs の 105 行）ので、主キーが置き換えるかの数え方が答えを決めない"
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
                            "unique-alter-renamed",
                            Accept(
                                "一意制約の作り直しは外部キーを付ける文を作らず、外部キーの追加の並びの段を変えない"
                            )
                        ),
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
                            Accept(
                                "親の表は列の組の集合のキー（PlanIdentity.ForeignKeyPairSet）に入れず、ForeignKeyStepDefinitions.HaveSameParentAndPairs が保存する形にして SchemaNames.AreSame で別に比べる（src/QuickER.Provider/Sync/Steps/ForeignKeyStepDefinitions.cs の 24〜30 行）ので、親の表を付け替える作り直しの判定は列名の区切り文字のつなぎ方と交わらない"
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
                            "computed-key",
                            Accept(
                                "列の組の集合のキーは列名の文字列だけで組み、列が計算列かを読まない（DB も外部キーの定義を列名で比べる）"
                            )
                        ),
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
                            "unique-alter-renamed",
                            Accept(
                                "警告の Detail の形は外部キーの身元だけで決まり、どの削除の文が支えを外したか（名前の変わる作り直しか）を読まない"
                            )
                        ),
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
                    [
                        .. In("unique"),
                        InWith(
                            "composite",
                            Expect(
                                "plan-warning-unique-drop-may-break-fk-delimited-names-with-same-detail-named-per-fk"
                            )
                        ),
                    ],
                    [
                        Out(
                            "computed-key",
                            Accept(
                                "警告の Detail は外部キーの子の表と名前で組み、参照先のキーの列が計算列かを読まない"
                            )
                        ),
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
                    [
                        .. In("other-table", "dialect-scope"),
                        // 4PE5 の期待の行：子の表 pe5_a.pe5_b（別のスキーマ）の名前つきの外部キー pe5_c と、子の表 pe5_a の外部キー pe5_b.pe5_c
                        // （ドットを含む名前）の警告が、同じ Detail でも外部キーごとに 1 件ずつ出る
                        InWith(
                            "delimited-name",
                            Expect(
                                "plan-warning-unique-drop-may-break-fk-delimited-names-with-same-detail-named-per-fk"
                            )
                        ),
                        InWith(
                            "other-schema",
                            Expect(
                                "plan-warning-unique-drop-may-break-fk-delimited-names-with-same-detail-named-per-fk"
                            )
                        ),
                        InWith(
                            "other-schema-named-constraint",
                            Expect(
                                "plan-warning-unique-drop-may-break-fk-delimited-names-with-same-detail-named-per-fk"
                            )
                        ),
                    ],
                    [Out("same-table", Accept("同じ表に同じ名前の外部キーを 2 本持てない"))]
                )
            ),
            .. SyncPlanMeasure4AnswerOnlyItems,
            ComputedTypeChangeNullabilityItem,
            KeyDropGroupItem,
            KeyDropBindingItem,
        ];

    /// <summary>
    /// 夜間で見つけた 1 件目：計算列の型の変更の項目の列が図の主キーの印を持ち、選んでいない NOT NULL 化を流す（夜間 46325350292 の MySQL の
    /// 実 DB の種 1338）
    /// </summary>
    /// <remarks>
    /// 答えだけの項目にするのは、形の行（<see cref="ShapeTable"/>）が計算列を持たず、結びに要る因子（DB の計算列の NULL 許容 × 図の主キー × 主キーの
    /// 変更を選ぶか）を足すと 12 因子の網羅の配列を作り直して 5 方言の行と夜間の行の全部が入れ替わるため（費用に見合わない）。総当たりが同じ形を
    /// 作り続けることは、生成器の計算列の主キーの水準に重ねた型の変更（必須の形 <c>computed-type-change-onto-key</c>・網の 5000 種で MySQL 8 種・
    /// PostgreSQL 6 種が U1 に届いた）が受け持つ。
    /// </remarks>
    private static BranchAxisItem ComputedTypeChangeNullabilityItem =>
        AnswerOnly(
            "nt1-computed-type-pk-nullability",
            "計算列の型の変更の項目（SchemaDiffService.BuildComputedColumnTypeChange）が図の列を写して NULL 許容だけを DB の値に戻し、主キーの印を図のまま残すので、図で主キーへ足した計算列の型だけを選ぶと MySQL・PostgreSQL の同期スクリプトが選んでいない NOT NULL を書く（計画の PostSyncSchema.AllowsNull・Refusals も同じ列を読む。夜間 46325350292 の MySQL の実 DB の種 1338）",
            SyncPlan,
            ["mysql", "postgresql"],
            [
                .. new[] { "sqlserver", "oracle", "sqlite" }.Select(target => new RangeExclusion(
                    target,
                    Accept(
                        "計算列の型を式を保って変えられない方言で、型の変更の項目は選べない案内の項目になり、計画に列の変更の文が無い（期待の行 plan-computed-type-change-* の方言の腕が able=0 と文の無いことを照らす）"
                    ),
                    "SyncDialectCapabilities.SupportsComputedColumnTypeChange"
                )),
            ],
            AxisAnswer.Range(
                "dialect-declaration",
                Reads(
                    "SyncDialectCapabilities.SupportsComputedColumnTypeChange",
                    "真（PostgreSQL・MySQL）は型の変更の項目を選べ、項目の列が DB の NULL 許容と主キーの印を持つ。偽（SQL Server・Oracle・SQLite）は選べない案内の項目。判定役（静的な規則 U1・実 DB の表明 4）は宣言を読まず、計画の文と DB の列の属性の差を見る",
                    ExpectRow("plan-computed-type-change-nullable-added-to-key-type-only")
                ),
                Reads(
                    "SyncDialectCapabilities.ComputedColumnInPrimaryKey",
                    "主キーの変更も選ぶ行で、Refused（MySQL）は主キーの変更が外れて型の変更だけが NULL 許容を保ってコミットし、Accepted（PostgreSQL）は主キーの付与が計算列を NOT NULL にする（判定役 U1・表明 4 は選んだ主キーの変更の NOT NULL 化を述べたとみなす）",
                    ExpectRow("plan-computed-type-change-nullable-added-to-key-with-key-change")
                ),
                Decl(
                    "SyncDialectCapabilities.TransactionalDdl",
                    "NULL 許容を変える文はコミットする文で、断られる文ではないので、巻き戻るかどうかで結果が変わらない"
                )
            ),
            AxisAnswer.Cross(
                "step-origin",
                [
                    InWith(
                        "selected",
                        Expect("plan-computed-type-change-nullable-added-to-key-type-only")
                    ),
                    InWith(
                        "implicit-pk",
                        Expect("plan-computed-type-change-nullable-added-to-key-with-key-change")
                    ),
                ],
                [
                    Out(
                        "unique-alter-renamed",
                        Accept(
                            "一意制約の作り直しは列を書かず、計算列の型の変更の項目の列の写し方を通らない"
                        )
                    ),
                    .. OutEach(
                        Accept(
                            "直した写し方は選んだ型の変更の項目の列だけで、外し直しの外部キー・一意制約の文は列を書かない"
                        ),
                        "implicit-fk",
                        "implicit-unique",
                        "collateral-fk",
                        "fk-alter-columns",
                        "fk-alter-action",
                        "fk-alter-parent"
                    ),
                    Out(
                        "table-rebuild",
                        Accept(
                            "再構築の方言（SQLite）は計算列の型の変更を選べない（SupportsComputedColumnTypeChange が偽）"
                        )
                    ),
                ]
            ),
            AxisAnswer.Irrelevant(
                "data",
                "NULL 許容の句を書くかは行の値を読まない。主キーの変更も選び計算列が NULL の行を持つ表は付与そのものが断られ、既存の行で断られうる文の名指しが受け持つ（期待の行 realdb-pk-change-onto-computed-column-with-null-row-*）"
            ),
            AxisAnswer.Irrelevant(
                "referential-action",
                "計算列の型の変更の項目の列の写し方は参照アクションを読まない"
            ),
            AxisAnswer.Cross(
                "key-kind",
                [
                    InWith(
                        "computed-key",
                        Fuzz("computed-type-change-onto-key"),
                        Expect("plan-computed-type-change-nullable-added-to-key-type-only")
                    ),
                    InWith("primary-key", Expect("plan-computed-type-change-already-in-key")),
                    InWith(
                        "composite",
                        Expect("plan-computed-type-change-not-null-added-to-key-type-only")
                    ),
                ],
                [
                    Out(
                        "no-key",
                        Accept(
                            "直した写し方は DB の列の印（NULL 許容・主キー）だけを写し、DB の表に主キーがあるかを読まない。主キーの無い表へ計算列を含む主キーを付ける形は、型の変更の項目の列が図の主キーの印を持つ点で added-to-key と同じ腕を通る"
                        )
                    ),
                    Out(
                        "unique",
                        Accept(
                            "一意制約は列の NULL 許容を変えず、項目の列の写し方は一意制約を読まない"
                        )
                    ),
                    Out(
                        "unnamed-unique-twin",
                        Accept("一意制約の双子は計算列の型の変更の項目の列を通らない")
                    ),
                    .. OutEach(
                        Accept(
                            "SQLite の主キーの宣言の形で、SQLite は範囲の外（計算列の型の変更を選べない）"
                        ),
                        "rowid-alias",
                        "desc-key",
                        "without-rowid"
                    ),
                ]
            ),
            AxisAnswer.Cross(
                "column-change",
                [
                    InWith(
                        "integer-width",
                        Expect("plan-computed-type-change-nullable-not-in-key")
                    ),
                    InWith(
                        "nullability",
                        Expect(
                            "plan-computed-type-change-diagram-only-computed-added-to-key-states-not-null"
                        )
                    ),
                    InWith(
                        "not-null",
                        Expect("plan-computed-type-change-nullable-added-to-key-with-key-change")
                    ),
                ],
                [
                    .. OutEach(
                        Accept(
                            "項目の列の写し方は型を図の値のまま運び、型の種類・長さ・精度・綴りで分岐しない（integer-width の水準と同じ腕）"
                        ),
                        "type-kind",
                        "string-length",
                        "fixed-variable-swap",
                        "precision-scale",
                        "type-spelling-only"
                    ),
                    .. OutEach(
                        Accept("列の削除は列の変更の文を作らない"),
                        "drop-column",
                        "drop-column-read-by-generated"
                    ),
                ]
            ),
            AxisAnswer.Irrelevant(
                "name-scope",
                "計算列の型の変更の項目の列の写し方は名前を読まない"
            )
        );

    /// <summary>
    /// 5 回目の効果測定の 5S2E7：前寄せのキーの削除の組が、後ろで付け直すキーの削除を名前で数え、名前の変わる・名前の無い形への一意制約の
    /// 作り直しを付け直しに数えない
    /// </summary>
    /// <remarks>
    /// <para>
    /// 答えだけの項目にするのは、形の行（<see cref="ShapeTable"/>）の外部キーが 1 列の一意制約 <c>p.u</c> を参照し、1 列の一意制約は並べ替え
    /// られず、名前だけを変えた 1 列の一意制約は差分の列の並びの段で DB の制約と組まれて作り直しにならないため（名前の変わる作り直しを形の行で
    /// 作るには参照先のキーを 2 列にする因子が要り、網羅の配列を作り直すと 5 方言の行と夜間の行の全部が入れ替わる）。
    /// </para>
    /// <para>
    /// 受け入れは MySQL の期待の行 3 つ（名前の無い形への作り直しと付け直す一意制約 2 つ・名前の無い形への作り直しと最後のキーの削除・
    /// 名前の変わる作り直し 2 つ）と、Oracle の期待の行 2 つ（付ける文の無い主キーの削除を付け直しに数えない・主キーの変更と一意制約の
    /// 作り直しの付け直しが 2 つの組で一意制約を残す。どちらも外部キーが結ぶキーで組が決まる）と、網の関係（対の無い付け直しの検査）・
    /// 静的な規則 D9・実 DB の表明 1b の規則 2 が持つ。
    /// </para>
    /// </remarks>
    private static BranchAxisItem KeyDropGroupItem =>
        AnswerOnly(
            "m5-key-drop-group",
            "前寄せのキーの削除の組（Refusals.FindCertain）と前後の名指し（RefusableChangeNaming）が、後ろで付け直すキーの削除を名前で数え、名前の変わる・名前の無い形への一意制約の作り直し（AlterUniqueConstraint の展開）を付け直しに数えないので、MySQL で付け直すキーが 2 つの組の取り下げが起きずに一意制約が消えたまま残るか、付け直す削除を組の最後へ回さない（5 回目の効果測定の 5S2E7）",
            SyncPlan,
            ["mysql", "oracle"],
            [
                .. new[] { "sqlserver", "postgresql" }.Select(target => new RangeExclusion(
                    target,
                    Accept(
                        "DDL をトランザクションで流す方言で、計画器は前寄せの組を作らない（失敗は巻き戻るので取り下げも並べ替えも要らない）"
                    ),
                    "SyncDialectCapabilities.TransactionalDdl"
                )),
                new RangeExclusion(
                    "sqlite",
                    Accept(
                        "再構築の方言で、表の作り直しはキーを 1 つずつ外して付け直す文を持たず、前寄せの組を作らない"
                    ),
                    "src/QuickER.Provider/CLAUDE.md「テーブル再構築の合成」"
                ),
            ],
            AxisAnswer.Range(
                "dialect-declaration",
                Reads(
                    "SyncDialectCapabilities.TransactionalDdl",
                    "偽（MySQL・Oracle）だけが前寄せの組を作る。真の方言は組を作らない",
                    ExpectRow("plan-move-first-key-drop-group-renamed-rebuild-drop-last-mysql")
                ),
                Reads(
                    "SyncDialectCapabilities.ForeignKeyRequiresLeadingIndex",
                    "真（MySQL）は外部キーの列を先頭に並べるキーも支えうるキーに数え、名前の無い形へ作り直した一意制約 (w, u) でなく (u, w, id) の作り直しが組に入る",
                    ExpectRow(
                        "plan-move-first-key-drop-group-renamed-rebuild-two-readded-keeps-one-rebuild-mysql"
                    )
                ),
                Reads(
                    "SyncDialectCapabilities.ForeignKeySupportAfterKeyDrop",
                    "BoundKey（Oracle）は外部キーが結んだキー 1 つ（取込の事実。無ければ結んでいるとみなす）を支えとみなし、主キーを外すだけの削除を付け直しに数えない。SameColumnsInOrder（MySQL）は、残るキーは参照する列と列も並びも同じキーだけ、外すキーは参照する列を先頭に同じ並びで持つキーも支えとみなす",
                    ExpectRow("plan-move-first-key-drop-group-pk-drop-only-is-not-readded-oracle")
                )
            ),
            AxisAnswer.Cross(
                "step-origin",
                [
                    InWith(
                        "unique-alter-renamed",
                        Expect(
                            "plan-move-first-key-drop-group-renamed-rebuild-two-readded-keeps-one-rebuild-mysql"
                        ),
                        Expect("plan-move-first-key-drop-group-renamed-rebuild-drop-last-mysql"),
                        Expect(
                            "plan-move-first-key-drop-group-two-renamed-rebuilds-keeps-one-rebuild-mysql"
                        ),
                        Expect(
                            "plan-row-dependent-change-renamed-unique-rebuild-before-later-refusable-is-not-named"
                        )
                    ),
                    InWith(
                        "selected",
                        Expect("plan-move-first-key-drop-group-renamed-rebuild-drop-last-mysql")
                    ),
                    InWith(
                        "implicit-pk",
                        Expect("plan-move-first-key-drop-group-pk-drop-only-is-not-readded-oracle"),
                        Expect(
                            "plan-move-first-key-drop-group-pk-change-and-unique-rebuild-keeps-unique-oracle"
                        )
                    ),
                ],
                [
                    Out(
                        "implicit-unique",
                        Accept(
                            "計画器が足す一意制約の外し直しは同じ DB の制約を外して付け直す対で、名前の変わる形を作らない（直す前も付け直しに数えていた）"
                        )
                    ),
                    .. OutEach(
                        Accept("組はキーを外す文だけで、外部キーを外す・付ける文は組に入らない"),
                        "implicit-fk",
                        "collateral-fk",
                        "fk-alter-columns",
                        "fk-alter-action",
                        "fk-alter-parent"
                    ),
                    Out("table-rebuild", Accept("再構築の方言（SQLite）は前寄せの組を作らない")),
                ]
            ),
            AxisAnswer.Irrelevant(
                "data",
                "組と付け直しの数え方は文の並びと対だけを読み、行の値を読まない"
            ),
            AxisAnswer.Irrelevant(
                "referential-action",
                "組と付け直しの数え方は参照アクションを読まない"
            ),
            AxisAnswer.Cross(
                "key-kind",
                [
                    InWith(
                        "unique",
                        Expect("plan-move-first-key-drop-group-renamed-rebuild-drop-last-mysql")
                    ),
                    InWith(
                        "composite",
                        Expect(
                            "plan-move-first-key-drop-group-two-renamed-rebuilds-keeps-one-rebuild-mysql"
                        )
                    ),
                    InWith(
                        "primary-key",
                        Expect(
                            "plan-move-first-key-drop-group-pk-change-and-unique-rebuild-keeps-unique-oracle"
                        ),
                        Expect("plan-move-first-key-drop-group-pk-drop-only-is-not-readded-oracle")
                    ),
                ],
                [
                    Out("no-key", Accept("支えうるキーの無い表は組を作らない")),
                    Out(
                        "unnamed-unique-twin",
                        Accept(
                            "同じ列の並びの名前の無い双子は MySQL が 1 つの索引として持ち、組の数え方は双子かを読まない（対で数える）"
                        )
                    ),
                    Out(
                        "computed-key",
                        Accept("組と付け直しの数え方はキーの列が計算列かを読まない")
                    ),
                    .. OutEach(
                        Accept("SQLite の主キーの宣言の形で、SQLite は範囲の外"),
                        "rowid-alias",
                        "desc-key",
                        "without-rowid"
                    ),
                ]
            ),
            AxisAnswer.Irrelevant(
                "column-change",
                "組はキーを外す文だけで、列の変更の文を読まない"
            ),
            AxisAnswer.Irrelevant(
                "name-scope",
                "付け直しは同じ対（SyncStep.Pair）で数え、名前を読まない"
            )
        );

    /// <summary>
    /// 5 回目の効果測定の 5PE1：前寄せのキーの削除の判定が、同じ列集合の残るキーを外部キーの支えに数え、Oracle で外部キーが結んだ主キーの
    /// 解除を前寄せせず、MySQL で並びの違う一意制約を支えに数える
    /// </summary>
    /// <remarks>
    /// <para>
    /// 答えだけの項目にするのは、形の行（<see cref="ShapeTable"/>）の外部キーが 1 列のキーを参照し、1 列のキーは並びを持たず、Oracle の結びの
    /// 事実（取込が持ち帰る <c>SchemaForeignKeyBinding</c>）を網の入力へ写す因子も持たないため（同じ列集合のキーを 2 つ持つ親を形の行で作る
    /// には参照先のキーを 2 列にする因子が要り、網羅の配列を作り直すと 5 方言の行と夜間の行の全部が入れ替わる）。
    /// </para>
    /// <para>
    /// 受け入れは Oracle の期待の行 4 つ（結んだ主キーの解除を一意制約が残っても前寄せする〔実 DB で ORA-02273〕・一意制約へ結んだ外部キー
    /// なら前寄せせずにコミットする〔実 DB と網〕・結びの事実が無ければ結んでいるとみなす）と、MySQL の期待の行 2 つ（並びの違う一意制約しか
    /// 残らないキーの削除を前寄せする・同じ並びの一意制約が残れば前寄せしない。どちらも実 DB）が持つ。
    /// </para>
    /// </remarks>
    private static BranchAxisItem KeyDropBindingItem =>
        AnswerOnly(
            "m5-pe1",
            "前寄せのキーの削除の判定（Refusals.FindCertain の KeyDropRefusal）が、同じ列集合の残るキーを外部キーの支えに数えるので、Oracle（外部キーを 1 つのキーに結ぶ）で結んだ主キーの解除を前寄せせずに兄弟の外部キーが消えたまま残り、MySQL で参照する列と並びの違う一意制約を支えに数える（5 回目の効果測定の 5PE1）",
            SyncPlan,
            ["mysql", "oracle"],
            [
                .. new[] { "sqlserver", "postgresql" }.Select(target => new RangeExclusion(
                    target,
                    Accept(
                        "DDL をトランザクションで流す方言で、計画器は前寄せをしない（失敗は巻き戻る）。宣言 ForeignKeySupportAfterKeyDrop は BoundKey で、結びの事実は取り込まない"
                    ),
                    "SyncDialectCapabilities.TransactionalDdl"
                )),
                new RangeExclusion(
                    "sqlite",
                    Accept(
                        "再構築の方言で、表の作り直しはキーを 1 つずつ外す文を持たず、前寄せをしない"
                    ),
                    "src/QuickER.Provider/CLAUDE.md「テーブル再構築の合成」"
                ),
            ],
            AxisAnswer.Range(
                "dialect-declaration",
                Reads(
                    "SyncDialectCapabilities.ForeignKeySupportAfterKeyDrop",
                    "BoundKey（Oracle）は外部キーが結んだキー 1 つ（取込の事実。無ければ外すキーに結んでいるとみなす）だけを支えとみなす。SameColumnsInOrder（MySQL）は、残るキーは参照する列と列も並びも同じキーだけ（MySQL 8.4 の既定の restrict_fk_on_non_standard_key=ON で、長いキー・一意でない索引は残っても支えない）、外すキーは参照する列を先頭に同じ並びで持つキーも支えとみなす",
                    ExpectRow("plan-move-first-key-drop-bound-pk-under-remaining-unique-oracle")
                ),
                Reads(
                    "SyncDialectCapabilities.ForeignKeyRequiresLeadingIndex",
                    "真（MySQL）は参照する列を先頭に並べるキーも支えうるキーに数える（並びは ForeignKeySupportAfterKeyDrop が決める）",
                    ExpectRow("plan-move-first-key-drop-leading-index-out-of-order-mysql")
                ),
                Reads(
                    "SyncDialectCapabilities.TransactionalDdl",
                    "偽（MySQL・Oracle）だけが前寄せする。真の方言は残る支えを判定しない",
                    ExpectRow("plan-key-drop-leading-index-in-order-remains-mysql")
                )
            ),
            AxisAnswer.Cross(
                "step-origin",
                [
                    InWith(
                        "selected",
                        Expect("plan-move-first-key-drop-leading-index-out-of-order-mysql"),
                        Expect("plan-move-first-key-drop-under-unimported-non-unique-index-mysql"),
                        Expect("plan-move-first-key-drop-under-longer-unique-mysql"),
                        Expect("plan-move-first-drop-of-longer-unique-alone-supporting-fk-mysql"),
                        Expect("plan-key-drop-leading-index-in-order-remains-mysql")
                    ),
                    InWith(
                        "implicit-pk",
                        Expect("plan-move-first-key-drop-bound-pk-under-remaining-unique-oracle"),
                        Expect("plan-key-drop-of-pk-not-bound-by-fk-is-not-moved-first-oracle"),
                        Expect("plan-move-first-key-drop-without-binding-fact-assumes-bound-oracle")
                    ),
                ],
                [
                    .. OutEach(
                        Accept(
                            "残る支えの判定は外すキーと残るキーの集合だけを読み、削除の由来を読まない（由来ごとの組の並びと付け直しの数え方は m5-key-drop-group が受ける）"
                        ),
                        "unique-alter-renamed",
                        "implicit-unique"
                    ),
                    .. OutEach(
                        Accept(
                            "残る支えの判定はキーを外す文だけを読み、外部キーを外す・付ける文は判定に入らない"
                        ),
                        "implicit-fk",
                        "collateral-fk",
                        "fk-alter-columns",
                        "fk-alter-action",
                        "fk-alter-parent"
                    ),
                    Out("table-rebuild", Accept("再構築の方言（SQLite）は前寄せをしない")),
                ]
            ),
            AxisAnswer.Irrelevant(
                "data",
                "残る支えの判定はキーの列と結びの事実だけを読み、行の値を読まない"
            ),
            AxisAnswer.Irrelevant("referential-action", "残る支えの判定は参照アクションを読まない"),
            AxisAnswer.Cross(
                "key-kind",
                [
                    InWith(
                        "primary-key",
                        Expect("plan-move-first-key-drop-bound-pk-under-remaining-unique-oracle"),
                        Expect("plan-key-drop-of-pk-not-bound-by-fk-is-not-moved-first-oracle")
                    ),
                    InWith(
                        "composite",
                        Expect("plan-move-first-key-drop-leading-index-out-of-order-mysql"),
                        Expect("plan-move-first-key-drop-under-longer-unique-mysql"),
                        Expect("plan-move-first-drop-of-longer-unique-alone-supporting-fk-mysql"),
                        Expect("plan-key-drop-leading-index-in-order-remains-mysql")
                    ),
                ],
                [
                    Out(
                        "unique",
                        Accept(
                            "1 列のキーは並びを持たないので MySQL の並びの判定は列集合と同じ答えになる。Oracle の結びの判定はキーの種類を読まず、結んだキーの名前で比べる（主キーと一意制約の組の行が受ける）"
                        )
                    ),
                    Out("no-key", Accept("支えうるキーの無い表はキーの削除を断られない")),
                    Out(
                        "unnamed-unique-twin",
                        Accept(
                            "同じ列の並びの名前の無い双子は MySQL が 1 つの索引として持ち、Oracle は同じ並びの一意制約を 2 つ持てない（ORA-02261）"
                        )
                    ),
                    Out("computed-key", Accept("残る支えの判定はキーの列が計算列かを読まない")),
                    .. OutEach(
                        Accept("SQLite の主キーの宣言の形で、SQLite は範囲の外"),
                        "rowid-alias",
                        "desc-key",
                        "without-rowid"
                    ),
                ]
            ),
            AxisAnswer.Irrelevant(
                "column-change",
                "残る支えの判定はキーを外す文だけを読み、列の変更の文を読まない"
            ),
            AxisAnswer.Irrelevant(
                "name-scope",
                "結びの事実は子の表と外部キーの名前・親の表のキーの名前で引き、名前の範囲を読まない"
            )
        );

    /// <summary>
    /// 同期の計画の領域の答えだけの項目：4 回目の効果測定の直し残しと新規のうち、期待の行で受ける 5 件（区切り「同期の計画の直し残し（4 回目の効果測定）」
    /// で直す。形の行で受ける 4PD1・4PE2 は結び済みの項目）
    /// </summary>
    private static IEnumerable<BranchAxisItem> SyncPlanMeasure4AnswerOnlyItems =>
        [
            AnswerOnly(
                "m4-pa1",
                "SQLite の名前の無い一意制約の双子（列の並びだけが違う (a,b)・(b,a)）の片方の削除だけを選ぶと、名前の無い 2 つが同じ身元（UniqueConstraintId.Of の名前が空）になり両方消える（review-measure4 v1）",
                SyncPlan,
                ["sqlite"],
                [
                    .. new[] { "sqlserver", "postgresql", "mysql", "oracle" }.Select(
                        target => new RangeExclusion(
                            target,
                            Accept(
                                "取込が制約名を持ち帰るので名前の無い一意制約を作らず、双子は名前で見分ける（名前の無い一意制約は SQLite の取込だけが作る）"
                            ),
                            "src/QuickER.Model/CLAUDE.md「一意制約」"
                        )
                    ),
                ],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Decl(
                        "SyncDialectCapabilities.SupportsAlterColumn",
                        "偽の SQLite だけが一意制約の削除を再構築の合成へ畳み（ApplyUniqueConstraintDrops）、名前の無い双子を持つ。真の方言は一意制約を名前で外す。判定役（期待の行の rebuilds の面と実 DB の汎用の表明 3）は宣言を読まない"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    In("table-rebuild"),
                    [
                        Out(
                            "unique-alter-renamed",
                            Accept(
                                "SQLite は制約名を保存せず、一意制約の作り直しは再構築へ畳まれる（table-rebuild が受ける）"
                            )
                        ),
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
                AxisAnswer.Irrelevant(
                    "data",
                    "一意制約の身元は表・名前・列だけを読み、行の値を読まない"
                ),
                AxisAnswer.Irrelevant(
                    "referential-action",
                    "一意制約の身元は参照アクションを読まない"
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    In("unnamed-unique-twin", "unique", "composite"),
                    [
                        Out(
                            "computed-key",
                            Accept(
                                "名前の無い双子の身元は一意制約の名前と列集合だけで決まり、列が生成列かを読まない。製品の再構築は生成列を普通の列として作り直す（docs/database.md「Modeling fidelity」）ので、列の種類で DB の答えも変わらない"
                            )
                        ),
                        Out("primary-key", Accept("主キーは表に 1 つで双子にならない")),
                        Out("no-key", Accept("キーの無い表に一意制約の身元は無い")),
                        Out(
                            "rowid-alias",
                            Accept("rowid の別名は主キーの宣言の形で、一意制約の身元と別")
                        ),
                        Out(
                            "desc-key",
                            LevelReason.Pending(
                                SqliteSlice,
                                "DESC を宣言した一意制約と同じ並びの一意制約は SQLite で別の索引になり、取込は向きを持ち帰らないので並びの同じ名前の無い 2 つになる（列の並びで見分けられない）。この形は行に無い"
                            )
                        ),
                        Out("without-rowid", Accept("表の形は一意制約の身元を変えない")),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "column-change",
                    "一意制約の削除だけの形で、身元の作り方は列の変更の種類に依らない"
                ),
                AxisAnswer.Irrelevant(
                    "name-scope",
                    "名前の無い制約は名前の範囲を持たない（SQLite は制約名を保存しない）"
                )
            ),
            AnswerOnly(
                "m4-pc5",
                "SQLite の live の列の制約の INTEGER PRIMARY KEY DESC（rowid の別名でなく NULL を持てる）を別名とみなして移送の前のガードを出さず、作り直しで NULL のキーが採番の値に変わってコミットする（review-measure4 v2）",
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
                        "真の SQLite だけが単一列の INTEGER の主キーで NULL を採番の値へ置き換えるが、列の制約の DESC の主キーは置き換えない（宣言は型の綴りだけを読むので、live の別名は取込の PrimaryKeyNullabilityAdjusted の有無で見分ける）。偽の方言は NOT NULL で断る。判定役（実 DB の汎用の表明 5b と行の期待）は宣言を読まない"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    In("table-rebuild"),
                    [
                        Out(
                            "unique-alter-renamed",
                            Accept(
                                "rowid の別名の判定は主キーの宣言だけを読み、一意制約の作り直しを通らない"
                            )
                        ),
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
                    In("null", "distinct"),
                    [
                        Out(
                            "no-rows",
                            Accept(
                                "行 0 の表は NULL を持たず、ガードの有無で結果が変わらない（宣言の形の行は値のある表で照らす）"
                            )
                        ),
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
                    In("desc-key", "rowid-alias", "primary-key"),
                    [
                        Out(
                            "computed-key",
                            Accept(
                                "SQLite は生成列を PRIMARY KEY に入れられず（SQLite の CREATE TABLE の生成列の制限）、製品の再構築は生成列を普通の列として作り直す（docs/database.md「Modeling fidelity」）ので、DESC の主キーが計算列になる形が無い"
                            )
                        ),
                        Out(
                            "unnamed-unique-twin",
                            Accept(
                                "rowid の別名のガードは主キーだけを読み、一意制約の双子を読まない"
                            )
                        ),
                        Out("unique", Accept("一意制約は rowid の別名にならない")),
                        Out(
                            "composite",
                            Accept(
                                "宣言の形の取り違えは単一列の主キーだけ（複合の主キーは live でも別名にならない＝項目 fix-sq）"
                            )
                        ),
                        Out("no-key", Accept("主キーの無い表に主キーの宣言の形は無い")),
                        Out(
                            "without-rowid",
                            LevelReason.Pending(
                                SqliteSlice,
                                "WITHOUT ROWID の表は rowid を持たず、ガードの判定に入るかを確かめる行が無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "column-change",
                    "ガードの判定は live の主キーの宣言の形と NULL 許容の補正だけを読み、作り直す理由の列の変更の種類に依らない（行は別の列の型の変更で作り直す）"
                ),
                AxisAnswer.Irrelevant("name-scope", "ガードは制約の名前を読まない")
            ),
            AnswerOnly(
                "m4-pb2",
                "名前の重なりの判定（RemainingLiveConstraints・ConstraintNamesCollide）が表のスキーマを見ず、別のスキーマの残る制約と同じ名前の一意制約・外部キーの追加と作り直しと、その名前の制約を持つ表の追加を偽の重なりで外す（review-measure4 v1）",
                SyncPlan,
                ["sqlserver", "postgresql", "mysql", "oracle"],
                [
                    new(
                        "sqlite",
                        Accept("制約名を保存しないので名前の重なりが無い（名前の範囲 None）"),
                        "SyncDialectCapabilities.ConstraintNameScope"
                    ),
                ],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Decl(
                        "SyncDialectCapabilities.ConstraintNameScope",
                        "どの範囲もスキーマの中だけで、ConstraintNamesCollide がスキーマの違う 2 つの表を範囲の腕より前に外す（Schema・KeysInSchemaForeignKeysInTable・ForeignKeysInSchemaAnyInTable・None の 4 つの腕のどれにも届かない）。表の中の範囲（MySQL の一意制約・PostgreSQL の外部キー）は別の表と重ならない。判定役の R4・W3 は宣言を読まず、方言名から名前の範囲を組む独立の写し（SyncPlanStaticRules.NameScopeCollides・SameSchema）で判定する"
                    ),
                    Reads(
                        "SyncDialectCapabilities.UnqualifiedTableSchema",
                        "修飾の無い表名のスキーマ：dbo（SQL Server）・public（PostgreSQL）は修飾した既定のスキーマと同じで別のスキーマと違い、null（Oracle・MySQL）は修飾の無い名前をどのスキーマとも同じとみなす（重なりうる側）",
                        ExpectRow(
                            "realdb-name-collision-uq-add-named-like-unique-in-other-schema-sqlserver"
                        )
                    ),
                    Decl(
                        "SyncDialectCapabilities.SupportsSchemaQualifiedTableNames",
                        "真の 4 方言はドット付きの表をスキーマ付きの表として扱い、偽の SQLite は添付した DB の表として読む"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    [
                        // 選んだ一意制約の作り直し（AlterUniqueConstraint）も名前の重なりの判定を通る（SelectionRules.ItemsRequiringUnselected.cs の
                        // AddUniqueConstraint or AlterUniqueConstraint の腕）。軸に一意制約の作り直しの水準は無いので、選んだ項目の水準に行を足す
                        InWith(
                            "selected",
                            Expect(
                                "plan-name-collision-uq-rebuilt-in-other-schema-selected-rebuild-is-kept"
                            ),
                            Expect(
                                "realdb-name-collision-uq-rebuild-named-like-unique-in-other-schema-sqlserver"
                            )
                        ),
                        // 選んだ外部キーの作り直し（AlterForeignKey）は、列・参照アクション・親の表のどれが違っても同じ腕（AddForeignKey or
                        // AlterForeignKey）で名前の重なりの判定を通る。参照アクションの水準の照らす先は SQL Server の実 DB の行だけなので、網の行を足す
                        InWith(
                            "fk-alter-action",
                            Expect(
                                "plan-name-collision-fk-rebuilt-in-other-schema-selected-rebuild-is-kept"
                            ),
                            Expect(
                                "realdb-name-collision-fk-rebuild-named-like-fk-in-other-schema-sqlserver"
                            )
                        ),
                        .. In("fk-alter-columns", "fk-alter-parent"),
                    ],
                    [
                        Out(
                            "unique-alter-renamed",
                            Accept(
                                "名前の重なりの判定は足す一意制約の名前だけを読み、作り直しが名前を変えるか（名前の無い形か）を読まない（選んだ作り直しは selected の行が受ける）"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "暗黙の付け直しは同じ名前の制約を外した後に同じ表へ付け直し、名前の重なりの判定は選んだ追加・作り直しの腕だけ（src/QuickER.Provider/CLAUDE.md「選んでいない変更を前提にする項目」）"
                            ),
                            "implicit-fk",
                            "implicit-pk",
                            "implicit-unique",
                            "collateral-fk"
                        ),
                        Out(
                            "table-rebuild",
                            Accept(
                                "再構築の方言（SQLite）は名前の範囲を持たない（宣言 ConstraintNameScope が None）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant("data", "名前の重なりは名前と表だけを読み、行の値を読まない"),
                AxisAnswer.Irrelevant(
                    "referential-action",
                    "名前の重なりは参照アクションを読まない"
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    In("unique"),
                    [
                        Out(
                            "computed-key",
                            Accept(
                                "名前の重なりは制約の名前と表のスキーマだけで決まり、DB の名前の範囲もキーの列が計算列かに依らない"
                            )
                        ),
                        Out(
                            "primary-key",
                            Accept(
                                    "この規則が比べるのは残る外部キーと一意制約だけ（src/QuickER.Provider/Sync/Selection/RemainingLiveConstraints.cs）。DB の主キーの名前との重なりは項目 a1-held-names の規則が受け持つ"
                                )
                                .Within(SyncPlanWholeScope)
                        ),
                        Out(
                            "no-key",
                            Accept(
                                "キーの無い表の名前の重なりは外部キーの名前だけで、名前の範囲の軸の水準が受ける"
                            )
                        ),
                        Out(
                            "composite",
                            Accept("名前の重なりは名前と表だけを読み、構成列の数を読まない")
                        ),
                        .. OutEach(
                            Accept("SQLite の主キーの宣言の形で、SQLite は範囲の外"),
                            "rowid-alias",
                            "desc-key",
                            "without-rowid"
                        ),
                        Out(
                            "unnamed-unique-twin",
                            Accept("名前の無い制約は名前の重なりを作らない")
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant("column-change", "名前の重なりは列の変更を読まない"),
                AxisAnswer.Cross(
                    "name-scope",
                    [
                        .. In("other-table", "dialect-scope"),
                        // 実 DB の段は SQL Server だけなので、網の行（全方言）を項目の側の照らす先に足す
                        InWith(
                            "other-schema",
                            Expect(
                                "plan-name-collision-uq-moved-to-other-schema-default-selection-excludes-where-it-collides"
                            )
                        ),
                        InWith(
                            "other-schema-named-constraint",
                            Expect(
                                "plan-name-collision-uq-moved-to-other-schema-default-selection-excludes-where-it-collides"
                            ),
                            Expect(
                                "plan-name-collision-fk-moved-to-other-schema-default-selection-excludes-where-it-collides"
                            )
                        ),
                        // スキーマは表名を最初の . で分けた成分で比べる：ドットを 2 つ含む表名とドットを含む制約名の網の行（別のスキーマへ
                        // 移すと外さない・同じスキーマの中なら外す対照）
                        InWith(
                            "delimited-name",
                            Expect(
                                "plan-name-collision-uq-dotted-name-moved-to-other-schema-default-selection-excludes-where-it-collides"
                            ),
                            Expect(
                                "plan-name-collision-uq-dotted-name-moved-within-other-schema-default-selection-excludes-where-it-collides"
                            )
                        ),
                    ],
                    [
                        Out(
                            "same-table",
                            Accept(
                                "同じ表の中の名前の重なりはスキーマが同じで、スキーマで絞る腕を通らない（期待の行 realdb-name-collision-fk-named-like-unique-on-other-column-of-same-table-default-selection）"
                            )
                        ),
                    ]
                )
            ),
            AnswerOnly(
                "a1-name-casing",
                "名前の重なりの判定が、どの方言でも大文字小文字を区別せずに制約名を比べ、制約名の大文字小文字を区別する DB（PostgreSQL・Oracle）が受ける追加を偽の重なりで外す（DDL の入口の既定の主キー名の判定も同じ比べ方で図全体を断る。区切り A1）",
                SyncPlan,
                ["sqlserver", "postgresql", "mysql", "oracle"],
                [
                    new(
                        "sqlite",
                        Accept("制約名を保存しないので名前の重なりが無い（名前の範囲 None）")
                            .Within(SyncPlanWholeScope),
                        "SyncDialectCapabilities.ConstraintNameScope"
                    ),
                ],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Reads(
                        "SyncDialectCapabilities.ConstraintNamesDistinguishCase",
                        "真（PostgreSQL・Oracle）は綴りが一致する名前だけを重なるとみなし、偽（SQL Server・MySQL）は大文字小文字だけの違いも重なるとみなす。値の正本は方言名で引く宣言 ConstraintNameCasing で、DDL の入口も同じ正本を引く。判定役の R4・W3・W5 は宣言を読まず、方言名で分けた独立の写し（SyncPlanStaticRules.SameConstraintName）で比べる",
                        ExpectRow("plan-constraint-name-casing-unique-like-unique-of-other-table")
                    ),
                    Decl(
                        "SyncDialectCapabilities.ConstraintNameScope",
                        "名前が同じときだけ範囲の腕へ進む。範囲の腕ごとの行は、別の表の一意制約（Schema・KeysInSchemaForeignKeysInTable）・別の表の外部キー（Schema・ForeignKeysInSchemaAnyInTable）・同じ表の種類違い（4 方言）"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    [
                        InWith(
                            "selected",
                            Expect("plan-constraint-name-casing-unique-like-unique-of-other-table"),
                            Expect("plan-constraint-name-casing-new-table-unique-like-unique"),
                            Expect("plan-constraint-name-casing-two-default-primary-keys")
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "作り直しは追加と同じ腕（AddForeignKey or AlterForeignKey・AddUniqueConstraint or AlterUniqueConstraint）で同じ判定を通り、比べ方を種類で分けない"
                                )
                                .Within(SyncPlanWholeScope),
                            "fk-alter-columns",
                            "fk-alter-action",
                            "fk-alter-parent",
                            "unique-alter-renamed"
                        ),
                        .. OutEach(
                            Accept("暗黙の付け直しは名前の重なりの判定を通らない（m4-pb2 と同じ）")
                                .Within(SyncPlanWholeScope),
                            "implicit-fk",
                            "implicit-pk",
                            "implicit-unique",
                            "collateral-fk"
                        ),
                        Out(
                            "table-rebuild",
                            Accept(
                                    "再構築の方言（SQLite）は名前の範囲を持たない（宣言 ConstraintNameScope が None）"
                                )
                                .Within(SyncPlanWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "data",
                    "名前の比べ方は名前だけを読み、行の値を読まない",
                    SyncPlanWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "referential-action",
                    "名前の比べ方は参照アクションを読まない",
                    SyncPlanWholeScope
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    [
                        InWith(
                            "unique",
                            Expect("plan-constraint-name-casing-unique-like-unique-of-other-table")
                        ),
                        InWith(
                            "primary-key",
                            Expect("plan-constraint-name-casing-two-default-primary-keys")
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "名前の比べ方は制約名の綴りだけを読み、キーの列の数・計算列か・キーの有無を読まない"
                                )
                                .Within(SyncPlanWholeScope),
                            "computed-key",
                            "composite",
                            "no-key"
                        ),
                        .. OutEach(
                            Accept("SQLite の主キーの宣言の形で、SQLite は範囲の外")
                                .Within(SyncPlanWholeScope),
                            "rowid-alias",
                            "desc-key",
                            "without-rowid"
                        ),
                        Out(
                            "unnamed-unique-twin",
                            Accept("名前の無い制約は合成名の番号で重なりを避ける")
                                .Within(SyncPlanWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "column-change",
                    "名前の比べ方は列の変更を読まない",
                    SyncPlanWholeScope
                ),
                AxisAnswer.Cross(
                    "name-scope",
                    [
                        InWith(
                            "other-table",
                            Expect("plan-constraint-name-casing-unique-like-unique-of-other-table"),
                            Expect("plan-constraint-name-casing-fk-like-fk-of-other-table")
                        ),
                        InWith(
                            "same-table",
                            Expect("plan-constraint-name-casing-unique-like-unique-of-same-table"),
                            Expect("plan-constraint-name-casing-fk-like-unique-of-same-table")
                        ),
                        InWith(
                            "dialect-scope",
                            Expect("plan-constraint-name-casing-fk-like-fk-of-other-table")
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "スキーマの比べ方は変えず、名前の比べ方と独立に掛かる（別のスキーマは m4-pb2 の行が受ける）"
                                )
                                .Within(SyncPlanWholeScope),
                            "other-schema",
                            "other-schema-named-constraint",
                            "delimited-name"
                        ),
                    ]
                )
            ),
            AnswerOnly(
                "a1-held-names",
                "同期が作る制約の名前が、図に入らない DB の制約（主キーの実際の名前・無効化された制約・範囲の外か取り込まない表を参照する外部キー）と重なると、計画が名指しせずに流して DB が断り、暗黙コミットの方言では前の文が適用されたまま残る。同じ同期が外す主キーの名前を使う表の追加も、主キーを外す文より前に流れるので断られる（区切り A1）",
                SyncPlan,
                ["sqlserver", "postgresql", "mysql", "oracle"],
                [
                    new(
                        "sqlite",
                        Accept("制約名を保存しないので名前の重なりが無い（名前の範囲 None）")
                            .Within(SyncPlanWholeScope),
                        "SyncDialectCapabilities.ConstraintNameScope"
                    ),
                ],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Reads(
                        "SyncDialectCapabilities.ConstraintNameScope",
                        "None（SQLite）は規則の門で何も外さない。Schema（SQL Server・Oracle）は種類に依らず重なり、KeysInSchemaForeignKeysInTable（PostgreSQL）は別の表の主キーと外部キーは重ならず、ForeignKeysInSchemaAnyInTable（MySQL）は主キーの名前がいつも PRIMARY なので主キーと重ならず、図に入らない外部キーとだけ重なる。判定役の R4・W6 は宣言を読まず、方言名から名前の範囲を組む独立の写し（SyncPlanStaticRules.NameScopeCollides）で判定する",
                        ExpectRow("plan-held-constraint-name-fk-like-unchanged-pk-of-other-table")
                    ),
                    Reads(
                        "SyncDialectCapabilities.ConstraintNamesDistinguishCase",
                        "大文字小文字だけ違う主キーの別名は、SQL Server だけが重なる",
                        ExpectRow(
                            "plan-held-constraint-name-new-table-like-unchanged-pk-in-other-case"
                        )
                    ),
                    Decl(
                        "SyncDialectCapabilities.IdentifierLengthLimit",
                        "作る制約の名前は上限で縮めた実効名（ConstraintNames.PrimaryKey・UniqueConstraintNaming.Resolve・PlanIdentity.SelectedForeignKeyName）で比べ、同期が作る名前と同じにする"
                    ),
                    Reads(
                        "SyncDialectCapabilities.AlterColumnRequiresKeyConstraintRebuild",
                        "真の方言（SQL Server）だけ、主キーの列の変更を主キーを作る項目に数える",
                        ExpectRow(
                            "plan-held-constraint-name-re-added-pk-like-unchanged-pk-of-other-table"
                        )
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    [
                        InWith(
                            "selected",
                            Expect("plan-held-constraint-name-new-table-like-unchanged-default-pk"),
                            Expect("plan-held-constraint-name-new-table-like-dropped-default-pk"),
                            Expect("plan-held-constraint-name-fk-like-unchanged-pk-of-same-table"),
                            Fuzz("held-constraint-name")
                        ),
                        // SQL Server の主キーの列の変更は、変えない主キーを外して既定名で付け直す（別名の主キーは名前が変わる）
                        InWith(
                            "implicit-pk",
                            Expect(
                                "plan-held-constraint-name-re-added-pk-like-unchanged-pk-of-other-table"
                            ),
                            Expect("plan-held-constraint-name-re-added-pk-like-remaining-unique"),
                            Fuzz("held-constraint-name")
                        ),
                        InWith(
                            "fk-alter-action",
                            Expect("plan-held-constraint-name-respelled-fk-like-unchanged-pk")
                        ),
                        InWith(
                            "unique-alter-renamed",
                            Expect("plan-held-constraint-name-renamed-unique-like-unchanged-pk")
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "暗黙の付け直しは、同じ同期が外した外部キー・一意制約を同じ表へ同じ名前で付け直すので、ほかの DB の制約と新しく重ならない"
                                )
                                .Within(SyncPlanWholeScope),
                            "implicit-fk",
                            "implicit-unique",
                            "collateral-fk"
                        ),
                        Out(
                            "table-rebuild",
                            Accept(
                                    "再構築の方言（SQLite）は名前の範囲を持たない（宣言 ConstraintNameScope が None）"
                                )
                                .Within(SyncPlanWholeScope)
                        ),
                        .. OutEach(
                            Accept(
                                    "作り直しは追加と同じ腕（AddForeignKey or AlterForeignKey・AddUniqueConstraint or AlterUniqueConstraint）で名前を作り、同じ判定を通る"
                                )
                                .Within(SyncPlanWholeScope),
                            "fk-alter-columns",
                            "fk-alter-parent"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "data",
                    "名前の重なりは名前だけを読み、行の値を読まない",
                    SyncPlanWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "referential-action",
                    "名前の重なりは参照アクションを読まない",
                    SyncPlanWholeScope
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    [
                        InWith(
                            "primary-key",
                            Expect("plan-held-constraint-name-new-table-like-unchanged-aliased-pk")
                        ),
                        InWith(
                            "unique",
                            Expect(
                                "plan-held-constraint-name-unique-like-disabled-unique-of-same-table"
                            )
                        ),
                        // 図の表が主キーの列を持たない主キー（無効化された主キー）は、主キーの変更が外さない
                        InWith(
                            "no-key",
                            Expect("plan-held-constraint-name-new-table-like-disabled-pk"),
                            Expect(
                                "plan-held-constraint-name-new-table-like-disabled-pk-of-table-gaining-pk"
                            )
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "名前の重なりは制約名の綴りと種類だけを読み、キーの列の数・計算列かを読まない"
                                )
                                .Within(SyncPlanWholeScope),
                            "computed-key",
                            "composite"
                        ),
                        .. OutEach(
                            Accept("SQLite の主キーの宣言の形で、SQLite は範囲の外")
                                .Within(SyncPlanWholeScope),
                            "rowid-alias",
                            "desc-key",
                            "without-rowid"
                        ),
                        Out(
                            "unnamed-unique-twin",
                            Accept("名前の無い制約は合成名の番号で重なりを避ける")
                                .Within(SyncPlanWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "column-change",
                    "名前の重なりは列の変更を読まない（主キーの列の変更による付け直しは step-origin の implicit-pk が受ける）",
                    SyncPlanWholeScope
                ),
                AxisAnswer.Cross(
                    "name-scope",
                    [
                        InWith(
                            "other-table",
                            Expect(
                                "plan-held-constraint-name-added-pk-like-unchanged-pk-of-other-table"
                            ),
                            Expect("plan-held-constraint-name-fk-like-unimported-fk-of-other-table")
                        ),
                        InWith(
                            "same-table",
                            Expect("plan-held-constraint-name-fk-like-disabled-fk-of-same-table"),
                            Expect("plan-held-constraint-name-fk-like-unimported-fk-of-same-table")
                        ),
                        InWith(
                            "dialect-scope",
                            Expect("plan-held-constraint-name-fk-like-unchanged-pk-of-other-table")
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "スキーマの比べ方は名前の重なりの判定（ConstraintNamesCollide）の入口の 1 か所で、相手の種類に依らない（別のスキーマは m4-pb2 の行が受ける）"
                                )
                                .Within(SyncPlanWholeScope),
                            "other-schema",
                            "other-schema-named-constraint",
                            "delimited-name"
                        ),
                    ]
                )
            ),
            AnswerOnly(
                "e16-diagram-names",
                "図の 2 つの制約（一意制約・外部キー・既定名の主キー）が同じ名前で、同じ同期が両方を作ると、計画が名指しせずに流して DB が 2 つ目を断り、暗黙コミットの方言では前の文が適用されたまま残る。DDL の入口も既定の主キー名どうしの組しか断らなかった（区切り E16）",
                SyncPlan,
                ["sqlserver", "postgresql", "mysql", "oracle"],
                [
                    new(
                        "sqlite",
                        Accept("制約名を保存しないので名前の重なりが無い（名前の範囲 None）")
                            .Within(SyncPlanWholeScope),
                        "SyncDialectCapabilities.ConstraintNameScope"
                    ),
                ],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Reads(
                        "SyncDialectCapabilities.ConstraintNameScope",
                        "None（SQLite）は規則の門で何も外さない。Schema（SQL Server・Oracle）は種類に依らず重なり、KeysInSchemaForeignKeysInTable（PostgreSQL）は別の表の外部キーが重ならず、ForeignKeysInSchemaAnyInTable（MySQL）は別の表の一意制約と重ならない。判定の式（ConstraintNameCollisions.Collide）は DDL の入口と同じ 1 か所。判定役の R4・W5 は宣言を読まず、方言名から名前の範囲を組む独立の写し（SyncPlanStaticRules.NameScopeCollides）で判定する",
                        ExpectRow("plan-diagram-constraint-name-unique-and-foreign-key-other-table")
                    ),
                    Reads(
                        "SyncDialectCapabilities.ConstraintNamesDistinguishCase",
                        "大文字小文字だけ違う名前は SQL Server・MySQL だけが重なる",
                        ExpectRow(
                            "plan-diagram-constraint-name-uniques-same-table-differing-only-in-case"
                        )
                    ),
                    Decl(
                        "SyncDialectCapabilities.IdentifierLengthLimit",
                        "作る制約の名前は上限で縮めた実効名（ConstraintNames.PrimaryKey・UniqueConstraintNaming.Resolve・PlanIdentity.SelectedForeignKeyName）で比べ、同期が作る名前と同じにする"
                    ),
                    Reads(
                        "SyncDialectCapabilities.AlterColumnRequiresKeyConstraintRebuild",
                        "真の方言（SQL Server）だけ、主キーの列の変更を主キーを作る項目に数える",
                        ExpectRow("plan-diagram-constraint-name-re-added-primary-key-and-new-table")
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    [
                        InWith(
                            "selected",
                            Expect("plan-diagram-constraint-name-new-tables-with-same-unique"),
                            Expect("plan-diagram-constraint-name-new-table-and-unique"),
                            Expect("plan-diagram-constraint-name-foreign-keys-other-table"),
                            // 名前を変える外部キー（古い名前の削除と新しい名前の追加）
                            Expect(
                                "plan-diagram-constraint-name-renamed-foreign-key-and-new-table"
                            ),
                            Fuzz("diagram-constraint-name")
                        ),
                        // SQL Server の主キーの列の変更は、別名の主キーを外して既定名で付け直す
                        InWith(
                            "implicit-pk",
                            Expect("plan-diagram-constraint-name-re-added-primary-keys"),
                            Fuzz("diagram-constraint-name")
                        ),
                        // 名前を保った作り直しは、段が後でも残す（外すと DB の古い制約が残って相手も足せない）
                        InWith(
                            "fk-alter-columns",
                            Expect(
                                "plan-diagram-constraint-name-rebuilt-foreign-key-and-new-table"
                            ),
                            Fuzz("diagram-constraint-name")
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "暗黙の付け直しは、同じ同期が外した外部キー・一意制約を同じ表へ同じ名前で付け直す。その名前は同期の後も残る DB の制約の名前で、使う項目は m4-pb2 の規則（RemainingLiveConstraints）が外す"
                                )
                                .Within(SyncPlanWholeScope),
                            "implicit-fk",
                            "implicit-unique",
                            "collateral-fk"
                        ),
                        Out(
                            "table-rebuild",
                            Accept(
                                    "再構築の方言（SQLite）は名前の範囲を持たない（宣言 ConstraintNameScope が None）"
                                )
                                .Within(SyncPlanWholeScope)
                        ),
                        .. OutEach(
                            Accept(
                                    "作り直しは列の変更と同じ腕（AddForeignKey or AlterForeignKey・AddUniqueConstraint or AlterUniqueConstraint）で名前を作り、参照アクション・参照先・前の名前に依らず同じ判定を通る"
                                )
                                .Within(SyncPlanWholeScope),
                            "fk-alter-action",
                            "fk-alter-parent",
                            "unique-alter-renamed"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "data",
                    "名前の重なりは名前だけを読み、行の値を読まない",
                    SyncPlanWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "referential-action",
                    "名前の重なりは参照アクションを読まない",
                    SyncPlanWholeScope
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    [
                        InWith(
                            "primary-key",
                            Expect(
                                "plan-diagram-constraint-name-new-table-own-primary-key-and-unique"
                            )
                        ),
                        InWith(
                            "unique",
                            Expect("plan-diagram-constraint-name-uniques-same-table"),
                            Expect("plan-diagram-constraint-name-uniques-other-table")
                        ),
                        InWith(
                            "no-key",
                            Expect("plan-diagram-constraint-name-primary-key-and-unique")
                        ),
                        InWith(
                            "composite",
                            Expect(
                                "plan-diagram-constraint-name-unique-and-foreign-key-on-its-index"
                            )
                        ),
                    ],
                    [
                        Out(
                            "computed-key",
                            Accept("名前の重なりは制約名の綴りと種類だけを読み、計算列かを読まない")
                                .Within(SyncPlanWholeScope)
                        ),
                        .. OutEach(
                            Accept("SQLite の主キーの宣言の形で、SQLite は範囲の外")
                                .Within(SyncPlanWholeScope),
                            "rowid-alias",
                            "desc-key",
                            "without-rowid"
                        ),
                        Out(
                            "unnamed-unique-twin",
                            Accept("名前の無い制約は合成名の番号で重なりを避ける")
                                .Within(SyncPlanWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "column-change",
                    "名前の重なりは列の変更を読まない（主キーの列の変更による付け直しは step-origin の implicit-pk が受ける）",
                    SyncPlanWholeScope
                ),
                AxisAnswer.Cross(
                    "name-scope",
                    [
                        InWith(
                            "same-table",
                            Expect("plan-diagram-constraint-name-foreign-keys-same-table"),
                            Expect("plan-diagram-constraint-name-unique-and-foreign-key-same-table")
                        ),
                        InWith(
                            "other-table",
                            Expect("plan-diagram-constraint-name-uniques-other-table"),
                            Expect("plan-diagram-constraint-name-foreign-keys-other-table")
                        ),
                        InWith(
                            "dialect-scope",
                            Expect(
                                "plan-diagram-constraint-name-unique-and-foreign-key-other-table"
                            )
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "スキーマの比べ方は名前の重なりの判定（ConstraintNamesCollide）の入口の 1 か所で、制約の種類に依らない（別のスキーマは m4-pb2 と g2-default-pk-name の行が受ける）"
                                )
                                .Within(SyncPlanWholeScope),
                            "other-schema",
                            "other-schema-named-constraint",
                            "delimited-name"
                        ),
                    ]
                )
            ),
            AnswerOnly(
                "e53-fk-replacement",
                "同じ定義の外部キーを外す項目と作る項目（名前の変更・入れ替え・2 本を 1 本へ）を両方選び、作る側だけを除外の規則が外すと、選んだ削除が流れて DB から外部キーが消える。外す側だけが外れると同じ定義の外部キーが 2 本になる（区切り E53）",
                SyncPlan,
                ["sqlserver", "postgresql", "mysql", "oracle", "sqlite"],
                [],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Reads(
                        "SyncDialectCapabilities.PersistsForeignKeyConstraintNames",
                        "真の方言は名前だけの違いが削除と追加になる。偽の方言（SQLite）は名前だけの違いが差分に出ず、2 本の作り直しか削除と作り直しが互い違いに組まれる。規則はどちらも同じ組の定義で判定する",
                        ExpectRow("plan-fk-replacement-unnamed-crossed-rebuilds")
                    ),
                    Reads(
                        "SyncDialectCapabilities.AllowsDuplicateForeignKeyDefinitions",
                        "真の方言だけが同じ定義の 2 本を持て、1 対 1 の組が要る。偽の方言（Oracle）は 1 本ずつで、作り直しの古い側が残るときの追加をこの規則が先に外す",
                        ExpectRow("plan-fk-replacement-two-to-one")
                    ),
                    Reads(
                        "SyncDialectCapabilities.SupportsOnUpdateAction",
                        "真の方言は ON UPDATE だけが違う 2 本を参照アクションで見分ける。偽の方言（Oracle）は同じ定義の 2 本を持てない",
                        ExpectRow("plan-fk-replacement-two-to-one-prefers-same-update-action")
                    ),
                    Decl(
                        "SyncDialectCapabilities.SupportsSetDefaultAction",
                        "偽の方言（MySQL・Oracle）は SET DEFAULT を NO ACTION へ畳んだ値で比べる。差分の比べ方と同じ EffectiveOnDelete・EffectiveOnUpdate を通し、変わるのは同じ定義の 2 本のどちらを組にするかだけ"
                    ),
                    Decl(
                        "SyncDialectCapabilities.IdentifierLengthLimit",
                        "組の順と名指しは上限で縮めた実効名（PlanIdentity.SelectedForeignKeyName）を読み、同期が付ける名前と同じにする"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    [
                        InWith(
                            "selected",
                            Expect("plan-fk-replacement-name-taken-in-diagram"),
                            Expect("plan-fk-replacement-drop-only"),
                            Expect("plan-fk-replacement-both-applied"),
                            Fuzz("fk-replacement"),
                            Fuzz("fk-replacement-split")
                        ),
                        InWith(
                            "table-rebuild",
                            Expect("plan-fk-replacement-unnamed-crossed-rebuilds"),
                            Expect("plan-fk-replacement-unnamed-drop-and-rebuild"),
                            Expect(
                                "realdb-split-fk-replacement-add-column-is-not-judged-as-rebuilt"
                            )
                        ),
                        InWith(
                            "fk-alter-columns",
                            Expect("plan-fk-replacement-shifted-names-create-withdrawn"),
                            Expect("plan-fk-replacement-shifted-names-rebuild-withdrawn")
                        ),
                        InWith(
                            "fk-alter-parent",
                            Expect("plan-fk-replacement-swapped-names-rebuild-withdrawn")
                        ),
                        // 参照アクションだけの作り直しは 1 つの項目が同じ定義の外部キーを外して作るので、組に入れない
                        InWith(
                            "fk-alter-action",
                            Expect("plan-fk-replacement-one-of-two-beside-action-rebuild")
                        ),
                        // 組の両方を外して残した外部キーは、親のキーと両端の型の変更の前後で外して付け直す
                        InWith(
                            "implicit-fk",
                            Expect("plan-fk-replacement-parent-key-rebuilt"),
                            Expect("plan-fk-replacement-both-ends-change-type"),
                            Expect("plan-fk-replacement-parent-key-lost")
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "組は選んだ外部キーの項目だけから決め、組み立てが足す文と一意制約・主キーの項目を読まない"
                                )
                                .Within(SyncPlanWholeScope),
                            "implicit-pk",
                            "implicit-unique",
                            "collateral-fk",
                            "unique-alter-renamed"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "data",
                    "組は図の定義と項目が残っているかだけで決め、行の値を読まない",
                    SyncPlanWholeScope
                ),
                AxisAnswer.Cross(
                    "referential-action",
                    [
                        InWith("no-action", Expect("plan-fk-replacement-two-to-one")),
                        InWith(
                            "cascade",
                            Expect("plan-fk-replacement-action-changed-too"),
                            Expect("plan-fk-replacement-two-to-one-prefers-same-action")
                        ),
                        InWith(
                            "set-null",
                            Expect("plan-fk-replacement-set-null-on-not-null-column")
                        ),
                        InWith(
                            "on-update",
                            Expect("plan-fk-replacement-two-to-one-prefers-same-update-action")
                        ),
                    ],
                    [
                        Out(
                            "set-default",
                            Accept(
                                    "参照アクションは畳んだ値が同じかだけを比べ、値の種類で分岐しない"
                                )
                                .Within(SyncPlanWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    [
                        InWith(
                            "primary-key",
                            Expect("plan-fk-replacement-name-taken-in-diagram"),
                            Expect("plan-fk-replacement-parent-key-rebuilt")
                        ),
                        InWith("unique", Expect("plan-fk-replacement-parent-unique-dropped")),
                        InWith(
                            "no-key",
                            Expect("plan-fk-replacement-parent-key-lost"),
                            Expect("plan-fk-replacement-type-changed-and-parent-key-dropped")
                        ),
                        InWith(
                            "composite",
                            Expect("plan-fk-replacement-composite-pairs-in-other-order")
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "組は子の表・親の表・列の組の集合だけで決め、参照先のキーの宣言の形を読まない"
                                )
                                .Within(SyncPlanWholeScope),
                            "rowid-alias",
                            "desc-key",
                            "without-rowid",
                            "unnamed-unique-twin",
                            "computed-key"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-change",
                    [
                        InWith(
                            "type-kind",
                            Expect("plan-fk-replacement-child-type-changed"),
                            Expect("plan-fk-replacement-parent-type-changed")
                        ),
                        InWith(
                            "integer-width",
                            Expect("plan-fk-replacement-both-ends-change-type")
                        ),
                        InWith(
                            "not-null",
                            Expect("plan-fk-replacement-set-null-on-not-null-column")
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "この規則は作る側が外れたことだけを見て、外した規則と列の変更の種類を読まない（どの変更で外れるかは、外した規則の行が受ける）"
                                )
                                .Within(SyncPlanWholeScope),
                            "string-length",
                            "fixed-variable-swap",
                            "precision-scale",
                            "nullability",
                            "drop-column",
                            "drop-column-read-by-generated",
                            "type-spelling-only"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "name-scope",
                    [
                        InWith(
                            "same-table",
                            Expect("plan-fk-replacement-name-taken-in-diagram"),
                            Expect("plan-fk-replacement-name-held-by-primary-key")
                        ),
                        InWith(
                            "other-table",
                            Expect("plan-fk-replacement-old-name-used-by-other-table"),
                            Expect("plan-diagram-constraint-name-renamed-foreign-key-and-new-table")
                        ),
                        InWith(
                            "dialect-scope",
                            Expect("plan-fk-replacement-old-name-used-by-other-table")
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "組の表は差分と同じ正規化した名前の全体で比べ、列の組は長さつきの鍵で比べる（区切り文字を含む名前は fk-pair-set の行が受ける）。名前の範囲を読むのは、作る側を外した規則"
                                )
                                .Within(SyncPlanWholeScope),
                            "other-schema",
                            "other-schema-named-constraint",
                            "delimited-name"
                        ),
                    ]
                )
            ),
            AnswerOnly(
                "e59-unique-replacement",
                "一意制約の名前をずらす変更（uq_a(v) を uq_a(w)・n(v) へ）を全部選び、元の列の集合を作る側だけが計画から外れると、選んだ作り直しか削除が流れて、図が求めている列の一意性が DB から消える。主キーと一意制約の列の入れ替わりも同じ（区切り E59）",
                SyncPlan,
                ["sqlserver", "postgresql", "mysql", "oracle", "sqlite"],
                [],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Reads(
                        "SyncDialectCapabilities.SupportsUniqueConstraintOnPrimaryKey",
                        "真の方言だけが、主キーと同じ列の一意制約を外す側と作る側に持てる。規則はどの方言でも、主キーが同じ集合を持てば一意性が残るとみなす",
                        ExpectRow("plan-unique-replacement-primary-key-covers")
                    ),
                    Reads(
                        "SyncDialectCapabilities.ConstraintNameScope",
                        "作る側が名前の重なりで外れる範囲。表の中だけの方言（MySQL）では同じ表の外部キーとの重なりと作り直しの取り下げだけが外し、範囲の無い方言（SQLite）では外れない",
                        ExpectRow("plan-unique-replacement-name-held-by-primary-key")
                    ),
                    Reads(
                        "SyncDialectCapabilities.ForeignKeySupportAfterKeyDrop",
                        "計画器が選択の前に作り直しを取り下げる方言（MySQL・Oracle）では、取り下げた作り直しも作るはずだった列の集合に数える",
                        ExpectRow("plan-unique-replacement-rebuild-kept-for-foreign-key")
                    ),
                    Reads(
                        "SyncDialectCapabilities.ComputedColumnInPrimaryKey",
                        "計算列を主キーへ入れられない方言（MySQL と、NULL 許容の計算列の SQL Server）では、一意制約から主キーへ替える変更の作る側が外れる",
                        ExpectRow("plan-unique-replacement-unique-to-computed-key")
                    ),
                    Decl(
                        "SyncDialectCapabilities.IdentifierLengthLimit",
                        "残す 1 本の順と名指しは上限で縮めた実効名（UniqueConstraintNaming.Resolve）を読み、同期が付ける名前と同じにする"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    [
                        InWith(
                            "selected",
                            Expect("plan-unique-replacement-name-held-by-primary-key"),
                            Expect("plan-unique-replacement-remove-only"),
                            Expect("plan-unique-replacement-both-applied"),
                            Expect("plan-unique-replacement-chained"),
                            Expect("plan-unique-replacement-rebuild-kept-for-foreign-key"),
                            Expect("plan-unique-replacement-rebuild-kept-beside-primary-key"),
                            Expect("plan-unique-replacement-key-to-unique"),
                            Expect("plan-unique-replacement-unique-to-key"),
                            Expect("plan-unique-replacement-key-kept-unique-kept"),
                            Expect("plan-unique-replacement-key-change-only"),
                            Fuzz("unique-replacement"),
                            Fuzz("unique-replacement-split"),
                            Fuzz("primary-key-replacement"),
                            Fuzz("primary-key-replacement-split"),
                            Fuzz("withdrawn-key-name-reused")
                        ),
                        // 再構築の方言は、外す側と作る側が同じ表の作り直しに入り、必ず一緒に外れる
                        InWith(
                            "table-rebuild",
                            Expect("plan-unique-replacement-order-only-changed"),
                            Expect("realdb-externally-blocked-unique-rebuilds-keep-both-keys")
                        ),
                        InWith(
                            "unique-alter-renamed",
                            Expect("plan-unique-replacement-unnamed-rebuild-withdrawn")
                        ),
                        // 残した一意制約を参照する外部キーは支えを失わない
                        InWith(
                            "implicit-fk",
                            Expect("plan-unique-replacement-referenced-key-kept")
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "規則は選んだ一意制約と主キーの項目、同期の後の一意制約・主キーの列の集合だけを読む。外部キーの項目と、前後で外して付け直す文は、列の集合を変えない"
                                )
                                .Within(SyncPlanWholeScope),
                            "fk-alter-columns",
                            "fk-alter-parent",
                            "fk-alter-action",
                            "implicit-pk",
                            "implicit-unique",
                            "collateral-fk"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "data",
                    "残すかは図の定義と計画に残った項目だけで決め、行の値を読まない",
                    SyncPlanWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "referential-action",
                    "外部キーの項目を読まないので、参照アクションで分岐しない",
                    SyncPlanWholeScope
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    [
                        InWith(
                            "primary-key",
                            Expect("plan-unique-replacement-primary-key-covers"),
                            Expect("plan-unique-replacement-primary-key-moved-away"),
                            Expect("plan-unique-replacement-key-to-unique-held-by-foreign-key"),
                            Expect("plan-unique-replacement-key-columns-in-other-order")
                        ),
                        InWith("unique", Expect("plan-unique-replacement-twins-both-moved")),
                        InWith(
                            "no-key",
                            Expect("plan-unique-replacement-twin-moved-and-new-column-referenced"),
                            Expect(
                                "plan-unique-replacement-twin-moved-and-new-column-referenced-held-by-foreign-key"
                            )
                        ),
                        InWith(
                            "composite",
                            Expect("plan-unique-replacement-columns-in-other-order")
                        ),
                        InWith(
                            "unnamed-unique-twin",
                            Expect("plan-unique-replacement-order-only-changed")
                        ),
                        InWith(
                            "computed-key",
                            Expect("plan-unique-replacement-unique-to-computed-key")
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "一意性は列の集合だけで比べ、キーの宣言の形を読まない（SQLite だけの形は、この規則が何も外さない）"
                                )
                                .Within(SyncPlanWholeScope),
                            "rowid-alias",
                            "desc-key",
                            "without-rowid"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-change",
                    [
                        InWith(
                            "type-kind",
                            Expect("plan-unique-replacement-rebuild-kept-beside-primary-key")
                        ),
                        InWith(
                            "nullability",
                            Expect("plan-unique-replacement-key-kept-columns-change-nullability")
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "規則は作る側が外れた後の列の集合だけを見て、外した規則と列の変更の種類を読まない。削除する列を持つ集合は、図が作り直せないので作るはずだった集合に入らない"
                                )
                                .Within(SyncPlanWholeScope),
                            "integer-width",
                            "not-null",
                            "string-length",
                            "fixed-variable-swap",
                            "precision-scale",
                            "drop-column",
                            "drop-column-read-by-generated",
                            "type-spelling-only"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "name-scope",
                    [
                        InWith(
                            "same-table",
                            Expect("plan-unique-replacement-name-held-by-unselected-foreign-key")
                        ),
                        InWith(
                            "other-table",
                            Expect("plan-unique-replacement-name-held-by-unselected-unique"),
                            Expect("plan-unique-replacement-name-taken-in-diagram"),
                            Expect("plan-unique-replacement-key-kept-default-name-used"),
                            Expect(
                                "plan-unique-replacement-key-kept-default-name-used-held-by-foreign-key"
                            )
                        ),
                        InWith(
                            "dialect-scope",
                            Expect("plan-unique-replacement-name-held-by-primary-key")
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "表は差分と同じ正規化した名前の全体で比べ、列の集合は長さつきの鍵（UniqueConstraintNaming.ColumnSetSignature）で比べる。名前の範囲を読むのは、作る側を外した規則"
                                )
                                .Within(SyncPlanWholeScope),
                            "other-schema",
                            "other-schema-named-constraint",
                            "delimited-name"
                        ),
                    ]
                )
            ),
            AnswerOnly(
                "g2-default-pk-name",
                "既定の主キー名（PK_{SafeName(表)}）が同じになる 2 つの主キー（表の追加どうしか、主キーの付与と表の追加）を同じ同期で作ると、主キーの名前がスキーマで重なれない方言で 2 つ目の付与が断られ、暗黙コミットの方言では前の文が適用されたまま残る（DDL の入口は断るが同期は断らなかった。区切り G2）",
                SyncPlan,
                ["sqlserver", "postgresql", "oracle"],
                [
                    new(
                        "mysql",
                        Accept(
                                "主キーの名前の範囲は表の中（ConstraintNamesCollide が主キーどうしで偽）で、別の表の主キーと名前が重ならない（期待の行の MySQL は外さずに両方の表をコミットする）"
                            )
                            .Within(SyncPlanWholeScope),
                        "SyncDialectCapabilities.ConstraintNameScope"
                    ),
                    new(
                        "sqlite",
                        Accept("制約名を保存しないので名前の重なりが無い（名前の範囲 None）")
                            .Within(SyncPlanWholeScope),
                        "SyncDialectCapabilities.ConstraintNameScope"
                    ),
                ],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Decl(
                        "SyncDialectCapabilities.ConstraintNameScope",
                        "None（SQLite）は規則の門で何も外さない。ほかの範囲は ConstraintNamesCollide（主キーは外部キーでない制約）で決め、Schema・KeysInSchemaForeignKeysInTable（SQL Server・Oracle・PostgreSQL）は別の表の主キーと重なり、ForeignKeysInSchemaAnyInTable（MySQL）は重ならない。DDL の入口は生成器の同名の宣言（DdlGeneratorBase.ConstraintNameScope）を読み、一致は IdentifierLengthLimitDeclarationTests が照合する。判定役の W5 は宣言を読まず、方言名から名前の範囲を組む独立の写し（SyncPlanStaticRules.NameScopeCollides）で判定する"
                    ),
                    Reads(
                        "SyncDialectCapabilities.UnqualifiedTableSchema",
                        "修飾の無い表名のスキーマ：dbo（SQL Server）・public（PostgreSQL）は修飾した既定のスキーマの表と既定の主キー名が重なり、別のスキーマの表とは重ならない。null（Oracle）は修飾の無い名前をどのスキーマとも同じとみなすので、別のスキーマの表とも重なる（重なりうる側）。DB の事実（修飾の無い名前が dbo の表になり、別のスキーマの表と名前の範囲を分ける）は m4-pb2 と同じ実 DB の行が照らし、主キーの重なりは網の行 plan-default-pk-name-collision-qualified-and-unqualified-in-default-schema・plan-default-pk-name-in-other-schema-collides-only-where-schema-is-unknown が照らす",
                        ExpectRow(
                            "realdb-name-collision-uq-add-named-like-unique-in-other-schema-sqlserver"
                        )
                    ),
                    Decl(
                        "SyncDialectCapabilities.IdentifierLengthLimit",
                        "既定の主キー名は上限で縮めた名前（ConstraintNames.PrimaryKey）で比べ、DDL と同期が作る名前と同じにする"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    [
                        InWith(
                            "selected",
                            Expect("plan-default-pk-name-collision-two-added-tables-keeps-first"),
                            Expect(
                                "plan-default-pk-name-collision-pk-change-and-added-table-keeps-table"
                            )
                        ),
                        InWith(
                            "implicit-pk",
                            Expect("plan-diagram-constraint-name-re-added-primary-keys")
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                    "暗黙の付け直しは同じ表へ同じ外部キー・一意制約を付け直し、既定の主キー名を作らない"
                                )
                                .Within(SyncPlanWholeScope),
                            "implicit-fk",
                            "implicit-unique",
                            "collateral-fk"
                        ),
                        Out(
                            "table-rebuild",
                            Accept(
                                    "再構築の方言（SQLite）は名前の範囲を持たない（宣言 ConstraintNameScope が None）"
                                )
                                .Within(SyncPlanWholeScope)
                        ),
                        .. OutEach(
                            Accept("外部キーの作り直しは主キーを作らない")
                                .Within(SyncPlanWholeScope),
                            "fk-alter-columns",
                            "fk-alter-action",
                            "fk-alter-parent"
                        ),
                        Out(
                            "unique-alter-renamed",
                            Accept(
                                    "一意制約の名前の重なりは、残る DB の制約との組を m4-pb2 が、計画が作る制約どうしの組を e16-diagram-names が答える"
                                )
                                .Within(SyncPlanWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "data",
                    "既定の主キー名の重なりは表名と主キーを作る項目だけを読み、行の値を読まない",
                    SyncPlanWholeScope
                ),
                AxisAnswer.Irrelevant(
                    "referential-action",
                    "既定の主キー名の重なりは参照アクションを読まない",
                    SyncPlanWholeScope
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    [
                        .. In("primary-key"),
                        // 主キーの無い表の追加は主キーの名前を作らないので数えない（CreatesPrimaryKey の HasNewPrimaryKeyColumns の腕）。
                        // DB の主キーの無い表に主キーを付ける側は pk-change の行が受ける。主キーの解除と、解除する主キーと同じ名前の表の追加は
                        // 項目 a1-held-names の規則（ExcludeItemsWithHeldConstraintNames）が先に外す
                        InWith(
                            "no-key",
                            Expect(
                                "plan-default-pk-name-collision-ignores-items-creating-no-primary-key"
                            ),
                            Expect(
                                "plan-default-pk-name-collision-pk-change-and-added-table-keeps-table"
                            )
                        ),
                    ],
                    [
                        Out(
                            "unique",
                            Accept(
                                    "一意制約の既定名（UQ_…）の重なりは合成名の番号で避ける（UniqueConstraintNaming）。名前つきの一意制約との重なりは e16-diagram-names が答える"
                                )
                                .Within(SyncPlanWholeScope)
                        ),
                        Out(
                            "composite",
                            Accept("既定の主キー名は表名だけから作り、構成列の数を読まない")
                                .Within(SyncPlanWholeScope)
                        ),
                        .. OutEach(
                            Accept("SQLite の主キーの宣言の形で、SQLite は範囲の外")
                                .Within(SyncPlanWholeScope),
                            "rowid-alias",
                            "desc-key",
                            "without-rowid"
                        ),
                        Out(
                            "unnamed-unique-twin",
                            Accept(
                                    "一意制約の形で、一意制約の名前の重なりは e16-diagram-names が答える"
                                )
                                .Within(SyncPlanWholeScope)
                        ),
                        Out(
                            "computed-key",
                            Accept("既定の主キー名は表名だけで決まり、キーの列が計算列かに依らない")
                                .Within(SyncPlanWholeScope)
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "column-change",
                    "既定の主キー名の重なりは列の変更を読まない（主キーの変更は step-origin の selected が受ける）",
                    SyncPlanWholeScope
                ),
                AxisAnswer.Cross(
                    "name-scope",
                    [
                        InWith(
                            "other-table",
                            Expect("plan-default-pk-name-collision-two-added-tables-keeps-first")
                        ),
                        InWith(
                            "other-schema",
                            Expect(
                                "plan-default-pk-name-in-other-schema-collides-only-where-schema-is-unknown"
                            )
                        ),
                        InWith(
                            "dialect-scope",
                            Expect("plan-default-pk-name-collision-two-added-tables-keeps-first")
                        ),
                        // 修飾した既定のスキーマの表と、ドットを下線にした修飾の無い表（SQL Server の dbo.Orders と dbo_Orders）
                        InWith(
                            "delimited-name",
                            Expect(
                                "plan-default-pk-name-collision-qualified-and-unqualified-in-default-schema"
                            )
                        ),
                    ],
                    [
                        Out(
                            "same-table",
                            Accept(
                                    "表の主キーは 1 つだけで、差分は同じ表の主キーを作る項目を 2 つ作らない（表の追加と主キーの変更は同じ表に重ならない）ので、重なる相手はいつも別の表"
                                )
                                .Within(SyncPlanWholeScope)
                        ),
                        Out(
                            "other-schema-named-constraint",
                            Accept(
                                    "既定の主キー名は利用者が名前を付けない主キーの名前で、名前つきの制約の重なりは m4-pb2 の範囲"
                                )
                                .Within(SyncPlanWholeScope)
                        ),
                    ]
                )
            ),
            AnswerOnly(
                "m4-pb1",
                "計算列を新しい主キーへ入れる主キーの変更で、暗黙の NOT NULL 化（InjectPrimaryKeyNotNullChanges）が計算列を見ずに ALTER COLUMN を出し、DB が断る方言で警告なしに失敗する（主キーの付与そのものも SQL Server の NULL 許容の計算列・MySQL の仮想列を断る。review-measure4 v1）",
                SyncPlan,
                ["sqlserver", "mysql"],
                [
                    new(
                        "postgresql",
                        Accept(
                            "PostgreSQL 13〜17 の生成列は STORED だけで、主キーへ入れる変更を受け、主キーの付与が NULL 許容の生成列を NOT NULL にする（実測は 16。宣言 ComputedColumnInPrimaryKey は Accepted で、計算列が NULL の行で断られる付与は巻き戻る＝期待の行 realdb-pk-change-onto-computed-column-with-null-row-rolls-back-where-transactional）。PostgreSQL 18 の仮想の生成列（18 の既定）は、NOT NULL でも主キー・一意制約・索引に入らない（2026-12-01 の実測：PostgreSQL 18.7 で primary keys on virtual generated columns are not supported・unique constraints … are not supported。STORED は受ける）が、トランザクションの中で巻き戻り、元の主キーが残る。図は仮想と永続を見分けない（Column.IsComputed だけ）ので、Refused に倒すと 13〜17 と 18 の STORED の受ける変更まで外す。取込の attgenerated を図に保存しない事実として持って外す案は、きっかけを待つ（指揮の状態の後の区切りの候補）。テストのコンテナは 16 なので実 DB の行では照らせない"
                        ),
                        "SyncDialectCapabilities.ComputedColumnInPrimaryKey"
                    ),
                    new(
                        "oracle",
                        Accept(
                            "DB は計算列を主キーへ入れる変更を受け、主キーの付与が NULL 許容の計算列を NOT NULL にする（実測：Oracle 23 の VIRTUAL）。宣言は Accepted で、規則は外さず、NOT NULL 化も足さない（期待の行 plan-pk-change-onto-computed-column-* は受けてコミットすることを照らす）。計算列が NULL の行では付与が断られるので、その付与は既存の行で断られうる文に数えて名指しする（PlanFacts.PrimaryKeyHoldsInLiveRows・期待の行 realdb-pk-change-onto-computed-column-with-null-row-names-primary-key）"
                        ),
                        "SyncDialectCapabilities.ComputedColumnInPrimaryKey"
                    ),
                    new(
                        "sqlite",
                        Accept(
                            "再構築は生成列を普通の列として作り直し（式を落とす警告）、主キーへ入れる変更を DB が断らない"
                        ),
                        "docs/database.md「Modeling fidelity」"
                    ),
                ],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Reads(
                        "SyncDialectCapabilities.ComputedColumnInPrimaryKey",
                        "RefusedWhenNullable（SQL Server）は NULL 許容の計算列を入れる主キーの変更だけを外し（NOT NULL の計算列は受ける）、Refused（MySQL）はどの計算列も外し、Accepted（PostgreSQL・Oracle・SQLite）は外さない。図は仮想と永続を見分けないので、MySQL は DB が受ける STORED の生成列を含む変更も外す（受け入れた割り切り。根拠は docs/database.md「Primary key sync」）。判定役（静的な規則 R14 と期待の行の実 DB の段）は宣言を読まない。RefusedWhenNullable は式の性質を見ない：2026-12-01 の実測（SQL Server 2022）で、NOT NULL の計算列のうち非永続の決定的で正確な式と永続の float は主キーへ入り、非永続の float は Msg 2799、非決定的な式は Msg 2729 で断られてトランザクションの中で巻き戻る。図は式も永続かも持たないので宣言では判定できず、受け入れた割り切りにする（期待の行 realdb-pk-change-onto-non-deterministic-computed-column-rolls-back-sqlserver。取込の is_persisted・IsDeterministic・IsPrecise を図に保存しない事実として持って外す案は、きっかけを待つ）",
                        ExpectRow("plan-pk-change-onto-computed-column-nullable-virtual")
                    ),
                    Decl(
                        "SyncDialectCapabilities.SupportsComputedColumnTypeChange",
                        "計算列の型の変更の宣言で、主キーへ入れる判定は読まない（主キーに入る計算列には NOT NULL 化の列の変更をどの方言でも足さない）"
                    ),
                    Decl(
                        "SyncDialectCapabilities.TransactionalDdl",
                        "偽の MySQL では主キーを外した後に付与が断られると主キーが消えたまま残り、真の SQL Server は巻き戻る"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    In("selected", "implicit-pk"),
                    [
                        Out(
                            "unique-alter-renamed",
                            Accept(
                                "計算列を主キーへ入れる除外は主キーの変更だけを読み、一意制約の作り直しを通らない"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "計算列を主キーへ入れる付与は外部キー・一意制約の外し直しを通らずに断られる（判定は主キーの付与と暗黙の NOT NULL 化の腕）"
                            ),
                            "implicit-fk",
                            "implicit-unique",
                            "collateral-fk"
                        ),
                        Out(
                            "table-rebuild",
                            Accept(
                                "再構築の方言（SQLite）は範囲の外（生成列を普通の列として作り直す）"
                            )
                        ),
                        .. OutEach(
                            Accept("外部キーの作り直しは主キーの列が計算列かを読まない"),
                            "fk-alter-columns",
                            "fk-alter-action",
                            "fk-alter-parent"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "data",
                    "範囲の方言で計算列を主キーへ入れる変更はデータに依らず断られる（NULL 許容の計算列・仮想列）。範囲の外の受ける方言の、計算列が NULL の行で断られる付与は、既存の行で断られうる文の名指しが受け持つ（期待の行 realdb-pk-change-onto-computed-column-with-null-row-names-primary-key・トランザクションの方言の巻き戻りは realdb-pk-change-onto-computed-column-with-null-row-rolls-back-where-transactional）"
                ),
                AxisAnswer.Irrelevant(
                    "referential-action",
                    "主キーの列が計算列かの判定は参照アクションを読まない"
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    [
                        .. In("primary-key", "composite", "computed-key"),
                        // 主キーの無い表へ NULL 許容の計算列を含む主キーを付ける網の行（5 方言）
                        InWith(
                            "no-key",
                            Expect(
                                "plan-pk-change-onto-computed-column-on-table-without-primary-key"
                            )
                        ),
                    ],
                    [
                        Out(
                            "unique",
                            Accept(
                                "計算列への一意制約の追加は、主キーの規則（ExcludePrimaryKeyChangesOntoComputedColumns）が読まない。張れるかは式の性質で決まり（2026-12-01 の実測：SQL Server は非決定的な式で Msg 2729・永続化していない不正確な型で Msg 2799、PostgreSQL 18 は仮想の生成列で unique constraints on virtual generated columns are not supported）、図は式も仮想か永続かも持たないので宣言では判定できない。どちらもトランザクションの方言で、断られても巻き戻り制約は消えない（受け入れた割り切り。主キーの変更の同じ形は期待の行 realdb-pk-change-onto-non-deterministic-computed-column-rolls-back-sqlserver が照らす）。MySQL の InnoDB は仮想列にも二次索引を張れる"
                            )
                        ),
                        .. OutEach(
                            Accept("SQLite の主キーの宣言の形で、SQLite は範囲の外"),
                            "rowid-alias",
                            "desc-key",
                            "without-rowid"
                        ),
                        Out(
                            "unnamed-unique-twin",
                            Accept("一意制約の双子は主キーの列が計算列かの判定を通らない")
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-change",
                    In("not-null"),
                    [
                        .. OutEach(
                            Accept(
                                "主キーへ入れる計算列の判定は暗黙の NOT NULL 化だけを読み、ほかの列の変更の種類を読まない"
                            ),
                            "type-kind",
                            "integer-width",
                            "string-length",
                            "fixed-variable-swap",
                            "precision-scale",
                            "nullability",
                            "drop-column",
                            "drop-column-read-by-generated",
                            "type-spelling-only"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant("name-scope", "主キーの列が計算列かの判定は名前を読まない")
            ),
            AnswerOnly(
                "m4-pe3",
                "計算列（生成列）が読む列の削除を断られうる文に数えず（Refusals.RowDependentChange に列の削除の腕が無い）、暗黙コミットの方言で削除の前で外した外部キーが名指しされずに消えたまま残る（review-measure4 v2）",
                SyncPlan,
                ["mysql", "oracle"],
                [
                    .. new[] { "sqlserver", "postgresql" }.Select(target => new RangeExclusion(
                        target,
                        Accept(
                            "DDL がトランザクションの中で流れ、断られた削除は巻き戻るので外した外部キーが消えたまま残らない"
                        ),
                        "SyncDialectCapabilities.TransactionalDdl"
                    )),
                    new(
                        "sqlite",
                        Accept(
                            "再構築は生成列を普通の列として作り直し（式を落とす警告）、読む列の削除を DB が断らない"
                        ),
                        "docs/database.md「Modeling fidelity」"
                    ),
                ],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Reads(
                        "SyncDialectCapabilities.TransactionalDdl",
                        "偽の方言（MySQL・Oracle）だけで断られた削除の前に外した外部キーが消えたまま残る（D9 が宣言を読む）",
                        ExpectRow(
                            "plan-row-dependent-change-drop-computed-source-names-collateral-fk"
                        )
                    ),
                    Decl(
                        "SyncDialectCapabilities.AlterColumnBlockedByComputedColumn",
                        "計算列が読む列の変更の宣言は MySQL で偽だが、削除は 4 方言とも断る（実測）。削除の腕はこの宣言を読まず、5 方言とも断る（実測）ので宣言を持たずに方言に依らず数える（Refusals.FindRefusable の DropColumnStep の腕＝計算列のある表の、計算列でない列の削除。図は式を持たないので表の単位）"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    In("selected", "collateral-fk"),
                    [
                        Out(
                            "unique-alter-renamed",
                            Accept(
                                "計算列が読む列の削除を断られうる文に数える腕は列の削除だけを読み、一意制約の作り直しを通らない"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "名指しは文の並びを歩き、断られうる文の前で外して後ろで付け直す制約を由来に依らず数える（RefusableChangeNaming.Constraints）ので、由来の水準は collateral-fk が受ける"
                            ),
                            "implicit-fk",
                            "implicit-pk",
                            "implicit-unique",
                            "fk-alter-columns",
                            "fk-alter-action",
                            "fk-alter-parent"
                        ),
                        Out(
                            "table-rebuild",
                            Accept(
                                "再構築の方言（SQLite）は範囲の外（生成列を普通の列として作り直す）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "data",
                    "計算列が読む列の削除はデータに依らず断られる（式の依存）"
                ),
                AxisAnswer.Irrelevant(
                    "referential-action",
                    "名指しは外して付け直す外部キーの参照アクションを読まない"
                ),
                AxisAnswer.Irrelevant(
                    "key-kind",
                    "名指しは外して付け直す制約の種類を問わず数え、参照先のキーの種類を読まない"
                ),
                AxisAnswer.Cross(
                    "column-change",
                    In("drop-column-read-by-generated"),
                    [
                        Out(
                            "drop-column",
                            Accept(
                                "計算列の無い表の列の削除は既存の行で断られない（計算列のある表の、式が読まない列の削除は対照の行 realdb-computed-source-drop-of-unread-column-commits）"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "断られうる文の腕は文の種類で分かれ、列の型・NULL 許容の変更は既存の腕（AlterColumnChange・項目 fix-g1a）が受ける"
                            ),
                            "type-kind",
                            "integer-width",
                            "string-length",
                            "fixed-variable-swap",
                            "precision-scale",
                            "nullability",
                            "not-null",
                            "type-spelling-only"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "name-scope",
                    "名指しは制約の身元で行い、名前の重なりの範囲を判定しない"
                )
            ),
            AnswerOnly(
                "m4-pc1",
                "SQLite の DB のビュー・トリガー・索引を壊す変更の規則（ChangesBreakingLiveDependents）が、作り直す表の集合に、同じ周の後ろの規則が作り直す項目を外す守る表（取込が捨てた物のある表・DB の外の物で作り直せない表）と、作り直す理由が同じ周の後ろの前提の欠けの規則（ItemsRequiringUnselected）が外す項目（選んでいない新しい表への外部キー・選んでいない列への主キーの変更）だけの表を数え、作り直さない表の列の追加を作り直しの形で試して偽の警告つきで外した（review-measure4 v4。後者は直し残しで、規則の表で前提の欠けの規則をビューの規則より前に置いて直した）",
                SyncPlan,
                ["sqlite"],
                [
                    .. new[] { "sqlserver", "postgresql", "mysql", "oracle" }.Select(
                        target => new RangeExclusion(
                            target,
                            Accept(
                                "計画の段のビュー・トリガー・索引の判定器（ILiveDependentCheck）と守る表の一覧は、テーブル再構築の方言（SQLite）の取込だけが持つ"
                            ),
                            "src/QuickER.Provider.Sqlite/CLAUDE.md「計画の段のビュー・トリガー・索引の判定」"
                        )
                    ),
                ],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Decl(
                        "SyncDialectCapabilities.SupportsAlterColumn",
                        "偽の SQLite だけが表を作り直し（TableRebuildDialects.Requires）、守る表の一覧を持つ。真の方言は作り直さず判定器も持たない。判定役（実 SQLite の期待の行）は宣言を読まない。周をまたいで、ほかの規則が作り直しの理由になる項目を外す形（守る表の主キーの変更を同じ周の後ろの規則が外し、それを前提にする別の表の外部キーを次の周の前提の欠けが外す）は、ビューの規則が作り直す表を先回りの並び（ほかの規則を何も外れなくなるまで当てた並び＝PlanSelection.RebuiltTablesAfterMonotoneRules）で決めて直した（期待の行 realdb-protected-pk-change-prerequisite-fk-add-column-is-not-judged-as-rebuilt・realdb-externally-blocked-pk-change-prerequisite-fk-add-column-is-not-judged-as-rebuilt）。残る限界（受け入れ）：ビューの規則が外す列の追加の列への外部キーが、その表を作り直す唯一の理由のときは列の追加が戻らない。列を足して外部キーも張ると作り直しでトリガーが壊れるので両方は流せず、列の追加をトリガーで、外部キーを前提の欠けで名指しする今の説明が成り立つ（期待の行 realdb-fk-on-column-withdrawn-by-trigger-check-is-named-as-missing-column）"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    [
                        InWith(
                            "table-rebuild",
                            Expect(
                                "realdb-protected-pk-change-prerequisite-fk-add-column-is-not-judged-as-rebuilt"
                            ),
                            Expect(
                                "realdb-externally-blocked-pk-change-prerequisite-fk-add-column-is-not-judged-as-rebuilt"
                            ),
                            Expect(
                                "realdb-fk-on-column-withdrawn-by-trigger-check-is-named-as-missing-column"
                            )
                        ),
                    ],
                    [
                        Out(
                            "unique-alter-renamed",
                            Accept(
                                "SQLite は一意制約の作り直しを再構築へ畳み、名前の変わる作り直しの文を持たない（table-rebuild が受ける）"
                            )
                        ),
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
                AxisAnswer.Irrelevant(
                    "data",
                    "作り直す表から守る表を引く判定は表の名前だけを読み、行の値を読まない（判定器はスキーマだけの写しで試す）"
                ),
                AxisAnswer.Irrelevant(
                    "referential-action",
                    "作り直す表から守る表を引く判定は参照アクションを読まない"
                ),
                AxisAnswer.Irrelevant(
                    "key-kind",
                    "作り直す表から守る表を引く判定は表の名前だけで決まり、キーの種類を読まない（行のトリガーは一意制約の UPSERT を的にするが、判定器に渡す作り直す表の集合はキーに依らない）"
                ),
                AxisAnswer.Irrelevant(
                    "column-change",
                    "守る表を作り直す項目は、作り直す理由の種類を問わず同じ周の後ろの規則（ExcludeRebuildsOfProtectedTables）が外す（残すのは作り直さない列の追加だけ）ので、作り直す表から守る表を引く判定は作り直す理由の列の変更の種類を読まない（行は型の変更で作り直す）"
                ),
                AxisAnswer.Irrelevant(
                    "name-scope",
                    "作り直す表から守る表を引く判定は制約の名前を読まない"
                )
            ),
            AnswerOnly(
                "m4-pe5",
                "一意制約の削除が外部キーを壊しうる警告（UniqueConstraintDropsBreakingForeignKeys）を、Detail（子の表と外部キーの名前を区切り文字だけでつないだ文字列）の値で重ね、子 a.b ＋ 外部キー c と子 a ＋ 外部キー b.c の警告を 1 件に畳んだ（review-measure4 v5）",
                SyncPlan,
                Dialects,
                [],
                AxisAnswer.Range(
                    "dialect-declaration",
                    Decl(
                        "SyncDialectCapabilities.ForeignKeyRequiresLeadingIndex",
                        "真の MySQL は参照する列を先頭に並べる一意制約も外部キーを支えうるとみなし（CanSupportForeignKey）、偽の方言は同じ列集合だけを数える。重ね方（外部キー 1 本につき 1 件・Detail の値では重ねない）はどちらも同じ。判定役（期待の行の網）は宣言を読まない"
                    )
                ),
                AxisAnswer.Cross(
                    "step-origin",
                    In("selected"),
                    [
                        Out(
                            "unique-alter-renamed",
                            Accept(
                                "警告の Detail の形は外部キーの身元だけで決まり、どの削除の文が支えを外したか（名前の変わる作り直しか）を読まない"
                            )
                        ),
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
                                "警告の規則は文の由来を読まず、再構築の方言でも同じ選んだ項目から積む（selected の水準が同じ腕）"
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
                    "警告の重ね方は外部キーの身元だけを読み、行の値を読まない"
                ),
                AxisAnswer.Irrelevant(
                    "referential-action",
                    "警告の重ね方は外部キーの身元だけを読み、参照アクションを読まない"
                ),
                AxisAnswer.Cross(
                    "key-kind",
                    [
                        .. In("unique"),
                        InWith(
                            "composite",
                            Expect(
                                "plan-warning-unique-drop-may-break-fk-delimited-names-with-same-detail-named-per-fk"
                            )
                        ),
                    ],
                    [
                        Out(
                            "computed-key",
                            Accept(
                                "警告の重ね方は外部キーの身元で決め、参照先のキーの列が計算列かを読まない"
                            )
                        ),
                        Out(
                            "unnamed-unique-twin",
                            Accept(
                                "警告の重ね方は外部キーを数え、外す一意制約の身元を読まない（同じ外部キーを支えうる削除が 2 つでも 1 件）"
                            )
                        ),
                        Out(
                            "primary-key",
                            Accept(
                                "主キーの削除が壊しうる外部キーは主キーの変更の外し直しの別の文で、一意制約の削除の警告を通らない"
                            )
                        ),
                        Out("no-key", Accept("キーの無い形は一意制約の削除を持たない")),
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
                    "列の変更を持たない形で、警告の重ね方は列を読まない"
                ),
                AxisAnswer.Cross(
                    "name-scope",
                    [
                        .. In("other-table", "dialect-scope"),
                        InWith(
                            "delimited-name",
                            Expect(
                                "plan-warning-unique-drop-may-break-fk-delimited-names-with-same-detail-named-per-fk"
                            )
                        ),
                        InWith(
                            "other-schema",
                            Expect(
                                "plan-warning-unique-drop-may-break-fk-delimited-names-with-same-detail-named-per-fk"
                            )
                        ),
                        InWith(
                            "other-schema-named-constraint",
                            Expect(
                                "plan-warning-unique-drop-may-break-fk-delimited-names-with-same-detail-named-per-fk"
                            )
                        ),
                    ],
                    [Out("same-table", Accept("同じ表に同じ名前の外部キーを 2 本持てない"))]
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
                        QuickErArmComputedInteger,
                        Out(
                            "no-sql-column-type",
                            Accept("列どうしの文字列一致は値を束縛せず、列の型の宣言を読まない")
                        ),
                        Out(
                            "preserving-conversion",
                            Accept(
                                "文字列の列に値を保つ明示の変換（int → long・bigint → decimal の形）は無く、列どうしの文字列一致の片方を包めない"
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
                                ValueObjectPredicateSlice,
                                "値オブジェクトの文字列の列どうしの文字列一致の否定は、値オブジェクトの文字列のメソッドの腕（_05_QueryPipeline.scriban の IsValueObjectStringMethod）で別の腕になり、値の束縛の生成の表の列の型に文字列の列が無いので、述語の表に値オブジェクトの列を入れて照らす"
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
                        .. OutEach(
                            Accept(
                                "否定の IN の判定は Contains の名前だけで（_05_QueryPipeline.scriban の TryGetIn の call.Method.Name）、Equals のメソッドの形・Equals(object) を取らない"
                            ),
                            "equals-method",
                            "equals-object"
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
                            Accept(
                                "QuickER 版の ExecuteDeleteAsync は ToListAsync と同じ BuildWhereClause で WHERE を組み（_05_QueryPipeline.scriban の BuildWhereClause）、取り違えた IN の判定は経路に依らない（EF Core 版・インメモリは翻訳器を通らない）"
                            )
                        ),
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                        IncludeKeepsWhere,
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
                    In(
                        "int",
                        "floating",
                        "date",
                        "datetime2",
                        "datetime",
                        "smalldatetime",
                        "bigint",
                        "decimal",
                        "bit",
                        "money"
                    ),
                    [
                        .. OutEach(
                            Accept(
                                "畳みは IsOtherTypeForEqualsObject が引数の実行時の型と列の CLR 型を比べるだけで、列の型ごとの腕を持たない（_05_QueryPipeline.scriban の IsOtherTypeForEqualsObject）ので、生成の表の図に無い time・文字列・バイナリの列も、生成の表の列の型と同じ腕を通る"
                            ),
                            "time",
                            "string",
                            "binary"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "value-pool",
                    "常に偽へ畳むかは引数の実行時の型だけで決まり、値の端を読まない"
                ),
                AxisAnswer.Cross("value-count", In("single", "list", "array"), []),
                AxisAnswer.Cross(
                    "value-shape",
                    In("constant", "captured", "method-call", "implicit-char", "boxed"),
                    [
                        QuickErArmJsonCollection,
                        UserContainsReceiverRefusedBefore(
                            "Equals(object) の引数の実行時の型を列の型と比べて常に偽へ畳む腕"
                        ),
                        Out(
                            "comparer-set",
                            Accept(
                                "比較器を持つ集合の Contains は TryGetIn の IN の腕で、Equals(object) の畳み（TryGetEquals の後の IsOtherTypeForEqualsObject）を通らない（比較器を見ない形は項目 4xt3）"
                            )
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
                    [
                        .. In(
                            "plain",
                            "preserving-conversion",
                            "date-part",
                            "narrowing-cast",
                            "sign-cast"
                        ),
                        InWith(
                            "column-to-column",
                            Predicate("int-key-equals-object-own-column-widened")
                        ),
                    ],
                    [
                        QuickErArmComputedInteger,
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "[SqlColumnType] の無い封印されていない型の列は翻訳器の変換の表の行 equals-object-unsealed-receiver-compares だけが持ち、照らす先に使える表の外"
                            )
                        ),
                        EfCoreValueObjectPending(
                            "値オブジェクトの列の Equals(object) の畳みは、QuickER 版・インメモリでは生成の表の水準 value-object と比べ方 equals-object が照らす"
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
                    In("equals-object", "equals-method", "equal", "not-equal"),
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
                    In("query", "execute-delete"),
                    [
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                        IncludeKeepsWhere,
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
                    In("captured", "constant", "method-call", "immutable-array"),
                    [
                        QuickErArmJsonCollection,
                        UserContainsReceiverRefusedBefore(
                            "NULL 許容の bool の列の .Value を述語・並び替えのキーとして読む腕"
                        ),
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
                        .. OutEach(
                            Accept(
                                "比較器を持つ集合・要素の型が object の並びの Contains は TryGetIn の IN の腕で（_05_QueryPipeline.scriban の TryGetIn）、NULL 許容の bool の列の .Value の素の述語の腕（BoolColumn）に入らない（比較器を見ない形は項目 4xt3・実行時の型を見ない形は項目 4xt5）"
                            ),
                            "comparer-set",
                            "boxed"
                        ),
                    ],
                    with: [BitColumn]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain"),
                    [
                        QuickErArmComputedInteger,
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
                        EfCoreValueObjectPending(
                            "値オブジェクトの bool の列の .Value の述語は、QuickER 版・インメモリでは生成の表の水準 value-object と列の型 bit が照らす"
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
                    In("equal", "not-equal", "in", "not-in", "equals-method", "equals-object"),
                    [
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
                        IncludeKeepsWhere,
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
                    In("int", "bigint", "decimal"),
                    [
                        Out(
                            "floating",
                            LevelReason.Pending(
                                EfCoreTriggerSlice,
                                "浮動小数点の列と char の値は網羅の配列が QuickER 版の流す行に持たず、必ず含む行で足すと、範囲の EF Core 版の SQL Server（nvarchar を int へ変換できない）・PostgreSQL（22P02）・MySQL（0 行）・Oracle（ORA-01722）が char を整数へ広げずに文字列で送って割れる（指摘 efcore-char-value-sent-as-text の規則 CharValueSentAsText は int の列だけを受ける。2026-11-29 の実測）。既知の失敗の規則を浮動小数点の列へ広げてから行を足す"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "char の暗黙の変換は数の列（整数・decimal・money・浮動小数点）の上にしか無く、ほかの列の型に当たらない"
                            ),
                            [.. ColumnTypeLevels.Except(["int", "bigint", "decimal", "money"])]
                        ),
                        MoneyLater("char の暗黙の変換"),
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
                        QuickErArmJsonCollection,
                        UserContainsReceiverRefusedBefore(
                            "整数の列と比べる char の値を整数へ広げて束縛する腕"
                        ),
                        Out(
                            "method-call",
                            Accept(
                                "値の側の暗黙の変換は EvaluateValue が値を保たない変換を残したまま中身ごと評価してから束縛し（_05_QueryPipeline.scriban の EvaluateValue）、中身が捕捉した変数かメソッド呼び出しかで腕が変わらない（captured が受ける）"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "char の暗黙の変換は単一の値の比べ方だけにあり（コンパイラが比べる式に変換を足す）、集合・object の並びの Contains の要素には変換が付かない（isValid の implicit-char は単一の値だけ）"
                            ),
                            "comparer-set",
                            "boxed"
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
                        QuickErArmComputedInteger,
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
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
                            Accept(
                                "値オブジェクトの列は同じ値オブジェクトの値とだけ比べられ、char の値と比べる式を C# で書けない（char から値オブジェクトへの暗黙の変換は無い）"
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
                    In("equal", "ordering", "not-equal"),
                    [
                        Out(
                            "equals-method",
                            Accept(
                                "型つきの Equals(int) へ渡す char はコンパイラが int へ変換した引数で、TryGetEquals の Evaluate(eqArg) が変換ごと評価して int で束縛する（_05_QueryPipeline.scriban の TryGetEquals）ので、AddWithValue(char) へ落ちない"
                            )
                        ),
                        Out(
                            "equals-object",
                            Accept(
                                "char の値の Equals(object) は実行時の型（char）が列の型と違うので IsOtherTypeForEqualsObject が常に偽へ畳み（_05_QueryPipeline.scriban の IsOtherTypeForEqualsObject・項目 xt2）、値を束縛しない"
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
                        IncludeKeepsWhere,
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
                    [
                        .. In("single", "list"),
                        InWith(
                            "array",
                            Predicate("binary-in-array-zero-excess-values"),
                            Predicate("binary-in-array-span-zero-excess-values")
                        ),
                    ],
                    []
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    In("captured"),
                    [
                        QuickErArmJsonCollection,
                        UserContainsReceiverRefusedBefore(
                            "varbinary(n) の列と比べる値を保存の形へ切って束縛する腕"
                        ),
                        Out(
                            "constant",
                            Accept("バイナリの値は C# の定数にならない（配列は定数にできない）")
                        ),
                        .. OutEach(
                            Accept(
                                "保存の形へ切る規則は束縛するパラメータごとに AddQueryParameter が AsStoredInBinaryColumn を当て（_06_RemoteSaveInfraAndDI.scriban の AddQueryParameter）、_05 の AddParameters は値を Unwrap してから渡す（IN の要素も 1 つずつ同じ口）ので、メソッド呼び出し・ImmutableArray の値も captured と同じ口を通る"
                            ),
                            "method-call",
                            "immutable-array"
                        ),
                        EfCoreComparerSetPending("保存の形へ切る規則"),
                        EfCoreBoxedPending("保存の形へ切る規則"),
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
                        QuickErArmComputedInteger,
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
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
                            Accept(
                                "値オブジェクトのバイナリの値は _05 の AddParameters が SqlParameterValue.Unwrap で外してから AddQueryParameter へ渡し、AddQueryParameter が AsStoredInBinaryColumn を当てる（_06_RemoteSaveInfraAndDI.scriban の AddQueryParameter）ので、素のバイナリの値と同じ口を通る"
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
                    [
                        .. In("equal", "not-equal", "in"),
                        InRows("equals-object", "binary-equals-method-zero-excess-value"),
                    ],
                    [
                        Out(
                            "equals-method",
                            AcceptAll(
                                "byte[] は型つきの Equals を持たず、x.Bin.Equals(v) は Object.Equals(Object)＝水準 equals-object の形"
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
                            Accept(
                                "QuickER 版の ExecuteDeleteAsync は ToListAsync と同じ BuildWhereClause で WHERE を組み（_05_QueryPipeline.scriban）、比べる値は同じ AddParameters → AddQueryParameter の口で保存の形へ切る（_06_RemoteSaveInfraAndDI.scriban の AddQueryParameter）"
                            )
                        ),
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                        IncludeKeepsWhere,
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
                        MoneyLater("ImmutableArray の値の Contains"),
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
                    In("immutable-array", "user-contains-receiver"),
                    [
                        JsonCollectionOutsideQuickEr(
                            "SQLite の EF Core 版の 1 本の JSON のパラメータ（json_each）の整数と decimal の書き換えは、同じ書き換えの行に依るかの判定を照らす項目 ha4 が照らす"
                        ),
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
                        EfCoreComparerSetPending("整数と decimal の等値の書き換え"),
                        EfCoreBoxedPending("整数と decimal の等値の書き換え"),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain", "preserving-conversion", "sign-cast"),
                    [
                        Out(
                            "computed-integer",
                            AcceptAll(
                                "値型のコレクションの通し方は列の側の式の形を読まず、条件式で作った整数の式と decimal の値の書き換え（WidenedInteger）は項目 ha4 が照らす（述語の表の行は値の形 immutable-array と組めない）。項目の分岐は SQLite の EF Core 版の書き換えだけにあり、QuickER 版・インメモリとほかの方言の EF Core 版はこの分岐を通らない"
                            )
                        ),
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
                        EfCoreValueObjectPending(
                            "書き換えは SQLite の EF Core 版の腕で、値オブジェクトの数の列の ImmutableArray の Contains は EF Core 版の値オブジェクトの列で照らす"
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
                        Out("equals-object", Accept("書き換えは Contains だけに掛かる")),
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
                        IncludeKeepsWhere,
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
                        MoneyNotIntegral,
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
                    In("captured", "constant", "method-call", "immutable-array"),
                    [
                        QuickErArmJsonCollection,
                        UserContainsReceiverRefusedBefore(
                            "整数の列と比べる decimal の値を範囲で振り分けて束縛する腕（SQLite の IntegralDecimalComparison）"
                        ),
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
                        EfCoreComparerSetPending("整数の列と比べる decimal の要素の束縛"),
                        EfCoreBoxedPending("整数の列と比べる decimal の要素の束縛"),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("plain", "preserving-conversion", "sign-cast"),
                    [
                        QuickErArmComputedInteger,
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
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
                            Accept(
                                "値オブジェクトの列は同じ値オブジェクトの値とだけ比べられ、整数の値オブジェクトの列と decimal の値を比べる式を C# で書けない（decimal から値オブジェクトへの暗黙の変換は無い）"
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
                    In("equal", "not-equal", "ordering", "in", "not-in", "equals-method"),
                    [
                        Out(
                            "equals-object",
                            Accept(
                                "整数の列の Equals(object) と decimal の値は実行時の型が違うので IsOtherTypeForEqualsObject が常に偽へ畳み（_05_QueryPipeline.scriban の IsOtherTypeForEqualsObject）、decimal の値を束縛しない"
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
                        IncludeKeepsWhere,
                    ]
                ),
                BothConditionSources(
                    "整数の列と decimal の値の束縛（総当たりの bigint と decimal のパラメータの単位）"
                ),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "4xt1",
                "SQL Server の QuickER 版で、Include のある取得（FOR JSON）を浮動小数点の列で並べると、ORDER BY の素の列名が選択リストの別名 CONVERT(varchar(30), …, 3) AS [Ratio] に結び付き、文字列の順で返る（Take・Skip と組むと違う行。4XT1・区切り 15 から。区切り fix-binding-m4 のフェーズ 2 で、ORDER BY の素の列名を根の表の別名で修飾して直した）。同じキーを 2 回並べる問い合わせ（OrderBy(x => x.ProbeId).OrderBy(x => x.ProbeId)）を SQL Server が Msg 169 で断るのは既存の振る舞いで、この区切りでは直さなかった（受け入れの行 ordering-probe-id-include-bulk-inserted-memo は bool の列で並べて避けた）。SqlQuery の OrderBy は 4 つの実装先とも並びを足す（ThenBy と同じ）ので、割れは SQL Server の QuickER 版の断りだけで、区切り「QuickER 版の翻訳の取り残し」で直した（項目 tl1）",
                ValueBinding,
                ["AdoSqlServer"],
                [
                    new(
                        "AdoSqlite",
                        Accept(
                            "SQLite の Include は FOR JSON を使わず IncludeLoader で子を読み、選択リストに CONVERT の別名を作らない"
                        ),
                        "src/QuickER.Runtime.Sqlite/CLAUDE.md「Include のローダ（IncludeLoader）」"
                    ),
                    .. ExcludeTargets(
                        Accept(
                            "EF Core 版の Include は EF Core が選択リストと並び替えを組み、QuickER 版の BuildProjection の CONVERT の別名を書かない"
                        ),
                        null,
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle"
                    ),
                    new(
                        "InMemory",
                        Accept("インメモリは C# の OrderBy で並べ、選択リストを持たない")
                    ),
                    RemoteExcluded,
                ],
                AxisAnswer.Cross(
                    "column-type",
                    [.. In("floating"), InWith("money", Predicate("ordering-price-include"))],
                    [
                        .. OutEach(
                            Accept(
                                "選択リストで CONVERT するのは浮動小数点の列だけ（_05_QueryPipeline.scriban の BuildProjection の IsBinaryFloatingPoint）で、ほかの列の型は列名のまま別名を付け、並びが文字列の順にならない（money の列は対照の行 ordering-price-include が照らす）"
                            ),
                            [.. ColumnTypeLevels.Except(["money"])]
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "value-pool",
                    "並び替えは比べる値を束縛せず、値のプールの値を持たない（並びは行の値と選択リストの別名で決まる）"
                ),
                AxisAnswer.Irrelevant("value-count", "並び替えは比べる値を持たない"),
                AxisAnswer.Irrelevant("value-shape", "並び替えは比べる値を持たない"),
                AxisAnswer.Cross(
                    "column-shape",
                    [
                        .. In("plain", "value-object"),
                        InWith("sign-cast", Predicate("ordering-sign-cast-value-include")),
                    ],
                    [
                        QuickErArmComputedInteger,
                        Out(
                            "preserving-conversion",
                            Accept(
                                "値を保つ変換は ToColumn の TryColumnNameCore が外して素の列名にし、素の列（plain）と同じく根の表の別名で修飾する（_05_QueryPipeline.scriban の別名つきの ToColumn）"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "並び替えのキーは ToColumn が比べる側と同じく読み、日付部品・値を変えうる変換・列どうしの式は名指しで断る（_05_QueryPipeline.scriban の ToColumn）"
                            ),
                            "date-part",
                            "narrowing-cast",
                            "column-to-column"
                        ),
                        Out(
                            "navigation",
                            Accept(
                                "ナビゲーションは列でないので ToColumn が並び替えのキーとして断る"
                            )
                        ),
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "[SqlColumnType] の無い手書きの double のプロパティも IsBinaryFloatingPoint が型で CONVERT するが、述語の表と生成の表の図に無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "comparison",
                    "並び替えのキーと選択リストの別名の結び付きで、比べ方を持たない"
                ),
                AxisAnswer.Cross(
                    "query-path",
                    [
                        InWith("query-include"),
                        InWith("query", Predicate("ordering-ratio-plain-take")),
                    ],
                    [
                        Out(
                            "execute-delete",
                            Accept("ExecuteDelete は選択リストと並び替えを持たない")
                        ),
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "condition-source",
                    "並び替えのキーと選択リストの別名の結び付きで、条件の書き手に依らない"
                ),
                ScopedIrrelevant(
                    "writer",
                    "QuickER 版の ORDER BY の素の列名の修飾（根の表の別名）は翻訳した列の SQL の文字列だけで決まり、比べる演算子・比べ方を持たないので書き手の演算子を読まない。インメモリは C# の OrderBy で並べ、EF Core 版は EF Core が並び替えと選択リストを組む"
                ),
                ScopedIrrelevant(
                    "negation",
                    "並び替えのキーと選択リストの別名の結び付きは条件でなく、否定・null の変数との短絡を持たない（3 つの実装先とも）"
                ),
                ScopedIrrelevant(
                    "driver",
                    "QuickER 版の ORDER BY の修飾は SQL の文字列だけで決まり、値を束縛せずドライバの性質を読まない（別名に結び付くのはサーバーの名前の解決）。インメモリは DB に接続せず、EF Core 版は EF Core が SQL を組む"
                ),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "4xt7",
                "式の翻訳器が否定の列（!x.Col）を列の型を見ずに [col] = 0 にする（利用者が operator ! を手書きした値オブジェクトの列で C# と割れる。4XT7・前から。区切り fix-binding-m4 のフェーズ 3 で、利用者の operator !〔UnaryExpression.Method がある否定〕を operator を宣言した型を名指しした NotSupportedException で断るようにして直した）",
                ValueBinding,
                ["AdoSqlServer", "AdoSqlite"],
                [
                    .. ExcludeTargets(
                        Accept("EF Core 版は否定を EF Core が翻訳し、QuickER 版の翻訳器を通らない"),
                        null,
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle"
                    ),
                    new(
                        "InMemory",
                        Accept("インメモリは C# の operator ! をそのまま実行し、翻訳器を通らない")
                    ),
                    RemoteExcluded,
                ],
                AxisAnswer.Cross(
                    "column-type",
                    In("bit"),
                    [
                        Out("floating", Accept("C# は bool でない素の列に ! を書けない")),
                        .. OutEach(
                            Accept(
                                "C# は bool でない素の列に ! を書けない（operator ! を手書きした値オブジェクトの列は列の側の形 value-object の答え）"
                            ),
                            [.. ColumnTypeLevels.Except(["bit"])]
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant("value-pool", "! の列は比べる値を束縛しない（[col] = 0）"),
                AxisAnswer.Irrelevant("value-count", "! の列は比べる値を持たない単項の述語"),
                AxisAnswer.Irrelevant("value-shape", "! の列は比べる値を持たない単項の述語"),
                AxisAnswer.Cross(
                    "column-shape",
                    [
                        InWith("plain", Predicate("nullable-bool-cast-not")),
                        InWith("value-object", Predicate("vo-is-active-user-not-operator")),
                        InRows(
                            "preserving-conversion",
                            "vo-name-user-bool",
                            "vo-name-user-bool-double-not",
                            "vo-name-user-bool-not"
                        ),
                    ],
                    [
                        QuickErArmComputedInteger,
                        .. ScopedOutEach(
                            "bool の列は日付部品と数の変換（値を変える変換・符号だけの変換）を持たない（Nullable<bool> から bool への変換は素の列の行 nullable-bool-cast-not、利用者の bool への変換は preserving-conversion の答え）。インメモリは C# の ! を評価し、EF Core 版は否定を EF Core が翻訳する",
                            "date-part",
                            "narrowing-cast",
                            "sign-cast"
                        ),
                        Out("column-to-column", Accept("! は単項で、列どうしの比べを持たない")),
                        Out(
                            "navigation",
                            Accept(
                                "ナビゲーションは列でないので IsColumn が偽で、[col] = 0 の腕に入らない"
                            )
                        ),
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "手書きの [Column] の bool でない型の列に operator ! を書く形は、述語の表と生成の表の図に無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "comparison",
                    "! の列は比べ方を持たない単項の述語（_05_QueryPipeline.scriban の Visit の Not の腕）"
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query", "execute-delete"),
                    [
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                        IncludeKeepsWhere,
                    ]
                ),
                HandWrittenOnly("発行器は bool の列をパラメータとの等値で書き、! を書かない"),
                AxisAnswer.Cross(
                    "writer",
                    [
                        InRows("user-partial"),
                        InRows("conversion-operator", "vo-name-user-bool-not"),
                    ],
                    [
                        ScopedOut(
                            "generated",
                            "生成の値オブジェクトは operator ! と bool への変換を持たず、否定の列の腕に入るのは bool の列と利用者の operator !・bool への変換だけ"
                        ),
                        ScopedOut(
                            "base-operator",
                            "QuickER 版の SQL Server・SQLite の翻訳器の Not の腕は、operator ! を持つ否定（unary.Method が null でない）を、宣言した型（値オブジェクトの部分クラスか基底の型か）を読まずに名指しして断るので、基底の型に置いた operator ! も同じ断りになる。断りは行 vo-is-active-user-not-operator が固定する。インメモリは C# の式を評価し、EF Core 版は QuickER 版の翻訳器を通らない"
                        ),
                        .. ScopedOutEach(
                            "否定の列は Equals・比較子・StringComparison を持たない単項の述語で、否定の腕（[col] = 0 か名指しの断り）はそれらを読まない",
                            "equals-override",
                            "comparer",
                            "string-comparison-argument"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "negation",
                    [
                        InRows("affirmative", "vo-name-user-bool"),
                        InRows("negated", "vo-name-user-bool-double-not", "vo-name-user-bool-not"),
                        InRows("negated-nullable", "nullable-bool-cast-not"),
                    ],
                    [.. ShortCircuitFoldOut("否定の列", ShortCircuitNoOperand)]
                ),
                ScopedIrrelevant(
                    "driver",
                    "QuickER 版の否定の列は値を束縛せず（[col] = 0 か名指しの断り）、ドライバの性質を読まない。インメモリは C# の ! を評価し、EF Core 版は否定を EF Core が翻訳する"
                ),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "4xb3",
                "SQL Server の QuickER 版で、[ で始まる列名（[memo）の表を BulkInsertAsync で入れると、SqlBulkCopy が宛先の列名の角括弧を外して列を見つけられずに失敗する（4XB3・前から。区切り fix-binding-m4 のフェーズ 2 で、[ で始まる列名だけをもう一度角括弧で包んで直した）",
                ValueBinding,
                ["AdoSqlServer"],
                [
                    new(
                        "AdoSqlite",
                        Accept(
                            "SQLite の BulkInsert は INSERT の文を流し（src/QuickER.Runtime.Sqlite/CLAUDE.md「INSERT コマンドの使い回し」）、SqlBulkCopy の宛先の列名の扱いに当たらない"
                        )
                    ),
                    .. ExcludeTargets(
                        Accept(
                            "EF Core 版の BulkInsert は EF Core の保存で、SqlBulkCopy を使わない"
                        ),
                        null,
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle"
                    ),
                    new(
                        "InMemory",
                        Accept("インメモリの BulkInsert はストアへ写すだけで、列名を読まない")
                    ),
                    RemoteExcluded,
                ],
                AxisAnswer.Irrelevant(
                    "column-type",
                    "SqlBulkCopy の宛先の列名の綴りだけで決まり、列の型を読まない"
                ),
                AxisAnswer.Irrelevant(
                    "value-pool",
                    "BulkInsert は比べる値を束縛しない（書く値の経路）"
                ),
                AxisAnswer.Irrelevant("value-count", "BulkInsert は比べる値を持たない"),
                AxisAnswer.Irrelevant("value-shape", "BulkInsert は比べる値を持たない"),
                AxisAnswer.Irrelevant(
                    "column-shape",
                    "BulkInsert は列の側の式を持たず、宛先の列名の綴りだけで決まる"
                ),
                AxisAnswer.Irrelevant("comparison", "BulkInsert は比べ方を持たない"),
                AxisAnswer.Irrelevant(
                    "query-path",
                    "BulkInsert は書く経路で、クエリの経路の束縛に当たらない（受け入れの述語の表の行 ordering-probe-id-include-bulk-inserted-memo は Include で読み戻すだけ）"
                ),
                AxisAnswer.Irrelevant("condition-source", "BulkInsert は条件を持たない"),
                ScopedIrrelevant(
                    "writer",
                    "BulkInsert は書く経路で、比べる演算子・比べ方を持たない（QuickER 版の SQL Server は SqlBulkCopy、SQLite は INSERT の文、インメモリはストアへ写し、EF Core 版は EF Core の保存）"
                ),
                ScopedIrrelevant(
                    "negation",
                    "BulkInsert は条件を持たず、否定・null の変数との短絡を持たない（どの実装先も）"
                ),
                AxisAnswer.Cross(
                    "driver",
                    [InRows("sqlclient", "ordering-probe-id-include-bulk-inserted-memo")],
                    [
                        ScopedOut(
                            "microsoft-data-sqlite",
                            "SQLite の BulkInsert は INSERT の文を流し、SqlBulkCopy の宛先の列名の扱い（角括弧を外す SqlClient の性質）に当たらない"
                        ),
                        .. EfCoreDriversOut(
                            "EF Core 版の BulkInsert は EF Core の保存で、SqlBulkCopy の宛先の列名を使わない（照らす範囲は AdoSqlServer）"
                        ),
                    ]
                ),
                AxisAnswer.Range("backend")
            ),
            BindingAnswerOnly(
                "tl1",
                "SQL Server の QuickER 版で、同じキーを 2 回並べる問い合わせ（OrderBy(x => x.ProbeId).OrderBy(x => x.ProbeId)）を SQL Server が ORDER BY の重複（Msg 169）で断る（SQLite・インメモリ・EF Core 版は通る）。SqlQuery の OrderBy は 4 つの実装先とも前の並びの後ろへ足す（ThenBy と同じ）ので、2 本目の同じキーは並びを変えない。区切り「QuickER 版の翻訳の取り残し」のフェーズ 1 で、BuildOrderings が翻訳した列の SQL が前の要素と同じなら 2 本目を出さないようにして直した",
                AxisAnswer.Irrelevant(
                    "column-type",
                    "重複の判定は翻訳した列の SQL の文字列だけで決まり（_05_QueryPipeline.scriban の BuildOrderings）、列の型を読まない"
                ),
                AxisAnswer.Irrelevant(
                    "value-pool",
                    "並び替えは比べる値を束縛せず、値のプールの値を持たない"
                ),
                AxisAnswer.Irrelevant("value-count", "並び替えは比べる値を持たない"),
                AxisAnswer.Irrelevant("value-shape", "並び替えは比べる値を持たない"),
                AxisAnswer.Cross(
                    "column-shape",
                    [
                        InWith("plain", Predicate("ordering-duplicate-key-same-direction")),
                        InWith(
                            "preserving-conversion",
                            Predicate("ordering-duplicate-key-preserving-conversion")
                        ),
                        InWith("sign-cast", Predicate("ordering-duplicate-key-sign-cast")),
                    ],
                    [
                        Out(
                            "computed-integer",
                            AcceptAll(
                                "条件式で作った整数のキーは値を変える変換を外に持たないので、EF Core 版の並びの組み立て（ApplyOrderings）は外の object への箱詰めをはがすだけで式を変えず、項目の腕（値を変える変換の扱い）に当たらない。QuickER 版の翻訳器（リモートの QuickER 版のサーバーを含む）は列を読む条件式のキーを断り、インメモリは C# のまま並べる"
                            )
                        ),
                        Out(
                            "value-object",
                            Accept(
                                "値オブジェクトの .Value も ToColumn の TryColumnNameCore が素の列名に読み、重複の判定は翻訳した SQL の文字列だけで決まる（素の列と同じ腕）"
                            )
                        ),
                        .. OutEach(
                            Accept(
                                "並び替えのキーは ToColumn が比べる側と同じく読み、日付部品・値を変えうる変換・列どうしの式は名指しで断る（_05_QueryPipeline.scriban の ToColumn）ので、重複の判定に届かない"
                            ),
                            "date-part",
                            "narrowing-cast",
                            "column-to-column"
                        ),
                        Out(
                            "navigation",
                            Accept(
                                "ナビゲーションは列でないので ToColumn が並び替えのキーとして断る"
                            )
                        ),
                        Out(
                            "no-sql-column-type",
                            Accept(
                                "重複の判定は翻訳した列の SQL の文字列だけで決まり、[SqlColumnType] を読まない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant("comparison", "並び替えのキーの重複で、比べ方を持たない"),
                AxisAnswer.Cross(
                    "query-path",
                    [
                        InWith("query", Predicate("ordering-duplicate-key-non-adjacent-take")),
                        InWith("query-include", Predicate("ordering-duplicate-key-include")),
                    ],
                    [
                        Out("execute-delete", Accept("ExecuteDelete は並び替えを持たない")),
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "condition-source",
                    "並び替えのキーの重複で、条件の書き手に依らない"
                ),
                ScopedIrrelevant(
                    "writer",
                    "QuickER 版の重複の判定は翻訳した列の SQL の文字列だけで決まり（_05_QueryPipeline.scriban の BuildOrderings）、比べる演算子・比べ方を持たないので書き手の演算子を読まない（値オブジェクトの .Value も素の列名に読む）。インメモリは C# の OrderBy で並べ、EF Core 版は EF Core が並び替えを組み、どちらも比べる演算子を持たない"
                ),
                ScopedIrrelevant(
                    "negation",
                    "並び替えのキーは条件でなく、否定・null の変数との短絡を持たない（3 つの実装先とも）"
                ),
                ScopedIrrelevant(
                    "driver",
                    "QuickER 版の重複の判定は翻訳した列の SQL の文字列だけで決まり、値を束縛せずドライバの性質を読まない（Msg 169 はサーバーの断り）。インメモリは DB に接続せず、EF Core 版は EF Core が並び替えを組む"
                ),
                AxisAnswer.Range("backend")
            ),
            BindingAnswerOnly(
                "tl2",
                "QuickER 版の翻訳器が、Contains の受け手の比較器を、公開の Comparer・KeyComparer と辞書のキーの非公開のフィールドだけで読み、読めない受け手を既定の等値とみなして IN にする（_05_QueryPipeline.scriban の CollectionComparer）。中身の比較器へ委ねる包み（ReadOnlySet<T>・ReadOnlyDictionary のキー）・SortedList のキーと、答える Contains が利用者の型（IList の実装・自前の Contains・new で隠した Contains・中が利用者の型の包み・キーで答える KeyedCollection<int, int>）の受け手で、エラーなしに C# と違う行を返す（docs の既知の割り切り）。区切り fix-binding-m4 のフェーズ 3 で見つけた。区切り「QuickER 版の翻訳の取り残し」のフェーズ 3 で、答えるメソッドを決めて宣言した型の許可リストで判定し（ContainsComparer＝既定の等値・比較器を読む・包みを辿る・それ以外は名指しで断る）、ユーザーの判断（案 (a)）で許可リストの外を断るようにして直した（利用者を壊す変更）",
                ScopedIrrelevant(
                    "column-type",
                    "QuickER 版の判定は受け手のコレクションの実行時の型と答えるメソッドだけで決まり（_05_QueryPipeline.scriban の ContainsComparer）、要素の列の型を読まない（利用者の型・LINQ の演算子の結果の受け手も同じ）。インメモリは同じ述語を C# で評価し、EF Core 版は受け手の比較器と自前の Contains を見ずに値の IN にするので、どちらも受け手の判定に列の型を使わない"
                ),
                ScopedIrrelevant(
                    "value-pool",
                    "QuickER 版の判定は受け手のコレクションの型で決まり、要素の値の端を読まない。インメモリは C# の評価で、EF Core 版は受け手の型を見ずに値の IN にするので、どちらも受け手の判定に値の端を使わない"
                ),
                AxisAnswer.Cross(
                    "value-count",
                    [
                        InWith("list", Predicate("comparer-readonly-set-contains")),
                        InWith("array", Predicate("comparer-static-enumerable-contains")),
                    ],
                    [Out("single", Accept("単一の値は Contains の受け手を持たない"))]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    [
                        InWith("comparer-set", Predicate("comparer-sorted-list-keys-contains")),
                        InWith(
                            "immutable-array",
                            Predicate("contains-receiver-frozen-dictionary-keys")
                        ),
                        InRows(
                            "user-contains-receiver",
                            "user-extension-contains-static-negated",
                            "queryable-contains-over-list",
                            "contains-receiver-array-list-subclass",
                            "contains-receiver-sorted-set-subclass",
                            "contains-receiver-list-explicit-contains-instance",
                            "contains-receiver-downcast-from-object"
                        ),
                    ],
                    [
                        JsonCollectionOutsideQuickEr(
                            "EF Core 版の受け手の判定は、EF.Parameter で包んだ受け手でも評価した受け手の実行時の型と答えるメソッドで決まり、値の形 user-contains-receiver・comparer-set の行が照らす"
                        ),
                        .. OutEach(
                            Accept(
                                "値の式の形は受け手を作る式で、判定は評価した受け手の実行時の型と答えるメソッドで決まり、式の形に依らない（_05_QueryPipeline.scriban の BuildInClause の Evaluate の後）"
                            ),
                            "captured",
                            "constant",
                            "method-call",
                            "lambda",
                            "narrowing-cast",
                            "implicit-char"
                        ),
                        Out(
                            "boxed",
                            Accept(
                                "要素の型が object の List・配列は List・配列の腕で IN にし、要素の実行時の型の扱いは項目 4xt5"
                            )
                        ),
                    ]
                ),
                ScopedIrrelevant(
                    "column-shape",
                    "QuickER 版の判定は受け手のコレクションだけで決まり、要素の列の側の形（素の列・日付部品・変換・値オブジェクトの列）に依らない（要素の読み方は TryGetIn・項目 4xt3・xb1。値オブジェクトの列の List の Contains の行 vo-group-user-equals-list-contains も同じ受け手の判定を通る）。インメモリは C# の評価で、EF Core 版は受け手を見ずに値の IN にするので、どちらも受け手の判定に列の側の形を使わない"
                ),
                AxisAnswer.Cross(
                    "comparison",
                    [
                        // System.Linq の演算子の結果の受け手は、QuickER 版の受け手の判定が名指しで断る
                        InRows(
                            "in",
                            "contains-receiver-collection",
                            "contains-receiver-linq-select",
                            "contains-receiver-linq-skip",
                            "contains-receiver-grouping"
                        ),
                        InWith("not-in", Predicate("comparer-set-not-contains")),
                    ],
                    [
                        .. OutEach(
                            Accept("IN・NOT IN だけが受け手の Contains を持つ（isValid）"),
                            "equal",
                            "not-equal",
                            "ordering",
                            "string-match",
                            "equals-method",
                            "equals-object"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    [InWith("query", Predicate("contains-receiver-user-collection"))],
                    [
                        Out(
                            "execute-delete",
                            Accept(
                                "ExecuteDelete の条件も同じ BuildInClause を通り（BuildWhereClause の ToCondition）、受け手の判定は Query と同じ"
                            )
                        ),
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                        IncludeKeepsWhere,
                    ]
                ),
                HandWrittenOnly(
                    "発行器は IN のリストを ToList() で List へ持ち上げ（src/QuickER.CodeGen.CSharp/Queries/QueryConditionCSharpEmitter.cs の LiftList）、包み・利用者の型の受け手を書かない"
                ),
                AxisAnswer.Cross(
                    "writer",
                    [
                        InRows("generated", "vo-ansi-base-only-equals-list-contains"),
                        InRows("comparer", "comparer-readonly-set-contains"),
                        InRows(
                            "equals-override",
                            "vo-group-user-equals-hash-set-contains",
                            "vo-ansi-base-only-equals-hash-set-contains"
                        ),
                        InRows("conversion-operator"),
                    ],
                    [
                        ScopedOut(
                            "user-partial",
                            "利用者が partial に書いた == と Equals(string) は、Contains の既定の等値（EqualityComparer<T>.Default）が呼ばず、受け手の判定は受け手の型と答えるメソッドで決まる（Equals(T) を上書きした型は水準 equals-override）"
                        ),
                        ScopedOut(
                            "base-operator",
                            "基底の型の演算子は順序と等値の演算子で、Contains の受け手の判定は演算子を呼ばない"
                        ),
                        ScopedOut(
                            "string-comparison-argument",
                            "StringComparison を渡すのは Equals のメソッドの形（項目 4xt4・tl3）で、Contains の受け手の判定に当たらない"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "negation",
                    [
                        InRows("affirmative"),
                        InRows("negated", "user-extension-contains-static-negated"),
                    ],
                    [
                        ScopedOut(
                            "negated-nullable",
                            "受け手の Contains の否定は、QuickER 版の SQL Server・SQLite の翻訳器で、Not の腕が BuildInClause を negate つきで呼び、BuildInClause は否定と列の NULL 許容を読む前に、答える Contains を ContainsComparer で読んで、既定の等値で比べると分からない受け手（比較器を持つ集合・自前の Contains）を RefuseComparer が名指しして断るので、NULL 許容の列でも NOT NULL の列の否定と同じ断りになる。否定の断りは行 comparer-set-not-contains が固定する。インメモリは C# の式を評価し、EF Core 版は QuickER 版の翻訳器を通らない"
                        ),
                        .. ShortCircuitFoldOut("受け手の Contains", ShortCircuitNullReceiver),
                    ]
                ),
                ScopedIrrelevant(
                    "driver",
                    "QuickER 版の判定は受け手の型と答えるメソッドで決まり、ドライバの性質（パラメータの型の推定・接続のプロパティ）を読まない（IN の要素の束縛は列の型の腕）。インメモリは DB に接続せず、EF Core 版は受け手を見ずに値の IN にする"
                ),
                AxisAnswer.Range("backend")
            ),
            BindingAnswerOnly(
                "tl3",
                "QuickER 版の翻訳器が、Equals の引数を列だけで読み（_05_QueryPipeline.scriban の Visit の Equals の腕）、引数の日付部品（x.Day.Equals(x.LegacyAt.Value.Date)・x.At.Value.Year.Equals(x.LegacyAt.Value.Year)）を値として評価しようとして断る（否定の入口も同じ）。列どうしの Equals は素の a = b で、NULL 許容の値型の列どうしの両方 NULL の行（C# の Nullable<T>.Equals では真）を落とし、否定は片側だけ NULL の行を落とす（docs の既知の割り切り）。区切り fix-binding-m4 のフェーズ 3 で見つけた取り残し。区切り「QuickER 版の翻訳の取り残し」のフェーズ 2 で、引数が SQL の側に残る形（列か日付部品）の同じ型の Equals を == に組み直して VisitComparison へ通し（値の引数と同じ関数 EqualsAsComparison）、否定の入口も同じ関数を呼ぶようにして直した",
                AxisAnswer.Cross(
                    "column-type",
                    [
                        InWith(
                            "date",
                            Predicate("equals-method-date-part-argument-column-receiver")
                        ),
                        InWith("datetime", Predicate("equals-method-date-part-both-sides")),
                        InWith("datetime2", Predicate("equals-method-nullable-columns")),
                        InWith("int", Predicate("equals-method-date-part-argument-int-receiver")),
                        InWith("string", Predicate("equals-method-string-columns")),
                        InRows(
                            "binary",
                            "binary-columns-equals-method",
                            "binary-columns-equals-method-negated"
                        ),
                    ],
                    [
                        .. ScopedOutEach(
                            "QuickER 版は、引数が SQL の側に残る Equals の型が同じかを箱詰めと Nullable を外して見るだけで == の列どうしの経路（VisitComparison）へ渡し、列の型ごとの腕を持たない（列どうしの == の補いは列の型に依らない＝src/QuickER.Runtime/CLAUDE.md「式の翻訳と NULL 補償」。列の型で分かれる StringComparison の IgnoreCase の LOWER は文字列の列だけ）。インメモリは C# の Equals を評価し、EF Core 版は Equals を EF Core が翻訳して QuickER 版の翻訳器の腕を通らない",
                            "smalldatetime",
                            "time",
                            "bigint",
                            "decimal",
                            "money",
                            "bit",
                            "floating"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    [InRows("null-value", "equals-ignore-case-negated-null-variable")],
                    [
                        .. ScopedOutEach(
                            "引数が列か日付部品の Equals は比べる値を束縛しない。値の引数を持つのは StringComparison の IgnoreCase の Equals の否定（行 equals-ignore-case-negated-value）で、否定の腕（LOWER と NOT の包み）は値が null かだけで分かれ、null でない値の端を読まない（大文字小文字を畳む値の端は項目 4xt4 の StringComparison の行）",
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
                AxisAnswer.Irrelevant(
                    "value-count",
                    "Equals は単一の引数だけを受け、引数が列か日付部品の形は値の数を持たない"
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    [
                        InRows(
                            "captured",
                            "equals-ignore-case-negated-value",
                            "static-equals-ignore-case-negated-value"
                        ),
                    ],
                    [
                        QuickErArmJsonCollection,
                        .. ScopedOutEach(
                            "引数が列か日付部品の Equals は値の式を持たない。値の引数の IgnoreCase の Equals の否定は、値を Evaluate が評価してから比べ（_05_QueryPipeline.scriban の EvaluateValue）、否定の腕は評価した値が null かだけで分かれるので値の式の形を読まない（値の引数の形の全体は項目 4xt4）",
                            "constant",
                            "method-call",
                            "lambda",
                            "narrowing-cast",
                            "implicit-char"
                        ),
                        .. ScopedOutEach(
                            "コレクションの Contains は Equals のメソッドの形でない（受け手の判定は項目 tl2）",
                            "immutable-array",
                            "comparer-set",
                            "boxed",
                            "user-contains-receiver"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    [
                        InWith("date-part", Predicate("equals-method-date-part-both-sides")),
                        InWith("plain", Predicate("equals-method-nullable-columns")),
                        InWith(
                            "column-to-column",
                            Predicate("equals-method-nullable-columns-negated")
                        ),
                        InWith(
                            "value-object",
                            Predicate("vo-equals-method-other-value-object-column")
                        ),
                    ],
                    [
                        QuickErArmComputedInteger,
                        Out(
                            "preserving-conversion",
                            Accept(
                                "値を保つ変換は OperandSql（TryColumnName）が外して素の列名に読み、型が同じかは書いた式の型で見る（素の列と同じ腕。型の違う Equals(object) は行 equals-object-date-part-argument-other-type が照らす IsOtherTypeForEqualsObject の 1 = 0）"
                            )
                        ),
                        Out(
                            "narrowing-cast",
                            Accept(
                                "列の側の値を変える変換は、引数でも OperandSql の ColumnConversionsSql が名指しで断る（_05_QueryPipeline.scriban・項目 xt4）"
                            )
                        ),
                        Out(
                            "sign-cast",
                            Accept(
                                "符号だけの変換は OperandSql が CASE の式に読み、同じ型なら == の列どうしの経路へ渡す（素の列と同じ腕で、CASE の式は比べる側の SQL になるだけ）"
                            )
                        ),
                        Out(
                            "navigation",
                            Accept(
                                "ナビゲーションは列でないので IsColumn が断り、Equals の引数にも受け手にもならない"
                            )
                        ),
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "手書きの [Column] の列どうしの Equals は、述語の表と生成の表の図に無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    [
                        InWith(
                            "equals-method",
                            Predicate("equals-method-date-part-argument-negated")
                        ),
                        InWith(
                            "equals-object",
                            Predicate("equals-object-date-part-argument-other-type")
                        ),
                    ],
                    [
                        .. OutEach(
                            Accept(
                                "項目は Equals のメソッドの形の引数の読み方で、演算子・IN・文字列一致は Visit のほかの腕（== の列どうしは前から日付部品を読む）"
                            ),
                            "equal",
                            "not-equal",
                            "ordering",
                            "in",
                            "not-in",
                            "string-match"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    [
                        InWith(
                            "query",
                            Predicate("equals-method-date-part-argument-column-receiver")
                        ),
                    ],
                    [
                        Out(
                            "execute-delete",
                            Accept(
                                "ExecuteDelete の条件も同じ翻訳器（BuildWhereClause の ToCondition）で訳し、Equals の腕は Query と同じ"
                            )
                        ),
                        Out("execute-update", ExecuteUpdateOutOfRange),
                        Out("save-changes", SaveChangesBindsNoComparison),
                        IncludeKeepsWhere,
                    ]
                ),
                HandWrittenOnly(
                    "発行器は列とパラメータの比べを演算子で書き（src/QuickER.CodeGen.CSharp/Queries/QueryConditionCSharpEmitter.cs）、Equals のメソッドの形と列どうしの比べを書かない"
                ),
                AxisAnswer.Cross(
                    "writer",
                    [
                        InRows("generated", "vo-equals-method-other-value-object-column"),
                        // 引数が列の Equals も同じ比べ方の判定を通る（序数は訳し＝SQL Server は列の照合順序で比べる docs/code-generation-queries.md
                        // 「Letter case, whitespace, and date parts」の照合順序の既知の割り切り、カルチャは名指しで断る）
                        InRows(
                            "string-comparison-argument",
                            "static-equals-ignore-case-negated-null-variable",
                            "string-equals-ordinal-column",
                            "string-equals-ordinal-ignore-case-column",
                            "string-equals-current-culture-column",
                            "string-equals-invariant-culture-column",
                            "string-equals-current-culture-ignore-case-column",
                            "string-equals-invariant-culture-ignore-case-column"
                        ),
                        InRows("user-partial", "vo-xy-user-equals-string-negated"),
                        InRows("equals-override"),
                    ],
                    [
                        ScopedOut(
                            "base-operator",
                            "Equals のメソッドの形は順序の演算子を通らない（基底の順序の演算子は項目 4xt2）"
                        ),
                        ScopedOut(
                            "comparer",
                            "比較子は Contains の受け手が持つもので、Equals の引数の腕に当たらない（項目 4xt3・tl2）"
                        ),
                        ScopedOut(
                            "conversion-operator",
                            "利用者の変換の演算子を Equals の受け手に置くと、QuickER 版の SQL Server・SQLite の翻訳器は TryGetEquals が受け手を OperandSql で読み、ClassifyConversion の Opaque の変換を ColumnConversionsSql が名指しして断る。引数に置くと、EqualsComparison が引数を Evaluate に渡して書いたとおりに C# で評価し、捕捉した値と同じ Equals の腕で訳す。列の側の利用者の変換の断りは行 vo-xy-user-conversion-to-string・vo-xy-user-conversion-to-string-like、値の側の変換を書いたとおりに評価する形は値の束縛の生成の表の行 xt4-value-narrowing-cast-equal が固定する。インメモリは C# の式を評価し、EF Core 版は QuickER 版の翻訳器を通らない"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "negation",
                    [
                        InRows("affirmative"),
                        InRows("negated", "equals-method-date-part-argument-negated"),
                        InRows(
                            "negated-nullable",
                            "equals-method-nullable-columns-negated",
                            "equals-ignore-case-negated-group-column"
                        ),
                    ],
                    [.. ShortCircuitFoldOut("Equals のメソッドの形", ShortCircuitNullValue)]
                ),
                ScopedIrrelevant(
                    "driver",
                    "引数が SQL の側に残る Equals は列どうしの SQL の比べで値を束縛せず、値の引数の IgnoreCase の否定も LOWER と NOT の包みの SQL の文だけで、ドライバの性質（パラメータの型の推定・接続のプロパティ）を読まない。インメモリは DB に接続せず、EF Core 版は QuickER 版の翻訳器を通らない"
                ),
                AxisAnswer.Range("backend")
            ),
            ScopedBindingAnswerOnly(
                "m6-negated-ordering",
                "手書きの LINQ の NULL 許容の列の順序比較の否定（!(x.Amount > v)）を QuickER 版の翻訳器が NOT (…) で書き、NULL の行で C# の否定（持ち上げた比較は NULL の行で偽なので否定は真）と答えが割れる（指摘 6XTA1。簡易 DSL の発行器は f0688cdd で NOT を原子まで押し下げ済み）",
                AxisAnswer.Cross(
                    "column-type",
                    [
                        InRows(
                            "decimal",
                            "nullable-decimal-negated-greater-value",
                            "nullable-decimal-negated-less-or-equal-value"
                        ),
                        InRows(
                            "floating",
                            "nullable-double-negated-greater",
                            "nullable-double-negated-less-or-equal"
                        ),
                        InRows(
                            "int",
                            "nullable-int-negated-greater",
                            "nullable-int-negated-less-or-equal"
                        ),
                        InRows(
                            "datetime2",
                            "nullable-datetime-negated-less",
                            "nullable-datetime-negated-greater-or-equal"
                        ),
                    ],
                    [
                        .. ScopedOutEach(
                            "NULL 許容の列の順序比較の否定は、列の型に依らず QuickER 版の SQL Server・SQLite の翻訳器の NegatedOrdering（_05_QueryPipeline.scriban）が、OperatorComparison が書いた順序の SQL（列の型ごとの束縛と、SQL Server の time の列と範囲の外の TimeSpan の畳み・SQLite の整数の列と浮動小数点・decimal の比べ方を含む）を NOT で包んで SQL の側の辺の IS NULL を足し、null の値との比較を 1 = 1 にする。列の型が決めるのは中の順序の SQL だけで、その答えは値の束縛の生成の表の列の型の水準が肯定で照らし、否定の補いは札 m6-negated-ordering の行（列の型は decimal・float・int・datetime2）が固定する。インメモリは C# の式を評価し、EF Core 版は QuickER 版の翻訳器を通らない",
                            "date",
                            "datetime",
                            "smalldatetime",
                            "time",
                            "bigint",
                            "money"
                        ),
                        .. ScopedOutEach(
                            "C# の順序の演算子（< <= > >=）を持たない型（string は CompareTo、bool と byte[] は順序の演算子が無い）で、順序比較の否定に当たらない",
                            "bit",
                            "string",
                            "binary"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    [
                        InRows(
                            "null-value",
                            "nullable-decimal-negated-greater-null-variable",
                            "nullable-decimal-negated-greater-or-equal-null-variable",
                            "nullable-decimal-negated-less-null-variable",
                            "nullable-decimal-negated-less-or-equal-null-variable"
                        ),
                    ],
                    [
                        .. ScopedOutEach(
                            "否定の答えが割れるのは列の NULL の行と値の null で、比べる値の端（日時の Kind・刻み・範囲の端・小数・型変換・文字・bool）は QuickER 版の束縛する値を決めるだけで NOT (…) の書き方を変えない。インメモリは C# の式を評価し、EF Core 版は EF Core が否定の NULL の扱いを書く",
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
                    [
                        .. ScopedOutEach(
                            "値のリスト・配列は Contains の受け手で、否定は NOT IN の腕（src/QuickER.Runtime/CLAUDE.md「式の翻訳と NULL 補償」）になり、順序比較の否定に当たらない",
                            "list",
                            "array"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    [
                        InRows("constant", "nullable-decimal-negated-greater-value"),
                        InRows("captured", "nullable-datetime-negated-less"),
                    ],
                    [
                        QuickErArmJsonCollection,
                        .. ScopedOutEach(
                            "値の側の形は QuickER 版の EvaluateValue が束縛する値を決めるだけで、否定の書き方（NOT (…) と NULL の行）を変えない。インメモリは C# の式を評価し、EF Core 版は EF Core が値をパラメータへ評価する",
                            "method-call",
                            "lambda",
                            "narrowing-cast",
                            "implicit-char"
                        ),
                        .. ScopedOutEach(
                            "Contains の受け手の形（ImmutableArray・比較子を持つ集合・要素の型が object の並び・自前の Contains を持つ利用者の型）で、順序比較の否定に当たらない",
                            "immutable-array",
                            "comparer-set",
                            "boxed",
                            "user-contains-receiver"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    [
                        InRows("plain", "nullable-decimal-negated-greater-value"),
                        InRows(
                            "column-to-column",
                            "nullable-columns-negated-greater",
                            "nullable-columns-negated-less"
                        ),
                    ],
                    [
                        QuickErArmComputedInteger,
                        .. ScopedOutEach(
                            "列の側の形は QuickER 版の SQL Server・SQLite の翻訳器が否定を見る前に列の解決（OperandSql・ColumnConversionsSql。_05_QueryPipeline.scriban）で決め、値を保つ変換・符号だけの変換は CAST・折り返しの SQL、値を変えうる変換は変換を名指しした NotSupportedException、日付部品は列の部品の SQL にする。NegatedOrdering はその SQL の側の辺に IS NULL の項を足すだけで、列の側の形を読まない（日付部品の比較は int どうしで持ち上げないので、否定は NOT (…) のまま。NULL 許容の日時の列の .Value の日付部品は C# 自身が投げる）。インメモリは C# の式を評価し、EF Core 版は QuickER 版の翻訳器を通らない",
                            "preserving-conversion",
                            "date-part",
                            "narrowing-cast",
                            "sign-cast"
                        ),
                        ScopedOut(
                            "value-object",
                            "生成の値オブジェクトの順序の演算子は null を最小とみなす順で訳す腕（項目 4xt2・行 vo-ratio-negated-greater）で、素の NULL 許容の列の順序比較の否定と別の腕を通る"
                        ),
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "手書きの [Column] の NULL 許容の列の順序比較の否定は行に無い"
                            )
                        ),
                        ScopedOut(
                            "navigation",
                            "ナビゲーションは翻訳器が翻訳不能として断り、否定の腕に入らない"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("ordering"),
                    [
                        .. ScopedOutEach(
                            "等値の否定（!(x.A == v)・!(x.A != v)）は QuickER 版の SQL Server・SQLite の翻訳器が == と != を入れ替える腕（Negated）で、入れ替えた等値は NULL の補償（!= の IS NULL の項・null の値の IS [NOT] NULL）を通り、順序比較の否定の NegatedOrdering を通らない。その NULL の行は述語の表の行 value-negated-equals・value-negated-not-equals・null-variable-negated-equals・column-negated-equals・column-negated-not-equals が全実装先で固定する。インメモリは C# の式を評価し、EF Core 版は QuickER 版の翻訳器を通らない",
                            "equal",
                            "not-equal"
                        ),
                        .. ScopedOutEach(
                            "IN・NOT IN は Contains の否定の腕、文字列一致の否定は NULL 許容の列で「列が NULL でない」を AND する別の腕、Equals のメソッドの形は等値の腕（項目 4xt4）で、順序比較の否定に当たらない",
                            "in",
                            "not-in",
                            "string-match",
                            "equals-method",
                            "equals-object"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query"),
                    [
                        ScopedOut(
                            "execute-delete",
                            "QuickER 版の SQL Server・SQLite の ExecuteDeleteAsync は Query() の WHERE と同じ BuildWhereClause（_05_QueryPipeline.scriban）で条件を訳すので、順序比較の否定は同じ NegatedOrdering を通り、経路で SQL が変わらない。インメモリは同じ述語を C# で評価して消し、EF Core 版は QuickER 版の翻訳器を通らない"
                        ),
                        Out(
                            "execute-update",
                            LevelReason.Pending(
                                EfCorePendingReleaseSlice,
                                "ExecuteUpdate は EF Core 版だけの経路で、その WHERE の否定の NULL の扱いを流す行が無い"
                            )
                        ),
                        ScopedOut("query-include", IncludeKeepsWhereReason),
                        ScopedOut(
                            "save-changes",
                            "SaveChanges は比べる値を束縛せず、否定した条件を書かない"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "condition-source",
                    In("hand-written-linq"),
                    [
                        Out(
                            "dsl-emitter",
                            LevelReason.Pending(
                                DslUnitSlice,
                                "簡易 DSL の発行器は NOT を原子まで押し下げ、NULL 許容の列の順序比較の否定を「列が NULL か否定」で書く（f0688cdd）。その出力を流す簡易 DSL の総当たりの単位は札の対象の表でないので照らす先にできない"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "writer",
                    [],
                    [
                        ScopedOut(
                            "generated",
                            "生成の値オブジェクトの順序の演算子の否定は null を最小とみなす順で訳す腕（項目 4xt2・行 vo-ratio-negated-greater）で、素の列の組込みの順序比較の否定と別の腕を通る"
                        ),
                        .. ScopedOutEach(
                            "利用者の書いた演算子・Equals・変換の演算子・比較子・StringComparison は翻訳器が演算子の腕で断るか別の腕で訳し（項目 4xt2・4xt3・4xt4・4xt7）、素の列の組込みの順序比較の否定に当たらない",
                            "user-partial",
                            "base-operator",
                            "equals-override",
                            "conversion-operator",
                            "comparer",
                            "string-comparison-argument"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "negation",
                    [
                        InRows("affirmative", "nullable-decimal-negated-twice-greater-value"),
                        InRows("negated"),
                        InRows(
                            "negated-nullable",
                            "nullable-decimal-negated-greater-or-equal-value",
                            "nullable-decimal-negated-less-value",
                            "nullable-decimal-negated-less-or-equal-value",
                            "nullable-double-negated-less-or-equal",
                            "nullable-datetime-negated-greater-or-equal",
                            "nullable-columns-negated-less",
                            "nullable-int-negated-less-or-equal",
                            "nullable-decimal-negated-greater-value-on-left",
                            "nullable-decimal-columns-negated-greater"
                        ),
                    ],
                    [.. ShortCircuitFoldOut("NULL 許容の列の順序比較", ShortCircuitNullValue)]
                ),
                ConfigDefaultsPending(
                    "EF Core 版の否定の NULL の扱い（EF Core が SQL に書く）を構成の既定を変えて流す行が無い"
                ),
                ScopedIrrelevant(
                    "driver",
                    "否定の NULL の扱いは QuickER 版の翻訳器が SQL の形（NOT (…) と IS NULL）で書き、束縛するパラメータとドライバの性質を読まない。インメモリは C# の式を評価し、EF Core 版は EF Core が SQL の NULL の扱いを書く"
                ),
                AxisAnswer.Range("backend")
            ),
            ScopedBindingAnswerOnly(
                "m6-whitespace-collation",
                "string.IsNullOrWhiteSpace を QuickER 版の SQL Server の翻訳器が照合順序で空白と比べ（DATALENGTH と NOT LIKE）、Unicode の列（nvarchar・nchar）の照合順序で重みの無い文字だけの値・ASCII の外の空白類だけの値で char.IsWhiteSpace と違う行を返す（指摘 5S2T13）。EF Core 版は 5 方言とも DB の空文字列・空白の比較に書いて同じ値で違う行を返す。UTF-8 の照合順序の varchar の列（nvarchar への CAST が要る列）は作らない形の宣言 TranslatorParityBindingRows/utf8-collation-varchar-column（Pending）が受ける",
                AxisAnswer.Cross(
                    "column-type",
                    [
                        InRows(
                            "string",
                            "whitespace-collation-name",
                            "whitespace-collation-code",
                            "whitespace-collation-ansi"
                        ),
                    ],
                    [
                        .. ScopedOutEach(
                            "string.IsNullOrWhiteSpace は文字列の列だけを引数に取り、ほかの列の型に当たらない（C# でコンパイルできない）",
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
                            "binary",
                            "floating"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    In("non-ascii"),
                    [
                        .. ScopedOutEach(
                            "string.IsNullOrWhiteSpace は列だけを引数に取って値を束縛せず、日時・数・bool・null の値の端を持たない（答えを分けるのは列の文字と照合順序）",
                            "datetime-kind",
                            "time-of-day",
                            "off-step",
                            "range-edge",
                            "fraction",
                            "integral-decimal",
                            "changed-by-cast",
                            "bool",
                            "null-value",
                            "beyond-single-precision"
                        ),
                    ]
                ),
                ScopedIrrelevant(
                    "value-count",
                    "string.IsNullOrWhiteSpace は列だけを引数に取り、値を束縛しない（値の個数を持たない）"
                ),
                ScopedIrrelevant(
                    "value-shape",
                    "string.IsNullOrWhiteSpace は列だけを引数に取り、値を束縛しない（値の形を持たない）"
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    [
                        InRows(
                            "plain",
                            "whitespace-collation-name",
                            "whitespace-collation-code",
                            "whitespace-collation-ansi"
                        ),
                    ],
                    [
                        .. ScopedOutEach(
                            "数・日時の列の形で、文字列の列の string.IsNullOrWhiteSpace に当たらない",
                            "computed-integer",
                            "preserving-conversion",
                            "date-part",
                            "narrowing-cast",
                            "sign-cast"
                        ),
                        ScopedOut(
                            "value-object",
                            "QuickER 版の SQL Server・SQLite の翻訳器は string.IsNullOrWhiteSpace の引数の値オブジェクトの .Value を列の解決（TryGetNullOrEmpty の TryColumnName。_05_QueryPipeline.scriban）ではがし、素の列と同じ空白の判定の SQL（SQL Server は nvarchar へ読み直してバイナリの照合順序の NOT LIKE、SQLite は空白の集合を渡した trim）を書くので、値オブジェクトの列で SQL が変わらない。インメモリは C# の式を評価し、EF Core 版は QuickER 版の翻訳器を通らない"
                        ),
                        ScopedOut(
                            "column-to-column",
                            "string.IsNullOrWhiteSpace は列 1 つを取り、列どうしの比べを持たない"
                        ),
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "手書きの [Column] の文字列の列の string.IsNullOrWhiteSpace は行に無い"
                            )
                        ),
                        ScopedOut(
                            "navigation",
                            "ナビゲーションは翻訳器が翻訳不能として断り、空白の判定の腕に入らない"
                        ),
                    ]
                ),
                ScopedIrrelevant(
                    "comparison",
                    "string.IsNullOrWhiteSpace は比べ方の水準（等値・順序・IN・文字列一致・Equals）のどれでもない列 1 つの判定で、QuickER 版の翻訳器の空白の判定の腕（SQL Server は nvarchar へ読み直してバイナリの照合順序 Latin1_General_100_BIN2 の NOT LIKE、SQLite は空白の集合を渡した trim）だけを通る。インメモリは C# の式を評価し、EF Core 版は EF Core が書き換える"
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query"),
                    [
                        ScopedOut(
                            "execute-delete",
                            "QuickER 版の SQL Server・SQLite の ExecuteDeleteAsync は Query() の WHERE と同じ BuildWhereClause（_05_QueryPipeline.scriban）で条件を訳すので、string.IsNullOrWhiteSpace は同じ空白の判定の SQL になり、経路で SQL が変わらない。インメモリは同じ述語を C# で評価して消し、EF Core 版は QuickER 版の翻訳器を通らない"
                        ),
                        Out(
                            "execute-update",
                            LevelReason.Pending(
                                EfCorePendingReleaseSlice,
                                "ExecuteUpdate は EF Core 版だけの経路で、その WHERE の string.IsNullOrWhiteSpace を流す行が無い"
                            )
                        ),
                        ScopedOut("query-include", IncludeKeepsWhereReason),
                        ScopedOut(
                            "save-changes",
                            "SaveChanges は比べる値を束縛せず、空白の判定の条件を書かない"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "condition-source",
                    In("hand-written-linq"),
                    [
                        ScopedOut(
                            "dsl-emitter",
                            "簡易 DSL の発行器は string.IsNullOrWhiteSpace を書かない（src/QuickER.CodeGen.CSharp/Queries/QueryConditionCSharpEmitter.cs）"
                        ),
                    ]
                ),
                ScopedIrrelevant(
                    "writer",
                    "string.IsNullOrWhiteSpace は BCL の静的メソッドで、比べる演算子・Equals・比較子の書き手を持たない（QuickER 版の翻訳器はメソッドの名前で判定する）。インメモリは C# の式を評価し、EF Core 版は EF Core が書き換える"
                ),
                AxisAnswer.Cross(
                    "negation",
                    [
                        InRows(
                            "affirmative",
                            "whitespace-collation-name",
                            "whitespace-collation-code",
                            "whitespace-collation-ansi"
                        ),
                        InRows(
                            "negated-nullable",
                            "whitespace-collation-name-negated",
                            "whitespace-collation-code-negated",
                            "whitespace-collation-ansi-negated"
                        ),
                    ],
                    [
                        ScopedOut(
                            "negated",
                            "QuickER 版の SQL Server・SQLite の翻訳器は string.IsNullOrWhiteSpace の否定を空白の判定の SQL（(列 IS NULL OR …)）の NOT (…) の包みで書き、列の NULL 許容を読まない（NOT NULL の列では IS NULL の項が偽になるだけ）。否定の包みは NULL 許容の列の行 whitespace-collation-name-negated・whitespace-collation-code-negated・whitespace-collation-ansi-negated が固定する。インメモリは C# の式を評価し、EF Core 版は QuickER 版の翻訳器を通らない"
                        ),
                        .. ShortCircuitFoldOut("string.IsNullOrWhiteSpace", ShortCircuitNoOperand),
                    ]
                ),
                ConfigDefaultsPending(
                    "EF Core 版の string.IsNullOrWhiteSpace の書き換えを構成の既定を変えて流す行が無い"
                ),
                ScopedIrrelevant(
                    "driver",
                    "空白の判定は QuickER 版の翻訳器が SQL の形（SQL Server は nvarchar へ読み直してバイナリの照合順序 Latin1_General_100_BIN2 の NOT LIKE、SQLite は空白の集合を渡した trim）で書いて値を束縛せず、ドライバの性質も列の照合順序も読まない。インメモリは C# の式を評価し、EF Core 版は EF Core が SQL を書く。列の照合順序で答えが変わる UTF-8 の照合順序の varchar の列は、作らない形の宣言 TranslatorParityBindingRows/utf8-collation-varchar-column（Pending）が受ける"
                ),
                AxisAnswer.Range("backend")
            ),
            ScopedBindingAnswerOnly(
                "m6-string-match-guard",
                "文字列一致の null のパターンのガード（QueryStringMatchGuard。全実装先が条件を入れる共通の入口 SqlQuery.Where で調べる）が、短絡と条件演算子で C# が評価しない項・枝の Contains・StartsWith・EndsWith まで調べ、v == null || x.Name.Contains(v) の v が null の形で ArgumentNullException を投げて C# と違う答えになる（指摘 6S2T5）。ガードは翻訳器と同じ畳み（QueryValueEvaluator.TryFoldCondition）で C# が評価しない項・枝を飛ばす。左の項が列を読んで畳めず右の項が畳めるとき（Name != null && v != null && Contains(v) の左結合）と、条件演算子の test が列を読むときも、C# が先に評価する左の項・test の文字列一致を調べたうえで右の項・枝を畳む（API レビューの指摘 #8・区切り F-a2）。引数 2 つの多重定義（Contains(v, StringComparison)）はガードの外で、QuickER 版の翻訳器は翻訳の対象外として断り、EF Core 版は MySQL だけが翻訳し、インメモリは C# の式を評価する。確かめた箱は QuickER 版の SQL Server・SQLite とインメモリと EF Core 版の 5 方言の述語の表の行（素の図）で、EF Core 版の利用者のコードの形と EF Core の構成の既定は覆わない（台帳より前の候補 cand-757f9dc5-short-circuit・cand-757f9dc5-two-arg-overload を項目にした）",
                AxisAnswer.Cross(
                    "column-type",
                    [InRows("string", StringMatchGuardRows)],
                    [
                        .. ScopedOutEach(
                            "ガードは文字列の列を受け手にした Contains・StartsWith・EndsWith（IsStringMatch＝宣言の型が string か文字列の値オブジェクト）だけを調べ、ほかの列の型の比べに当たらない",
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
                            "binary",
                            "floating"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    [
                        InRows(
                            "null-value",
                            "string-match-guard-contains-or-null-left-null",
                            "string-match-guard-starts-with-or-null-left-null",
                            "string-match-guard-ends-with-or-null-left-null",
                            "string-match-guard-contains-and-not-null-null",
                            "string-match-guard-contains-left-associative-and-null",
                            "string-match-guard-contains-is-null-or-empty-null",
                            "string-match-guard-contains-left-associative-or-null",
                            "string-match-guard-contains-negated-and-not-null-null",
                            "string-match-guard-contains-ordinal-or-null-left-null",
                            "string-match-guard-contains-conditional-false-branch-null",
                            "string-match-guard-contains-conditional-true-branch-null",
                            "string-match-guard-contains-column-left-and-not-null-null",
                            "string-match-guard-contains-column-left-or-null-null"
                        ),
                    ],
                    [
                        .. ScopedOutEach(
                            "ガードはパターンの値が null か（QueryValueEvaluator.Evaluate の結果）だけを読み、null でない値は値に依らず通して右の文字列一致の分岐へ渡す（null でない値の行 string-match-guard-contains-or-null-left-value・-or-null-right-value ほかが固定する）",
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
                    [InRows("single", StringMatchGuardRows)],
                    [
                        .. ScopedOutEach(
                            "ガードが調べるのは文字列一致の呼び出しの引数 1 つで、値のリスト（IN・NOT IN・配列）を持たない",
                            "list",
                            "array"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    [InRows("captured", StringMatchGuardRows)],
                    [
                        QuickErArmJsonCollection,
                        .. ScopedOutEach(
                            "ガードは列を読まない引数（ReferencesFreeParameter が偽）を値の形に依らず QueryValueEvaluator.Evaluate で評価して null かを見て、短絡の左の項も同じ評価の畳み（TryFoldCondition）で決めるので、定数・メソッド呼び出し・ラムダを含む式の値も捕捉した変数と同じ判定になる",
                            "constant",
                            "method-call",
                            "lambda"
                        ),
                        .. ScopedOutEach(
                            "ガードは文字列の受け手の文字列一致の引数 1 つだけを調べ、数の値の型変換・char の暗黙の変換・集合の Contains・利用者の型の Contains（宣言の型が string でも文字列の値オブジェクトでもない）に当たらない",
                            "narrowing-cast",
                            "implicit-char",
                            "immutable-array",
                            "comparer-set",
                            "boxed",
                            "user-contains-receiver"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    [
                        InRows("plain", StringMatchGuardRows),
                        InRows("value-object", ValueObjectStringMatchGuardRows),
                    ],
                    [
                        .. ScopedOutEach(
                            "数・日時の列の形で、文字列一致の受け手に当たらない",
                            "computed-integer",
                            "preserving-conversion",
                            "date-part",
                            "narrowing-cast",
                            "sign-cast"
                        ),
                        ScopedOut(
                            "column-to-column",
                            "ガードは引数が列を読む文字列一致（列どうし）を調べず（ReferencesFreeParameter が真の引数は外す）、列どうしの文字列一致は翻訳器の文字列一致の分岐（行 string-column-not-contains-column）が扱う"
                        ),
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "手書きの [Column] の文字列の列の文字列一致の null のパターンは行に無い"
                            )
                        ),
                        ScopedOut(
                            "navigation",
                            "ナビゲーションを辿る受け手もガードは列の側として同じに調べるが、その後の翻訳は翻訳器が翻訳不能として断り（インメモリもナビゲーションを辿る述語を断る）、C# と比べる行にならない"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    [InRows("string-match", StringMatchGuardRows)],
                    [
                        .. ScopedOutEach(
                            "ガードは Contains・StartsWith・EndsWith の呼び出しだけを調べ、等値・順序・IN・Equals の比べに当たらない（それらの null の値は各分岐の NULL の補償が扱う）",
                            "equal",
                            "not-equal",
                            "ordering",
                            "in",
                            "not-in",
                            "equals-method",
                            "equals-object"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    [InRows("query", StringMatchGuardRows)],
                    [
                        ScopedOut(
                            "execute-delete",
                            "ExecuteDeleteAsync は SqlQuery の終端のメソッドで、条件は Where が入れたときにガードを通っている（QuickER 版の翻訳は Query() と同じ BuildWhereClause〔_05_QueryPipeline.scriban〕）ので、経路でガードの答えが変わらない"
                        ),
                        Out(
                            "execute-update",
                            LevelReason.Pending(
                                EfCorePendingReleaseSlice,
                                "ExecuteUpdate は EF Core 版の QuickErDbContext を直接使う経路で SqlQuery.Where のガードを通らず、その WHERE の文字列一致の null のパターンを流す行が無い"
                            )
                        ),
                        ScopedOut("query-include", IncludeKeepsWhereReason),
                        ScopedOut(
                            "save-changes",
                            "SaveChanges は条件を持たず、文字列一致を書かない"
                        ),
                    ]
                ),
                BothConditionSources("SqlQuery.Where の文字列一致の null のパターンのガード"),
                AxisAnswer.Cross(
                    "writer",
                    [
                        InRows(
                            "string-comparison-argument",
                            "string-match-guard-contains-ordinal-or-null-left-null",
                            "string-match-guard-contains-ordinal-or-null-left-value"
                        ),
                        InRows("generated", ValueObjectStringMatchGuardRows),
                    ],
                    [
                        .. ScopedOutEach(
                            "ガードは文字列一致を宣言の型（string か、IStringMatchValueObject を実装した型の写像の先）で判定し、利用者の演算子・Equals の上書き・変換の演算子・比較子の書き手を読まない（利用者が型に自分で宣言した Contains は文字列一致に数えない）",
                            "user-partial",
                            "base-operator",
                            "equals-override",
                            "conversion-operator",
                            "comparer"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "negation",
                    [
                        InRows(
                            "affirmative",
                            "string-match-guard-contains-conditional-false-branch-null",
                            "string-match-guard-contains-conditional-true-branch-null",
                            "string-match-guard-contains-conditional-false-branch-value"
                        ),
                        InRows(
                            "short-circuit-left",
                            "string-match-guard-contains-or-null-left-null",
                            "string-match-guard-starts-with-or-null-left-null",
                            "string-match-guard-ends-with-or-null-left-null",
                            "string-match-guard-contains-or-null-left-value",
                            "string-match-guard-contains-and-not-null-null",
                            "string-match-guard-contains-and-not-null-value",
                            "string-match-guard-contains-left-associative-and-null",
                            "string-match-guard-contains-left-associative-and-value",
                            "string-match-guard-contains-is-null-or-empty-null",
                            "string-match-guard-contains-left-associative-or-null",
                            "string-match-guard-contains-left-associative-or-value",
                            "string-match-guard-contains-negated-and-not-null-null",
                            "string-match-guard-contains-negated-and-not-null-value",
                            "string-match-guard-contains-ordinal-or-null-left-null",
                            "string-match-guard-contains-ordinal-or-null-left-value",
                            "string-match-guard-contains-column-left-and-not-null-null",
                            "string-match-guard-contains-column-left-and-not-null-value",
                            "string-match-guard-contains-column-left-or-null-null",
                            "string-match-guard-contains-column-left-or-null-value"
                        ),
                        InRows(
                            "short-circuit-right",
                            "string-match-guard-contains-or-null-right-value"
                        ),
                    ],
                    [
                        .. ScopedOutEach(
                            "否定した文字列一致（!x.Name.Contains(v)）もガードは同じ呼び出しとして調べ、列の NULL 許容を読まない。v が null なら C# 自身も投げるので、判定役が C# の例外を比べない述語の表の行にならない（短絡で決まる否定の左＝!(v != null && …) は畳みの腕で、行 string-match-guard-contains-negated-and-not-null-null・-value が固定する）",
                            "negated",
                            "negated-nullable"
                        ),
                    ]
                ),
                ConfigDefaultsPending(
                    "EF Core 版の文字列一致の null のパターンの扱いを構成の既定を変えて流す行が無い"
                ),
                ScopedIrrelevant(
                    "driver",
                    "ガードは SqlQuery.Where で式木を読んで SQL を書く前に投げるか通すかを決め、束縛するパラメータとドライバの性質を読まない（通した後の文字列一致の翻訳は各実装先の分岐）"
                ),
                AxisAnswer.Range("backend")
            ),
            ScopedBindingAnswerOnly(
                "m6api-a2-evaluator-unwrap",
                "値の側を評価する共通の部品（QuickER 版の QueryValueEvaluator.Evaluate とインメモリの比較器の読み取り TryEvaluateClosed）が、行に依らない値のプロパティの getter と静的なフィールドの型の初期化子が投げた例外を、反射の包み TargetInvocationException のまま投げ、C# が同じ式で投げる例外の型と違う答えになる（API レビューの指摘 D6）。区切り F-a2 のフェーズ 2 で、プロパティは包まない呼び出し（DoNotWrapExceptions）で読み、フィールドは包みをはがして元の例外を投げ直すようにして直した。確かめた箱は QuickER 版の評価の部品の Theory（QueryValueEvaluatorTests.Evaluate_ThrowingValueSide_PropagatesOriginalException）とインメモリの比較器の形（InMemoryByteArrayEqualityTests の throws の形）で、述語の表の行（札の対象の表）では照らさない（C# が投げる行は判定役が例外を比べない）",
                ScopedIrrelevant(
                    "column-type",
                    "評価の部品は列を読まない部分木を評価するだけで、比べる列の型を読まない。投げた例外の扱い（包みをはがすか）は値の型に依らない（インメモリの比較器の読み取りも同じ）"
                ),
                ScopedIrrelevant(
                    "value-pool",
                    "直したのは値を読めずに投げる経路で、読めた値の端（Kind・端数・範囲・null）を扱わない。読めた値は直す前と同じ値を返す"
                ),
                ScopedIrrelevant(
                    "value-count",
                    "単一の値も、リスト・配列の受け手（Contains の受け手の捕捉）も同じ評価の部品で読み、投げた例外の扱いは値の数に依らない"
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    In("captured", "method-call"),
                    [
                        ScopedOut(
                            "constant",
                            "定数は式木の定数の節で、反射でメンバーを読まずに値を返すので、包みの経路を通らない"
                        ),
                        .. ScopedOutEach(
                            "ラムダを含む式・型変換・char の変換・集合のインスタンス・object の並び・利用者の型の受け手・JSON のコレクションの値も、投げるのはその中のメンバーの読み取り（捕捉した変数のフィールドかプロパティの getter）で、直した包みの経路は captured・method-call の水準と同じ腕で決まる",
                            "lambda",
                            "narrowing-cast",
                            "implicit-char",
                            "immutable-array",
                            "comparer-set",
                            "boxed",
                            "user-contains-receiver",
                            "json-collection"
                        ),
                    ]
                ),
                ScopedIrrelevant(
                    "column-shape",
                    "評価の部品は列を読まない部分木（値の側）だけを評価し、列の側の形（変換・日付部品・値オブジェクト）を読まない"
                ),
                ScopedIrrelevant(
                    "comparison",
                    "値の側の評価は比べ方の分岐より前に 1 回だけ行い、投げた例外の扱いは比べ方に依らない（比較器の読み取りも Contains の比べ方の前）"
                ),
                ScopedIrrelevant(
                    "query-path",
                    "値の側の評価は条件を SQL に訳すとき（QuickER 版）か述語を当てるとき（インメモリ）に経路に依らず同じ部品で行い、ExecuteDelete・Include のある取得も同じ評価を通る"
                ),
                BothConditionSources("値の側の評価の部品"),
                ScopedIrrelevant(
                    "writer",
                    "投げるのは利用者のプロパティ・型の初期化子でも生成のメンバーでもよく、評価の部品は書き手を読まずに反射で読む（直したのは読み方だけ）"
                ),
                ScopedIrrelevant(
                    "negation",
                    "否定・短絡の畳みも値の側を同じ評価の部品で読み、C# が評価しない項は畳み（TryFoldCondition）が評価しないので、投げた例外の扱いは否定と短絡に依らない"
                ),
                ConfigDefaultsPending(
                    "EF Core 版は値の側を EF Core が評価し、この部品を通らないので、EF Core の構成を変えて流す行が無い"
                ),
                ScopedIrrelevant(
                    "driver",
                    "値の側の評価は SQL を書く前（束縛より前）に C# の反射で行い、ドライバの性質を読まない。インメモリは DB に接続しない"
                ),
                AxisAnswer.Range("backend")
            ),
            ScopedBindingAnswerOnly(
                "m7-qf1-value-only-span",
                "7 回目の効果測定の 7QF1：行に依らない条件の畳み（QueryValueEvaluator）が、配列の Contains（C# 14 は ReadOnlySpan の拡張メソッドに解決する）を反射で呼び、ref 構造体を箱に入れられずに NotSupportedException になった（公開版からの退行）。ref 構造体を受け渡す呼び出しは式ごとコンパイルして評価し、EF.Parameter・EF.Constant・EF.MultipleParameters は印の中の値を読むように直した。確かめた箱は述語の表の行 value-only-array-contains-*（&&・||・!・? : の中の配列の Contains）と対照の List の行を QuickER 版・インメモリ・EF Core 版で流し、EF の印の形は単体の表 QueryValueEvaluatorTests が流す",
                ScopedIrrelevant(
                    "column-type",
                    "畳むのは列を読まない条件で、一緒に書いた列の条件の型を読まない"
                ),
                ScopedIrrelevant(
                    "value-pool",
                    "評価の経路は呼び出しの型（ref 構造体を受け渡すか）だけで決まり、値の中身を読まない"
                ),
                ScopedIrrelevant(
                    "value-count",
                    "並びの要素の数は、コンパイルした C# の Contains がそのまま数え、評価の経路を変えない"
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    [InRows("captured", ValueOnlySpanRows)],
                    [
                        .. ScopedOutEach(
                            "経路を変えたのは ref 構造体を受け渡す呼び出しと EF の印だけで、ほかの形の値は前と同じ評価の部品を通る（EF の印は EF Core だけの関数で、単体の表 QueryValueEvaluatorTests が流す）",
                            "constant",
                            "method-call",
                            "lambda",
                            "narrowing-cast",
                            "implicit-char",
                            "immutable-array",
                            "comparer-set",
                            "boxed",
                            "user-contains-receiver",
                            "json-collection"
                        ),
                    ]
                ),
                ScopedIrrelevant(
                    "column-shape",
                    "直したのは列を読まない条件の評価で、列の側を持たない"
                ),
                AxisAnswer.Cross(
                    "comparison",
                    [InRows("in", ValueOnlySpanRows)],
                    [
                        ScopedOut(
                            "not-in",
                            "否定は畳んだ真偽を反転するだけで、Contains の評価は同じ腕（行 value-only-array-contains-not）"
                        ),
                        .. ScopedOutEach(
                            "ref 構造体を受け渡すのは配列の Contains で、ほかの比較の値の側は前と同じ評価の部品を通る",
                            "equal",
                            "not-equal",
                            "ordering",
                            "string-match",
                            "equals-method",
                            "equals-object"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    [InRows("query", ValueOnlySpanRows)],
                    [
                        ScopedOut(
                            "execute-delete",
                            "ExecuteDeleteAsync も Query() と同じ BuildWhereClause〔_05_QueryPipeline.scriban〕で条件を畳むので、経路で畳みの答えが変わらない"
                        ),
                        Out(
                            "execute-update",
                            LevelReason.Pending(
                                EfCorePendingReleaseSlice,
                                "ExecuteUpdate は EF Core 版だけの経路で、列を読まない配列の Contains を EF Core 版の ExecuteUpdate の WHERE で流す行が無い"
                            )
                        ),
                        ScopedOut("query-include", IncludeKeepsWhereReason),
                        ScopedOut("save-changes", "SaveChanges は条件を持たず、畳まない"),
                    ]
                ),
                AxisAnswer.Cross(
                    "condition-source",
                    In("hand-written-linq"),
                    [
                        ScopedOut(
                            "dsl-emitter",
                            "簡易 DSL の条件はどの項も列を読み、列を読まない Contains を書かない"
                        ),
                    ]
                ),
                ScopedIrrelevant(
                    "writer",
                    "経路は呼び出しの型だけで決まり、誰の書いたメソッドかを読まない"
                ),
                ScopedIrrelevant(
                    "negation",
                    "否定と短絡は畳んだ真偽を組み合わせるだけで、Contains の評価は同じ腕（行 value-only-array-contains-and・-or・-not・-conditional）"
                ),
                ConfigDefaultsPending(
                    "列を読まない配列の Contains を EF Core の構成の既定を変えて流す行が無い"
                ),
                ScopedIrrelevant(
                    "driver",
                    "畳みは SQL を書く前に C# で真偽を決めて定数を書き、値を束縛せずドライバの性質を読まない"
                ),
                AxisAnswer.Range("backend")
            ),
            ScopedBindingAnswerOnly(
                "m6api-a2-value-only-string-reference",
                "QuickER 版の翻訳器の行に依らない条件の畳み（QueryValueEvaluator.TryFoldCondition）が、片側だけ object の文字列の == / !=（name == (object)other）を、C# が演算子のメソッドの無い参照の比較で答えるのに、文字列の値の等値として畳み、内容の同じ別のインスタンスどうしを等しいとみなして全行を返す（API レビューの指摘 D23）。区切り F-a2 のフェーズ 2 で、演算子のメソッドが無く左が string の比較は object の参照の比較で畳むようにして直した（string どうしの == は文字列の値の等値のまま）。確かめた箱は QuickER 版の SQL Server・SQLite とインメモリと EF Core 版の 5 方言の述語の表の行 value-only-*（同じインスタンス・別のインスタンス・左右の入れ替え・箱に入れた int）",
                AxisAnswer.Cross(
                    "column-type",
                    [InRows("string", ValueOnlyStringReferenceRows)],
                    [
                        .. ScopedOutEach(
                            "畳みが参照の比較にするのは、演算子のメソッドが無く左の式の型が string の == / != だけで、ほかの列の型の比較（値型と object の比較は C# がコンパイルしない・ほかの参照型は直す前から参照の比較）に当たらない",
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
                            "binary",
                            "floating"
                        ),
                    ]
                ),
                ScopedIrrelevant(
                    "value-pool",
                    "参照の比較はインスタンスが同じかだけで決まり、文字列の中身（非 ASCII・空・null の値の比較は直す前から同じ答え）を読まない"
                ),
                ScopedIrrelevant(
                    "value-count",
                    "畳むのは 2 項の == / != の両辺が行に依らない値の形で、値のリストを持たない（IN の要素の比べ方は項目 4xt5）"
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    [InRows("captured", ValueOnlyStringReferenceRows)],
                    [
                        .. ScopedOutEach(
                            "畳みは両辺を同じ評価の部品（QueryValueEvaluator.Evaluate）で値にしてから演算子の型で比べ、値の形（定数・メソッド呼び出し・ラムダ・変換）は評価の後の比べ方を変えない",
                            "constant",
                            "method-call",
                            "lambda",
                            "narrowing-cast",
                            "implicit-char",
                            "immutable-array",
                            "comparer-set",
                            "boxed",
                            "user-contains-receiver",
                            "json-collection"
                        ),
                    ]
                ),
                ScopedIrrelevant(
                    "column-shape",
                    "直したのは両辺とも列を読まない比較の畳みで、列の側を持たない（列を読む片側 object の比較は翻訳器が断る＝行 boxed-name-one-side-object-value）"
                ),
                AxisAnswer.Cross(
                    "comparison",
                    [InRows("equal", ValueOnlyStringReferenceRows)],
                    [
                        ScopedOut(
                            "not-equal",
                            "!= も同じ比べ方の型（object の参照の比較）で畳み、== の答えの否定を返す（_05_QueryPipeline.scriban の TryFoldCondition の同じ腕）"
                        ),
                        .. ScopedOutEach(
                            "畳みの比べ方を変えたのは == / != の演算子だけで、順序・IN・Equals のメソッドは演算子のメソッドで比べる別の腕",
                            "ordering",
                            "in",
                            "not-in",
                            "string-match",
                            "equals-method",
                            "equals-object"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    [InRows("query", ValueOnlyStringReferenceRows)],
                    [
                        ScopedOut(
                            "execute-delete",
                            "ExecuteDeleteAsync も Query() と同じ BuildWhereClause〔_05_QueryPipeline.scriban〕で条件を畳むので、経路で畳みの答えが変わらない"
                        ),
                        Out(
                            "execute-update",
                            LevelReason.Pending(
                                EfCorePendingReleaseSlice,
                                "ExecuteUpdate は EF Core 版だけの経路で、片側 object の文字列の比較を EF Core 版の ExecuteUpdate の WHERE で流す行が無い"
                            )
                        ),
                        ScopedOut("query-include", IncludeKeepsWhereReason),
                        ScopedOut("save-changes", "SaveChanges は条件を持たず、比較を畳まない"),
                    ]
                ),
                AxisAnswer.Cross(
                    "condition-source",
                    In("hand-written-linq"),
                    [
                        ScopedOut(
                            "dsl-emitter",
                            "簡易 DSL の発行器は比べる値を列の型で型付けして書き、片側だけ object の == を書かない"
                        ),
                    ]
                ),
                ScopedIrrelevant(
                    "writer",
                    "演算子のメソッドの無い == は C# の参照の比較で、利用者の演算子・Equals の上書き・比較器を読まない（演算子のメソッドがある比較は直す前と同じ腕）"
                ),
                ScopedIrrelevant(
                    "negation",
                    "否定した比較も畳んだ真偽を NOT で返すだけで、比べ方の型は同じ腕で決まる（短絡の畳みも同じ TryFoldCondition）"
                ),
                ConfigDefaultsPending(
                    "EF Core 版の片側 object の文字列の比較を構成の既定を変えて流す行が無い"
                ),
                ScopedIrrelevant(
                    "driver",
                    "畳みは SQL を書く前に C# で真偽を決めて定数（1 = 1・1 = 0）を書き、値を束縛せずドライバの性質を読まない"
                ),
                AxisAnswer.Range("backend")
            ),
            AnswerOnly(
                "m6api-a2-json-value-read",
                "SQL Server の EF Core 版のインターセプターが、1 本の JSON のパラメータで送る値の並びから列の型に入らない要素を外すとき、OPENJSON の句が IN の副問い合わせか（Contains か）を見ないので、並びの値を読む形（Any・All の EXISTS・NOT EXISTS、Count、Max、WHERE の付いた IN、同じ並びを IN とほかの句で読む形）でも要素を外し、EXISTS が偽・MAX が小さく・数が減って C# と違う行を返す（API レビューの指摘 #5）。区切り F-a2 のフェーズ 3 で、名前の OPENJSON の出現が全部 IN の副問い合わせのときだけ外し、ほかの形はクエリと ExecuteDelete のコマンドで並びを名指しした InvalidOperationException で断り、UPDATE のコマンドは EF Core の送るままにした（時差を外す腕と Unicode へ広げる腕は値を変えないので形に依らず掛ける）。確かめた箱は単体の表 table:SqlServerQueryParameters の行 json-*-refused・json-decimal-any-greater-fitting-list-keeps-with-type・json-datetime-any-local-read-back-is-written-without-offset・json-execute-update-decimal-any-beyond-scale-is-kept（EF Core の SQL Server のプロバイダが書いた実際のコマンド）と、IN の形の対照の生成の表の行 m6-json-*（実 SQL Server）",
                ValueBinding,
                ["EfCoreSqlServer"],
                [
                    .. ExcludeTargets(
                        AcceptAll(
                            "EF.Parameter は EF Core の関数で、生成の QuickER 版・インメモリのコードは EF Core を参照しないので、1 本の JSON のパラメータで送る値の並びを書けない（作らない形 json-collection-outside-efcore）。QuickER 版は並びを要素ごとのパラメータで束縛する"
                        ),
                        "TranslatorParityBindingRows.RunsOn",
                        "AdoSqlServer",
                        "AdoSqlite",
                        "InMemory"
                    ),
                    .. ExcludeTargets(
                        AcceptAll(
                            "直した分岐は SQL Server の EF Core 版のインターセプター（SqlServerQueryParameterInterceptor）だけにあり、ほかの EF Core のプロバイダのコマンドには掛からない（OPENJSON は SQL Server の関数）"
                        ),
                        "src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md「SQL Server のクエリのパラメータの型」",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle"
                    ),
                    new(
                        "Remote",
                        Accept(
                                "Query() はリモート面に無く式木はサーバーへ転送されないので、翻訳器とインターセプターの分岐をリモートの実装先が持たない"
                            )
                            .Within(ValueBindingWholeScope),
                        "tests/QuickER.Tests.Integration/GeneratedRuntime/runtime-matrix.md「`TranslatorParity`」"
                    ),
                ],
                AxisAnswer.Cross(
                    "column-type",
                    In("decimal", "money", "datetime", "smalldatetime", "string"),
                    [
                        .. OutEach(
                            AcceptAll(
                                "外す・断るのは Fits と長さが判定する型（decimal・money・smallmoney・datetime・smalldatetime と長さのある文字列）の要素だけで、ほかの型の要素は直す前から判定せずに EF Core の送るまま（OPENJSON の WITH の型が要素を正確に持つか、C# と同じ変換になる）"
                            ),
                            "date",
                            "datetime2",
                            "time",
                            "int",
                            "bigint",
                            "bit",
                            "binary",
                            "floating"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    In("fraction", "range-edge", "off-step", "datetime-kind"),
                    [
                        .. OutEach(
                            AcceptAll(
                                "断るか外すかは要素が型に入るか（Fits・長さ）だけで決まり、入る要素（時刻つきの値・整数の decimal・変換で変わる値・真偽値）と null の要素は直す前と同じ腕を通る。ASCII の外の文字は値を変えずに型を広げる腕で、形に依らない（項目 m6-json-collection）"
                            ),
                            "time-of-day",
                            "integral-decimal",
                            "changed-by-cast",
                            "non-ascii",
                            "bool",
                            "null-value"
                        ),
                        Out(
                            "beyond-single-precision",
                            LevelReason.Pending(
                                DslUnitSlice,
                                "WITH の型が real になる並びは、値の束縛の生成の表と述語の表の図に real の列が無いので作れない（項目 m6-json-collection と同じ）"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-count",
                    In("list", "array"),
                    [
                        Out(
                            "single",
                            AcceptAll("単一の値は並びを持たず、JSON のパラメータを作らない")
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    In("json-collection"),
                    [
                        .. OutEach(
                            AcceptAll(
                                "直した分岐は SQL Server の EF Core 版のインターセプターがコマンドの文の OPENJSON の句と JSON の要素だけを読み、並びをどの値の形で書いたかを読まない。製品の既定の構成（EF Core 10）はほかの値の形の並びを要素ごとのパラメータで送り、JSON で送る構成の腕は構成の既定の水準 collection-json が照らす（項目 m6-json-collection と同じ）"
                            ),
                            "captured",
                            "constant",
                            "method-call",
                            "lambda",
                            "narrowing-cast",
                            "implicit-char",
                            "immutable-array",
                            "comparer-set",
                            "boxed",
                            "user-contains-receiver"
                        ),
                    ]
                ),
                AxisAnswer.Irrelevant(
                    "column-shape",
                    "インターセプターは OPENJSON の WITH の型（EF Core のモデルの列の型）と要素を読み、比べる列の側の式の形を読まない。断るかは並びを読む句の形で決まる",
                    ValueBindingAll
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("in", "not-in"),
                    [
                        Out(
                            "ordering",
                            LevelReason.Pending(
                                EfCorePendingReleaseSlice,
                                "並びの値を読む形（Any・All・Count・Max の中の順序の比べ方）は、値の束縛の生成の表に並びの値を読む比べ方の水準が無く、単体の表 table:SqlServerQueryParameters の行（EF Core の SQL Server のプロバイダが書いたコマンド）だけが照らす。生成の表の水準は EF Core の 5 方言の実 DB へ流れる（区切り F-a2 のフェーズ 3 の報告で判定を求めた）"
                            )
                        ),
                        .. OutEach(
                            AcceptAll(
                                "等値・否定・文字列一致・Equals の単一の比較は並びを持たず、JSON のパラメータを作らない（並びの中で使う等値は EF Core が IN にする）"
                            ),
                            "equal",
                            "not-equal",
                            "string-match",
                            "equals-method",
                            "equals-object"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query", "execute-delete", "execute-update"),
                    [
                        Out(
                            "save-changes",
                            AcceptAll(
                                "SaveChanges は比べる値を束縛しない（インターセプターも変えない）"
                            )
                        ),
                        Out("query-include", AcceptAll(IncludeKeepsWhereReason)),
                    ]
                ),
                BothConditionSources(
                    "SQL Server の EF Core 版の JSON のパラメータを読む OPENJSON の句の形（名前付きクエリの簡易 DSL は並びを Contains でだけ書く）"
                ),
                AxisAnswer.Irrelevant(
                    "writer",
                    "インターセプターはコマンドの文と JSON の要素を読み、並びを読む式を誰が書いたか（生成のコード・利用者のコード）を読まない",
                    ValueBindingAll
                ),
                AxisAnswer.Irrelevant(
                    "negation",
                    "NOT IN は IN の副問い合わせの前に NOT が付くだけで同じ形として外し、All の NOT EXISTS はほかの EXISTS と同じく値を読む形として断る。否定の有無で腕が分かれない（行 json-decimal-not-in-all-elements-dropped-leaves-empty-list・json-decimal-all-greater-beyond-precision-is-refused）",
                    ValueBindingAll
                ),
                ConfigDefaultsPending(
                    "パラメータのコレクションを JSON で送る構成（collection-json）で並びの値を読む形を流す行が無い（単体の表は EF.Parameter で JSON にする）"
                ),
                AxisAnswer.Irrelevant(
                    "driver",
                    "項目の分岐は SQL Server の EF Core 版のインターセプターだけにあり、ドライバは Microsoft.Data.SqlClient の 1 つに決まる",
                    ValueBindingAll
                ),
                AxisAnswer.Range("backend")
            ),
            ScopedBindingAnswerOnly(
                "m6api-a2-equals-null-sensitive",
                "QuickER 版の翻訳器が、大文字小文字を区別する Equals に null の値（定数の null・null の変数）を渡した形を、null を普通のパラメータで束縛して（col = NULL は UNKNOWN）肯定も否定もどの行にも当てない。C# は受け手が Nullable なら肯定が NULL の行で真、否定はどの受け手でも NULL でない行で真（大文字小文字を無視する Equals の否定だけは区切り 6XTA2 で IS NOT NULL にしていた。API レビューの指摘 #2）。区切り F-a2 のフェーズ 4 で、値の経路で null を 1 回だけ決める（否定は col IS NOT NULL、肯定は書いたままの受け手が Nullable なら col IS NULL・ほかは 1 = 0）ようにして直した（大文字小文字を無視する Equals の特例はこれに入った）。確かめた箱は QuickER 版の SQL Server・SQLite とインメモリと EF Core 版の 5 方言の述語の表の行 equals-method-*-null*・static-equals-*null-variable・vo-ratio-equals-method-*null（静的な 2 引数の string.Equals は QuickER 版が翻訳できない式として断る）",
                AxisAnswer.Cross(
                    "column-type",
                    [
                        InRows("decimal", EqualsNullDecimalRows),
                        InRows("int", EqualsNullIntRows),
                        InRows("string", EqualsNullStringRows),
                        InRows("floating", EqualsNullValueObjectRows),
                        InRows("datetime2", "equals-method-date-part-negated-null"),
                    ],
                    [
                        .. ScopedOutEach(
                            "null の値の判定は受け手の書いたままの型が Nullable かと否定だけを読み、列の型ごとの腕を持たない（_05_QueryPipeline.scriban の EqualsComparison の IsNullValue の腕）。インメモリは C# の Equals を評価し、EF Core 版は Equals を EF Core が翻訳して QuickER 版の翻訳器の腕を通らない",
                            "date",
                            "datetime",
                            "smalldatetime",
                            "time",
                            "bigint",
                            "money",
                            "bit",
                            "binary"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    [InRows("null-value", [.. EqualsNullDecimalRows, .. EqualsNullStringRows])],
                    [
                        .. ScopedOutEach(
                            "直した腕は値が null のときだけ通り、null でない値は直す前と同じ EqualsAsComparison の腕（== として訳す・項目 4xt4）",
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
                    [
                        .. ScopedOutEach(
                            "Equals のメソッドは値を 1 つだけ受け、並びを持たない（並びの null は IN の補償＝行 in-list-with-null）",
                            "list",
                            "array"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    [
                        InRows(
                            "captured",
                            "equals-method-nullable-null-variable",
                            "equals-method-nullable-negated-null-variable",
                            "equals-method-string-negated-null-variable"
                        ),
                        InRows(
                            "constant",
                            "equals-method-nullable-null",
                            "equals-method-nullable-negated-null",
                            "equals-method-int-negated-null"
                        ),
                    ],
                    [
                        QuickErArmJsonCollection,
                        .. ScopedOutEach(
                            "null の判定は引数を Evaluate で評価した後の値だけを読み（_05_QueryPipeline.scriban の EqualsComparison）、値の形を読まない",
                            "method-call",
                            "lambda",
                            "narrowing-cast",
                            "implicit-char"
                        ),
                        .. ScopedOutEach(
                            "コレクションの Contains は Equals のメソッドの形でない",
                            "immutable-array",
                            "comparer-set",
                            "boxed",
                            "user-contains-receiver"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    [
                        InRows("plain", [.. EqualsNullDecimalRows, .. EqualsNullStringRows]),
                        InRows("preserving-conversion", "equals-method-widened-key-negated-null"),
                        InRows("date-part", "equals-method-date-part-negated-null"),
                        InRows("value-object", EqualsNullValueObjectRows),
                    ],
                    [
                        QuickErArmComputedInteger,
                        ScopedOut(
                            "narrowing-cast",
                            "列の側の値を変える変換は翻訳器が名指しで断る（_05_QueryPipeline.scriban の ColumnConversionsSql・項目 xt4）"
                        ),
                        ScopedOut(
                            "sign-cast",
                            "符号だけの変換の受け手も書いたままの型は NULL にならない値型で、値を保つ変換の行と同じ腕（受け手の型が Nullable かだけを読む）"
                        ),
                        ScopedOut(
                            "column-to-column",
                            "null の値は列でなく、引数が列の Equals は列どうしの腕（項目 tl3）"
                        ),
                        ScopedOut(
                            "navigation",
                            "ナビゲーションは翻訳器が翻訳不能として断り、Equals の分岐に入らない"
                        ),
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "手書きの [Column] の列の Equals(null) は、述語の表の図に無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    [
                        InRows("equals-object", [.. EqualsNullDecimalRows, .. EqualsNullIntRows]),
                        InRows(
                            "equals-method",
                            [.. EqualsNullStringRows, .. EqualsNullValueObjectRows]
                        ),
                    ],
                    [
                        .. ScopedOutEach(
                            "== null・!= null は直す前から IS NULL・IS NOT NULL の補償（行 null-variable-equals）で、直した腕は Equals のメソッドの値の経路だけ",
                            "equal",
                            "not-equal"
                        ),
                        .. ScopedOutEach(
                            "Equals は等値だけで、順序・IN・文字列一致の形を持たない",
                            "ordering",
                            "in",
                            "not-in",
                            "string-match"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query"),
                    [
                        ScopedOut(
                            "execute-delete",
                            "ExecuteDeleteAsync も Query() と同じ BuildWhereClause〔_05_QueryPipeline.scriban〕で条件を組み、Equals の null の腕は経路に依らない"
                        ),
                        Out("execute-update", ExecuteUpdateOutOfRange.Within(ValueBindingAll)),
                        Out("save-changes", SaveChangesBindsNoComparison.Within(ValueBindingAll)),
                        Out("query-include", AcceptAll(IncludeKeepsWhereReason)),
                    ]
                ),
                ScopedHandWrittenOnly(
                    "発行器は等値を演算子で書き、Equals の呼び出しを書かない（src/QuickER.CodeGen.CSharp/Queries/QueryConditionCSharpEmitter.cs に Equals( の出力が無い）"
                ),
                AxisAnswer.Cross(
                    "writer",
                    [
                        InRows("generated", EqualsNullValueObjectRows),
                        // 大文字小文字を無視する Equals の否定の特例（6XTA2）は、直した腕に入った
                        InRows(
                            "string-comparison-argument",
                            "equals-ignore-case-negated-null-variable"
                        ),
                    ],
                    [
                        .. ScopedOutEach(
                            "利用者のコードが答える比較（部分クラスの演算子・Equals の上書き・変換の演算子・比較器）は、翻訳器が名指しで断る別の腕（項目 4xt7・tl1 ほか）で、Equals の null の腕に入らない",
                            "user-partial",
                            "base-operator",
                            "equals-override",
                            "conversion-operator",
                            "comparer"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "negation",
                    [
                        InRows(
                            "affirmative",
                            "equals-method-nullable-null",
                            "equals-method-int-null"
                        ),
                        InRows(
                            "negated",
                            "equals-method-int-negated-null",
                            "equals-method-widened-key-negated-null"
                        ),
                        InRows(
                            "negated-nullable",
                            "equals-method-nullable-negated-null",
                            "equals-method-nullable-negated-null-variable",
                            "equals-method-string-negated-null-variable"
                        ),
                    ],
                    [.. ShortCircuitFoldOut("Equals のメソッドの形", ShortCircuitNullValue)]
                ),
                ConfigDefaultsPending("EF Core 版の Equals(null) を構成の既定を変えて流す行が無い"),
                ScopedIrrelevant(
                    "driver",
                    "null の値は束縛せずに IS NULL・IS NOT NULL・1 = 0 を書くので、ドライバのパラメータの型の推定を読まない。インメモリは DB に接続せず、EF Core 版は Equals を EF Core が翻訳する"
                ),
                AxisAnswer.Range("backend")
            ),
            ScopedBindingAnswerOnly(
                "m6api-a2-binary-span-equals",
                "バイナリの比べ方（バイトの列で比べ、SQL Server の QuickER 版は長さも比べ、長さを宣言した列と比べる値は保存したときの値に直す）を、C# 14 が配列のインスタンスの Contains を束ねる MemoryExtensions.Contains（span）と、byte[] の Equals のメソッド（Object.Equals(Object)。受け手が列・値・列どうし）の形で照らす行が無かった（API レビューの指摘 D14'）。区切り F-a2 のフェーズ 4 で述語の表に行を足し、QuickER 版の翻訳器は span の Contains（TryGetIn の MemoryExtensions の 3 引数と op_Implicit のはがし）と受け手が列の Equals（EqualsAsComparison）を直す前から C# と同じ答えで訳すと確かめた。値が受け手の Equals（bin.Equals(x.Bin)）は、受け手が列でない Equals として型に依らず翻訳できない式で断る（既知の断り）。確かめた箱は QuickER 版の SQL Server・SQLite とインメモリと EF Core 版の 5 方言の述語の表の行 binary-*-array-span*・binary-*equals-method*。EF Core 版の SQL Server は C# と一致しない：SQL Server の比べ方のまま末尾の 0x00 だけ違う値を等しいとみなし（値が受け手の Equals も断らずにそう訳す）、長さを宣言した列の短い値の 2 行のほかは派生の Known に理由 BinaryPadding で載せた（docs/code-generation-queries.ja.md「大文字小文字・空白・日付部品」のバイナリの段落の既知の割り切り）",
                AxisAnswer.Cross(
                    "column-type",
                    [InRows("binary", BinarySpanEqualsRows)],
                    [
                        .. ScopedOutEach(
                            "配列のインスタンスの Contains は列の型に依らず C# 14 が MemoryExtensions.Contains へ束ね、TryGetIn の同じ腕（op_Implicit のはがし）を通る。要素の比べ方（バイトの列・長さ・保存したときの値）を持つのはバイナリの列だけで、ほかの型の Equals のメソッドは項目 4xt4",
                            [.. ColumnTypeLevels.Except(["binary"]), "floating"]
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    [InRows("null-value", "binary-in-array-span-with-null")],
                    [
                        .. ScopedOutEach(
                            "バイナリの値の端は長さと末尾の 0x00 で、値のプールの水準に無い形を行が並べる（超えた分が 0x00 だけの値は行 binary-in-array-span-zero-excess-values・binary-equals-method-zero-excess-value。項目 xb4 と同じ扱い）",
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
                    [
                        InRows(
                            "array",
                            "binary-in-array-span",
                            "binary-in-array-span-with-null",
                            "binary-not-in-array-span",
                            "binary-fixed-in-array-span-short-values",
                            "binary-in-array-span-zero-excess-values"
                        ),
                        InRows("list", "binary-in-list", "binary-not-in-list"),
                        InRows(
                            "single",
                            "binary-equals-method-value",
                            "binary-not-equals-method-value",
                            "binary-fixed-equals-method-short-value",
                            "binary-equals-method-zero-excess-value"
                        ),
                    ],
                    []
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    In("captured"),
                    [
                        QuickErArmJsonCollection,
                        ScopedOut(
                            "constant",
                            "バイナリの値は C# の定数にならない（配列は定数にできない）"
                        ),
                        .. ScopedOutEach(
                            "span の Contains と Equals の腕は、値を Evaluate が評価した後の配列と要素を見る（IN の要素は 1 つずつ同じ AddParameters の口）ので、値の書き方を読まない",
                            "method-call",
                            "lambda",
                            "narrowing-cast",
                            "implicit-char"
                        ),
                        .. ScopedOutEach(
                            "ImmutableArray・比較器を持つ集合・要素の型が object の並び・利用者の型の受け手は配列のインスタンスでなく、MemoryExtensions へ束ねられない別の受け手の腕（項目 ha3・4xt3・4xt5・tl2）",
                            "immutable-array",
                            "comparer-set",
                            "boxed",
                            "user-contains-receiver"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    [
                        InRows("plain", BinarySpanEqualsRows),
                        InRows(
                            "column-to-column",
                            "binary-columns-equals-method",
                            "binary-columns-equals-method-negated"
                        ),
                    ],
                    [
                        QuickErArmComputedInteger,
                        ScopedOut(
                            "value-object",
                            "値オブジェクトのバイナリの値は _05 の AddParameters が SqlParameterValue.Unwrap で外してから素のバイナリの値と同じ口へ渡す（項目 xb4 の value-object と同じ）"
                        ),
                        .. ScopedOutEach(
                            "バイナリの列に値を保つ変換・日付部品・値を変える変換・符号だけの変換は無い",
                            "preserving-conversion",
                            "date-part",
                            "narrowing-cast",
                            "sign-cast"
                        ),
                        ScopedOut(
                            "navigation",
                            "ナビゲーションは翻訳器が翻訳不能として断り、Contains・Equals の分岐に入らない"
                        ),
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "手書きの [Column] のバイナリの列の span の Contains・Equals は、述語の表の図に無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    [
                        InRows(
                            "in",
                            "binary-in-array-span",
                            "binary-in-array-span-with-null",
                            "binary-fixed-in-array-span-short-values"
                        ),
                        InRows("not-in", "binary-not-in-array-span"),
                        InRows(
                            "equals-object",
                            "binary-equals-method-value",
                            "binary-not-equals-method-value",
                            "binary-columns-equals-method"
                        ),
                        InRows("equal", "binary-equals-value"),
                        InRows("not-equal", "binary-not-equals-value"),
                    ],
                    [
                        Out(
                            "equals-method",
                            AcceptAll(
                                "byte[] は型つきの Equals を持たず、x.Bin.Equals(v) は Object.Equals(Object)＝水準 equals-object の形"
                            )
                        ),
                        ScopedOut(
                            "ordering",
                            "バイナリは順序で比べられない（C# の byte[] に < は無い）"
                        ),
                        ScopedOut(
                            "string-match",
                            "文字列一致は文字列の列の比べ方で、バイナリの列に当たらない"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query"),
                    [
                        ScopedOut(
                            "execute-delete",
                            "ExecuteDeleteAsync も Query() と同じ BuildWhereClause〔_05_QueryPipeline.scriban〕で条件を組み、span の Contains・Equals の腕は経路に依らない"
                        ),
                        Out("execute-update", ExecuteUpdateOutOfRange.Within(ValueBindingAll)),
                        Out("save-changes", SaveChangesBindsNoComparison.Within(ValueBindingAll)),
                        Out("query-include", AcceptAll(IncludeKeepsWhereReason)),
                    ]
                ),
                ScopedHandWrittenOnly(
                    "簡易 DSL にバイナリの値は無く、発行器は Contains・Equals のメソッドを書かない"
                ),
                ScopedIrrelevant(
                    "writer",
                    "span の Contains と byte[] の Equals は BCL のメソッドで、利用者の演算子・Equals の上書き・変換を読まない（比較器を渡した Contains は項目 4xt3）"
                ),
                AxisAnswer.Cross(
                    "negation",
                    [
                        InRows("affirmative", "binary-in-array-span", "binary-equals-method-value"),
                        InRows(
                            "negated-nullable",
                            "binary-not-in-array-span",
                            "binary-not-equals-method-value",
                            "binary-columns-equals-method-negated"
                        ),
                    ],
                    [
                        ScopedOut(
                            "negated",
                            "述語の表の図のバイナリの列はどれも NULL 許容で、否定は negated-nullable の行が持つ（NULL にならないバイナリの列の否定は != の補償の同じ腕で、NULL の行が無いだけ）"
                        ),
                        .. ShortCircuitFoldOut(
                            "span の Contains・Equals のメソッドの形",
                            ShortCircuitNullValue
                        ),
                    ]
                ),
                ConfigDefaultsPending(
                    "EF Core 版のバイナリの span の Contains・Equals を構成の既定を変えて流す行が無い"
                ),
                ScopedIrrelevant(
                    "driver",
                    "span の Contains と Equals の腕は、要素と値を == と同じ束縛の口（SQL Server は varbinary・長さを宣言した列は保存したときの値）へ渡し、ドライバごとの腕を持たない（束縛の腕は項目 xb4 が照らす）"
                ),
                AxisAnswer.Range("backend")
            ),
            ScopedBindingAnswerOnly(
                "m6api-a2-ulong-floating",
                "SQLite の QuickER 版の翻訳器が、C# が float・double へ変換して比べる ulong の列（手書きの [Column] のプロパティ）を、ほかの整数の列と同じく CAST(列 AS REAL) で比べる。SQLite は ulong を同じビットの long で保存するので、long の上限を超える値の REAL が負の数になり、C# と違う行を返す（API レビューの指摘 #3）。区切り F-a2 のフェーズ 5 で、浮動小数点の変換の内側が ulong の列なら名指しの NotSupportedException で断るようにした（AsFloatingColumn。符号だけの変換を先に書いた (double)(long)x.Huge は保存した long から変換するので CAST のまま）。確かめた箱は単体の表 table:TranslatorConversions（SqlExpressionTranslatorConversionTests）の行 ulong-column-as-double-ordering-refused-sqlite・ulong-column-as-double-equals-refused-sqlite・ulong-column-as-float-ordering-refused-sqlite・ulong-column-as-double-in-refused-sqlite と対照の long-column-as-double-cast-real（述語の表の図に ulong の列は無いので、述語の表の行では照らさない）",
                AxisAnswer.Cross(
                    "column-type",
                    In("bigint"),
                    [
                        .. ScopedOutEach(
                            "腕は C# が浮動小数点へ変換する整数の列の CLR 型だけを読み、断るのは ulong の列（生成の列に ulong は無く、手書きの [Column] の列＝列の側の形 no-sql-column-type）だけ。ほかの整数の列（int）は bigint の対照の行と同じ CAST の腕で、整数でない列はこの腕に入らない",
                            [.. ColumnTypeLevels.Except(["bigint"]), "floating"]
                        ),
                    ]
                ),
                ScopedIrrelevant(
                    "value-pool",
                    "断るかは列の側の型だけで決まり、比べる値（端の値・null）を読まない"
                ),
                AxisAnswer.Cross(
                    "value-count",
                    In("single", "list"),
                    [
                        ScopedOut(
                            "array",
                            "配列の Contains もリストと同じ IN の腕（TryGetIn から AsFloatingColumn）を通り、列の側の型だけで断る"
                        ),
                    ]
                ),
                ScopedIrrelevant(
                    "value-shape",
                    "断るかは列の側の型だけで決まり、値の書き方を読まない"
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    [],
                    [
                        QuickErArmComputedInteger,
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "ulong の列は手書きの [Column] の列だけで、述語の表と値の束縛の生成の表の図に無い。翻訳器の変換の表の行 ulong-column-as-*-refused-sqlite が断ることを持つが、照らす先に使える表の外"
                            )
                        ),
                        ScopedOut(
                            "sign-cast",
                            "符号だけの変換を先に書いた (double)(long)x.Huge は浮動小数点の変換の内側が long になり、ほかの整数の列と同じ CAST の腕（断らない）"
                        ),
                        ScopedOut(
                            "plain",
                            "生成の列に ulong は無く、ulong の列は手書きの [Column] の列だけ"
                        ),
                        ScopedOut(
                            "value-object",
                            "値オブジェクトの .Value 越しの ulong も、浮動小数点の変換の内側が ulong の式なので同じ IsUnsignedLongOperand で断る（値オブジェクトの順序と等値は項目 m6api-a2-ulong-value-object）"
                        ),
                        .. ScopedOutEach(
                            "ulong の列に値を保つ変換を挟んでから浮動小数点へ変換する形・日付部品・値を変える変換・列どうしは、この腕の入力にならない（値を保つ変換は decimal へで、浮動小数点の変換の内側は ulong のまま同じ腕）",
                            "preserving-conversion",
                            "date-part",
                            "narrowing-cast",
                            "column-to-column"
                        ),
                        ScopedOut(
                            "navigation",
                            "ナビゲーションは翻訳器が翻訳不能として断り、比べ方の腕に入らない"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("ordering", "equal", "in"),
                    [
                        .. ScopedOutEach(
                            "!=・NOT IN も同じ AsFloatingColumn を通り、列の側の型だけで断る",
                            "not-equal",
                            "not-in"
                        ),
                        .. ScopedOutEach(
                            "Equals は浮動小数点へ変換する形を作らず（型の違う Equals(object) は翻訳器が名指しで断る別の腕・項目 4xt4）、文字列一致は整数の列に当たらない",
                            "equals-method",
                            "equals-object",
                            "string-match"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query"),
                    [
                        ScopedOut(
                            "execute-delete",
                            "ExecuteDeleteAsync も Query() と同じ BuildWhereClause〔_05_QueryPipeline.scriban〕で条件を組み、断るかは経路に依らない"
                        ),
                        Out("execute-update", ExecuteUpdateOutOfRange.Within(ValueBindingAll)),
                        Out("save-changes", SaveChangesBindsNoComparison.Within(ValueBindingAll)),
                        Out("query-include", AcceptAll(IncludeKeepsWhereReason)),
                    ]
                ),
                ScopedHandWrittenOnly("簡易 DSL の発行器は図の列だけを書き、図の列に ulong は無い"),
                ScopedIrrelevant(
                    "writer",
                    "断るのは列の型と浮動小数点の変換だけで決まり、利用者の演算子・Equals の上書き・比較器を読まない"
                ),
                ScopedIrrelevant(
                    "negation",
                    "否定・短絡の畳みも、残った比較を同じ AsFloatingColumn で訳すので、断るかは否定に依らない"
                ),
                ConfigDefaultsPending(
                    "EF Core 版は ulong の列の比較を EF Core が翻訳し、この腕を通らないので、構成を変えて流す行が無い"
                ),
                AxisAnswer.Irrelevant(
                    "driver",
                    "断るのは SQL を書く前で、値を束縛せずドライバの性質を読まない",
                    ValueBindingAll
                ),
                AxisAnswer.Range("backend")
            ),
            ScopedBindingAnswerOnly(
                "m6api-a2-ulong-order",
                "SQLite の QuickER 版が、ulong の列（手書きの [Column] のプロパティ）の並び替えを列のまま ORDER BY に書き、SQLite が保存した同じビットの long の順で並べるので、long の上限を超える値が 0 より前に来て C# の順と違う（API レビューの指摘 J5）。区切り F-a2 のフェーズ 5 で、値を保つ変換を通した並びのキーが ulong の列なら、保存した long を 2^63 ずらして符号なしの順にする式（UnsignedOrdering）を書くようにした（ToColumn。計画の (\"col\" < 0), \"col\" の 2 つのキーでなく 1 つの式にしたのは、向きの接尾辞と同じキーの重複の除き方を素の列と同じに保つため）。確かめた箱は単体の表 table:TranslatorConversions の行 ulong-column-order-unsigned-sqlite・ulong-nullable-column-order-unsigned-sqlite・ulong-column-converted-to-decimal-order-unsigned-sqlite・ulong-vo-column-order-unsigned-sqlite（メモリの SQLite で並べた順を C# の OrderBy と比べる）と対照の long-column-order-plain",
                AxisAnswer.Cross(
                    "column-type",
                    In("bigint"),
                    [
                        .. ScopedOutEach(
                            "式を書くかは並びのキーの CLR 型が ulong（値オブジェクトなら中の型）かだけで決まり、ほかの列の型は bigint の対照の行と同じく列のまま",
                            [.. ColumnTypeLevels.Except(["bigint"]), "floating"]
                        ),
                    ]
                ),
                ScopedIrrelevant("value-pool", "並び替えのキーは値を束縛しない"),
                ScopedIrrelevant("value-count", "並び替えのキーは値を持たない"),
                ScopedIrrelevant("value-shape", "並び替えのキーは値を持たない"),
                AxisAnswer.Cross(
                    "column-shape",
                    In("preserving-conversion", "value-object"),
                    [
                        QuickErArmComputedInteger,
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "ulong の列は手書きの [Column] の列だけで、述語の表と値の束縛の生成の表の図に無い。翻訳器の変換の表の行 ulong-column-order-unsigned-sqlite・ulong-nullable-column-order-unsigned-sqlite がメモリの SQLite で並べた順を C# と比べるが、照らす先に使える表の外"
                            )
                        ),
                        ScopedOut(
                            "plain",
                            "生成の列に ulong は無く、ulong の列は手書きの [Column] の列だけ"
                        ),
                        ScopedOut(
                            "sign-cast",
                            "(long)x.Huge は保存した long そのもので、C# の順も long の順なので式を付けない（ComparedIntegerRange が値を変える変換で止まる）"
                        ),
                        .. ScopedOutEach(
                            "日付部品・値を変える変換は ulong の列の並びのキーにならず（値を変える変換の列は TryColumnName が断る）、列どうしとナビゲーションは並びのキーの形でない",
                            "date-part",
                            "narrowing-cast",
                            "column-to-column",
                            "navigation"
                        ),
                    ]
                ),
                ScopedIrrelevant(
                    "comparison",
                    "並び替えのキーは比べ方を持たず、式は ORDER BY の 1 つのキーとして書く"
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query"),
                    [
                        ScopedOut("execute-delete", "ExecuteDeleteAsync は並びを持たない"),
                        ScopedOut(
                            "query-include",
                            "SQLite の Include のある取得も同じ BuildOrderings から ToColumn で並びを書く（別名で修飾する多重定義は SQL Server だけ）"
                        ),
                        Out("execute-update", ExecuteUpdateOutOfRange.Within(ValueBindingAll)),
                        Out("save-changes", SaveChangesBindsNoComparison.Within(ValueBindingAll)),
                    ]
                ),
                ScopedHandWrittenOnly("簡易 DSL の並びは図の列だけを書き、図の列に ulong は無い"),
                ScopedIrrelevant(
                    "writer",
                    "式を書くかは並びのキーの型だけで決まり、利用者の演算子・比較器を読まない（比較器を渡した OrderBy は並びのキーの形でない）"
                ),
                ScopedIrrelevant("negation", "並び替えのキーは条件を持たない"),
                ConfigDefaultsPending(
                    "EF Core 版は ulong の列の並びを EF Core が翻訳し、この腕を通らないので、構成を変えて流す行が無い"
                ),
                AxisAnswer.Irrelevant(
                    "driver",
                    "並びのキーは SQL の式で、値を束縛せずドライバの性質を読まない",
                    ValueBindingAll
                ),
                AxisAnswer.Range("backend")
            ),
            ScopedBindingAnswerOnly(
                "m6api-a2-ulong-value-object",
                "SQLite の QuickER 版の翻訳器が、中の型が ulong の値オブジェクトの列を ulong の列として扱わず、順序比較を断らずに同じビットの long の順で比べ（long の上限を超える値が 0 より前）、等値・IN の値を同じビットの long へ直さずに値オブジェクトのまま束縛する（API レビューの指摘 3'・4'）。区切り F-a2 のフェーズ 5 で、比べる整数の範囲（ComparedIntegerRange）を値オブジェクトなら中の型（ValueObjectValueType）から求めるようにして、ulong の列と同じく順序比較を名指しで断り、等値・IN を同じビットの long で束縛するようにした（中の型が int の値オブジェクトは直す前と同じ）。確かめた箱は単体の表 table:TranslatorConversions の行 ulong-vo-column-ordering-refused-sqlite・ulong-vo-column-equals-same-bits-sqlite・ulong-vo-column-in-same-bits-sqlite と対照の int-vo-column-equals-keeps-value-object（値オブジェクトの並びは項目 m6api-a2-ulong-order）",
                AxisAnswer.Cross(
                    "column-type",
                    In("int"),
                    [
                        .. ScopedOutEach(
                            "範囲を求めるのは中の型が整数の値オブジェクトだけで、断る・同じビットの long にするのは中の型が ulong のとき。中の型が long の範囲に入る整数（bigint）は int の対照の行と同じ腕で、整数でない中の型は範囲が無く直す前と同じ",
                            [.. ColumnTypeLevels.Except(["int"]), "floating"]
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    In("range-edge"),
                    [
                        .. ScopedOutEach(
                            "同じビットの long にするのは long の上限を超える ulong の値だけで（BoundIntegerOfRange）、ほかの値の端はこの腕に入らない（順序比較は値に依らず断る）",
                            "null-value",
                            "datetime-kind",
                            "time-of-day",
                            "off-step",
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
                    In("single", "list"),
                    [
                        ScopedOut(
                            "array",
                            "配列の Contains もリストと同じ IN の腕（要素ごとの ComparedIntegerRange と BoundIntegerOfRange）を通る"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    In("method-call", "captured"),
                    [
                        QuickErArmJsonCollection,
                        .. ScopedOutEach(
                            "腕は評価した後の値オブジェクトの中の数（ComparedNumber が外す）だけを読み、値の書き方を読まない",
                            "constant",
                            "lambda",
                            "narrowing-cast",
                            "implicit-char"
                        ),
                        .. ScopedOutEach(
                            "ImmutableArray・比較器を持つ集合・要素の型が object の並び・利用者の型の受け手は、別の受け手の腕（項目 ha3・4xt3・4xt5・tl2）",
                            "immutable-array",
                            "comparer-set",
                            "boxed",
                            "user-contains-receiver"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    In("value-object"),
                    [
                        QuickErArmComputedInteger,
                        .. ScopedOutEach(
                            "値オブジェクトの中の型を読むのは値オブジェクトの列だけで、ほかの列の形は直す前と同じ腕（ulong の列そのものは項目 m6api-a2-ulong-floating・xt4 の行）",
                            "plain",
                            "preserving-conversion",
                            "date-part",
                            "narrowing-cast",
                            "sign-cast",
                            "column-to-column",
                            "navigation",
                            "no-sql-column-type"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    In("ordering", "equal", "in"),
                    [
                        .. ScopedOutEach(
                            "!=・NOT IN も同じ ComparedIntegerRange と BoundIntegerOfRange を通る",
                            "not-equal",
                            "not-in"
                        ),
                        .. ScopedOutEach(
                            "値オブジェクトの Equals は == として訳され（EqualsAsComparison）、同じ等値の腕を通る。文字列一致は整数の値オブジェクトに当たらない",
                            "equals-method",
                            "equals-object",
                            "string-match"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    In("query"),
                    [
                        ScopedOut(
                            "execute-delete",
                            "ExecuteDeleteAsync も Query() と同じ BuildWhereClause〔_05_QueryPipeline.scriban〕で条件を組み、腕は経路に依らない"
                        ),
                        Out("execute-update", ExecuteUpdateOutOfRange.Within(ValueBindingAll)),
                        Out("save-changes", SaveChangesBindsNoComparison.Within(ValueBindingAll)),
                        Out("query-include", AcceptAll(IncludeKeepsWhereReason)),
                    ]
                ),
                ScopedHandWrittenOnly(
                    "生成の値オブジェクトの中の型は図の列の型で、図の列に ulong は無い（中の型が ulong の値オブジェクトは手書きだけ）"
                ),
                ScopedIrrelevant(
                    "writer",
                    "中の型は IValueObject の型引数だけから読み、書き手（生成・手書き）と利用者の演算子を読まない（手書きの演算子・Equals の上書きは翻訳器が名指しで断る別の腕・項目 4xt7・tl1）"
                ),
                ScopedIrrelevant(
                    "negation",
                    "否定・短絡の畳みも残った比較を同じ腕で訳すので、否定に依らない"
                ),
                ConfigDefaultsPending(
                    "EF Core 版は値オブジェクトの列の比較を EF Core が翻訳し、この腕を通らないので、構成を変えて流す行が無い"
                ),
                AxisAnswer.Irrelevant(
                    "driver",
                    "腕は SQL を書く前に断るか束縛する値を決め、項目の分岐は SQLite の QuickER 版だけで、ドライバは Microsoft.Data.Sqlite の 1 つに決まる",
                    ValueBindingAll
                ),
                AxisAnswer.Range("backend")
            ),
            ScopedBindingAnswerOnly(
                "m6api-a2-decimal-column-ulong-value",
                "SQLite の QuickER 版が、decimal の列（money・decimal の列）と比べる long の上限を超える ulong の値を、列の名前つきで束縛するとき（EntitySaveMetadata.AddQueryParameter）に、値が long に入らないとして断る。C# は値を decimal へ変換して比べるので、断らずに答えられる（API レビューの指摘 #4）。区切り F-a2 のフェーズ 5 で、列が decimal（NULL 許容と値オブジェクトの中の型を含む）なら値を decimal にして列の口で束縛するようにした（IsDecimalColumn。ほかの列と列の無い呼び出しは今どおり断る）。確かめた箱は述語の表の行 decimal-column-ulong-value-*（QuickER 版の SQL Server・SQLite とインメモリと EF Core 版の 5 方言）と、単体の表 table:TranslatorConversions の行 bind-ulong-beyond-long-decimal-column-sqlite・bind-ulong-beyond-long-decimal-value-object-column-sqlite と対照の bind-ulong-beyond-long-int-column-refused-sqlite。decimal の TEXT を列の数の型で読むので、2^64 の近くの値の比べ方は REAL の精度まで（docs の既知の割り切り）。EF Core 版の PostgreSQL は C# と一致しない：money の列と比べる値を money で送り、値が money の範囲（±92,233,720,368,547,758.07）の外なら Npgsql が束縛の時点で OverflowException を投げる（違う行は返さない）。3 行とも範囲の外の値なので、派生の Known に理由 MoneyOutOfRange で載せた（docs/code-generation-queries.ja.md「大文字小文字・空白・日付部品」の money の既知の割り切り）",
                AxisAnswer.Cross(
                    "column-type",
                    [InRows("money", DecimalColumnUlongValueRows)],
                    [
                        ScopedOut(
                            "decimal",
                            "decimal の列も CLR 型は decimal で、money の列と同じ IsDecimalColumn の腕"
                        ),
                        .. ScopedOutEach(
                            "整数の列と比べる ulong の値は翻訳器が同じビットの long へ直してから束縛するのでこの口に ulong のまま届かず（直接の呼び出しは単体の表の対照の行のとおり断る）、浮動小数点の列と比べる値は C# が double・float へ変換して束縛する。ほかの列は C# で ulong と比べられない",
                            [.. ColumnTypeLevels.Except(["decimal", "money"]), "floating"]
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    [InRows("range-edge", DecimalColumnUlongValueRows)],
                    [
                        .. ScopedOutEach(
                            "腕に入るのは long の上限を超える ulong の値だけで、ほかの値は直す前と同じ列の口で束縛する",
                            "null-value",
                            "datetime-kind",
                            "time-of-day",
                            "off-step",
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
                    [InRows("single", DecimalColumnUlongValueRows)],
                    [
                        .. ScopedOutEach(
                            "C# は decimal の列を ulong の並びの Contains で比べられない（要素の型が decimal の並びの値は decimal で、この腕に入らない）",
                            "list",
                            "array"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    [InRows("captured", DecimalColumnUlongValueRows)],
                    [
                        QuickErArmJsonCollection,
                        .. ScopedOutEach(
                            "腕は束縛する値の型（ulong）と列のプロパティの型だけを読み、値の書き方を読まない",
                            "constant",
                            "method-call",
                            "lambda",
                            "narrowing-cast",
                            "implicit-char"
                        ),
                        .. ScopedOutEach(
                            "コレクションの受け手は単一の値の比較でない",
                            "immutable-array",
                            "comparer-set",
                            "boxed",
                            "user-contains-receiver"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    [InRows("plain", DecimalColumnUlongValueRows), .. In("value-object")],
                    [
                        QuickErArmComputedInteger,
                        .. ScopedOutEach(
                            "decimal の列に値を保つ変換・日付部品・値を変える変換・符号だけの変換を書いた形は、比べる相手が decimal の列でなくなるか翻訳器が断る",
                            "preserving-conversion",
                            "date-part",
                            "narrowing-cast",
                            "sign-cast"
                        ),
                        .. ScopedOutEach(
                            "列どうしは値を束縛せず、ナビゲーションは翻訳器が翻訳不能として断る",
                            "column-to-column",
                            "navigation"
                        ),
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "手書きの [Column] の decimal の列と ulong の値の比較は、述語の表の図に無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    [
                        InRows("equal", "decimal-column-ulong-value-equals-max"),
                        InRows("not-equal", "decimal-column-ulong-value-not-equals-max"),
                        InRows("ordering", "decimal-column-ulong-value-less-sign-boundary"),
                    ],
                    [
                        .. ScopedOutEach(
                            "ulong の並びの Contains は decimal の列で書けない（value-count の list・array と同じ）",
                            "in",
                            "not-in"
                        ),
                        .. ScopedOutEach(
                            "decimal の Equals は == として訳され（EqualsAsComparison）、同じ束縛の口を通る。文字列一致は decimal の列に当たらない",
                            "equals-method",
                            "equals-object",
                            "string-match"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    [InRows("query", DecimalColumnUlongValueRows)],
                    [
                        ScopedOut(
                            "execute-delete",
                            "ExecuteDeleteAsync も Query() と同じ BuildWhereClause〔_05_QueryPipeline.scriban〕と同じ束縛の口を通る"
                        ),
                        Out("execute-update", ExecuteUpdateOutOfRange.Within(ValueBindingAll)),
                        Out("save-changes", SaveChangesBindsNoComparison.Within(ValueBindingAll)),
                        Out("query-include", AcceptAll(IncludeKeepsWhereReason)),
                    ]
                ),
                ScopedHandWrittenOnly(
                    "簡易 DSL の発行器は比べる値を列の型（decimal）で書き、ulong の値を書かない"
                ),
                ScopedIrrelevant(
                    "writer",
                    "腕は束縛する値と列のプロパティの型だけを読み、利用者の演算子・Equals の上書き・比較器を読まない"
                ),
                AxisAnswer.Cross(
                    "negation",
                    [
                        InRows(
                            "affirmative",
                            "decimal-column-ulong-value-equals-max",
                            "decimal-column-ulong-value-less-sign-boundary"
                        ),
                        InRows("negated-nullable", "decimal-column-ulong-value-not-equals-max"),
                    ],
                    [
                        ScopedOut(
                            "negated",
                            "述語の表の図の money の列は NULL 許容で、否定は negated-nullable の行が持つ（NULL にならない列の否定は同じ束縛の口で、NULL の行が無いだけ）"
                        ),
                        .. ShortCircuitFoldOut(
                            "decimal の列と ulong の値の比較",
                            ShortCircuitNullValue
                        ),
                    ]
                ),
                ConfigDefaultsPending(
                    "EF Core 版は decimal の列と ulong の値の比較を EF Core が翻訳し、この腕を通らないので、構成を変えて流す行が無い"
                ),
                AxisAnswer.Irrelevant(
                    "driver",
                    "項目の分岐は SQLite の QuickER 版の束縛だけにあり、ドライバは Microsoft.Data.Sqlite の 1 つに決まる",
                    ValueBindingAll
                ),
                AxisAnswer.Range("backend")
            ),
            ScopedBindingAnswerOnly(
                "m6api-a2-efcore-culture-comparison",
                "EF Core 版の MySQL が、カルチャの StringComparison（CurrentCulture・InvariantCulture とその IgnoreCase）を渡した string.Equals を列の照合順序の比較として訳し、ソフトハイフン・合成済みと分解した文字でカルチャの答えと割れる（API レビューの指摘 J3）。ほかの 4 方言は翻訳できない式として断っていた。区切り F-a2 のフェーズ 6 で、生成の実行器の ApplyPredicates（Query()・ExecuteDeleteAsync・Include のある取得が通る）の先頭で CultureStringComparisonRefusal.Check が、行に依らないカルチャの比べ方を渡した string のメソッド（Equals・Contains・StartsWith・EndsWith・IndexOf・string.Compare）を比べ方を名指しした InvalidOperationException で断るようにした（比べ方の定数も捕捉した変数も評価して読む）。確かめた箱は述語の表の行 string-equals-*-culture-*（項目 4xt4 の札の行）・string-match-*-culture-*・string-match-contains-current-culture-captured-comparison（EF Core 版の 5 方言は断りの文で、QuickER 版の SQL Server・SQLite は翻訳器の断りで、インメモリは C# の答えで照らす）。並びのキー（OrderBy のキーの中のカルチャの比べ方）は Check を通らず、QuickErDbContext の ExecuteUpdate と直接の LINQ は生成の実行器を通らないので断らない（docs の EF Core 版の Known limitation）",
                AxisAnswer.Cross(
                    "column-type",
                    [InRows("string", CultureComparisonRows)],
                    [
                        .. ScopedOutEach(
                            "StringComparison を受ける string のメソッドは文字列の列にしか書けない",
                            [.. ColumnTypeLevels.Except(["string"]), "floating"]
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-pool",
                    [InRows("non-ascii", CultureComparisonRows)],
                    [
                        .. ScopedOutEach(
                            "断りは比べ方の引数だけを読み、比べる値・列の値を読まない（シードの組のソフトハイフン・分解した文字はカルチャの答えが序数と割れることを見せるためのもの）",
                            "null-value",
                            "datetime-kind",
                            "time-of-day",
                            "off-step",
                            "range-edge",
                            "fraction",
                            "integral-decimal",
                            "changed-by-cast",
                            "bool",
                            "beyond-single-precision"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-count",
                    [InRows("single", CultureComparisonRows)],
                    [
                        .. ScopedOutEach(
                            "StringComparison を受ける string のメソッドは単一の値と比べ、並びの Contains に比べ方の引数は無い",
                            "list",
                            "array"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "value-shape",
                    [
                        InRows("constant", CultureMatchValueRows),
                        InRows(
                            "captured",
                            "string-match-contains-current-culture-captured-comparison"
                        ),
                    ],
                    [
                        QuickErArmJsonCollection,
                        .. ScopedOutEach(
                            "断りは比べ方の引数が行に依らないかと、その値（定数か評価した値）だけを読み、比べる値の書き方を読まない",
                            "method-call",
                            "lambda",
                            "narrowing-cast",
                            "implicit-char"
                        ),
                        .. ScopedOutEach(
                            "コレクションの受け手は比べ方の引数を持たない",
                            "immutable-array",
                            "comparer-set",
                            "boxed",
                            "user-contains-receiver"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "column-shape",
                    [
                        InRows("plain", CultureMatchValueRows),
                        InRows("column-to-column", CultureMatchColumnRows),
                    ],
                    [
                        QuickErArmComputedInteger,
                        .. ScopedOutEach(
                            "断りは string のメソッドの比べ方の引数だけを読み、受け手の列の形を読まない（値オブジェクトの列の文字列一致は ValueObjectStringMatch の LIKE の対応付けで、StringComparison を受けない）",
                            "value-object",
                            "preserving-conversion",
                            "date-part",
                            "narrowing-cast",
                            "sign-cast",
                            "navigation"
                        ),
                        Out(
                            "no-sql-column-type",
                            LevelReason.Pending(
                                NoSqlColumnTypeTriggerSlice,
                                "手書きの [Column] の文字列の列にカルチャの比べ方を渡した形は、述語の表の図に無い"
                            )
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "comparison",
                    [
                        InRows("string-match", CultureMatchValueRows),
                        InRows("equals-method", CultureEqualsRows),
                    ],
                    [
                        .. ScopedOutEach(
                            "== ・ != ・順序の演算子・Contains の IN と Equals(object) は StringComparison を受けない",
                            "equal",
                            "not-equal",
                            "ordering",
                            "in",
                            "not-in",
                            "equals-object"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "query-path",
                    [InRows("query", CultureComparisonRows)],
                    [
                        ScopedOut(
                            "execute-delete",
                            "ExecuteDeleteAsync の条件も Query() と同じ ApplyPredicates を通り、同じ Check で断る"
                        ),
                        Out(
                            "execute-update",
                            LevelReason.Pending(
                                EfCoreTriggerSlice,
                                "QuickErDbContext の ExecuteUpdate の WHERE は生成の実行器の ApplyPredicates を通らず、カルチャの比べ方を断らずに EF Core の翻訳へ渡す（MySQL は照合順序で比べる。docs の EF Core 版の Known limitation）"
                            )
                        ),
                        Out("save-changes", SaveChangesBindsNoComparison.Within(ValueBindingAll)),
                        ScopedOut(
                            "query-include",
                            "Include のある取得の条件も同じ ApplyPredicates を通り、同じ Check で断る"
                        ),
                    ]
                ),
                ScopedHandWrittenOnly(
                    "簡易 DSL の発行器は文字列一致を StringComparison なしの Contains・StartsWith・EndsWith で書き、比べ方の引数を書かない（src/QuickER.CodeGen.CSharp/Queries/QueryConditionCSharpEmitter.cs に StringComparison の出力が無い）"
                ),
                AxisAnswer.Cross(
                    "writer",
                    [InRows("string-comparison-argument", CultureComparisonRows)],
                    [
                        .. ScopedOutEach(
                            "断りは string のメソッドの比べ方の引数だけを読み、生成の値オブジェクト・利用者の partial・演算子・Equals の上書き・変換の演算子・比較器を読まない",
                            "generated",
                            "user-partial",
                            "base-operator",
                            "equals-override",
                            "conversion-operator",
                            "comparer"
                        ),
                    ]
                ),
                AxisAnswer.Cross(
                    "negation",
                    [
                        InRows("affirmative", CultureMatchValueRows),
                        InRows(
                            "negated-nullable",
                            "string-equals-current-culture-negated-soft-hyphen",
                            "string-equals-invariant-culture-negated-soft-hyphen",
                            "string-equals-current-culture-ignore-case-negated-soft-hyphen",
                            "string-equals-invariant-culture-ignore-case-negated-soft-hyphen"
                        ),
                    ],
                    [
                        ScopedOut(
                            "negated",
                            "Check は述語の木の全部の string のメソッドを訪ねるので否定の中でも断る。述語の表の名前の列は NULL 許容で、否定は negated-nullable の行が持つ"
                        ),
                        .. ShortCircuitFoldOut(
                            "カルチャの比べ方を渡した string のメソッド",
                            ShortCircuitNullValue
                        ),
                    ]
                ),
                ConfigDefaultsPending(
                    "EF Core 版の断りは EF Core の構成を読まずに式木を見るが、構成を変えて流す行が無い"
                ),
                AxisAnswer.Irrelevant(
                    "driver",
                    "断りは SQL を組む前に式木だけを見て、ドライバの性質を読まない",
                    ValueBindingAll
                ),
                AxisAnswer.Range("backend")
            ),
        ];

    /// <summary>項目 m6api-a2-efcore-culture-comparison が照らす、値と比べる文字列一致の行（カルチャの比べ方 4 つ）</summary>
    private static string[] CultureMatchValueRows =>
        [
            .. CultureMatchMethods.SelectMany(method =>
                CultureComparisonNames.Select(comparison =>
                    $"string-match-{method}-{comparison}-value"
                )
            ),
        ];

    /// <summary>項目 m6api-a2-efcore-culture-comparison が照らす、列どうしの文字列一致の行</summary>
    private static string[] CultureMatchColumnRows =>
        [
            .. CultureMatchMethods.SelectMany(method =>
                CultureComparisonNames.Select(comparison =>
                    $"string-match-{method}-{comparison}-column"
                )
            ),
        ];

    /// <summary>項目 m6api-a2-efcore-culture-comparison が照らす、カルチャの比べ方の Equals の行（項目 4xt4 の札の行）</summary>
    private static string[] CultureEqualsRows =>
        [
            "string-equals-current-culture-soft-hyphen",
            "string-equals-current-culture-decomposed",
            "string-equals-invariant-culture-soft-hyphen",
            "string-equals-invariant-culture-decomposed",
            "string-equals-current-culture-ignore-case-soft-hyphen",
            "string-equals-current-culture-ignore-case-decomposed",
            "string-equals-invariant-culture-ignore-case-soft-hyphen",
            "string-equals-invariant-culture-ignore-case-decomposed",
        ];

    /// <summary>項目 m6api-a2-efcore-culture-comparison が照らす行の全部</summary>
    private static string[] CultureComparisonRows =>
        [
            .. CultureMatchValueRows,
            .. CultureMatchColumnRows,
            .. CultureEqualsRows,
            "string-match-contains-current-culture-captured-comparison",
        ];

    /// <summary>述語の表の文字列一致の行のメソッドの名前</summary>
    private static string[] CultureMatchMethods =>
        ["contains", "starts-with", "ends-with", "index-of", "compare"];

    /// <summary>述語の表のカルチャの比べ方の名前</summary>
    private static string[] CultureComparisonNames =>
        [
            "current-culture",
            "invariant-culture",
            "current-culture-ignore-case",
            "invariant-culture-ignore-case",
        ];

    /// <summary>項目 m6api-a2-decimal-column-ulong-value が照らす述語の表の行</summary>
    private static string[] DecimalColumnUlongValueRows =>
        [
            "decimal-column-ulong-value-equals-max",
            "decimal-column-ulong-value-not-equals-max",
            "decimal-column-ulong-value-less-sign-boundary",
        ];

    /// <summary>項目 m6api-a2-equals-null-sensitive が照らす述語の表の行（NULL 許容の decimal の受け手）</summary>
    private static string[] EqualsNullDecimalRows =>
        [
            "equals-method-nullable-null",
            "equals-method-nullable-negated-null",
            "equals-method-nullable-null-variable",
            "equals-method-nullable-negated-null-variable",
        ];

    /// <summary>項目 m6api-a2-equals-null-sensitive が照らす述語の表の行（NULL にならない int の受け手）</summary>
    private static string[] EqualsNullIntRows =>
        [
            "equals-method-int-null",
            "equals-method-int-negated-null",
            "equals-method-widened-key-negated-null",
        ];

    /// <summary>項目 m6api-a2-equals-null-sensitive が照らす述語の表の行（文字列の受け手と静的な 2 引数）</summary>
    private static string[] EqualsNullStringRows =>
        [
            "equals-method-string-null-variable",
            "equals-method-string-negated-null-variable",
            "equals-method-string-negated-null",
            "static-equals-null-variable",
            "static-equals-negated-null-variable",
        ];

    /// <summary>項目 m6api-a2-equals-null-sensitive が照らす述語の表の行（値オブジェクトの受け手）</summary>
    private static string[] EqualsNullValueObjectRows =>
        ["vo-ratio-equals-method-null", "vo-ratio-equals-method-negated-null"];

    /// <summary>項目 m6api-a2-binary-span-equals が照らす述語の表の行</summary>
    private static string[] BinarySpanEqualsRows =>
        [
            "binary-in-array-span",
            "binary-in-array-span-with-null",
            "binary-not-in-array-span",
            "binary-fixed-in-array-span-short-values",
            "binary-in-array-span-zero-excess-values",
            "binary-equals-method-value",
            "binary-not-equals-method-value",
            "binary-fixed-equals-method-short-value",
            "binary-equals-method-zero-excess-value",
            "binary-value-equals-method-column",
        ];

    /// <summary>項目 m7-qf1-value-only-span が照らす述語の表の行</summary>
    private static string[] ValueOnlySpanRows =>
        [
            "value-only-array-contains-and",
            "value-only-array-contains-or",
            "value-only-array-contains-not",
            "value-only-array-contains-conditional",
            "value-only-list-contains-and",
        ];

    /// <summary>項目 m6api-a2-value-only-string-reference が照らす述語の表の行</summary>
    private static string[] ValueOnlyStringReferenceRows =>
        [
            "value-only-string-equals-boxed-other-instance",
            "value-only-string-equals-boxed-same-instance",
            "value-only-string-equals-boxed-int",
            "value-only-boxed-other-instance-equals-string",
        ];

    /// <summary>項目 m6-string-match-guard が照らす述語の表の行（札 m6-string-match-guard の 23 行）</summary>
    private static string[] StringMatchGuardRows =>
        [
            "string-match-guard-contains-column-left-and-not-null-null",
            "string-match-guard-contains-column-left-and-not-null-value",
            "string-match-guard-contains-column-left-or-null-null",
            "string-match-guard-contains-column-left-or-null-value",
            "string-match-guard-contains-or-null-left-null",
            "string-match-guard-starts-with-or-null-left-null",
            "string-match-guard-ends-with-or-null-left-null",
            "string-match-guard-contains-or-null-left-value",
            "string-match-guard-contains-or-null-right-value",
            "string-match-guard-contains-and-not-null-null",
            "string-match-guard-contains-and-not-null-value",
            "string-match-guard-contains-left-associative-and-null",
            "string-match-guard-contains-left-associative-and-value",
            "string-match-guard-contains-is-null-or-empty-null",
            "string-match-guard-contains-left-associative-or-null",
            "string-match-guard-contains-left-associative-or-value",
            "string-match-guard-contains-negated-and-not-null-null",
            "string-match-guard-contains-negated-and-not-null-value",
            "string-match-guard-contains-ordinal-or-null-left-null",
            "string-match-guard-contains-ordinal-or-null-left-value",
            "string-match-guard-contains-conditional-false-branch-null",
            "string-match-guard-contains-conditional-true-branch-null",
            "string-match-guard-contains-conditional-false-branch-value",
        ];

    /// <summary>文字列の値オブジェクトの列の生成の Contains（IStringMatchValueObject の写像の先）へ null なら絞らない書き方で値を渡す述語の表の行（札 m6-string-match-guard）</summary>
    private static string[] ValueObjectStringMatchGuardRows =>
        [
            "vo-string-match-guard-contains-or-null-left-null",
            "vo-string-match-guard-contains-or-null-left-value",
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

    /// <summary>
    /// 列の位置を動かす変更の水準を入れない理由（列の名前の集合・表の有無・キーの写し方で判定する腕の項目）
    /// </summary>
    private static IEnumerable<LevelExclusion> PositionShiftChangesOut =>
        OutEach(
            Accept(
                "並べ替えと名前の変更が列の位置を動かすかは、位置で読み書きする物の判定（項目 m5-pc1）の腕。この項目の腕は列の名前の集合・表の有無・キーの写し方で決まり、名前の変更は列の削除と追加の水準と同じ道を通る（並べ替えだけの変更は判定器へ渡らない＝PlanFacts.IsColumnNameSetChange）"
            ),
            "reorder-columns",
            "rename-middle-column",
            "rename-last-column"
        );

    /// <summary>読み方の軸の答え：名前で読むか位置で読み書きするかで分岐しない項目</summary>
    private static AxisAnswer ReferenceFormIrrelevant =>
        AxisAnswer.Irrelevant(
            "reference-form",
            "この項目の腕は、依存の物が読めなくなる・発火できなくなる・作れなくなるか（または原文・作り直しを止める物）を判定し、依存の物が列を名前で読み書きするか位置で読み書きするかで分岐しない（位置の判定は項目 m5-pc1）"
        );

    /// <summary>読み方の軸の答え：3 つの読み方のどれも入れる</summary>
    private static AxisAnswer ReferenceFormAll =>
        AxisAnswer.Cross(
            "reference-form",
            In("by-name", "positional-read", "positional-write"),
            []
        );

    /// <summary>DB に前から在る問題の軸の答え：前から在る問題で分岐しない項目</summary>
    private static AxisAnswer ExistingProblemIrrelevant =>
        AxisAnswer.Irrelevant(
            "existing-problem",
            "この項目の腕は取込・原文・計画の段の判定で、行のデータを読まず外部キーの違反を数えない（計画の段の写しは行を持たない）。前から読めないビュー・発火できないトリガーは判定器と実行器が同期の前後で比べて数えないので、腕の答えは前から在る問題で分岐しない（実行器の外部キーの検査の扱いは項目 m5-xsb3）"
        );

    /// <summary>
    /// 実行器の外部キーの検査の「関係ない」の根拠の範囲（SQLite の判定の領域の起こり得る点の全部＝計画の写し・実行器・取込の接続 × 流す文）
    /// </summary>
    /// <remarks>
    /// 外部キーの検査は実行器の接続でだけ流れ、計画の写しと取込の接続は検査を流さないので、どの点でも検査の腕が軸の水準で分岐しない。
    /// 取込の接続は計画の DDL を流さない（範囲の全体の起こり得ない箱）。
    /// </remarks>
    private static EvidenceScope SqliteExecutorCheckScope => SqliteWholeScope;

    /// <summary>計画の規則の「関係ない」「入れない」の根拠の範囲（SQLite の判定の領域の起こり得る点の全部）</summary>
    /// <remarks>
    /// 計画の規則は取込の事実と選んだ項目だけを読み、どの接続のどの文でも軸の水準で分岐しない。取込の接続は計画の DDL を流さない
    /// （範囲の全体の起こり得ない箱）。
    /// </remarks>
    private static EvidenceScope SqliteWholeScope =>
        EvidenceScope.All(
            ScopeBox.Of(
                ("connection", ["plan-copy", "executor"]),
                ("statement", ["plan-ddl", "catalog-text", "pragma"])
            ),
            ScopeBox.Of(("connection", ["import"]), ("statement", ["catalog-text", "pragma"]))
        );

    /// <summary>SQLite の判定の領域の答えだけの項目（照らす範囲は SQLite だけで、領域の範囲の名前に入れない名前は無い）</summary>
    private static BranchAxisItem SqliteAnswerOnly(
        string id,
        string finding,
        params AxisAnswer[] answers
    ) => AnswerOnly(id, finding, SqliteJudgment, ["sqlite"], [], answers);

    /// <summary>EditModel の領域の「入れない」の根拠の範囲（組み立て × 呼び出し手の全部）</summary>
    /// <remarks>
    /// 受け入れと行の編集の分岐は EditModel の状態と組み立ての記録だけを読み、表示用・保存用のどちらの組み立てか、
    /// データバインディングか利用者のコードかで分岐しない。
    /// </remarks>
    private static EvidenceScope EditModelWholeScope =>
        EvidenceScope.All(
            ScopeBox.Of(
                ("build", ["display-build", "save-build"]),
                ("caller", ["data-binding", "code"])
            )
        );

    /// <summary>EditModel の領域の答えだけの項目（照らす範囲は領域の名前の定数 1 つで、入れない名前は無い）</summary>
    private static BranchAxisItem EditModelAnswerOnly(
        string id,
        string finding,
        params AxisAnswer[] answers
    ) => AnswerOnly(id, finding, EditModel, [EditModelTarget], [], answers);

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
                        DslUnitSlice,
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

    /// <summary>条件の出どころの答え：手で書いた LINQ だけが分岐に入る形を書ける（入れない理由の根拠の範囲は値の束縛の全体）</summary>
    /// <param name="why">発行器がその形を書かない理由</param>
    private static AxisAnswer ScopedHandWrittenOnly(string why) =>
        AxisAnswer.Cross(
            "condition-source",
            In("hand-written-linq"),
            [Out("dsl-emitter", AcceptAll(why))]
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

    /// <summary>
    /// Include のある取得を入れない理由（WHERE は同じ条件で組み、違うのは選択リストと並び替えだけ。並び替えと選択リストの別名の結び付きは
    /// 項目 4xt1）
    /// </summary>
    private static LevelExclusion IncludeKeepsWhere =>
        Out("query-include", Accept(IncludeKeepsWhereReason));

    /// <summary>Include のある取得を入れない理由の文（<see cref="IncludeKeepsWhere"/> と、根拠の範囲を持つ答えが共有する）</summary>
    private const string IncludeKeepsWhereReason =
        "Include のある取得も WHERE は同じ条件で組む（QuickER 版は同じ BuildWhereClause〔_05_QueryPipeline.scriban〕、EF Core 版は Include が結合と選択リストを足すだけで条件と束縛するパラメータを変えず、インメモリは同じ述語を当てる）。違うのは選択リスト（BuildProjection）と並び替え（項目 4xt1）で、比べる値の束縛に当たらない";

    /// <summary>
    /// 根拠の範囲を持つ答えだけの値の束縛の項目（照らす範囲は Remote を除く実装先の全部。Remote を入れない理由は範囲の全体で確かめた主張）
    /// </summary>
    /// <param name="id">項目の Id</param>
    /// <param name="finding">指摘の文</param>
    /// <param name="answers">軸の答え</param>
    private static BranchAxisItem ScopedBindingAnswerOnly(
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
                        )
                        .Within(ValueBindingWholeScope),
                    "tests/QuickER.Tests.Integration/GeneratedRuntime/runtime-matrix.md「`TranslatorParity`」"
                ),
            ],
            answers
        );

    /// <summary>構成の既定の軸の答え：水準を全部作っていないので、区切り「台帳の EF Core の Pending の解除」で構成を作ってから照らす</summary>
    /// <param name="why">EF Core 版で何を流す行が無いか</param>
    private static AxisAnswer ConfigDefaultsPending(string why) =>
        AxisAnswer.Cross(
            "config-default",
            [],
            [
                .. OutEach(
                    LevelReason.Pending(
                        EfCorePendingReleaseSlice,
                        $"{why}（構成の既定の水準は、EF Core の版の既定・パラメータのコレクションの送り方・プールしたファクトリ・データソースを変えた構成を流す実装先がまだ無い）"
                    ),
                    "ef-core-version-default",
                    "collection-expand",
                    "collection-json",
                    "pooled-factory",
                    "data-source"
                ),
            ]
        );

    /// <summary>既定でない比較器を持つ集合の Contains を入れない理由（QuickER 版は List の IN と同じ腕・比較器を見ない形は項目 4xt3）</summary>
    /// <param name="branch">項目の分岐（List の IN の腕で何を決めるか）</param>
    private static LevelExclusion ComparerSetSameInArm(string branch) =>
        Out(
            "comparer-set",
            Accept(
                $"比較器を持つ集合のインスタンスの Contains は TryGetIn が List の IN と同じ BuildInClause へ渡し（_05_QueryPipeline.scriban の TryGetIn）、{branch}は list の水準と同じ腕で決まる（比較器を見ない形は項目 4xt3）"
            )
        );

    /// <summary>要素の型が object の並びの Contains を入れない理由（QuickER 版は List の IN と同じ腕・実行時の型を見ない形は項目 4xt5）</summary>
    /// <param name="branch">項目の分岐（List の IN の腕で何を決めるか）</param>
    private static LevelExclusion BoxedSameInArm(string branch) =>
        Out(
            "boxed",
            Accept(
                $"要素の型が object の並びの Contains も TryGetIn が BuildInClause へ渡し（_05_QueryPipeline.scriban の TryGetIn）、{branch}は要素ごとに list の水準と同じ腕で決まる（要素の実行時の型を見ない形は項目 4xt5）"
            )
        );

    /// <summary>EF Core 版の比較器を持つ集合の割れ（efcore-comparer-set）で入れない比較器の集合</summary>
    /// <param name="branch">項目の分岐</param>
    private static LevelExclusion EfCoreComparerSetPending(string branch) =>
        Out(
            "comparer-set",
            LevelReason.Pending(
                EfCoreTriggerSlice,
                $"範囲の EF Core 版は既定でない比較器を持つ集合の Contains を比較器を見ずに値の IN にする（指摘 efcore-comparer-set）ので、{branch}を比較器の集合で照らす行の答えが割れる（QuickER 版は TryGetIn が List の IN と同じ BuildInClause へ渡す。比較器を見ない形は項目 4xt3）"
            )
        );

    /// <summary>EF Core 版の要素の型が object の並びの割れ（efcore-boxed-elements）で入れない object の並び</summary>
    /// <param name="branch">項目の分岐</param>
    private static LevelExclusion EfCoreBoxedPending(string branch) =>
        Out(
            "boxed",
            LevelReason.Pending(
                EfCoreTriggerSlice,
                $"範囲の EF Core 版は要素の型が object の並びの Contains を要素の実行時の型を見ずに比べる（指摘 efcore-boxed-elements）ので、{branch}を object の並びで照らす行の答えが割れる（QuickER 版は TryGetIn が BuildInClause へ渡す。実行時の型を見ない形は項目 4xt5）"
            )
        );

    /// <summary>照らす範囲の EF Core 版が値オブジェクトの列を流さないので入れない値オブジェクトの列</summary>
    /// <param name="branch">値オブジェクトの列で照らしたい分岐</param>
    private static LevelExclusion EfCoreValueObjectPending(string branch) =>
        Out(
            "value-object",
            LevelReason.Pending(
                EfCoreTriggerSlice,
                $"{branch}。生成の表の水準 value-object は QuickER 版とインメモリだけが流し、照らす範囲の EF Core 版では作らない（作らない形 efcore-value-object-columns・TranslatorParityBindingRows.RunsOn。QuickER 版を先にする方針）"
            )
        );

    /// <summary>入れる水準（項目の側で照らす先を足す）</summary>
    private static LevelInclusion InWith(string level, params LevelTarget[] extra) =>
        new(level, extra);

    /// <summary>入れる水準（項目の側で照らす先に述語の表の行を足す）</summary>
    /// <param name="level">水準の Id</param>
    /// <param name="rows">述語の表の行 Id</param>
    private static LevelInclusion InRows(string level, params string[] rows) =>
        new(level, [.. rows.Select(Predicate)]);

    /// <summary>
    /// 翻訳器の分岐に関係ない答え（範囲は <see cref="TranslatorClaimScope"/>。EF Core 版の利用者のコードと EF Core の構成は覆わない）
    /// </summary>
    /// <param name="axis">軸の Id</param>
    /// <param name="reason">関係ない理由</param>
    private static AxisAnswer ScopedIrrelevant(string axis, string reason) =>
        AxisAnswer.IrrelevantWithin(axis, reason, TranslatorClaimScope);

    /// <summary>
    /// 翻訳器の分岐に入れない水準（確かめた箱は <see cref="TranslatorClaimScope"/> で、EF Core 版の利用者のコードを覆わないので Pending にする）
    /// </summary>
    /// <param name="level">水準の Id</param>
    /// <param name="reason">確かめた箱で入れない理由</param>
    private static LevelExclusion ScopedOut(string level, string reason) =>
        Out(
            level,
            LevelReason.Pending(EfCorePendingReleaseSlice, reason).Within(TranslatorClaimScope)
        );

    /// <summary>同じ理由で入れない水準を並べる（<see cref="ScopedOut"/>）</summary>
    /// <param name="reason">確かめた箱で入れない理由</param>
    /// <param name="levels">水準の Id</param>
    private static IEnumerable<LevelExclusion> ScopedOutEach(
        string reason,
        params string[] levels
    ) => levels.Select(level => ScopedOut(level, reason));

    /// <summary>
    /// null の変数との短絡の左右を入れない（短絡は分岐に依らない共通の畳みで決まり、畳みは札 m6-string-match-guard の行と基底の Fact が固定する）
    /// </summary>
    /// <param name="branch">項目の分岐</param>
    /// <param name="whenOperand">null の変数が分岐の比べる値か受け手のときの、短絡の右の左の項の形</param>
    private static IEnumerable<LevelExclusion> ShortCircuitFoldOut(
        string branch,
        string whenOperand
    ) =>
        [
            ScopedOut(
                "short-circuit-left",
                $"null の変数の判定を || の左に置くと、QuickER 版の SQL Server・SQLite の翻訳器は{branch}を訪ねる前に左の項を共通の畳み（QueryValueEvaluator.TryFoldCondition）で畳み、左で決まれば{branch}を訳さずに 1 = 1 を書き、決まらなければ短絡の無い{branch}と同じ SQL を書く。畳みは分岐に依らず、札 m6-string-match-guard の行（string-match-guard-contains-or-null-left-null・-left-value・-left-associative-or-null ほか）と基底の Fact「論理演算は C# と同じく左から短絡する」が固定する。インメモリは C# の式を評価し、EF Core 版は QuickER 版の翻訳器を通らない"
            ),
            ScopedOut(
                "short-circuit-right",
                $"null の変数の判定を || の右に置くと、QuickER 版の SQL Server・SQLite の翻訳器は左の{branch}を先に訳してから右の項を同じ共通の畳み（QueryValueEvaluator.TryFoldCondition）で畳み、右が真なら全体を 1 = 1、偽なら短絡の無い{branch}と同じ SQL にする（畳んだ定数との OR。行 string-match-guard-contains-or-null-right-value）。{whenOperand}。インメモリは C# の式を評価し、EF Core 版は QuickER 版の翻訳器を通らない"
            ),
        ];

    /// <summary>短絡の右で null の変数が分岐の比べる値のときの形（<see cref="ShortCircuitFoldOut"/>）</summary>
    private const string ShortCircuitNullValue =
        "null の変数が分岐の比べる値なら、左の項は null の値で訳される（その分岐の値のプールの水準 null-value の形）";

    /// <summary>短絡の右で null の変数が Contains の受け手のときの形（<see cref="ShortCircuitFoldOut"/>）</summary>
    private const string ShortCircuitNullReceiver =
        "null の変数が Contains の受け手の集合なら、null の受け手の Contains は C# 自身が投げる（Enumerable.Contains の ArgumentNullException・インスタンスの Contains の NullReferenceException）ので、判定役が C# の例外を比べない述語の表の行にならない";

    /// <summary>短絡の右で分岐が比べる値を持たないときの形（<see cref="ShortCircuitFoldOut"/>）</summary>
    private const string ShortCircuitNoOperand =
        "分岐は比べる値を持たないので、null の変数は分岐と別の変数で、右の項は畳んだ定数との OR だけになる";

    /// <summary>EF Core 版だけのドライバ（Npgsql・Pomelo・ODP.NET）の水準を入れない</summary>
    /// <param name="why">項目の分岐がそのドライバの性質に当たらないか、照らす範囲の外である理由</param>
    private static IEnumerable<LevelExclusion> EfCoreDriversOut(string why) =>
        [
            Out(
                "npgsql",
                LevelReason.Pending(
                    EfCorePendingReleaseSlice,
                    $"{why}（Npgsql の水準が照らすのは 2 つめの文脈の接続の戻し方の行だけで、パラメータの型の推定の性質を流す行はまだ無い）"
                )
            ),
            Out(
                "pomelo",
                LevelReason.Pending(
                    EfCorePendingReleaseSlice,
                    $"{why}（Pomelo の性質の水準はまだ無い）"
                )
            ),
            Out(
                "odp-net",
                LevelReason.Pending(
                    EfCorePendingReleaseSlice,
                    $"{why}（ODP.NET の性質の水準はまだ無い）"
                )
            ),
        ];

    /// <summary>
    /// 後から足した値の形の水準 user-contains-receiver を、項目の持ち分の区切りがまだ答えていない（項目の分岐を自前の Contains の受け手で照らすか未点検）
    /// </summary>
    /// <param name="slice">答える区切り</param>
    private static LevelExclusion UserContainsReceiverUnanswered(string slice) =>
        Out(
            "user-contains-receiver",
            LevelReason.Pending(
                slice,
                "後から足した値の形の水準で、この項目の分岐を自前の Contains を持つ利用者の型の受け手で照らすかをまだ答えていない"
            )
        );

    /// <summary>
    /// 値の形の水準 user-contains-receiver を入れない（自前の Contains を持つ利用者の型の受け手は、項目の分岐へ届く前に受け手の判定で断られる）
    /// </summary>
    /// <param name="branch">項目の分岐（「…の腕」の形）</param>
    private static LevelExclusion UserContainsReceiverRefusedBefore(string branch) =>
        ScopedOut(
            "user-contains-receiver",
            $"自前の Contains を持つ利用者の型の受け手は、QuickER 版の SQL Server・SQLite の翻訳器が受け手の判定（項目 tl2・4xt5）で答える Contains の型か宣言した型を名指しして NotSupportedException で断り（行 contains-receiver-user-collection・user-extension-contains-static・contains-receiver-array-list-overriding-contains ほか）、要素の値を束縛しないので、{branch}に届かない。インメモリは利用者の Contains を C# のまま呼び、翻訳の分岐を持たない。EF Core 版の生成のコードは利用者の型の受け手を書かない"
        );

    /// <summary>構成の既定の軸の照らす先の無い水準の理由（区切り「台帳の EF Core の Pending の解除」が実装先の構成として作る）</summary>
    private static LevelReason ConfigPending(string shape) =>
        LevelReason.Pending(
            EfCorePendingReleaseSlice,
            $"後から足した軸の水準で、{shape}を流す実装先の構成・述語の表の行がまだ無い（翻訳の表は製品の既定の構成だけで流す）"
        );

    /// <summary>ドライバの軸の照らす先の無い水準の理由（ドライバを因子にした表がまだ無い）</summary>
    /// <param name="slice">水準を作る区切り</param>
    /// <param name="driver">ドライバの名前</param>
    private static LevelReason DriverPending(string slice, string driver) =>
        LevelReason.Pending(
            slice,
            $"後から足した軸の水準で、{driver} の接続の性質を読む分岐を名指しする因子・行がまだ無い（翻訳の表の実装先はドライバを水準に持たない）"
        );

    /// <summary>EF Core の領域の照らす先の無い水準（区切り「BackendParity の表を台帳の照らす先にする」が作る）</summary>
    /// <param name="id">水準の Id</param>
    /// <param name="name">水準の名前</param>
    /// <param name="rows">その形を流す BackendParity の行（無ければ無いという事実）</param>
    private static AxisLevel EfCorePending(string id, string name, string rows) =>
        NotCreatedLevel(id, name, BackendParityPending(rows));

    /// <summary>BackendParity の表がまだ台帳の照らす先でないことの理由</summary>
    /// <param name="rows">その形を流す BackendParity の行（無ければ無いという事実）</param>
    private static LevelReason BackendParityPending(string rows) =>
        LevelReason.Pending(
            BackendParityTargetSlice,
            $"実装先どうしの一致の表（BackendParity の生成器の網羅の行・決まった形のシナリオ・SQL Server の own-write のケース）はまだ台帳の照らす先でない。{rows}"
        );

    /// <summary>OpenAPI の領域の照らす先の無い水準（区切り「生成の構成の行を台帳の照らす先にする」が作る）</summary>
    /// <remarks>
    /// <para>
    /// 説明書を通信と照らすのは、生成テキストの行（<c>CodegenCaseTests</c>）と生成コードのランタイムの通信の照合（<c>OpenApiWireCheck</c>）で、
    /// どちらも台帳が照らす表（<c>BoundTables</c>・<c>RowTables</c>）に無い。表に載せると札の対象になり、ほかの区切りの生成テキストの新しい行が
    /// 札を求められるので、載せるかは受け口の区切りで決める。
    /// </para>
    /// </remarks>
    private static AxisLevel OpenApiPending(string id, string name, string shape) =>
        NotCreatedLevel(
            id,
            name,
            LevelReason.Pending(
                CodegenRowsTargetSlice,
                $"OpenAPI の領域は骨組みだけで、{shape}を通信と照らす行（生成テキストの行と通信の照合）が台帳の照らす表に無い"
            )
        );

    /// <summary>OpenAPI の領域の「入れない」の根拠の範囲（説明書の作り方 × サーバーの裏の全部）</summary>
    /// <remarks>
    /// <para>
    /// 名前付きクエリの Scalar の戻りの型は型の名前（<c>ScalarType</c>）が決める素の C# の型で、説明書の作り方とサーバーの裏で変わらない。
    /// </para>
    /// </remarks>
    private static EvidenceScope OpenApiWholeScope =>
        EvidenceScope.All(
            ScopeBox.Of(
                ("document", ["with-transform", "without-transform"]),
                ("server", ["quicker", "ef-core"])
            )
        );

    /// <summary>ナビゲーションの形の領域の照らす先の無い水準（区切り「BackendParity の表を台帳の照らす先にする」が作る）</summary>
    /// <param name="id">水準の Id</param>
    /// <param name="name">水準の名前</param>
    /// <param name="rows">その形を流す BackendParity の行（無ければ無いという事実）</param>
    private static AxisLevel NavigationPending(string id, string name, string rows) =>
        NotCreatedLevel(id, name, BackendParityPending(rows));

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

    /// <summary>値の束縛の全体で確かめた、事実で関係しない理由</summary>
    private static LevelReason AcceptAll(string reason) => Accept(reason).Within(ValueBindingAll);

    /// <summary>値の束縛の全体の成り立つ点の全部（実装先 × 書き手 × 構成から成り立たない組を除く）</summary>
    private static EvidenceScope ValueBindingAll =>
        EvidenceScope.All(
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
            ),
            ScopeBox.Of(
                ("target", ["AdoSqlServer", "AdoSqlite"]),
                ("writer", ["generated", "user-code"]),
                ("config", ["product-default", "driver-connection-option"])
            ),
            ScopeBox.Of(
                ("target", ["InMemory"]),
                ("writer", ["generated", "user-code"]),
                ("config", ["product-default"])
            )
        );

    /// <summary>分岐が QuickER 版の翻訳器・束縛だけにある項目が入れない、1 本のパラメータで送る値のリスト</summary>
    private static LevelExclusion QuickErArmJsonCollection =>
        Out(
            "json-collection",
            AcceptAll(
                "EF.Parameter で 1 本のパラメータにしたリストは EF Core のクエリの形で、生成の QuickER 版とインメモリは EF Core を参照せずその式を受けない。EF Core 版（リモートの EF Core のサーバーを含む）は項目の分岐（QuickER 版の翻訳器・束縛）を通らない"
            )
        );

    /// <summary>分岐が QuickER 版の翻訳器・束縛だけにある項目が入れない、利用者の型の自前の Contains</summary>
    private static LevelExclusion QuickErArmUserContainsReceiver =>
        Out(
            "user-contains-receiver",
            AcceptAll(
                "QuickER 版の翻訳器（リモートの QuickER 版のサーバーを含む）は許可リストの外の受け手の Contains を答える型を名指しして断る（項目 tl2）ので項目の分岐に届かず、インメモリは C# の Contains をそのまま呼び、EF Core 版（リモートの EF Core のサーバーを含む）は項目の分岐を通らない"
            )
        );

    /// <summary>分岐が QuickER 版の翻訳器・束縛だけにある項目が入れない、条件式で作った整数の式</summary>
    private static LevelExclusion QuickErArmComputedInteger =>
        Out(
            "computed-integer",
            AcceptAll(
                "QuickER 版の翻訳器（リモートの QuickER 版のサーバーを含む）は列を読む条件式・算術を翻訳できない式として断る（docs/code-generation-queries.md「Queries (expression tree → SQL)」）ので項目の分岐に届かず、インメモリは C# のまま評価し、EF Core 版（リモートの EF Core のサーバーを含む）は項目の分岐を通らない"
            )
        );

    /// <summary>簡易 DSL の発行器の枝の項目が入れない水準（発行器はその形を書かない）</summary>
    /// <param name="level">水準の Id</param>
    /// <param name="shape">発行器が書かない形</param>
    private static LevelExclusion DslEmitterNeverWrites(string level, string shape) =>
        Out(
            level,
            AcceptAll(
                $"簡易 DSL の発行器は{shape}を書かない（条件は列・リテラル・パラメータと演算子だけを書き、手書きの LINQ は発行器を通らない）ので、項目の分岐（発行器の枝）に届かない"
            )
        );

    /// <summary>利用者の型の受け手の値を list の水準と同じ腕で送る EF Core 版の項目が入れない、利用者の型の自前の Contains</summary>
    /// <param name="branch">項目の分岐</param>
    private static LevelExclusion UserContainsSameListArm(string branch) =>
        Out(
            "user-contains-receiver",
            AcceptAll(
                $"EF Core 版（リモートの EF Core のサーバーを含む）は利用者の型の受け手の値を、自前の Contains を呼ばずに要素を列挙した値のリストとして送るか翻訳できずに断り（述語の表の EF Core 版の CommonKnown）、{branch}は list の水準と同じ腕で決まる。QuickER 版の翻訳器は許可リストの外の受け手として断り（項目 tl2）、インメモリは C# の Contains をそのまま呼ぶ"
            )
        );

    /// <summary>
    /// 照らす範囲に QuickER 版かインメモリを持つ項目が入れない、1 本の JSON のパラメータで送る値の並び（EF Core 版の範囲の腕は別の項目が照らす）
    /// </summary>
    /// <param name="efCoreArm">範囲の EF Core 版の JSON のパラメータを照らす項目と腕</param>
    private static LevelExclusion JsonCollectionOutsideQuickEr(string efCoreArm) =>
        Out(
            "json-collection",
            AcceptAll(
                $"EF.Parameter は EF Core の関数で、範囲の QuickER 版・インメモリのクエリに現れない（作らない形 json-collection-outside-efcore）。{efCoreArm}"
            )
        );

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

    /// <summary>money の列（C# の decimal）と項目の交差の相手の組を後の区切りへ回す（<paramref name="partner"/> は交差の相手の説明）</summary>
    private static LevelExclusion MoneyLater(string partner) =>
        Out(
            "money",
            LevelReason.Pending(
                MoneyColumnSlice,
                $"money の列（C# の decimal）と{partner}の組は網羅の配列に無く、必ず含む行を足して実 DB で確かめるのは後の区切り"
            )
        );

    /// <summary>
    /// 整数の列を decimal へ広げる腕の項目で money の列を入れない（money の列は C# の decimal の列で、SQLite の整数と decimal の比べ方
    /// 〔_05 の IntegralDecimalComparison〕と EF Core 版の書き換えは列の型が整数のときだけ当たる）
    /// </summary>
    private static LevelExclusion MoneyNotIntegral =>
        Out(
            "money",
            Accept(
                "money の列は C# の decimal の列で、整数の列を decimal へ広げる腕（_05 の IntegralDecimalComparison・EF Core 版の書き換え）は列の型が整数のときだけ当たる"
            )
        );

    /// <summary>数の値の分岐で、日時・bool・文字列・バイナリの列を入れない（money は数の列なので、呼ぶ側が項目ごとに答える）</summary>
    private static IEnumerable<LevelExclusion> NonNumericColumns(string why) =>
        new[]
        {
            "date",
            "datetime2",
            "datetime",
            "smalldatetime",
            "time",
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

    /// <summary>結び済み・未修正の項目（指摘のセルの割れを、項目の Id を指摘の名前にした Pending が受ける）</summary>
    private static BranchAxisItem BoundUnfixed(
        string id,
        string finding,
        string area,
        BranchBinding binding,
        string judge,
        string fixedIn,
        params AxisAnswer[] answers
    ) =>
        new(
            id,
            finding,
            area,
            BranchAxisStatus.BoundUnfixed,
            null,
            binding,
            judge,
            answers,
            fixedIn
        );
}
