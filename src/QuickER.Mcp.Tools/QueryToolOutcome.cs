using QuickER.CodeGen.CSharp.Queries;
using QuickER.Model;

namespace QuickER.Mcp.Tools;

/// <summary>
/// 名前付きクエリツール（set_query / list_queries / remove_query）の実行結果を表す構造化型
/// </summary>
/// <remarks>
/// <para>
/// <see cref="QueryToolCore"/> が返す「面（MCP / 内蔵チャット）に依らない結果」。表示文字列は一切含めず、
/// 成否・状態・エラー／警告の種別（<see cref="QueryToolDiagnostic"/>）・成功時の結果データだけを持つ。
/// 文字列化（英語 / 日本語）は面側のフォーマッタ（<see cref="QueryToolEnglishFormatter"/> 等）の責務。
/// </para>
/// <para>
/// DSL パーサ・生 SQL アナライザの診断も文字列化せず、描画前の <see cref="QueryDiagnosticText"/>（資源キー＋
/// 書式引数）のまま <see cref="QueryToolDiagnostic.DetailText"/> に載せて面へ渡す。MCP 面は英語固定・
/// 内蔵チャット面は UI 言語追従で描画するため、コアの時点では言語を決められない。
/// </para>
/// </remarks>
public sealed class QueryToolOutcome
{
    /// <summary>操作全体の成否（成功時のみ呼び出し側は保存する）</summary>
    public bool Success => Status == QueryToolStatus.Success;

    /// <summary>結果状態（成功・各種失敗の区別）。フォーマッタが整形の型を選ぶ判別子</summary>
    public QueryToolStatus Status { get; init; }

    /// <summary>対象テーブル名（入力そのまま。set / remove の文脈で使用）</summary>
    public string? TableName { get; init; }

    /// <summary>対象クエリ名（入力そのまま。set / remove の文脈で使用）</summary>
    public string? QueryName { get; init; }

    /// <summary>set_query 成功時: 既存を置換したなら true（Updated）、新規追加なら false（Added）</summary>
    public bool WasUpdate { get; init; }

    /// <summary>set_query 成功時の戻り形（表示は面側で小文字化する）</summary>
    public QueryReturnShape? Returns { get; init; }

    /// <summary>set_query 成功時の実装方式（表示は面側で小文字化する）</summary>
    public QueryImplementationKind? Implementation { get; init; }

    /// <summary>
    /// 検証失敗（<see cref="QueryToolStatus.ValidationFailed"/>）時のエラー一覧。累積順を保持する
    /// </summary>
    public IReadOnlyList<QueryToolDiagnostic> Errors { get; init; } = [];

    /// <summary>set_query 成功時の警告一覧（保存は継続するが定義ミスの兆候）。累積順を保持する</summary>
    public IReadOnlyList<QueryToolDiagnostic> Warnings { get; init; } = [];

    /// <summary>
    /// set_query で既存を書き換えたときの知らせ（据え置いた SQL・消した SQL・渡さなかったために消えた項目）。定義の誤りではないので警告と分ける
    /// </summary>
    public IReadOnlyList<QueryToolDiagnostic> Notes { get; init; } = [];

    /// <summary>
    /// remove_query 成功時: どのテーブルにも属さないクエリ（属していたテーブルが図に無い）を消した件数。
    /// 通常のテーブルのクエリを消したときは 0
    /// </summary>
    public int RemovedOrphans { get; init; }

    /// <summary>list_queries 成功時の一覧データ（それ以外は null）</summary>
    public QueryListing? Listing { get; init; }
}

/// <summary>名前付きクエリツールの結果状態</summary>
public enum QueryToolStatus
{
    /// <summary>成功</summary>
    Success,

    /// <summary>必須引数（table_name / query_name）が欠落している</summary>
    MissingArgument,

    /// <summary>returns の指定が無い、または不正</summary>
    InvalidReturns,

    /// <summary>implementation の指定が不正</summary>
    InvalidImplementation,

    /// <summary>指定テーブルが見つからない</summary>
    TableNotFound,

    /// <summary>構造・DSL・生 SQL 検証に失敗した（<see cref="QueryToolOutcome.Errors"/> に詳細）</summary>
    ValidationFailed,

    /// <summary>remove_query・list_queries で対象クエリが見つからない</summary>
    QueryNotFound,

    /// <summary>list_queries で table_name なしに query_name を渡した（クエリ名は表の中でだけ一意）</summary>
    ListQueryRequiresTable,
}

/// <summary>
/// 名前付きクエリ検証の診断 1 件（エラー／警告共通）。表示文字列ではなく「種別＋プレースホルダ値」で保持する
/// </summary>
/// <param name="Code">診断の種別</param>
/// <param name="Name">対象パラメータ名 / 射影フィールド名（該当時）</param>
/// <param name="Column">対象列名（source_column / order_by 列など。該当時）</param>
/// <param name="Table">対象テーブル名（該当時）</param>
/// <param name="Dialect">対象 SQL 方言名（該当時）</param>
/// <param name="Detail">言語に依らない付随文字列（order_by 誤用時の入力 returns 値など、入力そのまま）</param>
/// <param name="DetailText">
/// DSL パーサ / 生 SQL アナライザの診断文言。描画前（資源キー＋書式引数）のまま持ち回り、
/// 面ごとにカルチャを明示して文字列化する（MCP＝英語固定 / 内蔵チャット＝UI 言語追従）
/// </param>
public sealed record QueryToolDiagnostic(
    QueryToolDiagnosticCode Code,
    string? Name = null,
    string? Column = null,
    string? Table = null,
    string? Dialect = null,
    string? Detail = null,
    QueryDiagnosticText? DetailText = null
);

/// <summary>名前付きクエリ検証の診断種別</summary>
public enum QueryToolDiagnosticCode
{
    /// <summary>パラメータに必須の name が無い</summary>
    ParameterMissingName,

    /// <summary>パラメータの type / source_column がちょうど 1 つでない</summary>
    ParameterTypeSourceExclusive,

    /// <summary>パラメータの source_column が source_table の表（省略はクエリの表）に無い</summary>
    ParameterSourceColumnNotFound,

    /// <summary>パラメータの source_table が図に無い（<see cref="QueryToolDiagnostic.Table"/>＝入力の表名）</summary>
    ParameterSourceTableNotFound,

    /// <summary>パラメータの source_table が source_column なしで書かれている</summary>
    ParameterSourceTableWithoutColumn,

    /// <summary>パラメータの omit_when が受け付ける値（null・null_or_empty）でない</summary>
    ParameterInvalidOmitWhen,

    /// <summary>returns=scalar なのに scalar_type が無い</summary>
    ScalarRequiresScalarType,

    /// <summary>returns=projection なのに result_type_name が無い</summary>
    ProjectionRequiresResultTypeName,

    /// <summary>returns=projection なのに fields が空</summary>
    ProjectionRequiresFields,

    /// <summary>order_by が list / single / projection 以外で使われている（<see cref="QueryToolDiagnostic.Detail"/>＝入力 returns）</summary>
    OrderByInvalidForReturnShape,

    /// <summary>order_by エントリに必須の column が無い</summary>
    OrderByMissingColumn,

    /// <summary>order_by の列が所属テーブルに無い</summary>
    OrderByColumnNotFound,

    /// <summary>射影フィールドに必須の name が無い</summary>
    ProjectionFieldMissingName,

    /// <summary>射影フィールドの type / source_column がちょうど 1 つでない</summary>
    ProjectionFieldTypeSourceExclusive,

    /// <summary>射影フィールドの source_column が所属テーブルに無い</summary>
    ProjectionFieldSourceColumnNotFound,

    /// <summary>射影フィールドに source_table が書かれている（射影フィールドはクエリの表の列だけを写す）</summary>
    ProjectionFieldSourceTableNotAccepted,

    /// <summary>未知の SQL 方言名（implementation=sql ならエラー・それ以外は警告）</summary>
    UnknownSqlDialect,

    /// <summary>SQL 方言の値が文字列でない（implementation=sql ならエラー・それ以外は警告）</summary>
    SqlDialectNotString,

    /// <summary>DSL 条件の診断（<see cref="QueryToolDiagnostic.DetailText"/>＝描画前の診断文言）</summary>
    ConditionDiagnostic,

    /// <summary>生 SQL の診断（<see cref="QueryToolDiagnostic.Dialect"/>＋<see cref="QueryToolDiagnostic.DetailText"/>＝描画前の診断文言）</summary>
    RawSqlDiagnostic,

    /// <summary>DSL 条件で宣言済みパラメータが未使用（警告）</summary>
    ParameterUnusedInCondition,

    /// <summary>
    /// パラメータの type が図の方言で使えない（警告。定義は保存し、直すまで生成がエラーで止まる）。
    /// <see cref="QueryToolDiagnostic.DetailText"/>＝理由と直し方（描画前）
    /// </summary>
    ParameterTypeUnusable,

    /// <summary>射影フィールドの type が図の方言で使えない（警告。<see cref="ParameterTypeUnusable"/> と同じ）</summary>
    ProjectionFieldTypeUnusable,

    /// <summary>scalar_type が図の方言で使えない（警告。<see cref="ParameterTypeUnusable"/> と同じ）</summary>
    ScalarTypeUnusable,

    /// <summary>
    /// 文字列でない型のパラメータに omit_when の null_or_empty を付けた（警告。定義は保存し、直すまで生成がこのクエリを飛ばす）。
    /// <see cref="QueryToolDiagnostic.Detail"/>＝C# の型の名前
    /// </summary>
    ParameterEmptyOmissionUnusable,

    /// <summary>
    /// 生成で必ずエラーになる構造規則の違反（<see cref="QueryDefinitionRules"/>）。
    /// <see cref="QueryToolDiagnostic.Detail"/>＝規則の種別名（<see cref="QueryRuleKind"/>）・
    /// <see cref="QueryToolDiagnostic.DetailText"/>＝生成時診断と同じ文言（描画前）
    /// </summary>
    GenerationRule,

    /// <summary>
    /// implementation が sql でないのに sql を渡した（警告。SQL は保存しない＝GUI のクエリ定義ダイアログと同じ）。
    /// <see cref="QueryToolDiagnostic.Detail"/>＝実装方式（小文字）
    /// </summary>
    SqlIgnoredForImplementation,

    /// <summary>
    /// implementation が dsl でないのに condition を渡した（警告。条件は保存しない）。
    /// <see cref="QueryToolDiagnostic.Detail"/>＝実装方式（小文字）
    /// </summary>
    ConditionIgnoredForImplementation,

    /// <summary>implementation=sql なのに中身のある SQL が 1 方言も無い（警告。生成すると全方言が手動実装になる）</summary>
    SqlImplementationWithoutSql,

    /// <summary>
    /// implementation が dsl でないのに order_by を渡した（エラー。GUI のクエリ定義ダイアログは並び順を書き出さない）。
    /// <see cref="QueryToolDiagnostic.Detail"/>＝実装方式（小文字）
    /// </summary>
    OrderByRequiresDsl,

    /// <summary>
    /// returns が scalar でないのに scalar_type を渡した（エラー。GUI のクエリ定義ダイアログはスカラーの型を書き出さない）。
    /// <see cref="QueryToolDiagnostic.Detail"/>＝入力の returns
    /// </summary>
    ScalarTypeRequiresScalar,

    /// <summary>
    /// returns が projection でないのに fields か result_type_name を渡した（エラー。GUI のクエリ定義ダイアログは射影の欄を書き出さない）。
    /// <see cref="QueryToolDiagnostic.Detail"/>＝入力の returns
    /// </summary>
    ProjectionFieldsRequireProjection,

    /// <summary>
    /// 生成器が生 SQL の実装を作らない方言の SQL（警告。SQL は保存し、その方言ではメソッドが手動実装の契約になる）。
    /// <see cref="QueryToolDiagnostic.Dialect"/>＝方言名
    /// </summary>
    SqlDialectNotImplemented,

    /// <summary>
    /// sql に大文字小文字だけ違う同じ方言のキーが 2 つ以上ある（黙って片方を捨てない）。
    /// <see cref="QueryToolDiagnostic.Dialect"/>＝2 つ目のキー（入力そのまま）・<see cref="QueryToolDiagnostic.Detail"/>＝方言名
    /// </summary>
    SqlDialectDuplicate,

    /// <summary>
    /// 渡さずに据え置いた SQL の診断（エラー。<see cref="RawSqlDiagnostic"/> と同じ項目を持つ。引数に無い SQL の話なので、
    /// 保存済みの SQL であることと直し方を書く）
    /// </summary>
    SavedSqlDiagnostic,

    /// <summary>渡さなかったので据え置いた SQL の方言（知らせ。<see cref="QueryToolDiagnostic.Detail"/>＝方言名のカンマ区切り）</summary>
    SqlDialectsKept,

    /// <summary>消した SQL の方言（知らせ。<see cref="QueryToolDiagnostic.Detail"/>＝方言名のカンマ区切り）</summary>
    SqlDialectsRemoved,

    /// <summary>
    /// 渡さなかったために消えた項目（知らせ。<see cref="QueryToolDiagnostic.Detail"/>＝引数の名前のカンマ区切り。
    /// <see cref="QueryRewriteOmissions"/>）
    /// </summary>
    OmittedItemsRemoved,

    /// <summary>includes の要素に必須の table が無い</summary>
    IncludeMissingTable,

    /// <summary>includes の table が図に無い（<see cref="QueryToolDiagnostic.Table"/>＝入力の表名）</summary>
    IncludeTableNotFound,

    /// <summary>
    /// includes の table へクエリの表から直接たどれるナビゲーションが無い（多対多・複合を含む）。
    /// <see cref="QueryToolDiagnostic.Table"/>＝相手の表名・<see cref="QueryToolDiagnostic.Detail"/>＝指定した制約名（無ければ null）
    /// </summary>
    IncludeRelationshipNotFound,

    /// <summary>
    /// includes の end が受け付ける値（parent・child）でない。
    /// <see cref="QueryToolDiagnostic.Table"/>＝相手の表名・<see cref="QueryToolDiagnostic.Detail"/>＝入力の end
    /// </summary>
    IncludeInvalidEnd,

    /// <summary>
    /// includes の table へのリレーションはあるが、相手の表が指定した end の側に無い（自己参照でないリレーションに合わない端を付けた）。
    /// <see cref="QueryToolDiagnostic.Table"/>＝相手の表名・<see cref="QueryToolDiagnostic.Detail"/>＝指定した端（parent・child）
    /// </summary>
    IncludeEndMismatch,

    /// <summary>
    /// includes の table へのリレーションが 2 本以上あり、constraint_name で選ぶ必要がある。
    /// <see cref="QueryToolDiagnostic.Table"/>＝相手の表名・<see cref="QueryToolDiagnostic.Detail"/>＝候補の制約名（カンマ区切り）
    /// </summary>
    IncludeAmbiguous,

    /// <summary>
    /// 戻り形・実装方式が Include を使えない（list / single かつ dsl だけ）。
    /// <see cref="QueryToolDiagnostic.Detail"/>＝入力の returns と implementation（<c>returns=…, implementation=…</c>）
    /// </summary>
    IncludeUnsupportedShape,

    /// <summary>
    /// 戻り形・実装方式が include_graph を使えない（includes と同じく list / single かつ dsl だけ）。
    /// <see cref="QueryToolDiagnostic.Detail"/>＝入力の returns と implementation（<c>returns=…, implementation=…</c>）
    /// </summary>
    IncludeGraphUnsupportedShape,

    /// <summary>
    /// includes の table の主キーが 1 列でない（複合主キー・主キーなし。生成 Repository とインメモリが辿った先の行を 1 列のキーで読むため）。
    /// <see cref="QueryToolDiagnostic.Table"/>＝相手の表名
    /// </summary>
    IncludeRelatedKeyNotSingle,

    /// <summary>同じナビゲーションを 2 回指定した（<see cref="QueryToolDiagnostic.Table"/>＝相手の表名）</summary>
    IncludeDuplicate,
}

/// <summary>list_queries の一覧データ（テーブル別グループ＋件数）</summary>
/// <param name="TotalCount">一覧に出すクエリの数（絞らなければ図の全部）</param>
/// <param name="Groups">テーブル別のクエリグループ（エンティティ順・末尾に不明エンティティのグループ）</param>
/// <param name="IncludesSqlBodies">SQL の本文を出すか（1 つのクエリを指したときだけ。ほかは方言と文字数）</param>
public sealed record QueryListing(
    int TotalCount,
    IReadOnlyList<QueryListingGroup> Groups,
    bool IncludesSqlBodies = false
);

/// <summary>list_queries の 1 グループ（1 テーブル分のクエリ）</summary>
/// <param name="TableName">テーブル名（null＝参照先エンティティが不明なダングリンググループ）</param>
/// <param name="Queries">そのテーブルのクエリ一覧</param>
public sealed record QueryListingGroup(string? TableName, IReadOnlyList<QueryListingItem> Queries);

/// <summary>list_queries のクエリ 1 件の要約（列参照は名前へ解決済み）</summary>
public sealed record QueryListingItem(
    string Name,
    QueryReturnShape Returns,
    QueryImplementationKind Implementation,
    string? Description,
    string? ScalarType,
    string? Condition,
    IReadOnlyList<QueryListingSql> Sql,
    IReadOnlyList<QueryListingParameter> Parameters,
    IReadOnlyList<QueryListingOrder> OrderBy,
    bool HasPaging,
    string? ResultTypeName,
    IReadOnlyList<QueryListingField> Fields,
    IReadOnlyList<QueryListingInclude> Includes,
    bool IncludeGraph
);

/// <summary>list_queries の 1 つの方言の SQL</summary>
/// <param name="Dialect">方言名（図に保存した綴り）</param>
/// <param name="Body">SQL の本文</param>
public sealed record QueryListingSql(string Dialect, string Body);

/// <summary>list_queries の Include 要約（相手の表名が null＝図に無いリレーション）</summary>
/// <param name="TableName">辿った先の表名（親参照なら親の表、子の一覧なら子の表。図に無いリレーションは null）</param>
/// <param name="End">辿る端</param>
/// <param name="ConstraintName">リレーションの制約名（要約と同じ、保存された名前か DDL が付ける名前。図に無いリレーションは null）</param>
public sealed record QueryListingInclude(
    string? TableName,
    QueryIncludeEnd End,
    string? ConstraintName
);

/// <summary>list_queries のパラメータ要約</summary>
/// <param name="Name">パラメータ名</param>
/// <param name="Type">型トークン（列参照でない場合。無ければ null）</param>
/// <param name="IsColumnReference">列参照型付けか（true なら <see cref="ColumnName"/> を使う）</param>
/// <param name="ColumnName">参照列名（解決できなければ null）</param>
/// <param name="IsList">リスト（IN）パラメータか</param>
/// <param name="OmitWhen">省略できるパラメータの印</param>
/// <param name="AllowNull">null を許す印</param>
/// <param name="SourceTableName">型を借りる列の表名（クエリの表の列か、解決できなければ null）</param>
public sealed record QueryListingParameter(
    string Name,
    string? Type,
    bool IsColumnReference,
    string? ColumnName,
    bool IsList,
    QueryParameterOmission OmitWhen,
    bool AllowNull,
    string? SourceTableName = null
);

/// <summary>list_queries の並び順要約</summary>
/// <param name="ColumnName">並び替え列名（解決できなければ null）</param>
/// <param name="Descending">降順か</param>
public sealed record QueryListingOrder(string? ColumnName, bool Descending);

/// <summary>list_queries の射影フィールド要約</summary>
/// <param name="Name">フィールド名</param>
/// <param name="Type">型トークン（列参照でない場合。無ければ null）</param>
/// <param name="IsColumnReference">列参照か（true なら <see cref="ColumnName"/> を使う）</param>
/// <param name="ColumnName">参照列名（解決できなければ null）</param>
/// <param name="IsNullable">NULL の指定（null＝自動）</param>
public sealed record QueryListingField(
    string Name,
    string? Type,
    bool IsColumnReference,
    string? ColumnName,
    bool? IsNullable
);
