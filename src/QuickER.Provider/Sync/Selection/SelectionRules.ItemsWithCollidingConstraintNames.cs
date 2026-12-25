using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.Scheduling;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Selection;

internal static partial class SelectionRules
{
    /// <summary>
    /// 制約を作る項目（<see cref="CreatedConstraints"/>）のうち、作る制約の名前が、計画のほかの項目（か、その項目自身）の作る制約と方言の名前の
    /// 範囲で重なるものを、重ならない組になるまで計画から外し、<see cref="SyncPlanWarningKind.ConstraintNameCollision"/> で名指しする。同じ定義の
    /// 外部キーを 2 本持てない方言では、定義の同じ外部キーも同じに外し、<see cref="SyncPlanWarningKind.DuplicateForeignKeyDefinition"/> で名指しする
    /// </summary>
    /// <remarks>
    /// <para>
    /// 図の中で同じ名前の制約（既定の主キー名 <see cref="ConstraintNames.PrimaryKey"/> が同じになる <c>a b</c> と <c>a_b</c> を含む）を 2 つ作ると、
    /// 2 つ目の文が名前の重なりで断られ、暗黙コミットの方言では前の文が適用されたまま残る（外部キーの作り直しなら、外した外部キーが消えたまま残る）。
    /// 重なるかは <see cref="SyncDialectCapabilities.ConstraintNamesCollide"/> だけが決める。同じ図の DDL は、入口の判定
    /// （<see cref="SqlNameDuplicates.ValidateConstraintNames"/>）が図全体を断る。
    /// </para>
    /// <para>
    /// 残す側の順：制約を作る文の段（<see cref="StepStage"/>）が先のもの、同じ段では表の名前（<see cref="SchemaNames.Key"/> の序数）が先のもの、
    /// 同じ表では一意制約は列の並び・外部キーは参照先の表と列の組（組の並びは見ない）が先のもの、それも同じ外部キーは作り直し・制約名が先のもの。
    /// 図の並びと選んだ順には依らない。ただし、先のものが
    /// ほかの規則で計画に残らないなら、後のものを残す。名前が同じままの作り直しを外すと DB の古い制約が残って先のものも足せなくなるので、
    /// この決まりで作り直しのほうが残る。
    /// </para>
    /// <para>
    /// 候補の選び方：候補を数えるのは、外した候補を除いた並びの先回り（<see cref="SelectionState.SurvivorsOfMonotoneRules"/>）に
    /// 残る候補だけ。先回りに残らない候補は、ほかの規則が本当の理由で外して名指しする見込みなので、次の段落の形のほかは外さない。1 つの項目の中で名前が重なる候補（主キーと自分の一意制約が同じ名前の表の追加）は、残す相手に依らず外す。
    /// 残る候補に重なる組があれば、残す側の順で最初に重なる候補の組から、順に、ほかの候補（その候補と重なる残る候補）を外したときに生き残る最初の
    /// 候補を残し、それと重なる残る候補を外す。どれも生き残らなければ組の最初の候補を残す。外すたびに先回りを求め直し、残る候補に
    /// 重なる組が無くなるまで繰り返す。
    /// </para>
    /// <para>
    /// どちらも先回りに残らない組：残る候補に重なる組が無くなったら、残らない候補のうち、重なる相手（同じく残らない候補）を全部外せば残るものを
    /// 残す側の順に探し、最初に見つかった候補の相手を外して、残る候補の組から見直す。互いに相手を外す理由になる組で、両方を外さないため
    /// （SQL Server で、主キーを既定名で付け直させる列の型の変更と、その既定名を持つ外部キーの作り直し。列の変更は外部キーの型を食い違わせ、外れた
    /// 外部キーは DB に名前を残して列の変更を外す）。相手を全部外しても残らない候補の組は、この規則が 1 つも外さず、ほかの規則に任せる。
    /// </para>
    /// <para>
    /// 戻す段：外し終えたら、外した候補を順に 1 つずつ戻してみて、戻しても残る候補に重なる組ができず、残っていた候補が 1 つも消えなければ戻す。
    /// 後で外した候補のせいで、前に残した候補が先回りに残らなくなったときの外しすぎと、前の段落で外した相手のうち外さなくてよかったものを戻す。
    /// 消えないことを確かめないと、前の段落で外した相手を戻して、残した候補がまた残らなくなる。
    /// </para>
    /// <para>
    /// 先回りの見込みが外れても、重なりは計画に残らない。先回りに残らなかった候補が、この規則が別の候補を外したために最終の計画に残ることはある
    /// （先回りの並びが含まない例は <see cref="PlanSelection.SettleMonotoneRules"/>）。周は何も外れなくなるまで続き、止まった並びではどの規則も
    /// 何も外さない。その並びの先回りは並び自身と同じなので、最後の周のこの規則は、残る候補を全部数えて重なる組が無いことを確かめている。
    /// </para>
    /// <para>
    /// 主キーを既定名で付け直させる主キーの列の変更は、同じ表の分を 1 つの候補にまとめる（1 つでも残れば主キーを付け直す）。
    /// 外した項目を前提にする項目（新しい主キーを参照する外部キーなど）は、同じ周の依存の除外（<see cref="ExcludeItemsRequiringUnselected"/>）が外す。
    /// Detail は「重なる制約名 (その名前の制約を作る表, …)」を並べたもので、表は外し終えた並びの先回りに残る候補の表（無ければ外していない候補の表、
    /// それも無ければ重なる候補の表）。1 つの項目の中の重なりでは、外した表自身の名前になる。
    /// </para>
    /// <para>
    /// 定義の同じ外部キー：子の表・親の表・列の組の集合が同じ外部キーを、名前が重なる制約と同じ「重なる組」に数える
    /// （<see cref="SyncDialectCapabilities.AllowsDuplicateForeignKeyDefinitions"/> が偽の方言だけ）。2 本目を付ける文が断られ、暗黙コミットの方言では、
    /// 作り直しなら外した外部キーが消えたまま残る。DB に残る外部キーとの重なりは <see cref="ExcludeItemsRequiringUnselected"/> が外す。
    /// </para>
    /// <para>
    /// 残余：この規則は単調でない（重なる相手が外れると外さなくなる）ので、先回りの規則の表（<see cref="MonotoneRounds"/>）から除く。候補の選び方は
    /// 組ごとの欲張りで、組どうしが互いの結果に依る形では外す必要の無い候補を外したまま残しうる（保守側（除外）＝DB が受ける項目を外して
    /// 名指しするだけ）。重なる制約を計画が作らない名指しは、同期計画の総当たりの静的な規則 W5 が名指しする。DB にある制約の名前との重なりは、前の
    /// 規則（<see cref="ExcludeItemsWithHeldConstraintNames"/>）が外す。MySQL の同じ表の外部キーと一意制約は、外部キーの列を先頭に持つキーが図に
    /// あるときだけ重ならないとみなす。取込が持ち帰らない一意でない索引だけが外部キーを支える形は、DB が受けるのに外して名指しする（保守側（除外））。
    /// </para>
    /// </remarks>
    private static IReadOnlyList<Withdrawal> ExcludeItemsWithCollidingConstraintNames(
        SelectionState state,
        SelectionContext context
    )
    {
        var capabilities = context.Capabilities;

        if (capabilities.ConstraintNameScope == ConstraintNameScope.None)
        {
            return [];
        }

        var candidates = ConstraintNameCandidates(state, context);
        var collisions = CollisionsOf(candidates, capabilities);
        var duplicates = SameDefinitionPairsOf(candidates, capabilities);

        if (collisions.Count == 0 && duplicates.Count == 0)
        {
            return [];
        }

        bool Collide(int a, int b) => collisions.ContainsKey((a, b)) || duplicates.Contains((a, b));

        // 外した候補を除いた並びの先回りに残る候補（残す側の順）
        List<int> Alive(IReadOnlyCollection<int> withdrawn)
        {
            var survivors = state.SurvivorsOfMonotoneRules([
                .. withdrawn.SelectMany(c => candidates[c].Items),
            ]);

            return
            [
                .. Enumerable
                    .Range(0, candidates.Count)
                    .Where(c =>
                        !withdrawn.Contains(c) && candidates[c].Items.Any(survivors.Contains)
                    ),
            ];
        }

        bool HasCollision(List<int> alive) => alive.Any(a => alive.Any(b => Collide(a, b)));

        // 先回りに残らない候補のうち、重なる相手（同じく残らない候補）を全部外せば残る最初の候補の、その相手（無ければ空）
        List<int> BlockersOfRevivable(List<int> withdrawn, List<int> alive)
        {
            var missing = Enumerable
                .Range(0, candidates.Count)
                .Where(c => !withdrawn.Contains(c) && !alive.Contains(c))
                .ToList();

            return missing
                    .Select(c =>
                        (Candidate: c, Blockers: missing.Where(o => Collide(c, o)).ToList())
                    )
                    .Where(p => Alive([.. withdrawn, .. p.Blockers]).Contains(p.Candidate))
                    .Select(p => p.Blockers)
                    .FirstOrDefault()
                ?? [];
        }

        var withdrawn = new List<int>();

        while (true)
        {
            var alive = Alive(withdrawn);
            var group = alive
                .Where(c => alive.Any(o => Collide(c, o)))
                .Take(1)
                .SelectMany(first => alive.Where(c => c == first || Collide(first, c)))
                .ToList();

            if (group.Count == 0)
            {
                var blockers = BlockersOfRevivable(withdrawn, alive);

                if (blockers.Count == 0)
                {
                    break;
                }

                withdrawn.AddRange(blockers);
                continue;
            }

            // 自分の作る制約どうしが重なる候補は、自分も外した並びに残らないので選ばれず、相手が無くても下の行が外す
            var survivor = group.FindIndex(c =>
                Alive([.. withdrawn, .. alive.Where(o => Collide(c, o))]).Contains(c)
            );
            var keep = group[Math.Max(survivor, 0)];
            withdrawn.AddRange(alive.Where(o => Collide(keep, o)));
        }

        // 外さなくても重なる組ができず、残っていた候補も消えない候補を、残す側の順に戻す
        foreach (var candidate in withdrawn.Order().ToList())
        {
            var trial = withdrawn.Where(c => c != candidate).ToList();
            var restored = Alive(trial);

            if (!HasCollision(restored) && Alive(withdrawn).All(restored.Contains))
            {
                withdrawn = trial;
            }
        }

        var settled = Alive(withdrawn);

        return
        [
            .. withdrawn
                .Order()
                .SelectMany(candidate =>
                {
                    var partners = settled.Where(o => Collide(candidate, o)).ToList();

                    if (partners.Count == 0)
                    {
                        partners =
                        [
                            .. Enumerable
                                .Range(0, candidates.Count)
                                .Where(o => !withdrawn.Contains(o) && Collide(candidate, o)),
                        ];
                    }

                    if (partners.Count == 0)
                    {
                        partners =
                        [
                            .. Enumerable
                                .Range(0, candidates.Count)
                                .Where(o => Collide(candidate, o)),
                        ];
                    }

                    if (Collide(candidate, candidate) && !partners.Contains(candidate))
                    {
                        partners.Insert(0, candidate);
                    }

                    var warnings = new List<SyncPlanWarning>();
                    var sameName = partners
                        .Where(o => collisions.ContainsKey((candidate, o)))
                        .ToList();
                    var sameDefinition = partners
                        .Where(o => duplicates.Contains((candidate, o)))
                        .ToList();

                    if (sameName.Count > 0)
                    {
                        warnings.Add(NameCollisionWarning(candidate, sameName));
                    }

                    if (sameDefinition.Count > 0)
                    {
                        warnings.Add(
                            new SyncPlanWarning(
                                SyncPlanWarningKind.DuplicateForeignKeyDefinition,
                                candidates[candidate].Table,
                                $"{candidates[candidate].Names[0].Name} ({string.Join(", ", sameDefinition.Select(o => candidates[o].Names[0].Name))})"
                            )
                        );
                    }

                    return candidates[candidate]
                        .Items.Select(item => new Withdrawal(item, warnings));
                }),
        ];

        SyncPlanWarning NameCollisionWarning(int candidate, List<int> partners) =>
            new(
                SyncPlanWarningKind.ConstraintNameCollision,
                candidates[candidate].Table,
                string.Join(
                    ", ",
                    partners
                        .SelectMany(o =>
                            collisions[(candidate, o)]
                                .Select(name => (Name: name, candidates[o].Table))
                        )
                        .GroupBy(p => p.Name, p => p.Table, StringComparer.Ordinal)
                        .Select(g =>
                            $"{g.Key} ({string.Join(", ", g.Distinct(StringComparer.Ordinal))})"
                        )
                )
            );
    }

    /// <summary>制約を作る項目を候補にまとめ、残す側の順に並べる</summary>
    private static List<ConstraintNameCandidate> ConstraintNameCandidates(
        SelectionState state,
        SelectionContext context
    )
    {
        var candidates = new List<ConstraintNameCandidate>();
        var readded = new Dictionary<string, ConstraintNameCandidate>(SchemaNames.Comparer);

        foreach (var item in state.Items)
        {
            var table = SchemaNames.ToStoredForm(item.TableName);
            var names = CreatedConstraints(item, table, state, context).ToList();

            if (names.Count == 0)
            {
                continue;
            }

            if (
                item.Kind == SchemaDiffKind.AlterColumn
                && readded.TryGetValue(table, out var sameTable)
            )
            {
                sameTable.Items.Add(item);
                continue;
            }

            var candidate = new ConstraintNameCandidate(
                [item],
                table,
                CreatingStage(item),
                DefinitionKey(item),
                names
            );
            candidates.Add(candidate);

            if (item.Kind == SchemaDiffKind.AlterColumn)
            {
                readded[table] = candidate;
            }
        }

        return
        [
            .. candidates
                .OrderBy(c => c.Stage)
                .ThenBy(c => SchemaNames.Key(c.Table), StringComparer.Ordinal)
                .ThenBy(c => c.DefinitionKey, StringComparer.Ordinal)
                .ThenBy(c => c.Items[0].Kind == SchemaDiffKind.AlterForeignKey ? 0 : 1)
                .ThenBy(c => SchemaNames.Key(c.Names[0].Name), StringComparer.Ordinal),
        ];
    }

    /// <summary>項目の制約を作る文の段（制約を作る項目だけを渡す）</summary>
    private static StepStage CreatingStage(SchemaDiffItem item) =>
        item.Kind switch
        {
            SchemaDiffKind.AddTable => StepStage.CreateTable,
            SchemaDiffKind.AlterPrimaryKey or SchemaDiffKind.AlterColumn => StepStage.AddPrimaryKey,
            SchemaDiffKind.AddUniqueConstraint or SchemaDiffKind.AlterUniqueConstraint =>
                StepStage.AddUniqueConstraint,
            SchemaDiffKind.AddForeignKey or SchemaDiffKind.AlterForeignKey =>
                StepStage.AddForeignKey,
            _ => throw new InvalidOperationException(
                $"The item {item.Kind} creates no named constraint."
            ),
        };

    /// <summary>同じ段・同じ表の候補を並べる鍵（一意制約は列の並び、外部キーは参照先の表と列の組の集合。ほかは空）</summary>
    /// <remarks>
    /// 外部キーの列の組は並びを見ない。見ると、組の並びだけが違う同じ定義の 2 本で、作り直しより新しいほうが先になり、作り直しを外してしまう。
    /// </remarks>
    private static string DefinitionKey(SchemaDiffItem item) =>
        item.Kind switch
        {
            SchemaDiffKind.AddUniqueConstraint or SchemaDiffKind.AlterUniqueConstraint =>
                UniqueConstraintNaming.ColumnListSignature(item.UniqueConstraintColumns),
            SchemaDiffKind.AddForeignKey or SchemaDiffKind.AlterForeignKey => ForeignKeyTargetKey(
                item
            ),
            _ => string.Empty,
        };

    /// <summary>外部キーの参照先の表と列の組の集合のキー（子の表の中で、外部キーの定義が同じかを決める）</summary>
    private static string ForeignKeyTargetKey(SchemaDiffItem item) =>
        SignatureText.Part(SchemaNames.Key(item.ParentEntity?.TableName ?? string.Empty))
        + PlanIdentity.ForeignKeyPairSet(item.ForeignKeyColumnPairs);

    /// <summary>
    /// 候補の番号の組 → 1 つ目の候補の作る制約のうち、2 つ目の候補（同じ番号なら、その候補のほかの制約）と名前が重なるものの名前
    /// </summary>
    private static Dictionary<(int, int), IReadOnlyList<string>> CollisionsOf(
        List<ConstraintNameCandidate> candidates,
        SyncDialectCapabilities capabilities
    ) =>
        candidates
            .SelectMany((c, index) => c.Names.Select(use => (Candidate: index, Use: use)))
            .Select((c, index) => (c.Candidate, c.Use, Index: index))
            // 同じ名前になりうる制約だけを組で比べる（重なるかは ConstraintNamesCollide だけが決める）
            .GroupBy(c => SchemaNames.Key(c.Use.Name), StringComparer.Ordinal)
            .SelectMany(group =>
                group.SelectMany(a =>
                    group
                        .Where(b =>
                            a.Index != b.Index && capabilities.ConstraintNamesCollide(a.Use, b.Use)
                        )
                        .Select(b => (Pair: (a.Candidate, b.Candidate), a.Use.Name))
                )
            )
            .GroupBy(c => c.Pair, c => c.Name)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<string>)[.. g.Distinct(StringComparer.Ordinal)]
            );

    /// <summary>
    /// 作る外部キーの定義（子の表・親の表・列の組の集合）が同じ候補の番号の組（同じ定義の外部キーを 2 本持てる方言では空）
    /// </summary>
    private static HashSet<(int, int)> SameDefinitionPairsOf(
        List<ConstraintNameCandidate> candidates,
        SyncDialectCapabilities capabilities
    )
    {
        if (capabilities.AllowsDuplicateForeignKeyDefinitions)
        {
            return [];
        }

        return
        [
            .. candidates
                .Select((c, index) => (Item: c.Items[0], c.Table, Index: index))
                .Where(c =>
                    c.Item.Kind is SchemaDiffKind.AddForeignKey or SchemaDiffKind.AlterForeignKey
                )
                .GroupBy(
                    c => SignatureText.Part(SchemaNames.Key(c.Table)) + ForeignKeyTargetKey(c.Item),
                    c => c.Index,
                    StringComparer.Ordinal
                )
                .SelectMany(group =>
                    group.SelectMany(a => group.Where(b => a != b).Select(b => (a, b)))
                ),
        ];
    }

    /// <summary>
    /// 項目が主キーを作るか（主キーの列を持つ表の追加か、新しい主キーの列を持つ主キーの変更）
    /// </summary>
    private static bool CreatesPrimaryKey(SchemaDiffItem item) =>
        item.Kind is SchemaDiffKind.AddTable or SchemaDiffKind.AlterPrimaryKey
        && PlanFacts.HasNewPrimaryKeyColumns(item);

    /// <summary>名前の重なりの規則の候補（一緒に外す項目・その表の保存する形の名前・作る文の段・同じ段と表の中の順の鍵・作る制約の名前）</summary>
    private sealed record ConstraintNameCandidate(
        List<SchemaDiffItem> Items,
        string Table,
        StepStage Stage,
        string DefinitionKey,
        IReadOnlyList<ConstraintNameUse> Names
    );
}
