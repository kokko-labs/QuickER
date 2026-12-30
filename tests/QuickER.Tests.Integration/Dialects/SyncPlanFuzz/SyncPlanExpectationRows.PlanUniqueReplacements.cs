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
/// 計画の段と実 DB の段の期待の行（同じ列のキー＝一意制約か主キーを外す項目と作る項目の、作る側だけが計画から外れる形）。外す側だけを流すと列の一意性が
/// DB から消えるので、外す側も外して <c>KeyRemovalWithdrawn</c> で名指しする
/// </summary>
/// <remarks>
/// <para>
/// 図の表は、<c>ur_c</c>（id・v・w・x・f）、名前を持つ物を置く <c>ur_a</c>（id・v）、参照先の <c>ur_p</c>（id）。作る側の一意制約の名前は <c>n</c>
/// で、外れる理由は <c>ur_a</c> の主キーの実際の名前 <c>n</c> を主に使い、規則ごとの行だけがほかの理由を使う。名前が表の中だけの MySQL は、
/// 別の表の名前とぶつからないので作る側が外れない（同じ表の外部キーとぶつかる行と、作り直しを取り下げる行が受ける）。
/// </para>
/// <para>
/// どの行も、目標の図の表・外部キー・一意制約の並びを逆にした行（<c>-reversed</c>。計画の段だけ）と組にする。
/// </para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    private const string UniqueReplacementHolder = "ur_a";
    private const string UniqueHeldReason = "ConstraintNameHeldInDatabase(ur_c): n (ur_a)";
    private const string UniqueHeldByForeignKeyReason =
        "SelectedItemRequiresUnselectedItem(ur_c): n (ur_c.n)";
    private const string KeyNameHeldReason = "ConstraintNameHeldInDatabase(ur_c): PK_ur_c (ur_a)";

    /// <summary>ur_c の主キーにする列と同じ並びの、無効化された一意制約（Oracle だけが残す）</summary>
    private static HiddenConstraint DisabledTwin =>
        HiddenConstraint.Unique("ur_c", "uq_off", "v", "w");

    /// <summary>一意制約を外す項目と作る項目の組の行の札</summary>
    private static RowTag UniqueReplacementTag => RowTag.Ledger("e59-unique-replacement");

    /// <summary>1 方言の期待</summary>
    /// <param name="Excluded">計画から外す項目（並びは問わない）</param>
    /// <param name="Withdrawn">外さないと名指しするキー（「表 名前 (列, …)」。主キーの名前は <c>PRIMARY KEY</c>）</param>
    /// <param name="Remaining">同期の後の一意制約の全部（「表 名前 (列)」。名前を保存しない方言は名前を見ない）</param>
    private sealed record UniqueReplacementExpectation(
        string[] Excluded,
        string[] Withdrawn,
        string[] Remaining
    )
    {
        /// <summary>計画のほかの警告（ちょうど 1 件ずつ）</summary>
        public string[] Reasons { get; init; } = [];

        /// <summary>同期の後の主キー（「表 (列)」。見ない行は空）</summary>
        public string[] Keys { get; init; } = [];

        /// <summary>同期の結果</summary>
        public string Outcome { get; init; } = "committed";

        /// <summary>失敗した同期が DB を変えないか（取り込み直した図が前と同じ）</summary>
        public bool RollsBack { get; init; }
    }

    /// <summary>一意制約を外す項目と作る項目の組の行</summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> PlanUniqueReplacementRows() =>
        (
            (IEnumerable<ScenarioRow<SyncPlanExpectationInput>>[])
                [
                    .. UniqueReplacementReasonRows(),
                    .. UniqueReplacementStateRows(),
                    .. UniqueReplacementWithdrawalRows(),
                    .. PrimaryKeyReplacementRows(),
                ]
        ).SelectMany(rows => rows);

    /// <summary>名前をずらす変更（uq_a(v) → uq_a(w)・n(v)）で、作る側だけが外れた期待</summary>
    private static UniqueReplacementExpectation ShiftWithdrawn(
        string reason,
        params string[] others
    ) =>
        new(
            ["AlterUniqueConstraint ur_c uq=uq_a", "AddUniqueConstraint ur_c uq=n"],
            ["ur_c uq_a (v)"],
            ["ur_c uq_a (v)", .. others]
        )
        {
            Reasons = [reason],
        };

    /// <summary>名前をずらす変更が全部通った期待</summary>
    private static UniqueReplacementExpectation ShiftApplied(params string[] others) =>
        new([], [], ["ur_c uq_a (w)", "ur_c n (v)", .. others]);

    /// <summary>作る側が外れる理由（規則）ごとの行</summary>
    private static IEnumerable<
        IEnumerable<ScenarioRow<SyncPlanExpectationInput>>
    > UniqueReplacementReasonRows() =>
        [
            UniqueReplacementRows(
                "name-held-by-primary-key",
                "新しい名前 n を、別の表の主キーの実際の名前が使う",
                (s, d) => HeldName(UniqueReplacementTables(s, d)).WithUnique("ur_c", "uq_a", "v"),
                (s, d) => ShiftedUnique(UniqueReplacementTables(s, d)),
                d => SchemaScoped(d) ? ShiftWithdrawn(UniqueHeldReason) : ShiftApplied()
            ),
            UniqueReplacementRows(
                "name-held-by-unselected-foreign-key",
                "新しい名前 n を同じ表の外部キーが使い、その削除を選ばない（同じ表の外部キーとは MySQL でもぶつかる）",
                (s, d) =>
                {
                    UniqueReplacementTables(s, d).WithUnique("ur_c", "uq_a", "v");
                    s.WithForeignKey("ur_p", "ur_c", "n", ("id", "f"));
                },
                (s, d) => ShiftedUnique(UniqueReplacementTables(s, d)),
                d =>
                    d == DialectNames.Sqlite
                        ? ShiftApplied()
                        : ShiftWithdrawn("SelectedItemRequiresUnselectedItem(ur_c): n (ur_c.n)"),
                unselected: i => i.Kind == SchemaDiffKind.DropForeignKey
            ),
            UniqueReplacementRows(
                "name-held-by-unselected-unique",
                "新しい名前 n を別の表の一意制約が使い、その削除を選ばない",
                (s, d) =>
                    UniqueReplacementTables(s, d)
                        .WithUnique("ur_c", "uq_a", "v")
                        .WithUnique(UniqueReplacementHolder, "n", "v"),
                (s, d) => ShiftedUnique(UniqueReplacementTables(s, d)),
                d =>
                    SchemaScoped(d)
                        ? ShiftWithdrawn(
                            "SelectedItemRequiresUnselectedItem(ur_c): n (ur_a.n)",
                            "ur_a n (v)"
                        )
                        : ShiftApplied("ur_a n (v)"),
                unselected: i => i.Kind == SchemaDiffKind.DropUniqueConstraint
            ),
            UniqueReplacementRows(
                "name-taken-in-diagram",
                "新しい名前 n を、同じ同期が別の表に足す一意制約が使う（表の名前の順で先の ur_a が名前を取る）",
                (s, d) => UniqueReplacementTables(s, d).WithUnique("ur_c", "uq_a", "v"),
                (s, d) =>
                    ShiftedUnique(
                        UniqueReplacementTables(s, d).WithUnique(UniqueReplacementHolder, "n", "v")
                    ),
                d =>
                    SchemaScoped(d)
                        ? ShiftWithdrawn("ConstraintNameCollision(ur_c): n (ur_a)", "ur_a n (v)")
                        : ShiftApplied("ur_a n (v)")
            ),
            UniqueReplacementRows(
                "same-name-twice-in-table",
                "目標の図が同じ表に同じ名前の一意制約を 2 本持ち、片方が DB の uq_a(v, w) を広げる（名前が重なるのでどちらも作らず、DB の一意制約を残す）",
                (s, d) => UniqueReplacementTables(s, d).WithUnique("ur_c", "uq_a", "v", "w"),
                (s, d) =>
                    UniqueReplacementTables(s, d)
                        .WithUnique("ur_c", "uq_a", "v", "w", "x")
                        .WithUnique("ur_c", "uq_a", "v", "w"),
                d =>
                    d == DialectNames.Sqlite
                        ? new([], [], ["ur_c uq_a (v,w)", "ur_c uq_a (v,w,x)"])
                        : new(
                            [
                                "AlterUniqueConstraint ur_c uq=uq_a",
                                "AddUniqueConstraint ur_c uq=uq_a",
                            ],
                            [],
                            ["ur_c uq_a (v,w)"]
                        )
                        {
                            Reasons =
                            [
                                "ConstraintNameCollision(ur_c): uq_a (ur_c)",
                                "SelectedItemRequiresUnselectedItem(ur_c): uq_a (uq_a)",
                            ],
                        },
                reversedExpected: d =>
                    d == DialectNames.Sqlite
                        ? new([], [], [])
                        : new(["AddUniqueConstraint ur_c uq=uq_a"], [], [])
                        {
                            Reasons =
                            [
                                "SelectedItemRequiresUnselectedItem(ur_c): uq_a (ur_c.uq_a)",
                            ],
                        }
            ),
        ];

    /// <summary>同期の後にキーが残るかの決め方の行</summary>
    private static IEnumerable<
        IEnumerable<ScenarioRow<SyncPlanExpectationInput>>
    > UniqueReplacementStateRows()
    {
        yield return UniqueReplacementRows(
            "both-applied",
            "作る側が外れない（名前をずらす変更が全部通る）",
            (s, d) => UniqueReplacementTables(s, d).WithUnique("ur_c", "uq_a", "v"),
            (s, d) => ShiftedUnique(UniqueReplacementTables(s, d)),
            _ => ShiftApplied()
        );
        yield return UniqueReplacementRows(
            "remove-only",
            "作る側を選ばない（選んだとおり、v の一意性を外す）",
            (s, d) => HeldName(UniqueReplacementTables(s, d)).WithUnique("ur_c", "uq_a", "v"),
            (s, d) => ShiftedUnique(UniqueReplacementTables(s, d)),
            // 名前を保存しない方言の差分は、w の追加だけになる（v は DB にも図にもある）
            d =>
                d == DialectNames.Sqlite
                    ? new([], [], ["ur_c - (v)"])
                    : new([], [], ["ur_c uq_a (w)"]),
            unselected: i => i.Kind == SchemaDiffKind.AddUniqueConstraint
        );
        yield return UniqueReplacementRows(
            "names-swapped",
            "2 本の名前を入れ替える（互いの列を作るので、どちらも外さない）",
            (s, d) =>
                HeldName(UniqueReplacementTables(s, d))
                    .WithUnique("ur_c", "uq_a", "v")
                    .WithUnique("ur_c", "uq_b", "w"),
            (s, d) =>
                UniqueReplacementTables(s, d)
                    .WithUnique("ur_c", "uq_a", "w")
                    .WithUnique("ur_c", "uq_b", "v"),
            _ => new([], [], ["ur_c uq_a (w)", "ur_c uq_b (v)"])
        );
        yield return UniqueReplacementRows(
            "chained",
            "2 本の名前をずらす（uq_a を残すと w を作る項目が無くなり、uq_b も残す）",
            (s, d) =>
                HeldName(UniqueReplacementTables(s, d))
                    .WithUnique("ur_c", "uq_a", "v")
                    .WithUnique("ur_c", "uq_b", "w"),
            (s, d) => ShiftedUnique(UniqueReplacementTables(s, d)).WithUnique("ur_c", "uq_b", "x"),
            d =>
                SchemaScoped(d)
                    ? new(
                        [
                            "AlterUniqueConstraint ur_c uq=uq_a",
                            "AlterUniqueConstraint ur_c uq=uq_b",
                            "AddUniqueConstraint ur_c uq=n",
                        ],
                        ["ur_c uq_a (v)", "ur_c uq_b (w)"],
                        ["ur_c uq_a (v)", "ur_c uq_b (w)"]
                    )
                    {
                        Reasons = [UniqueHeldReason],
                    }
                    : ShiftApplied("ur_c uq_b (x)")
        );
        yield return UniqueReplacementRows(
            "columns-in-other-order",
            "ずらした先の列の並びも変える（並びを見ずに同じ集合とみなす）",
            (s, d) => HeldName(UniqueReplacementTables(s, d)).WithUnique("ur_c", "uq_a", "v", "w"),
            (s, d) =>
                UniqueReplacementTables(s, d)
                    .WithUnique("ur_c", "uq_a", "x")
                    .WithUnique("ur_c", "n", "w", "v"),
            d =>
                SchemaScoped(d)
                    ? ShiftWithdrawn(UniqueHeldReason) with
                    {
                        Withdrawn = ["ur_c uq_a (v, w)"],
                        Remaining = ["ur_c uq_a (v,w)"],
                    }
                    : new([], [], ["ur_c uq_a (x)", "ur_c n (w,v)"])
        );
        yield return UniqueReplacementRows(
            "twins-both-moved",
            "同じ列の 2 本を両方ともほかの列へ移す（名前の順の先頭の 1 本だけを残す）",
            (s, d) =>
                HeldName(UniqueReplacementTables(s, d))
                    .WithUnique("ur_c", "uq_b", "v")
                    .WithUnique("ur_c", "uq_a", "v"),
            (s, d) => ShiftedUnique(UniqueReplacementTables(s, d)).WithUnique("ur_c", "uq_b", "x"),
            d =>
                SchemaScoped(d)
                    ? ShiftWithdrawn(UniqueHeldReason, "ur_c uq_b (x)")
                    : ShiftApplied("ur_c uq_b (x)"),
            exceptOracle: "同じ列の並びの一意制約を 2 つ持つ DB を作れない（ORA-02261。宣言 AllowDuplicateUniqueConstraints が偽）"
        );
        yield return UniqueReplacementRows(
            "twins-in-other-order-both-moved",
            "列の並びだけが違う 2 本を両方ともほかの列へ移す（1 本だけを残す）",
            (s, d) =>
                HeldName(UniqueReplacementTables(s, d))
                    .WithUnique("ur_c", "uq_a", "v", "w")
                    .WithUnique("ur_c", "uq_b", "w", "v"),
            (s, d) => MovedTwins(UniqueReplacementTables(s, d)),
            d =>
                SchemaScoped(d)
                    ? ShiftWithdrawn(UniqueHeldReason) with
                    {
                        Withdrawn = ["ur_c uq_a (v, w)"],
                        Remaining = ["ur_c uq_a (v,w)", "ur_c uq_b (v,x)"],
                    }
                    : MovedTwinsApplied(d)
        );
        yield return UniqueReplacementRows(
            "twin-moved-and-new-column-referenced",
            "残した一意制約が作るはずだった列 x への外部キーも足す（外部キーは候補キーが無いと警告し、DB が断る。消えてよいのは作り直しを選んだ uq_b の古い形だけ）",
            (s, d) =>
                HeldName(UniqueReplacementTables(s, d))
                    .WithUnique("ur_c", "uq_a", "v", "w")
                    .WithUnique("ur_c", "uq_b", "w", "v"),
            (s, d) =>
                MovedTwins(UniqueReplacementTables(s, d))
                    .WithForeignKey("ur_c", UniqueReplacementHolder, "fk_x", ("x", "v")),
            d =>
                SchemaScoped(d)
                    ? ShiftWithdrawn(UniqueHeldReason) with
                    {
                        Withdrawn = ["ur_c uq_a (v, w)"],
                        Remaining = RollsBackOnFailure(d)
                            ? ["ur_c uq_a (v,w)", "ur_c uq_b (w,v)"]
                            : ["ur_c uq_a (v,w)", "ur_c uq_b (v,x)"],
                        Reasons = [UniqueHeldReason, "ForeignKeyNotOnCandidateKey(ur_a): fk_x"],
                        Outcome = "failed: *",
                        RollsBack = RollsBackOnFailure(d),
                    }
                    : MovedTwinsApplied(d)
        );
        yield return UniqueReplacementRows(
            "twin-moved-and-new-column-referenced-held-by-foreign-key",
            "同じ形で、新しい名前 n を同じ表の残す外部キーが使う（MySQL でも一意制約が外れ、列 x への外部キーを DB が断る）",
            (s, d) =>
                UniqueReplacementTables(s, d)
                    .WithUnique("ur_c", "uq_a", "v", "w")
                    .WithUnique("ur_c", "uq_b", "w", "v")
                    .WithForeignKey("ur_p", "ur_c", "n", ("id", "f")),
            (s, d) =>
                MovedTwins(UniqueReplacementTables(s, d))
                    .WithForeignKey("ur_c", UniqueReplacementHolder, "fk_x", ("x", "v")),
            d =>
                d == DialectNames.Sqlite
                    ? MovedTwinsApplied(d)
                    : ShiftWithdrawn(UniqueHeldByForeignKeyReason) with
                    {
                        Withdrawn = ["ur_c uq_a (v, w)"],
                        Remaining = RollsBackOnFailure(d)
                            ? ["ur_c uq_a (v,w)", "ur_c uq_b (w,v)"]
                            : ["ur_c uq_a (v,w)", "ur_c uq_b (v,x)"],
                        Reasons =
                        [
                            UniqueHeldByForeignKeyReason,
                            "ForeignKeyNotOnCandidateKey(ur_a): fk_x",
                        ],
                        Outcome = "failed: *",
                        RollsBack = RollsBackOnFailure(d),
                    },
            unselected: i => i.Kind == SchemaDiffKind.DropForeignKey
        );
        yield return UniqueReplacementRows(
            "referenced-key-kept",
            "外す側の一意制約を外部キーが参照する（残した一意制約が外部キーを支え続ける。MySQL は先に流す削除を断り、何も変えない）",
            (s, d) =>
                HeldName(UniqueReplacementTables(s, d))
                    .WithUnique("ur_c", "uq_a", "v")
                    .WithForeignKey("ur_c", UniqueReplacementHolder, "fk_v", ("v", "v")),
            (s, d) =>
                ShiftedUnique(UniqueReplacementTables(s, d))
                    .WithForeignKey("ur_c", UniqueReplacementHolder, "fk_v", ("v", "v")),
            d =>
                d == DialectNames.MySql
                    ? new([], [], ["ur_c uq_a (v)"])
                    {
                        Reasons =
                        [
                            "UniqueConstraintDropMayBreakForeignKey(ur_c): ur_a.fk_v",
                            "ConstraintRebuildAroundRowDependentChange(ur_c): uq_a (UNIQUE ur_c (w))",
                        ],
                        Outcome =
                            "failed: *Cannot drop index 'uq_a': needed in a foreign key constraint*",
                        RollsBack = true,
                    }
                : SchemaScoped(d) ? ShiftWithdrawn(UniqueHeldReason)
                : ShiftApplied()
        );
        yield return UniqueReplacementRows(
            "primary-key-covers",
            "外す側と同じ列を主キーが持つ（主キーの変更を選ばないので一意性は残り、選んだ作り直しは流れる）",
            (s, d) => HeldName(UniqueReplacementTables(s, d)).WithUnique("ur_c", "uq_a", "id"),
            MovedPrimaryKey,
            d =>
                d switch
                {
                    DialectNames.MySql => new([], [], ["ur_c uq_a (w)", "ur_c n (id)"]),
                    // 主キーと同じ列の一意制約を足せないので、主キーの変更を選ばない同期は n(id) も外す
                    DialectNames.Sqlite => new(
                        ["AddUniqueConstraint ur_c uq=n"],
                        [],
                        ["ur_c - (w)"]
                    ),
                    _ => new(["AddUniqueConstraint ur_c uq=n"], [], ["ur_c uq_a (w)"])
                    {
                        Reasons = [UniqueHeldReason],
                    },
                },
            unselected: i => i.Kind == SchemaDiffKind.AlterPrimaryKey,
            exceptOracle: PrimaryKeyTwinReason
        );
        yield return UniqueReplacementRows(
            "primary-key-moved-away",
            "外す側と同じ列を持つ主キーも別の列へ移す（一意性を持つ物が無くなるので、一意制約を残す）",
            (s, d) => HeldName(UniqueReplacementTables(s, d)).WithUnique("ur_c", "uq_a", "id"),
            MovedPrimaryKey,
            d =>
                SchemaScoped(d)
                    ? ShiftWithdrawn(UniqueHeldReason) with
                    {
                        Withdrawn = ["ur_c uq_a (id)"],
                        Remaining = ["ur_c uq_a (id)"],
                    }
                    : new([], [], ["ur_c uq_a (w)", "ur_c n (id)"]),
            exceptOracle: PrimaryKeyTwinReason
        );

        yield return UniqueReplacementRows(
            "order-only-changed",
            "名前の無い同じ列の 2 本の並びだけを変える（どちらも同じ集合を作り直すので、互いに外さない）",
            (s, d) =>
                HeldName(UniqueReplacementTables(s, d))
                    .WithUnique("ur_c", null, "v", "w", "x")
                    .WithUnique("ur_c", null, "w", "v", "x"),
            (s, d) =>
                UniqueReplacementTables(s, d)
                    .WithUnique("ur_c", null, "x", "w", "v")
                    .WithUnique("ur_c", null, "x", "v", "w"),
            _ => new([], [], ["ur_c UQ_ur_c_x_w_v (x,w,v)", "ur_c UQ_ur_c_x_v_w (x,v,w)"])
        );
        yield return UniqueReplacementRows(
            "unnamed-rebuild-withdrawn",
            "名前の無い一意制約へ並びを変えて作り直す項目が、合成名のぶつかりで外れる（1 つの項目が外して作るので、名指しは要らない）",
            (s, d) =>
            {
                UniqueReplacementTables(s, d).WithUnique("ur_c", "uq_a", "v", "w");
                s.PrimaryKeyNames[UniqueReplacementHolder] = "UQ_ur_c_w_v";
            },
            (s, d) => UniqueReplacementTables(s, d).Unique("ur_c", null, "w", "v"),
            d =>
                SchemaScoped(d)
                    ? new(["AlterUniqueConstraint ur_c uq=UQ_ur_c_w_v"], [], ["ur_c uq_a (v,w)"])
                    {
                        Reasons = ["ConstraintNameHeldInDatabase(ur_c): UQ_ur_c_w_v (ur_a)"],
                    }
                    : new([], [], ["ur_c UQ_ur_c_w_v (w,v)"])
        );

        // 主キーを v へ移し、同じ列の一意制約をずらす
        static void MovedPrimaryKey(S s, string dialect)
        {
            UniqueReplacementTables(s, dialect)
                .WithUnique("ur_c", "uq_a", "w")
                .WithUnique("ur_c", "n", "id");
            SyncPlanFuzzGenerator.SetPrimaryKey(s["ur_c"], [s.Col("ur_c", "v")]);
        }

        static S MovedTwins(S s) =>
            s.WithUnique("ur_c", "uq_a", "x")
                .WithUnique("ur_c", "uq_b", "v", "x")
                .WithUnique("ur_c", "n", "v", "w");

        static UniqueReplacementExpectation MovedTwinsApplied(string dialect) =>
            new([], [], ["ur_c uq_a (x)", "ur_c uq_b (v,x)", "ur_c n (v,w)"]);
    }

    private const string PrimaryKeyTwinReason =
        "主キーと同じ列の一意制約を持つ DB を作れない（ORA-02261。宣言 SupportsUniqueConstraintOnPrimaryKey が偽）";

    /// <summary>作り直しを、計画器が選択の前に取り下げる行（外部キーを支えるキーが、付け直す途中で消える形）</summary>
    private static IEnumerable<
        IEnumerable<ScenarioRow<SyncPlanExpectationInput>>
    > UniqueReplacementWithdrawalRows()
    {
        yield return UniqueReplacementRows(
            "rebuild-kept-for-foreign-key",
            "双子を両方作り直すと uq_a の作り直しを取り下げる DB で、uq_a が作るはずだった列 w の一意制約 uq_x も消す",
            (s, d) =>
                TwinParent(s, d)
                    .WithUnique("ur_t", "uq_a", "v")
                    .WithUnique("ur_t", "uq_b", "v")
                    .WithUnique("ur_t", "uq_x", "w"),
            (s, d) =>
                TwinParent(s, d)
                    .WithUnique("ur_t", "uq_a", "w")
                    .WithUnique("ur_t", "uq_b", "v", "w"),
            d =>
                d switch
                {
                    DialectNames.MySql => new(
                        ["AlterUniqueConstraint ur_t uq=uq_a", "DropUniqueConstraint ur_t uq=uq_x"],
                        ["ur_t uq_x (w)"],
                        ["ur_t uq_a (v)", "ur_t uq_b (v,w)", "ur_t uq_x (w)"]
                    )
                    {
                        Reasons = ["UniqueConstraintRebuildKeptForForeignKey(ur_t): uq_a (fk_t)"],
                    },
                    // 同じ列の 2 本は 1 つの索引になる
                    DialectNames.Sqlite => new([], [], ["ur_t - (v)", "ur_t - (w)"])
                    {
                        Reasons = ["UniqueConstraintDropMayBreakForeignKey(ur_t): ur_f.fk_t"],
                        Outcome = "failed: *",
                        RollsBack = true,
                    },
                    _ => new([], [], ["ur_t uq_a (v)", "ur_t uq_b (v)", "ur_t uq_x (w)"])
                    {
                        Reasons = ["UniqueConstraintDropMayBreakForeignKey(ur_t): ur_f.fk_t"],
                        Outcome = "failed: *",
                        RollsBack = true,
                    },
                },
            exceptOracle: "同じ列の並びの一意制約を 2 つ持つ DB を作れない（ORA-02261）。Oracle が作り直しを取り下げる形は plan-unique-replacement-rebuild-kept-beside-primary-key が受ける",
            // 並びを逆にすると取り下げるのが uq_b になり、uq_a が w を作るので uq_x は消してよい
            reversedExpected: d =>
                d == DialectNames.MySql
                    ? new(["AlterUniqueConstraint ur_t uq=uq_b"], [], [])
                    {
                        Reasons = ["UniqueConstraintRebuildKeptForForeignKey(ur_t): uq_b (fk_t)"],
                    }
                    : new([], [], [])
                    {
                        Reasons = ["UniqueConstraintDropMayBreakForeignKey(ur_t): ur_f.fk_t"],
                    }
        );
        yield return UniqueReplacementRows(
            "rebuild-kept-beside-primary-key",
            "主キーと同じ集合の uq_a の作り直しを取り下げる DB で、uq_a が作るはずだった列 y の一意制約 uq_x も消す",
            (s, d) =>
                KeyPairParent(s, d, target: false)
                    .WithUnique("ur_t", "uq_a", "b", "a")
                    .WithUnique("ur_t", "uq_x", "y"),
            (s, d) => KeyPairParent(s, d, target: true).WithUnique("ur_t", "uq_a", "y"),
            d =>
                d switch
                {
                    DialectNames.Oracle => new(
                        ["AlterUniqueConstraint ur_t uq=uq_a", "DropUniqueConstraint ur_t uq=uq_x"],
                        ["ur_t uq_x (y)"],
                        ["ur_t uq_a (b,a)", "ur_t uq_x (y)"]
                    )
                    {
                        Reasons = ["UniqueConstraintRebuildKeptForForeignKey(ur_t): uq_a (fk_t)"],
                        Outcome = "failed: *",
                        RollsBack = true,
                    },
                    _ => new([], [], ["ur_t uq_a (b,a)", "ur_t uq_x (y)"])
                    {
                        Reasons = ["UniqueConstraintDropMayBreakForeignKey(ur_t): ur_f.fk_t"],
                        Outcome = "failed: *",
                        RollsBack = true,
                    },
                }
        );

        static S TwinParent(S s, string dialect)
        {
            var type = X.IntType(dialect);
            s.Table("ur_t", S.Pk("id", type), S.NotNull("v", type), S.NotNull("w", type));
            s.Table("ur_f", S.Pk("id", type), S.NotNull("tv", type));
            return s.WithForeignKey("ur_t", "ur_f", "fk_t", ("v", "tv"));
        }

        static S KeyPairParent(S s, string dialect, bool target)
        {
            var type = X.IntType(dialect);
            s.Table("ur_t", S.Pk("a", type), S.Pk("b", type), S.NotNull("y", type));

            if (target)
            {
                SyncPlanFuzzGenerator.SetPrimaryKey(s["ur_t"], [.. s["ur_t"].Columns]);
            }

            s.Table(
                "ur_f",
                S.Pk("id", type),
                S.Nullable("ta", type),
                S.Nullable("tb", target ? TextType(dialect) : type)
            );
            return s.WithForeignKey("ur_t", "ur_f", "fk_t", ("a", "ta"), ("b", "tb"));
        }
    }

    /// <summary>主キーの変更が外す側か作る側になる行（主キーと一意制約の列の入れ替わり）</summary>
    private static IEnumerable<
        IEnumerable<ScenarioRow<SyncPlanExpectationInput>>
    > PrimaryKeyReplacementRows()
    {
        yield return UniqueReplacementRows(
            "key-to-unique-applied",
            "主キーを v へ移し、元の列 id に一意制約 n を足す（作る側が外れない）",
            (s, d) => UniqueReplacementTables(s, d),
            (s, d) => KeyToUnique(UniqueReplacementTables(s, d)),
            _ => KeyMoved("ur_c n (id)")
        );
        yield return UniqueReplacementRows(
            "key-to-unique",
            "主キーを v へ移し、元の列 id に足す一意制約 n の名前を別の表の主キーが使う（主キーの変更も外す）",
            (s, d) => HeldName(UniqueReplacementTables(s, d)),
            (s, d) => KeyToUnique(UniqueReplacementTables(s, d)),
            d => SchemaScoped(d) ? KeyKept([UniqueHeldReason], []) : KeyMoved("ur_c n (id)")
        );
        yield return UniqueReplacementRows(
            "key-to-unique-held-by-foreign-key",
            "主キーを v へ移し、元の列 id に足す一意制約 n の名前を同じ表の残す外部キーが使う（MySQL でも外れる）",
            (s, d) =>
                UniqueReplacementTables(s, d).WithForeignKey("ur_p", "ur_c", "n", ("id", "f")),
            (s, d) => KeyToUnique(UniqueReplacementTables(s, d)),
            d =>
                d == DialectNames.Sqlite
                    ? KeyMoved("ur_c n (id)")
                    : KeyKept([UniqueHeldByForeignKeyReason], []),
            unselected: i => i.Kind == SchemaDiffKind.DropForeignKey
        );
        yield return UniqueReplacementRows(
            "key-change-only",
            "主キーの変更だけを選び、元の列 id の一意制約を選ばない（選んだとおり、id の一意性を外す）",
            (s, d) => HeldName(UniqueReplacementTables(s, d)),
            (s, d) => KeyToUnique(UniqueReplacementTables(s, d)),
            _ => KeyMoved(),
            unselected: i => i.Kind == SchemaDiffKind.AddUniqueConstraint
        );
        yield return UniqueReplacementRows(
            "key-columns-in-other-order",
            "複合の主キー (id, v) を w へ移し、同じ列の並びを変えた一意制約 n(v, id) を足せない（並びを見ずに同じ集合とみなす）",
            (s, d) => WithKey(HeldName(UniqueReplacementTables(s, d)), "id", "v"),
            (s, d) =>
                WithKey(UniqueReplacementTables(s, d), "w").WithUnique("ur_c", "n", "v", "id"),
            d =>
                SchemaScoped(d)
                    ? KeyKept([UniqueHeldReason], []) with
                    {
                        Withdrawn = ["ur_c PRIMARY KEY (id, v)"],
                        Keys = ["ur_c (id,v)"],
                    }
                    : KeyMoved("ur_c n (v,id)") with
                    {
                        Keys = ["ur_c (w)"],
                    }
        );
        yield return UniqueReplacementRows(
            "unique-to-key",
            "主キーの無い表の一意制約 uq_a(v) を主キーへ替え、既定の主キー名を別の表の一意制約が使う（一意制約の削除も外す）",
            (s, d) => HeldKeyName(UniqueReplacementTables(s, d)).WithUnique("ur_c", "uq_a", "v"),
            (s, d) => WithKey(HeldKeyName(UniqueReplacementTables(s, d)), "v"),
            d =>
                SchemaScoped(d)
                    ? UniqueKept([KeyNameHeldReason], "ur_a PK_ur_c (v)") with
                    {
                        Keys = [],
                    }
                    : KeyMoved("ur_a PK_ur_c (v)")
        );
        yield return UniqueReplacementRows(
            "unique-to-computed-key",
            "計算列の一意制約 uq_a(calc) を主キーへ替える（計算列を主キーへ入れられない DB では、一意制約の削除も外す）",
            (s, d) => ComputedUnique(s, d).WithUnique("pk_calc", "uq_a", "calc"),
            (s, d) =>
                SyncPlanFuzzGenerator.SetPrimaryKey(
                    ComputedUnique(s, d)["pk_calc"],
                    [s.Col("pk_calc", "calc")]
                ),
            d =>
                d is DialectNames.SqlServer or DialectNames.MySql
                    ? new(
                        ["AlterPrimaryKey pk_calc", "DropUniqueConstraint pk_calc uq=uq_a"],
                        ["pk_calc uq_a (calc)"],
                        ["pk_calc uq_a (calc)"]
                    )
                    {
                        Reasons = ["PrimaryKeyOnComputedColumn(pk_calc): calc"],
                        Keys = ["pk_calc (id)"],
                    }
                    : new([], [], []) { Keys = ["pk_calc (calc)"] },
            setup: d =>
                RecreateComputedPrimaryKeyTableSql(d, ComputedUniqueShape(d), uniqueName: "uq_a")
        );
        yield return UniqueReplacementRows(
            "key-kept-unique-kept",
            "主キー id と一意制約 uq_a(v) の列を入れ替え、n(id) を足せない（主キーの変更を外すと v のキーを作る項目が無くなり、uq_a も残す）",
            (s, d) =>
                UniqueReplacementTables(s, d)
                    .WithUnique("ur_c", "uq_a", "v")
                    .WithForeignKey("ur_p", "ur_c", "n", ("id", "f")),
            (s, d) => KeyToUnique(UniqueReplacementTables(s, d)),
            d =>
                d == DialectNames.Sqlite
                    ? KeyMoved("ur_c n (id)")
                    : new(
                        [
                            "AlterPrimaryKey ur_c",
                            "DropUniqueConstraint ur_c uq=uq_a",
                            "AddUniqueConstraint ur_c uq=n",
                        ],
                        ["ur_c PRIMARY KEY (id)", "ur_c uq_a (v)"],
                        ["ur_c uq_a (v)"]
                    )
                    {
                        Reasons = [UniqueHeldByForeignKeyReason],
                        Keys = ["ur_c (id)"],
                    },
            unselected: i => i.Kind == SchemaDiffKind.DropForeignKey
        );
        yield return UniqueReplacementRows(
            "default-key-name-held-in-swap",
            "主キー id と一意制約 uq_a(v) の列を入れ替え、既定の主キー名を別の表の一意制約が使う（主キーは今の名前 ur_c_key のまま付け直すので外れない）",
            (s, d) =>
            {
                UniqueReplacementTables(s, d)
                    .WithUnique(UniqueReplacementHolder, "PK_ur_c", "v")
                    .WithUnique("ur_c", "uq_a", "v");
                s.PrimaryKeyNames["ur_c"] = "ur_c_key";
            },
            (s, d) =>
                KeyToUnique(
                    UniqueReplacementTables(s, d)
                        .WithUnique(UniqueReplacementHolder, "PK_ur_c", "v")
                ),
            d => KeyMoved("ur_a PK_ur_c (v)", "ur_c n (id)")
        );
        yield return UniqueReplacementRows(
            "key-blocked-in-swap",
            "主キー id と一意制約 uq_a(w, v) の列を入れ替える。Oracle は同じ列 (v, w) の無効化された一意制約が主キーの変更を断る（id は主キーのまま、uq_a を残し、id の一意制約 n は持てないので外す）",
            (s, d) =>
            {
                UniqueReplacementTables(s, d).WithUnique("ur_c", "uq_a", "w", "v");

                if (d == DialectNames.Oracle)
                {
                    s.HiddenConstraints.Add(DisabledTwin with { IsDisabled = true });
                    s.ExcludedConstraints.Add(DisabledTwin.ToWarning());
                }
            },
            (s, d) =>
                WithKey(UniqueReplacementTables(s, d), "v", "w").WithUnique("ur_c", "n", "id"),
            d =>
                d == DialectNames.Oracle
                    ? new(
                        [
                            "AlterPrimaryKey ur_c",
                            "DropUniqueConstraint ur_c uq=uq_a",
                            "AddUniqueConstraint ur_c uq=n",
                        ],
                        ["ur_c uq_a (w, v)"],
                        ["ur_c uq_a (w,v)"]
                    )
                    {
                        Reasons =
                        [
                            "BlockedByUnmodeledConstraint(ur_c): PRIMARY KEY (ur_c.uq_off)",
                            "SelectedItemRequiresUnselectedItem(ur_c): n (PRIMARY KEY)",
                        ],
                        Keys = ["ur_c (id)"],
                    }
                    : KeyMoved("ur_c n (id)") with
                    {
                        Keys = ["ur_c (v,w)"],
                    },
            setup: d => d == DialectNames.Oracle ? $"{DisabledTwin.ToSql()};" : null
        );
        yield return UniqueReplacementRows(
            "key-kept-new-key-referenced",
            "外した主キーの変更が作るはずだった主キー v を、足す外部キーが参照する（外部キーの追加も外れる）",
            (s, d) => HeldName(UniqueReplacementTables(s, d)),
            (s, d) =>
                KeyToUnique(UniqueReplacementTables(s, d))
                    .WithForeignKey("ur_c", UniqueReplacementHolder, "fk_v", ("v", "v")),
            d =>
                SchemaScoped(d)
                    ? KeyKept(
                        [
                            UniqueHeldReason,
                            "SelectedItemRequiresUnselectedItem(ur_a): fk_v (PRIMARY KEY)",
                        ],
                        ["AddForeignKey ur_a.v fk=fk_v"]
                    )
                    : KeyMoved("ur_c n (id)")
        );
        yield return UniqueReplacementRows(
            "key-kept-columns-change-nullability",
            "主キーに入る w を NOT NULL に、主キーから外れる id を NULL 許容にする変更も選ぶ（主キーが残るので id の変更だけが外れる）",
            (s, d) =>
            {
                HeldName(UniqueReplacementTables(s, d));
                s.Col("ur_c", "w").IsNullable = true;
            },
            (s, d) =>
            {
                WithKey(UniqueReplacementTables(s, d), "w").WithUnique("ur_c", "n", "id");
                s.Col("ur_c", "id").IsNullable = true;
            },
            d =>
                SchemaScoped(d)
                    ? KeyKept(
                        [
                            UniqueHeldReason,
                            "SelectedItemRequiresUnselectedItem(ur_c): id (PRIMARY KEY)",
                        ],
                        ["AlterColumn ur_c.id"]
                    )
                    : KeyMoved("ur_c n (id)") with
                    {
                        Keys = ["ur_c (w)"],
                    }
        );
        yield return UniqueReplacementRows(
            "key-kept-name-not-freed",
            "外した主キーの変更が空けるはずだった主キーの実際の名前 m を、別の表に足す一意制約が使う（足す側も外れる）",
            (s, d) =>
            {
                HeldName(UniqueReplacementTables(s, d));
                s.PrimaryKeyNames["ur_c"] = "m";
            },
            (s, d) =>
                KeyToUnique(
                    UniqueReplacementTables(s, d).WithUnique(UniqueReplacementHolder, "m", "v")
                ),
            d =>
                SchemaScoped(d)
                    ? KeyKept(
                        [UniqueHeldReason, "ConstraintNameHeldInDatabase(ur_a): m (ur_c)"],
                        ["AddUniqueConstraint ur_a uq=m"]
                    )
                    : KeyMoved("ur_a m (v)", "ur_c n (id)")
        );

        yield return UniqueReplacementRows(
            "key-kept-default-name-used",
            "外した主キーの変更が使うはずだった既定の主キー名を、別の表に足す一意制約が使う（主キーの変更が外れるので名前は空き、一意制約は足す）",
            (s, d) => DefaultNameFree(HeldName(UniqueReplacementTables(s, d))),
            (s, d) => KeyToUnique(DefaultNameUsed(UniqueReplacementTables(s, d))),
            d =>
                SchemaScoped(d)
                    ? KeyKept([UniqueHeldReason], []) with
                    {
                        Remaining = ["ur_a PK_ur_c (v)"],
                    }
                    : KeyMoved("ur_a PK_ur_c (v)", "ur_c n (id)")
        );
        yield return UniqueReplacementRows(
            "key-kept-default-name-used-held-by-foreign-key",
            "同じ形で、足せない一意制約 n の名前を同じ表の残す外部キーが使う（n は名前の重なりの規則より後の規則が外す）",
            (s, d) =>
                DefaultNameFree(UniqueReplacementTables(s, d))
                    .WithForeignKey("ur_p", "ur_c", "n", ("id", "f")),
            (s, d) => KeyToUnique(DefaultNameUsed(UniqueReplacementTables(s, d))),
            d =>
                d == DialectNames.Sqlite
                    ? KeyMoved("ur_a PK_ur_c (v)", "ur_c n (id)")
                    : KeyKept([UniqueHeldByForeignKeyReason], []) with
                    {
                        Remaining = ["ur_a PK_ur_c (v)"],
                    },
            unselected: i => i.Kind == SchemaDiffKind.DropForeignKey
        );

        // ur_c の主キーの実名が既定名でないので、既定の主キー名は空いている
        static S DefaultNameFree(S s)
        {
            s.PrimaryKeyNames["ur_c"] = "m";
            return s;
        }

        static S DefaultNameUsed(S s) => s.WithUnique(UniqueReplacementHolder, "PK_ur_c", "v");

        static S WithKey(S s, params string[] columns)
        {
            SyncPlanFuzzGenerator.SetPrimaryKey(
                s["ur_c"],
                [.. columns.Select(c => s.Col("ur_c", c))]
            );
            return s;
        }

        // 主キーを v へ移し、元の列 id に一意制約 n を足す
        static S KeyToUnique(S s) => WithKey(s, "v").WithUnique("ur_c", "n", "id");

        // ur_c の既定の主キー名を ur_a の一意制約が持ち、ur_c は主キーを持たない
        static S HeldKeyName(S s)
        {
            SyncPlanFuzzGenerator.SetPrimaryKey(s["ur_c"], []);
            return s.WithUnique(UniqueReplacementHolder, "PK_ur_c", "v");
        }

        static S ComputedUnique(S s, string dialect)
        {
            var type = X.IntType(dialect);
            s.Table(
                "pk_calc",
                S.Pk("id", type),
                S.Nullable("base", type),
                ComputedColumn("calc", type, nullable: true)
            );
            return s;
        }

        static string ComputedUniqueShape(string dialect) =>
            dialect == DialectNames.PostgreSql ? "nullable-stored" : "nullable-virtual";

        // 主キーが v へ移った期待
        static UniqueReplacementExpectation KeyMoved(params string[] uniques) =>
            new([], [], uniques) { Keys = ["ur_c (v)"] };

        // n(id) を足せず、主キーの変更も外した期待
        static UniqueReplacementExpectation KeyKept(string[] reasons, string[] others) =>
            new(
                ["AlterPrimaryKey ur_c", "AddUniqueConstraint ur_c uq=n", .. others],
                ["ur_c PRIMARY KEY (id)"],
                []
            )
            {
                Reasons = reasons,
                Keys = ["ur_c (id)"],
            };

        // 主キーの変更が外れ、uq_a(v) の削除も外した期待
        static UniqueReplacementExpectation UniqueKept(string[] reasons, params string[] others) =>
            new(
                ["AlterPrimaryKey ur_c", "DropUniqueConstraint ur_c uq=uq_a"],
                ["ur_c uq_a (v)"],
                ["ur_c uq_a (v)", .. others]
            )
            {
                Reasons = reasons,
                Keys = ["ur_c (id)"],
            };
    }

    /// <summary>「外す側と作る側の組の行」の 1 組（通常の並びと、目標の図の並びを逆にした行）</summary>
    /// <param name="shape">行の Id の後ろ</param>
    /// <param name="description">行の説明</param>
    /// <param name="live">DB 側の図（方言の型で組む）</param>
    /// <param name="target">目標の図</param>
    /// <param name="expected">方言ごとの期待</param>
    /// <param name="unselected">選ばない項目</param>
    /// <param name="exceptOracle">Oracle に流さない理由（流すなら省く）</param>
    /// <param name="reversedExpected">並びを逆にした行の期待（省けば <paramref name="expected"/>）</param>
    /// <param name="setup">実 DB の段の、同期の前に流す文（流さない方言は null）</param>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> UniqueReplacementRows(
        string shape,
        string description,
        Action<S, string> live,
        Action<S, string> target,
        Func<string, UniqueReplacementExpectation> expected,
        Func<SchemaDiffItem, bool>? unselected = null,
        string? exceptOracle = null,
        Func<string, UniqueReplacementExpectation>? reversedExpected = null,
        Func<string, string?>? setup = null
    )
    {
        string[] dialects =
        [
            .. AllDialects.Where(d => exceptOracle is null || d != DialectNames.Oracle),
        ];

        foreach (var reversed in (bool[])[false, true])
        {
            var expectation = reversed ? reversedExpected ?? expected : expected;
            var row = Row(
                    $"plan-unique-replacement-{shape}{(reversed ? "-reversed" : "")}",
                    $"一意制約を外す項目と作る項目の組: {description}{(!reversed ? "" : reversedExpected is null ? "。図の並びを逆にしても同じ" : "。図の並びを逆にした形")}",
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

                    foreach (var item in items.Where(i => unselected?.Invoke(i) == true))
                    {
                        item.IsSelected = false;
                    }
                })
                .Expect(e =>
                {
                    foreach (var dialect in dialects)
                    {
                        e.For(dialect, x => ExpectUniqueReplacementPlan(x, expectation(dialect)));
                    }
                });

            if (!reversed)
            {
                row = row.OnRealDatabase(r =>
                {
                    foreach (var dialect in dialects)
                    {
                        if (setup?.Invoke(dialect) is { } sql)
                        {
                            r.Setup(sql, dialect);
                        }
                    }

                    r.Expect(e =>
                    {
                        foreach (var dialect in dialects)
                        {
                            e.For(
                                dialect,
                                x => ExpectUniqueReplacementResult(x, dialect, expected(dialect))
                            );
                        }
                    });
                });
            }

            yield return row.Tagged(
                exceptOracle is null
                    ? UniqueReplacementTag
                    : UniqueReplacementTag.Except(DialectNames.Oracle, exceptOracle)
            );
        }
    }

    /// <summary>計画の段の期待（外す項目・外さない一意制約の名指し・作る側が外れた理由）</summary>
    private static void ExpectUniqueReplacementPlan(
        ExpectationBuilder x,
        UniqueReplacementExpectation expected
    )
    {
        x.Excluded.Unordered(expected.Excluded)
            .Warnings.Count("KeyRemovalWithdrawn*", expected.Withdrawn.Length);

        foreach (var parts in expected.Withdrawn.Select(line => line.Split(' ', 2)))
        {
            x.Warnings.Single($"KeyRemovalWithdrawn({parts[0]}): {parts[1]}");
        }

        foreach (var reason in expected.Reasons)
        {
            x.Warnings.Single(reason);
        }
    }

    /// <summary>実 DB の段の期待（同期の結果・作る側が外れた理由・同期の後の一意制約の全部）</summary>
    private static void ExpectUniqueReplacementResult(
        ExpectationBuilder x,
        string dialect,
        UniqueReplacementExpectation expected
    )
    {
        x.Outcome.Exact(expected.Outcome)
            .Excluded.Count("*", expected.Excluded.Length)
            .Warnings.Count("KeyRemovalWithdrawn*", expected.Withdrawn.Length)
            .After.Count("uq *", expected.Remaining.Length);

        // SQLite の取込は制約の名前を持ち帰らないので、警告の種別と表だけを見る
        foreach (var reason in expected.Reasons)
        {
            x.Warnings.Single(
                dialect == DialectNames.Sqlite ? $"{reason.Split(": ", 2)[0]}: *" : reason
            );
        }

        foreach (var parts in expected.Remaining.Select(line => line.Split(' ', 3)))
        {
            x.After.Single(
                $"uq {parts[0]} {(dialect == DialectNames.Sqlite ? "*" : parts[1])} {parts[2]}"
            );
        }

        foreach (var key in expected.Keys)
        {
            x.After.Single($"pk {key}");
        }

        if (expected.RollsBack)
        {
            x.Unchanged();
        }
    }

    /// <summary>一意制約と主キーの名前がスキーマの中で重なれない方言か</summary>
    private static bool SchemaScoped(string dialect) =>
        dialect is DialectNames.SqlServer or DialectNames.PostgreSql or DialectNames.Oracle;

    /// <summary>行の表（名前を持つ物を置く ur_a は、名前の重なりで残る側＝表の名前の順で先）</summary>
    private static S UniqueReplacementTables(S s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table(UniqueReplacementHolder, S.Pk("id", type), S.NotNull("v", type));
        s.Table("ur_p", S.Pk("id", type));
        s.Table(
            "ur_c",
            S.Pk("id", type),
            S.NotNull("v", type),
            S.NotNull("w", type),
            S.NotNull("x", type),
            S.Nullable("f", type)
        );
        return s;
    }

    /// <summary>一意制約を足し、続けて書けるように図を返す</summary>
    private static S WithUnique(this S s, string table, string? name, params string[] columns)
    {
        s.Unique(table, name, columns);
        return s;
    }

    /// <summary>外部キーを足し、続けて書けるように図を返す</summary>
    private static S WithForeignKey(
        this S s,
        string parent,
        string child,
        string name,
        params (string Parent, string Child)[] pairs
    )
    {
        s.Fk(parent, child, name, pairs);
        return s;
    }

    /// <summary>作る側の名前 n を、DB の別の表の主キーの実際の名前にする</summary>
    private static S HeldName(S s)
    {
        s.PrimaryKeyNames[UniqueReplacementHolder] = "n";
        return s;
    }

    /// <summary>目標の図：uq_a を列 w へ移し、列 v の一意制約を名前 n で作る</summary>
    private static S ShiftedUnique(S s) =>
        s.WithUnique("ur_c", "uq_a", "w").WithUnique("ur_c", "n", "v");
}
