using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;

/// <summary>列の型 × 列の役割の総当たりの次元表と、台帳の行</summary>
internal static class ColumnRoleDimensions
{
    /// <summary>列の型</summary>
    public const string Type = "Type";

    /// <summary>列の役割</summary>
    public const string Role = "Role";

    /// <summary>構成</summary>
    public const string Variant = "Variant";

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.CodegenConfig,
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
                        .. Enum.GetValues<ColumnRoleVariant>()
                            .Select(variant => new Level(variant.ToString())),
                    ],
                    "生成の構成と、代表でない方言の綴り"
                ),
            ],
            isValid: IsValid
        );

    /// <summary>網羅しない組（無い）</summary>
    public static CoverageGapSet Gaps { get; } = CoverageGap.Set(EngineIds.CodegenConfig, []);

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.CodegenConfig,
            "ColumnRoles",
            "列の型 × 列の役割の総当たり（断る組・コンパイル・図の方言のプロバイダでの EF Core のモデル・同期のキーのテキスト形の往復）",
            Table,
            0,
            [
                "tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/ColumnRoles",
                "tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenRunner.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/Judges/DiagnosticMatcher.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/Judges/ExecCheck.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/Judges/Probes.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp",
                "src/QuickER.Provider/DiagramCodeGenerator.cs",
                "src/QuickER.Provider.SqlServer/SqlServerCSharpTypeMapper.cs",
                "src/QuickER.Provider.SqlServer/SqlServerTypeNotation.cs",
                "src/QuickER.Provider.PostgreSql/PostgreSqlCSharpTypeMapper.cs",
                "src/QuickER.Provider.PostgreSql/PostgreSqlTypeNotation.cs",
                "src/QuickER.Provider.MySql/MySqlCSharpTypeMapper.cs",
                "src/QuickER.Provider.MySql/MySqlTypeNotation.cs",
                "src/QuickER.Provider.Oracle/OracleCSharpTypeMapper.cs",
                "src/QuickER.Provider.Oracle/OracleTypeNotation.cs",
                "src/QuickER.Provider.Sqlite/SqliteCSharpTypeMapper.cs",
                "src/QuickER.Provider.Sqlite/SqliteTypeAlias.cs",
            ]
        );

    /// <summary>組の因子の水準</summary>
    /// <param name="cell">組</param>
    public static IReadOnlyDictionary<string, string> LevelsOf(ColumnRoleCell cell) =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Type] = cell.Type.Name,
            [Role] = cell.Role.Name,
            [Variant] = cell.Variant.ToString(),
        };

    private static bool IsValid(IReadOnlyDictionary<string, string> assignment)
    {
        var type = assignment.TryGetValue(Type, out var typeName)
            ? ColumnRoleGrid.Types.Single(candidate => candidate.Name == typeName)
            : null;
        var role = assignment.TryGetValue(Role, out var roleName)
            ? ColumnRoleGrid.Roles.Single(candidate => candidate.Name == roleName)
            : null;
        var variant = assignment.GetValueOrDefault(Variant);

        // どの方言の図でも起こらない型と役割の組（理由は ColumnRoleGrid.ExclusionOf）
        if (
            type is not null
            && role is not null
            && ColumnRoleGrid.ExclusionOf(type, role) is not null
        )
        {
            return false;
        }

        if (
            Enum.TryParse<ColumnRoleVariant>(variant, out var parsed)
            && ColumnRoleGrid.IsSync(parsed)
            && !AffectsSync(type, role)
        )
        {
            return false;
        }

        // 除外のオプションが見るのは無制限バイナリの列だけ。その型と組めない役割は、除外なしの構成とも組めない
        if (variant == nameof(ColumnRoleVariant.IncludeUnbounded))
        {
            var unbounded = ColumnRoleGrid.Types.Single(candidate =>
                candidate.Name == ColumnRoleGrid.Unbounded
            );
            return (type is null || type == unbounded)
                && (role is null || ColumnRoleGrid.ExclusionOf(unbounded, role) is null);
        }

        // 1 つの方言だけが持つ型には、代表でない方言の綴りが無い
        return variant != nameof(ColumnRoleVariant.OtherSpelling)
            || type is null
            || type.Spellings.Count > 1;
    }

    /// <summary>決まっている水準だけで、同期の構成で流す組がありうるか（決まっていない水準は、当たるものが 1 つでもあれば真）</summary>
    private static bool AffectsSync(ColumnTypeLevel? type, ColumnRoleLevel? role) =>
        (type is null ? ColumnRoleGrid.Types : [type]).Any(t =>
            (role is null ? ColumnRoleGrid.Roles : [role]).Any(r =>
                ColumnRoleGrid.ExclusionOf(t, r) is null && ColumnRoleGrid.AffectsSync(t, r)
            )
        );
}
