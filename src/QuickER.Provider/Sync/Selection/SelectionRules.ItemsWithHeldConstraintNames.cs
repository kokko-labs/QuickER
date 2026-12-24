using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider.Sync.Scheduling;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Selection;

internal static partial class SelectionRules
{
    /// <summary>
    /// 制約を作る項目（表の追加・新しい主キーの列を持つ主キーの変更・一意制約と外部キーの追加と作り直し・主キーを既定名で付け直させる主キーの
    /// 列の変更）のうち、作る制約の名前が、その文を
    /// 流す時点の DB の制約と方言の名前の範囲で重なるものを計画から外し、<see cref="SyncPlanWarningKind.ConstraintNameHeldInDatabase"/> で
    /// 名指しする
    /// </summary>
    /// <remarks>
    /// <para>
    /// 相手は、図に入らない制約（<see cref="SyncPlanContext.UnmodeledConstraintNames"/>＝主キーの実際の名前・取込が図へ入れなかった外部キー・
    /// 無効化された制約）と、既定の主キー名に対しては同期の後も残る一意制約・外部キー（<see cref="RemainingLiveConstraints"/>）。足す一意制約・
    /// 外部キーと残る一意制約・外部キーの重なりは、削除を選べば足せるので、<see cref="ExcludeTablesWithCollidingConstraintNames"/> と
    /// <see cref="ExcludeItemsRequiringUnselected"/> が外す（ここでは数えない）。重なるかは
    /// <see cref="SyncDialectCapabilities.ConstraintNamesCollide"/> だけが決める。
    /// </para>
    /// <para>
    /// 選んだ削除で消える表の制約は数えない（表の削除は、制約を作るどの文よりも前に流れる）。選んだ主キーの変更が外す主キーは、表の追加にだけ
    /// 数える（主キーを外す文は、表の追加より後で、主キー・一意制約・外部キーを付ける文より前に流れる）。DB の図の表が主キーの列を持たない
    /// 主キー（Oracle の無効化された主キー）は、主キーの変更が外さないので数える。
    /// </para>
    /// <para>
    /// 列の変更でキーの制約の外し直しを要する方言（SQL Server）は、主キーの列を変えるときに主キーを外して既定名で付け直す。別名の主キーは名前が
    /// 変わるので、既定名をほかの制約が持っていれば DB が断る。主キーの変更も選んだ表は、その変更が名前を作る。
    /// </para>
    /// <para>
    /// 計画が作る制約どうしの規則（<see cref="ExcludeItemsWithCollidingConstraintNames"/>）より前に置く：DB が必ず断る項目を先に外し、残した
    /// もう一方が DB で断られる選び方をさせない。選んだ項目が減るほど相手は増えるだけ（消える表・外す主キー・外す制約が減る）なので、先回りの
    /// 規則の表（<see cref="MonotoneRounds"/>）にも入る。
    /// </para>
    /// <para>
    /// Detail は「重なる制約名 (DB でその名前の制約を持つ表, …)」を並べたもの。表の追加の名指しの種類は、周が止まった後に
    /// <see cref="SettleHeldConstraintNameWarnings"/> が決め直す。
    /// </para>
    /// <para>
    /// 残余：取り込まない表の制約・索引・CHECK 制約・既定値の制約の名前は数えない（DB が断る）。同じ計画が作る制約どうしの重なりは、次の規則
    /// （<see cref="ExcludeItemsWithCollidingConstraintNames"/>）が見る。
    /// </para>
    /// </remarks>
    private static IReadOnlyList<Withdrawal> ExcludeItemsWithHeldConstraintNames(
        SelectionState state,
        SelectionContext context
    )
    {
        if (!HasHeldConstraintNames(context))
        {
            return [];
        }

        var withdrawals = new List<Withdrawal>();

        foreach (var item in state.Items)
        {
            var collisions = HeldNameCollisions(item, state, context);

            if (collisions.Count > 0)
            {
                withdrawals.Add(
                    new Withdrawal(
                        item,
                        [
                            HeldNameWarning(
                                SyncPlanWarningKind.ConstraintNameHeldInDatabase,
                                item,
                                collisions
                            ),
                        ]
                    )
                );
            }
        }

        return withdrawals;
    }

    /// <summary>
    /// 表の追加を外した名指し（<see cref="SyncPlanWarningKind.ConstraintNameHeldInDatabase"/>）を、周が止まった並びで決め直す。相手がどれも、
    /// 残った主キーの変更が外して名前を空ける主キーなら <see cref="SyncPlanWarningKind.ConstraintNameFreedByThisSync"/> に置き換える
    /// </summary>
    /// <param name="withdrawals">周が当てた取り下げ</param>
    /// <param name="settled">周が止まったときの状態</param>
    /// <param name="context">除外の周で変わらない文脈</param>
    /// <param name="warnings">周が積んだ名指し（置き換える）</param>
    /// <remarks>
    /// 主キーの変更は、表の追加を外した後の規則に外されることがある。周の中で種類を決めると、「反映の後に名前が空く」という名指しが
    /// 最後の計画と食い違う。残った主キーの変更が同じ名前を付け直すとき（既定名の主キーの列を替えるとき）は、名前が空かない。
    /// </remarks>
    internal static void SettleHeldConstraintNameWarnings(
        IReadOnlyList<Withdrawal> withdrawals,
        SelectionState settled,
        SelectionContext context,
        List<SyncPlanWarning> warnings
    )
    {
        foreach (var withdrawal in withdrawals.Where(w => w.Item.Kind == SchemaDiffKind.AddTable))
        {
            var held = withdrawal.Warnings.FirstOrDefault(w =>
                w.Kind == SyncPlanWarningKind.ConstraintNameHeldInDatabase
            );

            if (held is null)
            {
                continue;
            }

            var collisions = HeldNameCollisions(withdrawal.Item, settled, context);
            var freed = collisions.All(c =>
                c.Holders.All(h => IsFreedBySelectedPrimaryKeyChange(h, settled, context))
                && !settled.Items.Any(i => CreatesDefaultPrimaryKeyNamed(i, c.Added, context))
            );

            warnings[warnings.IndexOf(held)] = HeldNameWarning(
                freed
                    ? SyncPlanWarningKind.ConstraintNameFreedByThisSync
                    : SyncPlanWarningKind.ConstraintNameHeldInDatabase,
                withdrawal.Item,
                collisions
            );
        }
    }

    /// <summary>DB にある制約の名前と比べる入力があるか（名前の範囲を持つ方言で、DB の図がある）</summary>
    private static bool HasHeldConstraintNames(SelectionContext context) =>
        context.LiveSchema is not null
        && context.PlanContext is not null
        && context.Capabilities.ConstraintNameScope != ConstraintNameScope.None;

    /// <summary>項目が作る制約のうち、その文を流す時点の DB の制約と名前が重なるものと、その名前を持つ制約</summary>
    private static List<HeldNameCollision> HeldNameCollisions(
        SchemaDiffItem item,
        SelectionState state,
        SelectionContext context
    )
    {
        var capabilities = context.Capabilities;
        var table = SchemaNames.ToStoredForm(item.TableName);
        var collisions = new List<HeldNameCollision>();

        foreach (var added in CreatedConstraints(item, table, state, context))
        {
            var holders = context
                .PlanContext!.UnmodeledConstraintNames.Where(held =>
                    capabilities.ConstraintNamesCollide(added, held)
                    && !state.ExpandedPostSync.Dropped.Tables.Contains(
                        SchemaNames.ToStoredForm(held.Table)
                    )
                    && !(
                        // 主キーを付け直す列の変更は、自分の表の主キーを先に外す
                        item.Kind == SchemaDiffKind.AlterColumn
                        && held.Kind == ConstraintNameKind.PrimaryKey
                        && SchemaNames.AreSame(held.Table, table)
                    )
                    && !(
                        item.Kind != SchemaDiffKind.AddTable
                        && IsFreedBySelectedPrimaryKeyChange(held, state, context)
                    )
                )
                .ToList();

            if (added.Kind == ConstraintNameKind.PrimaryKey)
            {
                holders.AddRange(state.RemainingConstraints.Colliding(added, capabilities));
            }

            if (holders.Count > 0)
            {
                collisions.Add(new HeldNameCollision(added, holders));
            }
        }

        return collisions;
    }

    /// <summary>項目が作る制約の名前（作る文が付ける実効名。制約を作らない項目は空）</summary>
    private static IEnumerable<ConstraintNameUse> CreatedConstraints(
        SchemaDiffItem item,
        string table,
        SelectionState state,
        SelectionContext context
    )
    {
        var capabilities = context.Capabilities;
        var limit = capabilities.IdentifierLengthLimit;

        if (CreatesPrimaryKey(item) || ReaddsPrimaryKey(item, state, context))
        {
            yield return new ConstraintNameUse(
                ConstraintNames.PrimaryKey(table, limit),
                table,
                ConstraintNameKind.PrimaryKey
            );
        }

        switch (item.Kind)
        {
            case SchemaDiffKind.AddTable when item.Entity is not null:
                foreach (var name in CreatedUniqueConstraintNames(item, capabilities))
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
    /// 依るので重なるとみなす（保守側（除外））。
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

    /// <summary>
    /// 計画が主キーを外して既定名で付け直す列の変更か（列の変更でキーの制約の外し直しを要する方言で、DB の主キーの列を変え、その表の主キーの
    /// 変更を選んでいない）
    /// </summary>
    /// <remarks>
    /// 付け直しの文は <see cref="Scheduling.Readds.PrimaryKeys"/> が作る（外す主キーは
    /// <c>RebuildDeclarations.RequirePrimaryKeysOffAlteredColumns</c> が同じ宣言で決める）。
    /// </remarks>
    private static bool ReaddsPrimaryKey(
        SchemaDiffItem item,
        SelectionState state,
        SelectionContext context
    ) =>
        item.Kind == SchemaDiffKind.AlterColumn
        && context.Capabilities.AlterColumnRequiresKeyConstraintRebuild
        && context.LiveSchema is { } schema
        && schema.Tables.TryGet(item.TableName, out var live)
        && live.Columns.Any(c => c.IsPrimaryKey && SchemaNames.AreSame(c.Name, item.ColumnName))
        && !state.Items.Any(i =>
            i.Kind == SchemaDiffKind.AlterPrimaryKey
            && SchemaNames.AreSame(i.TableName, item.TableName)
        );

    /// <summary>選んだ主キーの変更が外す主キーか（DB の図の表が主キーの列を持つ＝有効な主キーだけ）</summary>
    private static bool IsFreedBySelectedPrimaryKeyChange(
        ConstraintNameUse held,
        SelectionState state,
        SelectionContext context
    ) =>
        held.Kind == ConstraintNameKind.PrimaryKey
        && context.LiveSchema!.Tables.TryGet(held.Table, out var live)
        && live.Columns.Any(c => c.IsPrimaryKey)
        && state.Items.Any(i =>
            i.Kind == SchemaDiffKind.AlterPrimaryKey && SchemaNames.AreSame(i.TableName, held.Table)
        );

    /// <summary>項目が作る主キーの既定の名前が、足す制約の名前と重なるか</summary>
    private static bool CreatesDefaultPrimaryKeyNamed(
        SchemaDiffItem item,
        ConstraintNameUse added,
        SelectionContext context
    )
    {
        var table = SchemaNames.ToStoredForm(item.TableName);

        return CreatesPrimaryKey(item)
            && context.Capabilities.ConstraintNamesCollide(
                added,
                new ConstraintNameUse(
                    ConstraintNames.PrimaryKey(table, context.Capabilities.IdentifierLengthLimit),
                    table,
                    ConstraintNameKind.PrimaryKey
                )
            );
    }

    /// <summary>外した項目の名指し（Detail は「重なる制約名 (その名前の制約を持つ表, …)」を並べたもの）</summary>
    private static SyncPlanWarning HeldNameWarning(
        SyncPlanWarningKind kind,
        SchemaDiffItem item,
        IEnumerable<HeldNameCollision> collisions
    ) =>
        new(
            kind,
            SchemaNames.ToStoredForm(item.TableName),
            string.Join(
                ", ",
                collisions.Select(c =>
                    $"{c.Added.Name} ({string.Join(", ", c.Holders.Select(h => h.Table).Distinct(SchemaNames.Comparer).Select(SchemaNames.ToStoredForm))})"
                )
            )
        );

    /// <summary>足す制約 1 つと、DB でその名前を持つ制約</summary>
    private sealed record HeldNameCollision(
        ConstraintNameUse Added,
        IReadOnlyList<ConstraintNameUse> Holders
    );
}
