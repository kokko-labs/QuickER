using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>列の型 × 列の役割の組を保存先で動かす段の次元表と、台帳の行</summary>
internal static class ColumnTypeRoleDimensions
{
    /// <summary>列の型</summary>
    public const string Type = "Type";

    /// <summary>列の役割</summary>
    public const string Role = "Role";

    /// <summary>生成の構成</summary>
    public const string Variant = "Variant";

    /// <summary>実装先</summary>
    public const string Target = "Target";

    /// <summary>動かす実装先（ほかの実装先は行列の空き）</summary>
    public static IReadOnlyList<RuntimeTarget> Targets { get; } =
    [RuntimeTarget.InMemory, RuntimeTarget.AdoSqlite, RuntimeTarget.EfCorePostgreSql];

    /// <summary>流さない理由の無い組の全部（普段の組は型 × 役割の全部から、夜間の組は流す実装先だけ）</summary>
    private static readonly Lazy<IReadOnlyList<IReadOnlyDictionary<string, string>>> Runnable = new(
        () =>
            [
                .. from target in Targets
                from cell in ColumnTypeRoleCells
                    .RegularCandidates(target)
                    .Concat(target == RuntimeTarget.EfCorePostgreSql ? [] : ColumnRoleGrid.Nightly)
                where
                    ColumnTypeRoleCells.ExclusionOf(target, cell) is null
                    && (
                        cell.Variant != ColumnRoleVariant.OtherSpelling
                        || target == RuntimeTarget.EfCorePostgreSql
                    )
                select LevelsOf(target, cell),
            ]
    );

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.GeneratedRuntime,
            [
                new Factor(
                    Type,
                    [.. ColumnRoleGrid.Types.Select(type => new Level(type.Name))],
                    "型マッパーが返す C# の型の種類"
                ),
                new Factor(
                    Role,
                    [.. ColumnRoleGrid.Roles.Select(role => new Level(role.Name))],
                    "列の役割（主キー・一意・参照される列・採番・計算と、その重なり）"
                ),
                new Factor(
                    Variant,
                    [
                        new Level(nameof(ColumnRoleVariant.Regular)),
                        new Level(nameof(ColumnRoleVariant.ValueObjects)),
                        new Level(nameof(ColumnRoleVariant.IncludeUnbounded)),
                    ],
                    "生成の構成（値オブジェクト・無制限バイナリの除外）"
                ),
                new Factor(
                    Target,
                    [.. Targets.Select(target => new Level(target.ToString()))],
                    "動かす実装先"
                ),
            ],
            isValid: assignment =>
                Runnable.Value.Any(levels => assignment.All(pair => levels[pair.Key] == pair.Value))
        );

    /// <summary>網羅しない組（無い）</summary>
    public static CoverageGapSet Gaps { get; } = CoverageGap.Set(EngineIds.GeneratedRuntime, []);

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.GeneratedRuntime,
            "ColumnTypeRole",
            "列の型 × 列の役割の総当たりを保存先で動かす（保存・取得・並べ替え・事前チェック・複製・転送の往復・EditModel・無制限バイナリの Stream）",
            Table,
            0,
            [
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleCells.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleValues.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleSchema.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleScenario.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleKnownFailures.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleNotGenerated.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleRuntimeTestsBase.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleInMemoryRuntimeTests.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleAdoSqliteRuntimeTests.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleEfCorePostgreSqlRuntimeTests.cs",
                "tests/QuickER.Tests.Integration/ColumnTypeRoleGridTests.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/ColumnRoles/ColumnRoleGrid.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp",
                "src/QuickER.Runtime",
                "src/QuickER.Runtime.Sqlite",
                "src/QuickER.Runtime.EntityFrameworkCore",
                "src/QuickER.Runtime.InMemory",
            ]
        );

    /// <summary>組の因子の水準</summary>
    /// <param name="target">実装先</param>
    /// <param name="cell">組</param>
    public static IReadOnlyDictionary<string, string> LevelsOf(
        RuntimeTarget target,
        ColumnRoleCell cell
    ) =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Type] = cell.Type.Name,
            [Role] = cell.Role.Name,
            // PostgreSQL の組は、ほかの方言の型の列を PostgreSQL の綴りで持つだけで、構成は普段と同じ
            [Variant] =
                cell.Variant == ColumnRoleVariant.OtherSpelling
                    ? nameof(ColumnRoleVariant.Regular)
                    : cell.Variant.ToString(),
            [Target] = target.ToString(),
        };
}
