using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

internal static partial class SyncPlanExpectationRows
{
    /// <summary>SQLite の実 DB の段の行の数の下限（行を足したら・消したら合わせる）</summary>
    private const int RealSqliteRowCount = 200;

    /// <summary>実 DB の段：SQLite の同期（テーブル再構築・外部キー・主キー・一意制約・ビュー）</summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> RealSqliteRows() =>
        [
            .. RealSqliteRebuildRows(),
            .. RealSqliteKeyRows(),
            .. RealSqliteViewRows(),
            .. RealSqliteTriggerRows(),
            .. RealSqliteSyncAuxiliaryRows(),
            .. RealSqliteIndexRows(),
            .. RealSqliteExternalDefinitionRows(),
            .. RealSqliteConstraintCollationRows(),
            .. RealSqliteNameRuleRows(),
            .. RealSqliteScriptRows(),
            .. RealSqliteImportDiscardedRows(),
            .. RealSqliteExistingParentNotUniqueRows(),
            .. RealSqliteExistingParentExternalCollationRows(),
            .. RealSqliteForeignKeyToExternalCollationParentRows(),
            .. RealSqliteRowidAliasNullRows(),
            .. RealSqliteSelectionOrderRows(),
            .. RealSqliteProtectedTableDependentRows(),
        ];

    /// <summary>
    /// 作り直さない表（取込が捨てた物のある表・DB の外の物で作り直せない表）の列の追加と、DB のトリガーの判定：守る表を作り直す項目は後の規則が
    /// 外すので、判定器はその表を作り直しの形で試さず、列の追加は名指しせずに流す
    /// </summary>
    /// <remarks>
    /// 表 kc は照合順序 NOCASE の一意な列 code を持ち、トリガー kc_t が UPSERT の的に <c>COLLATE NOCASE</c> を書く（作り直しは列の COLLATE を
    /// 落とすので、作り直しの形で試すとトリガーが壊れると答える）。同期は kc に列 x を足し、ほかの列 extra の型を変える（作り直す項目）。
    /// 守る表の作り直しの項目は、DB のビュー・トリガー・索引を壊す変更の規則より後ろの規則が外す（<c>src/QuickER.Provider/CLAUDE.md</c>「除外の周」）
    /// ので、その規則が作り直す表に数えると、列 x の追加を偽の警告つきで外す。後ろの 2 行は、作り直す理由が選んでいない変更を前提にする
    /// 項目（前提の欠けの規則が外す）だけの表で、同じ規則が作り直す表に数えると、最終の計画が作り直さないのに列 x の追加を外したまま残す
    /// （前提の欠けの規則を規則の表でビューの規則より前に置いて直した）。
    /// </remarks>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > RealSqliteProtectedTableDependentRows()
    {
        const string collatedUpsertTable =
            "CREATE TABLE \"kc\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"code\" TEXT COLLATE NOCASE NULL UNIQUE, \"memo\" TEXT NULL, \"extra\" TEXT NULL{0});"
            + "INSERT INTO \"kc\" (\"id\", \"code\", \"memo\", \"extra\") VALUES (1, 'a', 'm', 'e');"
            + "CREATE TABLE \"kc_src\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"k\" TEXT NULL);"
            + "CREATE TRIGGER \"kc_t\" AFTER INSERT ON \"kc_src\" BEGIN INSERT INTO \"kc\" (\"code\", \"memo\") VALUES (NEW.\"k\", 'm') "
            + "ON CONFLICT (\"code\" COLLATE NOCASE) DO NOTHING; END;";

        static void Target(ExpectationSchema s)
        {
            s["kc"].Columns.Add(ExpectationSchema.Nullable("x", "TEXT"));
            s.Col("kc", "extra").DataType = "VARCHAR(50)";
        }

        yield return Row(
                "realdb-protected-import-discarded-table-add-column-is-not-judged-as-rebuilt",
                "[Integration] SQLite 同期: 取込が捨てた物のある表の列の追加は、作り直す項目を外すので、照合順序に頼る UPSERT のトリガーを作り直しの形で試さず名指しせずに流す",
                DialectNames.Sqlite
            )
            .TargetFromLive(Target)
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(
                        string.Format(
                            System.Globalization.CultureInfo.InvariantCulture,
                            collatedUpsertTable,
                            ", \"zid\" INTEGER NULL, CONSTRAINT \"FK_kc_zz\" FOREIGN KEY (\"zid\") REFERENCES \"zz\" (\"id\")"
                        )
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Warnings.Single("TableRebuildLosesImportDiscardedContent(kc): *");
                        e.Warnings.Absent("TableChangeBreaksDependent*");
                        e.Excluded.Exact("AlterColumn kc.extra");
                        e.After.Contains("col kc.x *");
                        e.After.Contains("col kc.extra TEXT *");
                    })
            )
            .Tagged(ProtectedTableDependentTag());

        yield return Row(
                "realdb-protected-externally-blocked-table-add-column-is-not-judged-as-rebuilt",
                "[Integration] SQLite 同期: DB の外の照合順序の索引で作り直せない表の列の追加は、作り直す項目を外すので、照合順序に頼る UPSERT のトリガーを作り直しの形で試さず名指しせずに流す",
                DialectNames.Sqlite
            )
            .TargetFromLive(Target)
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(
                        string.Format(
                            System.Globalization.CultureInfo.InvariantCulture,
                            collatedUpsertTable,
                            ""
                        )
                            + "CREATE TABLE \"xb\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"memo\" TEXT NULL);"
                    )
                    .RawSetup(
                        "CREATE INDEX \"xi_xb_memo\" ON \"xb\" (\"memo\" COLLATE "
                            + SqliteSyncPlanFuzzDialect.TestCollation
                            + ");"
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Warnings.Single("TableRebuildBlockedByExternalDefinition(kc): *");
                        e.Warnings.Absent("TableChangeBreaksDependent*");
                        e.Excluded.Exact("AlterColumn kc.extra");
                        e.After.Contains("col kc.x *");
                        e.After.Contains("col kc.extra TEXT *");
                    })
            )
            .Tagged(ProtectedTableDependentTag());

        // 作り直す理由が、選んでいない変更を前提にする項目（前提の欠けの規則が外す）だけの表：最終の計画はその表を作り直さないので、
        // 判定器は列の追加の文で試し、列 x の追加を名指しせずに流す
        yield return Row(
                "realdb-unselected-prerequisite-fk-add-column-is-not-judged-as-rebuilt",
                "[Integration] SQLite 同期: 選んでいない新しい表への外部キーの追加（前提の欠けで外す）と一緒に列を足す同期は、照合順序に頼る UPSERT のトリガーを作り直しの形で試さず、列を足す",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                s["kc"].Columns.Add(ExpectationSchema.Nullable("x", "TEXT"));
                s.Table("zz", ExpectationSchema.Pk("id", "TEXT"));
                s.Fk("zz", "kc", "FK_kc_zz", ("id", "memo"));
            })
            .Select(items =>
            {
                foreach (var item in items)
                {
                    item.IsSelected = item.Kind != SchemaDiffKind.AddTable;
                }
            })
            .OnRealDatabase(r =>
                r.LiveSql(
                        string.Format(
                            System.Globalization.CultureInfo.InvariantCulture,
                            collatedUpsertTable,
                            ""
                        )
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Warnings.Exact("SelectedItemRequiresUnselectedItem(kc): FK_kc_zz (zz)");
                        e.Excluded.Exact("AddForeignKey kc* fk=FK_kc_zz");
                        e.After.Contains("col kc.x *");
                    })
            )
            .Tagged(ProtectedTableDependentTag());

        // 作り直す理由が、選んでいない列の追加を前提にする主キーの変更（前提の欠けの規則が外す）だけの表
        yield return Row(
                "realdb-unselected-prerequisite-pk-change-add-column-is-not-judged-as-rebuilt",
                "[Integration] SQLite 同期: 選んでいない列の追加を前提にする主キーの変更（前提の欠けで外す）と一緒に列を足す同期は、照合順序に頼る UPSERT のトリガーを作り直しの形で試さず、列を足す",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                s["kc"].Columns.Add(ExpectationSchema.Nullable("x", "TEXT"));
                s["kc"].Columns.Add(ExpectationSchema.NotNull("y", "TEXT"));
                SyncPlanFuzzGenerator.SetPrimaryKey(s["kc"], [s.Col("kc", "id"), s.Col("kc", "y")]);
            })
            .Select(items =>
            {
                foreach (var item in items)
                {
                    item.IsSelected = !(
                        item.Kind == SchemaDiffKind.AddColumn && item.ColumnName == "y"
                    );
                }
            })
            .OnRealDatabase(r =>
                r.LiveSql(
                        string.Format(
                            System.Globalization.CultureInfo.InvariantCulture,
                            collatedUpsertTable,
                            ""
                        )
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Warnings.Exact(
                            "SelectedItemRequiresUnselectedItem(kc): PRIMARY KEY (kc.y)"
                        );
                        e.Excluded.Exact("AlterPrimaryKey kc*");
                        e.After.Contains("col kc.x *");
                    })
            )
            .Tagged(ProtectedTableDependentTag());

        // 周をまたぐ取り下げ：守る表 t の主キーの変更を前提にする kc からの外部キーの追加が、kc を作り直す唯一の理由。t の主キーの変更は、
        // 1 周目でビューの規則より後ろの ExcludeRebuildsLosingImportDiscardedContent（取込が捨てた外部キー FK_t_zz のある t を作り直さない）が
        // 外し、外部キーの追加は 2 周目に ExcludeItemsRequiringUnselected（前提の欠け）が外す。ビューの規則が作り直す表を今の並びで決めると、
        // 1 周目に kc を作り直しの形で試して列 x の追加を外し、2 周目に外部キーが外れても列 x の追加が戻らない（最終の計画は kc を作り直さない）。作り直す表は先回りの並び（ほかの規則を何も
        // 外れなくなるまで当てた並び）で決める（src/QuickER.Provider/CLAUDE.md「除外の周」）
        yield return Row(
                "realdb-protected-pk-change-prerequisite-fk-add-column-is-not-judged-as-rebuilt",
                "[Integration] SQLite 同期: 守る表の主キーの変更（外す）を前提にする外部キーと一緒に列を足す同期は、作り直しの形で試さず列を足す",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                s["kc"].Columns.Add(ExpectationSchema.Nullable("x", "TEXT"));
                s.Col("t", "a").IsPrimaryKey = false;
                s.Col("t", "b").IsPrimaryKey = true;
                s.Fk("t", "kc", "fk_kc_t", ("b", "tb"));
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(
                        string.Format(
                            System.Globalization.CultureInfo.InvariantCulture,
                            collatedUpsertTable,
                            ", \"tb\" INTEGER NULL"
                        )
                            + "CREATE TABLE \"t\" (\"a\" INTEGER NOT NULL, \"b\" INTEGER NOT NULL, \"zid\" INTEGER NULL, "
                            + "CONSTRAINT \"PK_t\" PRIMARY KEY (\"a\"), "
                            + "CONSTRAINT \"FK_t_zz\" FOREIGN KEY (\"zid\") REFERENCES \"zz\" (\"id\"));"
                            + "INSERT INTO \"t\" VALUES (1, 10, NULL);"
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Warnings.Exact(
                            "TableRebuildLosesImportDiscardedContent(t): FK_t_zz_0",
                            "SelectedItemRequiresUnselectedItem(kc): fk_kc_t (PRIMARY KEY)"
                        );
                        e.Excluded.Exact("AlterPrimaryKey t", "AddForeignKey kc.tb fk=fk_kc_t");
                        e.After.Contains("col kc.x *");
                    })
            )
            .Tagged(ProtectedTableDependentTag());

        // 同じ形で、守る表を DB の外の照合順序の索引で作り直せない表にした行。t の主キーの変更も kc の外部キーの追加も、1 周目でビューの
        // 規則より後ろの ExcludeRebuildsBlockedByExternalDefinition（作り直せない表。kc の外部キーは親の表 t の DB の外の照合順序の索引が理由）
        // が外し、ExcludeItemsRequiringUnselected（前提の欠け）は何も外さない。ビューの規則が今の並びで決めると、1 周目に kc を作り直しに
        // 数えて列 x の追加を外したまま残す（後ろの規則が外す作り直しの理由）
        yield return Row(
                "realdb-externally-blocked-pk-change-prerequisite-fk-add-column-is-not-judged-as-rebuilt",
                "[Integration] SQLite 同期: DB の外の物で作り直せない表の主キーの変更（外す）を前提にする外部キーと一緒に列を足す同期は、作り直しの形で試さず列を足す",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                s["kc"].Columns.Add(ExpectationSchema.Nullable("x", "TEXT"));
                s.Col("t", "a").IsPrimaryKey = false;
                s.Col("t", "b").IsPrimaryKey = true;
                s.Fk("t", "kc", "fk_kc_t", ("b", "tb"));
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(
                        string.Format(
                            System.Globalization.CultureInfo.InvariantCulture,
                            collatedUpsertTable,
                            ", \"tb\" INTEGER NULL"
                        )
                            + "CREATE TABLE \"t\" (\"a\" INTEGER NOT NULL, \"b\" INTEGER NOT NULL, \"memo\" TEXT NULL, "
                            + "CONSTRAINT \"PK_t\" PRIMARY KEY (\"a\"));"
                            + "INSERT INTO \"t\" VALUES (1, 10, 'm');"
                    )
                    .RawSetup(
                        "CREATE INDEX \"xi_t_memo\" ON \"t\" (\"memo\" COLLATE "
                            + SqliteSyncPlanFuzzDialect.TestCollation
                            + ");"
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Warnings.Exact(
                            "TableRebuildBlockedByExternalDefinition(t): INDEX xi_t_memo COLLATE *",
                            "TableRebuildBlockedByExternalDefinition(kc): INDEX xi_t_memo ON t COLLATE *"
                        );
                        e.Excluded.Exact("AlterPrimaryKey t", "AddForeignKey kc.tb fk=fk_kc_t");
                        e.After.Contains("col kc.x *");
                    })
            )
            .Tagged(ProtectedTableDependentTag());

        // 同じ形で、作り直しの理由を、同じ定義の外部キーを外す項目と作る項目の組の規則（ExcludeSplitForeignKeyReplacements）だけが外す行。kc の
        // 2 本の外部キーの作り直しは互い違いに組まれ（取込は宣言と逆の並びで返す）、t への作り直しは選ばない主キーの変更を前提にするので外れ、
        // p への作り直しは組の相手を失って外れる。組の規則を先回りの並びに入れないと、p への作り直しを理由に kc を作り直しの形で試し、列 x の
        // 追加を外す。t は守る表なので、一意制約の削除も外れて同期はコミットする
        yield return Row(
                "realdb-split-fk-replacement-add-column-is-not-judged-as-rebuilt",
                "[Integration] SQLite 同期: 互い違いに組まれた外部キーの作り直しの片方が外れ、もう片方も外す表に列を足す同期は、作り直しの形で試さず列を足す",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                s["kc"].Columns.Add(ExpectationSchema.Nullable("x", "TEXT"));
                s.Col("t", "k").IsPrimaryKey = false;
                s.Col("t", "id").IsPrimaryKey = true;
                s["t"].UniqueConstraints.Clear();
                s.Relationships.ForEach(r => r.OnDelete = ForeignKeyReferentialAction.Cascade);
                s.Relationships.Reverse();
            })
            .Select(items =>
            {
                foreach (var item in items)
                {
                    item.IsSelected = item.Kind != SchemaDiffKind.AlterPrimaryKey;
                }
            })
            .OnRealDatabase(r =>
                r.LiveSql(
                        string.Format(
                            System.Globalization.CultureInfo.InvariantCulture,
                            collatedUpsertTable,
                            ", \"tb\" INTEGER NULL, FOREIGN KEY (\"tb\") REFERENCES \"t\" (\"id\"), FOREIGN KEY (\"tb\") REFERENCES \"p\" (\"id\")"
                        )
                            + "CREATE TABLE \"p\" (\"id\" INTEGER NOT NULL PRIMARY KEY);"
                            + "CREATE TABLE \"t\" (\"k\" INTEGER NOT NULL, \"id\" INTEGER NOT NULL, \"zid\" INTEGER NULL, "
                            + "CONSTRAINT \"PK_t\" PRIMARY KEY (\"k\"), CONSTRAINT \"uq_t_id\" UNIQUE (\"id\"), "
                            + "CONSTRAINT \"FK_t_zz\" FOREIGN KEY (\"zid\") REFERENCES \"zz\" (\"id\"));"
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Excluded.Unordered(
                            "AlterForeignKey kc.tb*",
                            "AlterForeignKey kc.tb*",
                            "DropUniqueConstraint t*"
                        );
                        e.Warnings.Count("ForeignKeyReplacementWithdrawn(kc)*", 2);
                        e.After.Contains("col kc.x *");
                        e.After.Count("fk kc *", 2);
                    })
            )
            .Tagged(RebuildOnlyTag("e53-fk-replacement"));

        // 一意制約の作り直しどうしが互いの列の集合を作る表を、表ごとの除外（ExcludeRebuildsBlockedByExternalDefinition）が外す行。外す側と作る側は
        // 同じ表の項目なので必ず一緒に外れ、一意性を残す規則（ExcludeRemovalsLosingPromisedKeys）は何も外さず名指しもしない
        yield return Row(
                "realdb-externally-blocked-unique-rebuilds-keep-both-keys",
                "[Integration] SQLite 同期: DB の外の物で作り直せない表の一意制約 2 本の並びの変更は、両方とも外れて一意性が残り、外さない一意制約の名指しは出ない",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                var uniques = s["ub"].UniqueConstraints;
                uniques[0].ColumnIds = [.. uniques[0].ColumnIds.AsEnumerable().Reverse()];
                uniques[1].ColumnIds = [.. uniques[1].ColumnIds.AsEnumerable().Reverse()];
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(
                        "CREATE TABLE \"ub\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"a\" INTEGER NOT NULL, \"b\" INTEGER NOT NULL, "
                            + "\"c\" INTEGER NOT NULL, \"memo\" TEXT NULL, UNIQUE (\"a\", \"b\", \"c\"), UNIQUE (\"b\", \"a\", \"c\"));"
                    )
                    .RawSetup(
                        "CREATE INDEX \"xi_ub_memo\" ON \"ub\" (\"memo\" COLLATE "
                            + SqliteSyncPlanFuzzDialect.TestCollation
                            + ");"
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Excluded.Unordered(
                            "AlterUniqueConstraint ub*",
                            "AlterUniqueConstraint ub*"
                        );
                        e.Warnings.Single(
                            "TableRebuildBlockedByExternalDefinition(ub): INDEX xi_ub_memo COLLATE *"
                        );
                        e.Warnings.Absent("KeyRemovalWithdrawn*");
                        e.After.Count("uq ub *", 2);
                    })
            )
            .Tagged(RebuildOnlyTag("e59-unique-replacement"));

        // 残る限界（受け入れ）：ビューの規則が外す列の追加の列への外部キーが、その表を作り直す唯一の理由のとき。列を足して外部キーも張ると
        // 作り直しでトリガーが壊れるので両方は流せず、列の追加をトリガーで、外部キーを前提の欠けで名指しする（最終の計画は kc を作り直さないが、
        // 列だけを流すか外部キーごと外すかは決められない）
        yield return Row(
                "realdb-fk-on-column-withdrawn-by-trigger-check-is-named-as-missing-column",
                "[Integration] SQLite 同期: トリガーを壊す作り直しの唯一の理由が足す列への外部キーなら、列の追加をトリガーで、外部キーを前提の欠けで名指しして外す（受け入れた限界）",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                s["kc"].Columns.Add(ExpectationSchema.Nullable("x", "INTEGER"));
                s.Fk("kc_src", "kc", "fk_kc_src", ("id", "x"));
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(
                        string.Format(
                            System.Globalization.CultureInfo.InvariantCulture,
                            collatedUpsertTable,
                            ""
                        )
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Warnings.Exact(
                            "TableChangeBreaksDependentTrigger(kc): kc_t",
                            "SelectedItemRequiresUnselectedItem(kc): fk_kc_src (kc.x)"
                        );
                        e.Excluded.Exact("AddColumn kc.x", "AddForeignKey kc.x fk=fk_kc_src");
                        e.Unchanged();
                    })
            )
            .Tagged(ProtectedTableDependentTag());
    }

    /// <summary>作り直さない表のトリガーの判定の行の札（SQLite だけ）</summary>
    private static RowTag ProtectedTableDependentTag() => RebuildOnlyTag("m4-pc1");

    /// <summary>テーブルの再構築を要る行の札（再構築を持たない方言に流さない）</summary>
    /// <param name="ledger">台帳の項目の Id</param>
    private static RowTag RebuildOnlyTag(string ledger)
    {
        const string why =
            "テーブル再構築と計画の段のビュー・トリガー・索引の判定器（ILiveDependentCheck）を持つのは SQLite だけ（src/QuickER.Provider.Sqlite/CLAUDE.md「計画の段のビュー・トリガー・索引の判定」）";

        return RowTag
            .Ledger(ledger)
            .Except(DialectNames.SqlServer, why)
            .Except(DialectNames.PostgreSql, why)
            .Except(DialectNames.MySql, why)
            .Except(DialectNames.Oracle, why);
    }

    /// <summary>
    /// 選んだ項目を外す規則の並び（SQLite で掛かる規則）：1 つの項目が 2 つの規則に当たる形と、1 つの取り下げが警告を 2 つ持つ形
    /// </summary>
    /// <remarks>
    /// SQLite で掛かる規則は、規則の表の順に、選んでいない変更を前提にする項目 → DB のビュー・トリガー・索引を壊す変更 → 列が残らない表の
    /// 列の削除 → 取込が捨てた物のある表の作り直し → DB の外の物で作り直せない表の作り直し。前の規則が名指しし、後ろの規則はその項目を
    /// 外した後の並びを受ける（<c>src/QuickER.Provider/CLAUDE.md</c>「除外の周」）。DB のビュー・トリガー・索引を壊す変更 → 列が残らない表は
    /// 起きない（ビューの規則は列が残らない表を数えない）ので、ビューの規則 → 取込が捨てた物のある表を行で流す。前提の欠け → 列が残らない
    /// 表は、網で流れる行 <c>plan-selection-order-pk-column-drop-is-named-as-missing-pk-change-and-other-drop-stays</c> が受け持つ。取込警告・
    /// 作り直しを止める物・ビューとトリガーの判定器は実 DB の取込からしか作れないので、実 DB の段に置く。どの行も、選んだ項目が全部外れて
    /// DB は変わらない。
    /// </remarks>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > RealSqliteSelectionOrderRows() =>
        [
            // 前提の欠け → ビューを壊す変更：ビューが読む主キーの列の削除を、主キーの変更を選ばずに選ぶ
            Row(
                    "realdb-selection-order-key-column-drop-read-by-view-is-named-as-missing-pk-change",
                    "[Integration] SQLite 同期: ビューが読む主キーの列の削除を主キーの変更なしに選ぶと、前提の欠けで名指しして外す（ビューでは名指ししない）",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["so_item"].Columns.RemoveAll(c => c.Name == "id"))
                .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.DropColumn))
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"so_item\" (\"id\" INTEGER NOT NULL, \"note\" TEXT NULL, CONSTRAINT \"PK_so_item\" PRIMARY KEY (\"id\"));"
                                + "INSERT INTO \"so_item\" (\"id\", \"note\") VALUES (1, 'a');"
                                + "CREATE VIEW \"so_ids\" AS SELECT \"id\" FROM \"so_item\";"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Exact(
                                "SelectedItemRequiresUnselectedItem(so_item): id (PRIMARY KEY)"
                            );
                            e.Excluded.Exact("DropColumn so_item.id");
                            e.Unchanged();
                        })
                )
                .Tagged(ProtectedTableDependentTag()),
            // ビューを壊す変更 → 取込が捨てた物のある表：ビューが読む表で、取込が捨てた物のある表の外部キーの親の表の削除を選ぶ
            Row(
                    "realdb-selection-order-drop-of-parent-read-by-view-of-import-discarded-table-is-named-as-view",
                    "[Integration] SQLite 同期: ビューが読む表で、取込が捨てた物のある表の外部キーの親の表の削除を選ぶと、ビューで名指しして外す（取込が捨てた物では名指ししない）",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s.Relationships.Clear();
                    s.Entities.RemoveAll(e => e.TableName == "so_dv_p");
                })
                .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.DropTable))
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"so_dv_p\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_so_dv_p\" PRIMARY KEY (\"id\"));"
                                + "CREATE TABLE \"so_dv_c\" (\"id\" INTEGER NOT NULL, \"pid\" INTEGER NULL, \"zid\" INTEGER NULL, "
                                + "CONSTRAINT \"PK_so_dv_c\" PRIMARY KEY (\"id\"), "
                                + "CONSTRAINT \"FK_so_dv_c_p\" FOREIGN KEY (\"pid\") REFERENCES \"so_dv_p\" (\"id\"), "
                                + "CONSTRAINT \"FK_so_dv_c_zz\" FOREIGN KEY (\"zid\") REFERENCES \"zz\" (\"id\"));"
                                + "INSERT INTO \"so_dv_p\" (\"id\") VALUES (1);"
                                + "INSERT INTO \"so_dv_c\" (\"id\", \"pid\", \"zid\") VALUES (1, 1, NULL);"
                                + "CREATE VIEW \"so_dv_ids\" AS SELECT \"id\" FROM \"so_dv_p\";"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Exact("TableChangeBreaksDependentView(so_dv_p): so_dv_ids");
                            e.Excluded.Exact("DropTable so_dv_p");
                            e.Unchanged();
                        })
                )
                .Tagged(ProtectedTableDependentTag()),
            // 前提の欠け → 取込が捨てた物のある表：取込が捨てた物のある表の主キーの列の削除を、主キーの変更を選ばずに選ぶ
            Row(
                    "realdb-selection-order-key-column-drop-on-import-discarded-table-is-named-as-missing-pk-change",
                    "[Integration] SQLite 同期: 取込が捨てた物のある表の主キーの列の削除を主キーの変更なしに選ぶと、前提の欠けで名指しして外す（取込が捨てた物では名指ししない）",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["so_disc"].Columns.RemoveAll(c => c.Name == "id"))
                .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.DropColumn))
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"so_disc\" (\"id\" INTEGER NOT NULL, \"note\" TEXT NULL, \"zid\" INTEGER NULL, "
                                + "CONSTRAINT \"PK_so_disc\" PRIMARY KEY (\"id\"), "
                                + "CONSTRAINT \"FK_so_disc_zz\" FOREIGN KEY (\"zid\") REFERENCES \"zz\" (\"id\"));"
                                + "INSERT INTO \"so_disc\" (\"id\", \"note\", \"zid\") VALUES (1, 'a', NULL);"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Exact(
                                "SelectedItemRequiresUnselectedItem(so_disc): id (PRIMARY KEY)"
                            );
                            e.Excluded.Exact("DropColumn so_disc.id");
                            e.Unchanged();
                        })
                ),
            // 列が残らない表 → 取込が捨てた物のある表：取込が捨てた物のある主キーの無い表の列の削除を全部選ぶ
            Row(
                    "realdb-selection-order-all-column-drops-on-import-discarded-table-are-named-as-left-without-columns",
                    "[Integration] SQLite 同期: 取込が捨てた物のある表の列の削除を全部選ぶと、列が残らない表として名指しして外す（取込が捨てた物では名指ししない）",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["so_keyless"].Columns.Clear())
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"so_keyless\" (\"a\" INTEGER NULL, \"zid\" INTEGER NULL, "
                                + "CONSTRAINT \"FK_so_keyless_zz\" FOREIGN KEY (\"zid\") REFERENCES \"zz\" (\"id\"));"
                                + "INSERT INTO \"so_keyless\" (\"a\", \"zid\") VALUES (1, NULL);"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Exact("TableLeftWithoutColumns(so_keyless): a, zid");
                            e.Excluded.Exact(
                                "DropColumn so_keyless.a",
                                "DropColumn so_keyless.zid"
                            );
                            e.Unchanged();
                        })
                ),
            // 取込が捨てた物のある表 → DB の外の物で作り直せない表：両方に当たる表の列の型の変更
            Row(
                    "realdb-selection-order-rebuild-of-table-discarded-and-blocked-is-named-as-import-discarded",
                    "[Integration] SQLite 同期: 取込が捨てた物があり DB の外の照合順序の索引もある表の作り直しは、取込が捨てた物で名指しして外す（DB の外の物では名指ししない）",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("so_both", "extra").DataType = "INTEGER")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"so_both\" (\"id\" INTEGER NOT NULL, \"note\" TEXT NULL, \"extra\" TEXT NULL, \"zid\" INTEGER NULL, "
                                + "CONSTRAINT \"PK_so_both\" PRIMARY KEY (\"id\"), "
                                + "CONSTRAINT \"FK_so_both_zz\" FOREIGN KEY (\"zid\") REFERENCES \"zz\" (\"id\"));"
                                + "INSERT INTO \"so_both\" (\"id\", \"note\", \"extra\", \"zid\") VALUES (1, 'a', '7', NULL);"
                        )
                        .RawSetup(
                            "CREATE INDEX \"so_both_note\" ON \"so_both\" (\"note\" COLLATE "
                                + SqliteSyncPlanFuzzDialect.TestCollation
                                + ");"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Exact("TableRebuildLosesImportDiscardedContent(so_both): *");
                            e.Excluded.Exact("AlterColumn so_both.extra");
                            e.Unchanged();
                        })
                ),
            // 1 つの取り下げの警告の並び：ビューとトリガーの両方を壊す列の削除は、ビュー → トリガーの順に名指しする
            Row(
                    "realdb-selection-warnings-view-then-trigger-for-one-item",
                    "[Integration] SQLite 同期: ビューとトリガーの両方を壊す列の削除は、ビュー、トリガーの順に名指しして外す",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["so_vt"].Columns.RemoveAll(c => c.Name == "note"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"so_vt\" (\"id\" INTEGER NOT NULL, \"note\" TEXT NULL, CONSTRAINT \"PK_so_vt\" PRIMARY KEY (\"id\"));"
                                + "INSERT INTO \"so_vt\" (\"id\", \"note\") VALUES (1, 'a');"
                                + "CREATE TABLE \"so_src\" (\"id\" INTEGER NOT NULL, \"note\" TEXT NULL, CONSTRAINT \"PK_so_src\" PRIMARY KEY (\"id\"));"
                                + "CREATE VIEW \"so_vt_notes\" AS SELECT \"id\", \"note\" FROM \"so_vt\";"
                                + "CREATE TRIGGER \"trg_so_src_writes_note\" AFTER INSERT ON \"so_src\" BEGIN "
                                + "UPDATE \"so_vt\" SET \"note\" = NEW.\"note\" WHERE \"id\" = NEW.\"id\"; END;"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Exact(
                                "TableChangeBreaksDependentView(so_vt): so_vt_notes",
                                "TableChangeBreaksDependentTrigger(so_vt): trg_so_src_writes_note"
                            );
                            e.Excluded.Exact("DropColumn so_vt.note");
                            e.Unchanged();
                        })
                ),
        ];

    /// <summary>
    /// 再構築で rowid の別名（宣言の型 INTEGER の単一列の主キー）になる列へ、別名でなかった列の値を写す形（主キーの型の変更・複合の
    /// 主キーの縮小・外部キーの子の列への主キーの移動・NULL の無い列への移動）
    /// </summary>
    /// <remarks>
    /// SQLite は別名の列へ入れた NULL を採番の値に置き換えるので、移送の前のガードが NULL を断って巻き戻す（ほかの方言の NOT NULL と同じ）。
    /// 主キーを NULL のある列へ移す最小の形は方言をまたぐ行 <c>plan-row-dependent-change-pk-onto-null-names-primary-key</c>。
    /// 取込は INT の主キーの列を NOT NULL へ補正して告げる（DB には NULL がある）ので、型だけを INTEGER へ変える差分は NULL 許容の変更を
    /// 持たない。
    /// </remarks>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > RealSqliteRowidAliasNullRows() =>
        [
            Row(
                    "realdb-sqlite-rowid-alias-type-change-of-key-with-null-fails",
                    "[Integration] SQLite 同期: NULL の行がある INT の主キーを INTEGER（rowid の別名）へ変えると、ガードが NULL を断って巻き戻す",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("t", "k").DataType = "INTEGER")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    RowidAliasNullFailure(
                        r.LiveSql(
                                "CREATE TABLE \"t\" (\"k\" INT NULL, \"v\" INTEGER NULL, CONSTRAINT \"PK_t\" PRIMARY KEY (\"k\"));"
                                    + "INSERT INTO \"t\" (\"k\", \"v\") VALUES (NULL, 1);"
                                    + "INSERT INTO \"t\" (\"k\", \"v\") VALUES (NULL, 2);"
                                    + "INSERT INTO \"t\" (\"k\", \"v\") VALUES (7, 3);"
                            )
                            .Query("values", "SELECT \"v\", \"k\" FROM \"t\" ORDER BY \"v\";"),
                        "t.k",
                        ["1 k=-", "2 k=-", "3 k=7"]
                    )
                ),
            Row(
                    "realdb-sqlite-rowid-alias-composite-key-shrink-onto-null-fails",
                    "[Integration] SQLite 同期: 複合の主キーを NULL のある INTEGER の列 1 つへ縮めると、ガードが NULL を断って巻き戻す",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => SyncPlanFuzzGenerator.SetPrimaryKey(s["t"], [s.Col("t", "a")]))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    RowidAliasNullFailure(
                        r.LiveSql(
                                "CREATE TABLE \"t\" (\"a\" INTEGER NULL, \"b\" INTEGER NULL, CONSTRAINT \"PK_t\" PRIMARY KEY (\"a\", \"b\"));"
                                    + "INSERT INTO \"t\" (\"a\", \"b\") VALUES (NULL, 1);"
                                    + "INSERT INTO \"t\" (\"a\", \"b\") VALUES (7, 2);"
                            )
                            .Query("values", "SELECT \"b\", \"a\" FROM \"t\" ORDER BY \"b\";"),
                        "t.a",
                        ["1 a=-", "2 a=7"]
                    )
                ),
            Row(
                    "realdb-sqlite-rowid-alias-fk-child-onto-null-fails",
                    "[Integration] SQLite 同期: 外部キーの子の列（NULL あり）へ主キーを移すと、採番の値が既存の親に当たる形でもガードが断って巻き戻す",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => SyncPlanFuzzGenerator.SetPrimaryKey(s["t"], [s.Col("t", "k")]))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    RowidAliasNullFailure(
                        r.LiveSql(
                                "CREATE TABLE \"p\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_p\" PRIMARY KEY (\"id\"));"
                                    + "CREATE TABLE \"t\" (\"id\" INTEGER NOT NULL, \"k\" INTEGER NULL, CONSTRAINT \"PK_t\" PRIMARY KEY (\"id\"), "
                                    + "CONSTRAINT \"FK_t_p\" FOREIGN KEY (\"k\") REFERENCES \"p\" (\"id\"));"
                                    + "INSERT INTO \"p\" (\"id\") VALUES (1);"
                                    + "INSERT INTO \"p\" (\"id\") VALUES (2);"
                                    + "INSERT INTO \"p\" (\"id\") VALUES (3);"
                                    + "INSERT INTO \"t\" (\"id\", \"k\") VALUES (10, NULL);"
                                    + "INSERT INTO \"t\" (\"id\", \"k\") VALUES (11, NULL);"
                                    + "INSERT INTO \"t\" (\"id\", \"k\") VALUES (12, 3);"
                            )
                            .Query("values", "SELECT \"id\", \"k\" FROM \"t\" ORDER BY \"id\";"),
                        "t.k",
                        ["10 k=-", "11 k=-", "12 k=3"]
                    )
                ),
            Row(
                    "realdb-sqlite-rowid-alias-key-move-without-null-commits",
                    "[Integration] SQLite 同期: NULL の無い INTEGER の列へ主キーを移すと、ガードを通って値を保ったままコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => SyncPlanFuzzGenerator.SetPrimaryKey(s["t"], [s.Col("t", "k")]))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"t\" (\"id\" INTEGER NOT NULL, \"k\" INTEGER NULL, CONSTRAINT \"PK_t\" PRIMARY KEY (\"id\"));"
                                + "INSERT INTO \"t\" (\"id\", \"k\") VALUES (10, 5);"
                                + "INSERT INTO \"t\" (\"id\", \"k\") VALUES (12, 7);"
                        )
                        .Query("values", "SELECT \"id\", \"k\" FROM \"t\" ORDER BY \"id\";")
                        .Expect(e =>
                        {
                            e.Script.Contains(
                                "CREATE TEMP TABLE \"quicker_rowid_null_guard\" (\"t.k\" NOT NULL);"
                            );
                            e.Outcome.Exact("committed");
                            e.After.Contains("pk t (k)");
                            e.Probe("values").Exact("10 k=5", "12 k=7");
                        })
                ),
            .. RowidAliasDeclarationFormRows(),
        ];

    /// <summary>
    /// live の主キーの宣言の形（列の制約の DESC・ASC・表の制約の DESC・NOT NULL の DESC）× NULL の行の有無で、別の列の型の変更が表を作り直す
    /// 行（4 回目の効果測定の 4PC5）
    /// </summary>
    /// <remarks>
    /// SQLite は列の制約の <c>INTEGER PRIMARY KEY DESC</c> を rowid の別名にせず（<c>PRAGMA index_list</c> に <c>origin='pk'</c> の索引を作る）、
    /// その列は NULL を持てる。表の制約の <c>PRIMARY KEY (k DESC)</c> と <c>ASC</c> は別名のまま（NULL を入れると採番の値になる）。図は DESC を
    /// 持たないので、作り直した表の <c>INTEGER</c> の主キーは別名になる。live で別名でなく NULL を持てた列は移送の前のガードが NULL を断り、
    /// 別名だった列と NOT NULL の列にはガードを出さない（実測：区切り「同期の計画の直し残し（4 回目の効果測定）」の探り Q3）。
    /// </remarks>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > RowidAliasDeclarationFormRows()
    {
        // 列の DESC × NULL あり：別名でなく NULL を持つ列が作り直しで別名になる。ガードが NULL を断って巻き戻す
        yield return Row(
                "realdb-sqlite-rowid-alias-desc-column-key-with-null-rebuild-fails",
                "[Integration] SQLite 同期: 列の制約の INTEGER PRIMARY KEY DESC（別名でない）に NULL の行がある表を作り直すと、ガードが NULL を断って巻き戻す",
                DialectNames.Sqlite
            )
            .TargetFromLive(s => s.Col("t", "v").DataType = "VARCHAR(20)")
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                RowidAliasNullFailure(
                    r.LiveSql(
                            "CREATE TABLE \"t\" (\"k\" INTEGER PRIMARY KEY DESC, \"v\" INTEGER NULL);"
                                + "INSERT INTO \"t\" (\"k\", \"v\") VALUES (NULL, 1);"
                                + "INSERT INTO \"t\" (\"k\", \"v\") VALUES (NULL, 2);"
                                + "INSERT INTO \"t\" (\"k\", \"v\") VALUES (7, 3);"
                        )
                        .Query("values", "SELECT \"v\", \"k\" FROM \"t\" ORDER BY \"v\";"),
                    "t.k",
                    ["1 k=-", "2 k=-", "3 k=7"]
                )
            )
            .Tagged(RowidAliasDeclarationFormTag());

        // 列の DESC × NULL なし：ガードを出して通り、値を保ったままコミットする
        yield return Row(
                "realdb-sqlite-rowid-alias-desc-column-key-without-null-rebuild-commits",
                "[Integration] SQLite 同期: 列の制約の INTEGER PRIMARY KEY DESC に NULL の行が無い表を作り直すと、ガードを通って値を保ったままコミットする",
                DialectNames.Sqlite
            )
            .TargetFromLive(s => s.Col("t", "v").DataType = "VARCHAR(20)")
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(
                        "CREATE TABLE \"t\" (\"k\" INTEGER PRIMARY KEY DESC, \"v\" INTEGER NULL);"
                            + "INSERT INTO \"t\" (\"k\", \"v\") VALUES (5, 1);"
                            + "INSERT INTO \"t\" (\"k\", \"v\") VALUES (7, 2);"
                    )
                    .Query("values", "SELECT \"v\", \"k\" FROM \"t\" ORDER BY \"v\";")
                    .Expect(e =>
                    {
                        e.Script.Contains(
                            "CREATE TEMP TABLE \"quicker_rowid_null_guard\" (\"t.k\" NOT NULL);"
                        );
                        e.Outcome.Exact("committed");
                        e.After.Contains("pk t (k)");
                        e.Probe("values").Exact("1 k=5", "2 k=7");
                    })
            )
            .Tagged(RowidAliasDeclarationFormTag());

        // 別名の宣言（ASC・表の制約の DESC）と NOT NULL の DESC：NULL を持てないので、ガードを出さずにコミットする
        foreach (
            var (form, keyDefinition) in new[]
            {
                ("asc", "\"k\" INTEGER PRIMARY KEY ASC, \"v\" INTEGER NULL"),
                (
                    "desc-table-constraint",
                    "\"k\" INTEGER NULL, \"v\" INTEGER NULL, PRIMARY KEY (\"k\" DESC)"
                ),
                ("desc-not-null", "\"k\" INTEGER NOT NULL PRIMARY KEY DESC, \"v\" INTEGER NULL"),
            }
        )
        {
            yield return Row(
                    $"realdb-sqlite-rowid-alias-{form}-key-rebuild-has-no-guard",
                    $"[Integration] SQLite 同期: live の主キーの宣言の形 {form}（NULL を持てない）の表を作り直すと、ガードを出さずに値を保ったままコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("t", "v").DataType = "VARCHAR(20)")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            $"CREATE TABLE \"t\" ({keyDefinition});"
                                + "INSERT INTO \"t\" (\"k\", \"v\") VALUES (5, 1);"
                                + "INSERT INTO \"t\" (\"k\", \"v\") VALUES (7, 2);"
                        )
                        .Query("values", "SELECT \"v\", \"k\" FROM \"t\" ORDER BY \"v\";")
                        .Expect(e =>
                        {
                            e.Script.Absent("*quicker_rowid_null_guard*");
                            e.Outcome.Exact("committed");
                            e.After.Contains("pk t (k)");
                            e.Probe("values").Exact("1 k=5", "2 k=7");
                        })
                )
                .Tagged(RowidAliasDeclarationFormTag());
        }
    }

    /// <summary>live の主キーの宣言の形の行の札（SQLite だけ）</summary>
    private static RowTag RowidAliasDeclarationFormTag()
    {
        const string why =
            "主キーの宣言の形（DESC・rowid の別名）は SQLite だけのもので、ほかの方言の主キーの列は NOT NULL で NULL を採番の値へ置き換えない（宣言 SyncDialectCapabilities.SingleColumnPrimaryKeyReplacesNull が偽）";

        return RowTag
            .Ledger("m4-pc5")
            .Except(DialectNames.SqlServer, why)
            .Except(DialectNames.PostgreSql, why)
            .Except(DialectNames.MySql, why)
            .Except(DialectNames.Oracle, why);
    }

    /// <summary>
    /// 別名へ写す列の NULL をガードが断る行の実 DB の期待：ガードの列（<paramref name="guardColumn"/>＝{表}.{列}）の NOT NULL で失敗し、
    /// 巻き戻って DB も値も変わらない
    /// </summary>
    private static RealStage RowidAliasNullFailure(
        RealStage stage,
        string guardColumn,
        string[] values
    ) =>
        stage
            .ExpectsUnwarnedFailure(
                "データの都合：rowid の別名になる列が NULL を持つので、移送の前のガードが断る（計画は列の値を見ない）"
            )
            .Expect(e =>
            {
                e.Script.Contains(
                    $"CREATE TEMP TABLE \"quicker_rowid_null_guard\" (\"{guardColumn}\" NOT NULL);"
                );
                e.Outcome.Exact(
                    $"failed: *NOT NULL constraint failed: quicker_rowid_null_guard.{guardColumn}*"
                );
                e.Unchanged();
                e.Probe("values").Exact(values);
            });

    /// <summary>
    /// 取込が捨てる表の中の物（前後の空白だけ違う列名の後着の列・ドット付きの表への外部キー・参照先の無い外部キー・
    /// 捨てた双子の表への外部キー・捨てた双子の列への外部キー・2 列目だけが捨てた双子の列の複合の外部キー・無い列への外部キー）× 表を作り直す項目
    /// （無関係な列の型の変更・外部キーの追加・列の削除）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 再構築は live の図から表を作り直すので、捨てた物は新しい表に無く、データごと黙って消える。計画はその表を作り直す項目を外して
    /// 名指しし、DB は変わらない（捨てた物も残る）。
    /// </para>
    /// <para>
    /// 無い列への外部キーは、SQLite の外部キーの検査を「foreign key mismatch」で断らせるので、実行器を通すと表を作る準備そのものが
    /// 断られる（同期で作った表の検査が断られる）。その水準の表 t は生の準備で置く。
    /// </para>
    /// </remarks>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > RealSqliteImportDiscardedRows()
    {
        // 捨てる物：表 t の前に作る表・表 t の追加の列の定義（行の値つき）・探針・探針の期待・札（減るだけの写しに無い行だけ）
        (
            string Id,
            string Prelude,
            string Columns,
            string Values,
            string Probe,
            string[] Expected,
            RowTag? Tag
        )[] discards =
        [
            (
                "collided-column",
                "",
                "\"name\" TEXT NULL, \"name \" TEXT NULL",
                "'kept', 'precious'",
                "SELECT '[' || \"name\" || ']' AS c FROM pragma_table_info('t') ORDER BY cid;",
                ["[id]", "[note]", "[legacy]", "[pid]", "[name]", "[name ]"],
                null
            ),
            (
                "fk-to-dotted-table",
                "",
                "\"bid\" INTEGER NULL, CONSTRAINT \"FK_t_ab\" FOREIGN KEY (\"bid\") REFERENCES \"a.b\" (\"id\")",
                "1",
                "SELECT \"table\" AS c FROM pragma_foreign_key_list('t');",
                ["a.b"],
                null
            ),
            (
                "fk-to-missing-table",
                "",
                "\"zid\" INTEGER NULL, CONSTRAINT \"FK_t_zz\" FOREIGN KEY (\"zid\") REFERENCES \"zz\" (\"id\")",
                "NULL",
                "SELECT \"table\" AS c FROM pragma_foreign_key_list('t');",
                ["zz"],
                null
            ),
            // 大文字小文字（ASCII の外）だけ違う双子の表の、取込が捨てる後着の "äpfel" への外部キー
            (
                "fk-to-case-twin-table",
                "CREATE TABLE \"Äpfel\" (\"id\" INTEGER NOT NULL PRIMARY KEY);"
                    + "CREATE TABLE \"äpfel\" (\"id\" INTEGER NOT NULL PRIMARY KEY);"
                    + "INSERT INTO \"äpfel\" (\"id\") VALUES (1);",
                "\"aid\" INTEGER NULL, CONSTRAINT \"FK_t_ap\" FOREIGN KEY (\"aid\") REFERENCES \"äpfel\" (\"id\")",
                "1",
                "SELECT \"table\" AS c FROM pragma_foreign_key_list('t');",
                ["äpfel"],
                SqliteJudgementLedger("m5-xsb1")
            ),
            // 大文字小文字（ASCII の外）だけ違う双子の列の、取込が捨てる後着の q."ä" への外部キー
            (
                "fk-to-case-twin-column",
                "CREATE TABLE \"q\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"Ä\" INTEGER NULL, \"ä\" INTEGER NULL UNIQUE);"
                    + "INSERT INTO \"q\" (\"id\", \"Ä\", \"ä\") VALUES (1, 5, 7);",
                "\"qa\" INTEGER NULL, CONSTRAINT \"FK_t_q\" FOREIGN KEY (\"qa\") REFERENCES \"q\" (\"ä\")",
                "7",
                "SELECT \"table\" || '.' || \"to\" AS c FROM pragma_foreign_key_list('t');",
                ["q.ä"],
                SqliteJudgementLedger("m5-xsb1")
            ),
            // 複合の外部キーの 2 列目だけが捨てた双子の列 q."ä"（1 列目 a は解ける＝解けた列だけのリレーションを図に入れない）
            (
                "fk-to-case-twin-column-composite",
                "CREATE TABLE \"q\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"a\" INTEGER NULL, \"Ä\" INTEGER NULL, \"ä\" INTEGER NULL, UNIQUE (\"a\", \"ä\"));"
                    + "INSERT INTO \"q\" (\"id\", \"a\", \"Ä\", \"ä\") VALUES (1, 5, 6, 7);",
                "\"qa\" INTEGER NULL, \"qb\" INTEGER NULL, CONSTRAINT \"FK_t_q\" FOREIGN KEY (\"qa\", \"qb\") REFERENCES \"q\" (\"a\", \"ä\")",
                "5, 7",
                "SELECT \"table\" || '.' || \"from\" || '>' || \"to\" AS c FROM pragma_foreign_key_list('t');",
                ["q.qa>a", "q.qb>ä"],
                SqliteJudgementLedger("m5-xsb1")
            ),
            // 無い列 mq."nope" への外部キー（表 t は生の準備で置く）
            (
                "fk-to-missing-column",
                "CREATE TABLE \"mq\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"a\" INTEGER NULL);"
                    + "INSERT INTO \"mq\" (\"id\", \"a\") VALUES (1, 5);",
                "\"ma\" INTEGER NULL, CONSTRAINT \"FK_t_mq\" FOREIGN KEY (\"ma\") REFERENCES \"mq\" (\"nope\")",
                "5",
                "SELECT \"table\" || '.' || \"to\" AS c FROM pragma_foreign_key_list('t');",
                ["mq.nope"],
                SqliteJudgementLedger("m5-xsb1")
            ),
        ];

        // 表 t を実行器を通さずに置く水準（外部キーの検査が断られる表は、実行器の準備では作れない）
        string[] rawTableDiscards = ["fk-to-missing-column"];

        // 表 t を作り直す項目
        (string Id, System.Action<ExpectationSchema> Target)[] triggers =
        [
            ("type-change", s => s.Col("t", "note").DataType = "VARCHAR(200)"),
            ("add-fk", s => s.Fk("p", "t", null, ("id", "pid"))),
            ("drop-column", s => s["t"].Columns.RemoveAll(c => c.Name == "legacy")),
        ];

        foreach (var discard in discards)
        {
            foreach (var trigger in triggers)
            {
                var row = Row(
                        $"realdb-rebuild-skipped-when-import-discarded-{discard.Id}-{trigger.Id}",
                        $"[Integration] SQLite 同期: 取込が捨てた物（{discard.Id}）のある表は、作り直す項目（{trigger.Id}）を外して名指しし、捨てた物をデータごと消さない",
                        DialectNames.Sqlite
                    )
                    .TargetFromLive(trigger.Target)
                    .Select(RealScenarios.SelectAll)
                    .OnRealDatabase(r =>
                    {
                        var baseSql =
                            "CREATE TABLE \"p\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_p\" PRIMARY KEY (\"id\"));"
                            + "CREATE TABLE \"a.b\" (\"id\" INTEGER NOT NULL PRIMARY KEY);"
                            + "INSERT INTO \"p\" (\"id\") VALUES (1);"
                            + "INSERT INTO \"a.b\" (\"id\") VALUES (1);"
                            + discard.Prelude;
                        var tableSql =
                            "CREATE TABLE \"t\" (\"id\" INTEGER NOT NULL, \"note\" TEXT NULL, \"legacy\" INTEGER NULL, \"pid\" INTEGER NULL, "
                            + discard.Columns
                            + ", CONSTRAINT \"PK_t\" PRIMARY KEY (\"id\"));"
                            + "INSERT INTO \"t\" VALUES (1, 'x', 9, 1, "
                            + discard.Values
                            + ");";
                        var stage = rawTableDiscards.Contains(discard.Id)
                            ? r.LiveSql(baseSql)
                                .RawSetup(
                                    "PRAGMA foreign_keys = OFF;"
                                        + tableSql
                                        + "PRAGMA foreign_keys = ON;"
                                )
                            : r.LiveSql(baseSql + tableSql);

                        stage
                            .Query("kept", discard.Probe)
                            .Expect(e =>
                            {
                                e.Outcome.Exact("committed");
                                e.Warnings.Single("TableRebuildLosesImportDiscardedContent(t): *");
                                // 捨てた物を参照する外部キーは、解けた構成列だけのリレーションとしても図に入れない
                                e.Before.Absent("fk t *");
                                e.Unchanged();
                                e.Probe("kept").Unordered(discard.Expected);
                            });
                    });
                yield return discard.Tag is { } tag ? row.Tagged(tag) : row;
            }
        }

        // 取込が捨てた物のある表 t の主キーの変更（外す）を前提にする、別の表 c からの外部キーの追加。主キーの変更が外れると、
        // 外部キーの参照先 t(b) は同期後の主キーでも一意制約でもないので、外部キーの追加も主キーの変更を前提にする項目として外す
        yield return Row(
                "realdb-rebuild-skipped-when-import-discarded-excludes-fk-requiring-its-pk-change",
                "[Integration] SQLite 同期: 取込が捨てた物のある表の主キーの変更を外すと、その新しい主キーを参照する別の表の外部キーの追加も外して名指しし、何も変えない",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                s.Col("t", "a").IsPrimaryKey = false;
                s.Col("t", "b").IsPrimaryKey = true;
                s.Fk("t", "c", "fk_c_t", ("b", "tb"));
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(
                        "CREATE TABLE \"t\" (\"a\" INTEGER NOT NULL, \"b\" INTEGER NOT NULL, \"zid\" INTEGER NULL, "
                            + "CONSTRAINT \"PK_t\" PRIMARY KEY (\"a\"), "
                            + "CONSTRAINT \"FK_t_zz\" FOREIGN KEY (\"zid\") REFERENCES \"zz\" (\"id\"));"
                            + "CREATE TABLE \"c\" (\"id\" INTEGER NOT NULL, \"tb\" INTEGER NULL, CONSTRAINT \"PK_c\" PRIMARY KEY (\"id\"));"
                            + "INSERT INTO \"t\" VALUES (1, 10, NULL);"
                            + "INSERT INTO \"c\" VALUES (1, 10);"
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Warnings.Single("TableRebuildLosesImportDiscardedContent(t): *");
                        e.Warnings.Single(
                            "SelectedItemRequiresUnselectedItem(c): fk_c_t (PRIMARY KEY)"
                        );
                        e.Unchanged();
                    })
            );
    }

    /// <summary>
    /// DB に前から在る、親の列が一意でない外部キー（SQLite の外部キーの検査を「foreign key mismatch」で断らせる子の表）× 同期
    /// （無関係な表への列の追加・その子の表の作り直し・親の表の作り直し・ほかの表の新しい違反・同期が別の外部キーの親を一意でなくする）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 子の表 np_child は一意でない np_parent.code を参照する。実行器は外部キーを子の表ごとに検査し、同期の前から検査が断られる子の表を
    /// 比べないので、無関係な同期もその子の表・親の表の作り直しもコミットする。ほかの子の表の検査は続けるので、ほかの表の新しい違反と、
    /// 同期が親の主キーを動かして別の外部キーの親を一意でなくする形は巻き戻す（前から在る問題が新しい問題を隠さない）。
    /// </para>
    /// <para>
    /// 一意でない親を持つ子の表は、実行器の準備では作れない（作った同期の後の検査が断られる）ので生の準備で置く。
    /// </para>
    /// </remarks>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > RealSqliteExistingParentNotUniqueRows()
    {
        const string tablesSql =
            "CREATE TABLE \"np_parent\" (\"id\" INTEGER NOT NULL, \"code\" INTEGER NULL, \"label\" TEXT NULL, CONSTRAINT \"PK_np_parent\" PRIMARY KEY (\"id\"));"
            + "CREATE TABLE \"np_other\" (\"id\" INTEGER NOT NULL, \"ref\" INTEGER NULL, CONSTRAINT \"PK_np_other\" PRIMARY KEY (\"id\"));"
            + "CREATE TABLE \"np_target\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_np_target\" PRIMARY KEY (\"id\"));"
            + "CREATE TABLE \"np_key\" (\"id\" INTEGER NOT NULL, \"code\" INTEGER NOT NULL, CONSTRAINT \"PK_np_key\" PRIMARY KEY (\"id\"));"
            + "CREATE TABLE \"np_key_child\" (\"id\" INTEGER NOT NULL, \"key_id\" INTEGER NULL, CONSTRAINT \"PK_np_key_child\" PRIMARY KEY (\"id\"), "
            + "CONSTRAINT \"FK_np_key_child_key\" FOREIGN KEY (\"key_id\") REFERENCES \"np_key\" (\"id\"));"
            + "INSERT INTO \"np_parent\" (\"id\", \"code\") VALUES (1, 5), (2, 5);"
            + "INSERT INTO \"np_other\" (\"id\", \"ref\") VALUES (1, 999);"
            + "INSERT INTO \"np_target\" (\"id\") VALUES (1);"
            + "INSERT INTO \"np_key\" (\"id\", \"code\") VALUES (1, 7), (2, 8);"
            + "INSERT INTO \"np_key_child\" (\"id\", \"key_id\") VALUES (1, 1);";
        const string childSql =
            "PRAGMA foreign_keys = OFF;"
            + "CREATE TABLE \"np_child\" (\"id\" INTEGER NOT NULL, \"code\" INTEGER NULL, \"note\" TEXT NULL, CONSTRAINT \"PK_np_child\" PRIMARY KEY (\"id\"), "
            + "CONSTRAINT \"FK_np_child_parent\" FOREIGN KEY (\"code\") REFERENCES \"np_parent\" (\"code\"));"
            + "INSERT INTO \"np_child\" (\"id\", \"code\", \"note\") VALUES (1, 5, 'x');"
            + "PRAGMA foreign_keys = ON;";
        const string childProbe =
            "SELECT \"table\" || '.' || \"to\" AS c FROM pragma_foreign_key_list('np_child');";

        RealStage Stage(RealStage r) =>
            r.LiveSql(tablesSql).RawSetup(childSql).Query("child-fk", childProbe);

        yield return Row(
                "realdb-existing-fk-parent-not-unique-unrelated-add-column-succeeds",
                "[Integration] SQLite 同期: 親の列が一意でない外部キーが前から在っても、無関係な表への列の追加はコミットする",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
                s["np_other"].Columns.Add(ExpectationSchema.Nullable("memo", "TEXT"))
            )
            .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AddColumn))
            .OnRealDatabase(r =>
                Stage(r)
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Single("col np_other.memo *");
                        e.Probe("child-fk").Exact("np_parent.code");
                    })
            )
            .Tagged(SqliteExistingProblemLedger());

        yield return Row(
                "realdb-existing-fk-parent-not-unique-child-rebuild-succeeds",
                "[Integration] SQLite 同期: 親の列が一意でない外部キーを持つ子の表の作り直しは、その外部キーを保ってコミットする",
                DialectNames.Sqlite
            )
            .TargetFromLive(s => s.Col("np_child", "note").DataType = "VARCHAR(20)")
            .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterColumn))
            .OnRealDatabase(r =>
                Stage(r)
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Single("col np_child.note VARCHAR(20) *");
                        e.Probe("child-fk").Exact("np_parent.code");
                    })
            )
            .Tagged(SqliteExistingProblemLedger());

        yield return Row(
                "realdb-existing-fk-parent-not-unique-parent-rebuild-succeeds",
                "[Integration] SQLite 同期: 一意でない列を参照される親の表の作り直しはコミットする",
                DialectNames.Sqlite
            )
            .TargetFromLive(s => s.Col("np_parent", "label").DataType = "VARCHAR(20)")
            .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterColumn))
            .OnRealDatabase(r =>
                Stage(r)
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Single("col np_parent.label VARCHAR(20) *");
                        e.Probe("child-fk").Exact("np_parent.code");
                    })
            )
            .Tagged(SqliteExistingProblemLedger());

        yield return Row(
                "realdb-existing-fk-parent-not-unique-other-new-violation-fails",
                "[Integration] SQLite 同期: 親の列が一意でない外部キーが前から在っても、ほかの表の新しい外部キー違反は巻き戻す",
                DialectNames.Sqlite
            )
            .TargetFromLive(s => s.Fk("np_target", "np_other", null, ("id", "ref")))
            .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AddForeignKey))
            .OnRealDatabase(r =>
                Stage(r)
                    .ExpectsUnwarnedFailure(
                        "データの都合：親の無い行（np_other.ref=999）への外部キーの追加は、計画が予言できないデータの都合で外部キーの検査が断る"
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("failed: *np_other*");
                        e.Unchanged();
                        e.Probe("child-fk").Exact("np_parent.code");
                    })
            )
            .Tagged(SqliteExistingProblemLedger());

        yield return Row(
                "realdb-existing-fk-parent-not-unique-sync-making-other-parent-not-unique-fails",
                "[Integration] SQLite 同期: 親の列が一意でない外部キーが前から在っても、同期が別の外部キーの親を一意でなくすると巻き戻す",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                s.Col("np_key", "id").IsPrimaryKey = false;
                s.Col("np_key", "code").IsPrimaryKey = true;
            })
            .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterPrimaryKey))
            .OnRealDatabase(r =>
                Stage(r)
                    .Expect(e =>
                    {
                        e.Warnings.Single("ForeignKeyRebuildMayLoseCandidateKey(np_key_child): *");
                        e.Outcome.Exact("failed: *foreign key mismatch*");
                        e.Unchanged();
                        e.Probe("child-fk").Exact("np_parent.code");
                    })
            )
            .Tagged(SqliteExistingProblemLedger());

        // 前から検査が断られる子の表は、大文字小文字（ASCII の外）だけ違う双子の表と取り違えない（SQLite の照合で引く）。取込は後着の
        // "äpfel" を捨て、残した "Äpfel" への外部キーの追加が親の無い行で断られる
        yield return Row(
                "realdb-existing-fk-parent-not-unique-case-twin-other-new-violation-fails",
                "[Integration] SQLite 同期: 前から検査が断られる子の表の、大文字小文字だけ違う双子の表の新しい外部キー違反も巻き戻す",
                DialectNames.Sqlite
            )
            .TargetFromLive(s => s.Fk("np_target", "Äpfel", null, ("id", "ref")))
            .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AddForeignKey))
            .OnRealDatabase(r =>
                r.LiveSql(
                        tablesSql
                            + "CREATE TABLE \"Äpfel\" (\"id\" INTEGER NOT NULL, \"ref\" INTEGER NULL, CONSTRAINT \"PK_Äpfel\" PRIMARY KEY (\"id\"));"
                            + "INSERT INTO \"Äpfel\" (\"id\", \"ref\") VALUES (1, 999);"
                    )
                    .RawSetup(
                        "PRAGMA foreign_keys = OFF;"
                            + "CREATE TABLE \"äpfel\" (\"id\" INTEGER NOT NULL, \"code\" INTEGER NULL, CONSTRAINT \"PK_äpfel\" PRIMARY KEY (\"id\"), "
                            + "CONSTRAINT \"FK_äpfel_parent\" FOREIGN KEY (\"code\") REFERENCES \"np_parent\" (\"code\"));"
                            + "INSERT INTO \"äpfel\" (\"id\", \"code\") VALUES (1, 5);"
                            + "PRAGMA foreign_keys = ON;"
                    )
                    .ExpectsUnwarnedFailure(
                        "データの都合：親の無い行（Äpfel.ref=999）への外部キーの追加は、計画が予言できないデータの都合で外部キーの検査が断る"
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("failed: *Äpfel*");
                        e.Unchanged();
                    })
            )
            .Tagged(SqliteExistingProblemLedger());

        // 同期で作った表は同期の前に検査していないので、その検査が断られたら巻き戻す（一意でない親の列を参照する新しい表）
        yield return Row(
                "realdb-existing-fk-parent-not-unique-new-table-referencing-non-unique-parent-fails",
                "[Integration] SQLite 同期: 前から検査が断られる子の表があっても、同期で作る表の外部キーが一意でない親の列を参照すると巻き戻す",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                s.Table(
                    "np_new",
                    ExpectationSchema.Pk("id", "INTEGER"),
                    ExpectationSchema.Nullable("code", "INTEGER")
                );
                s.Fk("np_parent", "np_new", null, ("code", "code"));
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                Stage(r)
                    .Expect(e =>
                    {
                        e.Warnings.Single(
                            "ForeignKeyNotOnCandidateKey(np_new): FK_np_new_np_parent"
                        );
                        e.Outcome.Exact("failed: *foreign key mismatch*");
                        e.Unchanged();
                        e.Probe("child-fk").Exact("np_parent.code");
                    })
            )
            .Tagged(SqliteExistingProblemLedger());
    }

    /// <summary>
    /// DB に前から在る、親のキーが DB の外の照合順序を使う外部キー（SQLite の外部キーの検査を「no such collation sequence」で断らせる
    /// 子の表）× 親のキーの種類（主キー・列のインラインの UNIQUE・明示の一意の索引）× 同期（無関係な表への列の追加・子の表の作り直し・
    /// 親の表の作り直し）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 親の表 ec_parent の列 code は照合順序 <see cref="SqliteSyncPlanFuzzDialect.TestCollation"/> を持ち、子の表 ec_child がその列を参照する。
    /// 照合順序はテストの側の接続（生の準備・問い合わせ）にだけ登録し、製品の取込・計画・実行器の接続には無いので、実行器の
    /// <c>PRAGMA foreign_key_check(ec_child)</c> は SQLITE_ERROR_MISSING_COLLSEQ（拡張のエラーコード 257）で断られる。実行器は同期の前から
    /// 検査が断られる子の表を比べないので、無関係な同期・子の表・親の表の作り直しはコミットする。
    /// </para>
    /// <para>
    /// 明示の一意の索引は列の照合順序を継ぐので、ほかの表の作り直し（子の表の作り直し）を止めて名指しする
    /// （src/QuickER.Provider.Sqlite/CLAUDE.md「DB の外の照合順序・関数」）。主キーと列の UNIQUE の自動の索引は止めない。
    /// 親の表自身の作り直しは列の COLLATE を落とすので、どのキーの種類でも COLLATE を落とす警告だけでコミットする。
    /// </para>
    /// <para>
    /// 同期がこうした親のキーへ外部キーを足す形は、計画が外して名指しする（行は
    /// <see cref="RealSqliteForeignKeyToExternalCollationParentRows"/> の親のキーの種類 × 子の側の格子）。
    /// </para>
    /// </remarks>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > RealSqliteExistingParentExternalCollationRows()
    {
        var collation = SqliteSyncPlanFuzzDialect.TestCollation;
        (string Kind, string Description, string ParentSql)[] keys =
        [
            (
                "pk",
                "親の主キー",
                "CREATE TABLE \"ec_parent\" (\"code\" TEXT COLLATE "
                    + collation
                    + " NOT NULL, \"label\" TEXT NULL, CONSTRAINT \"PK_ec_parent\" PRIMARY KEY (\"code\"));"
            ),
            (
                "inline-unique",
                "親の列のインラインの UNIQUE",
                "CREATE TABLE \"ec_parent\" (\"id\" INTEGER NOT NULL, \"code\" TEXT COLLATE "
                    + collation
                    + " NULL UNIQUE, \"label\" TEXT NULL, CONSTRAINT \"PK_ec_parent\" PRIMARY KEY (\"id\"));"
            ),
            (
                "unique-index",
                "親の列の明示の一意の索引",
                "CREATE TABLE \"ec_parent\" (\"id\" INTEGER NOT NULL, \"code\" TEXT COLLATE "
                    + collation
                    + " NULL, \"label\" TEXT NULL, CONSTRAINT \"PK_ec_parent\" PRIMARY KEY (\"id\"));"
                    + "CREATE UNIQUE INDEX \"ux_ec_parent_code\" ON \"ec_parent\" (\"code\");"
            ),
        ];
        const string otherSql =
            "CREATE TABLE \"ec_other\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_ec_other\" PRIMARY KEY (\"id\"));"
            + "INSERT INTO \"ec_other\" (\"id\") VALUES (1);";
        const string childSql =
            "CREATE TABLE \"ec_child\" (\"id\" INTEGER NOT NULL, \"code\" TEXT NULL, \"note\" TEXT NULL, CONSTRAINT \"PK_ec_child\" PRIMARY KEY (\"id\"), "
            + "CONSTRAINT \"FK_ec_child_parent\" FOREIGN KEY (\"code\") REFERENCES \"ec_parent\" (\"code\"));"
            + "INSERT INTO \"ec_child\" (\"id\", \"code\", \"note\") VALUES (1, 'a', 'x');";
        const string childProbe =
            "SELECT \"table\" || '.' || \"to\" AS c FROM pragma_foreign_key_list('ec_child');";

        foreach (var key in keys)
        {
            var parentSql =
                key.ParentSql
                + (
                    key.Kind == "pk"
                        ? "INSERT INTO \"ec_parent\" (\"code\") VALUES ('a'), ('b');"
                        : "INSERT INTO \"ec_parent\" (\"id\", \"code\") VALUES (1, 'a'), (2, 'b');"
                );

            RealStage Stage(RealStage r) =>
                r.LiveSql(otherSql).RawSetup(parentSql + childSql).Query("child-fk", childProbe);

            yield return Row(
                    $"realdb-existing-fk-parent-external-collation-{key.Kind}-unrelated-add-column-succeeds",
                    $"[Integration] SQLite 同期: {key.Description}が DB の外の照合順序を使う外部キーが前から在っても、無関係な表への列の追加はコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                    s["ec_other"].Columns.Add(ExpectationSchema.Nullable("memo", "TEXT"))
                )
                .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AddColumn))
                .OnRealDatabase(r =>
                    Stage(r)
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.After.Single("col ec_other.memo *");
                            e.Probe("child-fk").Exact("ec_parent.code");
                        })
                )
                .Tagged(SqliteExistingProblemLedger());

            // 明示の一意の索引は列の照合順序を継ぐ索引なので、子の表の作り直しを止めて名指しする（ほかのキーの種類は止めない）
            if (key.Kind == "unique-index")
            {
                yield return Row(
                        $"realdb-existing-fk-parent-external-collation-{key.Kind}-child-rebuild-is-excluded",
                        $"[Integration] SQLite 同期: {key.Description}が DB の外の照合順序を使う外部キーの子の表の作り直しは、その索引を名指しして外す",
                        DialectNames.Sqlite
                    )
                    .TargetFromLive(s => s.Col("ec_child", "note").DataType = "VARCHAR(20)")
                    .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterColumn))
                    .OnRealDatabase(r =>
                        Stage(r)
                            .Expect(e =>
                            {
                                e.Outcome.Exact("committed");
                                e.Warnings.Single(
                                    "TableRebuildBlockedByExternalDefinition(ec_child): INDEX ux_ec_parent_code ON ec_parent COLLATE "
                                        + collation
                                );
                                e.Excluded.Exact("AlterColumn ec_child.note");
                                e.Unchanged();
                            })
                    )
                    .Tagged(SqliteExistingProblemLedger());
            }
            else
            {
                yield return Row(
                        $"realdb-existing-fk-parent-external-collation-{key.Kind}-child-rebuild-succeeds",
                        $"[Integration] SQLite 同期: {key.Description}が DB の外の照合順序を使う外部キーが前から在っても、その子の表の作り直しはコミットする",
                        DialectNames.Sqlite
                    )
                    .TargetFromLive(s => s.Col("ec_child", "note").DataType = "VARCHAR(20)")
                    .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterColumn))
                    .OnRealDatabase(r =>
                        Stage(r)
                            .Expect(e =>
                            {
                                e.Outcome.Exact("committed");
                                e.Warnings.Absent("TableRebuildBlockedByExternalDefinition*");
                                e.After.Contains("col ec_child.note VARCHAR(20) *");
                                e.Probe("child-fk").Exact("ec_parent.code");
                            })
                    )
                    .Tagged(SqliteExistingProblemLedger());
            }

            yield return Row(
                    $"realdb-existing-fk-parent-external-collation-{key.Kind}-parent-rebuild-succeeds",
                    $"[Integration] SQLite 同期: {key.Description}が DB の外の照合順序を使う外部キーが前から在っても、親の表の作り直しは COLLATE を落とす警告だけでコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("ec_parent", "label").DataType = "VARCHAR(20)")
                .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterColumn))
                .OnRealDatabase(r =>
                    Stage(r)
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableRebuildBlockedByExternalDefinition*");
                            e.Warnings.Contains(
                                "TableRebuildDropsColumnAttribute(ec_parent): COLLATE*"
                            );
                            e.After.Contains("col ec_parent.label VARCHAR(20) *");
                            e.Probe("child-fk").Exact("ec_parent.code");
                        })
                )
                .Tagged(SqliteExistingProblemLedger());
        }
    }

    /// <summary>同期の実行器の、DB に前から在る問題の指摘を直した行の台帳の札（ほかの 4 方言は外す）</summary>
    private static RowTag SqliteExistingProblemLedger() =>
        RowTag
            .Ledger("m5-xsb3")
            .Except(DialectNames.SqlServer, SqliteExecutorOnly)
            .Except(DialectNames.PostgreSql, SqliteExecutorOnly)
            .Except(DialectNames.MySql, SqliteExecutorOnly)
            .Except(DialectNames.Oracle, SqliteExecutorOnly);

    private const string SqliteExecutorOnly =
        "SQLite の同期の実行器が子の表ごとに外部キーを検査する枝だけ。ほかの方言は外部キーを文ごとに DB が検査し、実行器は検査しない";

    /// <summary>再構築で温存するもの・失うもの（行・補助オブジェクト・外部キー・列順・属性）</summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> RealSqliteRebuildRows() =>
        [
            Row(
                    "realdb-rebuild-keeps-data-and-auxiliary-objects",
                    "[Integration] SQLite 同期: 型変更＋列削除の再構築で行データ・FK・索引・トリガー・UNIQUE を温存",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s.Col("product", "note").DataType = "VARCHAR(200)";
                    s["product"].Columns.RemoveAll(c => c.Name == "legacy_col");
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"category\" (\"id\" INTEGER NOT NULL, \"name\" TEXT NULL, CONSTRAINT \"PK_category\" PRIMARY KEY (\"id\"));"
                                + "CREATE TABLE \"product\" ("
                                + "\"id\" INTEGER NOT NULL, "
                                + "\"category_id\" INTEGER NOT NULL, "
                                + "\"sku\" TEXT NOT NULL, "
                                + "\"note\" TEXT NULL, "
                                + "\"legacy_col\" INTEGER NULL, "
                                + "CONSTRAINT \"PK_product\" PRIMARY KEY (\"id\"), "
                                + "UNIQUE (\"sku\"), "
                                + "CONSTRAINT \"FK_product_category\" FOREIGN KEY (\"category_id\") REFERENCES \"category\" (\"id\") ON DELETE CASCADE"
                                + ");"
                                + "CREATE INDEX \"idx_product_note\" ON \"product\" (\"note\");"
                                + "CREATE TRIGGER \"trg_product_ai\" AFTER INSERT ON \"product\" BEGIN UPDATE \"category\" SET \"name\" = \"name\"; END;"
                                + "INSERT INTO \"category\" (\"id\", \"name\") VALUES (1, 'cat1');"
                                + "INSERT INTO \"product\" (\"id\", \"category_id\", \"sku\", \"note\", \"legacy_col\") VALUES (10, 1, 'SKU-10', 'hello', 99);"
                                + "INSERT INTO \"product\" (\"id\", \"category_id\", \"sku\", \"note\", \"legacy_col\") VALUES (11, 1, 'SKU-11', 'world', 100);"
                        )
                        .Query(
                            "rows",
                            "SELECT \"id\", \"category_id\", \"sku\", \"note\" FROM \"product\";"
                        )
                        .Expect(e =>
                        {
                            e.Script.Contains(
                                "-- ===== RebuildTable: product =====",
                                "CREATE TABLE \"quicker_sync_rebuild_product\" (",
                                "*FOREIGN KEY (\"category_id\")*",
                                "*REFERENCES \"category\" (\"id\") ON DELETE CASCADE*",
                                "*CONSTRAINT \"UQ_product_sku\" UNIQUE (\"sku\")*",
                                "INSERT INTO \"quicker_sync_rebuild_product\" (\"id\", \"category_id\", \"sku\", \"note\") "
                                    + "SELECT \"id\", \"category_id\", \"sku\", \"note\" FROM \"product\";",
                                "DROP TABLE \"product\";",
                                "ALTER TABLE \"quicker_sync_rebuild_product\" RENAME TO \"product\";",
                                "CREATE INDEX \"idx_product_note\" ON \"product\" (\"note\");"
                            );

                            // live でも rowid の別名の主キー（id INTEGER）は NULL を持てないので、移送の前のガードを出さない
                            e.Script.Absent("*quicker_rowid_null_guard*");
                            e.Outcome.Exact("committed");
                            e.After.Absent("col product.legacy_col *");
                            e.After.Single("col product.note VARCHAR(200) *");
                            e.After.Count("fk *", 1);
                            e.After.Single("fk * del=Cascade *");
                            e.After.Contains("aux * Index idx_product_note");
                            e.After.Contains("aux * Trigger trg_product_ai");
                            e.After.Count("uq product *", 1);
                            e.After.Single("uq product * (sku)");
                            e.Probe("rows")
                                .Unordered(
                                    "10 category_id=1 sku=SKU-10 note=hello",
                                    "11 category_id=1 sku=SKU-11 note=world"
                                );
                        })
                ),
            Row(
                    "realdb-rebuild-keeps-type-alias-spellings",
                    "[Integration] SQLite 同期: 型の別名で宣言した列は差分に出ず、ほかの列の型変更で作り直しても宣言の綴りと値を保つ",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("tn_alias", "note").DataType = "VARCHAR(200)")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"tn_alias\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"amount\" dec(10,2) NULL, "
                                + "\"rate\" DEC NULL, \"hash\" binary varying(16) NULL, \"body\" \"BINARY VARYING(MAX)\" NULL, \"note\" TEXT NULL);"
                                + "INSERT INTO \"tn_alias\" VALUES (1, 12.34, '5.5', X'0100', X'00FF', 'n');"
                        )
                        .Query(
                            "rows",
                            "SELECT \"id\", \"amount\", typeof(\"amount\") AS \"ta\", \"rate\", typeof(\"rate\") AS \"tr\", "
                                + "hex(\"hash\") AS \"h\", typeof(\"hash\") AS \"th\", hex(\"body\") AS \"b\", \"note\" FROM \"tn_alias\";"
                        )
                        .Expect(e =>
                        {
                            e.Diff.Exact("AlterColumn tn_alias.note *");
                            e.Warnings.Empty();
                            e.Outcome.Exact("committed");
                            e.After.Single("col tn_alias.amount dec(10,2) *");
                            e.After.Single("col tn_alias.rate DEC *");
                            e.After.Single("col tn_alias.hash binary varying(16) *");
                            e.After.Single("col tn_alias.body BINARY VARYING(MAX) *");
                            e.After.Single("col tn_alias.note VARCHAR(200) *");
                            e.Probe("rows")
                                .Unordered(
                                    "1 amount=12.34 ta=real rate=5.5 tr=real h=0100 th=blob b=00FF note=n"
                                );
                        })
                )
                .Tagged(RespelledTypeTag(DialectNames.Sqlite)),
            Row(
                    "realdb-rebuild-keeps-non-constraint-unique-indexes",
                    "[Integration] SQLite 同期: 再構築で制約でない一意索引（式・条件付き）を温存",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("users", "note").DataType = "VARCHAR(200)")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE users (id INTEGER PRIMARY KEY, email TEXT NOT NULL, deleted INTEGER NOT NULL, note TEXT NULL);"
                                + "CREATE UNIQUE INDEX ux_users_email ON users (email);"
                                + "CREATE UNIQUE INDEX ux_users_email_lower ON users (lower(email));"
                                + "CREATE UNIQUE INDEX ux_users_live_email ON users (email) WHERE deleted = 0;"
                                + "INSERT INTO users (id, email, deleted, note) VALUES (1, 'a@example.com', 0, 'x');"
                        )
                        .Probe("schema")
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.After.Single("col users.note VARCHAR(200) *");
                            e.After.Count("aux * Index *", 3);
                            e.After.Single(
                                "aux * Index ux_users_email",
                                "aux * Index ux_users_email_lower",
                                "aux * Index ux_users_live_email"
                            );
                            e.Probe("schema")
                                .Single(
                                    "schema index ux_users_live_email * sql=*WHERE deleted = 0*"
                                );
                            e.After.Absent("uq *");
                        })
                ),
            Row(
                    "realdb-rebuild-add-fk-succeeds",
                    "[Integration] SQLite 同期: FK 追加の再構築が成功する（整合データ）",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Fk("category", "product", null, ("id", "category_id")))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(RealSqliteScenarios.CategoryProductSql(withForeignKey: false))
                        .LiveSql(
                            "INSERT INTO \"category\" (\"id\") VALUES (1);"
                                + "INSERT INTO \"product\" (\"id\", \"category_id\") VALUES (10, 1);"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.After.Count("fk product *", 1);
                        })
                ),
            Row(
                    "realdb-rebuild-drop-fk-removes-it",
                    "[Integration] SQLite 同期: FK 削除の再構築で FK が外れる",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Relationships.Clear())
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(RealSqliteScenarios.CategoryProductSql(withForeignKey: true))
                        .LiveSql(
                            "INSERT INTO \"category\" (\"id\") VALUES (1);"
                                + "INSERT INTO \"product\" (\"id\", \"category_id\") VALUES (10, 1);"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.After.Absent("fk product *");
                        })
                ),
            Row(
                    "realdb-rebuild-not-null-with-existing-null-rolls-back",
                    "[Integration] SQLite 同期: 既存 NULL がある列の NOT NULL 化はロールバックされ DB は無変更",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("product", "note").IsNullable = false)
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"product\" (\"id\" INTEGER NOT NULL, \"note\" TEXT NULL, CONSTRAINT \"PK_product\" PRIMARY KEY (\"id\"));"
                                + "INSERT INTO \"product\" (\"id\", \"note\") VALUES (10, NULL);"
                        )
                        .ExpectsUnwarnedFailure(
                            "データの都合：既存の NULL 行がある列の NOT NULL 化は、計画が予言できないデータの都合で再構築の移送が失敗する"
                        )
                        .Query("rows", "SELECT \"id\", \"note\" FROM \"product\";")
                        .Expect(e =>
                        {
                            e.Outcome.Exact("failed: *NOT NULL*");
                            e.Unchanged();
                            e.After.Single("col product.note TEXT null");
                            e.Probe("rows").Single("10 note=-");
                        })
                ),
            Row(
                    "realdb-rebuild-fk-violation-rolls-back",
                    "[Integration] SQLite 同期: 孤立データへの FK 追加は foreign_key_check で失敗しロールバック",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Fk("category", "product", null, ("id", "category_id")))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(RealSqliteScenarios.CategoryProductSql(withForeignKey: false))
                        .LiveSql(
                            "INSERT INTO \"category\" (\"id\") VALUES (1);"
                                + "INSERT INTO \"product\" (\"id\", \"category_id\") VALUES (10, 999);"
                        )
                        .ExpectsUnwarnedFailure(
                            "データの都合：親の無い行（category_id=999）への外部キーの追加は、計画が予言できないデータの都合で foreign_key_check が断る"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("failed: *product*");
                            e.Unchanged();
                            e.After.Absent("fk product *");
                        })
                ),
            Row(
                    "realdb-rebuild-reorder-with-insertion-in-one-sync",
                    "[Integration] SQLite 同期: 並び替え＋真ん中への列追加を 1 回で反映し列順・データを保つ",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    var item = s["item"];
                    var id = s.Col("item", "id");
                    var a = s.Col("item", "a");
                    var b = s.Col("item", "b");
                    item.Columns.Clear();
                    item.Columns.Add(id);
                    item.Columns.Add(ExpectationSchema.Nullable("new_col", "TEXT"));
                    item.Columns.Add(b);
                    item.Columns.Add(a);
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"item\" ("
                                + "\"id\" INTEGER NOT NULL, \"a\" INTEGER NULL, \"b\" INTEGER NULL, "
                                + "CONSTRAINT \"PK_item\" PRIMARY KEY (\"id\"));"
                                + "INSERT INTO \"item\" (\"id\", \"a\", \"b\") VALUES (1, 10, 20);"
                                + "INSERT INTO \"item\" (\"id\", \"a\", \"b\") VALUES (2, 30, 40);"
                        )
                        .Query("rows", "SELECT \"id\", \"a\", \"b\", \"new_col\" FROM \"item\";")
                        .Expect(e =>
                        {
                            e.Script.Contains(
                                "-- ===== RebuildTable: item =====",
                                "CREATE TABLE \"quicker_sync_rebuild_item\" ("
                            );
                            e.Outcome.Exact("committed");
                            e.After.Exact(
                                "table item",
                                "col item.id *",
                                "col item.new_col *",
                                "col item.b *",
                                "col item.a *",
                                "pk item (id)"
                            );
                            e.Probe("rows")
                                .Unordered("1 a=10 b=20 new_col=-", "2 a=30 b=40 new_col=-");
                        })
                ),
            Row(
                    "realdb-rebuild-alter-pk-moves-key-and-keeps-rows",
                    "[Integration] SQLite 同期: 主キーを id から code へ付け替える再構築でデータを温存",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s.Col("pk_item", "id").IsPrimaryKey = false;
                    s.Col("pk_item", "code").IsPrimaryKey = true;
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"pk_item\" ("
                                + "\"code\" TEXT NOT NULL, \"id\" INTEGER NOT NULL, "
                                + "CONSTRAINT \"PK_pk_item\" PRIMARY KEY (\"id\"));"
                                + "INSERT INTO \"pk_item\" (\"code\", \"id\") VALUES ('A-001', 1);"
                                + "INSERT INTO \"pk_item\" (\"code\", \"id\") VALUES ('A-002', 2);"
                        )
                        .Query("rows", "SELECT \"code\", \"id\" FROM \"pk_item\";")
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Script.Contains("-- ===== RebuildTable: pk_item =====");
                            e.After.Single("col pk_item.code * pk*");
                            e.After.Absent("col pk_item.id * pk*");
                            e.Probe("rows").Exact("A-001 id=1", "A-002 id=2");
                        })
                ),
            Row(
                    "realdb-rebuild-unique-add-and-drop",
                    "[Integration] SQLite 同期: 一意制約の追加・削除がテーブル再構築で反映される",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s["uq_item"].UniqueConstraints.Clear();
                    s.Unique("uq_item", null, "code");
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"uq_item\" ("
                                + "\"id\" INTEGER NOT NULL, "
                                + "\"code\" TEXT NOT NULL, "
                                + "\"legacy\" TEXT NULL, "
                                + "CONSTRAINT \"PK_uq_item\" PRIMARY KEY (\"id\"), "
                                + "UNIQUE (\"legacy\")"
                                + ");"
                                + "INSERT INTO \"uq_item\" (\"id\", \"code\", \"legacy\") VALUES (1, 'C-1', 'L-1');"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Script.Contains(
                                "-- ===== RebuildTable: uq_item =====",
                                "*CONSTRAINT \"UQ_uq_item_code\" UNIQUE (\"code\")*"
                            );
                            e.After.Count("uq uq_item *", 1);
                            e.After.Single("uq uq_item * (code)");
                        })
                ),
            Row(
                    "realdb-rebuild-composite-fk-child-keeps-pairs",
                    "[Integration] SQLite 同期: 複合外部キーの子テーブルも再構築でき構成列が失われない",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("cfk_child", "note").DataType = "VARCHAR(200)")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"cfk_parent\" ("
                                + "\"a\" INTEGER NOT NULL, \"b\" INTEGER NOT NULL, "
                                + "CONSTRAINT \"PK_cfk_parent\" PRIMARY KEY (\"a\", \"b\"));"
                                + "CREATE TABLE \"cfk_child\" ("
                                + "\"id\" INTEGER NOT NULL, "
                                + "\"a_ref\" INTEGER NOT NULL, "
                                + "\"b_ref\" INTEGER NOT NULL, "
                                + "\"note\" TEXT NULL, "
                                + "CONSTRAINT \"PK_cfk_child\" PRIMARY KEY (\"id\"), "
                                + "CONSTRAINT \"FK_cfk_child_cfk_parent\" FOREIGN KEY (\"a_ref\", \"b_ref\") "
                                + "REFERENCES \"cfk_parent\" (\"a\", \"b\"));"
                                + "INSERT INTO \"cfk_parent\" (\"a\", \"b\") VALUES (1, 2);"
                                + "INSERT INTO \"cfk_child\" (\"id\", \"a_ref\", \"b_ref\", \"note\") "
                                + "VALUES (10, 1, 2, 'hello');"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Script.Contains(
                                "-- ===== RebuildTable: cfk_child =====",
                                RealSqliteScenarios.CompositeForeignKeyClause
                            );
                            e.After.Single("col cfk_child.note VARCHAR(200) *");
                            e.After.Count("fk *", 1);
                            e.After.Single("fk cfk_child * (a_ref,b_ref) -> cfk_parent(a,b) *");
                        })
                ),
            Row(
                    "realdb-rebuild-composite-fk-add",
                    "[Integration] SQLite 同期: 複合外部キーの追加・削除がテーブル再構築で反映される",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                    s.Fk(
                        "cfk_parent",
                        "cfk_child",
                        "FK_cfk_child_cfk_parent",
                        ("a", "a_ref"),
                        ("b", "b_ref")
                    )
                )
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(RealSqliteScenarios.CompositeParentChildSql(withForeignKey: false))
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Script.Contains(RealSqliteScenarios.CompositeForeignKeyClause);
                            e.After.Count("fk *", 1);
                            e.After.Single("fk cfk_child * (a_ref,b_ref) -> cfk_parent(a,b) *");
                        })
                ),
            Row(
                    "realdb-rebuild-composite-fk-drop",
                    "[Integration] SQLite 同期: 複合外部キーの追加・削除がテーブル再構築で反映される",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Relationships.Clear())
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(RealSqliteScenarios.CompositeParentChildSql(withForeignKey: true))
                        .Expect(e =>
                        {
                            e.Before.Count("fk *", 1);
                            e.Outcome.Exact("committed");
                            e.After.Absent("fk *");
                        })
                ),
            Row(
                    "realdb-rebuild-warns-and-drops-column-attributes",
                    "[Integration] SQLite 同期: 再構築で失われる列属性を警告し、実際に失われる",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("item", "note").DataType = "VARCHAR(50)")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"item\" ("
                                + "\"id\" INTEGER PRIMARY KEY AUTOINCREMENT, "
                                + "\"qty\" INTEGER NOT NULL DEFAULT 7, "
                                + "\"note\" TEXT NULL"
                                + ");"
                                + "INSERT INTO \"item\" (\"qty\", \"note\") VALUES (1, 'a');"
                        )
                        .Probe("schema")
                        .Expect(e =>
                        {
                            e.ProbeBefore("schema").Single("schema table item *");
                            e.Warnings.Count("TableRebuildDropsColumnAttribute(*", 1);
                            e.Warnings.Single(
                                "TableRebuildDropsColumnAttribute(item): AUTOINCREMENT, DEFAULT"
                            );
                            e.Outcome.Exact("committed");
                            e.Probe("schema").Single("schema table item * sql=*VARCHAR(50)*");
                            e.Probe("schema")
                                .Absent([
                                    .. RealSqliteScenarios.RebuildAttributeWords.Select(w =>
                                        $"schema table item *{w}*"
                                    ),
                                ]);
                        })
                ),
            Row(
                    "realdb-rebuild-warns-table-options-and-constraint-clauses",
                    "[Integration] SQLite 同期: WITHOUT ROWID・STRICT・DEFERRABLE・ON CONFLICT も再構築で失われることを警告する",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("w", "note").DataType = "INT")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"p\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_p\" PRIMARY KEY (\"id\"));"
                                + "CREATE TABLE \"w\" ("
                                + "\"id\" INTEGER NOT NULL, "
                                + "\"p_id\" INTEGER NULL, "
                                + "\"note\" TEXT NOT NULL ON CONFLICT ABORT, "
                                + "PRIMARY KEY (\"id\"), "
                                + "FOREIGN KEY (\"p_id\") REFERENCES \"p\" (\"id\") DEFERRABLE INITIALLY DEFERRED"
                                + ") WITHOUT ROWID, STRICT;"
                                + "INSERT INTO \"p\" (\"id\") VALUES (1);"
                                + "INSERT INTO \"w\" (\"id\", \"p_id\", \"note\") VALUES (1, 1, 'a');"
                        )
                        .Probe("schema")
                        .Expect(e =>
                        {
                            e.Warnings.Count("TableRebuildDropsColumnAttribute(*", 1);
                            e.Warnings.Single(
                                "TableRebuildDropsColumnAttribute(w): ON CONFLICT, DEFERRABLE, WITHOUT ROWID, STRICT"
                            );
                            e.Outcome.Exact("committed");
                            e.Probe("schema").Single("schema table w *");
                            e.Probe("schema")
                                .Absent(
                                    "schema table w *WITHOUT ROWID*",
                                    "schema table w *STRICT*",
                                    "schema table w *DEFERRABLE*",
                                    "schema table w *ON CONFLICT*"
                                );
                        })
                ),
        ];

    /// <summary>別の Guid の図での再構築の合成（一意制約・主キー・外部キー）と、選ばなかった変更・依存の欠け</summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> RealSqliteKeyRows() =>
        [
            Row(
                    "realdb-rebuild-alter-column-keeps-unique",
                    "[Integration] SQLite 同期: 別 Guid の図で列の型を変えても一意制約は再構築後に残る",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("uq_keep", "sku").DataType = "VARCHAR(50)")
                .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterColumn))
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"uq_keep\" ("
                                + "\"id\" INTEGER NOT NULL, \"sku\" TEXT NOT NULL, "
                                + "CONSTRAINT \"PK_uq_keep\" PRIMARY KEY (\"id\"), UNIQUE (\"sku\"));"
                                + "INSERT INTO \"uq_keep\" (\"id\", \"sku\") VALUES (1, 'A');"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.After.Single("col uq_keep.sku VARCHAR(50) *");
                            e.After.Count("uq uq_keep *", 1);
                            e.After.Single("uq uq_keep * (sku)");
                        })
                ),
            Row(
                    "realdb-rebuild-alter-column-keeps-composite-pk-order",
                    "[Integration] SQLite 同期: 別 Guid の図で複合主キーの列の型を変えても主キーの順序は変わらない",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("pk_order", "a").DataType = "VARCHAR(10)")
                .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterColumn))
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"pk_order\" ("
                                + "\"a\" TEXT NOT NULL, \"b\" TEXT NOT NULL, \"v\" TEXT NULL, "
                                + "CONSTRAINT \"PK_pk_order\" PRIMARY KEY (\"a\", \"b\"));"
                                + "INSERT INTO \"pk_order\" (\"a\", \"b\", \"v\") VALUES ('x', 'y', 'z');"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.After.Single("pk pk_order (a,b)");
                        })
                ),
            Row(
                    "realdb-rebuild-alter-column-without-pk-selection-keeps-pk",
                    "[Integration] SQLite 同期: 主キー変更を選ばずに列の型だけを変えても主キーは変わらない",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    var code = s.Col("pk_keep", "code");
                    code.DataType = "VARCHAR(20)";
                    code.IsPrimaryKey = true;
                })
                .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterColumn))
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"pk_keep\" ("
                                + "\"id\" INTEGER NOT NULL, \"code\" TEXT NOT NULL, "
                                + "CONSTRAINT \"PK_pk_keep\" PRIMARY KEY (\"id\"));"
                                + "INSERT INTO \"pk_keep\" (\"id\", \"code\") VALUES (1, 'A');"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.After.Single("col pk_keep.code VARCHAR(20) *");
                            e.After.Single("pk pk_keep (id)");
                        })
                ),
            Row(
                    "realdb-rebuild-add-pk-column-without-pk-selection-keeps-pk",
                    "[Integration] SQLite 同期: 主キー変更を選ばずに主キー指定の列を追加しても主キーは変わらない",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s.Col("pk_add", "note").DataType = "VARCHAR(10)";
                    s["pk_add"].Columns.Add(ExpectationSchema.Pk("k2", "TEXT"));
                })
                .Select(items =>
                    RealScenarios.SelectKinds(
                        items,
                        SchemaDiffKind.AlterColumn,
                        SchemaDiffKind.AddColumn
                    )
                )
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"pk_add\" ("
                                + "\"id\" INTEGER NOT NULL, \"note\" TEXT NULL, "
                                + "CONSTRAINT \"PK_pk_add\" PRIMARY KEY (\"id\"));"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.After.Contains("col pk_add.k2 *");
                            e.After.Single("pk pk_add (id)");
                        })
                ),
            Row(
                    "realdb-rebuild-alter-referenced-pk-warns-candidate-key-loss",
                    "[Integration] SQLite 同期: 参照される主キーの付け替えで候補キーを失う外部キーを警告する",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s.Col("ck_parent", "id").IsPrimaryKey = false;
                    s.Col("ck_parent", "code").IsPrimaryKey = true;
                    s["ck_parent"].PrimaryKeyColumnIds = [];
                })
                .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterPrimaryKey))
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"ck_parent\" ("
                                + "\"id\" INTEGER NOT NULL, \"code\" TEXT NOT NULL, "
                                + "CONSTRAINT \"PK_ck_parent\" PRIMARY KEY (\"id\"));"
                                + "CREATE TABLE \"ck_child\" ("
                                + "\"id\" INTEGER NOT NULL, \"parent_id\" INTEGER NOT NULL, "
                                + "CONSTRAINT \"PK_ck_child\" PRIMARY KEY (\"id\"), "
                                + "CONSTRAINT \"FK_ck_child_ck_parent\" FOREIGN KEY (\"parent_id\") "
                                + "REFERENCES \"ck_parent\" (\"id\"));"
                                + "INSERT INTO \"ck_parent\" (\"id\", \"code\") VALUES (1, 'A');"
                                + "INSERT INTO \"ck_child\" (\"id\", \"parent_id\") VALUES (1, 1);"
                        )
                        .Expect(e =>
                        {
                            e.Warnings.Count("ForeignKeyRebuildMayLoseCandidateKey(*", 1);
                            e.Warnings.Single(
                                "ForeignKeyRebuildMayLoseCandidateKey(ck_child): FK_ck_child_ck_parent*"
                            );
                            e.Outcome.Exact("failed: *");
                            e.After.Single("pk ck_parent (id)");
                        })
                ),
            Row(
                    "realdb-rebuild-alter-fk-replaces-fk",
                    "[Integration] SQLite 同期: 参照アクションの変更は外部キー変更として 1 本に作り直される",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                    s.Relationships[0].OnDelete = ForeignKeyReferentialAction.Cascade
                )
                .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterForeignKey))
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"fa_parent\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_fa_parent\" PRIMARY KEY (\"id\"));"
                                + "CREATE TABLE \"fa_child\" ("
                                + "\"id\" INTEGER NOT NULL, \"parent_id\" INTEGER NOT NULL, "
                                + "CONSTRAINT \"PK_fa_child\" PRIMARY KEY (\"id\"), "
                                + "FOREIGN KEY (\"parent_id\") REFERENCES \"fa_parent\" (\"id\"));"
                                + "INSERT INTO \"fa_parent\" (\"id\") VALUES (1);"
                                + "INSERT INTO \"fa_child\" (\"id\", \"parent_id\") VALUES (1, 1);"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            RealSqliteScenarios.SingleRebuild(e);
                            e.Rebuilds.Count("* fk *", 1);
                            e.After.Count("fk *", 1);
                            e.After.Single("fk fa_child * del=Cascade *");
                        })
                ),
            DropParentTableOnlyRow(childHasRows: true),
            DropParentTableOnlyRow(childHasRows: false),
            PrimaryKeyOnNewColumnRow(selectAddColumn: false),
            PrimaryKeyOnNewColumnRow(selectAddColumn: true),
            Row(
                    "realdb-fk-to-unselected-new-table-skipped-with-warning",
                    "[Integration] SQLite 同期: 選んでいない新しい表を参照する外部キーは外して警告する",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s.Table("np_parent", ExpectationSchema.Pk("id", "INTEGER"));
                    s["np_child"].Columns.Add(ExpectationSchema.Nullable("parent_id", "INTEGER"));
                    s.Fk("np_parent", "np_child", null, ("id", "parent_id"));
                })
                .Select(items =>
                    RealScenarios.SelectKinds(
                        items,
                        SchemaDiffKind.AddColumn,
                        SchemaDiffKind.AddForeignKey
                    )
                )
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"np_child\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_np_child\" PRIMARY KEY (\"id\"));"
                                + "INSERT INTO \"np_child\" (\"id\") VALUES (1);"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Exact("*: FK_np_child_np_parent (np_parent)");
                            e.After.Absent("import-warning *", "fk *");
                            e.After.Count("table *", 1);
                            e.After.Single("table np_child");
                        })
                ),
            Row(
                    "realdb-rebuild-alter-one-of-duplicated-fks-keeps-other",
                    "[Integration] SQLite 同期: 同じ列ペアの外部キー 2 本のうち 1 本だけ変えても、もう 1 本は残る",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                    s
                        .Relationships.Single(r =>
                            r.OnDelete == ForeignKeyReferentialAction.NoAction
                        )
                        .OnUpdate = ForeignKeyReferentialAction.Cascade
                )
                .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterForeignKey))
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"dp_parent\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_dp_parent\" PRIMARY KEY (\"id\"));"
                                + "CREATE TABLE \"dp_child\" ("
                                + "\"id\" INTEGER NOT NULL, \"parent_id\" INTEGER NOT NULL, "
                                + "CONSTRAINT \"PK_dp_child\" PRIMARY KEY (\"id\"), "
                                + "FOREIGN KEY (\"parent_id\") REFERENCES \"dp_parent\" (\"id\"), "
                                + "FOREIGN KEY (\"parent_id\") REFERENCES \"dp_parent\" (\"id\") ON DELETE CASCADE);"
                                + "INSERT INTO \"dp_parent\" (\"id\") VALUES (1);"
                                + "INSERT INTO \"dp_child\" (\"id\", \"parent_id\") VALUES (1, 1);"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.After.Count("fk *", 2);
                            e.After.Single(
                                "fk * del=NoAction upd=Cascade",
                                "fk * del=Cascade upd=NoAction"
                            );
                        })
                ),
            Row(
                    "realdb-unique-on-pk-folded-no-repeat",
                    "[Integration] SQLite 同期: 主キーと同じ列集合の一意制約は差分にならず、同期を繰り返しても差分が出ない",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Unique("uk_item", "UQ_uk_item_id", "id"))
                .Select(RealSqliteScenarios.SelectSelectable)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"uk_item\" (\"id\" INTEGER NOT NULL, \"name\" TEXT, CONSTRAINT \"PK_uk_item\" PRIMARY KEY (\"id\"));"
                        )
                        .Expect(e =>
                        {
                            e.Diff.Empty();
                            e.Rebuilds.Empty();
                            e.Outcome.Exact("committed");
                            e.AfterDiff.Empty();
                            e.After.Absent("uq *");
                        })
                ),
            Row(
                    "realdb-dotted-table-name-warns-and-fails",
                    "[Integration] SQLite 同期: ドットを含む表名は警告され、添付していないデータベースの表として失敗する",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Table("sales.items", ExpectationSchema.Pk("id", "INTEGER")))
                .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AddTable))
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"plain\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_plain\" PRIMARY KEY (\"id\"));"
                        )
                        .Expect(e =>
                        {
                            e.Warnings.Count("SchemaQualifiedTableName(*", 1);
                            e.Warnings.Single("SchemaQualifiedTableName(sales.items)*");
                            e.Outcome.Exact("failed: *unknown database*");
                        })
                ),
        ];

    /// <summary>親の表だけを消す同期（子に行があるか）</summary>
    private static ScenarioRow<SyncPlanExpectationInput> DropParentTableOnlyRow(
        bool childHasRows
    ) =>
        Row(
                "realdb-drop-parent-only-rebuilds-child-without-fk-"
                    + (childHasRows ? "with-rows" : "without-rows"),
                "[Integration] SQLite 同期: 親の表だけを消しても、子の表を作り直して外部キーを外す",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                s.Entities.RemoveAll(e => e.TableName == "vp_parent");
                s.Relationships.Clear();
            })
            .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.DropTable))
            .OnRealDatabase(r =>
                r.LiveSql(
                        "CREATE TABLE \"vp_parent\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_vp_parent\" PRIMARY KEY (\"id\"));"
                            + "CREATE TABLE \"vp_child\" ("
                            + "\"id\" INTEGER NOT NULL, \"parent_id\" INTEGER NOT NULL, "
                            + "CONSTRAINT \"PK_vp_child\" PRIMARY KEY (\"id\"), "
                            + "FOREIGN KEY (\"parent_id\") REFERENCES \"vp_parent\" (\"id\"));"
                            + "INSERT INTO \"vp_parent\" (\"id\") VALUES (1);"
                            + (
                                childHasRows
                                    ? "INSERT INTO \"vp_child\" (\"id\", \"parent_id\") VALUES (1, 1);"
                                    : string.Empty
                            )
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        RealSqliteScenarios.SingleRebuild(e);
                        e.Rebuilds.Single("vp_child rebuild");
                        e.After.Absent("import-warning *", "fk *");
                        e.After.Count("table *", 1);
                        e.After.Single("table vp_child");
                    })
            );

    /// <summary>新しい列を主キーにする変更（列の追加も選ぶか）</summary>
    private static ScenarioRow<SyncPlanExpectationInput> PrimaryKeyOnNewColumnRow(
        bool selectAddColumn
    ) =>
        Row(
                "realdb-pk-on-new-column-"
                    + (
                        selectAddColumn
                            ? "with-add-column-applies"
                            : "without-add-column-is-excluded"
                    ),
                "[Integration] SQLite 同期: 新しい列を主キーにする変更は、列の追加を選ばなければ外して警告する",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                var c = ExpectationSchema.NotNull("c", "INTEGER");
                s["pk_part"].Columns.Add(c);
                s.Col("pk_part", "a").IsPrimaryKey = false;
                s.Col("pk_part", "b").IsPrimaryKey = true;
                c.IsPrimaryKey = true;
                s.PrimaryKeyOrder("pk_part", "b", "c");
            })
            .Select(items =>
                RealScenarios.SelectKinds(
                    items,
                    selectAddColumn
                        ? [SchemaDiffKind.AlterPrimaryKey, SchemaDiffKind.AddColumn]
                        : [SchemaDiffKind.AlterPrimaryKey]
                )
            )
            .OnRealDatabase(r =>
                r.LiveSql(
                        "CREATE TABLE \"pk_part\" (\"a\" INTEGER NOT NULL, \"b\" INTEGER NOT NULL, "
                            + "CONSTRAINT \"PK_pk_part\" PRIMARY KEY (\"a\"));"
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");

                        if (selectAddColumn)
                        {
                            e.Warnings.Empty();
                            e.After.Single("pk pk_part (b,c)");
                        }
                        else
                        {
                            e.Warnings.Exact("*: PRIMARY KEY (pk_part.c)");
                            e.After.Single("pk pk_part (a)");
                        }
                    })
            );

    /// <summary>作り直す表を参照するビュー・同期の前から在る外部キー違反と再構築</summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> RealSqliteViewRows() =>
        [
            Row(
                    "realdb-rebuild-with-dependent-view-succeeds",
                    "[Integration] SQLite 同期: 作り直す表を参照するビューがあっても再構築が成功しビューは新しい表を指す",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("vw_item", "note").DataType = "VARCHAR(50)")
                .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterColumn))
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"vw_item\" (\"id\" INTEGER NOT NULL, \"note\" TEXT NULL, CONSTRAINT \"PK_vw_item\" PRIMARY KEY (\"id\"));"
                                + "INSERT INTO \"vw_item\" (\"id\", \"note\") VALUES (1, 'a');"
                                + "CREATE VIEW \"vw_notes\" AS SELECT \"id\", \"note\" FROM \"vw_item\";"
                        )
                        // もともと壊れているビュー（実行器は壊れたビューの増加を断るので、検査を通さずに作る）と、
                        // 作り直す表へ書き込む別の表のトリガー
                        .RawSetup(
                            "CREATE VIEW \"vw_pre_broken\" AS SELECT \"x\" FROM \"no_such_table\";"
                                + "CREATE TABLE \"vw_log\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_vw_log\" PRIMARY KEY (\"id\"));"
                                + "CREATE TRIGGER \"trg_vw_log\" AFTER INSERT ON \"vw_log\" BEGIN "
                                + "INSERT INTO \"vw_item\" (\"id\", \"note\") VALUES (NEW.\"id\" + 100, 'from trigger'); END;"
                        )
                        .Query("view", "SELECT COUNT(*) FROM \"vw_notes\" WHERE \"note\" = 'a';")
                        .Query("trigger-insert", "INSERT INTO \"vw_log\" (\"id\") VALUES (1);")
                        .Query(
                            "view-after-trigger",
                            "SELECT COUNT(*) FROM \"vw_notes\" WHERE \"note\" = 'from trigger';"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Probe("view").Exact("1");
                            e.Probe("trigger-insert").Empty();
                            e.Probe("view-after-trigger").Exact("1");
                            e.After.Single("col vw_item.note VARCHAR(50) *");
                        })
                ),
            Row(
                    "realdb-existing-fk-violations-unrelated-add-column-succeeds",
                    "[Integration] SQLite 同期: 既存の外部キー違反があっても無関係な同期は成功し、違反が増えるときだけ失敗する",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                    s["ov_parent"].Columns.Add(ExpectationSchema.Nullable("memo", "TEXT"))
                )
                .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AddColumn))
                .OnRealDatabase(r =>
                    r.LiveSql(RealSqliteScenarios.ExistingViolationTablesSql(afterEarlierSyncs: 0))
                        .RawSetup(RealSqliteScenarios.ExistingViolationRowsSql)
                        .Expect(e => e.Outcome.Exact("committed"))
                ),
            Row(
                    "realdb-existing-fk-violations-child-rebuild-succeeds",
                    "[Integration] SQLite 同期: 既存の外部キー違反があっても無関係な同期は成功し、違反が増えるときだけ失敗する",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("ov_child", "note").DataType = "VARCHAR(20)")
                .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterColumn))
                .OnRealDatabase(r =>
                    r.LiveSql(RealSqliteScenarios.ExistingViolationTablesSql(afterEarlierSyncs: 1))
                        .RawSetup(RealSqliteScenarios.ExistingViolationRowsSql)
                        .Expect(e => e.Outcome.Exact("committed"))
                ),
            Row(
                    "realdb-existing-fk-violations-new-violation-fails",
                    "[Integration] SQLite 同期: 既存の外部キー違反があっても無関係な同期は成功し、違反が増えるときだけ失敗する",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Fk("ov_parent", "ov_other", null, ("id", "ref")))
                .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AddForeignKey))
                .OnRealDatabase(r =>
                    r.LiveSql(RealSqliteScenarios.ExistingViolationTablesSql(afterEarlierSyncs: 2))
                        .RawSetup(RealSqliteScenarios.ExistingViolationRowsSql)
                        .ExpectsUnwarnedFailure(
                            "データの都合：親の無い行（ov_other.ref=999）への外部キーの追加は、計画が予言できないデータの都合で foreign_key_check が断る"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("failed: *ov_other*");
                            e.Unchanged();
                        })
                ),
            // ビューが読む列の削除は外して名指しし、同じ表の型の変更は流す（作り直しでビューが読めなくなると実行器が同期ごと巻き戻すので、
            // 計画の段で外す＝src/QuickER.Provider/CLAUDE.md「テーブル再構築の合成」のビューの段）
            Row(
                    "realdb-view-reading-dropped-column-excludes-drop-and-applies-type-change",
                    "[Integration] SQLite 同期: ビューが読む列の削除は外してビューを名指しし、同じ表の型の変更はコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s["vw_item"].Columns.RemoveAll(c => c.Name == "note");
                    s.Col("vw_item", "extra").DataType = "INTEGER";
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            ViewItemSql
                                + "CREATE VIEW \"vw_notes\" AS SELECT \"id\", \"note\" FROM \"vw_item\";"
                        )
                        .Query("view", "SELECT COUNT(*) FROM \"vw_notes\" WHERE \"note\" = 'a';")
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single("TableChangeBreaksDependentView(vw_item): vw_notes");
                            e.Excluded.Exact("DropColumn vw_item.note");
                            e.After.Contains("col vw_item.note *");
                            e.After.Single("col vw_item.extra INTEGER *");
                            e.Probe("view").Exact("1");
                        })
                ),
            // SELECT * のビューは列が減るだけで読める（偽の警告を出さない）
            Row(
                    "realdb-view-select-star-drop-column-is-not-named",
                    "[Integration] SQLite 同期: SELECT * のビューが読む表の列の削除は名指しせずにコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["vw_item"].Columns.RemoveAll(c => c.Name == "note"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ViewItemSql + "CREATE VIEW \"vw_all\" AS SELECT * FROM \"vw_item\";")
                        .Query("view", "SELECT COUNT(*) FROM \"vw_all\";")
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableChangeBreaksDependentView*");
                            e.Excluded.Empty();
                            e.After.Absent("col vw_item.note *");
                            e.Probe("view").Exact("1");
                        })
                ),
            // 列の並びを書いた SELECT * のビューは、列を足すと列の数が合わなくなる
            Row(
                    "realdb-view-star-with-column-list-add-column-is-excluded",
                    "[Integration] SQLite 同期: 列の並びを書いた SELECT * のビューが読む表への列の追加は外してビューを名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                    s["vw_item"].Columns.Add(ExpectationSchema.Nullable("memo", "TEXT"))
                )
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ViewItemSql + ViewWithColumnListSql)
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single("TableChangeBreaksDependentView(vw_item): vw_listed");
                            e.Excluded.Exact("AddColumn vw_item.memo");
                            e.Unchanged();
                        })
                ),
            // 真ん中の列の名前の変更（消す＋足す）は列の数を変えないが、列の並びを書いた SELECT * のビューの読む位置を動かす（読めるまま別の列を読む）
            Row(
                    "realdb-view-star-with-column-list-rename-middle-column-is-excluded",
                    "[Integration] SQLite 同期: 列の並びを書いた SELECT * のビューが読む表の真ん中の列の名前の変更（消す＋足す）は外してビューを名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s["vw_item"].Columns.RemoveAll(c => c.Name == "note");
                    s["vw_item"].Columns.Add(ExpectationSchema.Nullable("note2", "TEXT"));
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ViewItemSql + ViewWithColumnListSql)
                        .Query("view", "SELECT * FROM \"vw_listed\";")
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableChangeBreaksDependentView*");
                            e.Warnings.Single(
                                "TableChangeShiftsPositionalDependent(vw_item): vw_listed"
                            );
                            e.Excluded.Unordered(
                                "DropColumn vw_item.note",
                                "AddColumn vw_item.note2"
                            );
                            e.Unchanged();
                            e.Probe("view").Exact("1 b=a c=7");
                        })
                )
                .Tagged(PositionalDependentTag()),
            // 末尾の列の名前の変更は位置を動かさないので、列の並びを書いた SELECT * のビューを名指ししない（数を変えない名前の変更を
            // 単独の変更の和で判定すると偽の警告になる形）
            Row(
                    "realdb-view-star-with-column-list-rename-last-column-is-not-named",
                    "[Integration] SQLite 同期: 列の並びを書いた SELECT * のビューが読む表の末尾の列の名前の変更（消す＋足す）は名指しせずにコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s["vw_item"].Columns.RemoveAll(c => c.Name == "extra");
                    s["vw_item"].Columns.Add(ExpectationSchema.Nullable("extra2", "TEXT"));
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ViewItemSql + ViewWithColumnListSql)
                        .Query("view", "SELECT * FROM \"vw_listed\";")
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableChangeBreaksDependentView*");
                            e.Warnings.Absent("TableChangeShiftsPositionalDependent*");
                            e.Excluded.Empty();
                            e.After.Contains("col vw_item.extra2 *");
                            e.Probe("view").Exact("1 b=a c=-");
                        })
                )
                .Tagged(PositionalDependentTag()),
            // 表の削除は、その表を読むビューを（列を読まない count(*) でも）読めなくする
            Row(
                    "realdb-view-reading-dropped-table-excludes-drop-table",
                    "[Integration] SQLite 同期: ビューが読む表の削除は外してビューを名指しし、ほかの表の削除はコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                    s.Entities.RemoveAll(t => t.TableName is "vw_item" or "vw_other")
                )
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            ViewItemSql
                                + "CREATE TABLE \"vw_other\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_vw_other\" PRIMARY KEY (\"id\"));"
                                + "CREATE VIEW \"vw_count\" AS SELECT count(*) AS \"n\" FROM \"vw_item\";"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single("TableChangeBreaksDependentView(vw_item): vw_count");
                            e.Excluded.Exact("DropTable vw_item");
                            e.After.Contains("table vw_item");
                            e.After.Absent("table vw_other");
                        })
                ),
            // 入れ子のビューも読めなくなる（基の表の列を読む内側のビューと、その上のビューの両方を名指しする）
            Row(
                    "realdb-view-nested-names-inner-and-outer-views",
                    "[Integration] SQLite 同期: ビューの上のビューも、基の表の列の削除で読めなくなるビューとして名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["vw_item"].Columns.RemoveAll(c => c.Name == "note"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            ViewItemSql
                                + "CREATE VIEW \"vw_inner\" AS SELECT \"id\", \"note\" FROM \"vw_item\";"
                                + "CREATE VIEW \"vw_outer\" AS SELECT * FROM \"vw_inner\";"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableChangeBreaksDependentView(vw_item): vw_inner, vw_outer"
                            );
                            e.Excluded.Exact("DropColumn vw_item.note");
                            e.Unchanged();
                        })
                ),
            // もとから読めないビュー（参照先の無いビュー）は数えない（実行器と同じく増えたときだけ見る）
            Row(
                    "realdb-view-already-broken-is-not-named",
                    "[Integration] SQLite 同期: もとから読めないビューは、列の削除でも名指しせずにコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["vw_item"].Columns.RemoveAll(c => c.Name == "note"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ViewItemSql)
                        // 参照先の無いビュー（実行器は壊れたビューの増加を断るので、検査を通さずに作る）
                        .RawSetup(
                            "CREATE VIEW \"vw_broken\" AS SELECT \"note\" FROM \"no_such_table\";"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableChangeBreaksDependentView*");
                            e.Excluded.Empty();
                            e.After.Absent("col vw_item.note *");
                        })
                ),
            // 仮想表（FTS5）と結合するビューも、取込が図に入れない仮想表ごと写して判定する
            Row(
                    "realdb-view-joining-virtual-table-is-named",
                    "[Integration] SQLite 同期: 取込が図に入れない仮想表と結合するビューも、読む列の削除で名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["vw_item"].Columns.RemoveAll(c => c.Name == "note"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            ViewItemSql
                                + "CREATE VIRTUAL TABLE \"vw_docs\" USING fts5(\"body\");"
                                + "CREATE VIEW \"vw_search\" AS SELECT \"vw_item\".\"id\", \"vw_item\".\"note\" FROM \"vw_item\" JOIN \"vw_docs\" ON \"vw_docs\".\"rowid\" = \"vw_item\".\"id\";"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single("TableChangeBreaksDependentView(vw_item): vw_search");
                            e.Excluded.Exact("DropColumn vw_item.note");
                            e.Unchanged();
                        })
                ),
        ];

    /// <summary>
    /// DB のトリガー（図に無い）が参照する表・列を作り直しで消す・足す形（作り直しはトリガーの本文を検証しないので、壊れたトリガーは
    /// 発火したときに初めて断られる＝src/QuickER.Provider/CLAUDE.md「テーブル再構築の合成」のトリガーの段）
    /// </summary>
    /// <remarks>
    /// 計画はトリガーを壊す表の列の削除・列の追加・表の削除を外して名指しし、同じ同期のほかの変更は流す。名指ししない形（偽の警告の側）も
    /// 並べる。トリガーが発火できるかは、汎用の表明 5d が同期の前後で比べ、探りの問い合わせが実際に発火させて確かめる。
    /// </remarks>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> RealSqliteTriggerRows() =>
        [
            // 別の表のトリガーが消す列へ書く（同期でトリガーが黙って壊れる元の形）。消す列の削除は外し、同じ表の型の変更はコミットする
            Row(
                    "realdb-trigger-other-table-writing-dropped-column-excludes-drop-and-applies-type-change",
                    "[Integration] SQLite 同期: 別の表のトリガーが書く列の削除は外してトリガーを名指しし、同じ表の型の変更はコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s["tr_item"].Columns.RemoveAll(c => c.Name == "note");
                    s.Col("tr_item", "extra").DataType = "INTEGER";
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            TriggerItemSql
                                + "CREATE TRIGGER \"trg_src_writes_note\" AFTER INSERT ON \"tr_src\" BEGIN "
                                + "UPDATE \"tr_item\" SET \"note\" = NEW.\"note\" WHERE \"id\" = NEW.\"id\"; END;"
                        )
                        .Query("fire", "INSERT INTO \"tr_src\" (\"id\", \"note\") VALUES (1, 'b');")
                        .Query("note", "SELECT \"note\" FROM \"tr_item\" WHERE \"id\" = 1;")
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableChangeBreaksDependentTrigger(tr_item): trg_src_writes_note"
                            );
                            e.Excluded.Exact("DropColumn tr_item.note");
                            e.After.Contains("col tr_item.note *");
                            e.After.Single("col tr_item.extra INTEGER *");
                            e.Probe("fire").Empty();
                            e.Probe("note").Exact("b");
                        })
                ),
            // 作り直す表自身のトリガーが NEW の消す列を読む（作り直しはトリガーを原文で作り直し、そのときも断られない）
            Row(
                    "realdb-trigger-same-table-reading-dropped-column-is-excluded",
                    "[Integration] SQLite 同期: 作り直す表自身のトリガーが読む列の削除は外してトリガーを名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["tr_item"].Columns.RemoveAll(c => c.Name == "note"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            TriggerItemSql
                                + "CREATE TRIGGER \"trg_item_logs_note\" AFTER INSERT ON \"tr_item\" BEGIN "
                                + "INSERT INTO \"tr_log\" (\"msg\") VALUES (NEW.\"note\"); END;"
                        )
                        .Query("fire", "INSERT INTO \"tr_item\" (\"id\") VALUES (2);")
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableChangeBreaksDependentTrigger(tr_item): trg_item_logs_note"
                            );
                            e.Excluded.Exact("DropColumn tr_item.note");
                            e.Unchanged();
                            e.Probe("fire").Empty();
                        })
                ),
            // 列の並びを書かない INSERT のトリガーは、列を足すと値の数が合わなくなる（ビューの列の並びを書いた SELECT * と同じ形）
            Row(
                    "realdb-trigger-insert-without-column-list-add-column-is-excluded",
                    "[Integration] SQLite 同期: 列の並びを書かずに表へ挿入するトリガーがあると、その表への列の追加は外してトリガーを名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                    s["tr_item"].Columns.Add(ExpectationSchema.Nullable("memo", "TEXT"))
                )
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            TriggerItemSql
                                + "CREATE TRIGGER \"trg_src_copies_row\" AFTER INSERT ON \"tr_src\" BEGIN "
                                + "INSERT INTO \"tr_item\" VALUES (NEW.\"id\" + 100, NEW.\"note\", NULL); END;"
                        )
                        .Query("fire", "INSERT INTO \"tr_src\" (\"id\", \"note\") VALUES (1, 'b');")
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableChangeBreaksDependentTrigger(tr_item): trg_src_copies_row"
                            );
                            e.Excluded.Exact("AddColumn tr_item.memo");
                            e.Unchanged();
                            e.Probe("fire").Empty();
                        })
                ),
            // 別の表のトリガーが消す表を読む（列を読まない count(*) でも）。ほかの表の削除はコミットする
            Row(
                    "realdb-trigger-reading-dropped-table-excludes-drop-table",
                    "[Integration] SQLite 同期: 別の表のトリガーが読む表の削除は外してトリガーを名指しし、ほかの表の削除はコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                    s.Entities.RemoveAll(t => t.TableName is "tr_item" or "tr_other")
                )
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            TriggerItemSql
                                + "CREATE TABLE \"tr_other\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_tr_other\" PRIMARY KEY (\"id\"));"
                                + "CREATE TRIGGER \"trg_src_counts_items\" AFTER INSERT ON \"tr_src\" BEGIN "
                                + "INSERT INTO \"tr_log\" (\"msg\") SELECT count(*) FROM \"tr_item\"; END;"
                        )
                        .Query("fire", "INSERT INTO \"tr_src\" (\"id\", \"note\") VALUES (1, 'b');")
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableChangeBreaksDependentTrigger(tr_item): trg_src_counts_items"
                            );
                            e.Excluded.Exact("DropTable tr_item");
                            e.After.Contains("table tr_item");
                            e.After.Absent("table tr_other");
                            e.Probe("fire").Empty();
                        })
                ),
            // ビューの INSTEAD OF のトリガーが消す列へ書く（取込はビューのトリガーを補助オブジェクトに入れないが、判定はすべてのトリガーを写す）
            Row(
                    "realdb-trigger-instead-of-on-view-writing-dropped-column-is-named",
                    "[Integration] SQLite 同期: ビューの INSTEAD OF のトリガーが書く列の削除は外してトリガーを名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["tr_item"].Columns.RemoveAll(c => c.Name == "note"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            TriggerItemSql
                                + "CREATE VIEW \"tr_src_view\" AS SELECT \"id\", \"note\" FROM \"tr_src\";"
                                + "CREATE TRIGGER \"trg_view_writes_note\" INSTEAD OF INSERT ON \"tr_src_view\" BEGIN "
                                + "UPDATE \"tr_item\" SET \"note\" = NEW.\"note\" WHERE \"id\" = NEW.\"id\"; END;"
                        )
                        .Query(
                            "fire",
                            "INSERT INTO \"tr_src_view\" (\"id\", \"note\") VALUES (1, 'b');"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableChangeBreaksDependentTrigger(tr_item): trg_view_writes_note"
                            );
                            e.Excluded.Exact("DropColumn tr_item.note");
                            e.Unchanged();
                            e.Probe("fire").Empty();
                        })
                ),
            // ほかの列だけを読むトリガーは、列の削除で壊れない（偽の警告を出さない）
            Row(
                    "realdb-trigger-reading-other-column-drop-column-is-not-named",
                    "[Integration] SQLite 同期: トリガーが読まない列の削除は名指しせずにコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["tr_item"].Columns.RemoveAll(c => c.Name == "note"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            TriggerItemSql
                                + "CREATE TRIGGER \"trg_src_reads_extra\" AFTER INSERT ON \"tr_src\" BEGIN "
                                + "INSERT INTO \"tr_log\" (\"msg\") SELECT \"extra\" FROM \"tr_item\" WHERE \"id\" = NEW.\"id\"; END;"
                        )
                        .Query("fire", "INSERT INTO \"tr_src\" (\"id\", \"note\") VALUES (1, 'b');")
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableChangeBreaksDependentTrigger*");
                            e.Excluded.Empty();
                            e.After.Absent("col tr_item.note *");
                            e.Probe("fire").Empty();
                        })
                ),
            // UPDATE OF の列が無くなったトリガーは二度と発火しないだけで、表への書き込みを断らない
            Row(
                    "realdb-trigger-update-of-dropped-column-is-not-named",
                    "[Integration] SQLite 同期: UPDATE OF の列の削除は、トリガーが発火しなくなるだけなので名指しせずにコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["tr_item"].Columns.RemoveAll(c => c.Name == "note"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            TriggerItemSql
                                + "CREATE TRIGGER \"trg_item_update_of_note\" AFTER UPDATE OF \"note\" ON \"tr_item\" BEGIN "
                                + "INSERT INTO \"tr_log\" (\"msg\") VALUES ('updated'); END;"
                        )
                        .Query("write", "UPDATE \"tr_item\" SET \"extra\" = 'z';")
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableChangeBreaksDependentTrigger*");
                            e.Excluded.Empty();
                            e.After.Absent("col tr_item.note *");
                            e.Probe("write").Empty();
                        })
                ),
            // 表の削除は、その表自身のトリガーを表と一緒に消す（壊れたのではない）
            Row(
                    "realdb-trigger-same-table-drop-table-is-not-named",
                    "[Integration] SQLite 同期: 表自身のトリガーは表の削除で一緒に消えるので、名指しせずにコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Entities.RemoveAll(t => t.TableName == "tr_item"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            TriggerItemSql
                                + "CREATE TRIGGER \"trg_item_logs_note\" AFTER INSERT ON \"tr_item\" BEGIN "
                                + "INSERT INTO \"tr_log\" (\"msg\") VALUES (NEW.\"note\"); END;"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableChangeBreaksDependentTrigger*");
                            e.Excluded.Empty();
                            e.After.Absent("table tr_item");
                        })
                ),
            // UPSERT の的（主キー）は、列を足す作り直しでも残る（判定の写しが置き換えの表へキーを写さないと偽の警告になる形）
            Row(
                    "realdb-trigger-upsert-on-primary-key-add-column-is-not-named",
                    "[Integration] SQLite 同期: 主キーを的にする UPSERT のトリガーは、列の追加で壊れないので名指しせずにコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                    s["tr_item"].Columns.Add(ExpectationSchema.Nullable("memo", "TEXT"))
                )
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            TriggerItemSql
                                + "CREATE TRIGGER \"trg_src_upserts_item\" AFTER INSERT ON \"tr_src\" BEGIN "
                                + "INSERT INTO \"tr_item\" (\"id\", \"extra\") VALUES (NEW.\"id\", 'u') "
                                + "ON CONFLICT (\"id\") DO UPDATE SET \"extra\" = 'u2'; END;"
                        )
                        .Query("fire", "INSERT INTO \"tr_src\" (\"id\", \"note\") VALUES (1, 'b');")
                        .Query("extra", "SELECT \"extra\" FROM \"tr_item\" WHERE \"id\" = 1;")
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableChangeBreaksDependentTrigger*");
                            e.Excluded.Empty();
                            e.After.Contains("col tr_item.memo *");
                            e.Probe("fire").Empty();
                            e.Probe("extra").Exact("u2");
                        })
                ),
            // もとから発火できないトリガー（参照先の無い列）は数えない（実行器と同じく増えたときだけ見る）
            Row(
                    "realdb-trigger-already-broken-is-not-named",
                    "[Integration] SQLite 同期: もとから発火できないトリガーは、列の削除でも名指しせずにコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["tr_item"].Columns.RemoveAll(c => c.Name == "note"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(TriggerItemSql)
                        .RawSetup(
                            "CREATE TRIGGER \"trg_src_pre_broken\" AFTER INSERT ON \"tr_src\" BEGIN "
                                + "UPDATE \"tr_item\" SET \"no_such_column\" = NEW.\"note\"; END;"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableChangeBreaksDependentTrigger*");
                            e.Excluded.Empty();
                            e.After.Absent("col tr_item.note *");
                        })
                ),
            // 型の変更はトリガーを壊さない（列の名前の集合が変わらない）
            Row(
                    "realdb-trigger-type-change-of-written-column-is-not-named",
                    "[Integration] SQLite 同期: トリガーが書く列の型の変更は名指しせずにコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("tr_item", "note").DataType = "VARCHAR(50)")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            TriggerItemSql
                                + "CREATE TRIGGER \"trg_src_writes_note\" AFTER INSERT ON \"tr_src\" BEGIN "
                                + "UPDATE \"tr_item\" SET \"note\" = NEW.\"note\" WHERE \"id\" = NEW.\"id\"; END;"
                        )
                        .Query("fire", "INSERT INTO \"tr_src\" (\"id\", \"note\") VALUES (1, 'b');")
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableChangeBreaksDependentTrigger*");
                            e.Excluded.Empty();
                            e.After.Single("col tr_item.note VARCHAR(50) *");
                            e.Probe("fire").Empty();
                        })
                ),
            // 同じ同期が UPSERT の的の一意制約を外す。計画の段の写しは live のキーを持ったまま試す（列の名前の集合も変わらない）ので
            // 名指しせず、実行器の前後の比較が最後の守りとして巻き戻してトリガーを名指しする（docs の割り切り）
            Row(
                    "realdb-trigger-upsert-target-dropped-by-same-sync-rolls-back",
                    "[Integration] SQLite 同期: UPSERT の的の一意制約を外す同期は、トリガーが発火できなくなるので実行器が巻き戻してトリガーを名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["tr_keyed"].UniqueConstraints.Clear())
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            TriggerItemSql
                                + "CREATE TABLE \"tr_keyed\" (\"id\" INTEGER NOT NULL, \"code\" TEXT NOT NULL, \"hits\" INTEGER NULL, "
                                + "CONSTRAINT \"PK_tr_keyed\" PRIMARY KEY (\"id\"), CONSTRAINT \"UQ_tr_keyed_code\" UNIQUE (\"code\"));"
                                + "CREATE TRIGGER \"trg_src_upserts_code\" AFTER INSERT ON \"tr_src\" BEGIN "
                                + "INSERT INTO \"tr_keyed\" (\"id\", \"code\", \"hits\") VALUES (NEW.\"id\", NEW.\"note\", 1) "
                                + "ON CONFLICT (\"code\") DO UPDATE SET \"hits\" = \"hits\" + 1; END;"
                        )
                        .ExpectsUnwarnedFailure(
                            "割り切り：計画の段の判定の写しは、同じ同期の主キー・一意制約の変更を写さない（実行器の前後の比較が巻き戻して名指しする）"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("failed: *trg_src_upserts_code*");
                            e.Unchanged();
                        })
                ),
        ];

    /// <summary>
    /// 生成コードの双方向同期が端末の DB に作る補助の表（<c>quicker_sync_</c> で始まる表）と補助のトリガーがある DB の同期
    /// </summary>
    /// <remarks>
    /// 取込は補助の表を図に無い表として持ち帰らずに外す（図で表せない定義の種類 C7c・告知しない）ので、補助の表は差分に出ず、
    /// 全部を選んだ同期でも消えない。利用者の表に張った補助のトリガーは補助オブジェクトとして取り込み、再構築で作り直し、
    /// 計画の段のトリガーの判定にも入る（判定の写しには外した補助の表の原文も写す）。
    /// 目標の図は利用者の図なので補助の表を持たない（<see cref="WithoutSyncAuxiliaryTables"/>。取込が補助の表を持ち帰ると、
    /// 図に無い表の削除が差分に出る）。
    /// </remarks>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > RealSqliteSyncAuxiliaryRows() =>
        [
            // 図を変えない同期：補助の表は差分に出ず、行も残る
            Row(
                    "realdb-sync-aux-tables-are-not-diffed",
                    "[Integration] SQLite 同期: 双方向同期の補助の表は図に無い表として差分に出ず、図を変えない同期の後も行ごと残る",
                    DialectNames.Sqlite
                )
                .TargetFromLive(WithoutSyncAuxiliaryTables)
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(SyncAuxItemSql + SyncAuxTablesSql)
                        .Query("aux", SyncAuxStateQuery)
                        .Expect(e =>
                        {
                            e.Diff.Empty();
                            e.Outcome.Exact("committed");
                            e.Excluded.Empty();
                            e.AfterDiff.Empty();
                            e.Probe("aux").Exact(SyncAuxStateLines);
                        })
                ),
            // 全部を選んで図に無い利用者の表を消す同期：補助の表は消えない
            Row(
                    "realdb-sync-aux-tables-survive-select-all",
                    "[Integration] SQLite 同期: 全部を選んで利用者の表を消す同期でも、双方向同期の補助の表は差分に出ず行ごと残る",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    WithoutSyncAuxiliaryTables(s);
                    s.Entities.RemoveAll(t => t.TableName == "ax_gone");
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            SyncAuxItemSql
                                + SyncAuxTablesSql
                                + "CREATE TABLE \"ax_gone\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_ax_gone\" PRIMARY KEY (\"id\"));"
                                + "INSERT INTO \"ax_gone\" (\"id\") VALUES (1);"
                        )
                        .Query("aux", SyncAuxStateQuery)
                        .Expect(e =>
                        {
                            e.Diff.Exact("DropTable ax_gone*");
                            e.Outcome.Exact("committed");
                            e.Excluded.Empty();
                            e.After.Absent("table ax_gone");
                            e.Probe("aux").Exact(SyncAuxStateLines);
                        })
                ),
            // 補助のトリガーのある表の再構築：トリガーは作り直され、補助の表へ書き続ける
            Row(
                    "realdb-sync-aux-trigger-kept-by-rebuild",
                    "[Integration] SQLite 同期: 双方向同期の補助のトリガーのある表を作り直しても、トリガーは名指しされずに作り直されて補助の表へ書く",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    WithoutSyncAuxiliaryTables(s);
                    s.Col("ax_item", "extra").DataType = "INTEGER";
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            SyncAuxItemSql
                                + SyncAuxTablesSql
                                + "CREATE TRIGGER \"quicker_sync_trg_ax_item_ai\" AFTER INSERT ON \"ax_item\" BEGIN "
                                + "INSERT INTO quicker_sync_row (table_name, \"key\", dirty, deleted, change_seq) "
                                + "VALUES ('ax_item', NEW.\"id\", 1, 0, 2); END;"
                        )
                        .Query("trigger", "SELECT name FROM sqlite_master WHERE type = 'trigger';")
                        .Query("fire", "INSERT INTO \"ax_item\" (\"id\") VALUES (2);")
                        .Query("rows", "SELECT count(*) FROM quicker_sync_row;")
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableChangeBreaksDependentTrigger*");
                            e.Excluded.Empty();
                            e.After.Single("col ax_item.extra INTEGER *");
                            e.Probe("trigger").Exact("quicker_sync_trg_ax_item_ai");
                            e.Probe("fire").Empty();
                            e.Probe("rows").Exact("2");
                        })
                ),
            // 補助のトリガーが使う列の削除：補助の表を写しに入れて判定するので、列の削除を外してトリガーを名指しする
            Row(
                    "realdb-sync-aux-trigger-excludes-key-column-drop",
                    "[Integration] SQLite 同期: 双方向同期の補助のトリガーが使う列の削除は外してトリガーを名指しし、同じ表の型の変更はコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    WithoutSyncAuxiliaryTables(s);
                    s["ax_item"].Columns.RemoveAll(c => c.Name == "note");
                    s.Col("ax_item", "extra").DataType = "INTEGER";
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            SyncAuxItemSql
                                + SyncAuxTablesSql
                                + "CREATE TRIGGER \"quicker_sync_trg_ax_item_ai\" AFTER INSERT ON \"ax_item\" BEGIN "
                                + "INSERT INTO quicker_sync_row (table_name, \"key\", dirty, deleted, change_seq) "
                                + "VALUES ('ax_item', NEW.\"note\", 1, 0, 2); END;"
                        )
                        .Query(
                            "fire",
                            "INSERT INTO \"ax_item\" (\"id\", \"note\") VALUES (2, 'n');"
                        )
                        .Query("rows", "SELECT count(*) FROM quicker_sync_row;")
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableChangeBreaksDependentTrigger(ax_item): quicker_sync_trg_ax_item_ai"
                            );
                            e.Excluded.Exact("DropColumn ax_item.note");
                            e.After.Contains("col ax_item.note *");
                            e.After.Single("col ax_item.extra INTEGER *");
                            e.Probe("fire").Empty();
                            e.Probe("rows").Exact("2");
                        })
                ),
        ];

    /// <summary>
    /// DB の索引（図に無い・再構築が原文で作り直す）が読む列を作り直しで消す形（索引を作り直せず、同期は実行してから巻き戻る＝
    /// src/QuickER.Provider/CLAUDE.md「テーブル再構築の合成」の索引の段）
    /// </summary>
    /// <remarks>
    /// 計画は索引を作り直せなくする列の削除だけを外して名指しし、同じ表のほかの変更（型の変更・列の追加）は流す。名指ししない形
    /// （偽の警告の側）と、写しで同期の前から作れない索引（DB の外で登録した照合順序）を数えない形も並べる。
    /// </remarks>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> RealSqliteIndexRows() =>
        [
            // 索引が読む列の削除は外し、同じ表の型の変更はコミットする（索引はそのまま残る）
            Row(
                    "realdb-index-reading-dropped-column-excludes-drop-and-applies-type-change",
                    "[Integration] SQLite 同期: 索引が読む列の削除は外して索引を名指しし、同じ表の型の変更はコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s["ix_item"].Columns.RemoveAll(c => c.Name == "note");
                    s.Col("ix_item", "extra").DataType = "INTEGER";
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            IndexItemSql
                                + "CREATE INDEX \"ix_item_note\" ON \"ix_item\" (\"note\");"
                        )
                        .Query("index", IndexExistsSql("ix_item_note"))
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableChangeBreaksDependentIndex(ix_item): ix_item_note"
                            );
                            e.Excluded.Exact("DropColumn ix_item.note");
                            e.After.Contains("col ix_item.note *");
                            e.After.Single("col ix_item.extra INTEGER *");
                            e.Probe("index").Exact("1");
                        })
                ),
            // 式の索引も、式が読む列の削除で作り直せない
            Row(
                    "realdb-index-expression-reading-dropped-column-is-named",
                    "[Integration] SQLite 同期: 式の索引が読む列の削除は外して索引を名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["ix_item"].Columns.RemoveAll(c => c.Name == "note"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            IndexItemSql
                                + "CREATE INDEX \"ix_item_lower_note\" ON \"ix_item\" (lower(\"note\"));"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableChangeBreaksDependentIndex(ix_item): ix_item_lower_note"
                            );
                            e.Excluded.Exact("DropColumn ix_item.note");
                            e.Unchanged();
                        })
                ),
            // 部分索引の WHERE が読む列の削除も作り直せない（索引の列は別の列）
            Row(
                    "realdb-index-partial-where-reading-dropped-column-is-named",
                    "[Integration] SQLite 同期: 部分索引の WHERE が読む列の削除は外して索引を名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["ix_item"].Columns.RemoveAll(c => c.Name == "note"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            IndexItemSql
                                + "CREATE INDEX \"ix_item_extra_noted\" ON \"ix_item\" (\"extra\") WHERE \"note\" IS NOT NULL;"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableChangeBreaksDependentIndex(ix_item): ix_item_extra_noted"
                            );
                            e.Excluded.Exact("DropColumn ix_item.note");
                            e.Unchanged();
                        })
                ),
            // 複数列の索引は、先頭でない列の削除でも作り直せない
            Row(
                    "realdb-index-multi-column-with-dropped-column-not-leading-is-named",
                    "[Integration] SQLite 同期: 複数列の索引の先頭でない列の削除も外して索引を名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["ix_item"].Columns.RemoveAll(c => c.Name == "note"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            IndexItemSql
                                + "CREATE INDEX \"ix_item_extra_note\" ON \"ix_item\" (\"extra\", \"note\");"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableChangeBreaksDependentIndex(ix_item): ix_item_extra_note"
                            );
                            e.Excluded.Exact("DropColumn ix_item.note");
                            e.Unchanged();
                        })
                ),
            // 一意索引の列の名前の変更（消す＋足す）は、消す側だけを外し、足す側はコミットする
            Row(
                    "realdb-index-unique-on-renamed-column-excludes-drop-and-applies-add",
                    "[Integration] SQLite 同期: 一意索引の列の名前の変更は、列の削除だけを外して索引を名指しし、列の追加はコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s["ix_item"].Columns.RemoveAll(c => c.Name == "code");
                    s["ix_item"].Columns.Add(ExpectationSchema.Nullable("code2", "TEXT"));
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            IndexItemSql
                                + "CREATE UNIQUE INDEX \"ux_item_code\" ON \"ix_item\" (\"code\");"
                        )
                        .Query("index", IndexExistsSql("ux_item_code"))
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableChangeBreaksDependentIndex(ix_item): ux_item_code"
                            );
                            e.Excluded.Exact("DropColumn ix_item.code");
                            e.After.Contains("col ix_item.code *");
                            e.After.Contains("col ix_item.code2 *");
                            e.Probe("index").Exact("1");
                        })
                ),
            // 索引が読まない列の削除は名指ししない（偽の警告を出さない）
            Row(
                    "realdb-index-on-other-column-drop-column-is-not-named",
                    "[Integration] SQLite 同期: 索引が読まない列の削除は名指しせずにコミットし、索引は残る",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["ix_item"].Columns.RemoveAll(c => c.Name == "note"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            IndexItemSql
                                + "CREATE INDEX \"ix_item_extra\" ON \"ix_item\" (\"extra\");"
                        )
                        .Query("index", IndexExistsSql("ix_item_extra"))
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableChangeBreaksDependentIndex*");
                            e.Excluded.Empty();
                            e.After.Absent("col ix_item.note *");
                            e.Probe("index").Exact("1");
                        })
                ),
            // 索引が読む列の型の変更は名指ししない
            Row(
                    "realdb-index-type-change-of-indexed-column-is-not-named",
                    "[Integration] SQLite 同期: 索引が読む列の型の変更は名指しせずにコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("ix_item", "note").DataType = "VARCHAR(50)")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            IndexItemSql
                                + "CREATE INDEX \"ix_item_note\" ON \"ix_item\" (\"note\");"
                        )
                        .Query("index", IndexExistsSql("ix_item_note"))
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableChangeBreaksDependentIndex*");
                            e.Excluded.Empty();
                            e.After.Single("col ix_item.note VARCHAR(50) *");
                            e.Probe("index").Exact("1");
                        })
                ),
            // 索引のある表への列の追加は名指ししない
            Row(
                    "realdb-index-add-column-is-not-named",
                    "[Integration] SQLite 同期: 索引のある表への列の追加は名指しせずにコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                    s["ix_item"].Columns.Add(ExpectationSchema.Nullable("memo", "TEXT"))
                )
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            IndexItemSql
                                + "CREATE INDEX \"ix_item_note\" ON \"ix_item\" (\"note\");"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableChangeBreaksDependentIndex*");
                            e.Excluded.Empty();
                            e.After.Contains("col ix_item.memo *");
                        })
                ),
            // 表の削除は、その表の索引を表と一緒に消す（作り直さない）
            Row(
                    "realdb-index-drop-table-with-own-index-is-not-named",
                    "[Integration] SQLite 同期: 表の削除はその表の索引も一緒に消すので、名指しせずにコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Entities.RemoveAll(t => t.TableName == "ix_item"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            IndexItemSql
                                + "CREATE INDEX \"ix_item_note\" ON \"ix_item\" (\"note\");"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableChangeBreaksDependentIndex*");
                            e.Excluded.Empty();
                            e.After.Absent("table ix_item");
                        })
                ),
            // DB の外で登録した照合順序を使う索引は、判定の写しで同期の前から作れないので、列の削除が壊す索引としては数えない。
            // 実行器の接続にも登録が無いので、この表の作り直しは索引の作り直しで断られる。計画は作り直しの除外（DB の外の物）で外して
            // 名指しする（区切り IX の索引の警告とは別の警告）
            Row(
                    "realdb-index-with-collation-registered-outside-is-named-as-external",
                    "[Integration] SQLite 同期: DB の外で登録した照合順序を使う索引の表の列の削除は、DB の外の物の警告で外して名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["ix_item"].Columns.RemoveAll(c => c.Name == "note"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(IndexItemSql)
                        // 照合順序を登録した接続でだけ作れる（実行器の検査を通さずに作る）
                        .RawSetup(
                            "CREATE INDEX \"ix_item_extra_collated\" ON \"ix_item\" (\"extra\" COLLATE "
                                + SqliteSyncPlanFuzzDialect.TestCollation
                                + ");"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableChangeBreaksDependentIndex*");
                            e.Warnings.Single(
                                "TableRebuildBlockedByExternalDefinition(ix_item): INDEX ix_item_extra_collated COLLATE "
                                    + SqliteSyncPlanFuzzDialect.TestCollation
                            );
                            e.Excluded.Exact("DropColumn ix_item.note");
                            e.Unchanged();
                        })
                ),
        ];

    /// <summary>
    /// DB の外（アプリ）で登録した照合順序・関数を使う物（照合順序の索引・関数の索引・関数の仮想の生成列）のある DB を作り直す形
    /// （src/QuickER.Provider.Sqlite/CLAUDE.md「DB の外の照合順序・関数」）
    /// </summary>
    /// <remarks>
    /// 物は照合順序 <see cref="SqliteSyncPlanFuzzDialect.TestCollation"/> と関数 <see cref="SqliteSyncPlanFuzzDialect.TestFunction"/> を
    /// 登録したテストの側の接続（生の準備）でだけ作れる。製品の取込・計画の写し・実行器の接続は登録しないので、作り直しは巻き戻る。
    /// 計画はその作り直しを外して名指しし（照合順序の索引はほかの表の作り直しも止める＝RENAME がスキーマ全体を読み直す）、作り直さない
    /// 変更（列の追加・表の削除）は流す。偽の名指しをしない形（組み込みの照合順序・自動の索引・その表自身の列の COLLATE・STORED の生成列・
    /// ほかの表の関数の索引）も並べる。
    /// </remarks>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > RealSqliteExternalDefinitionRows() =>
        [
            // 照合順序を書いた索引の表の作り直しは外して名指しする（索引を作り直せない）
            Row(
                    "realdb-external-collation-index-own-table-rebuild-is-excluded",
                    "[Integration] SQLite 同期: DB の外の照合順序を書いた索引の表の作り直しは、外して索引を名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("xd_a", "extra").DataType = "INTEGER")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ExternalItemSql)
                        .RawSetup(
                            "CREATE INDEX \"xi_a_note\" ON \"xd_a\" (\"note\" COLLATE "
                                + SqliteSyncPlanFuzzDialect.TestCollation
                                + ");"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableRebuildBlockedByExternalDefinition(xd_a): INDEX xi_a_note COLLATE "
                                    + SqliteSyncPlanFuzzDialect.TestCollation
                            );
                            e.Excluded.Exact("AlterColumn xd_a.extra");
                            e.Unchanged();
                        })
                ),
            // 照合順序の索引は、ほかの表の作り直しも止める（大域）
            Row(
                    "realdb-external-collation-index-blocks-other-table-rebuild",
                    "[Integration] SQLite 同期: DB の外の照合順序の索引は、ほかの表の作り直しも外して、その索引を表と一緒に名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("xd_a", "extra").DataType = "INTEGER")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ExternalItemSql)
                        .RawSetup(
                            "CREATE INDEX \"xi_b_memo\" ON \"xd_b\" (\"memo\" COLLATE "
                                + SqliteSyncPlanFuzzDialect.TestCollation
                                + ");"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableRebuildBlockedByExternalDefinition(xd_a): INDEX xi_b_memo ON xd_b COLLATE "
                                    + SqliteSyncPlanFuzzDialect.TestCollation
                            );
                            e.Excluded.Exact("AlterColumn xd_a.extra");
                            e.Unchanged();
                        })
                ),
            // 作り直さない変更（列の追加）は、照合順序の索引があっても流す
            Row(
                    "realdb-external-collation-index-add-column-is-not-named",
                    "[Integration] SQLite 同期: DB の外の照合順序の索引があっても、作り直さない列の追加は名指しせずにコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                    s["xd_a"]
                        .Columns.Add(
                            new Column
                            {
                                Name = "more",
                                DataType = "TEXT",
                                IsNullable = true,
                            }
                        )
                )
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ExternalItemSql)
                        .RawSetup(
                            "CREATE INDEX \"xi_b_memo\" ON \"xd_b\" (\"memo\" COLLATE "
                                + SqliteSyncPlanFuzzDialect.TestCollation
                                + ");"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableRebuildBlockedByExternalDefinition*");
                            e.Excluded.Empty();
                            e.After.Contains("col xd_a.more *");
                        })
                ),
            // 表の削除は作り直さないので流す。同期スクリプトは表の削除を作り直しより後に置くので、照合順序の索引の表を同じ同期で
            // 消しても、ほかの表の作り直しは止まる（外して名指しする）
            Row(
                    "realdb-external-collation-index-table-dropped-in-same-sync-still-blocks",
                    "[Integration] SQLite 同期: DB の外の照合順序の索引の表の削除は流し、同じ同期のほかの表の作り直しは外して名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s.Entities.RemoveAll(t => t.TableName == "xd_b");
                    s.Col("xd_a", "extra").DataType = "INTEGER";
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ExternalItemSql)
                        .RawSetup(
                            "CREATE INDEX \"xi_b_memo\" ON \"xd_b\" (\"memo\" COLLATE "
                                + SqliteSyncPlanFuzzDialect.TestCollation
                                + ");"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableRebuildBlockedByExternalDefinition(xd_a): INDEX xi_b_memo ON xd_b COLLATE "
                                    + SqliteSyncPlanFuzzDialect.TestCollation
                            );
                            e.Excluded.Exact("AlterColumn xd_a.extra");
                            e.After.Absent("table xd_b");
                            e.After.Contains("col xd_a.extra TEXT *");
                        })
                ),
            // 列の COLLATE を継ぐ普通の索引も、照合順序を使う索引（索引の文に照合順序が無くても、ほかの表の作り直しを止める）
            Row(
                    "realdb-external-column-collation-index-blocks-other-table-rebuild",
                    "[Integration] SQLite 同期: 列の DB の外の照合順序を継ぐ索引も、ほかの表の作り直しを外して名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("xd_a", "extra").DataType = "INTEGER")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ExternalItemSql)
                        .RawSetup(ExternalCollatedColumnTableSql)
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableRebuildBlockedByExternalDefinition(xd_a): INDEX xi_c_word ON xd_c COLLATE "
                                    + SqliteSyncPlanFuzzDialect.TestCollation
                            );
                            e.Excluded.Exact("AlterColumn xd_a.extra");
                            e.Unchanged();
                        })
                ),
            // その索引の表自身の作り直しは、作り直しが列の COLLATE を落とすので索引を作り直せてコミットする（COLLATE を落とす警告だけ）
            Row(
                    "realdb-external-column-collation-index-own-table-rebuild-is-not-named",
                    "[Integration] SQLite 同期: 列の照合順序を継ぐ索引の表自身の作り直しは、COLLATE を落とす警告だけでコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("xd_c", "note").DataType = "VARCHAR(50)")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ExternalItemSql)
                        .RawSetup(ExternalCollatedColumnTableSql)
                        .Query("index", IndexExistsSql("xi_c_word"))
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableRebuildBlockedByExternalDefinition*");
                            e.Warnings.Contains("TableRebuildDropsColumnAttribute(xd_c): COLLATE*");
                            e.Excluded.Empty();
                            e.After.Contains("col xd_c.note VARCHAR(50) *");
                            e.Probe("index").Exact("1");
                        })
                ),
            // 列の COLLATE の自動の索引（インラインの UNIQUE）は RENAME で読み直されないので、ほかの表の作り直しを止めない
            Row(
                    "realdb-external-collation-autoindex-is-not-named",
                    "[Integration] SQLite 同期: 照合順序の列のインラインの UNIQUE（自動の索引）は、ほかの表の作り直しを止めず名指ししない",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("xd_a", "extra").DataType = "INTEGER")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ExternalItemSql)
                        .RawSetup(
                            "CREATE TABLE \"xd_d\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"word\" TEXT COLLATE "
                                + SqliteSyncPlanFuzzDialect.TestCollation
                                + " NULL UNIQUE);"
                                + "INSERT INTO \"xd_d\" (\"id\", \"word\") VALUES (1, 'w');"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableRebuildBlockedByExternalDefinition*");
                            e.Excluded.Empty();
                            e.After.Contains("col xd_a.extra INTEGER *");
                        })
                ),
            // 組み込みの照合順序（NOCASE・RTRIM・BINARY）は実行器の接続にあるので名指ししない（その表自身とほかの表）
            Row(
                    "realdb-external-builtin-collations-are-not-named",
                    "[Integration] SQLite 同期: 組み込みの照合順序の索引は、その表とほかの表の作り直しを名指しせずにコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s.Col("xd_a", "extra").DataType = "INTEGER";
                    s.Col("xd_b", "memo").DataType = "VARCHAR(50)";
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            ExternalItemSql
                                + "CREATE INDEX \"xi_a_nocase\" ON \"xd_a\" (\"note\" COLLATE NOCASE);"
                                + "CREATE INDEX \"xi_b_rtrim\" ON \"xd_b\" (\"memo\" COLLATE RTRIM);"
                                + "CREATE INDEX \"xi_b_binary\" ON \"xd_b\" (\"memo\" COLLATE BINARY);"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableRebuildBlockedByExternalDefinition*");
                            e.Excluded.Empty();
                            e.After.Contains("col xd_a.extra INTEGER *");
                            e.After.Contains("col xd_b.memo VARCHAR(50) *");
                        })
                ),
            // 関数の式の索引の表の作り直しは外して名指しする
            Row(
                    "realdb-external-function-index-own-table-rebuild-is-excluded",
                    "[Integration] SQLite 同期: DB の外の関数を使う式の索引の表の作り直しは、外して索引を名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("xd_a", "extra").DataType = "INTEGER")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ExternalItemSql)
                        .RawSetup(
                            "CREATE INDEX \"xi_a_fn\" ON \"xd_a\" ("
                                + SqliteSyncPlanFuzzDialect.TestFunction
                                + "(\"note\"));"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableRebuildBlockedByExternalDefinition(xd_a): INDEX xi_a_fn FUNCTION"
                            );
                            e.Excluded.Exact("AlterColumn xd_a.extra");
                            e.Unchanged();
                        })
                ),
            // 関数の索引は、ほかの表の作り直しを止めない
            Row(
                    "realdb-external-function-index-other-table-rebuild-is-not-named",
                    "[Integration] SQLite 同期: DB の外の関数を使う索引は、ほかの表の作り直しを止めず名指ししない",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("xd_a", "extra").DataType = "INTEGER")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ExternalItemSql)
                        .RawSetup(
                            "CREATE INDEX \"xi_b_fn\" ON \"xd_b\" ("
                                + SqliteSyncPlanFuzzDialect.TestFunction
                                + "(\"memo\"));"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableRebuildBlockedByExternalDefinition*");
                            e.Excluded.Empty();
                            e.After.Contains("col xd_a.extra INTEGER *");
                        })
                ),
            // 部分索引の WHERE の関数も、その表の作り直しを止める
            Row(
                    "realdb-external-function-partial-index-own-table-rebuild-is-excluded",
                    "[Integration] SQLite 同期: 部分索引の WHERE が DB の外の関数を使う表の作り直しは、外して索引を名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("xd_a", "extra").DataType = "INTEGER")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ExternalItemSql)
                        .RawSetup(
                            "CREATE INDEX \"xi_a_part\" ON \"xd_a\" (\"extra\") WHERE "
                                + SqliteSyncPlanFuzzDialect.TestFunction
                                + "(\"note\") IS NOT NULL;"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableRebuildBlockedByExternalDefinition(xd_a): INDEX xi_a_part FUNCTION"
                            );
                            e.Excluded.Exact("AlterColumn xd_a.extra");
                            e.Unchanged();
                        })
                ),
            // 関数の仮想の生成列の表は、作り直しの写しが列を読めないので、その表の作り直しを全部外す（保守的）
            Row(
                    "realdb-external-function-virtual-generated-column-rebuild-is-excluded",
                    "[Integration] SQLite 同期: DB の外の関数を使う仮想の生成列の表の作り直しは、外して列を名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("xd_g", "extra").DataType = "INTEGER")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ExternalItemSql)
                        .RawSetup(ExternalGeneratedTableSql("VIRTUAL"))
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single(
                                "TableRebuildBlockedByExternalDefinition(xd_g): GENERATED g FUNCTION"
                            );
                            e.Excluded.Exact("AlterColumn xd_g.extra");
                            e.Unchanged();
                        })
                ),
            // STORED の生成列は保存した値を写すので作り直せる（生成列を落とす既存の警告だけ）
            Row(
                    "realdb-external-function-stored-generated-column-is-not-named",
                    "[Integration] SQLite 同期: DB の外の関数を使う STORED の生成列の表の作り直しは、名指しせずに生成列を落とす警告だけでコミットする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("xd_g", "extra").DataType = "INTEGER")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ExternalItemSql)
                        .RawSetup(ExternalGeneratedTableSql("STORED"))
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableRebuildBlockedByExternalDefinition*");
                            e.Warnings.Contains(
                                "TableRebuildDropsColumnAttribute(xd_g): GENERATED*"
                            );
                            e.Excluded.Empty();
                            e.After.Contains("col xd_g.extra INTEGER *");
                        })
                ),
        ];

    /// <summary>DB の外の物の行の表（xd_a は id・note・extra、xd_b は id・memo。どちらも 1 行）</summary>
    private const string ExternalItemSql =
        "CREATE TABLE \"xd_a\" (\"id\" INTEGER NOT NULL, \"note\" TEXT NULL, \"extra\" TEXT NULL, CONSTRAINT \"PK_xd_a\" PRIMARY KEY (\"id\"));"
        + "INSERT INTO \"xd_a\" (\"id\", \"note\", \"extra\") VALUES (1, 'a', '7');"
        + "CREATE TABLE \"xd_b\" (\"id\" INTEGER NOT NULL, \"memo\" TEXT NULL, CONSTRAINT \"PK_xd_b\" PRIMARY KEY (\"id\"));"
        + "INSERT INTO \"xd_b\" (\"id\", \"memo\") VALUES (1, 'm');";

    /// <summary>列に DB の外の照合順序を持つ表 xd_c と、その列の普通の索引（索引の文には照合順序が無い）</summary>
    private static string ExternalCollatedColumnTableSql =>
        "CREATE TABLE \"xd_c\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"word\" TEXT COLLATE "
        + SqliteSyncPlanFuzzDialect.TestCollation
        + " NULL, \"note\" TEXT NULL);"
        + "INSERT INTO \"xd_c\" (\"id\", \"word\", \"note\") VALUES (1, 'w', 'n');"
        + "CREATE INDEX \"xi_c_word\" ON \"xd_c\" (\"word\");";

    /// <summary>DB の外の関数の生成列 g を持つ表 xd_g（<paramref name="storage"/> は VIRTUAL か STORED）</summary>
    private static string ExternalGeneratedTableSql(string storage) =>
        "CREATE TABLE \"xd_g\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"note\" TEXT NULL, \"extra\" TEXT NULL, \"g\" TEXT GENERATED ALWAYS AS ("
        + SqliteSyncPlanFuzzDialect.TestFunction
        + "(\"note\")) "
        + storage
        + ");"
        + "INSERT INTO \"xd_g\" (\"id\", \"note\", \"extra\") VALUES (1, 'n', '7');";

    /// <summary>索引の行の表（ix_item は id・note・extra・code と 1 行）</summary>
    private const string IndexItemSql =
        "CREATE TABLE \"ix_item\" (\"id\" INTEGER NOT NULL, \"note\" TEXT NULL, \"extra\" TEXT NULL, \"code\" TEXT NULL, CONSTRAINT \"PK_ix_item\" PRIMARY KEY (\"id\"));"
        + "INSERT INTO \"ix_item\" (\"id\", \"note\", \"extra\", \"code\") VALUES (1, 'a', '7', 'k1');";

    /// <summary>索引が DB に在るかを数える問い合わせ</summary>
    private static string IndexExistsSql(string index) =>
        $"SELECT count(*) FROM sqlite_master WHERE type = 'index' AND name = '{index}';";

    /// <summary>トリガーの行の表（tr_item は id・note・extra と 1 行、tr_src と tr_log は行なし）</summary>
    private const string TriggerItemSql =
        "CREATE TABLE \"tr_item\" (\"id\" INTEGER NOT NULL, \"note\" TEXT NULL, \"extra\" TEXT NULL, CONSTRAINT \"PK_tr_item\" PRIMARY KEY (\"id\"));"
        + "INSERT INTO \"tr_item\" (\"id\", \"note\", \"extra\") VALUES (1, 'a', '7');"
        + "CREATE TABLE \"tr_src\" (\"id\" INTEGER NOT NULL, \"note\" TEXT NULL, CONSTRAINT \"PK_tr_src\" PRIMARY KEY (\"id\"));"
        + "CREATE TABLE \"tr_log\" (\"id\" INTEGER NOT NULL, \"msg\" TEXT NULL, CONSTRAINT \"PK_tr_log\" PRIMARY KEY (\"id\"));";

    /// <summary>
    /// 目標の図から双方向同期の補助の表（<c>quicker_sync_</c> で始まる表）を外す（利用者の図は補助の表を持たない。取込が外していれば
    /// 何もしない）
    /// </summary>
    private static void WithoutSyncAuxiliaryTables(ExpectationSchema schema) =>
        schema.Entities.RemoveAll(t =>
            t.TableName.StartsWith("quicker_sync_", System.StringComparison.OrdinalIgnoreCase)
        );

    /// <summary>補助の表と並ぶ利用者の表（id・note・extra と 1 行）</summary>
    private const string SyncAuxItemSql =
        "CREATE TABLE \"ax_item\" (\"id\" INTEGER NOT NULL, \"note\" TEXT NULL, \"extra\" TEXT NULL, CONSTRAINT \"PK_ax_item\" PRIMARY KEY (\"id\"));"
        + "INSERT INTO \"ax_item\" (\"id\", \"note\", \"extra\") VALUES (1, 'a', '7');";

    /// <summary>
    /// 双方向同期の補助の 3 表（生成テンプレート <c>_10_Sync.scriban</c> の <c>SyncLocalTracking</c> が作る文の写し）と、各表の 1 行
    /// </summary>
    private const string SyncAuxTablesSql =
        "CREATE TABLE IF NOT EXISTS quicker_sync_state ("
        + "id INTEGER PRIMARY KEY CHECK (id = 1), "
        + "format INTEGER NOT NULL, "
        + "db_id TEXT NOT NULL, "
        + "applying INTEGER NOT NULL, "
        + "next_seq INTEGER NOT NULL);"
        + "CREATE TABLE IF NOT EXISTS quicker_sync_row ("
        + "table_name TEXT NOT NULL, "
        + "\"key\", "
        + "dirty INTEGER NOT NULL, "
        + "deleted INTEGER NOT NULL, "
        + "blob_columns TEXT NOT NULL DEFAULT '', "
        + "change_seq INTEGER NOT NULL, "
        + "base_version BLOB NULL, "
        + "known INTEGER NOT NULL DEFAULT 0, "
        + "sw_seq INTEGER NULL, "
        + "blob_owed TEXT NOT NULL DEFAULT '', "
        + "applied_version BLOB NULL, "
        + "PRIMARY KEY (table_name, \"key\"));"
        + "CREATE TABLE IF NOT EXISTS quicker_sync_table ("
        + "table_name TEXT NOT NULL PRIMARY KEY, "
        + "anchor BLOB NULL);"
        + "INSERT INTO quicker_sync_state (id, format, db_id, applying, next_seq) VALUES (1, 1, '00', 0, 2);"
        + "INSERT INTO quicker_sync_row (table_name, \"key\", dirty, deleted, change_seq) VALUES ('ax_item', 1, 1, 0, 1);"
        + "INSERT INTO quicker_sync_table (table_name, anchor) VALUES ('ax_item', X'0000000000000001');";

    /// <summary>補助の表の数と各表の行の数を読む問い合わせ（面の行は <see cref="SyncAuxStateLines"/>）</summary>
    private const string SyncAuxStateQuery =
        "SELECT 'tables=' || (SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name LIKE 'quicker\\_sync\\_%' ESCAPE '\\') "
        + "UNION ALL SELECT 'quicker_sync_state=' || (SELECT count(*) FROM quicker_sync_state) "
        + "UNION ALL SELECT 'quicker_sync_row=' || (SELECT count(*) FROM quicker_sync_row) "
        + "UNION ALL SELECT 'quicker_sync_table=' || (SELECT count(*) FROM quicker_sync_table);";

    /// <summary>
    /// 補助の 3 表が残り、どの表も入れた 1 行を持つときの <see cref="SyncAuxStateQuery"/> の行（行の表を作る静的な初期化から
    /// 読むので、初期化の順に依らないプロパティにする）
    /// </summary>
    private static string[] SyncAuxStateLines =>
        ["quicker_sync_row=1", "quicker_sync_state=1", "quicker_sync_table=1", "tables=3"];

    /// <summary>ビューの行の表（id・note・extra と 1 行）</summary>
    private const string ViewItemSql =
        "CREATE TABLE \"vw_item\" (\"id\" INTEGER NOT NULL, \"note\" TEXT NULL, \"extra\" TEXT NULL, CONSTRAINT \"PK_vw_item\" PRIMARY KEY (\"id\"));"
        + "INSERT INTO \"vw_item\" (\"id\", \"note\", \"extra\") VALUES (1, 'a', '7');";

    /// <summary>列の並びを書いた SELECT * のビュー（表の列の数と同じ 3 つ）</summary>
    private const string ViewWithColumnListSql =
        "CREATE VIEW \"vw_listed\" (\"a\", \"b\", \"c\") AS SELECT * FROM \"vw_item\";";

    /// <summary>同期スクリプトの文の形（新しい表・写す列の無い再構築・逐次の文・型の引用・主キーの順序）</summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> RealSqliteScriptRows() =>
        [
            Row(
                    "realdb-sqlite-script-refused-statement-after-not-null-add-rolls-back",
                    "[Integration] SQLite 同期: 行の無い表への NOT NULL の列の追加の後に、行のある表への NOT NULL の列の追加が断られても、後ろを飛ばしてコミットせずにロールバックする",
                    DialectNames.Sqlite
                )
                .Live(s =>
                {
                    s.Table("empty_t", ExpectationSchema.Pk("id", "INTEGER"));
                    s.Table("rows_t", ExpectationSchema.Pk("id", "INTEGER"));
                })
                .TargetFromLive(s =>
                {
                    s["empty_t"].Columns.Add(ExpectationSchema.NotNull("a", "INTEGER"));
                    s["rows_t"].Columns.Add(ExpectationSchema.NotNull("b", "INTEGER"));
                    s.Table("marker_t", ExpectationSchema.Pk("id", "INTEGER"));
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.Setup("INSERT INTO \"rows_t\" (\"id\") VALUES (1), (2);")
                        .ExpectsUnwarnedFailure(
                            "データの都合：rows_t は行を持つので、既定値の無い NOT NULL の列を足せない（計画は列の値を見ない）"
                        )
                        .Expect(e =>
                        {
                            // 行の無い表への NOT NULL の列の追加が先に来る並び（この後ろの文の失敗を、結果を読み切らない実行は黙って飛ばす）
                            e.Script.Contains(
                                "ALTER TABLE \"empty_t\" ADD COLUMN \"a\" INTEGER NOT NULL;",
                                "ALTER TABLE \"rows_t\" ADD COLUMN \"b\" INTEGER NOT NULL;"
                            );
                            e.Outcome.Exact("failed: *Cannot add a NOT NULL column*");
                            e.Unchanged();
                            e.After.Absent("table marker_t");
                        })
                ),
            Row(
                    "realdb-sqlite-script-create-only-inline-fk",
                    "CreateOnly は FK 句インラインの CREATE のみ",
                    DialectNames.Sqlite
                )
                .Live(s => s.Table("orders", ExpectationSchema.Pk("id", "int")))
                .TargetFromLive(s =>
                {
                    s.Table(
                        "invoice",
                        ExpectationSchema.Pk("id", "int"),
                        ExpectationSchema.Nullable("orders_id", "int")
                    );
                    s.Fk("orders", "invoice", "FK_invoice_orders", ("id", "orders_id"));
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Rebuilds.Single("invoice create-only");
                        e.Rebuilds.Absent("* rebuild");
                        e.Script.Contains(
                            "CREATE TABLE \"invoice\" (",
                            "*FOREIGN KEY (\"orders_id\")*",
                            "*REFERENCES \"orders\" (\"id\")*"
                        );
                        e.Script.Absent("*INSERT INTO*", "*quicker_sync_rebuild_*");
                        e.Outcome.Exact("committed");
                        e.After.Count("table *", 2);
                        e.After.Single(
                            "fk invoice * (orders_id) -> orders(id) del=NoAction upd=NoAction"
                        );
                    })
                ),
            RebuildWithoutCopyColumnsRow(nullable: true),
            RebuildWithoutCopyColumnsRow(nullable: false),
            Row(
                    "realdb-sqlite-script-add-column-and-drop-table-sections",
                    "AddColumn / DropTable は逐次セクションになる",
                    DialectNames.Sqlite
                )
                .Live(s =>
                {
                    s.Table("customer", ExpectationSchema.Pk("id", "int"));
                    s.Table("legacy", ExpectationSchema.Pk("id", "int"));
                })
                .TargetFromLive(s =>
                {
                    s["customer"].Columns.Add(ExpectationSchema.Nullable("email", "text"));
                    s.Entities.RemoveAll(e => e.TableName == "legacy");
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Rebuilds.Empty();
                        e.Script.Contains(
                            "ALTER TABLE \"customer\" ADD COLUMN \"email\" text NULL;",
                            "DROP TABLE \"legacy\";"
                        );
                        e.Outcome.Exact("committed");
                        e.After.Single("col customer.email TEXT null");
                        e.After.Absent("table legacy");
                    })
                ),
            Row(
                    "realdb-sqlite-script-rebuild-quotes-non-numeric-type-argument",
                    "NVARCHAR(MAX) 等の宣言型はクォートされる",
                    DialectNames.Sqlite
                )
                .Live(s =>
                    s.Table(
                        "orders",
                        ExpectationSchema.Pk("id", "int"),
                        ExpectationSchema.Nullable("payload", "TEXT")
                    )
                )
                .TargetFromLive(s => s.Col("orders", "payload").DataType = "NVARCHAR(MAX)")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.Setup("INSERT INTO \"orders\" (\"id\", \"payload\") VALUES (1, 'p');")
                        .Query("rows", "SELECT \"id\", \"payload\" FROM \"orders\";")
                        .Expect(e =>
                        {
                            e.Script.Contains(
                                "-- ===== RebuildTable: orders =====",
                                "*\"payload\" \"NVARCHAR(MAX)\"*"
                            );
                            e.Outcome.Exact("committed");
                            e.After.Single("col orders.payload NVARCHAR(MAX) null");
                            e.Probe("rows").Exact("1 payload=p");
                        })
                ),
            Row(
                    "realdb-sqlite-script-create-only-pk-follows-primary-key-order",
                    "再構築の PRIMARY KEY 句は PrimaryKeyColumnIds の順で出力される",
                    DialectNames.Sqlite
                )
                .Live(_ => { })
                .TargetFromLive(s =>
                {
                    s.Table(
                        "pair",
                        ExpectationSchema.Pk("a", "int"),
                        ExpectationSchema.Pk("b", "int")
                    );
                    s.PrimaryKeyOrder("pair", "b", "a");
                })
                .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AddTable))
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Rebuilds.Single("pair create-only");
                        e.Script.Contains("*PRIMARY KEY (\"b\", \"a\")*");
                        e.Outcome.Exact("committed");
                        e.After.Single("pk pair (b,a)");
                    })
                ),
        ];

    /// <summary>元の列をすべて消して新しい列を足す再構築（新しい最初の列が NULL 許容か）</summary>
    private static ScenarioRow<SyncPlanExpectationInput> RebuildWithoutCopyColumnsRow(
        bool nullable
    ) =>
        Row(
                "realdb-sqlite-script-rebuild-without-copy-columns-"
                    + (nullable ? "keeps-rows-with-nulls" : "not-null-first-column-fails"),
                "写す列が無い再構築も、最初の列へ NULL を入れて行を写す",
                DialectNames.Sqlite
            )
            .Live(s =>
                s.Table(
                    "t",
                    ExpectationSchema.Nullable("old_a", "TEXT"),
                    ExpectationSchema.Nullable("old_b", "INTEGER")
                )
            )
            .TargetFromLive(s =>
            {
                var t = s["t"];
                t.Columns.Clear();
                t.Columns.Add(
                    nullable
                        ? ExpectationSchema.Nullable("added_a", "varchar(30)")
                        : ExpectationSchema.NotNull("added_a", "varchar(30)")
                );
                t.Columns.Add(ExpectationSchema.Nullable("added_b", "int"));
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
            {
                r.Setup(
                    "INSERT INTO \"t\" (\"old_a\", \"old_b\") VALUES ('x', 1);"
                        + "INSERT INTO \"t\" (\"old_a\", \"old_b\") VALUES ('y', 2);"
                );

                if (nullable)
                {
                    r.Query("rows", "SELECT \"added_a\", \"added_b\" FROM \"t\";");
                }
                else
                {
                    r.ExpectsUnwarnedFailure(
                        "データの都合：行のある表で、写す列の無い再構築が NOT NULL の新しい最初の列へ NULL を入れると SQLite が断る"
                    );
                }

                r.Expect(e =>
                {
                    e.Script.Contains(
                        "INSERT INTO \"quicker_sync_rebuild_t\" (\"added_a\") SELECT NULL FROM \"t\";"
                    );

                    if (nullable)
                    {
                        e.Outcome.Exact("committed");
                        e.After.Exact(
                            "table t",
                            "col t.added_a varchar(30) null",
                            "col t.added_b INT null"
                        );
                        e.Probe("rows").Exact("- added_b=-", "- added_b=-");
                    }
                    else
                    {
                        e.Outcome.Exact("failed: *NOT NULL*");
                        e.Unchanged();
                    }
                });
            });
}

/// <summary>SQLite の実 DB の段の図・SQL・選び方の部品</summary>
internal static class RealSqliteScenarios
{
    /// <summary>
    /// ov_parent(id)・ov_child(id, parent_id → ov_parent.id, note)・ov_other(id, ref)。
    /// <paramref name="afterEarlierSyncs"/> は、同じ DB に前の同期を何回当てた後の形か（1 回目＝ov_parent に memo TEXT を足す・
    /// 2 回目＝ov_child.note を VARCHAR(20) にする）
    /// </summary>
    public static string ExistingViolationTablesSql(int afterEarlierSyncs) =>
        "CREATE TABLE \"ov_parent\" (\"id\" INTEGER NOT NULL, "
        + (afterEarlierSyncs >= 1 ? "\"memo\" TEXT NULL, " : string.Empty)
        + "CONSTRAINT \"PK_ov_parent\" PRIMARY KEY (\"id\"));"
        + "CREATE TABLE \"ov_child\" (\"id\" INTEGER NOT NULL, \"parent_id\" INTEGER NULL, "
        + (afterEarlierSyncs >= 2 ? "\"note\" VARCHAR(20) NULL, " : "\"note\" TEXT NULL, ")
        + "CONSTRAINT \"PK_ov_child\" PRIMARY KEY (\"id\"), "
        + "FOREIGN KEY (\"parent_id\") REFERENCES \"ov_parent\" (\"id\"));"
        + "CREATE TABLE \"ov_other\" (\"id\" INTEGER NOT NULL, \"ref\" INTEGER NULL, CONSTRAINT \"PK_ov_other\" PRIMARY KEY (\"id\"));";

    /// <summary>
    /// 外部キーを検査しない状態で入れる親の無い行（ov_child.parent_id=999＝同期の前から在る外部キー違反・ov_other.ref=999）。
    /// 実行器は外部キー違反の増加を断るので検査を通さずに流し、プールへ戻る接続の外部キー検査は元へ戻す
    /// </summary>
    public const string ExistingViolationRowsSql =
        "PRAGMA foreign_keys = OFF;"
        + "INSERT INTO \"ov_child\" (\"id\", \"parent_id\") VALUES (1, 999);"
        + "INSERT INTO \"ov_other\" (\"id\", \"ref\") VALUES (1, 999);"
        + "PRAGMA foreign_keys = ON;";

    /// <summary>
    /// category(id) と product(id, category_id)（<paramref name="withForeignKey"/> が真なら
    /// FK_product_category (category_id) → category(id) も）
    /// </summary>
    public static string CategoryProductSql(bool withForeignKey) =>
        "CREATE TABLE \"category\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_category\" PRIMARY KEY (\"id\"));"
        + (
            withForeignKey
                ? "CREATE TABLE \"product\" ("
                    + "\"id\" INTEGER NOT NULL, \"category_id\" INTEGER NOT NULL, "
                    + "CONSTRAINT \"PK_product\" PRIMARY KEY (\"id\"), "
                    + "CONSTRAINT \"FK_product_category\" FOREIGN KEY (\"category_id\") REFERENCES \"category\" (\"id\")"
                    + ");"
                : "CREATE TABLE \"product\" (\"id\" INTEGER NOT NULL, \"category_id\" INTEGER NOT NULL, CONSTRAINT \"PK_product\" PRIMARY KEY (\"id\"));"
        );

    /// <summary>
    /// 複合主キー cfk_parent(a, b) と cfk_child(id, a_ref, b_ref)（<paramref name="withForeignKey"/> が真なら
    /// FK_cfk_child_cfk_parent (a_ref, b_ref) → (a, b) も）と、親子 1 行ずつ
    /// </summary>
    public static string CompositeParentChildSql(bool withForeignKey) =>
        "CREATE TABLE \"cfk_parent\" ("
        + "\"a\" INTEGER NOT NULL, \"b\" INTEGER NOT NULL, "
        + "CONSTRAINT \"PK_cfk_parent\" PRIMARY KEY (\"a\", \"b\"));"
        + "CREATE TABLE \"cfk_child\" ("
        + "\"id\" INTEGER NOT NULL, "
        + "\"a_ref\" INTEGER NOT NULL, "
        + "\"b_ref\" INTEGER NOT NULL, "
        + "CONSTRAINT \"PK_cfk_child\" PRIMARY KEY (\"id\")"
        + (
            withForeignKey
                ? ", CONSTRAINT \"FK_cfk_child_cfk_parent\" FOREIGN KEY (\"a_ref\", \"b_ref\") "
                    + "REFERENCES \"cfk_parent\" (\"a\", \"b\")"
                : string.Empty
        )
        + ");"
        + "INSERT INTO \"cfk_parent\" (\"a\", \"b\") VALUES (1, 2);"
        + "INSERT INTO \"cfk_child\" (\"id\", \"a_ref\", \"b_ref\") VALUES (10, 1, 2);";

    /// <summary>再構築の CREATE TABLE が出す複合外部キーの句（同期スクリプトの行のパターン）</summary>
    public const string CompositeForeignKeyClause =
        "*FOREIGN KEY (\"a_ref\", \"b_ref\") REFERENCES \"cfk_parent\" (\"a\", \"b\")*";

    /// <summary>
    /// 再構築で失われる属性を見つける語（TableRebuildAttributeDetector が探す属性の語。作り直した CREATE 文に残っていないこと）
    /// </summary>
    public static IReadOnlyList<string> RebuildAttributeWords =>
        [
            "AUTOINCREMENT",
            "DEFAULT",
            "CHECK",
            "COLLATE",
            "GENERATED",
            " AS (",
            "ON CONFLICT",
            "DEFERRABLE",
            "WITHOUT ROWID",
            "STRICT",
        ];

    /// <summary>再構築がちょうど 1 つ（作るだけの表を含めて）</summary>
    public static void SingleRebuild(ExpectationBuilder e)
    {
        e.Rebuilds.Count("* rebuild", 1);
        e.Rebuilds.Absent("* create-only");
    }

    /// <summary>選べる項目をすべて選ぶ（選べない案内項目は選ばない）</summary>
    public static void SelectSelectable(IReadOnlyList<SchemaDiffItem> items)
    {
        foreach (var item in items)
        {
            item.IsSelected = item.IsSelectable;
        }
    }
}
