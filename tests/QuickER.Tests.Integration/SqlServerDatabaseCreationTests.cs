using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Xunit;

namespace QuickER.Tests.Integration;

/// <summary>
/// <see cref="SqlServerDatabaseCreation"/> が、失敗の記録を書いたうえで元の例外をそのまま投げることを検証するテストクラス（Docker 不要）
/// </summary>
/// <remarks>
/// <para>
/// 記録はめったに起きない失敗のときにしか書かれないので、壊れても普段の実行では分からない。製品の振る舞いを見る既存のエンジン・表には
/// テストの道具の失敗の経路を流す行が無いため、部品の自己検査として単独のクラスに置く。
/// </para>
/// <para>
/// 失敗は、閉じたポートへの接続で起こす。サーバーの中の記録の項目は <see cref="SqlServerDatabaseCreationContainerTests"/> が見る。
/// </para>
/// </remarks>
[Trait("Category", "Integration")]
public sealed class SqlServerDatabaseCreationTests
{
    /// <summary>接続文字列のパスワード（記録に出てはいけない値）</summary>
    private const string Password = "Probe-Only-1";

    /// <summary>読めない項目が投げる例外の文（記録に出てはいけない値）</summary>
    private const string ProbeError = "probe error text";

    /// <summary>記録の書き先</summary>
    public enum Destination
    {
        /// <summary>流れているテストの出力</summary>
        Test,

        /// <summary>テストの外（テストの文脈の無い呼び出し）</summary>
        NoTest,

        /// <summary>終わったテストの出力（書くと例外になる）</summary>
        FinishedTest,
    }

    /// <summary>記録は書き先に 1 回だけ書かれ、読めない項目はほかの項目を止めず、パスワードと接続文字列を載せない</summary>
    [Theory(DisplayName = "SQL Server のデータベースの作成の失敗：記録を書き、元の例外を投げる")]
    [InlineData(Destination.Test)]
    [InlineData(Destination.NoTest)]
    [InlineData(Destination.FinishedTest)]
    public async Task Failure_IsReportedOnceAndRethrown(Destination destination)
    {
        await using var closed = ReservedClosedPort.Reserve();
        using var outside = new StringWriter();
        var connectionString = ConnectionStringFor(closed);
        var creation = new SqlServerDatabaseCreation(
            connectionString,
            [
                new("throws", _ => throw new InvalidOperationException(ProbeError)),
                new("never ends", _ => new TaskCompletionSource<string>().Task),
                new("secrets", _ => Task.FromResult($"<{Password}><{connectionString}>")),
                new("empty", _ => Task.FromResult("\n")),
                new("readable", _ => Task.FromResult("read value")),
            ]
        )
        {
            Limit = TimeSpan.FromMilliseconds(200),
            Outside = outside,
        };

        if (destination == Destination.FinishedTest)
        {
            creation = creation with { TestOutput = () => new FinishedTestOutput() };
        }

        var exception =
            destination == Destination.NoTest
                ? await CreateWithoutTestContextAsync(creation)
                : await CreateAsync(creation, TestContext.Current.CancellationToken);

        ShouldBeOriginal(exception);
        var testOutput = TestContext.Current.TestOutputHelper!.Output;
        var (written, other) =
            destination == Destination.Test
                ? (testOutput, outside.ToString())
                : (outside.ToString(), testOutput);
        other.Should().BeEmpty();
        written.Split("[SqlServerDatabaseCreation]").Should().HaveCount(2, "記録は 1 回だけ書く");
        written.Should().Contain("failed to create probe");
        written.Should().Contain($"error {exception.Number}, state {exception.State}");
        written.Should().Contain(exception.Message);
        written.Should().Contain("could not be collected: InvalidOperationException");
        written.Should().Contain("could not be collected: TaskCanceledException");
        written.Should().Contain("<***><***>");
        written.Should().Contain("(none)");
        written.Should().Contain("read value");
        written.Should().NotContain(ProbeError);
        written.Should().NotContain(Password);
        written.Should().NotContain($"{closed.Port}");
    }

    /// <summary>書き先が壊れていても、元の例外を投げる</summary>
    [Fact(
        DisplayName = "SQL Server のデータベースの作成の失敗：記録を書けなくても、元の例外を投げる"
    )]
    public async Task BrokenDestination_DoesNotHideOriginal()
    {
        await using var closed = ReservedClosedPort.Reserve();
        var disposed = new StringWriter();
        await disposed.DisposeAsync();
        var creation = new SqlServerDatabaseCreation(ConnectionStringFor(closed), [])
        {
            Outside = disposed,
            TestOutput = () => null,
        };

        ShouldBeOriginal(await CreateAsync(creation, TestContext.Current.CancellationToken));
    }

    /// <summary>項目を集めるのは決まった件数の失敗までで、後の失敗は返ったエラーだけを書く</summary>
    [Fact(
        DisplayName = "SQL Server のデータベースの作成の失敗：続けて失敗すると、項目を集めずにエラーだけを書く"
    )]
    public async Task RepeatedFailures_StopCollectingItems()
    {
        await using var closed = ReservedClosedPort.Reserve();
        using var outside = new StringWriter();
        var reads = 0;
        var creation = new SqlServerDatabaseCreation(
            ConnectionStringFor(closed),
            [new("counted", _ => Task.FromResult($"read {Interlocked.Increment(ref reads)}"))]
        )
        {
            Outside = outside,
            TestOutput = () => null,
        };

        for (var i = 0; i <= SqlServerDatabaseCreation.FullReports; i++)
        {
            await CreateAsync(creation, TestContext.Current.CancellationToken);
        }

        var reports = outside.ToString().Split("[SqlServerDatabaseCreation]")[1..];
        reads.Should().Be(SqlServerDatabaseCreation.FullReports);
        reports.Should().HaveCount(SqlServerDatabaseCreation.FullReports + 1);
        reports.Should().OnlyContain(report => report.Contains("error "));
        reports[..^1].Should().NotContain(report => report.Contains("items omitted"));
        reports[^1].Should().Contain("server items omitted").And.NotContain("read ");
    }

    /// <summary>投げられた例外がドライバのもので、文がエラーの並びのままか</summary>
    internal static void ShouldBeOriginal(SqlException exception) =>
        exception
            .Message.Should()
            .Be(
                string.Join(
                    Environment.NewLine,
                    exception.Errors.Cast<SqlError>().Select(error => error.Message)
                )
            );

    /// <summary>作成を流し、投げられた例外を返す</summary>
    private static async Task<SqlException> CreateAsync(
        SqlServerDatabaseCreation creation,
        CancellationToken ct
    ) =>
        (
            await FluentActions
                .Awaiting(() => creation.CreateAsync("probe", null, null, ct))
                .Should()
                .ThrowExactlyAsync<SqlException>()
        ).Which;

    /// <summary>テストの文脈を引き継がないスレッドで作成を流す</summary>
    private static Task<SqlException> CreateWithoutTestContextAsync(
        SqlServerDatabaseCreation creation
    )
    {
        using (ExecutionContext.SuppressFlow())
        {
            return Task.Run(() => CreateAsync(creation, CancellationToken.None));
        }
    }

    /// <summary>閉じたポートへの接続文字列</summary>
    private static string ConnectionStringFor(ReservedClosedPort closed) =>
        new SqlConnectionStringBuilder
        {
            DataSource = $"127.0.0.1,{closed.Port}",
            UserID = "sa",
            Password = Password,
            ConnectTimeout = 1,
            Pooling = false,
        }.ConnectionString;

    /// <summary>終わったテストの出力（xunit と同じく、書くと例外になる）</summary>
    private sealed class FinishedTestOutput : ITestOutputHelper
    {
        public string Output => string.Empty;

        public void Write(string message) => throw Finished();

        public void Write(string format, params object[] args) => throw Finished();

        public void WriteLine(string message) => throw Finished();

        public void WriteLine(string format, params object[] args) => throw Finished();

        private static InvalidOperationException Finished() =>
            new("There is no currently active test.");
    }
}

/// <summary>
/// 実コンテナで起こした作成の失敗の記録に、サーバーの中の原因が載ることを検証するテストクラス
/// </summary>
/// <remarks>
/// 項目の読み取り（エラーログ・空き・サーバーの版）は、コンテナの中のファイルと道具の名前に依るので、偽のサーバーでは確かめられない。
/// 単独のクラスに置く理由は <see cref="SqlServerDatabaseCreationTests"/> と同じ。
/// </remarks>
[Collection(SqlServerContainerCollection.Name)]
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
public sealed class SqlServerDatabaseCreationContainerTests(SqlServerContainerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>作れないフォルダへの作成は、サーバーが返したエラーの全部と、全項目の値が載る</summary>
    /// <remarks>サーバーは、書ける場所の下なら無いフォルダを作るので、書けないルートの直下を指す。</remarks>
    [Fact(
        DisplayName = "[Integration] SQL Server のデータベースの作成の失敗：作れないフォルダは、返ったエラーの全部と全項目が記録に載る"
    )]
    public async Task UnwritableFolder_ReportsAllErrorsAndItems()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        var (exception, report) = await FailAsync(
            "quicker_unwritable_folder",
            new("/quicker-none/d.mdf", "/quicker-none/l.ldf", 8)
        );

        exception.Errors.Cast<SqlError>().Select(error => error.Number).Should().Equal(5123, 1802);
        report.Should().Contain("error 5123, ").And.Contain("error 1802, ");
        report.Should().NotContain("could not be collected");
        report.Should().NotContain("No such file").And.NotContain("not found");
        // 17053 の行は、同じコンテナの前の失敗しだいで有ることも無いこともある
        Items(report)
            .Where(item => item.Label != ErrorLogCause)
            .Should()
            .HaveCount(8)
            .And.NotContain(item => item.Value == "(none)");
    }

    /// <summary>ファイルの中身を埋める途中の失敗は、クライアントに届かない原因（17053）がエラーログから載り、作りかけのファイルが残らない</summary>
    /// <remarks>コンテナの <c>/dev/shm</c>（64 MB）に、合わせて 80 MB のファイルを作らせて空きを使い切る。</remarks>
    [Fact(
        DisplayName = "[Integration] SQL Server のデータベースの作成の失敗：ファイルを埋める途中の失敗は、エラーログの原因が記録に載る"
    )]
    public async Task FailureWhileFillingFiles_ReportsErrorLogCause()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        var (exception, report) = await FailAsync(
            "quicker_filling",
            new("/dev/shm/quicker_filling.mdf", "/dev/shm/quicker_filling.ldf", 40)
        );

        exception.Errors.Cast<SqlError>().Select(error => error.Number).Should().Contain(1802);
        Items(report)
            .Single(item => item.Label == ErrorLogCause)
            .Value.Should()
            .Contain("Error: 17053")
            .And.Contain("ZeroFile");
        (await fixture.ExecuteShellAsync("ls /dev/shm | grep quicker_filling", Ct))
            .Should()
            .BeEmpty();
    }

    /// <summary>テストが取り消した作成は、記録しない</summary>
    /// <remarks>
    /// ほかの接続が <c>model</c> を使っている間、サーバーは作成を待たせる。待っている間に取り消すと、ドライバは取り消しを
    /// <see cref="SqlException"/> で返す。
    /// </remarks>
    [Fact(
        DisplayName = "[Integration] SQL Server のデータベースの作成の失敗：待っている間の取り消しは記録しない"
    )]
    public async Task Cancellation_IsNotReported()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        await using var holder = await fixture.OpenConnectionAsync(Ct);
        await holder.ChangeDatabaseAsync("model", Ct);
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        canceled.CancelAfter(TimeSpan.FromMilliseconds(300));

        await FluentActions
            .Awaiting(() => fixture.CreateDatabaseAsync("quicker_canceled", ct: canceled.Token))
            .Should()
            .ThrowExactlyAsync<SqlException>();

        TestContext.Current.TestOutputHelper!.Output.Should().BeEmpty();
        // 接続はプールへ戻るので、model を掴んだままにしない
        await holder.ChangeDatabaseAsync("master", Ct);
    }

    /// <summary>エラーログの原因の行の項目の見出し</summary>
    private const string ErrorLogCause = "errorlog: 17053";

    /// <summary>記録の項目（見出しと値）</summary>
    private static List<(string Label, string Value)> Items(string report) =>
        [
            .. report
                .ReplaceLineEndings("\n")
                .Split("\n-- ")
                .Skip(1)
                .Select(item => item.Split('\n', 2))
                .Select(parts => (parts[0], parts[1].Trim())),
        ];

    /// <summary>作成を失敗させ、例外と記録を返す（データベースが残らないこと・元の例外のままであること・秘密が出ないことも見る）</summary>
    private async Task<(SqlException Exception, string Report)> FailAsync(
        string database,
        SqlServerDatabaseFiles files
    )
    {
        var exception = (
            await FluentActions
                .Awaiting(() =>
                    fixture.NewDatabaseCreation().CreateAsync(database, null, files, Ct)
                )
                .Should()
                .ThrowExactlyAsync<SqlException>()
        ).Which;
        var report = TestContext.Current.TestOutputHelper!.Output;
        var connection = new SqlConnectionStringBuilder(fixture.ConnectionString);

        SqlServerDatabaseCreationTests.ShouldBeOriginal(exception);
        (await fixture.DatabaseExistsAsync(database, Ct)).Should().BeFalse();
        report.Should().NotContain(connection.Password).And.NotContain(connection.DataSource);

        return (exception, report);
    }
}
