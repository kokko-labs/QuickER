using System;
using System.Collections.Generic;

namespace QuickER.Provider.Oracle;

/// <summary>
/// Oracle が外部キーを張ったまま片方の端の列を変える文で、両端の型の組を受けるかの答え（<see cref="SyncDialectCapabilities.IncompatibleForeignKeyTypeVerdict"/> の宣言）
/// </summary>
/// <remarks>
/// <para>
/// 出典はコンテナでの実測（外部キーを張ったまま片方の端の型を変える文。断るときは ORA-02267）で、測った組と答えは
/// <c>SyncPlanFuzzOracleTests.OracleVerdictCases</c> の行として実 DB で毎回確かめ直す（<c>OracleSyncPlanFuzzTests.ForeignKeyTypeVerdicts_HoldOnRealDatabase</c>）。
/// 型は系統で見分け、同じ系統の組（精度・スケール・長さ・単位語・小数秒の桁・区間の桁だけが違う組）を受ける。違う系統の組は、測った向きの組だけを断るとみなし、
/// 測っていない向きの組と、測っていない系統を含む組は <see cref="ForeignKeyTypeVerdict.Unknown"/> とする。
/// </para>
/// <para>
/// NUMBER の系統は FLOAT を含む（Oracle が NUMBER として持つ）。DECIMAL・VARCHAR などの別名は、正規化で解けている。文字列は固定長（CHAR・NCHAR）と
/// 可変長（VARCHAR2・NVARCHAR2）の 2 系統で、N 付きの型と N の無い型の組は同じ系統に数える（外部キーの追加は ORA-02267 で断るが、
/// Oracle は列の変更で文字集合の違いを検査し直さない）。日時は DATE・TIMESTAMP・TIMESTAMP WITH TIME ZONE・TIMESTAMP WITH LOCAL TIME ZONE を別の系統に、
/// 区間は INTERVAL YEAR TO MONTH と INTERVAL DAY TO SECOND を別の系統に数える（括弧の後ろの語で見分ける）。
/// </para>
/// </remarks>
internal static class OracleForeignKeyTypes
{
    /// <summary>測って断ると分かった違う系統の組（子の系統・親の系統の向き）</summary>
    private static readonly HashSet<(Family Child, Family Parent)> MeasuredRefusals =
    [
        (Family.FixedString, Family.VariableString),
        (Family.VariableString, Family.FixedString),
        (Family.Number, Family.FixedString),
        (Family.FixedString, Family.Number),
        (Family.Number, Family.VariableString),
        (Family.VariableString, Family.Number),
        (Family.BinaryDouble, Family.Number),
        (Family.Number, Family.BinaryDouble),
        (Family.BinaryFloat, Family.Number),
        (Family.BinaryFloat, Family.BinaryDouble),
        (Family.BinaryDouble, Family.BinaryFloat),
        (Family.Date, Family.Timestamp),
        (Family.Timestamp, Family.Date),
        (Family.TimestampLtz, Family.Timestamp),
        (Family.Timestamp, Family.TimestampLtz),
        (Family.TimestampTz, Family.Timestamp),
        (Family.TimestampTz, Family.Date),
        (Family.Date, Family.TimestampLtz),
        (Family.Timestamp, Family.VariableString),
        (Family.VariableString, Family.Timestamp),
        (Family.IntervalYearToMonth, Family.IntervalDayToSecond),
        (Family.IntervalDayToSecond, Family.Number),
        (Family.Raw, Family.VariableString),
        (Family.VariableString, Family.Raw),
        (Family.FixedString, Family.Raw),
        (Family.Date, Family.VariableString),
        (Family.Number, Family.Date),
        (Family.Date, Family.Number),
        (Family.Rowid, Family.Urowid),
        (Family.Urowid, Family.Rowid),
        (Family.Rowid, Family.VariableString),
    ];

    /// <summary>測って受けると分かった同じ系統（精度・長さ・単位語などだけが違う組）</summary>
    private static readonly HashSet<Family> MeasuredSameFamilyAccepts =
    [
        Family.Number,
        Family.FixedString,
        Family.VariableString,
        Family.Timestamp,
        Family.TimestampLtz,
        Family.IntervalYearToMonth,
        Family.IntervalDayToSecond,
        Family.Raw,
    ];

    /// <summary>子の型と親の型の組を DB が受けるかの答え</summary>
    /// <param name="childType">子の列の型（<see cref="OracleTypeNotation.Normalize"/> を通した表記）</param>
    /// <param name="parentType">親の列の型（同上）</param>
    public static ForeignKeyTypeVerdict Verdict(string childType, string parentType)
    {
        var child = FamilyOf(childType);
        var parent = FamilyOf(parentType);

        if (child == Family.Unknown || parent == Family.Unknown)
        {
            return ForeignKeyTypeVerdict.Unknown;
        }

        if (child == parent)
        {
            return MeasuredSameFamilyAccepts.Contains(child)
                ? ForeignKeyTypeVerdict.Accepts
                : ForeignKeyTypeVerdict.Unknown;
        }

        return MeasuredRefusals.Contains((child, parent))
            ? ForeignKeyTypeVerdict.Refuses
            : ForeignKeyTypeVerdict.Unknown;
    }

    /// <summary>
    /// 子の型と親の型の違う組を、外部キーを足す文で DB が受けるかの答え（<see cref="SyncDialectCapabilities.DifferingForeignKeyTypesOnAddition"/> の宣言）
    /// </summary>
    /// <param name="childType">子の列の型（<see cref="OracleTypeNotation.Normalize"/> を通した表記）</param>
    /// <param name="parentType">親の列の型（同上）</param>
    /// <remarks>
    /// <para>
    /// 出典は 2026-12-30 のコンテナ（Oracle Free 23）での実測。<see cref="Verdict"/> と違う答えは 3 つ。
    /// </para>
    /// <list type="bullet">
    /// <item>N 付きの文字列の型と N の無い文字列の型の組は、固定長どうし・可変長どうしでも断る（ORA-02267）。</item>
    /// <item>
    /// 固定長どうし（CHAR どうし・NCHAR どうし）で長さか単位が違う組は、行のある表へも付くが、付けた後に、親と同じ値の子の行を断ることがある
    /// （ORA-02291。値を空白で埋めた長さのまま比べるため）。
    /// </item>
    /// <item>子が NUMBER で親が TIMESTAMP の組と、子が RAW で親が NUMBER の組は断る。</item>
    /// </list>
    /// </remarks>
    public static ForeignKeyAdditionVerdict OnAddition(string childType, string parentType)
    {
        var child = FamilyOf(childType);
        var parent = FamilyOf(parentType);

        if (child == parent && child is Family.FixedString or Family.VariableString)
        {
            return IsNational(childType) != IsNational(parentType)
                    ? ForeignKeyAdditionVerdict.Refuses
                : child == Family.FixedString ? ForeignKeyAdditionVerdict.RefusesLaterRows
                : ForeignKeyAdditionVerdict.Accepts;
        }

        if ((child, parent) is (Family.Number, Family.Timestamp) or (Family.Raw, Family.Number))
        {
            return ForeignKeyAdditionVerdict.Refuses;
        }

        return Verdict(childType, parentType) switch
        {
            ForeignKeyTypeVerdict.Accepts => ForeignKeyAdditionVerdict.Accepts,
            ForeignKeyTypeVerdict.Refuses => ForeignKeyAdditionVerdict.Refuses,
            _ => ForeignKeyAdditionVerdict.Unknown,
        };

        static bool IsNational(string type) =>
            type.TrimStart().StartsWith('N') || type.TrimStart().StartsWith('n');
    }

    /// <summary>型の系統（日時と区間は括弧の後ろの語まで、ほかは括弧より前の基本の名前で見分ける）</summary>
    private static Family FamilyOf(string type)
    {
        var text = string.Join(' ', type.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToUpperInvariant();

        if (text.StartsWith("TIMESTAMP", StringComparison.Ordinal))
        {
            return text.EndsWith(" WITH LOCAL TIME ZONE", StringComparison.Ordinal)
                    ? Family.TimestampLtz
                : text.EndsWith(" WITH TIME ZONE", StringComparison.Ordinal) ? Family.TimestampTz
                : text.Contains(" WITH ", StringComparison.Ordinal) ? Family.Unknown
                : Family.Timestamp;
        }

        if (text.StartsWith("INTERVAL ", StringComparison.Ordinal))
        {
            return text.Contains(" TO MONTH", StringComparison.Ordinal)
                && text.StartsWith("INTERVAL YEAR", StringComparison.Ordinal)
                    ? Family.IntervalYearToMonth
                : text.Contains(" TO SECOND", StringComparison.Ordinal)
                && text.StartsWith("INTERVAL DAY", StringComparison.Ordinal)
                    ? Family.IntervalDayToSecond
                : Family.Unknown;
        }

        var paren = text.IndexOf('(', StringComparison.Ordinal);
        var name = (paren < 0 ? text : text[..paren]).Trim();

        return name switch
        {
            "NUMBER" or "FLOAT" => Family.Number,
            "CHAR" or "NCHAR" => Family.FixedString,
            "VARCHAR2" or "NVARCHAR2" => Family.VariableString,
            "DATE" => Family.Date,
            "BINARY_FLOAT" => Family.BinaryFloat,
            "BINARY_DOUBLE" => Family.BinaryDouble,
            "RAW" => Family.Raw,
            "ROWID" => Family.Rowid,
            "UROWID" => Family.Urowid,
            _ => Family.Unknown,
        };
    }

    /// <summary>型の系統</summary>
    private enum Family
    {
        /// <summary>見分けない型</summary>
        Unknown,

        /// <summary>NUMBER</summary>
        Number,

        /// <summary>固定長の文字列</summary>
        FixedString,

        /// <summary>可変長の文字列</summary>
        VariableString,

        /// <summary>DATE</summary>
        Date,

        /// <summary>TIMESTAMP</summary>
        Timestamp,

        /// <summary>TIMESTAMP WITH TIME ZONE</summary>
        TimestampTz,

        /// <summary>TIMESTAMP WITH LOCAL TIME ZONE</summary>
        TimestampLtz,

        /// <summary>INTERVAL YEAR TO MONTH</summary>
        IntervalYearToMonth,

        /// <summary>INTERVAL DAY TO SECOND</summary>
        IntervalDayToSecond,

        /// <summary>BINARY_FLOAT</summary>
        BinaryFloat,

        /// <summary>BINARY_DOUBLE</summary>
        BinaryDouble,

        /// <summary>RAW</summary>
        Raw,

        /// <summary>ROWID</summary>
        Rowid,

        /// <summary>UROWID</summary>
        Urowid,
    }
}
