using QuickER.ViewModels;
using Xunit.Sdk;

namespace QuickER.Tests.Gui.UndoRedo;

/// <summary>
/// リレーションの番号・本数・基準との向き（<see cref="RelationshipViewModel.LaneIndex"/>・<see cref="RelationshipViewModel.LaneCount"/>・
/// <see cref="RelationshipViewModel.LaneReversed"/>）が図の並びから求め直した値と一致する不変条件
/// </summary>
/// <remarks>
/// <para>
/// 求め直しは仕様そのもの（同じ 2 表＝向きを問わない Id の組のリレーションを、図の並びの順に 0 から数え、
/// 組の最初のリレーションと起点が違うものを逆向きとする）で、製品の振り直しの写しを持たない。
/// 操作の往復の表（<see cref="UndoOperationRunner"/>）の各段が当てる。
/// </para>
/// <para>
/// 製品は番号をリレーションの増減の後と一括更新の終わりの 2 か所で振り直すので、どちらかを落とすと、
/// 作成・削除・Undo・Redo・丸ごと置換のどこかの行の段で番号が図と食い違って赤になる。
/// </para>
/// </remarks>
internal static class RelationshipLaneInvariant
{
    /// <summary>食い違うリレーションを名指しして赤にする</summary>
    /// <param name="vm">対象の図</param>
    /// <param name="where">失敗の文に添える場所</param>
    public static void Assert(MainViewModel vm, string where)
    {
        var problems = Problems(vm);

        if (problems.Count > 0)
        {
            throw new XunitException(
                $"{where}: リレーションの番号と本数が図の並びと食い違う: {string.Join("; ", problems)}"
            );
        }
    }

    /// <summary>食い違うリレーションの一覧（無ければ空）</summary>
    /// <param name="vm">対象の図</param>
    public static IReadOnlyList<string> Problems(MainViewModel vm)
    {
        var problems = new List<string>();
        var relationships = vm.Relationships.ToList();

        foreach (var relationship in relationships)
        {
            var siblings = relationships
                .Where(other => SameEndpoints(other, relationship))
                .ToList();
            var expectedIndex = siblings.IndexOf(relationship);
            var expectedCount = siblings.Count;

            // 基準は組の最初のリレーション。起点がそれと違えば逆向き（自己参照は逆にならない）
            var expectedReversed = relationship.Source.Id != siblings[0].Source.Id;

            if (
                relationship.LaneIndex != expectedIndex
                || relationship.LaneCount != expectedCount
                || relationship.LaneReversed != expectedReversed
            )
            {
                problems.Add(
                    $"{relationship.Source.TableName}→{relationship.Target.TableName}"
                        + $"（番号 {relationship.LaneIndex}/{relationship.LaneCount}・逆向き {relationship.LaneReversed}"
                        + $"・期待 {expectedIndex}/{expectedCount}・逆向き {expectedReversed}）"
                );
            }
        }

        return problems;
    }

    /// <summary>2 つのリレーションが同じ 2 表を結ぶか（向きを問わない）</summary>
    private static bool SameEndpoints(RelationshipViewModel left, RelationshipViewModel right) =>
        (left.Source.Id == right.Source.Id && left.Target.Id == right.Target.Id)
        || (left.Source.Id == right.Target.Id && left.Target.Id == right.Source.Id);
}
