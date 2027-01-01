using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using X = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.RealCrossDialectScenarios;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 実 DB の段の期待の行：外部キーの検査（<c>foreign_key_checks</c>）を切った MySQL で、ほかの DB の外部キーを壊す変更だけが断られる
/// </summary>
/// <remarks>
/// <para>
/// 検査を切ったサーバーは、ほかの DB から参照される表の削除と、参照される列の型の変更を通し、外部キーを壊れたまま残す。同期スクリプトは、
/// その 2 つの文の間だけ検査を入れる。今まで通っていた変更（親の表が無い外部キーを持つ表の列・ほかの DB を参照する側の列）は、通り続ける。
/// </para>
/// <para>
/// どの行も、付け直す外部キー zz_fk の子の表に、親の無い行を置く（<see cref="OrphanRow"/>）。検査の入ったセッションでは付け直せないので、
/// 文の後で元の値へ戻ること・止まった後に戻す SQL が検査の値を引き継がないことが、同じ行で分かる。
/// </para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>外部キーの検査の行を流さない方言の理由</summary>
    private const string OnlyMySqlSwitchesForeignKeyChecks =
        "外部キーの検査を切ったまま DDL を流せるサーバーの設定を持つのは MySQL だけ";

    /// <summary>ほかの DB への権限を持たない MySQL の利用者</summary>
    private const string MySqlUserWithoutOutside = "quicker_inside";

    /// <summary><see cref="MySqlUserWithoutOutside"/> のパスワード（使い捨てのコンテナの中だけで使う）</summary>
    private const string MySqlUserWithoutOutsidePassword = "inside_pw";

    /// <summary>外部キー zz_fk の子の表に、親の無い行を置く文</summary>
    private const string OrphanRow =
        "SET SESSION foreign_key_checks = 0; INSERT INTO `zz_c` (`id`, `k`) VALUES (1, 999); SET SESSION foreign_key_checks = 1;";

    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> ForeignKeyCheckRows()
    {
        const string text = "varchar(20)";
        var toId = HiddenConstraint.ForeignKey("dk_c", "fk_dk", ["v"], "dk_p", ["id"]);

        return
        [
            ForeignKeyCheckRow(
                "table-drop-refused",
                "ほかの DB から参照される表を消す",
                s =>
                {
                    KeyedTable(s, "int", "dk_p", "id");
                    KeyedTable(s, "int", "dk_k", "id");
                },
                s => KeyedTable(s, "int", "dk_k", "id"),
                r => SetUpOutsideChild(r, toId, "int"),
                refused: "Cannot drop table"
            ),
            // 参照する側の表は、権限の無い利用者には information_schema に出ない
            ForeignKeyCheckRow(
                "table-drop-refused-without-privilege",
                "ほかの DB から参照される表を、その DB の権限を持たない利用者が消す",
                s =>
                {
                    KeyedTable(s, "int", "dk_p", "id");
                    KeyedTable(s, "int", "dk_k", "id");
                },
                s => KeyedTable(s, "int", "dk_k", "id"),
                r =>
                {
                    SetUpOutsideChild(r, toId, "int");
                    r.AdminSetup(
                            $"DROP USER IF EXISTS '{MySqlUserWithoutOutside}'@'%';"
                                + $"CREATE USER '{MySqlUserWithoutOutside}'@'%' IDENTIFIED BY '{MySqlUserWithoutOutsidePassword}';"
                                + $"SET @s = CONCAT('GRANT ALL PRIVILEGES ON `', DATABASE(), '`.* TO ''{MySqlUserWithoutOutside}''@''%''');"
                                + "PREPARE s FROM @s; EXECUTE s; DEALLOCATE PREPARE s;",
                            DialectNames.MySql
                        )
                        .AdminTeardown(
                            $"DROP USER IF EXISTS '{MySqlUserWithoutOutside}'@'%';",
                            DialectNames.MySql
                        )
                        .ConnectAs(MySqlUserWithoutOutside, MySqlUserWithoutOutsidePassword);
                },
                refused: "Cannot drop table"
            ),
            ForeignKeyCheckRow(
                "referenced-length-growth-refused",
                "ほかの DB から参照される列の長さを、外部キーを張ったままでは受けない長さへ伸ばす",
                s => KeyedTable(s, text, "dk_p", "id"),
                s => WithType(s, text, "id", "varchar(300)"),
                r => SetUpOutsideChild(r, toId, text),
                refused: "Cannot change column*used in a foreign key constraint"
            ),
            ForeignKeyCheckRow(
                "referenced-length-cut-refused",
                "ほかの DB から参照される列の長さを縮める",
                s => KeyedTable(s, text, "dk_p", "id"),
                s => WithType(s, text, "id", "varchar(10)"),
                r => SetUpOutsideChild(r, toId, text),
                refused: "Cannot change column*used in a foreign key constraint"
            ),
            ForeignKeyCheckRow(
                "referenced-charset-refused",
                "ほかの DB から参照される列の文字集合だけを変える",
                s => KeyedTable(s, text, "dk_p", "id"),
                s => WithType(s, text, "id", "varchar(20) character set latin1"),
                r => SetUpOutsideChild(r, toId, text),
                refused: "Referencing column*incompatible"
            ),
            ForeignKeyCheckRow(
                "referenced-unique-column-refused",
                "ほかの DB から参照される一意制約の列の長さを伸ばす",
                s =>
                {
                    KeyedTable(s, text, "dk_p", "id");
                    s.Unique("dk_p", "uq_dk_p", "v");
                },
                s =>
                {
                    WithType(s, text, "v", "varchar(300)");
                    s.Unique("dk_p", "uq_dk_p", "v");
                },
                r =>
                    SetUpOutsideChild(
                        r,
                        HiddenConstraint.ForeignKey("dk_c", "fk_dk", ["v"], "dk_p", ["v"]),
                        text
                    ),
                refused: "Cannot change column*used in a foreign key constraint"
            ),
            ForeignKeyCheckRow(
                "referenced-second-column-refused",
                "ほかの DB から参照される複合の主キーの、2 列目の長さを伸ばす",
                s => KeyedTable(s, text, "dk_p", "id", "v"),
                s => WithType(s, text, "v", "varchar(300)", "id", "v"),
                r =>
                    SetUpOutsideChild(
                        r,
                        HiddenConstraint.ForeignKey(
                            "dk_c",
                            "fk_dk",
                            ["v", "w"],
                            "dk_p",
                            ["id", "v"]
                        ),
                        text
                    ),
                refused: "Cannot change column*used in a foreign key constraint"
            ),
            // 参照される列を変えない文は、検査を入れない
            ForeignKeyCheckRow(
                "referenced-other-column-passes",
                "ほかの DB から参照される表の、参照されない列の長さを伸ばす",
                s => KeyedTable(s, text, "dk_p", "id"),
                s => WithType(s, text, "w", "varchar(300)"),
                r => SetUpOutsideChild(r, toId, text)
            ),
            // 型の変わらない文は囲まない（検査を入れても答えは同じ）
            ForeignKeyCheckRow(
                "referenced-nullability-not-wrapped",
                "ほかの DB から参照される一意制約の列の、NULL 許容だけを変える",
                s =>
                {
                    KeyedTable(s, text, "dk_p", "id");
                    s.Unique("dk_p", "uq_dk_p", "v");
                },
                s =>
                {
                    KeyedTable(s, text, "dk_p", "id");
                    s.Unique("dk_p", "uq_dk_p", "v");
                    s.Col("dk_p", "v").IsNullable = true;
                },
                r =>
                    SetUpOutsideChild(
                        r,
                        HiddenConstraint.ForeignKey("dk_c", "fk_dk", ["v"], "dk_p", ["v"]),
                        text
                    ),
                script: e => e.Script.Absent("*REFERENCED_TABLE_NAME = 'dk_p'*")
            ),
            // ここから下の変更は、検査を入れると断られる
            // 取込は名前にドットのある表を図に入れない。同じ DB の中の外部キーには検査を入れず、今までの答えを変えない
            ForeignKeyCheckRow(
                "referenced-from-dotted-table-passes",
                "同じ DB の、名前にドットのある表から参照される列の長さを伸ばす",
                s => KeyedTable(s, text, "dk_p", "id"),
                s => WithType(s, text, "id", "varchar(300)"),
                r =>
                    r.RawSetup(
                        "CREATE TABLE `dk.c` (`id` int NOT NULL PRIMARY KEY, `v` varchar(20) NOT NULL, "
                            + "CONSTRAINT `fk_dk` FOREIGN KEY (`v`) REFERENCES `dk_p` (`id`));",
                        DialectNames.MySql
                    )
            ),
            ForeignKeyCheckRow(
                "referencing-column-passes",
                "ほかの DB の表を参照する側の列の長さを伸ばす",
                s => KeyedTable(s, text, "dk_p", "id"),
                s => WithType(s, text, "v", "varchar(300)"),
                r => SetUpOutsideParent(r, "dk_q", createsParent: true)
            ),
            ForeignKeyCheckRow(
                "missing-parent-passes",
                "親の表が無い外部キーの列の長さを伸ばす",
                s => KeyedTable(s, text, "dk_p", "id"),
                s => WithType(s, text, "v", "varchar(300)"),
                r => SetUpOutsideParent(r, "dk_q", createsParent: false)
            ),
            ForeignKeyCheckRow(
                "missing-parent-other-column-passes",
                "親の表が無い外部キーを持つ表の、ほかの列の長さを伸ばす",
                s => KeyedTable(s, text, "dk_p", "id"),
                s => WithType(s, text, "w", "varchar(300)"),
                r => SetUpOutsideParent(r, "dk_q", createsParent: false)
            ),
            ForeignKeyCheckRow(
                "value-kept-off",
                "参照されない表を消した後も、検査は切れたまま（親の無い行のある zz_fk を付け直せる）",
                TwoTables,
                s => KeyedTable(s, "int", "dk_p", "id"),
                _ => { }
            ),
            ForeignKeyCheckRow(
                "value-kept-on",
                "検査の入ったサーバーでは、参照されない表を消した後も検査は入ったまま（親の無い行のある zz_fk を付け直せない）",
                TwoTables,
                s => KeyedTable(s, "int", "dk_p", "id"),
                _ => { },
                checksOff: false
            ),
        ];

        static void TwoTables(S s)
        {
            KeyedTable(s, "int", "dk_p", "id");
            KeyedTable(s, "int", "dk_k", "id");
        }

        static void WithType(S s, string type, string column, string changed, params string[] key)
        {
            KeyedTable(s, type, "dk_p", key.Length == 0 ? ["id"] : key);
            s.Col("dk_p", column).DataType = changed;
        }
    }

    /// <summary>外部キーの検査の行 1 本（実 MySQL の段。付け直す外部キー zz_fk の組と、親の無い行を足す）</summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="live">接続先の DB の形</param>
    /// <param name="target">図の形</param>
    /// <param name="setup">ほかの DB の表と外部キーを作る文</param>
    /// <param name="refused">DB が断るエラーの断片（省けば全部が流れる）</param>
    /// <param name="checksOff">サーバーの検査を切るか</param>
    /// <param name="script">流したスクリプトへの期待（省けば見ない）</param>
    private static ScenarioRow<SyncPlanExpectationInput> ForeignKeyCheckRow(
        string shape,
        string description,
        Action<S> live,
        Action<S> target,
        Action<RealStage> setup,
        string? refused = null,
        bool checksOff = true,
        Action<ExpectationBuilder>? script = null
    ) =>
        Row(
                $"realdb-mysql-foreign-key-checks-{shape}",
                $"外部キーの検査: {description}",
                DialectNames.MySql
            )
            .Live(s =>
            {
                live(s);
                DetachedPair(s, DialectNames.MySql, changed: false);
            })
            .Target(s =>
            {
                target(s);
                DetachedPair(s, DialectNames.MySql, changed: true);
            })
            .Select(X.SelectSelectable)
            .Expect(e => e.Excluded.Empty().Refused.Empty().Warnings.Empty())
            .OnRealDatabase(r =>
            {
                if (checksOff)
                {
                    // 実行器は自分の接続を開くので、サーバーの値を切る。後片付けは、ほかの文が断られても残らないように先頭で戻す
                    r.AdminSetup("SET GLOBAL foreign_key_checks = 0;", DialectNames.MySql)
                        .AdminTeardown("SET GLOBAL foreign_key_checks = 1;", DialectNames.MySql);
                }

                setup(r);
                r.RawSetup(OrphanRow, DialectNames.MySql).RestoresAfterStop();

                if (refused is not null)
                {
                    r.ExpectsUnwarnedFailure(HiddenConstraintRefuses);
                }

                r.Expect(e =>
                {
                    script?.Invoke(e);

                    if (refused is not null)
                    {
                        ExpectStoppedAndRestored(e, refused, []);
                    }
                    else if (checksOff)
                    {
                        e.Outcome.Exact("committed").AfterDiff.Empty();
                    }
                    else
                    {
                        // zz_fk は、親の無い行を直すまで戻せない
                        e.Outcome.Exact("failed: *Cannot add or update a child row*")
                            .Missing.Exact("zz_fk FOREIGN KEY *");
                    }
                });
            })
            .Tagged(
                AllDialects
                    .Except([DialectNames.MySql])
                    .Aggregate(
                        RowTag.Ledger(OutsideForeignKeyItem),
                        (tag, dialect) => tag.Except(dialect, OnlyMySqlSwitchesForeignKeyChecks)
                    )
            );

    /// <summary>
    /// 実 MySQL の段：接続先の表 dk_p の列 v が、ほかの DB の表を参照する外部キーを張る
    /// </summary>
    /// <param name="r">実 DB の段</param>
    /// <param name="parent">参照先の表の名前</param>
    /// <param name="createsParent">参照先の表を作るか（作らないと、親の表が無い外部キーになる）</param>
    private static void SetUpOutsideParent(RealStage r, string parent, bool createsParent)
    {
        r.AdminSetup(
                $"DROP DATABASE IF EXISTS `{OutsideMySqlDatabase}`;CREATE DATABASE `{OutsideMySqlDatabase}`;"
                    + $"GRANT ALL PRIVILEGES ON `{OutsideMySqlDatabase}`.* TO 'mysql'@'%';",
                DialectNames.MySql
            )
            // dk_p の外部キーが残っているので、検査を切って消す
            .AdminTeardown(
                $"SET SESSION foreign_key_checks = 0;DROP DATABASE IF EXISTS `{OutsideMySqlDatabase}`;REVOKE ALL PRIVILEGES ON `{OutsideMySqlDatabase}`.* FROM 'mysql'@'%';",
                DialectNames.MySql
            );

        if (createsParent)
        {
            r.RawSetup(
                $"CREATE TABLE `{OutsideMySqlDatabase}`.`{parent}` (`id` varchar(20) NOT NULL PRIMARY KEY);",
                DialectNames.MySql
            );
        }

        r.RawSetup(
            "ALTER TABLE `dk_p` ADD CONSTRAINT `fk_out` FOREIGN KEY (`v`) "
                + $"REFERENCES `{OutsideMySqlDatabase}`.`{parent}` (`id`);",
            DialectNames.MySql
        );
    }
}
