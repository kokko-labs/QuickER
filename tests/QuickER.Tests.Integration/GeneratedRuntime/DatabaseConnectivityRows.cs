using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>DB のドライバの接続の段の失敗の起こし方（DB のコンテナを使わない）</summary>
public enum DatabaseTrigger
{
    /// <summary>bind して listen しない 127.0.0.1 のポート（<see cref="ReservedClosedPort"/>・接続のタイムアウト 2 秒、ODP.NET だけ 15 秒）</summary>
    ClosedPort,

    /// <summary>名前解決できない（<c>*.invalid</c>）</summary>
    NameNotResolved,

    /// <summary>接続を受けて何も答えない相手（接続のタイムアウト 2 秒）</summary>
    HoldOnAccept,

    /// <summary>接続を受けてすぐリセットする相手</summary>
    ResetOnAccept,

    /// <summary>EF Core の再試行の戦略（1 回・0.1 秒）のもとで閉じたポート（ODP.NET は接続のタイムアウト 15 秒）</summary>
    ClosedPortRetrying,

    /// <summary>接続記述子の CONNECT_TIMEOUT（1 秒）を書いた閉じたポート（ODP.NET だけ・接続のタイムアウト 15 秒）</summary>
    ClosedPortDescriptorConnectTimeout,

    /// <summary>接続記述子の TRANSPORT_CONNECT_TIMEOUT（1 秒）を書いた閉じたポート（ODP.NET だけ・接続のタイムアウト 15 秒）</summary>
    ClosedPortDescriptorTransportTimeout,

    /// <summary>サーバーのリポジトリが DB に依らない網の失敗（<c>SocketException</c> 10061 を包んだ <c>HttpRequestException</c>）を投げる（リモートだけ）</summary>
    ServerNetworkFailure,
}

/// <summary>ドライバと、それを使う実装先</summary>
public enum DatabaseDriver
{
    /// <summary>Microsoft.Data.SqlClient を使う QuickER 版 Repository</summary>
    SqlClientAdo,

    /// <summary>Microsoft.Data.SqlClient を使う EF Core 版 Repository</summary>
    SqlClientEfCore,

    /// <summary>Npgsql を使う EF Core 版 Repository</summary>
    NpgsqlEfCore,

    /// <summary>MySql.Data を使う EF Core 版 Repository（MySql.EntityFrameworkCore）</summary>
    MySqlDataEfCore,

    /// <summary>ODP.NET（Oracle.ManagedDataAccess）を使う EF Core 版 Repository</summary>
    OracleEfCore,

    /// <summary>MySqlConnector の接続を直接開く（生成のランタイムのどの実装先も使わない。利用者が Pomelo を選ぶときのドライバ）</summary>
    MySqlConnectorDirect,

    /// <summary>リモートのクライアント（サーバーは Microsoft.Data.SqlClient を使う QuickER 版 Repository。生成物は ConcurrencyFixture）</summary>
    RemoteSqlClientAdo,

    /// <summary>リモートのクライアント（サーバーは Microsoft.Data.SqlClient を使う EF Core 版 Repository。生成物は BackendParityEfCoreOnlyFixture）</summary>
    RemoteSqlClientEfCore,
}

/// <summary>失敗させる操作</summary>
public enum DatabaseOperation
{
    /// <summary>読み取り（<c>GetAllAsync</c>）</summary>
    GetAll,

    /// <summary>書き込み（<c>InsertAsync</c>）</summary>
    Insert,

    /// <summary>接続を開くだけ（ドライバを直接使う行）</summary>
    Open,
}

/// <summary>ドライバが番号だけで知らせる接続の失敗の見張り（例外の型の完全な名前と、受け入れる <c>Number</c>）</summary>
/// <param name="TypeFullName">ドライバの例外の型の完全な名前</param>
/// <param name="Numbers">受け入れる番号（どれも <c>DatabaseConnectionErrors</c> の表にあるもの）</param>
public sealed record DriverErrorWatch(string TypeFullName, IReadOnlyList<int> Numbers);

/// <summary>DB の接続の段の失敗の行の入力</summary>
/// <param name="Driver">ドライバと実装先</param>
/// <param name="Trigger">起こし方</param>
/// <param name="Operation">操作</param>
/// <param name="DriverError">番号の表の見張り（null は見張らない）</param>
public sealed record DatabaseConnectivityCase(
    DatabaseDriver Driver,
    DatabaseTrigger Trigger,
    DatabaseOperation Operation,
    DriverErrorWatch? DriverError
)
{
    /// <summary>リモートのクライアントの行か（失敗はサーバーの裏の DB で起き、クライアントには 503 で届く）</summary>
    public bool IsRemote =>
        Driver is DatabaseDriver.RemoteSqlClientAdo or DatabaseDriver.RemoteSqlClientEfCore;

    /// <summary>サーバーのコードが DB に依らない網の失敗を投げる行か（サーバーは 500 で答える）</summary>
    public bool IsServerNetworkFailure => Trigger == DatabaseTrigger.ServerNetworkFailure;

    /// <summary>クライアントが受けた失敗を届かないと判定するか（DB に依らない網の失敗を 500 で答えた行は届いた答え）</summary>
    public bool ExpectsUnreachable => !IsServerNetworkFailure;

    /// <summary>失敗が <c>WriteOutcomeUnknownException</c> で包まれるか（503 で答えられたリモートの書き込み）</summary>
    /// <remarks>
    /// クライアントは 503 を、答えが失われた書き込みとして扱う（ゲートウェイの 503 と区別できない）。
    /// 直結の行は接続を開く段で落ち、何も送っていないので包まない。500 で答えられた書き込みも包まない。
    /// </remarks>
    public bool WrapsAsOutcomeUnknown =>
        IsRemote && Operation == DatabaseOperation.Insert && ExpectsUnreachable;
}

/// <summary>
/// DB に届かない失敗に対する判定（<c>RemoteConnectivity.IsUnreachable</c>）の行の表（ドライバ × 起こし方 × 操作）
/// </summary>
/// <remarks>
/// <para>
/// 直結の行は接続を開く段で落ちる（何も送っていない）。判定は真で、書き込みも <c>WriteOutcomeUnknownException</c> で包まない。
/// 番号の見張りのある行は、ドライバの例外の型の完全な名前と <c>Number</c> が測った形のままで、その例外を番号の表
/// （<c>DatabaseConnectionErrors</c>）が自分で拾うことも見る（ドライバの版で形が変わると赤になる）。
/// </para>
/// <para>
/// 時間に頼る行（閉じたポート・答えない相手）は、ドライバの接続のタイムアウト 2 秒で終わる（ODP.NET の閉じたポートの行だけ 15 秒で、
/// 断りが先に来る）。テストの側でも 30 秒の上限を持つ。
/// Windows は閉じたポートへの接続を SYN の再送で 2 秒ほど待ってから断る（2026-12-15 の実測で約 2.0 秒）。ODP.NET の接続のタイムアウトが
/// 2 秒だと、タイムアウトの 50000 と断りの 12541 が競うので、閉じたポートの行は接続のタイムアウトを 15 秒にして断りに決める。
/// 待つ間に同じポートで listen を始めたソケットは接続を受け取るので、閉じたポートは行が終わるまで
/// <see cref="ReservedClosedPort"/> で押さえる（手放すと、受け取った相手のリセットで、接続を受けてすぐリセットする相手と同じ鎖になる）。
/// 断りの 12541 と、接続記述子に書いたタイムアウトの 12541（CONNECT_TIMEOUT）・12170（TRANSPORT_CONNECT_TIMEOUT）は、いちばん内側の
/// ODP.NET の internal の型 <c>OracleInternal.Network.NetworkException</c> に載る。Linux は閉じたポートをすぐ断るので、同じ型に
/// 50232（TCP の接続の失敗）が載る。ODP.NET の版でその型の名前が変わると判定は黙って届いたと答えるので、見張りが型の名前と
/// 番号を OS ごとに表明して捕まえる。接続のタイムアウトの 50000 は、答えない相手の行が OS に依らず見張る。
/// </para>
/// <para>
/// リモートのドライバの行は、生成サーバー（QuickER 版 SQL Server・EF Core 版 SQL Server）の DB の接続文字列を届かない宛先へ向け、
/// HTTP のクライアントで操作する。サーバーは 503 と RemoteError（詳細を隠すので固定の文と相関 ID）で答え、サーバーのエラーの
/// フック <c>OnServerError</c> を 1 回呼ぶ。クライアントの読み取りは届かないと判定され、書き込みは <c>WriteOutcomeUnknownException</c>
/// で包まれ、その内側の失敗が届かないと判定される（<see cref="DatabaseConnectivityCase.WrapsAsOutcomeUnknown"/>）。
/// </para>
/// <para>
/// リモートの <see cref="DatabaseTrigger.ServerNetworkFailure"/> の行は、503 を DB を使えない失敗だけに狭めたことを守る。サーバーの
/// Repository を、<c>SocketException</c> を包んだ <c>HttpRequestException</c>（届かない判定は真だが DB の失敗でない）を投げる偽物へ
/// 差し替える。サーバーは 500 と固定の文と相関 ID で答え、フックはその要求で 1 回その例外を受ける。クライアントの読み取りは届いた答えと
/// 判定され、書き込みも結果不明で包まれない。
/// </para>
/// </remarks>
public static class DatabaseConnectivityRows
{
    /// <summary>新機能の行の札</summary>
    private static readonly RowTag NewFeatureTag = RowTag.Reason(
        RowTagKind.NewFeature,
        "サーバーに届かない判定 RemoteConnectivity.IsUnreachable を DB のドライバの接続の失敗へ広げた区切り remote-unreachable-outcome の、ドライバ × 起こし方 × 操作ごとの答えの行"
    );

    /// <summary>リモートの行の札</summary>
    private static readonly RowTag RemoteTag = RowTag.Reason(
        RowTagKind.NewFeature,
        "生成サーバーの裏の DB に届かない失敗を 503 で答える区切り remote-unreachable-outcome の、サーバーの実装先 × 起こし方 × 操作ごとの答え（503 と RemoteError・フック・クライアントの判定と包み）の行"
    );

    private const string MySqlDataException = "MySql.Data.MySqlClient.MySqlException";
    private const string MySqlConnectorException = "MySqlConnector.MySqlException";
    private const string OracleException = "Oracle.ManagedDataAccess.Client.OracleException";

    /// <summary>ODP.NET の internal の型（接続記述子のタイムアウトの番号を、いちばん内側のこの型に載せる）</summary>
    private const string OracleNetworkException = "OracleInternal.Network.NetworkException";

    /// <summary>作らない組と理由</summary>
    public static IReadOnlyDictionary<
        (DatabaseDriver Driver, DatabaseTrigger Trigger),
        string
    > NotCreated { get; } =
        new Dictionary<(DatabaseDriver, DatabaseTrigger), string>
        {
            [(DatabaseDriver.MySqlDataEfCore, DatabaseTrigger.HoldOnAccept)] =
                "MySql.Data は接続を受けて答えない相手に対して接続のタイムアウトを守らず、呼び出しが戻らない（測定：60 秒で打ち切り）。"
                + "判定の答え以前に終わらないので、docs の残余に「CancellationToken で上限を掛ける」と書く",
        };

    /// <summary>行の表</summary>
    public static ScenarioTable<DatabaseConnectivityCase> Table { get; } =
        new("DatabaseConnectivity", Rows());

    /// <summary>ドライバの行の Id</summary>
    /// <param name="driver">ドライバ</param>
    public static TheoryData<string> IdsFor(DatabaseDriver driver) =>
        new(Table.Where(row => row.Input.Driver == driver).Select(row => row.Id));

    private static IEnumerable<ScenarioRow<DatabaseConnectivityCase>> Rows()
    {
        foreach (var driver in Enum.GetValues<DatabaseDriver>())
        {
            foreach (var trigger in TriggersOf(driver))
            {
                if (NotCreated.ContainsKey((driver, trigger)))
                {
                    continue;
                }

                foreach (var operation in OperationsOf(driver))
                {
                    var input = new DatabaseConnectivityCase(
                        driver,
                        trigger,
                        operation,
                        Watch(driver, trigger)
                    );

                    yield return new ScenarioRow<DatabaseConnectivityCase>(
                        $"{Kebab(driver.ToString())}-{Kebab(trigger.ToString())}-{Kebab(operation.ToString())}",
                        null,
                        input.IsServerNetworkFailure
                                ? $"{driver} のサーバーのコードが DB に依らない網の失敗を投げた {operation} は、サーバーが 500 で答え、届いた答えと判定され包まれない"
                            : input.IsRemote
                                ? $"{driver} のサーバーの DB に {trigger} の失敗を起こした {operation} は、サーバーが 503 で答え、"
                                    + (
                                        input.WrapsAsOutcomeUnknown
                                            ? "結果不明で包まれ内側が届かないと判定される"
                                            : "届かないと判定される"
                                    )
                            : $"{driver} で {trigger} の失敗を起こした {operation} は、届かないと判定され包まれない",
                        input
                    )
                    {
                        Tag = input.IsRemote ? RemoteTag : NewFeatureTag,
                    };
                }
            }
        }
    }

    /// <summary>ドライバで起こす失敗（再試行の戦略は EF Core 版だけ・リモートは閉じたポートとサーバーの網の失敗だけ）</summary>
    /// <remarks>
    /// リモートの行が確かめるのはサーバーの答え（503 と包み）で、ドライバの失敗の起こし方ごとの判定は直結の行が持つ。
    /// サーバーの答えは DB の失敗の判定が真かだけで決まるので、DB の起こし方は閉じたポート（EF Core 版は再試行の戦略のもとでも）に絞り、
    /// DB に依らない網の失敗（500 のまま）を足す。
    /// </remarks>
    private static IEnumerable<DatabaseTrigger> TriggersOf(DatabaseDriver driver) =>
        Enum.GetValues<DatabaseTrigger>()
            .Where(trigger =>
                (trigger != DatabaseTrigger.ClosedPortRetrying || IsEfCore(driver))
                && (!IsDescriptorTimeout(trigger) || driver == DatabaseDriver.OracleEfCore)
                && (
                    IsRemote(driver)
                        ? IsRemoteTrigger(trigger)
                        : trigger != DatabaseTrigger.ServerNetworkFailure
                )
            );

    /// <summary>リモートのクライアントのドライバか</summary>
    private static bool IsRemote(DatabaseDriver driver) =>
        driver is DatabaseDriver.RemoteSqlClientAdo or DatabaseDriver.RemoteSqlClientEfCore;

    /// <summary>リモートの行で起こす失敗か（閉じたポート・再試行の戦略のもとの閉じたポート・サーバーの網の失敗）</summary>
    private static bool IsRemoteTrigger(DatabaseTrigger trigger) =>
        trigger
            is DatabaseTrigger.ClosedPort
                or DatabaseTrigger.ClosedPortRetrying
                or DatabaseTrigger.ServerNetworkFailure;

    /// <summary>EF Core 版 Repository のドライバか（再試行の戦略を持てる）</summary>
    private static bool IsEfCore(DatabaseDriver driver) =>
        driver
            is not (
                DatabaseDriver.SqlClientAdo
                or DatabaseDriver.RemoteSqlClientAdo
                or DatabaseDriver.MySqlConnectorDirect
            );

    /// <summary>接続記述子にタイムアウトを書く起こし方か（ODP.NET だけ）</summary>
    public static bool IsDescriptorTimeout(DatabaseTrigger trigger) =>
        trigger
            is DatabaseTrigger.ClosedPortDescriptorConnectTimeout
                or DatabaseTrigger.ClosedPortDescriptorTransportTimeout;

    /// <summary>ドライバで流す操作</summary>
    private static IEnumerable<DatabaseOperation> OperationsOf(DatabaseDriver driver) =>
        driver == DatabaseDriver.MySqlConnectorDirect
            ? [DatabaseOperation.Open]
            : [DatabaseOperation.GetAll, DatabaseOperation.Insert];

    /// <summary>番号の表の見張り（ドライバが番号だけで知らせる失敗の行）</summary>
    /// <remarks>
    /// <para>
    /// ODP.NET の閉じたポートの番号は、OS が閉じたポートを断る速さと、先に切れるタイムアウトで決まる。Windows は SYN を送り直して
    /// 約 2 秒待ってから断る（2026-12-15 の実測で約 2.0 秒）。閉じたポートの行と CONNECT_TIMEOUT の行は接続のタイムアウトを 15 秒に
    /// しているので、断りの 12541 が先に来る（接続のタイムアウトが 2 秒だと、2026-12-16 の実測で 50000 と 12541 の差は 10〜20 ms で、
    /// どちらが先かは実行ごとに変わる）。TRANSPORT_CONNECT_TIMEOUT（1 秒）の行は、記述子のタイムアウトの 12170 が先に来る。
    /// Linux はすぐ断るので、4 つの起こし方とも TCP の接続を試す所が出す 50232 が載る。どの番号も、50201 の包みの下のいちばん内側の
    /// <c>OracleInternal.Network.NetworkException</c> に載る（Linux は CI の ubuntu の実行 49415443793 で測った）。
    /// </para>
    /// <para>
    /// 番号が OS の速さで決まるのは、閉じたポートを行の間 <see cref="ReservedClosedPort"/> で押さえているときに限る。押さえないと、
    /// Windows の待つ間にほかの listener がポートを取って接続を受け、リセットすると、Windows でも
    /// <c>OracleException(50201) &lt;- NetworkException(50201) &lt;- IOException &lt;- SocketException</c> になる。この鎖は
    /// <see cref="DatabaseTrigger.ResetOnAccept"/> の行の形なので、閉じたポートの見張りには入れない。
    /// </para>
    /// <para>
    /// 測っていない OS（macOS など）は Linux の値を当てる。50232 を番号の表から外したときに赤になるのは Linux の行だけなので、
    /// その守りは CI の ubuntu のジョブが受け持つ。
    /// </para>
    /// </remarks>
    private static DriverErrorWatch? Watch(DatabaseDriver driver, DatabaseTrigger trigger) =>
        (driver, trigger) switch
        {
            (DatabaseDriver.MySqlDataEfCore, not DatabaseTrigger.ResetOnAccept) => new(
                MySqlDataException,
                [1042]
            ),
            (DatabaseDriver.MySqlConnectorDirect, _) => new(MySqlConnectorException, [1042]),
            (DatabaseDriver.OracleEfCore, _)
                when IsOracleClosedPort(trigger) && !OperatingSystem.IsWindows() => new(
                OracleNetworkException,
                [50232]
            ),
            (
                DatabaseDriver.OracleEfCore,
                DatabaseTrigger.ClosedPort
                    or DatabaseTrigger.ClosedPortRetrying
                    or DatabaseTrigger.ClosedPortDescriptorConnectTimeout
            ) => new(OracleNetworkException, [12541]),
            (DatabaseDriver.OracleEfCore, DatabaseTrigger.ClosedPortDescriptorTransportTimeout) =>
                new(OracleNetworkException, [12170]),
            (DatabaseDriver.OracleEfCore, DatabaseTrigger.NameNotResolved) => new(
                OracleException,
                [12545]
            ),
            (DatabaseDriver.OracleEfCore, DatabaseTrigger.HoldOnAccept) => new(
                OracleException,
                [50000]
            ),
            _ => null,
        };

    /// <summary>ODP.NET の閉じたポートの起こし方か（番号が OS の断る速さで決まる）</summary>
    private static bool IsOracleClosedPort(DatabaseTrigger trigger) =>
        trigger
            is DatabaseTrigger.ClosedPort
                or DatabaseTrigger.ClosedPortRetrying
                or DatabaseTrigger.ClosedPortDescriptorConnectTimeout
                or DatabaseTrigger.ClosedPortDescriptorTransportTimeout;

    private static string Kebab(string pascal) =>
        string.Concat(
            pascal.Select(
                (c, i) =>
                    char.IsUpper(c) && i > 0
                        ? "-" + char.ToLowerInvariant(c)
                        : char.ToLowerInvariant(c).ToString()
            )
        );
}
