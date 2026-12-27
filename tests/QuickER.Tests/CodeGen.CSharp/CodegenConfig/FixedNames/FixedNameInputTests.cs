using AwesomeAssertions;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>名前の入力の判定（<see cref="NameInputRules"/>）が、生成の答えと 2 方向に一致することを検証するテストクラス</summary>
public sealed class FixedNameInputTests
{
    [Fact(
        DisplayName = "[生成の構成/名前] 入力で断る表・列の名前は、どれかの構成で生成が断る名前とちょうど一致する"
    )]
    public void Names_MatchGeneration() => FixedNameInputs.Disagreements().Should().BeEmpty();

    [Theory(
        DisplayName = "[生成の構成/名前] 射影の結果型と同じ名前の型を作る表・列の名前だけを、入力で断る"
    )]
    [InlineData(DialectNames.SqlServer)]
    [InlineData(DialectNames.PostgreSql)]
    public void ResultTypes_MatchGeneration(string dialect) =>
        FixedNameInputs.ResultTypeDisagreements(dialect).Should().BeEmpty();

    [Fact(
        DisplayName = "[生成の構成/名前] docs の組み合わせの例は、生成が止まる組だけを、どちらの名前を入力しても断る"
    )]
    public void Combinations_MatchGeneration() =>
        FixedNameInputs.CombinationDisagreements().Should().BeEmpty();

    /// <summary>
    /// <see cref="FixedNameInputs.IsRefusedWithSingleParent"/> の宣言が、親の表が 1 つだけの図の生成と一致することを検証する
    /// </summary>
    [Fact(
        DisplayName = "[生成の構成/名前] 親の表が 1 つだけの形でだけ断ると宣言した組は、その形の図を生成が断る"
    )]
    public void SingleParentNames_AreRefusedByGeneration()
    {
        var cases = FixedNameInputs
            .EnteredCases.Where(FixedNameInputs.IsRefusedWithSingleParent)
            .ToList();

        cases
            .Select(entry => entry.Source)
            .Should()
            .BeEquivalentTo([
                FixedNameSource.Column,
                FixedNameSource.ParentNavigation,
                FixedNameSource.SingleChild,
            ]);

        foreach (var entry in cases)
        {
            NameInputScenes
                .IsRefusedByGeneration(FixedNameInputs.SingleParentDiagram(entry))
                .Should()
                .BeTrue("{0}", entry);
        }
    }

    /// <summary>決まった図の行の Id</summary>
    public static TheoryData<string> SceneIds() => new(NameInputScenes.Table.Select(row => row.Id));

    [Theory(
        DisplayName = "[生成の構成/名前] 決まった図での、名前を入力した要素ごとの断る理由は、対象 DBMS に依らず行の期待と一致する"
    )]
    [MemberData(nameof(SceneIds))]
    public void Scene_MatchesExpectation(string id) => NameInputScenes.Run(id);

    [Fact(DisplayName = "[生成の構成/名前] 断る理由の全部が、決まった図の行のどれかの期待に現れる")]
    public void Scenes_CoverEveryReason() =>
        NameInputScenes
            .ExpectedReasons()
            .Should()
            .BeEquivalentTo(Enum.GetValues<NameInputRefusalReason>());
}
