using System.Collections.Generic;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// Include で読んだ親参照を持つ子をそのまま保存するシナリオ。名前付きクエリの Include で読むので 5 つの実装先で流れる
/// </summary>
/// <remarks>
/// 軸：保存の経路（グラフ保存・<c>UpdateAsync</c>・<c>InsertAsync</c>）× 行（読んだ行の更新・新しい行）× 外部キーと親参照
/// （一致・食い違い）。読んだ親の編集は書かず、親を挿入・追跡せず、外部キーは親参照の値で上書きされない（保存先は外部キーの値）。
/// 保存の後の呼び出し側の親参照（列・RowState・逆向きの子の一覧の数）も実装先どうしで比べる。
/// </remarks>
public static partial class BackendParityScenarios
{
    private static IEnumerable<ParityScenario> IncludedParentSaveScenarios()
    {
        foreach (var path in new[] { "save", "update-async" })
        {
            foreach (var differs in new[] { false, true })
            {
                var name =
                    $"included-parent-{path}-loaded-row{(differs ? "-foreign-key-differs" : "")}";
                var customer = differs ? 2 : 1;

                yield return new(
                    name,
                    Basic,
                    [
                        new LoadIncludedOrderOp(S, 10),
                        new EditIncludedParentOp(S, "orders/10", "changed"),
                        new EditMemoOp(S, 10, "edited"),
                        .. differs ? new ParityOp[] { new RetargetOrderOp(S, 2) } : [],
                        path == "save" ? new SaveOp(S) : new UpdateOrderOp(S),
                        ParityExpect.Outcome(
                            $"{name}-saved",
                            path == "save" ? "rows=1" : "updated=True"
                        ),
                        ParityExpect.StateKeys($"{name}-no-row-added", BasicKeys),
                        ParityExpect.StateRow(
                            $"{name}-parent-not-written",
                            "customers/1",
                            "note='vip'"
                        ),
                        ParityExpect.StateRow(
                            $"{name}-foreign-key-kept",
                            "orders/10",
                            $"customer={customer}",
                            "memo='edited'"
                        ),
                        new IncludedParentOp(S),
                        ParityExpect.Outcome(
                            $"{name}-caller-parent-kept",
                            $"fk={customer} state={(path == "save" ? "Unchanged" : "Updated")} parent=[customers/1 name=Alice note='changed' code='K1' referrer=null state=Updated back=0]"
                        ),
                    ]
                );
            }
        }

        foreach (var path in new[] { "save", "insert-async" })
        {
            foreach (var differs in new[] { false, true })
            {
                var name =
                    $"included-parent-{path}-new-row{(differs ? "-foreign-key-differs" : "")}";
                var customer = differs ? 2 : 1;

                yield return new(
                    name,
                    Basic,
                    [
                        new LoadIncludedOrderOp("P", 10),
                        new NewOrderWithIncludedParentOp(
                            S,
                            new OrderRow(20, customer, 5m, "new"),
                            "P"
                        ),
                        path == "save" ? new SaveOp(S) : new InsertOrderRootOp(S),
                        ParityExpect.Outcome(
                            $"{name}-saved",
                            path == "save" ? "rows=1" : "inserted"
                        ),
                        ParityExpect.StateKeys($"{name}-only-child-added", NewRowKeys),
                        ParityExpect.StateRow(
                            $"{name}-parent-not-written",
                            "customers/1",
                            "note='vip'"
                        ),
                        ParityExpect.StateRow(
                            $"{name}-foreign-key-kept",
                            "orders/20",
                            $"customer={customer}"
                        ),
                        new IncludedParentOp(S),
                        ParityExpect.Outcome(
                            $"{name}-caller-parent-kept",
                            $"fk={customer} state={(path == "save" ? "Unchanged" : "Added")} parent=[customers/1 name=Alice note='vip' code='K1' referrer=null state=Unchanged back=0]"
                        ),
                        new IncludedParentOp("P"),
                        ParityExpect.Outcome(
                            $"{name}-loaded-parent-kept",
                            "fk=1 state=Unchanged parent=[customers/1 name=Alice note='vip' code='K1' referrer=null state=Unchanged back=0]"
                        ),
                    ]
                );
            }
        }
    }

    /// <summary>種まきの後に注文 20 を足した保存先の行のキー（シナリオの一覧より先に初期化されるようにプロパティにする）</summary>
    private static string[] NewRowKeys =>
        [
            "customers/1",
            "customers/2",
            "orders/10",
            "orders/11",
            "orders/12",
            "orders/20",
            "order_lines/100",
            "order_lines/101",
            "order_lines/102",
        ];
}
