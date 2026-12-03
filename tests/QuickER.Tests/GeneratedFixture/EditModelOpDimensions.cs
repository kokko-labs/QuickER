using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の操作の列のエンジンの次元表・網羅しない組・台帳の行</summary>
/// <remarks>
/// <para>
/// 因子は群・段 1 の 1 手目と 2 手目・段 2・段 3。（群, 1 手目, 2 手目）を 3 因子の組まで網羅する（群ごとの順序つきの手の組）。
/// 段 4 の戻しは受け入れの後の形で決まるので因子に入れない（生成器が判定役に聞いて足す）。
/// </para>
/// <para>
/// <c>isValid</c> には型として呼べない組だけを書く。呼べるが作らない組は、作らない形の宣言
/// （<see cref="EditModelOpSequenceNotGenerated"/>）の Id ごとの規則（<see cref="ExclusionOf"/>）で外し、網羅しない組の一覧
/// （<see cref="GapsFor"/>）はその規則から作る（どの完成した割り当ても規則で外れる組だけを載せる）。
/// </para>
/// </remarks>
internal static class EditModelOpDimensions
{
    /// <summary>群の因子</summary>
    public const string GroupFactor = "Group";

    /// <summary>段 1 の 1 手目の因子</summary>
    public const string Move1Factor = "Move1";

    /// <summary>段 1 の 2 手目の因子</summary>
    public const string Move2Factor = "Move2";

    /// <summary>段 2 の因子</summary>
    public const string Stage2Factor = "Stage2";

    /// <summary>段 3 の因子</summary>
    public const string AcceptFactor = "Accept";

    /// <summary>エンジンの部分の名前</summary>
    public const string Part = "EditModelOps";

    /// <summary>コレクションの群の 1 手目のうち、対象をコレクションから外す手（置き換えに要るインデクサの位置が無くなる）</summary>
    private static readonly HashSet<string> TakesTargetOff = new(StringComparer.Ordinal)
    {
        "RM",
        "RP",
        "CL",
        "BR",
    };

    /// <summary>段 2 の行を変える手の水準</summary>
    private static readonly HashSet<string> MutatingStage2 = new(StringComparer.Ordinal)
    {
        "A-ED",
        "A-MR",
        "A-RM",
        "B-ED",
        "B-MR",
        "B-RM",
    };

    /// <summary>群（次元表の水準の順）</summary>
    public static IReadOnlyList<EmGroup> Groups => EditModelOpGroups.All;

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } = BuildTable();

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.GeneratedRuntime,
            Part,
            "EditModel の操作の列（段 1〜4 の手の全積・インメモリ・判定役は画面の意図のモデル）",
            Table,
            ScenarioCount: 0,
            [
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpSequenceTests.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpSequenceNotGenerated.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpKnownFailures.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpDimensions.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpSequence.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpOracle.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpRunner.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpGroups.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpWorlds.QueryFixture.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpWorlds.ConcurrencyFixture.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpWorlds.InMemoryFixture.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban",
                "src/QuickER.Runtime",
            ]
        );

    /// <summary>作らない形の規則：割り当て（全因子）が呼べるが作らない組なら、作らない形の宣言の Id を返す（作るなら null）</summary>
    /// <param name="assignment">割り当て（全因子）</param>
    public static string? ExclusionOf(IReadOnlyDictionary<string, string> assignment)
    {
        var group = Groups.Single(group => group.Id == assignment[GroupFactor]);
        var move1 = assignment[Move1Factor];
        var move2 = assignment[Move2Factor];

        if (
            group.TargetKind == EmTargetKind.Element
            && (move1 == "RS" || (move2 == "RS" && !TakesTargetOff.Contains(move1)))
        )
        {
            return "restore-while-in-collection";
        }

        if (
            group.HasParentMove
            && ((move1 == "CL" && move2 == "PR") || (move1 == "PR" && move2 == "CL"))
        )
        {
            return "deleted-parent-with-released-children";
        }

        if (
            assignment[AcceptFactor] == nameof(EmAccept.AcceptChanges)
            && MutatingStage2.Contains(assignment[Stage2Factor])
        )
        {
            return "accept-changes-after-later-change";
        }

        return null;
    }

    /// <summary>
    /// 群の網羅しない組の一覧（群を固定した網羅すべき組のうち、型として呼べてどれかの完成した割り当てが作られる組を除いたもの。
    /// 項目の指摘の番号は外した規則の作らない形の Id）
    /// </summary>
    /// <param name="group">群</param>
    public static IReadOnlyList<CoverageGapEntry> GapsFor(EmGroup group)
    {
        var fixedLevels = FixedLevels(group);
        var required = Table
            .RequiredPairs(fixedLevels)
            .Concat(Table.RequiredTriples(fixedLevels))
            .Distinct()
            .ToList();
        var covered = new HashSet<string>(StringComparer.Ordinal);
        var excludedBy = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        foreach (var assignment in FullAssignments(group))
        {
            var exclusion = ExclusionOf(assignment);

            foreach (var tuple in required.Where(tuple => tuple.IsContainedIn(assignment)))
            {
                if (exclusion is null)
                {
                    covered.Add(tuple.Key);
                }
                else
                {
                    if (!excludedBy.TryGetValue(tuple.Key, out var ids))
                    {
                        ids = new HashSet<string>(StringComparer.Ordinal);
                        excludedBy[tuple.Key] = ids;
                    }

                    ids.Add(exclusion);
                }
            }
        }

        var shapes = EditModelOpSequenceNotGenerated.Declaration.Shapes.ToDictionary(
            shape => shape.Id,
            StringComparer.Ordinal
        );
        var gaps = new List<CoverageGapEntry>();

        foreach (var tuple in required.Where(tuple => !covered.Contains(tuple.Key)))
        {
            var ids = excludedBy[tuple.Key].Order(StringComparer.Ordinal).ToList();
            var finding = string.Join("+", ids);
            var reason =
                "作らない形の宣言 EditModelOpSequenceNotGenerated の "
                + string.Join("・", ids.Select(id => $"{id}（{shapes[id].Shape}）"));
            var items = tuple.Items.ToArray();
            var pending = ids.Select(id => shapes[id])
                .FirstOrDefault(shape => shape.Kind == KnownKind.Pending);

            gaps.Add(
                pending is null
                    ? CoverageGap.AcceptedTuple(group.Id, finding, reason, items)
                    : CoverageGap.Tuple(group.Id, finding, pending.FixedIn!, reason, items)
            );
        }

        return gaps;
    }

    /// <summary>群を固定する水準</summary>
    /// <param name="group">群</param>
    public static IReadOnlyDictionary<string, string> FixedLevels(EmGroup group) =>
        new Dictionary<string, string>(StringComparer.Ordinal) { [GroupFactor] = group.Id };

    /// <summary>群の、型として呼べる全部の割り当て（全因子）</summary>
    private static IEnumerable<IReadOnlyDictionary<string, string>> FullAssignments(EmGroup group)
    {
        var moves = Table.Factor(Move1Factor).Levels.Select(level => level.Name).ToList();
        var stage2 = Table.Factor(Stage2Factor).Levels.Select(level => level.Name).ToList();
        var accepts = Table.Factor(AcceptFactor).Levels.Select(level => level.Name).ToList();

        foreach (var move1 in moves)
        {
            foreach (var move2 in moves)
            {
                foreach (var point in stage2)
                {
                    foreach (var accept in accepts)
                    {
                        var assignment = new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            [GroupFactor] = group.Id,
                            [Move1Factor] = move1,
                            [Move2Factor] = move2,
                            [Stage2Factor] = point,
                            [AcceptFactor] = accept,
                        };

                        if (Table.IsValid(assignment))
                        {
                            yield return assignment;
                        }
                    }
                }
            }
        }
    }

    /// <summary>次元表を作る</summary>
    private static DimensionTable BuildTable()
    {
        var moveLevels = new[]
        {
            EmMove.None,
            EmMove.Edit,
            EmMove.MarkRemoved,
            EmMove.Remove,
            EmMove.Replace,
            EmMove.Restore,
            EmMove.Clear,
            EmMove.BeginEditCancel,
            EmMove.BeginRemoveCancel,
            EmMove.RemoveParent,
            EmMove.Detach,
            EmMove.BeginDetachCancel,
        }
            .Select(move => new Level(EditModelOpVocabulary.LevelOf(move)))
            .ToList();
        var stage2Levels = EditModelOpSequence
            .Stage2Options.Select(option => new Level(
                EditModelOpVocabulary.Stage2LevelOf(option.Point, option.Move)
            ))
            .ToList();

        return new DimensionTable(
            EngineIds.GeneratedRuntime,
            [
                new Factor(
                    GroupFactor,
                    Groups.Select(group => new Level(group.Id)).ToList(),
                    "世界 × 対象 × 行の出どころ"
                ),
                new Factor(Move1Factor, moveLevels, "段 1（組み立ての前）の 1 手目"),
                new Factor(Move2Factor, moveLevels, "段 1 の 2 手目"),
                new Factor(
                    Stage2Factor,
                    stage2Levels,
                    "段 2（A＝組み立てと保存の間・F＝保存が投げた後と組み立て直しの間・B＝保存と受け入れの間）の手"
                ),
                new Factor(
                    AcceptFactor,
                    Enum.GetValues<EmAccept>()
                        .Select(accept => new Level(accept.ToString()))
                        .ToList(),
                    "段 3 の受け入れ"
                ),
            ],
            [new FactorGroup(GroupFactor, Move1Factor, Move2Factor)],
            IsCallable
        );
    }

    /// <summary>型として呼べる割り当てか（原理的に起こり得ない組だけを偽にする）</summary>
    private static bool IsCallable(IReadOnlyDictionary<string, string> assignment)
    {
        assignment.TryGetValue(GroupFactor, out var groupId);
        assignment.TryGetValue(Move1Factor, out var move1);
        assignment.TryGetValue(Move2Factor, out var move2);

        // 表現：手が 1 つの列は 2 手目を none にする（1 手目が none で 2 手目がある割り当ては列を表さない）
        if (move1 == "none" && move2 is not null && move2 != "none")
        {
            return false;
        }

        var group = groupId is null ? null : Groups.Single(group => group.Id == groupId);

        // 群の対象の形に無い手は呼べない（インデクサ・Clear・Remove はコレクションだけ、null の代入は単一の子だけ、親を外すのは孫だけ）
        var candidates = group is null ? Groups : [group];

        if (
            !candidates.Any(candidate =>
                HasMove(candidate, move1)
                && HasMove(candidate, move2)
                && !(
                    candidate.TargetKind == EmTargetKind.Element
                    && move2 == "RP"
                    && move1 is not null
                    && TakesTargetOff.Contains(move1)
                )
            )
        )
        {
            // 置き換え（インデクサ）は対象がコレクションにあるときだけ呼べる（位置が要る）
            return false;
        }

        return true;
    }

    /// <summary>群の段 1 の語彙に手があるか（none と、割り当てに無い因子は真）</summary>
    private static bool HasMove(EmGroup group, string? level) =>
        level is null
        || level == "none"
        || group.Stage1Vocabulary.Any(move => EditModelOpVocabulary.LevelOf(move) == level);
}
