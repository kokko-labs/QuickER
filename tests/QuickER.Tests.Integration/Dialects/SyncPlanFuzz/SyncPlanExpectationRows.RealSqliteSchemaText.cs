using System.Collections.Generic;
using QuickER.Dialects;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 実 DB の段：利用者の DB の定義（<c>sqlite_master</c> の原文）が 1 つの <c>CREATE</c> 文でないとき、製品の取込・計画の写し・
/// 再構築の同期スクリプト・実行器のトリガーの判定のどれもその原文を流さないこと（4 回目の効果測定の 4XS1）と、正規の原文を断らないことを、
/// 軸の積の表で交差させる行
/// </summary>
/// <remarks>
/// <para>
/// 表 F（4XS1）：原文を書き換える物の種類 4（表・索引・トリガー・ビュー）× 後ろに足す文 7（外の新しいファイルへの <c>ATTACH</c>・外の既存の DB への
/// <c>ATTACH</c> と <c>COMMIT</c>・<c>VACUUM INTO</c>・同じ DB の別の表の <c>DROP</c>・<c>INSERT</c>・<c>UPDATE</c>・<c>PRAGMA</c>）と、文を足さずに閉じていないブロックコメントで終える形 1。書き換えは
/// テストの側の生の準備（RawSetup）が <c>PRAGMA writable_schema</c> で、保存された原文の後ろへ文を足す（SQLite は DB を開くとき先頭の 1 文だけを読むので、
/// 書き換えた DB も普通に開ける）。変更はどの行も同じ（表 t の列の型の変更＝作り直しと、列の追加＝計画の段の写しを通す）。
/// </para>
/// <para>
/// 表 G（4XS1 の対照）：正規の原文（普通の DDL で作る）の形 6。文字列リテラル・識別子の引用・コメント（<c>--</c> と <c>/* */</c>）の中のセミコロン・
/// 複数の文を持つトリガーと <c>CASE … END</c>・文字列の中の <c>END;</c>・行コメントで終わる原文。どれも断らず（取込警告なし）、作り直しが流れる。
/// 判定が正規の DB を断ると、普通の利用者の取込が警告だらけになり作り直しが止まるので、断らない側を厚くする。
/// </para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>表 F・G の DB：変える表 t（id・b・note と 1 行）と、同じ DB の別の表 keep_rows（1 行）</summary>
    private const string SchemaTextBaseSql =
        "CREATE TABLE \"t\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"b\" TEXT NULL, \"note\" TEXT NULL);"
        + "INSERT INTO \"t\" (\"id\", \"b\", \"note\") VALUES (1, 'x', 'n');"
        + SchemaTextKeepRowsSql;

    /// <summary>同じ DB の別の表 keep_rows（後ろに足した文が消す・書き換える相手）</summary>
    private const string SchemaTextKeepRowsSql =
        "CREATE TABLE \"keep_rows\" (\"v\" INTEGER NOT NULL PRIMARY KEY, \"note\" TEXT NULL);"
        + "INSERT INTO \"keep_rows\" (\"v\", \"note\") VALUES (1, 'k');";

    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> RealSqliteSchemaTextRows() =>
        [
            .. TrailingStatementRows(),
            .. ConstraintCollationTrailingStatementRows(),
            .. LegitimateStatementRows(),
        ];

    /// <summary>表 F の物の種類（Id の部分・物の名前・取込警告の表・物を作る文。表は <see cref="SchemaTextBaseSql"/> の t そのもの）</summary>
    private static IEnumerable<(
        string Id,
        string Name,
        string Table,
        string Sql
    )> CraftedObjects() =>
        [
            ("table", "t", "t", ""),
            ("index", "t_i", "t", "CREATE INDEX \"t_i\" ON \"t\" (\"note\");"),
            (
                "trigger",
                "t_tr",
                "t",
                "CREATE TRIGGER \"t_tr\" AFTER INSERT ON \"t\" BEGIN SELECT 1; END;"
            ),
            ("view", "t_v", "t_v", "CREATE VIEW \"t_v\" AS SELECT \"id\" FROM \"t\";"),
        ];

    /// <summary>
    /// 表 F の後ろに足す文（Id の部分・文・外のファイルの置き方）。<c>{outside}</c> は行の DB の外のファイルのパス（<see cref="RealStage.OutsideFile"/>）
    /// </summary>
    private static IEnumerable<(
        string Id,
        string Trailing,
        OutsideFileMode? Outside
    )> TrailingStatements() =>
        [
            (
                "attach-new-file",
                "; ATTACH '{outside}' AS z; CREATE TABLE z.p (c TEXT); INSERT INTO z.p VALUES ('payload')",
                OutsideFileMode.Absent
            ),
            (
                "attach-existing-database-and-commit",
                "; ATTACH '{outside}' AS z; CREATE TABLE z.p (c TEXT); INSERT INTO z.p VALUES ('payload'); COMMIT",
                OutsideFileMode.ExistingDatabase
            ),
            ("vacuum-into", "; COMMIT; VACUUM INTO '{outside}'", OutsideFileMode.Absent),
            ("drop-other-table", "; DROP TABLE \"keep_rows\"", null),
            (
                "insert-other-table",
                "; INSERT INTO \"keep_rows\" (\"v\", \"note\") VALUES (99, 'x')",
                null
            ),
            ("update-other-table", "; UPDATE \"keep_rows\" SET \"note\" = 'changed'", null),
            ("pragma", "; PRAGMA user_version = 7", null),
            // 文を足さず、閉じていないブロックコメントで終える（DB は先頭の 1 文として読めるが、再構築のスクリプトでは後ろの文を飲み込む）
            ("open-block-comment", " /* open", null),
        ];

    /// <summary>保存された原文の後ろへ文を足す生の準備（文字列リテラルの引用符は二重にする）</summary>
    private static string CraftSql(string name, string trailing) =>
        "PRAGMA writable_schema = ON; UPDATE sqlite_master SET sql = sql || '"
        + trailing.Replace("'", "''")
        + "' WHERE name = '"
        + name
        + "'; PRAGMA writable_schema = OFF;";

    /// <summary>
    /// 表 F（4XS1）：書き換えた原文は流さない。取込は取込警告で名指しし、表・索引・トリガーの表は作り直しを外して名指しし（列の追加は流す）、
    /// ビューは作り直しを止めない。どの段も外のファイルを作らず・書き換えず、同じ DB の別の表と DB の値（user_version）も変えない
    /// </summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> TrailingStatementRows()
    {
        foreach (var (objectId, name, table, objectSql) in CraftedObjects())
        {
            foreach (var (trailingId, trailing, outside) in TrailingStatements())
            {
                var blocksRebuild = objectId != "view";

                yield return Row(
                        $"realdb-schema-text-{objectId}-{trailingId}-is-not-run",
                        $"[Integration] SQLite 同期: {objectId} の原文の後ろに足した {trailingId} は、取込・計画の写し・同期スクリプト・実行器のどれでも流れない",
                        DialectNames.Sqlite
                    )
                    .TargetFromLive(s =>
                    {
                        s.Col("t", "b").DataType = "INTEGER";
                        s["t"].Columns.Add(S.Nullable("c", "TEXT"));
                    })
                    .Select(RealScenarios.SelectAll)
                    .OnRealDatabase(r =>
                    {
                        r.LiveSql(SchemaTextBaseSql + objectSql)
                            .RawSetup(CraftSql(name, trailing))
                            .Query(
                                "keep-rows",
                                "SELECT \"v\", \"note\" FROM \"keep_rows\" ORDER BY \"v\";"
                            )
                            .Query("user-version", "SELECT user_version FROM pragma_user_version;");

                        if (outside is { } mode)
                        {
                            r.OutsideFile(mode);
                        }

                        r.Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Before.Contains(
                                $"import-warning SchemaStatementNotSingle({table}): {name} {objectId}"
                            );
                            e.After.Contains("col t.c TEXT *");
                            e.Probe("keep-rows").Exact("1 note=k");
                            e.Probe("user-version").Exact("0");

                            // 流さない索引・トリガーは補助オブジェクト（再構築のスクリプトが作り直す原文）に入らない
                            e.Before.Absent($"aux * * {name}");

                            if (blocksRebuild)
                            {
                                e.Warnings.Contains(
                                    "TableRebuildLosesImportDiscardedContent(t): *"
                                );
                                e.Excluded.Exact("AlterColumn t.b");
                                e.After.Contains("col t.b TEXT *");
                            }
                            else
                            {
                                e.Warnings.Absent("TableRebuildLosesImportDiscardedContent*");
                                e.Excluded.Empty();
                                e.After.Contains("col t.b INTEGER *");
                            }
                        });
                    })
                    .Tagged(SchemaTextLedger());
            }
        }
    }

    /// <summary>
    /// 表の一意制約に DB の外の照合順序を直に書いた表 w の原文も流さない。取込は、その制約がほかの表の作り直しを止めるかを原文の表で試すが、
    /// 書き換えた原文は試さずに止める物とみなす（表 t の作り直しを外して制約を名指しし、列の追加は流す）
    /// </summary>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > ConstraintCollationTrailingStatementRows()
    {
        foreach (var (trailingId, trailing, outside) in TrailingStatements())
        {
            // 外のファイルへ書く文だけ（文の種類で分岐しないことは表 F が照らす）
            if (outside is not { } mode)
            {
                continue;
            }

            yield return Row(
                    $"realdb-schema-text-constraint-collation-{trailingId}-is-not-run",
                    $"[Integration] SQLite 同期: DB の外の照合順序を一意制約に書いた表の原文の後ろに足した {trailingId} は、制約を試す取込でも流れない",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s.Col("t", "b").DataType = "INTEGER";
                    s["t"].Columns.Add(S.Nullable("c", "TEXT"));
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(SchemaTextBaseSql)
                        .RawSetup(
                            "CREATE TABLE \"w\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"word\" TEXT NULL, UNIQUE (\"word\" COLLATE "
                                + SqliteSyncPlanFuzzDialect.TestCollation
                                + "));"
                                + CraftSql("w", trailing)
                        )
                        .OutsideFile(mode)
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Before.Contains(
                                "import-warning SchemaStatementNotSingle(w): w table"
                            );
                            e.Warnings.Contains(
                                "TableRebuildBlockedByExternalDefinition(t): UNIQUE (word) ON w COLLATE "
                                    + SqliteSyncPlanFuzzDialect.TestCollation
                            );
                            e.Excluded.Exact("AlterColumn t.b");
                            e.After.Contains("col t.b TEXT *", "col t.c TEXT *");
                        })
                )
                .Tagged(ConstraintCollationLedger());
        }
    }

    /// <summary>
    /// 表 G（4XS1 の対照）：正規の原文は、セミコロン・コメント・END の語を含んでも断らず（取込警告なし）、表 t の作り直しが流れ、
    /// 索引・トリガーは作り直した表に原文で作り直される
    /// </summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> LegitimateStatementRows()
    {
        (string Id, string TableSql, string ObjectSql, string? Aux)[] shapes =
        [
            (
                "table-literal-quoted-identifier-and-comments-with-semicolons",
                "CREATE TABLE \"t\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"b\" TEXT NULL /* a;b */ CHECK (\"b\" <> ';'), "
                    + "\"note\" TEXT NULL -- c;d\n, \"e;f\" TEXT NULL);"
                    + "INSERT INTO \"t\" (\"id\", \"b\", \"note\") VALUES (1, 'x', 'n');",
                "",
                null
            ),
            (
                "partial-index-literal-and-block-comment-with-semicolons",
                "",
                "CREATE INDEX \"t_i\" ON \"t\" (\"note\") WHERE \"note\" <> ';' /* x;y */;",
                "aux t Index t_i"
            ),
            (
                "index-ending-with-line-comment",
                "",
                "CREATE INDEX \"t_i\" ON \"t\" (\"note\") -- tail;\n;",
                "aux t Index t_i"
            ),
            (
                "trigger-with-statements-case-end-and-end-in-literal",
                "",
                "CREATE TRIGGER \"t_tr\" AFTER INSERT ON \"t\" BEGIN "
                    + "INSERT INTO \"keep_rows\" (\"v\", \"note\") VALUES (NEW.\"id\" + 100, 'END;'); "
                    + "UPDATE \"keep_rows\" SET \"note\" = CASE WHEN \"v\" > 0 THEN 'k' ELSE 'END' END WHERE \"v\" = -1; END;",
                "aux t Trigger t_tr"
            ),
            (
                "trigger-ending-with-comment-inside-body",
                "",
                "CREATE TRIGGER \"t_tr\" AFTER INSERT ON \"t\" BEGIN SELECT ';' /* ; */; -- END;\nEND;",
                "aux t Trigger t_tr"
            ),
            // 本文で引用していない識別子 end の直後のセミコロン：sqlite3_complete は END をトリガーの終わりとみなすのが
            // セミコロンの直後に来たときだけなので、文の途中の end では終わらない（断らない）
            (
                "trigger-with-unquoted-end-identifier",
                "",
                "CREATE TRIGGER \"t_tr\" AFTER INSERT ON \"t\" BEGIN SELECT 1 AS end; SELECT \"note\" AS end FROM \"keep_rows\"; END;",
                "aux t Trigger t_tr"
            ),
            (
                "view-literal-and-ending-with-line-comment",
                "",
                "CREATE VIEW \"t_v\" AS SELECT \"id\", ';' AS \"s\" FROM \"t\" -- tail;\n;",
                null
            ),
        ];

        foreach (var (shapeId, tableSql, objectSql, aux) in shapes)
        {
            var baseSql =
                tableSql.Length > 0 ? tableSql + SchemaTextKeepRowsSql : SchemaTextBaseSql;

            yield return Row(
                    $"realdb-schema-text-legitimate-{shapeId}-is-run",
                    $"[Integration] SQLite 同期: 正規の原文（{shapeId}）は断らず、表の作り直しが流れる",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s.Col("t", "b").DataType = "INTEGER";
                    s["t"].Columns.Add(S.Nullable("c", "TEXT"));
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(baseSql + objectSql)
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Before.Absent("import-warning SchemaStatementNotSingle*");
                            e.Warnings.Absent("TableRebuildLosesImportDiscardedContent*");
                            e.Excluded.Empty();
                            e.After.Contains("col t.b INTEGER *", "col t.c TEXT *");

                            if (aux is not null)
                            {
                                e.Before.Contains(aux);
                                e.After.Contains(aux);
                            }
                        })
                )
                .Tagged(SchemaTextLedger());
        }
    }

    /// <summary>4 回目の効果測定の SQLite の取込と同期の原文の指摘（4XS1）を直した行の台帳の札（SQLite だけ）</summary>
    private static RowTag SchemaTextLedger() =>
        RowTag
            .Ledger("4xs1")
            .Except(DialectNames.SqlServer, SchemaTextOnly)
            .Except(DialectNames.PostgreSql, SchemaTextOnly)
            .Except(DialectNames.MySql, SchemaTextOnly)
            .Except(DialectNames.Oracle, SchemaTextOnly);

    private const string SchemaTextOnly =
        "SQLite の sqlite_master の原文（writable_schema で書き換える）だけ。ほかの方言は定義を文として持ち帰らない";
}
