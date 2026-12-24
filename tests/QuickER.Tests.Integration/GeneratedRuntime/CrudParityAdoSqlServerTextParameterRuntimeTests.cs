using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>Unicode でない文字列の列へ書くパラメータの型の表（<see cref="SqlServerTextParameterRows"/>）を流すテストクラス（接続を開かない）</summary>
[RuntimeCell(RuntimeFeatures.CrudParity, RuntimeTarget.AdoSqlServer)]
public sealed class CrudParityAdoSqlServerTextParameterRuntimeTests
{
    /// <summary>表の 1 行を流す</summary>
    /// <param name="id">行の Id</param>
    [Theory(DisplayName = "[SqlServerText] Unicode でない列へ書くパラメータの型の表の行が成り立つ")]
    [MemberData(
        nameof(SqlServerTextParameterRows.Ids),
        MemberType = typeof(SqlServerTextParameterRows)
    )]
    public void TextParameterRow_Holds(string id) => SqlServerTextParameterRows.Run(id);
}
