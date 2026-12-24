using QuickER.CodeGen.CSharp.Queries;
using QuickER.Model;

namespace QuickER.Services;

/// <summary>条件に残っていた、どのカラムも指さない名前が、改名でカラムを指すようになる箇所を探す</summary>
/// <remarks>
/// <para>
/// 切れた参照の名前へカラムを戻す正しい直し方でも、気づかずに同じ名前を付けた改名でも同じ形になり、図からは見分けられない。
/// 改名は断らず、起きたことを知らせる。
/// </para>
/// <para>
/// 名前の欄・検索の置換（1 件ずつと一括）が、条件が改名に追従する前に呼ぶ（追従した後は、前から在った名前と、追従で書いた
/// 名前を見分けられない）。条件の読み方は <see cref="QueryColumnReferences.FindInCondition"/> と同じで、読めない条件・生 SQL・
/// 手動実装のクエリは数えない。
/// </para>
/// </remarks>
internal static class ConditionNewReferences
{
    /// <summary>改名したカラムを指すようになる条件（改名の順。カラム 1 つにつき 1 件）</summary>
    /// <param name="renames">改名（図に当てる前でも当てた後でもよい）</param>
    /// <param name="queries">条件が追従する前の名前付きクエリ</param>
    public static IReadOnlyList<ConditionNewReference> Find(
        IReadOnlyList<ElementRename> renames,
        IEnumerable<QueryDefinition> queries
    )
    {
        var conditions = queries
            .Where(query =>
                query is { Implementation: QueryImplementationKind.Dsl, Condition: not null }
            )
            .ToLookup(query => query.EntityId);
        var found = new List<ConditionNewReference>();

        foreach (var table in renames.ToLookup(rename => rename.Entity))
        {
            if (!conditions.Contains(table.Key.Id))
            {
                continue;
            }

            var columnRenames = table.Where(rename => rename.Column is not null).ToList();
            var oldNames = columnRenames.ToDictionary(
                rename => rename.Column!,
                rename => rename.OldName
            );

            // 改名の前に在った名前（大文字小文字だけの改名では自分、一括の連鎖ではほかのカラム）は、切れた参照ではない
            var namesBefore = table
                .Key.Columns.Select(column => oldNames.GetValueOrDefault(column, column.Name))
                .ToHashSet(SchemaNames.Comparer);

            foreach (
                var rename in columnRenames.Where(rename => !namesBefore.Contains(rename.NewName))
            )
            {
                var matched = conditions[table.Key.Id]
                    .Where(query =>
                        QueryColumnReferences.FindInCondition(query.Condition!, rename.NewName)
                            is { Count: > 0 }
                    )
                    .ToList();

                if (matched.Count > 0)
                {
                    found.Add(new ConditionNewReference(rename, matched));
                }
            }
        }

        return found;
    }
}

/// <summary>改名したカラムを指すようになる条件 1 件</summary>
/// <param name="Rename">カラムの改名</param>
/// <param name="Queries">条件に新しい名前が前から在ったクエリ（クエリの並びの順）</param>
internal sealed record ConditionNewReference(
    ElementRename Rename,
    IReadOnlyList<QueryDefinition> Queries
);
