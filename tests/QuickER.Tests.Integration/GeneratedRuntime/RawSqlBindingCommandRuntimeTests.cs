using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>生 SQL のコマンドの形の表（<see cref="RawSqlCommandRows"/>）を、ドライバのコマンドに対して流すテストクラス（接続を開かない）</summary>
[RuntimeCell(RuntimeFeatures.RawSqlBinding, RuntimeTarget.AdoSqlServer)]
[RuntimeCell(RuntimeFeatures.RawSqlBinding, RuntimeTarget.AdoSqlite)]
[RuntimeCell(RuntimeFeatures.RawSqlBinding, RuntimeTarget.EfCorePostgreSql)]
[RuntimeCell(RuntimeFeatures.RawSqlBinding, RuntimeTarget.EfCoreMySql)]
[RuntimeCell(RuntimeFeatures.RawSqlBinding, RuntimeTarget.EfCoreOracle)]
public sealed class RawSqlBindingCommandRuntimeTests
{
    /// <summary>表の 1 行を流す</summary>
    /// <param name="id">行の Id</param>
    [Theory(DisplayName = "[RawSql] 生 SQL の引数がドライバのコマンドになる形の表の行が成り立つ")]
    [MemberData(nameof(RawSqlCommandRows.Ids), MemberType = typeof(RawSqlCommandRows))]
    public void RawSqlCommandRow_Holds(string id) => RawSqlCommandRows.Run(id);
}
