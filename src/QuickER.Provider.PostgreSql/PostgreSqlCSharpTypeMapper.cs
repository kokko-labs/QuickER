using System.Globalization;
using System.Text.RegularExpressions;
using QuickER.CodeGen.CSharp;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Provider.PostgreSql;

/// <summary>
/// PostgreSQL のデータ型表記を C# 型へ変換するマッパー
/// </summary>
/// <remarks>
/// 対応規則（PostgreSQL 型 → C# 型）:
/// <list type="bullet">
/// <item><description>boolean → bool、smallint → short、integer → int、bigint → long</description></item>
/// <item><description>real → float、double precision → double</description></item>
/// <item><description>numeric / decimal / money → decimal</description></item>
/// <item><description>date / timestamp → DateTime、time → TimeSpan、timestamptz → DateTimeOffset</description></item>
/// <item><description>uuid → Guid</description></item>
/// <item><description>bytea → byte[]（参照型）。長さ宣言を持たないため常に無制限バイナリ</description></item>
/// <item><description>varchar / char / text / xml / json / jsonb → string（長さ指定があれば MaxLength として保持）</description></item>
/// <item><description>date / timestamp / time / timetz / xml / json / jsonb / money は、生成 EF Core の DbContext が列の型を教える
/// （<see cref="CSharpTypeInfo.EfCoreColumnType"/>。Npgsql の EF Core のプロバイダの既定の対応では書き込めないか、time は範囲の外の値を
/// 黙って変えて書くため）</description></item>
/// <item><description>未知の型 → string（生成失敗を避けるための安全側フォールバック。<c>CSharpTypeInfo.IsFallbackType</c> に true を刻む）</description></item>
/// </list>
/// 型名は大文字小文字を区別せず、"varchar(50)" のような長さ指定付き表記や "double precision" 等の複数語型名を受け付ける。
/// </remarks>
public sealed partial class PostgreSqlCSharpTypeMapper : IColumnTypeMapper
{
    /// <summary><see cref="IColumnTypeMapper"/> 実装。静的 <see cref="ResolveColumnTypes"/> へ委譲する</summary>
    IReadOnlyDictionary<Guid, CSharpTypeInfo> IColumnTypeMapper.ResolveColumnTypes(
        ErDiagram diagram
    ) => ResolveColumnTypes(diagram);

    /// <summary>
    /// ER 図の全カラムの PostgreSQL 型を解決し、カラム ID → C# 型情報の対応表を構築する
    /// </summary>
    /// <remarks>
    /// コード生成器（<see cref="QuickER.CodeGen.CSharp.CSharpCodeGenerationService" />）は DB 非依存で、
    /// 解決済みの型情報を入力として受け取る。型解決という PostgreSQL 固有の責務はこのライブラリが担う。
    /// </remarks>
    public static IReadOnlyDictionary<Guid, CSharpTypeInfo> ResolveColumnTypes(ErDiagram diagram)
    {
        ArgumentNullException.ThrowIfNull(diagram);
        var mapper = new PostgreSqlCSharpTypeMapper();
        var result = new Dictionary<Guid, CSharpTypeInfo>();
        foreach (var entity in diagram.Entities)
        {
            foreach (var column in entity.Columns)
            {
                result[column.Id] = mapper.Map(column.DataType);
            }
        }

        return result;
    }

    /// <summary>
    /// PostgreSQL のデータ型表記を C# 型情報へ変換する
    /// </summary>
    /// <param name="dataType">PostgreSQL のデータ型表記（例: "integer", "varchar(50)", "timestamptz"）</param>
    /// <returns>C# 型名・参照型区分・最大長を持つ型情報。未知の型は string にフォールバックする</returns>
    public CSharpTypeInfo Map(string dataType)
    {
        var normalized = Normalize(dataType);

        // 配列型（integer[] / varchar(20)[3] / integer array / 多次元表記）は要素型へ解決してから [] を足す。
        // PostgreSQL の多次元配列は 1 次元と同じ型（Npgsql も要素型の 1 次元配列を返す）ため [] は 1 つへ畳む
        if (
            PostgreSqlTypeNotation.ArraySuffixPattern().Match(normalized) is
            { Success: true } suffix
        )
        {
            return Array(
                Map(normalized[..suffix.Index]),
                isMultiDimensional: suffix.Value.Count(character => character == '[') > 1
            );
        }

        var arguments = TypeArgumentsRegex().Match(normalized);
        var writtenType = GetBaseType(normalized);
        var baseType = ResolveBaseType(
            writtenType,
            arguments.Success ? arguments.Value.Trim('(', ')', ' ') : null
        );
        var maxLength = TryGetLength(normalized);
        var (precision, scale) = TryGetPrecisionScale(normalized);

        return baseType switch
        {
            "boolean" => Value("bool"),
            "smallint" => Value("short"),
            "integer" => Value("int"),
            "bigint" => Value("long"),
            "real" => Value("float"),
            "double precision" => Value("double"),
            "numeric" => Decimal(precision, scale),
            // Npgsql の EF Core のプロバイダは、列の型を教えない decimal を numeric のパラメータで送り、PostgreSQL は money と numeric を
            // 比べる演算子を持たない。money の列にだけ列の型を教える
            "money" => Value("decimal") with { EfCoreColumnType = "money" },
            // Npgsql の EF Core のプロバイダは、列の型を教えない DateTime を timestamp with time zone として送り、
            // Kind=Unspecified の値を断る。date・timestamp の列にだけ列の型を教える（timestamptz は既定の対応のまま）
            "date" => Value("DateTime") with { EfCoreColumnType = "date" },
            "timestamp" => Value("DateTime") with
            {
                EfCoreColumnType = "timestamp without time zone",
            },
            "timestamptz" => Value("DateTimeOffset"),
            // 列の型を教えない TimeSpan は interval のパラメータで送られ、PostgreSQL は interval から time への代入で日の部分を
            // 黙って落とす（1.01:00 は 01:00、-01:00 は 23:00 で保存される）。time の列にだけ列の型を教え、範囲（0〜24:00:00）の外の
            // 値の書き込みを DB に断らせる（範囲の外の値との比較は PostgreSqlQueryParameterInterceptor が interval で束縛し直す）
            "time" => Value("TimeSpan") with { EfCoreColumnType = "time" },
            // time with time zone は「時刻＋オフセット」。Npgsql が返す CLR 型は DateTimeOffset で、
            // TimeSpan で受けると読み取り自体が InvalidCastException になる（実 PG で実測）。
            // DateTimeOffset の既定の対応は timestamp with time zone で、UTC 以外のオフセットを断るので列の型を教える
            "time with time zone" => Value("DateTimeOffset") with
            {
                EfCoreColumnType = "time with time zone",
            },
            "uuid" => Value("Guid"),
            // interval / inet / cidr は Npgsql が文字列として読めない（GetFieldValue<string> が InvalidCastException＝
            // その列を持つ表の行の組み立てが丸ごと失敗する）。Npgsql 10 が返す CLR 型へ写す（実 PostgreSQL 16 で実測。
            // EF Core 経由の読み書きも通る）。inet を IPAddress で読むとネットマスク（/24 等）は落ちる＝Npgsql の既定の写し方
            // TimeSpan は月と年の成分を持てない（ほかに写せる C# の型も無い）ので、成分の持ち方を添えて生成時の診断に名指しさせる。
            // 欄の指定が年と月だけの綴り以外（interval day to second も）は、日・時刻だけの値も月のある値も入る
            "interval" => Value("TimeSpan") with
            {
                IntervalMonthPart = writtenType
                    is "interval year"
                        or "interval month"
                        or "interval year to month"
                    ? IntervalMonthPart.Only
                    : IntervalMonthPart.Possible,
            },
            "inet" => new CSharpTypeInfo
            {
                TypeName = "System.Net.IPAddress",
                IsReferenceType = true,
                // EditModel は参照型の入力を文字列として代入する＝IPAddress を載せるとコンパイルできない
                IsTextInputUnsupported = true,
            },
            "cidr" => Value("System.Net.IPNetwork"),
            // bytea は長さ宣言を持たず上限が分からないため無制限バイナリ
            "bytea" => Reference("byte[]", isUnboundedBinary: true),
            // 文字列系のみ MaxLength を保持し、[MaxLength] 属性の生成に使う
            "varchar" or "char" or "text" => Reference("string", maxLength),
            // 列の型を教えない string は text のパラメータで送られ、PostgreSQL が json・jsonb・xml の列への書き込みを断る（42804）
            "xml" or "json" or "jsonb" => Reference("string", maxLength) with
            {
                EfCoreColumnType = baseType,
            },
            // 未知の型は string として扱い、生成自体は継続させる
            _ => Reference("string", isFallbackType: true),
        };
    }

    /// <summary>要素型の型情報から、配列（<c>要素型[]</c>）の型情報を作成する</summary>
    /// <param name="element">要素の型情報</param>
    /// <param name="isMultiDimensional">図の型表記が 2 次元以上で宣言しているか</param>
    /// <remarks>
    /// <para>
    /// <c>MaxLength</c> は引き継がない。<c>varchar(20)[]</c> の 20 は<b>要素の長さ</b>だが、
    /// 生成コードの <c>[MaxLength]</c> は配列では<b>要素数</b>の意味になるため、誤った検証を宣言するより
    /// 出さないほうが正しい（要素の長さは生成コードに載らない＝docs に明記）。
    /// </para>
    /// <para>
    /// <c>IsUnboundedBinary</c> も引き継がない（ストリーミングアクセサは配列を扱えない）。
    /// 要素型が解決できなかった場合（<c>geometry[]</c> 等）は要素側の <c>IsFallbackType</c> を引き継ぎ、
    /// 生成時 Info で名指しされる。
    /// </para>
    /// <para>
    /// EF Core に教える列の型（<see cref="CSharpTypeInfo.EfCoreColumnType"/>）は要素の型に <c>[]</c> を付けて引き継ぐ
    /// （<c>date[]</c>・<c>jsonb[]</c> など）。要素と同じく、教えないと Npgsql の EF Core のプロバイダが <c>DateTime[]</c> を
    /// <c>timestamp with time zone[]</c>、<c>string[]</c> を <c>text[]</c> で送り、書き込みを断られる（実 PostgreSQL で実測）。
    /// </para>
    /// </remarks>
    private static CSharpTypeInfo Array(CSharpTypeInfo element, bool isMultiDimensional) =>
        new()
        {
            TypeName = element.TypeName + "[]",
            IsReferenceType = true,
            IsFallbackType = element.IsFallbackType,
            IsArray = true,
            IsMultiDimensionalArray = isMultiDimensional,
            IntervalMonthPart = element.IntervalMonthPart,
            EfCoreColumnType = element.EfCoreColumnType is { } columnType
                ? columnType + "[]"
                : null,
        };

    /// <summary>値型の型情報を作成する</summary>
    private static CSharpTypeInfo Value(string typeName) =>
        new() { TypeName = typeName, IsReferenceType = false };

    /// <summary>decimal 型の型情報を作成する（精度・スケールを保持し、値オブジェクトの桁数検証に使う）</summary>
    private static CSharpTypeInfo Decimal(int? precision, int? scale) =>
        new()
        {
            TypeName = "decimal",
            IsReferenceType = false,
            Precision = precision,
            Scale = scale,
        };

    /// <summary>参照型の型情報を作成する</summary>
    /// <param name="maxLength">文字列型の最大長。長さ指定なしの場合は null</param>
    /// <param name="isUnboundedBinary">無制限バイナリ（bytea 等）かどうか</param>
    /// <param name="isFallbackType">型カタログが解析できず安全側の string フォールバックで決まったかどうか</param>
    private static CSharpTypeInfo Reference(
        string typeName,
        int? maxLength = null,
        bool isUnboundedBinary = false,
        bool isFallbackType = false
    ) =>
        new()
        {
            TypeName = typeName,
            IsReferenceType = true,
            MaxLength = maxLength,
            IsUnboundedBinary = isUnboundedBinary,
            IsFallbackType = isFallbackType,
        };

    /// <summary>データ型表記を前後空白除去・小文字化・空白畳み込みで正規化する</summary>
    private static string Normalize(string dataType) =>
        WhitespaceRegex().Replace(dataType.Trim().ToLowerInvariant(), " ");

    /// <summary>長さ指定の括弧を除いた基本型名を取り出す（例: "varchar(50)" → "varchar"）</summary>
    /// <remarks>
    /// 括弧より後ろを切り捨てるのではなく<b>括弧の部分だけを取り除く</b>。PostgreSQL は
    /// <c>timestamp(6) with time zone</c> / <c>time(3) with time zone</c> のように<b>括弧の後ろへ</b>
    /// 時間帯の語を置くため、切り捨てると時間帯の情報ごと落ちて <c>timestamp</c> / <c>time</c> に見え、
    /// 別名の解決が <c>timestamptz</c> / <c>time with time zone</c> へ到達できない。
    /// </remarks>
    private static string GetBaseType(string normalizedDataType) =>
        WhitespaceRegex()
            .Replace(TypeArgumentsRegex().Replace(normalizedDataType, " "), " ")
            .Trim();

    /// <summary>基本型名の別名を解決する（範囲の修飾つきの <c>interval day to second</c> などは <c>interval</c>）</summary>
    /// <param name="baseType">括弧の部分を除いた型名</param>
    /// <param name="args">括弧の中の文字列（括弧が無ければ null）</param>
    private static string ResolveBaseType(string baseType, string? args) =>
        baseType.StartsWith("interval ", StringComparison.Ordinal)
            ? "interval"
            : PostgreSqlTypeNotation.ResolveAlias(baseType, args);

    /// <summary>
    /// 長さ指定から最大長を抽出する
    /// </summary>
    /// <returns>数値の長さ指定があればその値、長さ指定なしの場合は null</returns>
    private static int? TryGetLength(string normalizedDataType)
    {
        var match = LengthRegex().Match(normalizedDataType);
        if (!match.Success)
        {
            return null;
        }

        return int.TryParse(
            match.Groups[1].Value,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var length
        )
            ? length
            : null;
    }

    /// <summary>
    /// numeric の精度・スケールを抽出する（例: "numeric(18,2)" → (18, 2)、"numeric(10)" → (10, null)）
    /// </summary>
    /// <returns>精度・スケール。指定が無い場合はそれぞれ null</returns>
    private static (int? Precision, int? Scale) TryGetPrecisionScale(string normalizedDataType)
    {
        var match = PrecisionScaleRegex().Match(normalizedDataType);
        if (!match.Success)
        {
            return (null, null);
        }

        int? precision = int.TryParse(
            match.Groups[1].Value,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var p
        )
            ? p
            : null;
        int? scale =
            match.Groups[2].Success
            && int.TryParse(
                match.Groups[2].Value,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var s
            )
                ? s
                : null;
        return (precision, scale);
    }

    /// <summary>括弧の引数部（長さ・精度・空間型のパラメータ）を検出する正規表現</summary>
    [GeneratedRegex(@"\([^)]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex TypeArgumentsRegex();

    /// <summary>連続する空白を検出する正規表現（複数語型名の畳み込みに使う）</summary>
    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRegex();

    /// <summary>長さ指定 "(数値)" を検出する正規表現</summary>
    [GeneratedRegex(@"\(\s*([0-9]+)\s*\)", RegexOptions.CultureInvariant)]
    private static partial Regex LengthRegex();

    /// <summary>numeric の "(精度)" または "(精度,スケール)" を検出する正規表現</summary>
    [GeneratedRegex(@"\(\s*([0-9]+)\s*(?:,\s*([0-9]+)\s*)?\)", RegexOptions.CultureInvariant)]
    private static partial Regex PrecisionScaleRegex();
}
