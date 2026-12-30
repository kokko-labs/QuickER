using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>突き合わせで食い違っても赤にしない行の数の、範囲ごとの宣言</summary>
/// <remarks>
/// <para>
/// 赤にしない理由（<see cref="EditModelNotCompared"/>）は、当てた手から決まる大きな網なので、その中に別の覚え違いが混ざっても赤にならない。
/// 列はどれも決まった手の並びで、数は毎回同じなので、数を宣言して、増えても減っても赤にする。
/// </para>
/// <para>
/// 書き直すのは、列を足したときと、覚え方を直したとき。先に、増えた行・減った行がその変更で説明できるかを確かめる。
/// </para>
/// </remarks>
internal static class EditModelNotComparedCounts
{
    /// <summary>範囲ごとの数（書いていない範囲は、どの理由も 0）</summary>
    private static readonly IReadOnlyDictionary<string, Counts> Declared = new Dictionary<
        string,
        Counts
    >(StringComparer.Ordinal)
    {
        ["EditModelAccepts/customer"] = new(Asserted: 264, UnknownParent: 6, Waiting: 96),
        ["EditModelAccepts/customer-childless"] = new(Asserted: 18, UnknownParent: 3),
        ["EditModelAccepts/customer-with-profile"] = new(Asserted: 56, Waiting: 16),
        ["EditModelAccepts/order"] = new(Asserted: 168, UnknownParent: 28, Waiting: 48),
        ["EditModelAccepts/profile"] = new(Asserted: 4, Waiting: 2),
        ["EditModelAways/new-order"] = new(Asserted: 238),
        ["EditModelAways/order"] = new(Asserted: 183, UnknownParent: 3),
        ["EditModelAways/root"] = new(Asserted: 399, UnknownParent: 54),
        ["EditModelAways/self-reference"] = new(Asserted: 146, UnknownParent: 2),
        ["EditModelMoves/line"] = new(Waiting: 1797),
        ["EditModelMoves/order"] = new(Waiting: 372),
        ["EditModelMoves/order-with-lines"] = new(Waiting: 564),
        ["EditModelMoves/profile"] = new(Waiting: 30),
        ["EditModelMoves/self-reference"] = new(Waiting: 2325),
        ["EditModelOps/order-new"] = new(UnknownParent: 208),
        ["EditModelOps/order-saved"] = new(UnknownParent: 364),
        ["EditModelOps/profile-saved"] = new(SkippedSingle: 828),
        ["EditModelPlaces/line"] = new(Asserted: 36),
        ["EditModelPlaces/loaded"] = new(Asserted: 56, UnknownParent: 15123),
        ["EditModelPlaces/new-order"] = new(UnknownParent: 1776),
        ["EditModelPlaces/order"] = new(Asserted: 36),
        ["EditModelPlaces/profile"] = new(Asserted: 56, UnknownParent: 280),
        ["EditModelPlaces/root"] = new(Asserted: 120),
    };

    /// <summary>宣言のある範囲</summary>
    public static IEnumerable<string> Scopes => Declared.Keys;

    /// <summary>宣言と違えば、両方の数（同じなら null）</summary>
    /// <param name="scope">範囲</param>
    /// <param name="actual">流した結果</param>
    public static string? Mismatch(string scope, EditModelStoredRowCounts actual)
    {
        var declared = Declared.GetValueOrDefault(scope) ?? new Counts();
        var counted = new Counts(
            Asserted: actual[EditModelNotCompared.Asserted],
            UnknownParent: actual[EditModelNotCompared.UnknownParent],
            Waiting: actual[EditModelNotCompared.Waiting],
            SkippedSingle: actual[EditModelNotCompared.SkippedSingle]
        );
        return counted == declared
            ? null
            : string.Create(
                CultureInfo.InvariantCulture,
                $"{scope}: 店との食い違いを赤にしなかった行の数が宣言と違う（宣言 {declared}・実際 {counted}）"
            );
    }

    /// <summary>理由ごとの数</summary>
    private sealed record Counts(
        int Asserted = 0,
        int UnknownParent = 0,
        int Waiting = 0,
        int SkippedSingle = 0
    );
}
