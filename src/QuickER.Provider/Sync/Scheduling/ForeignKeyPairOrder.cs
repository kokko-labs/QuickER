using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.State;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider.Sync.Scheduling;

/// <summary>
/// 外部キーを付ける文の列の組を、参照先の同期後のキーの並びへ並べ替える（参照する列の並びがキーの並びと一致しないと外部キーを
/// 作れない方言）
/// </summary>
/// <remarks>
/// <para>
/// 参照先の同期後のキーは、同期後の主キー（<see cref="PostSyncSchema.PrimaryKeyOf"/>）、続いて同期後の一意制約
/// （<see cref="PostSyncSchema.UniqueKeys"/>）。参照する列の集合がどのキーともちょうど一致しなければ並べ替えない。並べ替えの規則は
/// DDL と同じ <see cref="ForeignKeyColumnOrder.ArrangeToKey"/>。
/// </para>
/// <para>
/// DB の今の図が無いとき、または参照先の表の同期後の主キーが分からないときは、文が持つ参照先の表の定義
/// （<see cref="ScheduledStep.ParentDefinition"/>）のキーへそろえる。
/// </para>
/// <para>列の組が 1 つ以下の文は並べ替えない。</para>
/// </remarks>
internal static class ForeignKeyPairOrder
{
    /// <summary>外部キーを付ける文の列の組を並べ替える</summary>
    /// <param name="steps">文の並び</param>
    /// <param name="postSync">同期後の事実</param>
    /// <param name="live">DB の今の図（無ければ null）</param>
    /// <returns>外部キーを付ける文の列の組を並べ替えた並び（ほかの文はそのまま）</returns>
    public static List<ScheduledStep> Arrange(
        IEnumerable<ScheduledStep> steps,
        PostSyncSchema postSync,
        LiveSchema? live
    )
    {
        return [.. steps.Select(ArrangeOne)];

        ScheduledStep ArrangeOne(ScheduledStep scheduled)
        {
            if (
                scheduled.Step is not AddForeignKeyStep add
                || add.ColumnPairs.Count < 2
                || scheduled.ParentDefinition is not { } parent
            )
            {
                return scheduled;
            }

            var arranged = ArrangePairs(add.ColumnPairs, add.ParentTable, parent, postSync, live);

            return arranged.SequenceEqual(add.ColumnPairs)
                ? scheduled
                : scheduled with
                {
                    Step = add with { ColumnPairs = arranged },
                };
        }
    }

    /// <summary>外部キーの列の組を、参照先の同期後のキーの並びへ並べ替える（分からなければ参照先の表の定義のキーの並び）</summary>
    /// <param name="pairs">列の組（宣言の順）</param>
    /// <param name="parentTable">参照先の表名</param>
    /// <param name="parent">参照先の表の定義</param>
    /// <param name="postSync">同期後の事実</param>
    /// <param name="live">DB の今の図（無ければ null）</param>
    public static List<ForeignKeyColumnNamePair> ArrangePairs(
        IReadOnlyList<ForeignKeyColumnNamePair> pairs,
        string parentTable,
        Entity parent,
        PostSyncSchema postSync,
        LiveSchema? live
    )
    {
        var table = SchemaNames.ToStoredForm(parentTable);

        return live is not null && postSync.PrimaryKeyOf(table) is { } postSyncKey
            ? ForeignKeyColumnOrder.ArrangeToKey(pairs, PostSyncKeys(table, postSyncKey, postSync))
            : ForeignKeyColumnOrder.ArrangeToReferencedKey(pairs, parent);
    }

    /// <summary>表の同期後のキーの列の並び（主キー、続いて一意制約）</summary>
    /// <param name="table">表名（保存する形）</param>
    /// <param name="primaryKey">同期後の主キー（無ければ空）</param>
    /// <param name="postSync">同期後の事実</param>
    public static IEnumerable<IReadOnlyList<string>> PostSyncKeys(
        string table,
        IReadOnlyList<string> primaryKey,
        PostSyncSchema postSync
    )
    {
        if (primaryKey.Count > 0)
        {
            yield return primaryKey;
        }

        if (postSync.UniqueKeys.TryGetValue(table, out var uniques))
        {
            foreach (var unique in uniques)
            {
                yield return unique;
            }
        }
    }
}
