using System.Globalization;
using System.Text.RegularExpressions;
using QuickER.Provider;

namespace QuickER.Provider.SqlServer;

/// <summary>
/// SQL Server 向けの <see cref="ITypeCatalog"/> 実装。
/// ネイティブ型文字列（<c>nvarchar(100)</c> 等）と正規型 <see cref="CanonicalType"/> を相互変換する
/// </summary>
/// <remarks>
/// <c>hierarchyid</c> / <c>geography</c> / <c>geometry</c> / <c>sql_variant</c> は
/// 正規型に対応する概念が無いため変換不能として扱う（<see cref="TryParse"/> が <c>false</c> を返す）。
/// <c>timestamp</c> / <c>rowversion</c> は <see cref="CanonicalTypeKind.RowVersion"/> として解析し、
/// <see cref="TryFormat"/> は代表表記 <c>rowversion</c> を出力する（<c>timestamp</c> は非推奨の別名のため）。
/// <c>numeric</c> / <c>ntext</c> / <c>text</c> / <c>image</c> / <c>datetime</c> / <c>smalldatetime</c> / <c>smallmoney</c> は
/// 解析のみ対応する「parse-only」型で、<see cref="TryFormat"/> では代表型（<c>decimal</c> / <c>nvarchar(max)</c> /
/// <c>varchar(max)</c> / <c>varbinary(max)</c> / <c>datetime2</c> / <c>money</c>）を出力する。
/// </remarks>
public sealed partial class SqlServerTypeCatalog : ITypeCatalog
{
    /// <inheritdoc />
    public IReadOnlyList<string> DataTypes => SqlServerDataTypes.All;

    /// <inheritdoc />
    public string DefaultDataType => "int";

    [GeneratedRegex(
        @"^\s*(?<name>[a-zA-Z_][a-zA-Z0-9_]*(?:\s+[a-zA-Z_][a-zA-Z0-9_]*)*)\s*(\(\s*(?<arg1>max|-?[0-9]+)\s*(,\s*(?<arg2>-?[0-9]+)\s*)?\))?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex TypePattern();

    /// <inheritdoc />
    public bool TryParse(string nativeType, out CanonicalType canonical)
    {
        canonical = null!;

        if (string.IsNullOrWhiteSpace(nativeType))
        {
            return false;
        }

        var match = TypePattern().Match(SqlServerTypeNotation.ResolveSpelling(nativeType));

        if (!match.Success)
        {
            return false;
        }

        var name = SqlServerTypeNotation.ResolveAlias(match.Groups["name"].Value);
        string? arg1 = match.Groups["arg1"].Success ? match.Groups["arg1"].Value : null;
        string? arg2 = match.Groups["arg2"].Success ? match.Groups["arg2"].Value : null;

        switch (name)
        {
            case "bit":
                canonical = new CanonicalType(CanonicalTypeKind.Boolean);
                return true;

            case "tinyint":
                canonical = new CanonicalType(CanonicalTypeKind.TinyInt);
                return true;

            case "smallint":
                canonical = new CanonicalType(CanonicalTypeKind.SmallInt);
                return true;

            case "int":
                canonical = new CanonicalType(CanonicalTypeKind.Int32);
                return true;

            case "bigint":
                canonical = new CanonicalType(CanonicalTypeKind.Int64);
                return true;

            case "decimal":
            case "numeric":
                return TryParsePrecisionScale(
                    name,
                    arg1,
                    arg2,
                    CanonicalTypeKind.Decimal,
                    out canonical
                );

            case "real":
                canonical = new CanonicalType(CanonicalTypeKind.Float32);
                return true;

            case "float":
                // float(1)〜float(24) は real と同じ単精度（素の float と float(25)〜float(53) は倍精度）
                canonical = new CanonicalType(
                    SqlServerTypeNotation.IsSinglePrecisionFloat(nativeType)
                        ? CanonicalTypeKind.Float32
                        : CanonicalTypeKind.Float64
                );
                return true;

            case "money":
            case "smallmoney":
                canonical = new CanonicalType(CanonicalTypeKind.Money);
                return true;

            case "nvarchar":
                return TryParseLength(name, arg1, CanonicalTypeKind.String, out canonical);

            case "ntext":
                canonical = new CanonicalType(CanonicalTypeKind.String, Length: -1);
                return true;

            case "varchar":
                return TryParseLength(name, arg1, CanonicalTypeKind.AnsiString, out canonical);

            case "text":
                canonical = new CanonicalType(CanonicalTypeKind.AnsiString, Length: -1);
                return true;

            case "nchar":
                return TryParseLength(name, arg1, CanonicalTypeKind.FixedString, out canonical);

            case "char":
                return TryParseLength(name, arg1, CanonicalTypeKind.AnsiFixedString, out canonical);

            case "varbinary":
                return TryParseLength(name, arg1, CanonicalTypeKind.Binary, out canonical);

            case "image":
                canonical = new CanonicalType(CanonicalTypeKind.Binary, Length: -1);
                return true;

            case "binary":
                return TryParseLength(name, arg1, CanonicalTypeKind.FixedBinary, out canonical);

            case "date":
                canonical = new CanonicalType(CanonicalTypeKind.Date);
                return true;

            case "time":
                return TryParsePrecisionOnly(arg1, CanonicalTypeKind.Time, out canonical);

            case "datetime2":
                return TryParsePrecisionOnly(arg1, CanonicalTypeKind.DateTime, out canonical);

            case "datetime":
            case "smalldatetime":
                canonical = new CanonicalType(CanonicalTypeKind.DateTime);
                return true;

            case "datetimeoffset":
                return TryParsePrecisionOnly(arg1, CanonicalTypeKind.DateTimeOffset, out canonical);

            case "uniqueidentifier":
                canonical = new CanonicalType(CanonicalTypeKind.Guid);
                return true;

            case "xml":
                canonical = new CanonicalType(CanonicalTypeKind.Xml);
                return true;

            // rowversion（別名 timestamp）は DB が採番する行バージョン列。他方言には同じ概念が無いが、
            // 「ミラー用のバイナリ列として持ち出せる」ようにするため正規型として解析する（変換先が持てない方言は TryFormat が false）
            case "timestamp":
                canonical = new CanonicalType(CanonicalTypeKind.RowVersion);
                return true;

            default:
                // hierarchyid / geography / geometry / sql_variant / 未知の型は変換不能
                return false;
        }
    }

    /// <inheritdoc />
    public bool IsAutoNumber(string nativeType) => false;

    /// <inheritdoc />
    public bool TryFormat(CanonicalType canonical, out string nativeType)
    {
        nativeType = string.Empty;

        if (canonical is null)
        {
            return false;
        }

        // 長さを要する文字列・バイナリ種別で長さが無い正規型は書き出さない（変換不能一覧に載せる）。
        // SQL Server は長さを省いた varchar / nvarchar / binary / varbinary を CREATE TABLE で
        // 黙って長さ 1 として作るため、true を返すと「1 文字しか入らない列」を無言で生む。
        // 負のスケールと同じ「実行できない／意味の違う DDL を黙って作らない」線引き
        if (CanonicalTypeToken.HasLengthArgument(canonical.Kind) && canonical.Length is null)
        {
            return false;
        }

        // SQL Server の上限を超える長さ・精度は書き出さない（DDL の適用で必ず失敗するため、切替の時点で
        // 変換不能一覧に載せる）。精度の無い Decimal も書き出さない＝素の decimal は decimal(18,0) で、
        // 小数部を黙って丸める列になる（Oracle の NUMBER・PostgreSQL の無制約 numeric から切り替えたとき）
        if (!IsWithinLimits(canonical))
        {
            return false;
        }

        switch (canonical.Kind)
        {
            case CanonicalTypeKind.Boolean:
                nativeType = "bit";
                return true;

            case CanonicalTypeKind.TinyInt:
                nativeType = "tinyint";
                return true;

            case CanonicalTypeKind.SmallInt:
                nativeType = "smallint";
                return true;

            case CanonicalTypeKind.Int32:
                nativeType = "int";
                return true;

            case CanonicalTypeKind.Int64:
                nativeType = "bigint";
                return true;

            case CanonicalTypeKind.Decimal:
                // 負のスケール（PostgreSQL / Oracle の「100 の倍数へ丸める」宣言）は書き出せない。
                // SQL Server は負のスケールを受け付けない（`Msg 1002` = スケールは 0 と精度の間）。
                // ここで true を返すと、対象 DBMS の切替が実行できない DDL を黙って作る
                if (canonical.Scale is < 0)
                {
                    return false;
                }

                nativeType = FormatPrecisionScale("decimal", canonical.Precision, canonical.Scale);
                return true;

            case CanonicalTypeKind.Float32:
                nativeType = "real";
                return true;

            case CanonicalTypeKind.Float64:
                nativeType = "float";
                return true;

            case CanonicalTypeKind.Money:
                nativeType = "money";
                return true;

            case CanonicalTypeKind.String:
                nativeType = FormatLength("nvarchar", canonical.Length);
                return true;

            case CanonicalTypeKind.AnsiString:
                nativeType = FormatLength("varchar", canonical.Length);
                return true;

            case CanonicalTypeKind.FixedString:
                nativeType = FormatLength("nchar", canonical.Length);
                return true;

            case CanonicalTypeKind.AnsiFixedString:
                nativeType = FormatLength("char", canonical.Length);
                return true;

            case CanonicalTypeKind.Binary:
                nativeType = FormatLength("varbinary", canonical.Length);
                return true;

            case CanonicalTypeKind.FixedBinary:
                nativeType = FormatLength("binary", canonical.Length);
                return true;

            case CanonicalTypeKind.Date:
                nativeType = "date";
                return true;

            case CanonicalTypeKind.Time:
                nativeType = FormatPrecisionOnly("time", canonical.Precision);
                return true;

            case CanonicalTypeKind.DateTime:
                nativeType = FormatPrecisionOnly("datetime2", canonical.Precision);
                return true;

            case CanonicalTypeKind.DateTimeOffset:
                nativeType = FormatPrecisionOnly("datetimeoffset", canonical.Precision);
                return true;

            case CanonicalTypeKind.Guid:
                nativeType = "uniqueidentifier";
                return true;

            case CanonicalTypeKind.Xml:
                nativeType = "xml";
                return true;

            case CanonicalTypeKind.Json:
                // SqlServerDataTypes.All に json 型が無いため、代替として nvarchar(max) を出力する
                nativeType = "nvarchar(max)";
                return true;

            case CanonicalTypeKind.RowVersion:
                // timestamp は同義の非推奨別名のため、代表表記 rowversion を出力する
                nativeType = "rowversion";
                return true;

            default:
                return false;
        }
    }

    private static bool TryParseLength(
        string name,
        string? arg1,
        CanonicalTypeKind kind,
        out CanonicalType canonical
    )
    {
        if (arg1 is null)
        {
            canonical = new CanonicalType(kind);
            return true;
        }

        if (string.Equals(arg1, "max", StringComparison.OrdinalIgnoreCase))
        {
            canonical = new CanonicalType(kind, Length: -1);
            return true;
        }

        // 負数・int 範囲外は変換不能として扱う（例外にしない）
        if (!TryParseTypeArg(arg1, out var length))
        {
            canonical = null!;
            return false;
        }

        canonical = new CanonicalType(kind, Length: length);
        return true;
    }

    private static bool TryParsePrecisionScale(
        string name,
        string? arg1,
        string? arg2,
        CanonicalTypeKind kind,
        out CanonicalType canonical
    )
    {
        // 素の decimal / numeric は decimal(18,0)（SQL Server の既定の精度・スケール）。精度なし（＝任意の小数）と読むと、
        // 書き出せない型として C# リバースが偽の警告を出し、他方言への切替も意味の違う型になる
        if (arg1 is null)
        {
            canonical = new CanonicalType(kind, Precision: DefaultDecimalPrecision, Scale: 0);
            return true;
        }

        if (!TryParseTypeArg(arg1, out var precision))
        {
            canonical = null!;
            return false;
        }

        int? scale = null;

        if (arg2 is not null)
        {
            if (!TryParseTypeArg(arg2, out var parsedScale))
            {
                canonical = null!;
                return false;
            }

            scale = parsedScale;
        }

        canonical = new CanonicalType(kind, Precision: precision, Scale: scale);
        return true;
    }

    private static bool TryParsePrecisionOnly(
        string? arg1,
        CanonicalTypeKind kind,
        out CanonicalType canonical
    )
    {
        if (arg1 is null)
        {
            canonical = new CanonicalType(kind);
            return true;
        }

        if (!TryParseTypeArg(arg1, out var precision))
        {
            canonical = null!;
            return false;
        }

        canonical = new CanonicalType(kind, Precision: precision);
        return true;
    }

    /// <summary>型引数の数値を解析する。負数・int 範囲外は失敗（変換不能）として扱う</summary>
    private static bool TryParseTypeArg(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    /// <summary>可変長 Unicode（nvarchar / nchar）の最大長</summary>
    private const int MaxUnicodeLength = 4000;

    /// <summary>非 Unicode・バイナリ（varchar / char / varbinary / binary）の最大長</summary>
    private const int MaxByteLength = 8000;

    /// <summary>decimal の最大精度</summary>
    private const int MaxDecimalPrecision = 38;

    /// <summary>精度を省いた decimal / numeric の既定の精度</summary>
    private const int DefaultDecimalPrecision = 18;

    /// <summary>datetime2 / time / datetimeoffset の小数秒の最大桁数</summary>
    private const int MaxFractionalSecondsPrecision = 7;

    /// <summary>正規型の長さ・精度・スケールが SQL Server で宣言できる範囲に収まるか</summary>
    /// <remarks>
    /// 範囲外は SQL Server が CREATE / ALTER の時点で拒否する値（<c>nvarchar(5000)</c>・<c>decimal(50,2)</c>・
    /// <c>datetime2(9)</c> 等）。固定長の max（-1）も <c>nchar(max)</c> という存在しない表記になるので外す。
    /// </remarks>
    private static bool IsWithinLimits(CanonicalType canonical) =>
        canonical.Kind switch
        {
            CanonicalTypeKind.String => IsLengthWithin(
                canonical.Length,
                MaxUnicodeLength,
                allowMax: true
            ),
            CanonicalTypeKind.FixedString => IsLengthWithin(
                canonical.Length,
                MaxUnicodeLength,
                allowMax: false
            ),
            CanonicalTypeKind.AnsiString or CanonicalTypeKind.Binary => IsLengthWithin(
                canonical.Length,
                MaxByteLength,
                allowMax: true
            ),
            CanonicalTypeKind.AnsiFixedString or CanonicalTypeKind.FixedBinary => IsLengthWithin(
                canonical.Length,
                MaxByteLength,
                allowMax: false
            ),
            CanonicalTypeKind.Decimal => canonical.Precision is >= 1 and <= MaxDecimalPrecision
                && (canonical.Scale is null || canonical.Scale <= canonical.Precision),
            CanonicalTypeKind.Time
            or CanonicalTypeKind.DateTime
            or CanonicalTypeKind.DateTimeOffset => canonical.Precision
                is null
                    or <= MaxFractionalSecondsPrecision,
            _ => true,
        };

    /// <summary>長さが 1 以上・上限以下（<paramref name="allowMax"/> なら max の -1 も可）か</summary>
    private static bool IsLengthWithin(int? length, int max, bool allowMax) =>
        length is null || (allowMax && length == -1) || length is >= 1 && length <= max;

    private static string FormatLength(string name, int? length)
    {
        if (length is null)
        {
            return name;
        }

        return length == -1
            ? $"{name}(max)"
            : string.Create(CultureInfo.InvariantCulture, $"{name}({length})");
    }

    private static string FormatPrecisionScale(string name, int? precision, int? scale)
    {
        if (precision is null)
        {
            return name;
        }

        // 負のスケールは書式のカルチャによって負号が変わる（sv-SE は U+2212）ので、インバリアントで書く
        return scale is null
            ? string.Create(CultureInfo.InvariantCulture, $"{name}({precision})")
            : string.Create(CultureInfo.InvariantCulture, $"{name}({precision},{scale})");
    }

    private static string FormatPrecisionOnly(string name, int? precision) =>
        precision is null
            ? name
            : string.Create(CultureInfo.InvariantCulture, $"{name}({precision})");
}
