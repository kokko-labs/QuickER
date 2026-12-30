using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>族の割り当て 1 つから作ったもの（列か、作らない形の宣言の Id のどちらか）</summary>
/// <param name="Run">列（作らない形なら null）</param>
/// <param name="ExcludedBy">作らない形の宣言の Id（列を作ったなら null）</param>
internal sealed record PlBuild(PlRun? Run, string? ExcludedBy)
{
    /// <summary>作らない形</summary>
    /// <param name="id">作らない形の宣言の Id</param>
    public static PlBuild Excluded(string id) => new(null, id);
}

/// <summary>EditModel の居場所の列の族（因子の全積から列を作る集まり）</summary>
/// <remarks>
/// <para>
/// 先頭の因子の水準ごとに 1 つの範囲（テスト 1 件）で流す。割り当てから列を作る関数は、型として呼べない組に null を、呼べるが作らない組に
/// 作らない形の宣言の Id を返す。次元表の <c>isValid</c> も網羅しない組の一覧も、この関数の答えから作る。
/// </para>
/// </remarks>
internal sealed class PlFamily
{
    private readonly Func<PlFamily, IReadOnlyDictionary<string, string>, PlBuild?> _build;
    private readonly Lazy<
        IReadOnlyList<(IReadOnlyDictionary<string, string> Assignment, PlBuild Build)>
    > _callable;
    private readonly Dictionary<string, HashSet<string>> _projections = new(StringComparer.Ordinal);

    /// <summary>族を作る</summary>
    /// <param name="name">族の名前（エンジンの部分の名前）</param>
    /// <param name="factors">因子（先頭が範囲を分ける因子）</param>
    /// <param name="strength3">3 因子の組まで網羅する集まり</param>
    /// <param name="build">割り当てから列を作る関数</param>
    public PlFamily(
        string name,
        IReadOnlyList<Factor> factors,
        IReadOnlyList<FactorGroup> strength3,
        Func<PlFamily, IReadOnlyDictionary<string, string>, PlBuild?> build
    )
    {
        Name = name;
        _build = build;
        Table = new DimensionTable(EngineIds.GeneratedRuntime, factors, strength3, IsCallable);
        _callable = new(() => [.. Enumerate()]);
    }

    /// <summary>族の名前</summary>
    public string Name { get; }

    /// <summary>次元表</summary>
    public DimensionTable Table { get; }

    /// <summary>範囲（先頭の因子の水準）</summary>
    public IReadOnlyList<string> Scopes => [.. Table.Factors[0].Levels.Select(level => level.Name)];

    /// <summary>範囲を固定する水準</summary>
    public IReadOnlyDictionary<string, string> FixedLevels(string scope) =>
        new Dictionary<string, string>(StringComparer.Ordinal) { [Table.Factors[0].Name] = scope };

    /// <summary>範囲の列</summary>
    public IEnumerable<PlRun> Runs(string scope) =>
        InScope(scope).Where(item => item.Build.Run is not null).Select(item => item.Build.Run!);

    /// <summary>範囲の網羅しない組の一覧（呼べるが、含む割り当てがどれも作らない形の宣言で外れる組）</summary>
    /// <param name="scope">範囲</param>
    /// <param name="declaration">作らない形の宣言</param>
    public IReadOnlyList<CoverageGapEntry> GapsFor(
        string scope,
        NotGeneratedDeclaration declaration
    )
    {
        var shapes = declaration.Shapes.ToDictionary(shape => shape.Id, StringComparer.Ordinal);
        var fixedLevels = FixedLevels(scope);
        var covered = new HashSet<string>(StringComparer.Ordinal);
        var excludedBy = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        var required = Table
            .RequiredPairs(fixedLevels)
            .Concat(Table.RequiredTriples(fixedLevels))
            .Distinct()
            .GroupBy(tuple => tuple.FactorKey, StringComparer.Ordinal)
            .ToList();

        foreach (var (assignment, build) in InScope(scope))
        {
            foreach (var tuples in required)
            {
                var key = new CoverageTuple([
                    .. tuples.First().Items.Select(item => (item.Factor, assignment[item.Factor])),
                ]).Key;

                if (build.ExcludedBy is null)
                {
                    covered.Add(key);
                }
                else if (excludedBy.TryGetValue(key, out var ids))
                {
                    ids.Add(build.ExcludedBy);
                }
                else
                {
                    excludedBy[key] = new(StringComparer.Ordinal) { build.ExcludedBy };
                }
            }
        }

        return
        [
            .. required
                .SelectMany(tuples => tuples)
                .Where(tuple => !covered.Contains(tuple.Key))
                .Select(tuple =>
                {
                    var ids = excludedBy[tuple.Key];
                    var reason =
                        $"作らない形の宣言 {declaration.Generator} の "
                        + string.Join("・", ids.Select(id => $"{id}（{shapes[id].Shape}）"));
                    var pending = ids.Select(id => shapes[id])
                        .FirstOrDefault(shape => shape.Kind == KnownKind.Pending);
                    var items = tuple.Items.ToArray();
                    return pending is null
                        ? CoverageGap.AcceptedTuple(scope, string.Join("+", ids), reason, items)
                        : CoverageGap.Tuple(
                            scope,
                            string.Join("+", ids),
                            pending.FixedIn!,
                            reason,
                            items
                        );
                }),
        ];
    }

    /// <summary>範囲の、型として呼べる割り当て</summary>
    private IEnumerable<(IReadOnlyDictionary<string, string> Assignment, PlBuild Build)> InScope(
        string scope
    ) => _callable.Value.Where(item => item.Assignment[Table.Factors[0].Name] == scope);

    /// <summary>（一部の因子だけでもよい）割り当てを含む、型として呼べる割り当てがあるか</summary>
    private bool IsCallable(IReadOnlyDictionary<string, string> assignment)
    {
        var factors = Table
            .Factors.Select(factor => factor.Name)
            .Where(assignment.ContainsKey)
            .ToList();
        var mask = string.Join("|", factors);

        lock (_projections)
        {
            if (!_projections.TryGetValue(mask, out var keys))
            {
                keys = _callable
                    .Value.Select(item =>
                        string.Join("|", factors.Select(factor => item.Assignment[factor]))
                    )
                    .ToHashSet(StringComparer.Ordinal);
                _projections[mask] = keys;
            }

            return keys.Contains(string.Join("|", factors.Select(factor => assignment[factor])));
        }
    }

    /// <summary>因子の全積から、型として呼べる割り当てを作る</summary>
    private IEnumerable<(IReadOnlyDictionary<string, string>, PlBuild)> Enumerate()
    {
        IEnumerable<Dictionary<string, string>> product = [new(StringComparer.Ordinal)];

        foreach (var factor in Table.Factors)
        {
            product = product.SelectMany(partial =>
                factor.Levels.Select(level => new Dictionary<string, string>(
                    partial,
                    StringComparer.Ordinal
                )
                {
                    [factor.Name] = level.Name,
                })
            );
        }

        foreach (var assignment in product)
        {
            if (_build(this, assignment) is { } build)
            {
                yield return (assignment, build);
            }
        }
    }
}

/// <summary>EditModel の居場所の列の族（持ち主・移動・受け入れの入口・外している間の手・外した行と下の行への手・移す前の側）</summary>
/// <remarks>
/// <para>
/// 持ち主：1 つの行がいくつかの一覧に居るときに、どの一覧から・どの順で外し、どう片づけるか。移動：保存済みの行を別の親へ移す入口と、
/// 先の親の状態と、その後に先の親を消す手。受け入れの入口：消した行を保存した後に、どの口で受け入れ、下をどう変えて戻すか。
/// 外している間の手：一覧から外した行の状態を変えるか編集を始め、戻してから保存するか。外した行と下の行への手：外す行のキーか下の行を
/// 変えてから、外してある行の口を呼ぶか。移す前の側：移した先の新しい親を消したときに、移す前の親が残っているか・消えているか・別に
/// 保存するか。
/// </para>
/// <para>
/// どの列も最後は保存で終わる（受け入れの後に残った食い違いは、もう 1 度の保存が店へ出す）。
/// </para>
/// </remarks>
internal static partial class PlFamilies
{
    /// <summary>族の一覧</summary>
    public static IReadOnlyList<PlFamily> All =>
        [Owners, Moves, Accepts, Aways, AwayTouches, Origins];

    /// <summary>因子を作る</summary>
    private static Factor F(string name, string description, params string[] levels) =>
        new(name, [.. levels.Select(level => new Level(level))], description);
}
