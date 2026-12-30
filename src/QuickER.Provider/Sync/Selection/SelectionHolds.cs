using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Selection;

/// <summary>
/// 追加を初めから選ばない理由の判定（<see cref="InitialSelection"/> の中身）
/// </summary>
/// <remarks>
/// <para>
/// 残る制約・同期後の型と NULL の可否は、計画の除外の規則と同じ状態（<see cref="SelectionState"/>）から読む。名前が重なるかは
/// <see cref="SyncDialectCapabilities.ConstraintNamesCollide"/>、型の組は <see cref="SyncDialectCapabilities.ForeignKeyAdditionVerdictOf"/> だけが決める。
/// </para>
/// <para>
/// 状態は選んでいる項目の並びから作り、判定する追加自身は入っていなくてよい。
/// </para>
/// </remarks>
internal sealed class SelectionHolds
{
    private readonly IReadOnlyList<SchemaDiffItem> _items;
    private readonly SelectionContext _context;

    /// <param name="items">差分の項目の全部</param>
    /// <param name="capabilities">対象方言の同期の宣言</param>
    /// <param name="planContext">計画の入力</param>
    public SelectionHolds(
        IReadOnlyList<SchemaDiffItem> items,
        SyncDialectCapabilities capabilities,
        SyncPlanContext planContext
    )
    {
        _items = items;
        _context = SelectionContext.ForInitialSelection(capabilities, planContext);
        _defaults = Selected();
    }

    /// <summary>作ったときに選ばれていた項目の状態（既定の選択）</summary>
    private readonly SelectionState _defaults;

    /// <summary>候補を 1 つずつ足した状態（同じ候補の組には 1 回だけ作る）</summary>
    private readonly Dictionary<string, SelectionState> _withCandidates = new(
        StringComparer.Ordinal
    );

    private Dictionary<SchemaDiffItem, int>? _positions;

    /// <summary>既定の選択のままなら追加が持つ理由（一緒に選べば無くなる変更つき。追加でない項目は空）</summary>
    public IReadOnlyList<SelectionHold> WithWaitedItems(SchemaDiffItem item) =>
        [.. Of(item, _defaults).Select(hold => hold with { WaitsFor = WaitedItems(item, hold) })];

    /// <summary>いま選んでいる項目の並びでは理由が 1 つも無い項目</summary>
    /// <param name="waiting">初めから選ばなかった追加</param>
    public IReadOnlyList<SchemaDiffItem> Released(IReadOnlyList<SchemaDiffItem> waiting)
    {
        var state = Selected();
        return [.. waiting.Where(item => Of(item, state).Count == 0)];
    }

    private SelectionState Selected() =>
        SelectionState.Of([.. _items.Where(i => i.IsSelected)], _context);

    /// <summary>状態の下で追加が持つ理由（一緒に選べば無くなる変更は付けない）</summary>
    private List<SelectionHold> Of(SchemaDiffItem item, SelectionState state)
    {
        if (
            _context.LiveSchema is null
            || item.Kind
                is not (
                    SchemaDiffKind.AddTable
                    or SchemaDiffKind.AddUniqueConstraint
                    or SchemaDiffKind.AddForeignKey
                )
        )
        {
            return [];
        }

        var holds = new List<SelectionHold>();

        if (_context.Capabilities.ConstraintNameScope != ConstraintNameScope.None)
        {
            holds.AddRange(NameHolds(item, state));
        }

        if (
            item.Kind == SchemaDiffKind.AddForeignKey
            && item.ChildEntity is { } child
            && item.ParentEntity is { } parent
        )
        {
            holds.AddRange(ForeignKeyHolds(item, child, parent, state));
        }

        return holds;
    }

    /// <summary>足す制約の名前を、残る制約か、選んだ作り直しが同じ名前で付け直す制約が使っている理由</summary>
    private IEnumerable<SelectionHold> NameHolds(SchemaDiffItem item, SelectionState state)
    {
        var capabilities = _context.Capabilities;
        var table = SchemaNames.ToStoredForm(item.TableName);
        var rebuilt = state
            .Items.Where(i =>
                i.Kind
                    is SchemaDiffKind.AlterForeignKey
                        or SchemaDiffKind.AlterUniqueConstraint
                        or SchemaDiffKind.AlterPrimaryKey
            )
            .SelectMany(i =>
                ConstraintNameHolders.CreatedConstraints(
                    i,
                    SchemaNames.ToStoredForm(i.TableName),
                    state,
                    _context
                )
            )
            .ToList();

        return ConstraintNameHolders
            .CreatedConstraints(item, table, state, _context)
            .SelectMany(added =>
                ConstraintNameHolders
                    .UnmodeledHolders(item, added, state, _context)
                    .Concat(state.RemainingConstraints.Colliding(added, capabilities))
                    .Concat(rebuilt.Where(r => capabilities.ConstraintNamesCollide(added, r)))
                    .Select(holder => new SelectionHold
                    {
                        Reason = IsFreedAfterSync(item, added, holder)
                            ? SelectionHoldReason.NameFreedAfterSync
                            : SelectionHoldReason.NameHeld,
                        ConstraintName = added.Name,
                        HolderTable = holder.Table,
                        HolderName = holder.Name,
                    })
            )
            .Distinct();

        // 足す表の名前を持つ主キーを無くす変更が差分に在るか（列を替える変更は同じ名前で付け直すので、名前は空かない）
        bool IsFreedAfterSync(
            SchemaDiffItem added,
            ConstraintNameUse name,
            ConstraintNameUse holder
        ) =>
            added.Kind == SchemaDiffKind.AddTable
            && holder.Kind == ConstraintNameKind.PrimaryKey
            && _items.Any(i =>
                i.Kind == SchemaDiffKind.AlterPrimaryKey
                && SchemaNames.AreSame(i.TableName, holder.Table)
                && !ConstraintNameHolders.CreatesPrimaryKeyNamed(i, name, _context)
            );
    }

    /// <summary>外部キーの追加の、定義・型・NULL の理由</summary>
    private IEnumerable<SelectionHold> ForeignKeyHolds(
        SchemaDiffItem item,
        Entity child,
        Entity parent,
        SelectionState state
    )
    {
        var capabilities = _context.Capabilities;
        var childTable = SchemaDiffService.NormalizeTable(child);
        var parentTable = SchemaDiffService.NormalizeTable(parent);
        var pairs = SyncScriptBuilderHelper.ResolveColumnPairs(item);
        var name = PlanIdentity.SelectedForeignKeyName(item, capabilities.IdentifierLengthLimit);

        foreach (
            var same in state.RemainingConstraints.SameDefinitionAs(
                childTable,
                parentTable,
                pairs,
                capabilities
            )
        )
        {
            yield return new SelectionHold
            {
                Reason = SelectionHoldReason.SameForeignKeyExists,
                ConstraintName = name,
                HolderTable = same.Table,
                HolderName = same.Name,
            };
        }

        foreach (
            var pair in ForeignKeyAdditions.TypedPairs(
                childTable,
                parentTable,
                pairs,
                child,
                parent,
                state.PostSync,
                _context.LiveSchema!,
                capabilities
            )
        )
        {
            SelectionHoldReason? reason = pair.Verdict switch
            {
                ForeignKeyAdditionVerdict.Refuses => SelectionHoldReason.TypesRefused,
                ForeignKeyAdditionVerdict.RefusesExistingRows
                or ForeignKeyAdditionVerdict.RefusesLaterRows =>
                    SelectionHoldReason.RowsMayBeRefused,
                _ => null,
            };

            if (reason is { } found)
            {
                yield return new SelectionHold
                {
                    Reason = found,
                    ConstraintName = name,
                    Columns = [pair.Child, pair.Parent],
                };
            }
        }

        var notNull = ForeignKeyAdditions.NotNullSetNullColumns(
            childTable,
            pairs,
            child,
            item.Relationship,
            state.PostSync,
            _context.LiveSchema!,
            capabilities
        );

        if (notNull.Count > 0)
        {
            yield return new SelectionHold
            {
                Reason = SelectionHoldReason.ChildColumnNotNullable,
                ConstraintName = name,
                Columns = notNull,
            };
        }
    }

    /// <summary>一緒に選ぶと理由が無くなる変更（無ければ空）。候補を短い組から順に足して判定し直し、初めに無くなった組を返す</summary>
    private IReadOnlyList<SchemaDiffItem> WaitedItems(SchemaDiffItem item, SelectionHold hold) =>
        CandidateSets(hold)
            .FirstOrDefault(set =>
                !Of(item, WithCandidates(set)).Any(left => IsSameHold(left, hold))
            )
        ?? [];

    /// <summary>理由を無くしうる、まだ選んでいない変更の組（画面に出す順）</summary>
    private IEnumerable<IReadOnlyList<SchemaDiffItem>> CandidateSets(SelectionHold hold)
    {
        var unselected = _items.Where(i => !i.IsSelected).ToList();

        if (hold.Columns.Count > 0)
        {
            var columns = hold.Columns.Select(c => (c.Table, c.Column)).ToList();
            var changes =
                hold.Reason == SelectionHoldReason.ChildColumnNotNullable
                    ? ReleasingChanges.OfNullability(unselected, columns)
                    : ReleasingChanges.OfColumns(unselected, columns);

            return changes.Count > 1
                ? [.. changes.Select(c => (IReadOnlyList<SchemaDiffItem>)[c]), changes]
                : [.. changes.Select(c => (IReadOnlyList<SchemaDiffItem>)[c])];
        }

        return ReleasingChanges
            .OfHolder(unselected, hold.HolderTable, _context.LiveSchema!)
            .Select(change => (IReadOnlyList<SchemaDiffItem>)[change]);
    }

    /// <summary>既定の選択に候補の組を足した状態</summary>
    private SelectionState WithCandidates(IReadOnlyList<SchemaDiffItem> set)
    {
        _positions ??= _items
            .Select((item, index) => (item, index))
            .ToDictionary<(SchemaDiffItem item, int index), SchemaDiffItem, int>(
                p => p.item,
                p => p.index,
                ReferenceEqualityComparer.Instance
            );
        var key = string.Join(",", set.Select(i => _positions[i]));

        if (!_withCandidates.TryGetValue(key, out var state))
        {
            state = SelectionState.Of([.. _defaults.Items, .. set], _context);
            _withCandidates[key] = state;
        }

        return state;
    }

    /// <summary>同じ理由か（列の型は選んだ変更で変わるので比べない）</summary>
    private static bool IsSameHold(SelectionHold left, SelectionHold right) =>
        left.Reason == right.Reason
        && left.ConstraintName == right.ConstraintName
        && left.HolderTable == right.HolderTable
        && left.HolderName == right.HolderName
        && left.Columns.Select(c => (c.Table, c.Column))
            .SequenceEqual(right.Columns.Select(c => (c.Table, c.Column)));
}
