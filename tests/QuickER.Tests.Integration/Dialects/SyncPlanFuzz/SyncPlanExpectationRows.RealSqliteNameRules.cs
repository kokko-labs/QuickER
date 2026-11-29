using System.Collections.Generic;
using QuickER.Dialects;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 実 DB の段：SQLite の計画の段の判定が名前を SQLite の照合（ASCII だけ大文字小文字を畳む）で引くこと（4 回目の効果測定の 4XS3）と、
/// 取り込まなかった大文字小文字だけ違う双子の表の、作り直しを止める物を取り込んだ双子と取り違えないこと（4XS4）
/// </summary>
/// <remarks>
/// <para>
/// 4XS3：.NET の OrdinalIgnoreCase は ASCII の外の大文字小文字も畳む（<c>Ä</c> と <c>ä</c>）。SQLite は別の名前とみなすので、壊れる索引の
/// 名前を並べる重なりの除きが同じに数えると、壊れる 2 つの索引を 1 つにまとめる。表ごとのトリガーの基準・同期の前に作れた索引の名前・
/// 使える照合順序の名前の集合も同じ比較器に寄せたが、製品の流れでは答えが変わらない（基準は同期の前後で同じに共有され、作れなかった
/// 索引の表は作り直しを止める物の除外が先に外し、使える照合順序の名前はどれも ASCII で、OrdinalIgnoreCase は ASCII の外の文字を ASCII の
/// 文字へ畳まない）。
/// </para>
/// <para>
/// 4XS4：SQLite は ASCII の大文字小文字だけ違う表を作れない（同じ名前）が、ASCII の外の大文字小文字だけ違う表（<c>tw_Ä</c> と
/// <c>tw_ä</c>）は別の表として持てる。取込は SchemaNames の規則で同じ名前とみなし、名前の BINARY の順の後着（<c>tw_ä</c>）を捨てて
/// 先着（<c>tw_Ä</c>）を取り込む。捨てた表の索引の物を綴りのまま渡すと、計画は SchemaNames の規則で取り込んだ双子の物とみなす。
/// </para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> RealSqliteNameRuleRows() =>
        [
            // 4XS3：ASCII の外の大文字小文字だけ違う名前の 2 つの索引が同じ列の削除で壊れるなら、両方を名指しする
            Row(
                    "realdb-index-names-differing-only-in-non-ascii-case-are-both-named",
                    "[Integration] SQLite 同期: ASCII の外の大文字小文字だけ違う名前の 2 つの索引（ix_Ä・ix_ä）が読む列の削除は、外して両方の索引を"
                        + "名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["ix_tw"].Columns.RemoveAll(c => c.Name == "a"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"ix_tw\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"a\" TEXT NULL, \"b\" TEXT NULL);"
                                + "INSERT INTO \"ix_tw\" (\"id\", \"a\", \"b\") VALUES (1, 'x', 'y');"
                                + "CREATE INDEX \"ix_Ä\" ON \"ix_tw\" (\"a\");"
                                + "CREATE INDEX \"ix_ä\" ON \"ix_tw\" (\"b\", \"a\");"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single("TableChangeBreaksDependentIndex(ix_tw): ix_Ä, ix_ä");
                            e.Excluded.Exact("DropColumn ix_tw.a");
                            e.Unchanged();
                        })
                )
                .Tagged(SqliteJudgementLedger("4xs3")),
            // 4XS4：取り込まなかった双子の表の、DB の外の関数の索引（局所）は、取り込んだ双子の作り直しを止めない
            Row(
                    "realdb-external-function-index-on-discarded-case-twin-does-not-block-imported-twin",
                    "[Integration] SQLite 同期: ASCII の外の大文字小文字だけ違う 2 つの表の取り込まなかった方（tw_ä）の DB の外の関数の索引は、"
                        + "取り込んだ方（tw_Ä）の作り直しを止めない（名指しせずにコミットする）",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("tw_Ä", "extra").DataType = "INTEGER")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(CaseTwinTablesSql)
                        .RawSetup(
                            "CREATE INDEX \"xi_tw_note\" ON \"tw_ä\" ("
                                + SqliteSyncPlanFuzzDialect.TestFunction
                                + "(\"note\"));"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableRebuildBlockedByExternalDefinition*");
                            e.Excluded.Empty();
                            e.After.Contains("col tw_Ä.extra INTEGER *");
                        })
                )
                .Tagged(SqliteJudgementLedger("4xs4")),
            // 4XS4：取り込まなかった双子の表の、DB の外の照合順序の索引（大域）は、取り込んだ双子の作り直しも止める
            Row(
                    "realdb-external-collation-index-on-discarded-case-twin-blocks-imported-twin",
                    "[Integration] SQLite 同期: ASCII の外の大文字小文字だけ違う 2 つの表の取り込まなかった方（tw_ä）の DB の外の照合順序の索引は、"
                        + "取り込んだ方（tw_Ä）の作り直しも外して、その索引を名指しする（RENAME がスキーマ全体を読み直して断る）",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("tw_Ä", "extra").DataType = "INTEGER")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(CaseTwinTablesSql)
                        .RawSetup(
                            "CREATE INDEX \"xi_tw_note\" ON \"tw_ä\" (\"note\" COLLATE "
                                + SqliteSyncPlanFuzzDialect.TestCollation
                                + ");"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Contains(
                                "TableRebuildBlockedByExternalDefinition(tw_Ä): INDEX xi_tw_note ON tw_ä COLLATE "
                                    + SqliteSyncPlanFuzzDialect.TestCollation
                            );
                            e.Excluded.Exact("AlterColumn tw_Ä.extra");
                            e.Unchanged();
                        })
                )
                .Tagged(SqliteJudgementLedger("4xs4")),
        ];

    /// <summary>ASCII の外の大文字小文字だけ違う 2 つの表（tw_Ä を取り込み、後着の tw_ä を捨てる。どちらも 1 行）</summary>
    private const string CaseTwinTablesSql =
        "CREATE TABLE \"tw_Ä\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"note\" TEXT NULL, \"extra\" TEXT NULL);"
        + "INSERT INTO \"tw_Ä\" (\"id\", \"note\", \"extra\") VALUES (1, 'a', '7');"
        + "CREATE TABLE \"tw_ä\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"note\" TEXT NULL);"
        + "INSERT INTO \"tw_ä\" (\"id\", \"note\") VALUES (1, 'b');";
}
