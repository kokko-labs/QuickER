using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider.SqlServer;
using QuickER.Tests.Integration;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>
/// A: <see cref="SqlServerDdlGenerator"/> が生成した DDL を実 SQL Server に流し、
/// <see cref="SqlServerSchemaImporter"/> で取り込んだ結果が元の図と一致することを検証する統合テスト
/// </summary>
/// <remarks>
/// テーブル・列の説明が拡張プロパティ <c>MS_Description</c> として DDL に乗り、取込で往復一致することを重点的に確認する。
/// </remarks>
[Trait("Category", "Integration")]
[Collection(SqlServerContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class SqlServerDdlRoundTripIntegrationTests(SqlServerContainerFixture fixture)
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>
    /// 3 テーブル（FK 2 本[Cascade / SetNull]・NULL 混在・日本語名 1 組・テーブル/列の説明つき）の DDL を生成・実行し、
    /// 取込結果がテーブル / 列 / 型 / NULL / PK / FK / 参照アクション / 1対多・1対1 判定・説明まで一致することを検証する
    /// </summary>
    [Fact(
        DisplayName = "[Integration] A: DDL 生成→実行→取込で図が往復一致する（FK・日本語・NULL混在・説明）"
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
            DataType = "int",
            IsPrimaryKey = true,
            IsNullable = false,
            Description = "顧客の識別子",
        };
        customer.Columns.Add(customerId);
        customer.Columns.Add(
            new Column
            {
                Name = "氏名",
                DataType = "nvarchar(50)",
                IsNullable = false,
                Description = "氏名（フルネーム）",
            }
        );
        customer.Columns.Add(
            new Column
            {
                Name = "備考",
                DataType = "nvarchar(max)",
                IsNullable = true,
            }
        );

        // 子1: orders（顧客への FK・ON DELETE CASCADE、単純 PK）
        var order = new Entity { TableName = "orders" };
        var orderId = new Column
        {
            Name = "id",
            DataType = "int",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        var orderCustomerId = new Column
        {
            Name = "customer_id",
            DataType = "int",
            IsNullable = false,
        };
        order.Columns.Add(orderId);
        order.Columns.Add(orderCustomerId);
        order.Columns.Add(
            new Column
            {
                Name = "amount",
                DataType = "decimal(10,2)",
                IsNullable = true,
            }
        );

        // 子2: profiles（顧客への FK・ON DELETE SET NULL、customer_id が一意制約 → 1対1）
        var profile = new Entity { TableName = "profiles" };
        var profileId = new Column
        {
            Name = "id",
            DataType = "int",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        var profileCustomerId = new Column
        {
            Name = "customer_id",
            DataType = "int",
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
            new SqlServerDdlGenerator().Build(diagram)
            + "\nALTER TABLE [profiles] ADD CONSTRAINT [UQ_profiles_customer] UNIQUE ([customer_id]);";

        // ---------- 実行 ----------
        await fixture.ExecuteAsync(ddl, Ct);

        // ---------- 取込 ----------
        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new SqlServerSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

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
                    ("顧客ID", "int", false, true),
                    ("氏名", "nvarchar(50)", false, false),
                    ("備考", "nvarchar(max)", true, false),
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

        // orders テーブル: decimal(10,2) の再現・FK 列フラグ
        var importedOrder = result.Entities.Single(e => e.TableName == "orders");
        importedOrder.Columns.Single(c => c.Name == "amount").DataType.Should().Be("decimal(10,2)");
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
    /// SSMS のダイアグラム機能等が作るツール用テーブル（拡張プロパティ
    /// <c>microsoft_database_tools_support</c> 付き）が取込対象から除外されることを検証する
    /// </summary>
    [Fact(DisplayName = "[Integration] A: sysdiagrams 等のツール用テーブルは取込から除外される")]
    public async Task Import_ExcludesDatabaseToolsSupportTables()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        // ユーザーテーブル 1 つと、実物の sysdiagrams と同じ構造・同じ拡張プロパティを持つテーブルを作る
        // （SSMS はこの拡張プロパティでオブジェクトエクスプローラーの表示からも除外している）
        const string ddl = """
            CREATE TABLE [dbo].[Customer] (
                [Id] int NOT NULL PRIMARY KEY,
                [Name] nvarchar(50) NOT NULL
            );

            CREATE TABLE [dbo].[sysdiagrams] (
                [name] sysname NOT NULL,
                [principal_id] int NOT NULL,
                [diagram_id] int IDENTITY(1,1) NOT NULL PRIMARY KEY,
                [version] int NULL,
                [definition] varbinary(max) NULL
            );

            EXEC sys.sp_addextendedproperty
                @name = N'microsoft_database_tools_support', @value = 1,
                @level0type = N'SCHEMA', @level0name = N'dbo',
                @level1type = N'TABLE',  @level1name = N'sysdiagrams';
            """;

        await fixture.ExecuteAsync(ddl, Ct);

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new SqlServerSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        result.Entities.Select(e => e.TableName).Should().BeEquivalentTo("Customer");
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
            DataType = "int",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        var sku = new Column
        {
            Name = "sku",
            DataType = "nvarchar(30)",
            IsNullable = false,
        };
        var warehouse = new Column
        {
            Name = "warehouse",
            DataType = "nvarchar(10)",
            IsNullable = false,
        };
        var slot = new Column
        {
            Name = "slot",
            DataType = "int",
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

        await fixture.ApplyDdlAsync(diagram, Ct);

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new SqlServerSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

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
            DataType = "int",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        var parentB = new Column
        {
            Name = "b",
            DataType = "int",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        parent.Columns.AddRange([parentA, parentB]);

        // 子: 複合外部キー (a_ref, b_ref) → 親 (a, b)
        var child = new Entity { TableName = "composite_child" };
        var childId = new Column
        {
            Name = "id",
            DataType = "int",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        var childA = new Column
        {
            Name = "a_ref",
            DataType = "int",
            IsNullable = false,
        };
        var childB = new Column
        {
            Name = "b_ref",
            DataType = "int",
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
        await fixture.ApplyDdlAsync(diagram, Ct);

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new SqlServerSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);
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

        // 方言の癖のある型（max 長・小数秒精度つき日時・非 Unicode 文字列）を含める
        const string SourceDdl = """
            CREATE TABLE [dbo].[vendor] (
                [id] int NOT NULL,
                [code] nvarchar(20) NOT NULL,
                CONSTRAINT [PK_vendor] PRIMARY KEY ([id]),
                CONSTRAINT [UQ_vendor_code] UNIQUE ([code])
            );
            CREATE TABLE [dbo].[measurement] (
                [id] int NOT NULL,
                [vendor_id] int NULL,
                [exact_v] decimal(12,4) NULL,
                [plain] decimal(9,0) NULL,
                [payload] varbinary(max) NULL,
                [fixed_payload] binary(16) NULL,
                [ansi_note] varchar(100) NULL,
                [note] nvarchar(max) NULL,
                [taken_at] datetime2(3) NULL,
                [taken_at_tz] datetimeoffset(3) NULL,
                [clock] time(3) NULL,
                [stamp] datetime2 NULL,
                [stamp7] datetime2(7) NULL,
                [clock0] time(0) NULL,
                CONSTRAINT [PK_measurement] PRIMARY KEY ([id]),
                CONSTRAINT [FK_measurement_vendor] FOREIGN KEY ([vendor_id])
                    REFERENCES [dbo].[vendor] ([id]) ON DELETE SET NULL
            );
            CREATE TABLE [dbo].[composite_key] (
                [region_code] nvarchar(10) NOT NULL,
                [tenant_id] int NOT NULL,
                [label] nvarchar(50) NULL,
                CONSTRAINT [PK_composite_key] PRIMARY KEY ([tenant_id], [region_code])
            );
            """;

        await fixture.ExecuteAsync(SourceDdl, Ct);

        List<Entity> firstEntities;
        List<Relationship> firstRelationships;

        await using (var conn = await fixture.OpenConnectionAsync(Ct))
        {
            var imported = await new SqlServerSchemaImporter().ImportAsync(
                conn,
                tableSchema: null,
                Ct
            );
            firstEntities = imported.Entities.ToList();
            firstRelationships = imported.Relationships.ToList();
        }

        // 型の表記は起点 DDL の宣言どおりに取り込まれること（不動点の表明だけでは、取込が精度を落としても
        // 1 回目と 2 回目がそろって落ちた表記になり一致してしまう＝datetime2(3) が datetime2 になっても通る）
        SchemaReapplyAssertions.ShouldHaveColumnTypes(
            firstEntities,
            "measurement",
            ("exact_v", "decimal(12,4)"),
            ("plain", "decimal(9)"),
            ("taken_at", "datetime2(3)"),
            ("taken_at_tz", "datetimeoffset(3)"),
            ("clock", "time(3)"),
            ("stamp", "datetime2"),
            ("stamp7", "datetime2"),
            ("clock0", "time(0)")
        );

        // 列宣言順（region_code, tenant_id）と食い違う主キーの並びが取込で保たれること
        SchemaReapplyAssertions.ShouldHavePrimaryKeyOrder(
            firstEntities,
            "composite_key",
            "tenant_id",
            "region_code"
        );

        var regenerated = new SqlServerDdlGenerator().Build(
            new ErDiagram { Entities = firstEntities, Relationships = firstRelationships }
        );

        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(regenerated, Ct);

        await using var reconn = await fixture.OpenConnectionAsync(Ct);
        var second = await new SqlServerSchemaImporter().ImportAsync(reconn, tableSchema: null, Ct);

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
        var quoted = SqlIdentifier.BracketSimple(tableSchema);

        try
        {
            foreach (
                var statement in new[]
                {
                    "CREATE TABLE p (z int);",
                    "CREATE TABLE c (z int);",
                    $"CREATE SCHEMA {quoted};",
                }
            )
            {
                await fixture.ExecuteAsync(statement, Ct);
            }

            await fixture.ExecuteAsync(
                new SqlServerDdlGenerator().Build(
                    TableSchemaDdlRoundTrip.Diagram(DialectNames.SqlServer, tableSchema)
                ),
                Ct
            );

            await using var conn = await fixture.OpenConnectionAsync(Ct);
            var importer = new SqlServerSchemaImporter();
            TableSchemaDdlRoundTrip.ShouldRoundTrip(
                DialectNames.SqlServer,
                await importer.ImportAsync(conn, tableSchema, Ct),
                await importer.ImportAsync(conn, tableSchema: null, Ct)
            );
        }
        finally
        {
            foreach (
                var statement in new[]
                {
                    $"DROP TABLE IF EXISTS {quoted}.c;",
                    $"DROP TABLE IF EXISTS {quoted}.p;",
                    $"DROP SCHEMA IF EXISTS {quoted};",
                }
            )
            {
                await fixture.ExecuteAsync(statement, CancellationToken.None);
            }
        }
    }
}
