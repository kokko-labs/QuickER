using System.Collections.Generic;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 集約をまとめて読む印（IncludeGraph）を持つ名前付きクエリのシナリオ。リモート面の名前付きクエリで組むので 5 つの実装先
/// （直結の 3 つとリモートの 2 つ）で流れる
/// </summary>
/// <remarks>
/// <para>
/// 形：単一（該当なし＝null・子の無い根）・一覧（条件と並び順）・印と同じナビゲーションの Include（集約の節へ合流）・グラフ保存の
/// 外の子の Include（印だけでは読まない）・根の親参照の Include と集約の子・孫・除外 blob を持つ子（実装先ごとの期待）。
/// </para>
/// <para>
/// どの形も、集約は注文 → 明細の 2 段と連絡先の一覧 5 本を読み、自己参照の紹介の一覧は読まない。読んだ子・孫の親参照と、
/// 読んだ根の親の子の一覧は空のまま（EF Core の fix-up が埋めた分は実行器が木の外として戻す）。
/// </para>
/// </remarks>
public static partial class BackendParityScenarios
{
    private const string GraphCarol = "customers/3 name=Carol note=null code='K3' referrer=1";

    /// <summary>Basic の種に、紹介した顧客・5 本の外部キーの連絡先・メモを足した種</summary>
    private static IReadOnlyList<ParityOp> GraphSeeds =>
        [
            .. Basic,
            new SeedOp(new CustomerRow(3, "Carol", Referrer: 1)),
            new SeedOp(new ContactRow(1, "a", 1, Watcher: 2, Backup: 1)),
            new SeedOp(new ContactRow(2, "b", 2, Watcher: 1, Fallback: 1, CustomerCode: "K1")),
            new SeedOp(new ContactRow(3, "c", 1)),
            new SeedOp(new CustomerNoteRow(500, 1, "a", Attachment: [0xA1])),
            new SeedOp(new CustomerNoteRow(502, 2, "c")),
        ];

    /// <summary>顧客 1 の集約（注文 10・11 と明細、連絡先の一覧 5 本。紹介した顧客 3 は読まない）</summary>
    private static string AliceGraph(string orderBlobs10 = "", string orderBlobs11 = "") =>
        $"{NamedAlice} "
        + "orders=["
        + $"(orders/10 customer=1 amount=100 memo='first' at=null paid=False{orderBlobs10} lines=[100(up=none),101(up=none)] up=none),"
        + $"(orders/11 customer=1 amount=50 memo=null at=null paid=False{orderBlobs11} lines=[] up=none)] "
        + "owner=[1(up=none),3(up=none)] watcher=[2(up=none)] backup=[1(up=none)] fallback=[2(up=none)] "
        + "code=[2(up=none)] referrals=[]";

    /// <summary>顧客 2 の集約（注文 12 と明細 102、連絡先 2 の owner と連絡先 1 の watcher）</summary>
    private const string BobGraph =
        $"{NamedBob} "
        + "orders=[(orders/12 customer=2 amount=30 memo=null at=null paid=False lines=[102(up=none)] up=none)] "
        + "owner=[2(up=none)] watcher=[1(up=none)] backup=[] fallback=[] code=[] referrals=[]";

    /// <summary>顧客 3 の集約（何も持たない）</summary>
    private const string CarolGraph =
        $"{GraphCarol} orders=[] owner=[] watcher=[] backup=[] fallback=[] code=[] referrals=[]";

    private static IEnumerable<ParityScenario> NamedQueryIncludeGraphScenarios()
    {
        // 単一：集約の子・孫と連絡先の一覧 5 本を読み、紹介の一覧は読まない。子の無い根・該当なし
        yield return new(
            "named-query-include-graph-single",
            GraphSeeds,
            [
                new NamedQueryIncludeGraphOp(ParityNamedIncludeGraph.CustomerWithGraph, 1),
                ParityExpect.Outcome("named-include-graph-single-aggregate", AliceGraph()),
                new NamedQueryIncludeGraphOp(ParityNamedIncludeGraph.CustomerWithGraph, 3),
                ParityExpect.Outcome("named-include-graph-single-empty-aggregate", CarolGraph),
                new NamedQueryIncludeGraphOp(ParityNamedIncludeGraph.CustomerWithGraph, 99),
                ParityExpect.Outcome("named-include-graph-single-missing", "null"),
            ]
        );

        // 一覧：条件と並び順。注文の Include は集約の節へ合流し（二重に読まない）、メモの Include はグラフ保存の外の子を読む
        yield return new(
            "named-query-include-graph-list-merges-includes",
            GraphSeeds,
            [
                new NamedQueryIncludeGraphOp(ParityNamedIncludeGraph.CustomersWithGraphAndNotes, 1),
                ParityExpect.Outcome(
                    "named-include-graph-list",
                    "rows=["
                        + $"{AliceGraph()} notes=[500(up=none)] | "
                        + $"{BobGraph} notes=[502(up=none)] | "
                        + $"{CarolGraph} notes=[]]"
                ),
                new NamedQueryIncludeGraphOp(ParityNamedIncludeGraph.CustomersWithGraphAndNotes, 3),
                ParityExpect.Outcome(
                    "named-include-graph-list-condition",
                    $"rows=[{CarolGraph} notes=[]]"
                ),
                new NamedQueryIncludeGraphOp(ParityNamedIncludeGraph.CustomersWithGraphAndNotes, 4),
                ParityExpect.Outcome("named-include-graph-list-no-rows", "rows=[]"),
            ]
        );

        // 根の親参照の Include と集約：注文の明細（集約）と顧客（親参照）を読み、顧客の子の一覧は空のまま
        yield return new(
            "named-query-include-graph-single-with-parent",
            GraphSeeds,
            [
                new NamedQueryIncludeGraphOp(ParityNamedIncludeGraph.OrderWithGraphAndCustomer, 10),
                ParityExpect.Outcome(
                    "named-include-graph-parent-and-children",
                    "orders/10 customer=1 amount=100 memo='first' at=null paid=False "
                        + $"lines=[100(up=none),101(up=none)] parent=[{NamedAlice} back=0]"
                ),
                new NamedQueryIncludeGraphOp(ParityNamedIncludeGraph.OrderWithGraphAndCustomer, 11),
                ParityExpect.Outcome(
                    "named-include-graph-parent-without-children",
                    $"orders/11 customer=1 amount=50 memo=null at=null paid=False lines=[] parent=[{NamedAlice} back=0]"
                ),
                new NamedQueryIncludeGraphOp(ParityNamedIncludeGraph.OrderWithGraphAndCustomer, 99),
                ParityExpect.Outcome("named-include-graph-parent-missing", "null"),
            ]
        );

        // 集約の子の除外 blob：QuickER 版とインメモリは読まず、リモートは取り除いて運ぶ（どれも null）。EF Core は読む
        // （docs/code-generation-columns.md「Excluding unbounded binary columns (ExcludeUnboundedBinaryColumns)」の
        // 「Not applied in EF Core mode」の項の既知の違い）ので、実装先ごとの期待で表明する
        yield return new(
            "named-query-include-graph-excluded-blob-of-child",
            GraphSeeds,
            [
                new NamedQueryIncludeGraphOp(
                    ParityNamedIncludeGraph.CustomerWithGraph,
                    1,
                    IncludeBlobs: true
                ),
                ParityExpect.OutcomeByKind(
                    "named-include-graph-child-blob",
                    AliceGraph(" payload=null thumb=null", " payload=null thumb=null"),
                    efCore: AliceGraph(" payload=0102 thumb=0A", " payload=null thumb=EE")
                ),
            ],
            CompareWithBaseline: false
        );
    }
}
