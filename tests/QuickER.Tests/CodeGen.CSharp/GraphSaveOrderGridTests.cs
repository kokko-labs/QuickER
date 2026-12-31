using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using QuickER.Runtime;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary><see cref="GraphSavePlan"/> が決める文の順を、行の操作 × 親と元の親 × 名前の受け渡し × 外部キーの規則の総当たりで検証するテストクラス</summary>
/// <remarks>
/// <para>
/// 表明は 1 つ：計画の順を断る店（<see cref="GridStore"/>）が、同じ文の別の並びをどれか受けるなら、計画が順を間違えている。
/// どの並びも断る組は 1 回では保存できない保存なので、数えるだけにする。
/// </para>
/// <para>
/// 断られた順の原因は組のデータと順だけから決め（<see cref="GridCauses"/>）、既知の失敗の一覧
/// （<see cref="GraphSaveOrderGridKnownFailures"/>）と照合する。
/// </para>
/// </remarks>
public sealed class GraphSaveOrderGridTests(ITestOutputHelper output)
{
    /// <summary>SQLite と突き合わせる 3 行の組の間隔（素数にして、組を作る順の周期と重ねない）</summary>
    private const int SqliteStride = 211;

    [Fact(DisplayName = "[保存の順] 3 行までの全部の組で、通る並びがあるなら計画の順も通る")]
    public void Order_FitsWheneverSomeOrderFits()
    {
        using var tally = new Tally(GraphSaveOrderGridKnownFailures.AllRows);

        foreach (
            var gridCase in GraphSaveOrderGrid
                .All(2)
                .Concat(GraphSaveOrderGrid.All(3))
                .Concat(GraphSaveOrderGrid.ChildrenMovingBelowTaker())
                .Concat(GraphSaveOrderGrid.MovingAwayFromTwoDeletedRows())
                .Concat(GraphSaveOrderGrid.LeavingCascadedRow())
                .Concat(GraphSaveOrderGrid.LeavingRingOfDeletedRows())
        )
        {
            tally.Add(gridCase, seed: null);
        }

        tally.WriteSummary(output);
        tally.AssertNotVacuous();
        var known = GraphSaveOrderGridKnownFailures.Set.Classify(
            tally.Failures,
            ownsScope: scope => scope == GraphSaveOrderGridKnownFailures.AllRows
        );
        tally.WriteKnown(known, output);
        known.AssertClean("グラフ保存の書く順（3 行までの全部）", tally.Report);
        tally.AssertSpreads(known, GraphSaveOrderGridKnownFailures.AllRowsSpreads);

        var coverage = tally.Coverage.Report();
        coverage.WriteSummary(output);
        coverage.AssertGaps(
            CoverageGap.Set(EngineIds.GeneratedRuntime, []),
            GraphSaveOrderGridKnownFailures.AllRows,
            output: output
        );
    }

    [Theory(
        DisplayName = "[保存の順] 決まった集まりの 4 行の組の全部で、通る並びがあるなら計画の順も通る"
    )]
    [InlineData(GraphSaveOrderGridKnownFailures.LeavingRows)]
    [InlineData(GraphSaveOrderGridKnownFailures.HandoverRows)]
    public void Order_FitsWheneverSomeOrderFits_HandoversAcrossRows(string scope)
    {
        using var tally = new Tally(scope);

        foreach (
            var gridCase in scope == GraphSaveOrderGridKnownFailures.LeavingRows
                ? GraphSaveOrderGrid.LeavingAnotherRowThanTheReleaser()
                : GridSiblingBackends.HandoverCases()
        )
        {
            tally.Add(gridCase, seed: null);
        }

        tally.WriteSummary(output);
        GraphSaveOrderGridKnownFailures
            .Set.Classify(tally.Failures, ownsScope: owned => owned == scope)
            .AssertClean($"グラフ保存の書く順（{scope}）", tally.Report);
    }

    [Fact(DisplayName = "[保存の順] 乱数の 4 行の組で、通る並びがあるなら計画の順も通る")]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    public void Order_FitsWheneverSomeOrderFits_FourRows()
    {
        var plan = SeedSource.Resolve(GraphSaveOrderGrid.Seeds);
        plan.WriteWarnings(output);
        using var tally = new Tally(GraphSaveOrderGridKnownFailures.RandomRows, plan);

        foreach (var seed in plan.Seeds)
        {
            foreach (var gridCase in GraphSaveOrderGrid.CasesOf(seed))
            {
                tally.Add(gridCase, seed);
            }
        }

        tally.WriteSummary(output);
        var known = GraphSaveOrderGridKnownFailures.Set.Classify(
            tally.Failures,
            plan,
            ownsScope: scope => scope == GraphSaveOrderGridKnownFailures.RandomRows
        );
        tally.WriteKnown(known, output);
        known.AssertClean("グラフ保存の書く順（乱数の 4 行）", tally.Report);

        if (plan is { IsDefaultCount: true, Profile: EngineProfile.Regular })
        {
            tally.AssertSpreads(known, GraphSaveOrderGridKnownFailures.RandomRowsSpreads);
        }
    }

    [Fact(
        DisplayName = "[保存の順] 判定役の店は、文ごとの受け・断りと残る行が、実物の SQLite と一致する"
    )]
    public void Store_AnswersLikeSqlite()
    {
        var cases = GraphSaveOrderGrid
            .All(2)
            .Concat(GraphSaveOrderGrid.All(3).Where((_, index) => index % SqliteStride == 0))
            .ToList();
        var seen = new Dictionary<(GridForeignKeyRule Rule, GridOutcome Outcome), int>();

        foreach (var rule in Enum.GetValues<GridForeignKeyRule>())
        {
            using var sqlite = new SqliteGrid(rule);

            foreach (var gridCase in cases)
            {
                foreach (var order in Permutations(gridCase.StatementRows()))
                {
                    var store = new GridStore(gridCase, rule);
                    sqlite.Begin(gridCase);

                    foreach (var row in order)
                    {
                        var expected = sqlite.Execute(gridCase, row);
                        var actual = store.Execute(row);
                        seen[(rule, actual)] = seen.GetValueOrDefault((rule, actual)) + 1;
                        GridStore
                            .Fold(actual)
                            .Should()
                            .Be(
                                expected,
                                "{0} {1} の {2} の文 {3}",
                                rule,
                                Show(order),
                                row + 1,
                                gridCase.Describe()
                            );

                        if (actual != GridOutcome.Accepted)
                        {
                            break;
                        }
                    }

                    store
                        .Dump()
                        .Should()
                        .Be(sqlite.Dump(), "{0} {1} {2}", rule, Show(order), gridCase.Describe());
                    sqlite.Rollback();
                }
            }
        }

        // どの規則でも、店の答えの種類がどれも出ていなければ、突き合わせがその規則を見ていない
        foreach (var rule in Enum.GetValues<GridForeignKeyRule>())
        {
            GridOutcome[] expected =
            [
                GridOutcome.Accepted,
                GridOutcome.DuplicateName,
                GridOutcome.MissingReference,
                rule switch
                {
                    GridForeignKeyRule.NoAction => GridOutcome.StillReferenced,
                    GridForeignKeyRule.Cascade => GridOutcome.MissingRow,
                    _ => GridOutcome.Accepted,
                },
            ];
            expected.Where(outcome => !seen.ContainsKey((rule, outcome))).Should().BeEmpty();
        }

        output.WriteLine(
            $"{cases.Count} 組："
                + string.Join(" / ", seen.Select(pair => $"{pair.Key}={pair.Value}"))
        );
    }

    /// <summary>文を流す行</summary>
    /// <summary>行の並べ方の全部</summary>
    internal static IEnumerable<int[]> Permutations(int[] items) =>
        items.Length <= 1
            ? [items]
            : items.SelectMany(item =>
                Permutations([.. items.Where(other => other != item)])
                    .Select(rest => (int[])[item, .. rest])
            );

    private static string Show(IEnumerable<int> order) =>
        $"[{string.Join(',', order.Select(row => (row + 1).ToString(CultureInfo.InvariantCulture)))}]";

    /// <summary>流した組の数え上げと、断られた順の種類（規則・答え・原因の組）ごとの件数と最初の 1 件</summary>
    /// <remarks>断られた順は数万件あるので、1 件ずつは持たない。</remarks>
    private sealed class Tally(string scope, SeedPlan? plan = null) : IDisposable
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly SaveAnswerLog _answers = SaveAnswerLog.Open($"order-{scope}");
        private readonly HashSet<string> _observed = [];
        private readonly int[] _fits = new int[3];
        private readonly int[] _impossible = new int[3];
        private readonly int[] _refused = new int[3];
        private int _cases;
        private int _refusedReferences;

        private readonly Dictionary<string, KnownSpread> _counts = [];
        private readonly List<EngineFailure> _failures = [];

        /// <summary>種類ごとの最初の 1 件</summary>
        public IReadOnlyList<EngineFailure> Failures => _failures;

        public EngineReport Report { get; } = new(EngineIds.GeneratedRuntime);

        public CoverageCounter Coverage { get; } = new(GraphSaveOrderGridDimensions.Table);

        /// <summary>1 組を、外部キーの規則ごとに確かめる</summary>
        public void Add(GridCase gridCase, int? seed)
        {
            _cases++;
            var order = GridPlan.OrderOrRefusalOf(gridCase);

            if (order is null != gridCase.NamesDeletedRowAnew())
            {
                Assert.Fail(
                    $"書く前に断るのは、書く行が、同じ保存で消す行を新しく指すときだけ：{gridCase.Describe()} ｜ {(order is null ? "断った" : "断らない")}"
                );
            }

            order
                ?.Order()
                .Should()
                .Equal(gridCase.StatementRows(), "計画は文を流す行をちょうど 1 回ずつ並べる");

            var levels = GraphSaveOrderGridDimensions.Assign(gridCase);

            if (_observed.Add(string.Join('|', levels.Values)))
            {
                foreach (var rule in Enum.GetValues<GridForeignKeyRule>())
                {
                    Coverage.Observe(GraphSaveOrderGridDimensions.WithRule(levels, rule));
                }
            }

            if (order is null)
            {
                AddRefused(gridCase);
                return;
            }

            foreach (var rule in Enum.GetValues<GridForeignKeyRule>())
            {
                var (outcome, row) = GridStore.Run(gridCase, rule, order);

                if (outcome == GridOutcome.Accepted)
                {
                    _fits[(int)rule]++;
                    WriteAnswer("");
                    continue;
                }

                if (outcome == GridOutcome.Lost && !gridCase.NamesDeletedRowFromBefore())
                {
                    Assert.Fail(
                        $"行が消える・外部キーが空になるのは、消す行を前から指していたときだけ：{rule}・{gridCase.Describe()} ｜ {Show(order)}"
                    );
                }

                var fitting = Permutations([.. order])
                    .FirstOrDefault(other =>
                        GridStore.Run(gridCase, rule, other).Outcome == GridOutcome.Accepted
                    );
                WriteAnswer(fitting is null ? "どの順も通らない" : $"{Show(fitting)} なら通る");

                if (fitting is null)
                {
                    _impossible[(int)rule]++;
                    continue;
                }

                _refused[(int)rule]++;
                var cause = GridCauses.Of(gridCase, rule, order, outcome);
                var signature = $"{rule} {outcome}: {cause}";
                _counts[signature] = _counts
                    .GetValueOrDefault(signature)
                    .With($"{signature}|{gridCase.Describe()}|{Show(order)}|{row + 1}");

                if (_counts[signature].Count > 1)
                {
                    continue;
                }

                var failure = new EngineFailure(
                    scope,
                    signature,
                    $"{gridCase.Describe()} ｜ 期待：{Show(fitting)} の順なら通る ｜ 実際：{Show(order)} の順は {row + 1} の {gridCase.StatementOf(row)} で {outcome}",
                    seed,
                    new GridRefusal(gridCase, rule, cause)
                );
                _failures.Add(failure);
                Report.Add(
                    failure,
                    seed is { } value ? plan!.ReproductionFor(value) : "同じテストを流す（決定的）"
                );

                void WriteAnswer(string note) =>
                    _answers.Write(() =>
                        (
                            $"{rule}｜{gridCase.Describe()}",
                            outcome == GridOutcome.Accepted ? $"{outcome}" : $"{outcome} {row + 1}",
                            Show(order),
                            note
                        )
                    );
            }
        }

        /// <summary>書く前に断る組には、通る順が無いことを確かめる</summary>
        private void AddRefused(GridCase gridCase)
        {
            foreach (var rule in Enum.GetValues<GridForeignKeyRule>())
            {
                _refusedReferences++;

                if (
                    Permutations(gridCase.StatementRows())
                        .FirstOrDefault(order =>
                            GridStore.Run(gridCase, rule, order).Outcome == GridOutcome.Accepted
                        ) is
                    { } fitting
                )
                {
                    Assert.Fail(
                        $"通る順がある保存は断らない：{rule}・{gridCase.Describe()} ｜ {Show(fitting)} なら通る"
                    );
                }

                _answers.Write(() =>
                    ($"{rule}｜{gridCase.Describe()}", "RefusedReference", "[]", "どの順も通らない")
                );
            }
        }

        public void Dispose() => _answers.Dispose();

        /// <summary>どの規則でも、通る組・通らない組・並べ替えれば通る組が出たことを確かめる</summary>
        public void AssertNotVacuous()
        {
            _fits.Should().OnlyContain(count => count > 0);
            _impossible.Should().OnlyContain(count => count > 0);
        }

        public void WriteSummary(ITestOutputHelper output) =>
            output.WriteLine(
                $"組 {_cases}・通る {string.Join(',', _fits)}・どの順も通らない {string.Join(',', _impossible)}・並べ替えれば通る {string.Join(',', _refused)}（NoAction,Cascade,SetNull）・書く前に断る {_refusedReferences}・{_clock.ElapsedMilliseconds} ms"
            );

        /// <summary>項目ごとの件数と最初の 1 件を書く</summary>
        public void WriteKnown(KnownReport known, ITestOutputHelper output)
        {
            foreach (var group in known.Matched.GroupBy(match => match.Entry.Finding))
            {
                var answers = group
                    .GroupBy(match =>
                        match.Failure.Signature[..match.Failure.Signature.IndexOf(':')]
                    )
                    .Select(answer => (answer.Key, Count: answer.Sum(CountOf)))
                    .OrderByDescending(answer => answer.Count)
                    .Select(answer => $"{answer.Key}={answer.Count}");
                output.WriteLine(
                    $"{group.Key}：{group.Sum(CountOf)} 件（{string.Join(", ", answers)}）・例 {group.First().Failure.Detail}"
                );
            }
        }

        /// <summary>項目ごとに当たった組の集まりが、宣言と同じことを確かめる</summary>
        public void AssertSpreads(
            KnownReport known,
            IReadOnlyDictionary<string, string> declared
        ) => KnownSpread.AssertDeclared(known.Matched, _counts, declared);

        private int CountOf(KnownMatchResult match) => _counts[match.Failure.Signature].Count;
    }

    /// <summary>網の表を持つメモリ内の SQLite（判定役の店の規則を確かめる相手）</summary>
    private sealed class SqliteGrid : IDisposable
    {
        private const int UniqueViolation = 2067;
        private const int ForeignKeyViolation = 787;

        private readonly SqliteConnection _connection = new("Data Source=:memory:");
        private readonly Dictionary<string, SqliteCommand> _commands = [];

        public SqliteGrid(GridForeignKeyRule rule)
        {
            _connection.Open();
            var action = rule switch
            {
                GridForeignKeyRule.NoAction => "NO ACTION",
                GridForeignKeyRule.Cascade => "CASCADE",
                GridForeignKeyRule.SetNull => "SET NULL",
                _ => throw new InvalidOperationException($"知らない規則 {rule}"),
            };
            Run("PRAGMA foreign_keys = ON");
            Run(
                "CREATE TABLE grid_rows (row_id INTEGER PRIMARY KEY, name INTEGER NOT NULL UNIQUE, "
                    + $"above_id INTEGER REFERENCES grid_rows (row_id) ON DELETE {action}, "
                    + $"link_id INTEGER REFERENCES grid_rows (row_id) ON DELETE {action})"
            );
        }

        /// <summary>保存の前の行を入れる（参照は、全部の行を入れてから付ける）</summary>
        public void Begin(GridCase gridCase)
        {
            Run("BEGIN");

            foreach (var withReferences in new[] { false, true })
            {
                for (var row = 0; row < gridCase.Rows.Count; row++)
                {
                    if (gridCase.Rows[row] is not { IsStored: true } stored)
                    {
                        continue;
                    }

                    if (withReferences)
                    {
                        Run(
                            "UPDATE grid_rows SET above_id = $a, link_id = $b WHERE row_id = $c",
                            stored.StoredAbove,
                            stored.StoredLink,
                            row
                        );
                    }
                    else
                    {
                        Run("INSERT INTO grid_rows (row_id, name) VALUES ($a, $b)", row, row);
                    }
                }
            }
        }

        public void Rollback() => Run("ROLLBACK");

        /// <summary>保存が行に流す文を 1 つ流し、答えの種類を返す</summary>
        public string Execute(GridCase gridCase, int row)
        {
            var written = gridCase.Rows[row];

            try
            {
                switch (gridCase.StatementOf(row))
                {
                    case GridStatement.Delete:
                        Run("DELETE FROM grid_rows WHERE row_id = $a", row);
                        return "accepted";
                    case GridStatement.Insert:
                        Run(
                            "INSERT INTO grid_rows (name, above_id, link_id, row_id) VALUES ($a, $b, $c, $d)",
                            gridCase.NameOf(row),
                            written.Above,
                            written.Link,
                            row
                        );
                        return "accepted";
                    default:
                        return
                            Run(
                                "UPDATE grid_rows SET name = $a, above_id = $b, link_id = $c WHERE row_id = $d",
                                gridCase.NameOf(row),
                                written.Above,
                                written.Link,
                                row
                            ) == 0
                            ? "no-row"
                            : "accepted";
                }
            }
            catch (SqliteException ex) when (ex.SqliteExtendedErrorCode == UniqueViolation)
            {
                return "unique";
            }
            catch (SqliteException ex) when (ex.SqliteExtendedErrorCode == ForeignKeyViolation)
            {
                return "foreign-key";
            }
        }

        /// <summary>残っている行を <see cref="GridStore.Dump"/> と同じ形で書く</summary>
        public string Dump()
        {
            using var reader = Command(
                    "SELECT row_id, name, IFNULL(above_id, -1), IFNULL(link_id, -1) FROM grid_rows ORDER BY row_id"
                )
                .ExecuteReader();
            var rows = new List<string>();

            while (reader.Read())
            {
                rows.Add(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{reader.GetInt32(0)}:{reader.GetInt32(1)}:{reader.GetInt32(2)}:{reader.GetInt32(3)}"
                    )
                );
            }

            return string.Join(" ", rows);
        }

        public void Dispose()
        {
            foreach (var command in _commands.Values)
            {
                command.Dispose();
            }

            _connection.Dispose();
        }

        /// <summary>文を流して、変わった行の数を返す（負の番号は NULL）</summary>
        private int Run(string sql, params int[] values)
        {
            var command = Command(sql);

            for (var index = 0; index < values.Length; index++)
            {
                var name = "$" + (char)('a' + index);
                object value = values[index] < 0 ? DBNull.Value : values[index];

                if (command.Parameters.Contains(name))
                {
                    command.Parameters[name].Value = value;
                }
                else
                {
                    command.Parameters.AddWithValue(name, value);
                }
            }

            return command.ExecuteNonQuery();
        }

        private SqliteCommand Command(string sql)
        {
            if (!_commands.TryGetValue(sql, out var command))
            {
                command = _connection.CreateCommand();
                command.CommandText = sql;
                _commands.Add(sql, command);
            }

            return command;
        }
    }
}
