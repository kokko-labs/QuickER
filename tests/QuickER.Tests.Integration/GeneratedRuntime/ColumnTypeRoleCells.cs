using QuickER.Dialects;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>型 × 役割の組（<see cref="ColumnRoleGrid"/>）の、実装先への割り当て</summary>
/// <remarks>
/// 普段は、型 × 役割の全部を 1 構成で流す（間引かない）。夜間は、値オブジェクトありと除外なしの構成も流す。同じ C# の型へ写る別の方言の
/// 綴りは、生成物が同じ形になるので動かさない（コンパイルとモデルは生成の段が流す）。
/// </remarks>
internal static class ColumnTypeRoleCells
{
    /// <summary>夜間の組の決め方（種＝夜間の組の番号）。普段は 1 つだけ、夜間は全部を流す</summary>
    public static SeedSettings NightlySeeds { get; } =
        new(
            "QUICKER_COLUMN_TYPE_ROLE_NIGHTLY_CELLS",
            1,
            ColumnRoleGrid.Nightly.Count,
            firstSeed: 0
        );

    private static readonly Lazy<Dictionary<string, ColumnRoleCell>> ById = new(() =>
        ColumnRoleGrid
            .Regular.Concat(ColumnRoleGrid.Nightly)
            .ToDictionary(cell => cell.Id, StringComparer.Ordinal)
    );

    /// <summary>組</summary>
    /// <param name="id">組の Id</param>
    public static ColumnRoleCell Get(string id) => ById.Value[id];

    /// <summary>実装先が普段の実行で流す組</summary>
    /// <param name="target">実装先</param>
    public static IReadOnlyList<ColumnRoleCell> Regular(RuntimeTarget target) =>
        [.. RegularCandidates(target).Where(cell => ExclusionOf(target, cell) is null)];

    /// <summary>実装先が夜間に流す組</summary>
    /// <param name="target">実装先</param>
    public static IReadOnlyList<ColumnRoleCell> Nightly(RuntimeTarget target) =>
        [
            .. ColumnRoleGrid.Nightly.Where(cell =>
                cell.Variant is ColumnRoleVariant.ValueObjects or ColumnRoleVariant.IncludeUnbounded
                && ExclusionOf(target, cell) is null
            ),
        ];

    /// <summary>普段の組の候補（型 × 役割の全部。PostgreSQL は、その型の PostgreSQL の綴りの組があればそれを使う）</summary>
    /// <param name="target">実装先</param>
    public static IEnumerable<ColumnRoleCell> RegularCandidates(RuntimeTarget target)
    {
        if (target != RuntimeTarget.EfCorePostgreSql)
        {
            return ColumnRoleGrid.Regular;
        }

        var postgreSql = ColumnRoleGrid
            .Nightly.Where(cell =>
                cell.Variant == ColumnRoleVariant.OtherSpelling
                && cell.Spelling.Dialect == DialectNames.PostgreSql
            )
            .ToDictionary(cell => (cell.Type.Name, cell.Role.Name));

        return ColumnRoleGrid.Regular.Select(cell =>
            postgreSql.GetValueOrDefault((cell.Type.Name, cell.Role.Name), cell)
        );
    }

    /// <summary>実装先が組を流さない理由（<see cref="ColumnTypeRoleNotGenerated"/> の Id。流すなら null）</summary>
    /// <param name="target">実装先</param>
    /// <param name="cell">組</param>
    public static string? ExclusionOf(RuntimeTarget target, ColumnRoleCell cell)
    {
        if (
            target == RuntimeTarget.EfCorePostgreSql
            && cell.Spelling.Dialect != DialectNames.PostgreSql
        )
        {
            return ColumnTypeRoleNotGenerated.PostgreSqlMissingType;
        }

        if (ColumnRoleRefusals.All.Any(refusal => refusal.Applies(cell)))
        {
            return ColumnTypeRoleNotGenerated.RefusedByGenerator;
        }

        if (cell.Role.ValueSource != ColumnValueSource.Identity)
        {
            return null;
        }

        return target switch
        {
            RuntimeTarget.AdoSqlite when !cell.Role.IsKey =>
                ColumnTypeRoleNotGenerated.SqliteNonKeyIdentity,
            RuntimeTarget.EfCorePostgreSql
                when cell.Type.Name is not ("short" or "int" or "long") =>
                ColumnTypeRoleNotGenerated.PostgreSqlNonIntegerIdentity,
            _ => null,
        };
    }

    /// <summary>普段の組の Theory の行</summary>
    /// <param name="target">実装先</param>
    public static TheoryData<string> RegularIds(RuntimeTarget target) =>
        [.. Regular(target).Select(cell => cell.Id)];

    /// <summary>夜間の組のうち、いまのプロファイルで流すものの Theory の行</summary>
    /// <param name="target">実装先</param>
    public static TheoryData<string> NightlyIds(RuntimeTarget target)
    {
        var cells = Nightly(target);

        return
        [
            .. SeedSource
                .Resolve(NightlySeeds)
                .Seeds.Where(seed => seed < cells.Count)
                .Select(seed => cells[seed].Id),
        ];
    }
}
