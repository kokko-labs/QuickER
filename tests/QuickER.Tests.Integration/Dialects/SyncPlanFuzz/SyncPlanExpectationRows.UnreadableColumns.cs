using System;
using System.Collections.Generic;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Tests.TestSupport.Engines;
using QuickER.Tests.TestSupport.ValuePools;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// MySQL のカタログが正しく返さない列の定義（絵文字を含む選択肢・元へ戻せない式）を書き直して壊す変更を、計画が外す行
/// </summary>
/// <remarks>
/// 1 つの変更だけの形は列の変更の総当たり（<see cref="SyncColumnChangeRows"/>）が流す。ここは、同じ同期の別の変更が書く型で答えが変わる形と、
/// 動く列が 1 つに決まらない列順の形を持つ。
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>カタログが返す、絵文字の選択肢を持つ列の型</summary>
    private const string UnreadableEnum = "enum('?','b')";

    /// <summary>図に書いた、本当の選択肢と新しい選択肢</summary>
    private const string SpelledEnum = $"enum('{TextEdges.GrinningFace}','b','c')";

    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> UnreadableColumnRows() =>
        [
            // 型の変更は本当の選択肢を書くが、続けて説明を書き直す文は、カタログの ? を読んで書く
            .. UnreadableColumnRow(
                "spelled-type-with-description",
                "図に本当の選択肢を書いた型の変更は流し、同じ列の説明は外す",
                s => Describe(s).DataType = SpelledEnum,
                ["SetColumnDescription uc.e"],
                [$"ColumnDefinitionUnreadable(uc): e ({SpelledEnum})"],
                planOnly: true
            ),
            .. UnreadableColumnRow(
                "converted-to-varchar-with-description",
                "選択肢を持たない型への変更を一緒に流せば、同じ列の説明も流す",
                s => Describe(s).DataType = "varchar(20)",
                [],
                []
            ),
            .. UnreadableColumnRow(
                "inherited-type-with-description",
                "取り込んだ ? を引き継ぐ型の変更と、同じ列の説明は、どちらも外す",
                s => Describe(s).DataType = "enum('?','b','c')",
                ["AlterColumn uc.e", "SetColumnDescription uc.e"],
                [
                    "ColumnDefinitionUnreadable(uc): e (enum('?','b'))",
                    "ColumnDefinitionUnreadable(uc): e (enum('?','b','c'))",
                ]
            ),
            .. UnreadableColumnRow(
                "reorder-of-readable-columns",
                "読めない列が動かない列順の変更は流す",
                s => MoveToEnd(s, "y"),
                [],
                []
            ),
            .. UnreadableColumnRow(
                "reorder-of-unreadable-column",
                "読めない列が動く列順の変更は、項目ごと外す",
                s => MoveToEnd(s, "e"),
                ["ReorderColumns uc*"],
                [$"ColumnDefinitionUnreadable(uc): e ({UnreadableEnum})"]
            ),
            .. UnreadableColumnRow(
                "dropped",
                "読めない列の削除は、定義を書き直さないので流す",
                s => s["uc"].Columns.Remove(s.Col("uc", "e")),
                [],
                []
            ),
            // 同じ名前の列を持つ別の表：読めない定義も、この同期が書く型も、表ごとに見る
            .. UnreadableColumnRow(
                "same-column-name-in-other-table",
                "同じ名前の列を持つ別の表の型の変更と説明は流し、読めない列の説明は外す",
                s =>
                {
                    Describe(s);
                    s.Col("ud", "e").DataType = "varchar(30)";
                    s.Col("uf", "e").Description = "changed";
                },
                ["SetColumnDescription uc.e"],
                [$"ColumnDefinitionUnreadable(uc): e ({UnreadableEnum})"]
            ),
            // DB の列は読めるが、この同期が書く選択肢を次の文が読めない
            .. UnreadableColumnRow(
                "new-member-on-readable-column",
                "読める列へ絵文字の選択肢を足す変更は流し、同じ列の説明は外す",
                s =>
                {
                    s.Col("uc", "r").DataType = $"enum('a','{TextEdges.GrinningFace}')";
                    s.Col("uc", "r").Description = "changed";
                },
                ["SetColumnDescription uc.r"],
                [$"ColumnDefinitionUnreadable(uc): r (enum('a','{TextEdges.GrinningFace}'))"],
                planOnly: true
            ),
            .. UnreadableColumnRow(
                "added-column-moved",
                "絵文字の選択肢の列の追加は流し、足した列を途中へ動かす列順は外す",
                s =>
                {
                    // 列順の項目は、DB に在る列どうしの並びが違うときだけ出る
                    MoveToEnd(s, "y");
                    s["uc"]
                        .Columns.Insert(
                            1,
                            S.Nullable("n", $"enum('a','{TextEdges.GrinningFace}')")
                        );
                },
                ["ReorderColumns uc*"],
                [$"ColumnDefinitionUnreadable(uc): n (enum('a','{TextEdges.GrinningFace}'))"],
                planOnly: true
            ),
            // 式を戻せない列は、型を変える文も式を書き直す
            .. UnreadableColumnRow(
                "expression-with-type-and-description",
                "元へ戻せない式を持つ列の、型の変更と説明は、どちらも外す",
                s =>
                {
                    s.Col("uc", "x").DataType = "varchar(50)";
                    s.Col("uc", "x").Description = "changed";
                },
                ["AlterColumn uc.x", "SetColumnDescription uc.x"],
                ["ColumnDefinitionUnreadable(uc): x (*)"],
                liveDefault: " DEFAULT (concat(_latin1 x'E9', 'a'))"
            ),
            // PREPARE は文を接続の文字集合へ変換してから読む。保存したファイルは、接続を UTF-8 にする文を先に流す
            Row(
                    "realdb-mysql-saved-file-in-cp932-session-keeps-expression-default",
                    "[Integration] MySQL の保存した同期スクリプト: 接続の文字集合が cp932 でも、型を変えた列の既定値の式の文字が変わらない",
                    DialectNames.MySql
                )
                .TargetFromLive(s => s.Col("uc", "x").DataType = "varchar(50)")
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            $"CREATE TABLE `uc` (`id` int NOT NULL, `x` varchar(20) DEFAULT (concat('{TextEdges.KanjiNihon}', 'a')), PRIMARY KEY (`id`));"
                        )
                        .RunSavedFileAfter("SET NAMES cp932;")
                        .Query("default", "SHOW CREATE TABLE `uc`")
                        .Expect(e =>
                        {
                            e.Warnings.Empty();
                            e.Outcome.Exact("committed");
                            e.AfterDiff.Empty();
                            e.Probe("default").Exact($"*varchar(50)*'{TextEdges.KanjiNihon}'*");
                        })
                )
                .Tagged(OnlyMySqlTag("m7-ub8", OnlyMySqlRewritesFromCatalog)),
        ];

    /// <summary>読めない列 e の説明を変えて、その列を返す</summary>
    private static Column Describe(S schema)
    {
        var column = schema.Col("uc", "e");
        column.Description = "changed";
        return column;
    }

    /// <summary>列を表の最後へ動かす</summary>
    private static void MoveToEnd(S schema, string column)
    {
        var moved = schema.Col("uc", column);
        schema["uc"].Columns.Remove(moved);
        schema["uc"].Columns.Add(moved);
    }

    /// <summary>読めない列の行（選べる項目を全部選ぶ。網の段と、実 MySQL の段）</summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="target">目標の図（取り込んだ図への変更）</param>
    /// <param name="excluded">外す項目（ほかの項目は残る）</param>
    /// <param name="warnings">外した理由の名指し</param>
    /// <param name="planOnly">
    /// 網の段だけで流すか（図に絵文字の選択肢を書く形。取り込み直した図は ? を返し、同期の後の差分が残るので、実 DB の段の表明に合わない）
    /// </param>
    /// <param name="liveDefault">
    /// 実 MySQL の列 x の既定値の句。元へ戻せない式は、同じ表のどの列を変える文でも MySQL が同じ値を作る別の綴りへ書き直すので、
    /// 表を変えない行だけが持つ
    /// </param>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> UnreadableColumnRow(
        string shape,
        string description,
        Action<S> target,
        string[] excluded,
        string[] warnings,
        bool planOnly = false,
        string liveDefault = ""
    )
    {
        yield return Expected(
            Row(
                    $"plan-unreadable-column-{shape}",
                    $"MySQL の読めない列: {description}",
                    DialectNames.MySql
                )
                .Live(s =>
                {
                    s.Table(
                        "uc",
                        S.Pk("id", "int"),
                        S.Nullable("e", UnreadableEnum),
                        S.Nullable("r", "enum('a')"),
                        S.Nullable("x", "varchar(20)"),
                        S.Nullable("y", "int"),
                        S.Nullable("z", "int")
                    );
                    s.Table("ud", S.Pk("id", "int"), S.Nullable("e", "varchar(20)"));
                    s.Table("uf", S.Pk("id", "int"), S.Nullable("e", "varchar(20)"));
                })
                .Context(w => new SyncPlanContext
                {
                    LiveEntities = w.Live.Entities,
                    LiveRelationships = w.Live.Relationships,
                    ColumnRewriteCheck = new MySqlColumnRewriteCheck(
                        [("uc", "e", UnreadableEnum)],
                        [("uc", "x", "concat(_latin1 0xE9)")]
                    ),
                })
                .Expect(e => e.Excluded.Exact(excluded).Warnings.Exact(warnings))
        );

        if (planOnly)
        {
            yield break;
        }

        yield return Expected(
            Row(
                    $"realdb-mysql-unreadable-column-{shape}",
                    $"[Integration] MySQL の読めない列: {description}",
                    DialectNames.MySql
                )
                .OnRealDatabase(r =>
                    r.LiveSql(
                            $"CREATE TABLE `uc` (`id` int NOT NULL, `e` enum('{TextEdges.GrinningFace}','b'), `r` enum('a'), "
                                + $"`x` varchar(20){liveDefault}, `y` int, `z` int, PRIMARY KEY (`id`)); "
                                + "CREATE TABLE `ud` (`id` int NOT NULL, `e` varchar(20), PRIMARY KEY (`id`)); "
                                + "CREATE TABLE `uf` (`id` int NOT NULL, `e` varchar(20), PRIMARY KEY (`id`));"
                        )
                        .Setup(
                            $"INSERT INTO `uc` (`id`, `e`) VALUES (1, '{TextEdges.GrinningFace}');"
                        )
                        .Expect(e =>
                        {
                            e.Excluded.Exact(excluded);
                            e.Warnings.Exact(warnings);
                            e.Outcome.Exact("committed");
                        })
                )
        );

        ScenarioRow<SyncPlanExpectationInput> Expected(ExpectationRow row) =>
            row.TargetFromLive(target)
                .Select(RealScenarios.SelectAll)
                .Tagged(OnlyMySqlTag("m7-ub8", OnlyMySqlRewritesFromCatalog));
    }

    /// <summary>読めない列の行を流さない方言の理由</summary>
    private const string OnlyMySqlRewritesFromCatalog =
        "列の変更でカタログの定義の全部を書き直すのは MySQL だけで、ほかの方言の文は変える所だけを書く";
}
