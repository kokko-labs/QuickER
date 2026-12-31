using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.Oracle;
using QuickER.Provider.Sync.Restore;
using QuickER.Provider.Sync.Steps;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>実 DB で同期を途中で止めて、一覧と「元に戻す」を確かめた 1 回の結果</summary>
/// <param name="RowId">期待の行の Id</param>
/// <param name="Position">止めた位置（<see cref="SyncFailurePosition"/>）</param>
/// <param name="Missing">止まった後に一覧に出た制約</param>
/// <param name="Refused">戻す文を DB が断った制約と、その理由</param>
/// <param name="Problems">食い違い</param>
internal sealed record SyncFailureReplayResult(
    string RowId,
    string Position,
    IReadOnlyList<SchemaConstraint> Missing,
    IReadOnlyList<string> Refused,
    IReadOnlyList<string> Problems
);

/// <summary>
/// 期待の行の同期を実 DB で途中の文で止め、製品の一覧と戻す文を、画面と同じ順（控える → 流す → 読み直す → 戻す → 読み直す）で通す
/// </summary>
/// <remarks>
/// <para>
/// 関係 N5（<see cref="SyncFailureRelation"/>）は見立ての状態で全部の位置を見るが、SQL は流さない。ここでは、1 つの計画の文が数本の SQL に
/// なる間・取込が読み返す綴り・戻す SQL を DB が受けることを見る。
/// </para>
/// <para>
/// 止める位置は、製品のスクリプトの全部を実行器と同じ規則で文に分けて決め、そこへ必ず断られる文を挟む。計画の前半だけからスクリプトを組むと、
/// 後ろの文を見て決まる SQL（MySQL の外部キーの索引の片付け）が変わる。
/// </para>
/// </remarks>
internal static class SyncFailureReplay
{
    /// <summary>1 方言で流す計画の数（位置は計画ごとに順に替える）</summary>
    public const int Plans = 40;

    /// <summary>必ず断られる文（名指しする表は無い）</summary>
    private const string Refused = "ALTER TABLE no_such_table_for_a_stopped_sync DROP COLUMN c";

    /// <summary>接続を切る文（MySQL だけが、自分の接続を文で切れる）</summary>
    private const string Disconnect = "KILL CONNECTION_ID()";

    /// <summary>計画の文が、挟んだ文より先に断られて止まったときの位置</summary>
    private const string OwnRefusal = "own-refusal";

    /// <summary>MySQL が、行を写し直す外部キーの追加で、既存の行の使えない日付（0000-00-00）を断る文の書き出し</summary>
    /// <remarks>同期が変えたのでなく、前から行に在る値で断られる。外部キーを外した後は、直すまで付け直せない。</remarks>
    private static readonly Regex UnusableDate = new(
        @"Incorrect (date|datetime|timestamp) value: '0000-00-00",
        RegexOptions.CultureInvariant
    );

    private static readonly Regex Drops = new(
        @"\bDROP\s+(CONSTRAINT|FOREIGN\s+KEY|PRIMARY\s+KEY|INDEX)\b",
        RegexOptions.CultureInvariant
    );

    private static readonly Regex Adds = new(
        @"\bADD\s+(CONSTRAINT|PRIMARY\s+KEY|UNIQUE|FOREIGN\s+KEY)\b",
        RegexOptions.CultureInvariant
    );

    /// <summary>この方言で止める位置（計画ごとに順に使う）</summary>
    /// <param name="dialect">方言名</param>
    public static IReadOnlyList<string> Positions(string dialect) =>
        [
            SyncFailurePosition.AfterFirstDrop,
            SyncFailurePosition.Between,
            SyncFailurePosition.DuringReadds,
            .. SyncStatementChanges.Exceptions.Keys.Any(k => k.Dialect == dialect)
                ? [SyncFailurePosition.InsideStatement]
                : Array.Empty<string>(),
        ];

    /// <summary>流す行：実 DB の段を持ち、網の計画が制約を外して付け直し、DB を行の図だけで作れるもの</summary>
    /// <param name="dialect">方言名</param>
    public static IReadOnlyList<ScenarioRow<SyncPlanExpectationInput>> Rows(string dialect) =>
        [
            .. SyncPlanExpectationRows
                .ForRealDatabase(dialect)
                .Where(row =>
                    row.Input is { RunsOnNet: true, Items: null, TableSchema: null, Real: { } real }
                    && real.ConnectionUser is null
                    && real.SavedFileSession is null
                    && real.UnimportedDatabase is null
                    && real.OutsideFile is null
                    && real.AdminSetup.Count == 0
                    && real.Teardown.Count == 0
                    && NetPlanReadds(row.Input, dialect)
                )
                .Take(Plans),
        ];

    /// <summary>行の同期を 1 つの位置で止めて、一覧と戻す文を確かめる（その位置の無い計画なら <c>null</c>）</summary>
    /// <param name="dialect">方言</param>
    /// <param name="row">行</param>
    /// <param name="position">止める位置</param>
    /// <param name="disconnects">断られる文の代わりに、接続を切って止めるか</param>
    /// <param name="ct">取り消し</param>
    public static async Task<SyncFailureReplayResult?> RunAsync(
        SyncPlanFuzzDialect dialect,
        ScenarioRow<SyncPlanExpectationInput> row,
        string position,
        bool disconnects,
        CancellationToken ct
    )
    {
        var provider = dialect.Provider;
        var capabilities = provider.GetSyncCapabilities(null);
        var testCase = new ExpectationRealCase(row.Input, dialect);
        var live = await SyncPlanFuzzRunner
            .PrepareLiveAsync(dialect, testCase, ct)
            .ConfigureAwait(false);
        var before = await ImportAsync().ConfigureAwait(false);
        await testCase.OnImportedAsync(dialect, before, ct).ConfigureAwait(false);
        var (entities, relationships) = SyncPlanFuzzRunner.CloneWithFreshIds(before);
        testCase.Mutate(entities, relationships, live);
        var items = new SchemaDiffService()
            .Compute(
                before.Entities,
                before.Relationships,
                entities,
                relationships,
                capabilities,
                before.AutoIncrementColumns
            )
            .Items;
        testCase.Select(items);
        var plan = new SyncPlanner().BuildPlan(
            items,
            capabilities,
            SyncPlanContext.FromImport(before)
        );
        var statements = Split(dialect.Name, provider.SyncScriptBuilder.Build(plan));

        if (StopIndex(statements, position) is not { } stop)
        {
            return null;
        }

        var problems = new List<string>();
        var refused = new List<string>();
        var tracker = new MissingConstraintTracker(capabilities);
        tracker.Begin(before, plan);
        var known = tracker.Present;
        var result = await ExecuteAsync(
                Join(
                    dialect.Name,
                    [
                        .. statements.Take(stop),
                        disconnects ? Disconnect : Refused,
                        .. statements.Skip(stop),
                    ]
                )
            )
            .ConfigureAwait(false);

        if (result.Committed)
        {
            problems.Add("the script did not stop at the refused statement");
        }
        else if (result.Batches.Count != stop + 1)
        {
            // 計画の文そのものが先に断られた。予告の無い失敗は総当たりと同じ食い違い
            position = OwnRefusal;

            if (!IsForetold(plan, result, dialect))
            {
                problems.Add(
                    $"stopped at {result.Batches.Count}, not {stop + 1}, and the plan does not foretell it: {result.Error}"
                );
            }
        }

        // 1. 止まった後の一覧は、前と後の取込だけから独立に作った一覧と同じ
        var stopped = await ImportAsync().ConfigureAwait(false);
        var world = SyncFailureWorld.Of(before, capabilities);
        var expected = SyncFailureOracle.Missing(
            world.Reread(stopped),
            SyncFailureChoices.Of(items, plan, world),
            capabilities,
            new HashSet<string>(StringComparer.Ordinal)
        );
        IReadOnlyList<SchemaConstraint> missing =
        [
            .. tracker.Observe(stopped).Select(m => m.Constraint),
        ];
        problems.AddRange(
            Differences(
                "the list",
                missing.Select(SyncFailureWorld.Describe),
                expected.Select(c => c.ToString())
            )
        );

        // 2. 画面と同じく 1 つずつ流し、断られても残りを流す
        var left = new List<SchemaConstraint>();

        foreach (var restore in ConstraintRestorePlans.Of(missing, tracker.Present, capabilities))
        {
            var restored = await ExecuteAsync(provider.SyncScriptBuilder.Build(restore.Plan))
                .ConfigureAwait(false);

            if (!restored.Committed)
            {
                left.Add(restore.Constraint);
                refused.Add(
                    $"{SyncFailureWorld.Describe(restore.Constraint)}: {(restored.Error ?? "").Split('\n')[0].Trim()}"
                );
            }
        }

        // 3. 戻した制約は前と同じ名前・同じ定義で在り、断られた制約だけが一覧に残る
        var after = await ImportAsync().ConfigureAwait(false);
        var present = SyncFailureWorld
            .Of(after, capabilities)
            .Constraints.Select(c => c.ToString())
            .ToList();
        problems.AddRange(
            missing
                .Except(left)
                .Select(SyncFailureWorld.Describe)
                .Where(text => !present.Contains(text, StringComparer.Ordinal))
                .Select(text => $"restored, but not in the database: {text}")
        );
        problems.AddRange(
            Differences(
                "the list after restoring",
                tracker.Observe(after).Select(m => SyncFailureWorld.Describe(m.Constraint)),
                left.Select(SyncFailureWorld.Describe)
            )
        );

        // 4. 断られてよいのは、途中まで流れた変更で列か参照先のキーが前と違う制約・流れた変更が付けた制約に名前を取られた制約と、行の
        // 使えない日付だけ
        problems.AddRange(
            left.Zip(refused)
                .Where(p =>
                    !IsUnusableDate(p.Second)
                    && !IsBlockedByAppliedChange(p.First, before, after, capabilities)
                    && !IsNameTaken(p.First, known, tracker.Present, capabilities)
                )
                .Select(p => $"refused without an applied change: {p.Second}")
        );
        return new SyncFailureReplayResult(row.Id, position, missing, refused, problems);

        Task<SchemaImportResult> ImportAsync() => SyncPlanFuzzRunner.ImportAsync(dialect, null, ct);

        Task<SchemaSyncResult> ExecuteAsync(string script) =>
            provider.SyncExecutor.ExecuteAsync(dialect.Settings, script, ct);
    }

    /// <summary>
    /// 計画の文が断られることを、計画が知らせていたか（断られた文が、必ず断られると名指しした制約を作る文か、失敗を予告する種類の警告がある）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 名指しは、件数でなく断られた文と突き合わせる。件数だけを見ると、名指しした変更とは別の文が断られた回も、知らせていたことになる。
    /// 警告は断られる文を持たないので、静的な規則と同じく種類だけを見る（<see cref="SyncPlanStaticRules.NonPredictingWarnings"/>）。
    /// </para>
    /// <para>
    /// 前寄せは、名前の相手を同じ計画が作るとき、相手を作る文も連れて先頭へ移す。相手の文が、後ろで外すはずだったほかの制約の名前で先に
    /// 断られることがあるので、その文も名指しに含める。名前を持たない名指し（列の変更）は、型の食い違いの警告が一緒に出るので見ない。
    /// </para>
    /// </remarks>
    private static bool IsForetold(
        SyncPlan plan,
        SchemaSyncResult result,
        SyncPlanFuzzDialect dialect
    )
    {
        var sql = result.Batches[^1].Sql;

        return plan.Warnings.Any(w => !SyncPlanStaticRules.NonPredictingWarnings.Contains(w.Kind))
            || !Drops.IsMatch(sql)
                && plan.RefusedChanges.Any(r =>
                    r.ConstraintName.Length > 0
                    && sql.Contains(dialect.Quote(r.ConstraintName), StringComparison.Ordinal)
                    && (
                        Mentions(r.Item.TableName)
                        || plan.MovedFirstCount > 1
                            && r.HolderTable.Length > 0
                            && Mentions(r.HolderTable)
                    )
                );

        bool Mentions(string table) =>
            sql.Contains(dialect.QuoteTable(table), StringComparison.Ordinal);
    }

    /// <summary>戻す文が、既存の行の使えない日付で断られたか</summary>
    /// <param name="refused">断られた制約と理由（<see cref="SyncFailureReplayResult.Refused"/>）</param>
    public static bool IsUnusableDate(string refused) => UnusableDate.IsMatch(refused);

    /// <summary>網の図で組んだ計画が、制約を外して付け直すか</summary>
    private static bool NetPlanReadds(SyncPlanExpectationInput input, string dialect)
    {
        var world = new ExpectationWorld(dialect, SyncPlanExpectationCapabilities.Get(dialect));
        input.Live(world);
        input.Target!(world);

        try
        {
            var items = new SchemaDiffService()
                .Compute(
                    world.Live.Entities,
                    world.Live.Relationships,
                    world.Target.Entities,
                    world.Target.Relationships,
                    world.Capabilities,
                    world.Live.AutoIncrementColumns
                )
                .Items;
            input.Select?.Invoke(items);
            return new SyncPlanner()
                .BuildPlan(items, world.Capabilities, input.Context(world))
                .Steps.Any(s =>
                    s
                        is AddPrimaryKeyStep { Pair: not null }
                            or AddUniqueConstraintStep { Pair: not null }
                            or AddForeignKeyStep { Pair: not null }
                );
        }
        catch (InvalidOperationException)
        {
            // 製品が断る図の行（計画が無いので、止める所も無い）
            return false;
        }
    }

    /// <summary>この位置で止めるときに、先に流す文の数（その位置が無ければ <c>null</c>）</summary>
    /// <remarks>MySQL は 1 つの変更を、変数へ組んで流す数文で書くことがある。変更が終わるのは、組んだ文を片付けた後。</remarks>
    private static int? StopIndex(IReadOnlyList<string> statements, string position)
    {
        var firstDrop = Find(Drops, 0);

        if (firstDrop < 0)
        {
            return null;
        }

        var firstAdd = Find(Adds, firstDrop);

        switch (position)
        {
            case SyncFailurePosition.InsideStatement:
                // 外部キーを外した後、同じ名前の索引を片付ける前
                return Enumerable
                    .Range(firstDrop, statements.Count - firstDrop - 1)
                    .Where(i => !IsPreparation(statements[i]) && IsIndexCleanup(statements[i + 1]))
                    .Select(i => (int?)i + 1)
                    .FirstOrDefault();
            case SyncFailurePosition.AfterFirstDrop:
                var end = EndOf(firstDrop);
                return end < statements.Count && IsIndexCleanup(statements[end]) ? EndOf(end) : end;
            case SyncFailurePosition.Between:
                return firstAdd < 0 ? null : StartOf(firstAdd);
            default:
                return firstAdd < 0 || Find(Adds, EndOf(firstAdd)) < 0 ? null : EndOf(firstAdd);
        }

        int Find(Regex pattern, int from)
        {
            for (var i = from; i < statements.Count; i++)
            {
                if (
                    pattern.IsMatch(statements[i])
                    && !statements[i].Contains("WHEN @ix IS NULL", StringComparison.Ordinal)
                )
                {
                    return i;
                }
            }

            return -1;
        }

        int EndOf(int index)
        {
            if (!IsPreparation(statements[index]))
            {
                return index + 1;
            }

            while (!statements[index].Contains("DEALLOCATE", StringComparison.Ordinal))
            {
                index++;
            }

            return index + 1;
        }

        int StartOf(int index)
        {
            while (
                index > 0
                && IsPreparation(statements[index])
                && IsPreparation(statements[index - 1])
                && !statements[index - 1].Contains("DEALLOCATE", StringComparison.Ordinal)
            )
            {
                index--;
            }

            return index;
        }
    }

    private static bool IsPreparation(string statement) =>
        Regex.IsMatch(
            WithoutComments(statement),
            @"\A(SET @|SELECT |PREPARE |EXECUTE |DEALLOCATE )",
            RegexOptions.CultureInvariant
        );

    private static bool IsIndexCleanup(string statement) =>
        WithoutComments(statement).StartsWith("SET @ix = NULL", StringComparison.Ordinal);

    private static string WithoutComments(string statement) =>
        string.Join(
                '\n',
                statement
                    .Split('\n')
                    .Where(line => !line.TrimStart().StartsWith("--", StringComparison.Ordinal))
            )
            .TrimStart();

    private static IReadOnlyList<string> Split(string dialect, string script) =>
        dialect == DialectNames.Oracle
            ? OracleSchemaSyncExecutor.SplitStatements(script)
            : MySqlSchemaSyncExecutor.SplitStatements(script);

    /// <summary>分けた文を、同じ規則で同じ文へ分かれるスクリプトへ戻す</summary>
    private static string Join(string dialect, IEnumerable<string> statements) =>
        string.Concat(
            statements.Select(s => s + (dialect == DialectNames.Oracle ? "\n/\n" : ";\n"))
        );

    /// <summary>同期の前には無かった制約が、戻す制約の名前を使っているか（名前を入れ替える同期が、片方だけを付けて止まった形）</summary>
    /// <param name="constraint">戻す制約</param>
    /// <param name="known">同期の前に在った制約</param>
    /// <param name="present">今在る制約</param>
    /// <param name="capabilities">方言の宣言（名前が重なるかの答え）</param>
    private static bool IsNameTaken(
        SchemaConstraint constraint,
        IReadOnlyList<SchemaConstraint> known,
        IReadOnlyList<SchemaConstraint> present,
        SyncDialectCapabilities capabilities
    )
    {
        return constraint.Name is not null
            && present.Any(held =>
                held.Name is not null
                && capabilities.ConstraintNamesCollide(Use(held), Use(constraint))
                && !known.Any(k => k.HasSameName(held) && k.HasSameDefinition(held))
            );

        static ConstraintNameUse Use(SchemaConstraint c) => new(c.Name!, c.Table, c.Kind);
    }

    /// <summary>制約の列の型か NULL の可否が前と違うか、参照先のキーが無いか</summary>
    private static bool IsBlockedByAppliedChange(
        SchemaConstraint constraint,
        SchemaImportResult before,
        SchemaImportResult after,
        SyncDialectCapabilities capabilities
    )
    {
        return Changed(constraint.Table, constraint.Columns)
            || constraint.ParentTable is { } parent
                && (
                    Changed(parent, constraint.ParentColumns)
                    || !SyncFailureWorld
                        .Of(after, capabilities)
                        .Constraints.Any(c =>
                            c.Kind != SyncFailureConstraintKind.ForeignKey
                            && SchemaNames.AreSame(c.Table, parent)
                            && c.Columns.Count == constraint.ParentColumns.Count
                            && c.Columns.All(name =>
                                constraint.ParentColumns.Any(p => SchemaNames.AreSame(p, name))
                            )
                        )
                );

        bool Changed(string table, IReadOnlyList<string> columns) =>
            columns.Any(name => Shape(before, table, name) != Shape(after, table, name));

        static (string? Type, bool? Nullable) Shape(
            SchemaImportResult schema,
            string table,
            string name
        )
        {
            var column = schema
                .Entities.FirstOrDefault(e => SchemaNames.AreSame(e.TableName, table))
                ?.Columns.Find(c => SchemaNames.AreSame(c.Name, name));
            return (column?.DataType, column?.IsNullable);
        }
    }

    private static IEnumerable<string> Differences(
        string what,
        IEnumerable<string> actual,
        IEnumerable<string> expected
    )
    {
        var surplus = actual.ToList();

        foreach (var text in expected)
        {
            if (!surplus.Remove(text))
            {
                yield return $"{what} lacks {text}";
            }
        }

        foreach (var text in surplus)
        {
            yield return $"{what} has {text}, which is not missing";
        }
    }
}
