using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.ViewModels;

namespace QuickER.Tests.Gui.UndoRedo;

/// <summary>開いているテーブルかリレーションの一覧が、今の図から求め直した一覧と一致する不変条件</summary>
/// <remarks>
/// <para>
/// 見るのは、いま開いているタブの一覧だけで、この表明はタブを替えない。タブを替えると一覧が作り直されるので、
/// 開いたままの一覧が図の変化に追従しない誤りを見逃す。流す側が、タブを開いてから操作を当てる。
/// </para>
/// <para>
/// 求め直しは仕様そのもの（名前の順・親と子の名前の順・同じ名前は図の並び・名前の無いリレーションは対象 DBMS で DDL が付ける名前）で、
/// 製品の作り直しは呼ばない。絞り込みは空の前提（絞り込みは <c>DiagramListRowTests</c> の表が受ける）。
/// </para>
/// </remarks>
internal static class DiagramListInvariant
{
    /// <summary>食い違えば、場所を添えて赤にする</summary>
    /// <param name="vm">対象の図</param>
    /// <param name="where">失敗の文に添える場所</param>
    public static void Assert(MainViewModel vm, string where)
    {
        vm.DiagramListFilter.Should().BeEmpty("この表明は絞り込みの無い一覧を見る");

        var isOpen = vm.IsToolboxVisible;
        var diagram = vm.ToDiagramModel();

        vm.TableListItems.Select(entity => $"{entity.Id} {entity.TableName}")
            .Should()
            .Equal(
                isOpen && vm.ToolboxTab == ToolboxTab.Tables ? ExpectedTables(diagram) : [],
                "{0}: テーブルの一覧は今の図と一致する",
                where
            );

        vm.RelationshipListItems.Select(item =>
                $"{item.Relationship.Id} {item.Relationship.Source.TableName} > {item.Relationship.Target.TableName}"
                + $" {item.Relationship.Type} {item.Relationship.IsLogical} [{item.Name}] {item.IsDefaultName}"
            )
            .Should()
            .Equal(
                isOpen && vm.ToolboxTab == ToolboxTab.Relationships
                    ? ExpectedRelationships(diagram)
                    : [],
                "{0}: リレーションの一覧は今の図と一致する",
                where
            );

        // 行は図に居る ViewModel そのもの（同じ Id の外れた ViewModel を指さない）
        vm.TableListItems.Should().BeSubsetOf(vm.Entities, "{0}: 一覧のテーブルは図に居る", where);
        vm.RelationshipListItems.Select(item => item.Relationship)
            .Should()
            .BeSubsetOf(vm.Relationships, "{0}: 一覧のリレーションは図に居る", where);
    }

    private static List<string> ExpectedTables(ErDiagram diagram)
    {
        var tables = diagram.Entities.ToList();
        tables = Sorted(tables, (x, y) => CompareNames(x.TableName, y.TableName));

        return tables.Select(entity => $"{entity.Id} {entity.TableName}").ToList();
    }

    private static List<string> ExpectedRelationships(ErDiagram diagram)
    {
        var tableNames = diagram.Entities.ToDictionary(
            entity => entity.Id,
            entity => entity.TableName
        );
        var ddlNames = ConstraintNames.ResolveForeignKeyNamesById(
            diagram,
            IdentifierLengthLimits.ForDiagramTarget(diagram.TargetDbms)
        );
        var relationships = Sorted(
            diagram.Relationships.ToList(),
            (x, y) =>
                CompareNames(tableNames[x.SourceEntityId], tableNames[y.SourceEntityId])
                    is var byParent
                && byParent != 0
                    ? byParent
                    : CompareNames(tableNames[x.TargetEntityId], tableNames[y.TargetEntityId])
        );

        return relationships
            .Select(relationship =>
            {
                var hasOwnName = !string.IsNullOrWhiteSpace(relationship.ConstraintName);
                var name = hasOwnName
                    ? relationship.ConstraintName
                    : ddlNames.GetValueOrDefault(relationship.Id, string.Empty);

                return $"{relationship.Id} {tableNames[relationship.SourceEntityId]} > {tableNames[relationship.TargetEntityId]}"
                    + $" {relationship.Type} {relationship.IsLogical} [{name}] {!hasOwnName && name!.Length > 0}";
            })
            .ToList();
    }

    private static int CompareNames(string x, string y) =>
        string.Compare(x, y, StringComparison.OrdinalIgnoreCase) is var ignoringCase
        && ignoringCase != 0
            ? ignoringCase
            : string.CompareOrdinal(x, y);

    /// <summary>挿入の並べ替え（同順位は元の並びを保つ）</summary>
    private static List<T> Sorted<T>(List<T> items, Comparison<T> compare)
    {
        var sorted = new List<T>();

        foreach (var item in items)
        {
            var index = sorted.Count;

            while (index > 0 && compare(sorted[index - 1], item) > 0)
            {
                index--;
            }

            sorted.Insert(index, item);
        }

        return sorted;
    }
}
