using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>列の型 × 列の役割の組の、インメモリの Repository での振る舞いを検証するテストクラス</summary>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.ColumnTypeRole, RuntimeTarget.InMemory)]
public sealed class ColumnTypeRoleInMemoryRuntimeTests : ColumnTypeRoleRuntimeTestsBase
{
    /// <summary>普段の組</summary>
    public static TheoryData<string> RegularIds() =>
        ColumnTypeRoleCells.RegularIds(RuntimeTarget.InMemory);

    /// <summary>夜間の組</summary>
    public static TheoryData<string> NightlyIds() =>
        ColumnTypeRoleCells.NightlyIds(RuntimeTarget.InMemory);

    private protected override RuntimeTarget Target => RuntimeTarget.InMemory;

    private protected override ColumnTypeRoleStoreTraits Traits { get; } =
        new(
            EvaluatesColumns: false,
            AssignsKeys: false,
            AssignsRowVersions: true,
            ExcludesUnbounded: true
        );

    [Theory(
        DisplayName = "[ColumnTypeRole/InMemory] 型と役割の組は、保存・取得・事前チェック・複製・転送・EditModel が期待どおり"
    )]
    [MemberData(nameof(RegularIds))]
    public Task Cell_BehavesAsItsRole(string id) => RunAsync(id);

    [Theory(
        DisplayName = "[ColumnTypeRole/InMemory/夜間] 値オブジェクト・除外なしの組も、普段の組と同じ期待どおり"
    )]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    [MemberData(nameof(NightlyIds))]
    public Task NightlyCell_BehavesAsItsRole(string id) => RunAsync(id);

    private protected override Task<IServiceCollection> OpenAsync(
        ColumnRoleCell cell,
        Assembly assembly
    ) => Task.FromResult(ProbeKit.Services(assembly, "AddGeneratedInMemoryRepositories", false));
}
