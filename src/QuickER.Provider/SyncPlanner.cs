using QuickER.Provider.Sync;
using QuickER.Provider.Sync.Assessment;
using QuickER.Provider.Sync.Scheduling;
using QuickER.Provider.Sync.Selection;
using QuickER.Provider.Sync.State;
using QuickER.Provider.Sync.TableRebuilds;

namespace QuickER.Provider;

/// <summary>
/// 差分項目から方言中立の実行計画（<see cref="SyncPlan"/>）を組み立てるサービス
/// </summary>
/// <remarks>
/// <para>
/// 計画を作る入口は <see cref="BuildPlan"/> の 1 つ。計画は計画器（<see cref="StepPlanner"/>）が文の並びとして作る。方言別レンダラー
/// （<see cref="ISyncScriptBuilder"/> の実装）はこの計画の文を SQL へ変換するだけでよく、選択フィルタ・
/// 出力順序・種別グループ化の知識を各方言に重複させない。
/// </para>
/// <para>
/// このクラスが持つのは製品の入口だけ。計画の段は <c>Sync/</c> の下にある：選択の前半（<see cref="PlanSelection.PrepareSelection"/>）・
/// 組み立て（<see cref="SequentialScheduler"/>・<see cref="TableRebuildScheduler"/>）・評価（<see cref="AssessmentRules"/>）と、
/// それらが共有する事実の述語（<see cref="PlanFacts"/>）と識別の入口（<see cref="PlanIdentity"/>）。文の種類の順は
/// <see cref="StepOrder"/> が持つ。
/// </para>
/// <para>
/// テーブル再構築方言（SQLite＝<see cref="SyncDialectCapabilities.SupportsAlterColumn"/> または
/// <see cref="SyncDialectCapabilities.SupportsForeignKeyAlter"/> が <c>false</c>）では、逐次 DDL で表現できない
/// 変更（列型変更・列削除・FK 変更・新規テーブルへの後付け FK）をテーブル単位の <see cref="TableRebuildPlan"/> へ
/// 集約する（合成には live スキーマが必須＝<see cref="SyncPlanContext"/> を要求する）。
/// </para>
/// </remarks>
public sealed class SyncPlanner
{
    /// <summary>選択済みの差分項目から実行計画を組み立てる</summary>
    /// <param name="items">全差分項目（未選択・情報表示専用の項目を含んでよい）</param>
    /// <param name="capabilities">対象方言の同期ケーパビリティ（rebuild への振り分けに用いる）</param>
    /// <param name="context">
    /// live スキーマ。rebuild 方言は合成に、列順を同期する逐次 DDL の方言（<see cref="SyncDialectCapabilities.ColumnReorder"/> が
    /// <see cref="ColumnReorderMode.Native"/>＝MySQL）は列順の項目の移動の組み立てに用いる。ほかの逐次 DDL 方言では省いてよい
    /// （<c>null</c> 可）。rebuild 方言で <c>null</c> を渡すか、Native の方言で
    /// 列順の項目を選んで <c>null</c> を渡すと <see cref="InvalidOperationException"/> を投げる（呼び出し側のバグ）
    /// </param>
    /// <returns>
    /// 選択済み項目から計画器（<see cref="StepPlanner"/>）が作った文の並びの計画（そのまま返す）
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// 文に要るメンバーの無い項目を渡したとき（項目の種類と無いメンバーを名指しする。差分〔<see cref="SchemaDiffService.Compute"/>〕が
    /// 作る項目はどれも文で表せる）・再構築の方言で計画の入力か DB の今の図が無いとき・除外の周か取り下げの輪が上限を超えたとき
    /// （どれも呼び出し側のバグ）
    /// </exception>
    public SyncPlan BuildPlan(
        IEnumerable<SchemaDiffItem> items,
        SyncDialectCapabilities capabilities,
        SyncPlanContext? context = null
    )
    {
        return BuildSelected([.. items.Where(i => i.IsSelected)], capabilities, context);
    }

    /// <summary>
    /// 計画が必ず断られると名指しした変更（<see cref="SyncPlan.RefusedChanges"/>）を、変更ごとにまとめ、一緒に選べば通る変更を添える
    /// </summary>
    /// <param name="plan">いま選んでいる項目の計画</param>
    /// <param name="items">計画に渡したものと同じ、全差分項目（選択も計画を作ったときのまま。この関数は選択を変えない）</param>
    /// <param name="capabilities">計画に渡したものと同じ、対象方言の同期ケーパビリティ</param>
    /// <param name="context">計画に渡したものと同じ、計画の入力</param>
    /// <returns>変更の並び（計画が名指しした順。名指しが無ければ空）</returns>
    /// <remarks>
    /// 一緒に選べば通る変更は、候補を足した計画をその場で作り直して確かめる（<see cref="PassingCompanions"/>）。断られる変更の数だけ計画を
    /// 作り直すので、選択が変わるたびでなく、流す前に知らせるときに 1 回だけ呼ぶ。大きい図で手間の上限（<see cref="PassingCompanions.WorkLimit"/>）を
    /// 超えたら、どの変更にも添えない（変更と理由は全部返す。一部にだけ添えると、添えない変更が通せない変更に見える）。
    /// </remarks>
    public IReadOnlyList<StoppingChange> ExplainRefusedChanges(
        SyncPlan plan,
        IReadOnlyList<SchemaDiffItem> items,
        SyncDialectCapabilities capabilities,
        SyncPlanContext? context
    )
    {
        if (plan.RefusedChanges.Count == 0 || LiveSchema.From(context) is not { } live)
        {
            return [];
        }

        var companions = new PassingCompanions(
            items,
            plan.RefusedChanges,
            live,
            capabilities.IdentifierLengthLimit,
            selected => BuildSelected(selected, capabilities, context)
        );

        var changes = plan
            .RefusedChanges.GroupBy(r => r.Item)
            .Select(g =>
            {
                var reasons = g.ToList();
                return new StoppingChange(g.Key, reasons, companions.Of(g.Key, reasons));
            })
            .ToList();

        return companions.IsCutOff
            ? [.. changes.Select(c => c with { PassesWith = null })]
            : changes;
    }

    /// <summary>項目の並びを全部選んだものとして計画を作る（項目の選択の印は読まない）</summary>
    private static SyncPlan BuildSelected(
        IReadOnlyList<SchemaDiffItem> selected,
        SyncDialectCapabilities capabilities,
        SyncPlanContext? context
    )
    {
        var planned = StepPlanner.Plan(selected, capabilities, context);

        if (planned.Plan is null)
        {
            throw new InvalidOperationException(
                $"The sync plan cannot be built from an incomplete item: {planned.Unrepresentable}. "
                    + "Pass the items that SchemaDiffService.Compute produced."
            );
        }

        return planned.Plan;
    }
}
