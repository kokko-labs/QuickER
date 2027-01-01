using System.Collections.Generic;
using QuickER.Dialects;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 実 DB の段：同期が足す外部キーの親のキーを、実行器の接続では検査に使えないとき、計画は外さずに流し、実行器が巻き戻して何も変えないこと（SQLite）
/// </summary>
/// <remarks>
/// <para>
/// 親の表 ec_parent の列 code のキーは、照合順序 <see cref="SqliteSyncPlanFuzzDialect.TestCollation"/> を使う。照合順序はテストの側の接続
/// （生の準備・問い合わせ）にだけ登録し、製品の取込・計画・実行器の接続には無い。同期の前に検査できた子の表の、同期の後の検査が断られるので、
/// 実行器は同期の全体を巻き戻す（<c>src/QuickER.Provider.Sqlite/CLAUDE.md</c>「同期実行器」）。
/// </para>
/// <para>
/// 断る文は 2 つ：列の既定の照合順序が接続に無いキー（主キー・列のインラインの UNIQUE・列の COLLATE を継ぐ明示の一意の索引）は
/// <c>no such collation sequence</c>、照合順序が列の既定と違うキーしか無い列（索引か表の制約に COLLATE を書いた形。接続にある NOCASE も同じ）は
/// <c>foreign key mismatch</c>。対照（列の既定が NOCASE の主キー）はコミットする。sql のある索引のキーが使えない照合順序なら、ほかの表の
/// 作り直しを止めて名指しする（<c>TableRebuildBlockedByExternalDefinition</c>）。
/// </para>
/// <para>
/// 使えるキーと並ぶ親のキー：同じ列に、使えるキー（主キー・rowid の別名の主キー・WITHOUT ROWID の主キー・UNIQUE 制約・一意の索引・複合の主キー）と
/// DB の外の照合順序の索引の両方がある形。SQLite は使えるキーで検査できるので、同期はコミットする。
/// </para>
/// <para>
/// 子の側は 3 種：外部キーの無い既存の表 ec_plain への外部キーの追加（SQLite は子の表を作り直す）・外部キーつきの表 ec_new の追加・前から検査が
/// 断られる子の表 ec_child（同じ親のキーへの外部キーを DB で既に持つ）への外部キーの追加（実行器は同期の前から検査の断られる子の表の行を
/// 比べず、参照先のキーの有無だけを比べる）。どの行も無関係な表 ec_other への列の追加を一緒に選び、コミットする行はその列が増え、巻き戻る行は
/// 何も変わらない。
/// </para>
/// <para>
/// 親の表を同じ同期で作り直す形は、作り直しが列の COLLATE を落とすので検査が通り、コミットする。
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

    private const string UncheckableKeyOutsideModel =
        "モデルの外の物：キーの照合順序は図に入らず、計画は実行器の接続で検査に使えるキーかを知らない";

    private const string SqliteUncheckableParentKeyOnly =
        "DB の外で登録した照合順序を親のキーに使え、実行器が同期の後に子の表ごとに外部キーを検査する方言は SQLite だけ";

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

        // 列の既定の照合順序が接続に無いキーと、照合順序が列の既定と違うキーしか無い列を、SQLite が断る文
        var missing = "no such collation sequence: " + collation;
        const string mismatch = "foreign key mismatch";

        // Refusal は同期の後の検査を断る文（null なら検査できる＝コミットする）、BlockedBy は子の表の作り直しを止める物（null なら止めない）
        (
            string Kind,
            string Description,
            string ParentSql,
            string? Refusal,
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
                missing,
                null
            ),
            (
                "inline-unique",
                "親の列のインラインの UNIQUE",
                "CREATE TABLE \"ec_parent\" (\"id\" INTEGER NOT NULL, \"code\" TEXT COLLATE "
                    + collation
                    + " NULL UNIQUE, \"label\" TEXT NULL, CONSTRAINT \"PK_ec_parent\" PRIMARY KEY (\"id\"));"
                    + "INSERT INTO \"ec_parent\" (\"id\", \"code\") VALUES (1, 'a'), (2, 'b');",
                missing,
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
                missing,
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
                mismatch,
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
                mismatch,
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
                missing,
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
                mismatch,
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
                mismatch,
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

        static RealStage Unwarned(RealStage stage) =>
            stage.ExpectsUnwarnedFailure(UncheckableKeyOutsideModel);

        // 何も外さずに流し、同期の後の検査が断られて巻き戻る（child は検査を断られた子の表）
        static void RollsBack(ExpectationBuilder e, string refusal, string child)
        {
            e.Warnings.Empty();
            e.Excluded.Empty();
            e.Outcome.Exact(
                refusal == mismatch
                    ? $"failed: *{child} (*{mismatch} - \"{child}\" referencing \"ec_parent\"*"
                    : $"failed: *{child} (*{refusal}*"
            );
            e.Unchanged();
        }

        foreach (var key in keys)
        {
            var uncheckable = key.Refusal is not null;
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
                            : uncheckable ? "rolls-back"
                            : "commits"
                        ),
                    $"[Integration] SQLite 同期: {key.Description}への外部キーを外部キーの無い既存の表へ足す"
                        + (
                            blocksOtherRebuilds
                                ? "子の表の作り直しは、親の索引が止めて名指しし、無関係な列の追加はコミットする"
                            : uncheckable ? "と、同期の後の検査が断られて巻き戻る"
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
                    (uncheckable && !blocksOtherRebuilds ? Unwarned(Stage(r)) : Stage(r)).Expect(
                        e =>
                        {
                            if (uncheckable && !blocksOtherRebuilds)
                            {
                                RollsBack(e, key.Refusal!, "ec_plain");
                                return;
                            }

                            e.Outcome.Exact("committed");
                            e.After.Single("col ec_other.memo *");

                            if (!blocksOtherRebuilds)
                            {
                                e.Excluded.Empty();
                                e.Probe("plain-fk").Exact("code>ec_parent.code");
                                return;
                            }

                            // 子の表の作り直しは、作り直しを止める物の規則が外す
                            e.Warnings.Exact(
                                "TableRebuildBlockedByExternalDefinition(ec_plain): "
                                    + key.BlockedBy
                            );
                            e.Excluded.Exact("AddForeignKey *");
                            e.Probe("plain-fk").Empty();
                        }
                    )
                )
                .Tagged(UncheckableParentKeyLedger());

            // 子の側 2：外部キーつきの表を足す（実行器は同期で作った表も検査する）
            yield return Row(
                    $"realdb-fk-to-external-collation-parent-{key.Kind}-added-table-with-fk-"
                        + (uncheckable ? "rolls-back" : "commits"),
                    $"[Integration] SQLite 同期: {key.Description}への外部キーを持つ表を足す"
                        + (
                            uncheckable
                                ? "と、同期の後の検査が断られて巻き戻る"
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
                    (uncheckable ? Unwarned(Stage(r)) : Stage(r)).Expect(e =>
                    {
                        if (uncheckable)
                        {
                            RollsBack(e, key.Refusal!, "ec_new");
                            return;
                        }

                        e.Outcome.Exact("committed");
                        e.After.Single("col ec_other.memo *");
                        e.Excluded.Empty();
                        e.Probe("new-fk").Exact("code>ec_parent.code");
                    })
                )
                .Tagged(UncheckableParentKeyLedger());

            // 子の側 3：前から検査が断られる子の表へ、同じ親のキーへの外部キーをもう 1 つ足す（実行器は、照合順序が接続に
            // 無いだけのキーは使えるとみなし、照合順序が列の既定と違うキーは使えないと断って戻す）
            var withoutKey = key.Kind == "nocase-only-unique";
            yield return Row(
                    $"realdb-fk-to-external-collation-parent-{key.Kind}-uncheckable-child-add-fk-"
                        + (
                            blocksOtherRebuilds ? "is-blocked-by-index"
                            : withoutKey ? "is-rolled-back"
                            : "commits"
                        ),
                    $"[Integration] SQLite 同期: {key.Description}への外部キーを、同じ親のキーへの外部キーを既に持つ子の表へもう 1 つ足す"
                        + (
                            blocksOtherRebuilds ? "と、子の表の作り直しは親の索引が止めて名指しする"
                            : withoutKey ? "と、参照先に使えるキーが無いので同期を巻き戻す"
                            : "と、同期はその外部キーを作ってコミットする"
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
                    (
                        withoutKey
                            ? Stage(r)
                                .ExpectsUnwarnedFailure(
                                    "モデルの外の物：一意制約に書いた照合順序は図に入らず、計画はその一意制約を使えるキーとみなす"
                                )
                            : Stage(r)
                    ).Expect(e =>
                    {
                        if (withoutKey)
                        {
                            e.Excluded.Empty();
                            e.Outcome.Exact("failed: *ec_child (ref) -> ec_parent (code)");
                            e.Unchanged();
                            return;
                        }

                        e.Outcome.Exact("committed");
                        e.After.Single("col ec_other.memo *");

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

        // 検査できない表を、ほかの足す表が参照しても、何も外さずに巻き戻る
        yield return Row(
                "realdb-fk-to-external-collation-parent-pk-added-table-with-dependents-rolls-back",
                "[Integration] SQLite 同期: 親の主キーが DB の外の照合順序を使う外部キーつきの表と、その表を参照するほかの表を足すと、"
                    + "同期の後の検査が断られて巻き戻る",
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
                Unwarned(r.LiveSql(otherSql).RawSetup(pk.ParentSql + childrenSql))
                    .Expect(e => RollsBack(e, pk.Refusal!, "ec_new"))
            )
            .Tagged(UncheckableParentKeyLedger());

        // 外部キーの作り直し（親を移す）も、新しい親のキーが検査できなければ巻き戻る（DB の外部キーは古い親のまま残る）
        yield return Row(
                "realdb-fk-to-external-collation-parent-pk-alter-fk-onto-it-rolls-back",
                "[Integration] SQLite 同期: 既存の外部キーの親を、主キーが DB の外の照合順序を使う親へ移す作り直しは、"
                    + "同期の後の検査が断られて巻き戻る",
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
                    .ExpectsUnwarnedFailure(UncheckableKeyOutsideModel)
                    .Expect(e => RollsBack(e, pk.Refusal!, "ec_retarget"))
            )
            .Tagged(UncheckableParentKeyLedger());

        // 前から検査が断られる子の表へ、別の検査できない親のキーへの外部キーを足してもコミットする（実行器は子の表の行を比べない）
        yield return Row(
                "realdb-fk-to-external-collation-parent-pk-uncheckable-child-add-fk-to-other-uncheckable-parent-commits",
                "[Integration] SQLite 同期: DB の外の照合順序の親への外部キーを既に持つ子の表へ、主キーが DB の外の照合順序を使う別の親への外部キーを"
                    + "足すと、同期はその外部キーを作ってコミットする",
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
                        e.Excluded.Empty();
                        e.After.Contains("col ec_other.memo *");
                        e.Probe("child-fk").Exact("code>ec_parent.code", "ref>ec_parent2.code");
                    })
            )
            .Tagged(UncheckableParentKeyLedger());

        // 親の表を同じ同期で作り直すと、作り直しが COLLATE を落とすので、足した外部キーを検査できる
        yield return Row(
                "realdb-fk-to-external-collation-parent-pk-with-parent-rebuild-commits",
                "[Integration] SQLite 同期: 親の主キーが DB の外の照合順序を使う親の表を同じ同期で作り直すと、作り直しが COLLATE を落とし"
                    + "（警告する）、その親への外部キーも作ってコミットする",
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
                            "TableRebuildDropsColumnAttribute(ec_parent): COLLATE*"
                        );
                        e.Excluded.Empty();
                        e.After.Contains("col ec_parent.label VARCHAR(20) *");
                        e.Probe("plain-fk").Exact("code>ec_parent.code");
                    })
            )
            .Tagged(UncheckableParentKeyLedger());

        // 複合の親のキー：1 列でも使えなければ検査できず、別の並びでも全部の列が使えるキーがあれば検査できる
        (string Kind, string Description, string KeySql, string? Refusal)[] composites =
        [
            (
                "one-external-column",
                "1 列だけ DB の外の照合順序の複合の主キー",
                "\"b\" TEXT COLLATE "
                    + collation
                    + " NOT NULL, CONSTRAINT \"PK_ec_parent\" PRIMARY KEY (\"a\", \"b\"));",
                missing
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

        static RealStage CompositeStage(RealStage r, string keySql) =>
            r.LiveSql(otherSql)
                .RawSetup(
                    "CREATE TABLE \"ec_parent\" (\"a\" TEXT NOT NULL, "
                        + keySql
                        + "INSERT INTO \"ec_parent\" (\"a\", \"b\") VALUES ('a', 'b');"
                )
                .Query("new-fk", ForeignKeysOf("ec_new"));

        foreach (var (kind, description, keySql, refusal) in composites)
        {
            yield return Row(
                    $"realdb-fk-to-external-collation-parent-composite-{kind}-added-table-with-fk-"
                        + (refusal is null ? "commits" : "rolls-back"),
                    $"[Integration] SQLite 同期: {description}への複合の外部キーを持つ表を足す"
                        + (
                            refusal is null
                                ? "と、同期はその表と外部キーを作ってコミットする"
                                : "と、同期の後の検査が断られて巻き戻る"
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
                    (
                        refusal is null
                            ? CompositeStage(r, keySql)
                            : Unwarned(CompositeStage(r, keySql))
                    ).Expect(e =>
                    {
                        if (refusal is not null)
                        {
                            RollsBack(e, refusal, "ec_new");
                            return;
                        }

                        e.Outcome.Exact("committed");
                        e.After.Single("col ec_other.memo *");
                        e.Excluded.Empty();
                        e.Probe("new-fk").Exact("a>ec_parent.a", "b>ec_parent.b");
                    })
                )
                .Tagged(UncheckableParentKeyLedger());
        }
    }
}
