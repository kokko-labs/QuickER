using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Selection;

internal static partial class SelectionRules
{
    /// <summary>
    /// 同じ定義の外部キーを外す項目と作る項目の組（<see cref="SelectionContext.ForeignKeyReplacements"/>）の片方だけが残っていれば、残りも計画から外し、
    /// <see cref="SyncPlanWarningKind.ForeignKeyReplacementWithdrawn"/> で名指しする
    /// </summary>
    /// <param name="state">選択済みの項目（外部キーの作り直しは展開前）</param>
    /// <param name="context">文脈（周の前の選んだ項目から決めた組・識別子の上限）</param>
    /// <returns>取り下げ（選んだ項目の並びの順）</returns>
    /// <remarks>
    /// <para>
    /// 作る側だけが外れると、選んだ削除が流れて DB から外部キーが消える。外す側だけが外れると、同じ定義の外部キーが 2 本になる。どちらも、
    /// 名前か参照アクションを変えるだけの図が求めていない結果なので、両方を外して DB の外部キーを残す。片方がなぜ外れたかは、外した規則の警告が
    /// 名指しする。
    /// </para>
    /// <para>
    /// 作り直しは 2 つの組に入りうる（古い側と新しい側の定義が違う）。取り下げの名指しは、その項目が入る組の全部に付ける。その項目を外したことで
    /// 割れた隣の組は、次の周が外す（2 本の名前をずらす変更では、鎖の端まで外れる）。
    /// </para>
    /// <para>
    /// 組は周の前に決めて変わらないので、選んだ項目が減るほど外す項目が増えるだけ（単調）。だから先回りの並び（<see cref="MonotoneRounds"/>）に入る。
    /// 周の途中の並びから組を決めると、片方が既に外れた組が見えず、もう片方を残すと答える。
    /// </para>
    /// <para>
    /// 選んでいない側は組にならない。削除だけを選んだ同期は、選んだとおり外部キーを外す。
    /// </para>
    /// </remarks>
    private static IReadOnlyList<Withdrawal> ExcludeSplitForeignKeyReplacements(
        SelectionState state,
        SelectionContext context
    )
    {
        if (context.ForeignKeyReplacements.Count == 0)
        {
            return [];
        }

        var remaining = state.Items.ToHashSet<SchemaDiffItem>(ReferenceEqualityComparer.Instance);
        var split = context
            .ForeignKeyReplacements.Where(r =>
                remaining.Contains(r.Removing) != remaining.Contains(r.Creating)
            )
            .SelectMany(r => (SchemaDiffItem[])[r.Removing, r.Creating])
            .Where(remaining.Contains)
            .ToHashSet<SchemaDiffItem>(ReferenceEqualityComparer.Instance);

        return
        [
            .. state
                .Items.Where(split.Contains)
                .Select(item => new Withdrawal(
                    item,
                    [
                        .. context
                            .ForeignKeyReplacements.Where(r =>
                                ReferenceEquals(r.Removing, item)
                                || ReferenceEquals(r.Creating, item)
                            )
                            .Select(Warning),
                    ]
                )),
        ];

        // 名指しは「古い名前 → 新しい名前」（名前の変わらない組は名前だけ）
        SyncPlanWarning Warning(ForeignKeyReplacement replacement)
        {
            var limit = context.Capabilities.IdentifierLengthLimit;
            var before = PlanIdentity.SelectedForeignKeyName(
                replacement.Removing.ReplacedForeignKey ?? replacement.Removing,
                limit
            );
            var after = PlanIdentity.SelectedForeignKeyName(replacement.Creating, limit);

            return new SyncPlanWarning(
                SyncPlanWarningKind.ForeignKeyReplacementWithdrawn,
                SchemaDiffService.NormalizeTable(replacement.Creating.ChildEntity!),
                string.Equals(before, after, StringComparison.Ordinal)
                    ? after
                    : $"{before} → {after}"
            );
        }
    }
}
