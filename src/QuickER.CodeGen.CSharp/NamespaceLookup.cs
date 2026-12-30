namespace QuickER.CodeGen.CSharp;

/// <summary>書く側の名前空間から外側へ向かって単純名を探した結果</summary>
/// <param name="ReachesDeclaring">型を宣言する名前空間に着いたか（着けば <c>using</c> より先に型が見つかる）</param>
/// <param name="HiddenBy">着く前に当たった、同じ名前の名前空間の完全名（無ければ null）</param>
internal readonly record struct NamespaceLookupResult(bool ReachesDeclaring, string? HiddenBy);

/// <summary>C# が単純名を名前空間の外側へ向かって探す規則</summary>
/// <remarks>
/// 図から決まる型を修飾して書くかの判定（<see cref="ImportedTypeNames"/>）と、修飾しない型の名前を断る判定
/// （<c>CSharpGenerationModelBuilder.ValidateTypeNamesAgainstNamespaces</c>）が、どちらもここを通す。別々に書くと、修飾もせず断りもしない
/// 形ができて、コンパイルできない生成物になる。
/// </remarks>
internal static class NamespaceLookup
{
    /// <summary>書く側の名前空間から外側へ、型か同じ名前の名前空間に当たるまで探す</summary>
    /// <remarks>
    /// 型を宣言する名前空間に着けば、そこで型が見つかる。着かないまま外へ抜けた後は、<c>using</c> の前に、いちばん外側の名前空間を見る。
    /// </remarks>
    /// <param name="writer">書く側の名前空間</param>
    /// <param name="declaring">型を宣言する名前空間</param>
    /// <param name="typeName">型の単純名</param>
    /// <param name="namespaces">出力の名前空間の全部</param>
    public static NamespaceLookupResult Find(
        string writer,
        IReadOnlyList<string> declaring,
        string typeName,
        IReadOnlyList<string> namespaces
    )
    {
        for (var current = writer; ; current = current[..current.LastIndexOf('.')])
        {
            if (declaring.Contains(current, StringComparer.Ordinal))
            {
                return new(true, null);
            }

            if (FindNamed($"{current}.{typeName}", namespaces) is { } found)
            {
                return new(false, found);
            }

            if (!current.Contains('.'))
            {
                return new(false, FindNamed(typeName, namespaces));
            }
        }
    }

    /// <summary>その完全名の名前空間（自身か途中の語）があれば、完全名を返す</summary>
    /// <param name="fullName">完全名</param>
    /// <param name="namespaces">出力の名前空間の全部</param>
    public static string? FindNamed(string fullName, IReadOnlyList<string> namespaces) =>
        namespaces.Any(name =>
            string.Equals(name, fullName, StringComparison.Ordinal)
            || name.StartsWith(fullName + ".", StringComparison.Ordinal)
        )
            ? fullName
            : null;
}
