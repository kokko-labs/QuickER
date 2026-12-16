using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>生成物の名前空間ごとの判定の口（届かない判定・結果不明の包みか・番号の表）</summary>
/// <param name="IsUnreachable">その生成物の <c>RemoteConnectivity.IsUnreachable</c></param>
/// <param name="IsOutcomeUnknown">例外がその生成物の <c>WriteOutcomeUnknownException</c> か</param>
/// <param name="IsListedConnectionError">その生成物の番号の表（<c>DatabaseConnectionErrors.Contains</c>）</param>
public sealed record ConnectivityJudge(
    Func<Exception, bool> IsUnreachable,
    Func<Exception, bool> IsOutcomeUnknown,
    Func<DbException, bool> IsListedConnectionError
);

/// <summary>
/// DB に届かない失敗（接続の段）に対する、生成のランタイムの判定（<c>RemoteConnectivity.IsUnreachable</c>）を検証するテストの共通基底
/// </summary>
/// <remarks>
/// <para>
/// 行は <see cref="DatabaseConnectivityRows"/>。派生はドライバごとに 1 つで、行の Theory を持ち、操作の呼び方（生成の Repository を
/// どう組むか）と判定の口だけを差し込む。失敗は DB のコンテナを使わずに起こす（閉じたポート・<c>*.invalid</c>・接続を受けて答えない相手・
/// 接続を受けてリセットする相手＝<see cref="MisbehavingHttpServer"/>）。
/// </para>
/// <para>
/// 表明：判定が真・書き込みも <c>WriteOutcomeUnknownException</c> で包まない（接続を開く段で落ち、何も送っていない）・番号の見張りの
/// ある行はドライバの例外の型と番号が測った形のままで、その例外を番号の表が自分で拾う。どの行も 30 秒で打ち切る（偽の赤の向き）。
/// </para>
/// <para>
/// リモートの行（<see cref="DatabaseConnectivityCase.IsRemote"/>）は、書き込みが結果不明で包まれ、内側の失敗の判定が真になる。
/// サーバーのコードが DB に依らない網の失敗を投げる行（<see cref="DatabaseConnectivityCase.IsServerNetworkFailure"/>）は、
/// 判定が偽で包まない。サーバーの答え（503 か 500・RemoteError・フック）は派生が <see cref="AssertAnswer"/> で表明する。
/// </para>
/// </remarks>
public abstract class ConnectivityRuntimeTestsBase(ITestOutputHelper output)
{
    /// <summary>行ごとの上限（ドライバの接続のタイムアウトは 2 秒〔ODP.NET の閉じたポートの行は 15 秒で、約 2 秒の断りが先に来る〕で、この中で終わる）</summary>
    private static readonly TimeSpan RowLimit = TimeSpan.FromSeconds(30);

    /// <summary>名前の解決できない宛先（<c>.invalid</c> は予約された最上位の名前）</summary>
    protected const string UnresolvableHost = "quicker-connectivity-probe.invalid";

    /// <summary>名前の解決できない行で使うポート（DB の既定のポート。名前の解決で落ちるので使われない）</summary>
    protected abstract int DefaultPort { get; }

    /// <summary>判定の口</summary>
    protected abstract ConnectivityJudge Judge { get; }

    /// <summary>行の操作を 1 回流す（失敗するはず）</summary>
    /// <param name="input">行の入力</param>
    /// <param name="host">宛先のホスト</param>
    /// <param name="port">宛先のポート</param>
    /// <param name="ct">取り消し</param>
    protected abstract Task InvokeAsync(
        DatabaseConnectivityCase input,
        string host,
        int port,
        CancellationToken ct
    );

    /// <summary>行を流して表明する</summary>
    /// <param name="id">行の Id</param>
    protected async Task RunRowAsync(string id)
    {
        var input = DatabaseConnectivityRows.Table[id].Input;
        var ct = TestContext.Current.CancellationToken;
        Exception? thrown;

        // 閉じたポートは行が終わるまで押さえる（接続を待つ間に、ほかの listener がそのポートを取らないように）
        await using (var server = StartServer(input.Trigger))
        await using (
            var closedPort = UsesClosedPort(input.Trigger) ? ReservedClosedPort.Reserve() : null
        )
        {
            var (host, port) = input.Trigger switch
            {
                DatabaseTrigger.NameNotResolved => (UnresolvableHost, DefaultPort),
                DatabaseTrigger.HoldOnAccept or DatabaseTrigger.ResetOnAccept => (
                    "127.0.0.1",
                    server!.Port
                ),
                _ => ("127.0.0.1", closedPort!.Port),
            };

            thrown = await Record.ExceptionAsync(() =>
                InvokeAsync(input, host, port, ct).WaitAsync(RowLimit, ct)
            );
        }

        thrown.Should().NotBeNull($"{id} は失敗するはず");
        output.WriteLine($"{id}: {Describe(thrown!)}");

        if (input.WrapsAsOutcomeUnknown)
        {
            // リモートの書き込みは 503 を答えの失われた書き込みとして包む。届かない判定は包みの内側の失敗に掛かる
            Judge
                .IsOutcomeUnknown(thrown!)
                .Should()
                .BeTrue($"{id}：503 で答えられたリモートの書き込みは結果不明で包まれる");
            thrown!.InnerException.Should().NotBeNull(id);
            Judge.IsUnreachable(thrown.InnerException!).Should().BeTrue(id);
        }
        else
        {
            Judge
                .IsOutcomeUnknown(thrown!)
                .Should()
                .BeFalse(
                    $"{id}：接続を開く段で落ちた操作・リモートの読み取り・500 で答えられた書き込みは包まない"
                );
            Judge
                .IsUnreachable(thrown!)
                .Should()
                .Be(
                    input.ExpectsUnreachable,
                    $"{id}：DB に届かない失敗は届かない、500 で答えられた失敗は届いた答え"
                );
        }

        AssertAnswer(input, thrown!);

        if (input.DriverError is { } watch)
        {
            // 同じ型が鎖に 2 つ並ぶことがある（ODP.NET の NetworkException の 50201 の下の 12541）ので、見張りの番号のものを選ぶ
            var ofType = Chain(thrown!)
                .OfType<DbException>()
                .Where(e => e.GetType().FullName == watch.TypeFullName)
                .ToList();
            ofType.Should().NotBeEmpty($"{id}：{watch.TypeFullName} が失敗の鎖にあるはず");
            var driver = ofType.FirstOrDefault(e =>
                ReadNumber(e) is { } number && watch.Numbers.Contains(number)
            );
            driver
                .Should()
                .NotBeNull(
                    $"{id}：{watch.TypeFullName} の番号は {string.Join(", ", watch.Numbers)} のどれかのはず（{Describe(thrown!)}）"
                );
            Judge
                .IsListedConnectionError(driver!)
                .Should()
                .BeTrue($"{id}：番号の表がドライバの例外を拾う");
        }
    }

    /// <summary>判定の表明の後に、派生が失敗の中身を表明する（既定は何もしない）</summary>
    /// <param name="input">行の入力</param>
    /// <param name="thrown">操作が投げた失敗</param>
    protected virtual void AssertAnswer(DatabaseConnectivityCase input, Exception thrown) { }

    private static MisbehavingHttpServer? StartServer(DatabaseTrigger trigger) =>
        trigger switch
        {
            DatabaseTrigger.HoldOnAccept => MisbehavingHttpServer.Start(
                MisbehavingResponse.HoldOnAccept
            ),
            DatabaseTrigger.ResetOnAccept => MisbehavingHttpServer.Start(
                MisbehavingResponse.ResetOnAccept
            ),
            _ => null,
        };

    /// <summary>行が閉じたポートへつなぐか（名前の解決と偽のサーバーの行のほか）</summary>
    private static bool UsesClosedPort(DatabaseTrigger trigger) =>
        trigger
            is not (
                DatabaseTrigger.NameNotResolved
                or DatabaseTrigger.HoldOnAccept
                or DatabaseTrigger.ResetOnAccept
            );

    /// <summary>失敗とその内側の失敗の鎖（外から順）</summary>
    internal static IEnumerable<Exception> Chain(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            yield return current;
        }
    }

    /// <summary>ドライバの例外の公開の <c>Number</c>（読めなければ null）</summary>
    internal static int? ReadNumber(DbException exception) =>
        exception.GetType().GetProperty("Number")?.GetValue(exception) as int?;

    /// <summary>失敗の鎖を型の名前（ドライバの例外は番号つき）で並べた 1 行</summary>
    internal static string Describe(Exception exception) =>
        string.Join(
            " <- ",
            Chain(exception)
                .Select(current =>
                    current is DbException database && ReadNumber(database) is { } number
                        ? string.Create(
                            CultureInfo.InvariantCulture,
                            $"{current.GetType().FullName}({number})"
                        )
                        : current.GetType().FullName
                )
        );
}
