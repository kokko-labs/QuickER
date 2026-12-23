using QuickER.CodeGen.CSharp.Queries;
using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.Services;

/// <summary>改名の後も、書き換えられずに古い名前が残った箇所を探す</summary>
/// <remarks>
/// <para>
/// 改名で書き換わらないのは、保存した外部キー名・一意制約名・名前付きクエリの生 SQL と、新しい名前を条件の中で読めないために
/// 追従しなかった簡易 DSL の条件。生 SQL は構文を読まず語の一致で探すので、同じ綴りの別の物に当たることがある
/// （知らせる文は「残っているかもしれない」と書き、書き換えはしない）。
/// </para>
/// <para>
/// 制約名は改名した要素につながる制約だけを見る。カラムの改名では、そのカラムのテーブルのクエリと、SQL にそのテーブルの名前が
/// 現れるクエリだけを見る。<c>Id</c> のような名前はどのテーブルにもあり、全部のクエリを見ると関係のないクエリが並ぶ。
/// </para>
/// </remarks>
internal static class RenameLeftovers
{
    /// <summary>古い名前が残った箇所（外部キー名・一意制約名・クエリの順。制約 1 つ・クエリ 1 つにつき 1 件）</summary>
    /// <param name="renames">当てた改名</param>
    /// <param name="diagram">改名と、条件の追従を当てた後の図</param>
    public static IReadOnlyList<RenameLeftover> Find(
        IReadOnlyList<ElementRename> renames,
        ErDiagram diagram
    )
    {
        var byElement = renames.ToDictionary(rename => rename.Column?.Id ?? rename.Entity.Id);
        var leftovers = new List<RenameLeftover>();

        foreach (var relationship in diagram.Relationships)
        {
            AddConstraint(
                RenameLeftoverKind.ForeignKey,
                relationship.ConstraintName,
                [
                    relationship.TargetEntityId,
                    relationship.SourceEntityId,
                    .. relationship.ColumnPairs.SelectMany(pair =>
                        new[] { pair.TargetColumnId, pair.SourceColumnId }
                    ),
                ]
            );
        }

        foreach (var entity in diagram.Entities)
        {
            foreach (var constraint in entity.UniqueConstraints)
            {
                AddConstraint(
                    RenameLeftoverKind.UniqueConstraint,
                    constraint.Name,
                    [entity.Id, .. constraint.ColumnIds]
                );
            }
        }

        AddQueries(renames, diagram, leftovers);

        return leftovers;

        void AddConstraint(RenameLeftoverKind kind, string? name, IEnumerable<Guid> elementIds)
        {
            if (string.IsNullOrEmpty(name))
            {
                return;
            }

            var oldNames = elementIds
                .Distinct()
                .Select(id => byElement.GetValueOrDefault(id))
                .OfType<ElementRename>()
                .Select(rename => TermsOf(rename))
                .Where(terms =>
                    Remains(
                        name,
                        ConstraintNames.SafeName(terms.Old),
                        ConstraintNames.SafeName(terms.New),
                        isSql: false
                    )
                )
                .Select(terms => terms.Old);

            Add(leftovers, kind, name, oldNames);
        }
    }

    /// <summary>古い名前が残った名前付きクエリを足す</summary>
    private static void AddQueries(
        IReadOnlyList<ElementRename> renames,
        ErDiagram diagram,
        List<RenameLeftover> leftovers
    )
    {
        if (diagram.Queries.Count == 0)
        {
            return;
        }

        var tableNameOf = QueryColumnReferences.TableNameLookup(diagram.Entities);
        var tables = renames
            .GroupBy(rename => rename.Entity)
            .Select(group =>
            {
                var tableRename = group.FirstOrDefault(rename => rename.Column is null);
                var newName = tableRename?.NewName ?? group.Key.TableName;
                var oldName = tableRename?.OldName ?? newName;

                return new RenamedTable(
                    group.Key.Id,
                    tableRename,
                    group.Where(rename => rename.Column is not null).ToList(),
                    new[] { oldName, newName }
                        .Select(name => SchemaQualifiedName.Split(name).Name)
                        .Distinct(SchemaNames.Comparer)
                        .OfType<string>()
                        .ToList()
                );
            })
            .ToList();

        foreach (var query in diagram.Queries)
        {
            var displayName = QueryColumnReferences.QualifiedName(query, tableNameOf);

            if (query.Implementation == QueryImplementationKind.Sql)
            {
                Add(
                    leftovers,
                    RenameLeftoverKind.RawSql,
                    displayName,
                    query
                        .Sql.Values.Select(WithoutQuotes)
                        .SelectMany(sql => tables.SelectMany(table => InSql(query, sql, table)))
                );
            }
            else if (
                query is { Implementation: QueryImplementationKind.Dsl, Condition: { } condition }
            )
            {
                Add(
                    leftovers,
                    RenameLeftoverKind.Condition,
                    displayName,
                    tables
                        .Where(table => table.EntityId == query.EntityId)
                        .SelectMany(table => table.Columns)
                        .Where(rename => RemainsInCondition(condition, rename))
                        .Select(rename => rename.OldName)
                );
            }
        }
    }

    /// <summary>生 SQL に残った、テーブル 1 つとそのカラムの古い名前</summary>
    private static IEnumerable<string> InSql(QueryDefinition query, string sql, RenamedTable table)
    {
        if (table.TableRename is { } tableRename)
        {
            var terms = TermsOf(tableRename);

            if (Remains(sql, terms.Old, terms.New, isSql: true))
            {
                yield return terms.Old;
            }
        }

        if (
            table.Columns.Count == 0
            || (
                query.EntityId != table.EntityId
                && !table.Names.Any(name => FindWords(sql, name, isSql: true).Any())
            )
        )
        {
            yield break;
        }

        foreach (var rename in table.Columns)
        {
            if (Remains(sql, rename.OldName, rename.NewName, isSql: true))
            {
                yield return rename.OldName;
            }
        }
    }

    /// <summary>簡易 DSL の条件が、改名の後も古いカラム名を使っているか</summary>
    /// <remarks>
    /// 新しい名前を条件で読めるなら条件は追従しているので、同じ綴りが残っていても改名した別のカラムを指す。
    /// 構文エラーの条件は追従しないので、語の一致で探す。
    /// </remarks>
    private static bool RemainsInCondition(string condition, ElementRename rename)
    {
        var references = QueryColumnReferences.FindInCondition(condition, rename.OldName);

        return references is null
            ? Remains(condition, rename.OldName, rename.NewName, isSql: true)
            : references.Count > 0 && !QueryConditionParser.IsReadableColumnName(rename.NewName);
    }

    /// <summary>改名の前後の、探す語</summary>
    /// <remarks>
    /// テーブル名はスキーマを除いた部分で探す（SQL と制約名はスキーマを書かないことが多い）。
    /// テーブルの部分が変わっていなければ（スキーマだけの改名）、スキーマを付けた名前で探す。
    /// </remarks>
    private static (string Old, string New) TermsOf(ElementRename rename)
    {
        if (rename.Column is not null)
        {
            return (rename.OldName, rename.NewName);
        }

        var oldTable = SchemaQualifiedName.Split(rename.OldName).Name;
        var newTable = SchemaQualifiedName.Split(rename.NewName).Name;

        return SchemaNames.AreSame(oldTable, newTable)
            ? (rename.OldName, rename.NewName)
            : (oldTable, newTable);
    }

    /// <summary>古い名前が、新しい名前の一部としてではなく現れるか</summary>
    private static bool Remains(string text, string oldName, string newName, bool isSql)
    {
        var newPlaces = FindWords(text, newName, isSql).ToList();

        return FindWords(text, oldName, isSql)
            .Any(start =>
                !newPlaces.Any(place =>
                    place <= start && start + oldName.Length <= place + newName.Length
                )
            );
    }

    /// <summary>名前が、区切りに挟まれた語として現れる位置（大文字小文字を区別しない）</summary>
    /// <param name="text">探す先</param>
    /// <param name="name">名前</param>
    /// <param name="isSql">
    /// SQL の中か（<c>_</c> を名前の一部とみなし、<c>@</c> で始まるパラメータを除く。制約名では <c>_</c> も区切り）
    /// </param>
    private static IEnumerable<int> FindWords(string text, string name, bool isSql)
    {
        foreach (var start in NameReplacement.FindOccurrences(text, name, caseSensitive: false))
        {
            var end = start + name.Length;

            if (
                (start == 0 || IsSeparator(text[start - 1]))
                && (end == text.Length || IsSeparator(text[end]))
                && !(isSql && start > 0 && text[start - 1] == '@')
            )
            {
                yield return start;
            }
        }

        bool IsSeparator(char ch) => !char.IsLetterOrDigit(ch) && !(isSql && ch == '_');
    }

    /// <summary>識別子の引用符を除いた SQL（<c>[dbo].[Orders]</c> を <c>dbo.Orders</c> として探すため）</summary>
    private static string WithoutQuotes(string sql) =>
        string.Concat(sql.Where(ch => ch is not ('[' or ']' or '"' or '`')));

    /// <summary>古い名前が 1 つでも残っていれば、1 件にまとめて足す</summary>
    private static void Add(
        List<RenameLeftover> leftovers,
        RenameLeftoverKind kind,
        string name,
        IEnumerable<string> oldNames
    )
    {
        var distinct = oldNames.Distinct(SchemaNames.Comparer).OfType<string>().ToList();

        if (distinct.Count > 0)
        {
            leftovers.Add(new RenameLeftover(kind, name, distinct));
        }
    }

    /// <summary>テーブル 1 つの中の改名</summary>
    /// <param name="EntityId">テーブルの Id</param>
    /// <param name="TableRename">テーブルの改名（改名していなければ null）</param>
    /// <param name="Columns">カラムの改名</param>
    /// <param name="Names">SQL の中で探す、スキーマを除いた新旧のテーブル名</param>
    private sealed record RenamedTable(
        Guid EntityId,
        ElementRename? TableRename,
        IReadOnlyList<ElementRename> Columns,
        IReadOnlyList<string> Names
    );
}

/// <summary>古い名前が残った箇所の種類</summary>
internal enum RenameLeftoverKind
{
    /// <summary>保存した外部キー名</summary>
    ForeignKey,

    /// <summary>保存した一意制約名</summary>
    UniqueConstraint,

    /// <summary>名前付きクエリの生 SQL</summary>
    RawSql,

    /// <summary>名前付きクエリの簡易 DSL の条件</summary>
    Condition,
}

/// <summary>古い名前が残った箇所 1 件</summary>
/// <param name="Kind">箇所の種類</param>
/// <param name="Name">制約名か、「テーブル.クエリ」の名前</param>
/// <param name="OldNames">残った古い名前</param>
internal sealed record RenameLeftover(
    RenameLeftoverKind Kind,
    string Name,
    IReadOnlyList<string> OldNames
);
