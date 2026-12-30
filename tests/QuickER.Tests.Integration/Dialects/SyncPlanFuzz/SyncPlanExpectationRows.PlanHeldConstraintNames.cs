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
/// 計画の段と実 DB の段の期待の行（DB にある制約と名前が重なる制約を作る同期）。名前の範囲で重なる方言はその項目が必ず断られると名指しし、
/// 重ならない方言は DB が受ける
/// </summary>
/// <remarks>
/// <para>
/// 相手は、図に入らない制約（主キー・無効化された制約・範囲の外を参照する外部キー）と、足す既定の主キー名に対しては残る一意制約・外部キー。
/// 主キーは既定名と別名の両方を置く（別名は <see cref="ExpectationSchema.PrimaryKeyNames"/>。実 DB の段は DDL の後に名前を変える）。
/// </para>
/// <para>
/// この同期が外す主キーの名前を使う表の追加は、一緒に選ぶと断られ、主キーの解除を先に流せば 2 回目の同期で足せる
/// （<see cref="HeldNameInTwoSyncsRow"/>）。
/// </para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>DB にある名前との重なりの行の札</summary>
    private static RowTag HeldConstraintNameTag => RowTag.Ledger("a1-held-names");

    /// <summary>主キー・一意制約の名前がスキーマで重なれない方言</summary>
    private static string[] KeyNameSchemaScopedDialects =>
        [DialectNames.SqlServer, DialectNames.PostgreSql, DialectNames.Oracle];

    /// <summary>種類に依らず制約の名前がスキーマで重なれない方言</summary>
    private static string[] AnyNameSchemaScopedDialects =>
        [DialectNames.SqlServer, DialectNames.Oracle];

    /// <summary>DB にある名前との重なりの行（足す制約の種類 × 相手の種類 × 相手が残るか）</summary>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > PlanHeldConstraintNameRows() =>
        [
            // ---- 足す表の既定の主キー名 × DB の主キー ----
            HeldNameRow(
                "new-table-like-unchanged-default-pk",
                "変えない表 hn_x の主キー PK_hn_x と、足す表 hn x の既定の主キー名が同じ",
                (s, type) => HeldNameTable(s, type, "hn_x"),
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_x");
                    HeldNameTable(s, type, "hn x");
                },
                KeyNameSchemaScopedDialects,
                "AddTable hn x*",
                "NameHeld PK_hn_x (hn_x.PK_hn_x)"
            ),
            HeldNameRow(
                "new-table-like-unchanged-aliased-pk",
                "変えない表 hn_a の主キーの別名 PK_hn_new と、足す表 hn_new の既定の主キー名が同じ",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    s.PrimaryKeyNames["hn_a"] = "PK_hn_new";
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_new");
                },
                KeyNameSchemaScopedDialects,
                "AddTable hn_new*",
                "NameHeld PK_hn_new (hn_a.PK_hn_new)"
            ),
            HeldNameRow(
                "new-table-like-dropped-default-pk",
                "この同期が外す hn_x の主キー PK_hn_x と、足す表 hn x の既定の主キー名が同じ（表の追加のほうが先に流れる）",
                (s, type) => HeldNameTable(s, type, "hn_x"),
                (s, type) =>
                {
                    HeldNameKeylessTable(s, type, "hn_x");
                    HeldNameTable(s, type, "hn x");
                },
                KeyNameSchemaScopedDialects,
                "AddTable hn x*",
                "NameHeld PK_hn_x (hn_x.PK_hn_x)",
                selectAll: true,
                hold: "NameFreedAfterSync PK_hn_x (hn_x.PK_hn_x)"
            ),
            HeldNameInTwoSyncsRow(
                "new-table-like-dropped-default-pk",
                "hn_x の主キー PK_hn_x の解除だけを先に流し、既定の主キー名が同じ表 hn x の追加を次の同期で流す",
                (s, type) => HeldNameTable(s, type, "hn_x"),
                (s, type) =>
                {
                    HeldNameKeylessTable(s, type, "hn_x");
                    HeldNameTable(s, type, "hn x");
                },
                "AddTable hn x*"
            ),
            HeldNameRow(
                "new-table-like-dropped-aliased-pk",
                "この同期が外す hn_a の主キーの別名 PK_hn_new と、足す表 hn_new の既定の主キー名が同じ",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    s.PrimaryKeyNames["hn_a"] = "PK_hn_new";
                },
                (s, type) =>
                {
                    HeldNameKeylessTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_new");
                },
                KeyNameSchemaScopedDialects,
                "AddTable hn_new*",
                "NameHeld PK_hn_new (hn_a.PK_hn_new)",
                selectAll: true,
                hold: "NameFreedAfterSync PK_hn_new (hn_a.PK_hn_new)"
            ),
            HeldNameInTwoSyncsRow(
                "new-table-like-dropped-aliased-pk",
                "hn_a の主キー（別名 PK_hn_new）の解除だけを先に流し、既定の主キー名が同じ表 hn_new の追加を次の同期で流す",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    s.PrimaryKeyNames["hn_a"] = "PK_hn_new";
                },
                (s, type) =>
                {
                    HeldNameKeylessTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_new");
                },
                "AddTable hn_new*"
            ),
            HeldNameRow(
                "new-table-like-pk-whose-drop-is-unselected",
                "主キーの解除を選ばない（既定の選び方）ので hn_x の主キー PK_hn_x が残り、足す表 hn x の既定の主キー名と同じ",
                (s, type) => HeldNameTable(s, type, "hn_x"),
                (s, type) =>
                {
                    HeldNameKeylessTable(s, type, "hn_x");
                    HeldNameTable(s, type, "hn x");
                },
                KeyNameSchemaScopedDialects,
                "AddTable hn x*",
                "NameHeld PK_hn_x (hn_x.PK_hn_x)",
                remainsElsewhere: ["AlterPrimaryKey hn_x*"],
                hold: "NameFreedAfterSync PK_hn_x (hn_x.PK_hn_x)"
            ),
            HeldNameRow(
                "new-table-like-moved-aliased-pk",
                "この同期が列を替える hn_a の主キーの別名 PK_hn_new と、足す表 hn_new の既定の主キー名が同じ（付け直した主キーも PK_hn_new なので、反映の後も空かない）",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    s.PrimaryKeyNames["hn_a"] = "PK_hn_new";
                },
                (s, type) =>
                {
                    HeldNameMovedKeyTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_new");
                },
                KeyNameSchemaScopedDialects,
                "AddTable hn_new*",
                "NameHeld PK_hn_new (hn_a.PK_hn_new)",
                selectAll: true,
                alsoRefused: "AlterPrimaryKey hn_a*: NameHeld PK_hn_new (hn_new.PK_hn_new)"
            ),
            HeldNameRow(
                "new-table-like-moved-default-pk",
                "この同期が列を替える hn_x の主キー PK_hn_x と、足す表 hn x の既定の主キー名が同じ（付け直した主キーも PK_hn_x なので、反映の後も空かない）",
                (s, type) => HeldNameTable(s, type, "hn_x"),
                (s, type) =>
                {
                    HeldNameMovedKeyTable(s, type, "hn_x");
                    HeldNameTable(s, type, "hn x");
                },
                KeyNameSchemaScopedDialects,
                "AddTable hn x*",
                "NameHeld PK_hn_x (hn_x.PK_hn_x)",
                selectAll: true,
                alsoRefused: "AlterPrimaryKey hn_x*: NameHeld PK_hn_x (hn x.PK_hn_x)"
            ),
            HeldNameRow(
                "new-table-like-pk-of-kept-table",
                "表 hn_x の削除を選ばない（既定の選び方）ので主キー PK_hn_x が残り、足す表 hn x の既定の主キー名と同じ",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_x");
                    HeldNameTable(s, type, "hn_spare");
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn x");
                    HeldNameTable(s, type, "hn_spare");
                },
                KeyNameSchemaScopedDialects,
                "AddTable hn x*",
                "NameHeld PK_hn_x (hn_x.PK_hn_x)",
                remainsElsewhere: ["DropTable hn_x*"]
            ),
            HeldNameRow(
                "new-table-like-pk-of-dropped-table",
                "表 hn_x の削除も選ぶ（表の追加より先に消える）ので、足す表 hn x の既定の主キー名は空いている",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_x");
                    HeldNameTable(s, type, "hn_spare");
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn x");
                    HeldNameTable(s, type, "hn_spare");
                },
                [],
                selectAll: true
            ),
            // ---- 主キーの変更が付ける既定の主キー名 × DB の主キー ----
            HeldNameRow(
                "added-pk-like-unchanged-pk-of-other-table",
                "変えない表 hn_a の主キーの別名 PK_hn_k と、主キーを付ける表 hn_k の既定の主キー名が同じ",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameKeylessTable(s, type, "hn_k");
                    s.PrimaryKeyNames["hn_a"] = "PK_hn_k";
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_k");
                },
                KeyNameSchemaScopedDialects,
                "AlterPrimaryKey hn_k*",
                "NameHeld PK_hn_k (hn_a.PK_hn_k)",
                selectAll: true
            ),
            HeldNameRow(
                "moved-pk-like-unchanged-pk-of-other-table",
                "変えない表 hn_a の主キーの別名 PK_hn_k と、主キーの列を替える表 hn_k の既定の主キー名が同じ（hn_k の主キーは今の名前 PK_hn_other のまま付け直すので重ならない）",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_k");
                    s.PrimaryKeyNames["hn_k"] = "PK_hn_other";
                    s.PrimaryKeyNames["hn_a"] = "PK_hn_k";
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameMovedKeyTable(s, type, "hn_k");
                },
                [],
                selectAll: true
            ),
            HeldNameRow(
                "added-pk-like-dropped-pk-of-other-table",
                "この同期が外す hn_a の主キーの別名 PK_hn_k と、主キーを付ける表 hn_k の既定の主キー名が同じ（外す文が全部の付ける文より先に流れる）",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameKeylessTable(s, type, "hn_k");
                    s.PrimaryKeyNames["hn_a"] = "PK_hn_k";
                },
                (s, type) =>
                {
                    HeldNameKeylessTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_k");
                },
                [],
                selectAll: true
            ),
            HeldNameRow(
                "moved-pk-keeps-its-own-default-name",
                "主キーの列を替える表 hn_k の今の主キーが既定名 PK_hn_k（自分の主キーは外してから付け直すので重ならない）",
                (s, type) => HeldNameTable(s, type, "hn_k"),
                (s, type) => HeldNameMovedKeyTable(s, type, "hn_k"),
                [],
                selectAll: true
            ),
            // ---- 足す既定の主キー名 × 残る一意制約・外部キー ----
            HeldNameRow(
                "new-table-pk-like-remaining-unique",
                "残る一意制約 PK_hn_new（表 hn_a）と、足す表 hn_new の既定の主キー名が同じ",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    s.Unique("hn_a", "PK_hn_new", "v");
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    s.Unique("hn_a", "PK_hn_new", "v");
                    HeldNameTable(s, type, "hn_new");
                },
                KeyNameSchemaScopedDialects,
                "AddTable hn_new*",
                "NameHeld PK_hn_new (hn_a.PK_hn_new)"
            ),
            HeldNameRow(
                "new-table-pk-like-dropped-unique",
                "この同期が外す一意制約 PK_hn_new（表 hn_a）と、足す表 hn_new の既定の主キー名が同じ（一意制約は表の追加より先に外れる）",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    s.Unique("hn_a", "PK_hn_new", "v");
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_new");
                },
                [],
                selectAll: true
            ),
            HeldNameRow(
                "added-pk-like-remaining-unique-of-same-table",
                "同じ表 hn_k に残る一意制約 PK_hn_k と、付ける主キーの既定の名前が同じ（MySQL の主キーの名前はいつも PRIMARY なので重ならない）",
                (s, type) =>
                {
                    HeldNameKeylessTable(s, type, "hn_k");
                    s.Unique("hn_k", "PK_hn_k", "v");
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_k");
                    s.Unique("hn_k", "PK_hn_k", "v");
                },
                KeyNameSchemaScopedDialects,
                "AlterPrimaryKey hn_k*",
                "NameHeld PK_hn_k (hn_k.PK_hn_k)",
                selectAll: true
            ),
            HeldNameRow(
                "new-table-pk-like-remaining-fk",
                "残る外部キー PK_hn_new（子の表 hn_a）と、足す表 hn_new の既定の主キー名が同じ（PostgreSQL の外部キーの名前は表の中だけ）",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_p");
                    HeldNameTable(s, type, "hn_a");
                    s.Fk("hn_p", "hn_a", "PK_hn_new", ("id", "v"));
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_p");
                    HeldNameTable(s, type, "hn_a");
                    s.Fk("hn_p", "hn_a", "PK_hn_new", ("id", "v"));
                    HeldNameTable(s, type, "hn_new");
                },
                AnyNameSchemaScopedDialects,
                "AddTable hn_new*",
                "NameHeld PK_hn_new (hn_a.PK_hn_new)"
            ),
            // ---- 足す一意制約・外部キー × DB の主キー ----
            HeldNameRow(
                "unique-like-unchanged-pk-of-same-table",
                "同じ表 hn_a の変えない主キー PK_hn_a と同じ名前の一意制約を足す",
                (s, type) => HeldNameTable(s, type, "hn_a"),
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    s.Unique("hn_a", "PK_hn_a", "v");
                },
                KeyNameSchemaScopedDialects,
                "AddUniqueConstraint hn_a*",
                "NameHeld PK_hn_a (hn_a.PK_hn_a)"
            ),
            HeldNameRow(
                "unique-like-unchanged-pk-of-other-table",
                "別の表 hn_a の変えない主キー PK_hn_a と同じ名前の一意制約を hn_b に足す",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_b");
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_b");
                    s.Unique("hn_b", "PK_hn_a", "v");
                },
                KeyNameSchemaScopedDialects,
                "AddUniqueConstraint hn_b*",
                "NameHeld PK_hn_a (hn_a.PK_hn_a)"
            ),
            HeldNameRow(
                "new-table-unique-like-unchanged-pk",
                "変えない表 hn_a の主キー PK_hn_a と同じ名前の一意制約を持つ表 hn_new を足す",
                (s, type) => HeldNameTable(s, type, "hn_a"),
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_new");
                    s.Unique("hn_new", "PK_hn_a", "v");
                },
                KeyNameSchemaScopedDialects,
                "AddTable hn_new*",
                "NameHeld PK_hn_a (hn_a.PK_hn_a)"
            ),
            HeldNameRow(
                "renamed-unique-like-unchanged-pk",
                "一意制約 uq_hn_b (id, v) を、別の表 hn_a の変えない主キーの名前 PK_hn_a と逆の並び (v, id) へ変える（作り直しが断られ、今の一意制約が残る）",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_b");
                    s.Unique("hn_b", "uq_hn_b", "id", "v");
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_b");
                    s.Unique("hn_b", "PK_hn_a", "v", "id");
                },
                KeyNameSchemaScopedDialects,
                "AlterUniqueConstraint hn_b*",
                "NameHeld PK_hn_a (hn_a.PK_hn_a)",
                selectAll: true
            ),
            HeldNameRow(
                "unique-like-dropped-pk",
                "この同期が外す主キー PK_hn_a と同じ名前の一意制約を別の表 hn_b に足す（主キーを外す文が先に流れる）",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_b");
                },
                (s, type) =>
                {
                    HeldNameKeylessTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_b");
                    s.Unique("hn_b", "PK_hn_a", "v");
                },
                [],
                selectAll: true
            ),
            HeldNameRow(
                "fk-like-unchanged-pk-of-same-table",
                "同じ表 hn_a の変えない主キー PK_hn_a と同じ名前の外部キーを足す",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_p");
                    HeldNameTable(s, type, "hn_a");
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_p");
                    HeldNameTable(s, type, "hn_a");
                    s.Fk("hn_p", "hn_a", "PK_hn_a", ("id", "v"));
                },
                KeyNameSchemaScopedDialects,
                "AddForeignKey *",
                "NameHeld PK_hn_a (hn_a.PK_hn_a)"
            ),
            HeldNameRow(
                "fk-like-unchanged-pk-of-other-table",
                "親の表 hn_p の変えない主キー PK_hn_p と同じ名前の外部キーを子の表 hn_a に足す（PostgreSQL の外部キーの名前は表の中だけ）",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_p");
                    HeldNameTable(s, type, "hn_a");
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_p");
                    HeldNameTable(s, type, "hn_a");
                    s.Fk("hn_p", "hn_a", "PK_hn_p", ("id", "v"));
                },
                AnyNameSchemaScopedDialects,
                "AddForeignKey *",
                "NameHeld PK_hn_p (hn_p.PK_hn_p)"
            ),
            // ---- 大文字小文字だけ違う名前（重なるかは方言の宣言が決める） ----
            HeldNameRow(
                "new-table-like-unchanged-pk-in-other-case",
                "変えない表 hn_a の主キーの別名 pk_HN_new と、足す表 hn_new の既定の主キー名 PK_hn_new が大文字小文字だけ違う（PostgreSQL・Oracle は別の名前）",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    s.PrimaryKeyNames["hn_a"] = "pk_HN_new";
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_new");
                },
                [DialectNames.SqlServer],
                "AddTable hn_new*",
                "NameHeld PK_hn_new (hn_a.pk_HN_new)"
            ),
            // ---- 取込が図へ入れない制約（無効化された制約・取り込まない表や DB に無い表を参照する外部キー） ----
            HeldNameRow(
                "new-table-like-disabled-pk",
                "hn_a の無効化された主キー PK_hn_new（図では主キーの無い表）と、足す表 hn_new の既定の主キー名が同じ",
                (s, type) =>
                {
                    HeldNameKeylessTable(s, type, "hn_a");
                    s.ExcludedConstraints.Add(
                        new SchemaImportWarning(
                            SchemaImportWarningKind.DisabledConstraintExcluded,
                            "hn_a",
                            "PK_hn_new",
                            "PRIMARY KEY"
                        )
                    );
                },
                (s, type) =>
                {
                    HeldNameKeylessTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_new");
                },
                [DialectNames.Oracle],
                "AddTable hn_new*",
                "NameHeld PK_hn_new (hn_a.PK_hn_new)",
                dialects: [DialectNames.Oracle],
                notApplicable: OnlyOracleDisablesKeys,
                setup: r =>
                    r.Setup(
                        "ALTER TABLE \"hn_a\" ADD CONSTRAINT \"PK_hn_new\" PRIMARY KEY (\"id\") DISABLE;"
                    )
            ),
            HeldNameRow(
                "new-table-like-disabled-pk-of-table-gaining-pk",
                "hn_a の無効化された主キー PK_hn_new を、hn_a へ主キーを付ける変更が外す（付ける主キーも PK_hn_new なので、反映の後も空かない）",
                (s, type) =>
                {
                    HeldNameKeylessTable(s, type, "hn_a");
                    s.ExcludedConstraints.Add(
                        new SchemaImportWarning(
                            SchemaImportWarningKind.DisabledConstraintExcluded,
                            "hn_a",
                            "PK_hn_new",
                            "PRIMARY KEY"
                        )
                    );
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_new");
                },
                [DialectNames.Oracle],
                "AddTable hn_new*",
                "NameHeld PK_hn_new (hn_a.PK_hn_new)",
                selectAll: true,
                alsoRefused: "AlterPrimaryKey hn_a*: NameHeld PK_hn_new (hn_new.PK_hn_new)",
                dialects: [DialectNames.Oracle],
                notApplicable: OnlyOracleDisablesKeys,
                setup: r =>
                    r.Setup(
                        "ALTER TABLE \"hn_a\" ADD CONSTRAINT \"PK_hn_new\" PRIMARY KEY (\"id\") DISABLE;"
                    )
            ),
            HeldNameRow(
                "unique-like-disabled-unique-of-same-table",
                "hn_a の無効化された一意制約 uq_hn（列 id・v）と同じ名前の、列 v の一意制約を足す（図には有効な制約だけが入るので、差分は追加になる）",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    s.ExcludedConstraints.Add(
                        new SchemaImportWarning(
                            SchemaImportWarningKind.DisabledConstraintExcluded,
                            "hn_a",
                            "uq_hn",
                            "UNIQUE"
                        )
                    );
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    s.Unique("hn_a", "uq_hn", "v");
                },
                [DialectNames.Oracle],
                "AddUniqueConstraint hn_a*",
                "NameHeld uq_hn (hn_a.uq_hn)",
                dialects: [DialectNames.Oracle],
                notApplicable: OnlyOracleDisablesKeys,
                setup: r =>
                    r.Setup(
                        "ALTER TABLE \"hn_a\" ADD CONSTRAINT \"uq_hn\" UNIQUE (\"id\", \"v\") DISABLE;"
                    )
            ),
            HeldNameRow(
                "unique-like-disabled-unique-of-table-changing-pk",
                "hn_a の主キーの変更は主キーだけを外すので、hn_a の無効化された一意制約 uq_hn（列 v, id）と同じ名前の一意制約（列 v）は、主キーの変更を一緒に選んでも足せない",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    s.ExcludedConstraints.Add(
                        new SchemaImportWarning(
                            SchemaImportWarningKind.DisabledConstraintExcluded,
                            "hn_a",
                            "uq_hn",
                            "UNIQUE"
                        )
                    );
                },
                (s, type) =>
                {
                    s.Table("hn_a", S.Pk("id", type), S.Pk("v", type));
                    s.Unique("hn_a", "uq_hn", "v");
                },
                [DialectNames.Oracle],
                "AddUniqueConstraint hn_a*",
                "NameHeld uq_hn (hn_a.uq_hn)",
                selectAll: true,
                dialects: [DialectNames.Oracle],
                notApplicable: OnlyOracleDisablesKeys,
                setup: r =>
                    r.Setup(
                        "ALTER TABLE \"hn_a\" ADD CONSTRAINT \"uq_hn\" UNIQUE (\"v\", \"id\") DISABLE;"
                    )
            ),
            HeldNameRow(
                "fk-like-disabled-fk-of-same-table",
                "hn_a の無効化された外部キー fk_hn（列 id）と同じ名前の、列 v の外部キーを足す",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_p");
                    HeldNameTable(s, type, "hn_a");
                    s.ExcludedConstraints.Add(
                        new SchemaImportWarning(
                            SchemaImportWarningKind.DisabledConstraintExcluded,
                            "hn_a",
                            "fk_hn",
                            "FOREIGN KEY"
                        )
                    );
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_p");
                    HeldNameTable(s, type, "hn_a");
                    s.Fk("hn_p", "hn_a", "fk_hn", ("id", "v"));
                },
                AnyNameSchemaScopedDialects,
                "AddForeignKey *",
                "NameHeld fk_hn (hn_a.fk_hn)",
                dialects: AnyNameSchemaScopedDialects,
                notApplicable: NoDisabledForeignKeys,
                setup: r =>
                    r.Setup(
                            "ALTER TABLE [hn_a] ADD CONSTRAINT [fk_hn] FOREIGN KEY ([id]) REFERENCES [hn_p] ([id]);",
                            DialectNames.SqlServer
                        )
                        .Setup(
                            "ALTER TABLE [hn_a] NOCHECK CONSTRAINT [fk_hn];",
                            DialectNames.SqlServer
                        )
                        .Setup(
                            "ALTER TABLE \"hn_a\" ADD CONSTRAINT \"fk_hn\" FOREIGN KEY (\"id\") REFERENCES \"hn_p\" (\"id\") DISABLE;",
                            DialectNames.Oracle
                        )
            ),
            HeldNameRow(
                "fk-like-unimported-fk-of-same-table",
                "hn_a の、図に無い表を参照する外部キー fk_hn と同じ名前の外部キーを足す",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_p");
                    HeldNameTable(s, type, "hn_a");
                    s.ExcludedConstraints.Add(
                        new SchemaImportWarning(
                            SchemaImportWarningKind.ForeignKeyOutsideScope,
                            "hn_a",
                            "fk_hn",
                            "hn_ext.hn_out"
                        )
                    );
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_p");
                    HeldNameTable(s, type, "hn_a");
                    s.Fk("hn_p", "hn_a", "fk_hn", ("id", "v"));
                },
                HeldForeignKeyNameDialects,
                "AddForeignKey *",
                "NameHeld fk_hn (hn_a.fk_hn)",
                dialects: HeldForeignKeyNameDialects,
                notApplicable: SqliteStoresNoNames,
                setup: SetUpUnimportedForeignKey
            ),
            HeldNameRow(
                "fk-like-unimported-fk-of-other-table",
                "hn_a の、図に無い表を参照する外部キー fk_hn と同じ名前の外部キーを、別の表 hn_b に足す（PostgreSQL の外部キーの名前は表の中だけ）",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_p");
                    HeldNameTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_b");
                    s.ExcludedConstraints.Add(
                        new SchemaImportWarning(
                            SchemaImportWarningKind.ForeignKeyToExcludedTable,
                            "hn_a",
                            "fk_hn",
                            "hn.out"
                        )
                    );
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_p");
                    HeldNameTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_b");
                    s.Fk("hn_p", "hn_b", "fk_hn", ("id", "v"));
                },
                [DialectNames.SqlServer, DialectNames.MySql, DialectNames.Oracle],
                "AddForeignKey *",
                "NameHeld fk_hn (hn_a.fk_hn)",
                dialects: HeldForeignKeyNameDialects,
                notApplicable: SqliteStoresNoNames,
                setup: SetUpUnimportedForeignKey
            ),
            HeldNameRow(
                "respelled-fk-like-unchanged-pk",
                "hn_a の外部キー fk_hn の綴りを FK_HN へ替えて参照アクションも変える（作り直し）と、変えない表 hn_b の主キーの別名 FK_HN と同じ名前になる",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_b");
                    s.PrimaryKeyNames["hn_b"] = "FK_HN";
                    s.Fk("hn_b", "hn_a", "fk_hn", ("id", "v"));
                },
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_b");
                    s.Fk("hn_b", "hn_a", "FK_HN", ForeignKeyReferentialAction.Cascade, ("id", "v"));
                },
                [DialectNames.Oracle],
                "AlterForeignKey hn_a*",
                "NameHeld FK_HN (hn_b.FK_HN)",
                selectAll: true,
                dialects: [DialectNames.PostgreSql, DialectNames.Oracle],
                notApplicable: CaseTwinsNeedCaseSensitiveNames
            ),
            HeldNameRow(
                "new-table-like-dropped-pk-and-unchanged-pk",
                "足す表 hn_new の既定の主キー名はこの同期が外す主キー（hn_a の別名）と、一意制約の名前は変えない主キー（hn_b の別名）と同じ（反映の後も片方は空かない）",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_b");
                    s.PrimaryKeyNames["hn_a"] = "PK_hn_new";
                    s.PrimaryKeyNames["hn_b"] = "uq_hn";
                },
                (s, type) =>
                {
                    HeldNameKeylessTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_b");
                    HeldNameTable(s, type, "hn_new");
                    s.Unique("hn_new", "uq_hn", "v");
                },
                KeyNameSchemaScopedDialects,
                "AddTable hn_new*",
                "NameHeld uq_hn (hn_b.uq_hn)",
                selectAll: true,
                alsoRefused: "AddTable hn_new*: NameHeld PK_hn_new (hn_a.PK_hn_new)"
            ),
            HeldNameRow(
                "new-table-like-dropped-pk-and-unchanged-pk-in-other-schema",
                "足す表 hn_new の既定の主キー名を、この同期が外す主キー（hn_a の別名）と、別のスキーマの変えない主キー（hn_s.hn_b の別名）の両方が持つ（修飾の無い名前のスキーマを知らない Oracle は両方と重なるとみなす）",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_s.hn_b");
                    s.PrimaryKeyNames["hn_a"] = "PK_hn_new";
                    s.PrimaryKeyNames["hn_s.hn_b"] = "PK_hn_new";
                },
                (s, type) =>
                {
                    HeldNameKeylessTable(s, type, "hn_a");
                    HeldNameTable(s, type, "hn_s.hn_b");
                    HeldNameTable(s, type, "hn_new");
                },
                [DialectNames.Oracle],
                "AddTable hn_new*",
                "NameHeld PK_hn_new (hn_a.PK_hn_new)",
                selectAll: true,
                dialects: [DialectNames.Oracle],
                notApplicable: OnlyOracleHasUnknownSchema,
                planOnly: true,
                hold: "NameHeld PK_hn_new (hn_s.hn_b.PK_hn_new)"
            ),
            // ---- 主キーの列の変更（SQL Server だけが主キーを外して、今の名前で付け直す。既定の主キー名は使わない） ----
            HeldNameRow(
                "re-added-pk-like-remaining-unique",
                "主キーの列 id の型を変える表 hn_a（主キーは別名 PK_hn_old）の既定の主キー名と、変えない表 hn_b の一意制約 PK_hn_a が同じ",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    s.PrimaryKeyNames["hn_a"] = "PK_hn_old";
                    HeldNameTable(s, type, "hn_b");
                    s.Unique("hn_b", "PK_hn_a", "v");
                },
                (s, type) =>
                {
                    s.Table("hn_a", S.Pk("id", HeldNameWideType(type)), S.NotNull("v", type));
                    HeldNameTable(s, type, "hn_b");
                    s.Unique("hn_b", "PK_hn_a", "v");
                },
                [],
                selectAll: true
            ),
            HeldNameRow(
                "re-added-pk-like-unchanged-pk-of-other-table",
                "主キーの列 id の型を変える表 hn_a（主キーは別名 PK_hn_old）の既定の主キー名と、変えない表 hn_b の主キーの別名 PK_hn_a が同じ",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    s.PrimaryKeyNames["hn_a"] = "PK_hn_old";
                    HeldNameTable(s, type, "hn_b");
                    s.PrimaryKeyNames["hn_b"] = "PK_hn_a";
                },
                (s, type) =>
                {
                    s.Table("hn_a", S.Pk("id", HeldNameWideType(type)), S.NotNull("v", type));
                    HeldNameTable(s, type, "hn_b");
                },
                [],
                selectAll: true
            ),
            HeldNameRow(
                "dropped-pk-with-altered-column-like-unchanged-pk",
                "主キー（別名 PK_hn_old）を外し、その列 id の型も変える表 hn_a の既定の主キー名と、変えない表 hn_b の主キーの別名 PK_hn_a が同じ（主キーは付け直さないので重ならない）",
                (s, type) =>
                {
                    HeldNameTable(s, type, "hn_a");
                    s.PrimaryKeyNames["hn_a"] = "PK_hn_old";
                    HeldNameTable(s, type, "hn_b");
                    s.PrimaryKeyNames["hn_b"] = "PK_hn_a";
                },
                (s, type) =>
                {
                    s.Table("hn_a", S.NotNull("id", HeldNameWideType(type)), S.NotNull("v", type));
                    HeldNameTable(s, type, "hn_b");
                },
                [],
                selectAll: true
            ),
            // ---- 主キーの実際の名前は、名指しと、付け直す主キーの名前のほかに使わない ----
            AliasedPrimaryKeyIsNotADifferenceRow(),
            AliasedPrimaryKeyKeepsItsNameRow(),
        ];

    /// <summary>無効化された主キー・一意制約の行を流さない方言の理由</summary>
    private const string OnlyOracleDisablesKeys =
        "主キー・一意制約を無効化したまま名前を残すのは Oracle だけ（取込の警告 DisabledConstraintExcluded の主キー・一意制約は Oracle だけが出す。src/QuickER.Provider.Oracle/OracleSchemaImporter.cs）";

    /// <summary>大文字小文字だけ違う 2 つの制約名の行を流さない方言の理由</summary>
    private const string CaseTwinsNeedCaseSensitiveNames =
        "大文字小文字だけ違う 2 つの制約名を DB が別の名前として持てない（ConstraintNameCasing）か、制約名を保存しない（SyncDialectCapabilities.ConstraintNameScope が None）";

    /// <summary>接続先のスキーマの名前を知らない方言の行を流さない理由</summary>
    private const string OnlyOracleHasUnknownSchema =
        "修飾の無い名前のスキーマを知らず、主キーの名前がスキーマで重なる方言は Oracle だけ（SyncDialectCapabilities.UnqualifiedTableSchema・ConstraintNameScope）";

    /// <summary>無効化された外部キーの行を流さない方言の理由</summary>
    private const string NoDisabledForeignKeys =
        "取込が無効化された外部キーを図から外すのは SQL Server と Oracle だけ（取込の警告 DisabledConstraintExcluded を出す 2 方言）";

    /// <summary>図に無い表を参照する外部キーの行を SQLite で流さない理由</summary>
    private const string SqliteStoresNoNames =
        "SQLite は制約名を保存しないので重ならない（SyncDialectCapabilities.ConstraintNameScope が None）";

    /// <summary>外部キーの名前が重なりうる方言（SQLite の外）</summary>
    private static string[] HeldForeignKeyNameDialects =>
        [DialectNames.SqlServer, DialectNames.PostgreSql, DialectNames.MySql, DialectNames.Oracle];

    /// <summary>
    /// 実 DB の段：hn_a に、図に無い表を参照する外部キー fk_hn を張る（SQL Server・Oracle は名前にドットを含む表、PostgreSQL は別の
    /// スキーマの表、MySQL は DB に無い表）
    /// </summary>
    private static void SetUpUnimportedForeignKey(RealStage r) =>
        r.Setup(
                "CREATE TABLE [hn.out] ([id] int NOT NULL CONSTRAINT [pk_hn_out] PRIMARY KEY);",
                DialectNames.SqlServer
            )
            .Setup(
                "ALTER TABLE [hn_a] ADD CONSTRAINT [fk_hn] FOREIGN KEY ([v]) REFERENCES [hn.out] ([id]);",
                DialectNames.SqlServer
            )
            .Prepare(
                "DROP SCHEMA IF EXISTS \"hn_ext\" CASCADE; CREATE SCHEMA \"hn_ext\";",
                DialectNames.PostgreSql
            )
            .Setup(
                "CREATE TABLE \"hn_ext\".\"hn_out\" (\"id\" integer NOT NULL PRIMARY KEY);",
                DialectNames.PostgreSql
            )
            .Setup(
                "ALTER TABLE \"hn_a\" ADD CONSTRAINT \"fk_hn\" FOREIGN KEY (\"v\") REFERENCES \"hn_ext\".\"hn_out\" (\"id\");",
                DialectNames.PostgreSql
            )
            .Teardown("DROP SCHEMA IF EXISTS \"hn_ext\" CASCADE;", DialectNames.PostgreSql)
            .RawSetup(
                "SET FOREIGN_KEY_CHECKS = 0; ALTER TABLE `hn_a` ADD CONSTRAINT `fk_hn` FOREIGN KEY (`v`) REFERENCES `hn_missing` (`id`); SET FOREIGN_KEY_CHECKS = 1;",
                DialectNames.MySql
            )
            .Setup(
                "CREATE TABLE \"hn.out\" (\"id\" NUMBER(10) NOT NULL PRIMARY KEY);",
                DialectNames.Oracle
            )
            .Setup(
                "ALTER TABLE \"hn_a\" ADD CONSTRAINT \"fk_hn\" FOREIGN KEY (\"v\") REFERENCES \"hn.out\" (\"id\");",
                DialectNames.Oracle
            );

    /// <summary>DB の主キーの別名は差分に出ない（図は主キーの名前を持たず、名前の違いを直す項目も作らない）</summary>
    private static ScenarioRow<SyncPlanExpectationInput> AliasedPrimaryKeyIsNotADifferenceRow() =>
        Row(
                "plan-held-constraint-name-aliased-pk-is-not-a-difference",
                "DB にある制約の名前: 主キーの別名は差分に出ない",
                AllDialects
            )
            .LiveWith(w =>
            {
                HeldNameTable(w.Live, X.IntType(w.Capability), "hn_a");
                w.Live.PrimaryKeyNames["hn_a"] = "PK_hn_alias";
            })
            .TargetWith(w => HeldNameTable(w.Target, X.IntType(w.Capability), "hn_a"))
            .Expect(e => e.Diff.Empty().Warnings.Empty())
            .OnRealDatabase(r => r.Expect(e => e.Outcome.Exact("committed").AfterDiff.Empty()))
            .Tagged(HeldConstraintNameTag);

    /// <summary>
    /// 主キーの列を替える同期スクリプトは、主キーを DB の別名のまま付ける。別名は差分・計画の項目・警告には出ない
    /// </summary>
    private static ScenarioRow<SyncPlanExpectationInput> AliasedPrimaryKeyKeepsItsNameRow() =>
        Row(
                "plan-held-constraint-name-aliased-pk-keeps-its-name",
                "DB にある制約の名前: 主キーの列を替える同期スクリプトは、主キーを DB の別名のまま付ける（主キーが名前を持たない方言のスクリプトには出ない）",
                AllDialects
            )
            .LiveWith(w =>
            {
                HeldNameTable(w.Live, X.IntType(w.Capability), "hn_a");
                w.Live.PrimaryKeyNames["hn_a"] = "PK_hn_alias";
            })
            .TargetWith(w => HeldNameMovedKeyTable(w.Target, X.IntType(w.Capability), "hn_a"))
            .Select(X.SelectSelectable)
            .Expect(e =>
                e.Diff.Absent("*PK_hn_alias*")
                    .Items.Absent("*PK_hn_alias*")
                    .Warnings.Absent("*PK_hn_alias*")
            )
            .OnRealDatabase(r =>
                r.Expect(e =>
                {
                    e.Outcome.Exact("committed").AfterDiff.Empty();

                    foreach (var dialect in AllDialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                if (KeyNameSchemaScopedDialects.Contains(dialect))
                                {
                                    x.Script.Contains("*PK_hn_alias*");
                                    return;
                                }

                                x.Script.Absent("*PK_hn_alias*");
                            }
                        );
                    }
                })
            )
            .Tagged(HeldConstraintNameTag);

    /// <summary>主キー id と NOT NULL の列 v の表</summary>
    private static void HeldNameTable(ExpectationSchema s, string type, string table) =>
        s.Table(table, S.Pk("id", type), S.NotNull("v", type));

    /// <summary>列の型を 1 段広げた型（主キーの列の型の変更に使う）</summary>
    private static string HeldNameWideType(string type) =>
        AllDialects.Where(d => X.IntType(d) == type).Select(X.BigIntType).First();

    /// <summary>主キーの無い、NOT NULL の列 id と v の表</summary>
    private static void HeldNameKeylessTable(ExpectationSchema s, string type, string table) =>
        s.Table(table, S.NotNull("id", type), S.NotNull("v", type));

    /// <summary>主キーを v へ替えた表（<see cref="HeldNameTable"/> の主キーの列を替えた形）</summary>
    private static void HeldNameMovedKeyTable(ExpectationSchema s, string type, string table) =>
        s.Table(table, S.NotNull("id", type), S.Pk("v", type));

    /// <summary>DB にある名前との重なりの行 1 本（網の段と実 DB の段）</summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="live">DB の形（列の型を受け取る）</param>
    /// <param name="target">図の形（列の型を受け取る）</param>
    /// <param name="held">名前が重なって DB が項目を断る方言（空ならどの方言も受ける）</param>
    /// <param name="refusedItem">重なる方言で断られる項目</param>
    /// <param name="refused">重なる方言の断られる理由（<see cref="ExpectRefused"/>）</param>
    /// <param name="selectAll">選べる項目を全部選ぶか（偽なら、初めの選択に、初めから選ばなかった追加を足す）</param>
    /// <param name="remainsElsewhere">重ならない方言で、反映の後に残る差分（省けば無し）</param>
    /// <param name="dialects">流す方言（省けば 5 方言）</param>
    /// <param name="notApplicable">流さない方言の理由（<paramref name="dialects"/> を絞るときに書く）</param>
    /// <param name="setup">実 DB の段で、DDL の後に相手の制約を作る（取込が図へ入れない制約）</param>
    /// <param name="planOnly">計画の段だけで流すか</param>
    /// <param name="hold">重なる方言で初めから選ばない理由（省けば断られる理由と同じ）</param>
    /// <param name="alsoRefused">重なる方言で、ほかにも断られる項目と理由（省けば無し）</param>
    private static ScenarioRow<SyncPlanExpectationInput> HeldNameRow(
        string shape,
        string description,
        Action<ExpectationSchema, string> live,
        Action<ExpectationSchema, string> target,
        string[] held,
        string refusedItem = "",
        string refused = "",
        bool selectAll = false,
        string[]? remainsElsewhere = null,
        string[]? dialects = null,
        string notApplicable = "",
        Action<RealStage>? setup = null,
        bool planOnly = false,
        string? hold = null,
        string? alsoRefused = null
    )
    {
        var rowDialects = dialects ?? AllDialects;
        var row = Row(
                $"plan-held-constraint-name-{shape}",
                $"DB にある制約の名前: {description}",
                rowDialects
            )
            .LiveWith(w => live(w.Live, X.IntType(w.Capability)))
            .TargetWith(w => target(w.Target, X.IntType(w.Capability)))
            .Expect(e =>
            {
                foreach (var dialect in rowDialects)
                {
                    e.For(
                        dialect,
                        x =>
                        {
                            if (held.Contains(dialect))
                            {
                                ExpectRefused(x, refusedItem, refused, hold: hold);

                                if (alsoRefused is not null)
                                {
                                    x.Refused.Contains(alsoRefused);
                                }

                                return;
                            }

                            x.Excluded.Empty().Refused.Empty();
                        }
                    );
                }
            });

        if (!planOnly)
        {
            row = row.OnRealDatabase(r =>
            {
                setup?.Invoke(r);
                r.Expect(e =>
                    ExpectOutcomeByCollision(
                        e,
                        held,
                        x =>
                        {
                            if (remainsElsewhere is null)
                            {
                                x.AfterDiff.Empty();
                                return;
                            }

                            x.AfterDiff.Exact(remainsElsewhere);
                        },
                        rowDialects
                    )
                );
            });
        }

        var tag = AllDialects
            .Except(rowDialects)
            .Aggregate(HeldConstraintNameTag, (t, dialect) => t.Except(dialect, notApplicable));

        return row.Select(selectAll ? X.SelectSelectable : X.SelectHeldAdditions).Tagged(tag);
    }

    /// <summary>
    /// この同期が外す主キーの名前を使う表の追加を、2 回の同期に分けて流す行。1 回目は表の追加のほかを全部選んで成功し、2 回目は残った追加を選んで
    /// 成功し、差分が無くなる
    /// </summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="live">DB の形（列の型を受け取る）</param>
    /// <param name="target">図の形（列の型を受け取る）</param>
    /// <param name="added">2 回目に流す表の追加</param>
    private static ScenarioRow<SyncPlanExpectationInput> HeldNameInTwoSyncsRow(
        string shape,
        string description,
        Action<ExpectationSchema, string> live,
        Action<ExpectationSchema, string> target,
        string added
    ) =>
        Row(
                $"plan-held-constraint-name-{shape}-in-two-syncs",
                $"DB にある制約の名前: {description}",
                AllDialects
            )
            .LiveWith(w => live(w.Live, X.IntType(w.Capability)))
            .TargetWith(w => target(w.Target, X.IntType(w.Capability)))
            .Select(items =>
            {
                X.SelectSelectable(items);

                foreach (var item in items.Where(i => i.Kind == SchemaDiffKind.AddTable))
                {
                    item.IsSelected = false;
                }
            })
            .Expect(e => e.Excluded.Empty().Refused.Empty())
            .OnRealDatabase(r =>
                r.SyncAgain()
                    .Expect(e =>
                        e.Outcome.Exact("committed")
                            .AfterDiff.Exact(added)
                            .Probe("again")
                            .Exact("committed")
                    )
            )
            .Tagged(HeldConstraintNameTag);
}
