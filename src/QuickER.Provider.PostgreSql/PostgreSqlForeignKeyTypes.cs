namespace QuickER.Provider.PostgreSql;

/// <summary>
/// PostgreSQL が外部キーの両端に並べる型の組を受けるかの答え（<see cref="SyncDialectCapabilities.IncompatibleForeignKeyTypeVerdict"/> の宣言）
/// </summary>
/// <remarks>
/// <para>
/// 出典はコンテナでの実測（外部キーの追加と、外部キーを張ったまま片方の端の型を変える文。42804）。断るのは、数値と文字列の組・子が小数
/// （numeric / decimal）で親が整数・子が浮動小数点数で親が整数か小数の組。文字列どうし（char・varchar・text）と、子が整数か小数で親が小数か
/// 浮動小数点数の組は、外部キーの追加も張ったままの列の変更も受ける。
/// </para>
/// <para>
/// 測っていない型の系統（日時・バイト列・配列など。配列は <c>[]</c> を含む型）を含む組は <see cref="ForeignKeyTypeVerdict.Unknown"/> とする。
/// PostgreSQL は DDL をトランザクションで流すので、製品の計画ではこの宣言は読まれない。
/// </para>
/// </remarks>
internal static class PostgreSqlForeignKeyTypes
{
    /// <summary>子の型と親の型の組を DB が受けるかの答え</summary>
    /// <param name="childType">子の列の型（<see cref="PostgreSqlTypeNotation.Normalize"/> を通した表記）</param>
    /// <param name="parentType">親の列の型（同上）</param>
    public static ForeignKeyTypeVerdict Verdict(string childType, string parentType)
    {
        var child = FamilyOf(childType);
        var parent = FamilyOf(parentType);

        return (child, parent) switch
        {
            (Family.Unknown, _) or (_, Family.Unknown) => ForeignKeyTypeVerdict.Unknown,
            _ when (child == Family.String) != (parent == Family.String) =>
                ForeignKeyTypeVerdict.Refuses,
            (Family.Decimal, Family.Integer) => ForeignKeyTypeVerdict.Refuses,
            (Family.Float, Family.Integer or Family.Decimal) => ForeignKeyTypeVerdict.Refuses,
            _ => ForeignKeyTypeVerdict.Accepts,
        };
    }

    /// <summary>
    /// 子の型と親の型の違う組を、外部キーを足す文で DB が受けるかの答え（<see cref="SyncDialectCapabilities.DifferingForeignKeyTypesOnAddition"/> の宣言）
    /// </summary>
    /// <param name="childType">子の列の型（<see cref="PostgreSqlTypeNotation.Normalize"/> を通した表記）</param>
    /// <param name="parentType">親の列の型（同上）</param>
    /// <remarks>
    /// 出典は 2026-12-30 のコンテナ（postgres:16）での実測。<see cref="Verdict"/> が言い切る組はその答えのまま。ほかに、日時・時刻・区間の精度の違い、
    /// <c>timestamp</c> と <c>timestamptz</c>・<c>date</c> と <c>timestamp</c>、子が <c>time</c> で親が時間帯つきの時刻の組、ビット列どうしを受け
    /// （どれも、親と同じ値の子の行が入る）、逆向きの時刻の組と、子が uuid で親が文字列の組を断る（42804）。
    /// </remarks>
    public static ForeignKeyAdditionVerdict OnAddition(string childType, string parentType)
    {
        switch (Verdict(childType, parentType))
        {
            case ForeignKeyTypeVerdict.Accepts:
                return ForeignKeyAdditionVerdict.Accepts;
            case ForeignKeyTypeVerdict.Refuses:
                return ForeignKeyAdditionVerdict.Refuses;
        }

        return (BaseNameOf(childType), BaseNameOf(parentType)) switch
        {

            ("timestamp" or "timestamptz", "timestamp" or "timestamptz")
            or
            ("date", "timestamp")
            or
            ("timestamp", "date")
            or
            ("time", "time" or "time with time zone")
            or
            ("interval", "interval")
            or ("bit" or "bit varying", "bit" or "bit varying") =>
                ForeignKeyAdditionVerdict.Accepts,
            ("time with time zone", "time") => ForeignKeyAdditionVerdict.Refuses,
            ("uuid", _) when FamilyOf(parentType) == Family.String =>
                ForeignKeyAdditionVerdict.Refuses,
            _ => ForeignKeyAdditionVerdict.Unknown,
        };
    }

    /// <summary>括弧の部分を除いた型の名前（<c>time(3) with time zone</c> は <c>time with time zone</c>。配列は <c>[]</c> が残り、どの名前にも一致しない）</summary>
    private static string BaseNameOf(string type)
    {
        var paren = type.IndexOf('(', System.StringComparison.Ordinal);
        var close = type.LastIndexOf(')');
        var name = paren < 0 || close < paren ? type : type[..paren] + type[(close + 1)..];

        return name.Trim().ToLowerInvariant();
    }

    /// <summary>型の系統（括弧より前の基本の名前で見分ける。別名は正規化で解けている）</summary>
    private static Family FamilyOf(string type)
    {
        if (type.Contains('[', System.StringComparison.Ordinal))
        {
            return Family.Unknown;
        }

        var paren = type.IndexOf('(', System.StringComparison.Ordinal);
        var name = (paren < 0 ? type : type[..paren]).Trim().ToLowerInvariant();

        return name switch
        {
            "smallint" or "integer" or "bigint" => Family.Integer,
            "numeric" => Family.Decimal,
            "real" or "double precision" => Family.Float,
            "char" or "bpchar" or "varchar" or "text" => Family.String,
            _ => Family.Unknown,
        };
    }

    /// <summary>型の系統</summary>
    private enum Family
    {
        /// <summary>測っていない型</summary>
        Unknown,

        /// <summary>整数</summary>
        Integer,

        /// <summary>小数</summary>
        Decimal,

        /// <summary>浮動小数点数</summary>
        Float,

        /// <summary>文字列</summary>
        String,
    }
}
