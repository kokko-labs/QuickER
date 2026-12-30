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
/// 項目が必ず断られると名指しし、重ならない方言は DB が両方を受ける
/// </summary>
/// <remarks>
/// <para>
/// どの行も、図の表・一意制約・外部キーの並びを逆にした行（<c>-reversed</c>。計画の段だけ）と組にする。同じ段どうしの重なりでは、名指しする側が
/// 図の並びで決まる（どちらを名指ししても、相手の表と名前が出る）。
/// </para>
/// <para>
/// 名前を保った作り直しと、その名前を使う項目の組では、作り直しが断られる。古い側を残す方言（Oracle）では、その名前が空かないので相手も断られる。
/// 外部キーの名前の変更は、古い名前の削除と新しい名前の追加の 2 項目になる（一意制約の名前だけの違いは差分にしない）。追加が断られると、DDL が
/// 暗黙コミットされる方言では、選んだ削除だけが流れて止まる（外れたままの制約の一覧に出て、戻せる）。
/// </para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>計画が作る制約どうしの名前の重なりの行の札</summary>
    private static RowTag DiagramConstraintNameTag => RowTag.Ledger("e16-diagram-names");

    /// <summary>主キーの変更と外部キーの作り直しの名前が重なる行の札（SQL Server だけに流す）</summary>
    private static RowTag KeyAndRebuiltForeignKeyTag =>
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
                        ["AddTable dn_b: NameHeld dn_n (dn_a.dn_n)"],
                        reversedRefused: ["AddTable dn_a: NameHeld dn_n (dn_b.dn_n)"]
                    ),
                    DiagramNameRows(
                        "new-table-and-unique",
                        "DB の表 dn_a に足す一意制約 dn_n と、足す表 dn_b の一意制約 dn_n（表の名前の順は dn_a が先でも、先に流れる表の追加を受ける）",
                        s => s.Table("dn_a"),
                        s =>
                        {
                            s.Table("dn_a").Unique("dn_a", "dn_n", "v");
                            s.Table("dn_b").Unique("dn_b", "dn_n", "v");
                        },
                        KeyNameSchemaScopedDialects,
                        ["AddUniqueConstraint dn_a*: NameHeld dn_n (dn_b.dn_n)"]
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
                        ["AddForeignKey dn_a*: NameHeld dn_n (dn_b.dn_n)"]
                    ),
                    // ---- 主キーの付与 × 一意制約・外部キー（主キーが先に流れる） ----
                    DiagramNameRows(
                        "primary-key-and-unique",
                        "主キーの無い dn_b に付ける既定の主キー名 PK_dn_b と、dn_a に足す一意制約 PK_dn_b",
                        s => s.Table("dn_a").Keyless("dn_b"),
                        s => s.Table("dn_a").Table("dn_b").Unique("dn_a", "PK_dn_b", "v"),
                        KeyNameSchemaScopedDialects,
                        ["AddUniqueConstraint dn_a*: NameHeld PK_dn_b (dn_b.PK_dn_b)"]
                    ),
                    DiagramNameRows(
                        "primary-key-and-foreign-key",
                        "主キーの無い dn_b に付ける既定の主キー名 PK_dn_b と、dn_a に足す外部キー PK_dn_b",
                        s => s.Table("dn_a").Keyless("dn_b"),
                        s => s.Table("dn_a").Table("dn_b").Fk("dn_a", "PK_dn_b", "v"),
                        AnyNameSchemaScopedDialects,
                        ["AddForeignKey dn_a*: NameHeld PK_dn_b (dn_b.PK_dn_b)"]
                    ),
                    // ---- 一意制約 × 外部キー（MySQL は、外部キーが自分の名前の索引を作るときだけ重なる） ----
                    DiagramNameRows(
                        "unique-and-foreign-key-same-table",
                        "dn_a に足す v の一意制約 dn_n と w の外部キー dn_n（w の索引が無いので MySQL も重なる）",
                        s => s.Table("dn_a"),
                        s => s.Table("dn_a").Unique("dn_a", "dn_n", "v").Fk("dn_a", "dn_n", "w"),
                        KeyNameSchemaScopedDialects,
                        ["AddForeignKey dn_a*: NameHeld dn_n (dn_a.dn_n)"],
                        mySqlShares: "ForeignKeySharesUniqueConstraintName(dn_a): dn_n (dn_n)",
                        mySqlRefuses: true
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
                        ["AddForeignKey dn_a*: NameHeld dn_n (dn_a.dn_n)"]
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
                        ["AddForeignKey dn_a*: NameHeld dn_n (dn_a.dn_n)"]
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
                        ["AddForeignKey dn_a*: NameHeld dn_n (dn_b.dn_n)"]
                    ),
                    // ---- 同じ段どうし（表の名前の順。同じ表では列の並びの順） ----
                    DiagramNameRows(
                        "uniques-same-table",
                        "dn_a に足す v と w の一意制約 dn_n",
                        s => s.Table("dn_a"),
                        s =>
                            s.Table("dn_a").Unique("dn_a", "dn_n", "v").Unique("dn_a", "dn_n", "w"),
                        NamedConstraintDialects,
                        ["AddUniqueConstraint dn_a*: NameHeld dn_n (dn_a.dn_n)"]
                    ),
                    DiagramNameRows(
                        "uniques-same-table-differing-only-in-case",
                        "dn_a に足す v の一意制約 DN_N と w の一意制約 dn_n（PostgreSQL・Oracle は別の名前として持つ）",
                        s => s.Table("dn_a"),
                        s =>
                            s.Table("dn_a").Unique("dn_a", "DN_N", "v").Unique("dn_a", "dn_n", "w"),
                        [DialectNames.SqlServer, DialectNames.MySql],
                        ["AddUniqueConstraint dn_a*: NameHeld dn_n (dn_a.DN_N)"],
                        reversedRefused: ["AddUniqueConstraint dn_a*: NameHeld DN_N (dn_a.dn_n)"]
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
                        ["AddUniqueConstraint dn_b*: NameHeld dn_n (dn_a.dn_n)"],
                        reversedRefused: ["AddUniqueConstraint dn_a*: NameHeld dn_n (dn_b.dn_n)"]
                    ),
                    DiagramNameRows(
                        "foreign-keys-same-table",
                        "dn_a に足す v と w の外部キー dn_n",
                        s => s.Table("dn_a"),
                        s => s.Table("dn_a").Fk("dn_a", "dn_n", "v").Fk("dn_a", "dn_n", "w"),
                        NamedConstraintDialects,
                        ["AddForeignKey dn_a.w*: NameHeld dn_n (dn_a.dn_n)"],
                        reversedRefused: ["AddForeignKey dn_a.v*: NameHeld dn_n (dn_a.dn_n)"]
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
                        ["AddForeignKey dn_b*: NameHeld dn_n (dn_a.dn_n)"],
                        reversedRefused: ["AddForeignKey dn_a*: NameHeld dn_n (dn_b.dn_n)"]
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
                        ["AddTable dn_a: NameHeld PK_dn_a (dn_a.PK_dn_a)"]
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
                        ["AddTable dn_a: NameHeld dn_n (dn_a.dn_n)"]
                    ),
                    DiagramNameRows(
                        "new-table-own-uniques-and-other-new-table",
                        "足す表 dn_a の v と w の一意制約 dn_n と、足す表 dn_b の一意制約 dn_n（自分の中で重なる dn_a と、dn_a の後に足す dn_b の両方が断られる。dn_b を先に足せば、dn_a の 2 本がどちらも dn_b と重なる。MySQL の一意制約の名前は表の中だけ）",
                        s => s.Spare(),
                        s =>
                        {
                            s.Spare();
                            s.Table("dn_a").Unique("dn_a", "dn_n", "v").Unique("dn_a", "dn_n", "w");
                            s.Table("dn_b").Unique("dn_b", "dn_n", "v");
                        },
                        NamedConstraintDialects,
                        [
                            "AddTable dn_a: NameHeld dn_n (dn_a.dn_n)",
                            "AddTable dn_b: NameHeld dn_n (dn_a.dn_n)",
                        ],
                        reversedRefused:
                        [
                            "AddTable dn_a: NameHeld dn_n (dn_b.dn_n)",
                            "AddTable dn_a: NameHeld dn_n (dn_b.dn_n)",
                        ],
                        reversedRefusedIn: (
                            DialectNames.MySql,
                            ["AddTable dn_a: NameHeld dn_n (dn_a.dn_n)"]
                        ),
                        refusedIn: (
                            DialectNames.MySql,
                            ["AddTable dn_a: NameHeld dn_n (dn_a.dn_n)"]
                        )
                    ),
                    // ---- 主キーを付け直させる列の変更（SQL Server だけが、今の名前で付け直す。最後の形は DDL が図を断るので実 DB へ流せない） ----
                    DiagramNameRows(
                        "re-added-primary-key-and-new-table",
                        "主キーの別名を持つ dn_a の主キーの列の型を変え（SQL Server は dn_old のまま付け直す）、既定の主キー名が PK_dn_a の表 dn a を足す",
                        s => s.AliasedKey("dn_a", "dn_old"),
                        s => s.WideKey("dn_a").Table("dn a"),
                        [],
                        []
                    ),
                    DiagramNameRows(
                        "re-added-primary-key-of-two-columns",
                        "主キー (id, v) の 2 列の型を変える（SQL Server は主キーを 1 回だけ付け直すので、2 つの列の変更は重ならない）",
                        s => s.PairKey("dn_a"),
                        s => s.PairKey("dn_a", wide: true),
                        [],
                        []
                    ),
                    DiagramNameRows(
                        "re-added-primary-keys",
                        "主キーの別名を持つ dn a と dn_a の主キーの列の型を変える（既定の主キー名は同じ。SQL Server はどちらも別名のまま付け直す）",
                        s => s.AliasedKey("dn a", "dn_old_1").AliasedKey("dn_a", "dn_old_2"),
                        s => s.WideKey("dn a").WideKey("dn_a"),
                        [],
                        [],
                        planOnly: true
                    ),
                    // ---- 名前を保った作り直し（Oracle は断られる作り直しの古い側を残すので、相手も断られる） ----
                    DiagramNameRows(
                        "rebuilt-unique-and-new-table",
                        "名前 dn_n のまま列を変える dn_a の一意制約と、足す表 dn_b の一意制約 dn_n（先に流れる表の追加が名前を取り、作り直しが断られる）",
                        s => s.Table("dn_a").Unique("dn_a", "dn_n", "v"),
                        s =>
                        {
                            s.Table("dn_a").Unique("dn_a", "dn_n", "w");
                            s.Table("dn_b").Unique("dn_b", "dn_n", "v");
                        },
                        KeyNameSchemaScopedDialects,
                        ["AlterUniqueConstraint dn_a*: NameHeld dn_n (dn_b.dn_n)"],
                        refusedIn: (
                            DialectNames.Oracle,
                            [
                                "AlterUniqueConstraint dn_a*: NameHeld dn_n (dn_b.dn_n)",
                                "AddTable dn_b: NameHeld dn_n (dn_a.dn_n)",
                            ]
                        )
                    ),
                    DiagramNameRows(
                        "rebuilt-foreign-key-and-new-table",
                        "名前 dn_n のまま列を変える dn_a の外部キーと、足す表 dn_b の一意制約 dn_n（先に流れる表の追加が名前を取り、作り直しが断られる）",
                        s => s.Table("dn_a").Fk("dn_a", "dn_n", "v"),
                        s =>
                        {
                            s.Table("dn_a").Fk("dn_a", "dn_n", "w");
                            s.Table("dn_b").Unique("dn_b", "dn_n", "v");
                        },
                        AnyNameSchemaScopedDialects,
                        ["AlterForeignKey dn_a*: NameHeld dn_n (dn_b.dn_n)"],
                        refusedIn: (
                            DialectNames.Oracle,
                            [
                                "AlterForeignKey dn_a*: NameHeld dn_n (dn_b.dn_n)",
                                "AddTable dn_b: NameHeld dn_n (dn_a.dn_n)",
                            ]
                        )
                    ),
                    DiagramNameRows(
                        "rebuilt-foreign-key-and-renamed-foreign-key",
                        "名前 dn_n のまま列を変える dn_b の外部キーと、dn_old から dn_n へ名前を変える dn_a の外部キー（SQL Server は図の並びの後の側、MySQL・Oracle は作り直しの古い側を残すので名前の変更の側が断られる）",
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
                        ["AddForeignKey dn_a*: NameHeld dn_n (dn_b.dn_n)"],
                        reversedRefused: ["AddForeignKey dn_a*: NameHeld dn_n (dn_b.dn_n)"],
                        refusedIn: (
                            DialectNames.SqlServer,
                            ["AlterForeignKey dn_b*: NameHeld dn_n (dn_a.dn_n)"]
                        )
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
                        []
                    ),
                    DiagramNameRows(
                        "renamed-foreign-key-and-new-table",
                        "dn_old から dn_n へ名前を変える dn_a の外部キーと、足す表 dn_b の一意制約 dn_n（外部キーの追加が断られる。DDL が暗黙コミットされる Oracle では、選んだ dn_old の削除だけが流れて止まる）",
                        s => s.Table("dn_a").Fk("dn_a", "dn_old", "v"),
                        s =>
                        {
                            s.Table("dn_a").Fk("dn_a", "dn_n", "v");
                            s.Table("dn_b").Unique("dn_b", "dn_n", "v");
                        },
                        AnyNameSchemaScopedDialects,
                        ["AddForeignKey dn_a*: NameHeld dn_n (dn_b.dn_n)"],
                        lost: "fk dn_a dn_old *"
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
                        KeyNameSchemaScopedDialects,
                        ["AddForeignKey dn_a*dn_n*: NameHeld dn_n (dn_a.dn_n)"],
                        mySqlShares: "ForeignKeySharesUniqueConstraintName(dn_a): dn_n (dn_n)",
                        mySqlRefuses: true
                    ),
                    // ---- 列がより多い別の外部キーの索引だけが支える形（MySQL は付ける順で答えが変わるので、断られることがあると知らせる） ----
                    DiagramNameRows(
                        "unique-and-foreign-key-on-index-of-longer-foreign-key",
                        "dn_a に足す v の一意制約 dn_n と w の外部キー dn_n の前に、w・v の外部キー dn_first を足す（MySQL は dn_first の索引が先にあれば受ける）",
                        s => s.Table("dn_a").Table("dn_b").PairKey("dn_c"),
                        s =>
                            s.Table("dn_a")
                                .Table("dn_b")
                                .PairKey("dn_c")
                                .Unique("dn_a", "dn_n", "v")
                                .PairFk("dn_a", "dn_first", "w", "v", "dn_c")
                                .Fk("dn_a", "dn_n", "w", "dn_b"),
                        KeyNameSchemaScopedDialects,
                        ["AddForeignKey dn_a*dn_n*: NameHeld dn_n (dn_a.dn_n)"],
                        mySqlShares: "ForeignKeySharesUniqueConstraintName(dn_a): dn_n (dn_n)",
                        planOnly: true
                    ),
                    // ---- 先に流れる側の外部キーも、別の理由で断られる形（両方を名指しする） ----
                    [
                        DoomedForeignKeyRow(
                            "set-null-foreign-key-and-foreign-key",
                            "dn_a の NOT NULL の列 v に足す SET NULL の外部キー dn_n と、dn_b に足す外部キー dn_n（SQL Server・MySQL は dn_a の外部キーも作れない）",
                            s => s.Table("dn_a").Table("dn_b"),
                            s =>
                                s.Table("dn_a")
                                    .Table("dn_b")
                                    .SetNullFk("dn_a", "dn_n", "v")
                                    .Fk("dn_b", "dn_n", "v"),
                            "ChildColumnNotNullable dn_n (dn_a.v *)"
                        ),
                        DoomedForeignKeyRow(
                            "mismatched-foreign-key-and-foreign-key",
                            "dn_a の v から 8 バイトの整数の主キーの表 dn_p へ足す外部キー dn_n と、dn_b に足す外部キー dn_n（SQL Server・MySQL は型の食い違う dn_a の外部キーも作れない）",
                            s => s.Table("dn_a").Table("dn_b").WideKey("dn_p"),
                            s =>
                                s.Table("dn_a")
                                    .Table("dn_b")
                                    .WideKey("dn_p")
                                    .Fk("dn_a", "dn_n", "v", "dn_p")
                                    .Fk("dn_b", "dn_n", "v"),
                            "TypesRefused dn_n (dn_a.v * > dn_p.id *)"
                        ),
                        KeyAndRebuiltForeignKeyRow(
                            "primary-key-and-rebuilt-foreign-key",
                            "先に流れる主キーの変更は受け、外部キーの作り直しが断られる",
                            _ => { },
                            _ => { },
                            [
                                "AlterForeignKey dn_a*: NameHeld PK_dn_a (dn_a.PK_dn_a)",
                                "AlterForeignKey dn_a*: ChildColumnNotNullable PK_dn_a (dn_a.v *)",
                            ]
                        ),
                        KeyAndRebuiltForeignKeyRow(
                            "primary-key-rebuilt-foreign-key-and-new-tables",
                            "一意制約 PK_dn_a を持つ表 dn_b・dn_c と、重ならない表 dn_d も足す。先に流れる dn_b のほかの、重なる 3 つを全部名指しする",
                            _ => { },
                            s =>
                                s.Table("dn_b")
                                    .Unique("dn_b", "PK_dn_a", "v")
                                    .Table("dn_c")
                                    .Unique("dn_c", "PK_dn_a", "v")
                                    .Table("dn_d"),
                            [
                                "AddTable dn_c: NameHeld PK_dn_a (dn_b.PK_dn_a)",
                                "AlterPrimaryKey dn_a*: NameHeld PK_dn_a (dn_b.PK_dn_a)",
                                "AlterForeignKey dn_a*: NameHeld PK_dn_a (dn_*.PK_dn_a)",
                                "AlterForeignKey dn_a*: ChildColumnNotNullable PK_dn_a (dn_a.v *)",
                            ]
                        ),
                    ],
                ]
        ).SelectMany(rows => rows);

    /// <summary>計画が作る制約どうしの名前の重なりの行 1 組（図の並びのままと、逆にしたもの）</summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="live">DB の形</param>
    /// <param name="target">図の形</param>
    /// <param name="colliding">名前が重なって DB が項目を断る方言</param>
    /// <param name="refused">重なる方言の、断られる項目と理由の全部</param>
    /// <param name="reversedRefused">図の並びを逆にした行の、断られる項目と理由（省けば同じ）</param>
    /// <param name="refusedIn">
    /// 断られる項目と理由がほかの方言と違う方言（<paramref name="reversedRefused"/> が無ければ、図の並びを逆にした行も同じ）
    /// </param>
    /// <param name="reversedRefusedIn">図の並びを逆にした行だけの、断られる項目と理由がほかの方言と違う方言</param>
    /// <param name="planOnly">計画の段だけで流すか</param>
    /// <param name="mySqlShares">MySQL が、断られることがあると知らせる警告（同じ表の外部キーと一意制約の重なりのほかは <c>null</c>）</param>
    /// <param name="mySqlRefuses"><paramref name="mySqlShares"/> の形を MySQL が実際に断るか</param>
    /// <param name="lost">DDL が暗黙コミットされる方言で、選んだ削除だけが流れて無くなる制約（無ければ <c>null</c>）</param>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> DiagramNameRows(
        string shape,
        string description,
        Action<DiagramNameSchema> live,
        Action<DiagramNameSchema> target,
        string[] colliding,
        string[] refused,
        string[]? reversedRefused = null,
        (string Dialect, string[] Refused)? refusedIn = null,
        (string Dialect, string[] Refused)? reversedRefusedIn = null,
        bool planOnly = false,
        string? mySqlShares = null,
        bool mySqlRefuses = false,
        string? lost = null
    )
    {
        foreach (var reversed in (bool[])[false, true])
        {
            var row = Row(
                    $"plan-diagram-constraint-name-{shape}{(reversed ? "-reversed" : "")}",
                    $"計画が作る制約どうしの名前: {description}{(reversed ? "。図の並びを逆にする" : "")}",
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
                                x.Excluded.Empty();

                                if (colliding.Contains(dialect))
                                {
                                    x.Refused.Unordered(RefusedOf(dialect, reversed));
                                    return;
                                }

                                x.Refused.Empty();

                                if (dialect == DialectNames.MySql && mySqlShares is not null)
                                {
                                    x.Warnings.Single(mySqlShares);
                                    return;
                                }

                                x.Warnings.Absent("ForeignKeySharesUniqueConstraintName*");
                            }
                        );
                    }
                });

            if (!reversed && !planOnly)
            {
                row = row.OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        foreach (var dialect in AllDialects)
                        {
                            e.For(dialect, x => ExpectResult(x, dialect));
                        }
                    })
                );
            }

            yield return row.Tagged(DiagramConstraintNameTag);
        }

        string[] RefusedOf(string dialect, bool reversed) =>
            reversed && reversedRefusedIn is { } only && only.Dialect == dialect ? only.Refused
            : reversed && reversedRefused is not null ? reversedRefused
            : refusedIn is { } other && other.Dialect == dialect ? other.Refused
            : refused;

        // 断られると、巻き戻る方言では何も変わらない。DDL が暗黙コミットされる方言では、名前を先に取った側だけが流れて止まることがある
        void ExpectResult(ExpectationBuilder x, string dialect)
        {
            if (
                colliding.Contains(dialect)
                && dialect is DialectNames.SqlServer or DialectNames.PostgreSql
            )
            {
                ExpectStoppedUnchanged(x);
                return;
            }

            if (colliding.Contains(dialect) || (dialect == DialectNames.MySql && mySqlRefuses))
            {
                x.Outcome.Exact("failed: *");

                if (lost is not null)
                {
                    x.Before.Single(lost).After.Absent(lost);
                }

                return;
            }

            x.Outcome.Exact("committed").AfterDiff.Empty();
        }
    }

    /// <summary>
    /// 名前が重なる 2 つの外部キーのうち、先に流れる側（dn_a）も別の理由で断られる行。先に流れる側が付いたものとみなして、後の側（dn_b）も名指しする
    /// </summary>
    /// <param name="shape">行の Id の後ろ</param>
    /// <param name="description">行の説明</param>
    /// <param name="live">DB 側の図</param>
    /// <param name="target">目標の図</param>
    /// <param name="reason">dn_a の外部キーが断られる理由（SQL Server・MySQL。Oracle は受けるので、dn_b だけが断られる）</param>
    private static ScenarioRow<SyncPlanExpectationInput> DoomedForeignKeyRow(
        string shape,
        string description,
        Action<DiagramNameSchema> live,
        Action<DiagramNameSchema> target,
        string reason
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
                            x.Excluded.Empty()
                                .Refused.Unordered(
                                    $"AddForeignKey dn_a*: {reason}",
                                    "AddForeignKey dn_b*: NameHeld dn_n (dn_a.dn_n)"
                                )
                    );
                }

                e.For(
                    DialectNames.Oracle,
                    x =>
                        x.Excluded.Empty()
                            .Refused.Exact("AddForeignKey dn_b*: NameHeld dn_n (dn_a.dn_n)")
                );

                foreach (var dialect in new[] { DialectNames.PostgreSql, DialectNames.Sqlite })
                {
                    e.For(dialect, x => x.Excluded.Empty().Refused.Empty());
                }
            })
            .Tagged(DiagramConstraintNameTag);

    /// <summary>
    /// 主キーの変更と外部キーの作り直しの名前が重なる行（SQL Server）：主キーの無い dn_a の NULL 許容の列 v へ主キー（既定名 PK_dn_a）を付け、
    /// v から dn_p への外部キー PK_dn_a を SET NULL へ作り直す。v を NOT NULL にする列の変更は選ばない
    /// </summary>
    /// <param name="shape">行の Id の後ろ</param>
    /// <param name="description">行の説明の後ろ</param>
    /// <param name="live">DB 側の図に足すもの</param>
    /// <param name="target">目標の図に足すもの</param>
    /// <param name="refused">断られる項目と理由</param>
    private static ScenarioRow<SyncPlanExpectationInput> KeyAndRebuiltForeignKeyRow(
        string shape,
        string description,
        Action<DiagramNameSchema> live,
        Action<DiagramNameSchema> target,
        string[] refused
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
            .Expect(e => e.Excluded.Empty().Refused.Contains(refused))
            .OnRealDatabase(r => r.Expect(ExpectStoppedUnchanged))
            .Tagged(KeyAndRebuiltForeignKeyTag);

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
