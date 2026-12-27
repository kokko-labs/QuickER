using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 無制限バイナリ列の Stream の口（リポジトリ・Save フック・ローカルの行の口）を、SQLite の表の形の表
/// <see cref="SqliteBinaryStreamRows"/> へ流すテストクラス
/// </summary>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.BinaryColumn, RuntimeTarget.AdoSqlite)]
public sealed class BinaryColumnAdoSqliteTableFormRuntimeTests
{
    /// <summary>表の 1 行を流す</summary>
    /// <param name="id">行の Id</param>
    [Theory(
        DisplayName = "[SQLite/Stream] どの形の表でも、主キーで名指した行の無制限バイナリ列だけを読み書きする"
    )]
    [MemberData(nameof(SqliteBinaryStreamRows.Ids), MemberType = typeof(SqliteBinaryStreamRows))]
    public async Task TableForm_ReadsAndWritesOnlyTheNamedRow(string id)
    {
        var row = SqliteBinaryStreamRows.Table[id];
        var failures = await SqliteBinaryStreamScenario.RunAsync(
            row.Input,
            TestContext.Current.CancellationToken
        );

        failures.Should().BeEmpty($"SQLite の Stream の表の形 {id}");
    }
}
