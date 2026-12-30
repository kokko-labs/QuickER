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
/// 計画の段と実 DB の段の期待の行（同期が作る主キーどうしの既定の名前が、主キーの名前がスキーマで重なれない方言で同じになるとき、
/// 後ろに流れる表の追加・主キーの変更が断られると名指しする）
/// </summary>
/// <remarks>
/// <para>既定の主キー名は <c>PK_{SafeName(表)}</c> なので、<c>pkn x</c> と <c>pkn_x</c>、SQL Server の <c>dbo.pkq</c> と
/// <c>dbo_pkq</c> は同じ名前になる。SQL Server・PostgreSQL・Oracle は 2 つ目の主キーの作成を断り（暗黙コミットの Oracle は前の文が
/// 適用されたまま残る）、主キーの名前がいつも PRIMARY の MySQL と制約名を保存しない SQLite は両方を作る。</para>
/// <para>修飾の無い表名のスキーマは宣言 <see cref="SyncDialectCapabilities.UnqualifiedTableSchema"/> で読む（SQL Server は dbo・
/// PostgreSQL は public、Oracle は修飾の無い名前をどのスキーマとも同じとみなす）。</para>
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
                    "plan-default-pk-name-collision-two-added-tables",
                    "既定の主キー名: 表 pkn x と pkn_x を足す（既定の主キー名はどちらも PK_pkn_x）。名前の重なれない方言では後ろの表の追加が断られると名指しし、MySQL・SQLite は両方を足す",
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
                        "AddTable pkn_x: NameHeld PK_pkn_x (pkn x.PK_pkn_x)"
                    )
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                        ExpectCollisionOutcome(
                            e,
                            x => x.After.Contains("table pkn x").After.Absent("table pkn_x"),
                            x => x.After.Contains("table pkn x", "table pkn_x")
                        )
                    )
                )
                .Tagged(DefaultPrimaryKeyNameTag),
            Row(
                    "plan-default-pk-name-collision-pk-change-and-added-table",
                    "既定の主キー名: 主キーの無い DB の表 pkn_k に主キーを付け、表 pkn k を足す（既定の主キー名はどちらも PK_pkn_k）。名前の重なれない方言では、表の追加が先に流れるので、主キーの変更が断られると名指しする",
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
                        "AlterPrimaryKey pkn_k: NameHeld PK_pkn_k (pkn k.PK_pkn_k)"
                    )
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                        ExpectCollisionOutcome(
                            e,
                            x => x.After.Contains("pk pkn k (id)").After.Absent("pk pkn_k (id)"),
                            x => x.After.Contains("pk pkn k (id)", "pk pkn_k (id)")
                        )
                    )
                )
                .Tagged(DefaultPrimaryKeyNameTag),
            Row(
                    "plan-default-pk-name-collision-table-with-dependents",
                    "既定の主キー名: 表 pkn y と pkn_y と、pkn_y を参照する表 pkn_c を足す。名前の重なれない方言では pkn_y の追加だけを断られると名指しする（それを前提にする外部キーの追加は計画に残り、名指ししない）",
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
                        "AddTable pkn_y: NameHeld PK_pkn_y (pkn y.PK_pkn_y)"
                    )
                )
                .Tagged(DefaultPrimaryKeyNameTag),
            Row(
                    "plan-default-pk-name-collision-qualified-and-unqualified-in-default-schema",
                    "既定の主キー名: 既定のスキーマで修飾した表（SQL Server の dbo.pkq・PostgreSQL の public.pkq・ほかは sa.pkq）と、修飾の無い {スキーマ}_pkq を足す。修飾の無い名前は既定のスキーマの表なので、名前の重なれない方言では後ろの表の追加が断られると名指しする（DDL の入口は修飾の無い名前のスキーマを知らないので断らない）",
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
                    e.Excluded.Empty();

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
                                    x.Refused.Exact(
                                        $"AddTable {unqualified}: NameHeld PK_{unqualified} ({qualified}.PK_{unqualified})"
                                    );
                                    return;
                                }

                                x.Refused.Empty();
                            }
                        );
                    }
                })
                .Tagged(DefaultPrimaryKeyNameTag),
            Row(
                    "plan-default-pk-name-in-other-schema-collides-only-where-schema-is-unknown",
                    "既定の主キー名: 別のスキーマの表 sa.pko と、修飾の無い sa_pko を足す（既定の主キー名はどちらも PK_sa_pko）。修飾の無い名前を dbo・public とみなす SQL Server・PostgreSQL は重ならず、既定のスキーマの名前を図が持たない Oracle だけが同じスキーマかもしれないので名指しする",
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
                        "AddTable sa_pko: NameHeld PK_sa_pko (sa.pko.PK_sa_pko)"
                    )
                )
                .Tagged(DefaultPrimaryKeyNameTag),
            Row(
                    "plan-default-pk-name-collision-ignores-items-creating-no-primary-key",
                    "既定の主キー名: 主キーの無い表 pkn e と主キーのある表 pkn_e をこの順に足す。主キーの無い表の追加は既定の主キー名を作らないので、どの方言でも何も名指ししない",
                    AllDialects
                )
                .LiveWith(w => DefaultPrimaryKeyNameScenarios.SpareLive(w.Live, w.Capability))
                .TargetWith(w =>
                    DefaultPrimaryKeyNameScenarios.KeylessThenKeyedTarget(w.Target, w.Capability)
                )
                .Expect(e => ExpectCollision(e, []))
                .Tagged(DefaultPrimaryKeyNameTag),
            Row(
                    "plan-default-pk-name-collision-beside-withdrawn-column-drop",
                    "既定の主キー名: DB の表 pkn_t の主キー (id, c) と c の一意制約 uq_pkn_d を持ち、表 pkn d（c の一意制約 uq_pkn_d）と pkn_d をこの順に足して pkn_t から c を消す（主キーの変更と一意制約の削除は選ばない）。c の削除が依存の除外で外れて uq_pkn_d が残るので、pkn d は一意制約の名前で、pkn_d は既定の主キー名で断られると名指しする",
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
                    // c の削除は、選んでいない主キーの変更を前提にするのでどの方言でも外れる
                    e.Excluded.Exact("DropColumn pkn_t.c")
                        .Warnings.Exact(
                            "SelectedItemRequiresUnselectedItem(pkn_t): c (PRIMARY KEY)"
                        );

                    foreach (var dialect in AllDialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                if (DefaultPrimaryKeyNameCollidingDialects.Contains(dialect))
                                {
                                    x.Refused.Unordered(
                                        "AddTable pkn d: NameHeld uq_pkn_d (pkn_t.uq_pkn_d)",
                                        "AddTable pkn_d: NameHeld PK_pkn_d (pkn d.PK_pkn_d)"
                                    );
                                    return;
                                }

                                x.Refused.Empty();
                            }
                        );
                    }
                })
                .OnRealDatabase(r =>
                    r.Expect(e =>
                        ExpectCollisionOutcome(
                            e,
                            // 始めの DB に在る名前と重なる表の追加が先頭で断られる
                            x => x.Unchanged(),
                            x =>
                                x.After.Contains("table pkn_d", "pk pkn_t (id,c)")
                                    .After.Count("table pkn*", 3)
                        )
                    )
                )
                .Tagged(DefaultPrimaryKeyNameTag),
            Row(
                    "plan-default-pk-name-collision-two-groups",
                    "既定の主キー名（組が 2 つ）: 主キーの無い DB の表 pkn_y の u に一意制約 uq_pkn_g を持ち、表 pkn x（c の一意制約 uq_pkn_g）・pkn_x・pkn y をこの順に足して pkn_y に主キー u を付ける（全部を選ぶ）。後ろの pkn_x と主キーの変更を既定の主キー名で名指しし、主キーが uq_pkn_g を置き換えない SQL Server・PostgreSQL は pkn x も一意制約の名前で名指しする",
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
                    e.Excluded.Empty();

                    foreach (var dialect in AllDialects)
                    {
                        string[] refused =
                        [
                            "AddTable pkn_x: NameHeld PK_pkn_x (pkn x.PK_pkn_x)",
                            "AlterPrimaryKey pkn_y: NameHeld PK_pkn_y (pkn y.PK_pkn_y)",
                        ];
                        e.For(
                            dialect,
                            x =>
                                x.Refused.Unordered(
                                    dialect switch
                                    {
                                        DialectNames.MySql or DialectNames.Sqlite => [],
                                        DialectNames.Oracle => refused,
                                        _ =>
                                        [
                                            .. refused,
                                            "AddTable pkn x: NameHeld uq_pkn_g (pkn_y.uq_pkn_g)",
                                        ],
                                    }
                                )
                        );
                    }
                })
                .Tagged(DefaultPrimaryKeyNameTag),
            Row(
                    "plan-default-pk-name-collision-beside-replaced-unique",
                    "既定の主キー名: DB の主キーの無い表 pkn_o(id, u) が u の一意制約 uq_pkn_o を持ち、表 pkn o（主キー id と一意制約 uq_pkn_o）を先に足して pkn_o の u へ主キーを付ける（全部を選ぶ）。主キーの変更を既定の主キー名で名指しし、主キーが uq_pkn_o を置き換えない SQL Server・PostgreSQL は表の追加も一意制約の名前で名指しする",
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
                    e.Excluded.Empty()
                        .For(
                            DialectNames.Oracle,
                            x =>
                                x.Refused.Exact(
                                    "AlterPrimaryKey pkn_o: NameHeld PK_pkn_o (pkn o.PK_pkn_o)"
                                )
                        );

                    foreach (
                        var dialect in new[] { DialectNames.SqlServer, DialectNames.PostgreSql }
                    )
                    {
                        e.For(
                            dialect,
                            x =>
                                x.Refused.Unordered(
                                    "AddTable pkn o: NameHeld uq_pkn_o (pkn_o.uq_pkn_o)",
                                    "AlterPrimaryKey pkn_o: NameHeld PK_pkn_o (pkn o.PK_pkn_o)"
                                )
                        );
                    }

                    foreach (var dialect in new[] { DialectNames.MySql, DialectNames.Sqlite })
                    {
                        e.For(dialect, x => x.Refused.Empty());
                    }
                })
                .OnRealDatabase(r =>
                    r.Expect(e =>
                        ExpectCollisionOutcome(
                            e,
                            // 表の追加と主キーの変更は互いの名前に断られるので、主キーは付かない
                            x => x.After.Absent("pk pkn_o (u)"),
                            x => x.After.Contains("pk pkn_o (u)").After.Count("table pkn*", 2)
                        )
                    )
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
                    "plan-default-pk-name-collision-beside-set-null-foreign-key",
                    "既定の主キー名: 主キーの無い DB の表 pkn r と pkn_r の NULL 許容の列 c に主キーを付け（NOT NULL 化は選ばない）、pkn_r.c の外部キー fk_pkn_r を SET NULL にし、同じ名前の一意制約を持つ表 pkn_s を足す。SQL Server・MySQL では、主キーの列が NOT NULL になるので外部キーの作り直しも断られると名指しする",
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
                    const string key = "AlterPrimaryKey pkn_r: NameHeld PK_pkn_r (pkn r.PK_pkn_r)";
                    const string rebuilt =
                        "AlterForeignKey pkn_r.c fk=fk_pkn_r: NameHeld fk_pkn_r (pkn_s.fk_pkn_r)";
                    const string notNull =
                        "AlterForeignKey pkn_r.c fk=fk_pkn_r: ChildColumnNotNullable fk_pkn_r (pkn_r.c *)";
                    e.Excluded.Empty()
                        .For(
                            DialectNames.SqlServer,
                            x => x.Refused.Unordered(key, rebuilt, notNull)
                        )
                        // DDL が暗黙コミットされる方言は、断られる作り直しの古い側を残すので、足す表も断られる
                        .For(
                            DialectNames.Oracle,
                            x =>
                                x.Refused.Unordered(
                                    key,
                                    rebuilt,
                                    "AddTable pkn_s: NameHeld fk_pkn_r (pkn_r.fk_pkn_r)"
                                )
                        )
                        // 外部キーの名前は表の中だけで重なれないので、pkn_s とは重ならない
                        .For(DialectNames.PostgreSql, x => x.Refused.Exact(key))
                        .For(DialectNames.MySql, x => x.Refused.Exact(notNull))
                        .For(
                            DialectNames.Sqlite,
                            x =>
                                x.Refused.Empty()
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

    /// <summary>重なる方言では断られると名指しする項目がちょうどそれだけ、ほかの方言では何も名指ししない（どの方言も項目を外さない）</summary>
    private static void ExpectCollision(
        ExpectationBuilder e,
        string[] colliding,
        params string[] refused
    )
    {
        e.Excluded.Empty();

        foreach (var dialect in AllDialects)
        {
            e.For(
                dialect,
                x =>
                {
                    if (colliding.Contains(dialect))
                    {
                        x.Refused.Unordered(refused);
                        return;
                    }

                    x.Refused.Empty();
                }
            );
        }
    }

    /// <summary>重なる方言の同期が止まり（1 つのトランザクションの方言は何も変わらない）、ほかの方言は全部を流す期待</summary>
    /// <param name="e">期待の組み立て</param>
    /// <param name="oracle">Oracle の、断られるまでに流れた文の後の DB</param>
    /// <param name="committed">重ならない方言の同期の後の DB</param>
    private static void ExpectCollisionOutcome(
        ExpectationBuilder e,
        Action<ExpectationBuilder> oracle,
        Action<ExpectationBuilder> committed
    )
    {
        foreach (var dialect in AllDialects)
        {
            e.For(
                dialect,
                x =>
                {
                    if (!DefaultPrimaryKeyNameCollidingDialects.Contains(dialect))
                    {
                        committed(x.Outcome.Exact("committed"));
                    }
                    else if (dialect == DialectNames.Oracle)
                    {
                        oracle(x.Outcome.Exact("failed: *"));
                    }
                    else
                    {
                        ExpectStoppedUnchanged(x);
                    }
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
        s.Table("pkn_o", S.NotNull("id", type), S.NotNull("u", type));
        s.Unique("pkn_o", "uq_pkn_o", "u");
    }

    /// <summary>表 pkn o（主キー id と列 u、u の一意制約 uq_pkn_o）を先に足し、pkn_o の u へ主キーを付ける（一意制約は図に残す）</summary>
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
