using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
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

    [Theory(
        DisplayName = "[保存の順] 消す行の外部キーを手元で書き換えても、保存の答え・フックの順・残る行は変わらない"
    )]
    [InlineData(nameof(GridForeignKeyRule.NoAction))]
    [InlineData(nameof(GridForeignKeyRule.Cascade))]
    [InlineData(nameof(GridForeignKeyRule.SetNull))]
    public async Task Save_IgnoresChangedLinksOfDeletedRows(string ruleName)
    {
        var rule = Enum.Parse<GridForeignKeyRule>(ruleName);
        using var world = new GridBackends(rule);
        await CompareAnswersAsync(
            world,
            "changed-links",
            rule,
            Enum.GetValues<GridBackend>(),
            GraphSaveOrderGrid
                .DeletedRowsWithChangedLinks()
                .Select(changed => (changed.WithStoredLinksOfDeletedRows(), changed)),
            LinkFactorsOf
        );
    }

    /// <remarks>インメモリは名前の列の照合順序を持たないので流さない。</remarks>
    [Theory(
        DisplayName = "[保存の順] 大文字小文字を区別しない列では、取る名前の綴りが違っても、保存の答えとフックの順は変わらず、書いた綴りが残る"
    )]
    [InlineData(nameof(GridForeignKeyRule.NoAction))]
    [InlineData(nameof(GridForeignKeyRule.Cascade))]
    [InlineData(nameof(GridForeignKeyRule.SetNull))]
    public async Task Save_IgnoresCaseOfTakenNames(string ruleName)
    {
        var rule = Enum.Parse<GridForeignKeyRule>(ruleName);
        using var world = new GridBackends(rule, ignoresNameCase: true);
        await CompareAnswersAsync(
            world,
            "other-spelling",
            rule,
            [GridBackend.AdoSqlite, GridBackend.EfCoreSqlite],
            Cases()
                .Where(gridCase => gridCase.Rows.Any(row => row.Name == GridName.Taken))
                .Select(gridCase => (gridCase, gridCase with { TakesOtherSpelling = true })),
            SpellingFactorsOf
        );
    }

    /// <summary>手元の値か綴りだけが違う組の、既知の失敗（答えの違う組の集まりを要約値で固定する）</summary>
    /// <remarks>
    /// <para>EF Core 版は、削除だけの保存で保存先の外部キーを読まず、一意な値を綴りのまま比べて文を並べる。</para>
    /// <para>
    /// 7FC4 の、綴りをそろえれば通る 865 組は、<see cref="SpellingFactorsOf"/> の因子で説明できていない 193 組を含む（更新する行が
    /// 消す行の名前だけを取る組。NO ACTION 59・CASCADE 64・SET NULL 70）。親子と参照の因子は、まだ数えていない。
    /// </para>
    /// </remarks>
    private static readonly KnownCaseLedger SameAnswerLedger = new(
        EngineIds.GeneratedRuntime,
        [
            Different(
                "changed-links",
                GridForeignKeyRule.NoAction,
                "7FC2",
                "9 組 d48bcae93666cf09"
            ),
            Different("changed-links", GridForeignKeyRule.Cascade, "7FC2", "9 組 34dcb7550dc60170"),
            Different(
                "other-spelling",
                GridForeignKeyRule.NoAction,
                "7FC4",
                "825 組 1fdd03f0390bb3f6"
            ),
            Different(
                "other-spelling",
                GridForeignKeyRule.Cascade,
                "7FC4",
                "734 組 2950ce35a8362f13"
            ),
            Different(
                "other-spelling",
                GridForeignKeyRule.SetNull,
                "7FC4",
                "832 組 8febe404e09c8933"
            ),
        ]
    );

    private static KnownEntry Different(
        string level,
        GridForeignKeyRule rule,
        string finding,
        string spread
    ) =>
        KnownCaseLedger.Case(
            $"{GridBackend.EfCoreSqlite}-{level}-{rule}",
            finding,
            "グラフ保存の作り直しの区切り 3",
            $"［{spread}］"
        );

    /// <summary>
    /// 手元の値か綴りだけが違う 2 つの組を保存し、答え・フックの順・残る行が同じことを確かめる（通る組の違いを、因子ごとに数えて書き出す）
    /// </summary>
    /// <remarks>
    /// 比べる相手が同じ実装先の答えなので、値に依らない断り（EF Core が順を決められない組など）はここでは数えない。
    /// </remarks>
    private async Task CompareAnswersAsync(
        GridWorld world,
        string level,
        GridForeignKeyRule rule,
        IReadOnlyList<GridBackend> backends,
        IEnumerable<(GridCase Plain, GridCase Changed)> pairs,
        Func<GridCase, string> factorsOf
    )
    {
        var answers = new Tally();
        var factors = new SortedDictionary<string, (int Accepted, int Different)>(
            StringComparer.Ordinal
        );
        var different = new Dictionary<GridBackend, KnownSpread>();

        foreach (var (plain, changed) in pairs)
        {
            foreach (var backend in backends)
            {
                var expected = await world.SaveAsync(
                    backend,
                    plain,
                    TestContext.Current.CancellationToken
                );
                var actual = await world.SaveAsync(
                    backend,
                    changed,
                    TestContext.Current.CancellationToken
                );
                var isSame =
                    TextOf(expected, StoredOf(changed, expected)) == TextOf(actual, actual.Stored);
                answers.Add(
                    $"{backend}：{expected.Answer} → {actual.Answer}{(isSame ? "" : "（違う）")}",
                    $"{changed.Describe()} ｜ {TextOf(expected, expected.Stored)} → {TextOf(actual, actual.Stored)}"
                );

                if (expected.IsAccepted)
                {
                    var factor = $"{backend}：{factorsOf(changed)}";
                    var (acceptedCount, differentCount) = factors.GetValueOrDefault(factor);
                    factors[factor] = (acceptedCount + 1, differentCount + (isSame ? 0 : 1));
                }

                if (!isSame)
                {
                    different[backend] = different
                        .GetValueOrDefault(backend)
                        .With($"{changed.Describe()} ｜ {TextOf(actual, actual.Stored)}");
                }
            }
        }

        output.WriteLine($"{level}・{rule}・{_clock.ElapsedMilliseconds} ms");
        answers.Write(output);

        foreach (var (factor, counts) in factors)
        {
            output.WriteLine(
                $"因子 {factor}：通る {counts.Accepted} 組のうち、違う {counts.Different} 組"
            );
        }

        // どの実装先も、通る保存を比べている（断られる組だけでは、値の違いが現れない）
        backends
            .Should()
            .OnlyContain(backend =>
                answers.Counts.Keys.Any(kind =>
                    kind.StartsWith($"{backend}：{GridSave.Accepted} →", StringComparison.Ordinal)
                )
            );
        var problems = new List<string>();

        foreach (var backend in backends)
        {
            var spread = different.GetValueOrDefault(backend);
            var id = $"{backend}-{level}-{rule}";
            SameAnswerLedger.Run(
                id,
                () => Assert.True(spread.Count == 0, $"{id} ［{spread}］"),
                problems
            );
        }

        KnownCaseLedger.ThrowIfAny(problems);

        static string TextOf(GridSave save, string stored) =>
            $"{save.Answer} Before {Show(save.Before)} After {Show(save.After)} 残り [{stored}]";
    }

    /// <summary>手元の外部キーを書き換えて消す行の因子（保存先で指す行の並び・手元の外部キー・印・置き場所）</summary>
    private static string LinkFactorsOf(GridCase changed)
    {
        var index = Enumerable
            .Range(0, changed.Rows.Count)
            .Single(at => changed.Rows[at].StoredLink >= 0);
        var row = changed.Rows[index];
        var link =
            row.Link < 0 ? "なし"
            : changed.IsDeleted(row.Link) ? "別の消す行"
            : "変更なしの行";
        return $"指される行が{(row.StoredLink < index ? "先" : "後")}・手元の参照={link}・印={row.State}・{(row.Above < 0 ? "根" : "消す行の下")}";
    }

    /// <summary>ほかの行の名前を取って残る行の因子（取る行の印・持ち主の操作・持ち主の並び）</summary>
    private static string SpellingFactorsOf(GridCase changed)
    {
        var takers = Enumerable
            .Range(0, changed.Rows.Count)
            .Where(index => !changed.IsDeleted(index) && changed.WritesOtherSpelling(index))
            .Select(index =>
            {
                var owner = changed.Rows[index].TakenFrom;
                var ownerKind = changed.IsDeleted(owner)
                    ? "消す行"
                    : changed.Rows[owner].State.ToString();
                return $"{changed.Rows[index].State} が{(owner < index ? "先" : "後")}の {ownerKind} の名前を取る";
            })
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();
        return takers.Length == 0 ? "取る行も消える" : string.Join(" + ", takers);
    }

    /// <summary>違う綴りで名前を書く行に印を付けた、残る行の期待</summary>
    private static string StoredOf(GridCase changed, GridSave expected)
    {
        if (!expected.IsAccepted)
        {
            return expected.Stored;
        }

        return string.Join(
            ' ',
            expected
                .Stored.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(text =>
                {
                    var values = text.Split(':');
                    var row = int.Parse(values[0], CultureInfo.InvariantCulture);

                    if (!changed.IsDeleted(row) && changed.WritesOtherSpelling(row))
                    {
                        values[1] += "^";
                    }

                    return string.Join(':', values);
                })
        );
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
