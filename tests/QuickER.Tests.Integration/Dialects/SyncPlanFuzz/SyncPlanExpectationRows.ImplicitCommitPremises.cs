using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using X = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.RealCrossDialectScenarios;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 計画が「DB は受ける」「DB は断る」とみなす前提のうち、外れると暗黙コミットの方言（MySQL・Oracle）で途中まで適用されるものを、実 DB の答えで確かめる行
/// </summary>
internal static partial class SyncPlanExpectationRows
{
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> ImplicitCommitPremiseRows() =>
        [
            // 前寄せは、SET NULL でない外部キーの子の列の NOT NULL 化を断られない文に数える
            Row(
                    "realdb-not-null-on-child-of-no-action-fk-commits",
                    "[Integration] 前提: SET NULL でない外部キーの子の列は、NOT NULL へ変えられる",
                    AllDialects
                )
                .LiveWith(w =>
                {
                    var type = X.IntType(w.Capability);
                    w.Live.Table("pm_p", S.Pk("id", type));
                    w.Live.Table("pm_c", S.Pk("id", type), S.Nullable("p_id", type));
                    w.Live.Fk("pm_p", "pm_c", "fk_pm_c", ("id", "p_id"));
                })
                .TargetFromLive(s => s.Col("pm_c", "p_id").IsNullable = false)
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Single("fk pm_c * (p_id) -> pm_p(id) *");
                        e.AfterDiff.Empty();
                    })
                )
                .Tagged(RowTag.Ledger("m7-sa1")),
            // 列の変更で主キー・一意制約を外し直さない方言（MySQL・PostgreSQL・Oracle）は、キーを張ったまま構成列の型を変える
            Row(
                    "realdb-type-change-under-composite-key-and-unique-commits",
                    "[Integration] 前提: 複合の主キーの列と一意制約の列は、型を広げられて、キーはそのまま残る",
                    AllDialects
                )
                .LiveWith(w =>
                {
                    var type = X.IntType(w.Capability);
                    w.Live.Table("pm_k", S.Pk("a", type), S.Pk("b", type), S.NotNull("u", type));
                    w.Live.Unique("pm_k", "uq_pm_k", "u");
                })
                .TargetFromLive(s =>
                {
                    var wide = HeldNameWideType(s.Col("pm_k", "a").DataType);
                    s.Col("pm_k", "a").DataType = wide;
                    s.Col("pm_k", "u").DataType = wide;
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Single("pk pm_k (a,b)", "uq pm_k * (u)");
                        e.AfterDiff.Empty();
                    })
                )
                .Tagged(RowTag.Ledger("m7-sa1")),
            // DB の主キーに入っている計算列は、列を足した主キーにも入れられる（断られると、主キーを外した後で付与が失敗する）
            ComputedKeyKeptRow(
                DialectNames.MySql,
                "CREATE TABLE `pm_g` (`id` int NOT NULL, `calc` int GENERATED ALWAYS AS (`id` * 2) STORED NOT NULL, "
                    + "`other` int NOT NULL, PRIMARY KEY (`id`, `calc`));",
                "INSERT INTO `pm_g` (`id`, `other`) VALUES (1, 5);"
            ),
            ComputedKeyKeptRow(
                DialectNames.Oracle,
                "CREATE TABLE \"pm_g\" (\"id\" NUMBER(10) NOT NULL, "
                    + "\"calc\" NUMBER(10) GENERATED ALWAYS AS (\"id\" * 2) VIRTUAL, \"other\" NUMBER(10) NOT NULL, "
                    + "CONSTRAINT \"PK_pm_g\" PRIMARY KEY (\"id\", \"calc\"));",
                "INSERT INTO \"pm_g\" (\"id\", \"other\") VALUES (1, 5);"
            ),
            // 外部キーの両端は、文字列の長さだけなら違ってよい（断られると、主キーを替えた後で付け直しが失敗する）
            StringLengthForeignKeyRow(
                DialectNames.MySql,
                "varchar(30)",
                "CREATE TABLE `pm_l` (`id` varchar(20) NOT NULL, `code` int NOT NULL, PRIMARY KEY (`id`), "
                    + "CONSTRAINT `uq_pm_l` UNIQUE (`id`));"
                    + "CREATE TABLE `pm_lc` (`id` int NOT NULL, `l_id` varchar(20), PRIMARY KEY (`id`), "
                    + "CONSTRAINT `fk_pm_lc` FOREIGN KEY (`l_id`) REFERENCES `pm_l` (`id`));"
            ),
            StringLengthForeignKeyRow(
                DialectNames.Oracle,
                "VARCHAR2(30 CHAR)",
                "CREATE TABLE \"pm_l\" (\"id\" VARCHAR2(20 CHAR) NOT NULL, \"alt\" NUMBER(10) NOT NULL, "
                    + "\"code\" NUMBER(10) NOT NULL, CONSTRAINT \"PK_pm_l\" PRIMARY KEY (\"alt\"), CONSTRAINT \"uq_pm_l\" UNIQUE (\"id\"));\n"
                    + "CREATE TABLE \"pm_lc\" (\"id\" NUMBER(10) NOT NULL, \"l_id\" VARCHAR2(20 CHAR), "
                    + "CONSTRAINT \"PK_pm_lc\" PRIMARY KEY (\"id\"), "
                    + "CONSTRAINT \"fk_pm_lc\" FOREIGN KEY (\"l_id\") REFERENCES \"pm_l\" (\"id\"));"
            ),
            // 主キー (a, b) を (a) へ縮めると、(a, b) を参照する外部キーは付け直せない。計画は名指しして流し、主キーは縮んだまま残る
            Row(
                    "realdb-mysql-pk-shrunk-under-composite-fk-partially-applies",
                    "[Integration] 前提: 複合の外部キーが参照する主キーを縮めると、付け直しだけが断られる",
                    DialectNames.MySql
                )
                .TargetFromLive(s => s.Col("pm_s", "b").IsPrimaryKey = false)
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE `pm_s` (`a` int NOT NULL, `b` int NOT NULL, PRIMARY KEY (`a`, `b`));"
                                + "CREATE TABLE `pm_sc` (`id` int NOT NULL, `sa` int, `sb` int, PRIMARY KEY (`id`), "
                                + "CONSTRAINT `fk_pm_sc` FOREIGN KEY (`sa`, `sb`) REFERENCES `pm_s` (`a`, `b`));"
                        )
                        .Expect(e =>
                        {
                            e.Warnings.Contains("ForeignKeyRebuildMayLoseCandidateKey(*)*");
                            e.Outcome.Exact(RealMySqlScenarios.StatementFailed("*"));
                            e.After.Single("pk pm_s (a)");
                            e.After.Absent("fk *");
                        })
                )
                .Tagged(OnlyMySqlTag("m7-sa1", ShrunkKeyElsewhere)),
            // 参照先がキーでない外部キーは断られるので、最後に流す：断られても、ほかの外部キーは付いている
            Row(
                    "realdb-mysql-unproven-fk-add-goes-last",
                    "[Integration] 前提: 参照先がキーでない外部キーの追加は断られ、先に流したほかの外部キーは残る",
                    DialectNames.MySql
                )
                .TargetFromLive(s =>
                {
                    s.Fk("pm_u", "pm_uc", "fk_a_unproven", ("code", "x"));
                    s.Fk("pm_u", "pm_uc", "fk_b_proven", ("id", "y"));
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE `pm_u` (`id` int NOT NULL, `code` int NOT NULL, PRIMARY KEY (`id`));"
                                + "CREATE TABLE `pm_uc` (`id` int NOT NULL, `x` int, `y` int, PRIMARY KEY (`id`));"
                        )
                        .Expect(e =>
                        {
                            e.Warnings.Contains("ForeignKeyNotOnCandidateKey*");
                            e.Outcome.Exact(RealMySqlScenarios.StatementFailed("*"));
                            e.After.Single("fk pm_uc fk_b_proven *");
                            e.After.Absent("fk pm_uc fk_a_unproven *");
                        })
                )
                .Tagged(OnlyMySqlTag("m7-sa1", ShrunkKeyElsewhere)),
            // 大文字小文字だけ違う 2 本の外部キーのうち、主キーに結ぶのは FK_C（別の親 kb_q）で、fk_c は一意制約 uq_ba に結ぶ。
            // 主キーの解除は、fk_c と fk_d に阻まれない
            Row(
                    "realdb-oracle-key-drop-with-foreign-key-names-differing-in-case-commits",
                    "[Integration] Oracle 同期: 大文字小文字だけ違う名前の外部キーが在っても、一意制約に結んだ外部キーは主キーの解除を阻まない",
                    DialectNames.Oracle
                )
                .TargetFromLive(s =>
                    SyncPlanFuzzGenerator.SetPrimaryKey(
                        s["kb_p"],
                        [s.Col("kb_p", "a"), s.Col("kb_p", "b"), s.Col("kb_p", "c")]
                    )
                )
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"kb_q\" (\"id\" NUMBER(10) NOT NULL, CONSTRAINT \"PK_kb_q\" PRIMARY KEY (\"id\"));\n"
                                + "CREATE TABLE \"kb_p\" (\"a\" NUMBER(10) NOT NULL, \"b\" NUMBER(10,2) NOT NULL, "
                                + "\"c\" NUMBER(10) NOT NULL, CONSTRAINT \"uq_ba\" UNIQUE (\"b\", \"a\"));\n"
                                + "ALTER TABLE \"kb_p\" ADD CONSTRAINT \"PK_kb_p\" PRIMARY KEY (\"a\", \"b\");\n"
                                + "CREATE TABLE \"kb_ch\" (\"id\" NUMBER(10) NOT NULL, \"ca\" NUMBER(10), \"cb\" NUMBER(10,2), "
                                + "\"q\" NUMBER(10), CONSTRAINT \"PK_kb_ch\" PRIMARY KEY (\"id\"), "
                                + "CONSTRAINT \"FK_C\" FOREIGN KEY (\"q\") REFERENCES \"kb_q\" (\"id\"), "
                                + "CONSTRAINT \"fk_c\" FOREIGN KEY (\"ca\", \"cb\") REFERENCES \"kb_p\" (\"a\", \"b\"));"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.After.Single("pk kb_p (a,b,c)", "fk kb_ch fk_c *", "fk kb_ch FK_C *");
                            e.AfterDiff.Empty();
                        })
                )
                .Tagged(KeyDropBindingTag(DialectNames.Oracle)),
        ];

    /// <summary>参照先を失う外部キーの実 DB の行を、MySQL のほかの方言で流さない理由</summary>
    private const string ShrunkKeyElsewhere =
        "暗黙コミットのもう 1 つの方言（Oracle）は行 realdb-oracle-pk-change-breaking-referenced-fk-partially-applies が、トランザクションの方言と再構築の方言は巻き戻る形の行が流す";

    /// <summary>DB の主キーに計算列が入っている表の、主キーへ列を足す行</summary>
    private static ScenarioRow<SyncPlanExpectationInput> ComputedKeyKeptRow(
        string dialect,
        string sql,
        string setup
    ) =>
        Row(
                $"realdb-{dialect}-pk-change-keeping-computed-key-column-commits",
                "[Integration] 前提: DB の主キーに入っている計算列は、列を足した主キーにも入れられる",
                dialect
            )
            .TargetFromLive(s =>
                SyncPlanFuzzGenerator.SetPrimaryKey(
                    s["pm_g"],
                    [s.Col("pm_g", "id"), s.Col("pm_g", "calc"), s.Col("pm_g", "other")]
                )
            )
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(sql)
                    .Setup(setup)
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Single("pk pm_g (id,calc,other)");
                        e.AfterDiff.Empty();
                    })
            )
            .Tagged(
                PremiseTag(
                    "m4-pb1",
                    dialect,
                    "MySQL と Oracle を別の行で流す。トランザクションの方言は付与が断られても巻き戻り、網の行 plan-pk-change-keeping-computed-key-column-is-not-excluded が計画を見る"
                )
            );

    /// <summary>外部キーの子の列の長さだけを変え、同じ同期で親の主キーを替える行</summary>
    private static ScenarioRow<SyncPlanExpectationInput> StringLengthForeignKeyRow(
        string dialect,
        string newType,
        string sql
    ) =>
        Row(
                $"realdb-{dialect}-pk-change-with-child-longer-than-parent-keeps-fk",
                "[Integration] 前提: 子の列だけを長くした外部キーは、親の主キーを替えても付いたまま残る",
                dialect
            )
            .TargetFromLive(s =>
            {
                SyncPlanFuzzGenerator.SetPrimaryKey(s["pm_l"], [s.Col("pm_l", "code")]);
                s.Col("pm_lc", "l_id").DataType = newType;
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(sql)
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Single("fk pm_lc fk_pm_lc *");
                        e.AfterDiff.Empty();
                    })
            )
            .Tagged(
                PremiseTag(
                    "m7-sa1",
                    dialect,
                    "MySQL と Oracle を別の行で流す。トランザクションの方言は付け直しが断られても巻き戻る"
                )
            );

    /// <summary>1 つの方言だけで流す前提の行の札</summary>
    private static RowTag PremiseTag(string ledger, string dialect, string reason) =>
        AllDialects
            .Where(d => d != dialect)
            .Aggregate(RowTag.Ledger(ledger), (tag, other) => tag.Except(other, reason));
}
