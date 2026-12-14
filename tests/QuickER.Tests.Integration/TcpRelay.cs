using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace QuickER.Tests.Integration;

/// <summary>
/// DB のドライバと DB のサーバーの間に挟む TCP の中継（127.0.0.1 の空きポート）。両側の接続をリセット（RST）して、送った後の失敗を起こす
/// </summary>
/// <remarks>
/// <para>
/// 接続を受けた直後に上流へつなぎ、両方向を別々のタスクで流す。MySQL のプロトコルはサーバーが先に話す（挨拶の塊）ので、
/// クライアントのデータを待ってから上流へつなぐ作りだと、両側が相手を待ち合って止まる。
/// </para>
/// <para>
/// リセットは、両側の <see cref="Socket"/> に <c>LingerState(true, 0)</c> を置いて閉じる（送り残しを捨てて RST を送る）。
/// <see cref="ResetAll"/> はその時点で開いている接続を全部リセットする。<c>resetAfterClientChunk</c> を渡すと、クライアントから
/// サーバーへの塊を 1 つ送るたびにそれを判定し、真ならその塊を送った直後にその接続をリセットする（COMMIT の応答の前の切断）。
/// </para>
/// </remarks>
internal sealed class TcpRelay : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly IPEndPoint _upstream;
    private readonly Func<ReadOnlyMemory<byte>, bool>? _resetAfterClientChunk;
    private readonly CancellationTokenSource _stop = new();
    private readonly List<RelayedConnection> _connections = [];
    private readonly Task _accepting;
    private int _matchedChunks;

    private TcpRelay(IPEndPoint upstream, Func<ReadOnlyMemory<byte>, bool>? resetAfterClientChunk)
    {
        _upstream = upstream;
        _resetAfterClientChunk = resetAfterClientChunk;
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        _accepting = AcceptLoopAsync();
    }

    /// <summary>待ち受けのポート（127.0.0.1）</summary>
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>判定が真になってリセットした塊の数（<c>resetAfterClientChunk</c> を渡したとき）</summary>
    public int MatchedChunks => Volatile.Read(ref _matchedChunks);

    /// <summary>中継を始める（上流の名前は IPv4 を先に選んで解決する）</summary>
    /// <param name="upstreamHost">上流のホスト</param>
    /// <param name="upstreamPort">上流のポート</param>
    /// <param name="resetAfterClientChunk">クライアントからサーバーへの塊の判定（真ならその塊を送った直後にリセットする。null は判定しない）</param>
    /// <param name="ct">取り消し</param>
    public static async Task<TcpRelay> StartAsync(
        string upstreamHost,
        int upstreamPort,
        Func<ReadOnlyMemory<byte>, bool>? resetAfterClientChunk,
        CancellationToken ct
    )
    {
        var addresses = await Dns.GetHostAddressesAsync(upstreamHost, ct).ConfigureAwait(false);
        var address = addresses
            .OrderBy(candidate => candidate.AddressFamily == AddressFamily.InterNetwork ? 0 : 1)
            .First();
        return new TcpRelay(new IPEndPoint(address, upstreamPort), resetAfterClientChunk);
    }

    /// <summary>開いている接続を全部リセットし、このときリセットした接続の数を返す（前にリセットした接続は数えない）</summary>
    public int ResetAll()
    {
        RelayedConnection[] connections;

        lock (_connections)
        {
            connections = [.. _connections];
        }

        var reset = 0;

        foreach (var connection in connections)
        {
            if (connection.Reset())
            {
                reset++;
            }
        }

        return reset;
    }

    /// <summary>待ち受けを止め、開いている接続を全部リセットする</summary>
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        _listener.Stop();
        ResetAll();

        try
        {
            await _accepting.ConfigureAwait(false);
        }
        catch (Exception)
        {
            // 待ち受けの終わりの例外（止めた listener の Accept）は捨てる
        }

        _stop.Dispose();
    }

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            Socket client;

            try
            {
                client = await _listener.AcceptSocketAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
                return;
            }
            catch (SocketException)
            {
                return;
            }

            _ = RelayAsync(client);
        }
    }

    /// <summary>受けた接続を上流へつなぎ、両方向を別々に流す</summary>
    private async Task RelayAsync(Socket client)
    {
        var server = new Socket(_upstream.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
        {
            NoDelay = true,
        };
        client.NoDelay = true;
        var connection = new RelayedConnection(client, server);

        lock (_connections)
        {
            _connections.Add(connection);
        }

        try
        {
            await server.ConnectAsync(_upstream, _stop.Token).ConfigureAwait(false);
            await Task.WhenAll(
                    PumpAsync(connection, client, server, _resetAfterClientChunk),
                    PumpAsync(connection, server, client, null)
                )
                .ConfigureAwait(false);
        }
        catch (Exception)
        {
            // 上流へつなげない・流す途中の失敗は、両側をリセットしてドライバへ伝える
        }
        finally
        {
            connection.Reset();

            lock (_connections)
            {
                _connections.Remove(connection);
            }
        }
    }

    /// <summary>一方向を流す（相手が閉じたら、送る側を閉じて終わる）</summary>
    private async Task PumpAsync(
        RelayedConnection connection,
        Socket from,
        Socket to,
        Func<ReadOnlyMemory<byte>, bool>? resetAfterChunk
    )
    {
        var buffer = new byte[64 * 1024];

        while (true)
        {
            var read = await from.ReceiveAsync(buffer, SocketFlags.None, _stop.Token)
                .ConfigureAwait(false);

            if (read == 0)
            {
                to.Shutdown(SocketShutdown.Send);
                return;
            }

            var chunk = buffer.AsMemory(0, read);
            var sent = 0;

            while (sent < read)
            {
                sent += await to.SendAsync(chunk[sent..], SocketFlags.None, _stop.Token)
                    .ConfigureAwait(false);
            }

            if (resetAfterChunk is not null && resetAfterChunk(chunk))
            {
                Interlocked.Increment(ref _matchedChunks);
                connection.Reset();
                return;
            }
        }
    }

    /// <summary>中継している 1 つの接続（クライアントの側と上流の側）</summary>
    private sealed class RelayedConnection(Socket client, Socket server)
    {
        private int _reset;

        /// <summary>両側をリセットし、この呼び出しでリセットしたか（2 回目以降は何もせずに偽）</summary>
        public bool Reset()
        {
            if (Interlocked.Exchange(ref _reset, 1) == 1)
            {
                return false;
            }

            ResetSocket(client);
            ResetSocket(server);
            return true;
        }

        private static void ResetSocket(Socket socket)
        {
            try
            {
                socket.LingerState = new LingerOption(true, 0);
            }
            catch (Exception)
            {
                // 閉じた後・つながる前のソケットは LingerState を受けない。閉じるだけにする
            }

            socket.Close();
        }
    }
}

/// <summary>中継がクライアントからサーバーへの塊に COMMIT を見分ける判定</summary>
internal static class RelayCommitMatchers
{
    /// <summary>TDS のパケットの種類（トランザクションの要求）</summary>
    private const byte TdsTransactionManagerRequest = 0x0E;

    /// <summary>TDS のトランザクションの要求の種類（COMMIT）</summary>
    private const ushort TdsCommitTransaction = 7;

    /// <summary>SQL Server（TDS）：塊の中に、トランザクションの要求（パケットの種類 0x0E）で要求の種類が COMMIT（7）のパケットがあるか</summary>
    /// <remarks>
    /// パケットは 8 バイトのヘッダー（種類・状態・長さ〔ビッグエンディアン〕…）に続いて、ALL_HEADERS（先頭 4 バイトが全体の長さ・
    /// リトルエンディアン）と要求の種類（2 バイト・リトルエンディアン）を持つ。BEGIN（5）と ROLLBACK（8）も同じパケットの種類なので、
    /// 要求の種類まで読む。暗号化しない接続（<c>Encrypt=Optional</c>）でだけ読める。
    /// </remarks>
    public static bool TdsCommit(ReadOnlyMemory<byte> chunk)
    {
        var span = chunk.Span;
        var offset = 0;

        while (offset + 8 <= span.Length)
        {
            var length = (span[offset + 2] << 8) | span[offset + 3];

            if (length < 8)
            {
                return false;
            }

            if (span[offset] == TdsTransactionManagerRequest && offset + 12 <= span.Length)
            {
                var headers =
                    span[offset + 8]
                    | (span[offset + 9] << 8)
                    | (span[offset + 10] << 16)
                    | (span[offset + 11] << 24);
                var typeAt = offset + 8 + headers;

                if (
                    headers >= 4
                    && typeAt + 2 <= span.Length
                    && (span[typeAt] | (span[typeAt + 1] << 8)) == TdsCommitTransaction
                )
                {
                    return true;
                }
            }

            offset += length;
        }

        return false;
    }

    /// <summary>PostgreSQL・MySQL：塊の中に、前後に英字の無い ASCII の <c>COMMIT</c> があるか（<c>READ COMMITTED</c>・<c>AUTOCOMMIT</c> は数えない）</summary>
    public static bool CommitText(ReadOnlyMemory<byte> chunk)
    {
        var span = chunk.Span;
        ReadOnlySpan<byte> commit = "COMMIT"u8;
        var start = 0;

        while (start < span.Length)
        {
            var found = span[start..].IndexOf(commit);

            if (found < 0)
            {
                return false;
            }

            var at = start + found;
            var end = at + commit.Length;
            var letterBefore = at > 0 && char.IsAsciiLetter((char)span[at - 1]);
            var letterAfter = end < span.Length && char.IsAsciiLetter((char)span[end]);

            if (!letterBefore && !letterAfter)
            {
                return true;
            }

            start = end;
        }

        return false;
    }
}
