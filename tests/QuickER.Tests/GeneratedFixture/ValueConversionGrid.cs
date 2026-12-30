using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using QuickER.Tests.TestSupport.ValuePools;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>どの型も包める手書きの値オブジェクト（変換の入口 <c>TryCreateFrom</c> を型ごとに流す）</summary>
/// <typeparam name="TValue">内包する値の型</typeparam>
public sealed class AnyValue<TValue>
    : ValueObjectBase<AnyValue<TValue>, TValue>,
        IValueObject<AnyValue<TValue>, TValue>
{
    private AnyValue(TValue value)
        : base(value) { }

    static AnyValue<TValue> IValueObject<AnyValue<TValue>, TValue>.New(TValue value) => new(value);
}

/// <summary>EditModel の入力欄の読み取り（基底の protected の口）を流す手書きの EditModel</summary>
public sealed class ScreenInputProbe : EditModelBase<ScreenInputProbe>
{
    /// <summary>入力欄の文字列を型の値に読む（読めなければ null）</summary>
    /// <param name="text">入力欄の文字列</param>
    public static object? Parse<TValue>(string text)
        where TValue : IParsable<TValue> =>
        TryParseInput<TValue>(text, out var parsed) ? parsed : null;

    /// <summary>入力欄の Base64 の文字列をバイト列に読む（読めなければ null）</summary>
    /// <param name="text">入力欄の文字列</param>
    public static object? ParseBinary(string text) =>
        TryConvertBase64Input(text, out var bytes) ? bytes : null;
}

/// <summary>変換先の型 1 つ（3 つの入口の答えを 1 行の文字列へ写す）</summary>
/// <param name="Name">型の名前（生成した値オブジェクトの、内包する型の書き方と同じ）</param>
/// <param name="Stored">DB から読んだ値の変換（<see cref="RawValueConverter.ConvertRaw"/>）</param>
/// <param name="Input">人の入力の変換（<c>TryCreateFrom</c>）</param>
/// <param name="Screen">EditModel の入力欄の変換</param>
internal sealed record ConversionTarget(
    string Name,
    Func<object, string> Stored,
    Func<object, IFormatProvider?, string> Input,
    Func<string, string> Screen
)
{
    /// <summary>断った答え</summary>
    public const string Refused = "refused";

    /// <summary>型と型の間に変換が無い答え（DB から読む口だけが、断る答えと分けて例外の型で示す）</summary>
    public const string NoConversion = "no conversion";

    /// <summary><see cref="IParsable{TSelf}"/> の型</summary>
    /// <param name="name">型の名前</param>
    public static ConversionTarget Of<TValue>(string name)
        where TValue : IParsable<TValue> =>
        new(
            name,
            ReadStored<TValue>,
            ReadInput<TValue>,
            text => ShowOrRefused(ScreenInputProbe.Parse<TValue>(text))
        );

    /// <summary>バイト列</summary>
    public static ConversionTarget Binary() =>
        new(
            "byte[]",
            ReadStored<byte[]>,
            ReadInput<byte[]>,
            text => ShowOrRefused(ScreenInputProbe.ParseBinary(text))
        );

    /// <summary>値を、型の違いと端数まで見える 1 行の文字列にする</summary>
    /// <param name="value">値</param>
    public static string Show(object value) =>
        value switch
        {
            DateTime dateTime =>
                $"{dateTime.ToString("O", CultureInfo.InvariantCulture)} ({dateTime.Kind})",
            DateTimeOffset offset => offset.ToString("O", CultureInfo.InvariantCulture),
            TimeSpan span => span.ToString("c", CultureInfo.InvariantCulture),
            byte[] bytes => Convert.ToHexString(bytes),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString()!,
        };

    private static string ShowOrRefused(object? value) => value is null ? Refused : Show(value);

    private static string ReadStored<TValue>(object raw)
    {
        try
        {
            return Show(RawValueConverter.ConvertRaw(raw, typeof(TValue)));
        }
        catch (Exception exception) when (exception is FormatException or OverflowException)
        {
            return Refused;
        }
        catch (InvalidCastException)
        {
            return NoConversion;
        }
    }

    private static string ReadInput<TValue>(object raw, IFormatProvider? provider) =>
        AnyValue<TValue>.TryCreateFrom(raw, provider, out var result, out _)
            ? ShowOrRefused(result is null ? null : result.Value)
            : Refused;
}

/// <summary>型 × 文字の形の 1 行（3 つの入口の期待を持つ）</summary>
/// <param name="Id">行の Id（<c>型/形</c>）</param>
/// <param name="Target">変換先の型</param>
/// <param name="Raw">元の値</param>
/// <param name="Stored">DB から読む口の期待（引数はローカルの時間帯の時差）</param>
/// <param name="Input">人の入力の口の期待（同じ引数）</param>
/// <param name="Screen">EditModel の入力欄の期待（同じ引数。文字列でない値は入力欄に来ないので null）</param>
internal sealed record ConversionRow(
    string Id,
    ConversionTarget Target,
    object Raw,
    Func<TimeSpan, string> Stored,
    Func<TimeSpan, string> Input,
    Func<TimeSpan, string>? Screen
)
{
    /// <summary>人の入力の口へ渡し、入力欄を読む間の現在のカルチャにするカルチャ（既定はインバリアント）</summary>
    public CultureInfo Culture { get; init; } = CultureInfo.InvariantCulture;
}

/// <summary>
/// 値オブジェクトになる型の全部 × 文字の形 × 入口（DB から読む・人の入力・EditModel の入力欄）の表
/// </summary>
/// <remarks>
/// <para>
/// 期待は手で書いた値で、製品の変換も、同じ読み方をする .NET の <c>Parse</c> も使わない。経過時間と時差つきの日時の形は
/// <see cref="StoredTextForms"/> から引き、SQLite の列で読む表（Integration の <c>SqliteStoredTextRows</c>）と同じ水準を流す。
/// </para>
/// <para>
/// 型の一覧は、型マッパーが返す型から生成した値オブジェクトの内包する型と 2 方向に照合する
/// （<see cref="ValueConversionGridCoverageTests"/>）。マッパーが新しい型を返すと、行を足すまで赤になる。
/// </para>
/// </remarks>
internal static class ValueConversionGrid
{
    /// <summary>流すローカルの時間帯（日本時間と、負で 30 分の端数のある時差。UTC では時差の誤りが見えない）</summary>
    public static IReadOnlyList<string> Zones { get; } = ["+09:00", "-03:30"];

    /// <summary>行（引くまで組まない）</summary>
    private static readonly Lazy<IReadOnlyDictionary<string, ConversionRow>> LazyRows = new(() =>
        Build().ToDictionary(row => row.Id, StringComparer.Ordinal)
    );

    /// <summary>Id で引く行</summary>
    public static IReadOnlyDictionary<string, ConversionRow> Rows => LazyRows.Value;

    /// <summary>時間帯の名前を時差にする</summary>
    /// <param name="zone"><see cref="Zones"/> の 1 つ</param>
    public static TimeSpan OffsetOf(string zone) =>
        zone switch
        {
            "+09:00" => new TimeSpan(9, 0, 0),
            "-03:30" => -new TimeSpan(3, 30, 0),
            _ => throw new ArgumentOutOfRangeException(nameof(zone), zone, null),
        };

    private static IEnumerable<ConversionRow> Build() =>
        [
            .. Plain<bool>("bool", ("canonical", "True", "True"), ("number", "1", null)),
            .. Plain<byte>("byte", ("canonical", "255", "255"), ("out-of-range", "256", null)),
            .. Plain<sbyte>("sbyte", ("canonical", "-128", "-128"), ("out-of-range", "-129", null)),
            .. Plain<short>(
                "short",
                ("canonical", "-32768", "-32768"),
                ("out-of-range", "-32769", null)
            ),
            .. Plain<ushort>(
                "ushort",
                ("canonical", "65535", "65535"),
                ("out-of-range", "65536", null)
            ),
            .. Plain<int>(
                "int",
                ("canonical", "-2147483648", "-2147483648"),
                ("out-of-range", "-2147483649", null)
            ),
            .. Plain<uint>(
                "uint",
                ("canonical", "4294967295", "4294967295"),
                ("out-of-range", "4294967296", null)
            ),
            .. Plain<long>(
                "long",
                ("canonical", "-9223372036854775808", "-9223372036854775808"),
                ("out-of-range", "-9223372036854775809", null)
            ),
            .. Plain<ulong>(
                "ulong",
                ("canonical", "18446744073709551615", "18446744073709551615"),
                ("out-of-range", "18446744073709551616", null)
            ),
            .. Plain<float>("float", ("canonical", "-1.5", "-1.5")),
            .. Plain<double>("double", ("canonical", "-1.5", "-1.5")),
            .. Plain<decimal>(
                "decimal",
                ("canonical", "79228162514264337593543950335", "79228162514264337593543950335"),
                ("out-of-range", "79228162514264337593543950336", null)
            ),
            .. Plain<Guid>(
                "Guid",
                (
                    "canonical",
                    "3F2504E0-4F89-11D3-9A0C-0305E82C3301",
                    "3f2504e0-4f89-11d3-9a0c-0305e82c3301"
                ),
                (
                    "digits-only",
                    "3f2504e04f8911d39a0c0305e82c3301",
                    "3f2504e0-4f89-11d3-9a0c-0305e82c3301"
                )
            ),
            .. Plain<IPNetwork>(
                "System.Net.IPNetwork",
                ("canonical", "10.0.0.0/8", "10.0.0.0/8"),
                ("version-6", "2001:db8::/32", "2001:db8::/32"),
                ("no-prefix-length", "10.0.0.0", null),
                ("prefix-length-out-of-range", "10.0.0.0/33", null)
            ),
            // ネットワークの外のビットが立った形は、ビットを落として読まずに断る
            RefusedNetwork("host-bits", "10.0.0.1/8"),
            // ドットの足りない形と 8 進の形は、別のアドレスとして読まずに断る
            RefusedNetwork("short-address", "1/32"),
            RefusedNetwork("octal-address", "010.0.0.0/8"),
            .. Text(
                ConversionTarget.Binary(),
                ("canonical", "AQL/", "0102FF"),
                ("malformed", "@@@", null)
            ),
            .. Cells(ConversionTarget.Binary()),
            .. StringRows(),
            .. DateTimeRows(),
            .. DateTimeOffsetRows(),
            .. TimeSpanRows(),
        ];

    /// <summary>どの入口でも同じ答えになる型の行（書かれた形・その型でない文字・日付のセル）</summary>
    private static IEnumerable<ConversionRow> Plain<TValue>(
        string name,
        params (string Form, string Text, string? Expected)[] forms
    )
        where TValue : IParsable<TValue>
    {
        var target = ConversionTarget.Of<TValue>(name);

        return [.. Text(target, [.. forms, ("malformed", "abc", null)]), .. Cells(target)];
    }

    /// <summary>どの入口でも断る、別のネットワークに読める形の行</summary>
    /// <param name="form">形の名前</param>
    /// <param name="text">元の文字列</param>
    private static ConversionRow RefusedNetwork(string form, string text) =>
        Text(ConversionTarget.Of<IPNetwork>("System.Net.IPNetwork"), (form, text, null)).Single();

    /// <summary>どの入口でも同じ答えになる文字列の行</summary>
    private static IEnumerable<ConversionRow> Text(
        ConversionTarget target,
        params (string Form, string Text, string? Expected)[] forms
    ) =>
        forms.Select(form =>
        {
            Func<TimeSpan, string> expected = _ => form.Expected ?? ConversionTarget.Refused;

            return new ConversionRow(
                $"{target.Name}/{form.Form}",
                target,
                form.Text,
                expected,
                expected,
                expected
            );
        });

    /// <summary>日付のセル（<see cref="DateTime"/> の値）から作れない型の行</summary>
    private static IEnumerable<ConversionRow> Cells(ConversionTarget target) =>
        DateCells.Select(cell => new ConversionRow(
            $"{target.Name}/{cell.Form}",
            target,
            cell.Value,
            _ => ConversionTarget.NoConversion,
            _ => ConversionTarget.Refused,
            null
        ));

    /// <summary>表計算の日付のセル（日付だけと、時刻つき）</summary>
    private static IReadOnlyList<(string Form, DateTime Value, string Text)> DateCells { get; } =
    [
        ("date-cell", new DateTime(2024, 1, 15), "01/15/2024 00:00:00"),
        ("date-time-cell", new DateTime(2024, 1, 15, 10, 30, 0), "01/15/2024 10:30:00"),
    ];

    private static IEnumerable<ConversionRow> StringRows()
    {
        var target = ConversionTarget.Of<string>("string");

        return
        [
            .. Text(target, ("canonical", "abc", "abc")),
            .. DateCells.Select(cell => new ConversionRow(
                $"string/{cell.Form}",
                target,
                cell.Value,
                _ => cell.Text,
                _ => cell.Text,
                null
            )),
        ];
    }

    /// <summary>
    /// <see cref="DateTime"/> の行：DB から読む口は時差つきを UTC に直し、人の入力の口はローカルの時刻に直す。時差の無い形はどの口でも
    /// 時差を持たないまま
    /// </summary>
    private static IEnumerable<ConversionRow> DateTimeRows()
    {
        var target = ConversionTarget.Of<DateTime>("DateTime");
        var clock = new DateTime(2024, 1, 15, 10, 0, 0);

        return
        [
            .. Text(
                target,
                (
                    "canonical",
                    "2024-01-15 10:00:00.1234567",
                    ConversionTarget.Show(clock.AddTicks(1234567))
                ),
                ("no-offset", "2024-01-15 10:00:00", ConversionTarget.Show(clock)),
                ("malformed", "abc", null)
            ),
            WithOffset("offset-positive", "2024-01-15 10:00:00+05:00", clock.AddHours(-5)),
            WithOffset("utc-letter", "2024-01-15T10:00:00Z", clock),
            .. DateCells.Select(cell => new ConversionRow(
                $"DateTime/{cell.Form}",
                target,
                cell.Value,
                _ => ConversionTarget.Show(cell.Value),
                _ => ConversionTarget.Show(cell.Value),
                null
            )),
        ];

        ConversionRow WithOffset(string form, string text, DateTime utc)
        {
            Func<TimeSpan, string> local = zone =>
                ConversionTarget.Show(DateTime.SpecifyKind(utc + zone, DateTimeKind.Local));

            return new(
                $"DateTime/{form}",
                target,
                text,
                _ => ConversionTarget.Show(DateTime.SpecifyKind(utc, DateTimeKind.Utc)),
                local,
                local
            );
        }
    }

    /// <summary>
    /// <see cref="DateTimeOffset"/> の行：書かれた時差はどの口でもそのまま。書かれていないとき、DB から読む口は UTC とみなし、人の入力の口は
    /// ローカルの時間帯とみなす
    /// </summary>
    private static IEnumerable<ConversionRow> DateTimeOffsetRows()
    {
        var target = ConversionTarget.Of<DateTimeOffset>("DateTimeOffset");

        return
        [
            .. StoredTextForms.DateTimeOffsets.Select(form =>
            {
                Func<TimeSpan, string> local = zone => ShowOrRefused(form.With(zone));

                return new ConversionRow(
                    $"DateTimeOffset/{form.Name}",
                    target,
                    form.Text,
                    _ => ShowOrRefused(form.With(TimeSpan.Zero)),
                    local,
                    local
                );
            }),
            // 日付のセルは、書かれた時差の無い文字と同じく、人の入力ではその PC の時差を付ける。UTC と印の付いた値だけが 0
            .. from cell in DateCells
            from kind in Enum.GetValues<DateTimeKind>()
            select new ConversionRow(
                $"DateTimeOffset/{cell.Form}-{kind}",
                target,
                DateTime.SpecifyKind(cell.Value, kind),
                _ => ConversionTarget.NoConversion,
                zone =>
                    ConversionTarget.Show(
                        new DateTimeOffset(
                            DateTime.SpecifyKind(cell.Value, DateTimeKind.Unspecified),
                            kind == DateTimeKind.Utc ? TimeSpan.Zero : zone
                        )
                    ),
                null
            ),
            // その PC の時差を付けると UTC で暦の外へ出る端のセル
            .. from edge in (IReadOnlyList<(string Form, DateTime Value, TimeSpan Outside)>)
                [
                    ("calendar-start-cell", DateTime.MinValue, new TimeSpan(9, 0, 0)),
                    ("calendar-end-cell", DateTime.MaxValue, -new TimeSpan(3, 30, 0)),
                ]
            select new ConversionRow(
                $"DateTimeOffset/{edge.Form}",
                target,
                edge.Value,
                _ => ConversionTarget.NoConversion,
                zone =>
                    zone == edge.Outside
                        ? ConversionTarget.Refused
                        : ConversionTarget.Show(new DateTimeOffset(edge.Value, zone)),
                null
            ),
        ];
    }

    /// <summary><see cref="TimeSpan"/> の行：日の区切りの無い 24 時以上の時刻は、どの口でも断る</summary>
    private static IEnumerable<ConversionRow> TimeSpanRows()
    {
        var target = ConversionTarget.Of<TimeSpan>("TimeSpan");
        var german = CultureInfo.GetCultureInfo("de-DE");

        return
        [
            .. StoredTextForms.TimeSpans.Select(form =>
            {
                Func<TimeSpan, string> expected = _ => ShowOrRefused(form.Value);

                return new ConversionRow(
                    $"TimeSpan/{form.Name}",
                    target,
                    form.Text,
                    expected,
                    expected,
                    expected
                );
            }),
            // 小数点がカンマのカルチャで書かれた入力。DB から読む口はカルチャを持たないので断る
            new(
                "TimeSpan/fraction-in-german",
                target,
                "10:20:30,5",
                _ => ConversionTarget.Refused,
                _ => "10:20:30.5000000",
                _ => "10:20:30.5000000"
            )
            {
                Culture = german,
            },
            // 日もコロンで区切るカルチャの、1 日以上の値（4 つの数の先頭は日だと区別できる）
            new(
                "TimeSpan/day-and-fraction-in-german",
                target,
                "1:06:10:00,5",
                _ => ConversionTarget.Refused,
                _ => "1.06:10:00.5000000",
                _ => "1.06:10:00.5000000"
            )
            {
                Culture = german,
            },
            new(
                "TimeSpan/hours-beyond-day-in-german",
                target,
                "30:10:00",
                _ => ConversionTarget.Refused,
                _ => ConversionTarget.Refused,
                _ => ConversionTarget.Refused
            )
            {
                Culture = german,
            },
            .. Cells(target),
        ];
    }

    private static string ShowOrRefused<TValue>(TValue? value)
        where TValue : struct =>
        value is { } known ? ConversionTarget.Show(known) : ConversionTarget.Refused;
}
