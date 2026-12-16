using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using AwesomeAssertions;
using Xunit;

namespace QuickER.Tests.Integration;

/// <summary>
/// <see cref="ReservedClosedPort"/> が、持っている間ほかの listener にポートを取らせる窓を残さず、接続を断らせることを検証するテストクラス
/// </summary>
/// <remarks>
/// <para>
/// 閉じたポートの行の揺れ（Windows で接続を待つ約 2 秒の間に、ほかの listener がポートを取る）はまれにしか起きないので、部品を
/// 「取ってすぐ手放す」形へ戻しても行は普段は緑のまま残る。Windows では、戻すと同じポートの listen が通ってこのテストが赤になる。
/// 押さえるソケットに <c>SO_REUSEADDR</c> を付けると、<c>SO_REUSEADDR</c> を付けた listener が同じポートを取って赤になる（Windows）。
/// </para>
/// <para>
/// Windows でない OS では、ほかの listen を断ることを表明しない。.NET は Unix の <see cref="Socket.Bind"/> の中で <c>SO_REUSEADDR</c> を
/// 立て、Linux は両方が <c>SO_REUSEADDR</c> を持ち、先のソケットが listen していなければ同じポートの bind を許すので、bind だけの
/// ソケットではほかの .NET の listener を断れない（2026-12-16 の Linux のコンテナの実測）。代わりに、押さえが要らない根拠を表明する：
/// 押さえたポートへの接続が待たずに断られる（実測で 0〜5 ms・上限は 1 秒）ので、ほかの listener が取る窓が無い。
/// </para>
/// <para>
/// 接続が断られることの表明は時間を見ない（Windows は約 2 秒の再送の後に断る）。30 秒の上限は止まらないためのもの。
/// </para>
/// </remarks>
[Trait("Category", "Integration")]
public sealed class ReservedClosedPortTests
{
    /// <summary>止まらないための上限（表明には使わない）</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>Windows でない OS で、押さえたポートへの接続が断られるまでの上限（窓が無いことの表明）</summary>
    private static readonly TimeSpan NoWindowLimit = TimeSpan.FromSeconds(1);

    [Fact(
        DisplayName = "[ReservedClosedPort] 押さえている間、ほかの listener がポートを取る窓が無い（Windows は listen を断り、ほかの OS は接続をすぐ断る）"
    )]
    public async Task Reserved_LeavesNoWindowForOtherListeners()
    {
        await using var reserved = ReservedClosedPort.Reserve();

        if (OperatingSystem.IsWindows())
        {
            StartListener(reserved.Port, reuseAddress: false)
                .Should()
                .BeFalse("押さえているポートには、ほかのソケットが bind できない");
            StartListener(reserved.Port, reuseAddress: true)
                .Should()
                .BeFalse("SO_REUSEADDR を付けたソケットにも取らせない");
            return;
        }

        var watch = Stopwatch.StartNew();
        var thrown = await ConnectAsync(reserved.Port);
        watch.Stop();

        thrown
            .Should()
            .BeOfType<SocketException>()
            .Which.SocketErrorCode.Should()
            .Be(SocketError.ConnectionRefused);
        watch
            .Elapsed.Should()
            .BeLessThan(
                NoWindowLimit,
                "Windows でない OS は閉じたポートを待たずに断るので、ほかの listener が取る窓が無い"
            );
    }

    [Fact(DisplayName = "[ReservedClosedPort] 押さえている間、そのポートへの接続は断られる")]
    public async Task Reserved_RefusesConnections()
    {
        await using var reserved = ReservedClosedPort.Reserve();

        var thrown = await ConnectAsync(reserved.Port);

        thrown
            .Should()
            .BeOfType<SocketException>()
            .Which.SocketErrorCode.Should()
            .Be(SocketError.ConnectionRefused);
    }

    [Fact(DisplayName = "[ReservedClosedPort] 手放すと、同じポートに listen できる")]
    public async Task Disposed_ReleasesPort()
    {
        var reserved = ReservedClosedPort.Reserve();
        var port = reserved.Port;
        await reserved.DisposeAsync();

        StartListener(port, reuseAddress: false).Should().BeTrue("手放したポートは bind できる");
    }

    /// <summary>127.0.0.1 のポートへ接続し、投げた例外を返す（接続できたら null）</summary>
    private static async Task<Exception?> ConnectAsync(int port)
    {
        using var client = new TcpClient();

        return await Record.ExceptionAsync(() =>
            client
                .ConnectAsync(IPAddress.Loopback, port, TestContext.Current.CancellationToken)
                .AsTask()
                .WaitAsync(Limit, TestContext.Current.CancellationToken)
        );
    }

    /// <summary>同じポートで listen を始められたか（始められたらすぐ止める）</summary>
    private static bool StartListener(int port, bool reuseAddress)
    {
        var listener = new TcpListener(IPAddress.Loopback, port);

        if (reuseAddress)
        {
            listener.Server.SetSocketOption(
                SocketOptionLevel.Socket,
                SocketOptionName.ReuseAddress,
                true
            );
        }

        try
        {
            listener.Start();
            listener.Stop();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
