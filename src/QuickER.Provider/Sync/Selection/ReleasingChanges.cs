using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Selection;

/// <summary>
/// 選ぶと、制約の名前・定義・列の型か NULL の可否の断りが無くなりうる、まだ選んでいない変更の候補
/// </summary>
/// <remarks>
/// 初めから選ばない理由（<see cref="SelectionHolds"/>）と、必ず断られる変更（<see cref="PassingCompanions"/>）の両方が使う。候補を挙げるだけで、
/// 断りが本当に無くなるかは、呼び出し側が候補を足した状態か計画で確かめる。
/// </remarks>
internal static class ReleasingChanges
{
    /// <summary>名前か定義を空けうる変更の種類（画面に出す順）</summary>
    private static readonly SchemaDiffKind[] ReleasingKinds =
    [
        SchemaDiffKind.DropTable,
        SchemaDiffKind.DropForeignKey,
        SchemaDiffKind.DropUniqueConstraint,
        SchemaDiffKind.AlterForeignKey,
        SchemaDiffKind.AlterUniqueConstraint,
        SchemaDiffKind.AlterPrimaryKey,
        SchemaDiffKind.DropColumn,
    ];

    /// <summary>列の変更（列の並びの順。同じ列は 1 回）</summary>
    /// <param name="unselected">まだ選んでいない項目</param>
    /// <param name="columns">表と列の名前</param>
    public static IReadOnlyList<SchemaDiffItem> OfColumns(
        IEnumerable<SchemaDiffItem> unselected,
        IEnumerable<(string Table, string Column)> columns
    )
    {
        var changes = unselected.Where(i => i.Kind == SchemaDiffKind.AlterColumn).ToList();

        return
        [
            .. columns
                .Select(column =>
                    changes.FirstOrDefault(i =>
                        SchemaNames.AreSame(i.TableName, column.Table)
                        && SchemaNames.AreSame(i.ColumnName, column.Column)
                    )
                )
                .OfType<SchemaDiffItem>()
                .Distinct(),
        ];
    }

    /// <summary>列を NULL にできるようにしうる変更（列の変更、続いて表の主キーの変更。主キーの列は NULL を持てない）</summary>
    /// <param name="unselected">まだ選んでいない項目</param>
    /// <param name="columns">表と列の名前</param>
    public static IReadOnlyList<SchemaDiffItem> OfNullability(
        IReadOnlyList<SchemaDiffItem> unselected,
        IReadOnlyList<(string Table, string Column)> columns
    ) =>
        [
            .. OfColumns(unselected, columns),
            .. unselected.Where(i =>
                i.Kind == SchemaDiffKind.AlterPrimaryKey
                && columns.Any(c => SchemaNames.AreSame(i.TableName, c.Table))
            ),
        ];

    /// <summary>制約を持つ表の変更（残る外部キーは、親の表・列の削除でも消えるので、親の表の変更も入れる）</summary>
    /// <param name="unselected">まだ選んでいない項目</param>
    /// <param name="holderTable">制約を持つ表</param>
    /// <param name="live">DB の今の図</param>
    public static IReadOnlyList<SchemaDiffItem> OfHolder(
        IEnumerable<SchemaDiffItem> unselected,
        string holderTable,
        LiveSchema live
    )
    {
        var tables = live
            .ForeignKeys.Where(fk => SchemaNames.AreSame(fk.Child.TableName, holderTable))
            .Select(fk => SchemaDiffService.NormalizeTable(fk.Parent))
            .Append(holderTable)
            .ToHashSet(SchemaNames.Comparer);

        return
        [
            .. unselected
                .Where(i => i.IsSelectable && tables.Contains(i.TableName))
                .Select(i => (Item: i, Order: Array.IndexOf(ReleasingKinds, i.Kind)))
                .Where(c => c.Order >= 0)
                .OrderBy(c => c.Order)
                .Select(c => c.Item),
        ];
    }
}
