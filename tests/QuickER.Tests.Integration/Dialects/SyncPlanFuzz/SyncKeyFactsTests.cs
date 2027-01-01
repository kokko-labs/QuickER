using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>外部キーとキーの食い違いの受け皿（<see cref="SyncKeyFacts"/>）を検証するテストクラス</summary>
/// <remarks>
/// DB は使わない。表 p（主キー id・列 u）と表 c（主キー id・列 ref）の図から本物の差分と計画を作り、断られた文とエラーと止まった後の DB だけを
/// 手で渡す。受ける形と、断られた文の表・制約・種類・止まった後の DB のどれか 1 つだけが違う形を並べる。
/// </remarks>
public sealed class SyncKeyFactsTests
{
    private const string MySqlKeyInUse =
        "Cannot drop index 'uq_u': needed in a foreign key constraint";

    private const string MySqlMissingKey =
        "Failed to add the foreign key constraint. Missing unique key for constraint 'fk_c' in the referenced table 'p'";

    private const string DropUnique = "ALTER TABLE `p` DROP INDEX `uq_u`;";

    /// <summary>1 行（<c>Statements</c> の最後が断られた文。<c>Stopped</c> が無ければ、止まった後の DB は同期の前と同じ）</summary>
    public sealed record Case(
        string Name,
        string Dialect,
        string Live,
        string Target,
        string[] Statements,
        string Error,
        bool? Explained,
        string? Stopped = null
    )
    {
        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>
    /// 行の一覧（図は、空白で区切った印で書く：<c>uq</c>＝一意制約 uq_u(u)・<c>uq-id</c>＝uq_u を (id, u) に・<c>uq2</c>＝一意制約
    /// uq_2(u)・<c>pk-u</c>＝主キーを u に・<c>fk</c>＝fk_c(ref)→p(u)・<c>fk2</c>＝同じ定義の fk_c2・<c>set-default</c>＝fk を SET DEFAULT に・
    /// <c>not-null</c>＝c.ref を NOT NULL に）
    /// </summary>
    public static TheoryData<Case> Cases() =>
        new(
            new Case(
                "selected-unique-drop",
                DialectNames.MySql,
                "uq fk",
                "fk",
                [DropUnique],
                MySqlKeyInUse,
                true
            ),
            new Case(
                "selected-unique-drop-in-prepared-statement",
                DialectNames.MySql,
                "uq fk",
                "fk",
                [
                    "SET @sql = 'ALTER TABLE `p` DROP INDEX `uq_u`';",
                    "PREPARE stmt FROM @sql;",
                    "EXECUTE stmt;",
                ],
                MySqlKeyInUse,
                true
            ),
            new Case(
                "statement-on-another-table",
                DialectNames.MySql,
                "uq fk",
                "fk",
                ["ALTER TABLE `q` DROP INDEX `uq_u`;"],
                MySqlKeyInUse,
                false
            ),
            new Case(
                "statement-on-another-constraint",
                DialectNames.MySql,
                "uq fk",
                "fk",
                ["ALTER TABLE `p` DROP INDEX `uq_x`;"],
                MySqlKeyInUse,
                false
            ),
            new Case(
                "statement-of-another-kind",
                DialectNames.MySql,
                "uq fk",
                "fk",
                ["ALTER TABLE `p` ADD CONSTRAINT `uq_u` UNIQUE (`u`);"],
                MySqlKeyInUse,
                false
            ),
            // 準備の文か断られた文が、断られる前に制約を変えていた
            new Case(
                "refused-change-already-changed-the-database",
                DialectNames.MySql,
                "uq uq2 fk fk2",
                "uq2 fk fk2",
                [DropUnique],
                MySqlKeyInUse,
                false,
                Stopped: "uq uq2 fk"
            ),
            // 外部キーも消す同期は、計画が先に外せば通る
            new Case(
                "foreign-key-is-dropped-too",
                DialectNames.MySql,
                "uq fk",
                "",
                [DropUnique],
                MySqlKeyInUse,
                false
            ),
            // 主キーが同じ列を引き継ぐ変更は、計画が外部キーを外して付け直せば通る
            new Case(
                "columns-move-to-the-primary-key",
                DialectNames.MySql,
                "uq fk",
                "pk-u fk",
                [DropUnique],
                MySqlKeyInUse,
                false
            ),
            new Case(
                "selected-unique-rebuild",
                DialectNames.MySql,
                "uq fk",
                "uq-id fk",
                [DropUnique],
                MySqlKeyInUse,
                true
            ),
            new Case(
                "selected-unique-drop-on-oracle",
                DialectNames.Oracle,
                "uq fk",
                "fk",
                ["ALTER TABLE \"p\" DROP CONSTRAINT \"uq_u\""],
                "ORA-02273: this unique/primary key is referenced by some foreign keys",
                true
            ),
            new Case(
                "added-foreign-key-without-parent-key",
                DialectNames.MySql,
                "",
                "fk",
                [AddForeignKey("fk_c")],
                MySqlMissingKey,
                true
            ),
            // 参照先のキーも同じ同期で足すなら、計画が先に足せば通る
            new Case(
                "added-foreign-key-before-its-parent-key",
                DialectNames.MySql,
                "",
                "uq fk",
                [AddForeignKey("fk_c")],
                MySqlMissingKey,
                false
            ),
            new Case(
                "added-foreign-key-of-another-name",
                DialectNames.MySql,
                "",
                "fk",
                [AddForeignKey("fk_x")],
                MySqlMissingKey,
                false
            ),
            // 同じ定義の 2 本は、名前で見分ける
            new Case(
                "second-foreign-key-of-the-same-definition",
                DialectNames.MySql,
                "fk",
                "fk fk2",
                [AddForeignKey("fk_c2")],
                "Failed to add the foreign key constraint. Missing unique key for constraint 'fk_c2' in the referenced table 'p'",
                true
            ),
            new Case(
                "postgresql-names-the-key",
                DialectNames.PostgreSql,
                "uq fk",
                "fk",
                [],
                "2BP01: cannot drop constraint uq_u on table p because other objects depend on it",
                true
            ),
            new Case(
                "postgresql-names-another-key",
                DialectNames.PostgreSql,
                "uq fk",
                "fk",
                [],
                "2BP01: cannot drop constraint uq_x on table p because other objects depend on it",
                false
            ),
            // 外部キーは作ったときのキーに結び付くので、同じ列のほかのキーが残っても断られる
            new Case(
                "postgresql-key-drop-beside-another-key-on-the-same-column",
                DialectNames.PostgreSql,
                "uq uq2 fk",
                "uq2 fk",
                [],
                "2BP01: cannot drop constraint uq_u on table p because other objects depend on it",
                true
            ),
            new Case(
                "postgresql-names-a-key-of-another-table",
                DialectNames.PostgreSql,
                "uq fk",
                "fk",
                [],
                "2BP01: cannot drop constraint uq_u on table q because other objects depend on it",
                false
            ),
            // 主キーを移す変更は、計画が外部キーを外して付け直せば通る
            new Case(
                "postgresql-primary-key-moves-away-from-a-kept-unique",
                DialectNames.PostgreSql,
                "pk-u uq2 fk",
                "uq2 fk",
                [],
                "2BP01: cannot drop constraint PK_p on table p because other objects depend on it",
                false
            ),
            new Case(
                "sql-server-key-drop-beside-another-key-on-the-same-column",
                DialectNames.SqlServer,
                "uq uq2 fk",
                "uq2 fk",
                [],
                "The constraint 'uq_u' is being referenced by table 'c', foreign key constraint 'fk_c'.",
                true
            ),
            new Case(
                "sql-server-names-another-foreign-key",
                DialectNames.SqlServer,
                "uq uq2 fk",
                "uq2 fk",
                [],
                "The constraint 'uq_u' is being referenced by table 'c', foreign key constraint 'fk_x'.",
                false
            ),
            new Case(
                "sql-server-set-default-on-not-null",
                DialectNames.SqlServer,
                "uq not-null",
                "uq not-null fk set-default",
                [],
                "Cannot create the foreign key \"fk_c\" with the SET DEFAULT referential action, because one or more referencing not-nullable columns lack a default constraint.",
                true
            ),
            new Case(
                "sql-server-set-default-on-nullable",
                DialectNames.SqlServer,
                "uq",
                "uq fk set-default",
                [],
                "Cannot create the foreign key \"fk_c\" with the SET DEFAULT referential action, because one or more referencing not-nullable columns lack a default constraint.",
                false
            ),
            new Case(
                "error-about-rows",
                DialectNames.MySql,
                "uq fk",
                "fk",
                [DropUnique],
                "Duplicate entry '1' for key 'uq_u'",
                null
            )
        );

    [Theory(
        DisplayName = "[Integration] キーの食い違いの受け皿: 断られた文の表・制約・種類が計画と合い、DB のキーがその文を断るときだけ受ける"
    )]
    [MemberData(nameof(Cases))]
    public void Explain_AcceptsOnlyTheRefusedStatement(Case c)
    {
        var capabilities = SyncPlanExpectationCapabilities.Get(c.Dialect);
        var before = Import(c.Dialect, c.Live);
        var target = Import(c.Dialect, c.Target);
        var items = new SchemaDiffService()
            .Compute(
                before.Entities,
                before.Relationships,
                target.Entities,
                target.Relationships,
                capabilities,
                before.AutoIncrementColumns
            )
            .Items;
        items.Should().NotBeEmpty();
        items.ForEach(i => i.IsSelected = true);
        var plan = new SyncPlanner().BuildPlan(
            items,
            capabilities,
            SyncPlanContext.FromImport(before)
        );
        plan.Steps.Should().NotBeEmpty();

        var result = new SchemaSyncResult { Committed = false, Error = c.Error };

        for (var i = 0; i < c.Statements.Length; i++)
        {
            var refused = i == c.Statements.Length - 1;
            result.Batches.Add(
                new SchemaSyncBatchResult(i, c.Statements[i], !refused, refused ? c.Error : null)
            );
        }

        var verdict = SyncKeyFacts
            .Of(c.Dialect, before, items, plan, capabilities)
            .Explain(plan, result, c.Stopped is null ? before : Import(c.Dialect, c.Stopped));

        (verdict?.Explained).Should().Be(c.Explained, $"{c.Name}: {verdict?.Detail}");
    }

    private static string AddForeignKey(string name) =>
        $"ALTER TABLE `c` ADD CONSTRAINT `{name}` FOREIGN KEY (`ref`) REFERENCES `p` (`u`);";

    private static SchemaImportResult Import(string dialect, string marks)
    {
        var on = marks.Split(' ').ToHashSet(StringComparer.Ordinal);
        var type = dialect switch
        {
            DialectNames.Oracle => "NUMBER(10)",
            DialectNames.PostgreSql => "integer",
            _ => "int",
        };
        var schema = new S();
        schema.Table(
            "p",
            on.Contains("pk-u") ? S.NotNull("id", type) : S.Pk("id", type),
            on.Contains("pk-u") ? S.Pk("u", type) : S.NotNull("u", type)
        );
        schema.Table(
            "c",
            S.Pk("id", type),
            on.Contains("not-null") ? S.NotNull("ref", type) : S.Nullable("ref", type)
        );

        if (on.Contains("uq") || on.Contains("uq-id"))
        {
            schema.Unique("p", "uq_u", on.Contains("uq") ? ["u"] : ["id", "u"]);
        }

        if (on.Contains("uq2"))
        {
            schema.Unique("p", "uq_2", "u");
        }

        foreach (var (mark, name) in new[] { ("fk", "fk_c"), ("fk2", "fk_c2") })
        {
            if (on.Contains(mark))
            {
                schema.Fk(
                    "p",
                    "c",
                    name,
                    on.Contains("set-default")
                        ? ForeignKeyReferentialAction.SetDefault
                        : ForeignKeyReferentialAction.NoAction,
                    ("u", "ref")
                );
            }
        }

        return new SchemaImportResult
        {
            AutoIncrementColumns = [],
            DatabaseObjects = [],
            PrimaryKeyNames =
            [
                new("p", "PK_p", ConstraintNameKind.PrimaryKey),
                new("c", "PK_c", ConstraintNameKind.PrimaryKey),
            ],
            Entities = schema.Entities,
            Relationships = schema.Relationships,
        };
    }
}
