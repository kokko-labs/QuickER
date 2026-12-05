using System.Collections.Generic;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 自己参照の表 <c>employees</c>（部下・指導の 1 対多 2 本と、一意な後継の 1 対 1）のシナリオ。リモート面で組むので 5 つの実装先
/// （直結の 3 つとリモートの 2 つ）で流れる
/// </summary>
/// <remarks>
/// <para>
/// 1 対 1 の主の側のナビゲーション <c>EmployeeBySuccessor</c>（前任＝自分を後継に指名した社員）を、名前付きクエリの Include で読み、
/// グラフ保存で付ける（既存の社員・新しい社員）・付け替える・外す。EF Core の Fluent 構成が自己参照の 1 対 1 の向きを取り違えると、
/// EF Core と RemoteEfCoreOnly だけが Include で逆の行を読み、グラフ保存で主の側の外部キーを書き換える。
/// </para>
/// <para>
/// 部下の 1 対多（<c>manager_id</c>）は同じクエリで一緒に読み、1 対 1 の構成を直しても 1 対多が変わらないことを同じ行で見る。
/// <c>mentor_id</c> は同じ表への 2 本目の 1 対多として図にだけ置く（種まきで値を持たせる）。
/// </para>
/// </remarks>
public static partial class BackendParityScenarios
{
    /// <summary>社員の種まき（4 は 1 を、5 は 2 を後継に指名している。6 は誰も指名していない）</summary>
    private static ParityOp[] EmployeeSeeds =>
        [
            new SeedOp(new EmployeeRow(1, "Boss")),
            new SeedOp(new EmployeeRow(2, "Ann", Manager: 1)),
            new SeedOp(new EmployeeRow(3, "Bob", Manager: 1, Mentor: 2)),
            new SeedOp(new EmployeeRow(4, "Cid", Successor: 1)),
            new SeedOp(new EmployeeRow(5, "Dee", Manager: 2, Successor: 2)),
            new SeedOp(new EmployeeRow(6, "Eve")),
        ];

    private const string Employee1 =
        "employees/1 name=Boss manager=null mentor=null successor=null";
    private const string Employee2 = "employees/2 name=Ann manager=1 mentor=null successor=null";
    private const string Employee3 = "employees/3 name=Bob manager=1 mentor=2 successor=null";
    private const string Employee4 = "employees/4 name=Cid manager=null mentor=null successor=1";
    private const string Employee5 = "employees/5 name=Dee manager=2 mentor=null successor=2";

    private static IEnumerable<ParityScenario> SelfReferenceScenarios()
    {
        // 名前付きクエリの Include：1 対多の子の一覧（部下）と 1 対 1 の子（前任）
        yield return new(
            "self-reference-include-children-and-one-to-one",
            EmployeeSeeds,
            [
                SelfReferenceOps.Include(1),
                ParityExpect.Outcome(
                    "self-reference-include",
                    "rows=["
                        + $"{Employee1} reports=[2,3] predecessor=4 | "
                        + $"{Employee2} reports=[5] predecessor=5 | "
                        + $"{Employee3} reports=[] predecessor=none | "
                        + $"{Employee4} reports=[] predecessor=none | "
                        + $"{Employee5} reports=[] predecessor=none | "
                        + "employees/6 name=Eve manager=null mentor=null successor=null reports=[] predecessor=none]"
                ),
            ]
        );

        // グラフ保存：既存の社員を付ける → 別の主へ付け替える → 新しい社員を付ける → 外す（主の行の列は変わらない）
        yield return new(
            "self-reference-one-to-one-graph-save",
            EmployeeSeeds,
            [
                SelfReferenceOps.Save(SelfReferenceSave.AttachExisting, principal: 3, dependent: 6),
                ParityExpect.StateRow("attach-existing-dependent", "employees/6", "successor=3"),
                ParityExpect.StateRow(
                    "attach-existing-principal-unchanged",
                    "employees/3",
                    "successor=null"
                ),
                SelfReferenceOps.Save(SelfReferenceSave.AttachExisting, principal: 4, dependent: 6),
                ParityExpect.StateRow("reattach-dependent", "employees/6", "successor=4"),
                ParityExpect.StateRow("reattach-principal-unchanged", "employees/4", "successor=1"),
                SelfReferenceOps.Save(SelfReferenceSave.AttachNew, principal: 6, dependent: 7),
                ParityExpect.StateRow("attach-new-dependent", "employees/7", "successor=6"),
                ParityExpect.StateRow(
                    "attach-new-principal-unchanged",
                    "employees/6",
                    "successor=4"
                ),
                SelfReferenceOps.Save(SelfReferenceSave.Detach, principal: 4, dependent: 6),
                ParityExpect.StateRow("detach-dependent", "employees/6", "successor=null"),
                SelfReferenceOps.Include(1),
                ParityExpect.Outcome(
                    "self-reference-include-after-saves",
                    "rows=["
                        + $"{Employee1} reports=[2,3] predecessor=4 | "
                        + $"{Employee2} reports=[5] predecessor=5 | "
                        + $"{Employee3} reports=[] predecessor=none | "
                        + $"{Employee4} reports=[] predecessor=none | "
                        + $"{Employee5} reports=[] predecessor=none | "
                        + "employees/6 name=Eve manager=null mentor=null successor=null reports=[] predecessor=7 | "
                        + "employees/7 name=E7 manager=null mentor=null successor=6 reports=[] predecessor=none]"
                ),
            ]
        );
    }
}
