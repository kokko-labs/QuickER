using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using QuickER.AI;
using QuickER.AI.Mock;
using QuickER.Model;
using QuickER.Tests.AI.ChatEngines;
using Xunit.Sdk;

namespace QuickER.Tests.AI.Mock.Dialog;

/// <summary>API キー方式の 1 ターンの送り先</summary>
/// <param name="Provider">プロバイダー</param>
/// <param name="Model">モデル</param>
/// <param name="Key">API キー（ローカル LLM のキーが空なら、エンジンが代わりに送る値）</param>
/// <param name="Url">接続先の URL</param>
internal sealed record ConnectionDestination(
    AiProvider Provider,
    string Model,
    string Key,
    string Url
)
{
    /// <summary>Claude の接続先（接続の値は URL を持たず、SDK の既定へ送る）</summary>
    public const string AnthropicUrl = "（Anthropic の SDK の既定）";

    /// <summary>OpenAI の接続先（<see cref="OpenAiChatConnection.ResolveEndpoint"/> の既定）</summary>
    public const string OpenAiUrl = "https://api.openai.com/v1";
}

/// <summary>観測した 1 ターン</summary>
/// <param name="Destination">送り先（送ったターンは通信から、送らないターンはドライバの接続から読む）</param>
/// <param name="Ready">エンジンが送れると答えたか</param>
/// <param name="Attachments">エンジンが答えた、添付できる種類</param>
/// <param name="Sent">偽のサーバーへ実際に送ったか</param>
internal sealed record ConnectionProbeTurn(
    ConnectionDestination Destination,
    bool Ready,
    AttachmentSupport Attachments,
    bool Sent
);

/// <summary>生成を止める所</summary>
internal enum ConnectionProbePoint
{
    /// <summary>始める前の確認が済んだ後・エンジンを作る前</summary>
    BeforeEngine,

    /// <summary>1 つ目のターンの後</summary>
    AfterFirstTurn,
}

/// <summary>
/// VM が生成器へ渡した本物の API キーのエンジンのファクトリで 2 ターン進め、ターンごとの送り先を記録する薄い生成器
/// </summary>
/// <remarks>
/// <para>
/// ファクトリは VM の外へ出る口が無いので、VM が作った本物の <see cref="MockProjectGenerator"/> の中からリフレクションで取り、
/// VM の生成器をこの型へ差し替える（<see cref="Attach"/>）。会話のファクトリでなく生成器へ渡したファクトリを取るので、
/// 2 つが別の組み立てになっても、生成の側を見続ける。
/// </para>
/// <para>
/// 送るのは、送る直前のドライバの接続がローカル LLM で、接続先が自分の偽のサーバーのときだけにする。それ以外
/// （OpenAI・Claude・既定の URL のローカル LLM）は送らず、接続の値だけを記録する。
/// </para>
/// </remarks>
internal sealed class ConnectionProbeGenerator : IMockProjectGenerator, IErDiagramToolHost
{
    private readonly Func<ErChatProfile, IErDiagramToolHost, IErChatEngine> _engineFactory;
    private readonly ConnectionProbeServer _server;
    private readonly List<List<ConnectionProbeTurn>> _runs = [];
    private ConnectionProbePoint? _holdPoint;
    private TaskCompletionSource _held = NewSignal();
    private TaskCompletionSource _released = NewSignal();
    private Exception? _failure;

    private ConnectionProbeGenerator(
        Func<ErChatProfile, IErDiagramToolHost, IErChatEngine> engineFactory,
        ConnectionProbeServer server
    )
    {
        _engineFactory = engineFactory;
        _server = server;
    }

    /// <summary>生成ごとの、観測したターン（送った順）</summary>
    public IReadOnlyList<IReadOnlyList<ConnectionProbeTurn>> Runs => _runs;

    /// <inheritdoc />
    public IReadOnlyList<MockProjectTarget> Targets { get; } =
    [MockProjectTarget.Blazor, MockProjectTarget.Wpf];

    /// <summary>VM が作った本物の生成器からエンジンのファクトリを取り、VM の生成器をこの型へ差し替える</summary>
    /// <param name="vm">本物の生成器を持つ VM（<see cref="MockDialogHarness.CreateWithRealApiKeyEngine"/>）</param>
    /// <param name="server">送り先の偽のサーバー</param>
    public static ConnectionProbeGenerator Attach(
        MockGenerationDialogViewModel vm,
        ConnectionProbeServer server
    )
    {
        var generatorField = FieldOf(vm.GetType(), "_mockProjectGenerator");
        var generator = generatorField.GetValue(vm);
        generator
            .Should()
            .BeOfType<MockProjectGenerator>("VM が作った本物の生成器からファクトリを取る");
        var factory =
            FieldOf(typeof(MockProjectGenerator), "_apiKeyEngineFactory").GetValue(generator)
                as Func<ErChatProfile, IErDiagramToolHost, IErChatEngine>
            ?? throw new XunitException(
                "本物の生成器に API キーのエンジンのファクトリが渡されていない"
            );
        var probe = new ConnectionProbeGenerator(factory, server);
        generatorField.SetValue(vm, probe);
        return probe;
    }

    /// <summary>生成の外で、VM が生成器へ渡したファクトリを呼ぶ</summary>
    public IErChatEngine CreateEngineOutsideGeneration() =>
        _engineFactory(MockDesignProfile.FolderMockDesign, this);

    /// <summary>次の生成を、指定した所で <see cref="Release"/> まで止める</summary>
    /// <param name="point">止める所</param>
    public void HoldAt(ConnectionProbePoint point)
    {
        _held = NewSignal();
        _released = NewSignal();
        _holdPoint = point;
    }

    /// <summary>生成が止まるまで待つ（止まる前に終わったら、その原因を投げる）</summary>
    /// <param name="run">生成の実行</param>
    public async Task WaitUntilHeldAsync(Task run)
    {
        var first = await Task.WhenAny(_held.Task, run).WaitAsync(MockDialogHarness.Patience);

        if (first == run)
        {
            await run;
            ThrowIfFailed();
            throw new XunitException("生成が、止める所へ着く前に終わった");
        }
    }

    /// <summary>止めた生成を進める（止めていなければ何もしない）</summary>
    public void Release()
    {
        _holdPoint = null;
        _released.TrySetResult();
    }

    /// <summary>生成の中で起きた例外を投げ直す（VM は生成器の例外を状態の文へ畳むので、行がここで見る）</summary>
    public void ThrowIfFailed()
    {
        if (_failure is not null)
        {
            ExceptionDispatchInfo.Throw(_failure);
        }
    }

    /// <inheritdoc />
    public bool IsAgentAvailable(ErChatBackendKind backend) => true;

    /// <inheritdoc />
    public Task<bool> IsDotnetAvailableAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(true);

    /// <inheritdoc />
    public async Task<MockProjectGenerationResult> GenerateAsync(
        ErDiagram diagram,
        string mockFolder,
        string? additionalInstructions,
        string outputDirectory,
        string projectName,
        MockProjectTarget target,
        ErChatBackendKind backend,
        string model,
        string modelProvider,
        Action<string> onProgress,
        Func<MockProjectConfirmation, bool>? confirm = null,
        CancellationToken cancellationToken = default
    )
    {
        var turns = new List<ConnectionProbeTurn>();
        _runs.Add(turns);

        try
        {
            backend.Should().Be(ErChatBackendKind.ApiKey, "API キー方式の生成を観測する");
            await PassAsync(ConnectionProbePoint.BeforeEngine);

            var engine = _engineFactory(MockDesignProfile.FolderMockDesign, this);
            bool success;

            try
            {
                await engine.InitializeAsync(cancellationToken);
                await engine.StartConversationAsync(cancellationToken);
                success = await RunTurnAsync(engine, turns, cancellationToken);
                await PassAsync(ConnectionProbePoint.AfterFirstTurn);
                // 失敗したターンの後は続けない（本物の実行器と同じ）
                success = success && await RunTurnAsync(engine, turns, cancellationToken);
            }
            finally
            {
                await engine.DisposeAsync();
            }

            return new MockProjectGenerationResult(
                success,
                success ? "完了しました。" : "失敗しました。",
                outputDirectory,
                LogPath: null
            );
        }
        catch (Exception ex)
        {
            _failure = ex;
            throw;
        }
    }

    /// <inheritdoc />
    public Task InterruptAsync() => Task.CompletedTask;

    /// <inheritdoc />
    /// <remarks>偽のサーバーはツールを呼ばない。</remarks>
    public (string Result, bool Success) Execute(string toolName, string argumentsJson) =>
        ($"Unexpected tool call: {toolName}", false);

    /// <summary>止める所なら、進められるまで待つ</summary>
    private async Task PassAsync(ConnectionProbePoint point)
    {
        if (_holdPoint != point)
        {
            return;
        }

        var released = _released.Task;
        _held.TrySetResult();
        await released.WaitAsync(MockDialogHarness.Patience);
    }

    /// <summary>1 ターン進めて送り先を記録する</summary>
    /// <returns>次のターンへ進めるか（送ったターンは成功したか、送らないターンはエンジンが送れると答えたか）</returns>
    private async Task<bool> RunTurnAsync(
        IErChatEngine engine,
        List<ConnectionProbeTurn> turns,
        CancellationToken cancellationToken
    )
    {
        var ready = engine.IsReady;
        var attachments = engine.AttachmentSupport;
        var destination = ReadDestination(engine);

        if (!_server.IsDestinationOf(destination))
        {
            turns.Add(new ConnectionProbeTurn(destination, ready, attachments, Sent: false));
            return ready;
        }

        var before = _server.Requests.Count;
        ErChatTurnResult? result = null;
        void OnCompleted(object? sender, ErChatTurnResult completed) => result = completed;
        engine.TurnCompleted += OnCompleted;

        try
        {
            await engine.SendAsync("prompt", cancellationToken);
        }
        finally
        {
            engine.TurnCompleted -= OnCompleted;
        }

        var requests = _server.Requests.Skip(before).ToList();
        requests.Should().ContainSingle("ツールの往復が無いので、1 ターンの要求は 1 回");
        turns.Add(new ConnectionProbeTurn(requests[0], ready, attachments, Sent: true));
        return result is { Success: true };
    }

    /// <summary>エンジンが次のターンで使うドライバの接続を読む（送らない）</summary>
    private static ConnectionDestination ReadDestination(IErChatEngine engine)
    {
        engine.Should().BeOfType<ChatTurnEngine>("本物の API キーのエンジンを観測する");
        var driver = ReadField(engine, "_driver");

        if (driver is ProviderRoutingTurnDriver routing)
        {
            driver = routing.CurrentDriver;
        }

        return ((Delegate)ReadField(driver, "_connectionProvider")).DynamicInvoke() switch
        {
            OpenAiChatConnection connection => new ConnectionDestination(
                connection.Provider,
                connection.Model,
                connection.ApiKey,
                connection.ResolveEndpoint()
            ),
            AnthropicChatConnection connection => new ConnectionDestination(
                AiProvider.Claude,
                connection.Model,
                connection.ApiKey,
                ConnectionDestination.AnthropicUrl
            ),
            var other => throw new XunitException($"知らない接続の型：{other?.GetType()}"),
        };
    }

    private static object ReadField(object target, string name) =>
        FieldOf(target.GetType(), name).GetValue(target)
        ?? throw new XunitException($"{target.GetType().Name} の {name} が null");

    private static FieldInfo FieldOf(Type type, string name) =>
        type.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)
        ?? throw new XunitException($"{type.Name} に {name} が無い（観測の口を直す）");

    private static TaskCompletionSource NewSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}

/// <summary>受け取った要求の送り先を記録する、ループバックの偽の OpenAI 互換サーバー</summary>
/// <remarks><see cref="RequiredKey"/> と違うキーの要求には 401 を返す（キーを取り違えた生成が最後まで進まない）。</remarks>
internal sealed class ConnectionProbeServer : IAsyncDisposable
{
    private const string CompletionsPath = "/chat/completions";
    private const string Bearer = "Bearer ";

    private readonly WebApplication _app;
    private readonly List<ConnectionDestination> _requests = [];
    private readonly Lock _gate = new();
    private volatile string _requiredKey;

    private ConnectionProbeServer(WebApplication app, string requiredKey)
    {
        _app = app;
        _requiredKey = requiredKey;
    }

    /// <summary>サーバーの基底 URL（末尾の区切りなし）</summary>
    public string BaseUrl => _app.Urls.Single().TrimEnd('/');

    /// <summary>受け付けるキー</summary>
    public string RequiredKey
    {
        get => _requiredKey;
        set => _requiredKey = value;
    }

    /// <summary>受け取った要求の送り先（受け取った順の写し）</summary>
    public IReadOnlyList<ConnectionDestination> Requests
    {
        get
        {
            lock (_gate)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>サーバーを起こす</summary>
    /// <param name="requiredKey">受け付けるキー</param>
    public static async Task<ConnectionProbeServer> StartAsync(string requiredKey)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        var server = new ConnectionProbeServer(app, requiredKey);
        app.Run(server.HandleAsync);
        await app.StartAsync();
        return server;
    }

    /// <summary>送ってよい送り先か（ローカル LLM で、接続先がこのサーバー）</summary>
    /// <param name="destination">送り先</param>
    public bool IsDestinationOf(ConnectionDestination destination) =>
        destination.Provider == AiProvider.LocalLlm
        && Uri.TryCreate(destination.Url, UriKind.Absolute, out var uri)
        && uri.IsLoopback
        && uri.GetLeftPart(UriPartial.Authority) == BaseUrl;

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private async Task HandleAsync(HttpContext context)
    {
        using var reader = new StreamReader(context.Request.Body, Encoding.UTF8);
        using var body = JsonDocument.Parse(await reader.ReadToEndAsync(context.RequestAborted));
        var path = context.Request.Path.Value ?? string.Empty;
        var authorization = context.Request.Headers.Authorization.ToString();
        var key = authorization.StartsWith(Bearer, StringComparison.Ordinal)
            ? authorization[Bearer.Length..]
            : authorization;

        lock (_gate)
        {
            _requests.Add(
                new ConnectionDestination(
                    AiProvider.LocalLlm,
                    body.RootElement.GetProperty("model").GetString() ?? string.Empty,
                    key,
                    BaseUrl
                        + (
                            path.EndsWith(CompletionsPath, StringComparison.Ordinal)
                                ? path[..^CompletionsPath.Length]
                                : path
                        )
                )
            );
        }

        if (key != RequiredKey)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(
                """{"error":{"message":"invalid key","type":"invalid_request_error","param":null,"code":"invalid_api_key"}}""",
                context.RequestAborted
            );
            return;
        }

        context.Response.ContentType = "text/event-stream";
        await context.Response.WriteAsync(
            ChatCompletionsSse.Render(FakeResponse.Text("done")),
            context.RequestAborted
        );
    }
}
