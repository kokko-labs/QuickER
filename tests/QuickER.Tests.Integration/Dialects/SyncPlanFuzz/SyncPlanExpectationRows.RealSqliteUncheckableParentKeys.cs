using System.Collections.Generic;
using QuickER.Dialects;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 実 DB の段：同期が足す外部キーの親のキーが DB の外の照合順序を使う（実行器の接続では外部キーの検査が断られる）ときに、計画がその外部キーを
/// 外して名指しすること（SQLite）
/// </summary>
/// <remarks>
/// <para>
/// 親の表 ec_parent の列 code のキーは、照合順序 <see cref="SqliteSyncPlanFuzzDialect.TestCollation"/> を使う。照合順序はテストの側の接続
/// （生の準備・問い合わせ）にだけ登録し、製品の取込・計画・実行器の接続には無い。取込はそうした親のキーを事実（<c>UncheckableParentKeys</c>）
/// として持ち帰り、計画の規則 <c>ExcludeForeignKeysToUncheckableParentKeys</c> が、そのキーへ外部キーを足す項目を外して
/// <c>ForeignKeyToUncheckableParentKey</c> で名指しする（<c>src/QuickER.Provider.Sqlite/CLAUDE.md</c>「同期実行器」）。外さないと、同期の前に
/// 検査できた子の表の後の検査が断られ、名指しなしに同期全体が巻き戻る。
/// </para>
/// <para>
/// キーが DB の外の照合順序だけの親のキー：主キー・列のインラインの UNIQUE（自動の索引）・列の COLLATE を継ぐ明示の一意の索引・索引の文に COLLATE を書いた一意の
/// 索引（列は COLLATE を持たない。SQLite はキーの照合順序が列と違う索引を外部キーの親のキーに使えず、検査は foreign key mismatch で断られる）・
/// 対照（接続にある照合順序 NOCASE の主キー＝事実にならない）。明示の一意の索引は取込が一意制約として取り込まないので、図の上では候補キーを
/// 証明できない（<c>ForeignKeyNotOnCandidateKey</c>）。sql のある索引のキーが使えない照合順序なので、ほかの表の作り直しを止めて名指しする
/// （<c>TableRebuildBlockedByExternalDefinition</c>）。
/// </para>
/// <para>
/// 使えるキーと並ぶ親のキー：同じ列に、使えるキー（主キー・rowid の別名の主キー・WITHOUT ROWID の主キー・UNIQUE 制約・一意の索引・複合の主キー）と
/// DB の外の照合順序の索引の両方がある形。SQLite は使えるキーで検査できるので、外部キーは外さない。逆に、キーが NOCASE（接続にある照合順序でも、
/// 列の既定と違う）だけの形・使えない 2 つの索引が並ぶ形・列でなく制約に照合順序を書いた形は、使えるキーが無いので外して名指しする。
/// </para>
/// <para>
/// 子の側は 3 種：外部キーの無い既存の表 ec_plain への外部キーの追加（SQLite は子の表を作り直す）・外部キーつきの表 ec_new の追加（規則は
/// 外部キーでなく表の追加を外し、外部キーの項目は次の周の依存の除外が外す）・前から検査が断られる子の表 ec_child（同じ親のキーへの外部キーを
/// DB で既に持つ）への外部キーの追加（実行器は同期の前から検査の断られる子の表を比べないので、規則は外さない）。どの行も無関係な表 ec_other
/// への列の追加を一緒に選び、同期がコミットする（巻き戻らない）ことを見る。
/// </para>
/// <para>
/// 親の表を同じ同期で作り直す形（作り直しは列の COLLATE を落とすので、本当は検査が通る）も外す（保守側（除外））。規則が親の表を作り直すかを
/// 読むと、作り直す表は単調でない先回りの答えなので規則が単調でなくなる。今の答えを行
/// <c>realdb-fk-to-external-collation-parent-pk-with-parent-rebuild-is-excluded-and-named</c> が固定し、作らない形の宣言の Pending
/// <c>sqlite-fk-added-to-external-collation-parent-with-parent-rebuild</c> に載せた。
/// </para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>DB の外の照合順序の親のキーへの外部キーの行の札（ほかの 4 方言は外す）</summary>
    private static RowTag UncheckableParentKeyLedger() =>
        RowTag
            .Ledger("g2-fk-uncheckable-parent-key")
            .Except(DialectNames.SqlServer, SqliteUncheckableParentKeyOnly)
            .Except(DialectNames.PostgreSql, SqliteUncheckableParentKeyOnly)
            .Except(DialectNames.MySql, SqliteUncheckableParentKeyOnly)
            .Except(DialectNames.Oracle, SqliteUncheckableParentKeyOnly);

    private const string SqliteUncheckableParentKeyOnly =
        "取込の事実 UncheckableParentKeys を埋めるのは SQLite の取込だけ（DB の外で登録した照合順序を親のキーに使い、実行器が子の表ごとに外部キーを検査する方言）。ほかの方言の取込は空で、規則は何も外さない（網の行 plan-uncheckable-parent-key-excluded-table-frees-default-pk-name が事実を入れて 5 方言で照らす）";

    /// <summary>親のキーの形 × 子の側 3 種の格子と、複合の親のキーの行・外した表を前提にする項目の行・親の表を作り直す行</summary>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > RealSqliteForeignKeyToExternalCollationParentRows()
    {
        var collation = SqliteSyncPlanFuzzDialect.TestCollation;
        // 索引の文に照合順序を書いた、列 code の明示の一意の索引（使えるキーと並べる形が共有する）
        var externalIndexSql =
            "CREATE UNIQUE INDEX \"ux_ec_parent_code\" ON \"ec_parent\" (\"code\" COLLATE "
            + collation
            + ");";
        var blockedByIndex = "INDEX ux_ec_parent_code ON ec_parent COLLATE " + collation;
        const string textRowsSql =
            "INSERT INTO \"ec_parent\" (\"id\", \"code\") VALUES (1, 'a'), (2, 'b');";
        const string idColumnSql = "CREATE TABLE \"ec_parent\" (\"id\" INTEGER NOT NULL, ";
        const string idPrimaryKeySql = ", CONSTRAINT \"PK_ec_parent\" PRIMARY KEY (\"id\")";

        // Detail は外して名指しするキー（null なら検査できる＝外さない）、BlockedBy は子の表の作り直しを止める物（null なら止めない）
        (
            string Kind,
            string Description,
            string ParentSql,
            string? Detail,
            string? BlockedBy
        )[] keys =
        [
            (
                "pk",
                "親の主キー",
                "CREATE TABLE \"ec_parent\" (\"code\" TEXT COLLATE "
                    + collation
                    + " NOT NULL, \"label\" TEXT NULL, CONSTRAINT \"PK_ec_parent\" PRIMARY KEY (\"code\"));"
                    + "INSERT INTO \"ec_parent\" (\"code\") VALUES ('a'), ('b');",
                "PRIMARY KEY (code) COLLATE " + collation,
                null
            ),
            (
                "inline-unique",
                "親の列のインラインの UNIQUE",
                "CREATE TABLE \"ec_parent\" (\"id\" INTEGER NOT NULL, \"code\" TEXT COLLATE "
                    + collation
                    + " NULL UNIQUE, \"label\" TEXT NULL, CONSTRAINT \"PK_ec_parent\" PRIMARY KEY (\"id\"));"
                    + "INSERT INTO \"ec_parent\" (\"id\", \"code\") VALUES (1, 'a'), (2, 'b');",
                "UNIQUE (code) COLLATE " + collation,
                null
            ),
            (
                "unique-index",
                "親の列の照合順序を継ぐ明示の一意の索引",
                "CREATE TABLE \"ec_parent\" (\"id\" INTEGER NOT NULL, \"code\" TEXT COLLATE "
                    + collation
                    + " NULL, \"label\" TEXT NULL, CONSTRAINT \"PK_ec_parent\" PRIMARY KEY (\"id\"));"
                    + "CREATE UNIQUE INDEX \"ux_ec_parent_code\" ON \"ec_parent\" (\"code\");"
                    + "INSERT INTO \"ec_parent\" (\"id\", \"code\") VALUES (1, 'a'), (2, 'b');",
                "INDEX ux_ec_parent_code COLLATE " + collation,
                blockedByIndex
            ),
            (
                "index-collate",
                "索引の文に照合順序を書いた一意の索引",
                "CREATE TABLE \"ec_parent\" (\"id\" INTEGER NOT NULL, \"code\" TEXT NULL, \"label\" TEXT NULL, CONSTRAINT \"PK_ec_parent\" PRIMARY KEY (\"id\"));"
                    + "CREATE UNIQUE INDEX \"ux_ec_parent_code\" ON \"ec_parent\" (\"code\" COLLATE "
                    + collation
                    + ");"
                    + "INSERT INTO \"ec_parent\" (\"id\", \"code\") VALUES (1, 'a'), (2, 'b');",
                "INDEX ux_ec_parent_code COLLATE " + collation,
                blockedByIndex
            ),
            (
                "control-nocase",
                "接続にある照合順序 NOCASE の親の主キー（対照）",
                "CREATE TABLE \"ec_parent\" (\"code\" TEXT COLLATE NOCASE NOT NULL, \"label\" TEXT NULL, CONSTRAINT \"PK_ec_parent\" PRIMARY KEY (\"code\"));"
                    + "INSERT INTO \"ec_parent\" (\"code\") VALUES ('a'), ('b');",
                null,
                null
            ),
            // 同じ列に、検査に使えるキーと DB の外の照合順序の索引が両方ある（SQLite は使えるキーで検査する。索引は子の表の作り直しだけを止める）
            (
                "pk-and-external-index",
                "主キーと DB の外の照合順序の一意の索引が同じ列にある親",
                "CREATE TABLE \"ec_parent\" (\"code\" TEXT NOT NULL, CONSTRAINT \"PK_ec_parent\" PRIMARY KEY (\"code\"));"
                    + externalIndexSql
                    + "INSERT INTO \"ec_parent\" (\"code\") VALUES ('a'), ('b');",
                null,
                blockedByIndex
            ),
            (
                "rowid-pk-and-external-index",
                "整数の主キーと DB の外の照合順序の一意の索引が同じ列にある親",
                "CREATE TABLE \"ec_parent\" (\"code\" INTEGER NOT NULL, CONSTRAINT \"PK_ec_parent\" PRIMARY KEY (\"code\"));"
                    + externalIndexSql
                    + "INSERT INTO \"ec_parent\" (\"code\") VALUES (1), (2);",
                null,
                blockedByIndex
            ),
            (
                "without-rowid-pk-and-external-index",
                "WITHOUT ROWID の主キーと DB の外の照合順序の一意の索引が同じ列にある親",
                "CREATE TABLE \"ec_parent\" (\"code\" TEXT NOT NULL, CONSTRAINT \"PK_ec_parent\" PRIMARY KEY (\"code\")) WITHOUT ROWID;"
                    + externalIndexSql
                    + "INSERT INTO \"ec_parent\" (\"code\") VALUES ('a'), ('b');",
                null,
                blockedByIndex
            ),
            (
                "unique-constraint-and-external-index",
                "一意制約と DB の外の照合順序の一意の索引が同じ列にある親",
                idColumnSql
                    + "\"code\" TEXT NULL"
                    + idPrimaryKeySql
                    + ", CONSTRAINT \"UQ_ec_parent_code\" UNIQUE (\"code\"));"
                    + externalIndexSql
                    + textRowsSql,
                null,
                blockedByIndex
            ),
            (
                "unique-index-and-external-index",
                "検査に使える明示の一意の索引と DB の外の照合順序の一意の索引が同じ列にある親",
                idColumnSql
                    + "\"code\" TEXT NULL"
                    + idPrimaryKeySql
                    + ");"
                    + "CREATE UNIQUE INDEX \"ux_ec_parent_code_plain\" ON \"ec_parent\" (\"code\");"
                    + externalIndexSql
                    + textRowsSql,
                null,
                blockedByIndex
            ),
            // 列の既定の照合順序が組み込みのもので、索引も列の既定と同じなら使える（既定が BINARY でなくてもよい）
            (
                "nocase-unique-and-external-index",
                "照合順序 NOCASE の列の一意制約と DB の外の照合順序の一意の索引が同じ列にある親",
                idColumnSql
                    + "\"code\" TEXT COLLATE NOCASE NULL"
                    + idPrimaryKeySql
                    + ", CONSTRAINT \"UQ_ec_parent_code\" UNIQUE (\"code\"));"
                    + externalIndexSql
                    + textRowsSql,
                null,
                blockedByIndex
            ),
            // 整数の主キーは索引を持たず、列に書いた照合順序を検査が読まない
            (
                "rowid-pk-with-external-collation",
                "DB の外の照合順序を書いた整数の主キーの親",
                "CREATE TABLE \"ec_parent\" (\"code\" INTEGER COLLATE "
                    + collation
                    + " NOT NULL, CONSTRAINT \"PK_ec_parent\" PRIMARY KEY (\"code\"));"
                    + "INSERT INTO \"ec_parent\" (\"code\") VALUES (1), (2);",
                null,
                null
            ),
            // どの照合順序も接続にあるが、列の既定と違うキーは外部キーの親のキーにならない（foreign key mismatch）
            (
                "nocase-only-unique",
                "列の既定と違う組み込みの照合順序の一意制約だけの親",
                idColumnSql
                    + "\"code\" TEXT NULL"
                    + idPrimaryKeySql
                    + ", CONSTRAINT \"UQ_ec_parent_code\" UNIQUE (\"code\" COLLATE NOCASE));"
                    + textRowsSql,
                "UNIQUE (code) COLLATE NOCASE",
                null
            ),
            (
                "external-pk-and-nocase-index",
                "DB の外の照合順序の列の主キーと組み込みの照合順序の一意の索引が同じ列にある親",
                "CREATE TABLE \"ec_parent\" (\"code\" TEXT COLLATE "
                    + collation
                    + " NOT NULL, CONSTRAINT \"PK_ec_parent\" PRIMARY KEY (\"code\"));"
                    + "CREATE UNIQUE INDEX \"ux_ec_parent_code_nocase\" ON \"ec_parent\" (\"code\" COLLATE NOCASE);"
                    + "INSERT INTO \"ec_parent\" (\"code\") VALUES ('a'), ('b');",
                "PRIMARY KEY (code) COLLATE " + collation,
                null
            ),
            (
                "nocase-index-and-external-index",
                "列の既定と違う組み込みの照合順序の一意の索引と DB の外の照合順序の一意の索引だけの親",
                idColumnSql
                    + "\"code\" TEXT NULL"
                    + idPrimaryKeySql
                    + ");"
                    + "CREATE UNIQUE INDEX \"ux_ec_parent_code_nocase\" ON \"ec_parent\" (\"code\" COLLATE NOCASE);"
                    + externalIndexSql
                    + textRowsSql,
                "INDEX ux_ec_parent_code COLLATE " + collation,
                blockedByIndex
            ),
            // 表の制約に直に書いた照合順序は、親のキーに使えず、ほかの表の作り直しも止める
            (
                "constraint-collate",
                "表の一意制約に DB の外の照合順序を書いた親",
                idColumnSql
                    + "\"code\" TEXT NULL"
                    + idPrimaryKeySql
                    + ", CONSTRAINT \"UQ_ec_parent_code\" UNIQUE (\"code\" COLLATE "
                    + collation
                    + "));"
                    + textRowsSql,
                "UNIQUE (code) COLLATE " + collation,
                "UNIQUE (code) ON ec_parent COLLATE " + collation
            ),
        ];
        const string otherSql =
            "CREATE TABLE \"ec_other\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_ec_other\" PRIMARY KEY (\"id\"));"
            + "INSERT INTO \"ec_other\" (\"id\") VALUES (1);";
        // 子の側の表：外部キーの無い ec_plain と、親のキーへの外部キーを DB で既に持つ ec_child（どの行の値も親にある）。索引の文に照合順序を
        // 書いた親のキーは外部キーの親のキーに使えず、外部キーの検査の下の INSERT が foreign key mismatch で断られるので、検査を切って入れる
        const string childrenSql =
            "PRAGMA foreign_keys = OFF;"
            + "CREATE TABLE \"ec_plain\" (\"id\" INTEGER NOT NULL, \"code\" TEXT NULL, CONSTRAINT \"PK_ec_plain\" PRIMARY KEY (\"id\"));"
            + "INSERT INTO \"ec_plain\" (\"id\", \"code\") VALUES (1, 'a');"
            + "CREATE TABLE \"ec_child\" (\"id\" INTEGER NOT NULL, \"code\" TEXT NULL, \"ref\" TEXT NULL, CONSTRAINT \"PK_ec_child\" PRIMARY KEY (\"id\"), "
            + "CONSTRAINT \"FK_ec_child_parent\" FOREIGN KEY (\"code\") REFERENCES \"ec_parent\" (\"code\"));"
            + "INSERT INTO \"ec_child\" (\"id\", \"code\", \"ref\") VALUES (1, 'a', 'b');"
            + "PRAGMA foreign_keys = ON;";

        static string ForeignKeysOf(string table) =>
            "SELECT \"from\" || '>' || \"table\" || '.' || \"to\" AS c FROM pragma_foreign_key_list('"
            + table
            + "') ORDER BY \"from\";";

        static void AddUnrelatedColumn(ExpectationSchema s) =>
            s["ec_other"].Columns.Add(ExpectationSchema.Nullable("memo", "TEXT"));

        foreach (var key in keys)
        {
            var uncheckable = key.Detail is not null;
            var blocksOtherRebuilds = key.BlockedBy is not null;
            // 子の値は親にある値（整数の主キーの親は 1 と 2）
            var children = key.Kind.StartsWith("rowid-pk", System.StringComparison.Ordinal)
                ? childrenSql.Replace("'a'", "'1'").Replace("'b'", "'2'")
                : childrenSql;

            RealStage Stage(RealStage r) =>
                r.LiveSql(otherSql)
                    .RawSetup(key.ParentSql + children)
                    .Query("plain-fk", ForeignKeysOf("ec_plain"))
                    .Query("child-fk", ForeignKeysOf("ec_child"))
                    .Query("new-fk", ForeignKeysOf("ec_new"));

            // 子の側 1：外部キーの無い既存の表へ外部キーを足す（SQLite は子の表を作り直す）
            yield return Row(
                    $"realdb-fk-to-external-collation-parent-{key.Kind}-existing-child-add-fk-"
                        + (
                            blocksOtherRebuilds ? "is-blocked-by-index"
                            : uncheckable ? "is-excluded-and-named"
                            : "commits"
                        ),
                    $"[Integration] SQLite 同期: {key.Description}への外部キーを外部キーの無い既存の表へ足す"
                        + (
                            blocksOtherRebuilds
                                ? "子の表の作り直しは、親の索引が止めて名指しし、無関係な列の追加はコミットする"
                            : uncheckable
                                ? "外部キーの追加は、外して名指しし、無関係な列の追加はコミットする"
                            : "と、同期はその外部キーを作ってコミットする"
                        ),
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    AddUnrelatedColumn(s);
                    s.Fk("ec_parent", "ec_plain", "fk_ec_plain_parent", ("code", "code"));
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    Stage(r)
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.After.Single("col ec_other.memo *");

                            if (!uncheckable && !blocksOtherRebuilds)
                            {
                                e.Warnings.Absent("ForeignKeyToUncheckableParentKey*");
                                e.Excluded.Empty();
                                e.Probe("plain-fk").Exact("code>ec_parent.code");
                                return;
                            }

                            if (blocksOtherRebuilds)
                            {
                                // 子の表の作り直しは規則の表で前の作り直しを止める物の規則が外すので、外部キーの規則は重ねて名指ししない
                                e.Warnings.Exact(
                                    "TableRebuildBlockedByExternalDefinition(ec_plain): "
                                        + key.BlockedBy
                                );
                            }
                            else
                            {
                                e.Warnings.Exact(
                                    "ForeignKeyToUncheckableParentKey(ec_plain): fk_ec_plain_parent (ec_parent: "
                                        + key.Detail
                                        + ")"
                                );
                            }

                            e.Excluded.Exact("AddForeignKey *");
                            e.Probe("plain-fk").Empty();
                        })
                )
                .Tagged(UncheckableParentKeyLedger());

            // 子の側 2：外部キーつきの表を足す（規則は表の追加を外し、外部キーの項目は依存の除外が外す）
            yield return Row(
                    $"realdb-fk-to-external-collation-parent-{key.Kind}-added-table-with-fk-"
                        + (uncheckable ? "is-excluded-and-named" : "commits"),
                    $"[Integration] SQLite 同期: {key.Description}への外部キーを持つ表を足す"
                        + (
                            uncheckable
                                ? "と、表の追加を外して名指しし、無関係な列の追加はコミットする"
                                : "と、同期はその表と外部キーを作ってコミットする"
                        ),
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    AddUnrelatedColumn(s);
                    s.Table(
                        "ec_new",
                        ExpectationSchema.Pk("id", "INTEGER"),
                        ExpectationSchema.Nullable("code", "TEXT")
                    );
                    s.Fk("ec_parent", "ec_new", "fk_ec_new_parent", ("code", "code"));
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    Stage(r)
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.After.Single("col ec_other.memo *");

                            if (!uncheckable)
                            {
                                e.Warnings.Absent("ForeignKeyToUncheckableParentKey*");
                                e.Excluded.Empty();
                                e.Probe("new-fk").Exact("code>ec_parent.code");
                                return;
                            }

                            // 図の上で候補キーを証明できない親（明示の一意の索引）でも、候補キーの警告は計画に残った外部キーだけを
                            // 名指しするので、外した表の外部キーには出ない
                            e.Warnings.Exact(
                                "ForeignKeyToUncheckableParentKey(ec_new): fk_ec_new_parent (ec_parent: "
                                    + key.Detail
                                    + ")",
                                "SelectedItemRequiresUnselectedItem(ec_new): fk_ec_new_parent (ec_new)"
                            );
                            e.Excluded.Exact("AddTable ec_new", "AddForeignKey *");
                            e.After.Absent("table ec_new");
                        })
                )
                .Tagged(UncheckableParentKeyLedger());

            // 子の側 3：前から検査が断られる子の表へ、同じ親のキーへの外部キーをもう 1 つ足す（実行器はこの子の表を比べないので外さない）
            yield return Row(
                    $"realdb-fk-to-external-collation-parent-{key.Kind}-uncheckable-child-add-fk-"
                        + (blocksOtherRebuilds ? "is-blocked-by-index" : "commits"),
                    $"[Integration] SQLite 同期: {key.Description}への外部キーを、同じ親のキーへの外部キーを既に持つ子の表へもう 1 つ足す"
                        + (
                            blocksOtherRebuilds
                                ? "と、子の表の作り直しは親の索引が止めて名指しする"
                                : "と、規則は外さず、同期はその外部キーを作ってコミットする"
                        ),
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    AddUnrelatedColumn(s);
                    s.Fk("ec_parent", "ec_child", "fk_ec_child_ref", ("code", "ref"));
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    Stage(r)
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.After.Single("col ec_other.memo *");
                            e.Warnings.Absent("ForeignKeyToUncheckableParentKey*");

                            if (blocksOtherRebuilds)
                            {
                                e.Warnings.Exact(
                                    "TableRebuildBlockedByExternalDefinition(ec_child): "
                                        + key.BlockedBy
                                );
                                e.Excluded.Exact("AddForeignKey *");
                                e.Probe("child-fk").Exact("code>ec_parent.code");
                                return;
                            }

                            e.Excluded.Empty();
                            e.Probe("child-fk").Exact("code>ec_parent.code", "ref>ec_parent.code");
                        })
                )
                .Tagged(UncheckableParentKeyLedger());
        }

        var pk = keys[0];

        // 外した表を前提にする項目（その表の外部キーと、ほかの足す表からその表への外部キー）は、次の周の依存の除外が名指しして外す
        yield return Row(
                "realdb-fk-to-external-collation-parent-pk-added-table-dependents-are-excluded-and-named",
                "[Integration] SQLite 同期: 親の主キーが DB の外の照合順序を使う外部キーつきの表の追加を外すと、その表の外部キーと、ほかの足す表から"
                    + "その表への外部キーを、依存の除外が名指しして外す",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                AddUnrelatedColumn(s);
                s.Table(
                    "ec_new",
                    ExpectationSchema.Pk("id", "INTEGER"),
                    ExpectationSchema.Nullable("code", "TEXT")
                );
                s.Fk("ec_parent", "ec_new", "fk_ec_new_parent", ("code", "code"));
                s.Table(
                    "ec_grand",
                    ExpectationSchema.Pk("id", "INTEGER"),
                    ExpectationSchema.Nullable("new_id", "INTEGER")
                );
                s.Fk("ec_new", "ec_grand", "fk_ec_grand_new", ("id", "new_id"));
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(otherSql)
                    .RawSetup(pk.ParentSql + childrenSql)
                    .Query("grand-fk", ForeignKeysOf("ec_grand"))
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Warnings.Exact(
                            "ForeignKeyToUncheckableParentKey(ec_new): fk_ec_new_parent (ec_parent: "
                                + pk.Detail
                                + ")",
                            "SelectedItemRequiresUnselectedItem(ec_new): fk_ec_new_parent (ec_new)",
                            "SelectedItemRequiresUnselectedItem(ec_grand): fk_ec_grand_new (ec_new)"
                        );
                        e.Excluded.Exact("AddTable ec_new", "AddForeignKey *", "AddForeignKey *");
                        e.After.Absent("table ec_new");
                        e.After.Contains("col ec_other.memo *");
                        e.Probe("grand-fk").Empty();
                    })
            )
            .Tagged(UncheckableParentKeyLedger());

        // 外部キーの作り直し（親を移す）も、新しい親のキーが検査できなければ作り直しごと外して名指しする（DB の外部キーは古い親のまま残る）
        yield return Row(
                "realdb-fk-to-external-collation-parent-pk-alter-fk-onto-it-is-excluded-and-named",
                "[Integration] SQLite 同期: 既存の外部キーの親を、主キーが DB の外の照合順序を使う親へ移す作り直しは、外して名指しし、"
                    + "無関係な列の追加はコミットする",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                AddUnrelatedColumn(s);
                var retarget = s["ec_retarget"].Id;
                s.Relationships.RemoveAll(r =>
                    r.SourceEntityId == retarget || r.TargetEntityId == retarget
                );
                s.Fk("ec_parent", "ec_retarget", "fk_ec_retarget_parent", ("code", "code"));
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(otherSql)
                    .RawSetup(
                        pk.ParentSql
                            + childrenSql
                            + "CREATE TABLE \"ec_retarget\" (\"id\" INTEGER NOT NULL, \"code\" TEXT NULL, CONSTRAINT \"PK_ec_retarget\" PRIMARY KEY (\"id\"), "
                            + "CONSTRAINT \"fk_ec_retarget_other\" FOREIGN KEY (\"code\") REFERENCES \"ec_other\" (\"id\"));"
                            + "INSERT INTO \"ec_retarget\" (\"id\", \"code\") VALUES (1, NULL);"
                    )
                    .Query("retarget-fk", ForeignKeysOf("ec_retarget"))
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Warnings.Exact(
                            "ForeignKeyToUncheckableParentKey(ec_retarget): fk_ec_retarget_parent (ec_parent: "
                                + pk.Detail
                                + ")"
                        );
                        e.Excluded.Exact("AlterForeignKey *");
                        e.After.Contains("col ec_other.memo *");
                        e.Probe("retarget-fk").Exact("code>ec_other.id");
                    })
            )
            .Tagged(UncheckableParentKeyLedger());

        // 前から検査が断られる子の表へ、別の検査できない親のキーへの外部キーを足しても外さない（実行器は子の表ごと比べない。
        // 同じ親のキーへの外部キーを持つときだけ飛ばす判定にすると、この行が赤になる）
        yield return Row(
                "realdb-fk-to-external-collation-parent-pk-uncheckable-child-add-fk-to-other-uncheckable-parent-commits",
                "[Integration] SQLite 同期: DB の外の照合順序の親への外部キーを既に持つ子の表へ、主キーが DB の外の照合順序を使う別の親への外部キーを"
                    + "足すと、規則は外さず、同期はその外部キーを作ってコミットする",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                AddUnrelatedColumn(s);
                s.Fk("ec_parent2", "ec_child", "fk_ec_child_parent2", ("code", "ref"));
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(otherSql)
                    .RawSetup(
                        pk.ParentSql
                            + "CREATE TABLE \"ec_parent2\" (\"code\" TEXT COLLATE "
                            + collation
                            + " NOT NULL, CONSTRAINT \"PK_ec_parent2\" PRIMARY KEY (\"code\"));"
                            + "INSERT INTO \"ec_parent2\" (\"code\") VALUES ('b');"
                            + childrenSql
                    )
                    .Query("child-fk", ForeignKeysOf("ec_child"))
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Warnings.Absent("ForeignKeyToUncheckableParentKey*");
                        e.Excluded.Empty();
                        e.After.Contains("col ec_other.memo *");
                        e.Probe("child-fk").Exact("code>ec_parent.code", "ref>ec_parent2.code");
                    })
            )
            .Tagged(UncheckableParentKeyLedger());

        // 親の表を同じ同期で作り直しても外す（保守側（除外）。作らない形の宣言の Pending）
        yield return Row(
                "realdb-fk-to-external-collation-parent-pk-with-parent-rebuild-is-excluded-and-named",
                "[Integration] SQLite 同期: 親の主キーが DB の外の照合順序を使う親の表を同じ同期で作り直しても、その親への外部キーの追加は外して"
                    + "名指しし、親の表の作り直しは COLLATE を落とす警告でコミットする",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                s.Col("ec_parent", "label").DataType = "VARCHAR(20)";
                s.Fk("ec_parent", "ec_plain", "fk_ec_plain_parent", ("code", "code"));
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(otherSql)
                    .RawSetup(pk.ParentSql + childrenSql)
                    .Query("plain-fk", ForeignKeysOf("ec_plain"))
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Warnings.Contains(
                            "ForeignKeyToUncheckableParentKey(ec_plain): fk_ec_plain_parent (ec_parent: "
                                + pk.Detail
                                + ")"
                        );
                        e.Warnings.Contains(
                            "TableRebuildDropsColumnAttribute(ec_parent): COLLATE*"
                        );
                        e.Excluded.Exact("AddForeignKey *");
                        e.After.Contains("col ec_parent.label VARCHAR(20) *");
                        e.Probe("plain-fk").Empty();
                    })
            )
            .Tagged(UncheckableParentKeyLedger());

        // 複合の親のキー：1 列でも使えなければ検査できず、別の並びでも全部の列が使えるキーがあれば検査できる
        (string Kind, string Description, string KeySql, string? Detail)[] composites =
        [
            (
                "one-external-column",
                "1 列だけ DB の外の照合順序の複合の主キー",
                "\"b\" TEXT COLLATE "
                    + collation
                    + " NOT NULL, CONSTRAINT \"PK_ec_parent\" PRIMARY KEY (\"a\", \"b\"));",
                "PRIMARY KEY (a, b) COLLATE " + collation
            ),
            (
                "usable-key-and-external-index",
                "複合の主キーと、列の並びの違う DB の外の照合順序の一意の索引がある親",
                "\"b\" TEXT NOT NULL, CONSTRAINT \"PK_ec_parent\" PRIMARY KEY (\"a\", \"b\"));"
                    + "CREATE UNIQUE INDEX \"ux_ec_parent_ba\" ON \"ec_parent\" (\"b\" COLLATE "
                    + collation
                    + ", \"a\");",
                null
            ),
        ];

        foreach (var (kind, description, keySql, detail) in composites)
        {
            yield return Row(
                    $"realdb-fk-to-external-collation-parent-composite-{kind}-added-table-with-fk-"
                        + (detail is null ? "commits" : "is-excluded-and-named"),
                    $"[Integration] SQLite 同期: {description}への複合の外部キーを持つ表を足す"
                        + (
                            detail is null
                                ? "と、同期はその表と外部キーを作ってコミットする"
                                : "と、表の追加を外して名指しする"
                        ),
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    AddUnrelatedColumn(s);
                    s.Table(
                        "ec_new",
                        ExpectationSchema.Pk("id", "INTEGER"),
                        ExpectationSchema.Nullable("a", "TEXT"),
                        ExpectationSchema.Nullable("b", "TEXT")
                    );
                    s.Fk("ec_parent", "ec_new", "fk_ec_new_parent", ("a", "a"), ("b", "b"));
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(otherSql)
                        .RawSetup(
                            "CREATE TABLE \"ec_parent\" (\"a\" TEXT NOT NULL, "
                                + keySql
                                + "INSERT INTO \"ec_parent\" (\"a\", \"b\") VALUES ('a', 'b');"
                        )
                        .Query("new-fk", ForeignKeysOf("ec_new"))
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.After.Single("col ec_other.memo *");

                            if (detail is null)
                            {
                                e.Warnings.Absent("ForeignKeyToUncheckableParentKey*");
                                e.Excluded.Empty();
                                e.Probe("new-fk").Exact("a>ec_parent.a", "b>ec_parent.b");
                                return;
                            }

                            e.Warnings.Contains(
                                $"ForeignKeyToUncheckableParentKey(ec_new): fk_ec_new_parent (ec_parent: {detail})"
                            );
                            e.Excluded.Exact("AddTable ec_new", "AddForeignKey *");
                            e.After.Absent("table ec_new");
                        })
                )
                .Tagged(UncheckableParentKeyLedger());
        }
    }
}
