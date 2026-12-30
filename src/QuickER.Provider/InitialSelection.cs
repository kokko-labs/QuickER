using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Provider.Sync.Selection;

namespace QuickER.Provider;

/// <summary>
/// 差分の初めの選択：DB が断ると分かっている追加と、足せても行を断ることがある追加を、初めから選ばない形にする
/// </summary>
/// <remarks>
/// <para>
/// 差分（<see cref="SchemaDiffService.Compute"/>）は追加を全部選んだ形で返す。<see cref="Apply"/> がその中から、残る制約と名前か定義が
/// 重なる追加・型の組か NULL の可否で断られる外部キーの追加の選択を外し、理由（<see cref="SchemaDiffItem.Holds"/>）を付ける。
/// 既定で外れている破壊的な変更には触らない。
/// </para>
/// <para>
/// 図の中の 2 つの制約どうしの名前の重なりは外さない（図を直すほかに通す道が無い）。DB の事実が足りず受けるとも断るとも言えない型の組も、
/// 選んだままにする。選んでいない変更を前提にする項目（無い表・列・キー）は、計画（<see cref="SyncPlanner"/>）が外して名指しする。
/// </para>
/// <para>
/// 呼び出し側は、差分を作った直後（選択が既定のまま）に 1 回だけ <see cref="Apply"/> を呼び、選択が変わるたびに
/// <see cref="ItemsToFollow"/> を読む。
/// </para>
/// </remarks>
public sealed class InitialSelection
{
    private readonly IReadOnlyList<SchemaDiffItem> _items;
    private readonly SelectionHolds _holds;

    private InitialSelection(IReadOnlyList<SchemaDiffItem> items, SelectionHolds holds)
    {
        _items = items;
        _holds = holds;
    }

    /// <summary>差分が作った直後の項目へ、初めの選択を当てる</summary>
    /// <param name="items">差分の項目の全部（選択は既定のまま）</param>
    /// <param name="capabilities">対象方言の同期の宣言</param>
    /// <param name="context">計画に渡すものと同じ、DB の今の図と事実</param>
    /// <returns>選択が変わった後に、続けて選ぶ項目を答えるもの</returns>
    /// <remarks>
    /// 判定は、どの項目の選択も変える前の既定の選択から決める（選択を外した項目が、ほかの項目の答えを変えない）。
    /// </remarks>
    public static InitialSelection Apply(
        IReadOnlyList<SchemaDiffItem> items,
        SyncDialectCapabilities capabilities,
        SyncPlanContext context
    )
    {
        var holds = new SelectionHolds(items, capabilities, context);
        var held = new List<(SchemaDiffItem Item, IReadOnlyList<SelectionHold> Holds)>();

        foreach (var item in items.Where(i => i.IsSelected))
        {
            var reasons = holds.WithWaitedItems(item);

            if (reasons.Count > 0)
            {
                held.Add((item, reasons));
            }
        }

        foreach (var (item, reasons) in held)
        {
            item.Holds = reasons;
            item.IsSelected = false;
        }

        return new InitialSelection(items, holds);
    }

    /// <summary>
    /// 初めから選ばなかった追加のうち、いまの選択では理由が全部無くなり、まだ選ばれておらず、利用者が外してもいない項目
    /// </summary>
    /// <param name="isDeselectedByUser">利用者が自分で外した項目か</param>
    /// <remarks>
    /// 呼び出し側はこの項目を選ぶ。逆向き（理由が戻ったときに選択を外す）は無い。
    /// </remarks>
    public IReadOnlyList<SchemaDiffItem> ItemsToFollow(
        Func<SchemaDiffItem, bool> isDeselectedByUser
    )
    {
        var waiting = _items
            .Where(i => i.Holds.Count > 0 && !i.IsSelected && !isDeselectedByUser(i))
            .ToList();

        return waiting.Count == 0 ? [] : _holds.Released(waiting);
    }
}
