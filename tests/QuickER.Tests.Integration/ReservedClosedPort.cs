using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace QuickER.Tests.Integration;

/// <summary>bind だけして listen しない 127.0.0.1 のポート（持っている間、接続は断られ、Windows ではほかのソケットが同じポートに bind できない）</summary>
/// <remarks>
/// <para>
/// 閉じたポートへの接続を起こす行（DB のドライバの閉じたポートの行・リモートの転送の接続の拒否の行）は、行が終わるまでこの部品を持つ。
/// ポートを取ってすぐ手放す形では、Windows が閉じたポートへの接続を SYN の再送で約 2 秒待つ間に、ほかのテストやプロセスが同じポートで
/// listen を始めるとその接続を受け取ってしまう（2026-12-15 の実測：閉じたポートへの接続の 0.7 秒後に listen を始めたソケットが、1.0 秒で
/// 接続を受けた）。受けた相手がリセットすると、ODP.NET は接続を受けてすぐリセットする相手と同じ鎖
/// （<c>OracleException(50201) &lt;- NetworkException(50201) &lt;- IOException &lt;- SocketException</c>）を返し、閉じたポートの行の
/// 番号の見張りが赤になる。ほかのテストが次々にポートを取る Integration の全件の実行で、まれに起きる。
/// </para>
/// <para>
/// bind だけのソケットへの接続は、閉じたポートと同じく断られる（Windows は約 2 秒の再送の後、Linux はすぐ RST で）。
/// 押さえるソケットには <c>SO_REUSEADDR</c> を付けない。付けないソケットが bind しているポートには、<c>SO_REUSEADDR</c> を付けた
/// ソケットも bind できない（2026-12-15 の Windows の実測では <see cref="Socket.ExclusiveAddressUse"/> の有無に依らず AccessDenied）。
/// </para>
/// <para>
/// 押さえるのは Windows の約 2 秒の窓のため。Windows でない OS では、bind だけのソケットはほかの .NET の listener を断れない
/// （.NET は Unix の <see cref="Socket.Bind"/> の中で <c>SO_REUSEADDR</c> を立て、Linux は両方が <c>SO_REUSEADDR</c> を持ち、先のソケットが
/// listen していなければ同じポートの bind を許す）。Linux は押さえたポートへの接続をすぐ断るので、ほかの listener が取る窓が無く、
/// 押さえなくても行は揺れない。<c>SO_REUSEADDR</c> を付けない明示は Windows で効き、ほかの OS では害が無い。
/// </para>
/// <para>
/// この性質は <see cref="ReservedClosedPortTests"/> が固定する。
/// </para>
/// </remarks>
internal sealed class ReservedClosedPort : IAsyncDisposable
{
    private readonly Socket _socket;

    private ReservedClosedPort()
    {
        _socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

        // SO_REUSEADDR を付けると、SO_REUSEADDR を付けたほかのソケットが同じポートを取れる（Windows）
        _socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, false);

        _socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
    }

    /// <summary>押さえているポート（127.0.0.1）</summary>
    public int Port => ((IPEndPoint)_socket.LocalEndPoint!).Port;

    /// <summary>空いているポートを 1 つ押さえる</summary>
    public static ReservedClosedPort Reserve() => new();

    /// <summary>押さえを手放す（Windows でも、ほかのソケットが同じポートに bind できるようになる）</summary>
    public ValueTask DisposeAsync()
    {
        _socket.Dispose();
        return ValueTask.CompletedTask;
    }
}
