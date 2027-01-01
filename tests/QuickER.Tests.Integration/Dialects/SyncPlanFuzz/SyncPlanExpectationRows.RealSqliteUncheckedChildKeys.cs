using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 実 DB の段：同期の前から外部キーの検査が断られる子の表が、別の外部キーの参照先のキーをこの同期で失うときの答え（SQLite）
/// </summary>
/// <remarks>
/// <para>
/// 子の表 uc_child は、検査を断らせる外部キー（bad → uc_bad）のほかに、検査できる外部キーを 2 本持つ（u → uc_unique.code の一意制約・
/// p → uc_key.id の主キー）。同期の前から検査が断られる子の表は、行の違反を同期の後に比べられないので、実行器は参照先に使えるキーの
/// 無い外部キーが増えたかだけを比べ、増えたら巻き戻す。
/// </para>
/// <para>
/// 因子は、検査が断られる理由（DB の外の照合順序・親の列が一意でない）× 変更（対照の列の追加・一意制約の削除・主キーの変更・候補キーでない
/// 列への外部キーの追加）× 子の行（有り・無し）。<see cref="RealSqliteUncheckedChildKeyFormRows"/> は、参照先のキーの形ごとの答え。同期の後に、照合順序を登録したアプリの接続で、親の行の削除と子の行の追加を流す。
/// 対照の行は、その 2 つの文が同期の前から通ること（親の列が一意でない理由では、子の行の追加は同期の前から断られること）を示す。
/// </para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > RealSqliteUncheckedChildLosesOtherKeyRows()
    {
        const string tablesSql =
            "CREATE TABLE \"uc_other\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_uc_other\" PRIMARY KEY (\"id\"));"
            + "CREATE TABLE \"uc_unique\" (\"id\" INTEGER NOT NULL, \"code\" INTEGER NULL, CONSTRAINT \"PK_uc_unique\" PRIMARY KEY (\"id\"), "
            + "CONSTRAINT \"UQ_uc_unique_code\" UNIQUE (\"code\"));"
            + "CREATE TABLE \"uc_key\" (\"id\" INTEGER NOT NULL, \"alt\" INTEGER NOT NULL, CONSTRAINT \"PK_uc_key\" PRIMARY KEY (\"id\"));"
            + "CREATE TABLE \"uc_plain\" (\"id\" INTEGER NOT NULL, \"label\" INTEGER NULL, CONSTRAINT \"PK_uc_plain\" PRIMARY KEY (\"id\"));"
            + "INSERT INTO \"uc_unique\" VALUES (1, 10), (2, 20);"
            + "INSERT INTO \"uc_key\" VALUES (1, 10), (2, 20);"
            + "INSERT INTO \"uc_plain\" VALUES (1, 10), (2, 20);";
        const string childSql =
            "CREATE TABLE \"uc_child\" (\"id\" INTEGER NOT NULL, \"bad\" TEXT NULL, \"u\" INTEGER NULL, \"p\" INTEGER NULL, \"q\" INTEGER NULL, "
            + "CONSTRAINT \"PK_uc_child\" PRIMARY KEY (\"id\"), "
            + "CONSTRAINT \"FK_uc_child_bad\" FOREIGN KEY (\"bad\") REFERENCES \"uc_bad\" (\"code\"), "
            + "CONSTRAINT \"FK_uc_child_unique\" FOREIGN KEY (\"u\") REFERENCES \"uc_unique\" (\"code\"), "
            + "CONSTRAINT \"FK_uc_child_key\" FOREIGN KEY (\"p\") REFERENCES \"uc_key\" (\"id\"));";
        const string mismatch = "error SqliteException: SQLite Error 1: 'foreign key mismatch*";

        (string Id, string Description, string BadSql, bool AppInserts)[] reasons =
        [
            (
                "external-collation",
                "親のキーが DB の外の照合順序を使う",
                "CREATE TABLE \"uc_bad\" (\"code\" TEXT COLLATE "
                    + SqliteSyncPlanFuzzDialect.TestCollation
                    + " NOT NULL, CONSTRAINT \"PK_uc_bad\" PRIMARY KEY (\"code\"));"
                    + "INSERT INTO \"uc_bad\" VALUES ('a');",
                true
            ),
            (
                "parent-not-unique",
                "親の列が一意でない",
                "CREATE TABLE \"uc_bad\" (\"id\" INTEGER NOT NULL, \"code\" TEXT NULL, CONSTRAINT \"PK_uc_bad\" PRIMARY KEY (\"id\"));"
                    + "INSERT INTO \"uc_bad\" VALUES (1, 'a');",
                false
            ),
        ];

        (
            string Id,
            string Description,
            string Parent,
            SchemaDiffKind Kind,
            Action<ExpectationSchema> Edit,
            string? Warning,
            string? LostKey
        )[] changes =
        [
            (
                "unrelated-add-column",
                "無関係な表へ列を足す",
                "uc_unique",
                SchemaDiffKind.AddColumn,
                s => s["uc_other"].Columns.Add(ExpectationSchema.Nullable("memo", "TEXT")),
                null,
                null
            ),
            (
                "drop-unique",
                "別の外部キーが参照する一意制約を外す",
                "uc_unique",
                SchemaDiffKind.DropUniqueConstraint,
                s => s["uc_unique"].UniqueConstraints.Clear(),
                null,
                "uc_child (u) -> uc_unique (code)"
            ),
            (
                "move-primary-key",
                "別の外部キーが参照する主キーを別の列へ移す",
                "uc_key",
                SchemaDiffKind.AlterPrimaryKey,
                s =>
                {
                    s.Col("uc_key", "id").IsPrimaryKey = false;
                    s.Col("uc_key", "alt").IsPrimaryKey = true;
                },
                null,
                "uc_child (p) -> uc_key (id)"
            ),
            (
                "add-fk-to-plain-column",
                "主キーでも一意でもない列への外部キーを足す",
                "uc_plain",
                SchemaDiffKind.AddForeignKey,
                s => s.Fk("uc_plain", "uc_child", "fk_uc_child_plain", ("label", "q")),
                null,
                "uc_child (q) -> uc_plain (label)"
            ),
        ];

        foreach (var reason in reasons)
        {
            foreach (var change in changes)
            {
                foreach (var hasRow in new[] { true, false })
                {
                    yield return Row(
                            $"realdb-unchecked-child-{reason.Id}-{change.Id}-{(hasRow ? "with-row" : "without-row")}",
                            $"[Integration] SQLite 同期: {reason.Description}ために前から検査できない子の表（行{(hasRow ? "あり" : "なし")}）があり、{change.Description}",
                            DialectNames.Sqlite
                        )
                        .TargetFromLive(change.Edit)
                        .Select(items => RealScenarios.SelectKinds(items, change.Kind))
                        .OnRealDatabase(r =>
                            r.LiveSql(tablesSql)
                                .RawSetup(
                                    "PRAGMA foreign_keys = OFF;"
                                        + reason.BadSql
                                        + childSql
                                        + (
                                            hasRow
                                                ? "INSERT INTO \"uc_child\" VALUES (1, 'a', 10, 1, 10);"
                                                : string.Empty
                                        )
                                        + "PRAGMA foreign_keys = ON;"
                                )
                                .Query(
                                    "app-delete",
                                    $"DELETE FROM \"{change.Parent}\" WHERE \"id\" = 2 RETURNING 'deleted' AS c;"
                                )
                                .Query(
                                    "app-insert",
                                    "INSERT INTO \"uc_child\" VALUES (9, 'a', 10, 1, 10) RETURNING 'inserted' AS c;"
                                )
                                .Expect(e =>
                                {
                                    if (change.LostKey is null)
                                    {
                                        e.Outcome.Exact("committed");
                                    }
                                    else
                                    {
                                        e.Outcome.Exact($"failed: *{change.LostKey}");
                                        e.Unchanged();
                                    }

                                    e.Probe("app-delete").Exact("deleted");
                                    e.Probe("app-insert")
                                        .Exact(reason.AppInserts ? "inserted" : mismatch);

                                    if (change.Warning is not null)
                                    {
                                        e.Warnings.Contains(change.Warning);
                                    }
                                })
                        )
                        .Tagged(SqliteExistingProblemLedger());
                }
            }
        }
    }

    /// <summary>
    /// 実 DB の段：前から検査が断られる子の表の、別の外部キーの参照先のキーの形ごとの答え（SQLite。子の行は無い）
    /// </summary>
    /// <remarks>
    /// 検査が断られる理由は、親のキーが DB の外の照合順序を使う形に固定する。使えるキーが残る形（rowid の別名・同じ列の主キー・明示の一意の索引・
    /// 並びの違う複合のキー・外部キーか子の表も消す同期）は通り、残らない形（複合・自己参照・部分索引だけ・照合順序が列と違う索引だけ）は
    /// 巻き戻す。
    /// </remarks>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > RealSqliteUncheckedChildKeyFormRows()
    {
        const string badSql =
            "CREATE TABLE \"uf_bad\" (\"code\" TEXT COLLATE "
            + SqliteSyncPlanFuzzDialect.TestCollation
            + " NOT NULL, CONSTRAINT \"PK_uf_bad\" PRIMARY KEY (\"code\"));";
        const string badKey =
            "CONSTRAINT \"FK_uf_child_bad\" FOREIGN KEY (\"bad\") REFERENCES \"uf_bad\" (\"code\")";

        static string Child(string foreignKey) =>
            "CREATE TABLE \"uf_child\" (\"id\" INTEGER NOT NULL, \"bad\" TEXT NULL, \"a\" INTEGER NULL, \"b\" INTEGER NULL, \"t\" TEXT NULL, "
            + $"CONSTRAINT \"PK_uf_child\" PRIMARY KEY (\"id\"), {badKey}, CONSTRAINT \"FK_uf_child\" {foreignKey});";

        const string AddToCollatedKey = "add-fk-to-primary-key-with-other-collation";
        const string ParentTableDropped = "parent-table-dropped-without-foreign-key";
        const string single = "FOREIGN KEY (\"a\") REFERENCES \"uf_parent\" (\"x\")";

        void DropUnique(ExpectationSchema s) => s["uf_parent"].UniqueConstraints.Clear();

        // 親の表の作り直しを起こす、外部キーに関わらない変更
        void Rebuild(ExpectationSchema s) => s.Col("uf_parent", "v").DataType = "REAL";

        void DropForeignKey(ExpectationSchema s) =>
            s.Relationships.RemoveAll(r => r.SourceEntityId == s["uf_parent"].Id);

        (
            string Id,
            string Description,
            string Sql,
            Action<ExpectationSchema> Edit,
            SchemaDiffKind[] Kinds,
            string? LostKey
        )[] forms =
        [
            (
                "rowid-alias-parent-rebuild",
                "親のキーが整数の主キー（rowid の別名）で、親の表を作り直す",
                "CREATE TABLE \"uf_parent\" (\"x\" INTEGER NOT NULL PRIMARY KEY, \"v\" INTEGER NULL);"
                    + Child(single),
                Rebuild,
                [SchemaDiffKind.AlterColumn],
                null
            ),
            (
                "explicit-index-parent-rebuild",
                "親のキーが明示の一意の索引で、親の表を作り直す",
                "CREATE TABLE \"uf_parent\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"x\" INTEGER NULL, \"v\" INTEGER NULL);"
                    + "CREATE UNIQUE INDEX \"ux_uf_parent_x\" ON \"uf_parent\" (\"x\");"
                    + Child(single),
                Rebuild,
                [SchemaDiffKind.AlterColumn],
                null
            ),
            (
                "implicit-reference-parent-rebuild",
                "親の列を書かない外部キーの、親の表を作り直す",
                "CREATE TABLE \"uf_parent\" (\"x\" INTEGER NOT NULL PRIMARY KEY, \"v\" INTEGER NULL);"
                    + Child("FOREIGN KEY (\"a\") REFERENCES \"uf_parent\""),
                Rebuild,
                [SchemaDiffKind.AlterColumn],
                null
            ),
            (
                "composite-other-order-parent-rebuild",
                "親のキーが並びの違う複合の一意制約で、親の表を作り直す",
                "CREATE TABLE \"uf_parent\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"x\" INTEGER NULL, \"y\" INTEGER NULL, \"v\" INTEGER NULL, "
                    + "CONSTRAINT \"UQ_uf_parent\" UNIQUE (\"y\", \"x\"));"
                    + Child("FOREIGN KEY (\"a\", \"b\") REFERENCES \"uf_parent\" (\"x\", \"y\")"),
                Rebuild,
                [SchemaDiffKind.AlterColumn],
                null
            ),
            (
                "composite-drop-unique",
                "親のキーの複合の一意制約を外す",
                "CREATE TABLE \"uf_parent\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"x\" INTEGER NULL, \"y\" INTEGER NULL, "
                    + "CONSTRAINT \"UQ_uf_parent\" UNIQUE (\"x\", \"y\"));"
                    + Child("FOREIGN KEY (\"a\", \"b\") REFERENCES \"uf_parent\" (\"x\", \"y\")"),
                DropUnique,
                [SchemaDiffKind.DropUniqueConstraint],
                "uf_child (a, b) -> uf_parent (x, y)"
            ),
            (
                "same-column-primary-key-drop-unique",
                "同じ列に主キーが残る一意制約を外す",
                "CREATE TABLE \"uf_parent\" (\"x\" INTEGER NOT NULL PRIMARY KEY, \"v\" INTEGER NULL, CONSTRAINT \"UQ_uf_parent\" UNIQUE (\"x\"));"
                    + Child(single),
                DropUnique,
                [SchemaDiffKind.DropUniqueConstraint],
                null
            ),
            (
                "partial-index-left-drop-unique",
                "同じ列に部分索引だけが残る一意制約を外す",
                "CREATE TABLE \"uf_parent\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"x\" INTEGER NULL, CONSTRAINT \"UQ_uf_parent\" UNIQUE (\"x\"));"
                    + "CREATE UNIQUE INDEX \"ux_uf_parent_x\" ON \"uf_parent\" (\"x\") WHERE \"x\" > 0;"
                    + Child(single),
                DropUnique,
                [SchemaDiffKind.DropUniqueConstraint],
                "uf_child (a) -> uf_parent (x)"
            ),
            (
                "plain-index-left-drop-unique",
                "同じ列に一意でない索引だけが残る一意制約を外す",
                "CREATE TABLE \"uf_parent\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"x\" INTEGER NULL, CONSTRAINT \"UQ_uf_parent\" UNIQUE (\"x\"));"
                    + "CREATE INDEX \"ix_uf_parent_x\" ON \"uf_parent\" (\"x\");"
                    + Child(single),
                DropUnique,
                [SchemaDiffKind.DropUniqueConstraint],
                "uf_child (a) -> uf_parent (x)"
            ),
            (
                "narrower-index-left-composite-drop-unique",
                "参照する列の 1 つだけの一意の索引が残る、複合の一意制約を外す",
                "CREATE TABLE \"uf_parent\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"x\" INTEGER NULL, \"y\" INTEGER NULL, "
                    + "CONSTRAINT \"UQ_uf_parent\" UNIQUE (\"x\", \"y\"));"
                    + "CREATE UNIQUE INDEX \"ux_uf_parent_x\" ON \"uf_parent\" (\"x\");"
                    + Child("FOREIGN KEY (\"a\", \"b\") REFERENCES \"uf_parent\" (\"x\", \"y\")"),
                DropUnique,
                [SchemaDiffKind.DropUniqueConstraint],
                "uf_child (a, b) -> uf_parent (x, y)"
            ),
            (
                "implicit-reference-composite-primary-key-change",
                "親の列を書かない複合の外部キーの、親の主キーの列を減らす",
                "CREATE TABLE \"uf_parent\" (\"x\" INTEGER NOT NULL, \"y\" INTEGER NOT NULL, \"v\" INTEGER NULL, "
                    + "CONSTRAINT \"PK_uf_parent\" PRIMARY KEY (\"x\", \"y\"));"
                    + Child("FOREIGN KEY (\"a\", \"b\") REFERENCES \"uf_parent\""),
                s => s.Col("uf_parent", "y").IsPrimaryKey = false,
                [SchemaDiffKind.AlterPrimaryKey],
                "uf_child (a, b) -> uf_parent"
            ),
            // 前から使えるキーの無い外部キーは、作り直しで列の組の並びが変わっても、新しく増えたとみなさない
            (
                "composite-without-key-altered-in-other-order",
                "一意制約に書いた照合順序のせいで前から使えない複合の外部キーを、列の組の並びを変えて作り直す",
                "CREATE TABLE \"uf_parent\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"x\" INTEGER NULL, \"y\" TEXT NULL, "
                    + "CONSTRAINT \"UQ_uf_parent\" UNIQUE (\"y\" COLLATE NOCASE, \"x\"));"
                    + Child("FOREIGN KEY (\"a\", \"t\") REFERENCES \"uf_parent\" (\"x\", \"y\")"),
                s =>
                {
                    var foreignKey = s.Relationships.Single(r =>
                        r.SourceEntityId == s["uf_parent"].Id
                    );
                    foreignKey.ColumnPairs.Reverse();
                    foreignKey.OnDelete = ForeignKeyReferentialAction.Cascade;
                },
                [SchemaDiffKind.AlterForeignKey],
                null
            ),
            // 作り直しは DB の今の列の綴りを保つので、図の綴りの大文字小文字が違っても、列の組の並びは変わらない
            (
                "composite-without-key-respelled-columns",
                "前から使えるキーの無い複合の外部キーを、図の列の綴りの大文字小文字だけを変えて作り直す",
                "CREATE TABLE \"uf_parent\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"x\" INTEGER NULL, \"y\" TEXT NULL, "
                    + "CONSTRAINT \"UQ_uf_parent\" UNIQUE (\"y\" COLLATE NOCASE, \"x\"));"
                    + "CREATE TABLE \"uf_child\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"bad\" TEXT NULL, \"a\" INTEGER NULL, \"T\" TEXT NULL, "
                    + $"{badKey}, CONSTRAINT \"FK_uf_child\" FOREIGN KEY (\"a\", \"T\") REFERENCES \"uf_parent\" (\"x\", \"y\"));",
                s =>
                {
                    s.Col("uf_child", "T").Name = "t";
                    s.Relationships.Single(r => r.SourceEntityId == s["uf_parent"].Id).OnDelete =
                        ForeignKeyReferentialAction.Cascade;
                },
                [SchemaDiffKind.AlterForeignKey],
                null
            ),
            // 計画が子の表を作り直して外部キーも外すので、参照先の無い外部キーは残らない
            (
                ParentTableDropped,
                "親の表を消し、それを参照する外部キーの削除は選ばない",
                "CREATE TABLE \"uf_parent\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"x\" INTEGER NULL, CONSTRAINT \"UQ_uf_parent\" UNIQUE (\"x\"));"
                    + Child(single),
                s =>
                {
                    DropForeignKey(s);
                    s.Entities.Remove(s["uf_parent"]);
                },
                [SchemaDiffKind.DropTable],
                null
            ),
            (
                AddToCollatedKey,
                "主キーに書いた照合順序が列の既定と違う列への外部キーを足す",
                "CREATE TABLE \"uf_parent\" (\"id\" INTEGER NOT NULL UNIQUE, \"x\" TEXT NOT NULL, "
                    + "CONSTRAINT \"PK_uf_parent\" PRIMARY KEY (\"x\" COLLATE NOCASE));"
                    + Child("FOREIGN KEY (\"a\") REFERENCES \"uf_parent\" (\"id\")"),
                s => s.Fk("uf_parent", "uf_child", "fk_uf_new", ("x", "t")),
                [SchemaDiffKind.AddForeignKey],
                "uf_child (t) -> uf_parent (x)"
            ),
            (
                "index-collation-left-parent-rebuild",
                "親のキーの索引が照合順序を書いていて、列の照合順序が親の表の作り直しで落ちる",
                "CREATE TABLE \"uf_parent\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"x\" TEXT COLLATE NOCASE NULL, \"v\" INTEGER NULL);"
                    + "CREATE UNIQUE INDEX \"ux_uf_parent_x\" ON \"uf_parent\" (\"x\" COLLATE NOCASE);"
                    + Child("FOREIGN KEY (\"t\") REFERENCES \"uf_parent\" (\"x\")"),
                Rebuild,
                [SchemaDiffKind.AlterColumn],
                "uf_child (t) -> uf_parent (x)"
            ),
            (
                "self-reference-drop-unique",
                "自分の表の一意制約を参照する外部キーの、その一意制約を外す",
                "CREATE TABLE \"uf_child\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"bad\" TEXT NULL, \"a\" INTEGER NULL, \"x\" INTEGER NULL, "
                    + $"CONSTRAINT \"UQ_uf_child\" UNIQUE (\"x\"), {badKey}, "
                    + "CONSTRAINT \"FK_uf_child\" FOREIGN KEY (\"a\") REFERENCES \"uf_child\" (\"x\"));",
                s => s["uf_child"].UniqueConstraints.Clear(),
                [SchemaDiffKind.DropUniqueConstraint],
                "uf_child (a) -> uf_child (x)"
            ),
            (
                "foreign-key-dropped-too",
                "一意制約と一緒に、それを参照する外部キーも外す",
                "CREATE TABLE \"uf_parent\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"x\" INTEGER NULL, CONSTRAINT \"UQ_uf_parent\" UNIQUE (\"x\"));"
                    + Child(single),
                s =>
                {
                    DropUnique(s);
                    DropForeignKey(s);
                },
                [SchemaDiffKind.DropUniqueConstraint, SchemaDiffKind.DropForeignKey],
                null
            ),
            (
                "child-table-dropped-too",
                "一意制約と一緒に、子の表も消す",
                "CREATE TABLE \"uf_parent\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"x\" INTEGER NULL, CONSTRAINT \"UQ_uf_parent\" UNIQUE (\"x\"));"
                    + Child(single),
                s =>
                {
                    DropUnique(s);
                    var child = s["uf_child"];
                    s.Relationships.RemoveAll(r => r.TargetEntityId == child.Id);
                    s.Entities.Remove(child);
                },
                [
                    SchemaDiffKind.DropUniqueConstraint,
                    SchemaDiffKind.DropForeignKey,
                    SchemaDiffKind.DropTable,
                ],
                null
            ),
        ];

        foreach (var form in forms)
        {
            yield return Row(
                    $"realdb-unchecked-child-key-form-{form.Id}",
                    $"[Integration] SQLite 同期: 前から検査できない子の表があり、{form.Description}",
                    DialectNames.Sqlite
                )
                .TargetFromLive(form.Edit)
                .Select(items => RealScenarios.SelectKinds(items, form.Kinds))
                .OnRealDatabase(r =>
                {
                    if (form.Id == AddToCollatedKey)
                    {
                        r.ExpectsUnwarnedFailure(
                            "モデルの外の物：主キーに書いた照合順序は図に入らず、計画はその主キーを使えるキーとみなす"
                        );
                    }

                    r.LiveSql("CREATE TABLE \"uf_other\" (\"id\" INTEGER NOT NULL PRIMARY KEY);")
                        .RawSetup(
                            "PRAGMA foreign_keys = OFF;"
                                + badSql
                                + form.Sql
                                + "PRAGMA foreign_keys = ON;"
                        )
                        .Expect(e =>
                        {
                            if (form.LostKey is null)
                            {
                                e.Outcome.Exact("committed");

                                if (form.Id == ParentTableDropped)
                                {
                                    e.After.Single("fk uf_child *");
                                }
                            }
                            else
                            {
                                e.Outcome.Exact($"failed: *{form.LostKey}");
                                e.Unchanged();
                            }
                        });
                })
                .Tagged(SqliteExistingProblemLedger());
        }
    }
}
