using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>順の総当たりの組を実装先の Repository で保存し、行を書く順・断り・残る行が網の読みと一致することを検証するテストクラス</summary>
/// <remarks>
/// <para>
/// 順の総当たり（<see cref="GraphSaveOrderGridTests"/>）は、計画の後の歩き方を <see cref="GridPlan"/> に持つ。
/// 実装先の保存の歩き方がそこから離れると、総当たりは緑のまま実物と違う順を確かめる。
/// </para>
/// <para>
/// QuickER 版の SQLite は、フックの順・断り・残る行の全部を <see cref="GridStore"/> と比べる。
/// インメモリ（外部キーを見ない）と EF Core（文の順を自分で決める）は、フックの順と、通った保存の書いた値だけを比べる。
/// </para>
/// </remarks>
public sealed class GraphSaveOrderGridBackendTests(ITestOutputHelper output)
{
    /// <summary>流す 3 行の組の間隔（素数にして、組を作る順の周期と重ねない）</summary>
    private const int Stride = 211;

    /// <summary>どの順でも、断られるか、DB の参照の規則が書いた値を変える組</summary>
    private const string NothingFits = "どの順も通らない";

    [Theory(
        DisplayName = "[保存の順] 実装先の保存は、網の読んだ順に行を扱い、網の店と同じ結果になる"
    )]
    [InlineData(nameof(GridForeignKeyRule.NoAction))]
    [InlineData(nameof(GridForeignKeyRule.Cascade))]
    [InlineData(nameof(GridForeignKeyRule.SetNull))]
    public async Task Save_WalksLikeThePlan(string ruleName)
    {
        var rule = Enum.Parse<GridForeignKeyRule>(ruleName);
        using var world = new GridBackends(rule);
        await CompareAsync(world, "one-table", rule, Cases());
    }

    [Theory(
        DisplayName = "[保存の順] 子が 2 つの表に分かれる保存は、1 つの表の網と同じ順に行を扱い、同じ結果になる"
    )]
    [InlineData(nameof(GridForeignKeyRule.NoAction))]
    [InlineData(nameof(GridForeignKeyRule.Cascade))]
    [InlineData(nameof(GridForeignKeyRule.SetNull))]
    public async Task Save_WalksSiblingTablesLikeThePlan(string ruleName)
    {
        var rule = Enum.Parse<GridForeignKeyRule>(ruleName);
        using var world = new GridSiblingBackends(rule);
        await CompareAsync(world, "sibling-tables", rule, GridSiblingBackends.Cases());
    }

    /// <summary>一括の連鎖の削除の行（実装先 × 外部キーの規則 × 子の表の並び × 子どうしの参照の形の全部）</summary>
    public static TheoryData<string, string, bool, string> BulkDeletes()
    {
        var data = new TheoryData<string, string, bool, string>();

        foreach (var backend in Enum.GetNames<GridBackend>())
        {
            foreach (var rule in Enum.GetNames<GridForeignKeyRule>())
            {
                foreach (var linesFirst in new[] { true, false })
                {
                    foreach (var link in Enum.GetNames<SiblingLink>())
                    {
                        data.Add(backend, rule, linesFirst, link);
                    }
                }
            }
        }

        return data;
    }

    /// <summary>一括の連鎖の削除の行の既知の失敗（参照される側の子の表を、対象から外したリレーションで参照する側より先に消す形）</summary>
    private static readonly KnownCaseLedger BulkDeleteLedger = new(
        EngineIds.GeneratedRuntime,
        [
            .. new[] { GridBackend.AdoSqlite, GridBackend.EfCoreSqlite }.SelectMany(backend =>
                new[]
                {
                    Pending(
                        backend,
                        nameof(GridForeignKeyRule.NoAction),
                        "GS2-3b（一括の連鎖の削除が断られる）",
                        "foreign-key"
                    ),
                    Pending(
                        backend,
                        nameof(GridForeignKeyRule.Cascade),
                        "GS2-3c（DB が連鎖で消した行を戻り値に数えない）",
                        "2 行"
                    ),
                }
            ),
        ]
    );

    private static KnownEntry Pending(
        GridBackend backend,
        string rule,
        string finding,
        string answer
    ) =>
        KnownCaseLedger.Case(
            BulkDeleteId($"{backend}", rule, linesFirst: true, nameof(SiblingLink.Excluded)),
            finding,
            "round2-fixes",
            answer
        );

    [Theory(
        DisplayName = "[保存の順] 一括の連鎖の削除は、子の表の並びと子どうしの参照に依らず、全部の行を消して数える"
    )]
    [MemberData(nameof(BulkDeletes))]
    public async Task BulkDelete_RemovesSiblingTables(
        string backend,
        string ruleName,
        bool linesFirst,
        string link
    )
    {
        using var world = new GridSiblingBackends(Enum.Parse<GridForeignKeyRule>(ruleName));
        var (answer, stored) = await world.DeleteInBulkAsync(
            Enum.Parse<GridBackend>(backend),
            linesFirst,
            Enum.Parse<SiblingLink>(link),
            TestContext.Current.CancellationToken
        );
        var id = BulkDeleteId(backend, ruleName, linesFirst, link);
        output.WriteLine($"{id}：{answer}・残り [{stored}]");
        BulkDeleteLedger.Run(id, () => $"{answer}・残り [{stored}]".Should().Be("3 行・残り []"));
    }

    private static string BulkDeleteId(string backend, string rule, bool linesFirst, string link) =>
        $"{backend}-{rule}-{(linesFirst ? "lines-first" : "shipments-first")}-{link}";

    /// <summary>通る順があるのに、インメモリと EF Core が断る組の集まりの既知の失敗（答えの種類ごと）</summary>
    /// <remarks>
    /// EF Core は 1 回の <c>SaveChanges</c> の文の順を自分で決めるので、QuickER 版の通す保存を断る組がある。
    /// 組の集まりを要約値で固定するので、断る組が増えても減っても入れ替わっても赤になる。
    /// </remarks>
    private static readonly KnownCaseLedger RefusalLedger = new(
        EngineIds.GeneratedRuntime,
        [
            Refused(
                GridBackend.EfCoreSqlite,
                "one-table",
                GridForeignKeyRule.Cascade,
                "circular",
                EfCoreOrder,
                "101 組 e61ddd0d64bb780b"
            ),
            Refused(
                GridBackend.EfCoreSqlite,
                "one-table",
                GridForeignKeyRule.Cascade,
                "no-row",
                EfCoreOrder,
                "216 組 8b5e2a4c38d2b1aa"
            ),
            Refused(
                GridBackend.EfCoreSqlite,
                "one-table",
                GridForeignKeyRule.Cascade,
                "unique",
                EfCoreOrder,
                "2 組 471cbd2400e62d7c"
            ),
            Refused(
                GridBackend.EfCoreSqlite,
                "one-table",
                GridForeignKeyRule.NoAction,
                "circular",
                EfCoreOrder,
                "60 組 99682d4bc08e240f"
            ),
            Refused(
                GridBackend.EfCoreSqlite,
                "one-table",
                GridForeignKeyRule.NoAction,
                "foreign-key",
                EfCoreOrder,
                "128 組 7f99212958894529"
            ),
            Refused(
                GridBackend.EfCoreSqlite,
                "one-table",
                GridForeignKeyRule.NoAction,
                "unique",
                EfCoreOrder,
                "2 組 471cbd2400e62d7c"
            ),
            Refused(
                GridBackend.EfCoreSqlite,
                "one-table",
                GridForeignKeyRule.SetNull,
                "circular",
                EfCoreOrder,
                "222 組 837fae0977685152"
            ),
            Refused(
                GridBackend.EfCoreSqlite,
                "one-table",
                GridForeignKeyRule.SetNull,
                "unique",
                EfCoreOrder,
                "76 組 79075c6b826a2825"
            ),
            Refused(
                GridBackend.EfCoreSqlite,
                "sibling-tables",
                GridForeignKeyRule.Cascade,
                "no-row",
                EfCoreOrder,
                "6 組 1bf046be7351a5d4"
            ),
            Refused(
                GridBackend.EfCoreSqlite,
                "sibling-tables",
                GridForeignKeyRule.NoAction,
                "foreign-key",
                EfCoreOrder,
                "6 組 1bf046be7351a5d4"
            ),
            Refused(
                GridBackend.InMemory,
                "one-table",
                GridForeignKeyRule.Cascade,
                "unique",
                "GS2-5（連鎖で消える行の名前）",
                "2 組 f79ee074a0296817"
            ),
        ]
    );

    private const string EfCoreOrder = "GS4-2（EF Core が、通る順のある保存を断る）";

    private static KnownEntry Refused(
        GridBackend backend,
        string tables,
        GridForeignKeyRule rule,
        string answer,
        string finding,
        string spread
    ) =>
        KnownCaseLedger.Case(
            RefusalId(backend, tables, rule, answer),
            finding,
            "round2-fixes",
            $"［{spread}］"
        );

    private static string RefusalId(
        GridBackend backend,
        string tables,
        GridForeignKeyRule rule,
        string answer
    ) => $"{backend}-{tables}-{rule}-{answer}";

    /// <summary>通る順があるのに断られた組の集まりが、既知の失敗の一覧と同じことを確かめる</summary>
    private static void AssertRefusals(
        string tables,
        GridForeignKeyRule rule,
        Dictionary<(GridBackend Backend, string Answer), KnownSpread> refused
    )
    {
        var problems = new List<string>();
        var answers = refused
            .Keys.Select(key => key.Answer)
            .Union(["unique", "foreign-key", "no-row", GridWorld.Circular]);

        foreach (var answer in answers.Order(StringComparer.Ordinal))
        {
            foreach (var backend in new[] { GridBackend.InMemory, GridBackend.EfCoreSqlite })
            {
                var spread = refused.GetValueOrDefault((backend, answer));
                var id = RefusalId(backend, tables, rule, answer);
                RefusalLedger.Run(
                    id,
                    () => Assert.True(spread.Count == 0, $"{id} ［{spread}］"),
                    problems
                );
            }
        }

        KnownCaseLedger.ThrowIfAny(problems);
    }

    /// <summary>組を 3 つの実装先で保存し、網の計画・店と違う所を集める</summary>
    private async Task CompareAsync(
        GridWorld world,
        string tables,
        GridForeignKeyRule rule,
        IEnumerable<GridCase> gridCases
    )
    {
        var mismatches = new Tally();
        var answers = new Tally();
        var refused = new Dictionary<(GridBackend Backend, string Answer), KnownSpread>();
        var cases = 0;

        foreach (var gridCase in gridCases)
        {
            cases++;
            var order = GridPlan.OrderOf(gridCase);
            var (outcome, row) = GridStore.Run(gridCase, rule, order);
            var kind = KindOf(gridCase, rule, order, outcome);

            foreach (var backend in Enum.GetValues<GridBackend>())
            {
                var save = await world.SaveAsync(
                    backend,
                    gridCase,
                    TestContext.Current.CancellationToken
                );
                answers.Add($"{kind} ｜ {backend}={save.Answer}", gridCase.Describe());
                // Before は、どの実装先も書く前に全部呼ぶ。After は、QuickER 版は 1 行書くたびに呼ぶので断られた行の手前で
                // 終わり、インメモリは一意制約を見る前に全部呼び、EF Core は全部の文が通った後に呼ぶ
                var written = backend switch
                {
                    GridBackend.AdoSqlite => save.IsAccepted
                        ? order
                        : order.TakeWhile(at => at != row),
                    GridBackend.InMemory => order,
                    _ => save.IsAccepted ? order : [],
                };

                if (!save.Before.SequenceEqual(order) || !save.After.SequenceEqual(written))
                {
                    mismatches.Add(
                        $"{backend}: フックの順（{save.Answer}）",
                        $"{gridCase.Describe()} ｜ 網 {Show(order)} ｜ Before {Show(save.Before)} ｜ After {Show(save.After)}"
                    );
                }

                if (backend == GridBackend.AdoSqlite)
                {
                    CompareWithStore(gridCase, order, outcome, save);
                }
                else if (!save.IsAccepted && kind != NothingFits)
                {
                    refused[(backend, save.Answer)] = refused
                        .GetValueOrDefault((backend, save.Answer))
                        .With(gridCase.Describe());
                }
                else if (
                    save.IsAccepted
                    && kind != NothingFits
                    && !HoldsWrittenValues(gridCase, save.Stored)
                )
                {
                    mismatches.Add(
                        $"{backend}: 通ったのに書いた値が残っていない",
                        $"{gridCase.Describe()} ｜ {save.Stored}"
                    );
                }
            }
        }

        output.WriteLine($"{rule}：{cases} 組・{_clock.ElapsedMilliseconds} ms");
        answers.Write(output);
        mismatches.Write(output);
        cases.Should().BePositive();
        mismatches.Counts.Should().BeEmpty();
        AssertRefusals(tables, rule, refused);

        void CompareWithStore(
            GridCase gridCase,
            IReadOnlyList<int> order,
            GridOutcome outcome,
            GridSave save
        )
        {
            // Lost は、どの文も受けた後に残った行の話なので、保存は通る
            var expected = outcome is GridOutcome.Accepted or GridOutcome.Lost
                ? GridSave.Accepted
                : GridStore.Fold(outcome);

            if (save.Answer != expected)
            {
                mismatches.Add(
                    $"AdoSqlite: 店 {expected}・実際 {save.Answer}",
                    $"{gridCase.Describe()} ｜ 順 {Show(order)}"
                );
                return;
            }

            if (!save.IsAccepted)
            {
                return;
            }

            var store = new GridStore(gridCase, rule);

            foreach (var at in order)
            {
                store.Execute(at);
            }

            if (store.Dump() != save.Stored)
            {
                mismatches.Add(
                    "AdoSqlite: 残った行",
                    $"{gridCase.Describe()} ｜ 店 {store.Dump()} ｜ 実際 {save.Stored}"
                );
            }
        }
    }

    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private static IEnumerable<GridCase> Cases() =>
        GraphSaveOrderGrid
            .All(2)
            .Concat(GraphSaveOrderGrid.All(3).Where((_, index) => index % Stride == 0))
            .Concat(GraphSaveOrderGrid.ChildrenMovingBelowTaker())
            .Concat(GraphSaveOrderGrid.MovingAwayFromTwoDeletedRows())
            .Concat(GraphSaveOrderGrid.TakingNameOfCascadedRow());

    /// <summary>組の種類（計画の順で通る・どの順も通らない・並べ替えれば通るときの原因）</summary>
    private static string KindOf(
        GridCase gridCase,
        GridForeignKeyRule rule,
        IReadOnlyList<int> order,
        GridOutcome outcome
    )
    {
        if (outcome == GridOutcome.Accepted)
        {
            return "計画の順で通る";
        }

        return GraphSaveOrderGridTests
            .Permutations([.. order])
            .Any(other => GridStore.Run(gridCase, rule, other).Outcome == GridOutcome.Accepted)
            ? string.Join(" + ", GridCauses.Of(gridCase, rule, order).Order())
            : NothingFits;
    }

    /// <summary>文を流した行が、保存の書いた値を持つか（消した行は無いか）</summary>
    private static bool HoldsWrittenValues(GridCase gridCase, string stored)
    {
        var rows = stored.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();

        return Enumerable
            .Range(0, gridCase.Rows.Count)
            .All(row =>
                gridCase.StatementOf(row) switch
                {
                    null => true,
                    GridStatement.Delete => rows.All(text =>
                        !text.StartsWith($"{row}:", StringComparison.Ordinal)
                    ),
                    _ => rows.Contains(
                        $"{row}:{gridCase.NameOf(row)}:{gridCase.Rows[row].Above}:{gridCase.Rows[row].Link}"
                    ),
                }
            );
    }

    private static string Show(IEnumerable<int> order) =>
        $"[{string.Join(',', order.Select(row => row + 1))}]";

    /// <summary>種類ごとの件数と最初の 1 件</summary>
    private sealed class Tally
    {
        private readonly Dictionary<string, string> _first = [];

        public Dictionary<string, int> Counts { get; } = [];

        public void Add(string kind, string example)
        {
            Counts[kind] = Counts.GetValueOrDefault(kind) + 1;
            _first.TryAdd(kind, example);
        }

        public void Write(ITestOutputHelper output)
        {
            foreach (var (kind, count) in Counts.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                output.WriteLine($"{kind}：{count} 件・例 {_first[kind]}");
            }
        }
    }
}
