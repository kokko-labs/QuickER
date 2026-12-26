using System.Collections.Generic;
using System.Linq;
using System.Text;
using QuickER.Dialects;
using QuickER.Tests.TestSupport.ValuePools;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>列の変更の総当たりの行：MySQL</summary>
internal static partial class SyncColumnChangeRows
{
    /// <summary>説明・列順</summary>
    private static ColumnChange[] DescribeAndReorder =>
        [ColumnChange.Describe, ColumnChange.Reorder];

    /// <summary>型を変えない変え方の全部</summary>
    private static ColumnChange[] EveryRewrite =>
        [ColumnChange.Describe, ColumnChange.Reorder, ColumnChange.Nullability];

    /// <summary>UTF-8 のバイトを 1 つずつ文字にした文字列（<c>é</c> なら <c>Ã©</c>）</summary>
    private static string Utf8BytesAsCharacters(string text) =>
        Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(text));

    private static IEnumerable<SyncColumnChangeRow> MySqlRows() =>
        [
            .. MySqlShapes().SelectMany(shape => FromShape(DialectNames.MySql, shape)),
            .. FromShape(
                    DialectNames.MySql,
                    new ColumnShape("int", "int", Rows: "1") { Changes = DescribeAndReorder }
                )
                .Select(row => row.WithForeignKey()),
            .. MySqlWidenRows(),
            .. MySqlNarrowRows(),
            .. MySqlConvertRows(),
            .. MySqlNullabilityRows(),
            .. MySqlAddRows(),
            .. MySqlBoundaryRows(),
        ];

    /// <summary>列の形（型ごと・既定値の種類ごと）</summary>
    private static IEnumerable<ColumnShape> MySqlShapes() =>
        [
            // 整数
            new("tinyint-literal", "tinyint", "DEFAULT -5", ColumnDefault.Literal, "-5", "1"),
            new("smallint", "smallint", Rows: "1"),
            new("mediumint", "mediumint", Rows: "1"),
            new("int-literal", "int", "NOT NULL DEFAULT 7", ColumnDefault.Literal, "7", "1")
            {
                Changes = EveryRewrite,
            },
            new("int-expression", "int", "DEFAULT (1 + 2)", ColumnDefault.Expression, "3")
            {
                Changes = DescribeAndReorder,
            },
            new("bigint-unsigned", "bigint unsigned", Rows: "18446744073709551615"),
            new(
                "int-zerofill",
                "int(6) unsigned zerofill",
                "DEFAULT 5",
                ColumnDefault.Literal,
                "000005",
                "1"
            ),
            new("year-literal", "year", "DEFAULT 2024", ColumnDefault.Literal, "2024", "2001"),
            // 小数
            new(
                "decimal-literal",
                "decimal(10,2)",
                "DEFAULT 1.50",
                ColumnDefault.Literal,
                "1.50",
                "2.25"
            )
            {
                Changes = EveryRewrite,
            },
            new("decimal-unsigned", "decimal(10,2) unsigned", Rows: "2.25"),
            // 浮動小数点
            new("float-literal", "float", "DEFAULT 1.5", ColumnDefault.Literal, "1.5", "2.25"),
            new(
                "double-expression",
                "double",
                "DEFAULT (1.5 * 2)",
                ColumnDefault.Expression,
                "3",
                "2.25"
            )
            {
                Changes = EveryRewrite,
            },
            // ビット列（16 進で読む）
            new("bit-literal", "bit(8)", "DEFAULT b'101'", ColumnDefault.Literal, "5", "b'11'"),
            new("bit-zero", "bit(8)", "DEFAULT b'0'", ColumnDefault.ZeroBytes, "0", "b'11'")
            {
                Changes = EveryRewrite,
            },
            new("bit-expression", "bit(8)", "DEFAULT (1 + 2)", ColumnDefault.Expression, "3"),
            // 日付と時刻
            new(
                "date-literal",
                "date",
                "DEFAULT '2024-01-02'",
                ColumnDefault.Literal,
                "2024-01-02",
                "'2024-03-04'"
            )
            {
                Changes = EveryRewrite,
            },
            new(
                "date-expression",
                "date",
                "DEFAULT (DATE '2024-01-02' + INTERVAL 1 DAY)",
                ColumnDefault.Expression,
                "2024-01-03"
            ),
            new(
                "time-3-literal",
                "time(3)",
                "DEFAULT '10:11:12.125'",
                ColumnDefault.Literal,
                "10:11:12.125"
            ),
            new(
                "datetime-literal",
                "datetime",
                "DEFAULT '2024-01-02 03:04:05'",
                ColumnDefault.Literal,
                "2024-01-02 03:04:05"
            ),
            new(
                "datetime-now",
                "datetime",
                "NOT NULL DEFAULT CURRENT_TIMESTAMP",
                ColumnDefault.CurrentTime,
                SyncColumnChangeRunner.Now(0),
                "'2024-01-02 03:04:05'"
            )
            {
                Changes = EveryRewrite,
            },
            new(
                "datetime-3-on-update",
                "datetime(3)",
                "DEFAULT CURRENT_TIMESTAMP(3) ON UPDATE CURRENT_TIMESTAMP(3)",
                ColumnDefault.CurrentTimeOnUpdate,
                SyncColumnChangeRunner.Now(3),
                "'2024-01-02 03:04:05.125'"
            )
            {
                Changes = EveryRewrite,
            },
            new(
                "timestamp-6-now",
                "timestamp(6)",
                "NULL DEFAULT CURRENT_TIMESTAMP(6)",
                ColumnDefault.CurrentTime,
                SyncColumnChangeRunner.Now(6)
            ),
            // 文字列
            new("char-literal", "char(5)", "DEFAULT 'abc'", ColumnDefault.Literal, "abc", "'x'"),
            new("varchar", "varchar(20)", Rows: "'x'") { Changes = EveryRewrite },
            new(
                "varchar-required",
                "varchar(20)",
                "NOT NULL",
                Value: SyncColumnChangeRunner.RequiredValue,
                Rows: "'x'"
            )
            {
                Changes = EveryRewrite,
            },
            new(
                "varchar-quotes",
                "varchar(20)",
                @"DEFAULT 'it''s a \\ x'",
                ColumnDefault.Literal,
                @"it's a \ x"
            )
            {
                Changes = DescribeAndReorder,
            },
            new("varchar-empty", "varchar(20)", "DEFAULT ''", ColumnDefault.Empty, "", "'x'")
            {
                Changes = EveryRewrite,
            },
            new(
                "varchar-non-ascii",
                "varchar(20)",
                $"DEFAULT '{TextEdges.LatinSmallEAcute}{TextEdges.KanjiNichi}'",
                ColumnDefault.NonAscii,
                TextEdges.LatinSmallEAcute + TextEdges.KanjiNichi
            )
            {
                Changes = EveryRewrite,
            },
            new(
                "varchar-emoji",
                "varchar(20)",
                $"NOT NULL DEFAULT 'a{TextEdges.GrinningFace}'",
                ColumnDefault.Emoji,
                "a" + TextEdges.GrinningFace,
                "'x'"
            )
            {
                Changes = EveryRewrite,
            },
            new(
                "varchar-latin1",
                "varchar(20)",
                $"CHARACTER SET latin1 DEFAULT '{TextEdges.LatinSmallEAcute}'",
                ColumnDefault.NonAscii,
                TextEdges.LatinSmallEAcute
            )
            {
                Changes = EveryRewrite,
            },
            new(
                "varchar-utf8mb3",
                "varchar(20)",
                $"CHARACTER SET utf8mb3 DEFAULT '{TextEdges.KanjiNichi}'",
                ColumnDefault.NonAscii,
                TextEdges.KanjiNichi
            ),
            new(
                "varchar-expression",
                "varchar(20)",
                "DEFAULT (upper('abc'))",
                ColumnDefault.Expression,
                "ABC"
            )
            {
                Changes = EveryRewrite,
            },
            new(
                "varchar-expression-emoji",
                "varchar(20)",
                $"DEFAULT (concat('a', '{TextEdges.GrinningFace}'))",
                ColumnDefault.ExpressionNonAscii,
                "a" + TextEdges.GrinningFace
            )
            {
                Changes = EveryRewrite,
            },
            new(
                "varchar-expression-non-ascii",
                "varchar(20)",
                $"DEFAULT (concat('{TextEdges.LatinSmallEAcute}', '{TextEdges.KanjiNichi}'))",
                ColumnDefault.ExpressionNonAscii,
                TextEdges.LatinSmallEAcute + TextEdges.KanjiNichi
            )
            {
                Changes = EveryRewrite,
            },
            // 利用者が本当に「Ã©」と書いたリテラル。カタログは正しく返すので、式と同じ戻しを当てると「é」に変わる
            new(
                "varchar-mojibake",
                "varchar(20)",
                $"DEFAULT '{Utf8BytesAsCharacters(TextEdges.LatinSmallEAcute)}'",
                ColumnDefault.NonAscii,
                Utf8BytesAsCharacters(TextEdges.LatinSmallEAcute)
            )
            {
                Changes = EveryRewrite,
            },
            // 式の中の「Ã©」。カタログはさらに化けた形で返すので、1 回だけ戻す
            new(
                "varchar-expression-mojibake",
                "varchar(20)",
                $"DEFAULT (concat('{Utf8BytesAsCharacters(TextEdges.LatinSmallEAcute)}', 'a'))",
                ColumnDefault.ExpressionNonAscii,
                Utf8BytesAsCharacters(TextEdges.LatinSmallEAcute) + "a"
            ),
            // 0xE9 の 1 バイトは UTF-8 として読めず、カタログの表記から元の式へ戻せない
            new(
                "varchar-expression-unreadable",
                "varchar(20)",
                "DEFAULT (concat(_latin1 x'E9', 'a'))",
                ColumnDefault.ExpressionNonAscii,
                TextEdges.LatinSmallEAcute + "a",
                "'x'"
            )
            {
                Withheld = true,
                Changes = EveryRewrite,
            },
            new(
                "varchar-generated-unreadable",
                "varchar(20)",
                "GENERATED ALWAYS AS (concat(_latin1 x'E9', id)) STORED",
                ColumnDefault.ExpressionNonAscii,
                TextEdges.LatinSmallEAcute + "900"
            )
            {
                Withheld = true,
            },
            // 生成列の式も、既定値の式と同じ読み方で組み直す
            new(
                "varchar-generated",
                "varchar(20)",
                "GENERATED ALWAYS AS (concat('a', id)) STORED",
                ColumnDefault.Expression,
                "a900"
            ),
            new(
                "varchar-generated-non-ascii",
                "varchar(20)",
                $"GENERATED ALWAYS AS (concat('{TextEdges.LatinSmallEAcute}', id)) VIRTUAL",
                ColumnDefault.ExpressionNonAscii,
                TextEdges.LatinSmallEAcute + "900"
            )
            {
                Changes = DescribeAndReorder,
            },
            // 長い文字列
            new("tinytext", "tinytext", Rows: "'x'"),
            new("text", "text", Rows: "'x'") { Changes = EveryRewrite },
            new("mediumtext", "mediumtext", Rows: "'x'"),
            new(
                "longtext-expression",
                "longtext",
                "DEFAULT ('abc')",
                ColumnDefault.Expression,
                "abc"
            )
            {
                Changes = DescribeAndReorder,
            },
            new(
                "text-expression-emoji",
                "text",
                $"DEFAULT ('{TextEdges.GrinningFace}')",
                ColumnDefault.ExpressionNonAscii,
                TextEdges.GrinningFace
            ),
            // 選択肢
            new("enum-literal", "enum('a','b')", "DEFAULT 'a'", ColumnDefault.Literal, "a", "'b'")
            {
                Members = ["a", "b"],
                Changes = EveryRewrite,
            },
            new("enum-empty", "enum('','b')", "DEFAULT ''", ColumnDefault.Empty, "", "'b'")
            {
                Members = ["", "b"],
            },
            new(
                "enum-non-ascii",
                $"enum('{TextEdges.LatinSmallEAcute}','{TextEdges.KanjiNichi}')",
                $"DEFAULT '{TextEdges.KanjiNichi}'",
                ColumnDefault.NonAscii,
                TextEdges.KanjiNichi
            )
            {
                Members = [TextEdges.LatinSmallEAcute, TextEdges.KanjiNichi],
            },
            new(
                "enum-emoji-member",
                $"enum('{TextEdges.GrinningFace}','b')",
                "DEFAULT 'b'",
                ColumnDefault.Literal,
                "b",
                "'b'"
            )
            {
                Members = [TextEdges.GrinningFace, "b"],
                Withheld = true,
                Changes = EveryRewrite,
            },
            new(
                "enum-emoji-default",
                $"enum('{TextEdges.GrinningFace}','b')",
                $"DEFAULT '{TextEdges.GrinningFace}'",
                ColumnDefault.Emoji,
                TextEdges.GrinningFace
            )
            {
                Members = [TextEdges.GrinningFace, "b"],
                Withheld = true,
            },
            // カタログは表せない文字を ? で返すので、本当の ? の選択肢も区別せずに外す
            new("enum-question-mark", "enum('?','b')", Rows: "'b'")
            {
                Members = ["?", "b"],
                Withheld = true,
            },
            new("set-literal", "set('a','b')", "DEFAULT 'a,b'", ColumnDefault.Literal, "a,b", "'b'")
            {
                Members = ["a", "b"],
                Changes = EveryRewrite,
            },
            new("set-empty", "set('a','b')", "DEFAULT ''", ColumnDefault.Empty, "")
            {
                Members = ["a", "b"],
            },
            new("set-emoji-member", $"set('{TextEdges.GrinningFace}','b')", Rows: "'b'")
            {
                Members = [TextEdges.GrinningFace, "b"],
                Withheld = true,
                Changes = DescribeAndReorder,
            },
            new(
                "enum-expression",
                "enum('a','b')",
                "DEFAULT (lower('B'))",
                ColumnDefault.Expression,
                "b"
            )
            {
                Members = ["a", "b"],
            },
            // バイト列（16 進で読む）
            new(
                "binary-literal",
                "binary(3)",
                "DEFAULT 'abc'",
                ColumnDefault.Literal,
                "616263",
                "X'010203'"
            )
            {
                Changes = EveryRewrite,
            },
            new(
                "binary-zero-middle",
                "binary(4)",
                "DEFAULT 0x01000200",
                ColumnDefault.ZeroBytes,
                "01000200",
                "X'01020304'"
            )
            {
                Changes = EveryRewrite,
            },
            new(
                "binary-zero",
                "binary(16)",
                "NOT NULL DEFAULT 0x00000000000000000000000000000000",
                ColumnDefault.ZeroBytes,
                "00000000000000000000000000000000",
                "X'0102'"
            )
            {
                Changes = EveryRewrite,
            },
            new("varbinary-empty", "varbinary(8)", "DEFAULT ''", ColumnDefault.Empty, "", "X'01'")
            {
                Changes = EveryRewrite,
            },
            new(
                "varbinary-zero-end",
                "varbinary(8)",
                "DEFAULT 0x0100",
                ColumnDefault.ZeroBytes,
                "0100"
            ),
            new(
                "varbinary-expression",
                "varbinary(8)",
                "DEFAULT (unhex('0100'))",
                ColumnDefault.Expression,
                "0100"
            ),
            new("tinyblob", "tinyblob", Rows: "X'0100'"),
            new("blob", "blob", Rows: "X'0100'") { Changes = EveryRewrite },
            new("mediumblob", "mediumblob", Rows: "X'0100'"),
            new(
                "longblob-expression",
                "longblob",
                "DEFAULT (unhex('0100'))",
                ColumnDefault.Expression,
                "0100"
            )
            {
                Changes = DescribeAndReorder,
            },
            // 文書と図形
            new("json", "json", Rows: "'[1]'") { Changes = EveryRewrite },
            new(
                "json-expression",
                "json",
                "DEFAULT (json_array())",
                ColumnDefault.Expression,
                "[]"
            ),
            new(
                "json-expression-emoji",
                "json",
                $"DEFAULT (json_array('{TextEdges.GrinningFace}'))",
                ColumnDefault.ExpressionNonAscii,
                $"[\"{TextEdges.GrinningFace}\"]"
            ),
            new(
                "geometry-srid",
                "geometry",
                "SRID 4326",
                Rows: "ST_GeomFromText('POINT(1 2)', 4326)"
            )
            {
                Changes = DescribeAndReorder,
            },
            new(
                "point-expression",
                "point",
                "DEFAULT (point(1, 2))",
                ColumnDefault.Expression,
                "POINT(1 2)"
            ),
        ];

    /// <summary>広げる行</summary>
    private static IEnumerable<SyncColumnChangeRow> MySqlWidenRows()
    {
        const string my = DialectNames.MySql;
        const ColumnChange widen = ColumnChange.Widen;

        return
        [
            .. (
                TypeChange(
                    my,
                    widen,
                    "int-bigint",
                    "int",
                    "bigint",
                    "2147483647",
                    "-2147483648"
                ) with
                {
                    Attributes = "DEFAULT 7",
                    Default = ColumnDefault.Literal,
                    DefaultValue = "7",
                }
            ).WithAndWithoutForeignKey(),
            TypeChange(
                my,
                widen,
                "decimal-scale",
                "decimal(10,2)",
                "decimal(12,3)",
                "99999999.99"
            ) with
            {
                Attributes = "DEFAULT 1.50",
                Default = ColumnDefault.Literal,
                DefaultValue = "1.500",
                DefaultValueBefore = "1.50",
                AlsoChanges = ["COLUMN_DEFAULT"],
            },
            TypeChange(my, widen, "float-double", "float", "double", "3.4028234e38"),
            TypeChange(my, widen, "double-expression", "float", "double", "3.4028234e38") with
            {
                Attributes = "DEFAULT (1.5 * 2)",
                Default = ColumnDefault.Expression,
                DefaultValue = "3",
            },
            TypeChange(my, widen, "bit", "bit(8)", "bit(16)", "b'11111111'") with
            {
                Attributes = "DEFAULT b'0'",
                Default = ColumnDefault.ZeroBytes,
                DefaultValue = "0",
            },
            // 今の時刻の既定値は、小数秒の桁が列の型と同じでないと DB が受けない
            .. (
                TypeChange(
                    my,
                    widen,
                    "datetime-now",
                    "datetime",
                    "datetime(6)",
                    "'9999-12-31 23:59:59'"
                ) with
                {
                    Attributes = "DEFAULT CURRENT_TIMESTAMP",
                    Default = ColumnDefault.CurrentTime,
                    DefaultValue = SyncColumnChangeRunner.Now(6),
                    DefaultValueBefore = SyncColumnChangeRunner.Now(0),
                    AlsoChanges = ["COLUMN_DEFAULT"],
                    // 日付の型は、桁を増やすだけでも、ゼロの日付を持つ列を断る（行 mysql-narrow-datetime-zero-date。下の 2 行も同じ）
                    FitsEveryValue = false,
                }
            ).WithAndWithoutForeignKey(),
            TypeChange(
                my,
                widen,
                "datetime-on-update",
                "datetime",
                "datetime(3)",
                "'9999-12-31 23:59:59'"
            ) with
            {
                Attributes = "DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP",
                Default = ColumnDefault.CurrentTimeOnUpdate,
                DefaultValue = SyncColumnChangeRunner.Now(3),
                DefaultValueBefore = SyncColumnChangeRunner.Now(0),
                AlsoChanges = ["COLUMN_DEFAULT", "EXTRA"],
                FitsEveryValue = false,
            },
            // 式で書いた今の時刻は、桁が列の型と違ってもよいので変えない
            TypeChange(my, widen, "datetime-now-expression", "datetime", "datetime(6)") with
            {
                FitsEveryValue = false,
                Attributes = "DEFAULT (now(3))",
                Default = ColumnDefault.CurrentTime,
                DefaultValue = SyncColumnChangeRunner.Now(6),
                DefaultValueBefore = SyncColumnChangeRunner.Now(0),
            },
            TypeChange(my, widen, "time", "time", "time(6)", "'838:59:59'", "'-838:59:59'"),
            TypeChange(my, widen, "varchar", "varchar(20)", "varchar(50)", FullOfEmoji(20)) with
            {
                Attributes = "DEFAULT ''",
                Default = ColumnDefault.Empty,
                DefaultValue = "",
            },
            TypeChange(my, widen, "varchar-emoji", "varchar(20)", "varchar(50)", "'x'") with
            {
                Attributes = $"DEFAULT '{TextEdges.GrinningFace}'",
                Default = ColumnDefault.Emoji,
                DefaultValue = TextEdges.GrinningFace,
            },
            TypeChange(my, widen, "varchar-expression-emoji", "varchar(20)", "varchar(50)") with
            {
                Attributes = $"DEFAULT (concat('a', '{TextEdges.GrinningFace}'))",
                Default = ColumnDefault.ExpressionNonAscii,
                DefaultValue = "a" + TextEdges.GrinningFace,
            },
            // 図の型が文字集合を書いた列（今の照合順序は、その文字集合の物でなくなる）
            TypeChange(
                my,
                widen,
                "varchar-to-latin1",
                "varchar(20)",
                "varchar(50) CHARACTER SET latin1",
                "'x'"
            ) with
            {
                Attributes = $"DEFAULT '{TextEdges.LatinSmallEAcute}'",
                Default = ColumnDefault.NonAscii,
                DefaultValue = TextEdges.LatinSmallEAcute,
                AlsoChanges = ["CHARACTER_SET_NAME", "COLLATION_NAME"],
                // 長さは足りても、新しい文字集合が持たない文字は入らない
                FitsEveryValue = false,
            },
            // 列から読んだ値で書く既定値は、今の列の文字集合を添えて書く（添えないと、新しい文字集合のバイト列と読まれる）
            TypeChange(
                my,
                widen,
                "varchar-to-latin1-question",
                "varchar(20)",
                "varchar(50) CHARACTER SET latin1",
                "'x'"
            ) with
            {
                Attributes = $"DEFAULT '?{TextEdges.LatinSmallEAcute}'",
                Default = ColumnDefault.NonAscii,
                DefaultValue = "?" + TextEdges.LatinSmallEAcute,
                AlsoChanges = ["CHARACTER_SET_NAME", "COLLATION_NAME"],
                FitsEveryValue = false,
            },
            TypeChange(
                my,
                widen,
                "varchar-to-ascii",
                "varchar(20)",
                "varchar(50) CHARACTER SET ascii",
                "'x'"
            ) with
            {
                FitsEveryValue = false,
                AlsoChanges = ["CHARACTER_SET_NAME", "COLLATION_NAME"],
            },
            TypeChange(
                my,
                widen,
                "varchar-to-national",
                "varchar(20)",
                "national varchar(50)",
                "'x'"
            ) with
            {
                Attributes = $"DEFAULT '{TextEdges.KanjiNichi}'",
                Default = ColumnDefault.NonAscii,
                DefaultValue = TextEdges.KanjiNichi,
            },
            TypeChange(
                my,
                widen,
                "latin1-kept",
                "varchar(20)",
                "varchar(50)",
                $"REPEAT('{TextEdges.LatinSmallEAcute}', 20)"
            ) with
            {
                Attributes = $"CHARACTER SET latin1 DEFAULT '{TextEdges.LatinSmallEAcute}'",
                Default = ColumnDefault.NonAscii,
                DefaultValue = TextEdges.LatinSmallEAcute,
            },
            // 型カタログの長さの上限は 1 文字 4 バイトの文字集合の値なので、1 文字 1 バイトの列では DB が受ける長さも証明しない
            TypeChange(
                    my,
                    widen,
                    "latin1-over-catalog-limit",
                    "varchar(20)",
                    "varchar(16384)",
                    $"REPEAT('{TextEdges.LatinSmallEAcute}', 20)"
                )
                .FitsWithoutProof() with
            {
                Attributes = "CHARACTER SET latin1",
                LedgerItem = TypeChangeItem,
            },
            TypeChange(my, widen, "text-longtext", "text", "longtext", "REPEAT('x', 65535)"),
            TypeChange(my, widen, "text-expression", "tinytext", "text", "REPEAT('x', 255)") with
            {
                Attributes = "DEFAULT ('abc')",
                Default = ColumnDefault.Expression,
                DefaultValue = "abc",
            },
            TypeChange(my, widen, "enum", "enum('a','b')", "enum('a','b','c')", "'b'") with
            {
                Attributes = "DEFAULT 'a'",
                Default = ColumnDefault.Literal,
                DefaultValue = "a",
                Members = ["a", "b"],
            },
            // 図に本当の選択肢を書けば、カタログの ? を写さずに書き直せる
            TypeChange(
                my,
                widen,
                "enum-emoji-spelled",
                $"enum('{TextEdges.GrinningFace}','b')",
                $"enum('{TextEdges.GrinningFace}','b','c')",
                "'b'",
                $"'{TextEdges.GrinningFace}'"
            ) with
            {
                Members = [TextEdges.GrinningFace, "b"],
            },
            // 取り込んだままの ? を引き継ぐ型の変更は、選択肢を壊すので外す
            TypeChange(
                my,
                widen,
                "enum-emoji-inherited",
                $"enum('{TextEdges.GrinningFace}','b')",
                "enum('?','b','c')",
                "'b'"
            ) with
            {
                Members = [TextEdges.GrinningFace, "b"],
                Outcome = ColumnOutcome.Withheld,
            },
            // 型の変更も、式を書き直す
            TypeChange(my, widen, "expression-unreadable", "varchar(20)", "varchar(50)", "'x'") with
            {
                Attributes = "DEFAULT (concat(_latin1 x'E9', 'a'))",
                Default = ColumnDefault.ExpressionNonAscii,
                DefaultValue = TextEdges.LatinSmallEAcute + "a",
                Outcome = ColumnOutcome.Withheld,
            },
            TypeChange(my, widen, "set", "set('a','b')", "set('a','b','c')", "'a,b'") with
            {
                Members = ["a", "b"],
            },
            TypeChange(
                my,
                widen,
                "varbinary",
                "varbinary(8)",
                "varbinary(16)",
                "REPEAT(X'FF', 8)"
            ) with
            {
                Attributes = "DEFAULT 0x0100",
                Default = ColumnDefault.ZeroBytes,
                DefaultValue = "0100",
            },
            TypeChange(my, widen, "varbinary-empty", "varbinary(8)", "varbinary(16)") with
            {
                Attributes = "DEFAULT ''",
                Default = ColumnDefault.Empty,
                DefaultValue = "",
            },
            TypeChange(my, widen, "blob-longblob", "blob", "longblob", "REPEAT(X'FF', 65535)"),
            TypeChange(my, widen, "point-geometry", "point", "geometry", "point(1, 2)"),
        ];
    }

    /// <summary>狭める行</summary>
    private static IEnumerable<SyncColumnChangeRow> MySqlNarrowRows()
    {
        const string my = DialectNames.MySql;
        const ColumnChange narrow = ColumnChange.Narrow;
        const string truncated = "Data truncated";
        const string tooLong = "Data too long";
        const string outOfRange = "Out of range value";

        return
        [
            // 入る値
            TypeChange(my, narrow, "bigint-int-fits", "bigint", "int", "1").WithForeignKey(),
            TypeChange(my, narrow, "decimal-fits", "decimal(12,2)", "decimal(10,2)", "2.25"),
            // 浮動小数の桁の指定を縮めても、MySQL は既にある値を確かめない（float の行も同じ）
            TypeChange(
                my,
                narrow,
                "double-digits",
                "double(10,2)",
                "double(6,2)",
                "99999999.99"
            ) with
            {
                FitsEveryValue = true,
            },
            TypeChange(my, narrow, "bit-fits", "bit(8)", "bit(4)", "b'11'"),
            TypeChange(my, narrow, "varchar-fits", "varchar(50)", "varchar(20)", "'x'") with
            {
                Attributes = $"DEFAULT '{TextEdges.GrinningFace}'",
                Default = ColumnDefault.Emoji,
                DefaultValue = TextEdges.GrinningFace,
            },
            TypeChange(my, narrow, "varchar-empty", "varchar(50)", "varchar(20)", "'x'") with
            {
                Attributes = "DEFAULT ''",
                Default = ColumnDefault.Empty,
                DefaultValue = "",
            },
            TypeChange(my, narrow, "varchar-non-ascii", "varchar(50)", "varchar(20)", "'x'") with
            {
                Attributes = $"DEFAULT '{TextEdges.KanjiNichi}'",
                Default = ColumnDefault.NonAscii,
                DefaultValue = TextEdges.KanjiNichi,
            },
            TypeChange(my, narrow, "varchar-expression", "varchar(50)", "varchar(20)", "'x'") with
            {
                Attributes = "DEFAULT (upper('abc'))",
                Default = ColumnDefault.Expression,
                DefaultValue = "ABC",
            },
            TypeChange(my, narrow, "varchar-expression-emoji", "varchar(50)", "varchar(20)") with
            {
                Attributes = $"DEFAULT (concat('a', '{TextEdges.GrinningFace}'))",
                Default = ColumnDefault.ExpressionNonAscii,
                DefaultValue = "a" + TextEdges.GrinningFace,
            },
            TypeChange(my, narrow, "text-tinytext-fits", "text", "tinytext", "'x'"),
            TypeChange(my, narrow, "enum-fits", "enum('a','b','c')", "enum('a','b')", "'b'") with
            {
                Members = ["a", "b"],
            },
            TypeChange(my, narrow, "binary-fits", "varbinary(16)", "varbinary(8)", "X'0100'") with
            {
                Attributes = "DEFAULT 0x0100",
                Default = ColumnDefault.ZeroBytes,
                DefaultValue = "0100",
            },
            // DB が列の長さまで 0x00 で詰めた既定値は、詰めた分を落とせば短い型に入る
            TypeChange(my, narrow, "binary-padded-default", "binary(4)", "binary(2)") with
            {
                Attributes = "DEFAULT 0x01",
                Default = ColumnDefault.ZeroBytes,
                DefaultValue = "0100",
                DefaultValueBefore = "01000000",
            },
            TypeChange(my, narrow, "blob-tinyblob-fits", "blob", "tinyblob", "X'0100'"),
            TypeChange(my, narrow, "geometry-point-fits", "geometry", "point", "point(1, 2)"),
            TypeChange(my, narrow, "timestamp-now", "timestamp(6)", "timestamp") with
            {
                Attributes = "NULL DEFAULT CURRENT_TIMESTAMP(6)",
                Default = ColumnDefault.CurrentTime,
                DefaultValue = SyncColumnChangeRunner.Now(0),
                DefaultValueBefore = SyncColumnChangeRunner.Now(6),
                AlsoChanges = ["COLUMN_DEFAULT"],
            },
            TypeChange(my, narrow, "datetime-on-update", "datetime(6)", "datetime") with
            {
                Attributes = "DEFAULT CURRENT_TIMESTAMP(6) ON UPDATE CURRENT_TIMESTAMP(6)",
                Default = ColumnDefault.CurrentTimeOnUpdate,
                DefaultValue = SyncColumnChangeRunner.Now(0),
                DefaultValueBefore = SyncColumnChangeRunner.Now(6),
                AlsoChanges = ["COLUMN_DEFAULT", "EXTRA"],
            },
            // 小数秒を丸めるだけの縮小は通る
            TypeChange(
                my,
                narrow,
                "datetime-rounds",
                "datetime(6)",
                "datetime",
                "'2024-01-02 03:04:05.6'"
            ),
            // 入らない値
            .. TypeChange(my, narrow, "bigint-int", "bigint", "int", "3000000000")
                .Refused(outOfRange)
                .WithAndWithoutForeignKey(),
            .. TypeChange(my, narrow, "int-unsigned", "int", "int unsigned", "-1")
                .Refused(outOfRange)
                .WithAndWithoutForeignKey(),
            .. TypeChange(my, narrow, "decimal", "decimal(10,2)", "decimal(4,2)", "12345.12")
                .Refused(outOfRange)
                .WithAndWithoutForeignKey(),
            .. TypeChange(
                    my,
                    narrow,
                    "decimal-unsigned",
                    "decimal(10,2)",
                    "decimal(10,2) unsigned",
                    "-1"
                )
                .Refused(outOfRange)
                .WithAndWithoutForeignKey(),
            .. TypeChange(my, narrow, "double-float", "double", "float", "1e300")
                .Refused(outOfRange)
                .WithAndWithoutForeignKey(),
            .. TypeChange(my, narrow, "bit", "bit(8)", "bit(4)", "b'11111111'")
                .Refused(tooLong)
                .WithAndWithoutForeignKey(),
            .. TypeChange(my, narrow, "varchar", "varchar(100)", "varchar(5)", "'abcdefgh'")
                .Refused(tooLong)
                .WithAndWithoutForeignKey(),
            .. TypeChange(my, narrow, "text-tinytext", "text", "tinytext", "repeat('x', 300)")
                .Refused(tooLong)
                .WithAndWithoutForeignKey(),
            .. (
                TypeChange(my, narrow, "enum", "enum('a','b','c')", "enum('a','b')", "'c'") with
                {
                    Attributes = "DEFAULT 'a'",
                    Default = ColumnDefault.Literal,
                    DefaultValue = "a",
                    Members = ["a", "b", "c"],
                }
            )
                .Refused(truncated)
                .WithAndWithoutForeignKey(),
            .. (
                TypeChange(my, narrow, "set", "set('a','b','c')", "set('a','b')", "'c'") with
                {
                    Members = ["a", "b", "c"],
                }
            )
                .Refused(truncated)
                .WithAndWithoutForeignKey(),
            .. TypeChange(my, narrow, "varbinary", "varbinary(8)", "varbinary(2)", "X'010203'")
                .Refused("Data truncated")
                .WithAndWithoutForeignKey(),
            .. TypeChange(my, narrow, "blob-tinyblob", "blob", "tinyblob", "repeat('x', 300)")
                .Refused(tooLong)
                .WithAndWithoutForeignKey(),
            // 丸めが上限の値を範囲の外へ押し出す
            .. TypeChange(
                    my,
                    narrow,
                    "datetime-max",
                    "datetime(6)",
                    "datetime",
                    "'9999-12-31 23:59:59.999999'"
                )
                .Refused("overflow")
                .WithAndWithoutForeignKey(),
            .. TypeChange(
                    my,
                    narrow,
                    "geometry-point",
                    "geometry",
                    "point",
                    "ST_GeomFromText('LINESTRING(0 0, 1 1)')"
                )
                .Refused("Cannot get geometry object")
                .WithAndWithoutForeignKey(),
        ];
    }

    /// <summary>別の種類の型へ変える行</summary>
    private static IEnumerable<SyncColumnChangeRow> MySqlConvertRows()
    {
        const string my = DialectNames.MySql;
        const ColumnChange convert = ColumnChange.OtherKind;
        const string invalidDefault = "Invalid default value";

        return
        [
            TypeChange(my, convert, "int-varchar", "int", "varchar(20)", "-2147483648")
                .FitsWithoutProof() with
            {
                AlsoChanges = ["CHARACTER_SET_NAME", "COLLATION_NAME"],
            },
            TypeChange(my, convert, "int-decimal", "int", "decimal(10,2)", "1").WithForeignKey(),
            TypeChange(my, convert, "int-double", "int", "double", "2147483647").FitsWithoutProof(),
            TypeChange(my, convert, "int-bit", "int", "bit(8)", "1"),
            TypeChange(my, convert, "double-decimal", "double", "decimal(10,2)", "2.25"),
            TypeChange(my, convert, "bit-int", "bit(8)", "int", "b'11111111'").FitsWithoutProof(),
            TypeChange(my, convert, "json-longtext", "json", "longtext", "'[1]'")
                .FitsWithoutProof() with
            {
                AlsoChanges = ["CHARACTER_SET_NAME", "COLLATION_NAME"],
            },
            TypeChange(my, convert, "datetime-date", "datetime", "date", "'2024-01-02 00:00:00'"),
            // 保った既定値が新しい型に合わない（行が無くても断られる）
            .. (
                (
                    TypeChange(my, convert, "datetime-date-now", "datetime", "date") with
                    {
                        Attributes = "NULL DEFAULT CURRENT_TIMESTAMP",
                        Default = ColumnDefault.CurrentTime,
                        DefaultValue = SyncColumnChangeRunner.Now(0),
                    }
                ).Refused(invalidDefault) with
                {
                    Data = ColumnData.None,
                }
            ).WithAndWithoutForeignKey(),
            .. (
                (
                    TypeChange(my, convert, "datetime-date-on-update", "datetime", "date") with
                    {
                        Attributes = "NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP",
                        Default = ColumnDefault.CurrentTimeOnUpdate,
                        DefaultValue = SyncColumnChangeRunner.Now(0),
                    }
                ).Refused(invalidDefault) with
                {
                    Data = ColumnData.None,
                }
            ).WithAndWithoutForeignKey(),
            TypeChange(
                my,
                convert,
                "datetime-timestamp-now",
                "datetime",
                "timestamp",
                "'2024-01-02 03:04:05'"
            ) with
            {
                Attributes = "NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP",
                Default = ColumnDefault.CurrentTimeOnUpdate,
                DefaultValue = SyncColumnChangeRunner.Now(0),
            },
            TypeChange(
                my,
                convert,
                "timestamp-datetime-now",
                "timestamp",
                "datetime(3)",
                "'2038-01-19 03:14:07'"
            ) with
            {
                Attributes = "NULL DEFAULT CURRENT_TIMESTAMP",
                Default = ColumnDefault.CurrentTime,
                DefaultValue = SyncColumnChangeRunner.Now(3),
                DefaultValueBefore = SyncColumnChangeRunner.Now(0),
                AlsoChanges = ["COLUMN_DEFAULT"],
            },
            TypeChange(my, convert, "varchar-text", "varchar(20)", "text", FullOfEmoji(20))
                .FitsWithoutProof(),
            TypeChange(
                my,
                convert,
                "varchar-char-emoji",
                "varchar(20)",
                "char(20)",
                FullOfEmoji(20)
            ) with
            {
                FitsEveryValue = true,
                Attributes = $"DEFAULT '{TextEdges.GrinningFace}'",
                Default = ColumnDefault.Emoji,
                DefaultValue = TextEdges.GrinningFace,
            },
            TypeChange(
                my,
                convert,
                "varchar-char-empty",
                "varchar(20)",
                "char(20)",
                FullOfEmoji(20)
            ) with
            {
                FitsEveryValue = true,
                Attributes = "DEFAULT ''",
                Default = ColumnDefault.Empty,
                DefaultValue = "",
            },
            TypeChange(my, convert, "varchar-enum", "varchar(20)", "enum('a','b')", "'b'") with
            {
                Attributes = "DEFAULT 'a'",
                Default = ColumnDefault.Literal,
                DefaultValue = "a",
                Members = ["a", "b"],
            },
            // 選択肢を写さない型への変更は、選択肢に絵文字があっても通す
            TypeChange(
                    my,
                    convert,
                    "enum-emoji-varchar",
                    $"enum('{TextEdges.GrinningFace}','b')",
                    "varchar(20)",
                    $"'{TextEdges.GrinningFace}'"
                )
                .FitsWithoutProof() with
            {
                Attributes = $"DEFAULT '{TextEdges.GrinningFace}'",
                Default = ColumnDefault.Emoji,
                DefaultValue = TextEdges.GrinningFace,
            },
            TypeChange(my, convert, "varchar-json", "varchar(20)", "json", "'[1]'") with
            {
                AlsoChanges = ["CHARACTER_SET_NAME", "COLLATION_NAME"],
            },
            TypeChange(
                my,
                convert,
                "binary-varbinary",
                "binary(4)",
                "varbinary(4)",
                "X'FFFFFFFF'"
            ) with
            {
                FitsEveryValue = true,
                Attributes = "DEFAULT 0x01000200",
                Default = ColumnDefault.ZeroBytes,
                DefaultValue = "01000200",
            },
            TypeChange(my, convert, "varbinary-blob", "varbinary(8)", "blob", "REPEAT(X'FF', 8)")
                .FitsWithoutProof(),
            TypeChange(my, convert, "expression", "varchar(20)", "char(20)") with
            {
                Attributes = "DEFAULT (upper('abc'))",
                Default = ColumnDefault.Expression,
                DefaultValue = "ABC",
            },
            TypeChange(my, convert, "expression-emoji", "varchar(20)", "char(20)") with
            {
                Attributes = $"DEFAULT (concat('a', '{TextEdges.GrinningFace}'))",
                Default = ColumnDefault.ExpressionNonAscii,
                DefaultValue = "a" + TextEdges.GrinningFace,
            },
            TypeChange(my, convert, "varchar-char-non-ascii", "varchar(20)", "char(20)") with
            {
                Attributes = $"CHARACTER SET latin1 DEFAULT '{TextEdges.LatinSmallEAcute}'",
                Default = ColumnDefault.NonAscii,
                DefaultValue = TextEdges.LatinSmallEAcute,
            },
            // 保った既定値が新しい型に合わない（行が無くても断られる）
            .. (
                (
                    TypeChange(my, convert, "varchar-int-default", "varchar(20)", "int") with
                    {
                        Attributes = "DEFAULT 'abc'",
                        Default = ColumnDefault.Literal,
                        DefaultValue = "abc",
                    }
                ).Refused(invalidDefault) with
                {
                    Data = ColumnData.None,
                }
            ).WithAndWithoutForeignKey(),
            .. TypeChange(my, convert, "varchar-int", "varchar(20)", "int", "'abc'")
                .Refused("Incorrect integer value")
                .WithAndWithoutForeignKey(),
        ];
    }

    /// <summary>NULL のある列を NOT NULL にする行（断られた後に、既定値も元のまま残ることを既定値の種類ごとに見る）</summary>
    private static IEnumerable<SyncColumnChangeRow> MySqlNullabilityRows() =>
        MySqlNullShapes()
            .SelectMany(shape =>
                new SyncColumnChangeRow
                {
                    Id = $"mysql-nullability-{shape.Slug}-with-null",
                    Dialect = DialectNames.MySql,
                    Change = ColumnChange.Nullability,
                    From = shape.Type,
                    Attributes = shape.Attributes,
                    Default = shape.Default,
                    DefaultValue = shape.Value,
                    Values = ["NULL"],
                    TargetNullable = false,
                }
                    .Refused("Invalid use of NULL value")
                    .WithAndWithoutForeignKey()
            );

    /// <summary>NULL の行を持たせる列の形</summary>
    private static IEnumerable<ColumnShape> MySqlNullShapes() =>
        [
            new("int", "int"),
            new("varchar-empty", "varchar(20)", "DEFAULT ''", ColumnDefault.Empty, ""),
            new("binary", "binary(2)", "DEFAULT 0x0100", ColumnDefault.ZeroBytes, "0100"),
            new(
                "varchar-non-ascii",
                "varchar(20)",
                $"DEFAULT '{TextEdges.KanjiNichi}'",
                ColumnDefault.NonAscii,
                TextEdges.KanjiNichi
            ),
            new(
                "varchar-emoji",
                "varchar(20)",
                $"DEFAULT '{TextEdges.GrinningFace}'",
                ColumnDefault.Emoji,
                TextEdges.GrinningFace
            ),
            new(
                "datetime-now",
                "datetime",
                "DEFAULT CURRENT_TIMESTAMP",
                ColumnDefault.CurrentTime,
                SyncColumnChangeRunner.Now(0)
            ),
            new(
                "datetime-on-update",
                "datetime",
                "DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP",
                ColumnDefault.CurrentTimeOnUpdate,
                SyncColumnChangeRunner.Now(0)
            ),
            new("int-expression", "int", "DEFAULT (1 + 2)", ColumnDefault.Expression, "3"),
            new(
                "varchar-expression-emoji",
                "varchar(20)",
                $"DEFAULT (concat('a', '{TextEdges.GrinningFace}'))",
                ColumnDefault.ExpressionNonAscii,
                "a" + TextEdges.GrinningFace
            ),
        ];

    /// <summary>列を足す行</summary>
    private static IEnumerable<SyncColumnChangeRow> MySqlAddRows()
    {
        const string my = DialectNames.MySql;
        const string none = SyncColumnChangeRunner.NullValue;
        const string required = SyncColumnChangeRunner.RequiredValue;

        return
        [
            Add(my, "int", "int", nullable: true, none, rows: 1),
            Add(my, "decimal", "decimal(10,2)", nullable: true, none, rows: 0),
            Add(my, "double", "double", nullable: true, none, rows: 1),
            Add(my, "bit", "bit(8)", nullable: false, required, rows: 1),
            Add(my, "varchar", "varchar(20)", nullable: false, required, rows: 1).WithForeignKey(),
            Add(my, "text", "text", nullable: false, required, rows: 1),
            Add(my, "enum", "enum('a','b')", nullable: false, "a", rows: 1) with
            {
                Members = ["a", "b"],
            },
            Add(
                my,
                "enum-emoji",
                $"enum('{TextEdges.GrinningFace}','b')",
                nullable: true,
                none,
                rows: 0
            ) with
            {
                Members = [TextEdges.GrinningFace, "b"],
            },
            Add(my, "binary", "binary(4)", nullable: false, required, rows: 1),
            Add(my, "blob", "blob", nullable: true, none, rows: 1),
            Add(my, "json", "json", nullable: false, required, rows: 1),
            Add(my, "date-empty-table", "date", nullable: false, required, rows: 0),
            Add(my, "date-nullable", "date", nullable: true, none, rows: 1),
            // 行のある表へ足した NOT NULL の日付の列は、DB が埋める 0000-00-00 を自分で断る
            .. new[] { "date", "datetime" }.SelectMany(type =>
                Add(my, type, type, nullable: false, required, rows: 1)
                    .Refused($"Incorrect {type} value")
                    .WithAndWithoutForeignKey()
            ),
            // timestamp は断られずに値が入る（既存の行は、利用者が選んでいない 0000-00-00 00:00:00 で埋まったままコミットされる）
            .. Add(my, "timestamp", "timestamp", nullable: false, required, rows: 1)
                .WithAndWithoutForeignKey(),
            // 時刻だけの型は 00:00:00 で埋まる（日付の型の対照）
            Add(my, "time", "time", nullable: false, required, rows: 1).WithForeignKey(),
            // 型の無い列の追加は、計画が名指しして外す
            Add(my, "without-type", "", nullable: true, none, rows: 0).WithForeignKey() with
            {
                Outcome = ColumnOutcome.Withheld,
            },
        ];
    }
}
