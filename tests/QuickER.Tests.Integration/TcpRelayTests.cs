using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Xunit;

namespace QuickER.Tests.Integration;

/// <summary>
/// <see cref="TcpRelay"/> の COMMIT の塊の切断が、応答をクライアントへ届けずに COMMIT を上流へ届けることを検証するテストクラス
/// </summary>
/// <remarks>
/// <para>
/// 上流はテストの中の偽のサーバー（127.0.0.1 の <see cref="TcpListener"/>）で、<c>BEGIN</c> には <c>OK-BEGIN</c> を返し、
/// <c>COMMIT</c> を含む塊には受け取った印を立ててからすぐ <c>OK-COMMIT</c> を返す。C1 の行（<c>*-reset-on-commit-save</c>）は、
/// ドライバが COMMIT の応答を受け取らずに切断されることを前提に「失敗・行 1」を期待するので、応答が 1 バイトでも届くと
/// 成功で終わって赤になる。
/// </para>
/// <para>
/// 中継の口 <c>afterMatchedChunkSent</c> に、クライアントの読み取りが終わるまで待つ関数を渡し、判定に当たる塊を送った後・
/// 上流の側を閉じる前の隙間を開いたままにする。時間では待たない。クライアントの側を塊を送った後に閉じる順序に戻すと、
/// この隙間に <c>OK-COMMIT</c> がクライアントへ届いてから口が返るので、このテストが必ず赤になる。30 秒の上限は止まらない
/// ためのもので、時間の長さは表明しない（上流が上限までに COMMIT を受け取らなければ、届かないとみなして赤にする）。
/// </para>
/// <para>
/// 新しい順序ではクライアントの側を送る前に閉じるので、クライアントの読み取りの終わりは上流の受け取りより先になりうる。
/// 上流の受け取りは印を待って確かめ、当たった数は中継がクライアントの側を閉じる前に数えるので読み取りの終わりの後に読む。
/// </para>
/// </remarks>
[Trait("Category", "Integration")]
public sealed class TcpRelayTests
{
    /// <summary>止まらないための上限（表明には使わない）</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private static readonly byte[] BeginReply = "OK-BEGIN"u8.ToArray();
    private static readonly byte[] CommitReply = "OK-COMMIT"u8.ToArray();

    /// <summary>COMMIT の塊の応答はクライアントへ届かず、COMMIT は上流へ届き、判定は 1 回だけ当たる（判定に当たらない塊は両方向に流れる）</summary>
    [Fact]
    public async Task CommitReply_NeverReachesClient()
    {
        var ct = TestContext.Current.CancellationToken;
        var upstream = new TcpListener(IPAddress.Loopback, 0);
        upstream.Start();
        var commitReceived = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var clientReadEnded = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var serving = ServeAsync(upstream, commitReceived, ct);

        try
        {
            await using var relay = await TcpRelay.StartAsync(
                "127.0.0.1",
                ((IPEndPoint)upstream.LocalEndpoint).Port,
                RelayCommitMatchers.CommitText,
                ct,
                afterMatchedChunkSent: async () =>
                {
                    // クライアントの読み取りが終わる（応答を受け取るか切断される）までと、上流が COMMIT を受け取るまで、上流の側を閉じない
                    await clientReadEnded.Task.WaitAsync(Limit, ct);
                    await commitReceived.Task.WaitAsync(Limit, ct);
                }
            );
            using var client = new Socket(
                AddressFamily.InterNetwork,
                SocketType.Stream,
                ProtocolType.Tcp
            )
            {
                NoDelay = true,
            };
            await client.ConnectAsync(new IPEndPoint(IPAddress.Loopback, relay.Port), ct);

            // 対照：判定に当たらない塊は上流へ届き、上流の応答もクライアントへ届く（下の「届かない」が空振りでない）
            await client.SendAsync("BEGIN"u8.ToArray(), SocketFlags.None, ct);
            var beginReply = await ReceiveExactlyAsync(client, BeginReply.Length, ct)
                .WaitAsync(Limit, ct);
            beginReply.Should().Equal(BeginReply, "判定に当たらない塊の応答はクライアントへ届く");

            var reading = ReadUntilEndAsync(client, clientReadEnded, ct);
            await client.SendAsync("COMMIT"u8.ToArray(), SocketFlags.None, ct);
            var received = await reading.WaitAsync(Limit, ct);

            Encoding
                .ASCII.GetString(received)
                .Should()
                .BeEmpty(
                    "COMMIT の塊の応答はクライアントへ 1 バイトも届かない（届くとドライバが COMMIT の成功を受け取る）"
                );
            // COMMIT は上流へ届く（C1 の行は COMMIT が DB に届いて行が残ることを期待する）。
            // クライアントの側は送る前に閉じるので、上流の受け取りは読み取りの終わりより後になりうる。上限までに届かなければ TimeoutException で赤
            await commitReceived.Task.WaitAsync(Limit, ct);
            relay.MatchedChunks.Should().Be(1, "判定は COMMIT の塊の 1 回だけ当たる");
        }
        finally
        {
            upstream.Stop();

            try
            {
                await serving.WaitAsync(Limit, CancellationToken.None);
            }
            catch (Exception)
            {
                // 偽のサーバーの終わりの例外（止めた listener・リセットされた接続）は捨てる
            }
        }
    }

    /// <summary>偽の上流：1 つの接続を受け、<c>COMMIT</c> を含む塊には印を立ててから <c>OK-COMMIT</c>、ほかの塊には <c>OK-BEGIN</c> を返す</summary>
    private static async Task ServeAsync(
        TcpListener listener,
        TaskCompletionSource commitReceived,
        CancellationToken ct
    )
    {
        using var server = await listener.AcceptSocketAsync(ct);
        var buffer = new byte[1024];

        while (true)
        {
            int read;

            try
            {
                read = await server.ReceiveAsync(buffer, SocketFlags.None, ct);
            }
            catch (SocketException)
            {
                return;
            }

            if (read == 0)
            {
                return;
            }

            var isCommit = RelayCommitMatchers.CommitText(buffer.AsMemory(0, read));

            if (isCommit)
            {
                commitReceived.TrySetResult();
            }

            try
            {
                await server.SendAsync(isCommit ? CommitReply : BeginReply, SocketFlags.None, ct);
            }
            catch (SocketException)
            {
                // 中継が上流の側を閉じた後の送りの失敗は捨てる
                return;
            }
        }
    }

    /// <summary>ちょうど <paramref name="length"/> バイトを読む（途中で閉じられたら読めた分を返す）</summary>
    private static async Task<byte[]> ReceiveExactlyAsync(
        Socket socket,
        int length,
        CancellationToken ct
    )
    {
        var buffer = new byte[length];
        var received = 0;

        while (received < length)
        {
            var read = await socket.ReceiveAsync(buffer.AsMemory(received), SocketFlags.None, ct);

            if (read == 0)
            {
                break;
            }

            received += read;
        }

        return buffer[..received];
    }

    /// <summary>最初に届いたバイトを読むか、切断（リセット・0 バイト）で終わるまで読み、終わったら <paramref name="ended"/> を立てる</summary>
    private static async Task<byte[]> ReadUntilEndAsync(
        Socket socket,
        TaskCompletionSource ended,
        CancellationToken ct
    )
    {
        var received = new List<byte>();

        try
        {
            var buffer = new byte[1024];
            var read = await socket.ReceiveAsync(buffer, SocketFlags.None, ct);
            received.AddRange(buffer.AsSpan(0, read));
        }
        catch (SocketException)
        {
            // 中継がクライアントの側をリセットした（応答を受け取らずに切断された）
        }
        finally
        {
            ended.TrySetResult();
        }

        return [.. received];
    }
}
