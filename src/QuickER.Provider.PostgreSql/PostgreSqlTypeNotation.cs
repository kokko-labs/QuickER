using System.Globalization;
using System.Text.RegularExpressions;

namespace QuickER.Provider.PostgreSql;

/// <summary>
/// PostgreSQL の型表記を、QuickER の短縮語彙で「その表記で宣言した列を取り込むと返る表記」へ寄せる
/// </summary>
/// <remarks>
/// <para>
/// 取込は <c>format_type()</c> の正準表記を情報源にし、表記としてはこの関数で短縮語彙へ寄せる
/// （<see cref="PostgreSqlSchemaImporter.NormalizeFormatType"/> はここへ委ねる）。正準表記を素通しすると、
/// 既存の図が持つ短縮表記（<c>varchar(50)</c>）と取り込んだ表記（<c>character varying(50)</c>）が食い違い、
/// しかも <c>ALTER TABLE ... TYPE character varying(50)</c> を実行しても <c>format_type()</c> の出力は
/// 変わらないので、その差分は<b>実行しても消えない</b>（実 PostgreSQL 16 で確認済み）。
/// 差分の型比較（<see cref="SyncDialectCapabilities.NormalizeTypeNotation"/>）も図の表記をここへ通すので、
/// 図・型の選択肢・<c>TryFormat</c> が書く短縮語彙（素の <c>timestamp</c>・<c>numeric(18,0)</c>）も
/// 取込の表記と同じ形へそろう。
/// </para>
/// <para>
/// 表記を型名・引数・括弧の後ろの語へ 1 回だけ分けてから（分け方と空白のそろえ方は <see cref="TypeNotationParts"/>）、次の規則を当てる。
/// いずれも「同じ型の別表記」への置換で、意味は変わらない。
/// </para>
/// <list type="bullet">
///   <item>型名の別名は <see cref="TypeNameAliases"/> の名前にする（時間帯の語は括弧の後ろにあっても型名に数える）</item>
///   <item><c>timestamp</c> / <c>timestamptz</c> / <c>time</c> の精度の無い表記は既定の精度 6 を補う。
///   <c>time with time zone</c> は精度を補わない（<c>format_type()</c> の表記のまま持つ）</item>
///   <item><c>timestamp</c> / <c>timestamptz</c> / <c>time</c> / <c>time with time zone</c> / <c>interval</c> の 6 を超える桁は 6 にする
///   （PostgreSQL は断らずに警告だけを出して 6 桁で作る）</item>
///   <item><c>char</c> / <c>bit</c> の長さの無い表記は長さ 1 を補う。長さの無い <c>bpchar</c> は長さの上限の無い別の型なので
///   <c>bpchar</c> のまま残す</item>
///   <item><c>float</c> と <c>float(p)</c> は、精度で決まる <c>real</c> か <c>double precision</c> にする（<see cref="ResolveAlias(string, string?)"/>）</item>
///   <item><c>numeric(p,0)</c> は <c>numeric(p)</c>（<c>format_type()</c> はスケール 0 も必ず書く）</item>
///   <item>採番の略記（<c>serial</c> とその仲間）は、DB が作る列の整数の型にする（<see cref="IsAutoNumber"/>）</item>
/// </list>
/// <para>
/// 照合は大文字小文字を区別しない。規則で書き換えた表記は小文字の短縮語彙で返し、ほかの表記（<c>bit(8)</c> /
/// <c>interval day to second(3)</c> / <c>numeric(10,-2)</c> / ユーザー定義型）は綴りを変えずに空白だけをそろえる。
/// 型名・引数・後ろの語へ分けられない表記（区切り識別子など）は前後の空白を落とすだけにする。
/// </para>
/// <para>
/// 配列は末尾の語尾（<see cref="ArraySuffixPattern"/>）を外して要素型へ同じ規則を当て、<c>[]</c> を 1 つだけ付け直す
/// （<c>character varying(20)[]</c> → <c>varchar(20)[]</c>・<c>int[][]</c> / <c>integer[3]</c> / <c>integer array</c> → <c>integer[]</c>。
/// PostgreSQL は宣言した次元の数も大きさも覚えない）。要素型だけ正準表記のまま残すと、同じ型に 2 通りの綴りが生まれる。
/// 採番の略記は配列の要素にできない（DB が断る）ので、要素の綴りのまま残す。
/// </para>
/// <para>
/// 取込の表記がそのまま DDL として通り再取込で同じ表記へ戻る（不動点）ことは
/// <c>PostgreSqlDdlRoundTripIntegrationTests</c> と <c>PostgreSqlImportFidelityIntegrationTests</c> が、
/// 選択肢と <c>TryFormat</c> の全表記が取込と一致することは <c>PostgreSqlTypeNotationIntegrationTests</c> が
/// 実 DB で固定する。
/// </para>
/// </remarks>
public static partial class PostgreSqlTypeNotation
{
    /// <summary>PostgreSQL が小数秒に付ける既定精度（<c>timestamp</c> = <c>timestamp(6)</c>）</summary>
    private const string DefaultFractionalSecondsPrecision = "6";

    /// <summary>PostgreSQL が持てる小数秒の桁の上限（超える桁の宣言は断らずにこの桁へ丸める）</summary>
    private const int MaxFractionalSecondsPrecision = 6;

    /// <summary>引数で単精度か倍精度かが決まる型名</summary>
    private const string FloatName = "float";

    /// <summary>型名の別名と、その別名が指す型の名前の対応（小文字・語の間の空白は 1 つ）</summary>
    /// <remarks>
    /// 型カタログ・型マッパー・正規化・同期スクリプトの照合順序の判定は、別名をこの表だけから引く。時間帯の語は型名に含める
    /// （<c>time(3) with time zone</c> の型名は <c>time with time zone</c>）。
    /// </remarks>
    public static IReadOnlyDictionary<string, string> TypeNameAliases { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["int"] = "integer",
            ["int4"] = "integer",
            ["int2"] = "smallint",
            ["int8"] = "bigint",
            ["bool"] = "boolean",
            ["float4"] = "real",
            ["float8"] = "double precision",
            ["decimal"] = "numeric",
            ["dec"] = "numeric",
            ["character"] = "char",
            ["bpchar"] = "char",
            ["nchar"] = "char",
            ["national char"] = "char",
            ["national character"] = "char",
            ["character varying"] = "varchar",
            ["char varying"] = "varchar",
            ["nchar varying"] = "varchar",
            ["national char varying"] = "varchar",
            ["national character varying"] = "varchar",
            ["varbit"] = "bit varying",
            ["timestamp without time zone"] = "timestamp",
            ["timestamp with time zone"] = "timestamptz",
            ["time without time zone"] = "time",
            ["timetz"] = "time with time zone",
            // 採番の略記（列は整数の型になり、採番は列の既定値が持つ）
            ["serial"] = "integer",
            ["serial4"] = "integer",
            ["bigserial"] = "bigint",
            ["serial8"] = "bigint",
            ["smallserial"] = "smallint",
            ["serial2"] = "smallint",
        };

    /// <summary>採番の略記（整数の列と採番の既定値をまとめて作る綴り）か</summary>
    /// <remarks>
    /// 型の名前ではないので、使えるのは表を作る文と列を足す文だけ。列の型を変える文と、値を型へ変換する式に書くと DB が断る。
    /// </remarks>
    /// <param name="dataType">型表記</param>
    internal static bool IsAutoNumber(string dataType) =>
        AutoNumberPattern().IsMatch(dataType.Trim());

    /// <summary>型名の別名を解決する（別名でなければそのまま）</summary>
    /// <param name="name">小文字で、語の間の空白が 1 つの型名</param>
    internal static string ResolveAlias(string name) =>
        TypeNameAliases.TryGetValue(name, out var canonical) ? canonical : name;

    /// <summary>型名の別名を、引数で指す型が変わる <c>float(p)</c> を含めて解決する（別名でなければそのまま）</summary>
    /// <remarks>
    /// <c>float(p)</c> は p が 1 〜 24 なら <c>real</c>、25 〜 53 と引数なしなら <c>double precision</c>。範囲の外の p は PostgreSQL が断るので、
    /// <c>float</c> のまま返す。
    /// </remarks>
    /// <param name="name">小文字で、語の間の空白が 1 つの型名</param>
    /// <param name="args">括弧の中の文字列（括弧が無ければ null）</param>
    internal static string ResolveAlias(string name, string? args)
    {
        if (name != FloatName)
        {
            return ResolveAlias(name);
        }

        if (args is null)
        {
            return "double precision";
        }

        return
            int.TryParse(args, NumberStyles.None, CultureInfo.InvariantCulture, out var precision)
            && precision is >= 1 and <= 53
            ? precision <= 24
                ? "real"
                : "double precision"
            : name;
    }

    /// <summary>型表記を取込が返す短縮語彙の表記へ寄せる</summary>
    /// <param name="dataType">図・型の選択肢・<c>TryFormat</c>・<c>format_type()</c> のいずれかの型表記</param>
    /// <returns>取込が返す表記（当てはまる規則が無ければ空白だけをそろえた表記）</returns>
    public static string Normalize(string dataType)
    {
        var text = dataType.Trim();
        var array = ArraySuffixPattern().Match(text);

        if (!array.Success)
        {
            return NormalizeElementType(text);
        }

        var element = text[..array.Index].Trim();

        return (IsAutoNumber(element) ? element : NormalizeElementType(element)) + "[]";
    }

    /// <summary>配列の <c>[]</c> を外した要素型 1 つを短縮語彙へ正規化する</summary>
    private static string NormalizeElementType(string text)
    {
        if (TypeNotationParts.Split(text) is not { } parts)
        {
            return text;
        }

        var spelledName = TypeNotationParts
            .Compose(parts.Name, null, parts.Tail)
            .ToLowerInvariant();
        var args = parts.Args;
        var name = ResolveAlias(spelledName, args);

        return name switch
        {
            "timestamp" or "timestamptz" or "time" => TypeNotationParts.Compose(
                name,
                LimitFractionalSeconds(args) ?? DefaultFractionalSecondsPrecision
            ),
            "time with time zone" => TypeNotationParts.Compose(
                "time",
                LimitFractionalSeconds(args),
                "with time zone"
            ),
            // 桁を丸めない interval は綴りを変えない（下の規則の無い表記と同じ）
            _ when parts.Tail.Length == 0
                    && IntervalWithSecondsPattern().IsMatch(name)
                    && LimitFractionalSeconds(args) is { } limited
                    && limited != args => TypeNotationParts.Compose(name, limited),
            "char" when args is null && spelledName == "bpchar" => spelledName,
            "char" or "bit" when args is null => $"{name}(1)",
            "numeric"
                when args is not null && ZeroScalePattern().Match(args) is { Success: true } zero =>
                $"numeric({zero.Groups["p"].Value})",
            // 精度は型の選び方で使い切っている
            _ when spelledName == FloatName && name != FloatName => name,
            _ when name != spelledName => TypeNotationParts.Compose(name, args),
            _ => parts.Compose(),
        };
    }

    /// <summary>小数秒の桁を、PostgreSQL が宣言を丸めた後の桁にする（上限以下の桁と引数なしはそのまま）</summary>
    /// <remarks>
    /// <c>int</c> に入らない桁と負の桁は PostgreSQL が構文エラーで断るので、変えずに返す。
    /// </remarks>
    /// <param name="args">括弧の中の文字列（括弧が無ければ null）</param>
    private static string? LimitFractionalSeconds(string? args) =>
        int.TryParse(args, NumberStyles.None, CultureInfo.InvariantCulture, out var precision)
        && precision > MaxFractionalSecondsPrecision
            ? MaxFractionalSecondsPrecision.ToString(CultureInfo.InvariantCulture)
            : args;

    // 小数秒の桁を引数に取る interval（範囲の修飾が無いか、秒で終わる）
    [GeneratedRegex(@"^interval(?: (?:.+ )?second)?$", RegexOptions.CultureInvariant)]
    private static partial Regex IntervalWithSecondsPattern();

    /// <summary>末尾に続く配列の語尾（大きさを書いてよい角括弧の並び、または 1 次元の <c>array</c>・<c>array[n]</c>）</summary>
    /// <remarks>正規化・型マッパー・列の変更の照合順序の判定は、配列かどうかをこの 1 つで見分ける。</remarks>
    [GeneratedRegex(
        @"(?:(?:\s+|(?<=\)))array(?:\s*\[\s*[0-9]+\s*\])?|(?:\s*\[\s*[0-9]*\s*\])+)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    internal static partial Regex ArraySuffixPattern();

    // 採番の略記の 6 つの綴り
    [GeneratedRegex(
        "^(?:(?:big|small)?serial|serial[248])$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex AutoNumberPattern();

    // スケール 0 の numeric の引数（空白をそろえた後）
    [GeneratedRegex(@"^(?<p>[0-9]+),0$", RegexOptions.CultureInvariant)]
    private static partial Regex ZeroScalePattern();
}
