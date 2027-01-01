using System;
using System.Collections.Generic;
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

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>手書きの型を、1 回だけのサーバーを立ててリモートで保存する口</summary>
/// <remarks>組が多い網は、サーバーを使い回す自分の世界を持つ。ここは、決まった行を 1 つずつ流す表が使う。</remarks>
internal static class HandwrittenRemote
{
    /// <summary>サーバーを立て、クライアントから <paramref name="roots"/> を保存する</summary>
    /// <param name="repository">サーバーが使う Repository</param>
    /// <param name="roots">保存する根</param>
    /// <param name="cancellationToken">取り消し</param>
    /// <param name="logs">サーバーのログの受け手（要らなければ <c>null</c>）</param>
    public static async Task<SaveResult> SaveAsync<TRoot, TRepository>(
        TRepository repository,
        IReadOnlyList<TRoot> roots,
        CancellationToken cancellationToken,
        ILoggerProvider? logs = null
    )
        where TRoot : EntityBaseCore, new()
        where TRepository : class, IRemoteRepositoryCore<TRoot, int>
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();

        if (logs is not null)
        {
            builder.Logging.AddProvider(logs);
        }

        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(repository);
        await using var server = builder.Build();
        RemoteServerEngine.MapCrud<TRoot, int, TRepository>(
            server.MapGroup(RemotePaths.DefaultPrefix),
            Client<TRoot>.Route
        );
        await server.StartAsync(cancellationToken);
        using var client = new HttpClient
        {
            BaseAddress = new Uri($"{server.Urls.First()}{RemotePaths.DefaultPrefix}/"),
        };
        return await new Client<TRoot>(client).SaveAsync(
            roots,
            cancellationToken: cancellationToken
        );
    }

    private sealed class Client<TRoot>(HttpClient client)
        : HttpRemoteRepositoryCore<TRoot, int>(client, Route)
        where TRoot : EntityBaseCore, new()
    {
        public const string Route = "Root";
    }
}
