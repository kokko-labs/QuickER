using QuickER.Model;
using QuickER.ViewModels;
using Xunit.Sdk;

namespace QuickER.Tests.Gui.UndoRedo;

/// <summary>
/// 列の論理の装いの派生の状態（<see cref="ColumnViewModel.IsLogicalOnlyForeignKey"/>・
/// <see cref="ColumnViewModel.IsLogicalOnlyUniqueConstraintMember"/>）が図のモデルから求め直した値と一致する不変条件
/// </summary>
/// <remarks>
/// <para>
/// 求め直しは仕様そのもの（列を子の列に持つリレーション・列を含む一意制約が 1 つ以上あり、全部が論理）で、製品の
/// 計算の写しを持たない。操作の往復の表（<see cref="UndoOperationRunner"/>）の各段と、文書のエンジンの読込の行が当てる。
/// </para>
/// <para>
/// 派生の状態は製品の 3 か所（一意制約の構成列の再計算・列のルール・リレーションの論理の印の通知）で求めるので、
/// どれかの経路で求め直しを落とすと、どこかの行の段で装いが図と食い違って赤になる。
/// </para>
/// </remarks>
internal static class LogicalKeyMarkInvariant
{
    /// <summary>食い違う列を名指しして赤にする</summary>
    /// <param name="vm">対象の図</param>
    /// <param name="where">失敗の文に添える場所</param>
    public static void Assert(MainViewModel vm, string where)
    {
        var problems = Problems(vm);

        if (problems.Count > 0)
        {
            throw new XunitException(
                $"{where}: 列の論理の装いの状態が図と食い違う: {string.Join("; ", problems)}"
            );
        }
    }

    /// <summary>食い違う列の一覧（無ければ空）</summary>
    /// <param name="vm">対象の図</param>
    public static IReadOnlyList<string> Problems(MainViewModel vm)
    {
        var diagram = vm.ToDiagramModel();
        var problems = new List<string>();

        foreach (var entity in vm.Entities)
        {
            foreach (var column in entity.Columns)
            {
                var foreignKeys = diagram
                    .Relationships.Where(relationship =>
                        relationship.TargetEntityId == entity.Id
                        && relationship.ColumnPairs.Any(pair => pair.TargetColumnId == column.Id)
                    )
                    .ToList();
                var uniqueConstraints = diagram
                    .Entities.Single(model => model.Id == entity.Id)
                    .UniqueConstraints.Where(constraint => constraint.ColumnIds.Contains(column.Id))
                    .ToList();
                var expectedForeignKey = IsLogicalOnly(foreignKeys.Select(r => r.IsLogical));
                var expectedUnique = IsLogicalOnly(uniqueConstraints.Select(u => u.IsLogical));

                if (column.IsLogicalOnlyForeignKey != expectedForeignKey)
                {
                    problems.Add(
                        $"{entity.TableName}.{column.Name} の外部キー（実際 {column.IsLogicalOnlyForeignKey}・期待 {expectedForeignKey}）"
                    );
                }

                if (column.IsLogicalOnlyUniqueConstraintMember != expectedUnique)
                {
                    problems.Add(
                        $"{entity.TableName}.{column.Name} の一意制約（実際 {column.IsLogicalOnlyUniqueConstraintMember}・期待 {expectedUnique}）"
                    );
                }
            }
        }

        return problems;
    }

    private static bool IsLogicalOnly(IEnumerable<bool> logicalFlags)
    {
        var flags = logicalFlags.ToList();

        return flags.Count > 0 && flags.All(isLogical => isLogical);
    }
}
