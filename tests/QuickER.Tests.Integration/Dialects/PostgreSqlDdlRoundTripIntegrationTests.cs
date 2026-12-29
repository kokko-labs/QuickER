using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider.PostgreSql;
using QuickER.Tests.Integration;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>
/// A: <see cref="PostgreSqlDdlGenerator"/> が生成した DDL を実 PostgreSQL に流し、
/// <see cref="PostgreSqlSchemaImporter"/> で取り込んだ結果が元の図と一致することを検証する統合テスト
/// </summary>
[Trait("Category", "Integration")]
[Collection(PostgreSqlContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class PostgreSqlDdlRoundTripIntegrationTests(PostgreSqlContainerFixture fixture)
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>
    /// 3 テーブル（複合 PK 1・FK 2 本[Cascade / SetNull]・NULL 混在・日本語名 1 組）の DDL を生成・実行し、
    /// 取込結果がテーブル / 列 / 型 / NULL / PK / FK / 参照アクション / 1対多・1対1 判定まで一致することを検証する
    /// </summary>
    [Fact(
        DisplayName = "[Integration] A: DDL 生成→実行→取込で図が往復一致する（複合PK・FK・日本語・NULL混在）"
    )]
    public async Task DdlToImport_RoundTrips()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        // ---------- 図の定義 ----------
        // 親: 顧客（日本語テーブル名・日本語列名の 1 組・テーブル/列の説明つき。説明はシングルクォート込みで往復検証）
        var customer = new Entity { TableName = "顧客", Description = "顧客マスタ（It's）" };
        var customerId = new Column
        {
            Name = "顧客ID",
            DataType = "integer",
            IsPrimaryKey = true,
            IsNullable = false,
            Description = "顧客の識別子",
        };
        customer.Columns.Add(customerId);
        customer.Columns.Add(
            new Column
            {
                Name = "氏名",
                DataType = "varchar(50)",
                IsNullable = false,
                Description = "氏名（フルネーム）",
            }
        );
        customer.Columns.Add(
            new Column
            {
                Name = "備考",
                DataType = "text",
                IsNullable = true,
            }
        );

        // 子1: orders（顧客への FK・ON DELETE CASCADE、単純 PK）
        var order = new Entity { TableName = "orders" };
        var orderId = new Column
        {
            Name = "id",
            DataType = "integer",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        var orderCustomerId = new Column
        {
            Name = "customer_id",
            DataType = "integer",
            IsNullable = false,
        };
        order.Columns.Add(orderId);
        order.Columns.Add(orderCustomerId);
        order.Columns.Add(
            new Column
            {
                Name = "amount",
                DataType = "numeric(10,2)",
                IsNullable = true,
            }
        );

        // 子2: profiles（顧客への FK・ON DELETE SET NULL、customer_id が一意制約 → 1対1）
        var profile = new Entity { TableName = "profiles" };
        var profileId = new Column
        {
            Name = "id",
            DataType = "integer",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        var profileCustomerId = new Column
        {
            Name = "customer_id",
            DataType = "integer",
            IsNullable = true,
        };
        profile.Columns.Add(profileId);
        profile.Columns.Add(profileCustomerId);

        var relOrder = new Relationship
        {
            SourceEntityId = customer.Id,
            TargetEntityId = order.Id,
            Type = RelationshipType.OneToMany,
            ColumnPairs = [new(customerId.Id, orderCustomerId.Id)],
            ConstraintName = "FK_orders_customer",
            OnDelete = ForeignKeyReferentialAction.Cascade,
            OnUpdate = ForeignKeyReferentialAction.NoAction,
        };

        var relProfile = new Relationship
        {
            SourceEntityId = customer.Id,
            TargetEntityId = profile.Id,
            Type = RelationshipType.OneToOne,
            ColumnPairs = [new(customerId.Id, profileCustomerId.Id)],
            ConstraintName = "FK_profiles_customer",
            OnDelete = ForeignKeyReferentialAction.SetNull,
            OnUpdate = ForeignKeyReferentialAction.NoAction,
        };

        var diagram = new ErDiagram
        {
            Entities = { customer, order, profile },
            Relationships = { relOrder, relProfile },
        };

        // 1対1 判定のため、profiles.customer_id に一意制約を追加する DDL を後付けする
        var ddl =
            new PostgreSqlDdlGenerator().Build(diagram)
            + "\nALTER TABLE \"profiles\" ADD CONSTRAINT \"UQ_profiles_customer\" UNIQUE (\"customer_id\");";

        // ---------- 実行 ----------
        await fixture.ExecuteAsync(ddl, Ct);

        // ---------- 取込 ----------
        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        // ---------- 検証: テーブル ----------
        result
            .Entities.Select(e => e.TableName)
            .Should()
            .BeEquivalentTo("顧客", "orders", "profiles");

        // 顧客テーブル: 列・型・NULL・PK
        var importedCustomer = result.Entities.Single(e => e.TableName == "顧客");
        importedCustomer
            .Columns.Select(c => (c.Name, c.DataType, c.IsNullable, c.IsPrimaryKey))
            .Should()
            .BeEquivalentTo(
                new[]
                {
                    ("顧客ID", "integer", false, true),
                    ("氏名", "varchar(50)", false, false),
                    ("備考", "text", true, false),
                }
            );

        // テーブル・列の説明が DDL → 実行 → 取込で往復一致する（シングルクォート込み）
        importedCustomer.Description.Should().Be("顧客マスタ（It's）");
        importedCustomer
            .Columns.Single(c => c.Name == "顧客ID")
            .Description.Should()
            .Be("顧客の識別子");
        importedCustomer
            .Columns.Single(c => c.Name == "氏名")
            .Description.Should()
            .Be("氏名（フルネーム）");

        // orders テーブル: numeric(10,2) の再現・FK 列フラグ
        var importedOrder = result.Entities.Single(e => e.TableName == "orders");
        importedOrder.Columns.Single(c => c.Name == "amount").DataType.Should().Be("numeric(10,2)");
        importedOrder.Columns.Single(c => c.Name == "customer_id").IsForeignKey.Should().BeTrue();
        importedOrder.Columns.Single(c => c.Name == "id").IsPrimaryKey.Should().BeTrue();

        // ---------- 検証: FK・参照アクション・多重度 ----------
        result.Relationships.Should().HaveCount(2);

        var orderRel = result.Relationships.Single(r => r.ConstraintName == "FK_orders_customer");
        orderRel.SourceEntityId.Should().Be(importedCustomer.Id);
        orderRel.TargetEntityId.Should().Be(importedOrder.Id);
        orderRel.Type.Should().Be(RelationshipType.OneToMany);
        orderRel.OnDelete.Should().Be(ForeignKeyReferentialAction.Cascade);
        orderRel.OnUpdate.Should().Be(ForeignKeyReferentialAction.NoAction);

        var importedProfile = result.Entities.Single(e => e.TableName == "profiles");
        var profileRel = result.Relationships.Single(r =>
            r.ConstraintName == "FK_profiles_customer"
        );
        profileRel.SourceEntityId.Should().Be(importedCustomer.Id);
        profileRel.TargetEntityId.Should().Be(importedProfile.Id);
        // customer_id が一意制約を持つため 1 対 1 と判定される
        profileRel.Type.Should().Be(RelationshipType.OneToOne);
        profileRel.OnDelete.Should().Be(ForeignKeyReferentialAction.SetNull);
    }

    /// <summary>
    /// 型網羅: パラメータ付きを含む代表型で列を作成→取込し、取り込んだ型文字列が
    /// <see cref="PostgreSqlTypeCatalog.TryParse"/> 可能かつ期待表記であることを検証する
    /// </summary>
    [Fact(
        DisplayName = "[Integration] A: 代表型を作成→取込し、型文字列が期待表記かつ TryParse 可能"
    )]
    public async Task TypeCoverage_ImportedTypeStringsAreParseable()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        // (列名, 作成する型, 取込で期待される型表記)。作成型と期待表記は正規化により一致しないものがある
        var cases = new (string Column, string CreateType, string Expected)[]
        {
            ("c_bool", "boolean", "boolean"),
            ("c_smallint", "smallint", "smallint"),
            ("c_int", "integer", "integer"),
            ("c_bigint", "bigint", "bigint"),
            ("c_numeric", "numeric(10,2)", "numeric(10,2)"),
            ("c_real", "real", "real"),
            ("c_double", "double precision", "double precision"),
            ("c_varchar", "varchar(50)", "varchar(50)"),
            ("c_text", "text", "text"),
            ("c_char", "char(10)", "char(10)"),
            ("c_bytea", "bytea", "bytea"),
            ("c_date", "date", "date"),
            // 時刻・タイムスタンプは PostgreSQL が既定精度 6 を付与するため time(6) 等で取り込まれる
            ("c_time", "time", "time(6)"),
            ("c_timestamp", "timestamp", "timestamp(6)"),
            ("c_timestamptz", "timestamptz", "timestamptz(6)"),
            ("c_uuid", "uuid", "uuid"),
            ("c_xml", "xml", "xml"),
            ("c_jsonb", "jsonb", "jsonb"),
        };

        var cols = string.Join(",\n", cases.Select(c => $"    \"{c.Column}\" {c.CreateType}"));
        await fixture.ExecuteAsync($"CREATE TABLE \"types_all\" (\n{cols}\n);", Ct);

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        var table = result.Entities.Single(e => e.TableName == "types_all");
        var catalog = new PostgreSqlTypeCatalog();

        foreach (var (columnName, _, expected) in cases)
        {
            var col = table.Columns.Single(c => c.Name == columnName);
            col.DataType.Should().Be(expected, $"列 {columnName} の取込型表記");
            catalog
                .TryParse(col.DataType, out _)
                .Should()
                .BeTrue($"取込型 '{col.DataType}'（列 {columnName}）は TryParse 可能であること");
        }
    }

    /// <summary>
    /// 拡張が所有するテーブル（PostGIS の <c>spatial_ref_sys</c> 等）が取込対象から除外されることを検証する
    /// </summary>
    [Fact(DisplayName = "[Integration] A: 拡張が所有するテーブルは取込から除外される")]
    public async Task Import_ExcludesExtensionOwnedTables()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        // ユーザーテーブルと、既定で入っている plpgsql 拡張のメンバーにしたテーブルを作る
        // （PostGIS の spatial_ref_sys 等と同じ pg_depend の deptype = 'e' の状態を再現する）
        await fixture.ExecuteAsync(
            """
            CREATE TABLE customer (id integer PRIMARY KEY);
            CREATE TABLE ext_owned (id integer PRIMARY KEY);
            ALTER EXTENSION plpgsql ADD TABLE ext_owned;
            """,
            Ct
        );

        try
        {
            await using var conn = await fixture.OpenConnectionAsync(Ct);
            var result = await new PostgreSqlSchemaImporter().ImportAsync(
                conn,
                tableSchema: null,
                Ct
            );

            result.Entities.Select(e => e.TableName).Should().BeEquivalentTo("customer");
        }
        finally
        {
            // 拡張メンバーのままだと後続テストの DROP SCHEMA public CASCADE が失敗するため所属を解除する
            await fixture.ExecuteAsync("ALTER EXTENSION plpgsql DROP TABLE ext_owned;", Ct);
        }
    }

    /// <summary>
    /// 名前付き単一列 UNIQUE と名前なし複合 UNIQUE を持つテーブルの DDL を生成・実行し、
    /// 取込んだ <see cref="Entity.UniqueConstraints"/> が制約名・構成列・宣言順まで一致することを検証する
    /// </summary>
    [Fact(DisplayName = "[Integration] A: UNIQUE 制約が DDL 生成→実行→取込で往復一致する")]
    public async Task UniqueConstraints_RoundTrip()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        var inventory = new Entity { TableName = "inventory" };
        var id = new Column
        {
            Name = "id",
            DataType = "integer",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        var sku = new Column
        {
            Name = "sku",
            DataType = "varchar(30)",
            IsNullable = false,
        };
        var warehouse = new Column
        {
            Name = "warehouse",
            DataType = "varchar(10)",
            IsNullable = false,
        };
        var slot = new Column
        {
            Name = "slot",
            DataType = "integer",
            IsNullable = false,
        };
        inventory.Columns.AddRange([id, sku, warehouse, slot]);

        // 名前付き単一列 UNIQUE
        inventory.UniqueConstraints.Add(
            new UniqueConstraint { Name = "UQ_inventory_sku", ColumnIds = [sku.Id] }
        );
        // 名前なし複合 UNIQUE（合成名 UQ_inventory_warehouse_slot で出力される）
        inventory.UniqueConstraints.Add(
            new UniqueConstraint { ColumnIds = [warehouse.Id, slot.Id] }
        );

        var diagram = new ErDiagram { Entities = { inventory } };

        await fixture.ExecuteAsync(new PostgreSqlDdlGenerator().Build(diagram), Ct);

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        var imported = result.Entities.Single(e => e.TableName == "inventory");
        var columnNamesById = imported.Columns.ToDictionary(c => c.Id, c => c.Name);

        imported.UniqueConstraints.Should().HaveCount(2);

        var named = imported.UniqueConstraints.Single(u => u.Name == "UQ_inventory_sku");
        named.ColumnIds.Select(cid => columnNamesById[cid]).Should().Equal("sku");

        var composite = imported.UniqueConstraints.Single(u =>
            u.Name == "UQ_inventory_warehouse_slot"
        );
        // 宣言順（warehouse → slot）が取込でも保たれる
        composite
            .ColumnIds.Select(cid => columnNamesById[cid])
            .Should()
            .Equal("warehouse", "slot");
    }

    /// <summary>
    /// 複合主キーの親と複合外部キーの子を実 DB へ流し、構成列ペアが宣言順のまま往復することを検証する
    /// </summary>
    /// <remarks>
    /// 意味モデルが列ペアの一覧で外部キーを表現するようになったため、複合外部キーも劣化せず往復する。
    /// </remarks>
    [Fact(DisplayName = "[Integration] A: 複合 FK が構成列ペアごと往復一致する")]
    public async Task CompositeForeignKey_RoundTrips()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        // 親: 複合主キー (a, b)
        var parent = new Entity { TableName = "composite_parent" };
        var parentA = new Column
        {
            Name = "a",
            DataType = "integer",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        var parentB = new Column
        {
            Name = "b",
            DataType = "integer",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        parent.Columns.AddRange([parentA, parentB]);

        // 子: 複合外部キー (a_ref, b_ref) → 親 (a, b)
        var child = new Entity { TableName = "composite_child" };
        var childId = new Column
        {
            Name = "id",
            DataType = "integer",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        var childA = new Column
        {
            Name = "a_ref",
            DataType = "integer",
            IsNullable = false,
        };
        var childB = new Column
        {
            Name = "b_ref",
            DataType = "integer",
            IsNullable = false,
        };
        child.Columns.AddRange([childId, childA, childB]);

        var rel = new Relationship
        {
            SourceEntityId = parent.Id,
            TargetEntityId = child.Id,
            Type = RelationshipType.OneToMany,
            ColumnPairs = [new(parentA.Id, childA.Id), new(parentB.Id, childB.Id)],
            ConstraintName = "FK_composite_child_composite_parent",
        };

        var diagram = new ErDiagram { Entities = { parent, child }, Relationships = { rel } };
        var ddl = new PostgreSqlDdlGenerator().Build(diagram);

        await fixture.ExecuteAsync(ddl, Ct);

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);
        var importedParent = result.Entities.Single(e => e.TableName == "composite_parent");
        var importedChild = result.Entities.Single(e => e.TableName == "composite_child");
        var parentColumnNames = importedParent.Columns.ToDictionary(c => c.Id, c => c.Name);
        var childColumnNames = importedChild.Columns.ToDictionary(c => c.Id, c => c.Name);

        // 複合外部キーは 1 本のリレーションとして取り込まれる（構成列ごとに分裂しない）
        var importedRel = result.Relationships.Should().ContainSingle().Which;
        importedRel.SourceEntityId.Should().Be(importedParent.Id);
        importedRel.TargetEntityId.Should().Be(importedChild.Id);
        // FK 列集合 (a_ref, b_ref) は子の主キー (id) と一致しないため 1 対多
        importedRel.Type.Should().Be(RelationshipType.OneToMany);

        // 構成列ペアは宣言順（a→a_ref, b→b_ref）のまま復元される
        importedRel
            .ColumnPairs.Select(p =>
                (parentColumnNames[p.SourceColumnId], childColumnNames[p.TargetColumnId])
            )
            .Should()
            .Equal(("a", "a_ref"), ("b", "b_ref"));

        // 構成列すべてに外部キーフラグが立つ
        importedChild.Columns.Single(c => c.Name == "a_ref").IsForeignKey.Should().BeTrue();
        importedChild.Columns.Single(c => c.Name == "b_ref").IsForeignKey.Should().BeTrue();
    }

    /// <summary>
    /// 実 DB のスキーマを取込み、その図から DDL を再生成して<b>再適用できる</b>こと、
    /// 再取込した結果が 1 回目と一致する（不動点である）ことを検証する
    /// </summary>
    /// <remarks>
    /// 「取り込めた」だけでは不十分で、持ち帰った型表記がその方言の DDL として通らなければ、
    /// その図は DDL 出力にも差分同期にも使えない（PostgreSQL の <c>numeric(10,2046)</c> のように
    /// 再適用すらできない表記が実在した）。ここでは QuickER が作ったのではない生 DDL を起点にする。
    /// </remarks>
    /// <remarks>
    /// 列宣言順と食い違う並びの複合主キー（<c>composite_key</c>）を含め、主キーの<b>列順</b>が
    /// 往復で保たれることも検証対象とする。
    /// </remarks>
    [Fact(
        DisplayName = "[Integration] A: 取込→DDL 再生成→再適用が成功し、再取込が 1 回目と一致する"
    )]
    public async Task ImportedSchema_RegeneratedDdl_CanBeReapplied()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        // 方言の癖のある型（負のスケール・ビット長・時間帯つき時刻・配列・区間）を含める
        const string SourceDdl = """
            CREATE TABLE "vendor" (
                "id" integer NOT NULL,
                "code" varchar(20) NOT NULL,
                CONSTRAINT "PK_vendor" PRIMARY KEY ("id"),
                CONSTRAINT "UQ_vendor_code" UNIQUE ("code")
            );
            CREATE TABLE "measurement" (
                "id" integer NOT NULL,
                "vendor_id" integer NULL,
                "rounded" numeric(10,-2) NULL,
                "exact_v" numeric(12,4) NULL,
                "plain" numeric(9,0) NULL,
                "flags" bit(8) NULL,
                "varflags" bit varying(16) NULL,
                "taken_at" timestamp(3) NULL,
                "taken_at_tz" timestamptz(3) NULL,
                "clock" time(3) with time zone NULL,
                "span" interval day to second(3) NULL,
                "tags" varchar(20)[] NULL,
                "counts" integer[] NULL,
                "note" text NULL,
                CONSTRAINT "PK_measurement" PRIMARY KEY ("id"),
                CONSTRAINT "FK_measurement_vendor" FOREIGN KEY ("vendor_id")
                    REFERENCES "vendor" ("id") ON DELETE SET NULL
            );
            CREATE TABLE "composite_key" (
                "region_code" varchar(10) NOT NULL,
                "tenant_id" integer NOT NULL,
                "label" varchar(50) NULL,
                CONSTRAINT "PK_composite_key" PRIMARY KEY ("tenant_id", "region_code")
            );
            COMMENT ON TABLE "measurement" IS 'raw measurements';
            COMMENT ON COLUMN "measurement"."rounded" IS 'rounded to hundreds';
            """;

        await fixture.ExecuteAsync(SourceDdl, Ct);

        List<Entity> firstEntities;
        List<Relationship> firstRelationships;

        await using (var conn = await fixture.OpenConnectionAsync(Ct))
        {
            var imported = await new PostgreSqlSchemaImporter().ImportAsync(
                conn,
                tableSchema: null,
                Ct
            );
            firstEntities = imported.Entities.ToList();
            firstRelationships = imported.Relationships.ToList();
        }

        // 列宣言順（region_code, tenant_id）と食い違う主キーの並びが取込で保たれること
        SchemaReapplyAssertions.ShouldHavePrimaryKeyOrder(
            firstEntities,
            "composite_key",
            "tenant_id",
            "region_code"
        );

        var regenerated = new PostgreSqlDdlGenerator().Build(
            new ErDiagram { Entities = firstEntities, Relationships = firstRelationships }
        );

        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(regenerated, Ct);

        await using var reconn = await fixture.OpenConnectionAsync(Ct);
        var second = await new PostgreSqlSchemaImporter().ImportAsync(
            reconn,
            tableSchema: null,
            Ct
        );

        SchemaReapplyAssertions.ShouldRoundTrip(
            firstEntities,
            firstRelationships,
            second.Entities,
            second.Relationships
        );
    }

    /// <summary>図のスキーマの名前を持つ図の DDL を、既定のスキーマに同じ名前の表がある DB へ流して取り込む</summary>
    [Theory(
        DisplayName = "[Integration] A: 図のスキーマの名前を持つ図の DDL は、そのスキーマに作り、既定のスキーマの同じ名前の表に触らない"
    )]
    [MemberData(
        nameof(TableSchemaDdlRoundTrip.TableSchemas),
        MemberType = typeof(TableSchemaDdlRoundTrip)
    )]
    public async Task TableSchema_RoundTrips(string tableSchema)
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        var quoted = PgIdentifier.QuoteSimple(tableSchema);

        try
        {
            foreach (
                var statement in new[]
                {
                    "CREATE TABLE p (z integer);",
                    "CREATE TABLE c (z integer);",
                    $"CREATE SCHEMA {quoted};",
                }
            )
            {
                await fixture.ExecuteAsync(statement, Ct);
            }

            await fixture.ExecuteAsync(
                new PostgreSqlDdlGenerator().Build(
                    TableSchemaDdlRoundTrip.Diagram(DialectNames.PostgreSql, tableSchema)
                ),
                Ct
            );

            await using var conn = await fixture.OpenConnectionAsync(Ct);
            var importer = new PostgreSqlSchemaImporter();
            TableSchemaDdlRoundTrip.ShouldRoundTrip(
                DialectNames.PostgreSql,
                await importer.ImportAsync(conn, tableSchema, Ct),
                await importer.ImportAsync(conn, tableSchema: null, Ct)
            );
        }
        finally
        {
            await fixture.ExecuteAsync(
                $"DROP SCHEMA IF EXISTS {quoted} CASCADE;",
                CancellationToken.None
            );
        }
    }
}
