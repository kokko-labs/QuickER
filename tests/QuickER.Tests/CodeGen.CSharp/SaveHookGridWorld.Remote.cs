using System;
using System.Data.Common;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QuickER.Runtime;
using QuickER.Runtime.AspNetCore;
using QuickER.Runtime.InMemory;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>フックの網の世界の、リモートで保存する部分（サーバーは SQLite かインメモリで保存する）</summary>
internal sealed partial class HookWorld<TChild>
{
    private readonly HttpClient _client = new();
    private WebApplication? _server;

    /// <summary>サーバーがインメモリで保存するときのストア（無ければ SQLite で保存する）</summary>
    private InMemoryDataStore? _serverStore;

    private async partial Task<DbConnection?> OpenOtherAsync(
        HookBackend backend,
        InMemoryDataStore store,
        CancellationToken cancellationToken
    )
    {
        _serverStore = backend == HookBackend.RemoteInMemory ? store : null;

        if (backend is HookBackend.Remote or HookBackend.RemoteInMemory)
        {
            await EnsureServerAsync(cancellationToken);
        }

        return null;
    }

    private partial IRemoteRepositoryCore<HookParent<TChild>, int> OtherRepository(
        HookBackend backend
    ) =>
        backend is HookBackend.Remote or HookBackend.RemoteInMemory
            ? new RemoteRepository(_client)
            : throw new InvalidOperationException($"知らない実装先 {backend}");

    private async partial ValueTask DisposeOthersAsync()
    {
        _client.Dispose();

        if (_server is not null)
        {
            await _server.DisposeAsync();
        }
    }

    private static partial string? OtherAnswerOf(Exception exception) => null;

    private async Task EnsureServerAsync(CancellationToken cancellationToken)
    {
        if (_server is not null)
        {
            return;
        }

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddScoped(_ =>
            _serverStore is { } store ? MemoryRepository(store) : AdoRepository()
        );
        _server = builder.Build();
        RemoteServerEngine.MapCrud<HookParent<TChild>, int, Capturing>(
            _server.MapGroup(RemotePaths.DefaultPrefix),
            RemoteRepository.Route
        );
        await _server.StartAsync(cancellationToken);
        _client.BaseAddress = new Uri($"{_server.Urls.First()}{RemotePaths.DefaultPrefix}/");
    }

    private sealed class RemoteRepository(HttpClient client)
        : HttpRemoteRepositoryCore<HookParent<TChild>, int>(client, Route)
    {
        public const string Route = "Parent";
    }
}
