using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySql.Data.MySqlClient;
using Npgsql;
using Oracle.ManagedDataAccess.Client;
using QuickER.Tests.GeneratedPortableFixture;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>ドライバへ渡したパラメータ 1 つ</summary>
/// <param name="Name">パラメータの名前（目印を含む）</param>
/// <param name="Value">値（NULL は null）</param>
public sealed record RawSqlSentParameter(string Name, object? Value);

/// <summary>生 SQL のコマンドの形の行の入力</summary>
/// <param name="CreateCommand">接続を持たないコマンドを作る（ドライバを決める）</param>
/// <param name="Sql">利用者が書いた SQL</param>
/// <param name="Parameters">引数のオブジェクト</param>
/// <param name="ExpectedSql">ドライバへ渡す SQL（null は書いたまま）</param>
/// <param name="Expected">ドライバへ渡すパラメータ（渡した順）</param>
/// <param name="Inspect">コマンドのほかの設定の表明</param>
public sealed record RawSqlCommandCase(
    Func<DbCommand> CreateCommand,
    string Sql,
    object? Parameters,
    string? ExpectedSql,
    IReadOnlyList<RawSqlSentParameter> Expected,
    Action<DbCommand>? Inspect = null
);

/// <summary>生 SQL の引数がドライバのコマンドになる形の表（接続を開かず、DB を使わない）</summary>
/// <remarks>
/// 値が DB で読み書きできるかは <see cref="RawSqlBindingRows"/> が見る。ここが見るのは、DB の答えからは原因を見分けられない
/// 文の書き換えの境界（文字列・コメント・引用識別子・DB リンク）と、ドライバごとの名前・型の決め方。
/// </remarks>
public static class RawSqlCommandRows
{
    /// <summary>コマンドの形の表</summary>
    public static ScenarioTable<RawSqlCommandCase> Table { get; } =
        new("RawSqlCommand", [.. OracleRows(), .. AtMarkerRows(), .. TypeRows()]);

    private static IEnumerable<ScenarioRow<RawSqlCommandCase>> OracleRows() =>
        [
            Oracle(
                "oracle-binds-by-name",
                "名前で結ぶ設定にし、名前は目印なしで渡す（目印を付けた名前は SQL の名前と一致しない）",
                "UPDATE t SET v = :v WHERE k = :k",
                new { k = 1, v = "x" },
                null,
                new("k", 1),
                new("v", "x")
            ),
            Oracle(
                "oracle-skips-arguments-not-in-sql",
                "SQL に現れない引数は渡さない（名前で結ぶ設定では ORA-01036 になる）",
                "SELECT * FROM t WHERE k = :k",
                new { unused = 5, k = 1 },
                null,
                new RawSqlSentParameter("k", 1)
            ),
            Oracle(
                "oracle-argument-of-another-name-is-not-sent",
                "名前の合わない引数は、順と数が合っていても渡さない（束縛の無い変数として Oracle が断る）",
                "SELECT * FROM t WHERE k = :p0",
                new { id = 1 },
                null
            ) with
            {
                Tag = RowTag.Ledger("m7-cb1-oracle-bind-by-name"),
            },
            Oracle(
                "oracle-names-ignore-case",
                "SQL の名前と引数の名前は、大文字小文字を区別せずに結ぶ（Oracle の引数の名前の規則）",
                "SELECT * FROM t WHERE k = :CustomerId",
                new { customerId = 1 },
                null,
                new RawSqlSentParameter("customerId", 1)
            ),
            Oracle(
                "oracle-same-name-twice-is-one-parameter",
                "SQL に 2 回書いた名前は 1 つのパラメータで渡す",
                "SELECT * FROM t WHERE a = :k OR b = :k",
                new { k = 1 },
                null,
                new RawSqlSentParameter("k", 1)
            ),
            Oracle(
                "oracle-list-expands",
                "一覧の目印（:ids）を要素ごとの名前へ書き換える",
                "SELECT * FROM t WHERE k IN (:ids) AND v = :v",
                new { v = "x", ids = new[] { 7, 8 } },
                "SELECT * FROM t WHERE k IN (:ids0, :ids1) AND v = :v",
                new("v", "x"),
                new("ids0", 7),
                new("ids1", 8)
            ),
            Oracle(
                "oracle-list-names-ignore-case",
                "一覧の目印も大文字小文字を区別せずに書き換える（単一の引数と同じ）",
                "SELECT * FROM t WHERE k IN (:IDS)",
                new { ids = new[] { 7 } },
                "SELECT * FROM t WHERE k IN (:ids0)",
                new RawSqlSentParameter("ids0", 7)
            ),
            Oracle(
                "oracle-empty-list-is-null",
                "空の一覧は NULL へ書き換え、パラメータを渡さない",
                "SELECT * FROM t WHERE k IN (:ids)",
                new { ids = Array.Empty<int>() },
                "SELECT * FROM t WHERE k IN (NULL)"
            ),
            Oracle(
                "oracle-database-link-is-not-a-marker",
                "DB リンク（t@ids）は、同じ名前の一覧があっても書き換えない",
                "SELECT * FROM t@ids WHERE k IN (:ids)",
                new { ids = new[] { 7 } },
                "SELECT * FROM t@ids WHERE k IN (:ids0)",
                new RawSqlSentParameter("ids0", 7)
            ),
            Oracle(
                "oracle-literals-and-comments-are-kept",
                "文字列（'' と q'…' と nq'…' を含む）・引用識別子・行と範囲のコメントの中の :ids は書き換えない",
                "SELECT ':ids', 'it''s :ids', q'[a' :ids]', nQ'{:ids'}', q'!:ids!', \":ids\" /* ' :ids */ -- ' :ids\n FROM t WHERE k IN (:ids)",
                new { ids = new[] { 7 } },
                "SELECT ':ids', 'it''s :ids', q'[a' :ids]', nQ'{:ids'}', q'!:ids!', \":ids\" /* ' :ids */ -- ' :ids\n FROM t WHERE k IN (:ids0)",
                new RawSqlSentParameter("ids0", 7)
            ),
            Oracle(
                "oracle-names-only-in-literals-are-not-sent",
                "文字列・コメントの中にだけある名前は SQL に現れないものとして渡さない",
                "SELECT ':a' /* :b */ FROM t WHERE k = :k -- :c",
                new
                {
                    a = 1,
                    b = 2,
                    c = 3,
                    k = 4,
                },
                null,
                new RawSqlSentParameter("k", 4)
            ),
            Oracle(
                "oracle-quoted-placeholder-is-not-read",
                "引用した名前の引数（:\"k\"）は読まず、渡さない（Oracle が束縛の無い変数として断る）",
                "SELECT * FROM t WHERE k = :\"k\"",
                new { k = 1 },
                null
            ),
            Oracle(
                "oracle-assignment-is-not-a-marker",
                "PL/SQL の代入（:=）と、名前の途中の : は目印と読まない",
                "BEGIN x:=:k; y := z; END;",
                new { k = 1, z = 2 },
                null,
                new RawSqlSentParameter("k", 1)
            ),
            Oracle(
                "oracle-unterminated-literal-stops-at-end",
                "閉じていない文字列は文の終わりまでを文字列とみなし、止まらずに SQL を渡す（断るのは Oracle）",
                "SELECT * FROM t WHERE k = :k AND v = ':z",
                new { k = 1, z = 2 },
                null,
                new RawSqlSentParameter("k", 1)
            ),
        ];

    private static IEnumerable<ScenarioRow<RawSqlCommandCase>> AtMarkerRows()
    {
        foreach (var (driver, create) in AtDrivers)
        {
            yield return new(
                $"{driver}-list-expands-with-at-marker",
                null,
                $"{driver} は @ の目印の一覧を書き換え、SQL に現れない引数も渡し、: の名前は読まない",
                new RawSqlCommandCase(
                    create,
                    "SELECT * FROM t WHERE k IN (@ids) AND a = ':ids' AND v = @v",
                    new
                    {
                        unused = 5,
                        v = "x",
                        ids = new[] { 7, 8 },
                    },
                    "SELECT * FROM t WHERE k IN (@ids0, @ids1) AND a = ':ids' AND v = @v",
                    [new("@unused", 5), new("@v", "x"), new("@ids0", 7), new("@ids1", 8)]
                )
            );
        }
    }

    private static IEnumerable<ScenarioRow<RawSqlCommandCase>> TypeRows() =>
        [
            new(
                "sqlite-list-names-differ-by-case",
                null,
                "@ の目印の一覧は、大文字小文字だけ違う 2 つの引数を別の一覧として展開する（大小を無視する Oracle の対照）",
                new RawSqlCommandCase(
                    () => new SqliteCommand(),
                    "SELECT * FROM t WHERE k IN (@ids) OR j IN (@Ids)",
                    new { ids = new[] { 7 }, Ids = new[] { 8 } },
                    "SELECT * FROM t WHERE k IN (@ids0) OR j IN (@Ids_0)",
                    [new("@ids0", 7), new("@Ids_0", 8)]
                )
            ),
            new(
                "sqlserver-list-names-avoid-unused-arguments",
                null,
                "展開の名前は、SQL に現れない引数の名前（ids0）とも、下線を足して避ける",
                new RawSqlCommandCase(
                    () => new SqlCommand(),
                    "SELECT * FROM t WHERE k IN (@ids)",
                    new { ids = new[] { 7 }, ids0 = 1 },
                    "SELECT * FROM t WHERE k IN (@ids_0)",
                    [new("@ids_0", 7), new("@ids0", 1)]
                )
            ),
            new(
                "sqlserver-list-names-avoid-written-names",
                null,
                "展開の名前は、SQL にだけ書かれた名前（ローカル変数 @ids0）とぶつかれば下線を足して避ける",
                new RawSqlCommandCase(
                    () => new SqlCommand(),
                    "DECLARE @ids0 int = 1; SELECT * FROM t WHERE k IN (@ids) OR k = @ids0",
                    new { ids = new[] { 7 } },
                    "DECLARE @ids0 int = 1; SELECT * FROM t WHERE k IN (@ids_0) OR k = @ids0",
                    [new("@ids_0", 7)]
                )
            ),
            new(
                "sqlserver-null-bytes-element-is-binary",
                null,
                "バイト列の一覧の null の要素は、一覧の要素の型から varbinary(max) で渡す",
                new RawSqlCommandCase(
                    () => new SqlCommand(),
                    "SELECT * FROM t WHERE v IN (@list)",
                    new { list = new byte[]?[] { null } },
                    "SELECT * FROM t WHERE v IN (@list0)",
                    [new("@list0", null)],
                    command =>
                        ((SqlCommand)command)
                            .Parameters["@list0"]
                            .SqlDbType.Should()
                            .Be(SqlDbType.VarBinary)
                )
            ),
            new(
                "sqlserver-ulong-beyond-long-is-decimal",
                null,
                "SQL Server は long を超える ulong を断らず、decimal で渡す（SQLite の断りの対照）",
                new RawSqlCommandCase(
                    () => new SqlCommand(),
                    "SELECT * FROM t WHERE v = @v",
                    new { v = ulong.MaxValue },
                    null,
                    [new("@v", (decimal)ulong.MaxValue)]
                )
            ),
            UnsignedEnumRow("sbyte", TinyFlags.One, 1L),
            UnsignedEnumRow("ushort", ShortFlags.One, 1L),
            UnsignedEnumRow("uint", IntFlags.Max, (long)uint.MaxValue),
            UnsignedEnumRow("ulong", LongFlags.Max, (decimal)ulong.MaxValue),
            new(
                "mysql-ulong-beyond-long-is-sent-as-is",
                null,
                "MySQL は long を超える ulong をそのまま渡す（SQLite の断りの対照）",
                new RawSqlCommandCase(
                    () => new MySqlCommand(),
                    "SELECT * FROM t WHERE v = @v",
                    new { v = ulong.MaxValue },
                    null,
                    [new("@v", ulong.MaxValue)]
                )
            ),
            SqlServer(
                "sqlserver-null-bytes-are-binary",
                "バイト列の宣言の null は varbinary(max) で渡す（型の無い NULL は nvarchar になり、バイト列の列が断る）",
                new RawSqlValueArguments<byte[]?>(null, 1),
                SqlDbType.VarBinary,
                -1
            ),
            SqlServer(
                "sqlserver-null-bytes-value-object-is-binary",
                "バイト列を包む値オブジェクトの宣言の null も varbinary(max) で渡す",
                new RawSqlValueArguments<CommandBytesValue?>(null, 1),
                SqlDbType.VarBinary,
                -1
            ),
            SqlServer(
                "sqlserver-null-object-keeps-default-type",
                "object の宣言の null は型を推さず、ドライバの既定のまま渡す（バイト列の宣言の対照）",
                new RawSqlValueArguments<object?>(null, 1),
                SqlDbType.NVarChar,
                0
            ),
            SqlServer(
                "sqlserver-null-string-keeps-default-type",
                "文字列の宣言の null はドライバの既定のまま渡す（バイト列の宣言の対照）",
                new RawSqlValueArguments<string?>(null, 1),
                SqlDbType.NVarChar,
                0
            ),
            SqlServer(
                "sqlserver-bytes-keep-inferred-type",
                "null でないバイト列の値は、ドライバが値から決めた型のまま渡す",
                new RawSqlValueArguments<byte[]?>([1, 2], 1),
                SqlDbType.VarBinary,
                2
            ),
        ];

    private enum TinyFlags : sbyte
    {
        One = 1,
    }

    private enum ShortFlags : ushort
    {
        One = 1,
    }

    private enum IntFlags : uint
    {
        Max = uint.MaxValue,
    }

    private enum LongFlags : ulong
    {
        Max = ulong.MaxValue,
    }

    /// <summary>SQL Server へ、元の型が SqlClient の受けない整数の列挙を渡す行</summary>
    /// <param name="type">行の Id に書く元の型</param>
    /// <param name="value">渡す列挙の値</param>
    /// <param name="sent">コマンドに入る値</param>
    private static ScenarioRow<RawSqlCommandCase> UnsignedEnumRow(
        string type,
        Enum value,
        object sent
    ) =>
        new(
            $"sqlserver-{type}-enum-is-sent-as-its-number",
            null,
            $"元の型が {type} の列挙は、{type} の値と同じ数で渡す",
            new RawSqlCommandCase(
                () => new SqlCommand(),
                "SELECT * FROM t WHERE v = @v",
                new { v = value },
                null,
                [new("@v", sent)]
            )
        )
        {
            Tag = RowTag.Ledger("m7-cb9-sqlite-ulong-beyond-long"),
        };

    /// <summary><c>@</c> の目印のドライバ</summary>
    private static (string Name, Func<DbCommand> Create)[] AtDrivers =>
        [
            ("sqlserver", () => new SqlCommand()),
            ("sqlite", () => new SqliteCommand()),
            ("postgresql", () => new NpgsqlCommand()),
            ("mysql", () => new MySqlCommand()),
        ];

    /// <summary>行の Id</summary>
    public static TheoryData<string> Ids() => [.. Table.Select(row => row.Id)];

    /// <summary>
    /// 台帳が照らす先として読む、行のコマンドを使う実装先の名前（行のコマンドの型を既定のドライバに持つ
    /// <see cref="RuntimeTarget"/>）
    /// </summary>
    internal static IReadOnlyDictionary<string, IReadOnlySet<string>> LedgerTargets =>
        Table.ToDictionary(
            row => row.Id,
            row =>
            {
                using var command = row.Input.CreateCommand();
                var dialect = command switch
                {
                    SqlCommand => RawSqlDialect.SqlServer,
                    SqliteCommand => RawSqlDialect.Sqlite,
                    NpgsqlCommand => RawSqlDialect.PostgreSql,
                    MySqlCommand => RawSqlDialect.MySql,
                    _ => RawSqlDialect.Oracle,
                };
                return (IReadOnlySet<string>)
                    RawSqlBindingRows
                        .TargetsByDialect.Single(entry => entry.Dialect == dialect)
                        .Targets.Select(target => target.ToString())
                        .ToHashSet(StringComparer.Ordinal);
            },
            StringComparer.Ordinal
        );

    /// <summary>1 行を流す</summary>
    /// <param name="id">行の Id</param>
    public static void Run(string id)
    {
        var input = Table[id].Input;
        using var command = input.CreateCommand();
        command.CommandText = input.Sql;

        RawSqlMapper.BindParameters(command, input.Parameters);

        command.CommandText.Should().Be(input.ExpectedSql ?? input.Sql);
        command
            .Parameters.Cast<DbParameter>()
            .Select(parameter => new RawSqlSentParameter(
                parameter.ParameterName,
                parameter.Value is DBNull ? null : parameter.Value
            ))
            .Should()
            .Equal(input.Expected);
        input.Inspect?.Invoke(command);
    }

    private static ScenarioRow<RawSqlCommandCase> Oracle(
        string id,
        string description,
        string sql,
        object parameters,
        string? expectedSql,
        params RawSqlSentParameter[] expected
    ) =>
        new(
            id,
            null,
            description,
            new RawSqlCommandCase(
                () => new OracleCommand(),
                sql,
                parameters,
                expectedSql,
                expected,
                command => ((OracleCommand)command).BindByName.Should().BeTrue()
            )
        );

    /// <summary>値の引数 1 つ（<c>v</c>）の SQL Server の型と長さを見る行</summary>
    private static ScenarioRow<RawSqlCommandCase> SqlServer<T>(
        string id,
        string description,
        RawSqlValueArguments<T> arguments,
        SqlDbType type,
        int size
    ) =>
        new(
            id,
            null,
            description,
            new RawSqlCommandCase(
                () => new SqlCommand(),
                "UPDATE t SET v = @v WHERE id = @id",
                arguments,
                null,
                [new("@v", arguments.v), new("@id", arguments.id)],
                command =>
                {
                    var parameter = ((SqlCommand)command).Parameters["@v"];
                    parameter.SqlDbType.Should().Be(type);
                    parameter.Size.Should().Be(size);
                }
            )
        );

    /// <summary>バイト列を包む値オブジェクト</summary>
    private sealed class CommandBytesValue
        : ValueObjectBinaryBase<CommandBytesValue>,
            IValueObject<CommandBytesValue, byte[]>
    {
        private CommandBytesValue(byte[] value)
            : base(value) { }

        static CommandBytesValue IValueObject<CommandBytesValue, byte[]>.New(byte[] value) =>
            new(value);
    }
}
