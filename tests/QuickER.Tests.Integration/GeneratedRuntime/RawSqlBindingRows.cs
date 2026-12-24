using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AwesomeAssertions;
using Oracle.ManagedDataAccess.Client;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>生 SQL の表の行が SQL を組むための、方言ごとの綴り</summary>
/// <param name="Id">方言の名前</param>
/// <param name="Marker">引数の目印（<c>@</c> か、Oracle の <c>:</c>）</param>
/// <param name="QuoteOpen">識別子の引用の始まり</param>
/// <param name="QuoteClose">識別子の引用の終わり</param>
/// <param name="Types">値の型ごとの列の型</param>
public sealed record RawSqlDialect(
    string Id,
    string Marker,
    string QuoteOpen,
    string QuoteClose,
    RawSqlColumnTypes Types
)
{
    /// <summary>SQL Server</summary>
    public static readonly RawSqlDialect SqlServer = new(
        "sqlserver",
        "@",
        "[",
        "]",
        new(
            "nvarchar(50)",
            "int",
            "bigint",
            "decimal(10,2)",
            "float",
            "datetime2(3)",
            "varbinary(16)"
        )
    );

    /// <summary>SQLite</summary>
    public static readonly RawSqlDialect Sqlite = new(
        "sqlite",
        "@",
        "\"",
        "\"",
        new("TEXT", "INTEGER", "INTEGER", "DECIMAL(10,2)", "REAL", "TEXT", "BLOB")
    );

    /// <summary>PostgreSQL</summary>
    public static readonly RawSqlDialect PostgreSql = new(
        "postgresql",
        "@",
        "\"",
        "\"",
        new(
            "varchar(50)",
            "integer",
            "bigint",
            "numeric(10,2)",
            "double precision",
            "timestamp(3)",
            "bytea"
        )
    );

    /// <summary>MySQL</summary>
    public static readonly RawSqlDialect MySql = new(
        "mysql",
        "@",
        "`",
        "`",
        new(
            "varchar(50)",
            "int",
            "bigint",
            "decimal(10,2)",
            "double",
            "datetime(3)",
            "varbinary(16)"
        )
    );

    /// <summary>Oracle</summary>
    public static readonly RawSqlDialect Oracle = new(
        "oracle",
        ":",
        "\"",
        "\"",
        new(
            "VARCHAR2(50)",
            "NUMBER(10)",
            "NUMBER(19)",
            "NUMBER(10,2)",
            "BINARY_DOUBLE",
            "TIMESTAMP(3)",
            "RAW(16)"
        )
    );

    /// <summary>識別子を引用する</summary>
    /// <param name="identifier">引用する前の名前</param>
    public string Quote(string identifier) => $"{QuoteOpen}{identifier}{QuoteClose}";

    /// <summary>引数の名前を SQL に書く形にする</summary>
    /// <param name="name">引数の名前</param>
    public string Param(string name) => Marker + name;
}

/// <summary>値の型ごとの列の型（方言の綴り）</summary>
/// <param name="Text">文字列</param>
/// <param name="Int">32 ビットの整数</param>
/// <param name="Long">64 ビットの整数</param>
/// <param name="Decimal">小数 2 桁の decimal</param>
/// <param name="Double">倍精度</param>
/// <param name="DateTime">日時</param>
/// <param name="Binary">短いバイト列</param>
public sealed record RawSqlColumnTypes(
    string Text,
    string Int,
    string Long,
    string Decimal,
    string Double,
    string DateTime,
    string Binary
);

/// <summary>生 SQL のエンティティ取得で読んだ顧客</summary>
/// <param name="Id">顧客 ID</param>
/// <param name="Name">名前</param>
/// <param name="Balance">残高（NULL は null）</param>
/// <param name="IsUnchanged">行の状態が「変更なし」か</param>
public sealed record RawSqlCustomer(int Id, string Name, decimal? Balance, bool IsUnchanged);

/// <summary>生 SQL を、生成物の型に依らず全部の口から流すアダプタ</summary>
/// <remarks>
/// 生成物はフィクスチャごとに別の名前空間の型になるので、行の表はこの面だけを通して流す。シードは
/// 顧客 1=Alice（残高 100）・2=Bob（200）・3=Carol（50）と、注文 (10,顧客1,100)・(11,顧客1,50)・(12,顧客2,200)。
/// </remarks>
public interface IRawSqlBindingBackend
{
    /// <summary>流す先の方言</summary>
    RawSqlDialect Dialect { get; }

    /// <summary>保存先を空にして共通のシードを入れる</summary>
    Task ResetAndSeedAsync();

    /// <summary>エンティティ取得（<c>QueryBySqlAsync</c>）の顧客を返した順で返す</summary>
    Task<IReadOnlyList<RawSqlCustomer>> QueryCustomersAsync(string sql, object? parameters);

    /// <summary>Repository の口（<c>QueryBySqlAsync</c>）で読んだ顧客</summary>
    Task<IReadOnlyList<RawSqlCustomer>> QueryCustomersByRepositoryAsync(
        string sql,
        object? parameters
    );

    /// <summary>Repository の口（<c>ExecuteScalarSqlAsync</c>）の単一値</summary>
    Task<TResult?> ScalarByRepositoryAsync<TResult>(string sql, object? parameters);

    /// <summary>Repository の口（<c>ExecuteSqlAsync</c>）の影響行数</summary>
    Task<int> ExecuteByRepositoryAsync(string sql, object? parameters);

    /// <summary>射影（<c>QueryProjectionBySqlAsync</c>）</summary>
    Task<IReadOnlyList<TResult>> ProjectAsync<TResult>(string sql, object? parameters);

    /// <summary>名前の値オブジェクトへの単一値の射影の中身</summary>
    Task<IReadOnlyList<string>> ProjectNamesAsValueObjectsAsync(string sql);

    /// <summary>単一値（<c>ExecuteScalarSqlAsync</c>）</summary>
    Task<TResult?> ScalarAsync<TResult>(string sql, object? parameters);

    /// <summary>実行（<c>ExecuteSqlAsync</c>）の影響行数</summary>
    Task<int> ExecuteAsync(string sql, object? parameters);

    /// <summary>保存のフックの文脈の実行（<c>ISaveHookContext.ExecuteSqlAsync</c>）の影響行数（顧客 9 を保存した後に流す）</summary>
    Task<int> ExecuteInSaveHookAsync(string sql, object? parameters);

    /// <summary>引数 <c>v</c>（バイト列を包む値オブジェクト）と <c>id</c> を持つ引数のオブジェクト</summary>
    /// <param name="value">包む値（null は値オブジェクトそのものを null にする）</param>
    /// <param name="id">行の Id</param>
    object BinaryValueObjectArguments(byte[]? value, int id);
}

/// <summary>値の引数 <c>v</c> と行の Id の引数 <c>id</c>（SQL では <c>id</c> を先に書く行もあるので、宣言は値が先）</summary>
/// <typeparam name="T">値の宣言の型（null の値でも型が残る）</typeparam>
/// <param name="value">値</param>
/// <param name="id">行の Id</param>
public sealed class RawSqlValueArguments<T>(T value, int id)
{
    /// <summary>値</summary>
#pragma warning disable IDE1006 // 引数の名前は SQL に書く名前そのもの
    public T v { get; } = value;

    /// <summary>行の Id</summary>
    public int id { get; } = id;
#pragma warning restore IDE1006
}

/// <summary>生 SQL の表の行の入力</summary>
/// <param name="Dialects">流す方言（null は全方言）</param>
/// <param name="RunAsync">シードを入れた後の保存先に対して流す本体</param>
public sealed record RawSqlBindingCase(
    IReadOnlyList<RawSqlDialect>? Dialects,
    Func<IRawSqlBindingBackend, Task> RunAsync
);

/// <summary>
/// 生 SQL の引数の束縛と結果の読み取りの表（QuickER 版の SQL Server・SQLite と、EF Core 版の 5 方言が同じ行を流す）
/// </summary>
/// <remarks>
/// <para>
/// 行は引数の目印・引用・列の型を <see cref="RawSqlDialect"/> から組むので、方言ごとの写しを持たない。引数のオブジェクトの
/// 宣言の順と SQL に現れる順は、わざと逆にしてある（順に結ぶドライバの設定のままだと、値が黙って入れ替わる）。
/// </para>
/// <para>
/// 送るコマンドの形（文の書き換え・パラメータの名前と型）は、DB を使わない <see cref="RawSqlCommandRows"/> が見る。
/// </para>
/// </remarks>
public static class RawSqlBindingRows
{
    /// <summary>生 SQL の表</summary>
    public static ScenarioTable<RawSqlBindingCase> Table { get; } =
        new(
            "RawSqlBinding",
            [.. ReadRows(), .. ArgumentRows(), .. ListRows(), .. NullRows(), .. ShapeRows()]
        );

    // --- 結果の読み取り ---

    private static IEnumerable<ScenarioRow<RawSqlBindingCase>> ReadRows() =>
        [
            Row(
                "read-entity-restores-every-column",
                "エンティティ取得が全列を読み、値オブジェクトを復元し、行の状態を「変更なし」にする",
                async backend =>
                    (
                        await backend.QueryCustomersAsync(
                            $"SELECT * FROM {Customers(backend)} ORDER BY {Id(backend)}",
                            null
                        )
                    )
                        .Should()
                        .Equal(
                            new RawSqlCustomer(1, "Alice", 100m, true),
                            new RawSqlCustomer(2, "Bob", 200m, true),
                            new RawSqlCustomer(3, "Carol", 50m, true)
                        )
            ),
            Row(
                "read-projection-joins-and-sums",
                "結合と集計の結果を、列の別名で DTO へ写す",
                async backend =>
                {
                    var q = backend.Dialect;
                    var rows = await backend.ProjectAsync<RawSqlCustomerTotal>(
                        $"SELECT c.{q.Quote("name")} AS {q.Quote("Name")}, SUM(o.{q.Quote("amount")}) AS {q.Quote("Total")} "
                            + $"FROM {Customers(backend)} c JOIN {q.Quote("orders")} o ON o.{Id(backend)} = c.{Id(backend)} "
                            + $"GROUP BY c.{q.Quote("name")} ORDER BY c.{q.Quote("name")}",
                        null
                    );
                    rows.Select(row => (row.Name, row.Total))
                        .Should()
                        .Equal(("Alice", 150m), ("Bob", 200m));
                }
            ),
            Row(
                "read-projection-single-values",
                "先頭の列だけを、文字列と値オブジェクトの一覧で読む",
                async backend =>
                {
                    var sql =
                        $"SELECT {Name(backend)} FROM {Customers(backend)} ORDER BY {Id(backend)}";
                    (await backend.ProjectAsync<string>(sql, null))
                        .Should()
                        .Equal("Alice", "Bob", "Carol");
                    (await backend.ProjectNamesAsValueObjectsAsync(sql))
                        .Should()
                        .Equal("Alice", "Bob", "Carol");
                }
            ),
            Row(
                "read-scalar-converts-to-asked-type",
                "単一値を、ドライバの返す型に依らず頼んだ型で返す（件数を int・合計を decimal）",
                async backend =>
                {
                    (
                        await backend.ScalarAsync<int>(
                            $"SELECT COUNT(*) FROM {Customers(backend)}",
                            null
                        )
                    )
                        .Should()
                        .Be(3);
                    (
                        await backend.ScalarAsync<decimal>(
                            $"SELECT SUM({backend.Dialect.Quote("amount")}) FROM {backend.Dialect.Quote("orders")} WHERE {Id(backend)} = {P(backend, "id")}",
                            new { id = 1 }
                        )
                    )
                        .Should()
                        .Be(150m);
                }
            ),
        ];

    // --- 引数の順と名前 ---

    private static IEnumerable<ScenarioRow<RawSqlBindingCase>> ArgumentRows() =>
        [
            Row(
                "arguments-reversed-repository",
                "Repository の口（取得・単一値・実行）も、宣言の順が SQL に現れる順と逆の引数を名前で結ぶ",
                async backend =>
                {
                    var where =
                        $"WHERE {Balance(backend)} >= {P(backend, "low")} AND {Name(backend)} = {P(backend, "name")}";
                    var arguments = new { name = "Bob", low = 60m };
                    (
                        await backend.QueryCustomersByRepositoryAsync(
                            $"SELECT * FROM {Customers(backend)} {where}",
                            arguments
                        )
                    )
                        .Should()
                        .Equal(new RawSqlCustomer(2, "Bob", 200m, true));
                    (
                        await backend.ScalarByRepositoryAsync<int>(
                            $"SELECT COUNT(*) FROM {Customers(backend)} {where}",
                            arguments
                        )
                    )
                        .Should()
                        .Be(1);
                    (
                        await backend.ExecuteByRepositoryAsync(
                            UpdateBalance(backend),
                            new { min = 150m, v = 0m }
                        )
                    )
                        .Should()
                        .Be(1);
                    (await BalancesAsync(backend)).Should().Equal(100m, 0m, 50m);
                }
            ),
            Row(
                "arguments-bool-on-sqlserver",
                "真偽値の引数を bit の列へ書く",
                [RawSqlDialect.SqlServer],
                async backend =>
                {
                    (
                        await backend.ExecuteAsync(
                            "UPDATE [customers] SET [is_active] = @v WHERE [customer_id] = @id",
                            new RawSqlValueArguments<bool>(false, 2)
                        )
                    )
                        .Should()
                        .Be(1);
                    (
                        await backend.ProjectAsync<int>(
                            "SELECT [customer_id] FROM [customers] WHERE [is_active] = @v",
                            new { v = false }
                        )
                    )
                        .Should()
                        .Equal(2);
                }
            ),
            Row(
                "arguments-reversed-entity",
                "引数の宣言の順が SQL に現れる順と逆でも、エンティティ取得が名前で結ぶ",
                async backend =>
                    (
                        await backend.QueryCustomersAsync(
                            $"SELECT * FROM {Customers(backend)} WHERE {Balance(backend)} >= {P(backend, "low")} AND {Balance(backend)} <= {P(backend, "high")}",
                            new { high = 150m, low = 60m }
                        )
                    )
                        .Select(customer => customer.Id)
                        .Should()
                        .Equal(1)
            ),
            Row(
                "arguments-reversed-projection",
                "引数の宣言の順が SQL に現れる順と逆でも、射影が名前で結ぶ",
                async backend =>
                    (
                        await backend.ProjectAsync<string>(
                            $"SELECT {Name(backend)} FROM {Customers(backend)} WHERE {Balance(backend)} >= {P(backend, "low")} AND {Balance(backend)} <= {P(backend, "high")}",
                            new { high = 150m, low = 60m }
                        )
                    )
                        .Should()
                        .Equal("Alice")
            ),
            Row(
                "arguments-reversed-scalar",
                "引数の宣言の順が SQL に現れる順と逆でも、単一値が名前で結ぶ",
                async backend =>
                    (
                        await backend.ScalarAsync<int>(
                            $"SELECT COUNT(*) FROM {Customers(backend)} WHERE {Balance(backend)} >= {P(backend, "low")} AND {Balance(backend)} <= {P(backend, "high")}",
                            new { high = 150m, low = 60m }
                        )
                    )
                        .Should()
                        .Be(1)
            ),
            Row(
                "arguments-reversed-execute",
                "引数の宣言の順が SQL に現れる順と逆でも、更新が名前で結ぶ（値を入れ替えて別の行を書かない）",
                async backend =>
                {
                    (await backend.ExecuteAsync(UpdateBalance(backend), new { min = 150m, v = 0m }))
                        .Should()
                        .Be(1);
                    (await BalancesAsync(backend)).Should().Equal(100m, 0m, 50m);
                }
            ),
            Row(
                "arguments-reversed-save-hook",
                "引数の宣言の順が SQL に現れる順と逆でも、保存のフックの文脈の更新が名前で結ぶ",
                async backend =>
                {
                    (
                        await backend.ExecuteInSaveHookAsync(
                            UpdateBalance(backend),
                            new { min = 150m, v = 0m }
                        )
                    )
                        .Should()
                        .Be(1);
                    (await BalancesAsync(backend)).Take(3).Should().Equal(100m, 0m, 50m);
                }
            ),
            Row(
                "arguments-in-sql-order",
                "引数の宣言の順が SQL に現れる順と同じ（順に結んでも名前で結んでも同じ答えの対照）",
                async backend =>
                {
                    (await backend.ExecuteAsync(UpdateBalance(backend), new { v = 0m, min = 150m }))
                        .Should()
                        .Be(1);
                    (await BalancesAsync(backend)).Should().Equal(100m, 0m, 50m);
                }
            ),
            Row(
                "arguments-same-name-twice",
                "同じ名前を SQL に 2 回書いても 1 つの引数で足り、ほかの引数を挟んでも値がずれない",
                async backend =>
                {
                    (
                        await backend.QueryCustomersAsync(
                            $"SELECT * FROM {Customers(backend)} WHERE {Id(backend)} = {P(backend, "id")} OR {Id(backend)} = {P(backend, "id")} + 1 ORDER BY {Id(backend)}",
                            new { id = 1 }
                        )
                    )
                        .Select(customer => customer.Id)
                        .Should()
                        .Equal(1, 2);
                    (
                        await backend.QueryCustomersAsync(
                            $"SELECT * FROM {Customers(backend)} WHERE {Balance(backend)} >= {P(backend, "min")} AND {Id(backend)} <> {P(backend, "skip")} AND {Balance(backend)} <> {P(backend, "min")} + 100",
                            new { skip = 3, min = 100m }
                        )
                    )
                        .Select(customer => customer.Id)
                        .Should()
                        .Equal(1);
                }
            ),
            Row(
                "arguments-not-in-sql-are-ignored",
                "SQL に現れない引数は、どの方言でも無視する（引数の型を使い回せる）",
                async backend => (
                        await backend.QueryCustomersAsync(
                            $"SELECT * FROM {Customers(backend)} WHERE {Id(backend)} = {P(backend, "id")}",
                            new
                            {
                                unused = "x",
                                id = 2,
                                alsoUnused = 5,
                            }
                        )
                    ).Select(customer => customer.Id).Should().Equal(2)
            ),
            new(
                "arguments-quoted-placeholder-fails",
                null,
                "引用した名前の引数（:\"id\"）は読まないので渡らず、Oracle が例外で止める（黙って別の値で結ばない）",
                new RawSqlBindingCase(
                    [RawSqlDialect.Oracle],
                    async backend =>
                    {
                        var act = () =>
                            backend.QueryCustomersAsync(
                                $"SELECT * FROM {Customers(backend)} WHERE {Id(backend)} = :\"id\"",
                                new { id = 2 }
                            );
                        // ORA-01008：文の変数のどれかに値が結ばれていない
                        (await act.Should().ThrowAsync<OracleException>())
                            .Which.Number.Should()
                            .Be(1008);
                    }
                )
            ),
        ];

    // --- 一覧の展開 ---

    private static IEnumerable<ScenarioRow<RawSqlBindingCase>> ListRows() =>
        [
            Row(
                "list-expands-in-parentheses",
                "一覧の引数を IN の括弧の中へ展開し、宣言が先の単一の引数と値がずれない",
                async backend =>
                {
                    (
                        await backend.QueryCustomersAsync(
                            $"SELECT * FROM {Customers(backend)} WHERE {Id(backend)} IN ({P(backend, "ids")}) ORDER BY {Id(backend)}",
                            new { ids = new[] { 3, 1 } }
                        )
                    )
                        .Select(customer => customer.Id)
                        .Should()
                        .Equal(1, 3);
                    (
                        await backend.QueryCustomersAsync(
                            $"SELECT * FROM {Customers(backend)} WHERE {Id(backend)} IN ({P(backend, "ids")}) AND {Balance(backend)} >= {P(backend, "min")} ORDER BY {Id(backend)}",
                            new { min = 60m, ids = new[] { 1, 2, 3 } }
                        )
                    )
                        .Select(customer => customer.Id)
                        .Should()
                        .Equal(1, 2);
                }
            ),
            Row(
                "list-empty-matches-nothing",
                "空の一覧は NULL へ展開し、どの行にも一致しない",
                async backend =>
                    (
                        await backend.QueryCustomersAsync(
                            $"SELECT * FROM {Customers(backend)} WHERE {Id(backend)} IN ({P(backend, "ids")})",
                            new { ids = Array.Empty<int>() }
                        )
                    )
                        .Should()
                        .BeEmpty()
            ),
            Row(
                "list-names-do-not-collide",
                "展開の名前が、同じ名前の単一の引数（ids0）と、名前が重なるほかの一覧（ids1）とぶつからない",
                async backend => (
                        await backend.QueryCustomersAsync(
                            $"SELECT * FROM {Customers(backend)} WHERE ({Id(backend)} IN ({P(backend, "ids")}) OR {Id(backend)} = {P(backend, "ids0")}) AND {Id(backend)} NOT IN ({P(backend, "ids1")}) ORDER BY {Id(backend)}",
                            new
                            {
                                ids1 = new[] { 2 },
                                ids0 = 3,
                                ids = new[] { 1, 2 },
                            }
                        )
                    ).Select(customer => customer.Id).Should().Equal(1, 3)
            ),
            Row(
                "list-in-execute",
                "更新の一覧の引数も同じ規則で展開する",
                async backend =>
                {
                    (
                        await backend.ExecuteAsync(
                            $"UPDATE {Customers(backend)} SET {Balance(backend)} = {P(backend, "v")} WHERE {Id(backend)} IN ({P(backend, "ids")})",
                            new { ids = new[] { 1, 3 }, v = 7m }
                        )
                    )
                        .Should()
                        .Be(2);
                    (await BalancesAsync(backend)).Should().Equal(7m, 200m, 7m);
                }
            ),
            Row(
                "list-marker-in-literal-and-comment-on-oracle",
                "Oracle の一覧の目印は、文字列・引用識別子・コメントの中では置き換えない",
                [RawSqlDialect.Oracle],
                async backend =>
                    (
                        await backend.QueryCustomersAsync(
                            $"SELECT * FROM {Customers(backend)} /* :ids */ WHERE {Id(backend)} IN (:ids) AND ':ids' = q'[:ids]' AND 'it''s :ids' <> 'x' -- :ids\n ORDER BY {Id(backend)}",
                            new { ids = new[] { 1, 2 } }
                        )
                    )
                        .Select(customer => customer.Id)
                        .Should()
                        .Equal(1, 2)
            ),
        ];

    // --- null の値 ---

    private static IEnumerable<ScenarioRow<RawSqlBindingCase>> NullRows()
    {
        yield return NullRow<string?>("string", types => types.Text, "a");
        yield return NullRow<int?>("int", types => types.Int, 1);
        yield return NullRow<long?>("long", types => types.Long, 1L);
        yield return NullRow<decimal?>("decimal", types => types.Decimal, 1.5m);
        yield return NullRow<double?>("double", types => types.Double, 1.5);
        yield return NullRow<DateTime?>(
            "datetime",
            types => types.DateTime,
            new DateTime(2024, 1, 15, 12, 0, 0, DateTimeKind.Unspecified)
        );
        yield return NullRow<byte[]?>("binary", types => types.Binary, [1, 0]);

        yield return Row(
            "null-binary-value-object",
            "バイト列を包む値オブジェクトの null を、バイト列の列へ NULL として書く",
            async backend =>
            {
                await CreateValuesTableAsync(backend, backend.Dialect.Types.Binary);
                await backend.ExecuteAsync(
                    InsertValue(backend),
                    backend.BinaryValueObjectArguments([1, 0], 1)
                );
                (await CountNullsAsync(backend)).Should().Be(0);
                (
                    await backend.ExecuteAsync(
                        UpdateValue(backend),
                        backend.BinaryValueObjectArguments(null, 1)
                    )
                )
                    .Should()
                    .Be(1);
                (await CountNullsAsync(backend)).Should().Be(1);
            }
        );
        yield return Row(
            "null-binary-list-element",
            "バイト列の一覧に null の要素があっても、ほかの要素が一致する",
            async backend =>
            {
                await CreateValuesTableAsync(backend, backend.Dialect.Types.Binary);
                await backend.ExecuteAsync(
                    InsertValue(backend),
                    new RawSqlValueArguments<byte[]>([1, 0], 1)
                );
                (
                    await backend.ScalarAsync<int>(
                        $"SELECT COUNT(*) FROM raw_sql_values WHERE v IN ({P(backend, "list")})",
                        new { list = new byte[]?[] { null, [1, 0] } }
                    )
                )
                    .Should()
                    .Be(1);
            }
        );
        yield return Row(
            "null-into-every-sqlserver-type",
            "SQL Server のどの型の列へも、対応する C# の型の null を書ける",
            [RawSqlDialect.SqlServer],
            async backend =>
            {
                foreach (var type in SqlServerTextNullTypes)
                {
                    await AssertNullStoredAsync<string?>(backend, type, null);
                }

                foreach (var type in new[] { "money", "smallmoney", "numeric(5,1)" })
                {
                    await AssertNullStoredAsync<decimal?>(backend, type, null);
                }

                foreach (var type in new[] { "datetime", "smalldatetime", "date" })
                {
                    await AssertNullStoredAsync<DateTime?>(backend, type, null);
                }

                foreach (var type in new[] { "binary(4)", "varbinary(max)", "image" })
                {
                    await AssertNullStoredAsync<byte[]?>(backend, type, null);
                }

                await AssertNullStoredAsync<TimeSpan?>(backend, "time", null);
                await AssertNullStoredAsync<DateTimeOffset?>(backend, "datetimeoffset", null);
                await AssertNullStoredAsync<Guid?>(backend, "uniqueidentifier", null);
                await AssertNullStoredAsync<bool?>(backend, "bit", null);
                await AssertNullStoredAsync<float?>(backend, "real", null);
            }
        );
    }

    /// <summary>文字列の null を書く SQL Server の型</summary>
    private static string[] SqlServerTextNullTypes =>
        ["varchar(10)", "nchar(4)", "nvarchar(max)", "text", "ntext", "xml"];

    // --- 型の形と値の範囲 ---

    private static IEnumerable<ScenarioRow<RawSqlBindingCase>> ShapeRows() =>
        [
            Row(
                "shape-hidden-argument-uses-derived",
                "型を変えて隠した（new）引数のプロパティは、派生の側の値を渡す",
                async backend =>
                    (
                        await backend.QueryCustomersAsync(
                            $"SELECT * FROM {Customers(backend)} WHERE {Id(backend)} = {P(backend, "id")}",
                            new HidingArguments { id = 2 }
                        )
                    )
                        .Select(customer => customer.Id)
                        .Should()
                        .Equal(2)
            ),
            Row(
                "shape-overridden-argument",
                "上書き（override）した引数のプロパティは 1 つの引数になる（隠した形の対照）",
                async backend =>
                    (
                        await backend.QueryCustomersAsync(
                            $"SELECT * FROM {Customers(backend)} WHERE {Id(backend)} = {P(backend, "id")}",
                            new OverridingArguments()
                        )
                    )
                        .Select(customer => customer.Id)
                        .Should()
                        .Equal(2)
            ),
            Row(
                "shape-hidden-projection-fills-derived",
                "型を変えて隠した（new）射影のプロパティは、派生の側へ書き、基底は空のまま",
                async backend =>
                {
                    var row = (
                        await backend.ProjectAsync<HidingProjection>(
                            $"SELECT {Name(backend)} AS {backend.Dialect.Quote("Value")} FROM {Customers(backend)} WHERE {Id(backend)} = 1",
                            null
                        )
                    ).Single();
                    row.Value.Should().Be("Alice");
                    ((HiddenProjectionBase)row).Value.Should().BeNull();
                }
            ),
            DuplicateColumnRow(
                "entity-same-spelling",
                "同じ名前の列が 2 つある結果は、エンティティの列へ先に出た列を入れる",
                backend =>
                    ReadFirstCustomerAsync(
                        backend,
                        $"c.*, 'other' AS {Name(backend)}, 9 AS {Balance(backend)}"
                    )
            ),
            DuplicateColumnRow(
                "entity-exact-spelling-wins",
                "大文字小文字だけ違う列が先にあっても、エンティティの列へは綴りの同じ列を入れる",
                backend =>
                    ReadFirstCustomerAsync(backend, $"'other' AS {Quoted(backend, "NAME")}, c.*")
            ),
            DuplicateColumnRow(
                "entity-no-exact-spelling",
                "綴りの同じ列が無ければ、エンティティの列へは大文字小文字だけ違う先の列を入れる",
                backend =>
                    ReadFirstCustomerAsync(
                        backend,
                        $"c.{Id(backend)}, c.{Balance(backend)}, c.{Name(backend)} AS {Quoted(backend, "NAME")}, 'other' AS {Quoted(backend, "Name")}"
                            // bit の列はエンティティの列のうち SQL Server の表だけにある
                            + (backend.Dialect == RawSqlDialect.SqlServer ? ", c.[is_active]" : "")
                    )
            ),
            DuplicateColumnRow(
                "projection-same-spelling",
                "同じ名前の列が 2 つある結果は、射影のプロパティへ先に出た列を入れる",
                backend =>
                    ReadFirstProjectionAsync(
                        backend,
                        $"{Name(backend)} AS {Quoted(backend, "Value")}, 'other' AS {Quoted(backend, "Value")}"
                    )
            ),
            DuplicateColumnRow(
                "projection-exact-spelling-wins",
                "大文字小文字だけ違う列が先にあっても、射影のプロパティへは綴りの同じ列を入れる",
                backend =>
                    ReadFirstProjectionAsync(
                        backend,
                        $"'other' AS {Quoted(backend, "VALUE")}, {Name(backend)} AS {Quoted(backend, "Value")}"
                    )
            ),
            DuplicateColumnRow(
                "projection-no-exact-spelling",
                "綴りの同じ列が無ければ、射影のプロパティへは大文字小文字だけ違う先の列を入れる",
                backend =>
                    ReadFirstProjectionAsync(
                        backend,
                        $"{Name(backend)} AS {Quoted(backend, "VALUE")}, 'other' AS {Quoted(backend, "value")}"
                    )
            ),
            Row(
                "shape-read-only-hiding-projection-fills-base",
                "隠した派生のプロパティに書けないとき、射影は書ける基底の側へ書く",
                async backend =>
                    (
                        await backend.ProjectAsync<ReadOnlyHidingProjection>(
                            $"SELECT {Name(backend)} AS {backend.Dialect.Quote("Value")} FROM {Customers(backend)} WHERE {Id(backend)} = 1",
                            null
                        )
                    )
                        .Single()
                        .Value.Should()
                        .Be("ALICE")
            ),
            Row(
                "sqlite-ulong-beyond-long-is-refused",
                "SQLite の long を超える ulong の引数（単一・一覧の要素・ulong が元の列挙）は、負の数にせず、値と逃げ道を書いて断る",
                [RawSqlDialect.Sqlite],
                async backend =>
                {
                    foreach (
                        var parameters in new object[]
                        {
                            new { v = BeyondLong },
                            new { v = new ulong[] { 1, BeyondLong } },
                            new { v = WideFlags.Highest },
                        }
                    )
                    {
                        var act = () =>
                            backend.ScalarAsync<int>(
                                "SELECT COUNT(*) FROM customers WHERE customer_id IN (@v)",
                                parameters
                            );
                        (await act.Should().ThrowAsync<NotSupportedException>()).WithMessage(
                            "*@v*9223372036854775808*unchecked((long)*CAST*"
                        );
                    }
                }
            ),
            Row(
                "sqlite-ulong-within-long-is-bound",
                "SQLite の long に入る ulong の引数（long の最大値ちょうど）は、数として結ぶ（断る形の対照）",
                [RawSqlDialect.Sqlite],
                async backend =>
                {
                    (
                        await backend.ScalarAsync<string>(
                            "SELECT CAST(@v AS TEXT)",
                            new { v = (ulong)long.MaxValue }
                        )
                    )
                        .Should()
                        .Be(long.MaxValue.ToString(CultureInfo.InvariantCulture));
                }
            ),
            Row(
                "sqlite-ulong-column-takes-same-bits",
                "同じビットの long で持つ SQLite の列は、例外の文が勧める unchecked((long)value) で書けて引ける",
                [RawSqlDialect.Sqlite],
                async backend =>
                {
                    await CreateValuesTableAsync(backend, "INTEGER");
                    var stored = unchecked((long)BeyondLong);
                    await backend.ExecuteAsync(
                        InsertValue(backend),
                        new RawSqlValueArguments<long>(stored, 1)
                    );
                    (
                        await backend.ScalarAsync<int>(
                            "SELECT COUNT(*) FROM raw_sql_values WHERE v = @v",
                            new { v = stored }
                        )
                    )
                        .Should()
                        .Be(1);
                }
            ),
        ];

    /// <summary>long の最大値の 1 つ上</summary>
    private const ulong BeyondLong = (ulong)long.MaxValue + 1;

    /// <summary>ulong が元の列挙</summary>
    private enum WideFlags : ulong
    {
        /// <summary>最上位のビット</summary>
        Highest = BeyondLong,
    }

    /// <summary>結合と集計の射影の DTO</summary>
    private sealed class RawSqlCustomerTotal
    {
        public string Name { get; set; } = "";
        public decimal Total { get; set; }
    }

#pragma warning disable IDE1006 // 引数の名前は SQL に書く名前そのもの
    /// <summary>隠される引数を持つ基底（値はどの顧客にも当たらない）</summary>
    private class HiddenArgumentsBase
    {
        public object id { get; set; } = 999;
    }

    /// <summary>引数を別の型で隠す派生</summary>
    private sealed class HidingArguments : HiddenArgumentsBase
    {
        public new int id { get; set; }
    }

    /// <summary>上書きできる引数を持つ基底</summary>
    private class OverridableArguments
    {
        public virtual int id => 999;
    }

    /// <summary>引数を上書きする派生</summary>
    private sealed class OverridingArguments : OverridableArguments
    {
        public override int id => 2;
    }
#pragma warning restore IDE1006

    /// <summary>隠されるプロパティを持つ射影の基底</summary>
    private class HiddenProjectionBase
    {
        public object? Value { get; set; }
    }

    /// <summary>プロパティを別の型で隠す射影</summary>
    private sealed class HidingProjection : HiddenProjectionBase
    {
        public new string? Value { get; set; }
    }

    /// <summary>プロパティを読み取り専用で隠し、基底の値から計算する射影</summary>
    private sealed class ReadOnlyHidingProjection : HiddenProjectionBase
    {
        public new string? Value => (base.Value as string)?.ToUpperInvariant();
    }

    /// <summary>名前の重なる列を持つ結果から、顧客 1 の名前を読む行</summary>
    private static ScenarioRow<RawSqlBindingCase> DuplicateColumnRow(
        string id,
        string description,
        Func<IRawSqlBindingBackend, Task<string?>> readNameAsync
    ) =>
        Row(
            $"shape-duplicate-column-{id}",
            description,
            async backend => (await readNameAsync(backend)).Should().Be("Alice")
        ) with
        {
            Tag = RowTag.Ledger("m7-sm9-duplicate-column"),
        };

    /// <summary>顧客 1 をエンティティとして読んだ名前（残高が元の列のままであることも確かめる）</summary>
    private static async Task<string?> ReadFirstCustomerAsync(
        IRawSqlBindingBackend backend,
        string columns
    )
    {
        var customer = (
            await backend.QueryCustomersAsync(
                $"SELECT {columns} FROM {Customers(backend)} c WHERE c.{Id(backend)} = 1",
                null
            )
        ).Single();
        customer.Balance.Should().Be(100m);

        return customer.Name;
    }

    /// <summary>顧客 1 を射影した <c>Value</c></summary>
    private static async Task<string?> ReadFirstProjectionAsync(
        IRawSqlBindingBackend backend,
        string columns
    ) =>
        (
            await backend.ProjectAsync<HidingProjection>(
                $"SELECT {columns} FROM {Customers(backend)} WHERE {Id(backend)} = 1",
                null
            )
        )
            .Single()
            .Value;

    // --- SQL の組み立て ---

    private static string Quoted(IRawSqlBindingBackend backend, string name) =>
        backend.Dialect.Quote(name);

    private static string Customers(IRawSqlBindingBackend backend) =>
        backend.Dialect.Quote("customers");

    private static string Id(IRawSqlBindingBackend backend) => backend.Dialect.Quote("customer_id");

    private static string Name(IRawSqlBindingBackend backend) => backend.Dialect.Quote("name");

    private static string Balance(IRawSqlBindingBackend backend) =>
        backend.Dialect.Quote("balance");

    private static string P(IRawSqlBindingBackend backend, string name) =>
        backend.Dialect.Param(name);

    /// <summary>残高が下限以上の顧客の残高を書き換える文（値の引数が下限より先に現れる）</summary>
    private static string UpdateBalance(IRawSqlBindingBackend backend) =>
        $"UPDATE {Customers(backend)} SET {Balance(backend)} = {P(backend, "v")} WHERE {Balance(backend)} >= {P(backend, "min")}";

    /// <summary>顧客の残高を ID の順で読む</summary>
    private static async Task<IEnumerable<decimal?>> BalancesAsync(IRawSqlBindingBackend backend) =>
        (
            await backend.QueryCustomersAsync(
                $"SELECT * FROM {Customers(backend)} ORDER BY {Id(backend)}",
                null
            )
        ).Select(customer => customer.Balance);

    /// <summary>1 つの値の列を持つ表を作る（型だけが違う行が同じ文で書けるように、引用しない小文字の名前にする）</summary>
    private static async Task CreateValuesTableAsync(
        IRawSqlBindingBackend backend,
        string columnType
    ) =>
        await backend.ExecuteAsync(
            $"CREATE TABLE raw_sql_values (id {backend.Dialect.Types.Int} NOT NULL PRIMARY KEY, v {columnType} NULL)",
            null
        );

    /// <summary>値の表へ 1 行を入れる文（Id が値より先に現れる）</summary>
    private static string InsertValue(IRawSqlBindingBackend backend) =>
        $"INSERT INTO raw_sql_values (id, v) VALUES ({P(backend, "id")}, {P(backend, "v")})";

    /// <summary>値の表の 1 行を書き換える文</summary>
    private static string UpdateValue(IRawSqlBindingBackend backend) =>
        $"UPDATE raw_sql_values SET v = {P(backend, "v")} WHERE id = {P(backend, "id")}";

    /// <summary>値の表の NULL の行の数</summary>
    private static Task<int> CountNullsAsync(IRawSqlBindingBackend backend) =>
        backend.ScalarAsync<int>("SELECT COUNT(*) FROM raw_sql_values WHERE v IS NULL", null);

    /// <summary>指定の型の列へ値を入れて、NULL になったことを確かめて表を落とす</summary>
    private static async Task AssertNullStoredAsync<T>(
        IRawSqlBindingBackend backend,
        string columnType,
        T value
    )
    {
        await CreateValuesTableAsync(backend, columnType);
        await backend.ExecuteAsync(InsertValue(backend), new RawSqlValueArguments<T>(value, 1));
        (await CountNullsAsync(backend)).Should().Be(1, columnType);
        await backend.ExecuteAsync("DROP TABLE raw_sql_values", null);
    }

    /// <summary>宣言の型ごとに、値を入れてから null で書き換える行</summary>
    /// <param name="type">行の Id に書く型の名前</param>
    /// <param name="columnType">列の型</param>
    /// <param name="sample">先に入れる値（null の書き込みが効いたことを見分ける）</param>
    private static ScenarioRow<RawSqlBindingCase> NullRow<T>(
        string type,
        Func<RawSqlColumnTypes, string> columnType,
        T sample
    ) =>
        Row(
            $"null-{type}-argument",
            $"{type} の宣言の null の引数を、その型の列へ NULL として書く",
            async backend =>
            {
                await CreateValuesTableAsync(backend, columnType(backend.Dialect.Types));
                await backend.ExecuteAsync(
                    InsertValue(backend),
                    new RawSqlValueArguments<T>(sample, 1)
                );
                (await CountNullsAsync(backend)).Should().Be(0);
                (
                    await backend.ExecuteAsync(
                        UpdateValue(backend),
                        new RawSqlValueArguments<T?>(default, 1)
                    )
                )
                    .Should()
                    .Be(1);
                (await CountNullsAsync(backend)).Should().Be(1);
            }
        );

    // --- 表の口 ---

    /// <summary>1 つの方言が流す行の Id</summary>
    /// <param name="dialects">流す先の方言（派生が複数の方言を持つ基底は、その全部）</param>
    private static TheoryData<string> Ids(params RawSqlDialect[] dialects) =>
        [
            .. Table
                .Where(row =>
                    row.Input.Dialects is null || row.Input.Dialects.Any(dialects.Contains)
                )
                .Select(row => row.Id),
        ];

    /// <summary>SQL Server の派生が流す行の Id</summary>
    public static TheoryData<string> SqlServerIds() => Ids(RawSqlDialect.SqlServer);

    /// <summary>SQLite の派生が流す行の Id</summary>
    public static TheoryData<string> SqliteIds() => Ids(RawSqlDialect.Sqlite);

    /// <summary>PostgreSQL の派生が流す行の Id</summary>
    public static TheoryData<string> PostgreSqlIds() => Ids(RawSqlDialect.PostgreSql);

    /// <summary>MySQL の派生が流す行の Id</summary>
    public static TheoryData<string> MySqlIds() => Ids(RawSqlDialect.MySql);

    /// <summary>Oracle の派生が流す行の Id</summary>
    public static TheoryData<string> OracleIds() => Ids(RawSqlDialect.Oracle);

    /// <summary>台帳が照らす先として読む、行が流れる実装先の名前（<see cref="RuntimeTarget"/>）</summary>
    internal static IReadOnlyDictionary<string, IReadOnlySet<string>> LedgerTargets =>
        Table.ToDictionary(
            row => row.Id,
            row =>
                (IReadOnlySet<string>)
                    TargetsByDialect
                        .Where(entry =>
                            row.Input.Dialects is null || row.Input.Dialects.Contains(entry.Dialect)
                        )
                        .SelectMany(entry => entry.Targets)
                        .Select(target => target.ToString())
                        .ToHashSet(StringComparer.Ordinal),
            StringComparer.Ordinal
        );

    /// <summary>方言ごとの、表を流す派生の実装先</summary>
    internal static IReadOnlyList<(
        RawSqlDialect Dialect,
        RuntimeTarget[] Targets
    )> TargetsByDialect =>
        [
            (RawSqlDialect.SqlServer, [RuntimeTarget.AdoSqlServer, RuntimeTarget.EfCoreSqlServer]),
            (RawSqlDialect.Sqlite, [RuntimeTarget.AdoSqlite, RuntimeTarget.EfCoreSqlite]),
            (RawSqlDialect.PostgreSql, [RuntimeTarget.EfCorePostgreSql]),
            (RawSqlDialect.MySql, [RuntimeTarget.EfCoreMySql]),
            (RawSqlDialect.Oracle, [RuntimeTarget.EfCoreOracle]),
        ];

    /// <summary>1 行を流す（シードを入れてから本体を流す）</summary>
    /// <param name="id">行の Id</param>
    /// <param name="backend">流す先</param>
    public static async Task RunAsync(string id, IRawSqlBindingBackend backend)
    {
        var row = Table[id];
        await backend.ResetAndSeedAsync();
        await row.Input.RunAsync(backend);
    }

    private static ScenarioRow<RawSqlBindingCase> Row(
        string id,
        string description,
        Func<IRawSqlBindingBackend, Task> runAsync
    ) => new(id, null, description, new RawSqlBindingCase(null, runAsync));

    private static ScenarioRow<RawSqlBindingCase> Row(
        string id,
        string description,
        IReadOnlyList<RawSqlDialect> dialects,
        Func<IRawSqlBindingBackend, Task> runAsync
    ) => new(id, null, description, new RawSqlBindingCase(dialects, runAsync));
}
