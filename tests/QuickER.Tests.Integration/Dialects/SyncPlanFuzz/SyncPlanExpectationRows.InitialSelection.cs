using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using X = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.RealCrossDialectScenarios;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 計画の段と実 DB の段の期待の行（初めから選ばない追加と、一緒に選ぶと通るようになる変更）
/// </summary>
/// <remarks>
/// <para>
/// 形 1 つにつき 2 行を持つ。片方は待つ変更だけを選び、追加が続けて選ばれることを見る（網だけ）。もう片方は待つ変更と追加を両方選び、DB が
/// 受けて差分が無くなることを見る（待つ変更の名指しが DB の事実と合うことの裏取り）。
/// </para>
/// <para>
/// 断られない方言では、同じ図の追加が初めから選ばれる（<c>refused</c> に無い方言）。
/// </para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>初めの選択の行の札</summary>
    private static RowTag InitialSelectionTag =>
        RowTag.Reason(
            RowTagKind.NewFeature,
            "DB が断る追加を初めから選ばず、断られなくする変更を選ぶと続けて選ばれることを確かめる"
        );

    /// <summary>待つ変更のある追加の行</summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> InitialSelectionRows() =>
        [
            .. WaitingRows(
                "unique-name-of-dropped-table",
                "一意制約の名前を、図に無い表の一意制約が使っている（待つのは表の削除）",
                (s, type) =>
                {
                    HoldTable(s, type, "is_a", "u");
                    HoldTable(s, type, "is_b", "w");
                    s.Unique("is_a", "uq_is", "u");
                },
                (s, type) =>
                {
                    HoldTable(s, type, "is_b", "w");
                    s.Unique("is_b", "uq_is", "w");
                },
                KeyNameSchemaScopedDialects,
                "AddUniqueConstraint is_b*",
                "NameHeld uq_is (is_a.uq_is) waits=[DropTable is_a]"
            ),
            .. WaitingRows(
                "unique-name-of-dropped-unique",
                "一意制約の名前を、図から消した別の表の一意制約が使っている（待つのは一意制約の削除）",
                (s, type) =>
                {
                    HoldTable(s, type, "is_a", "u");
                    HoldTable(s, type, "is_b", "w");
                    s.Unique("is_a", "uq_is", "u");
                },
                (s, type) =>
                {
                    HoldTable(s, type, "is_a", "u");
                    HoldTable(s, type, "is_b", "w");
                    s.Unique("is_b", "uq_is", "w");
                },
                KeyNameSchemaScopedDialects,
                "AddUniqueConstraint is_b*",
                "NameHeld uq_is (is_a.uq_is) waits=[DropUniqueConstraint is_a uq=uq_is]"
            ),
            .. WaitingRows(
                "unique-name-of-dropped-primary-key",
                "一意制約の名前を、図で主キーを無くした表の主キーが使っている（待つのは主キーの変更）",
                (s, type) =>
                {
                    HoldTable(s, type, "is_a", "u");
                    HoldTable(s, type, "is_b", "w");
                    s.PrimaryKeyNames["is_a"] = "uq_is";
                },
                (s, type) =>
                {
                    s.Table("is_a", S.NotNull("id", type), S.NotNull("u", type));
                    HoldTable(s, type, "is_b", "w");
                    s.Unique("is_b", "uq_is", "w");
                },
                KeyNameSchemaScopedDialects,
                "AddUniqueConstraint is_b*",
                "NameHeld uq_is (is_a.uq_is) waits=[AlterPrimaryKey is_a]"
            ),
            .. WaitingRows(
                "foreign-key-name-of-dropped-foreign-key",
                "外部キーの名前を、図から消した別の子の外部キーが使っている（待つのは外部キーの削除）",
                (s, type) =>
                {
                    HoldForeignKeyTables(s, type);
                    s.Fk("is_p", "is_a", "fk_is", ("id", "u"));
                },
                (s, type) =>
                {
                    HoldForeignKeyTables(s, type);
                    s.Fk("is_p", "is_b", "fk_is", ("id", "w"));
                },
                ForeignKeyNameSchemaScopedDialects,
                "AddForeignKey is_b*",
                "NameHeld fk_is (is_a.fk_is) waits=[DropForeignKey is_a* fk=fk_is]"
            ),
            .. WaitingRows(
                "foreign-key-name-of-dropped-parent",
                "外部キーの名前を、図から消した親の表を参照する外部キーが使っている（待つのは親の表の削除か外部キーの削除）",
                (s, type) =>
                {
                    HoldForeignKeyTables(s, type);
                    HoldTable(s, type, "is_q", "v");
                    s.Fk("is_q", "is_a", "fk_is", ("id", "u"));
                },
                (s, type) =>
                {
                    HoldForeignKeyTables(s, type);
                    s.Fk("is_p", "is_b", "fk_is", ("id", "w"));
                },
                ForeignKeyNameSchemaScopedDialects,
                "AddForeignKey is_b*",
                "NameHeld fk_is (is_a.fk_is) waits=[Drop*]"
            ),
            .. WaitingRows(
                "same-foreign-key-under-other-name",
                "外部キーの名前だけを変え、同じ定義の外部キーが DB に残る（待つのは古い外部キーの削除）",
                (s, type) =>
                {
                    HoldForeignKeyTables(s, type);
                    s.Fk("is_p", "is_a", "fk_is", ("id", "u"));
                },
                (s, type) =>
                {
                    HoldForeignKeyTables(s, type);
                    s.Fk("is_p", "is_a", "fk_is2", ("id", "u"));
                },
                [DialectNames.Oracle],
                "AddForeignKey is_a*",
                "SameForeignKeyExists fk_is2 (is_a.fk_is) waits=[DropForeignKey is_a* fk=fk_is]",
                // SQLite は外部キーの名前を持たないので、名前だけの違いは差分に出ない
                addsNothing: [DialectNames.Sqlite]
            ),
            .. WaitingTypeRows(
                "child-type",
                "子の列の型だけが親と違い、図では親に合わせてある（待つのは子の列の変更）",
                dialect =>
                    WaitedTypes(dialect) is var (child, parent, _, _)
                        ? (child, parent, parent, parent)
                        : default,
                "TypesRefused",
                "AlterColumn is_a.u",
                [
                    DialectNames.SqlServer,
                    DialectNames.PostgreSql,
                    DialectNames.MySql,
                    DialectNames.Oracle,
                ]
            ),
            .. WaitingTypeRows(
                "both-types",
                "両端の列の型を図で同じ別の型へ変えてあり、片方だけでは型の組が合わない（待つのは両端の列の変更）",
                WaitedTypes,
                "TypesRefused",
                "AlterColumn is_a.u; AlterColumn is_p.id",
                [
                    DialectNames.SqlServer,
                    DialectNames.PostgreSql,
                    DialectNames.MySql,
                    DialectNames.Oracle,
                ]
            ),
            .. WaitingTypeRows(
                "child-type-refusing-rows",
                "足せても親と同じ値の行を断る型の組で、図では子の型を親に合わせてある（待つのは子の列の変更）",
                dialect =>
                    dialect == DialectNames.Oracle
                        ? ("CHAR(20 CHAR)", "CHAR(10 CHAR)", "CHAR(10 CHAR)", "CHAR(10 CHAR)")
                        : ("decimal(12,2)", "decimal(10,2)", "decimal(10,2)", "decimal(10,2)"),
                "RowsMayBeRefused",
                "AlterColumn is_a.u",
                [DialectNames.MySql, DialectNames.Oracle]
            ),
            .. WaitingRows(
                "set-null-child-column",
                "SET NULL の外部キーの子の列が DB では NOT NULL で、図では NULL を持てる（待つのは子の列の変更）",
                (s, type) => HoldForeignKeyTables(s, type),
                (s, type) =>
                {
                    s.Table("is_p", S.Pk("id", type));
                    s.Table("is_a", S.Pk("id", type), S.Nullable("u", type));
                    HoldTable(s, type, "is_b", "w");
                    s.Fk("is_p", "is_a", "fk_is", ForeignKeyReferentialAction.SetNull, ("id", "u"));
                },
                [DialectNames.SqlServer, DialectNames.MySql],
                "AddForeignKey is_a*",
                "ChildColumnNotNullable fk_is (is_a.u *) waits=[AlterColumn is_a.u]"
            ),
            // 待つ変更が無い形：この同期で主キーを無くしても、主キーを外す文は表の追加より後に流れる
            Row(
                    "initial-selection-new-table-name-freed-after-sync-waits-for-nothing",
                    "初めの選択: 足す表の既定の主キー名を使う主キーを、この同期で無くせる。同じ同期では通らないので待つ変更を示さず、主キーの変更を選んでも続けて選ばない",
                    AllDialects
                )
                .LiveWith(w =>
                {
                    HoldTable(w.Live, X.IntType(w.Capability), "is_a", "u");
                    w.Live.PrimaryKeyNames["is_a"] = "PK_is_new";
                })
                .TargetWith(w =>
                {
                    var type = X.IntType(w.Capability);
                    w.Target.Table("is_a", S.NotNull("id", type), S.NotNull("u", type));
                    HoldTable(w.Target, type, "is_new", "v");
                })
                .Select(items => SelectAlso(items, i => i.Kind == SchemaDiffKind.AlterPrimaryKey))
                .Expect(e =>
                {
                    foreach (var dialect in AllDialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                if (KeyNameSchemaScopedDialects.Contains(dialect))
                                {
                                    x.Holds.Exact(
                                        "AddTable is_new: NameFreedAfterSync PK_is_new (is_a.PK_is_new) waits=[]"
                                    );
                                }
                                else
                                {
                                    x.Holds.Empty();
                                }

                                x.Follows.Empty();
                            }
                        );
                    }
                })
                .Tagged(InitialSelectionTag),
            // 作り直しを選んでも、同じ名前で付け直すので名前は空かない
            Row(
                    "initial-selection-name-readded-by-selected-rebuild-does-not-follow",
                    "初めの選択: 足す外部キーの名前を、参照アクションだけを変える作り直しの外部キーが使っている。作り直しを選んでも続けて選ばない",
                    AllDialects
                )
                .LiveWith(w =>
                {
                    HoldForeignKeyTables(w.Live, X.IntType(w.Capability));
                    w.Live.Fk("is_p", "is_a", "fk_is", ("id", "u"));
                })
                .TargetWith(w =>
                {
                    HoldForeignKeyTables(w.Target, X.IntType(w.Capability));
                    w.Target.Fk(
                        "is_p",
                        "is_a",
                        "fk_is",
                        ForeignKeyReferentialAction.Cascade,
                        ("id", "u")
                    );
                    w.Target.Fk("is_p", "is_b", "fk_is", ("id", "w"));
                })
                .Select(items => SelectAlso(items, i => i.Kind == SchemaDiffKind.AlterForeignKey))
                .Expect(e =>
                {
                    string[] held =
                    [
                        DialectNames.SqlServer,
                        DialectNames.MySql,
                        DialectNames.Oracle,
                    ];
                    e.Follows.Empty();

                    foreach (var dialect in AllDialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                if (held.Contains(dialect))
                                {
                                    x.Holds.Exact(
                                        "AddForeignKey is_b*: NameHeld fk_is (is_a.fk_is) waits=[]"
                                    );
                                }
                                else
                                {
                                    x.Holds.Empty();
                                }
                            }
                        );
                    }
                })
                .Tagged(InitialSelectionTag),
            // 両端の型のうち片方だけを選んでも、理由は残る
            Row(
                    "initial-selection-both-types-one-selected-does-not-follow",
                    "初めの選択: 両端の列の変更を待つ外部キーは、子の列の変更だけを選んでも続けて選ばない",
                    AllDialects
                )
                .LiveWith(w => HoldTypedTables(w.Live, w.Capability, WaitedTypes, changed: false))
                .TargetWith(w =>
                    HoldTypedTables(w.Target, w.Capability, WaitedTypes, changed: true)
                )
                .Select(items =>
                    SelectAlso(
                        items,
                        i => i.Kind == SchemaDiffKind.AlterColumn && i.TableName == "is_a"
                    )
                )
                .Expect(e =>
                {
                    e.Follows.Empty();

                    foreach (var dialect in AllDialects)
                    {
                        e.For(
                            dialect,
                            x => x.Holds.Count("*", dialect == DialectNames.Sqlite ? 0 : 1)
                        );
                    }
                })
                .Tagged(InitialSelectionTag),
        ];

    /// <summary>両端が図で変わる型の組（DB の子・親と、図の子・親。どの片方だけを変えても DB が断る）</summary>
    private static (string Child, string Parent, string NewChild, string NewParent) WaitedTypes(
        string dialect
    ) =>
        dialect switch
        {
            DialectNames.PostgreSql => ("numeric(10,2)", "integer", "varchar(20)", "varchar(20)"),
            DialectNames.Oracle => ("NVARCHAR2(10)", "VARCHAR2(10)", "NUMBER(5)", "NUMBER(5)"),
            DialectNames.Sqlite => ("BIGINT", "INT", "SMALLINT", "SMALLINT"),
            _ => ("bigint", "int", "smallint", "smallint"),
        };

    /// <summary>列 id（主キー）と NOT NULL の列 1 つの表</summary>
    private static void HoldTable(ExpectationSchema s, string type, string table, string column) =>
        s.Table(table, S.Pk("id", type), S.NotNull(column, type));

    /// <summary>親 is_p と、子になる表 is_a(u)・is_b(w)（外部キーは無い）</summary>
    private static void HoldForeignKeyTables(ExpectationSchema s, string type)
    {
        s.Table("is_p", S.Pk("id", type));
        HoldTable(s, type, "is_a", "u");
        HoldTable(s, type, "is_b", "w");
    }

    /// <summary>型の組を持つ親 is_p と子 is_a（図の側は外部キー fk_is も持つ）</summary>
    private static void HoldTypedTables(
        ExpectationSchema s,
        string dialect,
        Func<string, (string Child, string Parent, string NewChild, string NewParent)> types,
        bool changed
    )
    {
        var (child, parent, newChild, newParent) = types(dialect);
        s.Table("is_p", S.Pk("id", changed ? newParent : parent));
        s.Table("is_a", S.Pk("id", X.IntType(dialect)), S.NotNull("u", changed ? newChild : child));

        if (changed)
        {
            s.Fk("is_p", "is_a", "fk_is", ("id", "u"));
        }
    }

    /// <summary>初めの選択に、条件に合う項目を足す</summary>
    private static void SelectAlso(
        IReadOnlyList<SchemaDiffItem> items,
        Func<SchemaDiffItem, bool> also
    )
    {
        foreach (var item in items.Where(also))
        {
            item.IsSelected = true;
        }
    }

    /// <summary>初めから選ばなかった追加が待つ変更を選ぶ</summary>
    private static void SelectWaited(IReadOnlyList<SchemaDiffItem> items)
    {
        foreach (var item in items.SelectMany(i => i.Holds).SelectMany(h => h.WaitsFor).ToList())
        {
            item.IsSelected = true;
        }
    }

    /// <summary>型を待つ形の 2 行</summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> WaitingTypeRows(
        string shape,
        string description,
        Func<string, (string Child, string Parent, string NewChild, string NewParent)> types,
        string reason,
        string waits,
        string[] dialects
    ) =>
        WaitingRows(
            shape,
            description,
            w => HoldTypedTables(w.Live, w.Capability, types, changed: false),
            w => HoldTypedTables(w.Target, w.Capability, types, changed: true),
            dialects,
            "AddForeignKey is_a*",
            $"{reason} fk_is (is_a.u * > is_p.id *) waits=[{waits}]",
            [],
            dialects,
            "この答えの型の組が無い"
        );

    /// <summary>どの方言でも同じ形の 2 行（型は方言の整数型）</summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> WaitingRows(
        string shape,
        string description,
        Action<ExpectationSchema, string> live,
        Action<ExpectationSchema, string> target,
        string[] refused,
        string item,
        string hold,
        string[]? addsNothing = null
    ) =>
        WaitingRows(
            shape,
            description,
            w => live(w.Live, X.IntType(w.Capability)),
            w => target(w.Target, X.IntType(w.Capability)),
            refused,
            item,
            hold,
            addsNothing ?? [],
            AllDialects,
            ""
        );

    /// <summary>形 1 つの 2 行（待つ変更だけを選ぶ・待つ変更と追加を選ぶ）</summary>
    /// <param name="shape">形の名前（Id の一部）</param>
    /// <param name="description">形の説明</param>
    /// <param name="live">DB の形</param>
    /// <param name="target">図の形</param>
    /// <param name="refused">追加を初めから選ばない方言</param>
    /// <param name="item">追加の項目</param>
    /// <param name="hold">初めから選ばない理由</param>
    /// <param name="addsNothing">追加が差分に出ない方言</param>
    /// <param name="dialects">流す方言</param>
    /// <param name="notApplicable">流さない方言の理由</param>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> WaitingRows(
        string shape,
        string description,
        Action<ExpectationWorld> live,
        Action<ExpectationWorld> target,
        string[] refused,
        string item,
        string hold,
        string[] addsNothing,
        string[] dialects,
        string notApplicable
    )
    {
        var tag = AllDialects
            .Except(dialects)
            .Aggregate(InitialSelectionTag, (t, dialect) => t.Except(dialect, notApplicable));

        yield return Row(
                $"initial-selection-{shape}-follows",
                $"初めの選択: {description}。待つ変更を選ぶと、追加が続けて選ばれる",
                dialects
            )
            .LiveWith(live)
            .TargetWith(target)
            .Select(SelectWaited)
            .Expect(e =>
            {
                foreach (var dialect in dialects)
                {
                    e.For(
                        dialect,
                        x =>
                        {
                            if (refused.Contains(dialect))
                            {
                                x.Holds.Exact($"{item}: {hold}")
                                    .Diff.Single($"{item} sel=0 able=1 *")
                                    .Follows.Exact(item);
                                return;
                            }

                            x.Holds.Empty().Follows.Empty();

                            if (!addsNothing.Contains(dialect))
                            {
                                x.Diff.Single($"{item} sel=1 able=1 *");
                            }
                        }
                    );
                }
            })
            .Tagged(tag);

        yield return Row(
                $"initial-selection-{shape}-selected-together",
                $"初めの選択: {description}。待つ変更と追加を両方選ぶと、DB が受けて差分が無くなる",
                dialects
            )
            .LiveWith(live)
            .TargetWith(target)
            .Select(X.SelectSelectable)
            .Expect(e => e.Follows.Empty().Excluded.Empty())
            .OnRealDatabase(r =>
                r.Expect(e => e.Outcome.Exact("committed").AfterDiff.Absent("* able=1 *"))
            )
            .Tagged(tag);
    }
}
