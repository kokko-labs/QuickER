using QuickER.CodeGen.CSharp;
using QuickER.Model;

namespace QuickER.Provider;

/// <summary>スキーマ取得（DB-first）結果。意味モデルのエンティティ・リレーションを保持する</summary>
public sealed class SchemaImportResult
{
    /// <summary>取得したエンティティ一覧</summary>
    public IReadOnlyList<Entity> Entities { get; init; } = [];

    /// <summary>取得したリレーション一覧</summary>
    public IReadOnlyList<Relationship> Relationships { get; init; } = [];

    /// <summary>
    /// 意味モデルでは表現しきれない補助オブジェクト（インデックス・トリガー）
    /// </summary>
    /// <remarks>
    /// 現状は SQLite のテーブル再構築同期のためだけに収集する（他方言は空のまま）。一意制約は
    /// <see cref="Entity.UniqueConstraints"/> が正本のため、ここには含まれない。
    /// </remarks>
    public IReadOnlyList<SchemaAuxiliaryObject> AuxiliaryObjects { get; init; } = [];

    /// <summary>
    /// テーブル名 → そのテーブルの <c>CREATE TABLE</c> 文全文（取得できた方言のみ・キーは大文字小文字非依存）
    /// </summary>
    /// <remarks>
    /// 現状は SQLite だけが埋める（他方言は空のまま）。テーブル再構築同期は意味モデルから
    /// <c>CREATE TABLE</c> を組み立て直すため、モデルが持たない属性（列の属性・制約の句・テーブルオプション。
    /// 一覧は <see cref="TableRebuildAttributeDetector"/>）は再現されない。その喪失を実行前に警告するには
    /// 「今 DB にある定義そのもの」が要るため、意味モデルとは別に原文を運ぶ
    /// （<see cref="SchemaAuxiliaryObject"/> へ載せると再作成ループに乗ってしまうので別枠にしている）。
    /// </remarks>
    public IReadOnlyDictionary<string, string> TableCreateSql { get; init; } =
        new Dictionary<string, string>();

    /// <summary>
    /// 取込で意味モデルへ宣言どおりには写し取れなかった箇所の構造化警告（取込自体は成功している）
    /// </summary>
    /// <remarks>
    /// 表示文言は持たない（言語中立）ため、GUI（DB 取込の完了通知）と CLI（<c>scaffold</c> の stderr）が
    /// <see cref="SchemaImportWarningText.Describe"/> で同じ文言にする。警告が無い取込では空のまま＝従来どおり単文の完了通知になる。
    /// </remarks>
    public IReadOnlyList<SchemaImportWarning> Warnings { get; init; } = [];

    /// <summary>取り込んだ列の既定値（DEFAULT）の事実（図には保存しない）</summary>
    /// <remarks>
    /// 意味モデルは既定値を持たないので、取込は既定値を告げて（<see cref="SchemaImportWarningKind.ColumnDefaultLost"/>）
    /// 図には入れない。同期が列の変更で既定値を保つ・事前に警告するための材料として、ここにだけ持つ。
    /// 自動採番・計算列の式・値が NULL の既定値は含めない（告げるものと同じ集合）。
    /// </remarks>
    public IReadOnlyList<SchemaColumnDefault> ColumnDefaults { get; init; } = [];

    /// <summary>取り込んだ文字列・バイト列の列の最大バイト数と文字集合の事実（図には保存しない・MySQL だけが埋める）</summary>
    /// <remarks>
    /// 図の型の表記は文字数だけを持ち、列の文字集合（1 文字あたりのバイト数）を持たない。同期の計画が、外部キーを張ったまま列を伸ばす
    /// 変更を MySQL が受けるか（長さの頭のバイト数が変わらないか）を判定するための材料として、ここにだけ持つ
    /// （<see cref="ForeignKeyColumnWidening.WithinLengthPrefix"/>）。ほかの方言は空。
    /// </remarks>
    public IReadOnlyList<SchemaColumnByteLength> ColumnByteLengths { get; init; } = [];

    /// <summary>取り込んだ表の主キーの、DB での制約名の事実（図には保存しない）</summary>
    /// <remarks>
    /// 意味モデルは主キーの名前を持たない（DDL は既定名で付ける）。同期の計画が、主キーを同じ名前で付け直すためと、足す制約の名前と
    /// DB の主キーの名前が重なるかを判定するための材料として、ここにだけ持つ（<see cref="SyncPlanContext.UnmodeledConstraintNames"/>）。
    /// 省略できない項目にして、方言が書き忘れたらビルドで止まる形にする。名前を持たない方言は空を明示する（MySQL の主キーの名前はいつも
    /// <c>PRIMARY</c>、SQLite は名前を取り込まない）。
    /// </remarks>
    public required IReadOnlyList<ConstraintNameUse> PrimaryKeyNames { get; init; }

    /// <summary>取り込んだ自動採番の列と、その列で始まる索引の事実（図には保存しない・MySQL だけが埋める）</summary>
    /// <remarks>
    /// MySQL は、自動採番の列で始まる最後の索引を外す文を断る。意味モデルは自動採番を持たないので、差分が、外せない一意制約の削除を
    /// 出さないための材料として、ここにだけ持つ（<see cref="SchemaDiffService.Compute"/>）。省略できない項目にして、方言が書き忘れたら
    /// ビルドで止まる形にする。採番の列が索引を要らない方言は空を明示する。
    /// </remarks>
    public required IReadOnlyList<SchemaAutoIncrementColumn> AutoIncrementColumns { get; init; }

    /// <summary>取り込んだ外部キーが結び付いた親のキーの事実（図には保存しない・Oracle だけが埋める）</summary>
    /// <remarks>
    /// 同期の計画が、残す外部キーを支えうる親のキーを外す文が、ほかのキーが残っても断られるか（そのキーに結び付いているか）を
    /// 判定するための材料として、ここにだけ持つ（<see cref="ForeignKeySupportAfterKeyDrop.BoundKey"/>）。ほかの方言は空
    /// （前寄せはトランザクションで DDL を流す PostgreSQL・SQL Server では走らない）。
    /// </remarks>
    public IReadOnlyList<SchemaForeignKeyBinding> ForeignKeyBindings { get; init; } = [];

    /// <summary>取り込んだ仮想の生成列（図には保存しない・MySQL だけが埋める）</summary>
    /// <remarks>
    /// 図は生成列が仮想か永続かを持たない。同期の計画が、新しい主キーへ入れる生成列を DB が断るか（MySQL は仮想だけを断る）を判定するための
    /// 材料として、ここにだけ持つ（<see cref="ComputedColumnInPrimaryKey.RefusedWhenVirtual"/>）。ほかの方言は種別で答えが割れないので空。
    /// </remarks>
    public IReadOnlyList<SchemaVirtualGeneratedColumn> VirtualGeneratedColumns { get; init; } = [];

    /// <summary>DB のビューとトリガー（図には入れない）が同期後の表の形でも読める・発火できるかを試す入口（図の外の情報）</summary>
    /// <remarks>
    /// 現状は SQLite だけが、ビューかトリガーがあるときに埋める（取込で読んだ表・索引・ビュー・トリガーの原文を持つ）。ほかの方言と、ビューも
    /// トリガーも無い DB では <c>null</c>。同期の画面が <see cref="SyncPlanContext.LiveDependentCheck"/> へ渡し、計画がビュー・トリガーを
    /// 壊す変更を外す。
    /// </remarks>
    public ILiveDependentCheck? LiveDependentCheck { get; init; }

    /// <summary>テーブル再構築の作り直しを、QuickER の接続では必ず止める DB の物（図の外の情報）</summary>
    /// <remarks>
    /// 現状は SQLite だけが埋める（DB の外で登録した照合順序・関数を使う索引・制約・仮想の生成列）。ほかの方言と、そうした物の無い DB では空。
    /// 同期の画面が <see cref="SyncPlanContext.RebuildBlockers"/> へ渡し、計画がその作り直しを外す。
    /// </remarks>
    public IReadOnlyList<TableRebuildBlocker> RebuildBlockers { get; init; } = [];

    /// <summary>同期の実行器の接続では外部キーの検査が断られる親のキー（図の外の情報）</summary>
    /// <remarks>
    /// 現状は SQLite だけが埋める（一意のキーはあるが、DB の外で登録した照合順序か列の既定と違う照合順序のために、検査に使えるキーが無い列の組）。ほかの方言と、そうしたキーの無い DB では空。
    /// 同期の画面が <see cref="SyncPlanContext.UncheckableParentKeys"/> へ渡し、計画がそのキーへの外部キーを足す項目を外す。
    /// </remarks>
    public IReadOnlyList<UncheckableParentKey> UncheckableParentKeys { get; init; } = [];

    /// <summary>図に入らず、キー・列・表の文を DB に断らせる制約（図の外の情報）</summary>
    /// <remarks>
    /// 埋めるのは Oracle（無効化された制約・ほかのスキーマの表の外部キー）と MySQL（ほかのデータベースの表の外部キー）だけ。ほかの方言と、
    /// そうした制約の無い DB では空。同期の画面が <see cref="SyncPlanContext.UnmodeledConstraints"/> へ渡し、計画がその制約に断られる変更を外す。
    /// 取込だけでは使わないので、取込の警告には足さない。
    /// </remarks>
    public IReadOnlyList<UnmodeledConstraint> UnmodeledConstraints { get; init; } = [];

    /// <summary>足す列の宣言の型を限る DB の表（図の外の情報）</summary>
    /// <remarks>
    /// 現状は SQLite だけが埋める（STRICT の表）。ほかの方言と、そうした表の無い DB では空。同期の画面が
    /// <see cref="SyncPlanContext.ColumnTypeRestrictions"/> へ渡し、計画がその表が断る型の列の追加を外す。
    /// </remarks>
    public IReadOnlyList<ITableColumnTypeRestriction> ColumnTypeRestrictions { get; init; } = [];

    /// <summary>DB の列の定義を、カタログから読んで書き直せるかを判定する入口（図の外の情報）</summary>
    /// <remarks>
    /// 現状は MySQL だけが埋める（カタログは、基本多言語面の外の文字を含む選択肢と、一部の式を正しく返さない）。この同期が書く型の選択肢も
    /// 判定に要るので、読めない列の無い DB でも埋める。ほかの方言は <c>null</c>。同期の画面が <see cref="SyncPlanContext.ColumnRewriteCheck"/> へ渡し、計画がその列を壊す変更を外す。
    /// </remarks>
    public IColumnRewriteCheck? ColumnRewriteCheck { get; init; }

    /// <summary>取り込んだ表の、データベースにだけある物（インデックス・トリガー・CHECK 制約など。物の無い表は載らない）</summary>
    /// <remarks>
    /// <para>
    /// <c>null</c> は読めなかったことを表し（<see cref="SchemaImportWarningKind.DatabaseObjectsUnavailable"/> が付く）、空は物が無かったことを
    /// 表す。同じにすると、読めなかった取り込み直しが、前に読んだ一覧を消す。省略できない項目にして、方言が書き忘れたらビルドで止まる形にする。
    /// </para>
    /// <para>
    /// 画面に出すためだけの情報で、差分・同期の計画は読まない（<see cref="SyncPlanContext"/> へ渡さない）。計画が読む事実は、ほかの項目に
    /// 目的ごとに持つ。
    /// </para>
    /// </remarks>
    public required IReadOnlyList<SchemaTableObjects>? DatabaseObjects { get; init; }
}

/// <summary>接続文字列から DB スキーマを取得して意味モデルへ変換するインポーター（DB 方言ごとに実装）</summary>
public interface ISchemaImporter
{
    /// <summary>接続文字列で DB へ接続し、スキーマを取得する</summary>
    /// <param name="connectionString">接続文字列</param>
    /// <param name="tableSchema">
    /// 図のスキーマの名前（<see cref="ErDiagram.TableSchema"/>。指定が無ければ <c>null</c>）。素の名前で図へ入れるスキーマを決める。
    /// 名前を持たない方言（MySQL・Oracle・SQLite）は使わない。既定値を持たせないのは、渡し忘れをビルドで止めるため
    /// </param>
    /// <param name="commandTimeoutSeconds">
    /// カタログ照会 1 本ごとの実行タイムアウト（秒）。<c>0</c> は無制限（ADO.NET の規約）。
    /// 既定値を持たせないのは、呼び出し側（GUI の接続設定・CLI のオプション）に必ず選ばせるため
    /// </param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    Task<SchemaImportResult> ImportAsync(
        string connectionString,
        string? tableSchema,
        int commandTimeoutSeconds,
        CancellationToken cancellationToken = default
    );
}

/// <summary>カラムの DB 型を C# 型へ解決するマッパー（DB 方言ごとに実装）</summary>
public interface IColumnTypeMapper
{
    /// <summary>ER 図の全カラムの DB 型を解決し、カラム ID → C# 型情報の対応表を構築する</summary>
    IReadOnlyDictionary<Guid, CSharpTypeInfo> ResolveColumnTypes(ErDiagram diagram);
}

/// <summary>
/// 特定の DBMS（SQL Server / PostgreSQL / MySQL など）向けの機能一式を束ねるプロバイダ抽象
/// </summary>
/// <remarks>
/// DB 方言に依存する責務（スキーマ取込・型マッピング・型カタログ）をここへ集約し、
/// コア（Generator・CLI・アプリの生成経路）はこの抽象にのみ依存する。新 DBMS 対応は実装追加のみで済む。
/// </remarks>
public interface IDatabaseProvider
{
    /// <summary>プロバイダ識別名（CLI の <c>--provider</c> 値。例: <c>sqlserver</c>）</summary>
    string Name { get; }

    /// <summary>UI 表示名（例: <c>SQL Server</c>）</summary>
    string DisplayName { get; }

    /// <summary>方言の既定ポート。SQL Server は <c>null</c>（インスタンス名運用のため）</summary>
    int? DefaultPort { get; }

    /// <summary>DB-first スキーマ取込</summary>
    ISchemaImporter SchemaImporter { get; }

    /// <summary>DB 型 → C# 型マッピング</summary>
    IColumnTypeMapper TypeMapper { get; }

    /// <summary>この DBMS のネイティブ型カタログ（型候補・正規型との相互変換）</summary>
    ITypeCatalog TypeCatalog { get; }

    /// <summary>同期スクリプト生成</summary>
    ISyncScriptBuilder SyncScriptBuilder { get; }

    /// <summary>この方言がスキーマ同期でどこまで表現できるかを宣言するケーパビリティ（図のスキーマの名前を当てたもの）</summary>
    /// <param name="tableSchema">図のスキーマの名前（<see cref="ErDiagram.TableSchema"/>。指定が無ければ <c>null</c>）</param>
    /// <remarks>
    /// <para><see cref="SyncPlanner"/> が実行計画を組み立てる際の振り分けに用いる。</para>
    /// <para>
    /// 図のスキーマの名前は、ここで <see cref="SyncDialectCapabilities.UnqualifiedTableSchema"/> へ入り、差分・計画・マージはそれだけを読む。
    /// 引数を省略できない形にするのは、渡し忘れた入口だけが既定のスキーマの表と比べて、その表を変えるスクリプトを作らないようにするため。
    /// </para>
    /// </remarks>
    SyncDialectCapabilities GetSyncCapabilities(string? tableSchema);

    /// <summary>同期スクリプトの実行</summary>
    ISchemaSyncExecutor SyncExecutor { get; }

    /// <summary>ER 図からの DDL 生成</summary>
    IDdlGenerator DdlGenerator { get; }

    /// <summary>共通接続設定から接続文字列を構築する</summary>
    string BuildConnectionString(DbConnectionSettings settings);

    /// <summary>共通接続設定がつなぐ DB の名前（画面と保存するファイルに出す。SQLite はファイルのパス）</summary>
    /// <remarks>
    /// <see cref="DbConnectionSettings"/> は方言横断の共用型で、使わない欄にほかの方言の値が残りうる。どの欄がつなぐ先を決めるかは方言だけが
    /// 知っているので、<see cref="BuildConnectionString"/> が読む欄と同じものをここで答える（呼び出し側が方言の名前で欄を選ぶと、つなぐ先と
    /// 違う名前を出す）。
    /// </remarks>
    string GetDatabaseName(DbConnectionSettings settings);
}
