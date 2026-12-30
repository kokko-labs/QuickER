using System.Collections.Generic;
using System.Linq;
using QuickER.Model;

namespace QuickER.Provider.Sync.State;

/// <summary>足す外部キーの両端が、同期後の状態で DB に受け入れられるかの材料</summary>
/// <remarks>
/// 初めの選択（<see cref="Selection.SelectionHolds"/>）・必ず断られる変更の判定（<see cref="Assessment.RefusedChanges"/>）・確かでない型の組の
/// 名指し（<see cref="Assessment.AssessmentRules"/>）が共有する。写すと、初めから選ばない追加と、選ぶと断られると知らせる追加の答えが割れる。
/// </remarks>
internal static class ForeignKeyAdditions
{
    /// <summary>列の組ごとの、同期後の両端の型と、足す文の答え</summary>
    /// <param name="childTable">子表</param>
    /// <param name="parentTable">親表</param>
    /// <param name="pairs">足す外部キーの列の組</param>
    /// <param name="child">図の子表</param>
    /// <param name="parent">図の親表</param>
    /// <param name="postSync">同期後の事実</param>
    /// <param name="live">DB の今の図</param>
    /// <param name="capabilities">方言の宣言</param>
    /// <remarks>
    /// 両端とも型がこの同期で変わらず、DB に同じ組の外部キーが在る組は返さない（DB はその型の組を受け入れている）。DB に無い列は図の型で比べる。
    /// </remarks>
    public static IEnumerable<ForeignKeyAdditionPair> TypedPairs(
        string childTable,
        string parentTable,
        IReadOnlyList<ForeignKeyColumnNamePair> pairs,
        Entity child,
        Entity parent,
        PostSyncSchema postSync,
        LiveSchema live,
        SyncDialectCapabilities capabilities
    )
    {
        foreach (var pair in pairs)
        {
            var childColumn = PostSyncType(child, childTable, pair.ChildColumn);
            var parentColumn = PostSyncType(parent, parentTable, pair.ParentColumn);

            if (
                !childColumn.Decided
                && !parentColumn.Decided
                && live.ForeignKeyPairs.Contains(
                    PlanIdentity.ForeignKeyPairKey(
                        childTable,
                        pair.ChildColumn,
                        parentTable,
                        pair.ParentColumn
                    )
                )
            )
            {
                continue;
            }

            yield return new ForeignKeyAdditionPair(
                new SelectionHoldColumn(childTable, pair.ChildColumn, childColumn.Type),
                new SelectionHoldColumn(parentTable, pair.ParentColumn, parentColumn.Type),
                capabilities.ForeignKeyAdditionVerdictOf(childColumn.Type, parentColumn.Type)
            );
        }

        (string Type, bool Decided) PostSyncType(Entity diagram, string table, string column) =>
            ForeignKeyAdditions.PostSyncType(diagram, table, column, postSync, live);
    }

    /// <summary>SET NULL の外部キーの、同期後に NULL を持てない子の列（作れる方言と、SET NULL でない外部キーでは空）</summary>
    /// <param name="childTable">子表</param>
    /// <param name="pairs">足す外部キーの列の組</param>
    /// <param name="child">図の子表</param>
    /// <param name="relationship">足す外部キーのリレーション</param>
    /// <param name="postSync">同期後の事実</param>
    /// <param name="live">DB の今の図</param>
    /// <param name="capabilities">方言の宣言</param>
    public static IReadOnlyList<SelectionHoldColumn> NotNullSetNullColumns(
        string childTable,
        IReadOnlyList<ForeignKeyColumnNamePair> pairs,
        Entity child,
        Relationship? relationship,
        PostSyncSchema postSync,
        LiveSchema live,
        SyncDialectCapabilities capabilities
    ) =>
        !capabilities.SetNullRequiresNullableChildColumn
        || relationship is null
        || !PlanFacts.UsesSetNull(relationship, capabilities)
            ? []
            :
            [
                .. ForeignKeyColumnPairResolver
                    .ChildColumns(pairs)
                    .Where(column => !postSync.AllowsNull(child, childTable, column))
                    .Select(column => new SelectionHoldColumn(
                        childTable,
                        column,
                        PostSyncType(child, childTable, column, postSync, live).Type
                    )),
            ];

    /// <summary>列の同期後の型と、その型がこの同期で決まるか（DB に無い列は図の型＝決まる）</summary>
    private static (string Type, bool Decided) PostSyncType(
        Entity diagram,
        string table,
        string column,
        PostSyncSchema postSync,
        LiveSchema live
    )
    {
        if (
            postSync.TypeDecidingColumns.TryGetValue(
                PlanIdentity.ColumnKey(table, column),
                out var decided
            )
        )
        {
            return (decided, true);
        }

        return
            live.Tables.TryGet(table, out var liveTable)
            && liveTable.Columns.FirstOrDefault(c => SchemaNames.AreSame(c.Name, column))
                is { } liveColumn
            ? (liveColumn.DataType, false)
            : (PlanFacts.ColumnTypeOf(diagram, column), true);
    }
}

/// <summary>足す外部キーの列の組 1 つ</summary>
/// <param name="Child">子の列と同期後の型</param>
/// <param name="Parent">親の列と同期後の型</param>
/// <param name="Verdict">足す文の答え</param>
internal sealed record ForeignKeyAdditionPair(
    SelectionHoldColumn Child,
    SelectionHoldColumn Parent,
    ForeignKeyAdditionVerdict Verdict
);
