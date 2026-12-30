using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の公開の口の全部に、総当たりの手か、無い理由があることを検証するテストクラス</summary>
/// <remarks>
/// ランタイムか生成コードに公開の口を足すと、宣言（<see cref="PlEntrances.Declarations"/>）が無いので赤になる。総当たりから手を
/// 外しても、その手を名指す宣言が赤になる。
/// </remarks>
public sealed class EditModelPlaceEntranceTests(ITestOutputHelper output)
{
    /// <summary>公開の口と宣言が過不足なく対応し、宣言した手をどれかの列が流す</summary>
    [Fact(DisplayName = "EditModel の公開の口: どの口にも総当たりの手か、無い理由がある")]
    public void Entrances_AreDeclared()
    {
        var entrances = PlEntrances.Collect();
        output.WriteLine(
            $"口 {entrances.Count} 個・手がある {PlEntrances.Declarations.Count(item => item.Hands.Count > 0)} 個・"
                + $"作らない {PlEntrances.Declarations.Count(item => item.Guard is not null)} 個"
        );

        NotGeneratedGuard.Verify(
            "EditModel の公開の口と総当たりの手の宣言が合わない",
            PlEntrances.Problems(entrances, PlEntrances.Declarations, PlEntrances.UsedHands())
        );
    }

    /// <summary>宣言を 1 つ外す・実在しない口を足す・出来事の欄を空にする・流さない手を名指すと、その口を名指す問題が 1 件出る</summary>
    [Fact(DisplayName = "EditModel の公開の口: 宣言を 1 つ崩すと、その口を名指して赤になる")]
    public void BrokenDeclaration_IsNamed()
    {
        var entrances = PlEntrances.Collect();
        var declarations = PlEntrances.Declarations;
        IReadOnlySet<Enum> used = declarations.SelectMany(item => item.Hands).ToHashSet();

        foreach (var item in declarations)
        {
            // 1 つの口だけが起こす出来事は、その口の宣言を外すと、どの口も起こさない出来事としても出る
            var problem = Assert.Single(
                PlEntrances.Problems(entrances, [.. declarations.Except([item])], used),
                problem => !problem.StartsWith("どの口も起こさない出来事", StringComparison.Ordinal)
            );
            Assert.Contains(item.Entrance, problem, StringComparison.Ordinal);
        }

        Assert.Contains(
            "実在しない口の宣言: NoSuchEntrance",
            PlEntrances.Problems(
                entrances,
                [.. declarations, declarations[0] with { Entrance = "NoSuchEntrance" }],
                used
            )
        );
        var mark = declarations.Single(item => item.Entrance == "EditModelBaseCore.BeginEdit()");
        var withoutEvent = PlEntrances.Problems(
            entrances,
            [.. declarations.Except([mark]), mark with { Events = [] }],
            used
        );
        Assert.Contains(
            withoutEvent,
            problem =>
                problem.StartsWith("出来事の欄が空", StringComparison.Ordinal)
                && problem.Contains(mark.Entrance, StringComparison.Ordinal)
        );
        Assert.Contains($"どの口も起こさない出来事: {PlEvent.EditBegun}", withoutEvent);

        Assert.Contains(
            PlEntrances.Problems(
                entrances,
                declarations,
                used.Where(hand => !hand.Equals(PlOp.RemoveRange)).ToHashSet()
            ),
            problem => problem.Contains("PlOp.RemoveRange", StringComparison.Ordinal)
        );
    }
}
