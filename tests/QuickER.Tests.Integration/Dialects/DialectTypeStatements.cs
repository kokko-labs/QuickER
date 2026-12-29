using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Scheduling;
using QuickER.Provider.Sync.Steps;
using QuickER.Tests.Provider;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>型を書き出す文の形 1 つ（<c>{T}</c> が型の場所）</summary>
/// <param name="Id">形の名前</param>
/// <param name="Sql">文（<c>{T}</c> を型に置き換えて流す）</param>
/// <param name="ProductText">製品のスクリプトがこの形を書くときの文面（空白を 1 個へ畳んで比べる）</param>
/// <param name="PlainType">比べる相手の普通の型</param>
/// <param name="Alters">既にある列の型を変える文か（流した後の列の型が元のままなら、型として読まれていない）</param>
internal sealed record DialectTypeStatementForm(
    string Id,
    string Sql,
    string ProductText,
    string PlainType,
    bool Alters = false
)
{
    /// <summary>型を入れた文</summary>
    /// <param name="dataType">型の表記</param>
    public string With(string dataType) => Sql.Replace("{T}", dataType, StringComparison.Ordinal);

    /// <summary>新しい表を作る文か（在る表は触らない）</summary>
    public bool Creates => Id.StartsWith("create", StringComparison.Ordinal);
}

/// <summary>方言の、型を書き出す文の形と、流した後の定義の読み方</summary>
/// <param name="Dialect">方言</param>
/// <param name="Setup">文を流す前に在る表（1 文ずつ）</param>
/// <param name="Forms">文の形</param>
/// <param name="Snapshot">流した後の定義を読む問い合わせ（どれも文字列 1 列。列の型は読まない）</param>
/// <param name="ColumnType">列 <c>c</c> の型を読む問い合わせ（表の名前と型）</param>
/// <param name="Transactional">定義の文をトランザクションで取り消せるか</param>
/// <param name="Cleanup">取り消せない方言で、流した後に消す文（無い表を消す失敗は無視する）</param>
/// <param name="PlainTypes">普通の型（後ろの語の並びを付ける名前）</param>
/// <param name="Accepted">普通の型と違う定義になることが分かっている型（先頭の語と理由）</param>
/// <param name="TableTextQuery">
/// 表の定義文を 2 列目に返す問い合わせ（<c>{TABLE}</c> が表の名前。カタログに出ない列の属性が定義文の条件つきコメントにだけ現れる方言が持つ）
/// </param>
internal sealed record DialectTypeStatementSet(
    string Dialect,
    IReadOnlyList<string> Setup,
    IReadOnlyList<DialectTypeStatementForm> Forms,
    IReadOnlyList<string> Snapshot,
    string ColumnType,
    bool Transactional,
    IReadOnlyList<string> Cleanup,
    IReadOnlyList<string> PlainTypes,
    IReadOnlyDictionary<string, string> Accepted,
    string? TableTextQuery = null
);

/// <summary>型の書き方の総当たり：方言ごとの文の形と、流す綴りの作り方</summary>
/// <remarks>
/// <para>
/// 判定は、同じ形の文を普通の型で流したときの定義との比べ合わせで決める。受け付ける書き方の製品の一覧は読まない
/// （後ろの語の並びは表の側の写し <see cref="DialectTypeRows.TypeTails"/>）。
/// </para>
/// <para>
/// 文の形は手で書き、製品のスクリプトが同じ文面を書くことを
/// <see cref="DialectTypeRealDbTableTests.StatementForms_MatchProductScripts"/> が照合する（綴りごとに製品のスクリプトを組むと、
/// 前後の文の分だけ遅くなる）。SQLite だけは型の書き方が綴りで変わるので、綴りごとに製品のスクリプトを流す。
/// </para>
/// </remarks>
internal static class DialectTypeStatements
{
    /// <summary>表を作る文が作る表</summary>
    public const string NewTable = "type_new";

    /// <summary>列を足す文・列を変える文の相手の表</summary>
    public const string ExistingTable = "type_probe";

    /// <summary>方言の文の形</summary>
    /// <param name="dialect">方言</param>
    public static DialectTypeStatementSet Of(string dialect) =>
        dialect switch
        {
            DialectNames.SqlServer => SqlServer,
            DialectNames.PostgreSql => PostgreSql,
            DialectNames.MySql => MySql,
            DialectNames.Oracle => Oracle,
            DialectNames.Sqlite => Sqlite,
            _ => throw new ArgumentOutOfRangeException(nameof(dialect), dialect, null),
        };

    private static DialectTypeStatementSet SqlServer { get; } =
        new(
            DialectNames.SqlServer,
            [
                "CREATE TABLE [type_other] ([id] int NOT NULL)",
                "CREATE TABLE [type_probe] ([c] varchar(77) NULL, [s] varchar(77) COLLATE Latin1_General_BIN2 NULL)",
            ],
            [
                new(
                    "create-null",
                    "CREATE TABLE [type_new] ([c] {T} NULL)",
                    "( [c] {T} NULL )",
                    "int"
                ),
                new(
                    "create-not-null",
                    "CREATE TABLE [type_new] ([c] {T} NOT NULL)",
                    "( [c] {T} NOT NULL )",
                    "int"
                ),
                new(
                    "add-null",
                    "ALTER TABLE [type_probe] ADD [n] {T} NULL",
                    "ADD [n] {T} NULL;",
                    "int"
                ),
                new(
                    "add-not-null",
                    "ALTER TABLE [type_probe] ADD [n] {T} NOT NULL",
                    "ADD [n] {T} NOT NULL;",
                    "int"
                ),
                new(
                    "alter-null",
                    "ALTER TABLE [type_probe] ALTER COLUMN [c] {T} NULL",
                    "ALTER COLUMN [c] {T}",
                    "int",
                    Alters: true
                ),
                new(
                    "alter-not-null",
                    "ALTER TABLE [type_probe] ALTER COLUMN [c] {T} NOT NULL",
                    "ALTER COLUMN [c] {T}",
                    "int",
                    Alters: true
                ),
                new(
                    "alter-collate",
                    "ALTER TABLE [type_probe] ALTER COLUMN [s] {T} COLLATE Latin1_General_BIN2 NULL",
                    "ALTER COLUMN [s] {T}",
                    "varchar(10)"
                ),
            ],
            [
                """
                SELECT CONCAT('object ', type_desc COLLATE DATABASE_DEFAULT, ' ',
                    CASE WHEN type IN ('D', 'C', 'PK', 'UQ', 'F') AND name LIKE '%[_][_]%' THEN '*' ELSE name END)
                FROM sys.objects WHERE is_ms_shipped = 0
                """,
                """
                SELECT CONCAT('index ', OBJECT_NAME(object_id), ' ',
                    CASE WHEN name LIKE '%[_][_]%' THEN '*' ELSE name END, ' unique=', is_unique)
                FROM sys.indexes WHERE type > 0 AND OBJECTPROPERTY(object_id, 'IsUserTable') = 1
                """,
                """
                SELECT CONCAT('column ', OBJECT_NAME(object_id), '.', name, ' null=', is_nullable, ' identity=', is_identity,
                    ' computed=', is_computed, ' sparse=', is_sparse, ' rowguid=', is_rowguidcol, ' set=', is_column_set,
                    ' hidden=', is_hidden, ' masked=', is_masked, ' generated=', generated_always_type,
                    ' default=', SIGN(default_object_id), ' encrypted=', COALESCE(encryption_type, 0))
                FROM sys.columns WHERE OBJECTPROPERTY(object_id, 'IsUserTable') = 1
                """,
                "SELECT CONCAT('session ', DB_NAME(), ' ', @@TRANCOUNT)",
            ],
            """
            SELECT CONCAT(OBJECT_NAME(c.object_id), ' ', TYPE_NAME(c.user_type_id), ' ', c.max_length, ' ', c.precision, ' ', c.scale)
            FROM sys.columns c WHERE c.name = 'c' AND OBJECTPROPERTY(c.object_id, 'IsUserTable') = 1
            """,
            Transactional: true,
            Cleanup: [],
            [
                "int",
                "varchar(10)",
                "decimal(10,2)",
                "datetime2(3)",
                "varbinary(10)",
                "nvarchar(max)",
                "point",
            ],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        );

    private static DialectTypeStatementSet PostgreSql { get; } =
        new(
            DialectNames.PostgreSql,
            [
                // ほかのスキーマの型（スキーマで修飾した綴りの相手）も、表と同じくどの文も触らない
                """
                DROP SCHEMA IF EXISTS sales CASCADE;
                CREATE SCHEMA sales;
                CREATE TYPE sales.status AS ENUM ('a');
                CREATE DOMAIN sales.code AS text;
                CREATE DOMAIN sales.int4 AS integer;
                CREATE DOMAIN sales.serial AS integer;
                CREATE DOMAIN sales.unsigned AS integer;
                CREATE TABLE "type_other" ("id" int NOT NULL);
                """,
                "CREATE TABLE \"type_probe\" (\"c\" varchar(77) NULL, \"s\" varchar(77) COLLATE \"C\" NULL)",
                // 列の変更の相手は行を持つ（値は NULL のまま残る）
                "CREATE TABLE \"type_rows\" (\"c\" varchar(77) NULL, \"s\" varchar(77) COLLATE \"C\" NULL)",
                "INSERT INTO \"type_rows\" (\"c\") VALUES (NULL)",
                "CREATE FUNCTION f(int) RETURNS int LANGUAGE sql AS 'SELECT $1'",
            ],
            [
                new(
                    "create-null",
                    "CREATE TABLE \"type_new\" (\"c\" {T} NULL)",
                    "( \"c\" {T} NULL )",
                    "int"
                ),
                new(
                    "create-not-null",
                    "CREATE TABLE \"type_new\" (\"c\" {T} NOT NULL)",
                    "( \"c\" {T} NOT NULL )",
                    "int"
                ),
                new(
                    "add-null",
                    "ALTER TABLE \"type_probe\" ADD COLUMN \"n\" {T} NULL",
                    "ADD COLUMN \"n\" {T} NULL;",
                    "int"
                ),
                new(
                    "add-not-null",
                    "ALTER TABLE \"type_probe\" ADD COLUMN \"n\" {T} NOT NULL",
                    "ADD COLUMN \"n\" {T} NOT NULL;",
                    "int"
                ),
                new(
                    "alter",
                    "ALTER TABLE \"type_rows\" ALTER COLUMN \"c\" TYPE {T}",
                    "ALTER COLUMN \"c\" TYPE {T}",
                    "text",
                    Alters: true
                ),
                new(
                    "alter-using",
                    "ALTER TABLE \"type_rows\" ALTER COLUMN \"c\" TYPE {T} USING \"c\"::{T}",
                    "ALTER COLUMN \"c\" TYPE {T} USING \"c\"::{T}",
                    "int",
                    Alters: true
                ),
                new(
                    "alter-collate",
                    "ALTER TABLE \"type_rows\" ALTER COLUMN \"s\" TYPE {T} COLLATE \"C\"",
                    "ALTER COLUMN \"s\" TYPE {T}",
                    "text"
                ),
            ],
            [
                """
                SELECT 'relation ' || c.relkind::text || ' ' || n.nspname || '.' || c.relname
                FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname NOT IN ('pg_catalog', 'information_schema') AND n.nspname NOT LIKE 'pg_toast%'
                """,
                "SELECT 'constraint ' || contype::text || ' ' || conname FROM pg_constraint WHERE connamespace = 'public'::regnamespace",
                "SELECT 'trigger ' || tgname FROM pg_trigger WHERE NOT tgisinternal",
                "SELECT 'function ' || proname FROM pg_proc WHERE pronamespace = 'public'::regnamespace",
                """
                SELECT 'column ' || c.relname || '.' || a.attname || ' notnull=' || a.attnotnull || ' default=' || a.atthasdef
                    || ' identity=' || a.attidentity::text || ' generated=' || a.attgenerated::text
                    || ' compression=' || a.attcompression::text || ' storage-changed=' || (a.attstorage <> t.typstorage)
                FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid JOIN pg_type t ON t.oid = a.atttypid
                WHERE c.relnamespace = 'public'::regnamespace AND c.relkind = 'r' AND a.attnum > 0 AND NOT a.attisdropped
                """,
                "SELECT 'value is-null=' || (c IS NULL) FROM type_rows",
                "SELECT 'session ' || current_database()",
            ],
            """
            SELECT c.relname || ' ' || format_type(a.atttypid, a.atttypmod)
            FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid
            WHERE c.relnamespace = 'public'::regnamespace AND c.relkind = 'r' AND a.attname = 'c' AND NOT a.attisdropped
            """,
            Transactional: true,
            Cleanup: [],
            [
                "int",
                "varchar(10)",
                "numeric(10,2)",
                "timestamp",
                "timestamp(3)",
                "time(3)",
                "interval",
                "bit(8)",
                "text",
                "serial",
                "bigserial",
                "smallserial",
                "serial2",
                "serial4",
                "serial8",
            ],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["serial"] = "採番の略記（整数の列と連番を作る）",
                ["bigserial"] = "採番の略記（整数の列と連番を作る）",
                ["smallserial"] = "採番の略記（整数の列と連番を作る）",
                ["serial2"] = "採番の略記（整数の列と連番を作る）",
                ["serial4"] = "採番の略記（整数の列と連番を作る）",
                ["serial8"] = "採番の略記（整数の列と連番を作る）",
            }
        );

    private static DialectTypeStatementSet MySql { get; } =
        new(
            DialectNames.MySql,
            [
                "CREATE TABLE `type_other` (`id` int NOT NULL)",
                "CREATE TABLE `type_probe` (`c` varchar(77) NULL, `s` varchar(77) COLLATE utf8mb4_bin NULL)",
            ],
            [
                new(
                    "create-null",
                    "CREATE TABLE `type_new` (`c` {T} NULL)",
                    "( `c` {T} NULL )",
                    "int"
                ),
                new(
                    "create-not-null",
                    "CREATE TABLE `type_new` (`c` {T} NOT NULL)",
                    "( `c` {T} NOT NULL )",
                    "int"
                ),
                new(
                    "add-null",
                    "ALTER TABLE `type_probe` ADD COLUMN `n` {T} NULL",
                    "ADD COLUMN `n` {T} NULL;",
                    "int"
                ),
                new(
                    "add-not-null",
                    "ALTER TABLE `type_probe` ADD COLUMN `n` {T} NOT NULL",
                    "ADD COLUMN `n` {T} NOT NULL;",
                    "int"
                ),
                // 列の変更は、型をリテラルで渡してサーバーが文を組む。文面はリテラルだけを照合する
                new(
                    "alter-null",
                    "ALTER TABLE `type_probe` MODIFY COLUMN `c` {T} NULL",
                    "'{T}'",
                    "int",
                    Alters: true
                ),
                new(
                    "alter-not-null",
                    "ALTER TABLE `type_probe` MODIFY COLUMN `c` {T} NOT NULL",
                    "'{T}'",
                    "int",
                    Alters: true
                ),
                new(
                    "alter-collate",
                    "ALTER TABLE `type_probe` MODIFY COLUMN `s` {T} COLLATE utf8mb4_bin NULL",
                    "'{T}'",
                    "varchar(10)"
                ),
            ],
            [
                """
                SELECT CONCAT_WS(' ', 'table', TABLE_NAME, TABLE_TYPE, ENGINE, 'options', CREATE_OPTIONS, 'comment', TABLE_COMMENT)
                FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE()
                """,
                """
                SELECT CONCAT_WS(' ', 'column', TABLE_NAME, COLUMN_NAME, 'null', IS_NULLABLE, 'default', COALESCE(COLUMN_DEFAULT, '-'),
                    'extra', EXTRA, 'key', COLUMN_KEY, 'comment', COLUMN_COMMENT, 'expression', GENERATION_EXPRESSION,
                    'srs', COALESCE(SRS_ID, '-'))
                FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE()
                """,
                """
                SELECT CONCAT_WS(' ', 'index', TABLE_NAME, INDEX_NAME, SEQ_IN_INDEX, COLUMN_NAME, NON_UNIQUE)
                FROM information_schema.STATISTICS WHERE TABLE_SCHEMA = DATABASE()
                """,
                """
                SELECT CONCAT_WS(' ', 'constraint', TABLE_NAME, CONSTRAINT_NAME, CONSTRAINT_TYPE)
                FROM information_schema.TABLE_CONSTRAINTS WHERE TABLE_SCHEMA = DATABASE()
                """,
                "SELECT CONCAT('session ', DATABASE())",
            ],
            """
            SELECT CONCAT(TABLE_NAME, ' ', COLUMN_TYPE)
            FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND COLUMN_NAME = 'c'
            """,
            Transactional: false,
            Cleanup: ["DROP TABLE IF EXISTS `type_new`", "DROP TABLE IF EXISTS `type_probe`"],
            [
                "int",
                "varchar(10)",
                "decimal(10,2)",
                "char(10)",
                "text",
                "datetime(3)",
                "point",
                "serial",
                "enum('a','b')",
                "set('a','b')",
            ],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["serial"] = "採番の略記（整数の列・採番・一意制約を作る）",
            },
            TableTextQuery: "SHOW CREATE TABLE `{TABLE}`"
        );

    private static DialectTypeStatementSet Oracle { get; } =
        new(
            DialectNames.Oracle,
            [
                "CREATE TABLE \"type_other\" (\"id\" NUMBER NOT NULL)",
                "CREATE TABLE \"type_probe\" (\"c\" VARCHAR2(77) NULL)",
            ],
            [
                new(
                    "create-null",
                    "CREATE TABLE \"type_new\" (\"c\" {T} NULL)",
                    "( \"c\" {T} NULL )",
                    "NUMBER"
                ),
                new(
                    "create-not-null",
                    "CREATE TABLE \"type_new\" (\"c\" {T} NOT NULL)",
                    "( \"c\" {T} NOT NULL )",
                    "NUMBER"
                ),
                new(
                    "add",
                    "ALTER TABLE \"type_probe\" ADD (\"n\" {T})",
                    "ADD (\"n\" {T});",
                    "NUMBER"
                ),
                new(
                    "add-not-null",
                    "ALTER TABLE \"type_probe\" ADD (\"n\" {T} NOT NULL)",
                    "ADD (\"n\" {T} NOT NULL);",
                    "NUMBER"
                ),
                new(
                    "alter",
                    "ALTER TABLE \"type_probe\" MODIFY (\"c\" {T})",
                    "MODIFY (\"c\" {T});",
                    "NUMBER",
                    Alters: true
                ),
                new(
                    "alter-not-null",
                    "ALTER TABLE \"type_probe\" MODIFY (\"c\" {T} NOT NULL)",
                    "MODIFY (\"c\" {T} NOT NULL);",
                    "NUMBER",
                    Alters: true
                ),
            ],
            [
                """
                SELECT 'object ' || object_type || ' '
                    || CASE WHEN generated = 'Y' OR object_name LIKE 'SYS~_%' ESCAPE '~' THEN '*' ELSE object_name END
                FROM user_objects WHERE object_type <> 'LOB' AND object_name NOT LIKE 'SYS~_IL%' ESCAPE '~'
                """,
                "SELECT 'constraint ' || table_name || ' ' || constraint_type || ' ' || search_condition_vc FROM user_constraints",
                """
                SELECT 'column ' || table_name || '.' || CASE WHEN user_generated = 'NO' THEN '*' ELSE column_name END
                    || ' null=' || nullable || ' virtual=' || virtual_column || ' hidden=' || hidden_column
                    || ' identity=' || identity_column || ' default=' || default_length || ' domain=' || domain_name
                FROM user_tab_cols
                """,
                "SELECT 'encrypted ' || table_name || '.' || column_name FROM user_encrypted_columns",
                "SELECT 'annotation ' || object_name || '.' || column_name || ' ' || annotation_name FROM user_annotations_usage",
            ],
            """
            SELECT table_name || ' ' || data_type || ' ' || data_length || ' ' || data_precision || ' ' || data_scale
            FROM user_tab_cols WHERE column_name = 'c'
            """,
            Transactional: false,
            Cleanup: ["DROP TABLE \"type_new\" PURGE", "DROP TABLE \"type_probe\" PURGE"],
            [
                "NUMBER",
                "NUMBER(10,2)",
                "VARCHAR2(10)",
                "VARCHAR2(10 CHAR)",
                "CHAR(10)",
                "TIMESTAMP",
                "TIMESTAMP(3)",
                "INTERVAL",
                "LONG",
                "json",
                "xmltype",
            ],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["json"] = "DB が内部の列を足す型",
                ["xmltype"] = "DB が内部の列を足す型",
            }
        );

    private static DialectTypeStatementSet Sqlite { get; } =
        new(
            DialectNames.Sqlite,
            [
                "CREATE TABLE \"type_other\" (\"id\" INTEGER NOT NULL)",
                "CREATE TABLE \"type_probe\" (\"s\" TEXT NULL)",
            ],
            // 型の書き方が綴りで変わるので、文は製品のスクリプトをそのまま流す
            [
                new(
                    "create-null",
                    "CREATE TABLE \"type_new\" (\"c\" {T} NULL)",
                    "( \"c\" {T} NULL )",
                    "INTEGER"
                ),
                new(
                    "create-not-null",
                    "CREATE TABLE \"type_new\" (\"c\" {T} NOT NULL)",
                    "( \"c\" {T} NOT NULL )",
                    "INTEGER"
                ),
                new(
                    "add-null",
                    "ALTER TABLE \"type_probe\" ADD COLUMN \"n\" {T} NULL",
                    "ADD COLUMN \"n\" {T} NULL;",
                    "INTEGER"
                ),
            ],
            [
                "SELECT 'object ' || type || ' ' || name FROM sqlite_schema",
                """
                SELECT 'column ' || m.name || '.' || x.name || ' notnull=' || x."notnull" || ' default=' || coalesce(x.dflt_value, '-')
                    || ' pk=' || x.pk || ' hidden=' || x.hidden
                FROM sqlite_schema m, pragma_table_xinfo(m.name) x WHERE m.type = 'table'
                """,
                """
                SELECT 'foreign-key ' || m.name || ' ' || f."from" || ' ' || f."table"
                FROM sqlite_schema m, pragma_foreign_key_list(m.name) f WHERE m.type = 'table'
                """,
            ],
            """
            SELECT m.name || ' ' || x.type FROM sqlite_schema m, pragma_table_xinfo(m.name) x
            WHERE m.type = 'table' AND x.name IN ('c', 'n')
            """,
            Transactional: true,
            Cleanup: [],
            ["INTEGER", "VARCHAR(10)", "NVARCHAR(MAX)", "DECIMAL(10,2)"],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        );

    /// <summary>製品が、その形の文を書くスクリプト（DDL の生成か同期のスクリプト）</summary>
    /// <param name="provider">方言のプロバイダ</param>
    /// <param name="form">文の形</param>
    /// <param name="dataType">型の表記</param>
    public static string ProductScript(
        IDatabaseProvider provider,
        DialectTypeStatementForm form,
        string dataType
    )
    {
        Column ColumnOf(string name) =>
            new()
            {
                Name = name,
                DataType = dataType,
                IsNullable = !form.Id.Contains("not-null", StringComparison.Ordinal),
            };

        if (form.Id.StartsWith("create", StringComparison.Ordinal))
        {
            return provider.DdlGenerator.Build(
                new ErDiagram
                {
                    TargetDbms = provider.Name,
                    Entities = [new Entity { TableName = NewTable, Columns = [ColumnOf("c")] }],
                }
            );
        }

        var origin = new MergedOrigin([]);
        SyncStep step = form.Id.StartsWith("add", StringComparison.Ordinal)
            ? new AddColumnStep(origin, ExistingTable, ColumnOf("n"))
            : AlterStep(ColumnOf(form.Id == "alter-collate" ? "s" : "c"));

        return provider.SyncScriptBuilder.Build(new SyncPlan { Steps = [step] });

        // 相手の表の列は、NULL を許す別の長さの文字列
        AlterColumnStep AlterStep(Column column) =>
            new(
                origin,
                ExistingTable,
                column,
                new Column { Name = column.Name, DataType = "varchar(77)" }
            );
    }

    /// <summary>後ろの語の並びに続けて置ける配列</summary>
    private static readonly string[] ArraySuffixes = ["", "[]", "[3]", " array", " array[3]"];

    /// <summary>名前の後ろの引数</summary>
    /// <remarks>無し・数・2 つの数・語・単位の語つき・語と数。</remarks>
    private static readonly string[] Arguments = ["", "(3)", "(10,2)", "(a)", "(10 char)", "(a,3)"];

    /// <summary>値リストの型（中身の文字は列の値で、文の一部にならない）</summary>
    private static readonly string[] ValueLists =
    [
        "enum('it''s','b')",
        "enum('a;b','c')",
        "enum('x--y','c')",
        "enum('-- a','c')",
        "enum('a/*b','c')",
        "enum('a*/b','c')",
        "enum('日本語','한국어','é')",
        "set('it''s','a;b','x--y','a/*b')",
        "set('日本語','é')",
    ];

    /// <summary>範囲の引数を持つ期間の型</summary>
    private static readonly string[] IntervalsWithArguments =
    [
        "interval day(2) to second(6)",
        "interval day to second(3)",
        "interval year(2) to month",
        "interval second(3)",
    ];

    /// <summary>普段の実行でも流す綴り（普通の型 × 後ろの語の並び × 配列・複数語の名前 × 引数・型の表の安全性の行の綴り）</summary>
    /// <param name="dialect">方言</param>
    /// <remarks>並びと配列の組は先頭の普通の型だけに付ける（全部の普通の型に付ける組は夜間に流す）。</remarks>
    public static IReadOnlyList<string> RegularSpellings(string dialect) =>
        [
            .. Listed(Of(dialect).PlainTypes[0])
                .Concat(
                    Of(dialect)
                        .PlainTypes.SelectMany(name =>
                            DialectTypeRows
                                .TypeTails.Select(tail => $"{name} {tail}")
                                .Concat(ArraySuffixes.Select(suffix => name + suffix))
                        )
                )
                .Concat(DialectTypeRows.MultiWordTypeNames.SelectMany(WithArguments))
                .Concat(DialectTypeRows.MultiWordTypeNames.Select(name => $"{name}[]"))
                .Concat(
                    IntervalsWithArguments.SelectMany(type =>
                        ArraySuffixes.Select(suffix => type + suffix)
                    )
                )
                .Concat(
                    ValueLists.SelectMany(list => ArraySuffixes.Select(suffix => list + suffix))
                )
                .Concat(SafeTextRowSpellings())
                .Distinct(StringComparer.Ordinal),
        ];

    /// <summary>方言の語の後ろに続ける語（名前・括弧の引数・名前と引数）</summary>
    public static IReadOnlyList<string> Operands { get; } = ["x", "(x)", "f(1)"];

    /// <summary>1 語の名前と引数の綴り</summary>
    /// <param name="word">1 語目の語</param>
    public static IEnumerable<string> WithArguments(string word) =>
        Arguments.Select(argument => word + argument);

    /// <summary>名前に、後ろの語の並びと配列を付けた綴り</summary>
    /// <param name="name">名前（引数つきも可）</param>
    public static IEnumerable<string> Listed(string name) =>
        DialectTypeRows
            .TypeTails.Select(tail => $" {tail}")
            .Prepend(string.Empty)
            .SelectMany(tail => ArraySuffixes.Select(suffix => name + tail + suffix));

    /// <summary>型の表の、安全性の行の綴り（空・空白だけの型は除く）</summary>
    private static IEnumerable<string> SafeTextRowSpellings() =>
        DialectTypeRows
            .Table.Where(row => row.Input.Facet == DialectTypeFacets.SafeText)
            .Select(row => row.Input.Input)
            .OfType<string>()
            .Where(text => !string.IsNullOrWhiteSpace(text));

    /// <summary>SQL Server の語（T-SQL の文書の予約語と、列の定義・表の定義の構文に現れる語を手で並べたもの）</summary>
    /// <remarks>SQL Server のカタログは語の一覧を持たない。</remarks>
    public static IReadOnlyList<string> SqlServerKeywords { get; } =
        Words(
            """
            ADD ALL ALTER AND ANY AS ASC AUTHORIZATION BACKUP BEGIN BETWEEN BREAK BROWSE BULK BY CASCADE CASE CHECK CHECKPOINT CLOSE
            CLUSTERED COALESCE COLLATE COLUMN COMMIT COMPUTE CONSTRAINT CONTAINS CONTAINSTABLE CONTINUE CONVERT CREATE CROSS CURRENT
            CURRENT_DATE CURRENT_TIME CURRENT_TIMESTAMP CURRENT_USER CURSOR DATABASE DBCC DEALLOCATE DECLARE DEFAULT DELETE DENY DESC
            DISK DISTINCT DISTRIBUTED DOUBLE DROP DUMP ELSE END ERRLVL ESCAPE EXCEPT EXEC EXECUTE EXISTS EXIT EXTERNAL FETCH FILE
            FILLFACTOR FOR FOREIGN FREETEXT FREETEXTTABLE FROM FULL FUNCTION GOTO GRANT GROUP HAVING HOLDLOCK IDENTITY IDENTITY_INSERT
            IDENTITYCOL IF IN INDEX INNER INSERT INTERSECT INTO IS JOIN KEY KILL LEFT LIKE LINENO LOAD MERGE NATIONAL NOCHECK
            NONCLUSTERED NOT NULL NULLIF OF OFF OFFSETS ON OPEN OPENDATASOURCE OPENQUERY OPENROWSET OPENXML OPTION OR ORDER OUTER
            OVER PERCENT PIVOT PLAN PRECISION PRIMARY PRINT PROC PROCEDURE PUBLIC RAISERROR READ READTEXT RECONFIGURE REFERENCES
            REPLICATION RESTORE RESTRICT RETURN REVERT REVOKE RIGHT ROLLBACK ROWCOUNT ROWGUIDCOL RULE SAVE SCHEMA SECURITYAUDIT SELECT
            SEMANTICKEYPHRASETABLE SEMANTICSIMILARITYDETAILSTABLE SEMANTICSIMILARITYTABLE SESSION_USER SET SETUSER SHUTDOWN SOME
            STATISTICS SYSTEM_USER TABLE TABLESAMPLE TEXTSIZE THEN TO TOP TRAN TRANSACTION TRIGGER TRUNCATE TRY_CONVERT TSEQUAL UNION
            UNIQUE UNPIVOT UPDATE UPDATETEXT USE USER VALUES VARYING VIEW WAITFOR WHEN WHERE WHILE WITH WITHIN WRITETEXT
            SPARSE MASKED FILESTREAM GENERATED ALWAYS HIDDEN ENCRYPTED PERSISTED PERIOD COLUMN_SET CONTENT DOCUMENT MAX COLUMNSTORE
            HASH INCLUDE LEDGER NODE EDGE CONNECTION ONLINE THROW GO LANGUAGE MEMBER ROLE LOGIN SEQUENCE SYNONYM TYPE
            """
        );

    /// <summary>SQLite の語（SQLite の文書「SQLite Keywords」の一覧を手で写したもの）</summary>
    public static IReadOnlyList<string> SqliteKeywords { get; } =
        Words(
            """
            ABORT ACTION ADD AFTER ALL ALTER ALWAYS ANALYZE AND AS ASC ATTACH AUTOINCREMENT BEFORE BEGIN BETWEEN BY CASCADE CASE CAST
            CHECK COLLATE COLUMN COMMIT CONFLICT CONSTRAINT CREATE CROSS CURRENT CURRENT_DATE CURRENT_TIME CURRENT_TIMESTAMP DATABASE
            DEFAULT DEFERRABLE DEFERRED DELETE DESC DETACH DISTINCT DO DROP EACH ELSE END ESCAPE EXCEPT EXCLUDE EXCLUSIVE EXISTS
            EXPLAIN FAIL FILTER FIRST FOLLOWING FOR FOREIGN FROM FULL GENERATED GLOB GROUP GROUPS HAVING IF IGNORE IMMEDIATE IN INDEX
            INDEXED INITIALLY INNER INSERT INSTEAD INTERSECT INTO IS ISNULL JOIN KEY LAST LEFT LIKE LIMIT MATCH MATERIALIZED NATURAL
            NO NOT NOTHING NOTNULL NULL NULLS OF OFFSET ON OR ORDER OTHERS OUTER OVER PARTITION PLAN PRAGMA PRECEDING PRIMARY QUERY
            RAISE RANGE RECURSIVE REFERENCES REGEXP REINDEX RELEASE RENAME REPLACE RESTRICT RETURNING RIGHT ROLLBACK ROW ROWS
            SAVEPOINT SELECT SET TABLE TEMP TEMPORARY THEN TIES TO TRANSACTION TRIGGER UNBOUNDED UNION UNIQUE UPDATE USING VACUUM
            VALUES VIEW VIRTUAL WHEN WHERE WINDOW WITH WITHOUT STORED STRICT ROWID
            """
        );

    /// <summary>空白と改行で区切った語の並び</summary>
    private static IReadOnlyList<string> Words(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
}
