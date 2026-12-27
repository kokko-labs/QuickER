using System.Globalization;
using System.Text.RegularExpressions;

namespace QuickER.Provider.SqlServer;

/// <summary>
/// SQL Server の型表記を「その表記で宣言した列を取り込むと返る表記」へ寄せる
/// </summary>
/// <remarks>
/// <para>
/// SQL Server は宣言の綴りをそのまま保存しない。カタログから読めるのは型名と長さ・精度・スケールの数値だけで、
/// 取込（<see cref="SqlServerSchemaImporter.FormatDataType"/>）はそこから表記を組み立て直す。そのため
/// 同じ型を表す別の綴り（<c>numeric(18,0)</c> と <c>numeric(18)</c>、<c>integer</c> と <c>int</c>）を
/// 図に書くと、取り込んだ表記と食い違い、適用しても消えない <c>ALTER COLUMN</c> が差分に出続ける。
/// </para>
/// <para>
/// 表記を型名・引数・括弧の後ろの語へ 1 回だけ分けてから（分け方と空白のそろえ方は <see cref="TypeNotationParts"/>）、次の規則を当てる。
/// いずれも既定値の省略・補いと、DB が覚えていない別名の置き換えで、意味は変わらない。
/// </para>
/// <list type="bullet">
///   <item>型名の別名は <see cref="TypeNameAliases"/> の名前にする。<c>numeric</c> は <c>decimal</c> と別の型名としてカタログに
///   残るので、別名に数えない</item>
///   <item><c>sysname</c> は長さ 128 の <c>nvarchar</c>（<see cref="ResolveSpelling"/>）</item>
///   <item>長さの無い <c>char</c> / <c>nchar</c> / <c>varchar</c> / <c>nvarchar</c> / <c>binary</c> / <c>varbinary</c> は長さ 1 を補う</item>
///   <item><c>datetime2(7)</c> / <c>time(7)</c> / <c>datetimeoffset(7)</c> → 括弧なし（7 が既定の精度）</item>
///   <item>素の <c>decimal</c> / <c>numeric</c> → <c>(18)</c>（既定の精度 18・スケール 0）</item>
///   <item><c>decimal(p,0)</c> / <c>numeric(p,0)</c> → <c>(p)</c>（スケール 0 は既定）</item>
///   <item><c>float(1)</c>〜<c>float(24)</c> → <c>real</c>、<c>float(25)</c>〜<c>float(53)</c> → <c>float</c>
///   （SQL Server は float(n) の n を覚えず、24 以下を単精度の real、それより大きいものを倍精度の float として持つ）</item>
/// </list>
/// <para>
/// 照合は大文字小文字を区別しない。規則で書き換えた表記は小文字で返し、ほかの表記は綴りを変えずに空白だけをそろえる。型名・引数・
/// 後ろの語へ分けられない表記（角括弧の区切り識別子など）は前後の空白を落とすだけにする。
/// </para>
/// <para>
/// 取込もこの関数を通す（<see cref="SqlServerSchemaImporter.FormatDataType"/>）ので、取込の出力は不動点になる。
/// 差分の型比較は <see cref="SyncDialectCapabilities.NormalizeTypeNotation"/> 経由で両側をここへ通す。
/// 選択肢・<c>TryFormat</c> の全表記・別名の表の全部が取込と一致することは <c>SqlServerTypeNotationIntegrationTests</c> が
/// 実 DB で固定する。
/// </para>
/// </remarks>
public static partial class SqlServerTypeNotation
{
    /// <summary>SQL Server が小数秒に付ける既定の精度</summary>
    private const int DefaultFractionalSecondsPrecision = 7;

    /// <summary>精度を省いた decimal / numeric の既定の精度</summary>
    private const int DefaultDecimalPrecision = 18;

    /// <summary>型名の別名と、その別名が指す型の名前の対応（語の間の空白は 1 つ。照合は大文字小文字を区別しない）</summary>
    /// <remarks>
    /// 型カタログ・型マッパー・正規化・同期スクリプトの照合順序の判定は、別名をこの表だけから引く。長さを伴う <c>sysname</c> は
    /// 型名の置き換えだけでは表せないので、<see cref="ResolveSpelling"/> が先に解く。
    /// </remarks>
    public static IReadOnlyDictionary<string, string> TypeNameAliases { get; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["integer"] = "int",
            ["dec"] = "decimal",
            ["double precision"] = "float",
            ["character"] = "char",
            ["character varying"] = "varchar",
            ["char varying"] = "varchar",
            ["national character"] = "nchar",
            ["national char"] = "nchar",
            ["national character varying"] = "nvarchar",
            ["national char varying"] = "nvarchar",
            ["national text"] = "ntext",
            ["binary varying"] = "varbinary",
            // カタログは同義の旧名を返す
            ["rowversion"] = "timestamp",
        };

    /// <summary>長さを伴う別名を、その型の綴りへ書き換える（<c>sysname</c> → <c>nvarchar(128)</c>。当てはまらなければそのまま）</summary>
    /// <remarks>
    /// 正規化・型カタログ・型マッパー・同期スクリプトの照合順序の判定は、型名を読む前にここを通す。長さを落とすと、長さを省いた
    /// <c>nvarchar</c>（長さ 1）と読む。
    /// </remarks>
    /// <param name="dataType">型表記</param>
    internal static string ResolveSpelling(string dataType) =>
        dataType.Trim().Equals("sysname", StringComparison.OrdinalIgnoreCase)
            ? "nvarchar(128)"
            : dataType;

    /// <summary>型名の別名を解決する（空白と大文字小文字をそろえてから引く。別名でなければそろえた名前のまま）</summary>
    /// <param name="name">括弧より前の型名</param>
    internal static string ResolveAlias(string name)
    {
        var spelled = TypeNotationParts.NormalizeSpacing(name).ToLowerInvariant();

        return TypeNameAliases.TryGetValue(spelled, out var canonical) ? canonical : spelled;
    }

    /// <summary>型表記を取込が返す表記へ寄せる</summary>
    /// <param name="dataType">図・型の選択肢・<c>TryFormat</c>・取込のいずれかの型表記</param>
    /// <returns>取込が返す表記（当てはまる規則が無ければ空白だけをそろえた表記）</returns>
    public static string Normalize(string dataType)
    {
        if (TypeNotationParts.Split(ResolveSpelling(dataType)) is not { } parts)
        {
            return dataType.Trim();
        }

        var args = parts.Args;
        var name = ResolveAlias(parts.Name);

        // 別名でない型名は、大文字小文字を元の綴りのまま残す
        var respaced = TypeNotationParts.Compose(
            TypeNameAliases.ContainsKey(parts.Name) ? name : parts.Name,
            args,
            parts.Tail
        );

        // 括弧の後ろに語のある表記（COLLATE など）は型だけの表記でないので、引数の規則を当てない
        if (parts.Tail.Length > 0)
        {
            return respaced;
        }

        if (args is null)
        {
            return name switch
            {
                "char" or "nchar" or "varchar" or "nvarchar" or "binary" or "varbinary" =>
                    $"{name}(1)",
                "decimal" or "numeric" => WithPrecision(DefaultDecimalPrecision),
                _ => respaced,
            };
        }

        return (name, ParseNumbers(args)) switch
        {
            ("decimal" or "numeric", [var precision]) => WithPrecision(precision),
            ("decimal" or "numeric", [var precision, 0]) => WithPrecision(precision),
            ("decimal" or "numeric", [var precision, var scale]) => string.Create(
                CultureInfo.InvariantCulture,
                $"{name}({precision},{scale})"
            ),
            ("datetime2" or "time" or "datetimeoffset", [DefaultFractionalSecondsPrecision]) =>
                name,
            ("datetime2" or "time" or "datetimeoffset", [var precision]) => WithPrecision(
                precision
            ),
            // 単精度の境界の判定は型マッパー・型カタログと同じ 1 か所（IsSinglePrecisionFloat）に置く
            ("float", [>= 1 and <= MaxFloatMantissaBits]) => IsSinglePrecisionFloat(dataType)
                ? "real"
                : name,
            _ => respaced,
        };

        string WithPrecision(int precision) =>
            string.Create(CultureInfo.InvariantCulture, $"{name}({precision})");
    }

    /// <summary>空白をそろえた引数を整数の並びとして読む（整数でない引数があれば null）</summary>
    private static int[]? ParseNumbers(string args)
    {
        var values = args.Split(',');
        var numbers = new int[values.Length];

        for (var i = 0; i < values.Length; i++)
        {
            if (
                !int.TryParse(
                    values[i],
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out numbers[i]
                )
            )
            {
                return null;
            }
        }

        return numbers;
    }

    /// <summary>float(n) の n のうち、SQL Server が単精度（real・4 バイト）として持つ上限</summary>
    private const int MaxSinglePrecisionMantissaBits = 24;

    /// <summary>float(n) の n の上限（倍精度・8 バイト）</summary>
    private const int MaxFloatMantissaBits = 53;

    /// <summary>
    /// 表記が単精度の float（<c>float(1)</c>〜<c>float(24)</c>＝SQL Server では real と同じ型）かどうか
    /// </summary>
    /// <remarks>
    /// 型マッパー（C# 型）と型カタログ（正規型）が、この表記を real と同じに扱うために使う。
    /// 素の <c>float</c> は <c>float(53)</c> と同じ倍精度。
    /// </remarks>
    internal static bool IsSinglePrecisionFloat(string dataType) =>
        TryGetFloatMantissaBits(dataType) is >= 1 and <= MaxSinglePrecisionMantissaBits;

    /// <summary><c>float(n)</c> の n を取り出す（float(n) の形でなければ null）</summary>
    private static int? TryGetFloatMantissaBits(string dataType)
    {
        var match = FloatPattern().Match(dataType.Trim());
        return match.Success
            ? int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture)
            : null;
    }

    // float(n)（括弧内の空白と大文字小文字を許す。桁数を 9 までに絞って int へ必ず収める）
    [GeneratedRegex(
        @"^float\s*\(\s*(?<n>[0-9]{1,9})\s*\)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex FloatPattern();
}
