namespace QuickER.Provider.Oracle;

/// <summary>
/// Oracle が外部キーの両端に並べるのを断る型の組（<see cref="SyncDialectCapabilities.RefusesIncompatibleForeignKeyTypes"/> の宣言）
/// </summary>
/// <remarks>
/// <para>
/// 出典はコンテナでの実測（外部キーを張ったまま片方の端の型を変える文と、外部キーの追加。ORA-02267）。断るのは、NUMBER の系統と文字列の組と、
/// 固定長（CHAR / NCHAR）と可変長（VARCHAR / VARCHAR2 / NVARCHAR2）の組。NUMBER の系統どうしは精度・スケールを問わず受け、CHAR の単位語の違いも受ける。
/// DECIMAL・NUMERIC・DEC・FLOAT・REAL・DOUBLE PRECISION は Oracle が NUMBER として持つので NUMBER と同じ系統に数える
/// （<see cref="OracleTypeNotation.Normalize"/> は素の FLOAT を <c>FLOAT(126)</c> にするほかは綴りを残すので、括弧より前の名前で当てる）。
/// VARCHAR は VARCHAR2 の別名として受ける。
/// </para>
/// <para>
/// N 付きの型と N の無い型の組（NCHAR と CHAR・NVARCHAR2 と VARCHAR2）は、外部キーの追加は ORA-02267 で断るが、外部キーを張ったまま列を変える文は
/// 受ける（Oracle は列の変更で外部キーの型を検査し直さない）。この宣言は張ったまま列を変える文の事実だけを読むので、断るとみなさない。
/// </para>
/// <para>
/// 測っていない型の系統（BINARY_FLOAT・BINARY_DOUBLE・日時・バイト列など）を含む組は、断るとみなす（前寄せする側）。日時は TIMESTAMP の
/// WITH TIME ZONE が括弧の後ろに付き、括弧の前の名前だけでは系統を取り違えるので、表に入れない。
/// </para>
/// </remarks>
internal static class OracleForeignKeyTypes
{
    /// <summary>子の型と親の型の組を DB が断るか</summary>
    /// <param name="childType">子の列の型（<see cref="OracleTypeNotation.Normalize"/> を通した表記）</param>
    /// <param name="parentType">親の列の型（同上）</param>
    public static bool Refuses(string childType, string parentType)
    {
        var child = FamilyOf(childType);
        var parent = FamilyOf(parentType);

        return child == Family.Unknown || parent == Family.Unknown || child != parent;
    }

    /// <summary>型の系統（括弧より前の基本の名前で見分ける）</summary>
    private static Family FamilyOf(string type)
    {
        var paren = type.IndexOf('(', System.StringComparison.Ordinal);
        var name = (paren < 0 ? type : type[..paren]).Trim().ToLowerInvariant();

        return name switch
        {
            "number"
            or "decimal"
            or "numeric"
            or "dec"
            or "float"
            or "real"
            or "double precision" => Family.Number,
            "char" or "nchar" => Family.FixedString,
            "varchar" or "varchar2" or "nvarchar2" => Family.VariableString,
            _ => Family.Unknown,
        };
    }

    /// <summary>型の系統</summary>
    private enum Family
    {
        /// <summary>測っていない型</summary>
        Unknown,

        /// <summary>NUMBER</summary>
        Number,

        /// <summary>固定長の文字列</summary>
        FixedString,

        /// <summary>可変長の文字列</summary>
        VariableString,
    }
}
