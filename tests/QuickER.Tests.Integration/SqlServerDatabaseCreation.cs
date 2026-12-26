using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Xunit;

namespace QuickER.Tests.Integration;

/// <summary>データベースのファイルの置き場所と大きさ（省くと SQL Server の既定の場所と大きさ）</summary>
/// <param name="DataPath">データのファイルのコンテナの中のパス</param>
/// <param name="LogPath">ログのファイルのコンテナの中のパス</param>
/// <param name="SizeMegabytes">2 つのファイルそれぞれの最初の大きさ（MB）</param>
internal sealed record SqlServerDatabaseFiles(string DataPath, string LogPath, int SizeMegabytes);

/// <summary>作成に失敗したときに集める記録の 1 項目</summary>
/// <param name="Label">見出し</param>
/// <param name="ReadAsync">値を読む処理</param>
internal sealed record SqlServerFailureProbe(
    string Label,
    Func<CancellationToken, Task<string>> ReadAsync
);

/// <summary>SQL Server のテスト用のデータベースを作る唯一の入口（失敗したときだけ記録を集めて出力へ書く）</summary>
/// <remarks>
/// <para>
/// テストは <see cref="SqlServerContainerFixture.CreateDatabaseAsync"/> から使う。<c>CREATE DATABASE</c> をほかの場所に書かないことは
/// SourceRuleTests の規則 <c>sqlserver-create-database-entry</c> が固定する。
/// </para>
/// <para>
/// ファイルの中身を埋める書き込みの途中で失敗すると、クライアントには 1802 だけが届き、原因（17053 と OS のエラー）はサーバーの
/// エラーログにしか残らない。コンテナはテストの終わりに消えるので、失敗したその場で集める。
/// </para>
/// <para>
/// 元の例外はそのまま投げ直す。例外の型と文を結果として比べるテストがあるので、包まず、文にも足さない。
/// </para>
/// <para>
/// 項目を集めるのは、この入口で <see cref="FullReports"/> 件目の失敗まで。サーバーごと止まると、同じコンテナのテストが何百件も続けて失敗し、
/// 1 件ごとに <see cref="Limit"/> まで待つと CI のジョブの上限を超えるため、それより後は返ったエラーだけを書く。
/// </para>
/// <para>
/// 接続プールの空きを待つ時間切れ（<see cref="InvalidOperationException"/>）は記録しない。クライアントの側の詰まりで、例外の文が原因を言い切り、
/// サーバーの中の項目には何も残らない。
/// </para>
/// </remarks>
/// <param name="ConnectionString">サーバーの接続文字列</param>
/// <param name="Probes">失敗したときに集める項目</param>
internal sealed record SqlServerDatabaseCreation(
    string ConnectionString,
    IReadOnlyList<SqlServerFailureProbe> Probes
)
{
    /// <summary>項目まで集める失敗の件数</summary>
    internal const int FullReports = 3;

    /// <summary>この入口で起きた失敗の件数</summary>
    private int _failures;

    /// <summary>項目を集め終わるまでの上限（テストの取り消しとは別に数える）</summary>
    public TimeSpan Limit { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>テストの出力が無いとき（フィクスチャの初期化など）の書き先</summary>
    /// <remarks>標準出力は、実行が失敗したときに実行器の要約へ載る。</remarks>
    public TextWriter Outside { get; init; } = Console.Out;

    /// <summary>いま流れているテストの出力（テストの外なら null）</summary>
    public Func<ITestOutputHelper?> TestOutput { get; init; } =
        () => TestContext.Current.TestOutputHelper;

    /// <summary>データベースを作る</summary>
    /// <param name="database">データベースの名前</param>
    /// <param name="collation">照合順序（省くとサーバーの既定）</param>
    /// <param name="files">ファイルの置き場所と大きさ（省くとサーバーの既定）</param>
    /// <param name="ct">取り消し</param>
    /// <exception cref="SqlException">作成に失敗した（記録を書いた後に、元の例外をそのまま投げ直す）</exception>
    public async Task CreateAsync(
        string database,
        string? collation,
        SqlServerDatabaseFiles? files,
        CancellationToken ct
    )
    {
        var sql = new StringBuilder($"CREATE DATABASE [{database}]");

        if (files is not null)
        {
            sql.Append(
                CultureInfo.InvariantCulture,
                $" ON (NAME = data, FILENAME = '{files.DataPath}', SIZE = {files.SizeMegabytes}MB)"
            );
            sql.Append(
                CultureInfo.InvariantCulture,
                $" LOG ON (NAME = log, FILENAME = '{files.LogPath}', SIZE = {files.SizeMegabytes}MB)"
            );
        }

        if (collation is not null)
        {
            sql.Append(CultureInfo.InvariantCulture, $" COLLATE {collation}");
        }

        try
        {
            await using var connection = new SqlConnection(ConnectionString);
            await connection.OpenAsync(ct).ConfigureAwait(false);
            await using var command = new SqlCommand(sql.ToString(), connection);
            await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        catch (SqlException e) when (!ct.IsCancellationRequested)
        {
            await ReportAsync(database, e).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>記録を集めて書く</summary>
    private async Task ReportAsync(string database, SqlException exception)
    {
        try
        {
            Write(await BuildReportAsync(database, exception).ConfigureAwait(false));
        }
        catch (Exception)
        {
            // 書き先そのものが壊れていても、呼び出し側には元の例外を届ける
        }
    }

    /// <summary>記録の本文を組む（項目は、失敗の時点に近い値を取るため同時に読む）</summary>
    private async Task<string> BuildReportAsync(string database, SqlException exception)
    {
        var collects = Interlocked.Increment(ref _failures) <= FullReports;
        var probes = collects ? Probes : [];
        using var limit = new CancellationTokenSource(Limit);
        var values = await Task.WhenAll(probes.Select(probe => ReadAsync(probe, limit.Token)))
            .ConfigureAwait(false);

        var report = new StringBuilder();
        report.AppendLine(
            CultureInfo.InvariantCulture,
            $"[SqlServerDatabaseCreation] {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff}Z failed to create {database}"
        );

        foreach (SqlError error in exception.Errors)
        {
            report.AppendLine(
                CultureInfo.InvariantCulture,
                $"error {error.Number}, state {error.State}, class {error.Class}: {error.Message}"
            );
        }

        foreach (var (probe, value) in probes.Zip(values))
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"-- {probe.Label}");
            report.AppendLine(value);
        }

        if (!collects)
        {
            report.AppendLine(
                CultureInfo.InvariantCulture,
                $"-- server items omitted: already reported for the first {FullReports} failures"
            );
        }

        return Mask(report.ToString());
    }

    /// <summary>項目を 1 つ読む（空なら空の印、読めなければ理由の例外の型を返す）</summary>
    private static async Task<string> ReadAsync(SqlServerFailureProbe probe, CancellationToken ct)
    {
        try
        {
            var value = await probe.ReadAsync(ct).WaitAsync(ct).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(value) ? "(none)" : value.TrimEnd();
        }
        catch (Exception e)
        {
            return $"could not be collected: {e.GetType().Name}";
        }
    }

    /// <summary>接続文字列とパスワードを伏せる（CI のログは公開される）</summary>
    private string Mask(string report)
    {
        var password = new SqlConnectionStringBuilder(ConnectionString).Password;
        var masked = report.Replace(ConnectionString, "***", StringComparison.Ordinal);

        return password.Length == 0
            ? masked
            : masked.Replace(password, "***", StringComparison.Ordinal);
    }

    /// <summary>テストの出力へ書く（テストの外か、テストが終わった後なら <see cref="Outside"/> へ書く）</summary>
    private void Write(string report)
    {
        if (TestOutput() is { } output)
        {
            try
            {
                output.WriteLine(report);
                return;
            }
            catch (InvalidOperationException)
            {
                // 終わったテストの出力には書けない。下の書き先へ回す
            }
        }

        Outside.WriteLine(report);
    }
}
