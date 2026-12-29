using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Oracle;
using QuickER.Tests.Integration;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>
/// A: <see cref="OracleDdlGenerator"/> が生成した DDL を実 Oracle に流し、
/// <see cref="OracleSchemaImporter"/> で取り込んだ結果が元の図と一致することを検証する統合テスト
/// </summary>
[Trait("Category", "Integration")]
[Collection(OracleContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class OracleDdlRoundTripIntegrationTests(OracleContainerFixture fixture)
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>
    /// 3 テーブル（複合 PK 1・FK 2 本[Cascade / SetNull]・NULL 混在・日本語名 1 組）の DDL を生成・実行し、
    /// 取込結果がテーブル / 列 / 型 / NULL / PK / FK / 参照アクション / 1対多・1対1 判定まで一致することを検証する
    /// </summary>
    /// <remarks>Oracle は ON UPDATE をサポートしないため検証対象外とする（OnUpdate は常に NoAction で取り込まれる）。</remarks>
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
            DataType = "NUMBER(10)",
            IsPrimaryKey = true,
            IsNullable = false,
            Description = "顧客の識別子",
        };
        customer.Columns.Add(customerId);
        customer.Columns.Add(
            new Column
            {
                Name = "氏名",
                DataType = "VARCHAR2(50)",
                IsNullable = false,
                Description = "氏名（フルネーム）",
            }
        );
        customer.Columns.Add(
            new Column
            {
                Name = "備考",
                DataType = "CLOB",
                IsNullable = true,
            }
        );

        // 子1: orders（顧客への FK・ON DELETE CASCADE、単純 PK）
        var order = new Entity { TableName = "orders" };
        var orderId = new Column
        {
            Name = "id",
            DataType = "NUMBER(10)",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        var orderCustomerId = new Column
        {
            Name = "customer_id",
            DataType = "NUMBER(10)",
            IsNullable = false,
        };
        order.Columns.Add(orderId);
        order.Columns.Add(orderCustomerId);
        order.Columns.Add(
            new Column
            {
                Name = "amount",
                DataType = "NUMBER(10,2)",
                IsNullable = true,
            }
        );

        // 子2: profiles（顧客への FK・ON DELETE SET NULL、customer_id が一意制約 → 1対1）
        var profile = new Entity { TableName = "profiles" };
        var profileId = new Column
        {
            Name = "id",
            DataType = "NUMBER(10)",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        var profileCustomerId = new Column
        {
            Name = "customer_id",
            DataType = "NUMBER(10)",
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
            new OracleDdlGenerator().Build(diagram)
            + "\nALTER TABLE \"profiles\" ADD CONSTRAINT \"UQ_profiles_customer\" UNIQUE (\"customer_id\");";

        // ---------- 実行 ----------
        await fixture.ExecuteAsync(ddl, Ct);

        // ---------- 取込 ----------
        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new OracleSchemaImporter().ImportAsync(conn, Ct);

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
                    ("顧客ID", "NUMBER(10)", false, true),
                    ("氏名", "VARCHAR2(50)", false, false),
                    ("備考", "CLOB", true, false),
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

        // orders テーブル: NUMBER(10,2) の再現・FK 列フラグ
        var importedOrder = result.Entities.Single(e => e.TableName == "orders");
        importedOrder.Columns.Single(c => c.Name == "amount").DataType.Should().Be("NUMBER(10,2)");
        importedOrder.Columns.Single(c => c.Name == "customer_id").IsForeignKey.Should().BeTrue();
        importedOrder.Columns.Single(c => c.Name == "id").IsPrimaryKey.Should().BeTrue();

        // ---------- 検証: FK・参照アクション・多重度 ----------
        result.Relationships.Should().HaveCount(2);

        var orderRel = result.Relationships.Single(r => r.ConstraintName == "FK_orders_customer");
        orderRel.SourceEntityId.Should().Be(importedCustomer.Id);
        orderRel.TargetEntityId.Should().Be(importedOrder.Id);
        orderRel.Type.Should().Be(RelationshipType.OneToMany);
        orderRel.OnDelete.Should().Be(ForeignKeyReferentialAction.Cascade);
        // Oracle は ON UPDATE をサポートしないため常に NoAction で取り込まれる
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
    /// 型網羅: <see cref="OracleDataTypes"/> の代表型で列を作成→取込し、取り込んだ型文字列が
    /// <see cref="OracleTypeCatalog.TryParse"/> 可能かつ期待表記であることを検証する
    /// </summary>
    /// <remarks>
    /// TIMESTAMP は Oracle の既定精度 6 が付与されるため <c>TIMESTAMP(6)</c> 等で取り込まれる。
    /// </remarks>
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
            ("c_number1", "NUMBER(1)", "NUMBER(1)"),
            ("c_number5", "NUMBER(5)", "NUMBER(5)"),
            ("c_number10", "NUMBER(10)", "NUMBER(10)"),
            ("c_number19", "NUMBER(19)", "NUMBER(19)"),
            ("c_numeric", "NUMBER(10,2)", "NUMBER(10,2)"),
            ("c_bfloat", "BINARY_FLOAT", "BINARY_FLOAT"),
            ("c_bdouble", "BINARY_DOUBLE", "BINARY_DOUBLE"),
            ("c_nvarchar2", "NVARCHAR2(50)", "NVARCHAR2(50)"),
            ("c_varchar2", "VARCHAR2(50)", "VARCHAR2(50)"),
            ("c_nchar", "NCHAR(10)", "NCHAR(10)"),
            ("c_char", "CHAR(10)", "CHAR(10)"),
            ("c_nclob", "NCLOB", "NCLOB"),
            ("c_clob", "CLOB", "CLOB"),
            ("c_raw", "RAW(16)", "RAW(16)"),
            ("c_blob", "BLOB", "BLOB"),
            ("c_date", "DATE", "DATE"),
            // TIMESTAMP は Oracle が既定精度 6 を付与するため TIMESTAMP(6) 等で取り込まれる
            ("c_timestamp", "TIMESTAMP", "TIMESTAMP(6)"),
            ("c_timestamptz", "TIMESTAMP WITH TIME ZONE", "TIMESTAMP(6) WITH TIME ZONE"),
            ("c_xml", "XMLTYPE", "XMLTYPE"),
        };

        var cols = string.Join(",\n", cases.Select(c => $"    \"{c.Column}\" {c.CreateType}"));
        await fixture.ExecuteAsync($"CREATE TABLE \"types_all\" (\n{cols}\n);", Ct);

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new OracleSchemaImporter().ImportAsync(conn, Ct);

        var table = result.Entities.Single(e => e.TableName == "types_all");
        var catalog = new OracleTypeCatalog();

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
    /// DROP したテーブルがごみ箱（リサイクルビン）に残す <c>BIN$...</c> テーブルが
    /// 取込対象から除外されることを検証する
    /// </summary>
    [Fact(DisplayName = "[Integration] A: ごみ箱（BIN$）のテーブルは取込から除外される")]
    public async Task Import_ExcludesRecycleBinTables()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        // ユーザーテーブル 1 つと、DROP でごみ箱行きになるテーブルを作る
        // （PURGE なしの DROP は BIN$ 名（dropped = 'YES'）で user_tables に残る）
        await fixture.ExecuteAsync(
            """
            CREATE TABLE "CUSTOMER" ("ID" NUMBER(10) NOT NULL PRIMARY KEY);
            CREATE TABLE "TRASH" ("ID" NUMBER(10));
            DROP TABLE "TRASH";
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new OracleSchemaImporter().ImportAsync(conn, Ct);

        result.Entities.Select(e => e.TableName).Should().BeEquivalentTo("CUSTOMER");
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
            DataType = "NUMBER(10)",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        var sku = new Column
        {
            Name = "sku",
            DataType = "VARCHAR2(30)",
            IsNullable = false,
        };
        var warehouse = new Column
        {
            Name = "warehouse",
            DataType = "VARCHAR2(10)",
            IsNullable = false,
        };
        var slot = new Column
        {
            Name = "slot",
            DataType = "NUMBER(10)",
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

        await fixture.ExecuteAsync(new OracleDdlGenerator().Build(diagram), Ct);

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new OracleSchemaImporter().ImportAsync(conn, Ct);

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
    /// 主キーと同じ列集合の一意制約を持つ表を、DDL と同期の表の追加の両方で実 DB へ流し、その一意制約を省いて
    /// 適用できること（以前は ORA-02261 で失敗した）と、主キーと違う列集合の一意制約は残ることを検証する
    /// </summary>
    [Fact(
        DisplayName = "[Integration] A: 主キーと同じ列集合の一意制約は DDL・同期とも省かれて適用できる"
    )]
    public async Task UniqueConstraintOnPrimaryKey_IsOmittedAndApplies()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        static Entity Table(string name)
        {
            var entity = new Entity { TableName = name };
            var id = new Column
            {
                Name = "id",
                DataType = "NUMBER(10)",
                IsPrimaryKey = true,
                IsNullable = false,
            };
            var code = new Column
            {
                Name = "code",
                DataType = "NUMBER(10)",
                IsNullable = false,
            };
            entity.Columns.AddRange([id, code]);
            entity.UniqueConstraints.Add(
                new UniqueConstraint { Name = $"UQ_{name}_id", ColumnIds = [id.Id] }
            );
            entity.UniqueConstraints.Add(
                new UniqueConstraint { Name = $"UQ_{name}_code", ColumnIds = [code.Id] }
            );
            return entity;
        }

        await fixture.ExecuteAsync(
            new OracleDdlGenerator().Build(new ErDiagram { Entities = { Table("uqpk_ddl") } }),
            Ct
        );

        var provider = new OracleProvider();
        var synced = Table("uqpk_sync");
        var script = provider.SyncScriptBuilder.Build(
            new SyncPlanner().BuildPlan(
                [
                    new SchemaDiffItem
                    {
                        Kind = SchemaDiffKind.AddTable,
                        TableName = synced.TableName,
                        Entity = synced,
                        IsSelected = true,
                    },
                ],
                provider.GetSyncCapabilities(null),
                new SyncPlanContext()
            )
        );
        var result = await provider.SyncExecutor.ExecuteAsync(
            fixture.ToDbConnectionSettings(),
            script,
            Ct
        );
        result.Committed.Should().BeTrue($"{result.Error}{System.Environment.NewLine}{script}");

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var imported = await new OracleSchemaImporter().ImportAsync(conn, Ct);

        foreach (var name in new[] { "uqpk_ddl", "uqpk_sync" })
        {
            var table = imported.Entities.Single(e => e.TableName == name);
            table
                .UniqueConstraints.Should()
                .ContainSingle()
                .Which.Name.Should()
                .Be($"UQ_{name}_code");
        }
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
            DataType = "NUMBER(10)",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        var parentB = new Column
        {
            Name = "b",
            DataType = "NUMBER(10)",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        parent.Columns.AddRange([parentA, parentB]);

        // 子: 複合外部キー (a_ref, b_ref) → 親 (a, b)
        var child = new Entity { TableName = "composite_child" };
        var childId = new Column
        {
            Name = "id",
            DataType = "NUMBER(10)",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        var childA = new Column
        {
            Name = "a_ref",
            DataType = "NUMBER(10)",
            IsNullable = false,
        };
        var childB = new Column
        {
            Name = "b_ref",
            DataType = "NUMBER(10)",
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
        var ddl = new OracleDdlGenerator().Build(diagram);

        await fixture.ExecuteAsync(ddl, Ct);

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new OracleSchemaImporter().ImportAsync(conn, Ct);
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
    /// 列宣言順と食い違う並びの複合主キー（<c>COMPOSITE_KEY</c>）を含め、主キーの<b>列順</b>が
    /// 往復で保たれることも検証対象とする。
    /// </remarks>
    [Fact(
        DisplayName = "[Integration] A: 取込→DDL 再生成→再適用が成功し、再取込が 1 回目と一致する"
    )]
    public async Task ImportedSchema_RegeneratedDdl_CanBeReapplied()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        // 方言の癖のある型（負のスケール・長さの単位語・時間帯つきタイムスタンプ）を含める
        const string SourceDdl = """
            CREATE TABLE "VENDOR" (
                "ID" NUMBER(10) NOT NULL,
                "CODE" VARCHAR2(20) NOT NULL,
                CONSTRAINT "PK_VENDOR" PRIMARY KEY ("ID"),
                CONSTRAINT "UQ_VENDOR_CODE" UNIQUE ("CODE")
            );
            CREATE TABLE "MEASUREMENT" (
                "ID" NUMBER(10) NOT NULL,
                "VENDOR_ID" NUMBER(10) NULL,
                "ROUNDED" NUMBER(10,-2) NULL,
                "EXACT_V" NUMBER(12,4) NULL,
                "PLAIN" NUMBER(9,0) NULL,
                "NAME_CHARS" VARCHAR2(50 CHAR) NULL,
                "NAME_BYTES" VARCHAR2(50) NULL,
                "FIXED_CHARS" CHAR(10 CHAR) NULL,
                "TAKEN_AT" TIMESTAMP(3) NULL,
                "TAKEN_AT_TZ" TIMESTAMP(6) WITH TIME ZONE NULL,
                "PAYLOAD" RAW(16) NULL,
                "NOTE" CLOB NULL,
                CONSTRAINT "PK_MEASUREMENT" PRIMARY KEY ("ID"),
                CONSTRAINT "FK_MEASUREMENT_VENDOR" FOREIGN KEY ("VENDOR_ID")
                    REFERENCES "VENDOR" ("ID") ON DELETE SET NULL
            );
            CREATE TABLE "COMPOSITE_KEY" (
                "REGION_CODE" VARCHAR2(10) NOT NULL,
                "TENANT_ID" NUMBER(10) NOT NULL,
                "LABEL" VARCHAR2(50) NULL,
                CONSTRAINT "PK_COMPOSITE_KEY" PRIMARY KEY ("TENANT_ID", "REGION_CODE")
            );
            COMMENT ON TABLE "MEASUREMENT" IS 'raw measurements';
            COMMENT ON COLUMN "MEASUREMENT"."ROUNDED" IS 'rounded to hundreds';
            """;

        await fixture.ExecuteAsync(SourceDdl, Ct);

        List<Entity> firstEntities;
        List<Relationship> firstRelationships;

        await using (var conn = await fixture.OpenConnectionAsync(Ct))
        {
            var imported = await new OracleSchemaImporter().ImportAsync(conn, Ct);
            firstEntities = imported.Entities.ToList();
            firstRelationships = imported.Relationships.ToList();
        }

        // 列宣言順（REGION_CODE, TENANT_ID）と食い違う主キーの並びが取込で保たれること
        SchemaReapplyAssertions.ShouldHavePrimaryKeyOrder(
            firstEntities,
            "COMPOSITE_KEY",
            "TENANT_ID",
            "REGION_CODE"
        );

        var regenerated = new OracleDdlGenerator().Build(
            new ErDiagram { Entities = firstEntities, Relationships = firstRelationships }
        );

        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(regenerated, Ct);

        await using var reconn = await fixture.OpenConnectionAsync(Ct);
        var second = await new OracleSchemaImporter().ImportAsync(reconn, Ct);

        SchemaReapplyAssertions.ShouldRoundTrip(
            firstEntities,
            firstRelationships,
            second.Entities,
            second.Relationships
        );
    }
}
