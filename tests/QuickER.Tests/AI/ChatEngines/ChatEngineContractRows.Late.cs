using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.AI.ChatEngines.ChatEngineCapability;

namespace QuickER.Tests.AI.ChatEngines;

internal static partial class ChatEngineContractRows
{
    /// <summary>途中の知らせと、遅れて届く前のターンの通知</summary>
    private static IEnumerable<ScenarioRow<ChatContractScenario>> Late() =>
        [
            Row(
                "late-retry-notice-keeps-turn-running",
                "つなぎ直している知らせが来てもターンは続き、知らせはステータスに出て、成功で 1 回だけ完了する",
                ChatToolHostKind.None,
                async c =>
                {
                    await c.Rig.PlayTurnAsync(
                        "やあ",
                        ChatTurnScript.Of(
                            new ChatTurnEnding.Success(),
                            new ChatStep.Delta("こん"),
                            new ChatStep.RetryNotice("reconnecting 1/5"),
                            new ChatStep.Delta("にちは")
                        ),
                        c.CancellationToken
                    );

                    c.Rig.Events.Log.Should()
                        .Equal(
                            ["delta:こん", "delta:にちは", "completed:ok"],
                            "つなぎ直しの知らせではターンが終わらない"
                        );
                    c.SingleCompletion(true, null);
                    c.Rig.Events.Statuses.Should()
                        .Contain(
                            status => status.Contains("reconnecting 1/5", StringComparison.Ordinal),
                            "つなぎ直しの知らせはステータスに出る"
                        );
                },
                ReportsRetry
            ),
            Row(
                "late-interrupt-after-retry-notice-reaches-backend",
                "つなぎ直している知らせの後の中断は、バックエンドへ 1 回届く",
                ChatToolHostKind.None,
                async c =>
                {
                    await c.Rig.PlayTurnAsync(
                        "やあ",
                        ChatTurnScript.Of(
                            new ChatTurnEnding.Open(),
                            new ChatStep.RetryNotice("reconnecting 1/5")
                        ),
                        c.CancellationToken
                    );
                    c.Rig.Events.Completions.Should()
                        .BeEmpty("つなぎ直しの知らせの後もターンは実行中");

                    await c.Rig.Engine.InterruptAsync(c.CancellationToken);

                    await c.EventuallyAsync(
                        () => c.Rig.InterruptsReceived >= 1,
                        "中断がバックエンドへ届く"
                    );
                    c.Rig.InterruptsReceived.Should().Be(1);
                },
                ReportsRetry
            ),
            Row(
                "late-previous-turn-end-does-not-end-next-turn",
                "失敗で終えてすぐ次を送った後に前のターンの終わりが届いても、次のターンは自分の終わりで 1 回だけ成功で終わる",
                ChatToolHostKind.None,
                async c =>
                {
                    await c.Rig.PlayTurnAsync(
                        "1 回目",
                        ChatTurnScript.Of(
                            new ChatTurnEnding.ReportedFailure("rate limited", EndArrivesLate: true)
                        ),
                        c.CancellationToken
                    );
                    c.SingleCompletion(false, c.Adapter.ExpectedReportedFailure("rate limited"));

                    await c.Rig.PlayTurnAsync(
                        "2 回目",
                        ChatTurnScript.Of(new ChatTurnEnding.Open()),
                        c.CancellationToken
                    );
                    c.Rig.RaiseLateTurnEnd();

                    c.Rig.Events.Log.Should()
                        .Equal(["completed:fail"], "前のターンの終わりで次のターンは終わらない");

                    c.Rig.RaiseOpenTurnEnd();

                    c.Rig.Events.Log.Should()
                        .Equal(
                            ["completed:fail", "completed:ok"],
                            "次のターンは自分の終わりで 1 回だけ終わる"
                        );
                },
                LateTurnSignals,
                ReportedFailure
            ),
            Row(
                "late-previous-turn-delta-stays-out-of-next-answer",
                "失敗で終えたターンの差分が次のターンの間に届いても、次の回答に混ざらない",
                ChatToolHostKind.None,
                async c =>
                {
                    await c.Rig.PlayTurnAsync(
                        "1 回目",
                        ChatTurnScript.Of(
                            new ChatTurnEnding.ReportedFailure(
                                "rate limited",
                                EndArrivesLate: true
                            ),
                            new ChatStep.Delta("前の回答")
                        ),
                        c.CancellationToken
                    );
                    await c.Rig.PlayTurnAsync(
                        "2 回目",
                        ChatTurnScript.Of(
                            new ChatTurnEnding.Open(),
                            new ChatStep.Delta("次の回答")
                        ),
                        c.CancellationToken
                    );
                    c.Rig.RaiseLateDelta("前の続き");
                    c.Rig.RaiseOpenTurnEnd();

                    c.Rig.Events.Log.Should()
                        .Equal(
                            ["delta:前の回答", "completed:fail", "delta:次の回答", "completed:ok"],
                            "前のターンの差分は次の回答に混ざらない"
                        );
                },
                LateTurnSignals,
                ReportedFailure
            ),
        ];
}
