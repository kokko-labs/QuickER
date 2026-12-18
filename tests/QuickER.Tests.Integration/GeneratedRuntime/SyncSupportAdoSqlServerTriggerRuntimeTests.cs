using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 双方向同期のサーバー（実 SQL Server）の業務の表に利用者のトリガーを張った世界で、同期のモデルの決定的なシナリオが
/// トリガーなしの直結と同じ違反になることを検証するテストクラス
/// </summary>
/// <remarks>
/// <para>
/// サーバーへの書き込みは生成の SQL Server の Repository と直結の差分ソースを通るので、版の読み戻し（OUTPUT 句を外した形）と
/// <c>@@ROWCOUNT</c> の件数（<c>src/QuickER.Runtime.SqlServer/CLAUDE.md</c>「行バージョンの読み戻しと版の回収」）を、
/// 同期の送信・競合の分類・断られた書き込みの理由の確かめの上でも通す。比べ方は
/// <see cref="SyncModelSqlServerRuntimeTests.AssertMatchesDirect"/> のまま（直結の結果は <see cref="SyncModelDirectRuns"/> の使い回し）。
/// </para>
/// <para>
/// トリガーは同期の図の業務の表 6 つに 2 つずつ張る：行ごとに監査の表へ 1 行書く AFTER トリガーと、文ごとに 1 行書く AFTER トリガー。
/// どちらも NOCOUNT を持たないので、文の影響行数にトリガーの行が混ざり、行に当たらない文の影響行数も 1 になる。キーの列を名指さないので、
/// キーの型に依らず同じ DDL で張れる。行を書き換えるトリガーと INSTEAD OF のトリガーは張らない（作らない形の宣言
/// <c>server-rewrite-triggers</c>・<c>server-instead-of-triggers</c>）。
/// </para>
/// <para>
/// 普段は、サーバーへ書く腕（版の競合・キーの重なり・上書き・作り直し・断られた書き込み・一意な値・循環・blob）を通す
/// 決定的なシナリオ 20 本（<see cref="RegularScenarios"/>）を流し、夜間は実 SQL Server に流れる全部のシナリオを流す。
/// どの行も、サーバーの監査の表に両方のトリガーの行が残ったこと（トリガーが張られ、書き込みが通ったこと）を表明する。
/// </para>
/// </remarks>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(SqlServerDslFuzzContainerCollection.Name)]
[RuntimeCell(RuntimeFeatures.SyncSupport, RuntimeTarget.AdoSqlServer)]
[RuntimeCell(RuntimeFeatures.UserTrigger, RuntimeTarget.AdoSqlServer)]
public sealed class SyncSupportAdoSqlServerTriggerRuntimeTests(
    SqlServerContainerFixture fixture,
    ITestOutputHelper output
)
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>夜間に全部のシナリオを流すときの並列度</summary>
    private const int NightlyScenarioParallelism = 2;

    /// <summary>トリガーを張るサーバーの業務の表</summary>
    private static readonly string[] TriggerTables =
    [
        "model_folders",
        "model_labels",
        "model_items",
        "model_events",
        "model_logical_parents",
        "model_logical_children",
    ];

    /// <summary>普段に流す決定的なシナリオ（サーバーへ書く腕ごとに選んだ 20 本）</summary>
    internal static readonly string[] RegularScenarios =
    [
        // 版の競合
        "conflict-collected-by-default-with-both-rows",
        "conflict-delete-of-row-updated-on-server",
        // キーの重なり
        "conflict-duplicate-key-on-server-is-reported",
        // LocalWins の上書きと作り直し
        "lw-overwrites-server-row",
        "lw-resurrects-row-missing-on-server",
        // 後勝ち（版を外した上書き・版なしの表）
        "lww-overwrites-and-resurrects-without-conflict",
        "lww-uploads-versionless-edits",
        "lww-cascade-save-with-versionless-child-uploads",
        // ServerWins
        "sw-discards-local-change",
        // 断られた書き込み
        "fk-delete-refused-on-server-holds-back-child-and-downloads-later-rows",
        "fk-lww-serverwins-settles-parent-missing-on-server",
        "n6-refused-write-leaves-nothing",
        "n6-upload-reparent-to-new-row",
        "n6-delete-parent-recorded-first",
        // 一意な値
        "swap-codes-settles-in-one-sync",
        "n7s-ascii-case-collect",
        // 循環
        "cycle-pin-to-new-item-uploads-in-rounds",
        // blob
        "blob-include-uploads-local-blob",
        "blob-inserted-row-blob-is-recorded-and-uploaded",
        // 取得
        "dl-server-update-after-upload-is-still-downloaded",
    ];

    /// <summary>監査の表と、表ごとの 2 つのトリガーを張る文（1 文ずつ流す）</summary>
    internal static IReadOnlyList<string> TriggerDdl { get; } =
    [
        "CREATE TABLE trigger_audit (seq int IDENTITY PRIMARY KEY, tbl nvarchar(40) NOT NULL, kind nchar(1) NOT NULL)",
        .. TriggerTables.SelectMany(table =>
            new[]
            {
                $"CREATE TRIGGER user_{table}_audit ON {table} AFTER INSERT, UPDATE, DELETE AS BEGIN "
                    + $"INSERT INTO trigger_audit (tbl, kind) SELECT N'{table}', N'R' FROM inserted "
                    + $"UNION ALL SELECT N'{table}', N'R' FROM deleted WHERE NOT EXISTS (SELECT 1 FROM inserted); END",
                $"CREATE TRIGGER user_{table}_log ON {table} AFTER INSERT, UPDATE, DELETE AS BEGIN "
                    + $"INSERT INTO trigger_audit (tbl, kind) VALUES (N'{table}', N'S'); END",
            }
        ),
    ];

    /// <summary>普段に流すシナリオの名前</summary>
    public static TheoryData<string> RegularNames() => new(RegularScenarios);

    /// <summary>
    /// トリガーを張った実 SQL Server のサーバー役の世界の組み方（端末は既定の新しいエンジンの端末）。データベースを消す前に、
    /// 監査の表の行ごとの行と文ごとの行の数を <paramref name="audits"/> へ積む
    /// </summary>
    private SyncModelWorldOptions OptionsWithTriggers(
        ConcurrentBag<(int Rows, int Statements)> audits
    ) =>
        new()
        {
            CreateServer = async (faults, ct) =>
                await SyncModelSqlServerServer.CreateAsync(
                    fixture.ConnectionString,
                    faults,
                    ct,
                    TriggerDdl,
                    (connectionString, dropCt) => ReadAuditAsync(connectionString, audits, dropCt)
                ),
            Name = "sqlserver-triggers",
        };

    /// <summary>監査の表の行ごとの行（R）と文ごとの行（S）の数を読む</summary>
    private static async Task ReadAuditAsync(
        string connectionString,
        ConcurrentBag<(int Rows, int Statements)> audits,
        CancellationToken ct
    )
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(
            "SELECT SUM(CASE WHEN kind = N'R' THEN 1 ELSE 0 END), SUM(CASE WHEN kind = N'S' THEN 1 ELSE 0 END) FROM trigger_audit",
            connection
        );
        await using var reader = await command.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        audits.Add(
            (
                reader.IsDBNull(0) ? 0 : reader.GetInt32(0),
                reader.IsDBNull(1) ? 0 : reader.GetInt32(1)
            )
        );
    }

    /// <summary>シナリオを、トリガーを張った世界で流し、直結と同じ違反になることと、両方のトリガーが動いたことを表明する</summary>
    private async Task AssertMatchesDirectWithTriggersAsync(string name)
    {
        var audits = new ConcurrentBag<(int Rows, int Statements)>();
        await SyncModelSqlServerRuntimeTests.AssertMatchesDirect(name, OptionsWithTriggers(audits));

        audits.Should().NotBeEmpty($"{name}: the server role was created and dropped");
        audits
            .Sum(a => a.Rows)
            .Should()
            .BePositive($"{name}: the per-row triggers fired on the server tables");
        audits
            .Sum(a => a.Statements)
            .Should()
            .BePositive($"{name}: the per-statement triggers fired on the server tables");
    }

    [Fact(
        DisplayName = "[Sync/モデル/SqlServer/トリガー] 普段に流すシナリオは、実 SQL Server に流れる決定的なシナリオで、重ならない"
    )]
    public void RegularScenarios_AreSqlServerScenarios()
    {
        var sqlServer = SyncModelScenarios
            .All.Where(s => s.RunsOn(SyncModelTransport.SqlServer))
            .Select(s => s.Name)
            .ToHashSet(StringComparer.Ordinal);

        RegularScenarios.Should().OnlyHaveUniqueItems();
        RegularScenarios.Where(n => !sqlServer.Contains(n)).Should().BeEmpty();
    }

    [Theory(
        DisplayName = "[Sync/モデル/SqlServer/トリガー] サーバーの表に利用者のトリガーがあっても、決定的なシナリオは直結と同じ違反になる"
    )]
    [MemberData(nameof(RegularNames))]
    public async Task Scenario_MatchesDirect_WithServerTriggers(string name)
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await AssertMatchesDirectWithTriggersAsync(name);
    }

    /// <summary>実 SQL Server に流れる全部の決定的なシナリオを、夜間（<see cref="EngineProfile.Nightly"/>）にだけ流す</summary>
    /// <remarks>
    /// プロファイルは種の決め方（<see cref="SeedSource.Resolve"/>）から読む。行ごとの Theory にしないのは、普段のプロファイルで行を出さない
    /// Theory がスキップ（スキップ 0 の原則に当たる）になるため（<see cref="SyncSupportRemoteAdoSqlServerRuntimeTests.Scenarios_MatchDirect_Nightly"/>
    /// と同じ形）。失敗はシナリオの名前と違反を並べて 1 つの報告にする。
    /// </remarks>
    [Fact(
        DisplayName = "[Sync/モデル/SqlServer/トリガー] サーバーの表に利用者のトリガーがあっても、全部の決定的なシナリオが直結と同じ違反になる（夜間だけ）"
    )]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    public async Task Scenarios_MatchDirect_WithServerTriggers_Nightly()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        var names = SyncModelScenarios
            .All.Where(s => s.RunsOn(SyncModelTransport.SqlServer))
            .Select(s => s.Name)
            .ToList();
        names.Should().NotBeEmpty();

        if (SeedSource.Resolve(SyncModelSignatures.Seeds).Profile != EngineProfile.Nightly)
        {
            output.WriteLine(
                $"regular profile: the {names.Count} scenarios run only in the nightly profile"
            );
            return;
        }

        var failures = new ConcurrentBag<string>();
        var runs = new ConcurrentBag<(string Name, TimeSpan Elapsed, int Rows, int Statements)>();
        await Parallel.ForEachAsync(
            names,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = NightlyScenarioParallelism,
                CancellationToken = Ct,
            },
            async (name, _) =>
            {
                var audits = new ConcurrentBag<(int Rows, int Statements)>();
                var started = System.Diagnostics.Stopwatch.GetTimestamp();
                try
                {
                    await SyncModelSqlServerRuntimeTests.AssertMatchesDirect(
                        name,
                        OptionsWithTriggers(audits)
                    );
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    failures.Add($"{name}:\n{e.Message}");
                }

                runs.Add(
                    (
                        name,
                        System.Diagnostics.Stopwatch.GetElapsedTime(started),
                        audits.Sum(a => a.Rows),
                        audits.Sum(a => a.Statements)
                    )
                );
            }
        );

        WriteNightlySummary(names.Count, runs);
        string.Join("\n\n", failures.OrderBy(f => f, StringComparer.Ordinal)).Should().BeEmpty();
        runs.Sum(r => r.Rows)
            .Should()
            .BePositive("the per-row triggers fired on the server tables");
        runs.Sum(r => r.Statements)
            .Should()
            .BePositive("the per-statement triggers fired on the server tables");
    }

    /// <summary>夜間の全部のシナリオの時間（中央値・最大・3 秒を超えたもの）と、監査の表に行が無かったシナリオを出力へ書く</summary>
    private void WriteNightlySummary(
        int count,
        IEnumerable<(string Name, TimeSpan Elapsed, int Rows, int Statements)> runs
    )
    {
        var ordered = runs.OrderBy(r => r.Elapsed).ToList();
        output.WriteLine($"nightly profile: ran {count} scenarios");

        if (ordered.Count == 0)
        {
            return;
        }

        var median = ordered[ordered.Count / 2].Elapsed;
        output.WriteLine(
            $"elapsed: median {median.TotalMilliseconds:F0} ms, max {ordered[^1].Elapsed.TotalMilliseconds:F0} ms ({ordered[^1].Name})"
        );

        foreach (var slow in ordered.Where(r => r.Elapsed > TimeSpan.FromSeconds(3)))
        {
            output.WriteLine($"slow: {slow.Name} {slow.Elapsed.TotalMilliseconds:F0} ms");
        }

        var silent = ordered
            .Where(r => r.Rows == 0 && r.Statements == 0)
            .Select(r => r.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();
        output.WriteLine($"no audit rows: {silent.Count}");

        foreach (var name in silent)
        {
            output.WriteLine($"no-audit: {name}");
        }
    }
}
