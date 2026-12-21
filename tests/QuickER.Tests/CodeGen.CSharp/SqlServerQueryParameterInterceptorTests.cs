using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using QuickER.Runtime.EntityFrameworkCore;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using QuickER.Tests.TestSupport.ValuePools;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>
/// EF Core のランタイムの <see cref="SqlServerQueryParameterInterceptor"/> が、SQL Server のクエリのコマンドで、値が列の型に入らない
/// パラメータだけを値の型で束縛し、入る値・SaveChanges のコマンド・ほかのプロバイダの接続には触れないことを、行の表で検証するテストクラス
/// </summary>
/// <remarks>
/// <para>
/// 各行は、生成の Fluent と同じ構成（<c>HasPrecision(10, 2)</c>・<c>HasMaxLength(n).IsUnicode(false)</c>）の DbContext へ
/// SQL Server のプロバイダで LINQ を流し、インターセプターの後ろに置いた記録役が、接続を開かずにコマンドを止めてパラメータを読む
/// （DB は使わない）。パラメータの型は EF Core の SQL Server のプロバイダが比べる列から決めたもので、記録役はインターセプターが
/// 直した後の値を見る。
/// </para>
/// <para>
/// 答えが C# と同じになることは、簡易 DSL の総当たり（<c>Dsl/SqlServer</c>）と式の翻訳の一致の表（<c>table:TranslatorParityPredicates</c>）が
/// 実 SQL Server で確かめる。この表が持つのは答えに出ない側＝入る値は列の型のまま（SQL と索引の使われ方を変えない）と、
/// SaveChanges を変えないこと。datetime・smalldatetime の値は、EF Core が出どころを同じに渡す ExecuteDelete と ExecuteUpdate を、
/// EF Core が実際に作ったコマンドの本文（TagWith のコメントの行つきも）で見分けて、ExecuteDelete の条件だけを直し、UPDATE の値を変えないこと。
/// </para>
/// <para>
/// 値の並びを 1 本の JSON のパラメータで送る行（<c>EF.Parameter(list)</c> と構成の <c>UseParameterizedCollectionMode(Parameter)</c>）は、
/// EF Core 10 が <c>[列] IN (SELECT [v].[value] FROM OPENJSON(@名前) WITH ([value] 列の型 '$') AS [v])</c> を作り、パラメータは
/// nvarchar(4000) の JSON の文字列になる。この行は、列の型に入らない要素と型の長さより長い文字列が JSON から外れ（null を含む並びは WITH が無く、要素を変えない）、WITH の型が
/// 列の型のままか（Unicode でない列の並びが ASCII の外の文字を持つときだけ、同じ長さの Unicode の型へ書き直し、4000 を超える型は nvarchar(max)）を見る。
/// 並びの値を読む形（<c>Any</c>・<c>All</c> の EXISTS、<c>Count</c>、<c>Max</c>、WHERE の付いた IN、同じ並びを IN とほかの句で読む形）は要素を外さず、
/// クエリと ExecuteDelete のコマンドは <see cref="InvalidOperationException"/> で断り（コマンドは記録役へ届かない）、UPDATE のコマンドは EF Core の送るままにすることを見る。
/// </para>
/// </remarks>
public class SqlServerQueryParameterInterceptorTests
{
    /// <summary>表の行（DbContext への操作と、記録したコマンドの値を持つパラメータの期待の型）</summary>
    /// <param name="Act">DbContext への操作</param>
    /// <param name="Expected">値が null でないパラメータの「値 型 精度 スケール 長さ」（コマンドの並び順）。値の型で束縛したパラメータの精度・スケール・長さは、SqlClient が値から決めた数</param>
    /// <param name="Tag">新しい行の札（減るだけの写し row-baseline.json に無い行だけ。tests/QuickER.Tests/TestSupport/CLAUDE.md「分岐の軸の台帳と新しい行の札」）</param>
    /// <param name="OpenJsonColumnType">JSON で送る値の並び（<c>OPENJSON(@名前) WITH (...)</c>）の WITH の型の綴り（null は JSON の並びを送らない行）</param>
    /// <param name="ParameterizedCollections">構成の既定で値の並びを 1 本のパラメータで送るか（<c>UseParameterizedCollectionMode(ParameterTranslationMode.Parameter)</c>）</param>
    /// <param name="Refused">インターセプターが <see cref="InvalidOperationException"/> で断り、コマンドが記録役へ届かないか（IN でない形で読む並びに列の型に入らない要素がある行）</param>
    private sealed record InterceptRow(
        Func<ProbeContext, CancellationToken, Task> Act,
        string[] Expected,
        RowTag? Tag = null,
        string? OpenJsonColumnType = null,
        bool ParameterizedCollections = false,
        bool Refused = false
    );

    /// <summary>札の対象の表の Id と札（減るだけの写しと照合する＝<see cref="RowBaselineTables"/>）</summary>
    internal static IReadOnlyList<BaselineEntry> BaselineEntries =>
        [.. Rows.Select(pair => new BaselineEntry(pair.Key, pair.Value.Tag))];

    /// <summary>行（Id → 行）</summary>
    /// <remarks>
    /// 値は閉包のフィールド（<see cref="Box{T}"/>）から読む。生成コードの名前付きクエリと同じく EF Core はパラメータにする
    /// （ラムダの中の定数や静的フィールドは SQL のリテラルになり、パラメータを作らない）。
    /// </remarks>
    private static IReadOnlyDictionary<string, InterceptRow> Rows { get; } =
        new Dictionary<string, InterceptRow>(StringComparer.Ordinal)
        {
            // ---- decimal(10,2) の列：入る値は列の型のまま、入らない値だけ精度とスケールを外す ----
            ["decimal-fitting-value-keeps-column-type"] = new(
                Where(1.23m, v => x => x.Amount == v.Value),
                ["1.23 Decimal 10 2 0"]
            ),
            ["decimal-trailing-zeros-fit-the-scale"] = new(
                Where(1.500m, v => x => x.Amount == v.Value),
                ["1.500 Decimal 10 2 0"]
            ),
            ["decimal-beyond-scale-is-bound-by-value"] = new(
                Where(1.234m, v => x => x.Amount == v.Value),
                ["1.234 Decimal 4 3 0"]
            ),
            ["decimal-negative-beyond-scale-is-bound-by-value"] = new(
                Where(-1.234m, v => x => x.Amount < v.Value),
                ["-1.234 Decimal 4 3 0"]
            ),
            ["decimal-beyond-precision-is-bound-by-value"] = new(
                Where(123456789.5m, v => x => x.Amount >= v.Value),
                ["123456789.5 Decimal 10 1 0"]
            ),
            // ---- 整数の列と decimal：EF Core は列を decimal(18,2) へ CAST して比べ、パラメータも decimal(18,2) にする ----
            ["int-column-decimal-rounding-to-integer-is-bound-by-value"] = new(
                Where(0.999m, v => x => x.Quantity == v.Value),
                ["0.999 Decimal 3 3 0"]
            ),
            ["int-column-fitting-decimal-keeps-cast-type"] = new(
                Where(1.5m, v => x => x.Quantity < v.Value),
                ["1.5 Decimal 18 2 0"]
            ),
            // ---- Unicode でない文字列の列：ASCII の外の文字を含む値だけ Unicode にする ----
            ["varchar-ascii-keeps-column-type"] = new(
                Where("abc", v => x => x.Code == v.Value),
                ["abc AnsiString 0 0 20"]
            ),
            ["varchar-non-ascii-is-bound-as-unicode"] = new(
                Where(TextEdges.KanjiNihon, v => x => x.Code == v.Value),
                ["日本 String 0 0 2"]
            ),
            ["char-non-ascii-is-bound-as-unicode"] = new(
                Where(TextEdges.KanjiNihon, v => x => x.Fixed == v.Value),
                ["日本 String 0 0 2"]
            ),
            ["varchar-like-pattern-non-ascii-is-bound-as-unicode"] = new(
                Where(TextEdges.KanjiNichi, v => x => x.Code != null && x.Code.Contains(v.Value)),
                ["%日% String 0 0 3"]
            ),
            // ---- IN のリストは要素ごとのパラメータで、要素ごとに判定する ----
            ["in-list-judges-each-element"] = new(
                Where(new List<decimal> { 1.23m, 1.234m }, v => x => v.Value.Contains(x.Amount)),
                ["1.23 Decimal 10 2 0", "1.234 Decimal 4 3 0"]
            ),
            // ---- ExecuteDelete の条件も同じ ----
            ["execute-delete-condition-is-bound-by-value"] = new(
                (c, ct) =>
                {
                    var v = new Box<decimal>(1.234m);
                    return c.Rows.Where(x => x.Amount == v.Value).ExecuteDeleteAsync(ct);
                },
                ["1.234 Decimal 4 3 0"]
            ),
            // ---- datetime の列：読み戻す値は列の型のまま、読み戻せない値は読み戻す値の間へ置き直して datetime2 ----
            ["datetime-read-back-keeps-column-type"] = new(
                Where<DateTime?>(LegacyBase.AddMilliseconds(3), v => x => x.Legacy == v.Value),
                [$"{Stamp(LegacyBase.AddMilliseconds(3))} DateTime 0 0 0"]
            ),
            ["datetime-between-read-back-and-step-is-moved"] = new(
                Where<DateTime?>(
                    LegacyBase.AddTicks(DateTimeEdges.LegacyWindowAfterReadBackTicks),
                    v => x => x.Legacy < v.Value
                ),
                [$"{Stamp(LegacyBase.AddMilliseconds(4))} DateTime2 0 7 0"]
            ),
            ["datetime-between-step-and-read-back-is-moved"] = new(
                Where<DateTime?>(
                    LegacyBase.AddTicks(DateTimeEdges.LegacyWindowBeforeReadBackTicks),
                    v => x => x.Legacy > v.Value
                ),
                [$"{Stamp(LegacyBase.AddMilliseconds(4))} DateTime2 0 7 0"]
            ),
            ["datetime-past-max-is-moved"] = new(
                Where<DateTime?>(
                    DateTimeEdges.SqlDateTimeMaxRoundingOverflow,
                    v => x => x.Legacy < v.Value
                ),
                [$"{Stamp(DateTimeEdges.SqlDateTimeMaxRoundingDown)} DateTime2 0 7 0"]
            ),
            ["datetime-before-min-is-bound-by-value"] = new(
                Where<DateTime?>(
                    DateTimeEdges.DayBeforeSqlDateTimeMin,
                    v => x => x.Legacy > v.Value
                ),
                [$"{Stamp(DateTimeEdges.DayBeforeSqlDateTimeMin)} DateTime2 0 7 0"]
            ),
            ["datetime-in-list-judges-each-element"] = new(
                Where(
                    new List<DateTime?>
                    {
                        LegacyBase.AddMilliseconds(7),
                        LegacyBase.AddTicks(DateTimeEdges.LegacyWindowBeforeReadBackTicks),
                    },
                    v => x => v.Value.Contains(x.Legacy)
                ),
                [
                    $"{Stamp(LegacyBase.AddMilliseconds(7))} DateTime 0 0 0",
                    $"{Stamp(LegacyBase.AddMilliseconds(4))} DateTime2 0 7 0",
                ]
            ),
            // ---- smalldatetime の列：分ちょうどの値は列の型のまま、ほかは値のまま datetime2（読み戻す値は書いた値と同じなので置き直さない） ----
            ["smalldatetime-whole-minute-keeps-column-type"] = new(
                Where<DateTime?>(SmallBase, v => x => x.Small == v.Value),
                [$"{Stamp(SmallBase)} DateTime 0 0 0"]
            ),
            ["smalldatetime-seconds-is-bound-by-value"] = new(
                Where<DateTime?>(SmallBase.AddSeconds(10), v => x => x.Small == v.Value),
                [$"{Stamp(SmallBase.AddSeconds(10))} DateTime2 0 7 0"]
            ),
            ["smalldatetime-past-max-is-bound-by-value"] = new(
                Where<DateTime?>(
                    DateTimeEdges.DayAfterSmallDateTimeMax,
                    v => x => x.Small < v.Value
                ),
                [$"{Stamp(DateTimeEdges.DayAfterSmallDateTimeMax)} DateTime2 0 7 0"]
            ),
            // ---- ExecuteDelete の条件も同じ（EF Core は出どころを ExecuteUpdate と同じに渡すので、本文の DELETE で見分ける） ----
            ["execute-delete-datetime-condition-is-moved"] = new(
                (c, ct) =>
                {
                    var v = new Box<DateTime?>(
                        LegacyBase.AddTicks(DateTimeEdges.LegacyWindowAfterReadBackTicks)
                    );
                    return c.Rows.Where(x => x.Legacy < v.Value).ExecuteDeleteAsync(ct);
                },
                [$"{Stamp(LegacyBase.AddMilliseconds(4))} DateTime2 0 7 0"]
            ),
            ["execute-delete-tagged-smalldatetime-condition-is-bound-by-value"] = new(
                (c, ct) =>
                {
                    var v = new Box<DateTime?>(SmallBase.AddSeconds(10));
                    return c
                        .Rows.TagWith("first tag" + (char)10 + "second tag")
                        .Where(x => x.Small == v.Value)
                        .ExecuteDeleteAsync(ct);
                },
                [$"{Stamp(SmallBase.AddSeconds(10))} DateTime2 0 7 0"]
            ),
            // ---- ExecuteUpdate の UPDATE は SET と WHERE を見分けられないので、datetime・smalldatetime の値を変えない ----
            ["execute-update-datetime-values-are-left-alone"] = new(
                (c, ct) =>
                {
                    var set = new Box<DateTime?>(
                        LegacyBase.AddTicks(DateTimeEdges.LegacyWindowAfterReadBackTicks)
                    );
                    var where = new Box<DateTime?>(SmallBase.AddSeconds(10));
                    return c
                        .Rows.Where(x => x.Small == where.Value)
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.Legacy, set.Value), ct);
                },
                [
                    $"{Stamp(LegacyBase.AddTicks(DateTimeEdges.LegacyWindowAfterReadBackTicks))} DateTime 0 0 0",
                    $"{Stamp(SmallBase.AddSeconds(10))} DateTime 0 0 0",
                ]
            ),
            // ---- 値のプールの正本：Kind（Utc・Local）。判定は Kind を読まず、置き直した値も元の Kind のまま（SqlClient は Kind で送り方を変えない） ----
            ["datetime-utc-read-back-keeps-column-type-and-kind"] = new(
                Where<DateTime?>(
                    DateTime.SpecifyKind(LegacyBase.AddMilliseconds(3), DateTimeKind.Utc),
                    v => x => x.Legacy == v.Value
                ),
                [$"{Stamp(LegacyBase.AddMilliseconds(3))}(Utc) DateTime 0 0 0"],
                CanonTag(
                    "datetime-read-back-keeps-column-type",
                    "FitsDateTime は Kind を読まない：読み戻す値は Utc でも列の型のまま"
                )
            ),
            ["datetime-local-between-read-back-and-step-is-moved-keeping-kind"] = new(
                Where<DateTime?>(
                    DateTime.SpecifyKind(
                        LegacyBase.AddTicks(DateTimeEdges.LegacyWindowAfterReadBackTicks),
                        DateTimeKind.Local
                    ),
                    v => x => x.Legacy < v.Value
                ),
                [$"{Stamp(LegacyBase.AddMilliseconds(4))}(Local) DateTime2 0 7 0"],
                CanonTag(
                    "datetime-between-read-back-and-step-is-moved",
                    "BetweenDateTimeReadBacks は置き直した値に元の Kind を付ける"
                )
            ),
            ["smalldatetime-utc-whole-minute-keeps-column-type-and-kind"] = new(
                Where<DateTime?>(
                    DateTime.SpecifyKind(SmallBase, DateTimeKind.Utc),
                    v => x => x.Small == v.Value
                ),
                [$"{Stamp(SmallBase)}(Utc) DateTime 0 0 0"],
                CanonTag(
                    "smalldatetime-whole-minute-keeps-column-type",
                    "FitsSmallDateTime は Kind を読まない：分ちょうどは Utc でも列の型のまま"
                )
            ),
            ["smalldatetime-local-seconds-is-bound-by-value-keeping-kind"] = new(
                Where<DateTime?>(
                    DateTime.SpecifyKind(SmallBase.AddSeconds(10), DateTimeKind.Local),
                    v => x => x.Small == v.Value
                ),
                [$"{Stamp(SmallBase.AddSeconds(10))}(Local) DateTime2 0 7 0"],
                CanonTag(
                    "smalldatetime-seconds-is-bound-by-value",
                    "smalldatetime の置き直しは値のまま（元の Kind を保つ）"
                )
            ),
            // ---- 値のプールの正本：翌日の 1 tick 前 ----
            ["datetime-tick-before-next-day-is-moved-below-read-back"] = new(
                Where<DateTime?>(
                    DateTimeEdges.OneTickBefore(LegacyBase.Date.AddDays(1)),
                    v => x => x.Legacy < v.Value
                ),
                [$"{Stamp(new DateTime(2024, 1, 1, 23, 59, 59, 998))} DateTime2 0 7 0"],
                CanonTag(
                    "datetime-between-step-and-read-back-is-moved",
                    "BetweenDateTimeReadBacks の帯 7〜9（.9999999 は読み戻す .997 の 1 ms 後へ置き直す）"
                )
            ),
            ["smalldatetime-tick-before-next-day-is-bound-by-value"] = new(
                Where<DateTime?>(
                    DateTimeEdges.OneTickBefore(SmallBase.Date.AddDays(1)),
                    v => x => x.Small < v.Value
                ),
                [
                    $"{Stamp(DateTimeEdges.OneTickBefore(SmallBase.Date.AddDays(1)))} DateTime2 0 7 0",
                ],
                CanonTag(
                    "smalldatetime-seconds-is-bound-by-value",
                    "FitsSmallDateTime の分ちょうどの腕（その日の最後の tick は分ちょうどでない）"
                )
            ),
            // ---- 値のプールの正本：smalldatetime が分へ丸める境目（29.998 秒は切り下げ・30 秒は切り上げ）。判定は分ちょうどかだけで、どちらも値のまま datetime2 ----
            ["smalldatetime-29-998-seconds-is-bound-by-value"] = new(
                Where<DateTime?>(
                    SmallBase.AddTicks(29_998 * TimeSpan.TicksPerMillisecond),
                    v => x => x.Small == v.Value
                ),
                [
                    $"{Stamp(SmallBase.AddTicks(29_998 * TimeSpan.TicksPerMillisecond))} DateTime2 0 7 0",
                ],
                CanonTag(
                    "smalldatetime-seconds-is-bound-by-value",
                    "FitsSmallDateTime の分ちょうどの腕（29.998 秒は列が切り下げる側）"
                )
            ),
            ["smalldatetime-30-seconds-is-bound-by-value"] = new(
                Where<DateTime?>(SmallBase.AddSeconds(30), v => x => x.Small == v.Value),
                [$"{Stamp(SmallBase.AddSeconds(30))} DateTime2 0 7 0"],
                CanonTag(
                    "smalldatetime-seconds-is-bound-by-value",
                    "FitsSmallDateTime の分ちょうどの腕（30 秒は列が切り上げる側）"
                )
            ),
            // ---- 値のプールの正本：範囲の端ちょうどは列の型のまま（範囲の比較の境目の腕） ----
            ["datetime-range-min-keeps-column-type"] = new(
                Where<DateTime?>(ValueEdges.SqlDateTimeMin, v => x => x.Legacy == v.Value),
                [$"{Stamp(ValueEdges.SqlDateTimeMin)} DateTime 0 0 0"],
                CanonTag(
                    "datetime-before-min-is-bound-by-value",
                    "FitsDateTime の value >= DateTimeMin（範囲の最初ちょうど）"
                )
            ),
            ["datetime-range-max-keeps-column-type"] = new(
                Where<DateTime?>(ValueEdges.SqlDateTimeMax, v => x => x.Legacy == v.Value),
                [$"{Stamp(ValueEdges.SqlDateTimeMax)} DateTime 0 0 0"],
                CanonTag(
                    "datetime-past-max-is-moved",
                    "FitsDateTime の value <= DateTimeMax（範囲の最後ちょうど）"
                )
            ),
            ["smalldatetime-range-min-keeps-column-type"] = new(
                Where<DateTime?>(ValueEdges.SmallDateTimeMin, v => x => x.Small == v.Value),
                [$"{Stamp(ValueEdges.SmallDateTimeMin)} DateTime 0 0 0"],
                CanonTag(
                    "smalldatetime-whole-minute-keeps-column-type",
                    "FitsSmallDateTime の value >= SmallDateTimeMin（範囲の最初ちょうど）"
                )
            ),
            ["smalldatetime-range-max-keeps-column-type"] = new(
                Where<DateTime?>(ValueEdges.SmallDateTimeMax, v => x => x.Small == v.Value),
                [$"{Stamp(ValueEdges.SmallDateTimeMax)} DateTime 0 0 0"],
                CanonTag(
                    "smalldatetime-past-max-is-bound-by-value",
                    "FitsSmallDateTime の value <= SmallDateTimeMax（範囲の最後ちょうど）"
                )
            ),
            ["decimal-column-range-max-keeps-column-type"] = new(
                Where(99999999.99m, v => x => x.Amount == v.Value),
                ["99999999.99 Decimal 10 2 0"],
                CanonTag(
                    "decimal-beyond-precision-is-bound-by-value",
                    "特性の固定：FitsDecimal の整数部の桁の境目（decimal(10,2) の最大）。束縛し直しても SqlParameter が値から精度とスケールを決め直すので、束縛し直したかは出力に出ない"
                )
            ),
            ["decimal-column-range-min-keeps-column-type"] = new(
                Where(-99999999.99m, v => x => x.Amount == v.Value),
                ["-99999999.99 Decimal 10 2 0"],
                CanonTag(
                    "decimal-beyond-precision-is-bound-by-value",
                    "特性の固定：FitsDecimal の Math.Abs の腕（decimal(10,2) の最小）。束縛し直しても SqlParameter が値から精度とスケールを決め直すので、束縛し直したかは出力に出ない（Math.Abs を外す mutation は赤にならない）"
                )
            ),
            // ---- m6-json-collection：1 本の JSON のパラメータで送る値の並び（OPENJSON の WITH の型）。列の型に入らない要素を JSON から外し、WITH の型は列の型のまま（Unicode でない列の ASCII の外の文字だけ nvarchar へ） ----
            ["json-decimal-fitting-list-keeps-with-type"] = new(
                Where(
                    new List<decimal> { 1.23m, -99999999.99m },
                    v => x => EF.Parameter(v.Value).Contains(x.Amount)
                ),
                [Json("[1.23,-99999999.99]")],
                JsonTag,
                OpenJsonColumnType: "decimal(10,2)"
            ),
            ["json-decimal-beyond-scale-element-is-dropped"] = new(
                Where(
                    new List<decimal> { 1.23m, 1.234m },
                    v => x => EF.Parameter(v.Value).Contains(x.Amount)
                ),
                [Json("[1.23]")],
                JsonTag,
                OpenJsonColumnType: "decimal(10,2)"
            ),
            ["json-decimal-beyond-precision-leaves-empty-list"] = new(
                Where(
                    new List<decimal> { 123456789.5m },
                    v => x => EF.Parameter(v.Value).Contains(x.Amount)
                ),
                [Json("[]")],
                JsonTag,
                OpenJsonColumnType: "decimal(10,2)"
            ),
            ["json-money-fitting-list-keeps-with-type"] = new(
                Where(
                    new List<decimal?> { 1.2345m, 922337203685477.5807m },
                    v => x => EF.Parameter(v.Value).Contains(x.Price)
                ),
                [Json("[1.2345,922337203685477.5807]")],
                JsonTag,
                OpenJsonColumnType: "money"
            ),
            ["json-money-beyond-scale-leaves-empty-list"] = new(
                Where(
                    new List<decimal?> { 1.23456m },
                    v => x => EF.Parameter(v.Value).Contains(x.Price)
                ),
                [Json("[]")],
                JsonTag,
                OpenJsonColumnType: "money"
            ),
            ["json-money-beyond-range-leaves-empty-list"] = new(
                Where(
                    new List<decimal?> { 922337203685477.5808m },
                    v => x => EF.Parameter(v.Value).Contains(x.Price)
                ),
                [Json("[]")],
                JsonTag,
                OpenJsonColumnType: "money"
            ),
            ["json-varchar-ascii-list-keeps-with-type"] = new(
                Where(
                    new List<string?> { "ABC", "x" },
                    v => x => EF.Parameter(v.Value).Contains(x.Code)
                ),
                [Json("[\"ABC\",\"x\"]")],
                JsonTag,
                OpenJsonColumnType: "varchar(20)"
            ),
            ["json-varchar-non-ascii-is-read-as-nvarchar"] = new(
                Where(
                    new List<string?> { "ABC", TextEdges.KanjiNihon },
                    v => x => EF.Parameter(v.Value).Contains(x.Code)
                ),
                [Json("[\"ABC\",\"\\u65E5\\u672C\"]")],
                JsonTag,
                OpenJsonColumnType: "nvarchar(20)"
            ),
            ["json-datetime-read-backs-keep-with-type"] = new(
                Where(
                    new List<DateTime?>
                    {
                        LegacyBase.AddMilliseconds(3),
                        LegacyBase.AddMilliseconds(7),
                    },
                    v => x => EF.Parameter(v.Value).Contains(x.Legacy)
                ),
                [Json("[\"2024-01-01T10:00:00.003\",\"2024-01-01T10:00:00.007\"]")],
                JsonTag,
                OpenJsonColumnType: "datetime"
            ),
            ["json-datetime-between-read-backs-element-is-dropped"] = new(
                Where(
                    new List<DateTime?>
                    {
                        LegacyBase.AddMilliseconds(3),
                        LegacyBase.AddTicks(DateTimeEdges.LegacyWindowAfterReadBackTicks),
                    },
                    v => x => EF.Parameter(v.Value).Contains(x.Legacy)
                ),
                [Json("[\"2024-01-01T10:00:00.003\"]")],
                JsonTag,
                OpenJsonColumnType: "datetime"
            ),
            ["json-smalldatetime-seconds-leaves-empty-list"] = new(
                Where(
                    new List<DateTime?> { SmallBase.AddSeconds(10) },
                    v => x => EF.Parameter(v.Value).Contains(x.Small)
                ),
                [Json("[]")],
                JsonTag,
                OpenJsonColumnType: "smalldatetime"
            ),
            ["json-configured-parameter-mode-datetime-leaves-empty-list"] = new(
                Where(
                    new List<DateTime?>
                    {
                        LegacyBase.AddTicks(DateTimeEdges.LegacyWindowAfterReadBackTicks),
                    },
                    v => x => v.Value.Contains(x.Legacy)
                ),
                [Json("[]")],
                JsonTag,
                OpenJsonColumnType: "datetime",
                ParameterizedCollections: true
            ),
            ["json-configured-parameter-mode-decimal-fitting-keeps-with-type"] = new(
                Where(new List<decimal> { 1.23m }, v => x => v.Value.Contains(x.Amount)),
                [Json("[1.23]")],
                JsonTag,
                OpenJsonColumnType: "decimal(10,2)",
                ParameterizedCollections: true
            ),
            ["json-decimal-not-in-all-elements-dropped-leaves-empty-list"] = new(
                Where(
                    new List<decimal> { 1.234m, 123456789.5m },
                    v => x => !EF.Parameter(v.Value).Contains(x.Amount)
                ),
                [Json("[]")],
                JsonTag,
                OpenJsonColumnType: "decimal(10,2)"
            ),
            // ---- null を含む並びを DbContext へ直接書いた形：EF Core は null を外した並びを WITH の無い OPENJSON で送り、インターセプターは
            //      列の型を読めないので要素を変えない（Query() の条件は実行器の SqlServerParameterListNulls が先に null を外す。直接の入口の既知の割り切りは
            //      docs/code-generation-backends.md「EF Core mode (GenerateEfCoreRepositories)」） ----
            ["json-money-not-in-with-null-on-dbcontext-left-unchanged"] = new(
                Where(
                    new List<decimal?> { null, 1.23456m, 1.23m },
                    v => x => !EF.Parameter(v.Value).Contains(x.Price)
                ),
                [Json("[1.23456,1.23]")],
                JsonTag
            ),
            ["json-datetime-in-with-null-on-dbcontext-left-unchanged"] = new(
                Where(
                    new List<DateTime?>
                    {
                        null,
                        LegacyBase.AddTicks(DateTimeEdges.LegacyWindowAfterReadBackTicks),
                    },
                    v => x => EF.Parameter(v.Value).Contains(x.Legacy)
                ),
                [Json("[\"2024-01-01T10:00:00.0031\"]")],
                JsonTag
            ),
            // ---- 時差の腕：EF Core は Local の値を時差つき・Utc の値を Z つきで JSON に書き、OPENJSON は datetime・smalldatetime へ変換できない。
            //      C# は時刻だけを比べるので、入る要素は時差を外した時刻へ書き直す ----
            ["json-datetime-local-read-back-is-written-without-offset"] = new(
                Where(
                    new List<DateTime?>
                    {
                        DateTime.SpecifyKind(LegacyBase.AddMilliseconds(3), DateTimeKind.Local),
                        DateTime.SpecifyKind(
                            LegacyBase.AddTicks(DateTimeEdges.LegacyWindowAfterReadBackTicks),
                            DateTimeKind.Local
                        ),
                    },
                    v => x => EF.Parameter(v.Value).Contains(x.Legacy)
                ),
                [Json("[\"2024-01-01T10:00:00.003\"]")],
                JsonTag,
                OpenJsonColumnType: "datetime"
            ),
            ["json-smalldatetime-utc-whole-minute-is-written-without-z"] = new(
                Where(
                    new List<DateTime?> { DateTime.SpecifyKind(SmallBase, DateTimeKind.Utc) },
                    v => x => EF.Parameter(v.Value).Contains(x.Small)
                ),
                [Json("[\"2024-01-01T10:00:00\"]")],
                JsonTag,
                OpenJsonColumnType: "smalldatetime"
            ),
            // ---- 長さの腕：型の長さより長い文字列は、どの行とも等しくないので外す（Unicode でない列も Unicode の列も） ----
            ["json-varchar-longer-than-column-element-is-dropped"] = new(
                Where(
                    new List<string?> { "ABC", LongerThan(20) },
                    v => x => EF.Parameter(v.Value).Contains(x.Code)
                ),
                [Json("[\"ABC\"]")],
                JsonTag,
                OpenJsonColumnType: "varchar(20)"
            ),
            ["json-char-longer-than-column-leaves-empty-list"] = new(
                Where(
                    new List<string?> { LongerThan(4) },
                    v => x => EF.Parameter(v.Value).Contains(x.Fixed)
                ),
                [Json("[]")],
                JsonTag,
                OpenJsonColumnType: "varchar(4)"
            ),
            ["json-nvarchar-longer-than-column-element-is-dropped"] = new(
                Where(
                    new List<string?> { TextEdges.KanjiNihon, LongerThan(10) },
                    v => x => EF.Parameter(v.Value).Contains(x.Label)
                ),
                [Json("[\"\\u65E5\\u672C\"]")],
                JsonTag,
                OpenJsonColumnType: "nvarchar(10)"
            ),
            ["json-varchar-non-ascii-kept-and-longer-dropped-is-read-as-nvarchar"] = new(
                Where(
                    new List<string?> { TextEdges.KanjiNihon, LongerThan(20) },
                    v => x => EF.Parameter(v.Value).Contains(x.Code)
                ),
                [Json("[\"\\u65E5\\u672C\"]")],
                JsonTag,
                OpenJsonColumnType: "nvarchar(20)"
            ),
            // ---- 1 つの値の並びの長さの腕は要らない：EF Core は列より長い値の長さを型の上限（varchar は 8000）にして送るので、SqlClient が切り詰めない ----
            ["varchar-longer-than-column-is-sent-whole"] = new(
                Where(LongerThan(20), v => x => x.Code == v.Value),
                [$"{LongerThan(20)} AnsiString 0 0 8000"],
                JsonTag
            ),
            // ---- UPDATE のコマンドの値の並びも、IN の形で読む並びなら要素を外す（WHERE の IN） ----
            ["json-execute-update-datetime-list-drops-element"] = new(
                (c, ct) =>
                {
                    var v = new Box<List<DateTime?>>([
                        LegacyBase.AddMilliseconds(3),
                        LegacyBase.AddTicks(DateTimeEdges.LegacyWindowAfterReadBackTicks),
                    ]);
                    return c
                        .Rows.Where(x => EF.Parameter(v.Value).Contains(x.Legacy))
                        .ExecuteUpdateAsync(
                            s => s.SetProperty(x => x.Quantity, x => x.Quantity),
                            ct
                        );
                },
                [Json("[\"2024-01-01T10:00:00.003\"]")],
                JsonTag,
                OpenJsonColumnType: "datetime"
            ),
            // ---- m6api-a2-json-value-read（API レビューの指摘 #5）：IN でない形（EXISTS・COUNT・MAX・WHERE の付いた IN・同じ並びを IN とほかの句で読む）は要素の値を
            //      比べるので、列の型に入らない要素を外すと答えが変わる。クエリと ExecuteDelete のコマンドは名指しで断り、UPDATE のコマンドは
            //      EF Core の送るまま（SET と WHERE を分けられない）。入る要素だけの並びは変えない ----
            ["json-decimal-any-greater-beyond-scale-is-refused"] = new(
                Where(
                    new List<decimal> { 1.23m, 1.234m },
                    v => x => EF.Parameter(v.Value).Any(e => e > x.Amount)
                ),
                [],
                ValueReadTag,
                Refused: true
            ),
            ["json-decimal-all-greater-beyond-precision-is-refused"] = new(
                Where(
                    new List<decimal> { 1.23m, 123456789.5m },
                    v => x => EF.Parameter(v.Value).All(e => e > x.Amount)
                ),
                [],
                ValueReadTag,
                Refused: true
            ),
            ["json-decimal-count-beyond-scale-is-refused"] = new(
                Where(
                    new List<decimal> { 1.234m },
                    v => x => EF.Parameter(v.Value).Count(e => e > x.Amount) > 0
                ),
                [],
                ValueReadTag,
                Refused: true
            ),
            ["json-decimal-max-beyond-scale-is-refused"] = new(
                Where(
                    new List<decimal> { 1.23m, 1.234m },
                    v => x => EF.Parameter(v.Value).Max() > x.Amount
                ),
                [],
                ValueReadTag,
                Refused: true
            ),
            ["json-decimal-in-and-any-same-list-is-refused"] = new(
                Where(
                    new List<decimal> { 1.23m, 1.234m },
                    v =>
                        x =>
                            EF.Parameter(v.Value).Contains(x.Amount)
                            || EF.Parameter(v.Value).Any(e => e > x.Amount)
                ),
                [],
                ValueReadTag,
                Refused: true
            ),
            ["json-decimal-where-contains-beyond-scale-is-refused"] = new(
                Where(
                    new List<decimal> { 1.23m, 1.234m },
                    v => x => EF.Parameter(v.Value).Where(e => e >= x.Amount).Contains(x.Amount)
                ),
                [],
                ValueReadTag,
                Refused: true
            ),
            ["json-varchar-any-column-contains-longer-than-column-is-refused"] = new(
                Where(
                    new List<string?> { "ABC", LongerThan(20) },
                    v => x => EF.Parameter(v.Value).Any(e => x.Code!.Contains(e!))
                ),
                [],
                ValueReadTag,
                Refused: true
            ),
            ["json-decimal-any-greater-fitting-list-keeps-with-type"] = new(
                Where(
                    new List<decimal> { 1.23m, -99999999.99m },
                    v => x => EF.Parameter(v.Value).Any(e => e > x.Amount)
                ),
                [Json("[1.23,-99999999.99]")],
                ValueReadTag,
                OpenJsonColumnType: "decimal(10,2)"
            ),
            ["json-datetime-any-local-read-back-is-written-without-offset"] = new(
                Where(
                    new List<DateTime?>
                    {
                        DateTime.SpecifyKind(LegacyBase.AddMilliseconds(3), DateTimeKind.Local),
                    },
                    v => x => EF.Parameter(v.Value).Any(e => e > x.Legacy)
                ),
                [Json("[\"2024-01-01T10:00:00.003\"]")],
                ValueReadTag,
                OpenJsonColumnType: "datetime"
            ),
            ["json-execute-delete-decimal-any-beyond-scale-is-refused"] = new(
                (c, ct) =>
                {
                    var v = new Box<List<decimal>>([1.23m, 1.234m]);
                    return c
                        .Rows.Where(x => EF.Parameter(v.Value).Any(e => e > x.Amount))
                        .ExecuteDeleteAsync(ct);
                },
                [],
                ValueReadTag,
                Refused: true
            ),
            ["json-execute-update-decimal-any-beyond-scale-is-kept"] = new(
                (c, ct) =>
                {
                    var v = new Box<List<decimal>>([1.23m, 1.234m]);
                    return c
                        .Rows.Where(x => EF.Parameter(v.Value).Any(e => e > x.Amount))
                        .ExecuteUpdateAsync(
                            s => s.SetProperty(x => x.Quantity, x => x.Quantity),
                            ct
                        );
                },
                [Json("[1.23,1.234]")],
                ValueReadTag,
                OpenJsonColumnType: "decimal(10,2)"
            ),
            // ---- m6-json-collection の暦の端（API レビューの指摘 #6）：暦の最初と最後の時間の要素は、機械の時間帯に依らず時刻として読む（時差の無い値を機械の時間帯で
            //      読むと、UTC より進んだ機械で暦の最初の時間が・遅れた機械で最後の時間が読めず要素が残り、OPENJSON の datetime の変換で断られる。
            //      最初の時間は datetime に入らないので外れ、最後の 23 時は入るので時差を外した時刻で残る。J4：最初の行は JST の開発機でだけ赤） ----
            ["json-datetime-calendar-first-unspecified-leaves-empty-list"] = new(
                Where(
                    new List<DateTime?> { new DateTime(DateTimeEdges.CalendarFirstYear, 1, 1) },
                    v => x => EF.Parameter(v.Value).Contains(x.Legacy)
                ),
                [Json("[]")],
                JsonTag,
                OpenJsonColumnType: "datetime"
            ),
            ["json-datetime-calendar-first-local-leaves-empty-list"] = new(
                Where(
                    new List<DateTime?>
                    {
                        DateTime.SpecifyKind(
                            new DateTime(DateTimeEdges.CalendarFirstYear, 1, 1, 3, 0, 0),
                            DateTimeKind.Local
                        ),
                    },
                    v => x => EF.Parameter(v.Value).Contains(x.Legacy)
                ),
                [Json("[]")],
                JsonTag,
                OpenJsonColumnType: "datetime"
            ),
            ["json-datetime-calendar-first-utc-leaves-empty-list"] = new(
                Where(
                    new List<DateTime?>
                    {
                        DateTime.SpecifyKind(
                            new DateTime(DateTimeEdges.CalendarFirstYear, 1, 1),
                            DateTimeKind.Utc
                        ),
                    },
                    v => x => EF.Parameter(v.Value).Contains(x.Legacy)
                ),
                [Json("[]")],
                JsonTag,
                OpenJsonColumnType: "datetime"
            ),
            ["json-datetime-calendar-last-unspecified-is-kept-as-clock-time"] = new(
                Where(
                    new List<DateTime?>
                    {
                        new DateTime(DateTimeEdges.CalendarLastYear, 12, 31, 23, 0, 0),
                    },
                    v => x => EF.Parameter(v.Value).Contains(x.Legacy)
                ),
                [Json("[\"9999-12-31T23:00:00\"]")],
                JsonTag,
                OpenJsonColumnType: "datetime"
            ),
            ["json-datetime-calendar-last-local-is-kept-as-clock-time"] = new(
                Where(
                    new List<DateTime?>
                    {
                        DateTime.SpecifyKind(
                            new DateTime(DateTimeEdges.CalendarLastYear, 12, 31, 23, 0, 0),
                            DateTimeKind.Local
                        ),
                    },
                    v => x => EF.Parameter(v.Value).Contains(x.Legacy)
                ),
                [Json("[\"9999-12-31T23:00:00\"]")],
                JsonTag,
                OpenJsonColumnType: "datetime"
            ),
            ["json-datetime-calendar-last-utc-is-kept-as-clock-time"] = new(
                Where(
                    new List<DateTime?>
                    {
                        DateTime.SpecifyKind(
                            new DateTime(DateTimeEdges.CalendarLastYear, 12, 31, 23, 0, 0),
                            DateTimeKind.Utc
                        ),
                    },
                    v => x => EF.Parameter(v.Value).Contains(x.Legacy)
                ),
                [Json("[\"9999-12-31T23:00:00\"]")],
                JsonTag,
                OpenJsonColumnType: "datetime"
            ),
            // ---- m6-json-collection の長い型（API レビューの指摘 #9）：Unicode でない列の並びを Unicode へ広げるとき、nvarchar(n)・nchar(n) は 4000 までなので、長さが
            //      4000 を超える型は nvarchar(max) で読む（4000 ちょうどと max は対照、ASCII だけの並びは広げない） ----
            ["json-varchar4000-non-ascii-is-read-as-nvarchar4000"] = new(
                Where(
                    new List<string?> { TextEdges.KanjiNihon },
                    v => x => EF.Parameter(v.Value).Contains(x.Ansi4000)
                ),
                [Json("[\"\\u65E5\\u672C\"]")],
                JsonTag,
                OpenJsonColumnType: "nvarchar(4000)"
            ),
            ["json-varchar4001-non-ascii-is-read-as-nvarchar-max"] = new(
                Where(
                    new List<string?> { TextEdges.KanjiNihon },
                    v => x => EF.Parameter(v.Value).Contains(x.Ansi4001)
                ),
                [Json("[\"\\u65E5\\u672C\"]")],
                JsonTag,
                OpenJsonColumnType: "nvarchar(max)"
            ),
            ["json-varchar8000-non-ascii-is-read-as-nvarchar-max"] = new(
                Where(
                    new List<string?> { TextEdges.KanjiNihon },
                    v => x => EF.Parameter(v.Value).Contains(x.Ansi8000)
                ),
                [Json("[\"\\u65E5\\u672C\"]")],
                JsonTag,
                OpenJsonColumnType: "nvarchar(max)"
            ),
            ["json-char5000-non-ascii-is-read-as-nvarchar-max"] = new(
                Where(
                    new List<string?> { TextEdges.KanjiNihon },
                    v => x => EF.Parameter(v.Value).Contains(x.AnsiFixed5000)
                ),
                [Json("[\"\\u65E5\\u672C\"]")],
                JsonTag,
                OpenJsonColumnType: "nvarchar(max)"
            ),
            ["json-varchar-max-non-ascii-is-read-as-nvarchar-max"] = new(
                Where(
                    new List<string?> { TextEdges.KanjiNihon },
                    v => x => EF.Parameter(v.Value).Contains(x.AnsiMax)
                ),
                [Json("[\"\\u65E5\\u672C\"]")],
                JsonTag,
                OpenJsonColumnType: "nvarchar(max)"
            ),
            ["json-varchar4001-ascii-keeps-with-type"] = new(
                Where(
                    new List<string?> { "ABC" },
                    v => x => EF.Parameter(v.Value).Contains(x.Ansi4001)
                ),
                [Json("[\"ABC\"]")],
                JsonTag,
                OpenJsonColumnType: "varchar(4001)"
            ),
            // ---- SaveChanges のコマンドは変えない（列に入らない値は今までどおり列の型で送る） ----
            ["save-changes-is-left-alone"] = new(
                async (c, ct) =>
                {
                    c.Rows.Add(
                        new ProbeRow
                        {
                            Id = 1,
                            Amount = 1.234m,
                            Code = TextEdges.KanjiNihon,
                        }
                    );

                    try
                    {
                        await c.SaveChangesAsync(ct);
                    }
                    catch (DbUpdateException)
                    {
                        // 記録役は空の結果を返すので、行数の照合で失敗してよい（見るのは記録したパラメータだけ）
                    }
                },
                ["1 Int64 0 0 0", "1.234 Decimal 10 2 0", "日本 AnsiString 0 0 20", "0 Int32 0 0 0"]
            ),
        };

    /// <summary>JSON で送る値の並びの行の札（台帳の項目 m6-json-collection）</summary>
    private static RowTag JsonTag => RowTag.Ledger("m6-json-collection");

    /// <summary>IN でない形で読む JSON の並びの行の札（台帳の項目 m6api-a2-json-value-read）</summary>
    private static RowTag ValueReadTag => RowTag.Ledger("m6api-a2-json-value-read");

    /// <summary>JSON で送る値の並びのパラメータの期待（EF Core が nvarchar(4000) で送る JSON の文字列。WITH の型を変えても値と型は変えない）</summary>
    /// <param name="json">JSON の文字列</param>
    private static string Json(string json) => $"{json} String 0 0 4000";

    /// <summary>長さ n の列に入らない、n + 1 文字の ASCII の文字列（長さの腕の値）</summary>
    /// <param name="length">列の長さ</param>
    private static string LongerThan(int length) => new('A', length + 1);

    /// <summary>値のプールの正本で足した行の札（種別は既存の水準の対照。どの判定の腕かを理由に書く）</summary>
    private static RowTag CanonTag(string controlOf, string arm) =>
        RowTag.Control(
            controlOf,
            $"値のプールの正本（決定 value-pool-canon-phase3-decisions）：{arm}"
        );

    /// <summary>datetime の列 legacy と比べる値の基準（ミリ秒の 0・3・7 が読み戻す値。<see cref="Rows"/> の初期化より前に読まれるのでプロパティにする）</summary>
    private static DateTime LegacyBase => new(2024, 1, 1, 10, 0, 0);

    /// <summary>smalldatetime の列 small と比べる値の基準（分ちょうど）</summary>
    private static DateTime SmallBase => new(2024, 1, 1, 10, 0, 0);

    /// <summary>日時を tick まで書く（<see cref="Describe"/> と同じ書式）</summary>
    private static string Stamp(DateTime value) =>
        value.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture);

    /// <summary>値を閉包のフィールドから読む述語で、一覧を読む操作を作る</summary>
    private static Func<ProbeContext, CancellationToken, Task> Where<T>(
        T value,
        Func<Box<T>, Expression<Func<ProbeRow, bool>>> predicate
    ) => (c, ct) => c.Rows.Where(predicate(new Box<T>(value))).ToListAsync(ct);

    /// <summary>閉包の代わり（EF Core はフィールドの値をパラメータにする）</summary>
    private sealed class Box<T>(T value)
    {
        public readonly T Value = value;
    }

    /// <summary>表の行の Id</summary>
    public static TheoryData<string> Ids() => [.. Rows.Keys];

    [Theory(
        DisplayName = "SQL Server のクエリのパラメータは、値が列の型に入らないときだけ値の型で束縛する"
    )]
    [MemberData(nameof(Ids))]
    public async Task Parameters_AreRetypedOnlyWhenTheValueDoesNotFit(string id)
    {
        var row = Rows[id];
        var recorder = new CommandRecorder();
        await using var context = new ProbeContext(
            OptionsFor(row, SqlServerQueryParameterInterceptor.Instance, recorder)
        );

        if (row.Refused)
        {
            var refusal = await FluentActions
                .Awaiting(() => row.Act(context, TestContext.Current.CancellationToken))
                .Should()
                .ThrowExactlyAsync<InvalidOperationException>();
            refusal.Which.Message.Should().Contain("OPENJSON(@").And.Contain("Pass only values");
            recorder.LastCommandText.Should().BeEmpty("断ったコマンドは記録役へ届かない");
            return;
        }

        await row.Act(context, TestContext.Current.CancellationToken);

        recorder.LastParameters.Should().Equal(row.Expected);
        OpenJsonTypes(recorder.LastCommandText)
            .Should()
            .Equal(
                row.OpenJsonColumnType is { } type ? [type] : [],
                "WITH の型は、Unicode でない列の並びが ASCII の外の文字を持つときだけ列の型から同じ長さの Unicode の型へ変える（{0}）",
                recorder.LastCommandText
            );
    }

    [Fact(DisplayName = "SQL Server でない接続のコマンドには触れない")]
    public void OtherConnection_IsLeftUntouched()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var command = connection.CreateCommand();
        var parameter = command.CreateParameter();
        parameter.DbType = DbType.AnsiString;
        parameter.Size = 20;
        parameter.Value = TextEdges.KanjiNihon;
        command.Parameters.Add(parameter);

        SqlServerQueryParameterInterceptor.Instance.ReaderExecuting(command, null!, default);

        Describe(parameter).Should().Be("日本 AnsiString 0 0 20");
    }

    /// <summary>行の構成の DbContext のオプション（接続は開かない）</summary>
    /// <param name="row">行</param>
    /// <param name="interceptors">インターセプター（並びのとおり）</param>
    /// <remarks>
    /// <para>
    /// 値の並びを 1 本のパラメータで送る構成の行は、クエリのキャッシュを行ごとに分ける。EF Core 10 は構成の違う DbContext でも
    /// 内部のサービスとコンパイル済みのクエリのキャッシュを共有し、同じ形の式は先にコンパイルした構成の SQL を使い回す
    /// （分けないと <c>datetime-in-list-judges-each-element</c> が JSON の 1 本で送られ、構成の行が既定の複数のパラメータで送られる）。
    /// </para>
    /// </remarks>
    private static DbContextOptions<ProbeContext> OptionsFor(
        InterceptRow row,
        params IInterceptor[] interceptors
    )
    {
        var builder = new DbContextOptionsBuilder<ProbeContext>()
            .UseSqlServer(
                "Server=unused;Database=unused;Integrated Security=true",
                sql =>
                {
                    if (row.ParameterizedCollections)
                    {
                        sql.UseParameterizedCollectionMode(ParameterTranslationMode.Parameter);
                    }
                }
            )
            .IgnoreServiceProviderCacheLimit()
            .AddInterceptors(interceptors);

        if (row.ParameterizedCollections)
        {
            builder.UseMemoryCache(
                new Microsoft.Extensions.Caching.Memory.MemoryCache(
                    new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()
                )
            );
        }

        return builder.Options;
    }

    /// <summary>コマンドの本文の <c>OPENJSON(@名前) WITH ([value] 型 '$')</c> の型（現れる順）</summary>
    /// <param name="commandText">コマンドの本文</param>
    private static IEnumerable<string> OpenJsonTypes(string commandText) =>
        OpenJsonWith.Matches(commandText).Select(match => match.Groups["type"].Value.Trim());

    /// <summary>OPENJSON の WITH の値の列の型を読む正規表現</summary>
    private static readonly System.Text.RegularExpressions.Regex OpenJsonWith = new(
        @"OPENJSON\(@\w+\)\s+WITH\s+\(\[value\]\s+(?<type>[^']+?)\s+'\$'\)",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant
    );

    /// <summary>パラメータを「値 型 精度 スケール 長さ」で書く</summary>
    private static string Describe(DbParameter parameter) =>
        string.Join(
            ' ',
            parameter.Value is DateTime moment
                ? Stamp(moment)
                    + (moment.Kind == DateTimeKind.Unspecified ? "" : $"({moment.Kind})")
                : Convert.ToString(parameter.Value, CultureInfo.InvariantCulture),
            parameter.DbType,
            parameter.Precision.ToString(CultureInfo.InvariantCulture),
            parameter.Scale.ToString(CultureInfo.InvariantCulture),
            parameter.Size.ToString(CultureInfo.InvariantCulture)
        );

    /// <summary>生成の Fluent と同じ構成の行</summary>
    public sealed class ProbeRow
    {
        public long Id { get; set; }

        public decimal Amount { get; set; }

        public int Quantity { get; set; }

        public string? Code { get; set; }

        public string? Fixed { get; set; }

        public DateTime? Legacy { get; set; }

        public DateTime? Small { get; set; }

        public decimal? Price { get; set; }

        public string? Label { get; set; }

        public string? Ansi4000 { get; set; }

        public string? Ansi4001 { get; set; }

        public string? Ansi8000 { get; set; }

        public string? AnsiFixed5000 { get; set; }

        public string? AnsiMax { get; set; }
    }

    /// <summary>生成の Fluent と同じ構成の DbContext</summary>
    public sealed class ProbeContext(DbContextOptions<ProbeContext> options) : DbContext(options)
    {
        public DbSet<ProbeRow> Rows => Set<ProbeRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<ProbeRow>(entity =>
            {
                entity.ToTable("probes");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.Amount).HasColumnName("amount").HasPrecision(10, 2);
                entity.Property(e => e.Quantity).HasColumnName("quantity");
                entity
                    .Property(e => e.Code)
                    .HasColumnName("code")
                    .HasMaxLength(20)
                    .IsUnicode(false);
                entity
                    .Property(e => e.Fixed)
                    .HasColumnName("fixed")
                    .HasMaxLength(4)
                    .IsUnicode(false);
                entity.Property(e => e.Legacy).HasColumnName("legacy").HasColumnType("datetime");
                entity.Property(e => e.Small).HasColumnName("small").HasColumnType("smalldatetime");
                entity.Property(e => e.Price).HasColumnName("price").HasColumnType("money");
                entity.Property(e => e.Label).HasColumnName("label").HasMaxLength(10);
                entity
                    .Property(e => e.Ansi4000)
                    .HasColumnName("ansi4000")
                    .HasMaxLength(4000)
                    .IsUnicode(false);
                entity
                    .Property(e => e.Ansi4001)
                    .HasColumnName("ansi4001")
                    .HasMaxLength(4001)
                    .IsUnicode(false);
                entity
                    .Property(e => e.Ansi8000)
                    .HasColumnName("ansi8000")
                    .HasMaxLength(8000)
                    .IsUnicode(false);
                entity
                    .Property(e => e.AnsiFixed5000)
                    .HasColumnName("ansi_fixed5000")
                    .HasMaxLength(5000)
                    .IsFixedLength()
                    .IsUnicode(false);
                entity.Property(e => e.AnsiMax).HasColumnName("ansi_max").IsUnicode(false);
            });
    }

    /// <summary>
    /// 接続を開かずに、コマンドを実行せずに止める記録役（インターセプターの後ろに置き、直した後のパラメータを記録する）
    /// </summary>
    private sealed class CommandRecorder : DbCommandInterceptor, IDbConnectionInterceptor
    {
        /// <summary>最後に止めたコマンドの本文</summary>
        public string LastCommandText { get; private set; } = "";

        /// <summary>最後に止めたコマンドの、値が null でないパラメータ</summary>
        public IReadOnlyList<string> LastParameters { get; private set; } = [];

        public InterceptionResult ConnectionOpening(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result
        ) => InterceptionResult.Suppress();

        public ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(InterceptionResult.Suppress());

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            Record(command);
            return ValueTask.FromResult(
                InterceptionResult<DbDataReader>.SuppressWithResult(
                    new DataTable().CreateDataReader()
                )
            );
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            Record(command);
            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
        }

        /// <summary>最後に止めたコマンドの、値が null でないパラメータそのもの（値のプールの観測が読む）</summary>
        public IReadOnlyList<DbParameter> LastRaw { get; private set; } = [];

        private void Record(DbCommand command)
        {
            LastCommandText = command.CommandText;
            LastRaw =
            [
                .. command
                    .Parameters.Cast<DbParameter>()
                    .Where(parameter => parameter.Value is not (null or DBNull)),
            ];
            LastParameters = [.. LastRaw.Select(Describe)];
        }
    }

    /// <summary>
    /// 値のプールの観測：表の行の操作を、インターセプターを外して（直す前の値と型で）流し、コマンドのパラメータの値と、EF Core が比べる列から
    /// 決めた SqlParameter の型を列の相として読む（DB は使わない。値は変えない）
    /// </summary>
    /// <param name="ct">取り消し</param>
    internal static async Task<
        IReadOnlyList<TestSupport.ValuePools.ValueObservation>
    > ObserveValuesAsync(CancellationToken ct)
    {
        var observations = new List<TestSupport.ValuePools.ValueObservation>();

        foreach (var (id, row) in Rows)
        {
            var recorder = new CommandRecorder();
            await using var context = new ProbeContext(OptionsFor(row, recorder));
            await row.Act(context, ct);

            observations.AddRange(
                recorder.LastRaw.Select(parameter => new TestSupport.ValuePools.ValueObservation(
                    parameter.Value,
                    TestSupport.ValuePools.ValueColumn.FromSqlType(SqlTypeOf(parameter)),
                    $"行 {id}"
                ))
            );
        }

        return observations;
    }

    /// <summary>EF Core が比べる列から決めた SqlParameter の型を、宣言の型の名前で書く</summary>
    private static string SqlTypeOf(DbParameter parameter)
    {
        var sql = (Microsoft.Data.SqlClient.SqlParameter)parameter;
        var size = sql.Size < 0 ? "max" : sql.Size.ToString(CultureInfo.InvariantCulture);

        return sql.SqlDbType switch
        {
            SqlDbType.Decimal => string.Create(
                CultureInfo.InvariantCulture,
                $"decimal({sql.Precision},{sql.Scale})"
            ),
            SqlDbType.VarChar => $"varchar({size})",
            SqlDbType.Char => $"char({size})",
            SqlDbType.NVarChar => $"nvarchar({size})",
            SqlDbType.NChar => $"nchar({size})",
            SqlDbType.DateTime2 => string.Create(
                CultureInfo.InvariantCulture,
                $"datetime2({sql.Scale})"
            ),
            _ => sql.SqlDbType.ToString().ToLowerInvariant(),
        };
    }
}
