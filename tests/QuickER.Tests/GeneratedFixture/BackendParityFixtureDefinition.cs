using QuickER.CodeGen.CSharp;
using QuickER.Model;

namespace QuickER.Tests.GeneratedBackendParityFixture;

/// <summary>
/// 実装先どうしの一致テスト（QuickER 版 Repository・EF Core・インメモリ・リモート）の固定フィクスチャを生成する単一ソース
/// </summary>
/// <remarks>
/// <para>
/// 4 つの実装先を 1 つの名前空間へそろえる（同じエンティティ型のまま、操作の列を実装先だけ差し替えて流すため）。
/// SQLite 方言の QuickER 版 Repository・EF Core・インメモリ・リモートサービスを併存させ、値オブジェクトと無制限バイナリ列の
/// 除外を有効にする。
/// </para>
/// <para>
/// 図は <c>customers → orders → order_lines</c> の 3 階層（どれも ON DELETE CASCADE の 1 対多＝カスケード保存・削除の
/// ナビゲーションを持つ）。型の違う NULL 許容列（文字列・decimal・日時）、<c>orders</c> の除外 blob 2 本
/// （<c>payload</c>＝NULL 許容・<c>thumb</c>＝NOT NULL）、<c>customers.name</c> の一意制約と、<c>customers.referrer_id</c> の自己参照（循環するカスケード）を持つ。
/// 行バージョンは持たせない＝SQLite では QuickER 版も EF Core も版を採番しないのに、インメモリは擬似版を採番するため、
/// 同じ操作で結果が割れる（行バージョンの系統は <c>ConcurrencyFixture</c> が SQL Server で担う）。
/// </para>
/// <para>
/// ほかに、キーと表名の形の親子 3 組を持つ（決まった形のシナリオ <c>key-shape-*</c>）。どれも「キーで行を引く・キーを比べる・
/// 名前を引用する」経路が実装先ごとに別の実装なので、同じ操作を全部の実装先へ流して比べる。
/// </para>
/// <list type="bullet">
/// <item><c>tokens</c>：文字列の主キー＝GuidKey の値オブジェクト（オプション <c>UseGuidKeyForStringPrimaryKey</c>。図のほかの表に文字列の主キーは無い）。<c>token_uses</c> が外部キーで参照する（値オブジェクトの型を共有する）。</item>
/// <item><c>blobs</c>：<c>binary(4)</c> の主キー＝byte[] を包む値オブジェクト。<c>blob_tags</c> が外部キーで参照する。</item>
/// <item><c>main.regions</c>・<c>main.region_notes</c>：ドットを含む表名。SQLite は <c>"main"."regions"</c> を、どの接続にもある DB <c>main</c> の表と読む（添付は要らない）。外部キーは同じ DB の中なので <c>REFERENCES "regions"</c> になる。<c>main.regions.photo</c> は除外 blob（Stream アクセサが表名を DB と表に分けて渡す経路）。</item>
/// </list>
/// <para>
/// 列名はほかの表と重ねない（値オブジェクトの型は列名で決まり、同じ名前の列は型を共有するため）。外部キーは ON DELETE CASCADE
/// （orders → order_lines と同じ）。SQL Server の値の往復の図（<c>BackendParitySqlServerFixtureDefinition</c>）はこの 6 表を外す
/// （<see cref="KeyShapeTableNames"/>）。
/// </para>
/// <para>
/// 自己参照の <c>employees</c>（<see cref="AddSelfReferenceTable"/>）と、複合の外部キーの親子 <c>depots</c>・<c>depot_visits</c>
/// （<see cref="AddCompositeForeignKeyTables"/>）も持つ。
/// </para>
/// <para>
/// グラフ保存の対象にしない印と論理の制約の子 <c>customer_notes</c>（<see cref="AddGraphSaveExcludedNoteTable"/>）と、顧客の別の表への
/// 1 対 1 の子 <c>customer_profiles</c>（<see cref="AddCustomerProfileTable"/>）も持つ。
/// </para>
/// </remarks>
public static class BackendParityFixtureDefinition
{
    /// <summary>生成フィクスチャの名前空間（既存フィクスチャと衝突しない専用 namespace）</summary>
    public const string NamespaceName = "QuickER.Tests.GeneratedBackendParityFixture";

    /// <summary>コミット済みフィクスチャファイル名（本体）</summary>
    public const string OutputFileName = "BackendParityFixture.g.cs";

    /// <summary>コミット済みフィクスチャファイル名（サーバー実装）</summary>
    public const string ServerOutputFileName = "BackendParityFixture.RemoteServer.g.cs";

    /// <summary>コミット済みフィクスチャファイル名（OpenAPI の説明書の変換）</summary>
    public const string OpenApiOutputFileName = "BackendParityFixture.OpenApi.g.cs";

    /// <summary>
    /// フィクスチャ生成に用いる決定的なオプション。
    /// SQLite 方言の QuickER 版 Repository・EF Core・インメモリ・リモートサービスを併存させ、値オブジェクトと無制限バイナリ除外を
    /// 有効にする（EditModel・Mapper は一致テストで使わないので出さない）。OpenAPI の説明書の変換も出す（実装先 Remote の通信を
    /// 説明書のスキーマと照らす）
    /// </summary>
    public static CodeGenerationOptions Options { get; } =
        new()
        {
            RootNamespace = NamespaceName,
            OutputFileName = OutputFileName,
            GenerateEditModels = false,
            GenerateMappers = false,
            GenerateRepositories = true,
            GenerateValueObjects = true,
            UseGuidKeyForStringPrimaryKey = true,
            GenerateEfCoreRepositories = true,
            GenerateInMemoryRepositories = true,
            GenerateRemoteServices = true,
            GenerateOpenApi = true,
            RepositoryDialects = ["sqlite"],
            ExcludeUnboundedBinaryColumns = true,
            SplitFilesByCategory = false,
        };

    // 図の要素 ID は決定的でなければ再生成時に差分が出るため、固定 GUID を用いる。
    private static readonly Guid CustomerId = new("b9000000-0000-0000-0000-000000000001");
    private static readonly Guid CustomerPkColId = new("b9000000-0000-0000-0000-000000000002");
    private static readonly Guid CustomerNameColId = new("b9000000-0000-0000-0000-000000000003");
    private static readonly Guid CustomerNoteColId = new("b9000000-0000-0000-0000-000000000004");
    private static readonly Guid CustomerNameUniqueId = new("b9000000-0000-0000-0000-000000000005");
    private static readonly Guid CustomerReferrerColId = new(
        "b9000000-0000-0000-0000-000000000006"
    );
    private static readonly Guid CustomerCodeColId = new("b9000000-0000-0000-0000-000000000007");
    private static readonly Guid CustomerCodeUniqueId = new("b9000000-0000-0000-0000-000000000008");

    private static readonly Guid OrderId = new("b9100000-0000-0000-0000-000000000001");
    private static readonly Guid OrderPkColId = new("b9100000-0000-0000-0000-000000000002");
    private static readonly Guid OrderCustomerFkColId = new("b9100000-0000-0000-0000-000000000003");
    private static readonly Guid OrderAmountColId = new("b9100000-0000-0000-0000-000000000004");
    private static readonly Guid OrderMemoColId = new("b9100000-0000-0000-0000-000000000005");
    private static readonly Guid OrderOrderedAtColId = new("b9100000-0000-0000-0000-000000000006");
    private static readonly Guid OrderIsPaidColId = new("b9100000-0000-0000-0000-000000000007");
    private static readonly Guid OrderPayloadColId = new("b9100000-0000-0000-0000-000000000008");
    private static readonly Guid OrderThumbColId = new("b9100000-0000-0000-0000-000000000009");

    private static readonly Guid LineId = new("b9200000-0000-0000-0000-000000000001");
    private static readonly Guid LinePkColId = new("b9200000-0000-0000-0000-000000000002");
    private static readonly Guid LineOrderFkColId = new("b9200000-0000-0000-0000-000000000003");
    private static readonly Guid LineItemColId = new("b9200000-0000-0000-0000-000000000004");
    private static readonly Guid LineQuantityColId = new("b9200000-0000-0000-0000-000000000005");
    private static readonly Guid LineDiscountColId = new("b9200000-0000-0000-0000-000000000006");

    private static readonly Guid ContactId = new("b9400000-0000-0000-0000-000000000001");
    private static readonly Guid ContactPkColId = new("b9400000-0000-0000-0000-000000000002");
    private static readonly Guid ContactLabelColId = new("b9400000-0000-0000-0000-000000000003");
    private static readonly Guid ContactOwnerColId = new("b9400000-0000-0000-0000-000000000004");
    private static readonly Guid ContactWatcherColId = new("b9400000-0000-0000-0000-000000000005");
    private static readonly Guid ContactBackupColId = new("b9400000-0000-0000-0000-000000000007");
    private static readonly Guid ContactFallbackColId = new("b9400000-0000-0000-0000-000000000008");
    private static readonly Guid ContactCustomerCodeColId = new(
        "b9400000-0000-0000-0000-000000000009"
    );

    private static readonly Guid RelCustomerOrders = new("b9300000-0000-0000-0000-000000000001");
    private static readonly Guid RelOrderLines = new("b9300000-0000-0000-0000-000000000002");
    private static readonly Guid RelCustomerReferrals = new("b9300000-0000-0000-0000-000000000003");
    private static readonly Guid RelContactOwner = new("b9300000-0000-0000-0000-000000000004");
    private static readonly Guid RelContactWatcher = new("b9300000-0000-0000-0000-000000000005");
    private static readonly Guid RelContactBackup = new("b9300000-0000-0000-0000-000000000007");
    private static readonly Guid RelContactFallback = new("b9300000-0000-0000-0000-000000000008");
    private static readonly Guid RelContactCustomerCode = new(
        "b9300000-0000-0000-0000-000000000009"
    );

    /// <summary>一致テスト用の ER 図を決定的に構築する（要素 ID は固定 GUID・型は SQL Server 表記）</summary>
    public static ErDiagram Build()
    {
        var customer = new Entity
        {
            Id = CustomerId,
            TableName = "customers",
            Columns =
            {
                new Column
                {
                    Id = CustomerPkColId,
                    Name = "customer_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = CustomerNameColId,
                    Name = "name",
                    DataType = "nvarchar(50)",
                    IsNullable = false,
                },
                new Column
                {
                    Id = CustomerNoteColId,
                    Name = "note",
                    DataType = "nvarchar(100)",
                    IsNullable = true,
                },
                // 紹介元の顧客（自己参照・NULL 許容）。カスケードのナビゲーションが [Orders, 自己参照] の順になり、顧客の
                // カスケードの一括削除は循環として断られる（EF Core が循環を見つける前に文を流さないことの確かめに使う）
                new Column
                {
                    Id = CustomerReferrerColId,
                    Name = "referrer_id",
                    DataType = "int",
                    IsForeignKey = true,
                    IsNullable = true,
                },
                // 一意な顧客コード（contacts.customer_code が参照する＝主キーでない一意制約を参照する外部キーの親。EF Core は
                // HasPrincipalKey で代替キーにする）。EF Core の代替キーは必須なので NOT NULL
                new Column
                {
                    Id = CustomerCodeColId,
                    Name = "code",
                    DataType = "nvarchar(20)",
                    IsNullable = false,
                },
            },
            UniqueConstraints =
            {
                new UniqueConstraint
                {
                    Id = CustomerNameUniqueId,
                    Name = "UQ_customers_name",
                    ColumnIds = [CustomerNameColId],
                },
                new UniqueConstraint
                {
                    Id = CustomerCodeUniqueId,
                    Name = "UQ_customers_code",
                    ColumnIds = [CustomerCodeColId],
                },
            },
        };

        var order = new Entity
        {
            Id = OrderId,
            TableName = "orders",
            Columns =
            {
                new Column
                {
                    Id = OrderPkColId,
                    Name = "order_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = OrderCustomerFkColId,
                    Name = "customer_id",
                    DataType = "int",
                    IsForeignKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = OrderAmountColId,
                    Name = "amount",
                    DataType = "decimal(10,2)",
                    IsNullable = false,
                },
                new Column
                {
                    Id = OrderMemoColId,
                    Name = "memo",
                    DataType = "nvarchar(100)",
                    IsNullable = true,
                },
                new Column
                {
                    Id = OrderOrderedAtColId,
                    Name = "ordered_at",
                    DataType = "datetime2",
                    IsNullable = true,
                },
                new Column
                {
                    Id = OrderIsPaidColId,
                    Name = "is_paid",
                    DataType = "bit",
                    IsNullable = false,
                },
                // 無制限バイナリ（NULL 許容）＝除外対象。未取得状態は null
                new Column
                {
                    Id = OrderPayloadColId,
                    Name = "payload",
                    DataType = "varbinary(max)",
                    IsNullable = true,
                },
                // 無制限バイナリ（NOT NULL）＝除外対象。未取得状態は空の値
                new Column
                {
                    Id = OrderThumbColId,
                    Name = "thumb",
                    DataType = "varbinary(max)",
                    IsNullable = false,
                },
            },
        };

        var line = new Entity
        {
            Id = LineId,
            TableName = "order_lines",
            Columns =
            {
                new Column
                {
                    Id = LinePkColId,
                    Name = "line_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = LineOrderFkColId,
                    Name = "order_id",
                    DataType = "int",
                    IsForeignKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = LineItemColId,
                    Name = "item",
                    DataType = "nvarchar(50)",
                    IsNullable = false,
                },
                new Column
                {
                    Id = LineQuantityColId,
                    Name = "quantity",
                    DataType = "int",
                    IsNullable = false,
                },
                new Column
                {
                    Id = LineDiscountColId,
                    Name = "discount",
                    DataType = "decimal(5,2)",
                    IsNullable = true,
                },
            },
        };

        // 顧客を参照する外部キーを参照アクションごとに持つ連絡先。どの外部キーも主キーと列名が違う（値オブジェクトは顧客の
        // 主キー・コードの型を共有する）。owner は必須 × NO ACTION、ほかは任意（NO ACTION・SET NULL・SET DEFAULT。図は RESTRICT を持たない＝取込が NO ACTION へ畳む）。
        // SET DEFAULT は図が既定値を持たないので、SQLite は暗黙の既定の NULL を入れる。customer_code は一意制約（customers.code）を
        // 参照する
        var contact = new Entity
        {
            Id = ContactId,
            TableName = "contacts",
            Columns =
            {
                new Column
                {
                    Id = ContactPkColId,
                    Name = "contact_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = ContactLabelColId,
                    Name = "label",
                    DataType = "nvarchar(50)",
                    IsNullable = false,
                },
                ContactForeignKey(ContactOwnerColId, "owner_id", nullable: false),
                ContactForeignKey(ContactWatcherColId, "watcher_id", nullable: true),
                ContactForeignKey(ContactBackupColId, "backup_id", nullable: true),
                ContactForeignKey(ContactFallbackColId, "fallback_id", nullable: true),
                new Column
                {
                    Id = ContactCustomerCodeColId,
                    Name = "customer_code",
                    DataType = "nvarchar(20)",
                    IsForeignKey = true,
                    IsNullable = true,
                },
            },
        };

        var diagram = new ErDiagram
        {
            Entities = { customer, order, line, contact },
            Relationships =
            {
                new Relationship
                {
                    Id = RelCustomerOrders,
                    Type = RelationshipType.OneToMany,
                    SourceEntityId = CustomerId,
                    TargetEntityId = OrderId,
                    ColumnPairs = [new(CustomerPkColId, OrderCustomerFkColId)],
                    ConstraintName = "FK_orders_customers",
                    OnDelete = ForeignKeyReferentialAction.Cascade,
                    OnUpdate = ForeignKeyReferentialAction.NoAction,
                },
                new Relationship
                {
                    Id = RelCustomerReferrals,
                    Type = RelationshipType.OneToMany,
                    SourceEntityId = CustomerId,
                    TargetEntityId = CustomerId,
                    ColumnPairs = [new(CustomerPkColId, CustomerReferrerColId)],
                    ConstraintName = "FK_customers_referrer",
                    OnDelete = ForeignKeyReferentialAction.NoAction,
                    OnUpdate = ForeignKeyReferentialAction.NoAction,
                },
                ContactRelationship(
                    RelContactOwner,
                    CustomerPkColId,
                    ContactOwnerColId,
                    "FK_contacts_owner",
                    ForeignKeyReferentialAction.NoAction
                ),
                ContactRelationship(
                    RelContactWatcher,
                    CustomerPkColId,
                    ContactWatcherColId,
                    "FK_contacts_watcher",
                    ForeignKeyReferentialAction.NoAction
                ),
                ContactRelationship(
                    RelContactBackup,
                    CustomerPkColId,
                    ContactBackupColId,
                    "FK_contacts_backup",
                    ForeignKeyReferentialAction.SetNull
                ),
                ContactRelationship(
                    RelContactFallback,
                    CustomerPkColId,
                    ContactFallbackColId,
                    "FK_contacts_fallback",
                    ForeignKeyReferentialAction.SetDefault
                ),
                ContactRelationship(
                    RelContactCustomerCode,
                    CustomerCodeColId,
                    ContactCustomerCodeColId,
                    "FK_contacts_customer_code",
                    ForeignKeyReferentialAction.NoAction
                ),
                new Relationship
                {
                    Id = RelOrderLines,
                    Type = RelationshipType.OneToMany,
                    SourceEntityId = OrderId,
                    TargetEntityId = LineId,
                    ColumnPairs = [new(OrderPkColId, LineOrderFkColId)],
                    ConstraintName = "FK_order_lines_orders",
                    OnDelete = ForeignKeyReferentialAction.Cascade,
                    OnUpdate = ForeignKeyReferentialAction.NoAction,
                },
            },
        };

        AddKeyShapeTables(diagram);
        AddIncludeQueries(diagram);
        AddOptionalParameterQuery(diagram);
        AddOptionalOrGroupQuery(diagram);
        AddSelfReferenceTable(diagram);
        AddCompositeForeignKeyTables(diagram);
        AddGraphSaveExcludedNoteTable(diagram);
        AddIncludeGraphQueries(diagram);
        AddCustomerProfileTable(diagram);
        AddOwnAlternateKeyTables(diagram);
        AddLogicalReferenceTables(diagram);

        return diagram;
    }

    private static readonly Guid AnchorCodesId = new("ba800000-0000-0000-0000-000000000001");
    private static readonly Guid AnchorCodesPkColId = new("ba800000-0000-0000-0000-000000000002");
    private static readonly Guid AnchorId = new("ba800000-0000-0000-0000-000000000011");
    private static readonly Guid AnchorPkColId = new("ba800000-0000-0000-0000-000000000012");
    private static readonly Guid AnchorCodeColId = new("ba800000-0000-0000-0000-000000000013");
    private static readonly Guid AnchorLabelColId = new("ba800000-0000-0000-0000-000000000014");
    private static readonly Guid AnchorCodeUniqueId = new("ba800000-0000-0000-0000-000000000015");
    private static readonly Guid AnchorSoloUniqueId = new("ba800000-0000-0000-0000-000000000016");
    private static readonly Guid AnchorNearColId = new("ba800000-0000-0000-0000-000000000021");
    private static readonly Guid AnchorHomeColId = new("ba800000-0000-0000-0000-000000000022");
    private static readonly Guid AnchorLinkColId = new("ba800000-0000-0000-0000-000000000023");
    private static readonly Guid AnchorBaseColId = new("ba800000-0000-0000-0000-000000000024");
    private static readonly Guid AnchorSoloColId = new("ba800000-0000-0000-0000-000000000025");
    private static readonly Guid AnchorPairColId = new("ba800000-0000-0000-0000-000000000026");
    private static readonly Guid AnchorTailColId = new("ba800000-0000-0000-0000-000000000027");
    private static readonly Guid AnchorPairUniqueId = new("ba800000-0000-0000-0000-000000000017");
    private static readonly Guid AnchorCodesTagColId = new("ba800000-0000-0000-0000-000000000003");
    private static readonly Guid AnchorCodesTagUniqueId = new(
        "ba800000-0000-0000-0000-000000000004"
    );
    private static readonly Guid AnchorTagColId = new("ba800000-0000-0000-0000-000000000028");
    private static readonly Guid RelCodesTag = new("ba800000-0000-0000-0000-000000000116");
    private static readonly Guid RelAnchorPair = new("ba800000-0000-0000-0000-000000000106");
    private static readonly Guid RelAnchorTail = new("ba800000-0000-0000-0000-000000000107");
    private static readonly Guid RelAnchorNear = new("ba800000-0000-0000-0000-000000000101");
    private static readonly Guid RelAnchorHome = new("ba800000-0000-0000-0000-000000000102");
    private static readonly Guid RelAnchorLink = new("ba800000-0000-0000-0000-000000000103");
    private static readonly Guid RelAnchorBase = new("ba800000-0000-0000-0000-000000000104");
    private static readonly Guid RelAnchorSolo = new("ba800000-0000-0000-0000-000000000105");
    private static readonly Guid RelCodesLink = new("ba800000-0000-0000-0000-000000000113");
    private static readonly Guid RelCodesBase = new("ba800000-0000-0000-0000-000000000114");
    private static readonly Guid RelCodesSolo = new("ba800000-0000-0000-0000-000000000115");

    /// <summary>
    /// 自分の代替キーを参照する外部キーを 7 本持つ表 <c>anchors</c> と、そのうち 3 本の列がもう 1 本の外部キーで参照する表
    /// <c>anchor_codes</c>（主キーと一意な列だけの表）を足す
    /// </summary>
    /// <remarks>
    /// <para>
    /// 6 本は <c>anchors.anchor_code</c>（一意制約＝EF Core の代替キー）を参照する。<c>near_code</c>（NULL 許容）と
    /// <c>home_code</c>（NOT NULL）は外部キーが 1 本だけの列、<c>link_code</c>（NULL 許容）・<c>base_code</c>（NOT NULL）・
    /// <c>solo_code</c>（NULL 許容・一意）は <c>anchor_codes.anchor_code</c> も参照する列。EF Core 版は代替キーを自分の UPDATE で先に
    /// 書くので、自分を指す行ではその時点の外部キーの値が要り、書ける値が列ごとに違う（決まった形のシナリオ <c>own-key-*</c>）。
    /// </para>
    /// <para>
    /// 残る 1 本の <c>tail_code</c>（NULL 許容）は <c>pair_code</c> を参照する。<c>pair_code</c>（NOT NULL・一意）は
    /// <c>anchor_code</c> を参照する外部キーで、参照されるので代替キーでもある列。
    /// </para>
    /// <para>
    /// <c>tag_code</c>（NULL 許容）は、ほかの表の代替キー <c>anchor_codes.code_tag</c> を参照する。自分の代替キーを参照する外部キー
    /// だけを選ぶ判定が、ほかの表の代替キーを参照する外部キーを混ぜないことを見る列で、値は入れない。
    /// </para>
    /// <para>2 つの表のキーは同じ列名にして、値オブジェクトの型を共有する。ほかの列名はほかの表と重ねない。</para>
    /// <para>
    /// 列の幅は 36 文字以上にする。<c>anchor_codes</c> の主キーは GuidKey の値オブジェクトなので、幅が足りないとインメモリの
    /// シード値（GUID の文字列）が長さの検証に断られ、既定のシードを入れる起動が例外になる。
    /// </para>
    /// </remarks>
    private static void AddOwnAlternateKeyTables(ErDiagram diagram)
    {
        var codes = Table(
            AnchorCodesId,
            "anchor_codes",
            Key(AnchorCodesPkColId, "anchor_code", CodeType),
            CodeColumn(AnchorCodesTagColId, "code_tag", isForeignKey: false, isNullable: false)
        );
        codes.UniqueConstraints.Add(
            new UniqueConstraint
            {
                Id = AnchorCodesTagUniqueId,
                Name = "UQ_anchor_codes_tag",
                ColumnIds = [AnchorCodesTagColId],
            }
        );
        diagram.Entities.Add(codes);
        var anchor = Table(
            AnchorId,
            "anchors",
            Key(AnchorPkColId, "anchor_id", "int"),
            CodeColumn(AnchorCodeColId, "anchor_code", isForeignKey: false, isNullable: false),
            Text(AnchorLabelColId, "anchor_label"),
            CodeColumn(AnchorNearColId, "near_code", isForeignKey: true, isNullable: true),
            CodeColumn(AnchorHomeColId, "home_code", isForeignKey: true, isNullable: false),
            CodeColumn(AnchorLinkColId, "link_code", isForeignKey: true, isNullable: true),
            CodeColumn(AnchorBaseColId, "base_code", isForeignKey: true, isNullable: false),
            CodeColumn(AnchorSoloColId, "solo_code", isForeignKey: true, isNullable: true),
            CodeColumn(AnchorPairColId, "pair_code", isForeignKey: true, isNullable: false),
            CodeColumn(AnchorTailColId, "tail_code", isForeignKey: true, isNullable: true),
            CodeColumn(AnchorTagColId, "tag_code", isForeignKey: true, isNullable: true)
        );
        anchor.UniqueConstraints.Add(
            new UniqueConstraint
            {
                Id = AnchorCodeUniqueId,
                Name = "UQ_anchors_code",
                ColumnIds = [AnchorCodeColId],
            }
        );
        anchor.UniqueConstraints.Add(
            new UniqueConstraint
            {
                Id = AnchorSoloUniqueId,
                Name = "UQ_anchors_solo",
                ColumnIds = [AnchorSoloColId],
            }
        );
        anchor.UniqueConstraints.Add(
            new UniqueConstraint
            {
                Id = AnchorPairUniqueId,
                Name = "UQ_anchors_pair",
                ColumnIds = [AnchorPairColId],
            }
        );
        diagram.Entities.Add(anchor);

        AddReference(RelAnchorNear, AnchorId, AnchorCodeColId, AnchorNearColId, "near_own");
        AddReference(RelAnchorHome, AnchorId, AnchorCodeColId, AnchorHomeColId, "home_own");
        AddReference(RelAnchorLink, AnchorId, AnchorCodeColId, AnchorLinkColId, "link_own");
        AddReference(RelAnchorBase, AnchorId, AnchorCodeColId, AnchorBaseColId, "base_own");
        AddReference(RelAnchorSolo, AnchorId, AnchorCodeColId, AnchorSoloColId, "solo_own");
        AddReference(RelAnchorPair, AnchorId, AnchorCodeColId, AnchorPairColId, "pair_own");
        AddReference(RelAnchorTail, AnchorId, AnchorPairColId, AnchorTailColId, "tail_own");
        AddReference(RelCodesLink, AnchorCodesId, AnchorCodesPkColId, AnchorLinkColId, "link");
        AddReference(RelCodesBase, AnchorCodesId, AnchorCodesPkColId, AnchorBaseColId, "base");
        AddReference(RelCodesSolo, AnchorCodesId, AnchorCodesPkColId, AnchorSoloColId, "solo");
        AddReference(RelCodesTag, AnchorCodesId, AnchorCodesTagColId, AnchorTagColId, "tag");

        void AddReference(Guid id, Guid parent, Guid parentColumn, Guid column, string name) =>
            diagram.Relationships.Add(
                new Relationship
                {
                    Id = id,
                    Type = RelationshipType.OneToMany,
                    SourceEntityId = parent,
                    TargetEntityId = AnchorId,
                    ColumnPairs = [new(parentColumn, column)],
                    ConstraintName = $"FK_anchors_{name}",
                    OnDelete = ForeignKeyReferentialAction.NoAction,
                    OnUpdate = ForeignKeyReferentialAction.NoAction,
                }
            );

        static Column CodeColumn(Guid id, string name, bool isForeignKey, bool isNullable) =>
            new()
            {
                Id = id,
                Name = name,
                DataType = CodeType,
                IsForeignKey = isForeignKey,
                IsNullable = isNullable,
            };
    }

    /// <summary><c>anchors</c>・<c>anchor_codes</c> のキーの型</summary>
    private const string CodeType = "nvarchar(40)";

    private static readonly Guid ProfileId = new("ba700000-0000-0000-0000-000000000001");
    private static readonly Guid ProfilePkColId = new("ba700000-0000-0000-0000-000000000002");
    private static readonly Guid ProfileCustomerColId = new("ba700000-0000-0000-0000-000000000003");
    private static readonly Guid ProfileBioColId = new("ba700000-0000-0000-0000-000000000004");
    private static readonly Guid ProfileTierColId = new("ba700000-0000-0000-0000-000000000005");
    private static readonly Guid ProfileCustomerUniqueId = new(
        "ba700000-0000-0000-0000-000000000006"
    );
    private static readonly Guid RelCustomerProfile = new("ba700000-0000-0000-0000-000000000101");
    private static readonly Guid QueryCustomerWithProfile = new(
        "ba700000-0000-0000-0000-000000000201"
    );
    private static readonly Guid QueryCustomersWithProfile = new(
        "ba700000-0000-0000-0000-000000000202"
    );
    private static readonly Guid QueryProfilesWithCustomer = new(
        "ba700000-0000-0000-0000-000000000203"
    );

    /// <summary>
    /// 顧客の別の表への 1 対 1 の子 <c>customer_profiles</c> と、それを一緒に取る名前付きクエリ 3 本を足す
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>customer_profiles.customer_id</c> は顧客の主キーを参照する外部キー（NOT NULL・ON DELETE CASCADE）で、一意制約
    /// <c>UQ_customer_profiles_customer</c> を持つので 1 対 1 になる。グラフ保存の子（カスケード）で、顧客のナビゲーション
    /// <c>CustomerProfile</c>（単一）とプロフィールの親参照 <c>Customer</c> を持つ。子の型が親と別なので、自己参照の 1 対 1
    /// （<c>employees</c> の後継）と違って、子の主キー・子の表の SQL・子の型の追跡を通る。
    /// </para>
    /// <para>
    /// 名前付きクエリは、顧客 1 件と 1 対 1 の子（<c>FindWithProfile</c>）・顧客の一覧と 1 対 1 の子（<c>ListWithProfile</c>）・プロフィールの
    /// 一覧と顧客の親参照（<c>ListProfilesWithCustomer</c>）の 3 本（決まった形のシナリオ <c>one-to-one-*</c>）。<c>bio</c>・<c>tier</c> は
    /// ほかの表の列名と重ねない（値オブジェクトの型は列名で決まる）。<c>customer_id</c> は顧客の主キーの値オブジェクトを共有する。
    /// </para>
    /// </remarks>
    private static void AddCustomerProfileTable(ErDiagram diagram)
    {
        diagram.Entities.Add(
            new Entity
            {
                Id = ProfileId,
                TableName = "customer_profiles",
                Columns =
                {
                    Key(ProfilePkColId, "profile_id", "int"),
                    new Column
                    {
                        Id = ProfileCustomerColId,
                        Name = "customer_id",
                        DataType = "int",
                        IsForeignKey = true,
                        IsNullable = false,
                    },
                    Text(ProfileBioColId, "bio"),
                    new Column
                    {
                        Id = ProfileTierColId,
                        Name = "tier",
                        DataType = "int",
                        IsNullable = true,
                    },
                },
                UniqueConstraints =
                {
                    new UniqueConstraint
                    {
                        Id = ProfileCustomerUniqueId,
                        Name = "UQ_customer_profiles_customer",
                        ColumnIds = [ProfileCustomerColId],
                    },
                },
            }
        );
        diagram.Relationships.Add(
            new Relationship
            {
                Id = RelCustomerProfile,
                Type = RelationshipType.OneToOne,
                SourceEntityId = CustomerId,
                TargetEntityId = ProfileId,
                ColumnPairs = [new(CustomerPkColId, ProfileCustomerColId)],
                ConstraintName = "FK_customer_profiles_customers",
                OnDelete = ForeignKeyReferentialAction.Cascade,
                OnUpdate = ForeignKeyReferentialAction.NoAction,
            }
        );
        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryCustomerWithProfile,
                EntityId = CustomerId,
                Name = "FindWithProfile",
                Returns = QueryReturnShape.Single,
                Parameters =
                {
                    new QueryParameter { Name = "customerId", Type = "int32" },
                },
                Condition = "customer_id = @customerId",
                Includes =
                {
                    new QueryInclude
                    {
                        RelationshipId = RelCustomerProfile,
                        End = QueryIncludeEnd.Child,
                    },
                },
            }
        );
        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryCustomersWithProfile,
                EntityId = CustomerId,
                Name = "ListWithProfile",
                Returns = QueryReturnShape.List,
                Parameters =
                {
                    new QueryParameter { Name = "minId", Type = "int32" },
                },
                Condition = "customer_id >= @minId",
                OrderBy = { new QueryOrdering { ColumnId = CustomerPkColId } },
                Includes =
                {
                    new QueryInclude
                    {
                        RelationshipId = RelCustomerProfile,
                        End = QueryIncludeEnd.Child,
                    },
                },
            }
        );
        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryProfilesWithCustomer,
                EntityId = ProfileId,
                Name = "ListProfilesWithCustomer",
                Returns = QueryReturnShape.List,
                Parameters =
                {
                    new QueryParameter { Name = "minId", Type = "int32" },
                },
                Condition = "profile_id >= @minId",
                OrderBy = { new QueryOrdering { ColumnId = ProfilePkColId } },
                Includes =
                {
                    new QueryInclude
                    {
                        RelationshipId = RelCustomerProfile,
                        End = QueryIncludeEnd.Parent,
                    },
                },
            }
        );
    }

    private static readonly Guid NoteId = new("ba600000-0000-0000-0000-000000000001");
    private static readonly Guid NotePkColId = new("ba600000-0000-0000-0000-000000000002");
    private static readonly Guid NoteCustomerColId = new("ba600000-0000-0000-0000-000000000003");
    private static readonly Guid NoteTitleColId = new("ba600000-0000-0000-0000-000000000004");
    private static readonly Guid NoteAttachmentColId = new("ba600000-0000-0000-0000-000000000005");
    private static readonly Guid NoteCustomerTitleUniqueId = new(
        "ba600000-0000-0000-0000-000000000006"
    );
    private static readonly Guid RelCustomerNotes = new("ba600000-0000-0000-0000-000000000101");
    private static readonly Guid QueryCustomersWithNotes = new(
        "ba600000-0000-0000-0000-000000000201"
    );

    /// <summary>
    /// グラフ保存の対象にしない印の子 <c>customer_notes</c> と、顧客からの論理の 1 対多と、論理の一意制約と、その子を一緒に取る
    /// 名前付きクエリ <c>ListWithNotes</c> を足す
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>customers 1:N customer_notes</c> は論理の外部キー（<c>IsLogical</c>＝DDL に出ない）で、グラフ保存の対象にしない印
    /// （<c>ExcludeFromGraphSave</c>）を持つ。顧客のナビゲーション <c>CustomerNotes</c> はカスケードしない子で、グラフ保存・
    /// <c>MarkAdded(includeChildren: true)</c>・根の削除のカスケードが辿らず、名前付きクエリの Include では取れる（決まった形の
    /// シナリオが受け持つ）。論理の一意制約（<c>customer_id</c>, <c>note_title</c>）は DB に作らない。
    /// </para>
    /// <para>
    /// <c>attachment</c> は除外する無制限バイナリ（NULL 許容＝未取得状態は null）。<c>note_title</c> はほかの表の列名と重ねない
    /// （値オブジェクトの型は列名で決まる）。<c>customer_id</c> は顧客の主キーの値オブジェクトを共有する（<c>orders.customer_id</c> と同じ）。
    /// 乱数の生成器はこの表を作らない。
    /// </para>
    /// </remarks>
    private static void AddGraphSaveExcludedNoteTable(ErDiagram diagram)
    {
        diagram.Entities.Add(
            new Entity
            {
                Id = NoteId,
                TableName = "customer_notes",
                Columns =
                {
                    Key(NotePkColId, "note_id", "int"),
                    new Column
                    {
                        Id = NoteCustomerColId,
                        Name = "customer_id",
                        DataType = "int",
                        IsForeignKey = true,
                        IsNullable = false,
                    },
                    Text(NoteTitleColId, "note_title"),
                    // 無制限バイナリ（NULL 許容）＝除外対象。未取得状態は null
                    new Column
                    {
                        Id = NoteAttachmentColId,
                        Name = "attachment",
                        DataType = "varbinary(max)",
                        IsNullable = true,
                    },
                },
                UniqueConstraints =
                {
                    new UniqueConstraint
                    {
                        Id = NoteCustomerTitleUniqueId,
                        Name = "UQ_customer_notes_customer_title",
                        ColumnIds = [NoteCustomerColId, NoteTitleColId],
                        IsLogical = true,
                    },
                },
            }
        );
        diagram.Relationships.Add(
            new Relationship
            {
                Id = RelCustomerNotes,
                Type = RelationshipType.OneToMany,
                SourceEntityId = CustomerId,
                TargetEntityId = NoteId,
                ColumnPairs = [new(CustomerPkColId, NoteCustomerColId)],
                ConstraintName = "FK_customer_notes_customers",
                OnDelete = ForeignKeyReferentialAction.NoAction,
                OnUpdate = ForeignKeyReferentialAction.NoAction,
                IsLogical = true,
                ExcludeFromGraphSave = true,
            }
        );
        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryCustomersWithNotes,
                EntityId = CustomerId,
                Name = "ListWithNotes",
                Returns = QueryReturnShape.List,
                Parameters =
                {
                    new QueryParameter { Name = "minId", Type = "int32" },
                },
                Condition = "customer_id >= @minId",
                OrderBy = { new QueryOrdering { ColumnId = CustomerPkColId } },
                Includes =
                {
                    new QueryInclude
                    {
                        RelationshipId = RelCustomerNotes,
                        End = QueryIncludeEnd.Child,
                    },
                },
            }
        );
    }

    /// <summary>論理の外部キーの参照アクションの表の名前（派生の図から外すとき使う）</summary>
    /// <remarks>実際の外部キーで自分自身へ ON DELETE CASCADE する表は、SQL Server が作らせない。</remarks>
    public static IReadOnlyList<string> LogicalReferenceTableNames { get; } =
    ["folders", "folder_items"];

    private static readonly Guid FolderId = new("ba900000-0000-0000-0000-000000000001");
    private static readonly Guid FolderPkColId = new("ba900000-0000-0000-0000-000000000002");
    private static readonly Guid FolderNameColId = new("ba900000-0000-0000-0000-000000000003");
    private static readonly Guid FolderParentColId = new("ba900000-0000-0000-0000-000000000004");
    private static readonly Guid FolderShortcutColId = new("ba900000-0000-0000-0000-000000000005");
    private static readonly Guid FolderTemplateColId = new("ba900000-0000-0000-0000-000000000006");
    private static readonly Guid FolderVaultColId = new("ba900000-0000-0000-0000-000000000007");
    private static readonly Guid FolderItemId = new("ba900000-0000-0000-0000-000000000011");
    private static readonly Guid FolderItemPkColId = new("ba900000-0000-0000-0000-000000000012");
    private static readonly Guid FolderItemCaptionColId = new(
        "ba900000-0000-0000-0000-000000000013"
    );
    private static readonly Guid FolderItemHomeColId = new("ba900000-0000-0000-0000-000000000014");
    private static readonly Guid FolderItemLabelColId = new("ba900000-0000-0000-0000-000000000015");
    private static readonly Guid FolderItemScanColId = new("ba900000-0000-0000-0000-000000000016");
    private static readonly Guid FolderItemDigestColId = new(
        "ba900000-0000-0000-0000-000000000017"
    );
    private static readonly Guid RelFolderParent = new("ba900000-0000-0000-0000-000000000101");
    private static readonly Guid RelFolderShortcut = new("ba900000-0000-0000-0000-000000000102");
    private static readonly Guid RelFolderTemplate = new("ba900000-0000-0000-0000-000000000103");
    private static readonly Guid RelFolderVault = new("ba900000-0000-0000-0000-000000000104");
    private static readonly Guid RelFolderItemHome = new("ba900000-0000-0000-0000-000000000105");
    private static readonly Guid RelFolderItemLabel = new("ba900000-0000-0000-0000-000000000106");

    /// <summary>
    /// 論理の外部キーに参照アクションを付けた自己参照の表 <c>folders</c> と、その子の表 <c>folder_items</c> を足す
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>folders</c> の自己参照は 4 本（どれも NULL 許容の 1 対多）：論理の外部キーの <c>parent_folder_id</c>（CASCADE）・
    /// <c>shortcut_folder_id</c>（SET NULL）・<c>template_folder_id</c>（SET DEFAULT）と、実際の外部キーの <c>vault_folder_id</c>（CASCADE）。
    /// 論理の外部キーは DDL に出ないので、参照アクションは DB で動かず、参照先を消しても行は古い値のまま残る。
    /// </para>
    /// <para>
    /// <c>folder_items</c> は <c>folders</c> への外部キーを 2 本持つ：論理の <c>home_folder_id</c>（CASCADE）と、実際の
    /// <c>label_folder_id</c>（NO ACTION）。1 つの行に、消すフォルダーと残すフォルダーの 2 つの道から着く形を作る。主キーは bigint で、
    /// 除外する無制限バイナリを 2 列持つ：利用者が書く <c>scan</c>（Save フックの書き込みに渡すキーの型の違いを見る）と、計算列の
    /// <c>scan_digest</c>（値を持つ行の更新が断られず、計算列を書かないことを見る）。どちらも NULL 許容。
    /// </para>
    /// <para>列名はほかの表と重ねない（値オブジェクトの型は列名で決まる）。乱数の生成器はこの 2 表を作らない。</para>
    /// </remarks>
    private static void AddLogicalReferenceTables(ErDiagram diagram)
    {
        diagram.Entities.Add(
            new Entity
            {
                Id = FolderId,
                TableName = "folders",
                Columns =
                {
                    Key(FolderPkColId, "folder_id", "int"),
                    Text(FolderNameColId, "folder_name"),
                    FolderReference(FolderParentColId, "parent_folder_id"),
                    FolderReference(FolderShortcutColId, "shortcut_folder_id"),
                    FolderReference(FolderTemplateColId, "template_folder_id"),
                    FolderReference(FolderVaultColId, "vault_folder_id"),
                },
            }
        );
        diagram.Entities.Add(
            new Entity
            {
                Id = FolderItemId,
                TableName = "folder_items",
                Columns =
                {
                    Key(FolderItemPkColId, "folder_item_id", "bigint"),
                    Text(FolderItemCaptionColId, "item_caption"),
                    FolderReference(FolderItemHomeColId, "home_folder_id"),
                    FolderReference(FolderItemLabelColId, "label_folder_id"),
                    new Column
                    {
                        Id = FolderItemScanColId,
                        Name = "scan",
                        DataType = "varbinary(max)",
                        IsNullable = true,
                    },
                    // DB が値を作る無制限バイナリ（DDL は式を持てないので、この DB では普通の列になる）
                    new Column
                    {
                        Id = FolderItemDigestColId,
                        Name = "scan_digest",
                        DataType = "varbinary(max)",
                        IsNullable = true,
                        IsComputed = true,
                    },
                },
            }
        );

        foreach (
            var (id, child, column, name, action, isLogical) in new[]
            {
                (
                    RelFolderParent,
                    FolderId,
                    FolderParentColId,
                    "FK_folders_parent",
                    ForeignKeyReferentialAction.Cascade,
                    true
                ),
                (
                    RelFolderShortcut,
                    FolderId,
                    FolderShortcutColId,
                    "FK_folders_shortcut",
                    ForeignKeyReferentialAction.SetNull,
                    true
                ),
                (
                    RelFolderTemplate,
                    FolderId,
                    FolderTemplateColId,
                    "FK_folders_template",
                    ForeignKeyReferentialAction.SetDefault,
                    true
                ),
                (
                    RelFolderVault,
                    FolderId,
                    FolderVaultColId,
                    "FK_folders_vault",
                    ForeignKeyReferentialAction.Cascade,
                    false
                ),
                (
                    RelFolderItemHome,
                    FolderItemId,
                    FolderItemHomeColId,
                    "FK_folder_items_home",
                    ForeignKeyReferentialAction.Cascade,
                    true
                ),
                (
                    RelFolderItemLabel,
                    FolderItemId,
                    FolderItemLabelColId,
                    "FK_folder_items_label",
                    ForeignKeyReferentialAction.NoAction,
                    false
                ),
            }
        )
        {
            diagram.Relationships.Add(
                new Relationship
                {
                    Id = id,
                    Type = RelationshipType.OneToMany,
                    SourceEntityId = FolderId,
                    TargetEntityId = child,
                    ColumnPairs = [new(FolderPkColId, column)],
                    ConstraintName = name,
                    OnDelete = action,
                    OnUpdate = ForeignKeyReferentialAction.NoAction,
                    IsLogical = isLogical,
                }
            );
        }
    }

    /// <summary>フォルダーの主キーを参照する列（int・NULL 許容）</summary>
    private static Column FolderReference(Guid id, string name) =>
        new()
        {
            Id = id,
            Name = name,
            DataType = "int",
            IsForeignKey = true,
            IsNullable = true,
        };

    private static readonly Guid DepotId = new("ba500000-0000-0000-0000-000000000001");
    private static readonly Guid DepotPkColId = new("ba500000-0000-0000-0000-000000000002");
    private static readonly Guid DepotCountryColId = new("ba500000-0000-0000-0000-000000000003");
    private static readonly Guid DepotSiteColId = new("ba500000-0000-0000-0000-000000000004");
    private static readonly Guid DepotPlaceUniqueId = new("ba500000-0000-0000-0000-000000000005");
    private static readonly Guid VisitId = new("ba500000-0000-0000-0000-000000000011");
    private static readonly Guid VisitPkColId = new("ba500000-0000-0000-0000-000000000012");
    private static readonly Guid VisitCountryColId = new("ba500000-0000-0000-0000-000000000013");
    private static readonly Guid VisitSiteColId = new("ba500000-0000-0000-0000-000000000014");
    private static readonly Guid RelDepotVisits = new("ba500000-0000-0000-0000-000000000101");

    /// <summary>
    /// 複合の外部キーの親子 <c>depots</c>・<c>depot_visits</c> を足す
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>depot_visits</c> は（<c>visit_country</c>, <c>visit_site</c>）で <c>depots</c> の一意制約（<c>depot_country</c>, <c>depot_site</c>）を
    /// 参照する（NO ACTION）。子の 2 列と親の <c>depot_site</c> は NULL 許容で、どちらかが NULL の組は外部キーが参照を持たない
    /// （参照の照会 <c>CheckReferencesAsync</c> の数えない形。親の組に NULL があれば、同じ列が NULL の子があっても数えない）。
    /// 参照の照会は全列が一致する子だけを数える（決まった形のシナリオ <c>reference-check-*</c>）。
    /// </para>
    /// <para>
    /// 列ペアが 2 組の外部キーはナビゲーションを作らないので、グラフ保存・Include の形は変えない。列名はほかの表と重ねない。
    /// </para>
    /// </remarks>
    private static void AddCompositeForeignKeyTables(ErDiagram diagram)
    {
        diagram.Entities.Add(
            new Entity
            {
                Id = DepotId,
                TableName = "depots",
                Columns =
                {
                    Key(DepotPkColId, "depot_id", "int"),
                    new Column
                    {
                        Id = DepotCountryColId,
                        Name = "depot_country",
                        DataType = "nvarchar(10)",
                        IsNullable = false,
                    },
                    new Column
                    {
                        Id = DepotSiteColId,
                        Name = "depot_site",
                        DataType = "int",
                        IsNullable = true,
                    },
                },
                UniqueConstraints =
                {
                    new UniqueConstraint
                    {
                        Id = DepotPlaceUniqueId,
                        Name = "UQ_depots_place",
                        ColumnIds = [DepotCountryColId, DepotSiteColId],
                    },
                },
            }
        );
        diagram.Entities.Add(
            new Entity
            {
                Id = VisitId,
                TableName = "depot_visits",
                Columns =
                {
                    Key(VisitPkColId, "visit_id", "int"),
                    new Column
                    {
                        Id = VisitCountryColId,
                        Name = "visit_country",
                        DataType = "nvarchar(10)",
                        IsForeignKey = true,
                        IsNullable = true,
                    },
                    new Column
                    {
                        Id = VisitSiteColId,
                        Name = "visit_site",
                        DataType = "int",
                        IsForeignKey = true,
                        IsNullable = true,
                    },
                },
            }
        );
        diagram.Relationships.Add(
            new Relationship
            {
                Id = RelDepotVisits,
                Type = RelationshipType.OneToMany,
                SourceEntityId = DepotId,
                TargetEntityId = VisitId,
                ColumnPairs =
                [
                    new(DepotCountryColId, VisitCountryColId),
                    new(DepotSiteColId, VisitSiteColId),
                ],
                ConstraintName = "FK_depot_visits_depots",
                OnDelete = ForeignKeyReferentialAction.NoAction,
                OnUpdate = ForeignKeyReferentialAction.NoAction,
            }
        );
    }

    private static readonly Guid EmployeeId = new("ba400000-0000-0000-0000-000000000001");
    private static readonly Guid EmployeePkColId = new("ba400000-0000-0000-0000-000000000002");
    private static readonly Guid EmployeeNameColId = new("ba400000-0000-0000-0000-000000000003");
    private static readonly Guid EmployeeManagerColId = new("ba400000-0000-0000-0000-000000000004");
    private static readonly Guid EmployeeMentorColId = new("ba400000-0000-0000-0000-000000000005");
    private static readonly Guid EmployeeSuccessorColId = new(
        "ba400000-0000-0000-0000-000000000006"
    );
    private static readonly Guid EmployeeSuccessorUniqueId = new(
        "ba400000-0000-0000-0000-000000000007"
    );
    private static readonly Guid RelEmployeeManager = new("ba400000-0000-0000-0000-000000000101");
    private static readonly Guid RelEmployeeMentor = new("ba400000-0000-0000-0000-000000000102");
    private static readonly Guid RelEmployeeSuccessor = new("ba400000-0000-0000-0000-000000000103");
    private static readonly Guid QueryEmployeesWithReports = new(
        "ba400000-0000-0000-0000-000000000201"
    );
    private static readonly Guid QueryEmployeesWithSuperiors = new(
        "ba400000-0000-0000-0000-000000000202"
    );
    private static readonly Guid QueryEmployeesWithBothEnds = new(
        "ba400000-0000-0000-0000-000000000203"
    );
    private static readonly Guid QueryEmployeesPlain = new("ba400000-0000-0000-0000-000000000204");

    /// <summary>
    /// 自己参照の表 <c>employees</c> と、その名前付きクエリ（子の端・親の端・両端の Include と、Include の無いもの）を足す
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>manager_id</c>・<c>mentor_id</c> は employees を参照する自己参照の 1 対多（NULL 許容）、<c>successor_id</c> は一意制約を持つ
    /// 自己参照の 1 対 1（NULL 許容）。どれも NO ACTION。同じ表への外部キーが 3 本あるので、ナビゲーションは役割名で名付く
    /// （<c>EmployeesByManager</c>・<c>EmployeesByMentor</c>・<c>EmployeeBySuccessor</c>＝後継に自分を指名した社員）。親参照は外部キーの列の
    /// 役割名（<c>Manager</c>・<c>Mentor</c>・<c>Successor</c>）。
    /// </para>
    /// <para>
    /// 1 対 1 の自己参照は、EF Core の Fluent 構成で関係の向きを明示しないと主と依存を取り違える形（決まった形のシナリオ
    /// <c>self-reference-*</c>）。列名はほかの表と重ねない（値オブジェクトの型は列名で決まる）。
    /// </para>
    /// </remarks>
    private static void AddSelfReferenceTable(ErDiagram diagram)
    {
        diagram.Entities.Add(
            new Entity
            {
                Id = EmployeeId,
                TableName = "employees",
                Columns =
                {
                    new Column
                    {
                        Id = EmployeePkColId,
                        Name = "id",
                        DataType = "int",
                        IsPrimaryKey = true,
                        IsNullable = false,
                    },
                    new Column
                    {
                        Id = EmployeeNameColId,
                        Name = "employee_name",
                        DataType = "nvarchar(50)",
                        IsNullable = false,
                    },
                    SelfForeignKey(EmployeeManagerColId, "manager_id"),
                    SelfForeignKey(EmployeeMentorColId, "mentor_id"),
                    SelfForeignKey(EmployeeSuccessorColId, "successor_id"),
                },
                UniqueConstraints =
                {
                    new UniqueConstraint
                    {
                        Id = EmployeeSuccessorUniqueId,
                        Name = "UQ_employees_successor",
                        ColumnIds = [EmployeeSuccessorColId],
                    },
                },
            }
        );
        diagram.Relationships.Add(
            SelfRelationship(
                RelEmployeeManager,
                RelationshipType.OneToMany,
                EmployeeManagerColId,
                "FK_employees_manager"
            )
        );
        diagram.Relationships.Add(
            SelfRelationship(
                RelEmployeeMentor,
                RelationshipType.OneToMany,
                EmployeeMentorColId,
                "FK_employees_mentor"
            )
        );
        diagram.Relationships.Add(
            SelfRelationship(
                RelEmployeeSuccessor,
                RelationshipType.OneToOne,
                EmployeeSuccessorColId,
                "FK_employees_successor"
            )
        );
        AddEmployeeQuery(
            diagram,
            QueryEmployeesWithReports,
            "ListWithReportsAndPredecessor",
            (RelEmployeeManager, QueryIncludeEnd.Child),
            (RelEmployeeSuccessor, QueryIncludeEnd.Child)
        );
        AddEmployeeQuery(
            diagram,
            QueryEmployeesWithSuperiors,
            "ListWithSuperiors",
            (RelEmployeeManager, QueryIncludeEnd.Parent),
            (RelEmployeeMentor, QueryIncludeEnd.Parent),
            (RelEmployeeSuccessor, QueryIncludeEnd.Parent)
        );
        AddEmployeeQuery(
            diagram,
            QueryEmployeesWithBothEnds,
            "ListWithBothEnds",
            (RelEmployeeManager, QueryIncludeEnd.Parent),
            (RelEmployeeManager, QueryIncludeEnd.Child),
            (RelEmployeeSuccessor, QueryIncludeEnd.Parent),
            (RelEmployeeSuccessor, QueryIncludeEnd.Child)
        );
        AddEmployeeQuery(diagram, QueryEmployeesPlain, "ListFrom");
    }

    /// <summary>employees の名前付きクエリ（Id の下限・Id の順の一覧）を足す</summary>
    /// <param name="diagram">図</param>
    /// <param name="id">クエリの Id</param>
    /// <param name="name">クエリの名前</param>
    /// <param name="includes">一緒に取る自己参照の関係と端</param>
    private static void AddEmployeeQuery(
        ErDiagram diagram,
        Guid id,
        string name,
        params (Guid Relationship, QueryIncludeEnd End)[] includes
    )
    {
        var query = new QueryDefinition
        {
            Id = id,
            EntityId = EmployeeId,
            Name = name,
            Returns = QueryReturnShape.List,
            Parameters =
            {
                new QueryParameter { Name = "minId", Type = "int32" },
            },
            Condition = "id >= @minId",
            OrderBy = { new QueryOrdering { ColumnId = EmployeePkColId } },
        };

        foreach (var (relationship, end) in includes)
        {
            query.Includes.Add(new QueryInclude { RelationshipId = relationship, End = end });
        }

        diagram.Queries.Add(query);
    }

    /// <summary>employees から自分自身の主キーへの外部キーの列（int・NULL 許容）</summary>
    private static Column SelfForeignKey(Guid id, string name) =>
        new()
        {
            Id = id,
            Name = name,
            DataType = "int",
            IsForeignKey = true,
            IsNullable = true,
        };

    /// <summary>employees から自分自身への関係（ON DELETE・ON UPDATE とも NO ACTION）</summary>
    private static Relationship SelfRelationship(
        Guid id,
        RelationshipType type,
        Guid childColumn,
        string name
    ) =>
        new()
        {
            Id = id,
            Type = type,
            SourceEntityId = EmployeeId,
            TargetEntityId = EmployeeId,
            ColumnPairs = [new(EmployeePkColId, childColumn)],
            ConstraintName = name,
            OnDelete = ForeignKeyReferentialAction.NoAction,
            OnUpdate = ForeignKeyReferentialAction.NoAction,
        };

    private static readonly Guid QueryOrdersWithCustomer = new(
        "b9500000-0000-0000-0000-000000000001"
    );
    private static readonly Guid QueryOrderWithCustomerAndLines = new(
        "b9500000-0000-0000-0000-000000000002"
    );
    private static readonly Guid QueryCustomersWithOrdersAndReferrals = new(
        "b9500000-0000-0000-0000-000000000003"
    );
    private static readonly Guid QueryContactsWithOwnerAndWatcher = new(
        "b9500000-0000-0000-0000-000000000004"
    );

    /// <summary>
    /// 一緒に取るナビゲーション（Include）のある名前付きクエリを足す。親参照（外部キーあり・NULL の外部キー）・子の一覧・
    /// 両方・役割名のリレーション（contacts の owner と watcher）・自己参照の子の一覧・単一・条件＋並び順＋ページングの形
    /// </summary>
    private static void AddIncludeQueries(ErDiagram diagram)
    {
        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryOrdersWithCustomer,
                EntityId = OrderId,
                Name = "ListWithCustomer",
                Returns = QueryReturnShape.List,
                Parameters =
                {
                    new QueryParameter { Name = "minAmount", Type = "decimal(10,2)" },
                },
                Condition = "amount >= @minAmount",
                OrderBy = { new QueryOrdering { ColumnId = OrderPkColId } },
                HasPaging = true,
                Includes =
                {
                    new QueryInclude
                    {
                        RelationshipId = RelCustomerOrders,
                        End = QueryIncludeEnd.Parent,
                    },
                },
            }
        );
        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryOrderWithCustomerAndLines,
                EntityId = OrderId,
                Name = "FindWithCustomerAndLines",
                Returns = QueryReturnShape.Single,
                Parameters =
                {
                    new QueryParameter { Name = "orderId", Type = "int32" },
                },
                Condition = "order_id = @orderId",
                Includes =
                {
                    new QueryInclude
                    {
                        RelationshipId = RelCustomerOrders,
                        End = QueryIncludeEnd.Parent,
                    },
                    new QueryInclude
                    {
                        RelationshipId = RelOrderLines,
                        End = QueryIncludeEnd.Child,
                    },
                },
            }
        );
        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryCustomersWithOrdersAndReferrals,
                EntityId = CustomerId,
                Name = "ListWithOrdersAndReferrals",
                Returns = QueryReturnShape.List,
                Parameters =
                {
                    new QueryParameter { Name = "minId", Type = "int32" },
                },
                Condition = "customer_id >= @minId",
                OrderBy = { new QueryOrdering { ColumnId = CustomerPkColId } },
                Includes =
                {
                    new QueryInclude
                    {
                        RelationshipId = RelCustomerOrders,
                        End = QueryIncludeEnd.Child,
                    },
                    new QueryInclude
                    {
                        RelationshipId = RelCustomerReferrals,
                        End = QueryIncludeEnd.Child,
                    },
                },
            }
        );
        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryContactsWithOwnerAndWatcher,
                EntityId = ContactId,
                Name = "ListWithOwnerAndWatcher",
                Returns = QueryReturnShape.List,
                Parameters =
                {
                    new QueryParameter { Name = "minId", Type = "int32" },
                },
                Condition = "contact_id >= @minId",
                OrderBy = { new QueryOrdering { ColumnId = ContactPkColId } },
                Includes =
                {
                    new QueryInclude
                    {
                        RelationshipId = RelContactOwner,
                        End = QueryIncludeEnd.Parent,
                    },
                    new QueryInclude
                    {
                        RelationshipId = RelContactWatcher,
                        End = QueryIncludeEnd.Parent,
                    },
                },
            }
        );
    }

    private static readonly Guid QueryCustomerWithGraph = new(
        "b9500000-0000-0000-0000-000000000007"
    );
    private static readonly Guid QueryCustomersWithGraphAndNotes = new(
        "b9500000-0000-0000-0000-000000000008"
    );
    private static readonly Guid QueryOrderWithGraphAndCustomer = new(
        "b9500000-0000-0000-0000-000000000009"
    );

    /// <summary>
    /// 集約をまとめて読む印（<see cref="QueryDefinition.IncludeGraph"/>）の名前付きクエリを足す（named-query-include-graph-* のシナリオ）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 顧客の集約は、注文 → 明細の 2 段と、連絡先の一覧 5 本（owner・watcher・backup・fallback・customer_code の役割名）。自己参照の
    /// 紹介の一覧と、グラフ保存の対象にしない <c>customer_notes</c> は辿らない。印だけの単一 <c>FindWithGraph</c>、印と Include の一覧
    /// <c>ListWithGraphAndNotes</c>（注文の一覧は集約の節へ合流し、<c>CustomerNotes</c> は Include で読む）、注文の印と根の親参照の単一
    /// <c>FindWithGraphAndCustomer</c> の 3 本。
    /// </para>
    /// </remarks>
    private static void AddIncludeGraphQueries(ErDiagram diagram)
    {
        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryCustomerWithGraph,
                EntityId = CustomerId,
                Name = "FindWithGraph",
                Returns = QueryReturnShape.Single,
                IncludeGraph = true,
                Parameters =
                {
                    new QueryParameter { Name = "customerId", Type = "int32" },
                },
                Condition = "customer_id = @customerId",
            }
        );
        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryCustomersWithGraphAndNotes,
                EntityId = CustomerId,
                Name = "ListWithGraphAndNotes",
                Returns = QueryReturnShape.List,
                IncludeGraph = true,
                Parameters =
                {
                    new QueryParameter { Name = "minId", Type = "int32" },
                },
                Condition = "customer_id >= @minId",
                OrderBy = { new QueryOrdering { ColumnId = CustomerPkColId } },
                Includes =
                {
                    new QueryInclude
                    {
                        RelationshipId = RelCustomerOrders,
                        End = QueryIncludeEnd.Child,
                    },
                    new QueryInclude
                    {
                        RelationshipId = RelCustomerNotes,
                        End = QueryIncludeEnd.Child,
                    },
                },
            }
        );
        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryOrderWithGraphAndCustomer,
                EntityId = OrderId,
                Name = "FindWithGraphAndCustomer",
                Returns = QueryReturnShape.Single,
                IncludeGraph = true,
                Parameters =
                {
                    new QueryParameter { Name = "orderId", Type = "int32" },
                },
                Condition = "order_id = @orderId",
                Includes =
                {
                    new QueryInclude
                    {
                        RelationshipId = RelCustomerOrders,
                        End = QueryIncludeEnd.Parent,
                    },
                },
            }
        );
    }

    private static readonly Guid QueryOrdersOptional = new("b9500000-0000-0000-0000-000000000005");

    /// <summary>
    /// 省略できるパラメータ（<see cref="QueryParameter.OmitWhen"/>）を持つ名前付きクエリを足す。印の無い項・null なら外す
    /// 素の型のリスト（値オブジェクトの列へ持ち上げる）・null なら外す値型・null か空なら外す文字列を、Include（顧客の親参照）と並び順・
    /// ページングと組む（named-query-optional-* のシナリオ）
    /// </summary>
    private static void AddOptionalParameterQuery(ErDiagram diagram) =>
        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryOrdersOptional,
                EntityId = OrderId,
                Name = "ListOptional",
                Returns = QueryReturnShape.List,
                Parameters =
                {
                    new QueryParameter { Name = "minId", Type = "int32" },
                    new QueryParameter
                    {
                        Name = "customerIds",
                        Type = "int32",
                        IsList = true,
                        OmitWhen = QueryParameterOmission.WhenNull,
                    },
                    new QueryParameter
                    {
                        Name = "minAmount",
                        Type = "decimal(10,2)",
                        OmitWhen = QueryParameterOmission.WhenNull,
                    },
                    new QueryParameter
                    {
                        Name = "memo",
                        Type = "string(100)",
                        OmitWhen = QueryParameterOmission.WhenNullOrEmpty,
                    },
                },
                Condition =
                    "order_id >= @minId AND customer_id IN @customerIds AND amount >= @minAmount AND memo = @memo",
                OrderBy = { new QueryOrdering { ColumnId = OrderPkColId } },
                HasPaging = true,
                Includes =
                {
                    new QueryInclude
                    {
                        RelationshipId = RelCustomerOrders,
                        End = QueryIncludeEnd.Parent,
                    },
                },
            }
        );

    private static readonly Guid QueryOrdersAnyOf = new("b9500000-0000-0000-0000-000000000006");

    /// <summary>
    /// 省略できるパラメータを OR 群の選択肢に持つ名前付きクエリを足す。違うパラメータの選択肢の群（null なら外すリスト・
    /// null なら外す値型・null か空なら外す文字列）と、同じパラメータの選択肢の群（null なら外す値型）を、印の無い項と
    /// 並び順・ページングと組む（named-query-optional-or-group のシナリオ）
    /// </summary>
    private static void AddOptionalOrGroupQuery(ErDiagram diagram) =>
        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryOrdersAnyOf,
                EntityId = OrderId,
                Name = "ListAnyOf",
                Returns = QueryReturnShape.List,
                Parameters =
                {
                    new QueryParameter { Name = "minId", Type = "int32" },
                    new QueryParameter
                    {
                        Name = "customerIds",
                        Type = "int32",
                        IsList = true,
                        OmitWhen = QueryParameterOmission.WhenNull,
                    },
                    new QueryParameter
                    {
                        Name = "minAmount",
                        Type = "decimal(10,2)",
                        OmitWhen = QueryParameterOmission.WhenNull,
                    },
                    new QueryParameter
                    {
                        Name = "memo",
                        Type = "string(100)",
                        OmitWhen = QueryParameterOmission.WhenNullOrEmpty,
                    },
                    new QueryParameter
                    {
                        Name = "pick",
                        Type = "int32",
                        OmitWhen = QueryParameterOmission.WhenNull,
                    },
                },
                Condition =
                    "order_id >= @minId AND (customer_id IN @customerIds OR amount >= @minAmount OR memo = @memo) AND (order_id = @pick OR customer_id = @pick)",
                OrderBy = { new QueryOrdering { ColumnId = OrderPkColId } },
                HasPaging = true,
            }
        );

    /// <summary>連絡先から顧客の主キーへの外部キーの列（int）</summary>
    private static Column ContactForeignKey(Guid id, string name, bool nullable) =>
        new()
        {
            Id = id,
            Name = name,
            DataType = "int",
            IsForeignKey = true,
            IsNullable = nullable,
        };

    /// <summary>顧客から連絡先への 1 対多（ON UPDATE は NO ACTION）</summary>
    private static Relationship ContactRelationship(
        Guid id,
        Guid parentColumn,
        Guid childColumn,
        string name,
        ForeignKeyReferentialAction onDelete
    ) =>
        new()
        {
            Id = id,
            Type = RelationshipType.OneToMany,
            SourceEntityId = CustomerId,
            TargetEntityId = ContactId,
            ColumnPairs = [new(parentColumn, childColumn)],
            ConstraintName = name,
            OnDelete = onDelete,
            OnUpdate = ForeignKeyReferentialAction.NoAction,
        };

    /// <summary>キーと表名の形の表の名前（派生の図から外すとき使う）</summary>
    public static IReadOnlyList<string> KeyShapeTableNames { get; } =
    ["tokens", "token_uses", "blobs", "blob_tags", "main.regions", "main.region_notes"];

    private static readonly Guid TokenId = new("ba100000-0000-0000-0000-000000000001");
    private static readonly Guid TokenPkColId = new("ba100000-0000-0000-0000-000000000002");
    private static readonly Guid TokenCaptionColId = new("ba100000-0000-0000-0000-000000000003");
    private static readonly Guid TokenUseId = new("ba100000-0000-0000-0000-000000000011");
    private static readonly Guid TokenUsePkColId = new("ba100000-0000-0000-0000-000000000012");
    private static readonly Guid TokenUseFkColId = new("ba100000-0000-0000-0000-000000000013");
    private static readonly Guid TokenUsePurposeColId = new("ba100000-0000-0000-0000-000000000014");
    private static readonly Guid RelTokenUses = new("ba100000-0000-0000-0000-000000000101");

    private static readonly Guid BlobId = new("ba200000-0000-0000-0000-000000000001");
    private static readonly Guid BlobPkColId = new("ba200000-0000-0000-0000-000000000002");
    private static readonly Guid BlobTitleColId = new("ba200000-0000-0000-0000-000000000003");
    private static readonly Guid BlobTagId = new("ba200000-0000-0000-0000-000000000011");
    private static readonly Guid BlobTagPkColId = new("ba200000-0000-0000-0000-000000000012");
    private static readonly Guid BlobTagFkColId = new("ba200000-0000-0000-0000-000000000013");
    private static readonly Guid BlobTagTextColId = new("ba200000-0000-0000-0000-000000000014");
    private static readonly Guid RelBlobTags = new("ba200000-0000-0000-0000-000000000101");

    private static readonly Guid RegionId = new("ba300000-0000-0000-0000-000000000001");
    private static readonly Guid RegionPkColId = new("ba300000-0000-0000-0000-000000000002");
    private static readonly Guid RegionNameColId = new("ba300000-0000-0000-0000-000000000003");
    private static readonly Guid RegionPhotoColId = new("ba300000-0000-0000-0000-000000000004");
    private static readonly Guid RegionNoteId = new("ba300000-0000-0000-0000-000000000011");
    private static readonly Guid RegionNotePkColId = new("ba300000-0000-0000-0000-000000000012");
    private static readonly Guid RegionNoteFkColId = new("ba300000-0000-0000-0000-000000000013");
    private static readonly Guid RegionNoteBodyColId = new("ba300000-0000-0000-0000-000000000014");
    private static readonly Guid RelRegionNotes = new("ba300000-0000-0000-0000-000000000101");

    /// <summary>キーと表名の形の親子 3 組を図へ足す</summary>
    private static void AddKeyShapeTables(ErDiagram diagram)
    {
        AddParentAndChild(
            diagram,
            Table(
                TokenId,
                "tokens",
                Key(TokenPkColId, "token_id", "nvarchar(36)"),
                Text(TokenCaptionColId, "caption")
            ),
            Table(
                TokenUseId,
                "token_uses",
                Key(TokenUsePkColId, "use_id", "int"),
                Reference(TokenUseFkColId, "token_id", "nvarchar(36)"),
                Text(TokenUsePurposeColId, "purpose")
            ),
            RelTokenUses,
            TokenPkColId,
            TokenUseFkColId,
            "FK_token_uses_tokens"
        );

        AddParentAndChild(
            diagram,
            Table(
                BlobId,
                "blobs",
                Key(BlobPkColId, "hash", "binary(4)"),
                Text(BlobTitleColId, "title")
            ),
            Table(
                BlobTagId,
                "blob_tags",
                Key(BlobTagPkColId, "tag_id", "int"),
                Reference(BlobTagFkColId, "hash", "binary(4)"),
                Text(BlobTagTextColId, "tag_text")
            ),
            RelBlobTags,
            BlobPkColId,
            BlobTagFkColId,
            "FK_blob_tags_blobs"
        );

        AddParentAndChild(
            diagram,
            Table(
                RegionId,
                "main.regions",
                Key(RegionPkColId, "region_id", "int"),
                Text(RegionNameColId, "region_name"),
                new Column
                {
                    Id = RegionPhotoColId,
                    Name = "photo",
                    DataType = "varbinary(max)",
                    IsNullable = true,
                }
            ),
            Table(
                RegionNoteId,
                "main.region_notes",
                Key(RegionNotePkColId, "region_note_id", "int"),
                Reference(RegionNoteFkColId, "region_id", "int"),
                Text(RegionNoteBodyColId, "body")
            ),
            RelRegionNotes,
            RegionPkColId,
            RegionNoteFkColId,
            "FK_region_notes_regions"
        );
    }

    /// <summary>親と子と、子から親への 1 対多（ON DELETE CASCADE）を足す</summary>
    private static void AddParentAndChild(
        ErDiagram diagram,
        Entity parent,
        Entity child,
        Guid relationshipId,
        Guid parentColumn,
        Guid childColumn,
        string constraintName
    )
    {
        diagram.Entities.Add(parent);
        diagram.Entities.Add(child);
        diagram.Relationships.Add(
            new Relationship
            {
                Id = relationshipId,
                Type = RelationshipType.OneToMany,
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
                ColumnPairs = [new(parentColumn, childColumn)],
                ConstraintName = constraintName,
                OnDelete = ForeignKeyReferentialAction.Cascade,
                OnUpdate = ForeignKeyReferentialAction.NoAction,
            }
        );
    }

    private static Entity Table(Guid id, string name, params Column[] columns)
    {
        var entity = new Entity { Id = id, TableName = name };

        foreach (var column in columns)
        {
            entity.Columns.Add(column);
        }

        return entity;
    }

    private static Column Key(Guid id, string name, string type) =>
        new()
        {
            Id = id,
            Name = name,
            DataType = type,
            IsPrimaryKey = true,
            IsNullable = false,
        };

    private static Column Reference(Guid id, string name, string type) =>
        new()
        {
            Id = id,
            Name = name,
            DataType = type,
            IsForeignKey = true,
            IsNullable = false,
        };

    private static Column Text(Guid id, string name) =>
        new()
        {
            Id = id,
            Name = name,
            DataType = "nvarchar(30)",
            IsNullable = false,
        };
}
