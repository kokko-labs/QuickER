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
        ExcludeItemsRequiringUnselected,
        ExcludeChangesBreakingLiveDependents,
        ExcludeChangesShiftingPositionalDependents,
        ExcludeDropsLeavingNoColumns,
        ExcludeRebuildsLosingImportDiscardedContent,
        ExcludeRebuildsBlockedByExternalDefinition,
        ExcludeForeignKeysWithPostSyncTypeMismatch,
        ExcludeSetNullForeignKeysOnNotNullColumns,
        ExcludeAddColumnsRefusedByTableTypes,
    ];

    /// <summary>
    /// 周ごとに流す規則の表から、DB のビュー・トリガー・索引を壊す変更の規則（<see cref="ExcludeChangesBreakingLiveDependents"/>）と、
    /// 位置で読み書きする物の表の列の位置を動かす変更の規則（<see cref="ExcludeChangesShiftingPositionalDependents"/>）を除いた並び（表の順のまま）
    /// </summary>
    /// <remarks>
    /// <para>
    /// ビューの規則と位置の規則が判定器へ渡す作り直す表の集合を決める先回りの並び（<see cref="SelectionState.ProjectedRebuiltTables"/>）だけが使う。
    /// ビューの規則は、作り直す表の集合をほかの選んだ項目から求めるので、ほかの規則が後で外す項目（後ろの規則・後の周の規則が外すもの）を
    /// 作り直しの理由に数えると、作り直さない表を作り直しの形で試して、外さなくてよい列の追加を偽の警告つきで外す。ほかの規則は、選んだ
    /// 項目が減るほど外す項目が増えるだけ（単調）なので、今の並びにほかの規則を何も外れなくなるまで当てた並びは、最終の計画の並びを含む。
    /// 位置の規則は単調でない（その表自身の項目が外れると位置が動かなくなりうる）ので当てない。当てない規則は先回りの並びに項目を
    /// 残すだけなので、含む向きは崩れない。
    /// </para>
    /// <para>
    /// 表の写しを書き下さない（表が 2 つに割れる）。ここで規則を名指すのは、この 2 つの規則を除くこの 1 か所だけ。
    /// </para>
    /// </remarks>
    internal static readonly SelectionRule[] EachRoundExceptLiveDependents =
    [
        .. EachRound.Where(rule =>
            rule != (SelectionRule)ExcludeChangesBreakingLiveDependents
            && rule != (SelectionRule)ExcludeChangesShiftingPositionalDependents
        ),
    ];
}
