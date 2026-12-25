using System;
using System.Collections.Generic;
using System.Diagnostics;
using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>列の変更の総当たり（<see cref="SyncColumnChangeRows"/>）を方言の実 DB で流す共通基底</summary>
/// <remarks>1 行の失敗で止めず、方言の全行を流してから、失敗した行を既知の失敗の一覧と照合する。</remarks>
public abstract class SyncColumnChangeTestsBase(ITestOutputHelper output)
{
    /// <summary>派生クラスが受け持つ方言の軸の名前（値は <see cref="DialectNames"/>）</summary>
    public const string DialectAxis = "dialect";

    /// <summary>使えないときの理由（使えるなら null）</summary>
    protected abstract string? UnavailableReason { get; }

    /// <summary>方言の部品を作る（DB に触れないので、Docker なしで名前を読める）</summary>
    internal abstract SyncPlanFuzzDialect CreateDialect();

    [Fact(
        DisplayName = "[Integration] 列の変更の総当たり: 変えた所だけが変わり、既定値・選択肢・ほかの属性・行の値が残る"
    )]
    public async Task Rows_ChangeOnlyWhatTheyDeclare()
    {
        Assert.SkipUnless(UnavailableReason is null, UnavailableReason ?? "");

        var ct = TestContext.Current.CancellationToken;
        var dialect = CreateDialect();
        var rows = SyncColumnChangeRows.For(dialect.Name);
        var failures = new List<EngineFailure>();
        var watch = Stopwatch.StartNew();

        rows.Should().NotBeEmpty($"{dialect.Name} の行がある");

        foreach (var row in rows)
        {
            var outcome = await SyncColumnChangeRunner.RunAsync(dialect, row, ct);

            if (outcome.Violations.Count > 0)
            {
                failures.Add(SyncColumnChangeKnownFailures.ToFailure(outcome));
            }
        }

        output.WriteLine($"{dialect.Name}: {rows.Count} 行 / {watch.Elapsed}");
        SyncColumnChangeKnownFailures
            .Set.Classify(
                failures,
                id => id.StartsWith(dialect.Name + "-", StringComparison.Ordinal)
            )
            .AssertClean($"列の変更の総当たり（{dialect.Name}）");
    }
}

/// <summary>MySQL 8.4（Testcontainers）</summary>
[MatrixAxisValue(SyncColumnChangeTestsBase.DialectAxis, DialectNames.MySql)]
[Collection(MySqlContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class SyncColumnChangeMySqlTests(
    MySqlContainerFixture fixture,
    ITestOutputHelper output
) : SyncColumnChangeTestsBase(output)
{
    protected override string? UnavailableReason =>
        fixture.IsAvailable ? null : fixture.UnavailableReason;

    internal override SyncPlanFuzzDialect CreateDialect() => new MySqlSyncPlanFuzzDialect(fixture);
}

/// <summary>Oracle（Testcontainers）</summary>
[MatrixAxisValue(SyncColumnChangeTestsBase.DialectAxis, DialectNames.Oracle)]
[Collection(OracleContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class SyncColumnChangeOracleTests(
    OracleContainerFixture fixture,
    ITestOutputHelper output
) : SyncColumnChangeTestsBase(output)
{
    protected override string? UnavailableReason =>
        fixture.IsAvailable ? null : fixture.UnavailableReason;

    internal override SyncPlanFuzzDialect CreateDialect() => new OracleSyncPlanFuzzDialect(fixture);
}
