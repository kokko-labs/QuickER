using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>規則が見つけた、知らされずに失われうる 1 つの形</summary>
/// <param name="Unit">
/// 既知の失敗の単位（規則・方言・止まる文の種類と理由・無い制約の種類と外し方・名指しの有無。表や列の名前を含まない）
/// </param>
/// <param name="Detail">この計画での具体的な文と制約の名前</param>
internal sealed record SyncLoss(string Unit, string Detail);

/// <summary>同期が途中で断られたときに、利用者の制約・値が知らされずに失われる計画を見つける規則（L1〜L3）</summary>
/// <remarks>
/// <para>
/// L1：DDL を文ごとに確定する方言で、同期の前と後の両方に在る制約が、文 k の時点で外れていて、文 k が通ると言い切れる文
/// （<see cref="SyncPassingStatements"/>）でなければ、計画の警告がその制約を文 k とともに名指しすることを求める。断られるかを予言せず、
/// 「通ると言い切れない」だけで名指しを求める。
/// </para>
/// <para>
/// L2：カタログが元の文字を返さない列の定義を、カタログから読んで書き直す文は計画に残らない（MySQL）。
/// L3：計算列を消す文は、同じ表の普通の列を消す文と、その式が読む計算列を消す文より前にある（計算列が読む列は先に消せない）。
/// </para>
/// </remarks>
internal static class SyncPlanLossRules
{
    /// <summary>前後の名指しの警告の種別の頭</summary>
    private const string AroundPrefix = "ConstraintRebuildAround";

    /// <summary>規則 L2 が見る、列をカタログの定義で書き直す文の型（MySQL）</summary>
    public static IReadOnlySet<Type> ColumnRewrites { get; } =
        new HashSet<Type>
        {
            typeof(AlterColumnStep),
            typeof(SetColumnDescriptionStep),
            typeof(MoveColumnStep),
        };

    /// <summary>計画 1 つを規則に掛ける（単位の重なりは除かない）</summary>
    /// <param name="dialect">方言</param>
    /// <param name="liveEntities">DB の今の表</param>
    /// <param name="liveRelationships">DB の今の外部キー</param>
    /// <param name="plan">計画</param>
    /// <param name="script">計画から組んだ同期スクリプト（L2 が、列を書き直す文が実際に書かれたかを見る）</param>
    /// <param name="facts">図に入らない物</param>
    public static IReadOnlyList<SyncLoss> Evaluate(
        string dialect,
        IReadOnlyList<Entity> liveEntities,
        IReadOnlyList<Relationship> liveRelationships,
        SyncPlan plan,
        string script,
        SyncLossFacts? facts = null
    )
    {
        facts ??= SyncLossFacts.None;
        var losses = new List<SyncLoss>();

        if (SyncPassingStatements.CommitsEachStatement.Contains(dialect))
        {
            losses.AddRange(
                UnnamedLosses(
                    dialect,
                    plan,
                    new SyncLossState(liveEntities, liveRelationships),
                    facts
                )
            );
        }

        if (dialect == DialectNames.MySql)
        {
            losses.AddRange(UnreadableRewrites(plan, script, facts));
        }

        if (dialect != DialectNames.Sqlite)
        {
            losses.AddRange(ComputedColumnsDroppedLate(dialect, liveEntities, plan, facts));
        }

        return losses;
    }

    /// <summary>L1：外してから付け直すまでの間に、通ると言い切れない文があるのに名指しの無い制約</summary>
    /// <remarks>
    /// 計画が「必ず断られる」と名指しした最初の文までを見る。その文で止まるので、後ろの文は流れない。
    /// </remarks>
    private static List<SyncLoss> UnnamedLosses(
        string dialect,
        SyncPlan plan,
        SyncLossState state,
        SyncLossFacts facts
    )
    {
        var steps = plan.Steps;
        var gaps = Gaps(steps);
        var losses = new List<SyncLoss>();
        var refusedAt = SyncFailureRelation.StepsBeforeRefusal(plan);

        foreach (
            var (k, verdict, afterFirstDdl) in Walk(dialect, plan, state, facts)
                .TakeWhile(x => x.Index <= refusedAt)
        )
        {
            Report(verdict, k, afterFirstDdl);
        }

        return losses;

        void Report(StatementVerdict verdict, int k, bool includeSelf)
        {
            if (verdict.Answer == StatementAnswer.Passes)
            {
                return;
            }

            foreach (
                var gap in gaps.Where(g =>
                    (includeSelf ? g.Drop <= k : g.Drop < k)
                    && (includeSelf ? g.Add > k : g.Add >= k)
                )
            )
            {
                if (NamingProblem(plan, gap, steps[k], k) is not { } naming)
                {
                    continue;
                }

                losses.Add(
                    new SyncLoss(
                        $"L1 {dialect}: {KindOf(steps[k])} [{verdict.Answer}: {verdict.Reason}]"
                            + $" -> {gap.Kind} ({gap.Removal}) {naming}",
                        $"{Describe(steps[k])} で止まると {gap.Kind} {gap.Table}.{gap.Name ?? "(名前なし)"} が無いまま残る"
                    )
                );
            }
        }
    }

    /// <summary>計画の文を順に当て、文ごとの答えを返す（DB が必ず断ると実 DB の行で確かめた文で止まる）</summary>
    /// <returns>文の位置・答え・1 つの文が 2 本目から流す DDL の答えか</returns>
    /// <remarks>
    /// 「必ず断られる」が読みだけの見立てなら止まらない。見立てが外れて DB が通せば、後ろの文で消える制約を見落とすため。
    /// </remarks>
    public static IEnumerable<(int Index, StatementVerdict Verdict, bool AfterFirstDdl)> Walk(
        string dialect,
        SyncPlan plan,
        SyncLossState state,
        SyncLossFacts facts
    )
    {
        for (var k = 0; k < plan.Steps.Count; k++)
        {
            var step = plan.Steps[k];
            var verdict = SyncPassingStatements.Judge(dialect, step, state, facts);
            yield return (k, verdict, false);

            if (
                SyncPassingStatements.StopsForSure(
                    dialect,
                    SyncPlanLossRules.KindOf(step),
                    verdict,
                    SyncPassingStatements.Measured
                )
            )
            {
                yield break;
            }

            state.Apply(step);
            var second = SyncPassingStatements.JudgeAfterFirstDdl(dialect, step, state, facts);
            yield return (k, second, true);

            if (
                SyncPassingStatements.StopsForSure(
                    dialect,
                    SyncPassingStatements.AfterDropForeignKey,
                    second,
                    SyncPassingStatements.Measured
                )
            )
            {
                yield break;
            }
        }
    }

    /// <summary>外してから付け直す制約 1 つ</summary>
    private sealed record Gap(
        int Drop,
        int Add,
        string Kind,
        string Table,
        string? Name,
        string Removal
    );

    /// <summary>外す文と付ける文を、対（<see cref="SyncStep.Pair"/>）か定義の一致で組む（組めない外す文は、消す制約なので除く）</summary>
    private static List<Gap> Gaps(IReadOnlyList<SyncStep> steps)
    {
        var gaps = new List<Gap>();
        var used = new HashSet<int>();

        for (var i = 0; i < steps.Count; i++)
        {
            if (
                steps[i]
                is not (DropForeignKeyStep or DropUniqueConstraintStep or DropPrimaryKeyStep)
            )
            {
                continue;
            }

            var paired = steps[i].Pair is { } pair
                ? FindAdd(j => ReferenceEquals(steps[j].Pair, pair))
                : -1;
            var add = paired >= 0 ? paired : FindAdd(j => HasSameDefinition(steps[i], steps[j]));

            if (add < 0)
            {
                continue;
            }

            used.Add(add);
            var removal = paired >= 0 ? "paired" : "unpaired";
            gaps.Add(
                steps[i] switch
                {
                    DropForeignKeyStep drop => new Gap(
                        i,
                        add,
                        "FOREIGN KEY",
                        drop.ChildTable,
                        drop.Name ?? (steps[add] as AddForeignKeyStep)?.Name,
                        removal
                    ),
                    DropUniqueConstraintStep drop => new Gap(
                        i,
                        add,
                        "UNIQUE",
                        drop.TableName,
                        drop.Name ?? (steps[add] as AddUniqueConstraintStep)?.Name,
                        removal
                    ),
                    DropPrimaryKeyStep drop => new Gap(
                        i,
                        add,
                        "PRIMARY KEY",
                        drop.TableName,
                        "PRIMARY KEY",
                        removal
                    ),
                    _ => throw new InvalidOperationException(steps[i].GetType().Name),
                }
            );

            int FindAdd(Func<int, bool> matches)
            {
                for (var j = i + 1; j < steps.Count; j++)
                {
                    if (!used.Contains(j) && IsAdd(steps[j]) && matches(j))
                    {
                        return j;
                    }
                }

                return -1;
            }
        }

        return gaps;
    }

    private static bool IsAdd(SyncStep step) =>
        step is AddForeignKeyStep or AddUniqueConstraintStep or AddPrimaryKeyStep;

    /// <summary>外す文と付ける文が同じ制約か（外部キーは両端と列の組、一意制約は列の集合、主キーは表）</summary>
    private static bool HasSameDefinition(SyncStep drop, SyncStep add) =>
        (drop, add) switch
        {
            (DropForeignKeyStep d, AddForeignKeyStep a) => LossForeignKey
                .Of(d)
                .HasSameDefinition(LossForeignKey.Of(a)),
            (DropUniqueConstraintStep d, AddUniqueConstraintStep a) => SyncLossState.Same(
                d.TableName,
                a.TableName
            ) && SyncLossState.SameSet(d.Columns, a.Columns),
            (DropPrimaryKeyStep d, AddPrimaryKeyStep a) => SyncLossState.Same(
                d.TableName,
                a.TableName
            ),
            _ => false,
        };

    /// <summary>警告が、制約を文 k とともに名指ししていなければ、その欠け方（名指ししていれば null）</summary>
    /// <remarks>
    /// 付け直しの文そのものが断られる見込みは、制約自身の警告（候補キーを失いうる・型が合わない）でも知らせている。ほかの文で止まる見込みは、
    /// 制約自身の警告では知らせたことにせず、名指しの欠けと分けて数える。
    /// </remarks>
    private static string? NamingProblem(SyncPlan plan, Gap gap, SyncStep step, int k)
    {
        var warnedItself = plan.Warnings.Any(w =>
            !IsAround(w)
            && SyncLossState.Same(w.TableName, gap.Table)
            && gap.Name is { } name
            && (
                string.Equals(w.Detail, name, StringComparison.OrdinalIgnoreCase)
                || w.Detail.StartsWith($"{name} (", StringComparison.OrdinalIgnoreCase)
            )
        );

        if (k == gap.Add && warnedItself)
        {
            return null;
        }

        // 名前の分からない制約は、どの名指しにも照らせないので、名指しされていないとみなす
        var lead = $"{gap.Name} (";
        var around = plan
            .Warnings.Where(w =>
                gap.Name is not null
                && IsAround(w)
                && SyncLossState.Same(w.TableName, gap.Table)
                && w.Detail.StartsWith(lead, StringComparison.OrdinalIgnoreCase)
            )
            .ToList();

        return around.Any(w => Mentions(w.Detail[lead.Length..^1], step)) ? null
            : around.Count > 0 ? "named for another statement only"
            : warnedItself ? "named by its own warning only"
            : "unnamed";
    }

    private static bool IsAround(SyncPlanWarning warning) =>
        warning.Kind.ToString().StartsWith(AroundPrefix, StringComparison.Ordinal);

    /// <summary>名指しの文面の並び（制約名の後ろの括弧の中）が文を指しているか</summary>
    /// <remarks>
    /// 文面は「, 」で並ぶ。並びの切れ目から始まる文面だけを数えるので、名前の終わりが同じだけの別の表の文面には当たらない。
    /// </remarks>
    internal static bool Mentions(string texts, SyncStep step)
    {
        return step switch
        {
            CreateTableStep s => Whole($"CREATE TABLE {s.TableName}"),
            DropTableStep s => Whole($"DROP TABLE {s.TableName}"),
            AddColumnStep s => Leads($"{s.TableName}.{s.Column.Name}: ADD "),
            AlterColumnStep s => Rests($"{s.TableName}.{s.Column.Name}: ")
                .Any(rest =>
                    !rest.StartsWith("ADD ", StringComparison.Ordinal)
                    && !rest.StartsWith("DROP", StringComparison.Ordinal)
                ),
            DropColumnStep s => Whole($"{s.TableName}.{s.ColumnName}: DROP"),
            DropPrimaryKeyStep s => Whole($"PRIMARY KEY {s.TableName}: DROP"),
            AddPrimaryKeyStep s => Whole(
                $"PRIMARY KEY {s.TableName} ({string.Join(", ", s.Columns)})"
            ),
            DropUniqueConstraintStep s => Whole(
                $"UNIQUE {s.TableName} ({string.Join(", ", s.Columns)}): DROP"
            ),
            AddUniqueConstraintStep s => Whole(
                $"UNIQUE {s.TableName} ({string.Join(", ", s.Columns)})"
            ),
            AddForeignKeyStep s => Leads(
                $"FOREIGN KEY {s.ChildTable} ({string.Join(", ", s.ColumnPairs.Select(p => p.ChildColumn))}) REFERENCES "
            ),
            _ => false,
        };

        bool Leads(string text) => Rests(text).Any();

        bool Whole(string text) =>
            Rests(text)
                .Any(rest => rest.Length == 0 || rest.StartsWith(", ", StringComparison.Ordinal));

        IEnumerable<string> Rests(string text)
        {
            const string separator = ", ";
            var all = separator + texts;
            var key = separator + text;

            for (
                var at = all.IndexOf(key, StringComparison.OrdinalIgnoreCase);
                at >= 0;
                at = all.IndexOf(key, at + 1, StringComparison.OrdinalIgnoreCase)
            )
            {
                yield return all[(at + key.Length)..];
            }
        }
    }

    /// <summary>L2：カタログが元の文字を返さない列を、カタログの定義のまま書き直す文</summary>
    /// <remarks>
    /// <para>
    /// 主キーに伴う暗黙の NOT NULL 化は、計画の文が在っても、スクリプトがその列を書き直さなければ数えない（主キーの付与が NOT NULL にするので、
    /// 方言ビルダーが文を書かずに済ませられる）。ほかの文はスクリプトを見ずに数える。
    /// </para>
    /// <para>
    /// 書かれていない暗黙の文は、同じ表の主キーを付ける文がその列を含まなければ、列が NULL 許容のまま残るので損失に数える。
    /// </para>
    /// <para>
    /// スクリプトの読み方が古くなると暗黙の文を黙って数えなくなるので、必ず書かれるはずの文がスクリプトに見つからなければ、それも損失に数える。
    /// </para>
    /// </remarks>
    private static IEnumerable<SyncLoss> UnreadableRewrites(
        SyncPlan plan,
        string script,
        SyncLossFacts facts
    )
    {
        // 同期の前から在る列と、この同期が作る列。戻せない式は、型に ? が無くても書き直すと壊れる
        var expressions = facts.UnreadableExpressions.Select(c => (c.Table, c.Column)).ToHashSet();
        var unreadable = facts
            .UnreadableColumns.Select(c => (c.Table, c.Column))
            .Concat(expressions)
            .ToHashSet();

        foreach (var step in plan.Steps)
        {
            if (Rewritten(step) is { } target && !IsWritten(target))
            {
                if (!IsImplicitNotNull(step))
                {
                    yield return new SyncLoss(
                        $"L2 {DialectNames.MySql}: {KindOf(step)} is not found in the script",
                        $"{Describe(step)} の、列を書き直す文がスクリプトに見つからない"
                    );
                }
                else if (!IsAddedToPrimaryKey(target))
                {
                    yield return new SyncLoss(
                        $"L2 {DialectNames.MySql}: an implicit NOT NULL is neither written nor covered by the primary key",
                        $"{Describe(step)} が書かれず、列を含む主キーを付ける文も無い"
                    );
                }
            }

            switch (step)
            {
                case CreateTableStep create:
                    foreach (var column in create.Definition.Columns.Where(HasLostCharacters))
                    {
                        unreadable.Add((create.TableName, column.Name));
                    }

                    break;
                case AddColumnStep add when HasLostCharacters(add.Column):
                    unreadable.Add((add.TableName, add.Column.Name));
                    break;
                case AlterColumnStep alter
                    when IsRewritten(step, alter.TableName, alter.Column.Name)
                        && (
                            alter.Column.DataType.Contains('?')
                            || Contains(expressions, alter.TableName, alter.Column.Name)
                        ):
                    yield return Rewrite(step, alter.Column.Name);
                    break;
                case SetColumnDescriptionStep describe
                    when IsRewritten(step, describe.TableName, describe.ColumnName):
                    yield return Rewrite(step, describe.ColumnName);
                    break;
                case MoveColumnStep move when IsRewritten(step, move.TableName, move.Column.Name):
                    yield return Rewrite(step, move.Column.Name);
                    break;
            }
        }

        bool IsRewritten(SyncStep step, string table, string column) =>
            Contains(unreadable, table, column)
            && (!IsImplicitNotNull(step) || IsWritten((table, column)));

        bool IsWritten((string Table, string Column) target) =>
            script.Contains(
                $"ALTER TABLE {string.Join(".", target.Table.Split('.', 2).Select(QuotedInScript))} MODIFY COLUMN {QuotedInScript(target.Column)} ",
                StringComparison.OrdinalIgnoreCase
            );

        bool IsAddedToPrimaryKey((string Table, string Column) target) =>
            plan
                .Steps.OfType<AddPrimaryKeyStep>()
                .Any(add =>
                    SyncLossState.Same(add.TableName, target.Table)
                    && add.Columns.Contains(target.Column, SyncLossState.Names)
                );

        static bool IsImplicitNotNull(SyncStep step) =>
            step.Origin is ImplicitOrigin { Reason: ImplicitStepReason.PrimaryKeyColumnNotNull };

        // 名前の中のバッククォートは識別子として、引用符と逆斜線は動的 SQL の文字列として二重化される
        static string QuotedInScript(string name) =>
            "`"
            + name.Replace("`", "``", StringComparison.Ordinal)
                .Replace(@"\", @"\\", StringComparison.Ordinal)
                .Replace("'", "''", StringComparison.Ordinal)
            + "`";

        static (string Table, string Column)? Rewritten(SyncStep step) =>
            step switch
            {
                AlterColumnStep alter => (alter.TableName, alter.Column.Name),
                SetColumnDescriptionStep describe => (describe.TableName, describe.ColumnName),
                MoveColumnStep move => (move.TableName, move.Column.Name),
                _ => null,
            };

        static bool Contains(
            IEnumerable<(string Table, string Column)> columns,
            string table,
            string column
        ) =>
            columns.Any(c =>
                SyncLossState.Same(c.Table, table) && SyncLossState.Same(c.Column, column)
            );
    }

    /// <summary>選択肢に、カタログが ? で返す文字（基本多言語面の外）を持つ列か</summary>
    private static bool HasLostCharacters(Column column) =>
        SyncColumnChangeRows.TypeName(column.DataType) is "enum" or "set"
        && column.DataType.Any(char.IsSurrogate);

    private static SyncLoss Rewrite(SyncStep step, string column) =>
        new(
            $"L2 {DialectNames.MySql}: {KindOf(step)} rewrites a definition the catalog cannot return",
            $"{Describe(step)} が、読み戻せない列 {column} の定義をカタログから書き直す"
        );

    /// <summary>
    /// L3：普通の列を消した後に残っている同じ表の計算列を消す文と、読む計算列を消した後に残っている計算列を消す文
    /// </summary>
    private static IEnumerable<SyncLoss> ComputedColumnsDroppedLate(
        string dialect,
        IReadOnlyList<Entity> liveEntities,
        SyncPlan plan,
        SyncLossFacts facts
    )
    {
        var drops = plan.Steps.OfType<DropColumnStep>().ToList();

        for (var i = 0; i < drops.Count; i++)
        {
            if (
                IsComputed(drops[i])
                && drops
                    .Take(i)
                    .FirstOrDefault(d =>
                        SyncLossState.Same(d.TableName, drops[i].TableName) && !IsComputed(d)
                    )
                    is { } earlier
            )
            {
                yield return new SyncLoss(
                    $"L3 {dialect}: a computed column is dropped after an ordinary column of the same table",
                    $"計算列 {drops[i].TableName}.{drops[i].ColumnName} より先に {earlier.ColumnName} を消す"
                );
            }

            if (drops.Take(i).FirstOrDefault(d => IsComputed(d) && Reads(drops[i], d)) is { } read)
            {
                yield return new SyncLoss(
                    $"L3 {dialect}: a computed column is dropped after a computed column it reads",
                    $"計算列 {drops[i].TableName}.{drops[i].ColumnName} より先に、その式が読む計算列 {read.ColumnName} を消す"
                );
            }
        }

        bool Reads(DropColumnStep reader, DropColumnStep read) =>
            SyncLossState.Same(reader.TableName, read.TableName)
            && facts.Computed.Any(c =>
                SyncLossState.Same(c.Table, reader.TableName)
                && SyncLossState.Same(c.Name, reader.ColumnName)
                && c.Columns.Contains(read.ColumnName, SyncLossState.Names)
            );

        bool IsComputed(DropColumnStep drop) =>
            liveEntities
                .Where(e => SyncLossState.Same(e.TableName, drop.TableName))
                .SelectMany(e => e.Columns)
                .Any(c => SyncLossState.Same(c.Name, drop.ColumnName) && c.IsComputed);
    }

    /// <summary>文の種類の名前</summary>
    public static string KindOf(SyncStep step)
    {
        var name = step.GetType().Name;
        return name.EndsWith("Step", StringComparison.Ordinal) ? name[..^4] : name;
    }

    private static string Describe(SyncStep step) =>
        step switch
        {
            CreateTableStep s => $"{KindOf(s)} {s.TableName}",
            DropTableStep s => $"{KindOf(s)} {s.TableName}",
            AddColumnStep s => $"{KindOf(s)} {s.TableName}.{s.Column.Name} {s.Column.DataType}",
            AlterColumnStep s =>
                $"{KindOf(s)} {s.TableName}.{s.Column.Name} {s.OldColumn?.DataType} -> {s.Column.DataType}",
            DropColumnStep s => $"{KindOf(s)} {s.TableName}.{s.ColumnName}",
            DropPrimaryKeyStep s => $"{KindOf(s)} {s.TableName}",
            AddPrimaryKeyStep s => $"{KindOf(s)} {s.TableName} ({string.Join(", ", s.Columns)})",
            DropUniqueConstraintStep s =>
                $"{KindOf(s)} {s.TableName}.{s.Name} ({string.Join(", ", s.Columns)})",
            AddUniqueConstraintStep s =>
                $"{KindOf(s)} {s.TableName}.{s.Name} ({string.Join(", ", s.Columns)})",
            DropForeignKeyStep s => $"{KindOf(s)} {s.ChildTable}.{s.Name}",
            AddForeignKeyStep s => $"{KindOf(s)} {s.ChildTable}.{s.Name}",
            SetColumnDescriptionStep s => $"{KindOf(s)} {s.TableName}.{s.ColumnName}",
            MoveColumnStep s => $"{KindOf(s)} {s.TableName}.{s.Column.Name}",
            _ => KindOf(step),
        };
}
