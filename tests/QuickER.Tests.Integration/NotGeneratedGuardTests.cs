using System.IO;
using AwesomeAssertions;
using QuickER.Tests.Integration.GeneratedRuntime;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration;

/// <summary>
/// Integration の生成器の作らない形の宣言（<see cref="NotGeneratedDeclaration"/>）の照合：宣言の構造と、Integration の台帳の種を使うエンジンの
/// 部分がどれも宣言を持つこと
/// </summary>
/// <remarks>
/// 受け持つ守りの照合（影響の地図の名前・テストの名前・行 Id）は QuickER.Tests の <c>NotGeneratedGuardTests</c> が、Compile のリンクで入れた
/// Integration の宣言について行う（照合の関数と地図は QuickER.Tests にしか無い）。
/// </remarks>
public sealed class NotGeneratedGuardTests
{
    /// <summary>
    /// このアセンブリの宣言（QuickER.Tests の DslFuzz・NameFuzz の宣言をリンクで含む。機能 × 実装先の行列の照合と描画も使う）
    /// </summary>
    internal static IReadOnlyList<NotGeneratedDeclaration> Declarations { get; } =
    [
        .. NotGeneratedGuard
            .InAssembly(typeof(NotGeneratedGuardTests).Assembly)
            .Select(found => found.Declaration),
    ];

    [Fact(DisplayName = "[作らない形] Integration の宣言は 1 つ以上あり、構造の問題が無い")]
    public void Declarations_AreWellFormed()
    {
        Declarations.Should().NotBeEmpty("宣言を反射で見つけること");
        NotGeneratedGuard.Verify(
            "作らない形の宣言が整っていない",
            NotGeneratedGuard.Problems(Declarations)
        );
    }

    /// <summary>
    /// 値の束縛の生成の表の実装先ごとの除外（<see cref="TranslatorParityBindingRows.TargetExclusions"/>）と、その対の作らない形の宣言
    /// （<see cref="TranslatorParityBindingRowsNotGenerated.TargetExclusionShapes"/>）が 1 対 1 であることを検証する
    /// </summary>
    /// <remarks>
    /// <para>
    /// 除外があって宣言が無いと、派生が行を黙って流さないまま行列のセルに作らない形が出ない。宣言があって除外が無いと、宣言が外したと書く行を
    /// 派生が流し続ける。除外の実装先の集合は宣言のセルの集合とそろい、少なくとも 1 行を外す。
    /// </para>
    /// </remarks>
    [Fact(
        DisplayName = "[作らない形] 値の束縛の生成の表の実装先ごとの除外と、その作らない形の宣言は 1 対 1"
    )]
    public void BindingTargetExclusions_MatchDeclarations() =>
        TargetExclusionProblems(
                TranslatorParityBindingRows.TargetExclusions,
                TranslatorParityBindingRowsNotGenerated.TargetExclusionShapes,
                TranslatorParityBindingRowsNotGenerated.Declaration
            )
            .Should()
            .BeEmpty();

    /// <summary>除外と宣言の食い違い（無ければ空）</summary>
    /// <param name="exclusions">実装先ごとの除外</param>
    /// <param name="shapes">対の作らない形の宣言</param>
    /// <param name="declaration">生成の表の作らない形の宣言の全体</param>
    private static IReadOnlyList<string> TargetExclusionProblems(
        IReadOnlyList<TranslatorParityBindingTargetExclusion> exclusions,
        IReadOnlyList<NotGeneratedShape> shapes,
        NotGeneratedDeclaration declaration
    )
    {
        var problems = new List<string>();

        foreach (var exclusion in exclusions)
        {
            var shape = shapes.SingleOrDefault(shape => shape.Id == exclusion.DeclarationId);

            if (shape is null)
            {
                problems.Add(
                    $"除外 {exclusion.DeclarationId}（{string.Join(", ", exclusion.Targets)}）に対の宣言が無い"
                );
                continue;
            }

            var expectedCells = exclusion
                .Targets.Select(target => new NotGeneratedCell(
                    "TranslatorParity",
                    target.ToString()
                ))
                .ToHashSet();

            if (
                expectedCells.Count == 0
                || shape.Cells.Count != expectedCells.Count
                || !expectedCells.SetEquals(shape.Cells)
            )
            {
                problems.Add(
                    $"宣言 {shape.Id} のセル（{string.Join(", ", shape.Cells)}）が除外の実装先（{string.Join(", ", exclusion.Targets)}）のセルとそろわない"
                );
            }

            if (!TranslatorParityBindingRows.AllRows.Any(exclusion.Applies))
            {
                problems.Add($"除外 {exclusion.DeclarationId} が生成の表の行を 1 行も外さない");
            }
        }

        foreach (var shape in shapes)
        {
            if (exclusions.Count(exclusion => exclusion.DeclarationId == shape.Id) != 1)
            {
                problems.Add($"宣言 {shape.Id} に対の除外がちょうど 1 つ無い");
            }

            if (!declaration.Shapes.Contains(shape))
            {
                problems.Add($"宣言 {shape.Id} が生成の表の作らない形の宣言に入っていない");
            }
        }

        return problems;
    }

    [Fact(
        DisplayName = "[作らない形] Integration の台帳の種を使うエンジンの部分は、どれも宣言を持つ"
    )]
    public void SeedUsingParts_HaveDeclarations()
    {
        var seedUsing = NotGeneratedGuard.SeedUsingParts(
            EngineRegistry.All,
            NotGeneratedGuard.SourceReader(EngineRepository.Root())
        );

        seedUsing.Should().Contain(ProtectionNames.EnginePart(EngineIds.SyncPlan, "Fuzz"));
        NotGeneratedGuard
            .UndeclaredParts(Declarations, seedUsing)
            .Should()
            .BeEmpty(
                "種を使うエンジンの部分は生成器の作らない形の宣言を持つ（{生成器}NotGenerated.cs を足す）"
            );
    }
}
