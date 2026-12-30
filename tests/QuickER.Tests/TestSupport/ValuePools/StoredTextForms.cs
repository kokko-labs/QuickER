using System;
using System.Collections.Generic;

namespace QuickER.Tests.TestSupport.ValuePools;

/// <summary>経過時間を書いた文字列の形 1 つ</summary>
/// <param name="Name">名前（プールの中で一意）</param>
/// <param name="Text">文字列</param>
/// <param name="Value">読む値（断るなら null）</param>
/// <param name="Why">その形で答えが変わりうる理由</param>
/// <param name="DotNetReading">
/// 断る形のうち、.NET の <see cref="TimeSpan.Parse(string, IFormatProvider)"/> が黙って読む値（.NET も断る形と、断らない形は null）
/// </param>
public sealed record TimeSpanTextForm(
    string Name,
    string Text,
    TimeSpan? Value,
    string Why,
    TimeSpan? DotNetReading = null
);

/// <summary>時差つきの日時を書いた文字列の形 1 つ</summary>
/// <param name="Name">名前（プールの中で一意）</param>
/// <param name="Text">文字列</param>
/// <param name="Clock">書かれた日付と時刻（断るなら null）</param>
/// <param name="Offset">書かれた時差（書かれていなければ null）</param>
/// <param name="Why">その形で答えが変わりうる理由</param>
public sealed record DateTimeOffsetTextForm(
    string Name,
    string Text,
    DateTime? Clock,
    TimeSpan? Offset,
    string Why
)
{
    /// <summary>時差が書かれていないときに <paramref name="assumed"/> とみなした値（文字列を断るか、UTC に直すと暦の外へ出るなら null）</summary>
    /// <param name="assumed">書かれていない時差</param>
    public DateTimeOffset? With(TimeSpan assumed)
    {
        if (Clock is not { } clock)
        {
            return null;
        }

        var offset = Offset ?? assumed;

        return clock.Ticks < offset.Ticks ? null : new DateTimeOffset(clock, offset);
    }
}

/// <summary>
/// 日時・経過時間を文字列で受ける読み取り（SQLite の TEXT の列・表計算のセル・画面の入力）が分岐する、文字列の形のプール
/// </summary>
/// <remarks>
/// <para>
/// 値の端（<see cref="ValueEdges"/>）は型のある値の端で、同じ値をどう書いた文字列かは持たない。文字列の形で答えが変わるのは、
/// 時差が書かれているか（日時）と、時が 24 以上か・日の区切りがあるか（経過時間）。
/// </para>
/// <para>
/// 読む値は手で書いた値で、製品の変換も .NET の <c>Parse</c> も使わない。
/// </para>
/// </remarks>
public static class StoredTextForms
{
    /// <summary>経過時間の形</summary>
    /// <remarks>
    /// 日の区切りの無い 24 時以上の時刻は断る。.NET は <c>30:10:00</c> を 30 日 10 時間と読み、<c>30:10</c> は断るので、黙って違う値になる形と
    /// もともと断る形の両方を置く。
    /// </remarks>
    public static IReadOnlyList<TimeSpanTextForm> TimeSpans { get; } =
    [
        new(
            "time-of-day",
            "10:20:30.1234567",
            new TimeSpan(10, 20, 30) + TimeSpan.FromTicks(1234567),
            "製品と SQLite のドライバが書く形（往復の書式）"
        ),
        new(
            "last-hour",
            "23:59:59",
            new TimeSpan(23, 59, 59),
            "日の区切りなしで書ける最大の時（24 の 1 つ下）"
        ),
        new("short-digits", "1:2:3", new TimeSpan(1, 2, 3), "桁を詰めた形"),
        new("hours-and-minutes", "10:30", new TimeSpan(10, 30, 0), "秒の無い形"),
        new("negative", "-10:20:30", -new TimeSpan(10, 20, 30), "符号つき"),
        new("day-and-time", "1.06:10:00", new TimeSpan(1, 6, 10, 0), "日の区切りつき（1 日以上）"),
        new(
            "negative-day-and-time",
            "-1.06:10:00",
            -new TimeSpan(1, 6, 10, 0),
            "符号と日の区切りつき"
        ),
        new(
            "day-and-time-padded",
            " 1.06:10:00 ",
            new TimeSpan(1, 6, 10, 0),
            "前後に空白のある、日の区切りつき"
        ),
        new(
            "day-without-seconds",
            "30.10:00",
            new TimeSpan(30, 10, 0, 0),
            "日の区切りがあり、秒の無い形（時は 24 未満）"
        ),
        new(
            "four-numbers",
            "1:06:10:00",
            new TimeSpan(1, 6, 10, 0),
            "日もコロンで区切った 4 つの数（先頭が日だと区別できる）"
        ),
        new("days-only", "30", TimeSpan.FromDays(30), "コロンの無い数（日の数）"),
        new(
            "hours-24",
            "24:00:00",
            null,
            "ちょうど 24 時（1 日のつもりか区別できない）",
            TimeSpan.FromDays(24)
        ),
        new(
            "hours-beyond-day",
            "30:10:00",
            null,
            "24 より大きい時（30 時間 10 分のつもり）",
            new TimeSpan(30, 10, 0, 0)
        ),
        new(
            "hours-beyond-day-negative",
            "-30:10:00",
            null,
            "符号つきの、24 より大きい時",
            -new TimeSpan(30, 10, 0, 0)
        ),
        new(
            "hours-beyond-day-padded",
            " 30:10:00 ",
            null,
            "前後に空白のある、24 より大きい時",
            new TimeSpan(30, 10, 0, 0)
        ),
        new("hours-beyond-day-two-numbers", "30:10", null, "秒の無い、24 より大きい時"),
        new("hours-beyond-day-fraction", "30:10:00.5", null, "小数秒つきの、24 より大きい時"),
        new("four-numbers-hours-beyond-day", "1:30:10:00", null, "4 つの数で、時が 24 より大きい"),
        new("malformed", "abc", null, "経過時間でない文字"),
    ];

    /// <summary>時差つきの日時の形</summary>
    public static IReadOnlyList<DateTimeOffsetTextForm> DateTimeOffsets { get; } =
    [
        new(
            "offset-positive",
            "2024-01-15 10:00:00+09:00",
            new DateTime(2024, 1, 15, 10, 0, 0),
            TimeSpan.FromHours(9),
            "SQLite のドライバが書く形（正の時差）"
        ),
        new(
            "offset-negative-half-hour",
            "2024-01-15 10:00:00-03:30",
            new DateTime(2024, 1, 15, 10, 0, 0),
            -new TimeSpan(3, 30, 0),
            "負で 30 分の端数のある時差"
        ),
        new(
            "offset-zero",
            "2024-01-15 10:00:00+00:00",
            new DateTime(2024, 1, 15, 10, 0, 0),
            TimeSpan.Zero,
            "時差 0 を書いた形"
        ),
        new(
            "utc-letter",
            "2024-01-15T10:00:00Z",
            new DateTime(2024, 1, 15, 10, 0, 0),
            TimeSpan.Zero,
            "UTC の文字 Z（ISO 8601）"
        ),
        new(
            "no-offset",
            "2024-01-15 10:00:00",
            new DateTime(2024, 1, 15, 10, 0, 0),
            null,
            "時差の無い形（SQLite の CURRENT_TIMESTAMP と datetime() が書く。UTC）"
        ),
        new(
            "no-offset-fraction",
            "2024-01-15T10:00:00.1234567",
            new DateTime(2024, 1, 15, 10, 0, 0).AddTicks(1234567),
            null,
            "時差の無い ISO 8601（小数秒つき）"
        ),
        new(
            "no-offset-date-only",
            "2024-01-15",
            new DateTime(2024, 1, 15),
            null,
            "日付だけ（SQLite の CURRENT_DATE が書く）"
        ),
        new(
            "no-offset-first-day",
            "0001-01-01 00:00:00",
            DateTime.MinValue,
            null,
            "暦の最初の日（正の時差とみなすと UTC が暦の外へ出る）"
        ),
        new("malformed", "abc", null, null, "日時でない文字"),
    ];
}
