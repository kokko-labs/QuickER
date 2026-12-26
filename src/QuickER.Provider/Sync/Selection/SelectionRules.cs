using System.Linq;

namespace QuickER.Provider.Sync.Selection;

/// <summary>
/// 計画が選んだ項目のうち、計画に載せられない項目を外す規則（<see cref="SelectionRule"/>）と、規則を流す順の表
/// </summary>
/// <remarks>
/// <para>
/// 規則は 1 つ 1 ファイル（<c>SelectionRules.{規則}.cs</c>）に置く。どれも、いま選んでいる項目とその同期後の事実
/// （<see cref="SelectionState"/>）と、除外の周で変わらない文脈（<see cref="SelectionContext"/>）を受け取り、取り下げ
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
        ExcludeColumnsWithoutType,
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
        ExcludeItemsWithHeldConstraintNames,
        ExcludeItemsWithCollidingConstraintNames,
        ExcludeItemsRequiringUnselected,
        ExcludeChangesBreakingLiveDependents,
        ExcludeChangesShiftingPositionalDependents,
        ExcludeDropsLeavingNoColumns,
        ExcludeRebuildsLosingImportDiscardedContent,
        ExcludeRebuildsBlockedByExternalDefinition,
        ExcludeForeignKeysToUncheckableParentKeys,
        ExcludeChangesBlockedByUnmodeledConstraints,
        ExcludeForeignKeysWithPostSyncTypeMismatch,
        ExcludeSetNullForeignKeysOnNotNullColumns,
        ExcludeAddColumnsRefusedByTableTypes,
        ExcludeChangesRewritingUnreadableColumns,
        ExcludeRemovalsLosingPromisedKeys,
        ExcludeSplitForeignKeyReplacements,
    ];

    /// <summary>
    /// 周ごとに流す規則の表から、先回りの並びに使えない 3 つの規則（DB のビュー・トリガー・索引を壊す変更の規則
    /// <see cref="ExcludeChangesBreakingLiveDependents"/>・位置で読み書きする物の表の列の位置を動かす変更の規則
    /// <see cref="ExcludeChangesShiftingPositionalDependents"/>・計画が作る制約どうしの名前の重なりの規則
    /// <see cref="ExcludeItemsWithCollidingConstraintNames"/>）を除いた並び（表の順のまま）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 先回りの並び（<see cref="PlanSelection.SettleMonotoneRules"/>）だけが使う。読むのは、ビューの規則と位置の規則が判定器へ渡す作り直す表の集合
    /// （<see cref="SelectionState.ProjectedRebuiltTables"/>）と、計画が作る制約どうしの規則が候補の生き残りを試す並び
    /// （<see cref="SelectionState.SurvivorsOfMonotoneRules"/>）。
    /// </para>
    /// <para>
    /// 除く 3 つは単調でない（単調＝選んだ項目が減るほど外す項目が増えるだけ）。ビューの規則と位置の規則は、その表自身の項目が外れると
    /// 壊れなくなりうる。計画が作る制約どうしの規則は、重なる相手の項目が外れると外さなくなる（候補が 1 つに減る）うえ、この並びを読むので、表に
    /// 入れると周が自分を呼び返す。
    /// </para>
    /// <para>
    /// 残る規則にも、単調でないものが 5 つある。列が残らない表の規則（<see cref="ExcludeDropsLeavingNoColumns"/>）は、列の削除が 1 つ外れると
    /// 残りを外さなくなり、SET NULL の規則（<see cref="ExcludeSetNullForeignKeysOnNotNullColumns"/>）は、子の列を NOT NULL にする主キーの変更が
    /// 外れると外部キーを外さなくなり、作るはずだった列の集合の規則（<see cref="ExcludeRemovalsLosingPromisedKeys"/>）は、同じ集合を外す別の項目が
    /// 先に外れてキーが残ると外さなくなり、図に無い制約の規則（<see cref="ExcludeChangesBlockedByUnmodeledConstraints"/>）は、
    /// 同じ外部キーを支えられる別のキーを外す項目が外れてキーが残ると外さなくなり、読めない列の規則（<see cref="ExcludeChangesRewritingUnreadableColumns"/>）は、列の追加・削除が外れて
    /// 動く列が変わると列順の項目を外さなくなる（列順の項目は、作り直す表も制約の名前も変えない）。作るはずだった列の集合の規則を除くと、この規則が後で外す主キーの変更を名前の重なりの規則が「残る」と数え、その既定の
    /// 主キー名を使う別の表の制約を余計に外す。だから、この表を何も外れなくなるまで当てた並びは、最終の計画の並びを含むとは限らない。読む側が何に頼れるかは
    /// <see cref="PlanSelection.SettleMonotoneRules"/> に書く。
    /// </para>
    /// <para>
    /// 表の写しを書き下さない（表が 2 つに割れる）。ここで規則を名指すのは、この 3 つを除くこの 1 か所だけ。
    /// </para>
    /// </remarks>
    internal static readonly SelectionRule[] MonotoneRounds =
    [
        .. EachRound.Where(rule =>
            rule != (SelectionRule)ExcludeChangesBreakingLiveDependents
            && rule != (SelectionRule)ExcludeChangesShiftingPositionalDependents
            && rule != (SelectionRule)ExcludeItemsWithCollidingConstraintNames
        ),
    ];
}
