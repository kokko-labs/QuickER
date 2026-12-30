using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using QuickER.CodeGen.CSharp;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>値の変換の表（<see cref="ValueConversionGrid"/>）を、決めた時間帯で 3 つの入口へ流すテストクラス</summary>
[Collection(ProcessWideSettingTestCollection.Name)]
public sealed class ValueConversionGridTests
{
    /// <summary>行の Id × 時間帯</summary>
    public static TheoryData<string, string> Cases()
    {
        var cases = new TheoryData<string, string>();

        foreach (var id in ValueConversionGrid.Rows.Keys)
        {
            foreach (var zone in ValueConversionGrid.Zones)
            {
                cases.Add(id, zone);
            }
        }

        return cases;
    }

    /// <summary>1 行を 3 つの入口へ流し、どの入口の食い違いも名指しする</summary>
    /// <param name="id">行の Id</param>
    /// <param name="zone">ローカルの時間帯の時差</param>
    [Theory(
        DisplayName = "[値の変換] 型 × 文字の形は、DB から読む口・人の入力の口・EditModel の入力欄で、期待の値になるか断られる"
    )]
    [MemberData(nameof(Cases))]
    public void Row_MatchesEveryEntrance(string id, string zone)
    {
        var row = ValueConversionGrid.Rows[id];
        var offset = ValueConversionGrid.OffsetOf(zone);
        var problems = new List<string>();

        using (new CultureScope(CultureInfo.InvariantCulture.Name))
        using (new LocalTimeZoneScope(offset))
        {
            Check("DB から読む口", row.Stored(offset), row.Target.Stored(row.Raw));
            Check("人の入力の口", row.Input(offset), row.Target.Input(row.Raw, row.Culture));

            if (row.Screen is { } screen)
            {
                using var typedIn = new CultureScope(row.Culture.Name);
                Check("EditModel の入力欄", screen(offset), row.Target.Screen((string)row.Raw));
            }
        }

        string.Join(Environment.NewLine, problems)
            .Should()
            .BeEmpty($"「{row.Raw}」を {row.Target.Name} に読む（時間帯 {zone}）");

        void Check(string entrance, string expected, string actual)
        {
            if (!string.Equals(expected, actual, StringComparison.Ordinal))
            {
                problems.Add($"{entrance}：期待 {expected}・実際 {actual}");
            }
        }
    }
}

/// <summary>値の変換の表の型の一覧を、生成した値オブジェクトの内包する型と照合するテストクラス</summary>
public sealed class ValueConversionGridCoverageTests
{
    /// <summary>型マッパーが返す型の全部から値オブジェクトを生成し、内包する型の集まりが表の型の一覧と同じ</summary>
    [Fact(DisplayName = "[値の変換] 表の型は、生成した値オブジェクトが内包する型の全部と一致する")]
    public void Types_MatchGeneratedValueObjects()
    {
        var plain = ColumnRoleGrid.Roles.Single(role => role.Name == "plain");
        var generated = ColumnRoleGrid
            .Types.Select(type =>
            {
                var cell = new ColumnRoleCell(
                    type,
                    plain,
                    ColumnRoleVariant.ValueObjects,
                    type.Spellings[0]
                );
                var result = CodegenRunner.Generate(
                    ColumnRoleGrid.Diagram(cell),
                    cell.Spelling.Dialect,
                    ColumnRoleGrid.Options(cell)
                );
                result
                    .Diagnostics.Where(d => d.Severity == GenerationDiagnosticSeverity.Error)
                    .Should()
                    .BeEmpty(type.Name);

                return result
                    .Files.Select(file =>
                        Regex.Match(
                            file.Content,
                            @"IValueObject<ValValue, (?:global::)?(?<type>[^>]+)>",
                            RegexOptions.CultureInvariant
                        )
                    )
                    .FirstOrDefault(match => match.Success)
                    ?.Groups["type"]
                    .Value;
            })
            .OfType<string>()
            .Distinct(StringComparer.Ordinal);

        ValueConversionGrid
            .Rows.Values.Select(row => row.Target.Name)
            .Distinct(StringComparer.Ordinal)
            .Should()
            .BeEquivalentTo(generated);
    }
}
