using System.Collections.Generic;
using QuickER.Dialects;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 実 DB の段：DB の外で登録した照合順序を表の定義のどこに書いたかで、表の作り直しを止めるかが変わること（SQLite）
/// </summary>
/// <remarks>
/// <para>
/// SQLite は表の名前を変えるとき、すべての表の定義を読み直す。主キー・一意制約の列の並びに直に書いた照合順序が接続に無ければ、読み直しが
/// 断られ、無関係な表の作り直しまで巻き戻る（図に入らない表の制約も同じ）。計画はほかの表の作り直しを外し、
/// <c>TableRebuildBlockedByExternalDefinition</c> で制約を名指しする。列に書いた照合順序と、それを継ぐ制約・CHECK・生成列・部分索引の条件・
/// トリガー・ビューの中の照合順序は読み直しで見ないので、名指ししない。
/// </para>
/// <para>
/// 制約の表 cc_word は値の違う 2 行を持つ。取込は同じ名前の代わりの照合順序で定義を試すので、行を写して試すと、代わりの比べ方で
/// 2 行が同じ値になり、試しの失敗を止める物と取り違える。
/// </para>
/// <para>
/// その表自身の作り直しは、制約を図から組み直して照合順序を落とすので通る。<c>WITHOUT ROWID</c> の表だけは、行を主キーで読むので
/// 自分の作り直しも断られる。
/// </para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>制約に書いた照合順序の行の札（ほかの 4 方言は外す）</summary>
    private static RowTag ConstraintCollationLedger() =>
        RowTag
            .Ledger("m7-tb1-constraint-collation")
            .Except(DialectNames.SqlServer, ConstraintCollationOnly)
            .Except(DialectNames.PostgreSql, ConstraintCollationOnly)
            .Except(DialectNames.MySql, ConstraintCollationOnly)
            .Except(DialectNames.Oracle, ConstraintCollationOnly);

    private const string ConstraintCollationOnly =
        "接続ごとに登録する照合順序を表の定義に書けて、表の名前の変更がすべての表の定義を読み直すのは SQLite だけ";

    /// <summary>作り直す表 cc_other（1 行）</summary>
    private const string ConstraintCollationOtherSql =
        "CREATE TABLE \"cc_other\" (\"id\" INTEGER NOT NULL, \"extra\" TEXT NULL, CONSTRAINT \"PK_cc_other\" PRIMARY KEY (\"id\"));"
        + "INSERT INTO \"cc_other\" (\"id\", \"extra\") VALUES (1, '7');";

    /// <summary>照合順序を書いた所 × 作り直す表（ほかの表・その表自身）の行</summary>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > RealSqliteConstraintCollationRows()
    {
        const string collate = "COLLATE " + SqliteSyncPlanFuzzDialect.TestCollation;
        const string rows =
            "INSERT INTO \"cc_word\" (\"id\", \"word\", \"note\") VALUES (1, 'w', '1'), (2, 'v', '2');";
        const string columns =
            "\"id\" INTEGER NOT NULL, \"word\" TEXT NOT NULL, \"note\" TEXT NULL";
        const string collatedColumns =
            "\"id\" INTEGER NOT NULL, \"word\" TEXT " + collate + " NOT NULL, \"note\" TEXT NULL";
        const string unique = ", CONSTRAINT \"UQ_cc_word\" UNIQUE (\"word\"";
        const string primaryKey = ", CONSTRAINT \"PK_cc_word\" PRIMARY KEY (";

        static string Table(string body, string name = "cc_word") =>
            "CREATE TABLE \"" + name + "\" (" + body + ")";

        // Blocks はほかの表の作り直しを止める物の名指し（null なら止めない）
        (string Id, string Description, string Sql, string? Blocks)[] places =
        [
            (
                "unique",
                "表の一意制約",
                Table(columns + unique + " " + collate + ")") + ";" + rows,
                "UNIQUE (word) ON cc_word " + collate
            ),
            (
                "primary-key",
                "表の主キー",
                Table(columns + primaryKey + "\"word\" " + collate + ")") + ";" + rows,
                "PRIMARY KEY (word) ON cc_word " + collate
            ),
            (
                "without-rowid-primary-key",
                "WITHOUT ROWID の表の主キー",
                Table(columns + primaryKey + "\"word\" " + collate + ")")
                    + " WITHOUT ROWID;"
                    + rows,
                "PRIMARY KEY (word) ON cc_word " + collate
            ),
            (
                "composite-unique",
                "表の複合の一意制約の 2 列目",
                Table(
                    columns
                        + ", CONSTRAINT \"UQ_cc_word\" UNIQUE (\"note\", \"word\" "
                        + collate
                        + ")"
                )
                    + ";"
                    + rows,
                "UNIQUE (note, word) ON cc_word " + collate
            ),
            // 列の既定と同じ照合順序でも、制約に直に書けば読み直しで断られる（索引と列の照合順序を比べるだけでは分からない）
            (
                "column-and-unique",
                "列と表の一意制約の両方",
                Table(collatedColumns + unique + " " + collate + ")") + ";" + rows,
                "UNIQUE (word) ON cc_word " + collate
            ),
            // 列の照合順序を継いだだけの制約は読み直しで断られないので、直に書いた制約を名指しする（制約の並びに依らない）
            (
                "inherited-unique-before-explicit",
                "列の照合順序を継いだ一意制約と、その後ろの直に書いた一意制約",
                Table(
                    collatedColumns
                        + unique
                        + "), CONSTRAINT \"UQ_cc_note\" UNIQUE (\"note\" "
                        + collate
                        + ")"
                )
                    + ";"
                    + rows,
                "UNIQUE (note) ON cc_word " + collate
            ),
            (
                "inherited-unique-after-explicit",
                "列の照合順序を継いだ一意制約と、その前の直に書いた一意制約",
                Table(
                    collatedColumns
                        + ", CONSTRAINT \"UQ_cc_note\" UNIQUE (\"note\" "
                        + collate
                        + ")"
                        + unique
                        + ")"
                )
                    + ";"
                    + rows,
                "UNIQUE (note) ON cc_word " + collate
            ),
            // 図に入らない表（名前にドットがある表）の制約も、取り込んだどの表の作り直しも止める
            (
                "unique-of-table-outside-diagram",
                "図に入らない表の一意制約",
                Table(columns + unique + " " + collate + ")", "cc.word")
                    + ";"
                    + rows.Replace("cc_word", "cc.word"),
                "UNIQUE (word) ON cc.word " + collate
            ),
            // DB の外の関数の CHECK で原文の表を試せないときも、止める物とみなす
            (
                "unique-with-external-check",
                "DB の外の関数の CHECK も持つ表の一意制約",
                Table(
                    columns
                        + unique
                        + " "
                        + collate
                        + "), CHECK ("
                        + SqliteSyncPlanFuzzDialect.TestFunction
                        + "(\"note\") IS NOT NULL)"
                )
                    + ";"
                    + rows,
                "UNIQUE (word) ON cc_word " + collate
            ),
            (
                "column-only",
                "列だけ",
                Table(collatedColumns + primaryKey + "\"id\")") + ";" + rows,
                null
            ),
            (
                "column-inherited-by-unique",
                "列（表の一意制約が継ぐ）",
                Table(collatedColumns + unique + ")") + ";" + rows,
                null
            ),
            (
                "column-inherited-by-primary-key",
                "列（表の主キーが継ぐ）",
                Table(collatedColumns + primaryKey + "\"word\")") + ";" + rows,
                null
            ),
            (
                "column-inherited-by-without-rowid-primary-key",
                "列（WITHOUT ROWID の表の主キーが継ぐ）",
                Table(collatedColumns + primaryKey + "\"word\")") + " WITHOUT ROWID;" + rows,
                null
            ),
            (
                "integer-primary-key",
                "整数の主キー",
                Table(columns + primaryKey + "\"id\" " + collate + ")") + ";" + rows,
                null
            ),
            (
                "check",
                "CHECK の式",
                Table(columns + ", CHECK (\"word\" " + collate + " <> 'x')") + ";" + rows,
                null
            ),
            (
                "generated-column",
                "格納の生成列の式",
                Table(
                    columns
                        + ", \"g\" INTEGER GENERATED ALWAYS AS (\"word\" "
                        + collate
                        + " = 'w') STORED"
                )
                    + ";"
                    + rows,
                null
            ),
            (
                "partial-index-condition",
                "部分索引の条件",
                Table(columns)
                    + ";"
                    + rows
                    + "CREATE INDEX \"ix_cc_word\" ON \"cc_word\" (\"note\") WHERE \"word\" "
                    + collate
                    + " = 'w';",
                null
            ),
            (
                "trigger",
                "トリガーの本文",
                Table(columns)
                    + ";"
                    + rows
                    + "CREATE TRIGGER \"tr_cc_word\" AFTER INSERT ON \"cc_word\" BEGIN SELECT 1 WHERE NEW.\"word\" "
                    + collate
                    + " = 'w'; END;",
                null
            ),
            (
                "view",
                "ビューの式",
                Table(columns)
                    + ";"
                    + rows
                    + "CREATE VIEW \"vw_cc_word\" AS SELECT \"id\" FROM \"cc_word\" WHERE \"word\" "
                    + collate
                    + " = 'w';",
                null
            ),
        ];

        foreach (var (id, description, sql, blocks) in places)
        {
            yield return Row(
                    $"realdb-external-collation-in-{id}-other-table-rebuild-"
                        + (blocks is null ? "is-not-named" : "is-excluded"),
                    $"[Integration] SQLite 同期: DB の外の照合順序を{description}に書いた表があるとき、ほかの表の作り直しは"
                        + (blocks is null ? "名指しせずにコミットする" : "外して制約を名指しする"),
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("cc_other", "extra").DataType = "INTEGER")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ConstraintCollationOtherSql)
                        .RawSetup(sql)
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");

                            if (blocks is null)
                            {
                                e.Warnings.Absent("TableRebuildBlockedByExternalDefinition*");
                                e.Excluded.Empty();
                                e.After.Contains("col cc_other.extra INTEGER *");
                                return;
                            }

                            e.Warnings.Single(
                                "TableRebuildBlockedByExternalDefinition(cc_other): " + blocks
                            );
                            e.Excluded.Exact("AlterColumn cc_other.extra");
                            e.Unchanged();
                        })
                )
                .Tagged(ConstraintCollationLedger());
        }

        // その表自身の作り直し。WITHOUT ROWID の表だけは、行を主キーで読むので断られる
        (string Id, string Description, string Sql, string? Blocks)[] own =
        [
            (
                "unique",
                "表の一意制約",
                Table(columns + unique + " " + collate + ")") + ";" + rows,
                null
            ),
            (
                "primary-key",
                "表の主キー",
                Table(columns + primaryKey + "\"word\" " + collate + ")") + ";" + rows,
                null
            ),
            (
                "without-rowid-primary-key",
                "WITHOUT ROWID の表の主キー",
                Table(columns + primaryKey + "\"word\" " + collate + ")")
                    + " WITHOUT ROWID;"
                    + rows,
                "PRIMARY KEY (word) " + collate
            ),
            (
                "column-inherited-by-without-rowid-primary-key",
                "列（WITHOUT ROWID の表の主キーが継ぐ）",
                Table(collatedColumns + primaryKey + "\"word\")") + " WITHOUT ROWID;" + rows,
                "PRIMARY KEY (word) " + collate
            ),
        ];

        foreach (var (id, description, sql, blocks) in own)
        {
            yield return Row(
                    $"realdb-external-collation-in-{id}-own-table-rebuild-"
                        + (blocks is null ? "is-not-named" : "is-excluded"),
                    $"[Integration] SQLite 同期: DB の外の照合順序を{description}に書いた表自身の作り直しは"
                        + (
                            blocks is null ? "名指しせずにコミットする" : "外して主キーを名指しする"
                        ),
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s.Col("cc_word", "note").DataType = "INTEGER")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(ConstraintCollationOtherSql)
                        .RawSetup(sql)
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");

                            if (blocks is null)
                            {
                                e.Warnings.Absent("TableRebuildBlockedByExternalDefinition*");
                                e.Excluded.Empty();
                                e.After.Contains("col cc_word.note INTEGER *");
                                return;
                            }

                            e.Warnings.Single(
                                "TableRebuildBlockedByExternalDefinition(cc_word): " + blocks
                            );
                            e.Excluded.Exact("AlterColumn cc_word.note");
                            e.Unchanged();
                        })
                )
                .Tagged(ConstraintCollationLedger());
        }
    }
}
