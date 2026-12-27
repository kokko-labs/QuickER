using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>値つきで流して、どの値も入るかを確かめる型の変え方 1 つ</summary>
/// <param name="Dialect">方言</param>
/// <param name="From">前の型</param>
/// <param name="To">後の型</param>
/// <param name="InKey">一意制約の列か</param>
internal sealed record SyncTypeChangeValue(string Dialect, string From, string To, bool InKey)
{
    /// <summary>文だけを流す行の名前</summary>
    public string Row =>
        SyncTypeChangeValues.RowName(SyncPassingStatements.ShapeOf(From, To), InKey);
}

/// <summary>計画が制約を名指しせずに通す型の変え方のうち、列の変更の総当たりに値つきの行が無い形と、前の型の端の値</summary>
/// <remarks>
/// <para>
/// 1 つの形につき、前の型の端の値（最大・最小・いちばん長い文字列・末尾の空白・複数バイトの文字）を全部入れた表で、列の型を変える。
/// 一意制約を張れる型は、一意制約の列でも流す（値を丸める変更は、違う 2 つの値を同じ値にしうる）。
/// </para>
/// <para>
/// 形が足りているかは、型の綴りの総当たり（<see cref="SyncTypeSpellings"/>）が確かめる。答えの無い形が出たら、ここへ足す。
/// </para>
/// </remarks>
internal static class SyncTypeChangeValues
{
    /// <summary>MySQL の、U+3042 と U+1F600 を 10 個並べた文字列</summary>
    private const string MySqlWide =
        "REPEAT(CONVERT(X'E38182' USING utf8mb4), 10);REPEAT(CONVERT(X'F09F9880' USING utf8mb4), 10)";

    /// <summary>Oracle の U+3042（UTF-8 で 3 バイト）</summary>
    private const string OracleWide = "CHR(14909826)";

    /// <summary>方言・前の型・前の型の端の値・後の型（どちらも <c>;</c> 区切り）</summary>
    private static readonly (string Dialect, string From, string Values, string To)[] Table =
    [
        (DialectNames.MySql, "tinyint", "-128;127;0", "tinyint(1);mediumint;int;bigint"),
        (DialectNames.MySql, "tinyint(1)", "-128;127;0", "tinyint;smallint;mediumint;int;bigint"),
        (
            DialectNames.MySql,
            "tinyint unsigned",
            "0;255",
            "smallint;smallint unsigned;mediumint;mediumint unsigned;int;int unsigned;int unsigned zerofill;bigint;bigint unsigned"
        ),
        (DialectNames.MySql, "smallint", "-32768;32767;0", "int;bigint"),
        (
            DialectNames.MySql,
            "smallint unsigned",
            "0;65535",
            "mediumint;mediumint unsigned;int;int unsigned;int unsigned zerofill;bigint;bigint unsigned"
        ),
        (DialectNames.MySql, "mediumint", "-8388608;8388607;0", "bigint"),
        (
            DialectNames.MySql,
            "mediumint unsigned",
            "0;16777215",
            "int;int unsigned;int unsigned zerofill;bigint;bigint unsigned"
        ),
        (DialectNames.MySql, "int unsigned", "0;4294967295", "int unsigned zerofill"),
        (
            DialectNames.MySql,
            "int unsigned zerofill",
            "0;4294967295",
            "int unsigned;bigint;bigint unsigned"
        ),
        (
            DialectNames.MySql,
            "decimal(10,2)",
            "-99999999.99;99999999.99;0;0.01;0.02",
            "decimal(12,2);decimal(12,4)"
        ),
        (
            DialectNames.MySql,
            "decimal(10,2) unsigned",
            "99999999.99;0;0.01;0.02",
            "decimal(12,2);decimal(12,4);decimal(12,2) unsigned"
        ),
        (
            DialectNames.MySql,
            "float unsigned",
            "0;3.402823e38;1.175494e-38;0.001;0.002",
            "float;float(6,2) unsigned;double;double unsigned"
        ),
        (
            DialectNames.MySql,
            "float(6,2)",
            "-9999.99;9999.99;0;0.01;0.02",
            "float;float(10,2);double"
        ),
        (
            DialectNames.MySql,
            "float(6,2) unsigned",
            "9999.99;0;0.01;0.02",
            "float;float unsigned;float(6,2);float(10,2);float(10,2) unsigned;double;double unsigned"
        ),
        (DialectNames.MySql, "float(10,2) unsigned", "99999992;0;0.01;0.02", "float(6,2) unsigned"),
        (
            DialectNames.MySql,
            "double unsigned",
            "0;1.7976931348623157e308;2.2250738585072014e-308;0.001;0.002",
            "double;double(6,2) unsigned"
        ),
        (DialectNames.MySql, "double(6,2)", "-9999.99;9999.99;0;0.01;0.02", "double;double(10,2)"),
        (
            DialectNames.MySql,
            "double(6,2) unsigned",
            "9999.99;0;0.01;0.02",
            "double;double unsigned;double(6,2);double(10,2);double(10,2) unsigned"
        ),
        (
            DialectNames.MySql,
            "double(10,2) unsigned",
            "99999999.99;0;0.01;0.02",
            "double(6,2) unsigned"
        ),
        (
            DialectNames.MySql,
            "time(3)",
            "'-838:59:59.000';'838:59:59.000';'00:00:00.001';'00:00:00.002'",
            "time(6)"
        ),
        (
            DialectNames.MySql,
            "char(10)",
            $"'';'a';'aaaaaaaaaa';{MySqlWide}",
            "varchar(10);varchar(20)"
        ),
        (DialectNames.MySql, "varchar(10)", $"'';'a';'a ';'aaaaaaaaaa';{MySqlWide}", "char(20)"),
        (
            DialectNames.MySql,
            "char(10) CHARACTER SET latin1",
            "'';'a';'aaaaaaaaaa';REPEAT(CONVERT(X'E9' USING latin1), 10)",
            "char(20) CHARACTER SET latin1;varchar(10) CHARACTER SET latin1;varchar(20) CHARACTER SET latin1"
        ),
        (
            DialectNames.MySql,
            // 既定の照合順序が末尾の空白を無視するので、空白だけが違う 2 つの値は一意制約の列に入らない
            "varchar(10) CHARACTER SET latin1",
            "'';'a';'b ';'aaaaaaaaaa';REPEAT(CONVERT(X'E9' USING latin1), 10)",
            "char(10) CHARACTER SET latin1;char(20) CHARACTER SET latin1;varchar(20) CHARACTER SET latin1"
        ),
        (
            DialectNames.MySql,
            "tinytext",
            "'';'a ';REPEAT('a', 255);REPEAT(CONVERT(X'F09F9880' USING utf8mb4), 63)",
            "text(50);mediumtext;longtext"
        ),
        (
            DialectNames.MySql,
            "text(50)",
            "'';'a ';REPEAT('a', 255);REPEAT(CONVERT(X'F09F9880' USING utf8mb4), 63)",
            "text(80);text;mediumtext;longtext"
        ),
        (DialectNames.MySql, "binary(2)", "X'0000';X'0100';X'FFFF'", "varbinary(4)"),
        (
            DialectNames.MySql,
            "varbinary(2)",
            "X'';X'00';X'0000';X'FF';X'FFFF'",
            "binary(2);binary(4)"
        ),
        (
            DialectNames.MySql,
            "tinyblob",
            "X'';X'00';REPEAT(X'FF', 255)",
            "blob(50);mediumblob;longblob"
        ),
        (
            DialectNames.MySql,
            "blob(50)",
            "X'';X'00';REPEAT(X'FF', 255)",
            "blob(80);blob;mediumblob;longblob"
        ),
        (DialectNames.Oracle, "NUMBER(5)", "-99999;99999;0", "NUMBER;NUMBER(10,2);NUMBER(*,2)"),
        (
            DialectNames.Oracle,
            "NUMBER(10,2)",
            "-99999999.99;99999999.99;0;0.01;0.02",
            "NUMBER(12,4)"
        ),
        (
            DialectNames.Oracle,
            "NUMBER(*,2)",
            "-999999999999999999999999999999999999.99;999999999999999999999999999999999999.99;0;0.01;0.02",
            "NUMBER;NUMBER(*,4)"
        ),
        (
            DialectNames.Oracle,
            "CHAR(10)",
            $"'a';'aaaaaaaaaa';{OracleWide} || {OracleWide} || {OracleWide} || 'a'",
            "CHAR(20 CHAR);VARCHAR2(10);VARCHAR2(20);VARCHAR2(20 CHAR);NCHAR(20);NVARCHAR2(20)"
        ),
        (
            DialectNames.Oracle,
            "CHAR(20)",
            $"'a';RPAD('a', 20, 'a');REPLACE(RPAD('a', 6, 'a'), 'a', {OracleWide}) || 'aa'",
            "VARCHAR2(20 CHAR)"
        ),
        (
            DialectNames.Oracle,
            "CHAR(20 CHAR)",
            $"'a';RPAD('a', 20, 'a');REPLACE(RPAD('a', 20, 'a'), 'a', {OracleWide})",
            "CHAR(40 CHAR);VARCHAR2(20 CHAR);VARCHAR2(40 CHAR)"
        ),
        (
            DialectNames.Oracle,
            "VARCHAR2(10)",
            $"'a';'a ';'aaaaaaaaaa';{OracleWide} || {OracleWide} || {OracleWide} || 'a'",
            "CHAR(20);CHAR(20 CHAR)"
        ),
        (
            DialectNames.Oracle,
            "VARCHAR2(20)",
            $"'a';'a ';RPAD('a', 20, 'a');REPLACE(RPAD('a', 6, 'a'), 'a', {OracleWide}) || 'aa'",
            "CHAR(20 CHAR)"
        ),
        (
            DialectNames.Oracle,
            "VARCHAR2(20 CHAR)",
            $"'a';'a ';RPAD('a', 20, 'a');REPLACE(RPAD('a', 20, 'a'), 'a', {OracleWide})",
            "CHAR(20 CHAR);CHAR(40 CHAR)"
        ),
        (
            DialectNames.Oracle,
            "NCHAR(10)",
            $"'a';'aaaaaaaaaa';REPLACE(RPAD('a', 10, 'a'), 'a', {OracleWide})",
            "NVARCHAR2(10);NVARCHAR2(20)"
        ),
        (
            DialectNames.Oracle,
            "NVARCHAR2(10)",
            $"'a';'a ';'aaaaaaaaaa';REPLACE(RPAD('a', 10, 'a'), 'a', {OracleWide})",
            "NCHAR(10);NCHAR(20)"
        ),
        (
            DialectNames.Oracle,
            "INTERVAL DAY(2) TO SECOND(3)",
            "INTERVAL '-99 23:59:59.999' DAY TO SECOND;INTERVAL '99 23:59:59.999' DAY TO SECOND;INTERVAL '0 00:00:00.001' DAY TO SECOND",
            "INTERVAL DAY(3) TO SECOND(6)"
        ),
    ];

    /// <summary>前の型の端の値（SQL の式）</summary>
    public static IReadOnlyList<string> Of(string dialect, string type) =>
        Table.Single(row => row.Dialect == dialect && row.From == type).Values.Split(';');

    /// <summary>値つきで流す変え方の全部</summary>
    public static IReadOnlyList<SyncTypeChangeValue> All { get; } =
    [
        .. from row in Table
        from to in row.To.Split(';')
        from inKey in new[] { false, true }
        where !inKey || SyncPassingStatements.KeepsKeyValues(row.From, to)
        select new SyncTypeChangeValue(row.Dialect, row.From, to, inKey),
    ];

    /// <summary>行の名前</summary>
    public static string RowName(string shape, bool inKey) =>
        $"alter-values{(inKey ? "-in-key" : "")} {shape}";
}
