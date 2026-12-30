using AwesomeAssertions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>1 回で流す行（構成と、1 つの図にまとめる出どころの組）</summary>
/// <param name="Config">構成</param>
/// <param name="Sheet">出どころの組</param>
internal sealed record FixedNameRow(FixedNameConfig Config, FixedNameSheet Sheet)
{
    /// <summary>行の Id</summary>
    public string Id => $"{Config}/{Sheet}";
}

/// <summary>行をクラスへ分ける（xUnit は同じクラスの Theory の行を並列に流さないため、普段の行は 1 クラスに 1 つにする）</summary>
/// <remarks>
/// <para>
/// ランタイムを生成物に含める形はコンパイルが重いので、普段は射影の結果型を持つ図の 1 行だけにする（利用者の名前空間に置く型が、
/// ランタイムの中の単純名と名前空間の先頭の語を隠す形は、結果型だけが作る）。PostgreSQL の図は、配列の列の初期値を持つエンティティの
/// メンバーだけが SQL Server の図と違うので、普段は列の図の 1 行だけにする。名前と出どころの組は、SQL Server の普段の行がどれも全部流す。
/// </para>
/// <para>
/// クラスの MemberData の和が行とちょうど一致することは <see cref="FixedNameGridTests.Parts_CoverEveryRowOnce"/> が確かめる。
/// </para>
/// </remarks>
internal static class FixedNameParts
{
    /// <summary>行の全部（構成 × 図）</summary>
    public static IReadOnlyList<FixedNameRow> All { get; } =
    [
        .. from sheet in Enum.GetValues<FixedNameSheet>()
        from config in FixedNameConfig.All
        select new FixedNameRow(config, sheet),
    ];

    /// <summary>
    /// 普段の行（SQL Server の図は、ランタイムを含めない構成 × 図の全部と、含める構成 × 結果型を持つ図の 1 つ。PostgreSQL の図は 1 つ）
    /// </summary>
    public static IReadOnlyList<FixedNameRow> Regular { get; } =
    [
        .. All.Where(row =>
            row switch
            {
                { Config: { Dialect: not DialectNames.SqlServer } config } => config.HasValueObjects
                    && row.Sheet == FixedNameSheet.Columns,
                { Config.HasInlineRuntime: true } => row
                    is {
                        Sheet: FixedNameSheet.Queries,
                        Config: { HasSync: false, HasValueObjects: false }
                    },
                _ => true,
            }
        ),
    ];

    /// <summary>夜間の行（普段の行に無いもの）</summary>
    public static IReadOnlyList<FixedNameRow> Nightly { get; } = [.. All.Except(Regular)];

    /// <summary>夜間の行の決め方（種＝夜間の行の番号）。普段は 1 つだけ、夜間は全部を流す</summary>
    public static SeedSettings NightlySeeds { get; } =
        new("QUICKER_FIXED_NAME_NIGHTLY_ROWS", 1, Nightly.Count, firstSeed: 0);

    /// <summary>普段の行のうち <paramref name="part"/> 番目のクラスが受け持つものの Id</summary>
    /// <param name="part">クラスの番号（0 から）</param>
    public static TheoryData<string> RegularIds(int part) => new(Regular[part].Id);

    /// <summary>夜間の行のうち、いまのプロファイルで流すものの Id</summary>
    public static TheoryData<string> NightlyIds() =>
        new(
            SeedSource
                .Resolve(NightlySeeds)
                .Seeds.Where(seed => seed < Nightly.Count)
                .Select(seed => Nightly[seed].Id)
        );

    /// <summary>行を流す</summary>
    /// <param name="id">行の Id</param>
    public static void Run(string id)
    {
        var row = All.Single(candidate => candidate.Id == id);
        FixedNameRunner.Run(row.Config, row.Sheet);
    }
}

/// <summary>名前 × 出どころの総当たりの表のガード（名簿・型紙・網羅・分け方・宣言の空振り）</summary>
public sealed class FixedNameGridTests
{
    [Fact(
        DisplayName = "[生成の構成/名前] 名簿の名前は、どれも名前の変換器が作れる綴りで、表に入っている"
    )]
    public void Names_IncludeTheWholeCatalogs()
    {
        var catalog = GeneratedFixedTypeNames
            .Runtime.Concat(GeneratedFixedTypeNames.FixedGenerated)
            .Concat(GeneratedFixedTypeNames.External)
            .Concat(GeneratedFixedMemberNames.EntityAndEditModelMembers)
            .Concat(GeneratedFixedMemberNames.SyncTablesFixed)
            .Concat(GeneratedFixedMemberNames.SyncTablesInherited)
            .Select(name => name[0] == '_' ? char.ToUpperInvariant(name[1]) + name[2..] : name)
            .Distinct(StringComparer.Ordinal);

        catalog
            .Except(FixedNameLevels.Names.Select(name => name.Identifier))
            .Should()
            .BeEmpty("識別子にできない名前が名簿に入ったら、置き方（RawText）を決める");
    }

    /// <summary>
    /// 表 1 つ・列 1 本から決まる型とメンバーの名前が、型紙の全部とちょうど一致することを検証する
    /// </summary>
    /// <remarks>
    /// 生成器が新しい種類の型かメンバーを作るようになると、型紙に足すまで赤になる（足すと、その型紙に当てはまる名簿の名前の語幹が
    /// 表に入る）。
    /// </remarks>
    [Fact(
        DisplayName = "[生成の構成/名前] 派生名の型紙は、全部の構成の生成物が宣言する名前と一致する"
    )]
    public void Templates_MatchOutput()
    {
        var types = new HashSet<string>(StringComparer.Ordinal);
        var members = new HashSet<string>(StringComparer.Ordinal);

        foreach (var config in FixedNameConfig.All)
        {
            var result = CodegenRunner.Generate(
                FixedNameGrid.Diagram([], config.Dialect).Diagram,
                config.Dialect,
                FixedNameGrid.Options(config)
            );
            var declarations = result
                .Files.Select(file => CSharpSyntaxTree.ParseText(file.Content).GetRoot())
                .SelectMany(root => root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
                .ToList();
            types.UnionWith(declarations.Select(type => type.Identifier.ValueText));
            members.UnionWith(
                declarations
                    .OfType<TypeDeclarationSyntax>()
                    .Where(type =>
                        type.Identifier.ValueText is "ZqueriedEntity" or "ZqueriedEditModel"
                    )
                    .SelectMany(type => type.Members)
                    .SelectMany(NamesOf)
            );
        }

        TemplatesIn(types, "Zqueried")
            .Should()
            .BeEquivalentTo(FixedNameLevels.TableTemplates, "表から決まる型");
        TemplatesIn(types, "Zcode")
            .Concat(TemplatesIn(members, "Zcode"))
            .Distinct()
            .Should()
            .BeEquivalentTo(
                ["{0}", .. FixedNameLevels.ColumnTemplates],
                "列から決まる型とメンバー"
            );
    }

    private static IEnumerable<string> TemplatesIn(IEnumerable<string> names, string stem) =>
        names
            .Where(name => name.Contains(stem, StringComparison.Ordinal))
            .Select(name => name.Replace(stem, "{0}", StringComparison.Ordinal))
            // 内部のフィールド（_ と小文字で始まる）は、同じ名前のプロパティと組で現れる
            .Select(name => name[0] == '_' ? char.ToUpperInvariant(name[1]) + name[2..] : name)
            .Distinct(StringComparer.Ordinal);

    private static IEnumerable<string> NamesOf(MemberDeclarationSyntax member) =>
        member switch
        {
            PropertyDeclarationSyntax property => [property.Identifier.ValueText],
            MethodDeclarationSyntax method => [method.Identifier.ValueText],
            EventDeclarationSyntax @event => [@event.Identifier.ValueText],
            BaseFieldDeclarationSyntax field => field.Declaration.Variables.Select(variable =>
                variable.Identifier.ValueText
            ),
            _ => [],
        };

    [Fact(DisplayName = "[生成の構成/名前] 普段と夜間の行は、次元表の網羅すべき組をすべて含む")]
    public void Coverage_MatchesGaps()
    {
        var counter = new CoverageCounter(FixedNameDimensions.Table);

        foreach (var row in FixedNameParts.All)
        {
            foreach (var entry in FixedNameGrid.CasesOf(row.Sheet))
            {
                counter.Observe(FixedNameDimensions.LevelsOf(row.Config, entry));
            }
        }

        var report = counter.Report();
        report.WriteSummary();
        report.AssertGaps(FixedNameDimensions.Gaps, "FixedNames");
    }

    [Fact(
        DisplayName = "[生成の構成/名前] 行を分けたクラスの和は、普段の行とちょうど一致する（重ならず欠けない）"
    )]
    public void Parts_CoverEveryRowOnce()
    {
        typeof(FixedNameTests)
            .Assembly.GetTypes()
            .Where(type =>
                type.Namespace == typeof(FixedNameTests).Namespace
                && type.Name.StartsWith(nameof(FixedNameTests), StringComparison.Ordinal)
            )
            .SelectMany(type =>
                (TheoryData<string>)
                    type.GetMethod(nameof(FixedNameTests.RowIds))!.Invoke(null, null)!
            )
            .Select(row => row.Data)
            .Should()
            .OnlyHaveUniqueItems()
            .And.BeEquivalentTo(FixedNameParts.Regular.Select(row => row.Id));
    }

    [Fact(DisplayName = "[生成の構成/名前] 断る組の宣言は、どれも普段の組の 1 つ以上に当たる")]
    public void Refusals_ApplyToSomeCase()
    {
        foreach (var refusal in FixedNameRefusals.All)
        {
            RegularCases()
                .Should()
                .Contain(cell => refusal.Applies(cell.Config, cell.Entry), "{0}", refusal.Reason);
        }
    }

    [Fact(
        DisplayName = "[生成の構成/名前] 既知の失敗の原因は、どれも普段の組の 1 つ以上に当たる（夜間だけに隠れない）"
    )]
    public void KnownCauses_ApplyToSomeRegularCase()
    {
        foreach (var cause in FixedNameKnownFailures.Causes)
        {
            RegularCases()
                .Should()
                .Contain(cell => cause.Applies(cell.Config, cell.Entry), "{0}", cause.Finding);
        }
    }

    private static IEnumerable<(FixedNameConfig Config, FixedNameCase Entry)> RegularCases() =>
        from row in FixedNameParts.Regular
        from entry in FixedNameGrid.CasesOf(row.Sheet)
        select (row.Config, entry);
}

/// <summary>普段の行の 1 つ目（<see cref="FixedNameParts"/>）</summary>
public sealed class FixedNameTests
{
    /// <summary>このクラスが受け持つ行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.RegularIds(0);

    [Theory(
        DisplayName = "[生成の構成/名前] 名前と出どころの組は、宣言した組だけを断り、ほかは警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}

/// <summary>普段の行の 2 つ目（<see cref="FixedNameParts"/>）</summary>
public sealed class FixedNameTestsPart2
{
    /// <summary>このクラスが受け持つ行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.RegularIds(1);

    [Theory(
        DisplayName = "[生成の構成/名前] 名前と出どころの組は、宣言した組だけを断り、ほかは警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}

/// <summary>普段の行の 3 つ目（<see cref="FixedNameParts"/>）</summary>
public sealed class FixedNameTestsPart3
{
    /// <summary>このクラスが受け持つ行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.RegularIds(2);

    [Theory(
        DisplayName = "[生成の構成/名前] 名前と出どころの組は、宣言した組だけを断り、ほかは警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}

/// <summary>普段の行の 4 つ目（<see cref="FixedNameParts"/>）</summary>
public sealed class FixedNameTestsPart4
{
    /// <summary>このクラスが受け持つ行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.RegularIds(3);

    [Theory(
        DisplayName = "[生成の構成/名前] 名前と出どころの組は、宣言した組だけを断り、ほかは警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}

/// <summary>普段の行の 5 つ目（<see cref="FixedNameParts"/>）</summary>
public sealed class FixedNameTestsPart5
{
    /// <summary>このクラスが受け持つ行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.RegularIds(4);

    [Theory(
        DisplayName = "[生成の構成/名前] 名前と出どころの組は、宣言した組だけを断り、ほかは警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}

/// <summary>普段の行の 6 つ目（<see cref="FixedNameParts"/>）</summary>
public sealed class FixedNameTestsPart6
{
    /// <summary>このクラスが受け持つ行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.RegularIds(5);

    [Theory(
        DisplayName = "[生成の構成/名前] 名前と出どころの組は、宣言した組だけを断り、ほかは警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}

/// <summary>普段の行の 7 つ目（<see cref="FixedNameParts"/>）</summary>
public sealed class FixedNameTestsPart7
{
    /// <summary>このクラスが受け持つ行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.RegularIds(6);

    [Theory(
        DisplayName = "[生成の構成/名前] 名前と出どころの組は、宣言した組だけを断り、ほかは警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}

/// <summary>普段の行の 8 つ目（<see cref="FixedNameParts"/>）</summary>
public sealed class FixedNameTestsPart8
{
    /// <summary>このクラスが受け持つ行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.RegularIds(7);

    [Theory(
        DisplayName = "[生成の構成/名前] 名前と出どころの組は、宣言した組だけを断り、ほかは警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}

/// <summary>普段の行の 9 つ目（<see cref="FixedNameParts"/>）</summary>
public sealed class FixedNameTestsPart9
{
    /// <summary>このクラスが受け持つ行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.RegularIds(8);

    [Theory(
        DisplayName = "[生成の構成/名前] 名前と出どころの組は、宣言した組だけを断り、ほかは警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}

/// <summary>普段の行の 10 個目（<see cref="FixedNameParts"/>）</summary>
public sealed class FixedNameTestsPart10
{
    /// <summary>このクラスが受け持つ行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.RegularIds(9);

    [Theory(
        DisplayName = "[生成の構成/名前] 名前と出どころの組は、宣言した組だけを断り、ほかは警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}

/// <summary>普段の行の 11 個目（<see cref="FixedNameParts"/>）</summary>
public sealed class FixedNameTestsPart11
{
    /// <summary>このクラスが受け持つ行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.RegularIds(10);

    [Theory(
        DisplayName = "[生成の構成/名前] 名前と出どころの組は、宣言した組だけを断り、ほかは警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}

/// <summary>普段の行の 12 個目（<see cref="FixedNameParts"/>）</summary>
public sealed class FixedNameTestsPart12
{
    /// <summary>このクラスが受け持つ行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.RegularIds(11);

    [Theory(
        DisplayName = "[生成の構成/名前] 名前と出どころの組は、宣言した組だけを断り、ほかは警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}

/// <summary>普段の行の 13 個目（<see cref="FixedNameParts"/>）</summary>
public sealed class FixedNameTestsPart13
{
    /// <summary>このクラスが受け持つ行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.RegularIds(12);

    [Theory(
        DisplayName = "[生成の構成/名前] 名前と出どころの組は、宣言した組だけを断り、ほかは警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}

/// <summary>普段の行の 14 個目（<see cref="FixedNameParts"/>）</summary>
public sealed class FixedNameTestsPart14
{
    /// <summary>このクラスが受け持つ行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.RegularIds(13);

    [Theory(
        DisplayName = "[生成の構成/名前] 名前と出どころの組は、宣言した組だけを断り、ほかは警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}

/// <summary>普段の行の 15 個目（<see cref="FixedNameParts"/>）</summary>
public sealed class FixedNameTestsPart15
{
    /// <summary>このクラスが受け持つ行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.RegularIds(14);

    [Theory(
        DisplayName = "[生成の構成/名前] 名前と出どころの組は、宣言した組だけを断り、ほかは警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}

/// <summary>普段の行の 16 個目（<see cref="FixedNameParts"/>）</summary>
public sealed class FixedNameTestsPart16
{
    /// <summary>このクラスが受け持つ行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.RegularIds(15);

    [Theory(
        DisplayName = "[生成の構成/名前] 名前と出どころの組は、宣言した組だけを断り、ほかは警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}

/// <summary>普段の行の 17 個目（<see cref="FixedNameParts"/>）</summary>
public sealed class FixedNameTestsPart17
{
    /// <summary>このクラスが受け持つ行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.RegularIds(16);

    [Theory(
        DisplayName = "[生成の構成/名前] 名前と出どころの組は、宣言した組だけを断り、ほかは警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}

/// <summary>普段の行の 18 個目（<see cref="FixedNameParts"/>）</summary>
public sealed class FixedNameTestsPart18
{
    /// <summary>このクラスが受け持つ行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.RegularIds(17);

    [Theory(
        DisplayName = "[生成の構成/名前] 名前と出どころの組は、宣言した組だけを断り、ほかは警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}

/// <summary>名前空間の途中の語（<see cref="FixedNameNamespaces"/>）の行（構成ごと）</summary>
public sealed class FixedNameNamespaceTests
{
    /// <summary>構成の名前</summary>
    public static TheoryData<string> Configs() =>
        new(FixedNameConfig.All.Select(config => config.Name));

    [Theory(
        DisplayName = "[生成の構成/名前] 名前空間の途中の語が修飾名の先頭の語と同じでも、警告 0 でコンパイルが通る"
    )]
    [MemberData(nameof(Configs))]
    public void Namespace_Compiles(string name) =>
        FixedNameNamespaces.Run(FixedNameConfig.All.Single(config => config.Name == name));
}

/// <summary>出力の分け方の行（分け方ごとのクラスが受け持つ）</summary>
internal static class FixedNameLayoutRows
{
    /// <summary>テストの表示名</summary>
    public const string Title =
        "[生成の構成/名前] 型を隠す名前と using の型と同じ名前は、名前空間の分かれる出力でも、警告 0 でコンパイルが通る";

    /// <summary>1 つの分け方の行</summary>
    /// <param name="layout">分け方の名前</param>
    public static TheoryData<string, string> Of(string layout)
    {
        var rows = new TheoryData<string, string>();

        foreach (var config in FixedNameLayouts.Configs.Where(config => config.Layout == layout))
        {
            foreach (var sheet in Enum.GetNames<FixedNameSheet>())
            {
                rows.Add(config.Name, sheet);
            }
        }

        return rows;
    }

    /// <summary>行を流す</summary>
    /// <param name="config">構成の名前</param>
    /// <param name="sheet">出どころの組の名前</param>
    public static void Run(string config, string sheet) =>
        FixedNameLayouts.Run(
            FixedNameLayouts.Configs.Single(candidate => candidate.Name == config),
            Enum.Parse<FixedNameSheet>(sheet)
        );
}

/// <summary>既定の名前空間で分ける出力の行（<see cref="FixedNameLayouts"/>。構成 × 出どころの組）</summary>
public sealed class FixedNameLayoutSplitTests
{
    /// <summary>構成 × 出どころの組</summary>
    public static TheoryData<string, string> RowIds() => FixedNameLayoutRows.Of("split");

    [Theory(DisplayName = FixedNameLayoutRows.Title)]
    [MemberData(nameof(RowIds))]
    public void Row_Compiles(string config, string sheet) => FixedNameLayoutRows.Run(config, sheet);
}

/// <summary>名前空間を個別に指定して分ける出力の行（<see cref="FixedNameLayouts"/>。構成 × 出どころの組）</summary>
public sealed class FixedNameLayoutSplitNamedTests
{
    /// <summary>構成 × 出どころの組</summary>
    public static TheoryData<string, string> RowIds() => FixedNameLayoutRows.Of("split-named");

    [Theory(DisplayName = FixedNameLayoutRows.Title)]
    [MemberData(nameof(RowIds))]
    public void Row_Compiles(string config, string sheet) => FixedNameLayoutRows.Run(config, sheet);
}

/// <summary>層別の出力の行（<see cref="FixedNameLayouts"/>。構成 × 出どころの組）</summary>
public sealed class FixedNameLayoutLayeredTests
{
    /// <summary>構成 × 出どころの組</summary>
    public static TheoryData<string, string> RowIds() => FixedNameLayoutRows.Of("layered");

    [Theory(DisplayName = FixedNameLayoutRows.Title)]
    [MemberData(nameof(RowIds))]
    public void Row_Compiles(string config, string sheet) => FixedNameLayoutRows.Run(config, sheet);
}

/// <summary>方言ごとの Repository をルートの外の名前空間に置く 1 ファイルの出力の行（<see cref="FixedNameLayouts"/>。構成 × 出どころの組）</summary>
public sealed class FixedNameLayoutTwoDialectsTests
{
    /// <summary>構成 × 出どころの組</summary>
    public static TheoryData<string, string> RowIds() => FixedNameLayoutRows.Of("two-dialects");

    [Theory(DisplayName = FixedNameLayoutRows.Title)]
    [MemberData(nameof(RowIds))]
    public void Row_Compiles(string config, string sheet) => FixedNameLayoutRows.Run(config, sheet);
}

/// <summary>出力の分け方の軸のガード（クラスの和・流す名前）</summary>
public sealed class FixedNameLayoutGuardTests
{
    [Fact(DisplayName = "[生成の構成/名前] 出力の分け方は、どれもちょうど 1 つのクラスが流す")]
    public void Layouts_HaveOneClassEach() =>
        typeof(FixedNameLayoutGuardTests)
            .Assembly.GetTypes()
            .Where(type =>
                type.Namespace == typeof(FixedNameLayoutGuardTests).Namespace
                && type.Name.StartsWith("FixedNameLayout", StringComparison.Ordinal)
                && type.GetMethod("RowIds") is not null
            )
            .SelectMany(type =>
                (TheoryData<string, string>)type.GetMethod("RowIds")!.Invoke(null, null)!
            )
            .Select(row => row.Data.Item1)
            .Distinct()
            .Should()
            .BeEquivalentTo(FixedNameLayouts.Configs.Select(config => config.Name));

    [Fact(
        DisplayName = "[生成の構成/名前] 出力の形で流す組は、型を隠す名前の全部を、列か表のどちらかで含む"
    )]
    public void Cases_CoverEveryHideableName() =>
        new[] { FixedNameSheet.Columns, FixedNameSheet.Tables }
            .SelectMany(sheet => FixedNameLayouts.CasesOf(FixedNameLayouts.Configs[0], sheet))
            .Select(entry => entry.Name.Identifier)
            .Where(FixedNameHidingTests.HideableNames.Contains)
            .Should()
            .Contain(FixedNameHidingTests.HideableNames);
}

/// <summary>rowid の別名の名前の列（<see cref="FixedNameRowIds"/>）を SQLite で動かす行</summary>
public sealed class FixedNameRowIdTests
{
    [Fact(
        DisplayName = "[生成の構成/名前] SQLite の rowid の別名と同じ名前の列があっても、無制限バイナリの読み書きはキーの指す行にだけ当たる"
    )]
    public void Rows_AreAddressedByKey() => FixedNameRowIds.Run();
}

/// <summary>夜間の行（夜間は全部、普段は 1 つだけ流す）</summary>
public sealed class FixedNameNightlyTests
{
    /// <summary>いまのプロファイルで流す行</summary>
    public static TheoryData<string> RowIds() => FixedNameParts.NightlyIds();

    [Theory(
        DisplayName = "[生成の構成/名前/夜間] 普段の構成に無い選び方の組でも、普段の行と同じ期待どおり"
    )]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    [MemberData(nameof(RowIds))]
    public void Row_RefusesOrCompiles(string id) => FixedNameParts.Run(id);
}
