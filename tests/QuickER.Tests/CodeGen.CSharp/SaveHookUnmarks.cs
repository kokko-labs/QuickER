using System.Collections.Generic;
using System.Linq;
using QuickER.Runtime;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>印を外した行に、保存がすること</summary>
internal enum UnmarkOutcome
{
    /// <summary>外したことは効かず、印のとおりに書く</summary>
    WritesAsMarked,

    /// <summary>書かれないのに変更なしになるので、断って何も書かない</summary>
    Refuses,

    /// <summary>行を消さずに残す（保存の前に外したのと同じ）</summary>
    KeepsRow,
}

/// <summary>Save フックが <see cref="EntityBaseCore.MarkUnchanged"/> で行の印を外す形の総当たり</summary>
/// <remarks>
/// 時点・操作・場所・隣の行と、組み立ててはいけない組は <see cref="SaveHookGrid"/> と同じ。先は印のある行（新しい・更新・削除）だけで、
/// フックが当たる行自身の印を外す組には、その行を飛ばす答えも掛ける。組は決まっていて、種を使わない。
/// </remarks>
internal static class SaveHookUnmarks
{
    /// <summary>エンジンの部分の名前</summary>
    public const string Part = "SaveHookUnmarks";

    private const string SkipFactor = "Skip";

    /// <summary>元の網と共有する因子の名前（手はどれも印を外す手）</summary>
    private static readonly string[] SharedFactors =
    [
        "Timing",
        "Operation",
        "Target",
        "Place",
        "Neighbour",
        "Equality",
        "ForeignKey",
        "DeleteRule",
        "Collection",
    ];

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.GeneratedRuntime,
            [
                .. SaveHookGridDimensions
                    .Table.Factors.Where(factor => SharedFactors.Contains(factor.Name))
                    .Select(factor => new Factor(
                        factor.Name,
                        [
                            .. factor.Levels.Where(level =>
                                IsValid(
                                    new Dictionary<string, string> { [factor.Name] = level.Name }
                                )
                            ),
                        ],
                        factor.Description
                    )),
                new(
                    SkipFactor,
                    [new("True"), new("False")],
                    "印を外したフックが、その行を飛ばすか"
                ),
            ],
            [
                new FactorGroup("Operation", "Place", "Target"),
                new FactorGroup("Timing", "Place", "Target"),
            ],
            IsValid
        );

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.GeneratedRuntime,
            Part,
            "Save フックが行の印を外す形（外す印 × 操作 × 場所 × 隣の行 × その行を飛ばすか）",
            Table,
            ScenarioCount: 0,
            [
                "tests/QuickER.Tests/CodeGen.CSharp/SaveHookUnmarksTests.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/SaveHookUnmarks.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/SaveHookGrid.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/SaveHookGridWorld.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/KnownSpread.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/SaveHookGridNotGenerated.cs",
            ],
            SaveHookGridDimensions.Descriptor.Covers
        );

    /// <summary>全部の組</summary>
    public static IEnumerable<HookCase> All() =>
        SaveHookGrid
            .Moves([HookMove.Unmark])
            .SelectMany(move =>
                move is { IsSelf: true, Timing: HookTiming.Before }
                    ? new[] { move, move with { Skips = true } }
                    : [move]
            )
            .Select((move, index) => SaveHookGrid.WithShape(move, HookShape.All[index * 7 % 16]));

    /// <summary>組の割り当て</summary>
    public static IReadOnlyDictionary<string, string> Assign(HookCase hookCase) =>
        SaveHookGridDimensions
            .Assign(hookCase)
            .Where(pair => SharedFactors.Contains(pair.Key))
            .Append(new(SkipFactor, hookCase.Skips.ToString()))
            .ToDictionary();

    /// <summary>印を外した行に、保存がするはずのこと</summary>
    /// <remarks>
    /// Before は、新しい行と更新する行をグラフの順に、続いて削除する行を子から聞く。もう聞いた行の印を外しても、聞いたとおりに書く。
    /// まだ聞いていない行は、削除の印なら残し、書く印なら（値が黙って失われるので）断る。
    /// </remarks>
    public static UnmarkOutcome ExpectedOf(HookCase hookCase)
    {
        var isRemoval = hookCase.Target == RowState.Removed;

        if (hookCase.Timing == HookTiming.After)
        {
            return UnmarkOutcome.WritesAsMarked;
        }

        if (hookCase.Skips)
        {
            return isRemoval ? UnmarkOutcome.KeepsRow : UnmarkOutcome.Refuses;
        }

        if (!hookCase.DeletesTarget)
        {
            return hookCase.IsPassed ? UnmarkOutcome.WritesAsMarked : UnmarkOutcome.Refuses;
        }

        // 削除のフックは子から順に走る。消す親の印は、その下の行を聞き始めた時に決まるので、子のフックが外しても効かない
        var isAsked =
            hookCase.Operation == SaveOperation.Delete
            && hookCase.Place
                is HookPlace.SelfRoot
                    or HookPlace.SelfChild
                    or HookPlace.Child
                    or HookPlace.Parent
                    or HookPlace.EarlierSibling
                    or HookPlace.EarlierRoot;
        return isAsked ? UnmarkOutcome.WritesAsMarked : UnmarkOutcome.KeepsRow;
    }

    private static bool IsValid(IReadOnlyDictionary<string, string> levels)
    {
        var shared = levels
            .Where(pair => SharedFactors.Contains(pair.Key))
            .Append(new("Move", nameof(HookMove.Unmark)))
            .ToDictionary();

        // 主キーを取られる行は消す子で、消す子を配列で持つ保存は、書く前に断られる
        var isArrayOfTakenKey =
            levels.GetValueOrDefault("Collection") == "array"
            && levels.GetValueOrDefault("Neighbour")
                is nameof(HookNeighbour.TakesKeyAhead)
                    or nameof(HookNeighbour.TakesKeyBehind);

        return SaveHookGridDimensions.IsValid(shared)
            && !isArrayOfTakenKey
            && !(
                levels.GetValueOrDefault(SkipFactor) == "True"
                && (
                    levels.GetValueOrDefault("Timing") == nameof(HookTiming.After)
                    || levels.GetValueOrDefault("Place")
                        is not (null or nameof(HookPlace.SelfRoot) or nameof(HookPlace.SelfChild))
                )
            );
    }
}
