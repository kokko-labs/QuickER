using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport;
using E = QuickER.Tests.Provider.DialectDdlElements;
using F = QuickER.Tests.Provider.DialectDdlFacets;
using P = QuickER.Tests.Provider.DialectDdlPaths;

namespace QuickER.Tests.Provider;

/// <summary>
/// 制約名の一致（DDL と同期）・合成した制約名のエスケープ・コメントの畳み込み・外部キーを作る関係の判定
/// </summary>
internal static partial class DialectDdlRows
{
    /// <summary>前後に空白のある子テーブルの名前（<see cref="Entity.TableName"/> は代入時に空白を除く）</summary>
    private const string CcChildTable = " Orders";

    /// <summary>親テーブルの名前</summary>
    private const string CcParentTable = "Customers";

    /// <summary>コメント行を突き破ろうとする説明</summary>
    private const string CcInjected = "a\nDROP TABLE users; --";

    /// <summary>名前を持たない外部キー 1 本でつながる親子の図</summary>
    private static (
        ErDiagram Diagram,
        Entity Parent,
        Entity Child,
        Relationship Relationship
    ) CcFamily()
    {
        var parent = DdlModel.Table(CcParentTable, DdlModel.Pk("id", "int"));
        var child = DdlModel.Table(
            CcChildTable,
            DdlModel.Pk("id", "int"),
            DdlModel.Col("customer_id", "int", nullable: false)
        );
        var relationship = new Relationship
        {
            SourceEntityId = parent.Id,
            TargetEntityId = child.Id,
            Type = RelationshipType.OneToMany,
            ColumnPairs = [new(parent.Columns[0].Id, child.Columns[1].Id)],
        };

        return (
            new ErDiagram { Entities = { parent, child }, Relationships = { relationship } },
            parent,
            child,
            relationship
        );
    }

    /// <summary>単一主キーを持つ最小のテーブル</summary>
    private static Entity CcPkTable(string tableName) =>
        DdlModel.Table(tableName, DdlModel.Pk("id", "integer"));

    /// <summary>エスケープの行の表名（<c>t</c> + 方言の終端クォート文字）</summary>
    private static IReadOnlyDictionary<string, string> CcEscapedTableName =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Ss] = "t]",
            [Pg] = "t\"",
            [My] = "t`",
            [Or] = "t\"",
            [Sl] = "t\"",
        };

    /// <summary>外部キーを作る関係かの判定の形</summary>
    private static ErDiagram CcShape(string shape)
    {
        var parent = new Entity
        {
            TableName = "customers",
            Columns =
            {
                new Column { Name = "tenant_id", IsPrimaryKey = true },
                new Column { Name = "id", IsPrimaryKey = true },
            },
        };
        var child = new Entity
        {
            TableName = "orders",
            Columns =
            {
                new Column { Name = "id", IsPrimaryKey = true },
                new Column { Name = "tenant_id" },
                new Column { Name = "customer_id" },
            },
        };
        var single = new RelationshipColumnPair(parent.Columns[1].Id, child.Columns[2].Id);
        var tenant = new RelationshipColumnPair(parent.Columns[0].Id, child.Columns[1].Id);
        var relationship = new Relationship
        {
            SourceEntityId = parent.Id,
            TargetEntityId = child.Id,
        };

        switch (shape)
        {
            case "OneToMany":
                relationship.ColumnPairs = [single];
                break;
            case "OneToOne":
                relationship.Type = RelationshipType.OneToOne;
                relationship.ColumnPairs = [single];
                break;
            case "Composite":
                relationship.ColumnPairs = [tenant, single];
                break;
            case "ManyToMany":
                relationship.Type = RelationshipType.ManyToMany;
                break;
            case "ManyToManyWithPairs":
                relationship.Type = RelationshipType.ManyToMany;
                relationship.ColumnPairs = [single];
                break;
            case "NoPairs":
                break;
            case "UnresolvedParentColumn":
                relationship.ColumnPairs = [new(Guid.NewGuid(), child.Columns[2].Id)];
                break;
            case "UnresolvedChildColumn":
                relationship.ColumnPairs = [new(parent.Columns[1].Id, Guid.NewGuid())];
                break;
            case "PartiallyUnresolved":
                relationship.ColumnPairs = [tenant, new(parent.Columns[1].Id, Guid.NewGuid())];
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(shape));
        }

        relationship.ConstraintName = "FK_probe";

        return new ErDiagram { Entities = { parent, child }, Relationships = { relationship } };
    }

    private static IEnumerable<DialectDdlRow> ConstraintNameRows() =>
        [
            // ---- 制約名の一致（DDL 側。同期側の行と同じ入力の図で、同じ名前が出る） ----
            DialectDdlRow
                .Ddl(
                    "ddl-foreign-key-name-trimmed-table",
                    "前後に空白のあるテーブル名で、DDL の外部キー名は空白を除いた名前から作る",
                    E.ForeignKey,
                    F.ConstraintName,
                    _ => CcFamily().Diagram
                )
                .ExpectAll(e =>
                    e.Lines("fk Orders FK_Orders_Customers (customer_id) -> Customers (id)*")
                ),
            DialectDdlRow
                .Ddl(
                    "ddl-primary-key-name-trimmed-table",
                    "前後に空白のあるテーブル名で、DDL の主キー名は空白を除いた名前から作る",
                    E.PrimaryKey,
                    F.ConstraintName,
                    _ => CcFamily().Diagram
                )
                .Expect([Ss, Pg, Or, Sl], e => e.Lines("pk Orders PK_Orders (id)*")),
            DialectDdlRow
                .Ddl(
                    "ddl-table-name-trimmed-table",
                    "前後に空白のあるテーブル名で、DDL が作るテーブルの名前は空白を除いた名前",
                    E.Table,
                    F.Quote,
                    _ => CcFamily().Diagram
                )
                .Expect(Ss, e => e.Text("CREATE TABLE [Orders] ("))
                .Expect(Pg, e => e.Text("CREATE TABLE \"Orders\" ("))
                .Expect(My, e => e.Text("CREATE TABLE `Orders` ("))
                .Expect(Or, e => e.Text("CREATE TABLE \"Orders\" ("))
                .Expect(Sl, e => e.Text("CREATE TABLE \"Orders\" (")),
            // ---- 制約名の一致（同期側） ----
            DialectDdlRow
                .SyncItems(
                    "sync-other-foreign-key-name-trimmed-table",
                    "前後に空白のあるテーブル名で、同期が付ける外部キー名は DDL と同じ名前",
                    P.SyncOther,
                    E.ForeignKey,
                    F.ConstraintName,
                    _ =>
                    {
                        var (_, parent, child, relationship) = CcFamily();

                        return new DdlSyncItems(
                            [
                                new SchemaDiffItem
                                {
                                    Kind = SchemaDiffKind.AddForeignKey,
                                    TableName = CcChildTable,
                                    ParentEntity = parent,
                                    ChildEntity = child,
                                    Relationship = relationship,
                                    ForeignKeyColumnPairs = [new("id", "customer_id")],
                                    IsSelected = true,
                                },
                            ],
                            TestDialectCapabilities.Neutral
                        );
                    }
                )
                .Expect([Ss, Pg, My, Or], e => e.Text("*FK_Orders_Customers*")),
            DialectDdlRow
                .SyncItems(
                    "sync-other-primary-key-name-trimmed-table",
                    "前後に空白のあるテーブル名で、同期が付ける主キー名は DDL と同じ名前",
                    P.SyncOther,
                    E.PrimaryKey,
                    F.ConstraintName,
                    _ =>
                    {
                        var (_, _, child, _) = CcFamily();

                        return new DdlSyncItems(
                            [
                                new SchemaDiffItem
                                {
                                    Kind = SchemaDiffKind.AlterPrimaryKey,
                                    TableName = CcChildTable,
                                    Entity = child,
                                    IsSelected = true,
                                },
                            ],
                            TestDialectCapabilities.Neutral
                        );
                    }
                )
                .Expect([Ss, Pg, Or], e => e.Text("*PK_Orders*")),
            DialectDdlRow
                .SyncItems(
                    "sync-rebuild-constraint-names-trimmed-table",
                    "前後に空白のあるテーブル名で、SQLite の再構築は DDL と同じ制約名を使う",
                    P.SyncRebuild,
                    E.ForeignKey,
                    F.ConstraintName,
                    _ =>
                    {
                        var (_, parent, child, relationship) = CcFamily();

                        // 子テーブルの列定義の変更で再構築を起こし、live の外部キー（名前なし）を再構築の CREATE TABLE へ載せる
                        return new DdlSyncItems(
                            [
                                new SchemaDiffItem
                                {
                                    Kind = SchemaDiffKind.AlterColumn,
                                    TableName = CcChildTable,
                                    ColumnName = "customer_id",
                                    Column = new Column
                                    {
                                        Name = "customer_id",
                                        DataType = "int",
                                        IsNullable = true,
                                    },
                                    IsSelected = true,
                                },
                            ],
                            null,
                            new SyncPlanContext
                            {
                                LiveEntities = [parent, child],
                                LiveRelationships = [relationship],
                            }
                        );
                    }
                )
                .Expect(
                    Sl,
                    e =>
                        e.Lines(
                            "fk quicker_sync_rebuild_Orders FK_Orders_Customers (customer_id) -> Customers (id)*",
                            "pk quicker_sync_rebuild_Orders PK_Orders (id)*"
                        )
                ),
            DialectDdlRow
                .SyncItems(
                    "sync-add-column-table-name-trimmed-table",
                    "前後に空白のあるテーブル名で、同期が指すテーブルは DDL が作るテーブルと同じ名前",
                    P.SyncAddColumn,
                    E.Table,
                    F.Quote,
                    _ =>
                    {
                        var (_, _, child, _) = CcFamily();

                        return new DdlSyncItems(
                            [
                                new SchemaDiffItem
                                {
                                    Kind = SchemaDiffKind.AddColumn,
                                    TableName = SchemaDiffService.NormalizeTable(child),
                                    ColumnName = "note",
                                    Entity = child,
                                    Column = new Column
                                    {
                                        Name = "note",
                                        DataType = "int",
                                        IsNullable = true,
                                    },
                                    IsSelected = true,
                                },
                            ],
                            TestDialectCapabilities.Neutral
                        );
                    }
                )
                .Expect(Ss, e => e.Text("*ALTER TABLE [Orders] *"))
                .Expect(Pg, e => e.Text("*ALTER TABLE \"Orders\" *"))
                .Expect(My, e => e.Text("*ALTER TABLE `Orders` *"))
                .Expect(Or, e => e.Text("*ALTER TABLE \"Orders\" *"))
                .Expect(Sl, e => e.Text("*ALTER TABLE \"Orders\" *")),
            // ---- 合成した主キー制約名のエスケープ ----
            DialectDdlRow
                .SyncItems(
                    "sync-add-table-primary-key-name-escaped",
                    "AddTable の主キー制約名は終端クォート文字を二重化する",
                    P.SyncAddTable,
                    E.PrimaryKey,
                    F.ConstraintName,
                    d => new DdlSyncItems(
                        [
                            new SchemaDiffItem
                            {
                                Kind = SchemaDiffKind.AddTable,
                                TableName = CcEscapedTableName[d],
                                Entity = CcPkTable(CcEscapedTableName[d]),
                                IsSelected = true,
                            },
                        ],
                        TestDialectCapabilities.Neutral
                    )
                )
                .Expect(Ss, e => e.Text("*CONSTRAINT [PK_t]]]*"))
                .Expect(Pg, e => e.Text("*CONSTRAINT \"PK_t\"\"\"*"))
                .Expect(My, e => e.Text("*CONSTRAINT `PK_t```*"))
                .Expect(Or, e => e.Text("*CONSTRAINT \"PK_t\"\"\"*")),
            DialectDdlRow
                .SyncItems(
                    "sync-other-primary-key-name-escaped",
                    "AlterPrimaryKey の付与文は主キー制約名の終端クォート文字を二重化する",
                    P.SyncOther,
                    E.PrimaryKey,
                    F.ConstraintName,
                    d => new DdlSyncItems(
                        [
                            new SchemaDiffItem
                            {
                                Kind = SchemaDiffKind.AlterPrimaryKey,
                                TableName = CcEscapedTableName[d],
                                Entity = CcPkTable(CcEscapedTableName[d]),
                                IsSelected = true,
                            },
                        ],
                        TestDialectCapabilities.Neutral
                    )
                )
                .Expect(Ss, e => e.Text("*CONSTRAINT [PK_t]]]*"))
                .Expect(Pg, e => e.Text("*CONSTRAINT \"PK_t\"\"\"*"))
                .Expect(Or, e => e.Text("*CONSTRAINT \"PK_t\"\"\"*")),
            DialectDdlRow
                .Ddl(
                    "ddl-primary-key-name-escaped",
                    "SQLite の DDL は主キー制約名の二重引用符を二重化する",
                    E.PrimaryKey,
                    F.ConstraintName,
                    d => DdlModel.Diagram(CcPkTable(CcEscapedTableName[d]))
                )
                .Expect(Sl, e => e.Text("*CONSTRAINT \"PK_t\"\"\"*")),
            // ---- コメントへ埋める説明の改行を畳む ----
            DialectDdlRow
                .Ddl(
                    "ddl-description-comment-folded-one-line",
                    "SQLite DDL の説明コメントは改行入りの説明を 1 行へ畳む",
                    E.Description,
                    F.CommentSanitize,
                    _ =>
                    {
                        var diagram = DdlModel.Diagram(
                            DdlModel.Table(
                                "orders",
                                new Column
                                {
                                    Name = "id",
                                    DataType = "int",
                                    IsPrimaryKey = true,
                                },
                                new Column
                                {
                                    Name = "memo",
                                    DataType = "text",
                                    Description = CcInjected,
                                    IsNullable = true,
                                }
                            )
                        );
                        diagram.Entities[0].Description = CcInjected;

                        return diagram;
                    }
                )
                .Expect(
                    Sl,
                    e =>
                        e.Text(
                                "-- orders: a DROP TABLE users; --",
                                "    -- memo: a DROP TABLE users; --"
                            )
                            // 畳んだ文字列が現れる行は上の 2 行だけ（どちらも行頭が --）
                            .Count(DialectDdlOutputs.Text, 2, "*a DROP TABLE users; --*")
                ),
            // ---- 外部キーを作る関係かの判定（DDL に外部キーとして現れるか） ----
            .. CcShapeRows(),
            // ---- 名前の入口（改行・制御文字を含む名前を断る・クォートで扱える名前は通す） ----
            .. NameEntranceRows(),
            // ---- 同期の名前の入口は、スクリプトに書く名前だけを見る（項目の表の定義の書かない名前では断らない） ----
            .. UnwrittenNameRows(),
            // ---- 名前の出どころ（SqlNameText が名前を集める 1 か所ごとに、その出どころだけの表せない名前を入口が断る） ----
            .. NameSourceRows(),
            // ---- 表の形の入口（列の無い表は DDL が断り、同期は表の追加を外して名指しする） ----
            .. TableWithoutColumnsRows(),
            .. ColumnWithoutTypeRows(),
            // ---- 既定の主キー名のぶつかり（主キーの名前がスキーマで重なってはいけない方言の DDL は断る） ----
            .. DefaultPrimaryKeyNameCollisionRows(),
            // ---- 制約どうしの名前の重なり（種類の組 × 同じ表か × 方言） ----
            .. ConstraintNameCollisionRows(),
            // ---- 外部キー・主キーの既定名（安全化・一意化・予約） ----
            .. ForeignKeyNameRows(),
            // ---- 方言の上限を超える既定名を縮める ----
            .. LongDefaultNameRows(),
        ];

    /// <summary>
    /// 既定の主キー名のぶつかりの行（<c>Order Items</c> と <c>Order_Items</c> は安全化で同じ <c>PK_Order_Items</c> になる。主キーの名前がスキーマで
    /// 重なってはいけない SQL Server・PostgreSQL・Oracle の DDL は両方の表を名指しして図全体を止め、MySQL・SQLite は両方の表を作る）
    /// </summary>
    /// <remarks>
    /// 判定は <see cref="ConstraintNameCollisions.Collide"/>、名前の範囲は生成器の宣言（<see cref="DdlGeneratorBase.ConstraintNameScope"/>）。
    /// 違うスキーマの表（<c>a_b.c</c> と <c>a.b_c</c> はどちらも <c>PK_a_b_c</c>）は断らない。修飾した名前と修飾の無い名前（<c>dbo.Orders</c> と
    /// <c>dbo_Orders</c>）も、修飾の無い名前のスキーマを DDL が知らないので断らない（残余。SQL Server の DB は断る）。
    /// </remarks>
    private static IEnumerable<DialectDdlRow> DefaultPrimaryKeyNameCollisionRows() =>
        [
            DialectDdlRow
                .Ddl(
                    "ddl-default-primary-key-name-collision-is-rejected-where-names-share-schema",
                    "既定の主キー名が同じになる表は、主キーの名前がスキーマで重なってはいけない方言の DDL が両方の表を名指しして断る",
                    E.PrimaryKey,
                    F.ConstraintName,
                    _ =>
                        DdlModel.Diagram(
                            NnMinimal("Order Items", "memo").Entities[0],
                            NnMinimal("Order_Items", "memo").Entities[0]
                        )
                )
                .Expect(
                    [Ss, Pg, Or],
                    e =>
                        e.Throws(
                            "InvalidOperationException: *have the same name: PRIMARY KEY 'PK_Order_Items' of TABLE 'Order Items' and PRIMARY KEY 'PK_Order_Items' of TABLE 'Order_Items'.*rename the table instead."
                        )
                )
                .Expect(
                    My,
                    e =>
                        e.NoException()
                            .Text("CREATE TABLE `Order Items` (", "CREATE TABLE `Order_Items` (")
                )
                .Expect(
                    Sl,
                    e =>
                        e.NoException()
                            .Text(
                                "CREATE TABLE \"Order Items\" (",
                                "CREATE TABLE \"Order_Items\" ("
                            )
                ),
            DialectDdlRow
                .Ddl(
                    "ddl-default-primary-key-name-differing-only-in-case-is-rejected-where-case-is-ignored",
                    "既定の主キー名が大文字小文字だけ違う表は、制約名の大文字小文字を区別しない方言（SQL Server）だけが断る（PostgreSQL・Oracle は別の名前として持つ）",
                    E.PrimaryKey,
                    F.ConstraintName,
                    _ =>
                        DdlModel.Diagram(
                            NnMinimal("Order Items", "memo").Entities[0],
                            NnMinimal("order_items", "memo").Entities[0]
                        )
                )
                .Expect(
                    Ss,
                    e =>
                        e.Throws(
                            "InvalidOperationException: *have the same name: PRIMARY KEY 'PK_Order_Items' of TABLE 'Order Items' and PRIMARY KEY 'PK_order_items' of TABLE 'order_items'.*"
                        )
                )
                .Expect(
                    [Pg, Or],
                    e =>
                        e.NoException()
                            .Lines(
                                "pk Order Items PK_Order_Items (id)*",
                                "pk order_items PK_order_items (id)*"
                            )
                )
                .Expect([My, Sl], e => e.NoException()),
            DialectDdlRow
                .Ddl(
                    "ddl-default-primary-key-name-in-other-schemas-is-accepted",
                    "違うスキーマの表は、既定の主キー名が同じ形になっても断らない（制約名が重なってはいけないのはスキーマの中だけ）",
                    E.PrimaryKey,
                    F.ConstraintName,
                    _ =>
                        DdlModel.Diagram(
                            NnMinimal("a_b.c", "memo").Entities[0],
                            NnMinimal("a.b_c", "memo").Entities[0]
                        )
                )
                .ExpectAll(e => e.NoException()),
            DialectDdlRow
                .Ddl(
                    "ddl-default-primary-key-name-in-one-qualified-schema-is-rejected",
                    "同じスキーマで修飾した表の既定の主キー名が同じになれば、修飾の無い表どうしと同じく断る",
                    E.PrimaryKey,
                    F.ConstraintName,
                    _ =>
                        DdlModel.Diagram(
                            NnMinimal("sales.Order Items", "memo").Entities[0],
                            NnMinimal("sales.Order_Items", "memo").Entities[0]
                        )
                )
                .Expect(
                    [Ss, Pg, Or],
                    e =>
                        e.Throws(
                            "InvalidOperationException: *PRIMARY KEY 'PK_sales_Order_Items' of TABLE 'sales.Order Items' and PRIMARY KEY 'PK_sales_Order_Items' of TABLE 'sales.Order_Items'.*"
                        )
                )
                .Expect([My, Sl], e => e.NoException()),
            // 修飾した名前と修飾の無い名前（残余）・主キーの無い表・上限で縮めた名前（ハッシュで分かれる）は組にしない
            .. new (string Id, string Name, Func<ErDiagram> Build)[]
            {
                (
                    "ddl-default-primary-key-name-of-qualified-and-unqualified-table-is-accepted",
                    "修飾した表と修飾の無い表",
                    () =>
                        DdlModel.Diagram(
                            NnMinimal("dbo.Orders", "memo").Entities[0],
                            NnMinimal("dbo_Orders", "memo").Entities[0]
                        )
                ),
                (
                    "ddl-default-primary-key-name-of-table-without-key-is-accepted",
                    "主キーの無い表と主キーのある表",
                    () =>
                        DdlModel.Diagram(
                            DdlModel.Table("Order Items", DdlModel.Col("id", "int")),
                            NnMinimal("Order_Items", "memo").Entities[0]
                        )
                ),
                (
                    "ddl-default-primary-key-name-shortened-to-limit-is-accepted",
                    "末尾だけが違い、既定の主キー名を上限へ縮める 2 つの表",
                    () =>
                        DdlModel.Diagram(
                            NnMinimal(new string('t', 62) + "a", "memo").Entities[0],
                            NnMinimal(new string('t', 62) + "b", "memo").Entities[0]
                        )
                ),
            }.Select(row =>
                DialectDdlRow
                    .Ddl(
                        row.Id,
                        $"既定の主キー名のぶつかり: {row.Name}は断らない",
                        E.PrimaryKey,
                        F.ConstraintName,
                        _ => row.Build()
                    )
                    .ExpectAll(e => e.NoException())
            ),
        ];

    /// <summary>
    /// DDL が作る制約どうしの名前の重なりの行（種類の組 × 同じ表か × 方言）。DB が 2 つ目の制約を断る方言の DDL は、重なる制約と表を全部名指しして
    /// 図全体を止め、受ける方言の DDL は止めない
    /// </summary>
    /// <remarks>
    /// 断る方言は DB の事実（SQL Server 2714・PostgreSQL 42P07 と 42710・MySQL 1061 と 1826・Oracle ORA-02264）。受ける方言の証人は
    /// 同期の期待の行 <c>plan-diagram-constraint-name-*</c> の実 DB の段。どちらも判定は同じ <see cref="ConstraintNameCollisions.Collide"/>。
    /// </remarks>
    private static IEnumerable<DialectDdlRow> ConstraintNameCollisionRows() =>
        [
            NameRow(
                "unique-unique-same-table",
                "同じ表の 2 つの一意制約",
                [Ss, Pg, My, Or],
                "UNIQUE 'n' of TABLE 'a' and UNIQUE 'n' of TABLE 'a'",
                d => d.Unique("a", "n", "x").Unique("a", "n", "y")
            ),
            NameRow(
                "unique-unique-other-table",
                "別の表の一意制約（MySQL は索引の名前が表ごと）",
                [Ss, Pg, Or],
                "UNIQUE 'n' of TABLE 'a' and UNIQUE 'n' of TABLE 'b'",
                d => d.Unique("a", "n", "x").Unique("b", "n", "x")
            ),
            NameRow(
                "foreign-key-foreign-key-same-table",
                "同じ表の 2 つの外部キー",
                [Ss, Pg, My, Or],
                "FOREIGN KEY 'n' of TABLE 'a' and FOREIGN KEY 'n' of TABLE 'a'",
                d => d.ForeignKey("a", "n", "x").ForeignKey("a", "n", "y")
            ),
            NameRow(
                "foreign-key-foreign-key-other-table",
                "別の表の外部キー（PostgreSQL は外部キーの名前が表ごと）",
                [Ss, My, Or],
                "FOREIGN KEY 'n' of TABLE 'a' and FOREIGN KEY 'n' of TABLE 'b'",
                d => d.ForeignKey("a", "n", "x").ForeignKey("b", "n", "x")
            ),
            NameRow(
                "foreign-key-unique-same-table",
                "同じ表の外部キーと一意制約（MySQL は外部キーの列に索引が無いので、同じ名前の索引を作って重なる）",
                [Ss, Pg, My, Or],
                "UNIQUE 'n' of TABLE 'a' and FOREIGN KEY 'n' of TABLE 'a'",
                d => d.Unique("a", "n", "y").ForeignKey("a", "n", "x")
            ),
            NameRow(
                "foreign-key-unique-same-table-on-unique-index",
                "同じ表の外部キーと一意制約で、一意制約が外部キーの列を先頭に持つ（MySQL は外部キーの索引を作らない）",
                [Ss, Pg, Or],
                "UNIQUE 'n' of TABLE 'a' and FOREIGN KEY 'n' of TABLE 'a'",
                d => d.Unique("a", "n", "x", "y").ForeignKey("a", "n", "x")
            ),
            NameRow(
                "foreign-key-unique-same-table-on-second-column",
                "同じ表の外部キーと一意制約で、一意制約が外部キーの列を 2 番目に持つ（先頭でないので MySQL も重なる）",
                [Ss, Pg, My, Or],
                "UNIQUE 'n' of TABLE 'a' and FOREIGN KEY 'n' of TABLE 'a'",
                d => d.Unique("a", "n", "y", "x").ForeignKey("a", "n", "x")
            ),
            NameRow(
                "foreign-key-unique-same-table-on-primary-key",
                "同じ表の外部キーと一意制約で、主キーが外部キーの列を先頭に持つ（MySQL は外部キーの索引を作らない）",
                [Ss, Pg, Or],
                "UNIQUE 'n' of TABLE 'a' and FOREIGN KEY 'n' of TABLE 'a'",
                d => d.Unique("a", "n", "y").ForeignKey("a", "n", "id")
            ),
            NameRow(
                "foreign-key-unique-same-table-on-earlier-foreign-key",
                "同じ表の外部キーと一意制約で、図の並びで前の外部キーが同じ列の索引を作る（MySQL はその索引を後の外部キーの名前の索引へ置き換えるので重なる）",
                [Ss, Pg, My, Or],
                "UNIQUE 'n' of TABLE 'a' and FOREIGN KEY 'n' of TABLE 'a'",
                d =>
                    d.Unique("a", "n", "y")
                        .ForeignKey("a", "first", "x")
                        .ForeignKey("a", "n", "x", parent: "q")
            ),
            NameRow(
                "foreign-key-unique-same-table-on-longer-earlier-foreign-key",
                "同じ表の外部キーと一意制約で、図の並びで前の外部キーが列のより多い索引を作る（MySQL は 2 本目の索引を作らない）",
                [Ss, Pg, Or],
                "UNIQUE 'n' of TABLE 'a' and FOREIGN KEY 'n' of TABLE 'a'",
                d =>
                    d.Unique("a", "n", "y")
                        .ForeignKey("a", "longer", "x", parent: "q", second: "y")
                        .ForeignKey("a", "n", "x")
            ),
            NameRow(
                "foreign-key-unique-same-table-before-other-foreign-key",
                "同じ表の外部キーと一意制約で、同じ列の外部キーが図の並びで後ろにある（索引はまだ無いので MySQL も重なる）",
                [Ss, Pg, My, Or],
                "UNIQUE 'n' of TABLE 'a' and FOREIGN KEY 'n' of TABLE 'a'",
                d =>
                    d.Unique("a", "n", "y")
                        .ForeignKey("a", "n", "x")
                        .ForeignKey("a", "last", "x", parent: "q")
            ),
            NameRow(
                "foreign-key-unique-other-table",
                "別の表の外部キーと一意制約（PostgreSQL・MySQL は受ける）",
                [Ss, Or],
                "UNIQUE 'n' of TABLE 'b' and FOREIGN KEY 'n' of TABLE 'a'",
                d => d.Unique("b", "n", "x").ForeignKey("a", "n", "x")
            ),
            NameRow(
                "primary-key-unique-same-table",
                "同じ表の既定の主キー名と一意制約（MySQL の主キーの名前はいつも PRIMARY）",
                [Ss, Pg, Or],
                "PRIMARY KEY 'PK_a' of TABLE 'a' and UNIQUE 'PK_a' of TABLE 'a'",
                d => d.Unique("a", "PK_a", "x")
            ),
            NameRow(
                "primary-key-unique-other-table",
                "別の表の既定の主キー名と一意制約",
                [Ss, Pg, Or],
                "PRIMARY KEY 'PK_a' of TABLE 'a' and UNIQUE 'PK_a' of TABLE 'b'",
                d => d.Table("a").Unique("b", "PK_a", "x")
            ),
            NameRow(
                "primary-key-foreign-key-same-table",
                "同じ表の既定の主キー名と外部キー",
                [Ss, Pg, Or],
                "PRIMARY KEY 'PK_a' of TABLE 'a' and FOREIGN KEY 'PK_a' of TABLE 'a'",
                d => d.ForeignKey("a", "PK_a", "x")
            ),
            NameRow(
                "primary-key-foreign-key-other-table",
                "別の表の既定の主キー名と外部キー（PostgreSQL は外部キーの名前が表ごと）",
                [Ss, Or],
                "PRIMARY KEY 'PK_a' of TABLE 'a' and FOREIGN KEY 'PK_a' of TABLE 'b'",
                d => d.Table("a").ForeignKey("b", "PK_a", "x")
            ),
            NameRow(
                "differing-only-in-case",
                "大文字小文字だけ違う名前（区別する PostgreSQL・Oracle は別の名前として持つ）",
                [Ss, My],
                "UNIQUE 'N' of TABLE 'a' and UNIQUE 'n' of TABLE 'a'",
                d => d.Unique("a", "N", "x").Unique("a", "n", "y")
            ),
            NameRow(
                "names-only-colliding-constraints",
                "別の 3 つの表の一意制約 2 つと外部キー（PostgreSQL は外部キーが重ならないので名指ししない）",
                [Ss, Or],
                "UNIQUE 'n' of TABLE 'a' and UNIQUE 'n' of TABLE 'b' and FOREIGN KEY 'n' of TABLE 'c'",
                d => d.Unique("a", "n", "x").Unique("b", "n", "x").ForeignKey("c", "n", "x"),
                (Pg, "UNIQUE 'n' of TABLE 'a' and UNIQUE 'n' of TABLE 'b'.")
            ),
            NameRow(
                "unique-on-primary-key-columns",
                "主キーと同じ列の一意制約と、別の表の一意制約（Oracle は主キーと同じ列の一意制約を省くので重ならない）",
                [Ss, Pg],
                "UNIQUE 'n' of TABLE 'a' and UNIQUE 'n' of TABLE 'b'",
                d => d.Unique("a", "n", "id").Unique("b", "n", "x")
            ),
            NameRow(
                "in-other-schemas",
                "違うスキーマの表の一意制約と外部キー",
                [],
                null,
                d =>
                    d.Unique("s1.a", "n", "x")
                        .Unique("s2.a", "n", "x")
                        .ForeignKey("s1.a", "f", "y")
                        .ForeignKey("s2.a", "f", "y")
            ),
            NameRow(
                "of-logical-constraints",
                "論理の一意制約と外部キー（DB に作らないので数えない）",
                [],
                null,
                d =>
                    d.Unique("a", "n", "x")
                        .Unique("a", "n", "y", logical: true)
                        .ForeignKey("a", "f", "x")
                        .ForeignKey("a", "f", "y", logical: true)
            ),
        ];

    /// <summary>制約名の重なりの行 1 つ</summary>
    /// <param name="id">行 Id の後ろの部分</param>
    /// <param name="description">行の説明（制約の組）</param>
    /// <param name="refused">DB が断るので DDL が図全体を止める方言</param>
    /// <param name="named">例外が名指しする制約と表</param>
    /// <param name="build">図を組む</param>
    /// <param name="others">名指しの違う方言と、その名指し</param>
    private static DialectDdlRow NameRow(
        string id,
        string description,
        string[] refused,
        string? named,
        Action<NameDiagram> build,
        params (string Dialect, string Named)[] others
    )
    {
        var row = DialectDdlRow.Ddl(
            $"ddl-constraint-name-collision-{id}",
            $"同じ名前の制約: {description}。断る方言の DDL は両方を名指しして止める",
            E.Table,
            F.ConstraintName,
            dialect =>
            {
                var diagram = new NameDiagram(dialect);
                build(diagram);
                return diagram.Build();
            }
        );

        foreach (var dialect in (string[])[Ss, Pg, My, Or, Sl])
        {
            var text = others.FirstOrDefault(o => o.Dialect == dialect).Named;
            text ??= refused.Contains(dialect) ? named : null;
            row = row.Expect(
                dialect,
                e =>
                {
                    if (text is null)
                    {
                        e.NoException();
                        return;
                    }

                    e.Throws(
                        $"InvalidOperationException: The following constraints have the same name: {text}*refuses a second constraint*"
                    );
                }
            );
        }

        return row;
    }

    /// <summary>
    /// 制約名の重なりの行の図（親の表 p・q〔主キー id〕と、名指した子の表〔主キー id と列 x・y〕。表は最初に名指した順）
    /// </summary>
    private sealed class NameDiagram(string dialect)
    {
        private readonly ErDiagram _diagram = new();

        /// <summary>制約を足さない表を足す</summary>
        public NameDiagram Table(string table)
        {
            TableOf(table);
            return this;
        }

        /// <summary>表に一意制約を足す</summary>
        public NameDiagram Unique(
            string table,
            string name,
            string first,
            string? second = null,
            bool logical = false
        )
        {
            var entity = TableOf(table);
            entity.UniqueConstraints.Add(
                new UniqueConstraint
                {
                    Name = name,
                    IsLogical = logical,
                    ColumnIds =
                    [
                        ColumnOf(entity, first),
                        .. second is null ? (Guid[])[] : [ColumnOf(entity, second)],
                    ],
                }
            );
            return this;
        }

        /// <summary>子の表から親の表の主キーへの外部キーを足す（2 列目を渡すと、親の表の主キーを id と x の 2 列にする）</summary>
        public NameDiagram ForeignKey(
            string table,
            string name,
            string column,
            string parent = "p",
            string? second = null,
            bool logical = false
        )
        {
            var child = TableOf(table);
            var owner = TableOf(parent);
            List<RelationshipColumnPair> pairs = [PairOf(owner, "id", child, column)];

            if (second is not null)
            {
                owner.Columns.First(c => c.Name == "x").IsPrimaryKey = true;
                pairs.Add(PairOf(owner, "x", child, second));
            }

            _diagram.Relationships.Add(
                new Relationship
                {
                    SourceEntityId = owner.Id,
                    TargetEntityId = child.Id,
                    Type = RelationshipType.OneToMany,
                    ConstraintName = name,
                    IsLogical = logical,
                    ColumnPairs = pairs,
                }
            );
            return this;
        }

        /// <summary>組んだ図</summary>
        public ErDiagram Build() => _diagram;

        private Entity TableOf(string name)
        {
            if (_diagram.Entities.FirstOrDefault(e => e.TableName == name) is { } found)
            {
                return found;
            }

            var type = DdlModel.IntType[dialect];
            var table = DdlModel.Table(
                name,
                DdlModel.Pk("id", type),
                DdlModel.Col("x", type, nullable: false),
                DdlModel.Col("y", type, nullable: false)
            );
            _diagram.Entities.Add(table);
            return table;
        }

        private static RelationshipColumnPair PairOf(
            Entity owner,
            string ownerColumn,
            Entity child,
            string childColumn
        ) =>
            new()
            {
                SourceColumnId = ColumnOf(owner, ownerColumn),
                TargetColumnId = ColumnOf(child, childColumn),
            };

        private static Guid ColumnOf(Entity entity, string name) =>
            entity.Columns.First(c => c.Name == name).Id;
    }

    /// <summary>主キー列 id と、指定した名前の列を 1 本ずつ持つ最小の表の図（型は 5 方言とも int）</summary>
    private static ErDiagram NnMinimal(string tableName, string columnName) =>
        DdlModel.Diagram(
            DdlModel.Table(tableName, DdlModel.Pk("id", "int"), DdlModel.Col(columnName, "int"))
        );

    /// <summary>
    /// 列の無い表の行（DDL は図全体を止めて名指しする・同期の計画はその表の追加を外して名指しする・計画を経ずに組んだ計画は
    /// 同期スクリプトの入口が断る）。5 方言とも同じ結果（PostgreSQL も断る）
    /// </summary>
    private static IEnumerable<DialectDdlRow> TableWithoutColumnsRows() =>
        [
            DialectDdlRow
                .Ddl(
                    "ddl-table-without-columns-is-rejected",
                    "DDL は列の無い表を名指しで断る（PostgreSQL も断る＝方言で結果を割らない）",
                    E.Table,
                    F.Reject,
                    _ =>
                        DdlModel.Diagram(
                            NnMinimal("orders", "memo").Entities[0],
                            DdlModel.Table("empty")
                        )
                )
                .ExpectAll(e => e.Throws("InvalidOperationException: *no columns*TABLE 'empty'*")),
            // 見る面はスクリプトの文（列の無い表の CREATE TABLE が出ないこと）。計画の項目・外した項目・警告の面は期待の行
            // plan-add-table-without-columns-is-excluded-with-warning（SyncPlanFuzz）が見る
            DialectDdlRow
                .SyncItems(
                    "sync-add-table-without-columns-is-excluded-with-warning",
                    "同期の計画は列の無い表の追加を外して名指しし、ほかの表の追加はそのまま作る",
                    P.SyncAddTable,
                    E.Table,
                    F.Omit,
                    _ => new DdlSyncItems(
                        [
                            new SchemaDiffItem
                            {
                                Kind = SchemaDiffKind.AddTable,
                                TableName = "empty",
                                Entity = DdlModel.Table("empty"),
                                IsSelected = true,
                            },
                            new SchemaDiffItem
                            {
                                Kind = SchemaDiffKind.AddTable,
                                TableName = "orders",
                                Entity = NnMinimal("orders", "memo").Entities[0],
                                IsSelected = true,
                            },
                        ],
                        null,
                        new SyncPlanContext { LiveEntities = [], LiveRelationships = [] }
                    )
                )
                .ExpectWithDialect(
                    DialectNames.All,
                    (d, e) =>
                        e.NoException()
                            .Exact(DialectDdlOutputs.Warnings, "TableWithoutColumns empty")
                            .Lines($"table {TsWritten(d, "orders")}")
                            .NoLines("table *empty")
                ),
            DialectDdlRow
                .SyncPlan(
                    "sync-add-table-without-columns-plan-is-rejected",
                    "計画を経ずに組んだ列の無い表を作る計画は、同期スクリプトの入口が名指しで断る（逐次 DDL は表の追加の項目・SQLite は作るだけの再構築）",
                    P.SyncAddTable,
                    E.Table,
                    F.Reject,
                    dialect =>
                        dialect == Sl
                            ? HandBuiltSyncPlans.FromRebuilds(
                                new TableRebuildPlan
                                {
                                    TableName = "empty",
                                    NewDefinition = DdlModel.Table("empty"),
                                    CreateOnly = true,
                                }
                            )
                            : HandBuiltSyncPlans.FromItems(
                                new SchemaDiffItem
                                {
                                    Kind = SchemaDiffKind.AddTable,
                                    TableName = "empty",
                                    Entity = DdlModel.Table("empty"),
                                    IsSelected = true,
                                }
                            )
                )
                .ExpectAll(e => e.Throws("InvalidOperationException: *no columns*TABLE 'empty'*")),
        ];

    /// <summary>
    /// 型の無い列の行（DDL は図全体を止めて名指しする・計画を経ずに組んだ計画は同期スクリプトの入口が断る）。SQLite だけは型の無い列を作れるので
    /// 通す
    /// </summary>
    private static IEnumerable<DialectDdlRow> ColumnWithoutTypeRows()
    {
        foreach (var (slug, type) in new[] { ("empty", ""), ("blank", "  ") })
        {
            yield return DialectDdlRow
                .Ddl(
                    $"ddl-column-without-type-{slug}-is-rejected",
                    "DDL は型の無い列を持つ図を、表と列を名指しして断る（SQLite は型の無い列を作る）",
                    E.Column,
                    F.Reject,
                    _ =>
                        DdlModel.Diagram(
                            DdlModel.Table(
                                "orders",
                                DdlModel.Pk("id", "int"),
                                DdlModel.Col("memo", type)
                            )
                        )
                )
                .ExpectWithDialect(
                    DialectNames.All,
                    (d, e) =>
                    {
                        if (d == Sl)
                        {
                            e.NoException();
                        }
                        else
                        {
                            e.Throws("InvalidOperationException: *no data type*'orders.memo'*");
                        }
                    }
                );
        }

        yield return DialectDdlRow
            .SyncPlan(
                "sync-add-column-without-type-plan-is-rejected",
                "計画を経ずに組んだ型の無い列を足す計画は、同期スクリプトの入口が表と列を名指しして断る",
                P.SyncAddColumn,
                E.Column,
                F.Reject,
                _ =>
                    HandBuiltSyncPlans.FromItems(
                        new SchemaDiffItem
                        {
                            Kind = SchemaDiffKind.AddColumn,
                            TableName = "orders",
                            ColumnName = "memo",
                            Column = DdlModel.Col("memo", ""),
                            IsSelected = true,
                        }
                    )
            )
            .ExpectWithDialect(
                DialectNames.All,
                (d, e) =>
                {
                    if (d == Sl)
                    {
                        e.NoException();
                    }
                    else
                    {
                        e.Throws("InvalidOperationException: *no data type*'orders.memo'*");
                    }
                }
            );
    }

    /// <summary>名前の入口の行（改行入りの名前は 1 行も出さずに名指しで断る・引用符を含むだけの名前は通す）</summary>
    private static IEnumerable<DialectDdlRow> NameEntranceRows() =>
        [
            DialectDdlRow
                .Ddl(
                    "ddl-table-name-with-newline-is-rejected",
                    "DDL は改行入りのテーブル名を名指しで断る",
                    E.Table,
                    F.Reject,
                    _ => NnMinimal(CcInjected, "memo")
                )
                .ExpectAll(e => e.Throws("InvalidOperationException: *TABLE*DROP TABLE users*")),
            DialectDdlRow
                .Ddl(
                    "ddl-column-name-with-newline-is-rejected",
                    "DDL は改行入りの列名を名指しで断る",
                    E.Column,
                    F.Reject,
                    _ => NnMinimal("orders", CcInjected)
                )
                .ExpectAll(e => e.Throws("InvalidOperationException: *COLUMN*orders*")),
            DialectDdlRow
                .Ddl(
                    "ddl-unique-constraint-name-with-newline-is-rejected",
                    "DDL は改行入りの一意制約名を名指しで断る",
                    E.Unique,
                    F.Reject,
                    _ =>
                    {
                        var diagram = NnMinimal("orders", "memo");
                        var entity = diagram.Entities[0];
                        entity.UniqueConstraints.Add(
                            new UniqueConstraint
                            {
                                Name = CcInjected,
                                ColumnIds = [entity.Columns[1].Id],
                            }
                        );

                        return diagram;
                    }
                )
                .ExpectAll(e => e.Throws("InvalidOperationException: *UNIQUE*")),
            DialectDdlRow
                .Ddl(
                    "ddl-foreign-key-name-with-newline-is-rejected",
                    "DDL は改行入りの外部キー制約名を名指しで断る",
                    E.ForeignKey,
                    F.Reject,
                    _ =>
                    {
                        var (diagram, _, _, relationship) = CcFamily();
                        relationship.ConstraintName = CcInjected;

                        return diagram;
                    }
                )
                .ExpectAll(e => e.Throws("InvalidOperationException: *FOREIGN KEY*")),
            DialectDdlRow
                .Ddl(
                    "ddl-quote-apostrophe-table-and-double-quote-column-accepted",
                    "改行・制御文字を含まず引用符だけを含む名前は断らず、クォートして DDL を作る",
                    E.Table,
                    F.Quote,
                    _ => NnMinimal("o'rders", "we\"ird")
                )
                .ExpectAll(e =>
                    e.NoException().Lines("table o'rders", "column o'rders.we\"ird int NULL*")
                ),
            DialectDdlRow
                .SyncItems(
                    "sync-add-table-table-name-with-newline-is-rejected",
                    "同期スクリプトは表の追加の改行入りのテーブル名を名指しで断る",
                    P.SyncAddTable,
                    E.Table,
                    F.Reject,
                    _ => new DdlSyncItems(
                        [
                            new SchemaDiffItem
                            {
                                Kind = SchemaDiffKind.AddTable,
                                TableName = CcInjected,
                                Entity = NnMinimal(CcInjected, "memo").Entities[0],
                                IsSelected = true,
                            },
                        ],
                        TestDialectCapabilities.Neutral
                    )
                )
                .ExpectAll(e => e.Throws("InvalidOperationException: *TABLE*")),
            DialectDdlRow
                .SyncPlan(
                    "sync-rebuild-table-name-with-newline-is-rejected",
                    "SQLite の同期スクリプトは再構築の計画の改行入りのテーブル名を名指しで断る",
                    E.Table,
                    F.Reject,
                    _ =>
                        HandBuiltSyncPlans.FromRebuilds(
                            new TableRebuildPlan
                            {
                                TableName = CcInjected,
                                NewDefinition = NnMinimal(CcInjected, "memo").Entities[0],
                                CreateOnly = false,
                                CopyColumns = ["id"],
                            }
                        )
                )
                .Expect(Sl, e => e.Throws("InvalidOperationException: *TABLE*")),
            DialectDdlRow
                .SyncItems(
                    "sync-other-alter-column-name-with-newline-is-rejected",
                    "同期スクリプトは列の変更の項目 1 つの改行入りの列名を名指しで断る",
                    P.SyncOther,
                    E.Column,
                    F.Reject,
                    _ => new DdlSyncItems(
                        [
                            new SchemaDiffItem
                            {
                                Kind = SchemaDiffKind.AlterColumn,
                                TableName = "orders",
                                ColumnName = CcInjected,
                                Column = new Column
                                {
                                    Name = CcInjected,
                                    DataType = "int",
                                    IsNullable = true,
                                },
                                IsSelected = true,
                            },
                        ],
                        TestDialectCapabilities.Neutral with
                        {
                            SupportsAlterColumn = true,
                        }
                    )
                )
                .Expect(Ss, e => e.Throws("InvalidOperationException: *COLUMN*orders*")),
        ];

    /// <summary>方言の識別子の上限（SQL Server・Oracle 128・PostgreSQL 63 バイト・MySQL 64）を超える列名</summary>
    private static string UnOverlongColumn => "overlong_" + new string('x', 200);

    /// <summary>改行入りの列名（スクリプトに出たら見分けられる印 <c>_zq</c> を持つ）</summary>
    private const string UnNewlineColumn = "bad\ncolumn_zq";

    /// <summary>改行入りの一意制約名（同じ印を持つ）</summary>
    private const string UnNewlineUnique = "uq\nbad_zq";

    /// <summary>
    /// 同期の名前の入口は、スクリプトに書く名前（文の名前のメンバー）だけを見る行。差分の項目は、どの種類でもその表の定義の全部
    /// （<see cref="SchemaDiffItem.Entity"/>）を持つが、項目が書かない列・一意制約の名前では断らない。項目が書く名前は今と同じく断る（対照の行）
    /// </summary>
    private static IEnumerable<DialectDdlRow> UnwrittenNameRows() =>
        [
            DialectDdlRow
                .SyncItems(
                    "sync-add-column-unwritten-overlong-column-in-definition-is-accepted",
                    "同期スクリプトは、列の追加の項目の表の定義にある、方言の上限を超える名前の別の列（その列の追加は選んでいない）では断らず、選んだ列だけを足す",
                    P.SyncAddColumn,
                    E.Column,
                    F.Reject,
                    d => UnOverlongItems(d, includeOverlongAdd: false)
                )
                .ExpectAll(e => e.NoException().Text("*note*").NoText("*xxxxxxxxxx*")),
            DialectDdlRow
                .SyncItems(
                    "sync-add-column-overlong-column-written-is-rejected",
                    "同期スクリプトは、方言の上限を超える名前の列の追加を選ぶと、その列を名指しで断る（上限の無い SQLite は通す）",
                    P.SyncAddColumn,
                    E.Column,
                    F.Reject,
                    d => UnOverlongItems(d, includeOverlongAdd: true)
                )
                .Expect(
                    [Ss, Pg, My, Or],
                    e =>
                        e.Throws(
                            "InvalidOperationException: *cannot be used in this database: COLUMN 'orders'.'overlong_x*"
                        )
                )
                .Expect(Sl, e => e.NoException().Text("*overlong_xxxxxxxxxx*")),
            DialectDdlRow
                .SyncItems(
                    "sync-other-alter-column-unwritten-newline-names-in-definition-are-accepted",
                    "同期スクリプトは、列の変更の項目の表の定義（DB から取り込んだ表）にある改行入りの名前の別の列・一意制約では断らず、選んだ列だけを変える"
                        + "（SQLite は表を作り直して全部の列と一意制約を書くので断る）",
                    P.SyncOther,
                    E.Column,
                    F.Reject,
                    d =>
                    {
                        var live = UnNewlineTable(d, "orders");
                        var altered = DdlModel.Col("memo", CvWideInt[d]);

                        return CvLiveItems(
                            [live],
                            [],
                            new SchemaDiffItem
                            {
                                Kind = SchemaDiffKind.AlterColumn,
                                TableName = "orders",
                                ColumnName = "memo",
                                Entity = UnNewlineTable(d, "orders", memoType: CvWideInt[d]),
                                Column = altered,
                                OldColumn = live.Columns[1],
                                IsSelected = true,
                            }
                        );
                    }
                )
                .Expect([Ss, Pg, My, Or], e => e.NoException().Text("*memo*").NoText("*_zq*"))
                .Expect(
                    Sl,
                    e => e.Throws("InvalidOperationException: *line break or control character*")
                ),
            DialectDdlRow
                .SyncItems(
                    "sync-other-drop-table-unwritten-newline-column-in-definition-is-accepted",
                    "同期スクリプトは、表の削除の項目の表の定義（DB の側の表）にある改行入りの名前の列では断らず、表を消す",
                    P.SyncOther,
                    E.Column,
                    F.Reject,
                    d =>
                    {
                        var live = UnNewlineTable(d, "legacy");

                        return CvLiveItems(
                            [live],
                            [],
                            new SchemaDiffItem
                            {
                                Kind = SchemaDiffKind.DropTable,
                                TableName = "legacy",
                                Entity = live,
                                IsSelected = true,
                            }
                        );
                    }
                )
                .ExpectAll(e => e.NoException().Text("*legacy*").NoText("*_zq*")),
            DialectDdlRow
                .SyncItems(
                    "sync-other-drop-column-newline-name-written-is-rejected",
                    "同期スクリプトは、DB の側の表の改行入りの名前の列の削除を選ぶと、その列を名指しで断る（SQLite は表を作り直して残る列だけを書き、"
                        + "消す列の名前もその列の一意制約の名前も書かないので通す）",
                    P.SyncOther,
                    E.Column,
                    F.Reject,
                    d =>
                    {
                        var live = UnNewlineTable(d, "orders");

                        return CvLiveItems(
                            [live],
                            [],
                            new SchemaDiffItem
                            {
                                Kind = SchemaDiffKind.DropColumn,
                                TableName = "orders",
                                ColumnName = UnNewlineColumn,
                                Entity = live,
                                IsSelected = true,
                            }
                        );
                    }
                )
                .Expect(Sl, e => e.NoException().NoText("*_zq*"))
                .Expect(
                    [Ss, Pg, My, Or],
                    e =>
                        e.Throws(
                            "InvalidOperationException: *line break or control character*COLUMN 'orders'.'bad column_zq'*"
                        )
                ),
        ];

    /// <summary>
    /// orders（主キー id・memo）への列 note の追加の項目と、上限を超える名前の列を足した図の側の表の定義（DB の側は id・memo だけ）
    /// </summary>
    /// <param name="dialect">方言</param>
    /// <param name="includeOverlongAdd">上限を超える名前の列の追加の項目も選ぶか</param>
    private static DdlSyncItems UnOverlongItems(string dialect, bool includeOverlongAdd)
    {
        var type = DdlModel.IntType[dialect];
        var live = DdlModel.Table("orders", DdlModel.Pk("id", type), DdlModel.Col("memo", type));
        var note = DdlModel.Col("note", type);
        var overlong = DdlModel.Col(UnOverlongColumn, type);
        var target = DdlModel.Table(
            "orders",
            DdlModel.Pk("id", type),
            DdlModel.Col("memo", type),
            note,
            overlong
        );

        List<SchemaDiffItem> items =
        [
            new SchemaDiffItem
            {
                Kind = SchemaDiffKind.AddColumn,
                TableName = "orders",
                ColumnName = "note",
                Entity = target,
                Column = note,
                IsSelected = true,
            },
        ];

        if (includeOverlongAdd)
        {
            items.Add(
                new SchemaDiffItem
                {
                    Kind = SchemaDiffKind.AddColumn,
                    TableName = "orders",
                    ColumnName = overlong.Name,
                    Entity = target,
                    Column = overlong,
                    IsSelected = true,
                }
            );
        }

        return CvLiveItems([live], [], [.. items]);
    }

    /// <summary>
    /// 主キー id・memo と、改行入りの名前の列とその列の一意制約（どちらも改行入りの名前）を持つ表（DB から取り込んだ表の形）
    /// </summary>
    private static Entity UnNewlineTable(string dialect, string tableName, string? memoType = null)
    {
        var type = DdlModel.IntType[dialect];
        var entity = DdlModel.Table(
            tableName,
            DdlModel.Pk("id", type),
            DdlModel.Col("memo", memoType ?? type),
            DdlModel.Col(UnNewlineColumn, type)
        );
        entity.UniqueConstraints.Add(
            new UniqueConstraint { Name = UnNewlineUnique, ColumnIds = [entity.Columns[2].Id] }
        );

        return entity;
    }

    /// <summary>
    /// customers（主キー id）と orders（主キー id・bill_customer_id・ship_customer_id）の図（型は方言の整数）
    /// </summary>
    private static (ErDiagram Diagram, Entity Customers, Entity Orders) CnCustomersOrders(
        string dialect
    )
    {
        var type = DdlModel.IntType[dialect];
        var customers = DdlModel.Table("customers", DdlModel.Pk("id", type));
        var orders = DdlModel.Table(
            "orders",
            DdlModel.Pk("id", type),
            DdlModel.Col("bill_customer_id", type),
            DdlModel.Col("ship_customer_id", type)
        );

        return (DdlModel.Diagram(customers, orders), customers, orders);
    }

    /// <summary>customers.id → orders の指定列の 1 対多（名前は指定したもの）</summary>
    private static Relationship CnLink(
        Entity customers,
        Entity orders,
        string childColumn,
        string? name = null
    ) =>
        new()
        {
            SourceEntityId = customers.Id,
            TargetEntityId = orders.Id,
            ConstraintName = name,
            ColumnPairs =
            [
                new RelationshipColumnPair(
                    customers.Columns[0].Id,
                    orders.Columns.Single(column => column.Name == childColumn).Id
                ),
            ],
        };

    /// <summary>外部キーを作らない名前の無い関係（多対多・列ペア無し・子の列を解決できない）</summary>
    private static Relationship CnNonForeignKey(string kind, Entity customers, Entity orders) =>
        kind switch
        {
            "many-to-many" => new Relationship
            {
                SourceEntityId = customers.Id,
                TargetEntityId = orders.Id,
                Type = RelationshipType.ManyToMany,
            },
            "no-pairs" => new Relationship
            {
                SourceEntityId = customers.Id,
                TargetEntityId = orders.Id,
            },
            "unresolved-column" => new Relationship
            {
                SourceEntityId = customers.Id,
                TargetEntityId = orders.Id,
                ColumnPairs = [new RelationshipColumnPair(customers.Columns[0].Id, Guid.NewGuid())],
            },
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

    /// <summary>bill_customer_id の外部キーの行（名前は指定したもの）</summary>
    private static string CnBillLine(string name) =>
        $"fk orders {name} (bill_customer_id) -> customers (id)*";

    /// <summary>ship_customer_id の外部キーの行（名前は指定したもの）</summary>
    private static string CnShipLine(string name) =>
        $"fk orders {name} (ship_customer_id) -> customers (id)*";

    /// <summary>外部キー・主キーの既定名の行（DDL の外部キー名の解決＝ConstraintNames.ResolveForeignKeyNames）</summary>
    private static IEnumerable<DialectDdlRow> ForeignKeyNameRows() =>
        [
            DialectDdlRow
                .Ddl(
                    "ddl-constraint-names-schema-qualified-trimmed-table",
                    "前後に空白のあるスキーマ付きのテーブル名で、外部キー名は FK_{子}_{親}・主キー名は PK_{表}（どちらも安全化した名前）",
                    E.ForeignKey,
                    F.ConstraintName,
                    d =>
                    {
                        var type = DdlModel.IntType[d];
                        var parent = DdlModel.Table("dbo.Customers", DdlModel.Pk("id", type));
                        var child = DdlModel.Table(
                            " dbo.Orders ",
                            DdlModel.Pk("id", type),
                            DdlModel.Col("customer_id", type, nullable: false)
                        );
                        var diagram = DdlModel.Diagram(parent, child);
                        diagram.Relationships.Add(
                            new Relationship
                            {
                                SourceEntityId = parent.Id,
                                TargetEntityId = child.Id,
                                ColumnPairs = [new(parent.Columns[0].Id, child.Columns[1].Id)],
                            }
                        );

                        return diagram;
                    }
                )
                .ExpectAll(e =>
                    e.Lines("fk * FK_dbo_Orders_dbo_Customers (customer_id) -> * (id)*")
                )
                .Expect([Ss, Pg, Or, Sl], e => e.Lines("pk * PK_dbo_Orders (id)*")),
            .. new[] { "many-to-many", "no-pairs", "unresolved-column" }.Select(kind =>
                DialectDdlRow
                    .Ddl(
                        "ddl-fk-unnamed-non-fk-relationship-first-" + kind,
                        $"外部キーを作らない名前の無い関係（{kind}）が先に並んでも、同じ組の本物の外部キーは既定名を取り、2 本目は子の列名つきの名前",
                        E.ForeignKey,
                        F.ConstraintName,
                        d =>
                        {
                            var (diagram, customers, orders) = CnCustomersOrders(d);
                            diagram.Relationships.Add(CnNonForeignKey(kind, customers, orders));
                            diagram.Relationships.Add(
                                CnLink(customers, orders, "bill_customer_id")
                            );
                            diagram.Relationships.Add(
                                CnLink(customers, orders, "ship_customer_id")
                            );

                            return diagram;
                        }
                    )
                    .ExpectAll(e =>
                        e.Lines(
                            CnBillLine("FK_orders_customers"),
                            CnShipLine("FK_orders_customers_ship_customer_id")
                        )
                    )
            ),
            DialectDdlRow
                .Ddl(
                    "ddl-fk-named-many-to-many-reserves-name",
                    "名前を持つ多対多は外部キーを作らなくても名前を予約し、名前の無い外部キーは子の列名つきの名前になる",
                    E.ForeignKey,
                    F.ConstraintName,
                    d =>
                    {
                        var (diagram, customers, orders) = CnCustomersOrders(d);
                        diagram.Relationships.Add(
                            new Relationship
                            {
                                SourceEntityId = customers.Id,
                                TargetEntityId = orders.Id,
                                Type = RelationshipType.ManyToMany,
                                ConstraintName = "FK_orders_customers",
                            }
                        );
                        diagram.Relationships.Add(CnLink(customers, orders, "bill_customer_id"));

                        return diagram;
                    }
                )
                .ExpectAll(e => e.Lines(CnBillLine("FK_orders_customers_bill_customer_id"))),
            DialectDdlRow
                .Ddl(
                    "ddl-fk-unnamed-avoids-unique-constraint-name",
                    "一意制約の名前が外部キーの既定名をふさいでいれば、名前の無い外部キーは子の列名つきの名前になる",
                    E.ForeignKey,
                    F.ConstraintName,
                    d =>
                    {
                        var (diagram, customers, orders) = CnCustomersOrders(d);
                        orders.UniqueConstraints.Add(
                            new UniqueConstraint
                            {
                                Name = "FK_orders_customers",
                                ColumnIds = { orders.Columns[1].Id },
                            }
                        );
                        diagram.Relationships.Add(CnLink(customers, orders, "bill_customer_id"));

                        return diagram;
                    }
                )
                .ExpectAll(e => e.Lines(CnBillLine("FK_orders_customers_bill_customer_id"))),
            DialectDdlRow
                .Ddl(
                    "ddl-fk-unnamed-same-pair-twice-with-named-third",
                    "名前の無い同じ組の 2 本目は子の列名つきの名前になり、名前を持つ 3 本目はその名前のまま",
                    E.ForeignKey,
                    F.ConstraintName,
                    d =>
                    {
                        var (diagram, customers, orders) = CnCustomersOrders(d);
                        diagram.Relationships.Add(CnLink(customers, orders, "bill_customer_id"));
                        diagram.Relationships.Add(CnLink(customers, orders, "ship_customer_id"));
                        diagram.Relationships.Add(
                            CnLink(customers, orders, "ship_customer_id", "FK_custom")
                        );

                        return diagram;
                    }
                )
                .ExpectAll(e =>
                    e.Lines(
                        CnBillLine("FK_orders_customers"),
                        CnShipLine("FK_orders_customers_ship_customer_id"),
                        CnShipLine("FK_custom")
                    )
                ),
            DialectDdlRow
                .Ddl(
                    "ddl-fk-unnamed-same-columns-twice-after-default-gets-number",
                    "名前の無い同じ組で子の列も同じ 2 本目・3 本目は、2 本目が子の列名つきの名前になり、3 本目はその名前を取らずに番号を足した名前になる（一意にした名前も使用済みに数える）",
                    E.ForeignKey,
                    F.ConstraintName,
                    d =>
                    {
                        var (diagram, customers, orders) = CnCustomersOrders(d);
                        diagram.Relationships.Add(CnLink(customers, orders, "bill_customer_id"));
                        diagram.Relationships.Add(CnLink(customers, orders, "ship_customer_id"));
                        diagram.Relationships.Add(CnLink(customers, orders, "ship_customer_id"));

                        return diagram;
                    }
                )
                .ExpectAll(e =>
                    e.Lines(
                        CnBillLine("FK_orders_customers"),
                        CnShipLine("FK_orders_customers_ship_customer_id"),
                        CnShipLine("FK_orders_customers_ship_customer_id_2")
                    )
                ),
        ];

    /// <summary>上限のある 4 方言</summary>
    private static string[] LnLimitedDialects => [Ss, Pg, My, Or];

    /// <summary>既定の制約名が方言の上限を超える図（上限の無い方言は 200 文字の表）</summary>
    private static ErDiagram LnDiagram(string dialect) =>
        LongNameDiagrams.Build(IdentifierLengthLimits.ForDbms(dialect), dialect);

    /// <summary>
    /// 既定の制約名が方言の上限を超える図の期待：主キー 2・一意制約 1・外部キー 2 が方言の上限に収めた既定名（ConstraintNames で求める）で
    /// 現れ、上限のある方言では縮める前の名前がどこにも現れない
    /// </summary>
    private static void LnExpect(bool sync, string dialect, DdlExpect e)
    {
        var limit = IdentifierLengthLimits.ForDbms(dialect);
        var unlimited = IdentifierLengthLimit.Unlimited;
        var diagram = LnDiagram(dialect);
        var parent = diagram.Entities[0].TableName;
        var child = diagram.Entities[1].TableName;
        var names = ConstraintNames.ResolveForeignKeyNames(
            diagram.Entities,
            diagram.Relationships,
            limit
        );
        // 縮める前の名前は、上限なしで求めた名前（この図では縮める前と同じ道筋で名前が決まる）
        var unshortenedNames = ConstraintNames.ResolveForeignKeyNames(
            diagram.Entities,
            diagram.Relationships,
            unlimited
        );
        var bill = (
            Name: names[diagram.Relationships[0]],
            UnshortenedName: unshortenedNames[diagram.Relationships[0]]
        );
        var ship = (
            Name: names[diagram.Relationships[1]],
            UnshortenedName: unshortenedNames[diagram.Relationships[1]]
        );
        var unique = UniqueConstraint.SynthesizeName(child, ["bill_id", "ship_id"], limit);

        e.Lines(
            $"pk {TsName(sync, dialect, parent)} {ConstraintNames.PrimaryKey(parent, limit)} (id)*",
            $"pk {TsName(sync, dialect, child)} {ConstraintNames.PrimaryKey(child, limit)} (id)*",
            $"uq {TsName(sync, dialect, child)} {unique} (bill_id, ship_id)*",
            $"fk {TsName(sync, dialect, child)} {bill.Name} (bill_id) -> {TsName(sync, dialect, parent)} (id)*",
            $"fk {TsName(sync, dialect, child)} {ship.Name} (ship_id) -> {TsName(sync, dialect, parent)} (id)*"
        );

        if (!limit.IsUnlimited)
        {
            e.NoText(
                $"*{ConstraintNames.PrimaryKey(parent, unlimited)}*",
                $"*{ConstraintNames.PrimaryKey(child, unlimited)}*",
                $"*{UniqueConstraint.SynthesizeName(child, ["bill_id", "ship_id"], unlimited)}*",
                $"*{bill.UnshortenedName}*",
                $"*{ship.UnshortenedName}*"
            );
        }
    }

    /// <summary>方言の上限を超える既定名の行（DDL・同期スクリプトが同じ縮めた名前を使う）</summary>
    private static IEnumerable<DialectDdlRow> LongDefaultNameRows() =>
        [
            DialectDdlRow
                .Ddl(
                    "ddl-long-default-names-are-shortened",
                    "既定の制約名が上限を超える図の DDL は、上限に収めた名前で制約を作り縮める前の名前を出さない（上限の無い SQLite は縮めない）",
                    E.PrimaryKey,
                    F.ConstraintName,
                    LnDiagram
                )
                .ExpectWithDialect(
                    [.. LnLimitedDialects, Sl],
                    (d, e) => LnExpect(sync: false, d, e)
                ),
            DialectDdlRow
                .SyncDiff(
                    "sync-add-table-long-default-names-are-shortened",
                    "既定の制約名が上限を超える図の同期スクリプトは、DDL と同じ縮めた名前で制約を作る",
                    P.SyncAddTable,
                    E.ForeignKey,
                    F.ConstraintName,
                    d =>
                    {
                        var diagram = LnDiagram(d);

                        return new DdlSyncDiff([], [], diagram.Entities, diagram.Relationships);
                    }
                )
                .ExpectWithDialect(LnLimitedDialects, (d, e) => LnExpect(sync: true, d, e)),
        ];

    /// <summary>形ごとの行（9 形・SQL Server だけ）</summary>
    private static IEnumerable<DialectDdlRow> CcShapeRows()
    {
        // 形の名前 → 外部キーが DDL に出るか（今の結果の絶対値）
        (string Shape, bool Emitted)[] shapes =
        [
            ("OneToMany", true),
            ("OneToOne", true),
            ("Composite", true),
            ("ManyToMany", false),
            ("ManyToManyWithPairs", false),
            ("NoPairs", false),
            ("UnresolvedParentColumn", false),
            ("UnresolvedChildColumn", false),
            ("PartiallyUnresolved", false),
        ];

        foreach (var (shape, emitted) in shapes)
        {
            var row = DialectDdlRow.Ddl(
                "ddl-foreign-key-defined-" + shape.ToLowerInvariant(),
                $"外部キーを作らない関係は DDL に外部キーとして現れない（{shape}）",
                E.ForeignKey,
                F.Omit,
                _ => CcShape(shape)
            );

            yield return emitted
                ? row.Expect(Ss, e => e.Text("*FK_probe*"))
                : row.Expect(Ss, e => e.NoText("*FK_probe*"));
        }
    }
}
