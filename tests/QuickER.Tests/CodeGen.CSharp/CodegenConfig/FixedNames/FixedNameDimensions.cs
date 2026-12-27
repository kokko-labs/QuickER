using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>名前 × 出どころの総当たりの次元表と、台帳の行</summary>
internal static class FixedNameDimensions
{
    /// <summary>名前の集まり</summary>
    public const string Group = "Group";

    /// <summary>名前の出どころ</summary>
    public const string Source = "Source";

    /// <summary>構成</summary>
    public const string Config = "Config";

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.CodegenConfig,
            [
                new Factor(
                    Group,
                    [.. Enum.GetNames<FixedNameGroup>().Select(name => new Level(name))],
                    "名前をどこから集めたか（名前の 1 つずつは FixedNameLevels.Names の全部を流す）"
                ),
                new Factor(
                    Source,
                    [.. Enum.GetNames<FixedNameSource>().Select(name => new Level(name))],
                    "図のどこに名前を置くか"
                ),
                new Factor(
                    Config,
                    [.. FixedNameConfig.All.Select(config => new Level(config.Name))],
                    "同期か EF Core・値オブジェクトの有無・ランタイムを含めるか・図の方言"
                ),
            ]
        );

    /// <summary>網羅しない組（無い）</summary>
    public static CoverageGapSet Gaps { get; } = CoverageGap.Set(EngineIds.CodegenConfig, []);

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.CodegenConfig,
            "FixedNames",
            "生成コードが使う名前 × 図の中の出どころの総当たり（断る組・警告 0 のコンパイル・rowid の別名の名前の列の blob の読み書き）",
            Table,
            0,
            [
                "tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/FixedNames",
                "tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenRunner.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/Judges/DiagnosticMatcher.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp",
                "src/QuickER.Dialects/PortableNameLimits.cs",
                "src/QuickER.Runtime.Sqlite",
            ]
        );

    /// <summary>組の因子の水準</summary>
    /// <param name="config">構成</param>
    /// <param name="entry">組</param>
    public static IReadOnlyDictionary<string, string> LevelsOf(
        FixedNameConfig config,
        FixedNameCase entry
    ) =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Group] = entry.Name.Group.ToString(),
            [Source] = entry.Source.ToString(),
            [Config] = config.Name,
        };
}
