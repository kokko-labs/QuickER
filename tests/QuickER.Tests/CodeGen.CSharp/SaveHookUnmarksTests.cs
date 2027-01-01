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
            new(
                KeepsUnmarked,
                KnownKind.Pending,
                GraphSaveRedesignSlices.EfCore,
                null,
                Scope,
                KnownMatch.Predicate,
                Predicate: failure =>
                    failure.Source is Mismatch { Backend: HookBackend.EfCoreSqlite } mismatch
                    && mismatch.Difference.StartsWith(Retry, StringComparison.Ordinal)
            ),
        ]
    );

    private const string KeepsUnmarked = "EF Core は、断った保存でフックが外した印を戻さない";

    private const string NotRefused = "断らない";

    private const string Retry = "やり直し";

    /// <summary>項目ごとの、当たる組の集まり</summary>
    private static readonly IReadOnlyDictionary<string, string> Spreads = new Dictionary<
        string,
        string
    >
    {
        [KeepsUnmarked] = "60 組 e72e98b34f8fb685",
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

                // リモートのクライアントは、断られた保存の手元の行に触らない。断る組の 1 つの形で確かめる
                IEnumerable<HookBackend> backends =
                    outcome == UnmarkOutcome.Refuses && hookCase.Shape == HookShape.All[0]
                        ? [.. SaveHookGrid.Backends, HookBackend.Remote]
                        : SaveHookGrid.Backends;

                foreach (var backend in backends)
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
                    var difference =
                        control is null ? DifferenceFromRefusal(saves[0])
                        // 断られた保存は印を戻すので、行は印を外して渡した保存と違う
                        : control[0].IsAccepted ? DifferenceOf(backend, control, saves)
                        : saves[0].IsAccepted || control[0].Stored != saves[0].Stored ? NotRefused
                        : null;

                    if (difference is null && control is null or [{ IsAccepted: false }, ..])
                    {
                        difference = DifferenceOfRetry(
                            await RunAsync(hooks, backend, hookCase with { Skips = false }, Never),
                            saves
                        );
                    }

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
    /// 新しい行の印は、消した後にもう一度足すという指定なので、行はコレクションに残り、次の保存が足す。
    /// リモートでは、サーバーのフックが付けた印が手元の行へ返るので、答えは直結と同じになる。
    /// </remarks>
    [Theory(
        DisplayName = "[Save フック] 消した子に After が新しい行の印を付けたら、コレクションに残り、次の保存が足す"
    )]
    [InlineData(nameof(HookBackend.AdoSqlite))]
    [InlineData(nameof(HookBackend.InMemory))]
    [InlineData(nameof(HookBackend.EfCoreSqlite))]
    [InlineData(nameof(HookBackend.Remote))]
    public async Task Save_KeepsDeletedChildrenMarkedAddedInAfter(string backendName)
    {
        var backend = Enum.Parse<HookBackend>(backendName);

        foreach (var shape in HookShape.All.Where(shape => !shape.Array))
        {
            await using var hooks = HookWorld.Create(shape);
            var hookCase = new HookCase(
                HookTiming.After,
                HookMove.MarkAdded,
                SaveOperation.Delete,
                RowState.Removed,
                HookPlace.SelfChild,
                HookNeighbour.None,
                shape
            );
            var saves = await RunAsync(hooks, backend, hookCase, null);
            string[] children =
            [
                .. saves.Select(save =>
                    $"{save.Answer} DB {save.Stored.Split(' ').Count(row => row.StartsWith("c11=", StringComparison.Ordinal))}"
                    + $" グラフ {save.Graph.Split(' ').SingleOrDefault(row => row.StartsWith("c11=", StringComparison.Ordinal))?.Split('/')[1] ?? "-"}"
                ),
            ];

            children
                .Should()
                .Equal(
                    ["accepted DB 0 グラフ Added", "accepted DB 1 グラフ Unchanged"],
                    $"{shape}：{string.Join(" ‖ ", saves)}"
                );
        }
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

    /// <summary>断られた保存のやり直しが、フックの無い 1 回目の保存と同じ行を書くか</summary>
    /// <remarks>断った後も印が外れたままだと、やり直しはその行を変更なしとみなし、書かないまま成功で返す。</remarks>
    private static string? DifferenceOfRetry(
        IReadOnlyList<HookSave> plain,
        IReadOnlyList<HookSave> saves
    ) =>
        plain[0].IsAccepted != saves[1].IsAccepted
            ? $"{Retry} {plain[0].Answer} → {saves[1].Answer}"
        : plain[0].Stored != saves[1].Stored ? $"{Retry}の後の DB の行"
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

            if (left.Graph != right.Graph && !DiffersOnlyInMarkOfGoneRow(left, right))
            {
                return $"{index + 1} 回目 グラフの行";
            }
        }

        return null;
    }

    /// <summary>グラフの違いが、消えた 1 行の印だけか（印を外さなければ渡した印のまま、外せば変更なしで、同じ所に残る）</summary>
    /// <remarks>消えた行がコレクションから外れる組では、比べる相手にその行が無いので、残っていれば違いになる。</remarks>
    private static bool DiffersOnlyInMarkOfGoneRow(HookSave control, HookSave save)
    {
        var expected = control.Graph.Split(' ').ToList();
        var extra = save.Graph.Split(' ').Where(row => !expected.Remove(row)).ToList();
        return expected is [var gone]
            && extra is [var kept]
            && !save
                .Stored.Split(' ')
                .Any(row =>
                    row.StartsWith(gone[..(gone.IndexOf('=') + 1)], StringComparison.Ordinal)
                )
            && kept.EndsWith($"/{nameof(RowState.Unchanged)}", StringComparison.Ordinal)
            && gone[..gone.LastIndexOf('/')] == kept[..kept.LastIndexOf('/')];
    }
}
