using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using X = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.RealCrossDialectScenarios;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 計画の段と実 DB の段の期待の行（大文字小文字だけが違う制約名を足す同期）。同じ名前とみなす方言（SQL Server・MySQL）は名前の範囲で重なる
/// 追加を必ず断られると名指しし、別の名前とみなす方言（PostgreSQL・Oracle）は計画に残して DB が受け、取り込み直した差分が無くなる
/// </summary>
/// <remarks>
/// 比べ方の宣言は <see cref="ConstraintNameCasing"/>。どの行も DB の制約を図に残したまま、別の綴りの制約だけを足す（既定の選び方）。
/// SQLite は制約名を保存しないので、いつも計画に残る。
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>制約名の大文字小文字の行の札</summary>
    private static RowTag ConstraintNameCasingTag => RowTag.Ledger("a1-name-casing");

    /// <summary>DB が大文字小文字だけ違う 2 つの制約を既に持つ行の札（持てない方言は流さない）</summary>
    private static RowTag ConstraintNameCasingTwinTag =>
        ConstraintNameCasingTag
            .Except(
                DialectNames.SqlServer,
                "既定の照合順序の DB は大文字小文字だけ違う 2 つの制約名を持てない（名前の重なりの行が受ける）"
            )
            .Except(
                DialectNames.MySql,
                "大文字小文字だけ違う 2 つの制約名を持てない（名前の重なりの行が受ける）"
            )
            .Except(
                DialectNames.Sqlite,
                "制約名を取り込まないので、名前で組む段に DB の名前が届かない"
            );

    /// <summary>制約名の大文字小文字の行（足す制約の種類 × 重なる相手の種類 × 同じ表か）</summary>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > PlanConstraintNameCasingRows() =>
        [
            ConstraintNameCasingRow(
                "unique-like-unique-of-other-table",
                "別の表に残る一意制約 uq_cs と大文字小文字だけが違う一意制約 UQ_CS を足す",
                (s, type) =>
                {
                    s.Table("cs_a", S.Pk("id", type), S.NotNull("u", type));
                    s.Table("cs_b", S.Pk("id", type), S.NotNull("w", type));
                    s.Unique("cs_a", "uq_cs", "u");
                },
                (s, _) => s.Unique("cs_b", "UQ_CS", "w"),
                [DialectNames.SqlServer],
                "AddUniqueConstraint *",
                "NameHeld UQ_CS (cs_a.uq_cs)"
            ),
            ConstraintNameCasingRow(
                "unique-like-unique-of-same-table",
                "同じ表に残る一意制約 uq_cs と大文字小文字だけが違う一意制約 UQ_CS を足す",
                (s, type) =>
                {
                    s.Table("cs_a", S.Pk("id", type), S.NotNull("u", type), S.NotNull("w", type));
                    s.Unique("cs_a", "uq_cs", "u");
                },
                (s, _) => s.Unique("cs_a", "UQ_CS", "w"),
                [DialectNames.SqlServer, DialectNames.MySql],
                "AddUniqueConstraint *",
                "NameHeld UQ_CS (cs_a.uq_cs)"
            ),
            ConstraintNameCasingRow(
                "fk-like-fk-of-other-table",
                "別の子の表に残る外部キー fk_cs と大文字小文字だけが違う外部キー FK_CS を足す",
                (s, type) =>
                {
                    s.Table("cs_p", S.Pk("id", type));
                    s.Table("cs_a", S.Pk("id", type), S.NotNull("pid", type));
                    s.Table("cs_b", S.Pk("id", type), S.NotNull("pid", type));
                    s.Fk("cs_p", "cs_a", "fk_cs", ("id", "pid"));
                },
                (s, _) => s.Fk("cs_p", "cs_b", "FK_CS", ("id", "pid")),
                [DialectNames.SqlServer, DialectNames.MySql],
                "AddForeignKey *",
                "NameHeld FK_CS (cs_a.fk_cs)"
            ),
            ConstraintNameCasingRow(
                "fk-like-unique-of-same-table",
                "同じ表に残る一意制約 uq_cs と大文字小文字だけが違う外部キー UQ_CS を足す（種類をまたぐ）",
                (s, type) =>
                {
                    s.Table("cs_p", S.Pk("id", type));
                    s.Table("cs_a", S.Pk("id", type), S.NotNull("pid", type), S.NotNull("u", type));
                    s.Unique("cs_a", "uq_cs", "u");
                },
                (s, _) => s.Fk("cs_p", "cs_a", "UQ_CS", ("id", "pid")),
                [DialectNames.SqlServer],
                "AddForeignKey *",
                "NameHeld UQ_CS (cs_a.uq_cs)",
                mySqlShares: "ForeignKeySharesUniqueConstraintName(cs_a): UQ_CS (uq_cs)"
            ),
            ConstraintNameCasingRow(
                "new-table-unique-like-unique",
                "残る一意制約 uq_cs と大文字小文字だけが違う一意制約 UQ_CS を持つ表を足す",
                (s, type) =>
                {
                    s.Table("cs_a", S.Pk("id", type), S.NotNull("u", type));
                    s.Unique("cs_a", "uq_cs", "u");
                },
                (s, type) =>
                {
                    s.Table("cs_n", S.Pk("id", type), S.NotNull("w", type));
                    s.Unique("cs_n", "UQ_CS", "w");
                },
                [DialectNames.SqlServer],
                "AddTable *",
                "NameHeld UQ_CS (cs_a.uq_cs)"
            ),
            ConstraintNameCasingRow(
                "two-default-primary-keys",
                "既定の主キー名が大文字小文字だけ違う 2 つの表 cs x と CS_x を足す（PK_cs_x と PK_CS_x）",
                (s, type) => s.Table("cs_a", S.Pk("id", type)),
                (s, type) =>
                {
                    s.Table("cs x", S.Pk("id", type));
                    s.Table("CS_x", S.Pk("id", type));
                },
                [DialectNames.SqlServer],
                "AddTable CS_x*",
                "NameHeld PK_CS_x (cs x.PK_cs_x)",
                heldInDatabase: false
            ),
            // DB が大文字小文字だけ違う 2 つの制約を持つとき、差分は綴りまで一致する相手と組む（DB の並びと図の並びを逆にする）
            Row(
                    "diff-constraint-name-casing-changed-unique-pairs-with-same-spelling",
                    "同じ表の一意制約 UQ_CS と uq_cs のうち uq_cs の列だけを変えると、uq_cs だけの作り直しになる",
                    CaseSensitiveConstraintNameDialects
                )
                .LiveWith(w =>
                {
                    CasingTwinTable(w.Live, X.IntType(w.Capability));
                    w.Live.Unique("cs_a", "UQ_CS", "w");
                    w.Live.Unique("cs_a", "uq_cs", "u");
                })
                .TargetWith(w =>
                {
                    CasingTwinTable(w.Target, X.IntType(w.Capability));
                    w.Target.Unique("cs_a", "uq_cs", "u", "v");
                    w.Target.Unique("cs_a", "UQ_CS", "w");
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Diff.Exact(
                        "AlterUniqueConstraint cs_a uq=uq_cs * uqcols=(u,v) *replaced-uq=[* uq=uq_cs uqcols=(u)]*"
                    )
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.AfterDiff.Empty();
                    })
                )
                .Tagged(ConstraintNameCasingTwinTag),
            Row(
                    "diff-constraint-name-casing-synthesized-unique-pairs-with-same-spelling",
                    "名前の無い一意制約の合成名と大文字小文字だけ違う DB の一意制約が先に並んでも、合成名と綴りの同じ一意制約を作り直す",
                    CaseSensitiveConstraintNameDialects
                )
                .LiveWith(w =>
                {
                    CasingTwinTable(w.Live, X.IntType(w.Capability));
                    w.Live.Unique("cs_a", "uq_cs_a_w", "u");
                    w.Live.Unique("cs_a", "UQ_cs_a_w", "v");
                })
                .TargetWith(w =>
                {
                    CasingTwinTable(w.Target, X.IntType(w.Capability));
                    w.Target.Unique("cs_a", null, "w");
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Diff.Exact(
                        "AlterUniqueConstraint cs_a * uqcols=(w) *replaced-uq=[* uq=UQ_cs_a_w uqcols=(v)]*",
                        "DropUniqueConstraint cs_a uq=uq_cs_a_w * uqcols=(u)*"
                    )
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.AfterDiff.Empty();
                    })
                )
                .Tagged(ConstraintNameCasingTwinTag),
            Row(
                    "diff-constraint-name-casing-changed-foreign-keys-pair-with-same-spelling",
                    "同じ子の表の外部キー FK_CS と fk_cs の参照アクションを両方変えると、それぞれ綴りの同じ外部キーの作り直しになる（外部キーの名前が表ごとの PostgreSQL と、スキーマごとの Oracle）",
                    CaseSensitiveConstraintNameDialects
                )
                .LiveWith(w =>
                    CasingTwinForeignKeys(
                        w.Live,
                        X.IntType(w.Capability),
                        ForeignKeyReferentialAction.NoAction,
                        ("FK_CS", "w"),
                        ("fk_cs", "u")
                    )
                )
                .TargetWith(w =>
                    CasingTwinForeignKeys(
                        w.Target,
                        X.IntType(w.Capability),
                        ForeignKeyReferentialAction.Cascade,
                        ("fk_cs", "u"),
                        ("FK_CS", "w")
                    )
                )
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Diff.Exact(
                        "AlterForeignKey cs_a.u fk=fk_cs * replaced-fk=[* pairs=(id>u) *] *",
                        "AlterForeignKey cs_a.w fk=FK_CS * replaced-fk=[* pairs=(id>w) *] *"
                    )
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.AfterDiff.Empty();
                    })
                )
                .Tagged(ConstraintNameCasingTwinTag),
            // fk_cs と、fk_cs だけを支える一意制約を一緒に消す。外す文が FK_CS を外すと取り違えると、fk_cs が残るとみなして一意制約の
            // 削除を先頭へ移し、暗黙コミットの方言では通る同期を断らせる
            Row(
                    "plan-constraint-name-casing-dropped-foreign-key-is-found-by-spelling",
                    "同じ子の表の外部キー FK_CS と fk_cs のうち fk_cs と、それを支える一意制約を消すと、外部キーを先に外してどちらも消える",
                    CaseSensitiveConstraintNameDialects
                )
                .LiveWith(w =>
                {
                    CasingTwinParent(w.Live, X.IntType(w.Capability));
                    w.Live.Unique("cs_p", "uq_cs_p_code", "code");
                    w.Live.Fk("cs_p", "cs_a", "FK_CS", ("id", "w"));
                    w.Live.Fk("cs_p", "cs_a", "fk_cs", ("code", "u"));
                })
                .TargetWith(w =>
                {
                    CasingTwinParent(w.Target, X.IntType(w.Capability));
                    w.Target.Fk("cs_p", "cs_a", "FK_CS", ("id", "w"));
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Sections.Exact(
                        "DropForeignKey: DropForeignKey cs_a fk=fk_cs*",
                        "DropUniqueConstraint: *"
                    )
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.AfterDiff.Empty();
                    })
                )
                .Tagged(ConstraintNameCasingTwinTag),
            // FK_CS は列を変え、fk_cs は参照アクションだけを変える。付ける文が相手を取り違えると、fk_cs も定義を変える付け直しとみなして
            // FK_CS より後ろに並べ、既存の行で断られうる変更として余分に名指しする
            Row(
                    "plan-constraint-name-casing-readded-foreign-keys-are-ranked-by-spelling",
                    "同じ子の表の外部キー FK_CS の列と fk_cs の参照アクションを変えると、参照アクションだけを変える fk_cs を先に付け直す",
                    CaseSensitiveConstraintNameDialects
                )
                .LiveWith(w =>
                {
                    CasingTwinParent(w.Live, X.IntType(w.Capability));
                    w.Live.Fk("cs_p", "cs_a", "FK_CS", ("id", "w"));
                    w.Live.Fk("cs_p", "cs_a", "fk_cs", ("id", "u"));
                })
                .TargetWith(w =>
                {
                    CasingTwinParent(w.Target, X.IntType(w.Capability));
                    w.Target.Fk("cs_p", "cs_a", "FK_CS", ("id", "v"));
                    w.Target.Fk(
                        "cs_p",
                        "cs_a",
                        "fk_cs",
                        ForeignKeyReferentialAction.Cascade,
                        ("id", "u")
                    );
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    ExpectRiskyForeignKeyLast(
                        e,
                        "AddForeignKey cs_a.u fk=fk_cs*AddForeignKey cs_a.v fk=FK_CS*",
                        "FK_CS",
                        CaseSensitiveConstraintNameDialects
                    )
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.AfterDiff.Empty();
                    })
                )
                .Tagged(ConstraintNameCasingTwinTag),
            // 図の FK_U は DB の fk_u と綴りが違う。綴りの一致だけで引くと、FK_U を新しい外部キーとみなして fk_w より後ろに並べる
            Row(
                    "plan-constraint-name-casing-respelled-foreign-key-is-a-readd",
                    "DB と大文字小文字だけ綴りの違う外部キー FK_U の参照アクションを変えると、付け直しとして、列を変える fk_w より先に付ける",
                    [.. AllDialects.Except([DialectNames.Sqlite])]
                )
                .LiveWith(w =>
                {
                    CasingTwinParent(w.Live, X.IntType(w.Capability));
                    w.Live.Fk("cs_p", "cs_a", "fk_w", ("id", "w"));
                    w.Live.Fk("cs_p", "cs_a", "fk_u", ("id", "u"));
                })
                .TargetWith(w =>
                {
                    CasingTwinParent(w.Target, X.IntType(w.Capability));
                    w.Target.Fk("cs_p", "cs_a", "fk_w", ("id", "v"));
                    w.Target.Fk(
                        "cs_p",
                        "cs_a",
                        "FK_U",
                        ForeignKeyReferentialAction.Cascade,
                        ("id", "u")
                    );
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    ExpectRiskyForeignKeyLast(
                        e,
                        "AddForeignKey cs_a.u fk=FK_U*AddForeignKey cs_a.v fk=fk_w*",
                        "fk_w",
                        [.. AllDialects.Except([DialectNames.Sqlite])]
                    )
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.AfterDiff.Empty();
                    })
                )
                .Tagged(
                    ConstraintNameCasingTag.Except(
                        DialectNames.Sqlite,
                        "再構築の方言で外部キーを付ける文が無く、制約名も保存しない"
                    )
                ),
        ];

    /// <summary>大文字小文字だけが違う制約名を DB が 2 つ持てる方言</summary>
    private static string[] CaseSensitiveConstraintNameDialects =>
        [DialectNames.PostgreSql, DialectNames.Oracle];

    /// <summary>列 <c>u</c>・<c>v</c>・<c>w</c> を持つ表 <c>cs_a</c></summary>
    private static void CasingTwinTable(ExpectationSchema schema, string type) =>
        schema.Table(
            "cs_a",
            S.Pk("id", type),
            S.NotNull("u", type),
            S.NotNull("v", type),
            S.NotNull("w", type)
        );

    /// <summary>
    /// 列を変える外部キー <paramref name="risky"/> だけを、暗黙コミットの方言（Oracle・MySQL）が最後に付け、断られうる変更として名指しする
    /// </summary>
    /// <param name="e">期待</param>
    /// <param name="adds">暗黙コミットの方言が外部キーを付ける文の並び</param>
    /// <param name="risky">列を変える外部キーの名前</param>
    /// <param name="dialects">行の方言</param>
    /// <remarks>DDL をトランザクションで流す方言は、失敗が巻き戻るので並べ替えず、名指しもしない。</remarks>
    private static void ExpectRiskyForeignKeyLast(
        ExpectationBuilder e,
        string adds,
        string risky,
        IEnumerable<string> dialects
    )
    {
        foreach (var dialect in dialects)
        {
            e.For(
                dialect,
                x =>
                {
                    if (dialect is DialectNames.Oracle or DialectNames.MySql)
                    {
                        x.Sections.Exact("DropForeignKey: *", "AddForeignKey: " + adds);
                        x.Warnings.Exact(
                            $"ConstraintRebuildAroundRowDependentChange(cs_a): {risky} *"
                        );
                    }
                    else
                    {
                        x.Sections.Exact("DropForeignKey: *", "AddForeignKey: *");
                        x.Warnings.Empty();
                    }
                }
            );
        }
    }

    /// <summary>列 <c>code</c> を持つ親の表 <c>cs_p</c> と、子の表 <c>cs_a</c>（<see cref="CasingTwinTable"/>）</summary>
    private static void CasingTwinParent(ExpectationSchema schema, string type)
    {
        schema.Table("cs_p", S.Pk("id", type), S.NotNull("code", type));
        CasingTwinTable(schema, type);
    }

    /// <summary>表 <c>cs_p</c> を参照する <c>cs_a</c> の外部キーを、渡した並びで張る</summary>
    private static void CasingTwinForeignKeys(
        ExpectationSchema schema,
        string type,
        ForeignKeyReferentialAction onDelete,
        params (string Name, string Column)[] foreignKeys
    )
    {
        schema.Table("cs_p", S.Pk("id", type));
        CasingTwinTable(schema, type);

        foreach (var (name, column) in foreignKeys)
        {
            schema.Fk("cs_p", "cs_a", name, onDelete, ("id", column));
        }
    }

    /// <summary>大文字小文字だけが違う制約名の行 1 本（網の段と実 DB の段）</summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="live">DB の形（列の型を受け取る）</param>
    /// <param name="add">DB の形へ足す分（列の型を受け取る）</param>
    /// <param name="colliding">大文字小文字だけの違いを同じ名前とみなし、名前の範囲でも重なる方言</param>
    /// <param name="refusedItem">重なる方言で DB が断る項目</param>
    /// <param name="refused">重なる方言の断られる理由（<see cref="ExpectRefused"/>）</param>
    /// <param name="heldInDatabase">相手が DB にあるか（図の中の 2 つの追加どうしなら偽）</param>
    /// <param name="mySqlShares">
    /// MySQL が、断られることがあると知らせる警告（同じ表の外部キーと一意制約の重なりのほかは <c>null</c>。DB は外部キーの列の索引を同じ名前で
    /// 作ろうとして断る）
    /// </param>
    private static ScenarioRow<SyncPlanExpectationInput> ConstraintNameCasingRow(
        string shape,
        string description,
        Action<ExpectationSchema, string> live,
        Action<ExpectationSchema, string> add,
        string[] colliding,
        string refusedItem,
        string refused,
        bool heldInDatabase = true,
        string? mySqlShares = null
    ) =>
        Row(
                $"plan-constraint-name-casing-{shape}",
                $"制約名の大文字小文字: {description}。同じ名前とみなす方言だけが必ず断られると名指しし、ほかの方言は足して差分が無くなる",
                AllDialects
            )
            .LiveWith(w => live(w.Live, X.IntType(w.Capability)))
            .TargetWith(w =>
            {
                live(w.Target, X.IntType(w.Capability));
                add(w.Target, X.IntType(w.Capability));
            })
            .Select(X.SelectHeldAdditions)
            .Expect(e =>
            {
                foreach (var dialect in AllDialects)
                {
                    e.For(
                        dialect,
                        x =>
                        {
                            if (colliding.Contains(dialect))
                            {
                                ExpectRefused(x, refusedItem, refused, heldInDatabase);
                                return;
                            }

                            x.Excluded.Empty().Refused.Empty();

                            // MySQL の同じ表の外部キーと一意制約の重なりは、初めは選ばず、選べば断られることがあると知らせる
                            if (dialect == DialectNames.MySql && mySqlShares is not null)
                            {
                                x.Holds.Contains($"{refusedItem}: {refused} waits=[*]")
                                    .Warnings.Single(mySqlShares);
                                return;
                            }

                            x.Holds.Empty()
                                .Warnings.Absent("ForeignKeySharesUniqueConstraintName*");
                        }
                    );
                }
            })
            .OnRealDatabase(r =>
                r.Expect(e =>
                    ExpectOutcomeByCollision(
                        e,
                        mySqlShares is null ? colliding : [.. colliding, DialectNames.MySql],
                        x => x.AfterDiff.Empty()
                    )
                )
            )
            .Tagged(ConstraintNameCasingTag);
}
