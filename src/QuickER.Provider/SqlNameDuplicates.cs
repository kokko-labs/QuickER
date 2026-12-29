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

    /// <summary>修飾の無い表のスキーマを付けた名前と付けない名前で同じ表を 2 回書いた図なら、名指しで例外を投げる（差分同期と DDL の入口）</summary>
    /// <param name="entities">図の表</param>
    /// <param name="defaultSchema">修飾の無い表のスキーマ（分からなければ <c>null</c>＝断らない）</param>
    /// <exception cref="InvalidOperationException">同じ表を指す名前が 2 つ以上ある場合</exception>
    /// <remarks>
    /// どちらの表を DB の表と比べるかを決められず、残した側は新しい表の追加として、既にある表を作ろうとする。DDL の生成が断るのは、図が
    /// スキーマの名前を持つときだけ（持たない図の修飾の無い名前のスキーマは、スクリプトを流す接続が決める）。
    /// </remarks>
    public static void ValidateDefaultSchema(IReadOnlyList<Entity> entities, string? defaultSchema)
    {
        var groups = entities
            .GroupBy(entity =>
                SchemaNames.Key(
                    DefaultSchemaTables.WithoutDefaultSchema(entity.TableName, defaultSchema)
                )
            )
            .Where(group => group.Count() > 1)
            .Select(group =>
                string.Join(" and ", group.Select(entity => $"TABLE '{entity.TableName}'"))
            )
            .ToList();

        if (groups.Count > 0)
        {
            throw new InvalidOperationException(
                "The following tables are the same table in the database: "
                    + string.Join(", ", groups)
                    + $". A table name without a schema means a table in the '{defaultSchema}' schema."
                    + " Keep only one of them in the diagram."
            );
        }
    }

    /// <summary>DDL が作る制約の名前が DB で重なれば、制約と表を全部名指しして例外を投げる（DDL の入口）</summary>
    /// <param name="diagram">図（論理の制約を外した DB の図）</param>
    /// <param name="uniqueConstraintNames">一意制約の実効名（<see cref="ConstraintNames.ResolveUniqueConstraintNames"/>）</param>
    /// <param name="foreignKeyNames">外部キーの実効名（<see cref="ConstraintNames.ResolveForeignKeyNames"/>）</param>
    /// <param name="limit">識別子の長さの上限（DDL の方言の上限）</param>
    /// <param name="scope">DDL の方言の制約名の範囲（<see cref="DdlGeneratorBase.ConstraintNameScope"/>）</param>
    /// <param name="dialect">DDL の方言名（制約名の大文字小文字を区別するかと、作る制約を並べ替え・省くかを引く）</param>
    /// <param name="tableSchema">修飾の無い表を書くスキーマ（図が持たなければ <c>null</c>）</param>
    /// <exception cref="InvalidOperationException">名前の重なる制約がある場合</exception>
    /// <remarks>
    /// <para>
    /// 数えるのは DDL が文を出す制約だけ：主キー（いつも既定名）・一意制約（主キーと同じ列なので方言が省くものを除く）・列の組を解決できる
    /// 1 対多・1 対 1 の外部キー。論理の制約は DB に作らないので、呼ぶ前に図から外す。重なるかの判定は同期と同じ
    /// <see cref="ConstraintNameCollisions.Collide"/> で、DB が受ける組（PostgreSQL の別の表の外部キーなど）は断らない。
    /// </para>
    /// <para>
    /// MySQL の外部キーは、その列を先頭に持つキーが先に作られていれば自分の名前の索引を作らない。先に作られるのは、同じ表の主キー・一意制約と、
    /// 図の並びで前にあって列がより多い外部キーの索引。前の外部キーの列が同じなら、DB はその索引を後の外部キーの名前の索引へ置き換えるので、
    /// 数えない。
    /// </para>
    /// <para>
    /// 残余：図がスキーマの名前を持たないとき、修飾した表名と修飾の無い表名（SQL Server の <c>dbo.Orders</c> と <c>dbo_Orders</c>）の制約は、
    /// 修飾の無い名前のスキーマを DDL が知らないので比べない（DB が断る）。同期は宣言 <see cref="SyncDialectCapabilities.UnqualifiedTableSchema"/> で比べる。
    /// </para>
    /// </remarks>
    public static void ValidateConstraintNames(
        ErDiagram diagram,
        IReadOnlyDictionary<UniqueConstraint, string> uniqueConstraintNames,
        IReadOnlyDictionary<Relationship, string> foreignKeyNames,
        IdentifierLengthLimit limit,
        ConstraintNameScope scope,
        string dialect,
        string? tableSchema
    )
    {
        if (scope == ConstraintNameScope.None)
        {
            return;
        }

        var distinguishesCase = ConstraintNameCasing.DistinguishesCase(dialect);
        var groups = CreatedConstraints(
                diagram,
                uniqueConstraintNames,
                foreignKeyNames,
                limit,
                dialect
            )
            // 同じ名前になりうる制約だけを組で比べる（重なりの判定は下の Collide だけが決める）
            .GroupBy(use => SchemaNames.Key(use.Name))
            .Select(group => group.ToList())
            .Select(uses =>
                uses.Where(
                        (use, i) =>
                            uses.Where(
                                    (other, j) =>
                                        i != j
                                        && ConstraintNameCollisions.Collide(
                                            scope,
                                            distinguishesCase,
                                            InSameSchema,
                                            use,
                                            other
                                        )
                                )
                                .Any()
                    )
                    .ToList()
            )
            .Where(uses => uses.Count > 0)
            .Select(uses => string.Join(" and ", uses.Select(Describe)))
            .ToList();

        if (groups.Count > 0)
        {
            throw new InvalidOperationException(
                "The following constraints have the same name: "
                    + string.Join(", ", groups)
                    + ". The database refuses a second constraint with the same name."
                    + " Rename one of the constraints in the diagram."
                    + " A primary key takes its name from its table, so rename the table instead."
            );
        }

        static string Describe(ConstraintNameUse use) =>
            use.Kind switch
            {
                ConstraintNameKind.PrimaryKey => "PRIMARY KEY",
                ConstraintNameKind.UniqueConstraint => "UNIQUE",
                _ => "FOREIGN KEY",
            } + $" '{use.Name}' of TABLE '{use.Table}'";

        // 図がスキーマの名前を持たなければ、修飾した名前と修飾の無い名前は違うスキーマとみなす（修飾の無い名前のスキーマを DDL は知らない）
        bool InSameSchema(string first, string second)
        {
            var firstSchema =
                SchemaQualifiedName.Split(SchemaNames.ToStoredForm(first)).Schema ?? tableSchema;
            var secondSchema =
                SchemaQualifiedName.Split(SchemaNames.ToStoredForm(second)).Schema ?? tableSchema;

            return firstSchema is null || secondSchema is null
                ? firstSchema is null && secondSchema is null
                : SchemaNames.AreSame(firstSchema, secondSchema);
        }
    }

    /// <summary>DDL が文を出す制約の名前（表の並びで主キー・一意制約、続いて関係の並びで外部キー）</summary>
    private static List<ConstraintNameUse> CreatedConstraints(
        ErDiagram diagram,
        IReadOnlyDictionary<UniqueConstraint, string> uniqueConstraintNames,
        IReadOnlyDictionary<Relationship, string> foreignKeyNames,
        IdentifierLengthLimit limit,
        string dialect
    )
    {
        var created = new List<ConstraintNameUse>();

        // 表の Id → その表の主キー・一意制約の列の並びと、先に付ける外部キーの列の並び
        var indexes =
            new Dictionary<
                Guid,
                (List<IReadOnlyList<string>> Keys, List<IReadOnlyList<string>> ForeignKeys)
            >();

        foreach (var entity in diagram.Entities)
        {
            var keys = new List<IReadOnlyList<string>>();
            var primaryKey = entity.GetPrimaryKeyColumnsInOrder().Select(c => c.Name).ToList();
            indexes[entity.Id] = (keys, []);

            if (primaryKey.Count > 0)
            {
                keys.Add(primaryKey);
                created.Add(
                    new ConstraintNameUse(
                        ConstraintNames.PrimaryKey(entity.TableName, limit),
                        entity.TableName,
                        ConstraintNameKind.PrimaryKey
                    )
                );
            }

            var (uniques, _) = UniqueConstraintOnPrimaryKeyNote.Split(
                entity,
                UniqueConstraintNaming.ResolveAll(entity, uniqueConstraintNames, limit),
                dialect,
                UnsupportedFeature.Ddl
            );

            foreach (var unique in uniques)
            {
                keys.Add(unique.ColumnNames);
                created.Add(
                    new ConstraintNameUse(
                        unique.Name,
                        entity.TableName,
                        ConstraintNameKind.UniqueConstraint
                    )
                );
            }
        }

        foreach (
            var foreignKey in ForeignKeyColumnPairResolver.ResolveAll(
                diagram.Relationships,
                diagram.Entities
            )
        )
        {
            var pairs = ForeignKeyColumnOrder.ArrangeForDdl(
                foreignKey.ColumnPairs,
                foreignKey.Parent,
                dialect
            );
            var columns = ForeignKeyColumnPairResolver.ChildColumns(pairs).ToList();
            var (keys, earlier) = indexes[foreignKey.Child.Id];
            created.Add(
                new ConstraintNameUse(
                    foreignKeyNames[foreignKey.Relationship],
                    foreignKey.Child.TableName,
                    ConstraintNameKind.ForeignKey
                )
                {
                    UsesExistingIndex = keys.Concat(
                            earlier.Where(index => index.Count > columns.Count)
                        )
                        .Any(key => UniqueConstraintNaming.LeadsWith(key, columns)),
                }
            );
            earlier.Add(columns);
        }

        return created;
    }
}
