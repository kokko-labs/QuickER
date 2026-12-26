using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>条件の言い換えの総当たりの、インメモリの Repository での答えを検証するテストクラス</summary>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.ConditionRewrite, RuntimeTarget.InMemory)]
public sealed class ConditionRewriteInMemoryRuntimeTests : ConditionRewriteRuntimeTestsBase
{
    /// <summary>規則の名前</summary>
    public static TheoryData<string> Rows() =>
        ConditionRewriteCells.RowData(RuntimeTarget.InMemory);

    /// <summary>夜間に流す規則の名前</summary>
    public static TheoryData<string> NightlyRows() =>
        ConditionRewriteCells.NightlyRowData(RuntimeTarget.InMemory);

    private protected override RuntimeTarget Target => RuntimeTarget.InMemory;

    [Theory(DisplayName = "[ConditionRewrite/InMemory] 同じ意味の別の書き方の条件は C# と同じ答え")]
    [MemberData(nameof(Rows))]
    public Task Rewrites_MatchCSharp(string row) => RunRegularAsync(row);

    [Theory(DisplayName = "[ConditionRewrite/InMemory/夜間] 使う場所と値の全部でも C# と同じ答え")]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    [MemberData(nameof(NightlyRows))]
    public Task NightlyRewrites_MatchCSharp(string row) => RunNightlyAsync(row);

    private protected override Task<IRepositoryCore<RewriteEntity, int>> OpenAsync() =>
        Task.FromResult<IRepositoryCore<RewriteEntity, int>>(
            new Repository(new InMemoryDataStore())
        );

    private sealed class Repository(InMemoryDataStore store)
        : InMemoryRepositoryCore<RewriteEntity, int>(store);
}
