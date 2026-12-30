namespace QuickER.Provider.MySql;

/// <summary>
/// MySQL が外部キーの両端に並べる型の組を受けるかの答え（<see cref="SyncDialectCapabilities.IncompatibleForeignKeyTypeVerdict"/> の宣言）
/// </summary>
/// <remarks>
/// <para>
/// 出典は 2026-11-30 のコンテナ（mysql:8.4）での実測（外部キーの追加。3780）。受けるのは、両端が char・varchar どうしの組（固定長と
/// 可変長の入れ替えを含む）だけで、値のある子の行を持ったまま作れる。整数と小数・小数と整数・文字列と整数・浮動小数点数と小数・符号の有無
/// だけが違う整数は 3780 で断る。
/// </para>
/// <para>
/// 精度・スケールの違う小数（decimal・numeric）どうしの外部キーは、定義は作れる（3780 にならない）が、親と同じ値の子の行を断る
/// （その行を持ったまま作る文も、作った後の挿入も「Cannot add or update a child row」）。行の値で答えが変わるので
/// <see cref="ForeignKeyTypeVerdict.Unknown"/> とする。
/// </para>
/// <para>
/// 測っていない型の系統（日時・バイト列・unsigned / zerofill つきの小数など）を含む組と、測っていない系統の組も
/// <see cref="ForeignKeyTypeVerdict.Unknown"/> とする。MySQL は列の変更で外部キーを外し直す方言（<c>AlterColumnRequiresForeignKeyRebuild</c>）
/// なので、製品の計画ではこの宣言は読まれない。
/// </para>
/// </remarks>
internal static class MySqlForeignKeyTypes
{
    /// <summary>子の型と親の型の組を DB が受けるかの答え</summary>
    /// <param name="childType">子の列の型（<see cref="MySqlTypeNotation.Normalize"/> を通した表記）</param>
    /// <param name="parentType">親の列の型（同上）</param>
    public static ForeignKeyTypeVerdict Verdict(string childType, string parentType)
    {
        var child = FamilyOf(childType);
        var parent = FamilyOf(parentType);

        if (child == Family.Character && parent == Family.Character)
        {
            return ForeignKeyTypeVerdict.Accepts;
        }

        return MeasuredRefusals.Contains((child, parent))
            ? ForeignKeyTypeVerdict.Refuses
            : ForeignKeyTypeVerdict.Unknown;
    }

    /// <summary>
    /// 子の型と親の型の違う組を、外部キーを足す文で DB が受けるかの答え（<see cref="SyncDialectCapabilities.DifferingForeignKeyTypesOnAddition"/> の宣言）
    /// </summary>
    /// <param name="childType">子の列の型（<see cref="MySqlTypeNotation.Normalize"/> を通した表記）</param>
    /// <param name="parentType">親の列の型（同上）</param>
    /// <remarks>
    /// <para>
    /// 出典は 2026-12-30 のコンテナ（mysql:8.4）での実測。MySQL は外部キーの値を格納のバイトのまま比べるので、付いても、親と同じ値の行がある表への
    /// 追加と、付けた後の行を断る（1452）組がある。次の組は行があると断られることがある組（<see cref="ForeignKeyAdditionVerdict.RefusesExistingRows"/>）。
    /// </para>
    /// <list type="bullet">
    /// <item>桁の違う小数（符号の有無の違いを含む）・精度の違う日時と時刻・datetime と timestamp・並びか数の違う enum。</item>
    /// <item>長さの違う binary・binary と varbinary。</item>
    /// <item>子が varchar で親が char の組（末尾の空白を無視しない既定の照合順序で、親の長さに満たない値）。</item>
    /// </list>
    /// <para>
    /// 格納のバイト数が同じ小数・日時・時刻と、先頭から同じ並びの enum は行も入るが、分けずに同じ答えにする（慎重な側。選べば付く）。set・bit と、
    /// 文字集合の指定か <c>zerofill</c> の付いた違う型の組は <see cref="ForeignKeyAdditionVerdict.Unknown"/>。
    /// </para>
    /// </remarks>
    public static ForeignKeyAdditionVerdict OnAddition(string childType, string parentType)
    {
        var (childName, childSuffix) = SplitType(childType);
        var (parentName, parentSuffix) = SplitType(parentType);

        // 長さだけが違う同じ文字列の型（文字集合・照合順序の指定が同じもの）は受ける
        if (
            childName == parentName
            && childSuffix == parentSuffix
            && childName is "char" or "varchar" or "nchar" or "nvarchar" or "varbinary"
        )
        {
            return ForeignKeyAdditionVerdict.Accepts;
        }

        if (childSuffix is not ("" or "unsigned") || parentSuffix is not ("" or "unsigned"))
        {
            return ForeignKeyAdditionVerdict.Unknown;
        }

        return (childName, parentName) switch
        {
            ("char", "varchar") => ForeignKeyAdditionVerdict.Accepts,

            ("varchar", "char") => ForeignKeyAdditionVerdict.RefusesExistingRows,
            ("binary" or "varbinary", "binary" or "varbinary") =>
                ForeignKeyAdditionVerdict.RefusesExistingRows,
            ("decimal", "decimal") => ForeignKeyAdditionVerdict.RefusesExistingRows,
            ("time", "time") => ForeignKeyAdditionVerdict.RefusesExistingRows,
            ("datetime" or "timestamp", "datetime" or "timestamp") =>
                ForeignKeyAdditionVerdict.RefusesExistingRows,
            ("enum", "enum") => ForeignKeyAdditionVerdict.RefusesExistingRows,
            // 整数は幅と符号の両方が同じでないと断る（同じ幅と符号で表記だけが違う組は測っていない）
            _ when IsInteger(childName) && IsInteger(parentName) => childName == parentName
            && childSuffix == parentSuffix
                ? ForeignKeyAdditionVerdict.Unknown
                : ForeignKeyAdditionVerdict.Refuses,

            ("float", "double") => ForeignKeyAdditionVerdict.Refuses,
            ("double", "float") => ForeignKeyAdditionVerdict.Refuses,
            ("decimal", "double") => ForeignKeyAdditionVerdict.Refuses,
            ("date", "datetime") => ForeignKeyAdditionVerdict.Refuses,
            ("datetime", "date") => ForeignKeyAdditionVerdict.Refuses,
            ("enum", "varchar") => ForeignKeyAdditionVerdict.Refuses,
            ("varchar", "enum") => ForeignKeyAdditionVerdict.Refuses,
            ("varchar", "datetime") => ForeignKeyAdditionVerdict.Refuses,
            ("binary", "char") => ForeignKeyAdditionVerdict.Refuses,
            _ when IsInteger(childName) && parentName is "varchar" or "char" or "date" or "year" =>
                ForeignKeyAdditionVerdict.Refuses,
            ("year", _) when IsInteger(parentName) => ForeignKeyAdditionVerdict.Refuses,
            _ => MeasuredRefusals.Contains((FamilyOf(childType), FamilyOf(parentType)))
                ? ForeignKeyAdditionVerdict.Refuses
                : ForeignKeyAdditionVerdict.Unknown,
        };

        static bool IsInteger(string name) =>
            name is "tinyint" or "smallint" or "mediumint" or "int" or "bigint";
    }

    /// <summary>3780 で断ると測った子の系統・親の系統の組（int と decimal の両向き・varchar と int・double と decimal・int unsigned と int）</summary>
    private static readonly HashSet<(Family Child, Family Parent)> MeasuredRefusals =
    [
        (Family.Integer, Family.Decimal),
        (Family.Decimal, Family.Integer),
        (Family.Character, Family.Integer),
        (Family.Float, Family.Decimal),
        (Family.UnsignedInteger, Family.Integer),
    ];

    /// <summary>
    /// 型の系統（括弧より前の基本の名前と、括弧の後ろの修飾語で見分ける。測っていない修飾語は測っていない系統とみなす）
    /// </summary>
    private static Family FamilyOf(string type) =>
        SplitType(type) switch
        {
            ("char" or "varchar", "") => Family.Character,
            ("tinyint" or "smallint" or "mediumint" or "int" or "bigint", "") => Family.Integer,
            ("tinyint" or "smallint" or "mediumint" or "int" or "bigint", "unsigned") =>
                Family.UnsignedInteger,
            ("decimal", "") => Family.Decimal,
            ("double" or "float", "") => Family.Float,
            _ => Family.Unknown,
        };

    /// <summary>型の表記を、基本の名前と、括弧の後ろの修飾語に分ける（どちらも小文字）</summary>
    private static (string Name, string Suffix) SplitType(string type)
    {
        var text = string.Join(
                ' ',
                type.Trim().Split(' ', System.StringSplitOptions.RemoveEmptyEntries)
            )
            .ToLowerInvariant();
        var paren = text.IndexOf('(', System.StringComparison.Ordinal);
        var close = text.LastIndexOf(')');
        var name = (paren < 0 ? text : text[..paren]).Trim();
        var suffix = paren < 0 ? string.Empty : text[(close + 1)..].Trim();

        if (paren < 0)
        {
            var space = text.IndexOf(' ', System.StringComparison.Ordinal);
            name = space < 0 ? text : text[..space];
            suffix = space < 0 ? string.Empty : text[(space + 1)..];
        }

        return (name, suffix);
    }

    /// <summary>型の系統</summary>
    private enum Family
    {
        /// <summary>測っていない型</summary>
        Unknown,

        /// <summary>char・varchar</summary>
        Character,

        /// <summary>符号つきの整数</summary>
        Integer,

        /// <summary>符号なしの整数</summary>
        UnsignedInteger,

        /// <summary>小数</summary>
        Decimal,

        /// <summary>浮動小数点数</summary>
        Float,
    }
}
