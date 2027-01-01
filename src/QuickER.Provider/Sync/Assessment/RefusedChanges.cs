using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider.Sync.State;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider.Sync.Assessment;

/// <summary>
/// 選んだ変更のうち、このまま流すと DB が必ず断るものの判定（逐次 DDL の方言。計画の <see cref="SyncPlan.RefusedChanges"/>）
/// </summary>
/// <remarks>
/// <para>
/// 文の並びを頭から歩き、制約を作る文ごとに、その文を流す時点の DB の状態（<see cref="WalkPosition.Before"/>）と比べて答える。断られる文も
/// 当てたものとして先へ進む（1 つ目を外した後に出る断りも、同じ計画から全部挙げるため）。答えるのは断ると測った形だけで、断るか分からない形
/// （測っていない型の組・候補キーを証明できない外部キー・既存の行・長さの上限・図に入らない索引や CHECK の名前）は警告が受け持つ。
/// </para>
/// <list type="bullet">
/// <item>
/// 制約の名前（<see cref="SyncDialectCapabilities.ConstraintNamesCollide"/>）：相手は、その時点に在る一意制約・外部キー・主キー、図に入らない制約
/// （<see cref="SyncPlanContext.UnmodeledConstraintNames"/>）、計画が一時的に外していて後ろで付け直す制約、同じ文が先に作る制約。MySQL の
/// 同じ表の外部キーと一意制約は、DB が受ける形が混ざるので入れず、<see cref="RefusedChangeFindings.SharedNames"/> へ分ける。
/// </item>
/// <item>外部キーの定義（同じ定義を 2 本持てない方言）・両端の型・SET NULL の子の列（<see cref="ForeignKeyAdditions"/>）。</item>
/// <item>主キーへ入れられない計算列（<see cref="PlanFacts.ColumnsRefusedInPrimaryKey"/>）。</item>
/// <item>
/// 残した外部キーに必ず断られる列の変更（DDL が暗黙コミットされる方言だけ。<see cref="Refusals.FindCertainColumnChanges"/>）。
/// </item>
/// <item>
/// 残した外部キーに必ず断られる主キーの解除（索引の事実 <see cref="SyncPlanContext.IndexLeadingColumns"/> のある MySQL だけ）。前寄せは
/// この事実を読まない（文の並びは事実の有無で変わらない）。
/// </item>
/// </list>
/// <para>
/// 作り直しが残した自分の古い側（<see cref="KeptReplacements"/>）との重なりは、ほかの理由が無いときだけ
/// <see cref="RefusedChangeReason.ReplacedConstraintKept"/> として答える。計画が足した付け直しの文は数えない（その名前を取る選んだ変更の側を
/// 答える）。
/// </para>
/// </remarks>
internal static class RefusedChanges
{
    /// <summary>先頭へ移すと通りうる、断られる外部キーの追加を、外部キーの追加の最後へ安定に移す</summary>
    /// <param name="steps">文の並び</param>
    /// <param name="items">移す追加の項目（<see cref="RefusedChangeFindings.StopLast"/>）</param>
    /// <remarks>
    /// 最後へ移せば、計画が外した制約はその前に付け直し終えていて、DDL が暗黙コミットされる方言で断られても、外れたまま残らない。
    /// </remarks>
    public static IReadOnlyList<SyncStep> MoveForeignKeysLast(
        IReadOnlyList<SyncStep> steps,
        IReadOnlySet<SchemaDiffItem> items
    )
    {
        var late = steps
            .Where(s =>
                s is AddForeignKeyStep { Origin: SelectedOrigin(var item) } && items.Contains(item)
            )
            .ToList();

        if (late.Count == 0)
        {
            return steps;
        }

        var rest = steps.Except(late, ReferenceEqualityComparer.Instance).Cast<SyncStep>().ToList();
        var last = rest.FindLastIndex(s => s is AddForeignKeyStep);

        // ほかの外部キーの追加が無ければ、並びは既に種類の順のまま
        if (last < 0)
        {
            return steps;
        }

        rest.InsertRange(last + 1, late);
        return rest;
    }

    /// <summary>必ず断られる変更（文の並びの順）と、名前を分け合う外部キーと一意制約と、先頭へ移す文</summary>
    /// <param name="walk">文の並びを DB の今の図から歩いた結果</param>
    /// <param name="facts">計画の事実（DB の今の図があること）</param>
    public static RefusedChangeFindings Find(PlanWalk walk, AssessmentFacts facts)
    {
        var live = facts.Live!;
        var capabilities = facts.Capabilities;
        var limit = capabilities.IdentifierLengthLimit;
        var liveForeignKeyNames = live.ForeignKeyNames(limit);
        var refused = new List<RefusedChange>();
        var shared = new List<SyncPlanWarning>();
        var creators = new List<(ConstraintNameUse Use, int Index)>();
        CertainRefusal? stopFirst = null;
        var stopLast = new HashSet<SchemaDiffItem>(ReferenceEqualityComparer.Instance);
        var held = new HeldNames(facts, walk);
        var heldAtStart = walk.Positions.Count == 0 ? [] : NamesAt(walk.Positions[0]).ToList();
        var columnChanges = capabilities.TransactionalDdl
            ? new Dictionary<int, ResolvedForeignKeyRelationship>()
            : Refusals.FindCertainColumnChanges(walk, facts);

        foreach (var position in walk.Positions)
        {
            switch (position.Step)
            {
                case CreateTableStep { Origin: SelectedOrigin(var item) } create:
                    AddNameRefusals(item, CreatedNames(create, capabilities), position);
                    break;

                case AddPrimaryKeyStep { Origin: SelectedOrigin(var item) } add:
                    AddNameRefusals(
                        item,
                        [PrimaryKeyName(add.Name, add.TableName, limit)],
                        position
                    );
                    AddComputedKeyRefusal(item, add, position);
                    break;

                case AddUniqueConstraintStep { Origin: SelectedOrigin(var item) } add:
                    AddNameRefusals(
                        item,
                        [UniqueName(add.Name, add.TableName, add.Columns, limit)],
                        position
                    );
                    break;

                case AddForeignKeyStep { Origin: SelectedOrigin(var item) } add:
                    AddForeignKeyRefusals(item, add, position);
                    break;

                case DropPrimaryKeyStep { Origin: SelectedOrigin(var item) } drop
                    when PrimaryKeyHolder(drop, position) is { } holder:
                    refused.Add(
                        new RefusedChange
                        {
                            Reason = RefusedChangeReason.PrimaryKeyHeldByForeignKey,
                            Item = item,
                            HolderTable = SchemaDiffService.NormalizeTable(holder.Child),
                            HolderName = liveForeignKeyNames[holder.Relationship],
                        }
                    );
                    break;

                case AlterColumnStep alter
                    when columnChanges.TryGetValue(position.Index, out var blocking):
                    refused.Add(ColumnRefusal(alter, blocking));
                    break;
            }

            creators.AddRange(NamesCreatedBy(position).Select(use => (use, position.Index)));
            held.Apply(position.Step);
        }

        return new RefusedChangeFindings(refused, shared, stopFirst, stopLast);

        // 文が作る制約の名前（計画の都合の付け直しは、始めから DB に在る制約なので数えない）
        IEnumerable<ConstraintNameUse> NamesCreatedBy(WalkPosition position) =>
            position.Step switch
            {
                { Origin: ImplicitOrigin } => [],
                CreateTableStep create => CreatedNames(create, capabilities),
                AddPrimaryKeyStep add => [PrimaryKeyName(add.Name, add.TableName, limit)],
                AddUniqueConstraintStep add =>
                [
                    UniqueName(add.Name, add.TableName, add.Columns, limit),
                ],
                AddForeignKeyStep add =>
                [
                    new ConstraintNameUse(
                        ForeignKeyStepNames.Added(add, limit),
                        SchemaNames.ToStoredForm(add.ChildTable),
                        ConstraintNameKind.ForeignKey
                    ),
                ],
                _ => [],
            };

        // 始めの DB に、同じ名前の制約が在るか（計画が後で外す制約も数える）
        bool IsHeldAtStart(ConstraintNameUse name) =>
            heldAtStart.Any(h =>
                capabilities.ConstraintNamesCollide(name, h.Use)
                && !IsSharedInMySql(name, h.Use, capabilities)
            );

        // 先頭に置いても必ず断られる文を、最初の 1 つだけ覚える。相手が始めの DB に無ければ、相手を作る文も一緒に移す
        void StopFirst(WalkPosition position, HeldName? createdHolder)
        {
            if (stopFirst is not null)
            {
                return;
            }

            var creator = createdHolder is null
                ? -1
                : creators.FindLastIndex(c =>
                    c.Use.Kind == createdHolder.Use.Kind
                    && SchemaNames.AreSame(c.Use.Table, createdHolder.Use.Table)
                    && capabilities.ConstraintNamesCollide(c.Use, createdHolder.Use)
                );
            stopFirst = new CertainRefusal(
                creator < 0 ? [position.Index] : [creators[creator].Index, position.Index],
                null,
                0
            );
        }

        // 制約の名前の断り。自分の古い側だけが相手なら、残した古い側の理由にする
        void AddNameRefusals(
            SchemaDiffItem item,
            IReadOnlyList<ConstraintNameUse> created,
            WalkPosition position
        )
        {
            for (var i = 0; i < created.Count; i++)
            {
                var name = created[i];
                var holder = NamesAt(position)
                    .Concat(created.Take(i).Select(c => new HeldName(c, null)))
                    .Where(h => capabilities.ConstraintNamesCollide(name, h.Use))
                    .OrderBy(h => IsReplacedBy(item, h) ? 1 : 0)
                    .FirstOrDefault();

                if (holder is null)
                {
                    continue;
                }

                if (IsSharedInMySql(name, holder.Use, capabilities))
                {
                    AddShared(name, holder.Use);
                    continue;
                }

                refused.Add(
                    IsReplacedBy(item, holder)
                        ? KeptRefusal(item, name.Name, holder)
                        : NameRefusal(item, name.Name, holder)
                );
                StopFirst(position, IsHeldAtStart(name) ? null : holder);
            }
        }

        void AddComputedKeyRefusal(
            SchemaDiffItem item,
            AddPrimaryKeyStep add,
            WalkPosition position
        )
        {
            var table = SchemaNames.ToStoredForm(add.TableName);
            var columns = PlanFacts.ColumnsRefusedInPrimaryKey(
                table,
                add.Columns,
                live,
                capabilities,
                facts.Context
            );

            if (columns.Count > 0)
            {
                refused.Add(
                    new RefusedChange
                    {
                        Reason = RefusedChangeReason.ComputedColumnInPrimaryKey,
                        Item = item,
                        ConstraintName = PrimaryKeyName(add.Name, add.TableName, limit).Name,
                        Columns =
                        [
                            .. columns.Select(c => new SelectionHoldColumn(
                                table,
                                c.Name,
                                c.DataType
                            )),
                        ],
                    }
                );
                StopFirst(position, null);
            }
        }

        void AddForeignKeyRefusals(
            SchemaDiffItem item,
            AddForeignKeyStep add,
            WalkPosition position
        )
        {
            var found = new List<RefusedChange>();
            HeldName? kept = null;
            var child = SchemaNames.ToStoredForm(add.ChildTable);
            var parent = SchemaNames.ToStoredForm(add.ParentTable);
            var name = new ConstraintNameUse(
                ForeignKeyStepNames.Added(add, limit),
                child,
                ConstraintNameKind.ForeignKey
            )
            {
                UsesExistingIndex = HasLeadingKey(
                    position.Before,
                    child,
                    [.. ForeignKeyColumnPairResolver.ChildColumns(add.ColumnPairs)]
                ),
            };

            foreach (
                var holder in NamesAt(position)
                    .Where(h => capabilities.ConstraintNamesCollide(name, h.Use))
            )
            {
                if (IsReplacedBy(item, holder))
                {
                    kept = holder;
                }
                else if (IsSharedInMySql(name, holder.Use, capabilities))
                {
                    AddShared(name, holder.Use);

                    // 作り直しは元の外部キーが外れているので、新しい外部キーより前のまま動かさない
                    if (item.Kind == SchemaDiffKind.AddForeignKey)
                    {
                        stopLast.Add(item);
                    }
                }
                else if (found.Count == 0)
                {
                    found.Add(NameRefusal(item, name.Name, holder));
                    StopForeignKey(item, position, IsHeldAtStart(name));
                }
            }

            if (!capabilities.AllowsDuplicateForeignKeyDefinitions)
            {
                var pairSet = PlanIdentity.ForeignKeyPairSet(add.ColumnPairs);

                foreach (var same in position.Before.ForeignKeys.Where(HasSameDefinition))
                {
                    var holder = Held(same);

                    if (IsReplacedBy(item, holder))
                    {
                        kept ??= holder;
                        continue;
                    }

                    found.Add(
                        NameRefusal(item, name.Name, holder) with
                        {
                            Reason = RefusedChangeReason.SameForeignKeyExists,
                        }
                    );
                    StopForeignKey(
                        item,
                        position,
                        walk.Positions[0].Before.ForeignKeys.Any(HasSameDefinition)
                    );
                    break;
                }

                bool HasSameDefinition(ForeignKeyEntry fk) =>
                    SchemaNames.AreSame(fk.ChildTable, child)
                    && SchemaNames.AreSame(fk.ParentTable, parent)
                    && PlanIdentity.ForeignKeyPairSet(fk.ColumnPairs) == pairSet;
            }

            if (item.ChildEntity is { } childEntity && item.ParentEntity is { } parentEntity)
            {
                found.AddRange(
                    ForeignKeyAdditions
                        .TypedPairs(
                            child,
                            parent,
                            add.ColumnPairs,
                            childEntity,
                            parentEntity,
                            facts.PostSync,
                            live,
                            capabilities
                        )
                        .Where(pair => pair.Verdict == ForeignKeyAdditionVerdict.Refuses)
                        .Select(pair => new RefusedChange
                        {
                            Reason = RefusedChangeReason.TypesRefused,
                            Item = item,
                            ConstraintName = name.Name,
                            Columns = [pair.Child, pair.Parent],
                        })
                );

                var notNull = ForeignKeyAdditions.NotNullSetNullColumns(
                    child,
                    add.ColumnPairs,
                    childEntity,
                    item.Relationship,
                    facts.PostSync,
                    live,
                    capabilities
                );

                if (notNull.Count > 0)
                {
                    found.Add(
                        new RefusedChange
                        {
                            Reason = RefusedChangeReason.ChildColumnNotNullable,
                            Item = item,
                            ConstraintName = name.Name,
                            Columns = notNull,
                        }
                    );
                }

                // 両端の型も子の列の NULL 許容も同期の途中で変わるので、先頭へ移すと通ることがある（残した古い側とぶつかる文は、先頭でも断られる）
                if (
                    kept is null
                    && found.Any(r =>
                        r.Reason
                            is RefusedChangeReason.TypesRefused
                                or RefusedChangeReason.ChildColumnNotNullable
                    )
                )
                {
                    stopLast.Add(item);
                }
            }

            if (kept is not null)
            {
                StopFirst(position, null);

                if (found.Count == 0)
                {
                    found.Add(KeptRefusal(item, name.Name, kept));
                }
            }

            refused.AddRange(found);
        }

        // 相手が始めの DB に在る外部キーの追加は先頭へ、同期の途中でできる相手なら外部キーの追加の最後へ移す
        void StopForeignKey(SchemaDiffItem item, WalkPosition position, bool heldAtTheStart)
        {
            if (heldAtTheStart)
            {
                StopFirst(position, null);
            }
            else
            {
                stopLast.Add(item);
            }
        }

        // 残した外部キーに断られる列の変更。計画が足した NOT NULL 化は、その元の主キーの変更を答える
        RefusedChange ColumnRefusal(AlterColumnStep alter, ResolvedForeignKeyRelationship blocking)
        {
            var table = SchemaNames.ToStoredForm(alter.TableName);

            return new RefusedChange
            {
                Reason = RefusedChangeReason.ColumnHeldByForeignKey,
                Item = alter.Origin is SelectedOrigin(var item)
                    ? item
                    : facts.PostSync.Items.First(i =>
                        i.Kind == SchemaDiffKind.AlterPrimaryKey
                        && SchemaNames.AreSame(i.TableName, table)
                    ),
                HolderTable = SchemaDiffService.NormalizeTable(blocking.Child),
                HolderName = liveForeignKeyNames[blocking.Relationship],
                Columns =
                [
                    new SelectionHoldColumn(table, alter.Column.Name, alter.Column.DataType),
                ],
            };
        }

        // 主キーを外す文を必ず断らせる外部キー。主キーの索引を親か子の端で使い、その列で始まるほかの索引が 1 本も無いものだけを答える（列の
        // 一部だけが合う索引・前方一致の索引・式の索引も「在る」に数える。使えるかを測っていない形で、通る変更を止まると偽らないため）
        ResolvedForeignKeyRelationship? PrimaryKeyHolder(
            DropPrimaryKeyStep drop,
            WalkPosition position
        )
        {
            var table = SchemaNames.ToStoredForm(drop.TableName);

            if (
                facts.Context?.IndexLeadingColumns is not { } indexes
                || !live.Tables.TryGet(table, out var owner)
            )
            {
                return null;
            }

            var key = owner.GetPrimaryKeyColumnsInOrder().Select(c => c.Name).ToList();
            return position
                .Before.ForeignKeys.FirstOrDefault(fk =>
                    fk.Live is not null
                    && (
                        NeedsKey(
                            fk.ParentTable,
                            [.. ForeignKeyColumnPairResolver.ParentColumns(fk.ColumnPairs)]
                        )
                        || NeedsKey(
                            fk.ChildTable,
                            [.. ForeignKeyColumnPairResolver.ChildColumns(fk.ColumnPairs)]
                        )
                    )
                )
                ?.Live;

            bool NeedsKey(string end, IReadOnlyList<string> columns) =>
                SchemaNames.AreSame(end, table)
                && UniqueConstraintNaming.LeadsWith(key, columns)
                && !indexes.Any(i =>
                    SchemaNames.AreSame(i.TableName, table)
                    && (
                        i.ColumnName is null || columns.Contains(i.ColumnName, SchemaNames.Comparer)
                    )
                );
        }

        // その位置に在る制約の名前
        IEnumerable<HeldName> NamesAt(WalkPosition position) =>
            position
                .Before.UniqueConstraints.Select(u => new HeldName(
                    UniqueName(u.Name, u.Table, u.Columns, limit),
                    u
                ))
                .Concat(position.Before.ForeignKeys.Select(Held))
                .Concat(held.Names);

        // 計画が付け直した外部キーは、外す前の外部キーとして答える
        HeldName Held(ForeignKeyEntry current)
        {
            var fk = held.BeforeReadd(current);
            return new HeldName(
                new ConstraintNameUse(
                    fk.Live is { } liveKey
                    && liveForeignKeyNames.TryGetValue(liveKey.Relationship, out var resolved)
                        ? resolved
                        : ConstraintNames.EffectiveForeignKey(
                            fk.Name,
                            fk.ChildTable,
                            fk.ParentTable,
                            limit
                        ),
                    fk.ChildTable,
                    ConstraintNameKind.ForeignKey
                ),
                fk
            );
        }

        void AddShared(ConstraintNameUse name, ConstraintNameUse holder)
        {
            var (foreignKey, unique) =
                name.Kind == ConstraintNameKind.ForeignKey ? (name, holder) : (holder, name);
            shared.Add(
                new SyncPlanWarning(
                    SyncPlanWarningKind.ForeignKeySharesUniqueConstraintName,
                    foreignKey.Table,
                    $"{foreignKey.Name} ({unique.Name})"
                )
            );
        }
    }

    /// <summary>作り直しの項目が置き換える DB の古い側か</summary>
    /// <param name="item">作り直しの項目（ほかの種類なら偽）</param>
    /// <param name="held">DB に在る制約</param>
    internal static bool IsReplacedBy(SchemaDiffItem item, HeldName held) =>
        held.Entry switch
        {
            ForeignKeyEntry { Live: { } live } => ReferenceEquals(
                item.ReplacedForeignKey?.Relationship,
                live.Relationship
            ),
            UniqueConstraintEntry unique => item.ReplacedUniqueConstraint is { } replaced
                && unique.Id
                    == UniqueConstraintId.Of(
                        SchemaNames.ToStoredForm(replaced.TableName),
                        replaced.UniqueConstraintName,
                        replaced.UniqueConstraintColumns
                    ),
            _ => false,
        };

    /// <summary>
    /// 同じ表の外部キーと一意制約か（MySQL は、外部キーの列を先頭に持つ索引の有無で受けるかが変わるので、断られるとは言い切らない）
    /// </summary>
    private static bool IsSharedInMySql(
        ConstraintNameUse first,
        ConstraintNameUse second,
        SyncDialectCapabilities capabilities
    ) =>
        capabilities.ConstraintNameScope == ConstraintNameScope.ForeignKeysInSchemaAnyInTable
        && (first.Kind == ConstraintNameKind.ForeignKey)
            != (second.Kind == ConstraintNameKind.ForeignKey);

    /// <summary>表の主キーか一意制約が、列を同じ並びで先頭に持つか</summary>
    private static bool HasLeadingKey(
        ConstraintState state,
        string table,
        IReadOnlyList<string> columns
    ) =>
        columns.Count > 0
        && (
            state.PrimaryKeys.TryGetValue(table, out var primary)
                && UniqueConstraintNaming.LeadsWith(primary, columns)
            || state.UniqueConstraints.Any(u =>
                SchemaNames.AreSame(u.Table, table)
                && UniqueConstraintNaming.LeadsWith(u.Columns, columns)
            )
        );

    /// <summary>表を作る文が作る制約の名前（主キー、続いて一意制約）</summary>
    private static List<ConstraintNameUse> CreatedNames(
        CreateTableStep create,
        SyncDialectCapabilities capabilities
    )
    {
        var names = new List<ConstraintNameUse>();

        if (create.Definition.GetPrimaryKeyColumnsInOrder().Any())
        {
            names.Add(PrimaryKeyName(null, create.TableName, capabilities.IdentifierLengthLimit));
        }

        names.AddRange(
            PlanFacts
                .CreatedUniqueConstraintNames(
                    create.Definition,
                    create.UniqueConstraintNames,
                    capabilities
                )
                .Select(name => new ConstraintNameUse(
                    name,
                    SchemaNames.ToStoredForm(create.TableName),
                    ConstraintNameKind.UniqueConstraint
                ))
        );

        return names;
    }

    private static ConstraintNameUse PrimaryKeyName(
        string? name,
        string table,
        IdentifierLengthLimit limit
    ) =>
        new(
            PostSyncPrimaryKeyNames.Effective(name, table, limit),
            SchemaNames.ToStoredForm(table),
            ConstraintNameKind.PrimaryKey
        );

    private static ConstraintNameUse UniqueName(
        string? name,
        string table,
        IReadOnlyList<string> columns,
        IdentifierLengthLimit limit
    ) =>
        new(
            UniqueConstraintNaming.Resolve(name, table, columns, limit),
            SchemaNames.ToStoredForm(table),
            ConstraintNameKind.UniqueConstraint
        );

    private static RefusedChange NameRefusal(SchemaDiffItem item, string name, HeldName holder) =>
        new()
        {
            Reason = RefusedChangeReason.NameHeld,
            Item = item,
            ConstraintName = name,
            HolderTable = holder.Use.Table,
            HolderName = holder.Use.Name,
        };

    private static RefusedChange KeptRefusal(SchemaDiffItem item, string name, HeldName holder) =>
        NameRefusal(item, name, holder) with
        {
            Reason = RefusedChangeReason.ReplacedConstraintKept,
        };

    /// <summary>
    /// 位置の状態（<see cref="ConstraintState"/>）が名前を持たない制約：主キー・図に入らない制約・計画が一時的に外していて後ろで付け直す制約
    /// </summary>
    /// <remarks>
    /// 一時的に外した外部キーと一意制約は、外している間も付け直した後も、外す前の制約として答える。作り直しが残した自分の古い側
    /// （<see cref="IsReplacedBy"/>）を、ほかの制約と取り違えないため。
    /// </remarks>
    private sealed class HeldNames
    {
        private readonly IdentifierLengthLimit _limit;
        private readonly HashSet<ReaddPair> _readded;
        private readonly List<ConstraintNameUse> _names;
        private readonly List<(ReaddPair Pair, HeldName Name)> _detached = [];
        private readonly Dictionary<ForeignKeyId, ForeignKeyEntry> _beforeReadd = [];
        private readonly PlanWalk _walk;
        private int _index;

        public HeldNames(AssessmentFacts facts, PlanWalk walk)
        {
            _limit = facts.Capabilities.IdentifierLengthLimit;
            _walk = walk;
            _names = [.. facts.Context?.UnmodeledConstraintNames ?? []];
            _readded = walk
                .Positions.Where(p => p.Adds is not null && p.Step.Origin is ImplicitOrigin)
                .Select(p => p.Step.Pair)
                .OfType<ReaddPair>()
                .ToHashSet<ReaddPair>(ReferenceEqualityComparer.Instance);
        }

        public IEnumerable<HeldName> Names =>
            _names.Select(n => new HeldName(n, null)).Concat(_detached.Select(d => d.Name));

        /// <summary>計画が付け直した外部キーなら、外す前の外部キー（ほかの外部キーはそのまま）</summary>
        public ForeignKeyEntry BeforeReadd(ForeignKeyEntry fk) =>
            fk.Live is null && _beforeReadd.TryGetValue(fk.Id, out var before) ? before : fk;

        /// <summary>歩いている文を 1 つ当てる（文の並びの順に呼ぶ）</summary>
        public void Apply(SyncStep step)
        {
            var position = _walk.Positions[_index++];

            switch (step)
            {
                case DropTableStep drop:
                    _names.RemoveAll(n => SchemaNames.AreSame(n.Table, drop.TableName));
                    break;

                case CreateTableStep create
                    when create.Definition.GetPrimaryKeyColumnsInOrder().Any():
                    _names.Add(PrimaryKeyName(null, create.TableName, _limit));
                    break;

                case AddPrimaryKeyStep add:
                    _names.Add(PrimaryKeyName(add.Name, add.TableName, _limit));
                    break;

                case DropPrimaryKeyStep drop:
                    var primary = _names
                        .Where(n =>
                            n.Kind == ConstraintNameKind.PrimaryKey
                            && SchemaNames.AreSame(n.Table, drop.TableName)
                        )
                        .ToList();
                    _names.RemoveAll(primary.Contains);
                    primary.ForEach(n => Detach(step, new HeldName(n, null)));
                    break;
            }

            // 一時的に外した制約の名前は、付け直すまで空いたと数えない
            if (step.Pair is { } pair && position.Adds is not null)
            {
                if (
                    step is AddForeignKeyStep readd
                    && _detached.Find(d => ReferenceEquals(d.Pair, pair)).Name?.Entry
                        is ForeignKeyEntry before
                )
                {
                    _beforeReadd[ForeignKeyEntry.Of(readd, _limit).Id] = before;
                }

                _detached.RemoveAll(d => ReferenceEquals(d.Pair, pair));
            }
            else if (position.Drops is { Kind: not ConstraintKind.PrimaryKey } dropped)
            {
                var isForeignKey = dropped.Kind == ConstraintKind.ForeignKey;
                Detach(
                    step,
                    new HeldName(
                        new ConstraintNameUse(
                            dropped.Name,
                            dropped.Table,
                            isForeignKey
                                ? ConstraintNameKind.ForeignKey
                                : ConstraintNameKind.UniqueConstraint
                        ),
                        step switch
                        {
                            DropForeignKeyStep drop => position.Before.FindDropped(drop),
                            DropUniqueConstraintStep drop => UniqueConstraintEntry.Of(
                                SchemaNames.ToStoredForm(drop.TableName),
                                drop.Name,
                                drop.Columns
                            ),
                            _ => null,
                        }
                    )
                );
            }
        }

        private void Detach(SyncStep step, HeldName name)
        {
            if (step.Origin is ImplicitOrigin && step.Pair is { } pair && _readded.Contains(pair))
            {
                _detached.Add((pair, name));
            }
        }
    }
}

/// <summary>ある位置に在る制約の名前と、その制約（位置の状態に無い制約は <c>null</c>）</summary>
/// <param name="Use">名前・表・種類</param>
/// <param name="Entry">位置の状態の一意制約か外部キー（計画が一時的に外している制約は、外す前のもの）</param>
internal sealed record HeldName(ConstraintNameUse Use, object? Entry);

/// <summary>必ず断られる変更の判定の結果</summary>
/// <param name="Refused">必ず断られる変更（文の並びの順）</param>
/// <param name="SharedNames">
/// 同じ表の一意制約と名前を分け合う外部キーの名指し（<see cref="SyncPlanWarningKind.ForeignKeySharesUniqueConstraintName"/>。MySQL だけ）
/// </param>
/// <param name="StopFirst">
/// 先頭へ移す文：名前・定義・計算列の理由で必ず断られる最初の文と、相手の制約が始めの DB に無ければそれを作る文（無ければ <c>null</c>）。
/// 先頭に置いても必ず断られるので、DDL が暗黙コミットされる方言で、制約を 1 つも外さないうちに止まる
/// </param>
/// <param name="StopLast">
/// 外部キーの追加の最後へ移す追加の項目：両端の型・子の列の NULL 許容・同期の途中でできる相手の理由で断られ、先頭へ移すと通りうるものと、
/// 新しい外部キーのうち、同じ表の一意制約と名前を分け合い、断られることがあるもの（<paramref name="SharedNames"/>）
/// </param>
internal sealed record RefusedChangeFindings(
    IReadOnlyList<RefusedChange> Refused,
    IReadOnlyList<SyncPlanWarning> SharedNames,
    CertainRefusal? StopFirst,
    IReadOnlySet<SchemaDiffItem> StopLast
);
