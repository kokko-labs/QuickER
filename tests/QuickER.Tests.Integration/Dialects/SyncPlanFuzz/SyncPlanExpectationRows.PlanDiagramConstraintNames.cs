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
/// 計画の段と実 DB の段の期待の行（図の 2 つの制約が同じ名前で、同じ同期が両方を作る）。名前の範囲で重なる方言は、制約を作る文が後に流れるほうの
/// 項目を外して名指しし、重ならない方言は両方を計画に残して DB が受ける
/// </summary>
/// <remarks>
/// <para>
/// 残す側は図の並びに依らないので、どの行も、図の表・一意制約・外部キーの並びを逆にした行（<c>-reversed</c>。計画の段だけ）と組にし、
/// 同じ期待で確かめる。
/// </para>
/// <para>
/// 名前を保った作り直しと、その名前を使う項目の組では、作り直しを外すと DB の古い制約が残って相手も足せない。段の順が後でも作り直しを残す。
/// 外部キーの名前の変更は、古い名前の削除と新しい名前の追加の 2 項目になる（一意制約の名前だけの違いは差分にしない）。追加が外れたら、選んだ削除も
/// 外して外部キーを残す（組の決め方は <c>plan-fk-replacement-*</c> の行）。
/// </para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>計画が作る制約どうしの名前の重なりの行の札</summary>
    private static RowTag DiagramConstraintNameTag => RowTag.Ledger("e16-diagram-names");

    /// <summary>主キーの変更と外部キーの作り直しの、どちらも先回りに残らない組の行の札（SQL Server だけに流す）</summary>
    private static RowTag RevivedForeignKeyTag =>
        AllDialects
            .Where(d => d != DialectNames.SqlServer)
            .Aggregate(
                DiagramConstraintNameTag,
                (tag, dialect) =>
                    tag.Except(
                        dialect,
                        "NOT NULL になる列への SET NULL の外部キーを DB が断り（SetNullRequiresNullableChildColumn＝SQL Server・MySQL）、主キーと外部キーの名前も重なる（ConstraintNameScope＝SQL Server・Oracle）のは SQL Server だけ"
                    )
            );

    /// <summary>制約の名前を持つ方言（SQLite のほか）</summary>
    private static string[] NamedConstraintDialects =>
        [DialectNames.SqlServer, DialectNames.PostgreSql, DialectNames.MySql, DialectNames.Oracle];

    /// <summary>外部キーの名前がスキーマで重なれない方言</summary>
    private static string[] ForeignKeyNameSchemaScopedDialects =>
        [DialectNames.SqlServer, DialectNames.MySql, DialectNames.Oracle];

    /// <summary>計画が作る制約どうしの名前の重なりの行（作る側の組 × 同じ表か × 方言）</summary>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > PlanDiagramConstraintNameRows() =>
        (
            (IEnumerable<ScenarioRow<SyncPlanExpectationInput>>[])
                [
                    // ---- 表の追加 × 表の追加・一意制約・外部キー（表の追加が先に流れる） ----
                    DiagramNameRows(
                        "new-tables-with-same-unique",
                        "足す表 dn_a と dn_b の一意制約 dn_n",
                        s => s.Spare(),
                        s =>
                        {
                            s.Spare();
                            s.Table("dn_a").Unique("dn_a", "dn_n", "v");
                            s.Table("dn_b").Unique("dn_b", "dn_n", "v");
                        },
                        KeyNameSchemaScopedDialects,
                        "AddTable dn_b",
                        "dn_b): dn_n (dn_a)"
                    ),
                    DiagramNameRows(
                        "new-table-and-unique",
                        "DB の表 dn_a に足す一意制約 dn_n と、足す表 dn_b の一意制約 dn_n（表の名前の順は dn_a が先でも、先に流れる表の追加を残す）",
                        s => s.Table("dn_a"),
                        s =>
                        {
                            s.Table("dn_a").Unique("dn_a", "dn_n", "v");
                            s.Table("dn_b").Unique("dn_b", "dn_n", "v");
                        },
                        KeyNameSchemaScopedDialects,
                        "AddUniqueConstraint dn_a*",
                        "dn_a): dn_n (dn_b)"
                    ),
                    DiagramNameRows(
                        "new-table-and-foreign-key",
                        "DB の表 dn_a に足す外部キー dn_n と、足す表 dn_b の一意制約 dn_n",
                        s => s.Table("dn_a"),
                        s =>
                        {
                            s.Table("dn_a").Fk("dn_a", "dn_n", "v");
                            s.Table("dn_b").Unique("dn_b", "dn_n", "v");
                        },
                        AnyNameSchemaScopedDialects,
                        "AddForeignKey dn_a*",
                        "dn_a): dn_n (dn_b)"
                    ),
                    // ---- 主キーの付与 × 一意制約・外部キー（主キーが先に流れる） ----
                    DiagramNameRows(
                        "primary-key-and-unique",
                        "主キーの無い dn_b に付ける既定の主キー名 PK_dn_b と、dn_a に足す一意制約 PK_dn_b",
                        s => s.Table("dn_a").Keyless("dn_b"),
                        s => s.Table("dn_a").Table("dn_b").Unique("dn_a", "PK_dn_b", "v"),
                        KeyNameSchemaScopedDialects,
                        "AddUniqueConstraint dn_a*",
                        "dn_a): PK_dn_b (dn_b)"
                    ),
                    DiagramNameRows(
                        "primary-key-and-foreign-key",
                        "主キーの無い dn_b に付ける既定の主キー名 PK_dn_b と、dn_a に足す外部キー PK_dn_b",
                        s => s.Table("dn_a").Keyless("dn_b"),
                        s => s.Table("dn_a").Table("dn_b").Fk("dn_a", "PK_dn_b", "v"),
                        AnyNameSchemaScopedDialects,
                        "AddForeignKey dn_a*",
                        "dn_a): PK_dn_b (dn_b)"
                    ),
                    // ---- 一意制約 × 外部キー（MySQL は、外部キーが自分の名前の索引を作るときだけ重なる） ----
                    DiagramNameRows(
                        "unique-and-foreign-key-same-table",
                        "dn_a に足す v の一意制約 dn_n と w の外部キー dn_n（w の索引が無いので MySQL も重なる）",
                        s => s.Table("dn_a"),
                        s => s.Table("dn_a").Unique("dn_a", "dn_n", "v").Fk("dn_a", "dn_n", "w"),
                        NamedConstraintDialects,
                        "AddForeignKey dn_a*",
                        "dn_a): dn_n (dn_a)"
                    ),
                    DiagramNameRows(
                        "unique-and-foreign-key-on-its-index",
                        "dn_a に足す (w, v) の一意制約 dn_n と w の外部キー dn_n（MySQL は一意制約の索引を使い、外部キーの索引を作らない）",
                        s => s.Table("dn_a"),
                        s =>
                            s.Table("dn_a")
                                .Unique("dn_a", "dn_n", "w", "v")
                                .Fk("dn_a", "dn_n", "w"),
                        KeyNameSchemaScopedDialects,
                        "AddForeignKey dn_a*",
                        "dn_a): dn_n (dn_a)"
                    ),
                    DiagramNameRows(
                        "unique-and-foreign-key-on-primary-key",
                        "dn_a に足す v の一意制約 dn_n と、主キー id から dn_b への外部キー dn_n（MySQL は主キーの索引を使う）",
                        s => s.Table("dn_a").Table("dn_b"),
                        s =>
                            s.Table("dn_a")
                                .Table("dn_b")
                                .Unique("dn_a", "dn_n", "v")
                                .Fk("dn_a", "dn_n", "id", "dn_b"),
                        KeyNameSchemaScopedDialects,
                        "AddForeignKey dn_a*",
                        "dn_a): dn_n (dn_a)"
                    ),
                    DiagramNameRows(
                        "unique-and-foreign-key-other-table",
                        "dn_b に足す一意制約 dn_n と、dn_a に足す外部キー dn_n",
                        s => s.Table("dn_a").Table("dn_b"),
                        s =>
                            s.Table("dn_a")
                                .Table("dn_b")
                                .Unique("dn_b", "dn_n", "v")
                                .Fk("dn_a", "dn_n", "v"),
                        AnyNameSchemaScopedDialects,
                        "AddForeignKey dn_a*",
                        "dn_a): dn_n (dn_b)"
                    ),
                    // ---- 同じ段どうし（表の名前の順。同じ表では列の並びの順） ----
                    DiagramNameRows(
                        "uniques-same-table",
                        "dn_a に足す v と w の一意制約 dn_n",
                        s => s.Table("dn_a"),
                        s =>
                            s.Table("dn_a").Unique("dn_a", "dn_n", "v").Unique("dn_a", "dn_n", "w"),
                        NamedConstraintDialects,
                        "AddUniqueConstraint dn_a*",
                        "dn_a): dn_n (dn_a)",
                        kept: "AddUniqueConstraint > * uqcols=(v) *"
                    ),
                    DiagramNameRows(
                        "uniques-same-table-differing-only-in-case",
                        "dn_a に足す v の一意制約 DN_N と w の一意制約 dn_n（PostgreSQL・Oracle は別の名前として持つ）",
                        s => s.Table("dn_a"),
                        s =>
                            s.Table("dn_a").Unique("dn_a", "DN_N", "v").Unique("dn_a", "dn_n", "w"),
                        [DialectNames.SqlServer, DialectNames.MySql],
                        "AddUniqueConstraint dn_a*",
                        "dn_a): dn_n (dn_a)",
                        kept: "AddUniqueConstraint > * uqcols=(v) *"
                    ),
                    DiagramNameRows(
                        "uniques-other-table",
                        "dn_a と dn_b に足す一意制約 dn_n",
                        s => s.Table("dn_a").Table("dn_b"),
                        s =>
                            s.Table("dn_a")
                                .Table("dn_b")
                                .Unique("dn_a", "dn_n", "v")
                                .Unique("dn_b", "dn_n", "v"),
                        KeyNameSchemaScopedDialects,
                        "AddUniqueConstraint dn_b*",
                        "dn_b): dn_n (dn_a)"
                    ),
                    DiagramNameRows(
                        "foreign-keys-same-table",
                        "dn_a に足す v と w の外部キー dn_n",
                        s => s.Table("dn_a"),
                        s => s.Table("dn_a").Fk("dn_a", "dn_n", "v").Fk("dn_a", "dn_n", "w"),
                        NamedConstraintDialects,
                        "AddForeignKey dn_a.w*",
                        "dn_a): dn_n (dn_a)"
                    ),
                    DiagramNameRows(
                        "foreign-keys-other-table",
                        "dn_a と dn_b に足す外部キー dn_n",
                        s => s.Table("dn_a").Table("dn_b"),
                        s =>
                            s.Table("dn_a")
                                .Table("dn_b")
                                .Fk("dn_a", "dn_n", "v")
                                .Fk("dn_b", "dn_n", "v"),
                        ForeignKeyNameSchemaScopedDialects,
                        "AddForeignKey dn_b*",
                        "dn_b): dn_n (dn_a)"
                    ),
                    // ---- 1 つの表の追加の中 ----
                    DiagramNameRows(
                        "new-table-own-primary-key-and-unique",
                        "足す表 dn_a の既定の主キー名と、その表の一意制約 PK_dn_a",
                        s => s.Spare(),
                        s =>
                        {
                            s.Spare();
                            s.Table("dn_a").Unique("dn_a", "PK_dn_a", "v");
                        },
                        KeyNameSchemaScopedDialects,
                        "AddTable dn_a",
                        "dn_a): PK_dn_a (dn_a)"
                    ),
                    DiagramNameRows(
                        "new-table-own-uniques",
                        "足す表 dn_a の v と w の一意制約 dn_n",
                        s => s.Spare(),
                        s =>
                        {
                            s.Spare();
                            s.Table("dn_a").Unique("dn_a", "dn_n", "v").Unique("dn_a", "dn_n", "w");
                        },
                        NamedConstraintDialects,
                        "AddTable dn_a",
                        "dn_a): dn_n (dn_a)"
                    ),
                    DiagramNameRows(
                        "new-table-own-uniques-and-other-new-table",
                        "足す表 dn_a の v と w の一意制約 dn_n と、足す表 dn_b の一意制約 dn_n（外すのは、自分の中で重なる dn_a だけ）",
                        s => s.Spare(),
                        s =>
                        {
                            s.Spare();
                            s.Table("dn_a").Unique("dn_a", "dn_n", "v").Unique("dn_a", "dn_n", "w");
                            s.Table("dn_b").Unique("dn_b", "dn_n", "v");
                        },
                        NamedConstraintDialects,
                        "AddTable dn_a",
                        "dn_a): dn_n (dn_a*)"
                    ),
                    // ---- 主キーを付け直させる列の変更（SQL Server だけが、今の名前で付け直す。最後の形は DDL が図を断るので実 DB へ流せない） ----
                    DiagramNameRows(
                        "re-added-primary-key-and-new-table",
                        "主キーの別名を持つ dn_a の主キーの列の型を変え（SQL Server は dn_old のまま付け直す）、既定の主キー名が PK_dn_a の表 dn a を足す",
                        s => s.AliasedKey("dn_a", "dn_old"),
                        s => s.WideKey("dn_a").Table("dn a"),
                        [],
                        "",
                        ""
                    ),
                    DiagramNameRows(
                        "re-added-primary-key-of-two-columns",
                        "主キー (id, v) の 2 列の型を変える（SQL Server は主キーを 1 回だけ付け直すので、2 つの列の変更は重ならない）",
                        s => s.PairKey("dn_a"),
                        s => s.PairKey("dn_a", wide: true),
                        [],
                        "",
                        ""
                    ),
                    DiagramNameRows(
                        "re-added-primary-keys",
                        "主キーの別名を持つ dn a と dn_a の主キーの列の型を変える（既定の主キー名は同じ。SQL Server はどちらも別名のまま付け直す）",
                        s => s.AliasedKey("dn a", "dn_old_1").AliasedKey("dn_a", "dn_old_2"),
                        s => s.WideKey("dn a").WideKey("dn_a"),
                        [],
                        "",
                        "",
                        planOnly: true
                    ),
                    // ---- 名前を保った作り直し（外すと DB の古い制約が残るので、作り直しを残す） ----
                    DiagramNameRows(
                        "rebuilt-unique-and-new-table",
                        "名前 dn_n のまま列を変える dn_a の一意制約と、足す表 dn_b の一意制約 dn_n（先に流れる表の追加を残しても足せないので、作り直しを残す）",
                        s => s.Table("dn_a").Unique("dn_a", "dn_n", "v"),
                        s =>
                        {
                            s.Table("dn_a").Unique("dn_a", "dn_n", "w");
                            s.Table("dn_b").Unique("dn_b", "dn_n", "v");
                        },
                        KeyNameSchemaScopedDialects,
                        "AddTable dn_b",
                        "dn_b): dn_n (dn_a)"
                    ),
                    DiagramNameRows(
                        "rebuilt-foreign-key-and-new-table",
                        "名前 dn_n のまま列を変える dn_a の外部キーと、足す表 dn_b の一意制約 dn_n（作り直しを残す）",
                        s => s.Table("dn_a").Fk("dn_a", "dn_n", "v"),
                        s =>
                        {
                            s.Table("dn_a").Fk("dn_a", "dn_n", "w");
                            s.Table("dn_b").Unique("dn_b", "dn_n", "v");
                        },
                        AnyNameSchemaScopedDialects,
                        "AddTable dn_b",
                        "dn_b): dn_n (dn_a)"
                    ),
                    DiagramNameRows(
                        "rebuilt-foreign-key-and-renamed-foreign-key",
                        "名前 dn_n のまま列を変える dn_b の外部キーと、dn_old から dn_n へ名前を変える dn_a の外部キー（表の名前の順は dn_a が先でも、作り直しを残す）",
                        s =>
                            s.Table("dn_a")
                                .Table("dn_b")
                                .Fk("dn_a", "dn_old", "v")
                                .Fk("dn_b", "dn_n", "v"),
                        s =>
                            s.Table("dn_a")
                                .Table("dn_b")
                                .Fk("dn_a", "dn_n", "v")
                                .Fk("dn_b", "dn_n", "w"),
                        ForeignKeyNameSchemaScopedDialects,
                        "AddForeignKey dn_a*",
                        "dn_a): dn_n (dn_b)",
                        replaced: "dn_a fk=dn_old"
                    ),
                    // ---- 名前の変更（一意制約は差分にならず、外部キーは削除と追加の 2 項目になる） ----
                    DiagramNameRows(
                        "renamed-unique-and-new-table",
                        "dn_old から dn_n へ名前だけを変える dn_a の一意制約と、足す表 dn_b の一意制約 dn_n（一意制約の名前だけの違いは差分にしないので dn_old のまま残り、何も重ならない）",
                        s => s.Table("dn_a").Unique("dn_a", "dn_old", "v"),
                        s =>
                        {
                            s.Table("dn_a").Unique("dn_a", "dn_n", "v");
                            s.Table("dn_b").Unique("dn_b", "dn_n", "v");
                        },
                        [],
                        "",
                        ""
                    ),
                    DiagramNameRows(
                        "renamed-foreign-key-and-new-table",
                        "dn_old から dn_n へ名前を変える dn_a の外部キーと、足す表 dn_b の一意制約 dn_n（表の追加を残して外部キーの追加を外して名指しし、選んだ dn_old の削除も外す）",
                        s => s.Table("dn_a").Fk("dn_a", "dn_old", "v"),
                        s =>
                        {
                            s.Table("dn_a").Fk("dn_a", "dn_n", "v");
                            s.Table("dn_b").Unique("dn_b", "dn_n", "v");
                        },
                        AnyNameSchemaScopedDialects,
                        "AddForeignKey dn_a*",
                        "dn_a): dn_n (dn_b)",
                        replaced: "dn_a fk=dn_old"
                    ),
                    // ---- 同じ列の別の外部キーが先に索引を作る形（MySQL は、その索引を後の外部キーの名前の索引へ置き換える） ----
                    DiagramNameRows(
                        "unique-and-foreign-key-on-index-of-other-foreign-key",
                        "dn_a に足す v の一意制約 dn_n と w の外部キー dn_n の前に、同じ列 w の外部キー dn_first を足す（MySQL は dn_first の索引を dn_n の索引へ置き換えようとして断る）",
                        s => s.Table("dn_a").Table("dn_b"),
                        s =>
                            s.Table("dn_a")
                                .Table("dn_b")
                                .Unique("dn_a", "dn_n", "v")
                                .Fk("dn_a", "dn_first", "w")
                                .Fk("dn_a", "dn_n", "w", "dn_b"),
                        NamedConstraintDialects,
                        "AddForeignKey dn_a*dn_n*",
                        "dn_a): dn_n (dn_a)"
                    ),
                    // ---- 列がより多い別の外部キーの索引だけが支える形（決めた保守側（除外）の答え。DDL は受ける） ----
                    DiagramNameRows(
                        "unique-and-foreign-key-on-index-of-longer-foreign-key",
                        "dn_a に足す v の一意制約 dn_n と w の外部キー dn_n の前に、w・v の外部キー dn_first を足す（MySQL は dn_first の索引が先にあれば受けるが、付ける順に依るので外す。DDL は図の並びで付けるので受ける）",
                        s => s.Table("dn_a").Table("dn_b").PairKey("dn_c"),
                        s =>
                            s.Table("dn_a")
                                .Table("dn_b")
                                .PairKey("dn_c")
                                .Unique("dn_a", "dn_n", "v")
                                .PairFk("dn_a", "dn_first", "w", "v", "dn_c")
                                .Fk("dn_a", "dn_n", "w", "dn_b"),
                        NamedConstraintDialects,
                        "AddForeignKey dn_a*dn_n*",
                        "dn_a): dn_n (dn_a)",
                        planOnly: true,
                        kept: "AddForeignKey > * fk=dn_first *"
                    ),
                    // ---- 先に残す側の外部キーを、別の規則がどうせ外す形（先回りがその外部キーを候補に数えない） ----
                    [
                        DoomedForeignKeyRow(
                            "set-null-foreign-key-and-foreign-key",
                            "dn_a の NOT NULL の列 v に足す SET NULL の外部キー dn_n と、dn_b に足す外部キー dn_n（SQL Server・MySQL は dn_a の外部キーを作れないので、dn_b を残す）",
                            s => s.Table("dn_a").Table("dn_b"),
                            s =>
                                s.Table("dn_a")
                                    .Table("dn_b")
                                    .SetNullFk("dn_a", "dn_n", "v")
                                    .Fk("dn_b", "dn_n", "v"),
                            "SetNullOnNotNullColumn(dn_a): dn_n (v)"
                        ),
                        DoomedForeignKeyRow(
                            "mismatched-foreign-key-and-foreign-key",
                            "dn_a の v から 8 バイトの整数の主キーの表 dn_p へ足す外部キー dn_n と、dn_b に足す外部キー dn_n（SQL Server・MySQL は型の食い違う dn_a の外部キーを作れないので、dn_b を残す）",
                            s => s.Table("dn_a").Table("dn_b").WideKey("dn_p"),
                            s =>
                                s.Table("dn_a")
                                    .Table("dn_b")
                                    .WideKey("dn_p")
                                    .Fk("dn_a", "dn_n", "v", "dn_p")
                                    .Fk("dn_b", "dn_n", "v"),
                            "ForeignKeyColumnTypeMismatch(dn_a): *"
                        ),
                        RevivedForeignKeyRow(
                            "rebuilt-foreign-key-revived-by-withdrawn-key-column",
                            "主キーの変更を重なりで外し、作り直せる外部キーを残す",
                            _ => { },
                            _ => { },
                            ["AlterPrimaryKey dn_a*"],
                            ["ConstraintNameCollision(dn_a): PK_dn_a (dn_a)"]
                        ),
                        RevivedForeignKeyRow(
                            "rebuilt-foreign-key-revived-by-two-withdrawn-partners",
                            "一意制約 PK_dn_a を持つ表 dn_b も足す。外部キーと重なる 2 つ（表の追加と主キーの変更）を外し、外部キーを残す",
                            _ => { },
                            s => s.Table("dn_b").Unique("dn_b", "PK_dn_a", "v"),
                            ["AddTable dn_b", "AlterPrimaryKey dn_a*"],
                            [
                                "ConstraintNameCollision(dn_b): PK_dn_a (dn_a)",
                                "ConstraintNameCollision(dn_a): PK_dn_a (dn_a)",
                            ]
                        ),
                        RevivedForeignKeyRow(
                            "rebuilt-foreign-key-revived-by-three-withdrawn-partners",
                            "一意制約 PK_dn_a を持つ表 dn_b・dn_c と、重ならない表 dn_d も足す。相手を 1 つだけ外しても外部キーは残らないので、重なる 3 つを全部外す。重ならない表の追加は残る",
                            _ => { },
                            s =>
                                s.Table("dn_b")
                                    .Unique("dn_b", "PK_dn_a", "v")
                                    .Table("dn_c")
                                    .Unique("dn_c", "PK_dn_a", "v")
                                    .Table("dn_d"),
                            ["AddTable dn_b", "AddTable dn_c", "AlterPrimaryKey dn_a*"],
                            [
                                "ConstraintNameCollision(dn_b): PK_dn_a (dn_a)",
                                "ConstraintNameCollision(dn_c): PK_dn_a (dn_a)",
                                "ConstraintNameCollision(dn_a): PK_dn_a (dn_a)",
                            ]
                        ),
                        RevivedForeignKeyRow(
                            "rebuilt-foreign-key-revived-beside-doomed-partner",
                            "dn_c の NOT NULL の列にも SET NULL の外部キー PK_dn_a を足す。dn_c の外部キーは重なりでは外さず、作れない本当の理由で名指しする",
                            s => s.Table("dn_c"),
                            s => s.Table("dn_c").SetNullFk("dn_c", "PK_dn_a", "v"),
                            ["AlterPrimaryKey dn_a*", "AddForeignKey dn_c*"],
                            [
                                "ConstraintNameCollision(dn_a): PK_dn_a (dn_a)",
                                "SetNullOnNotNullColumn(dn_c): PK_dn_a (v)",
                            ]
                        ),
                        Row(
                                "realdb-diagram-constraint-name-rebuilt-foreign-key-revived",
                                "[Integration] SQL Server 同期: 主キーの無い dn_a へ PK_dn_a の主キーを付ける変更を外し、PK_dn_a の名前を保つ外部キーを SET NULL へ作り直して成功する",
                                DialectNames.SqlServer
                            )
                            .TargetWith(w =>
                                new DiagramNameSchema(w.Target, w.Capability)
                                    .Table("dn_p")
                                    .KeyOnV("dn_a")
                                    .SetNullFk("dn_a", "PK_dn_a", "v", "dn_p")
                            )
                            .Select(SelectWithoutColumnChanges)
                            .OnRealDatabase(r =>
                                r.LiveSql(
                                        "CREATE TABLE [dn_p] ([id] int NOT NULL CONSTRAINT [PK_dn_p] PRIMARY KEY, [v] int NOT NULL, [w] int NOT NULL);"
                                            + " CREATE TABLE [dn_a] ([id] int NOT NULL, [v] int NULL, [w] int NOT NULL, "
                                            + "CONSTRAINT [PK_dn_a] FOREIGN KEY ([v]) REFERENCES [dn_p] ([id]));"
                                    )
                                    .Setup(
                                        "INSERT INTO [dn_p] ([id], [v], [w]) VALUES (1, 1, 1); INSERT INTO [dn_a] ([id], [v], [w]) VALUES (1, 1, 1);"
                                    )
                                    .Expect(e =>
                                    {
                                        e.Excluded.Exact("AlterPrimaryKey dn_a*");
                                        e.Warnings.Exact(
                                            "ConstraintNameCollision(dn_a): PK_dn_a (dn_a)"
                                        );
                                        e.Outcome.Exact("committed");
                                        e.After.Single("fk dn_a PK_dn_a (v) -> dn_p(id) *SetNull*");
                                        e.After.Absent("pk dn_a *");
                                        e.AfterDiff.Unordered(
                                            "AlterColumn dn_a.v*",
                                            "AlterPrimaryKey dn_a*"
                                        );
                                    })
                            )
                            .Tagged(RevivedForeignKeyTag),
                    ],
                ]
        ).SelectMany(rows => rows);

    /// <summary>計画が作る制約どうしの名前の重なりの行 1 組（図の並びのままと、逆にしたもの）</summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="live">DB の形</param>
    /// <param name="target">図の形</param>
    /// <param name="colliding">名前が重なって項目を外す方言</param>
    /// <param name="excluded">重なる方言で、重なりを理由に外す項目（ちょうど 1 つ）</param>
    /// <param name="warning">重なる方言の名指しの、種類と開きかっこの後ろ</param>
    /// <param name="planOnly">計画の段だけで流すか</param>
    /// <param name="kept">重なる方言で計画に残る項目（外した項目の書式だけでは、どちらを残したか見分けられない形で書く）</param>
    /// <param name="replaced">外す項目が作る外部キーと入れ替わる、選んだ削除（重なる方言で一緒に外す。項目の鍵の種類の後ろ）</param>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> DiagramNameRows(
        string shape,
        string description,
        Action<DiagramNameSchema> live,
        Action<DiagramNameSchema> target,
        string[] colliding,
        string excluded,
        string warning,
        bool planOnly = false,
        string? kept = null,
        string? replaced = null
    )
    {
        foreach (var reversed in (bool[])[false, true])
        {
            var row = Row(
                    $"plan-diagram-constraint-name-{shape}{(reversed ? "-reversed" : "")}",
                    $"計画が作る制約どうしの名前: {description}{(reversed ? "。図の並びを逆にしても同じ" : "")}",
                    AllDialects
                )
                .LiveWith(w => live(new DiagramNameSchema(w.Live, w.Capability)))
                .TargetWith(w =>
                {
                    target(new DiagramNameSchema(w.Target, w.Capability));

                    if (reversed)
                    {
                        w.Target.Entities.Reverse();
                        w.Target.Relationships.Reverse();
                        w.Target.Entities.ForEach(e => e.UniqueConstraints.Reverse());
                    }
                })
                .Select(X.SelectSelectable)
                .Expect(e =>
                {
                    foreach (var dialect in AllDialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                if (colliding.Contains(dialect))
                                {
                                    x.Excluded.Exact(
                                            replaced is null
                                                ? [excluded]
                                                : [excluded, $"DropForeignKey {replaced}"]
                                        )
                                        .Warnings.Single($"ConstraintNameCollision({warning}")
                                        .Warnings.Count("ConstraintName*", 1)
                                        .Warnings.Count(
                                            "ForeignKeyReplacementWithdrawn*",
                                            replaced is null ? 0 : 1
                                        );

                                    if (kept is not null)
                                    {
                                        x.Items.Single(kept);
                                    }

                                    return;
                                }

                                x.Excluded.Empty().Warnings.Absent("ConstraintName*");
                            }
                        );
                    }
                });

            if (!reversed && !planOnly)
            {
                row = row.OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");

                        foreach (var dialect in AllDialects)
                        {
                            e.For(
                                dialect,
                                x =>
                                {
                                    if (colliding.Contains(dialect))
                                    {
                                        // 外した項目が差分に残る（差分の行は項目の後ろに制約の名前と列が付く）
                                        x.AfterDiff.Contains(
                                            excluded.EndsWith('*') ? excluded : $"{excluded} *"
                                        );
                                        return;
                                    }

                                    x.AfterDiff.Empty();
                                }
                            );
                        }
                    })
                );
            }

            yield return row.Tagged(DiagramConstraintNameTag);
        }
    }

    /// <summary>
    /// 名前の重なりでは先に残す側の外部キー（dn_a）を、別の規則がどうせ外す行。先回りがその外部キーを候補に数えないので、残せる外部キー（dn_b）を
    /// 重なりで外さない（先回りの規則の表から規則を落とすと、相手のいない dn_b を外す）
    /// </summary>
    /// <param name="shape">行の Id の後ろ</param>
    /// <param name="description">行の説明</param>
    /// <param name="live">DB 側の図</param>
    /// <param name="target">目標の図</param>
    /// <param name="warning">dn_a の外部キーを外す規則の警告（SQL Server・MySQL。Oracle は外さないので、dn_b が重なりで外れる）</param>
    private static ScenarioRow<SyncPlanExpectationInput> DoomedForeignKeyRow(
        string shape,
        string description,
        Action<DiagramNameSchema> live,
        Action<DiagramNameSchema> target,
        string warning
    ) =>
        Row(
                $"plan-diagram-constraint-name-{shape}",
                $"計画が作る制約どうしの名前: {description}",
                AllDialects
            )
            .LiveWith(w => live(new DiagramNameSchema(w.Live, w.Capability)))
            .TargetWith(w => target(new DiagramNameSchema(w.Target, w.Capability)))
            .Select(X.SelectSelectable)
            .Expect(e =>
            {
                foreach (var dialect in new[] { DialectNames.SqlServer, DialectNames.MySql })
                {
                    e.For(
                        dialect,
                        x =>
                            x.Excluded.Exact("AddForeignKey dn_a*")
                                .Items.Single("AddForeignKey > * dn_b*")
                                .Warnings.Single(warning)
                                .Warnings.Absent("ConstraintName*")
                    );
                }

                e.For(
                    DialectNames.Oracle,
                    x =>
                        x.Excluded.Exact("AddForeignKey dn_b*")
                            .Warnings.Single("ConstraintNameCollision(dn_b): dn_n (dn_a)")
                );

                foreach (var dialect in new[] { DialectNames.PostgreSql, DialectNames.Sqlite })
                {
                    e.For(dialect, x => x.Excluded.Empty().Warnings.Absent("ConstraintName*"));
                }
            })
            .Tagged(DiagramConstraintNameTag);

    /// <summary>
    /// どちらも先回りに残らない組の行（SQL Server）：主キーの無い dn_a の NULL 許容の列 v へ主キー（既定名 PK_dn_a）を付け、v から dn_p への
    /// 外部キー PK_dn_a を SET NULL へ作り直す。主キーを付けると v が NOT NULL になって外部キーを作れず、外部キーが外れると DB に残る名前が主キーの
    /// 変更を外す。どの行でも外部キーは計画に残る。v を NOT NULL にする列の変更は選ばない（選ぶと、主キーの変更が無くても外部キーを作れない）
    /// </summary>
    /// <param name="shape">行の Id の後ろ</param>
    /// <param name="description">行の説明の後ろ</param>
    /// <param name="live">DB 側の図に足すもの</param>
    /// <param name="target">目標の図に足すもの</param>
    /// <param name="excluded">外す項目（外した順）</param>
    /// <param name="warnings">外した項目の名指し</param>
    private static ScenarioRow<SyncPlanExpectationInput> RevivedForeignKeyRow(
        string shape,
        string description,
        Action<DiagramNameSchema> live,
        Action<DiagramNameSchema> target,
        string[] excluded,
        string[] warnings
    ) =>
        Row(
                $"plan-diagram-constraint-name-{shape}",
                $"計画が作る制約どうしの名前: 主キーの無い表へ PK_dn_a の主キーを付ける変更と、PK_dn_a の名前を保つ外部キーの SET NULL への作り直し。{description}",
                [DialectNames.SqlServer]
            )
            .LiveWith(w =>
                live(
                    new DiagramNameSchema(w.Live, w.Capability)
                        .Table("dn_p")
                        .NullableV("dn_a")
                        .Fk("dn_a", "PK_dn_a", "v", "dn_p")
                )
            )
            .TargetWith(w =>
                target(
                    new DiagramNameSchema(w.Target, w.Capability)
                        .Table("dn_p")
                        .KeyOnV("dn_a")
                        .SetNullFk("dn_a", "PK_dn_a", "v", "dn_p")
                )
            )
            .Select(SelectWithoutColumnChanges)
            .Expect(e =>
                e.For(
                    DialectNames.SqlServer,
                    x =>
                        x.Excluded.Exact(excluded)
                            .Warnings.Exact(warnings)
                            .Items.Single("AddForeignKey > * fk=PK_dn_a *")
                )
            )
            .Tagged(RevivedForeignKeyTag);

    /// <summary>列の変更のほかの、選べる項目を全部選ぶ</summary>
    private static void SelectWithoutColumnChanges(IReadOnlyList<SchemaDiffItem> items)
    {
        foreach (var item in items)
        {
            item.IsSelected = item.IsSelectable && item.Kind != SchemaDiffKind.AlterColumn;
        }
    }

    /// <summary>計画が作る制約どうしの行の図の組み立て（どの表も整数の列 id・v・w を持ち、主キーは id）</summary>
    private sealed class DiagramNameSchema(ExpectationSchema schema, string dialect)
    {
        private readonly string _type = X.IntType(dialect);

        /// <summary>重なりに関わらない表（DB 側の図を空にしない）</summary>
        public DiagramNameSchema Spare() => Table("dn_spare");

        /// <summary>主キー id の表</summary>
        public DiagramNameSchema Table(string table)
        {
            schema.Table(table, S.Pk("id", _type), S.NotNull("v", _type), S.NotNull("w", _type));
            return this;
        }

        /// <summary>主キーの無い表</summary>
        public DiagramNameSchema Keyless(string table)
        {
            schema.Table(
                table,
                S.NotNull("id", _type),
                S.NotNull("v", _type),
                S.NotNull("w", _type)
            );
            return this;
        }

        /// <summary>主キーが無く、v が NULL 許容の表</summary>
        public DiagramNameSchema NullableV(string table)
        {
            schema.Table(
                table,
                S.NotNull("id", _type),
                S.Nullable("v", _type),
                S.NotNull("w", _type)
            );
            return this;
        }

        /// <summary>主キー v の表</summary>
        public DiagramNameSchema KeyOnV(string table)
        {
            schema.Table(table, S.NotNull("id", _type), S.Pk("v", _type), S.NotNull("w", _type));
            return this;
        }

        /// <summary>主キーが id・v の 2 列の表（<paramref name="wide"/> なら主キーの列を 8 バイトの整数にする）</summary>
        public DiagramNameSchema PairKey(string table, bool wide = false)
        {
            var type = wide ? X.BigIntType(dialect) : _type;
            schema.Table(table, S.Pk("id", type), S.Pk("v", type), S.NotNull("w", _type));
            return this;
        }

        /// <summary>主キーの名前が既定名でない表</summary>
        public DiagramNameSchema AliasedKey(string table, string name)
        {
            schema.PrimaryKeyNames[table] = name;
            return Table(table);
        }

        /// <summary>主キー id を 8 バイトの整数にした表</summary>
        public DiagramNameSchema WideKey(string table)
        {
            schema.Table(
                table,
                S.Pk("id", X.BigIntType(dialect)),
                S.NotNull("v", _type),
                S.NotNull("w", _type)
            );
            return this;
        }

        /// <summary>一意制約</summary>
        public DiagramNameSchema Unique(string table, string name, params string[] columns)
        {
            schema.Unique(table, name, columns);
            return this;
        }

        /// <summary>外部キー（参照先の主キー id。省けば自分の表）</summary>
        public DiagramNameSchema Fk(string child, string name, string column, string? parent = null)
        {
            schema.Fk(parent ?? child, child, name, ("id", column));
            return this;
        }

        /// <summary>ON DELETE SET NULL の外部キー（参照先の主キー id。省けば自分の表）</summary>
        public DiagramNameSchema SetNullFk(
            string child,
            string name,
            string column,
            string? parent = null
        )
        {
            schema.Fk(
                parent ?? child,
                child,
                name,
                QuickER.Model.ForeignKeyReferentialAction.SetNull,
                ("id", column)
            );
            return this;
        }

        /// <summary>主キーが id・v の 2 列の表（<see cref="PairKey"/>）への 2 列の外部キー</summary>
        public DiagramNameSchema PairFk(
            string child,
            string name,
            string first,
            string second,
            string parent
        )
        {
            schema.Fk(parent, child, name, ("id", first), ("v", second));
            return this;
        }
    }
}
