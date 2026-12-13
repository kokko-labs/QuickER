using System.Linq;
using QuickER.Model;

namespace QuickER.CodeGen.UI;

/// <summary>クエリ定義ダイアログで表を並べる順（表の名前の大文字小文字を区別しない序数の順）</summary>
/// <remarks>
/// <para>
/// クエリ一覧のグループ・エンティティの選択肢・パラメータの参照元列のほかの表の 3 か所が、この順を通す。
/// 比べ方は図の名前の同一性（<see cref="SchemaNames"/>）と同じく大文字小文字を区別しない序数で、機械のカルチャに依らない。
/// </para>
/// <para>
/// 大文字小文字を無視して同じ名前は、序数（<c>Order</c> が <c>order</c> の前）で並べ、それでも同じ名前は図の並びを保つ。
/// 図の並びを保つのは、手で書いた図にある同じ名前の 2 つの表を、開くたびに同じ順で見せるため。
/// </para>
/// </remarks>
internal static class QueryDialogTableOrder
{
    /// <summary>2 つの表の名前を比べる（大文字小文字を区別しない序数 → 同順位は序数）</summary>
    /// <param name="x">表の名前</param>
    /// <param name="y">表の名前</param>
    public static int Compare(string? x, string? y)
    {
        var ignoringCase = StringComparer.OrdinalIgnoreCase.Compare(x, y);

        return ignoringCase != 0 ? ignoringCase : StringComparer.Ordinal.Compare(x, y);
    }

    /// <summary>表の名前の順に並べた表の一覧を返す（同じ名前は図の並びを保つ）</summary>
    /// <param name="entities">図の表の一覧</param>
    public static IReadOnlyList<Entity> Sort(IEnumerable<Entity> entities) =>
        entities.OrderBy(entity => entity.TableName, Comparer<string>.Create(Compare)).ToList();
}
