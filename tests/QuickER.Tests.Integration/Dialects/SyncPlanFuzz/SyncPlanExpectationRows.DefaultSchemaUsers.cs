using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using X = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.RealCrossDialectScenarios;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 実 DB の段の期待の行（既定のスキーマが <c>ds_app</c> の利用者でつなぐ同期）。同期は、取り込んだ既定のスキーマ（<c>dbo</c>・<c>public</c>）の
/// 表だけを変え、修飾の無い新しい表も同じスキーマに作り、利用者の既定のスキーマに触らない
/// </summary>
/// <remarks>
/// 表は、親 <c>ds_p</c>（id・u・w）と子 <c>ds_c</c>（id・v・x）、外部キー <c>fk_ds</c>（v → id）、一意制約 <c>uq_ds</c>（u）。同じ名前・同じ形の
/// 表を <c>ds_app</c> にも置く水準と、置かない水準を、変える・消す・参照する・修飾の無い新しい表と結ぶの 4 つの変更のどれにも掛ける。
/// 既定のスキーマに表を作れない利用者では、新しい表の追加が断られ、作れる <c>ds_app</c> にも表ができない。
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>利用者の既定のスキーマ</summary>
    private const string UserSchema = "ds_app";

    /// <summary>既定のスキーマが <see cref="UserSchema"/> の利用者の名前とパスワード（使い捨てのコンテナの中だけの値）</summary>
    private const string SchemaUser = "qer_ds_app";

    /// <summary>既定のスキーマが <see cref="UserSchema"/> で、そこにだけ表を作れる利用者</summary>
    private const string LimitedUser = "qer_ds_limited";

    private const string SchemaUserPassword = "Qer_ds_app#2026!";

    /// <summary>既定のスキーマが違う利用者の行の数（方言ごと）</summary>
    private const int DefaultSchemaUserRealRowCount = 9;

    /// <summary>既定のスキーマが違う利用者の行</summary>
    private static IEnumerable<ExpectationRow> DefaultSchemaUserRows() =>
        [.. DefaultSchemaUserChangeRows(), DefaultSchemaCreateRefusedRow()];

    /// <summary>変更の種類 × 利用者の既定のスキーマに同じ名前の表があるか</summary>
    private static IEnumerable<ExpectationRow> DefaultSchemaUserChangeRows() =>
        from beside in new[] { true, false }
        from change in new (string Slug, string Description, Action<S, string> Apply)[]
        {
            ("changes-tables", "列・型・主キー・一意制約・説明の変更", ChangeDefaultSchemaTables),
            ("drops-tables", "表・一意制約の削除", DropDefaultSchemaTables),
            (
                "references-tables",
                "外部キーの追加・作り直しと、新しい表からの参照",
                ReferenceDefaultSchemaTables
            ),
            (
                "new-plain-table",
                "修飾の無い新しい表と、その表が子・親になる外部キーの追加",
                AddPlainTableBesideDefaultSchema
            ),
        }
        select Row(
                $"realdb-default-schema-user-{change.Slug}-{(beside ? "beside-same-names" : "without-same-names")}",
                $"[Integration] 既定のスキーマが ds_app の利用者でつないだ同期の{change.Description}は、取り込んだ既定のスキーマの表へ当たる（ds_app に同じ名前の表が{(beside ? "あり、その表は変わらない" : "無い")}）",
                DefaultSchemaDialects
            )
            .LiveWith(w =>
            {
                DefaultSchemaUserTables(w.Live, w.Capability, schema: null);

                // PostgreSQL の取込は public だけを読むので、ds_app の表は図に入れず、SQL で作る
                if (beside && w.Capability == DialectNames.SqlServer)
                {
                    DefaultSchemaUserTables(w.Live, w.Capability, UserSchema);
                }
            })
            .TargetFromLive(s =>
                change.Apply(
                    s,
                    // TargetFromLive は方言を渡さないので、列の型の綴りから決める
                    s["ds_p"].Columns[0].DataType == X.IntType(DialectNames.SqlServer)
                        ? DialectNames.SqlServer
                        : DialectNames.PostgreSql
                )
            )
            .Select(items =>
            {
                foreach (var item in items.Where(i => i.IsSelectable))
                {
                    item.IsSelected = true;
                }
            })
            .Expect(e => e.Excluded.Empty().Exception.Empty())
            .OnRealDatabase(r =>
            {
                r.Prepare(
                        $"IF SCHEMA_ID(N'{UserSchema}') IS NULL EXEC(N'CREATE SCHEMA [{UserSchema}]');",
                        DialectNames.SqlServer
                    )
                    .Prepare(
                        $"DROP SCHEMA IF EXISTS \"{UserSchema}\" CASCADE; CREATE SCHEMA \"{UserSchema}\";",
                        DialectNames.PostgreSql
                    )
                    .Setup(SqlServerSchemaUserSql, DialectNames.SqlServer)
                    .Setup(PostgreSqlSchemaUserSql, DialectNames.PostgreSql);

                if (beside)
                {
                    r.Setup(PostgreSqlUserSchemaTablesSql, DialectNames.PostgreSql);
                }

                if (change.Slug == "new-plain-table")
                {
                    ExpectPlainTableLinks(r);
                }

                r.ConnectAs(SchemaUser, SchemaUserPassword)
                    .Query("user-schema", SqlServerUserSchemaQuery, DialectNames.SqlServer)
                    .Query("user-schema", PostgreSqlUserSchemaQuery, DialectNames.PostgreSql)
                    .Teardown(
                        $"DROP SCHEMA IF EXISTS \"{UserSchema}\" CASCADE;",
                        DialectNames.PostgreSql
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.AfterDiff.Empty();
                        e.Probe("user-schema").Exact(beside ? UserSchemaTableLines : []);
                    });
            })
            .Tagged(DefaultSchemaNameRealTag);

    /// <summary>
    /// 既定のスキーマに表を作る権限が無く、自分のスキーマには作れる利用者の、修飾の無い新しい表の追加（断られ、どちらのスキーマも変わらない）
    /// </summary>
    private static ExpectationRow DefaultSchemaCreateRefusedRow() =>
        Row(
                "realdb-default-schema-user-new-plain-table-refused-without-create-right",
                "[Integration] 既定のスキーマが ds_app で、dbo・public に表を作る権限の無い利用者がつないだ同期の、修飾の無い新しい表の追加は断られ、作る権限のある ds_app にも表を作らない",
                DefaultSchemaDialects
            )
            .LiveWith(w => DefaultSchemaUserTables(w.Live, w.Capability, schema: null))
            .TargetFromLive(s =>
            {
                var type = s["ds_p"].Columns[0].DataType;
                s.Table("ds_new", S.Pk("id", type));
            })
            .Select(items =>
            {
                foreach (var item in items.Where(i => i.IsSelectable))
                {
                    item.IsSelected = true;
                }
            })
            .Expect(e => e.Excluded.Empty().Exception.Empty())
            .OnRealDatabase(r =>
                r.Prepare(
                        $"IF SCHEMA_ID(N'{UserSchema}') IS NULL EXEC(N'CREATE SCHEMA [{UserSchema}]');",
                        DialectNames.SqlServer
                    )
                    .Prepare(
                        $"DROP SCHEMA IF EXISTS \"{UserSchema}\" CASCADE; CREATE SCHEMA \"{UserSchema}\";",
                        DialectNames.PostgreSql
                    )
                    .Setup(SqlServerLimitedUserSql, DialectNames.SqlServer)
                    .Setup(PostgreSqlLimitedUserSql, DialectNames.PostgreSql)
                    .ConnectAs(LimitedUser, SchemaUserPassword)
                    .Query("user-schema", SqlServerUserSchemaQuery, DialectNames.SqlServer)
                    .Query("user-schema", PostgreSqlUserSchemaQuery, DialectNames.PostgreSql)
                    .Teardown(
                        $"DROP SCHEMA IF EXISTS \"{UserSchema}\" CASCADE;",
                        DialectNames.PostgreSql
                    )
                    .ExpectsUnwarnedFailure(
                        "モデルの外の物：つないだ利用者に、既定のスキーマへ表を作る権限が無い（取込は利用者の権限を読まない）"
                    )
                    .Expect(e =>
                    {
                        e.For(
                            DialectNames.SqlServer,
                            x =>
                                x.Outcome.Exact(
                                    "failed: *schema name \"dbo\"*do not have permission to use it*"
                                )
                        );
                        e.For(
                            DialectNames.PostgreSql,
                            x => x.Outcome.Exact("failed: *permission denied for schema public*")
                        );
                        e.Unchanged();
                        e.Probe("user-schema").Empty();
                    })
            )
            .Tagged(DefaultSchemaNameRealTag);

    /// <summary>利用者の既定のスキーマに先に置いた表の行（<c>user-schema</c> の面）</summary>
    private static string[] UserSchemaTableLines =>
        [
            "FK ds_c fk_ds",
            "PK ds_c",
            "PK ds_p",
            "UQ ds_p uq_ds",
            "column ds_c.id int",
            "column ds_c.v int",
            "column ds_c.x int",
            "column ds_p.id int",
            "column ds_p.u int",
            "column ds_p.w int",
        ];

    /// <summary>修飾の無い新しい表と結ぶ外部キーの、子と親の表がどのスキーマにあるか</summary>
    /// <param name="r">実 DB の段</param>
    /// <param name="tableSchema">図のスキーマの名前（指定が無ければ null）</param>
    private static void ExpectPlainTableLinks(RealStage r, string? tableSchema = null)
    {
        r.Query(
                "new-table-links",
                """
                SELECT f.name + N': ' + OBJECT_SCHEMA_NAME(f.parent_object_id) + N'.' + OBJECT_NAME(f.parent_object_id)
                    + N' -> ' + OBJECT_SCHEMA_NAME(f.referenced_object_id) + N'.' + OBJECT_NAME(f.referenced_object_id)
                FROM sys.foreign_keys f WHERE f.name IN (N'fk_ds_new', N'fk_ds_back') ORDER BY f.name;
                """,
                DialectNames.SqlServer
            )
            .Query(
                "new-table-links",
                """
                SELECT k.conname || ': ' || cn.nspname || '.' || c.relname || ' -> ' || pn.nspname || '.' || p.relname
                FROM pg_constraint k
                JOIN pg_class c ON c.oid = k.conrelid JOIN pg_namespace cn ON cn.oid = c.relnamespace
                JOIN pg_class p ON p.oid = k.confrelid JOIN pg_namespace pn ON pn.oid = p.relnamespace
                WHERE k.conname IN ('fk_ds_new', 'fk_ds_back') ORDER BY k.conname;
                """,
                DialectNames.PostgreSql
            )
            .Expect(e =>
            {
                foreach (
                    var (dialect, defaultSchema) in new[]
                    {
                        (DialectNames.SqlServer, "dbo"),
                        (DialectNames.PostgreSql, "public"),
                    }
                )
                {
                    var schema = tableSchema ?? defaultSchema;
                    e.For(
                        dialect,
                        x =>
                            x.Probe("new-table-links")
                                .Exact(
                                    $"fk_ds_back: {schema}.ds_c -> {schema}.ds_new",
                                    $"fk_ds_new: {schema}.ds_new -> {schema}.ds_p"
                                )
                    );
                }
            });
    }

    /// <summary>
    /// 利用者を作る文。プールに残った接続を使い回せるよう、行をまたいで消さずに使う（消すのは <see cref="UserSchema"/> の中身だけ）
    /// </summary>
    private const string SqlServerSchemaUserSql = $"""
        IF SUSER_ID(N'{SchemaUser}') IS NULL CREATE LOGIN [{SchemaUser}] WITH PASSWORD = N'{SchemaUserPassword}', CHECK_POLICY = OFF;
        GO
        IF USER_ID(N'{SchemaUser}') IS NULL CREATE USER [{SchemaUser}] FOR LOGIN [{SchemaUser}] WITH DEFAULT_SCHEMA = [{UserSchema}];
        GO
        ALTER ROLE [db_owner] ADD MEMBER [{SchemaUser}];
        GO
        """;

    /// <inheritdoc cref="SqlServerSchemaUserSql"/>
    private const string PostgreSqlSchemaUserSql = $"""
        DO $$ BEGIN
            IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{SchemaUser}') THEN
                CREATE ROLE "{SchemaUser}" LOGIN SUPERUSER PASSWORD '{SchemaUserPassword}';
            END IF;
        END $$;
        ALTER ROLE "{SchemaUser}" SET search_path = "{UserSchema}", public;
        """;

    /// <summary>読み取りと、<see cref="UserSchema"/> に表を作ることだけができる利用者を作る文</summary>
    private const string SqlServerLimitedUserSql = $"""
        IF SUSER_ID(N'{LimitedUser}') IS NULL CREATE LOGIN [{LimitedUser}] WITH PASSWORD = N'{SchemaUserPassword}', CHECK_POLICY = OFF;
        GO
        IF USER_ID(N'{LimitedUser}') IS NULL CREATE USER [{LimitedUser}] FOR LOGIN [{LimitedUser}] WITH DEFAULT_SCHEMA = [{UserSchema}];
        GO
        GRANT SELECT, VIEW DEFINITION, CREATE TABLE TO [{LimitedUser}];
        GRANT CONTROL ON SCHEMA::[{UserSchema}] TO [{LimitedUser}];
        GO
        """;

    /// <inheritdoc cref="SqlServerLimitedUserSql"/>
    private const string PostgreSqlLimitedUserSql = $"""
        DO $$ BEGIN
            IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{LimitedUser}') THEN
                CREATE ROLE "{LimitedUser}" LOGIN PASSWORD '{SchemaUserPassword}';
            END IF;
        END $$;
        ALTER ROLE "{LimitedUser}" SET search_path = "{UserSchema}", public;
        GRANT USAGE ON SCHEMA public TO "{LimitedUser}";
        GRANT USAGE, CREATE ON SCHEMA "{UserSchema}" TO "{LimitedUser}";
        """;

    private const string PostgreSqlUserSchemaTablesSql = $"""
        CREATE TABLE "{UserSchema}"."ds_p" ("id" integer NOT NULL PRIMARY KEY, "u" integer NOT NULL, "w" integer, CONSTRAINT "uq_ds" UNIQUE ("u"));
        CREATE TABLE "{UserSchema}"."ds_c" ("id" integer NOT NULL PRIMARY KEY, "v" integer NOT NULL, "x" integer NOT NULL, CONSTRAINT "fk_ds" FOREIGN KEY ("v") REFERENCES "{UserSchema}"."ds_p" ("id"));
        """;

    /// <summary>利用者の既定のスキーマの、列・制約・説明（既定の名前の主キーは名前を出さない）</summary>
    private const string SqlServerUserSchemaQuery = $"""
        SELECT line FROM (
            SELECT N'column ' + t.name + N'.' + c.name + N' ' + TYPE_NAME(c.user_type_id) AS line
            FROM sys.tables t JOIN sys.columns c ON c.object_id = t.object_id WHERE t.schema_id = SCHEMA_ID(N'{UserSchema}')
            UNION ALL
            SELECT CASE o.type WHEN 'PK' THEN N'PK ' + p.name WHEN 'UQ' THEN N'UQ ' + p.name + N' ' + o.name ELSE N'FK ' + p.name + N' ' + o.name END
            FROM sys.objects o JOIN sys.objects p ON p.object_id = o.parent_object_id
            WHERE o.schema_id = SCHEMA_ID(N'{UserSchema}') AND o.type IN ('PK', 'UQ', 'F')
            UNION ALL
            SELECT N'description ' + t.name FROM sys.extended_properties ep JOIN sys.tables t ON t.object_id = ep.major_id
            WHERE ep.class = 1 AND t.schema_id = SCHEMA_ID(N'{UserSchema}')
        ) lines ORDER BY line COLLATE Latin1_General_BIN2;
        """;

    /// <inheritdoc cref="SqlServerUserSchemaQuery"/>
    private const string PostgreSqlUserSchemaQuery = $"""
        SELECT line FROM (
            SELECT 'column ' || c.relname || '.' || a.attname || ' ' || replace(format_type(a.atttypid, a.atttypmod), 'integer', 'int') AS line
            FROM pg_class c JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped
            WHERE c.relkind = 'r' AND c.relnamespace = to_regnamespace('{UserSchema}')
            UNION ALL
            SELECT CASE k.contype WHEN 'p' THEN 'PK ' || c.relname WHEN 'u' THEN 'UQ ' || c.relname || ' ' || k.conname ELSE 'FK ' || c.relname || ' ' || k.conname END
            FROM pg_constraint k JOIN pg_class c ON c.oid = k.conrelid
            WHERE k.contype IN ('p', 'u', 'f') AND c.relnamespace = to_regnamespace('{UserSchema}')
            UNION ALL
            SELECT 'description ' || c.relname FROM pg_description d JOIN pg_class c ON c.oid = d.objoid AND d.classoid = 'pg_class'::regclass
            WHERE c.relnamespace = to_regnamespace('{UserSchema}')
        ) lines ORDER BY line COLLATE "C";
        """;

    private static void DefaultSchemaUserTables(S s, string dialect, string? schema)
    {
        var type = X.IntType(dialect);
        var prefix = schema is null ? "" : $"{schema}.";
        s.Table($"{prefix}ds_p", S.Pk("id", type), S.NotNull("u", type), S.Nullable("w", type));
        s.Table($"{prefix}ds_c", S.Pk("id", type), S.NotNull("v", type), S.NotNull("x", type));
        s.Unique($"{prefix}ds_p", "uq_ds", "u");
        s.Fk($"{prefix}ds_p", $"{prefix}ds_c", "fk_ds", ("id", "v"));
    }

    /// <summary>列の追加・削除、一意制約のある列の型の変更、主キーの変更、一意制約の追加、表と列の説明</summary>
    private static void ChangeDefaultSchemaTables(S s, string dialect)
    {
        s["ds_p"].Columns.Add(S.Nullable("n", X.IntType(dialect)));
        s["ds_p"].Columns.Remove(s.Col("ds_p", "w"));
        s.Col("ds_p", "u").DataType = X.BigIntType(dialect);
        s["ds_p"].Description = "parent table";
        s.Col("ds_p", "u").Description = "unique value";
        s.Col("ds_c", "x").IsPrimaryKey = true;
        s.PrimaryKeyOrder("ds_c", "id", "x");
        s.Unique("ds_c", null, "v");
    }

    /// <summary>子の表（外部キーを持つ）と、親の一意制約を消す</summary>
    private static void DropDefaultSchemaTables(S s, string dialect)
    {
        var child = s["ds_c"];
        s.Relationships.RemoveAll(r => r.TargetEntityId == child.Id);
        s.Entities.Remove(child);
        s["ds_p"].UniqueConstraints.Clear();
    }

    /// <summary>外部キー fk_ds の親の列を変え、名前の無い外部キーと、既定のスキーマで修飾した新しい表からの外部キーを足す</summary>
    private static void ReferenceDefaultSchemaTables(S s, string dialect)
    {
        var child = s["ds_c"];
        s.Relationships.RemoveAll(r => r.TargetEntityId == child.Id);
        s.Fk("ds_p", "ds_c", "fk_ds", ("u", "v"));
        s.Fk("ds_p", "ds_c", null, ("id", "x"));
        var added = DefaultSchemaName(dialect, "ds_new", qualified: true);
        s.Table(added, S.Pk("id", X.IntType(dialect)), S.NotNull("p_id", X.IntType(dialect)));
        s.Fk("ds_p", added, "fk_ds_new", ("id", "p_id"));
    }

    /// <summary>説明のある修飾の無い新しい表と、その表が子になる外部キー・親になる外部キー</summary>
    private static void AddPlainTableBesideDefaultSchema(S s, string dialect)
    {
        s.Table("ds_new", S.Pk("id", X.IntType(dialect)), S.NotNull("p_id", X.IntType(dialect)));
        s["ds_new"].Description = "new table";
        s.Col("ds_new", "p_id").Description = "parent id";
        s.Fk("ds_p", "ds_new", "fk_ds_new", ("id", "p_id"));
        s.Fk("ds_new", "ds_c", "fk_ds_back", ("id", "x"));
    }
}
