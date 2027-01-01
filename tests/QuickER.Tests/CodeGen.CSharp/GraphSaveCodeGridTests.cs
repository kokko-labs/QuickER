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

/// <summary>外部キーが代替キー（一意な列）を指す表の書く順を、行の操作 × 代替キーの受け渡し × 外部キーの指す先 × 規則の総当たりで検証するテストクラス</summary>
/// <remarks>
/// 表明と判定役の作りは、主キーの網（<see cref="GraphSaveOrderGridTests"/>）と同じ：計画の順を断る店が、同じ文の別の並びを
/// どれか受けるなら、計画が順を間違えている。
/// </remarks>
public sealed class GraphSaveCodeGridTests(ITestOutputHelper output)
{
    /// <summary>SQLite と突き合わせる 3 行の組の間隔（素数にして、組を作る順の周期と重ねない）</summary>
    private const int SqliteStride = 211;

    /// <summary>3 つの実装先へ流す 3 行の組の間隔（普段）</summary>
    private const int BackendStride = 211;

    private readonly Stopwatch _clock = Stopwatch.StartNew();

    [Theory(
        DisplayName = "[保存の順] 代替キーを指す外部キーの 3 行までの全部の組で、通る並びがあるなら計画の順も通る"
    )]
    [InlineData(nameof(CodeUpdateRule.NoAction))]
    [InlineData(nameof(CodeUpdateRule.Cascade))]
    public void Order_FitsWheneverSomeOrderFits(string ruleName)
    {
        var rule = Enum.Parse<CodeUpdateRule>(ruleName);
        var spreads = new SortedDictionary<string, KnownSpread>(StringComparer.Ordinal);
        var examples = new Dictionary<string, string>();
        using var log = SaveAnswerLog.Open($"codes-{rule}");
        var (cases, fits, impossible) = (0, 0, 0);

        foreach (var codeCase in Cases(stride: 1))
        {
            cases++;
            var order = CodePlan.OrderOf(codeCase);
            order
                .Order()
                .Should()
                .Equal(codeCase.StatementRows(), "計画は文を流す行をちょうど 1 回ずつ並べる");
            var (outcome, row) = CodeStore.Run(codeCase, rule, order);
            var fitting =
                outcome == GridOutcome.Accepted ? order : FittingOrder(codeCase, rule, order);
            log.Write(() =>
                (
                    $"{rule}｜{codeCase.Describe()}",
                    outcome == GridOutcome.Accepted ? $"{outcome}" : $"{outcome} {row + 1}",
                    Show(order),
                    fitting is null ? "どの順も通らない" : $"{Show(fitting)} なら通る"
                )
            );

            if (outcome == GridOutcome.Accepted)
            {
                fits++;
                continue;
            }

            outcome
                .Should()
                .NotBe(
                    GridOutcome.Lost,
                    "通る順が無い保存は DB に断らせ、違う値を残して成功と答えない（{0} の順の {1}）",
                    Show(order),
                    codeCase.Describe()
                );

            if (fitting is null)
            {
                impossible++;
                continue;
            }

            var cause = CauseOf(codeCase, order);
            spreads[cause] = spreads
                .GetValueOrDefault(cause)
                .With($"{codeCase.Describe()}|{Show(order)}|{outcome}|{row + 1}");
            examples.TryAdd(
                cause,
                $"{codeCase.Describe()} ｜ 期待：{Show(fitting)} の順なら通る ｜ 実際：{Show(order)} の順は {row + 1} で {outcome}"
            );
        }

        output.WriteLine(
            $"{rule}：組 {cases}・通る {fits}・どの順も通らない {impossible}・並べ替えれば通る {cases - fits - impossible}・{_clock.ElapsedMilliseconds} ms"
        );
        fits.Should().BePositive();
        impossible.Should().BePositive();
        AssertKnown($"order-{rule}", spreads, examples, _causes);
    }

    [Theory(
        DisplayName = "[保存の順] 代替キーの判定役の店は、文ごとの受け・断りと残る行が、実物の SQLite と一致する"
    )]
    [InlineData(nameof(CodeUpdateRule.NoAction))]
    [InlineData(nameof(CodeUpdateRule.Cascade))]
    public void Store_AnswersLikeSqlite(string ruleName)
    {
        var rule = Enum.Parse<CodeUpdateRule>(ruleName);
        using var world = new CodeBackends(rule);
        var seen = new HashSet<GridOutcome>();

        foreach (var codeCase in Cases(SqliteStride))
        {
            foreach (var order in GraphSaveOrderGridTests.Permutations(codeCase.StatementRows()))
            {
                var store = new CodeStore(codeCase, rule);
                var expected = new List<string>();

                foreach (var row in order)
                {
                    var outcome = store.Execute(row);
                    seen.Add(outcome);
                    expected.Add(GridStore.Fold(outcome));

                    if (outcome != GridOutcome.Accepted)
                    {
                        break;
                    }
                }

                var (answers, stored) = world.Execute(codeCase, order);
                expected
                    .Should()
                    .Equal(answers, "{0} {1} {2}", rule, Show(order), codeCase.Describe());
                store
                    .Dump()
                    .Should()
                    .Be(stored, "{0} {1} {2}", rule, Show(order), codeCase.Describe());
            }
        }

        seen.Should()
            .BeEquivalentTo([
                GridOutcome.Accepted,
                GridOutcome.DuplicateName,
                GridOutcome.MissingReference,
                GridOutcome.StillReferenced,
            ]);
    }

    [Fact(DisplayName = "[保存の順] 代替キーが値オブジェクトでも、生の型と同じ順に行を書く")]
    public void Order_IsTheSameForValueObjectKeys() =>
        GraphSaveCodeGrid
            .All(2)
            .Where(codeCase =>
                !CodePlan.ValueOrderOf(codeCase).SequenceEqual(CodePlan.OrderOf(codeCase))
            )
            .Select(codeCase => codeCase.Describe())
            .Should()
            .BeEmpty();

    /// <remarks>インメモリは外部キーを見ない。EF Core は文の順を自分で決め、変わった代替キーを先に書く。</remarks>
    [Theory(
        DisplayName = "[保存の順] 代替キーを指す外部キーの保存は、実装先でも網の順に行を扱い、書いた値が残る"
    )]
    [InlineData(nameof(CodeUpdateRule.NoAction))]
    [InlineData(nameof(CodeUpdateRule.Cascade))]
    public async Task Save_WalksLikeThePlan(string ruleName)
    {
        var rule = Enum.Parse<CodeUpdateRule>(ruleName);
        using var world = new CodeBackends(rule);
        using var log = SaveAnswerLog.Open($"backends-codes-{rule}");
        var spreads = new SortedDictionary<string, KnownSpread>(StringComparer.Ordinal);
        var examples = new Dictionary<string, string>();
        var accepted = Enum.GetValues<GridBackend>().ToDictionary(backend => backend, _ => 0);
        var cases = 0;

        foreach (var codeCase in Cases(BackendStride))
        {
            cases++;
            var order = CodePlan.OrderOf(codeCase);
            var (outcome, _) = CodeStore.Run(codeCase, rule, order);
            var hasOrder =
                outcome == GridOutcome.Accepted || FittingOrder(codeCase, rule, order) is not null;

            foreach (var backend in Enum.GetValues<GridBackend>())
            {
                var save = await world.SaveAsync(
                    backend,
                    codeCase,
                    TestContext.Current.CancellationToken
                );
                log.Write(() =>
                    (
                        $"{backend}｜{rule}｜{codeCase.Describe()}",
                        $"{save.Answer} [{save.Stored}]",
                        $"Before {Show(save.Before)} After {Show(save.After)}",
                        hasOrder ? "" : "どの順も通らない"
                    )
                );
                accepted[backend] += save.IsAccepted ? 1 : 0;
                var problem = ProblemOf(backend, save, codeCase, order, outcome, hasOrder);

                if (problem is null)
                {
                    continue;
                }

                var kind = $"{backend}：{problem}";
                spreads[kind] = spreads
                    .GetValueOrDefault(kind)
                    .With($"{codeCase.Describe()}|{save.Answer}|{save.Stored}");
                examples.TryAdd(
                    kind,
                    $"{codeCase.Describe()} ｜ 網 {Show(order)} {outcome} ｜ {save.Answer} Before {Show(save.Before)} After {Show(save.After)} 残り [{save.Stored}]"
                );
            }
        }

        output.WriteLine(
            $"{rule}：{cases} 組・通った数 {string.Join(" / ", accepted)}・{_clock.ElapsedMilliseconds} ms"
        );
        accepted.Values.Should().OnlyContain(count => count > 0);
        AssertKnown($"backends-{rule}", spreads, examples, _problems);

        string? ProblemOf(
            GridBackend backend,
            GridSave save,
            CodeCase codeCase,
            IReadOnlyList<int> order,
            GridOutcome outcome,
            bool hasOrder
        )
        {
            // 根だけの並びなので、親子の約束は無い
            if (
                GridBeforeOrder.ProblemOf(
                    save.Before,
                    order,
                    _ => -1,
                    at => codeCase.Rows[at].State == RowState.Removed
                )
                is not null
            )
            {
                return "Before の順";
            }

            if (backend == GridBackend.AdoSqlite)
            {
                // Lost は、どの文も受けた後に残った行の話なので、保存は通る
                var expected = outcome is GridOutcome.Accepted or GridOutcome.Lost
                    ? GridSave.Accepted
                    : GridStore.Fold(outcome);

                if (save.Answer != expected)
                {
                    return $"店 {expected}・実際 {save.Answer}";
                }

                if (!save.After.SequenceEqual(save.IsAccepted ? order : []))
                {
                    return "After の順";
                }
            }
            else if (!save.IsAccepted)
            {
                return hasOrder ? $"通る順があるのに断る（{save.Answer}）"
                    : backend == GridBackend.EfCoreSqlite
                    && save.Answer == GridStore.Fold(GridOutcome.DuplicateName)
                    && !TakesFromDeletedRow(codeCase)
                    && FittingOrder(WithoutReferences(codeCase), rule, order) is not null
                        ? KeysOnly
                    : null;
            }

            if (save.IsAccepted && save.Count != order.Count)
            {
                return $"件数（{save.Count - order.Count:+0;-0}）";
            }

            if (!save.IsAccepted || outcome == GridOutcome.Lost || !hasOrder)
            {
                return null;
            }

            var store = new CodeStore(codeCase, rule);

            foreach (var at in FittingOrder(codeCase, rule, order)!)
            {
                store.Execute(at);
            }

            var stored =
                backend == GridBackend.InMemory ? store.DumpWithoutCascade() : store.Dump();
            return stored == save.Stored ? null : "通ったのに、残る行が店と違う";
        }
    }

    /// <summary>外部キーを外した組（EF Core 版は、更新する行の代替キーを外部キーより先に、別の文で書く）</summary>
    private static CodeCase WithoutReferences(CodeCase codeCase) =>
        new([.. codeCase.Rows.Select(row => row with { Reference = -1, StoredReference = -1 })]);

    /// <summary>更新する行が、消す行の代替キーを取るか（その値は、EF Core が消す文を流すまで空かない）</summary>
    private static bool TakesFromDeletedRow(CodeCase codeCase) =>
        codeCase.Rows.Any(row =>
            row.State == RowState.Updated
            && row.Code < codeCase.Rows.Count
            && codeCase.Rows[row.Code].State == RowState.Removed
        );

    /// <summary>計画の順が断られた原因の名前（網の答え）</summary>
    private static readonly string[] _causes =
    [
        ReferencesTooEarly,
        TakesTooEarly,
        LosesTooEarly,
        $"{ReferencesTooEarly} + {TakesTooEarly}",
        $"{ReferencesTooEarly} + {LosesTooEarly}",
        $"{TakesTooEarly} + {LosesTooEarly}",
        $"{ReferencesTooEarly} + {TakesTooEarly} + {LosesTooEarly}",
        Unexplained,
    ];

    /// <summary>実装先の食い違いの種類の名前</summary>
    private static readonly string[] _problems =
    [
        .. Enum.GetValues<GridBackend>()
            .SelectMany(backend =>
                new[]
                {
                    "Before の順",
                    "After の順",
                    "通ったのに、残る行が店と違う",
                    "通る順があるのに断る（unique）",
                    "通る順があるのに断る（foreign-key）",
                    "通る順があるのに断る（no-row）",
                    "通る順があるのに断る（circular）",
                }.Select(problem => $"{backend}：{problem}")
            ),
        $"{GridBackend.EfCoreSqlite}：{KeysOnly}",
    ];

    private const string KeysOnly = "代替キーだけなら通る順があるのに断る";
    private const string ReferencesTooEarly = "値を指す行が、値を作る行より先";
    private const string TakesTooEarly = "値を取る行が、手放す行より先";
    private const string LosesTooEarly = "値を消す行が、指すのをやめる行より先";
    private const string Unexplained = "説明できない";

    /// <summary>既知の失敗（組の集まりを要約値で固定する）</summary>
    /// <remarks>
    /// EF Core は、消す行を手元の代替キーで並べる。手元で値を変えてから消す行は、保存先の値を手放す行と読まれず、指すのを
    /// やめる行・その値を取る行と逆の順になることがある（DB が断り、何も書かない）。
    /// </remarks>
    private static readonly KnownCaseLedger Ledger = new(
        EngineIds.GeneratedRuntime,
        [
            Known(
                "backends-Cascade-EfCoreSqlite：通る順があるのに断る（foreign-key）",
                "60 組 6ef5cef835688e45"
            ),
            Known(
                "backends-Cascade-EfCoreSqlite：通る順があるのに断る（unique）",
                "7 組 b9e900cd121da7cd"
            ),
            Known(
                "backends-NoAction-EfCoreSqlite：通る順があるのに断る（foreign-key）",
                "96 組 5d46e63a0e663008"
            ),
            Known(
                "backends-NoAction-EfCoreSqlite：通る順があるのに断る（unique）",
                "3 組 3c916ed840f747f9"
            ),
            Known(
                $"backends-Cascade-{GridBackend.EfCoreSqlite}：{KeysOnly}",
                "1 組 981e830c23c6e6c0"
            ),
        ]
    );

    private static KnownEntry Known(string id, string spread) =>
        KnownCaseLedger.Case(
            id,
            "代替キーの順（EF Core）",
            GraphSaveRedesignSlices.EfCore,
            $"［{spread}］"
        );

    private void AssertKnown(
        string scope,
        SortedDictionary<string, KnownSpread> spreads,
        Dictionary<string, string> examples,
        IReadOnlyList<string> kinds
    )
    {
        var problems = new List<string>();

        foreach (var kind in spreads.Keys.Union(kinds))
        {
            var spread = spreads.GetValueOrDefault(kind);
            var id = $"{scope}-{kind}";

            if (spread.Count > 0)
            {
                output.WriteLine($"{id} ［{spread}］・例 {examples[kind]}");
            }

            Ledger.Run(id, () => Assert.True(spread.Count == 0, $"{id} ［{spread}］"), problems);
        }

        KnownCaseLedger.ThrowIfAny(problems);
    }

    /// <summary>2 行の全部と、間隔を空けた 3 行の組</summary>
    private static IEnumerable<CodeCase> Cases(int stride) =>
        GraphSaveCodeGrid
            .All(2)
            .Concat(GraphSaveCodeGrid.All(3).Where((_, index) => index % stride == 0));

    private static int[]? FittingOrder(
        CodeCase codeCase,
        CodeUpdateRule rule,
        IReadOnlyList<int> order
    ) =>
        GraphSaveOrderGridTests
            .Permutations([.. order])
            .FirstOrDefault(other =>
                CodeStore.Run(codeCase, rule, other).Outcome == GridOutcome.Accepted
            );

    /// <summary>順の中で逆になっている前後の種類（組のデータと順だけから決め、製品の計画は読まない）</summary>
    private static string CauseOf(CodeCase codeCase, IReadOnlyList<int> order)
    {
        var rows = codeCase.Rows;
        var causes = new SortedSet<int>();

        for (var early = 0; early < order.Count; early++)
        {
            for (var late = early + 1; late < order.Count; late++)
            {
                Collect(order[late], order[early]);
            }
        }

        return causes.Count == 0
            ? Unexplained
            : string.Join(
                " + ",
                causes.Select(cause =>
                    new[] { ReferencesTooEarly, TakesTooEarly, LosesTooEarly }[cause]
                )
            );

        // first は second より先でなければならないのに、後に流れている
        void Collect(int first, int second)
        {
            var releases =
                rows[first] is { IsStored: true } released && WritesOrDrops(released, first);

            if (
                rows[first].State != RowState.Removed
                && (rows[first].State == RowState.Added || rows[first].Code != first)
                && rows[second].State != RowState.Removed
                && codeCase.ReferenceOf(second) == rows[first].Code
            )
            {
                causes.Add(0);
            }

            if (releases && rows[second].State != RowState.Removed && rows[second].Code == first)
            {
                causes.Add(1);
            }

            if (
                rows[second].IsStored
                && WritesOrDrops(rows[second], second)
                && rows[first].StoredReference == second
                && (rows[first].State == RowState.Removed || codeCase.ReferenceOf(first) != second)
            )
            {
                causes.Add(2);
            }
        }

        static bool WritesOrDrops(CodeRow row, int index) =>
            row.State == RowState.Removed || row.Code != index;
    }

    private static string Show(IEnumerable<int> order) =>
        $"[{string.Join(',', order.Select(row => row + 1))}]";
}
