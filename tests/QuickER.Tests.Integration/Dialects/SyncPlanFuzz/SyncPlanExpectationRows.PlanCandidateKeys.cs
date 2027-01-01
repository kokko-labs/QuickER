using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;
using I = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationItems;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using X = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.RealCrossDialectScenarios;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 計画の段の期待の行（候補キーの証明：DDL が暗黙コミットされる方言は、参照先が同期後の主キーか一意制約だと証明できない外部キーを、
/// 外部キーの追加の最後へ回す）
/// </summary>
internal static partial class SyncPlanExpectationRows
{
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> PlanCandidateKeyRows() =>
        [
            .. CandidateKeyShapes.Select(CandidateKeyOrderRow),
            Row(
                    "plan-candidate-key-referenced-column-set-change-still-runs-where-ddl-commits",
                    "候補キー: 参照する列の集合が新しい主キーと違う付け直しも、MySQL の計画に入れる",
                    DialectNames.MySql
                )
                .Live(s => ExpectationScenarios.PairReference(s))
                // 主キー (a, b) を (a) へ縮める
                .Items(w =>
                {
                    var shrunk = w.Live["pair"].Clone(preserveId: true);
                    shrunk.Columns[1].IsPrimaryKey = false;
                    return [I.AlterPk("pair", shrunk)];
                })
                // 取り込んでいない索引で通る構成があるため止めない。付け直しは live の並びのまま
                .Expect(e =>
                    AddedForeignKeyPairs(
                        e.Sections.Contains("AlterPrimaryKey*: *")
                            .Detached.Exact("Readded(ref): FK_ref", "Changed(pair): PRIMARY KEY"),
                        "FK_ref",
                        "a>ra,b>rb"
                    )
                ),
        ];

    /// <summary>候補キーの証明の形（外部キー fk_new が参照する表 co_p のキーの、同期の前と後）</summary>
    /// <param name="Id">行の Id の部分</param>
    /// <param name="Description">行の説明の部分</param>
    /// <param name="Referenced">fk_new が参照する列</param>
    /// <param name="Proven">同期後の主キーか一意制約が、参照する列と列の集合で一致するか</param>
    private sealed record CandidateKeyShape(
        string Id,
        string Description,
        string[] Referenced,
        bool Proven
    )
    {
        /// <summary>DB の主キー</summary>
        public string[] LiveKey { get; init; } = ["id"];

        /// <summary>図の主キー</summary>
        public string[] TargetKey { get; init; } = ["id"];

        /// <summary>DB の一意制約の列（名前は並びの番号で付ける）</summary>
        public string[][] LiveUniques { get; init; } = [];

        /// <summary>図に残す一意制約の番号（<see cref="LiveUniques"/> の並び）</summary>
        public int[] KeptUniques { get; init; } = [];

        /// <summary>図が足す一意制約の列</summary>
        public string[]? AddedUnique { get; init; }

        /// <summary>図が足す一意制約を選ばないか</summary>
        public bool SkipsAddedUnique { get; init; }

        /// <summary>fk_new が DB に在り、主キーの変更が外して付け直すか（偽なら図が足す）</summary>
        public bool Readded { get; init; }

        /// <summary>参照先の表 co_p も同じ同期で作るか</summary>
        public bool CreatesParent { get; init; }
    }

    /// <summary>候補キーの証明の形の一覧</summary>
    /// <remarks>表は静的な初期化で行を組むときに読むので、ファイルをまたぐ静的なフィールドの初期化の順に依らないプロパティにする。</remarks>
    private static CandidateKeyShape[] CandidateKeyShapes =>
        [
            new("added-to-plain-column", "主キーでも一意でもない列への追加", ["code"], false),
            new("added-to-primary-key", "主キーへの追加", ["id"], true),
            new("added-to-unique", "DB の一意制約への追加", ["code"], true)
            {
                LiveUniques =
                [
                    ["code"],
                ],
                KeptUniques = [0],
            },
            new(
                "added-to-unique-added-in-same-sync",
                "同じ同期で足す一意制約への追加",
                ["code"],
                true
            )
            {
                AddedUnique = ["code"],
            },
            new(
                "added-under-wider-unique",
                "もっと広い一意制約だけがある列への追加",
                ["code"],
                false
            )
            {
                LiveUniques =
                [
                    ["code", "kind"],
                ],
                KeptUniques = [0],
            },
            new(
                "added-over-narrower-unique",
                "一部の列だけが一意な列の組への追加",
                ["code", "kind"],
                false
            )
            {
                LiveUniques =
                [
                    ["code"],
                ],
                KeptUniques = [0],
            },
            new(
                "added-to-composite-unique-in-other-order",
                "列の並びだけが違う複合の一意制約への追加",
                ["code", "kind"],
                true
            )
            {
                LiveUniques =
                [
                    ["kind", "code"],
                ],
                KeptUniques = [0],
            },
            new(
                "added-to-twin-unique-one-dropped",
                "同じ列の一意制約 2 つの片方を外す列への追加",
                ["code"],
                true
            )
            {
                LiveUniques =
                [
                    ["code"],
                    ["code"],
                ],
                KeptUniques = [1],
            },
            new(
                "added-to-twin-unique-both-dropped",
                "同じ列の一意制約 2 つの両方を外す列への追加",
                ["code"],
                false
            )
            {
                LiveUniques =
                [
                    ["code"],
                    ["code"],
                ],
            },
            new("added-to-moved-primary-key", "主キーから外す列への追加", ["id"], false)
            {
                TargetKey = ["code"],
            },
            new("added-to-new-table-unique", "同じ同期で作る表の一意制約への追加", ["code"], true)
            {
                AddedUnique = ["code"],
                CreatesParent = true,
            },
            new(
                "added-to-new-table-plain-column",
                "同じ同期で作る表の、一意でない列への追加",
                ["code"],
                false
            )
            {
                CreatesParent = true,
            },
            new("readded-after-key-moved", "主キーを別の列へ移す表への付け直し", ["id"], false)
            {
                TargetKey = ["code"],
                Readded = true,
            },
            new(
                "readded-after-key-moved-with-unique",
                "主キーを別の列へ移し、一意制約が残る列への付け直し",
                ["id"],
                true
            )
            {
                TargetKey = ["code"],
                LiveUniques =
                [
                    ["id"],
                ],
                KeptUniques = [0],
                Readded = true,
            },
            new(
                "readded-after-key-moved-with-unique-dropped",
                "主キーを別の列へ移し、一意制約も外す列への付け直し",
                ["id"],
                false
            )
            {
                TargetKey = ["code"],
                LiveUniques =
                [
                    ["id"],
                ],
                Readded = true,
            },
            new(
                "readded-after-key-moved-with-unselected-unique",
                "主キーを別の列へ移し、一意制約の追加を選ばない列への付け直し",
                ["id"],
                false
            )
            {
                TargetKey = ["code"],
                AddedUnique = ["id"],
                SkipsAddedUnique = true,
                Readded = true,
            },
            new("readded-after-key-widened", "主キーへ列を足す表への付け直し", ["id"], false)
            {
                TargetKey = ["id", "code"],
                Readded = true,
            },
            new(
                "readded-after-composite-key-widened",
                "複合の主キーへ列を足す表への付け直し",
                ["id", "code"],
                false
            )
            {
                LiveKey = ["id", "code"],
                TargetKey = ["id", "code", "kind"],
                Readded = true,
            },
            new(
                "readded-after-composite-key-widened-with-unique",
                "複合の主キーへ列を足し、同じ組の一意制約が残る表への付け直し",
                ["id", "code"],
                true
            )
            {
                LiveKey = ["id", "code"],
                TargetKey = ["id", "code", "kind"],
                LiveUniques =
                [
                    ["id", "code"],
                ],
                KeptUniques = [0],
                Readded = true,
            },
        ];

    /// <summary>
    /// 候補キーの証明の形 1 つの行：証明できない外部キー fk_new は、暗黙コミットの方言で、後ろに選んだ新しい外部キー fk_proven より後ろへ回る
    /// （断られても、ほかの外部キーは付いている）。証明できれば前のまま。巻き戻る方言は証明を見ず、選んだ追加・付け直しの順に流す
    /// </summary>
    private static ScenarioRow<SyncPlanExpectationInput> CandidateKeyOrderRow(
        CandidateKeyShape shape
    )
    {
        const string UnderTestFirst = "AddForeignKey: *fk=fk_new*; *fk=fk_proven*";
        const string UnderTestLast = "AddForeignKey: *fk=fk_proven*; *fk=fk_new*";

        return Row(
                $"plan-candidate-key-{shape.Id}-{(shape.Proven ? "keeps-order" : "goes-last-where-ddl-commits")}",
                $"候補キー: {shape.Description}は、{(shape.Proven ? "参照先のキーを証明できるので後ろへ回さない" : "参照先のキーを証明できないので、暗黙コミットの方言では最後に流す")}",
                [.. AllDialects.Where(d => d != DialectNames.Sqlite)]
            )
            .LiveWith(w =>
                CandidateKeySchema(w.Live, X.IntType(w.Capability), shape, changed: false)
            )
            .TargetWith(w =>
                CandidateKeySchema(w.Target, X.IntType(w.Capability), shape, changed: true)
            )
            .Select(items =>
            {
                foreach (var item in items)
                {
                    item.IsSelected =
                        !shape.SkipsAddedUnique || item.Kind != SchemaDiffKind.AddUniqueConstraint;
                }
            })
            .Expect(e =>
            {
                foreach (var dialect in AllDialects.Where(d => d != DialectNames.Sqlite))
                {
                    // 暗黙コミットの方言は証明できないものを最後へ回し、巻き戻る方言は付け直しを選んだ追加の後ろに置く
                    var last = dialect is DialectNames.MySql or DialectNames.Oracle
                        ? !shape.Proven
                        : shape.Readded;
                    e.For(
                        dialect,
                        x =>
                            x.Sections.Count("AddForeignKey: *", 1)
                                .Sections.Single(last ? UnderTestLast : UnderTestFirst)
                    );
                }
            })
            .Tagged(
                RowTag.Ledger(KeyFactsItem).Except(DialectNames.Sqlite, AddsForeignKeyByRebuild)
            );
    }

    /// <summary>外部キーを足す文の並びを見る行から、SQLite を外す理由</summary>
    private const string AddsForeignKeyByRebuild =
        "外部キーの追加は子の表の作り直しに畳むので、外部キーを足す文の並びが無い";

    /// <summary>参照先の表 co_p・co_q と子の表 co_c に、形のとおりのキーと外部キーを置く（<paramref name="changed"/> が真で変えた後）</summary>
    private static void CandidateKeySchema(S s, string type, CandidateKeyShape shape, bool changed)
    {
        s.Table("co_q", S.Pk("id", type));

        if (changed || !shape.CreatesParent)
        {
            var key = changed ? shape.TargetKey : shape.LiveKey;
            s.Table(
                "co_p",
                [
                    .. new[] { "id", "code", "kind" }.Select(c =>
                        key.Contains(c) ? S.Pk(c, type) : S.NotNull(c, type)
                    ),
                ]
            );

            for (var i = 0; i < shape.LiveUniques.Length; i++)
            {
                if (!changed || shape.KeptUniques.Contains(i))
                {
                    s.Unique("co_p", $"uq_co_{i}", shape.LiveUniques[i]);
                }
            }

            if (changed && shape.AddedUnique is { } added)
            {
                s.Unique("co_p", "uq_co_added", added);
            }
        }

        s.Table(
            "co_c",
            S.Pk("id", type),
            S.Nullable("r0", type),
            S.Nullable("r1", type),
            S.Nullable("q", type)
        );

        if (changed || shape.Readded)
        {
            s.Fk(
                "co_p",
                "co_c",
                "fk_new",
                [.. shape.Referenced.Select((column, i) => (column, $"r{i}"))]
            );
        }

        if (changed)
        {
            s.Fk("co_q", "co_c", "fk_proven", ("id", "q"));
        }
    }
}
