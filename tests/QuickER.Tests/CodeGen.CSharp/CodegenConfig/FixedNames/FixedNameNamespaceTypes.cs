using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>図から決まる型と同じ名前の語を、生成コードの名前空間に置く表（型の全部 × 語の置き場所 × 構成）</summary>
/// <remarks>
/// <para>
/// 期待は手で並べず、コンパイラの答えから取る。型の名前を置いた設定で生成が通ったら、その生成物が警告 0 でコンパイルできる。断ったら、
/// 語の所を仮の綴り <see cref="Placeholder"/> にした生成物（生成は断らない）の綴りを型の名前へ書き換えたものがコンパイルできない。
/// 書く側で修飾して避けられる射影の結果型は、断ってよいのを、書き方では避けられない形（CS0101）だけにする。
/// </para>
/// <para>
/// 型は、図の名前を含む宣言の全部と射影の結果型を生成物から集める。生成器が図から新しい型を作るようになれば、組も増える。
/// </para>
/// </remarks>
internal static partial class FixedNameNamespaceTypes
{
    /// <summary>名前空間に置く仮の語</summary>
    private const string Placeholder = "Zplaceholder";

    /// <summary>射影の結果型（利用者が名前空間に使いそうな語）</summary>
    public const string ResultType = "Data";

    /// <summary>ルート名前空間（名前空間の途中に語を置く形が、ルートの中と外の両方になる）</summary>
    private const string Root = "Zapp";

    /// <summary>
    /// 構成（リモートと EF Core・インメモリのある形と、同期だけの形。EditModel が受ける契約の面が 2 つで違う）と、インメモリだけの形
    /// </summary>
    private static readonly Dictionary<string, CodeGenerationOptions> Configs = new(
        StringComparer.Ordinal
    )
    {
        ["Remote"] = Base() with
        {
            RepositoryDialects = [DialectNames.SqlServer],
            GenerateEfCoreRepositories = true,
            GenerateInMemoryRepositories = true,
            GenerateRemoteContracts = true,
            GenerateRemoteServices = true,
            GenerateOpenApi = true,
        },
        ["Sync"] = Base() with
        {
            RepositoryDialects = [DialectNames.SqlServer, DialectNames.Sqlite],
            GenerateSyncSupport = true,
        },
        [InMemoryOnly] = Base() with
        {
            GenerateRepositories = false,
            GenerateInMemoryRepositories = true,
        },
    };

    /// <summary>インメモリだけを生成する構成（ほかの構成では、同じ名前空間のほかの実装が書く型に、インメモリの実装が書く型が隠れる）</summary>
    private const string InMemoryOnly = "InMemory";

    /// <summary>インメモリだけの構成で流す、実装の名前空間に語を置く場所</summary>
    private static readonly IReadOnlyList<string> InMemoryPlaces =
    [
        "split/repository-outside",
        "layered/infrastructure-last",
    ];

    /// <summary>語の置き場所（名前と、仮の語を置いた設定）</summary>
    private static readonly Dictionary<
        string,
        Func<CodeGenerationOptions, CodeGenerationOptions>
    > Places = new(StringComparer.Ordinal)
    {
        ["one-file/root"] = options => options with { RootNamespace = $"{Root}.{Placeholder}" },
        ["one-file/repository-in-root"] = options =>
            options with
            {
                RepositoryNamespace = InRoot,
                RepositoryDialects = [DialectNames.SqlServer],
                GenerateSyncSupport = false,
            },
        ["two-dialects/repository-in-root"] = options =>
            options with
            {
                RepositoryNamespace = InRoot,
                RepositoryDialects = [DialectNames.SqlServer, DialectNames.Sqlite],
                GenerateEfCoreRepositories = false,
            },
        ["split/root-whole"] = options =>
            options with
            {
                SplitFilesByCategory = true,
                RootNamespace = Placeholder,
            },
        ["split/root-last"] = options =>
            options with
            {
                SplitFilesByCategory = true,
                RootNamespace = $"{Root}.{Placeholder}",
            },
        ["split/entity-in-root"] = options => Split(options) with { EntityNamespace = InRoot },
        ["split/entity-outside"] = options => Split(options) with { EntityNamespace = Outside },
        ["split/edit-model-in-root"] = options =>
            Split(options) with
            {
                EditModelNamespace = InRoot,
            },
        ["split/edit-model-outside"] = options =>
            Split(options) with
            {
                EditModelNamespace = Outside,
            },
        ["split/mapper-in-root"] = options => Split(options) with { MapperNamespace = InRoot },
        ["split/mapper-outside"] = options => Split(options) with { MapperNamespace = Outside },
        ["split/mapper-in-entities"] = options =>
            Split(options) with
            {
                MapperNamespace = $"{Root}.Entities.{Placeholder}",
            },
        ["split/mapper-in-edit-models"] = options =>
            Split(options) with
            {
                MapperNamespace = $"{Root}.EditModels.{Placeholder}.Inner",
            },
        ["split/repository-in-root"] = options =>
            Split(options) with
            {
                RepositoryNamespace = InRoot,
            },
        ["split-named/repository-in-root"] = options =>
            FixedNameLayouts.Apply("split-named", options) with
            {
                RepositoryNamespace = InRoot,
            },
        ["layered/repository-in-root"] = options =>
            Layered(options) with
            {
                RepositoryNamespace = InRoot,
            },
        ["split/repository-outside"] = options =>
            Split(options) with
            {
                RepositoryNamespace = Outside,
            },
        ["split/value-object-in-root"] = options =>
            Split(options) with
            {
                ValueObjectNamespace = InRoot,
            },
        ["split/value-object-outside"] = options =>
            Split(options) with
            {
                ValueObjectNamespace = Outside,
            },
        ["split/entity-in-repositories"] = options =>
            Split(options) with
            {
                EntityNamespace = $"{Root}.Repositories.{Placeholder}",
            },
        ["split/entity-in-value-objects"] = options =>
            Split(options) with
            {
                EntityNamespace = $"{Root}.ValueObjects.{Placeholder}",
            },
        ["split/runtime-in-root"] = options => Split(options) with { RuntimeNamespace = InRoot },
        ["layered/domain-whole"] = options =>
            Layered(options) with
            {
                DomainLayerDirectory = Placeholder,
            },
        ["layered/domain-last"] = options =>
            Layered(options) with
            {
                DomainLayerDirectory = $"{Root}.{Placeholder}",
            },
        ["layered/presentation-last"] = options =>
            Layered(options) with
            {
                PresentationLayerDirectory = $"{Root}.{Placeholder}",
            },
        ["layered/infrastructure-whole"] = options =>
            Layered(options) with
            {
                InfrastructureLayerDirectory = Placeholder,
            },
        ["layered/infrastructure-last"] = options =>
            Layered(options) with
            {
                InfrastructureLayerDirectory = $"{Root}.{Placeholder}",
            },
        ["layered/server-last"] = options =>
            Layered(options) with
            {
                ServerLayerDirectory = $"{Root}.{Placeholder}",
            },
    };

    private static string InRoot => $"{Root}.{Placeholder}";

    private static string Outside => $"Zother.{Placeholder}.Inner";

    /// <summary>行（構成/置き場所）</summary>
    public static IEnumerable<string> RowIds =>
        from config in Configs.Keys
        from place in Places.Keys
        where config != InMemoryOnly || InMemoryPlaces.Contains(place)
        select $"{config}/{place}";

    /// <summary><c>RepositoryNamespace</c> の最後の語が射影の結果型と同じ設定で、生成が断るか</summary>
    /// <param name="place">語の置き場所</param>
    public static bool RefusesResultType(string place) =>
        Errors(
                CodegenRunner.Generate(
                    Diagram(),
                    DialectNames.SqlServer,
                    With(Places[place](Configs["Remote"]), ResultType)
                )
            )
            .Any(refusal => IsCollision(refusal, ResultType));

    private static bool IsCollision(IdentifiedDiagnostic refusal, string type) =>
        refusal.Key == nameof(Strings.CodeGen_Error_GeneratedTypeNameIsNamespace)
        && refusal.Arguments.Contains(type);

    /// <summary>断る答えとコンパイラの答えが違う型（無ければ空）と、断った型の数</summary>
    /// <param name="id">行の Id</param>
    public static (IReadOnlyList<string> Disagreements, int Refused, int Accepted) Survey(string id)
    {
        var separator = id.IndexOf('/', StringComparison.Ordinal);
        var options = Places[id[(separator + 1)..]](Configs[id[..separator]]);
        var template = CodegenRunner.Generate(Diagram(), DialectNames.SqlServer, options);
        Errors(template).Should().BeEmpty($"{id} の仮の語の図は生成できる");
        var parsed = new Dictionary<(string FileName, string Content), SyntaxTree>();
        Problem(template, Placeholder, parsed)
            .Should()
            .BeNull($"{id} の仮の語の生成物はコンパイルできる");

        var disagreements = new List<string>();
        var refusedCount = 0;
        var types = TypesOf(template);

        foreach (var type in types)
        {
            var result = CodegenRunner.Generate(
                Diagram(),
                DialectNames.SqlServer,
                With(options, type)
            );

            if (Errors(result) is not [var refusal] || !IsCollision(refusal, type))
            {
                if (
                    (FixedNameRunner.RefusalProblem(result) ?? Problem(result, type, parsed)) is
                    { } problem
                )
                {
                    disagreements.Add($"{type}: {problem}");
                }

                continue;
            }

            refusedCount++;
            var unavoidable = Problem(template, type, parsed, DiagnosticSeverity.Error);

            if (
                unavoidable is null
                || (type == ResultType && !unavoidable.Contains("CS0101", StringComparison.Ordinal))
            )
            {
                disagreements.Add(
                    $"{type}: 断らなくてよい（{unavoidable ?? "コンパイルできる"}）のに断った: {refusal.Message}"
                );
            }
        }

        return (disagreements, refusedCount, types.Count - refusedCount);
    }

    private static CodeGenerationOptions Base() =>
        new()
        {
            RootNamespace = Root,
            GenerateEditModels = true,
            GenerateMappers = true,
            GenerateRepositories = true,
            GenerateValueObjects = true,
            ExcludeUnboundedBinaryColumns = true,
        };

    private static CodeGenerationOptions Split(CodeGenerationOptions options) =>
        options with
        {
            SplitFilesByCategory = true,
        };

    private static CodeGenerationOptions Layered(CodeGenerationOptions options) =>
        options with
        {
            LayeredOutput = true,
        };

    /// <summary>設定の仮の語を型の名前にする</summary>
    private static CodeGenerationOptions With(CodeGenerationOptions options, string type)
    {
        string? Put(string? text) => text?.Replace(Placeholder, type, StringComparison.Ordinal);

        return options with
        {
            RootNamespace = Put(options.RootNamespace)!,
            RuntimeNamespace = Put(options.RuntimeNamespace),
            EntityNamespace = Put(options.EntityNamespace),
            EditModelNamespace = Put(options.EditModelNamespace),
            MapperNamespace = Put(options.MapperNamespace),
            RepositoryNamespace = Put(options.RepositoryNamespace),
            ValueObjectNamespace = Put(options.ValueObjectNamespace),
            DomainLayerDirectory = Put(options.DomainLayerDirectory),
            PresentationLayerDirectory = Put(options.PresentationLayerDirectory),
            InfrastructureLayerDirectory = Put(options.InfrastructureLayerDirectory),
            ServerLayerDirectory = Put(options.ServerLayerDirectory),
        };
    }

    /// <summary>図（単一の主キーで互いに参照する 2 表と、Repository を持たない複合主キーの表）</summary>
    /// <remarks>
    /// 値オブジェクトは、書くファイルの違う役割（単一の主キー・複合の主キー・行バージョン・無制限バイナリ・クエリのパラメータ・
    /// 結果型のフィールド・どれでもない列）ごとに 1 つずつ置く。パラメータの列は、複合主キーの表を参照するので見本の値を持たない表に
    /// 置く（インメモリで、見本の値が書く所と、クエリが書く所を分ける）。
    /// </remarks>
    private static ErDiagram Diagram()
    {
        var diagram = new ErDiagram { TargetDbms = DialectNames.SqlServer };
        var item = new Entity { TableName = "zitems" };
        var code = FixedNameContext.AddColumn(item, "zcode", "nvarchar(20)", isKey: true);
        FixedNameContext.AddColumn(item, "zlabel", "nvarchar(20)", isNullable: true);
        FixedNameContext.AddColumn(item, "zblob", "varbinary(max)", isNullable: true);
        var unique = FixedNameContext.AddColumn(item, "zunique", "nvarchar(20)");
        item.UniqueConstraints.Add(
            new UniqueConstraint { Name = "UQ_zitems_zunique", ColumnIds = [unique.Id] }
        );
        var field = FixedNameContext.AddColumn(item, "zfield", "nvarchar(20)", isNullable: true);
        FixedNameContext.AddColumn(item, "zver", "rowversion");
        var note = new Entity { TableName = "znotes" };
        FixedNameContext.AddColumn(note, "znumber", "int", isKey: true);
        var noteItem = FixedNameContext.AddColumn(note, "zcode", "nvarchar(20)");
        var parameter = FixedNameContext.AddColumn(
            note,
            "zparameter",
            "nvarchar(20)",
            isNullable: true
        );
        FixedNameContext.AddColumn(note, "zver", "rowversion");
        var pair = new Entity { TableName = "zpairs" };
        diagram.Entities.AddRange([item, note, pair]);
        FixedNameContext.Relate(diagram, item, code, note, noteItem, RelationshipType.OneToMany);
        diagram.Relationships.Add(
            new Relationship
            {
                SourceEntityId = pair.Id,
                TargetEntityId = note.Id,
                Type = RelationshipType.OneToMany,
                ColumnPairs =
                [
                    .. from name in (string[])["zleft", "zright"]
                    let key = FixedNameContext.AddColumn(pair, name, "int", isKey: true)
                    let foreign = FixedNameContext.AddColumn(note, name, "int")
                    select new RelationshipColumnPair(key.Id, foreign.Id),
                ],
            }
        );
        var query = new QueryDefinition
        {
            EntityId = item.Id,
            Name = "ListLabels",
            Returns = QueryReturnShape.Projection,
            ResultTypeName = ResultType,
        };
        query.Fields.Add(new ProjectionField { Name = "Label", SourceColumnId = field.Id });
        diagram.Queries.Add(query);
        var filter = new QueryDefinition
        {
            EntityId = note.Id,
            Name = "ListByParameter",
            Returns = QueryReturnShape.List,
            Condition = "zparameter = @value",
        };
        filter.Parameters.Add(new QueryParameter { Name = "value", SourceColumnId = parameter.Id });
        diagram.Queries.Add(filter);
        return diagram;
    }

    /// <summary>生成物と、それに足す宣言の構文木</summary>
    /// <param name="content">C# のソース</param>
    internal static SyntaxTree Parse(string content) => CSharpSyntaxTree.ParseText(content);

    /// <summary>生成物が宣言する、図の名前を含む型と射影の結果型の名前</summary>
    private static IReadOnlyList<string> TypesOf(CodeGenerationResult result) =>
        [
            .. Sources(result)
                .SelectMany(source =>
                    FixedNameNamespaceTypes
                        .Parse(source.Content)
                        .GetRoot()
                        .DescendantNodes(node => node is not TypeDeclarationSyntax)
                        .OfType<BaseTypeDeclarationSyntax>()
                )
                .Select(declaration => declaration.Identifier.ValueText)
                .Where(name => DiagramWord().IsMatch(name))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

    /// <summary>仮の語を書き換えた生成物のコンパイルの問題のうち、最初に見つかる 1 つ（無ければ null）</summary>
    /// <remarks>
    /// 宣言（CS0101）を先に、本体を後に調べる。図の名前が 1 つも現れないファイル（共有ランタイム）の本体は、図から決まる型の名前の
    /// 名前空間では変わらないので、仮の語のときだけ調べる。名前が自由な射影の結果型は、共有ランタイムが書く名前とも同じになりうるので、
    /// 全部のファイルを調べる。
    /// </remarks>
    /// <param name="result">仮の語か型の名前で生成した結果</param>
    /// <param name="word">仮の語へ当てる語</param>
    /// <param name="parsed">行の中で使い回す構文木（型ごとに変わるのは、名前空間を書くファイルだけ）</param>
    /// <param name="minimum">問題とみなす重さ</param>
    private static string? Problem(
        CodeGenerationResult result,
        string word,
        IDictionary<(string FileName, string Content), SyntaxTree> parsed,
        DiagnosticSeverity minimum = DiagnosticSeverity.Warning
    ) =>
        GeneratedCodeCompiler
            .DiagnoseLazily(
                Sources(result)
                    .Select(source =>
                        (
                            source.FileName,
                            source.Content.Replace(Placeholder, word, StringComparison.Ordinal)
                        )
                    ),
                $"FixedNameNamespaceTypes.{Guid.NewGuid():N}",
                content => word is Placeholder or ResultType || DiagramWord().IsMatch(content),
                parsed
            )
            .Where(diagnostic => diagnostic.Severity >= minimum)
            .Select(GeneratedCodeDiagnostics.Describe)
            .FirstOrDefault();

    private static IEnumerable<(string FileName, string Content)> Sources(
        CodeGenerationResult result
    ) =>
        result
            .Files.Where(file => file.FileName.EndsWith(".g.cs", StringComparison.Ordinal))
            .Select(file => (FileLayoutOracle.PathOf(file), file.Content));

    private static List<IdentifiedDiagnostic> Errors(CodeGenerationResult result) =>
        [
            .. result
                .Diagnostics.Where(diagnostic =>
                    diagnostic.Severity == GenerationDiagnosticSeverity.Error
                )
                .Select(DiagnosticMatcher.Identify),
        ];

    [GeneratedRegex(
        "Zitem|Znote|Zpair|Zcode|Zlabel|Zblob|Zunique|Zparameter|Zfield|Zver|Znumber|Zleft|Zright|^Data$",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex DiagramWord();
}

/// <summary>図から決まる型と同じ名前の名前空間を、生成がちょうどコンパイルできない組だけ断ることを確かめるテストクラス</summary>
/// <remarks>行は構成と分け方で 4 つのクラスへ分ける（xUnit は同じクラスの行を並列に流さない）。</remarks>
public sealed class FixedNameNamespaceTypeTests
{
    /// <summary>4 つのクラスの行を合わせると、表の全部とちょうど一致する</summary>
    [Fact(
        DisplayName = "[生成の構成/名前] 名前空間と型の表の行は、4 つのクラスのどれか 1 つが流す"
    )]
    public void Classes_CoverEveryRow() =>
        FixedNameNamespaceTypeRemoteSplitTests
            .RowIds()
            .Concat(FixedNameNamespaceTypeRemoteTests.RowIds())
            .Concat(FixedNameNamespaceTypeSyncSplitTests.RowIds())
            .Concat(FixedNameNamespaceTypeSyncTests.RowIds())
            .Select(row => row.Data)
            .Should()
            .BeEquivalentTo(FixedNameNamespaceTypes.RowIds);

    /// <summary>行の型の全部で、断る答えとコンパイラの答えが一致することを確かめる</summary>
    /// <param name="id">行の Id</param>
    internal static void Check(string id)
    {
        var (disagreements, refused, accepted) = FixedNameNamespaceTypes.Survey(id);

        string.Join(Environment.NewLine, disagreements)
            .Should()
            .BeEmpty($"{id}（断った型 {refused}・通した型 {accepted}）");
        (refused + accepted).Should().BeGreaterThan(15, "図の名前を含む型を集めている");
    }

    /// <summary>行のうち、条件に合うもの</summary>
    /// <param name="belongs">流すクラスの行か</param>
    internal static TheoryData<string> Rows(Func<string, bool> belongs) =>
        new(FixedNameNamespaceTypes.RowIds.Where(belongs));

    /// <summary>射影の結果型と同じ名前の <c>RepositoryNamespace</c> の、分け方ごとの答え</summary>
    /// <param name="place">語の置き場所</param>
    /// <param name="refused">断るか（断るのは、結果型を宣言する名前空間の中に同じ名前の名前空間ができる形だけ）</param>
    [Theory(
        DisplayName = "[生成の構成/名前] 射影の結果型と同じ名前の Repository の名前空間は、型と名前空間が重なる分け方だけを断る"
    )]
    [InlineData("one-file/repository-in-root", false)]
    [InlineData("two-dialects/repository-in-root", true)]
    [InlineData("split/repository-in-root", false)]
    [InlineData("split-named/repository-in-root", false)]
    [InlineData("layered/repository-in-root", false)]
    public void ResultTypeNamespace_IsRefusedOnlyWhenDuplicated(string place, bool refused) =>
        FixedNameNamespaceTypes.RefusesResultType(place).Should().Be(refused);
}

/// <summary>名前空間と型の表のうち、リモートと EF Core の構成の、カテゴリで分ける出力を流すテストクラス</summary>
public sealed class FixedNameNamespaceTypeRemoteSplitTests
{
    /// <summary>行</summary>
    public static TheoryData<string> RowIds() =>
        FixedNameNamespaceTypeTests.Rows(id =>
            id.StartsWith("Remote/split/", StringComparison.Ordinal)
        );

    /// <inheritdoc cref="FixedNameNamespaceTypeTests.Check"/>
    [Theory(
        DisplayName = "[生成の構成/名前] 図から決まる型と同じ名前の名前空間は、コンパイルできない組だけを断る（リモート・分割）"
    )]
    [MemberData(nameof(RowIds))]
    public void Namespace_IsRefusedExactlyWhenUncompilable(string id) =>
        FixedNameNamespaceTypeTests.Check(id);
}

/// <summary>名前空間と型の表のうち、リモートと EF Core の構成の、残りの分け方を流すテストクラス</summary>
public sealed class FixedNameNamespaceTypeRemoteTests
{
    /// <summary>行</summary>
    public static TheoryData<string> RowIds() =>
        FixedNameNamespaceTypeTests.Rows(id =>
            id.StartsWith("Remote/", StringComparison.Ordinal)
            && !id.StartsWith("Remote/split/", StringComparison.Ordinal)
        );

    /// <inheritdoc cref="FixedNameNamespaceTypeTests.Check"/>
    [Theory(
        DisplayName = "[生成の構成/名前] 図から決まる型と同じ名前の名前空間は、コンパイルできない組だけを断る（リモート・残り）"
    )]
    [MemberData(nameof(RowIds))]
    public void Namespace_IsRefusedExactlyWhenUncompilable(string id) =>
        FixedNameNamespaceTypeTests.Check(id);
}

/// <summary>名前空間と型の表のうち、同期の構成の、カテゴリで分ける出力を流すテストクラス</summary>
public sealed class FixedNameNamespaceTypeSyncSplitTests
{
    /// <summary>行</summary>
    public static TheoryData<string> RowIds() =>
        FixedNameNamespaceTypeTests.Rows(id =>
            id.StartsWith("Sync/split/", StringComparison.Ordinal)
        );

    /// <inheritdoc cref="FixedNameNamespaceTypeTests.Check"/>
    [Theory(
        DisplayName = "[生成の構成/名前] 図から決まる型と同じ名前の名前空間は、コンパイルできない組だけを断る（同期・分割）"
    )]
    [MemberData(nameof(RowIds))]
    public void Namespace_IsRefusedExactlyWhenUncompilable(string id) =>
        FixedNameNamespaceTypeTests.Check(id);
}

/// <summary>名前空間と型の表のうち、同期の構成の残りの分け方と、インメモリだけの構成を流すテストクラス</summary>
public sealed class FixedNameNamespaceTypeSyncTests
{
    /// <summary>行</summary>
    public static TheoryData<string> RowIds() =>
        FixedNameNamespaceTypeTests.Rows(id =>
            !id.StartsWith("Remote/", StringComparison.Ordinal)
            && !id.StartsWith("Sync/split/", StringComparison.Ordinal)
        );

    /// <inheritdoc cref="FixedNameNamespaceTypeTests.Check"/>
    [Theory(
        DisplayName = "[生成の構成/名前] 図から決まる型と同じ名前の名前空間は、コンパイルできない組だけを断る（同期・残りと、インメモリだけ）"
    )]
    [MemberData(nameof(RowIds))]
    public void Namespace_IsRefusedExactlyWhenUncompilable(string id) =>
        FixedNameNamespaceTypeTests.Check(id);
}

/// <summary>射影の結果型に使えない名前空間の語を、コンパイラの答えから確かめるテストクラス</summary>
public sealed class FixedNameContractNamespaceTests
{
    /// <summary>
    /// 生成物の名前空間に現れる語の全部を、結果型と同じ所で宣言する型の名前にしてコンパイルし、2 重の宣言（CS0101）になる語を集める
    /// </summary>
    /// <remarks>
    /// 生成器の既定の語が変わるか、契約の名前空間の中に新しい名前空間ができると、一覧と食い違って赤になる。利用者が決める名前空間の語は
    /// 流さない（既定の名前空間で分ける出力だけ）。
    /// </remarks>
    [Fact(
        DisplayName = "[生成の構成/名前] 結果型に使えない名前空間の語は、既定の出力で 2 重の宣言になる語とちょうど一致する"
    )]
    public void Words_MatchCompiler()
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var config in FixedNameConfig.All)
        {
            foreach (var layout in (string?[])[null, "split", "layered"])
            {
                found.UnionWith(DuplicateWords(config with { Layout = layout }));
            }
        }

        found.Should().Equal(FixedNameRefusals.ContractNamespaceWords);
    }

    private static IEnumerable<string> DuplicateWords(FixedNameConfig config)
    {
        var result = CodegenRunner.Generate(
            FixedNameHiding.GridDiagram(config.Dialect),
            config.Dialect,
            FixedNameGrid.Options(config)
        );
        var trees = result
            .Files.Where(file => file.FileName.EndsWith(".g.cs", StringComparison.Ordinal))
            .Select(file => FixedNameNamespaceTypes.Parse(file.Content))
            .ToList();
        var namespaces = trees
            .SelectMany(tree =>
                tree.GetRoot()
                    .DescendantNodes(node => node is not TypeDeclarationSyntax)
                    .OfType<BaseNamespaceDeclarationSyntax>()
            )
            .ToList();
        // 射影の結果型は、契約のインターフェイスと同じ名前空間に宣言する
        var contract = namespaces
            .Single(space =>
                space
                    .Members.OfType<InterfaceDeclarationSyntax>()
                    .Any(type => type.Identifier.ValueText == "IZwidgetRepository")
            )
            .Name.ToString();
        var words = namespaces
            .SelectMany(space => space.Name.ToString().Split('.'))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

        return CSharpCompilation
            .Create(
                "FixedNameContractNamespace",
                trees.Append(
                    FixedNameNamespaceTypes.Parse(
                        $"namespace {contract};\n"
                            + string.Join('\n', words.Select(word => $"class {word};"))
                    )
                )
            )
            .GetDeclarationDiagnostics()
            .Where(diagnostic => diagnostic.Id == "CS0101")
            .Select(diagnostic =>
                diagnostic
                    .Location.SourceTree!.GetRoot()
                    .FindToken(diagnostic.Location.SourceSpan.Start)
                    .ValueText
            )
            .ToList();
    }
}
