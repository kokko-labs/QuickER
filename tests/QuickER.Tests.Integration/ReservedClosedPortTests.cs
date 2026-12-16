using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using AwesomeAssertions;
using Xunit;

namespace QuickER.Tests.Integration;

/// <summary>
/// <see cref="ReservedClosedPort"/> が、持っている間ポートをほかのソケットに取らせず、接続を断らせることを検証するテストクラス
/// </summary>
/// <remarks>
/// <para>
/// 閉じたポートの行の揺れ（接続を待つ間にほかの listener がポートを取る）はまれにしか起きないので、部品を「取ってすぐ手放す」形へ
/// 戻しても行は普段は緑のまま残る。戻すと、同じポートの listen が通ってこのテストが赤になる。押さえるソケットに
/// <c>SO_REUSEADDR</c> を付けると、<c>SO_REUSEADDR</c> を付けた listener が同じポートを取って赤になる。
/// </para>
/// <para>
/// 時間の長さは表明しない（Windows は約 2 秒の再送の後に断り、Linux はすぐ断る）。30 秒の上限は止まらないためのもの。
/// </para>
/// </remarks>
[Trait("Category", "Integration")]
public sealed class ReservedClosedPortTests
{
    /// <summary>止まらないための上限（表明には使わない）</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    [Fact(
        DisplayName = "[ReservedClosedPort] 押さえている間、同じポートの listen は断られる（SO_REUSEADDR を付けても）"
    )]
    public async Task Reserved_RefusesOtherListeners()
    {
        await using var reserved = ReservedClosedPort.Reserve();

        StartListener(reserved.Port, reuseAddress: false)
            .Should()
            .BeFalse("押さえているポートには、ほかのソケットが bind できない");
        StartListener(reserved.Port, reuseAddress: true)
            .Should()
            .BeFalse("SO_REUSEADDR を付けたソケットにも取らせない");
    }

    [Fact(DisplayName = "[ReservedClosedPort] 押さえている間、そのポートへの接続は断られる")]
    public async Task Reserved_RefusesConnections()
    {
        await using var reserved = ReservedClosedPort.Reserve();
        using var client = new TcpClient();

        var thrown = await Record.ExceptionAsync(() =>
            client
                .ConnectAsync(
                    IPAddress.Loopback,
                    reserved.Port,
                    TestContext.Current.CancellationToken
                )
                .AsTask()
                .WaitAsync(Limit, TestContext.Current.CancellationToken)
        );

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
