using QuickER.CodeGen.CSharp;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>型を隠す名前の列・表・ナビゲーションを、名前空間の分かれる出力の形で照らす</summary>
/// <remarks>
/// <para>
/// 隠れる型は名前空間を付けて書くので、名前空間の決め方（出力の分け方・個別の指定・パッケージ参照）を間違えるとコンパイルできない。
/// 総当たり（<see cref="FixedNameGrid"/>）は 1 ファイルの出力だけを流すので、名前空間が 1 つしか無く、その誤りが見えない。
/// </para>
/// <para>
/// 名前は、式の中に単純名で書く型（<see cref="FixedNameHidingTests.HideableNames"/>）と値オブジェクトの型だけを使う。ほかの名前の結果は
/// 出力の形で変わらない。
/// </para>
/// </remarks>
internal static class FixedNameLayouts
{
    /// <summary>出力の形（名前・オプションの変え方）</summary>
    private static readonly (
        string Name,
        Func<CodeGenerationOptions, CodeGenerationOptions> Apply
    )[] Layouts =
    [
        (
            "split",
            options =>
                options with
                {
                    SplitFilesByCategory = true,
                    RuntimeNamespace = "Sample.Kernel",
                    EntityNamespace = "Sample.Rows",
                    EditModelNamespace = "Sample.Screens",
                    MapperNamespace = "Sample.Mapping",
                    RepositoryNamespace = "Sample.Storage",
                    ValueObjectNamespace = "Sample.Values",
                }
        ),
        (
            "layered",
            options =>
                options with
                {
                    LayeredOutput = true,
                    DomainLayerDirectory = "Shop.Core/Generated",
                }
        ),
    ];

    /// <summary>出力の形と図の組の全部を流し、断られずに警告 0 でコンパイルできることを確かめる</summary>
    /// <param name="config">構成</param>
    public static void Run(FixedNameConfig config)
    {
        var failures = new List<EngineFailure>();

        foreach (var (layout, apply) in Layouts)
        {
            var options = apply(FixedNameGrid.Options(config));

            foreach (var sheet in new[] { FixedNameSheet.Columns, FixedNameSheet.Tables })
            {
                foreach (var cases in FixedNameGrid.SplitByTable(CasesOf(config, sheet)))
                {
                    var result = CodegenRunner.Generate(
                        FixedNameGrid.Diagram(cases, config.Dialect).Diagram,
                        config.Dialect,
                        options
                    );

                    if (FixedNameRunner.CompileProblem(result) is { } problem)
                    {
                        failures.Add(
                            new EngineFailure(
                                $"Layout/{config}/{layout}/{sheet}",
                                FixedNameRunner.CompileStage,
                                problem
                            )
                        );
                    }
                }
            }
        }

        FixedNameKnownFailures
            .Set.Classify(
                failures,
                scope => scope.StartsWith($"Layout/{config}/", StringComparison.Ordinal)
            )
            .AssertClean($"出力の形 {config}");
    }

    /// <summary>型を隠す名前の組（生成が断る組と、1 ファイルの出力でもう失敗している組を除く）</summary>
    /// <param name="config">構成</param>
    /// <param name="sheet">1 つの図にまとめる出どころの組</param>
    public static IReadOnlyList<FixedNameCase> CasesOf(
        FixedNameConfig config,
        FixedNameSheet sheet
    ) =>
        [
            .. FixedNameGrid
                .CasesOf(sheet)
                .Where(entry =>
                    (
                        FixedNameHidingTests.HideableNames.Contains(entry.Name.Identifier)
                        || FixedNameContext
                            .ValueObjectTypesOf(config.Dialect)
                            .Contains(entry.Name.Identifier)
                    )
                    && !FixedNameRefusals.All.Any(refusal => refusal.Applies(config, entry))
                    && !FixedNameKnownFailures.Causes.Any(cause => cause.Applies(config, entry))
                ),
        ];
}
