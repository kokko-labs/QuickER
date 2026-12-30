using System.Collections.Concurrent;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>名前の総当たりの、出力の分け方の軸</summary>
/// <remarks>
/// <para>
/// 総当たりの本体（<see cref="FixedNameParts"/>）は、名前空間が 1 つの 1 ファイルだけを流す。名前空間が分かれる出力では、2 つの誤りが
/// 新しく見える。隠れる型に付ける名前空間の間違いと、図の型を <c>using</c> で取り込む所での、ほかの <c>using</c> の型との重なり
/// （同じ名前空間の型は <c>using</c> の型より先に当たるので、1 ファイルでは重ならない）。
/// </para>
/// <para>
/// 流す名前は、式の中に単純名で書く型（<see cref="FixedNameHidingTests.HideableNames"/>）・必ず入れる列の値オブジェクトの型・生成物の
/// どれかの <c>using</c> が取り込む型の全部（<see cref="FixedNameUsingOverlap"/>。射影の結果型は名前が自由なのでそのまま、表と列は
/// 派生名の型紙に当てはまる語幹）。ほかの名前が重ならないことは <see cref="FixedNameUsingOverlapTests"/> が、図の型を取り込んで使う所の
/// 全部から計算して確かめる。
/// </para>
/// </remarks>
internal static class FixedNameLayouts
{
    /// <summary>出力の分け方（名前と、オプションの変え方）</summary>
    public static IReadOnlyDictionary<
        string,
        Func<CodeGenerationOptions, CodeGenerationOptions>
    > Layouts { get; } =
        new Dictionary<string, Func<CodeGenerationOptions, CodeGenerationOptions>>(
            StringComparer.Ordinal
        )
        {
            // 既定の名前空間（ルートの下に種類ごとの語が付く）
            ["split"] = options => options with { SplitFilesByCategory = true },
            ["split-named"] = options =>
                options with
                {
                    SplitFilesByCategory = true,
                    RuntimeNamespace = "Sample.Kernel",
                    EntityNamespace = "Sample.Rows",
                    EditModelNamespace = "Sample.Screens",
                    MapperNamespace = "Sample.Mapping",
                    RepositoryNamespace = "Sample.Storage",
                    ValueObjectNamespace = "Sample.Values",
                },
            ["layered"] = options =>
                options with
                {
                    LayeredOutput = true,
                    DomainLayerDirectory = "Shop.Core/Generated",
                },
            // 1 ファイルのまま、方言ごとの Repository だけがルートの外の名前空間に置かれる
            ["two-dialects"] = options =>
                options with
                {
                    RepositoryNamespace = "Shop.Storage",
                    RepositoryDialects = [DialectNames.SqlServer, DialectNames.Sqlite],
                },
        };

    /// <summary>構成 × 分け方の全部（2 つの方言の Repository は、SQL Server の図の、EF Core を含まない構成だけ）</summary>
    /// <remarks>EF Core は 2 つの方言の Repository と併用できない（<c>CodegenCaseTests</c> の行 <c>diag-multitarget-efcore-is-exclusive</c> が、断ることを確かめる）。</remarks>
    public static IReadOnlyList<FixedNameConfig> Configs { get; } =
    [
        .. from layout in Layouts.Keys
        from config in FixedNameConfig.All
        where
            layout != "two-dialects" || config is { HasSync: true, Dialect: DialectNames.SqlServer }
        select config with
        {
            Layout = layout,
        },
    ];

    private static readonly ConcurrentDictionary<
        FixedNameConfig,
        Lazy<FixedNameUsingOverlap>
    > Overlaps = new();

    /// <summary>オプションを分け方に合わせる</summary>
    /// <param name="layout">分け方の名前</param>
    /// <param name="options">1 ファイルのオプション</param>
    public static CodeGenerationOptions Apply(string layout, CodeGenerationOptions options) =>
        Layouts[layout](options);

    /// <summary>構成の生成物の <c>using</c> の調べ（構成ごとに 1 回だけ）</summary>
    /// <param name="config">構成</param>
    public static FixedNameUsingOverlap OverlapOf(FixedNameConfig config) =>
        Overlaps
            .GetOrAdd(
                config,
                key => new Lazy<FixedNameUsingOverlap>(() => FixedNameUsingOverlap.Survey(key))
            )
            .Value;

    /// <summary>1 つの構成の、1 つの図にまとめる組を流す</summary>
    /// <param name="config">構成（分け方つき）</param>
    /// <param name="sheet">出どころの組</param>
    public static void Run(FixedNameConfig config, FixedNameSheet sheet) =>
        FixedNameRunner.Run(config, sheet, CasesOf(config, sheet));

    /// <summary>流す組（生成が断る組は、1 ファイルの総当たりが照合しているので除く）</summary>
    /// <param name="config">構成（分け方つき）</param>
    /// <param name="sheet">出どころの組</param>
    public static IReadOnlyList<FixedNameCase> CasesOf(FixedNameConfig config, FixedNameSheet sheet)
    {
        var imported = OverlapOf(config).Imported;
        var valueObjects = FixedNameContext.ValueObjectTypesOf(config.Dialect).ToHashSet();

        return
        [
            .. FixedNameGrid
                .CasesOf(sheet)
                .Where(entry =>
                    FixedNameHidingTests.HideableNames.Contains(entry.Name.Identifier)
                    || valueObjects.Contains(entry.Name.Identifier)
                )
                .Concat(ImportedCases(sheet, imported))
                .DistinctBy(entry => entry.Id, StringComparer.Ordinal)
                .Where(entry =>
                    !FixedNameRefusals.All.Any(refusal => refusal.Applies(config, entry))
                ),
        ];
    }

    /// <summary><c>using</c> が取り込む型と同じ名前の型を図に作らせる組</summary>
    private static IEnumerable<FixedNameCase> ImportedCases(
        FixedNameSheet sheet,
        IEnumerable<string> imported
    )
    {
        foreach (var type in imported)
        {
            switch (sheet)
            {
                case FixedNameSheet.Queries:
                    yield return new(
                        FixedNameSource.ResultType,
                        new(type, FixedNameGroup.FromDiagram),
                        type
                    );
                    break;
                case FixedNameSheet.Columns
                    when FixedNameLevels.StemOf(type, FixedNameHiding.ValueObjectType) is { } stem:
                    yield return Named(FixedNameSource.Column, stem, "");
                    break;
                case FixedNameSheet.Tables:
                    foreach (
                        var table in FixedNameLevels
                            .TableTemplates.Select(template =>
                                FixedNameLevels.StemOf(type, template)
                            )
                            .OfType<string>()
                    )
                    {
                        yield return Named(FixedNameSource.Table, table, "s");
                    }

                    break;
            }
        }

        static FixedNameCase Named(FixedNameSource source, string stem, string plural) =>
            new(
                source,
                new(stem, FixedNameGroup.FromDiagram),
                FixedNameLevels.Snake(stem) + plural
            );
    }
}
