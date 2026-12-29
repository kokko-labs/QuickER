using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Npgsql;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.PostgreSql;
using QuickER.Tests.Integration;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>
/// PostgreSQL の取込忠実性（<c>format_type()</c> 由来の型表記・取込範囲・権限・警告）の統合テスト
/// </summary>
/// <remarks>
/// <see cref="PostgreSqlDdlRoundTripIntegrationTests"/> が「QuickER が作った DDL が往復するか」を見るのに対し、
/// こちらは「QuickER が作ったのではない実 DB」を取り込んだときに何が落ちるかを固定する。
/// </remarks>
[Trait("Category", "Integration")]
[Collection(PostgreSqlContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class PostgreSqlImportFidelityIntegrationTests(PostgreSqlContainerFixture fixture)
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>取込んだ型表記が正規型と往復するか、verbatim 併記でしか保てないか</summary>
    private enum Closure
    {
        /// <summary><c>TryParse</c> → <c>TryFormat</c> が同じ表記へ戻る（正規型で表せる）</summary>
        RoundTrips,

        /// <summary>
        /// 正規型で表せない＝型トークンだけでは復元できず、元の表記の保存は
        /// <c>CanonicalTypeTokenAttacher</c> の verbatim 併記に委ねる
        /// </summary>
        VerbatimOnly,
    }

    /// <summary>(列名, 作成する型, 取込で期待される表記, 正規型との関係)</summary>
    private sealed record TypeCase(
        string Column,
        string CreateType,
        string Expected,
        Closure Closure
    );

    /// <summary>
    /// PostgreSQL の代表型を実 DB で網羅し、取込が返す表記の「閉包」を固定する
    /// </summary>
    /// <remarks>
    /// 表の各行は (a) 期待表記そのもの と (b) その表記が正規型へ往復するか を同時に主張する。
    /// (b) を明示列挙にしてあるのは、新しい型・新しい正規化規則が「解析はできるが別の表記へ化ける」
    /// 状態で静かに入り込むのを防ぐため＝分類を変えるにはこの表を触るしかない。
    /// </remarks>
    private static readonly TypeCase[] TypeCases =
    [
        // --- 素通し（正規型で表せる） ---
        new("c_boolean", "boolean", "boolean", Closure.RoundTrips),
        new("c_smallint", "smallint", "smallint", Closure.RoundTrips),
        new("c_integer", "integer", "integer", Closure.RoundTrips),
        new("c_bigint", "bigint", "bigint", Closure.RoundTrips),
        new("c_real", "real", "real", Closure.RoundTrips),
        new("c_double", "double precision", "double precision", Closure.RoundTrips),
        new("c_money", "money", "money", Closure.RoundTrips),
        new("c_text", "text", "text", Closure.RoundTrips),
        new("c_bytea", "bytea", "bytea", Closure.RoundTrips),
        new("c_date", "date", "date", Closure.RoundTrips),
        new("c_uuid", "uuid", "uuid", Closure.RoundTrips),
        new("c_xml", "xml", "xml", Closure.RoundTrips),
        new("c_jsonb", "jsonb", "jsonb", Closure.RoundTrips),
        // json は正規型 Json の代表表記が jsonb のため往復しない（従来からの非対称）
        new("c_json", "json", "json", Closure.VerbatimOnly),
        // --- 文字列（character varying / character を短縮語彙へ） ---
        new("c_varchar_50", "varchar(50)", "varchar(50)", Closure.RoundTrips),
        new("c_varchar_bare", "varchar", "varchar", Closure.RoundTrips),
        new("c_char_10", "char(10)", "char(10)", Closure.RoundTrips),
        new("c_char_bare", "char", "char(1)", Closure.RoundTrips),
        new("c_bpchar", "bpchar(5)", "char(5)", Closure.RoundTrips),
        // --- 数値（スケール 0 は畳み、負のスケールは宣言どおり残す） ---
        new("c_numeric_10_2", "numeric(10,2)", "numeric(10,2)", Closure.RoundTrips),
        new("c_numeric_18_0", "numeric(18,0)", "numeric(18)", Closure.RoundTrips),
        new("c_numeric_bare", "numeric", "numeric", Closure.RoundTrips),
        new("c_numeric_10", "numeric(10)", "numeric(10)", Closure.RoundTrips),
        // 従来は numeric(10,2046)（information_schema が符号なしで返す生値）になり、
        // その表記は DDL として再適用すらできなかった
        new("c_numeric_neg", "numeric(10,-2)", "numeric(10,-2)", Closure.RoundTrips),
        // --- 日時（無修飾は既定精度 6・with time zone 側は従来語彙のまま） ---
        new("c_time", "time", "time(6)", Closure.RoundTrips),
        new("c_time_3", "time(3)", "time(3)", Closure.RoundTrips),
        new("c_timestamp", "timestamp", "timestamp(6)", Closure.RoundTrips),
        new("c_timestamp_3", "timestamp(3)", "timestamp(3)", Closure.RoundTrips),
        new("c_timestamptz", "timestamptz", "timestamptz(6)", Closure.RoundTrips),
        new("c_timestamptz_3", "timestamptz(3)", "timestamptz(3)", Closure.RoundTrips),
        // time with time zone は正規型 Time へ寄せるため、書き戻すと時間帯が落ちる
        new("c_timetz", "timetz", "time with time zone", Closure.VerbatimOnly),
        new("c_timetz_3", "time(3) with time zone", "time(3) with time zone", Closure.VerbatimOnly),
        // --- 正規型に対応する概念が無い型（従来は修飾ごと落ちていたものを含む） ---
        // 従来は長さを失って "bit" になり、それを ALTER で当てると実データが壊れた
        new("c_bit_8", "bit(8)", "bit(8)", Closure.VerbatimOnly),
        new("c_bit_bare", "bit", "bit(1)", Closure.VerbatimOnly),
        new("c_varbit_16", "bit varying(16)", "bit varying(16)", Closure.VerbatimOnly),
        new("c_varbit_bare", "bit varying", "bit varying", Closure.VerbatimOnly),
        new("c_interval", "interval", "interval", Closure.VerbatimOnly),
        new(
            "c_interval_dts3",
            "interval day to second(3)",
            "interval day to second(3)",
            Closure.VerbatimOnly
        ),
        new(
            "c_interval_ym",
            "interval year to month",
            "interval year to month",
            Closure.VerbatimOnly
        ),
        new("c_inet", "inet", "inet", Closure.VerbatimOnly),
        new("c_cidr", "cidr", "cidr", Closure.VerbatimOnly),
        new("c_macaddr", "macaddr", "macaddr", Closure.VerbatimOnly),
        new("c_point", "point", "point", Closure.VerbatimOnly),
        new("c_tsvector", "tsvector", "tsvector", Closure.VerbatimOnly),
        // --- 配列（従来は udt_name の _int4 / _varchar になり、後者は長さごと落ちていた） ---
        new("c_int_array", "integer[]", "integer[]", Closure.VerbatimOnly),
        new("c_varchar_array", "varchar(20)[]", "varchar(20)[]", Closure.VerbatimOnly),
        new("c_text_array", "text[]", "text[]", Closure.VerbatimOnly),
        new("c_numeric_array", "numeric(10,2)[]", "numeric(10,2)[]", Closure.VerbatimOnly),
        // --- ユーザー定義型・ドメイン（ドメインは基底型へ平坦化する） ---
        new("c_enum", "mood", "mood", Closure.VerbatimOnly),
        new("c_domain_vc", "email_dom", "varchar(320)", Closure.RoundTrips),
        new("c_domain_int", "pos_int", "integer", Closure.RoundTrips),
        new("c_domain_nested", "nested_dom", "varchar(320)", Closure.RoundTrips),
        new("c_domain_array", "email_dom[]", "varchar(320)[]", Closure.VerbatimOnly),
    ];

    /// <summary>
    /// 代表型を実 DB へ作成→取込し、(a) 期待表記であること (b) 正規型との関係が表の宣言どおりであること
    /// を検証する（閉包テスト）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] PG: 取込が返す型表記の閉包（期待表記・正規型と往復するか）を固定する"
    )]
    public async Task TypeClosure_ImportedNotationsMatchTableAndClassification()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        var cols = string.Join(",\n", TypeCases.Select(c => $"    \"{c.Column}\" {c.CreateType}"));
        await fixture.ExecuteAsync(
            $"""
            CREATE TYPE mood AS ENUM ('sad', 'ok', 'happy');
            CREATE DOMAIN email_dom AS varchar(320);
            CREATE DOMAIN pos_int AS integer;
            CREATE DOMAIN nested_dom AS email_dom;
            CREATE TABLE "types_all" (
            {cols}
            );
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        var table = result.Entities.Single(e => e.TableName == "types_all");
        var catalog = new PostgreSqlTypeCatalog();

        foreach (var (columnName, createType, expected, closure) in TypeCases)
        {
            var column = table.Columns.Single(c => c.Name == columnName);
            column.DataType.Should().Be(expected, $"列 {columnName}（{createType}）の取込型表記");

            var roundTrips =
                catalog.TryParse(column.DataType, out var canonical)
                && catalog.TryFormat(canonical, out var formatted)
                && DbTypeText.AreEquivalent(formatted, column.DataType);

            roundTrips
                .Should()
                .Be(
                    closure == Closure.RoundTrips,
                    $"取込型 '{column.DataType}'（列 {columnName}）の正規型との関係は表の宣言どおりであること"
                );
        }
    }

    /// <summary>
    /// 取込が返す全表記が DDL へ素通しで出せる安全な表記であることを検証する
    /// </summary>
    /// <remarks>
    /// 取込表記は <see cref="SqlTypeText"/> の構造的ホワイトリストを通らないと、その図から DDL も同期も
    /// 生成できなくなる（生成の入口で名指しの例外になる）。型表記を増やす変更が実 DB の列を
    /// 使えなくしていないかを、実際に取り込んだ表記で確かめる。
    /// </remarks>
    [Fact(DisplayName = "[Integration] PG: 取込が返す全型表記が SqlTypeText を通る")]
    public async Task ImportedNotations_AreSafeForDdl()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        var cols = string.Join(",\n", TypeCases.Select(c => $"    \"{c.Column}\" {c.CreateType}"));
        await fixture.ExecuteAsync(
            $"""
            CREATE TYPE mood AS ENUM ('sad', 'ok', 'happy');
            CREATE DOMAIN email_dom AS varchar(320);
            CREATE DOMAIN pos_int AS integer;
            CREATE DOMAIN nested_dom AS email_dom;
            CREATE TABLE "types_all" (
            {cols}
            );
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        foreach (var column in result.Entities.Single(e => e.TableName == "types_all").Columns)
        {
            SqlTypeText
                .IsSafe(column.DataType, DialectNames.PostgreSql)
                .Should()
                .BeTrue(
                    $"取込型 '{column.DataType}'（列 {column.Name}）は DDL へ出せる表記であること"
                );
        }
    }

    /// <summary>
    /// 列に何の権限も持たないロールで取り込んでも、列定義が落ちないことを検証する
    /// </summary>
    /// <remarks>
    /// <c>information_schema.columns</c> は「接続ロールがその列に何らかの権限を持つ行」しか返さないため、
    /// 旧実装ではこの構成が「列ゼロのテーブル」として静かに取り込まれていた（実 PostgreSQL 16 で
    /// information_schema は 0 行・pg_attribute は全列を返すことを確認済み）。
    /// </remarks>
    [Fact(DisplayName = "[Integration] PG: 列権限の無いロールでも列定義を取り込める")]
    public async Task Import_LowPrivilegeRole_StillReadsColumns()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            CREATE TABLE secret (id integer PRIMARY KEY, val varchar(30));
            DROP ROLE IF EXISTS lowpriv;
            CREATE ROLE lowpriv;
            GRANT USAGE ON SCHEMA public TO lowpriv;
            """,
            Ct
        );

        try
        {
            await using var conn = await fixture.OpenConnectionAsync(Ct);

            // SET ROLE で「テーブルへ何の権限も持たないロール」に成り代わって取り込む
            await using (var setRole = conn.CreateCommand())
            {
                setRole.CommandText = "SET ROLE lowpriv;";
                await setRole.ExecuteNonQueryAsync(Ct);
            }

            var result = await new PostgreSqlSchemaImporter().ImportAsync(
                conn,
                tableSchema: null,
                Ct
            );

            var table = result.Entities.Single(e => e.TableName == "secret");
            table
                .Columns.Select(c => (c.Name, c.DataType))
                .Should()
                .BeEquivalentTo([("id", "integer"), ("val", "varchar(30)")]);
            result
                .Warnings.Should()
                .BeEmpty("列が読めている以上、列なしテーブルの警告は出ないこと");
        }
        finally
        {
            await fixture.ExecuteAsync(
                "REVOKE USAGE ON SCHEMA public FROM lowpriv; DROP ROLE IF EXISTS lowpriv;",
                Ct
            );
        }
    }

    /// <summary>
    /// パーティション親テーブルを取り込み、その実体である子パーティションは取り込まないことを検証する
    /// </summary>
    [Fact(DisplayName = "[Integration] PG: パーティション親を取り込み、子パーティションは除外する")]
    public async Task Import_IncludesPartitionParent_ExcludesPartitions()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            CREATE TABLE sales (id integer NOT NULL, amount numeric(10,2)) PARTITION BY RANGE (id);
            CREATE TABLE sales_p1 PARTITION OF sales FOR VALUES FROM (1) TO (100);
            CREATE TABLE sales_p2 PARTITION OF sales FOR VALUES FROM (100) TO (200);
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        // 旧実装は relkind = 'r' で絞っていたため、親（'p'）が丸ごと落ちて図が空になっていた
        result.Entities.Select(e => e.TableName).Should().BeEquivalentTo("sales");

        // パーティション定義は意味モデルに無い＝この図から作る DDL はパーティションなしのテーブルになる
        var partitionWarning = result
            .Warnings.Should()
            .ContainSingle(w => w.Kind == SchemaImportWarningKind.PartitionDefinitionLost)
            .Subject;
        partitionWarning.TableName.Should().Be("sales");

        // 子パーティションは取り込まず、親の名前つきで名指しする（表示は種別ごとにまとめる）
        result
            .Warnings.Where(w => w.Kind == SchemaImportWarningKind.ChildPartitionExcluded)
            .Select(w => (w.TableName, w.Detail))
            .Should()
            .BeEquivalentTo([("sales_p1", "sales"), ("sales_p2", "sales")]);
        result.Warnings.Should().HaveCount(3);
        result
            .Entities.Single()
            .Columns.Select(c => (c.Name, c.DataType))
            .Should()
            .BeEquivalentTo([("id", "integer"), ("amount", "numeric(10,2)")]);
    }

    /// <summary>
    /// ドメイン型の列が基底型として取り込まれ、そのことが警告として報告されることを検証する
    /// </summary>
    [Fact(DisplayName = "[Integration] PG: ドメイン型は基底型へ平坦化し、警告として報告する")]
    public async Task Import_DomainColumn_FlattensToBaseTypeAndWarns()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            CREATE DOMAIN email_dom AS varchar(320) CHECK (VALUE LIKE '%@%');
            CREATE TABLE person (id integer PRIMARY KEY, mail email_dom);
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        result
            .Entities.Single()
            .Columns.Single(c => c.Name == "mail")
            .DataType.Should()
            .Be("varchar(320)");

        var warning = result.Warnings.Should().ContainSingle().Subject;
        warning.Kind.Should().Be(SchemaImportWarningKind.DomainTypeFlattened);
        warning.TableName.Should().Be("person");
        warning.Subject.Should().Be("mail");
        warning.Detail.Should().Be("email_dom");
    }

    /// <summary>
    /// 取込範囲（public スキーマ）の外を参照する外部キーが、リレーションにならず警告として報告されることを検証する
    /// </summary>
    [Fact(
        DisplayName = "[Integration] PG: 取込範囲外を参照する外部キーは除外し、警告として報告する"
    )]
    public async Task Import_ForeignKeyToOtherSchema_IsExcludedWithWarning()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            CREATE SCHEMA other_scope;
            CREATE TABLE other_scope.vendor (id integer PRIMARY KEY);
            CREATE TABLE po (
                id integer PRIMARY KEY,
                vendor_id integer REFERENCES other_scope.vendor (id)
            );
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

            result.Entities.Select(e => e.TableName).Should().BeEquivalentTo("po");
            result.Relationships.Should().BeEmpty("親テーブルが図に無いためリレーションは作れない");

            var warning = result.Warnings.Should().ContainSingle().Subject;
            warning.Kind.Should().Be(SchemaImportWarningKind.ForeignKeyOutsideScope);
            warning.TableName.Should().Be("po");
            warning.Detail.Should().Be("other_scope.vendor");
        }
        finally
        {
            // ResetSchemaAsync は public スキーマしか作り直さないため、自分で撤去する
            await fixture.ExecuteAsync("DROP SCHEMA other_scope CASCADE;", Ct);
        }
    }

    /// <summary>
    /// 範囲外を参照する同じ名前の外部キーが 2 つの表にあるとき、表ごとに 1 件ずつ報告し、
    /// 取り込まなかった表（大文字小文字の衝突で捨てた表）の外部キーは報告しないことを検証する
    /// </summary>
    /// <remarks>PostgreSQL の外部キー名は表ごとに一意なので、別の表なら同じ名前を付けられる。</remarks>
    [Fact(
        DisplayName = "[Integration] PG: 範囲外の外部キーは表ごとに報告し、捨てた表の分は報告しない"
    )]
    public async Task Import_OutOfScopeForeignKeys_AreReportedPerImportedTable()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            CREATE SCHEMA crm;
            CREATE TABLE crm.customers (id integer PRIMARY KEY);
            CREATE TABLE orders (id integer PRIMARY KEY, customer_id integer,
                CONSTRAINT fk_customer FOREIGN KEY (customer_id) REFERENCES crm.customers (id));
            CREATE TABLE invoices (id integer PRIMARY KEY, customer_id integer,
                CONSTRAINT fk_customer FOREIGN KEY (customer_id) REFERENCES crm.customers (id));
            CREATE TABLE "Dup" (id integer PRIMARY KEY);
            CREATE TABLE dup (id integer PRIMARY KEY, customer_id integer,
                CONSTRAINT fk_dup_customer FOREIGN KEY (customer_id) REFERENCES crm.customers (id));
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

            result
                .Warnings.Where(w => w.Kind == SchemaImportWarningKind.ForeignKeyOutsideScope)
                .Select(w => (w.TableName, w.Subject))
                .Should()
                .BeEquivalentTo([("orders", "fk_customer"), ("invoices", "fk_customer")]);
        }
        finally
        {
            await fixture.ExecuteAsync("DROP SCHEMA crm CASCADE;", Ct);
        }
    }

    /// <summary>
    /// 大文字小文字だけが違う同名テーブルを、列を混ぜずに片方だけ取り込み、警告として報告することを検証する
    /// </summary>
    [Fact(
        DisplayName = "[Integration] PG: 大文字小文字だけ違う同名テーブルは列を混ぜず片方を捨てて報告する"
    )]
    public async Task Import_TableNamesDifferingOnlyInCase_KeepsOneAndWarns()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            CREATE TABLE dup (lower_only integer);
            CREATE TABLE "Dup" (upper_only varchar(10));
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        // relname 昇順で先に来た "Dup" を採り、後着の dup は捨てる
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
    /// 同じテーブルに <see cref="SchemaNames"/> の規則で同じ名前の列（大文字小文字だけ違う列）があるとき、
    /// 後着を捨てて報告し、捨てた列の主キー印・説明が採った列へ混ざらないことを検証する
    /// </summary>
    [Fact(
        DisplayName = "[Integration] PG: 大文字小文字だけ違う同名の列は片方を捨てて報告し、捨てた列の主キー・説明を混ぜない"
    )]
    public async Task Import_ColumnNamesDifferingOnlyInCase_KeepsOneAndWarns()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            CREATE TABLE ct (id integer NOT NULL, "Dup" integer, dup integer NOT NULL, PRIMARY KEY (id, dup));
            COMMENT ON COLUMN ct.dup IS 'second';
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        // 宣言順（attnum）で先に来た "Dup" を採り、後着の dup は捨てる
        var entity = result.Entities.Should().ContainSingle().Subject;
        entity.Columns.Select(c => c.Name).Should().Equal("id", "Dup");

        var kept = entity.Columns.Single(c => c.Name == "Dup");
        kept.IsPrimaryKey.Should()
            .BeFalse("捨てた列 dup の主キー印が採った列 Dup へ混ざってはいけない");
        kept.Description.Should().BeEmpty("捨てた列の説明が採った列へ混ざってはいけない");

        var warning = result.Warnings.Should().ContainSingle().Subject;
        warning.Kind.Should().Be(SchemaImportWarningKind.ColumnNameCollision);
        warning.TableName.Should().Be("ct");
        warning.Subject.Should().Be("dup");
        warning.Detail.Should().Be("Dup");
    }

    /// <summary>
    /// 大文字小文字だけ違う列名の衝突で捨てた列の一意制約と外部キーが、採用した列へ付け替わらないことを検証する
    /// （主キーと説明と同じく、一意制約・外部キーの構成列も綴りまで一致で引き当てる）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] PG: 衝突で捨てた列の一意制約・外部キーは、採用した列へ付け替わらない"
    )]
    public async Task Import_ColumnNamesDifferingOnlyInCase_DoNotMoveConstraints()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            CREATE TABLE p (id integer PRIMARY KEY, "Dup" integer, dup integer UNIQUE);
            CREATE TABLE t (id integer PRIMARY KEY, "Dup" integer, dup integer UNIQUE REFERENCES p (id), r integer REFERENCES p (dup));
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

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

    /// <summary>
    /// DDL へ出せない型表記を持つ列を、取込完了時に名指しで報告することを検証する
    /// </summary>
    /// <remarks>
    /// 引用が要るユーザー定義型名（<c>"od;d"</c>）は <c>format_type()</c> が引用込みで返す。この表記は
    /// <see cref="SqlTypeText"/> を通らないため、図へ黙って入れると<b>後で DDL を叩いた瞬間に図全体が</b>
    /// 止まる。取込時点が一番早く分かる場所なので、そこで告げる（取込自体は成功させる）。
    /// </remarks>
    [Fact(DisplayName = "[Integration] PG: DDL へ出せない型表記は取込完了時に名指しで報告する")]
    public async Task Import_ColumnTypeNotEmittable_IsReported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            CREATE TYPE public."od;d" AS ENUM ('a', 'b');
            CREATE TABLE weird (id integer PRIMARY KEY, kind public."od;d");
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        // 取込自体は成功する（型を直せば使える図なので、取り込めないことにするほうが損失が大きい）
        var column = result
            .Entities.Single(e => e.TableName == "weird")
            .Columns.Single(c => c.Name == "kind");
        column.DataType.Should().Be("\"od;d\"");
        SqlTypeText.IsSafe(column.DataType, DialectNames.PostgreSql).Should().BeFalse();

        var warning = result
            .Warnings.Should()
            .ContainSingle(w => w.Kind == SchemaImportWarningKind.ColumnTypeNotEmittable)
            .Subject;
        warning.TableName.Should().Be("weird");
        warning.Subject.Should().Be("kind");
        warning.Detail.Should().Be("\"od;d\"");
    }

    /// <summary>
    /// 生成列（<c>GENERATED ALWAYS AS ... STORED</c>）が
    /// <see cref="QuickER.Model.Column.IsComputed"/> つきで取り込まれ、式の喪失が報告されることを検証する
    /// </summary>
    /// <remarks>
    /// 普通の列として取り込むと、生成 Repository の INSERT / UPDATE がその列を書きに行き
    /// 「生成列へは書き込めない」でそのテーブルへの全書き込みが失敗する。
    /// 既定値（<c>DEFAULT</c>）を持つだけの普通の列が巻き込まれないことも同じ図で確かめる
    /// （式は生成列も既定値も同じ <c>pg_attrdef</c> に載るため）。
    /// </remarks>
    [Fact(DisplayName = "[Integration] PG: 生成列は IsComputed つきで取り込み、式の喪失を報告する")]
    public async Task Import_GeneratedColumn_IsMarkedAndWarns()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            CREATE TABLE invoices (
                invoice_id integer PRIMARY KEY,
                qty integer NOT NULL,
                price numeric(18,2) NOT NULL,
                note text DEFAULT 'n/a',
                total numeric(21,2) GENERATED ALWAYS AS (qty * price) STORED
            );
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        var entity = result.Entities.Should().ContainSingle().Subject;
        entity.Columns.Where(c => c.IsComputed).Select(c => c.Name).Should().Equal("total");
        // 既定値を持つだけの列は計算列ではない（式の置き場が同じでも巻き込まない）
        entity.Columns.Single(c => c.Name == "note").IsComputed.Should().BeFalse();
        // 型は従来どおり（運ぶのは「書き込めない」事実だけ）
        entity.Columns.Single(c => c.Name == "total").DataType.Should().Be("numeric(21,2)");

        var warning = result
            .Warnings.Should()
            .ContainSingle(w => w.Kind == SchemaImportWarningKind.ComputedColumnExpressionLost)
            .Subject;
        warning.TableName.Should().Be("invoices");
        warning.Subject.Should().Be("total");
        // PostgreSQL は式を持ち帰れる
        warning.Detail.Should().Contain("qty").And.Contain("price");
    }

    /// <summary>
    /// 列を 1 本も持たない表（PostgreSQL は列なしの表を作れる）を、名指しで告知することを検証する
    /// </summary>
    /// <remarks>扱いの表の T1（取込＝箇所ごとの告知）を固定する。DDL は列なしの表を出せないため、黙って通さない。</remarks>
    [Fact(DisplayName = "列が 1 本も無い表は、表を名指しして告知する")]
    public async Task Import_TableWithoutColumns_IsReported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync("CREATE TABLE empty_table ();", Ct);

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        var warning = result.Warnings.Should().ContainSingle().Subject;
        warning.Kind.Should().Be(SchemaImportWarningKind.TableColumnsUnavailable);
        warning.TableName.Should().Be("empty_table");
    }

    /// <summary>
    /// ビュー・マテリアライズドビュー・外部テーブル・子パーティションは取り込まず、種別ごとに名指しする（段 2）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] PG: ビュー・MV・外部テーブル・子パーティションは取り込まずに名指しする"
    )]
    public async Task Import_ExcludedRelations_AreReported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        try
        {
            await fixture.ExecuteAsync(
                """
                CREATE TABLE base (id integer PRIMARY KEY);
                CREATE VIEW v_base AS SELECT id FROM base;
                CREATE MATERIALIZED VIEW mv_base AS SELECT id FROM base;
                CREATE EXTENSION IF NOT EXISTS postgres_fdw;
                CREATE SERVER probe_remote FOREIGN DATA WRAPPER postgres_fdw OPTIONS (dbname 'nowhere');
                CREATE FOREIGN TABLE ft_remote (id integer) SERVER probe_remote;
                CREATE TABLE sales (id integer PRIMARY KEY) PARTITION BY RANGE (id);
                CREATE TABLE sales_p0 PARTITION OF sales FOR VALUES FROM (0) TO (100);
                """,
                Ct
            );

            await using var conn = await fixture.OpenConnectionAsync(Ct);
            var result = await new PostgreSqlSchemaImporter().ImportAsync(
                conn,
                tableSchema: null,
                Ct
            );

            result.Entities.Select(e => e.TableName).Should().BeEquivalentTo("base", "sales");
            result
                .Warnings.Select(w => (w.Kind, w.TableName, w.Detail))
                .Should()
                .BeEquivalentTo([
                    (SchemaImportWarningKind.PartitionDefinitionLost, "sales", ""),
                    (SchemaImportWarningKind.ViewExcluded, "v_base", ""),
                    (SchemaImportWarningKind.MaterializedViewExcluded, "mv_base", ""),
                    (SchemaImportWarningKind.ExternalTableExcluded, "ft_remote", ""),
                    (SchemaImportWarningKind.ChildPartitionExcluded, "sales_p0", "sales"),
                ]);
        }
        finally
        {
            await fixture.ExecuteAsync(
                "DROP SERVER IF EXISTS probe_remote CASCADE; DROP EXTENSION IF EXISTS postgres_fdw CASCADE;",
                Ct
            );
        }
    }

    /// <summary>
    /// 子パーティションを直接参照する外部キーは ForeignKeyToExcludedTable で告げる（C9）。
    /// パーティション親を参照する外部キーはリレーションにし、PG が子パーティションへ複製した制約は告げない
    /// </summary>
    [Fact(
        DisplayName = "[Integration] PG: 子パーティションを参照する外部キーは告げ、親への外部キーの複製は告げない"
    )]
    public async Task Import_ForeignKeyToChildPartition_IsReported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        await fixture.ExecuteAsync(
            """
            CREATE TABLE sales (id integer PRIMARY KEY) PARTITION BY RANGE (id);
            CREATE TABLE sales_p0 PARTITION OF sales FOR VALUES FROM (0) TO (100);
            CREATE TABLE sales_p1 PARTITION OF sales FOR VALUES FROM (100) TO (200);
            CREATE TABLE to_partition (id integer PRIMARY KEY, sale_id integer CONSTRAINT fk_to_partition REFERENCES sales_p0 (id));
            CREATE TABLE to_parent (id integer PRIMARY KEY, sale_id integer CONSTRAINT fk_to_parent REFERENCES sales (id));
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        result
            .Relationships.Should()
            .ContainSingle()
            .Which.ConstraintName.Should()
            .Be("fk_to_parent");
        var warning = result
            .Warnings.Should()
            .ContainSingle(w => w.Kind == SchemaImportWarningKind.ForeignKeyToExcludedTable)
            .Subject;
        warning.TableName.Should().Be("to_partition");
        warning.Subject.Should().Be("fk_to_partition");
        warning.Detail.Should().Be("sales_p0");
        result
            .Warnings.Should()
            .NotContain(w => w.Kind == SchemaImportWarningKind.ForeignKeyOutsideScope);
    }

    /// <summary>
    /// 既定値と、指定した値も受け付ける自動採番（serial・BY DEFAULT）を列ごとに名指しし、既定値の事実を結果に持つ。
    /// serial の nextval は既定値として二重に告げず、ALWAYS の IDENTITY・生成列の式・値が NULL の既定値も既定値に数えない
    /// </summary>
    [Fact(
        DisplayName = "[Integration] PG: 既定値と自動採番（serial・BY DEFAULT は告知・ALWAYS は印）を列ごとに名指しする"
    )]
    public async Task Import_ColumnDefaultsAndIdentity_AreReportedOrMarked()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ExecuteAsync(
            """
            CREATE TABLE attrs (
                id serial PRIMARY KEY,
                code integer GENERATED BY DEFAULT AS IDENTITY,
                strict_id integer GENERATED ALWAYS AS IDENTITY,
                status varchar(10) NOT NULL DEFAULT 'new',
                note text DEFAULT NULL,
                vnote varchar(10) DEFAULT NULL,
                marker text DEFAULT 'NULL',
                created timestamptz NOT NULL DEFAULT now(),
                doubled integer GENERATED ALWAYS AS (code * 2) STORED
            );
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        result
            .Warnings.Where(w => w.Kind != SchemaImportWarningKind.ComputedColumnExpressionLost)
            .Select(w => (w.Kind, w.Subject, w.Detail))
            .Should()
            .BeEquivalentTo([
                (SchemaImportWarningKind.AutoIncrementLost, "id", "serial (public.attrs_id_seq)"),
                (
                    SchemaImportWarningKind.AutoIncrementLost,
                    "code",
                    "GENERATED BY DEFAULT AS IDENTITY"
                ),
                (SchemaImportWarningKind.ColumnDefaultLost, "status", "'new'::character varying"),
                (SchemaImportWarningKind.ColumnDefaultLost, "marker", "'NULL'::text"),
                (
                    SchemaImportWarningKind.IdentityColumnMarked,
                    "strict_id",
                    "GENERATED ALWAYS AS IDENTITY"
                ),
                (SchemaImportWarningKind.ColumnDefaultLost, "created", "now()"),
            ]);
        result
            .ColumnDefaults.Select(d => (d.ColumnName, d.Expression))
            .Should()
            .BeEquivalentTo([
                ("status", "'new'::character varying"),
                ("marker", "'NULL'::text"),
                ("created", "now()"),
            ]);

        // 指定した値を拒む IDENTITY（ALWAYS）にだけ印を付ける。BY DEFAULT・serial には付けない
        result
            .Entities.Single()
            .Columns.Where(c => c.IsIdentity)
            .Select(c => c.Name)
            .Should()
            .Equal("strict_id");
    }

    /// <summary>
    /// 前後に空白のある名前（テーブル名・列名・外部キー名・一意制約名）は、空白を除いて取り込み、名前ごとに告げる（N1）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] PG: 前後に空白のある名前は空白を除いて取り込み、名前ごとに告げる"
    )]
    public async Task Import_PaddedNames_AreTrimmedAndReported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ExecuteAsync(
            """
            CREATE TABLE " pad_parent" (id integer PRIMARY KEY);
            CREATE TABLE "pad_child " (
                id integer PRIMARY KEY,
                "  col" integer,
                CONSTRAINT " fk_pad" FOREIGN KEY ("  col") REFERENCES " pad_parent" (id),
                CONSTRAINT "uq_pad " UNIQUE ("  col")
            );
            """,
            Ct
        );
        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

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
    /// 名前に . を含むテーブルは、図に入れると別のテーブル（スキーマ Order の Lines）として読まれるので取り込まず、
    /// それを参照する外部キーを名指しし、近い名前のテーブルに何も混ざらない
    /// </summary>
    [Fact(
        DisplayName = "[Integration] PG: 名前に . を含むテーブルは取り込まず、参照する外部キーを名指しし、ほかの表に混ざらない"
    )]
    public async Task Import_DottedTableName_IsExcludedAndReferencingForeignKeysAreReported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ExecuteAsync(
            """
            CREATE TABLE "Lines" (id integer PRIMARY KEY, qty integer);
            CREATE TABLE "Order.Lines" (
                id integer PRIMARY KEY,
                code varchar(10) NOT NULL CONSTRAINT uq_dotted_code UNIQUE,
                note varchar(20),
                line_id integer CONSTRAINT fk_dotted_lines REFERENCES "Lines" (id)
            );
            CREATE TABLE child (
                id integer PRIMARY KEY,
                dotted_id integer CONSTRAINT fk_child_dotted REFERENCES "Order.Lines" (id)
            );
            COMMENT ON TABLE "Order.Lines" IS 'dotted';
            """,
            Ct
        );

        await using var conn = await fixture.OpenConnectionAsync(Ct);
        var result = await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema: null, Ct);

        DottedTableNameImportAssertions.ShouldExcludeDottedTable(result, "");
    }

    /// <summary>図のスキーマの名前を渡した取込の行（既定のスキーマは <c>public</c>）</summary>
    public static TheoryData<TableSchemaImportRow> TableSchemaRows() =>
        [
            new TableSchemaImportRow("none", true, ["sales"], null, ["t"]),
            new TableSchemaImportRow("own-schema", true, ["sales", "hr"], "sales", ["t"]),
            new TableSchemaImportRow("other-case", true, ["sales"], "Sales", null),
            new TableSchemaImportRow("both-cases", true, ["sales", "Sales"], "Sales", ["t"]),
            new TableSchemaImportRow("explicit-default", true, ["sales"], "public", ["t"]),
            new TableSchemaImportRow("needs-quoting", true, ["a\"b'c"], "a\"b'c", ["t"]),
            new TableSchemaImportRow("missing", true, ["sales"], "missing", null),
            new TableSchemaImportRow("system-pg-catalog", true, [], "pg_catalog", null),
            new TableSchemaImportRow(
                "system-information-schema",
                true,
                [],
                "information_schema",
                null
            ),
        ];

    [Theory(
        DisplayName = "[Integration] PG: 図のスキーマの表だけを修飾なしで取り込む。無いスキーマは名指しして止まる"
    )]
    [MemberData(nameof(TableSchemaRows))]
    public async Task Import_TableSchema_DecidesImportedTables(TableSchemaImportRow row)
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        try
        {
            await fixture.ExecuteAsync("CREATE TABLE public.t (in_public integer);", Ct);

            for (var i = 0; i < row.Schemas.Length; i++)
            {
                var quoted = Quote(row.Schemas[i]);
                await fixture.ExecuteAsync(
                    $"DROP SCHEMA IF EXISTS {quoted} CASCADE; CREATE SCHEMA {quoted}; "
                        + $"CREATE TABLE {quoted}.t (in_{i} integer);",
                    Ct
                );
            }

            await using var conn = await fixture.OpenConnectionAsync(Ct);
            await TableSchemaImportAssertions.ShouldMatchAsync(
                row,
                async tableSchema =>
                {
                    var result = await new PostgreSqlSchemaImporter().ImportAsync(
                        conn,
                        tableSchema,
                        Ct
                    );
                    var index = Array.IndexOf(row.Schemas, tableSchema);
                    result
                        .Entities.Single()
                        .Columns.Single()
                        .Name.Should()
                        .Be(index < 0 ? "in_public" : $"in_{index}", "同じ名前の別の表でないこと");
                    return result;
                }
            );
        }
        finally
        {
            foreach (var schema in row.Schemas)
            {
                await fixture.ExecuteAsync(
                    $"DROP SCHEMA IF EXISTS {Quote(schema)} CASCADE;",
                    CancellationToken.None
                );
            }
        }
    }

    [Fact(
        DisplayName = "[Integration] PG: 図のスキーマの表の取込は、同じ表を public に置いて指定なしで取り込んだ結果と同じで、public の同じ名前の表が混ざらない"
    )]
    public async Task Import_TableSchema_ReadsTheSameAsDefaultSchema()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        const string dropSchemas =
            "DROP SCHEMA IF EXISTS sales CASCADE; DROP SCHEMA IF EXISTS hr CASCADE;";

        try
        {
            await fixture.ResetSchemaAsync(Ct);
            await fixture.ExecuteAsync(dropSchemas, Ct);
            await fixture.ExecuteAsync(AllKindsSql("public"), Ct);
            var expected = await DescribeAsync(tableSchema: null);
            expected.Should().Contain(line => line.StartsWith("warning ForeignKeyOutsideScope"));
            expected.Should().Contain(line => line.StartsWith("objects child"));

            await fixture.ResetSchemaAsync(Ct);
            await fixture.ExecuteAsync(dropSchemas + " CREATE SCHEMA sales;", Ct);
            await fixture.ExecuteAsync(AllKindsSql("sales"), Ct);
            await fixture.ExecuteAsync(
                """
                CREATE TABLE public.parent (
                    id integer CONSTRAINT pk_parent PRIMARY KEY,
                    code integer NOT NULL CONSTRAINT uq_parent UNIQUE,
                    decoy integer NOT NULL DEFAULT 1
                );
                CREATE TABLE public.child (
                    a integer NOT NULL,
                    b integer CONSTRAINT pk_child PRIMARY KEY,
                    parent_id integer NOT NULL CONSTRAINT fk_child REFERENCES public.parent (code)
                );
                CREATE INDEX ix_child ON public.child (a);
                COMMENT ON TABLE public.parent IS 'decoy';
                COMMENT ON COLUMN public.child.a IS 'decoy';
                """,
                Ct
            );

            (await DescribeAsync("sales")).Should().Equal(expected);
        }
        finally
        {
            await fixture.ExecuteAsync(dropSchemas, CancellationToken.None);
        }

        async Task<IReadOnlyList<string>> DescribeAsync(string? tableSchema)
        {
            await using var conn = await fixture.OpenConnectionAsync(Ct);
            return TableSchemaImportAssertions.Describe(
                await new PostgreSqlSchemaImporter().ImportAsync(conn, tableSchema, Ct)
            );
        }
    }

    /// <summary>取込が読む種類の物を 1 つずつスキーマ <paramref name="schema"/> に作る文（範囲の外の表はスキーマ hr）</summary>
    private static string AllKindsSql(string schema) =>
        $"""
            CREATE SCHEMA hr;
            CREATE TABLE hr.outside (id integer PRIMARY KEY);
            CREATE TABLE {schema}.parent (
                id integer CONSTRAINT pk_parent PRIMARY KEY,
                code varchar(20) NOT NULL CONSTRAINT uq_parent UNIQUE,
                qty integer NOT NULL DEFAULT 0 CONSTRAINT ck_qty CHECK (qty >= 0),
                twice integer GENERATED ALWAYS AS (qty * 2) STORED
            );
            CREATE TABLE {schema}.child (
                a integer NOT NULL,
                b integer NOT NULL,
                parent_id integer NOT NULL
                    CONSTRAINT fk_child REFERENCES {schema}.parent (id) ON DELETE CASCADE,
                outside_id integer CONSTRAINT fk_outside REFERENCES hr.outside (id),
                seq integer GENERATED ALWAYS AS IDENTITY,
                CONSTRAINT pk_child PRIMARY KEY (b, a)
            );
            CREATE TABLE hr.outside_child (
                id integer PRIMARY KEY,
                parent_id integer CONSTRAINT fk_from_outside REFERENCES {schema}.parent (id)
            );
            CREATE INDEX ix_child ON {schema}.child (parent_id) WHERE a > 0;
            CREATE TABLE {schema}.ranged (id integer, d integer) PARTITION BY RANGE (d);
            CREATE TABLE {schema}.ranged_1 PARTITION OF {schema}.ranged FOR VALUES FROM (0) TO (10);
            CREATE TABLE {schema}."dot.ted" (id integer PRIMARY KEY);
            CREATE MATERIALIZED VIEW {schema}.parent_ids AS SELECT id FROM {schema}.parent;
            CREATE FUNCTION {schema}.touch() RETURNS trigger LANGUAGE plpgsql
                AS 'BEGIN RETURN NEW; END';
            CREATE TRIGGER tr_child BEFORE INSERT ON {schema}.child
                FOR EACH ROW EXECUTE FUNCTION {schema}.touch();
            COMMENT ON TABLE {schema}.parent IS 'parent table';
            COMMENT ON COLUMN {schema}.child.a IS 'child column';
            """;

    private static string Quote(string name) =>
        $"\"{name.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
}
