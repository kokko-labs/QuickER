using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using QuickER.Provider;
using QuickER.Provider.SqlServer;
using QuickER.Tests.Integration;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>SQL Server の取込忠実性（テーブル名の大文字小文字衝突）の統合テスト</summary>
[Trait("Category", "Integration")]
[Collection(SqlServerContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class SqlServerImportFidelityIntegrationTests(SqlServerContainerFixture fixture)
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>
    /// 大文字小文字だけが違う同名テーブルを、列を混ぜずに片方だけ取り込み、警告として報告することを検証する
    /// </summary>
    /// <remarks>
    /// フィクスチャの既定データベースは大文字小文字を区別しない照合順序（<c>SQL_Latin1_General_CP1_CI_AS</c>）
    /// のため <c>Dup</c> と <c>dup</c> は同名テーブルとして共存できない。ここでは大文字小文字を区別する照合順序
    /// （<c>Latin1_General_100_CS_AS</c>）の専用データベースを作り、その中で共存させて再現する。
    /// テストの後始末として、作成したデータベースは必ず削除する（他テストへ影響を残さない）。
    /// </remarks>
    [Fact(
        DisplayName = "[Integration] A: 大文字小文字だけ違う同名テーブルは列を混ぜず片方を捨てて報告する"
    )]
    public async Task Import_TableNamesDifferingOnlyInCase_KeepsOneAndWarns()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        const string dbName = "quicker_case_sensitive_test";
        var caseSensitiveConnectionString = new SqlConnectionStringBuilder(fixture.ConnectionString)
        {
            InitialCatalog = dbName,
        }.ConnectionString;

        try
        {
            // 既定データベース（master）上で、大文字小文字を区別する照合順序の専用 DB を作る
            await fixture.ExecuteAsync(
                $"""
                IF DB_ID(N'{dbName}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{dbName}];
                END
                """,
                Ct
            );
            await fixture.CreateDatabaseAsync(dbName, "Latin1_General_100_CS_AS", Ct);

            await using (var setupConn = new SqlConnection(caseSensitiveConnectionString))
            {
                await setupConn.OpenAsync(Ct);
                await using var cmd = setupConn.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE [Dup] (
                        a int NOT NULL PRIMARY KEY,
                        code nvarchar(20) NULL,
                        CONSTRAINT UQ_Dup_code UNIQUE (code)
                    );
                    CREATE TABLE [dup] (
                        b nvarchar(20) NULL
                    );
                    CREATE TABLE [Child] (
                        id int NOT NULL PRIMARY KEY,
                        dup_ref int NULL,
                        CONSTRAINT FK_Child_Dup FOREIGN KEY (dup_ref) REFERENCES [Dup] (a)
                    );
                    EXEC sys.sp_addextendedproperty
                        @name = N'MS_Description',
                        @value = N'Winning duplicate table',
                        @level0type = N'SCHEMA', @level0name = N'dbo',
                        @level1type = N'TABLE', @level1name = N'Dup';
                    """;
                await cmd.ExecuteNonQueryAsync(Ct);
            }

            await using var conn = new SqlConnection(caseSensitiveConnectionString);
            await conn.OpenAsync(Ct);
            var result = await new SqlServerSchemaImporter().ImportAsync(
                conn,
                tableSchema: null,
                Ct
            );

            // "dup" は 1 エンティティへ潰れず、生存は BIN2 昇順で先に来る "Dup"（'D' < 'd'）
            result.Entities.Select(e => e.TableName).Should().BeEquivalentTo("Dup", "Child");

            var dupEntity = result.Entities.Single(e => e.TableName == "Dup");
            dupEntity
                .Columns.Select(c => c.Name)
                .Should()
                .BeEquivalentTo(
                    ["a", "code"],
                    "両テーブルの列が 1 エンティティへ混ざってはいけない"
                );
            dupEntity.Description.Should().Be("Winning duplicate table");
            dupEntity.Columns.Single(c => c.Name == "a").IsPrimaryKey.Should().BeTrue();
            dupEntity
                .UniqueConstraints.Should()
                .ContainSingle("UNIQUE 制約は生存側にのみ正しく付く");

            var childEntity = result.Entities.Single(e => e.TableName == "Child");
            var relationship = result.Relationships.Should().ContainSingle().Subject;
            relationship.SourceEntityId.Should().Be(dupEntity.Id, "参照先（PK 側）が起点");
            relationship.TargetEntityId.Should().Be(childEntity.Id, "FK 保有テーブルが終点");

            var warning = result.Warnings.Should().ContainSingle().Subject;
            warning.Kind.Should().Be(SchemaImportWarningKind.TableNameCollision);
            warning.Subject.Should().Be("dup");
            warning.Detail.Should().Be("Dup");
        }
        finally
        {
            // 作成した専用 DB は必ず削除し、他テストへ影響を残さない
            await fixture.ExecuteAsync(
                $"""
                IF DB_ID(N'{dbName}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{dbName}];
                END
                """,
                Ct
            );
        }
    }

    /// <summary>
    /// 大文字小文字だけ違う列名の衝突で捨てた列の一意制約と外部キーが、採用した列へ付け替わらないことを検証する
    /// （主キーと説明と同じく、一意制約・外部キーの構成列も綴りまで一致で引き当てる）
    /// </summary>
    /// <remarks>列名を共存させるため、大文字小文字を区別する照合順序の専用データベースを作る（上のテストと同じ）。</remarks>
    [Fact(
        DisplayName = "[Integration] SQL Server: 衝突で捨てた列の一意制約・外部キーは、採用した列へ付け替わらない"
    )]
    public async Task Import_ColumnNamesDifferingOnlyInCase_DoNotMoveConstraints()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        const string dbName = "quicker_case_sensitive_columns_test";
        var caseSensitiveConnectionString = new SqlConnectionStringBuilder(fixture.ConnectionString)
        {
            InitialCatalog = dbName,
        }.ConnectionString;
        var dropDatabase = $"""
            IF DB_ID(N'{dbName}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{dbName}];
            END
            """;

        try
        {
            await fixture.ExecuteAsync(dropDatabase, Ct);
            await fixture.CreateDatabaseAsync(dbName, "Latin1_General_100_CS_AS", Ct);

            await using (var setupConn = new SqlConnection(caseSensitiveConnectionString))
            {
                await setupConn.OpenAsync(Ct);
                await using var cmd = setupConn.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE p (id int NOT NULL PRIMARY KEY, Dup int NULL, dup int NULL UNIQUE);
                    CREATE TABLE t (
                        id int NOT NULL PRIMARY KEY,
                        Dup int NULL,
                        dup int NULL UNIQUE REFERENCES p (id),
                        r int NULL REFERENCES p (dup)
                    );
                    """;
                await cmd.ExecuteNonQueryAsync(Ct);
            }

            await using var conn = new SqlConnection(caseSensitiveConnectionString);
            await conn.OpenAsync(Ct);
            var result = await new SqlServerSchemaImporter().ImportAsync(
                conn,
                tableSchema: null,
                Ct
            );

            CollidedColumnImportAssertions.ShouldNotMoveConstraintsOfDroppedColumns(
                result,
                "p",
                "t",
                "id",
                "Dup",
                "dup",
                "r"
            );
        }
        finally
        {
            await fixture.ExecuteAsync(dropDatabase, Ct);
        }
    }

    /// <summary>
    /// 計算列が <see cref="QuickER.Model.Column.IsComputed"/> つきで取り込まれ、式が落ちることが
    /// 警告として報告されることを検証する
    /// </summary>
    /// <remarks>
    /// 計算列を普通の列として取り込むと、生成 Repository の INSERT / UPDATE がその列を書きに行き
    /// 「computed column のため変更できない」で<b>そのテーブルへの全書き込みが失敗</b>する。
    /// 型・NULL 許容は従来どおり取り込むことも同時に固定する（運ぶのは「書き込めない」事実だけ）。
    /// </remarks>
    [Fact(
        DisplayName = "[Integration] SQL Server: 計算列は IsComputed つきで取り込み、式の喪失を報告する"
    )]
    public async Task Import_ComputedColumn_IsMarkedAndWarns()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            CREATE TABLE invoices (
                invoice_id int NOT NULL PRIMARY KEY,
                qty int NOT NULL,
                price decimal(18,2) NOT NULL,
                total AS (qty * price),
                total_persisted AS (qty * price) PERSISTED
            );
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new SqlServerSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        var entity = result.Entities.Should().ContainSingle().Subject;
        var computed = entity.Columns.Where(c => c.IsComputed).Select(c => c.Name).ToList();
        computed.Should().BeEquivalentTo(["total", "total_persisted"]);

        // 計算列でない列は従来どおり（マーカーは付かない）
        entity.Columns.Single(c => c.Name == "qty").IsComputed.Should().BeFalse();

        // 型・NULL 許容は従来どおり取り込む（運ぶのは「書き込めない」事実だけ）
        entity.Columns.Single(c => c.Name == "total").DataType.Should().Be("decimal(29,2)");

        // 式は意味モデルに載らない＝落ちたことを列ごとに名指しする
        var warnings = result
            .Warnings.Where(w => w.Kind == SchemaImportWarningKind.ComputedColumnExpressionLost)
            .ToList();
        warnings.Select(w => w.Subject).Should().BeEquivalentTo(["total", "total_persisted"]);
        warnings.Should().OnlyContain(w => w.TableName == "invoices");
        // SQL Server は式を持ち帰れる
        warnings
            .Single(w => w.Subject == "total")
            .Detail.Should()
            .Contain("qty")
            .And.Contain("price");
    }

    /// <summary>計算列を持たないテーブルでは計算列の警告が出ないことを検証する（回帰なし）</summary>
    [Fact(DisplayName = "[Integration] SQL Server: 計算列が無ければ計算列の警告は出ない")]
    public async Task Import_NoComputedColumn_NoWarning()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            "CREATE TABLE plain (id int NOT NULL PRIMARY KEY, qty int NOT NULL);",
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new SqlServerSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        result.Entities.Single().Columns.Should().OnlyContain(c => !c.IsComputed);
        result
            .Warnings.Should()
            .NotContain(w => w.Kind == SchemaImportWarningKind.ComputedColumnExpressionLost);
    }

    /// <summary>
    /// <c>NOCHECK CONSTRAINT</c> で無効化された外部キーは取り込まず警告として報告する一方、
    /// <c>WITH NOCHECK ADD CONSTRAINT</c>（未信頼だが有効）な外部キーは従来どおり取り込むことを検証する
    /// </summary>
    /// <remarks>
    /// SQL Server は PRIMARY KEY / UNIQUE 制約を無効化する構文を持たない
    /// （<c>ALTER TABLE ... NOCHECK CONSTRAINT</c> は FOREIGN KEY / CHECK にしか効かない）ため、
    /// この告知は外部キーのみが対象になる。
    /// </remarks>
    [Fact(
        DisplayName = "[Integration] SQL Server: NOCHECK で無効化された FK は除外し報告する／未信頼だが有効な FK は取り込む"
    )]
    public async Task Import_DisabledForeignKey_IsExcludedButUntrustedForeignKeyIsImported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            CREATE TABLE parent_t (id int NOT NULL PRIMARY KEY);

            CREATE TABLE disabled_child (id int NOT NULL PRIMARY KEY, pid int NULL);
            ALTER TABLE disabled_child ADD CONSTRAINT FK_disabled_child_parent
                FOREIGN KEY (pid) REFERENCES parent_t (id);
            ALTER TABLE disabled_child NOCHECK CONSTRAINT FK_disabled_child_parent;

            CREATE TABLE untrusted_child (id int NOT NULL PRIMARY KEY, pid int NULL);
            ALTER TABLE untrusted_child WITH NOCHECK ADD CONSTRAINT FK_untrusted_child_parent
                FOREIGN KEY (pid) REFERENCES parent_t (id);
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new SqlServerSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        // 無効化された FK だけが除外される（未信頼だが有効な FK は残る）
        var relationship = result.Relationships.Should().ContainSingle().Subject;
        var untrustedChild = result.Entities.Single(e => e.TableName == "untrusted_child");
        relationship.TargetEntityId.Should().Be(untrustedChild.Id);

        var warning = result
            .Warnings.Should()
            .ContainSingle(w => w.Kind == SchemaImportWarningKind.DisabledConstraintExcluded)
            .Subject;
        warning.TableName.Should().Be("disabled_child");
        warning.Subject.Should().Be("FK_disabled_child_parent");
        warning.Detail.Should().Be("FOREIGN KEY");
    }

    /// <summary>
    /// テンポラルテーブル（システムバージョニング）の履歴表は取り込まず本表名つきで告げ、
    /// 本表の期間列は <see cref="QuickER.Model.Column.IsComputed"/> つきで取り込まれ、
    /// その生成規則が計算列と同じ警告種別で報告されることを検証する
    /// </summary>
    [Fact(
        DisplayName = "[Integration] SQL Server: テンポラルテーブルの履歴表は除外し、期間列は IsComputed つきで取り込む"
    )]
    public async Task Import_TemporalTable_ExcludesHistoryAndMarksPeriodColumns()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        try
        {
            await fixture.ExecuteAsync(
                """
                CREATE TABLE products (
                    product_id int NOT NULL PRIMARY KEY,
                    name nvarchar(100) NOT NULL,
                    valid_from datetime2 GENERATED ALWAYS AS ROW START NOT NULL,
                    valid_to datetime2 GENERATED ALWAYS AS ROW END NOT NULL,
                    PERIOD FOR SYSTEM_TIME (valid_from, valid_to)
                )
                WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = dbo.products_history));
                """,
                Ct
            );

            await using var conn = await fixture.OpenConnectionAsync(Ct);
            var result = await new SqlServerSchemaImporter().ImportAsync(
                conn,
                tableSchema: null,
                Ct
            );

            // 履歴表は独立したエンティティとして取り込まれない（本表だけが残る）
            result.Entities.Select(e => e.TableName).Should().BeEquivalentTo("products");

            var historyWarning = result
                .Warnings.Should()
                .ContainSingle(w => w.Kind == SchemaImportWarningKind.TemporalHistoryTableExcluded)
                .Subject;
            historyWarning.TableName.Should().Be("products_history");
            historyWarning.Detail.Should().Be("products");

            var entity = result.Entities.Single();
            var periodColumns = entity
                .Columns.Where(c => c.Name is "valid_from" or "valid_to")
                .ToList();
            periodColumns.Should().OnlyContain(c => c.IsComputed);

            // 通常列は従来どおり計算列にならない
            entity.Columns.Single(c => c.Name == "product_id").IsComputed.Should().BeFalse();
            entity.Columns.Single(c => c.Name == "name").IsComputed.Should().BeFalse();

            var periodWarnings = result
                .Warnings.Where(w => w.Kind == SchemaImportWarningKind.ComputedColumnExpressionLost)
                .ToList();
            periodWarnings.Should().OnlyContain(w => w.TableName == "products");
            periodWarnings
                .Single(w => w.Subject == "valid_from")
                .Detail.Should()
                .Be("GENERATED ALWAYS AS ROW START");
            periodWarnings
                .Single(w => w.Subject == "valid_to")
                .Detail.Should()
                .Be("GENERATED ALWAYS AS ROW END");
        }
        finally
        {
            // SYSTEM_VERSIONING を切らない限り本表・履歴表とも DROP TABLE できない
            // （後続テストの ResetSchemaAsync が失敗しないよう、ここで解除しておく）
            await fixture.ExecuteAsync(
                """
                IF OBJECT_ID('dbo.products', 'U') IS NOT NULL
                BEGIN
                    ALTER TABLE dbo.products SET (SYSTEM_VERSIONING = OFF);
                END
                """,
                Ct
            );
        }
    }

    /// <summary>
    /// <c>HIDDEN</c> 修飾つきの期間列も、カタログ照会（<see cref="QuickER.Provider.SqlServer.SqlServerSchemaImporter"/>
    /// が使う <c>INFORMATION_SCHEMA.COLUMNS</c> / <c>sys.columns</c>）からは通常どおり取得できることを検証する
    /// </summary>
    /// <remarks>
    /// <c>HIDDEN</c> が変えるのは <c>SELECT *</c> の可視性だけで、カタログビューの列挙には影響しない
    /// （<c>generated_always_type</c> はカタログの列としてそのまま現れる）。生成コードの SELECT は
    /// 常に明示的な列名リストを組み立てる（<c>SelectColumns</c>）ため、この事実は取込の正しさに
    /// 直結する＝ここで確かめておかないと「HIDDEN な期間列だけ取り込み漏れする」回帰に気付けない。
    /// </remarks>
    [Fact(
        DisplayName = "[Integration] SQL Server: HIDDEN な期間列もカタログから取得でき、IsComputed つきで取り込む"
    )]
    public async Task Import_TemporalTableWithHiddenPeriodColumns_PeriodColumnsAreStillImported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        try
        {
            await fixture.ExecuteAsync(
                """
                CREATE TABLE orders (
                    order_id int NOT NULL PRIMARY KEY,
                    amount decimal(18,2) NOT NULL,
                    valid_from datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
                    valid_to datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
                    PERIOD FOR SYSTEM_TIME (valid_from, valid_to)
                )
                WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = dbo.orders_history));
                """,
                Ct
            );

            await using var conn = await fixture.OpenConnectionAsync(Ct);
            var result = await new SqlServerSchemaImporter().ImportAsync(
                conn,
                tableSchema: null,
                Ct
            );

            var entity = result.Entities.Single(e => e.TableName == "orders");
            // HIDDEN でも SELECT * には現れない列がカタログには現れ、通常どおり取り込める
            entity
                .Columns.Select(c => c.Name)
                .Should()
                .BeEquivalentTo(["order_id", "amount", "valid_from", "valid_to"]);
            entity
                .Columns.Where(c => c.Name is "valid_from" or "valid_to")
                .Should()
                .OnlyContain(c => c.IsComputed);
        }
        finally
        {
            await fixture.ExecuteAsync(
                """
                IF OBJECT_ID('dbo.orders', 'U') IS NOT NULL
                BEGIN
                    ALTER TABLE dbo.orders SET (SYSTEM_VERSIONING = OFF);
                END
                """,
                Ct
            );
        }
    }

    /// <summary>ビューは取り込まず、ビューごとに ViewExcluded で名指しする（dbo 以外はスキーマ修飾つき）</summary>
    [Fact(DisplayName = "[Integration] SQL Server: ビューは取り込まずに名指しする")]
    public async Task Import_View_IsExcludedWithWarning()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ExecuteAsync(
            "CREATE TABLE customers (id INT PRIMARY KEY, name NVARCHAR(50) NOT NULL);",
            Ct
        );
        await fixture.ExecuteAsync(
            "CREATE VIEW v_customers AS SELECT id, name FROM customers;",
            Ct
        );

        try
        {
            await using var conn = await fixture.OpenConnectionAsync(Ct);
            var result = await new SqlServerSchemaImporter().ImportAsync(
                conn,
                tableSchema: null,
                Ct
            );

            result.Entities.Select(e => e.TableName).Should().BeEquivalentTo("customers");
            var warning = result.Warnings.Should().ContainSingle().Subject;
            warning.Kind.Should().Be(SchemaImportWarningKind.ViewExcluded);
            warning.TableName.Should().Be("v_customers");
        }
        finally
        {
            await fixture.ExecuteAsync("DROP VIEW IF EXISTS v_customers;", Ct);
        }
    }

    /// <summary>
    /// 既定値・別名型の列とパーティション表を名指しし、既定値の事実を結果に持つ。値が NULL の既定値は告げない
    /// </summary>
    [Fact(
        DisplayName = "[Integration] SQL Server: 既定値・別名型・IDENTITY（印）の列とパーティション表を名指しする"
    )]
    public async Task Import_ColumnAttributesIdentityAndPartitionedTable_AreReported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ExecuteAsync("CREATE TYPE dbo.PhoneNumber FROM varchar(20) NULL;", Ct);
        await fixture.ExecuteAsync(
            "CREATE PARTITION FUNCTION pf_probe (int) AS RANGE LEFT FOR VALUES (100);",
            Ct
        );
        await fixture.ExecuteAsync(
            "CREATE PARTITION SCHEME ps_probe AS PARTITION pf_probe ALL TO ([PRIMARY]);",
            Ct
        );

        try
        {
            await fixture.ExecuteAsync(
                """
                CREATE TABLE parted (id int NOT NULL CONSTRAINT PK_parted PRIMARY KEY CLUSTERED) ON ps_probe (id);
                CREATE TABLE attrs (
                    id int NOT NULL PRIMARY KEY,
                    seq int IDENTITY(10, 5) NOT NULL,
                    status nvarchar(10) NOT NULL DEFAULT N'new',
                    note nvarchar(10) NULL DEFAULT NULL,
                    phone dbo.PhoneNumber,
                    created datetime2 NOT NULL CONSTRAINT DF_attrs_created DEFAULT (sysdatetime())
                );
                """,
                Ct
            );

            await using var conn = await fixture.OpenConnectionAsync(Ct);
            var result = await new SqlServerSchemaImporter().ImportAsync(
                conn,
                tableSchema: null,
                Ct
            );

            result
                .Warnings.Select(w => (w.Kind, w.TableName, w.Subject, w.Detail))
                .Should()
                .BeEquivalentTo([
                    (SchemaImportWarningKind.PartitionDefinitionLost, "parted", "", ""),
                    (SchemaImportWarningKind.ColumnDefaultLost, "attrs", "status", "(N'new')"),
                    (
                        SchemaImportWarningKind.ColumnDefaultLost,
                        "attrs",
                        "created",
                        "(sysdatetime())"
                    ),
                    (
                        SchemaImportWarningKind.AliasTypeFlattened,
                        "attrs",
                        "phone",
                        "dbo.PhoneNumber"
                    ),
                    (
                        SchemaImportWarningKind.IdentityColumnMarked,
                        "attrs",
                        "seq",
                        "IDENTITY(10,5)"
                    ),
                ]);
            result
                .ColumnDefaults.Select(d => (d.ColumnName, d.Expression))
                .Should()
                .BeEquivalentTo([("status", "(N'new')"), ("created", "(sysdatetime())")]);
            result
                .Entities.Single(e => e.TableName == "attrs")
                .Columns.Where(c => c.IsIdentity)
                .Select(c => c.Name)
                .Should()
                .Equal("seq");
        }
        finally
        {
            await fixture.ExecuteAsync(
                "DROP TABLE IF EXISTS parted; DROP TABLE IF EXISTS attrs;",
                Ct
            );
            await fixture.ExecuteAsync(
                "DROP PARTITION SCHEME ps_probe; DROP PARTITION FUNCTION pf_probe; DROP TYPE dbo.PhoneNumber;",
                Ct
            );
        }
    }

    /// <summary>
    /// 前後に空白のある名前（テーブル名・列名・外部キー名・一意制約名）は、空白を除いて取り込み、名前ごとに告げる（N1）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] SQL Server: 前後に空白のある名前は空白を除いて取り込み、名前ごとに告げる"
    )]
    public async Task Import_PaddedNames_AreTrimmedAndReported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ExecuteAsync(
            """
            CREATE TABLE [ pad_parent] (id int PRIMARY KEY);
            CREATE TABLE [pad_child ] (
                id int PRIMARY KEY,
                [  col] int,
                CONSTRAINT [ fk_pad] FOREIGN KEY ([  col]) REFERENCES [ pad_parent] (id),
                CONSTRAINT [uq_pad ] UNIQUE ([  col])
            );
            """,
            Ct
        );
        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new SqlServerSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        result.Entities.Select(e => e.TableName).Should().BeEquivalentTo("pad_parent", "pad_child");
        result.Relationships.Should().ContainSingle().Which.ConstraintName.Should().Be("fk_pad");
        result
            .Entities.Single(e => e.TableName == "pad_child")
            .UniqueConstraints.Should()
            .ContainSingle()
            .Which.Name.Should()
            .Be("uq_pad");
        result
            .Warnings.Select(w => (w.Kind, w.TableName, w.Subject, w.Detail))
            .Should()
            .BeEquivalentTo([
                (SchemaImportWarningKind.NameTrimmed, "pad_parent", " pad_parent", "pad_parent"),
                (SchemaImportWarningKind.NameTrimmed, "pad_child", "pad_child ", "pad_child"),
                (SchemaImportWarningKind.NameTrimmed, "pad_child", "  col", "col"),
                (SchemaImportWarningKind.NameTrimmed, "pad_child", " fk_pad", "fk_pad"),
                (SchemaImportWarningKind.NameTrimmed, "pad_child", "uq_pad ", "uq_pad"),
            ]);
    }

    /// <summary>
    /// 名前に . を含む dbo のテーブルは、図に入れると別のテーブル（スキーマ Order の Lines）として読まれるので取り込まず、
    /// それを参照する外部キーを名指しし、近い名前のテーブルに何も混ざらない
    /// </summary>
    [Fact(
        DisplayName = "[Integration] SS: 名前に . を含む dbo のテーブルは取り込まず、参照する外部キーを名指しし、ほかの表に混ざらない"
    )]
    public async Task Import_DottedTableName_IsExcludedAndReferencingForeignKeysAreReported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ExecuteAsync(
            """
            CREATE TABLE [dbo].[Lines] (id int NOT NULL PRIMARY KEY, qty int NULL);
            CREATE TABLE [dbo].[Order.Lines] (
                id int NOT NULL PRIMARY KEY,
                code nvarchar(10) NOT NULL CONSTRAINT uq_dotted_code UNIQUE,
                note nvarchar(20) NULL,
                line_id int NULL CONSTRAINT fk_dotted_lines REFERENCES [dbo].[Lines] (id)
            );
            CREATE TABLE [dbo].[child] (
                id int NOT NULL PRIMARY KEY,
                dotted_id int NULL CONSTRAINT fk_child_dotted REFERENCES [dbo].[Order.Lines] (id)
            );
            EXEC sp_addextendedproperty N'MS_Description', N'dotted', N'SCHEMA', N'dbo', N'TABLE', N'Order.Lines';
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new SqlServerSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        DottedTableNameImportAssertions.ShouldExcludeDottedTable(result, "dbo");
    }

    /// <summary>
    /// 外すのは、図に入れる名前を最初の . で分けたとき元のテーブルへ戻らないものだけ。dbo のテーブル a.b と、スキーマ a.b の
    /// テーブル t は外し、スキーマ a のテーブル b（図では a.b）と、スキーマ a のテーブル b.t（図では a.b.t）は取り込む。
    /// 外す前は dbo の a.b とスキーマ a の b が同じ図の名前 a.b になって、両方とも図に入っていた
    /// </summary>
    [Fact(
        DisplayName = "[Integration] SS: 外すのは dbo のテーブル名とスキーマ名の . だけで、スキーマ a の b と b.t は取り込む"
    )]
    public async Task Import_DottedNamesAcrossSchemas_ExcludeOnlyNamesThatReadAsAnotherTable()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        try
        {
            await fixture.ExecuteAsync(
                """
                IF SCHEMA_ID(N'a') IS NULL EXEC (N'CREATE SCHEMA [a]');
                IF SCHEMA_ID(N'a.b') IS NULL EXEC (N'CREATE SCHEMA [a.b]');
                CREATE TABLE [dbo].[a.b] (dbo_only int NULL);
                CREATE TABLE [a].[b] (a_only int NULL);
                CREATE TABLE [a.b].[t] (ab_only int NULL);
                CREATE TABLE [a].[b.t] (abt_only int NULL);
                """,
                Ct
            );

            await using var conn = await fixture.OpenConnectionAsync(Ct);
            var result = await new SqlServerSchemaImporter().ImportAsync(
                conn,
                tableSchema: null,
                Ct
            );

            result
                .Entities.Select(e =>
                    (e.TableName, string.Join(",", e.Columns.Select(c => c.Name)))
                )
                .Should()
                .BeEquivalentTo([("a.b", "a_only"), ("a.b.t", "abt_only")]);
            result
                .Warnings.Where(w => w.Kind == SchemaImportWarningKind.DottedTableNameExcluded)
                .Select(w => (w.TableName, w.Subject))
                .Should()
                .BeEquivalentTo([("a.b", "dbo"), ("t", "a.b")]);
            result
                .Warnings.Should()
                .NotContain(
                    w => w.Kind == SchemaImportWarningKind.TableNameCollision,
                    "外した dbo の a.b と、残したスキーマ a の b は衝突しない"
                );
        }
        finally
        {
            await fixture.ResetSchemaAsync(Ct);
            await fixture.ExecuteAsync(
                """
                IF SCHEMA_ID(N'a.b') IS NOT NULL EXEC (N'DROP SCHEMA [a.b]');
                IF SCHEMA_ID(N'a') IS NOT NULL EXEC (N'DROP SCHEMA [a]');
                """,
                Ct
            );
        }
    }

    /// <summary>図のスキーマの名前を渡した取込の行（既定のスキーマは <c>dbo</c>）</summary>
    public static TheoryData<TableSchemaImportRow> TableSchemaRows() =>
        [
            new TableSchemaImportRow("none", false, ["sales"], null, ["t", "sales.t"]),
            new TableSchemaImportRow(
                "own-schema",
                false,
                ["sales", "hr"],
                "sales",
                ["t", "dbo.t", "hr.t"]
            ),
            // 区別しない照合順序の DB は、綴りの違う名前でも同じスキーマを指す
            new TableSchemaImportRow(
                "other-case-insensitive",
                false,
                ["sales"],
                "SALES",
                ["t", "dbo.t"]
            ),
            new TableSchemaImportRow("other-case-sensitive", true, ["sales"], "Sales", null),
            // 大文字小文字だけ違うスキーマの表は、図では同じ名前になる。並びに依らず、図が指すスキーマの表を残す
            new TableSchemaImportRow(
                "both-cases-sensitive-upper",
                true,
                ["sales", "Sales"],
                "Sales",
                ["t", "dbo.t"],
                Dropped: "sales.t"
            ),
            new TableSchemaImportRow(
                "both-cases-sensitive-lower",
                true,
                ["sales", "Sales"],
                "sales",
                ["t", "dbo.t"],
                Dropped: "Sales.t"
            ),
            new TableSchemaImportRow("explicit-default", false, ["sales"], "dbo", ["t", "sales.t"]),
            new TableSchemaImportRow("needs-quoting", false, ["a]b'c"], "a]b'c", ["t", "dbo.t"]),
            new TableSchemaImportRow("missing", false, ["sales"], "missing", null),
            new TableSchemaImportRow("system-sys", false, [], "sys", null),
            new TableSchemaImportRow(
                "system-information-schema",
                false,
                [],
                "INFORMATION_SCHEMA",
                null
            ),
        ];

    [Theory(
        DisplayName = "[Integration] SQL Server: 図のスキーマの表を修飾なしで取り込み、ほかのスキーマの表は dbo も修飾つきで取り込む。無いスキーマは名指しして止まる"
    )]
    [MemberData(nameof(TableSchemaRows))]
    public async Task Import_TableSchema_DecidesUnqualifiedTables(TableSchemaImportRow row)
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        await InTableSchemaDatabaseAsync(
            row.CaseSensitive ? "Latin1_General_100_CS_AS" : null,
            async conn =>
            {
                await ExecuteAsync(conn, "CREATE TABLE dbo.t (id int NOT NULL PRIMARY KEY);");

                foreach (var schema in row.Schemas)
                {
                    var quoted = $"[{schema.Replace("]", "]]", StringComparison.Ordinal)}]";
                    await ExecuteAsync(conn, $"CREATE SCHEMA {quoted};");
                    await ExecuteAsync(
                        conn,
                        $"CREATE TABLE {quoted}.t (id int NOT NULL PRIMARY KEY);"
                    );
                }

                await TableSchemaImportAssertions.ShouldMatchAsync(
                    row,
                    tableSchema => new SqlServerSchemaImporter().ImportAsync(conn, tableSchema, Ct)
                );
            }
        );
    }

    [Fact(
        DisplayName = "[Integration] SQL Server: 図のスキーマの表の取込は、同じ表を dbo に置いて指定なしで取り込んだ結果と同じで、dbo の同じ名前の表が混ざらない"
    )]
    public async Task Import_TableSchema_ReadsTheSameAsDefaultSchema()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        IReadOnlyList<string> expected = [];
        await InTableSchemaDatabaseAsync(
            null,
            async conn =>
            {
                await CreateAllKindsAsync(conn, "dbo");
                expected = TableSchemaImportAssertions.Describe(
                    await new SqlServerSchemaImporter().ImportAsync(conn, tableSchema: null, Ct)
                );
            }
        );
        expected.Should().Contain(line => line.StartsWith("warning Disabled"));
        expected.Should().Contain(line => line.StartsWith("objects child"));

        await InTableSchemaDatabaseAsync(
            null,
            async conn =>
            {
                await ExecuteAsync(conn, "CREATE SCHEMA sales;");
                await CreateAllKindsAsync(conn, "sales");
                await ExecuteAsync(
                    conn,
                    """
                    CREATE TABLE dbo.parent (
                        id int NOT NULL CONSTRAINT pk_parent PRIMARY KEY,
                        code int NOT NULL CONSTRAINT uq_parent UNIQUE,
                        decoy int NOT NULL CONSTRAINT df_qty DEFAULT (1)
                    );
                    CREATE TABLE dbo.child (
                        a int NOT NULL,
                        b int NOT NULL CONSTRAINT pk_child PRIMARY KEY,
                        parent_id int NOT NULL CONSTRAINT fk_child REFERENCES dbo.parent (code)
                    );
                    CREATE INDEX ix_child ON dbo.child (a);
                    EXEC sys.sp_addextendedproperty N'MS_Description', N'decoy',
                        N'SCHEMA', N'dbo', N'TABLE', N'parent';
                    EXEC sys.sp_addextendedproperty N'MS_Description', N'decoy',
                        N'SCHEMA', N'dbo', N'TABLE', N'child', N'COLUMN', N'a';
                    """
                );
                var result = await new SqlServerSchemaImporter().ImportAsync(conn, "sales", Ct);

                // 外した表の警告だけは、DB のスキーマの名前を名指しする
                string.Join('\n', TableSchemaImportAssertions.Describe(result))
                    .Should()
                    .Be(string.Join('\n', expected).Replace("dot.ted dbo ", "dot.ted sales "));
                result
                    .Entities.Single(e => e.TableName == "dbo.parent")
                    .Columns.Should()
                    .HaveCount(3);
            }
        );
    }

    /// <summary>取込が読む種類の物を 1 つずつ、スキーマ <paramref name="schema"/> に作る</summary>
    private static async Task CreateAllKindsAsync(SqlConnection conn, string schema)
    {
        await ExecuteAsync(
            conn,
            $"""
            CREATE TABLE {schema}.parent (
                id int NOT NULL CONSTRAINT pk_parent PRIMARY KEY,
                code nvarchar(20) NOT NULL CONSTRAINT uq_parent UNIQUE,
                qty int NOT NULL CONSTRAINT df_qty DEFAULT (0) CONSTRAINT ck_qty CHECK (qty >= 0),
                twice AS (qty * 2)
            );
            CREATE TABLE {schema}.child_target (id int NOT NULL CONSTRAINT pk_target PRIMARY KEY);
            CREATE TABLE {schema}.child (
                a int NOT NULL,
                b int NOT NULL,
                parent_id int NOT NULL
                    CONSTRAINT fk_child REFERENCES {schema}.parent (id) ON DELETE CASCADE,
                off_id int NULL CONSTRAINT fk_off REFERENCES {schema}.child_target (id),
                seq int IDENTITY(1, 1),
                CONSTRAINT pk_child PRIMARY KEY (b, a)
            );
            ALTER TABLE {schema}.child NOCHECK CONSTRAINT fk_off;
            CREATE INDEX ix_child ON {schema}.child (parent_id) WHERE off_id IS NOT NULL;
            CREATE TABLE {schema}.[dot.ted] (id int NOT NULL CONSTRAINT pk_dotted PRIMARY KEY);
            CREATE TABLE {schema}.versioned (
                id int NOT NULL CONSTRAINT pk_versioned PRIMARY KEY,
                since datetime2 GENERATED ALWAYS AS ROW START NOT NULL,
                until datetime2 GENERATED ALWAYS AS ROW END NOT NULL,
                PERIOD FOR SYSTEM_TIME (since, until)
            ) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = {schema}.versioned_history));
            EXEC sys.sp_addextendedproperty N'MS_Description', N'parent table',
                N'SCHEMA', N'{schema}', N'TABLE', N'parent';
            EXEC sys.sp_addextendedproperty N'MS_Description', N'child column',
                N'SCHEMA', N'{schema}', N'TABLE', N'child', N'COLUMN', N'a';
            """
        );
        await ExecuteAsync(
            conn,
            $"CREATE TRIGGER {schema}.tr_child ON {schema}.child AFTER INSERT AS SET NOCOUNT ON;"
        );
    }

    /// <summary>専用のデータベースを作り、開いた接続を渡し、終わったら消す</summary>
    private async Task InTableSchemaDatabaseAsync(string? collation, Func<SqlConnection, Task> body)
    {
        const string dbName = "quicker_table_schema_test";
        var dropDatabase = $"""
            IF DB_ID(N'{dbName}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{dbName}];
            END
            """;

        await fixture.ExecuteAsync(dropDatabase, Ct);
        await fixture.CreateDatabaseAsync(dbName, collation, Ct);

        try
        {
            await using var conn = new SqlConnection(
                new SqlConnectionStringBuilder(fixture.ConnectionString)
                {
                    InitialCatalog = dbName,
                    Pooling = false,
                }.ConnectionString
            );
            await conn.OpenAsync(Ct);
            await body(conn);
        }
        finally
        {
            await fixture.ExecuteAsync(dropDatabase, CancellationToken.None);
        }
    }

    private static async Task ExecuteAsync(SqlConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(Ct);
    }
}
