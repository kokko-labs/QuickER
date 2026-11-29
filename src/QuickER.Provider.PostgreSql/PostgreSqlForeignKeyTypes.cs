namespace QuickER.Provider.PostgreSql;

/// <summary>
/// PostgreSQL が外部キーの両端に並べるのを断る型の組（<see cref="SyncDialectCapabilities.RefusesIncompatibleForeignKeyTypes"/> の宣言）
/// </summary>
/// <remarks>
/// <para>
/// 出典はコンテナでの実測（外部キーの追加と、外部キーを張ったまま片方の端の型を変える文。42804）。断るのは、数値と文字列の組・子が小数
/// （numeric / decimal）で親が整数・子が浮動小数点数で親が整数か小数の組。文字列どうし（char・varchar・text）と、子が整数か小数で親が小数か
/// 浮動小数点数の組は、外部キーの追加も張ったままの列の変更も受ける。
/// </para>
/// <para>測っていない型の系統（日時・バイト列・配列など。配列は <c>[]</c> を含む型）を含む組は、断るとみなす（前寄せする側）。</para>
/// </remarks>
internal static class PostgreSqlForeignKeyTypes
{
    /// <summary>子の型と親の型の組を DB が断るか</summary>
    /// <param name="childType">子の列の型（<see cref="PostgreSqlTypeNotation.Normalize"/> を通した表記）</param>
    /// <param name="parentType">親の列の型（同上）</param>
    public static bool Refuses(string childType, string parentType)
    {
        var child = FamilyOf(childType);
        var parent = FamilyOf(parentType);

        return (child, parent) switch
        {
            (Family.Unknown, _) or (_, Family.Unknown) => true,
            _ when (child == Family.String) != (parent == Family.String) => true,
            (Family.Decimal, Family.Integer) => true,
            (Family.Float, Family.Integer or Family.Decimal) => true,
            _ => false,
        };
    }

    /// <summary>型の系統（括弧より前の基本の名前で見分ける）</summary>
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
            "smallint" or "integer" or "int" or "bigint" or "int2" or "int4" or "int8" =>
                Family.Integer,
            "numeric" or "decimal" => Family.Decimal,
            "real" or "double precision" or "float4" or "float8" or "float" => Family.Float,
            "char" or "character" or "bpchar" or "varchar" or "character varying" or "text" =>
                Family.String,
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
