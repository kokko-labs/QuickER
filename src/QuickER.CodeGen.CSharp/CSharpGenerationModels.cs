namespace QuickER.CodeGen.CSharp;

/// <summary>Scriban テンプレートへ渡す C# コード生成のルートモデル</summary>
internal sealed class CSharpGenerationModel
{
    /// <summary>生成コードの名前空間</summary>
    public required string NamespaceName { get; init; }

    /// <summary>エンティティクラスの生成モデル一覧</summary>
    public required IReadOnlyList<CSharpClassModel> EntityClasses { get; init; }

    /// <summary>EditModel クラスの生成モデル一覧</summary>
    public required IReadOnlyList<CSharpEditModelClassModel> EditModelClasses { get; init; }

    /// <summary>Mapper クラスの生成モデル一覧</summary>
    public required IReadOnlyList<CSharpMapperModel> MapperClasses { get; init; }

    /// <summary>Repository クラスの生成モデル一覧</summary>
    public required IReadOnlyList<CSharpRepositoryModel> RepositoryClasses { get; init; }

    /// <summary>値オブジェクト（Value Object）クラスの生成モデル一覧（GenerateValueObjects が OFF のときは空）</summary>
    public required IReadOnlyList<CSharpValueObjectModel> ValueObjectClasses { get; init; }

    /// <summary>EF Core（DbContext・Fluent 構成）の生成モデル。GenerateEfCoreRepositories が OFF のときは null</summary>
    public CSharpEfCoreModel? EfCore { get; init; }

    /// <summary>
    /// 同期対象テーブル（<c>rowversion</c> 列を持つテーブル）の生成モデル一覧。FK トポロジカル順（親が先）
    /// </summary>
    /// <remarks><c>GenerateSyncSupport</c> が OFF のときは空（テンプレートの同期ブロックはスコープ側で落ちる）。</remarks>
    public IReadOnlyList<CSharpSyncTableModel> SyncTables { get; init; } = [];

    /// <summary>
    /// スキーマ修飾の名前のため同期の対象から外れた表の名前（Repository 契約を持つ表のうち、スキーマ修飾でなければ
    /// 同期の対象になったもの）。FK トポロジカル順。同期を生成しないときは空
    /// </summary>
    public IReadOnlyList<string> SyncSchemaQualifiedTableNames { get; init; } = [];

    /// <summary>
    /// 同期の対象にしない印で同期から外した表（Repository 契約を持つ印の表）。FK トポロジカル順。同期を生成しないときは空
    /// </summary>
    public IReadOnlyList<CSharpSyncFlaggedTableModel> SyncFlaggedTables { get; init; } = [];

    /// <summary>
    /// 同期の対象の表が同期の対象にしない印の表を本物の外部キーで参照する組（「子 -> 親」の行）。同期を生成しないときは空
    /// </summary>
    public IReadOnlyList<string> SyncReferencesToFlaggedParents { get; init; } = [];

    /// <summary>
    /// クエリ糖衣の静的クラス（<c>SqlQueryExtensions</c>）の整形済み全文。Repository 契約が出ない構成では空文字
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>SaveAsync</c>（グラフ保存）の対となる読み取り側で、保存が辿るのと同じカスケード閉包の Include ツリーを
    /// エンティティごとに 1 本だけ組み立て、<c>SqlQuery&lt;T&gt;.AddIncludeNodes</c> へ渡す拡張メソッド
    /// （<c>IncludeGraph</c>）を持つ。あわせて主キー取得の終端糖衣（<c>GetByIdAsync</c>）も同居する
    /// （<c>Query().IncludeGraph().GetByIdAsync(id)</c>＝キー指定でグラフごと 1 件）。
    /// </para>
    /// <para>
    /// fluent の Include/ThenInclude 連鎖では兄弟分岐のたびに同一ナビの <c>IncludeNode</c> が重複して積まれ、
    /// SQLite / インメモリの置換バインドと SQL Server の同名 JSON 後勝ちで先行の孫が消える。ツリーを直接
    /// 組み立てて渡すのはこの構造的な取りこぼしを避けるためで、連鎖へ書き換えると静かに回帰する。
    /// </para>
    /// </remarks>
    public string IncludeGraphExtensions { get; init; } = string.Empty;

    /// <summary>OpenAPI の説明書の変換（<c>{ベース名}.OpenApi.g.cs</c>）の表（<see cref="CodeGenerationOptions.GenerateOpenApi"/> のときだけ中身を持つ）</summary>
    /// <remarks>名前付きクエリの結果（null 許容の操作）を含むので、モデルを組み立て終えた後に設定する。</remarks>
    public CSharpOpenApiModel OpenApi { get; set; } = CSharpOpenApiModel.Empty;
}

/// <summary>OpenAPI の説明書の変換が使う表（どれも生成コードの初期化子の中身として整形済み。行は 8 スペース起点）</summary>
/// <param name="WireTypesBlock">通信を渡る生成の型（エンティティ・値オブジェクト・射影 DTO）の <c>typeof(X),</c> の行</param>
/// <param name="ValueObjectsBlock">値オブジェクトの規則（中身の型と生成器が知る制約）の辞書の項目の行</param>
/// <param name="EntitiesBlock">エンティティの列（Values の辞書のキー）とカスケードの子のナビゲーションの辞書の項目の行</param>
/// <param name="RoutesBlock">リモートのルート名からエンティティのクラス名への辞書の項目の行</param>
/// <param name="NullableResultOperationsBlock">200 の本文が null になりうる操作（GetById と参照型を返す名前付きクエリ）の operationId の行</param>
/// <param name="IncludedParentsBlock">行が親参照を運ぶ名前付きクエリ（Include のあるもの）の operationId と、親参照のナビゲーションと親のエンティティの行</param>
internal sealed record CSharpOpenApiModel(
    string WireTypesBlock,
    string ValueObjectsBlock,
    string EntitiesBlock,
    string RoutesBlock,
    string NullableResultOperationsBlock,
    string IncludedParentsBlock
)
{
    /// <summary>OpenAPI の変換を生成しないときの空の表</summary>
    public static CSharpOpenApiModel Empty { get; } =
        new(string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
}

/// <summary>同期の対象にしない印で同期から外した 1 つの表（Repository 契約を持つ印の表）の生成モデル</summary>
internal sealed class CSharpSyncFlaggedTableModel
{
    /// <summary>図のテーブル名（診断の名指しに使う・エスケープしていない）</summary>
    public required string TableName { get; init; }

    /// <summary>Entity クラス名（登録が断る型の名指しに使う）</summary>
    public required string EntityClassName { get; init; }

    /// <summary>ローカルの表の名前（C# リテラルへ埋め込むためエスケープ済み）</summary>
    public required string LocalTableName { get; init; }

    /// <summary>
    /// 開くたびの確認がこの表の同期のトリガーと状態の行を落とすか（名前がスキーマ修飾でない＝main の DB の表）
    /// </summary>
    public required bool DropsLocalTracking { get; init; }
}

/// <summary>1 つの同期対象テーブル（Repository 契約を持つ単一主キーのテーブル）の生成モデル</summary>
/// <remarks>
/// <para>
/// 同期支援は「サーバー（SQL Server）＋ローカル（SQLite）」の 2 方言を同時に扱うため、方言別のクォート規則を
/// テンプレートのスコープ変数（<c>quote_open</c> 等）から得られない。SQL 文はここで両方言分を組み立てて渡す。
/// </para>
/// <para>
/// rowversion 列の有無はモード素材（版あり＝増分＋競合検出／版なし＝後勝ち・全量）で、対象かどうかは決めない。
/// 版なしテーブルでは版・アンカー系のプロパティが空文字（テンプレートの <c>is_versionless</c> 分岐で参照されない）。
/// </para>
/// </remarks>
internal sealed class CSharpSyncTableModel
{
    /// <summary>対象の Entity クラス名（例 <c>SyncItemEntity</c>）</summary>
    public required string EntityClassName { get; init; }

    /// <summary>rowversion 列を持たないテーブルか（後勝ちモード専用＝キー順全量ダウンロード・版ガードなし）</summary>
    public required bool IsVersionless { get; init; }

    /// <summary>版なしテーブルの先頭ページ取得 SQL（C# 文字列リテラル・SQL Server クォート・キー昇順。版ありでは空文字）</summary>
    public required string ServerPageFirstSql { get; init; }

    /// <summary>版なしテーブルの続きページ取得 SQL（C# 文字列リテラル・<c>@afterKey</c> より上・キー昇順。版ありでは空文字）</summary>
    public required string ServerPageAfterSql { get; init; }

    /// <summary>
    /// 版なしテーブルの続きページ取得 SQL の <c>@afterKey</c> に束縛する値の式（変数 <c>key</c>。主キーをそのまま束縛するときは空文字）
    /// </summary>
    public required string ServerAfterKeyValueExpression { get; init; }

    /// <summary>対象の Repository 契約インターフェイス名（例 <c>ISyncItemRepository</c>）</summary>
    public required string InterfaceName { get; init; }

    /// <summary>主キーの C# 型名（値オブジェクト有効時は VO 型名）</summary>
    public required string KeyTypeName { get; init; }

    /// <summary>対象テーブル名（同期の状態の表へ記録する識別子でもある）</summary>
    public required string TableName { get; init; }

    /// <summary>XML doc summary の定型文へ埋め込むテーブル名（XML エスケープ・改行畳み込み済み）</summary>
    public required string TableNameXmlDoc { get; init; }

    /// <summary>
    /// ローカル（SQLite）の表の名前（<c>sqlite_master.tbl_name</c> と同じもの。C# 文字列リテラルの中身として
    /// エスケープ済み。スキーマ修飾の表は同期の対象にならないので、図の名前そのもの）
    /// </summary>
    public required string LocalTableName { get; init; }

    /// <summary>主キーの列の DB の列名（C# 文字列リテラルの中身としてエスケープ済み）</summary>
    public required string LocalKeyColumnName { get; init; }

    /// <summary>
    /// 除外した無制限バイナリ列の DB の列名を C# 文字列リテラルにしてカンマで並べたもの
    /// （<see cref="BinaryColumnPropertyNames"/> と同じ並び・同じ数。除外列が無ければ空文字）
    /// </summary>
    public string LocalUnboundedBinaryColumnNames { get; init; } = string.Empty;

    /// <summary>
    /// リモートエンドポイントのルート名（例 <c>SyncItem</c>）＝<see cref="CSharpRepositoryModel.RemoteRouteName"/> と同値
    /// </summary>
    /// <remarks>
    /// 同期専用エンドポイント（<c>POST {prefix}/{ルート名}/Sync*</c>）はサーバー側の <c>RemoteServer</c> バケットが
    /// <c>sync_tables</c> を直接ループして張るため、リポジトリモデルを引かずにルート名を解決できるよう写しておく。
    /// </remarks>
    public required string RemoteRouteName { get; init; }

    /// <summary>記述子（<c>SyncTableDescriptor</c>）を公開する静的プロパティ名（例 <c>SyncItem</c>）</summary>
    /// <remarks>
    /// 記述子は <c>GeneratedSyncTables</c> の静的プロパティとして 1 テーブル 1 つ出る。DI 登録はこの名前で
    /// 同じ実体を引く（テーブルごとのクラスは出ない）。
    /// </remarks>
    public required string DescriptorPropertyName { get; init; }

    /// <summary>主キーのプロパティ名</summary>
    public required string KeyPropertyName { get; init; }

    /// <summary>サーバー側の差分取得 SQL（C# 文字列リテラル・SQL Server クォート・昇順）</summary>
    public required string ServerChangesSql { get; init; }

    /// <summary>サーバー側の全キー取得 SQL（C# 文字列リテラル・SQL Server クォート）</summary>
    public required string ServerKeysSql { get; init; }

    /// <summary>エンティティからミラー版を読む式（VO 有効時は内包値を取り出す）</summary>
    public required string RowVersionReadExpression { get; init; }

    /// <summary>エンティティへミラー版を書く式（VO 有効時は再ラップする）</summary>
    public required string RowVersionWriteExpression { get; init; }

    /// <summary>キー変数 <c>key</c> をキーのテキスト形へ変換する式</summary>
    public required string FormatKeyExpression { get; init; }

    /// <summary>キーのテキスト形 <c>keyText</c> から主キーを復元する式</summary>
    public required string ParseKeyExpression { get; init; }

    /// <summary>
    /// このテーブルの無制限バイナリ列（除外列）の C# プロパティ名一覧（宣言順。除外オプション OFF・該当列なしでは空）
    /// </summary>
    /// <remarks>
    /// 行の転送（SELECT / UPDATE）から外れる列＝通常の同期では運ばれない列。空でなければ同期の
    /// <c>IncludeUnboundedBinary</c> 経路と洗い替えの損失ガードが意味を持つ。
    /// </remarks>
    public IReadOnlyList<string> BinaryColumnPropertyNames { get; init; } = [];

    /// <summary>記述子の初期化子へ挿入する除外列の宣言（列名一覧＋アクセサ表・整形済み・無ければ空文字）</summary>
    /// <remarks>
    /// アクセサは具象契約（<c>I{Entity}Repository</c>）のメンバーで固定側から名指しできないため、
    /// <c>object</c> を受けて具象へキャストするラムダとして記述子へ載せる。キャストを知るのはこの生成物だけ。
    /// </remarks>
    public string BinaryAccessorsBlock { get; init; } = string.Empty;

    /// <summary>記述子の初期化子へ挿入する、NOT NULL の除外列へ空の値を入れる処理（整形済み・無ければ空文字）</summary>
    /// <remarks>
    /// 同期の行の読み出しは除外列を含まないため、値オブジェクトの除外列は null のまま届き、ローカルへ挿入すると
    /// NOT NULL で失敗する。エンジンは挿入する行へこれを当てる（値オブジェクトは空配列から作った値・非 VO は空配列）。
    /// </remarks>
    public string FillUnsetUnboundedBinariesBlock { get; init; } = string.Empty;

    /// <summary>記述子の初期化子へ挿入する親参照（<c>ParentReferences = [...]</c>・整形済み・無ければ空文字）</summary>
    /// <remarks>
    /// 対象は列ペア 1 組で親の主キーを参照し、親も同期対象のリレーション（自己参照を含む）。削除伝搬が残す行の
    /// 祖先を残すため・ダウンロードが削除の未送信な親を参照する行で止まるため・サーバーへの書き込みの失敗を
    /// 親の不在として報告するために、エンジンが子の行から親のキーを読む。論理の外部キーの参照は <c>IsLogical = true</c> を持ち、
    /// 書き込みの失敗の理由の確かめでだけ数えない（親を残す道は数える）。
    /// </remarks>
    public string ParentReferencesBlock { get; init; } = string.Empty;

    /// <summary>
    /// 記述子の初期化子へ挿入する論理の一意制約の名前の集合（<c>LogicalUniqueConstraintNames = new HashSet&lt;string&gt;(...) { ... }</c>・
    /// 整形済み・無ければ空文字）
    /// </summary>
    /// <remarks>
    /// エンジンがサーバーに断られた書き込みの理由を確かめるとき、この名前の一意制約の違反を数えない（DB に作らない制約なので、
    /// サーバーはそれで断らない）。
    /// </remarks>
    public string LogicalUniqueConstraintNamesBlock { get; init; } = string.Empty;

    /// <summary>
    /// 記述子の初期化子へ挿入する、<c>LocalReferences</c> に載らない外部キーでこの表を参照するテーブル名
    /// （<c>UnlistedReferencingTableNames = [...]</c>・整形済み・無ければ空文字）
    /// </summary>
    /// <remarks>
    /// 一意制約を参照する外部キーと複数列の外部キー。洗い替えは、範囲の外にこうした表がローカルに在れば、行を見ずに断る。
    /// </remarks>
    public string UnlistedReferencingTableNamesBlock { get; init; } = string.Empty;

    /// <summary>
    /// 記述子の初期化子へ挿入する、この表を参照する外部キーの並び（<c>LocalReferences = [...]</c>＝子の表の名前と、
    /// ローカルで参照されているキーを返す SELECT・整形済み・無ければ空文字）
    /// </summary>
    /// <remarks>
    /// 図の全リレーションのうち、このテーブルの主キーを列ペア 1 組で参照するもの（同期対象かどうかを問わず、自己参照を
    /// 含む）ごとに 1 本。削除伝搬は、ローカルのどの行からも参照されていない行だけを消す。
    /// </remarks>
    public string LocalReferencesBlock { get; init; } = string.Empty;
}

/// <summary>EF Core 用コード（DbContext と OnModelCreating の Fluent 構成）のルート生成モデル</summary>
internal sealed class CSharpEfCoreModel
{
    /// <summary>DbContext 上の DbSet プロパティ一覧（宣言順はエンティティ順）</summary>
    public required IReadOnlyList<CSharpEfCoreDbSetModel> DbSets { get; init; }

    /// <summary>エンティティごとの Fluent 構成一覧</summary>
    public required IReadOnlyList<CSharpEfCoreEntityConfigModel> Entities { get; init; }

    /// <summary>
    /// モデルから除外する Entity クラス名一覧（<c>modelBuilder.Ignore&lt;T&gt;()</c> 用）。
    /// 主キーの無いテーブルが対象で、DbSet・Fluent 構成・当該テーブルが絡むリレーション構成も出さない
    /// </summary>
    /// <remarks>
    /// EF Core はマップされる全エンティティ型にキーを要求し、キーの無い型が 1 つでもモデルに入ると
    /// DbContext 全体が初回使用時に例外になる。DbSet を出さないだけでは、親側エンティティの
    /// ナビゲーションプロパティ経由の自動発見でモデルへ混入するため、Ignore の明示が必要。
    /// </remarks>
    public required IReadOnlyList<string> IgnoredEntityClassNames { get; init; }
}

/// <summary>DbContext の 1 つの DbSet プロパティに対応する生成モデル</summary>
internal sealed class CSharpEfCoreDbSetModel
{
    /// <summary>DbSet の要素となる Entity クラス名</summary>
    public required string EntityClassName { get; init; }

    /// <summary>DbSet プロパティ名（表の名前の複数形。重なるときは <c>{Entity クラス名}Set</c>）</summary>
    public required string PropertyName { get; init; }
}

/// <summary>1 エンティティの EF Core Fluent 構成（builder.Entity&lt;T&gt;(...) の中身）の生成モデル</summary>
internal sealed class CSharpEfCoreEntityConfigModel
{
    /// <summary>対象の Entity クラス名</summary>
    public required string EntityClassName { get; init; }

    /// <summary>マッピング先テーブル名（ToTable の第 1 引数。スキーマで修飾された図の名前ならテーブルの部分だけ）</summary>
    public required string TableName { get; init; }

    /// <summary>マッピング先スキーマ名（ToTable の第 2 引数。図の名前がスキーマで修飾されていなければ <c>null</c>＝引数を出さない）</summary>
    public string? SchemaName { get; init; }

    /// <summary>主キーを構成するプロパティ名一覧（HasKey 用。単一・複合の両方に対応）</summary>
    public required IReadOnlyList<string> KeyPropertyNames { get; init; }

    /// <summary>Ignore する EntityBase の永続化対象外メンバーの名前（この表の列・ナビゲーションが隠す名前は入らない）</summary>
    public required IReadOnlyList<string> IgnoredBaseMembers { get; init; }

    /// <summary>スカラープロパティの構成一覧</summary>
    public required IReadOnlyList<CSharpEfCorePropertyConfigModel> Properties { get; init; }

    /// <summary>一意制約ごとの一意インデックス（HasIndex(...).IsUnique() 用。構成列のプロパティ名・制約の列の並び）</summary>
    public required IReadOnlyList<IReadOnlyList<string>> UniqueIndexes { get; init; }

    /// <summary>このエンティティが principal（親）となるリレーションの構成一覧（HasOne/WithMany 等）</summary>
    public required IReadOnlyList<CSharpEfCoreRelationshipConfigModel> Relationships { get; init; }
}

/// <summary>1 スカラープロパティの EF Core Fluent 構成の生成モデル</summary>
internal sealed class CSharpEfCorePropertyConfigModel
{
    /// <summary>プロパティ名（Property(e =&gt; e.Xxx) 用）</summary>
    public required string PropertyName { get; init; }

    /// <summary>マッピング先カラム名（HasColumnName 用）</summary>
    public required string ColumnName { get; init; }

    /// <summary>
    /// EF Core のプロバイダへ教える列の型（HasColumnType 用。C# リテラルとしてエスケープ済み）。既定の対応で書ける列は null
    /// </summary>
    public string? ColumnType { get; init; }

    /// <summary>必須（非 NULL）かどうか（IsRequired 用）</summary>
    public required bool IsRequired { get; init; }

    /// <summary>文字列の最大長（HasMaxLength 用）。無指定は null</summary>
    public int? MaxLength { get; init; }

    /// <summary>Unicode でない文字列の列（IsUnicode(false) 用）かどうか</summary>
    public bool IsNonUnicode { get; init; }

    /// <summary>decimal の全体桁数（HasPrecision 用）。無指定・非 decimal は null</summary>
    public int? Precision { get; init; }

    /// <summary>decimal の小数桁数（HasPrecision の第 2 引数）。Precision がある場合のみ有効</summary>
    public int? Scale { get; init; }

    /// <summary>行バージョン列（IsRowVersion 用）かどうか</summary>
    public required bool IsRowVersion { get; init; }

    /// <summary>計算列・生成列（ValueGeneratedOnAddOrUpdate 用）かどうか</summary>
    public required bool IsComputed { get; init; }

    /// <summary>主キーでない ID 列（ValueGeneratedOnAddOrUpdate 用）かどうか</summary>
    public required bool IsIdentity { get; init; }

    /// <summary>採番でない単一列の主キー（ValueGeneratedNever 用）かどうか</summary>
    public required bool IsValueGeneratedNever { get; init; }

    /// <summary>値オブジェクト型かどうか（HasConversion 構成の要否判定）</summary>
    public required bool IsValueObject { get; init; }

    /// <summary>値オブジェクトのクラス名（IsValueObject=true のときのみ有効）</summary>
    public string ValueObjectClassName { get; init; } = string.Empty;
}

/// <summary>principal（親）から見た 1 リレーションの EF Core Fluent 構成の生成モデル</summary>
/// <remarks>
/// 親エンティティ側に構成をまとめる（HasMany/HasOne → WithOne/WithMany → HasForeignKey → OnDelete）。
/// dependent（子）側は親への単一参照ナビゲーションを 1 つ持つ前提とする。
/// </remarks>
internal sealed class CSharpEfCoreRelationshipConfigModel
{
    /// <summary>dependent（子・FK 側）の Entity クラス名</summary>
    public required string DependentClassName { get; init; }

    /// <summary>親側のナビゲーションプロパティ名（1 対多はコレクション、1 対 1 は単一参照）</summary>
    public required string PrincipalNavigationName { get; init; }

    /// <summary>子側の親参照ナビゲーションプロパティ名</summary>
    public required string DependentNavigationName { get; init; }

    /// <summary>1 対多（親がコレクションを持つ）かどうか。false は 1 対 1</summary>
    public required bool IsCollection { get; init; }

    /// <summary>自己参照のリレーションか（親と子が同じ表）</summary>
    /// <remarks>
    /// <para>
    /// 自己参照の 1 対 1 は、テンプレートが親参照から始めて <c>HasOne(e =&gt; e.親参照).WithOne(e =&gt; e.子へのナビゲーション)</c> と書く。
    /// 両端の型が同じなので、<c>HasForeignKey&lt;子&gt;</c> の型引数では依存の側が決まらず、EF Core は <c>HasOne</c> に渡したナビゲーションを持つ側を
    /// 依存の側とみなす。ほかの 1 対 1 と同じく子へのナビゲーションから始めると、向きが逆になる（Include と保存が逆の行を指す）。
    /// </para>
    /// <para>1 対多（<see cref="IsCollection"/>）はコレクションで向きが決まるので、この印を読まない。</para>
    /// </remarks>
    public required bool IsSelfReference { get; init; }

    /// <summary>FK を構成する子側プロパティ名一覧（HasForeignKey 用）</summary>
    public required IReadOnlyList<string> ForeignKeyPropertyNames { get; init; }

    /// <summary>
    /// FK が参照する親側プロパティ名一覧（HasPrincipalKey 用）。空なら親の主キーを参照する既定のまま
    /// HasPrincipalKey を出さない
    /// </summary>
    /// <remarks>
    /// EF Core の既定は「FK は親の主キーへ結合」で、親列が主キーでない（UNIQUE 列参照・複合主キーの
    /// 一部参照）リレーションは HasPrincipalKey を明示しないと主キーへ黙って結合される
    /// （型が同じなら Include の結果が誤り、違えばモデル検証例外）。
    /// </remarks>
    public IReadOnlyList<string> PrincipalKeyPropertyNames { get; init; } = [];

    /// <summary>
    /// Fluent の <c>OnDelete(DeleteBehavior.{値})</c> へそのまま埋める EF Core の DeleteBehavior 名
    /// （Cascade / ClientNoAction）。図の参照アクションと、DB に制約が在るか（論理の外部キーでないか）からの写像は
    /// <c>BuildRelationshipConfigs</c> が実挙動の観測に基づいて決める
    /// </summary>
    public required string DeleteBehavior { get; init; }
}

/// <summary>値オブジェクト（Value Object）クラスの生成モデル</summary>
/// <remarks>列名（正規化 Pascal）でグローバルに共有される 1 型に対応する。</remarks>
internal sealed class CSharpValueObjectModel
{
    /// <summary>生成する VO クラス名（例: CustomerIdValue）</summary>
    public required string ClassName { get; init; }

    /// <summary>内包する値の C# 型名（TValue。NULL 注釈なし。例: int, string, byte[]）</summary>
    public required string ValueTypeName { get; init; }

    /// <summary>継承する基底クラスの宣言（型引数込み。例: ValueObjectOrderedBase&lt;CustomerIdValue, int&gt;）</summary>
    public required string BaseDeclaration { get; init; }

    /// <summary>実装する汎用インターフェイス宣言（例: IValueObject&lt;CustomerIdValue, int&gt;）</summary>
    public required string InterfaceDeclaration { get; init; }

    /// <summary>GuidKey（string で GUID 保持・無引数生成で自動採番）かどうか</summary>
    public required bool IsGuidKey { get; init; }

    /// <summary>XML doc summary の定型文へ埋め込む代表カラム名（XML エスケープ・改行畳み込み済み）</summary>
    /// <remarks>
    /// 列名は図由来の任意文字列なので、<c>&lt;</c> を含むと <c>///</c> が不正な XML になり（CS1570）、
    /// C# の new-line（U+2028 等）を含むとコメント行を抜けて任意のコードになる。エスケープ済みの値を持つ。
    /// </remarks>
    public required string ColumnNameXmlDoc { get; init; }

    /// <summary>XML doc summary へ埋め込む列の説明（XML エスケープ・改行畳み込み済み）。空なら定型文へフォールバックする</summary>
    public required string DescriptionXmlDoc { get; init; }

    /// <summary>
    /// 静的 <c>DisplayName</c> の解決へ渡すメンバー名（代表列由来のプロパティ名。例 "Name"）。
    /// 説明が無いときのフォールバック先になる（メッセージの後方互換）
    /// </summary>
    public required string DisplayNameMemberName { get; init; }

    /// <summary>
    /// 静的 <c>DisplayName</c> の解決へ渡す代表列の説明（C# 文字列リテラルへエスケープ済み）。
    /// 説明が空・空白のみなら <c>null</c>（テンプレートは <c>null</c> リテラルを出す）
    /// </summary>
    public string? DisplayNameDescription { get; init; }

    /// <summary>string の最大長（自動 MaxLength 検証用）。無指定は null</summary>
    public int? MaxLength { get; init; }

    /// <summary>decimal の精度 p（自動桁数検証用）。非 decimal・無指定は null</summary>
    public int? Precision { get; init; }

    /// <summary>decimal のスケール s（自動桁数検証用）。非 decimal・無指定は null</summary>
    public int? Scale { get; init; }
}

/// <summary>エンティティクラスの生成モデル</summary>
internal sealed class CSharpClassModel
{
    /// <summary>生成するクラス名</summary>
    public required string ClassName { get; init; }

    /// <summary>対応するテーブル名</summary>
    public required string TableName { get; init; }

    /// <summary>インメモリのシーダーが投入する行数（最大 3。主キー・一意制約が 3 行ぶん違う値を作れないとき、またはその親の行数に合わせて減る）</summary>
    public int SampleRowCount { get; init; } = 3;

    /// <summary>XML doc summary の定型文へ埋め込むテーブル名（XML エスケープ・改行畳み込み済み）</summary>
    /// <remarks>
    /// <see cref="TableName"/> は <c>[Table("…")]</c> 用の C# リテラルエスケープなので XmlDoc には使えない
    /// （<c>&lt;</c> が生のまま残り CS1570 になる）。XmlDoc へ載せる経路はこちらを使う。
    /// </remarks>
    public required string TableNameXmlDoc { get; init; }

    /// <summary>図のテーブル名そのまま（未エスケープ）。API リファレンス（.g.md）の表セルが使う</summary>
    /// <remarks>
    /// <see cref="TableName"/> は C# リテラルエスケープ済みのため、Markdown へそのまま載せると
    /// <c>\"</c> のようなエスケープ痕が読者に見える。Markdown 側の安全化（<c>|</c>・改行）は
    /// 描画側の <c>EscapeCell</c> が担う。
    /// </remarks>
    public required string TableNameRaw { get; init; }

    /// <summary>テーブルの説明（DB 定義メタ属性 [DbTableMeta] の Description 用）。空なら属性ごと省略する</summary>
    public required string Description { get; init; }

    /// <summary>XML doc summary へ埋め込むテーブルの説明（XML エスケープ・改行畳み込み済み）。空なら定型文へフォールバックする</summary>
    public required string DescriptionXmlDoc { get; init; }

    /// <summary>図のテーブル説明そのまま（未エスケープ）。API リファレンス（.g.md）の表セルが使う（<see cref="TableNameRaw"/> と同じ理由）</summary>
    public required string DescriptionRaw { get; init; }

    /// <summary>
    /// <c>DefaultDisplayName</c> の override へ渡すテーブルの説明（C# 文字列リテラルへエスケープ済み）。
    /// 説明が空・空白のみなら <c>null</c>＝override を生成せず、基底のクラス名フォールバックに任せる
    /// </summary>
    public string? DisplayNameDescription { get; init; }

    /// <summary>
    /// 列由来プロパティ名が基底の <c>DisplayName</c> プロパティと衝突するため、
    /// <c>DefaultDisplayName</c> の override 生成を省略するかどうか
    /// </summary>
    public required bool HasDisplayNameCollision { get; init; }

    /// <summary>クラスの式に書く <c>GeneratedDisplayNames</c> の名前（<see cref="ExpressionTypeNames"/>）</summary>
    public required string GeneratedDisplayNamesReference { get; init; }

    /// <summary>クラスの式に書く <c>SqlDbType</c> の名前（<see cref="ExpressionTypeNames"/>）</summary>
    public required string SqlDbTypeReference { get; init; }

    /// <summary>スカラープロパティの生成モデル一覧</summary>
    public required IReadOnlyList<CSharpPropertyModel> Properties { get; init; }

    /// <summary>ナビゲーションプロパティの生成モデル一覧</summary>
    public required IReadOnlyList<CSharpNavigationModel> Navigations { get; init; }

    /// <summary>
    /// テーブルの UNIQUE 制約をクラスへ宣言する <c>[UniqueConstraint(...)]</c> 属性行（整形済み・制約なしは空文字）
    /// </summary>
    /// <remarks>
    /// <c>[DbTableMeta]</c> / <c>[DbColumnMeta]</c> と同じ「DB 定義の自己記述」メタ（重複事前チェックは生成コードが担い、
    /// この属性は読まない）。唯一の実行時読者はインメモリのストアで、実 DB の UNIQUE 制約の代役としてこの宣言から
    /// 制約を強制する。属性型そのものの出力可否は <c>emit_unique_constraint_attr</c>
    /// （刻む中身が 1 つでもあるか、またはインメモリ Repository を出すか）が決める。
    /// </remarks>
    public string UniqueConstraintAttributesBlock { get; init; } = string.Empty;

    /// <summary>
    /// <c>[DbTableMeta]</c> へ載せる主キーの順序の名前付き引数（整形済み＝<c>PrimaryKeyOrder = new[] { "B", "A" }</c>）。
    /// 主キーの実効順が列の宣言順と食い違うときだけ値を持ち、食い違わなければ空文字
    /// </summary>
    /// <remarks>
    /// 判定の正本は <see cref="Entity.GetReorderedPrimaryKeyColumnNames"/>（summary・モック・MCP と共有）。
    /// 食い違うときだけ出すのは <c>[DbColumnMeta].NativeType</c> の verbatim 併記と同じ方式で、
    /// 順序を明示していない図・単一列の主キー・宣言順どおりの図の生成物は変わらない。
    /// </remarks>
    public string PrimaryKeyOrderArgument { get; init; } = string.Empty;

    /// <summary>
    /// 図がこの表に同期の対象にしない印（<see cref="Entity.ExcludeFromSync"/>）を付けているか（真なら <c>[ExcludedFromSync]</c> を刻む）
    /// </summary>
    /// <remarks>
    /// 刻むのは <c>IncludeDataAnnotations</c> と同期のオプションに依らない。C# リバースが印を読み戻す唯一の手がかりなので、
    /// オプションで消えると取り込み直したときに図の印が消える。
    /// </remarks>
    public bool ExcludeFromSync { get; init; }

    /// <summary>
    /// この表の列の読み取り専用インターフェイスの名前（<c>I{リポジトリ名}Columns</c>。EditModel を生成しないときは空文字＝インターフェイスを出さず、
    /// Entity も実装しない）
    /// </summary>
    /// <remarks>
    /// 名前は型名の名簿（<see cref="GeneratedTypeNames"/>）と同じ規則で作り、置き場は Entity と同じ（テンプレート <c>_02_Entities</c> の
    /// Entity の直後）。同じ名前を EditModel の基底の並び（<see cref="CSharpEditModelClassModel.ColumnsInterfaceName"/>）も使う。
    /// </remarks>
    public string ColumnsInterfaceName { get; init; } = string.Empty;

    /// <summary>列の読み取り専用インターフェイスのメンバー（EditModel に載る列と同じ並び。インターフェイスを出さないときは空）</summary>
    public IReadOnlyList<CSharpColumnsInterfaceMemberModel> ColumnsInterfaceMembers { get; init; } =
    [];
}

/// <summary>列の読み取り専用インターフェイス <c>I{リポジトリ名}Columns</c> の 1 メンバー（列 1 本）の生成モデル</summary>
/// <remarks>
/// <para>
/// 型は EditModel の確定値の型（NOT NULL の列でも NULL 許容）で、EditModel は同じ型の公開プロパティで暗黙に実装する。
/// Entity は、Entity の型が値型で EditModel の型と違うとき（NOT NULL の値型の列）だけ明示的に実装する。参照型の列は NULL 許容の
/// 注釈だけの違いなので暗黙に実装できる。
/// </para>
/// <para>
/// 明示的な実装は公開されず <c>[Column]</c> を持たないので、EF Core のモデル・JSON の契約・C# リバース・ランタイムの列の判定
/// （<c>[Column]</c> の許可リスト）に現れない。
/// </para>
/// </remarks>
internal sealed class CSharpColumnsInterfaceMemberModel
{
    /// <summary>プロパティ名（Entity と EditModel の列のプロパティと同じ）</summary>
    public required string PropertyName { get; init; }

    /// <summary>対応するカラム名（生成前診断のメッセージ用＝Entity の <see cref="CSharpPropertyModel.ColumnName"/> と同じ）</summary>
    public required string ColumnName { get; init; }

    /// <summary>インターフェイスで宣言する型（EditModel の確定値の型）</summary>
    public required string TypeName { get; init; }

    /// <summary>XML doc summary の定型文へ埋め込むカラム名（XML エスケープ・改行畳み込み済み）</summary>
    public required string ColumnNameXmlDoc { get; init; }

    /// <summary>XML doc summary へ埋め込む列の説明（XML エスケープ・改行畳み込み済み）。空なら定型文へフォールバックする</summary>
    public required string DescriptionXmlDoc { get; init; }

    /// <summary>Entity がこのメンバーを明示的に実装するか（Entity の型が値型で、EditModel の確定値の型と違う）</summary>
    public required bool ImplementedExplicitlyByEntity { get; init; }
}

/// <summary>エンティティの 1 スカラープロパティに対応する生成モデル</summary>
internal sealed class CSharpPropertyModel
{
    /// <summary>プロパティ名</summary>
    public required string PropertyName { get; init; }

    /// <summary>対応するカラム名</summary>
    public required string ColumnName { get; init; }

    /// <summary>XML doc summary の定型文へ埋め込むカラム名（XML エスケープ・改行畳み込み済み）</summary>
    /// <remarks>
    /// <see cref="ColumnName"/> は <c>[Column("…")]</c> 用の C# リテラルエスケープなので XmlDoc には使えない
    /// （<c>&lt;</c> が生のまま残り CS1570 になる）。XmlDoc へ載せる経路はこちらを使う。
    /// </remarks>
    public required string ColumnNameXmlDoc { get; init; }

    /// <summary>C# 型名</summary>
    public required string TypeName { get; init; }

    /// <summary>NULL 許容かどうか</summary>
    public required bool IsNullable { get; init; }

    /// <summary>参照型かどうか</summary>
    public required bool IsReferenceType { get; init; }

    /// <summary>主キーかどうか</summary>
    public required bool IsPrimaryKey { get; init; }

    /// <summary>外部キーかどうか</summary>
    public required bool IsForeignKey { get; init; }

    /// <summary>最大長（文字列型などで指定される場合）</summary>
    public int? MaxLength { get; init; }

    /// <summary>DB カラムのメタ情報: decimal の全体桁数 precision（属性 [SqlColumnType] の Precision 用）</summary>
    public int? FacetPrecision { get; init; }

    /// <summary>DB カラムのメタ情報: decimal の小数桁数 scale（属性 [SqlColumnType] の Scale 用）</summary>
    public int? FacetScale { get; init; }

    /// <summary>
    /// SQL パラメータ型明示化に使う <c>SqlDbType</c> の列挙名（例: "VarChar"）。[SqlColumnType] 属性の生成に使う。
    /// 未知の型は null で、属性を付与せず AddWithValue にフォールバックさせる
    /// </summary>
    public string? SqlDbTypeName { get; init; }

    /// <summary>[SqlColumnType] の Size に載せる宣言長（n / max=-1 / 無指定=0）。文字列・バイナリ以外は 0</summary>
    public int SqlDeclaredLength { get; init; }

    /// <summary>[SqlColumnType] の Scale に載せる SQL Server の小数秒の桁（datetime2・time・datetimeoffset だけ。ほかは null）</summary>
    public int? SqlFractionalSecondsScale { get; init; }

    /// <summary>
    /// 無制限バイナリ列（varbinary(max) / image / 長さ宣言なし BLOB 等）かどうか。<c>ExcludeUnboundedBinaryColumns</c> オプション ON のとき
    /// マーカー属性 [UnboundedBinaryColumn] を付与する対象の識別に使う（判定はプロバイダの型マッパーの責務）
    /// </summary>
    public bool IsUnboundedBinary { get; init; }

    /// <summary>
    /// DB が値を生成する列（SQL Server の <c>rowversion</c> / <c>timestamp</c> 等）かどうか。オプション非依存で常にマーカー属性
    /// [StoreGeneratedColumn] を付与する対象の識別に使う（判定はプロバイダの型マッパーの責務）。QuickER 版 Repository の INSERT / UPDATE 対象から除外される
    /// </summary>
    public bool IsRowVersion { get; init; }

    /// <summary>
    /// 計算列・生成列（DB が式から値を作り、明示の書き込みを受け付けない列）かどうか。オプション非依存で常にマーカー属性
    /// [ComputedColumn] を付与する対象の識別に使う（判定は図の <c>Column.IsComputed</c>）。QuickER 版 Repository の INSERT / UPDATE 対象から除外される
    /// </summary>
    public bool IsComputed { get; init; }

    /// <summary>
    /// 主キーでない ID 列（DB が採番し、明示の書き込みを受け付けない列）かどうか。オプション非依存で常にマーカー属性
    /// [IdentityColumn] を付与する対象の識別に使う（判定は図の <c>Column.IsIdentity</c> かつ主キーでないこと）。
    /// QuickER 版 Repository の INSERT / UPDATE 対象から除外される。主キーの ID 列は Repository がキーを書くため対象にしない
    /// </summary>
    public bool IsIdentity { get; init; }

    /// <summary>
    /// DB 定義メタ属性（[DbColumnMeta]）へ刻む方言中立の型トークン（例 "string(50)"）。型カタログで解析できない自由記述型は null で属性を省略する
    /// </summary>
    public string? CanonicalTypeToken { get; init; }

    /// <summary>
    /// DB 定義メタ属性（[DbColumnMeta]）の NativeType へ刻む、図が持っていた DB 型表記（例 "datetime"）。
    /// 中立トークン経由では綴りが変わる列だけに値が入り、それ以外は null で named 引数ごと省略する
    /// </summary>
    public string? VerbatimDbType { get; init; }

    /// <summary>カラムの説明（DB 定義メタ属性 [DbColumnMeta] の Description 用）。空なら named 引数ごと省略する</summary>
    public required string Description { get; init; }

    /// <summary>XML doc summary へ埋め込む列の説明（XML エスケープ・改行畳み込み済み）。空なら定型文へフォールバックする</summary>
    public required string DescriptionXmlDoc { get; init; }

    /// <summary>図の列説明そのまま（未エスケープ）。API リファレンス（.g.md）の表セルが使う（<see cref="Description"/> は C# リテラルエスケープ済み）</summary>
    public required string DescriptionRaw { get; init; }

    /// <summary>フィールド初期化子の式</summary>
    public required string Initializer { get; init; }

    /// <summary>
    /// インメモリ Repository の決定的サンプルデータ（<c>InMemorySampleData</c>）で、この列に代入する値の C# 式
    /// </summary>
    /// <remarks>
    /// シーダーの <c>for</c> ループ変数 <c>index</c>（1..3）を参照してよい。型・主キー/外部キー・NULL 可・値オブジェクト有無から
    /// 決定的に構築する（FK は親キーの実在値＝<c>index</c> を指し、NULL 可列は 3 件中 1 件を null にする）。既定は空文字。
    /// </remarks>
    public string SampleValueExpression { get; init; } = string.Empty;
}

/// <summary>ナビゲーションプロパティの生成モデル</summary>
internal sealed class CSharpNavigationModel
{
    /// <summary>プロパティ名</summary>
    public required string PropertyName { get; init; }

    /// <summary>参照先の型名</summary>
    public required string TypeName { get; init; }

    /// <summary>コレクション（1 対多の多側）かどうか</summary>
    public required bool IsCollection { get; init; }

    /// <summary>NULL 許容かどうか</summary>
    public required bool IsNullable { get; init; }

    /// <summary>親（参照される側）への参照かどうか</summary>
    public required bool IsParentReference { get; init; }

    /// <summary>自己参照の親参照の名前の元にした外部キーの列の名前（自己参照の親参照でなければ null。診断の文だけが読むのでエスケープしない）</summary>
    public string? SelfReferenceForeignKeyColumnName { get; init; }

    /// <summary>グラフ保存で自分を所有する親への参照か（親参照で、リレーションにグラフ保存の対象にしない印が無い。EditModel のナビゲーションでだけ設定）</summary>
    /// <remarks>
    /// <para>
    /// 型付き <c>ParentModel</c> の判定（<c>CSharpGenerationModelBuilder.ResolveTypedParentModelTypeName</c>）が読む。
    /// 印のあるリレーションの親は、その子方向が EditModel に載らないので、子の基底の <c>ParentModel</c> を設定しない。
    /// </para>
    /// </remarks>
    public bool IsGraphSaveParent { get; init; }

    /// <summary>カスケード保存/削除の対象か（子方向で、リレーションにグラフ保存の対象にしない印が無い）</summary>
    public required bool Cascade { get; init; }

    /// <summary>グラフ保存の対象にしない印のある子方向のナビゲーションか（Entity のナビゲーションでだけ設定）</summary>
    /// <remarks>
    /// <para>
    /// ナビゲーションの XmlDoc の注記と API リファレンスの「種類」の注記が読む。印の子方向は <see cref="Cascade"/> も
    /// <see cref="IsParentReference"/> も偽で、EditModel と Mapper には載らない。
    /// </para>
    /// </remarks>
    public bool IsExcludedFromGraphSave { get; init; }

    /// <summary>リレーションが論理の外部キー（DB に作らない）か（Entity のナビゲーションでだけ設定）</summary>
    public bool IsLogical { get; init; }

    /// <summary>XmlDoc の summary に載せる相手の表の説明（XML エスケープ済み・改行は空白 1 つへ畳む。説明が無ければ空）</summary>
    /// <remarks>
    /// <para>
    /// テンプレートの関数 <c>navigation_doc_label</c> が読み、空なら <see cref="TargetTableNameXmlDoc"/> から <c>The {表} table</c> を組む。
    /// Entity と EditModel は同じナビゲーションの情報から同じ値を入れる。
    /// </para>
    /// </remarks>
    public string TargetDescriptionXmlDoc { get; init; } = string.Empty;

    /// <summary>XmlDoc の summary に載せる相手の表の名前（XML エスケープ済み）</summary>
    public string TargetTableNameXmlDoc { get; init; } = string.Empty;

    /// <summary>XmlDoc の summary に添える外部キーの列の名前（XML エスケープ済み。この表に同じ相手の表へのナビゲーションがほかに無ければ空）</summary>
    /// <remarks>
    /// <para>
    /// テンプレートの関数 <c>navigation_doc_link</c> が読み、空でなければ <c>, linked by the {列} column</c> を括弧の中へ足す。
    /// 列は子の表の外部キーの列で、親参照でも子方向でも同じ。数え方は <c>CSharpGenerationModelBuilder.MarkSharedTargetTables</c> を見る。
    /// </para>
    /// </remarks>
    public string ForeignKeyColumnXmlDoc { get; init; } = string.Empty;

    /// <summary>表示用の型名（コレクションなら要素型を包んだ表記）</summary>
    public required string DisplayTypeName { get; init; }

    /// <summary>バッキングフィールド名（例: _children）。EditModel のナビゲーション（子コレクション・単数の子・親参照）で設定</summary>
    public string FieldName { get; init; } = string.Empty;

    /// <summary>フィールド初期化子の式</summary>
    public required string Initializer { get; init; }

    /// <summary>principal 側（参照される側）のテーブル名</summary>
    public required string PrincipalTableName { get; init; }

    /// <summary>principal 側（参照される側）のカラム名</summary>
    public required string PrincipalColumnName { get; init; }

    /// <summary>dependent 側（FK 側）のテーブル名</summary>
    public required string DependentTableName { get; init; }

    /// <summary>dependent 側（FK 側）のカラム名</summary>
    public required string DependentColumnName { get; init; }

    /// <summary>
    /// <c>[NavigationReference]</c> へ追記する外部キーメタデータの名前付き引数（例:
    /// <c>, ConstraintName = "FK_orders_customers", OnDelete = "Cascade"</c>）。既定値のみなら空文字
    /// </summary>
    /// <remarks>
    /// 冗長を避けるため「制約名は非 null のとき・参照アクションは <c>NoAction</c> 以外のとき・<c>IsLogical</c> は論理の外部キーのとき」
    /// だけ出力する（説明を持たない列で <c>Description</c> を省く既定の流儀と同じ）。C# リバースはこの引数から
    /// 制約名・参照アクションを復元する。
    /// </remarks>
    public string ForeignKeyMetadataArguments { get; init; } = string.Empty;
}

/// <summary>Mapper クラスの生成モデル（インターフェイスなし）</summary>
internal sealed class CSharpMapperModel
{
    /// <summary>生成する Mapper クラス名</summary>
    public required string ClassName { get; init; }

    /// <summary>変換元の Entity クラス名</summary>
    public required string EntityClassName { get; init; }

    /// <summary>変換先の EditModel クラス名</summary>
    public required string EditModelClassName { get; init; }

    /// <summary>Entity → EditModel へコピーするプロパティのペア一覧</summary>
    public required IReadOnlyList<CSharpMappingPropertyPair> ScalarProperties { get; init; }

    /// <summary>EditModel が保持するナビゲーションプロパティの情報一覧</summary>
    public required IReadOnlyList<CSharpMapperNavigationModel> NavigationProperties { get; init; }

    /// <summary>表示用の変換が根と子の Entity をキーでも共有する鍵の列のプロパティ名（主キーが 1 列でないときは null）</summary>
    public required string? DisplayKeyPropertyName { get; init; }
}

/// <summary>Entity と EditModel の対応プロパティ 1 組に対応する生成モデル</summary>
internal sealed class CSharpMappingPropertyPair
{
    /// <summary>プロパティ名</summary>
    public required string PropertyName { get; init; }

    /// <summary>主キー列かどうか</summary>
    /// <remarks>
    /// Mapper の ApplyToEntity は削除行（IsRemoved）の未入力値を Required で止めずスキップするが、
    /// 主キーだけは削除行でも Required を維持する。キーを欠いた削除は照合先を失い、既定値のキーで
    /// 別の行を消しかねないため（削除行は「キーだけが保存に参加する」＝キーは必ず要る）。
    /// </remarks>
    public required bool IsPrimaryKey { get; init; }

    /// <summary>Entity 側の型名</summary>
    public required string EntityTypeName { get; init; }

    /// <summary>EditModel 側の型名</summary>
    public required string EditModelTypeName { get; init; }

    /// <summary>EditModel 側プロパティが NULL 許容かどうか</summary>
    public required bool EditModelIsNullable { get; init; }

    /// <summary>
    /// 「入力があるときだけ代入」へ倒す列（行バージョン・計算列・主キーでない採番列・除外された無制限バイナリ）で、
    /// Entity へ書き戻すときに <c>.Value</c> による取り出しが要るかどうか
    /// </summary>
    /// <remarks>
    /// EditModel の確定値は値型なら常に <c>Nullable&lt;T&gt;</c> だが Entity 側は NOT NULL なら非 NULL 許容の
    /// 値型なので、<c>is not null</c> の内側でも素の代入は CS0266（暗黙変換なし）になる。参照型
    /// （<c>string</c> / <c>byte[]</c> / 値オブジェクト）は同じ条件でも <c>.Value</c> を持たないため対象外で、
    /// <c>is not null</c> のフロー解析だけで素の代入が成立する。
    /// 通常列は同条件で <c>Required(...)</c> を通すためこのフラグを見ない（必須検証を通す列と、
    /// 未入力が正常な列とで意味論が違う）。
    /// </remarks>
    public required bool NullableValueNeedsUnwrap { get; init; }

    /// <summary>byte[] 系プロパティかどうか</summary>
    public required bool IsBinary { get; init; }

    /// <summary>
    /// Entity → EditModel のロードで確定値へ代入する式（既定は <c>entity.{プロパティ}</c>）
    /// </summary>
    /// <remarks>
    /// バイナリ列だけは防御的コピーを挟む。<c>byte[]</c> は参照型なので素の代入だと Entity と EditModel が
    /// 同じ配列を共有し、片方への書き込みがもう片方へ黙って波及する（値オブジェクト列も内包配列を複製しない契約
    /// ＝<c>ValueObjectBinaryBase</c> の XmlDoc のため、配列を写した VO を作り直す）。
    /// </remarks>
    public required string EditModelLoadExpression { get; init; }

    /// <summary>
    /// DB が値を生成する行バージョン列（rowversion / timestamp）かどうか
    /// </summary>
    /// <remarks>
    /// true のとき Mapper の Entity へのコピーは「入力があるときだけ代入」に切り替える。
    /// DB 採番のため新規行では未入力が正常であり、未入力を欠落として例外にすると新規保存が成立しない。
    /// </remarks>
    public required bool IsRowVersion { get; init; }

    /// <summary>
    /// 計算列・生成列かどうか
    /// </summary>
    /// <remarks>
    /// true のとき Mapper の Entity へのコピーは「入力があるときだけ代入」に切り替える。
    /// DB が式から作るため新規行では未入力が正常であり、未入力を欠落として例外にすると新規保存が成立しない。
    /// </remarks>
    public required bool IsComputed { get; init; }

    /// <summary>
    /// 主キーでない ID 列かどうか
    /// </summary>
    /// <remarks>
    /// true のとき Mapper の Entity へのコピーは「入力があるときだけ代入」に切り替える。
    /// DB が採番するため新規行では未入力が正常であり、未入力を欠落として例外にすると新規保存が成立しない。
    /// </remarks>
    public required bool IsIdentity { get; init; }

    /// <summary>
    /// 除外された無制限バイナリ列（<see cref="CodeGenerationOptions.ExcludeUnboundedBinaryColumns"/> が
    /// ON かつ無制限バイナリ）かどうか
    /// </summary>
    /// <remarks>
    /// true のとき Mapper の Entity へのコピーは「入力があるときだけ代入」に切り替える。
    /// 除外列は通常フェッチの SELECT に含まれず未取得状態のまま届くため、未入力を欠落として例外にすると
    /// 「取得 → 通常列だけ編集 → 保存」の往復が成立しない（未入力なら実体の未取得状態を保ち、
    /// UPDATE 対象からも外れて DB の blob が温存される）。
    /// </remarks>
    public required bool IsExcludedUnboundedBinary { get; init; }
}

/// <summary>Mapper が扱うナビゲーションプロパティの生成モデル</summary>
internal sealed class CSharpMapperNavigationModel
{
    /// <summary>プロパティ名</summary>
    public required string PropertyName { get; init; }

    /// <summary>EditModel 側の型名</summary>
    public required string EditModelTypeName { get; init; }

    /// <summary>対応する子の Mapper クラス名（カスケード変換で呼び出す）</summary>
    public required string MapperClassName { get; init; }

    /// <summary>コレクションかどうか</summary>
    public required bool IsCollection { get; init; }

    /// <summary>NULL 許容かどうか（単一参照のとき有効）</summary>
    public required bool IsNullable { get; init; }

    /// <summary>子方向（カスケード変換対象）かどうか。親参照は除外し無限再帰を防ぐ</summary>
    public required bool IsCascade { get; init; }

    /// <summary>principal 側（参照される側）のカラム名</summary>
    public required string PrincipalColumnName { get; init; }

    /// <summary>dependent 側（FK 側）のカラム名</summary>
    public required string DependentColumnName { get; init; }

    /// <summary>親参照の EditModel を 1 回の読み込みの中でまとめる鍵の列のプロパティ名（親の表の主キーが 1 列ならその列、そうでなければ principal 側のカラム）</summary>
    public required string ParentKeyPropertyName { get; init; }

    /// <summary>dependent 側（FK 側）のカラムのプロパティ名（表示用の変換が子の EditModel の外部キーを読む）</summary>
    public required string DependentPropertyName { get; init; }

    /// <summary>principal 側のカラムのプロパティ名（表示用の変換が親の EditModel の参照先の値を読む）</summary>
    public required string PrincipalPropertyName { get; init; }

    /// <summary>表示用の変換が親参照を書くか（親参照で、外部キーの列と親の側の列がどちらも EditModel に載る）</summary>
    public required bool WritesDisplayParent { get; init; }
}

/// <summary>Repository クラスの生成モデル</summary>
internal sealed class CSharpRepositoryModel
{
    /// <summary>方言別実装ブロックの既定値（全対応方言のキーを空文字で持つ。テンプレートの辞書引きを常に成立させる）</summary>
    internal static readonly IReadOnlyDictionary<string, string> EmptyQueryImplBlocks =
        CodeGenerationOptions.SupportedRepositoryDialects.ToDictionary(
            dialect => dialect,
            _ => string.Empty,
            StringComparer.Ordinal
        );

    /// <summary>生成する Repository インターフェイス名</summary>
    public required string InterfaceName { get; init; }

    /// <summary>リモート契約生成時に追加するリモート面のインターフェイス名（<c>I{Entity}RemoteRepository</c>）</summary>
    /// <remarks>GenerateRemoteContracts が OFF のときは参照されない（テンプレートが ON 時のみ出力・使用する）。</remarks>
    public required string RemoteInterfaceName { get; init; }

    /// <summary>生成する Repository 実装クラス名</summary>
    public required string ClassName { get; init; }

    /// <summary>対象の Entity クラス名</summary>
    public required string EntityClassName { get; init; }

    /// <summary>主キーの型名</summary>
    public required string KeyTypeName { get; init; }

    /// <summary>名前付きクエリの契約メンバー群（インターフェイス本体・整形済み。無ければ空文字）</summary>
    public string QueryInterfaceBlock { get; init; } = string.Empty;

    /// <summary>名前付きクエリの共有実装メンバー群（ミニ DSL 系。EF Core・インメモリ実装用。無ければ空文字）</summary>
    public string QuerySharedImplBlock { get; init; } = string.Empty;

    /// <summary>
    /// 名前付きクエリの実装メンバー群（QuickER 版 Repository 用・方言名→整形済みテキスト）。
    /// ミニ DSL 系（全方言共通）と自由 SQL 系（その方言の SQL があるもののみ）を定義順に含む。
    /// 全対応方言のキーを常に持つ（SQL が無い実装先は manual 扱い＝メンバーを含まない）
    /// </summary>
    public IReadOnlyDictionary<string, string> QueryImplBlocksByDialect { get; init; } =
        EmptyQueryImplBlocks;

    /// <summary>名前付きクエリの射影 DTO クラス群（整形済み。無ければ空文字）</summary>
    public string QueryDtoBlock { get; init; } = string.Empty;

    /// <summary>リモートサービス生成時の HTTP クライアント実装クラス名（<c>Http{Entity}RemoteRepository</c>）</summary>
    /// <remarks>GenerateRemoteServices が OFF のときは参照されない（テンプレートが ON 時のみ出力・使用する）。</remarks>
    public required string RemoteClientClassName { get; init; }

    /// <summary>リモート呼び出しのルートセグメント（例 <c>Order</c>。クライアント・サーバーで同一文字列を使う）</summary>
    public required string RemoteRouteName { get; init; }

    /// <summary>名前付きクエリの HTTP クライアント転送メソッド群（整形済み。無ければ空文字）</summary>
    public string QueryRemoteClientBlock { get; init; } = string.Empty;

    /// <summary>名前付きクエリのサーバー側エンドポイントマッピング群（Map{Entity}Endpoints 内へ挿入。無ければ空文字）</summary>
    public string QueryRemoteServerBlock { get; init; } = string.Empty;

    /// <summary>名前付きクエリのサーバー側リクエストレコード群（クラスレベルへ挿入。無ければ空文字）</summary>
    public string QueryRemoteServerRecordsBlock { get; init; } = string.Empty;

    /// <summary>
    /// 無制限バイナリ列の Stream アクセサの契約メンバー群（整形済み）。
    /// <c>GenerateRepositories &amp;&amp; ExcludeUnboundedBinaryColumns</c> かつ除外列があるときのみ非空。
    /// 挿入先はテンプレートがリモート契約の有無で出し分ける（リモート面 ON なら <c>I{Entity}RemoteRepository</c>・
    /// OFF なら全機能面 <c>I{Entity}Repository</c>。ランタイム共通の基底 <c>IRemoteRepositoryCore</c> には載せない）
    /// </summary>
    public string BinaryStreamContractBlock { get; init; } = string.Empty;

    /// <summary>
    /// 無制限バイナリ列の Stream アクセサの HTTP クライアント転送メソッド群（<c>Http{Entity}RemoteRepository</c> へ挿入・整形済み）。
    /// GET/PUT/DELETE の専用エンドポイントへ委譲する。リモートサービス生成時のみテンプレートが参照する（無ければ空文字）
    /// </summary>
    public string BinaryStreamRemoteClientBlock { get; init; } = string.Empty;

    /// <summary>
    /// 無制限バイナリ列の Stream アクセサのサーバー側バイナリエンドポイント群（<c>Map{Entity}Endpoints</c> 内へ挿入・整形済み）。
    /// 除外列ごとに GET（ダウンロード）・PUT（アップロード・サイズ制限解除）・DELETE（NULL 化）の 3 動詞を出力する（無ければ空文字）
    /// </summary>
    public string BinaryStreamRemoteServerBlock { get; init; } = string.Empty;

    /// <summary>
    /// 無制限バイナリ列の Stream アクセサの薄い実装メンバー群（固定 infra のエンジンへ委譲）。
    /// QuickER 版 Repository 2 方言の実装クラスとインメモリ実装クラスの双方へ同一テキストで挿入する（無ければ空文字）
    /// </summary>
    public string BinaryStreamThinImplBlock { get; init; } = string.Empty;

    /// <summary>
    /// 無制限バイナリ列の Stream アクセサの EF Core 実装メンバー群（<c>NotSupportedException</c> を投げる。無ければ空文字）
    /// </summary>
    public string BinaryStreamEfImplBlock { get; init; } = string.Empty;

    /// <summary>
    /// 無制限バイナリ列の Stream アクセサのファイル糖衣（Read/Write{Column}ToFile/FromFile）の拡張メソッド静的クラス全体（整形済み・無ければ空文字）
    /// </summary>
    public string BinaryStreamFileExtensionsBlock { get; init; } = string.Empty;

    /// <summary>
    /// 制約記述子クラス（<c>{Repository}UniquenessConstraints</c>＝制約テーブル・自己除外・両者を 1 つにまとめた
    /// <c>Set</c>）。方言中立のため契約ファイルへ 1 回だけ挿入し、全実装先の基底実装が <c>Set</c> を共有する
    /// （制約なしは空文字＝基底の既定の空記述子で足りる）
    /// </summary>
    public string UniquenessConstraintsClassBlock { get; init; } = string.Empty;

    /// <summary>
    /// 重複事前チェックを基底クラスの実装へ束縛するメンバー（記述子の override とユーザー定義フックの橋渡し・
    /// 全実装先で同一テキスト）。QuickER 版 Repository 2 方言・インメモリ・EF Core の各実装クラスへ挿入する
    /// </summary>
    /// <remarks>
    /// Repository 契約を生成するエンティティでは制約の有無に依らず常に非空（フックだけでも独自の重複判定を足せる）。
    /// </remarks>
    public string UniquenessBindingBlock { get; init; } = string.Empty;

    /// <summary>
    /// 参照の事前チェックの記述子クラス（<c>{Repository}ReferenceChecks</c>＝この表を参照する外部キーの表）。方言中立のため
    /// 契約ファイルへ 1 回だけ挿入し、全実装先の基底実装が共有する（数える外部キーなしは空文字＝基底の既定の空の表で足りる）
    /// </summary>
    public string ReferenceChecksClassBlock { get; init; } = string.Empty;

    /// <summary>
    /// 参照の事前チェックを基底クラスの実装へ束縛するメンバー（記述子の override とユーザー定義フックの橋渡し・
    /// 全実装先で同一テキスト）。QuickER 版 Repository 2 方言・インメモリ・EF Core の各実装クラスへ挿入する
    /// </summary>
    /// <remarks>
    /// Repository 契約を生成するエンティティでは外部キーの有無に依らず常に非空（フックだけでも図に無い表からの参照を足せる）。
    /// </remarks>
    public string ReferenceBindingBlock { get; init; } = string.Empty;
}

// ---- EditModel 専用モデル ----

/// <summary>EditModel クラス全体の生成モデル</summary>
internal sealed class CSharpEditModelClassModel
{
    /// <summary>生成する EditModel クラス名</summary>
    public required string ClassName { get; init; }

    /// <summary>対応するテーブル名（生成前診断のメッセージ用＝エスケープしない）</summary>
    public required string TableName { get; init; }

    /// <summary>XML doc summary の定型文へ埋め込むテーブル名（XML エスケープ・改行畳み込み済み）</summary>
    public required string TableNameXmlDoc { get; init; }

    /// <summary>XML doc summary へ埋め込むテーブルの説明（XML エスケープ・改行畳み込み済み）。空なら定型文へフォールバックする</summary>
    public required string DescriptionXmlDoc { get; init; }

    /// <summary>EditModel のプロパティ生成モデル一覧</summary>
    public required IReadOnlyList<CSharpEditModelPropertyModel> Properties { get; init; }

    /// <summary>ナビゲーションプロパティの生成モデル一覧</summary>
    public required IReadOnlyList<CSharpNavigationModel> Navigations { get; init; }

    /// <summary>カスケード対象（子方向）のナビゲーションを持つかどうか</summary>
    public required bool HasCascadeNavigations { get; init; }

    /// <summary>グラフ保存で所有する親の型が一意に定まるときの型付き ParentModel の型名（定まらない場合は null＝基底の EditModelBase? のみ）</summary>
    public string? TypedParentModelTypeName { get; init; }

    /// <summary>
    /// 列由来プロパティ名かナビゲーション名が表示名解決ヘルパ（<c>GetDisplayName</c>）と衝突するため、
    /// 表示名機構（ヘルパ）を省略し、検証メッセージをプロパティ名で構築するかどうか
    /// </summary>
    public required bool HasDisplayNameCollision { get; init; }

    /// <summary>クラスの式に書く <c>EditModelBaseCore</c> の名前（<see cref="ExpressionTypeNames"/>）</summary>
    public required string EditModelBaseCoreReference { get; init; }

    /// <summary>クラスの式に書く <c>EditModelMessages</c> の名前（<see cref="ExpressionTypeNames"/>）</summary>
    public required string EditModelMessagesReference { get; init; }

    /// <summary>クラスの式に書く <c>GeneratedDisplayNames</c> の名前（<see cref="ExpressionTypeNames"/>）</summary>
    public required string GeneratedDisplayNamesReference { get; init; }

    /// <summary>
    /// VO 化されていないプロパティを 1 つ以上持つかどうか。
    /// <c>GetDisplayName</c> ヘルパ／<c>CustomizePropertyDisplayName</c> フックは VO 無効プロパティのみが使うため、
    /// 全プロパティが VO のときはヘルパを生成しない（未使用メンバーを出さない）
    /// </summary>
    public required bool HasNonValueObjectProperty { get; init; }

    /// <summary>
    /// テーブルの UNIQUE 制約を静的テーブル＋<c>UniquenessConstraints</c> の override として宣言するブロック
    /// （整形済み・制約なしは空文字）
    /// </summary>
    /// <remarks>
    /// コレクション内重複検証（<c>EditModelUniquenessValidator</c>）の入力。値アクセサはコンパイル済みラムダで、
    /// 検証時のリフレクションは無い（Required 検証と同じ「生成コードで検証する」流儀）。
    /// </remarks>
    public string UniquenessConstraintsBlock { get; init; } = string.Empty;

    /// <summary>
    /// DB 照合糖衣 <c>ValidateUniquenessAsync</c> のメソッド全体（整形済み）。Repository 契約面が存在するエンティティのみ非空
    /// </summary>
    public string UniquenessValidationBlock { get; init; } = string.Empty;

    /// <summary>
    /// この EditModel が UNIQUE 制約テーブル（<see cref="UniquenessConstraintsBlock"/>）を宣言するかどうか
    /// </summary>
    /// <remarks>固定メンバー名簿の条件付き集合（<see cref="GeneratedFixedMemberNames.EditModelWithUniqueConstraints"/>）の発火条件。</remarks>
    public required bool HasUniqueConstraints { get; init; }

    /// <summary>この EditModel が実装する列の読み取り専用インターフェイスの名前（<see cref="CSharpClassModel.ColumnsInterfaceName"/> と同じ）</summary>
    public required string ColumnsInterfaceName { get; init; }

    /// <summary>
    /// この EditModel に対応する Repository 契約面（<c>I{Entity}Repository</c>）が生成されるかどうか
    /// </summary>
    /// <remarks>固定メンバー名簿の条件付き集合（<see cref="GeneratedFixedMemberNames.EditModelWithRepositoryFace"/>）の発火条件。</remarks>
    public required bool HasRepositoryFace { get; init; }

    /// <summary>
    /// <c>ValidateUniquenessAsync</c>・<c>CheckReferencesAsync</c> が受ける Repository の契約面の型名（契約面が無ければ空文字）
    /// </summary>
    /// <remarks>生成クラスはこの型を型引数に <c>IEditModelRepositoryChecks&lt;TRepository&gt;</c> を実装する。</remarks>
    public string RepositoryFaceName { get; init; } = string.Empty;
}

/// <summary>EditModel の 1 プロパティに対応する生成モデル</summary>
/// <remarks>確定値プロパティと UI バインディング用文字列プロパティを併せ持つ構成を表す。</remarks>
internal sealed record CSharpEditModelPropertyModel
{
    /// <summary>通常プロパティ名（例: CustomerId）</summary>
    public required string PropertyName { get; init; }

    /// <summary>対応するカラム名（テンプレートは参照しない。メンバー名衝突診断の由来表示に使う）</summary>
    public required string ColumnName { get; init; }

    /// <summary>
    /// 表示名機構（VO 無効時の <c>GetDisplayName</c> ヘルパ）へ渡す列の説明（C# 文字列リテラルへエスケープ済み）。
    /// 説明が空・空白のみなら <c>null</c>（ヘルパ呼び出しには <c>null</c> リテラルを渡し、プロパティ名へフォールバックさせる）
    /// </summary>
    public string? DisplayNameDescription { get; init; }

    /// <summary>XML doc summary へ埋め込む列の説明（XML エスケープ・改行畳み込み済み）。空なら定型文へフォールバックする。フィールド・公開バインディングプロパティ両方のコメントで共用する</summary>
    public required string DescriptionXmlDoc { get; init; }

    /// <summary>通常プロパティの型名（例: int, string?, Guid）</summary>
    public required string TypeName { get; init; }

    /// <summary>通常プロパティのバッキングフィールド名（例: _customerId）</summary>
    public required string FieldName { get; init; }

    /// <summary>バインディング用プロパティ名（例: BindingCustomerId）</summary>
    public required string BindingPropertyName { get; init; }

    /// <summary>バインディング用バッキングフィールド名（例: _bindingCustomerId）</summary>
    public required string BindingFieldName { get; init; }

    /// <summary>バインディング setter で変換に TryParse が必要かどうか（string 型は false）</summary>
    public required bool NeedsParse { get; init; }

    /// <summary>TryParse に使う型名（例: int, Guid）NeedsParse=true のときのみ有効</summary>
    public required string ParseTypeName { get; init; }

    /// <summary>バインディングフィールドの初期化子の式</summary>
    public required string BindingFieldInitializer { get; init; }

    /// <summary>NULL 許容かどうか</summary>
    public required bool IsNullable { get; init; }

    /// <summary>必須項目（Entity 側が非 NULL）かどうか</summary>
    /// <remarks>
    /// 行バージョン列（<see cref="IsRowVersion"/>）は DB 採番のため非 NULL でも必須にしない。
    /// 計算列・生成列（<see cref="IsComputed"/>）も DB が式から作るため非 NULL でも必須にしない。
    /// 主キーでない ID 列（<see cref="IsIdentity"/>）も DB が採番するため非 NULL でも必須にしない。
    /// 除外された無制限バイナリ列（<see cref="IsExcludedUnboundedBinary"/>）も通常フェッチでは未取得のため必須にしない
    /// （ただし NOT NULL の除外列は新規行のあいだだけ必須にする＝<see cref="IsRequiredWhenAdded"/>）。
    /// </remarks>
    public required bool IsRequired { get; init; }

    /// <summary>主キー列かどうか</summary>
    /// <remarks>列の表へ載せる。保存済みの行のキーの打ち直しを、検証と保存用の組み立てが断るための印。</remarks>
    public required bool IsPrimaryKey { get; init; }

    /// <summary>
    /// DB が値を生成する行バージョン列（rowversion / timestamp）かどうか
    /// </summary>
    /// <remarks>必須検証の除外と、Mapper の「入力があるときだけ代入」への切り替えに使う。</remarks>
    public bool IsRowVersion { get; init; }

    /// <summary>
    /// 計算列・生成列かどうか
    /// </summary>
    /// <remarks>必須検証の除外と、Mapper の「入力があるときだけ代入」への切り替えに使う。</remarks>
    public bool IsComputed { get; init; }

    /// <summary>
    /// 主キーでない ID 列かどうか
    /// </summary>
    /// <remarks>必須検証の除外と、Mapper の「入力があるときだけ代入」への切り替えに使う。</remarks>
    public bool IsIdentity { get; init; }

    /// <summary>
    /// 除外された無制限バイナリ列（<see cref="CodeGenerationOptions.ExcludeUnboundedBinaryColumns"/> が
    /// ON かつ無制限バイナリ）かどうか
    /// </summary>
    /// <remarks>必須検証の除外と、Mapper の「入力があるときだけ代入」への切り替えに使う。</remarks>
    public bool IsExcludedUnboundedBinary { get; init; }

    /// <summary>
    /// 新規行（<c>RowState.Added</c>）のときだけ必須入力になる列かどうか（NOT NULL の除外無制限バイナリ列）
    /// </summary>
    /// <remarks>
    /// 除外列は通常フェッチで未取得のまま届くため <see cref="IsRequired"/> は false だが、NOT NULL 宣言の列を
    /// 未入力のまま INSERT すると DB の NOT NULL 違反で必ず落ちる。行がまだ DB に無い間だけ必須にすることで、
    /// その入力を画面で列名つきに止める。正当な 2 段方式（INSERT → <c>Write{列}Async</c>）は空の値
    /// （VO は <c>Create([])</c>・素の <c>byte[]</c> は空配列）を入れれば非 null なのでこの検証を素通りする。
    /// </remarks>
    public bool IsRequiredWhenAdded { get; init; }

    /// <summary>参照型かどうか</summary>
    public required bool IsReferenceType { get; init; }

    /// <summary>byte[] 系プロパティかどうか</summary>
    public required bool IsBinary { get; init; }

    /// <summary>
    /// 確定値からバインディング文字列を導出する式。列テーブル（<c>EditModelColumn</c>）の文字列化デリゲートの本体で、
    /// ラムダ引数 <c>model</c> を通してプロパティを読む（例: <c>model.Amount?.ToString() ?? string.Empty</c>）
    /// </summary>
    public required string ToInputExpression { get; init; }

    /// <summary>
    /// 検証メッセージ（必須・入力変換）へ渡す表示名の C# 式。
    /// VO 有効時は <c>{VoClass}.DisplayName</c>、VO 無効時は <c>GetDisplayName(nameof(Prop), "説明")</c>（説明なしは <c>null</c>）。
    /// EditModel が表示名衝突（<see cref="CSharpEditModelClassModel.HasDisplayNameCollision"/>）のときは <c>nameof(Prop)</c>。
    /// クラス構築時（<c>with</c>）に確定するため既定は空文字列
    /// </summary>
    public string DisplayNameExpression { get; init; } = string.Empty;

    /// <summary>確定値が値オブジェクト型かどうか（true なら確定値は VO?、バインド setter は TryCreate で検証して生成する）</summary>
    public bool IsValueObject { get; init; }

    /// <summary>値オブジェクトのクラス名（IsValueObject=true のときのみ有効）</summary>
    public string ValueObjectClassName { get; init; } = string.Empty;
}
