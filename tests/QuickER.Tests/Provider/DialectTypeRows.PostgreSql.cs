using System.Text;
using QuickER.Dialects;
using QuickER.Provider;
using static QuickER.Tests.Provider.DialectTypeRow;

namespace QuickER.Tests.Provider;

internal static partial class DialectTypeRows
{
    private const string PgSimpleKind = "主要型を正規型へ解析できる";
    private const string PgAlias = "別名を正規化して解析できる";
    private const string PgMultiWord = "複数語の日付時刻型名を正規化して解析できる";
    private const string PgUnconvertible = "変換不能な型は TryParse が false を返す";
    private const string PgModifier = "修飾子が名称の途中へ入る PostgreSQL の正準表記も解析できる";
    private const string PgFormatSimple =
        "TryFormat が主要な正規型からネイティブ型文字列を生成する";
    private const string PgBinaryAny =
        "TryFormat の Binary / FixedBinary は長さを問わず bytea を生成する";
    private const string PgRoundTrip = "パース → フォーマットのラウンドトリップで型が保持される";
    private const string PgNegScale =
        "numeric(p,-s)（負のスケール）も Decimal として解析され同じ表記へ戻る";
    private const string PgNoNegPrecision =
        "符号を許すのはスケールだけ（負の長さ・精度は従来どおり変換不能）";
    private const string PgLimits =
        "TryFormat は PostgreSQL の上限を超える長さ・精度・スケールを書き出さない";
    private const string PgParamLimits =
        "TryFormatParameterType は列の上限を当てず、型を書けない規則だけを当てる";
    private const string PgNormalize = "Normalize: 図の短縮語彙を取込が返す表記へ寄せる";
    private const string PgIdempotent = "Normalize: 冪等";
    private const string PgImporter = "取込の正規化は同じ関数を通す";
    private const string PgWired = "PostgreSQL の capabilities は正規化を配線している";
    private const string PgTimetz = "time with time zone は DateTimeOffset へマップされる";
    private const string PgTimeNoTz =
        "time without time zone は TimeSpan のまま（EF Core に教える列の型は time）";
    private const string PgTsPrecision = "精度つきでも時間帯の語を落とさない";
    private const string PgUnknownMap = "未知の型は IsFallbackType が true になる";
    private const string PgKnownMap = "解決できる型は IsFallbackType が false になる";
    private const string PgNotUnbounded = "非バイナリ型は IsUnboundedBinary=false になる";
    private const string PgDriverType = "interval・cidr は Npgsql が返す CLR 型へ写す";
    private const string PgEfCoreColumnType =
        "Npgsql の EF Core の既定の対応で書けない列（date・timestamp・time・timetz・json・jsonb・xml）だけが EF Core に教える列の型を持つ";
    private const string PgConvertFromSql = "sqlserver → postgresql の代表変換";
    private const string PgConvertToSql = "postgresql → sqlserver の代表変換";

    private static DialectTypeRow PgParse(
        string id,
        string description,
        string input,
        string spec
    ) => Parse($"parse-postgresql-{id}", description, input).Expect(DialectNames.PostgreSql, spec);

    private static DialectTypeRow PgFormat(
        string id,
        string description,
        CanonicalType canonical,
        string spec,
        string? boundary = null
    )
    {
        var row = Format($"format-postgresql-{id}", description, canonical);

        if (boundary is not null)
        {
            row.Boundary(boundary);
        }

        return row.Expect(DialectNames.PostgreSql, spec);
    }

    private static DialectTypeRow PgFormatParam(
        string id,
        CanonicalType canonical,
        string spec,
        string? boundary = null
    )
    {
        var row = FormatParam($"format-param-postgresql-{id}", PgParamLimits, canonical);

        if (boundary is not null)
        {
            row.Boundary(boundary);
        }

        return row.Expect(DialectNames.PostgreSql, spec);
    }

    private static DialectTypeRow PgRoundTripRow(string id, string input) =>
        RoundTripText($"roundtrip-postgresql-{id}", PgRoundTrip, input)
            .Expect(DialectNames.PostgreSql, "same");

    private static DialectTypeRow PgNorm(
        string id,
        string description,
        string input,
        string expected
    ) =>
        Normalize($"normalize-postgresql-{id}", description, input)
            .Expect(DialectNames.PostgreSql, $"ok {expected}");

    private static DialectTypeRow PgMap(string id, string description, string input, string spec) =>
        Map($"map-postgresql-{id}", description, input).Expect(DialectNames.PostgreSql, spec);

    private static DialectTypeRow PgImport(string id, string name) =>
        ImportSpelling($"import-spelling-postgresql-{id}", PgImporter, new ImportedType(name))
            .Expect(DialectNames.PostgreSql, "ok normalize=1");

    private static DialectTypeRow PgSame(string id, string left, string right, string spec) =>
        SameType($"same-type-postgresql-{id}", PgWired, left, right)
            .Expect(DialectNames.PostgreSql, spec);

    private static DialectTypeRow PgConvertFromSqlServer(
        string id,
        string input,
        string expected
    ) =>
        Convert(
                $"convert-postgresql-from-sqlserver-{id}",
                PgConvertFromSql,
                new ConvertInput(DialectNames.SqlServer, input)
            )
            .Expect(DialectNames.PostgreSql, $"converted type={expected}");

    private static DialectTypeRow PgConvertToSqlServer(string id, string input, string expected) =>
        Convert(
                $"convert-postgresql-to-sqlserver-{id}",
                PgConvertToSql,
                new ConvertInput(DialectNames.PostgreSql, input)
            )
            .Expect(DialectNames.SqlServer, $"converted type={expected}");

    /// <summary>スキーマで修飾した型の名前の行（組み込みの型の別名へ読み替えない・C# の型は修飾の無い利用者定義の型と同じ）</summary>
    private static IEnumerable<DialectTypeRow> PostgreSqlQualifiedRows()
    {
        const string description =
            "スキーマで修飾した型は利用者定義の型で、組み込みの型の別名と同じ名前でも読み替えない";

        foreach (var name in new[] { "status", "numeric", "int4", "serial", "timestamp", "bpchar" })
        {
            yield return PgNorm($"qualified-{name}", description, $"sales.{name}", $"sales.{name}");
            yield return PgParse($"qualified-{name}", description, $"sales.{name}", "fail");
            yield return PgMap(
                $"qualified-{name}",
                description,
                $"sales.{name}",
                "ok type=string ref=1 fallback=1"
            );
        }

        yield return PgNorm(
            "qualified-numeric-zero-scale",
            description,
            "sales.numeric(18,0)",
            "sales.numeric(18,0)"
        );
        yield return PgNorm("qualified-array", description, "sales.int4[3][3]", "sales.int4[]");
        yield return PgNorm(
            "qualified-postgis-spaced",
            description,
            "gis.geometry (Point, 4326)",
            "gis.geometry(Point,4326)"
        );
        yield return PgMap(
            "unqualified-status",
            description,
            "status",
            "ok type=string ref=1 fallback=1"
        );
        yield return PgMap(
            "qualified-status-array",
            description,
            "sales.status[]",
            "ok type=string[] ref=1"
        );
        yield return PgMap(
            "unqualified-status-array",
            description,
            "status[]",
            "ok type=string[] ref=1"
        );

        foreach (
            var (id, left, right, expected) in new[]
            {
                ("case-only", "sales.status", "Sales.STATUS", "same"),
                ("other-schema", "sales.status", "hr.status", "different"),
                ("unqualified", "sales.status", "status", "different"),
                ("built-in-alias", "sales.int4", "integer", "different"),
                ("array", "sales.status[]", "sales.status[3]", "same"),
            }
        )
        {
            yield return SameType($"same-type-postgresql-qualified-{id}", description, left, right)
                .Expect(DialectNames.PostgreSql, expected);
        }
    }

    private static IEnumerable<DialectTypeRow> PostgreSqlRows() =>
        [
            // ---- 型カタログの事実 ----
            Catalog("catalog-postgresql-default-integer", "DefaultDataType は integer")
                .Expect(DialectNames.PostgreSql, "ok default=integer"),
            // ---- 解析：主要型 ----
            PgParse("simple-boolean", PgSimpleKind, "boolean", "ok kind=Boolean"),
            PgParse("simple-smallint", PgSimpleKind, "smallint", "ok kind=SmallInt"),
            PgParse("simple-integer", PgSimpleKind, "integer", "ok kind=Int32"),
            PgParse("simple-bigint", PgSimpleKind, "bigint", "ok kind=Int64"),
            PgParse("simple-real", PgSimpleKind, "real", "ok kind=Float32"),
            PgParse("simple-double-precision", PgSimpleKind, "double precision", "ok kind=Float64"),
            PgParse("simple-money", PgSimpleKind, "money", "ok kind=Money"),
            PgParse("simple-date", PgSimpleKind, "date", "ok kind=Date"),
            PgParse("simple-uuid", PgSimpleKind, "uuid", "ok kind=Guid"),
            PgParse("simple-xml", PgSimpleKind, "xml", "ok kind=Xml"),
            PgParse("simple-bytea", PgSimpleKind, "bytea", "ok kind=Binary"),
            // ---- 解析：別名 ----
            PgParse("alias-character-varying", PgAlias, "character varying", "ok kind=String"),
            PgParse("alias-character", PgAlias, "character", "ok kind=FixedString"),
            PgParse("alias-bpchar", PgAlias, "bpchar", "ok kind=FixedString"),
            PgParse("alias-int", PgAlias, "int", "ok kind=Int32"),
            PgParse("alias-int4", PgAlias, "int4", "ok kind=Int32"),
            PgParse("alias-int2", PgAlias, "int2", "ok kind=SmallInt"),
            PgParse("alias-int8", PgAlias, "int8", "ok kind=Int64"),
            PgParse("alias-bool", PgAlias, "bool", "ok kind=Boolean"),
            PgParse("alias-float4", PgAlias, "float4", "ok kind=Float32"),
            PgParse("alias-float8", PgAlias, "float8", "ok kind=Float64"),
            PgParse("alias-decimal", PgAlias, "decimal", "ok kind=Decimal"),
            // ---- 解析：複数語の日付時刻型名 ----
            PgParse(
                "multiword-timestamp-without-time-zone",
                PgMultiWord,
                "timestamp without time zone",
                "ok kind=DateTime"
            ),
            PgParse(
                "multiword-timestamp-with-time-zone",
                PgMultiWord,
                "timestamp with time zone",
                "ok kind=DateTimeOffset"
            ),
            PgParse("multiword-timestamptz", PgMultiWord, "timestamptz", "ok kind=DateTimeOffset"),
            PgParse(
                "multiword-time-without-time-zone",
                PgMultiWord,
                "time without time zone",
                "ok kind=Time"
            ),
            PgParse(
                "multiword-time-with-time-zone",
                PgMultiWord,
                "time with time zone",
                "ok kind=Time"
            ),
            PgParse("multiword-timetz", PgMultiWord, "timetz", "ok kind=Time"),
            // ---- 解析：空白・大文字小文字・長さ・精度 ----
            PgParse(
                "case-and-whitespace-varchar",
                "大文字小文字・空白を許容して解析できる",
                "  VARCHAR( 100 ) ",
                "ok kind=String len=100"
            ),
            PgParse(
                "extra-whitespace-double-precision",
                "複数語型名の空白ゆれ（DOUBLE  PRECISION）を許容する",
                "DOUBLE   PRECISION",
                "ok kind=Float64"
            ),
            PgParse(
                "varchar-length",
                "varchar(n) は String(n) として解析される",
                "varchar(50)",
                "ok kind=String len=50"
            ),
            PgParse(
                "text-max",
                "text は String(-1) として解析される",
                "text",
                "ok kind=String len=-1"
            ),
            PgParse(
                "char-length",
                "char(n) は FixedString(n) として解析される",
                "char(10)",
                "ok kind=FixedString len=10"
            ),
            PgParse(
                "numeric-precision-scale",
                "numeric(p,s) は Decimal(Precision,Scale) として解析される",
                "numeric(10,2)",
                "ok kind=Decimal p=10 s=2"
            ),
            PgParse(
                "numeric-negative-scale",
                PgNegScale,
                "numeric(10,-2)",
                "ok kind=Decimal p=10 s=-2"
            ),
            PgParse(
                "numeric-no-args",
                "numeric（引数省略）は Precision/Scale が null で解析される",
                "numeric",
                "ok kind=Decimal p=- s=-"
            ),
            PgParse(
                "timestamp-precision",
                "timestamp(p) は精度付き DateTime として解析される",
                "timestamp(3)",
                "ok kind=DateTime p=3"
            ),
            PgParse(
                "timestamptz-precision",
                "timestamptz(p) は精度付き DateTimeOffset として解析される",
                "timestamptz(6)",
                "ok kind=DateTimeOffset p=6"
            ),
            PgParse(
                "time-precision",
                "time(p) は精度付き Time として解析される",
                "time(6)",
                "ok kind=Time p=6"
            ),
            PgParse("json", "json は parse-only で Json として解析される", "json", "ok kind=Json"),
            PgParse("jsonb", "jsonb は Json として解析される", "jsonb", "ok kind=Json"),
            // ---- 解析：修飾子が名称の途中へ入る正準表記 ----
            PgParse(
                "modifier-timestamp-without-time-zone",
                PgModifier,
                "timestamp(3) without time zone",
                "ok kind=DateTime p=3"
            ),
            PgParse(
                "modifier-timestamp-with-time-zone",
                PgModifier,
                "timestamp(3) with time zone",
                "ok kind=DateTimeOffset p=3"
            ),
            PgParse(
                "modifier-time-without-time-zone",
                PgModifier,
                "time(3) without time zone",
                "ok kind=Time p=3"
            ),
            PgParse(
                "modifier-time-with-time-zone",
                PgModifier,
                "time(3) with time zone",
                "ok kind=Time p=3"
            ),
            // ---- 解析：変換不能（負の長さ・精度・int 範囲外は読めない引数の境界） ----
            PgParse("unconvertible-integer-array", PgUnconvertible, "integer[]", "fail"),
            PgParse("unconvertible-text-array", PgUnconvertible, "text[]", "fail"),
            PgParse("unconvertible-inet", PgUnconvertible, "inet", "fail"),
            PgParse("unconvertible-cidr", PgUnconvertible, "cidr", "fail"),
            PgParse("unconvertible-macaddr", PgUnconvertible, "macaddr", "fail"),
            PgParse("unconvertible-interval", PgUnconvertible, "interval", "fail"),
            PgParse("unconvertible-point", PgUnconvertible, "point", "fail"),
            PgParse("unconvertible-tsvector", PgUnconvertible, "tsvector", "fail"),
            PgParse("unconvertible-no-such-type", PgUnconvertible, "no_such_type", "fail"),
            PgParse("invalid-arg-varchar-negative", PgUnconvertible, "varchar(-5)", "fail")
                .Boundary(DialectTypeBoundaries.InvalidArg),
            PgParse(
                    "invalid-arg-varchar-out-of-int-range",
                    PgUnconvertible,
                    "varchar(99999999999)",
                    "fail"
                )
                .Boundary(DialectTypeBoundaries.InvalidArg),
            PgParse(
                    "invalid-arg-numeric-precision-out-of-int-range",
                    PgUnconvertible,
                    "numeric(99999999999,2)",
                    "fail"
                )
                .Boundary(DialectTypeBoundaries.InvalidArg),
            PgParse(
                    "invalid-arg-numeric-precision-negative",
                    PgNoNegPrecision,
                    "numeric(-10,2)",
                    "fail"
                )
                .Boundary(DialectTypeBoundaries.InvalidArg),
            PgParse("invalid-arg-timestamp-negative", PgNoNegPrecision, "timestamp(-1)", "fail")
                .Boundary(DialectTypeBoundaries.InvalidArg),
            // ---- 書き出し：主要型 ----
            PgFormat("simple-boolean", PgFormatSimple, Ct(CanonicalTypeKind.Boolean), "ok boolean"),
            PgFormat(
                "simple-smallint",
                PgFormatSimple,
                Ct(CanonicalTypeKind.SmallInt),
                "ok smallint"
            ),
            PgFormat("simple-int32", PgFormatSimple, Ct(CanonicalTypeKind.Int32), "ok integer"),
            PgFormat("simple-int64", PgFormatSimple, Ct(CanonicalTypeKind.Int64), "ok bigint"),
            PgFormat("simple-float32", PgFormatSimple, Ct(CanonicalTypeKind.Float32), "ok real"),
            PgFormat(
                "simple-float64",
                PgFormatSimple,
                Ct(CanonicalTypeKind.Float64),
                "ok double precision"
            ),
            PgFormat("simple-money", PgFormatSimple, Ct(CanonicalTypeKind.Money), "ok money"),
            PgFormat("simple-date", PgFormatSimple, Ct(CanonicalTypeKind.Date), "ok date"),
            PgFormat("simple-guid", PgFormatSimple, Ct(CanonicalTypeKind.Guid), "ok uuid"),
            PgFormat("simple-xml", PgFormatSimple, Ct(CanonicalTypeKind.Xml), "ok xml"),
            PgFormat(
                "tinyint-smallint",
                "TryFormat(TinyInt) は smallint を生成する（PG に tinyint は無い）",
                Ct(CanonicalTypeKind.TinyInt),
                "ok smallint"
            ),
            PgFormat(
                "string-length",
                "TryFormat(String(n)) は varchar(n) を生成する",
                Ct(CanonicalTypeKind.String, 100),
                "ok varchar(100)"
            ),
            PgFormat(
                "string-max",
                "TryFormat(String(-1)) は text を生成する",
                Ct(CanonicalTypeKind.String, -1),
                "ok text"
            ),
            PgFormat(
                "ansistring-length",
                "TryFormat(AnsiString(n)) は varchar(n) を生成する",
                Ct(CanonicalTypeKind.AnsiString, 50),
                "ok varchar(50)"
            ),
            PgFormat(
                "ansistring-max",
                "TryFormat(AnsiString(-1)) は text を生成する",
                Ct(CanonicalTypeKind.AnsiString, -1),
                "ok text"
            ),
            PgFormat(
                "fixedstring-length",
                "TryFormat(FixedString(n)) は char(n) を生成する",
                Ct(CanonicalTypeKind.FixedString, 10),
                "ok char(10)"
            ),
            PgFormat(
                "ansifixedstring-length",
                "TryFormat(AnsiFixedString(n)) は char(n) を生成する",
                Ct(CanonicalTypeKind.AnsiFixedString, 5),
                "ok char(5)"
            ),
            PgFormat("binary-50", PgBinaryAny, Ct(CanonicalTypeKind.Binary, 50), "ok bytea"),
            PgFormat("binary-max", PgBinaryAny, Ct(CanonicalTypeKind.Binary, -1), "ok bytea"),
            PgFormat(
                "fixedbinary-16",
                PgBinaryAny,
                Ct(CanonicalTypeKind.FixedBinary, 16),
                "ok bytea"
            ),
            PgFormat(
                "decimal-precision-scale",
                "TryFormat(Decimal) は numeric(p,s) を生成する",
                Ct(CanonicalTypeKind.Decimal, precision: 10, scale: 2),
                "ok numeric(10,2)"
            ),
            PgFormat(
                "datetime-precision",
                "TryFormat(DateTime, Precision指定あり) は timestamp(p) を生成する",
                Ct(CanonicalTypeKind.DateTime, precision: 3),
                "ok timestamp(3)"
            ),
            PgFormat(
                "datetimeoffset-timestamptz",
                "TryFormat(DateTimeOffset) は timestamptz を生成する",
                Ct(CanonicalTypeKind.DateTimeOffset),
                "ok timestamptz"
            ),
            PgFormat(
                "json-jsonb",
                "TryFormat(Json) は jsonb を生成する",
                Ct(CanonicalTypeKind.Json),
                "ok jsonb"
            ),
            // ---- 書き出し：上限の境界（ちょうどと 1 つ超え） ----
            PgFormat(
                "decimal-precision-at-limit",
                PgLimits,
                Ct(CanonicalTypeKind.Decimal, precision: 1000, scale: 0),
                "ok",
                DialectTypeBoundaries.AtLimit
            ),
            PgFormat(
                "decimal-precision-over-limit",
                PgLimits,
                Ct(CanonicalTypeKind.Decimal, precision: 1001, scale: 0),
                "fail",
                DialectTypeBoundaries.OverLimit
            ),
            PgFormat(
                "decimal-scale-at-limit",
                PgLimits,
                Ct(CanonicalTypeKind.Decimal, precision: 10, scale: 1000),
                "ok",
                DialectTypeBoundaries.AtLimit
            ),
            PgFormat(
                "decimal-scale-over-limit",
                PgLimits,
                Ct(CanonicalTypeKind.Decimal, precision: 10, scale: 1001),
                "fail",
                DialectTypeBoundaries.OverLimit
            ),
            PgFormat(
                "decimal-negative-scale-at-limit",
                PgLimits,
                Ct(CanonicalTypeKind.Decimal, precision: 10, scale: -1000),
                "ok",
                DialectTypeBoundaries.AtLimit
            ),
            PgFormat(
                "decimal-negative-scale-over-limit",
                PgLimits,
                Ct(CanonicalTypeKind.Decimal, precision: 10, scale: -1001),
                "fail",
                DialectTypeBoundaries.OverLimit
            ),
            PgFormat(
                "datetime-precision-at-limit",
                PgLimits,
                Ct(CanonicalTypeKind.DateTime, precision: 6),
                "ok",
                DialectTypeBoundaries.AtLimit
            ),
            PgFormat(
                "datetime-precision-over-limit",
                PgLimits,
                Ct(CanonicalTypeKind.DateTime, precision: 7),
                "fail",
                DialectTypeBoundaries.OverLimit
            ),
            PgFormat(
                "datetimeoffset-precision-at-limit",
                PgLimits,
                Ct(CanonicalTypeKind.DateTimeOffset, precision: 6),
                "ok",
                DialectTypeBoundaries.AtLimit
            ),
            PgFormat(
                "datetimeoffset-precision-over-limit",
                PgLimits,
                Ct(CanonicalTypeKind.DateTimeOffset, precision: 7),
                "fail",
                DialectTypeBoundaries.OverLimit
            ),
            PgFormat(
                "time-precision-at-limit",
                PgLimits,
                Ct(CanonicalTypeKind.Time, precision: 6),
                "ok",
                DialectTypeBoundaries.AtLimit
            ),
            PgFormat(
                "time-precision-over-limit",
                PgLimits,
                Ct(CanonicalTypeKind.Time, precision: 7),
                "fail",
                DialectTypeBoundaries.OverLimit
            ),
            PgFormat(
                "string-length-at-limit",
                PgLimits,
                Ct(CanonicalTypeKind.String, 10485760),
                "ok",
                DialectTypeBoundaries.AtLimit
            ),
            PgFormat(
                "string-length-over-limit",
                PgLimits,
                Ct(CanonicalTypeKind.String, 10485761),
                "fail",
                DialectTypeBoundaries.OverLimit
            ),
            PgFormat(
                "ansistring-length-at-limit",
                PgLimits,
                Ct(CanonicalTypeKind.AnsiString, 10485760),
                "ok",
                DialectTypeBoundaries.AtLimit
            ),
            PgFormat(
                "ansistring-length-over-limit",
                PgLimits,
                Ct(CanonicalTypeKind.AnsiString, 10485761),
                "fail",
                DialectTypeBoundaries.OverLimit
            ),
            PgFormat(
                "fixedstring-length-at-limit",
                PgLimits,
                Ct(CanonicalTypeKind.FixedString, 10485760),
                "ok",
                DialectTypeBoundaries.AtLimit
            ),
            PgFormat(
                "fixedstring-length-over-limit",
                PgLimits,
                Ct(CanonicalTypeKind.FixedString, 10485761),
                "fail",
                DialectTypeBoundaries.OverLimit
            ),
            PgFormat(
                "ansifixedstring-length-at-limit",
                PgLimits,
                Ct(CanonicalTypeKind.AnsiFixedString, 10485760),
                "ok",
                DialectTypeBoundaries.AtLimit
            ),
            PgFormat(
                "ansifixedstring-length-over-limit",
                PgLimits,
                Ct(CanonicalTypeKind.AnsiFixedString, 10485761),
                "fail",
                DialectTypeBoundaries.OverLimit
            ),
            PgFormat(
                "string-max-under-limits",
                PgLimits,
                Ct(CanonicalTypeKind.String, -1),
                "ok text"
            ),
            PgFormat(
                "binary-large-under-limits",
                PgLimits,
                Ct(CanonicalTypeKind.Binary, 100000000),
                "ok bytea"
            ),
            // ---- パラメータ型の書き出し：列の上限を当てない ----
            PgFormatParam(
                "decimal-precision-over-limit",
                Ct(CanonicalTypeKind.Decimal, precision: 1001, scale: 0),
                "ok numeric(1001,0)",
                DialectTypeBoundaries.OverLimit
            ),
            PgFormatParam(
                "datetime-precision-over-limit",
                Ct(CanonicalTypeKind.DateTime, precision: 7),
                "ok timestamp(7)",
                DialectTypeBoundaries.OverLimit
            ),
            PgFormatParam(
                "string-length-over-limit",
                Ct(CanonicalTypeKind.String, 10485761),
                "ok varchar(10485761)",
                DialectTypeBoundaries.OverLimit
            ),
            PgFormatParam(
                "decimal-scale-over-limit",
                Ct(CanonicalTypeKind.Decimal, precision: 10, scale: 1001),
                "ok numeric(10,1001)",
                DialectTypeBoundaries.OverLimit
            ),
            PgFormatParam(
                "decimal-negative-scale-over-limit",
                Ct(CanonicalTypeKind.Decimal, precision: 10, scale: -1001),
                "ok numeric(10,-1001)",
                DialectTypeBoundaries.OverLimit
            ),
            PgFormatParam(
                "fixedstring-length-over-limit",
                Ct(CanonicalTypeKind.FixedString, 10485761),
                "ok char(10485761)",
                DialectTypeBoundaries.OverLimit
            ),
            PgFormatParam(
                "datetimeoffset-precision-over-limit",
                Ct(CanonicalTypeKind.DateTimeOffset, precision: 7),
                "ok timestamptz(7)",
                DialectTypeBoundaries.OverLimit
            ),
            PgFormatParam(
                "time-precision-over-limit",
                Ct(CanonicalTypeKind.Time, precision: 7),
                "ok time(7)",
                DialectTypeBoundaries.OverLimit
            ),
            PgFormatParam(
                "decimal-scale-without-precision",
                Ct(CanonicalTypeKind.Decimal, scale: 2),
                "fail"
            ),
            // ---- ラウンドトリップ ----
            PgRoundTripRow("boolean", "boolean"),
            PgRoundTripRow("smallint", "smallint"),
            PgRoundTripRow("integer", "integer"),
            PgRoundTripRow("bigint", "bigint"),
            PgRoundTripRow("numeric-10-2", "numeric(10,2)"),
            PgRoundTripRow("real", "real"),
            PgRoundTripRow("double-precision", "double precision"),
            PgRoundTripRow("money", "money"),
            PgRoundTripRow("varchar-100", "varchar(100)"),
            PgRoundTripRow("text", "text"),
            PgRoundTripRow("char-10", "char(10)"),
            PgRoundTripRow("bytea", "bytea"),
            PgRoundTripRow("date", "date"),
            PgRoundTripRow("time-6", "time(6)"),
            PgRoundTripRow("timestamp-3", "timestamp(3)"),
            PgRoundTripRow("timestamptz-6", "timestamptz(6)"),
            PgRoundTripRow("uuid", "uuid"),
            PgRoundTripRow("xml", "xml"),
            PgRoundTripRow("jsonb", "jsonb"),
            RoundTripText(
                    "roundtrip-postgresql-numeric-negative-scale",
                    PgNegScale,
                    "numeric(10,-2)"
                )
                .Expect(DialectNames.PostgreSql, "same"),
            // ---- 正規化（冪等と同期の能力の結線は自動に照合される） ----
            PgNorm("timestamp", PgNormalize, "timestamp", "timestamp(6)"),
            PgNorm("timestamp-upper", PgNormalize, "TIMESTAMP", "timestamp(6)"),
            PgNorm("timestamptz", PgNormalize, "timestamptz", "timestamptz(6)"),
            PgNorm("time", PgNormalize, "time", "time(6)"),
            PgNorm("timestamp-3", PgNormalize, "timestamp(3)", "timestamp(3)"),
            PgNorm("timestamptz-spaced-0", PgNormalize, "timestamptz ( 0 )", "timestamptz(0)"),
            PgNorm("timestamp-array", PgNormalize, "timestamp[]", "timestamp(6)[]"),
            PgNorm("numeric-18-0", PgNormalize, "numeric(18,0)", "numeric(18)"),
            PgNorm("numeric-18-0-upper", PgNormalize, "NUMERIC(18, 0)", "numeric(18)"),
            PgNorm("numeric-10-2", PgNormalize, "numeric(10,2)", "numeric(10,2)"),
            PgNorm("character-varying-50", PgNormalize, "CHARACTER VARYING(50)", "varchar(50)"),
            PgNorm(
                "time-with-time-zone",
                PgNormalize,
                "time with time zone",
                "time with time zone"
            ),
            PgNorm("integer-padded", PgNormalize, " integer ", "integer"),
            .. PostgreSqlQualifiedRows(),
            Normalize(
                    "normalize-postgresql-idempotent-timestamp-without-time-zone",
                    PgIdempotent,
                    "timestamp without time zone"
                )
                .Expect(DialectNames.PostgreSql, "ok"),
            Normalize(
                    "normalize-postgresql-idempotent-character-varying-20-array",
                    PgIdempotent,
                    "character varying(20)[]"
                )
                .Expect(DialectNames.PostgreSql, "ok"),
            // ---- 正規化：別名・省いた長さ・空白・配列（期待は実 PostgreSQL 16 の取込の表記） ----
            .. PgSpellingRows(),
            // ---- 取込の正規化は同じ関数を通す ----
            PgImport("timestamp-without-time-zone", "timestamp without time zone"),
            PgImport("numeric-18-0", "numeric(18,0)"),
            PgImport("character-varying-50", "character varying(50)"),
            // ---- 同期の能力の結線 ----
            PgSame("timestamp-default-precision", "timestamp", "timestamp(6)", "same"),
            PgSame("numeric-zero-scale", "numeric(18,0)", "numeric(18)", "same"),
            PgSame("timestamp-different-precision", "timestamp", "timestamp(3)", "different"),
            // ---- 型マッパー ----
            PgMap(
                "bytea-byte-array",
                "bytea は byte[]（参照型）へマップされる",
                "bytea",
                "ok type=byte[] ref=1"
            ),
            PgMap(
                "bytea-unbounded",
                "bytea は無制限バイナリと判定される",
                "bytea",
                "ok unbounded=1"
            ),
            PgMap("varchar-not-unbounded", PgNotUnbounded, "varchar(100)", "ok unbounded=0"),
            PgMap("integer-not-unbounded", PgNotUnbounded, "integer", "ok unbounded=0"),
            PgMap(
                "timetz-words",
                PgTimetz,
                "time with time zone",
                "ok type=DateTimeOffset ref=0 fallback=0 efcol=\"time with time zone\""
            ),
            PgMap(
                "timetz-short",
                PgTimetz,
                "timetz",
                "ok type=DateTimeOffset ref=0 fallback=0 efcol=\"time with time zone\""
            ),
            PgMap(
                "timetz-upper",
                PgTimetz,
                "TIME WITH TIME ZONE",
                "ok type=DateTimeOffset ref=0 fallback=0 efcol=\"time with time zone\""
            ),
            PgMap(
                "timetz-precision-words",
                PgTimetz,
                "time(3) with time zone",
                "ok type=DateTimeOffset ref=0 fallback=0 efcol=\"time with time zone\""
            ),
            PgMap(
                "timetz-precision-short",
                PgTimetz,
                "timetz(3)",
                "ok type=DateTimeOffset ref=0 fallback=0 efcol=\"time with time zone\""
            ),
            PgMap("time-plain", PgTimeNoTz, "time", "ok type=TimeSpan efcol=\"time\""),
            PgMap("time-precision", PgTimeNoTz, "time(6)", "ok type=TimeSpan efcol=\"time\""),
            PgMap(
                "time-without-time-zone",
                PgTimeNoTz,
                "time without time zone",
                "ok type=TimeSpan efcol=\"time\""
            ),
            PgMap(
                "time-precision-without-time-zone",
                PgTimeNoTz,
                "time(6) without time zone",
                "ok type=TimeSpan efcol=\"time\""
            ),
            PgMap(
                "timestamp-precision-with-time-zone",
                PgTsPrecision,
                "timestamp(6) with time zone",
                "ok type=DateTimeOffset efcol=-"
            ),
            PgMap(
                "timestamptz-precision",
                PgTsPrecision,
                "timestamptz(6)",
                "ok type=DateTimeOffset efcol=-"
            ),
            PgMap(
                "timestamp-precision-without-time-zone",
                PgTsPrecision,
                "timestamp(6) without time zone",
                "ok type=DateTime efcol=\"timestamp without time zone\""
            ),
            PgMap(
                "timestamp-precision-plain",
                PgTsPrecision,
                "timestamp(6)",
                "ok type=DateTime efcol=\"timestamp without time zone\""
            ),
            PgMap("geometry-fallback", PgUnknownMap, "geometry", "ok fallback=1"),
            PgMap("point-fallback", PgUnknownMap, "point", "ok fallback=1"),
            PgMap("integer-resolved", PgKnownMap, "integer", "ok fallback=0"),
            PgMap("varchar-50-resolved", PgKnownMap, "varchar(50)", "ok fallback=0"),
            PgMap("interval", PgDriverType, "interval", "ok type=TimeSpan ref=0 fallback=0"),
            PgMap(
                "interval-day-to-second",
                PgDriverType,
                "interval day to second(3)",
                "ok type=TimeSpan ref=0 fallback=0"
            ),
            PgMap(
                "interval-year-to-month",
                PgDriverType,
                "interval year to month",
                "ok type=TimeSpan ref=0 fallback=0"
            ),
            PgMap(
                "interval-precision",
                PgDriverType,
                "interval(3)",
                "ok type=TimeSpan ref=0 fallback=0"
            ),
            PgMap("cidr", PgDriverType, "cidr", "ok type=System.Net.IPNetwork ref=0 fallback=0"),
            // ---- 生成 EF Core の DbContext が列の型を教える列（宣言のセルに無い表記。セルの表記は matrix-map-* が見る）----
            PgMap(
                "json-efcore-column-type",
                PgEfCoreColumnType,
                "json",
                "ok type=string efcol=json"
            ),
            PgMap(
                "timestamp-plain-efcore-column-type",
                PgEfCoreColumnType,
                "timestamp",
                "ok type=DateTime efcol=\"timestamp without time zone\""
            ),
            PgMap(
                "timestamp-words-efcore-column-type",
                PgEfCoreColumnType,
                "timestamp without time zone",
                "ok type=DateTime efcol=\"timestamp without time zone\""
            ),
            PgMap(
                "text-no-efcore-column-type",
                PgEfCoreColumnType,
                "text",
                "ok type=string efcol=-"
            ),
            // 配列は要素の列の型に [] を付けて引き継ぐ（要素が教えない型なら配列も教えない）
            .. new (string Slug, string Native, string Spec)[]
            {
                ("date", "date[]", "ok type=DateTime[] array=1 efcol=\"date[]\""),
                ("time", "time[]", "ok type=TimeSpan[] array=1 efcol=\"time[]\""),
                (
                    "timestamp-6",
                    "timestamp(6)[]",
                    "ok type=DateTime[] array=1 efcol=\"timestamp without time zone[]\""
                ),
                (
                    "timetz-words",
                    "time with time zone[]",
                    "ok type=DateTimeOffset[] array=1 efcol=\"time with time zone[]\""
                ),
                ("json", "json[]", "ok type=string[] array=1 efcol=\"json[]\""),
                ("jsonb", "jsonb[]", "ok type=string[] array=1 efcol=\"jsonb[]\""),
                ("xml", "xml[]", "ok type=string[] array=1 efcol=\"xml[]\""),
                ("integer", "integer[]", "ok type=int[] array=1 efcol=-"),
                ("integer-two-dimensions", "integer[][]", "ok type=int[] array=1 efcol=-"),
                ("text", "text[]", "ok type=string[] array=1 efcol=-"),
                ("bytea", "bytea[]", "ok type=byte[][] array=1 efcol=-"),
                ("timestamptz", "timestamptz[]", "ok type=DateTimeOffset[] array=1 efcol=-"),
            }.Select(item =>
                PgMap(
                    $"array-{item.Slug}-efcore-column-type",
                    PgEfCoreColumnType,
                    item.Native,
                    item.Spec
                )
            ),
            PgMap(
                "timestamptz-no-efcore-column-type",
                PgEfCoreColumnType,
                "timestamptz",
                "ok type=DateTimeOffset efcol=-"
            ),
            // ---- 方言切替：SQL Server → PostgreSQL ----
            PgConvertFromSqlServer("nvarchar-50", "nvarchar(50)", "varchar(50)"),
            PgConvertFromSqlServer("nvarchar-max", "nvarchar(max)", "text"),
            PgConvertFromSqlServer("int", "int", "integer"),
            PgConvertFromSqlServer("uniqueidentifier", "uniqueidentifier", "uuid"),
            PgConvertFromSqlServer("datetime2", "datetime2", "timestamp"),
            PgConvertFromSqlServer("datetimeoffset", "datetimeoffset", "timestamptz"),
            PgConvertFromSqlServer("varbinary-max", "varbinary(max)", "bytea"),
            PgConvertFromSqlServer("bit", "bit", "boolean"),
            Convert(
                    "convert-postgresql-from-sqlserver-hierarchyid-unconverted",
                    "sqlserver hierarchyid は postgresql へ変換できず Unconverted",
                    new ConvertInput(DialectNames.SqlServer, "hierarchyid")
                )
                .Expect(DialectNames.PostgreSql, "unconverted"),
            // ---- 方言切替：PostgreSQL → SQL Server ----
            PgConvertToSqlServer("varchar-50", "varchar(50)", "nvarchar(50)"),
            PgConvertToSqlServer("text", "text", "nvarchar(max)"),
            PgConvertToSqlServer("integer", "integer", "int"),
            PgConvertToSqlServer("uuid", "uuid", "uniqueidentifier"),
            PgConvertToSqlServer("timestamp", "timestamp", "datetime2"),
            PgConvertToSqlServer("timestamptz", "timestamptz", "datetimeoffset"),
            PgConvertToSqlServer("bytea", "bytea", "varbinary(max)"),
            PgConvertToSqlServer("boolean", "boolean", "bit"),
            PgConvertToSqlServer("double-precision", "double precision", "float"),
            PgConvertToSqlServer("jsonb", "jsonb", "nvarchar(max)"),
        ];

    /// <summary>図に書ける綴りと、その綴りで宣言した列を取り込むと返る表記（実 PostgreSQL 16 の実測）</summary>
    private static IEnumerable<DialectTypeRow> PgSpellingRows()
    {
        (string Input, string Expected)[] rows =
        [
            // 型名の別名（PostgreSqlTypeNotation.TypeNameAliases）
            ("int", "integer"),
            ("INT", "integer"),
            ("int4", "integer"),
            ("int2", "smallint"),
            ("int8", "bigint"),
            ("bool", "boolean"),
            ("float4", "real"),
            ("float8", "double precision"),
            ("decimal", "numeric"),
            ("decimal(10)", "numeric(10)"),
            ("decimal(10,0)", "numeric(10)"),
            ("decimal(10,2)", "numeric(10,2)"),
            ("decimal(10,-2)", "numeric(10,-2)"),
            ("dec", "numeric"),
            ("dec(10,2)", "numeric(10,2)"),
            ("nchar(10)", "char(10)"),
            ("national character(10)", "char(10)"),
            ("national character varying(10)", "varchar(10)"),
            ("char varying(10)", "varchar(10)"),
            ("national char(10)", "char(10)"),
            ("national char varying(10)", "varchar(10)"),
            ("nchar varying(10)", "varchar(10)"),
            // float(p) は 1〜24 が単精度・25〜53 と引数なしが倍精度（範囲の外は DB が断るので変えない）
            ("float", "double precision"),
            ("float(1)", "real"),
            ("FLOAT ( 24 )", "real"),
            ("float(25)", "double precision"),
            ("float(53)", "double precision"),
            ("float(0)", "float(0)"),
            ("float(54)", "float(54)"),
            ("float(24)[]", "real[]"),
            ("varbit(8)", "bit varying(8)"),
            ("varbit", "bit varying"),
            // 長さを省いた固定長は 1。長さの無い bpchar は長さの上限の無い別の型なので、char(1) にしない
            ("char", "char(1)"),
            ("character", "char(1)"),
            ("bit", "bit(1)"),
            ("nchar", "char(1)"),
            ("bpchar", "bpchar"),
            ("BPCHAR", "bpchar"),
            ("bpchar(10)", "char(10)"),
            ("character(10)", "char(10)"),
            // 時間帯つきの時刻は time with time zone（時間帯の無い time と混ぜない）
            ("timetz", "time with time zone"),
            ("timetz(3)", "time(3) with time zone"),
            ("time ( 3 )  with  time zone", "time(3) with time zone"),
            ("time(3) without time zone", "time(3)"),
            ("timestamp (3) with time zone", "timestamptz(3)"),
            // 小数秒の桁は 6 まで（7 以上は DB が断らずに 6 へ丸める。数として読めない大きさと負の桁は DB が断るので変えない）
            ("timestamp(6)", "timestamp(6)"),
            ("timestamp(7)", "timestamp(6)"),
            ("TIMESTAMP(10)", "timestamp(6)"),
            ("timestamp(2147483647)", "timestamp(6)"),
            ("timestamp(2147483648)", "timestamp(2147483648)"),
            ("timestamp(7) without time zone", "timestamp(6)"),
            ("timestamptz(7)", "timestamptz(6)"),
            ("timestamp(9) with time zone", "timestamptz(6)"),
            ("time(7)", "time(6)"),
            ("timetz(7)", "time(6) with time zone"),
            ("time(9) with time zone", "time(6) with time zone"),
            ("interval(7)", "interval(6)"),
            ("interval(6)", "interval(6)"),
            ("INTERVAL(3)", "INTERVAL(3)"),
            ("interval second(7)", "interval second(6)"),
            ("Interval Day  To Second(10)", "interval day to second(6)"),
            ("interval(7) day to second", "interval(7) day to second"),
            ("timestamp(7)[]", "timestamp(6)[]"),
            ("timetz(9)[]", "time(6) with time zone[]"),
            ("interval day to second(7)[]", "interval day to second(6)[]"),
            // 小数秒を持たない型の引数は桁でない
            ("varchar(7)", "varchar(7)"),
            ("intervals(7)", "intervals(7)"),
            // 空白（語の間は 1 つ・括弧の前後とカンマの前後は無し）
            ("varchar (10)", "varchar(10)"),
            ("varchar( 10 )", "varchar(10)"),
            ("character varying (10)", "varchar(10)"),
            ("character  varying(10)", "varchar(10)"),
            ("numeric(10, 2)", "numeric(10,2)"),
            ("numeric( 10 , 2 )", "numeric(10,2)"),
            ("numeric( 10 , -2 )", "numeric(10,-2)"),
            ("double  precision", "double precision"),
            ("bit varying (16)", "bit varying(16)"),
            ("geometry(Point, 4326)", "geometry(Point,4326)"),
            // 配列（要素へ同じ規則を当てる。DB は次元の数を覚えない）
            ("int[]", "integer[]"),
            ("bool[]", "boolean[]"),
            ("decimal(10,2)[]", "numeric(10,2)[]"),
            ("char[]", "char(1)[]"),
            ("bpchar[]", "bpchar[]"),
            ("timetz[]", "time with time zone[]"),
            ("varchar (10)[]", "varchar(10)[]"),
            ("integer[][]", "integer[]"),
            ("integer [] []", "integer[]"),
            ("integer array", "integer[]"),
            ("int4 ARRAY", "integer[]"),
            ("varchar(10) array", "varchar(10)[]"),
            ("varchar(10)array", "varchar(10)[]"),
            // 配列の大きさ（DB は大きさも覚えない）
            ("integer[3]", "integer[]"),
            ("integer[3][3]", "integer[]"),
            ("integer[ 3 ]", "integer[]"),
            ("integer ARRAY[3]", "integer[]"),
            ("varchar(10)[3]", "varchar(10)[]"),
            // 採番の略記（DB は整数の列と採番の既定値を作る。配列の要素には使えず DB が断るので変えない）
            ("serial", "integer"),
            ("SERIAL", "integer"),
            ("serial4", "integer"),
            ("bigserial", "bigint"),
            ("serial8", "bigint"),
            ("smallserial", "smallint"),
            ("serial2", "smallint"),
            ("serial[]", "serial[]"),
            // 規則の無い表記は綴りを変えない（大文字小文字・区切り識別子・修飾子の位置）
            ("integer", "integer"),
            ("numeric", "numeric"),
            ("varchar", "varchar"),
            ("bit varying(16)", "bit varying(16)"),
            ("interval day to second(3)", "interval day to second(3)"),
            ("MyType", "MyType"),
            ("sales.MyType", "sales.MyType"),
            ("\"char\"", "\"char\""),
            ("\"My  Type\"", "\"My  Type\""),
        ];

        foreach (var (input, expected) in rows)
        {
            yield return PgNorm($"spelling-{SpellingSlug(input)}", PgNormalize, input, expected);
        }

        // 外部キーの両端に並べられる組か（同じ型の別の綴り）。違う型の組は対照
        (string Left, string Right, string Spec)[] pairs =
        [
            ("numeric(10,2)", "numeric(10, 2)", "same"),
            ("bpchar(10)", "char(10)", "same"),
            ("int", "integer", "same"),
            ("int4", "bigint", "different"),
            ("bpchar", "char", "different"),
            ("timetz", "time", "different"),
            ("varchar", "varchar(1)", "different"),
            ("timestamp(7)", "timestamp", "same"),
            ("timestamp(5)", "timestamp(6)", "different"),
            ("serial", "integer", "same"),
            ("bigserial", "int8", "same"),
            ("smallserial", "smallint", "same"),
            ("serial", "bigint", "different"),
            ("bigserial", "integer", "different"),
            ("integer array", "integer[]", "same"),
            ("integer[3]", "integer[]", "same"),
            ("integer[][]", "integer[]", "same"),
            ("integer[3][3]", "integer[]", "same"),
            ("integer[3]", "bigint[]", "different"),
        ];

        foreach (var (left, right, spec) in pairs)
        {
            yield return PgSame(
                $"spelling-{SpellingSlug(left)}-vs-{SpellingSlug(right)}",
                left,
                right,
                spec
            );
        }

        // 同義語も、取り込んだ表記と同じ型・同じ正規型として読む（長さを省いた固定長には長さ 1 を読ませない）
        (string Native, string Map, string Kind)[] synonyms =
        [
            ("float", "ok type=double fallback=0", "Float64"),
            ("float(24)", "ok type=float fallback=0", "Float32"),
            ("float( 25 )", "ok type=double fallback=0", "Float64"),
            ("dec(10,2)", "ok type=decimal p=10 s=2 fallback=0", "Decimal"),
            ("nchar", "ok type=string ref=1 maxlen=- fallback=0", "FixedString"),
            ("nchar(10)", "ok type=string ref=1 maxlen=10 fallback=0", "FixedString"),
            ("national character(10)", "ok type=string ref=1 maxlen=10 fallback=0", "FixedString"),
            (
                "national character varying(10)",
                "ok type=string ref=1 maxlen=10 fallback=0",
                "String"
            ),
            ("char varying(10)", "ok type=string ref=1 maxlen=10 fallback=0", "String"),
            ("national char(10)", "ok type=string ref=1 maxlen=10 fallback=0", "FixedString"),
            ("national char varying(10)", "ok type=string ref=1 maxlen=10 fallback=0", "String"),
            ("nchar varying(10)", "ok type=string ref=1 maxlen=10 fallback=0", "String"),
            ("dec(10,2)[]", "ok type=decimal[] array=1 fallback=0", ""),
            // 小数秒の桁が 6 を超えても、C# の型は変わらない
            ("timestamp(7)", "ok type=DateTime fallback=0", "DateTime p=7"),
            ("timestamptz(7)", "ok type=DateTimeOffset fallback=0", "DateTimeOffset p=7"),
            ("time(7)", "ok type=TimeSpan fallback=0", "Time p=7"),
            ("timetz(7)", "ok type=DateTimeOffset fallback=0", ""),
            ("interval(7)", "ok type=TimeSpan fallback=0", ""),
            // 採番の略記は、DB が作る整数の型
            ("serial", "ok type=int fallback=0", "Int32"),
            ("serial4", "ok type=int fallback=0", "Int32"),
            ("bigserial", "ok type=long fallback=0", "Int64"),
            ("serial8", "ok type=long fallback=0", "Int64"),
            ("smallserial", "ok type=short fallback=0", "SmallInt"),
            ("serial2", "ok type=short fallback=0", "SmallInt"),
            ("integer array", "ok type=int[] array=1 fallback=0", ""),
            ("integer[3]", "ok type=int[] array=1 fallback=0", ""),
            ("integer[3][3]", "ok type=int[] array=1 fallback=0", ""),
            ("integer array[3]", "ok type=int[] array=1 fallback=0", ""),
            // 読めないままの型（代替の string）
            ("bit", "ok type=string fallback=1", ""),
            ("varbit(8)", "ok type=string fallback=1", ""),
            ("float(54)", "ok type=string fallback=1", ""),
        ];

        foreach (var (native, map, kind) in synonyms)
        {
            yield return PgMap(
                $"synonym-{SpellingSlug(native)}",
                "同義語は、取り込むと返る型と同じ C# の型へマップされる",
                native,
                map
            );

            if (kind.Length > 0)
            {
                yield return PgParse(
                    $"synonym-{SpellingSlug(native)}",
                    PgAlias,
                    native,
                    $"ok kind={kind}"
                );
            }
        }

        // 型マッパーは括弧の内側の空白を長さの一部として読む
        yield return PgMap(
            "length-spaced-inside",
            "括弧の内側に空白のある長さも読む",
            "varchar( 10 )",
            "ok type=string ref=1 maxlen=10 fallback=0"
        );
    }

    /// <summary>綴りから行 Id の部分を作る（空白・括弧・大文字の違いを Id に残す）</summary>
    private static string SpellingSlug(string text)
    {
        var builder = new StringBuilder();

        foreach (var c in text)
        {
            builder.Append(
                c switch
                {
                    ' ' => "-sp",
                    '(' => "-",
                    ')' => "",
                    ',' => "-",
                    '*' => "star",
                    '-' => "-minus",
                    '[' => "-array",
                    ']' => "",
                    '"' => "-quoted-",
                    '\'' => "-q-",
                    '\\' => "-backslash-",
                    '.' => "-dot-",
                    _ when char.IsAsciiLetterUpper(c) => $"-up{char.ToLowerInvariant(c)}",
                    _ => c.ToString(),
                }
            );
        }

        return builder.ToString().Trim('-').Replace("--", "-", StringComparison.Ordinal);
    }
}
