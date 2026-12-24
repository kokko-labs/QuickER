using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using X = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.RealCrossDialectScenarios;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 計画の段と実 DB の段の期待の行（同期が作る主キーどうしの既定の名前が、主キーの名前がスキーマで重なれない方言で同じになるとき、
/// 先に流れる主キーを残し、後ろの表の追加・主キーの変更を外して名指しする）
/// </summary>
/// <remarks>
/// <para>既定の主キー名は <c>PK_{SafeName(表)}</c> なので、<c>pkn x</c> と <c>pkn_x</c>、SQL Server の <c>dbo.pkq</c> と
/// <c>dbo_pkq</c> は同じ名前になる。SQL Server・PostgreSQL・Oracle は 2 つ目の主キーの作成を断り（暗黙コミットの Oracle は前の文が
/// 適用されたまま残る）、主キーの名前がいつも PRIMARY の MySQL と制約名を保存しない SQLite は両方を作る。</para>
/// <para>修飾の無い表名のスキーマは宣言 <see cref="SyncDialectCapabilities.UnqualifiedTableSchema"/> で読む（SQL Server は dbo・
/// PostgreSQL は public、Oracle は修飾の無い名前をどのスキーマとも同じとみなす＝保守側（除外））。</para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>既定の主キー名が重なれない方言（主キーの名前の範囲がスキーマの中）</summary>
    /// <remarks>表は静的な初期化で行を組むときに期待を読むので、ファイルをまたぐ静的なフィールドの初期化の順に依らないプロパティにする。</remarks>
    private static string[] DefaultPrimaryKeyNameCollidingDialects =>
        [DialectNames.SqlServer, DialectNames.PostgreSql, DialectNames.Oracle];

    /// <summary>既定の主キー名の重なりの行の札</summary>
    private static RowTag DefaultPrimaryKeyNameTag => RowTag.Ledger("g2-default-pk-name");

    /// <summary>既定の主キー名の重なりの行（網の 10 行と、そのうち実 DB の段を持つ 4 行）</summary>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > PlanDefaultPrimaryKeyNameRows() =>
        [
            Row(
                    "plan-default-pk-name-collision-two-added-tables-keeps-first",
                    "既定の主キー名: 表 pkn x と pkn_x を足す（既定の主キー名はどちらも PK_pkn_x）。名前の重なれない方言では後ろの表の追加を外して名指しし、MySQL・SQLite は両方を足す",
                    AllDialects
                )
                .LiveWith(w => DefaultPrimaryKeyNameScenarios.SpareLive(w.Live, w.Capability))
                .TargetWith(w =>
                    DefaultPrimaryKeyNameScenarios.TwoAddedTablesTarget(
                        w.Target,
                        w.Capability,
                        "pkn x",
                        "pkn_x"
                    )
                )
                .Expect(e =>
                    ExpectCollision(
                        e,
                        DefaultPrimaryKeyNameCollidingDialects,
                        ["AddTable pkn_x"],
                        ["ConstraintNameCollision(pkn_x): PK_pkn_x (pkn x)"]
                    )
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");

                        foreach (var dialect in AllDialects)
                        {
                            e.For(
                                dialect,
                                x =>
                                {
                                    if (DefaultPrimaryKeyNameCollidingDialects.Contains(dialect))
                                    {
                                        x.After.Contains("table pkn x");
                                        x.After.Absent("table pkn_x");
                                        return;
                                    }

                                    x.After.Contains("table pkn x");
                                    x.After.Contains("table pkn_x");
                                }
                            );
                        }
                    })
                )
                .Tagged(DefaultPrimaryKeyNameTag),
            Row(
                    "plan-default-pk-name-collision-pk-change-and-added-table-keeps-table",
                    "既定の主キー名: 主キーの無い DB の表 pkn_k に主キーを付け、表 pkn k を足す（既定の主キー名はどちらも PK_pkn_k）。名前の重なれない方言では、表の追加が先に流れるので、主キーの変更を外して名指しする",
                    AllDialects
                )
                .LiveWith(w => DefaultPrimaryKeyNameScenarios.KeylessLive(w.Live, w.Capability))
                .TargetWith(w =>
                    DefaultPrimaryKeyNameScenarios.KeylessGetsKeyTarget(w.Target, w.Capability)
                )
                .Select(X.SelectSelectable)
                .Expect(e =>
                    ExpectCollision(
                        e,
                        DefaultPrimaryKeyNameCollidingDialects,
                        ["AlterPrimaryKey pkn_k"],
                        ["ConstraintNameCollision(pkn_k): PK_pkn_k (pkn k)"]
                    )
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");

                        foreach (var dialect in AllDialects)
                        {
                            e.For(
                                dialect,
                                x =>
                                {
                                    x.After.Contains("pk pkn k (id)");
                                    x.After.Count("table pkn*", 2);

                                    if (DefaultPrimaryKeyNameCollidingDialects.Contains(dialect))
                                    {
                                        x.After.Absent("pk pkn_k (id)");
                                        return;
                                    }

                                    x.After.Contains("pk pkn_k (id)");
                                }
                            );
                        }
                    })
                )
                .Tagged(DefaultPrimaryKeyNameTag),
            Row(
                    "plan-default-pk-name-collision-excluded-table-takes-its-dependents",
                    "既定の主キー名: 表 pkn y と pkn_y と、pkn_y を参照する表 pkn_c を足す。名前の重なれない方言では pkn_y の追加を外し、それを前提にする外部キーの追加も外して名指しする",
                    AllDialects
                )
                .LiveWith(w => DefaultPrimaryKeyNameScenarios.SpareLive(w.Live, w.Capability))
                .TargetWith(w =>
                    DefaultPrimaryKeyNameScenarios.DependentChildTarget(w.Target, w.Capability)
                )
                .Expect(e =>
                    ExpectCollision(
                        e,
                        DefaultPrimaryKeyNameCollidingDialects,
                        ["AddTable pkn_y", "AddForeignKey *"],
                        [
                            "ConstraintNameCollision(pkn_y): PK_pkn_y (pkn y)",
                            "SelectedItemRequiresUnselectedItem(pkn_c): *",
                        ]
                    )
                )
                .Tagged(DefaultPrimaryKeyNameTag),
            Row(
                    "plan-default-pk-name-collision-qualified-and-unqualified-in-default-schema",
                    "既定の主キー名: 既定のスキーマで修飾した表（SQL Server の dbo.pkq・PostgreSQL の public.pkq・ほかは sa.pkq）と、修飾の無い {スキーマ}_pkq を足す。修飾の無い名前は既定のスキーマの表なので、名前の重なれない方言では後ろの表の追加を外す（DDL の入口は修飾の無い名前のスキーマを知らないので断らない）",
                    AllDialects
                )
                .LiveWith(w => DefaultPrimaryKeyNameScenarios.SpareLive(w.Live, w.Capability))
                .TargetWith(w =>
                    DefaultPrimaryKeyNameScenarios.TwoAddedTablesTarget(
                        w.Target,
                        w.Capability,
                        NameCollisionScenarios.DefaultSchemaQualified(w.Capability, "pkq"),
                        NameCollisionScenarios
                            .DefaultSchemaQualified(w.Capability, "pkq")
                            .Replace('.', '_')
                    )
                )
                .Expect(e =>
                {
                    foreach (var dialect in AllDialects)
                    {
                        var qualified = NameCollisionScenarios.DefaultSchemaQualified(
                            dialect,
                            "pkq"
                        );
                        var unqualified = qualified.Replace('.', '_');
                        e.For(
                            dialect,
                            x =>
                            {
                                if (DefaultPrimaryKeyNameCollidingDialects.Contains(dialect))
                                {
                                    x.Excluded.Exact($"AddTable {unqualified}")
                                        .Warnings.Exact(
                                            $"ConstraintNameCollision({unqualified}): PK_{unqualified} ({qualified})"
                                        );
                                    return;
                                }

                                x.Excluded.Empty().Warnings.Absent("ConstraintNameCollision*");
                            }
                        );
                    }
                })
                .Tagged(DefaultPrimaryKeyNameTag),
            Row(
                    "plan-default-pk-name-in-other-schema-collides-only-where-schema-is-unknown",
                    "既定の主キー名: 別のスキーマの表 sa.pko と、修飾の無い sa_pko を足す（既定の主キー名はどちらも PK_sa_pko）。修飾の無い名前を dbo・public とみなす SQL Server・PostgreSQL は重ならないので外さず、既定のスキーマの名前を図が持たない Oracle だけが保守側（除外）に外す",
                    AllDialects
                )
                .LiveWith(w => DefaultPrimaryKeyNameScenarios.SpareLive(w.Live, w.Capability))
                .TargetWith(w =>
                    DefaultPrimaryKeyNameScenarios.TwoAddedTablesTarget(
                        w.Target,
                        w.Capability,
                        "sa.pko",
                        "sa_pko"
                    )
                )
                .Expect(e =>
                    ExpectCollision(
                        e,
                        [DialectNames.Oracle],
                        ["AddTable sa_pko"],
                        ["ConstraintNameCollision(sa_pko): PK_sa_pko (sa.pko)"]
                    )
                )
                .Tagged(DefaultPrimaryKeyNameTag),
            Row(
                    "plan-default-pk-name-collision-ignores-items-creating-no-primary-key",
                    "既定の主キー名: 主キーの無い表 pkn e と主キーのある表 pkn_e をこの順に足す。主キーの無い表の追加は既定の主キー名を作らないので、どの方言でも何も外さない",
                    AllDialects
                )
                .LiveWith(w => DefaultPrimaryKeyNameScenarios.SpareLive(w.Live, w.Capability))
                .TargetWith(w =>
                    DefaultPrimaryKeyNameScenarios.KeylessThenKeyedTarget(w.Target, w.Capability)
                )
                .Expect(e => ExpectCollision(e, [], [], []))
                .Tagged(DefaultPrimaryKeyNameTag),
            Row(
                    "plan-default-pk-name-collision-keeps-candidate-surviving-the-dropped-column",
                    "既定の主キー名（道 1）: DB の表 pkn_t の主キー (id, c) と c の一意制約 uq_pkn_d を持ち、表 pkn d（c の一意制約 uq_pkn_d）と pkn_d をこの順に足して pkn_t から c を消す（主キーの変更と一意制約の削除は選ばない）。c の削除が依存の除外で外れて uq_pkn_d が残り、pkn d の追加が後の周の名前の重なりで外れるので、pkn_d の追加は外さずに作る。項目の順で先の pkn d を残して pkn_d を外すと、重なる相手の無い外しすぎが残る",
                    AllDialects
                )
                .LiveWith(w =>
                    DefaultPrimaryKeyNameScenarios.KeyColumnUniqueLive(
                        w.Live,
                        w.Capability,
                        "pkn_t",
                        "uq_pkn_d"
                    )
                )
                .TargetWith(w =>
                    DefaultPrimaryKeyNameScenarios.DroppedColumnTarget(w.Target, w.Capability)
                )
                .Select(items =>
                {
                    X.SelectSelectable(items);

                    foreach (
                        var item in items.Where(i =>
                            i.Kind
                                is SchemaDiffKind.AlterPrimaryKey
                                    or SchemaDiffKind.DropUniqueConstraint
                        )
                    )
                    {
                        item.IsSelected = false;
                    }
                })
                .Expect(e =>
                {
                    foreach (var dialect in AllDialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                x.Warnings.Absent("ConstraintNameCollision*");

                                if (DefaultPrimaryKeyNameCollidingDialects.Contains(dialect))
                                {
                                    x.Excluded.Exact("DropColumn pkn_t.c", "AddTable pkn d")
                                        .Warnings.Exact(
                                            "SelectedItemRequiresUnselectedItem(pkn_t): c (PRIMARY KEY)",
                                            "SelectedItemRequiresUnselectedItem(pkn d): uq_pkn_d (pkn_t.uq_pkn_d)"
                                        );
                                    return;
                                }

                                x.Excluded.Exact("DropColumn pkn_t.c")
                                    .Warnings.Exact(
                                        "SelectedItemRequiresUnselectedItem(pkn_t): c (PRIMARY KEY)"
                                    );
                            }
                        );
                    }
                })
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");

                        foreach (var dialect in AllDialects)
                        {
                            e.For(
                                dialect,
                                x =>
                                {
                                    x.After.Contains("table pkn_d");
                                    x.After.Contains("pk pkn_t (id,c)");

                                    if (DefaultPrimaryKeyNameCollidingDialects.Contains(dialect))
                                    {
                                        x.After.Count("table pkn*", 2);
                                        return;
                                    }

                                    x.After.Count("table pkn*", 3);
                                }
                            );
                        }
                    })
                )
                .Tagged(DefaultPrimaryKeyNameTag),
            Row(
                    "plan-default-pk-name-collision-puts-back-withdrawal-of-other-group",
                    "既定の主キー名（組をまたぐ形・Oracle の道）: 主キーの無い DB の表 pkn_y の u に一意制約 uq_pkn_g を持ち、表 pkn x（c の一意制約 uq_pkn_g）・pkn_x・pkn y をこの順に足して pkn_y に主キー u を付ける（全部を選ぶ）。Oracle では主キーが uq_pkn_g を置き換えるときだけ pkn x が生き残る。組 PK_pkn_x では pkn x を残して pkn_x を外し、組 PK_pkn_y では pkn y を残して主キーの変更を外すので pkn x が後の周で外れる。外し終えた後に pkn_x を戻して作る",
                    AllDialects
                )
                .LiveWith(w =>
                    DefaultPrimaryKeyNameScenarios.KeylessUniqueLive(w.Live, w.Capability)
                )
                .TargetWith(w =>
                    DefaultPrimaryKeyNameScenarios.CrossGroupTarget(w.Target, w.Capability)
                )
                .Select(X.SelectSelectable)
                .Expect(e =>
                {
                    e.For(
                        DialectNames.Oracle,
                        x =>
                            x.Excluded.Exact("AlterPrimaryKey pkn_y", "AddTable pkn x")
                                .Warnings.Exact(
                                    "ConstraintNameCollision(pkn_y): PK_pkn_y (pkn y)",
                                    "SelectedItemRequiresUnselectedItem(pkn x): uq_pkn_g (pkn_y.uq_pkn_g)"
                                )
                    );
                    e.For(
                        DialectNames.SqlServer,
                        x =>
                            x.Excluded.Exact("AddTable pkn x", "AlterPrimaryKey pkn_y")
                                .Warnings.Exact(
                                    "SelectedItemRequiresUnselectedItem(pkn x): uq_pkn_g (pkn_y.uq_pkn_g)",
                                    "ConstraintNameCollision(pkn_y): PK_pkn_y (pkn y)"
                                )
                    );
                    e.For(
                        DialectNames.PostgreSql,
                        x =>
                            x.Excluded.Exact("AddTable pkn x", "AlterPrimaryKey pkn_y")
                                .Warnings.Exact(
                                    "SelectedItemRequiresUnselectedItem(pkn x): uq_pkn_g (pkn_y.uq_pkn_g)",
                                    "ConstraintNameCollision(pkn_y): PK_pkn_y (pkn y)"
                                )
                    );

                    foreach (var dialect in new[] { DialectNames.MySql, DialectNames.Sqlite })
                    {
                        e.For(
                            dialect,
                            x => x.Excluded.Empty().Warnings.Absent("ConstraintNameCollision*")
                        );
                    }
                })
                .Tagged(DefaultPrimaryKeyNameTag),
            Row(
                    "plan-default-pk-name-collision-oracle-keeps-candidate-replacing-the-unique",
                    "既定の主キー名（Oracle だけの道）: DB の表 pkn_o(id, u) の主キー id（既定名でない名前 pk_pkn_o_old）と u の一意制約 uq_pkn_o を持ち、表 pkn o（主キー id と一意制約 uq_pkn_o）を先に足して pkn_o の主キーを u へ移す（全部を選ぶ）。Oracle は主キーが同じ列の一意制約を置き換えるので、主キーの変更を外すと uq_pkn_o が残って表の追加も外れる。生き残る主キーの変更を残して表の追加を外す。SQL Server・PostgreSQL は uq_pkn_o がいつも残るので、表の追加を名前の重なりで外す",
                    AllDialects
                )
                .LiveWith(w =>
                    DefaultPrimaryKeyNameScenarios.ReplacedUniqueLive(w.Live, w.Capability)
                )
                .TargetWith(w =>
                    DefaultPrimaryKeyNameScenarios.ReplacedUniqueTarget(w.Target, w.Capability)
                )
                .Select(X.SelectSelectable)
                .Expect(e =>
                {
                    e.For(
                        DialectNames.Oracle,
                        x =>
                            x.Excluded.Exact("AddTable pkn o")
                                .Warnings.Exact(
                                    "ConstraintNameCollision(pkn o): PK_pkn_o (pkn_o)",
                                    "UniqueConstraintReplacedByPrimaryKey(pkn_o): uq_pkn_o (u)"
                                )
                    );

                    foreach (
                        var dialect in new[] { DialectNames.SqlServer, DialectNames.PostgreSql }
                    )
                    {
                        e.For(
                            dialect,
                            x =>
                                x.Excluded.Exact("AddTable pkn o")
                                    .Warnings.Absent("ConstraintNameCollision*")
                        );
                    }

                    foreach (var dialect in new[] { DialectNames.MySql, DialectNames.Sqlite })
                    {
                        e.For(
                            dialect,
                            x => x.Excluded.Empty().Warnings.Absent("ConstraintNameCollision*")
                        );
                    }
                })
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");

                        foreach (var dialect in AllDialects)
                        {
                            e.For(
                                dialect,
                                x =>
                                {
                                    x.After.Contains("pk pkn_o (u)");

                                    if (DefaultPrimaryKeyNameCollidingDialects.Contains(dialect))
                                    {
                                        x.After.Count("table pkn*", 1);
                                        return;
                                    }

                                    x.After.Count("table pkn*", 2);
                                }
                            );
                        }
                    })
                )
                .Tagged(DefaultPrimaryKeyNameTag),
            Row(
                    "plan-default-pk-name-collision-without-surviving-candidate-is-named-by-other-rules",
                    "既定の主キー名: 主キーの無い DB の表 pkn q と pkn_q に、選ばない列の追加 nk で主キーを付ける。どちらの主キーの変更も先回りで依存の除外に外れて最終の計画に残らないので、名前の重なりではどちらも外さず、依存の除外が両方を本当の理由で名指しする",
                    AllDialects
                )
                .LiveWith(w => DefaultPrimaryKeyNameScenarios.KeylessPairLive(w.Live, w.Capability))
                .TargetWith(w =>
                    DefaultPrimaryKeyNameScenarios.KeylessPairOnNewColumnTarget(
                        w.Target,
                        w.Capability
                    )
                )
                .Select(items =>
                {
                    X.SelectSelectable(items);

                    foreach (var item in items.Where(i => i.Kind == SchemaDiffKind.AddColumn))
                    {
                        item.IsSelected = false;
                    }
                })
                .Expect(e =>
                {
                    foreach (var dialect in AllDialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                x.Excluded.Exact("AlterPrimaryKey pkn q", "AlterPrimaryKey pkn_q")
                                    .Warnings.Exact(
                                        "SelectedItemRequiresUnselectedItem(pkn q): *",
                                        "SelectedItemRequiresUnselectedItem(pkn_q): *"
                                    );
                            }
                        );
                    }
                })
                .Tagged(DefaultPrimaryKeyNameTag),
            Row(
                    "plan-default-pk-name-collision-returns-set-null-foreign-key",
                    "既定の主キー名: 主キーの無い DB の表 pkn r と pkn_r の NULL 許容の列 c に主キーを付け（NOT NULL 化は選ばない）、pkn_r.c の外部キー fk_pkn_r を SET NULL にし、同じ名前の一意制約を持つ表 pkn_s を足す。SQL Server では、先回りの並びでは c が NOT NULL になるので外部キーが外れるが、pkn_r の主キーの変更を重なりで外すと c が NULL 許容のまま残って外部キーが戻り、今度は pkn_s と重なる（外した後の並びで先回りをやり直す）",
                    AllDialects
                )
                .LiveWith(w => DefaultPrimaryKeyNameScenarios.SetNullPairLive(w.Live, w.Capability))
                .TargetWith(w =>
                    DefaultPrimaryKeyNameScenarios.SetNullPairTarget(w.Target, w.Capability)
                )
                .Select(items =>
                {
                    X.SelectSelectable(items);

                    foreach (var item in items.Where(i => i.Kind == SchemaDiffKind.AlterColumn))
                    {
                        item.IsSelected = false;
                    }
                })
                .Expect(e =>
                {
                    foreach (var dialect in new[] { DialectNames.SqlServer, DialectNames.Oracle })
                    {
                        e.For(
                            dialect,
                            x =>
                                x.Excluded.Exact("AddTable pkn_s", "AlterPrimaryKey pkn_r")
                                    .Warnings.Contains(
                                        "ConstraintNameCollision(pkn_s): fk_pkn_r (pkn_r)",
                                        "ConstraintNameCollision(pkn_r): PK_pkn_r (pkn r)"
                                    )
                                    .Warnings.Absent("SetNullOnNotNullColumn*")
                        );
                    }

                    // 外部キーの名前は表の中だけで重なれないので、pkn_s は残る
                    e.For(
                        DialectNames.PostgreSql,
                        x =>
                            x.Excluded.Exact("AlterPrimaryKey pkn_r")
                                .Warnings.Exact("ConstraintNameCollision(pkn_r): PK_pkn_r (pkn r)")
                    );

                    // 主キーの名前が重ならないので、c は NOT NULL になり、外部キーは作れない
                    e.For(
                        DialectNames.MySql,
                        x =>
                            x.Excluded.Exact("AlterForeignKey pkn_r.c fk=fk_pkn_r")
                                .Warnings.Contains("SetNullOnNotNullColumn(pkn_r): fk_pkn_r (c)")
                                .Warnings.Absent("ConstraintNameCollision*")
                    );
                    e.For(
                        DialectNames.Sqlite,
                        x =>
                            x.Excluded.Empty()
                                .Warnings.Exact("SetNullOnNotNullColumn(pkn_r): fk_pkn_r (c)")
                    );
                })
                .Tagged(DefaultPrimaryKeyNameTag),
            // 外部キーの親のキーが検査できない規則は単調な周に入り、既定の主キー名の重なりの規則の先回りの並びで外れる。先回りに残らない
            // 表を重なりの候補に数えないので、残る表 pku_x の追加は外さない（規則を単調な周から外すと、残る表の追加を重なりで外しすぎる）
            Row(
                    "plan-uncheckable-parent-key-excluded-table-frees-default-pk-name",
                    "既定の主キー名: 表 pku x（検査できない親のキーへの外部キーを持つ）と pku_x を足す（既定の主キー名はどちらも PK_pku_x）。"
                        + "pku x の追加は親のキーの規則で外れ、名前の重なりで pku_x の追加を外さない（5 方言）",
                    AllDialects
                )
                .LiveWith(w => DefaultPrimaryKeyNameScenarios.SpareLive(w.Live, w.Capability))
                .TargetWith(w =>
                {
                    DefaultPrimaryKeyNameScenarios.TwoAddedTablesTarget(
                        w.Target,
                        w.Capability,
                        "pku x",
                        "pku_x"
                    );
                    w.Target.Fk("pkn_spare", "pku x", "fk_pku_parent", ("id", "v"));
                })
                .Context(w => new SyncPlanContext
                {
                    LiveEntities = w.Live.Entities,
                    LiveRelationships = w.Live.Relationships,
                    UncheckableParentKeys =
                    [
                        new UncheckableParentKey(
                            "pkn_spare",
                            ["id"],
                            "PRIMARY KEY (id) COLLATE quicker_test_collation"
                        ),
                    ],
                })
                .Expect(e =>
                {
                    foreach (var dialect in AllDialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                x.Excluded.Exact("AddTable pku x", "AddForeignKey *")
                                    .Warnings.Exact(
                                        "ForeignKeyToUncheckableParentKey(pku x): fk_pku_parent (pkn_spare: PRIMARY KEY (id) COLLATE quicker_test_collation)",
                                        "SelectedItemRequiresUnselectedItem(pku x): fk_pku_parent (pku x)"
                                    );
                            }
                        );
                    }
                })
                .Tagged(RowTag.Ledger("g2-fk-uncheckable-parent-key")),
        ];

    /// <summary>重なる方言では外す項目と警告がちょうどそれだけ、ほかの方言では何も外さず既定の主キー名の警告を出さない</summary>
    private static void ExpectCollision(
        ExpectationBuilder e,
        string[] colliding,
        string[] excluded,
        string[] warnings
    )
    {
        foreach (var dialect in AllDialects)
        {
            e.For(
                dialect,
                x =>
                {
                    if (colliding.Contains(dialect))
                    {
                        x.Excluded.Exact(excluded).Warnings.Exact(warnings);
                        return;
                    }

                    x.Excluded.Empty().Warnings.Absent("ConstraintNameCollision*");
                }
            );
        }
    }
}

/// <summary>既定の主キー名の重なりの行の DB 側の図と目標の図</summary>
internal static class DefaultPrimaryKeyNameScenarios
{
    /// <summary>重なりに関わらない表 pkn_spare(id)（DB 側の図を空にしない）</summary>
    public static void SpareLive(ExpectationSchema s, string dialect) =>
        s.Table("pkn_spare", S.Pk("id", X.IntType(dialect)));

    /// <summary>DB 側の図に、表 first と second（どちらも主キー id と列 v）をこの順に足す</summary>
    public static void TwoAddedTablesTarget(
        ExpectationSchema s,
        string dialect,
        string first,
        string second
    )
    {
        SpareLive(s, dialect);
        var type = X.IntType(dialect);
        s.Table(first, S.Pk("id", type), S.NotNull("v", type));
        s.Table(second, S.Pk("id", type), S.NotNull("v", type));
    }

    /// <summary>主キーの無い表 pkn_k(id NOT NULL, v)</summary>
    public static void KeylessLive(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("pkn_k", S.NotNull("id", type), S.NotNull("v", type));
    }

    /// <summary>pkn_k の主キーを id にし、表 pkn k（主キー id と列 v）を足す</summary>
    public static void KeylessGetsKeyTarget(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("pkn_k", S.Pk("id", type), S.NotNull("v", type));
        s.Table("pkn k", S.Pk("id", type), S.NotNull("v", type));
    }

    /// <summary>主キーの無い表 pkn e(id NOT NULL, v) と表 pkn_e（主キー id と列 v）をこの順に足す</summary>
    public static void KeylessThenKeyedTarget(ExpectationSchema s, string dialect)
    {
        SpareLive(s, dialect);
        var type = X.IntType(dialect);
        s.Table("pkn e", S.NotNull("id", type), S.NotNull("v", type));
        s.Table("pkn_e", S.Pk("id", type), S.NotNull("v", type));
    }

    /// <summary>表 table(id, c)（主キー (id, c)）と c の一意制約 unique</summary>
    public static void KeyColumnUniqueLive(
        ExpectationSchema s,
        string dialect,
        string table,
        string unique
    )
    {
        var type = X.IntType(dialect);
        s.Table(table, S.Pk("id", type), S.Pk("c", type));
        s.Unique(table, unique, "c");
    }

    /// <summary>
    /// 表 pkn d（主キー id と列 c、c の一意制約 uq_pkn_d）と pkn_d（主キー id）をこの順に足し、DB の表 pkn_t から c を消して主キーを id にする
    /// </summary>
    public static void DroppedColumnTarget(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("pkn d", S.Pk("id", type), S.NotNull("c", type));
        s.Unique("pkn d", "uq_pkn_d", "c");
        s.Table("pkn_d", S.Pk("id", type));
        s.Table("pkn_t", S.Pk("id", type));
    }

    /// <summary>主キーの無い表 pkn_y(id, u) と u の一意制約 uq_pkn_g</summary>
    public static void KeylessUniqueLive(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("pkn_y", S.NotNull("id", type), S.NotNull("u", type));
        s.Unique("pkn_y", "uq_pkn_g", "u");
    }

    /// <summary>
    /// 表 pkn x（主キー id と列 c、c の一意制約 uq_pkn_g）・pkn_x・pkn y（どちらも主キー id）をこの順に足し、DB の表 pkn_y に主キー u を付ける
    /// （一意制約は図に残す）
    /// </summary>
    public static void CrossGroupTarget(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("pkn x", S.Pk("id", type), S.NotNull("c", type));
        s.Unique("pkn x", "uq_pkn_g", "c");
        s.Table("pkn_x", S.Pk("id", type));
        s.Table("pkn y", S.Pk("id", type));
        s.Table("pkn_y", S.NotNull("id", type), S.Pk("u", type));
        s.Unique("pkn_y", "uq_pkn_g", "u");
    }

    /// <summary>表 pkn_o(id, u)（主キー id）と u の一意制約 uq_pkn_o</summary>
    public static void ReplacedUniqueLive(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("pkn_o", S.Pk("id", type), S.NotNull("u", type));
        s.Unique("pkn_o", "uq_pkn_o", "u");
        s.PrimaryKeyNames["pkn_o"] = "pk_pkn_o_old";
    }

    /// <summary>表 pkn o（主キー id と列 u、u の一意制約 uq_pkn_o）を先に足し、pkn_o の主キーを u へ移す（一意制約は図に残す）</summary>
    public static void ReplacedUniqueTarget(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("pkn o", S.Pk("id", type), S.NotNull("u", type));
        s.Unique("pkn o", "uq_pkn_o", "u");
        s.Table("pkn_o", S.NotNull("id", type), S.Pk("u", type));
        s.Unique("pkn_o", "uq_pkn_o", "u");
    }

    /// <summary>主キーの無い表 pkn q(id NOT NULL) と pkn_q(id NOT NULL)</summary>
    public static void KeylessPairLive(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("pkn q", S.NotNull("id", type));
        s.Table("pkn_q", S.NotNull("id", type));
    }

    /// <summary>pkn q と pkn_q に列 nk を足し、主キーを nk にする</summary>
    public static void KeylessPairOnNewColumnTarget(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("pkn q", S.NotNull("id", type), S.Pk("nk", type));
        s.Table("pkn_q", S.NotNull("id", type), S.Pk("nk", type));
    }

    /// <summary>
    /// 主キーの無い表 pkn r・pkn_r（NULL 許容の列 c）と、pkn_r.c から表 pkn_p への外部キー fk_pkn_r（参照アクションなし）
    /// </summary>
    public static void SetNullPairLive(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("pkn_p", S.Pk("id", type));
        s.Table("pkn r", S.NotNull("id", type), S.Nullable("c", type));
        s.Table("pkn_r", S.NotNull("id", type), S.Nullable("c", type));
        s.Fk("pkn_p", "pkn_r", "fk_pkn_r", ("id", "c"));
    }

    /// <summary>
    /// 2 つの表の主キーを列 c にし、外部キー fk_pkn_r を SET NULL にして、同じ名前の一意制約 fk_pkn_r を持つ表 pkn_s を足す
    /// </summary>
    public static void SetNullPairTarget(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("pkn_p", S.Pk("id", type));
        s.Table("pkn r", S.NotNull("id", type), S.Pk("c", type));
        s.Table("pkn_r", S.NotNull("id", type), S.Pk("c", type));
        s.Fk(
            "pkn_p",
            "pkn_r",
            "fk_pkn_r",
            QuickER.Model.ForeignKeyReferentialAction.SetNull,
            ("id", "c")
        );
        s.Table("pkn_s", S.Pk("id", type), S.NotNull("v", type));
        s.Unique("pkn_s", "fk_pkn_r", "v");
    }

    /// <summary>表 pkn y・pkn_y と、pkn_y を参照する外部キー fk_pkn_c の表 pkn_c(id, yid) を足す</summary>
    public static void DependentChildTarget(ExpectationSchema s, string dialect)
    {
        TwoAddedTablesTarget(s, dialect, "pkn y", "pkn_y");
        var type = X.IntType(dialect);
        s.Table("pkn_c", S.Pk("id", type), S.NotNull("yid", type));
        s.Fk("pkn_y", "pkn_c", "fk_pkn_c", ("id", "yid"));
    }
}
