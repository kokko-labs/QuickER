using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Tests.TestSupport.Engines;
using QuickER.Tests.TestSupport.ValuePools;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using X = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.RealCrossDialectScenarios;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 計算列と元の列の削除・読めない列を主キーへ入れる変更・採番の列を支える索引の行
/// </summary>
internal static partial class SyncPlanExpectationRows
{
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> DirectFixRows() =>
        [
            .. ComputedWithSourceDropRows(),
            .. NewTableUnreadableColumnRows(),
            .. PrimaryKeyRewriteRows(),
            .. AutoIncrementSupportRows(),
            .. AutoIncrementDiffRows(),
            .. BlankLiveNameRows(),
        ];

    // ---- DB に在る、空白だけの名前 ----

    /// <summary>空白だけの名前の列か表に付いた制約を外す行</summary>
    /// <remarks>
    /// 図は名前の前後の空白を除くので、空白 1 つの名前を空の名前で持つ。外す文は制約の名前だけで書けるので、その同期は通る。
    /// </remarks>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> BlankLiveNameRows()
    {
        yield return BlankLiveNameRow(
            "column",
            "空白 1 つの名前の列に付いた一意制約と外部キー",
            q =>
                $"CREATE TABLE {q("bp")} ({q("id")} int NOT NULL, CONSTRAINT {q("PK_bp")} PRIMARY KEY ({q("id")}));\n"
                + $"CREATE TABLE {q("bc")} ({q("id")} int NOT NULL, {q(" ")} int NOT NULL, "
                + $"CONSTRAINT {q("PK_bc")} PRIMARY KEY ({q("id")}), CONSTRAINT {q("uq_bc")} UNIQUE ({q(" ")}), "
                + $"CONSTRAINT {q("fk_bc")} FOREIGN KEY ({q(" ")}) REFERENCES {q("bp")} ({q("id")}));"
        );
        yield return BlankLiveNameRow(
            "parent-table",
            "空白 1 つの名前の表を参照する外部キー",
            q =>
                $"CREATE TABLE {q(" ")} ({q("id")} int NOT NULL, CONSTRAINT {q("PK_bp")} PRIMARY KEY ({q("id")}));\n"
                + $"CREATE TABLE {q("bc")} ({q("id")} int NOT NULL, {q("p")} int NOT NULL, "
                + $"CONSTRAINT {q("PK_bc")} PRIMARY KEY ({q("id")}), CONSTRAINT {q("uq_bc")} UNIQUE ({q("p")}), "
                + $"CONSTRAINT {q("fk_bc")} FOREIGN KEY ({q("p")}) REFERENCES {q(" ")} ({q("id")}));"
        );
    }

    /// <summary>表 bc の一意制約と外部キーを図から消し、同期がコミットして差分が残らない行</summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="create">識別子を引用する関数を受けて、DB を作る文を返す関数</param>
    private static ScenarioRow<SyncPlanExpectationInput> BlankLiveNameRow(
        string shape,
        string description,
        Func<Func<string, string>, string> create
    )
    {
        string[] dialects = [DialectNames.SqlServer, DialectNames.PostgreSql, DialectNames.Oracle];

        return Row(
                $"realdb-constraints-on-blank-live-{shape}-dropped",
                $"[Integration] {description}を外す同期は、コミットする",
                dialects
            )
            .TargetFromLive(s =>
            {
                s["bc"].UniqueConstraints.Clear();
                s.Relationships.Clear();
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
            {
                foreach (var dialect in dialects)
                {
                    r.LiveSql(create(name => X.Quote(dialect, name)), dialect);
                }

                r.Expect(e =>
                {
                    e.Outcome.Exact("committed");
                    e.After.Absent("uq bc *", "fk bc *");
                    e.AfterDiff.Empty();
                });
            })
            .Tagged(
                RowTag
                    .Ledger("s2dd4")
                    .Except(DialectNames.MySql, "MySQL は空白で終わる名前の表と列を作れない")
                    .Except(
                        DialectNames.Sqlite,
                        "SQLite は空の名前の表と列を作れるので、空の名前を断る入口に当たらない"
                    )
            );
    }

    // ---- 計算列と、式が読む列 ----

    /// <summary>計算列を計算列が読めない方言の理由</summary>
    private const string ComputedCannotReadComputed =
        "この方言の計算列の式は、ほかの計算列を読めない（連鎖する計算列のある表を作れない）";

    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> ComputedWithSourceDropRows()
    {
        // 2 つの計算列が同じ列を読む。DB の列順では、読まれる列が先に並ぶ
        yield return ComputedDropRow(
                "two-computed-reading-one-source",
                "2 つの計算列と、どちらの式も読む列を一緒に消す",
                ("c", "a"),
                ("d", "a"),
                computedFirst: false,
                AllDialects
            )
            .Tagged(RowTag.Ledger("m4-pe3"));

        // 計算列が、式の読む列より前に並ぶ。列順の逆に消すだけでは、読まれる列が先に消えて断られる
        yield return ComputedDropRow(
                "computed-before-source",
                "元の列より前に並ぶ 2 つの計算列と、元の列を一緒に消す",
                ("c", "a"),
                ("d", "a"),
                computedFirst: true,
                AllDialects
            )
            .Tagged(RowTag.Ledger("m4-pe3"));

        // d は c を読むので、列順の逆に消さないと断られる
        yield return ComputedDropRow(
                "computed-chain",
                "計算列を読む計算列と、元の列を一緒に消す",
                ("c", "a"),
                ("d", "c"),
                computedFirst: false,
                [DialectNames.MySql, DialectNames.Sqlite]
            )
            .Tagged(
                RowTag
                    .Ledger("m4-pe3")
                    .Except(DialectNames.SqlServer, ComputedCannotReadComputed)
                    .Except(DialectNames.PostgreSql, ComputedCannotReadComputed)
                    .Except(DialectNames.Oracle, ComputedCannotReadComputed)
            );

        yield return Row(
                "realdb-computed-and-source-dropped-with-fk-rebuild",
                "[Integration] 計算列と元の列を一緒に消し、別の外部キーを作り直す：5 方言ともコミットし、外部キーが残る",
                AllDialects
            )
            .LiveWith(w => ComputedSourceLive(w.Live, w.Capability))
            .TargetFromLive(s =>
            {
                ComputedSourceTarget(s, "a");
                s["gt"].Columns.RemoveAll(c => c.Name == "c");
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
            {
                foreach (var dialect in AllDialects)
                {
                    r.Setup(RecreateComputedSourceTableSql(dialect), dialect);
                }

                r.Expect(e =>
                {
                    e.Outcome.Exact("committed");
                    e.After.Absent("col gt.a *", "col gt.c *");
                    e.After.Contains("fk gt * (x) -> gp(id) del=Cascade *");
                    e.AfterDiff.Empty();
                });
            })
            .Tagged(RowTag.Ledger("m4-pe3"));

        // 列の変更の段は、列の削除の段より前にある。計算列が残っている間は、式が読む列の型を変えられない方言がある
        yield return Row(
                "realdb-computed-dropped-while-source-type-changes",
                "[Integration] 計算列を消し、式が読んでいた列の型を変える：SQL Server・PostgreSQL・Oracle は列の変更を断る",
                AllDialects
            )
            .LiveWith(w => ComputedSourceLive(w.Live, w.Capability))
            .TargetFromLive(s =>
            {
                s["gt"].Columns.RemoveAll(c => c.Name == "c");
                var a = s.Col("gt", "a");
                a.DataType = a.DataType switch
                {
                    "NUMBER(10)" => "NUMBER(19)",
                    "INTEGER" => "TEXT",
                    _ => "bigint",
                };
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
            {
                foreach (var dialect in AllDialects)
                {
                    r.Setup(RecreateComputedSourceTableSql(dialect), dialect);
                }

                r.ExpectsUnwarnedFailure(
                        "モデルの外の物：計算列 c の式が a を読むので、c が残っている間の a の型の変更を DB が断る（図は式の依存を持たない）"
                    )
                    .Expect(e =>
                    {
                        foreach (var dialect in AllDialects)
                        {
                            e.For(
                                dialect,
                                x =>
                                {
                                    if (dialect is DialectNames.MySql or DialectNames.Sqlite)
                                    {
                                        x.Outcome.Exact("committed");
                                        x.After.Absent("col gt.c *");
                                        x.AfterDiff.Empty();
                                        return;
                                    }

                                    x.Outcome.Exact(
                                        dialect switch
                                        {
                                            DialectNames.SqlServer =>
                                                "failed: *is dependent on column*",
                                            DialectNames.PostgreSql =>
                                                "failed: *used by a generated column*",
                                            _ => "failed: *ORA-54031*",
                                        }
                                    );
                                    x.Unchanged();
                                }
                            );
                        }
                    });
            })
            .Tagged(RowTag.Ledger("m4-pe3"));
    }

    /// <summary>計算列 c・d と、普通の列 a を一緒に消す行（表 cd は、消さない列 b を持つ）</summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="first">1 つめの計算列と、式が読む列</param>
    /// <param name="second">2 つめの計算列と、式が読む列</param>
    /// <param name="computedFirst">計算列を、a と b の前に並べるか</param>
    /// <param name="dialects">流す方言</param>
    private static ExpectationRow ComputedDropRow(
        string shape,
        string description,
        (string Name, string Source) first,
        (string Name, string Source) second,
        bool computedFirst,
        string[] dialects
    ) =>
        Row(
                $"realdb-computed-and-source-dropped-{shape}",
                $"[Integration] {description}：コミットし、差分が残らない",
                dialects
            )
            .LiveWith(w =>
            {
                var type = X.IntType(w.Capability);
                Column[] ordinary = [S.Nullable("a", type), S.Nullable("b", type)];
                Column[] computed =
                [
                    ComputedColumn(first.Name, type, nullable: true),
                    ComputedColumn(second.Name, type, nullable: true),
                ];
                w.Live.Table(
                    "cd",
                    [
                        S.Pk("id", type),
                        .. computedFirst ? computed : ordinary,
                        .. computedFirst ? ordinary : computed,
                    ]
                );
            })
            .TargetFromLive(s =>
                s["cd"].Columns.RemoveAll(c => c.Name == "a" || c.Name == "c" || c.Name == "d")
            )
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
            {
                foreach (var dialect in dialects)
                {
                    r.Setup(ComputedPairTableSql(dialect, computedFirst, first, second), dialect);
                }

                r.Expect(e =>
                {
                    e.Outcome.Exact("committed");
                    e.After.Absent("col cd.a *", "col cd.c *", "col cd.d *");
                    e.After.Contains("col cd.b *");
                    e.AfterDiff.Empty();
                });
            });

    /// <summary>DDL が普通の列で作った表 cd を、計算列 2 つを持つ表へ作り直して 1 行を入れる文</summary>
    private static string ComputedPairTableSql(
        string dialect,
        bool computedFirst,
        params (string Name, string Source)[] computed
    )
    {
        var type = X.IntType(dialect);
        var q = (string identifier) => X.Quote(dialect, identifier);
        // Oracle は同じ式の仮想列を 1 つの表に 2 つ持てないので、足す数を変える
        var definitions = computed.Select(
            (c, i) =>
                dialect switch
                {
                    DialectNames.SqlServer => $"{q(c.Name)} AS ({q(c.Source)} + {i + 1})",
                    DialectNames.PostgreSql =>
                        $"{q(c.Name)} {type} GENERATED ALWAYS AS ({q(c.Source)} + {i + 1}) STORED",
                    _ =>
                        $"{q(c.Name)} {type} GENERATED ALWAYS AS ({q(c.Source)} + {i + 1}) VIRTUAL",
                }
        );

        string[] ordinary = [$"{q("a")} {type} NULL", $"{q("b")} {type} NULL"];
        var columns = computedFirst ? definitions.Concat(ordinary) : ordinary.Concat(definitions);

        return $"DROP TABLE {q("cd")};\n"
            + $"CREATE TABLE {q("cd")} ({q("id")} {type} NOT NULL, "
            + $"{string.Join(", ", columns)}, CONSTRAINT {q("PK_cd")} PRIMARY KEY ({q("id")}));\n"
            + X.Insert(dialect, "cd", ["id", "a", "b"], "1, 1, 1");
    }

    // ---- 新しい表の、カタログが正しく返さない列 ----

    /// <summary>新しい表の絵文字の選択肢の列の説明は、表を作った後にカタログの定義で書き直すので外す</summary>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > NewTableUnreadableColumnRows() =>
        from kind in new[] { "enum", "set" }
        select (ScenarioRow<SyncPlanExpectationInput>)
            Row(
                    $"plan-unreadable-column-new-table-{kind}",
                    $"MySQL の読めない列: 新しい表の絵文字の {kind} の列は、表の追加を流して列の説明だけを外す",
                    DialectNames.MySql
                )
                .Live(s => s.Table("ue", S.Pk("id", "int")))
                .TargetFromLive(s =>
                {
                    var table = s.Table(
                        "un",
                        S.Pk("id", "int"),
                        S.Nullable("e", $"{kind}('{TextEdges.GrinningFace}','b')"),
                        S.Nullable("r", $"{kind}('a','b')")
                    );
                    table.Description = "table";
                    s.Col("un", "e").Description = "lost";
                    s.Col("un", "r").Description = "kept";
                })
                .Context(w => new SyncPlanContext
                {
                    LiveEntities = w.Live.Entities,
                    LiveRelationships = w.Live.Relationships,
                    ColumnRewriteCheck = new MySqlColumnRewriteCheck([], []),
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                {
                    e.Excluded.Exact("SetColumnDescription un.e");
                    e.Warnings.Exact(
                        $"ColumnDefinitionUnreadable(un): e ({kind}('{TextEdges.GrinningFace}','b'))"
                    );
                    e.Items.Contains("*AddTable un*", "*SetColumnDescription un.r*");
                })
                .Tagged(OnlyMySqlTag("m7-ub8", OnlyMySqlRewritesFromCatalog));

    // ---- 主キーへ入れる列の定義 ----

    /// <summary>式の既定値を、カタログから元の文字へ戻せない列の定義（既定値は <c>é</c>）</summary>
    /// <remarks>
    /// 16 進のリテラル 1 つを <c>concat</c> に渡す形にする。文字列をつなぐ形（<c>concat(_latin1 x'E9', 'a')</c>）は、表を作り直す
    /// <c>ALTER TABLE</c> のどれでも MySQL が式を <c>_utf8mb4</c> に書き直して読める形にするので、製品が書いた式と区別できない。
    /// </remarks>
    private const string UnreadableExpressionColumn =
        "varchar(20) DEFAULT (concat(_latin1 x'E9')) COMMENT 'keep'";

    /// <summary>
    /// NULL 許容の列を主キーへ入れる変更。主キーの付与が列を NOT NULL にするので、列の定義をカタログから書き直さない
    /// </summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> PrimaryKeyRewriteRows()
    {
        // 列の定義・入れる値・反映の後の定義（? は、カタログが返す絵文字）・列の変更も選ぶと外れるか
        (
            string Shape,
            string Definition,
            string Value,
            string After,
            string Hex,
            bool Unreadable
        )[] shapes =
        [
            (
                "enum",
                $"enum('{TextEdges.GrinningFace}','b') COMMENT 'keep'",
                TextEdges.GrinningFace,
                "`k` enum('?','b') NOT NULL COMMENT 'keep'",
                "F09F9880",
                true
            ),
            (
                "set",
                $"set('{TextEdges.GrinningFace}','b') COMMENT 'keep'",
                TextEdges.GrinningFace,
                "`k` set('?','b') NOT NULL COMMENT 'keep'",
                "F09F9880",
                true
            ),
            (
                "expression",
                UnreadableExpressionColumn,
                "v",
                "`k` varchar(20) NOT NULL DEFAULT (*) COMMENT 'keep'",
                "76",
                true
            ),
            (
                "collation-and-default",
                "varchar(20) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT 'd' COMMENT 'keep'",
                "v",
                "`k` varchar(20) *COLLATE utf8mb4_bin NOT NULL DEFAULT 'd' COMMENT 'keep'",
                "76",
                false
            ),
        ];

        foreach (var (shape, definition, value, after, hex, unreadable) in shapes)
        {
            // 列の変更を選ばない形と、選んだ列の変更が読めない定義で外れる形。どちらも主キーの変更は残る
            foreach (var selectsAll in new[] { false, true })
            {
                yield return PrimaryKeyRewriteRow(
                    $"{shape}-{(selectsAll ? "with-column-change" : "key-only")}",
                    "主キーへ入れる列の選択肢・式・照合順序・既定値・コメントが残る",
                    $"CREATE TABLE `uk` (`id` int NOT NULL, `k` {definition}, PRIMARY KEY (`id`));",
                    $"INSERT INTO `uk` (`id`, `k`) VALUES (1, '{value}');",
                    ["k"],
                    selectsAll,
                    e =>
                    {
                        e.Outcome.Exact("committed");
                        e.AfterDiff.Empty();
                        e.Probe("definition").Exact($"*{after}*");
                        e.Probe("value").Exact($"*{hex}*");

                        if (selectsAll && unreadable)
                        {
                            e.Excluded.Exact("AlterColumn uk.k");
                            e.Warnings.Contains("ColumnDefinitionUnreadable(uk): k (*)");
                            return;
                        }

                        e.Excluded.Empty();
                    }
                );
            }
        }

        // 読めない式の列の、反映の後に既定値で足す行（元の行と同じ値が入る）。主キーの無い表では、主キーを外す文が先に流れない
        foreach (var hasPrimaryKey in new[] { true, false })
        {
            yield return PrimaryKeyRewriteRow(
                $"expression-default-value-{(hasPrimaryKey ? "with" : "without")}-primary-key",
                $"{(hasPrimaryKey ? "主キーのある表" : "主キーの無い表")}で、カタログから読めない式の既定値の列を主キーへ入れても、既定値が残る",
                $"CREATE TABLE `uk` (`id` int NOT NULL, `k` {UnreadableExpressionColumn}{(hasPrimaryKey ? ", PRIMARY KEY (`id`)" : "")});",
                "INSERT INTO `uk` (`id`) VALUES (1);",
                ["k"],
                selectsAll: false,
                e =>
                {
                    e.Outcome.Exact("committed");
                    e.AfterDiff.Empty();
                    e.Excluded.Empty();
                    e.Probe("new-row").Exact("*C3A9:2*");
                },
                ("insert", "INSERT INTO `uk` (`id`) VALUES (2);"),
                (
                    "new-row",
                    "SELECT CONCAT(`v`.`h`, ':', `v`.`c`) FROM (SELECT HEX(`k`) AS `h`, COUNT(*) AS `c` FROM `uk` GROUP BY HEX(`k`)) AS `v`"
                )
            );
        }

        yield return PrimaryKeyRewriteRow(
            "two-columns",
            "NULL 許容の列 2 つを主キーへ入れても、読めない定義が残る",
            $"CREATE TABLE `uk` (`id` int NOT NULL, `k` enum('{TextEdges.GrinningFace}','b'), `n` int, PRIMARY KEY (`id`));",
            $"INSERT INTO `uk` (`id`, `k`, `n`) VALUES (1, '{TextEdges.GrinningFace}', 1);",
            ["k", "n"],
            selectsAll: false,
            e =>
            {
                e.Outcome.Exact("committed");
                e.AfterDiff.Empty();
                e.Probe("value").Exact("*F09F9880*");
            }
        );

        yield return PrimaryKeyRewriteRow(
            "foreign-key-column",
            "外部キーの子の列を主キーへ入れても、外部キーが残る",
            "CREATE TABLE `up` (`id` int NOT NULL, PRIMARY KEY (`id`));"
                + "CREATE TABLE `uk` (`id` int NOT NULL, `k` int, PRIMARY KEY (`id`), "
                + "CONSTRAINT `fk_uk` FOREIGN KEY (`k`) REFERENCES `up` (`id`));",
            "INSERT INTO `up` (`id`) VALUES (1); INSERT INTO `uk` (`id`, `k`) VALUES (1, 1);",
            ["k"],
            selectsAll: false,
            e =>
            {
                e.Outcome.Exact("committed");
                e.AfterDiff.Empty();
                e.After.Contains("fk uk fk_uk *");
            }
        );

        // NULL の行が在れば、列の変更でも主キーの付与でも同じ番号で断られる。主キーを外す文はその前にあるので、断られた後に主キーは残らない
        yield return PrimaryKeyRewriteRow(
            "null-row",
            "NULL の行がある列を主キーへ入れる変更は、MySQL が断る",
            "CREATE TABLE `uk` (`id` int NOT NULL, `k` int, PRIMARY KEY (`id`));",
            "INSERT INTO `uk` (`id`, `k`) VALUES (1, NULL);",
            ["k"],
            selectsAll: false,
            e =>
            {
                e.Warnings.Contains(
                    "ConstraintRebuildAroundRowDependentChange(uk): PRIMARY KEY (uk.k: NOT NULL)"
                );
                e.Outcome.Exact("failed: *Invalid use of NULL value*");
                e.After.Absent("pk uk *");
            }
        );
    }

    /// <summary>表 uk の主キーを (id, 足す列) にする行</summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="create">DB を作る文</param>
    /// <param name="insert">行を入れる文</param>
    /// <param name="added">主キーへ足す列</param>
    /// <param name="selectsAll">列の NOT NULL 化も選ぶか（選ばなければ主キーの変更だけ）</param>
    /// <param name="expect">反映の後の期待</param>
    /// <param name="queries">反映の後に足して流す文（書いた順）</param>
    private static ScenarioRow<SyncPlanExpectationInput> PrimaryKeyRewriteRow(
        string shape,
        string description,
        string create,
        string insert,
        string[] added,
        bool selectsAll,
        Action<ExpectationBuilder> expect,
        params (string Name, string Sql)[] queries
    ) =>
        Row(
                $"realdb-mysql-primary-key-keeps-column-definition-{shape}",
                $"[Integration] MySQL 同期: {description}",
                DialectNames.MySql
            )
            .TargetFromLive(s =>
            {
                foreach (var name in added.Prepend("id"))
                {
                    var column = s.Col("uk", name);
                    column.IsPrimaryKey = true;
                    column.IsNullable = false;
                }

                s.PrimaryKeyOrder("uk", ["id", .. added]);
            })
            .Select(
                selectsAll
                    ? RealScenarios.SelectAll
                    : SelectSelectable(i => i.Kind == SchemaDiffKind.AlterPrimaryKey)
            )
            .OnRealDatabase(r =>
            {
                r.LiveSql(create)
                    .Setup(insert)
                    .Query("definition", "SHOW CREATE TABLE `uk`")
                    .Query("value", "SELECT HEX(`k`) FROM `uk`");

                foreach (var (name, sql) in queries)
                {
                    r.Query(name, sql);
                }

                r.Expect(expect);
            })
            .Tagged(OnlyMySqlTag("m7-ub8", OnlyMySqlRewritesFromCatalog));

    // ---- 採番の列を支える索引 ----

    /// <summary>採番の列の行を流さない方言の理由</summary>
    private const string OnlyMySqlNeedsAutoIncrementIndex =
        "採番の列で始まる索引を求めるのは MySQL だけで、ほかの方言は一意制約を外しても採番が残る";

    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> AutoIncrementSupportRows()
    {
        const string Unique = "CONSTRAINT `uq_n` UNIQUE (`n`)";
        const string Wide = "CONSTRAINT `uq_nv` UNIQUE (`n`, `v`)";
        const string Trailing = "CONSTRAINT `uq_vn` UNIQUE (`v`, `n`)";

        // 採番の列を支える最後の索引だけを、差分に出さない
        yield return AutoIncrementRow(
            "only-unique",
            "採番の列を支えるただ 1 つの一意制約は、図に無くても削除の差分に出ない",
            Unique,
            WithoutUniques,
            [],
            ["uq_n"]
        );
        yield return AutoIncrementRow(
            "only-wide-unique",
            "採番の列で始まる 2 列の一意制約も、ただ 1 つの支えなら差分に出ない",
            Wide,
            WithoutUniques,
            [],
            ["uq_nv"]
        );
        yield return AutoIncrementRow(
            "beside-plain-index",
            "一意でない索引も採番の列を支えれば、一意制約の削除は差分に出て通る",
            $"KEY `ix_n` (`n`), {Unique}",
            WithoutUniques,
            ["DropUniqueConstraint ai uq=uq_n *"],
            ["ix_n"]
        );
        yield return AutoIncrementRow(
            "two-uniques-missing",
            "採番の列を支える一意制約が 2 つとも図に無ければ、1 つだけを残して、もう 1 つの削除を出す",
            $"{Unique}, {Wide}",
            WithoutUniques,
            ["DropUniqueConstraint ai uq=uq_nv *"],
            ["uq_n"]
        );
        yield return AutoIncrementRow(
            "other-unique-in-diagram",
            "図に在る別の一意制約が採番の列を支えれば、図に無い方の削除は差分に出て通る",
            $"{Unique}, {Wide}",
            s => s["ai"].UniqueConstraints.RemoveAll(u => u.Name == "uq_n"),
            ["DropUniqueConstraint ai uq=uq_n *"],
            ["uq_nv"]
        );
        yield return AutoIncrementRow(
            "auto-increment-not-leading",
            "採番の列が先頭でない一意制約は支えに数えず、削除を差分に出す",
            $"{Unique}, {Trailing}",
            WithoutUniques,
            ["DropUniqueConstraint ai uq=uq_vn *"],
            ["uq_n"]
        );
        yield return AutoIncrementRow(
            "not-leading-unique-in-diagram",
            "採番の列が先頭でない一意制約が図に在っても支えに数えず、ただ 1 つの支えの削除は差分に出ない",
            $"{Unique}, {Trailing}",
            s => s["ai"].UniqueConstraints.RemoveAll(u => u.Name == "uq_n"),
            [],
            ["uq_n"]
        );

        // 採番の列そのものを消すときは、支えの索引を外す文が採番も外す
        yield return AutoIncrementRow(
            "column-dropped",
            "採番の列と、それを支える一意制約を一緒に消せる",
            Unique,
            WithoutAutoIncrementColumn,
            ["DropColumn ai.n *", "DropUniqueConstraint ai uq=uq_n *"],
            []
        );
        yield return AutoIncrementRow(
            "column-dropped-under-wide-unique",
            "採番の列と、それで始まる 2 列の一意制約を一緒に消せる",
            Wide,
            WithoutAutoIncrementColumn,
            ["DropColumn ai.n *", "DropUniqueConstraint ai uq=uq_nv *"],
            []
        );

        // 主キーも支えなので一意制約の削除は差分に出る。主キーを外す文は、ほかに支えが無ければ採番も外す
        yield return AutoIncrementRow(
            "primary-key-moves-away",
            "主キーを採番の列から別の列へ移し、その列の一意制約も消せる",
            Unique,
            s =>
            {
                WithoutUniques(s);
                s.Col("ai", "n").IsPrimaryKey = false;
                s.Col("ai", "id").IsPrimaryKey = true;
                s.PrimaryKeyOrder("ai", "id");
            },
            ["AlterPrimaryKey ai *", "DropUniqueConstraint ai uq=uq_n *"],
            [],
            primaryKey: "n",
            // 新しい主キーを付ける文は、既存の行の重複で断られうる
            "ConstraintRebuildAroundRowDependentChange(ai): PRIMARY KEY (PRIMARY KEY ai (id))"
        );

        yield return Row(
                "realdb-mysql-auto-increment-support-rebuilt-unique-fails",
                "[Integration] MySQL 同期: 採番の列を支えるただ 1 つの一意制約の作り直しは、外す文を DB が断る",
                DialectNames.MySql
            )
            .TargetFromLive(s =>
            {
                WithoutUniques(s);
                s.Unique("ai", "uq_n", "n", "v");
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(AutoIncrementTableSql("id", Unique))
                    .ExpectsUnwarnedFailure(
                        "モデルの外の物：採番の列は図に無く、計画は作り直す一意制約がその列のただ 1 つの支えであることを読めない（外す文と付ける文を 1 文にすれば MySQL は受ける）"
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("failed: *there can be only one auto column*");
                        e.Unchanged();
                    })
            )
            .Tagged(OnlyMySqlTag("m7-su1", OnlyMySqlNeedsAutoIncrementIndex));
    }

    /// <summary>採番の列を支える索引の行（同期がコミットし、残りの差分が無い）</summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="keys">表 ai の、主キーのほかの索引の定義</param>
    /// <param name="target">DB の図への変更</param>
    /// <param name="diff">列 z の追加のほかに出る差分</param>
    /// <param name="indexes">反映の後に採番の列で始まる索引（列を消すか採番が外れる行は空）</param>
    /// <param name="primaryKey">主キーの列</param>
    /// <param name="warnings">計画の警告</param>
    private static ScenarioRow<SyncPlanExpectationInput> AutoIncrementRow(
        string shape,
        string description,
        string keys,
        Action<S> target,
        string[] diff,
        string[] indexes,
        string primaryKey = "id",
        params string[] warnings
    ) =>
        Row(
                $"realdb-mysql-auto-increment-support-{shape}",
                $"[Integration] MySQL 同期: {description}",
                DialectNames.MySql
            )
            .TargetFromLive(s =>
            {
                target(s);
                // 差分が 1 つも無い行でも、同期が実際に流れたことを見る
                s["ai"].Columns.Add(S.Nullable("z", "int"));
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(AutoIncrementTableSql(primaryKey, keys))
                    .Setup("INSERT INTO `ai` (`id`, `v`) VALUES (1, 1), (2, 2);")
                    .Probe("indexes")
                    .Query(
                        "auto",
                        "SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() "
                            + "AND TABLE_NAME = 'ai' AND EXTRA LIKE '%auto_increment%'"
                    )
                    .Expect(e =>
                    {
                        e.Diff.Unordered(["AddColumn ai.z *", .. diff]);
                        e.Warnings.Exact(warnings);
                        e.Outcome.Exact("committed");
                        e.AfterDiff.Empty();
                        e.Probe("auto").Exact(indexes.Length > 0 ? "*1*" : "*0*");

                        if (indexes.Length > 0)
                        {
                            e.Probe("indexes").Count("indexes ai.* first_column=n", indexes.Length);
                            e.Probe("indexes")
                                .Single([.. indexes.Select(i => $"indexes ai.{i} first_column=n")]);
                        }
                    })
            )
            .Tagged(OnlyMySqlTag("m7-su1", OnlyMySqlNeedsAutoIncrementIndex));

    /// <summary>
    /// 採番の列を支える索引の、差分だけの行（DB の図の表 ai は一意制約 uq_n (n)・uq_nv (n, v)・uq_vn (v, n) を持つ）
    /// </summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> AutoIncrementDiffRows()
    {
        (string Shape, string[] Indexes, Action<S> Target, string[] Diff)[] shapes =
        [
            // 残る索引が無ければ、DB の並びで最初の 1 つだけを残す（先頭でない uq_vn は支えでない）
            (
                "none-remains",
                ["uq_n", "uq_nv"],
                WithoutUniques,
                ["DropUniqueConstraint ai uq=uq_nv *", "DropUniqueConstraint ai uq=uq_vn *"]
            ),
            (
                "none-remains-first-by-database-order",
                ["uq_nv", "uq_n"],
                WithoutUniques,
                ["DropUniqueConstraint ai uq=uq_n *", "DropUniqueConstraint ai uq=uq_vn *"]
            ),
            // 図が持たない一意でない索引・主キー・図に在る一意制約が残れば、全部の削除を出す
            (
                "plain-index-remains",
                ["ix_n", "uq_n", "uq_nv"],
                WithoutUniques,
                [
                    "DropUniqueConstraint ai uq=uq_n *",
                    "DropUniqueConstraint ai uq=uq_nv *",
                    "DropUniqueConstraint ai uq=uq_vn *",
                ]
            ),
            (
                "unique-remains",
                ["uq_n", "uq_nv"],
                s => s["ai"].UniqueConstraints.RemoveAll(u => u.Name != "uq_nv"),
                ["DropUniqueConstraint ai uq=uq_n *", "DropUniqueConstraint ai uq=uq_vn *"]
            ),
            // 作り直す一意制約は、作り直しの間に外れるので支えに数えない
            (
                "other-is-rebuilt",
                ["uq_n", "uq_nv"],
                s =>
                {
                    WithoutUniques(s);
                    s.Unique("ai", "uq_nv", "n", "id");
                },
                ["AlterUniqueConstraint ai uq=uq_nv *", "DropUniqueConstraint ai uq=uq_vn *"]
            ),
            // 論理の一意制約と同じ列の集合の制約は差分に出ずに残るので、支えに数える
            (
                "logical-remains",
                ["uq_n", "uq_nv"],
                s =>
                {
                    WithoutUniques(s);
                    s.Unique("ai", "uq_nv", "n", "v").IsLogical = true;
                },
                ["DropUniqueConstraint ai uq=uq_n *"]
            ),
            // 採番の列を消す図では、支えも要らない
            (
                "column-dropped",
                ["uq_n", "uq_nv"],
                WithoutAutoIncrementColumn,
                [
                    "DropColumn ai.n *",
                    "DropUniqueConstraint ai uq=uq_n *",
                    "DropUniqueConstraint ai uq=uq_nv *",
                    "DropUniqueConstraint ai uq=uq_vn *",
                ]
            ),
            // 採番の列が無ければ、今までどおり全部の削除を出す
            (
                "no-auto-increment",
                [],
                WithoutUniques,
                [
                    "DropUniqueConstraint ai uq=uq_n *",
                    "DropUniqueConstraint ai uq=uq_nv *",
                    "DropUniqueConstraint ai uq=uq_vn *",
                ]
            ),
        ];

        return shapes.Select(shape =>
            (ScenarioRow<SyncPlanExpectationInput>)
                Row(
                        $"plan-auto-increment-support-{shape.Shape}",
                        $"採番の列を支える索引の差分: {shape.Shape}（支える索引＝{string.Join("・", shape.Indexes)}）",
                        DialectNames.MySql
                    )
                    .Live(s =>
                    {
                        s.Table(
                            "ai",
                            S.Pk("id", "int"),
                            S.NotNull("n", "int"),
                            S.Nullable("v", "int")
                        );
                        s.Unique("ai", "uq_n", "n");
                        s.Unique("ai", "uq_nv", "n", "v");
                        s.Unique("ai", "uq_vn", "v", "n");

                        if (shape.Indexes.Length > 0)
                        {
                            s.AutoIncrementColumns.Add(
                                new SchemaAutoIncrementColumn("ai", "n", shape.Indexes)
                            );
                        }
                    })
                    .TargetFromLive(shape.Target)
                    .Select(RealScenarios.SelectAll)
                    .Expect(e => e.Diff.Unordered(shape.Diff))
                    .Tagged(OnlyMySqlTag("m7-su1", OnlyMySqlNeedsAutoIncrementIndex))
        );
    }

    /// <summary>採番の列 n を持つ表 ai を作る文</summary>
    private static string AutoIncrementTableSql(string primaryKey, string keys) =>
        "CREATE TABLE `ai` (`id` int NOT NULL, `n` int NOT NULL AUTO_INCREMENT, `v` int, "
        + $"PRIMARY KEY (`{primaryKey}`), {keys});";

    private static void WithoutUniques(S s) => s["ai"].UniqueConstraints.Clear();

    private static void WithoutAutoIncrementColumn(S s)
    {
        WithoutUniques(s);
        s["ai"].Columns.Remove(s.Col("ai", "n"));
    }
}
