using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Sockets;
using QuickER.Tests.GeneratedBinaryFixture;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>失敗の起こし方（リモートの転送の段）</summary>
public enum ConnectivityTrigger
{
    /// <summary>名前解決できない（<c>*.invalid</c>）</summary>
    NameNotResolved,

    /// <summary>接続を拒まれる（閉じた 127.0.0.1 のポート）</summary>
    ConnectionRefused,

    /// <summary>接続の段の時間切れ（<c>ConnectCallback</c> が待ち続け、<c>ConnectTimeout</c> 1 秒）</summary>
    ConnectTimeout,

    /// <summary>TLS の失敗（ClientHello に TLS でないバイトが返る）</summary>
    TlsFailure,

    /// <summary>送った後に答えない相手と <c>HttpClient.Timeout</c> 1 秒</summary>
    SilentTimeout,

    /// <summary>送った後に答えない相手と、呼び出し元の取り消し（0.5 秒）</summary>
    SilentCallerCancel,

    /// <summary>送った後に FIN</summary>
    Fin,

    /// <summary>送った後に RST</summary>
    Reset,

    /// <summary>200 のヘッダーの後、本文の途中で RST</summary>
    ResetMidBody,

    /// <summary>HTTP でない応答</summary>
    NotHttp,

    /// <summary>ゲートウェイの 502</summary>
    Status502,

    /// <summary>ゲートウェイの 503</summary>
    Status503,

    /// <summary>ゲートウェイの 504</summary>
    Status504,

    /// <summary>200 と HTML の本文（生成のエンドポイントの答えでない成功）</summary>
    SuccessHtml,

    /// <summary>400（RemoteError の無い本文）</summary>
    Status400,

    /// <summary>404（RemoteError の無い本文）</summary>
    Status404,

    /// <summary>409 と RemoteError の SaveConflict</summary>
    Status409,

    /// <summary>500（RemoteError の無い本文）</summary>
    Status500,
}

/// <summary>失敗がどの段で起きたか（仕様の分類）</summary>
public enum ConnectivityStage
{
    /// <summary>何も送っていない</summary>
    NotSent,

    /// <summary>送ったかもしれず、答えが届かない</summary>
    NoAnswer,

    /// <summary>サーバーが答えた</summary>
    Answered,

    /// <summary>呼び出し元の取り消し</summary>
    CallerCancel,
}

/// <summary>リモートの Repository の操作</summary>
public enum ConnectivityOperation
{
    /// <summary>読み取り（<c>GetAllAsync</c>）</summary>
    GetAll,

    /// <summary><c>InsertAsync</c></summary>
    Insert,

    /// <summary><c>UpdateAsync</c></summary>
    Update,

    /// <summary><c>DeleteAsync</c></summary>
    Delete,

    /// <summary>1 つの根の <c>SaveAsync</c></summary>
    Save,

    /// <summary>複数の根の <c>SaveAsync</c></summary>
    SaveMany,

    /// <summary>無制限バイナリ列の書き込み（PUT）</summary>
    UploadBinary,

    /// <summary>無制限バイナリ列を NULL にする（DELETE）</summary>
    DeleteBinary,
}

/// <summary>呼び出し側が受け取る失敗の期待</summary>
/// <param name="Unreachable">呼び出し側が受け取った例外に <c>RemoteConnectivity.IsUnreachable</c> が答える値</param>
/// <param name="Wrapped"><c>WriteOutcomeUnknownException</c> で包まれるか</param>
/// <param name="RawType">元の失敗の型（包まれるときは内側の例外の型。null は型を見ない）</param>
/// <param name="RequestError">元の失敗が <see cref="HttpRequestException"/> のときの <see cref="HttpRequestException.HttpRequestError"/>（null は見ない）</param>
/// <param name="StatusCode">元の失敗が <c>RemoteRepositoryException</c> のときの状態の番号（null は見ない）</param>
public sealed record ConnectivityExpectation(
    bool Unreachable,
    bool Wrapped,
    Type? RawType,
    HttpRequestError? RequestError,
    int? StatusCode
)
{
    /// <summary>分類の関数が返す段（合成の行だけが持つ。転送の行は null）</summary>
    public ConnectivityStage? Stage { get; init; }
}

/// <summary>判定の行の入力（転送で起こす行か、例外を組み立てて判定だけを見る行のどちらか）</summary>
/// <param name="Trigger">起こし方（合成の行は null）</param>
/// <param name="Operation">操作（合成の行は null）</param>
/// <param name="Compose">判定に渡す例外を組み立てる関数（転送の行は null）</param>
/// <param name="Expected">期待</param>
public sealed record ConnectivityFailureCase(
    ConnectivityTrigger? Trigger,
    ConnectivityOperation? Operation,
    Func<Exception>? Compose,
    ConnectivityExpectation Expected
)
{
    /// <summary>変更系の操作か（読み取り以外）</summary>
    public bool Mutating => Operation is not null and not ConnectivityOperation.GetAll;
}

/// <summary>
/// サーバーに届かない判定（<c>RemoteConnectivity.IsUnreachable</c>）と、リモートの変更系の操作の結果不明の包み
/// （<c>WriteOutcomeUnknownException</c>）の行の表
/// </summary>
/// <remarks>
/// <para>
/// 転送の行は起こし方 × 操作の全組（読み取り 1 つと変更系 7 つ）。期待は起こし方の段（<see cref="Stages"/>）から決まる：何も送って
/// いない失敗は、どの操作でも真で包まない。送った後に答えが届かない失敗は、読み取りでは真で包まず、変更系では包んで偽を返す
/// （サーバーがコミットしたかもしれず、書き直すと二重になる）。サーバーが答えた失敗と呼び出し元の取り消しは偽で包まない。
/// </para>
/// <para>
/// 時間に頼る行（接続の段の時間切れ・答えない相手）は、相手が決して答えないので、混んだ機械で遅れても終わるのが遅くなるだけで
/// 答えは変わらない。どの行もテストの側で 30 秒の上限を持ち、上限を超えたら赤（偽の赤）になる。OS の接続の時間切れと、
/// 到達できない番地に頼る行は作らない。
/// </para>
/// <para>
/// 合成の行は <see cref="AggregateException"/> の組み合わせと、包んだ型を内側に持つ集約の判定だけを見る（転送を起こさない）。
/// </para>
/// </remarks>
public static class ConnectivityFailureRows
{
    /// <summary>新機能の行の札</summary>
    private static readonly RowTag NewFeatureTag = RowTag.Reason(
        RowTagKind.NewFeature,
        "サーバーに届かない判定 RemoteConnectivity.IsUnreachable と、リモートの変更系の操作の結果不明の包み WriteOutcomeUnknownException を足した区切り remote-unreachable-outcome の、起こし方 × 操作ごとの答えの行"
    );

    /// <summary>起こし方の段（仕様の分類の表）</summary>
    public static IReadOnlyDictionary<ConnectivityTrigger, ConnectivityStage> Stages { get; } =
        new Dictionary<ConnectivityTrigger, ConnectivityStage>
        {
            [ConnectivityTrigger.NameNotResolved] = ConnectivityStage.NotSent,
            [ConnectivityTrigger.ConnectionRefused] = ConnectivityStage.NotSent,
            [ConnectivityTrigger.TlsFailure] = ConnectivityStage.NotSent,
            // 接続の段の時間切れは、HttpClient の取り消しから段を見分けられないので送った後と同じに扱う（書き直しを勧めない向きに倒す）
            [ConnectivityTrigger.ConnectTimeout] = ConnectivityStage.NoAnswer,
            [ConnectivityTrigger.SilentTimeout] = ConnectivityStage.NoAnswer,
            [ConnectivityTrigger.Fin] = ConnectivityStage.NoAnswer,
            [ConnectivityTrigger.Reset] = ConnectivityStage.NoAnswer,
            [ConnectivityTrigger.ResetMidBody] = ConnectivityStage.NoAnswer,
            [ConnectivityTrigger.NotHttp] = ConnectivityStage.NoAnswer,
            [ConnectivityTrigger.Status502] = ConnectivityStage.NoAnswer,
            [ConnectivityTrigger.Status503] = ConnectivityStage.NoAnswer,
            [ConnectivityTrigger.Status504] = ConnectivityStage.NoAnswer,
            [ConnectivityTrigger.SuccessHtml] = ConnectivityStage.NoAnswer,
            [ConnectivityTrigger.Status400] = ConnectivityStage.Answered,
            [ConnectivityTrigger.Status404] = ConnectivityStage.Answered,
            [ConnectivityTrigger.Status409] = ConnectivityStage.Answered,
            [ConnectivityTrigger.Status500] = ConnectivityStage.Answered,
            [ConnectivityTrigger.SilentCallerCancel] = ConnectivityStage.CallerCancel,
        };

    /// <summary>行の表</summary>
    public static ScenarioTable<ConnectivityFailureCase> Table { get; } =
        new("ConnectivityFailure", Rows());

    /// <summary>転送の行の Id</summary>
    public static TheoryData<string> TransportIds =>
        new(Table.Where(row => row.Input.Trigger is not null).Select(row => row.Id));

    /// <summary>合成の行の Id</summary>
    public static TheoryData<string> ComposedIds =>
        new(Table.Where(row => row.Input.Compose is not null).Select(row => row.Id));

    private static IEnumerable<ScenarioRow<ConnectivityFailureCase>> Rows()
    {
        foreach (var trigger in Enum.GetValues<ConnectivityTrigger>())
        {
            foreach (var operation in Enum.GetValues<ConnectivityOperation>())
            {
                var input = new ConnectivityFailureCase(
                    trigger,
                    operation,
                    null,
                    Expect(trigger, operation)
                );

                yield return new ScenarioRow<ConnectivityFailureCase>(
                    $"{Kebab(trigger.ToString())}-{Kebab(operation.ToString())}",
                    null,
                    $"{trigger} の失敗で {operation} が受け取る例外と判定（段 {Stages[trigger]}）",
                    input
                )
                {
                    Tag = NewFeatureTag,
                };
            }
        }

        foreach (var row in ComposedRows())
        {
            yield return row with
            {
                Tag = NewFeatureTag,
            };
        }
    }

    /// <summary>起こし方と操作から決まる期待</summary>
    private static ConnectivityExpectation Expect(
        ConnectivityTrigger trigger,
        ConnectivityOperation operation
    )
    {
        var stage = Stages[trigger];
        var mutating = operation != ConnectivityOperation.GetAll;
        var (rawType, requestError, statusCode) = RawFailure(trigger);

        return stage switch
        {
            ConnectivityStage.NotSent => new(true, false, rawType, requestError, statusCode),
            ConnectivityStage.NoAnswer => new(
                !mutating,
                mutating,
                rawType,
                requestError,
                statusCode
            ),
            _ => new(false, false, rawType, requestError, statusCode),
        };
    }

    /// <summary>元の失敗の型と、その細目（HttpRequestError か状態の番号）</summary>
    private static (Type? Type, HttpRequestError? RequestError, int? StatusCode) RawFailure(
        ConnectivityTrigger trigger
    ) =>
        trigger switch
        {
            ConnectivityTrigger.NameNotResolved => (
                typeof(HttpRequestException),
                HttpRequestError.NameResolutionError,
                null
            ),
            ConnectivityTrigger.ConnectionRefused => (
                typeof(HttpRequestException),
                HttpRequestError.ConnectionError,
                null
            ),
            ConnectivityTrigger.TlsFailure => (
                typeof(HttpRequestException),
                HttpRequestError.SecureConnectionError,
                null
            ),
            ConnectivityTrigger.ConnectTimeout
            or ConnectivityTrigger.SilentTimeout
            or ConnectivityTrigger.SilentCallerCancel => (
                typeof(TaskCanceledException),
                null,
                null
            ),
            // FIN と RST の HttpRequestError は .NET の読み方（ResponseEnded か、内側に網の例外を持つ Unknown か）に依るので見ない
            ConnectivityTrigger.Fin or ConnectivityTrigger.Reset => (
                typeof(HttpRequestException),
                null,
                null
            ),
            // 本文の途中の RST は、クライアントがヘッダーを読み終えた後か前かで、204 でない成功（RemoteRepositoryException の 200）か
            // 転送の失敗（HttpRequestException）になる。どちらも答えの届かない段なので、型は見ない
            ConnectivityTrigger.ResetMidBody => (null, null, null),
            ConnectivityTrigger.NotHttp => (
                typeof(HttpRequestException),
                HttpRequestError.InvalidResponse,
                null
            ),
            ConnectivityTrigger.Status502 => (typeof(RemoteRepositoryException), null, 502),
            ConnectivityTrigger.Status503 => (typeof(RemoteRepositoryException), null, 503),
            ConnectivityTrigger.Status504 => (typeof(RemoteRepositoryException), null, 504),
            ConnectivityTrigger.SuccessHtml => (typeof(RemoteRepositoryException), null, 200),
            ConnectivityTrigger.Status400 => (typeof(RemoteRepositoryException), null, 400),
            ConnectivityTrigger.Status404 => (typeof(RemoteRepositoryException), null, 404),
            ConnectivityTrigger.Status409 => (typeof(SaveConflictException), null, null),
            ConnectivityTrigger.Status500 => (typeof(RemoteRepositoryException), null, 500),
            _ => throw new ArgumentOutOfRangeException(nameof(trigger), trigger, null),
        };

    /// <summary>合成の行（分類の腕ごとに、転送の行が届かない形と境目を組み立てる）</summary>
    private static IEnumerable<ScenarioRow<ConnectivityFailureCase>> ComposedRows() =>
        [
            Composed(
                "composed-aggregate-all-not-sent",
                "内側が全部何も送っていない失敗の集約は NotSent",
                () =>
                    new AggregateException(
                        Request(HttpRequestError.ConnectionError),
                        Request(HttpRequestError.NameResolutionError)
                    ),
                ConnectivityStage.NotSent
            ),
            Composed(
                "composed-aggregate-not-sent-and-no-answer",
                "何も送っていない失敗と答えの届かない失敗の集約は NoAnswer（悪い方）",
                () =>
                    new AggregateException(
                        Request(HttpRequestError.ConnectionError),
                        new RemoteRepositoryException(503, "unavailable")
                    ),
                ConnectivityStage.NoAnswer
            ),
            Composed(
                "composed-aggregate-not-sent-and-answered",
                "答えた失敗を 1 つでも含む集約は Answered",
                () =>
                    new AggregateException(
                        Request(HttpRequestError.ConnectionError),
                        new RemoteRepositoryException(500, "failed")
                    ),
                ConnectivityStage.Answered
            ),
            Composed(
                "composed-aggregate-empty",
                "内側の無い集約は Answered",
                () => new AggregateException(),
                ConnectivityStage.Answered
            ),
            Composed(
                "composed-aggregate-holding-outcome-unknown",
                "包んだ型を内側に持つ集約は Answered（包んだ型は答えた失敗と同じに数える）",
                () =>
                    new AggregateException(
                        Request(HttpRequestError.ConnectionError),
                        new WriteOutcomeUnknownException(
                            "Insert",
                            Request(HttpRequestError.ResponseEnded)
                        )
                    ),
                ConnectivityStage.Answered
            ),
            Composed(
                "composed-outcome-unknown",
                "包んだ型そのものは Answered（もう一度包まない）",
                () =>
                    new WriteOutcomeUnknownException(
                        "Insert",
                        Request(HttpRequestError.ResponseEnded)
                    ),
                ConnectivityStage.Answered
            ),
            Composed(
                "composed-socket-reset-in-io",
                "内側がソケットの失敗の IOException は NoAnswer（送った後の切断）",
                () =>
                    new System.IO.IOException(
                        "reset",
                        new SocketException((int)SocketError.ConnectionReset)
                    ),
                ConnectivityStage.NoAnswer
            ),
            Composed(
                "composed-file-io",
                "内側の無い IOException は Answered（ファイルの I/O を拾わない）",
                () => new System.IO.IOException("disk"),
                ConnectivityStage.Answered
            ),
            Composed(
                "composed-http-io",
                "包まれていない HttpIOException は NoAnswer",
                () => new HttpIOException(HttpRequestError.ResponseEnded),
                ConnectivityStage.NoAnswer
            ),
            Composed(
                "composed-socket-connection-refused",
                "接続の前の値の SocketException は NotSent",
                () => new SocketException((int)SocketError.ConnectionRefused),
                ConnectivityStage.NotSent
            ),
            Composed(
                "composed-socket-connection-reset",
                "接続の後の値の SocketException は NoAnswer",
                () => new SocketException((int)SocketError.ConnectionReset),
                ConnectivityStage.NoAnswer
            ),
            Composed(
                "composed-request-with-status",
                "状態の番号を持つ HttpRequestException は Answered（利用者の EnsureSuccessStatusCode）",
                () =>
                    new HttpRequestException(
                        HttpRequestError.Unknown,
                        "status",
                        null,
                        System.Net.HttpStatusCode.ServiceUnavailable
                    ),
                ConnectivityStage.Answered
            ),
            Composed(
                "composed-request-with-status-and-network-cause",
                "状態の番号を持つ HttpRequestException は、内側に網の層の例外があっても Answered（番号の腕が段の腕より先）",
                () =>
                    new HttpRequestException(
                        HttpRequestError.Unknown,
                        "status",
                        new System.IO.IOException(
                            "io",
                            new SocketException((int)SocketError.ConnectionReset)
                        ),
                        System.Net.HttpStatusCode.ServiceUnavailable
                    ),
                ConnectivityStage.Answered
            ),
            Composed(
                "composed-request-proxy-tunnel",
                "プロキシのトンネルを張れない HttpRequestException は NotSent",
                () => Request(HttpRequestError.ProxyTunnelError),
                ConnectivityStage.NotSent
            ),
            Composed(
                "composed-request-http-protocol",
                "HTTP の手順の誤りの HttpRequestException は NoAnswer",
                () => Request(HttpRequestError.HttpProtocolError),
                ConnectivityStage.NoAnswer
            ),
            Composed(
                "composed-request-user-authentication",
                "認証の失敗の HttpRequestException は Answered",
                () => Request(HttpRequestError.UserAuthenticationError),
                ConnectivityStage.Answered
            ),
            Composed(
                "composed-request-unknown-with-network-cause",
                "段の分からない HttpRequestException は、内側に網の層の例外があれば NoAnswer",
                () =>
                    new HttpRequestException(
                        HttpRequestError.Unknown,
                        "unknown",
                        new System.IO.IOException(
                            "io",
                            new SocketException((int)SocketError.ConnectionAborted)
                        )
                    ),
                ConnectivityStage.NoAnswer
            ),
            Composed(
                "composed-request-unknown-with-io-only",
                "段の分からない HttpRequestException は、内側が IOException だけでも NoAnswer",
                () =>
                    new HttpRequestException(
                        HttpRequestError.Unknown,
                        "unknown",
                        new System.IO.IOException("broken pipe")
                    ),
                ConnectivityStage.NoAnswer
            ),
            Composed(
                "composed-request-unknown-with-socket-only",
                "段の分からない HttpRequestException は、内側が SocketException だけでも NoAnswer",
                () =>
                    new HttpRequestException(
                        HttpRequestError.Unknown,
                        "unknown",
                        new SocketException((int)SocketError.ConnectionAborted)
                    ),
                ConnectivityStage.NoAnswer
            ),
            Composed(
                "composed-request-unknown-without-network-cause",
                "段の分からない HttpRequestException は、内側に網の層の例外が無ければ Answered",
                () =>
                    new HttpRequestException(
                        HttpRequestError.Unknown,
                        "unknown",
                        new InvalidOperationException("bug")
                    ),
                ConnectivityStage.Answered
            ),
            Composed(
                "composed-cancel-with-timeout",
                "内側が TimeoutException の取り消しは NoAnswer",
                () => new TaskCanceledException("timeout", new TimeoutException()),
                ConnectivityStage.NoAnswer
            ),
            Composed(
                "composed-cancel-without-timeout",
                "内側の無い取り消しは Answered（呼び出し元の取り消し）",
                () => new OperationCanceledException(),
                ConnectivityStage.Answered
            ),
            Composed(
                "composed-remote-status-299",
                "成功の範囲の最後（299）の RemoteRepositoryException は NoAnswer",
                () => new RemoteRepositoryException(299, "odd success"),
                ConnectivityStage.NoAnswer
            ),
            Composed(
                "composed-remote-status-300",
                "成功の範囲の外（300）の RemoteRepositoryException は Answered",
                () => new RemoteRepositoryException(300, "redirect"),
                ConnectivityStage.Answered
            ),
            Composed(
                "composed-remote-status-199",
                "成功の範囲の前（199）の RemoteRepositoryException は Answered",
                () => new RemoteRepositoryException(199, "informational"),
                ConnectivityStage.Answered
            ),
            Composed(
                "composed-remote-status-501",
                "ゲートウェイの番号の隣（501）の RemoteRepositoryException は Answered",
                () => new RemoteRepositoryException(501, "not implemented"),
                ConnectivityStage.Answered
            ),
            Composed(
                "composed-remote-status-505",
                "ゲートウェイの番号の隣（505）の RemoteRepositoryException は Answered",
                () => new RemoteRepositoryException(505, "version"),
                ConnectivityStage.Answered
            ),
            Composed(
                "composed-db-win32",
                "内側が Win32Exception の DbException は NoAnswer（SQL Server のネイティブの網の層）",
                () => new ProbeDbException(new System.ComponentModel.Win32Exception(10054)),
                ConnectivityStage.NoAnswer
            ),
            Composed(
                "composed-db-socket",
                "内側が SocketException の DbException は NoAnswer（Win32Exception の派生）",
                () => new ProbeDbException(new SocketException((int)SocketError.ConnectionRefused)),
                ConnectivityStage.NoAnswer
            ),
            Composed(
                "composed-db-io",
                "内側が IOException の DbException は NoAnswer",
                () => new ProbeDbException(new System.IO.IOException("broken pipe")),
                ConnectivityStage.NoAnswer
            ),
            Composed(
                "composed-db-without-network-cause",
                "内側に網の層の例外が無い DbException は Answered（制約の違反など）",
                () => new ProbeDbException(null),
                ConnectivityStage.Answered
            ),
            Composed(
                "composed-wrapped-in-invalid-operation",
                "ほかの型は内側の例外で決める（内側が何も送っていない失敗なら NotSent）",
                () =>
                    new InvalidOperationException(
                        "outer",
                        Request(HttpRequestError.ConnectionError)
                    ),
                ConnectivityStage.NotSent
            ),
            Composed(
                "composed-other-without-inner",
                "内側の無いほかの型は Answered",
                () => new InvalidOperationException("bug"),
                ConnectivityStage.Answered
            ),
        ];

    private static HttpRequestException Request(HttpRequestError error) =>
        new(error, error.ToString());

    private static ScenarioRow<ConnectivityFailureCase> Composed(
        string id,
        string description,
        Func<Exception> compose,
        ConnectivityStage stage
    ) =>
        new(
            id,
            null,
            description,
            new ConnectivityFailureCase(
                null,
                null,
                compose,
                new ConnectivityExpectation(
                    stage != ConnectivityStage.Answered,
                    false,
                    null,
                    null,
                    null
                )
                {
                    Stage = stage,
                }
            )
        );

    /// <summary>ドライバに依らない <see cref="System.Data.Common.DbException"/>（内側の例外だけを持たせる）</summary>
    private sealed class ProbeDbException(Exception? inner)
        : System.Data.Common.DbException("probe", inner);

    private static string Kebab(string pascal) =>
        string.Concat(
            pascal.Select(
                (c, i) =>
                    char.IsUpper(c) && i > 0 ? "-" + char.ToLowerInvariant(c)
                    : char.IsDigit(c) && i > 0 && !char.IsDigit(pascal[i - 1]) ? "-" + c
                    : char.ToLowerInvariant(c).ToString()
            )
        );
}
