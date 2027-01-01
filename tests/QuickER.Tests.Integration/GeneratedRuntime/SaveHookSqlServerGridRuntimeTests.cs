using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using QuickER.Tests.CodeGen.CSharp;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>SQL Server で、Save フックがグラフの行の印・キー・値を変える保存を検証するテストクラス</summary>
/// <remarks>
/// <para>
/// 期待は、同じ組を SQLite で流した答え（答え・件数・残る行・グラフ・フックの順を、続けた 3 回の保存で比べる）。SQLite の答えが
/// 正しいかは、組の全部を流す <c>SaveHookGridTests</c> と <c>SaveHookUnmarksTests</c> が見る。
/// </para>
/// <para>
/// 組は、時点 × 手 × フックの当たる操作 × 先の印ごとに 1 つを流し、場所・隣の行・型と表の形は順に割り当てる。
/// </para>
/// </remarks>
[Collection(SqlServerContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(RuntimeFeatures.SaveHook, RuntimeTarget.AdoSqlServer)]
[RuntimeCell(RuntimeFeatures.SaveHook, RuntimeTarget.EfCoreSqlServer)]
public sealed class SaveHookSqlServerGridRuntimeTests(
    SqlServerContainerFixture fixture,
    ITestOutputHelper output
)
{
    private const int Saves = 3;

    [Theory(
        DisplayName = "[SaveHook/SqlServer] フックがグラフの行の印・キー・値を変える保存は、SQLite と同じ答えになる"
    )]
    [InlineData(nameof(HookBackend.AdoSqlServer), nameof(HookBackend.AdoSqlite))]
    [InlineData(nameof(HookBackend.EfCoreSqlServer), nameof(HookBackend.EfCoreSqlite))]
    public async Task Save_AnswersLikeSqlite(string backendName, string sqliteName)
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        var cancellationToken = TestContext.Current.CancellationToken;
        var backend = Enum.Parse<HookBackend>(backendName);
        var sqlite = Enum.Parse<HookBackend>(sqliteName);
        var cases = Cases();
        var problems = new List<string>();
        using var log = SaveAnswerLog.Open($"hooks-sql-server-{backend}");

        foreach (var sameTables in cases.GroupBy(item => (item.Shape.Optional, item.Shape.Cascade)))
        {
            await fixture.ResetSchemaAsync(cancellationToken);
            await fixture.ExecuteAsync(
                HookSqlServerTables.Create(sameTables.First().Shape),
                cancellationToken
            );

            foreach (var sameShape in sameTables.GroupBy(item => item.Shape))
            {
                await using var world = HookWorld.Create(sameShape.Key, fixture.ConnectionString);

                foreach (var hookCase in sameShape)
                {
                    var expected = await world.RunAsync(
                        sqlite,
                        hookCase,
                        Saves,
                        null,
                        cancellationToken
                    );
                    var actual = await world.RunAsync(
                        backend,
                        hookCase,
                        Saves,
                        null,
                        cancellationToken
                    );
                    log.Write(() => HookSave.LineOf(backend, hookCase, actual));

                    if (!Lines(expected).SequenceEqual(Lines(actual)))
                    {
                        problems.Add(
                            $"{hookCase}\n  SQLite {string.Join("\n         ", Lines(expected))}\n  実際   {string.Join("\n         ", Lines(actual))}"
                        );
                    }
                }
            }
        }

        output.WriteLine($"{cases.Count} 組");
        Assert.True(
            problems.Count == 0,
            $"{problems.Count} 組が違う\n{string.Join('\n', problems)}"
        );
    }

    private static IEnumerable<string> Lines(IReadOnlyList<HookSave> saves) =>
        saves.Select(save => $"{save} 順 {save.Hooks}");

    /// <summary>流す組（手を足しても前からの組の選び方が変わらないよう、新しい行の印を付ける手は分けて選ぶ）</summary>
    private static IReadOnlyList<HookCase> Cases() =>
        [.. Cases([.. SaveHookGrid.OwnMoves, HookMove.Unmark]), .. Cases([HookMove.MarkAdded])];

    private static IReadOnlyList<HookCase> Cases(IReadOnlyList<HookMove> moves) =>
        [
            .. SaveHookGrid
                .Moves(moves)
                .Where(hookCase => hookCase.Timing != HookTiming.ByHand)
                .GroupBy(hookCase =>
                    (hookCase.Timing, hookCase.Move, hookCase.Operation, hookCase.Target)
                )
                .Select(
                    (group, index) =>
                    {
                        var cases = group.ToList();
                        return SaveHookGrid.WithShape(
                            cases[index * 7 % cases.Count],
                            HookShape.All[index * 5 % HookShape.All.Count]
                        );
                    }
                ),
        ];
}
