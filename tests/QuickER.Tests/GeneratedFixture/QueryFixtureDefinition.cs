using QuickER.CodeGen.CSharp;
using QuickER.Model;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// 名前付きクエリ入りの固定フィクスチャを生成する単一ソース
/// </summary>
/// <remarks>
/// <para>
/// 入力の ER 図は方言可搬フィクスチャ（<see cref="Tests.GeneratedPortableFixture.PortableFixtureDefinition"/>）と
/// 同一の 2 エンティティ（customers / orders・VO 有効）に、<b>名前付きクエリ定義を追加</b>したもの。
/// オプションは SQLite 方言のQuickER 版 Repository＋EF Core 併存（<c>SqlitePortableFixture</c> と同プロファイル）で、
/// 生成されたクエリメソッドを実ファイル DB（Docker 不要＝CI 常時実行）のQuickER・EF Core 両実装で意味検証できる。
/// </para>
/// <para>
/// クエリはミニ DSL の全戻り形（一覧・単一・件数・射影）・文字列一致・IN（VO 列×リストパラメータ）・
/// ページング・自由 SQL の全戻り形（一覧・単一・件数・スカラー・射影。リストパラメータの IN 展開込み）・
/// manual を網羅する。
/// </para>
/// <para>
/// あわせて<b>グラフ取得糖衣（<c>IncludeGraph()</c>）の実行時検証</b>用に 3 階層チェーンを持つ
/// （<see cref="AddOrderLineTable"/>）。3 実装先（QuickER 版 SQLite・EF Core・インメモリ）が 1 つの namespace に
/// 同居するこのフィクスチャは、深い Include ツリーの解決を実行器間でパリティ検証する最小の置き場になる
/// （SQL Server は同じ図を方言だけ差し替えた
/// <see cref="Tests.GeneratedUniquenessSqlServerFixture.UniquenessSqlServerFixtureDefinition"/> が担う）。
/// </para>
/// <para>
/// 自己参照テーブル（<c>nodes</c>＝<see cref="Tests.GeneratedFixture.SelfReferenceTableDefinition"/>）も持つ。
/// 値オブジェクトの型解決が「子側の列は参照先の列の VO 型を共有する」に統一されたことで、自己参照 FK でも
/// EF Core のモデル検証が通るようになったため、<b>edge-skip の実行時観測を EF Core でも行える</b>唯一の置き場になる。
/// </para>
/// </remarks>
public static class QueryFixtureDefinition
{
    /// <summary>生成フィクスチャの名前空間（既存フィクスチャと衝突しない専用 namespace）</summary>
    public const string NamespaceName = "QuickER.Tests.GeneratedQueryFixture";

    /// <summary>コミット済みフィクスチャファイル名</summary>
    public const string OutputFileName = "QueryFixture.g.cs";

    /// <summary>フィクスチャ生成に用いる決定的なオプション（SQLite 方言・QuickER＋EF Core 併存・VO 有効）</summary>
    public static CodeGenerationOptions Options { get; } =
        new()
        {
            RootNamespace = NamespaceName,
            OutputFileName = OutputFileName,
            GenerateEditModels = true,
            GenerateMappers = true,
            GenerateRepositories = true,
            GenerateValueObjects = true,
            GenerateEfCoreRepositories = true,
            // インメモリ実装も併存させ、名前付きクエリ（DSL）のパリティを 3 実装先（QuickER 版・EF Core・インメモリ）で取る。
            // 生 SQL 実装のクエリはインメモリでは manual 扱い＝契約宣言のみ生成され、実装はテスト側 partial が担う
            GenerateInMemoryRepositories = true,
            RepositoryDialects = ["sqlite"],
            SplitFilesByCategory = false,
        };

    // クエリ定義の ID は決定的でなければならないため固定 GUID を用いる（出力には影響しないが定義の同一性を保つ）
    private static readonly Guid QueryGetByCustomer = new("dddddddd-0000-0000-0000-000000000001");
    private static readonly Guid QueryFindTop = new("dddddddd-0000-0000-0000-000000000002");
    private static readonly Guid QueryCountByCustomer = new("dddddddd-0000-0000-0000-000000000003");
    private static readonly Guid QuerySearchMemo = new("dddddddd-0000-0000-0000-000000000004");
    private static readonly Guid QueryGetByIds = new("dddddddd-0000-0000-0000-000000000005");
    private static readonly Guid QueryGetSummaries = new("dddddddd-0000-0000-0000-000000000006");
    private static readonly Guid QuerySumAmounts = new("dddddddd-0000-0000-0000-000000000007");
    private static readonly Guid QueryGetRecent = new("dddddddd-0000-0000-0000-000000000008");
    private static readonly Guid QuerySpecialLookup = new("dddddddd-0000-0000-0000-000000000009");
    private static readonly Guid QueryGetByCustomerTyped = new(
        "dddddddd-0000-0000-0000-000000000010"
    );
    private static readonly Guid QueryFindTopRaw = new("dddddddd-0000-0000-0000-000000000011");
    private static readonly Guid QueryCountByCustomerRaw = new(
        "dddddddd-0000-0000-0000-000000000012"
    );
    private static readonly Guid QueryGetMemoRowsRaw = new("dddddddd-0000-0000-0000-000000000013");
    private static readonly Guid QueryGetByCustomerWithCustomer = new(
        "dddddddd-0000-0000-0000-000000000014"
    );
    private static readonly Guid QueryFindWithCustomerAndLines = new(
        "dddddddd-0000-0000-0000-000000000015"
    );

    // グラフ取得糖衣（IncludeGraph）の実行時検証用に足したテーブル・列・リレーションの固定 GUID。
    // 既存要素とプレフィックスを分け、再生成時に差分が出ないよう決定的にする
    private static readonly Guid OrderLineId = new("f1000000-0000-0000-0000-000000000001");
    private static readonly Guid OrderLinePkColId = new("f1000000-0000-0000-0000-000000000002");
    private static readonly Guid OrderLineOrderFkColId = new(
        "f1000000-0000-0000-0000-000000000003"
    );
    private static readonly Guid OrderLineItemNameColId = new(
        "f1000000-0000-0000-0000-000000000004"
    );
    private static readonly Guid OrderLineQuantityColId = new(
        "f1000000-0000-0000-0000-000000000005"
    );

    private static readonly Guid RelOrderOrderLines = new("f3000000-0000-0000-0000-000000000001");

    // UNIQUE 制約の ID も決定的でなければならないため固定 GUID を用いる
    private static readonly Guid OrderMemoUniqueId = new("eeeeeeee-0000-0000-0000-000000000001");
    private static readonly Guid OrderCustomerAmountUniqueId = new(
        "eeeeeeee-0000-0000-0000-000000000002"
    );

    // 日時の列と、それを返す戻り形 Scalar のクエリの固定 GUID（説明書の通信の照合が素の DateTime の応答を見る）
    private static readonly Guid OrderPlacedAtColId = new("f1000000-0000-0000-0000-000000000006");
    private static readonly Guid QueryLatestPlacedAt = new("dddddddd-0000-0000-0000-000000000016");

    // null を許すパラメータ（AllowNull）の生 SQL のクエリの固定 GUID（整数・文字列・値オブジェクト・バイナリの null の束縛を実 DB で見る）
    private static readonly Guid QueryListNullableRaw = new("dddddddd-0000-0000-0000-000000000017");

    /// <summary>可搬フィクスチャの図（SQL Server 型表記）に名前付きクエリ定義を追加して返す</summary>
    public static ErDiagram Build()
    {
        var diagram = Tests.GeneratedPortableFixture.PortableFixtureDefinition.Build();
        var orders = diagram.Entities.First(entity => entity.TableName == "orders");
        var orderPk = orders.Columns.First(column => column.Name == "order_id");
        var orderCustomerFk = orders.Columns.First(column => column.Name == "customer_id");
        var orderMemo = orders.Columns.First(column => column.Name == "memo");
        var orderAmount = orders.Columns.First(column => column.Name == "amount");

        // 日時の列（NULL 許容）：戻り形 Scalar のクエリ LatestPlacedAt が返す。応答の根が素の DateTime? になる
        orders.Columns.Add(
            new Column
            {
                Id = OrderPlacedAtColId,
                Name = "placed_at",
                DataType = "datetime2",
                IsNullable = true,
            }
        );

        // UNIQUE 制約（重複事前チェックの生成・実 DB 検証用）。単一列は NULL 許容列（memo）を使って
        // 「NULL を含む組はスキップ」の枝を、複合は非 NULL 列 2 本（customer_id・amount）で名前なし＝合成名の枝を通す。
        // 既存の実 DB テストのシードは memo・(customer_id, amount) とも重複しないため、これらのテストへは影響しない
        orders.UniqueConstraints.Add(
            new UniqueConstraint
            {
                Id = OrderMemoUniqueId,
                Name = "UQ_orders_memo",
                ColumnIds = { orderMemo.Id },
            }
        );
        orders.UniqueConstraints.Add(
            new UniqueConstraint
            {
                Id = OrderCustomerAmountUniqueId,
                ColumnIds = { orderCustomerFk.Id, orderAmount.Id },
            }
        );

        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryGetByCustomer,
                EntityId = orders.Id,
                Name = "GetByCustomer",
                Description = "顧客IDで注文を新しい順（注文ID降順）に検索する（ページング付き）",
                Returns = QueryReturnShape.List,
                Parameters =
                {
                    new QueryParameter { Name = "customerId", Type = "int32" },
                },
                Condition = "customer_id = @customerId",
                // EF Core Sqlite は decimal のサーバーサイド並び替えを非対応のため、並び替えは整数キーで行う
                OrderBy =
                {
                    new QueryOrdering { ColumnId = orderPk.Id, Descending = true },
                },
                HasPaging = true,
            }
        );

        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryFindTop,
                EntityId = orders.Id,
                Name = "FindTop",
                Description = "最新（注文IDが最大）の注文を 1 件取得する",
                Returns = QueryReturnShape.Single,
                OrderBy =
                {
                    new QueryOrdering { ColumnId = orderPk.Id, Descending = true },
                },
            }
        );

        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryCountByCustomer,
                EntityId = orders.Id,
                Name = "CountByCustomer",
                Description = "顧客IDに紐づく注文件数を取得する",
                Returns = QueryReturnShape.Count,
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
                Id = QuerySearchMemo,
                EntityId = orders.Id,
                Name = "SearchMemo",
                Description = "メモの部分一致で注文を検索する",
                Returns = QueryReturnShape.List,
                Parameters =
                {
                    new QueryParameter { Name = "keyword", Type = "string(50)" },
                },
                Condition = "memo LIKE @keyword",
            }
        );

        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryGetByIds,
                EntityId = orders.Id,
                Name = "GetByIds",
                Description = "注文IDの一覧で注文を取得する",
                Returns = QueryReturnShape.List,
                Parameters =
                {
                    new QueryParameter
                    {
                        Name = "ids",
                        Type = "int32",
                        IsList = true,
                    },
                },
                Condition = "order_id IN @ids",
            }
        );

        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryGetSummaries,
                EntityId = orders.Id,
                Name = "GetSummaries",
                Description = "顧客IDに紐づく注文を射影（顧客ID・金額）で新しい順に取得する",
                Returns = QueryReturnShape.Projection,
                ResultTypeName = "OrderSummaryRow",
                Parameters =
                {
                    new QueryParameter { Name = "customerId", Type = "int32" },
                },
                // EF Core Sqlite の decimal 制約（サーバーサイド比較・並び替え非対応）に合わせ、条件・並び替えは整数キーで行う。
                // decimal（amount）は射影フィールドとしての実体化のみに使う（それは EF Core でも可能）
                Condition = "customer_id = @customerId",
                OrderBy =
                {
                    new QueryOrdering { ColumnId = orderPk.Id, Descending = true },
                },
                HasPaging = true,
                Fields =
                {
                    new ProjectionField
                    {
                        Name = "CustomerId",
                        Type = "int32",
                        SourceColumnId = orderCustomerFk.Id,
                    },
                    new ProjectionField
                    {
                        Name = "Amount",
                        Type = "decimal(10,2)",
                        SourceColumnId = orderAmount.Id,
                    },
                },
            }
        );

        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QuerySumAmounts,
                EntityId = orders.Id,
                Name = "SumAmounts",
                Description = "顧客IDに紐づく注文金額の合計を取得する（自由 SQL・SQLite）",
                Returns = QueryReturnShape.Scalar,
                ScalarType = "decimal(10,2)",
                Implementation = QueryImplementationKind.Sql,
                Sql =
                {
                    ["sqlite"] =
                        "SELECT SUM(\"amount\") FROM \"orders\" WHERE \"customer_id\" = @customerId",
                },
                Parameters =
                {
                    new QueryParameter { Name = "customerId", Type = "int32" },
                },
            }
        );

        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryLatestPlacedAt,
                EntityId = orders.Id,
                Name = "LatestPlacedAt",
                Description = "注文日時の最大を取得する（自由 SQL・SQLite・該当なしは null）",
                Returns = QueryReturnShape.Scalar,
                ScalarType = "datetime",
                Implementation = QueryImplementationKind.Sql,
                Sql = { ["sqlite"] = "SELECT MAX(\"placed_at\") FROM \"orders\"" },
            }
        );

        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryGetRecent,
                EntityId = orders.Id,
                Name = "GetByIdsRaw",
                Description = "注文IDの一覧で注文を取得する（自由 SQL・IN のリスト展開）",
                Returns = QueryReturnShape.List,
                Implementation = QueryImplementationKind.Sql,
                Sql =
                {
                    ["sqlite"] =
                        "SELECT * FROM \"orders\" WHERE \"order_id\" IN (@ids) ORDER BY \"order_id\"",
                },
                Parameters =
                {
                    new QueryParameter
                    {
                        Name = "ids",
                        Type = "int32",
                        IsList = true,
                    },
                },
            }
        );

        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryFindTopRaw,
                EntityId = orders.Id,
                Name = "FindTopRaw",
                Description = "最新（注文IDが最大）の注文を 1 件取得する（自由 SQL・単一戻り形）",
                Returns = QueryReturnShape.Single,
                Implementation = QueryImplementationKind.Sql,
                Sql =
                {
                    ["sqlite"] = "SELECT * FROM \"orders\" ORDER BY \"order_id\" DESC LIMIT 1",
                },
            }
        );

        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryCountByCustomerRaw,
                EntityId = orders.Id,
                Name = "CountByCustomerRaw",
                Description = "顧客IDに紐づく注文件数を取得する（自由 SQL・件数戻り形）",
                Returns = QueryReturnShape.Count,
                Implementation = QueryImplementationKind.Sql,
                Sql =
                {
                    ["sqlite"] =
                        "SELECT COUNT(*) FROM \"orders\" WHERE \"customer_id\" = @customerId",
                },
                Parameters =
                {
                    new QueryParameter { Name = "customerId", Type = "int32" },
                },
            }
        );

        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryGetMemoRowsRaw,
                EntityId = orders.Id,
                Name = "GetMemoRowsRaw",
                Description =
                    "顧客IDに紐づく注文のメモ一覧を取得する（自由 SQL・射影戻り形＝自由フィールドの型トークン解決）",
                Returns = QueryReturnShape.Projection,
                ResultTypeName = "OrderMemoRow",
                Implementation = QueryImplementationKind.Sql,
                Sql =
                {
                    ["sqlite"] =
                        "SELECT \"order_id\" AS OrderId, \"memo\" AS Memo FROM \"orders\" WHERE \"customer_id\" = @customerId ORDER BY \"order_id\"",
                },
                Parameters =
                {
                    new QueryParameter { Name = "customerId", Type = "int32" },
                },
                Fields =
                {
                    new ProjectionField { Name = "OrderId", Type = "int32" },
                    new ProjectionField { Name = "Memo", Type = "string(50)" },
                },
            }
        );

        // null を許すパラメータ：引数が null のとき生 SQL の (@p IS NULL OR ...) が条件を外す。整数（int?）・型トークンの文字列（string?）・
        // 列で型の決まる値オブジェクト（MemoValue?）・バイナリ（byte[]?）の null を、生 SQL のバインダが実 DB へ束縛する
        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryListNullableRaw,
                EntityId = orders.Id,
                Name = "ListNullableRaw",
                Description =
                    "null の引数の条件を外して注文を取得する（自由 SQL・null を許すパラメータ）",
                Returns = QueryReturnShape.List,
                Implementation = QueryImplementationKind.Sql,
                Sql =
                {
                    ["sqlite"] =
                        "SELECT * FROM \"orders\" WHERE (@customerId IS NULL OR \"customer_id\" = @customerId)"
                        + " AND (@keyword IS NULL OR \"memo\" = @keyword) AND (@memo IS NULL OR \"memo\" = @memo)"
                        + " AND (@tag IS NULL OR CAST(\"memo\" AS BLOB) = @tag) ORDER BY \"order_id\"",
                },
                Parameters =
                {
                    new QueryParameter
                    {
                        Name = "customerId",
                        Type = "int32",
                        AllowNull = true,
                    },
                    new QueryParameter
                    {
                        Name = "keyword",
                        Type = "string(50)",
                        AllowNull = true,
                    },
                    new QueryParameter
                    {
                        Name = "memo",
                        SourceColumnId = orderMemo.Id,
                        AllowNull = true,
                    },
                    new QueryParameter
                    {
                        Name = "tag",
                        Type = "binary",
                        AllowNull = true,
                    },
                },
            }
        );

        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryGetByCustomerTyped,
                EntityId = orders.Id,
                Name = "GetByCustomerTyped",
                Description = "顧客IDで注文を古い順に検索する（列参照型付け＝VO 有効時は VO 引数）",
                Returns = QueryReturnShape.List,
                Parameters =
                {
                    new QueryParameter { Name = "customerId", SourceColumnId = orderCustomerFk.Id },
                },
                Condition = "customer_id = @customerId",
                OrderBy = { new QueryOrdering { ColumnId = orderPk.Id } },
            }
        );

        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QuerySpecialLookup,
                EntityId = orders.Id,
                Name = "SpecialLookup",
                Description = "利用者が partial クラスで実装する特別な検索（manual）",
                Returns = QueryReturnShape.Single,
                Implementation = QueryImplementationKind.Manual,
                Parameters =
                {
                    new QueryParameter { Name = "customerId", Type = "int32" },
                },
            }
        );

        AddOrderLineTable(diagram, orders, orderPk);

        // 一緒に取るナビゲーション（Include）のある名前付きクエリ。親参照（orders → customers）を持つ一覧＋並び順＋ページングと、
        // 親参照と子の一覧（orders → order_lines）の両方を持つ単一。リモートでは応答が親参照を運び、説明書の変換が行の
        // コンポーネントを足す（承認ファイル RemoteServiceFixture.openapi.json）
        var customersOrders = diagram.Relationships.First(r =>
            r.ConstraintName == "FK_orders_customers"
        );
        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryGetByCustomerWithCustomer,
                EntityId = orders.Id,
                Name = "GetByCustomerWithCustomer",
                Description =
                    "Orders of a customer with the customer loaded together, newest first",
                Returns = QueryReturnShape.List,
                Parameters =
                {
                    new QueryParameter { Name = "customerId", Type = "int32" },
                },
                Condition = "customer_id = @customerId",
                OrderBy =
                {
                    new QueryOrdering { ColumnId = orderPk.Id, Descending = true },
                },
                HasPaging = true,
                Includes =
                {
                    new QueryInclude
                    {
                        RelationshipId = customersOrders.Id,
                        End = QueryIncludeEnd.Parent,
                    },
                },
            }
        );
        diagram.Queries.Add(
            new QueryDefinition
            {
                Id = QueryFindWithCustomerAndLines,
                EntityId = orders.Id,
                Name = "FindWithCustomerAndLines",
                Description = "One order with its customer and its lines loaded together",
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
                        RelationshipId = customersOrders.Id,
                        End = QueryIncludeEnd.Parent,
                    },
                    new QueryInclude
                    {
                        RelationshipId = RelOrderOrderLines,
                        End = QueryIncludeEnd.Child,
                    },
                },
            }
        );

        // 自己参照テーブル（nodes）。値オブジェクト有効かつ EF Core を含むこのフィクスチャに置けるのは、
        // FK 列が参照先の VO 型（NodeIdValue）を共有するようになり EF Core のモデル検証が通るため
        Tests.GeneratedFixture.SelfReferenceTableDefinition.AddTo(diagram);

        return diagram;
    }

    /// <summary>
    /// グラフ取得糖衣（<c>IncludeGraph()</c>）の実行時検証用に、注文の子テーブル <c>order_lines</c> を追加する
    /// </summary>
    /// <remarks>
    /// <para>
    /// 既存の <c>customers</c> → <c>orders</c> と繋がって<b>3 階層チェーン</b>になる。Include ツリーが 2 段しかない
    /// 図では「孫が落ちても緑」になってしまうため、深いツリーを実行器が解決できることはここでしか表明できない。
    /// 既存のテーブル・列・名前付きクエリ・UNIQUE 制約には触れない純粋な追加で、列型も既存の可搬型セット
    /// （<c>int</c> / <c>nvarchar(50)</c>）だけを使う。
    /// </para>
    /// <para>
    /// 自己参照テーブル（<c>nodes</c>）は共有ビルダー
    /// <see cref="Tests.GeneratedFixture.SelfReferenceTableDefinition"/> が <see cref="Build"/> の末尾で足す
    /// （このメソッドは <c>customers → orders → order_lines</c> のチェーンだけを担当する）。
    /// </para>
    /// </remarks>
    private static void AddOrderLineTable(ErDiagram diagram, Entity orders, Column orderPk)
    {
        var orderLines = new Entity
        {
            Id = OrderLineId,
            TableName = "order_lines",
            Columns =
            {
                new Column
                {
                    Id = OrderLinePkColId,
                    Name = "line_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = OrderLineOrderFkColId,
                    Name = "order_id",
                    DataType = "int",
                    IsForeignKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = OrderLineItemNameColId,
                    Name = "item_name",
                    DataType = "nvarchar(50)",
                    IsNullable = false,
                },
                new Column
                {
                    Id = OrderLineQuantityColId,
                    Name = "quantity",
                    DataType = "int",
                    IsNullable = false,
                },
            },
        };

        diagram.Entities.Add(orderLines);

        diagram.Relationships.Add(
            new Relationship
            {
                Id = RelOrderOrderLines,
                Type = RelationshipType.OneToMany,
                SourceEntityId = orders.Id,
                TargetEntityId = OrderLineId,
                ColumnPairs = [new(orderPk.Id, OrderLineOrderFkColId)],
                ConstraintName = "FK_order_lines_orders",
                OnDelete = ForeignKeyReferentialAction.Cascade,
                OnUpdate = ForeignKeyReferentialAction.NoAction,
            }
        );
    }
}
