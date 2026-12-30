using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using QuickER.CodeGen.CSharp;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>図から決まる型を <c>using</c> で取り込んで単純名で書く所の、ほかの <c>using</c> の型との重なり</summary>
/// <param name="Imported">
/// 生成物のどれかの <c>using</c> が取り込む、型引数の無い公開の型の名前（生成物の型と、生成が断る名簿の型を除く）
/// </param>
/// <param name="Sites">型の名前の作り（<c>{0}</c> は図の名前）→ 取り込んで単純名で書くファイル</param>
/// <param name="Overlaps">型の名前の作り → 同じ所で取り込まれ、その作りに当てはまる型の名前</param>
internal sealed record FixedNameUsingOverlap(
    SortedSet<string> Imported,
    SortedDictionary<string, SortedSet<string>> Sites,
    SortedDictionary<string, SortedSet<string>> Overlaps
)
{
    /// <summary>構成の生成物を意味モデルで調べる</summary>
    /// <remarks>
    /// C# は型の名前を、内側の名前空間から外へ向かって探し、段ごとに、その名前空間の型と入れ子の名前空間・その段の <c>using</c> の順に見る。
    /// 図の型を見つけた段までに現れた <c>using</c> の名前空間の型が、重なりうる型になる（その名前空間の型として見つかる図の型は、同じ段の
    /// <c>using</c> の型とは重ならない）。
    /// </remarks>
    /// <param name="config">構成</param>
    public static FixedNameUsingOverlap Survey(FixedNameConfig config)
    {
        var diagram = FixedNameHiding.GridDiagram(config.Dialect);
        var result = CodegenRunner.Generate(diagram, config.Dialect, FixedNameGrid.Options(config));
        FixedNameRunner.CompileProblem(result).Should().BeNull("{0} の調べる図", config);

        var stems = FixedNameHiding.StemsOf(diagram);
        var refused = GeneratedFixedTypeNames
            .Runtime.Concat(GeneratedFixedTypeNames.FixedGenerated)
            .Concat(GeneratedFixedTypeNames.External)
            .ToHashSet(StringComparer.Ordinal);
        var compilation = GeneratedCodeCompiler.CreateCompilation(
            result.Files.Select(file => (file.FileName, file.Content)),
            "FixedNameUsingOverlap"
        );
        var survey = new FixedNameUsingOverlap(
            new(StringComparer.Ordinal),
            new(StringComparer.Ordinal),
            new(StringComparer.Ordinal)
        );
        var typesOf = new Dictionary<INamespaceSymbol, IReadOnlyList<string>>(
            SymbolEqualityComparer.Default
        );

        IReadOnlyList<string> TypesOf(INamespaceSymbol space)
        {
            if (!typesOf.TryGetValue(space, out var names))
            {
                names =
                [
                    .. space
                        .GetTypeMembers()
                        .Where(type =>
                            type
                                is {
                                    Arity: 0,
                                    DeclaredAccessibility: Microsoft
                                        .CodeAnalysis
                                        .Accessibility
                                        .Public
                                }
                            && !type.Locations.Any(location => location.IsInSource)
                            && !refused.Contains(type.Name)
                        )
                        .Select(type => type.Name),
                ];
                typesOf.Add(space, names);
            }

            return names;
        }

        foreach (var tree in compilation.SyntaxTrees)
        {
            var model = compilation.GetSemanticModel(tree);
            var root = tree.GetCompilationUnitRoot();

            foreach (var directive in root.DescendantNodes().OfType<UsingDirectiveSyntax>())
            {
                if (ImportOf(model, directive) is { } space)
                {
                    survey.Imported.UnionWith(TypesOf(space));
                }
            }

            foreach (
                var name in root.DescendantNodes(descendIntoTrivia: true)
                    .OfType<IdentifierNameSyntax>()
                    .Where(FixedNameHiding.IsUnqualified)
            )
            {
                if (
                    model.GetSymbolInfo(name).Symbol
                        is not INamedTypeSymbol { ContainingType: null } type
                    || !type.Locations.Any(location => location.IsInSource)
                    || FixedNameHiding.Template(type.Name, stems) is not { } template
                    || CompetitorsOf(model, root, name, type) is not { Count: > 0 } spaces
                )
                {
                    continue;
                }

                Add(survey.Sites, template, [System.IO.Path.GetFileName(tree.FilePath)]);
                Add(
                    survey.Overlaps,
                    template,
                    spaces
                        .SelectMany(TypesOf)
                        .Where(candidate =>
                            template == "{0}"
                            || FixedNameLevels.StemOf(candidate, template) is not null
                        )
                );
            }
        }

        return survey;
    }

    private static void Add(
        SortedDictionary<string, SortedSet<string>> map,
        string key,
        IEnumerable<string> values
    )
    {
        if (!map.TryGetValue(key, out var known))
        {
            map.Add(key, known = new(StringComparer.Ordinal));
        }

        known.UnionWith(values);
    }

    private static INamespaceSymbol? ImportOf(
        SemanticModel model,
        UsingDirectiveSyntax directive
    ) =>
        directive.Alias is null && directive.StaticKeyword.IsKind(SyntaxKind.None)
            ? model.GetSymbolInfo(directive.NamespaceOrType).Symbol as INamespaceSymbol
            : null;

    /// <summary>図の型を見つける段までに現れる <c>using</c> の名前空間（図の型を持つ名前空間を除く）</summary>
    private static List<INamespaceSymbol> CompetitorsOf(
        SemanticModel model,
        CompilationUnitSyntax root,
        SyntaxNode site,
        INamedTypeSymbol type
    )
    {
        var seen = new List<INamespaceSymbol>();

        foreach (var declaration in site.Ancestors().OfType<BaseNamespaceDeclarationSyntax>())
        {
            var innermost = model.GetDeclaredSymbol(declaration)!;
            var parts = declaration.Name.ToString().Count(letter => letter == '.') + 1;

            // namespace A.B.C { } の using は A.B.C の段だけに付き、A.B と A の段は using を持たない
            for (var (space, index) = (innermost, 0); index < parts; index++)
            {
                if (SymbolEqualityComparer.Default.Equals(space, type.ContainingNamespace))
                {
                    return seen;
                }

                if (index == 0 && Import(declaration.Usings))
                {
                    return seen;
                }

                space = space.ContainingNamespace;
            }
        }

        if (type.ContainingNamespace.IsGlobalNamespace)
        {
            return seen;
        }

        Import(root.Usings);
        return seen;

        bool Import(SyntaxList<UsingDirectiveSyntax> usings)
        {
            var spaces = usings
                .Select(directive => ImportOf(model, directive))
                .OfType<INamespaceSymbol>()
                .ToList();
            seen.AddRange(
                spaces.Where(space =>
                    !SymbolEqualityComparer.Default.Equals(space, type.ContainingNamespace)
                )
            );
            return spaces.Any(space =>
                SymbolEqualityComparer.Default.Equals(space, type.ContainingNamespace)
            );
        }
    }
}

/// <summary>図から決まる型と、同じ所で <c>using</c> が取り込む型の重なりが無いことを、計算で確かめるテストクラス</summary>
public sealed class FixedNameUsingOverlapTests
{
    /// <summary>構成 × 分け方の名前（1 ファイルの構成を含む）</summary>
    public static TheoryData<string> Configs() =>
        new(FixedNameConfig.All.Concat(FixedNameLayouts.Configs).Select(config => config.Name));

    /// <remarks>
    /// 射影の結果型は名前が自由なので、取り込んで単純名で書く所が 1 つでもあれば、<c>using</c> の型のどれかと重なる。ほかの型は末尾か先頭が
    /// 決まっているので、その作りに当てはまる型が <c>using</c> の中に無ければ重ならない。.NET かパッケージを上げて当てはまる型が増えると、
    /// 赤になる。
    /// </remarks>
    [Theory(
        DisplayName = "[生成の構成/名前] 図から決まる型を using で取り込んで書く所に、同じ名前になりうる using の型が無い"
    )]
    [MemberData(nameof(Configs))]
    public void Sites_HaveNoOverlap(string name)
    {
        var config = FixedNameConfig
            .All.Concat(FixedNameLayouts.Configs)
            .Single(candidate => candidate.Name == name);
        var survey = FixedNameLayouts.OverlapOf(config);
        survey.Imported.Should().Contain("Version", "using を 1 つも読めていない調べは空振り");

        string.Join(
                Environment.NewLine,
                survey
                    .Overlaps.Where(pair => pair.Value.Count > 0)
                    .Select(pair =>
                        $"{pair.Key}：{pair.Value.Count} 個（{string.Join(", ", pair.Value.Take(5))}）を {string.Join(", ", survey.Sites[pair.Key])} で書く"
                    )
            )
            .Should()
            .BeEmpty();
    }
}
