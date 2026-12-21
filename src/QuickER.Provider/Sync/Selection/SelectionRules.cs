using System.Linq;

namespace QuickER.Provider.Sync.Selection;

/// <summary>
/// 計画が選んだ項目のうち、計画に載せられない項目を外す規則（<see cref="SelectionRule"/>）と、規則を流す順の表
/// </summary>
/// <remarks>
/// <para>
/// 規則は 1 つ 1 ファイル（<c>SelectionRules.{規則}.cs</c>）に置く。どれも、いま選んでいる項目とその同期後の事実
/// （<see cref="SelectionState"/>）と、選んだ項目に依らない文脈（<see cref="SelectionContext"/>）を受け取り、取り下げ
/// （<see cref="Withdrawal"/>）を返すだけで、受け取った並びも警告・外した項目の一覧も書き換えない。同期後の事実は状態から読み、
/// 規則が自分で求め直さない。
/// </para>
/// <para>
/// 規則を流すのは除外の周（<see cref="PlanSelection.ExcludeUntilStable"/>）だけ（規則をこの表の外から呼ばない）。周は表の順に規則を流し、規則が返した
/// 取り下げを次の規則の前に当てる。
/// </para>
/// </remarks>
internal static partial class SelectionRules
{
    /// <summary>
    /// 除外の周の前に 1 回だけ流す規則の表
    /// </summary>
    /// <remarks>
    /// 並びは仕様（後ろの規則は前の規則が外した後の並びを受ける）。項目そのもの（と DB の今の図）だけで決まり、ほかの選んだ項目を
    /// 材料にしない規則だけを置く。
    /// </remarks>
    internal static readonly SelectionRule[] BeforeRounds =
    [
        ExcludeTablesWithoutColumns,
        ExcludePrimaryKeyChangesOntoComputedColumns,
    ];

    /// <summary>
    /// 除外の周で、何も外れなくなるまで周ごとに流す規則の表
    /// </summary>
    /// <remarks>
    /// 並びは仕様（後ろの規則は前の規則が外した後の並びを受ける。並びを変えると、外す項目・警告・外した項目の並びが変わりうる）。
    /// 方言や入力で掛からない規則も表に置き、掛からないときは空の取り下げを返す（門は規則の中に持つ）。
    /// </remarks>
    internal static readonly SelectionRule[] EachRound =
    [
        ExcludeTablesWithCollidingConstraintNames,
        ExcludePrimaryKeysWithCollidingDefaultNames,
        ExcludeItemsRequiringUnselected,
        ExcludeChangesBreakingLiveDependents,
        ExcludeChangesShiftingPositionalDependents,
        ExcludeDropsLeavingNoColumns,
        ExcludeRebuildsLosingImportDiscardedContent,
        ExcludeRebuildsBlockedByExternalDefinition,
        ExcludeForeignKeysToUncheckableParentKeys,
        ExcludeForeignKeysWithPostSyncTypeMismatch,
        ExcludeSetNullForeignKeysOnNotNullColumns,
        ExcludeAddColumnsRefusedByTableTypes,
    ];

    /// <summary>
    /// 周ごとに流す規則の表から、単調でない 3 つの規則（DB のビュー・トリガー・索引を壊す変更の規則
    /// <see cref="ExcludeChangesBreakingLiveDependents"/>・位置で読み書きする物の表の列の位置を動かす変更の規則
    /// <see cref="ExcludeChangesShiftingPositionalDependents"/>・既定の主キー名が重なる主キーを作る項目の規則
    /// <see cref="ExcludePrimaryKeysWithCollidingDefaultNames"/>）を除いた並び（表の順のまま）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 先回りの並び（<see cref="PlanSelection.SettleMonotoneRules"/>）だけが使う。読むのは、ビューの規則と位置の規則が判定器へ渡す作り直す表の集合
    /// （<see cref="SelectionState.ProjectedRebuiltTables"/>）と、既定の主キー名の規則が候補の生き残りを試す並び
    /// （<see cref="SelectionState.SurvivorsOfMonotoneRules"/>）。
    /// </para>
    /// <para>
    /// 残る規則は、選んだ項目が減るほど外す項目が増えるだけ（単調）なので、今の並びに残る規則を何も外れなくなるまで当てた並びは、最終の計画の
    /// 並びを含む。DB の外の照合順序の親のキーへの外部キーの規則（<see cref="ExcludeForeignKeysToUncheckableParentKeys"/>）は、取込の事実と
    /// 項目そのものだけで外すので、ほかの項目が外れても外す項目は変わらない。除く規則は先回りの並びに項目を残すだけなので、含む向きは崩れない。ビューの規則と位置の規則は、その表自身の項目が外れると
    /// 壊れなくなりうる。既定の主キー名の規則は、重なる相手の項目が外れると外さなくなる（候補が 1 つに減る）。どちらも単調でない。既定の
    /// 主キー名の規則はこの並びを読むので、表に入れると周が自分を呼び返す。
    /// </para>
    /// <para>
    /// 表の写しを書き下さない（表が 2 つに割れる）。ここで規則を名指すのは、この 3 つの規則を除くこの 1 か所だけ。
    /// </para>
    /// </remarks>
    internal static readonly SelectionRule[] MonotoneRounds =
    [
        .. EachRound.Where(rule =>
            rule != (SelectionRule)ExcludeChangesBreakingLiveDependents
            && rule != (SelectionRule)ExcludeChangesShiftingPositionalDependents
            && rule != (SelectionRule)ExcludePrimaryKeysWithCollidingDefaultNames
        ),
    ];
}
