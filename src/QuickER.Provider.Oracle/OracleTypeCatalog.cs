using System.Globalization;
using System.Text.RegularExpressions;
using QuickER.Provider;

namespace QuickER.Provider.Oracle;

/// <summary>
/// Oracle 向けの <see cref="ITypeCatalog"/> 実装。
/// ネイティブ型文字列（<c>NUMBER(10)</c> / <c>TIMESTAMP(6) WITH TIME ZONE</c> 等）と正規型 <see cref="CanonicalType"/> を相互変換する
/// </summary>
/// <remarks>
/// <para>
/// Oracle は複数語からなる型名（<c>TIMESTAMP WITH TIME ZONE</c> / <c>BINARY_DOUBLE</c> 等）を持つため、
/// 型名の解析では空白を含む名称を正規化してから判定する。
/// </para>
/// <para>
/// <c>NUMBER</c> は精度・スケールで正規型を振り分けるのが特徴的である。
/// <c>NUMBER(1)</c>=Boolean / <c>NUMBER(3)</c>=TinyInt / <c>NUMBER(5)</c>=SmallInt / <c>NUMBER(10)</c>=Int32 /
/// <c>NUMBER(19)</c>=Int64 を整数型として扱い、スケール付き（s&gt;0）や上記以外の精度は <c>Decimal(p,s)</c> として扱う。
/// </para>
/// <para>
/// いくつかの変換は非対称である。
/// <c>DATE</c> は取込では時刻を含むため <see cref="CanonicalTypeKind.DateTime"/> へ寄せるが、
/// 正規型 <see cref="CanonicalTypeKind.Date"/> は <c>DATE</c> へ書き戻す。
/// <see cref="CanonicalTypeKind.Guid"/> は <c>RAW(16)</c> として書き出すのみで、解釈から Guid は生まれない（format-only）。
/// <see cref="CanonicalTypeKind.Time"/> は Oracle に TIME 型が無いため <see cref="TryFormat"/> できず、
/// 方言切替時は変換不能一覧に載る。
/// <c>XMLTYPE</c> は <see cref="CanonicalTypeKind.Xml"/> と相互変換するが、
/// <see cref="CanonicalTypeKind.Json"/> は 19c に JSON 型が無いため <c>CLOB</c> として書き出すのみ（format-only）。
/// </para>
/// <para>
/// <c>LONG</c> / <c>LONG RAW</c> / <c>ROWID</c> / <c>UROWID</c> / <c>BFILE</c> / <c>INTERVAL</c> 系 /
/// <c>SDO_GEOMETRY</c>・未知の型は正規型に対応する概念が無いため変換不能として扱う（<see cref="TryParse"/> が <c>false</c> を返す）。
/// </para>
/// </remarks>
public sealed partial class OracleTypeCatalog : ITypeCatalog
{
    /// <inheritdoc />
    public IReadOnlyList<string> DataTypes => OracleDataTypes.All;

    /// <inheritdoc />
    public string DefaultDataType => "NUMBER(10)";

    // 型名は英字・アンダースコアと空白を許容する（"TIMESTAMP WITH TIME ZONE" 等の複数語型名に対応）。
    // 括弧内には長さ / 精度 / スケールを取る。TIMESTAMP は "TIMESTAMP(6) WITH TIME ZONE" のように
    // 括弧が名称の途中に入るため、suffix（括弧後の語）は括弧グループの内側にのみ現れるよう定義する。
    // こうすることで、括弧が無い単語型（"BINARY_FLOAT" 等）は name が全体を取り込む。
    // 長さの後ろの単位語（VARCHAR2(50 CHAR) の BYTE / CHAR）も受理する。正規型は長さの単位を持たないため
    // 解釈では捨てるが、受理しないと TryParse ごと失敗して型トークンが列から丸ごと消える
    // （単位まで含めた元の表記は CanonicalTypeTokenAttacher の verbatim 併記が保つ）。
    [GeneratedRegex(
        @"^\s*(?<name>[a-zA-Z_][a-zA-Z0-9_ ]*?)\s*(\(\s*(?<arg1>-?[0-9]+|\*)\s*(?<unit>byte|char)?\s*(,\s*(?<arg2>-?[0-9]+)\s*)?\)\s*(?<suffix>[a-zA-Z][a-zA-Z0-9_ ]*?)?)?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex TypePattern();

    // 複数連続する空白を 1 個へ畳み込むための正規表現
    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();

    /// <inheritdoc />
    public bool TryParse(string nativeType, out CanonicalType canonical)
    {
        canonical = null!;

        if (string.IsNullOrWhiteSpace(nativeType))
        {
            return false;
        }

        // 別名（INTEGER・VARCHAR など）は、取り込むと返る型の名前へ解いてから読む
        var match = TypePattern().Match(OracleTypeNotation.ResolveAlias(nativeType));

        if (!match.Success)
        {
            return false;
        }

        // 複数語型名（"TIMESTAMP WITH TIME ZONE" 等）は括弧の前後を連結し、空白を 1 個へ畳み込み小文字化する
        var namePart = match.Groups["name"].Value.Trim();
        var suffixPart = match.Groups["suffix"].Success ? match.Groups["suffix"].Value.Trim() : "";
        var rawName = WhitespacePattern()
            .Replace((namePart + " " + suffixPart).Trim(), " ")
            .ToLowerInvariant();
        string? arg1 = match.Groups["arg1"].Success ? match.Groups["arg1"].Value : null;
        string? arg2 = match.Groups["arg2"].Success ? match.Groups["arg2"].Value : null;

        switch (rawName)
        {
            case "number":
                return TryParseNumber(arg1, arg2, out canonical);

            case "binary_float":
                canonical = new CanonicalType(CanonicalTypeKind.Float32);
                return true;

            case "binary_double":
                canonical = new CanonicalType(CanonicalTypeKind.Float64);
                return true;

            // FLOAT(b) は 2 進精度指定だが、正規型では Float64 として解釈する（解釈のみ）
            case "float":
                canonical = new CanonicalType(CanonicalTypeKind.Float64);
                return true;

            case "nvarchar2":
                return TryParseLength(arg1, CanonicalTypeKind.String, out canonical);

            case "nclob":
                canonical = new CanonicalType(CanonicalTypeKind.String, Length: -1);
                return true;

            case "varchar2":
                return TryParseLength(arg1, CanonicalTypeKind.AnsiString, out canonical);

            // LONG は非推奨の可変長文字列（2GB まで）で、CLOB と同じ無制限の文字列として読む
            case "clob":
            case "long":
                canonical = new CanonicalType(CanonicalTypeKind.AnsiString, Length: -1);
                return true;

            case "nchar":
                return TryParseLength(arg1, CanonicalTypeKind.FixedString, out canonical);

            case "char":
                return TryParseLength(arg1, CanonicalTypeKind.AnsiFixedString, out canonical);

            case "raw":
                return TryParseLength(arg1, CanonicalTypeKind.Binary, out canonical);

            // LONG RAW は非推奨の可変長バイナリ（2GB まで）で、BLOB と同じ無制限のバイナリとして読む
            case "blob":
            case "long raw":
                canonical = new CanonicalType(CanonicalTypeKind.Binary, Length: -1);
                return true;

            // Oracle の DATE は時刻を含むため、取込では DateTime として解釈する（TryFormat は Date→DATE と非対称）
            case "date":
                canonical = new CanonicalType(CanonicalTypeKind.DateTime);
                return true;

            case "timestamp":
                return TryParsePrecisionOnly(arg1, CanonicalTypeKind.DateTime, out canonical);

            case "timestamp with time zone":
                return TryParsePrecisionOnly(arg1, CanonicalTypeKind.DateTimeOffset, out canonical);

            // WITH LOCAL TIME ZONE も DateTimeOffset として解釈する（解釈のみ・TryFormat では扱わない）
            case "timestamp with local time zone":
                return TryParsePrecisionOnly(arg1, CanonicalTypeKind.DateTimeOffset, out canonical);

            case "xmltype":
                canonical = new CanonicalType(CanonicalTypeKind.Xml);
                return true;

            default:
                // LONG / LONG RAW / ROWID / UROWID / BFILE / INTERVAL 系 / SDO_GEOMETRY / 未知の型は変換不能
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
        // Oracle は長さを省いた VARCHAR2 / NVARCHAR2 / RAW を構文エラーとして拒否し（`ORA-00906` 系）、
        // CHAR / NCHAR は黙って長さ 1 として作る。
        // 負のスケールと同じ「実行できない／意味の違う DDL を黙って作らない」線引き
        if (CanonicalTypeToken.HasLengthArgument(canonical.Kind) && canonical.Length is null)
        {
            return false;
        }

        // Oracle の上限を超える長さ・精度は書き出さない（DDL の適用で必ず失敗するため、切替の時点で変換不能一覧に載せる）。
        // 文字列・RAW の上限は MAX_STRING_SIZE = STANDARD（既定）の値。QuickER は接続先の設定を知らないので、
        // EXTENDED の DB でも同じ上限で判定する（安全側）
        if (!IsWithinLimits(canonical))
        {
            return false;
        }

        switch (canonical.Kind)
        {
            case CanonicalTypeKind.Boolean:
                nativeType = "NUMBER(1)";
                return true;

            case CanonicalTypeKind.TinyInt:
                nativeType = "NUMBER(3)";
                return true;

            case CanonicalTypeKind.SmallInt:
                nativeType = "NUMBER(5)";
                return true;

            case CanonicalTypeKind.Int32:
                nativeType = "NUMBER(10)";
                return true;

            case CanonicalTypeKind.Int64:
                nativeType = "NUMBER(19)";
                return true;

            case CanonicalTypeKind.Decimal:
                nativeType = FormatNumber(canonical.Precision, canonical.Scale);
                return true;

            case CanonicalTypeKind.Float32:
                nativeType = "BINARY_FLOAT";
                return true;

            case CanonicalTypeKind.Float64:
                nativeType = "BINARY_DOUBLE";
                return true;

            // 通貨は NUMBER(19,4) で受ける
            case CanonicalTypeKind.Money:
                nativeType = "NUMBER(19,4)";
                return true;

            // Unicode 可変長は NVARCHAR2。max（-1）は NCLOB
            case CanonicalTypeKind.String:
                nativeType = FormatVarcharOrLob(canonical.Length, "NVARCHAR2", "NCLOB");
                return true;

            // 非 Unicode 可変長は VARCHAR2。max（-1）は CLOB
            case CanonicalTypeKind.AnsiString:
                nativeType = FormatVarcharOrLob(canonical.Length, "VARCHAR2", "CLOB");
                return true;

            // Unicode 固定長は NCHAR
            case CanonicalTypeKind.FixedString:
                nativeType = FormatFixedChar(canonical.Length, "NCHAR");
                return true;

            // 非 Unicode 固定長は CHAR
            case CanonicalTypeKind.AnsiFixedString:
                nativeType = FormatFixedChar(canonical.Length, "CHAR");
                return true;

            // 可変長・固定長バイナリはともに RAW(n)。max（-1）は BLOB
            case CanonicalTypeKind.Binary:
            case CanonicalTypeKind.FixedBinary:
                nativeType = FormatRawOrBlob(canonical.Length);
                return true;

            case CanonicalTypeKind.Date:
                nativeType = "DATE";
                return true;

            // Oracle に TIME 型は無いため書き出せない（方言切替時は変換不能一覧に載る）
            case CanonicalTypeKind.Time:
                return false;

            case CanonicalTypeKind.DateTime:
                nativeType = FormatTimestamp(canonical.Precision, withTimeZone: false);
                return true;

            case CanonicalTypeKind.DateTimeOffset:
                nativeType = FormatTimestamp(canonical.Precision, withTimeZone: true);
                return true;

            // 解釈で Guid は生まれないが、書き出しは RAW(16) として表現する（format-only）
            case CanonicalTypeKind.Guid:
                nativeType = "RAW(16)";
                return true;

            case CanonicalTypeKind.Xml:
                nativeType = "XMLTYPE";
                return true;

            // 19c に JSON 型が無いため CLOB で表現する（format-only）
            case CanonicalTypeKind.Json:
                nativeType = "CLOB";
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// <c>NUMBER</c> の精度・スケールから正規型を振り分ける。
    /// スケール未指定（=0 扱い）の代表的な精度は整数型へ、それ以外は <see cref="CanonicalTypeKind.Decimal"/> へ寄せる
    /// </summary>
    private static bool TryParseNumber(string? arg1, string? arg2, out CanonicalType canonical)
    {
        // NUMBER（無引数）は精度・スケール不定の Decimal
        if (arg1 is null)
        {
            canonical = new CanonicalType(CanonicalTypeKind.Decimal);
            return true;
        }

        // NUMBER(*,s) は「精度は最大」の宣言。正規型に「最大精度」を表す値が無いため精度未指定として読む
        // （書き戻すと NUMBER になり元の表記と一致しないので、元の表記は verbatim 併記が保つ）
        int? precision = null;

        if (!string.Equals(arg1, "*", StringComparison.Ordinal))
        {
            if (!TryParseTypeArg(arg1, out var parsedPrecision))
            {
                canonical = null!;
                return false;
            }

            precision = parsedPrecision;
        }

        int? scale = null;

        if (arg2 is not null)
        {
            if (!TryParseScaleArg(arg2, out var parsedScale))
            {
                canonical = null!;
                return false;
            }

            scale = parsedScale;
        }

        // NUMBER(*) は精度もスケールも持たない＝素の NUMBER と同じ浮動（実 Oracle で 1.5 を保持する）。
        // 下の整数型への振り分けへ落とすと Decimal(null,0)＝整数として読んでしまう
        if (precision is null && scale is null)
        {
            canonical = new CanonicalType(CanonicalTypeKind.Decimal);
            return true;
        }

        // スケールが指定され 0 以外なら固定小数点（Decimal(p,s)）として扱う。
        // 負のスケールも「精度による整数型振り分け」ではなく Decimal(p,s) 側＝宣言どおりに保つ
        // （NUMBER(10,-2) を NUMBER(10) と読むと Int32 に化けて丸め単位が黙って消える）
        if (scale is not null and not 0)
        {
            canonical = new CanonicalType(
                CanonicalTypeKind.Decimal,
                Precision: precision,
                Scale: scale
            );
            return true;
        }

        // スケール未指定または 0 の場合、代表的な精度は整数型へ振り分ける
        canonical = precision switch
        {
            1 => new CanonicalType(CanonicalTypeKind.Boolean),
            3 => new CanonicalType(CanonicalTypeKind.TinyInt),
            5 => new CanonicalType(CanonicalTypeKind.SmallInt),
            10 => new CanonicalType(CanonicalTypeKind.Int32),
            19 => new CanonicalType(CanonicalTypeKind.Int64),
            // 上記以外の精度は Decimal(p,0) として扱う
            _ => new CanonicalType(CanonicalTypeKind.Decimal, Precision: precision, Scale: 0),
        };
        return true;
    }

    private static bool TryParseLength(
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

        // 負数・int 範囲外は変換不能として扱う（例外にしない）
        if (!TryParseTypeArg(arg1, out var length))
        {
            canonical = null!;
            return false;
        }

        canonical = new CanonicalType(kind, Length: length);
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
    /// <remarks>
    /// 長さ・精度に負数はあり得ないため符号を通さない（<c>VARCHAR2(-5)</c> / <c>NUMBER(-5)</c> は変換不能）。
    /// 符号を許すのはスケール引数だけ＝<see cref="TryParseScaleArg"/>。
    /// </remarks>
    private static bool TryParseTypeArg(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    /// <summary>スケール引数の数値を解析する。ここだけ負数を許す</summary>
    /// <remarks>
    /// Oracle の <c>NUMBER(p,s)</c> はスケールに負数を取れる（<c>NUMBER(10,-2)</c> = 100 の倍数へ丸める）。
    /// 符号を弾くと実在の列が変換不能になり、生成 Entity から型トークンが丸ごと消える。
    /// この許可は「スケールを読む 3 箇所」（当クラス / <c>PostgreSqlTypeCatalog</c> /
    /// <c>CanonicalTypeToken</c>）で揃っている必要がある＝片肺だと
    /// 「取込は通るがトークンの読み戻しで落ちる」形で静かに壊れる。
    /// </remarks>
    private static bool TryParseScaleArg(string text, out int value) =>
        int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);

    /// <summary>可変長 Unicode（NVARCHAR2）の最大長（MAX_STRING_SIZE = STANDARD・AL16UTF16 で 4000 バイト＝2000 文字）</summary>
    private const int MaxNVarchar2Length = 2000;

    /// <summary>可変長非 Unicode（VARCHAR2）の最大長（MAX_STRING_SIZE = STANDARD で 4000 バイト）</summary>
    private const int MaxVarchar2Length = 4000;

    /// <summary>固定長 Unicode（NCHAR）の最大長（2000 バイト＝1000 文字）</summary>
    private const int MaxNCharLength = 1000;

    /// <summary>固定長非 Unicode（CHAR）・RAW の最大長（2000 バイト）</summary>
    private const int MaxCharOrRawLength = 2000;

    /// <summary>NUMBER の最大精度</summary>
    private const int MaxNumberPrecision = 38;

    /// <summary>NUMBER のスケールの範囲（負は丸めの位）</summary>
    private const int MinNumberScale = -84;

    /// <summary>NUMBER のスケールの上限</summary>
    private const int MaxNumberScale = 127;

    /// <summary>TIMESTAMP の小数秒の最大桁数</summary>
    private const int MaxTimestampPrecision = 9;

    /// <summary>型の表記の長さ・精度・スケールが、Oracle で宣言できる範囲を超えるか（解析できない表記は false）</summary>
    /// <param name="nativeType">型の表記</param>
    internal static bool ExceedsLimits(string nativeType) =>
        new OracleTypeCatalog().TryParse(nativeType, out var canonical)
        && !IsWithinLimits(canonical);

    /// <summary>正規型の長さ・精度・スケールが Oracle で宣言できる範囲に収まるか</summary>
    /// <remarks>
    /// 範囲外は Oracle が CREATE / ALTER の時点で拒否する値（SQL Server でよく使う <c>nvarchar(4000)</c> が
    /// <c>NVARCHAR2(4000)</c> になると ORA-00910）。max（-1）は LOB へ写すので範囲の判定から外す。
    /// </remarks>
    private static bool IsWithinLimits(CanonicalType canonical) =>
        canonical.Kind switch
        {
            CanonicalTypeKind.String => IsLengthWithin(canonical.Length, MaxNVarchar2Length),
            CanonicalTypeKind.AnsiString => IsLengthWithin(canonical.Length, MaxVarchar2Length),
            CanonicalTypeKind.FixedString => IsFixedLengthWithin(canonical.Length, MaxNCharLength),
            CanonicalTypeKind.AnsiFixedString => IsFixedLengthWithin(
                canonical.Length,
                MaxCharOrRawLength
            ),
            CanonicalTypeKind.Binary or CanonicalTypeKind.FixedBinary => IsLengthWithin(
                canonical.Length,
                MaxCharOrRawLength
            ),
            CanonicalTypeKind.Decimal => canonical.Precision
                is null
                    or (>= 1 and <= MaxNumberPrecision)
                && canonical.Scale is null or (>= MinNumberScale and <= MaxNumberScale),
            CanonicalTypeKind.DateTime or CanonicalTypeKind.DateTimeOffset => canonical.Precision
                is null
                    or (>= 0 and <= MaxTimestampPrecision),
            _ => true,
        };

    /// <summary>長さが 1 以上・上限以下（max の -1 も可）か</summary>
    private static bool IsLengthWithin(int? length, int max) =>
        length is null or -1 || length is >= 1 && length <= max;

    /// <summary>固定長の長さが 1 以上・上限以下か（max の -1 は不可）</summary>
    /// <remarks>
    /// 固定長の max は Oracle に対応する型が無い（素の <c>NCHAR</c> / <c>CHAR</c> は 1 文字の列になる）ため、
    /// 書き出さずに変換不能一覧へ載せる。正規型にこの形が現れるのは、SQL Server として不正な <c>nchar(max)</c> を
    /// 解析したときだけ。
    /// </remarks>
    private static bool IsFixedLengthWithin(int? length, int max) =>
        length is >= 1 && length <= max;

    /// <summary>Decimal を <c>NUMBER</c> / <c>NUMBER(p)</c> / <c>NUMBER(p,s)</c> / <c>NUMBER(*,s)</c> へ整形する</summary>
    /// <remarks>
    /// 精度なし・スケールありは <c>NUMBER(*,s)</c>（精度は上限なし・スケールは s）。素の <c>NUMBER</c> に落とすと
    /// スケールの宣言（s 桁への丸め）が消える。
    /// </remarks>
    private static string FormatNumber(int? precision, int? scale)
    {
        if (precision is null)
        {
            // 負のスケールは書式のカルチャによって負号が変わる（sv-SE は U+2212）ので、インバリアントで書く
            return scale is null
                ? "NUMBER"
                : string.Create(CultureInfo.InvariantCulture, $"NUMBER(*,{scale})");
        }

        return scale is null
            ? string.Create(CultureInfo.InvariantCulture, $"NUMBER({precision})")
            : string.Create(CultureInfo.InvariantCulture, $"NUMBER({precision},{scale})");
    }

    /// <summary>可変長文字列を <c>型(n)</c> または LOB（max）へ整形する</summary>
    private static string FormatVarcharOrLob(int? length, string varName, string lobName)
    {
        if (length is null)
        {
            return varName;
        }

        return length == -1
            ? lobName
            : string.Create(CultureInfo.InvariantCulture, $"{varName}({length})");
    }

    /// <summary>固定長文字列を <c>型(n)</c> へ整形する（長さ未指定は型名のみ）</summary>
    private static string FormatFixedChar(int? length, string name)
    {
        if (length is null)
        {
            return name;
        }

        // 固定長の max（-1）は IsWithinLimits が先に断るのでここへは来ない
        return string.Create(CultureInfo.InvariantCulture, $"{name}({length})");
    }

    /// <summary>バイナリを <c>RAW(n)</c> または <c>BLOB</c>（max）へ整形する</summary>
    private static string FormatRawOrBlob(int? length)
    {
        if (length is null)
        {
            return "RAW";
        }

        return length == -1
            ? "BLOB"
            : string.Create(CultureInfo.InvariantCulture, $"RAW({length})");
    }

    /// <summary><c>TIMESTAMP</c> / <c>TIMESTAMP(p)</c>（＋ WITH TIME ZONE）へ整形する</summary>
    private static string FormatTimestamp(int? precision, bool withTimeZone)
    {
        var head = precision is null
            ? "TIMESTAMP"
            : string.Create(CultureInfo.InvariantCulture, $"TIMESTAMP({precision})");
        return withTimeZone ? head + " WITH TIME ZONE" : head;
    }
}
