using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Provider;
using QuickER.Provider.Sync.Steps;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>同期が途中で断られたときに、利用者の制約・値が知らされずに失われないことを検証するテストクラス（DB に触れない）</summary>
public sealed partial class SyncLossMatrixTests(ITestOutputHelper output)
{
    /// <summary>行列の全部の組の結果（クラスの中で 1 度だけ作る）</summary>
    private static readonly Lazy<IReadOnlyList<SyncLossOutcome>> Outcomes = new(() =>
        [.. SyncLossMatrix.Cases().Select(SyncLossMatrix.Run)]
    );

    /// <summary>型の綴りの全部の組の結果（クラスの中で 1 度だけ作る）</summary>
    private static readonly Lazy<
        IReadOnlyList<(SyncTypeSpelling Spelling, SyncLossOutcome Outcome)>
    > Spellings = new(() =>
        [.. SyncTypeSpellings.All.Select(spelling => (spelling, SyncTypeSpellings.Run(spelling)))]
    );

    [Fact(
        DisplayName = "[同期の消失の行列] 外してから付け直すまでに断られうる文があれば、計画が制約を名指しする"
    )]
    public void Matrix_NamesEveryConstraintThatCanBeLost()
    {
        var counter = new CoverageCounter(SyncLossDimensions.Table);

        foreach (var outcome in Outcomes.Value)
        {
            SyncLossDimensions.Observe(counter, outcome.Case);
        }

        var observed = SyncLossKnownFailures.Observe(
            SyncLossKnownFailures.Matrix,
            Outcomes.Value.SelectMany(o => o.Losses.Select(loss => (o.Case.Id, loss)))
        );
        output.WriteLine($"cases {Outcomes.Value.Count}, units {observed.Count}");
        var report = counter.Report();
        report.WriteSummary(output);
        SyncLossKnownFailures.Assert(SyncLossKnownFailures.Matrix, observed);
        report.AssertGaps(SyncLossDimensions.Gaps, SyncLossDimensions.Scope, output: output);
    }

    [Fact(
        DisplayName = "[同期の消失の行列] 実 DB で流す組の判定は、流す前の知らせに無い制約の消失を食い違いにする"
    )]
    public void Replay_ReportsALossTheNoticeDoesNotName()
    {
        var notices = Outcomes
            .Value.Where(o => SyncLossReplay.Cases(o.Case.Dialect).Contains(o.Case))
            .Select(o =>
                (
                    o.Case,
                    Notices: SyncDetachNoticeText.Of(
                        o.Case.Dialect,
                        SyncLossMatrix.Build(o.Case).World,
                        o.Plan
                    )
                )
            )
            .Where(o => SyncLossReplay.Notices(o.Notices, o.Case))
            .ToList();
        notices.Select(o => o.Case.Victim).Distinct().Should().HaveCountGreaterThan(2);

        foreach (var (c, drops) in notices)
        {
            // 消えうる制約の知らせだけを 1 つずつ外すと、残りの知らせではその消失を説明できない
            var others = drops.Where(d => !SyncLossReplay.Notices([d], c)).ToList();
            others.Should().HaveCount(drops.Count - 1, c.Id);
            Result(lost: true, SyncLossReplay.Notices(drops, c)).IsMismatch.Should().BeFalse(c.Id);
            Result(lost: true, SyncLossReplay.Notices(others, c)).IsMismatch.Should().BeTrue(c.Id);
        }

        Result(lost: false, noticed: false).IsMismatch.Should().BeFalse();
        Result(lost: false, noticed: true, unnamed: true).IsMismatch.Should().BeTrue();

        static SyncLossReplayResult Result(bool lost, bool noticed, bool unnamed = false) =>
            new("refused", lost, noticed, unnamed, [], []);
    }

    [Fact(
        DisplayName = "[同期の消失の行列] どの値も入ると確かめていない型の変え方なら、計画が制約を名指しする"
    )]
    public void Spellings_NameTheForeignKeyUnlessTheChangeIsMeasured()
    {
        var results = Spellings.Value;
        var observed = SyncLossKnownFailures.Observe(
            SyncLossKnownFailures.Spellings,
            results.SelectMany(r => r.Outcome.Losses.Select(loss => (r.Spelling.Id, loss)))
        );
        var shapes = results
            .Where(r => r.Outcome.Losses.Count > 0)
            .Select(r => (r.Spelling.Dialect, r.Spelling.Shape))
            .Distinct()
            .Count();
        output.WriteLine(
            $"spellings {results.Count}, red {observed.Sum(o => o.Cases.Count)}, shapes {shapes}"
        );
        SyncLossKnownFailures.Assert(SyncLossKnownFailures.Spellings, observed);
    }

    [Fact(
        DisplayName = "[同期の消失の行列] 長さか桁を書く形の綴りは、値の違う 2 つ以上を持つ（1 つだけだと、同じ形のまま長さだけを変える組が作られない）"
    )]
    public void Spellings_HaveTwoLengthsPerForm() =>
        SyncTypeSpellings
            .All.SelectMany(s =>
                new[] { s.From, s.To }.OfType<string>().Select(type => (s.Dialect, Type: type))
            )
            .Distinct()
            .Select(s => (s.Dialect, s.Type, Form: SyncPassingStatements.ShapeOf(s.Type)))
            .Where(s =>
                s.Type.Contains('(')
                && !s.Type.Contains('\'')
                && !s.Form.EndsWith("over the limit", StringComparison.Ordinal)
                // 表示幅は 1 だけが意味を持つ（真偽値の型）
                && s.Type != "tinyint(1)"
            )
            .GroupBy(s => (s.Dialect, s.Form), s => s.Type)
            .Where(g => g.Distinct().Count() < 2)
            .Select(g => $"{g.Key.Dialect}: {g.First()}")
            .Should()
            .BeEmpty();

    [Fact(
        DisplayName = "[同期の消失の行列] 型の変え方の形は、どの値も入る変え方と、入らない値がある変え方を 1 つにまとめない"
    )]
    public void Shapes_DoNotMixAcceptedAndRefusedChanges() =>
        string.Join('\n', SyncPassingStatements.AmbiguousShapes).Should().BeEmpty();

    [Fact(DisplayName = "[同期の消失の行列] 計画の文の型の全部に、通ると言い切れるかの答えがある")]
    public void EveryStepType_HasAnAnswer() =>
        typeof(SyncStep)
            .Assembly.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(SyncStep)) && !type.IsAbstract)
            .Should()
            .BeEquivalentTo(SyncPassingStatements.KnownSteps);

    [Fact(
        DisplayName = "[同期の消失の行列] 計画の文の型の全部に、DB の定義を何回変えるかの答えがある（2 回以上なら、文の途中で止まる位置を網が足す）"
    )]
    public void EveryStepType_DeclaresHowOftenItChangesTheDatabase() =>
        typeof(SyncStep)
            .Assembly.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(SyncStep)) && !type.IsAbstract)
            .Should()
            .BeEquivalentTo(SyncStatementChanges.Counts.Keys);

    [Fact(
        DisplayName = "[同期の消失の行列] 文だけを流す行の全部に、一覧が宣言どおりの答えを返す（計画が作らない文も）"
    )]
    public void EveryStatementRow_IsAnsweredAsDeclared()
    {
        SyncStatementRows.All.Select(row => row.Id).Should().OnlyHaveUniqueItems();
        SyncStatementRows
            .All.Select(row => $"{row.Id} | {Key(row)}")
            .Should()
            .Equal(
                SyncStatementRows.All.Select(row =>
                    $"{row.Id} | {Key(row) with { Answer = row.Answer, Reason = row.Reason }}"
                )
            );
    }

    [Fact(
        DisplayName = "[同期の消失の行列] 答えの一覧の全部の組に文だけを流す行が在り、行列が出した組は「行列」の印とちょうど一致する"
    )]
    public void EveryAnswer_HasARow_AndTheMatrixMarkIsExact()
    {
        SyncStatementRows
            .All.Select(Key)
            .Distinct()
            .Should()
            .BeEquivalentTo(SyncPassingStatements.Answers.Keys);
        // 行の無い型の変え方は、計画が名指しすれば答えを持たないままでよいので、印と比べない（名指しの無い形は、型の綴りの総当たりが赤にする）
        var seen = Outcomes
            .Value.Concat(Spellings.Value.Select(s => s.Outcome))
            .SelectMany(o => o.Verdicts)
            .Where(key => key.Reason != SyncPassingStatements.TypeSpellingReason)
            .ToHashSet();
        var marked = SyncPassingStatements
            .Answers.Where(pair =>
                pair.Value == SyncPassingStatements.SeenInMatrix
                && pair.Key.Reason != SyncPassingStatements.TypeSpellingReason
            )
            .Select(pair => pair.Key)
            .ToHashSet();
        string.Join(
                '\n',
                [
                    .. seen.Except(marked).Select(key => $"行列に出たのに印が無い: {key}"),
                    .. marked.Except(seen).Select(key => $"印が在るのに行列に出ない: {key}"),
                ]
            )
            .Should()
            .BeEmpty();
    }

    [Fact(
        DisplayName = "[同期の消失の行列] 実 DB で流した行の答えが、「通る」「必ず断られる」の宣言と食い違わない"
    )]
    public void MeasuredRows_AgreeWithTheDeclaredAnswers()
    {
        var rows = SyncStatementRows.All.ToDictionary(row => row.Id, StringComparer.Ordinal);
        SyncPassingStatements.Measured.Keys.Should().BeSubsetOf(rows.Keys);
        SyncPassingStatements
            .Measured.Where(pair =>
                rows[pair.Key].Answer switch
                {
                    StatementAnswer.Passes => pair.Value != SyncStatementRunner.Committed,
                    StatementAnswer.Refused => pair.Value == SyncStatementRunner.Committed,
                    _ => false,
                }
            )
            .Should()
            .BeEmpty();
        // 「通る」「必ず断られる」は、組の行の全部を実 DB で流して初めて言える（読みだけの答えは Unmeasured にする）
        SyncPassingStatements
            .Answers.Keys.Where(key =>
                key.Answer is StatementAnswer.Passes or StatementAnswer.Refused
                && !SyncPassingStatements.AllRowsAnswered(
                    key,
                    committed: key.Answer == StatementAnswer.Passes,
                    SyncPassingStatements.Measured
                )
            )
            .Should()
            .BeEmpty();
        var measured = SyncPassingStatements.Measured.Keys.Select(id => Key(rows[id])).ToHashSet();
        output.WriteLine(
            $"rows {rows.Count}, measured {SyncPassingStatements.Measured.Count}, answers without a measured row: "
                + string.Join(
                    ", ",
                    SyncPassingStatements
                        .Answers.Keys.Where(key => !measured.Contains(key))
                        .GroupBy(key => key.Answer)
                        .Select(g => $"{g.Key} {g.Count()}")
                )
        );
    }

    [Fact(
        DisplayName = "[同期の消失の行列] 組の行の全部が記録に在って同じ側のときだけ、その組の答えを確かめたとみなす（1 本抜く・1 本だけ逆の側だと、その組だけが外れ、走査も打ち切らない）"
    )]
    public void AllRowsAnswered_NeedsEveryRowOfTheKey()
    {
        foreach (var committed in new[] { true, false })
        {
            var full = SyncStatementRows.All.ToDictionary(
                row => row.Id,
                _ => committed ? SyncStatementRunner.Committed : "1",
                StringComparer.Ordinal
            );
            Unanswered(full).Should().BeEmpty();

            foreach (var row in SyncStatementRows.All)
            {
                var without = new Dictionary<string, string>(full, StringComparer.Ordinal);
                without.Remove(row.Id);
                Unanswered(without).Should().Equal([Key(row)], row.Id);
                NotStopping(without).Should().Equal(RefusedKeyOf(row), row.Id);
                without[row.Id] = committed ? "1" : SyncStatementRunner.Committed;
                Unanswered(without).Should().Equal([Key(row)], row.Id);
                NotStopping(without).Should().Equal(RefusedKeyOf(row), row.Id);
            }

            IEnumerable<StatementKey> Unanswered(IReadOnlyDictionary<string, string> measured) =>
                SyncPassingStatements.Answers.Keys.Where(key =>
                    !SyncPassingStatements.AllRowsAnswered(key, committed, measured)
                );

            // 「必ず断られる」と答えるのに、走査を打ち切らない組（通った側の回は、どの組も打ち切らないので見ない）
            IEnumerable<StatementKey> NotStopping(IReadOnlyDictionary<string, string> measured) =>
                SyncPassingStatements.Answers.Keys.Where(key =>
                    !committed
                    && key.Answer == StatementAnswer.Refused
                    && !SyncPassingStatements.StopsForSure(
                        key.Dialect,
                        key.Kind,
                        new StatementVerdict(key.Answer, key.Reason),
                        measured
                    )
                );

            IEnumerable<StatementKey> RefusedKeyOf(SyncStatementRow row) =>
                !committed && row.Answer == StatementAnswer.Refused ? [Key(row)] : [];
        }
    }

    [Fact(
        DisplayName = "[同期の消失の行列] 断られた列の変更の行は、DB がその型の名前を受けたと言い切れるときだけ、受けた型に数える（Oracle の断りと、知らない型の名前にも出るエラーは数えない）"
    )]
    public void ExistingTypes_IgnoreRefusalsThatDoNotProveTheName()
    {
        var unknown = SyncStatementRows.All.Where(row => row.Reason == "unknown-type").ToList();
        unknown
            .Select(row => row.Dialect)
            .Distinct()
            .Should()
            .BeEquivalentTo([DialectNames.MySql, DialectNames.Oracle]);

        // 知らない型の名前への変更が、総当たりの表に在るエラーで断られたとみなした行（文が壊れている印の付け忘れも含む）
        var refusals = SyncColumnChangeRows
            .Table.Select(row => row.Input)
            .Where(row => row.Outcome == ColumnOutcome.Refused && !row.BrokenStatement)
            .Select(row => (row.Dialect, Error: row.Error!))
            .Concat(
                unknown.Select(row => (row.Dialect, Error: SyncPassingStatements.Measured[row.Id]))
            )
            .Distinct();
        var counted = refusals
            .Where(refusal =>
                SyncPassingStatements
                    .ReadExistingTypes([
                        new SyncColumnChangeRow
                        {
                            Id = "unknown",
                            Dialect = refusal.Dialect,
                            Change = ColumnChange.OtherKind,
                            From = "varchar(20)",
                            To = SyncPassingStatements.UnknownType,
                            Values = ["'x'"],
                            Outcome = ColumnOutcome.Refused,
                            Error = refusal.Error,
                        },
                    ])
                    .Contains(
                        (
                            refusal.Dialect,
                            SyncPassingStatements.ShapeOf(SyncPassingStatements.UnknownType)
                        )
                    )
            )
            .ToList();

        counted.Should().NotContain(refusal => refusal.Dialect == DialectNames.Oracle);
        counted
            .Should()
            .NotContain(refusal =>
                unknown.Any(row => SyncPassingStatements.Measured[row.Id] == refusal.Error)
            );
        // MySQL の、値を理由に断るエラーは数える（どの行も数えない判定になっていない）
        counted.Should().Contain((DialectNames.MySql, "Incorrect string value"));
    }

    [Fact(
        DisplayName = "[同期の消失の行列] 規則 L1 は、知らせが空なら、通ると言い切れない文をまたいで外す制約を種類ごとに見つける（空振りしていない）"
    )]
    public void UnnoticedConstraints_AreReportedForEveryKind()
    {
        var kinds = Outcomes
            .Value.SelectMany(o =>
                SyncPlanLossRules
                    .Evaluate(
                        o.Case.Dialect,
                        o.Live.Entities,
                        o.Live.Relationships,
                        o.Plan,
                        notices: [],
                        o.Script
                    )
                    .Where(loss => loss.Unit.StartsWith("L1 ", StringComparison.Ordinal))
                    .Select(loss =>
                        $"{o.Case.Dialect} {Regex.Match(loss.Unit, "-> ([A-Z ]+) \\(").Groups[1].Value}"
                    )
            )
            .GroupBy(kind => kind)
            .ToDictionary(group => group.Key, group => group.Count());

        foreach (var (kind, count) in kinds)
        {
            output.WriteLine($"{kind}: {count}");
        }

        kinds
            .Keys.Should()
            .BeEquivalentTo(
                from dialect in new[] { DialectNames.MySql, DialectNames.Oracle }
                from kind in new[] { "FOREIGN KEY", "PRIMARY KEY", "UNIQUE" }
                select $"{dialect} {kind}"
            );
    }

    [Theory(
        DisplayName = "[同期の消失の行列] 取り消せる方言の失敗した同期：何も変わっていなければ違反 0 件・制約か列か既定値が変わっていれば、その分だけ違反になる"
    )]
    [InlineData(DialectNames.SqlServer)]
    [InlineData(DialectNames.PostgreSql)]
    [InlineData(DialectNames.Sqlite)]
    public void ChangesAfterRollback_ReportsWhatWasNotRolledBack(string dialect)
    {
        var capabilities = SyncPlanExpectationCapabilities.Get(dialect);
        capabilities.TransactionalDdl.Should().BeTrue();
        var before = Import(_ => { });
        (string Name, SchemaImportResult After)[] cases =
        [
            ("nothing", Import(_ => { })),
            ("foreign key", Import(s => s.Relationships.Clear())),
            ("unique", Import(s => s["c"].UniqueConstraints.Clear())),
            ("column", Import(s => s["c"].Columns.Remove(s.Col("c", "v")))),
            ("default", Import(_ => { }, withDefault: false)),
        ];

        cases
            .Select(c =>
                $"{c.Name} {SyncPlanFuzzRunner.ChangesAfterRollback(before, c.After, capabilities).Count()}"
            )
            .Should()
            .Equal("nothing 0", "foreign key 1", "unique 1", "column 1", "default 1");

        static SchemaImportResult Import(Action<ExpectationSchema> change, bool withDefault = true)
        {
            var schema = new ExpectationSchema();
            schema.Table("p", ExpectationSchema.Pk("id", "int"));
            schema.Table(
                "c",
                ExpectationSchema.Pk("id", "int"),
                ExpectationSchema.NotNull("pid", "int"),
                ExpectationSchema.NotNull("u", "int"),
                ExpectationSchema.Nullable("v", "int")
            );
            schema.Fk("p", "c", "fk_c", ("id", "pid"));
            schema.Unique("c", "uq_c", "u");
            change(schema);
            return new SchemaImportResult
            {
                Entities = schema.Entities,
                Relationships = schema.Relationships,
                PrimaryKeyNames = [],
                AutoIncrementColumns = [],
                DatabaseObjects = [],
                ColumnDefaults = withDefault ? [new SchemaColumnDefault("c", "u", "0")] : [],
            };
        }
    }

    private static StatementKey Key(SyncStatementRow row)
    {
        var (kind, verdict) = row.World().Judge();
        return new StatementKey(row.Dialect, kind, verdict.Answer, verdict.Reason);
    }

    [Fact(
        DisplayName = "[同期の消失の行列] 文 1 つが流す DDL は、宣言した並びとちょうど一致する（2 本目からの DDL を見落とさない）"
    )]
    public void EachStep_IssuesExactlyTheDeclaredDdl()
    {
        var observed = new Dictionary<(string, Type), HashSet<string>>();

        foreach (
            var (dialect, step) in Outcomes
                .Value.Where(o =>
                    SyncPassingStatements.CommitsEachStatement.Contains(o.Case.Dialect)
                )
                .SelectMany(o => o.Plan.Steps.Select(step => (o.Case.Dialect, step)))
        )
        {
            var script = SyncPlanExpectationCapabilities
                .Provider(dialect)
                .SyncScriptBuilder.Build(new SyncPlan { Steps = [step] });
            var key = (dialect, step.GetType());

            if (!observed.TryGetValue(key, out var forms))
            {
                observed[key] = forms = new(StringComparer.Ordinal);
            }

            forms.Add(
                string.Join(
                    ", ",
                    DdlVerb()
                        .Matches(
                            string.Join(
                                '\n',
                                script
                                    .Split('\n')
                                    .Where(l => !l.StartsWith("--", StringComparison.Ordinal))
                            )
                        )
                        .Select(m => m.Value)
                )
            );
        }

        observed
            .Select(pair =>
                $"{pair.Key.Item1} {pair.Key.Item2.Name}: {string.Join(" / ", pair.Value.Order(StringComparer.Ordinal))}"
            )
            .Should()
            .BeEquivalentTo(
                SyncPassingStatements.Ddl.Select(pair =>
                    $"{pair.Key.Dialect} {pair.Key.Step.Name}: {pair.Value}"
                )
            );
    }

    [Fact(
        DisplayName = "[同期の消失の行列] MySQL で列をカタログの定義で書き直す文は、読み戻せない列の規則 L2 の対象とちょうど一致する"
    )]
    public void EveryMySqlColumnRewrite_IsJudgedForUnreadableDefinitions() =>
        SyncPassingStatements
            .Ddl.Where(pair =>
                pair.Key.Dialect == DialectNames.MySql
                && pair.Value.Contains("MODIFY COLUMN", StringComparison.Ordinal)
                // 主キーの解除と一意制約の削除が書き直すのは AUTO_INCREMENT の整数の列だけで（一意制約の削除は、続けて消す列だけ）、選択肢も既定値も持たない。持ちうるのは列の説明で、
                // 絵文字の説明が元の文字で残るかは、文だけを流す行（drop-auto-increment-primary-key-with-emoji-description）が確かめる
                && pair.Key.Step != typeof(DropPrimaryKeyStep)
                && pair.Key.Step != typeof(DropUniqueConstraintStep)
            )
            .Select(pair => pair.Key.Step)
            .Should()
            .BeEquivalentTo(SyncPlanLossRules.ColumnRewrites);

    [GeneratedRegex(
        @"\b(?:CREATE TABLE|DROP TABLE|COMMENT ON|MODIFY COLUMN|MODIFY|ADD|DROP FOREIGN KEY|DROP PRIMARY KEY|DROP INDEX|DROP COLUMN|DROP CONSTRAINT|RENAME INDEX)\b",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex DdlVerb();
}
