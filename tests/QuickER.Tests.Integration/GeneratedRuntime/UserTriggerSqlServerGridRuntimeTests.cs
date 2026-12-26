using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedConcurrencyFixture;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// SQL Server の保存の途中で、トリガーか After フックの SQL が行を書く形と、保存を外のトランザクションで囲む形を総当たりで検証するテストクラス
/// </summary>
/// <remarks>
/// <para>
/// 期待は、書き手の無い DB で同じ手を流した答え（受け付けるか・件数・行の状態・続けた保存）と同じこと。
/// 手で書く期待は、書き手の効き目（書き換えた値・消えた行）と、消えた行を続けて保存したときの答えだけ。
/// </para>
/// <para>
/// 外のトランザクションの期待は、確定なら囲まない保存と同じ、巻き戻しなら、もう一度保存すると囲まずに 1 回保存したのと同じ行が残ること。
/// </para>
/// </remarks>
[Collection(SqlServerContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(RuntimeFeatures.UserTrigger, RuntimeTarget.AdoSqlServer)]
[RuntimeCell(RuntimeFeatures.UserTrigger, RuntimeTarget.EfCoreSqlServer)]
[RuntimeCell(
    RuntimeFeatures.UserTrigger,
    RuntimeTarget.Remote,
    Server = RuntimeTarget.AdoSqlServer
)]
[RuntimeCell(
    RuntimeFeatures.UserTrigger,
    RuntimeTarget.Remote,
    Server = RuntimeTarget.EfCoreSqlServer
)]
public sealed class UserTriggerSqlServerGridRuntimeTests(
    SqlServerContainerFixture fixture,
    ITestOutputHelper output
) : IAsyncLifetime
{
    private static readonly KnownCaseLedger WriteLedger = new(
        nameof(Save_AnswersAsIfNothingElseWrote),
        UserTriggerSqlServerGridCauses.Writes
    );

    private static readonly KnownCaseLedger OuterLedger = new(
        nameof(Save_CanBeRepeatedAfterOuterRollback),
        UserTriggerSqlServerGridCauses.OuterTransactions
    );

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>実装先と書き手の組</summary>
    public static TheoryData<TriggerGridBackend, TriggerGridWriter> Writers()
    {
        var data = new TheoryData<TriggerGridBackend, TriggerGridWriter>();

        foreach (var backend in Enum.GetValues<TriggerGridBackend>())
        {
            foreach (var writer in Enum.GetValues<TriggerGridWriter>())
            {
                data.Add(backend, writer);
            }
        }

        return data;
    }

    [Theory(
        DisplayName = "[SQL Server の保存] 保存の途中でトリガーか After フックが行を書いても、書き手の無い保存と同じ答えを返し、続けて保存できる"
    )]
    [MemberData(nameof(Writers))]
    public async Task Save_AnswersAsIfNothingElseWrote(
        TriggerGridBackend backend,
        TriggerGridWriter writer
    )
    {
        var clock = Stopwatch.StartNew();
        await using var world = await TriggerGridWorld.CreateAsync(
            fixture,
            backend,
            withHook: writer == TriggerGridWriter.AfterHook,
            Ct
        );
        var problems = new List<string>();
        var cases = TriggerGridCase
            .For(backend)
            .Where(gridCase => gridCase.Writer == writer)
            .ToList();

        foreach (var gridCase in cases)
        {
            var baseline = await world.RunAsync(gridCase, writes: false);
            AssertAccepted(gridCase.Id, baseline.First);

            // 親を子ごと消した後の 2 回目は、実装先で答えが違う（行の無い削除）
            if (gridCase.Target != TriggerGridTarget.ParentRemoved)
            {
                AssertAccepted(gridCase.Id, baseline.Second ?? "");
            }

            var actual = await world.RunAsync(gridCase, writes: true);
            var expected = Expected(backend, gridCase, baseline);
            WriteLedger.Run(
                TriggerGridCase.LedgerId(backend, gridCase),
                () => Assert.True(expected == actual, $"期待 {expected}\n  実際 {actual}"),
                problems
            );
        }

        output.WriteLine($"{cases.Count} 組・{clock.Elapsed.TotalSeconds:F1} 秒");
        KnownCaseLedger.ThrowIfAny(problems);
    }

    /// <summary>基準にする保存が断られていないことを確かめる（基準と相手が同じに壊れると、比べても違いが出ない）</summary>
    private static void AssertAccepted(string caseId, string answer) =>
        Assert.False(
            answer.StartsWith("throws", StringComparison.Ordinal) || answer == "False",
            $"{caseId} の基準の保存が断られた: {answer}"
        );

    /// <summary>書き手の無い答えから組み立てる期待</summary>
    /// <remarks>
    /// 保存が書き終えた行を After フックの SQL が書くと、同じインスタンスの次の保存は競合になる（読み直してから保存する決まり）。
    /// </remarks>
    private static TriggerGridRun Expected(
        TriggerGridBackend backend,
        TriggerGridCase gridCase,
        TriggerGridRun baseline
    )
    {
        var expected = ExpectedWithoutStaleRow(gridCase, baseline);
        return
            gridCase.Writer == TriggerGridWriter.AfterHook && HookWritesSavedRow(backend, gridCase)
            ? expected with
            {
                Second = $"throws {nameof(SaveConflictException)} {SaveConflictReason.Modified}",
                StoredAfterSecond = expected.Stored,
            }
            : expected;
    }

    /// <summary>After フックの SQL が、版を持つ、保存が書き終えて残す行を書くか</summary>
    private static bool HookWritesSavedRow(TriggerGridBackend backend, TriggerGridCase gridCase) =>
        gridCase.Versioned
        && gridCase.Target switch
        {
            TriggerGridTarget.OwnRewrite or TriggerGridTarget.ParentUpdated => true,
            // QuickER 版は行ごとに After を呼ぶので、挿入と更新の後ろの兄弟はまだ書いていない。EF Core 版は全部を書いてから呼ぶ
            TriggerGridTarget.SiblingUpdated => gridCase.Statement == SaveOperation.Delete
                || backend is TriggerGridBackend.EfCore or TriggerGridBackend.RemoteEfCore,
            _ => false,
        };

    /// <summary>手元の版の古さを数えない期待</summary>
    private static TriggerGridRun ExpectedWithoutStaleRow(
        TriggerGridCase gridCase,
        TriggerGridRun baseline
    )
    {
        if (!gridCase.IsOwn)
        {
            return baseline;
        }

        var row = gridCase.Versioned ? "n10@1=" : "p10=";

        if (gridCase.Target == TriggerGridTarget.OwnRewrite)
        {
            return baseline with
            {
                Stored = baseline.Stored.Replace(
                    row + "first",
                    row + "written",
                    StringComparison.Ordinal
                ),
            };
        }

        // 書いた行はもう無い。書き込みは成功したまま、続けた保存だけが行の無いことに気づく
        var gone = baseline.Stored.Replace(row + "first", "", StringComparison.Ordinal).Trim();
        return baseline.Second is null || gridCase.Upsert
            ? baseline with
            {
                Stored = gone,
            }
            : baseline with
            {
                Stored = gone,
                Second =
                    gridCase.Entry == TriggerGridEntry.Direct
                        ? "False"
                        : $"throws {nameof(SaveConflictException)} {SaveConflictReason.NotFound}",
                StoredAfterSecond = gone,
            };
    }

    /// <summary>外のトランザクションに加わる実装先と、フックの有無の組</summary>
    public static TheoryData<TriggerGridBackend, bool> Enlisting() =>
        new()
        {
            { TriggerGridBackend.Ado, false },
            { TriggerGridBackend.Ado, true },
            { TriggerGridBackend.EfCore, false },
            { TriggerGridBackend.EfCore, true },
        };

    [Theory(
        DisplayName = "[SQL Server の保存] 外のトランザクションが巻き戻した書き込みは、同じエンティティのままもう一度流せる"
    )]
    [MemberData(nameof(Enlisting))]
    public async Task Save_CanBeRepeatedAfterOuterRollback(
        TriggerGridBackend backend,
        bool withHook
    )
    {
        var clock = Stopwatch.StartNew();
        await using var world = await TriggerGridWorld.CreateAsync(fixture, backend, withHook, Ct);
        var problems = new List<string>();

        foreach (var outerCase in OuterTransactionCase.All)
        {
            var baseline = await world.RunOuterAsync(outerCase.Operation, OuterTransaction.None);
            AssertAccepted(outerCase.Id, baseline.First);
            var actual = await world.RunOuterAsync(outerCase.Operation, outerCase.Outer);
            var expected =
                outerCase.Outer == OuterTransaction.Completed
                    ? baseline
                    : new OuterTransactionRun(
                        baseline.First,
                        "g1=stored g2=stored n10@1=stored p10=",
                        baseline.First,
                        baseline.Stored
                    );
            OuterLedger.Run(
                OuterTransactionCase.LedgerId(backend, withHook, outerCase),
                () => Assert.True(expected == actual, $"期待 {expected}\n  実際 {actual}"),
                problems
            );
        }

        output.WriteLine(
            $"{OuterTransactionCase.All.Count} 組・{clock.Elapsed.TotalSeconds:F1} 秒"
        );
        KnownCaseLedger.ThrowIfAny(problems);
    }
}
