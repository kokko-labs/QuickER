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
/// 計画の段と実 DB の段の期待の行（同じ列のキー＝一意制約か主キーを外す項目と作る項目の、作る側が断られるか計画から外れる形）。作る側だけが外れると
/// 列の一意性が DB から消えるので、外す側も外して <c>KeyRemovalWithdrawn</c> で名指しする
/// </summary>
/// <remarks>
/// <para>
/// 図の表は、<c>ur_c</c>（id・v・w・x・f）、名前を持つ物を置く <c>ur_a</c>（id・v）、参照先の <c>ur_p</c>（id）。作る側の一意制約の名前は <c>n</c>
/// で、断られる理由は <c>ur_a</c> の主キーの実際の名前 <c>n</c> を主に使う。名前が表の中だけの MySQL は、別の表の名前とぶつからないので断らない。
/// 名前の重なりは項目を外さないので、作る側だけが外れる形は、同じ列の並びの無効化された一意制約を持つ Oracle の行と、作り直しを取り下げる
/// MySQL・Oracle の行で確かめる。
/// </para>
/// <para>
/// どの行も、目標の図の表・外部キー・一意制約の並びを逆にした行（<c>-reversed</c>。計画の段だけ）と組にする。
/// </para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    private const string UniqueReplacementHolder = "ur_a";
    private const string UniqueBlockedReason =
        "BlockedByUnmodeledConstraint(ur_c): n (ur_c.uq_off)";
    private const string SharedWithForeignKey = "ForeignKeySharesUniqueConstraintName(ur_c): n (n)";

    /// <summary>足す一意制約 n が、名前の重なりで断られる名指し</summary>
    /// <param name="holder">相手の制約（「表.名前」）</param>
    private static string UniqueHeld(string holder) =>
        $"AddUniqueConstraint ur_c uq=n: NameHeld n ({holder})";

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
        /// <summary>必ず断られると名指しする項目と理由（全部）</summary>
        public string[] Refused { get; init; } = [];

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

    /// <summary>作る側が断られ、DB が何も変わらない期待（断られる文を先頭へ移す）</summary>
    /// <param name="refused">断られる項目と理由の全部</param>
    /// <param name="before">同期の前の一意制約</param>
    private static UniqueReplacementExpectation KeptAsIs(
        string[] refused,
        params string[] before
    ) =>
        new([], [], before)
        {
            Refused = refused,
            Outcome = "failed: *",
            RollsBack = true,
        };

    /// <summary>名前をずらす変更（uq_a(v) → uq_a(w)・n(v)）で、n の追加が断られる期待</summary>
    private static UniqueReplacementExpectation ShiftRefused(
        string holder,
        params string[] others
    ) => KeptAsIs([UniqueHeld(holder)], ["ur_c uq_a (v)", .. others]);

    /// <summary>名前をずらす変更で、Oracle が n の追加を外し、uq_a を残す期待</summary>
    /// <param name="withdrawn">外さないと名指しする一意制約</param>
    /// <param name="remaining">同期の後の一意制約</param>
    private static UniqueReplacementExpectation ShiftWithdrawn(
        string withdrawn,
        params string[] remaining
    ) =>
        new(
            ["AlterUniqueConstraint ur_c uq=uq_a", "AddUniqueConstraint ur_c uq=n"],
            [withdrawn],
            remaining
        )
        {
            Reasons = [UniqueBlockedReason],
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
                d => SchemaScoped(d) ? ShiftRefused("ur_a.n") : ShiftApplied()
            ),
            UniqueReplacementRows(
                "name-held-by-unselected-foreign-key",
                "新しい名前 n を同じ表の外部キーが使い、その削除を選ばない（MySQL は一意制約の索引が外部キーの索引と同じ名前になって断る）",
                (s, d) =>
                {
                    UniqueReplacementTables(s, d).WithUnique("ur_c", "uq_a", "v");
                    s.WithForeignKey("ur_p", "ur_c", "n", ("id", "f"));
                },
                (s, d) => ShiftedUnique(UniqueReplacementTables(s, d)),
                d =>
                    d switch
                    {
                        DialectNames.Sqlite => ShiftApplied(),
                        DialectNames.MySql => new([], [], ["ur_c uq_a (w)"])
                        {
                            Reasons = [SharedWithForeignKey],
                            Outcome = "failed: *",
                        },
                        _ => ShiftRefused("ur_c.n"),
                    },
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
                        ? ShiftRefused("ur_a.n", "ur_a n (v)")
                        : ShiftApplied("ur_a n (v)"),
                unselected: i => i.Kind == SchemaDiffKind.DropUniqueConstraint
            ),
            UniqueReplacementRows(
                "name-taken-in-diagram",
                "新しい名前 n を、同じ同期が別の表に足す一意制約が使う（図の並びで先の ur_a が名前を取る。Oracle は、先に足した ur_a の n だけが残る）",
                (s, d) => UniqueReplacementTables(s, d).WithUnique("ur_c", "uq_a", "v"),
                (s, d) =>
                    ShiftedUnique(
                        UniqueReplacementTables(s, d).WithUnique(UniqueReplacementHolder, "n", "v")
                    ),
                d =>
                    !SchemaScoped(d) ? ShiftApplied("ur_a n (v)")
                    : RollsBackOnFailure(d) ? ShiftRefused("ur_a.n")
                    : ShiftRefused("ur_a.n", "ur_a n (v)") with { RollsBack = false },
                reversedExpected: d =>
                    SchemaScoped(d)
                        ? KeptAsIs(["AddUniqueConstraint ur_a uq=n: NameHeld n (ur_c.n)"])
                        : ShiftApplied("ur_a n (v)")
            ),
            UniqueReplacementRows(
                "same-name-twice-in-table",
                "目標の図が同じ表に同じ名前の一意制約を 2 本持ち、片方が DB の uq_a(v, w) を広げる（足す側が断られる）",
                (s, d) => UniqueReplacementTables(s, d).WithUnique("ur_c", "uq_a", "v", "w"),
                (s, d) =>
                    UniqueReplacementTables(s, d)
                        .WithUnique("ur_c", "uq_a", "v", "w", "x")
                        .WithUnique("ur_c", "uq_a", "v", "w"),
                d =>
                    d == DialectNames.Sqlite
                        ? new([], [], ["ur_c uq_a (v,w)", "ur_c uq_a (v,w,x)"])
                        : KeptAsIs(
                            ["AddUniqueConstraint ur_c uq=uq_a: NameHeld uq_a (ur_c.uq_a)"],
                            "ur_c uq_a (v,w)"
                        )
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
            "2 本の名前をずらし、Oracle は新しい一意制約 n を足せない（uq_a を残すと x を作る項目が無くなり、uq_b も残す）",
            (s, d) =>
                UniqueReplacementTables(s, d)
                    .WithUnique("ur_c", "uq_a", "w", "v")
                    .WithUnique("ur_c", "uq_b", "x"),
            (s, d) =>
                UniqueReplacementTables(s, d)
                    .WithUnique("ur_c", "uq_a", "x")
                    .WithUnique("ur_c", "uq_b", "w")
                    .WithUnique("ur_c", "n", "v", "w"),
            d =>
                d == DialectNames.Oracle
                    ? ShiftWithdrawn("ur_c uq_a (w, v)", "ur_c uq_a (w,v)", "ur_c uq_b (x)") with
                    {
                        Excluded =
                        [
                            "AlterUniqueConstraint ur_c uq=uq_a",
                            "AlterUniqueConstraint ur_c uq=uq_b",
                            "AddUniqueConstraint ur_c uq=n",
                        ],
                        Withdrawn = ["ur_c uq_a (w, v)", "ur_c uq_b (x)"],
                    }
                    : new([], [], ["ur_c uq_a (x)", "ur_c uq_b (w)", "ur_c n (v,w)"]),
            disabledOnOracle: ["v", "w"]
        );
        yield return UniqueReplacementRows(
            "columns-in-other-order",
            "ずらした先の列の並びも変え、Oracle は新しい一意制約 n を足せない（並びを見ずに同じ集合とみなす）",
            (s, d) => UniqueReplacementTables(s, d).WithUnique("ur_c", "uq_a", "w", "v"),
            (s, d) =>
                UniqueReplacementTables(s, d)
                    .WithUnique("ur_c", "uq_a", "x")
                    .WithUnique("ur_c", "n", "v", "w"),
            d =>
                d == DialectNames.Oracle
                    ? ShiftWithdrawn("ur_c uq_a (w, v)", "ur_c uq_a (w,v)")
                    : new([], [], ["ur_c uq_a (x)", "ur_c n (v,w)"]),
            disabledOnOracle: ["v", "w"]
        );
        yield return UniqueReplacementRows(
            "twins-in-other-order-both-moved",
            "列の並びだけが違う 2 本を両方ともほかの列へ移し、Oracle は新しい一意制約 n を足せない（1 本だけを残す）",
            (s, d) =>
                UniqueReplacementTables(s, d)
                    .WithUnique("ur_c", "uq_a", "v", "w", "x")
                    .WithUnique("ur_c", "uq_b", "w", "v", "x"),
            (s, d) => MovedTwins(UniqueReplacementTables(s, d)),
            d =>
                d == DialectNames.Oracle
                    ? ShiftWithdrawn("ur_c uq_a (v, w, x)", "ur_c uq_a (v,w,x)", "ur_c uq_b (v,x)")
                    : MovedTwinsApplied(),
            disabledOnOracle: ["x", "v", "w"]
        );
        yield return UniqueReplacementRows(
            "twin-moved-and-new-column-referenced",
            "残した一意制約が作るはずだった列 x への外部キーも足す（Oracle は外部キーに候補キーが無いと警告し、DB が断る。消えてよいのは作り直しを選んだ uq_b の古い形だけ）",
            (s, d) =>
                UniqueReplacementTables(s, d)
                    .WithUnique("ur_c", "uq_a", "v", "w", "x")
                    .WithUnique("ur_c", "uq_b", "w", "v", "x"),
            (s, d) =>
                MovedTwins(UniqueReplacementTables(s, d))
                    .WithForeignKey("ur_c", UniqueReplacementHolder, "fk_x", ("x", "v")),
            d =>
                d == DialectNames.Oracle
                    ? ShiftWithdrawn(
                        "ur_c uq_a (v, w, x)",
                        "ur_c uq_a (v,w,x)",
                        "ur_c uq_b (v,x)"
                    ) with
                    {
                        Reasons = [UniqueBlockedReason, "ForeignKeyNotOnCandidateKey(ur_a): fk_x"],
                        Outcome = "failed: *",
                    }
                    : MovedTwinsApplied(),
            disabledOnOracle: ["x", "v", "w"]
        );
        yield return UniqueReplacementRows(
            "referenced-key-kept",
            "外す側の一意制約を外部キーが参照し、新しい名前 n を別の表の主キーが使う（どの方言も何も変えずに断る）",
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
                : SchemaScoped(d) ? ShiftRefused("ur_a.n")
                : ShiftApplied()
        );
        yield return UniqueReplacementRows(
            "primary-key-covers",
            "外す側と同じ列を主キーが持つ（主キーの変更を選ばないので一意性は残り、選んだ作り直しは計画に残る）",
            (s, d) => HeldName(UniqueReplacementTables(s, d)).WithUnique("ur_c", "uq_a", "id"),
            MovedPrimaryKey,
            d =>
                d switch
                {
                    DialectNames.MySql => new([], [], ["ur_c uq_a (w)", "ur_c n (id)"]),
                    // 主キーと同じ列の一意制約を足せないので、主キーの変更を選ばない同期は n(id) を外す
                    DialectNames.Sqlite => new(
                        ["AddUniqueConstraint ur_c uq=n"],
                        [],
                        ["ur_c - (w)"]
                    ),
                    _ => KeptAsIs([UniqueHeld("ur_a.n")], "ur_c uq_a (id)"),
                },
            unselected: i => i.Kind == SchemaDiffKind.AlterPrimaryKey,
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
            "unnamed-rebuild-refused",
            "名前の無い一意制約へ並びを変えて作り直す項目が、合成名のぶつかりで断られる",
            (s, d) =>
            {
                UniqueReplacementTables(s, d).WithUnique("ur_c", "uq_a", "v", "w");
                s.PrimaryKeyNames[UniqueReplacementHolder] = "UQ_ur_c_w_v";
            },
            (s, d) => UniqueReplacementTables(s, d).Unique("ur_c", null, "w", "v"),
            d =>
                SchemaScoped(d)
                    ? KeptAsIs(
                        [
                            "AlterUniqueConstraint ur_c uq=UQ_ur_c_w_v: NameHeld UQ_ur_c_w_v (ur_a.UQ_ur_c_w_v)",
                        ],
                        "ur_c uq_a (v,w)"
                    )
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
                .WithUnique("ur_c", "n", "x", "v", "w");

        static UniqueReplacementExpectation MovedTwinsApplied() =>
            new([], [], ["ur_c uq_a (x)", "ur_c uq_b (v,x)", "ur_c n (x,v,w)"]);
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
                        Refused = ["AlterColumn ur_f.tb: ColumnHeldByForeignKey *"],
                        Reasons = ["UniqueConstraintRebuildKeptForForeignKey(ur_t): uq_a (fk_t)"],
                        Outcome = "failed: *",
                        RollsBack = true,
                    },
                    _ => new([], [], ["ur_t uq_a (b,a)", "ur_t uq_x (y)"])
                    {
                        // 残した外部キーの列の変更を、DDL が暗黙コミットされる方言だけが先に名指しする
                        Refused =
                            d == DialectNames.MySql
                                ? ["AlterColumn ur_f.tb: ColumnHeldByForeignKey *"]
                                : [],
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
            "主キーを v へ移し、元の列 id に足す一意制約 n の名前を別の表の主キーが使う",
            (s, d) => HeldName(UniqueReplacementTables(s, d)),
            (s, d) => KeyToUnique(UniqueReplacementTables(s, d)),
            d =>
                SchemaScoped(d)
                    ? KeyRefused(["ur_c (id)"], [UniqueHeld("ur_a.n")])
                    : KeyMoved("ur_c n (id)")
        );
        yield return UniqueReplacementRows(
            "key-to-unique-held-by-foreign-key",
            "主キーを v へ移し、元の列 id に足す一意制約 n の名前を同じ表の残す外部キーが使う（MySQL は主キーを移した後の追加が断られる）",
            (s, d) =>
                UniqueReplacementTables(s, d).WithForeignKey("ur_p", "ur_c", "n", ("id", "f")),
            (s, d) => KeyToUnique(UniqueReplacementTables(s, d)),
            d =>
                d switch
                {
                    DialectNames.Sqlite => KeyMoved("ur_c n (id)"),
                    DialectNames.MySql => KeyMoved() with
                    {
                        Reasons = [SharedWithForeignKey],
                        Outcome = "failed: *",
                    },
                    _ => KeyRefused(["ur_c (id)"], [UniqueHeld("ur_c.n")]),
                },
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
            "複合の主キー (id, v) を w へ移し、Oracle は同じ列の並びを変えた一意制約 n(v, id) を足せない（並びを見ずに同じ集合とみなす）",
            (s, d) => WithKey(UniqueReplacementTables(s, d), "id", "v"),
            (s, d) =>
                WithKey(UniqueReplacementTables(s, d), "w").WithUnique("ur_c", "n", "v", "id"),
            d =>
                d == DialectNames.Oracle
                    ? KeyKept("id, v", [])
                    : KeyMoved("ur_c n (v,id)") with
                    {
                        Keys = ["ur_c (w)"],
                    },
            disabledOnOracle: ["v", "id"]
        );
        yield return UniqueReplacementRows(
            "unique-to-key",
            "主キーの無い表の一意制約 uq_a(v) を主キーへ替え、既定の主キー名を別の表の一意制約が使う",
            (s, d) => HeldKeyName(UniqueReplacementTables(s, d)).WithUnique("ur_c", "uq_a", "v"),
            (s, d) => WithKey(HeldKeyName(UniqueReplacementTables(s, d)), "v"),
            d =>
                SchemaScoped(d)
                    ? KeyRefused(
                        [],
                        ["AlterPrimaryKey ur_c: NameHeld PK_ur_c (ur_a.PK_ur_c)"],
                        "ur_c uq_a (v)",
                        "ur_a PK_ur_c (v)"
                    )
                    : KeyMoved("ur_a PK_ur_c (v)")
        );
        yield return UniqueReplacementRows(
            "unique-to-computed-key",
            "計算列の一意制約 uq_a(calc) を主キーへ替える（計算列を主キーへ入れられない DB では、主キーの変更が断られる）",
            (s, d) => ComputedUnique(s, d).WithUnique("pk_calc", "uq_a", "calc"),
            (s, d) =>
                SyncPlanFuzzGenerator.SetPrimaryKey(
                    ComputedUnique(s, d)["pk_calc"],
                    [s.Col("pk_calc", "calc")]
                ),
            d =>
                d is DialectNames.SqlServer or DialectNames.MySql
                    ? KeyRefused(
                        ["pk_calc (id)"],
                        ["AlterPrimaryKey pk_calc: ComputedColumnInPrimaryKey *"],
                        "pk_calc uq_a (calc)"
                    )
                    : new([], [], []) { Keys = ["pk_calc (calc)"] },
            setup: d =>
                RecreateComputedPrimaryKeyTableSql(d, ComputedUniqueShape(d), uniqueName: "uq_a")
        );
        yield return UniqueReplacementRows(
            "key-kept-unique-kept",
            "主キー (id, x) と一意制約 uq_a(v) の列を入れ替え、Oracle は n(x, id) を足せない（主キーの変更を外すと v のキーを作る項目が無くなり、uq_a も残す）",
            (s, d) => PairKey(s, d).WithUnique("ur_c", "uq_a", "v"),
            (s, d) => PairKeyToUnique(UniqueReplacementTables(s, d), "v"),
            d =>
                d == DialectNames.Oracle
                    ? KeyKept("id, x", []) with
                    {
                        Excluded =
                        [
                            "AlterPrimaryKey ur_c",
                            "DropUniqueConstraint ur_c uq=uq_a",
                            "AddUniqueConstraint ur_c uq=n",
                        ],
                        Withdrawn = ["ur_c PRIMARY KEY (id, x)", "ur_c uq_a (v)"],
                        Remaining = ["ur_c uq_a (v)"],
                    }
                    : KeyMoved("ur_c n (x,id)"),
            disabledOnOracle: ["x", "id"]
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
            (s, d) => UniqueReplacementTables(s, d).WithUnique("ur_c", "uq_a", "w", "v"),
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
            disabledOnOracle: ["v", "w"]
        );
        yield return UniqueReplacementRows(
            "key-kept-new-key-referenced",
            "外した主キーの変更が作るはずだった主キー v を、足す外部キーが参照する（Oracle は外部キーの追加も外れる）",
            (s, d) => PairKey(s, d),
            (s, d) =>
                PairKeyToUnique(UniqueReplacementTables(s, d), "v")
                    .WithForeignKey("ur_c", UniqueReplacementHolder, "fk_v", ("v", "v")),
            d =>
                d == DialectNames.Oracle
                    ? KeyKept(
                        "id, x",
                        ["AddForeignKey ur_a.v fk=fk_v"],
                        "SelectedItemRequiresUnselectedItem(ur_a): fk_v (PRIMARY KEY)"
                    )
                    : KeyMoved("ur_c n (x,id)"),
            disabledOnOracle: ["x", "id"]
        );
        yield return UniqueReplacementRows(
            "key-kept-columns-change-nullability",
            "主キーに入る w を NOT NULL に、主キーから外れる id を NULL 許容にする変更も選ぶ（Oracle は主キーが残るので、id の変更だけが外れる）",
            (s, d) =>
            {
                PairKey(s, d);
                s.Col("ur_c", "w").IsNullable = true;
            },
            (s, d) =>
            {
                PairKeyToUnique(UniqueReplacementTables(s, d), "w");
                s.Col("ur_c", "id").IsNullable = true;
            },
            d =>
                d == DialectNames.Oracle
                    ? KeyKept(
                        "id, x",
                        ["AlterColumn ur_c.id"],
                        "SelectedItemRequiresUnselectedItem(ur_c): id (PRIMARY KEY)"
                    )
                    : KeyMoved("ur_c n (x,id)") with
                    {
                        Keys = ["ur_c (w)"],
                    },
            disabledOnOracle: ["x", "id"]
        );
        yield return UniqueReplacementRows(
            "key-name-kept",
            "主キーの変更は今の実際の名前 m のまま付け直すので、m を使う別の表の一意制約の追加も断られる",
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
                    ? KeyRefused(
                        ["ur_c (id)"],
                        [UniqueHeld("ur_a.n"), "AddUniqueConstraint ur_a uq=m: NameHeld m (ur_c.m)"]
                    )
                    : KeyMoved("ur_a m (v)", "ur_c n (id)")
        );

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

        // 主キーを (id, x) にする
        static S PairKey(S s, string dialect) =>
            WithKey(UniqueReplacementTables(s, dialect), "id", "x");

        // 主キーを列 key へ移し、元の列に一意制約 n(x, id) を足す
        static S PairKeyToUnique(S s, string key) =>
            WithKey(s, key).WithUnique("ur_c", "n", "x", "id");

        // 主キーが v へ移った期待
        static UniqueReplacementExpectation KeyMoved(params string[] uniques) =>
            new([], [], uniques) { Keys = ["ur_c (v)"] };

        // Oracle が n を足せず、主キーの変更も外した期待
        static UniqueReplacementExpectation KeyKept(
            string key,
            string[] others,
            params string[] reasons
        ) =>
            new(
                ["AlterPrimaryKey ur_c", "AddUniqueConstraint ur_c uq=n", .. others],
                [$"ur_c PRIMARY KEY ({key})"],
                []
            )
            {
                Reasons = [UniqueBlockedReason, .. reasons],
                Keys = [$"ur_c ({key.Replace(" ", "", StringComparison.Ordinal)})"],
            };

        // 作る側が断られ、主キーも一意制約も変わらない期待
        static UniqueReplacementExpectation KeyRefused(
            string[] keys,
            string[] refused,
            params string[] before
        ) => KeptAsIs(refused, before) with { Keys = keys };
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
    /// <param name="disabledOnOracle">
    /// Oracle の DB の ur_c に置く、無効化された一意制約 uq_off の列（同じ列の並びのキーの追加を DB が断るので、計画がその追加を外す）
    /// </param>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> UniqueReplacementRows(
        string shape,
        string description,
        Action<S, string> live,
        Action<S, string> target,
        Func<string, UniqueReplacementExpectation> expected,
        Func<SchemaDiffItem, bool>? unselected = null,
        string? exceptOracle = null,
        Func<string, UniqueReplacementExpectation>? reversedExpected = null,
        Func<string, string?>? setup = null,
        string[]? disabledOnOracle = null
    )
    {
        string[] dialects =
        [
            .. AllDialects.Where(d => exceptOracle is null || d != DialectNames.Oracle),
        ];

        var disabled = disabledOnOracle is null
            ? null
            : HiddenConstraint.Unique("ur_c", "uq_off", disabledOnOracle) with
            {
                IsDisabled = true,
            };

        foreach (var reversed in (bool[])[false, true])
        {
            var expectation = reversed ? reversedExpected ?? expected : expected;
            var row = Row(
                    $"plan-unique-replacement-{shape}{(reversed ? "-reversed" : "")}",
                    $"一意制約を外す項目と作る項目の組: {description}{(!reversed ? "" : reversedExpected is null ? "。図の並びを逆にしても同じ" : "。図の並びを逆にした形")}",
                    dialects
                )
                .LiveWith(w =>
                {
                    live(w.Live, w.Capability);

                    if (disabled is not null && w.Capability == DialectNames.Oracle)
                    {
                        w.Live.HiddenConstraints.Add(disabled);
                        w.Live.ExcludedConstraints.Add(disabled.ToWarning());
                    }
                })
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
                    if (disabled is not null)
                    {
                        r.Setup($"{disabled.ToSql()};", DialectNames.Oracle);
                    }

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
            .Refused.Unordered(expected.Refused)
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
