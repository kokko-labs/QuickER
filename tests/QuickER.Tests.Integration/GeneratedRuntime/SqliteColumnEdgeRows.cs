using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>元の型が ulong の列挙</summary>
public enum EdgeFlags : ulong
{
    /// <summary>どのビットも立たない</summary>
    None = 0,

    /// <summary>long の最大値</summary>
    LongMax = long.MaxValue,

    /// <summary>最上位のビット（long の最大値の 1 つ上）</summary>
    Highest = 1UL << 63,

    /// <summary>全部のビット</summary>
    All = ulong.MaxValue,
}

/// <summary>端の値を持つ 1 行（生成物の型に依らない形）</summary>
/// <param name="Id">主キー（ulong）</param>
/// <param name="Amount">decimal の列</param>
/// <param name="WrappedAmount">decimal の列（値オブジェクトありの構成では値オブジェクト）</param>
/// <param name="Counter">ulong の列</param>
/// <param name="WrappedCounter">ulong の列（NULL 許容。値オブジェクトありの構成では値オブジェクト）</param>
/// <param name="Flags">元の型が ulong の列挙の列</param>
public sealed record EdgeRow(
    ulong Id,
    decimal Amount,
    decimal? WrappedAmount,
    ulong Counter,
    ulong? WrappedCounter,
    EdgeFlags Flags
);

/// <summary>SQLite の読む口を、生成物の型に依らずに流すアダプタ</summary>
public interface ISqliteColumnEdgeBackend
{
    /// <summary>1 行を、生成物か EF Core の追加で書く</summary>
    Task InsertAsync(EdgeRow row);

    /// <summary>読む口の名前と、その口で 1 行を読む手（どの口も同じ 1 行を読む）</summary>
    IReadOnlyList<(string Path, Func<Task<EdgeRow>> ReadAsync)> Paths(ulong id);

    /// <summary>1 行をグラフ保存し、After フックで <c>flags</c> の列だけを変える</summary>
    /// <param name="row">保存する行</param>
    /// <param name="stored">保存先にある行か（真なら読んだ行の更新、偽なら挿入）</param>
    /// <param name="flags">After フックが <c>flags</c> へ入れる値</param>
    Task SaveWithAfterHookAsync(EdgeRow row, bool stored, EdgeFlags flags);

    /// <summary>単一値（<c>ExecuteScalarSqlAsync</c>）</summary>
    Task<TResult?> ScalarAsync<TResult>(string sql);

    /// <summary>射影（<c>QueryProjectionBySqlAsync</c>）</summary>
    Task<IReadOnlyList<TResult>> ProjectAsync<TResult>(string sql);
}

/// <summary>
/// SQLite のどの口で読んでも、エンティティの列の値が <c>GetByIdAsync</c>（EF Core では DbSet）と同じになることの表
/// </summary>
/// <remarks>
/// <para>
/// SQLite は decimal の列を REAL で持ち、ulong を同じビットの long で持つ。エンティティの列はどちらも書いた型で読み戻し、
/// 列の型が分からない射影と単一値は、decimal を 15 桁に丸め、負の数を ulong にせずに断る。
/// </para>
/// </remarks>
public static class SqliteColumnEdgeRows
{
    /// <summary>表の DDL（decimal の列は REAL の親和性を持つ綴り）と、UPDATE の文が触った列の記録</summary>
    public const string Ddl = """
        CREATE TABLE "column_edges" (
            "id" INTEGER NOT NULL PRIMARY KEY,
            "amount" REAL NOT NULL,
            "wrapped_amount" REAL NULL,
            "counter" INTEGER NOT NULL,
            "wrapped_counter" INTEGER NULL,
            "flags" INTEGER NOT NULL
        );
        CREATE TABLE "edge_updates" ("kind" TEXT NOT NULL);
        CREATE TRIGGER "edge_values_updated"
            AFTER UPDATE OF "amount", "wrapped_amount", "counter", "wrapped_counter" ON "column_edges"
        BEGIN
            INSERT INTO "edge_updates" ("kind") VALUES ('values');
        END;
        CREATE TRIGGER "edge_flags_updated" AFTER UPDATE OF "flags" ON "column_edges"
        BEGIN
            INSERT INTO "edge_updates" ("kind") VALUES ('flags');
        END;
        """;

    /// <summary>生 SQL のエンティティ取得の口の名前</summary>
    public const string QueryBySqlPath = "QueryBySql";

    /// <summary>生 SQL のエンティティ取得の文</summary>
    public const string SelectAll = "SELECT * FROM \"column_edges\"";

    /// <summary>ulong の列へ書く値（名前から引く。long の範囲の端と、その外）</summary>
    /// <remarks>表の行を組むときに読むので、<see cref="Table"/> より前に置く。</remarks>
    public static IReadOnlyDictionary<string, ulong> UnsignedValues { get; } =
        new Dictionary<string, ulong>
        {
            ["zero"] = 0,
            ["long-max"] = long.MaxValue,
            ["beyond-long"] = (ulong)long.MaxValue + 1,
            ["ulong-max"] = ulong.MaxValue,
        };

    /// <summary>表</summary>
    public static ScenarioTable<Func<ISqliteColumnEdgeBackend, Task>> Table { get; } =
        new(
            "SqliteColumnEdge",
            [
                DecimalRow("one-digit", 0.1m, read: 0.1m),
                DecimalRow("fifteen-digits", 123456789012.345m, read: 123456789012.345m),
                DecimalRow("sixteen-digits", 12345678901234.56m, read: 12345678901234.561m),
                DecimalRow("seventeen-digits", 1234567890123456.8m, read: 1234567890123456.8m),
                DecimalRow(
                    "longer-than-round-trip",
                    -89682580614258.578m,
                    read: -89682580614258.578m
                ),
                .. UnsignedValues.Select(value => UnsignedRow(value.Key, value.Value)),
                AfterHookRow("insert", stored: false),
                AfterHookRow("update", stored: true),
                UnreadableDecimalRow("beyond-decimal", "1e300"),
                UnreadableDecimalRow("infinity", "9e999"),
                Row(
                    "null-columns",
                    "NULL の列は、どの口でも null に読む",
                    async backend =>
                    {
                        await backend.InsertAsync(new(1, 1m, null, 1, null, EdgeFlags.None));

                        foreach (var (path, readAsync) in backend.Paths(1))
                        {
                            var row = await readAsync();
                            row.WrappedAmount.Should().BeNull(path);
                            row.WrappedCounter.Should().BeNull(path);
                        }
                    }
                ),
                Row(
                    "projection-and-scalar-round-decimal",
                    "射影と単一値の decimal は、列でも集計でも 15 桁に丸める（エンティティの列との線引き）",
                    async backend =>
                    {
                        await backend.InsertAsync(
                            new(1, 1234567890123456.8m, null, 1, null, EdgeFlags.None)
                        );

                        foreach (var expression in new[] { "\"amount\"", "SUM(\"amount\")" })
                        {
                            var sql = $"SELECT {expression} FROM \"column_edges\"";
                            (await backend.ScalarAsync<decimal>(sql))
                                .Should()
                                .Be(1234567890123460m, expression);
                            (await backend.ProjectAsync<decimal>(sql))
                                .Should()
                                .Equal(1234567890123460m);
                        }
                    }
                ),
                Row(
                    "projection-and-scalar-refuse-negative-as-ulong",
                    "射影と単一値は、負の数を ulong にせず断る（引き算の負の答えが大きな数に化けない）",
                    async backend =>
                    {
                        var scalar = () => backend.ScalarAsync<ulong>("SELECT 1 - 2");
                        (
                            await scalar.Should().ThrowAsync<InvalidOperationException>()
                        ).WithInnerException<OverflowException>();
                        var projection = () => backend.ProjectAsync<ulong>("SELECT 1 - 2");
                        (
                            await projection.Should().ThrowAsync<InvalidOperationException>()
                        ).WithInnerException<OverflowException>();
                    }
                ),
            ]
        );

    /// <summary><see cref="UnsignedValues"/> の名前</summary>
    public static TheoryData<string> UnsignedNames() => [.. UnsignedValues.Keys];

    /// <summary>行の Id</summary>
    public static TheoryData<string> Ids() => [.. Table.Select(row => row.Id)];

    /// <summary>表の 1 行を流す</summary>
    /// <param name="backend">流す先</param>
    /// <param name="id">行の Id</param>
    public static Task RunAsync(ISqliteColumnEdgeBackend backend, string id) =>
        Table[id].Input(backend);

    /// <summary>decimal の値を書いて、全部の口で読む行</summary>
    /// <param name="name">値の名前</param>
    /// <param name="written">書く値</param>
    /// <param name="read">読む値（ドライバの <c>GetDecimal</c> が REAL を 17 桁で書いた値。16 桁の値は端数が付きうる）</param>
    private static ScenarioRow<Func<ISqliteColumnEdgeBackend, Task>> DecimalRow(
        string name,
        decimal written,
        decimal read
    ) =>
        Row(
            $"decimal-{name}",
            $"decimal の列へ書いた {written.ToString(CultureInfo.InvariantCulture)} は、どの口でも {read.ToString(CultureInfo.InvariantCulture)} と読む",
            async backend =>
            {
                var row = new EdgeRow(1, written, written, 1, 1, EdgeFlags.None);
                await backend.InsertAsync(row);
                await AssertEveryPathAsync(
                    backend,
                    row with
                    {
                        Amount = read,
                        WrappedAmount = read,
                    }
                );
            }
        );

    private static ScenarioRow<Func<ISqliteColumnEdgeBackend, Task>> UnsignedRow(
        string name,
        ulong value
    ) =>
        Row(
            $"ulong-{name}",
            $"ulong の {value.ToString(CultureInfo.InvariantCulture)} は、主キー・列・列挙のどれでも、どの口でも書いた値で読む",
            async backend =>
            {
                var written = new EdgeRow(value, 1m, 1m, value, value, (EdgeFlags)value);
                await backend.InsertAsync(written);
                await AssertEveryPathAsync(backend, written);
            }
        );

    /// <summary>端の値を持つ行の保存で、After フックがほかの列だけを変える行</summary>
    /// <param name="name">行の名前</param>
    /// <param name="stored">保存先にある行の更新か（偽なら挿入）</param>
    private static ScenarioRow<Func<ISqliteColumnEdgeBackend, Task>> AfterHookRow(
        string name,
        bool stored
    ) =>
        Row(
            $"after-hook-edits-another-column-{name}",
            "15 桁を超える decimal と long を超える ulong を持つ行の保存で After フックがほかの列だけを変えると、その列だけをもう 1 度書く（変えていない端の値を「変わった」と読まない）",
            async backend =>
            {
                var row = new EdgeRow(
                    ulong.MaxValue,
                    1234567890123456.8m,
                    12345678901234.56m,
                    ulong.MaxValue,
                    1UL << 63,
                    EdgeFlags.None
                );

                if (stored)
                {
                    await backend.InsertAsync(row);
                }

                await backend.SaveWithAfterHookAsync(row, stored, EdgeFlags.All);

                // 更新の保存は、行の全部の列を書く 1 文が先に付く
                (await CountAsync("values"))
                    .Should()
                    .Be(stored ? 1 : 0);
                (await CountAsync("flags")).Should().Be(stored ? 2 : 1);
                await AssertEveryPathAsync(
                    backend,
                    row with
                    {
                        WrappedAmount = 12345678901234.561m,
                        Flags = EdgeFlags.All,
                    }
                );

                Task<int> CountAsync(string kind) =>
                    backend.ScalarAsync<int>(
                        $"SELECT COUNT(*) FROM \"edge_updates\" WHERE \"kind\" = '{kind}'"
                    );
            }
        ) with
        {
            Tag = RowTag.Ledger("m7-hook-edits-written-row"),
        };

    /// <summary>decimal に入らない実数を持つ列を、全部の口で読む行</summary>
    /// <param name="name">値の名前</param>
    /// <param name="literal">SQLite の実数のリテラル</param>
    private static ScenarioRow<Func<ISqliteColumnEdgeBackend, Task>> UnreadableDecimalRow(
        string name,
        string literal
    ) =>
        Row(
            $"decimal-{name}-is-refused",
            $"decimal に入らない実数（{literal}）を持つ decimal の列は、どの口でも断り、生 SQL の取得は変換の失敗として断る",
            async backend =>
            {
                await backend.InsertAsync(new(1, 1m, 1m, 1, null, EdgeFlags.None));

                foreach (var column in new[] { "wrapped_amount", "amount" })
                {
                    // 実行の口を持たないアダプタなので、RETURNING で 1 行を返す更新を単一値の口で流す
                    await backend.ScalarAsync<int>(
                        $"UPDATE \"column_edges\" SET \"{column}\" = {literal} RETURNING 1"
                    );

                    foreach (var (path, readAsync) in backend.Paths(1))
                    {
                        var read = async () => await readAsync();
                        var failure = (await read.Should().ThrowAsync<Exception>(path)).Which;

                        if (path == QueryBySqlPath)
                        {
                            failure.Should().BeOfType<InvalidOperationException>(column);
                        }
                    }
                }
            }
        );

    private static async Task AssertEveryPathAsync(ISqliteColumnEdgeBackend backend, EdgeRow row)
    {
        var paths = backend.Paths(row.Id);
        paths.Should().HaveCountGreaterThan(1);

        foreach (var (path, readAsync) in paths)
        {
            (await readAsync()).Should().Be(row, path);
        }
    }

    private static ScenarioRow<Func<ISqliteColumnEdgeBackend, Task>> Row(
        string id,
        string description,
        Func<ISqliteColumnEdgeBackend, Task> run
    ) => new(id, null, description, run);
}
