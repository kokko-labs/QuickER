using System.IO;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Tests.Provider;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;

/// <summary>組をいくつかのクラスへ分ける（xUnit は同じクラスの Theory の行を並列に流さないため）</summary>
/// <remarks>
/// 組は並びの番号を分ける数で割った余りで振り分ける。クラスの MemberData の和が組とちょうど一致することは
/// <see cref="ColumnRoleGridTests.Parts_CoverEveryCellOnce"/> が確かめる。
/// </remarks>
internal static class ColumnRoleParts
{
    /// <summary>分ける数</summary>
    public const int Parts = 4;

    /// <summary>夜間の組の決め方（種＝夜間の組の番号）。普段は分ける数だけ、夜間は全部を流す</summary>
    public static SeedSettings NightlySeeds { get; } =
        new(
            "QUICKER_COLUMN_ROLE_NIGHTLY_CELLS",
            Parts,
            Math.Max(Parts, ColumnRoleGrid.NightlyWithSync.Count),
            firstSeed: 0
        );

    private static readonly Lazy<Dictionary<string, ColumnRoleCell>> ById = new(() =>
        ColumnRoleGrid
            .RegularWithSync.Concat(ColumnRoleGrid.NightlyWithSync)
            .ToDictionary(cell => cell.Id, StringComparer.Ordinal)
    );

    /// <summary>普段の組のうち <paramref name="part"/> 番目のクラスが受け持つものの Id</summary>
    /// <param name="part">クラスの番号（0 から）</param>
    public static TheoryData<string> RegularIds(int part) =>
        Ids(
            Enumerable.Range(0, ColumnRoleGrid.RegularWithSync.Count),
            ColumnRoleGrid.RegularWithSync,
            part
        );

    /// <summary>夜間の組のうち、いまのプロファイルで流すもので <paramref name="part"/> 番目のクラスが受け持つものの Id</summary>
    /// <param name="part">クラスの番号（0 から）</param>
    public static TheoryData<string> NightlyIds(int part) =>
        Ids(SeedSource.Resolve(NightlySeeds).Seeds, ColumnRoleGrid.NightlyWithSync, part);

    /// <summary>組を流す</summary>
    /// <param name="id">組の Id</param>
    public static void Run(string id) => ColumnRoleRunner.Run(ById.Value[id]);

    private static TheoryData<string> Ids(
        IEnumerable<int> indexes,
        IReadOnlyList<ColumnRoleCell> cells,
        int part
    )
    {
        var data = new TheoryData<string>();

        foreach (var index in indexes.Where(i => i < cells.Count && i % Parts == part))
        {
            data.Add(cells[index].Id);
        }

        return data;
    }
}

/// <summary>列の型 × 列の役割の総当たりの表のガード（型の増減・網羅・分け方・宣言の空振り）</summary>
public sealed class ColumnRoleGridTests
{
    /// <summary>
    /// 型の水準の綴りの種類が、5 方言の型マッパーが返す種類の全部と、方言ごとに一致することを検証する
    /// </summary>
    /// <remarks>
    /// 型マッパーへ通す名前は、型カタログと方言の型の表の綴りに、型マッパーのソースの文字列リテラルを足したもの。カタログに無く
    /// マッパーだけが知る型（inet）も数える。型マッパーが新しい種類を返すと、水準か綴りを足すまで赤になる。
    /// </remarks>
    [Fact(
        DisplayName = "[生成の構成/型 × 役割] 型の水準は、5 方言の型マッパーが返す種類の全部と一致する"
    )]
    public void Types_MatchMappers()
    {
        var mapped = DialectNames.All.SelectMany(MappedKinds).ToList();
        var declared = ColumnRoleGrid
            .Types.SelectMany(type =>
                type.Spellings.Select(spelling => $"{spelling.Dialect}: {type.Name}")
            )
            .ToList();

        declared.Should().OnlyHaveUniqueItems();
        mapped.Except(declared).Should().BeEmpty("型マッパーが返す種類は、水準か綴りに要る");
        declared
            .Except(mapped)
            .Should()
            .BeEmpty("水準の種類は、型マッパーのどれかの名前からも出る");
    }

    /// <summary>その方言の型マッパーが返す種類（マッパーが知らない名前は数えない）</summary>
    private static IEnumerable<string> MappedKinds(string dialect)
    {
        var axis = DialectTypeAxis.Get(dialect);
        var file = $"{axis.Provider.TypeMapper.GetType().Name}.cs";
        var source = File.ReadAllText(SourceFiles.Enumerate("src", file).Single().FullPath);

        return DialectTypeMultiTarget
            .NamesOf(dialect)
            .Concat(
                Regex.Matches(source, "\"([^\"\r\n]+)\"").Select(match => match.Groups[1].Value)
            )
            .Select(name => axis.Map(name))
            .Where(info => !info.IsFallbackType)
            .Select(info => $"{dialect}: {ColumnRoleGrid.KindOf(info)}")
            .Distinct();
    }

    [Fact(DisplayName = "[生成の構成/型 × 役割] 綴りは、書いた型の種類（狭い綴りは別の型）になる")]
    public void Spellings_MapToTheirKind()
    {
        foreach (var type in ColumnRoleGrid.Types)
        {
            foreach (var spelling in type.Spellings)
            {
                string KindOf(string text) =>
                    ColumnRoleGrid.KindOf(DialectTypeAxis.Get(spelling.Dialect).Map(text));

                KindOf(spelling.Text).Should().Be(type.Name, "{0}", spelling);
                KindOf(spelling.Identity ?? spelling.Text).Should().Be(type.Name, "{0}", spelling);

                if (spelling.Narrower is { } narrower)
                {
                    KindOf(narrower).Should().NotBe(type.Name, "{0}", spelling);
                }
            }
        }
    }

    [Fact(
        DisplayName = "[生成の構成/型 × 役割] 普段と夜間の組は、次元表の網羅すべき組をすべて含む"
    )]
    public void Coverage_MatchesGaps()
    {
        var counter = new CoverageCounter(ColumnRoleDimensions.Table);

        foreach (var cell in ColumnRoleGrid.RegularWithSync.Concat(ColumnRoleGrid.NightlyWithSync))
        {
            counter.Observe(ColumnRoleDimensions.LevelsOf(cell));
        }

        var report = counter.Report();
        report.WriteSummary();
        report.AssertGaps(ColumnRoleDimensions.Gaps, "ColumnRoles");
    }

    [Fact(
        DisplayName = "[生成の構成/型 × 役割] 普段の組は、外す理由のある組を除く型 × 役割の全部（間引かない）"
    )]
    public void Regular_HasEveryCombination()
    {
        var expected =
            from variant in new[] { ColumnRoleVariant.Regular, ColumnRoleVariant.Sync }
            from type in ColumnRoleGrid.Types
            from role in ColumnRoleGrid.Roles
            where
                ColumnRoleGrid.ExclusionOf(type, role) is null
                && (variant == ColumnRoleVariant.Regular || ColumnRoleGrid.AffectsSync(type, role))
            select $"{variant}/{type.Name}/{role.Name}";

        ColumnRoleGrid
            .RegularWithSync.Select(cell => $"{cell.Variant}/{cell.Type.Name}/{cell.Role.Name}")
            .Should()
            .OnlyHaveUniqueItems()
            .And.BeEquivalentTo(expected);
    }

    [Fact(
        DisplayName = "[生成の構成/型 × 役割] 組を分けたクラスの和は、普段の組とちょうど一致する（重ならず欠けない）"
    )]
    public void Parts_CoverEveryCellOnce()
    {
        CodegenMatrixParts
            .RowsOf(
                typeof(ColumnRoleTests),
                typeof(ColumnRoleTestsPart2),
                typeof(ColumnRoleTestsPart3),
                typeof(ColumnRoleTestsPart4)
            )
            .Should()
            .OnlyHaveUniqueItems()
            .And.BeEquivalentTo(ColumnRoleGrid.RegularWithSync.Select(cell => cell.Id));
    }

    [Fact(
        DisplayName = "[生成の構成/型 × 役割/夜間] 夜間の組を分けたクラスの和は、いまのプロファイルで流す組とちょうど一致する"
    )]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    public void NightlyParts_CoverEveryCellOnce()
    {
        var plan = SeedSource.Resolve(ColumnRoleParts.NightlySeeds);
        plan.WriteWarnings();

        CodegenMatrixParts
            .RowsOf(
                typeof(ColumnRoleNightlyTests),
                typeof(ColumnRoleNightlyTestsPart2),
                typeof(ColumnRoleNightlyTestsPart3),
                typeof(ColumnRoleNightlyTestsPart4)
            )
            .Should()
            .OnlyHaveUniqueItems()
            .And.BeEquivalentTo(
                plan.Seeds.Where(seed => seed < ColumnRoleGrid.NightlyWithSync.Count)
                    .Select(seed => ColumnRoleGrid.NightlyWithSync[seed].Id)
            );
    }

    [Fact(DisplayName = "[生成の構成/型 × 役割] 断る組の宣言は、どれも普段の組の 1 つ以上に当たる")]
    public void Refusals_ApplyToSomeCell()
    {
        foreach (var refusal in ColumnRoleRefusals.All)
        {
            ColumnRoleGrid
                .RegularWithSync.Should()
                .Contain(cell => refusal.Applies(cell), "{0}", refusal.DiagnosticKey);
        }
    }

    [Fact(
        DisplayName = "[生成の構成/型 × 役割] 既知の失敗の原因は、どれも普段の組の 1 つ以上に当たる（夜間だけに隠れない）"
    )]
    public void KnownCauses_ApplyToSomeRegularCell()
    {
        foreach (var cause in ColumnRoleKnownFailures.Causes)
        {
            ColumnRoleGrid
                .RegularWithSync.Should()
                .Contain(cell => cause.Applies(cell), "{0}", cause.Finding);
        }
    }
}

/// <summary>普段の組の 1 つ目の分（<see cref="ColumnRoleParts"/>）</summary>
public sealed class ColumnRoleTests
{
    /// <summary>このクラスが受け持つ組</summary>
    public static TheoryData<string> RowIds() => ColumnRoleParts.RegularIds(0);

    [Theory(
        DisplayName = "[生成の構成/型 × 役割] 型と役割の組は、宣言した組だけを断り、コンパイルが通り、EF Core のモデルを組める"
    )]
    [MemberData(nameof(RowIds))]
    public void Cell_GeneratesCompilesAndBuildsModel(string id) => ColumnRoleParts.Run(id);
}

/// <summary>普段の組の 2 つ目の分（<see cref="ColumnRoleParts"/>）</summary>
public sealed class ColumnRoleTestsPart2
{
    /// <summary>このクラスが受け持つ組</summary>
    public static TheoryData<string> RowIds() => ColumnRoleParts.RegularIds(1);

    [Theory(
        DisplayName = "[生成の構成/型 × 役割] 型と役割の組は、宣言した組だけを断り、コンパイルが通り、EF Core のモデルを組める"
    )]
    [MemberData(nameof(RowIds))]
    public void Cell_GeneratesCompilesAndBuildsModel(string id) => ColumnRoleParts.Run(id);
}

/// <summary>普段の組の 3 つ目の分（<see cref="ColumnRoleParts"/>）</summary>
public sealed class ColumnRoleTestsPart3
{
    /// <summary>このクラスが受け持つ組</summary>
    public static TheoryData<string> RowIds() => ColumnRoleParts.RegularIds(2);

    [Theory(
        DisplayName = "[生成の構成/型 × 役割] 型と役割の組は、宣言した組だけを断り、コンパイルが通り、EF Core のモデルを組める"
    )]
    [MemberData(nameof(RowIds))]
    public void Cell_GeneratesCompilesAndBuildsModel(string id) => ColumnRoleParts.Run(id);
}

/// <summary>普段の組の 4 つ目の分（<see cref="ColumnRoleParts"/>）</summary>
public sealed class ColumnRoleTestsPart4
{
    /// <summary>このクラスが受け持つ組</summary>
    public static TheoryData<string> RowIds() => ColumnRoleParts.RegularIds(3);

    [Theory(
        DisplayName = "[生成の構成/型 × 役割] 型と役割の組は、宣言した組だけを断り、コンパイルが通り、EF Core のモデルを組める"
    )]
    [MemberData(nameof(RowIds))]
    public void Cell_GeneratesCompilesAndBuildsModel(string id) => ColumnRoleParts.Run(id);
}

/// <summary>夜間の組の 1 つ目の分（夜間は全部、普段は分ける数だけ流す）</summary>
public sealed class ColumnRoleNightlyTests
{
    /// <summary>このクラスが受け持つ組</summary>
    public static TheoryData<string> RowIds() => ColumnRoleParts.NightlyIds(0);

    [Theory(
        DisplayName = "[生成の構成/型 × 役割/夜間] 値オブジェクト・除外なし・ほかの方言の綴りの組も、普段の組と同じ期待どおり"
    )]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    [MemberData(nameof(RowIds))]
    public void Cell_GeneratesCompilesAndBuildsModel(string id) => ColumnRoleParts.Run(id);
}

/// <summary>夜間の組の 2 つ目の分（夜間は全部、普段は分ける数だけ流す）</summary>
public sealed class ColumnRoleNightlyTestsPart2
{
    /// <summary>このクラスが受け持つ組</summary>
    public static TheoryData<string> RowIds() => ColumnRoleParts.NightlyIds(1);

    [Theory(
        DisplayName = "[生成の構成/型 × 役割/夜間] 値オブジェクト・除外なし・ほかの方言の綴りの組も、普段の組と同じ期待どおり"
    )]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    [MemberData(nameof(RowIds))]
    public void Cell_GeneratesCompilesAndBuildsModel(string id) => ColumnRoleParts.Run(id);
}

/// <summary>夜間の組の 3 つ目の分（夜間は全部、普段は分ける数だけ流す）</summary>
public sealed class ColumnRoleNightlyTestsPart3
{
    /// <summary>このクラスが受け持つ組</summary>
    public static TheoryData<string> RowIds() => ColumnRoleParts.NightlyIds(2);

    [Theory(
        DisplayName = "[生成の構成/型 × 役割/夜間] 値オブジェクト・除外なし・ほかの方言の綴りの組も、普段の組と同じ期待どおり"
    )]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    [MemberData(nameof(RowIds))]
    public void Cell_GeneratesCompilesAndBuildsModel(string id) => ColumnRoleParts.Run(id);
}

/// <summary>夜間の組の 4 つ目の分（夜間は全部、普段は分ける数だけ流す）</summary>
public sealed class ColumnRoleNightlyTestsPart4
{
    /// <summary>このクラスが受け持つ組</summary>
    public static TheoryData<string> RowIds() => ColumnRoleParts.NightlyIds(3);

    [Theory(
        DisplayName = "[生成の構成/型 × 役割/夜間] 値オブジェクト・除外なし・ほかの方言の綴りの組も、普段の組と同じ期待どおり"
    )]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    [MemberData(nameof(RowIds))]
    public void Cell_GeneratesCompilesAndBuildsModel(string id) => ColumnRoleParts.Run(id);
}
