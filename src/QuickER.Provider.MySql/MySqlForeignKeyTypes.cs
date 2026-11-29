namespace QuickER.Provider.MySql;

/// <summary>
/// MySQL が外部キーの両端に並べるのを断る型の組（<see cref="SyncDialectCapabilities.RefusesIncompatibleForeignKeyTypes"/> の宣言）
/// </summary>
/// <remarks>
/// <para>
/// 出典は 2026-11-30 のコンテナ（mysql:8.4）での実測（外部キーの追加。3780）。断らないのは、両端が char・varchar どうしの組（固定長と
/// 可変長の入れ替えを含む）だけで、値のある子の行を持ったまま作れる。整数と小数・小数と整数・文字列と整数・浮動小数点数と小数・符号の有無
/// だけが違う整数は 3780 で断る。
/// </para>
/// <para>
/// 精度・スケールの違う小数（decimal・numeric）どうしの外部キーは、定義は作れる（3780 にならない）が、親と同じ値の子の行を断る
/// （その行を持ったまま作る文も、作った後の挿入も「Cannot add or update a child row」）。値で断るかが決まるので、断るとみなす（保守側）。
/// </para>
/// <para>
/// 測っていない型の系統（日時・バイト列・unsigned / zerofill つきの小数など）を含む組は、断るとみなす（前寄せする側）。
/// MySQL は列の変更で外部キーを外し直す方言（<c>AlterColumnRequiresForeignKeyRebuild</c>）なので、製品の計画ではこの宣言は読まれない。
/// </para>
/// </remarks>
internal static class MySqlForeignKeyTypes
{
    /// <summary>子の型と親の型の組を DB が断るか</summary>
    /// <param name="childType">子の列の型（<see cref="MySqlTypeNotation.Normalize"/> を通した表記）</param>
    /// <param name="parentType">親の列の型（同上）</param>
    public static bool Refuses(string childType, string parentType) =>
        !(IsCharacterType(childType) && IsCharacterType(parentType));

    /// <summary>
    /// char・varchar か（括弧より前の基本の名前で見分ける。括弧の後ろに修飾語があれば測っていない型とみなし、偽を返す）
    /// </summary>
    private static bool IsCharacterType(string type)
    {
        var text = type.Trim();
        var paren = text.IndexOf('(', System.StringComparison.Ordinal);
        var close = text.LastIndexOf(')');

        if (paren >= 0 && close != text.Length - 1)
        {
            return false;
        }

        var name = (paren < 0 ? text : text[..paren]).Trim().ToLowerInvariant();

        return name is "char" or "varchar";
    }
}
