using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using X = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.RealCrossDialectScenarios;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 図がスキーマの名前を持つときの期待の行。修飾の無い表は図のスキーマの表で、同期は方言の既定のスキーマ（<c>dbo</c>・<c>public</c>）に
/// ある同じ名前の表に触らず、図のスキーマの外の表を削除の候補に出さない
/// </summary>
/// <remarks>
/// 実 DB の行は、図のスキーマ <c>sales</c> に親 <c>ds_p</c> と子 <c>ds_c</c> を置き、既定のスキーマに、同じ表の名前・同じ制約の名前で列だけが
/// 違う「おとり」を置く。図はおとりを持たず、差分の選べる項目を全部選ぶ。
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>図のスキーマの名前</summary>
    private const string DiagramSchema = "sales";

    /// <summary>図のスキーマの実 DB の行の数（SQL Server と PostgreSQL のどちらも流す行）</summary>
    private const int TableSchemaRealRowCount = 5;

    /// <summary>図がスキーマの名前を持つ行</summary>
    private static IEnumerable<ExpectationRow> TableSchemaRows() =>
        [.. TableSchemaChangedRows(), .. TableSchemaRealRows(), VanishedForeignKeyRow()];

    /// <summary>
    /// 外す外部キーが、比べた後に DB から消えていても、名前つきで外す文は断られない。別のスキーマにある同じ名前の外部キーは、外す外部キーが
    /// 在る証拠に数えず、外しもしない
    /// </summary>
    private static ExpectationRow VanishedForeignKeyRow() =>
        Row(
                "realdb-table-schema-dropped-foreign-key-already-gone-beside-same-name",
                "[Integration] 比べた後に外部キーが消えていても、名前つきで外す文は断られず、別のスキーマにある同じ名前の外部キーを外さない",
                DefaultSchemaDialects
            )
            .InTableSchema(DiagramSchema)
            .LiveWith(w =>
            {
                DefaultSchemaUserTables(w.Live, w.Capability, schema: null);

                // PostgreSQL の取込は図のスキーマだけを読むので、おとりは図に入れず、SQL で作る
                if (w.Capability == DialectNames.SqlServer)
                {
                    DecoyTables(w.Live, w.Capability, "dbo");
                }
            })
            .TargetFromLive(s =>
            {
                RemoveOutsideTables(s, "dbo");
                s.Relationships.Clear();
            })
            .Select(RealScenarios.SelectAll)
            .Expect(e => e.Sections.Exact("DropForeignKey: *").Excluded.Empty())
            .OnRealDatabase(r =>
                r.Prepare(
                        $"IF SCHEMA_ID(N'{DiagramSchema}') IS NULL EXEC(N'CREATE SCHEMA [{DiagramSchema}]');",
                        DialectNames.SqlServer
                    )
                    .Prepare(
                        $"DROP SCHEMA IF EXISTS \"{DiagramSchema}\" CASCADE; CREATE SCHEMA \"{DiagramSchema}\";",
                        DialectNames.PostgreSql
                    )
                    .Setup(PostgreSqlDecoyTablesSql, DialectNames.PostgreSql)
                    // 流す文の前に、外す外部キーを消す
                    .RunSavedFileAfter(
                        $"ALTER TABLE \"{DiagramSchema}\".\"ds_c\" DROP CONSTRAINT \"fk_ds\";"
                    )
                    .Query(
                        "decoy",
                        DecoyQuery(SqlServerUserSchemaQuery, "dbo"),
                        DialectNames.SqlServer
                    )
                    .Query(
                        "decoy",
                        DecoyQuery(PostgreSqlUserSchemaQuery, "public"),
                        DialectNames.PostgreSql
                    )
                    .Teardown(
                        $"DROP SCHEMA IF EXISTS \"{DiagramSchema}\" CASCADE;",
                        DialectNames.PostgreSql
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.AfterDiff.Empty();
                        e.Probe("decoy").Exact(DecoyLines);
                    })
            )
            .Tagged(DefaultSchemaNameRealTag);

    /// <summary>
    /// 図のスキーマの名前 × DB の表 × 図の表の、差分に出る項目。DB の表は、取込が図のスキーマの名前で返す形（図のスキーマの表は修飾なし）
    /// </summary>
    private static IEnumerable<ExpectationRow> TableSchemaChangedRows()
    {
        string[] sqlServer = [DialectNames.SqlServer];
        string[] others = [DialectNames.MySql, DialectNames.Oracle, DialectNames.Sqlite];

        foreach (
            var (slug, description, dialects, schema, live, target, expected) in ((
                string,
                string,
                string[],
                string?,
                string[],
                string[],
                string[]
            )[])
                [
                    (
                        "none-other-schema-table",
                        "図のスキーマの名前が無ければ、図に無いほかのスキーマの表は削除の候補になる",
                        sqlServer,
                        null,
                        ["sales.x"],
                        [],
                        ["DropTable sales.x *"]
                    ),
                    (
                        "own-schema-table",
                        "図に無い、図のスキーマの表は削除の候補になる",
                        DefaultSchemaDialects,
                        DiagramSchema,
                        ["x"],
                        [],
                        ["DropTable x *"]
                    ),
                    (
                        "outside-tables",
                        "図に無くても、図のスキーマの外の表（既定のスキーマを含む）は削除の候補に出ない",
                        sqlServer,
                        DiagramSchema,
                        ["dbo.x", "hr.x"],
                        [],
                        []
                    ),
                    (
                        "outside-table-beside-same-name",
                        "図のスキーマの表は、同じ名前の外の表とは別の表として比べる",
                        sqlServer,
                        DiagramSchema,
                        ["x", "dbo.x"],
                        ["x"],
                        []
                    ),
                    (
                        "explicit-default-schema",
                        "方言の既定のスキーマの名前を書いた図も、外の表を削除の候補に出さない",
                        sqlServer,
                        "dbo",
                        ["x", "hr.x"],
                        [],
                        ["DropTable x *"]
                    ),
                    (
                        "to-another-schema",
                        "図のスキーマを変えると、図の表は新しいスキーマへの追加になり、前のスキーマの表は削除の候補に出ない",
                        sqlServer,
                        "hr",
                        ["sales.x"],
                        ["x"],
                        ["AddTable x *"]
                    ),
                    (
                        "back-to-none",
                        "図のスキーマを空へ戻すと、図の表は既定のスキーマへの追加になり、前のスキーマの表は削除の候補になる",
                        sqlServer,
                        null,
                        ["sales.x"],
                        ["x"],
                        ["AddTable x *", "DropTable sales.x *"]
                    ),
                    (
                        "qualified-with-own-schema",
                        "図のスキーマで修飾した図の表は、取込が返す修飾の無い表と同じ表",
                        DefaultSchemaDialects,
                        DiagramSchema,
                        ["x"],
                        ["SALES.x"],
                        []
                    ),
                    (
                        "ignored-by-other-dialects",
                        "スキーマの名前を持たない方言は、図のスキーマの名前を読まない（外の表も削除の候補になる）",
                        others,
                        DiagramSchema,
                        ["x", "hr.x"],
                        [],
                        ["DropTable x *", "DropTable hr.x *"]
                    ),
                ]
        )
        {
            var row = Row($"plan-table-schema-changed-{slug}", description, dialects)
                .LiveWith(w => TableSchemaTables(w.Live, w.Capability, live))
                .TargetWith(w => TableSchemaTables(w.Target, w.Capability, target))
                .Expect(e => e.Exception.Empty().Diff.Unordered(expected))
                .Tagged(TableSchemaChangedTag(dialects));
            yield return schema is null ? row : row.InTableSchema(schema);
        }

        yield return Row(
                "plan-table-schema-changed-outside-table-in-diagram-is-compared",
                "図に書いた、図のスキーマの外の表は比べる",
                sqlServer
            )
            .InTableSchema(DiagramSchema)
            .LiveWith(w => TableSchemaTables(w.Live, w.Capability, ["hr.x"]))
            .TargetFromLive(s =>
                s["hr.x"].Columns.Add(S.Nullable("n", X.IntType(DialectNames.SqlServer)))
            )
            .Expect(e => e.Diff.Single("AddColumn hr.x*"))
            .Tagged(TableSchemaChangedTag(sqlServer));

        yield return Row(
                "plan-table-schema-changed-outside-child-keeps-its-foreign-key",
                "図に無い外の子の表の外部キーは、削除の候補に出ない（図のスキーマの表への外部キーを含む）",
                sqlServer
            )
            .InTableSchema(DiagramSchema)
            .LiveWith(w => OutsideChild(w.Live, w.Capability))
            .TargetFromLive(s => RemoveOutsideTables(s, "hr"))
            .Expect(e => e.Diff.Empty())
            .Tagged(TableSchemaChangedTag(sqlServer));

        yield return Row(
                "plan-table-schema-changed-outside-child-references-changed-key",
                "図に無い外の子の表が参照する主キーの列の型の変更は、その外部キーとの型の食い違いを名指しで知らせる",
                sqlServer
            )
            .InTableSchema(DiagramSchema)
            .LiveWith(w => OutsideChild(w.Live, w.Capability))
            .TargetFromLive(s =>
            {
                RemoveOutsideTables(s, "hr");
                s.Col("ds_p", "id").DataType = X.BigIntType(DialectNames.SqlServer);
            })
            .Select(RealScenarios.SelectAll)
            .Expect(e =>
                e.Diff.Single("AlterColumn ds_p*")
                    .Warnings.Contains("ForeignKeyColumnTypeMismatch*hr.ds_c*")
            )
            .Tagged(TableSchemaChangedTag(sqlServer));
    }

    /// <summary>差分の行の札（流さない方言ごとに理由を書く）</summary>
    /// <param name="dialects">行を流す方言</param>
    private static RowTag TableSchemaChangedTag(string[] dialects) =>
        DialectNames
            .All.Except(dialects)
            .Aggregate(
                DefaultSchemaNameTag,
                (tag, dialect) =>
                    tag.Except(
                        dialect,
                        !DefaultSchemaDialects.Contains(dialect)
                                ? "図のスキーマの名前を読まない（plan-table-schema-changed-ignored-by-other-dialects の行が受ける）"
                            : dialects.Contains(DialectNames.SqlServer)
                                ? "取込が図のスキーマだけを読むので、ほかのスキーマの表は DB の図に入らない"
                            : "図のスキーマの名前を読む（ほかの plan-table-schema-changed-* の行が受ける）"
                    )
            );

    /// <summary>主キー id だけの表を並べる</summary>
    private static void TableSchemaTables(S s, string dialect, IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            s.Table(name, S.Pk("id", X.IntType(dialect)));
        }
    }

    /// <summary>図のスキーマの表 ds_p と、それを参照するスキーマ hr の表 ds_c</summary>
    private static void OutsideChild(S s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("ds_p", S.Pk("id", type));
        s.Table("hr.ds_c", S.Pk("id", type), S.NotNull("v", type));
        s.Fk("ds_p", "hr.ds_c", "fk_ds", ("id", "v"));
    }

    /// <summary>スキーマで修飾した表と、その表に触る外部キーを図から除く</summary>
    private static void RemoveOutsideTables(S s, string schema)
    {
        var outside = s
            .Entities.Where(e =>
                e.TableName.StartsWith(schema + ".", StringComparison.OrdinalIgnoreCase)
            )
            .Select(e => e.Id)
            .ToHashSet();
        s.Relationships.RemoveAll(r =>
            outside.Contains(r.SourceEntityId) || outside.Contains(r.TargetEntityId)
        );
        s.Entities.RemoveAll(e => outside.Contains(e.Id));
    }

    /// <summary>変更の種類ごとの、図のスキーマの表だけが変わり、おとりの定義と行が変わらない行</summary>
    private static IEnumerable<ExpectationRow> TableSchemaRealRows() =>
        from change in new (string Slug, string Description, Action<S, string> Apply)[]
        {
            ("changes-tables", "列・型・主キー・一意制約・説明の変更", ChangeDefaultSchemaTables),
            ("drops-tables", "表・一意制約の削除", DropDefaultSchemaTables),
            (
                "references-tables",
                "外部キーの追加・作り直しと、図のスキーマで修飾した新しい表からの参照",
                ReferenceDiagramSchemaTables
            ),
            (
                "new-plain-table",
                "修飾の無い新しい表と、その表が子・親になる外部キーの追加",
                AddPlainTableBesideDefaultSchema
            ),
        }
        select Row(
                $"realdb-table-schema-{change.Slug}-beside-same-names",
                $"[Integration] 図のスキーマが sales の同期の{change.Description}は sales の表へ当たり、既定のスキーマにある同じ名前の表の定義と行は変わらない",
                DefaultSchemaDialects
            )
            .InTableSchema(DiagramSchema)
            .LiveWith(w =>
            {
                DefaultSchemaUserTables(w.Live, w.Capability, schema: null);

                // PostgreSQL の取込は図のスキーマだけを読むので、おとりは図に入れず、SQL で作る
                if (w.Capability == DialectNames.SqlServer)
                {
                    DecoyTables(w.Live, w.Capability, "dbo");
                }
            })
            .TargetFromLive(s =>
            {
                RemoveOutsideTables(s, "dbo");
                change.Apply(
                    s,
                    // TargetFromLive は方言を渡さないので、列の型の綴りから決める
                    s["ds_p"].Columns[0].DataType == X.IntType(DialectNames.SqlServer)
                        ? DialectNames.SqlServer
                        : DialectNames.PostgreSql
                );
            })
            .Select(RealScenarios.SelectAll)
            .Expect(e => e.Excluded.Empty().Exception.Empty())
            .OnRealDatabase(r =>
            {
                r.Prepare(
                        $"IF SCHEMA_ID(N'{DiagramSchema}') IS NULL EXEC(N'CREATE SCHEMA [{DiagramSchema}]');",
                        DialectNames.SqlServer
                    )
                    .Prepare(
                        $"DROP SCHEMA IF EXISTS \"{DiagramSchema}\" CASCADE; CREATE SCHEMA \"{DiagramSchema}\";",
                        DialectNames.PostgreSql
                    )
                    .Setup(PostgreSqlDecoyTablesSql, DialectNames.PostgreSql)
                    .Setup(DecoyRowsSql("dbo"), DialectNames.SqlServer)
                    .Setup(DecoyRowsSql("public"), DialectNames.PostgreSql);

                if (change.Slug == "new-plain-table")
                {
                    ExpectPlainTableLinks(r, DiagramSchema);
                }

                r.Query(
                        "decoy",
                        DecoyQuery(SqlServerUserSchemaQuery, "dbo"),
                        DialectNames.SqlServer
                    )
                    .Query(
                        "decoy",
                        DecoyQuery(PostgreSqlUserSchemaQuery, "public"),
                        DialectNames.PostgreSql
                    )
                    .Query("decoy-rows", DecoyRowsQuery("dbo"), DialectNames.SqlServer)
                    .Query("decoy-rows", DecoyRowsQuery("public"), DialectNames.PostgreSql)
                    .Teardown(
                        $"DROP SCHEMA IF EXISTS \"{DiagramSchema}\" CASCADE;",
                        DialectNames.PostgreSql
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.AfterDiff.Empty();
                        e.Probe("decoy").Exact(DecoyLines);
                        e.Probe("decoy-rows").Exact("7", "8");
                    });
            })
            .Tagged(DefaultSchemaNameRealTag);

    /// <summary>おとりの表（図のスキーマの表と同じ表の名前・同じ制約の名前で、列 z だけが違う）</summary>
    private static void DecoyTables(S s, string dialect, string schema)
    {
        var type = X.IntType(dialect);
        s.Table($"{schema}.ds_p", S.Pk("id", type), S.NotNull("u", type), S.NotNull("z", type));
        s.Table($"{schema}.ds_c", S.Pk("id", type), S.NotNull("v", type), S.NotNull("z", type));
        s.Unique($"{schema}.ds_p", "uq_ds", "u");
        s.Fk($"{schema}.ds_p", $"{schema}.ds_c", "fk_ds", ("id", "v"));
    }

    /// <inheritdoc cref="DecoyTables"/>
    private const string PostgreSqlDecoyTablesSql = """
        CREATE TABLE "public"."ds_p" ("id" integer NOT NULL PRIMARY KEY, "u" integer NOT NULL, "z" integer NOT NULL, CONSTRAINT "uq_ds" UNIQUE ("u"));
        CREATE TABLE "public"."ds_c" ("id" integer NOT NULL PRIMARY KEY, "v" integer NOT NULL, "z" integer NOT NULL, CONSTRAINT "fk_ds" FOREIGN KEY ("v") REFERENCES "public"."ds_p" ("id"));
        """;

    private static string DecoyRowsSql(string schema) =>
        $"INSERT INTO \"{schema}\".\"ds_p\" (\"id\", \"u\", \"z\") VALUES (1, 1, 7); "
        + $"INSERT INTO \"{schema}\".\"ds_c\" (\"id\", \"v\", \"z\") VALUES (1, 1, 8);";

    /// <summary>おとりの列 z の値（親・子の順）</summary>
    private static string DecoyRowsQuery(string schema) =>
        $"SELECT \"z\" FROM \"{schema}\".\"ds_p\" UNION ALL SELECT \"z\" FROM \"{schema}\".\"ds_c\" ORDER BY \"z\";";

    private static string DecoyQuery(string userSchemaQuery, string schema) =>
        userSchemaQuery.Replace($"'{UserSchema}'", $"'{schema}'", StringComparison.Ordinal);

    /// <summary>おとりの列・制約（<c>decoy</c> の面。既定のスキーマにほかの物が無いことも見る）</summary>
    private static string[] DecoyLines =>
        [
            "FK ds_c fk_ds",
            "PK ds_c",
            "PK ds_p",
            "UQ ds_p uq_ds",
            "column ds_c.id int",
            "column ds_c.v int",
            "column ds_c.z int",
            "column ds_p.id int",
            "column ds_p.u int",
            "column ds_p.z int",
        ];

    /// <summary>外部キー fk_ds の親の列を変え、名前の無い外部キーと、図のスキーマで修飾した新しい表からの外部キーを足す</summary>
    private static void ReferenceDiagramSchemaTables(S s, string dialect)
    {
        var child = s["ds_c"];
        s.Relationships.RemoveAll(r => r.TargetEntityId == child.Id);
        s.Fk("ds_p", "ds_c", "fk_ds", ("u", "v"));
        s.Fk("ds_p", "ds_c", null, ("id", "x"));
        var added = $"{DiagramSchema}.ds_new";
        s.Table(added, S.Pk("id", X.IntType(dialect)), S.NotNull("p_id", X.IntType(dialect)));
        s.Fk("ds_p", added, "fk_ds_new", ("id", "p_id"));
    }
}
