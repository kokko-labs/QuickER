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
/// 計画の段と実 DB の段の期待の行（初めから選ばない変更を利用者が選んだとき・外部キーを張った列の変更を DB が断るとき）
/// </summary>
/// <remarks>
/// どの行も、断られる変更のせいで、ほかの制約が DB から消えないことを見る。型の組は <see cref="AdditionTypes"/>。
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>選んだ変更が断られる行の札</summary>
    private static RowTag RefusedSelectionTag =>
        RowTag.Reason(
            RowTagKind.NewFeature,
            "DB が断る変更を選んだ同期で、ほかの制約を失わないことを確かめる"
        );

    /// <summary>選んだ変更が断られる行</summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> RefusedSelectionRows() =>
        [
            SelectedAdditionRow(ForeignKeyAdditionVerdict.Refuses),
            SelectedAdditionRow(ForeignKeyAdditionVerdict.RefusesExistingRows),
            SelectedAdditionRow(ForeignKeyAdditionVerdict.RefusesLaterRows),
            .. Enum.GetValues<ForeignKeyAdditionVerdict>().Select(RetargetedRow),
            RefusedBesideRebuildRow(
                "name-held",
                "DB に残る外部キーの名前を取る外部キーの追加",
                (s, type) =>
                {
                    s.Table("ra_x", S.Pk("id", type), S.NotNull("v", type));
                    s.Table("ra_d", S.Pk("id", type), S.NotNull("v", type));
                    s.Fk("ra_q", "ra_x", "fk_held", ("id", "v"));
                },
                (s, type) =>
                {
                    s.Table("ra_x", S.Pk("id", type), S.NotNull("v", type));
                    s.Table("ra_d", S.Pk("id", type), S.NotNull("v", type));
                    s.Fk("ra_q", "ra_d", "fk_held", ("id", "v"));
                },
                ForeignKeyNameSchemaScopedDialects
            ),
            RefusedBesideRebuildRow(
                "name-of-rebuilt-foreign-key",
                "この同期が一時的に外す外部キーの、古い名前を取る外部キーの追加",
                (s, type) => s.Table("ra_d", S.Pk("id", type), S.NotNull("v", type)),
                (s, type) =>
                {
                    s.Table("ra_d", S.Pk("id", type), S.NotNull("v", type));
                    s.Fk("ra_q", "ra_d", "fk_ra", ("id", "v"));
                },
                ForeignKeyNameSchemaScopedDialects,
                rebuiltName: "fk_ra2"
            ),
            RefusedBesideRebuildRow(
                "types",
                "両端の型を DB が断る外部キーの追加",
                (s, type) => s.Table("ra_d", S.Pk("id", type), S.NotNull("v", TextTypeOf(type))),
                (s, type) =>
                {
                    s.Table("ra_d", S.Pk("id", type), S.NotNull("v", TextTypeOf(type)));
                    s.Fk("ra_q", "ra_d", "fk_new", ("id", "v"));
                },
                AllDialects.Except([DialectNames.Sqlite]).ToArray()
            ),
            RefusedBesideRebuildRow(
                "set-null",
                "NULL を持てない列への SET NULL の外部キーの追加",
                (s, type) => s.Table("ra_d", S.Pk("id", type), S.NotNull("v", type)),
                (s, type) =>
                {
                    s.Table("ra_d", S.Pk("id", type), S.NotNull("v", type));
                    s.Fk(
                        "ra_q",
                        "ra_d",
                        "fk_new",
                        ForeignKeyReferentialAction.SetNull,
                        ("id", "v")
                    );
                },
                [DialectNames.SqlServer, DialectNames.MySql]
            ),
            .. HeldColumnChangeRows(
                "parent-varchar-to-char",
                "varchar(10)",
                "varchar(10)",
                "char(10)"
            ),
            .. HeldColumnChangeRows("child-char-to-varchar", "char(10)", "varchar(10)", "char(10)"),
            .. HeldColumnChangeRows("parent-binary-length", "binary(8)", "binary(8)", "binary(10)"),
            .. HeldColumnChangeRows("child-binary-length", "binary(8)", "binary(10)", "binary(8)"),
            Row(
                    "plan-refused-addition-names-changes-needed-together",
                    "断られる追加: 1 つずつ選んでも通らない複合外部キーには、一緒に要る列の変更を全部名指しする",
                    AllDialects
                )
                .LiveWith(w => TogetherTables(w.Live, w.Capability, changed: false))
                .TargetWith(w => TogetherTables(w.Target, w.Capability, changed: true))
                .Select(items =>
                {
                    foreach (var item in items)
                    {
                        item.IsSelected = item.Kind == SchemaDiffKind.AddForeignKey;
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
                                if (dialect == DialectNames.Sqlite)
                                {
                                    x.Refused.Empty().PassesWith.Empty();
                                }
                                else
                                {
                                    x.PassesWith.Exact(
                                        "AddForeignKey pt_c*: [AlterColumn pt_c.a; AlterColumn pt_p.x; AlterColumn pt_c.b]"
                                    );
                                }
                            }
                        );
                    }
                })
                .Tagged(RefusedSelectionTag),
            CompanionSearchRow("within", 112, isSearched: true),
            CompanionSearchRow("beyond", 113, isSearched: false),
            Row(
                    "plan-refused-column-change-leaves-out-unneeded-change",
                    "断られる列の変更: 3 組の外部キーが付いた子の 2 列の型の変更には、親の 2 列の変更だけを名指しし、NULL の可否だけが変わる 3 組目の列は名指ししない",
                    AllDialects
                )
                .LiveWith(w => HeldTripleTables(w.Live, w.Capability, changed: false))
                .TargetWith(w => HeldTripleTables(w.Target, w.Capability, changed: true))
                .Select(items =>
                {
                    foreach (var item in items)
                    {
                        item.IsSelected =
                            item.Kind == SchemaDiffKind.AlterColumn
                            && item is { TableName: "ph_c", ColumnName: "a" or "b" };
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
                                if (dialect is not (DialectNames.MySql or DialectNames.Oracle))
                                {
                                    // SQL Server・PostgreSQL は巻き戻るので、付いたままの外部キーに断られる列の変更は警告で知らせる
                                    x.Refused.Empty()
                                        .PassesWith.Empty()
                                        .Warnings.Count(
                                            "ForeignKeyColumnTypeMismatch(ph_c): *",
                                            dialect == DialectNames.Sqlite ? 0 : 1
                                        );
                                }
                                else
                                {
                                    x.PassesWith.Exact(
                                        "AlterColumn ph_c.a: [AlterColumn ph_p.x; AlterColumn ph_p.y]",
                                        "AlterColumn ph_c.b: [AlterColumn ph_p.x; AlterColumn ph_p.y]"
                                    );
                                }
                            }
                        );
                    }
                })
                .Tagged(RefusedSelectionTag),
        ];

    /// <summary>
    /// 親 ph_p(x, y, z) と子 ph_c(a, b, c) と、3 組の外部キー。図では a・b・x・y が同じ別の型に変わり、c は NULL を持てるようになる
    /// </summary>
    /// <param name="schema">足す先</param>
    /// <param name="dialect">方言</param>
    /// <param name="changed">図の側か</param>
    private static void HeldTripleTables(ExpectationSchema schema, string dialect, bool changed)
    {
        var id = X.IntType(dialect);
        var type = changed ? TextType(dialect) : id;
        schema.Table("ph_p", S.Pk("x", type), S.Pk("y", type), S.Pk("z", id));
        schema.Table(
            "ph_c",
            S.Pk("id", id),
            S.NotNull("a", type),
            S.NotNull("b", type),
            changed ? S.Nullable("c", id) : S.NotNull("c", id)
        );
        schema.Fk("ph_p", "ph_c", "fk_ph", ("x", "a"), ("y", "b"), ("z", "c"));
    }

    /// <summary>
    /// 親 pt_p(x, y) と子 pt_c(a, b)。x と a は図で両端とも別の型に変わり、b は y と同じ型に変わる
    /// </summary>
    /// <param name="schema">足す先</param>
    /// <param name="dialect">方言</param>
    /// <param name="changed">図の側か（外部キーは図にだけある）</param>
    private static void TogetherTables(ExpectationSchema schema, string dialect, bool changed)
    {
        var types = WaitedTypes(dialect);
        var id = X.IntType(dialect);
        schema.Table(
            "pt_p",
            S.Pk("id", id),
            S.NotNull("x", changed ? types.NewParent : types.Parent),
            S.NotNull("y", id)
        );
        schema.Unique("pt_p", "uq_pt", "x", "y");
        schema.Table(
            "pt_c",
            S.Pk("id", id),
            S.NotNull("a", changed ? types.NewChild : types.Child),
            S.NotNull("b", changed ? id : TextType(dialect))
        );

        if (changed)
        {
            schema.Fk("pt_p", "pt_c", "fk_pt", ("x", "a"), ("y", "b"));
        }
    }

    /// <summary>断られる外部キーの追加を並べ、一緒に選べば通る変更を探す手間の上限の内と外を見る行</summary>
    /// <param name="side">上限のどちら側か（行の Id の終わり）</param>
    /// <param name="children">子の表の数（1 つに 1 本、子の列の型の変更を選べば通る外部キーを足す）</param>
    /// <param name="isSearched">探した答えが付くか（付かなくても、断られる変更は全部名指しする）</param>
    private static ScenarioRow<SyncPlanExpectationInput> CompanionSearchRow(
        string side,
        int children,
        bool isSearched
    ) =>
        Row(
                $"plan-refused-additions-{side}-companion-search-limit",
                $"断られる追加: {children} 本の外部キーの追加を全部名指しし、一緒に選べば通る変更は"
                    + (isSearched ? "全部に添える" : "どれにも添えない（探す手間の上限を超える）"),
                AllDialects
            )
            .LiveWith(w => ManyChildrenTables(w.Live, w.Capability, children, changed: false))
            .TargetWith(w => ManyChildrenTables(w.Target, w.Capability, children, changed: true))
            .Select(items =>
            {
                foreach (var item in items)
                {
                    item.IsSelected = item.Kind == SchemaDiffKind.AddForeignKey;
                }
            })
            .Expect(e =>
            {
                foreach (var dialect in AllDialects)
                {
                    var refused = dialect == DialectNames.Sqlite ? 0 : children;
                    e.For(
                        dialect,
                        x =>
                            x.Refused.Count("*", refused)
                                .PassesWith.Count(
                                    "AddForeignKey ls_c*: [AlterColumn ls_c*.a]",
                                    isSearched ? refused : 0
                                )
                                .PassesWith.Count(
                                    "AddForeignKey ls_c*: not searched",
                                    isSearched ? 0 : refused
                                )
                    );
                }
            })
            .Tagged(RefusedSelectionTag);

    /// <summary>親 1 つと、型の合わない外部キーを足す子の表の並び（子の列の型の変更を選べば通る）</summary>
    private static void ManyChildrenTables(
        ExpectationSchema schema,
        string dialect,
        int children,
        bool changed
    )
    {
        var id = X.IntType(dialect);
        schema.Table("ls_p", S.Pk("id", id));

        for (var i = 0; i < children; i++)
        {
            var child = $"ls_c{i:000}";
            schema.Table(child, S.Pk("id", id), S.NotNull("a", changed ? id : TextType(dialect)));

            if (changed)
            {
                schema.Fk("ls_p", child, $"fk_ls_{i:000}", ("id", "a"));
            }
        }
    }

    /// <summary>整数の型の方言の、整数と組めない文字列の型</summary>
    private static string TextTypeOf(string integerType) =>
        TextType(AllDialects.First(d => X.IntType(d) == integerType));

    /// <summary>初めから選ばない型の組の外部キーの追加を、利用者が選ぶ行</summary>
    private static ScenarioRow<SyncPlanExpectationInput> SelectedAdditionRow(
        ForeignKeyAdditionVerdict answer
    )
    {
        var dialects = DialectsOf(answer);
        var flows = answer != ForeignKeyAdditionVerdict.Refuses;

        return Row(
                $"plan-fk-addition-selected-{NameOf(answer)}",
                "外部キーの型の答え: 初めから選ばない外部キーの追加を選ぶと、"
                    + (
                        flows
                            ? "行を断ることがあると知らせて足す"
                            : "必ず断られると名指しし、何も変えずに止まる"
                    ),
                dialects
            )
            .LiveWith(w => AnswerTables(w.Live, w.Capability, answer, null))
            .TargetWith(w => AnswerTables(w.Target, w.Capability, answer, "sa_p"))
            .Select(X.SelectSelectable)
            .Expect(e =>
            {
                e.Excluded.Empty().Sections.Contains("AddForeignKey: *");

                if (flows)
                {
                    e.Refused.Empty()
                        .Warnings.Contains("SelectedForeignKeyTypesUncertain(sa_c): *");
                }
                else
                {
                    e.Refused.Exact(
                            "AddForeignKey sa_c*: TypesRefused fk_sa (sa_c.pid * > sa_p.id *)"
                        )
                        .Warnings.Absent("SelectedForeignKeyTypesUncertain*");
                }
            })
            .OnRealDatabase(r =>
            {
                foreach (var dialect in dialects)
                {
                    var types = TypesOf(answer, dialect);
                    r.Setup(X.Insert(dialect, "sa_p", ["id"], types.ParentValue), dialect);
                    r.Query(
                        "witness-same-value-row",
                        X.Insert(dialect, "sa_c", ["id", "pid"], $"1, {types.ChildValue}"),
                        dialect
                    );
                }

                r.Expect(e =>
                {
                    e.Outcome.Exact(flows ? "committed" : "failed: *")
                        .After.Count("fk *", flows ? 1 : 0);

                    // 付いた外部キーは、親と同じ値の子の行を断る（既定で選ばない理由の裏取り）
                    if (flows)
                    {
                        e.Probe("witness-same-value-row").Exact("error *");
                    }
                    else
                    {
                        e.Probe("witness-same-value-row").Empty();
                    }
                });
            })
            .Tagged(AdditionAnswerTag(answer));
    }

    /// <summary>外部キーを、型の答えの組になる別の親へ付け替える行（子の表に行がある）</summary>
    /// <remarks>
    /// 必ず断ると分かっている組は、DDL が暗黙コミットされる方言でも古い外部キーを外さない。断るか分からない組と行を断る組は、知らせて流し、
    /// 断られれば古い外部キーが外れたまま止まる（止まった後の一覧が受ける）。
    /// </remarks>
    private static ScenarioRow<SyncPlanExpectationInput> RetargetedRow(
        ForeignKeyAdditionVerdict answer
    )
    {
        var dialects = DialectsOf(answer);

        return Row(
                $"plan-fk-addition-retargeted-{NameOf(answer)}",
                "外部キーの型の答え: 外部キーを型の違う別の親へ付け替えると、必ず断られる組では古い外部キーが残る",
                dialects
            )
            .LiveWith(w => AnswerTables(w.Live, w.Capability, answer, "sa_o"))
            .TargetWith(w => AnswerTables(w.Target, w.Capability, answer, "sa_p"))
            .Select(X.SelectSelectable)
            .Expect(e =>
            {
                e.Excluded.Empty();

                if (answer == ForeignKeyAdditionVerdict.Refuses)
                {
                    e.Refused.Exact(
                        "AlterForeignKey sa_c*: TypesRefused fk_sa (sa_c.pid * > sa_p.id *)"
                    );
                }
                else
                {
                    e.Refused.Empty()
                        .Warnings.Count(
                            "SelectedForeignKeyTypesUncertain(sa_c): fk_sa *",
                            answer == ForeignKeyAdditionVerdict.Accepts ? 0 : 1
                        );
                }
            })
            .OnRealDatabase(r =>
            {
                foreach (var dialect in dialects)
                {
                    var types = TypesOf(answer, dialect);
                    r.Setup(
                        X.Insert(dialect, "sa_p", ["id"], types.ParentValue)
                            + "\n"
                            + X.Insert(dialect, "sa_o", ["id"], types.ChildValue)
                            + "\n"
                            + X.Insert(dialect, "sa_c", ["id", "pid"], $"1, {types.ChildValue}"),
                        dialect
                    );
                }

                r.Expect(e =>
                {
                    foreach (var dialect in dialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                if (answer == ForeignKeyAdditionVerdict.Refuses)
                                {
                                    x.Outcome.Exact("failed: *").Unchanged().After.Count("fk *", 1);
                                }
                                else if (LosesOldSide(dialect))
                                {
                                    x.Outcome.Exact("failed: *").After.Count("fk *", 0);
                                }
                                else
                                {
                                    x.Outcome.Exact("committed")
                                        .AfterDiff.Empty()
                                        .After.Count("fk *", 1);
                                }
                            }
                        );
                    }
                });
            })
            .Tagged(AdditionAnswerTag(answer));

        // 在る行を断る組と、受けるか分からない組のうち数と RAW の組は、古い外部キーが外れた後で断られる
        bool LosesOldSide(string dialect) =>
            answer == ForeignKeyAdditionVerdict.RefusesExistingRows
            || answer == ForeignKeyAdditionVerdict.Unknown && dialect == DialectNames.Oracle;
    }

    /// <summary>答えの型の組を持つ親 sa_p と子 sa_c、子と同じ型の親 sa_o</summary>
    /// <param name="schema">足す先</param>
    /// <param name="dialect">方言</param>
    /// <param name="answer">型の組の答え</param>
    /// <param name="parent">外部キーの親（無ければ外部キーを作らない）</param>
    private static void AnswerTables(
        ExpectationSchema schema,
        string dialect,
        ForeignKeyAdditionVerdict answer,
        string? parent
    )
    {
        var (childType, parentType, _, _) = TypesOf(answer, dialect);
        schema.Table("sa_p", S.Pk("id", parentType));
        schema.Table("sa_o", S.Pk("id", childType));
        schema.Table("sa_c", S.Pk("id", X.IntType(dialect)), S.NotNull("pid", childType));

        if (parent is not null)
        {
            schema.Fk(parent, "sa_c", "fk_sa", ("id", "pid"));
        }
    }

    /// <summary>
    /// 断られる外部キーの追加を、参照される主キーを移す同期（外部キー <c>fk_ra</c> を外して付け直す）と一緒に選ぶ行
    /// </summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">断られる追加の説明</param>
    /// <param name="live">DB の、断られる追加のための表</param>
    /// <param name="target">図の、断られる追加のための表と外部キー</param>
    /// <param name="refused">断る方言</param>
    /// <param name="rebuiltName">図での、付け直す外部キーの名前（省くと DB と同じ）</param>
    private static ScenarioRow<SyncPlanExpectationInput> RefusedBesideRebuildRow(
        string shape,
        string description,
        Action<ExpectationSchema, string> live,
        Action<ExpectationSchema, string> target,
        string[] refused,
        string rebuiltName = "fk_ra"
    ) =>
        Row(
                $"plan-refused-addition-beside-rebuild-{shape}",
                $"断られる追加: {description}を、別の外部キーを外して付け直す同期と一緒に選んでも、その外部キーは残る",
                AllDialects
            )
            .LiveWith(w =>
            {
                var type = X.IntType(w.Capability);
                RebuiltParentTables(w.Live, type, "fk_ra", moved: false);
                live(w.Live, type);
            })
            .TargetWith(w =>
            {
                var type = X.IntType(w.Capability);
                RebuiltParentTables(w.Target, type, rebuiltName, moved: true);
                target(w.Target, type);
            })
            .Select(items =>
            {
                // 名前を持つ古い外部キーの削除と、同じ外部キーの新しい名前での追加は選ばない
                X.SelectSelectable(items);

                foreach (
                    var item in items.Where(i =>
                        i.Kind == SchemaDiffKind.DropForeignKey
                        || i.Kind == SchemaDiffKind.AddForeignKey && i.TableName == "ra_c"
                    )
                )
                {
                    item.IsSelected = false;
                }
            })
            .Expect(e =>
            {
                e.Excluded.Empty();

                foreach (var dialect in AllDialects)
                {
                    e.For(
                        dialect,
                        x =>
                        {
                            if (refused.Contains(dialect))
                            {
                                x.Refused.Exact("AddForeignKey ra_d*: *");
                            }
                            else
                            {
                                x.Refused.Empty();
                            }
                        }
                    );
                }
            })
            .OnRealDatabase(r =>
                r.Expect(e =>
                {
                    e.After.Count("fk ra_c *", 1);

                    foreach (var dialect in AllDialects)
                    {
                        e.For(
                            dialect,
                            x =>
                                x.Outcome.Exact(
                                        refused.Contains(dialect) ? "failed: *" : "committed"
                                    )
                                    .After.Count("fk ra_d *", refused.Contains(dialect) ? 0 : 1)
                        );
                    }
                })
            )
            .Tagged(RefusedSelectionTag);

    /// <summary>参照される主キーを id から code へ移す親 ra_p（移した後は id に一意制約）と、その子 ra_c と、別の親 ra_q</summary>
    private static void RebuiltParentTables(
        ExpectationSchema s,
        string type,
        string name,
        bool moved
    )
    {
        s.Table(
            "ra_p",
            moved ? S.NotNull("id", type) : S.Pk("id", type),
            moved ? S.Pk("code", type) : S.NotNull("code", type)
        );
        s.Table("ra_q", S.Pk("id", type));
        s.Table("ra_c", S.Pk("id", type), S.NotNull("pid", type));
        s.Fk("ra_p", "ra_c", name, ("id", "pid"));

        if (moved)
        {
            s.Unique("ra_p", "uq_ra", "id");
        }
    }

    /// <summary>
    /// 外部キーを張った片方の端の列を、付け直すと行を断る型の組へ変える 3 行（MySQL）：図に外部キーが残れば列の変更が必ず断られ、図から
    /// 外部キーを消してその削除も選べば通り、図へ戻した外部キーは初めから選ばれない
    /// </summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="before">DB の両端の型</param>
    /// <param name="childAfter">図の子の列の型</param>
    /// <param name="parentAfter">図の親の列の型</param>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> HeldColumnChangeRows(
        string shape,
        string before,
        string childAfter,
        string parentAfter
    )
    {
        var changed = childAfter == before ? "hc_p.id" : "hc_c.pid";
        var change =
            $"両端が {before} の外部キーを張ったまま、子を {childAfter}・親を {parentAfter} へ変える";
        var tag = AllDialects
            .Except([DialectNames.MySql])
            .Aggregate(
                RefusedSelectionTag,
                (t, dialect) =>
                    t.Except(
                        dialect,
                        "付けられるが行を断る型の組へ、外部キーを張ったまま変える文を断るのは MySQL だけ"
                    )
            );

        yield return Row(
                $"plan-refused-column-change-under-fk-{shape}",
                $"断られる列の変更: {change}同期は、外部キーを外さず、列の変更が断られると名指しする（行の無い表でも断られる）",
                DialectNames.MySql
            )
            .LiveWith(w => HeldTables(w.Live, before, before, foreignKey: true))
            .TargetWith(w => HeldTables(w.Target, childAfter, parentAfter, foreignKey: true))
            .Select(X.SelectSelectable)
            .Expect(e =>
                e.Refused.Exact($"AlterColumn {changed}: ColumnHeldByForeignKey * (hc_c.fk_hc > *)")
                    .Excluded.Empty()
                    .Sections.Absent("DropForeignKey: *", "AddForeignKey: *")
            )
            .OnRealDatabase(r =>
                r.Expect(e => e.Outcome.Exact("failed: *").Unchanged().After.Count("fk *", 1))
            )
            .Tagged(tag);

        yield return Row(
                $"plan-refused-column-change-under-fk-{shape}-with-fk-drop",
                $"断られる列の変更: {change}同期は、図から外部キーを消してその削除も選べば通る",
                DialectNames.MySql
            )
            .LiveWith(w => HeldTables(w.Live, before, before, foreignKey: true))
            .TargetWith(w => HeldTables(w.Target, childAfter, parentAfter, foreignKey: false))
            .Select(X.SelectSelectable)
            .Expect(e => e.Refused.Empty().Excluded.Empty())
            .OnRealDatabase(r => r.Expect(e => e.Outcome.Exact("committed").AfterDiff.Empty()))
            .Tagged(tag);

        yield return Row(
                $"plan-refused-column-change-under-fk-{shape}-then-readded",
                $"断られる列の変更: 子が {childAfter}・親が {parentAfter} になった後に図へ戻した外部キーは、行を断ることがあるので初めから選ばない",
                DialectNames.MySql
            )
            .LiveWith(w => HeldTables(w.Live, childAfter, parentAfter, foreignKey: false))
            .TargetWith(w => HeldTables(w.Target, childAfter, parentAfter, foreignKey: true))
            .Expect(e =>
                e.Holds.Exact("AddForeignKey hc_c*: RowsMayBeRefused fk_hc (*) waits=[]")
                    .Refused.Empty()
                    .Sections.Empty()
            )
            .Tagged(tag);

        static void HeldTables(
            ExpectationSchema s,
            string childType,
            string parentType,
            bool foreignKey
        )
        {
            s.Table("hc_p", S.Pk("id", parentType));
            s.Table("hc_c", S.Pk("id", "int"), S.NotNull("pid", childType));

            if (foreignKey)
            {
                s.Fk("hc_p", "hc_c", "fk_hc", ("id", "pid"));
            }
        }
    }
}
