using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;
using QuickER.Tests.TestSupport.ValuePools;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 名前付きクエリの自由 SQL の戻り形を、生成物の型に依らず呼ぶアダプタ（答えはプリミティブ）
/// </summary>
/// <remarks>
/// 生成物はフィクスチャごとに別の名前空間の型になるので（クエリフィクスチャ＝SQLite・<c>UniquenessSqlServerFixture</c>＝SQL Server）、
/// 行の表はこの面だけを通して流す。共通のシード（顧客 1=Alice / 2=Bob・注文 (10,顧客1,100,apple pie)・(11,顧客1,50,banana)・
/// (12,顧客2,200,apple juice)・(13,顧客1,75,メモなし)）は <see cref="ResetAndSeedAsync"/> が入れる。
/// </remarks>
public interface INamedQueryRawSqlBackend
{
    /// <summary>保存先を空にして共通のシードを入れる</summary>
    Task ResetAndSeedAsync();

    /// <summary>SumAmounts（スカラーの集計）</summary>
    Task<decimal?> SumAmountsAsync(int customerId);

    /// <summary>GetByIdsRaw（コレクションのパラメータの IN の展開）の注文 ID</summary>
    Task<IReadOnlyList<int>> GetByIdsRawAsync(IReadOnlyList<int> ids);

    /// <summary>FindTopRaw（単一の戻り形）の注文 ID とメモ（行なしは null）</summary>
    Task<NamedQueryRawSqlOrderRow?> FindTopRawAsync();

    /// <summary>CountByCustomerRaw（件数の戻り形）</summary>
    Task<int> CountByCustomerRawAsync(int customerId);

    /// <summary>GetMemoRowsRaw（射影の戻り形＝列の別名で DTO へ写す）の行</summary>
    Task<IReadOnlyList<NamedQueryRawSqlOrderRow>> GetMemoRowsRawAsync(int customerId);

    /// <summary>
    /// ListNullableRaw（null を許すパラメータ。引数が null の条件を生 SQL の <c>(@p IS NULL OR ...)</c> が外す）の注文 ID を注文 ID の順で返す
    /// （<paramref name="memo"/> は値オブジェクトのパラメータへ包んで渡す）
    /// </summary>
    /// <param name="customerId">顧客 ID（整数のパラメータ）</param>
    /// <param name="keyword">メモと等しい文字列（型トークンの文字列のパラメータ）</param>
    /// <param name="memo">メモと等しい文字列（列で型の決まる値オブジェクトのパラメータ）</param>
    /// <param name="tag">メモの UTF-8 のバイト列（バイナリのパラメータ）</param>
    Task<IReadOnlyList<int>> ListNullableRawAsync(
        int? customerId,
        string? keyword,
        string? memo,
        byte[]? tag
    );

    /// <summary>注文を全行消す（生 SQL の実行）</summary>
    Task DeleteAllOrdersAsync();

    /// <summary>
    /// 生 SQL のエンティティ取得（<c>QueryBySqlAsync</c>）の注文 ID を返した順で返す（匿名オブジェクトの引数は生 SQL のバインダが
    /// <c>@名前</c> へ束縛する。SQL は引用しない表名 <c>orders</c> と列名 <c>order_id</c> で書けば両方言で通る）
    /// </summary>
    /// <param name="sql">全列を返す SELECT</param>
    /// <param name="parameters">匿名オブジェクトの引数</param>
    Task<IReadOnlyList<int>> QueryOrderIdsBySqlAsync(string sql, object parameters);
}

/// <summary>
/// SQL Server だけが持つ自由 SQL（IN の展開の置換の境界のクエリ <c>GetByIdsBoundaryRaw</c>）も呼べるアダプタ
/// </summary>
public interface INamedQueryRawSqlBoundaryBackend : INamedQueryRawSqlBackend
{
    /// <summary>
    /// GetByIdsBoundaryRaw：コレクションのパラメータ <c>rowcount</c> の IN と、下限 <c>rowcountMin</c> と、システム変数
    /// <c>@@rowcount</c> を同じ SQL に持つクエリの注文 ID
    /// </summary>
    Task<IReadOnlyList<int>> GetByIdsBoundaryRawAsync(IReadOnlyList<int> rowcount, int rowcountMin);
}

/// <summary>自由 SQL が返した注文の ID とメモ</summary>
/// <param name="OrderId">注文 ID（射影の DTO は NULL 許容の列で受けるので null 許容）</param>
/// <param name="Memo">メモ（NULL は null）</param>
public sealed record NamedQueryRawSqlOrderRow(int? OrderId, string? Memo);

/// <summary>自由 SQL の戻り形の行の入力</summary>
/// <param name="SqlServerOnly">SQL Server の生成物だけが持つクエリを使う行か（SQLite の派生には流さない）</param>
/// <param name="RunAsync">シードを入れた後の保存先に対して流す本体</param>
public sealed record NamedQueryRawSqlCase(
    bool SqlServerOnly,
    Func<INamedQueryRawSqlBackend, Task> RunAsync
);

/// <summary>
/// 名前付きクエリの自由 SQL の戻り形の表（QuickER 版と EF Core 版の SQLite・QuickER 版の SQL Server が同じ行を流す）
/// </summary>
/// <remarks>
/// <para>
/// 自由 SQL は「SQL が与えられた実装先だけが実装を生成される」ので、流すのは実 DB を持つ派生だけ（インメモリは manual＝テスト側の
/// partial になるので流さない）。EF Core 版はクエリフィクスチャの partial 実装（<c>QueryFixtureManualImplementations</c>）が同じ意味論を
/// 担うので、同じ表明で緑になることが「実装先が違っても意味論が揃う」ことの裏付けになる。
/// </para>
/// <para>
/// 行 <c>raw-sql-in-expansion-keeps-prefixed-names-and-system-variables</c> は SQL Server の生成物だけが持つクエリ（<c>@@rowcount</c>
/// は SQL Server の綴り）を使い、生 SQL のバインダの IN の展開の置換の境界（左右）を実 SQL Server で確かめる
/// （<c>src/QuickER.Runtime/CLAUDE.md</c>「生 SQL バインダ」）。
/// </para>
/// <para>
/// 行 <c>raw-sql-in-expansion-*</c> のほかの 4 行と型の 2 行は、名前付きクエリでなく生 SQL のエンティティ取得
/// （<see cref="INamedQueryRawSqlBackend.QueryOrderIdsBySqlAsync"/>）へ SQL とパラメータを渡し、展開の名前の決め方と値の型を見る。
/// 局所変数の行と型の 2 行は SQL Server の綴り（<c>DECLARE</c>・<c>CONVERT</c>・<c>datetime2(7)</c>）と SqlClient の型の規則を見るので
/// SQL Server の派生だけが流す（<c>src/QuickER.Runtime.SqlServer/CLAUDE.md</c>「SqlParameter の明示型」）。
/// </para>
/// </remarks>
public static class NamedQueryRawSqlRows
{
    /// <summary>自由 SQL の戻り形の表</summary>
    public static ScenarioTable<NamedQueryRawSqlCase> Table { get; } =
        new(
            "NamedQueryRawSql",
            [
                Row(
                    "raw-sql-scalar-sum",
                    "自由 SQL のスカラーの集計（SUM）が合計を返し、該当なしは null",
                    async backend =>
                    {
                        (await backend.SumAmountsAsync(1)).Should().Be(225m);
                        (await backend.SumAmountsAsync(999)).Should().BeNull();
                    }
                ),
                Row(
                    "raw-sql-in-expansion-and-empty-list",
                    "自由 SQL のコレクションのパラメータを IN へ展開して正しい行を返し、空のリストは IN (NULL) でどの行にも一致しない",
                    async backend =>
                    {
                        (await backend.GetByIdsRawAsync([12, 10])).Should().Equal(10, 12);
                        (await backend.GetByIdsRawAsync([])).Should().BeEmpty();
                    }
                ),
                Row(
                    "raw-sql-single-or-null",
                    "自由 SQL の単一の戻り形が並び順の先頭の 1 件（値オブジェクトの復元を含む NULL のメモ）を返し、行なしは null",
                    async backend =>
                    {
                        (await backend.FindTopRawAsync())
                            .Should()
                            .Be(new NamedQueryRawSqlOrderRow(13, null));

                        await backend.DeleteAllOrdersAsync();
                        (await backend.FindTopRawAsync()).Should().BeNull();
                    }
                ),
                Row(
                    "raw-sql-count",
                    "自由 SQL の件数の戻り形が条件に一致する数を返す",
                    async backend =>
                    {
                        (await backend.CountByCustomerRawAsync(1)).Should().Be(3);
                        (await backend.CountByCustomerRawAsync(2)).Should().Be(1);
                        (await backend.CountByCustomerRawAsync(999)).Should().Be(0);
                    }
                ),
                Row(
                    "raw-sql-projection",
                    "自由 SQL の射影の戻り形が列の別名で DTO の一覧へ写し（NULL の列を含む）、該当なしは空",
                    async backend =>
                    {
                        (await backend.GetMemoRowsRawAsync(1))
                            .Should()
                            .Equal(
                                new NamedQueryRawSqlOrderRow(10, "apple pie"),
                                new NamedQueryRawSqlOrderRow(11, "banana"),
                                new NamedQueryRawSqlOrderRow(13, null)
                            );
                        (await backend.GetMemoRowsRawAsync(999)).Should().BeEmpty();
                    }
                ),
                new(
                    "raw-sql-in-expansion-keeps-prefixed-names-and-system-variables",
                    null,
                    "コレクションのパラメータ rowcount の IN の展開が、名前がその前置きで始まるパラメータ（@rowcountMin）とシステム変数（@@rowcount）を置き換えない（境界が右だけ・左だけだと SQL Server が SQL を断る）",
                    new NamedQueryRawSqlCase(
                        SqlServerOnly: true,
                        async backend =>
                        {
                            var boundary = (INamedQueryRawSqlBoundaryBackend)backend;
                            (await boundary.GetByIdsBoundaryRawAsync([13, 10, 11], 11))
                                .Should()
                                .Equal(11, 13);
                            (await boundary.GetByIdsBoundaryRawAsync([], 0)).Should().BeEmpty();
                        }
                    )
                ),
                // null を許すパラメータ（AllowNull）：型ごとに、null の引数は条件を外し、値は条件として効く（ほかの引数の値と組んでも外れる）
                Row(
                    "raw-sql-allow-null-integer",
                    "自由 SQL の null を許す整数のパラメータは、null なら条件を外し、値なら条件として効く",
                    async backend =>
                    {
                        (await backend.ListNullableRawAsync(null, null, null, null))
                            .Should()
                            .Equal(10, 11, 12, 13);
                        (await backend.ListNullableRawAsync(1, null, null, null))
                            .Should()
                            .Equal(10, 11, 13);
                    }
                ),
                Row(
                    "raw-sql-allow-null-string",
                    "自由 SQL の null を許す文字列のパラメータは、null なら条件を外し、値なら条件として効く",
                    async backend =>
                    {
                        (await backend.ListNullableRawAsync(null, "banana", null, null))
                            .Should()
                            .Equal(11);
                        (await backend.ListNullableRawAsync(2, null, null, null))
                            .Should()
                            .Equal(12);
                    }
                ),
                Row(
                    "raw-sql-allow-null-value-object",
                    "自由 SQL の null を許す値オブジェクトのパラメータは、null なら条件を外し、値なら中身で条件として効く",
                    async backend =>
                    {
                        (await backend.ListNullableRawAsync(null, null, "apple pie", null))
                            .Should()
                            .Equal(10);
                        (await backend.ListNullableRawAsync(2, "apple juice", null, null))
                            .Should()
                            .Equal(12);
                    }
                ),
                Row(
                    "raw-sql-allow-null-binary",
                    "自由 SQL の null を許すバイナリのパラメータは、null なら条件を外し（型の無い NULL と比べる）、値なら条件として効く",
                    async backend =>
                    {
                        (
                            await backend.ListNullableRawAsync(
                                null,
                                null,
                                null,
                                System.Text.Encoding.UTF8.GetBytes("apple juice")
                            )
                        )
                            .Should()
                            .Equal(12);
                        (await backend.ListNullableRawAsync(1, null, null, null))
                            .Should()
                            .Equal(10, 11, 13);
                    }
                ),
                Row(
                    "raw-sql-in-expansion-keeps-sibling-expansion-names",
                    "コレクションのパラメータの IN の展開の名前が、名前がその名前と数字で始まる別のコレクションのパラメータ（ids と ids1）の展開とぶつからない（後に宣言した ids1 の展開が先の展開の @ids1 を置き換える形・要素が 11 以上で @ids10 が重なる形）。先に宣言した ids1 は宣言の順の対照",
                    async backend =>
                    {
                        const string sql =
                            "SELECT * FROM orders WHERE order_id IN (@ids) AND order_id NOT IN (@ids1) ORDER BY order_id";
                        (
                            await backend.QueryOrderIdsBySqlAsync(
                                sql,
                                new { ids = new[] { 10, 11, 12 }, ids1 = new[] { 13 } }
                            )
                        )
                            .Should()
                            .Equal(10, 11, 12);
                        (
                            await backend.QueryOrderIdsBySqlAsync(
                                sql,
                                new { ids1 = new[] { 13 }, ids = new[] { 10, 11, 12 } }
                            )
                        )
                            .Should()
                            .Equal(10, 11, 12);
                        (
                            await backend.QueryOrderIdsBySqlAsync(
                                sql,
                                new
                                {
                                    ids = new[] { 0, 1, 2, 3, 4, 5, 6, 7, 10, 11, 12 },
                                    ids1 = new[] { 11 },
                                }
                            )
                        )
                            .Should()
                            .Equal(10, 12);
                    }
                ),
                Row(
                    "raw-sql-in-expansion-with-non-ascii-name",
                    "名前が ASCII でないコレクションのパラメータ（@状態）の IN の展開が、名前がその名前で始まるパラメータ（@状態名）を置き換えない（名前の境目を ASCII の英数字だけで見ると @状態名 の前置きを展開して SQL が壊れる）",
                    async backend =>
                    {
                        (
                            await backend.QueryOrderIdsBySqlAsync(
                                "SELECT * FROM orders WHERE order_id IN (@状態) AND order_id >= @状態名 ORDER BY order_id",
                                new { 状態 = new[] { 10, 11, 12 }, 状態名 = 11 }
                            )
                        )
                            .Should()
                            .Equal(11, 12);
                    }
                ),
                Row(
                    "raw-sql-in-expansion-scalar-shares-expansion-name",
                    "コレクションのパラメータ ids の展開の名前が、展開の名前と同じ名前の別のパラメータ（スカラー ids0）とぶつからない（同じ名前のパラメータが 2 つになると SQL Server は宣言の重複で断り、SQLite は片方の値で比べる）",
                    async backend =>
                    {
                        (
                            await backend.QueryOrderIdsBySqlAsync(
                                "SELECT * FROM orders WHERE order_id IN (@ids) OR order_id = @ids0 ORDER BY order_id",
                                new { ids = new[] { 10, 11 }, ids0 = 12 }
                            )
                        )
                            .Should()
                            .Equal(10, 11, 12);
                    }
                ),
                SqlServerRow(
                    "raw-sql-in-expansion-avoids-sql-local-variable",
                    "コレクションのパラメータ ids の展開の名前が、SQL が宣言した局所変数（DECLARE @ids0）とぶつからない（同じ名前のパラメータを渡すと SQL Server が変数の宣言の重複で断る）",
                    async backend =>
                    {
                        (
                            await backend.QueryOrderIdsBySqlAsync(
                                "DECLARE @ids0 int = 12; SELECT * FROM orders WHERE order_id IN (@ids) OR order_id = @ids0 ORDER BY order_id",
                                new { ids = new[] { 10, 11 } }
                            )
                        )
                            .Should()
                            .Equal(10, 11, 12);
                    }
                ),
                SqlServerRow(
                    "raw-sql-datetime-parameter-binds-as-datetime2",
                    "SQL Server の生 SQL の DateTime の値（単一とコレクションの要素）を datetime2 で束縛し、1/300 秒より細かい端数と 1753 年より前の日を落とさない（datetime で束縛すると端数を丸めて一致せず、1753 年より前は SqlClient が断る）",
                    async backend =>
                    {
                        var at = DateTimePool
                            .Named(AnchorDay, DateTimePool.TickBeforeMidnight)
                            .Value;
                        var old = DateTimePool
                            .Named(AnchorDay, DateTimePool.BeforeSqlDateTimeMin)
                            .Value;
                        (
                            await backend.QueryOrderIdsBySqlAsync(
                                "SELECT * FROM orders WHERE @at = CAST(@atText AS datetime2(7)) AND @old = CAST(@oldText AS datetime2(7)) ORDER BY order_id",
                                new
                                {
                                    at,
                                    atText = Iso(at),
                                    old,
                                    oldText = Iso(old),
                                }
                            )
                        ).Should().Equal(10, 11, 12, 13);
                        (
                            await backend.QueryOrderIdsBySqlAsync(
                                "SELECT * FROM orders WHERE CAST(@atText AS datetime2(7)) IN (@ats) AND CAST(@oldText AS datetime2(7)) IN (@ats) ORDER BY order_id",
                                new
                                {
                                    atText = Iso(at),
                                    oldText = Iso(old),
                                    ats = new[] { at, old },
                                }
                            )
                        ).Should().Equal(10, 11, 12, 13);
                    }
                ),
                SqlServerRow(
                    "raw-sql-unsigned-parameters-bind-as-bigint-or-decimal",
                    "SQL Server の生 SQL の符号なしの整数と sbyte の値（単一とコレクションの要素）を、long に入れば bigint、入らなければ decimal で束縛する（SqlClient は符号なしの型を束縛できずに断る）",
                    async backend =>
                    {
                        var uintMax = (uint)IntegerPool.UnsignedMaxOf(typeof(uint)).Value;
                        var ulongMax = IntegerPool.UnsignedMaxOf(typeof(ulong)).Value;
                        var ushortMax = ushort.MaxValue;
                        var sbyteMin = sbyte.MinValue;
                        (
                            await backend.QueryOrderIdsBySqlAsync(
                                "SELECT * FROM orders WHERE order_id IN (@ids) AND order_id <> @skip"
                                    + " AND CONVERT(varchar(20), @uintMax) = @uintMaxText"
                                    + " AND CONVERT(varchar(20), @ulongMax) = @ulongMaxText"
                                    + " AND CONVERT(varchar(20), @ushortMax) = @ushortMaxText"
                                    + " AND CONVERT(varchar(20), @sbyteMin) = @sbyteMinText"
                                    + " AND 0 IN (@wide) ORDER BY order_id",
                                new
                                {
                                    ids = new uint[] { 10, 11, 12 },
                                    skip = (ulong)11,
                                    uintMax,
                                    uintMaxText = Invariant(uintMax),
                                    ulongMax,
                                    ulongMaxText = Invariant(ulongMax),
                                    ushortMax,
                                    ushortMaxText = Invariant(ushortMax),
                                    sbyteMin,
                                    sbyteMinText = Invariant(sbyteMin),
                                    wide = new ulong[] { 0, ulongMax },
                                }
                            )
                        ).Should().Equal(10, 12);
                    }
                ),
            ]
        );

    /// <summary>日時の値のプールの基準の日（DateTime の束縛の行が使う）</summary>
    private static readonly DateTime AnchorDay = new(2024, 1, 15);

    /// <summary>日時を 100 ナノ秒まで書いた ISO 8601 の文（SQL Server の datetime2(7) へ CAST して比べる）</summary>
    /// <param name="value">日時</param>
    private static string Iso(DateTime value) =>
        value.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", CultureInfo.InvariantCulture);

    /// <summary>整数を SQL Server の CONVERT(varchar) と同じ 10 進の文にする</summary>
    /// <param name="value">整数</param>
    private static string Invariant(IFormattable value) =>
        value.ToString(null, CultureInfo.InvariantCulture);

    /// <summary>SQLite の派生が流す行の Id（SQL Server だけの行を除く）</summary>
    public static TheoryData<string> SqliteIds() => Ids(sqlServer: false);

    /// <summary>SQL Server の派生が流す行の Id（全行）</summary>
    public static TheoryData<string> SqlServerIds() => Ids(sqlServer: true);

    /// <summary>1 行を流す（シードを入れてから本体を流す）</summary>
    /// <param name="id">行の Id</param>
    /// <param name="backend">流す先</param>
    public static async Task RunAsync(string id, INamedQueryRawSqlBackend backend)
    {
        var row = Table[id];
        await backend.ResetAndSeedAsync();
        await row.Input.RunAsync(backend);
    }

    private static TheoryData<string> Ids(bool sqlServer)
    {
        var data = new TheoryData<string>();

        foreach (var row in Table.Where(row => sqlServer || !row.Input.SqlServerOnly))
        {
            data.Add(row.Id);
        }

        return data;
    }

    private static ScenarioRow<NamedQueryRawSqlCase> Row(
        string id,
        string description,
        Func<INamedQueryRawSqlBackend, Task> runAsync
    ) => new(id, null, description, new NamedQueryRawSqlCase(SqlServerOnly: false, runAsync));

    private static ScenarioRow<NamedQueryRawSqlCase> SqlServerRow(
        string id,
        string description,
        Func<INamedQueryRawSqlBackend, Task> runAsync
    ) => new(id, null, description, new NamedQueryRawSqlCase(SqlServerOnly: true, runAsync));
}
