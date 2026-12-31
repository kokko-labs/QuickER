using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Runtime;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>Save フックが行を変える形の総当たりの次元表と台帳の行</summary>
internal static class SaveHookGridDimensions
{
    /// <summary>エンジンの部分の名前</summary>
    public const string Part = "SaveHookMoves";

    private const string TimingFactor = "Timing";
    private const string MoveFactor = "Move";
    private const string OperationFactor = "Operation";
    private const string TargetFactor = "Target";
    private const string PlaceFactor = "Place";
    private const string NeighbourFactor = "Neighbour";
    private const string EqualityFactor = "Equality";
    private const string ForeignKeyFactor = "ForeignKey";
    private const string DeleteRuleFactor = "DeleteRule";
    private const string CollectionFactor = "Collection";
    private const string NoHook = "no-hook";
    private const string ArrayLevel = "array";

    /// <summary>次元表（時点 × 手 × 場所・手 × 場所 × 先の操作は 3 因子の組まで網羅する）</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.GeneratedRuntime,
            [
                Of<HookTiming>(TimingFactor, "手を入れる時点"),
                new(
                    MoveFactor,
                    [.. SaveHookGrid.OwnMoves.Select(move => new Level(move.ToString()))],
                    "入れる手"
                ),
                new(
                    OperationFactor,
                    [
                        .. Enum.GetNames<SaveOperation>().Select(name => new Level(name)),
                        new Level(NoHook),
                    ],
                    "フックが当たる行の操作"
                ),
                Of<RowState>(TargetFactor, "手を入れる先の行の操作"),
                Of<HookPlace>(PlaceFactor, "手を入れる先の場所"),
                Of<HookNeighbour>(NeighbourFactor, "先の隣にある行"),
                new(EqualityFactor, [new("reference"), new("key")], "子の等しさ"),
                new(ForeignKeyFactor, [new("not-null"), new("nullable")], "子の外部キー"),
                new(DeleteRuleFactor, [new("no-action"), new("cascade")], "削除の規則"),
                new(CollectionFactor, [new("list"), new(ArrayLevel)], "子を持つ型"),
            ],
            [
                new FactorGroup(TimingFactor, MoveFactor, PlaceFactor),
                new FactorGroup(MoveFactor, PlaceFactor, TargetFactor),
            ],
            IsValid
        );

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.GeneratedRuntime,
            Part,
            "Save フックが行を変える形（時点 × 手 × 操作 × 場所 × 隣の行・手で入れた形とほかの実装先と続けた保存を比べる）",
            Table,
            ScenarioCount: 0,
            [
                "tests/QuickER.Tests/CodeGen.CSharp/SaveHookGridTests.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/SaveHookGrid.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/SaveHookGridWorld.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/SaveHookGridJudge.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/SaveHookGridCauses.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/KnownSpread.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/SaveHookGridDimensions.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/SaveHookGridNotGenerated.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_02_Entities.scriban",
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban",
                "src/QuickER.Runtime",
                "src/QuickER.Runtime.Sqlite",
                "src/QuickER.Runtime.InMemory",
                "src/QuickER.Runtime.EntityFrameworkCore",
                "src/QuickER.Runtime.AspNetCore",
            ]
        );

    /// <summary>組の割り当て</summary>
    public static IReadOnlyDictionary<string, string> Assign(HookCase hookCase) =>
        new Dictionary<string, string>
        {
            [TimingFactor] = hookCase.Timing.ToString(),
            [MoveFactor] = hookCase.Move.ToString(),
            [OperationFactor] =
                hookCase.Timing == HookTiming.ByHand ? NoHook : hookCase.Operation.ToString(),
            [TargetFactor] = hookCase.Target.ToString(),
            [PlaceFactor] = hookCase.Place.ToString(),
            [NeighbourFactor] = hookCase.Neighbour.ToString(),
            [EqualityFactor] = hookCase.Shape.KeyEquality ? "key" : "reference",
            [ForeignKeyFactor] = hookCase.Shape.Optional ? "nullable" : "not-null",
            [DeleteRuleFactor] = hookCase.Shape.Cascade ? "cascade" : "no-action",
            [CollectionFactor] = hookCase.Shape.Array ? ArrayLevel : "list",
        };

    private static Factor Of<TEnum>(string name, string description)
        where TEnum : struct, Enum =>
        new(name, [.. Enum.GetNames<TEnum>().Select(level => new Level(level))], description);

    /// <summary>因子の組が起こり得るか</summary>
    public static bool IsValid(IReadOnlyDictionary<string, string> levels)
    {
        var timing = Read<HookTiming>(TimingFactor);
        var move = Read<HookMove>(MoveFactor);
        var target = Read<RowState>(TargetFactor);
        var place = Read<HookPlace>(PlaceFactor);
        var neighbour = Read<HookNeighbour>(NeighbourFactor);
        var operation = levels.GetValueOrDefault(OperationFactor);
        var isSelf = place is HookPlace.SelfRoot or HookPlace.SelfChild;
        var isChild =
            place
            is HookPlace.SelfChild
                or HookPlace.Child
                or HookPlace.EarlierSibling
                or HookPlace.LaterSibling;

        // フックを使わない組には、フックの当たる行が無い
        if (
            move == HookMove.Unmark
            && (target == RowState.Unchanged || timing == HookTiming.ByHand || operation == NoHook)
        )
        {
            return false;
        }

        if (timing is not null && operation is not null)
        {
            if ((timing == HookTiming.ByHand) != (operation == NoHook))
            {
                return false;
            }
        }

        if ((timing == HookTiming.ByHand || operation == NoHook) && place is not null && !isSelf)
        {
            return false;
        }

        // 子は、それより下の行を持たない
        if (move == HookMove.AddChild && isChild)
        {
            return false;
        }

        // フックの当たる行自身が先なら、先の操作はフックの操作と同じになる
        if (
            isSelf
            && target is { } state
            && operation is not (null or NoHook)
            && state != SaveHookGrid.StateOf(Enum.Parse<SaveOperation>(operation))
        )
        {
            return false;
        }

        if (
            isSelf
            && target == RowState.Unchanged
            && timing is HookTiming.Before or HookTiming.After
        )
        {
            return false;
        }

        // 消す親の下で当たるのは、削除のフックだけ
        if (
            place == HookPlace.Parent
            && target == RowState.Removed
            && operation is not (null or nameof(SaveOperation.Delete))
        )
        {
            return false;
        }

        if (neighbour is null or HookNeighbour.None)
        {
            return true;
        }

        // 隣の行は、先の行が消えて空くものを取る
        if (
            target == RowState.Added
            || (move is not (null or HookMove.Remove) && target is not (null or RowState.Removed))
        )
        {
            return false;
        }

        return neighbour switch
        {
            HookNeighbour.TakesKeyAhead or HookNeighbour.TakesKeyBehind => (
                place is null || isChild
            )
                && move != HookMove.AddChild,
            HookNeighbour.ChildMovesAhead or HookNeighbour.ChildMovesBehind => !isChild,
            _ => true,
        };

        TEnum? Read<TEnum>(string factor)
            where TEnum : struct, Enum =>
            levels.TryGetValue(factor, out var level) ? Enum.Parse<TEnum>(level) : null;
    }
}
