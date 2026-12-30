using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using X = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.RealCrossDialectScenarios;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 計画の段と実 DB の段の期待の行（新しい側を DB が断る外部キーの作り直し）。古い外部キーは DB に残り、同じ同期で名前が空く形では作り直しが通る
/// </summary>
/// <remarks>
/// 暗黙コミットの方言は、古い外部キーを外した後に新しい側が断られると、外部キーを失ったまま止まるので、断ると分かっている作り直しは古い外部キーを外さずに止まる。
/// どの行も、流した後の DB に古い外部キーか新しい外部キーのちょうど一方が在ることを見る。Oracle は大文字小文字だけ違う名前を別の名前とみなすので、綴りだけを変える作り直しの古い側を
/// 残したまま新しい側が付くと 2 本になる。
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>古い側が残る行の札</summary>
    private static RowTag KeptOldSideTag =>
        RowTag.Reason(
            RowTagKind.NewFeature,
            "断られる変更を外さずに流す同期で、作り直しの古い側を失わないことを確かめる（5 方言）"
        );

    /// <summary>大文字小文字だけ違う 2 つの外部キーの名前を DB が既に持つ行の札</summary>
    private static RowTag KeptOldSideTwinTag =>
        KeptOldSideTag
            .Except(
                DialectNames.SqlServer,
                "既定の照合順序の DB は大文字小文字だけ違う 2 つの制約名を持てない（名前の重なりの行が受ける）"
            )
            .Except(
                DialectNames.MySql,
                "大文字小文字だけ違う 2 つの外部キーの名前を持てない（名前の重なりの行が受ける）"
            )
            .Except(
                DialectNames.Sqlite,
                "制約名を取り込まないので、名前で組む段に DB の名前が届かない"
            );

    /// <summary>新しい側を DB が断る外部キーの作り直しの行</summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> KeptOldSideRows() =>
        [
            RefusedRebuildRow(
                "refused-types",
                "文字列の親の列へ付け替える外部キーの作り直し（子の列は整数）",
                "fk_ko"
            ),
            RefusedRebuildRow(
                "respelled-refused-types",
                "名前の大文字小文字も変えて、文字列の親の列へ付け替える外部キーの作り直し（子の列は整数）",
                "FK_KO"
            ),
            UncertainRebuildRow(),
            RespelledRebuildRow(
                "name-freed-by-table-drop",
                "FK_CS を持つ表を同じ同期で消す",
                s => { },
                (s, type) => { }
            ),
            RespelledRebuildRow(
                "name-freed-by-column-drop",
                "FK_CS の子の列を同じ同期で消す",
                s => { },
                (s, type) => s.Table("cs_b", S.Pk("id", type), S.NotNull("x", type))
            ),
            RespelledRebuildRow(
                "name-freed-by-other-rebuild",
                "FK_CS を同じ同期で fk_cs へ作り直す（2 つの名前が入れ替わる）",
                s => s.Fk("cs_p", "cs_b", "fk_cs", ("id", "x")),
                (s, type) =>
                    s.Table("cs_b", S.Pk("id", type), S.NotNull("w", type), S.NotNull("x", type))
            ),
            RespelledRebuildRow(
                "name-held-by-unselected-drop",
                "FK_CS を図から消し、その削除を選ばない（名前が DB に残る）",
                s => { },
                (s, type) =>
                    s.Table("cs_b", S.Pk("id", type), S.NotNull("w", type), S.NotNull("x", type)),
                unselected: SchemaDiffKind.DropForeignKey
            ),
        ];

    /// <summary>両端の型を DB が断る外部キーの作り直しの行</summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="newName">図の外部キーの名前（DB の名前は <c>fk_ko</c>）</param>
    private static ScenarioRow<SyncPlanExpectationInput> RefusedRebuildRow(
        string shape,
        string description,
        string newName
    )
    {
        return Row(
                $"plan-kept-old-side-{shape}",
                $"古い側が残る: {description}は必ず断られると名指しし、古い外部キーが DB に残る（外部キーの型を見ない SQLite は付け替える）",
                AllDialects
            )
            .LiveWith(w =>
            {
                Tables(w.Live, w.Capability);
                w.Live.Fk("ko_p", "ko_c", "fk_ko", ("id", "v"));
            })
            .TargetWith(w =>
            {
                Tables(w.Target, w.Capability);
                w.Target.Fk("ko_q", "ko_c", newName, ("code", "v"));
            })
            .Select(X.SelectSelectable)
            .Expect(e =>
            {
                e.Excluded.Empty().For(DialectNames.Sqlite, x => x.Refused.Empty());

                foreach (var dialect in AllDialects.Except([DialectNames.Sqlite]))
                {
                    // DDL が暗黙コミットされる方言だけが、古い外部キーを外す文を計画に入れない
                    e.For(
                        dialect,
                        x =>
                            x.Refused.Exact(
                                    $"AlterForeignKey ko_c*: TypesRefused {newName} (ko_c.v * > ko_q.code *)"
                                )
                                .Sections.Count(
                                    "DropForeignKey: *",
                                    RollsBackOnFailure(dialect) ? 1 : 0
                                )
                    );
                }
            })
            .OnRealDatabase(r =>
                r.Setup(X.Insert(DialectNames.Sqlite, "ko_q", ["code"], "'1'"), DialectNames.Sqlite)
                    // SQLite は型の違う外部キーを受け、親と同じ値の子の行を通し、親に無い値の子の行を断る
                    .Query(
                        "witness-matching-row",
                        X.Insert(DialectNames.Sqlite, "ko_c", ["id", "v"], "1, 1"),
                        DialectNames.Sqlite
                    )
                    .Query(
                        "witness-orphan-row",
                        X.Insert(DialectNames.Sqlite, "ko_c", ["id", "v"], "2, 2"),
                        DialectNames.Sqlite
                    )
                    .Expect(e =>
                    {
                        foreach (var dialect in AllDialects.Except([DialectNames.Sqlite]))
                        {
                            e.For(dialect, x => x.Outcome.Exact("failed: *").Unchanged());
                        }

                        e.For(
                            DialectNames.Sqlite,
                            x =>
                                x.Outcome.Exact("committed")
                                    .AfterDiff.Empty()
                                    .Probe("witness-matching-row")
                                    .Empty()
                                    .Probe("witness-orphan-row")
                                    .Exact("error SqliteException: SQLite Error 19: *")
                        );
                    })
            )
            .Tagged(KeptOldSideTag);

        static void Tables(ExpectationSchema schema, string dialect)
        {
            var type = X.IntType(dialect);
            schema.Table("ko_p", S.Pk("id", type));
            schema.Table("ko_q", S.Pk("code", TextType(dialect)));
            schema.Table("ko_c", S.Pk("id", type), S.NotNull("v", type));
        }
    }

    /// <summary>
    /// 新しい側の両端の型を DB が受けるか分からず、子の列の型の変更で古い側も付け直せなくなる作り直しの行（DDL が暗黙コミットされる方言）
    /// </summary>
    private static ScenarioRow<SyncPlanExpectationInput> UncertainRebuildRow()
    {
        string[] dialects = [DialectNames.MySql, DialectNames.Oracle];

        return Row(
                "plan-kept-old-side-unknown-types-changed-with-child",
                "古い側が残る: 子の列の型を変え、受けるか分からない型の親へ付け替える作り直しは、古い外部キーを外さない（新しい側が断られると、どちらも付けられない）",
                dialects
            )
            .LiveWith(w =>
            {
                Tables(w.Live, w.Capability, X.IntType(w.Capability));
                w.Live.Fk("ko_p", "ko_c", "fk_ko", ("id", "v"));
            })
            .TargetWith(w =>
            {
                Tables(w.Target, w.Capability, Types(w.Capability).Child);
                w.Target.Fk("ko_q", "ko_c", "fk_ko", ("code", "v"));
            })
            .Select(X.SelectSelectable)
            .Expect(e =>
                e.Excluded.Empty()
                    .Sections.Absent("DropForeignKey*")
                    // Oracle は、外部キーを張ったまま NUMBER の親を参照する列を RAW へ変える答えを測っていない
                    .For(
                        DialectNames.Oracle,
                        x => x.Refused.Exact("AlterForeignKey ko_c*: ReplacedConstraintKept *")
                    )
                    .For(
                        DialectNames.MySql,
                        x =>
                            x.Refused.Unordered(
                                "AlterColumn ko_c.v: ColumnHeldByForeignKey * (ko_c.fk_ko > *)",
                                "AlterForeignKey ko_c*: ReplacedConstraintKept *"
                            )
                    )
            )
            .OnRealDatabase(r => r.Expect(e => e.Outcome.Exact("failed: *").Unchanged()))
            .Tagged(
                KeptOldSideTag
                    .Except(DialectNames.SqlServer, "同期が 1 つのトランザクションで巻き戻る")
                    .Except(DialectNames.PostgreSql, "同期が 1 つのトランザクションで巻き戻る")
                    .Except(DialectNames.Sqlite, "同期が 1 つのトランザクションで巻き戻る")
            );

        static (string Child, string Parent) Types(string dialect) =>
            dialect == DialectNames.MySql ? ("bit(8)", "bit(6)") : ("RAW(16)", "DATE");

        static void Tables(ExpectationSchema schema, string dialect, string childType)
        {
            var type = X.IntType(dialect);
            schema.Table("ko_p", S.Pk("id", type));
            schema.Table("ko_q", S.Pk("code", Types(dialect).Parent));
            schema.Table("ko_c", S.Pk("id", type), S.NotNull("v", childType));
        }
    }

    /// <summary>
    /// 表 <c>cs_a</c> の外部キー <c>fk_cs</c> を、列も変えて <c>FK_CS</c> へ作り直す行。DB では表 <c>cs_b</c> が <c>FK_CS</c> を持つ
    /// </summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="targetForeignKeys">図の <c>cs_b</c> の外部キー</param>
    /// <param name="targetTable">図の <c>cs_b</c>（消す形では何もしない）</param>
    /// <param name="unselected">選ばない変更の種類（無ければ全部を選ぶ）</param>
    private static ScenarioRow<SyncPlanExpectationInput> RespelledRebuildRow(
        string shape,
        string description,
        Action<ExpectationSchema> targetForeignKeys,
        Action<ExpectationSchema, string> targetTable,
        SchemaDiffKind? unselected = null
    )
    {
        // 外部キーの名前の範囲が表の中の PostgreSQL は、cs_b の名前が残っていても作り直せる
        var held = unselected is null ? [] : new[] { DialectNames.Oracle };

        return Row(
                $"plan-kept-old-side-{shape}",
                $"綴りだけを変えた名前の作り直し: fk_cs を列も変えて FK_CS へ作り直し、{description}",
                CaseSensitiveConstraintNameDialects
            )
            .LiveWith(w =>
            {
                var type = X.IntType(w.Capability);
                w.Live.Table("cs_p", S.Pk("id", type));
                CasingTwinTable(w.Live, type);
                w.Live.Table("cs_b", S.Pk("id", type), S.NotNull("w", type), S.NotNull("x", type));
                w.Live.Fk("cs_p", "cs_a", "fk_cs", ("id", "u"));
                w.Live.Fk("cs_p", "cs_b", "FK_CS", ("id", "w"));
            })
            .TargetWith(w =>
            {
                var type = X.IntType(w.Capability);
                w.Target.Table("cs_p", S.Pk("id", type));
                CasingTwinTable(w.Target, type);
                targetTable(w.Target, type);
                w.Target.Fk("cs_p", "cs_a", "FK_CS", ("id", "v"));
                targetForeignKeys(w.Target);
            })
            .Select(items =>
            {
                X.SelectSelectable(items);

                foreach (var item in items.Where(i => i.Kind == unselected))
                {
                    item.IsSelected = false;
                }
            })
            .Expect(e =>
            {
                foreach (var dialect in CaseSensitiveConstraintNameDialects)
                {
                    e.For(
                        dialect,
                        x =>
                        {
                            x.Excluded.Empty();

                            if (held.Contains(dialect))
                            {
                                x.Refused.Exact(
                                        "AlterForeignKey cs_a*: NameHeld FK_CS (cs_b.FK_CS)"
                                    )
                                    .Sections.Absent("DropForeignKey: *");
                                return;
                            }

                            x.Refused.Empty()
                                .Sections.Contains(
                                    "AddForeignKey: *AddForeignKey cs_a.v fk=FK_CS*"
                                );
                        }
                    );
                }
            })
            .OnRealDatabase(r =>
                r.Expect(e =>
                {
                    foreach (var dialect in CaseSensitiveConstraintNameDialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                x.Outcome.Exact(held.Contains(dialect) ? "failed: *" : "committed");

                                if (held.Contains(dialect))
                                {
                                    x.Unchanged();
                                }
                                else if (unselected is not null)
                                {
                                    x.AfterDiff.Exact("DropForeignKey cs_b*");
                                }
                                else
                                {
                                    x.AfterDiff.Empty();
                                }

                                // 古い側を残したまま新しい側が付くと 2 本になる
                                x.After.Count("fk cs_a *", 1);
                            }
                        );
                    }
                })
            )
            .Tagged(KeptOldSideTwinTag);
    }
}
