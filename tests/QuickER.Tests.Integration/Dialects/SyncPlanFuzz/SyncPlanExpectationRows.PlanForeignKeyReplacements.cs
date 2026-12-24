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
/// 計画の段と実 DB の段の期待の行（同じ定義の外部キーを外す項目と作る項目の片方だけが計画から外れる形）。片方だけを流すと外部キーが消えるか
/// 2 本になるので、残りも外して <c>ForeignKeyReplacementWithdrawn</c> で名指しする
/// </summary>
/// <remarks>
/// <para>
/// 図の表は、子 <c>fr_c</c>（id・v・w・x）、親 <c>fr_p</c>（id・u）と <c>fr_p2</c>（id）。作る側が外れる理由は、足す一意制約 <c>n</c>（列 x）との
/// 名前の重なりを主に使い、規則ごとの行だけがほかの理由を使う。
/// </para>
/// <para>
/// どの行も、目標の図の表・外部キー・一意制約の並びを逆にした行（<c>-reversed</c>。計画の段だけ）と組にし、同じ期待で確かめる。
/// </para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    private const string ReplacementChild = "fr_c";

    /// <summary>外部キーを外す項目と作る項目の組の行の札</summary>
    private static RowTag ForeignKeyReplacementTag => RowTag.Ledger("e53-fk-replacement");

    /// <summary>同じ定義の外部キーを 2 本持つ DB の行の札（Oracle に流さない）</summary>
    private static RowTag DuplicateForeignKeyReplacementTag =>
        ForeignKeyReplacementTag.Except(
            DialectNames.Oracle,
            "同じ定義の外部キーを 2 本持つ DB を作れない（ORA-02275。宣言 AllowsDuplicateForeignKeyDefinitions が偽）"
        );

    /// <summary>1 方言の期待</summary>
    /// <param name="Excluded">計画から外す項目（並びは問わない）</param>
    /// <param name="Withdrawn">組の名指し（「外す外部キーの名前 → 作る外部キーの名前」）</param>
    /// <param name="Remaining">同期の後の外部キー（「子 名前 (列) -&gt; 親(列)」。名前を保存しない方言は名前を見ない）</param>
    private sealed record ReplacementExpectation(
        string[] Excluded,
        string[] Withdrawn,
        string[] Remaining
    )
    {
        /// <summary>外れたもう片方の理由の警告（ちょうど 1 件ずつ）</summary>
        public string[] Reasons { get; init; } = [];

        /// <summary>同期の結果</summary>
        public string Outcome { get; init; } = "committed";

        /// <summary>失敗した同期が DB を変えないか（取り込み直した図が前と同じ）</summary>
        public bool RollsBack { get; init; }
    }

    /// <summary>作る側だけが外れたときに、組の両方を外して DB の外部キーを残す期待</summary>
    private static ReplacementExpectation BothWithdrawn(
        string reason,
        string[]? remaining = null
    ) =>
        new(
            ["DropForeignKey fr_c fk=fk_old", "AddForeignKey fr_c.v fk=n"],
            ["fk_old → n"],
            remaining ?? [OldForeignKey]
        )
        {
            Reasons = [reason],
        };

    private const string OldForeignKey = "fr_c fk_old (v) -> fr_p(id)";
    private const string NameTakenReason = "ConstraintNameCollision(fr_c): n (fr_c)";

    /// <summary>外部キーを外す項目と作る項目の組の行</summary>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > PlanForeignKeyReplacementRows() =>
        (
            (IEnumerable<ScenarioRow<SyncPlanExpectationInput>>[])
                [
                    .. ReplacementReasonRows(),
                    .. ReplacementPairingRows(),
                    .. ReplacementRefusedRows(),
                    .. ReplacementRebuildDialectRows(),
                ]
        ).SelectMany(rows => rows);

    /// <summary>作る側が外れる理由（規則）ごとの行</summary>
    private static IEnumerable<
        IEnumerable<ScenarioRow<SyncPlanExpectationInput>>
    > ReplacementReasonRows() =>
        [
            ReplacementRows(
                "name-taken-in-diagram",
                "新しい名前 n を、同じ同期が足す一意制約が使う",
                (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
                (s, d) =>
                {
                    ReplacementTables(s, d).Unique("fr_c", "n", "x");
                    s.Fk("fr_p", "fr_c", "n", ("id", "v"));
                },
                d => Named(d, () => BothWithdrawn(NameTakenReason), OldForeignKey)
            ),
            ReplacementRows(
                "name-held-by-primary-key",
                "新しい名前を、DB の主キーの実際の名前が使う（MySQL は主キーの名前を持たないので改名が通る）",
                (s, d) =>
                {
                    ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v"));
                    s.PrimaryKeyNames["fr_c"] = "pk_real";
                },
                (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "pk_real", ("id", "v")),
                d =>
                    d switch
                    {
                        DialectNames.MySql => new([], [], ["fr_c pk_real (v) -> fr_p(id)"]),
                        DialectNames.Sqlite => new([], [], [OldForeignKey]),
                        _ => new(
                            ["DropForeignKey fr_c fk=fk_old", "AddForeignKey fr_c.v fk=pk_real"],
                            ["fk_old → pk_real"],
                            [OldForeignKey]
                        )
                        {
                            Reasons = ["ConstraintNameHeldInDatabase(fr_c): pk_real (fr_c)"],
                        },
                    }
            ),
            ReplacementRows(
                "name-held-by-unselected-drop",
                "新しい名前 n を DB の一意制約が使い、その削除を選ばない",
                (s, d) =>
                {
                    ReplacementTables(s, d).Unique("fr_c", "n", "x");
                    s.Fk("fr_p", "fr_c", "fk_old", ("id", "v"));
                },
                (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "n", ("id", "v")),
                d =>
                    Named(
                        d,
                        () => BothWithdrawn("SelectedItemRequiresUnselectedItem(fr_c): n (fr_c.n)"),
                        OldForeignKey
                    ),
                unselected: SchemaDiffKind.DropUniqueConstraint
            ),
            ReplacementRows(
                "set-null-on-not-null-column",
                "SET NULL の外部キーの改名と、子の列の NOT NULL 化（SET NULL を NOT NULL の列へ作れない方言だけが外す）",
                (s, d) =>
                    ReplacementTables(s, d)
                        .Fk(
                            "fr_p",
                            "fr_c",
                            "fk_old",
                            ForeignKeyReferentialAction.SetNull,
                            ("id", "v")
                        ),
                (s, d) =>
                {
                    ReplacementTables(s, d)
                        .Fk("fr_p", "fr_c", "n", ForeignKeyReferentialAction.SetNull, ("id", "v"));
                    s.Col("fr_c", "v").IsNullable = false;
                },
                d =>
                    d switch
                    {
                        DialectNames.SqlServer => BothWithdrawn(
                            "SetNullOnNotNullColumn(fr_c): n (v)"
                        ),
                        DialectNames.MySql => BothWithdrawn(
                            "SetNullOnNotNullColumn(fr_c): n (v)"
                        ) with
                        {
                            Outcome = "failed: *",
                            RollsBack = true,
                        },
                        DialectNames.Sqlite => new([], [], [OldForeignKey]),
                        _ => new([], [], ["fr_c n (v) -> fr_p(id)"]),
                    }
            ),
        ];

    /// <summary>組の決め方の行</summary>
    private static IEnumerable<
        IEnumerable<ScenarioRow<SyncPlanExpectationInput>>
    > ReplacementPairingRows()
    {
        yield return ReplacementRows(
            "action-changed-too",
            "名前と一緒に参照アクションも変える（定義は同じなので組になる）",
            (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                s.Fk("fr_p", "fr_c", "n", ForeignKeyReferentialAction.Cascade, ("id", "v"));
            },
            d => Named(d, () => BothWithdrawn(NameTakenReason), OldForeignKey)
        );
        yield return ReplacementRows(
            "parent-changed",
            "名前と一緒に親の表も変える（別の外部キーなので組にならず、選んだ削除は流れる）",
            (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                s.Fk("fr_p2", "fr_c", "n", ("id", "v"));
            },
            d =>
                Named(
                    d,
                    () =>
                        new(["AddForeignKey fr_c.v fk=n"], [], []) { Reasons = [NameTakenReason] },
                    "fr_c n (v) -> fr_p2(id)"
                )
        );
        yield return ReplacementRows(
            "column-changed",
            "名前と一緒に子の列も変える（別の外部キーなので組にならず、選んだ削除は流れる）",
            (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                s.Fk("fr_p", "fr_c", "n", ("id", "w"));
            },
            d =>
                Named(
                    d,
                    () =>
                        new(["AddForeignKey fr_c.w fk=n"], [], []) { Reasons = [NameTakenReason] },
                    "fr_c n (w) -> fr_p(id)"
                )
        );
        yield return ReplacementRows(
            "composite-pairs-in-other-order",
            "2 列の外部キーの改名で、列の組の並びだけが違う（並びを見ずに同じ定義とみなす）",
            (s, d) => PairKeyTables(s, d).Fk("fr_pp", "fr_c", "fk_old", ("a", "v"), ("b", "w")),
            (s, d) =>
            {
                PairKeyTables(s, d).Unique("fr_c", "n", "x");
                s.Fk("fr_pp", "fr_c", "n", ("b", "w"), ("a", "v"));
            },
            d =>
                Named(
                    d,
                    () =>
                        BothWithdrawn(NameTakenReason, ["fr_c fk_old (v,w) -> fr_pp(a,b)"]) with
                        {
                            Excluded =
                            [
                                "DropForeignKey fr_c fk=fk_old",
                                "AddForeignKey fr_c.* fk=n",
                            ],
                        },
                    "fr_c fk_old (v,w) -> fr_pp(a,b)"
                )
        );
        yield return ReplacementRows(
            "drop-only",
            "削除だけを選ぶ（組にならず、選んだとおり外部キーを外す）",
            (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "n", ("id", "v")),
            d => Named(d, () => new([], [], []), OldForeignKey),
            unselected: SchemaDiffKind.AddForeignKey
        );
        yield return ReplacementRows(
            "both-applied",
            "組の両方が計画に残る（改名が通る）",
            (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "n", ("id", "v")),
            d => Named(d, () => new([], [], ["fr_c n (v) -> fr_p(id)"]), OldForeignKey)
        );
        yield return ReplacementRows(
            "two-to-one",
            "同じ定義の 2 本を別の名前の 1 本にする（名前の順の先頭だけが組になり、残りの削除は流れる）",
            (s, d) => TwinForeignKeys(ReplacementTables(s, d)),
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                s.Fk("fr_p", "fr_c", "n", ("id", "v"));
            },
            d =>
                Named(
                    d,
                    () =>
                        new(
                            ["DropForeignKey fr_c fk=fk_a", "AddForeignKey fr_c.v fk=n"],
                            ["fk_a → n"],
                            ["fr_c fk_a (v) -> fr_p(id)"]
                        )
                        {
                            Reasons = [NameTakenReason],
                        },
                    OldForeignKey
                ),
            duplicated: true
        );
        yield return ReplacementRows(
            "two-to-one-in-other-order",
            "同じ定義の 2 本を 1 本にする（DB 側の並びが名前の順と逆でも、名前の順の先頭が組になる）",
            (s, d) =>
            {
                TwinForeignKeys(ReplacementTables(s, d));
                s.Relationships.Reverse();
            },
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                s.Fk("fr_p", "fr_c", "n", ("id", "v"));
            },
            d =>
                Named(
                    d,
                    () =>
                        new(
                            ["DropForeignKey fr_c fk=fk_a", "AddForeignKey fr_c.v fk=n"],
                            ["fk_a → n"],
                            ["fr_c fk_a (v) -> fr_p(id)"]
                        )
                        {
                            Reasons = [NameTakenReason],
                        },
                    OldForeignKey
                ),
            duplicated: true
        );
        yield return ReplacementRows(
            "two-to-one-prefers-same-action",
            "同じ定義の 2 本を 1 本にする（参照アクションが同じ fk_b が、名前の順で先の fk_a より先に組になる）",
            (s, d) =>
            {
                ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_a", ("id", "v"));
                s.Fk("fr_p", "fr_c", "fk_b", ForeignKeyReferentialAction.Cascade, ("id", "v"));
            },
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                s.Fk("fr_p", "fr_c", "n", ForeignKeyReferentialAction.Cascade, ("id", "v"));
            },
            d =>
                Named(
                    d,
                    () =>
                        new(
                            ["DropForeignKey fr_c fk=fk_b", "AddForeignKey fr_c.v fk=n"],
                            ["fk_b → n"],
                            ["fr_c fk_b (v) -> fr_p(id) del=Cascade"]
                        )
                        {
                            Reasons = [NameTakenReason],
                        },
                    "fr_c fk_b (v) -> fr_p(id) del=Cascade"
                ),
            duplicated: true
        );
        yield return ReplacementRows(
            "two-to-one-prefers-same-update-action",
            "同じ定義の 2 本を 1 本にする（ON UPDATE の参照アクションだけが違う 2 本も、参照アクションが同じ fk_b が組になる）",
            (s, d) =>
            {
                TwinForeignKeys(ReplacementTables(s, d));
                s.Relationships[^1].OnUpdate = ForeignKeyReferentialAction.Cascade;
            },
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                s.Fk("fr_p", "fr_c", "n", ("id", "v"));
                s.Relationships[^1].OnUpdate = ForeignKeyReferentialAction.Cascade;
            },
            d =>
                Named(
                    d,
                    () =>
                        new(
                            ["DropForeignKey fr_c fk=fk_b", "AddForeignKey fr_c.v fk=n"],
                            ["fk_b → n"],
                            ["fr_c fk_b (v) -> fr_p(id) del=NoAction upd=Cascade"]
                        )
                        {
                            Reasons = [NameTakenReason],
                        },
                    "fr_c fk_b (v) -> fr_p(id) del=NoAction upd=Cascade"
                ),
            duplicated: true
        );
        yield return ReplacementRows(
            "one-of-two",
            "同じ定義の 2 本の片方の名前だけを変える（変えない 1 本は差分に出ず、組にもならない）",
            (s, d) => TwinForeignKeys(ReplacementTables(s, d)),
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                s.Fk("fr_p", "fr_c", "fk_a", ("id", "v"));
                s.Fk("fr_p", "fr_c", "n", ("id", "v"));
            },
            d =>
                Named(
                    d,
                    () =>
                        new(
                            ["DropForeignKey fr_c fk=fk_b", "AddForeignKey fr_c.v fk=n"],
                            ["fk_b → n"],
                            ["fr_c fk_a (v) -> fr_p(id)", "fr_c fk_b (v) -> fr_p(id)"]
                        )
                        {
                            Reasons = [NameTakenReason],
                        },
                    "fr_c fk_a (v) -> fr_p(id)",
                    "fr_c fk_b (v) -> fr_p(id)"
                ),
            duplicated: true
        );
        yield return ReplacementRows(
            "one-of-two-beside-action-rebuild",
            "同じ定義の 2 本の片方の名前と、もう片方の参照アクションを変える（参照アクションだけの作り直しは組に入らず、計画に残る）",
            (s, d) => TwinForeignKeys(ReplacementTables(s, d)),
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                s.Fk("fr_p", "fr_c", "fk_a", ForeignKeyReferentialAction.Cascade, ("id", "v"));
                s.Fk("fr_p", "fr_c", "n", ("id", "v"));
            },
            d =>
                Named(
                    d,
                    () =>
                        new(
                            ["DropForeignKey fr_c fk=fk_b", "AddForeignKey fr_c.v fk=n"],
                            ["fk_b → n"],
                            [
                                "fr_c fk_a (v) -> fr_p(id) del=Cascade",
                                "fr_c fk_b (v) -> fr_p(id) del=NoAction",
                            ]
                        )
                        {
                            Reasons = [NameTakenReason],
                        },
                    "fr_c fk_a (v) -> fr_p(id) del=Cascade",
                    "fr_c fk_b (v) -> fr_p(id) del=NoAction"
                ),
            duplicated: true
        );
        yield return ReplacementRows(
            "both-of-two",
            "同じ定義の 2 本の名前を両方変え、片方の新しい名前だけが作れない（作れない組だけを外す）",
            (s, d) => TwinForeignKeys(ReplacementTables(s, d)),
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                s.Fk("fr_p", "fr_c", "fk_c", ("id", "v"));
                s.Fk("fr_p", "fr_c", "n", ("id", "v"));
            },
            d =>
                Named(
                    d,
                    () =>
                        new(
                            ["DropForeignKey fr_c fk=fk_b", "AddForeignKey fr_c.v fk=n"],
                            ["fk_b → n"],
                            ["fr_c fk_b (v) -> fr_p(id)", "fr_c fk_c (v) -> fr_p(id)"]
                        )
                        {
                            Reasons = [NameTakenReason],
                        },
                    "fr_c fk_a (v) -> fr_p(id)",
                    "fr_c fk_b (v) -> fr_p(id)"
                ),
            duplicated: true
        );
        yield return ReplacementRows(
            "shifted-names-create-withdrawn",
            "2 本の名前をずらし（fk_a → fk_b・fk_b → n）、鎖の端の追加が外れる（鎖の全部が外れる）",
            (s, d) => CrossedForeignKeys(ReplacementTables(s, d), "fk_a", "fk_b"),
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                CrossedForeignKeys(s, "fk_b", "n");
            },
            d =>
                Named(
                    d,
                    () =>
                        new(
                            [
                                "DropForeignKey fr_c fk=fk_a",
                                "AlterForeignKey fr_c.v fk=fk_b",
                                "AddForeignKey fr_c.w fk=n",
                            ],
                            ["fk_a → fk_b", "fk_b → n"],
                            CrossedLines
                        )
                        {
                            Reasons = [NameTakenReason],
                        },
                    CrossedLines
                )
        );
        yield return ReplacementRows(
            "old-name-used-by-other-table",
            "改名が外れて残る fk_old を、別の表の外部キーの追加が使う（名前の範囲が表ごとの PostgreSQL は両方持てる）",
            (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                s.Fk("fr_p", "fr_c", "n", ("id", "v"));
                s.Fk("fr_p", "fr_e", "fk_old", ("id", "v"));
            },
            d =>
                d switch
                {
                    DialectNames.PostgreSql => BothWithdrawn(
                        NameTakenReason,
                        [OldForeignKey, "fr_e fk_old (v) -> fr_p(id)"]
                    ),
                    DialectNames.Sqlite => new(
                        [],
                        [],
                        [OldForeignKey, "fr_e fk_old (v) -> fr_p(id)"]
                    ),
                    _ => new(
                        [
                            "DropForeignKey fr_c fk=fk_old",
                            "AddForeignKey fr_c.v fk=n",
                            "AddForeignKey fr_e.v fk=fk_old",
                        ],
                        ["fk_old → n"],
                        [OldForeignKey]
                    )
                    {
                        Reasons =
                        [
                            NameTakenReason,
                            "SelectedItemRequiresUnselectedItem(fr_e): fk_old (fr_c.fk_old)",
                        ],
                    },
                }
        );
        yield return ReplacementRows(
            "parent-key-rebuilt",
            "改名が外れ、同じ同期が親の主キーを移して一意制約で支える（残した外部キーを外して付け直す）",
            (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                s.Col("fr_p", "id").IsPrimaryKey = false;
                s.Col("fr_p", "u").IsPrimaryKey = true;
                s.Unique("fr_p", "uq_p_id", "id");
                s.Fk("fr_p", "fr_c", "n", ("id", "v"));
            },
            d => Named(d, () => BothWithdrawn(NameTakenReason), OldForeignKey)
        );
        yield return ReplacementRows(
            "both-ends-change-type",
            "改名が外れ、同じ同期が両端の列を同じ型へ変える（残した外部キーを外して付け直す）",
            (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                s.Col("fr_p", "id").DataType = X.BigIntType(d);
                s.Col("fr_c", "v").DataType = X.BigIntType(d);
                s.Fk("fr_p", "fr_c", "n", ("id", "v"));
            },
            d => Named(d, () => BothWithdrawn(NameTakenReason), OldForeignKey)
        );
    }

    /// <summary>残した外部キーを DB が理由に断る形の行（警告が予告し、消えたまま残るのは親のキーを失う外部キーだけ）</summary>
    private static IEnumerable<
        IEnumerable<ScenarioRow<SyncPlanExpectationInput>>
    > ReplacementRefusedRows()
    {
        yield return ReplacementRows(
            "child-type-changed",
            "改名と、子の列だけの型の変更（残した外部キーを理由に列の変更が断られる）",
            (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) =>
            {
                ReplacementTables(s, d).Fk("fr_p", "fr_c", "n", ("id", "v"));
                s.Col("fr_c", "v").DataType = TextType(d);
            },
            d => TypeMismatched(d)
        );
        yield return ReplacementRows(
            "parent-type-changed",
            "改名と、親の列だけの型の変更（残した外部キーを理由に列の変更が断られる）",
            (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) =>
            {
                ReplacementTables(s, d).Fk("fr_p", "fr_c", "n", ("id", "v"));
                s.Col("fr_p", "id").DataType = TextType(d);
            },
            d => TypeMismatched(d)
        );
        yield return ReplacementRows(
            "shifted-names-rebuild-withdrawn",
            "2 本の名前をずらし、鎖の途中の作り直しが型の食い違いで外れる（外さないと一方の定義が消え、もう一方が 2 本になる）",
            (s, d) => CrossedForeignKeys(ReplacementTables(s, d), "fk_a", "fk_b"),
            (s, d) =>
            {
                CrossedForeignKeys(ReplacementTables(s, d), "fk_b", "n");
                s.Col("fr_c", "v").DataType = TextType(d);
            },
            d =>
                Named(
                    d,
                    () =>
                        new(
                            [
                                "DropForeignKey fr_c fk=fk_a",
                                "AlterForeignKey fr_c.v fk=fk_b",
                                "AddForeignKey fr_c.w fk=n",
                            ],
                            ["fk_a → fk_b", "fk_b → n"],
                            CrossedLines
                        )
                        {
                            Outcome = "failed: *",
                            RollsBack = true,
                        },
                    CrossedLines
                )
        );
        yield return ReplacementRows(
            "swapped-names-rebuild-withdrawn",
            "2 本の名前を入れ替え、片方の作り直しが型の食い違いで外れる",
            (s, d) => CrossedForeignKeys(ReplacementTables(s, d), "fk_a", "fk_b"),
            (s, d) =>
            {
                CrossedForeignKeys(ReplacementTables(s, d), "fk_b", "fk_a");
                s.Col("fr_c", "w").DataType = TextType(d);
            },
            d =>
                Named(
                    d,
                    () =>
                        new(
                            ["AlterForeignKey fr_c.v fk=fk_b", "AlterForeignKey fr_c.w fk=fk_a"],
                            ["fk_a → fk_b", "fk_b → fk_a"],
                            CrossedLines
                        )
                        {
                            Outcome = "failed: *",
                            RollsBack = true,
                        },
                    CrossedLines
                )
        );
        yield return ReplacementRows(
            "type-changed-and-parent-key-dropped",
            "改名と、子の列の型の変更と、親の主キーの解除（型が食い違うので残した外部キーを外し直せず、解除か列の変更が断られる）",
            (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) =>
            {
                ReplacementTables(s, d).Fk("fr_p", "fr_c", "n", ("id", "v"));
                s.Col("fr_c", "v").DataType = TextType(d);
                s.Col("fr_p", "id").IsPrimaryKey = false;
            },
            d => TypeMismatched(d) with { Outcome = "failed: *", RollsBack = true }
        );
        yield return ReplacementRows(
            "parent-unique-dropped",
            "改名が外れ、残した外部キーが参照する親の一意制約の削除が断られる",
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_p", "uq_u", "u");
                s.Fk("fr_p", "fr_c", "fk_old", ("u", "v"));
            },
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                s.Fk("fr_p", "fr_c", "n", ("u", "v"));
            },
            d =>
                Named(
                    d,
                    () =>
                        BothWithdrawn(NameTakenReason, ["fr_c fk_old (v) -> fr_p(u)"]) with
                        {
                            Reasons =
                            [
                                NameTakenReason,
                                "UniqueConstraintDropMayBreakForeignKey(fr_p): *fk_old*",
                            ],
                        },
                    "fr_c fk_old (v) -> fr_p(u)"
                ) with
                {
                    Outcome = "failed: *",
                    RollsBack = true,
                }
        );
        yield return ReplacementRows(
            "parent-key-lost",
            "改名が外れ、同じ同期が親の主キーを外すので、残した外部キーを付け直せない（暗黙コミットの方言では、その外部キーだけが消えたまま残る）",
            (s, d) =>
            {
                ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v"));
                s.Fk("fr_p2", "fr_c", "fk_sib", ("id", "w"));
            },
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                s.Col("fr_p", "id").IsPrimaryKey = false;
                s.Fk("fr_p", "fr_c", "n", ("id", "v"));
                s.Fk("fr_p2", "fr_c", "fk_sib", ("id", "w"));
            },
            d =>
                Named(
                    d,
                    () =>
                        BothWithdrawn(
                            NameTakenReason,
                            RollsBackOnFailure(d)
                                ? [OldForeignKey, SiblingForeignKey]
                                : [SiblingForeignKey]
                        ) with
                        {
                            Reasons =
                            [
                                NameTakenReason,
                                "ForeignKeyRebuildMayLoseCandidateKey(fr_c): *fk_old*",
                            ],
                        },
                    OldForeignKey,
                    SiblingForeignKey
                ) with
                {
                    Outcome = "failed: *",
                    RollsBack = RollsBackOnFailure(d),
                }
        );
    }

    /// <summary>名前を保存しない方言の行（作り直しが互い違いに組まれ、片方だけが外れる）</summary>
    private static IEnumerable<
        IEnumerable<ScenarioRow<SyncPlanExpectationInput>>
    > ReplacementRebuildDialectRows()
    {
        // DB 側の 2 本の並び。差分は並びの順に組み、SQLite の取込は宣言と逆の並びで返すので、計画の段と実 DB の段で互い違いになる並びが逆になる
        foreach (
            var (dropped, otherParentFirst) in ((bool, bool)[])
                [(false, false), (false, true), (true, false), (true, true)]
        )
        {
            yield return ReplacementRows(
                (dropped ? "unnamed-drop-and-rebuild" : "unnamed-crossed-rebuilds")
                    + (otherParentFirst ? "-other-parent-first" : ""),
                "同じ子の列から fr_p と fr_p2 への 2 本を CASCADE に"
                    + (dropped ? "（fr_p への 1 本は図から消す）" : "")
                    + "し、fr_p2 の主キーの移動だけを選ばない（名前を持たない SQLite の差分は、2 本を互い違いに組む）",
                (s, d) =>
                {
                    MovedKeyTables(s, d, target: false);
                    s.Fk("fr_p", "fr_c", "fk_a", ("id", "v"));
                    s.Fk("fr_p2", "fr_c", "fk_b", ("id", "v"));

                    if (otherParentFirst)
                    {
                        s.Relationships.Reverse();
                    }
                },
                (s, d) =>
                {
                    MovedKeyTables(s, d, target: true);
                    s.Fk("fr_p2", "fr_c", "fk_b", ForeignKeyReferentialAction.Cascade, ("id", "v"));

                    if (!dropped)
                    {
                        s.Fk(
                            "fr_p",
                            "fr_c",
                            "fk_a",
                            ForeignKeyReferentialAction.Cascade,
                            ("id", "v")
                        );
                    }
                },
                d => UnnamedRebuild(d, dropped, crossed: !otherParentFirst),
                unselected: SchemaDiffKind.AlterPrimaryKey,
                // 2 本とも残す図の並びを逆にすると互い違いかどうかが入れ替わる（1 本だけ残す図は並びが変わらない）
                reversedExpected: d =>
                    UnnamedRebuild(d, dropped, crossed: otherParentFirst != dropped),
                realExpected: d => UnnamedRebuild(d, dropped, crossed: otherParentFirst)
            );
        }
    }

    /// <summary>
    /// fr_p2 への作り直しだけが、選んでいない主キーの変更を前提にして外れる形の期待。残した fr_p2 への外部キーが参照する一意制約の削除が断られる
    /// </summary>
    /// <param name="dialect">方言</param>
    /// <param name="dropped">fr_p への 1 本を図から消すか</param>
    /// <param name="crossed">SQLite の差分が 2 本を互い違いに組むか</param>
    private static ReplacementExpectation UnnamedRebuild(string dialect, bool dropped, bool crossed)
    {
        string[] excluded = ["AlterForeignKey fr_c.v fk=fk_b"];
        string[] withdrawn = [];

        if (dialect == DialectNames.Sqlite && crossed)
        {
            // 互い違いの組では、fr_p への 1 本の作り直しか、fr_p2 への 1 本の削除が、外れた作り直しの相手になる
            excluded =
            [
                .. excluded,
                dropped ? "DropForeignKey fr_c fk=fk_b" : "AlterForeignKey fr_c.v fk=fk_a",
            ];
            withdrawn = dropped ? ["fk_b"] : ["fk_a", "fk_b"];
        }

        return new(excluded, withdrawn, ["fr_c fk_a (v) -> fr_p(id)", "fr_c fk_b (v) -> fr_p2(id)"])
        {
            Reasons =
            [
                "SelectedItemRequiresUnselectedItem(fr_c): fk_b (PRIMARY KEY)",
                "UniqueConstraintDropMayBreakForeignKey(fr_p2): fr_c.fk_b",
            ],
            Outcome = "failed: *",
            RollsBack = true,
        };
    }

    /// <summary>「外す側と作る側の組の行」の 1 組（通常の並びと、目標の図の並びを逆にした行）</summary>
    /// <param name="shape">行の Id の後ろ</param>
    /// <param name="description">行の説明</param>
    /// <param name="live">DB 側の図（方言の型で組む）</param>
    /// <param name="target">目標の図</param>
    /// <param name="expected">方言ごとの期待</param>
    /// <param name="unselected">選ばない項目の種類</param>
    /// <param name="duplicated">同じ定義の外部キーを 2 本持つ DB か（Oracle に流さない）</param>
    /// <param name="reversedExpected">並びを逆にした行の期待（省けば <paramref name="expected"/>）</param>
    /// <param name="realExpected">実 DB の段の期待（省けば <paramref name="expected"/>。取込が返す外部キーの並びが DB 側の図と違う形で使う）</param>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> ReplacementRows(
        string shape,
        string description,
        Action<S, string> live,
        Action<S, string> target,
        Func<string, ReplacementExpectation> expected,
        SchemaDiffKind? unselected = null,
        bool duplicated = false,
        Func<string, ReplacementExpectation>? reversedExpected = null,
        Func<string, ReplacementExpectation>? realExpected = null
    )
    {
        string[] dialects = [.. AllDialects.Where(d => !duplicated || d != DialectNames.Oracle)];

        foreach (var reversed in (bool[])[false, true])
        {
            var expectation = reversed ? reversedExpected ?? expected : expected;
            var row = Row(
                    $"plan-fk-replacement-{shape}{(reversed ? "-reversed" : "")}",
                    $"外部キーを外す項目と作る項目の組: {description}{(!reversed ? "" : reversedExpected is null ? "。図の並びを逆にしても同じ" : "。図の並びを逆にした形")}",
                    dialects
                )
                .LiveWith(w => live(w.Live, w.Capability))
                .TargetWith(w =>
                {
                    target(w.Target, w.Capability);

                    if (reversed)
                    {
                        w.Target.Entities.Reverse();
                        w.Target.Relationships.Reverse();
                        w.Target.Entities.ForEach(e => e.UniqueConstraints.Reverse());
                    }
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
                    foreach (var dialect in dialects)
                    {
                        e.For(dialect, x => ExpectReplacementPlan(x, expectation(dialect)));
                    }
                });

            if (!reversed)
            {
                row = row.OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        foreach (var dialect in dialects)
                        {
                            e.For(
                                dialect,
                                x =>
                                    ExpectReplacementResult(
                                        x,
                                        dialect,
                                        (realExpected ?? expected)(dialect)
                                    )
                            );
                        }
                    })
                );
            }

            yield return row.Tagged(
                duplicated ? DuplicateForeignKeyReplacementTag : ForeignKeyReplacementTag
            );
        }
    }

    /// <summary>計画の段の期待（外す項目・組の名指し・もう片方の理由）</summary>
    private static void ExpectReplacementPlan(ExpectationBuilder x, ReplacementExpectation expected)
    {
        x.Excluded.Unordered(expected.Excluded)
            .Warnings.Count("ForeignKeyReplacementWithdrawn*", expected.Withdrawn.Length);

        foreach (var names in expected.Withdrawn)
        {
            x.Warnings.Single($"ForeignKeyReplacementWithdrawn({ReplacementChild}): {names}");
        }

        foreach (var reason in expected.Reasons)
        {
            x.Warnings.Single(reason);
        }
    }

    /// <summary>実 DB の段の期待（同期の結果と、同期の後の外部キーの全部）</summary>
    private static void ExpectReplacementResult(
        ExpectationBuilder x,
        string dialect,
        ReplacementExpectation expected
    )
    {
        x.Outcome.Exact(expected.Outcome)
            .Excluded.Count("*", expected.Excluded.Length)
            .Warnings.Count("ForeignKeyReplacementWithdrawn*", expected.Withdrawn.Length)
            .After.Count("fk *", expected.Remaining.Length);

        // 「子 名前 残り」に分け、名前を保存しない方言では名前を見ない（同じ定義の 2 本は同じ文になるので、本数で照らす）
        var lines = expected
            .Remaining.Select(line => line.Split(' ', 3))
            .GroupBy(parts =>
                $"fk {parts[0]} {(dialect == DialectNames.Sqlite ? "*" : parts[1])} {parts[2]}*"
            );

        foreach (var line in lines)
        {
            x.After.Count(line.Key, line.Count());
        }

        if (expected.RollsBack)
        {
            x.Unchanged();
        }
    }

    /// <summary>制約の名前を持つ方言の期待（持たない SQLite では、名前だけの違いが差分に出ない）</summary>
    /// <param name="dialect">方言</param>
    /// <param name="named">名前を持つ方言の期待</param>
    /// <param name="unnamed">SQLite の同期の後の外部キー</param>
    private static ReplacementExpectation Named(
        string dialect,
        Func<ReplacementExpectation> named,
        params string[] unnamed
    ) => dialect == DialectNames.Sqlite ? new([], [], unnamed) : named();

    /// <summary>改名の追加が型の食い違いで外れ、残した外部キーを理由に同期が断られる期待</summary>
    /// <param name="dialect">方言</param>
    private static ReplacementExpectation TypeMismatched(string dialect) =>
        Named(
            dialect,
            () =>
                BothWithdrawn("ForeignKeyColumnTypeMismatch(fr_c): n") with
                {
                    Reasons =
                    [
                        "ForeignKeyColumnTypeMismatch(fr_c): n",
                        "ForeignKeyColumnTypeMismatch(fr_c): fk_old",
                    ],
                    Outcome = "failed: *",
                    RollsBack = true,
                },
            OldForeignKey
        );

    /// <summary>失敗した同期が全部巻き戻る方言か（DDL が暗黙にコミットしない）</summary>
    private static bool RollsBackOnFailure(string dialect) =>
        dialect is DialectNames.SqlServer or DialectNames.PostgreSql or DialectNames.Sqlite;

    private const string SiblingForeignKey = "fr_c fk_sib (w) -> fr_p2(id)";

    /// <summary><see cref="CrossedForeignKeys"/> の DB 側の 2 本</summary>
    private static string[] CrossedLines =>
        ["fr_c fk_a (v) -> fr_p(id)", "fr_c fk_b (w) -> fr_p2(id)"];

    /// <summary>整数と並べられない文字列の型</summary>
    private static string TextType(string dialect) =>
        dialect switch
        {
            DialectNames.Oracle => "VARCHAR2(10)",
            DialectNames.Sqlite => "TEXT",
            _ => "varchar(10)",
        };

    /// <summary>親 2 つと子と、別の子の表</summary>
    private static S ReplacementTables(S s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("fr_p", S.Pk("id", type), S.NotNull("u", type));
        s.Table("fr_p2", S.Pk("id", type));
        s.Table(
            ReplacementChild,
            S.Pk("id", type),
            S.Nullable("v", type),
            S.Nullable("w", type),
            S.Nullable("x", type)
        );
        s.Table("fr_e", S.Pk("id", type), S.Nullable("v", type));
        return s;
    }

    /// <summary><see cref="ReplacementTables"/> に、主キーが 2 列の親を足す</summary>
    private static S PairKeyTables(S s, string dialect)
    {
        var type = X.IntType(dialect);
        ReplacementTables(s, dialect).Table("fr_pp", S.Pk("a", type), S.Pk("b", type));
        return s;
    }

    /// <summary><see cref="ReplacementTables"/> の fr_p2 に列 k を足し、id のキーを一意制約（DB）から主キー（目標の図）へ移す</summary>
    private static void MovedKeyTables(S s, string dialect, bool target)
    {
        ReplacementTables(s, dialect)["fr_p2"].Columns.Add(S.NotNull("k", X.IntType(dialect)));
        s.Col("fr_p2", "id").IsPrimaryKey = target;
        s.Col("fr_p2", "k").IsPrimaryKey = !target;

        if (!target)
        {
            s.Unique("fr_p2", "uq_p2_id", "id");
        }
    }

    /// <summary>同じ定義の 2 本</summary>
    private static void TwinForeignKeys(S s)
    {
        s.Fk("fr_p", "fr_c", "fk_a", ("id", "v"));
        s.Fk("fr_p", "fr_c", "fk_b", ("id", "v"));
    }

    /// <summary>別の列から別の親への 2 本（v → fr_p・w → fr_p2）</summary>
    private static void CrossedForeignKeys(S s, string first, string second)
    {
        s.Fk("fr_p", "fr_c", first, ("id", "v"));
        s.Fk("fr_p2", "fr_c", second, ("id", "w"));
    }
}
