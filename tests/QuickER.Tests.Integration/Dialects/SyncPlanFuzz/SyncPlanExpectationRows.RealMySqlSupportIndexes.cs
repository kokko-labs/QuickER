using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 実 MySQL の同期スクリプトの行：外部キーを外した後に残る同じ名前の索引の片付け（ほかの外部キーが支えを失うかで決める）と、
/// 別の DB の子の表から接続先の DB の親への外部キー
/// </summary>
internal static partial class SyncPlanExpectationRows
{
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> RealMySqlSupportIndexRows() =>
        [
            // 残る fk_b は自分の索引 (tenant_id, product_id) を持つので、索引 fk_a は要らない。残すと、同じ名前の付け直しが 1061 で断られる
            SupportIndexRow(
                "sibling-shares-only-leading-column",
                "先頭の列だけが同じ外部キーが自分の索引を持てば、外した外部キーの索引を外して同じ名前で付け直せる",
                r =>
                    r.LiveSql(
                        KeyPairTableSql("ix_p")
                            + KeyPairTableSql("ix_q")
                            + "CREATE TABLE `ix_c` (`id` int NOT NULL, `a` int NOT NULL, `b` int NOT NULL, `b2` int NOT NULL, "
                            + "`d` int NOT NULL, PRIMARY KEY (`id`), "
                            + "CONSTRAINT `fk_c` FOREIGN KEY (`a`, `b`) REFERENCES `ix_p` (`a`, `b`), "
                            + "CONSTRAINT `fk_b` FOREIGN KEY (`a`, `d`) REFERENCES `ix_q` (`a`, `b`));"
                    ),
                s => RetargetForeignKey(s, "ix_p", ("a", "a"), ("b", "b2")),
                ["fk_c first_column=a", "fk_b first_column=a"],
                "fk ix_c fk_c *",
                "fk ix_c fk_b *"
            ),
            // fk_b (a) は索引 fk_c (a, b) の先頭で支えられ、自分の索引を持たない。索引を外すと 1553 なので、fk_b の名前へ付け替える
            SupportIndexRow(
                "sibling-supported-by-dropped-index",
                "先頭の列だけの外部キーがほかの索引を持たなければ、索引を付け替えて同じ名前で付け直せる",
                r =>
                    r.LiveSql(
                        KeyPairTableSql("ix_p")
                            + "CREATE TABLE `ix_q` (`a` int NOT NULL, PRIMARY KEY (`a`));"
                            + "CREATE TABLE `ix_c` (`id` int NOT NULL, `a` int NOT NULL, `b` int NOT NULL, `b2` int NOT NULL, "
                            + "PRIMARY KEY (`id`), "
                            + "CONSTRAINT `fk_c` FOREIGN KEY (`a`, `b`) REFERENCES `ix_p` (`a`, `b`), "
                            + "CONSTRAINT `fk_b` FOREIGN KEY (`a`) REFERENCES `ix_q` (`a`));"
                    ),
                s => RetargetForeignKey(s, "ix_p", ("a", "a"), ("b", "b2")),
                ["fk_c first_column=a", "fk_b first_column=a"],
                "fk ix_c fk_c *",
                "fk ix_c fk_b *"
            ),
            // fk_b (a, d) は索引 (a) では支えられず、自分の索引を持つので、手で作った索引 fk_c (a) は要らない
            SupportIndexRow(
                "sibling-longer-than-index",
                "索引より列の多い外部キーは索引に支えられないので、外した外部キーの索引を外して同じ名前で付け直せる",
                r =>
                    r.LiveSql(
                        "CREATE TABLE `ix_p` (`a` int NOT NULL, PRIMARY KEY (`a`));"
                            + KeyPairTableSql("ix_q")
                            + "CREATE TABLE `ix_c` (`id` int NOT NULL, `a` int NOT NULL, `b2` int NOT NULL, `d` int NOT NULL, "
                            + "PRIMARY KEY (`id`), KEY `fk_c` (`a`), KEY `fk_b` (`a`, `d`), "
                            + "CONSTRAINT `fk_c` FOREIGN KEY (`a`) REFERENCES `ix_p` (`a`), "
                            + "CONSTRAINT `fk_b` FOREIGN KEY (`a`, `d`) REFERENCES `ix_q` (`a`, `b`));"
                    ),
                s => RetargetForeignKey(s, "ix_p", ("a", "b2")),
                ["fk_c first_column=b2", "fk_b first_column=a"],
                "fk ix_c fk_c *",
                "fk ix_c fk_b *"
            ),
            // fk_c と fk_b は索引 fk_c (a) を共有し、名前 fk_b は別の列の索引が使っている。どちらの名前も使えないので、別の名前へ付け替える
            SupportIndexRow(
                "sibling-name-taken-by-other-index",
                "残る外部キーの名前を別の列の索引が使っていても、外した外部キーの索引の名前を空けて付け直せる",
                r =>
                    r.LiveSql(
                        "CREATE TABLE `ix_p` (`a` int NOT NULL, PRIMARY KEY (`a`));"
                            + "CREATE TABLE `ix_c` (`id` int NOT NULL, `a` int NOT NULL, `b2` int NOT NULL, `d` int NOT NULL, "
                            + "PRIMARY KEY (`id`), KEY `fk_c` (`a`), KEY `fk_b` (`d`), "
                            + "CONSTRAINT `fk_c` FOREIGN KEY (`a`) REFERENCES `ix_p` (`a`), "
                            + "CONSTRAINT `fk_b` FOREIGN KEY (`a`) REFERENCES `ix_p` (`a`));"
                    ),
                s => RetargetForeignKey(s, "ix_p", ("a", "b2")),
                ["fk_c first_column=b2", "fk_b first_column=d", "ix_ix_c_ca978112 first_column=a"],
                "fk ix_c fk_c *",
                "fk ix_c fk_b *"
            ),
            // 残る外部キーの名前も、付け替えに使う別の名前も、別の列の索引が使っている。付け替えずに残した索引を、付け直す外部キーが使う
            SupportIndexRow(
                "rename-target-taken",
                "付け替える先の名前を別の列の索引が使っていれば、索引をそのまま残して同じ名前で付け直せる",
                r =>
                    r.LiveSql(
                        "CREATE TABLE `ix_p` (`a` int NOT NULL, PRIMARY KEY (`a`));"
                            + "CREATE TABLE `ix_c` (`id` int NOT NULL, `a` int NOT NULL, `d` int NOT NULL, "
                            + "PRIMARY KEY (`id`), KEY `fk_c` (`a`), KEY `fk_b` (`d`), KEY `ix_ix_c_ca978112` (`d`), "
                            + "CONSTRAINT `fk_c` FOREIGN KEY (`a`) REFERENCES `ix_p` (`a`), "
                            + "CONSTRAINT `fk_b` FOREIGN KEY (`a`) REFERENCES `ix_p` (`a`));"
                    ),
                CascadeForeignKey,
                ["fk_c first_column=a", "fk_b first_column=d", "ix_ix_c_ca978112 first_column=d"],
                "fk ix_c fk_c *",
                "fk ix_c fk_b *"
            ),
            // 孫 ix_g が参照するキーは、索引 fk_c のほかに一意制約 uq_c も支える
            SupportIndexRow(
                "referenced-by-grandchild-under-unique",
                "孫の外部キーが参照する列を一意制約も支えれば、外した外部キーの索引を外して付け直せる",
                r =>
                    r.LiveSql(
                        "CREATE TABLE `ix_p` (`id` int NOT NULL, PRIMARY KEY (`id`));"
                            + "CREATE TABLE `ix_c` (`id` int NOT NULL, `a` int NOT NULL, PRIMARY KEY (`id`), "
                            + "KEY `fk_c` (`a`), CONSTRAINT `uq_c` UNIQUE (`a`), "
                            + "CONSTRAINT `fk_c` FOREIGN KEY (`a`) REFERENCES `ix_p` (`id`));"
                            + "CREATE TABLE `ix_g` (`id` int NOT NULL, `p` int NOT NULL, PRIMARY KEY (`id`), "
                            + "CONSTRAINT `fk_g` FOREIGN KEY (`p`) REFERENCES `ix_c` (`a`));"
                    ),
                CascadeForeignKey,
                ["uq_c first_column=a"],
                "fk ix_c fk_c *",
                "fk ix_g fk_g *"
            ),
            // 一意でないキーを参照する外部キーは、設定 restrict_fk_on_non_standard_key が OFF のときだけ作れる。ON の接続では、参照される
            // 表の ALTER TABLE がどれも 1553 で断られるので、同期の接続にも OFF が要る（行の後に既定へ戻す）
            SupportIndexRow(
                "referenced-by-grandchild-only",
                "孫の外部キーが参照する列をほかの索引が支えなければ、索引を残したまま同じ名前で付け直せる",
                r =>
                    r.AdminSetup(
                            AllowNonUniqueParentKeys
                                + "CREATE TABLE `ix_p` (`id` int NOT NULL, PRIMARY KEY (`id`));"
                                + "CREATE TABLE `ix_c` (`id` int NOT NULL, `a` int NOT NULL, PRIMARY KEY (`id`), "
                                + "CONSTRAINT `fk_c` FOREIGN KEY (`a`) REFERENCES `ix_p` (`id`));"
                                + "CREATE TABLE `ix_g` (`id` int NOT NULL, `p` int NOT NULL, PRIMARY KEY (`id`), "
                                + "CONSTRAINT `fk_g` FOREIGN KEY (`p`) REFERENCES `ix_c` (`a`));"
                        )
                        .AdminTeardown(RestrictNonUniqueParentKeys)
                        .LiveSql(
                            "CREATE TABLE `ix_other` (`id` int NOT NULL, PRIMARY KEY (`id`));"
                        ),
                CascadeForeignKey,
                ["ix_ix_c_ca978112 first_column=a"],
                "fk ix_c fk_c *",
                "fk ix_g fk_g *"
            ),
            SupportIndexRow(
                "referenced-by-self-only",
                "同じ表の外部キーが参照する列をほかの索引が支えなければ、索引を残したまま同じ名前で付け直せる",
                r =>
                    r.AdminSetup(
                            AllowNonUniqueParentKeys
                                + "CREATE TABLE `ix_p` (`id` int NOT NULL, PRIMARY KEY (`id`));"
                                + "CREATE TABLE `ix_c` (`id` int NOT NULL, `a` int NOT NULL, `p` int NOT NULL, PRIMARY KEY (`id`), "
                                + "CONSTRAINT `fk_c` FOREIGN KEY (`a`) REFERENCES `ix_p` (`id`), "
                                + "CONSTRAINT `fk_g` FOREIGN KEY (`p`) REFERENCES `ix_c` (`a`));"
                        )
                        .AdminTeardown(RestrictNonUniqueParentKeys)
                        .LiveSql(
                            "CREATE TABLE `ix_other` (`id` int NOT NULL, PRIMARY KEY (`id`));"
                        ),
                CascadeForeignKey,
                ["ix_ix_c_ca978112 first_column=a", "fk_g first_column=p"],
                "fk ix_c fk_c *",
                "fk ix_c fk_g *"
            ),
            .. OtherDatabaseParentRows(),
        ];

    /// <summary>一意でないキーへの外部キーを、これから開く接続と管理者の接続に許す文</summary>
    private const string AllowNonUniqueParentKeys =
        "SET GLOBAL restrict_fk_on_non_standard_key = OFF;"
        + "SET SESSION restrict_fk_on_non_standard_key = OFF;";

    /// <summary>一意でないキーへの外部キーの設定を、サーバーの既定へ戻す文</summary>
    private const string RestrictNonUniqueParentKeys =
        "SET GLOBAL restrict_fk_on_non_standard_key = DEFAULT;"
        + "SET SESSION restrict_fk_on_non_standard_key = DEFAULT;";

    /// <summary>主キー (a, b) の表を作る文</summary>
    private static string KeyPairTableSql(string table) =>
        $"CREATE TABLE `{table}` (`a` int NOT NULL, `b` int NOT NULL, PRIMARY KEY (`a`, `b`));";

    /// <summary>外部キー fk_c の ON DELETE を CASCADE へ変える（外して同じ名前で付け直す）</summary>
    private static void CascadeForeignKey(S s) =>
        s.Relationships.Single(r => r.ConstraintName == "fk_c").OnDelete =
            ForeignKeyReferentialAction.Cascade;

    /// <summary>ix_c の外部キー fk_c を、同じ名前のまま別の列の組へ付け替える</summary>
    private static void RetargetForeignKey(
        S s,
        string parent,
        params (string Parent, string Child)[] pairs
    )
    {
        s.Relationships.RemoveAll(r => r.ConstraintName == "fk_c");
        s.Fk(parent, "ix_c", "fk_c", pairs);
    }

    /// <summary>外した外部キーの索引の片付けの行 1 本（同期がコミットし、残りの差分が無い）</summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="live">DB の作り方</param>
    /// <param name="target">DB の図への変更</param>
    /// <param name="indexes">反映の後の ix_c の、主キーのほかの索引の全部（名前と先頭の列）</param>
    /// <param name="remaining">反映の後に在る外部キー</param>
    private static ScenarioRow<SyncPlanExpectationInput> SupportIndexRow(
        string shape,
        string description,
        System.Action<RealStage> live,
        System.Action<S> target,
        string[] indexes,
        params string[] remaining
    ) =>
        Row(
                $"realdb-mysql-support-index-{shape}",
                $"[Integration] MySQL 同期: {description}",
                DialectNames.MySql
            )
            .TargetFromLive(target)
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
            {
                live(r);
                r.Probe("indexes");
                r.Expect(e =>
                {
                    e.Outcome.Exact("committed");
                    e.After.Single(remaining);
                    e.AfterDiff.Empty();
                    // 要らない索引を残さない
                    e.Probe("indexes").Count("indexes ix_c.* *", indexes.Length + 1);
                    e.Probe("indexes").Single([.. indexes.Select(i => $"indexes ix_c.{i}")]);
                });
            })
            .Tagged(OnlyMySqlTag("m7-su1", OnlyMySqlKeepsForeignKeyIndex));

    /// <summary>外部キーの索引の片付けの行を流さない方言の理由</summary>
    private const string OnlyMySqlKeepsForeignKeyIndex =
        "外部キーの子の列の索引を自動で作るのは MySQL だけで、ほかの方言の同期スクリプトは索引を片付けない";

    /// <summary>MySQL だけの行の札</summary>
    /// <param name="ledger">台帳の項目</param>
    /// <param name="reason">ほかの方言で流さない理由</param>
    private static RowTag OnlyMySqlTag(string ledger, string reason) =>
        AllDialects
            .Where(d => d != DialectNames.MySql)
            .Aggregate(RowTag.Ledger(ledger), (tag, dialect) => tag.Except(dialect, reason));

    // ---- 別の DB の子の表 ----

    /// <summary>別の DB の子・親の行が使う DB</summary>
    private const string OtherParentMySqlDatabase = "quicker_other_parent";

    /// <summary>
    /// 足す表と親の表を DB の名前で修飾するかの 4 通りと、修飾の無い親なら、別の DB に親と同じ名前の表が在るかの 2 通り。修飾の無い親は、子の表の DB に依らず
    /// 接続先の DB の表を指す（MySQL は修飾の無い親を子の表の DB から探す）
    /// </summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> OtherDatabaseParentRows() =>
        from child in new[] { true, false }
        from parent in new[] { true, false }
        from twin in new[] { true, false }
        // 親を修飾する行は、親の表も同じ同期で作る（計画は、選んでいない表への外部キーを外す）
        where !(twin && parent)
        select OtherDatabaseParentRow(child, parent, twin);

    /// <summary>別の DB の子・親の行 1 本</summary>
    /// <param name="childQualified">足す子の表を別の DB の名前で修飾するか</param>
    /// <param name="parentQualified">親の表を別の DB の名前で修飾するか</param>
    /// <param name="twin">別の DB に、親と同じ名前の表が在るか</param>
    private static ScenarioRow<SyncPlanExpectationInput> OtherDatabaseParentRow(
        bool childQualified,
        bool parentQualified,
        bool twin
    )
    {
        const string other = OtherParentMySqlDatabase;
        var child = childQualified ? $"{other}.od_c" : "od_c";
        var parent = parentQualified ? $"{other}.od_p" : "od_p";
        var shape =
            $"{(childQualified ? "other" : "own")}-child-{(parentQualified ? "other" : "own")}-parent{(twin ? "-twin" : "")}";

        return Row(
                $"realdb-mysql-other-database-{shape}",
                $"[Integration] MySQL 同期: 足す表 {(childQualified ? "（別の DB）" : "（接続先の DB）")}の外部キーが、図の書いた DB の親を指す（別の DB に同じ名前の表が{(twin ? "在る" : "無い")}）",
                DialectNames.MySql
            )
            .TargetFromLive(s =>
            {
                if (parentQualified)
                {
                    s.Table(parent, S.Pk("id", "int"));
                }

                s.Table(child, S.Pk("id", "int"), S.NotNull("pid", "int"));
                s.Fk(parent, child, "fk_od", ("id", "pid"));
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.UnimportedDatabase(other)
                    .AdminSetup(
                        $"DROP DATABASE IF EXISTS `{other}`;CREATE DATABASE `{other}`;"
                            + $"GRANT ALL PRIVILEGES ON `{other}`.* TO 'mysql'@'%';"
                            + (
                                twin
                                    ? $"CREATE TABLE `{other}`.`od_p` (`id` int NOT NULL, PRIMARY KEY (`id`));"
                                    : string.Empty
                            )
                    )
                    .LiveSql("CREATE TABLE `od_p` (`id` int NOT NULL, PRIMARY KEY (`id`));")
                    .AdminQuery(
                        "references",
                        "SELECT CONCAT(CASE WHEN TABLE_SCHEMA = DATABASE() THEN 'app' ELSE TABLE_SCHEMA END, '.', TABLE_NAME, ' -> ', "
                            + "CASE WHEN REFERENCED_TABLE_SCHEMA = DATABASE() THEN 'app' ELSE REFERENCED_TABLE_SCHEMA END, '.', "
                            + "REFERENCED_TABLE_NAME) FROM information_schema.KEY_COLUMN_USAGE WHERE CONSTRAINT_NAME = 'fk_od'"
                    )
                    .AdminTeardown(
                        // 2 つの DB の間の外部キーが残ると、参照される側の DB・表を消せない
                        $"DROP TABLE IF EXISTS `od_c`;DROP DATABASE IF EXISTS `{other}`;REVOKE ALL PRIVILEGES ON `{other}`.* FROM 'mysql'@'%';"
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Probe("references")
                            .Exact(
                                $"{(childQualified ? other : "app")}.od_c -> {(parentQualified ? other : "app")}.od_p"
                            );
                    })
            )
            .Tagged(
                OnlyMySqlTag(
                    "m7-ub7",
                    "修飾の無い親を子の表の側から探すのは MySQL だけ（ほかの方言は接続のスキーマから探す。SQLite は修飾した表を持てない）"
                )
            );
    }
}
