using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Steps;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>文 1 つを流す行の結果</summary>
/// <param name="Answer">DB の答え（<see cref="SyncStatementRunner.Committed"/> か、エラーの 1 行目。答えを聞けなければ null）</param>
/// <param name="Failures">答えとは別の失敗（準備・後片付けの失敗と、実行器の例外）</param>
internal sealed record SyncStatementOutcome(string? Answer, IReadOnlyList<string> Failures);

/// <summary>文 1 つを流す行（<see cref="SyncStatementRows"/>）を実 DB で流す</summary>
internal static class SyncStatementRunner
{
    /// <summary>通った</summary>
    public const string Committed = "committed";

    /// <summary>行を流して、DB の答えと、答えとは別の失敗を返す</summary>
    /// <remarks>
    /// <para>
    /// 先に流す文までの失敗は、答えを持たない「準備の失敗」にする（断られたのが答えを聞く文だと言い切るため）。
    /// 後片付けは失敗の後でも全部流し、その失敗は元の失敗と並べて返す。
    /// </para>
    /// <para>
    /// 文は同期スクリプトへ変えて、同期の実行器と同じ接続の設定で流す。1 つの文が 2 本目から流す DDL も、同じスクリプトに入る。
    /// </para>
    /// </remarks>
    public static async Task<SyncStatementOutcome> RunAsync(
        SyncPlanFuzzDialect dialect,
        SyncStatementRow row,
        CancellationToken ct
    )
    {
        var world = row.World();
        var failures = new List<string>();
        string? answer = null;

        if (await Try("準備の失敗", () => PrepareAsync(dialect, world, ct)).ConfigureAwait(false))
        {
            await Try(
                    "実行器の例外",
                    async () => answer = await AnswerAsync(dialect, world, ct).ConfigureAwait(false)
                )
                .ConfigureAwait(false);
        }

        foreach (var teardown in world.Teardown)
        {
            await Try("後片付けの失敗", () => dialect.ExecuteRawAsync(teardown, ct))
                .ConfigureAwait(false);
        }

        foreach (var teardown in world.AdminTeardown)
        {
            await Try("後片付けの失敗", () => dialect.ExecuteAdminAsync(teardown, ct))
                .ConfigureAwait(false);
        }

        return new SyncStatementOutcome(answer, failures);

        async Task<bool> Try(string stage, Func<Task> action)
        {
            try
            {
                await action().ConfigureAwait(false);
                return true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failures.Add($"{stage} | {ex.Message}");
                return false;
            }
        }
    }

    /// <summary>DB の形を作り、先に流す文を流す</summary>
    private static async Task PrepareAsync(
        SyncPlanFuzzDialect dialect,
        StatementWorld world,
        CancellationToken ct
    )
    {
        await dialect.ResetAsync(ct).ConfigureAwait(false);

        foreach (var admin in world.Admin)
        {
            await dialect.ExecuteAdminAsync(admin, ct).ConfigureAwait(false);
        }

        if (world.Live.Entities.Count > 0)
        {
            var diagram = new ErDiagram { TargetDbms = dialect.Provider.Name };
            diagram.Entities.AddRange(world.Live.Entities);
            diagram.Relationships.AddRange(world.Live.Relationships);
            await dialect
                .ExecuteSetupAsync(dialect.Provider.DdlGenerator.Build(diagram), ct)
                .ConfigureAwait(false);
        }

        foreach (var (sql, asAdmin) in world.Raw)
        {
            await (
                asAdmin ? dialect.ExecuteAdminAsync(sql, ct) : dialect.ExecuteRawAsync(sql, ct)
            ).ConfigureAwait(false);
        }

        if (world.Before.Count > 0)
        {
            await (
                world.LooseBefore
                    ? dialect.ExecuteRawAsync(
                        $"SET SESSION sql_mode = '';\n{Script(dialect, world.Before)}",
                        ct
                    )
                    : dialect.ExecuteSetupAsync(Script(dialect, world.Before), ct)
            ).ConfigureAwait(false);
        }
    }

    /// <summary>答えを聞く文を流す</summary>
    private static async Task<string> AnswerAsync(
        SyncPlanFuzzDialect dialect,
        StatementWorld world,
        CancellationToken ct
    )
    {
        var result = await dialect
            .Provider.SyncExecutor.ExecuteAsync(dialect.Settings, Script(dialect, [world.Step]), ct)
            .ConfigureAwait(false);

        return result.Committed ? Committed : FirstLine(result.Error ?? "");
    }

    private static string Script(SyncPlanFuzzDialect dialect, IReadOnlyList<SyncStep> steps) =>
        dialect.Provider.SyncScriptBuilder.Build(new SyncPlan { Steps = steps });

    /// <summary>エラーの文の 1 行目</summary>
    private static string FirstLine(string error) => error.Split('\n')[0].Trim();
}

/// <summary>文 1 つを流す行を方言の実 DB で流し、<see cref="SyncPassingStatements.Measured"/> と照合する共通基底</summary>
public abstract class SyncStatementTestsBase(ITestOutputHelper output)
{
    /// <summary>派生クラスが受け持つ方言の軸の名前（値は <see cref="DialectNames"/>）</summary>
    public const string DialectAxis = "dialect";

    /// <summary>使えないときの理由（使えるなら null）</summary>
    protected abstract string? UnavailableReason { get; }

    /// <summary>方言の部品を作る（DB に触れないので、Docker なしで名前を読める）</summary>
    internal abstract SyncPlanFuzzDialect CreateDialect();

    [Fact(
        DisplayName = "[Integration] 文だけを流す行: 通ったか・どの番号で断られたかが、記録した答えとちょうど一致する"
    )]
    public async Task Rows_AreAnsweredAsMeasured()
    {
        Assert.SkipUnless(UnavailableReason is null, UnavailableReason ?? "");

        var ct = TestContext.Current.CancellationToken;
        var dialect = CreateDialect();
        var problems = new List<string>();

        foreach (var row in SyncStatementRows.All.Where(row => row.Dialect == dialect.Name))
        {
            var (answer, failures) = await SyncStatementRunner.RunAsync(dialect, row, ct);
            problems.AddRange(failures.Select(failure => $"{row.Id} | {failure}"));
            failures.ToList().ForEach(failure => output.WriteLine($"{row.Id} | {failure}"));

            if (answer is null)
            {
                continue;
            }

            output.WriteLine($"{row.Id} | {answer} | {row.Answer} {row.Reason}");

            if (
                !SyncPassingStatements.Measured.TryGetValue(row.Id, out var measured)
                || !SyncPassingStatements.Matches(answer, measured)
            )
            {
                problems.Add($"{row.Id} | {answer}（記録 {measured ?? "なし"}）");
            }

            if (
                row.Accepted is { } accepted
                && accepted != (answer == SyncStatementRunner.Committed)
            )
            {
                problems.Add($"{row.Id} | {answer}（見込みは{(accepted ? "通る" : "断られる")}）");
            }
        }

        problems.Should().BeEmpty();
    }

    [Fact(
        DisplayName = "[Integration] 同期の消失の行列: 組を実 DB で同期すると、規則が「知らされずに失われる」とした組だけで、流す前の知らせに無い制約が無くなる"
    )]
    public async Task Replays_LoseExactlyWhatTheRuleReports()
    {
        Assert.SkipUnless(UnavailableReason is null, UnavailableReason ?? "");

        var ct = TestContext.Current.CancellationToken;
        var dialect = CreateDialect();
        var problems = new List<string>();

        foreach (var c in SyncLossReplay.Cases(dialect.Name))
        {
            var result = await SyncLossReplay.RunAsync(dialect, c, ct);
            var line =
                $"{c.Id} | {result.Answer} | {(result.Lost ? "lost" : "kept")} | rule {(result.Unnamed ? "L1" : "-")} | {(result.Noticed ? "noticed" : "not noticed")} | {string.Join(", ", result.Warnings)} | {string.Join(" > ", result.Steps)}";
            output.WriteLine(line);

            if (result.IsMismatch)
            {
                problems.Add(line);
            }
        }

        problems.Should().BeEmpty();
    }

    [Fact(
        DisplayName = "[Integration] 途中で止まった同期: 実 DB で止めた位置ごとに、外れたままの制約が漏れなく一覧に出て、「元に戻す」で同じ名前・同じ定義へ戻る"
    )]
    public async Task StoppedSyncs_ListAndRestoreWhatIsMissing()
    {
        Assert.SkipUnless(UnavailableReason is null, UnavailableReason ?? "");

        var ct = TestContext.Current.CancellationToken;
        var dialect = CreateDialect();
        var positions = SyncFailureReplay.Positions(dialect.Name);
        var rows = SyncFailureReplay.Rows(dialect.Name);
        var results = new List<SyncFailureReplayResult>();

        for (var i = 0; i < rows.Count; i++)
        {
            // 一覧に出た回の少ない位置から試し、計画に無い位置は次へ送る（取れる計画の少ない位置を、取れる計画に当てる）
            foreach (
                var position in positions
                    .OrderBy(p => results.Count(r => r.Position == p && r.Missing.Count > 0))
                    .ToList()
            )
            {
                var result = await SyncFailureReplay.RunAsync(
                    dialect,
                    rows[i],
                    position,
                    disconnects: i == 0 && dialect.Name == DialectNames.MySql,
                    ct
                );

                if (result is not null)
                {
                    results.Add(result);
                    break;
                }
            }
        }

        // 同じ定義の外部キー 2 本を、付け替えと改名で両方付け直した直後に止める。どちらも付いているので、一覧は空
        if (dialect.Name == DialectNames.MySql)
        {
            var settled = await SyncFailureReplay.RunAsync(
                dialect,
                SyncPlanExpectationRows
                    .ForRealDatabase(dialect.Name)
                    .Single(r => r.Id == SyncPlanExpectationRows.TwinForeignKeyRowId),
                SyncFailureReplay.AfterLastReadd,
                disconnects: false,
                ct
            );
            settled.Should().NotBeNull();
            settled!.Position.Should().Be(SyncFailureReplay.AfterLastReadd);
            settled.Missing.Should().BeEmpty();
            results.Add(settled);
        }

        foreach (var r in results)
        {
            output.WriteLine(
                $"{r.RowId} | {r.Position} | missing {r.Missing.Count} | refused {r.Refused.Count} {string.Join(" / ", r.Refused)}"
            );
            r.Problems.ToList()
                .ForEach(p => output.WriteLine($"{r.RowId} | {r.Position} | problem: {p}"));
        }

        results
            .SelectMany(r => r.Problems.Select(p => $"{r.RowId} | {r.Position} | {p}"))
            .Should()
            .BeEmpty();

        // 空振りの検査：どの位置でも、どの種類の制約でも、一覧に出て戻った回が在る
        CoverageGuard.ContainsAll(
            $"{dialect.Name}: 外れたままの制約が在った位置",
            results.Where(r => r.Missing.Count > 0).Select(r => r.Position),
            positions
        );
        CoverageGuard.ContainsAll(
            $"{dialect.Name}: 一覧に出た制約の種類",
            results.SelectMany(r => r.Missing).Select(c => c.Kind),
            Enum.GetValues<ConstraintNameKind>()
        );
        CoverageGuard.AtLeast(
            $"{dialect.Name}: 全部戻った回",
            results.Count(r => r.Missing.Count > 0 && r.Refused.Count == 0),
            positions.Count
        );

        // 許している断られ方（行の使えない日付）が起きなくなったら、許しごと消す
        if (dialect.Name == DialectNames.MySql)
        {
            CoverageGuard.AtLeast(
                $"{dialect.Name}: 行の使えない日付で戻せなかった回",
                results.Count(r => r.Refused.Any(SyncFailureReplay.IsUnusableDate)),
                1
            );
        }
    }
}

/// <summary>MySQL 8.4（Testcontainers）</summary>
[MatrixAxisValue(SyncStatementTestsBase.DialectAxis, DialectNames.MySql)]
[Collection(MySqlContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class SyncStatementMySqlTests(MySqlContainerFixture fixture, ITestOutputHelper output)
    : SyncStatementTestsBase(output)
{
    protected override string? UnavailableReason =>
        fixture.IsAvailable ? null : fixture.UnavailableReason;

    internal override SyncPlanFuzzDialect CreateDialect() => new MySqlSyncPlanFuzzDialect(fixture);
}

/// <summary>Oracle（Testcontainers）</summary>
[MatrixAxisValue(SyncStatementTestsBase.DialectAxis, DialectNames.Oracle)]
[Collection(OracleContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class SyncStatementOracleTests(
    OracleContainerFixture fixture,
    ITestOutputHelper output
) : SyncStatementTestsBase(output)
{
    protected override string? UnavailableReason =>
        fixture.IsAvailable ? null : fixture.UnavailableReason;

    internal override SyncPlanFuzzDialect CreateDialect() => new OracleSyncPlanFuzzDialect(fixture);
}
