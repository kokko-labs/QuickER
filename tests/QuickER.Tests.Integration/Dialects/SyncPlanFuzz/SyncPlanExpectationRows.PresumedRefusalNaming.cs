using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 断られるとみなす文（測っていない型の組・MySQL の子の端のキー）が 2 つ以上ある計画の名指し：前寄せは 1 つしか移せないので、移さなかった
/// 文の前で外して後ろで付け直す制約を <c>ConstraintRebuildAroundPresumedRefusal</c> で名指しする。必ず断られる文を前寄せした計画と、断られると
/// みなす文が 1 つだけの計画は名指ししない
/// </summary>
internal static partial class SyncPlanExpectationRows
{
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> PresumedRefusalNamingRows() =>
        [
            OracleTwoUnmeasuredTypeChangesRow(),
            OracleCertainOverPresumedTypeChangeRow(),
            OracleSinglePresumedTypeChangeRow(),
            OracleTwoUnmeasuredKindChangesRow(),
            MySqlTwoChildSideKeyDropsRow(),
        ];

    /// <summary>
    /// Oracle の断られるとみなす型の変更の行の DB 側の図：外部キー fk_a（a6_c.t → a6_p.t）・fk_b（b6_c.s → b6_p.s）と、作り直す外部キー
    /// fk_e（e6_c.q → e6_q.id）
    /// </summary>
    /// <param name="s">DB 側の図</param>
    /// <param name="aType">a6 の両端の型</param>
    /// <param name="bType">b6 の両端の型</param>
    private static void PresumedTypeTables(ExpectationSchema s, string aType, string bType)
    {
        s.Tbl("a6_p", ("t", aType, true));
        s.Tbl("a6_c", ("id", "NUMBER(10)", true), ("t", aType, false));
        s.Fk("a6_p", "a6_c", "fk_a", ("t", "t"));
        s.Tbl("b6_p", ("s", bType, true));
        s.Tbl("b6_c", ("id", "NUMBER(10)", true), ("s", bType, false));
        s.Fk("b6_p", "b6_c", "fk_b", ("s", "s"));
        s.Tbl("e6_q", ("id", "NUMBER(10)", true));
        s.Tbl("e6_c", ("id", "NUMBER(10)", true), ("q", "NUMBER(10)", false));
        s.Fk("e6_q", "e6_c", "fk_e", ("id", "q"));
    }

    /// <summary>
    /// Oracle：子 a6_c.t・b6_c.s を TIMESTAMP WITH LOCAL TIME ZONE から TIMESTAMP WITH TIME ZONE へ変える（親は TIMESTAMP WITH LOCAL TIME ZONE のまま
    /// ＝<c>OracleForeignKeyTypes</c> が測っていない系統の組で、外部キーを張ったまま受けるか分からない）。前寄せは並びの前の a6_c.t を移す。
    /// 後ろの b6_c.s は時間帯の有無も変えるので、fk_e は列が空でないと通らない変更の種類だけで名指しする。実 DB の答えは固定せず、汎用の表明
    /// （1b は名指しした fk_e の消失だけを受け入れる）で見る
    /// </summary>
    private static ScenarioRow<SyncPlanExpectationInput> OracleTwoUnmeasuredTypeChangesRow() =>
        Row(
                "plan-name-around-presumed-refusal-two-unmeasured-type-changes-oracle",
                "[Integration] 前後の名指し: Oracle で受けるか分からない型の組への変更が 2 つあれば、前寄せしなかった方の前後で外して付け直す制約を名指しする",
                DialectNames.Oracle
            )
            .Live(s =>
                PresumedTypeTables(
                    s,
                    "TIMESTAMP(6) WITH LOCAL TIME ZONE",
                    "TIMESTAMP(6) WITH LOCAL TIME ZONE"
                )
            )
            .TargetFromLive(s =>
            {
                s.Col("a6_c", "t").DataType = "TIMESTAMP(6) WITH TIME ZONE";
                s.Col("b6_c", "s").DataType = "TIMESTAMP(6) WITH TIME ZONE";
                s.Relationships.Single(r => r.ConstraintName == "fk_e").OnDelete =
                    ForeignKeyReferentialAction.Cascade;
            })
            .Select(RealScenarios.SelectAll)
            .Expect(e =>
                e.Sections.Exact(
                        "AlterColumn: AlterColumn a6_c.t",
                        "DropForeignKey: DropForeignKey e6_c fk=fk_e",
                        "AlterColumn: AlterColumn b6_c.s",
                        "AddForeignKey: AddForeignKey e6_c.q fk=fk_e"
                    )
                    .Warnings.Contains(
                        "ConstraintRebuildAroundEmptyColumnChange(e6_c): fk_e (b6_c.s: *)"
                    )
                    .Warnings.Absent(
                        "ConstraintRebuildAroundPresumedRefusal*",
                        "ConstraintRebuildAroundRowDependentChange*"
                    )
            )
            // 測っていない組なので、同期の結果（先頭で断られる・後ろで断られる・コミットする）を固定しない
            .OnRealDatabase(r => r.Expect(e => e.Before.Single("fk e6_c fk_e *")))
            .Tagged(MoveFirstGradeTag());

    /// <summary>
    /// Oracle：断られるとみなす a6_c.t の変更（上の行と同じ）の後ろに、必ず断られる b6_c.s の変更（子 TIMESTAMP を TIMESTAMP WITH LOCAL TIME ZONE
    /// へ・親 TIMESTAMP のまま＝測って断る組）を置く。前寄せは b6_c.s を移し、同期は先頭で断られて何も適用されないので、a6_c.t の前後の fk_e を
    /// 名指ししない（名指しは当たらない警告になる）
    /// </summary>
    private static ScenarioRow<SyncPlanExpectationInput> OracleCertainOverPresumedTypeChangeRow() =>
        Row(
                "plan-name-around-presumed-refusal-certain-moved-first-is-not-named-oracle",
                "[Integration] 前後の名指し: Oracle で必ず断られる変更を前寄せした計画は、受けるか分からない変更の前後を名指ししない",
                DialectNames.Oracle
            )
            .Live(s => PresumedTypeTables(s, "TIMESTAMP(6) WITH LOCAL TIME ZONE", "TIMESTAMP(6)"))
            .TargetFromLive(s =>
            {
                s.Col("a6_c", "t").DataType = "TIMESTAMP(6) WITH TIME ZONE";
                s.Col("b6_c", "s").DataType = "TIMESTAMP(6) WITH LOCAL TIME ZONE";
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
                    .Warnings.Absent("ConstraintRebuildAroundPresumedRefusal*")
                    .Refused.Exact(
                        "AlterColumn b6_c.s*: ColumnHeldByForeignKey*(b6_c.fk_b > b6_c.s *)"
                    )
            )
            .OnRealDatabase(r =>
                r.Expect(e =>
                {
                    e.Outcome.Exact(FailedPrefix + "*ORA-*");
                    e.Unchanged();
                })
            )
            .Tagged(MoveFirstGradeTag());

    /// <summary>
    /// Oracle：断られるとみなす変更が a6_c.t の 1 つだけ。前寄せはそれを先頭へ移し、先頭より前に外れる制約は無いので何も名指ししない
    /// </summary>
    private static ScenarioRow<SyncPlanExpectationInput> OracleSinglePresumedTypeChangeRow() =>
        Row(
                "plan-name-around-presumed-refusal-single-presumed-is-not-named-oracle",
                "[Integration] 前後の名指し: Oracle で受けるか分からない変更が 1 つだけなら、前寄せして何も名指ししない",
                DialectNames.Oracle
            )
            .Live(s =>
                PresumedTypeTables(
                    s,
                    "TIMESTAMP(6) WITH LOCAL TIME ZONE",
                    "TIMESTAMP(6) WITH LOCAL TIME ZONE"
                )
            )
            .TargetFromLive(s =>
            {
                s.Col("a6_c", "t").DataType = "TIMESTAMP(6) WITH TIME ZONE";
                s.Relationships.Single(r => r.ConstraintName == "fk_e").OnDelete =
                    ForeignKeyReferentialAction.Cascade;
            })
            .Select(RealScenarios.SelectAll)
            .Expect(e =>
                e.Sections.Exact(
                        "AlterColumn: AlterColumn a6_c.t",
                        "DropForeignKey: DropForeignKey e6_c fk=fk_e",
                        "AddForeignKey: AddForeignKey e6_c.q fk=fk_e"
                    )
                    .Warnings.Absent("ConstraintRebuildAroundPresumedRefusal*")
            )
            // 測っていない組なので、同期の結果（先頭で断られる・コミットする）を固定しない
            .OnRealDatabase(r => r.Expect(e => e.Before.Single("fk e6_c fk_e *")))
            .Tagged(MoveFirstGradeTag());

    /// <summary>
    /// Oracle：受けるか分からない型の組への変更 2 つが型の種類も変える（子 CHAR を RAW へ・親 CHAR のまま）。後ろの b6_c.s は列が空でないと
    /// 通らない変更でもあるので、fk_e は <c>ConstraintRebuildAroundEmptyColumnChange</c> だけで名指しし、同じ位置を断られるとみなす文として
    /// 重ねて名指ししない。計画の並びだけを照らすので、実 DB の段を持たない
    /// </summary>
    private static ScenarioRow<SyncPlanExpectationInput> OracleTwoUnmeasuredKindChangesRow() =>
        Row(
                "plan-name-around-presumed-refusal-kind-change-is-named-once-oracle",
                "前後の名指し: Oracle で受けるか分からない変更が型の種類も変えるなら、列が空でないと通らない変更として 1 回だけ名指しする",
                DialectNames.Oracle
            )
            .Live(s => PresumedTypeTables(s, "CHAR(10)", "CHAR(10)"))
            .TargetFromLive(s =>
            {
                s.Col("a6_c", "t").DataType = "RAW(10)";
                s.Col("b6_c", "s").DataType = "RAW(10)";
                s.Relationships.Single(r => r.ConstraintName == "fk_e").OnDelete =
                    ForeignKeyReferentialAction.Cascade;
            })
            .Select(RealScenarios.SelectAll)
            .Expect(e =>
                e.Sections.Exact(
                        "AlterColumn: AlterColumn a6_c.t",
                        "DropForeignKey: DropForeignKey e6_c fk=fk_e",
                        "AlterColumn: AlterColumn b6_c.s",
                        "AddForeignKey: AddForeignKey e6_c.q fk=fk_e"
                    )
                    .Warnings.Contains("ConstraintRebuildAroundEmptyColumnChange(e6_c): fk_e (*)")
                    .Warnings.Absent("ConstraintRebuildAroundPresumedRefusal*")
            )
            .Tagged(MoveFirstGradeTag());

    /// <summary>
    /// MySQL：付け直せない外部キー fk_c6・fk_c7（子の binary の列 x・親の varbinary を伸ばす）の列 x を先頭に並べる一意制約を、子の表 m6_c・m7_c の
    /// 2 つとも外す（子の端のキーの削除＝断られるとみなす組が 2 つ）。前寄せは m6_c の削除を移し、m7_c の削除の前で外して後ろで付け直す fk_e を
    /// 名指しする。実 MySQL は m6_c にだけ取込が持ち帰らない索引 (x) を置くので、移した m6_c の削除が通り、fk_e を外した後で m7_c の削除が
    /// 1553 で断られ、名指しした fk_e だけが外れたまま残る（表明 1b はその消失を受け入れる。静的な規則 R3 が m7_c の削除を予言し、D9 は
    /// 名指しした fk_e を数えない）
    /// </summary>
    private static ScenarioRow<SyncPlanExpectationInput> MySqlTwoChildSideKeyDropsRow() =>
        Row(
                "plan-name-around-presumed-refusal-two-child-side-key-drops-mysql",
                "[Integration] 前後の名指し: MySQL で子の端のキーの削除が 2 つあれば、前寄せしなかった方の前後で外して付け直す制約を名指しする",
                DialectNames.MySql
            )
            .Live(s =>
            {
                s.Tbl("m6_p", ("k", "varbinary(10)", true));

                foreach (var child in new[] { "m6_c", "m7_c" })
                {
                    s.Tbl(
                        child,
                        ("id", "int", true),
                        ("x", "binary(10)", false),
                        ("y", "int", false)
                    );
                    s.Unique(child, $"uq_{child}", "x", "y");
                    s.Fk("m6_p", child, $"fk_{child}", ("k", "x"));
                }

                s.UnimportedIndex("m6_c", "x");
                s.Tbl("m6_q", ("id", "int", true));
                s.Tbl("m6_e", ("id", "int", true), ("q", "int", false));
                s.Fk("m6_q", "m6_e", "fk_e", ("id", "q"));
            })
            .TargetFromLive(s =>
            {
                s.Col("m6_p", "k").DataType = "varbinary(20)";
                s["m6_c"].UniqueConstraints.Clear();
                s["m7_c"].UniqueConstraints.Clear();
                s.Relationships.Single(r => r.ConstraintName == "fk_e").OnDelete =
                    ForeignKeyReferentialAction.Cascade;
            })
            .Select(RealScenarios.SelectAll)
            // 実 DB の取込と同じく、MySQL の文字列の列の最大バイト数を渡す（無いと列の変更を外部キーを張ったまま受けるかを保守側（前寄せ）に数える）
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
                e.Sections.Exact(
                        "DropUniqueConstraint: DropUniqueConstraint m6_c uq=uq_m6_c",
                        "DropForeignKey: DropForeignKey m6_e fk=fk_e",
                        "DropUniqueConstraint: DropUniqueConstraint m7_c uq=uq_m7_c",
                        "AlterColumn: AlterColumn m6_p.k",
                        "AddForeignKey: AddForeignKey m6_e.q fk=fk_e"
                    )
                    .Warnings.Contains(
                        "ConstraintRebuildAroundPresumedRefusal(m6_e): fk_e (UNIQUE m7_c (x, y): DROP)"
                    )
            )
            .OnRealDatabase(r =>
                r.Expect(e =>
                {
                    e.Outcome.Exact(FailedPrefix + "*needed in a foreign key constraint*");
                    e.After.Count("fk m6_e fk_e *", 0);
                    e.After.Single("uq m7_c uq_m7_c *");
                })
            )
            .Tagged(KeyDropBindingTag(DialectNames.MySql));
}
