using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;
using C = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.SyncPlanExpectationCapabilities;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 前寄せの判定の等級：必ず断られる文（Certain）を、断られるとみなす文（Presumed＝測っていない型の組・結びの事実の無いキー・MySQL の子の端の
/// キー）より先に選ぶ。MySQL の子の端のキーの削除（外部キーの列を先頭に並べるキー）を、支え × 外部キーを付け直せるかの格子で流す
/// </summary>
internal static partial class SyncPlanExpectationRows
{
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> MoveFirstGradeRows() =>
        [
            .. OracleMeasuredRefusalBehindRows(),
            OracleUnmeasuredThenMeasuredRefusalRow(),
            .. PresumedTypeRows(),
            PresumedTypeSetNullRow(),
            OracleCertainOverPresumedBoundKeyRow(),
            .. ChildSideKeyDropRows(),
            ChildSideTwoReaddedKeysRow(),
        ];

    /// <summary>
    /// MySQL の子の端：付け直せない外部キー fk_c（子の binary の列 x・親の varbinary を伸ばす）の子の列 x を先頭に並べる一意制約 2 つを、どちらも
    /// x を先頭に並べたまま作り直す（付け直せる外部キーなら、索引を失う外し直しの宣言が外して付け直すので前寄せに届かない）。断られるとみなす子の端の
    /// 組でも、付け直す削除が 2 つなら最初の作り直しを取り下げて名指しする（取り下げは判定の確かさを読まない＝通っても失うものが無い側）。
    /// 実 MySQL は取込が持ち帰らない索引を持たないので、取り下げないと 2 つ目の削除が 1553 で断られ、1 つ目の作り直しが消えたまま残る
    /// </summary>
    private static ScenarioRow<SyncPlanExpectationInput> ChildSideTwoReaddedKeysRow() =>
        Row(
                "plan-move-first-child-side-two-readded-keeps-one-rebuild-mysql",
                "[Integration] 前寄せ: MySQL で子の外部キーの列を先頭に並べる一意制約を 2 つとも作り直す同期は、断られるとみなす組でも片方の作り直しを外して名指しする",
                DialectNames.MySql
            )
            .Live(s =>
            {
                s.Tbl("m6_p", ("k", "varbinary(10)", true));
                s.Tbl(
                    "m6_c",
                    ("id", "int", true),
                    ("x", "binary(10)", false),
                    ("y", "int", false),
                    ("z", "int", false)
                );
                s.Unique("m6_c", "uq_a", "x", "y");
                s.Unique("m6_c", "uq_b", "x", "y", "z");
                s.Fk("m6_p", "m6_c", "fk_c", ("k", "x"));
            })
            .TargetFromLive(s =>
            {
                s.Col("m6_p", "k").DataType = "varbinary(20)";
                var table = s["m6_c"];
                table.UniqueConstraints.Single(u => u.Name == "uq_a").ColumnIds =
                [
                    s.Col("m6_c", "x").Id,
                    s.Col("m6_c", "z").Id,
                ];
                table.UniqueConstraints.Single(u => u.Name == "uq_b").ColumnIds =
                [
                    s.Col("m6_c", "x").Id,
                    s.Col("m6_c", "z").Id,
                    s.Col("m6_c", "y").Id,
                ];
            })
            .Select(RealScenarios.SelectAll)
            .Context(w => new SyncPlanContext
            {
                LiveEntities = w.Live.Entities,
                LiveRelationships = w.Live.Relationships,
                ColumnByteLengths = SyncPlanFuzzDialect.ColumnByteLengths(
                    DialectNames.MySql,
                    w.Live.Entities
                ),
            })
            .Expect(e =>
                e.Warnings.Contains("UniqueConstraintRebuildKeptForForeignKey(m6_c): uq_a (fk_c)")
            )
            .OnRealDatabase(r =>
                r.Expect(e =>
                {
                    e.Outcome.Exact("committed");
                    e.After.Count("uq m6_c *", 2);
                    e.After.Single("uq m6_c uq_a (x,y)", "uq m6_c uq_b (x,z,y)");
                    e.After.Single("fk m6_c fk_c *");
                })
            )
            .Tagged(KeyDropBindingTag(DialectNames.MySql));

    /// <summary>
    /// Oracle：外部キーを張ったまま DB が受ける子の列の変更（または必ず断られる変更）の後ろに、必ず断られる b6_c.s の変更（CHAR → VARCHAR2・
    /// ORA-02267）を置く。前寄せは必ず断られる文のうち並びの順で最初のものを移し、何も変えずに失敗させる（受ける変更を移すと、fk_e の
    /// 作り直しの外す文の後で b6_c.s が断られ、fk_e が名指しなしに消える）
    /// </summary>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > OracleMeasuredRefusalBehindRows()
    {
        foreach (
            var (suffix, parentType, newChildType, movedColumn) in new[]
            {
                // 同じ系統の TIMESTAMP の小数秒の違いは受ける（測った行 oracle-timestamp-precision-more-is-accepted）
                ("timestamp-precision", "TIMESTAMP(6)", "TIMESTAMP(9)", "b6_c.s"),
                // 同じ系統の RAW の長さの違いは受ける（測った行 oracle-raw-length-more-is-accepted）
                ("raw-widen", "RAW(10)", "RAW(20)", "b6_c.s"),
                // 子 BINARY_DOUBLE・親 BINARY_FLOAT は断る（測った行 oracle-binary-double-child-binary-float-parent-is-refused）＝並びの順で
                // 最初の必ず断られる文
                ("binary-float-to-double", "BINARY_FLOAT", "BINARY_DOUBLE", "a6_c.t"),
            }
        )
        {
            yield return Row(
                    $"plan-move-first-measured-refusal-behind-{suffix}-oracle",
                    "[Integration] 前寄せ: Oracle で外部キーを張ったまま DB が受ける変更を移さず、必ず断られる変更を先頭へ移す",
                    DialectNames.Oracle
                )
                .Live(s =>
                {
                    s.Tbl("a6_p", ("t", parentType, true));
                    s.Tbl("a6_c", ("id", "NUMBER(10)", true), ("t", parentType, false));
                    s.Fk("a6_p", "a6_c", "fk_a", ("t", "t"));
                    s.Tbl("b6_p", ("s", "CHAR(10)", true));
                    s.Tbl("b6_c", ("id", "NUMBER(10)", true), ("s", "CHAR(10)", false));
                    s.Fk("b6_p", "b6_c", "fk_b", ("s", "s"));
                    s.Tbl("e6_q", ("id", "NUMBER(10)", true));
                    s.Tbl("e6_c", ("id", "NUMBER(10)", true), ("q", "NUMBER(10)", false));
                    s.Fk("e6_q", "e6_c", "fk_e", ("id", "q"));
                })
                .TargetFromLive(s =>
                {
                    s.Col("a6_c", "t").DataType = newChildType;
                    s.Col("b6_c", "s").DataType = "VARCHAR2(10)";
                    s.Relationships.Single(r => r.ConstraintName == "fk_e").OnDelete =
                        ForeignKeyReferentialAction.Cascade;
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Sections.Exact(
                            $"AlterColumn: AlterColumn {movedColumn}",
                            "DropForeignKey: DropForeignKey e6_c fk=fk_e",
                            $"AlterColumn: AlterColumn {(movedColumn == "b6_c.s" ? "a6_c.t" : "b6_c.s")}",
                            "AddForeignKey: AddForeignKey e6_c.q fk=fk_e"
                        )
                        .Refused.Unordered([
                            "AlterColumn b6_c.s*: ColumnHeldByForeignKey*(b6_c.fk_b > b6_c.s VARCHAR2(10))",
                            .. movedColumn == "a6_c.t"
                                ? new[]
                                {
                                    "AlterColumn a6_c.t*: ColumnHeldByForeignKey*(a6_c.fk_a > a6_c.t BINARY_DOUBLE)",
                                }
                                : [],
                        ])
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact(FailedPrefix + "*ORA-02267*");
                        e.Unchanged();
                    })
                )
                .Tagged(MoveFirstGradeTag());
        }
    }

    /// <summary>
    /// Oracle の製品の宣言を通す網の行：子 RAW・親 CHAR の組（<c>OracleForeignKeyTypes</c> が測っていない向きで、受けるか分からないと答える）への
    /// a6_c.t の変更の後ろに、必ず断られる b6_c.s の変更（CHAR → VARCHAR2）を置く。宣言の答えが断られるとみなす文として前寄せに届くので、
    /// 前寄せは並びの後ろの必ず断られる文を移す（分からない答えを断る答えと読むと、並びの前の a6_c.t を移す）。実 DB の答えに依らない計画の並びだけを
    /// 照らすので、実 DB の段を持たない
    /// </summary>
    private static ScenarioRow<SyncPlanExpectationInput> OracleUnmeasuredThenMeasuredRefusalRow() =>
        Row(
                "plan-move-first-unmeasured-pair-then-measured-refusal-moves-measured-oracle",
                "前寄せ: Oracle の宣言が測っていない型の組の変更より、後ろの必ず断られる変更を先頭へ移す",
                DialectNames.Oracle
            )
            .Live(s =>
            {
                s.Tbl("a6_p", ("t", "CHAR(10)", true));
                s.Tbl("a6_c", ("id", "NUMBER(10)", true), ("t", "CHAR(10)", false));
                s.Fk("a6_p", "a6_c", "fk_a", ("t", "t"));
                s.Tbl("b6_p", ("s", "CHAR(10)", true));
                s.Tbl("b6_c", ("id", "NUMBER(10)", true), ("s", "CHAR(10)", false));
                s.Fk("b6_p", "b6_c", "fk_b", ("s", "s"));
                s.Tbl("e6_q", ("id", "NUMBER(10)", true));
                s.Tbl("e6_c", ("id", "NUMBER(10)", true), ("q", "NUMBER(10)", false));
                s.Fk("e6_q", "e6_c", "fk_e", ("id", "q"));
            })
            .TargetFromLive(s =>
            {
                s.Col("a6_c", "t").DataType = "RAW(10)";
                s.Col("b6_c", "s").DataType = "VARCHAR2(10)";
                s.Relationships.Single(r => r.ConstraintName == "fk_e").OnDelete =
                    ForeignKeyReferentialAction.Cascade;
            })
            .Select(RealScenarios.SelectAll)
            .Expect(e =>
                e.Sections.Exact(
                    "AlterColumn: AlterColumn b6_c.s",
                    "DropForeignKey: DropForeignKey e6_c fk=fk_e",
                    "AlterColumn: AlterColumn a6_c.t",
                    "AddForeignKey: AddForeignKey e6_c.q fk=fk_e"
                )
            )
            .Tagged(MoveFirstGradeTag());

    /// <summary>
    /// 合成の能力 <see cref="C.NeutralNonTransactionalPresumedForeignKeyTypes"/>：子 varchar・親 bigint の組は受けるか分からない（断られるとみなす）、
    /// 子 decimal・親 bigint の組は必ず断る。断られるとみなす文しか無ければそれを移し、必ず断られる文があれば並びの位置に依らずそれを移す
    /// </summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> PresumedTypeRows()
    {
        foreach (
            var (suffix, cType, dType, sections) in new[]
            {
                (
                    "presumed-only-moves-presumed",
                    "varchar(10)",
                    (string?)null,
                    new[]
                    {
                        "AlterColumn: AlterColumn c.p_id",
                        "DropUniqueConstraint: DropUniqueConstraint x uq=uq_x",
                    }
                ),
                (
                    "presumed-then-certain-moves-certain",
                    "varchar(10)",
                    "decimal(10,2)",
                    new[]
                    {
                        "AlterColumn: AlterColumn d.q_id",
                        "DropUniqueConstraint: DropUniqueConstraint x uq=uq_x",
                        "AlterColumn: AlterColumn c.p_id",
                    }
                ),
                (
                    "certain-then-presumed-moves-certain",
                    "decimal(10,2)",
                    "varchar(10)",
                    new[]
                    {
                        "AlterColumn: AlterColumn c.p_id",
                        "DropUniqueConstraint: DropUniqueConstraint x uq=uq_x",
                        "AlterColumn: AlterColumn d.q_id",
                    }
                ),
            }
        )
        {
            yield return Row(
                    $"plan-move-first-grade-{suffix}",
                    "前寄せ: 必ず断られる文を、断られるとみなす文（受けるか分からない型の組）より先に選ぶ",
                    C.NeutralNonTransactionalPresumedForeignKeyTypes
                )
                .Live(s =>
                {
                    s.Tbl("p", ("id", "bigint", true));
                    s.Tbl("c", ("id", "int", true), ("p_id", "int", false));
                    s.Tbl("q", ("id", "bigint", true));
                    s.Tbl("d", ("id", "int", true), ("q_id", "int", false));
                    s.Tbl("x", ("id", "int", true), ("v", "int", false));
                    s.Unique("x", "uq_x", "v");
                    s.Fk("p", "c", "FK_c_p", ("id", "p_id"));
                    s.Fk("q", "d", "FK_d_q", ("id", "q_id"));
                })
                .TargetFromLive(s =>
                {
                    s.Col("c", "p_id").DataType = cType;

                    if (dType is not null)
                    {
                        s.Col("d", "q_id").DataType = dType;
                    }

                    s["x"].UniqueConstraints.Clear();
                })
                .Select(SelectAll)
                .Expect(e => e.Sections.Exact(sections))
                .Tagged(RowTag.Ledger("m4-pe2"));
        }
    }

    /// <summary>
    /// 合成の能力 <see cref="C.NeutralNonTransactionalPresumedForeignKeyTypes"/>：受けるか分からない型の組への変更が、残す SET NULL の外部キーの子の列を
    /// NOT NULL にもする文は必ず断られる文で、並びの前の断られるとみなす文（c.p_id）より先に移す
    /// </summary>
    private static ScenarioRow<SyncPlanExpectationInput> PresumedTypeSetNullRow() =>
        Row(
                "plan-move-first-grade-presumed-type-with-set-null-child-not-null-moves-it",
                "前寄せ: 受けるか分からない型の組への変更でも、残す SET NULL の外部キーの子の列を NOT NULL にする文は必ず断られる文として先に選ぶ",
                C.NeutralNonTransactionalPresumedForeignKeyTypes
            )
            .Live(s =>
            {
                s.Tbl("p", ("id", "bigint", true));
                s.Tbl("c", ("id", "int", true), ("p_id", "int", false));
                s.Tbl("q", ("id", "bigint", true));
                s.Tbl("d", ("id", "int", true), ("q_id", "int", false));
                s.Tbl("x", ("id", "int", true), ("v", "int", false));
                s.Unique("x", "uq_x", "v");
                s.Fk("p", "c", "FK_c_p", ("id", "p_id"));
                s.Fk("q", "d", "FK_d_q", ("id", "q_id"));
                s.Col("d", "q_id").IsNullable = true;
                s.Relationships.Single(r => r.ConstraintName == "FK_d_q").OnDelete =
                    ForeignKeyReferentialAction.SetNull;
            })
            .TargetFromLive(s =>
            {
                s.Col("c", "p_id").DataType = "varchar(10)";
                s.Col("d", "q_id").DataType = "varchar(10)";
                s.Col("d", "q_id").IsNullable = false;
                s["x"].UniqueConstraints.Clear();
            })
            .Select(SelectAll)
            .Expect(e =>
                e.Sections.Exact(
                    "AlterColumn: AlterColumn d.q_id",
                    "DropUniqueConstraint: DropUniqueConstraint x uq=uq_x",
                    "AlterColumn: AlterColumn c.p_id"
                )
            )
            .Tagged(RowTag.Ledger("m4-pe2"));

    /// <summary>
    /// Oracle：結びの事実が無い主キーの解除は断られるとみなす文（外部キーが結んでいるとみなす）。後ろに必ず断られる b6_c.s の変更があれば、
    /// そちらを移す（主キーの解除を移すと、DB で外部キーが一意制約へ結んでいたときに解除が通り、後ろの b6_c.s が断られて fk_d が消える）
    /// </summary>
    private static ScenarioRow<SyncPlanExpectationInput> OracleCertainOverPresumedBoundKeyRow() =>
        Row(
                "plan-move-first-certain-type-refusal-over-presumed-bound-key-oracle",
                "前寄せ: Oracle で結びの事実が無い主キーの解除より、後ろの必ず断られる列の変更を先に選ぶ",
                DialectNames.Oracle
            )
            .Live(s =>
            {
                BoundKeyTables(s);
                s.Tbl("b6_p", ("s", "CHAR(10)", true));
                s.Tbl("b6_c", ("id", "NUMBER(10)", true), ("s", "CHAR(10)", false));
                s.Fk("b6_p", "b6_c", "fk_b", ("s", "s"));
            })
            .TargetFromLive(s =>
            {
                SyncPlanFuzzGenerator.SetPrimaryKey(
                    s["kb_p"],
                    [s.Col("kb_p", "a"), s.Col("kb_p", "b"), s.Col("kb_p", "c")]
                );
                s.Col("kb_ch", "cb").DataType = "NVARCHAR2(20)";
                s.Col("b6_c", "s").DataType = "VARCHAR2(10)";
            })
            .Select(RealScenarios.SelectAll)
            .Context(w => new SyncPlanContext
            {
                LiveEntities = w.Live.Entities,
                LiveRelationships = w.Live.Relationships,
            })
            .Expect(e =>
                e.Sections.Exact(
                        "AlterColumn: AlterColumn b6_c.s",
                        "DropForeignKey: DropForeignKey kb_d fk=fk_d",
                        "AlterPrimaryKey/Drop: AlterPrimaryKey kb_p",
                        "AlterColumn: AlterColumn kb_ch.cb",
                        "AlterPrimaryKey/Add: AlterPrimaryKey kb_p",
                        "AddForeignKey: AddForeignKey kb_d.da fk=fk_d"
                    )
                    .Warnings.Contains("ForeignKeyColumnTypeMismatch(kb_ch): fk_c")
                    .Refused.Exact(
                        "AlterColumn b6_c.s*: ColumnHeldByForeignKey*(b6_c.fk_b > b6_c.s VARCHAR2(10))"
                    )
            )
            // 実 DB の取込は結びの事実（fk_c は主キー kb_p に結ぶ）を持ち帰るので、主キーの解除も必ず断られる文になり、並びの順で先の
            // 解除を移して ORA-02273 で何も変えずに止まる（網の行は事実を渡さず、断られるとみなす解除より必ず断られる列の変更を選ぶ）
            .OnRealDatabase(r =>
                r.Expect(e =>
                {
                    e.Outcome.Exact(FailedPrefix + "*ORA-02273*");
                    e.Unchanged();
                })
            )
            .Tagged(KeyDropBindingTag(DialectNames.Oracle));

    /// <summary>子の端のキーの削除の格子の支えの形</summary>
    private enum ChildSideSupport
    {
        /// <summary>外すキーだけが外部キーの列 x を先頭に並べる</summary>
        Alone,

        /// <summary>
        /// 外すキーだけが x を先頭に並べるが、取込が持ち帰らない一意でない索引 (x) が実 DB に在る（MySQL はその索引で外部キーを支えて
        /// 削除を受ける。計画は索引を知らないので断られるとみなして先頭へ移し、移した削除が通っても後ろの文は流れる）
        /// </summary>
        UnimportedIndex,

        /// <summary>x を先頭に並べる一意制約 uq_xz (x, z) が残る</summary>
        RemainingLeadingUnique,

        /// <summary>外すキーは x を途中に持つ（(y, x)＝MySQL は外部キーを作るときに自分で索引を足す）</summary>
        ForeignKeyColumnInMiddle,
    }

    /// <summary>
    /// 子の端のキーの削除の格子：外すキー（一意制約・主キー）× 支え（<see cref="ChildSideSupport"/>）× 外部キー fk_c を付け直せるか（MySQL）。
    /// MySQL は外部キーの列を先頭に並べる索引が要るので、付け直せない fk_c の列を先頭に並べる唯一のキーの削除は 1553 で断られる（取込が
    /// 持ち帰らない一意でない索引が支えうるので、前寄せは断られるとみなす文に数える）。Oracle は外部キーを索引の並びで支えないので対照
    /// </summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> ChildSideKeyDropRows()
    {
        foreach (var primary in new[] { false, true })
        {
            foreach (
                var support in new[]
                {
                    ChildSideSupport.Alone,
                    ChildSideSupport.UnimportedIndex,
                    ChildSideSupport.RemainingLeadingUnique,
                    ChildSideSupport.ForeignKeyColumnInMiddle,
                }
            )
            {
                // 取り込まない索引は、付け直せない外部キーを残す形（前寄せする形）でだけ意味を持つ
                foreach (
                    var readdable in support == ChildSideSupport.UnimportedIndex
                        ? new[] { false }
                        : new[] { false, true }
                )
                {
                    yield return ChildSideKeyDropRow(
                        DialectNames.MySql,
                        primary,
                        support,
                        readdable
                    );
                }

                if (support != ChildSideSupport.UnimportedIndex)
                {
                    yield return ChildSideKeyDropRow(
                        DialectNames.Oracle,
                        primary,
                        support,
                        readdable: true
                    );
                }
            }
        }

        // 後ろに必ず断られる文がある形：子の端のキーの削除（断られるとみなす）より、付け直せない外部キー fk_s の親の列の型の変更（必ず断られる）を
        // 先に移す（Oracle は子の端のキーの削除を数えないので、同じ変更を移すだけの対照）
        yield return ChildSideKeyDropRow(
            DialectNames.MySql,
            primary: false,
            ChildSideSupport.Alone,
            readdable: false,
            certainBehind: true
        );
        yield return ChildSideKeyDropRow(
            DialectNames.Oracle,
            primary: false,
            ChildSideSupport.Alone,
            readdable: true,
            certainBehind: true
        );
    }

    /// <summary>子の端のキーの削除の格子の 1 行</summary>
    /// <param name="dialect">方言（MySQL か Oracle）</param>
    /// <param name="primary">外すキーが主キーか（偽なら一意制約）</param>
    /// <param name="support">支えの形</param>
    /// <param name="readdable">fk_c を付け直せるか（MySQL の子の列 x を親の列と同じ varbinary にする。偽なら binary＝親と同じ値の行を断る組）</param>
    /// <param name="certainBehind">
    /// 後ろに必ず断られる文を置くか（付け直せない外部キー fk_s の親の列 m6_r.id を整数から文字列へ変える。前寄せはこの変更だけを移し、DB はそれを断る）
    /// </param>
    private static ScenarioRow<SyncPlanExpectationInput> ChildSideKeyDropRow(
        string dialect,
        bool primary,
        ChildSideSupport support,
        bool readdable,
        bool certainBehind = false
    )
    {
        var mysql = dialect == DialectNames.MySql;
        var integer = mysql ? "int" : "NUMBER(10)";
        var parentType = mysql ? "varbinary(10)" : "VARCHAR2(10)";
        var widened = mysql ? "varbinary(20)" : "VARCHAR2(20)";
        var childType = mysql && !readdable ? "binary(10)" : parentType;
        var key = primary ? "pk" : "unique";
        var shape = support switch
        {
            ChildSideSupport.Alone => "alone",
            ChildSideSupport.UnimportedIndex => "unimported-index",
            ChildSideSupport.RemainingLeadingUnique => "remaining-leading-unique",
            _ => "fk-column-in-middle",
        };
        var behind = certainBehind ? "-certain-behind" : "";
        var id = mysql
            ? $"plan-move-first-child-side-{key}-{shape}-{(readdable ? "readdable" : "unreaddable")}{behind}-mysql"
            : $"plan-child-side-key-drop-{key}-{shape}{behind}-oracle";
        var keyColumns =
            support == ChildSideSupport.ForeignKeyColumnInMiddle
                ? new[] { "y", "x" }
                : new[] { "x", "y" };

        // 前寄せするのは、MySQL で付け直せない fk_c の列 x を先頭に並べるキーが、外すキーのほかに図に無いときだけ
        // （後ろに必ず断られる文があれば、そちらを先に移す）
        var movesKeyDrop =
            mysql
            && !readdable
            && !certainBehind
            && support is ChildSideSupport.Alone or ChildSideSupport.UnimportedIndex;
        var keyDropSection = primary
            ? "AlterPrimaryKey/Drop: AlterPrimaryKey m6_c"
            : "DropUniqueConstraint: DropUniqueConstraint m6_c uq=uq_key";
        var rebuildsChildForeignKey = mysql && readdable;
        var fkDrops = rebuildsChildForeignKey
            ? "DropForeignKey: DropForeignKey m6_c fk=fk_c; DropForeignKey m6_e fk=fk_e"
            : "DropForeignKey: DropForeignKey m6_e fk=fk_e";
        var fkAdds = rebuildsChildForeignKey
            ? "AddForeignKey: AddForeignKey m6_c.x fk=fk_c; AddForeignKey m6_e.q fk=fk_e"
            : "AddForeignKey: AddForeignKey m6_e.q fk=fk_e";
        string[] sections =
        [
            .. certainBehind ? ["AlterColumn: AlterColumn m6_r.id"] : Array.Empty<string>(),
            .. movesKeyDrop ? [keyDropSection, fkDrops] : new[] { fkDrops, keyDropSection },
            "AlterColumn: AlterColumn m6_p.k",
            .. primary ? ["AlterPrimaryKey/Add: AlterPrimaryKey m6_c"] : Array.Empty<string>(),
            fkAdds,
        ];

        return Row(
                id,
                certainBehind
                    ? mysql
                        ? "[Integration] 前寄せ: MySQL で子の端のキーの削除（断られるとみなす）より、後ろの必ず断られる列の変更を先に移す"
                        : "[Integration] 前寄せ: Oracle で後ろの必ず断られる列の変更を先頭へ移す（MySQL の子の端の等級の行の対照）"
                    : mysql
                        ? movesKeyDrop
                            ? "[Integration] 前寄せ: MySQL で付け直せない子の外部キーの列を先頭に並べる唯一のキーの削除は、断られるとみなして先頭へ移す"
                            : "[Integration] 前寄せ: MySQL で子の外部キーを付け直すか、その列を先頭に並べるキーが残るか、外すキーが列を先頭に並べないなら、子の端のキーの削除を前寄せしない"
                        : "[Integration] 前寄せ: Oracle は外部キーを索引の並びで支えないので、子の端のキーの削除を前寄せしない（MySQL の格子の対照）",
                dialect
            )
            .Live(s =>
            {
                s.Tbl("m6_p", ("k", parentType, true));

                if (primary)
                {
                    s.Tbl(
                        "m6_c",
                        ("id", integer, false),
                        ("x", childType, true),
                        ("y", integer, true),
                        ("z", integer, false)
                    );
                    s.Col("m6_c", "id").IsNullable = false;
                    s.PrimaryKeyOrder("m6_c", keyColumns);
                }
                else
                {
                    s.Tbl(
                        "m6_c",
                        ("id", integer, true),
                        ("x", childType, false),
                        ("y", integer, false),
                        ("z", integer, false)
                    );
                    s.Unique("m6_c", "uq_key", keyColumns);
                }

                if (support == ChildSideSupport.RemainingLeadingUnique)
                {
                    s.Unique("m6_c", "uq_xz", "x", "z");
                }

                if (support == ChildSideSupport.UnimportedIndex)
                {
                    s.UnimportedIndex("m6_c", "x");
                }

                s.Fk("m6_p", "m6_c", "fk_c", ("k", "x"));
                s.Tbl("m6_q", ("id", integer, true));
                s.Tbl("m6_e", ("id", integer, true), ("q", integer, false));
                s.Fk("m6_q", "m6_e", "fk_e", ("id", "q"));

                if (certainBehind)
                {
                    s.Tbl("m6_r", ("id", integer, true));
                    s.Tbl("m6_s", ("id", integer, true), ("r", integer, false));
                    s.Fk("m6_r", "m6_s", "fk_s", ("id", "r"));
                }
            })
            .TargetFromLive(s =>
            {
                s.Col("m6_p", "k").DataType = widened;

                if (certainBehind)
                {
                    s.Col("m6_r", "id").DataType = mysql ? "varchar(10)" : parentType;
                }

                if (primary)
                {
                    SyncPlanFuzzGenerator.SetPrimaryKey(s["m6_c"], [s.Col("m6_c", "id")]);
                }
                else
                {
                    s["m6_c"].UniqueConstraints.RemoveAll(u => u.Name == "uq_key");
                }

                s.Relationships.Single(r => r.ConstraintName == "fk_e").OnDelete =
                    ForeignKeyReferentialAction.Cascade;
            })
            .Select(RealScenarios.SelectAll)
            // 実 DB の取込と同じく、MySQL の文字列の列の最大バイト数を渡す（無いと列の変更を外部キーを張ったまま受けるかを保守側（前寄せ）に数える）
            .Context(w => new SyncPlanContext
            {
                LiveEntities = w.Live.Entities,
                LiveRelationships = w.Live.Relationships,
                ColumnByteLengths = SyncPlanFuzzDialect.ColumnByteLengths(dialect, w.Live.Entities),
            })
            .Expect(e =>
            {
                e.Sections.Exact(sections);

                if (certainBehind)
                {
                    e.Refused.Exact(
                        "AlterColumn m6_r.id*: ColumnHeldByForeignKey*(m6_s.fk_s > m6_r.id *)"
                    );
                }
            })
            .OnRealDatabase(r =>
            {
                r.Expect(e =>
                {
                    if (certainBehind)
                    {
                        // 移した fk_s の親の列の変更が断られ、何も変わらない
                        e.Outcome.Exact(FailedPrefix + (mysql ? "*incompatible*" : "*ORA-02267*"));
                        e.Unchanged();
                    }
                    else if (movesKeyDrop && support == ChildSideSupport.Alone)
                    {
                        // 移したキーの削除が 1553 で断られ、何も変わらない（fk_e を外す前に止まる）
                        e.Outcome.Exact(FailedPrefix + "*needed in a foreign key constraint*");
                        e.Unchanged();
                    }
                    else
                    {
                        e.Outcome.Exact("committed");
                        e.After.Single("fk m6_c fk_c *", "fk m6_e fk_e *");
                    }
                });
            })
            .Tagged(KeyDropBindingTag(dialect));
    }

    /// <summary>Oracle の前寄せの等級の行の札（台帳の項目 m4-pe2）</summary>
    private static RowTag MoveFirstGradeTag() =>
        RowTag
            .Ledger("m4-pe2")
            .Except(
                DialectNames.SqlServer,
                "DDL をトランザクションで流す方言で、計画器は列の変更を前寄せしない（失敗は巻き戻る）"
            )
            .Except(
                DialectNames.PostgreSql,
                "DDL をトランザクションで流す方言で、計画器は列の変更を前寄せしない（失敗は巻き戻る）"
            )
            .Except(
                DialectNames.MySql,
                "MySQL は列の変更で外部キーを外し直す方言で、前寄せの型の判定は同期後の両端の食い違いで決まる（Oracle の型名の組も書けない）"
            )
            .Except(
                DialectNames.Sqlite,
                "再構築の方言で前寄せを作らず、列の変更は表の作り直しへ畳む"
            );
}
