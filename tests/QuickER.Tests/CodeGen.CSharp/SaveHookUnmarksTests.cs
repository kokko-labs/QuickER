using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Runtime;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>Save フックが、行の印を外すか、聞き終えた行の扱いを変える保存を、4 つの実装先で検証するテストクラス</summary>
public sealed class SaveHookUnmarksTests(ITestOutputHelper output)
{
    private const string Scope = "save-hook-unmarks";
    private const int Saves = 2;

    /// <summary>どの保存にも手を入れない番号</summary>
    private const int Never = Saves;

    /// <summary>期待と違った 1 組</summary>
    private sealed record Mismatch(
        HookCase Case,
        HookBackend Backend,
        UnmarkOutcome Expected,
        string Difference
    );

    /// <summary>既知の失敗</summary>
    private static readonly KnownFailureSet Known = new(
        EngineIds.GeneratedRuntime,
        [
            Pending(
                "消した行の印を外す",
                GraphSaveRedesignSlices.Record,
                mismatch =>
                    mismatch.Expected == UnmarkOutcome.WritesAsMarked
                    && mismatch.Case.DeletesTarget
                    && mismatch.Difference == $"1 回目 {GoneRowStays}"
            ),
        ]
    );

    private const string NotRefused = "断らない";
    private const string GoneRowStays = "消えた行が、変更なしで手元に残る";

    private static KnownEntry Pending(
        string finding,
        string fixedIn,
        Func<Mismatch, bool> predicate
    ) =>
        new(
            finding,
            KnownKind.Pending,
            fixedIn,
            null,
            Scope,
            KnownMatch.Predicate,
            Predicate: failure => predicate((Mismatch)failure.Source!)
        );

    /// <summary>項目ごとの、当たる組の集まり</summary>
    private static readonly IReadOnlyDictionary<string, string> Spreads = new Dictionary<
        string,
        string
    >
    {
        ["消した行の印を外す"] = "496 組 0868fe1fa58baf09",
    };

    [Fact(
        DisplayName = "[Save フック] フックが外した印は、聞いた行には効かず、聞いていない行では削除なら残し、書く行なら保存を断る"
    )]
    public async Task Save_SettlesRowsUnmarkedByHooks()
    {
        var clock = Stopwatch.StartNew();
        var coverage = new CoverageCounter(SaveHookUnmarks.Table);
        var report = new EngineReport(EngineIds.GeneratedRuntime);
        var failures = new List<EngineFailure>();
        var spreads = new Dictionary<string, KnownSpread>(StringComparer.Ordinal);
        var expected = new Dictionary<UnmarkOutcome, int>();
        var cases = 0;
        using var log = SaveAnswerLog.Open("hooks-unmarks");

        foreach (
            var world in SaveHookUnmarks
                .All()
                .GroupBy(hookCase => hookCase.Shape with { Array = false })
        )
        {
            await using var hooks = HookWorld.Create(world.Key);

            foreach (var hookCase in world)
            {
                cases++;
                coverage.Observe(SaveHookUnmarks.Assign(hookCase));
                var outcome = SaveHookUnmarks.ExpectedOf(hookCase);
                expected[outcome] = expected.GetValueOrDefault(outcome) + 1;

                foreach (var backend in SaveHookGrid.Backends)
                {
                    var saves = await RunAsync(hooks, backend, hookCase, null);
                    log.Write(() => HookSave.LineOf(backend, hookCase, saves));

                    // 断る組の比べる相手は、保存の前の行
                    var control =
                        outcome == UnmarkOutcome.Refuses
                            ? null
                            : await RunAsync(
                                hooks,
                                backend,
                                hookCase with
                                {
                                    Skips = false,
                                },
                                outcome == UnmarkOutcome.KeepsRow ? 0 : Never
                            );
                    var difference = control is null
                        ? DifferenceFromRefusal(saves[0])
                        : DifferenceOf(backend, control, saves);

                    if (difference is null)
                    {
                        continue;
                    }

                    var failure = new EngineFailure(
                        Scope,
                        $"{hookCase} {backend}",
                        $"{hookCase} {backend} {outcome} {difference} ｜ 期待：{(control is null ? "断って何も書かない" : string.Join(" ‖ ", control))} ｜ 実際：{string.Join(" ‖ ", saves)}",
                        Source: new Mismatch(hookCase, backend, outcome, difference)
                    );
                    failures.Add(failure);
                    spreads.Add(failure.Signature, default(KnownSpread).With(failure.Detail));
                    report.Add(failure, "同じテストを流す（決定的）");
                }
            }
        }

        output.WriteLine(
            $"{cases} 組・{clock.Elapsed.TotalSeconds:F1} 秒・{string.Join(", ", expected.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}={pair.Value}"))}"
        );
        var known = Known.Classify(failures, scope => scope == Scope);

        foreach (
            var group in known.Unknown.GroupBy(failure =>
            {
                var (hookCase, backend, outcome, difference) = (Mismatch)failure.Source!;
                return $"{backend} {outcome} {difference} ／ {hookCase.Timing} {hookCase.Operation} {hookCase.Place}({hookCase.Target}) {hookCase.Neighbour}{(hookCase.Skips ? " 飛ばす" : "")}";
            })
        )
        {
            output.WriteLine($"  新 {group.Count()} {group.Key} 例 {group.First().Detail}");
        }

        known.AssertClean("フックが印を外した行", report);
        KnownSpread.AssertDeclared(known.Matched, spreads, Spreads);
        expected.Keys.Should().BeEquivalentTo(Enum.GetValues<UnmarkOutcome>());
        coverage
            .Report()
            .AssertGaps(CoverageGap.Set(EngineIds.GeneratedRuntime, []), Scope, output: output);
    }

    /// <remarks>
    /// 子の Before は、親の Before の後に走る。保存が埋めた外部キーは後から決まった親のキーに付いてくるので、新しい親なら保存は通り、
    /// 保存済みの親なら、別の行を書くことになるので断る。
    /// </remarks>
    [Theory(
        DisplayName = "[Save フック] 子のフックが変えた親の主キーは、新しい親なら保存の埋めた外部キーにも入り、保存済みの親なら断る"
    )]
    [InlineData(nameof(RowState.Added))]
    [InlineData(nameof(RowState.Updated))]
    [InlineData(nameof(RowState.Unchanged))]
    public async Task Save_RedecidesFilledKeysOfNewParents(string parentState)
    {
        var target = Enum.Parse<RowState>(parentState);
        var problems = new List<string>();
        using var log = SaveAnswerLog.Open($"hooks-parent-keys-{target}");

        foreach (var backend in SaveHookGrid.Backends)
        {
            var found = new List<string>();

            foreach (var shape in HookShape.All.Where(shape => !shape.Array))
            {
                await using var hooks = HookWorld.Create(shape);
                var hookCase = new HookCase(
                    HookTiming.Before,
                    HookMove.RekeyToFree,
                    SaveOperation.Insert,
                    target,
                    HookPlace.Parent,
                    HookNeighbour.None,
                    shape
                )
                {
                    LeavesForeignKey = true,
                };
                var saves = await RunAsync(hooks, backend, hookCase, null);
                log.Write(() => HookSave.LineOf(backend, hookCase, saves));
                var rows = saves[0].Stored.Split(' ');
                var difference =
                    target != RowState.Added ? DifferenceFromRefusal(saves[0])
                    : saves[0].IsAccepted && rows.Contains("p70=w1") && rows.Contains("c11=w11@70")
                        ? null
                    : saves[0].ToString();

                if (difference is not null)
                {
                    found.Add($"{shape}：{difference}");
                }
            }

            var id = $"parent-key-{target}-{backend}";

            if (found.Count > 0)
            {
                problems.Add($"{id}：{found.Count} 形・{found[0]}");
            }
        }

        problems.Should().BeEmpty();
    }

    /// <remarks>変更の無いルートは整合の検査に掛けない。掛けると、手元の古い外部キーを持つだけの行で、今通る保存を断る。</remarks>
    [Theory(
        DisplayName = "[Save フック] 変更の無いルートにフックが付けた印は、そのルートの下が親と食い違っていても、同じ保存で書く"
    )]
    [InlineData(nameof(HookStray.BelowTarget))]
    [InlineData(nameof(HookStray.IsTarget))]
    public async Task Save_WritesMarksBelowInconsistentUnchangedRoots(string strayName)
    {
        var stray = Enum.Parse<HookStray>(strayName);
        var problems = new List<string>();
        using var log = SaveAnswerLog.Open($"hooks-stray-{stray}");
        var shape = HookShape.All[0];
        await using var hooks = HookWorld.Create(shape);

        foreach (var backend in SaveHookGrid.Backends)
        {
            var found = new List<string>();

            foreach (var operation in Enum.GetValues<SaveOperation>())
            {
                var hookCase = new HookCase(
                    HookTiming.Before,
                    HookMove.EditMarked,
                    operation,
                    RowState.Unchanged,
                    HookPlace.LaterRoot,
                    HookNeighbour.None,
                    shape
                )
                {
                    Stray = stray,
                };
                var saves = await RunAsync(hooks, backend, hookCase, null);
                log.Write(() => HookSave.LineOf(backend, hookCase, saves));

                // 食い違う外部キーは、手元の値（保存先と同じ）のまま書く
                var written = stray == HookStray.IsTarget ? "c21=edited@9" : "p2=edited";

                if (!saves[0].IsAccepted || !saves[0].Stored.Split(' ').Contains(written))
                {
                    found.Add($"{operation}：{saves[0]}");
                }
            }

            var id = $"stray-{stray}-{backend}";

            if (found.Count > 0)
            {
                problems.Add($"{id}：{found.Count} 形・{found[0]}");
            }
        }

        problems.Should().BeEmpty();
    }

    private static Task<IReadOnlyList<HookSave>> RunAsync(
        HookWorld hooks,
        HookBackend backend,
        HookCase hookCase,
        int? handBefore
    ) =>
        hooks.RunAsync(backend, hookCase, Saves, handBefore, TestContext.Current.CancellationToken);

    private static string? DifferenceFromRefusal(HookSave save) =>
        save.IsAccepted ? NotRefused
        : save.Stored != save.StoredBefore ? "書いた行が残る"
        : null;

    /// <summary>続けた保存の、通ったか・DB の行・グラフの行を比べる</summary>
    private static string? DifferenceOf(
        HookBackend backend,
        IReadOnlyList<HookSave> control,
        IReadOnlyList<HookSave> saves
    )
    {
        for (var index = 0; index < Saves; index++)
        {
            var (left, right) = (control[index], saves[index]);

            if (left.IsAccepted != right.IsAccepted)
            {
                return $"{index + 1} 回目 {left.Answer} → {right.Answer}";
            }

            if (left.Stored != right.Stored)
            {
                return $"{index + 1} 回目 DB の行";
            }

            // 断られた保存はサーバーのフックが外した印を返さず、手元は保存の前のままなので、次の保存は比べられない
            if (!left.IsAccepted && backend == HookBackend.Remote)
            {
                return null;
            }

            if (left.Graph != right.Graph)
            {
                return $"{index + 1} 回目 {(LeavesOnlyGoneRow(left, right) ? GoneRowStays : "グラフの行")}";
            }
        }

        return null;
    }

    /// <summary>グラフの違いが、変更なしになった 1 行だけか（印を外さなければ、消した印のままか、一覧から外れている行）</summary>
    private static bool LeavesOnlyGoneRow(HookSave control, HookSave save)
    {
        var expected = control.Graph.Split(' ').ToList();
        var extra = save.Graph.Split(' ').Where(row => !expected.Remove(row)).ToList();
        return expected.Count <= 1
            && extra is [var row]
            && row.EndsWith($"/{nameof(RowState.Unchanged)}", StringComparison.Ordinal)
            && expected.All(left => left.Split('=')[0] == row.Split('=')[0]);
    }
}
