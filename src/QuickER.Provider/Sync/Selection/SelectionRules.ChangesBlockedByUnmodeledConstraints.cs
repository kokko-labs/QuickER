using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.Assessment;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Selection;

internal static partial class SelectionRules
{
    /// <summary>
    /// 図に入らない DB の制約（取込の事実 <see cref="SyncPlanContext.UnmodeledConstraints"/>＝Oracle の無効化された制約と、ほかのスキーマ・
    /// ほかのデータベースの表の外部キー）のために DB が断る項目を計画から外し、
    /// <see cref="SyncPlanWarningKind.BlockedByUnmodeledConstraint"/> で名指しする
    /// </summary>
    /// <param name="state">選択済みの項目（作り直しは展開前）</param>
    /// <param name="context">文脈（取込の事実・DB の今の図・方言の宣言）</param>
    /// <returns>取り下げ（項目の並びの順。項目ごとに 1 件で、断らせる制約を全部並べる）</returns>
    /// <remarks>
    /// <para>断られるのは次の項目：</para>
    /// <list type="bullet">
    /// <item>
    /// 図に無い外部キーを支えるキーを外す項目（主キーの変更・一意制約の削除と作り直し・主キーが置き換える一意制約・構成列の削除）。
    /// 支えるかは <see cref="ForeignKeySupportAfterKeyDrop"/> の宣言で決める（<see cref="SupportsUnmodeledForeignKey"/>）。
    /// </item>
    /// <item>図に無い外部キーが参照する表の削除（自分の表を参照するだけの外部キーは、表と一緒に消えるので断らない）。</item>
    /// <item>図に無い外部キーが参照する列の削除と、2 列以上の図に無い制約の構成列の削除（1 列の制約は列と一緒に消える）。</item>
    /// <item>
    /// 外部キーを張ったまま列の型を変えられない方言（<see cref="SyncDialectCapabilities.AlterColumnRequiresForeignKeyRebuild"/>）の、
    /// 図に無い外部キーが参照する列の型の変更。
    /// </item>
    /// <item>図に無い主キー・一意制約と同じ列の並びの、主キー・一意制約の追加（選んだ主キーの変更は、無効化された主キーを先に外す）。</item>
    /// <item>同じ定義の外部キーを 2 本持てない方言の、図に無い外部キーと同じ定義の外部キーの追加。</item>
    /// </list>
    /// <para>
    /// 両端の表を一緒に消すときも、参照される表の削除だけを外す。表を消す順は図に無い外部キーを知らないため。子の表が消えた後の次の同期で消せる。
    /// </para>
    /// <para>
    /// 残余：カタログに見えない外部キー（子の表への権限が無い）と、取込の範囲の外の子の列との型の食い違いは数えない（DB が断る）。
    /// </para>
    /// </remarks>
    private static IReadOnlyList<Withdrawal> ExcludeChangesBlockedByUnmodeledConstraints(
        SelectionState state,
        SelectionContext context
    )
    {
        if (
            context.LiveSchema is null
            || context.PlanContext?.UnmodeledConstraints is not { Count: > 0 } hidden
        )
        {
            return [];
        }

        var withdrawals = new List<Withdrawal>();

        foreach (var item in state.Items)
        {
            var table = SchemaNames.ToStoredForm(item.TableName);
            (string Subject, IEnumerable<UnmodeledConstraint> Blockers) change = item.Kind switch
            {
                SchemaDiffKind.AlterPrimaryKey => (
                    "PRIMARY KEY",
                    BlockersOfPrimaryKeyChange(item, table, hidden, state, context)
                ),
                SchemaDiffKind.AddUniqueConstraint
                or SchemaDiffKind.AlterUniqueConstraint
                or SchemaDiffKind.DropUniqueConstraint => (
                    UniqueSubject(item, table, context),
                    BlockersOfUniqueConstraintChange(item, table, hidden, state, context)
                ),
                SchemaDiffKind.DropColumn => (
                    item.ColumnName ?? string.Empty,
                    BlockersOfColumnDrop(item, table, hidden, state, context)
                ),
                SchemaDiffKind.AlterColumn => (
                    item.ColumnName ?? string.Empty,
                    BlockersOfColumnTypeChange(item, table, hidden, state, context)
                ),
                SchemaDiffKind.DropTable => (
                    "TABLE",
                    hidden.Where(c => c.References(table) && !c.IsOn(table))
                ),
                SchemaDiffKind.AddForeignKey or SchemaDiffKind.AlterForeignKey => (
                    PlanIdentity.SelectedForeignKeyName(
                        item,
                        context.Capabilities.IdentifierLengthLimit
                    ),
                    BlockersOfForeignKeyAddition(item, table, hidden, context)
                ),
                _ => (string.Empty, []),
            };
            var detail = string.Join(
                ", ",
                change.Blockers.Select(c => c.DisplayName).Distinct(StringComparer.Ordinal)
            );

            if (detail.Length > 0)
            {
                withdrawals.Add(
                    new Withdrawal(
                        item,
                        [
                            new SyncPlanWarning(
                                SyncPlanWarningKind.BlockedByUnmodeledConstraint,
                                table,
                                $"{change.Subject} ({detail})"
                            ),
                        ]
                    )
                );
            }
        }

        return withdrawals;
    }

    /// <summary>主キーの変更を断らせる制約（外す主キーと、主キーが置き換える一意制約を支えにする外部キー・新しい主キーと同じ列の一意制約）</summary>
    private static IEnumerable<UnmodeledConstraint> BlockersOfPrimaryKeyChange(
        SchemaDiffItem item,
        string table,
        IReadOnlyList<UnmodeledConstraint> hidden,
        SelectionState state,
        SelectionContext context
    )
    {
        var dropped = new List<IReadOnlyList<string>>();

        if (context.LiveSchema!.Tables.TryGet(table, out var live))
        {
            dropped.Add([.. live.GetPrimaryKeyColumnsInOrder().Select(c => c.Name)]);

            if (
                PostSyncDifferenceItems.ReplacesUniqueConstraintsWithPrimaryKey(
                    context.Capabilities
                )
            )
            {
                dropped.AddRange(
                    LiveUniqueKeys(live)
                        .Where(key =>
                            PostSyncDifferenceItems.IsReplacedByPrimaryKey(
                                state.ExpandedPostSync,
                                table,
                                key.ColumnNames
                            )
                        )
                        .Select(key => key.ColumnNames)
                );
            }
        }

        // 主キーの変更は、無効化された主キーも外す
        dropped.AddRange(
            hidden
                .Where(c => c.Kind == ConstraintNameKind.PrimaryKey && c.IsOn(table))
                .Select(c => c.Columns)
        );

        return BlockersOfKeyDrops(dropped, table, hidden, state, context)
            .Concat(
                SameColumnKeys(
                    [.. (item.Entity?.GetPrimaryKeyColumnsInOrder() ?? []).Select(c => c.Name)],
                    table,
                    hidden,
                    state
                )
            );
    }

    /// <summary>一意制約の追加・作り直し・削除を断らせる制約（外す側を支えにする外部キーと、作る側と同じ列の主キー・一意制約）</summary>
    private static IEnumerable<UnmodeledConstraint> BlockersOfUniqueConstraintChange(
        SchemaDiffItem item,
        string table,
        IReadOnlyList<UnmodeledConstraint> hidden,
        SelectionState state,
        SelectionContext context
    )
    {
        var dropped = item.Kind switch
        {
            SchemaDiffKind.DropUniqueConstraint => item.UniqueConstraintColumns,
            SchemaDiffKind.AlterUniqueConstraint =>
                item.ReplacedUniqueConstraint?.UniqueConstraintColumns ?? [],
            _ => [],
        };
        var blockers = BlockersOfKeyDrops([dropped], table, hidden, state, context);

        return item.Kind == SchemaDiffKind.DropUniqueConstraint
            ? blockers
            : blockers.Concat(SameColumnKeys(item.UniqueConstraintColumns, table, hidden, state));
    }

    /// <summary>
    /// 列の削除を断らせる制約（その列を参照する外部キー・その列を含むキーを支えにする外部キー・その列を含む 2 列以上の自分の表の制約）
    /// </summary>
    private static IEnumerable<UnmodeledConstraint> BlockersOfColumnDrop(
        SchemaDiffItem item,
        string table,
        IReadOnlyList<UnmodeledConstraint> hidden,
        SelectionState state,
        SelectionContext context
    )
    {
        var keys = context.LiveSchema!.Tables.TryGet(table, out var live)
            ? LiveUniqueKeys(live)
                .Select(key => key.ColumnNames)
                .Where(columns => Contains(columns, item.ColumnName))
            : [];

        return hidden
            .Where(c =>
                (c.References(table) && Contains(c.ReferencedColumns, item.ColumnName))
                || (c.IsOn(table) && c.Columns.Count > 1 && Contains(c.Columns, item.ColumnName))
            )
            .Concat(BlockersOfKeyDrops([.. keys], table, hidden, state, context));
    }

    /// <summary>列の型の変更を断らせる外部キー（外部キーを張ったまま DB が受ける変更は断られない）</summary>
    private static IEnumerable<UnmodeledConstraint> BlockersOfColumnTypeChange(
        SchemaDiffItem item,
        string table,
        IReadOnlyList<UnmodeledConstraint> hidden,
        SelectionState state,
        SelectionContext context
    )
    {
        var capabilities = context.Capabilities;

        if (
            !capabilities.AlterColumnRequiresForeignKeyRebuild
            || !state.PostSync.TypeDecidingColumns.TryGetValue(
                ColumnId.Of(table, item.ColumnName ?? string.Empty),
                out var newType
            )
            || !context.LiveSchema!.Tables.TryGet(table, out var live)
            || live.Columns.FirstOrDefault(c => SchemaNames.AreSame(c.Name, item.ColumnName))
                is not { } column
            || capabilities.WidensForeignKeyColumnInPlace(
                column.DataType,
                newType,
                context
                    .PlanContext!.ColumnByteLengths.FirstOrDefault(b =>
                        SchemaNames.AreSame(b.TableName, table)
                        && SchemaNames.AreSame(b.ColumnName, column.Name)
                    )
                    ?.OctetLength
            )
        )
        {
            return [];
        }

        return hidden.Where(c =>
            c.References(table) && Contains(c.ReferencedColumns, item.ColumnName)
        );
    }

    /// <summary>外部キーの追加・作り直しを断らせる、同じ定義の外部キー（同じ定義の外部キーを 2 本持てない方言だけ）</summary>
    private static IEnumerable<UnmodeledConstraint> BlockersOfForeignKeyAddition(
        SchemaDiffItem item,
        string table,
        IReadOnlyList<UnmodeledConstraint> hidden,
        SelectionContext context
    )
    {
        if (
            context.Capabilities.AllowsDuplicateForeignKeyDefinitions
            || item.ParentEntity is not { } parent
        )
        {
            return [];
        }

        var parentTable = SchemaDiffService.NormalizeTable(parent);
        var pairs = PlanIdentity.ForeignKeyPairSet(item.ForeignKeyColumnPairs);

        return hidden.Where(c =>
            c.IsOn(table)
            && c.References(parentTable)
            && PlanIdentity.ForeignKeyPairSet([
                .. c.Columns.Zip(
                    c.ReferencedColumns,
                    (child, referenced) => new ForeignKeyColumnNamePair(referenced, child)
                ),
            ]) == pairs
        );
    }

    /// <summary>キーを外す文を断らせる外部キー（外すキーのどれかを支えにし、同期が外さないキーで支え直せないもの）</summary>
    /// <param name="dropped">外すキーの列の並び（空の並びは、外すキーが無い）</param>
    private static IEnumerable<UnmodeledConstraint> BlockersOfKeyDrops(
        IReadOnlyList<IReadOnlyList<string>> dropped,
        string table,
        IReadOnlyList<UnmodeledConstraint> hidden,
        SelectionState state,
        SelectionContext context
    ) =>
        hidden.Where(c =>
            c.References(table)
            && dropped.Any(key =>
                key.Count > 0
                && SupportsUnmodeledForeignKey(key, c.ReferencedColumns, false, context)
            )
            && !KeysLeftInPlace(table, state, context)
                .Any(key => SupportsUnmodeledForeignKey(key, c.ReferencedColumns, true, context))
        );

    /// <summary>キーが、図に無い外部キーの支えになるか</summary>
    /// <remarks>
    /// 結び付いたキー 1 つの方言では、取込が参照先のキーの列の並びを持ち帰るので、並びまで同じキーが結び付いたキー（同じ列の並びのキーを
    /// 2 つ持てない）。ほかのキーは支え直さない。索引が支える方言の区分は、残す外部キーの判定
    /// （<see cref="Refusals.SupportsAfterKeyDrop"/>）と同じ。
    /// </remarks>
    private static bool SupportsUnmodeledForeignKey(
        IReadOnlyList<string> key,
        IReadOnlyList<string> referenced,
        bool remaining,
        SelectionContext context
    )
    {
        // キーを 1 つずつ外す文を持たない方言（宣言が null）は、図に無い制約の事実を持ち帰らない
        if (context.Capabilities.ForeignKeySupportAfterKeyDrop is not { } support)
        {
            return false;
        }

        return support == ForeignKeySupportAfterKeyDrop.BoundKey
            ? !remaining && UniqueConstraintNaming.IsSameColumnList(key, referenced)
            : Refusals.SupportsAfterKeyDrop(support, key, referenced, remaining);
    }

    /// <summary>この表の DB の主キー・一意制約のうち、選んだ項目が外さないものの列の並び（作り直すキーは、いったん外れるので数えない）</summary>
    private static IEnumerable<IReadOnlyList<string>> KeysLeftInPlace(
        string table,
        SelectionState state,
        SelectionContext context
    )
    {
        if (!context.LiveSchema!.Tables.TryGet(table, out var live))
        {
            yield break;
        }

        var postSync = state.ExpandedPostSync;
        var primaryKey = live.GetPrimaryKeyColumnsInOrder().Select(c => c.Name).ToList();

        if (primaryKey.Count > 0 && !postSync.PrimaryKeyChanges.ContainsKey(table))
        {
            yield return primaryKey;
        }

        foreach (var (name, columns) in LiveUniqueKeys(live))
        {
            if (
                !postSync.Dropped.TouchesColumns(table, columns)
                && !postSync.DroppedUniqueConstraints.Contains(
                    PlanIdentity.UniqueConstraintKey(table, name, columns)
                )
            )
            {
                yield return columns;
            }
        }
    }

    /// <summary>足すキーと列の並びが同じ、図に無い主キー・一意制約（選んだ主キーの変更が先に外す主キーは数えない）</summary>
    private static IEnumerable<UnmodeledConstraint> SameColumnKeys(
        IReadOnlyList<string> added,
        string table,
        IReadOnlyList<UnmodeledConstraint> hidden,
        SelectionState state
    ) =>
        hidden.Where(c =>
            c.Kind != ConstraintNameKind.ForeignKey
            && c.IsOn(table)
            && UniqueConstraintNaming.IsSameColumnList(c.Columns, added)
            && !(
                c.Kind == ConstraintNameKind.PrimaryKey
                && state.ExpandedPostSync.PrimaryKeyChanges.ContainsKey(table)
            )
        );

    /// <summary>DB の表の一意制約の名前と列の並び（列を解決できないものは除く）</summary>
    private static IEnumerable<(string? Name, IReadOnlyList<string> ColumnNames)> LiveUniqueKeys(
        Entity live
    )
    {
        foreach (var constraint in live.UniqueConstraints)
        {
            if (UniqueConstraintNaming.TryResolveColumnNames(live, constraint, out var columns))
            {
                yield return (constraint.Name, columns);
            }
        }
    }

    /// <summary>一意制約の項目の名指しの対象（外す側があれば、DB にあるその実効名）</summary>
    private static string UniqueSubject(SchemaDiffItem item, string table, SelectionContext context)
    {
        var named = item.ReplacedUniqueConstraint ?? item;

        return UniqueConstraintNaming.Resolve(
            named.UniqueConstraintName,
            table,
            named.UniqueConstraintColumns,
            context.Capabilities.IdentifierLengthLimit
        );
    }

    private static bool Contains(IEnumerable<string> columns, string? column) =>
        columns.Any(c => SchemaNames.AreSame(c, column));
}
