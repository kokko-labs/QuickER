using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 失敗した保存が、自動で入れた外部キーを未設定へ戻すこと（<c>failed-save-restores-keys-{原因}-{深さ}-{経路}</c>）：原因（主キーの重複・
/// 明細の Before の例外・明細の After の例外）× 深さ（新しい注文の下の明細・新しい顧客の下の注文と明細）× 保存の経路（単数・複数形の
/// SaveAsync）と、親の番号を変えてやり直す保存
/// </summary>
/// <remarks>
/// 新しい子の外部キーは、保存が親のキーから入れる。失敗した保存がその値を残すと、利用者が親の番号を変えてやり直したとき、子は前の番号を
/// 参照したままになる（その番号をほかの注文が使っていれば、子は黙って別の注文の下に保存される）。リモートのクライアントは、サーバーの
/// 写しに入るだけなので手元は元のまま。
/// </remarks>
public static partial class BackendParityScenarios
{
    /// <summary>失敗の原因の水準</summary>
    internal static IReadOnlyList<string> FailedSaveCauses =>
        ["duplicate-key", "before-throws", "after-throws"];

    /// <summary>外部キーを入れた深さの水準</summary>
    internal static IReadOnlyList<string> FailedSaveDepths => ["line", "order-and-line"];

    /// <summary>軸から組んだシナリオと、親の番号を変えてやり直すシナリオ</summary>
    private static IEnumerable<ParityScenario> FailedSaveKeyScenarios() =>
        [
            .. from cause in FailedSaveCauses
            from depth in FailedSaveDepths
            from path in HookAssignedKeyPaths
            select FailedSaveRestoresKeys(cause, depth, path),
            RetryWithAnotherKey(previousKeyTaken: true),
            RetryWithAnotherKey(previousKeyTaken: false),
        ];

    /// <summary>1 つの組のシナリオ：失敗した保存の後、子の外部キーは未設定（0）に戻っている</summary>
    private static ParityScenario FailedSaveRestoresKeys(string cause, string depth, string path)
    {
        var name = $"failed-save-restores-keys-{cause}-{depth}-{path}";
        var line = new LineRow(cause == "duplicate-key" ? 100 : 300, 0, "x", 1);
        var lineKey = $"order_lines/{line.Id}";
        var underCustomer = depth == "order-and-line";
        List<ParityOp> ops =
        [
            .. underCustomer
                ? new ParityOp[]
                {
                    new NewRootOp(S, new CustomerRow(50, "New"), RowState.Added),
                    new AddChildOp(S, "customers/50", new OrderRow(60, 0, 5m), RowState.Added),
                    new AddChildOp(S, "orders/60", line, RowState.Added),
                }
                :
                [
                    new NewRootOp(S, new OrderRow(60, 1, 5m), RowState.Added),
                    new AddChildOp(S, "orders/60", line, RowState.Added),
                ],
            path == "save" ? new SaveOp(S)
            : underCustomer ? new SaveManyCustomersOp([S])
            : new SaveManyOrdersOp([S]),
            ParityExpect.ThrowsAnything($"{name}-throws"),
            ParityExpect.SlotRow($"{name}-line", S, lineKey, "order=0"),
        ];

        if (underCustomer)
        {
            ops.Add(ParityExpect.SlotRow($"{name}-order", S, "orders/60", "customer=0"));
        }

        ops.Add(ParityExpect.NoStateRow($"{name}-rolled-back", "orders/60"));

        return new(
            name,
            Basic,
            ops,
            cause switch
            {
                "before-throws" => ThrowingHook(ParityHookBehavior.ThrowBefore),
                "after-throws" => ThrowingHook(ParityHookBehavior.ThrowAfter),
                _ => new ParityBackendOptions(WithHooks: false),
            }
        );

        ParityBackendOptions ThrowingHook(ParityHookBehavior behavior) =>
            new(HookRules: [new ParityHookRule($"Insert:{lineKey}", behavior)]);
    }

    /// <summary>
    /// 主キーの重複で失敗した後、番号を変えてやり直す：明細は新しい番号の注文の下に保存される（<paramref name="previousKeyTaken"/> が真なら前の
    /// 番号はほかの注文のもの、偽ならどの注文のものでもない）
    /// </summary>
    private static ParityScenario RetryWithAnotherKey(bool previousKeyTaken)
    {
        var name = $"failed-save-retried-with-another-key-{(previousKeyTaken ? "taken" : "free")}";
        var first = previousKeyTaken ? 10 : 60;

        return new(
            name,
            Basic,
            [
                new NewRootOp(S, new OrderRow(first, 1, 5m), RowState.Added),
                new AddChildOp(
                    S,
                    $"orders/{first}",
                    new LineRow(previousKeyTaken ? 300 : 100, 0, "x", 1),
                    RowState.Added
                ),
                new SaveOp(S),
                ParityExpect.ThrowsAnything($"{name}-first-throws"),
                new RekeyOp(S, $"orders/{first}", 61),
                .. previousKeyTaken
                    ? Enumerable.Empty<ParityOp>()
                    : [new RekeyOp(S, "order_lines/100", 300)],
                new SaveOp(S),
                ParityExpect.Outcome($"{name}-saves-both", "rows=2"),
                ParityExpect.StateRow($"{name}-line-follows", "order_lines/300", "order=61"),
                ParityExpect.UnchangedRowsMatchStore($"{name}-stored", S),
            ],
            new ParityBackendOptions(WithHooks: false)
        );
    }
}
