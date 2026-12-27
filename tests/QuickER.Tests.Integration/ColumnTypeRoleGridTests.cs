using AwesomeAssertions;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;
using QuickER.Tests.Integration.GeneratedRuntime;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration;

/// <summary>
/// 列の型 × 列の役割の組を保存先で動かす段の、組の割り当て（<see cref="ColumnTypeRoleCells"/>）と宣言がそろっていることを検証するテストクラス
/// </summary>
/// <remarks>実装先の担当を持たないので、行列の走査（<c>GeneratedRuntime</c> の名前空間）の外に置く。</remarks>
public sealed class ColumnTypeRoleGridTests
{
    /// <summary>流す組は、次元表の網羅すべき組をすべて含む</summary>
    [Fact(DisplayName = "[ColumnTypeRole] 普段と夜間に流す組は、次元表の網羅すべき組をすべて含む")]
    public void Coverage_MatchesGaps()
    {
        var counter = new CoverageCounter(ColumnTypeRoleDimensions.Table);

        foreach (var target in ColumnTypeRoleDimensions.Targets)
        {
            foreach (var cell in CellsOf(target))
            {
                counter.Observe(ColumnTypeRoleDimensions.LevelsOf(target, cell));
            }
        }

        var report = counter.Report();
        report.WriteSummary();
        report.AssertGaps(ColumnTypeRoleDimensions.Gaps, "ColumnTypeRole");
    }

    /// <summary>
    /// どの実装先も、型 × 役割の全部の組を、普段流すか、作らない形の宣言のある理由で外す。宣言のセルは、その理由で外す実装先とちょうど一致する
    /// </summary>
    [Fact(
        DisplayName = "[ColumnTypeRole] 普段の組は型 × 役割の全部で、外す組は作らない形の宣言のセルと 2 方向に一致する"
    )]
    public void Exclusions_MatchDeclaration()
    {
        var excluded = new HashSet<(string Shape, string Target)>();

        foreach (var target in ColumnTypeRoleDimensions.Targets)
        {
            var candidates = ColumnTypeRoleCells.RegularCandidates(target).ToList();
            candidates
                .Select(cell => (cell.Type.Name, cell.Role.Name))
                .Should()
                .Equal(
                    ColumnRoleGrid.Regular.Select(cell => (cell.Type.Name, cell.Role.Name)),
                    "{0} の候補は型 × 役割の全部",
                    target
                );

            foreach (var cell in candidates)
            {
                if (ColumnTypeRoleCells.ExclusionOf(target, cell) is { } shape)
                {
                    excluded.Add((shape, target.ToString()));
                }
            }
        }

        var declared =
            from shape in ColumnTypeRoleNotGenerated.Declaration.Shapes
            // 流す組の DDL の作り方の宣言で、外す組が無い
            where shape.Id != ColumnTypeRoleNotGenerated.DatabaseMadeColumnFromDiagramDdl
            from cell in shape.Cells
            select (shape.Id, cell.Target);

        excluded.Should().BeEquivalentTo(declared);
    }

    /// <summary>製品の DDL を書き換える実装先は、その宣言のセルとちょうど一致する</summary>
    [Fact(
        DisplayName = "[ColumnTypeRole] DB が値を作る列の DDL を書き換える実装先は、作らない形の宣言のセルと一致する"
    )]
    public void RewrittenDdl_MatchesDeclaration()
    {
        var shape = ColumnTypeRoleNotGenerated.Declaration.Shapes.Single(candidate =>
            candidate.Id == ColumnTypeRoleNotGenerated.DatabaseMadeColumnFromDiagramDdl
        );

        shape
            .Cells.Select(cell => cell.Target)
            .Should()
            .BeEquivalentTo(
                ColumnTypeRoleDimensions
                    .Targets.Where(target => target != RuntimeTarget.InMemory)
                    .Select(target => target.ToString())
            );
    }

    /// <summary>
    /// 原因が名指す実装先のどれでも、普段の組の 1 つ以上に当たる（夜間だけに隠れない）。夜間だけの理由を書いた原因は、
    /// 普段の組には 1 つも当たらず、夜間の組の 1 つ以上に当たる
    /// </summary>
    [Fact(
        DisplayName = "[ColumnTypeRole] 既知の失敗の原因は、名指す実装先のどれでも普段の組の 1 つ以上に当たる（夜間だけの理由を書いた原因は、夜間の組だけに当たる）"
    )]
    public void KnownCauses_ApplyToSomeRegularCell()
    {
        foreach (var cause in ColumnTypeRoleKnownFailures.Causes)
        {
            foreach (var target in cause.Targets)
            {
                var name = $"{cause.Finding} × {target} の {string.Join(", ", cause.Steps)}";
                var isNightlyOnly = cause.NightlyOnlyReason is not null;

                ColumnTypeRoleCells
                    .Regular(target)
                    .Any(cause.Applies)
                    .Should()
                    .Be(!isNightlyOnly, "普段の組に当たるか：{0}", name);

                if (isNightlyOnly)
                {
                    ColumnTypeRoleCells
                        .Nightly(target)
                        .Any(cause.Applies)
                        .Should()
                        .BeTrue("夜間の組に当たる：{0}", name);
                }
            }
        }
    }

    /// <summary>値の表は、型の水準のどれにも、違う値の組を持つ</summary>
    [Fact(DisplayName = "[ColumnTypeRole] 値の表は、型の水準のどれにも互いに違う値を持つ")]
    public void Values_AreDistinctForEveryType()
    {
        foreach (var cell in ColumnRoleGrid.Regular)
        {
            var values = ColumnTypeRoleValues.Of(cell);
            object?[] all = [values.First, values.Second, values.Third];
            var present = all.OfType<object>().ToList();

            for (var left = 0; left < present.Count; left++)
            {
                for (var right = left + 1; right < present.Count; right++)
                {
                    ColumnTypeRoleValues
                        .Same(present[left], present[right])
                        .Should()
                        .BeFalse("{0} の値 {1} と {2}", cell.Id, left, right);
                }
            }
        }
    }

    private static IEnumerable<ColumnRoleCell> CellsOf(RuntimeTarget target) =>
        target == RuntimeTarget.EfCorePostgreSql
            ? ColumnTypeRoleCells.Regular(target)
            : ColumnTypeRoleCells.Regular(target).Concat(ColumnTypeRoleCells.Nightly(target));
}
