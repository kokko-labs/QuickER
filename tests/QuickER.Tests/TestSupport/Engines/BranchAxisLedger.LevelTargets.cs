using System;
using System.Collections.Generic;
using System.Linq;

namespace QuickER.Tests.TestSupport.Engines;

/// <summary>台帳に結べる生成の表（照らす先の照合が読む部分）</summary>
/// <param name="Dimensions">次元表</param>
/// <param name="Targets">表が水準を作る範囲の名前（方言・実装先）</param>
/// <param name="CreatesLevels">範囲の名前でその水準の組を作るか</param>
public sealed record LedgerBoundTable(
    DimensionTable Dimensions,
    IReadOnlyList<string> Targets,
    Func<string, IReadOnlyDictionary<string, string>, bool> CreatesLevels
);

/// <summary>
/// 台帳の水準の照らす先を照らす出どころ（アセンブリごとに 1 つ）。照らす先は出どころの名前で 2 つのアセンブリに分かれ、
/// どちらのアセンブリも自分の照らす先だけを照らす
/// </summary>
/// <param name="BoundTables">結べる生成の表（台帳の部分の名前 → 表）</param>
/// <param name="RowTables">照らす先に使える決まった形の行の表（表の名前 → 行 Id → その行が流れる範囲の名前）</param>
/// <param name="IsOwn">
/// 出どころの名前がこのアセンブリで照らす照らす先か。空の名前は、出どころを持たない照合（照らす先の無い入れる水準・
/// 生成の表の照らす先の無い交差の相手）を受け持つアセンブリかを表す
/// </param>
/// <param name="FuzzShapeExists">総当たりの形が形の一覧にあるか（形を照らせるのは <c>FuzzPart</c> の生成器だけ）</param>
/// <param name="FuzzShapeRequired">形が範囲の方言で必須か（形の Id・方言）</param>
/// <param name="FuzzPart">形を照らせる生成器の台帳の部分の名前</param>
public sealed record LevelTargetSources(
    IReadOnlyDictionary<string, LedgerBoundTable> BoundTables,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlySet<string>>> RowTables,
    Func<string, bool> IsOwn,
    Func<string, bool> FuzzShapeExists,
    Func<string, string, bool> FuzzShapeRequired,
    string FuzzPart
);

public static partial class BranchAxisLedgerChecks
{
    /// <summary>
    /// 軸の水準の照らす先の実在と、交差の相手の実在と、入れる水準を範囲で作る・流すかの照合（照らす先のうち、このアセンブリの出どころの分だけ）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 照らす先は出どころの名前で 2 つのアセンブリに分かれる（<see cref="LevelTargetSources.IsOwn"/>）。QuickER.Tests は Integration の表を
    /// 参照できず、Integration は QuickER.Tests の表を参照できないため。どちらのアセンブリも同じこの関数で照らすので、照らし方は割れない。
    /// </para>
    /// <para>
    /// 入れる水準の照らす先が 2 つのアセンブリにまたがると、どちらの側も範囲の全部を照らせないので、両方で赤にする。
    /// 出どころを持たない照合（照らす先の無い入れる水準・生成の表の照らす先の無い答えの交差の相手）は、空の名前を自分のものとするアセンブリだけが行う。
    /// </para>
    /// </remarks>
    /// <param name="items">台帳の項目</param>
    /// <param name="areas">領域</param>
    /// <param name="sources">このアセンブリの出どころ</param>
    public static IEnumerable<string> LevelTargetProblems(
        IReadOnlyList<BranchAxisItem> items,
        IReadOnlyList<StandardAxisArea> areas,
        LevelTargetSources sources
    )
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(areas);
        ArgumentNullException.ThrowIfNull(sources);

        foreach (var area in areas)
        {
            foreach (var axis in area.Axes)
            {
                foreach (var level in LevelsOf(axis, area))
                {
                    foreach (
                        var target in level.Targets.Where(target => sources.IsOwn(target.Source))
                    )
                    {
                        if (TargetExistenceProblem(target, sources) is { } problem)
                        {
                            yield return $"領域 {area.Id} の軸 {axis.Id} の水準 {level.Id}: {problem}";
                        }
                    }
                }
            }
        }

        var areaById = areas.ToDictionary(area => area.Id, StringComparer.Ordinal);

        foreach (var item in items.Where(item => areaById.ContainsKey(item.Area)))
        {
            var area = areaById[item.Area];
            var range = item.CheckedTargets;
            var included = IncludedLevels(item, area).ToList();

            foreach (var answer in item.Answers.Where(answer => answer.Crosses))
            {
                // 交差の相手は、答えの入れる水準の生成の表の照らす先を持つ側が照らす（無ければ空の名前を持つ側）
                var generatedSources = included
                    .Where(entry => ReferenceEquals(entry.Answer, answer))
                    .SelectMany(entry => entry.Targets)
                    .Where(target => target.Kind == LevelTargetKind.Generated)
                    .Select(target => target.Source)
                    .ToList();
                var checksWith =
                    generatedSources.Count == 0
                        ? sources.IsOwn("")
                        : generatedSources.Any(sources.IsOwn);

                if (!checksWith)
                {
                    continue;
                }

                foreach (var with in answer.With)
                {
                    if (
                        !sources.BoundTables.Values.Any(table =>
                            HasLevel(table.Dimensions, with.Factor, with.Level)
                        )
                    )
                    {
                        yield return $"項目 {item.Id}: 軸 {answer.Axis} の交差の相手 {with.Factor}={with.Level} がどの生成の表の次元表にも無い";
                    }
                }
            }

            foreach (var (answer, level, targets) in included)
            {
                var name = $"項目 {item.Id}: 軸 {answer.Axis} の水準 {level.Id}";

                if (targets.Count == 0)
                {
                    if (sources.IsOwn(""))
                    {
                        yield return $"{name} を入れると答えたのに照らす先が無い（後で入れるなら Pending、関係しないなら Accepted で入れない理由を書く）";
                    }

                    continue;
                }

                var own = targets.Where(target => sources.IsOwn(target.Source)).ToList();

                if (own.Count == 0)
                {
                    continue;
                }

                if (own.Count < targets.Count)
                {
                    yield return $"{name} の照らす先が QuickER.Tests と Integration の両方の出どころにまたがる（どちらの側も範囲の全部を照らせない。照らす先を 1 つの側にそろえる）";
                    continue;
                }

                foreach (
                    var problem in own.Select(target => TargetExistenceProblem(target, sources))
                        .OfType<string>()
                )
                {
                    yield return $"{name}: {problem}";
                }

                foreach (
                    var rangeTarget in range.Where(rangeTarget =>
                        !own.Any(target => Creates(target, rangeTarget, answer.With, sources))
                    )
                )
                {
                    yield return $"{name} を範囲の {rangeTarget} で作る・流す照らす先が無い（照らす先 {string.Join("・", own)}。入れないなら理由を書く）";
                }
            }
        }
    }

    /// <summary>次元表に因子と水準があるか</summary>
    /// <param name="table">次元表</param>
    /// <param name="factor">因子</param>
    /// <param name="level">水準</param>
    public static bool HasLevel(DimensionTable table, string factor, string level)
    {
        ArgumentNullException.ThrowIfNull(table);

        return table.IndexOf(factor) >= 0
            && table.Factor(factor).Levels.Any(candidate => candidate.Name == level);
    }

    /// <summary>照らす先が出どころに実在しない問題（無ければ null）</summary>
    private static string? TargetExistenceProblem(LevelTarget target, LevelTargetSources sources) =>
        target.Kind switch
        {
            LevelTargetKind.Generated
                when !sources.BoundTables.TryGetValue(target.Source, out var table) =>
                $"照らす先 {target} の生成の表は台帳に結べる表でない（BoundTables）",
            LevelTargetKind.Generated
                when !HasLevel(
                    sources.BoundTables[target.Source].Dimensions,
                    target.Name,
                    target.Level!
                ) => $"照らす先 {target} の水準が次元表に無い",
            LevelTargetKind.Fuzz when target.Source != sources.FuzzPart =>
                $"照らす先 {target} の生成器は形を照らせる生成器でない",
            LevelTargetKind.Fuzz when !sources.FuzzShapeExists(target.Name) =>
                $"照らす先 {target} の形が FuzzShape に無い",
            LevelTargetKind.Row when !sources.RowTables.TryGetValue(target.Source, out var rows) =>
                $"照らす先 {target} の表は照らす先に使える決まった形の行の表でない（RowTables）",
            LevelTargetKind.Row when !sources.RowTables[target.Source].ContainsKey(target.Name) =>
                $"照らす先 {target} の行が表に無い",
            _ => null,
        };

    /// <summary>照らす先が範囲の名前でその水準を作る・流すか</summary>
    private static bool Creates(
        LevelTarget target,
        string rangeTarget,
        IReadOnlyList<LevelRef> with,
        LevelTargetSources sources
    )
    {
        switch (target.Kind)
        {
            case LevelTargetKind.Generated:
            {
                if (
                    !sources.BoundTables.TryGetValue(target.Source, out var table)
                    || !table.Targets.Contains(rangeTarget)
                )
                {
                    return false;
                }

                var levels = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    [target.Name] = target.Level!,
                };

                // 交差の相手は全部をこの表で掛けられるときだけ照らす（掛けられない表では、相手を名指しした組を照らしたことにならない）
                foreach (var pair in with)
                {
                    if (!HasLevel(table.Dimensions, pair.Factor, pair.Level))
                    {
                        return false;
                    }

                    if (pair.Factor != target.Name)
                    {
                        levels[pair.Factor] = pair.Level;
                    }
                }

                return table.CreatesLevels(rangeTarget, levels);
            }

            case LevelTargetKind.Fuzz:
                // 総当たりの形は交差の相手を掛けて照らせないので、相手を名指しした答えでは通さない
                return with.Count == 0 && sources.FuzzShapeRequired(target.Name, rangeTarget);

            case LevelTargetKind.Row:
                // 決まった形の行も交差の相手を掛けて照らせないので、相手を名指しした答えでは通さない
                return with.Count == 0
                    && sources.RowTables.TryGetValue(target.Source, out var rows)
                    && rows.TryGetValue(target.Name, out var targets)
                    && targets.Contains(rangeTarget);

            default:
                return false;
        }
    }
}
