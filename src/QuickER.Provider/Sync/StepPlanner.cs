using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Provider.Sync.Assessment;
using QuickER.Provider.Sync.Scheduling;
using QuickER.Provider.Sync.Selection;
using QuickER.Provider.Sync.State;
using QuickER.Provider.Sync.Steps;
using QuickER.Provider.Sync.TableRebuilds;

namespace QuickER.Provider.Sync;

/// <summary>
/// 同期の計画を文の並びとして作る（呼ぶのは製品の入口 <see cref="SyncPlanner"/> の 1 か所だけ）。逐次 DDL の方言は選択 → 組み立て → 評価 → 前寄せと取り下げの輪 → 前後の名指し、テーブル再構築の方言は
/// 選択 → 組み立て → 評価
/// </summary>
/// <remarks>
/// <para>
/// テーブル再構築の方言（<see cref="TableRebuildDialects.Requires"/>）は、選択（<see cref="PlanSelection.PrepareSelection"/>）→ 組み立て
/// （<see cref="TableRebuildScheduler"/>）→ 評価（<see cref="AssessmentRules.Assess"/>）を 1 回だけ流す。前寄せ・取り下げ・前後の名指しは無い。
/// 計画の入力か DB の今の図が無ければ、選択の後に <see cref="InvalidOperationException"/>。
/// </para>
/// <para>逐次 DDL の方言の段（周ごとに繰り返す）：</para>
/// <list type="number">
/// <item>
/// 選択：取り下げた項目を除いた選んだ項目を外し終え、選んだ項目の最終形とその同期後の事実を作る
/// （<see cref="PlanSelection.PrepareSelection"/>）。警告と外した項目の積み先は周ごとに新しく作る。
/// </item>
/// <item>組み立て：文の並びを組む（<see cref="SequentialScheduler"/>）。</item>
/// <item>
/// 断られる変更（DB の今の図があるときだけ）：文の並びを歩き、DB が必ず断る変更を決める（<see cref="RefusedChanges"/>。外さずに計画の
/// <see cref="SyncPlan.RefusedChanges"/> へ載せる）。DDL が暗黙コミットされる方言では、新しい側が断られる作り直しの古い側を残すと決めて
/// （<see cref="KeptReplacements"/>）、周の先頭（選択）へ戻る。
/// </item>
/// <item>評価：規則の表を流して、項目を外さずに積む警告を決める（<see cref="AssessmentRules.Assess"/>）。</item>
/// <item>
/// 前寄せと取り下げ（DDL が暗黙コミットされる方言で、DB の今の図があるときだけ）：先頭に置いても必ず断られる文（名前・定義・計算列の理由）が
/// あれば、それを先頭へ移す（<see cref="RefusedChangeFindings.StopFirst"/>）。無ければ、先頭へ移すと通りうる外部キーの追加（型・SET NULL・
/// 同期の途中でできる相手の理由と、一意制約と名前を分け合う新しい外部キー。<see cref="RefusedChangeFindings.StopLast"/>）を外部キーの追加の最後へ移し
/// （<see cref="RefusedChanges.MoveForeignKeysLast"/>）、残す外部キーに必ず断られる最初の文（キーの削除は組）を
/// 決める（<see cref="Refusals.FindCertain"/>）。組に後ろで付け直すキーの削除が 2 つ以上あり、取り下げる一意制約の作り直しが見つかれば
/// （<see cref="UniqueRebuildWithdrawal"/>）、その項目を取り下げて周の先頭（選択）へ戻る。見つからなければ組を先頭へ移す
/// （<see cref="MoveFirst"/>）。
/// </item>
/// <item>
/// 前後の名指し（同じ方言で）：移した後の並びを歩き直し、既存の行で断られうる文と、前寄せしなかった断られるとみなす文（前寄せした文が
/// 断られるとみなす文のときだけ）の前後で外れている制約を名指しする（<see cref="RefusableChangeNaming"/>）。
/// </item>
/// </list>
/// <para>
/// 周の数は選んだ項目の数の 2 倍 + 1 までで、超えたら <see cref="InvalidOperationException"/>（1 周は、選んだ項目を 1 つ取り下げるか、古い側を
/// 残す作り直しを 1 つ以上増やすだけなので、超えるのは、決めた項目を次の周の選択へ伝えていないとき）。
/// </para>
/// <para>
/// 警告の並びは、選択の名指し → 評価の規則 → 取り下げの名指し（取り下げた順）→ 前後の名指し。外した項目の並びは、選択が外した項目 →
/// 取り下げた項目（取り下げた順）。
/// </para>
/// </remarks>
internal static class StepPlanner
{
    /// <summary>選んだ差分の項目から、文の並びの計画を作る</summary>
    /// <param name="selected">選んだ差分項目（項目の選択の印は読まない）</param>
    /// <param name="capabilities">対象方言の同期ケーパビリティ（逐次 DDL の方言とテーブル再構築の方言）</param>
    /// <param name="context">計画の入力（無ければ <c>null</c>。テーブル再構築の方言では要る）</param>
    /// <returns>計画か、文で表せない理由</returns>
    /// <exception cref="InvalidOperationException">
    /// 周の数が上限を超えた（逐次 DDL の方言）か、テーブル再構築の方言で計画の入力が無い
    /// </exception>
    public static StepPlannerResult Plan(
        IReadOnlyList<SchemaDiffItem> selected,
        SyncDialectCapabilities capabilities,
        SyncPlanContext? context
    )
    {
        var live = LiveSchema.From(context);
        var promisedKeys = PromisedKeys.Of(selected, live);

        if (TableRebuildDialects.Requires(capabilities))
        {
            return PlanTableRebuilds(selected, capabilities, context, live, promisedKeys);
        }

        var carried = new List<WithdrawnRebuild>();
        var kept = new HashSet<SchemaDiffItem>(ReferenceEqualityComparer.Instance);
        var rounds = selected.Count * 2 + 1;

        for (var round = 0; round < rounds; round++)
        {
            var withdrawn = new HashSet<SchemaDiffItem>(
                carried.Select(c => c.Item),
                ReferenceEqualityComparer.Instance
            );
            var warnings = new List<SyncPlanWarning>();
            var excluded = new List<SchemaDiffItem>();

            var prepared = PlanSelection.PrepareSelection(
                selected.Where(i => !withdrawn.Contains(i)),
                capabilities,
                context,
                live,
                promisedKeys,
                kept,
                warnings,
                excluded
            );

            var schedule = SequentialScheduler.Schedule(
                prepared.Facts.PostSync,
                live,
                capabilities
            );
            var steps = schedule.Steps;

            if (steps is null)
            {
                return new StepPlannerResult(
                    null,
                    schedule.Unrepresentable,
                    prepared.Facts,
                    [.. carried.Select(c => c.Item)]
                );
            }

            var walk = live is null ? null : PlanWalk.Over(steps, live, capabilities);
            var findings = walk is null ? null : RefusedChanges.Find(walk, prepared.Facts);

            // DDL が暗黙コミットされる方言では、新しい側が断られる作り直しの古い側を外さない（残すと決めて選択からやり直す）
            if (!capabilities.TransactionalDdl && findings is not null)
            {
                var newlyKept = KeptReplacements.Find(
                    walk!,
                    findings.Refused,
                    prepared.Facts,
                    kept
                );

                if (newlyKept.Count > 0)
                {
                    kept.UnionWith(newlyKept);
                    continue;
                }
            }

            AssessmentRules.Assess(new PlanAssessment(prepared.Facts, schedule), warnings);
            AssessmentRules.Add(warnings, findings?.SharedNames ?? []);

            var movedFirst = 0;
            CertainRefusal? moved = null;

            // DDL が暗黙コミットされる方言では、必ず断られる文を先頭へ移し（付け直すキーの削除が 2 つ以上の組は、一意制約の作り直しを
            // 取り下げて選択からやり直す）、移した後の並びで断られうる文の前後の制約を名指しする
            if (!capabilities.TransactionalDdl && live is not null)
            {
                var refusal = findings!.StopFirst;

                if (refusal is null)
                {
                    steps = RefusedChanges.MoveForeignKeysLast(steps, findings.StopLast);
                    refusal = Refusals.FindCertain(
                        PlanWalk.Over(steps, live, capabilities),
                        prepared.Facts
                    );
                }

                if (refusal is not null)
                {
                    var withdrawal = UniqueRebuildWithdrawal.Find(steps, refusal, prepared.Facts);

                    if (withdrawal is not null)
                    {
                        carried.Add(withdrawal);
                        continue;
                    }

                    steps = MoveFirst.Apply(steps, refusal);
                    movedFirst = refusal.Moved.Count;
                    moved = refusal;
                }

                AssessmentRules.Add(warnings, carried.Select(c => c.Warning));
                AssessmentRules.Add(
                    warnings,
                    RefusableChangeNaming.Constraints(
                        PlanWalk.Over(steps, live, capabilities),
                        prepared.Facts,
                        moved
                    )
                );
            }

            excluded.AddRange(carried.Select(c => c.Item));

            return new StepPlannerResult(
                new SyncPlan
                {
                    Steps = WithTableSchemas(steps, capabilities.UnqualifiedTableSchema),
                    MovedFirstCount = movedFirst,
                    Warnings = warnings,
                    RefusedChanges = findings?.Refused ?? [],
                    ExcludedItems = excluded,
                },
                null,
                prepared.Facts,
                [.. carried.Select(c => c.Item)]
            );
        }

        throw new InvalidOperationException(
            "The step planner did not settle within the round limit (twice the selected items + 1)."
        );
    }

    /// <summary>
    /// テーブル再構築の方言の計画を、文の並びとして作る（選択 → 組み立て → 評価）
    /// </summary>
    /// <remarks>
    /// 前寄せ・取り下げ・前後の名指しは無い（再構築の方言は表ごと作り直し、文を流す途中で外れたまま残る制約を作らない）ので、周は 1 回だけ。
    /// 計画の入力か DB の今の図が無ければ、選択の後に <see cref="InvalidOperationException"/>。
    /// </remarks>
    private static StepPlannerResult PlanTableRebuilds(
        IReadOnlyList<SchemaDiffItem> selected,
        SyncDialectCapabilities capabilities,
        SyncPlanContext? context,
        LiveSchema? live,
        IReadOnlySet<KeyColumnsId> promisedKeys
    )
    {
        var warnings = new List<SyncPlanWarning>();
        var excluded = new List<SchemaDiffItem>();

        var prepared = PlanSelection.PrepareSelection(
            selected,
            capabilities,
            context,
            live,
            promisedKeys,
            new HashSet<SchemaDiffItem>(),
            warnings,
            excluded
        );

        if (context is null || live is null)
        {
            // 再構築の合成には DB の今の図が要る（図の定義を直接使うと選んでいない変更が紛れ込む）
            throw new InvalidOperationException(
                "Rebuild dialects require a SyncPlanContext (live schema) to synthesize table rebuilds."
            );
        }

        var schedule = TableRebuildScheduler.Schedule(
            prepared.Facts.PostSync,
            live,
            context,
            capabilities
        );
        var steps = schedule.Steps;

        if (steps is null)
        {
            return new StepPlannerResult(null, schedule.Unrepresentable, prepared.Facts, []);
        }

        AssessmentRules.Assess(new PlanAssessment(prepared.Facts, schedule), warnings);

        return new StepPlannerResult(
            new SyncPlan
            {
                Steps = steps,
                Warnings = warnings,
                ExcludedItems = excluded,
            },
            null,
            prepared.Facts,
            []
        );
    }

    /// <summary>文が書く表のうち、修飾の無い名前の表に、SQL へ書くときのスキーマを付けた文の並びを作る</summary>
    /// <remarks>
    /// 計画を返す直前に当てる。前の段は表名で表を照らすので、スキーマの欄を読まない。DB にもうある表にも、この計画が作る表にも同じスキーマを
    /// 付けるので、作る表は比べた表と同じスキーマにでき、取り込み直すと図と同じ名前で返る。
    /// </remarks>
    /// <param name="steps">組み立てた文の並び</param>
    /// <param name="schema">
    /// 修飾の無い表のスキーマ（<see cref="SyncDialectCapabilities.UnqualifiedTableSchema"/>。名前を宣言しない方言は <c>null</c> で、付けない）
    /// </param>
    internal static IReadOnlyList<SyncStep> WithTableSchemas(
        IReadOnlyList<SyncStep> steps,
        string? schema
    )
    {
        if (schema is null)
        {
            return steps;
        }

        return
        [
            .. steps.Select(step =>
                step switch
                {
                    DropForeignKeyStep s => s with
                    {
                        TableSchema = SchemaOf(s.ChildTable),
                        ParentTableSchema = SchemaOf(s.ParentTable),
                    },
                    AddForeignKeyStep s => s with
                    {
                        TableSchema = SchemaOf(s.ChildTable),
                        ParentTableSchema = SchemaOf(s.ParentTable),
                    },
                    CreateTableStep s => s with { TableSchema = SchemaOf(s.TableName) },
                    DropTableStep s => s with { TableSchema = SchemaOf(s.TableName) },
                    AddColumnStep s => s with { TableSchema = SchemaOf(s.TableName) },
                    AlterColumnStep s => s with { TableSchema = SchemaOf(s.TableName) },
                    DropColumnStep s => s with { TableSchema = SchemaOf(s.TableName) },
                    DropPrimaryKeyStep s => s with { TableSchema = SchemaOf(s.TableName) },
                    AddPrimaryKeyStep s => s with { TableSchema = SchemaOf(s.TableName) },
                    DropUniqueConstraintStep s => s with { TableSchema = SchemaOf(s.TableName) },
                    AddUniqueConstraintStep s => s with { TableSchema = SchemaOf(s.TableName) },
                    SetTableDescriptionStep s => s with { TableSchema = SchemaOf(s.TableName) },
                    SetColumnDescriptionStep s => s with { TableSchema = SchemaOf(s.TableName) },
                    // 表の作り直し・列の移動の文は、既定のスキーマの名前を宣言しない方言だけが持つ
                    _ => step,
                }
            ),
        ];

        // 修飾した名前の表は、名前がそのままスキーマを書く
        string? SchemaOf(string tableName) =>
            SchemaQualifiedName.IsQualified(tableName) ? null : schema;
    }
}

/// <summary>計画器（<see cref="StepPlanner"/>）の計画の結果（逐次 DDL の方言とテーブル再構築の方言）</summary>
/// <param name="Plan">文の並びの計画（製品の入口がそのまま返す。文で表せない項目があれば <c>null</c>）</param>
/// <param name="Unrepresentable">文で表せない理由（表せれば <c>null</c>）</param>
/// <param name="Facts">
/// 最後の周の計画の事実（選んだ項目の最終形の同期後の事実・DB の今の図・方言の宣言ほか）。計画の外から計画を照らす照合
/// （文の並びを歩いた終わりの状態と、同期後に在る制約の突き合わせ）が読む
/// </param>
/// <param name="Withdrawn">
/// 前寄せの組から取り下げた一意制約の作り直しの項目（取り下げた順。無ければ空。テーブル再構築の方言はいつも空）。計画の外した項目の末尾にも
/// 同じ順で載る
/// </param>
internal sealed record StepPlannerResult(
    SyncPlan? Plan,
    string? Unrepresentable,
    AssessmentFacts Facts,
    IReadOnlyList<SchemaDiffItem> Withdrawn
);
