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
/// 図の表は、子 <c>fr_c</c>（id・v・w・x）、親 <c>fr_p</c>（id・u）と <c>fr_p2</c>（id）。作る側が外れる理由は、選んでいない主キーの変更
/// （外部キーが参照する列のキーを、一意制約から主キーへ移す変更の片方）を使う。
/// </para>
/// <para>
/// 名前の重なり・型の食い違い・NULL にできない子の列は、項目を外さずに必ず断られると名指しする。DB に在る制約に断られる文は先頭へ移すので何も
/// 変わらず、同じ同期が先に作る制約に断られる追加は、DDL が暗黙コミットされる方言では選んだ削除の後で止まる（MySQL は同じ表の一意制約と名前を
/// 分け合う外部キーを受けることがあるので、断られることがあると知らせる）。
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
        /// <summary>必ず断られると名指しする項目と理由（全部）</summary>
        public string[] Refused { get; init; } = [];

        /// <summary>外れた理由か、断られることがあると知らせる警告（ちょうど 1 件ずつ）</summary>
        public string[] Reasons { get; init; } = [];

        /// <summary>同期の結果</summary>
        public string Outcome { get; init; } = "committed";

        /// <summary>失敗した同期が DB を変えないか（取り込み直した図が前と同じ）</summary>
        public bool RollsBack { get; init; }
    }

    /// <summary>作る側だけが外れたときに、組の両方を外して DB の外部キーを残す期待（支えていた一意制約の削除が断られ、何も変わらない）</summary>
    private static ReplacementExpectation Withdrawn(
        string[] excluded,
        string[] withdrawn,
        params string[] before
    ) =>
        new(excluded, withdrawn, before)
        {
            Reasons = [KeyNotSelectedReason],
            Outcome = "failed: *",
            RollsBack = true,
        };

    /// <summary>作る側の 1 つが必ず断られると名指しする期待</summary>
    /// <param name="dialect">方言（巻き戻る方言は何も変わらない）</param>
    /// <param name="refused">断られる項目と理由</param>
    /// <param name="before">同期の前の外部キー</param>
    /// <param name="applied">DDL が暗黙コミットされる方言で、止まった後に残る外部キー</param>
    private static ReplacementExpectation Refused(
        string dialect,
        string refused,
        string[] before,
        params string[] applied
    ) =>
        new([], [], RollsBackOnFailure(dialect) ? before : applied)
        {
            Refused = [refused],
            Outcome = "failed: *",
            RollsBack = RollsBackOnFailure(dialect),
        };

    /// <summary>新しい名前 n を、同じ同期が足す一意制約 n が先に取る期待</summary>
    /// <param name="dialect">方言（MySQL は、外部キーの列を先頭に持つ索引が残っていれば受けるので、断られることがあると知らせる）</param>
    /// <param name="item">断られる項目</param>
    /// <param name="before">同期の前の外部キー</param>
    /// <param name="stopped">DDL が暗黙コミットされる方言で、選んだ削除が流れて止まった後に残る外部キー</param>
    /// <param name="unnamed">SQLite の同期の後の外部キー</param>
    private static ReplacementExpectation NameTaken(
        string dialect,
        string item,
        string[] before,
        string[] stopped,
        string[] unnamed
    ) =>
        dialect switch
        {
            DialectNames.Sqlite => new([], [], unnamed),
            DialectNames.MySql => new([], [], stopped)
            {
                Reasons = ["ForeignKeySharesUniqueConstraintName(fr_c): n (n)"],
                Outcome = "failed: *",
            },
            _ => Refused(dialect, $"{item}: NameHeld n (fr_c.n)", before, stopped),
        };

    private const string OldForeignKey = "fr_c fk_old (v) -> fr_p(id)";
    private const string RenamedForeignKey = "fr_c n (v) -> fr_p(id)";

    /// <summary>作る側の外部キー n が、選んでいない主キーの変更を前提にして外れる理由</summary>
    private const string KeyNotSelectedReason =
        "SelectedItemRequiresUnselectedItem(fr_c): n (PRIMARY KEY)";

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

    /// <summary>作る側が断られる理由ごとの行（どちらも計画に残し、必ず断られると名指しする）</summary>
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
                RenameTaken
            ),
            ReplacementRows(
                "name-taken-in-diagram-with-child-index",
                "新しい名前 n を同じ同期が足す一意制約が使い、外部キーの列に取込が持ち帰らない索引がある（MySQL は名前 n の索引を作らないので改名が通る）",
                (s, d) =>
                {
                    ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v"));
                    s.UnimportedIndex("fr_c", "v");
                },
                (s, d) =>
                {
                    ReplacementTables(s, d).Unique("fr_c", "n", "x");
                    s.Fk("fr_p", "fr_c", "n", ("id", "v"));
                },
                d =>
                    d == DialectNames.MySql
                        ? RenameTaken(d) with
                        {
                            Remaining = [RenamedForeignKey],
                            Outcome = "committed",
                        }
                        : RenameTaken(d)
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
                        _ => HeldAtStart(
                            "AddForeignKey fr_c.v fk=pk_real: NameHeld pk_real (fr_c.pk_real)"
                        ),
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
                    d is DialectNames.Sqlite or DialectNames.MySql
                        ? RenameTaken(d)
                        : HeldAtStart("AddForeignKey fr_c.v fk=n: NameHeld n (fr_c.n)"),
                unselected: SchemaDiffKind.DropUniqueConstraint
            ),
            ReplacementRows(
                "set-null-on-not-null-column",
                "SET NULL の外部キーの改名と、子の列の NOT NULL 化（SET NULL を NOT NULL の列へ作れない方言だけが断る）",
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
                        DialectNames.SqlServer or DialectNames.MySql => Refused(
                            d,
                            "AddForeignKey fr_c.v fk=n: ChildColumnNotNullable n (fr_c.v *)",
                            [OldForeignKey]
                        ),
                        DialectNames.Sqlite => new([], [], [OldForeignKey]),
                        _ => new([], [], [RenamedForeignKey]),
                    }
            ),
        ];

    /// <summary>相手の制約が始めの DB に在って断られる期待（断られる文を先頭へ移すので、どの方言でも何も変わらない）</summary>
    private static ReplacementExpectation HeldAtStart(string refused) =>
        new([], [], [OldForeignKey])
        {
            Refused = [refused],
            Outcome = "failed: *",
            RollsBack = true,
        };

    /// <summary>fk_old を n へ改名し、n を同じ表の一意制約が使う期待</summary>
    private static ReplacementExpectation RenameTaken(string dialect) =>
        NameTaken(dialect, "AddForeignKey fr_c.v fk=n", [OldForeignKey], [], [OldForeignKey]);

    /// <summary>
    /// 組の決め方の行。作る側が外れる理由は、参照する列のキーを一意制約から主キーへ移す変更のうち、主キーの変更だけを選ばないこと
    /// （<see cref="MovedKeyTables"/>）を使う
    /// </summary>
    private static IEnumerable<
        IEnumerable<ScenarioRow<SyncPlanExpectationInput>>
    > ReplacementPairingRows()
    {
        yield return ReplacementRows(
            "action-changed-too",
            "名前と一緒に参照アクションも変える（定義は同じなので組になる）",
            (s, d) => MovedParent(s, d, target: false).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) =>
                MovedParent(s, d, target: true)
                    .Fk("fr_p", "fr_c", "n", ForeignKeyReferentialAction.Cascade, ("id", "v")),
            d =>
                d == DialectNames.Sqlite
                    ? Withdrawn(["AlterForeignKey fr_c.v fk=n"], [], OldForeignKey)
                    : Withdrawn(
                        ["DropForeignKey fr_c fk=fk_old", "AddForeignKey fr_c.v fk=n"],
                        ["fk_old → n"],
                        OldForeignKey
                    ),
            unselected: SchemaDiffKind.AlterPrimaryKey
        );
        yield return ReplacementRows(
            "parent-changed",
            "名前と一緒に親の表も変える（別の外部キーなので組にならず、選んだ削除は流れる）",
            (s, d) =>
            {
                MovedKeyTables(s, d, target: false);
                s.Fk("fr_p", "fr_c", "fk_old", ("id", "v"));
            },
            (s, d) =>
            {
                MovedKeyTables(s, d, target: true);
                s.Fk("fr_p2", "fr_c", "n", ("id", "v"));
            },
            d =>
                (
                    d == DialectNames.Sqlite
                        ? new(["AlterForeignKey fr_c.v fk=n"], [], [OldForeignKey])
                        : new ReplacementExpectation(["AddForeignKey fr_c.v fk=n"], [], [])
                ) with
                {
                    Reasons = [KeyNotSelectedReason],
                },
            unselected: SchemaDiffKind.AlterPrimaryKey
        );
        yield return ReplacementRows(
            "column-changed",
            "名前と一緒に子の列も変える（別の外部キーなので組にならず、選んだ削除は流れる）",
            (s, d) => MovedParent(s, d, target: false).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) => MovedParent(s, d, target: true).Fk("fr_p", "fr_c", "n", ("id", "w")),
            _ => new(["AddForeignKey fr_c.w fk=n"], [], []) { Reasons = [KeyNotSelectedReason] },
            unselected: SchemaDiffKind.AlterPrimaryKey
        );
        yield return ReplacementRows(
            "composite-pairs-in-other-order",
            "2 列の外部キーの改名で、列の組の並びだけが違う（並びを見ずに同じ定義とみなす）",
            (s, d) =>
                PairKeyTables(s, d, target: false)
                    .Fk("fr_pp", "fr_c", "fk_old", ("a", "v"), ("b", "w")),
            (s, d) =>
                PairKeyTables(s, d, target: true).Fk("fr_pp", "fr_c", "n", ("b", "w"), ("a", "v")),
            d =>
                SameDefinitionWithdrawn(
                    d,
                    ["DropForeignKey fr_c fk=fk_old", "AddForeignKey fr_c.* fk=n"],
                    ["fk_old → n"],
                    "fr_c fk_old (v,w) -> fr_pp(a,b)"
                ),
            unselected: SchemaDiffKind.AlterPrimaryKey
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
            d => Named(d, () => new([], [], [RenamedForeignKey]), OldForeignKey)
        );
        yield return ReplacementRows(
            "two-to-one",
            "同じ定義の 2 本を別の名前の 1 本にする（名前の順の先頭だけが組になり、残りの削除は計画に残る）",
            (s, d) => TwinForeignKeys(MovedParent(s, d, target: false)),
            (s, d) => MovedParent(s, d, target: true).Fk("fr_p", "fr_c", "n", ("id", "v")),
            FirstTwinWithdrawn,
            unselected: SchemaDiffKind.AlterPrimaryKey,
            duplicated: true
        );
        yield return ReplacementRows(
            "two-to-one-in-other-order",
            "同じ定義の 2 本を 1 本にする（DB 側の並びが名前の順と逆でも、名前の順の先頭が組になる）",
            (s, d) =>
            {
                TwinForeignKeys(MovedParent(s, d, target: false));
                s.Relationships.Reverse();
            },
            (s, d) => MovedParent(s, d, target: true).Fk("fr_p", "fr_c", "n", ("id", "v")),
            FirstTwinWithdrawn,
            unselected: SchemaDiffKind.AlterPrimaryKey,
            duplicated: true
        );
        yield return ReplacementRows(
            "two-to-one-prefers-same-action",
            "同じ定義の 2 本を 1 本にする（参照アクションが同じ fk_b が、名前の順で先の fk_a より先に組になる）",
            (s, d) =>
            {
                MovedParent(s, d, target: false).Fk("fr_p", "fr_c", "fk_a", ("id", "v"));
                s.Fk("fr_p", "fr_c", "fk_b", ForeignKeyReferentialAction.Cascade, ("id", "v"));
            },
            (s, d) =>
                MovedParent(s, d, target: true)
                    .Fk("fr_p", "fr_c", "n", ForeignKeyReferentialAction.Cascade, ("id", "v")),
            d =>
                SecondTwinWithdrawn(
                    d,
                    "fr_c fk_a (v) -> fr_p(id) del=NoAction",
                    "fr_c fk_b (v) -> fr_p(id) del=Cascade"
                ),
            unselected: SchemaDiffKind.AlterPrimaryKey,
            duplicated: true
        );
        yield return ReplacementRows(
            "two-to-one-prefers-same-update-action",
            "同じ定義の 2 本を 1 本にする（ON UPDATE の参照アクションだけが違う 2 本も、参照アクションが同じ fk_b が組になる）",
            (s, d) =>
            {
                TwinForeignKeys(MovedParent(s, d, target: false));
                s.Relationships[^1].OnUpdate = ForeignKeyReferentialAction.Cascade;
            },
            (s, d) =>
            {
                MovedParent(s, d, target: true).Fk("fr_p", "fr_c", "n", ("id", "v"));
                s.Relationships[^1].OnUpdate = ForeignKeyReferentialAction.Cascade;
            },
            d =>
                SecondTwinWithdrawn(
                    d,
                    "fr_c fk_a (v) -> fr_p(id) del=NoAction upd=NoAction",
                    "fr_c fk_b (v) -> fr_p(id) del=NoAction upd=Cascade"
                ),
            unselected: SchemaDiffKind.AlterPrimaryKey,
            duplicated: true
        );
        yield return ReplacementRows(
            "one-of-two",
            "同じ定義の 2 本の片方の名前だけを変える（変えない 1 本は差分に出ず、組にもならない）",
            (s, d) => TwinForeignKeys(MovedParent(s, d, target: false)),
            (s, d) =>
            {
                MovedParent(s, d, target: true).Fk("fr_p", "fr_c", "fk_a", ("id", "v"));
                s.Fk("fr_p", "fr_c", "n", ("id", "v"));
            },
            d => SecondTwinWithdrawn(d, TwinLines),
            unselected: SchemaDiffKind.AlterPrimaryKey,
            duplicated: true
        );
        yield return ReplacementRows(
            "one-of-two-beside-action-rebuild",
            "同じ定義の 2 本の片方の名前と、もう片方の参照アクションを変える（参照アクションだけの作り直しは、外れても組として名指ししない）",
            (s, d) => TwinForeignKeys(MovedParent(s, d, target: false)),
            (s, d) =>
            {
                MovedParent(s, d, target: true)
                    .Fk("fr_p", "fr_c", "fk_a", ForeignKeyReferentialAction.Cascade, ("id", "v"));
                s.Fk("fr_p", "fr_c", "n", ("id", "v"));
            },
            d =>
                d == DialectNames.Sqlite
                    ? Withdrawn(["AlterForeignKey fr_c.v fk=fk_a"], [], TwinLines) with
                    {
                        Reasons = [],
                    }
                    : Withdrawn(
                        [
                            "AlterForeignKey fr_c.v fk=fk_a",
                            "DropForeignKey fr_c fk=fk_b",
                            "AddForeignKey fr_c.v fk=n",
                        ],
                        ["fk_b → n"],
                        TwinLines
                    ),
            unselected: SchemaDiffKind.AlterPrimaryKey,
            duplicated: true
        );
        yield return ReplacementRows(
            "both-of-two",
            "同じ定義の 2 本の名前を両方変え、片方の新しい名前だけが使われている（使われている側だけを名指しし、もう片方の組は名指ししない）",
            (s, d) => TwinForeignKeys(ReplacementTables(s, d)),
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                s.Fk("fr_p", "fr_c", "fk_c", ("id", "v"));
                s.Fk("fr_p", "fr_c", "n", ("id", "v"));
            },
            d =>
                NameTaken(
                    d,
                    "AddForeignKey fr_c.v fk=n",
                    TwinLines,
                    ["fr_c fk_c (v) -> fr_p(id)"],
                    TwinLines
                ),
            duplicated: true
        );
        yield return ReplacementRows(
            "shifted-names-create-withdrawn",
            "2 本の名前をずらし（fk_a → fk_b・fk_b → n）、鎖の端の追加が外れる（鎖の全部が外れる）",
            (s, d) =>
            {
                MovedKeyTables(s, d, target: false);
                CrossedForeignKeys(s, "fk_a", "fk_b");
            },
            (s, d) =>
            {
                MovedKeyTables(s, d, target: true);
                CrossedForeignKeys(s, "fk_b", "n");
            },
            d =>
                SameDefinitionWithdrawn(
                    d,
                    [
                        "DropForeignKey fr_c fk=fk_a",
                        "AlterForeignKey fr_c.v fk=fk_b",
                        "AddForeignKey fr_c.w fk=n",
                    ],
                    ["fk_a → fk_b", "fk_b → n"],
                    CrossedLines
                ),
            unselected: SchemaDiffKind.AlterPrimaryKey
        );
        yield return ReplacementRows(
            "old-name-used-by-other-table",
            "改名が外れて残る fk_old を、別の表の外部キーの追加が使う（名前の範囲が表ごとの PostgreSQL は両方持てる。ほかは追加が断られる）",
            (s, d) => MovedParent(s, d, target: false).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) =>
            {
                MovedParent(s, d, target: true).Fk("fr_p", "fr_c", "n", ("id", "v"));
                s.Fk("fr_p2", "fr_e", "fk_old", ("id", "v"));
            },
            d =>
                SameDefinitionWithdrawn(
                    d,
                    ["DropForeignKey fr_c fk=fk_old", "AddForeignKey fr_c.v fk=n"],
                    ["fk_old → n"],
                    OldForeignKey
                ) with
                {
                    Refused = d is DialectNames.PostgreSql or DialectNames.Sqlite
                        ? []
                        : ["AddForeignKey fr_e.v fk=fk_old: NameHeld fk_old (fr_c.fk_old)"],
                },
            unselected: SchemaDiffKind.AlterPrimaryKey
        );
        yield return ReplacementRows(
            "parent-key-rebuilt",
            "名前 n を一意制約が使う改名と、親の主キーを移して一意制約で支える変更",
            (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                s.Col("fr_p", "id").IsPrimaryKey = false;
                s.Col("fr_p", "u").IsPrimaryKey = true;
                s.Unique("fr_p", "uq_p_id", "id");
                s.Fk("fr_p", "fr_c", "n", ("id", "v"));
            },
            RenameTaken
        );
        yield return ReplacementRows(
            "both-ends-change-type",
            "名前 n を一意制約が使う改名と、両端の列を同じ型へ変える変更",
            (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) =>
            {
                ReplacementTables(s, d).Unique("fr_c", "n", "x");
                s.Col("fr_p", "id").DataType = X.BigIntType(d);
                s.Col("fr_c", "v").DataType = X.BigIntType(d);
                s.Fk("fr_p", "fr_c", "n", ("id", "v"));
            },
            RenameTaken
        );
    }

    /// <summary>名前だけを変える組の両方が外れる期待（名前を保存しない SQLite では外部キーの差分が出ず、支えの一意制約の削除だけが断られる）</summary>
    private static ReplacementExpectation SameDefinitionWithdrawn(
        string dialect,
        string[] excluded,
        string[] withdrawn,
        params string[] before
    ) =>
        dialect == DialectNames.Sqlite
            ? Withdrawn([], [], before) with
            {
                Reasons = [],
            }
            : Withdrawn(excluded, withdrawn, before);

    /// <summary>同じ定義の 2 本のうち、名前の順の先頭 fk_a が n と組になって外れる期待</summary>
    private static ReplacementExpectation FirstTwinWithdrawn(string dialect) =>
        SameDefinitionWithdrawn(
            dialect,
            ["DropForeignKey fr_c fk=fk_a", "AddForeignKey fr_c.v fk=n"],
            ["fk_a → n"],
            TwinLines
        );

    /// <summary>同じ定義の 2 本のうち、fk_b が n と組になって外れる期待</summary>
    private static ReplacementExpectation SecondTwinWithdrawn(
        string dialect,
        params string[] before
    ) =>
        SameDefinitionWithdrawn(
            dialect,
            ["DropForeignKey fr_c fk=fk_b", "AddForeignKey fr_c.v fk=n"],
            ["fk_b → n"],
            before
        );

    /// <summary>作る側が必ず断られ、ほかの変更も一緒に流す行（DDL が暗黙コミットされる方言では、選んだ削除が流れて止まることがある）</summary>
    private static IEnumerable<
        IEnumerable<ScenarioRow<SyncPlanExpectationInput>>
    > ReplacementRefusedRows()
    {
        yield return ReplacementRows(
            "child-type-changed",
            "改名と、子の列だけの型の変更（改名した外部キーの追加が断られる）",
            (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) =>
            {
                ReplacementTables(s, d).Fk("fr_p", "fr_c", "n", ("id", "v"));
                s.Col("fr_c", "v").DataType = TextType(d);
            },
            RenameTypesRefused
        );
        yield return ReplacementRows(
            "parent-type-changed",
            "改名と、親の列だけの型の変更（改名した外部キーの追加が断られる）",
            (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) =>
            {
                ReplacementTables(s, d).Fk("fr_p", "fr_c", "n", ("id", "v"));
                s.Col("fr_p", "id").DataType = TextType(d);
            },
            RenameTypesRefused
        );
        yield return ReplacementRows(
            "shifted-names-rebuild-refused",
            "2 本の名前をずらし、鎖の途中の作り直しが型の食い違いで断られる（MySQL・Oracle は作り直しの古い側を残す。同じ定義を 2 本持てない Oracle は鎖の端の追加も断る）",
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
                        // 暗黙コミットの方言は、残した古い側と同じ名前の追加を 1 文目で断る
                        Refused(d, ShiftedTypesRefused, CrossedLines, CrossedLines) with
                        {
                            Refused =
                                d == DialectNames.Oracle
                                    ?
                                    [
                                        ShiftedTypesRefused,
                                        "AddForeignKey fr_c.w fk=n: SameForeignKeyExists n (fr_c.fk_b)",
                                    ]
                                    : [ShiftedTypesRefused],
                            RollsBack = true,
                        },
                    CrossedLines
                )
        );
        yield return ReplacementRows(
            "swapped-names-rebuild-refused",
            "2 本の名前を入れ替え、片方の作り直しが型の食い違いで断られる（Oracle は残した古い側どうしが、もう片方の作り直しと列の変更も断る）",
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
                        new([], [], CrossedLines)
                        {
                            Refused =
                                d == DialectNames.Oracle
                                    ?
                                    [
                                        "AlterColumn fr_c.w: ColumnHeldByForeignKey *",
                                        "AlterForeignKey fr_c.v fk=fk_b: SameForeignKeyExists fk_b (fr_c.fk_a)",
                                        "AlterForeignKey fr_c.w fk=fk_a: SameForeignKeyExists fk_a (fr_c.fk_b)",
                                        "AlterForeignKey fr_c.w fk=fk_a: TypesRefused fk_a (*",
                                    ]
                                    : ["AlterForeignKey fr_c.w fk=fk_a: TypesRefused fk_a (*"],
                            Outcome = "failed: *",
                            RollsBack = true,
                        },
                    CrossedLines
                )
        );
        yield return ReplacementRows(
            "type-changed-and-parent-key-dropped",
            "改名と、子の列の型の変更と、親の主キーの解除（改名した外部キーの追加が断られる）",
            (s, d) => ReplacementTables(s, d).Fk("fr_p", "fr_c", "fk_old", ("id", "v")),
            (s, d) =>
            {
                ReplacementTables(s, d).Fk("fr_p", "fr_c", "n", ("id", "v"));
                s.Col("fr_c", "v").DataType = TextType(d);
                s.Col("fr_p", "id").IsPrimaryKey = false;
            },
            d =>
                RenameTypesRefused(d) with
                {
                    Outcome = "failed: *",
                    RollsBack = RollsBackOnFailure(d),
                }
        );
        yield return ReplacementRows(
            "parent-unique-dropped",
            "名前 n を一意制約が使う改名と、外部キーが参照する親の一意制約の削除（改名した外部キーも参照先を失う）",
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
                NameTaken(
                    d,
                    "AddForeignKey fr_c.v fk=n",
                    ["fr_c fk_old (v) -> fr_p(u)"],
                    [],
                    ["fr_c fk_old (v) -> fr_p(u)"]
                ) with
                {
                    Outcome = "failed: *",
                    RollsBack = RollsBackOnFailure(d),
                }
        );
        yield return ReplacementRows(
            "parent-key-lost",
            "名前 n を一意制約が使う改名と、親の主キーの解除（暗黙コミットの方言では、選んだ削除の外部キーだけが無くなり、隣の外部キーは残る）",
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
                NameTaken(
                    d,
                    "AddForeignKey fr_c.v fk=n",
                    [OldForeignKey, SiblingForeignKey],
                    [SiblingForeignKey],
                    [OldForeignKey, SiblingForeignKey]
                ) with
                {
                    Outcome = "failed: *",
                    RollsBack = RollsBackOnFailure(d),
                }
        );
    }

    /// <summary>名前をずらす変更の途中の作り直しが、型の食い違いで断られる名指し</summary>
    private const string ShiftedTypesRefused =
        "AlterForeignKey fr_c.v fk=fk_b: TypesRefused fk_b (*";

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
                {
                    if (realExpected is not null)
                    {
                        r.PlanDiffersFromNet(
                            "取込が 2 本の外部キーを宣言と逆の並びで返すので、差分の組が入れ替わる",
                            DialectNames.Sqlite
                        );
                    }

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
                    });
                });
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
            .Refused.Unordered(expected.Refused)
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

    /// <summary>fk_old を n へ改名する追加が、型の食い違いで断られる期待</summary>
    /// <param name="dialect">方言</param>
    private static ReplacementExpectation RenameTypesRefused(string dialect) =>
        Named(
            dialect,
            () => Refused(dialect, "AddForeignKey fr_c.v fk=n: TypesRefused n (*", [OldForeignKey]),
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

    /// <summary><see cref="ReplacementTables"/> に、2 列のキー (a, b) を一意制約（DB）から主キー（目標の図）へ移す親を足す</summary>
    private static S PairKeyTables(S s, string dialect, bool target)
    {
        var type = X.IntType(dialect);
        ReplacementTables(s, dialect)
            .Table(
                "fr_pp",
                target ? S.Pk("a", type) : S.NotNull("a", type),
                target ? S.Pk("b", type) : S.NotNull("b", type),
                target ? S.NotNull("k", type) : S.Pk("k", type)
            );

        if (!target)
        {
            s.Unique("fr_pp", "uq_pp", "a", "b");
        }

        return s;
    }

    /// <summary><see cref="ReplacementTables"/> の fr_p の id のキーを、一意制約（DB）から主キー（目標の図）へ移す</summary>
    private static S MovedParent(S s, string dialect, bool target)
    {
        ReplacementTables(s, dialect);
        s.Col("fr_p", "id").IsPrimaryKey = target;
        s.Col("fr_p", "u").IsPrimaryKey = !target;

        if (!target)
        {
            s.Unique("fr_p", "uq_p_id", "id");
        }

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

    /// <summary><see cref="TwinForeignKeys"/> の 2 本</summary>
    private static string[] TwinLines => ["fr_c fk_a (v) -> fr_p(id)", "fr_c fk_b (v) -> fr_p(id)"];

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
