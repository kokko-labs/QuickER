using System.Collections.Specialized;
using System.ComponentModel;
using QuickER.Db.UI;
using QuickER.Provider;

namespace QuickER.Tests.Db.UI.ImportSync;

/// <summary>同期のダイアログの、選択の引き継ぎ（不変条件 19）と破壊的な変更の知らせ（不変条件 20）の見張り</summary>
internal sealed partial class ImportSyncHarness
{
    private readonly Dictionary<SchemaSyncDialogViewModel, HashSet<string>> _deselected = [];

    /// <summary>差分の項目の選択の変化を覚える（外した変更を足し、入れ直した変更を除く）</summary>
    /// <remarks>
    /// 項目が最初から持つ既定の選択は変化でないので数えない。全解除も、実際に外れた項目だけが変化として届く。
    /// </remarks>
    private void WatchSelection(SchemaSyncDialogViewModel vm)
    {
        var deselected = new HashSet<string>(StringComparer.Ordinal);
        _deselected[vm] = deselected;
        vm.DiffItems.CollectionChanged += (_, e) =>
        {
            if (e.Action != NotifyCollectionChangedAction.Add)
            {
                return;
            }

            foreach (SchemaDiffItem item in e.NewItems!)
            {
                item.PropertyChanged += (_, change) => OnItemChanged(deselected, item, change);
            }
        };
    }

    private static void OnItemChanged(
        HashSet<string> deselected,
        SchemaDiffItem item,
        PropertyChangedEventArgs change
    )
    {
        if (change.PropertyName != nameof(SchemaDiffItem.IsSelected))
        {
            return;
        }

        if (item.IsSelected)
        {
            deselected.Remove(SelectionKey(item));
        }
        else
        {
            deselected.Add(SelectionKey(item));
        }
    }

    /// <summary>同じ変更かを決める鍵（型・説明の中身は入れない。中身が変わっても、外した意思は同じ）</summary>
    private static string SelectionKey(SchemaDiffItem item) =>
        string.Join(
            " | ",
            item.Kind,
            item.TableName,
            item.ColumnName,
            item.ForeignKeyName,
            item.ParentEntity?.TableName,
            string.Join(
                ",",
                item.ForeignKeyColumnPairs.Select(p => $"{p.ParentColumn}>{p.ChildColumn}")
            ),
            item.UniqueConstraintName,
            string.Join(",", item.UniqueConstraintColumns)
        );

    /// <summary>既定で外れている種類（失敗しうるか取り消せない変更・列の並び・案内だけの項目）</summary>
    private static bool IsOffByDefault(SchemaDiffItem item) =>
        item.Kind
            is SchemaDiffKind.AlterColumn
                or SchemaDiffKind.AlterPrimaryKey
                or SchemaDiffKind.DropColumn
                or SchemaDiffKind.DropTable
                or SchemaDiffKind.DropForeignKey
                or SchemaDiffKind.AlterForeignKey
                or SchemaDiffKind.DropUniqueConstraint
                or SchemaDiffKind.AlterUniqueConstraint
                or SchemaDiffKind.ReorderColumns
                or SchemaDiffKind.RebuildTable;

    /// <summary>不変条件 19（取り直した直後の選択は、既定の選択から利用者が外した変更を引いたもの）</summary>
    private void CheckSelectionKept(SchemaSyncDialogViewModel vm, string op)
    {
        foreach (var item in vm.DiffItems)
        {
            var key = SelectionKey(item);
            var expected = !IsOffByDefault(item) && !_deselected[vm].Contains(key);

            if (item.IsSelected != expected)
            {
                Violate(
                    $"不変条件 19：取り直した後（{op}）の選択が {item.IsSelected}（期待 {expected}）: {key}"
                );
            }
        }
    }

    /// <summary>スクリプトに残る破壊的な変更（<see cref="ExcludedByPlan"/> に宣言した変更を除く）</summary>
    private List<SchemaDiffItem> DestructiveInScript(SchemaSyncDialogViewModel vm) =>
        vm
            .DiffItems.Where(item => item.IsSelected && item.IsDestructive && !ExcludedByPlan(item))
            .ToList();

    /// <summary>計画が外すと行が宣言した変更（既定は無し）</summary>
    public Func<SchemaDiffItem, bool> ExcludedByPlan { get; set; } = _ => false;

    /// <summary>不変条件 20（破壊的な変更が残る確認は、いつもそう知らせ、消える表・列を名指しする）</summary>
    /// <param name="destructive">確認を出す前に写した、スクリプトに残る破壊的な変更</param>
    /// <param name="summary">確認の要約</param>
    /// <param name="details">確認の詳細（無ければ空）</param>
    /// <param name="op">手の名前</param>
    private void CheckDestructiveNotice(
        IReadOnlyList<SchemaDiffItem> destructive,
        string summary,
        string details,
        string op
    )
    {
        var told =
            summary.Contains("破壊的な変更", StringComparison.Ordinal)
            || summary.Contains("destructive changes", StringComparison.OrdinalIgnoreCase);

        if (told != destructive.Count > 0)
        {
            Violate(
                $"不変条件 20：{op}の確認の要約が破壊的な変更を知らせたかどうかが {told}（期待 {destructive.Count > 0}）: {summary}"
            );
        }

        var bullets = Bullets(Paragraphs(details.ReplaceLineEndings("\n").Split('\n')))
            .Select(line => line.TrimStart(' ', '•'))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var item in destructive)
        {
            var name = item.Kind switch
            {
                SchemaDiffKind.DropTable => item.TableName,
                SchemaDiffKind.DropColumn => $"{item.TableName} / {item.ColumnName}",
                _ => null,
            };

            if (name is not null && !bullets.Contains(name))
            {
                Violate($"不変条件 20：{op}の確認の詳細が、消える {name} を名指ししていない");
            }
        }
    }
}
