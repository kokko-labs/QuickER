using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedSyncKeyFixture;
using QuickER.Tests.GeneratedSyncKeyFixture.Repositories.Sqlite;
using QuickER.Tests.GeneratedSyncKeyFixture.Repositories.SqlServer;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 式から DB が値を作る無制限バイナリの列がある表を、blob を運ぶ同期（<c>IncludeUnboundedBinary</c>）が、実 SQL Server の本物の計算列へ
/// 書かずに往復できることを検証するテストクラス
/// </summary>
/// <remarks>
/// <para>
/// 図の計算列は式を持たないので、サーバーの表は手書きの DDL で、<c>memo</c> のハッシュを返す計算列を持つ形に作り直す。端末（SQLite）は
/// 方言変換した図の表で、<c>digest</c> は普通の列になる。SQL Server は計算列への UPDATE を断るので、送る列の一覧に計算列が入ると、
/// 端末の書き込みを送る同期が毎回失敗する。
/// </para>
/// <para>
/// 表は 2 つ：除外する無制限バイナリが計算列だけの <c>synckey_digests</c> と、書ける列 <c>body</c> と並ぶ <c>synckey_documents</c>
/// （書ける列は両方の向きに届く＝対照。版の列を持つ）。計算列は降ろさない（docs の計算列の節）。生成の段は型 × 役割の総当たりが受け持ち、ここは
/// 本物の計算列でなければ見えない断り方だけを見る。
/// </para>
/// </remarks>
[Trait("Category", "Integration")]
[Collection(SqlServerContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(RuntimeFeatures.SyncSupport, RuntimeTarget.AdoSqlServer)]
public sealed class SyncSupportAdoSqlServerComputedBinaryRuntimeTests(
    SqlServerContainerFixture fixture
) : IAsyncLifetime
{
    private const string ServerKey = "server";

    private const string LocalKey = "local";

    private const string DigestColumn =
        "digest AS CAST(HASHBYTES('SHA2_256', ISNULL(memo, N'')) AS varbinary(max))";

    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly SqlServerContainerFixture _fixture = fixture;
    private readonly SqliteTempDatabase _sqlite = SqliteTempDatabase.Create();
    private ServiceProvider _provider = null!;

    /// <summary>計算列の 2 表だけを本物の計算列で作り直し、DI で端末のエンジンを組む</summary>
    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.UnavailableReason);

        await _fixture.ResetSchemaAsync(Ct);
        await _fixture.ApplyDdlAsync(SyncKeyFixtureDefinition.Build(), Ct);
        await _sqlite.ApplyDdlAsync(SyncKeyFixtureDefinition.BuildSqliteMirror(), Ct);

        var services = new ServiceCollection();
        services.AddGeneratedSqlServerRepositories(ServerKey, _fixture.ConnectionString);
        services.AddGeneratedSqliteRepositories(LocalKey, _sqlite.ReadWriteCreateConnectionString);
        services.AddGeneratedSyncSupport(ServerKey, LocalKey);
        _provider = services.BuildServiceProvider();

        await _provider
            .GetRequiredKeyedService<ISqlExecutor>(ServerKey)
            .ExecuteSqlAsync(
                $"DROP TABLE {SyncKeyFixtureDefinition.DigestTable}; DROP TABLE {SyncKeyFixtureDefinition.DocumentTable}; "
                    + $"CREATE TABLE {SyncKeyFixtureDefinition.DigestTable} (doc_id int NOT NULL PRIMARY KEY, memo nvarchar(40) NULL, {DigestColumn}); "
                    + $"CREATE TABLE {SyncKeyFixtureDefinition.DocumentTable} (doc_id int NOT NULL PRIMARY KEY, memo nvarchar(40) NULL, body varbinary(max) NULL, {DigestColumn}, row_ver rowversion NOT NULL);",
                null,
                Ct
            );
    }

    /// <summary>DI コンテナと一時 DB を破棄する</summary>
    public ValueTask DisposeAsync()
    {
        _provider?.Dispose();
        _sqlite.Dispose();

        return ValueTask.CompletedTask;
    }

    [Fact(
        DisplayName = "[Sync/SqlServer] 除外する無制限バイナリが計算列だけの表は、端末の挿入と更新を送れ、サーバーの行を降ろせ、計算列は運ばない"
    )]
    public async Task ComputedBinaryOnly_RoundTrips()
    {
        var local = _provider.GetRequiredKeyedService<ISynckeyDigestRepository>(LocalKey);
        var server = _provider.GetRequiredKeyedService<ISynckeyDigestRepository>(ServerKey);

        // 端末の挿入
        await local.InsertAsync(new SynckeyDigestEntity { DocId = 1, Memo = "one" }, Ct);
        await SyncAsync();
        await AssertDigestAsync(server, 1, "one");

        // 端末の更新と、サーバーの挿入
        var edited = (await local.GetByIdAsync(1, Ct))!;
        edited.Memo = "one-edited";
        await local.UpdateAsync(edited, cancellationToken: Ct);
        await server.InsertAsync(new SynckeyDigestEntity { DocId = 2, Memo = "two" }, Ct);
        await SyncAsync();

        await AssertDigestAsync(server, 1, "one-edited");
        (await local.GetByIdAsync(2, Ct))!.Memo.Should().Be("two");

        using var copied = new MemoryStream();
        (await local.ReadDigestAsync(2, copied, Ct)).Should().BeFalse("計算列は端末へ写さない");
    }

    [Fact(
        DisplayName = "[Sync/SqlServer] 端末の行の口は、計算列の無制限バイナリへの書き込みを断る（読む口は使える）"
    )]
    public async Task LocalRowStore_RefusesComputedBinary()
    {
        var local = _provider.GetRequiredKeyedService<ISynckeyDocumentRepository>(LocalKey);
        await local.InsertAsync(new SynckeyDocumentEntity { DocId = 1, Memo = "one" }, Ct);
        var rows = new SqliteLocalRowStore(
            _provider.GetRequiredKeyedService<QuickER.Tests.GeneratedSyncKeyFixture.Repositories.Sqlite.ISqlConnectionFactory>(
                LocalKey
            )
        );
        await using var connection = rows.CreateDedicatedConnection();
        await connection.OpenAsync(Ct);

        (await WriteAsync(nameof(SynckeyDocumentEntity.Body))).Should().BeTrue();
        var write = () => WriteAsync(nameof(SynckeyDocumentEntity.Digest));
        await write.Should().ThrowAsync<ArgumentException>().WithParameterName("propertyName");
        using var destination = new MemoryStream();
        (
            await rows.ReadBinaryAsync<SynckeyDocumentEntity>(
                connection,
                1,
                nameof(SynckeyDocumentEntity.Digest),
                destination,
                Ct
            )
        )
            .Should()
            .BeFalse();

        async Task<bool> WriteAsync(string property)
        {
            using var source = new MemoryStream([1]);

            return await rows.WriteBinaryAsync<SynckeyDocumentEntity>(
                connection,
                1,
                property,
                source,
                1,
                Ct
            );
        }
    }

    [Theory(
        DisplayName = "[Sync/SqlServer] 書ける無制限バイナリと計算列の無制限バイナリが並ぶ版ありの表は、書ける列だけを両方の向きに運ぶ"
    )]
    [InlineData(SyncMode.Versioned)]
    [InlineData(SyncMode.LastWriteWins)]
    public async Task WritableBesideComputedBinary_RoundTrips(SyncMode mode)
    {
        var local = _provider.GetRequiredKeyedService<ISynckeyDocumentRepository>(LocalKey);
        var server = _provider.GetRequiredKeyedService<ISynckeyDocumentRepository>(ServerKey);

        await local.InsertAsync(new SynckeyDocumentEntity { DocId = 1, Memo = "one" }, Ct);
        await WriteBodyAsync(local, 1, [1, 2, 3]);
        await server.InsertAsync(new SynckeyDocumentEntity { DocId = 2, Memo = "two" }, Ct);
        await WriteBodyAsync(server, 2, [4, 5]);
        await SyncAsync(mode);

        (await ReadBodyAsync(server, 1)).Should().Equal(1, 2, 3);
        (await ReadBodyAsync(local, 2)).Should().Equal(4, 5);

        // 端末が blob だけを書き換えた更新
        await WriteBodyAsync(local, 1, [9]);
        await SyncAsync(mode);

        (await ReadBodyAsync(server, 1)).Should().Equal(9);
        using var digest = new MemoryStream();
        (await server.ReadDigestAsync(1, digest, Ct)).Should().BeTrue();
        digest.ToArray().Should().Equal(HashOf("one"));
        using var copied = new MemoryStream();
        (await local.ReadDigestAsync(2, copied, Ct)).Should().BeFalse("計算列は端末へ写さない");
    }

    [Fact(
        DisplayName = "[Sync/SqlServer] 前の版が端末へ降ろした計算列の値は、同期でも洗い替えでも変わらず、端末で NULL にすれば消えてサーバーを変えない"
    )]
    public async Task DigestFromEarlierVersion_StaysUntilCleared()
    {
        var local = _provider.GetRequiredKeyedService<ISynckeyDocumentRepository>(LocalKey);
        var server = _provider.GetRequiredKeyedService<ISynckeyDocumentRepository>(ServerKey);
        await server.InsertAsync(new SynckeyDocumentEntity { DocId = 1, Memo = "one" }, Ct);
        await SyncAsync();

        // 前の版が降ろした形（端末の普通の列に値がある）。端末の SQL は送る印を付けるので、印を落とす同期を 1 回挟む
        await SetLocalDigestAsync("x'0102'");
        await SyncAsync();
        (await ReadDigestAsync(local)).Should().Equal(1, 2);

        var changed = (await server.GetByIdAsync(1, Ct))!;
        changed.Memo = "two";
        await server.UpdateAsync(changed, cancellationToken: Ct);
        await SyncAsync();
        (await local.GetByIdAsync(1, Ct))!.Memo.Should().Be("two");
        (await ReadDigestAsync(local)).Should().Equal([1, 2], "同期は計算列に触らない");

        var engine = _provider.GetRequiredService<SyncEngine>();

        foreach (var carries in new[] { true, false })
        {
            await engine.RefreshAsync(
                new SyncRefreshOptions
                {
                    IncludeUnboundedBinary = carries,
                    DiscardLocalUnboundedBinaries = !carries,
                },
                Ct
            );
            (await ReadDigestAsync(local))
                .Should()
                .Equal([1, 2], $"洗い替え（blob を運ぶ {carries}）は計算列に触らない");
        }

        await SetLocalDigestAsync("NULL");
        await SyncAsync();
        (await ReadDigestAsync(local)).Should().BeNull();
        (await server.GetByIdAsync(1, Ct))!.Memo.Should().Be("two");
        (await ReadDigestAsync(server)).Should().Equal(HashOf("two"));
    }

    private Task SetLocalDigestAsync(string literal) =>
        _provider
            .GetRequiredKeyedService<ISqlExecutor>(LocalKey)
            .ExecuteSqlAsync(
                $"UPDATE {SyncKeyFixtureDefinition.DocumentTable} SET digest = {literal} WHERE doc_id = 1",
                null,
                Ct
            );

    private static async Task<byte[]?> ReadDigestAsync(ISynckeyDocumentRepository repository)
    {
        using var destination = new MemoryStream();

        return await repository.ReadDigestAsync(1, destination, Ct) ? destination.ToArray() : null;
    }

    /// <summary>blob を運ぶ同期を 1 回流し、競合が無いことを見る</summary>
    private async Task SyncAsync(SyncMode mode = SyncMode.LastWriteWins)
    {
        var result = await _provider
            .GetRequiredService<SyncEngine>()
            .SyncAsync(new SyncOptions { Mode = mode, IncludeUnboundedBinary = true }, Ct);
        result.Conflicts.Should().BeEmpty();
        (result.Uploaded + result.Downloaded).Should().BePositive("同期が表を対象にしている");
    }

    private static async Task AssertDigestAsync(
        ISynckeyDigestRepository server,
        int id,
        string memo
    )
    {
        (await server.GetByIdAsync(id, Ct))!.Memo.Should().Be(memo);
        using var digest = new MemoryStream();
        (await server.ReadDigestAsync(id, digest, Ct)).Should().BeTrue();
        digest.ToArray().Should().Equal(HashOf(memo));
    }

    /// <summary>計算列の値（<c>memo</c> の UTF-16 のハッシュ）</summary>
    private static byte[] HashOf(string memo) => SHA256.HashData(Encoding.Unicode.GetBytes(memo));

    private static async Task WriteBodyAsync(
        ISynckeyDocumentRepository repository,
        int id,
        byte[] content
    )
    {
        using var source = new MemoryStream(content);
        (await repository.WriteBodyAsync(id, source, content.Length, Ct)).Should().BeTrue();
    }

    private static async Task<byte[]?> ReadBodyAsync(ISynckeyDocumentRepository repository, int id)
    {
        using var destination = new MemoryStream();

        return await repository.ReadBodyAsync(id, destination, Ct) ? destination.ToArray() : null;
    }
}
