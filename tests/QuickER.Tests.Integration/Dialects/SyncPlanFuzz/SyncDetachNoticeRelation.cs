using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Restore;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>同期が外す制約の行き先（計画の由来や対でなく、同期の前と後の状態から決める）</summary>
internal static class SyncDetachFate
{
    /// <summary>同じ名前・同じ定義で付け直す</summary>
    public const string Readded = "re-added";

    /// <summary>同じ定義のまま、名前を変えて付け直す</summary>
    public const string Renamed = "renamed";

    /// <summary>別の定義へ変える</summary>
    public const string Changed = "changed";

    /// <summary>表か列と一緒に消える</summary>
    public const string Vanishes = "vanishes";

    /// <summary>新しい主キーが置き換える</summary>
    public const string ReplacedByPrimaryKey = "replaced-by-primary-key";
}

/// <summary>
/// 関係 N8：どの位置で止まっても、外れたままになる制約は全部、流す前の知らせが名指ししている。1 度も外れたままにならない制約は、名指ししない
/// </summary>
/// <remarks>
/// <para>
/// 知らせるべき制約は、関係 N5 と同じ見立ての DB（<see cref="SyncFailureWorld"/>）と判定役（<see cref="SyncFailureOracle"/>）で、文の切れ目ごとの
/// 「今は無い制約」を集めて作る。製品の「計画が外す制約」の一覧も、断られる理由も読まない。
/// </para>
/// <para>
/// 計画が「必ず断られる」と名指しした文の後ろも、最後まで当てて集める（関係 N5 はその手前で止まる）。知らせは、名指しが外れて先へ進んだときにも
/// 漏れてはいけない。
/// </para>
/// <para>
/// 名指しした文が付ける制約と、名前が同じ制約（同じ種類・同じ表）だけは、名指しした文が効かなかったとした並びでも見て、そこで無くなれば「出しすぎ」に
/// しない。当てた並びだけで見ると、名前が重なって断られる作り直しの新しい外部キーが古い側と並んで在ることになり（同じ名前の 2 本は DB には在りえない）、
/// 計画が外して付け直す古い側を「1 度も外れない」と答える。ほかの名前の制約は、名指しした文がある計画でも許さない。
/// </para>
/// <para>
/// DDL をトランザクションで流す方言は、失敗すると全部が巻き戻るので、知らせが空であることだけを見る。
/// </para>
/// </remarks>
internal static class SyncDetachNoticeRelation
{
    /// <summary>既知の失敗の単位の頭</summary>
    public const string UnitPrefix = "N8";

    /// <summary>知らせが言う行き先ごとの、最後の状態から決めた行き先</summary>
    /// <remarks>
    /// 「変える」と知らせた制約の前の定義は、列と一緒に消えることも（構成列が減る主キー）、ほかの制約か新しい主キーが引き継ぐこともある
    /// （2 つの制約が列の組を受け渡す変更）。同じ名前・同じ定義で残ることだけは無い。
    /// </remarks>
    private static readonly IReadOnlyDictionary<PlannedConstraintDropKind, string[]> FatesOf =
        new Dictionary<PlannedConstraintDropKind, string[]>
        {
            [PlannedConstraintDropKind.Chosen] = [],
            [PlannedConstraintDropKind.Readded] = [SyncDetachFate.Readded],
            [PlannedConstraintDropKind.Renamed] = [SyncDetachFate.Renamed],
            [PlannedConstraintDropKind.Changed] =
            [
                SyncDetachFate.Changed,
                SyncDetachFate.Vanishes,
                SyncDetachFate.Renamed,
                SyncDetachFate.ReplacedByPrimaryKey,
            ],
            [PlannedConstraintDropKind.VanishesWithTableOrColumn] = [SyncDetachFate.Vanishes],
            [PlannedConstraintDropKind.ReplacedByPrimaryKey] =
            [
                SyncDetachFate.ReplacedByPrimaryKey,
            ],
        };

    /// <summary>1 つの計画を見た結果</summary>
    /// <param name="Losses">知らせと食い違った制約</param>
    /// <param name="Cells">知らせるべき制約の、種類と行き先（<see cref="SyncDetachFate"/>）ごとの数</param>
    /// <param name="Named">知らせが名指しした制約の数</param>
    /// <param name="Silent">
    /// 制約を外す文でない文が、外した制約（文の型と制約の種類ごとの数。表と一緒に消え、「外れたまま」には数えない）
    /// </param>
    /// <param name="Collapsed">同じ定義の 2 本以上を外して、少ない本数だけ付け直す形の、制約の種類（知らせるべき制約がある定義だけを数える）</param>
    public sealed record Result(
        IReadOnlyList<SyncLoss> Losses,
        IReadOnlyDictionary<(SyncFailureConstraintKind Kind, string Fate), int> Cells,
        int Named,
        IReadOnlyDictionary<(string Step, SyncFailureConstraintKind Kind), int> Silent,
        IReadOnlyList<SyncFailureConstraintKind> Collapsed
    )
    {
        /// <summary>知らせるべき制約の数</summary>
        public int Detached => Cells.Values.Sum();

        /// <summary>「必ず断られる」と名指しした文が付ける制約と名前が同じで、その文が効かなかったとした並びでだけ無くなる、知らせが名指しした制約の数</summary>
        public int BehindRefusal { get; init; }

        /// <summary>同じ定義の 2 本を 1 本へまとめる水準（<see cref="SyncFailureRelation.RunWithDuplicates"/>）の計画か</summary>
        public bool CollapsesCopies { get; init; }
    }

    /// <summary>1 つの計画を見る</summary>
    /// <param name="dialect">方言名</param>
    /// <param name="capabilities">方言の宣言</param>
    /// <param name="before">同期の前の取込の結果</param>
    /// <param name="items">差分の項目（選択のまま）</param>
    /// <param name="plan">計画</param>
    public static Result Run(
        string dialect,
        SyncDialectCapabilities capabilities,
        SchemaImportResult before,
        IReadOnlyList<SchemaDiffItem> items,
        SyncPlan plan
    )
    {
        var losses = new List<SyncLoss>();
        var cells = new Dictionary<(SyncFailureConstraintKind, string), int>();
        var silent = new Dictionary<(string Step, SyncFailureConstraintKind Kind), int>();
        var world = SyncFailureWorld.Of(before, capabilities);
        var notice = NoticeOf(plan, before, capabilities);

        if (capabilities.TransactionalDdl)
        {
            if (notice.Count > 0)
            {
                losses.Add(
                    new SyncLoss(
                        $"{UnitPrefix} {dialect}: a notice although the whole sync rolls back",
                        string.Join(" / ", notice.Select(n => n.Text))
                    )
                );
            }

            return new Result(losses, cells, notice.Count, silent, Collapsed: []);
        }

        var choices = SyncFailureChoices.Of(items, plan, world);
        var detached = Walk(world, capabilities, choices, plan.Steps, silent);
        var surplus = notice.ToList();

        foreach (var constraint in detached)
        {
            var fate = FateOf(constraint, world, capabilities);
            cells[(constraint.Kind, fate)] = cells.GetValueOrDefault((constraint.Kind, fate)) + 1;

            var index = surplus.FindIndex(n => n.Text == constraint.ToString());

            if (index < 0)
            {
                losses.Add(
                    new SyncLoss(
                        $"{UnitPrefix} {dialect}: {constraint.Kind} ({fate}) not in the notice",
                        constraint.ToString()
                    )
                );
                continue;
            }

            var announced = surplus[index].Fate;
            surplus.RemoveAt(index);

            // 置き換える主キーが必ず断られる計画では、最後の状態にその主キーが無い
            var isReplacementRefused =
                announced == PlannedConstraintDropKind.ReplacedByPrimaryKey
                && plan.RefusedChanges.Any(r =>
                    r.Item.Kind == SchemaDiffKind.AlterPrimaryKey
                    && SchemaNames.AreSame(r.Item.TableName, constraint.Table)
                );

            if (!FatesOf[announced].Contains(fate) && !isReplacementRefused)
            {
                losses.Add(
                    new SyncLoss(
                        $"{UnitPrefix} {dialect}: {constraint.Kind} ({fate}) announced as {announced}",
                        constraint.ToString()
                    )
                );
            }
        }

        var behindRefusal = 0;

        if (surplus.Count > 0 && plan.RefusedChanges.Count > 0)
        {
            var unaffected = SyncFailureWorld.Of(before, capabilities);
            var refusedAdditions = plan
                .Steps.Where(step => SyncFailureRelation.IsRefused(plan, step))
                .Select(unaffected.ConstraintAddedBy)
                .OfType<SyncFailureConstraint>()
                .ToList();

            foreach (
                var constraint in Walk(
                        unaffected,
                        capabilities,
                        choices,
                        plan.Steps.Where(step => !SyncFailureRelation.IsRefused(plan, step)),
                        silent: []
                    )
                    .Where(c => refusedAdditions.Exists(added => HasSameName(added, c)))
            )
            {
                behindRefusal += surplus.RemoveAll(n =>
                    n.Text == constraint.ToString()
                    && FatesOf[n.Fate].Contains(FateOf(constraint, unaffected, capabilities))
                );
            }
        }

        losses.AddRange(
            surplus.Select(named => new SyncLoss(
                $"{UnitPrefix} {dialect}: {named.Kind} in the notice although it is never left out",
                named.Text
            ))
        );
        // 計画は、消える制約を先に自分の文で外す。文に伴って黙って消えるのは、消える表自身の主キーと一意制約だけ
        losses.AddRange(
            silent
                .Keys.Where(key =>
                    key.Step != nameof(DropTableStep)
                    || key.Kind == SyncFailureConstraintKind.ForeignKey
                )
                .Select(key => new SyncLoss(
                    $"{UnitPrefix} {dialect}: {key.Step} takes a {key.Kind} away without a statement that drops it",
                    key.Step
                ))
        );
        var collapsed = choices
            .Drops.GroupBy(d => d.Definition, StringComparer.Ordinal)
            .Where(g =>
                choices.Adds.Count(a => a.Definition == g.Key) is var added
                && added > 0
                && added < g.Count()
                && detached.Any(c => c.Definition == g.Key)
            )
            .Select(g => g.First().Kind)
            .ToList();
        return new Result(losses, cells, notice.Count, silent, collapsed)
        {
            BehindRefusal = behindRefusal,
        };
    }

    /// <summary>期待の行・行列の図の組から作った計画を見る</summary>
    /// <param name="dialect">方言名</param>
    /// <param name="world">図の組</param>
    /// <param name="items">差分の項目（選択のまま）</param>
    /// <param name="plan">計画</param>
    public static Result Run(
        string dialect,
        ExpectationWorld world,
        IReadOnlyList<SchemaDiffItem> items,
        SyncPlan plan
    ) =>
        Run(
            dialect,
            world.Capabilities,
            SyncDetachNoticeText.ImportOf(
                dialect,
                world.Live.Entities,
                world.Live.Relationships,
                world.Live.PrimaryKeyNames,
                world.Live.AutoIncrementColumns
            ),
            items,
            plan
        );

    /// <summary>
    /// 既定の種と決定的な行の全部を流したのに、起きるはずの種類 × 行き先の組・表と一緒に消える制約・同じ定義の本数が減る形が、
    /// 1 度も起きなかったか
    /// </summary>
    /// <param name="dialect">方言名</param>
    /// <param name="capabilities">方言の宣言</param>
    /// <param name="results">結果</param>
    public static IEnumerable<string> CoverageProblems(
        string dialect,
        SyncDialectCapabilities capabilities,
        IReadOnlyCollection<Result> results
    )
    {
        if (capabilities.TransactionalDdl)
        {
            yield break;
        }

        (SyncFailureConstraintKind Kind, string Fate)[] required =
        [
            (SyncFailureConstraintKind.ForeignKey, SyncDetachFate.Readded),
            (SyncFailureConstraintKind.ForeignKey, SyncDetachFate.Renamed),
            (SyncFailureConstraintKind.ForeignKey, SyncDetachFate.Changed),
            (SyncFailureConstraintKind.ForeignKey, SyncDetachFate.Vanishes),
            (SyncFailureConstraintKind.PrimaryKey, SyncDetachFate.Changed),
            (SyncFailureConstraintKind.PrimaryKey, SyncDetachFate.Vanishes),
            (SyncFailureConstraintKind.UniqueConstraint, SyncDetachFate.Renamed),
            (SyncFailureConstraintKind.UniqueConstraint, SyncDetachFate.Changed),
            (SyncFailureConstraintKind.UniqueConstraint, SyncDetachFate.Vanishes),
            .. capabilities.SupportsUniqueConstraintOnPrimaryKey
                ? Array.Empty<(SyncFailureConstraintKind, string)>()
                :
                [
                    (
                        SyncFailureConstraintKind.UniqueConstraint,
                        SyncDetachFate.ReplacedByPrimaryKey
                    ),
                ],
        ];

        foreach (var cell in required.Where(cell => !results.Any(r => r.Cells.ContainsKey(cell))))
        {
            yield return $"{dialect}: relation {UnitPrefix}: no sync took out a {cell.Kind} that is {cell.Fate}";
        }

        SyncFailureConstraintKind[] dropped =
        [
            SyncFailureConstraintKind.PrimaryKey,
            SyncFailureConstraintKind.UniqueConstraint,
        ];

        foreach (
            var kind in dropped.Where(kind =>
                !results.Any(r => r.Silent.ContainsKey((nameof(DropTableStep), kind)))
            )
        )
        {
            yield return $"{dialect}: relation {UnitPrefix}: no dropped table took its {kind} with it";
        }

        // 一意制約では起きない：差分は列の並びが同じ一意制約を名前が違っても組むので、新しい名前の 1 本は DB の 2 本の片方と組み、
        // もう片方の削除だけが残る
        if (
            capabilities.AllowsDuplicateForeignKeyDefinitions
            && !results.Any(r =>
                r.CollapsesCopies && r.Collapsed.Contains(SyncFailureConstraintKind.ForeignKey)
            )
        )
        {
            yield return $"{dialect}: relation {UnitPrefix}: the level that collapses copies replaced no two foreign keys with one";
        }
    }

    /// <summary>見た計画の数と、種類 × 行き先ごとの件数の文</summary>
    /// <param name="results">結果</param>
    public static string Describe(IReadOnlyCollection<Result> results) =>
        $"relation {UnitPrefix} saw {results.Count} plans, {results.Count(r => r.Detached > 0)} take constraints out "
        + $"({results.Sum(r => r.Detached)} constraints, {results.Sum(r => r.Named)} named, "
        + $"{results.Sum(r => r.BehindRefusal)} only where a refused statement reuses the name), "
        + $"{results.Sum(r => r.Collapsed.Count)} collapse duplicates; "
        + string.Join(
            ", ",
            results
                .SelectMany(r => r.Cells)
                .GroupBy(c => c.Key)
                .OrderBy(g => g.Key.Kind)
                .ThenBy(g => g.Key.Fate, StringComparer.Ordinal)
                .Select(g => $"{g.Key.Kind}/{g.Key.Fate}={g.Sum(c => c.Value)}")
        )
        + "; "
        + string.Join(
            ", ",
            results
                .SelectMany(r => r.Silent)
                .GroupBy(c => c.Key)
                .OrderBy(g => g.Key)
                .Select(g => $"{g.Key.Step}/{g.Key.Kind}={g.Sum(c => c.Value)}")
        );

    /// <summary>文を最後まで当て、文の切れ目のどれかで「今は無い」になる制約を集める（初めて無くなった順）</summary>
    /// <param name="world">同期の前の状態（最後の状態まで進める）</param>
    /// <param name="capabilities">方言の宣言</param>
    /// <param name="choices">利用者が選んだ変更（同期の前の状態から作ったもの）</param>
    /// <param name="steps">当てる文</param>
    /// <param name="silent">制約を外す文でない文が外した制約を数える先</param>
    private static List<SyncFailureConstraint> Walk(
        SyncFailureWorld world,
        SyncDialectCapabilities capabilities,
        SyncFailureChoices choices,
        IEnumerable<SyncStep> steps,
        Dictionary<(string Step, SyncFailureConstraintKind Kind), int> silent
    )
    {
        var detached = new List<SyncFailureConstraint>();
        var arms = new HashSet<string>(StringComparer.Ordinal);

        foreach (var step in steps)
        {
            var present = world.Constraints.ToList();
            world.Apply(step);

            if (step is not (DropPrimaryKeyStep or DropUniqueConstraintStep or DropForeignKeyStep))
            {
                foreach (var gone in present.Except(world.Constraints))
                {
                    var key = (step.GetType().Name, gone.Kind);
                    silent[key] = silent.GetValueOrDefault(key) + 1;
                }
            }

            foreach (
                var constraint in SyncFailureOracle.Missing(world, choices, capabilities, arms)
            )
            {
                if (!detached.Contains(constraint))
                {
                    detached.Add(constraint);
                }
            }
        }

        return detached;
    }

    /// <summary>流す前の知らせが名指しした制約（種類・表・名前・定義の文と、知らせが言う行き先）</summary>
    private static List<(
        ConstraintNameKind Kind,
        string Text,
        PlannedConstraintDropKind Fate
    )> NoticeOf(SyncPlan plan, SchemaImportResult before, SyncDialectCapabilities capabilities) =>
        [
            .. SyncDetachNoticeText
                .Of(plan, before, capabilities)
                .Select(d => (d.Constraint.Kind, SyncFailureWorld.Describe(d.Constraint), d.Kind)),
        ];

    /// <summary>同じ種類・同じ表の制約で、DB が覚える名前が同じか（名前の無い制約は偽）</summary>
    private static bool HasSameName(SyncFailureConstraint one, SyncFailureConstraint other) =>
        one.Name is not null
        && one.Kind == other.Kind
        && SchemaNames.AreSame(one.Table, other.Table)
        && string.Equals(one.Name, other.Name, StringComparison.Ordinal);

    /// <summary>外れた制約の行き先を、同期を最後まで流した状態から決める</summary>
    private static string FateOf(
        SyncFailureConstraint constraint,
        SyncFailureWorld end,
        SyncDialectCapabilities capabilities
    )
    {
        var same = end.Constraints.Where(c => c.Definition == constraint.Definition).ToList();
        return same.Any(c => string.Equals(c.Name, constraint.Name, StringComparison.Ordinal))
                ? SyncDetachFate.Readded
            : same.Count > 0 ? SyncDetachFate.Renamed
            : !end.HasTablesAndColumnsOf(constraint) ? SyncDetachFate.Vanishes
            : constraint.Kind == SyncFailureConstraintKind.UniqueConstraint
            && !capabilities.SupportsUniqueConstraintOnPrimaryKey
            && end.Constraints.Any(c =>
                c.Kind == SyncFailureConstraintKind.PrimaryKey
                && SchemaNames.AreSame(c.Table, constraint.Table)
                && SyncFailureWorld.SameColumns(c.Columns, constraint.Columns)
            )
                ? SyncDetachFate.ReplacedByPrimaryKey
            : SyncDetachFate.Changed;
    }
}
