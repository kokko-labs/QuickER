using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Tests.TestSupport.ValuePools;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 列の変更の総当たりの行：広げる変更と狭める変更の境目（桁・精度の省略・符号・文字集合・選択肢の並び・時間帯）
/// </summary>
/// <remarks>
/// <para>
/// 狭める行は、入らない値の行を持ち、外部キーを付け直す行と組にする。広げる行は、どの値も入ると言い切れる組だけを置く
/// （<see cref="SyncColumnChangeRow.DeclaredRefusable"/> が偽＝宣言が断られうると答えてはいけない）。
/// </para>
/// </remarks>
internal static partial class SyncColumnChangeRows
{
    /// <summary>台帳の項目：型の変更が既存の行で断られるかの判定</summary>
    public const string TypeChangeItem = BranchAxisLedgerEntries.TypeChangeItem;

    /// <summary>台帳の項目：NOT NULL の列の追加が既存の行で断られるかの判定</summary>
    public const string AddColumnItem = BranchAxisLedgerEntries.AddColumnItem;

    /// <summary>型の組 1 つ</summary>
    /// <param name="Slug">行の Id の後ろ</param>
    /// <param name="From">DB の列の型</param>
    /// <param name="To">目標の図の型</param>
    /// <param name="Value">行の値（SQL のリテラル）</param>
    /// <param name="Error">DB が断るときのエラーの文の断片（通る組は null）</param>
    /// <param name="OtherValue">2 行目の値（反対の端・ほかの文字。要らなければ null）</param>
    private sealed record TypePair(
        string Slug,
        string From,
        string To,
        string Value,
        string? Error = null,
        string? OtherValue = null
    );

    /// <summary>Oracle の DATE の上の端</summary>
    private const string LastDate = "TO_DATE('9999-12-31 23:59:59', 'YYYY-MM-DD HH24:MI:SS')";

    /// <summary>Oracle の DATE の下の端（紀元前 4712 年）</summary>
    private const string FirstDate = "DATE '-4712-01-01'";

    /// <summary>型の書き方の判定は通るが、MySQL と Oracle のこの行の型には付かない語</summary>
    public const string MisplacedWord = "without time zone";

    /// <summary>MySQL の使えない日時のリテラル</summary>
    private const string ZeroDateTime = "'0000-00-00 00:00:00'";

    /// <summary>絵文字だけの文字列のリテラル（1 文字が UTF-8 で 4 バイト・UTF-16 で 2 単位）</summary>
    private static string FullOfEmoji(int count) =>
        "'" + string.Concat(Enumerable.Repeat(TextEdges.GrinningFace, count)) + "'";

    /// <summary>ASCII の 1 文字を並べた文字列のリテラル</summary>
    private static string FullOfAscii(int count) => "'" + new string('x', count) + "'";

    /// <summary>型の組から行を作る（断られる組は、外部キーを付け直す行と付け直さない行の 2 行）</summary>
    private static IEnumerable<SyncColumnChangeRow> FromPairs(
        string dialect,
        ColumnChange change,
        params TypePair[] pairs
    ) =>
        pairs.SelectMany(pair =>
        {
            string[] values = pair.OtherValue is { } other ? [pair.Value, other] : [pair.Value];
            var row = TypeChange(dialect, change, pair.Slug, pair.From, pair.To, values) with
            {
                LedgerItem = TypeChangeItem,
            };

            return pair.Error is { } error ? row.Refused(error).WithAndWithoutForeignKey() : [row];
        });

    /// <summary>
    /// 後ろに、その型には付かない語を書いた型へ変える行（文が DB に断られるので、計画は桁や長さが広がっていても必ず名指しする）
    /// </summary>
    private static IEnumerable<SyncColumnChangeRow> WithMisplacedWord(
        string dialect,
        string error,
        params (string Slug, string From, string To)[] pairs
    ) =>
        BrokenTypes(
            dialect,
            error,
            pairs
                .Select(pair =>
                    (pair.Slug + "-unknown-word", pair.From, $"{pair.To} {MisplacedWord}")
                )
                .ToArray()
        );

    /// <summary>
    /// 行の値に依らず DB に断られる型へ変える行（桁や長さが広がっていても、計画は必ず名指しする）
    /// </summary>
    private static IEnumerable<SyncColumnChangeRow> BrokenTypes(
        string dialect,
        string error,
        params (string Slug, string From, string To)[] pairs
    ) =>
        pairs.Select(pair =>
            TypeChange(dialect, ColumnChange.Widen, pair.Slug, pair.From, pair.To)
                .Refused(error)
                .WithForeignKey() with
            {
                BrokenStatement = true,
                Data = ColumnData.None,
                LedgerItem = TypeChangeItem,
            }
        );

    /// <summary>MySQL の境目の行</summary>
    private static IEnumerable<SyncColumnChangeRow> MySqlBoundaryRows()
    {
        const string my = DialectNames.MySql;
        const string outOfRange = "Out of range value";
        const string required = SyncColumnChangeRunner.RequiredValue;

        return
        [
            .. FromPairs(
                my,
                ColumnChange.Widen,
                new("char", "char(5)", "char(10)", FullOfEmoji(5)),
                new("binary", "binary(4)", "binary(16)", "X'FFFFFFFF'"),
                // 小数の精度を省いた綴りは (10,0)
                new("decimal-omitted", "decimal", "decimal(12,2)", "9999999999"),
                new(
                    "decimal-unsigned-signed",
                    "decimal(10,2) unsigned",
                    "decimal(10,2)",
                    "99999999.99"
                ),
                new("tinyint-smallint", "tinyint", "smallint", "-128", OtherValue: "127"),
                new("smallint-mediumint", "smallint", "mediumint", "-32768", OtherValue: "32767"),
                new("mediumint-int", "mediumint", "int", "-8388608", OtherValue: "8388607"),
                new("int-unsigned-bigint", "int unsigned", "bigint", "4294967295"),
                new(
                    "int-unsigned-bigint-unsigned",
                    "int unsigned",
                    "bigint unsigned",
                    "4294967295"
                ),
                new(
                    "int-zerofill",
                    "int(6) unsigned zerofill",
                    "bigint(10) unsigned zerofill",
                    "4294967295"
                ),
                // national の綴りでも、文字列の列は今の文字集合と照合順序を保つ
                new("varchar-national", "varchar(20)", "national varchar(50)", FullOfEmoji(20)),
                new("text-mediumtext", "text", "mediumtext", "REPEAT('x', 65535)"),
                new("mediumtext-longtext", "mediumtext", "longtext", "REPEAT('x', 16777215)"),
                new("tinyblob-blob", "tinyblob", "blob", "REPEAT(X'FF', 255)"),
                new("blob-mediumblob", "blob", "mediumblob", "REPEAT(X'FF', 65535)"),
                new("mediumblob-longblob", "mediumblob", "longblob", "REPEAT(X'FF', 16777215)"),
                new(
                    "linestring-geometry",
                    "linestring",
                    "geometry",
                    "ST_GeomFromText('LINESTRING(0 0, 1 1)')"
                )
            ),
            // 日付の型は、ふつうの値なら広げて入る（どの値も入るとは言い切れない＝下のゼロの日付の行）。小数秒の桁を省いた綴りは 0 桁
            .. FromPairs(
                    my,
                    ColumnChange.Widen,
                    new TypePair(
                        "timestamp-omitted",
                        "timestamp",
                        "timestamp(6)",
                        "'2038-01-19 03:14:07'",
                        OtherValue: "'1970-01-01 00:00:01'"
                    ),
                    new TypePair(
                        "datetime-digits",
                        "datetime(3)",
                        "datetime(6)",
                        "'9999-12-31 23:59:59.999'"
                    )
                )
                .Select(row => row with { FitsEveryValue = false }),
            // 使えない日付 0000-00-00 を持つ列は、桁を増やすだけでも、別の日付の型へ変えても断られる
            .. FromPairs(
                    my,
                    ColumnChange.Narrow,
                    new TypePair(
                        "datetime-zero-date",
                        "datetime",
                        "datetime(6)",
                        ZeroDateTime,
                        "Incorrect datetime value"
                    ),
                    new TypePair(
                        "timestamp-zero-date",
                        "timestamp",
                        "timestamp(6)",
                        ZeroDateTime,
                        "Incorrect datetime value"
                    )
                )
                .Concat(
                    FromPairs(
                        my,
                        ColumnChange.OtherKind,
                        new TypePair(
                            "date-datetime-zero-date",
                            "date",
                            "datetime",
                            "'0000-00-00'",
                            "Incorrect datetime value"
                        ),
                        new TypePair(
                            "timestamp-datetime-zero-date",
                            "timestamp(3)",
                            "datetime(3)",
                            ZeroDateTime,
                            "Incorrect datetime value"
                        )
                    )
                )
                .Select(row => row with { IgnoresInsertErrors = true }),
            // 選択肢は番号でなく文字で写るので、並べ替えても全部の値が入る
            .. new TypePair[]
            {
                new("enum-reordered", "enum('a','b')", "enum('b','c','a')", "'a'"),
                new("set-reordered", "set('a','b')", "set('b','c','a')", "'a,b'"),
            }.Select(pair =>
                TypeChange(my, ColumnChange.Widen, pair.Slug, pair.From, pair.To, pair.Value) with
                {
                    LedgerItem = TypeChangeItem,
                    Members = ["a", "b"],
                }
            ),
            .. FromPairs(
                my,
                ColumnChange.Narrow,
                // 小数は、整数部の桁だけ・スケールだけが減る形と、丸めが上限を押し出す形
                new(
                    "decimal-integer-digits",
                    "decimal(10,2)",
                    "decimal(11,4)",
                    "12345678.12",
                    outOfRange
                ),
                new("decimal-scale", "decimal(10,2)", "decimal(9,1)", "99999999.99", outOfRange),
                new("decimal-to-omitted", "decimal(12,0)", "decimal", "123456789012", outOfRange),
                new("smallint-tinyint", "smallint", "tinyint", "300", outOfRange),
                new("int-unsigned-int", "int unsigned", "int", "3000000000", outOfRange),
                new(
                    "timestamp-max",
                    "timestamp(6)",
                    "timestamp",
                    "'2038-01-19 03:14:07.999999'",
                    "Incorrect datetime value"
                ),
                // 新しい文字集合が持たない文字
                new(
                    "varchar-latin1",
                    "varchar(20)",
                    "varchar(50) CHARACTER SET latin1",
                    "'\u3042'",
                    "Incorrect string value"
                ),
                // 長さを書かない型でも、文字集合を変えれば入らない文字がある
                new(
                    "text-latin1",
                    "text",
                    "text CHARACTER SET latin1",
                    "'\u3042'",
                    "Incorrect string value"
                ),
                new("enum-replaced", "enum('a','b')", "enum('a','c')", "'b'", "Data truncated")
            ),
            .. FromPairs(
                my,
                ColumnChange.OtherKind,
                new("date-datetime", "date", "datetime", "'9999-12-31'"),
                new(
                    "timestamp-datetime",
                    "timestamp(3)",
                    "datetime(3)",
                    "'2038-01-19 03:14:07.999'"
                )
            ),
            // 浮動小数の桁の指定を縮めても（整数部だけ・小数部だけ）、指定の無い列へ付けても、MySQL は既にある値を確かめない
            .. FromPairs(
                    my,
                    ColumnChange.Narrow,
                    new TypePair("float-digits", "float(10,2)", "float(6,2)", "99999999.99"),
                    new TypePair("float-scale", "float(10,2)", "float(10,1)", "99999999.99"),
                    new TypePair("double-scale", "double(10,2)", "double(10,1)", "99999999.99"),
                    new TypePair("float-to-digits", "float", "float(10,2)", "3.4028234e38"),
                    new TypePair("double-to-digits", "double", "double(10,2)", "1e300")
                )
                .Select(row => row with { FitsEveryValue = true }),
            .. WithMisplacedWord(
                my,
                "You have an error in your SQL syntax",
                ("int", "int", "bigint"),
                ("decimal", "decimal(10,2)", "decimal(12,2)"),
                ("float", "float", "double"),
                ("varchar", "varchar(20)", "varchar(50)"),
                ("text", "text", "longtext"),
                ("bit", "bit(4)", "bit(8)")
            ),
            // 型の長さ・桁の上限まで広げる（varchar と varbinary は、1 行の合計の長さの上限に収まるところまで）
            .. FromPairs(
                my,
                ColumnChange.Widen,
                new("char-longest", "char(5)", "char(255)", FullOfEmoji(5)),
                new("binary-longest", "binary(4)", "binary(255)", "X'FFFFFFFF'"),
                new("varchar-long", "varchar(20)", "varchar(16000)", FullOfEmoji(20)),
                new("varbinary-long", "varbinary(4)", "varbinary(65000)", "X'FFFFFFFF'"),
                new("decimal-longest", "decimal(10,2)", "decimal(65,30)", "99999999.99"),
                new("time-longest", "time", "time(6)", "'838:59:59'")
            ),
            // 上限を 1 つ超えると、行の値に依らず断られる
            .. BrokenTypes(
                my,
                "Column length too big",
                ("char-over-limit", "char(5)", "char(256)"),
                ("binary-over-limit", "binary(4)", "binary(256)"),
                ("varchar-over-limit", "varchar(20)", "varchar(16384)"),
                (
                    "varchar-charset-over-limit",
                    "varchar(20) CHARACTER SET utf8mb4",
                    "varchar(16384) CHARACTER SET utf8mb4"
                )
            ),
            .. BrokenTypes(
                my,
                "Row size too large",
                ("varbinary-over-limit", "varbinary(4)", "varbinary(65533)")
            ),
            .. BrokenTypes(
                my,
                "Too-big precision",
                ("decimal-over-limit", "decimal(10,2)", "decimal(66,2)"),
                ("time-over-limit", "time", "time(7)")
            ),
            .. BrokenTypes(
                my,
                "Too big scale",
                ("decimal-scale-over-limit", "decimal(10,2)", "decimal(65,31)")
            ),
            // 日付の列の追加の隣の型
            .. (
                Add(my, "datetime-digits", "datetime(6)", nullable: false, required, rows: 1) with
                {
                    LedgerItem = AddColumnItem,
                }
            )
                .Refused("Incorrect datetime value")
                .WithAndWithoutForeignKey(),
            .. (
                Add(my, "geometry", "geometry", nullable: false, required, rows: 1) with
                {
                    LedgerItem = AddColumnItem,
                }
            )
                .Refused("Invalid use of NULL value")
                .WithAndWithoutForeignKey(),
            .. new[] { "timestamp(6)", "year" }.Select(type =>
                Add(my, TypeName(type) + "-boundary", type, nullable: false, required, rows: 1) with
                {
                    LedgerItem = AddColumnItem,
                }
            ),
        ];
    }

    /// <summary>Oracle の境目の行</summary>
    private static IEnumerable<SyncColumnChangeRow> OracleBoundaryRows()
    {
        const string ora = DialectNames.Oracle;

        return
        [
            .. FromPairs(
                ora,
                ColumnChange.Widen,
                new("number-digits", "NUMBER(5)", "NUMBER(10)", "99999", OtherValue: "-99999"),
                new("number-both", "NUMBER(10,2)", "NUMBER(12,3)", "99999999.99"),
                new("number-integer", "NUMBER(10)", "INTEGER", "9999999999"),
                new("number-any-precision", "NUMBER(10,2)", "NUMBER(*,2)", "99999999.99"),
                // 精度の * は、行き先の側では上限なし・元の側では 38 桁と読む（行の値の桁は見ない）
                new("number-any-precision-scale", "NUMBER(10,2)", "NUMBER(*,4)", "99999999.99"),
                new("integer-any-scale", "INTEGER", "NUMBER(*,2)", "POWER(10, 39)"),
                new("integer-number-38", "INTEGER", "NUMBER(38)", "POWER(10, 39)"),
                new("float-number", "FLOAT(63)", "NUMBER", "9.99E125"),
                // 桁を省いた綴り：FLOAT は 126・TIMESTAMP は 6・INTERVAL は年と日が 2 で秒が 6
                new("float-omitted", "FLOAT(63)", "FLOAT", "9.99E125"),
                new(
                    "timestamp-omitted",
                    "TIMESTAMP(3)",
                    "TIMESTAMP",
                    "TIMESTAMP '9999-12-31 23:59:59.999'"
                ),
                new(
                    "interval-day-omitted",
                    "INTERVAL DAY(1) TO SECOND(3)",
                    "INTERVAL DAY TO SECOND",
                    "INTERVAL '9 23:59:59.999' DAY(1) TO SECOND(3)"
                ),
                new(
                    "interval-year-omitted",
                    "INTERVAL YEAR(1) TO MONTH",
                    "INTERVAL YEAR TO MONTH",
                    "INTERVAL '9-11' YEAR(1) TO MONTH"
                ),
                new(
                    "char-byte-char",
                    "CHAR(5)",
                    "CHAR(5 CHAR)",
                    FullOfAscii(5),
                    OtherValue: FullOfEmoji(1)
                ),
                // 空白で詰めた値が 2000 バイトを超える長さでも通る
                new(
                    "char-byte-char-longest",
                    "CHAR(2000)",
                    "CHAR(2000 CHAR)",
                    "RPAD('\u3042', 1200, '\u3042')"
                ),
                new(
                    "varchar2-byte-longer-char",
                    "VARCHAR2(20)",
                    "VARCHAR2(50 CHAR)",
                    FullOfAscii(20),
                    OtherValue: FullOfEmoji(5)
                )
            ),
            // 型の長さ・桁の上限まで広げる
            .. FromPairs(
                ora,
                ColumnChange.Widen,
                new("char-longest", "CHAR(5)", "CHAR(2000)", FullOfAscii(5)),
                new("nchar-longest", "NCHAR(5)", "NCHAR(1000)", FullOfEmoji(2)),
                new("varchar2-longest", "VARCHAR2(20)", "VARCHAR2(4000)", FullOfAscii(20)),
                new(
                    "varchar2-char-longest",
                    "VARCHAR2(20 CHAR)",
                    "VARCHAR2(4000 CHAR)",
                    FullOfEmoji(20)
                ),
                new("nvarchar2-longest", "NVARCHAR2(20)", "NVARCHAR2(2000)", FullOfEmoji(10)),
                new("raw-longest", "RAW(4)", "RAW(2000)", "HEXTORAW('FFFFFFFF')"),
                new("number-longest", "NUMBER(10,2)", "NUMBER(38,2)", "99999999.99"),
                new("timestamp-longest", "TIMESTAMP(3)", "TIMESTAMP(9)", LastDate)
            ),
            // 上限を 1 つ超えると、行の値に依らず断られる
            .. BrokenTypes(
                ora,
                "ORA-00910",
                ("char-over-limit", "CHAR(5)", "CHAR(2001)"),
                ("nchar-over-limit", "NCHAR(5)", "NCHAR(1001)"),
                ("varchar2-over-limit", "VARCHAR2(20)", "VARCHAR2(4001)"),
                ("varchar2-char-over-limit", "VARCHAR2(20 CHAR)", "VARCHAR2(4001 CHAR)"),
                ("nvarchar2-over-limit", "NVARCHAR2(20)", "NVARCHAR2(2001)"),
                ("varchar2-nvarchar2-over-limit", "VARCHAR2(20)", "NVARCHAR2(2001)"),
                ("raw-over-limit", "RAW(4)", "RAW(2001)")
            ),
            .. BrokenTypes(ora, "ORA-01727", ("number-over-limit", "NUMBER(10,2)", "NUMBER(39,2)")),
            .. BrokenTypes(
                ora,
                "ORA-30088",
                ("timestamp-over-limit", "TIMESTAMP(3)", "TIMESTAMP(10)")
            ),
            .. FromPairs(
                ora,
                ColumnChange.Narrow,
                new(
                    "number-integer-digits",
                    "NUMBER(10,2)",
                    "NUMBER(11,4)",
                    "1",
                    MustBeEmptyToShrink
                ),
                new("number-scale", "NUMBER(10,2)", "NUMBER(9,1)", "1", MustBeEmptyToShrink),
                new(
                    "number-scale-longer",
                    "NUMBER(10,2)",
                    "NUMBER(12,1)",
                    "1",
                    MustBeEmptyToShrink
                ),
                // 精度の * は元の側では 38 桁と読むので、整数部が 36 桁になる NUMBER(38,2) は断られる
                new("integer-scale", "INTEGER", "NUMBER(38,2)", "1", MustBeEmptyToShrink),
                new("number-any-scale", "NUMBER", "NUMBER(*,2)", "1", MustBeEmptyToShrink),
                new("number-float", "NUMBER", "FLOAT", "1", MustBeEmptyToShrink),
                new("float-omitted", "FLOAT", "FLOAT(63)", "1", MustBeEmptyToShrink),
                new(
                    "timestamp-omitted",
                    "TIMESTAMP",
                    "TIMESTAMP(3)",
                    "SYSTIMESTAMP",
                    MustBeEmptyToShrinkFields
                ),
                new(
                    "timestamp-to-omitted",
                    "TIMESTAMP(9)",
                    "TIMESTAMP",
                    "SYSTIMESTAMP",
                    MustBeEmptyToShrinkFields
                ),
                new(
                    "interval-seconds",
                    "INTERVAL DAY(2) TO SECOND(6)",
                    "INTERVAL DAY(2) TO SECOND(3)",
                    "INTERVAL '1' DAY",
                    MustBeEmptyToShrinkFields
                ),
                new(
                    "interval-day-omitted",
                    "INTERVAL DAY TO SECOND",
                    "INTERVAL DAY(1) TO SECOND(6)",
                    "INTERVAL '1' DAY",
                    MustBeEmptyToShrinkFields
                ),
                new(
                    "interval-year-omitted",
                    "INTERVAL YEAR TO MONTH",
                    "INTERVAL YEAR(1) TO MONTH",
                    "INTERVAL '1' YEAR",
                    MustBeEmptyToShrinkFields
                )
            ),
            .. FromPairs(
                    ora,
                    ColumnChange.OtherKind,
                    new TypePair(
                        "date-timestamp-seconds",
                        "DATE",
                        "TIMESTAMP(0)",
                        LastDate,
                        OtherValue: FirstDate
                    ),
                    new TypePair(
                        "date-timestamp-digits",
                        "DATE",
                        "TIMESTAMP(9)",
                        LastDate,
                        OtherValue: FirstDate
                    )
                )
                .Select(row => row with { FitsEveryValue = true }),
            .. FromPairs(
                    ora,
                    ColumnChange.OtherKind,
                    new TypePair(
                        "varchar2-nvarchar2-longer",
                        "VARCHAR2(20)",
                        "NVARCHAR2(50)",
                        FullOfAscii(20),
                        OtherValue: FullOfEmoji(5)
                    ),
                    new TypePair(
                        "varchar2-char-nvarchar2-double",
                        "VARCHAR2(20 CHAR)",
                        "NVARCHAR2(40)",
                        FullOfEmoji(20)
                    ),
                    new TypePair(
                        "varchar2-nvarchar2-longest",
                        "VARCHAR2(20)",
                        "NVARCHAR2(2000)",
                        FullOfAscii(20),
                        OtherValue: FullOfEmoji(5)
                    ),
                    // 固定長からは、固定長へも可変長へも（空白で詰めた値も長さに収まる）
                    new TypePair(
                        "char-nchar",
                        "CHAR(5)",
                        "NCHAR(5)",
                        FullOfAscii(5),
                        OtherValue: FullOfEmoji(1)
                    ),
                    new TypePair(
                        "char-nvarchar2",
                        "CHAR(5)",
                        "NVARCHAR2(5)",
                        FullOfAscii(5),
                        OtherValue: FullOfEmoji(1)
                    ),
                    new TypePair(
                        "char-char-nchar-double",
                        "CHAR(5 CHAR)",
                        "NCHAR(10)",
                        FullOfEmoji(5)
                    ),
                    new TypePair(
                        "char-char-nvarchar2-double",
                        "CHAR(5 CHAR)",
                        "NVARCHAR2(10)",
                        FullOfEmoji(5)
                    )
                )
                .Select(row =>
                    row with
                    {
                        FitsEveryValue = true,
                        AlsoChanges = ["CHARACTER_SET_NAME"],
                    }
                ),
            // LONG は LOB へ変えられる（逆と、LOB どうしは断られる）
            .. FromPairs(
                    ora,
                    ColumnChange.OtherKind,
                    new TypePair("long-clob", "LONG", "CLOB", FullOfEmoji(5)),
                    new TypePair("long-raw-blob", "LONG RAW", "BLOB", "HEXTORAW('FFFF')")
                )
                .Select(row => row.FitsWithoutProof()),
            .. FromPairs(
                ora,
                ColumnChange.OtherKind,
                new(
                    "binary-float-double",
                    "BINARY_FLOAT",
                    "BINARY_DOUBLE",
                    "1",
                    MustBeEmptyToChangeType
                ),
                new(
                    "timestamp-ltz",
                    "TIMESTAMP(6)",
                    "TIMESTAMP(6) WITH LOCAL TIME ZONE",
                    "SYSTIMESTAMP",
                    MustBeEmptyToChangeType
                ),
                new(
                    "ltz-tz",
                    "TIMESTAMP(6) WITH LOCAL TIME ZONE",
                    "TIMESTAMP(6) WITH TIME ZONE",
                    "SYSTIMESTAMP",
                    MustBeEmptyToChangeType
                ),
                new(
                    "varchar2-nvarchar2-shorter",
                    "VARCHAR2(20)",
                    "NVARCHAR2(5)",
                    "'abcdefgh'",
                    ValueTooBig
                ),
                // 各国語の文字の型の長さは UTF-16 の単位なので、文字の単位の 20 文字は 40 単位になりうる
                new(
                    "varchar2-char-nvarchar2",
                    "VARCHAR2(20 CHAR)",
                    "NVARCHAR2(20)",
                    FullOfEmoji(20),
                    "ORA-12899"
                ),
                new("char-char-nchar", "CHAR(5 CHAR)", "NCHAR(9)", FullOfEmoji(5), "ORA-12899"),
                new(
                    "char-char-nvarchar2",
                    "CHAR(5 CHAR)",
                    "NVARCHAR2(9)",
                    FullOfEmoji(5),
                    "ORA-12899"
                )
            ),
            // 可変長から固定長へは通るが、計画は証明しない
            .. FromPairs(
                    ora,
                    ColumnChange.OtherKind,
                    new TypePair("varchar2-nchar", "VARCHAR2(20)", "NCHAR(20)", FullOfAscii(20))
                )
                .Select(row =>
                    row.FitsWithoutProof() with
                    {
                        AlsoChanges = ["CHARACTER_SET_NAME"],
                    }
                ),
            .. WithMisplacedWord(
                ora,
                "ORA-",
                ("number", "NUMBER(5)", "NUMBER(10)"),
                ("varchar2", "VARCHAR2(20)", "VARCHAR2(50)"),
                ("timestamp", "TIMESTAMP(3)", "TIMESTAMP(6)"),
                ("float", "FLOAT(63)", "FLOAT(126)")
            ),
        ];
    }
}
