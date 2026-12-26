using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>機能 × 実装先の行列の機能の名前（<see cref="RuntimeCellAttribute"/> の第 1 引数に書く）</summary>
public static class RuntimeFeatures
{
    public const string CrudParity = nameof(CrudParity);
    public const string Concurrency = nameof(Concurrency);
    public const string EditModelSave = nameof(EditModelSave);
    public const string ConcurrencyVo = nameof(ConcurrencyVo);
    public const string SaveHook = nameof(SaveHook);
    public const string BinaryColumn = nameof(BinaryColumn);
    public const string BinaryColumnEditModel = nameof(BinaryColumnEditModel);
    public const string UniquenessCheck = nameof(UniquenessCheck);
    public const string UniquenessEnforcement = nameof(UniquenessEnforcement);
    public const string ReferenceCheck = nameof(ReferenceCheck);
    public const string IncludeGraph = nameof(IncludeGraph);
    public const string GraphSave = nameof(GraphSave);
    public const string BackendParity = nameof(BackendParity);
    public const string EfCoreExecutionStrategy = nameof(EfCoreExecutionStrategy);
    public const string HeldBackOwnership = nameof(HeldBackOwnership);
    public const string IgnoredWrite = nameof(IgnoredWrite);
    public const string UserTrigger = nameof(UserTrigger);
    public const string IncludeGraphSelfReference = nameof(IncludeGraphSelfReference);
    public const string NamedQuery = nameof(NamedQuery);
    public const string NamedQueryInclude = nameof(NamedQueryInclude);
    public const string NamedQueryOptionalParameter = nameof(NamedQueryOptionalParameter);
    public const string NamedQueryRawSql = nameof(NamedQueryRawSql);
    public const string RawSqlBinding = nameof(RawSqlBinding);
    public const string TranslatorOperator = nameof(TranslatorOperator);
    public const string ValueObjectStringMatch = nameof(ValueObjectStringMatch);
    public const string TranslatorParity = nameof(TranslatorParity);
    public const string SchemaBootstrap = nameof(SchemaBootstrap);
    public const string MultiTarget = nameof(MultiTarget);
    public const string MultiTargetRowVersion = nameof(MultiTargetRowVersion);
    public const string ComputedColumn = nameof(ComputedColumn);
    public const string IdentityColumn = nameof(IdentityColumn);
    public const string ColumnTypeRole = nameof(ColumnTypeRole);
    public const string ConditionRewrite = nameof(ConditionRewrite);
    public const string SyncSupport = nameof(SyncSupport);
    public const string SyncRefresh = nameof(SyncRefresh);
    public const string DialectPortability = nameof(DialectPortability);
    public const string EditModelValidateUniqueness = nameof(EditModelValidateUniqueness);
    public const string EditModelCheckReferences = nameof(EditModelCheckReferences);
    public const string EditModelCollectionUniqueness = nameof(EditModelCollectionUniqueness);
    public const string RemoteContract = nameof(RemoteContract);
    public const string RemoteTransport = nameof(RemoteTransport);
    public const string Connectivity = nameof(Connectivity);
    public const string SqlExecutorInjection = nameof(SqlExecutorInjection);
    public const string ForeignKeyDefault = nameof(ForeignKeyDefault);
    public const string BusyTimeoutDefault = nameof(BusyTimeoutDefault);
    public const string ValueConversion = nameof(ValueConversion);
}

/// <summary>担当でないセルの種類（担当は宣言せず、属性とエンジンの登録から導く）</summary>
public enum RuntimeCellKind
{
    /// <summary>空き：まだ検証していない（直す区切りの名前が必須＝<see cref="RuntimeCellDeclaration.FixedIn"/>）</summary>
    Gap,

    /// <summary>割り切り：意図して検証しない（根拠の docs か CLAUDE.md の見出しが必須＝<see cref="RuntimeCellDeclaration.Basis"/>）</summary>
    Accepted,

    /// <summary>非該当：その組み合わせが原理的に成り立たない</summary>
    NotApplicable,
}

/// <summary>担当でないセルの宣言</summary>
/// <param name="Kind">種類</param>
/// <param name="Reason">理由（具体的に書く）</param>
/// <param name="FixedIn">空きの直す区切り（決まっていなければ <see cref="RuntimeMatrixRows.Trigger"/>）。空き以外は null</param>
/// <param name="Basis">割り切りの根拠（<c>リポジトリの相対パス「見出し」</c>）。割り切り以外は null</param>
public sealed record RuntimeCellDeclaration(
    RuntimeCellKind Kind,
    string Reason,
    string? FixedIn = null,
    string? Basis = null
);

/// <summary>リモートの担当のうち、まだ流していないサーバーの宣言（担当のサーバーに現れたら消す）</summary>
/// <param name="Server">流していないサーバーの裏の実装先</param>
/// <param name="FixedIn">直す区切り</param>
/// <param name="Reason">理由</param>
public sealed record RuntimeMissingServer(RuntimeTarget Server, string FixedIn, string Reason);

/// <summary>機能の行（説明・担当でないセル・リモートの足りないサーバー）</summary>
/// <param name="Feature">機能の名前</param>
/// <param name="Description">機能の説明</param>
/// <param name="Declared">担当でないセルの宣言</param>
/// <param name="MissingServers">リモートの担当のうち、まだ流していないサーバー</param>
public sealed record RuntimeFeatureRow(
    string Feature,
    string Description,
    IReadOnlyDictionary<RuntimeTarget, RuntimeCellDeclaration> Declared,
    IReadOnlyList<RuntimeMissingServer> MissingServers
);

/// <summary>
/// 機能 × 実装先の行列の行の表：機能ごとの説明と、担当でないセル（空き・割り切り・非該当）だけを宣言する
/// </summary>
/// <remarks>
/// 担当は書かない（テストのクラスの <see cref="RuntimeCellAttribute"/> とエンジンの登録 <see cref="RuntimeMatrixEngines"/> から導く）。
/// どの機能 × どの実装先も、担当か宣言のちょうど一方（<c>RuntimeTestMatrixTests</c>）。実装先を足すと全機能のその列が名指しで赤になり、
/// 空きを埋めたら宣言を消す。
/// </remarks>
public static class RuntimeMatrixRows
{
    /// <summary>直す区切りが決まっていない空きの区切りの名前</summary>
    public const string Trigger = "きっかけ待ち";

    private const string EfCoreUntested =
        "この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）";

    private const string EditModelRepositoryCheckUntested =
        "EditModel の照会を流す表（EditModelRepositoryCheckRows）は QuickER 版 SQLite・インメモリ・リモートだけで流す。EditModel の側は実装先に依らない共通のコードで、"
        + "この実装先の Repository の答え（参照の照会・重複チェック）は ReferenceCheck・UniquenessCheck の行が受け持つが、EditModel から呼んだ組は流していない";

    private const string RowVersionOnlyOnSqlServer =
        "rowversion 型は SQL Server だけにあり（src/QuickER.Runtime/CLAUDE.md「rowversion による楽観排他」の既知の制限。docs/code-generation-columns.ja.md「rowversion 列と楽観排他」）、"
        + "PostgreSQL・MySQL・Oracle の図に版の列が生まれないため、版ガードの対象そのものが存在しない";

    private const string QueryNotRemote = "Query() はリモート面に無く、式木は転送されない";

    private const string IncludeNotRemote =
        "Query() はリモート面に無く、Include ツリーは転送されない";

    private const string MultiTargetExcludesEfCore = "マルチターゲットと EF Core は生成時に排他";

    private static readonly RuntimeTarget[] EfCoreAll =
    [
        RuntimeTarget.EfCoreSqlServer,
        RuntimeTarget.EfCoreSqlite,
        RuntimeTarget.EfCorePostgreSql,
        RuntimeTarget.EfCoreMySql,
        RuntimeTarget.EfCoreOracle,
    ];

    private static readonly RuntimeTarget[] EfCoreOthers =
    [
        RuntimeTarget.EfCorePostgreSql,
        RuntimeTarget.EfCoreMySql,
        RuntimeTarget.EfCoreOracle,
    ];

    /// <summary>機能の行（行列の行の並び）</summary>
    public static IReadOnlyList<RuntimeFeatureRow> All { get; } =
    [
        Row(
            RuntimeFeatures.CrudParity,
            "CRUD・グラフ保存・Query() の共通シナリオ（パリティ基底が同一シナリオを各実装へ掛ける）",
            [On(Gap(Trigger, EfCoreUntested), EfCoreOthers)],
            [
                new RuntimeMissingServer(
                    RuntimeTarget.AdoSqlServer,
                    Trigger,
                    "CRUD の照合のシナリオの群（RemoteServiceRuntimeTestsBase）は RemoteServiceFixture（SQLite 方言だけ）に固定で、"
                        + "サーバーが QuickER 版 SQL Server のリモートは実装先どうしの一致の SQL Server の系統（BackendParitySqlServerRuntimeTests）の"
                        + "代替キー・書く列を持たない表・キーと表名の形の系統だけが流す"
                ),
            ]
        ),
        Row(
            RuntimeFeatures.Concurrency,
            "rowversion による楽観排他（版ガード・SaveConflictException の分類）",
            On(
                NotApplicable(
                    "SQLite 単独の図に rowversion 列は生まれない（timestamp は日時の別名へ解決される）ため、"
                        + "版ガードの対象そのものが存在しない。マルチターゲットでの非対称は MultiTargetRowVersion 行が持つ"
                ),
                RuntimeTarget.AdoSqlite,
                RuntimeTarget.EfCoreSqlite
            ),
            On(NotApplicable(RowVersionOnlyOnSqlServer), EfCoreOthers)
        ),
        Row(
            RuntimeFeatures.EditModelSave,
            "EditModel の保存の受け入れ（AcceptSaved＝版・DB とフックが書いた値の読み戻し・フックが飛ばした行・足して消した子）",
            On(
                NotApplicable(
                    "シナリオは rowversion 列の版を読み戻す形で、SQLite 単独の図に rowversion 列は生まれない。"
                        + "読み戻しの処理は実装先に依らない（マッパーの共通部）"
                ),
                RuntimeTarget.AdoSqlite,
                RuntimeTarget.EfCoreSqlite
            ),
            On(NotApplicable(RowVersionOnlyOnSqlServer), EfCoreOthers)
        ),
        Row(
            RuntimeFeatures.ConcurrencyVo,
            "楽観排他 × 値オブジェクト（版プロパティが VO 型になる経路の Wrap/Unwrap）",
            On(
                NotApplicable("Concurrency 行と同じ理由（SQLite 単独図に rowversion 列が無い）"),
                RuntimeTarget.AdoSqlite,
                RuntimeTarget.EfCoreSqlite
            ),
            On(NotApplicable(RowVersionOnlyOnSqlServer), EfCoreOthers)
        ),
        Row(
            RuntimeFeatures.SaveHook,
            "ISaveHook（Before のスキップ・After のトランザクション参加）",
            On(Gap(Trigger, EfCoreUntested), EfCoreOthers)
        ),
        Row(
            RuntimeFeatures.BinaryColumn,
            "無制限バイナリ列の除外・WithUnboundedBinary・Stream アクセサ",
            On(Gap(Trigger, EfCoreUntested), [RuntimeTarget.EfCoreSqlServer, .. EfCoreOthers])
        ),
        Row(
            RuntimeFeatures.BinaryColumnEditModel,
            "無制限バイナリ除外 × 値オブジェクト × EditModel / Mapper の往復（未取得の除外列を素通しする保存）",
            On(
                Gap(
                    Trigger,
                    "EditModel / Mapper は方言に依らない生成物で、SQL Server の側の除外（INSERT は全列・SELECT と UPDATE は縮小列・"
                        + "値を残した更新の断り）の実 DB 検証は BinaryColumn 行（BinaryColumnAdoSqlServerRuntimeTests）が持つ。"
                        + "流すには BinaryVoFixture を SQL Server 方言でも生成する必要がある"
                ),
                RuntimeTarget.AdoSqlServer
            ),
            On(
                NotApplicable(
                    "EF Core は列選択を自身が行うため除外が非適用＝除外列が未取得になる状況が発生しない"
                ),
                EfCoreAll
            ),
            On(
                NotApplicable("EditModel / Mapper はクライアント側の型でリモート面を経由しない"),
                RuntimeTarget.Remote
            )
        ),
        Row(
            RuntimeFeatures.UniquenessCheck,
            "UNIQUE 制約の事前チェック（重複検出・自分自身の除外）",
            On(Gap(Trigger, EfCoreUntested), [RuntimeTarget.EfCoreSqlServer, .. EfCoreOthers])
        ),
        Row(
            RuntimeFeatures.UniquenessEnforcement,
            "書き込み時の UNIQUE 制約強制（インメモリが実 DB の制約の代役を務める。実 DB の実装先は、DB の拒否が呼び出し側へ同じ形で届き何も書かないことを実装先の一致が比べる。論理の一意制約はどの実装先も強制しない）",
            On(
                NotApplicable(
                    "実 DB では制約が DDL の実体として存在し、拒否するのは DB 自身＝生成コードの挙動ではない"
                        + "（SQLite の実装先の拒否の届き方は実装先の一致が比べ、SQL Server 方言の実装先の一致は版の系統だけを持つ）"
                ),
                RuntimeTarget.AdoSqlServer
            ),
            On(Gap(Trigger, EfCoreUntested), [RuntimeTarget.EfCoreSqlServer, .. EfCoreOthers])
        ),
        Row(
            RuntimeFeatures.ReferenceCheck,
            "削除の前の参照の照会（CheckReferencesAsync＝図の外部キーの子の行の有無・削除の動作・複合の外部キーの全列一致・NULL を含む値の外部キーを照会しない・自己参照で自分の行を数えない・拡張点のフックの参照の合流）",
            On(Gap(Trigger, EfCoreUntested), EfCoreOthers)
        ),
        Row(
            RuntimeFeatures.IncludeGraph,
            "グラフ取得糖衣（IncludeGraph＝カスケード閉包の Include ツリー）",
            On(Gap(Trigger, EfCoreUntested), [RuntimeTarget.EfCoreSqlServer, .. EfCoreOthers]),
            On(NotApplicable(IncludeNotRemote), RuntimeTarget.Remote)
        ),
        Row(
            RuntimeFeatures.GraphSave,
            "グラフ保存がカスケードの閉包だけを保存する（親への逆参照を辿らない・削除の根の子孫。グラフ保存の外の印のリレーションを辿らないことは、SQLite の 2 つ・インメモリ・リモートの決まった形のシナリオだけが流し、SQL Server の列の担当は流さない）",
            On(Gap(Trigger, EfCoreUntested), EfCoreOthers)
        ),
        Row(
            RuntimeFeatures.BackendParity,
            "実装先どうしの一致（同じ操作の列を流し、戻り値・保存先・呼び出し側のグラフ・Save フックを QuickER 版と比べる）",
            On(Gap(Trigger, EfCoreUntested), EfCoreOthers)
        ),
        Row(
            RuntimeFeatures.EfCoreExecutionStrategy,
            "再試行する実行戦略のもとで、自前のトランザクションを開く経路（フックありの保存・カスケードの一括削除）を試行ごとに組み直す",
            On(
                NotApplicable("実行戦略は EF Core の機構"),
                RuntimeTarget.AdoSqlServer,
                RuntimeTarget.AdoSqlite,
                RuntimeTarget.InMemory,
                RuntimeTarget.Remote
            ),
            On(Gap(Trigger, EfCoreUntested), [RuntimeTarget.EfCoreSqlServer, .. EfCoreOthers])
        ),
        Row(
            RuntimeFeatures.HeldBackOwnership,
            "保存が後回しの行を書く 2 つめの文脈を共有の接続へ差し替えて戻した後に、同じファクトリが貸し出す文脈の接続が使え、利用者の接続を破棄しない（DB に接続しない）",
            On(
                NotApplicable(
                    "2 つめの文脈は EF Core 版 Repository の部品で、QuickER 版・インメモリは DbContext のファクトリを持たない。"
                        + "リモートのクライアントもファクトリを持たず、サーバーの裏が EF Core 版なら EF Core の列が受け持つ"
                ),
                RuntimeTarget.AdoSqlServer,
                RuntimeTarget.AdoSqlite,
                RuntimeTarget.InMemory,
                RuntimeTarget.Remote
            )
        ),
        Row(
            RuntimeFeatures.IgnoredWrite,
            "版の無い表で競合以外の理由により更新が当たらないときの扱い（行なしとして報告・やり直さない）",
            On(
                NotApplicable(
                    "SQL Server では行を読めるまま UPDATE が 0 行を報告する形を作れない（何も書かない INSTEAD OF UPDATE トリガーでも"
                        + "影響行数は対象の行の数で報告される＝実測 1・行レベルセキュリティの FILTER 述語は同じ利用者の SELECT からも行を隠す）。"
                        + "版の無い表の 0 行は実在を確かめない道で、他者が消した行と同じになる"
                ),
                [RuntimeTarget.AdoSqlServer, RuntimeTarget.EfCoreSqlServer]
            ),
            On(Gap(Trigger, EfCoreUntested), EfCoreOthers),
            On(
                NotApplicable(
                    "インメモリにはトリガー・行レベルセキュリティが無く、文が当たらない状況が生まれない"
                ),
                RuntimeTarget.InMemory
            )
        ),
        Row(
            RuntimeFeatures.UserTrigger,
            "利用者のトリガー（監査・書き換え）のある表への直接の CRUD・グラフ保存・一括挿入と一括削除の戻り値と、トリガーが行ごとに 1 回動くこと",
            On(NotApplicable("インメモリの保存先にはトリガーが無い"), RuntimeTarget.InMemory)
        ),
        Row(
            RuntimeFeatures.IncludeGraphSelfReference,
            "IncludeGraph の edge-skip（自己参照ナビを展開しない）",
            On(Gap(Trigger, EfCoreUntested), [RuntimeTarget.EfCoreSqlServer, .. EfCoreOthers]),
            On(NotApplicable(IncludeNotRemote), RuntimeTarget.Remote)
        ),
        Row(RuntimeFeatures.NamedQuery, "名前付きクエリ（簡易 DSL・射影・手動実装）"),
        Row(
            RuntimeFeatures.NamedQueryInclude,
            "名前付きクエリの一緒に取るナビゲーション（Include）の答え（グラフ保存の外の印のリレーションも辿る。印のリレーションは、SQLite の 2 つ・インメモリ・リモートの決まった形のシナリオだけが流し、SQL Server の列の担当は流さない）と、リモートの応答が親参照を運び除外列を運ばないこと",
            On(Gap(Trigger, EfCoreUntested), [RuntimeTarget.EfCoreSqlServer, .. EfCoreOthers])
        ),
        Row(
            RuntimeFeatures.NamedQueryOptionalParameter,
            "名前付きクエリの省略できるパラメータ（null・空なら項を外す）の答えと、リモートで省いた引数を null と同じに読むこと"
        ),
        Row(
            RuntimeFeatures.NamedQueryRawSql,
            "名前付きクエリの生 SQL 実装（戻り形・パラメータ展開）",
            On(Gap(Trigger, EfCoreUntested), [RuntimeTarget.EfCoreSqlServer, .. EfCoreOthers]),
            On(
                NotApplicable(
                    "生 SQL の実装先を持たないインメモリでは契約宣言のみが生成され、実装は利用者の partial 実装になる"
                        + "（「SQL が与えられていない実装先は手動実装」の統一規則）"
                ),
                RuntimeTarget.InMemory
            )
        ),
        Row(
            RuntimeFeatures.RawSqlBinding,
            "生 SQL の引数の束縛（名前・一覧の展開・null の型）と結果の読み取り（エンティティ・射影・単一値・実行・保存のフックの文脈）",
            On(NotApplicable("インメモリに生 SQL 経路が無い"), RuntimeTarget.InMemory),
            On(NotApplicable("生 SQL はリモート面に無い"), RuntimeTarget.Remote)
        ),
        Row(
            RuntimeFeatures.TranslatorOperator,
            "式木 → SQL 翻訳の演算子分岐（NULL 意味論の補償・bool 列の短縮形）",
            On(
                NotApplicable(
                    "EF Core は式木を Where へ直接渡し、翻訳は EF Core の LINQ プロバイダが行う"
                        + "（SqlExpressionTranslator を通らない）"
                ),
                EfCoreAll
            ),
            On(
                NotApplicable(
                    "インメモリは式木をコンパイルして C# 意味論で評価する（SQL を組み立てない）"
                ),
                RuntimeTarget.InMemory
            ),
            On(NotApplicable(QueryNotRemote), RuntimeTarget.Remote)
        ),
        Row(
            RuntimeFeatures.ValueObjectStringMatch,
            "値オブジェクトの文字列一致（Contains / StartsWith / EndsWith）の判定を、具象の値オブジェクト型から引いた MethodInfo でも同じにする",
            On(Gap(Trigger, EfCoreUntested), RuntimeTarget.EfCoreSqlServer),
            On(NotApplicable(QueryNotRemote), RuntimeTarget.Remote)
        ),
        Row(
            RuntimeFeatures.TranslatorParity,
            "式木の翻訳・識別子の引用・Include の照合・UPDATE 文の組み立てを C# の意味論と突き合わせる共通シナリオ",
            On(NotApplicable(QueryNotRemote), RuntimeTarget.Remote)
        ),
        Row(
            RuntimeFeatures.SchemaBootstrap,
            "生成 DDL の適用ヘルパー（ApplyDdlAsync）",
            On(
                NotApplicable(
                    "スキーマ作成は DDL 生成の責務で、EF Core は既存スキーマへの接続専用"
                ),
                EfCoreAll
            ),
            On(NotApplicable("インメモリにスキーマの概念が無い"), RuntimeTarget.InMemory),
            On(
                NotApplicable("スキーマ適用はサーバー側の運用作業でリモート面に無い"),
                RuntimeTarget.Remote
            )
        ),
        Row(
            RuntimeFeatures.MultiTarget,
            "マルチターゲット生成（中立契約 1 回＋方言別実装・keyed DI）",
            On(NotApplicable("マルチターゲットと EF Core は生成時に排他（診断エラー）"), EfCoreAll),
            On(
                Gap(
                    Trigger,
                    "インメモリとの併用はコンパイル行列で押さえているが、keyed DI に方言実装とインメモリを"
                        + "同居させる実行時テストは無い。MultiTargetPortableFixture にインメモリを足して別の区切りで流す見込みで、"
                        + "インメモリの登録を方言実装と keyed で同居させられるかが未確定（できなければ非該当へ宣言し直す）"
                ),
                RuntimeTarget.InMemory
            ),
            On(
                Gap(
                    Trigger,
                    "リモート面との併用は直交だが、実行時の組合せ検証は無い。MultiTargetPortableFixture にリモートサービスを足して"
                        + "別の区切りで流す見込み"
                ),
                RuntimeTarget.Remote
            )
        ),
        Row(
            RuntimeFeatures.MultiTargetRowVersion,
            "マルチターゲット × rowversion（SQL Server は書き込み除外＋版ガード・SQLite は通常列）",
            On(NotApplicable(MultiTargetExcludesEfCore), EfCoreAll),
            On(
                Gap(
                    Trigger,
                    "インメモリは擬似版を採番する SQL Server の代役として振る舞う（案 B のスコープ外）。"
                        + "ハイブリッド構成での併用は未検証。MultiTargetRowVersionFixture にインメモリを足して別の区切りで流す見込みで、"
                        + "インメモリの登録を方言実装と keyed で同居させられるかが未確定（できなければ非該当へ宣言し直す）"
                ),
                RuntimeTarget.InMemory
            ),
            On(
                Gap(
                    Trigger,
                    "ミラー列をリモート面越しに往復させる専用テストは無い"
                        + "（HTTP 越しに実 rowversion を運ぶ経路自体は SyncSupport 行が押さえている）。"
                        + "MultiTargetRowVersionFixture にリモートサービスを足し、サーバーが QuickER 版 SQLite と SQL Server のリモートで"
                        + "別の区切りで流す見込み"
                ),
                RuntimeTarget.Remote
            )
        ),
        Row(
            RuntimeFeatures.ComputedColumn,
            "計算列・生成列（[ComputedColumn] による INSERT / UPDATE 除外・SELECT では読む）",
            On(
                NotApplicable(
                    "計算列フィクスチャはマルチターゲットで、EF Core とは生成時に排他。"
                        + "Fluent の ValueGeneratedOnAddOrUpdate は生成テキストの両アームテストが固定する"
                ),
                EfCoreAll
            ),
            On(
                NotApplicable(
                    "インメモリは式を評価しない＝計算列も普通のプロパティとして値を保つ（意図的な割り切り）"
                ),
                RuntimeTarget.InMemory
            ),
            On(
                Gap(
                    Trigger,
                    "リモート面越しの専用テストは無い（除外は転送経路でなく EntitySaveMetadata の側で効くが、"
                        + "保存の応答が計算列の値をクライアントへ書き戻すことはリモートの経路にだけある）。"
                        + "ComputedColumnFixture にリモートサービスを足して別の区切りで流す見込み"
                ),
                RuntimeTarget.Remote
            )
        ),
        Row(
            RuntimeFeatures.IdentityColumn,
            "非主キーの自動採番列（[IdentityColumn] による INSERT / UPDATE 除外・EF Core の ValueGeneratedOnAddOrUpdate・SELECT では読む）",
            On(
                NotApplicable(
                    "自動採番列を持つ図は SQL Server 方言の図で、SQLite 単独の図に IDENTITY の概念が無い"
                        + "（除外は列自身の事実で方言に依らないため、SQL Server の実 DB で代表させている）"
                ),
                RuntimeTarget.AdoSqlite,
                RuntimeTarget.EfCoreSqlite
            ),
            On(Gap(Trigger, EfCoreUntested), RuntimeTarget.EfCoreMySql, RuntimeTarget.EfCoreOracle),
            On(
                NotApplicable(
                    "インメモリは採番を行わない＝自動採番列も普通のプロパティとして値を保つ（意図的な割り切り）"
                ),
                RuntimeTarget.InMemory
            )
        ),
        Row(
            RuntimeFeatures.ColumnTypeRole,
            "列の型 × 列の役割（主キー・一意・参照される列・採番・計算と、その重なり）の総当たりで、保存・取得・並べ替え・事前チェック・複製・転送の往復・EditModel・無制限バイナリの Stream が期待どおりに動くこと",
            On(
                Gap(
                    Trigger,
                    "組の生成とコンパイルは SQL Server の方言の出力で確かめるが、実 DB では流していない。"
                        + "ColumnTypeRoleRuntimeTestsBase の派生を 1 つ足せば流れる"
                ),
                RuntimeTarget.AdoSqlServer
            ),
            On(
                Gap(
                    Trigger,
                    "組の EF Core のモデルは図の方言のプロバイダで接続なしに組むが、実 DB では PostgreSQL だけを流す。"
                        + "ColumnTypeRoleRuntimeTestsBase の派生を 1 つ足せば流れる"
                ),
                RuntimeTarget.EfCoreSqlServer,
                RuntimeTarget.EfCoreSqlite,
                RuntimeTarget.EfCoreMySql,
                RuntimeTarget.EfCoreOracle
            ),
            On(
                Gap(
                    Trigger,
                    "転送の形（RemoteJson の往復）はどの組でも確かめるが、HTTP のサーバーとクライアントを通した操作は流していない。"
                        + "組ごとにサーバーを立てる派生が要る"
                ),
                RuntimeTarget.Remote
            )
        ),
        Row(
            RuntimeFeatures.ConditionRewrite,
            "同じ意味の条件を別の書き方（列の側の変換・値の出どころ・比べ方・一覧の作り方・混ぜ方）で書いても、列の型と使う場所のどれでも C# と同じ行が返ること",
            On(NotApplicable(QueryNotRemote), RuntimeTarget.Remote)
        ),
        Row(
            RuntimeFeatures.SyncSupport,
            "双方向同期支援（差分ダウンロード・トリガーの記録・削除伝搬・競合収集・適用中の印）",
            On(
                NotApplicable("同期支援はマルチターゲット前提で、EF Core とは生成時に排他"),
                EfCoreAll
            ),
            On(
                NotApplicable(
                    "同期はサーバー DB とローカル DB の 2 つの実 DB の間の話で、"
                        + "インメモリにはミラーすべきサーバー版を採番する主体が居ない"
                ),
                RuntimeTarget.InMemory
            )
        ),
        Row(
            RuntimeFeatures.SyncRefresh,
            "洗い替え（全消し＋サーバー全行の流し込み・未送信変更の拒否と force・FK 順・アンカーの継続）",
            On(
                NotApplicable("同期支援はマルチターゲット前提で、EF Core とは生成時に排他"),
                EfCoreAll
            ),
            On(
                NotApplicable(
                    "洗い替えはサーバー DB の全行でローカル DB を作り直す操作で、"
                        + "インメモリには作り直す先の実 DB が無い"
                ),
                RuntimeTarget.InMemory
            )
        ),
        Row(
            RuntimeFeatures.DialectPortability,
            "方言可搬フィクスチャの実 DB 実行（PostgreSQL / MySQL / Oracle / SQLite）",
            On(
                NotApplicable(
                    "可搬フィクスチャは EF Core 単独出力で生成しており QuickER 版 Repository を持たない"
                ),
                RuntimeTarget.AdoSqlServer,
                RuntimeTarget.AdoSqlite,
                RuntimeTarget.Remote
            ),
            On(
                Gap(
                    Trigger,
                    "可搬フィクスチャを SQL Server の実 DB で流すテストは無い"
                        + "（SQL Server の EF Core 版は SQL Server 方言のフィクスチャで CrudParity 行が持つ）"
                ),
                RuntimeTarget.EfCoreSqlServer
            ),
            On(
                NotApplicable(
                    "可搬フィクスチャは EF Core 単独出力で生成しており QuickER 版 Repository を持たない"
                        + "（インメモリは方言に依らないため可搬性の検証対象にならない）"
                ),
                RuntimeTarget.InMemory
            )
        ),
        Row(
            RuntimeFeatures.EditModelValidateUniqueness,
            "EditModel.ValidateUniquenessAsync（DB 照合による重複検出）",
            On(
                Gap(
                    Trigger,
                    "EditModel の照合の検証は QuickER 版（SQLite・SQL Server）とインメモリ・リモートだけ。EF Core 版の照合 SQL は UniquenessCheck 側で通している"
                ),
                EfCoreAll
            )
        ),
        Row(
            RuntimeFeatures.EditModelCheckReferences,
            "EditModel.CheckReferencesAsync（保存先の行の値で組んだ Entity の参照の照会）と、コレクションの CheckReferencesAsync（削除の印の行と Remove で抱えた行）",
            On(
                Gap(Trigger, EditModelRepositoryCheckUntested),
                [RuntimeTarget.AdoSqlServer, .. EfCoreAll]
            )
        ),
        Row(
            RuntimeFeatures.EditModelCollectionUniqueness,
            "EditModelCollection.ValidateUniquenessAsync（コレクションの全行の保存先との一括の重複検出）",
            On(
                Gap(Trigger, EditModelRepositoryCheckUntested),
                [RuntimeTarget.AdoSqlServer, .. EfCoreAll]
            )
        ),
        Row(
            RuntimeFeatures.RemoteContract,
            "リモート契約生成（I{Entity}RemoteRepository の面と、その裏に居る直結実装）",
            On(
                Accepted(
                    "契約の面はエンジンに依らないため SQLite / EF Core の 2 実装で代表させている",
                    "src/QuickER.CodeGen.CSharp/CLAUDE.md「リモート契約生成」"
                ),
                [
                    RuntimeTarget.AdoSqlServer,
                    RuntimeTarget.EfCoreSqlServer,
                    .. EfCoreOthers,
                    RuntimeTarget.InMemory,
                ]
            ),
            On(
                NotApplicable("契約そのものは HTTP を経由しない（HTTP 側は RemoteTransport 行）"),
                RuntimeTarget.Remote
            )
        ),
        Row(
            RuntimeFeatures.RemoteTransport,
            "HTTP 転送層（health・エラー分類と詳細秘匿・応答本文・VO 本文・keyed 登録・認可の明示選択）",
            On(
                NotApplicable(
                    "転送層はサーバー背後のエンジンに依らない（サーバーの背後が QuickER 版と EF Core の 2 通りでも同じことは、CrudParity 行の RemoteService 系と実装先の一致のリモート 2 つの実装先が見る）"
                ),
                [
                    RuntimeTarget.AdoSqlServer,
                    RuntimeTarget.AdoSqlite,
                    .. EfCoreAll,
                    RuntimeTarget.InMemory,
                ]
            )
        ),
        Row(
            RuntimeFeatures.Connectivity,
            "DB に届かない失敗（接続を開く段＝閉じたポート・名前の解決・答えない相手・リセット・EF Core の再試行の戦略）を、生成の判定 RemoteConnectivity.IsUnreachable が真と答え、書き込みも結果不明として包まないこと。リモートは、生成サーバーの裏の DB に届かない失敗をサーバーが 503 で答え、クライアントの読み取りが届かない・書き込みが結果不明になること（DB のコンテナを使わない）",
            On(
                NotApplicable(
                    "SQLite はファイルの DB でネットワークを使わず、接続を開く段の届かない失敗が起きない"
                ),
                RuntimeTarget.AdoSqlite,
                RuntimeTarget.EfCoreSqlite
            ),
            On(NotApplicable("インメモリに接続が無い"), RuntimeTarget.InMemory)
        ),
        Row(
            RuntimeFeatures.SqlExecutorInjection,
            "DI 登録した ISqlExecutor が生 SQL 経路へ実際に届くこと",
            On(
                Accepted(
                    "注入経路はテンプレート上で方言に依らないため SQLite で代表させている",
                    "src/QuickER.CodeGen.CSharp/CLAUDE.md「DB アクセスの排他と単独出力」"
                ),
                RuntimeTarget.AdoSqlServer
            ),
            On(Gap(Trigger, "EF Core 版も同じ省略可能引数を持つが実行時検証は無い"), EfCoreAll),
            On(NotApplicable("インメモリに生 SQL 経路が無い"), RuntimeTarget.InMemory),
            On(NotApplicable("生 SQL はリモート面に無い"), RuntimeTarget.Remote)
        ),
        Row(
            RuntimeFeatures.ForeignKeyDefault,
            "生成 SqlConnectionFactory が FK 検査を既定で有効にすること",
            On(
                NotApplicable("SQL Server は FK を常に検査するため既定の補完という概念が無い"),
                RuntimeTarget.AdoSqlServer
            ),
            On(NotApplicable("接続文字列の組み立ては QuickER 版 Repository の責務"), EfCoreAll),
            On(NotApplicable("インメモリに接続が無い"), RuntimeTarget.InMemory),
            On(NotApplicable("接続はサーバー側の構成"), RuntimeTarget.Remote)
        ),
        Row(
            RuntimeFeatures.BusyTimeoutDefault,
            "SQLite の接続を開くたびに busy timeout を待ち時間（Default Timeout・EF Core はコマンドタイムアウト）へ合わせること",
            On(
                NotApplicable(
                    "SQL Server のロック待ちは CommandTimeout が決め、接続に当てる設定が無い"
                ),
                RuntimeTarget.AdoSqlServer,
                RuntimeTarget.EfCoreSqlServer
            ),
            On(
                NotApplicable(
                    "busy timeout は SQLite の接続の設定で、PostgreSQL・MySQL・Oracle に当てる設定が無い"
                ),
                EfCoreOthers
            ),
            On(NotApplicable("インメモリに接続が無い"), RuntimeTarget.InMemory),
            On(NotApplicable("接続はサーバー側の構成"), RuntimeTarget.Remote)
        ),
        Row(
            RuntimeFeatures.ValueConversion,
            "SQLite の格納値から列の型への変換（TEXT から TimeSpan 等・REAL から decimal・long から ulong）",
            On(
                NotApplicable("SQL Server は対応する SQL 型を持ち、この変換経路を通らない"),
                RuntimeTarget.AdoSqlServer
            ),
            On(NotApplicable("値変換は EF Core の ValueConverter の責務"), EfCoreOthers),
            On(
                NotApplicable("SQL Server は対応する SQL 型を持ち、この変換経路を通らない"),
                RuntimeTarget.EfCoreSqlServer
            ),
            On(NotApplicable("インメモリは CLR 値をそのまま保持する"), RuntimeTarget.InMemory),
            On(NotApplicable("転送は JSON で、SQLite の格納表現に依らない"), RuntimeTarget.Remote)
        ),
    ];

    /// <summary>空きのセル</summary>
    private static RuntimeCellDeclaration Gap(string fixedIn, string reason) =>
        new(RuntimeCellKind.Gap, reason, FixedIn: fixedIn);

    /// <summary>割り切りのセル（根拠は <c>リポジトリの相対パス「見出し」</c>）</summary>
    private static RuntimeCellDeclaration Accepted(string reason, string basis) =>
        new(RuntimeCellKind.Accepted, reason, Basis: basis);

    /// <summary>非該当のセル</summary>
    private static RuntimeCellDeclaration NotApplicable(string reason) =>
        new(RuntimeCellKind.NotApplicable, reason);

    /// <summary>同じ宣言を複数の実装先へ敷く</summary>
    private static (RuntimeCellDeclaration Declaration, RuntimeTarget[] Targets) On(
        RuntimeCellDeclaration declaration,
        params RuntimeTarget[] targets
    ) => (declaration, targets);

    /// <summary>行を作る（同じ実装先を 2 度宣言したら断る）</summary>
    private static RuntimeFeatureRow Row(
        string feature,
        string description,
        params (RuntimeCellDeclaration Declaration, RuntimeTarget[] Targets)[] cells
    ) => Row(feature, description, cells, []);

    private static RuntimeFeatureRow Row(
        string feature,
        string description,
        (RuntimeCellDeclaration Declaration, RuntimeTarget[] Targets)[] cells,
        RuntimeMissingServer[] missingServers
    )
    {
        var declared = new Dictionary<RuntimeTarget, RuntimeCellDeclaration>();

        foreach (var (declaration, targets) in cells)
        {
            foreach (var target in targets)
            {
                if (!declared.TryAdd(target, declaration))
                {
                    throw new InvalidOperationException(
                        $"機能 {feature} の実装先 {target} を 2 度宣言している"
                    );
                }
            }
        }

        return new(feature, description, declared, missingServers);
    }
}
