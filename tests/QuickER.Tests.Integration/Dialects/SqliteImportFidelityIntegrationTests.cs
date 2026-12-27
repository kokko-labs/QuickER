using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Provider;
using QuickER.Provider.Sqlite;
using QuickER.Tests.Integration;
using QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>
/// SQLite の取込忠実性（仮想テーブル・付属表（シャドウテーブル）の除外）の統合テスト
/// </summary>
/// <remarks>
/// <see cref="SqliteDdlRoundTripIntegrationTests"/> が「QuickER が作った DDL が往復するか」を見るのに対し、
/// こちらは「QuickER が作ったのではない実 DB」（FTS5 / R*Tree の仮想テーブルを含む）を取り込んだときに
/// 何が落ちるかを固定する。SQLite はインプロセス（Microsoft.Data.Sqlite）のため Docker を使わず、
/// CI（windows-latest・Docker なし）でも常時実行される。
/// </remarks>
[Trait("Category", "Integration")]
public sealed partial class SqliteImportFidelityIntegrationTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>
    /// FTS5 仮想テーブルは本体・付属表（シャドウテーブル）ともに取り込まれず、
    /// 本体 1 件だけの <see cref="SchemaImportWarningKind.VirtualTableExcluded"/> 警告が出る
    /// </summary>
    [Fact(
        DisplayName = "[Integration] FTS5 仮想テーブルは本体・付属表ともに取り込まれず警告 1 件が出る"
    )]
    public async Task Import_Fts5VirtualTable_ExcludedWithSingleWarning()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE customers (
    id INTEGER PRIMARY KEY,
    name TEXT NOT NULL
);
CREATE VIRTUAL TABLE docs USING fts5(title, body);
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        // 通常テーブルだけが載る＝仮想テーブル本体（docs）・付属表（docs_data 等）は 1 つも載らない
        result.Entities.Select(e => e.TableName).Should().BeEquivalentTo(["customers"]);

        // 付属表の分の警告は出ず、本体 1 件だけが代表する
        result
            .Warnings.Should()
            .ContainSingle(w => w.Kind == SchemaImportWarningKind.VirtualTableExcluded)
            .Which.TableName.Should()
            .Be("docs");
    }

    /// <summary>
    /// R*Tree 仮想テーブルも FTS5 と同じ規則で除外される
    /// </summary>
    [Fact(
        DisplayName = "[Integration] R*Tree 仮想テーブルは本体・付属表ともに取り込まれず警告 1 件が出る"
    )]
    public async Task Import_RTreeVirtualTable_ExcludedWithSingleWarning()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE customers (
    id INTEGER PRIMARY KEY,
    name TEXT NOT NULL
);
CREATE VIRTUAL TABLE geo USING rtree(id, minx, maxx, miny, maxy);
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result.Entities.Select(e => e.TableName).Should().BeEquivalentTo(["customers"]);

        result
            .Warnings.Should()
            .ContainSingle(w => w.Kind == SchemaImportWarningKind.VirtualTableExcluded)
            .Which.TableName.Should()
            .Be("geo");
    }

    /// <summary>
    /// FTS5 / R*Tree が同じ DB に混在しても、それぞれ独立に本体だけが名指しされる
    /// （通常テーブル・外部キーを持つ図の取込フローが仮想テーブルの混在で崩れないことも兼ねて確認する）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] 仮想テーブルが複数・通常テーブルの FK と混在しても各本体だけが警告される"
    )]
    public async Task Import_MultipleVirtualTablesWithOrdinaryForeignKey_ExcludesEachBodyOnly()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE customers (
    id INTEGER PRIMARY KEY,
    name TEXT NOT NULL
);
CREATE TABLE notes (
    id INTEGER PRIMARY KEY,
    customer_id INTEGER NOT NULL REFERENCES customers(id),
    body TEXT
);
CREATE VIRTUAL TABLE docs USING fts5(title, body);
CREATE VIRTUAL TABLE geo USING rtree(id, minx, maxx, miny, maxy);
CREATE INDEX idx_customers_name ON customers(name);
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        // 仮想テーブル本体・付属表は 1 つも通常テーブルに混ざらない
        result.Entities.Select(e => e.TableName).Should().BeEquivalentTo(["customers", "notes"]);

        // 通常テーブルの FK・インデックスは仮想テーブルの混在に影響されず取り込まれる
        result.Relationships.Should().ContainSingle();
        result
            .AuxiliaryObjects.Should()
            .Contain(a => a.Name == "idx_customers_name" && a.TableName == "customers");

        // 警告は仮想テーブル本体 2 件のみ（付属表 8 個分は 1 つも積まれない）
        result.Warnings.Should().HaveCount(2);
        result
            .Warnings.Where(w => w.Kind == SchemaImportWarningKind.VirtualTableExcluded)
            .Select(w => w.TableName)
            .Should()
            .BeEquivalentTo(["docs", "geo"]);
    }

    /// <summary>通常テーブルだけの DB では警告 0 件・従来と同一の取込結果になる（回帰なし）</summary>
    [Fact(DisplayName = "[Integration] 仮想テーブルが無い DB では警告が出ない（回帰なし）")]
    public async Task Import_NoVirtualTables_NoWarnings()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE customers (
    id INTEGER PRIMARY KEY,
    name TEXT NOT NULL
);
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result.Entities.Select(e => e.TableName).Should().BeEquivalentTo(["customers"]);
        result.Warnings.Should().BeEmpty();
    }

    /// <summary>
    /// 生成列（<c>GENERATED ALWAYS AS</c>）が取り込まれ、
    /// <see cref="QuickER.Model.Column.IsComputed"/> つきで報告されることを検証する
    /// </summary>
    /// <remarks>
    /// <c>PRAGMA table_info</c> は生成列を 1 行も返さない（実測）。列挙を <c>table_xinfo</c> へ替える前は
    /// 生成列が<b>列ごと図から消えて</b>いた。式は PRAGMA から取れないため警告の <c>Detail</c> は空になる。
    /// </remarks>
    [Fact(
        DisplayName = "[Integration] SQLite: 生成列は IsComputed つきで取り込み、式の喪失を報告する"
    )]
    public async Task Import_GeneratedColumn_IsMarkedAndWarns()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE invoices (
    invoice_id INTEGER PRIMARY KEY,
    qty INTEGER NOT NULL,
    price REAL NOT NULL,
    total_stored REAL GENERATED ALWAYS AS (qty * price) STORED,
    total_virtual REAL GENERATED ALWAYS AS (qty * price) VIRTUAL
);
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        var entity = result.Entities.Should().ContainSingle().Subject;

        // 生成列も列として取り込まれる（table_info では 1 行も返らず、丸ごと消えていた）
        entity
            .Columns.Select(c => c.Name)
            .Should()
            .Equal("invoice_id", "qty", "price", "total_stored", "total_virtual");
        entity
            .Columns.Where(c => c.IsComputed)
            .Select(c => c.Name)
            .Should()
            .Equal("total_stored", "total_virtual");
        entity.Columns.Single(c => c.Name == "qty").IsComputed.Should().BeFalse();

        var warnings = result
            .Warnings.Where(w => w.Kind == SchemaImportWarningKind.ComputedColumnExpressionLost)
            .ToList();
        warnings.Select(w => w.Subject).Should().Equal("total_stored", "total_virtual");
        warnings.Should().OnlyContain(w => w.TableName == "invoices");
        // SQLite は PRAGMA から式を取れない＝Detail は空（表示側が式なしの文面へ振り分ける）
        warnings.Should().OnlyContain(w => w.Detail.Length == 0);
    }

    /// <summary>生成列を持たない DB では計算列の警告が出ないことを検証する（回帰なし）</summary>
    [Fact(DisplayName = "[Integration] SQLite: 生成列が無ければ計算列の警告は出ない")]
    public async Task Import_NoGeneratedColumn_NoComputedWarning()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            "CREATE TABLE plain (id INTEGER PRIMARY KEY, qty INTEGER NOT NULL);",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result.Entities.Single().Columns.Should().OnlyContain(c => !c.IsComputed);
        result.Warnings.Should().BeEmpty();
    }

    /// <summary>
    /// テーブル名にドットを含む DB でも取込が例外にならず、そのテーブルを外して名指しし、ほかのテーブルは取り込む（SL1）
    /// </summary>
    /// <remarks>
    /// PRAGMA の引数へ <see cref="SqliteIdentifier.Quote"/>（ドット分割クォート）を渡すと
    /// <c>PRAGMA table_xinfo("a"."b")</c> のように誤って 2 分割クォートされ、取込全体が例外で失敗していた。
    /// PRAGMA の引数は「ドットも含めた 1 つの識別子」のため <see cref="SqliteIdentifier.QuoteSimple"/> を使う。
    /// 名前にドットを含むテーブルは PRAGMA を読む前に外すので、いまはドットを含む名前が PRAGMA へ届かない
    /// （<see cref="SqliteIdentifier.QuoteSimple"/> は二重の守りとして残す）。
    /// </remarks>
    [Fact(
        DisplayName = "[Integration] SQLite: テーブル名にドットを含む DB でも取込が例外にならず、そのテーブルは外して名指しする"
    )]
    public async Task Import_TableNameContainingDot_DoesNotThrow()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE ""a.b"" (
    id INTEGER PRIMARY KEY,
    name TEXT NOT NULL
);
CREATE TABLE customers (
    id INTEGER PRIMARY KEY,
    name TEXT NOT NULL
);
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result.Entities.Select(e => e.TableName).Should().Equal("customers");
        result.Entities.Single().Columns.Select(c => c.Name).Should().Equal("id", "name");
        result
            .Warnings.Should()
            .Equal(new SchemaImportWarning(SchemaImportWarningKind.DottedTableNameExcluded, "a.b"));
    }

    /// <summary>
    /// 参照先テーブルが実在しない FK は、リレーションを作らず <see cref="SchemaImportWarningKind.ForeignKeyOutsideScope"/>
    /// で告げる（SL4）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] SQLite: 参照先が実在しない FK は警告を出しリレーションを作らない"
    )]
    public async Task Import_ForeignKeyToMissingTable_WarnsAndExcludesRelationship()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE child (
    id INTEGER PRIMARY KEY,
    ghost_id INTEGER REFERENCES ghost(id)
);
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result.Entities.Select(e => e.TableName).Should().BeEquivalentTo(["child"]);
        result.Relationships.Should().BeEmpty();

        var warning = result
            .Warnings.Should()
            .ContainSingle(w => w.Kind == SchemaImportWarningKind.ForeignKeyOutsideScope)
            .Subject;
        warning.TableName.Should().Be("child");
        warning.Detail.Should().Be("ghost");
    }

    /// <summary>
    /// 複合 FK で参照先テーブルが実在しない場合も、構成列ごとにではなく FK 単位で警告 1 件にまとまる（SL4）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] SQLite: 複合 FK で参照先が実在しない場合も警告は 1 件にまとまる"
    )]
    public async Task Import_CompositeForeignKeyToMissingTable_WarnsOnce()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE child (
    a INTEGER NOT NULL,
    b INTEGER NOT NULL,
    PRIMARY KEY (a, b),
    FOREIGN KEY (a, b) REFERENCES ghost(x, y)
);
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result.Relationships.Should().BeEmpty();
        result
            .Warnings.Should()
            .ContainSingle(w => w.Kind == SchemaImportWarningKind.ForeignKeyOutsideScope)
            .Which.TableName.Should()
            .Be("child");
    }

    /// <summary>
    /// 取り込まなかった親への外部キーを、親が DB にあって取込が外した表か範囲の外かで告げ分けることを検証する
    /// </summary>
    /// <remarks>
    /// <para>
    /// DB にあるかは SQLite と同じ名前の規則（ASCII だけ大文字小文字を無視し、前後の空白を除かない）で引く。取り込んだ表と
    /// ASCII の外の大文字小文字・前後の空白だけ違う DB に無い親は範囲の外（<see cref="SchemaImportWarningKind.ForeignKeyOutsideScope"/>）、
    /// 名前の衝突で捨てた双子とその ASCII の大文字小文字違いは外した表（<see cref="SchemaImportWarningKind.ForeignKeyToExcludedTable"/>）。
    /// 図の名前の規則（<c>SchemaNames</c>）で引くと、行 non-ascii-case-of-imported・padded-of-imported が外した表と告げて赤になる
    /// （6 回目の効果測定の 6XSB7・台帳の項目 m6-xsb7）。
    /// </para>
    /// </remarks>
    [Theory(
        DisplayName = "[Integration] SQLite: 取り込まなかった親への外部キーは、親が DB にあって外した表か範囲の外かを SQLite の名前の規則で告げ分ける"
    )]
    [InlineData(
        "missing",
        "CREATE TABLE p (id INTEGER PRIMARY KEY);"
            + "CREATE TABLE child (id INTEGER PRIMARY KEY, r INTEGER REFERENCES ghost (id));",
        "ghost",
        false
    )]
    [InlineData(
        "non-ascii-case-of-imported",
        "CREATE TABLE \"Äb\" (id INTEGER PRIMARY KEY);"
            + "CREATE TABLE child (id INTEGER PRIMARY KEY, r INTEGER REFERENCES \"äb\" (id));",
        "äb",
        false
    )]
    [InlineData(
        "padded-of-imported",
        "CREATE TABLE p (id INTEGER PRIMARY KEY);"
            + "CREATE TABLE child (id INTEGER PRIMARY KEY, r INTEGER REFERENCES \" p\" (id));",
        " p",
        false
    )]
    [InlineData(
        "discarded-case-twin",
        "CREATE TABLE \"Äb\" (id INTEGER PRIMARY KEY);CREATE TABLE \"äb\" (id INTEGER PRIMARY KEY);"
            + "CREATE TABLE child (id INTEGER PRIMARY KEY, r INTEGER REFERENCES \"äb\" (id));",
        "äb",
        true
    )]
    [InlineData(
        "discarded-case-twin-ascii-variant",
        "CREATE TABLE \"Äb\" (id INTEGER PRIMARY KEY);CREATE TABLE \"äb\" (id INTEGER PRIMARY KEY);"
            + "CREATE TABLE child (id INTEGER PRIMARY KEY, r INTEGER REFERENCES \"äB\" (id));",
        "äB",
        true
    )]
    [InlineData(
        "discarded-padded-twin",
        "CREATE TABLE \" p\" (id INTEGER PRIMARY KEY);CREATE TABLE p (id INTEGER PRIMARY KEY);"
            + "CREATE TABLE child (id INTEGER PRIMARY KEY, r INTEGER REFERENCES p (id));",
        "p",
        true
    )]
    public async Task Import_ForeignKeyToParentNotImported_IsClassifiedBySqliteNameRules(
        string form,
        string ddl,
        string detail,
        bool parentExcluded
    )
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(ddl, Ct);

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result.Relationships.Should().BeEmpty(because: form);
        result
            .Warnings.Where(w =>
                w.Kind
                    is SchemaImportWarningKind.ForeignKeyToExcludedTable
                        or SchemaImportWarningKind.ForeignKeyOutsideScope
            )
            .Select(w => (w.Kind, w.TableName, w.Detail))
            .Should()
            .Equal(
                [
                    (
                        parentExcluded
                            ? SchemaImportWarningKind.ForeignKeyToExcludedTable
                            : SchemaImportWarningKind.ForeignKeyOutsideScope,
                        "child",
                        detail
                    ),
                ],
                because: form
            );
    }

    /// <summary>
    /// 親の列を 1 列でも解決できない外部キーは、解けた構成列もリレーションにせず、子の表に 1 件だけ告げる（5 回目の効果測定の 5XSB1）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 解けない列の位置（複合の 2 列目・1 列目）と原因（衝突で捨てた双子の列・無い列・暗黙の参照の列の数の食い違いの両向き）を水準にする。
    /// 解けた列だけをリレーションにすると、図が DB に無い一部の列の外部キーを持ち、DDL・差分がそれを正として扱う。
    /// </para>
    /// <para>
    /// 暗黙の参照の列の数の食い違いと無い列は、SQLite が書き込みと <c>PRAGMA foreign_key_check</c> で「foreign key mismatch」として断るので、
    /// 同期の期待の行（実行器の外部キーの検査を通る）でなくここで見る。複合の 2 列目の双子は期待の行
    /// <c>realdb-rebuild-skipped-when-import-discarded-fk-to-case-twin-column-composite-*</c> も流す。
    /// </para>
    /// </remarks>
    [Theory(
        DisplayName = "[Integration] SQLite: 親の列を 1 列でも解けない外部キーは、どの構成列もリレーションにせず子の表に 1 件告げる"
    )]
    [InlineData(
        "composite-twin-second",
        "CREATE TABLE p (id INTEGER PRIMARY KEY, a INTEGER, \"Ä\" INTEGER, \"ä\" INTEGER, UNIQUE (a, \"ä\"));"
            + "CREATE TABLE t (id INTEGER PRIMARY KEY, x INTEGER, y INTEGER, FOREIGN KEY (x, y) REFERENCES p (a, \"ä\"));",
        "p.ä"
    )]
    [InlineData(
        "composite-twin-first",
        "CREATE TABLE p (id INTEGER PRIMARY KEY, a INTEGER, \"Ä\" INTEGER, \"ä\" INTEGER, UNIQUE (\"ä\", a));"
            + "CREATE TABLE t (id INTEGER PRIMARY KEY, x INTEGER, y INTEGER, FOREIGN KEY (x, y) REFERENCES p (\"ä\", a));",
        "p.ä"
    )]
    [InlineData(
        "composite-missing-second",
        "CREATE TABLE p (id INTEGER PRIMARY KEY, a INTEGER, UNIQUE (a, id));"
            + "CREATE TABLE t (id INTEGER PRIMARY KEY, x INTEGER, y INTEGER, FOREIGN KEY (x, y) REFERENCES p (a, zz));",
        "p.zz"
    )]
    [InlineData(
        "implicit-child-longer",
        "CREATE TABLE p (id INTEGER PRIMARY KEY);"
            + "CREATE TABLE t (id INTEGER PRIMARY KEY, x INTEGER, y INTEGER, FOREIGN KEY (x, y) REFERENCES p);",
        "p"
    )]
    [InlineData(
        "implicit-child-shorter",
        "CREATE TABLE p (a INTEGER NOT NULL, b INTEGER NOT NULL, PRIMARY KEY (a, b));"
            + "CREATE TABLE t (id INTEGER PRIMARY KEY, x INTEGER, FOREIGN KEY (x) REFERENCES p);",
        "p"
    )]
    public async Task Import_ForeignKeyWithUnresolvableParentColumn_ImportsNoPartOfIt(
        string form,
        string ddl,
        string detail
    )
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(ddl, Ct);

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result.Relationships.Should().BeEmpty(because: form);
        result
            .Warnings.Where(w =>
                w.Kind
                    is SchemaImportWarningKind.ForeignKeyToExcludedTable
                        or SchemaImportWarningKind.ForeignKeyOutsideScope
            )
            .Select(w => (w.Kind, w.TableName, w.Detail))
            .Should()
            .Equal(
                [(SchemaImportWarningKind.ForeignKeyToExcludedTable, "t", detail)],
                because: form
            );
    }

    /// <summary>参照先が実在する FK では警告が出ない（回帰なし）</summary>
    [Fact(
        DisplayName = "[Integration] SQLite: 参照先が実在する FK では ForeignKeyOutsideScope 警告が出ない（回帰なし）"
    )]
    public async Task Import_ForeignKeyToExistingTable_NoOutsideScopeWarning()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE customers (
    id INTEGER PRIMARY KEY,
    name TEXT NOT NULL
);
CREATE TABLE orders (
    id INTEGER PRIMARY KEY,
    customer_id INTEGER NOT NULL REFERENCES customers(id)
);
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result.Relationships.Should().ContainSingle();
        result.Warnings.Should().BeEmpty();
    }

    /// <summary>
    /// rowid 表の非 INTEGER 単一列主キーは NOT NULL へ補正され（従来どおり維持）、
    /// 補正したことが <see cref="SchemaImportWarningKind.PrimaryKeyNullabilityAdjusted"/> で報告される（SL3）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] SQLite: rowid 表の TEXT 主キーは NOT NULL へ補正され警告される"
    )]
    public async Task Import_RowidTableWithTextPrimaryKey_WarnsAndAdjustsToNotNull()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE items (
    code TEXT PRIMARY KEY,
    name TEXT
);
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        var entity = result.Entities.Should().ContainSingle().Subject;
        var code = entity.Columns.Single(c => c.Name == "code");
        code.IsPrimaryKey.Should().BeTrue();
        // 補正自体は維持する（SQLite 自身は NULL を許すが、意味モデル・GUI は主キーを常に NOT NULL とする）
        code.IsNullable.Should().BeFalse();

        var warning = result
            .Warnings.Should()
            .ContainSingle(w => w.Kind == SchemaImportWarningKind.PrimaryKeyNullabilityAdjusted)
            .Subject;
        warning.TableName.Should().Be("items");
        warning.Subject.Should().Be("code");
    }

    /// <summary>
    /// <c>WITHOUT ROWID</c> 表は SQLite 自身が主キー列への NULL を拒否するため、
    /// 補正したところで実質的な補正にならず、警告が出ない（SL3）
    /// </summary>
    [Fact(DisplayName = "[Integration] SQLite: WITHOUT ROWID 表の主キーは警告されない")]
    public async Task Import_WithoutRowidTable_DoesNotWarn()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE items_wr (
    code TEXT PRIMARY KEY,
    name TEXT
) WITHOUT ROWID;
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        var entity = result.Entities.Should().ContainSingle().Subject;
        entity.Columns.Single(c => c.Name == "code").IsNullable.Should().BeFalse();

        result
            .Warnings.Should()
            .NotContain(w => w.Kind == SchemaImportWarningKind.PrimaryKeyNullabilityAdjusted);
    }

    /// <summary>
    /// 単一列 <c>INTEGER PRIMARY KEY</c>（rowid 別名）は NULL を取り得ないため警告されない（SL3・回帰なし）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] SQLite: 単一列 INTEGER PRIMARY KEY（rowid 別名）は警告されない"
    )]
    public async Task Import_SingleColumnIntegerPrimaryKey_DoesNotWarn()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE widgets_alias (
    id INTEGER PRIMARY KEY,
    name TEXT
);
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result
            .Warnings.Should()
            .NotContain(w => w.Kind == SchemaImportWarningKind.PrimaryKeyNullabilityAdjusted);
    }

    /// <summary>
    /// 宣言型 <c>INT</c> は <c>INTEGER</c> と綴りが違うため rowid 別名にならず、
    /// NULL を許す普通の主キーとして警告される（SL3・境界ケース）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] SQLite: 単一列 INT PRIMARY KEY は rowid 別名にならず警告される"
    )]
    public async Task Import_SingleColumnIntPrimaryKey_Warns()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE widgets (
    id INT PRIMARY KEY,
    name TEXT
);
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        var warning = result
            .Warnings.Should()
            .ContainSingle(w => w.Kind == SchemaImportWarningKind.PrimaryKeyNullabilityAdjusted)
            .Subject;
        warning.TableName.Should().Be("widgets");
        warning.Subject.Should().Be("id");
    }

    /// <summary>
    /// 単一列の <c>INTEGER</c> の主キーの宣言の形ごとに、rowid の別名でなく NULL を持てる列だけが警告される（4 回目の効果測定の 4PC5）
    /// </summary>
    /// <remarks>
    /// SQLite は列の制約の <c>INTEGER PRIMARY KEY DESC</c> を rowid の別名にしない（<c>PRAGMA index_list</c> に <c>origin='pk'</c> の索引を作り、
    /// 列は NULL を持てる）。表の制約の <c>PRIMARY KEY (k DESC)</c> と <c>ASC</c> は別名のまま。NOT NULL を宣言した列は補正していないので
    /// 告げない（実測：区切り「同期の計画の直し残し（4 回目の効果測定）」の探り Q3）。
    /// </remarks>
    [Theory(
        DisplayName = "[Integration] SQLite: 単一列 INTEGER 主キーは宣言の形ごとに、rowid の別名でなく NULL を持てる列だけを警告する"
    )]
    [InlineData("desc-column", "k INTEGER PRIMARY KEY DESC, v INTEGER", true)]
    [InlineData("asc-column", "k INTEGER PRIMARY KEY ASC, v INTEGER", false)]
    [InlineData("desc-table-constraint", "k INTEGER, v INTEGER, PRIMARY KEY (k DESC)", false)]
    [InlineData("desc-column-not-null", "k INTEGER NOT NULL PRIMARY KEY DESC, v INTEGER", false)]
    public async Task Import_IntegerPrimaryKeyDeclarationForms_WarnOnlyWhenNotRowidAlias(
        string form,
        string columns,
        bool warns
    )
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync($"CREATE TABLE forms ({columns});", Ct);

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        var warnings = result
            .Warnings.Where(w => w.Kind == SchemaImportWarningKind.PrimaryKeyNullabilityAdjusted)
            .Select(w => $"{w.TableName}.{w.Subject}")
            .ToList();

        if (warns)
        {
            warnings.Should().Equal(["forms.k"], because: form);
        }
        else
        {
            warnings.Should().BeEmpty(because: form);
        }
    }

    /// <summary>
    /// 取込が、取り込んだ表のうち STRICT の表だけを足す列の型を限る事実（<see cref="SchemaImportResult.ColumnTypeRestrictions"/>）として
    /// DB の綴りで持ち帰ることを検証するテスト（6 回目の効果測定の 6XSB6・台帳の項目 m6-xsb6）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 判定は <c>PRAGMA table_list</c> の <c>strict</c> の列で行い、原文を読まない（小文字の <c>strict</c> と WITHOUT ROWID との併記も同じ）。
    /// 取り込まない表（名前の衝突で捨てた双子・ドットを含む表）は同期が触れないので事実に入れない。捨てた双子を入れると、計画は
    /// SchemaNames の規則で同じ名前とみなす取り込んだ表の列の追加を外す。
    /// </para>
    /// <para>
    /// 足す列の型の判定（大文字小文字・引数のある表記）は、実 SQLite の期待の行 realdb-grid-table-option-strict-add-* が型の水準で照らす。
    /// </para>
    /// </remarks>
    [Theory(
        DisplayName = "[Integration] SQLite: 取り込んだ STRICT の表だけを足す列の型を限る事実として持ち帰る"
    )]
    [InlineData("strict", "CREATE TABLE t (id INTEGER PRIMARY KEY, v TEXT) STRICT;", "t")]
    [InlineData("lowercase-strict", "CREATE TABLE t (id INTEGER PRIMARY KEY, v TEXT) strict;", "t")]
    [InlineData(
        "strict-and-without-rowid",
        "CREATE TABLE t (id INTEGER PRIMARY KEY, v TEXT) STRICT, WITHOUT ROWID;",
        "t"
    )]
    [InlineData(
        "without-rowid-only",
        "CREATE TABLE t (id INTEGER PRIMARY KEY, v TEXT) WITHOUT ROWID;",
        ""
    )]
    [InlineData("none", "CREATE TABLE t (id INTEGER PRIMARY KEY, v TEXT);", "")]
    [InlineData(
        "strict-case-twin-kept",
        "CREATE TABLE \"Äb\" (id INTEGER PRIMARY KEY) STRICT; CREATE TABLE \"äb\" (id INTEGER PRIMARY KEY);",
        "Äb"
    )]
    [InlineData(
        "strict-case-twin-discarded",
        "CREATE TABLE \"Äb\" (id INTEGER PRIMARY KEY); CREATE TABLE \"äb\" (id INTEGER PRIMARY KEY) STRICT;",
        ""
    )]
    [InlineData("strict-dotted-name", "CREATE TABLE \"a.b\" (id INTEGER PRIMARY KEY) STRICT;", "")]
    public async Task Import_StrictTables_AreReportedAsColumnTypeRestrictions(
        string form,
        string ddl,
        string restrictedTables
    )
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(ddl, Ct);

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result
            .ColumnTypeRestrictions.Select(r => r.TableName)
            .Should()
            .Equal(restrictedTables.Length == 0 ? [] : restrictedTables.Split(','), because: form);
    }

    /// <summary>
    /// 取込が、DB の外の照合順序を使う親のキー（実行器の接続では外部キーの検査が断られる）を事実として持ち帰ることを検証する
    /// </summary>
    /// <remarks>
    /// <para>
    /// 親のキーは部分でない一意の索引（主キー・列のインラインの UNIQUE・明示の一意の索引）で、キーの列の照合順序（列から継いだものも、
    /// 索引の文に書いたものも）が実行器と同じ素の接続に無いもの。照合順序 <see cref="SqliteSyncPlanFuzzDialect.TestCollation"/> は
    /// 準備の接続にだけ登録し、取込の接続は持たない。接続にある NOCASE・部分の一意の索引・一意でない索引・式の索引・取り込まない
    /// ドットを含む表は事実にならない。列の集合ごとに、列の既定の照合順序と同じで接続にある一意のキー（整数の主キーを含む）が 1 つでもあれば、
    /// 使えない索引が並んでいても事実にしない。列の既定と違う組み込みの照合順序だけのキーは事実にする（SQLite はそのキーを親のキーに使わない）。
    /// </para>
    /// <para>
    /// 計画がこの事実で外部キーの追加を外すことは、実 SQLite の期待の行 realdb-fk-to-external-collation-parent-* が親のキーの種類の
    /// 水準で照らす。
    /// </para>
    /// </remarks>
    [Theory(
        DisplayName = "[Integration] SQLite: DB の外の照合順序を使う一意の親のキーを、外部キーを検査できない親のキーとして持ち帰る"
    )]
    [InlineData(
        "pk",
        "CREATE TABLE p (code TEXT COLLATE quicker_test_collation NOT NULL PRIMARY KEY);",
        "p|code|PRIMARY KEY (code) COLLATE quicker_test_collation"
    )]
    [InlineData(
        "inline-unique",
        "CREATE TABLE p (id INTEGER PRIMARY KEY, code TEXT COLLATE quicker_test_collation UNIQUE);",
        "p|code|UNIQUE (code) COLLATE quicker_test_collation"
    )]
    [InlineData(
        "composite-unique-second-column",
        "CREATE TABLE p (id INTEGER PRIMARY KEY, a INTEGER, code TEXT COLLATE quicker_test_collation, UNIQUE (a, code));",
        "p|a,code|UNIQUE (a, code) COLLATE quicker_test_collation"
    )]
    [InlineData(
        "unique-index",
        "CREATE TABLE p (id INTEGER PRIMARY KEY, code TEXT COLLATE quicker_test_collation);"
            + "CREATE UNIQUE INDEX ux_p ON p (code);",
        "p|code|INDEX ux_p COLLATE quicker_test_collation"
    )]
    [InlineData(
        "index-collate",
        "CREATE TABLE p (id INTEGER PRIMARY KEY, code TEXT);"
            + "CREATE UNIQUE INDEX ux_p ON p (code COLLATE quicker_test_collation);",
        "p|code|INDEX ux_p COLLATE quicker_test_collation"
    )]
    [InlineData(
        "control-nocase",
        "CREATE TABLE p (code TEXT COLLATE NOCASE NOT NULL PRIMARY KEY);",
        ""
    )]
    [InlineData(
        "partial-unique-index",
        "CREATE TABLE p (id INTEGER PRIMARY KEY, code TEXT COLLATE quicker_test_collation);"
            + "CREATE UNIQUE INDEX ux_p ON p (code) WHERE code IS NOT NULL;",
        ""
    )]
    [InlineData(
        "non-unique-index",
        "CREATE TABLE p (id INTEGER PRIMARY KEY, code TEXT COLLATE quicker_test_collation);"
            + "CREATE INDEX ix_p ON p (code);",
        ""
    )]
    [InlineData(
        "expression-unique-index",
        "CREATE TABLE p (id INTEGER PRIMARY KEY, code TEXT);"
            + "CREATE UNIQUE INDEX ux_p ON p (lower(code) COLLATE quicker_test_collation);",
        ""
    )]
    [InlineData(
        "usable-pk-beside-external-index",
        "CREATE TABLE p (code TEXT NOT NULL PRIMARY KEY);"
            + "CREATE UNIQUE INDEX ux_p ON p (code COLLATE quicker_test_collation);",
        ""
    )]
    [InlineData(
        "rowid-pk-beside-external-index",
        "CREATE TABLE p (code INTEGER PRIMARY KEY);"
            + "CREATE UNIQUE INDEX ux_p ON p (code COLLATE quicker_test_collation);",
        ""
    )]
    [InlineData(
        "usable-composite-beside-external-index-in-other-order",
        "CREATE TABLE p (a TEXT NOT NULL, b TEXT NOT NULL, PRIMARY KEY (a, b));"
            + "CREATE UNIQUE INDEX ux_p ON p (b COLLATE quicker_test_collation, a);",
        ""
    )]
    [InlineData(
        "partial-index-does-not-make-the-key-usable",
        "CREATE TABLE p (id INTEGER PRIMARY KEY, code TEXT);"
            + "CREATE UNIQUE INDEX ux_p_part ON p (code) WHERE code IS NOT NULL;"
            + "CREATE UNIQUE INDEX ux_p ON p (code COLLATE quicker_test_collation);",
        "p|code|INDEX ux_p COLLATE quicker_test_collation"
    )]
    [InlineData(
        "builtin-collation-other-than-column-default",
        "CREATE TABLE p (id INTEGER PRIMARY KEY, code TEXT, UNIQUE (code COLLATE NOCASE));",
        "p|code|UNIQUE (code) COLLATE NOCASE"
    )]
    [InlineData(
        "index-repeating-a-column",
        "CREATE TABLE p (id INTEGER PRIMARY KEY, code TEXT);"
            + "CREATE UNIQUE INDEX ux_p ON p (code, code COLLATE quicker_test_collation);",
        ""
    )]
    [InlineData(
        "external-index-is-named-before-builtin-constraint",
        "CREATE TABLE p (id INTEGER PRIMARY KEY, code TEXT, UNIQUE (code COLLATE NOCASE));"
            + "CREATE UNIQUE INDEX ux_p ON p (code COLLATE quicker_test_collation);",
        "p|code|INDEX ux_p COLLATE quicker_test_collation"
    )]
    [InlineData(
        "dotted-table",
        "CREATE TABLE \"a.b\" (code TEXT COLLATE quicker_test_collation NOT NULL PRIMARY KEY);",
        ""
    )]
    public async Task Import_ParentKeysWithExternalCollation_AreReportedAsUncheckable(
        string form,
        string ddl,
        string expected
    )
    {
        using var db = SqliteTempDatabase.Create();

        await using (var setup = db.CreateSetupConnection())
        {
            setup.CreateCollation(
                SqliteSyncPlanFuzzDialect.TestCollation,
                (a, b) => string.CompareOrdinal(a, b)
            );
            await setup.OpenAsync(Ct);
            await using var cmd = setup.CreateCommand();
            cmd.CommandText = ddl;
            await cmd.ExecuteNonQueryAsync(Ct);
        }

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result
            .UncheckableParentKeys.Select(k =>
                $"{k.Table}|{string.Join(",", k.Columns)}|{k.Detail}"
            )
            .Should()
            .Equal(expected.Length == 0 ? [] : [expected], because: form);
    }

    /// <summary>
    /// 引用符で包んだ 2 語以上の型の列を持つ表の取込は、1 語の型の表と、型の表記のほかは同じ事実を返す
    /// </summary>
    /// <remarks>
    /// 表は照合順序（DB の中と外）・一意制約・生成列・既定値・検査・部分索引・トリガー・外部キーを持つ。比べる相手の 1 語の型は、
    /// 同じ型の親和性になる名前を選ぶ。
    /// </remarks>
    [Theory(
        DisplayName = "[Integration] SQLite: 引用符で包んだ 2 語以上の型の表の取込は、1 語の型の表と型の表記のほかは同じ"
    )]
    [InlineData("character varying(20)", "CHARX")]
    [InlineData("double precision", "REALX")]
    [InlineData("my custom type", "FOOX")]
    [InlineData("timestamp(3) with time zone", "FOOX")]
    public async Task Import_QuotedMultiWordTypes_ReadsSameFactsAsOneWordType(
        string multiWordType,
        string oneWordType
    )
    {
        var multiWord = await ReadFactsAsync($"\"{multiWordType}\"", multiWordType);
        var oneWord = await ReadFactsAsync(oneWordType, oneWordType);

        multiWord.Should().Be(oneWord);

        // 空振りの防止：照合順序・生成列・作り直しの判定の事実が入っている
        oneWord
            .Should()
            .Contain("quicker_test_collation")
            .And.Contain("\"IsComputed\": true")
            .And.Contain("NOCASE");

        // 事実の全部を文字にし、作るたびに変わる Id と型の表記をそろえる
        static async Task<string> ReadFactsAsync(string declared, string imported)
        {
            using var db = SqliteTempDatabase.Create();

            await using (var setup = db.CreateSetupConnection())
            {
                setup.CreateCollation(
                    SqliteSyncPlanFuzzDialect.TestCollation,
                    string.CompareOrdinal
                );
                await setup.OpenAsync(Ct);
                await using var command = setup.CreateCommand();
                command.CommandText = $"""
                    CREATE TABLE p (
                        id INTEGER PRIMARY KEY,
                        code {declared} COLLATE NOCASE NOT NULL UNIQUE,
                        outside {declared} COLLATE quicker_test_collation UNIQUE,
                        amount {declared} DEFAULT 5 CHECK (amount > 0),
                        doubled {declared} GENERATED ALWAYS AS (amount * 2) STORED,
                        shown {declared} AS (code) VIRTUAL
                    );
                    CREATE TABLE c (id INTEGER PRIMARY KEY, p_code {declared} REFERENCES p (outside));
                    CREATE INDEX ix_p ON p (amount) WHERE amount IS NOT NULL;
                    CREATE TRIGGER tr_p AFTER INSERT ON p BEGIN UPDATE p SET amount = 1 WHERE id = NEW.id; END;
                    """;
                await command.ExecuteNonQueryAsync(Ct);
            }

            await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
            var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);
            var json = JsonSerializer.Serialize(result, FactsJson);
            var ids = new Dictionary<string, string>(StringComparer.Ordinal);

            return GuidPattern()
                .Replace(
                    json,
                    match =>
                    {
                        if (!ids.TryGetValue(match.Value, out var id))
                        {
                            id = $"id{ids.Count}";
                            ids.Add(match.Value, id);
                        }

                        return id;
                    }
                )
                .Replace($"\\\"{imported}\\\"", "{T}", StringComparison.Ordinal)
                .Replace(imported, "{T}", StringComparison.Ordinal);
        }
    }

    /// <summary>取込の事実を読める文字のまま書き出す設定</summary>
    private static readonly JsonSerializerOptions FactsJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Id の表記</summary>
    [GeneratedRegex(
        "[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex GuidPattern();

    /// <summary>
    /// 複合主キーは rowid 別名になり得ないため、構成列が NULL 許容のままなら列ごとに警告される（SL3）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] SQLite: NULL 許容の複合主キーは rowid 別名になり得ず列ごとに警告される"
    )]
    public async Task Import_CompositePrimaryKeyWithoutNotNull_WarnsPerColumn()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE composite_pk (
    a TEXT,
    b TEXT,
    PRIMARY KEY (a, b)
);
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        var warnings = result
            .Warnings.Where(w => w.Kind == SchemaImportWarningKind.PrimaryKeyNullabilityAdjusted)
            .ToList();
        warnings.Should().OnlyContain(w => w.TableName == "composite_pk");
        warnings.Select(w => w.Subject).Should().BeEquivalentTo(["a", "b"]);
    }

    /// <summary>
    /// 構成列が最初から <c>NOT NULL</c> の複合主キーは補正していないため警告されない（SL3・RI1）
    /// </summary>
    /// <remarks>
    /// 他の DB から移したスキーマでごく普通に現れる形。ここで鳴ると
    /// 「補正した列を名指しする」という警告の意味が失われる。
    /// </remarks>
    [Fact(
        DisplayName = "[Integration] SQLite: 明示 NOT NULL の複合主キーは補正していないため警告されない"
    )]
    public async Task Import_CompositePrimaryKeyDeclaredNotNull_DoesNotWarn()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE composite_pk (
    a TEXT NOT NULL,
    b TEXT NOT NULL,
    PRIMARY KEY (a, b)
);
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        // 補正自体は従来どおり（意味モデル・GUI は主キーを常に NOT NULL とする）
        var entity = result.Entities.Should().ContainSingle().Subject;
        entity.Columns.Should().OnlyContain(c => !c.IsNullable);

        result
            .Warnings.Should()
            .NotContain(w => w.Kind == SchemaImportWarningKind.PrimaryKeyNullabilityAdjusted);
    }

    /// <summary>
    /// 構成列ごとに宣言が違う複合主キーでは、実際に補正した列だけが警告される（SL3・RI1）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] SQLite: 複合主キーの警告は NULL 許容だった列だけを名指しする"
    )]
    public async Task Import_CompositePrimaryKeyMixedNullability_WarnsOnlyAdjustedColumn()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE mixed_pk (
    a TEXT NOT NULL,
    b TEXT,
    PRIMARY KEY (a, b)
);
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        var warnings = result
            .Warnings.Where(w => w.Kind == SchemaImportWarningKind.PrimaryKeyNullabilityAdjusted)
            .ToList();
        warnings.Should().ContainSingle();
        warnings[0].TableName.Should().Be("mixed_pk");
        warnings[0].Subject.Should().Be("b");
    }

    /// <summary>
    /// 型を宣言していない列（生成列を含む）は BLOB として取り込み、列ごとに <see cref="SchemaImportWarningKind.UndeclaredColumnType"/>
    /// で名指しすることを検証する（BLOB と宣言した列は告げない）
    /// </summary>
    /// <remarks>
    /// SQLite の型を宣言していない列はどの型の値もそのまま入れるが、図は <c>BLOB</c>、生成コードは <c>byte[]</c> で扱うので、
    /// BLOB 以外の値を持つ行は読み取りで失敗し得る。黙って BLOB にすると、その失敗まで気付けない。
    /// </remarks>
    [Fact(
        DisplayName = "[Integration] SQLite: 型を宣言していない列は BLOB として取り込み、列ごとに名指しする"
    )]
    public async Task Import_UndeclaredColumnType_IsImportedAsBlobAndReported()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE loose (id INTEGER PRIMARY KEY, anything, ""with space"", data BLOB, typed TEXT, doubled AS (id * 2));
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result
            .Entities.Single()
            .Columns.Select(c => (c.Name, c.DataType))
            .Should()
            .Equal(
                ("id", "INTEGER"),
                ("anything", "BLOB"),
                ("with space", "BLOB"),
                ("data", "BLOB"),
                ("typed", "TEXT"),
                ("doubled", "BLOB")
            );
        result
            .Warnings.Where(w => w.Kind == SchemaImportWarningKind.UndeclaredColumnType)
            .Select(w => (w.TableName, w.Subject, w.Detail))
            .Should()
            .Equal(
                ("loose", "anything", "BLOB"),
                ("loose", "with space", "BLOB"),
                ("loose", "doubled", "BLOB")
            );
        result
            .Warnings.Select(w => w.Kind)
            .Should()
            .OnlyContain(kind =>
                kind == SchemaImportWarningKind.UndeclaredColumnType
                || kind == SchemaImportWarningKind.ComputedColumnExpressionLost
            );
    }

    /// <summary>
    /// ASCII 以外の大文字小文字だけが違う列名の衝突で捨てた列の一意制約と外部キーが、採用した列へ付け替わらないことを検証する
    /// （主キーと説明と同じく、一意制約・外部キーの構成列も綴りまで一致で引き当てる。親の列は宣言の綴りで返るので、
    /// SQLite と同じ照合〔ASCII だけ大文字小文字を無視〕で採用した列の綴りへ直す＝捨てた "ä" は "Ä" に一致しない）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] SQLite: 衝突で捨てた列の一意制約・外部キーは、採用した列へ付け替わらない"
    )]
    public async Task Import_ColumnNamesDifferingOnlyInCase_DoNotMoveConstraints()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE p (id INTEGER PRIMARY KEY, ""Ä"" INT, ""ä"" INT UNIQUE);
CREATE TABLE t (id INTEGER PRIMARY KEY, ""Ä"" INT, ""ä"" INT UNIQUE REFERENCES p (id), r INT REFERENCES p (""ä""));
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        CollidedColumnImportAssertions.ShouldNotMoveConstraintsOfDroppedColumns(
            result,
            "p",
            "t",
            "id",
            "Ä",
            "ä",
            "r",
            droppedParentReference: "FK_t_p_0"
        );
    }

    /// <summary>
    /// 外部キーの親の列を表の列と違う綴りで書いても（<c>REFERENCES P (ID)</c>）、親の列を省いて前後に空白のある主キーを
    /// 暗黙に参照しても、取り込まれることを検証する（親の列は宣言の綴りで返るので、採用した列の綴りへ直してから引く）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] SQLite: 親の列を違う綴りで書いた外部キー・暗黙の主キー参照は取り込まれる"
    )]
    public async Task Import_ForeignKeyParentColumnInOtherSpelling_IsImported()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE p (id INTEGER PRIMARY KEY, code INT UNIQUE);
CREATE TABLE q ("" key "" INTEGER PRIMARY KEY);
CREATE TABLE u (id INTEGER PRIMARY KEY, a INT REFERENCES P (ID), b INT REFERENCES Q, c INT REFERENCES p (CODE));
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        var p = result.Entities.Single(e => e.TableName == "p");
        var q = result.Entities.Single(e => e.TableName == "q");
        var u = result.Entities.Single(e => e.TableName == "u");
        var pairs = result
            .Relationships.SelectMany(r => r.ColumnPairs)
            .Select(pair => (pair.SourceColumnId, pair.TargetColumnId));

        pairs
            .Should()
            .BeEquivalentTo([
                (p.Columns.Single(c => c.Name == "id").Id, u.Columns.Single(c => c.Name == "a").Id),
                (
                    q.Columns.Single(c => c.Name == "key").Id,
                    u.Columns.Single(c => c.Name == "b").Id
                ),
                (
                    p.Columns.Single(c => c.Name == "code").Id,
                    u.Columns.Single(c => c.Name == "c").Id
                ),
            ]);
        u.Columns.Where(c => c.IsForeignKey)
            .Select(c => c.Name)
            .Should()
            .BeEquivalentTo(["a", "b", "c"]);
    }

    /// <summary>
    /// ASCII 以外の大文字小文字だけが違う同名テーブル（SQLite は ASCII しか畳まないので共存する）を、列を混ぜずに
    /// 片方だけ取り込み、警告として報告することを検証する。捨てた表の外部キー・索引は図に載せず、
    /// 捨てた表を参照する外部キーは子の表に取り込まなかった表への参照として告げ、
    /// <c>REFERENCES</c> の綴りは SQLite と同じく ASCII だけ大文字小文字を無視して残った表へ結ぶ
    /// </summary>
    [Fact(
        DisplayName = "[Integration] SQLite: 大文字小文字だけ違う同名テーブルは列を混ぜず片方を捨てて報告する"
    )]
    public async Task Import_TableNamesDifferingOnlyInCase_KeepsOneAndWarns()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE ""Äpfel"" (id INTEGER PRIMARY KEY, upper_only TEXT);
CREATE TABLE ""äpfel"" (id INTEGER PRIMARY KEY, lower_only TEXT);
CREATE TABLE to_lower (id INTEGER PRIMARY KEY, p INTEGER REFERENCES ""äpfel"" (id));
CREATE TABLE to_upper (id INTEGER PRIMARY KEY, p INTEGER REFERENCES ""ÄPFEL"" (id));
CREATE INDEX ix_lower ON ""äpfel"" (lower_only);
CREATE INDEX ix_upper ON ""Äpfel"" (upper_only);
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        // name の BINARY 昇順で先に来る "Äpfel"（UTF-8 で C3 84 < C3 A4）を採り、後着の "äpfel" は捨てる
        result
            .Entities.Select(e => e.TableName)
            .Should()
            .BeEquivalentTo(["Äpfel", "to_lower", "to_upper"]);
        result
            .Entities.Single(e => e.TableName == "Äpfel")
            .Columns.Select(c => c.Name)
            .Should()
            .Equal(["id", "upper_only"], "両テーブルの列が 1 エンティティへ混ざってはいけない");

        result.Warnings.Should().HaveCount(2);
        var warning = result.Warnings.Single(w =>
            w.Kind == SchemaImportWarningKind.TableNameCollision
        );
        warning.Subject.Should().Be("äpfel");
        warning.Detail.Should().Be("Äpfel");

        // 捨てた "äpfel" への外部キーは、子の表 to_lower に取り込まなかった表への参照として告げる
        // （告げないと計画が to_lower の作り直しを止めず、作り直しで DB の外部キーが消える）
        var discarded = result.Warnings.Single(w =>
            w.Kind == SchemaImportWarningKind.ForeignKeyToExcludedTable
        );
        discarded.TableName.Should().Be("to_lower");
        discarded.Subject.Should().Be("FK_to_lower_äpfel_0");
        discarded.Detail.Should().Be("äpfel");

        // "ÄPFEL" は ASCII を畳むと "Äpfel" と同じ名前＝残った表への外部キー。"äpfel" への外部キーは結ばない
        var relationship = result.Relationships.Should().ContainSingle().Subject;
        var child = result.Entities.Single(e => e.Id == relationship.TargetEntityId);
        var parent = result.Entities.Single(e => e.Id == relationship.SourceEntityId);
        child.TableName.Should().Be("to_upper");
        parent.TableName.Should().Be("Äpfel");

        result
            .AuxiliaryObjects.Select(a => (a.Name, a.TableName))
            .Should()
            .BeEquivalentTo([("ix_upper", "Äpfel")]);
    }

    /// <summary>
    /// SQLite の内部表（<c>sqlite_</c> で始まる表。AUTOINCREMENT が作る <c>sqlite_sequence</c> など）と、双方向同期の補助の表
    /// （<c>quicker_sync_</c> で始まる表）を、取り込まず告知もしないことと、利用者の表に張った補助のトリガーは補助オブジェクトとして
    /// 取り込むことを検証する
    /// </summary>
    /// <remarks>
    /// 扱いの表の C7c（取込＝告知しない除外）を固定する。補助の表は生成テンプレートの <c>SyncLocalTracking</c> が作る 3 表の
    /// 文の写しと、大文字の混ざった名前の表 1 つ。大文字の表の AUTOINCREMENT も告げない（外した表の列は読まない）。前置きは
    /// SQLite の名前の規則と同じく ASCII の大文字小文字を無視して見る（大文字の混ざった名前の表も外す）。
    /// </remarks>
    [Fact(
        DisplayName = "SQLite の内部表（sqlite_sequence）と双方向同期の補助の表は取り込まず告知もせず、補助のトリガーは補助オブジェクトとして取り込む"
    )]
    public async Task Import_InternalSqliteTables_AreExcludedSilently()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE items (id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS quicker_sync_state (id INTEGER PRIMARY KEY CHECK (id = 1), format INTEGER NOT NULL, db_id TEXT NOT NULL, applying INTEGER NOT NULL, next_seq INTEGER NOT NULL);
CREATE TABLE IF NOT EXISTS quicker_sync_row (table_name TEXT NOT NULL, ""key"", dirty INTEGER NOT NULL, deleted INTEGER NOT NULL, blob_columns TEXT NOT NULL DEFAULT '', change_seq INTEGER NOT NULL, base_version BLOB NULL, known INTEGER NOT NULL DEFAULT 0, sw_seq INTEGER NULL, blob_owed TEXT NOT NULL DEFAULT '', applied_version BLOB NULL, PRIMARY KEY (table_name, ""key""));
CREATE TABLE IF NOT EXISTS quicker_sync_table (table_name TEXT NOT NULL PRIMARY KEY, anchor BLOB NULL);
CREATE TABLE QUICKER_SYNC_Upper (id INTEGER PRIMARY KEY AUTOINCREMENT, k TEXT NULL);
CREATE TRIGGER quicker_sync_trg_items_ai AFTER INSERT ON items BEGIN
  INSERT INTO quicker_sync_row (table_name, ""key"", dirty, deleted, change_seq) VALUES ('items', NEW.id, 1, 0, 1);
END;
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result.Entities.Select(e => e.TableName).Should().Equal("items");

        // 内部表（sqlite_sequence）と補助の表については何も告げない。告げるのは items の AUTOINCREMENT の列だけ
        var warning = result.Warnings.Should().ContainSingle().Which;
        warning.Kind.Should().Be(SchemaImportWarningKind.AutoIncrementLost);
        warning.TableName.Should().Be("items");

        // 利用者の表に張った補助のトリガーは外さない
        result
            .AuxiliaryObjects.Should()
            .ContainSingle(a => a.Name == "quicker_sync_trg_items_ai")
            .Which.Should()
            .Match<SchemaAuxiliaryObject>(a =>
                a.Kind == SchemaAuxiliaryObjectKind.Trigger && a.TableName == "items"
            );
    }

    /// <summary>
    /// 制約でない一意インデックス・式の索引・部分索引を、一意制約にせず補助オブジェクト（CREATE 文の全文）として取り込むことを検証する
    /// </summary>
    /// <remarks>扱いの表の B2（SQLite は補助オブジェクトとして温存）を固定する。告知はしない。</remarks>
    [Fact(
        DisplayName = "制約でない一意インデックス・式・部分索引は、補助オブジェクトとして取り込み、一意制約にしない"
    )]
    public async Task Import_NonConstraintUniqueIndexes_AreKeptAsAuxiliaryObjects()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE users (id INTEGER PRIMARY KEY, email TEXT NOT NULL, deleted INTEGER NOT NULL);
CREATE UNIQUE INDEX ux_users_email ON users (email);
CREATE UNIQUE INDEX ux_users_email_lower ON users (lower(email));
CREATE UNIQUE INDEX ux_users_live_email ON users (email) WHERE deleted = 0;
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result.Entities.Single().UniqueConstraints.Should().BeEmpty();
        result
            .AuxiliaryObjects.Select(a => a.Name)
            .Should()
            .BeEquivalentTo(["ux_users_email", "ux_users_email_lower", "ux_users_live_email"]);
        result.Warnings.Should().BeEmpty();
    }

    /// <summary>補助オブジェクト（索引・トリガー）を名前の順でなく作られた順に取り込むことを検証する</summary>
    /// <remarks>
    /// <para>
    /// 作り直しは補助オブジェクトを取込の順で作り直し、SQLite は同じ表・同じ時点のトリガーを後に作ったものから発火させる。
    /// 名前の順で読むと、作った順と名前の順が逆の 2 つのトリガーの発火の順が作り直しで入れ替わる。行はどれも名前の順と
    /// 作った順が逆で、名前の順で読むと赤になる（6 回目の効果測定の 6XSB4・台帳の項目 m6-xsb4）。
    /// </para>
    /// </remarks>
    [Theory(DisplayName = "[Integration] SQLite: 補助オブジェクトは作られた順に取り込む")]
    [InlineData(
        "triggers-same-event",
        "CREATE TABLE t (id INTEGER PRIMARY KEY, a TEXT);CREATE TABLE log (seq INTEGER PRIMARY KEY, who TEXT);"
            + "CREATE TRIGGER z_first AFTER INSERT ON t BEGIN INSERT INTO log (who) VALUES ('z'); END;"
            + "CREATE TRIGGER a_second AFTER INSERT ON t BEGIN INSERT INTO log (who) VALUES ('a'); END;",
        "z_first,a_second"
    )]
    [InlineData(
        "indexes",
        "CREATE TABLE t (id INTEGER PRIMARY KEY, a TEXT, b TEXT);"
            + "CREATE INDEX z_ix ON t (a);CREATE INDEX a_ix ON t (b);",
        "z_ix,a_ix"
    )]
    [InlineData(
        "index-and-trigger-across-tables",
        "CREATE TABLE t (id INTEGER PRIMARY KEY, a TEXT);CREATE TABLE u (id INTEGER PRIMARY KEY, b TEXT);"
            + "CREATE TRIGGER z_trg AFTER UPDATE ON u BEGIN SELECT 1; END;"
            + "CREATE INDEX m_ix ON t (a);"
            + "CREATE TRIGGER a_trg AFTER DELETE ON t BEGIN SELECT 1; END;",
        "z_trg,m_ix,a_trg"
    )]
    public async Task Import_AuxiliaryObjects_AreReadInCreationOrder(
        string form,
        string ddl,
        string expectedNames
    )
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(ddl, Ct);

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result
            .AuxiliaryObjects.Select(a => a.Name)
            .Should()
            .Equal(expectedNames.Split(','), because: form);
    }

    /// <summary>ビューは取り込まず、ビューごとに ViewExcluded で名指しする（表示は種別ごとにまとめる）</summary>
    [Fact(DisplayName = "[Integration] SQLite: ビューは取り込まずに名指しする")]
    public async Task Import_View_IsExcludedWithWarning()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE customers (id INTEGER PRIMARY KEY, name TEXT NOT NULL);
CREATE VIEW v_customers AS SELECT id, name FROM customers;
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result.Entities.Select(e => e.TableName).Should().BeEquivalentTo(["customers"]);
        var warning = result.Warnings.Should().ContainSingle().Subject;
        warning.Kind.Should().Be(SchemaImportWarningKind.ViewExcluded);
        warning.TableName.Should().Be("v_customers");
    }

    /// <summary>
    /// 外した表（仮想テーブル・双方向同期の補助の表）を参照する外部キーは、範囲の外ではなく「外した表への参照」として
    /// 告げる（C9）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] SQLite: 外した仮想テーブル・双方向同期の補助の表を参照する外部キーは ForeignKeyToExcludedTable で告げる"
    )]
    public async Task Import_ForeignKeyToExcludedVirtualTable_IsReported()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE VIRTUAL TABLE docs USING fts5(title);
CREATE TABLE note (id INTEGER PRIMARY KEY, doc_id INTEGER REFERENCES docs(rowid));
CREATE TABLE quicker_sync_ack (table_name TEXT NOT NULL, key_text TEXT NOT NULL, server_row_version BLOB NOT NULL, PRIMARY KEY (table_name, key_text));
CREATE TABLE audit (id INTEGER PRIMARY KEY, table_name TEXT, key_text TEXT, FOREIGN KEY (table_name, key_text) REFERENCES quicker_sync_ack (table_name, key_text));
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result.Entities.Select(e => e.TableName).Should().BeEquivalentTo(["note", "audit"]);
        result.Relationships.Should().BeEmpty();
        result
            .Warnings.Should()
            .NotContain(w => w.Kind == SchemaImportWarningKind.ForeignKeyOutsideScope);
        result
            .Warnings.Where(w => w.Kind == SchemaImportWarningKind.ForeignKeyToExcludedTable)
            .Select(w => (w.TableName, w.Detail))
            .Should()
            .BeEquivalentTo([("note", "docs"), ("audit", "quicker_sync_ack")]);
    }

    /// <summary>
    /// 既定値と AUTOINCREMENT を列ごとに名指しし、既定値の事実を結果に持つ。値が NULL の既定値と、
    /// AUTOINCREMENT の無い rowid 別名（型の文字列で保たれる）は告げない
    /// </summary>
    [Fact(DisplayName = "[Integration] SQLite: 既定値と AUTOINCREMENT を列ごとに名指しする")]
    public async Task Import_ColumnDefaultsAndAutoIncrement_AreReported()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            @"
CREATE TABLE attrs (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    status TEXT NOT NULL DEFAULT 'new',
    note TEXT DEFAULT NULL,
    created TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
);
CREATE TABLE plain (id INTEGER PRIMARY KEY, qty INTEGER NOT NULL DEFAULT 0);
",
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result
            .Warnings.Select(w => (w.Kind, w.TableName, w.Subject, w.Detail))
            .Should()
            .BeEquivalentTo([
                (SchemaImportWarningKind.AutoIncrementLost, "attrs", "id", "AUTOINCREMENT"),
                (SchemaImportWarningKind.ColumnDefaultLost, "attrs", "status", "'new'"),
                (
                    SchemaImportWarningKind.ColumnDefaultLost,
                    "attrs",
                    "created",
                    "CURRENT_TIMESTAMP"
                ),
                (SchemaImportWarningKind.ColumnDefaultLost, "plain", "qty", "0"),
            ]);
        result
            .ColumnDefaults.Select(d => (d.TableName, d.ColumnName, d.Expression))
            .Should()
            .BeEquivalentTo([
                ("attrs", "status", "'new'"),
                ("attrs", "created", "CURRENT_TIMESTAMP"),
                ("plain", "qty", "0"),
            ]);
    }

    /// <summary>
    /// 前後に空白のある名前（テーブル名・列名・外部キー名・一意制約名）は、空白を除いて取り込み、名前ごとに告げる（N1）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] SQLite: 前後に空白のある名前は空白を除いて取り込み、名前ごとに告げる"
    )]
    public async Task Import_PaddedNames_AreTrimmedAndReported()
    {
        using var db = SqliteTempDatabase.Create();
        await db.ApplyDdlAsync(
            @"
CREATE TABLE "" pad_parent"" (id INTEGER PRIMARY KEY);
CREATE TABLE ""pad_child "" (
    id INTEGER PRIMARY KEY,
    ""  col"" INTEGER,
    CONSTRAINT "" fk_pad"" FOREIGN KEY (""  col"") REFERENCES "" pad_parent"" (id),
    CONSTRAINT ""uq_pad "" UNIQUE (""  col"")
);
",
            Ct
        );
        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        result.Entities.Select(e => e.TableName).Should().BeEquivalentTo("pad_parent", "pad_child");
        // SQLite は外部キー名を保存しない（取込が合成する）ので、外部キー名は告げる対象にならない
        result.Relationships.Should().ContainSingle();
        result
            .Entities.Single(e => e.TableName == "pad_child")
            .UniqueConstraints.Should()
            .ContainSingle("一意制約は取り込む（名前は SQLite の自動の索引名なので持たない）");
        result
            .Warnings.Select(w => (w.Kind, w.TableName, w.Subject, w.Detail))
            .Should()
            .BeEquivalentTo([
                (SchemaImportWarningKind.NameTrimmed, "pad_parent", " pad_parent", "pad_parent"),
                (SchemaImportWarningKind.NameTrimmed, "pad_child", "pad_child ", "pad_child"),
                (SchemaImportWarningKind.NameTrimmed, "pad_child", "  col", "col"),
            ]);
    }

    /// <summary>
    /// 名前に . を含むテーブルは、図に入れると添付データベースのテーブル（Order の Lines）として読まれるので取り込まず、
    /// それを参照する外部キーを名指しし、近い名前のテーブルに何も混ざらない
    /// </summary>
    [Fact(
        DisplayName = "[Integration] SQLite: 名前に . を含むテーブルは取り込まず、参照する外部キーを名指しし、ほかの表に混ざらない"
    )]
    public async Task Import_DottedTableName_IsExcludedAndReferencingForeignKeysAreReported()
    {
        using var db = SqliteTempDatabase.Create();

        await db.ApplyDdlAsync(
            """
            CREATE TABLE "Lines" (id INTEGER PRIMARY KEY, qty INTEGER);
            CREATE TABLE "Order.Lines" (
                id INTEGER PRIMARY KEY,
                code TEXT NOT NULL CONSTRAINT uq_dotted_code UNIQUE,
                note TEXT,
                line_id INTEGER CONSTRAINT fk_dotted_lines REFERENCES "Lines" (id)
            );
            CREATE INDEX ix_dotted_note ON "Order.Lines" (note);
            CREATE TABLE child (
                id INTEGER PRIMARY KEY,
                dotted_id INTEGER CONSTRAINT fk_child_dotted REFERENCES "Order.Lines" (id)
            );
            """,
            Ct
        );

        await using var conn = await db.OpenReadOnlyConnectionAsync(Ct);
        var result = await new SqliteSchemaImporter().ImportAsync(conn, Ct);

        // 外部キーは名前を持たないので、取込が識別に付ける名前で名指しする
        DottedTableNameImportAssertions.ShouldExcludeDottedTable(
            result,
            "",
            foreignKeyName: "FK_child_Order.Lines_0"
        );
    }
}
