using System.Linq.Expressions;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>条件の言い換えの総当たりの次元表と、台帳の行</summary>
internal static class ConditionRewriteDimensions
{
    /// <summary>言い換えの規則</summary>
    public const string Rule = "Rule";

    /// <summary>対象の列</summary>
    public const string Column = "Column";

    /// <summary>書き換える前の演算子</summary>
    public const string Operation = "Operation";

    /// <summary>条件を使う場所</summary>
    public const string Use = "Use";

    /// <summary>流す組が持つ水準の組み合わせの全部</summary>
    private static readonly Lazy<IReadOnlyList<IReadOnlyDictionary<string, string>>> Runnable = new(
        () =>
            [
                .. ConditionRewriteCells
                    .Rows.Where(row => row != ConditionRewriteCells.SourceRow)
                    .SelectMany(row =>
                        ConditionRewriteCells
                            .Regular(row)
                            .Concat(ConditionRewriteCells.Nightly(row))
                    )
                    .Select(LevelsOf)
                    .DistinctBy(levels => string.Join('|', levels.Values)),
            ]
    );

    /// <summary>流す組が持つ水準の組み合わせの、因子の部分集合の全部</summary>
    private static readonly Lazy<IReadOnlySet<string>> Combinations = new(() =>
        Runnable
            .Value.SelectMany(levels =>
                Enumerable
                    .Range(1, (1 << levels.Count) - 1)
                    .Select(mask => KeyOf(levels.Where((_, index) => (mask & (1 << index)) != 0)))
            )
            .ToHashSet(StringComparer.Ordinal)
    );

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.GeneratedRuntime,
            [
                new Factor(
                    Rule,
                    [.. ConditionRewriteRules.All.Select(rule => new Level(rule.Id))],
                    "同じ意味の別の書き方へ書き換える規則"
                ),
                new Factor(
                    Column,
                    [.. ConditionRewriteTable.Columns.Select(column => new Level(column.Name))],
                    "対象の列（C# の型と、保存先の型の幅）"
                ),
                new Factor(
                    Operation,
                    [
                        .. RewriteSite.AllOperations.Select(operation => new Level(
                            operation.ToString()
                        )),
                    ],
                    "書き換える前の演算子"
                ),
                new Factor(
                    Use,
                    [.. Enum.GetNames<RewriteUse>().Select(name => new Level(name))],
                    "条件を使う場所"
                ),
            ],
            isValid: IsRunnable
        );

    /// <summary>網羅しない組（無い）</summary>
    public static CoverageGapSet Gaps { get; } = CoverageGap.Set(EngineIds.GeneratedRuntime, []);

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.GeneratedRuntime,
            "ConditionRewrites",
            "同じ意味の条件を機械で別の書き方へ書き換え、列の型・演算子・使う場所ごとに実装先の答えを C# の答えと比べる",
            Table,
            0,
            [
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteTable.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteSets.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteSite.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteRules.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteSourceRows.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteCells.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteExpectation.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteDeclarations.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteRefusals.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteKnownFailures.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteEfCoreDeclarations.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteContainerDeclarations.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteWraps.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteEfCore.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteNotGenerated.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteDimensions.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteRuntimeTestsBase.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteInMemoryRuntimeTests.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteAdoSqliteRuntimeTests.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteEfCoreSqliteRuntimeTests.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteAdoSqlServerRuntimeTests.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteEfCoreSqlServerRuntimeTests.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteEfCorePostgreSqlRuntimeTests.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteEfCoreMySqlRuntimeTests.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteEfCoreOracleRuntimeTests.cs",
                "tests/QuickER.Tests.Integration/ConditionRewriteGridTests.cs",
            ],
            [
                "src/QuickER.Runtime",
                "src/QuickER.Runtime.Sqlite",
                "src/QuickER.Runtime.SqlServer",
                "src/QuickER.Runtime.InMemory",
                "src/QuickER.Runtime.EntityFrameworkCore",
            ]
        );

    /// <summary>組の因子の水準</summary>
    /// <param name="cell">規則の組</param>
    public static IReadOnlyDictionary<string, string> LevelsOf(RewriteCell cell) =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Rule] = cell.Row,
            [Column] = cell.Column,
            [Operation] = cell.Site!.Operation.ToString(),
            [Use] = cell.Use.ToString(),
        };

    private static bool IsRunnable(IReadOnlyDictionary<string, string> assignment) =>
        Combinations.Value.Contains(KeyOf(assignment));

    private static string KeyOf(IEnumerable<KeyValuePair<string, string>> levels) =>
        string.Join(
            '|',
            levels
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => $"{pair.Key}={pair.Value}")
        );
}
