namespace QuickER.Dialects;

/// <summary>名前を受け付けない方言があるときの、受け付けない理由</summary>
public enum PortableNameViolation
{
    /// <summary>どれかの方言の、識別子の長さの上限を超える</summary>
    TooLong,

    /// <summary>MySQL の、表のファイル名に符号化した長さの上限を超える（記号の多い表の名前）</summary>
    TableFileNameTooLong,

    /// <summary>名前として保存できない方言のある文字（基本多言語面の外の文字）を含む</summary>
    UnsupportedCharacter,
}

/// <summary>
/// どの方言でも使える名前かの判定（対象 DBMS に依らず、方言の宣言の全部に照らす）
/// </summary>
/// <remarks>
/// <para>
/// 名前の入力の判定（画面の名前の欄・MCP と内蔵チャットのツール）が使う。DDL・同期の入口は、その方言の上限
/// （<see cref="IdentifierLengthLimits.ForDbms"/>）だけを見る。取り込んだ名前と保存済みの図は、ほかの方言の上限を超えていてもよい。
/// </para>
/// <para>
/// 上限の値を写さず、<see cref="DialectNames.All"/> の宣言の全部から求める。方言を足せば、その上限も入る。
/// </para>
/// </remarks>
public static class PortableNameLimits
{
    /// <summary>全部の方言の上限</summary>
    private static readonly IReadOnlyList<IdentifierLengthLimit> Limits =
    [
        .. DialectNames.All.Select(IdentifierLengthLimits.ForDbms),
    ];

    /// <summary>どの方言の長さの上限にも収まる、UTF-8 のバイト数</summary>
    /// <remarks>
    /// 上限の単位（UTF-8 のバイト・UTF-16 の単位・文字）で測った長さは、どれも UTF-8 のバイト数を超えない。全部の方言の上限の
    /// 最小値は、単位に依らず UTF-8 のバイト数の上限として使える。
    /// </remarks>
    public static int MaxUtf8Bytes { get; } =
        Limits.Where(limit => !limit.IsUnlimited).Min(limit => limit.Max);

    /// <summary>名前を受け付けない方言があれば、その理由（全部の方言が受け付けるなら <c>null</c>）</summary>
    /// <param name="name">名前</param>
    /// <param name="isTableName">テーブル名か（スキーマと表の部分を別々に測る）</param>
    public static PortableNameViolation? Find(string name, bool isTableName)
    {
        if (Limits.Any(limit => !limit.CanRepresent(name)))
        {
            return PortableNameViolation.UnsupportedCharacter;
        }

        if (!isTableName)
        {
            return Limits.All(limit => limit.Fits(name)) ? null : PortableNameViolation.TooLong;
        }

        if (Limits.All(limit => limit.FitsTableName(name)))
        {
            return null;
        }

        return Limits.All(limit => (limit with { TableFileNameMax = null }).FitsTableName(name))
            ? PortableNameViolation.TableFileNameTooLong
            : PortableNameViolation.TooLong;
    }
}
