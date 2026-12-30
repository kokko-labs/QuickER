using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using QuickER.Dialects;
using QuickER.Tests.Provider;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>ソースの規則の表：DB の取込・同期と DDL の生成（QuickER.Provider*）</summary>
internal static partial class SourceRules
{
    /// <summary>負にならない値を照合のキーへ埋める</summary>
    /// <remarks>整数の書式がカルチャで変わるのは負号だけ（.NET は数字を置き換えず、既定の書式は桁区切りを入れない）。</remarks>
    private const string NonNegativeKey =
        "負にならない値（長さ・件数）を照合のキーへ埋める（整数の書式がカルチャで変わるのは負号だけで、キーはプロセスの外へ出ない）";

    /// <summary>SQL コメントへ埋めてよい値：enum（図の自由入力ではない）</summary>
    private const string SqlCommentEnum = "差分の種別・フェーズ＝enum（図の自由入力ではない）";

    /// <summary>取込・同期のコマンドを作る 14 ファイル（5 方言の取込と同期実行器・データベースにだけある物を読む 4 方言）</summary>
    private static readonly string[] SchemaCommandFiles =
    [
        "src/QuickER.Provider.SqlServer/SqlServerSchemaImporter.cs",
        "src/QuickER.Provider.SqlServer/SqlServerSchemaSyncExecutor.cs",
        "src/QuickER.Provider.PostgreSql/PostgreSqlSchemaImporter.cs",
        "src/QuickER.Provider.PostgreSql/PostgreSqlSchemaSyncExecutor.cs",
        "src/QuickER.Provider.MySql/MySqlSchemaImporter.cs",
        "src/QuickER.Provider.MySql/MySqlSchemaSyncExecutor.cs",
        "src/QuickER.Provider.Oracle/OracleSchemaImporter.cs",
        "src/QuickER.Provider.Oracle/OracleSchemaSyncExecutor.cs",
        "src/QuickER.Provider.Sqlite/SqliteSchemaImporter.cs",
        "src/QuickER.Provider.Sqlite/SqliteSchemaSyncExecutor.cs",
        "src/QuickER.Provider.SqlServer/SqlServerDatabaseObjectReader.cs",
        "src/QuickER.Provider.PostgreSql/PostgreSqlDatabaseObjectReader.cs",
        "src/QuickER.Provider.MySql/MySqlDatabaseObjectReader.cs",
        "src/QuickER.Provider.Oracle/OracleDatabaseObjectReader.cs",
    ];

    /// <summary>5 方言の同期実行器（MySQL / Oracle は DDL が暗黙コミットされトランザクションを持たないが、禁止の検査には含める）</summary>
    private static readonly string[] SchemaSyncExecutorFiles =
    [
        "src/QuickER.Provider.SqlServer/SqlServerSchemaSyncExecutor.cs",
        "src/QuickER.Provider.PostgreSql/PostgreSqlSchemaSyncExecutor.cs",
        "src/QuickER.Provider.MySql/MySqlSchemaSyncExecutor.cs",
        "src/QuickER.Provider.Oracle/OracleSchemaSyncExecutor.cs",
        "src/QuickER.Provider.Sqlite/SqliteSchemaSyncExecutor.cs",
    ];

    /// <summary>トランザクションを実際に持つ同期実行器</summary>
    private static readonly string[] TransactionalSyncExecutorFiles =
    [
        "src/QuickER.Provider.SqlServer/SqlServerSchemaSyncExecutor.cs",
        "src/QuickER.Provider.PostgreSql/PostgreSqlSchemaSyncExecutor.cs",
        "src/QuickER.Provider.Sqlite/SqliteSchemaSyncExecutor.cs",
    ];

    /// <summary>DDL 生成・同期スクリプト生成を持つ 6 プロジェクト</summary>
    private static readonly string[] SqlCommentProjects =
    [
        "QuickER.Provider",
        "QuickER.Provider.SqlServer",
        "QuickER.Provider.PostgreSql",
        "QuickER.Provider.MySql",
        "QuickER.Provider.Oracle",
        "QuickER.Provider.Sqlite",
    ];

    /// <summary>ヘルパーを迂回するコマンド生成</summary>
    private static readonly Regex SchemaCommandBypass = new(
        @"\.CreateCommand\(\)|new\s+(?:Sql|Npgsql|MySql|Oracle|Sqlite)Command\s*\(",
        RegexOptions.Compiled
    );

    /// <summary>ヘルパーを迂回する素のロールバック（<c>RollbackQuietlyAsync</c> は名前が異なるため一致しない）</summary>
    private static readonly Regex SchemaSyncRawRollback = new(
        @"\.RollbackAsync\(",
        RegexOptions.Compiled
    );

    /// <summary>補間文字列の穴（<c>{式}</c>）。式に波括弧を含むケースは無い</summary>
    private static readonly Regex SqlCommentInterpolationHole = new(
        @"\{([^{}]+)\}",
        RegexOptions.Compiled
    );

    /// <summary>
    /// <c>--</c> で始まる文字列リテラル（先頭のインデント空白は許す）。補間文字列に限らないのは、
    /// 「素の <c>"-- …"</c> ＋ <c>$"{…}"</c> の連結」で組み立てるコメントがあるため
    /// </summary>
    private static readonly Regex SqlCommentStringLiteral = new(@"""\s*--", RegexOptions.Compiled);

    /// <summary>同期の照合の 6 ファイルで禁じる識別子</summary>
    private static readonly HashSet<string> SyncNameForbiddenIdentifiers = new(
        StringComparer.Ordinal
    )
    {
        "Trim",
        "TrimStart",
        "TrimEnd",
        "ToLower",
        "ToLowerInvariant",
        "ToUpper",
        "ToUpperInvariant",
        "OrdinalIgnoreCase",
        "InvariantCultureIgnoreCase",
        "CurrentCultureIgnoreCase",
    };

    private static IEnumerable<SourceRule> Provider() =>
        [
            // プロバイダと方言の宣言が数値・日時を文字列へ埋めるときは string.Create(CultureInfo.InvariantCulture, …) を通す
            // （DDL・同期スクリプト・型の表記にスウェーデン語の負号・タイ語の仏暦が出る）。CA1305 は素の補間と連結を診断しないので、
            // 補間の穴と文字列の連結の被演算子の型をシンボルで数える。拾う形は CultureDependentText（何かは節のテキスト）
            SourceRule.Forbid(
                "numeric-interpolation-culture",
                "数値・日時を文字列へ埋めるときは string.Create(CultureInfo.InvariantCulture, …) を通し、例外は理由つきで一覧に載せる",
                SrcProjectsWhere(
                    "DDL・同期スクリプト・型の表記を組み立てる QuickER.Provider* と QuickER.Dialects だけを見る",
                    name =>
                        name.StartsWith("QuickER.Provider", StringComparison.Ordinal)
                        || name == "QuickER.Dialects"
                ),
                GuardFinder.Symbols(CultureDependentText.Describe),
                // 型の表記を解決するための仮の列の名前（T0, T1, …）
                new GuardKnown(
                    "src/QuickER.Provider/QueryParameterTypeResolver.cs",
                    "{columnIdByToken.Count}",
                    1,
                    NonNegativeKey
                )
            ),
            // 取込・同期のコマンドは DbCommands.Create で作る（個々の生成箇所で CommandTimeout を書くと、クエリを足したときに設定が
            // 静かに漏れる）。14 ファイルの素のコマンド生成を 1 行ずつ正規表現で数える（1 行に 1 件）
            SourceRule.Forbid(
                "schema-command-bypasses",
                "コマンドは DbCommands.Create で作る（素の生成はコマンドタイムアウトの設定漏れを生む）",
                SourceScope.Files("src", SchemaCommandFiles),
                GuardFinder.File(
                    GuardReader.Text,
                    file => FindLineMatches(file, SchemaCommandBypass)
                )
            ) with
            {
                MinimumFiles = SchemaCommandFiles.Length,
            },
            // 14 ファイルが DbCommands.Create を実際に使っていること（対象の付け替えで空検査にならない）
            SourceRule.Require(
                "schema-command-helper-uses",
                "全方言の取込・同期がコマンド生成ヘルパー DbCommands.Create を通す",
                SourceScope.Files("src", SchemaCommandFiles),
                GuardFinder.File(
                    GuardReader.Text,
                    file => FindOccurrences(file, "DbCommands.Create")
                ),
                new(SchemaCommandFiles[0], "DbCommands.Create", 11, "SQL Server の取込"),
                new(SchemaCommandFiles[1], "DbCommands.Create", 1, "SQL Server の同期実行器"),
                new(SchemaCommandFiles[2], "DbCommands.Create", 8, "PostgreSQL の取込"),
                new(SchemaCommandFiles[3], "DbCommands.Create", 1, "PostgreSQL の同期実行器"),
                new(SchemaCommandFiles[4], "DbCommands.Create", 9, "MySQL の取込"),
                new(SchemaCommandFiles[5], "DbCommands.Create", 2, "MySQL の同期実行器"),
                new(SchemaCommandFiles[6], "DbCommands.Create", 12, "Oracle の取込"),
                new(SchemaCommandFiles[7], "DbCommands.Create", 1, "Oracle の同期実行器"),
                new(SchemaCommandFiles[8], "DbCommands.Create", 9, "SQLite の取込"),
                new(SchemaCommandFiles[9], "DbCommands.Create", 6, "SQLite の同期実行器"),
                new(
                    SchemaCommandFiles[10],
                    "DbCommands.Create",
                    4,
                    "SQL Server のデータベースにだけある物（読むスキーマを引数に付ける DbCommands.CreateForSchema）"
                ),
                new(
                    SchemaCommandFiles[11],
                    "DbCommands.Create",
                    3,
                    "PostgreSQL のデータベースにだけある物（読むスキーマを引数に付ける DbCommands.CreateForSchema）"
                ),
                new(
                    SchemaCommandFiles[12],
                    "DbCommands.Create",
                    3,
                    "MySQL のデータベースにだけある物"
                ),
                new(
                    SchemaCommandFiles[13],
                    "DbCommands.Create",
                    3,
                    "Oracle のデータベースにだけある物"
                )
            ) with
            {
                MinimumFiles = SchemaCommandFiles.Length,
            },
            // 同期実行器のロールバックは DbTransactions.RollbackQuietlyAsync を通す（素の RollbackAsync(ct) はキャンセルで後始末が中断し、
            // 完了済みへの Rollback が元の例外を置き換える）。5 つの同期実行器の素のロールバックを 1 行ずつ数える
            SourceRule.Forbid(
                "schema-sync-raw-rollbacks",
                "ロールバックは DbTransactions.RollbackQuietlyAsync で行う",
                SourceScope.Files("src", SchemaSyncExecutorFiles),
                GuardFinder.File(
                    GuardReader.Text,
                    file => FindLineMatches(file, SchemaSyncRawRollback)
                )
            ) with
            {
                MinimumFiles = SchemaSyncExecutorFiles.Length,
            },
            // トランザクションを持つ 3 つの同期実行器が後始末ヘルパーを実際に使っていること（対象の付け替えで空検査にならない）
            SourceRule.Require(
                "schema-sync-rollback-helper-uses",
                "トランザクションを持つ同期実行器が後始末ヘルパー DbTransactions.RollbackQuietlyAsync を通す",
                SourceScope.Files("src", TransactionalSyncExecutorFiles),
                GuardFinder.File(
                    GuardReader.Text,
                    file => FindOccurrences(file, "DbTransactions.RollbackQuietlyAsync")
                ),
                new(
                    TransactionalSyncExecutorFiles[0],
                    "DbTransactions.RollbackQuietlyAsync",
                    1,
                    "SQL Server の同期のトランザクションの後始末"
                ),
                new(
                    TransactionalSyncExecutorFiles[1],
                    "DbTransactions.RollbackQuietlyAsync",
                    1,
                    "PostgreSQL の同期のトランザクションの後始末"
                ),
                new(
                    TransactionalSyncExecutorFiles[2],
                    "DbTransactions.RollbackQuietlyAsync",
                    4,
                    "SQLite の同期のトランザクションの後始末（外部キー違反・壊れたビュー・発火できないトリガー・例外の 4 経路）"
                )
            ) with
            {
                MinimumFiles = TransactionalSyncExecutorFiles.Length,
            },
            // 生成 SQL の -- 行コメントへ埋める値は SqlComment.Sanitize を通す（改行入りの値が 2 行目以降を実行される SQL に変える）。
            // -- で始まる文字列リテラルを含む文（; 区切り・リテラル・コメントの中の ; は区切りにしない）の、文字列リテラルの中身の
            // 補間穴のうち SqlComment.Sanitize( を含まないものを、式の文字列で数える。例外はユーザーデータでない式だけ
            SourceRule.Forbid(
                "sql-comment-unsanitized-holes",
                "-- 行コメントへ載せる値は SqlComment.Sanitize を通し、ユーザーデータでない式は理由つきで一覧に載せる",
                SrcProjectsNamed(
                    "DDL 生成・同期スクリプト生成を持つ QuickER.Provider* の 6 プロジェクトだけを見る",
                    SqlCommentProjects
                ),
                GuardFinder.File(GuardReader.Text, FindUnsanitizedCommentHoles),
                new(
                    "src/QuickER.Provider/SyncScriptBuilderHelper.cs",
                    "SchemaDiffKind.AddUniqueConstraint",
                    1,
                    SqlCommentEnum
                ),
                new(
                    "src/QuickER.Provider.Sqlite/SqliteSyncScriptBuilder.cs",
                    "kind",
                    1,
                    SqlCommentEnum
                ),
                new("src/QuickER.Provider/SyncScriptBuilderBase.cs", "phase", 1, SqlCommentEnum),
                new(
                    "src/QuickER.Provider/SyncScriptBuilderBase.cs",
                    "SchemaDiffKind.AlterPrimaryKey",
                    1,
                    SqlCommentEnum
                ),
                new(
                    "src/QuickER.Provider/SyncScriptBuilderBase.cs",
                    "SectionLabel(section)",
                    1,
                    SqlCommentEnum
                ),
                new(
                    "src/QuickER.Provider/SyncScriptBuilderBase.cs",
                    "section.Steps.Count",
                    1,
                    "件数＝int"
                )
            ) with
            {
                // 空振りの検知：-- で始まる文字列リテラルを含む文（検査する文）が 11 以上見つかる（元の「10 件を超える」）
                Floor = new(
                    GuardFinder.File(
                        GuardReader.Text,
                        file =>
                            SplitSqlStatements(file.Text)
                                .Where(item => SqlCommentStringLiteral.IsMatch(item.Text))
                                .Select(item => new GuardFinding("文", file.LineAt(item.Start)))
                    ),
                    11,
                    "-- の行コメントを組み立てる文"
                ),
            },
            // 同期の差分と計画の照合（差分と計画器の 5 ファイルと、Sync のフォルダの全体）は大文字小文字・空白を自前で畳まず SchemaNames を通す。Trim 系・ToLower / ToUpper 系・
            // 大小を無視する比較の指定が識別子として現れたら数える（コメント・文字列の中は数えない）。例外は無い
            SourceRule.Forbid(
                "sync-name-comparison-tokens",
                "同期の照合は SchemaNames（AreSame / Comparer / ToStoredForm / Key）だけで行う",
                SourceScope
                    .Under("src/QuickER.Provider")
                    .Within("SchemaDiffService.cs")
                    .Within("SyncPlanner.cs")
                    .Within("SyncPlanContext.cs")
                    .Within("NameMatching.cs")
                    .Within("UniqueConstraintNaming.cs")
                    .Within("Sync/"),
                GuardFinder.Tokens(token =>
                    token.IsKind(SyntaxKind.IdentifierToken)
                    && SyncNameForbiddenIdentifiers.Contains(token.Text)
                        ? token.Text
                        : null
                )
            ) with
            {
                // 範囲が Sync のフォルダの全体を読んでいること（いまは根の 5 ファイルと Sync の 75 ファイル）
                MinimumFiles = 80,
            },
            // 同期の計画で「この同期で型が決まる列」は CollectTypeDecidingColumns の 1 か所が決める（NULL 許容だけの列の変更は型を
            // 決めない）。外部キーの型の照合の 3 か所がそれぞれ列の変更の新しい型を辞書へ写していたため、NULL 許容だけの変更まで
            // 「型が決まる」と数える誤りが 3 か所に写った（P5-2 の試運転の L4）。差分の項目の列の新しい型を直接読む箇所をメソッドで
            // 数え、理由つきの一覧と照合する
            SourceRule.Forbid(
                "sync-type-deciding-column-copies",
                "同期の計画で差分の項目の列の新しい型を読むのは、型が決まる列の正本（CollectTypeDecidingColumns）と理由つきの一覧だけ",
                SourceScope
                    .Under("src/QuickER.Provider")
                    .Within("SyncPlanner.cs")
                    .Within("SyncPlanContext.cs")
                    .Within("Sync/"),
                GuardFinder.Symbols(DiffItemNewTypeReads.Describe),
                new(
                    "src/QuickER.Provider/Sync/State/PostSyncSchema.cs",
                    "CollectTypeDecidingColumns",
                    1,
                    "この同期で型が決まる列の正本そのもの"
                ),
                new(
                    "src/QuickER.Provider/Sync/Selection/SelectionRules.ItemsRequiringUnselected.cs",
                    "ExcludeItemsRequiringUnselected",
                    1,
                    "前提の欠けで NULL 許容化だけを外すとき、項目自身の旧と新の型（OldColumn と Column）を比べて型の変更が残るかを決める（live を引かない入口の段で、外部キーの照合ではない）"
                ),
                new(
                    "src/QuickER.Provider/Sync/Assessment/AssessmentRules.DefaultsOnColumnTypeKindChange.cs",
                    "WarnDefaultsOnColumnTypeKindChange",
                    1,
                    "既定値のある列の型の種類（括弧より前の名前）の変更を名指しする（型が同じかでなく型の種類を比べる別の判定）"
                ),
                new(
                    "src/QuickER.Provider/Sync/TableRebuilds/TableRebuildDefinition.cs",
                    "ApplyColumnChanges",
                    1,
                    "再構築の合成で、選んだ列の変更の型を live の列へ写す（照合ではなく合成）"
                ),
                new(
                    "src/QuickER.Provider/Sync/Selection/SelectionRules.ChangesRewritingUnreadableColumns.cs",
                    "WrittenType",
                    1,
                    "表の追加・列の追加・列の変更の文が書く型の表記そのもの（選択肢の文字）を見る（型が同じかの照合ではない。型の表記は同期後の事実が持たない）"
                )
            ),
            // 選んだ外部キーの追加・作り直しを警告で名指しする名前は、スクリプトが付ける名前（SelectedForeignKeyName＝
            // ForeignKeyNameToAdd）の 1 か所で作る。差分の項目のリレーションから規約名を作り直すと、名前の無い同じ組の 2 本目が
            // 1 本目と同じ名前になり、警告が DB にある無関係な外部キーを名指しした（4 つの警告に写っていた）。差分の項目の名前から
            // EffectiveForeignKey で組む写しも拾う（名前が無いときの落とし先が食い違いうる。依存の除外の警告に残っていた）
            SourceRule.Forbid(
                "sync-selected-foreign-key-names",
                "同期の計画で差分の項目のリレーション・名前から外部キーの名前を作り直さず、選んだ外部キーの名前は SelectedForeignKeyName を通す",
                SourceScope
                    .Under("src/QuickER.Provider")
                    .Within("SyncPlanner.cs")
                    .Within("SyncPlanContext.cs")
                    .Within("Sync/"),
                GuardFinder.Symbols(DiffItemForeignKeyNameRebuilds.Describe),
                new GuardKnown(
                    "src/QuickER.Provider/Sync/TableRebuilds/TableRebuildForeignKeys.cs",
                    "Synthesize",
                    1,
                    "再構築の合成で、外す外部キーの項目（削除の項目のリレーションは live のもの）を live の外部キーと名前で突き合わせる（警告の名指しではない）"
                )
            ),
            // 同期の計画の選んだ項目を外す規則（SelectionRules の Exclude*）は、何も外れなくなるまで繰り返す周（PlanSelection.ExcludeUntilStable）の
            // 中からだけ流す。周の外で項目を外すと、周の中の判定（名前の重なり・前提の欠け）が外れた項目を「選ばれている」と数えたまま残り、
            // 追加が名指しなしに DB で断られた（列が残らない表の除外の後の同じ名前の一意制約・作り直しを外した表の主キーの変更を前提にする
            // 外部キー・型の食い違いで外した作り直しと同じ定義の外部キー）。警告だけの関数は Warn* で、周の後に置く。周は規則の表
            // （SelectionRules.BeforeRounds・EachRound）を回すので、規則への参照（呼び出しとメソッドグループ）を許すのは、表の初期化子と
            // ほかの規則の中だけ。規則の表を読むのを許すのは周の中だけ（表を別の所から回すと、周の外で項目が外れる）。例外は 1 つで、単調で
            // ない規則を除いた表（SelectionRules.MonotoneRounds＝初期化子が EachRound を読み単調でない規則を名指す）を、先回りの並びの
            // 関数（PlanSelection.SettleMonotoneRules）だけが読む（写しの周で外した項目は捨て、作り直す表と生き残る項目を求める
            // だけ）。範囲は Provider のプロジェクトの全体。例外の一覧は無い
            SourceRule.Forbid(
                "sync-exclusions-inside-stable-loop",
                "同期の計画の選んだ項目を外す規則（SelectionRules の Exclude*）は ExcludeUntilStable の周の中からだけ使う（規則への参照は規則の表と規則の中だけ・規則の表を読むのは周だけ）",
                SourceScope.Under("src/QuickER.Provider"),
                GuardFinder.Nodes(SyncExclusionCalls.Describe)
            ) with
            {
                // 規則と規則の表への参照を見つけられること（許す場所の参照も数える。下限は規則の表の要素 9 つと、作り直さない表の規則 2 つから
                // 本体 ExcludeRebuildsOfProtectedTables への呼び出し 2 つと、周が表を読む 2 か所と、単調でない規則を除いた表の初期化子の 2 つ
                // （EachRound の読みと単調でない規則の 1 つ）と、先回りの並びの関数がその表を読む 1 か所＝16）
                Floor = new(
                    GuardFinder.Nodes(SyncExclusionCalls.DescribeCandidate),
                    16,
                    "選んだ項目を外す規則と規則の表への参照"
                ),
            },
            // 計画器が自分で作った差分の項目に付ける印（SchemaDiffItem.PlanMark＝どこから来た項目か・外して付け直す対）は、計画器が
            // 項目を作る所でだけ付け、計画・同期スクリプト・警告・画面は読まない。読むのは、組み立てが項目を文へ写す 1 か所
            // （SelectedSteps。文の由来と対を決める）だけ。
            // 計画・同期スクリプト・警告・画面が印に頼ると、印を持たない項目（利用者が選んだ項目・差分が作った項目・選んだ項目の一部だけを
            // 外して残した代わりの項目）と振る舞いが割れる。付ける所は「含むメソッド: init」、読む所は「含むメソッド: read」で
            // 集め、理由つきの一覧と件数まで照合する（付ける所・読む所を足す・減らすと赤。項目を作って印を付け忘れた所は、網の関係 N4 の
            // 由来の形が名指しする）
            SourceRule.Forbid(
                "sync-plan-mark-owners",
                "計画器の項目の印（SchemaDiffItem.PlanMark）は、計画器が項目を作る所でだけ付け、読むのは組み立てが項目を文へ写す所だけ",
                SourceScope.Under("src/QuickER.Provider"),
                GuardFinder.Nodes(PlanMarkUses.Describe),
                new GuardKnown(
                    "src/QuickER.Provider/Sync/Selection/PlanSelection.cs",
                    "ExpandAlters: init",
                    4,
                    "外部キー・一意制約の作り直しを展開した削除と追加（元の作り直しの項目と、削除と追加の対）"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/Sync/Selection/PostSyncDifferenceItems.cs",
                    "InjectPrimaryKeyNotNullChanges: init",
                    1,
                    "主キーに加わる列の暗黙の NOT NULL 化"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/Sync/Selection/PostSyncDifferenceItems.cs",
                    "InjectVanishingUniqueConstraintDrops: init",
                    1,
                    "構成列が消える一意制約の暗黙の削除"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/Sync/Selection/PostSyncDifferenceItems.cs",
                    "InjectUniqueConstraintsReplacedByPrimaryKey: init",
                    1,
                    "主キーが置き換える一意制約の暗黙の削除"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/Sync/Selection/PostSyncDifferenceItems.cs",
                    "BuildImplicitForeignKeyDrop: init",
                    1,
                    "暗黙の外部キーの削除（端が消える外部キーと、外して付け直す外部キー。印は呼び出し側が渡す）"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/Sync/Scheduling/SelectedSteps.cs",
                    "From: read",
                    1,
                    "組み立てが項目を文へ写すときの対（作り直しを展開した削除と追加が共有する対をそのまま文へ持たせる）。"
                        + "選んだ項目の最終形（展開・同期後の状態の差）を文として直接作る区切りで消す"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/Sync/Scheduling/SelectedSteps.cs",
                    "OriginOf: read",
                    1,
                    "組み立てが項目を文へ写すときの由来（暗黙の理由・作り直しの展開の元の項目）。"
                        + "選んだ項目の最終形（展開・同期後の状態の差）を文として直接作る区切りで消す"
                )
            ) with
            {
                // 印を付ける所を見つけられること（いまは計画器が項目を作る 8 か所）
                Floor = new(
                    GuardFinder.Nodes(PlanMarkUses.DescribeInit),
                    8,
                    "計画器が項目に印を付ける所"
                ),
            },
            // 同期の計画は、DB の今の図（live の表・リレーション）を live の状態（LiveSchema）からだけ読む。LiveSchema は計画の入口で
            // 1 回だけ作り、表の索引・列ペアを解いた外部キーの一覧・外部キーの実効名を持つ。各段が文脈の LiveEntities・LiveRelationships を
            // 直接読んで索引や一覧を作り直すと、同じ材料の作り方が段ごとに割れる（表の引き方・外部キーの解き方・実効名の求め方）。
            // 範囲は計画器と Sync のフォルダ（識別の型・同期後の状態・選んだ項目を外す規則・計画の文）で、LiveSchema 自身（文脈から読む 1 か所）は
            // 範囲に入れない。例外は無い
            SourceRule.Forbid(
                "sync-live-schema-single-source",
                "同期の計画は DB の今の図を LiveSchema からだけ読む（文脈の LiveEntities・LiveRelationships と外部キーの解決を直接使わない）",
                SourceScope
                    .Under("src/QuickER.Provider")
                    .Within("SyncPlanner.cs")
                    .Within("SyncPlanContext.cs")
                    .Within("Sync/")
                    .Except(
                        "Sync/State/LiveSchema.cs",
                        "LiveSchema 自身（文脈の LiveEntities・LiveRelationships を読んで索引と一覧を作る 1 か所）"
                    ),
                GuardFinder.Nodes(LiveSchemaBypasses.Describe)
            ) with
            {
                MinimumFiles = 3,
                // live の状態の読みを見つけられること（いまは範囲の全体で 24。計画器が LiveSchema を使わなくなったら空振りになる）
                Floor = new(
                    GuardFinder.Nodes(LiveSchemaBypasses.DescribeCandidate),
                    24,
                    "計画器の LiveSchema の読み"
                ),
            },
            // 同期の計画は、同期後の事実（同期後の主キー・一意制約・NULL 許容・型が決まる列・外す制約・消える表と列）を PostSyncSchema から
            // だけ求め、どの時点の項目の並びから求めるか（PlanStage）を呼び出しに書く。求める所を「含むメソッド: 時点」で集め、理由つきの
            // 一覧と照合する。一覧に無い時点から求め直すと、同じ材料の答えが段ごとに割れうる（時点で中身が変わる材料：外す一意制約・
            // 同期後の一意制約・項目が外す外部キー）。時点を PlanStage.X の形で書かない From は「?」として必ず名指しする。
            // 選んだ項目を外す規則（Sync/Selection）は自分で求めず、除外の周の状態（SelectionState）の 2 つのプロパティから読む。
            // 範囲は Provider のプロジェクトの全体（規則のファイルで求め直すと、一覧に無い出現として赤）
            SourceRule.Forbid(
                "sync-post-sync-schema-single-source",
                "同期の計画は同期後の事実を PostSyncSchema から、一覧に載せた時点の並びからだけ求める",
                SourceScope.Under("src/QuickER.Provider"),
                GuardFinder.Nodes(PostSyncSchemaCalls.Describe),
                new GuardKnown(
                    "src/QuickER.Provider/Sync/Selection/PlanSelection.cs",
                    "PrepareSelection: Selected",
                    1,
                    "選んだ項目の最終形（暗黙の削除まで足した並び）の同期後の事実を、警告・外し直しの注入・並べ替え・再構築の合成で共有する。作った後に selected へ項目を足さない"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/Sync/Selection/SelectionState.cs",
                    "PostSync: ExclusionRound",
                    1,
                    "除外の周の状態が、いま選んでいる項目の並び（作り直しは展開前）の同期後の事実を 1 つ作り、規則が共有する（追加する表・列名の変わる表・型が決まる列・NULL 許容は展開や暗黙の項目で変わらない）"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/Sync/Selection/SelectionState.cs",
                    "ExpandedPostSync: ExclusionRoundExpanded",
                    1,
                    "除外の周の状態が、いま選んでいる項目の並びを展開した並びの同期後の事実を 1 つ作り、規則が共有する（作り直しを外す削除と付ける追加に分けて見る＝同期後の一意制約・外す一意制約と外部キー・残る制約）"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/Sync/Selection/SelectionRules.ItemsRequiringUnselected.cs",
                    "ExcludeItemsRequiringUnselected: PostSyncPrimaryKeyOf",
                    1,
                    "同期後の主キーを、この段で外さない主キーの変更だけの独自の辞書（構成列が同期後に在るもの・同じ表は先勝ち）から引く。依存の除外は前提が同期後に在るかを問うので、正本の辞書（全部・後勝ち）と別にしている"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/Sync/Selection/PostSyncDifferenceItems.cs",
                    "InjectVanishingForeignKeyDrops: Expanded",
                    1,
                    "展開と主キーの NOT NULL 化の後で、端が消える外部キーを、利用者が既に外す外部キーと比べて足す（自分が足す前の並びを見る）"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/Sync/Selection/PostSyncDifferenceItems.cs",
                    "InjectVanishingUniqueConstraintDrops: WithVanishingForeignKeyDrops",
                    1,
                    "構成列が消える一意制約を、それまでの並びが既に外す一意制約と比べて足す（自分が足す前の並びを見る）"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/Sync/Selection/PostSyncDifferenceItems.cs",
                    "InjectUniqueConstraintsReplacedByPrimaryKey: WithVanishingUniqueDrops",
                    1,
                    "主キーが置き換える一意制約を、それまでの並びが既に外す一意制約と比べて足す（自分が足す前の並びを見る）"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/Sync/TableRebuilds/TableRebuildDefinition.cs",
                    "ApplyUniqueConstraintDrops: ExplicitlyDroppedUniqueConstraints",
                    1,
                    "再構築の合成で、作り直す表の一意制約の削除の項目 1 件ごとに外す一意制約の照合キーを作る（時点の並びでなく項目 1 件）"
                )
            ) with
            {
                // 同期後の事実を求める呼び出しを見つけられること（いまは計画器に 6・除外の周の状態に 2。PostSyncSchema を使わなくなったら空振りになる）
                Floor = new(
                    GuardFinder.Nodes(PostSyncSchemaCalls.DescribeCandidate),
                    8,
                    "計画器の PostSyncSchema の呼び出し"
                ),
            },
            // DB の取込・DDL・差分・同期の計画は、列が NULL を持てるかを ColumnNullability.AllowsNull で読み、NULL 許容の印
            // （Column.IsNullable）を直接読まない。図は主キーの列に印を持てる（図のファイルの手書き）ので、印をそのまま読むと
            // DDL が NOT NULL で作る列を NULL 許容とみなし、同じ実効の図から違う計画・注記を作る。
            // 取込は主キーの列の印を false にそろえるので、live の列でも AllowsNull と印は同じ値になり、図の列と見分けずに禁じられる。
            // 書き込み（代入・初期化子の左辺）は数えない。取込のファイルに読み取りは無い（印を DB のカタログから書くだけ）ので除外しない
            SourceRule.Forbid(
                "provider-column-nullability-raw-reads",
                "QuickER.Provider* は列の NULL 許容の印を直接読まず、ColumnNullability.AllowsNull を通す",
                Src.Within("QuickER.Provider"),
                GuardFinder.Symbols(ColumnNullableRawReads.Describe),
                new GuardKnown(
                    "src/QuickER.Provider/SchemaSignature.cs",
                    "Compute",
                    1,
                    "図の構造の指紋に保存の形の印そのものを記録する（印が変われば置き換えの確認を出す。実効値の判定ではない）"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/IdentityColumnComment.cs",
                    "Build",
                    1,
                    "主キーでない NOT NULL の採番列の判定（主キーでない列では印がそのまま実効値。規則 column-nullability-copies の既知と同じ）"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/DiagramTypeConverter.cs",
                    "CreatePlan",
                    1,
                    "方言切替で行バージョンを失う主キーでない NOT NULL の列の判定（主キーでない列では印がそのまま実効値。規則 column-nullability-copies の既知と同じ）"
                )
            ) with
            {
                // 範囲が 6 つのプロジェクトを読んでいること（いまは 118 ファイル。本体の QuickER.Provider だけなら 54）
                MinimumFiles = 100,
            },
            // DDL と差分は DB 側の図（LogicalConstraints.ForDatabase が論理の制約を除いた図）だけを見て、論理の印
            // （Relationship.IsLogical・UniqueConstraint.IsLogical）を読まない。読むのは差分の入口が DB の制約の削除を止める
            // LogicalConstraintDrops と、取込のマージ（現在の図の印を保つ）と、図の構造の指紋だけ。下流で印を読むと、入口で除いた
            // はずの論理の制約を経路ごとに別々に扱う写しができる。書き込み（代入・初期化子の左辺）は数えない
            SourceRule.Forbid(
                "logical-constraint-reads",
                "QuickER.Provider* は論理の制約の印（IsLogical）を、差分の入口の削除の抑止・取込のマージ・構造の指紋のほかで読まない",
                Src.Within("QuickER.Provider"),
                GuardFinder.Symbols(LogicalFlagReads.Describe),
                new GuardKnown(
                    "src/QuickER.Provider/LogicalConstraintDrops.cs",
                    "Collect",
                    2,
                    "差分の入口で、論理の外部キー・一意制約と同じ列の DB の制約の削除を止める鍵を集める"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/DiagramMergeReconciler.cs",
                    "KeepLogicalUniqueConstraints",
                    2,
                    "取込のマージが現在の図の論理の一意制約を、同じ列の並びの取込の一意制約へ印を付けるか足し戻して保つ"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/DiagramMergeReconciler.cs",
                    "KeepDiagramOnlyRelationships",
                    3,
                    "取込のマージが、取込の運べない線（論理のリレーションを含む）を集めて残し、DB の外部キーになった線を見分ける"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/DiagramMergeReconciler.cs",
                    "KeepLogicalForeignKeyMarks",
                    1,
                    "取込のマージが、残した論理のリレーションの子の列に現在の図の外部キーの印を戻す"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/DiagramMergeReconciler.cs",
                    "KeepUniqueConstraintNames",
                    2,
                    "取込のマージが、DB の一意制約の名前だけを現在の図から保ち、論理の一意制約の名前を渡さない"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/DiagramMergeReconciler.cs",
                    "CopyRelationship",
                    1,
                    "足し戻すリレーションの写しが論理の印を写す"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/SchemaSignature.cs",
                    "Compute",
                    1,
                    "図の構造の指紋がリレーションの論理の印を記録する（印だけを変えた取込でも置き換えの確認を出す）"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/SchemaSignature.cs",
                    "UniqueConstraintPart",
                    1,
                    "図の構造の指紋が一意制約の論理の印を記録する"
                )
            ) with
            {
                // 範囲が 6 つのプロジェクトを読んでいること（規則 provider-column-nullability-raw-reads と同じ範囲）
                MinimumFiles = 100,
            },
            // 取込警告の文言は SchemaImportWarningText.Describe（QuickER.Provider）が持ち、表示側は種別で分岐しない。種別で分岐する形
            // （switch のアームの定数パターン・is のパターン・case ラベル・== / != の比較）のうち SchemaImportWarningKind. を含むものを
            // 数える（種別を作る式＝方言のインポータの「"view" => ViewExcluded」の右辺は分岐ではない）
            SourceRule.Forbid(
                "schema-import-warning-kind-branches",
                "取込警告の文言は SchemaImportWarningText.Describe が持ち、表示側は種別で分岐しない",
                Src.Except(
                    "QuickER.Provider/",
                    "取込警告の文言の正本（SchemaImportWarningText）を持つプロジェクト"
                ),
                GuardFinder.Nodes(node =>
                    (
                        node is CaseSwitchLabelSyntax or ConstantPatternSyntax
                        || node.IsKind(SyntaxKind.EqualsExpression)
                        || node.IsKind(SyntaxKind.NotEqualsExpression)
                    )
                    && node.ToString()
                        .Contains("SchemaImportWarningKind.", StringComparison.Ordinal)
                        ? node.ToString().Split('\n')[0].Trim()
                        : null
                )
            ),
            // QuickER 自身が SQLite のファイルを開く接続は SqliteFileConnections.Create だけが作る（プールしない）。既定のプールつきの
            // 接続は閉じた後もファイルを開いたままにし、新規作成・取込・同期の直後に利用者がファイルを移動・削除できない。
            // 拾う形は SqliteConnection 型の生成（new SqliteConnection(…)・型を書かない new(…)）をシンボルで数える
            SourceRule.Forbid(
                "sqlite-file-connection-creations",
                "SQLite のファイルを開く接続は SqliteFileConnections.Create で作る（既定のプールつきの接続は閉じた後もファイルを掴む）",
                Src.Except(
                    "QuickER.Runtime.Sqlite/",
                    "生成コードのランタイムの接続は利用者のアプリの接続で、プールは利用者の接続文字列が決める"
                ),
                GuardFinder.Symbols(DescribeSqliteConnectionCreation),
                new GuardKnown(
                    SqliteFileConnectionsFile,
                    "new SqliteConnection",
                    1,
                    "唯一の作り手（Pooling=False を立てる）"
                )
            ) with
            {
                Witness = new(
                    SourceScope.Under("src/QuickER.Runtime.Sqlite"),
                    [
                        new(
                            "src/QuickER.Runtime.Sqlite/Runtime.Sqlite.g.cs",
                            "new SqliteConnection",
                            1,
                            "生成コードの接続ファクトリ（範囲の外の実在の生成を拾えること）"
                        ),
                    ]
                ),
            },
            // その唯一の作り手が、接続文字列のビルダーで Pooling を false にしていること（作り手を残したままプールへ戻すのを止める）
            SourceRule.Require(
                "sqlite-file-connection-pooling-off",
                "SqliteFileConnections.Create は接続文字列のビルダーで Pooling = false を立てる",
                SourceScope.Files("src", SqliteFileConnectionsFile),
                GuardFinder.Symbols(DescribeSqlitePoolingOff),
                new GuardKnown(
                    SqliteFileConnectionsFile,
                    "Pooling = false",
                    1,
                    "閉じた接続がファイルを閉じる（プールに残らない）"
                )
            ),
            // QuickER 自身が SQLite で結果を読まない文（DDL・PRAGMA）を実行するのは SqliteScripts.RunToEndAsync だけ（結果を最後まで読み切る）。Microsoft.Data.Sqlite の
            // ExecuteNonQuery は、行の無い表への ADD COLUMN … NOT NULL の後ろの文が断られると例外を出さずに後ろを飛ばし、同期の実行器が
            // 部分適用をコミットする。スクリプトが複数の文かは静的に見分けられないので、SQLite の接続を作り・使うプロジェクトでは
            // ExecuteNonQuery(Async) の呼び出しそのものを断る（1 文でも部品を通す）。拾う形は DbCommand・IDbCommand の
            // ExecuteNonQuery / ExecuteNonQueryAsync の呼び出しをシンボルで数える
            SourceRule.Forbid(
                "sqlite-script-executions",
                "SQLite で結果を読まない文（DDL・PRAGMA）を実行するのは SqliteScripts.RunToEndAsync（ExecuteNonQuery は断られた文の後ろを黙って飛ばすことがある）",
                SrcProjectsNamed(
                    "QuickER 自身の SQLite の接続は QuickER.Provider.Sqlite が作り（規則 sqlite-file-connection-creations）、Db.UI・Cli・Gui が使う。ほかの方言のプロジェクトの ExecuteNonQuery は範囲の外",
                    ["QuickER.Provider.Sqlite", "QuickER.Db.UI", "QuickER.Cli", "QuickER.Gui"]
                ),
                GuardFinder.Symbols(DescribeExecuteNonQuery)
            ) with
            {
                Witness = new(
                    SourceScope.Under("src/QuickER.Provider.MySql"),
                    [
                        new(
                            "src/QuickER.Provider.MySql/MySqlSchemaSyncExecutor.cs",
                            "ExecuteNonQuery",
                            2,
                            "MySQL の同期の実行器（範囲の外の実在の呼び出しを拾えること）"
                        ),
                    ]
                ),
            },
            // 利用者の DB の定義（sqlite_master の sql 列）を読む問い合わせは、取込の 3 つと実行器のトリガーの一覧だけ。どれも読んだ原文を
            // 1 つの CREATE 文かの判定（SqliteSchemaText）に通してから流す（書き換えた DB の原文の後ろの ATTACH・COMMIT・VACUUM INTO が
            // QuickER の接続で実行されないため＝4 回目の効果測定の 4XS1）。原文を読む所を足すと赤になり、判定を通すかをレビューで見る。
            // 拾う形は、sqlite_master／sqlite_schema から sql 列を選ぶ文字列リテラル（構文の節）
            SourceRule.Forbid(
                "sqlite-master-sql-reads",
                "sqlite_master の原文（sql 列）を読む所は、判定（SqliteSchemaText）を通す既知の 4 か所だけ",
                SrcProjectsNamed(
                    "QuickER 自身の SQLite の接続は QuickER.Provider.Sqlite が作り（規則 sqlite-file-connection-creations）、Db.UI・Cli・Gui が使う。生成コードのランタイムは利用者のアプリの接続で範囲の外",
                    ["QuickER.Provider.Sqlite", "QuickER.Db.UI", "QuickER.Cli", "QuickER.Gui"]
                ),
                GuardFinder.Nodes(DescribeSqliteMasterSqlRead),
                new GuardKnown(
                    SqliteSchemaImporterFile,
                    "TablesSql: sqlite_master sql",
                    1,
                    "表の原文（写しと再構築の属性の検出）。AcceptStatement が判定を通し、落ちた原文は流さずに取込警告で名指しする"
                ),
                new GuardKnown(
                    SqliteSchemaImporterFile,
                    "DependentObjectsSql: sqlite_master sql",
                    1,
                    "ビュー・トリガー・索引の原文（計画の段の写しと作り直しを止める物の判定）。AcceptStatement が判定を通す"
                ),
                new GuardKnown(
                    SqliteSchemaImporterFile,
                    "AuxiliaryObjectsSql: sqlite_master sql",
                    1,
                    "索引・トリガーの原文（再構築の同期スクリプトが作り直す補助オブジェクト）。判定に落ちた原文は補助オブジェクトに入れない"
                ),
                new GuardKnown(
                    "src/QuickER.Provider.Sqlite/SqliteTriggers.cs",
                    "ListSql: sqlite_master sql",
                    1,
                    "実行器・計画の段のトリガーの判定（利用者の DB の接続で原文を流す）。判定に落ちた原文は一覧に入れない"
                )
            ),
            // QuickER が開く SQLite の接続の作り手は、開くたびに添付できる DB の数の上限を 0 にする（ATTACH と、内部で添付する VACUUM INTO を
            // 断つ。原文の判定をすり抜けた文への多重の守り）。拾う形は SQLitePCL.raw.sqlite3_limit の呼び出しのうち、上限の種類が
            // SQLITE_LIMIT_ATTACHED で値が 0 の定数のもの
            SourceRule.Require(
                "sqlite-file-connection-attach-limit",
                "SqliteFileConnections は開いた接続の添付できる DB の数の上限（SQLITE_LIMIT_ATTACHED）を 0 にする",
                SourceScope.Files("src", SqliteFileConnectionsFile),
                GuardFinder.Symbols(DescribeSqliteAttachLimitOff),
                new GuardKnown(
                    SqliteFileConnectionsFile,
                    "sqlite3_limit(SQLITE_LIMIT_ATTACHED, 0)",
                    1,
                    "開くたびに ATTACH・VACUUM INTO を断る（QuickER は添付を使わない）"
                )
            ),
            // DDL・同期の名前の入口（SqlNameText）が名前を集める names.Add の 1 本ずつは、方言の DDL の表の名前の出どころの宣言
            // （DialectDdlRows.NameSources）と 1 対 1 に対応する。宣言が正本で、あるべき出現はそこから作る（写しを持たない）。
            // 足したのに宣言へ載せ忘れる（その出どころの行が無い）・消したのに宣言に残る（行が空振りする）の両方向を赤にする
            SourceRule.Require(
                "sql-name-text-name-sources",
                "SqlNameText の names.Add の 1 本ずつ（所属のメソッドと switch の腕の型・出どころの式・表の位置か・置き場所）が、方言の DDL の表の名前の出どころの宣言と一致する",
                SourceScope.Files("src", DialectDdlRows.NameSourceFile),
                GuardFinder.Nodes(DescribeNameSourceAdd),
                [
                    .. DialectDdlRows
                        .NameSources.GroupBy(source => source.What, StringComparer.Ordinal)
                        .Select(group => new GuardKnown(
                            DialectDdlRows.NameSourceFile,
                            group.Key,
                            group.Count(),
                            "方言の DDL の表が、この出どころだけへ表せない名前を差し込んだ行で入口が断ることを確かめる（経路 "
                                + string.Join(
                                    "・",
                                    group
                                        .SelectMany(source => source.Routes)
                                        .Select(route => route.Id)
                                )
                                + "）"
                        )),
                ]
            ),
            // 生成コードの双方向同期が端末の DB に作る物（表・索引・トリガー）の名前は、SQLite の取込が外す前置き
            // （SyncAuxiliaryNames.Prefix）で始める。テンプレートは依存ゼロのランタイムへ出すので名前を直書きで持ち、前置きで始まらない
            // 名前を作ると、スキーマ同期がその物を図に無い表の削除として差分に出し、全部を選んだ同期が消す。
            // 同期の節のテンプレートは利用者の表を作る文を持たない（作る物はどれも補助の物）ことを前提に、CREATE の文を全部数える。
            // 表・索引とトリガーは規則を分け、それぞれが種類ごとの読めた文の数の下限を持つ（下限は規則に 1 つだけ持てるため）
            SourceRule.Forbid(
                "sync-auxiliary-names-in-template",
                "双方向同期が端末の DB に作る表・索引の名前は SyncAuxiliaryNames.Prefix で始める（SQLite の取込がこの前置きで外す）",
                SourceScope.Files("src", SyncTemplateFile),
                GuardFinder.File(
                    GuardReader.Text,
                    file => FindSyncTemplateCreates(file, onlyNonAuxiliary: true, "TABLE", "INDEX")
                )
            ) with
            {
                // CREATE TABLE の名前を読めていること（いまは補助の表が 3 つ。読み方を誤ると何も拾わずに緑になる）
                Floor = new(
                    GuardFinder.File(
                        GuardReader.Text,
                        file => FindSyncTemplateCreates(file, onlyNonAuxiliary: false, "TABLE")
                    ),
                    3,
                    "同期のテンプレートの CREATE TABLE の文"
                ),
            },
            // 同期する表の変更を記録するトリガーの名前も、表・索引と同じ前置きで始める（双方向同期の補助の物の名前の規則）
            SourceRule.Forbid(
                "sync-auxiliary-trigger-names-in-template",
                "双方向同期が端末の DB に作るトリガーの名前は SyncAuxiliaryNames.Prefix で始める（SQLite の取込がこの前置きで外す）",
                SourceScope.Files("src", SyncTemplateFile),
                GuardFinder.File(
                    GuardReader.Text,
                    file => FindSyncTemplateCreates(file, onlyNonAuxiliary: true, "TRIGGER")
                )
            ) with
            {
                // CREATE TRIGGER の名前を読めていること（いまはトリガーを組む文が SyncLocalTracking.Create の 1 か所。
                // 読み方を誤ると何も拾わずに緑になる）
                Floor = new(
                    GuardFinder.File(
                        GuardReader.Text,
                        file => FindSyncTemplateCreates(file, onlyNonAuxiliary: false, "TRIGGER")
                    ),
                    1,
                    "同期のテンプレートの CREATE TRIGGER の文"
                ),
            },
            // SQLite の同期の作り直しは、作り直す表の一時の名前（SyncAuxiliaryNames.RebuildTablePrefix で始まる名前）を CREATE の前に
            // DROP TABLE IF EXISTS で消す。双方向同期の補助の物の名前がこの前置きで始まると、別の表の作り直しの一時の名前と重なり、
            // 作り直しが補助の物（未送信の変更の記録など）を消す。テンプレートの前置きで始まる語を全部読み、作り直しの前置きで始まる
            // 語を断る（表・索引・トリガー・セーブポイント・一時表のどれも）
            SourceRule.Forbid(
                "sync-auxiliary-names-not-rebuild-prefix",
                "双方向同期の補助の物の名前は SQLite の作り直しの一時の名前の前置き（SyncAuxiliaryNames.RebuildTablePrefix）で始めない",
                SourceScope.Files("src", SyncTemplateFile),
                GuardFinder.File(
                    GuardReader.Text,
                    file => FindSyncTemplateAuxiliaryWords(file, onlyRebuildPrefix: true)
                )
            ) with
            {
                // 前置きで始まる語を読めていること（いまは状態の表・行の表・トリガー・セーブポイントなどで 36 語）
                Floor = new(
                    GuardFinder.File(
                        GuardReader.Text,
                        file => FindSyncTemplateAuxiliaryWords(file, onlyRebuildPrefix: false)
                    ),
                    30,
                    "同期のテンプレートの補助の物の名前の語"
                ),
            },
            // 同期のエンジン（SyncEngine）が専用の接続を開くのは、実行の入口（RunExclusiveAsync＝実行の本体はその接続を
            // RunConnection で借りる）と未送信の一覧（GetPendingChangesAsync＝実行のロックの外で読む）の 2 か所だけで、接続を作るのは
            // 開くメソッド（OpenDedicatedAsync）の中の 1 か所だけ。3 か所目を足すと、1 回の実行が開く接続がその分だけ増え、開くたびの
            // 確認と PRAGMA が実行の中で繰り返される
            SourceRule.Require(
                "sync-dedicated-connection-openers",
                "同期のエンジンが専用の接続を開くのは実行の入口と未送信の一覧の 2 か所、作るのは開くメソッドの中の 1 か所だけ",
                SourceScope.Files("src", SyncTemplateFile),
                GuardFinder.File(GuardReader.Text, FindSyncDedicatedConnectionOpeners),
                new GuardKnown(
                    SyncTemplateFile,
                    "OpenDedicatedAsync(",
                    2,
                    "実行の入口（RunExclusiveAsync）と未送信の一覧（GetPendingChangesAsync）"
                ),
                new GuardKnown(
                    SyncTemplateFile,
                    "CreateDedicatedConnection(",
                    1,
                    "専用の接続を開くメソッド（OpenDedicatedAsync）の中"
                )
            ),
            // 前置きの正本は QuickER.Dialects の SyncAuxiliaryNames 1 つで、QuickER.Provider* は文字列で写さず SyncAuxiliaryNames を通す
            // （写すと、前置きを変えたときに取込の判定だけが古い前置きのまま残る）。文字列リテラルと補間の文字の部分のうち、前置きを
            // 大文字小文字を無視して含むものを数える（コメント・XmlDoc は数えない。.g.cs は読まない）
            SourceRule.Forbid(
                "sync-auxiliary-name-prefix-copies",
                "双方向同期の補助の物の名前の前置きは SyncAuxiliaryNames が持ち、QuickER.Provider* は文字列で写さない",
                Src.Within("QuickER.Provider"),
                GuardFinder.File(GuardReader.SyntaxNodes, FindSyncAuxiliaryPrefixLiterals)
            ) with
            {
                // 範囲が 6 つのプロジェクトを読んでいること（本体の QuickER.Provider だけなら 54 ファイル）
                MinimumFiles = 100,
                Witness = new(
                    SourceScope.Files("src", "src/QuickER.Dialects/SyncAuxiliaryNames.cs"),
                    [
                        new(
                            "src/QuickER.Dialects/SyncAuxiliaryNames.cs",
                            SyncAuxiliaryNames.Prefix,
                            1,
                            "前置きの正本の定数（範囲の外の実在のリテラルを拾えること）"
                        ),
                    ]
                ),
            },
            // 組み立て（Sync/Scheduling）とテーブル再構築の合成（Sync/TableRebuilds）は文の並びと再構築の定義
            // （TableRebuildPlan・表の定義の写し）だけを組み、差分の項目も警告も作らない。項目を作ると、文で表した計画の途中に
            // 差分の項目と印の形が戻り、警告を作ると、警告を決める段（組み立ての後の評価）と二重になる。型を書かない new() は拾わない
            SourceRule.Forbid(
                "sync-scheduling-builds-steps-only",
                "同期の計画の組み立て（Sync/Scheduling）とテーブル再構築の合成（Sync/TableRebuilds）は文と再構築の定義だけを組み、差分の項目も警告も作らない",
                SourceScope
                    .Under("src/QuickER.Provider")
                    .Within("Sync/Scheduling/")
                    .Within("Sync/TableRebuilds/"),
                GuardFinder.Nodes(SyncSchedulingBoundaries.DescribeItemOrWarningCreation)
            ) with
            {
                MinimumFiles = 21,
                Witness = new(
                    SourceScope.Files(
                        "src",
                        "src/QuickER.Provider/Sync/Selection/PlanSelection.cs",
                        "src/QuickER.Provider/Sync/Selection/PostSyncDifferenceItems.cs",
                        "src/QuickER.Provider/Sync/Selection/SelectionRules.TablesWithoutColumns.cs"
                    ),
                    [
                        new(
                            "src/QuickER.Provider/Sync/Selection/PlanSelection.cs",
                            "new SchemaDiffItem",
                            4,
                            "選択の前半が作り直しを展開した項目を作る所（範囲の外の実在の項目の生成を拾えること）"
                        ),
                        new(
                            "src/QuickER.Provider/Sync/Selection/PostSyncDifferenceItems.cs",
                            "new SchemaDiffItem",
                            3,
                            "選択の前半が同期後の状態の差の項目を作る所（範囲の外の実在の項目の生成を拾えること）"
                        ),
                        new(
                            "src/QuickER.Provider/Sync/Selection/SelectionRules.TablesWithoutColumns.cs",
                            "new SyncPlanWarning",
                            1,
                            "列の無い表の追加の名指し（範囲の外の実在の警告の生成を拾えること）"
                        ),
                    ]
                ),
            },
            // 同期の計画の評価の規則（AssessmentRules の Warn*＝選んだ項目・同期後の事実・DB の今の図から警告を作る）を呼ぶ所を数える。
            // 規則は警告の並びを返すだけで、積む順と重ね方は呼ぶ側が決める。呼ぶ所が増えると、同じ警告を 2 回積む・積む順が割れる。
            // 許すのは規則の表（AssessmentRules.All）の初期化子だけ。例外は無い。XmlDoc の cref と nameof の中の名前は数えない
            SourceRule.Forbid(
                "sync-assessment-rule-callers",
                "同期の計画の評価の規則（AssessmentRules の Warn*）は規則の表から流す",
                SourceScope.Under("src/QuickER.Provider"),
                GuardFinder.Nodes(SyncAssessmentRuleCalls.Describe)
            ) with
            {
                // 規則への参照を見つけられること（許す場所の参照も数える。いまは規則の表の要素 14）
                Floor = new(
                    GuardFinder.Nodes(SyncAssessmentRuleCalls.DescribeCandidate),
                    14,
                    "評価の規則への参照"
                ),
            },
            // 計画の評価（Sync/Assessment。テーブル再構築の警告の規則 2 つを含む）と計画器の入口（Sync/StepPlanner.cs。
            // 逐次 DDL の方言と再構築の方言の両方）と位置の状態（Sync/State/ConstraintState.cs）は、
            // 差分の項目を作らない（警告は作る）。項目を作ると、文で表した計画の途中に差分の項目と印の形が戻る。型を書かない new() は拾わない
            SourceRule.Forbid(
                "sync-assessment-builds-warnings-only",
                "同期の計画の評価（Sync/Assessment）と計画器の入口と位置の状態は、差分の項目を作らない（警告だけを作る）",
                SourceScope
                    .Under("src/QuickER.Provider")
                    .Within("Sync/Assessment/")
                    .Within("Sync/StepPlanner.cs")
                    .Within("Sync/State/ConstraintState.cs"),
                GuardFinder.Nodes(SyncSchedulingBoundaries.DescribeItemCreation)
            ) with
            {
                MinimumFiles = 26,
                Witness = new(
                    SourceScope.Files(
                        "src",
                        "src/QuickER.Provider/Sync/Selection/PlanSelection.cs",
                        "src/QuickER.Provider/Sync/Selection/PostSyncDifferenceItems.cs"
                    ),
                    [
                        new(
                            "src/QuickER.Provider/Sync/Selection/PlanSelection.cs",
                            "new SchemaDiffItem",
                            4,
                            "選択の前半が作り直しを展開した項目を作る所（範囲の外の実在の項目の生成を拾えること）"
                        ),
                        new(
                            "src/QuickER.Provider/Sync/Selection/PostSyncDifferenceItems.cs",
                            "new SchemaDiffItem",
                            3,
                            "選択の前半が同期後の状態の差の項目を作る所（範囲の外の実在の項目の生成を拾えること）"
                        ),
                    ]
                ),
            },
            // 計画器の入口（StepPlanner.Plan）を呼ぶのは、製品の入口（public の BuildPlan）の 1 か所だけ。ほかの所から呼ぶと、
            // 製品の計画と別の経路で計画を作る所が増える
            SourceRule.Forbid(
                "sync-step-planner-callers",
                "同期の計画の計画器の入口（StepPlanner.Plan）を呼ぶのは、製品の入口の 1 か所だけ",
                SourceScope.Under("src"),
                GuardFinder.Nodes(SyncSchedulingBoundaries.DescribeStepPlannerCall),
                new GuardKnown(
                    "src/QuickER.Provider/SyncPlanner.cs",
                    "BuildPlan: StepPlanner.Plan",
                    1,
                    "製品の入口（public の BuildPlan）が文の並びの計画を作って写す"
                )
            ),
            // 同期は、DB にある主キーを今の名前のまま付ける。既定名を直に組む所が同期の中に増えると、付ける文と名前の重なりの判定の
            // 答えが割れ、名前を付けた主キーが既定名に変わる
            SourceRule.Forbid(
                "sync-primary-key-name",
                "主キーの既定名（ConstraintNames.PrimaryKey）を組むのは、DDL の生成・名前の入力の判定と、同期の主キーの名前を答える PostSyncPrimaryKeyNames だけ",
                SourceScope.Under("src"),
                GuardFinder.Nodes(node =>
                    StaticMemberReferences.Describe(node, "ConstraintNames", "PrimaryKey")
                ),
                new GuardKnown(
                    "src/QuickER.Provider/Sync/State/PostSyncPrimaryKeyNames.cs",
                    "Effective: ConstraintNames.PrimaryKey",
                    1,
                    "DB に名前が無いとき（同期が作る表・主キーの無い表）の名前"
                ),
                new GuardKnown(
                    "src/QuickER.CodeGen.CSharp/NameInputRules.cs",
                    "FindForTable: ConstraintNames.PrimaryKey",
                    1,
                    "入力した表の名前から付く主キーの既定名が、ほかの制約とぶつかるか"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/SqlNameDuplicates.cs",
                    "CreatedConstraints: ConstraintNames.PrimaryKey",
                    1,
                    "DDL の入口が、図の中の制約名の重なりを断る"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/TableConstraintLineBuilder.cs",
                    "Build: ConstraintNames.PrimaryKey",
                    1,
                    "作る表の主キーの行"
                ),
                new GuardKnown(
                    "src/QuickER.Provider.Sqlite/SqliteDdlGenerator.cs",
                    "BuildPrimaryKeyConstraintLine: ConstraintNames.PrimaryKey",
                    1,
                    "作る表の主キーの行（SQLite の書き方）"
                )
            ),
            // 図の写しへ型の変換の計画を当てる（DiagramTypeConverter.Apply）のは、方言の切替の写しを作る 1 か所だけ。
            // CLI の quicker ddl と MCP の generate_ddl がこの 1 か所を共有するので、入口ごとに写すと、写しが関連・一意制約・
            // 採番の印・対象 DBMS のどれかを落とす入口ができ、GUI で切り替えて書き出した DDL とバイトが割れる。
            // GUI の切替は Undo の 1 履歴で ViewModel へ当てるので、この関数を通さない
            SourceRule.Forbid(
                "diagram-type-conversion-apply-callers",
                "図へ型の変換の計画を当てる（DiagramTypeConverter.Apply）のは、方言の切替の写しを作る 1 か所だけ",
                SourceScope.Under("src"),
                GuardFinder.Nodes(node =>
                    StaticMemberReferences.Describe(node, "DiagramTypeConverter", "Apply")
                ),
                new GuardKnown(
                    "src/QuickER.Provider/DiagramDialectSwitch.cs",
                    "Switch: DiagramTypeConverter.Apply",
                    1,
                    "CLI と MCP の DDL の入口が共有する方言の切替の写しへ、型の変換を当てる"
                )
            ),
            // 生成コードのトランザクションは using で受けず、finally から SqlTransactions.DisposeQuietlyAsync で破棄する。
            // using の破棄（と素の DisposeAsync）は、網が壊した接続で巻き戻しに失敗して投げ、運んでいる元の例外（網の失敗）を置き換える
            SourceRule.Forbid(
                "template-transaction-using",
                "生成テンプレートはトランザクションを using で受けず、破棄は SqlTransactions.DisposeQuietlyAsync を通す",
                RuntimeTemplates,
                GuardFinder.File(GuardReader.Text, FindTemplateTransactionDisposals)
            ) with
            {
                // 範囲が生成テンプレートの部品を読んでいること（トランザクションを始める所は部品 04・05・08 に 9 か所）
                Floor = new(
                    GuardFinder.File(GuardReader.Text, FindTemplateTransactionBegins),
                    9,
                    "トランザクションを始める呼び出し"
                ),
            },
            // グラフ保存がカスケードの子をたどる所は GraphSaveWalk を通す。子を直に読んで再帰すると、自己参照の表で自分の下に自分を
            // 持つ行（GetAllAsync の一覧を木に組むとできる）の保存が、スタックを使い切ってプロセスごと落ちる。リモートでは、
            // クライアントが数えた行と本文の行の数もずれる
            SourceRule.Forbid(
                "template-cascade-children-callers",
                "生成テンプレートでカスケードの子を直に読むのは、訪問済みの行を自分で数えるか 1 段しか見ない所だけ（ほかは GraphSaveWalk を通す）",
                RuntimeTemplates,
                GuardFinder.File(GuardReader.Text, FindTemplateCascadeChildrenCalls),
                new(
                    "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_02_Entities.scriban",
                    "EntityBaseCore: EnumerateCascadeChildren",
                    1,
                    "MarkAdded（印を付けた行の集合を持つ）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_02_Entities.scriban",
                    "GraphSaveWalk: EnumerateCascadeChildren",
                    2,
                    "歩きの正本（上にある行を飛ばす ChildrenOf と、見た行の集合を持つ HasChangesBelow）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_02_Entities.scriban",
                    "GraphConsistency: EnumerateCascadeChildren",
                    3,
                    "Collect（着いた行の集合で止まる・2 か所）と WrittenOnBothPaths（1 段だけ見て GraphSaveWalk へ渡す）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban",
                    "EditModelCollection: EnumerateCascadeChildren",
                    1,
                    "EditModel の受け入れが、親の子を 1 段だけ読む"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban",
                    "GraphSaveOperations: EnumerateCascadeChildren",
                    1,
                    "子の読み方の既定（1 段だけ読んで GraphSaveWalk.ChildrenOf へ渡す。EF Core 版だけが写しを渡す）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_08_EfCore.scriban",
                    "NavigationSnapshot: EnumerateCascadeChildren",
                    2,
                    "登録の前の子の並びの写し（写した行の集合で止まる Take と、1 段だけ答える ChildrenOf）"
                )
            ),
        ];

    /// <summary>生成コードの正本の Scriban の部品</summary>
    private static SourceScope RuntimeTemplates =>
        SourceScope
            .Under("src", ".scriban")
            .Within("QuickER.CodeGen.CSharp/Templates/CSharpRuntime/");

    /// <summary>
    /// トランザクションを using で受ける書き方（<c>await using var</c>・<c>using var</c>・<c>using (var</c>・<c>await using (var</c>。
    /// 変数名に Transaction / transaction を含むもの）
    /// </summary>
    private static readonly Regex TemplateTransactionUsing = new(
        @"\busing\s*(?:\(\s*)?var\s+(\w*[Tt]ransaction\w*)\s*=",
        RegexOptions.CultureInvariant
    );

    /// <summary>変数名に Transaction / transaction を含むものの <c>DisposeAsync(</c> の呼び出し</summary>
    private static readonly Regex TemplateTransactionDisposeAsync = new(
        @"\b(\w*[Tt]ransaction\w*)\??\.DisposeAsync\(",
        RegexOptions.CultureInvariant
    );

    /// <summary>トランザクションを始める呼び出し（<c>BeginTransaction(</c>・<c>BeginTransactionAsync(</c>）</summary>
    private static readonly Regex TemplateTransactionBegin = new(
        @"\.BeginTransaction(?:Async)?\(",
        RegexOptions.CultureInvariant
    );

    /// <summary>
    /// トランザクションを using で受ける書き方（何かは「using var 変数名」）と、<c>SqlTransactions</c> のクラスの外での
    /// トランザクションの <c>DisposeAsync(</c>（何かは「変数名.DisposeAsync(」）
    /// </summary>
    /// <remarks>
    /// <c>SqlTransactions</c> のクラスの本体は、宣言の行から次の 1 桁目の <c>}</c> までとする（テンプレートの型は 1 桁目で閉じる）。
    /// </remarks>
    private static IEnumerable<GuardFinding> FindTemplateTransactionDisposals(GuardFile file)
    {
        var text = file.Text;
        var classStart = text.IndexOf("static class SqlTransactions", StringComparison.Ordinal);
        var classEnd =
            classStart < 0 ? -1 : text.IndexOf("\n}", classStart, StringComparison.Ordinal);
        var findings = new List<(int Index, string What)>();

        foreach (Match match in TemplateTransactionUsing.Matches(text))
        {
            findings.Add((match.Index, $"using var {match.Groups[1].Value}"));
        }

        foreach (Match match in TemplateTransactionDisposeAsync.Matches(text))
        {
            if (classStart >= 0 && match.Index > classStart && match.Index < classEnd)
            {
                continue;
            }

            findings.Add((match.Index, $"{match.Groups[1].Value}.DisposeAsync("));
        }

        return findings
            .OrderBy(finding => finding.Index)
            .Select(finding => new GuardFinding(finding.What, file.LineAt(finding.Index)));
    }

    /// <summary>カスケードの子を直に読む呼び出し（宣言と cref は受け手の <c>.</c> が無いか括弧が続かないので当たらない）</summary>
    private static readonly Regex TemplateCascadeChildrenCall = new(
        @"\w\s*\.EnumerateCascadeChildren\(",
        RegexOptions.CultureInvariant
    );

    /// <summary>テンプレートの型の宣言（1 桁目か、型の中の 5 桁目から始まるもの）</summary>
    private static readonly Regex TemplateClassDeclaration = new(
        @"^(?:    )?(?! |//)[^\n(;""]*\bclass (\w+)",
        RegexOptions.CultureInvariant | RegexOptions.Multiline
    );

    /// <summary>カスケードの子を直に読む呼び出し（何かは「直前に宣言した型: EnumerateCascadeChildren」）</summary>
    private static IEnumerable<GuardFinding> FindTemplateCascadeChildrenCalls(GuardFile file)
    {
        var classes = TemplateClassDeclaration.Matches(file.Text);

        foreach (Match match in TemplateCascadeChildrenCall.Matches(file.Text))
        {
            var owner = classes.LastOrDefault(declared => declared.Index < match.Index);
            yield return new GuardFinding(
                $"{owner?.Groups[1].Value}: EnumerateCascadeChildren",
                file.LineAt(match.Index)
            );
        }
    }

    /// <summary>トランザクションを始める呼び出し（空振りの検知の候補）</summary>
    private static IEnumerable<GuardFinding> FindTemplateTransactionBegins(GuardFile file)
    {
        foreach (Match match in TemplateTransactionBegin.Matches(file.Text))
        {
            yield return new GuardFinding("BeginTransaction", file.LineAt(match.Index));
        }
    }

    /// <summary>生成コードの双方向同期のテンプレートの部品</summary>
    private const string SyncTemplateFile =
        "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_10_Sync.scriban";

    /// <summary>
    /// 同期のエンジンの専用の接続を開くメソッドの呼び出し（宣言の <c>OpenDedicatedAsync(CancellationToken …</c> は拾わない）と、
    /// 専用の接続を作る呼び出し（XmlDoc の <c>cref</c> のように括弧の続かない綴りは拾わない）
    /// </summary>
    private static readonly Regex SyncDedicatedConnectionOpener = new(
        @"\b(?:OpenDedicatedAsync\((?!CancellationToken\s)|CreateDedicatedConnection\()",
        RegexOptions.CultureInvariant
    );

    /// <summary>専用の接続を開く・作る呼び出しの出現（何かは「メソッド名(」）</summary>
    private static IEnumerable<GuardFinding> FindSyncDedicatedConnectionOpeners(GuardFile file)
    {
        foreach (Match match in SyncDedicatedConnectionOpener.Matches(file.Text))
        {
            var what = match.Value.StartsWith("Open", StringComparison.Ordinal)
                ? "OpenDedicatedAsync("
                : "CreateDedicatedConnection(";

            yield return new GuardFinding(what, file.LineAt(match.Index));
        }
    }

    /// <summary>
    /// CREATE [UNIQUE] TABLE / INDEX / TRIGGER [IF NOT EXISTS] の直後の名前（名前の代わりに IF が続く形＝文の綴りだけを書いた XmlDoc は拾わない。
    /// 引用符・補間の印もそのまま名前として読む）
    /// </summary>
    private static readonly Regex SyncTemplateCreateStatement = new(
        @"\bCREATE\s+(?:UNIQUE\s+)?(TABLE|INDEX|TRIGGER)\s+(?:IF\s+NOT\s+EXISTS\s+)?(?!IF\b)([^\s(]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled
    );

    /// <summary>CREATE の文の種類と名前（何かは「種類 名前」。種類は大文字）</summary>
    /// <param name="file">テンプレート</param>
    /// <param name="onlyNonAuxiliary">前置きで始まらない名前だけを返すか</param>
    /// <param name="kinds">返す種類</param>
    private static IEnumerable<GuardFinding> FindSyncTemplateCreates(
        GuardFile file,
        bool onlyNonAuxiliary,
        params string[] kinds
    )
    {
        foreach (Match match in SyncTemplateCreateStatement.Matches(file.Text))
        {
            var kind = match.Groups[1].Value.ToUpperInvariant();
            var name = match.Groups[2].Value;

            if (!kinds.Contains(kind, StringComparer.Ordinal))
            {
                continue;
            }

            if (
                onlyNonAuxiliary
                && SyncAuxiliaryNames.IsAuxiliary(name.Trim('\\', '"', '[', ']', '`'))
            )
            {
                continue;
            }

            yield return new GuardFinding($"{kind} {name}", file.LineAt(match.Index));
        }
    }

    /// <summary>
    /// <see cref="SyncAuxiliaryNames.Prefix"/> で始まる語（大文字小文字を無視・語の途中から始まるものは拾わない）
    /// </summary>
    private static readonly Regex SyncTemplateAuxiliaryWord = new(
        @"(?<![\w])" + Regex.Escape(SyncAuxiliaryNames.Prefix) + @"\w*",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled
    );

    /// <summary>テンプレートの補助の物の名前の語（何かは語そのもの）</summary>
    /// <param name="file">テンプレート</param>
    /// <param name="onlyRebuildPrefix"><see cref="SyncAuxiliaryNames.RebuildTablePrefix"/> で始まる語だけを返すか</param>
    private static IEnumerable<GuardFinding> FindSyncTemplateAuxiliaryWords(
        GuardFile file,
        bool onlyRebuildPrefix
    )
    {
        foreach (Match match in SyncTemplateAuxiliaryWord.Matches(file.Text))
        {
            if (onlyRebuildPrefix && !SyncAuxiliaryNames.IsRebuildTable(match.Value))
            {
                continue;
            }

            yield return new GuardFinding(match.Value, file.LineAt(match.Index));
        }
    }

    /// <summary>
    /// 文字列リテラル（逐語・生の文字列を含む）と補間の文字の部分のうち、<see cref="SyncAuxiliaryNames.Prefix"/> を
    /// 大文字小文字を無視して含むもの（何かは値の 1 行目の先頭 60 文字。.g.cs は読まない）
    /// </summary>
    private static IEnumerable<GuardFinding> FindSyncAuxiliaryPrefixLiterals(GuardFile file)
    {
        if (file.RelativePath.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase))
        {
            yield break;
        }

        foreach (var node in file.Nodes)
        {
            var value = node switch
            {
                LiteralExpressionSyntax literal
                    when literal.IsKind(SyntaxKind.StringLiteralExpression)
                        || literal.IsKind(SyntaxKind.Utf8StringLiteralExpression) => literal
                    .Token
                    .ValueText,
                InterpolatedStringTextSyntax text => text.TextToken.ValueText,
                _ => null,
            };

            if (
                value is null
                || !value.Contains(SyncAuxiliaryNames.Prefix, StringComparison.OrdinalIgnoreCase)
            )
            {
                continue;
            }

            var firstLine = value.Split('\n')[0].Trim();

            yield return new GuardFinding(
                firstLine.Length > 60 ? firstLine[..60] : firstLine,
                node.GetLocation().GetLineSpan().StartLinePosition.Line + 1
            );
        }
    }

    /// <summary>名前の入口の置き場所の関数と、例外文の置き場所の表記</summary>
    private static readonly IReadOnlyDictionary<string, string> NameSourceLocations =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["TableLocation"] = "TABLE",
            ["TableSchemaLocation"] = "SCHEMA",
            ["ColumnLocation"] = "COLUMN",
            ["PrimaryKeyLocation"] = "PRIMARY KEY",
            ["UniqueLocation"] = "UNIQUE",
            ["ForeignKeyLocation"] = "FOREIGN KEY",
        };

    /// <summary>
    /// 節が <c>names.Add(...)</c> の呼び出しなら <c>{メソッド}[/{腕の型}]: names.Add({式}, {表の位置か}, {置き場所})</c>
    /// （<see cref="DdlNameSource.What"/> と同じ表記。形が違えば節のテキストを添えて、宣言に無い出現にする）
    /// </summary>
    private static string? DescribeNameSourceAdd(SyntaxNode node)
    {
        if (
            node
            is not InvocationExpressionSyntax
            {
                Expression: MemberAccessExpressionSyntax
                {
                    Name.Identifier.Text: "Add",
                    Expression: IdentifierNameSyntax { Identifier.Text: "names" },
                },
            } invocation
        )
        {
            return null;
        }

        var method =
            invocation
                .Ancestors()
                .OfType<MethodDeclarationSyntax>()
                .FirstOrDefault()
                ?.Identifier.Text
            ?? "?";

        // switch 文の腕の中なら、腕が振り分ける型の名前をメソッドに添える（腕ごとに同じ綴りの式が現れるので、どの腕の出どころかを鍵に含める）
        var arm = invocation
            .Ancestors()
            .TakeWhile(ancestor => ancestor is not MethodDeclarationSyntax)
            .OfType<SwitchSectionSyntax>()
            .FirstOrDefault()
            ?.Labels.FirstOrDefault();

        if (arm is not null)
        {
            method += "/" + NameSourceArm(arm);
        }

        if (
            invocation.ArgumentList.Arguments
                is not [{ Expression: BaseObjectCreationExpressionSyntax creation }]
            || creation.ArgumentList?.Arguments is not [var name, var isTable, var locate]
        )
        {
            return $"{method}: 形の違う names.Add {invocation}";
        }

        var locateFunction = locate
            .Expression.DescendantNodesAndSelf()
            .OfType<IdentifierNameSyntax>()
            .Select(identifier => identifier.Identifier.Text)
            .FirstOrDefault(NameSourceLocations.ContainsKey);
        var location = locateFunction is null
            ? locate.Expression.ToString()
            : NameSourceLocations[locateFunction];

        return $"{method}: names.Add({name.Expression}, {isTable.Expression}, {location})";
    }

    /// <summary>switch 文の腕の最初のラベルが振り分ける型の名前（型のパターンでなければラベルのテキスト）</summary>
    private static string NameSourceArm(SwitchLabelSyntax label) =>
        label is CasePatternSwitchLabelSyntax { Pattern: var pattern }
            ? pattern switch
            {
                DeclarationPatternSyntax declaration => declaration.Type.ToString(),
                TypePatternSyntax type => type.Type.ToString(),
                RecursivePatternSyntax { Type: { } type } => type.ToString(),
                _ => label.ToString(),
            }
            : label.ToString();

    /// <summary>SQLite のファイルを開く接続の唯一の作り手</summary>
    private const string SqliteSchemaImporterFile =
        "src/QuickER.Provider.Sqlite/SqliteSchemaImporter.cs";

    /// <summary>sqlite_master／sqlite_schema から sql 列を選ぶ問い合わせ（大文字小文字を問わない）</summary>
    private static readonly Regex SqliteMasterSqlSelect = new(
        @"\bSELECT\b(?<cols>.*?)\bFROM\s+(?:main\.)?(?:sqlite_master|sqlite_schema)\b",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant
    );

    /// <summary>選ぶ列に sql 列（ほかの語の一部でない <c>sql</c>）がある</summary>
    private static readonly Regex SqlColumn = new(
        @"(?<![.\w])sql(?!\w)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    );

    /// <summary>
    /// 節が sqlite_master／sqlite_schema から sql 列を選ぶ文字列リテラルなら「含む宣言の名前: sqlite_master sql」
    /// </summary>
    private static string? DescribeSqliteMasterSqlRead(SyntaxNode node)
    {
        if (
            node is not LiteralExpressionSyntax literal
            || !literal.IsKind(SyntaxKind.StringLiteralExpression)
        )
        {
            return null;
        }

        var match = SqliteMasterSqlSelect.Match(literal.Token.ValueText);

        if (!match.Success || !SqlColumn.IsMatch(match.Groups["cols"].Value))
        {
            return null;
        }

        var owner =
            node.Ancestors().OfType<VariableDeclaratorSyntax>().FirstOrDefault()?.Identifier.Text
            ?? node.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.Text
            ?? "?";
        return $"{owner}: sqlite_master sql";
    }

    /// <summary>
    /// 節が <c>SQLitePCL.raw.sqlite3_limit</c> の呼び出しで、上限の種類が <c>SQLITE_LIMIT_ATTACHED</c>・値が 0 の定数なら
    /// <c>sqlite3_limit(SQLITE_LIMIT_ATTACHED, 0)</c>
    /// </summary>
    private static string? DescribeSqliteAttachLimitOff(SemanticModel model, SyntaxNode node) =>
        node
            is InvocationExpressionSyntax
            {
                ArgumentList.Arguments: { Count: 3 } arguments
            } invocation
        && model.GetSymbolInfo(invocation).Symbol is IMethodSymbol { Name: "sqlite3_limit" } method
        && method.ContainingType.ToDisplayString() == "SQLitePCL.raw"
        && model.GetConstantValue(arguments[1].Expression) is { HasValue: true, Value: 7 }
        && model.GetConstantValue(arguments[2].Expression) is { HasValue: true, Value: 0 }
            ? "sqlite3_limit(SQLITE_LIMIT_ATTACHED, 0)"
            : null;

    private const string SqliteFileConnectionsFile =
        "src/QuickER.Provider.Sqlite/SqliteFileConnections.cs";

    /// <summary>節が <c>Microsoft.Data.Sqlite.SqliteConnection</c> の生成なら <c>new SqliteConnection</c></summary>
    private static string? DescribeSqliteConnectionCreation(SemanticModel model, SyntaxNode node) =>
        node is BaseObjectCreationExpressionSyntax creation
        && model.GetTypeInfo(creation).Type?.ToDisplayString()
            == "Microsoft.Data.Sqlite.SqliteConnection"
            ? "new SqliteConnection"
            : null;

    /// <summary>
    /// 節が ADO.NET のコマンド（<c>System.Data.Common.DbCommand</c> の派生か <c>System.Data.IDbCommand</c>）の
    /// <c>ExecuteNonQuery</c> / <c>ExecuteNonQueryAsync</c> の呼び出しなら <c>ExecuteNonQuery</c>
    /// </summary>
    private static string? DescribeExecuteNonQuery(SemanticModel model, SyntaxNode node)
    {
        if (
            node is not InvocationExpressionSyntax invocation
            || model.GetSymbolInfo(invocation).Symbol
                is not IMethodSymbol { Name: "ExecuteNonQuery" or "ExecuteNonQueryAsync" } method
        )
        {
            return null;
        }

        for (var type = method.ContainingType; type is not null; type = type.BaseType)
        {
            if (
                type.ToDisplayString() is "System.Data.Common.DbCommand" or "System.Data.IDbCommand"
            )
            {
                return "ExecuteNonQuery";
            }
        }

        return method.ContainingType.AllInterfaces.Any(i =>
            i.ToDisplayString() == "System.Data.IDbCommand"
        )
            ? "ExecuteNonQuery"
            : null;
    }

    /// <summary>
    /// 節が <c>SqliteConnectionStringBuilder.Pooling</c> へ定数の <see langword="false"/> を代入する式なら <c>Pooling = false</c>
    /// </summary>
    private static string? DescribeSqlitePoolingOff(SemanticModel model, SyntaxNode node) =>
        node is AssignmentExpressionSyntax assignment
        && assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)
        && model.GetSymbolInfo(assignment.Left).Symbol
            is IPropertySymbol { Name: "Pooling" } property
        && property.ContainingType.ToDisplayString()
            == "Microsoft.Data.Sqlite.SqliteConnectionStringBuilder"
        && model.GetConstantValue(assignment.Right) is { HasValue: true, Value: false }
            ? "Pooling = false"
            : null;

    /// <summary>src のうち、名前を挙げたプロジェクトだけ（挙げたプロジェクトのフォルダが無ければ例外＝範囲の書き間違い）</summary>
    /// <param name="reason">ほかのプロジェクトを除く理由（範囲の形）</param>
    /// <param name="names">プロジェクトのフォルダの名前</param>
    private static SourceScope SrcProjectsNamed(string reason, IReadOnlyList<string> names)
    {
        var missing = names
            .Where(name =>
                !System.IO.Directory.Exists(
                    System.IO.Path.Combine(SourceFiles.RepositoryRoot, "src", name)
                )
            )
            .ToList();

        return missing.Count > 0
            ? throw new InvalidOperationException(
                $"範囲に挙げたプロジェクトが無い: {string.Join(", ", missing)}"
            )
            : SrcProjectsWhere(reason, name => names.Contains(name, StringComparer.Ordinal));
    }

    /// <summary>1 行ずつ正規表現を当て、一致した行ごとに 1 件（何かは最初に一致した表記の空白を詰めたもの）</summary>
    private static IEnumerable<GuardFinding> FindLineMatches(GuardFile file, Regex pattern)
    {
        var lines = file.Text.Split('\n');

        for (var i = 0; i < lines.Length; i++)
        {
            if (pattern.Match(lines[i]) is { Success: true } match)
            {
                yield return new GuardFinding(Regex.Replace(match.Value, @"\s+", " "), i + 1);
            }
        }
    }

    /// <summary>本文の部分文字列の出現（重ならない数え方。何かはその文字列）</summary>
    private static IEnumerable<GuardFinding> FindOccurrences(GuardFile file, string value)
    {
        for (
            var index = file.Text.IndexOf(value, StringComparison.Ordinal);
            index >= 0;
            index = file.Text.IndexOf(value, index + value.Length, StringComparison.Ordinal)
        )
        {
            yield return new GuardFinding(value, file.LineAt(index));
        }
    }

    /// <summary>-- コメントを組み立てる文の、SqlComment.Sanitize を通さない補間穴（何かは穴の式）</summary>
    private static IEnumerable<GuardFinding> FindUnsanitizedCommentHoles(GuardFile file)
    {
        foreach (var (statement, start) in SplitSqlStatements(file.Text))
        {
            if (!SqlCommentStringLiteral.IsMatch(statement))
            {
                continue;
            }

            var line = file.LineAt(FirstCodeIndex(file.Text, start));

            foreach (
                Match hole in SqlCommentInterpolationHole.Matches(StringLiteralBodies(statement))
            )
            {
                var expression = hole.Groups[1].Value.Trim();

                if (!expression.Contains("SqlComment.Sanitize(", StringComparison.Ordinal))
                {
                    yield return new GuardFinding(expression, line);
                }
            }
        }
    }

    /// <summary>位置から空白と行コメントを飛ばした、文の最初のコードの位置（報告の行に使う）</summary>
    private static int FirstCodeIndex(string text, int start)
    {
        var index = start;

        while (index < text.Length)
        {
            if (char.IsWhiteSpace(text[index]))
            {
                index++;
            }
            else if (text[index] == '/' && index + 1 < text.Length && text[index + 1] == '/')
            {
                var end = text.IndexOf('\n', index);
                index = end < 0 ? text.Length : end;
            }
            else
            {
                break;
            }
        }

        return index;
    }

    /// <summary>
    /// 文に含まれる文字列リテラルの中身だけを連結して返す（補間穴の抽出対象を文字列の内側に限るため）
    /// </summary>
    /// <remarks>
    /// 文はコードブロックの <c>{</c> <c>}</c> をまたぐので、文そのものから補間穴を探すと C# の波括弧を
    /// 穴と誤認する。リテラルの中身だけを取り出してから数える。
    /// </remarks>
    private static string StringLiteralBodies(string statement)
    {
        var bodies = new StringBuilder();
        var inString = false;
        var inVerbatim = false;

        for (var i = 0; i < statement.Length; i++)
        {
            var ch = statement[i];

            if (!inString)
            {
                if (ch == '@' && i + 1 < statement.Length && statement[i + 1] == '"')
                {
                    inString = true;
                    inVerbatim = true;
                    i++;
                }
                else if (ch == '"')
                {
                    inString = true;
                    inVerbatim = false;
                }

                continue;
            }

            if (!inVerbatim && ch == '\\' && i + 1 < statement.Length)
            {
                i++;
                continue;
            }

            if (inVerbatim && ch == '"' && i + 1 < statement.Length && statement[i + 1] == '"')
            {
                i++;
                continue;
            }

            if (ch == '"')
            {
                inString = false;
                bodies.Append('\n');
                continue;
            }

            bodies.Append(ch);
        }

        return bodies.ToString();
    }

    /// <summary>
    /// ソースを文（<c>;</c> 区切り）へ分割する（文の本文と、文の始まりの位置）。文字列リテラル・文字リテラル・コメントの中の
    /// <c>;</c> は区切りにしない
    /// </summary>
    /// <remarks>
    /// 補間文字列は複数行へ折り返され、続きの行にも補間穴が現れる（<c>+ $"{Sanitize(x)} -&gt; "</c>）。
    /// 行単位で見ると続きの行を取りこぼすため、文単位で束ねてから穴を数える。
    /// </remarks>
    private static IEnumerable<(string Text, int Start)> SplitSqlStatements(string text)
    {
        var statement = new StringBuilder();
        var start = 0;
        var inString = false;
        var inVerbatimString = false;
        var inChar = false;
        var inLineComment = false;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];

            if (inLineComment)
            {
                // コメント本文は検査対象に含めない（説明文の {…} を補間穴と誤認しないため）
                if (ch is '\n')
                {
                    inLineComment = false;
                    statement.Append(ch);
                }

                continue;
            }

            if (inVerbatimString)
            {
                // 逐語的文字列では \ はただの文字で、"" が " のエスケープになる
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    statement.Append(ch).Append(text[i + 1]);
                    i++;
                    continue;
                }

                if (ch == '"')
                {
                    inVerbatimString = false;
                }

                statement.Append(ch);
                continue;
            }

            if (inString)
            {
                if (ch == '\\' && i + 1 < text.Length)
                {
                    statement.Append(ch).Append(text[i + 1]);
                    i++;
                    continue;
                }

                if (ch == '"')
                {
                    inString = false;
                }

                statement.Append(ch);
                continue;
            }

            if (inChar)
            {
                if (ch == '\\' && i + 1 < text.Length)
                {
                    statement.Append(ch).Append(text[i + 1]);
                    i++;
                    continue;
                }

                if (ch == '\'')
                {
                    inChar = false;
                }

                statement.Append(ch);
                continue;
            }

            switch (ch)
            {
                case '@' when i + 1 < text.Length && text[i + 1] == '"':
                    inVerbatimString = true;
                    statement.Append(ch).Append(text[i + 1]);
                    i++;
                    continue;
                case '"':
                    inString = true;
                    break;
                case '\'':
                    inChar = true;
                    break;
                case '/' when i + 1 < text.Length && text[i + 1] == '/':
                    inLineComment = true;
                    break;
                case ';':
                    yield return (statement.ToString(), start);
                    statement.Clear();
                    start = i + 1;
                    continue;
            }

            statement.Append(ch);
        }

        if (statement.Length > 0)
        {
            yield return (statement.ToString(), start);
        }
    }
}
