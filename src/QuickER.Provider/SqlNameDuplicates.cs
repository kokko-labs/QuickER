using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.Provider;

/// <summary>
/// 図が同じ名前の表・表の中で同じ名前の列を持てば、名指しで図全体を断る（DDL 生成と差分同期の入口）
/// </summary>
/// <remarks>
/// 判定は Model の <see cref="DiagramNameDuplicates"/>（名前の同一性は <see cref="SchemaNames"/>）で、ここは例外文を組むだけ。
/// DDL は同じ表・列を 2 回作ろうとして DB に断られ、差分は名前で表を組めずに同じ表の追加を 2 つ出すので、どちらも入口で止める。
/// 5 方言とも同じ扱い（方言の宣言に差を持たせない）。
/// </remarks>
public static class SqlNameDuplicates
{
    /// <summary>同じ名前の表・列があれば名指しで例外を投げる</summary>
    /// <param name="entities">図の表</param>
    /// <exception cref="InvalidOperationException">同じ名前の表・列がある場合</exception>
    public static void Validate(IReadOnlyList<Entity> entities)
    {
        var groups = DiagramNameDuplicates
            .Tables(entities)
            .Select(names => string.Join(" and ", names.Select(name => $"TABLE '{name}'")))
            .Concat(
                DiagramNameDuplicates
                    .Columns(entities)
                    .Select(group =>
                        string.Join(
                            " and ",
                            group.ColumnNames.Select(name => $"COLUMN '{group.TableName}'.'{name}'")
                        )
                    )
            )
            .ToList();

        if (groups.Count > 0)
        {
            throw new InvalidOperationException(
                "The following tables or columns have the same name: "
                    + string.Join(", ", groups)
                    + ". Names that differ only in letter case or in leading and trailing spaces are the same name."
                    + " Give each of them a distinct name in the diagram."
            );
        }
    }

    /// <summary>既定の主キー名が同じになる表があれば名指しで例外を投げる（主キーの名前がスキーマで重なってはいけない方言の DDL の入口）</summary>
    /// <param name="entities">図の表</param>
    /// <param name="limit">識別子の長さの上限（DDL の方言の上限）</param>
    /// <exception cref="InvalidOperationException">既定の主キー名が同じになる表がある場合</exception>
    /// <remarks>
    /// 判定は Model の <see cref="ConstraintNames.CollidingDefaultPrimaryKeyNames"/> で、ここは例外文を組むだけ。
    /// 主キーの名前は図に保存せず DDL がいつも既定名を付けるので、表名を変えるほかに避ける手は無い。
    /// </remarks>
    public static void ValidateDefaultPrimaryKeyNames(
        IReadOnlyList<Entity> entities,
        IdentifierLengthLimit limit
    )
    {
        var collisions = ConstraintNames.CollidingDefaultPrimaryKeyNames(entities, limit);

        if (collisions.Count > 0)
        {
            throw new InvalidOperationException(
                "The following tables get the same default primary key name: "
                    + string.Join(
                        ", ",
                        collisions.Select(collision =>
                            $"PRIMARY KEY '{collision.Name}' of "
                            + string.Join(
                                " and ",
                                collision.TableNames.Select(name => $"TABLE '{name}'")
                            )
                        )
                    )
                    + ". The database refuses a second constraint with the same name."
                    + " Rename one of the tables in the diagram."
            );
        }
    }
}
