using System.Globalization;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>生成物 1 つから集めた、図の名前が隠しうる型の名前</summary>
/// <param name="Classes">
/// 図から決まる名前のメンバーを持つクラスの種類（図の名前を <c>{0}</c> に置き換えたもの）→ そのクラスの中で、式の中に修飾なしで書かれ、
/// メンバーと同じ名前になりうる型の名前
/// </param>
/// <param name="Qualifiers"><c>global::</c> を付けずに書かれた修飾名の、先頭の名前空間の語</param>
/// <param name="SimpleTypes">
/// 型引数の無い単純名で書かれたか宣言された型の名前（属性は末尾の Attribute を含む。利用者の名前空間に同じ名前の型を置くと隠れるか重なる）
/// </param>
internal sealed record FixedNameHidingSurvey(
    SortedDictionary<string, SortedSet<string>> Classes,
    SortedSet<string> Qualifiers,
    SortedSet<string> SimpleTypes
)
{
    /// <summary>何も集めていない状態</summary>
    public static FixedNameHidingSurvey Empty() =>
        new(new(StringComparer.Ordinal), new(StringComparer.Ordinal), new(StringComparer.Ordinal));

    /// <summary>別の生成物から集めた分を足す</summary>
    /// <param name="other">足す分</param>
    public void Add(FixedNameHidingSurvey other)
    {
        foreach (var (kind, names) in other.Classes)
        {
            if (!Classes.TryGetValue(kind, out var known))
            {
                Classes.Add(kind, known = new(StringComparer.Ordinal));
            }

            known.UnionWith(names);
        }

        Qualifiers.UnionWith(other.Qualifiers);
        SimpleTypes.UnionWith(other.SimpleTypes);
    }
}

/// <summary>図の名前が隠しうる型の名前を、生成物の意味モデルから集める</summary>
/// <remarks>
/// <para>
/// 式の中の <c>Convert.ToHexString(…)</c> の先頭は、型の名前より先に、同じクラスのメンバーの名前を探す。図から決まるメンバー（列・
/// ナビゲーション・表の記述子・DbSet など）が型と同じ名前になると、型でなくメンバーに束縛される。型だけが来る場所（<c>new X()</c>・
/// 型引数・宣言の型）はメンバーを読み飛ばすので隠れず、型引数の付いた名前（<c>List&lt;T&gt;.X</c>）も型引数の無いメンバーには隠れない。
/// </para>
/// <para>
/// クラスは手で並べず、図の名前を含むメンバーを持つものを集める。メンバーの名前の作り（<c>{0}</c>・<c>Read{0}Async</c> など）に当てはまる
/// 型の名前だけを数えるので、列の名前が後ろに付くだけのメンバーを持つクラスは、隠しうる名前が空になる。
/// </para>
/// </remarks>
internal static partial class FixedNameHiding
{
    /// <summary>値オブジェクトの型（列の名前から決まるので、1 つの名前にまとめて書く）</summary>
    public const string ValueObjectType = "{0}Value";

    /// <summary>その表のエンティティの型</summary>
    public const string EntityType = "{0}Entity";

    /// <summary>生成物を調べる</summary>
    /// <param name="diagram">図</param>
    /// <param name="config">構成</param>
    public static FixedNameHidingSurvey Survey(ErDiagram diagram, FixedNameConfig config)
    {
        var result = CodegenRunner.Generate(diagram, config.Dialect, FixedNameGrid.Options(config));
        result
            .Diagnostics.Where(diagnostic =>
                diagnostic.Severity == GenerationDiagnosticSeverity.Error
            )
            .Select(diagnostic => diagnostic.Message)
            .Should()
            .BeEmpty("{0} の図を断ると、その図の生成物を調べられない", config);

        var stems = StemsOf(diagram);
        var compilation = GeneratedCodeCompiler.CreateCompilation(
            result.Files.Select(file => (file.FileName, file.Content)),
            "FixedNameHiding"
        );
        compilation
            .GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(GeneratedCodeDiagnostics.Describe)
            .Should()
            .BeEmpty("{0} の生成物がコンパイルできないと、名前の束縛を読めない", config);

        var survey = FixedNameHidingSurvey.Empty();

        foreach (var tree in compilation.SyntaxTrees)
        {
            var model = compilation.GetSemanticModel(tree);
            var root = tree.GetRoot();

            foreach (var type in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                if (
                    model.GetDeclaredSymbol(type) is { } symbol
                    && MemberTemplates(symbol, stems) is { Count: > 0 }
                )
                {
                    survey.Classes.TryAdd(
                        Template(symbol.Name, stems) ?? symbol.Name,
                        new(StringComparer.Ordinal)
                    );
                }
            }

            survey.SimpleTypes.UnionWith(
                root.DescendantNodes()
                    .OfType<MemberDeclarationSyntax>()
                    .Select(declaration => model.GetDeclaredSymbol(declaration))
                    .OfType<INamedTypeSymbol>()
                    .Where(type => type is { Arity: 0, ContainingType: null })
                    .Select(type => type.Name)
            );

            // 修飾名は XML コメントの cref の中も見る（隠れると CS1574 の警告になる）
            foreach (
                var name in root.DescendantNodes(descendIntoTrivia: true)
                    .OfType<IdentifierNameSyntax>()
            )
            {
                if (!IsUnqualified(name))
                {
                    continue;
                }

                // var は推論した型に束縛されるので、綴りで数える（var という名前の型があると、その型になる）
                if (name.IsVar)
                {
                    survey.SimpleTypes.Add(name.Identifier.ValueText);
                    continue;
                }

                var target = model.GetSymbolInfo(name).Symbol;

                // 属性の名前は、型でなくコンストラクタに束縛される
                if (
                    (target as INamedTypeSymbol ?? (target as IMethodSymbol)?.ContainingType)
                        is { Arity: 0, ContainingType: null } used
                    && (target is INamedTypeSymbol || name.Parent is AttributeSyntax)
                    && !name.IsPartOfStructuredTrivia()
                )
                {
                    survey.SimpleTypes.Add(used.Name);
                }

                switch (target)
                {
                    case INamespaceSymbol
                        when name.FirstAncestorOrSelf<BaseNamespaceDeclarationSyntax>() is { } space
                            && !space.Name.Span.Contains(name.Span)
                            && name.Parent is not NameEqualsSyntax:
                        survey.Qualifiers.Add(name.Identifier.ValueText);
                        break;
                    case INamedTypeSymbol type when IsExpression(name):
                        AddHideable(survey, model, name, type, stems);
                        break;
                }
            }
        }

        return survey;
    }

    /// <summary>式の中の型の名前を、それを囲むクラスのうち、同じ名前のメンバーができうるものへ数える</summary>
    private static void AddHideable(
        FixedNameHidingSurvey survey,
        SemanticModel model,
        IdentifierNameSyntax name,
        INamedTypeSymbol type,
        IReadOnlyList<string> stems
    )
    {
        foreach (var declaration in name.Ancestors().OfType<TypeDeclarationSyntax>())
        {
            if (
                model.GetDeclaredSymbol(declaration) is { } symbol
                && MemberTemplates(symbol, stems)
                    .Any(template =>
                        template == "{0}"
                        || FixedNameLevels.StemOf(name.Identifier.ValueText, template) is not null
                    )
            )
            {
                survey
                    .Classes[Template(symbol.Name, stems) ?? symbol.Name]
                    .Add(Template(type.Name, stems) ?? name.Identifier.ValueText);
            }
        }
    }

    /// <summary>修飾の付かない名前か（<c>X.Y</c> の <c>Y</c>・<c>global::X</c> の <c>X</c> を除く）</summary>
    internal static bool IsUnqualified(IdentifierNameSyntax name) =>
        name.Parent switch
        {
            MemberAccessExpressionSyntax access => access.Expression == name,
            QualifiedNameSyntax qualified => qualified.Left == name,
            AliasQualifiedNameSyntax => false,
            _ => true,
        };

    /// <summary>メンバーの名前も候補になる場所か（<c>X.Y</c> の先頭と、パターンの定数の場所）</summary>
    private static bool IsExpression(IdentifierNameSyntax name) =>
        name.Parent is MemberAccessExpressionSyntax or ConstantPatternSyntax;

    /// <summary>クラス（基底を含む）が宣言する、図の名前を含むメンバーの名前の作り</summary>
    private static HashSet<string> MemberTemplates(
        INamedTypeSymbol type,
        IReadOnlyList<string> stems
    )
    {
        var templates = new HashSet<string>(StringComparer.Ordinal);

        for (var current = type; current is not null; current = current.BaseType)
        {
            templates.UnionWith(
                current
                    .GetMembers()
                    .Where(member =>
                        !member.IsImplicitlyDeclared
                        && member.CanBeReferencedByName
                        && member.Locations.Any(location => location.IsInSource)
                    )
                    .Select(member => Template(member.Name, stems, keepsPlural: true))
                    .OfType<string>()
            );
        }

        return templates;
    }

    /// <summary>名前の中の図の名前を <c>{0}</c> に置き換える（図の名前を含まなければ null）</summary>
    /// <param name="name">名前</param>
    /// <param name="stems">図の名前（<see cref="StemsOf"/>）</param>
    /// <param name="keepsPlural">
    /// 複数形の s を残して <c>{0}s</c> にするか（DbSet の名前は必ず s で終わるので、s で終わらない型の名前を隠さない）
    /// </param>
    internal static string? Template(
        string name,
        IReadOnlyList<string> stems,
        bool keepsPlural = false
    )
    {
        var template = DiagramWord()
            .Replace(
                name,
                match =>
                    stems.Any(stem =>
                        match.Value.StartsWith(stem, StringComparison.OrdinalIgnoreCase)
                    )
                        ? keepsPlural && match.Value.EndsWith('s')
                            ? "{0}s"
                            : "{0}"
                        : match.Value
            );
        return template == name ? null : template;
    }

    /// <summary>
    /// 図の名前から作った語の形（図の名前は z で始まる小文字の 1 語で、番号と x が付くことがある。クエリの名前は query で始まる。
    /// 2 語の名前は、末尾が Value の列だけ）
    /// </summary>
    [GeneratedRegex(
        "(?:" + FixedNameContext.ValueSuffixedProperty + "|Z[a-z]+|Query)(?:[0-9]+X)?",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex DiagramWord();

    /// <summary>図の名前から、単数形と複数形で変わる末尾を除いたもの</summary>
    internal static List<string> StemsOf(ErDiagram diagram) =>
        [
            .. diagram
                .Entities.SelectMany(table =>
                    table.Columns.Select(column => column.Name).Append(table.TableName)
                )
                .Concat(diagram.Queries.Select(query => query.Name))
                .Concat(diagram.Queries.Select(query => query.ResultTypeName).OfType<string>())
                .Concat(
                    diagram.Queries.SelectMany(query => query.Fields.Select(field => field.Name))
                )
                .Concat(
                    diagram.Queries.SelectMany(query =>
                        query.Parameters.Select(parameter => parameter.Name)
                    )
                )
                .Select(name => name.Replace("_", "", StringComparison.Ordinal))
                .Select(name =>
                    name.EndsWith("ies", StringComparison.Ordinal)
                        ? name[..^3]
                        : name.TrimEnd('s', 'y')
                )
                .Distinct(StringComparer.Ordinal),
        ];

    /// <summary>方言に書ける型の全部を、列（NOT NULL と NULL を許す列）と主キーに置いた図</summary>
    /// <remarks>
    /// 総当たりの図（<see cref="FixedNameContext"/>）は型を選んで置くので、置いていない型が新しい名前を書かせないことを、この図との
    /// 比べ合わせで確かめる。
    /// </remarks>
    /// <param name="dialect">方言</param>
    /// <param name="hasSecondDialect">SQLite の実装も同じ出力に入れるか（2 つの方言で C# の型が違う列は、生成が断るので外す）</param>
    public static ErDiagram AllTypes(string dialect, bool hasSecondDialect)
    {
        var diagram = new ErDiagram { TargetDbms = dialect };
        var holder = new Entity { TableName = "zholderx" };
        FixedNameContext.AddColumn(
            holder,
            "zidx",
            FixedNameContext.TypeText(dialect, "int"),
            isKey: true
        );
        diagram.Entities.Add(holder);

        foreach (var (type, index) in ColumnRoleGrid.Types.Select((type, index) => (type, index)))
        {
            // SQL Server の real は float、SQLite の real は double になる
            if (
                type.Spellings.All(spelling => spelling.Dialect != dialect)
                || (hasSecondDialect && type.Name == "float")
            )
            {
                continue;
            }

            var text = FixedNameContext.TypeText(dialect, type.Name);
            var number = index.ToString(CultureInfo.InvariantCulture);
            FixedNameContext.AddColumn(holder, $"zplain{number}x", text);

            // 行バージョンの列は、1 つの表に 1 つだけで、NULL を許さず、主キーにもならない
            if (type.Name == ColumnRoleGrid.RowVersion)
            {
                continue;
            }

            FixedNameContext.AddColumn(holder, $"zloose{number}x", text, isNullable: true);

            // 除外する無制限バイナリは主キーにできない
            if (type.Name != ColumnRoleGrid.Unbounded)
            {
                var keyed = new Entity { TableName = $"zkeyed{number}x" };
                FixedNameContext.AddColumn(keyed, $"zkey{number}x", text, isKey: true);
                diagram.Entities.Add(keyed);
            }
        }

        return diagram;
    }

    /// <summary>総当たりの図（名前付きクエリを、パラメータ・結果型・結果型のフィールドの 1 つずつ足したもの）</summary>
    /// <param name="dialect">方言</param>
    public static ErDiagram GridDiagram(string dialect) =>
        FixedNameGrid
            .Diagram(
                [
                    new(
                        FixedNameSource.Parameter,
                        new("Zasked", FixedNameGroup.FromDiagram),
                        "zasked",
                        IsOmittable: true
                    ),
                    new(
                        FixedNameSource.ResultType,
                        new("Zpicked", FixedNameGroup.FromDiagram),
                        "Zpicked"
                    ),
                    new(
                        FixedNameSource.ResultField,
                        new("Zpicking", FixedNameGroup.FromDiagram),
                        "Zpicking"
                    ),
                ],
                dialect
            )
            .Diagram;
}

/// <summary>図の名前が型を隠しうる場所のガード（図の名前のメンバーを持つクラス・式の中の型の名前・修飾名の先頭）</summary>
public sealed class FixedNameHidingTests
{
    /// <summary>図の名前のメンバーを持つクラスと、その中で式に単純名で書く型</summary>
    /// <remarks>
    /// ここに載せた型は、同じ名前の列・表・ナビゲーションがあるときに隠れる。増やすときは、隠れるときに修飾して書くようにし、総当たり
    /// （<see cref="FixedNameGrid"/>）がその名前を試すことを確かめる。空のクラスは、隠しうる型を 1 つも書かない。
    /// </remarks>
    private static readonly Dictionary<string, string[]> Hideable = new(StringComparer.Ordinal)
    {
        ["GeneratedSyncTables"] =
        [
            "Convert",
            "CultureInfo",
            "DateTime",
            "DateTimeKind",
            "DateTimeOffset",
            "DateTimeStyles",
            "Guid",
            "StringComparer",
            "SyncKeyText",
            "TimeSpan",
            FixedNameHiding.ValueObjectType,
        ],
        ["{0}Entity"] = ["Array", "GeneratedDisplayNames", "SqlDbType"],
        ["{0}EditModel"] =
        [
            "Convert",
            "EditModelBaseCore",
            "EditModelInputFormat",
            "EditModelMessages",
            "GeneratedDisplayNames",
            FixedNameHiding.EntityType,
            FixedNameHiding.ValueObjectType,
        ],
        ["{0}"] = [],
        ["EfCore{0}Repository"] = [],
        ["GeneratedRemoteEndpoints"] = [],
        ["Http{0}RemoteRepository"] = [],
        ["I{0}Columns"] = [],
        ["I{0}RemoteRepository"] = [],
        ["InMemorySampleData"] = [],
        ["InMemory{0}Repository"] = [],
        ["QuickErDbContext"] = [],
        ["{0}Repository"] = [],
        ["{0}RepositoryBinaryStreamExtensions"] = [],
        ["{0}_{0}Request"] = [],
    };

    /// <summary>式の中に単純名で書く型の名前（図から決まる型を除く）</summary>
    internal static IReadOnlySet<string> HideableNames { get; } =
        Hideable
            .Values.SelectMany(names => names)
            .Where(name =>
                name is not (FixedNameHiding.ValueObjectType or FixedNameHiding.EntityType)
            )
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>式の中に単純名で書く、図から決まる型の型紙</summary>
    internal static IReadOnlySet<string> HideableTemplates { get; } =
        Hideable
            .Values.SelectMany(names => names)
            .Except(HideableNames)
            .ToHashSet(StringComparer.Ordinal);

    private static readonly Lazy<FixedNameHidingSurvey> Grid = new(() =>
        Union(
            FixedNameConfig.All,
            config => FixedNameHiding.Survey(FixedNameHiding.GridDiagram(config.Dialect), config)
        )
    );

    [Fact(
        DisplayName = "[生成の構成/名前] 図の名前のメンバーを持つクラスが、式の中に単純名で書く型は、一覧とちょうど一致する"
    )]
    public void Hideable_MatchesOutput() => Describe(Grid.Value).Should().Equal(Describe(Hideable));

    [Fact(DisplayName = "[生成の構成/名前] 修飾名は、どれも global:: から書く")]
    public void Qualifiers_MatchOutput() => Grid.Value.Qualifiers.Should().BeEmpty();

    [Fact(
        DisplayName = "[生成の構成/名前] 結果型の断りすぎ（断っているが、使っても壊れない名前）は、受け入れた差の一覧とちょうど一致する"
    )]
    public void NeedlessResultTypeRefusals_MatchTheList()
    {
        var needless = GeneratedFixedTypeNames
            .Runtime.Concat(GeneratedFixedTypeNames.FixedGenerated)
            .Concat(GeneratedFixedTypeNames.External)
            .Except(Grid.Value.SimpleTypes)
            .ToHashSet(StringComparer.Ordinal);

        // 失敗の文に差の全部を出す（集合のままだと 1 件しか出ない）
        string.Join(
                ", ",
                needless.Except(FixedNameNeedlessRefusals.ResultTypes).Order(StringComparer.Ordinal)
            )
            .Should()
            .BeEmpty(
                "断りすぎが増えた。名簿から外すか、受け入れる理由（{0}）に当たるか確かめて一覧へ足す",
                FixedNameNeedlessRefusals.Reason
            );
        string.Join(", ", FixedNameNeedlessRefusals.ResultTypes.Except(needless))
            .Should()
            .BeEmpty(
                "もう断りすぎでない（単純名で書くようになったか、名簿に無い）ので、一覧から外す"
            );
    }

    /// <remarks>
    /// 図から決まる型（エンティティと値オブジェクト）は、名前の一覧に入らない。値オブジェクトの型は、総当たりの図の列の全部から作った名前を
    /// 試す（<see cref="FixedNameContext.DerivedIdentifiers"/>）。図の名前から作るメンバーが図から決まる型を隠す形は、型紙どうしの重なりを
    /// 計算して流す（<see cref="FixedNameTemplateOverlapTests"/>）。生成が断るのは、列の名前がエンティティのクラスの名前と同じ形だけ。
    /// </remarks>
    [Fact(
        DisplayName = "[生成の構成/名前] 式の中に単純名で書く型の名前は、どれも総当たりが試す名前に入っている"
    )]
    public void Hideable_IsTriedByGrid() =>
        HideableNames
            .Except(FixedNameLevels.Names.Select(name => name.Identifier))
            .Should()
            .BeEmpty();

    [Fact(
        DisplayName = "[生成の構成/名前] 5 方言のどの型の列と主キーも、総当たりの図に無い型の名前を書かせない"
    )]
    public void Grid_CoversEveryColumnType()
    {
        var configs =
            from dialect in DialectNames.All
            from sync in dialect == DialectNames.SqlServer ? (bool[])[false, true] : [false]
            from valueObjects in (bool[])[true, false]
            select new FixedNameConfig(sync, valueObjects, false, dialect);
        var all = Union(
            [.. configs],
            config =>
                FixedNameHiding.Survey(
                    FixedNameHiding.AllTypes(config.Dialect, config.HasSync),
                    config
                )
        );

        all.Classes.SelectMany(pair => pair.Value.Select(name => $"{pair.Key}: {name}"))
            .Except(
                Grid.Value.Classes.SelectMany(pair =>
                    pair.Value.Select(name => $"{pair.Key}: {name}")
                )
            )
            .Should()
            .BeEmpty("足りない型の列か主キーを FixedNameContext に足す");
    }

    private static FixedNameHidingSurvey Union(
        IReadOnlyList<FixedNameConfig> configs,
        Func<FixedNameConfig, FixedNameHidingSurvey> survey
    )
    {
        var union = FixedNameHidingSurvey.Empty();

        foreach (var config in configs)
        {
            union.Add(survey(config));
        }

        return union;
    }

    private static List<string> Describe(FixedNameHidingSurvey survey) =>
        Describe(survey.Classes.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray()));

    private static List<string> Describe(IReadOnlyDictionary<string, string[]> classes) =>
        [
            .. classes
                .Select(pair =>
                    $"{pair.Key}: {string.Join(", ", pair.Value.Order(StringComparer.Ordinal))}"
                )
                .Order(StringComparer.Ordinal),
        ];
}
