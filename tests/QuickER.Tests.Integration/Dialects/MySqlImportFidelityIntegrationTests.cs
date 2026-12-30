using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using MySqlConnector;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Tests.Integration;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>MySQL の取込忠実性（取込範囲・警告）の統合テスト</summary>
[Trait("Category", "Integration")]
[Collection(MySqlContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class MySqlImportFidelityIntegrationTests(MySqlContainerFixture fixture)
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>取込範囲（接続先データベース）の外を参照する外部キーの扱いを検証する</summary>
    /// <remarks>
    /// MySQL の「スキーマ」はデータベースそのものなので、他 DB を参照する外部キーは実在しうる。
    /// 参照先テーブルが図に無い以上リレーションは作れないが、従来は <c>REFERENCED_TABLE_SCHEMA</c> を
    /// 見ていなかったため、同名テーブルが接続先 DB にあると<b>別 DB の外部キーを取り違えて</b>結び付け、
    /// 無ければ列解決に失敗して黙って消えていた。
    /// </remarks>
    [Fact(
        DisplayName = "[Integration] A: 取込範囲外を参照する外部キーは除外し、警告として報告する"
    )]
    public async Task Import_ForeignKeyToOtherDatabase_IsExcludedWithWarning()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        // Testcontainers の通常ユーザーは対象 DB にしか権限が無いため、別 DB の作成と
        // そこへの REFERENCES 権限の付与は root で行う（ユーザー名は接続文字列から取る）
        var appUser = new MySqlConnectionStringBuilder(fixture.ConnectionString).UserID;

        await fixture.ExecuteAsRootAsync(
            $"""
            DROP DATABASE IF EXISTS other_scope;
            CREATE DATABASE other_scope;
            CREATE TABLE other_scope.vendor (id int NOT NULL PRIMARY KEY) ENGINE=InnoDB;
            GRANT SELECT, REFERENCES ON other_scope.* TO '{appUser}'@'%';
            """,
            Ct
        );

        try
        {
            // 接続先 DB にも同名テーブルを置く＝スキーマを見ずに突き合わせると取り違える構成
            await fixture.ExecuteAsync(
                """
                CREATE TABLE vendor (id int NOT NULL PRIMARY KEY) ENGINE=InnoDB;
                CREATE TABLE po (
                    id int NOT NULL PRIMARY KEY,
                    vendor_id int NULL,
                    CONSTRAINT FK_po_vendor FOREIGN KEY (vendor_id)
                        REFERENCES other_scope.vendor (id)
                ) ENGINE=InnoDB;
                """,
                Ct
            );

            await using var conn = await fixture.OpenConnectionAsync(Ct);
            var result = await new MySqlSchemaImporter().ImportAsync(conn, Ct);

            result.Entities.Select(e => e.TableName).Should().BeEquivalentTo("vendor", "po");
            result
                .Relationships.Should()
                .BeEmpty(
                    "参照先は別 DB の vendor なので、同名の自 DB の vendor へ結んではいけない"
                );

            var warning = result.Warnings.Should().ContainSingle().Subject;
            warning.Kind.Should().Be(SchemaImportWarningKind.ForeignKeyOutsideScope);
            warning.TableName.Should().Be("po");
            warning.Subject.Should().Be("FK_po_vendor");
            warning.Detail.Should().Be("other_scope.vendor");
        }
        finally
        {
            // 子側を先に落とさないと別 DB の親を落とせない
            await fixture.ExecuteAsync("DROP TABLE IF EXISTS po;", Ct);
            await fixture.ExecuteAsRootAsync("DROP DATABASE IF EXISTS other_scope;", Ct);
        }
    }

    /// <summary>
    /// 接続先 DB に無い表を参照する外部キー（<c>FOREIGN_KEY_CHECKS = 0</c> で作った・参照先を後から落とした）は除外し、
    /// 取込範囲の外を参照する外部キーと同じ警告で名指しすることを検証する
    /// </summary>
    [Fact(
        DisplayName = "[Integration] MySQL: 存在しない表を参照する外部キーは除外し、範囲外の外部キーとして報告する"
    )]
    public async Task Import_ForeignKeyToMissingTable_IsExcludedWithWarning()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            SET FOREIGN_KEY_CHECKS = 0;
            CREATE TABLE po (
                id int NOT NULL PRIMARY KEY,
                vendor_id int NULL,
                CONSTRAINT FK_po_vendor FOREIGN KEY (vendor_id) REFERENCES vendor (id)
            ) ENGINE=InnoDB;
            SET FOREIGN_KEY_CHECKS = 1;
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new MySqlSchemaImporter().ImportAsync(conn, Ct);

        result.Entities.Select(e => e.TableName).Should().Equal("po");
        result.Relationships.Should().BeEmpty();
        result
            .Warnings.Select(w => (w.Kind, w.TableName, w.Subject, w.Detail))
            .Should()
            .Equal(
                (
                    SchemaImportWarningKind.ForeignKeyOutsideScope,
                    "po",
                    "FK_po_vendor",
                    $"{conn.Database}.vendor"
                )
            );
    }

    /// <summary>
    /// 大文字小文字の衝突で捨てた表を参照する外部キーと、捨てた表が持つ存在しない表への外部キーは、
    /// 存在しない表への外部キーとしては報告しないことを検証する
    /// （捨てた表は <see cref="SchemaImportWarningKind.TableNameCollision"/> が名指しする）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] MySQL: 衝突で捨てた表を参照する・捨てた表が持つ外部キーは範囲外として報告しない"
    )]
    public async Task Import_ForeignKeyToCollidedTable_IsNotReportedAsMissing()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await using (var probe = await fixture.OpenConnectionAsync(Ct))
        {
            await using var cmd = probe.CreateCommand();
            cmd.CommandText = "SELECT @@lower_case_table_names;";
            var lowerCaseTableNames = Convert.ToInt32(await cmd.ExecuteScalarAsync(Ct));

            Assert.SkipWhen(
                lowerCaseTableNames != 0,
                $"lower_case_table_names = {lowerCaseTableNames} のサーバーでは同名テーブルが共存しない"
            );
        }

        await fixture.ExecuteAsync(
            """
            SET FOREIGN_KEY_CHECKS = 0;
            CREATE TABLE `Dup` (id int NOT NULL PRIMARY KEY) ENGINE=InnoDB;
            CREATE TABLE `dup` (
                id int NOT NULL PRIMARY KEY,
                missing_id int NULL,
                CONSTRAINT FK_dup_missing FOREIGN KEY (missing_id) REFERENCES missing (id)
            ) ENGINE=InnoDB;
            CREATE TABLE po (
                id int NOT NULL PRIMARY KEY,
                dup_id int NULL,
                CONSTRAINT FK_po_dup FOREIGN KEY (dup_id) REFERENCES `dup` (id)
            ) ENGINE=InnoDB;
            SET FOREIGN_KEY_CHECKS = 1;
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new MySqlSchemaImporter().ImportAsync(conn, Ct);

        result.Relationships.Should().BeEmpty("捨てた表への外部キーを、残した表へ結ばない");
        result
            .Warnings.Select(w => w.Kind)
            .Should()
            .Equal([SchemaImportWarningKind.TableNameCollision], "捨てた表への参照は名指ししない");
    }

    /// <summary>同じ DB 内の外部キーは従来どおり取り込まれる（スキーマ絞りが効きすぎていないことの対照）</summary>
    [Fact(DisplayName = "[Integration] A: 接続先 DB 内の外部キーは従来どおり取り込まれる")]
    public async Task Import_ForeignKeyWithinDatabase_IsStillImported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            CREATE TABLE vendor (id int NOT NULL PRIMARY KEY) ENGINE=InnoDB;
            CREATE TABLE po (
                id int NOT NULL PRIMARY KEY,
                vendor_id int NULL,
                CONSTRAINT FK_po_vendor FOREIGN KEY (vendor_id) REFERENCES vendor (id)
            ) ENGINE=InnoDB;
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new MySqlSchemaImporter().ImportAsync(conn, Ct);

        result.Relationships.Should().ContainSingle();
        result.Warnings.Should().BeEmpty();
    }

    /// <summary>
    /// 外部キー・一意制約の列を表の列と違う大文字小文字で書いても、取り込まれることを検証する
    /// （構成列は綴りまで一致で引き当てるので、カタログが宣言の綴りを返すなら表の列の綴りへ直してから引く）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] MySQL: 外部キー・一意制約の列を違う大文字小文字で書いても取り込まれる"
    )]
    public async Task Import_ConstraintColumnsInOtherCase_AreImported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            CREATE TABLE vendor (id int NOT NULL PRIMARY KEY, code int NOT NULL, UNIQUE KEY uq_vendor_code (CODE)) ENGINE=InnoDB;
            CREATE TABLE po (
                id int NOT NULL PRIMARY KEY,
                vendor_id int NULL,
                CONSTRAINT FK_po_vendor FOREIGN KEY (VENDOR_ID) REFERENCES vendor (ID)
            ) ENGINE=InnoDB;
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new MySqlSchemaImporter().ImportAsync(conn, Ct);

        var vendor = result.Entities.Single(e => e.TableName == "vendor");
        var po = result.Entities.Single(e => e.TableName == "po");
        vendor
            .UniqueConstraints.Should()
            .ContainSingle()
            .Which.ColumnIds.Should()
            .Equal(vendor.Columns.Single(c => c.Name == "code").Id);

        var relationship = result.Relationships.Should().ContainSingle().Subject;
        relationship
            .ColumnPairs.Select(pair => (pair.SourceColumnId, pair.TargetColumnId))
            .Should()
            .Equal(
                (
                    vendor.Columns.Single(c => c.Name == "id").Id,
                    po.Columns.Single(c => c.Name == "vendor_id").Id
                )
            );
        po.Columns.Single(c => c.Name == "vendor_id").IsForeignKey.Should().BeTrue();
        result.Warnings.Should().BeEmpty();
    }

    /// <summary>
    /// 大文字小文字だけが違う同名テーブルを、列を混ぜずに片方だけ取り込み、警告として報告することを検証する
    /// </summary>
    /// <remarks>
    /// MySQL も <c>lower_case_table_names = 0</c>（Linux の既定・このコンテナも 0）では
    /// <c>Dup</c> と <c>dup</c> が共存する。取込のテーブル辞書は 5 方言共通の大文字小文字非依存なので、
    /// 素の上書きだと 1 エンティティへ潰れて両テーブルの列が混ざる。
    /// </remarks>
    [Fact(
        DisplayName = "[Integration] A: 大文字小文字だけ違う同名テーブルは列を混ぜず片方を捨てて報告する"
    )]
    public async Task Import_TableNamesDifferingOnlyInCase_KeepsOneAndWarns()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        // lower_case_table_names = 1 の環境（Windows / macOS の既定）では 2 つ目の CREATE が
        // 「テーブルが既に在る」で失敗する＝そもそも再現しない構成なので、その場合は検証を飛ばす
        await using (var probe = await fixture.OpenConnectionAsync(Ct))
        {
            await using var cmd = probe.CreateCommand();
            cmd.CommandText = "SELECT @@lower_case_table_names;";
            var lowerCaseTableNames = Convert.ToInt32(await cmd.ExecuteScalarAsync(Ct));

            Assert.SkipWhen(
                lowerCaseTableNames != 0,
                $"lower_case_table_names = {lowerCaseTableNames} のサーバーでは同名テーブルが共存しない"
            );
        }

        await fixture.ExecuteAsync(
            """
            CREATE TABLE `Dup` (upper_only int NULL) ENGINE=InnoDB;
            CREATE TABLE `dup` (lower_only varchar(10) NULL) ENGINE=InnoDB;
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new MySqlSchemaImporter().ImportAsync(conn, Ct);

        // BINARY 昇順で先に来る "Dup"（'D' < 'd'）を採り、後着の "dup" は捨てる
        var entity = result.Entities.Should().ContainSingle().Subject;
        entity.TableName.Should().Be("Dup");
        entity
            .Columns.Select(c => c.Name)
            .Should()
            .BeEquivalentTo(["upper_only"], "両テーブルの列が 1 エンティティへ混ざってはいけない");

        var warning = result.Warnings.Should().ContainSingle().Subject;
        warning.Kind.Should().Be(SchemaImportWarningKind.TableNameCollision);
        warning.Subject.Should().Be("dup");
        warning.Detail.Should().Be("Dup");
    }

    /// <summary>
    /// 取り込まなかった表（大文字小文字の衝突で捨てた表）の、範囲外を参照する外部キーは報告しないことを検証する
    /// </summary>
    [Fact(DisplayName = "[Integration] A: 捨てた表の範囲外の外部キーは警告しない")]
    public async Task Import_OutOfScopeForeignKeyOfDiscardedTable_IsNotReported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await using (var probe = await fixture.OpenConnectionAsync(Ct))
        {
            await using var cmd = probe.CreateCommand();
            cmd.CommandText = "SELECT @@lower_case_table_names;";
            var lowerCaseTableNames = Convert.ToInt32(await cmd.ExecuteScalarAsync(Ct));

            Assert.SkipWhen(
                lowerCaseTableNames != 0,
                $"lower_case_table_names = {lowerCaseTableNames} のサーバーでは同名テーブルが共存しない"
            );
        }

        var appUser = new MySqlConnectionStringBuilder(fixture.ConnectionString).UserID;
        await fixture.ExecuteAsRootAsync(
            $"""
            DROP DATABASE IF EXISTS other_scope;
            CREATE DATABASE other_scope;
            CREATE TABLE other_scope.vendor (id int NOT NULL PRIMARY KEY) ENGINE=InnoDB;
            GRANT SELECT, REFERENCES ON other_scope.* TO '{appUser}'@'%';
            """,
            Ct
        );

        try
        {
            await fixture.ExecuteAsync(
                """
                CREATE TABLE `Dup` (id int NOT NULL PRIMARY KEY) ENGINE=InnoDB;
                CREATE TABLE `dup` (
                    id int NOT NULL PRIMARY KEY,
                    vendor_id int NULL,
                    CONSTRAINT FK_dup_vendor FOREIGN KEY (vendor_id)
                        REFERENCES other_scope.vendor (id)
                ) ENGINE=InnoDB;
                """,
                Ct
            );

            await using var conn = await fixture.OpenConnectionAsync(Ct);
            var result = await new MySqlSchemaImporter().ImportAsync(conn, Ct);

            result.Entities.Select(e => e.TableName).Should().BeEquivalentTo("Dup");
            result
                .Warnings.Should()
                .ContainSingle("捨てた dup の外部キーは図に載らないので名指ししない")
                .Which.Kind.Should()
                .Be(SchemaImportWarningKind.TableNameCollision);
        }
        finally
        {
            await fixture.ExecuteAsync("DROP TABLE IF EXISTS `dup`;", Ct);
            await fixture.ExecuteAsRootAsync("DROP DATABASE IF EXISTS other_scope;", Ct);
        }
    }

    /// <summary>
    /// 生成列（<c>GENERATED ALWAYS AS</c>）が <see cref="QuickER.Model.Column.IsComputed"/> つきで取り込まれ、
    /// 式が落ちることが警告として報告されることを検証する
    /// </summary>
    /// <remarks>
    /// 判定は <c>GENERATION_EXPRESSION</c> が空でないこと。<c>EXTRA</c> の語彙判定にすると、部分一致は
    /// MySQL 8 が式の既定値を持つ普通の列へ出す <c>DEFAULT_GENERATED</c> を誤検出し
    /// （対照は <see cref="Import_DefaultGeneratedColumn_IsNotTreatedAsComputed"/> が固定）、
    /// 完全一致は不可視の生成列（<c>VIRTUAL GENERATED INVISIBLE</c>）を取りこぼす
    /// （このテストの <c>total_invisible</c> 列が固定）。
    /// </remarks>
    [Fact(
        DisplayName = "[Integration] MySQL: 生成列は IsComputed つきで取り込み、式の喪失を報告する"
    )]
    public async Task Import_GeneratedColumn_IsMarkedAndWarns()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            CREATE TABLE invoices (
                invoice_id int NOT NULL PRIMARY KEY,
                qty int NOT NULL,
                price decimal(18,2) NOT NULL,
                total_virtual decimal(21,2) GENERATED ALWAYS AS (qty * price) VIRTUAL,
                total_stored decimal(21,2) GENERATED ALWAYS AS (qty * price) STORED,
                total_invisible decimal(21,2) GENERATED ALWAYS AS (qty * price) VIRTUAL INVISIBLE
            );
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new MySqlSchemaImporter().ImportAsync(conn, Ct);

        var entity = result.Entities.Should().ContainSingle().Subject;
        entity
            .Columns.Where(c => c.IsComputed)
            .Select(c => c.Name)
            .Should()
            .BeEquivalentTo(["total_virtual", "total_stored", "total_invisible"]);

        // 主キーに入れられない仮想の生成列（不可視を含む）だけを、同期の計画の材料として持ち帰る
        result
            .VirtualGeneratedColumns.Select(c => $"{c.TableName}.{c.ColumnName}")
            .Should()
            .BeEquivalentTo(["invoices.total_virtual", "invoices.total_invisible"]);

        // 型は従来どおり（運ぶのは「書き込めない」事実だけ）
        entity.Columns.Single(c => c.Name == "total_stored").DataType.Should().Be("decimal(21,2)");

        var warnings = result
            .Warnings.Where(w => w.Kind == SchemaImportWarningKind.ComputedColumnExpressionLost)
            .ToList();
        warnings
            .Select(w => w.Subject)
            .Should()
            .BeEquivalentTo(["total_virtual", "total_stored", "total_invisible"]);
        // MySQL は式を持ち帰れる
        warnings.Should().OnlyContain(w => w.Detail.Contains("qty"));
    }

    /// <summary>
    /// 式の既定値（<c>DEFAULT CURRENT_TIMESTAMP</c>）を持つ普通の列が計算列扱いされないことを検証する
    /// </summary>
    /// <remarks>
    /// MySQL 8 はこの形の列へ <c>EXTRA = 'DEFAULT_GENERATED'</c> を出す。判定を部分一致にすると
    /// 誤検出し、普通の列が INSERT / UPDATE から外れて<b>値を入れられなくなる</b>。
    /// </remarks>
    [Fact(DisplayName = "[Integration] MySQL: DEFAULT CURRENT_TIMESTAMP の列は計算列にならない")]
    public async Task Import_DefaultGeneratedColumn_IsNotTreatedAsComputed()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            CREATE TABLE events (
                event_id int NOT NULL PRIMARY KEY,
                created_at datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
                updated_at datetime NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP
            );
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new MySqlSchemaImporter().ImportAsync(conn, Ct);

        result.Entities.Single().Columns.Should().OnlyContain(c => !c.IsComputed);
        result
            .Warnings.Should()
            .NotContain(w => w.Kind == SchemaImportWarningKind.ComputedColumnExpressionLost);
    }

    /// <summary>
    /// パーティション親テーブルは通常テーブルとして取り込まれ、パーティション定義の喪失が
    /// 警告として報告されることを検証する（PostgreSQL の <c>PartitionDefinitionLost</c> と同一種別）
    /// </summary>
    /// <remarks>
    /// 判定は <c>information_schema.PARTITIONS</c> の <c>PARTITION_NAME IS NOT NULL</c>
    /// （PostgreSQL の <c>relkind = 'p'</c> と同じ「カタログの事実で判定する」流儀。
    /// <c>TABLES.CREATE_OPTIONS</c> の <c>partitioned</c> 部分一致は将来のオプション追加に弱いため採らない）。
    /// 非パーティション表（<c>plain_sales</c>）は取り込むが警告しないことも合わせて確認する。
    /// </remarks>
    [Fact(
        DisplayName = "[Integration] MY4: パーティション親テーブルは通常テーブルとして取り込み、喪失を警告する"
    )]
    public async Task Import_PartitionedTable_IsImportedWithWarning()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            CREATE TABLE sales (
                id int NOT NULL,
                PRIMARY KEY (id)
            ) ENGINE=InnoDB
            PARTITION BY RANGE (id) (
                PARTITION p0 VALUES LESS THAN (100),
                PARTITION p1 VALUES LESS THAN MAXVALUE
            );
            CREATE TABLE plain_sales (
                id int NOT NULL PRIMARY KEY
            ) ENGINE=InnoDB;
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new MySqlSchemaImporter().ImportAsync(conn, Ct);

        result.Entities.Select(e => e.TableName).Should().BeEquivalentTo("sales", "plain_sales");

        // パーティション親の列・PK は普通に取り込まれる（意味モデルにパーティション定義が無いだけ）
        result
            .Entities.Single(e => e.TableName == "sales")
            .Columns.Select(c => c.Name)
            .Should()
            .BeEquivalentTo(["id"]);

        var warning = result.Warnings.Should().ContainSingle().Subject;
        warning.Kind.Should().Be(SchemaImportWarningKind.PartitionDefinitionLost);
        warning.TableName.Should().Be("sales");
    }

    /// <summary>表は見えるが列を 1 本も読めないユーザーで取り込むと、列なしの表として取り込んで告げる（T1）</summary>
    /// <remarks>
    /// MySQL は表単位の権限があれば表を <c>information_schema.TABLES</c> に見せるが、
    /// <c>COLUMNS</c> に見せる列は列を扱う権限（SELECT・INSERT・UPDATE・REFERENCES）のある列だけで、
    /// TRIGGER・DROP・INDEX・SHOW VIEW だけの権限では列が 0 本になる（実機で確認）。
    /// </remarks>
    [Fact(
        DisplayName = "[Integration] MY5: 列を読む権限の無いユーザーの取込は、列なしの表として取り込んで告げる"
    )]
    public async Task Import_TableWithoutReadableColumns_IsReported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ExecuteAsync("CREATE TABLE secret (id INT PRIMARY KEY, body TEXT);", Ct);
        var builder = new MySqlConnectionStringBuilder(fixture.ConnectionString);
        await fixture.ExecuteAsRootAsync(
            $"""
            DROP USER IF EXISTS 'trigger_only'@'%';
            CREATE USER 'trigger_only'@'%' IDENTIFIED BY 'Trigger#12345';
            GRANT TRIGGER ON `{builder.Database}`.secret TO 'trigger_only'@'%';
            """,
            Ct
        );

        try
        {
            builder.UserID = "trigger_only";
            builder.Password = "Trigger#12345";
            await using var conn = new MySqlConnection(builder.ConnectionString);
            await conn.OpenAsync(Ct);
            var result = await new MySqlSchemaImporter().ImportAsync(conn, Ct);

            result.Entities.Should().ContainSingle().Which.Columns.Should().BeEmpty();
            var warning = result.Warnings.Should().ContainSingle().Subject;
            warning.Kind.Should().Be(SchemaImportWarningKind.TableColumnsUnavailable);
            warning.TableName.Should().Be("secret");
        }
        finally
        {
            await fixture.ExecuteAsRootAsync("DROP USER IF EXISTS 'trigger_only'@'%';", Ct);
        }
    }

    /// <summary>ビューは取り込まず、ビューごとに ViewExcluded で名指しする（表示は種別ごとにまとめる）</summary>
    [Fact(DisplayName = "[Integration] MY6: ビューは取り込まずに名指しする")]
    public async Task Import_View_IsExcludedWithWarning()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ExecuteAsync(
            """
            CREATE TABLE customers (id INT PRIMARY KEY, name VARCHAR(50) NOT NULL);
            CREATE VIEW v_customers AS SELECT id, name FROM customers;
            """,
            Ct
        );

        try
        {
            await using var conn = await fixture.OpenConnectionAsync(Ct);
            var result = await new MySqlSchemaImporter().ImportAsync(conn, Ct);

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
    /// 図が持たない列の属性（自動採番・既定値・ON UPDATE・INVISIBLE・SRID・テーブルの既定と違う照合順序）を列ごとに名指しし、
    /// 既定値の事実を結果に持つ。値が NULL の既定値は告げない
    /// </summary>
    [Fact(DisplayName = "[Integration] MY7: 図が持たない列の属性を列ごとに名指しする")]
    public async Task Import_ColumnAttributes_AreReported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ExecuteAsync(
            """
            CREATE TABLE attrs (
                id INT AUTO_INCREMENT PRIMARY KEY,
                status VARCHAR(10) NOT NULL DEFAULT 'new',
                note VARCHAR(10) NULL DEFAULT NULL,
                created DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
                secret INT NULL INVISIBLE,
                pos POINT NOT NULL SRID 4326,
                code VARCHAR(10) CHARACTER SET latin1 COLLATE latin1_bin NULL
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new MySqlSchemaImporter().ImportAsync(conn, Ct);

        result
            .Warnings.Select(w => (w.Kind, w.Subject, w.Detail))
            .Should()
            .BeEquivalentTo([
                (SchemaImportWarningKind.AutoIncrementLost, "id", "AUTO_INCREMENT"),
                (SchemaImportWarningKind.ColumnDefaultLost, "status", "new"),
                (SchemaImportWarningKind.ColumnDefaultLost, "created", "CURRENT_TIMESTAMP"),
                (SchemaImportWarningKind.ColumnOnUpdateLost, "created", "CURRENT_TIMESTAMP"),
                (SchemaImportWarningKind.InvisibleColumnLost, "secret", ""),
                (SchemaImportWarningKind.SpatialReferenceIdLost, "pos", "4326"),
                (SchemaImportWarningKind.ColumnCollationLost, "code", "latin1_bin"),
            ]);
        result
            .ColumnDefaults.Select(d => (d.TableName, d.ColumnName, d.Expression))
            .Should()
            .BeEquivalentTo([
                ("attrs", "status", "new"),
                ("attrs", "created", "CURRENT_TIMESTAMP"),
            ]);
    }

    /// <summary>
    /// 前後に空白のある名前（テーブル名・列名・外部キー名・一意制約名）は、空白を除いて取り込み、名前ごとに告げる（N1）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] MY8: 前後に空白のある名前は空白を除いて取り込み、名前ごとに告げる"
    )]
    public async Task Import_PaddedNames_AreTrimmedAndReported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ExecuteAsync(
            """
            CREATE TABLE ` pad_parent` (id INT PRIMARY KEY);
            CREATE TABLE ` pad_child` (
                id INT PRIMARY KEY,
                `  col` INT,
                CONSTRAINT ` fk_pad` FOREIGN KEY (`  col`) REFERENCES ` pad_parent` (id),
                CONSTRAINT ` uq_pad` UNIQUE (`  col`)
            );
            """,
            Ct
        );
        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new MySqlSchemaImporter().ImportAsync(conn, Ct);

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
                (SchemaImportWarningKind.NameTrimmed, "pad_child", " pad_child", "pad_child"),
                (SchemaImportWarningKind.NameTrimmed, "pad_child", "  col", "col"),
                (SchemaImportWarningKind.NameTrimmed, "pad_child", " fk_pad", "fk_pad"),
                (SchemaImportWarningKind.NameTrimmed, "pad_child", " uq_pad", "uq_pad"),
            ]);
    }

    /// <summary>
    /// 名前に . を含むテーブルは、図に入れると別のテーブル（スキーマ Order の Lines）として読まれるので取り込まず、
    /// それを参照する外部キーを名指しし、近い名前のテーブルに何も混ざらない
    /// </summary>
    [Fact(
        DisplayName = "[Integration] MySQL: 名前に . を含むテーブルは取り込まず、参照する外部キーを名指しし、ほかの表に混ざらない"
    )]
    public async Task Import_DottedTableName_IsExcludedAndReferencingForeignKeysAreReported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ExecuteAsync(
            """
            CREATE TABLE `Lines` (id int NOT NULL PRIMARY KEY, qty int NULL) ENGINE=InnoDB;
            CREATE TABLE `Order.Lines` (
                id int NOT NULL PRIMARY KEY,
                code varchar(10) NOT NULL,
                note varchar(20) NULL,
                line_id int NULL,
                CONSTRAINT uq_dotted_code UNIQUE (code),
                CONSTRAINT fk_dotted_lines FOREIGN KEY (line_id) REFERENCES `Lines` (id)
            ) ENGINE=InnoDB COMMENT='dotted';
            CREATE TABLE `child` (
                id int NOT NULL PRIMARY KEY,
                dotted_id int NULL,
                CONSTRAINT fk_child_dotted FOREIGN KEY (dotted_id) REFERENCES `Order.Lines` (id)
            ) ENGINE=InnoDB;
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new MySqlSchemaImporter().ImportAsync(conn, Ct);

        DottedTableNameImportAssertions.ShouldExcludeDottedTable(result, "");
    }
}
