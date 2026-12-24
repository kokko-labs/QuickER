using System.Collections.Generic;
using System.Linq;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Selection;

/// <summary>利用者が選んだ項目が作るはずだったキー（一意制約か主キー）の列の集合を決める</summary>
internal static class PromisedKeys
{
    /// <summary>選んだ一意制約の追加・作り直しと主キーの変更が作る列の集合（DB の図が無ければ空）</summary>
    /// <param name="selected">利用者が選んだ項目の全部（計画器が後で取り下げる項目を含む・作り直しは展開前）</param>
    /// <param name="live">DB の今の図</param>
    /// <remarks>
    /// <para>
    /// 図が同じ列の一意性を求めているのに、DB のキーを外す変更だけが計画に残ると、その一意性が DB から消える。残っているかを見る列の集合を、
    /// 何も外さないうちに決める。計画の途中の並びから決めると、作る項目が既に外れた集合が見えない。
    /// </para>
    /// <para>
    /// DB に今キーが無い集合も入る。見るのは DB のキーを外す項目の集合だけなので、除かなくても結果は変わらない。
    /// </para>
    /// </remarks>
    public static IReadOnlySet<KeyColumnsId> Of(
        IReadOnlyList<SchemaDiffItem> selected,
        LiveSchema? live
    ) =>
        live is null
            ? new HashSet<KeyColumnsId>()
            : selected.Select(CreatedKeyOf).OfType<KeyColumnsId>().ToHashSet();

    /// <summary>項目が作るキーの列の集合（作らない項目は <c>null</c>。主キーを外すだけの変更は空の集合で、外すキーの集合に当たらない）</summary>
    private static KeyColumnsId? CreatedKeyOf(SchemaDiffItem item) =>
        item.Kind switch
        {
            SchemaDiffKind.AddUniqueConstraint or SchemaDiffKind.AlterUniqueConstraint =>
                KeyColumnsId.Of(item.TableName, item.UniqueConstraintColumns),
            SchemaDiffKind.AlterPrimaryKey when item.Entity is { } entity => KeyColumnsId.Of(
                item.TableName,
                entity.GetPrimaryKeyColumnsInOrder().Select(c => c.Name)
            ),
            _ => null,
        };
}
