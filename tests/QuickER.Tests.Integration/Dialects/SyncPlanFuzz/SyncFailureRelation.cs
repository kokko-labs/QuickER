using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Restore;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>同期が止まった位置の分け方（既知の失敗と件数の表の列）</summary>
internal static class SyncFailurePosition
{
    /// <summary>計画が最初に制約を外した直後</summary>
    public const string AfterFirstDrop = "after-first-drop";

    /// <summary>制約を外した後で、まだ 1 つも付け直していない所</summary>
    public const string Between = "between";

    /// <summary>付け直しを 1 つ以上流した後</summary>
    public const string DuringReadds = "during-re-adds";

    /// <summary>DB を 2 回以上変える 1 つの文の途中</summary>
    public const string InsideStatement = "inside-statement";
}

/// <summary>計画の 1 つの文が、DB の定義を何回変えるか</summary>
/// <remarks>
/// 2 回以上変える文は、途中で断られると、計画の文の切れ目に無い状態で止まる。文の型を足したら、ここへ答えを書かないと
/// <see cref="SyncLossMatrixTests"/> が名指しする。
/// </remarks>
internal static class SyncStatementChanges
{
    /// <summary>文の型ごとの回数（方言で違う文は <see cref="Exceptions"/> が上書きする）</summary>
    public static IReadOnlyDictionary<Type, int> Counts { get; } =
        new Dictionary<Type, int>
        {
            [typeof(CreateTableStep)] = 1,
            [typeof(DropTableStep)] = 1,
            [typeof(AddColumnStep)] = 1,
            [typeof(AlterColumnStep)] = 1,
            [typeof(DropColumnStep)] = 1,
            [typeof(MoveColumnStep)] = 1,
            [typeof(AddPrimaryKeyStep)] = 1,
            [typeof(DropPrimaryKeyStep)] = 1,
            [typeof(AddUniqueConstraintStep)] = 1,
            [typeof(DropUniqueConstraintStep)] = 1,
            [typeof(AddForeignKeyStep)] = 1,
            [typeof(DropForeignKeyStep)] = 1,
            [typeof(SetTableDescriptionStep)] = 1,
            [typeof(SetColumnDescriptionStep)] = 1,
            [typeof(RebuildTableStep)] = 1,
        };

    /// <summary>DDL を文ごとに確定する方言で、2 回以上変える文</summary>
    /// <remarks>
    /// MySQL の外部キーを外す文は、外部キーを外した後に、同じ名前の索引を消すか名前を変える。ほかの文は SQL では数文になっても、
    /// 定義を変えるのは 1 回だけ。
    /// </remarks>
    public static IReadOnlyDictionary<(string Dialect, Type Step), int> Exceptions { get; } =
        new Dictionary<(string, Type), int>
        {
            [(DialectNames.MySql, typeof(DropForeignKeyStep))] = 2,
        };

    /// <summary>この方言でこの文が DB の定義を変える回数</summary>
    public static int CountOf(string dialect, SyncStep step) =>
        Exceptions.TryGetValue((dialect, step.GetType()), out var count)
            ? count
            : Counts[step.GetType()];
}

/// <summary>利用者が選び、計画が流す変更のうち、制約の有無を決めるもの（計画の文の由来でなく、差分の項目から作る）</summary>
/// <param name="Drops">選んだ制約の削除（作り直しの古い側は含まない）</param>
/// <param name="Adds">選んだ制約の追加（作り直しの新しい側を含む）</param>
/// <param name="Replacements">選んだ作り直し（古い定義と新しい定義）</param>
internal sealed record SyncFailureChoices(
    IReadOnlyList<SyncFailureConstraint> Drops,
    IReadOnlyList<SyncFailureConstraint> Adds,
    IReadOnlyList<(SyncFailureConstraint Old, SyncFailureConstraint New)> Replacements
)
{
    /// <summary>選んだ項目のうち、計画が外さなかったものから作る</summary>
    /// <param name="items">差分の項目</param>
    /// <param name="plan">計画（外した項目だけを読む）</param>
    /// <param name="before">同期の前の状態</param>
    public static SyncFailureChoices Of(
        IEnumerable<SchemaDiffItem> items,
        SyncPlan plan,
        SyncFailureWorld before
    ) =>
        Of(
            items.Where(i =>
                i.IsSelected && !plan.ExcludedItems.Contains(i, ReferenceEqualityComparer.Instance)
            ),
            before
        );

    /// <summary>選んだ項目だけから作る</summary>
    /// <param name="selected">選んだ項目（計画が外した項目は除いて渡す）</param>
    /// <param name="before">同期の前の状態</param>
    public static SyncFailureChoices Of(
        IEnumerable<SchemaDiffItem> selected,
        SyncFailureWorld before
    )
    {
        var drops = new List<SyncFailureConstraint>();
        var adds = new List<SyncFailureConstraint>();
        var replacements = new List<(SyncFailureConstraint, SyncFailureConstraint)>();

        foreach (var item in selected)
        {
            switch (item.Kind)
            {
                case SchemaDiffKind.DropForeignKey:
                    drops.Add(before.ForeignKeyOf(item));
                    break;
                case SchemaDiffKind.AddForeignKey:
                    adds.Add(before.ForeignKeyOf(item));
                    break;
                case SchemaDiffKind.AlterForeignKey:
                    adds.Add(before.ForeignKeyOf(item));
                    replacements.Add(
                        (before.ForeignKeyOf(item.ReplacedForeignKey!), before.ForeignKeyOf(item))
                    );
                    break;
                case SchemaDiffKind.DropUniqueConstraint:
                    drops.Add(before.UniqueOf(item));
                    break;
                case SchemaDiffKind.AddUniqueConstraint:
                    adds.Add(before.UniqueOf(item));
                    break;
                case SchemaDiffKind.AlterUniqueConstraint:
                    adds.Add(before.UniqueOf(item));
                    replacements.Add(
                        (before.UniqueOf(item.ReplacedUniqueConstraint!), before.UniqueOf(item))
                    );
                    break;
                case SchemaDiffKind.AlterPrimaryKey:
                    var current = before.Before.FirstOrDefault(c =>
                        c.Kind == SyncFailureConstraintKind.PrimaryKey
                        && SchemaNames.AreSame(c.Table, item.TableName)
                    );
                    var columns = item.Entity!.GetPrimaryKeyColumnsInOrder();

                    if (columns.Count == 0)
                    {
                        drops.AddRange(current is null ? [] : [current]);
                        break;
                    }

                    var replaced = SyncFailureWorld.PrimaryKey(
                        item.TableName,
                        null,
                        [.. columns.Select(c => c.Name)]
                    );
                    adds.Add(replaced);

                    if (current is not null)
                    {
                        replacements.Add((current, replaced));
                    }

                    break;
            }
        }

        return new SyncFailureChoices(drops, adds, replacements);
    }

    /// <summary>
    /// 制約どうしが定義を受け渡す形（作り直しの新しい定義が、この同期で外れるほかの制約の古い定義と同じ）の名前
    /// </summary>
    /// <remarks>
    /// 新しく付いた 1 本を、ほかの制約の「同じ定義」にだけ数えると、作り直した制約が付いているのに「無い」と答える形。主キーと一意制約は、
    /// 同じ列の並びを受け渡す形を数える。
    /// </remarks>
    public IEnumerable<string> Handovers() =>
        from replacement in Replacements
        from old in Replacements.Select(r => r.Old).Concat(Drops)
        where !ReferenceEquals(old, replacement.Old)
        let added = replacement.New
        where
            added.Kind == old.Kind
                ? added.Definition == old.Definition
                : added.Kind != SyncFailureConstraintKind.ForeignKey
                    && old.Kind != SyncFailureConstraintKind.ForeignKey
                    && SchemaNames.AreSame(added.Table, old.Table)
                    && SyncFailureWorld.SameColumns(added.Columns, old.Columns)
        select HandoverName(old.Kind, added.Kind);

    /// <summary>受け渡しの形の名前</summary>
    /// <param name="from">渡す側（外れる制約）の種類</param>
    /// <param name="to">受け取る側（作り直す制約）の種類</param>
    public static string HandoverName(
        SyncFailureConstraintKind from,
        SyncFailureConstraintKind to
    ) => $"handover {from} -> {to}";
}

/// <summary>止まった位置の状態から、「同期の前にはあって、今は無い」制約の一覧を独立に作る判定役</summary>
/// <remarks>
/// <para>
/// 決まりは 5 つ：同期の前にあった制約から始める・同じ定義の制約を本数で組にする（名前も同じものが先）・表と列（外部キーは親も）が今も
/// 全部あるものだけを残す・利用者が選んだ削除を引く・この同期で付いた主キーが置き換えた一意制約を引く。DB が断る理由は 1 つも読まない。
/// </para>
/// <para>
/// 作り直しの新しい定義が付いていれば、古い定義は「無い」と数えない。新しい定義と同じ制約が前から在る形で取り違えないよう、この同期で新しく
/// 付いた制約（前に在った制約と、名前も定義も同じものを組にした残り）とだけ、1 本ずつ組にする。新しく付いた制約は、ほかの制約の「同じ定義」とも数えてよい
/// （2 つの制約が列の組を受け渡す変更で、1 つが両方の答えになる）。
/// </para>
/// </remarks>
internal static class SyncFailureOracle
{
    /// <summary>答えを動かした決まりの名前（空振りの検査が数える）</summary>
    public static class Arm
    {
        /// <summary>名前は違うが同じ定義の制約が付いていた</summary>
        public const string SameDefinition = "same-definition";

        /// <summary>作り直しの新しい定義が付いていた</summary>
        public const string Replaced = "replaced";

        /// <summary>表か列が無くなっていた</summary>
        public const string Vanished = "vanished";

        /// <summary>利用者が削除を選んだ</summary>
        public const string ChosenDrop = "chosen-drop";

        /// <summary>選んだ削除が、選んだ同じ定義の追加（改名など）の前で止まって「無い」に残った</summary>
        public const string ChosenDropAwaitingSameAdd = "chosen-drop-awaiting-same-add";

        /// <summary>この同期で付いた主キーが置き換えた</summary>
        public const string ReplacedByPrimaryKey = "replaced-by-primary-key";

        /// <summary>同じ定義の制約の一部だけが無かった</summary>
        public const string PartOfDuplicates = "part-of-duplicates";

        /// <summary>既定名でない主キーを付け直した（無い制約の答えは動かさない。最後の状態の名前の検査が空振りしない印）</summary>
        public const string KeptPrimaryKeyName = "kept-primary-key-name";
    }

    /// <summary>今は無い制約の一覧</summary>
    /// <param name="world">止まった位置の状態</param>
    /// <param name="choices">利用者が選んだ変更</param>
    /// <param name="capabilities">方言の宣言</param>
    /// <param name="arms">答えを動かした決まりを書き込む先</param>
    public static IReadOnlyList<SyncFailureConstraint> Missing(
        SyncFailureWorld world,
        SyncFailureChoices choices,
        SyncDialectCapabilities capabilities,
        ISet<string> arms
    )
    {
        var present = world.Constraints.ToList();
        var missing = world
            .Before.Where(c => !Take(present, p => p.Definition == c.Definition && SameName(p, c)))
            .ToList();
        // 前に在った制約と、名前も定義も同じものを 1 本ずつ組にした残りが、この同期で新しく付いた制約
        var added = present.ToList();

        // 新しい名前まで同じものを先に組にする。「同じ定義」より先に見る：同じ定義の 2 本の片方の定義を変え、もう片方の名前だけを変える
        // 変更で、変えた方が「同じ定義」の 1 本を取ると、名前だけを変えた方が「無い」に残る
        Settle(Arm.Replaced, c => IsReplaced(c, (p, r) => SameName(p, r)));
        Settle(Arm.Replaced, c => IsReplaced(c, (_, _) => true));
        Settle(Arm.SameDefinition, c => Take(present, p => p.Definition == c.Definition));
        Settle(Arm.Vanished, c => !world.HasTablesAndColumnsOf(c));

        // 選んだ削除は、同じ定義の追加で埋め合わせた分を除いた本数だけ引く。引くのは選んだ名前のものが先
        foreach (var drops in choices.Drops.GroupBy(d => d.Definition, StringComparer.Ordinal))
        {
            var count = drops.Count() - choices.Adds.Count(a => a.Definition == drops.Key);
            var candidates = missing
                .Where(c => c.Definition == drops.Key)
                .OrderBy(c => drops.Any(d => SameName(d, c)) ? 0 : 1)
                .Take(Math.Max(0, count))
                .ToHashSet(ReferenceEqualityComparer.Instance);
            Settle(Arm.ChosenDrop, candidates.Contains);

            if (
                choices.Adds.Any(a => a.Definition == drops.Key)
                && missing.Any(c => c.Definition == drops.Key)
            )
            {
                arms.Add(Arm.ChosenDropAwaitingSameAdd);
            }
        }

        if (!capabilities.SupportsUniqueConstraintOnPrimaryKey)
        {
            Settle(
                Arm.ReplacedByPrimaryKey,
                c =>
                    c.Kind == SyncFailureConstraintKind.UniqueConstraint
                    && world.Constraints.Any(p =>
                        p.Kind == SyncFailureConstraintKind.PrimaryKey
                        && !world.Before.Contains(p)
                        && SchemaNames.AreSame(p.Table, c.Table)
                        && SyncFailureWorld.SameColumns(p.Columns, c.Columns)
                    )
            );
        }

        if (missing.Any(c => world.Constraints.Any(p => p.Definition == c.Definition)))
        {
            arms.Add(Arm.PartOfDuplicates);
        }

        return missing;

        bool IsReplaced(
            SyncFailureConstraint constraint,
            Func<SyncFailureConstraint, SyncFailureConstraint, bool> names
        ) =>
            choices.Replacements.Any(r =>
                r.Old.Definition == constraint.Definition
                && (r.Old.Name is null || SameName(r.Old, constraint))
                && Take(added, p => p.Definition == r.New.Definition && names(p, r.New))
            );

        void Settle(string arm, Func<SyncFailureConstraint, bool> settles)
        {
            if (missing.RemoveAll(c => settles(c)) > 0)
            {
                arms.Add(arm);
            }
        }
    }

    /// <summary>名前が綴りまで同じか（どちらも DB が覚える綴り。大文字小文字だけが違う 2 本を取り違えない）</summary>
    private static bool SameName(SyncFailureConstraint first, SyncFailureConstraint second) =>
        string.Equals(first.Name, second.Name, StringComparison.Ordinal);

    private static bool Take(
        List<SyncFailureConstraint> source,
        Predicate<SyncFailureConstraint> match
    )
    {
        var index = source.FindIndex(match);

        if (index < 0)
        {
            return false;
        }

        source.RemoveAt(index);
        return true;
    }
}

/// <summary>
/// 関係 N5：計画のどの位置で止まっても、製品の「今は無い制約」の一覧が、独立に作った一覧と同じ（漏れも出しすぎも無い）。製品の戻す文を
/// 全部当てると、今は無い制約が 1 つも残らない
/// </summary>
/// <remarks>
/// <para>
/// 製品の側は、同期のダイアログと同じ入口（<see cref="MissingConstraintTracker"/> と <see cref="ConstraintRestorePlans"/>）を通す。
/// </para>
/// <para>
/// 同期の前の状態へ計画の文を先頭から 1 つずつ当て、当てるたびに「そこで止まった DB」を取込の結果の形で製品へ渡す。断られる理由は
/// 一切読まないので、断られる理由が増えても直さなくてよい。計画が「必ず断られる」と名指しした文だけは、その手前までで止める（その後ろの
/// 状態は起きないので、「選んだ変更が残った」「戻した後も一覧に残る」と偽の答えを出す）。
/// </para>
/// <para>
/// DDL をトランザクションで流す方言は、失敗すれば位置 0（同期の前のまま）になり、一覧は空。巻き戻らなかったと仮定した残りの位置も同じ関係で
/// 見る。表を作り直す計画は、途中の表の名前が図に無いので、始めと終わりだけを見る。
/// </para>
/// </remarks>
internal static class SyncFailureRelation
{
    /// <summary>違反と既知の失敗の単位の頭</summary>
    public const string Prefix = "relation N5: ";

    /// <summary>1 つの計画を流した結果</summary>
    /// <param name="Problems">見立ての状態の自己検査の違反</param>
    /// <param name="Losses">製品の一覧が独立の一覧と違った位置と制約（既知の失敗と照合する）</param>
    /// <param name="Positions">止めた位置の数</param>
    /// <param name="ListedPositions">一覧が 1 件以上になるはずの位置の数</param>
    /// <param name="Arms">答えを動かした決まりと、受け渡しの形（<see cref="SyncFailureChoices.Handovers"/>）</param>
    /// <param name="Cells">制約の種類と止めた位置ごとの、一覧に出るはずの制約の数</param>
    public sealed record Result(
        IReadOnlyList<string> Problems,
        IReadOnlyList<SyncLoss> Losses,
        int Positions,
        int ListedPositions,
        IReadOnlySet<string> Arms,
        IReadOnlyDictionary<(SyncFailureConstraintKind Kind, string Position), int> Cells
    );

    /// <summary>
    /// 既定の種の全部を流したのに、起きるはずの決まりか、制約の種類 × 止めた位置の組が 1 度も起きなかったか
    /// </summary>
    /// <param name="dialect">方言名</param>
    /// <param name="capabilities">方言の宣言</param>
    /// <param name="rebuilds">計画が表の作り直しになる方言か（始めと終わりでしか止まらないので、無い制約は出ない）</param>
    /// <param name="results">種の結果</param>
    public static IEnumerable<string> CoverageProblems(
        string dialect,
        SyncDialectCapabilities capabilities,
        bool rebuilds,
        IReadOnlyCollection<Result> results
    )
    {
        var arms = results.SelectMany(r => r.Arms).ToHashSet(StringComparer.Ordinal);
        // 表を作り直す方言（SQLite）は制約の名前を DB に残さず、作り直しを列の組で組にするので、「名前は違うが同じ定義」と、
        // 同じ種類の制約どうしが列の組を受け渡す形は種に求めない
        string[] requiredArms =
        [
            .. rebuilds
                ? Array.Empty<string>()
                :
                [
                    SyncFailureOracle.Arm.SameDefinition,
                    SyncFailureOracle.Arm.ChosenDropAwaitingSameAdd,
                    SyncFailureChoices.HandoverName(
                        SyncFailureConstraintKind.ForeignKey,
                        SyncFailureConstraintKind.ForeignKey
                    ),
                    SyncFailureChoices.HandoverName(
                        SyncFailureConstraintKind.UniqueConstraint,
                        SyncFailureConstraintKind.UniqueConstraint
                    ),
                ],
            SyncFailureOracle.Arm.Replaced,
            SyncFailureOracle.Arm.Vanished,
            SyncFailureOracle.Arm.ChosenDrop,
            SyncFailureChoices.HandoverName(
                SyncFailureConstraintKind.PrimaryKey,
                SyncFailureConstraintKind.UniqueConstraint
            ),
            SyncFailureChoices.HandoverName(
                SyncFailureConstraintKind.UniqueConstraint,
                SyncFailureConstraintKind.PrimaryKey
            ),
            .. capabilities.SupportsUniqueConstraintOnPrimaryKey
                ? Array.Empty<string>()
                : [SyncFailureOracle.Arm.ReplacedByPrimaryKey],
            // 主キーの名前を覚える方言だけ（MySQL・SQLite の主キーは名前を持たない）
            .. dialect is DialectNames.SqlServer or DialectNames.PostgreSql or DialectNames.Oracle
                ? [SyncFailureOracle.Arm.KeptPrimaryKeyName]
                : Array.Empty<string>(),
            .. capabilities.AllowsDuplicateForeignKeyDefinitions && !rebuilds
                ? [SyncFailureOracle.Arm.PartOfDuplicates]
                : Array.Empty<string>(),
        ];

        foreach (var arm in requiredArms.Where(arm => !arms.Contains(arm)))
        {
            yield return $"{dialect}: {Prefix}no stopped sync was decided by {arm}";
        }

        if (rebuilds)
        {
            yield break;
        }

        var cells = results.SelectMany(r => r.Cells.Keys).ToHashSet();

        foreach (var kind in Enum.GetValues<SyncFailureConstraintKind>())
        {
            string[] requiredPositions =
            [
                SyncFailurePosition.AfterFirstDrop,
                SyncFailurePosition.Between,
                SyncFailurePosition.DuringReadds,
                .. SyncStatementChanges.Exceptions.Keys.Any(k => k.Dialect == dialect)
                    ? [SyncFailurePosition.InsideStatement]
                    : Array.Empty<string>(),
            ];

            foreach (var position in requiredPositions.Where(p => !cells.Contains((kind, p))))
            {
                yield return $"{dialect}: {Prefix}no stopped sync missed a {kind} at {position}";
            }
        }
    }

    /// <summary>制約の種類と止めた位置ごとの件数の文</summary>
    /// <param name="results">結果</param>
    public static string DescribeCells(IEnumerable<Result> results) =>
        string.Join(
            ", ",
            results
                .SelectMany(r => r.Cells)
                .GroupBy(c => c.Key)
                .OrderBy(g => g.Key.Kind)
                .ThenBy(g => g.Key.Position, StringComparer.Ordinal)
                .Select(g => $"{g.Key.Kind}@{g.Key.Position}={g.Sum(c => c.Value)}")
        );

    /// <summary>1 つの計画を、どの位置でも止めてみる</summary>
    /// <param name="dialect">方言名</param>
    /// <param name="capabilities">方言の宣言</param>
    /// <param name="before">同期の前の取込の結果</param>
    /// <param name="targetEntities">目標の図の表</param>
    /// <param name="targetRelationships">目標の図のリレーション</param>
    /// <param name="items">差分の項目（選択のまま）</param>
    /// <param name="plan">計画</param>
    /// <param name="build">計画から方言の同期スクリプトを作る関数</param>
    /// <param name="tableSchema">図のスキーマの名前（指定が無ければ null）</param>
    public static Result Run(
        string dialect,
        SyncDialectCapabilities capabilities,
        SchemaImportResult before,
        IReadOnlyList<Entity> targetEntities,
        IReadOnlyList<Relationship> targetRelationships,
        IReadOnlyList<SchemaDiffItem> items,
        SyncPlan plan,
        Func<SyncPlan, string> build,
        string? tableSchema
    )
    {
        var restored = new HashSet<string>(StringComparer.Ordinal);
        var world = SyncFailureWorld.Of(before, capabilities);
        var choices = SyncFailureChoices.Of(items, plan, world);
        var problems = new List<string>();
        var losses = new List<SyncLoss>();
        var arms = choices.Handovers().ToHashSet(StringComparer.Ordinal);
        var rebuilds = plan.Steps.Any(s => s is RebuildTableStep);
        var cells = new Dictionary<(SyncFailureConstraintKind Kind, string Position), int>();
        var (positions, listed) = (0, 0);
        var dropped = false;
        var readded = false;

        // 位置 0：巻き戻った同期と、最初の文が断られた同期。何も失われていない
        Stop(0, SyncFailurePosition.Between);

        // 必ず断られる文の後の状態は、どの DB にも無い
        var reached = StepsBeforeRefusal(plan);

        for (var i = 0; i < reached; i++)
        {
            var step = plan.Steps[i];
            var count = world.Constraints.Count;
            world.Apply(step);
            var drops =
                step is DropPrimaryKeyStep or DropUniqueConstraintStep or DropForeignKeyStep
                && world.Constraints.Count < count;

            if (rebuilds && i < plan.Steps.Count - 1)
            {
                continue;
            }

            if (SyncStatementChanges.CountOf(dialect, step) > 1)
            {
                // 途中の状態は、制約の一覧の上では文の後と同じ（残るのは索引だけ）
                Stop(i + 1, SyncFailurePosition.InsideStatement);
            }

            readded |=
                step
                    is AddPrimaryKeyStep { Pair: not null }
                        or AddUniqueConstraintStep { Pair: not null }
                        or AddForeignKeyStep { Pair: not null };
            Stop(
                i + 1,
                drops && !dropped ? SyncFailurePosition.AfterFirstDrop
                    : readded ? SyncFailurePosition.DuringReadds
                    : SyncFailurePosition.Between
            );
            dropped |= drops;
        }

        problems.AddRange(world.Problems.Select(p => $"{Prefix}the assumed database: {p}"));

        if (reached == plan.Steps.Count)
        {
            problems.AddRange(EndProblems());
        }

        return new Result(problems, losses, positions, listed, arms, cells);

        void Stop(int applied, string position)
        {
            positions++;
            var after = world.ToImport();
            var expected = SyncFailureOracle
                .Missing(world, choices, capabilities, arms)
                .Select(c => (c.Kind, Text: c.ToString()))
                .ToList();
            listed += expected.Count > 0 ? 1 : 0;
            var tracker = new MissingConstraintTracker(capabilities);
            tracker.Begin(before, plan);
            var product = tracker.Observe(after);
            var surplus = product.Select(m => SyncFailureWorld.Describe(m.Constraint)).ToList();

            foreach (var (kind, text) in expected)
            {
                cells[(kind, position)] = cells.GetValueOrDefault((kind, position)) + 1;

                if (!surplus.Remove(text))
                {
                    losses.Add(
                        new SyncLoss(
                            $"N5 {dialect}: {kind} not listed [{position}]",
                            $"after {applied} of {plan.Steps.Count} statements: {text}"
                        )
                    );
                }
            }

            losses.AddRange(
                surplus.Select(text => new SyncLoss(
                    $"N5 {dialect}: listed although nothing is missing [{position}]",
                    $"after {applied} of {plan.Steps.Count} statements: {text}"
                ))
            );

            if (product.Count > 0)
            {
                problems.AddRange(
                    RestoreProblems(tracker, product)
                        .Select(p =>
                            $"{Prefix}after {applied} of {plan.Steps.Count} statements: {p}"
                        )
                );
            }
        }

        // 製品の戻す文を、止まった状態の写しへ全部当てる
        IEnumerable<string> RestoreProblems(
            MissingConstraintTracker tracker,
            IReadOnlyList<MissingConstraint> product
        )
        {
            var fork = world.Fork();
            var plans = ConstraintRestorePlans.Of(
                product.Select(m => m.Constraint),
                tracker.Present,
                capabilities
            );
            var early = new List<SyncFailureConstraint>();

            foreach (var restore in plans)
            {
                var step = restore.Plan.Steps.Single();
                var constraint = fork.ConstraintAddedBy(step)!;

                if (constraint.ToString() != SyncFailureWorld.Describe(restore.Constraint))
                {
                    yield return $"the restore of {SyncFailureWorld.Describe(restore.Constraint)} adds {constraint}";
                }

                if (constraint.ParentTable is not null)
                {
                    if (!HasParentKey(fork, constraint))
                    {
                        early.Add(constraint);
                    }
                    else if (
                        capabilities.ReferencedKeyRequiresSameColumnOrder
                        && !HasParentKey(fork, constraint, ordered: true)
                    )
                    {
                        yield return $"the restore of {constraint} writes the columns in an order no key has: ({string.Join(", ", constraint.ParentColumns)})";
                    }
                }

                fork.Apply(step);

                // SQL は、同じ計画が同じ制約を付けるときの文と同じ（制約ごとに 1 回だけ組む）。方言が表せない参照アクションの注記は、図の値を
                // 持つ計画の文にだけ付くので、コメントを除いて比べる
                if (!restored.Add(constraint.ToString()))
                {
                    continue;
                }

                var script = build(restore.Plan);

                foreach (
                    var problem in SyncPlanTableQualification.Problems(
                        dialect,
                        script,
                        before.Entities,
                        restore.Plan,
                        tableSchema
                    )
                )
                {
                    yield return $"the restore script of {constraint}: {problem}";
                }

                var usual = plan.Steps.FirstOrDefault(s =>
                    fork.ConstraintAddedBy(s)?.ToString() == constraint.ToString()
                );

                // 列の組の並びは、計画では同期後のキー、戻す文では今のキーに合わせるので、並びをそろえてから比べる
                if (usual is AddForeignKeyStep usualForeignKey)
                {
                    usual = usualForeignKey with
                    {
                        ColumnPairs = ((AddForeignKeyStep)step).ColumnPairs,
                    };
                }

                if (
                    usual is not null
                    && build(new SyncPlan { Steps = [usual] }) is var expected
                    && WithoutComments(expected) != WithoutComments(script)
                )
                {
                    yield return $"the restore script of {constraint} differs from the statement of the plan: {script} <> {expected}";
                }
            }

            foreach (var problem in fork.Problems)
            {
                yield return $"the restore could not be applied: {problem}";
            }

            // 参照先のキーを後で戻すなら、外部キーを先に付ける文は DB に断られる
            foreach (var constraint in early.Where(c => HasParentKey(fork, c)))
            {
                yield return $"the restore adds {constraint} before the key it references";
            }

            foreach (
                var constraint in SyncFailureOracle.Missing(
                    fork,
                    choices,
                    capabilities,
                    new HashSet<string>()
                )
            )
            {
                yield return $"still missing after the restore: {constraint}";
            }

            foreach (var row in tracker.Observe(fork.ToImport()))
            {
                yield return $"still listed after the restore: {SyncFailureWorld.Describe(row.Constraint)}";
            }
        }

        static string WithoutComments(string script) =>
            string.Join(
                '\n',
                script
                    .ReplaceLineEndings("\n")
                    .Split('\n')
                    .Where(line =>
                        line.Length > 0
                        && !line.TrimStart().StartsWith("--", StringComparison.Ordinal)
                    )
            );

        static bool HasParentKey(
            SyncFailureWorld state,
            SyncFailureConstraint foreignKey,
            bool ordered = false
        ) =>
            state.Constraints.Any(c =>
                c.Kind != SyncFailureConstraintKind.ForeignKey
                && SchemaNames.AreSame(c.Table, foreignKey.ParentTable!)
                && Keys(c.Columns, ordered)
                    .SequenceEqual(Keys(foreignKey.ParentColumns, ordered), StringComparer.Ordinal)
            );

        static IEnumerable<string> Keys(IEnumerable<string> columns, bool ordered) =>
            ordered
                ? columns.Select(SchemaNames.Key)
                : columns.Select(SchemaNames.Key).Order(StringComparer.Ordinal);

        // 見立ての状態の自己検査：最後まで当てたら、無い制約は無く、選んだ項目は差分に残らず、取込の形を往復しても同じ
        IEnumerable<string> EndProblems()
        {
            foreach (
                var constraint in SyncFailureOracle.Missing(
                    world,
                    choices,
                    capabilities,
                    new HashSet<string>()
                )
            )
            {
                yield return $"{Prefix}a completed sync leaves a constraint missing: {constraint}";
            }

            // DB が名前を覚える主キーは、変えても付け直しても前の名前のまま
            foreach (
                var key in world.Before.Where(c =>
                    c is { Kind: SyncFailureConstraintKind.PrimaryKey, Name: not null }
                )
            )
            {
                if (
                    world.Constraints.Find(c =>
                        c.Kind == SyncFailureConstraintKind.PrimaryKey
                        && SchemaNames.AreSame(c.Table, key.Table)
                    )
                        is { } now
                    && now.Name != key.Name
                )
                {
                    yield return $"{Prefix}a completed sync renames a primary key: {key} -> {now}";
                }

                if (
                    key.Name
                        != ConstraintNames.PrimaryKey(key.Table, capabilities.IdentifierLengthLimit)
                    && plan.Steps.OfType<AddPrimaryKeyStep>()
                        .Any(s => SchemaNames.AreSame(s.TableName, key.Table))
                )
                {
                    arms.Add(SyncFailureOracle.Arm.KeptPrimaryKeyName);
                }
            }

            var end = world.ToImport();
            var roundTrip = SyncFailureWorld.Of(end, capabilities).Constraints;

            if (
                !roundTrip
                    .Select(c => c.ToString())
                    .Order(StringComparer.Ordinal)
                    .SequenceEqual(
                        world.Constraints.Select(c => c.ToString()).Order(StringComparer.Ordinal),
                        StringComparer.Ordinal
                    )
            )
            {
                yield return $"{Prefix}the assumed database does not survive a round trip through the import";
            }

            var remaining = new SchemaDiffService()
                .Compute(
                    end.Entities,
                    end.Relationships,
                    [.. targetEntities],
                    [.. targetRelationships],
                    capabilities,
                    before.AutoIncrementColumns
                )
                .Items.CountBy(Describe, StringComparer.Ordinal)
                .ToDictionary(StringComparer.Ordinal);

            // 同じ定義が 2 本あれば、選ばなかった方の項目も同じ説明になるので、流さなかった本数までは残ってよい。
            // 図が同じ表の 2 つの一意制約に同じ名前を付けていれば、DB は図のとおりになれないので見ない
            foreach (
                var same in items
                    .Where(i => !NameIsUsedTwice(i))
                    .GroupBy(Describe, StringComparer.Ordinal)
            )
            {
                var notRun = same.Count(i =>
                    !i.IsSelected
                    || plan.ExcludedItems.Contains(i, ReferenceEqualityComparer.Instance)
                );

                if (notRun < same.Count() && remaining.GetValueOrDefault(same.Key) > notRun)
                {
                    yield return $"{Prefix}a selected change remains after the last statement: {same.Key}";
                }
            }
        }

        bool NameIsUsedTwice(SchemaDiffItem item) =>
            item.UniqueConstraintName is { } name
            && targetEntities
                .Where(e => SchemaNames.AreSame(e.TableName, item.TableName))
                .SelectMany(e => e.UniqueConstraints)
                .Count(u => u.Name is { } used && SchemaNames.AreSame(used, name)) > 1;
    }

    /// <summary>計画が「必ず断られる」と名指しした最初の文より前の文の数（名指しが無ければ全部）</summary>
    /// <remarks>
    /// 名指しした変更の、制約を外す文は通る（巻き戻る方言の作り直しと、主キーの変更）。断られるのは、表を作る・列を変える・制約を付ける文。名指しが
    /// 正しいことは、静的な規則 W9 が製品と別の状態で 2 方向に確かめる。
    /// </remarks>
    /// <param name="plan">計画</param>
    internal static int StepsBeforeRefusal(SyncPlan plan) =>
        plan.Steps.TakeWhile(step => !IsRefused(plan, step)).Count();

    /// <summary>計画が「必ず断られる」と名指しした変更の、断られる文か（<see cref="StepsBeforeRefusal"/> と同じ決まり）</summary>
    /// <param name="plan">計画</param>
    /// <param name="step">計画の文</param>
    internal static bool IsRefused(SyncPlan plan, SyncStep step) =>
        step
            is CreateTableStep
                or AlterColumnStep
                or AddPrimaryKeyStep
                or AddUniqueConstraintStep
                or AddForeignKeyStep
        && step.Origin is SelectedOrigin(var item)
        && plan.RefusedChanges.Any(r => ReferenceEquals(r.Item, item));

    /// <summary>
    /// 「同じ定義の制約が 2 本ある DB」の水準：DB と目標の図の両方へ、名前だけが違う写しを足して計画を作り直し、どの位置でも止めてみる
    /// </summary>
    /// <remarks>
    /// 作り終えたケースへ足すので、生成器の乱数を引かない。写すのは、外部キーと一意制約のそれぞれ先頭の 2 本まで。目標の図に表か列が
    /// 無い制約は写さない。選び方は、説明の同じ項目から写す。
    /// 外部キーの 1 本目の写しは、元の外部キーの目標の図での定義を持つ（参照アクションを変える外部キーがあれば、それを先に写す）。2 本が同じ
    /// 新しい定義へ変わる計画ができる。2 本目の写しは DB の定義のまま。
    /// 写しの外部キーは、DB では元の後ろ、目標の図では元の前に置く（外れた順と付く順を逆にする）。同じ並びだと、2 本の片方だけが付いた
    /// 位置で、名前を見ずに先の行から組にする誤りが正しい答えと重なる。
    /// 名前の大文字小文字を区別する方言（PostgreSQL・Oracle）では、それぞれの 1 本目の写しの名前を、元の名前と大文字小文字だけ違う綴りにする。
    /// <paramref name="collapses"/> が真なら、目標の図には写しも元の制約も置かず、DB と同じ定義の新しい名前の 1 本だけを置く。2 本を外して
    /// 1 本だけ付け直すので、流す前の知らせと止まった後の一覧が、2 本のうちの違う方を名指しする誤りが出る。増えた差分の項目は全部選ぶ。
    /// 一意制約は、差分が列の並びで組むので、2 本の片方の削除だけになる。
    /// </remarks>
    /// <param name="collapses">2 本を新しい名前の 1 本へまとめる形か</param>
    /// <returns>関係 N5 と N8 の結果（写せる制約が無ければ <c>null</c>）</returns>
    public static (Result Failure, SyncDetachNoticeRelation.Result Notice)? RunWithDuplicates(
        string dialect,
        SyncDialectCapabilities capabilities,
        SchemaImportResult before,
        IReadOnlyList<Entity> targetEntities,
        IReadOnlyList<Relationship> targetRelationships,
        IReadOnlyList<SchemaDiffItem> items,
        Func<SyncPlan, string> build,
        string? tableSchema,
        bool collapses
    )
    {
        var liveUniques = new Dictionary<Entity, UniqueConstraint>(
            ReferenceEqualityComparer.Instance
        );
        var targetUniques = new Dictionary<Entity, UniqueConstraint>(
            ReferenceEqualityComparer.Instance
        );
        var liveForeignKeys = new List<Relationship>();
        var targetForeignKeys = new List<Relationship>();
        // まとめる形で、目標の図から外す元の制約
        var replaced = new HashSet<object>(ReferenceEqualityComparer.Instance);

        foreach (var entity in before.Entities)
        {
            if (
                liveUniques.Count < 2
                && entity.UniqueConstraints.Find(u => !u.IsLogical) is { } unique
                && unique.TryResolveColumnNames(entity, out var columns)
                && TargetColumns(entity, columns) is { } target
            )
            {
                var name = CopyName(unique.Name, "dup_uq", liveUniques.Count);
                liveUniques[entity] = new() { Name = name, ColumnIds = [.. unique.ColumnIds] };
                targetUniques[target.Entity] = new()
                {
                    Name = collapses ? $"one_uq_{liveUniques.Count}" : name,
                    ColumnIds = target.Ids,
                };
                replaced.UnionWith(
                    target.Entity.UniqueConstraints.Where(u =>
                        collapses
                        && !u.IsLogical
                        && (u.Name == unique.Name || u.ColumnIds.SequenceEqual(target.Ids))
                    )
                );
            }
        }

        foreach (
            var fk in before
                .Relationships.Where(IsDatabaseForeignKey)
                .OrderBy(r => TargetOf(r) is { } t && !HasSameActions(r, t) ? 0 : 1)
        )
        {
            var parent = before.Entities.Single(e => e.Id == fk.SourceEntityId);
            var child = before.Entities.Single(e => e.Id == fk.TargetEntityId);

            if (
                liveForeignKeys.Count < 2
                && TargetColumns(
                    parent,
                    Names(parent, fk.ColumnPairs.Select(p => p.SourceColumnId))
                )
                    is { } targetParent
                && TargetColumns(child, Names(child, fk.ColumnPairs.Select(p => p.TargetColumnId)))
                    is { } targetChild
            )
            {
                var name = CopyName(fk.ConstraintName, "dup_fk", liveForeignKeys.Count);
                liveForeignKeys.Add(Copy(fk, name, parent.Id, child.Id, [.. fk.ColumnPairs]));

                if (collapses && TargetOf(fk) is { } original)
                {
                    replaced.Add(original);
                }

                targetForeignKeys.Add(
                    !collapses && targetForeignKeys.Count == 0 && TargetOf(fk) is { } changed
                        ? Copy(
                            changed,
                            name,
                            changed.SourceEntityId,
                            changed.TargetEntityId,
                            [.. changed.ColumnPairs]
                        )
                        : Copy(
                            fk,
                            collapses ? $"one_fk_{liveForeignKeys.Count}" : name,
                            targetParent.Entity.Id,
                            targetChild.Entity.Id,
                            [
                                .. targetParent.Ids.Zip(
                                    targetChild.Ids,
                                    (p, c) => new RelationshipColumnPair(p, c)
                                ),
                            ]
                        )
                );
            }
        }

        if (liveUniques.Count + liveForeignKeys.Count == 0)
        {
            return null;
        }

        var live = new SchemaImportResult
        {
            Entities = [.. before.Entities.Select(e => With(e, liveUniques))],
            Relationships = [.. before.Relationships, .. liveForeignKeys],
            PrimaryKeyNames = before.PrimaryKeyNames,
            AutoIncrementColumns = before.AutoIncrementColumns,
            DatabaseObjects = before.DatabaseObjects,
            ColumnDefaults = before.ColumnDefaults,
            ColumnByteLengths = before.ColumnByteLengths,
            ForeignKeyBindings = before.ForeignKeyBindings,
            VirtualGeneratedColumns = before.VirtualGeneratedColumns,
            Warnings = before.Warnings,
        };
        List<Entity> entities = [.. targetEntities.Select(e => With(e, targetUniques))];
        List<Relationship> relationships =
        [
            .. targetForeignKeys,
            .. targetRelationships.Where(r => !replaced.Contains(r)),
        ];
        var duplicated = new SchemaDiffService()
            .Compute(
                live.Entities,
                live.Relationships,
                entities,
                relationships,
                capabilities,
                live.AutoIncrementColumns
            )
            .Items;
        var selected = items
            .Where(i => i.IsSelected)
            .Select(Describe)
            .ToHashSet(StringComparer.Ordinal);

        var known = items.Select(Describe).ToHashSet(StringComparer.Ordinal);

        foreach (var item in duplicated)
        {
            item.IsSelected =
                selected.Contains(Describe(item))
                || collapses && item.IsSelectable && !known.Contains(Describe(item));
        }

        var plan = new SyncPlanner().BuildPlan(
            duplicated,
            capabilities,
            SyncPlanContext.FromImport(live)
        );
        return (
            Run(
                dialect,
                capabilities,
                live,
                entities,
                relationships,
                duplicated,
                plan,
                build,
                tableSchema
            ),
            SyncDetachNoticeRelation.Run(dialect, capabilities, live, duplicated, plan) with
            {
                CollapsesCopies = collapses,
            }
        );

        string CopyName(string? original, string prefix, int copied) =>
            copied == 0
            && dialect is DialectNames.PostgreSql or DialectNames.Oracle
            && original is not null
            && FlipCase(original) is var flipped
            && flipped != original
                ? flipped
                : $"{prefix}_{copied + 1}";

        static bool IsDatabaseForeignKey(Relationship r) =>
            !r.IsLogical && r.Type != RelationshipType.ManyToMany && r.ColumnPairs.Count > 0;

        static bool HasSameActions(Relationship a, Relationship b) =>
            a.OnDelete == b.OnDelete && a.OnUpdate == b.OnUpdate;

        // 目標の図の、同じ名前を持つ同じ子の表の外部キー
        Relationship? TargetOf(Relationship fk) =>
            fk.ConstraintName is null
                ? null
                : targetRelationships.FirstOrDefault(r =>
                    IsDatabaseForeignKey(r)
                    && r.ConstraintName == fk.ConstraintName
                    && SchemaNames.AreSame(
                        targetEntities.Single(e => e.Id == r.TargetEntityId).TableName,
                        before.Entities.Single(e => e.Id == fk.TargetEntityId).TableName
                    )
                );

        static string FlipCase(string name) =>
            name == name.ToUpperInvariant() ? name.ToLowerInvariant() : name.ToUpperInvariant();

        (Entity Entity, List<Guid> Ids)? TargetColumns(Entity entity, List<string> columns)
        {
            var target = targetEntities.FirstOrDefault(e =>
                SchemaNames.AreSame(e.TableName, entity.TableName)
            );
            var ids = columns
                .Select(name => target?.Columns.Find(c => SchemaNames.AreSame(c.Name, name))?.Id)
                .OfType<Guid>()
                .ToList();
            return target is not null && ids.Count == columns.Count ? (target, ids) : null;
        }

        static List<string> Names(Entity entity, IEnumerable<Guid> ids) =>
            [.. ids.Select(id => entity.Columns.Single(c => c.Id == id).Name)];

        Entity With(Entity entity, Dictionary<Entity, UniqueConstraint> added) =>
            added.TryGetValue(entity, out var unique)
                ? entity.WithUniqueConstraints([
                    .. entity.UniqueConstraints.Where(u => !replaced.Contains(u)),
                    unique,
                ])
                : entity;

        static Relationship Copy(
            Relationship source,
            string name,
            Guid parent,
            Guid child,
            List<RelationshipColumnPair> pairs
        ) =>
            new()
            {
                SourceEntityId = parent,
                TargetEntityId = child,
                Type = source.Type,
                ColumnPairs = pairs,
                ConstraintName = name,
                OnDelete = source.OnDelete,
                OnUpdate = source.OnUpdate,
            };
    }

    private static string Describe(SchemaDiffItem item) => $"{item.Kind}: {item.Description}";
}
