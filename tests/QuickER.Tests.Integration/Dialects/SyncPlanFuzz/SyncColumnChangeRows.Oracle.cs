using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Tests.TestSupport.ValuePools;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>列の変更の総当たりの行：Oracle</summary>
internal static partial class SyncColumnChangeRows
{
    /// <summary>行があるだけで断る変更：精度かスケールを減らす</summary>
    private const string MustBeEmptyToShrink = "ORA-01440";

    /// <summary>行があるだけで断る変更：データ型を変える</summary>
    private const string MustBeEmptyToChangeType = "ORA-01439";

    /// <summary>入っている値より短くする変更</summary>
    private const string ValueTooBig = "ORA-01441";

    /// <summary>行があるだけで断る変更：日時・期間の桁を減らす</summary>
    private const string MustBeEmptyToShrinkFields = "ORA-30082";

    /// <summary>LOB の外から LOB への変更</summary>
    private const string InvalidLobAlteration = "ORA-22858";

    /// <summary>LOB から別の型への変更</summary>
    private const string InvalidModification = "ORA-22859";

    /// <summary>説明と NULL の可否</summary>
    private static ColumnChange[] DescribeAndNullability =>
        [ColumnChange.Describe, ColumnChange.Nullability];

    private static IEnumerable<SyncColumnChangeRow> OracleRows() =>
        [
            .. OracleShapes().SelectMany(shape => FromShape(DialectNames.Oracle, shape)),
            .. OracleWidenRows(),
            .. OracleNarrowRows(),
            .. OracleConvertRows(),
            .. OracleNullabilityRows(),
            .. OracleAddRows(),
            .. OracleBoundaryRows(),
        ];

    /// <summary>列の形（説明は注釈の文だけなので、型を書き直す NULL の可否を主に流す）</summary>
    private static IEnumerable<ColumnShape> OracleShapes() =>
        [
            new("integer", "INTEGER", "DEFAULT 7", ColumnDefault.Literal, "7", "1")
            {
                Changes = DescribeAndNullability,
            },
            new(
                "number-expression",
                "NUMBER(10,2)",
                "DEFAULT 1 + 1.5",
                ColumnDefault.Expression,
                "2.5",
                "1"
            )
            {
                Changes = DescribeAndNullability,
            },
            new("binary-double", "BINARY_DOUBLE", Rows: "2.25")
            {
                Changes = DescribeAndNullability,
            },
            new(
                "timestamp-now",
                "TIMESTAMP(6)",
                "DEFAULT SYSTIMESTAMP",
                ColumnDefault.CurrentTime,
                SyncColumnChangeRunner.Now(6),
                "TIMESTAMP '2024-01-02 03:04:05.125'"
            )
            {
                Changes = DescribeAndNullability,
            },
            new(
                "interval",
                "INTERVAL DAY(3) TO SECOND(0)",
                "DEFAULT INTERVAL '1' DAY",
                ColumnDefault.Literal,
                "+001 00:00:00"
            )
            {
                Changes = DescribeAndNullability,
            },
            new(
                "varchar2-non-ascii",
                "VARCHAR2(20)",
                $"DEFAULT '{TextEdges.LatinSmallEAcute}{TextEdges.KanjiNichi}'",
                ColumnDefault.NonAscii,
                TextEdges.LatinSmallEAcute + TextEdges.KanjiNichi,
                "'x'"
            )
            {
                Changes = DescribeAndNullability,
            },
            new(
                "varchar2-emoji",
                "VARCHAR2(20 CHAR)",
                $"DEFAULT 'a{TextEdges.GrinningFace}'",
                ColumnDefault.Emoji,
                "a" + TextEdges.GrinningFace,
                "'x'"
            )
            {
                Changes = DescribeAndNullability,
            },
            new(
                "nvarchar2-expression-emoji",
                "NVARCHAR2(20)",
                $"DEFAULT 'a' || '{TextEdges.GrinningFace}'",
                ColumnDefault.ExpressionNonAscii,
                "a" + TextEdges.GrinningFace,
                "'x'"
            )
            {
                Changes = DescribeAndNullability,
            },
            new(
                "raw-zero",
                "RAW(4)",
                "DEFAULT HEXTORAW('0100')",
                ColumnDefault.ZeroBytes,
                "0100",
                "HEXTORAW('01')"
            )
            {
                Changes = DescribeAndNullability,
            },
            new("clob-literal", "CLOB", "DEFAULT 'abc'", ColumnDefault.Literal, "abc", "'x'")
            {
                Changes = DescribeAndNullability,
            },
            new("clob-not-null", "CLOB", "NOT NULL", Rows: "'x'")
            {
                Value = SyncColumnChangeRunner.RequiredValue,
                Changes = DescribeAndNullability,
            },
            new("nclob", "NCLOB", Rows: "'x'") { Changes = DescribeAndNullability },
            new("nclob-not-null", "NCLOB", "NOT NULL", Rows: "'x'")
            {
                Value = SyncColumnChangeRunner.RequiredValue,
                Changes = [ColumnChange.Nullability],
            },
            new("blob", "BLOB", Rows: "HEXTORAW('0100')") { Changes = DescribeAndNullability },
            new("blob-not-null", "BLOB", "NOT NULL", Rows: "HEXTORAW('0100')")
            {
                Value = SyncColumnChangeRunner.RequiredValue,
                Changes = [ColumnChange.Nullability],
            },
            new("blob-literal", "BLOB", "DEFAULT HEXTORAW('0102')", ColumnDefault.Literal, "0102")
            {
                Changes = DescribeAndNullability,
            },
            // 値を読む手だてが限られる型は、行を置かずに定義だけを見る
            new("bfile", "BFILE") { Changes = DescribeAndNullability },
            new("long", "LONG") { Changes = DescribeAndNullability },
            new("long-raw", "LONG RAW") { Changes = DescribeAndNullability },
            new("rowid", "ROWID") { Changes = DescribeAndNullability },
            new("urowid", "UROWID") { Changes = DescribeAndNullability },
            new("xmltype", "XMLTYPE") { Changes = DescribeAndNullability },
        ];

    /// <summary>広げる行</summary>
    private static IEnumerable<SyncColumnChangeRow> OracleWidenRows()
    {
        const string ora = DialectNames.Oracle;
        const ColumnChange widen = ColumnChange.Widen;

        return
        [
            .. (
                TypeChange(ora, widen, "number", "NUMBER(8,2)", "NUMBER(10,2)", "999999.99") with
                {
                    Attributes = "DEFAULT 1.5",
                    Default = ColumnDefault.Literal,
                    DefaultValue = "1.5",
                }
            ).WithAndWithoutForeignKey(),
            TypeChange(ora, widen, "number-any", "NUMBER(8,2)", "NUMBER", "999999.99"),
            TypeChange(ora, widen, "integer-number", "INTEGER", "NUMBER", "POWER(10, 39)"),
            TypeChange(ora, widen, "float", "FLOAT(10)", "FLOAT(63)", "9.99E125"),
            TypeChange(
                ora,
                widen,
                "timestamp-now",
                "TIMESTAMP(3)",
                "TIMESTAMP(6)",
                "TIMESTAMP '9999-12-31 23:59:59.999'"
            ) with
            {
                Attributes = "DEFAULT SYSTIMESTAMP",
                Default = ColumnDefault.CurrentTime,
                DefaultValue = SyncColumnChangeRunner.Now(6),
                DefaultValueBefore = SyncColumnChangeRunner.Now(3),
            },
            TypeChange(
                ora,
                widen,
                "timestamp-tz",
                "TIMESTAMP(3) WITH TIME ZONE",
                "TIMESTAMP(6) WITH TIME ZONE",
                "TIMESTAMP '9999-12-31 23:59:59.999 +00:00'"
            ),
            TypeChange(
                ora,
                widen,
                "timestamp-ltz",
                "TIMESTAMP(3) WITH LOCAL TIME ZONE",
                "TIMESTAMP(6) WITH LOCAL TIME ZONE",
                // 端の 1 日前（DB とセッションの時間帯の差で、読むときに 9999 年を越えないようにする）
                "TIMESTAMP '9999-12-30 23:59:59.999'"
            ),
            TypeChange(
                ora,
                widen,
                "interval-day",
                "INTERVAL DAY(2) TO SECOND(0)",
                "INTERVAL DAY(9) TO SECOND(6)",
                "INTERVAL '99 23:59:59' DAY(2) TO SECOND(0)"
            ),
            TypeChange(
                ora,
                widen,
                "interval-year",
                "INTERVAL YEAR(2) TO MONTH",
                "INTERVAL YEAR(4) TO MONTH",
                "INTERVAL '99-11' YEAR(2) TO MONTH"
            ),
            TypeChange(
                ora,
                widen,
                "varchar2-emoji",
                "VARCHAR2(20)",
                "VARCHAR2(50)",
                FullOfEmoji(5)
            ) with
            {
                Attributes = $"DEFAULT '{TextEdges.GrinningFace}'",
                Default = ColumnDefault.Emoji,
                DefaultValue = TextEdges.GrinningFace,
            },
            TypeChange(
                ora,
                widen,
                "varchar2-byte-char",
                "VARCHAR2(20)",
                "VARCHAR2(20 CHAR)",
                FullOfAscii(20)
            ),
            TypeChange(
                ora,
                widen,
                "nvarchar2",
                "NVARCHAR2(20)",
                "NVARCHAR2(50)",
                FullOfEmoji(10)
            ) with
            {
                Attributes = $"DEFAULT '{TextEdges.KanjiNichi}'",
                Default = ColumnDefault.NonAscii,
                DefaultValue = TextEdges.KanjiNichi,
            },
            TypeChange(ora, widen, "char", "CHAR(5)", "CHAR(10)", "'xxxxx'"),
            TypeChange(ora, widen, "nchar", "NCHAR(5)", "NCHAR(10)", "'xxxxx'"),
            TypeChange(ora, widen, "raw", "RAW(8)", "RAW(16)", "HEXTORAW('FFFFFFFFFFFFFFFF')") with
            {
                Attributes = "DEFAULT HEXTORAW('0100')",
                Default = ColumnDefault.ZeroBytes,
                DefaultValue = "0100",
            },
            TypeChange(ora, widen, "expression", "VARCHAR2(20)", "VARCHAR2(50)", "'x'") with
            {
                Attributes = "DEFAULT UPPER('abc')",
                Default = ColumnDefault.Expression,
                DefaultValue = "ABC",
            },
        ];
    }

    /// <summary>狭める行</summary>
    private static IEnumerable<SyncColumnChangeRow> OracleNarrowRows()
    {
        const string ora = DialectNames.Oracle;
        const ColumnChange narrow = ColumnChange.Narrow;

        return
        [
            // 行が無ければ、どの縮小も通る
            TypeChange(ora, narrow, "number-empty", "NUMBER(10,2)", "NUMBER(8,2)") with
            {
                Attributes = "DEFAULT 1.5",
                Default = ColumnDefault.Literal,
                DefaultValue = "1.5",
            },
            TypeChange(ora, narrow, "integer-empty", "NUMBER(10,2)", "INTEGER"),
            TypeChange(ora, narrow, "float-empty", "FLOAT(63)", "FLOAT(10)").WithForeignKey(),
            // 文字列とバイト列は、入っている値が収まれば通る
            TypeChange(ora, narrow, "varchar2-fits", "VARCHAR2(50)", "VARCHAR2(20)", "'x'"),
            TypeChange(ora, narrow, "raw-fits", "RAW(16)", "RAW(8)", "HEXTORAW('01')"),
            // 数は、値が収まるかに依らず、行があるだけで断られる
            .. TypeChange(ora, narrow, "number", "NUMBER(10,2)", "NUMBER(8,2)", "1")
                .Refused(MustBeEmptyToShrink)
                .WithAndWithoutForeignKey(),
            .. TypeChange(ora, narrow, "number-integer", "NUMBER(10,2)", "INTEGER", "1")
                .Refused(MustBeEmptyToShrink)
                .WithAndWithoutForeignKey(),
            .. TypeChange(ora, narrow, "number-any-integer", "NUMBER", "INTEGER", "1")
                .Refused(MustBeEmptyToShrink)
                .WithAndWithoutForeignKey(),
            .. TypeChange(ora, narrow, "number-any", "NUMBER", "NUMBER(10,2)", "1")
                .Refused(MustBeEmptyToShrink)
                .WithAndWithoutForeignKey(),
            .. TypeChange(ora, narrow, "float", "FLOAT(63)", "FLOAT(10)", "1")
                .Refused(MustBeEmptyToShrink)
                .WithAndWithoutForeignKey(),
            .. TypeChange(ora, narrow, "timestamp", "TIMESTAMP(6)", "TIMESTAMP(3)", "SYSTIMESTAMP")
                .Refused(MustBeEmptyToShrinkFields)
                .WithAndWithoutForeignKey(),
            .. TypeChange(
                    ora,
                    narrow,
                    "timestamp-tz",
                    "TIMESTAMP(6) WITH TIME ZONE",
                    "TIMESTAMP(3) WITH TIME ZONE",
                    "SYSTIMESTAMP"
                )
                .Refused(MustBeEmptyToShrinkFields)
                .WithAndWithoutForeignKey(),
            .. TypeChange(
                    ora,
                    narrow,
                    "interval-day",
                    "INTERVAL DAY(9) TO SECOND(6)",
                    "INTERVAL DAY(2) TO SECOND(0)",
                    "INTERVAL '1' DAY"
                )
                .Refused(MustBeEmptyToShrinkFields)
                .WithAndWithoutForeignKey(),
            .. TypeChange(
                    ora,
                    narrow,
                    "interval-year",
                    "INTERVAL YEAR(4) TO MONTH",
                    "INTERVAL YEAR(2) TO MONTH",
                    "INTERVAL '1' YEAR"
                )
                .Refused(MustBeEmptyToShrinkFields)
                .WithAndWithoutForeignKey(),
            .. TypeChange(ora, narrow, "varchar2", "VARCHAR2(100)", "VARCHAR2(5)", "'abcdefgh'")
                .Refused(ValueTooBig)
                .WithAndWithoutForeignKey(),
            // 単位が違う長さは、数だけでは大小が決まらない
            .. TypeChange(
                    ora,
                    narrow,
                    "varchar2-byte-char",
                    "VARCHAR2(100)",
                    "VARCHAR2(50 CHAR)",
                    "RPAD('x', 90, 'x')"
                )
                .Refused(ValueTooBig)
                .WithAndWithoutForeignKey(),
            .. TypeChange(
                    ora,
                    narrow,
                    "varchar2-char-byte",
                    "VARCHAR2(100 CHAR)",
                    "VARCHAR2(50)",
                    "RPAD('x', 90, 'x')"
                )
                .Refused(ValueTooBig)
                .WithAndWithoutForeignKey(),
            .. TypeChange(ora, narrow, "nvarchar2", "NVARCHAR2(100)", "NVARCHAR2(5)", "'abcdefgh'")
                .Refused(ValueTooBig)
                .WithAndWithoutForeignKey(),
            .. TypeChange(ora, narrow, "raw", "RAW(16)", "RAW(2)", "HEXTORAW('010203')")
                .Refused(ValueTooBig)
                .WithAndWithoutForeignKey(),
        ];
    }

    /// <summary>別の種類の型へ変える行</summary>
    private static IEnumerable<SyncColumnChangeRow> OracleConvertRows()
    {
        const string ora = DialectNames.Oracle;
        const ColumnChange convert = ColumnChange.OtherKind;

        return
        [
            // 行が無ければ、LOB の絡まない型の変更は通る
            TypeChange(ora, convert, "integer-varchar2-empty", "INTEGER", "VARCHAR2(20)") with
            {
                AlsoChanges = ["CHARACTER_SET_NAME"],
            },
            TypeChange(ora, convert, "number-binary-float-empty", "NUMBER", "BINARY_FLOAT"),
            TypeChange(ora, convert, "varchar2-raw-empty", "VARCHAR2(20)", "RAW(20)") with
            {
                AlsoChanges = ["CHARACTER_SET_NAME"],
            },
            TypeChange(ora, convert, "date-timestamp", "DATE", "TIMESTAMP(6)", LastDate, FirstDate)
                .WithForeignKey() with
            {
                FitsEveryValue = true,
                Attributes = "DEFAULT SYSDATE",
                Default = ColumnDefault.CurrentTime,
                DefaultValue = SyncColumnChangeRunner.Now(6),
                DefaultValueBefore = SyncColumnChangeRunner.Now(0),
            },
            TypeChange(
                ora,
                convert,
                "varchar2-char",
                "VARCHAR2(5)",
                "CHAR(5)",
                FullOfAscii(5),
                FullOfEmoji(1)
            ) with
            {
                FitsEveryValue = true,
                Attributes = $"DEFAULT '{TextEdges.LatinSmallEAcute}abc'",
                Default = ColumnDefault.NonAscii,
                DefaultValue = TextEdges.LatinSmallEAcute + "abc",
            },
            // 行があるだけで断られる
            .. TypeChange(
                    ora,
                    convert,
                    "timestamp-tz",
                    "TIMESTAMP(6)",
                    "TIMESTAMP(6) WITH TIME ZONE",
                    "SYSTIMESTAMP"
                )
                .Refused(MustBeEmptyToChangeType)
                .WithAndWithoutForeignKey(),
            .. TypeChange(
                    ora,
                    convert,
                    "tz-timestamp",
                    "TIMESTAMP(6) WITH TIME ZONE",
                    "TIMESTAMP(6)",
                    "SYSTIMESTAMP"
                )
                .Refused(MustBeEmptyToChangeType)
                .WithAndWithoutForeignKey(),
            .. TypeChange(ora, convert, "number-binary-double", "NUMBER", "BINARY_DOUBLE", "1")
                .Refused(MustBeEmptyToChangeType)
                .WithAndWithoutForeignKey(),
            .. TypeChange(ora, convert, "varchar2-number", "VARCHAR2(20)", "NUMBER(10)", "'1'")
                .Refused(MustBeEmptyToChangeType)
                .WithAndWithoutForeignKey(),
            // 保った既定値が新しい型に合わない（行が無くても断られる）
            .. (
                (
                    TypeChange(
                        ora,
                        convert,
                        "varchar2-number-default",
                        "VARCHAR2(20)",
                        "NUMBER(10)"
                    ) with
                    {
                        Attributes = "DEFAULT 'abc'",
                        Default = ColumnDefault.Literal,
                        DefaultValue = "abc",
                    }
                ).Refused("ORA-01722") with
                {
                    Data = ColumnData.None,
                }
            ).WithAndWithoutForeignKey(),
            // 各国語の文字の型へは値を変換して変えられ、逆は断られる
            .. (
                TypeChange(
                    ora,
                    convert,
                    "varchar2-nvarchar2",
                    "VARCHAR2(20)",
                    "NVARCHAR2(20)",
                    // 長さはどちらも 20 バイト（各国語の文字の型は UTF-16 の単位で数え、1 文字の単位の数はバイト数を超えない）
                    FullOfAscii(20),
                    FullOfEmoji(5)
                ) with
                {
                    AlsoChanges = ["CHARACTER_SET_NAME"],
                    FitsEveryValue = true,
                }
            ).WithAndWithoutForeignKey(),
            .. TypeChange(
                    ora,
                    convert,
                    "nvarchar2-varchar2",
                    "NVARCHAR2(20)",
                    "VARCHAR2(80)",
                    "'x'"
                )
                .Refused(MustBeEmptyToChangeType)
                .WithAndWithoutForeignKey(),
            .. TypeChange(ora, convert, "raw-varchar2", "RAW(4)", "VARCHAR2(20)", "HEXTORAW('01')")
                .Refused(MustBeEmptyToChangeType)
                .WithAndWithoutForeignKey(),
            // LOB は行に依らず断られる
            .. TypeChange(ora, convert, "varchar2-clob", "VARCHAR2(20)", "CLOB", "'x'")
                .Refused(InvalidLobAlteration)
                .WithAndWithoutForeignKey(),
            .. TypeChange(ora, convert, "clob-nclob", "CLOB", "NCLOB", "'x'")
                .Refused(InvalidModification)
                .WithAndWithoutForeignKey(),
            .. TypeChange(ora, convert, "blob-raw", "BLOB", "RAW(20)", "HEXTORAW('01')")
                .Refused(InvalidModification)
                .WithAndWithoutForeignKey(),
        ];
    }

    /// <summary>NULL のある列を NOT NULL にする行と、型の綴りだけが違う図で LOB の列の NULL の可否を変える行</summary>
    private static IEnumerable<SyncColumnChangeRow> OracleNullabilityRows() =>
        [
            .. WithNull("number-with-null", "NUMBER(10)"),
            .. WithNull("clob-with-null", "CLOB"),
            // 綴りの違いは型の変更でない。型を書くと ORA-22296
            new SyncColumnChangeRow
            {
                Id = "oracle-nullability-clob-lower-case",
                Dialect = DialectNames.Oracle,
                Change = ColumnChange.Nullability,
                From = "CLOB",
                To = "clob",
                Values = ["'x'"],
                Data = ColumnData.Fits,
                DefaultValue = SyncColumnChangeRunner.RequiredValue,
                DefaultValueBefore = SyncColumnChangeRunner.NullValue,
                TargetNullable = false,
            },
        ];

    /// <summary>NULL の行がある列を NOT NULL にする 2 行（断られる）</summary>
    /// <param name="slug">行の Id の後ろ</param>
    /// <param name="type">型</param>
    private static IEnumerable<SyncColumnChangeRow> WithNull(string slug, string type) =>
        new SyncColumnChangeRow
        {
            Id = $"oracle-nullability-{slug}",
            Dialect = DialectNames.Oracle,
            Change = ColumnChange.Nullability,
            From = type,
            Values = ["NULL"],
            TargetNullable = false,
        }
            .Refused("ORA-02296")
            .WithAndWithoutForeignKey();

    /// <summary>列を足す行</summary>
    private static IEnumerable<SyncColumnChangeRow> OracleAddRows()
    {
        const string ora = DialectNames.Oracle;
        const string none = SyncColumnChangeRunner.NullValue;
        const string required = SyncColumnChangeRunner.RequiredValue;

        return
        [
            Add(ora, "integer", "INTEGER", nullable: true, none, rows: 1),
            Add(ora, "number", "NUMBER(10,2)", nullable: false, required, rows: 0),
            Add(ora, "binary-float", "BINARY_FLOAT", nullable: true, none, rows: 1),
            Add(ora, "timestamp", "TIMESTAMP(6)", nullable: true, none, rows: 1),
            Add(ora, "varchar2", "VARCHAR2(20)", nullable: true, none, rows: 1),
            Add(ora, "raw", "RAW(4)", nullable: true, none, rows: 1),
            Add(ora, "clob", "CLOB", nullable: true, none, rows: 1),
            Add(ora, "blob", "BLOB", nullable: true, none, rows: 1),
            // 行のある表へ、既定値の無い NOT NULL の列は足せない
            .. Add(ora, "number-required", "NUMBER(10)", nullable: false, none, rows: 1)
                .Refused("ORA-01758")
                .WithAndWithoutForeignKey(),
        ];
    }
}
