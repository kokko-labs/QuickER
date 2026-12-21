using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Selection;

/// <summary>
/// いま選んでいる項目の並びと、その並びから求めた同期後の事実。選んだ項目を外す規則（<see cref="SelectionRule"/>）は、同期後の事実を
/// ここから読む（規則は自分で <see cref="PostSyncSchema"/> を作らない）
/// </summary>
/// <remarks>
/// <para>
/// 1 つの状態は 1 つの並びに対応する。除外の周（<see cref="PlanSelection.ExcludeUntilStable"/>）が、最初の並びから 1 つ作り、規則の取り下げを当てて並びが
/// 変わるたびに、変わった後の並びから作り直す。取り下げを返さなかった規則の次の規則は、同じ状態を読む。
/// </para>
/// <para>
/// 同期後の事実は 2 つの並びから求める。作り直し（外部キー・一意制約）を展開しない並び（<see cref="PostSync"/>）と、削除と追加へ
/// 展開した並び（<see cref="ExpandedPostSync"/>）。時点で答えの変わる材料（外す一意制約・同期後の一意制約・外す外部キー）は展開した
/// 並びから読む（作り直す制約は、いったん外れてから付け直る）。2 つを 1 つへそろえない。
/// </para>
/// <para>
/// どの材料も、初めて読まれたときに求めて覚える（読まない規則しか掛からない周では作らない）。
/// </para>
/// </remarks>
internal sealed class SelectionState
{
    private readonly SelectionContext _context;
    private PostSyncSchema? _postSync;
    private PostSyncSchema? _expandedPostSync;
    private RemainingLiveConstraints? _remainingConstraints;
    private IReadOnlySet<string>? _projectedRebuiltTables;
    private Dictionary<SchemaDiffItem, int>? _positions;
    private readonly Dictionary<string, IReadOnlySet<SchemaDiffItem>> _survivors = new(
        StringComparer.Ordinal
    );

    private SelectionState(IReadOnlyList<SchemaDiffItem> items, SelectionContext context)
    {
        Items = items;
        _context = context;
    }

    /// <summary>いま選んでいる項目の並びから状態を作る</summary>
    /// <param name="items">いま選んでいる項目の並び（作り直しは展開前。作った後に書き換えない）</param>
    /// <param name="context">選んだ項目に依らない文脈</param>
    public static SelectionState Of(
        IReadOnlyList<SchemaDiffItem> items,
        SelectionContext context
    ) => new(items, context);

    /// <summary>いま選んでいる項目の並び（作り直しは展開前）</summary>
    public IReadOnlyList<SchemaDiffItem> Items { get; }

    /// <summary>作り直しを展開しない並びの同期後の事実（live の図が無ければ、live に依る材料は空か図の値で答える）</summary>
    public PostSyncSchema PostSync =>
        _postSync ??= PostSyncSchema.From(
            PlanStage.ExclusionRound,
            Items,
            _context.LiveSchema,
            _context.Capabilities
        );

    /// <summary>作り直しを削除と追加へ展開した並びの同期後の事実</summary>
    public PostSyncSchema ExpandedPostSync =>
        _expandedPostSync ??= PostSyncSchema.From(
            PlanStage.ExclusionRoundExpanded,
            PlanSelection.ExpandAlters(Items),
            _context.LiveSchema,
            _context.Capabilities
        );

    /// <summary>
    /// 先回りの並びの作り直す表の集合（<see cref="PlanSelection.RebuiltTablesAfterMonotoneRules"/>＝この並びに単調でない規則を除いた周の規則
    /// （<see cref="SelectionRules.MonotoneRounds"/>）を何も外れなくなるまで当てた並びの作り直す表）。ビューの規則と位置の規則が読む
    /// </summary>
    /// <exception cref="InvalidOperationException">live の図が無い（作り直す表は live の図からしか求められない）</exception>
    public IReadOnlySet<string> ProjectedRebuiltTables =>
        _projectedRebuiltTables ??= PlanSelection.RebuiltTablesAfterMonotoneRules(
            Items,
            _context,
            _context.LiveSchema
                ?? throw new InvalidOperationException(
                    "The tables a sync rebuilds need the live schema."
                )
        );

    /// <summary>先回りの並びの作り直す表の集合をもう求めていればそれ、求めていなければ <c>null</c>（求めない）</summary>
    public IReadOnlySet<string>? ComputedProjectedRebuiltTables => _projectedRebuiltTables;

    /// <summary>
    /// この並びから <paramref name="withdrawn"/> を除いた並びに、単調な周の規則を何も外れなくなるまで当てた並び
    /// （<see cref="PlanSelection.SettleMonotoneRules"/>）に残る項目（参照で比べる）
    /// </summary>
    /// <param name="withdrawn">先に除く項目（この並びの項目。並びの順は問わない）</param>
    /// <remarks>
    /// <para>
    /// 先回りの並びに残らない項目は、除いた後の並びから周が作る最終の計画にも残らない。既定の主キー名の規則
    /// （<see cref="SelectionRules.ExcludePrimaryKeysWithCollidingDefaultNames"/>）が、候補を外すかを決めるときに読む。
    /// </para>
    /// <para>
    /// 同じ除く項目の集合（並びの位置の集合で見分ける）には 1 回だけ求めて覚える（除く項目の無い並びは、並び 1 つにつき 1 回）。
    /// </para>
    /// </remarks>
    public IReadOnlySet<SchemaDiffItem> SurvivorsOfMonotoneRules(
        IReadOnlyCollection<SchemaDiffItem> withdrawn
    )
    {
        _positions ??= Items
            .Select((item, index) => (item, index))
            .ToDictionary<(SchemaDiffItem item, int index), SchemaDiffItem, int>(
                p => p.item,
                p => p.index,
                ReferenceEqualityComparer.Instance
            );
        var key = string.Join(",", withdrawn.Select(item => _positions[item]).Distinct().Order());

        if (_survivors.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var removed = withdrawn.ToHashSet<SchemaDiffItem>(ReferenceEqualityComparer.Instance);
        var settled = PlanSelection.SettleMonotoneRules(
            [.. Items.Where(item => !removed.Contains(item))],
            _context
        );
        var survivors = settled.Items.ToHashSet<SchemaDiffItem>(ReferenceEqualityComparer.Instance);
        _survivors[key] = survivors;

        return survivors;
    }

    /// <summary>同期後も残る DB の外部キー・一意制約（展開した並びから求める。作り直す制約は残る側に数えない）</summary>
    /// <exception cref="InvalidOperationException">live の図が無い（残る制約は live の図からしか求められない）</exception>
    public RemainingLiveConstraints RemainingConstraints =>
        _remainingConstraints ??= RemainingLiveConstraints.From(
            ExpandedPostSync,
            _context.Capabilities,
            _context.LiveSchema
                ?? throw new InvalidOperationException(
                    "The constraints that remain after the sync need the live schema."
                )
        );
}
