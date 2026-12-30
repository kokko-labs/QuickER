using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 一意制約の列の並び：5 方言とも、並びだけが違う一意制約（主キーとも）を別の制約として持つ。DB の同じ制約かは並びで比べる
/// </summary>
internal static partial class SyncPlanExpectationRows
{
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> UniqueColumnOrderRows() =>
        [
            // 名前の無い図の (kind, code) と DB の (code, kind)：並び違いは作り直し 1 項目へ畳み、既定で選ばない
            Row(
                    "uq-order-unnamed-reordered-vs-live-is-alter",
                    "[Integration] 一意制約の並び: 名前の無い一意制約の列の並びだけを変えた図は作り直し 1 項目になり、全部を選ぶと並びを変えて作り直す",
                    AllDialects
                )
                .Live(s =>
                {
                    OrderTable(s);
                    s.Unique("uo_t", "uq_uo_ck", "code", "kind");
                })
                .TargetFromLive(s =>
                {
                    s["uo_t"].UniqueConstraints.Clear();
                    s.Unique("uo_t", null, "kind", "code");
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Diff.Exact(
                        "AlterUniqueConstraint uo_t * sel=0 * uqcols=(kind,code) *replaced-uq=[* uqcols=(code,kind)]*"
                    )
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Single("uq uo_t * (kind,code)");
                        e.After.Absent("uq uo_t * (code,kind)");
                    })
                )
                .Tagged(UniqueOrderTag()),
            // 同じ名前で並びだけを変えた図
            Row(
                    "uq-order-named-reordered-columns-is-alter",
                    "[Integration] 一意制約の並び: 同じ名前の一意制約の列の並びだけを変えた図は作り直し 1 項目になり、全部を選ぶと並びを変えて作り直す",
                    AllDialects
                )
                .Live(s =>
                {
                    OrderTable(s);
                    s.Unique("uo_t", "uq_uo_x", "code", "kind");
                })
                .TargetFromLive(s =>
                {
                    s["uo_t"].UniqueConstraints.Clear();
                    s.Unique("uo_t", "uq_uo_x", "kind", "code");
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Diff.Exact("AlterUniqueConstraint uo_t * sel=0 * uqcols=(kind,code) *")
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Single("uq uo_t * (kind,code)");
                        e.After.Absent("uq uo_t * (code,kind)");
                    })
                )
                .Tagged(UniqueOrderTag()),
            // 残る (code, kind) の隣に並び違いの (kind, code) を足す：外さない
            Row(
                    "uq-order-reordered-twin-add-while-live-stays",
                    "[Integration] 一意制約の並び: 残る一意制約と並びだけが違う一意制約の追加は外さずに足す",
                    AllDialects
                )
                .Live(s =>
                {
                    OrderTable(s);
                    s.Unique("uo_t", "uq_uo_a", "code", "kind");
                })
                .TargetFromLive(s =>
                {
                    s["uo_t"].UniqueConstraints.Clear();
                    s.Unique("uo_t", "uq_uo_a", "code", "kind");
                    s.Unique("uo_t", "uq_uo_b", "kind", "code");
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Diff.Exact("AddUniqueConstraint uo_t * uqcols=(kind,code) *")
                        .Warnings.Empty()
                        .Excluded.Empty()
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Single("uq uo_t * (code,kind)");
                        e.After.Single("uq uo_t * (kind,code)");
                    })
                )
                .Tagged(UniqueOrderTag()),
            // 主キー (b, a) と並びの違う一意制約 (a, b)：Oracle・SQLite も別の制約として持つ
            Row(
                    "uq-order-reordered-from-pk-is-created",
                    "[Integration] 一意制約の並び: 主キーと並びだけが違う一意制約は、主キーと同じ列の一意制約を持てない方言でも足す",
                    AllDialects
                )
                .Live(PairTable)
                .TargetFromLive(s =>
                {
                    s.Unique("uo_pair", null, "a", "b");
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Diff.Exact("AddUniqueConstraint uo_pair * sel=1 able=1 * uqcols=(a,b) *")
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Single("pk uo_pair (b,a)");
                        e.After.Single("uq uo_pair * (a,b)");
                    })
                )
                .Tagged(UniqueOrderTag()),
            // 選んでいない主キーの変更で残る主キー (b, a) と並びの違う一意制約 (a, b) の追加：主キーの変更を前提にしない
            Row(
                    "uq-order-reordered-from-staying-pk-is-not-excluded",
                    "[Integration] 一意制約の並び: 残る主キーと並びだけが違う一意制約の追加は、主キーの変更を前提にしないので外さない",
                    AllDialects
                )
                .Live(PairTable)
                .TargetFromLive(s =>
                {
                    SyncPlanFuzzGenerator.SetPrimaryKey(s["uo_pair"], [s.Col("uo_pair", "b")]);
                    s.Unique("uo_pair", null, "a", "b");
                })
                .Select(items =>
                {
                    foreach (var item in items)
                    {
                        item.IsSelected = item.Kind != SchemaDiffKind.AlterPrimaryKey;
                    }
                })
                .Expect(e => e.Warnings.Empty().Excluded.Empty())
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Single("pk uo_pair (b,a)");
                        e.After.Single("uq uo_pair * (a,b)");
                    })
                )
                .Tagged(UniqueOrderTag()),
            // 主キーを一意制約 (code, kind) と並びの違う (kind, code) へ移す：一意制約は置き換えず残す
            Row(
                    "uq-order-pk-change-onto-reordered-unique-keeps-unique",
                    "[Integration] 一意制約の並び: 主キーを一意制約と並びだけが違う列へ移す同期は、その一意制約を外さずに残す",
                    AllDialects
                )
                .Live(s =>
                {
                    OrderTable(s);
                    s.Unique("uo_t", "uq_uo_ck", "code", "kind");
                })
                .TargetFromLive(s =>
                {
                    s["uo_t"].UniqueConstraints.Clear();
                    s.Unique("uo_t", "uq_uo_ck", "code", "kind");
                    SyncPlanFuzzGenerator.SetPrimaryKey(
                        s["uo_t"],
                        [s.Col("uo_t", "kind"), s.Col("uo_t", "code")]
                    );
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Warnings.Absent("UniqueConstraintReplacedByPrimaryKey*")
                        .Sections.Absent("DropUniqueConstraint: *")
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Single("pk uo_t (kind,code)");
                        e.After.Single("uq uo_t * (code,kind)");
                    })
                )
                .Tagged(UniqueOrderTag()),
            // 足す表の、主キー (a, b) と並びの違う一意制約 (b, a) は表の作成が省かないので、残る DB の制約と名前が重なれば数える
            Row(
                    "uq-order-new-table-unique-reordered-from-pk-counts-for-name-collision",
                    "[Integration] 一意制約の並び: 足す表の主キーと並びだけが違う一意制約が残る一意制約と同じ名前なら、名前がスキーマで一意な方言では表の追加が断られると名指しする",
                    AllDialects
                )
                .Live(s =>
                {
                    s.Tbl("uo_old", ("id", "int", true), ("u", "int", false));
                    s.Unique("uo_old", "uq_uo_shared", "u");
                })
                .TargetFromLive(s =>
                {
                    var type = s.Col("uo_old", "id").DataType;
                    s.Table(
                        "uo_new",
                        ExpectationSchema.Pk("a", type),
                        ExpectationSchema.Pk("b", type)
                    );
                    s.Unique("uo_new", "uq_uo_shared", "b", "a");
                })
                .Select(RealCrossDialectScenarios.SelectHeldAdditions)
                .Expect(e =>
                {
                    foreach (var dialect in AllDialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                if (dialect is DialectNames.MySql or DialectNames.Sqlite)
                                {
                                    // MySQL は一意制約の名前を表ごとに持ち、SQLite は名前を持たない
                                    x.Warnings.Empty().Refused.Empty();
                                    return;
                                }

                                x.Refused.Exact(
                                    "AddTable uo_new: NameHeld uq_uo_shared (uo_old.uq_uo_shared)"
                                );
                                x.Holds.Exact(
                                    "AddTable uo_new*: NameHeld uq_uo_shared (uo_old.uq_uo_shared) waits=[]"
                                );
                                x.Excluded.Empty();
                            }
                        );
                    }
                })
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        foreach (var dialect in AllDialects)
                        {
                            var added = dialect is DialectNames.MySql or DialectNames.Sqlite;
                            e.For(
                                dialect,
                                x =>
                                    x.Outcome.Exact(added ? "committed" : "failed: *")
                                        .After.Count("table *", added ? 2 : 1)
                            );
                        }
                    })
                )
                .Tagged(UniqueOrderTag()),
            // 「一意性・外部キーを支えるか」は列集合のまま：参照する列の並び (a, b) と違う並びの一意制約 (b, a) も外部キーを支えうるので、
            // その削除を名指しする（支えうるキーを並びで比べると名指しが消える）
            Row(
                    "uq-order-drop-of-reordered-unique-under-fk-warns",
                    "一意制約の並び: 外部キーが参照する列と並びだけが違う一意制約の削除も、外部キーを壊しうるとして名指しする（支えうるキーは列集合で比べる）",
                    AllDialects
                )
                .Live(s =>
                {
                    s.Tbl("uo_p", ("id", "int", true), ("a", "int", false), ("b", "int", false));
                    s.Unique("uo_p", "uq_uo_p_ba", "b", "a");
                    s.Tbl("uo_c", ("id", "int", true), ("xa", "int", false), ("xb", "int", false));
                    s.Fk("uo_p", "uo_c", "fk_uo_c", ("a", "xa"), ("b", "xb"));
                })
                .TargetFromLive(s => s["uo_p"].UniqueConstraints.Clear())
                .Select(items =>
                    RealScenarios.SelectKinds(items, SchemaDiffKind.DropUniqueConstraint)
                )
                .Expect(e =>
                    e.Warnings.Contains(
                        "UniqueConstraintDropMayBreakForeignKey(uo_p): uo_c.fk_uo_c"
                    )
                )
                .Tagged(UniqueOrderTag()),
        ];

    /// <summary>主キー id と NOT NULL の整数の列 code・kind の表</summary>
    private static void OrderTable(ExpectationSchema s) =>
        s.Tbl("uo_t", ("id", "int", true), ("code", "int", false), ("kind", "int", false))
            .Columns.Where(c => !c.IsPrimaryKey)
            .ToList()
            .ForEach(c => c.IsNullable = false);

    /// <summary>
    /// 主キー (b, a) の表（主キーの並びを列の並びと名前の順の両方と違えるのは、並べ替えた列集合の署名が主キーの並びの署名と偶然一致して、
    /// 並びの比べを列集合の比べへ戻しても赤にならない形を避けるため）
    /// </summary>
    private static void PairTable(ExpectationSchema s)
    {
        s.Tbl("uo_pair", ("a", "int", true), ("b", "int", true), ("note", "int", false));
        s.PrimaryKeyOrder("uo_pair", "b", "a");
    }

    /// <summary>一意制約の列の並びの行の札（台帳の項目 pb1・5 方言）</summary>
    private static RowTag UniqueOrderTag() => RowTag.Ledger("pb1");
}
