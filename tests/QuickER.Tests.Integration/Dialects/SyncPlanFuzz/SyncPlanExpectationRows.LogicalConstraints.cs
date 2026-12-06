using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// DB に作らない論理の制約：差分は論理の外部キー・一意制約を足さず、同じ列の DB の制約を消さない（名前だけ合う別の列の制約と作り直しは今どおり）
/// </summary>
internal static partial class SyncPlanExpectationRows
{
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> LogicalConstraintRows() =>
        [
            // 制約の無い DB へ論理の外部キー・一意制約を足す：差分に追加が出ず、DB に作られない
            Row(
                    "logical-constraints-are-not-added",
                    "論理の制約: 論理の外部キー・一意制約は差分の追加にならず、全部を選んで同期しても DB に作られない（src/QuickER.Provider/CLAUDE.md「論理の制約と差分」）",
                    AllDialects
                )
                .Live(LogicalTables)
                .TargetFromLive(s =>
                {
                    s.Fk("lg_p", "lg_c", "fk_lg_c", ("id", "p_id")).IsLogical = true;
                    s.Unique("lg_c", "uq_lg_c", "r").IsLogical = true;
                    s.Col("lg_c", "n").IsNullable = true;
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Diff.Single("AlterColumn *")
                        .Diff.Absent("AddForeignKey *", "AddUniqueConstraint *")
                        .Warnings.Empty()
                        .Excluded.Empty()
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Absent("fk lg_c *", "uq lg_c *");
                    })
                )
                .Tagged(LogicalTag()),
            // DB の外部キー・一意制約を論理にする（名前を外す・並びを変える）：削除が出ず、作り直しの方言でも DB の制約が残る
            Row(
                    "logical-constraints-keep-live-constraints-on-same-columns",
                    "論理の制約: DB の外部キー・一意制約と同じ列の論理の制約（名前なし・一意制約は並び違いも）は削除を出さず、表を作り直す同期でも DB の制約が残る",
                    AllDialects
                )
                .Live(s =>
                {
                    LogicalTables(s);
                    s.Fk("lg_p", "lg_c", "fk_lg_c", ("id", "p_id"));
                    s.Unique("lg_c", "uq_lg_c", "r");
                    s.Unique("lg_c", "uq_lg_c_rs", "r", "s");
                })
                .TargetFromLive(s =>
                {
                    var fk = s.Relationships.Single();
                    fk.IsLogical = true;
                    fk.ConstraintName = null;
                    s["lg_c"].UniqueConstraints.Clear();
                    s.Unique("lg_c", null, "r").IsLogical = true;
                    s.Unique("lg_c", "uq_lg_c_sr", "s", "r").IsLogical = true;
                    s.Col("lg_c", "n").IsNullable = true;
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Diff.Single("AlterColumn *")
                        .Diff.Absent(
                            "DropForeignKey *",
                            "DropUniqueConstraint *",
                            "AddForeignKey *",
                            "AddUniqueConstraint *"
                        )
                        .Warnings.Empty()
                        .Excluded.Empty()
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Single(
                            "fk lg_c * (p_id) -> lg_p(id) *",
                            "uq lg_c * (r)",
                            "uq lg_c * (r,s)"
                        );
                    })
                )
                .Tagged(LogicalTag()),
            // 名前だけ合う別の列の論理の制約：DB の制約は今どおり削除になる（照らすのは列だけ）
            Row(
                    "logical-constraint-named-like-live-on-other-columns-still-drops",
                    "論理の制約: DB の制約と名前だけ同じで列の違う論理の制約は削除を止めず、全部を選ぶと DB の外部キー・一意制約を外す",
                    AllDialects
                )
                .Live(s =>
                {
                    LogicalTables(s);
                    s.Fk("lg_p", "lg_c", "fk_lg_c", ("id", "p_id"));
                    s.Unique("lg_c", "uq_lg_c", "r");
                })
                .TargetFromLive(s =>
                {
                    s.Relationships.Clear();
                    s["lg_c"].UniqueConstraints.Clear();
                    s.Fk("lg_p", "lg_c", "fk_lg_c", ("id", "q_id")).IsLogical = true;
                    s.Unique("lg_c", "uq_lg_c", "s").IsLogical = true;
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Diff.Single("DropForeignKey *", "DropUniqueConstraint *")
                        .Diff.Absent("AddForeignKey *", "AddUniqueConstraint *")
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Absent("fk lg_c *", "uq lg_c *");
                    })
                )
                .Tagged(LogicalTag()),
            // 本物の制約が DB の制約の名前を引き継いで作り直すとき、同じ列の論理の制約があっても作り直しは残る
            Row(
                    "logical-constraint-on-same-columns-keeps-alter-of-real-constraint",
                    "論理の制約: DB の制約と同じ列の論理の制約があっても、同じ名前の本物の制約への作り直しは残り、全部を選ぶと作り直す（削除は作り直しへ畳んだ後に外す）",
                    AllDialects
                )
                .Live(s =>
                {
                    LogicalTables(s);
                    s.Fk("lg_p", "lg_c", "fk_lg_c", ("id", "p_id"));
                    s.Unique("lg_c", "uq_lg_c", "r");
                })
                .TargetFromLive(s =>
                {
                    s.Relationships.Single().OnDelete = ForeignKeyReferentialAction.Cascade;
                    s.Fk("lg_p", "lg_c", null, ("id", "p_id")).IsLogical = true;
                    s["lg_c"].UniqueConstraints.Clear();
                    s.Unique("lg_c", "uq_lg_c", "r", "s");
                    s.Unique("lg_c", null, "r").IsLogical = true;
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                {
                    // 網の DB 側の図は一意制約の名前を持つので、5 方言とも名前の段で作り直しに組む
                    e.Diff.Single("AlterForeignKey *", "AlterUniqueConstraint *")
                        .Diff.Absent(
                            "DropForeignKey *",
                            "AddForeignKey *",
                            "DropUniqueConstraint *",
                            "AddUniqueConstraint *"
                        );
                })
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Single(
                            "fk lg_c * (p_id) -> lg_p(id) del=Cascade *",
                            "uq lg_c * (r,s)"
                        );

                        foreach (var dialect in AllDialects)
                        {
                            e.For(
                                dialect,
                                x =>
                                {
                                    // 実 SQLite の取込は一意制約の名前を持たないので名前の段で組まず、(r) の削除は論理の (r) が止める
                                    if (dialect is DialectNames.Sqlite)
                                    {
                                        x.After.Single("uq lg_c * (r)");
                                        return;
                                    }

                                    x.After.Absent("uq lg_c * (r)");
                                }
                            );
                        }
                    })
                )
                .Tagged(LogicalTag()),
            // 名前の無い本物の一意制約の合成名が DB の制約の名前と同じとき、同じ列の論理の一意制約があっても作り直しは残る
            Row(
                    "logical-unique-on-same-columns-keeps-alter-by-synthesized-name",
                    "論理の制約: DB の一意制約と同じ列の論理の一意制約があっても、合成名が DB の名前と同じ本物の一意制約への作り直し（同じ実効名の追加と削除を畳んだもの）は残り、全部を選ぶと作り直す",
                    AllDialects
                )
                .Live(s =>
                {
                    LogicalTables(s);
                    s.Unique("lg_c", "UQ_lg_c_r_s", "r");
                })
                .TargetFromLive(s =>
                {
                    s["lg_c"].UniqueConstraints.Clear();
                    s.Unique("lg_c", null, "r", "s");
                    s.Unique("lg_c", null, "r").IsLogical = true;
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                {
                    // 網の DB 側の図は一意制約の名前を持つので、5 方言とも同じ実効名の追加と削除を作り直しへ畳む
                    e.Diff.Single("AlterUniqueConstraint *")
                        .Diff.Absent("DropUniqueConstraint *", "AddUniqueConstraint *");
                })
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Single("uq lg_c * (r,s)");

                        foreach (var dialect in AllDialects)
                        {
                            e.For(
                                dialect,
                                x =>
                                {
                                    // 実 SQLite の取込は一意制約の名前を持たないので畳まず、(r) の削除は論理の (r) が止める
                                    if (dialect is DialectNames.Sqlite)
                                    {
                                        x.After.Single("uq lg_c * (r)");
                                        return;
                                    }

                                    x.After.Absent("uq lg_c * (r)");
                                }
                            );
                        }
                    })
                )
                .Tagged(LogicalTag()),
        ];

    /// <summary>
    /// 親 lg_p（id）と子 lg_c（id・p_id・q_id・r・s・n）。子の列は NOT NULL の整数
    /// </summary>
    private static void LogicalTables(ExpectationSchema s)
    {
        s.Tbl("lg_p", ("id", "int", true));
        s.Tbl(
                "lg_c",
                ("id", "int", true),
                ("p_id", "int", false),
                ("q_id", "int", false),
                ("r", "int", false),
                ("s", "int", false),
                ("n", "int", false)
            )
            .Columns.Where(c => !c.IsPrimaryKey)
            .ToList()
            .ForEach(c => c.IsNullable = false);
    }

    /// <summary>論理の制約の行の札（要望 B1 の新しい機能・5 方言）</summary>
    private static RowTag LogicalTag() =>
        RowTag.Reason(
            RowTagKind.NewFeature,
            "要望 B1：DB と連動しない外部キー・一意制約（論理の制約は差分の追加・削除にならない）"
        );
}
