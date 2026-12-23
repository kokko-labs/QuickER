using QuickER.Dialects;
using QuickER.Provider;
using static QuickER.Tests.Provider.DialectTypeRow;

namespace QuickER.Tests.Provider;

/// <summary>クエリのパラメータの型解決（<see cref="QueryParameterTypeResolver"/>）の行</summary>
internal static partial class DialectTypeRows
{
    private static IEnumerable<DialectTypeRow> ParamTypeRows() =>
        [
            .. ParamTypeCaseVariantRows(),
            .. ParamTypeBeyondLimitRows(),
            .. ParamTypeSourceRows(),
            .. ParamTypeTokenRows(),
            .. ParamTypeMisspelledRows(),
        ];

    /// <summary>5 方言の期待を並べた行を作る（並びは SQL Server・PostgreSQL・MySQL・Oracle・SQLite）</summary>
    private static DialectTypeRow ParamTypeAcross(
        string id,
        string description,
        string token,
        string sqlServer,
        string postgreSql,
        string mySql,
        string oracle,
        string sqlite
    ) =>
        ParamType(id, description, new ParamTypeInput([token], token))
            .Expect(DialectNames.SqlServer, sqlServer)
            .Expect(DialectNames.PostgreSql, postgreSql)
            .Expect(DialectNames.MySql, mySql)
            .Expect(DialectNames.Oracle, oracle)
            .Expect(DialectNames.Sqlite, sqlite);

    /// <summary>方言で答えが割れる型トークンの C# の型と、使えない方言での理由・代わりのトークン</summary>
    private static IEnumerable<DialectTypeRow> ParamTypeTokenRows()
    {
        const string description =
            "方言で答えが割れる型トークンは、方言ごとの C# の型になるか、理由と使える形を添えて断られる";

        static string Ok(string type) => $"ok type={type} fallback=0";
        static string Required(string alt) =>
            $"absent problem=ArgumentRequired alt={alt} msg=TypeTokenArgument";
        static string NotAllowed(string alt) =>
            $"absent problem=ArgumentNotAllowed alt={alt} msg=TypeTokenArgument";
        const string notAvailable = "absent problem=NotAvailable alt=- msg=TypeTokenUnusable";

        DialectTypeRow Row(
            string slug,
            string token,
            string sqlServer,
            string postgreSql,
            string mySql,
            string oracle,
            string sqlite
        ) =>
            ParamTypeAcross(
                $"param-token-{slug}",
                description,
                token,
                sqlServer,
                postgreSql,
                mySql,
                oracle,
                sqlite
            );

        var text = Ok("string");
        var bytes = Ok("byte[]");
        var number = Ok("decimal");
        var span = Ok("TimeSpan");

        return
        [
            Row("tinyint", "tinyint", Ok("byte"), Ok("short"), Ok("byte"), Ok("byte"), Ok("byte")),
            Row(
                "decimal-bare",
                "decimal",
                Required("decimal(18,2)"),
                number,
                Required("decimal(18,2)"),
                number,
                number
            ),
            Row(
                "decimal-scale-only",
                "decimal(*,2)",
                NotAllowed("decimal(18,2)"),
                NotAllowed("decimal"),
                NotAllowed("decimal(18,2)"),
                number,
                number
            ),
            Row(
                "float32",
                "float32",
                Ok("float"),
                Ok("float"),
                Ok("float"),
                Ok("float"),
                Ok("double")
            ),
            Row(
                "string-5000",
                "string(5000)",
                NotAllowed("string"),
                text,
                text,
                NotAllowed("string"),
                text
            ),
            Row(
                "ansistring-9000",
                "ansistring(9000)",
                NotAllowed("ansistring"),
                text,
                text,
                NotAllowed("ansistring"),
                text
            ),
            Row(
                "fixedstring-bare",
                "fixedstring",
                Required("fixedstring(10)"),
                text,
                Required("fixedstring(10)"),
                Required("fixedstring(10)"),
                text
            ),
            Row(
                "ansifixedstring-bare",
                "ansifixedstring",
                Required("ansifixedstring(10)"),
                text,
                Required("ansifixedstring(10)"),
                Required("ansifixedstring(10)"),
                text
            ),
            Row(
                "fixedbinary-bare",
                "fixedbinary",
                Required("fixedbinary(10)"),
                bytes,
                Required("fixedbinary(10)"),
                Required("fixedbinary(10)"),
                bytes
            ),
            Row("time-bare", "time", span, span, span, notAvailable, span),
            Row("time-3", "time(3)", span, span, span, notAvailable, span),
            Row(
                "datetimeoffset",
                "datetimeoffset",
                Ok("DateTimeOffset"),
                Ok("DateTimeOffset"),
                Ok("DateTime"),
                Ok("DateTimeOffset"),
                Ok("DateTimeOffset")
            ),
            Row("guid", "guid", Ok("Guid"), Ok("Guid"), Ok("Guid"), bytes, Ok("Guid")),
            Row("rowversion", "rowversion", bytes, notAvailable, notAvailable, notAvailable, bytes),
            Row(
                "date",
                "date",
                Ok("DateTime"),
                Ok("DateTime"),
                Ok("DateTime"),
                Ok("DateTime"),
                Ok("DateTime")
            ),
        ];
    }

    /// <summary>型トークンでない綴り（DB の型・C# の型の書き間違い）に答える代わりのトークン</summary>
    /// <remarks>
    /// 代わりを出すのは、小文字にすれば使えるときと、図の DBMS の型として読めるときだけ。C# の型名でもあって読み方で C# の型が変わる綴り
    /// （SQL Server の <c>float</c>〔DB は double〕・Oracle の <c>int</c>〔DB は decimal〕・SQL Server の <c>timestamp</c>〔行バージョン〕）は、
    /// 違う型を勧めないように <c>-</c> のままにする。
    /// </remarks>
    private static IEnumerable<DialectTypeRow> ParamTypeMisspelledRows()
    {
        const string description =
            "型トークンでない綴りは断り、確かなときだけ代わりのトークンを答える（意味が割れる綴りには答えない）";

        // 並びは SQL Server・PostgreSQL・MySQL・Oracle・SQLite。- は代わりを答えない
        (string Slug, string Token, string[] Alternatives)[] rows =
        [
            ("int", "int", ["int32", "int32", "int32", "-", "int32"]),
            ("integer", "integer", ["int32", "int32", "int32", "decimal(*,0)", "int64"]),
            ("bigint", "bigint", ["int64", "int64", "int64", "-", "int64"]),
            ("long", "long", ["-", "-", "-", "-", "-"]),
            ("text", "text", ["ansistring(max)", "string(max)", "string(max)", "-", "string(max)"]),
            (
                "varchar",
                "varchar(100)",
                [
                    "ansistring(100)",
                    "string(100)",
                    "string(100)",
                    "ansistring(100)",
                    "ansistring(100)",
                ]
            ),
            ("nvarchar", "nvarchar(100)", ["string(100)", "-", "string(100)", "-", "string(100)"]),
            ("number", "number", ["-", "-", "-", "decimal", "-"]),
            ("float", "float", ["-", "-", "float32", "-", "float64"]),
            ("real", "real", ["float32", "float32", "float64", "float64", "float64"]),
            ("timestamp", "timestamp", ["-", "datetime", "datetimeoffset", "datetime", "datetime"]),
            ("bit", "bit", ["boolean", "-", "boolean", "-", "boolean"]),
            ("bool", "bool", ["-", "boolean", "boolean", "-", "boolean"]),
            ("uuid", "uuid", ["-", "guid", "-", "-", "-"]),
            ("int8", "int8", ["-", "int64", "int64", "-", "int64"]),
            ("float8", "float8", ["-", "float64", "float64", "-", "float64"]),
            (
                "char-varying",
                "char varying(10)",
                ["ansistring(10)", "string(10)", "string(10)", "ansistring(10)", "-"]
            ),
            (
                "nchar",
                "nchar(10)",
                [
                    "fixedstring(10)",
                    "fixedstring(10)",
                    "fixedstring(10)",
                    "fixedstring(10)",
                    "fixedstring(10)",
                ]
            ),
            (
                "upper-string",
                "String(100)",
                ["string(100)", "string(100)", "string(100)", "string(100)", "string(100)"]
            ),
            (
                "upper-datetime",
                "DateTime",
                ["datetime", "datetime", "datetime", "datetime", "datetime"]
            ),
        ];

        // 空欄は、別の型の提案でなく入力を促す
        yield return ParamType(
                "param-blank",
                "空欄の型は、型の名前の間違いと分けて入力を促す",
                new ParamTypeInput([" "], " ")
            )
            .ExpectAll("absent problem=Blank alt=- msg=TypeTokenBlank");

        foreach (var (slug, token, alternatives) in rows)
        {
            var expected = alternatives
                .Select(alternative =>
                    $"absent problem=NotATypeName alt={alternative} msg="
                    + (
                        alternative == "-"
                            ? "TypeTokenUnusable"
                            : "TypeTokenUnusableWithAlternative"
                    )
                )
                .ToArray();

            yield return ParamTypeAcross(
                $"param-misspelled-{slug}",
                description,
                token,
                expected[0],
                expected[1],
                expected[2],
                expected[3],
                expected[4]
            );
        }
    }

    /// <summary>
    /// 参照元の列を持つパラメータの型トークンは集めない（列の型で型付けされる）。同じトークンを参照元の列なしで持てば解決する
    /// </summary>
    /// <remarks>
    /// <para>
    /// 集める条件の 2 つの項（参照元の列が無い・トークンが空白でない）を AND で組むことを、参照元の列を持つ有効なトークンの行が
    /// 固定する（OR にすると集めて解決し、<c>absent</c> が <c>ok</c> になる）。参照元の列なしの行はその対照。
    /// </para>
    /// </remarks>
    private static IEnumerable<DialectTypeRow> ParamTypeSourceRows()
    {
        const string description =
            "参照元の列を持つパラメータのトークンは集めず、参照元の列なしの同じトークンは解決する";
        (string Id, bool WithSource, string Expected)[] rows =
        [
            ("with-source-column-token-not-collected", true, "absent"),
            ("without-source-column-token-collected", false, "ok type=string"),
        ];

        foreach (var (id, withSource, expected) in rows)
        {
            yield return ParamType(
                    $"param-sqlserver-{id}",
                    description,
                    new ParamTypeInput(["string(50)"], "string(50)", WithSourceColumn: withSource)
                )
                .Expect(DialectNames.SqlServer, expected);
        }
    }

    /// <summary>大文字を含む解析できないトークンが先に来ても、小文字のトークンの解決を巻き込まない</summary>
    private static IEnumerable<DialectTypeRow> ParamTypeCaseVariantRows()
    {
        const string description =
            "大文字を含むトークンは解決せず、並び順に依らず小文字のトークンだけを解決する";
        (string Order, string First, string Second)[] orders =
        [
            ("upper-first", "String(50)", "string(50)"),
            ("lower-first", "string(50)", "String(50)"),
        ];

        foreach (var (order, first, second) in orders)
        {
            var tokens = new[] { first, second };

            yield return ParamType(
                    $"param-sqlserver-case-variant-{order}-lower-resolves",
                    description,
                    new ParamTypeInput(tokens, "string(50)")
                )
                .Expect(DialectNames.SqlServer, "ok type=string");

            yield return ParamType(
                    $"param-sqlserver-case-variant-{order}-upper-absent",
                    description,
                    new ParamTypeInput(tokens, "String(50)")
                )
                .Expect(DialectNames.SqlServer, "absent");
        }
    }

    /// <summary>列の上限を超える長さ・精度のトークンも、上限の内側と同じ C# 型へ解決される（相対→絶対）</summary>
    private static IEnumerable<DialectTypeRow> ParamTypeBeyondLimitRows()
    {
        const string description =
            "列の上限を超える長さ・精度のパラメータのトークンも、上限の内側と同じ C# 型へ解決される";
        (string Id, string Dialect, string Beyond, string Within, string TypeName)[] rows =
        [
            ("mysql-string", DialectNames.MySql, "string(20000)", "string(100)", "string"),
            (
                "mysql-fixedstring",
                DialectNames.MySql,
                "fixedstring(300)",
                "fixedstring(10)",
                "string"
            ),
            ("mysql-binary", DialectNames.MySql, "binary(70000)", "binary(100)", "byte[]"),
            (
                "mysql-fixedbinary",
                DialectNames.MySql,
                "fixedbinary(300)",
                "fixedbinary(16)",
                "byte[]"
            ),
            (
                "postgresql-decimal",
                DialectNames.PostgreSql,
                "decimal(1001,0)",
                "decimal(10,0)",
                "decimal"
            ),
            (
                "postgresql-datetime",
                DialectNames.PostgreSql,
                "datetime(7)",
                "datetime(3)",
                "DateTime"
            ),
            (
                "postgresql-string",
                DialectNames.PostgreSql,
                "string(10485761)",
                "string(100)",
                "string"
            ),
        ];

        foreach (var (id, dialect, beyond, within, typeName) in rows)
        {
            var tokens = new[] { beyond, within };

            // 列の上限はパラメータに当てない（解決でき、フォールバックの型でもない）
            yield return ParamType(
                    $"param-{id}-beyond-limit",
                    description,
                    new ParamTypeInput(tokens, beyond)
                )
                .Expect(dialect, $"ok type={typeName} fallback=0");

            yield return ParamType(
                    $"param-{id}-within-limit",
                    description,
                    new ParamTypeInput(tokens, within)
                )
                .Expect(dialect, $"ok type={typeName}");
        }
    }
}
