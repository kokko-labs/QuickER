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
/// DDL が暗黙コミットされる方言（MySQL・Oracle）で、順番どおりなら通る変更を通す行：無効化された主キーを持つ表の主キーの変更・
/// 前寄せが追い越してはいけない外部キーの削除・同じ定義の新しい外部キー 2 本・一意制約と名前を分け合う外部キー・同じ定義の 2 本の片方の付け替えともう片方の改名
/// </summary>
internal static partial class SyncPlanExpectationRows
{
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> ImplicitCommitOrderRows() =>
        [
            .. DisabledPrimaryKeyRows(),
            .. ChildSideKeyDropPrerequisiteRows(),
            .. UnmeasuredTypePrerequisiteRows(),
            .. NewSameDefinitionForeignKeyRows(),
            SharedNameForeignKeyOrderRow(rebuilt: false),
            SharedNameForeignKeyOrderRow(rebuilt: true),
            TwinForeignKeyRow(),
        ];

    // ---- 一意制約と名前を分け合う外部キーの並び（MySQL） ----

    /// <summary>
    /// 同じ同期が足す一意制約と名前を分け合い、断られることがある外部キー n の並び（MySQL）
    /// </summary>
    /// <remarks>
    /// 新しい外部キーは、付け直す外部キーより前に流すと、断られたときに付け直す外部キーが外れたまま残るので、最後に流す。作り直しは元の外部キーが
    /// 外れているので、新しい外部キーより前のまま動かさない。
    /// </remarks>
    /// <param name="rebuilt">n が作り直しか（偽なら新しい外部キー）</param>
    private static ScenarioRow<SyncPlanExpectationInput> SharedNameForeignKeyOrderRow(
        bool rebuilt
    ) =>
        Row(
                $"plan-shared-name-fk-{(rebuilt ? "rebuild-stays-before-new-fk" : "add-goes-after-readded-fk")}-mysql",
                rebuilt
                    ? "名前の分け合い: 一意制約と名前を分け合う外部キーの作り直しは、新しい外部キーより先に流す"
                    : "名前の分け合い: 一意制約と名前を分け合う新しい外部キーは、付け直す外部キーより後に流す",
                DialectNames.MySql
            )
            .Live(s =>
            {
                s.Tbl("so_p", ("id", "int", true), ("u", "int", false));
                s.Unique("so_p", "uq_u", "u");
                s.Tbl(
                    "so_c",
                    ("id", "int", true),
                    ("a", "int", false),
                    ("b", "int", false),
                    ("x", "int", false)
                );

                if (rebuilt)
                {
                    s.Fk("so_p", "so_c", "n", ("id", "a"));
                }
                else
                {
                    s.Fk("so_p", "so_c", "fk_b", ("u", "b"));
                }
            })
            .TargetFromLive(s =>
            {
                s.Unique("so_c", "n", "x");

                if (rebuilt)
                {
                    s.Relationships.Single(r => r.ConstraintName == "n").OnDelete =
                        ForeignKeyReferentialAction.Cascade;
                    s.Fk("so_p", "so_c", "fk_b", ("id", "b"));
                    return;
                }

                // 親のキーを外し、両端の型を変えるので、fk_b の付け直しは候補キーを証明できず、新しい外部キーより後ろに並ぶ
                s["so_p"].UniqueConstraints.Clear();
                s.Col("so_p", "u").DataType = "bigint";
                s.Col("so_c", "b").DataType = "bigint";
                s.Fk("so_p", "so_c", "n", ("id", "a"));
            })
            .Select(X.SelectSelectable)
            .Expect(e =>
                e.Refused.Empty()
                    .Warnings.Contains("ForeignKeySharesUniqueConstraintName(so_c): n (n)")
                    .Sections.Contains(
                        rebuilt
                            ? "AddForeignKey: AddForeignKey so_c.a fk=n; AddForeignKey so_c.b fk=fk_b"
                            : "AddForeignKey: AddForeignKey so_c.b fk=fk_b; AddForeignKey so_c.a fk=n"
                    )
            )
            .Tagged(
                RowTag
                    .Reason(
                        RowTagKind.NewFeature,
                        "断られることがある外部キーの追加を、外さずに流す同期の並びを確かめる"
                    )
                    .Except(DialectNames.SqlServer, SharedNameMySqlOnly)
                    .Except(DialectNames.PostgreSql, SharedNameMySqlOnly)
                    .Except(DialectNames.Oracle, SharedNameMySqlOnly)
                    .Except(DialectNames.Sqlite, SharedNameMySqlOnly)
            );

    private const string SharedNameMySqlOnly =
        "外部キーと一意制約の名前の重なりを、断られることがあると知らせるのは MySQL だけ（ほかの方言は必ず断るか、必ず受ける）";

    // ---- 無効化された主キー（Oracle） ----

    /// <summary>
    /// 主キーの変更は、DB の主キーが無効化されていても先に外すので、無効化された主キーの名前は、主キーを外す文より後ろの文が使える
    /// </summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> DisabledPrimaryKeyRows() =>
        [
            // 図の表が主キーを持たず、DB には無効化された主キーだけがある。付ける主キーの名前は、外す主キーの名前と同じ
            DisabledPrimaryKeyRow(
                "same-name-as-new-pk",
                "無効化された主キーと同じ名前の主キーを付ける変更は、外してから付ける",
                "PK_dk_a",
                s => HeldNameTable(s, "NUMBER(10)", "dk_a"),
                X.SelectSelectable,
                e => e.Sections.Exact("AlterPrimaryKey/Drop: *", "AlterPrimaryKey/Add: *"),
                e => e.After.Single("pk dk_a (id)")
            ),
            // 名前が違っても、Oracle は表に主キーを 2 つ持てないので、外す文が要る
            DisabledPrimaryKeyRow(
                "other-name-than-new-pk",
                "無効化された主キーと名前の違う主キーを付ける変更も、外してから付ける",
                "PK_dk_old",
                s => HeldNameTable(s, "NUMBER(10)", "dk_a"),
                X.SelectSelectable,
                e => e.Sections.Exact("AlterPrimaryKey/Drop: *", "AlterPrimaryKey/Add: *"),
                e => e.After.Single("pk dk_a (id)")
            ),
            // ほかの表の一意制約が、外す主キーの名前を使う（付ける主キーが同じ名前を使い続けるので、名前は空かない）
            DisabledPrimaryKeyRow(
                "name-reused-by-unique-of-other-table",
                "無効化された主キーの名前は、付ける主キーが使い続けるので、その名前をほかの表の一意制約へ付ける変更は断られると名指しする",
                "uq_dk",
                s =>
                {
                    HeldNameTable(s, "NUMBER(10)", "dk_a");
                    s.Unique("dk_b", "uq_dk", "v");
                },
                X.SelectSelectable,
                e =>
                    e.Excluded.Empty()
                        .Refused.Exact("AddUniqueConstraint dk_b*: NameHeld uq_dk (dk_a.uq_dk)"),
                null
            ),
            DisabledPrimaryKeyRow(
                "name-reused-by-fk-of-other-table",
                "無効化された主キーの名前は、付ける主キーが使い続けるので、その名前をほかの表の外部キーへ付ける変更は断られると名指しする",
                "fk_dk",
                s =>
                {
                    HeldNameTable(s, "NUMBER(10)", "dk_a");
                    s.Fk("dk_a", "dk_b", "fk_dk", ("id", "v"));
                },
                X.SelectSelectable,
                e =>
                    e.Excluded.Empty()
                        .Refused.Exact("AddForeignKey dk_b*: NameHeld fk_dk (dk_a.fk_dk)"),
                null
            ),
            // 主キーの変更を選ばなければ外す文が流れないので、名前は空かない
            DisabledPrimaryKeyRow(
                "name-held-while-pk-change-is-unselected",
                "主キーの変更を選ばなければ、無効化された主キーの名前を使う一意制約は断られると名指しする",
                "uq_dk",
                s =>
                {
                    HeldNameTable(s, "NUMBER(10)", "dk_a");
                    s.Unique("dk_b", "uq_dk", "v");
                },
                items => RealScenarios.SelectKinds(items, SchemaDiffKind.AddUniqueConstraint),
                e =>
                    e.Excluded.Empty()
                        .Refused.Exact("AddUniqueConstraint dk_b*: NameHeld uq_dk (dk_a.uq_dk)"),
                null
            ),
            // 主キーの変更が別の理由（主キーへ入れる列の追加を選ばない）で外れると、無効化された主キーは残る
            DisabledPrimaryKeyRow(
                "name-held-while-pk-change-is-excluded",
                "主キーの変更が計画から外れれば、無効化された主キーの名前を使う一意制約は断られると名指しする",
                "uq_dk",
                s =>
                {
                    s.Table(
                        "dk_a",
                        S.NotNull("id", "NUMBER(10)"),
                        S.NotNull("v", "NUMBER(10)"),
                        S.Pk("nk", "NUMBER(10)")
                    );
                    s.Unique("dk_b", "uq_dk", "v");
                },
                items =>
                    RealScenarios.SelectKinds(
                        items,
                        SchemaDiffKind.AlterPrimaryKey,
                        SchemaDiffKind.AddUniqueConstraint
                    ),
                e =>
                    e.Excluded.Exact("AlterPrimaryKey dk_a*")
                        .Warnings.Single("SelectedItemRequiresUnselectedItem(dk_a): *")
                        .Refused.Exact("AddUniqueConstraint dk_b*: NameHeld uq_dk (dk_a.uq_dk)"),
                null
            ),
        ];

    /// <summary>
    /// 主キーの無い図の表 dk_a に無効化された主キー <paramref name="disabledName"/> を持つ DB と、目標の図の行 1 本（Oracle）
    /// </summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="disabledName">無効化された主キーの名前</param>
    /// <param name="target">目標の図の dk_a と、dk_b・dk_c への変更（dk_b・dk_c は DB と同じ形で先に在る）</param>
    /// <param name="select">選び方</param>
    /// <param name="plan">計画の期待（<paramref name="after"/> があれば、外した項目も断られる項目も無いことを足す）</param>
    /// <param name="after">反映の後の期待（null なら、断られて何も変わらない）</param>
    /// <param name="heldName">DB の dk_c が持つ一意制約の名前（無ければ null）</param>
    private static ScenarioRow<SyncPlanExpectationInput> DisabledPrimaryKeyRow(
        string shape,
        string description,
        string disabledName,
        Action<ExpectationSchema> target,
        Action<IReadOnlyList<SchemaDiffItem>> select,
        Action<ExpectationBuilder> plan,
        Action<ExpectationBuilder>? after,
        string? heldName = null
    )
    {
        return Row(
                $"plan-disabled-primary-key-{shape}-oracle",
                $"[Integration] 無効化された主キー: {description}",
                DialectNames.Oracle
            )
            .Live(s =>
            {
                HeldNameKeylessTable(s, "NUMBER(10)", "dk_a");
                OtherTables(s);

                if (heldName is not null)
                {
                    s.Unique("dk_c", heldName, "v");
                }

                s.ExcludedConstraints.Add(
                    new SchemaImportWarning(
                        SchemaImportWarningKind.DisabledConstraintExcluded,
                        "dk_a",
                        disabledName,
                        "PRIMARY KEY"
                    )
                );
            })
            .Target(s =>
            {
                OtherTables(s);
                target(s);
            })
            .Select(select)
            .Expect(e =>
            {
                plan(e);

                if (after is not null)
                {
                    e.Excluded.Empty().Refused.Empty();
                }
            })
            .OnRealDatabase(r =>
                r.Setup(
                        $"ALTER TABLE \"dk_a\" ADD CONSTRAINT \"{disabledName}\" PRIMARY KEY (\"id\") DISABLE;"
                    )
                    .Expect(e =>
                    {
                        if (after is null)
                        {
                            ExpectStoppedUnchanged(e);
                            return;
                        }

                        e.Outcome.Exact("committed").AfterDiff.Empty();
                        after(e);
                    })
            )
            .Tagged(
                AllDialects
                    .Where(d => d != DialectNames.Oracle)
                    .Aggregate(
                        RowTag.Ledger("m7-sn1"),
                        (tag, dialect) => tag.Except(dialect, OnlyOracleDisablesKeys)
                    )
            );

        static void OtherTables(ExpectationSchema s)
        {
            HeldNameTable(s, "NUMBER(10)", "dk_b");
            HeldNameTable(s, "NUMBER(10)", "dk_c");
        }
    }

    // ---- 前寄せの前提（MySQL の子の端のキー） ----

    /// <summary>
    /// 残す外部キー fk_c（sa_c.x）の子の端のキー uq_key (x, y) の削除と、uq_key を参照する外部キーの削除・付け替え。uq_key の削除は
    /// 参照する外部キーを外した後でなければ必ず断られるので、前寄せは外部キーを外す文を追い越さない
    /// </summary>
    /// <remarks>
    /// 取込が持ち帰らない索引 (x) が sa_c にあれば uq_key の削除は通り、無ければ 1553 で断られる。計画は索引を知らないので、どちらも同じ計画に
    /// なる。索引の有無で、通る同期を止めないことと、断られたときに名指しの無い外部キーが消えないことの両方を見る。
    /// </remarks>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > ChildSideKeyDropPrerequisiteRows() =>
        [
            .. BothIndexStates(
                "dropped-fk",
                "uq_key を参照する外部キーの削除を連れて先頭へ移し、関係の無い外部キーの作り直しを後ろに残す",
                dropped: true,
                retargeted: false,
                [
                    "DropForeignKey: DropForeignKey sa_g fk=fk_g",
                    "DropUniqueConstraint: DropUniqueConstraint sa_c uq=uq_key",
                    "DropForeignKey: DropForeignKey sa_e fk=fk_e",
                    "AlterColumn: AlterColumn sa_p.k",
                    "AddForeignKey: *",
                ],
                []
            ),
            .. BothIndexStates(
                "retargeted-fk",
                "uq_key を参照する外部キーを後ろで付け直すなら前寄せせず、外して付け直す外部キーを名指しする",
                dropped: false,
                retargeted: true,
                [
                    "DropForeignKey: *",
                    "DropUniqueConstraint: DropUniqueConstraint sa_c uq=uq_key",
                    "AlterColumn: AlterColumn sa_p.k",
                    "AddForeignKey: *",
                ],
                ["sa_h): fk_h", "sa_e): fk_e"]
            ),
            .. BothIndexStates(
                "dropped-and-retargeted-fk",
                "uq_key を参照する外部キーの削除と付け替えが混ざれば前寄せせず、付け直す外部キーだけを名指しする",
                dropped: true,
                retargeted: true,
                [
                    "DropForeignKey: *",
                    "DropUniqueConstraint: DropUniqueConstraint sa_c uq=uq_key",
                    "AlterColumn: AlterColumn sa_p.k",
                    "AddForeignKey: *",
                ],
                ["sa_h): fk_h", "sa_e): fk_e"]
            ),
            .. BothIndexStates(
                "no-fk",
                "uq_key を参照する外部キーが無ければ、削除だけを先頭へ移す",
                dropped: false,
                retargeted: false,
                [
                    "DropUniqueConstraint: DropUniqueConstraint sa_c uq=uq_key",
                    "DropForeignKey: DropForeignKey sa_e fk=fk_e",
                    "AlterColumn: AlterColumn sa_p.k",
                    "AddForeignKey: *",
                ],
                []
            ),
            // 表の削除に伴う外部キーの削除は計画が足した文なので、連れて移すと、断られたときに表が残ったまま外部キーだけが消える
            .. BothIndexStates(
                "collateral-fk",
                "uq_key を参照する外部キーを表の削除のために外すなら前寄せせず、その外部キーも名指しする",
                dropped: true,
                retargeted: false,
                [
                    "DropForeignKey: *",
                    "DropUniqueConstraint: DropUniqueConstraint sa_c uq=uq_key",
                    "DropTable: *",
                    "AlterColumn: AlterColumn sa_p.k",
                    "AddForeignKey: *",
                ],
                ["sa_g): fk_g", "sa_e): fk_e"],
                tableDropped: true
            ),
            .. BothIndexStates(
                "dropped-fk-of-pk",
                "主キー (x, y) の解除も、参照する外部キーの削除を連れて先頭へ移す",
                dropped: true,
                retargeted: false,
                [
                    "DropForeignKey: DropForeignKey sa_g fk=fk_g",
                    "AlterPrimaryKey/Drop: *",
                    "DropForeignKey: DropForeignKey sa_e fk=fk_e",
                    "AlterColumn: AlterColumn sa_p.k",
                    "AlterPrimaryKey/Add: *",
                    "AddForeignKey: *",
                ],
                [],
                primary: true
            ),
            // 索引 (x) は fk_c だけを支え、fk_g (x, y) を支えるのは uq_key だけ。fk_g を残したままの削除は、索引があっても断られる
            .. BothIndexStates(
                "dropped-fk-of-same-child",
                "uq_key を子の列の索引に使う外部キーの削除も連れて先頭へ移す",
                dropped: true,
                retargeted: false,
                [
                    "DropForeignKey: DropForeignKey sa_c fk=fk_g",
                    "DropUniqueConstraint: DropUniqueConstraint sa_c uq=uq_key",
                    "DropForeignKey: DropForeignKey sa_e fk=fk_e",
                    "AlterColumn: AlterColumn sa_p.k",
                    "AddForeignKey: *",
                ],
                [],
                droppedFk: ("sa_q", "sa_c", ["x", "y"])
            ),
            .. BothIndexStates(
                "dropped-fk-to-key-head",
                "uq_key の先頭の列だけを参照する外部キーの削除も連れて先頭へ移す",
                dropped: true,
                retargeted: false,
                [
                    "DropForeignKey: DropForeignKey sa_g fk=fk_g",
                    "DropUniqueConstraint: DropUniqueConstraint sa_c uq=uq_key",
                    "DropForeignKey: DropForeignKey sa_e fk=fk_e",
                    "AlterColumn: AlterColumn sa_p.k",
                    "AddForeignKey: *",
                ],
                [],
                droppedFk: ("sa_c", "sa_g", ["x"])
            ),
        ];

    /// <summary>子の端のキーの削除の行を、取込が持ち帰らない索引の有る DB と無い DB の 2 本にする</summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="dropped">uq_key を参照する fk_g（sa_g）があり、この同期が外すか</param>
    /// <param name="retargeted">uq_key を参照する fk_h（sa_h）があり、この同期が親を sa_q へ替えるか</param>
    /// <param name="sections">計画のセクション</param>
    /// <param name="named">前後で外して付け直すと名指しする外部キー（「表): 名前」。前寄せする計画は無し）</param>
    /// <param name="tableDropped">fk_g を、選んだ削除でなく表 sa_g の削除で外すか</param>
    /// <param name="primary">sa_c のキー (x, y) が主キーで、この同期が (id) へ替えるか（偽なら一意制約 uq_key を外す）</param>
    /// <param name="droppedFk">
    /// fk_g の親の表・子の表・両端で同じ名前の列（省けば sa_c (x, y) を参照する sa_g）。(x, y) の一部を参照する形は、一意でないキーへの
    /// 外部キーを許す設定の DB にしか作れないので、索引の無い 1 本だけを、計画の照合だけで流す
    /// </param>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> BothIndexStates(
        string shape,
        string description,
        bool dropped,
        bool retargeted,
        string[] sections,
        string[] named,
        bool tableDropped = false,
        bool primary = false,
        (string Parent, string Child, string[] Columns)? droppedFk = null
    )
    {
        var key = primary ? "pk sa_c (x,*y)" : "uq sa_c uq_key *";
        var fkG = droppedFk ?? ("sa_c", "sa_g", ["x", "y"]);
        var planOnly = fkG.Columns.Length == 1;

        foreach (var indexed in planOnly ? [false] : new[] { true, false })
        {
            var row = Row(
                    $"plan-move-first-prerequisite-{shape}-{(indexed ? "indexed" : "unindexed")}-mysql",
                    $"[Integration] 前寄せの前提: MySQL で{description}（{(indexed ? "取込が持ち帰らない索引があり、削除は通る" : "ほかの索引が無く、削除は断られる")}）",
                    DialectNames.MySql
                )
                .Live(s =>
                {
                    s.Tbl("sa_p", ("k", "varbinary(10)", true));
                    s.Tbl(
                        "sa_c",
                        ("id", "int", !primary),
                        ("x", "binary(10)", primary),
                        ("y", "int", primary)
                    );

                    foreach (var column in s["sa_c"].Columns)
                    {
                        column.IsNullable = false;
                    }

                    if (primary)
                    {
                        s.PrimaryKeyOrder("sa_c", "x", "y");
                    }
                    else
                    {
                        s.Unique("sa_c", "uq_key", "x", "y");
                    }

                    s.Fk("sa_p", "sa_c", "fk_c", ("k", "x"));

                    if (indexed)
                    {
                        s.UnimportedIndex("sa_c", "x");
                    }

                    s.Tbl("sa_q", ("x", "binary(10)", true), ("y", "int", true));
                    s.PrimaryKeyOrder("sa_q", "x", "y");
                    s.Tbl(
                        "sa_e",
                        ("id", "int", true),
                        ("x", "binary(10)", false),
                        ("y", "int", false)
                    );
                    s.Fk("sa_q", "sa_e", "fk_e", ("x", "x"), ("y", "y"));

                    foreach (
                        var (table, name) in new[] { ("sa_g", "fk_g"), ("sa_h", "fk_h") }.Where(t =>
                            t.Item1 == "sa_g" ? dropped && fkG.Child == "sa_g" : retargeted
                        )
                    )
                    {
                        s.Tbl(
                            table,
                            ("id", "int", true),
                            ("x", "binary(10)", false),
                            ("y", "int", false)
                        );

                        if (table == "sa_h")
                        {
                            s.Fk("sa_c", table, name, ("x", "x"), ("y", "y"));
                        }
                    }

                    if (dropped)
                    {
                        s.Fk(fkG.Parent, fkG.Child, "fk_g", [.. fkG.Columns.Select(c => (c, c))]);
                    }
                })
                .TargetFromLive(s =>
                {
                    s.Col("sa_p", "k").DataType = "varbinary(20)";

                    if (primary)
                    {
                        SyncPlanFuzzGenerator.SetPrimaryKey(s["sa_c"], [s.Col("sa_c", "id")]);
                    }

                    s["sa_c"].UniqueConstraints.Clear();
                    s.Relationships.RemoveAll(r => r.ConstraintName is "fk_g" or "fk_h");
                    s.Relationships.Single(r => r.ConstraintName == "fk_e").OnDelete =
                        ForeignKeyReferentialAction.Cascade;

                    if (tableDropped)
                    {
                        s.Entities.RemoveAll(t => t.TableName == "sa_g");
                    }

                    if (retargeted)
                    {
                        s.Fk("sa_q", "sa_h", "fk_h", ("x", "x"), ("y", "y"));
                    }
                })
                .Select(items =>
                {
                    RealScenarios.SelectAll(items);

                    // 表の削除だけを選ぶ（fk_g を外す文は計画が足す）
                    foreach (
                        var item in items.Where(i =>
                            tableDropped
                            && i.Kind == SchemaDiffKind.DropForeignKey
                            && i.TableName == "sa_g"
                        )
                    )
                    {
                        item.IsSelected = false;
                    }
                })
                // 実 DB の取込と同じく、MySQL の文字列の列の最大バイト数を渡す（無いと sa_p.k の変更を必ず断られる文に数える）
                .Context(w => new SyncPlanContext
                {
                    LiveEntities = w.Live.Entities,
                    LiveRelationships = w.Live.Relationships,
                    ColumnByteLengths = SyncPlanFuzzDialect.ColumnByteLengths(
                        DialectNames.MySql,
                        w.Live.Entities
                    ),
                })
                .Expect(e =>
                {
                    e.Sections.Exact(sections);

                    foreach (var name in named)
                    {
                        e.Detached.Contains($"*({name}");
                    }
                })
                .Tagged(
                    KeyDropPrerequisiteTag(
                        DialectNames.Oracle,
                        "Oracle は外部キーの子の列に索引を要求しないので、子の端のキーの削除は断られない。測っていない型の列の変更の行が同じ規則を別に流す"
                    )
                );

            yield return planOnly
                ? row
                : row.OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        // fk_g の削除は利用者が選んだので、断られた同期でも外れたままでよい
                        // （表の削除のために外した fk_g は、計画が名指しする）
                        e.After.Absent($"fk {fkG.Child} fk_g *").After.Single("fk sa_c fk_c *");

                        if (indexed)
                        {
                            e.Outcome.Exact("committed");
                            e.After.Absent(key).After.Single("fk sa_e fk_e *");
                            e.AfterDiff.Empty();
                        }
                        else
                        {
                            e.Outcome.Exact(FailedPrefix + "*needed in a foreign key constraint*");
                            e.After.Single(key)
                                .After.Count("fk sa_e fk_e *", named.Length == 0 ? 1 : 0);
                        }
                    })
                );
        }
    }

    // ---- 前寄せの前提（Oracle の測っていない型） ----

    /// <summary>
    /// Oracle：受けるか分からない型へ変える列 a6_c.t を使う、ほかの制約（外部キーの子の端・親の端・一意制約・主キー）の削除・付け替え。同じ列に
    /// 触る制約を外す文を追い越さない（MySQL の子の端のキーと同じ規則）
    /// </summary>
    /// <remarks>測っていない組なので、同期の結果は固定せず、汎用の表明（名指しした外部キーだけが消えてよい）で見る。</remarks>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > UnmeasuredTypePrerequisiteRows() =>
        [
            UnmeasuredTypePrerequisiteRow(
                "dropped-fk",
                "同じ列を使う外部キーの削除を連れて先頭へ移す",
                AddUnmeasuredSibling,
                s => s.Relationships.RemoveAll(r => r.ConstraintName == "fk_x"),
                "fk a6_c fk_x *",
                [
                    "DropForeignKey: DropForeignKey a6_c fk=fk_x",
                    "AlterColumn: AlterColumn a6_c.t",
                    "DropForeignKey: DropForeignKey e6_c fk=fk_e",
                    "AddForeignKey: AddForeignKey e6_c.q fk=fk_e",
                ],
                []
            ),
            UnmeasuredTypePrerequisiteRow(
                "retargeted-fk",
                "同じ列を使う外部キーを後ろで付け直すなら前寄せせず、外して付け直す外部キーを名指しする",
                AddUnmeasuredSibling,
                RetargetUnmeasuredSibling,
                "fk a6_c fk_x *",
                ["DropForeignKey: *", "AlterColumn: AlterColumn a6_c.t", "AddForeignKey: *"],
                ["a6_c): fk_x", "e6_c): fk_e"]
            ),
            // 並びで先の a6_c.t は移せないので、次の b6_c.s を移す
            UnmeasuredTypePrerequisiteRow(
                "retargeted-fk-and-movable-change",
                "同じ列を使う外部キーを後ろで付け直すなら、その列は前寄せせず、前提の無いもう 1 つの列の変更を先頭へ移す",
                AddUnmeasuredSibling,
                s =>
                {
                    RetargetUnmeasuredSibling(s);
                    s.Col("b6_c", "s").DataType = "TIMESTAMP(6) WITH TIME ZONE";
                },
                "fk a6_c fk_x *",
                [
                    "AlterColumn: AlterColumn b6_c.s",
                    "DropForeignKey: *",
                    "AlterColumn: AlterColumn a6_c.t",
                    "AddForeignKey: *",
                ],
                ["a6_c): fk_x", "e6_c): fk_e"]
            ),
            UnmeasuredTypePrerequisiteRow(
                "dropped-unique-and-referencing-fk",
                "同じ列の一意制約の削除と、それを参照する外部キーの削除を、元の順のまま連れて先頭へ移す",
                s =>
                {
                    s.Unique("a6_c", "uq_t", "t");
                    s.Tbl(
                        "y6_c",
                        ("id", "NUMBER(10)", true),
                        ("t", "TIMESTAMP(6) WITH LOCAL TIME ZONE", false)
                    );
                    s.Fk("a6_c", "y6_c", "fk_y", ("t", "t"));
                },
                s =>
                {
                    s["a6_c"].UniqueConstraints.Clear();
                    s.Relationships.RemoveAll(r => r.ConstraintName == "fk_y");
                },
                "fk y6_c fk_y *",
                [
                    "DropForeignKey: DropForeignKey y6_c fk=fk_y",
                    "DropUniqueConstraint: DropUniqueConstraint a6_c uq=uq_t",
                    "AlterColumn: AlterColumn a6_c.t",
                    "DropForeignKey: DropForeignKey e6_c fk=fk_e",
                    "AddForeignKey: AddForeignKey e6_c.q fk=fk_e",
                ],
                []
            ),
            // 主キーの変更は利用者の選んだ項目でも、外した主キーを後ろで付け直す
            UnmeasuredTypePrerequisiteRow(
                "changed-primary-key",
                "同じ列を持つ主キーを後ろで付け直すなら前寄せせず、外して付け直す主キーも名指しする",
                s =>
                {
                    s.Col("a6_c", "t").IsPrimaryKey = true;
                    s.Col("a6_c", "t").IsNullable = false;
                    s.PrimaryKeyOrder("a6_c", "id", "t");
                },
                s => SyncPlanFuzzGenerator.SetPrimaryKey(s["a6_c"], [s.Col("a6_c", "id")]),
                "pk a6_c *",
                [
                    "DropForeignKey: DropForeignKey e6_c fk=fk_e",
                    "AlterPrimaryKey/Drop: *",
                    "AlterColumn: AlterColumn a6_c.t",
                    "AlterPrimaryKey/Add: *",
                    "AddForeignKey: AddForeignKey e6_c.q fk=fk_e",
                ],
                ["a6_c): PRIMARY KEY", "e6_c): fk_e"]
            ),
        ];

    /// <summary>a6_c.t を使うもう 1 本の外部キー fk_x と、付け替え先の列 a6_c.u を足す</summary>
    private static void AddUnmeasuredSibling(ExpectationSchema s)
    {
        const string type = "TIMESTAMP(6) WITH LOCAL TIME ZONE";
        s["a6_c"].Columns.Add(S.Nullable("u", type));
        s.Tbl("x6_p", ("t", type, true));
        s.Fk("x6_p", "a6_c", "fk_x", ("t", "t"));
    }

    /// <summary>fk_x を a6_c.u へ付け替える</summary>
    private static void RetargetUnmeasuredSibling(ExpectationSchema s)
    {
        s.Relationships.RemoveAll(r => r.ConstraintName == "fk_x");
        s.Fk("x6_p", "a6_c", "fk_x", ("t", "u"));
    }

    /// <summary>測っていない型の列の変更と、同じ列を使うほかの制約の行 1 本</summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="live">DB の図に、同じ列を使う制約を足す</param>
    /// <param name="target">DB と同じ図への変更（a6_c.t の型と fk_e の参照アクションの変更に足す）</param>
    /// <param name="before">同期の前の DB にあるはずの、その制約</param>
    /// <param name="sections">計画のセクション</param>
    /// <param name="named">
    /// 前後で外して付け直すと名指しする制約（「表): 名前」）。a6_c.t の変更は時間帯の有無も変えるので、種類は列が空でないと通らない変更
    /// </param>
    private static ScenarioRow<SyncPlanExpectationInput> UnmeasuredTypePrerequisiteRow(
        string shape,
        string description,
        Action<ExpectationSchema> live,
        Action<ExpectationSchema> target,
        string before,
        string[] sections,
        string[] named
    ) =>
        Row(
                $"plan-move-first-prerequisite-{shape}-oracle",
                $"[Integration] 前寄せの前提: Oracle で受けるか分からない型へ変える列は、{description}",
                DialectNames.Oracle
            )
            .Live(s =>
            {
                const string type = "TIMESTAMP(6) WITH LOCAL TIME ZONE";
                PresumedTypeTables(s, type, type);
                live(s);
            })
            .TargetFromLive(s =>
            {
                s.Col("a6_c", "t").DataType = "TIMESTAMP(6) WITH TIME ZONE";
                s.Relationships.Single(r => r.ConstraintName == "fk_e").OnDelete =
                    ForeignKeyReferentialAction.Cascade;
                target(s);
            })
            .Select(RealScenarios.SelectAll)
            .Expect(e =>
            {
                e.Sections.Exact(sections);

                foreach (var name in named)
                {
                    e.Detached.Contains($"*({name}");
                }
            })
            .OnRealDatabase(r => r.Expect(e => e.Before.Single(before)))
            .Tagged(
                KeyDropPrerequisiteTag(
                    DialectNames.MySql,
                    "MySQL は列の変更で外部キーを外し直す方言で、列の変更を断られるとみなす等級を持たない。子の端のキーの行が同じ規則を別に流す"
                )
            );

    /// <summary>前寄せの前提の行の札（台帳の項目 m7-sa1）</summary>
    /// <param name="other">行を流さない、暗黙コミットの方言</param>
    /// <param name="reason">その方言で流さない理由</param>
    private static RowTag KeyDropPrerequisiteTag(string other, string reason) =>
        RowTag
            .Ledger("m7-sa1")
            .Except(other, reason)
            .Except(
                DialectNames.SqlServer,
                "DDL をトランザクションで流す方言で、計画器は前寄せをしない（失敗は巻き戻る）"
            )
            .Except(
                DialectNames.PostgreSql,
                "DDL をトランザクションで流す方言で、計画器は前寄せをしない（失敗は巻き戻る）"
            )
            .Except(
                DialectNames.Sqlite,
                "再構築の方言で前寄せを作らず、キーの削除と列の変更は表の作り直しへ畳む"
            );

    // ---- 同じ定義の 2 本の付け替えと改名 ----

    /// <summary>同じ定義の 2 本の片方を付け替え、もう片方の名前だけを変える行の Id（付け直しの直後に止める段が名指す）</summary>
    internal const string TwinForeignKeyRowId =
        "realdb-twin-foreign-keys-one-moved-one-renamed-commits";

    /// <summary>
    /// 同じ定義の外部キー fk_a・fk_b の、fk_a を別の列へ付け替え、fk_b の名前だけを fk_c へ変える（2 本とも付け直される）
    /// </summary>
    /// <remarks>
    /// 付け直しの直後に止まったとき、外れたままの制約は無い。fk_a を「同じ定義の fk_c」と先に組にすると、fk_b の相手が無くなり、付いているのに
    /// 外れたままと数える。
    /// </remarks>
    private static ScenarioRow<SyncPlanExpectationInput> TwinForeignKeyRow() =>
        Row(
                TwinForeignKeyRowId,
                "[Integration] 同じ定義の外部キー 2 本: 片方を別の列へ付け替え、もう片方の名前だけを変える",
                DialectNames.SqlServer,
                DialectNames.PostgreSql,
                DialectNames.MySql
            )
            .LiveWith(w =>
            {
                TwinTables(w.Live, w.Capability);
                w.Live.Fk("tw_p", "tw_c", "fk_a", ("id", "x"));
                w.Live.Fk("tw_p", "tw_c", "fk_b", ("id", "x"));
            })
            .TargetWith(w =>
            {
                TwinTables(w.Target, w.Capability);
                w.Target.Fk("tw_p", "tw_c", "fk_a", ("id", "y"));
                w.Target.Fk("tw_p", "tw_c", "fk_c", ("id", "x"));
            })
            .Select(RealScenarios.SelectAll)
            .Expect(e =>
            {
                e.Excluded.Empty().Refused.Empty();
                e.For(
                    DialectNames.MySql,
                    x => x.Detached.Exact("Changed(tw_c): fk_a", "Renamed(tw_c): fk_b")
                );
            })
            .OnRealDatabase(r =>
                r.Expect(e =>
                    e.Outcome.Exact("committed")
                        .After.Single("fk tw_c fk_a (y) *", "fk tw_c fk_c (x) *")
                        .After.Absent("fk tw_c fk_b *")
                )
            )
            .Tagged(
                RowTag
                    .Reason(
                        RowTagKind.NewFeature,
                        "止まった同期の後の一覧が、同じ定義の 2 本を取り違えないことを、付け直しの直後に止めて確かめる行"
                    )
                    .Except(
                        DialectNames.Oracle,
                        "同じ定義の外部キーを 2 本持つ DB を作れない（ORA-02275）"
                    )
                    .Except(
                        DialectNames.Sqlite,
                        "取込が外部キーの名前を持ち帰らないので、名前だけの変更が差分にならない"
                    )
            );

    /// <summary>同じ定義の 2 本の行の表：親 tw_p(id PK)・子 tw_c(id PK, x, y)</summary>
    private static void TwinTables(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("tw_p", S.Pk("id", type));
        s.Table("tw_c", S.Pk("id", type), S.Nullable("x", type), S.Nullable("y", type));
    }

    // ---- 同じ定義の新しい外部キー ----

    /// <summary>
    /// 同じ定義（子の表・親の表・列の組）の新しい外部キーを 2 本選ぶ。同じ定義の外部キーを 2 本持てない Oracle だけが、後から作る側を外して
    /// 名指しし、ほかの方言は 2 本とも作る
    /// </summary>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > NewSameDefinitionForeignKeyRows() =>
        [
            .. NewSameDefinitionForeignKeyRow(
                "two-new",
                "新しい 2 本の 2 本目が断られると名指しする",
                s =>
                {
                    s.Fk("sd_p", "sd_c", "fk_a", ("id", "pid"));
                    s.Fk("sd_p", "sd_c", "fk_b", ("id", "pid"));
                },
                "fk_b",
                swapped: true
            ),
            // 名指しするのは、図の並びに依らず新しいほう（作り直しは元の外部キーが図と違うまま残るので、先に流す）
            .. NewSameDefinitionForeignKeyRow(
                "new-and-rebuilt",
                "別の列から付け替える 1 本と同じ定義の、新しい 1 本が断られると名指しする",
                s =>
                {
                    s.Relationships.RemoveAll(r => r.ConstraintName == "fk_z");
                    s.Fk("sd_p", "sd_c", "fk_a", ("id", "pid"));
                    s.Fk("sd_p", "sd_c", "fk_z", ("id", "pid"));
                },
                "fk_a",
                kept: "fk_z"
            ),
            // 列の組の並びを残す側の順に使うと、組の並びの先な新しいほうが先に流れ、作り直しが断られる
            .. NewSameDefinitionForeignKeyRow(
                "new-and-rebuilt-composite-reordered",
                "列の組の並びだけが違う作り直しと新しい 1 本でも、新しい 1 本が断られると名指しする",
                s =>
                {
                    s.Relationships.RemoveAll(r => r.ConstraintName == "fk_z");
                    s.Fk("sd_q", "sd_c", "fk_a", ("a", "qa"), ("b", "qb"));
                    s.Fk("sd_q", "sd_c", "fk_z", ("b", "qb"), ("a", "qa"));
                },
                "fk_a",
                kept: "fk_z"
            ),
            // どちらも DB にある 2 本を同じ定義へ作り直す。断られるほうは、元の定義のまま DB に残る
            .. NewSameDefinitionForeignKeyRow(
                "two-rebuilt",
                "同じ定義になる作り直し 2 本の 2 本目が断られると名指しする",
                s =>
                {
                    s.Relationships.RemoveAll(r => r.ConstraintName is "fk_y" or "fk_z");
                    s.Fk("sd_p", "sd_c", "fk_y", ("id", "pid"));
                    s.Fk("sd_p", "sd_c", "fk_z", ("id", "pid"));
                },
                "fk_z",
                kept: "fk_y",
                swapped: true,
                refusedKind: "AlterForeignKey",
                live: s => s.Fk("sd_p", "sd_c", "fk_y", ("id", "qa"))
            ),
            // 名前の無い外部キーは、DDL が付ける既定名で名指しする
            .. NewSameDefinitionForeignKeyRow(
                "two-new-unnamed",
                "名前の無い外部キーと名前のある外部キーの、2 本目が断られると名指しする",
                s =>
                {
                    s.Fk("sd_p", "sd_c", "fk_a", ("id", "pid"));
                    s.Fk("sd_p", "sd_c", null, ("id", "pid"));
                },
                "FK_sd_c_sd_p",
                swapped: true
            ),
            // 参照アクションは定義に数えない
            .. NewSameDefinitionForeignKeyRow(
                "two-new-other-action",
                "参照アクションだけが違う新しい 2 本の 2 本目も断られると名指しする",
                s =>
                {
                    s.Fk("sd_p", "sd_c", "fk_a", ("id", "pid"));
                    s.Fk("sd_p", "sd_c", "fk_b", ("id", "pid"));
                    // SQL Server は、同じ親からの連鎖の経路を 2 本持てない
                    s.Relationships.Single(r => r.ConstraintName == "fk_z").OnDelete =
                        ForeignKeyReferentialAction.NoAction;
                    s.Relationships.Single(r => r.ConstraintName == "fk_b").OnDelete =
                        ForeignKeyReferentialAction.Cascade;
                },
                "fk_b",
                swapped: true
            ),
            .. NewSameDefinitionForeignKeyRow(
                "two-new-composite-reordered",
                "列の組の並びだけが違う新しい 2 本の 2 本目も断られると名指しする",
                s =>
                {
                    s.Fk("sd_q", "sd_c", "fk_a", ("a", "qa"), ("b", "qb"));
                    s.Fk("sd_q", "sd_c", "fk_b", ("b", "qb"), ("a", "qa"));
                },
                "fk_b",
                swapped: true
            ),
            // 列の組の相手が違えば別の定義で、2 本とも作れる
            .. NewSameDefinitionForeignKeyRow(
                "two-new-composite-crossed",
                "同じ列でも組の相手が違う新しい 2 本は、2 本とも作る",
                s =>
                {
                    s.Fk("sd_q", "sd_c", "fk_a", ("a", "qa"), ("b", "qb"));
                    s.Fk("sd_q", "sd_c", "fk_b", ("a", "qb"), ("b", "qa"));
                },
                null
            ),
            // 子の表か親の表が違えば、列の名前が同じでも別の定義
            .. NewSameDefinitionForeignKeyRow(
                "two-new-other-child",
                "子の表だけが違う新しい 2 本は、2 本とも作る",
                s =>
                {
                    s.Fk("sd_p", "sd_c", "fk_a", ("id", "pid"));
                    s.Fk("sd_p", "sd_d", "fk_b", ("id", "pid"));
                },
                null
            ),
            .. NewSameDefinitionForeignKeyRow(
                "two-new-other-parent",
                "親の表だけが違う新しい 2 本は、2 本とも作る",
                s =>
                {
                    s.Fk("sd_p", "sd_c", "fk_a", ("id", "pid"));
                    s.Fk("sd_r", "sd_c", "fk_b", ("id", "pid"));
                },
                null
            ),
        ];

    /// <summary>
    /// 計画が作る同じ定義の外部キーの行（作り直す fk_z が消えないことも見る）と、目標の図の外部キーの並びを逆にした行（<c>-reversed</c>。計画だけ）
    /// </summary>
    /// <remarks>
    /// 新しい 2 本どうし・作り直し 2 本どうしは、図の並びで先の側が先に流れるので、並びを逆にすると断られる側が替わる。作り直しと新しい 1 本の組は、
    /// 図の並びに依らず作り直しが先に流れる。
    /// </remarks>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="target">DB と同じ図への変更</param>
    /// <param name="refused">Oracle で断られると名指しする外部キー（無ければ null）</param>
    /// <param name="kept">Oracle で先に流れる外部キー</param>
    /// <param name="swapped">図の並びを逆にすると、断られる側と先に流れる側が替わるか</param>
    /// <param name="refusedKind">Oracle で断られると名指しする項目の種類</param>
    /// <param name="live">DB の図への追加（無ければ null）</param>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > NewSameDefinitionForeignKeyRow(
        string shape,
        string description,
        Action<ExpectationSchema> target,
        string? refused,
        string kept = "fk_a",
        bool swapped = false,
        string refusedKind = "AddForeignKey",
        Action<ExpectationSchema>? live = null
    )
    {
        foreach (var reversed in (bool[])[false, true])
        {
            var (named, holder) = reversed && swapped ? (kept, refused) : (refused, kept);
            var row = Row(
                    $"plan-same-definition-fk-{shape}{(reversed ? "-reversed" : "")}",
                    $"[Integration] 同じ定義の外部キー: Oracle は{description}{(!reversed ? "" : swapped ? "。図の外部キーの並びを逆にすると、名指しする側も替わる" : "。図の外部キーの並びを逆にしても同じ")}",
                    AllDialects
                )
                .LiveWith(w =>
                {
                    var type = X.IntType(w.Capability);
                    w.Live.Table("sd_p", S.Pk("id", type));
                    w.Live.Table(
                        "sd_c",
                        S.Pk("id", type),
                        S.Nullable("pid", type),
                        S.Nullable("z", type),
                        S.Nullable("qa", type),
                        S.Nullable("qb", type)
                    );
                    w.Live.Table("sd_q", S.Pk("a", type), S.Pk("b", type));
                    w.Live.Table("sd_d", S.Pk("id", type), S.Nullable("pid", type));
                    w.Live.Table("sd_r", S.Pk("id", type));
                    w.Live.Fk("sd_p", "sd_c", "fk_z", ("id", "z"));
                    live?.Invoke(w.Live);
                })
                .TargetFromLive(s =>
                {
                    // SQLite の取込は外部キーの名前を持ち帰らないので、名前で引けるように組み直す
                    s.Relationships.Clear();
                    s.Fk("sd_p", "sd_c", "fk_z", ForeignKeyReferentialAction.Cascade, ("id", "z"));
                    live?.Invoke(s);
                    target(s);

                    if (reversed)
                    {
                        s.Relationships.Reverse();
                    }
                })
                .Select(X.SelectSelectable)
                .Expect(e =>
                {
                    foreach (var dialect in AllDialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                x.Excluded.Empty();

                                if (dialect == DialectNames.Oracle && named is not null)
                                {
                                    x.Refused.Exact(
                                        $"{refusedKind} sd_c*fk={named}: SameForeignKeyExists {named} (sd_c.{holder})"
                                    );
                                    return;
                                }

                                x.Refused.Empty();
                            }
                        );
                    }
                })
                .Tagged(RowTag.Ledger("m7-sn2"));

            if (!reversed)
            {
                row = row.OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        foreach (var dialect in AllDialects)
                        {
                            e.For(
                                dialect,
                                x =>
                                {
                                    if (dialect == DialectNames.Oracle && refused is not null)
                                    {
                                        // 作り直しは古い側を残すので、同じ名前の追加が 1 文目で断られ、何も変わらない
                                        if (refusedKind == "AlterForeignKey")
                                        {
                                            ExpectStoppedUnchanged(x);
                                            return;
                                        }

                                        // 断られる追加は最後に流れるので、ほかの変更は済んでいる
                                        x.Outcome.Exact("failed: *");
                                        x.After.Single("fk sd_c fk_z *", $"fk sd_c {kept} *")
                                            .After.Absent($"fk sd_c {refused} *");
                                        return;
                                    }

                                    x.Outcome.Exact("committed").AfterDiff.Empty();
                                }
                            );
                        }
                    })
                );
            }

            yield return row;
        }
    }
}
