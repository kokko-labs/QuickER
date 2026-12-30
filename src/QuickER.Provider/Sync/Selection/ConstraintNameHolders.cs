using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.Scheduling;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Selection;

/// <summary>差分の項目が作る制約の名前と、その名前を持つ、図に入らない DB の制約</summary>
/// <remarks>
/// 初めの選択（<see cref="SelectionHolds"/>）が、選んでいる項目の並び（<see cref="SelectionState"/>）の下で読む。同期後も残る一意制約・外部キーの
/// 名前は <see cref="RemainingLiveConstraints"/> が答える。
/// </remarks>
internal static class ConstraintNameHolders
{
    /// <summary>図に入らない制約のうち、足す制約を作る文を流す時点で残り、名前が重なるもの</summary>
    public static IEnumerable<ConstraintNameUse> UnmodeledHolders(
        SchemaDiffItem item,
        ConstraintNameUse added,
        SelectionState state,
        SelectionContext context
    ) =>
        context.PlanContext!.UnmodeledConstraintNames.Where(held =>
            context.Capabilities.ConstraintNamesCollide(added, held)
            && !state.ExpandedPostSync.Dropped.Tables.Contains(SchemaNames.ToStoredForm(held.Table))
            && !(
                item.Kind != SchemaDiffKind.AddTable
                && IsFreedBySelectedPrimaryKeyChange(held, state)
            )
        );

    /// <summary>項目が作る制約の名前（作る文が付ける実効名。制約を作らない項目は空）</summary>
    public static IEnumerable<ConstraintNameUse> CreatedConstraints(
        SchemaDiffItem item,
        string table,
        SelectionState state,
        SelectionContext context
    )
    {
        var capabilities = context.Capabilities;
        var limit = capabilities.IdentifierLengthLimit;

        if (CreatesPrimaryKey(item))
        {
            yield return CreatedPrimaryKey(table, context);
        }

        switch (item.Kind)
        {
            case SchemaDiffKind.AddTable when item.Entity is not null:
                foreach (
                    var name in PlanFacts.CreatedUniqueConstraintNames(
                        item.Entity!,
                        item.UniqueConstraintNames,
                        capabilities
                    )
                )
                {
                    yield return new ConstraintNameUse(
                        name,
                        table,
                        ConstraintNameKind.UniqueConstraint
                    );
                }

                break;

            case SchemaDiffKind.AddUniqueConstraint
            or SchemaDiffKind.AlterUniqueConstraint:
                yield return new ConstraintNameUse(
                    UniqueConstraintNaming.Resolve(
                        item.UniqueConstraintName,
                        table,
                        item.UniqueConstraintColumns,
                        limit
                    ),
                    table,
                    ConstraintNameKind.UniqueConstraint
                );
                break;

            case SchemaDiffKind.AddForeignKey
            or SchemaDiffKind.AlterForeignKey:
                yield return new ConstraintNameUse(
                    PlanIdentity.SelectedForeignKeyName(item, limit),
                    table,
                    ConstraintNameKind.ForeignKey
                )
                {
                    UsesExistingIndex = UsesExistingIndex(item, table, state, context),
                };
                break;
        }
    }

    /// <summary>
    /// 足す外部キーの子の列（文に書く並び）を、同期後の表の主キーか一意制約が先頭に持つか（外部キーの名前の索引を作る方言＝MySQL だけが読む。
    /// ほかの方言と、分からないときは偽）
    /// </summary>
    /// <remarks>
    /// 主キー・一意制約は外部キーより前の段で付くので、外部キーを付ける時点にある。ほかの外部キーの索引は数えない。
    /// 列が同じなら DB が後の外部キーの名前の索引へ置き換えるので、実際に重なる。列がより多い外部キーが先にあれば重ならないが、付ける順に
    /// 依るので重なるとみなす（初めから選ばないだけで、利用者は選べる）。
    /// </remarks>
    private static bool UsesExistingIndex(
        SchemaDiffItem item,
        string table,
        SelectionState state,
        SelectionContext context
    )
    {
        if (
            context.Capabilities.ConstraintNameScope
                != ConstraintNameScope.ForeignKeysInSchemaAnyInTable
            || context.LiveSchema is null
            || item.ParentEntity is not { } parent
        )
        {
            return false;
        }

        var postSync = state.ExpandedPostSync;
        var pairs = context.Capabilities.ReferencedKeyRequiresSameColumnOrder
            ? ForeignKeyPairOrder.ArrangePairs(
                item.ForeignKeyColumnPairs,
                parent.TableName,
                parent,
                postSync,
                context.LiveSchema
            )
            : item.ForeignKeyColumnPairs;
        var columns = ForeignKeyColumnPairResolver.ChildColumns(pairs).ToList();

        return columns.Count > 0
            && ForeignKeyPairOrder
                .PostSyncKeys(table, postSync.PrimaryKeyOf(table) ?? [], postSync)
                .Any(key =>
                    UniqueConstraintNaming.LeadsWith(key, columns)
                    && !postSync.Dropped.TouchesColumns(table, key)
                );
    }

    /// <summary>選んだ主キーの変更が外す主キーか（無効化された主キーを含む）</summary>
    /// <remarks>
    /// 主キーの変更の項目は DB に在る表にだけ出る。主キーの変更は、DB の図の表が主キーの列を持つかに依らず主キーを外す文を先に流し、その文は
    /// DB から引いた主キーを状態を見ずに外す。
    /// </remarks>
    private static bool IsFreedBySelectedPrimaryKeyChange(
        ConstraintNameUse held,
        SelectionState state
    ) =>
        held.Kind == ConstraintNameKind.PrimaryKey
        && state.Items.Any(i =>
            i.Kind == SchemaDiffKind.AlterPrimaryKey && SchemaNames.AreSame(i.TableName, held.Table)
        );

    /// <summary>項目が作る主キーの名前が、足す制約の名前と重なるか</summary>
    public static bool CreatesPrimaryKeyNamed(
        SchemaDiffItem item,
        ConstraintNameUse added,
        SelectionContext context
    ) =>
        CreatesPrimaryKey(item)
        && context.Capabilities.ConstraintNamesCollide(
            added,
            CreatedPrimaryKey(SchemaNames.ToStoredForm(item.TableName), context)
        );

    /// <summary>項目が作る主キー（名前は <see cref="PostSyncPrimaryKeyNames.OfLiveTable"/>。足す表は DB に無いので既定名になる）</summary>
    private static ConstraintNameUse CreatedPrimaryKey(string table, SelectionContext context) =>
        new(
            PostSyncPrimaryKeyNames.OfLiveTable(
                table,
                context.LiveSchema,
                context.Capabilities.IdentifierLengthLimit
            ),
            table,
            ConstraintNameKind.PrimaryKey
        );

    /// <summary>
    /// 項目が主キーを作るか（主キーの列を持つ表の追加か、新しい主キーの列を持つ主キーの変更）
    /// </summary>
    private static bool CreatesPrimaryKey(SchemaDiffItem item) =>
        item.Kind is SchemaDiffKind.AddTable or SchemaDiffKind.AlterPrimaryKey
        && PlanFacts.HasNewPrimaryKeyColumns(item);
}
