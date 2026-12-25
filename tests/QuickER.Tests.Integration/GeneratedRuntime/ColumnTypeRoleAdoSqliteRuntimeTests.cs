using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Provider.Sqlite;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>列の型 × 列の役割の組の、QuickER 版 SQLite の Repository での振る舞いを検証するテストクラス</summary>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.ColumnTypeRole, RuntimeTarget.AdoSqlite)]
public sealed class ColumnTypeRoleAdoSqliteRuntimeTests
    : ColumnTypeRoleRuntimeTestsBase,
        IDisposable
{
    private readonly SqliteTempDatabase _database = SqliteTempDatabase.Create(lightJournal: true);

    /// <summary>普段の組</summary>
    public static TheoryData<string> RegularIds() =>
        ColumnTypeRoleCells.RegularIds(RuntimeTarget.AdoSqlite);

    /// <summary>夜間の組</summary>
    public static TheoryData<string> NightlyIds() =>
        ColumnTypeRoleCells.NightlyIds(RuntimeTarget.AdoSqlite);

    private protected override RuntimeTarget Target => RuntimeTarget.AdoSqlite;

    private protected override ColumnTypeRoleStoreTraits Traits { get; } =
        new(
            EvaluatesColumns: true,
            AssignsKeys: false,
            AssignsRowVersions: false,
            ExcludesUnbounded: true
        );

    [Theory(
        DisplayName = "[ColumnTypeRole/SQLite] 型と役割の組は、保存・取得・事前チェック・複製・転送・EditModel が期待どおり"
    )]
    [MemberData(nameof(RegularIds))]
    public Task Cell_BehavesAsItsRole(string id) => RunAsync(id);

    [Theory(
        DisplayName = "[ColumnTypeRole/SQLite/夜間] 値オブジェクト・除外なしの組も、普段の組と同じ期待どおり"
    )]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    [MemberData(nameof(NightlyIds))]
    public Task NightlyCell_BehavesAsItsRole(string id) => RunAsync(id);

    /// <summary>一時 DB を消す</summary>
    public void Dispose() => _database.Dispose();

    private protected override async Task<IServiceCollection> OpenAsync(
        ColumnRoleCell cell,
        Assembly assembly
    )
    {
        await _database.ApplyDdlAsync(
            ColumnTypeRoleSchema.ForSqlite(new SqliteDdlGenerator(), cell),
            TestContext.Current.CancellationToken
        );

        return ProbeKit.Services(
            assembly,
            "AddGeneratedSqliteRepositories",
            _database.ReadWriteConnectionString
        );
    }
}
