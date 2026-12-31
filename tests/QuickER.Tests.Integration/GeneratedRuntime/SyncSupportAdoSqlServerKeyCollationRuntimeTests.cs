using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedSyncKeyFixture;
using QuickER.Tests.GeneratedSyncKeyFixture.Repositories.Sqlite;
using QuickER.Tests.GeneratedSyncKeyFixture.Repositories.SqlServer;
using QuickER.Tests.Integration;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.ValuePools;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 主キーの列の照合順序がデータベースの既定と違う版なしの表を、実 SQL Server から端末（SQLite）まで同期し、サーバーの全行が端末にあるかを
/// 見る統合テスト
/// </summary>
/// <remarks>
/// <para>
/// ページの境目そのもの（型 × 照合順序 × 塊の大きさ）は差分ソースの表 <see cref="SyncKeyPagingRows"/> が見る。ここは、比べる値が化けた
/// ときの 3 つの出方を端末の行で見る：間の行を黙って読み飛ばす・同じキーで止まる（例外）・同じ行を読み続ける。
/// 読み続ける形は、同じキーの後ろを 2 度目に頼まれた所で差分ソースの包み（<see cref="RepeatedKeyGuard"/>）が止めるので、遅い機械の
/// 時間切れと区別でき、行もたまらない。
/// </para>
/// <para>
/// 端末は先に 1 行だけを受け取っておき、その行をサーバーで書き換えてから、ほかの行と一緒に降ろす。行が抜けたときに、端末の古い行が
/// 残るのか消えるのかも、同じ表明の文に出る。
/// </para>
/// </remarks>
[Trait("Category", "Integration")]
[Collection(SqlServerContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(RuntimeFeatures.SyncSupport, RuntimeTarget.AdoSqlServer)]
public sealed class SyncSupportAdoSqlServerKeyCollationRuntimeTests(
    SqlServerContainerFixture fixture
) : IAsyncLifetime
{
    private const string ServerKey = "server";

    private const string LocalKey = "local";

    /// <summary>1 回の同期を打ち切るまでの時間</summary>
    private static readonly TimeSpan RunLimit = TimeSpan.FromSeconds(20);

    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly SqlServerContainerFixture _fixture = fixture;
    private readonly SqliteTempDatabase _sqlite = SqliteTempDatabase.Create();

    /// <summary>サーバーと端末に図の DDL を当てる</summary>
    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.UnavailableReason);

        await _fixture.ResetSchemaAsync(Ct);
        await _fixture.ApplyDdlAsync(SyncKeyFixtureDefinition.Build(), Ct);
        await _sqlite.ApplyDdlAsync(SyncKeyFixtureDefinition.BuildSqliteMirror(), Ct);
    }

    /// <summary>一時 DB を破棄する</summary>
    public ValueTask DisposeAsync()
    {
        _sqlite.Dispose();

        return ValueTask.CompletedTask;
    }

    [Theory(
        DisplayName = "[Sync/SqlServer] 主キーの列の照合順序が既定と違っても、同期はサーバーの全行を端末へ届ける"
    )]
    [InlineData("skipped", 1)]
    [InlineData("stopped", 2)]
    [InlineData("looping", 1)]
    public async Task Sync_BringsEveryServerRowDown(string shape, int batchSize)
    {
        var (collation, keys, first) = ShapeOf(shape);
        await SetCollationAsync(collation);
        await using var provider = BuildProvider();
        var server = provider.GetRequiredKeyedService<ISynckeyVarcharRepository>(ServerKey);

        await SeedAsync(server, first);
        await SyncAsync(provider, batchSize);
        await EditAndFillAsync(server, first, keys);
        var failure = await Record.ExceptionAsync(() => SyncAsync(provider, batchSize));

        (Answer(failure), await RowsAsync(provider, LocalKey))
            .Should()
            .Be(("なし", await RowsAsync(provider, ServerKey)));
    }

    [Fact(
        DisplayName = "[Sync/SqlServer] 比べる値が化ける差分ソースで行が抜けた端末は、次の同期で抜けた行を受け取る"
    )]
    public async Task Sync_BringsRowsAnEarlierVersionSkipped()
    {
        var (collation, keys, first) = ShapeOf("skipped");
        await SetCollationAsync(collation);
        await using var earlier = BuildProvider("CAST(@afterKey AS varchar(20))");
        await using var current = BuildProvider();
        var server = current.GetRequiredKeyedService<ISynckeyVarcharRepository>(ServerKey);

        await SeedAsync(server, first);
        await SyncAsync(earlier, 1);
        await EditAndFillAsync(server, first, keys);
        await SyncAsync(earlier, 1);
        (await RowsAsync(current, LocalKey))
            .Should()
            .NotBe(await RowsAsync(current, ServerKey), "前の版は行を読み飛ばす（前提）");

        await SyncAsync(current, 1);

        (await RowsAsync(current, LocalKey)).Should().Be(await RowsAsync(current, ServerKey));
    }

    /// <summary>形ごとの照合順序・サーバーのキー・端末が先に受け取るキー</summary>
    private static (string Collation, string[] Keys, string First) ShapeOf(string shape) =>
        shape == "skipped"
            ? (
                "Japanese_CI_AS",
                ["!", TextEdges.IdeographicComma, TextEdges.IdeographicFullStop, "a", "b"],
                TextEdges.IdeographicFullStop
            )
            : (
                "SQL_Latin1_General_CP1251_CI_AS",
                ["ab", "№", "Ж", "Я"],
                // 塊が 1 行だと、化けるキーは 1 行だけの同期でも止まる。読み続ける形は、化けないキーを先に渡して初めて出る
                shape == "looping"
                    ? "ab"
                    : "Ж"
            );

    private async Task SetCollationAsync(string collation) =>
        await new SyncKeyPagingHarness(_fixture.ConnectionString).SetKeyCollationAsync(
            GeneratedSyncTables.SynckeyVarchar.TableName,
            "varchar(20)",
            collation,
            Ct
        );

    private static Task SeedAsync(ISynckeyVarcharRepository server, string key) =>
        server.InsertAsync(new SynckeyVarcharEntity { KeyCode = key, Memo = "old" }, Ct);

    /// <summary>端末が持つ行をサーバーで書き換え、残りの行を足す</summary>
    private static async Task EditAndFillAsync(
        ISynckeyVarcharRepository server,
        string first,
        string[] keys
    )
    {
        var edited = (await server.GetByIdAsync(first, Ct))!;
        edited.Memo = "new";
        await server.UpdateAsync(edited, cancellationToken: Ct);

        foreach (var key in keys.Where(key => key != first))
        {
            await server.InsertAsync(new SynckeyVarcharEntity { KeyCode = key, Memo = "new" }, Ct);
        }
    }

    private static async Task SyncAsync(IServiceProvider provider, int batchSize)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(RunLimit);
        await provider
            .GetRequiredService<SyncEngine>()
            .SyncAsync(
                new() { Mode = SyncMode.LastWriteWins, DownloadBatchSize = batchSize },
                limit.Token
            );
    }

    private static string Answer(Exception? failure) =>
        failure switch
        {
            null => "なし",
            OperationCanceledException => "時間切れ",
            _ => $"{failure.GetType().Name}: {failure.Message}",
        };

    /// <summary>表の全行（キーの序数の順の「キー=memo」）</summary>
    private static async Task<string> RowsAsync(IServiceProvider provider, string serviceKey)
    {
        var rows = await provider
            .GetRequiredKeyedService<ISynckeyVarcharRepository>(serviceKey)
            .Query()
            .ToListAsync(Ct);

        return string.Join(
            " ",
            rows.OrderBy(row => row.KeyCode, StringComparer.Ordinal)
                .Select(row => $"{row.KeyCode}={row.Memo}")
        );
    }

    /// <summary>端末のエンジンを DI で組む</summary>
    /// <param name="afterKey">差分ソースが前のページの最後のキーと比べる式（省略したら生成した式）</param>
    private ServiceProvider BuildProvider(string? afterKey = null)
    {
        var services = new ServiceCollection();
        services.AddGeneratedSqlServerRepositories(ServerKey, _fixture.ConnectionString);
        services.AddGeneratedSqliteRepositories(LocalKey, _sqlite.ReadWriteCreateConnectionString);
        services.AddGeneratedSyncSupport(ServerKey, LocalKey);

        if (afterKey is not null)
        {
            services.AddScoped<ISyncServerSource<SynckeyVarcharEntity, string>>(
                provider => new VersionlessDirectSyncSource<SynckeyVarcharEntity, string>(
                    provider.GetRequiredKeyedService<ISqlExecutor>(ServerKey),
                    provider.GetRequiredKeyedService<ISynckeyVarcharRepository>(ServerKey),
                    WithAfterKey(afterKey)
                )
            );
        }

        var source = services.Last(service =>
            service.ServiceType == typeof(ISyncServerSource<SynckeyVarcharEntity, string>)
        );
        services.AddScoped<ISyncServerSource<SynckeyVarcharEntity, string>>(
            provider => new RepeatedKeyGuard(
                (ISyncServerSource<SynckeyVarcharEntity, string>)
                    source.ImplementationFactory!(provider)
            )
        );

        return services.BuildServiceProvider();
    }

    /// <summary>生成した記述子の写しの、次のページの SQL だけを差し替える（前の版の生成物の差分ソースになる）</summary>
    private static SyncTableDescriptor<SynckeyVarcharEntity, string> WithAfterKey(string afterKey)
    {
        var descriptor = GeneratedSyncTables.SynckeyVarchar;
        var copy =
            (SyncTableDescriptor<SynckeyVarcharEntity, string>)
                typeof(object)
                    .GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(descriptor, null)!;
        typeof(SyncTableDescriptor<SynckeyVarcharEntity, string>)
            .GetProperty(nameof(copy.ServerPageAfterSql))!
            .SetValue(
                copy,
                $"SELECT TOP (@batchSize) * FROM [{descriptor.TableName}] WHERE [key_code] > {afterKey} ORDER BY [key_code]"
            );

        return copy;
    }

    /// <summary>1 回の読み取りの中で、同じキーの後ろを 2 度頼まれたら止める差分ソースの包み</summary>
    private sealed class RepeatedKeyGuard(ISyncServerSource<SynckeyVarcharEntity, string> inner)
        : ISyncServerSource<SynckeyVarcharEntity, string>
    {
        private readonly HashSet<string> _asked = new(StringComparer.Ordinal);

        public IRemoteRepositoryCore<SynckeyVarcharEntity, string> Writer => inner.Writer;

        public ISyncBinaryColumns<string>? BinaryColumns => inner.BinaryColumns;

        public Task<byte[]?> GetChangeCeilingAsync(CancellationToken cancellationToken = default) =>
            inner.GetChangeCeilingAsync(cancellationToken);

        public Task<SyncChangeBatch<SynckeyVarcharEntity>> GetChangesAsync(
            byte[]? anchor,
            byte[]? ceiling,
            int batchSize,
            CancellationToken cancellationToken = default
        ) => inner.GetChangesAsync(anchor, ceiling, batchSize, cancellationToken);

        public Task<SyncChangeBatch<SynckeyVarcharEntity>> GetFirstPageAsync(
            int batchSize,
            CancellationToken cancellationToken = default
        )
        {
            _asked.Clear();

            return inner.GetFirstPageAsync(batchSize, cancellationToken);
        }

        public Task<SyncChangeBatch<SynckeyVarcharEntity>> GetPageAfterAsync(
            string afterKey,
            int batchSize,
            CancellationToken cancellationToken = default
        ) =>
            _asked.Add(afterKey)
                ? inner.GetPageAfterAsync(afterKey, batchSize, cancellationToken)
                : throw new InvalidOperationException($"同じキーの後ろを 2 度読んだ：{afterKey}");

        public Task<IReadOnlyList<string>> GetAllKeysAsync(
            CancellationToken cancellationToken = default
        ) => inner.GetAllKeysAsync(cancellationToken);
    }
}
