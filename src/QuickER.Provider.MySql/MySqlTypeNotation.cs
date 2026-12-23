using System.Globalization;
using System.Text.RegularExpressions;

namespace QuickER.Provider.MySql;

/// <summary>
/// MySQL の型表記を「その表記で宣言した列を取り込むと返る表記」（<c>information_schema.COLUMNS.COLUMN_TYPE</c>）へ寄せる
/// </summary>
/// <remarks>
/// <para>
/// MySQL は別名・省いた引数・整数の表示幅を書き換えて保存するので、図の表記と取り込んだ表記をそのまま比べると、
/// 適用しても消えない <c>MODIFY</c> が差分に出続ける。比較の前に両側をこの関数へ通す（取込もこの関数を通す。
/// <c>COLUMN_TYPE</c> はすでにこの形なので不動点）。
/// </para>
/// <para>
/// 表記を型名・引数・後ろの修飾語（<c>unsigned</c> / <c>zerofill</c> / <c>signed</c>）へ 1 回だけ分けてから（分け方と空白のそろえ方は <see cref="TypeNotationParts"/>）、次の規則を当てる。
/// </para>
/// <list type="bullet">
///   <item>型名の別名は <see cref="TypeNameAliases"/> の名前にする。<c>boolean</c> は <c>tinyint(1)</c></item>
///   <item>整数の表示幅は落とす。残すのは符号つきの <c>tinyint(1)</c> と <c>zerofill</c> の列の幅</item>
///   <item>数値の型の <c>signed</c> は落とし、<c>zerofill</c> は <c>unsigned zerofill</c> にする</item>
///   <item><c>decimal</c> は精度 10・スケール 0 を補う</item>
///   <item><c>float(p)</c> は p が 24 以下なら <c>float</c>、25 〜 53 なら <c>double</c>（引数 2 つはそのまま）</item>
///   <item><c>bit</c> / <c>char</c> / <c>binary</c> は長さ 1 を補い、<c>datetime(0)</c> / <c>time(0)</c> / <c>timestamp(0)</c> と
///   <c>year(4)</c> は引数を落とす</item>
/// </list>
/// <para>
/// 照合は大文字小文字を区別しない。数値の型と、規則で書き換えた表記は小文字で組み直し、ほかの表記は綴りを変えずに空白だけをそろえる
/// （値リストの引用符の中は変えない）。型名・引数・修飾語へ分けられない表記（<c>char(10) binary</c> など）は前後の空白を落とすだけにする。
/// </para>
/// <para>
/// 選択肢・<c>TryFormat</c>・別名の表記が取込と一致することは <c>MySqlTypeNotationIntegrationTests</c> が実 DB で固定する。
/// </para>
/// </remarks>
public static partial class MySqlTypeNotation
{
    /// <summary>精度を省いた decimal の既定の精度</summary>
    private const string DefaultDecimalPrecision = "10";

    /// <summary>型名の別名と、その別名が指す型の名前の対応（小文字・語の間の空白は 1 つ）</summary>
    /// <remarks>型カタログ・型マッパー・正規化は、別名をこの表だけから引く。</remarks>
    public static IReadOnlyDictionary<string, string> TypeNameAliases { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["int1"] = "tinyint",
            ["int2"] = "smallint",
            ["int3"] = "mediumint",
            ["middleint"] = "mediumint",
            ["int4"] = "int",
            ["integer"] = "int",
            ["int8"] = "bigint",
            ["bool"] = "boolean",
            ["numeric"] = "decimal",
            ["dec"] = "decimal",
            ["fixed"] = "decimal",
            ["float4"] = "float",
            ["double precision"] = "double",
            ["float8"] = "double",
            ["real"] = "double",
            ["nchar"] = "char",
            ["national char"] = "char",
            ["national character"] = "char",
            ["character"] = "char",
            ["nvarchar"] = "varchar",
            ["nchar varchar"] = "varchar",
            ["nchar varying"] = "varchar",
            ["national varchar"] = "varchar",
            ["national varcharacter"] = "varchar",
            ["national char varying"] = "varchar",
            ["national character varying"] = "varchar",
            ["varcharacter"] = "varchar",
            ["char varying"] = "varchar",
            ["character varying"] = "varchar",
            ["char byte"] = "binary",
            // long は整数でなく、中くらいの長さの文字列・バイナリ
            ["long"] = "mediumtext",
            ["long varchar"] = "mediumtext",
            ["long varcharacter"] = "mediumtext",
            ["long char varying"] = "mediumtext",
            ["long varbinary"] = "mediumblob",
        };

    /// <summary>型名の別名を解決する（別名でなければそのまま）</summary>
    /// <param name="name">小文字で、語の間の空白が 1 つの型名</param>
    internal static string ResolveAlias(string name) =>
        TypeNameAliases.TryGetValue(name, out var canonical) ? canonical : name;

    /// <summary><c>float(p)</c> の列が倍精度（<c>double</c>）になる精度か（25 〜 53）</summary>
    /// <param name="precision">引数 1 つの <c>float(p)</c> の p</param>
    internal static bool IsDoublePrecisionFloat(int precision) => precision is >= 25 and <= 53;

    /// <summary>型表記を取込が返す表記へ寄せる</summary>
    /// <param name="dataType">図・型の選択肢・<c>TryFormat</c>・取込のいずれかの型表記</param>
    /// <returns>取込が返す表記（当てはまる規則が無ければ前後の空白を除いただけの表記）</returns>
    public static string Normalize(string dataType)
    {
        var text = dataType.Trim();

        if (TypeNotationParts.Split(text) is not { } parts)
        {
            return text;
        }

        // 修飾語は括弧の後ろに付く（括弧が無ければ型名の語の並びの終わりに続く）
        var words = parts.Name.ToLowerInvariant();
        var spelledName = parts.Args is null
            ? TrailingModifiersPattern().Replace(words, string.Empty)
            : words;
        var modifiers = parts.Args is null
            ? words[spelledName.Length..]
            : parts.Tail.ToLowerInvariant();

        if (!ModifiersPattern().IsMatch(modifiers))
        {
            return text;
        }

        var name = ResolveAlias(spelledName);
        var args = parts.Args;

        return name switch
        {
            "tinyint" or "smallint" or "mediumint" or "int" or "bigint" => NormalizeInteger(
                text,
                name,
                args,
                modifiers
            ),
            "decimal" or "float" or "double" => NormalizeFraction(text, name, args, modifiers),
            // 数値でない型は修飾語を持たない（付いていれば型の宣言でないので変えない）
            _ when modifiers.Length > 0 => text,
            "boolean" => args is null ? "tinyint(1)" : text,
            "bit" or "char" or "binary" when args is null => $"{name}(1)",
            "datetime" or "time" or "timestamp" when args == "0" => name,
            "year" when args == "4" => name,
            _ when name != spelledName => TypeNotationParts.Compose(name, args),
            _ => parts.Compose(),
        };
    }

    /// <summary>整数型の表示幅と修飾語を取込の形にする</summary>
    private static string NormalizeInteger(string text, string name, string? args, string modifiers)
    {
        if (args is not null && !SingleNumberPattern().IsMatch(args))
        {
            return text;
        }

        var zerofill = HasZerofill(modifiers);
        var unsigned = zerofill || HasUnsigned(modifiers);
        var keepsWidth = zerofill || (name == "tinyint" && args == "1" && !unsigned);

        return TypeNotationParts.Compose(
            name,
            keepsWidth ? args : null,
            NumericSuffix(unsigned, zerofill)
        );
    }

    /// <summary><c>decimal</c> / <c>float</c> / <c>double</c> の引数と修飾語を取込の形にする</summary>
    private static string NormalizeFraction(
        string text,
        string name,
        string? args,
        string modifiers
    )
    {
        var zerofill = HasZerofill(modifiers);
        var suffix = NumericSuffix(zerofill || HasUnsigned(modifiers), zerofill);

        if (args is null)
        {
            var defaults = name == "decimal" ? $"{DefaultDecimalPrecision},0" : null;

            return TypeNotationParts.Compose(name, defaults, suffix);
        }

        var numbers = NumberPairPattern().Match(args);

        if (!numbers.Success)
        {
            return text;
        }

        var precision = numbers.Groups["p"].Value;

        if (numbers.Groups["s"].Success)
        {
            return TypeNotationParts.Compose(
                name,
                $"{precision},{numbers.Groups["s"].Value}",
                suffix
            );
        }

        // 引数 1 つを取るのは decimal と float だけ（double(p) は宣言できない）
        return name switch
        {
            "decimal" => TypeNotationParts.Compose(name, $"{precision},0", suffix),
            "float" => FromFloatPrecision(
                text,
                int.Parse(precision, CultureInfo.InvariantCulture),
                suffix
            ),
            _ => text,
        };
    }

    /// <summary><c>float(p)</c> を、精度で決まる <c>float</c> か <c>double</c> にする（53 を超える精度は宣言できないので変えない）</summary>
    private static string FromFloatPrecision(string text, int precision, string suffix)
    {
        if (precision <= 24)
        {
            return TypeNotationParts.Compose("float", null, suffix);
        }

        return IsDoublePrecisionFloat(precision)
            ? TypeNotationParts.Compose("double", null, suffix)
            : text;
    }

    /// <summary>修飾語に <c>zerofill</c> があるか</summary>
    private static bool HasZerofill(string modifiers) =>
        modifiers.Contains("zerofill", StringComparison.Ordinal);

    /// <summary>修飾語に <c>unsigned</c> があるか（<c>signed</c> は数えない）</summary>
    private static bool HasUnsigned(string modifiers) =>
        modifiers.Contains("unsigned", StringComparison.Ordinal);

    /// <summary>数値の型の後ろに付く修飾語（取込の並び）</summary>
    private static string NumericSuffix(bool unsigned, bool zerofill) =>
        (unsigned, zerofill) switch
        {
            (_, true) => "unsigned zerofill",
            (true, false) => "unsigned",
            _ => string.Empty,
        };

    // 型名の語の並びの終わりに続く修飾語（1 語目は型名）
    [GeneratedRegex(@"(?: (?:unsigned|zerofill|signed))+$", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingModifiersPattern();

    // 修飾語だけの並び（空を含む）
    [GeneratedRegex(@"^ ?(?:(?:unsigned|zerofill|signed)(?: |$))*$", RegexOptions.CultureInvariant)]
    private static partial Regex ModifiersPattern();

    // 整数型の表示幅
    [GeneratedRegex(@"^[0-9]{1,9}$", RegexOptions.CultureInvariant)]
    private static partial Regex SingleNumberPattern();

    // 小数の型の引数（精度だけ、または精度とスケール）
    [GeneratedRegex(
        @"^(?<p>[0-9]{1,9})(?:\s*,\s*(?<s>[0-9]{1,9}))?$",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex NumberPairPattern();
}
