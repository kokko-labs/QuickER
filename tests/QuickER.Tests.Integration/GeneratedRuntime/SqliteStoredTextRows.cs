using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;
using QuickER.Tests.TestSupport.ValuePools;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>読んだ 1 行（生成物の型に依らない形）</summary>
/// <param name="AtOffset">時差つきの日時の列</param>
/// <param name="Clock">経過時間の列</param>
public sealed record StoredTextRead(DateTimeOffset? AtOffset, TimeSpan? Clock);

/// <summary>文字列で保存された日時と経過時間を読む口を、生成物の型に依らずに流すアダプタ</summary>
public interface ISqliteStoredTextBackend
{
    /// <summary>エンティティの行を EF Core のプロバイダが読む口の名前（QuickER 版は空）</summary>
    IReadOnlySet<string> ProviderPaths { get; }

    /// <summary>文を流す</summary>
    Task ExecuteAsync(string sql);

    /// <summary>エンティティを読む口の名前と、全部の行を読む手</summary>
    IReadOnlyList<(string Path, Func<Task<IReadOnlyList<StoredTextRead>>> ReadAsync)> Paths();

    /// <summary>射影（<c>QueryProjectionBySqlAsync</c>）</summary>
    Task<IReadOnlyList<TResult>> ProjectAsync<TResult>(string sql);

    /// <summary>単一値（<c>ExecuteScalarSqlAsync</c>）</summary>
    Task<TResult?> ScalarAsync<TResult>(string sql);

    /// <summary>時差つきの日時の列が値と等しい行を、式で引いた数</summary>
    Task<int> CountByOffsetAsync(DateTimeOffset value);
}

/// <summary>SQLite の列に文字列で保存された日時と経過時間を、どの口でも同じ値に読む（読めない文字はどの口でも断る）ことの表</summary>
/// <remarks>
/// <para>
/// SQLite は日時と経過時間を文字列で持つ。生成物でない物（SQLite の関数・ほかのツール）が書いた行は、時差の無い日時や、24 時以上の
/// 時刻を持ちうる。文字列の形と読む値は、値の変換の表と同じ値のプール <see cref="StoredTextForms"/> から引く。
/// </para>
/// <para>
/// 時差の無い日時は UTC とみなす。SQLite の <c>CURRENT_TIMESTAMP</c> と <c>datetime()</c> が UTC を時差なしで書き、EF Core の
/// SQLite プロバイダも UTC と読む。
/// </para>
/// <para>
/// 機械の時間帯で答えが変わらないことを見るので、受け皿は UTC でない 2 つの時間帯（<see cref="Zones"/>）で流す。
/// </para>
/// </remarks>
public static class SqliteStoredTextRows
{
    /// <summary>流すローカルの時間帯の時差</summary>
    public static IReadOnlyDictionary<string, TimeSpan> Zones { get; } =
        new Dictionary<string, TimeSpan>(StringComparer.Ordinal)
        {
            ["+09:00"] = new(9, 0, 0),
            ["-03:30"] = -new TimeSpan(3, 30, 0),
        };

    /// <summary>表</summary>
    public static ScenarioTable<Func<ISqliteStoredTextBackend, Task>> Table { get; } =
        new(
            "SqliteStoredText",
            [
                .. StoredTextForms.DateTimeOffsets.Select(form =>
                    Row(
                        $"offset-{form.Name}",
                        $"時差つきの日時の列の文字列「{form.Text}」（{form.Why}）",
                        backend =>
                            ReadEverywhereAsync(
                                backend,
                                "at_offset",
                                form.Text,
                                form.With(TimeSpan.Zero),
                                form.With(TimeSpan.Zero),
                                row => row.AtOffset
                            )
                    )
                ),
                .. StoredTextForms.TimeSpans.Select(form =>
                    Row(
                        $"span-{form.Name}",
                        $"経過時間の列の文字列「{form.Text}」（{form.Why}）",
                        backend =>
                            ReadEverywhereAsync(
                                backend,
                                "clock",
                                form.Text,
                                IsStoredAsNumber(form.Text) ? null : form.Value,
                                form.Value ?? form.DotNetReading,
                                row => row.Clock
                            )
                    )
                ),
                Row(
                    "offset-missing-read-value-does-not-find-its-row",
                    "時差なしで保存された列は、読んだ値を条件にしても当たらない（条件は時差つきの文字列で比べる）",
                    async backend =>
                    {
                        await InsertAsync(backend, 1, "at_offset", "2024-01-15 10:00:00");
                        var read = (await backend.Paths()[0].ReadAsync()).Single().AtOffset!.Value;
                        (await backend.CountByOffsetAsync(read)).Should().Be(0);
                    }
                ),
                Row(
                    "offset-stored-read-value-finds-its-row",
                    "時差つきで保存された列は、読んだ値を条件にすると当たる",
                    async backend =>
                    {
                        await InsertAsync(backend, 1, "at_offset", "2024-01-15 10:00:00+09:00");
                        var read = (await backend.Paths()[0].ReadAsync()).Single().AtOffset!.Value;
                        (await backend.CountByOffsetAsync(read)).Should().Be(1);
                    }
                ),
            ]
        );

    /// <summary>行の Id × 時間帯</summary>
    public static TheoryData<string, string> Cases()
    {
        var cases = new TheoryData<string, string>();

        foreach (var row in Table)
        {
            foreach (var zone in Zones.Keys)
            {
                cases.Add(row.Id, zone);
            }
        }

        return cases;
    }

    /// <summary>列に文字列を置き、全部の口で読む（食い違いは全部の口の分をまとめて出す）</summary>
    /// <param name="backend">流す先</param>
    /// <param name="column">列</param>
    /// <param name="text">置く文字列</param>
    /// <param name="expected">生成物が読む口の値（断るなら null）</param>
    /// <param name="provider">EF Core のプロバイダが読む口の値（断るなら null）</param>
    /// <param name="select">読んだ行から列の値を取る</param>
    private static async Task ReadEverywhereAsync<TValue>(
        ISqliteStoredTextBackend backend,
        string column,
        string text,
        TValue? expected,
        TValue? provider,
        Func<StoredTextRead, TValue?> select
    )
        where TValue : struct
    {
        await InsertAsync(backend, 1, column, text);
        var sql = $"SELECT \"{column}\" FROM \"probes\"";
        var problems = new List<string>();

        foreach (var (path, readAsync) in backend.Paths())
        {
            await CheckAsync(
                path,
                backend.ProviderPaths.Contains(path) ? provider : expected,
                async () => select((await readAsync()).Single())
            );
        }

        await CheckAsync(
            "QueryProjectionBySql",
            expected,
            async () => (await backend.ProjectAsync<TValue>(sql)).Single()
        );
        await CheckAsync(
            "ExecuteScalarSql",
            expected,
            async () => await backend.ScalarAsync<TValue>(sql)
        );

        string.Join(Environment.NewLine, problems).Should().BeEmpty($"「{text}」の答え");

        async Task CheckAsync(string path, TValue? value, Func<Task<TValue?>> readAsync)
        {
            string actual;

            try
            {
                actual = Show(await readAsync());
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                actual = Show(null);
                TestContext.Current.TestOutputHelper?.WriteLine(
                    $"{path}: {exception.GetType().Name}: {exception.Message} <- {exception.InnerException?.GetType().Name}: {exception.InnerException?.Message}"
                );
            }

            if (actual != Show(value))
            {
                problems.Add($"{path}：期待 {Show(value)}・実際 {actual}");
            }
        }

        static string Show(TValue? value) =>
            value switch
            {
                null => "断る",
                TimeSpan span => span.ToString("c", CultureInfo.InvariantCulture),
                DateTimeOffset offset => offset.ToString("O", CultureInfo.InvariantCulture),
                _ => value.ToString()!,
            };
    }

    /// <summary>列が、置いた文字列を整数で保存するか（<c>time</c> と宣言した列は数値の親和性を持つ）</summary>
    /// <remarks>
    /// 生成物の読む口は、数を経過時間に読まずに断る。EF Core のプロバイダは日の数と読む。
    /// </remarks>
    private static bool IsStoredAsNumber(string text) => text.All(char.IsAsciiDigit);

    private static Task InsertAsync(
        ISqliteStoredTextBackend backend,
        int id,
        string column,
        string text
    ) =>
        backend.ExecuteAsync(
            string.Create(
                CultureInfo.InvariantCulture,
                $"INSERT INTO \"probes\" (\"probe_id\", \"is_active\", \"{column}\") VALUES ({id}, 1, '{text}')"
            )
        );

    private static ScenarioRow<Func<ISqliteStoredTextBackend, Task>> Row(
        string id,
        string description,
        Func<ISqliteStoredTextBackend, Task> run
    ) =>
        new(id, null, description, run)
        {
            Tag = RowTag.Ledger(
                id.StartsWith("offset-", StringComparison.Ordinal)
                    ? "sqlite-offset-text-without-offset"
                    : "sqlite-span-text-beyond-day"
            ),
        };
}
