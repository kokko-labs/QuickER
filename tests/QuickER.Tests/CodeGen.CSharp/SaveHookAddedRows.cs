using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Runtime;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>足した行に、ほかのフックが返す答え</summary>
internal enum HookAnswer
{
    Proceed,
    Skip,
    Throw,
}

/// <summary>フックが足す行の形</summary>
/// <param name="State">足す行の印（更新・削除は、グラフに無い保存済みの行）</param>
/// <param name="Answer">足した行に、ほかのフックが返す答え</param>
/// <param name="AnswersFirst">答えるフックを、足すフックより先に登録するか</param>
/// <param name="RequiresAll">保存がすべての操作を必須にするか</param>
internal sealed record HookAddedRow(
    RowState State,
    HookAnswer Answer,
    bool AnswersFirst,
    bool RequiresAll
)
{
    /// <summary>飛ばすフックが渡す理由</summary>
    public const string SkipReason = "not-now";

    public override string ToString() =>
        $"足す行 {State}・ほかのフックは{(AnswersFirst ? "先に" : "後で")} {Answer}{(RequiresAll ? "・全部必須" : "")}";
}

/// <summary>Save フックが子を足し、その行にほかのフックが答える形の総当たり</summary>
/// <remarks>
/// <para>
/// 足す時点・操作・場所は <see cref="SaveHookGrid"/> の、子を足す手と同じ（隣の行は、消す先の値を取る形で、足した行へは届かない）。そこへ、足す行の印 × ほかのフックの答え ×
/// 登録の順 × すべての操作を必須にするかを掛ける。新しい行を足してほかのフックが通す形は、元の網が流す。
/// </para>
/// <para>
/// 足す行の外部キーは親のキーを入れておく（空のまま足した子にキーが入るかは、元の網が見る）。組は決まっていて、種を使わない。
/// </para>
/// </remarks>
internal static class SaveHookAddedRows
{
    /// <summary>エンジンの部分の名前</summary>
    public const string Part = "SaveHookAddedRows";

    private const string StateFactor = "AddedState";
    private const string AnswerFactor = "Answer";
    private const string OrderFactor = "Order";
    private const string RequiredFactor = "RequireAll";

    /// <summary>元の網と共有する因子の名前（手はどれも子を足す手）</summary>
    private static readonly string[] SharedFactors =
    [
        "Timing",
        "Operation",
        "Target",
        "Place",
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
                        [.. factor.Levels.Where(level => IsReached(factor.Name, level.Name))],
                        factor.Description
                    )),
                new(
                    StateFactor,
                    [
                        .. new[] { RowState.Added, RowState.Updated, RowState.Removed }.Select(
                            state => new Level(state.ToString())
                        ),
                    ],
                    "足す行の印"
                ),
                new(
                    AnswerFactor,
                    [.. Enum.GetNames<HookAnswer>().Select(name => new Level(name))],
                    "足した行への、ほかのフックの答え"
                ),
                new(OrderFactor, [new("True"), new("False")], "答えるフックを先に登録するか"),
                new(RequiredFactor, [new("True"), new("False")], "すべての操作を必須にするか"),
            ],
            [
                new FactorGroup(StateFactor, AnswerFactor, "Place"),
                new FactorGroup(StateFactor, AnswerFactor, "Operation"),
            ],
            IsValid
        );

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.GeneratedRuntime,
            Part,
            "Save フックの足した行に、ほかのフックが答える形（足す行の印 × 答え × 登録の順 × 全部必須 × 時点と場所）",
            Table,
            ScenarioCount: 0,
            [
                "tests/QuickER.Tests/CodeGen.CSharp/SaveHookAddedRowsTests.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/SaveHookAddedRowsJudge.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/SaveHookAddedRows.cs",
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
            .Moves()
            .Where(move =>
                move
                    is {
                        Move: HookMove.AddChild,
                        Timing: not HookTiming.ByHand,
                        Neighbour: HookNeighbour.None
                    }
            )
            .SelectMany(
                (move, moveIndex) =>
                    Forms(move.Timing)
                        .Select(
                            (form, formIndex) =>
                                Shaped(move, form, moveIndex * 7 + formIndex * 3 + formIndex / 16)
                        )
            );

    /// <summary>組の割り当て</summary>
    public static IReadOnlyDictionary<string, string> Assign(HookCase hookCase)
    {
        var added = hookCase.Added!;

        return SaveHookGridDimensions
            .Assign(hookCase)
            .Where(pair => SharedFactors.Contains(pair.Key))
            .Append(new(StateFactor, added.State.ToString()))
            .Append(new(AnswerFactor, added.Answer.ToString()))
            .Append(new(OrderFactor, added.AnswersFirst.ToString()))
            .Append(new(RequiredFactor, added.RequiresAll.ToString()))
            .ToDictionary();
    }

    /// <summary>足す行の形（すべての操作を必須にする形は、飛ばす答えを Before が見る組でだけ意味を持つ）</summary>
    private static IEnumerable<HookAddedRow> Forms(HookTiming timing) =>
        from requiresAll in new[] { false, true }
        from answer in Enum.GetValues<HookAnswer>()
        from state in new[] { RowState.Added, RowState.Updated, RowState.Removed }
        from answersFirst in new[] { true, false }
        where !requiresAll || (answer == HookAnswer.Skip && timing == HookTiming.Before)
        where answer != HookAnswer.Proceed || state != RowState.Added
        select new HookAddedRow(state, answer, answersFirst, requiresAll);

    private static HookCase Shaped(HookCase move, HookAddedRow form, int index)
    {
        var shaped = SaveHookGrid.WithShape(move, HookShape.All[index % 16]) with { Added = form };

        // 消す子を配列で持つ保存は、書く前に断られる
        return form.State == RowState.Removed
            ? shaped with
            {
                Shape = shaped.Shape with { Array = false },
            }
            : shaped;
    }

    /// <summary>子を足す手が届く水準か（子は子を持たず、フックの外の手は元の網が流す）</summary>
    private static bool IsReached(string factor, string level) =>
        SaveHookGridDimensions.IsValid(
            new Dictionary<string, string>
            {
                ["Move"] = nameof(HookMove.AddChild),
                [factor] = level,
            }
        ) && level is not (nameof(HookTiming.ByHand) or "no-hook");

    private static bool IsValid(IReadOnlyDictionary<string, string> levels)
    {
        var shared = levels
            .Where(pair => SharedFactors.Contains(pair.Key))
            .Append(new("Move", nameof(HookMove.AddChild)))
            .ToDictionary();
        var answer = levels.GetValueOrDefault(AnswerFactor);
        var state = levels.GetValueOrDefault(StateFactor);
        var isRequired = levels.GetValueOrDefault(RequiredFactor) == "True";

        // フックの当たる行自身へ足すとき、先の印はフックの操作の印になり、変更なしにはならない
        return SaveHookGridDimensions.IsValid(shared)
            && !(
                shared.GetValueOrDefault("Place") == nameof(HookPlace.SelfRoot)
                && shared.GetValueOrDefault("Target") == nameof(RowState.Unchanged)
            )
            && !(answer == nameof(HookAnswer.Proceed) && state == nameof(RowState.Added))
            && !(isRequired && answer is not (null or nameof(HookAnswer.Skip)))
            && !(isRequired && levels.GetValueOrDefault("Timing") == nameof(HookTiming.After))
            && !(
                state == nameof(RowState.Removed)
                && levels.GetValueOrDefault("Collection") == "array"
            );
    }
}
