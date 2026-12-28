using AwesomeAssertions;

namespace QuickER.Tests.TestSupport;

/// <summary>ツールの定義の持ち主と、引数の総当たりの範囲の宣言（<see cref="ToolDefinitionOwners"/>）を照合するテストクラス</summary>
public sealed class ToolDefinitionOwnersTests
{
    [Fact(
        DisplayName = "ツールの定義を公開する製品の型は、どれも引数の総当たりの範囲を宣言し、宣言した範囲は総当たりの範囲と一致する"
    )]
    public void Owners_DeclareTheirFuzzScopes()
    {
        var owners = ToolDefinitionOwners.Collect();

        owners.Keys.Should().BeEquivalentTo(ToolDefinitionOwners.Declared.Keys);
        ToolDefinitionOwners
            .Declared.Values.SelectMany(scopes => scopes)
            .Distinct()
            .Should()
            .BeEquivalentTo(ToolArgumentFuzzDimensions.Scopes);

        foreach (var (name, definitions) in owners)
        {
            definitions.Should().NotBeEmpty(name);
            definitions
                .Any(ToolDefinitionOwners.HasArguments)
                .Should()
                .Be(
                    ToolDefinitionOwners.Declared[name].Length > 0,
                    $"{name} は、引数を取るツールを持つときだけ範囲を宣言する"
                );
        }
    }
}
