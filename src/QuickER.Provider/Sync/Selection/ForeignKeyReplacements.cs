using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Selection;

/// <summary>同じ定義（子の表・親の表・列の組の集合）の外部キーを、外す項目と作る項目の組</summary>
/// <param name="Removing">外す項目（外部キーの削除か、作り直し＝古い側）</param>
/// <param name="Creating">作る項目（外部キーの追加か、作り直し＝新しい側）</param>
/// <remarks>
/// 項目は参照で持つ。除外の周は外部キーの項目を別の項目へ置き換えない（<see cref="Withdrawal.Replacement"/> を持つのは列の変更だけ）ので、
/// 組の項目が計画に残っているかは参照で決まる。
/// </remarks>
internal sealed record ForeignKeyReplacement(SchemaDiffItem Removing, SchemaDiffItem Creating);

/// <summary>選んだ項目から、同じ定義の外部キーを外す項目と作る項目の組を決める</summary>
internal static class ForeignKeyReplacements
{
    /// <summary>選んだ項目の組（作る項目の並びの順）</summary>
    /// <param name="selected">利用者が選んだ項目（除外の周の前・作り直しは展開前）</param>
    /// <param name="capabilities">対象方言の同期の宣言</param>
    /// <remarks>
    /// <para>
    /// 外部キーの名前を変えると、差分は古い名前の削除と新しい名前の追加になる。2 本の名前をずらすか入れ替えると、名前で組んだ作り直しの
    /// 古い側と新しい側が互い違いになる（名前を保存しない方言でも、2 本の作り直しが互い違いに組まれることがある）。どれも、DB の外部キーを
    /// 残したまま名前か参照アクションを変える 1 つの変更が、2 つの項目に分かれた形になる。
    /// </para>
    /// <para>
    /// 1 本の外部キーは 1 つの組にだけ入る。同じ定義の外す側と作る側が複数あるときは、参照アクションが同じもの、次に名前の序数の順に組む
    /// （項目の並びに依らない）。古い側と新しい側の定義が同じ作り直し（参照アクションだけの変更）は、1 つの項目で外して作るので組に入れない。
    /// </para>
    /// </remarks>
    public static IReadOnlyList<ForeignKeyReplacement> Of(
        IReadOnlyList<SchemaDiffItem> selected,
        SyncDialectCapabilities capabilities
    )
    {
        var removed = new List<Side>();
        var created = new List<Side>();

        foreach (var item in selected)
        {
            var before = item.Kind switch
            {
                SchemaDiffKind.DropForeignKey => SideOf(item, item, capabilities),
                SchemaDiffKind.AlterForeignKey when item.ReplacedForeignKey is { } replaced =>
                    SideOf(item, replaced, capabilities),
                _ => null,
            };
            var after = item.Kind is SchemaDiffKind.AddForeignKey or SchemaDiffKind.AlterForeignKey
                ? SideOf(item, item, capabilities)
                : null;

            if (before is not null && before.Definition == after?.Definition)
            {
                continue;
            }

            if (before is not null)
            {
                removed.Add(before);
            }

            if (after is not null)
            {
                created.Add(after);
            }
        }

        var pairs = new Dictionary<Side, Side>(ReferenceEqualityComparer.Instance);

        // 参照アクションが同じものを先に組み、残りを名前の順に組む
        foreach (var sameActions in (bool[])[true, false])
        {
            foreach (var creating in created.OrderBy(s => s.Name, StringComparer.Ordinal))
            {
                if (pairs.ContainsKey(creating))
                {
                    continue;
                }

                var removing = removed
                    .Where(s =>
                        s.Definition == creating.Definition
                        && (!sameActions || s.Actions == creating.Actions)
                    )
                    .OrderBy(s => s.Name, StringComparer.Ordinal)
                    .FirstOrDefault();

                if (removing is not null)
                {
                    removed.Remove(removing);
                    pairs.Add(creating, removing);
                }
            }
        }

        return
        [
            .. created
                .Where(pairs.ContainsKey)
                .Select(creating => new ForeignKeyReplacement(pairs[creating].Item, creating.Item)),
        ];
    }

    /// <summary>項目が外すか作る外部キー 1 本</summary>
    private sealed class Side(
        SchemaDiffItem item,
        (string Child, string Parent, string Pairs) definition,
        (ForeignKeyReferentialAction OnDelete, ForeignKeyReferentialAction OnUpdate) actions,
        string name
    )
    {
        /// <summary>選んだ項目（作り直しは、古い側も新しい側も同じ項目）</summary>
        public SchemaDiffItem Item => item;

        /// <summary>定義（子の表・親の表・列の組の集合）</summary>
        public (string Child, string Parent, string Pairs) Definition => definition;

        /// <summary>方言が表せる形へ畳んだ参照アクション</summary>
        public (
            ForeignKeyReferentialAction OnDelete,
            ForeignKeyReferentialAction OnUpdate
        ) Actions => actions;

        /// <summary>外部キーの名前</summary>
        public string Name => name;
    }

    /// <summary>外部キーの差分の項目から 1 本を作る（両端の表か列の組を解決できない項目は、計画に文が載らないので <c>null</c>）</summary>
    /// <param name="item">選んだ項目</param>
    /// <param name="foreignKey">外部キーを運ぶ項目（作り直しの古い側は <see cref="SchemaDiffItem.ReplacedForeignKey"/>）</param>
    /// <param name="capabilities">対象方言の同期の宣言</param>
    private static Side? SideOf(
        SchemaDiffItem item,
        SchemaDiffItem foreignKey,
        SyncDialectCapabilities capabilities
    )
    {
        var pairs = SyncScriptBuilderHelper.ResolveColumnPairs(foreignKey);

        if (
            foreignKey.ChildEntity is not { } child
            || foreignKey.ParentEntity is not { } parent
            || pairs.Count == 0
        )
        {
            return null;
        }

        return new Side(
            item,
            (
                SchemaNames.Key(SchemaDiffService.NormalizeTable(child)),
                SchemaNames.Key(SchemaDiffService.NormalizeTable(parent)),
                PlanIdentity.ForeignKeyPairSet(pairs)
            ),
            (
                capabilities.EffectiveOnDelete(
                    foreignKey.Relationship?.OnDelete ?? ForeignKeyReferentialAction.NoAction
                ),
                capabilities.EffectiveOnUpdate(
                    foreignKey.Relationship?.OnUpdate ?? ForeignKeyReferentialAction.NoAction
                )
            ),
            PlanIdentity.SelectedForeignKeyName(foreignKey, capabilities.IdentifierLengthLimit)
        );
    }
}
