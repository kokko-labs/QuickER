using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>次の応答を呼び出し側へ返す直前に、決めた変更を 1 回だけするハンドラ（応答を待つ間の変更を作る。リモートの 2 つの実装先が通す）</summary>
/// <param name="inner">要求を送るハンドラ</param>
internal sealed class ParityWaitingHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    /// <summary>次の応答を返す直前にすること（した後は null に戻る）</summary>
    public Action? BeforeNextResponse { get; set; }

    /// <summary>このハンドラを通す <see cref="HttpClient"/>（ベースアドレスは末尾をスラッシュにする）を作る</summary>
    /// <param name="server">つなぐサーバー</param>
    public HttpClient CreateClient(InProcessRemoteServer server) =>
        new(this, disposeHandler: false)
        {
            BaseAddress = new Uri(server.BaseAddress(RemotePaths.DefaultPrefix).TrimEnd('/') + "/"),
        };

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        var response = await base.SendAsync(request, cancellationToken);

        // 応答の本文を読み終えてから変える（クライアントが応答を読む間に変えると、待つ間の変更にならない）
        await response.Content.LoadIntoBufferAsync(cancellationToken);
        var edit = BeforeNextResponse;
        BeforeNextResponse = null;
        edit?.Invoke();

        return response;
    }
}
