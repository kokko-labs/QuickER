using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace QuickER.Tests.Integration;

/// <summary>要求を読み終えた後の偽のサーバーのふるまい</summary>
public enum MisbehavingResponse
{
    /// <summary>何も答えず、接続を開いたままにする（クライアントの時間切れか取り消しまで待たせる）</summary>
    Silent,

    /// <summary>何も答えずに、普通に接続を閉じる（FIN）</summary>
    Fin,

    /// <summary>何も答えずに、接続をリセットする（RST）</summary>
    Reset,

    /// <summary>200 のヘッダーと本文の最初の 1 バイトだけを送り、接続をリセットする</summary>
    ResetMidBody,

    /// <summary>HTTP でない行を返して接続を閉じる</summary>
    NotHttp,

    /// <summary>TLS の ClientHello に、TLS でないバイトを返して接続を閉じる（要求は読まない）</summary>
    TlsGarbage,

    /// <summary>接続を受けたら何も読まず何も答えず、開いたままにする（DB のドライバの接続の時間切れまで待たせる）</summary>
    HoldOnAccept,

    /// <summary>接続を受けたら何も読まずにリセットする（DB のドライバの最初の読み書きが RST を受け取る）</summary>
    ResetOnAccept,
}

/// <summary>
/// 要求を読み終えた後（TLS の行では最初のバイトを受け取った後・DB のドライバの行では接続を受けた後）に決まったふるまいをする、生のソケットの偽のサーバー（127.0.0.1 の空きポート）
/// </summary>
/// <remarks>
/// <para>
/// Kestrel では作れない転送の失敗（送った後の FIN・RST、本文の途中の RST、HTTP でない応答、TLS でない応答、答えない相手）を、
/// 決まった順で起こす。どの失敗も「要求を受け取った」という出来事の後に起こすので、混んだ機械で遅れても答えは変わらない。
/// </para>
/// <para>
/// 要求は、ヘッダーの終わりまで読み、<c>Expect: 100-continue</c> なら 100 を返し、<c>Content-Length</c> の分の本文を読み終えてから
/// ふるまう（送った後の失敗）。受け取った要求の数は <see cref="RequestsReceived"/> で読める。
/// </para>
/// </remarks>
internal sealed class MisbehavingHttpServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly MisbehavingResponse _response;
    private readonly CancellationTokenSource _stop = new();
    private readonly List<Socket> _held = [];
    private readonly Task _accepting;
    private int _requestsReceived;

    private MisbehavingHttpServer(MisbehavingResponse response)
    {
        _response = response;
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        _accepting = AcceptLoopAsync();
    }

    /// <summary>ベースアドレス（例 <c>http://127.0.0.1:52341</c>。TLS の行は <c>https</c>）</summary>
    public string BaseUrl =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{(_response == MisbehavingResponse.TlsGarbage ? "https" : "http")}://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}"
        );

    /// <summary>待ち受けのポート（127.0.0.1）</summary>
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>要求を読み終えた数（TLS の行では最初のバイトを受け取った接続の数）</summary>
    public int RequestsReceived => Volatile.Read(ref _requestsReceived);

    /// <summary>ふるまいを決めて待ち受けを始める</summary>
    /// <param name="response">要求を読み終えた後のふるまい</param>
    public static MisbehavingHttpServer Start(MisbehavingResponse response) => new(response);

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            Socket socket;

            try
            {
                socket = await _listener.AcceptSocketAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
                return;
            }

            _ = HandleAsync(socket);
        }
    }

    private async Task HandleAsync(Socket socket)
    {
        try
        {
            // DB のドライバの行：プロトコルを読まず、接続を受けたという出来事だけでふるまう（MySQL はサーバーが先に話すので、読むと止まる）
            if (_response == MisbehavingResponse.HoldOnAccept)
            {
                lock (_held)
                {
                    _held.Add(socket);
                }

                return;
            }

            if (_response == MisbehavingResponse.ResetOnAccept)
            {
                Reset(socket);
                return;
            }

            if (_response == MisbehavingResponse.TlsGarbage)
            {
                var hello = new byte[1];
                await socket
                    .ReceiveAsync(hello, SocketFlags.None, _stop.Token)
                    .ConfigureAwait(false);
                Interlocked.Increment(ref _requestsReceived);
                await socket
                    .SendAsync(
                        Encoding.ASCII.GetBytes("this is not TLS\r\n\r\n"),
                        SocketFlags.None,
                        _stop.Token
                    )
                    .ConfigureAwait(false);
                socket.Shutdown(SocketShutdown.Both);
                socket.Close();
                return;
            }

            await ReadRequestAsync(socket).ConfigureAwait(false);
            Interlocked.Increment(ref _requestsReceived);

            switch (_response)
            {
                case MisbehavingResponse.Silent:
                    // 接続は破棄まで持ち続ける（閉じるとクライアントが FIN を受け取って時間切れでなくなる）
                    lock (_held)
                    {
                        _held.Add(socket);
                    }

                    return;

                case MisbehavingResponse.Fin:
                    socket.Shutdown(SocketShutdown.Both);
                    socket.Close();
                    return;

                case MisbehavingResponse.Reset:
                    Reset(socket);
                    return;

                case MisbehavingResponse.ResetMidBody:
                    await SendAsciiAsync(
                            socket,
                            "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 1000\r\n\r\n["
                        )
                        .ConfigureAwait(false);
                    Reset(socket);
                    return;

                case MisbehavingResponse.NotHttp:
                    await SendAsciiAsync(socket, "SSH-2.0-not-http\r\n\r\n").ConfigureAwait(false);
                    socket.Shutdown(SocketShutdown.Both);
                    socket.Close();
                    return;

                default:
                    throw new InvalidOperationException($"知らないふるまい: {_response}");
            }
        }
        catch (Exception) when (_stop.IsCancellationRequested)
        {
            socket.Dispose();
        }
        catch (SocketException)
        {
            // クライアントが先に諦めて切った（時間切れ・取り消しの行）。ふるまいは要求を読み終えた後なので答えに関わらない
            socket.Dispose();
        }
    }

    /// <summary>ヘッダーの終わりまでと、<c>Content-Length</c> の分の本文を読む（<c>Expect: 100-continue</c> なら先に 100 を返す）</summary>
    private async Task ReadRequestAsync(Socket socket)
    {
        var buffer = new byte[64 * 1024];
        var received = new List<byte>();
        int headerEnd;

        while ((headerEnd = IndexOfHeaderEnd(received)) < 0)
        {
            var read = await socket
                .ReceiveAsync(buffer, SocketFlags.None, _stop.Token)
                .ConfigureAwait(false);

            if (read == 0)
            {
                throw new SocketException((int)SocketError.ConnectionReset);
            }

            received.AddRange(buffer.AsSpan(0, read));
        }

        var head = Encoding.ASCII.GetString(received.GetRange(0, headerEnd).ToArray());
        var contentLength = 0L;
        var expectContinue = false;

        foreach (var line in head.Split("\r\n"))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);

            if (colon < 0)
            {
                continue;
            }

            var name = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();

            if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
            {
                contentLength = long.Parse(value, CultureInfo.InvariantCulture);
            }
            else if (
                name.Equals("Expect", StringComparison.OrdinalIgnoreCase)
                && value.Equals("100-continue", StringComparison.OrdinalIgnoreCase)
            )
            {
                expectContinue = true;
            }
        }

        if (expectContinue)
        {
            await SendAsciiAsync(socket, "HTTP/1.1 100 Continue\r\n\r\n").ConfigureAwait(false);
        }

        var bodyReceived = received.Count - (headerEnd + 4);

        while (bodyReceived < contentLength)
        {
            var read = await socket
                .ReceiveAsync(buffer, SocketFlags.None, _stop.Token)
                .ConfigureAwait(false);

            if (read == 0)
            {
                throw new SocketException((int)SocketError.ConnectionReset);
            }

            bodyReceived += read;
        }
    }

    private static int IndexOfHeaderEnd(List<byte> received)
    {
        for (var i = 0; i + 3 < received.Count; i++)
        {
            if (
                received[i] == '\r'
                && received[i + 1] == '\n'
                && received[i + 2] == '\r'
                && received[i + 3] == '\n'
            )
            {
                return i;
            }
        }

        return -1;
    }

    private Task SendAsciiAsync(Socket socket, string text) =>
        socket.SendAsync(Encoding.ASCII.GetBytes(text), SocketFlags.None, _stop.Token).AsTask();

    private static void Reset(Socket socket)
    {
        socket.LingerState = new LingerOption(true, 0);
        socket.Close();
    }

    /// <summary>待ち受けを止め、持ち続けた接続を閉じる</summary>
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        _listener.Stop();

        try
        {
            await _accepting.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // 待ち受けの取り消しは止めた結果そのもの
        }

        lock (_held)
        {
            foreach (var socket in _held)
            {
                socket.Dispose();
            }
        }

        _stop.Dispose();
    }
}
