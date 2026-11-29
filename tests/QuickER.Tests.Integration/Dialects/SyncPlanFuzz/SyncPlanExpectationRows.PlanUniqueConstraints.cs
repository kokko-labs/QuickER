using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;
using C = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.SyncPlanExpectationCapabilities;
using I = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationItems;
using ProviderStrings = QuickER.Provider.Resources.Strings;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 計画の段の期待の行（一意制約：セクションの順序・候補キーの証明・構成列の変更に伴う暗黙の外し直し・外部キーの破壊の警告・再構築）
/// </summary>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>
    /// 明示的に外す一意制約と暗黙の外し直しの照合（形, DB の一意制約の名前〔すべて code 列。空文字は名前なし〕,
    /// 明示的に外す名前, 同じ計画で足す図の一意制約の名前, code 列を消すか〔偽なら型を変える〕, 暗黙の削除, 暗黙の付け直し）
    /// </summary>
    private static (
        string Shape,
        string[] Live,
        string[] Drops,
        string[] Adds,
        bool DropColumn,
        string[] ImplicitDrops,
        string[] ImplicitReAdds
    )[] ExplicitUniqueDrops =>
        [
            ("single-dropped", ["UQ_customer_code"], ["UQ_customer_code"], [], false, [], []),
            ("twin-one-dropped", ["UQ1", "UQ2"], ["UQ1"], [], false, ["UQ2"], ["UQ2"]),
            ("twin-both-dropped", ["UQ1", "UQ2"], ["UQ1", "UQ2"], [], false, [], []),
            ("unnamed-dropped", [""], [""], [], false, [], []),
            ("unnamed-add-is-not-matched", ["UQ1"], [], [""], false, ["UQ1"], ["UQ1"]),
            (
                "synthesized-name-add-is-not-matched",
                ["UQ1"],
                [],
                ["UQ_customer_code"],
                false,
                ["UQ1"],
                ["UQ1"]
            ),
            ("twin-one-dropped-with-column-drop", ["UQ1", "UQ2"], ["UQ1"], [], true, ["UQ2"], []),
            (
                "twin-both-dropped-with-column-drop",
                ["UQ1", "UQ2"],
                ["UQ1", "UQ2"],
                [],
                true,
                [],
                []
            ),
        ];

    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> PlanUniqueConstraintRows() =>
        [
            Row(
                    "plan-uq-sections-are-in-fixed-order",
                    "一意制約セクションは解除＝FK 解除直後・追加＝FK 追加直前に並ぶ",
                    C.Neutral
                )
                .Items(_ =>
                    [
                        I.ForeignKey(SchemaDiffKind.AddForeignKey),
                        I.Unique(SchemaDiffKind.AddUniqueConstraint, "T", null, ["code"]),
                        I.Item(SchemaDiffKind.AlterColumn, column: S.Nullable("altered", "INT")),
                        I.Unique(SchemaDiffKind.DropUniqueConstraint, "T", "uq_old", ["memo"]),
                        I.ForeignKey(SchemaDiffKind.DropForeignKey),
                    ]
                )
                .NoContext()
                .Expect(e =>
                    e.Sections.Exact(
                        "DropForeignKey: *",
                        "DropUniqueConstraint: *",
                        "AlterColumn: *",
                        "AddUniqueConstraint: *",
                        "AddForeignKey: *"
                    )
                ),
            Row(
                    "plan-uq-candidate-key-kept-by-unique-no-warning",
                    "候補キー証明: 被参照列に UNIQUE が残るなら主キー付け替えでも警告しない",
                    DialectNames.SqlServer
                )
                // customer(id) は主キー兼被参照列。加えて id に一意制約が張られている
                .Live(s => CustomerOrdersWithUnique(s, "UQ_customer_id", "id"))
                // 主キーを code へ付け替える（被参照列 id は主キーから外れるが一意制約で候補キーのまま）
                .Items(_ => [MoveCustomerPrimaryKeyToCode()])
                // 依存する外部キーの自動の外し直しそのものは行う
                .Expect(e => e.Warnings.Empty().Sections.Contains("AddForeignKey: *")),
            Row(
                    "plan-uq-not-covering-referenced-column-warns",
                    "候補キー証明: UNIQUE が被参照列と一致しなければ警告する",
                    DialectNames.SqlServer
                )
                // 一意制約は (id, code) の複合＝id 単独の一意性は保証しない
                .Live(s => CustomerOrdersWithUnique(s, "UQ_customer_id_code", "id", "code"))
                .Items(_ => [MoveCustomerPrimaryKeyToCode()])
                .Expect(e => e.Warnings.Exact("ForeignKeyRebuildMayLoseCandidateKey(orders)*")),
            Row(
                    "plan-uq-dropped-in-same-sync-warns",
                    "候補キー証明: 根拠の UNIQUE を同時に削除するなら警告する",
                    DialectNames.SqlServer
                )
                .Live(s => CustomerOrdersWithUnique(s, "UQ_customer_id", "id"))
                .Items(_ =>
                    [
                        MoveCustomerPrimaryKeyToCode(),
                        I.Unique(
                            SchemaDiffKind.DropUniqueConstraint,
                            "customer",
                            "UQ_customer_id",
                            ["id"]
                        ),
                    ]
                )
                .Expect(e => e.Warnings.Contains("ForeignKeyRebuildMayLoseCandidateKey(*")),
            Row(
                    "plan-uq-unselected-add-is-not-relied-on",
                    "候補キー証明: 未選択の UNIQUE 追加はあてにしない",
                    DialectNames.SqlServer
                )
                .Live(s => CustomerOrdersWithUnique(s, null))
                .Items(_ =>
                    [
                        MoveCustomerPrimaryKeyToCode(),
                        I.Unique(
                            SchemaDiffKind.AddUniqueConstraint,
                            "customer",
                            null,
                            ["id"],
                            selected: false
                        ),
                    ]
                )
                .Expect(e => e.Warnings.Contains("ForeignKeyRebuildMayLoseCandidateKey(*")),
            Row(
                    "plan-uq-member-alter-injects-implicit-drop-and-readd",
                    "一意制約: 構成列の定義変更で自動 DROP → 再 ADD が注入される",
                    DialectNames.SqlServer
                )
                .Live(s =>
                {
                    s.Tbl("customer", ("id", "INT", true), ("code", "INT", false));
                    s.Unique("customer", "UQ_customer_code", "code");
                })
                .Items(_ =>
                    [
                        new SchemaDiffItem
                        {
                            Kind = SchemaDiffKind.AlterColumn,
                            TableName = "customer",
                            ColumnName = "code",
                            Column = S.Nullable("code", "BIGINT"),
                            IsSelected = true,
                        },
                    ]
                )
                .Expect(e =>
                    e.Sections.Exact(
                            "DropUniqueConstraint: *",
                            "AlterColumn: *",
                            "AddUniqueConstraint: *"
                        )
                        .Items.Count("DropUniqueConstraint > *", 1)
                        .Items.Count("AddUniqueConstraint > *", 1)
                        .Items.Single(
                            "DropUniqueConstraint > * uq=UQ_customer_code * uqcols=(code) desc=\""
                                + string.Format(
                                    ProviderStrings.Diff_AutoUniqueConstraintRebuild,
                                    "code"
                                )
                                + "\"",
                            "AddUniqueConstraint > * uqcols=(code) *"
                        )
                ),
            .. ExplicitUniqueDropRows(),
            Row(
                    "plan-uq-drop-on-referenced-column-warns-fk-break",
                    "一意制約: 被参照列の UNIQUE 削除は FK 破壊の警告を積む",
                    DialectNames.SqlServer
                )
                .Live(s =>
                {
                    ExpectationScenarios.CustomerOrders(s);
                    s.Unique("customer", "UQ_customer_id", "id");
                })
                .Items(_ =>
                    [
                        I.Unique(
                            SchemaDiffKind.DropUniqueConstraint,
                            "customer",
                            "UQ_customer_id",
                            ["id"]
                        ),
                    ]
                )
                // 警告は実行を止めない（削除そのものは計画に残る）
                .Expect(e =>
                    e.Warnings.Exact(
                            "UniqueConstraintDropMayBreakForeignKey(customer): orders.FK_orders_customer"
                        )
                        .Sections.Exact("DropUniqueConstraint: *")
                ),
            Row(
                    "plan-uq-drop-on-unrelated-column-no-warning",
                    "一意制約: 被参照列と無関係な UNIQUE 削除は警告しない",
                    DialectNames.SqlServer
                )
                .Live(s => CustomerOrdersWithUnique(s, "UQ_customer_code", "code"))
                .Items(_ =>
                    [
                        I.Unique(
                            SchemaDiffKind.DropUniqueConstraint,
                            "customer",
                            "UQ_customer_code",
                            ["code"]
                        ),
                    ]
                )
                .Expect(e => e.Warnings.Empty()),
            Row(
                    "plan-uq-rebuild-changes-are-folded-into-synthesis",
                    "再構築方言: 一意制約の追加・削除は合成スキーマへ畳まれる",
                    DialectNames.Sqlite
                )
                .Live(s =>
                {
                    s.Tbl(
                        "product",
                        ("id", "INT", true),
                        ("sku", "TEXT", false),
                        ("legacy", "TEXT", false)
                    );
                    s.Unique("product", null, "legacy");
                })
                .Items(_ =>
                    [
                        I.Unique(SchemaDiffKind.DropUniqueConstraint, "product", null, ["legacy"]),
                        I.Unique(SchemaDiffKind.AddUniqueConstraint, "product", null, ["sku"]),
                    ]
                )
                // 一意制約の変更だけでも再構築が起き（セクションへは残らない）、legacy の制約が消えて sku の制約が加わる
                // （構成列は合成後の列で引ける）
                .Expect(e =>
                    e.Sections.Empty()
                        .Rebuilds.Count("* cols *", 1)
                        .Rebuilds.Count("product uq *", 1)
                        .Rebuilds.Single("product rebuild", "product uq * (sku)")
                ),
            // 同じ列集合の名前付きの一意制約が 2 つあれば、外すのは削除の項目と同じ名前の 1 つだけ（照合は名前と列集合）
            Row(
                    "plan-uq-rebuild-drops-only-same-named-twin",
                    "再構築方言: 一意制約の追加・削除は合成スキーマへ畳まれる",
                    DialectNames.Sqlite
                )
                .Live(s =>
                {
                    s.Tbl("product", ("id", "INT", true), ("sku", "TEXT", false));
                    s.Unique("product", "UQ1", "sku");
                    s.Unique("product", "UQ2", "sku");
                })
                .Items(_ =>
                    [I.Unique(SchemaDiffKind.DropUniqueConstraint, "product", "UQ1", ["sku"])]
                )
                .Expect(e =>
                    e.Rebuilds.Count("* cols *", 1)
                        .Rebuilds.Count("product uq *", 1)
                        .Rebuilds.Single("product uq UQ2 (sku)")
                ),
            // 名前の無い双子（列の並びだけが違う）は、選んだ削除の並びの 1 つだけを外す（名前つきの双子は上の行）
            .. UnnamedUniqueTwinRows(),
            // 名前つきの、列の並びだけが違う双子は、選んだ削除の名前の 1 つだけを外す（逐次 DDL の方言。Oracle も持てる）
            .. NamedReorderedUniqueTwinRows(),
            UniqueDropBreakingForeignKeysWithDelimitedNamesRow(),
        ];

    /// <summary>
    /// 4PE5：複合の一意制約の削除が壊しうる外部キー 2 本の警告は、Detail（「子の表.外部キーの名前」）が同じ文字列になっても外部キーごとに 1 件ずつ
    /// 出す。子の表 pe5_a.pe5_b（別のスキーマ pe5_a）の外部キー pe5_c と、子の表 pe5_a の外部キー pe5_b.pe5_c は、どちらも Detail が
    /// <c>pe5_a.pe5_b.pe5_c</c> になる。既定の側の子の表 pe5_b（別のスキーマにも同じ名前の表がある）の外部キー pe5_c（別のスキーマの表にも同じ
    /// 名前の外部キーがある）は Detail が <c>pe5_b.pe5_c</c> で、別に 1 件
    /// </summary>
    /// <remarks>
    /// 重ね方は外部キーの身元で決め、Detail の値で決めない（値で重ねると、区切り文字の境目をずらした別の外部キーの警告が 1 件に畳まれる）。
    /// Detail の形は変えない（実行の確認の文言が読む）。
    /// </remarks>
    private static ScenarioRow<SyncPlanExpectationInput> UniqueDropBreakingForeignKeysWithDelimitedNamesRow() =>
        Row(
                "plan-warning-unique-drop-may-break-fk-delimited-names-with-same-detail-named-per-fk",
                "同期: 複合の一意制約の削除が壊しうる外部キー 2 本は、子の表と外部キーの名前の境目をずらして Detail が同じ文字列になっても、外部キーごとに名指しする",
                AllDialects
            )
            .LiveWith(w =>
            {
                var type = RealCrossDialectScenarios.IntType(w.Capability);
                w.Live.Table("pe5_p", S.Pk("id", type), S.NotNull("u", type), S.NotNull("v", type));
                w.Live.Unique("pe5_p", "uq_pe5_p_uv", "u", "v");
                w.Live.Table(
                    "pe5_a.pe5_b",
                    S.Pk("id", type),
                    S.Nullable("pu", type),
                    S.Nullable("pv", type)
                );
                w.Live.Fk("pe5_p", "pe5_a.pe5_b", "pe5_c", ("u", "pu"), ("v", "pv"));
                w.Live.Table(
                    "pe5_a",
                    S.Pk("id", type),
                    S.Nullable("pu", type),
                    S.Nullable("pv", type)
                );
                w.Live.Fk("pe5_p", "pe5_a", "pe5_b.pe5_c", ("u", "pu"), ("v", "pv"));
                w.Live.Table(
                    "pe5_b",
                    S.Pk("id", type),
                    S.Nullable("pu", type),
                    S.Nullable("pv", type)
                );
                w.Live.Fk("pe5_p", "pe5_b", "pe5_c", ("u", "pu"), ("v", "pv"));
            })
            .TargetFromLive(s => s["pe5_p"].UniqueConstraints.Clear())
            .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.DropUniqueConstraint))
            .Expect(e =>
                e.Warnings.Count(
                        "UniqueConstraintDropMayBreakForeignKey(pe5_p): pe5_a.pe5_b.pe5_c",
                        2
                    )
                    .Warnings.Count("UniqueConstraintDropMayBreakForeignKey(pe5_p): pe5_b.pe5_c", 1)
                    .Excluded.Empty()
            )
            .Tagged(RowTag.Ledger("m4-pe5"));

    /// <summary>
    /// 名前つきの一意制約の双子（列の並びだけが違う <c>UNIQUE (a, b)</c> の uq_tw_ab と <c>UNIQUE (b, a)</c> の uq_tw_ba）の片方の削除だけを選ぶ行。
    /// 照合キー（表・DB の名前・列集合）は名前で見分けるので、もう片方は残る
    /// </summary>
    /// <remarks>
    /// Oracle は同じ列の並びの一意制約を 2 つ持てない（ORA-02261）が、列の並びだけが違う双子は持てる（2026-11-29 の実測）。差分の名前の段が
    /// 残す方を図の同じ名前の制約と組み、消した方だけを削除の項目にし、同期スクリプトは名前で外す。SQLite は取込が一意制約の名前を持ち帰らない
    /// ので、名前の無い双子の行（<see cref="UnnamedUniqueTwinRows"/>）が受け持つ。
    /// </remarks>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> NamedReorderedUniqueTwinRows()
    {
        string[] namedTwinDialects =
        [
            .. SyncPlanExpectationCapabilities.AllDialects.Where(d => d != DialectNames.Sqlite),
        ];

        foreach (
            var (dropped, kept, droppedName) in new[]
            {
                ("a,b", "b,a", "uq_tw_ab"),
                ("b,a", "a,b", "uq_tw_ba"),
            }
        )
        {
            yield return Row(
                    $"realdb-uq-named-twin-reordered-drop-of-{dropped.Replace(',', '-')}-keeps-{kept.Replace(',', '-')}",
                    $"[Integration] 名前つきの一意制約の双子 ({dropped})・({kept}) の ({dropped}) を図から消してその削除だけを選ぶと、({kept}) は残る（Oracle を含む逐次 DDL の方言）",
                    namedTwinDialects
                )
                .LiveWith(w =>
                {
                    var type = RealCrossDialectScenarios.IntType(w.Capability);
                    w.Live.Table(
                        "tw",
                        ExpectationSchema.Pk("id", type),
                        ExpectationSchema.Nullable("a", type),
                        ExpectationSchema.Nullable("b", type)
                    );
                    w.Live.Unique("tw", "uq_tw_ab", "a", "b");
                    w.Live.Unique("tw", "uq_tw_ba", "b", "a");
                })
                .TargetFromLive(s =>
                    s["tw"]
                        .UniqueConstraints.RemoveAll(u =>
                            string.Equals(
                                u.Name,
                                droppedName,
                                System.StringComparison.OrdinalIgnoreCase
                            )
                        )
                )
                .Select(items =>
                {
                    foreach (var item in items)
                    {
                        item.IsSelected = item.Kind == SchemaDiffKind.DropUniqueConstraint;
                    }
                })
                .Expect(e =>
                    e.Diff.Count("DropUniqueConstraint *", 1).Excluded.Empty().Warnings.Empty()
                )
                .OnRealDatabase(r =>
                {
                    foreach (var dialect in namedTwinDialects)
                    {
                        r.Setup(
                            RealCrossDialectScenarios.Insert(
                                dialect,
                                "tw",
                                ["id", "a", "b"],
                                "1, 1, 2"
                            ),
                            dialect
                        );
                    }

                    r.Expect(e =>
                    {
                        e.Before.Count("uq tw *", 2);
                        e.Outcome.Exact("committed");
                        e.After.Count("uq tw *", 1);
                        e.After.Contains($"uq tw * ({kept})");
                    });
                })
                .Tagged(
                    RowTag
                        .Ledger("fix-a")
                        .Except(
                            DialectNames.Sqlite,
                            "SQLite の取込は一意制約の名前を持ち帰らないので名前つきの双子にならない（名前の無い双子の行 plan-uq-unnamed-twin-* が受け持つ）"
                        )
                );
        }
    }

    /// <summary>
    /// 名前の無い一意制約の双子（列の並びだけが違う <c>UNIQUE (a, b)</c>・<c>UNIQUE (b, a)</c>）の片方の削除だけを選ぶ行（4 回目の効果測定の
    /// 4PA1）と、同じ並びの名前の無い 2 つの対照
    /// </summary>
    /// <remarks>
    /// SQLite の取込は一意制約の名前を持ち帰らない（自動名 <c>sqlite_autoindex_*</c> だけ）ので、名前の無い一意制約は SQLite の取込だけが作る。
    /// 図の DDL は 2 つに名前を合成して作るが、取り込み直すと 2 つとも名前が無い。再構築は選んだ削除の並びの 1 つだけを外し、もう片方を
    /// 残す（網の rebuilds の面と、実 SQLite の汎用の表明 3＝選ばなかった項目が残る）。同じ並びの 2 つは SQLite が 1 つの索引にまとめるので、
    /// 取り込むと 1 つになる（実 DB だけの対照）。
    /// </remarks>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> UnnamedUniqueTwinRows()
    {
        foreach (var (dropped, kept) in new[] { ("a,b", "b,a"), ("b,a", "a,b") })
        {
            var droppedColumns = dropped.Split(',');
            yield return Row(
                    $"plan-uq-unnamed-twin-drop-of-{dropped.Replace(',', '-')}-keeps-{kept.Replace(',', '-')}",
                    $"[Integration] SQLite: 名前の無い一意制約の双子 ({dropped})・({kept}) の両方を図から消し、({dropped}) の削除だけを選ぶと、({kept}) は残る",
                    DialectNames.Sqlite
                )
                .Live(s =>
                {
                    s.Tbl(
                        "tw",
                        ("id", "INTEGER", true),
                        ("a", "INTEGER", false),
                        ("b", "INTEGER", false)
                    );
                    s.Unique("tw", null, "a", "b");
                    s.Unique("tw", null, "b", "a");
                })
                .TargetFromLive(s => s["tw"].UniqueConstraints.Clear())
                .Select(items => SelectUniqueDropOf(items, droppedColumns))
                .Expect(e =>
                    e.Diff.Count("DropUniqueConstraint *", 2)
                        .Rebuilds.Count("tw uq *", 1)
                        .Rebuilds.Single($"tw uq - ({kept})")
                )
                .OnRealDatabase(r =>
                    r.Setup("INSERT INTO \"tw\" (\"id\", \"a\", \"b\") VALUES (1, 1, 2);")
                        .Expect(e =>
                        {
                            e.Before.Count("uq tw *", 2);
                            e.Outcome.Exact("committed");
                            e.After.Count("uq tw *", 1);
                            e.After.Contains($"uq tw - ({kept})");
                        })
                )
                .Tagged(UnnamedUniqueTwinTag());
        }

        // 同期後の一意制約（候補キーの証明の材料）も、外す 1 つだけを落とす（両方を落とすと、残る (b,a) を参照する外部キーの追加を
        // 候補キーの無い参照として名指しする）
        yield return Row(
                "plan-uq-unnamed-twin-drop-of-a-b-keeps-b-a-as-candidate-key-of-added-fk",
                "[Integration] SQLite: 名前の無い一意制約の双子 (a,b)・(b,a) の (a,b) の削除だけを選び、(a,b) を参照する外部キーを足すと、残る (b,a) が候補キーなので警告しない",
                DialectNames.Sqlite
            )
            .Live(s =>
            {
                s.Tbl(
                    "tw",
                    ("id", "INTEGER", true),
                    ("a", "INTEGER", false),
                    ("b", "INTEGER", false)
                );
                s.Unique("tw", null, "a", "b");
                s.Unique("tw", null, "b", "a");
                s.Tbl(
                    "tc",
                    ("id", "INTEGER", true),
                    ("x", "INTEGER", false),
                    ("y", "INTEGER", false)
                );
            })
            .TargetFromLive(s =>
            {
                s["tw"].UniqueConstraints.Clear();
                s.Fk("tw", "tc", "fk_tc_tw", ("a", "x"), ("b", "y"));
            })
            .Select(items =>
            {
                SelectUniqueDropOf(items, ["a", "b"]);

                foreach (var item in items.Where(i => i.Kind == SchemaDiffKind.AddForeignKey))
                {
                    item.IsSelected = true;
                }
            })
            .Expect(e =>
                e.Warnings.Empty().Rebuilds.Count("tw uq *", 1).Rebuilds.Single("tw uq - (b,a)")
            )
            .Tagged(UnnamedUniqueTwinTag());

        // 列と一緒に消える一意制約の判定も、明示に外す 1 つだけを外したと数える（両方を外したと数えると、列と一緒に消える (b,a) を
        // 名指ししない）
        yield return Row(
                "plan-uq-unnamed-twin-drop-of-a-b-with-column-a-names-b-a-dropped-with-column",
                "[Integration] SQLite: 名前の無い一意制約の双子 (a,b)・(b,a) の (a,b) の削除と列 a の削除を選ぶと、(b,a) は列と一緒に消えると名指しする",
                DialectNames.Sqlite
            )
            .Live(s =>
            {
                s.Tbl(
                    "tw",
                    ("id", "INTEGER", true),
                    ("a", "INTEGER", false),
                    ("b", "INTEGER", false)
                );
                s.Unique("tw", null, "a", "b");
                s.Unique("tw", null, "b", "a");
            })
            .TargetFromLive(s =>
            {
                s["tw"].UniqueConstraints.Clear();
                s["tw"].Columns.RemoveAll(c => c.Name == "a");
            })
            .Select(items =>
            {
                SelectUniqueDropOf(items, ["a", "b"]);

                foreach (var item in items.Where(i => i.Kind == SchemaDiffKind.DropColumn))
                {
                    item.IsSelected = true;
                }
            })
            .Expect(e =>
                e.Warnings.Single("UniqueConstraintDroppedWithColumn(tw): * (b, a)")
                    .Rebuilds.Absent("tw uq *")
            )
            .OnRealDatabase(r =>
                r.Setup("INSERT INTO \"tw\" (\"id\", \"a\", \"b\") VALUES (1, 1, 2);")
                    .Expect(e =>
                    {
                        e.Before.Count("uq tw *", 2);
                        e.Outcome.Exact("committed");
                        e.After.Absent("uq tw *");
                        e.After.Absent("col tw.a *");
                    })
            )
            .Tagged(UnnamedUniqueTwinTag());

        yield return Row(
                "realdb-uq-unnamed-twin-same-order-is-imported-as-one-sqlite",
                "[Integration] SQLite: 同じ列の並びの名前の無い一意制約 2 つは SQLite が 1 つの索引にまとめ、取り込むと 1 つで、その削除を選ぶと消える",
                DialectNames.Sqlite
            )
            .TargetFromLive(s => s["tw"].UniqueConstraints.Clear())
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(
                        "CREATE TABLE \"tw\" (\"id\" INTEGER NOT NULL, \"a\" INTEGER NULL, \"b\" INTEGER NULL, "
                            + "CONSTRAINT \"PK_tw\" PRIMARY KEY (\"id\"), UNIQUE (\"a\", \"b\"), UNIQUE (\"a\", \"b\"));"
                            + "INSERT INTO \"tw\" (\"id\", \"a\", \"b\") VALUES (1, 1, 2);"
                    )
                    .Expect(e =>
                    {
                        e.Before.Count("uq tw *", 1);
                        e.Diff.Count("DropUniqueConstraint *", 1);
                        e.Outcome.Exact("committed");
                        e.After.Absent("uq tw *");
                    })
            )
            .Tagged(UnnamedUniqueTwinTag());
    }

    /// <summary>一意制約の削除のうち、構成列の並びが <paramref name="columns"/> の 1 つだけを選ぶ</summary>
    private static void SelectUniqueDropOf(IReadOnlyList<SchemaDiffItem> items, string[] columns)
    {
        foreach (var item in items)
        {
            item.IsSelected =
                item.Kind == SchemaDiffKind.DropUniqueConstraint
                && item.UniqueConstraintColumns.SequenceEqual(
                    columns,
                    System.StringComparer.OrdinalIgnoreCase
                );
        }
    }

    /// <summary>名前の無い一意制約の双子の行の札（SQLite だけ）</summary>
    private static RowTag UnnamedUniqueTwinTag()
    {
        const string why =
            "名前の無い一意制約は SQLite の取込だけが作る（ほかの方言の取込は制約名を持ち帰る＝src/QuickER.Model/CLAUDE.md「一意制約」）";

        return RowTag
            .Ledger("m4-pa1")
            .Except(DialectNames.SqlServer, why)
            .Except(DialectNames.PostgreSql, why)
            .Except(DialectNames.MySql, why)
            .Except(DialectNames.Oracle, why);
    }

    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> ExplicitUniqueDropRows()
    {
        foreach (var shape in ExplicitUniqueDrops)
        {
            yield return Row(
                    $"plan-uq-explicit-drop-is-neither-duplicated-nor-readded-{shape.Shape}",
                    "一意制約: 明示 DROP したものは自動 DROP も再作成もしない（照合は名前と列集合）",
                    DialectNames.SqlServer
                )
                .Live(s =>
                {
                    s.Tbl("customer", ("id", "INT", true), ("code", "INT", false));

                    foreach (var name in shape.Live)
                    {
                        s.Unique("customer", name.Length == 0 ? null : name, "code");
                    }
                })
                .Items(_ =>
                    [
                        .. shape.Drops.Select(name =>
                            I.Unique(
                                SchemaDiffKind.DropUniqueConstraint,
                                "customer",
                                name.Length == 0 ? null : name,
                                ["code"]
                            )
                        ),
                        .. shape.Adds.Select(name =>
                            I.Unique(
                                SchemaDiffKind.AddUniqueConstraint,
                                "customer",
                                name.Length == 0 ? null : name,
                                ["code"]
                            )
                        ),
                        shape.DropColumn
                            ? new SchemaDiffItem
                            {
                                Kind = SchemaDiffKind.DropColumn,
                                TableName = "customer",
                                ColumnName = "code",
                                IsSelected = true,
                            }
                            : new SchemaDiffItem
                            {
                                Kind = SchemaDiffKind.AlterColumn,
                                TableName = "customer",
                                ColumnName = "code",
                                Column = S.Nullable("code", "BIGINT"),
                                IsSelected = true,
                            },
                    ]
                )
                // 計画が足した削除・付け直し（番号の付かない項目）は期待の名前だけ。明示的に外す項目はすべて削除のセクションに残る
                .Expect(e =>
                {
                    e.Items.Count(
                        "DropUniqueConstraint > DropUniqueConstraint *",
                        shape.ImplicitDrops.Length
                    );
                    e.Items.Count(
                        "AddUniqueConstraint > AddUniqueConstraint *",
                        shape.ImplicitReAdds.Length
                    );

                    foreach (var name in shape.ImplicitDrops)
                    {
                        e.Items.Single(
                            $"DropUniqueConstraint > DropUniqueConstraint customer uq={name} *"
                        );
                    }

                    foreach (var name in shape.ImplicitReAdds)
                    {
                        e.Items.Single(
                            $"AddUniqueConstraint > AddUniqueConstraint customer uq={name} *"
                        );
                    }

                    for (var i = 0; i < shape.Drops.Length; i++)
                    {
                        e.Items.Single($"DropUniqueConstraint > #{i} DropUniqueConstraint *");
                    }
                });
        }
    }

    /// <summary>
    /// customer(id) ← orders(customer_id) に、customer の NULL 許容の列 code と一意制約（<paramref name="name"/> が null なら
    /// 一意制約は足さない）を足す
    /// </summary>
    private static void CustomerOrdersWithUnique(
        ExpectationSchema s,
        string? name,
        params string[] columns
    )
    {
        ExpectationScenarios.CustomerOrders(s);
        s["customer"].Columns.Add(S.Nullable("code", "INT"));

        if (name is not null)
        {
            s.Unique("customer", name, columns);
        }
    }
}
