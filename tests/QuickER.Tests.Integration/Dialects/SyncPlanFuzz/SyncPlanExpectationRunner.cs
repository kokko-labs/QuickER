using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>期待の行を流して照合する（DB を使わない）</summary>
internal static class SyncPlanExpectationRunner
{
    /// <summary>行を、行の能力（<paramref name="capabilities"/> を渡せばその能力だけ）で流し、問題の文を返す</summary>
    /// <param name="row">行</param>
    /// <param name="capabilities">流す能力の鍵（null なら行のすべての能力）</param>
    /// <param name="scopeAlias">
    /// 流す能力の鍵 → 期待の能力の鍵の読み替え（合成の能力の行を近い実方言で流してみるときに、合成の能力へ書いた期待をその実方言で照合する）
    /// </param>
    /// <param name="onStepPlan">
    /// 計画を作った能力ごとに 1 回呼ぶ（関係 N4 の結果。計画を文で表せずに掛けなかったら、その理由を持つ）
    /// </param>
    /// <param name="onLoss">途中で断られたときに知らされずに失われうる形（<see cref="SyncPlanLossRules"/>）ごとに呼ぶ</param>
    public static IReadOnlyList<string> Run(
        ScenarioRow<SyncPlanExpectationInput> row,
        IEnumerable<string>? capabilities = null,
        IReadOnlyDictionary<string, string>? scopeAlias = null,
        Action<SyncPlanCapabilityNetRunner.StepPlanResult>? onStepPlan = null,
        Action<SyncLoss>? onLoss = null
    )
    {
        var input = row.Input;
        var problems = new List<string>();
        var projections =
            new List<(string Key, IReadOnlyDictionary<string, IReadOnlyList<string>> Facets)>();

        foreach (var key in capabilities ?? input.Capabilities)
        {
            var facets = Project(input, key, problems, onStepPlan, onLoss);
            projections.Add((key, facets));
            var scope =
                scopeAlias is not null && scopeAlias.TryGetValue(key, out var aliased)
                    ? aliased
                    : key;

            if (
                facets.TryGetValue(ExpectationFacet.Exception, out var thrown)
                && !input.Expect.Expectations.Any(e =>
                    e.Facet == ExpectationFacet.Exception
                    && (e.Capability is null || e.Capability == scope)
                )
            )
            {
                problems.Add($"[{key}] unexpected exception: {thrown[0]}");
            }

            foreach (
                var expectation in input.Expect.Expectations.Where(e =>
                    e.Capability is null || e.Capability == scope
                )
            )
            {
                var lines = facets.TryGetValue(expectation.Facet, out var found) ? found : [];

                if (expectation.Check(lines) is { } problem)
                {
                    problems.Add($"[{key}] {problem}");
                }
            }
        }

        if (input.Expect.SamePlanAcrossCapabilities && projections.Count > 1)
        {
            var first = projections[0];

            foreach (var other in projections.Skip(1))
            {
                foreach (
                    var facet in ExpectationFacet.PlanFacets.Append(ExpectationFacet.Exception)
                )
                {
                    var a = first.Facets.TryGetValue(facet, out var x) ? x : [];
                    var b = other.Facets.TryGetValue(facet, out var y) ? y : [];

                    if (!a.SequenceEqual(b, StringComparer.Ordinal))
                    {
                        problems.Add(
                            $"[{first.Key} vs {other.Key}] {facet} differs:\n      {first.Key}:\n        "
                                + string.Join("\n        ", a)
                                + $"\n      {other.Key}:\n        "
                                + string.Join("\n        ", b)
                        );
                    }
                }
            }
        }

        return [.. problems.Select(p => $"{row.Id}: {p}")];
    }

    /// <summary>能力 1 つで流し、面ごとの行を返す（静的な規則の違反は <paramref name="problems"/> へ足す）</summary>
    private static IReadOnlyDictionary<string, IReadOnlyList<string>> Project(
        SyncPlanExpectationInput input,
        string key,
        List<string> problems,
        Action<SyncPlanCapabilityNetRunner.StepPlanResult>? onStepPlan,
        Action<SyncLoss>? onLoss
    )
    {
        var facets = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var isDialect = SyncPlanExpectationCapabilities.IsDialect(key);
        var world = new ExpectationWorld(
            key,
            SyncPlanExpectationCapabilities.Get(key, input.TableSchema)
        );
        input.Live(world);
        var labels = new Dictionary<SchemaDiffItem, int>(ReferenceEqualityComparer.Instance);
        List<SchemaDiffItem> items;

        try
        {
            if (input.Items is { } handItems)
            {
                items = [.. handItems(world)];

                for (var i = 0; i < items.Count; i++)
                {
                    labels[items[i]] = i;
                }
            }
            else
            {
                input.Target!(world);
                items = new SchemaDiffService()
                    .Compute(
                        world.Live.Entities,
                        world.Live.Relationships,
                        world.Target.Entities,
                        world.Target.Relationships,
                        world.Capabilities,
                        world.Live.AutoIncrementColumns
                    )
                    .Items;
                facets[ExpectationFacet.Diff] = SyncPlanProjection.Diff(items, labels);
                input.Select?.Invoke(items);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            facets[ExpectationFacet.Exception] = [Describe(ex)];
            return facets;
        }

        if (!input.Plans && !input.ExpectsPlan && !isDialect)
        {
            return facets;
        }

        SyncPlan plan;
        var context = input.Context(world);

        try
        {
            plan = new SyncPlanner().BuildPlan(items, world.Capabilities, context);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            facets[ExpectationFacet.Exception] = [Describe(ex)];

            // 製品が断った計画にも関係 N4 を掛ける（文で表せない項目なら「文で表せない」と数え、製品が理由を名指しして断ったことを見る。
            // 計画器も例外を投げる計画は数えない）
            RelationsOnStepPlan(null);
            return facets;
        }

        foreach (var (facet, lines) in SyncPlanProjection.Plan(plan, labels, world.Live.Entities))
        {
            facets[facet] = lines;
        }

        // 計画が空か（IsEmpty）は、セクション・再構築・列順の移動の 3 面が空であることと一致する（行は 3 面で「空」を書く）
        if (
            plan.IsEmpty
            != (plan.Sections.Count == 0 && plan.Rebuilds.Count == 0 && plan.Reorders.Count == 0)
        )
        {
            problems.Add(
                $"[{key}] plan.IsEmpty is {plan.IsEmpty}, but the sections, rebuilds and reorders say otherwise"
            );
        }

        // 関係 N3（除外の不動点）：差分から作った項目の行にだけ掛ける（手で組んだ項目の行は、差分が作らない組み合わせを持ちうる）。
        // 計画の形は、実方言なら同期スクリプト、能力の組だけの行ならセクション・再構築・列順の 3 面で比べる
        if (input.Items is null)
        {
            problems.AddRange(
                SyncPlanCapabilityNetRunner
                    .ExclusionFixedPointProblems(
                        items,
                        plan,
                        world.Capabilities,
                        context,
                        isDialect
                            ? SyncPlanExpectationCapabilities.Provider(key).SyncScriptBuilder.Build
                            : shape => PlanShape(shape, labels, world.Live.Entities)
                    )
                    .Select(p => $"[{key}] {p}")
            );
        }

        RelationsOnStepPlan(plan);

        if (isDialect)
        {
            string? script = null;

            // 実方言の行は、網と同じく同期スクリプトまで作り、静的な規則で DB が断る文の並びを見る
            try
            {
                script = SyncPlanExpectationCapabilities
                    .Provider(key)
                    .SyncScriptBuilder.Build(plan);

                // 計画の入力（DB の今の図）が無い行は、DB にある表を知らないので見ない
                if (context is not null)
                {
                    problems.AddRange(
                        SyncPlanTableQualification
                            .Problems(key, script, context.LiveEntities, plan, input.TableSchema)
                            .Select(p => $"[{key}] {p}")
                    );
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                problems.Add($"[{key}] script threw: {Describe(ex)}");
            }

            // スクリプトを組めなかった行は上で名指しした。空のスクリプトで見ると、関係の無い「書かれていない」が重なる
            if (onLoss is not null && script is not null)
            {
                try
                {
                    foreach (
                        var loss in SyncPlanLossRules.Evaluate(
                            key,
                            world.Live.Entities,
                            world.Live.Relationships,
                            plan,
                            script,
                            SyncLossFacts.FromImport(
                                world.Live.Entities,
                                world.Live.UnimportedIndexes,
                                world.Live.HiddenConstraints
                            )
                        )
                    )
                    {
                        onLoss(loss);
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    problems.Add($"[{key}] loss rules threw: {Describe(ex)}");
                }
            }

            try
            {
                var verdict = SyncPlanStaticRules.Evaluate(
                    key,
                    input.TableSchema,
                    world.Live.Entities,
                    world.Live.Relationships,
                    [.. items.Where(i => i.IsSelected)],
                    plan,
                    world.Capabilities,
                    columnDefaults: context?.ColumnDefaults,
                    columnByteLengths: context?.ColumnByteLengths,
                    foreignKeyBindings: context?.ForeignKeyBindings,
                    unimportedIndexes: world.Live.UnimportedIndexes,
                    unmodeledNames: context?.UnmodeledConstraintNames
                );
                // 静的な規則 U1（選んでいない列の変更）は差分から作った項目の行にだけ掛ける（関係 N3 と同じ。手で組んだ項目は、差分が必ず
                // 持たせる変更前の列〔OldColumn〕を持たないか、DB 側の図と違う列を持ちうるので、項目が述べる変更を読めない）
                problems.AddRange(
                    verdict
                        .Violations.Where(v =>
                            input.Items is null
                            || !v.StartsWith(SyncPlanStaticRules.U1Prefix, StringComparison.Ordinal)
                        )
                        .Select(v => $"[{key}] static rules: {v}")
                );
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // 静的な規則は取り込んだ図と差分の項目を前提にする（手で組んだスタブの項目では読めないことがある）
                problems.Add($"[{key}] static rules threw: {Describe(ex)}");
            }
        }

        return facets;

        // 関係 N4 を製品の計画（製品が例外を投げたら null）に掛ける
        void RelationsOnStepPlan(SyncPlan? product)
        {
            // 関係 N4（文の並びの計画の形）：手で組んだ項目の行にも掛ける（文で表せない計画は掛けずに理由を数える）
            var stepPlan = SyncPlanCapabilityNetRunner.StepPlanProblems(
                items,
                product,
                world.Capabilities,
                context
            );

            if (stepPlan is not null)
            {
                problems.AddRange(stepPlan.Problems.Select(p => $"[{key}] {p}"));
                onStepPlan?.Invoke(stepPlan);
            }
        }
    }

    /// <summary>計画の形（セクション・再構築・列順の 3 面）を 1 つの文字列にする（関係 N3 が能力の組だけの行で比べる）</summary>
    private static string PlanShape(
        SyncPlan plan,
        Dictionary<SchemaDiffItem, int> labels,
        IReadOnlyList<Entity> liveEntities
    )
    {
        var facets = SyncPlanProjection.Plan(plan, labels, liveEntities);
        string[] shapeFacets =
        [
            ExpectationFacet.Sections,
            ExpectationFacet.Rebuilds,
            ExpectationFacet.Reorders,
        ];

        return string.Join(
            "\n",
            shapeFacets.SelectMany(facet =>
                facets.TryGetValue(facet, out var lines) ? lines.Prepend($"[{facet}]") : []
            )
        );
    }

    private static string Describe(Exception ex) =>
        $"{ex.GetType().Name}: {ex.Message.Split('\n')[0].TrimEnd('\r')}";
}
