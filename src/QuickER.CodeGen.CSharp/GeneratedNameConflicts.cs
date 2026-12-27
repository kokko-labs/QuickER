using QuickER.CodeGen.CSharp.Queries;
using QuickER.Model;

namespace QuickER.CodeGen.CSharp;

/// <summary>生成される名前の出どころの種類</summary>
internal enum GeneratedNameOriginKind
{
    /// <summary>表（型の名前・ルート名・同期の記述子・表のクラスの名前）</summary>
    Table,

    /// <summary>列（プロパティ・値オブジェクトの型・EditModel の派生名）</summary>
    Column,

    /// <summary>リレーション（ナビゲーション）</summary>
    Relationship,

    /// <summary>名前付きクエリ（射影の結果型）</summary>
    Query,

    /// <summary>生成コードが図に依らず使う名前</summary>
    Fixed,
}

/// <summary>生成される名前の出どころ（図の要素か、固定の名前）</summary>
/// <param name="Kind">種類</param>
/// <param name="Id">図の要素の Id（固定の名前は空）</param>
internal readonly record struct GeneratedNameOrigin(GeneratedNameOriginKind Kind, Guid Id)
{
    /// <summary>固定の名前</summary>
    public static GeneratedNameOrigin Fixed { get; } =
        new(GeneratedNameOriginKind.Fixed, Guid.Empty);
}

/// <summary>生成が断る、名前のぶつかりの種類（並びは、1 つの名前に理由が複数あるときに知らせる順）</summary>
internal enum GeneratedNameConflictKind
{
    /// <summary>2 つの要素から作る型が同じ名前になる</summary>
    TypeName,

    /// <summary>2 つの表のリモートのルート名が、大文字小文字だけ違う</summary>
    RouteName,

    /// <summary>生成コードの固定の型と同じ名前になる</summary>
    ReservedTypeName,

    /// <summary>名前付きクエリの射影の結果型と同じ名前になる</summary>
    QueryResultTypeName,

    /// <summary>1 つのクラスの 2 つのメンバー（列のプロパティどうしを含む）が、同じか大文字小文字だけ違う名前になる</summary>
    MemberName,
}

/// <summary>生成が断る、名前のぶつかり 1 件</summary>
/// <param name="Kind">種類</param>
/// <param name="ScopeId">メンバーのぶつかりなら、クラスを作る表の Id（型の名前など、図全体で比べるものは空）</param>
/// <param name="Name">ぶつかる生成名（大文字小文字だけ違うときは、出てきた順の最初の綴り）</param>
/// <param name="Origins">その名前を作る出どころ（同じ出どころが 2 つの名前を作れば 2 つ）</param>
internal sealed record GeneratedNameConflict(
    GeneratedNameConflictKind Kind,
    Guid ScopeId,
    string Name,
    IReadOnlyList<GeneratedNameOrigin> Origins
)
{
    /// <summary>同じぶつかりか（種類・範囲・綴り・出どころの組が同じ。出どころの並びは見ない）</summary>
    /// <param name="other">比べる相手</param>
    /// <remarks>
    /// 出どころを表・列の名前でなく Id で比べるので、表の名前を変えただけでは、その表の列どうしのぶつかりは別のものにならない。
    /// </remarks>
    public bool IsSameAs(GeneratedNameConflict other) =>
        Kind == other.Kind
        && ScopeId == other.ScopeId
        && string.Equals(Name, other.Name, StringComparison.Ordinal)
        && Origins.Count == other.Origins.Count
        && Sorted(Origins).SequenceEqual(Sorted(other.Origins));

    private static IEnumerable<GeneratedNameOrigin> Sorted(
        IEnumerable<GeneratedNameOrigin> origins
    ) => origins.OrderBy(origin => origin.Kind).ThenBy(origin => origin.Id);
}

/// <summary>
/// 図の名前から決まる、生成が断る名前のぶつかりを、生成の設定に依らずに集める
/// </summary>
/// <remarks>
/// <para>
/// 名前の入力の判定（<see cref="NameInputRules"/>）だけが使う。生成器は、これを通さずに自分の検査で断る。どちらも同じ部品
/// （<see cref="GeneratedTypeNames.Analyze"/>・<see cref="GeneratedMemberNames"/>・
/// ナビゲーションの名前付け・<see cref="QueryDefinitionRules.IsReservedResultTypeName"/>）を通し、違うのは条件の扱いだけ。
/// </para>
/// <para>
/// 条件つきで現れる名前（同期の記述子・一意制約・子の一覧・表の説明・EditModel に載らない型の列など）は、条件が全部成り立つと
/// みなす。設定を後から変えても、入力で通した名前を生成が断らないようにするため。
/// </para>
/// <para>生成が警告だけを出して通す組（DbSet の名前・表示名のヘルパ・大文字小文字だけ違う型の名前）は集めない。</para>
/// </remarks>
internal static class GeneratedNameConflicts
{
    private static readonly CSharpNameConverter NameConverter = new();

    /// <summary>図の全部のぶつかり（種類の順）</summary>
    /// <param name="diagram">図</param>
    public static IReadOnlyList<GeneratedNameConflict> Find(ErDiagram diagram)
    {
        var conflicts = new List<GeneratedNameConflict>();
        AddTypeNames(diagram, conflicts);
        AddQueryResultTypeNames(diagram, conflicts);

        var navigations = CollectNavigations(diagram);

        foreach (
            var entity in diagram.Entities.Where(entity =>
                !string.IsNullOrWhiteSpace(entity.TableName)
            )
        )
        {
            AddMemberNames(entity, navigations[entity.Id].ToList(), conflicts);
        }

        // 1 つの原因は、Entity と EditModel・列のインターフェイスで同じ名前のぶつかりとして重なって現れる
        return
        [
            .. conflicts
                .Aggregate(
                    new List<GeneratedNameConflict>(),
                    (kept, conflict) =>
                    {
                        if (!kept.Exists(conflict.IsSameAs))
                        {
                            kept.Add(conflict);
                        }

                        return kept;
                    }
                )
                .OrderBy(conflict => conflict.Kind),
        ];
    }

    private static void AddTypeNames(ErDiagram diagram, List<GeneratedNameConflict> conflicts)
    {
        var report = GeneratedTypeNames.Analyze(diagram.Entities);

        if (
            report.Collisions.Count == 0
            && report.Reserved.Count == 0
            && report.RouteCaseCollisions.Count == 0
        )
        {
            return;
        }

        // 型の名前の検査は出どころを名前で返すので、図の要素へ引き直す（同じ名前の要素が 2 つあれば両方）
        var origins = diagram
            .Entities.SelectMany(entity =>
                entity
                    .Columns.Select(column =>
                        (
                            Source: new GeneratedTypeNameSource(entity.TableName, column.Name),
                            Origin: ColumnOrigin(column)
                        )
                    )
                    .Prepend(
                        (
                            Source: new GeneratedTypeNameSource(entity.TableName, null),
                            Origin: TableOrigin(entity)
                        )
                    )
            )
            .ToLookup(pair => pair.Source, pair => pair.Origin);

        IReadOnlyList<GeneratedNameOrigin> OriginsOf(
            IEnumerable<GeneratedTypeNameSource> sources
        ) => [.. sources.Distinct().SelectMany(source => origins[source])];

        foreach (var collision in report.Collisions)
        {
            conflicts.AddRange(
                collision.Names.Select(name => new GeneratedNameConflict(
                    GeneratedNameConflictKind.TypeName,
                    Guid.Empty,
                    name,
                    OriginsOf(collision.Sources)
                ))
            );
        }

        foreach (var collision in report.RouteCaseCollisions)
        {
            conflicts.Add(
                new GeneratedNameConflict(
                    GeneratedNameConflictKind.RouteName,
                    Guid.Empty,
                    collision.RouteNames[0],
                    OriginsOf(
                        collision.Tables.Select(table => new GeneratedTypeNameSource(table, null))
                    )
                )
            );
        }

        foreach (var use in report.Reserved)
        {
            conflicts.Add(
                new GeneratedNameConflict(
                    GeneratedNameConflictKind.ReservedTypeName,
                    Guid.Empty,
                    use.Name,
                    [.. OriginsOf(use.Sources), GeneratedNameOrigin.Fixed]
                )
            );
        }
    }

    /// <summary>名前付きクエリの射影の結果型と、表・列から作る型のぶつかり（固定の名前とのぶつかりは、表・列の名前では起きない）</summary>
    private static void AddQueryResultTypeNames(
        ErDiagram diagram,
        List<GeneratedNameConflict> conflicts
    )
    {
        var queries = diagram
            .Queries.Where(query =>
                query.Returns == QueryReturnShape.Projection
                && !string.IsNullOrEmpty(query.ResultTypeName)
            )
            .ToList();

        if (queries.Count == 0)
        {
            return;
        }

        foreach (var entity in diagram.Entities)
        {
            var tableNames = new HashSet<string>(StringComparer.Ordinal);
            GeneratedTypeNames.AddForTable(entity.TableName, tableNames);

            foreach (var query in queries)
            {
                var name = query.ResultTypeName!;
                var queryOrigin = new GeneratedNameOrigin(GeneratedNameOriginKind.Query, query.Id);

                if (tableNames.Contains(name))
                {
                    Add(name, TableOrigin(entity), queryOrigin);
                }

                foreach (
                    var column in entity.Columns.Where(column =>
                        NameConverter.ToValueObjectClassName(column.Name) == name
                    )
                )
                {
                    Add(name, ColumnOrigin(column), queryOrigin);
                }
            }
        }

        void Add(string name, params GeneratedNameOrigin[] origins) =>
            conflicts.Add(
                new GeneratedNameConflict(
                    GeneratedNameConflictKind.QueryResultTypeName,
                    Guid.Empty,
                    name,
                    origins
                )
            );
    }

    private static void AddMemberNames(
        Entity entity,
        IReadOnlyList<GeneratedMemberName<GeneratedNameOrigin>> navigations,
        List<GeneratedNameConflict> conflicts
    )
    {
        var entityClassName = NameConverter.ToEntityClassName(entity.TableName);
        List<GeneratedMemberName<GeneratedNameOrigin>> columns =
        [
            .. entity
                .Columns.Where(column => !string.IsNullOrWhiteSpace(column.Name))
                .Select(column => new GeneratedMemberName<GeneratedNameOrigin>(
                    NameConverter.ToPropertyName(column.Name),
                    ColumnOrigin(column)
                )),
        ];

        AddDuplicates(
            entityClassName,
            GeneratedMemberNames.ForEntity(
                columns,
                navigations,
                hasDefaultDisplayName: true,
                FixedOrigin
            )
        );
        AddDuplicates(GeneratedTypeNames.ToColumnsInterfaceName(entityClassName), columns);
        AddDuplicates(
            NameConverter.ToEditModelClassName(entity.TableName),
            GeneratedMemberNames.ForEditModel(
                columns,
                navigations,
                EditModelFixedMemberConditions.All,
                FixedOrigin
            )
        );
        AddDuplicates(
            CSharpGenerationModelBuilder.SyncTablesClassName,
            GeneratedMemberNames.ForSyncTables(
                new GeneratedMemberName<GeneratedNameOrigin>(
                    GeneratedTypeNames.ToRepositoryName(entityClassName),
                    TableOrigin(entity)
                ),
                FixedOrigin,
                FixedOrigin
            ),
            isTableClass: false
        );

        foreach (
            var (spellings, origins) in GeneratedMemberNames.FindCaseVariants(
                GeneratedMemberNames.ForEntityJson(columns, navigations, FixedOrigin)
            )
        )
        {
            Add(spellings[0], origins);
        }

        void AddDuplicates(
            string className,
            IEnumerable<GeneratedMemberName<GeneratedNameOrigin>> members,
            bool isTableClass = true
        )
        {
            var classOrigin = isTableClass ? TableOrigin(entity) : GeneratedNameOrigin.Fixed;

            foreach (
                var (name, origins) in GeneratedMemberNames.FindDuplicates(
                    className,
                    classOrigin,
                    members
                )
            )
            {
                Add(name, origins);
            }
        }

        void Add(string name, IReadOnlyList<GeneratedNameOrigin> origins) =>
            conflicts.Add(
                new GeneratedNameConflict(
                    GeneratedNameConflictKind.MemberName,
                    entity.Id,
                    name,
                    origins
                )
            );

        static GeneratedNameOrigin FixedOrigin(string name) => GeneratedNameOrigin.Fixed;
    }

    /// <summary>表の Id → その表のクラスが持つナビゲーション（名前は生成器と同じ関数で決める）</summary>
    /// <remarks>
    /// グラフ保存の対象にしない印のあるリレーションも、印が無いものとして数える（印を外しても名前を入力し直さないため）。
    /// </remarks>
    private static ILookup<Guid, GeneratedMemberName<GeneratedNameOrigin>> CollectNavigations(
        ErDiagram diagram
    )
    {
        var names = CSharpGenerationModelBuilder.ResolveNavigationNames(diagram);

        return diagram
            .Relationships.Where(relationship => names.ContainsKey(relationship.Id))
            .SelectMany(relationship =>
            {
                var origin = new GeneratedNameOrigin(
                    GeneratedNameOriginKind.Relationship,
                    relationship.Id
                );
                var (principal, dependent) = names[relationship.Id];

                return new[]
                {
                    (relationship.SourceEntityId, Name: principal, origin),
                    (relationship.TargetEntityId, Name: dependent, origin),
                };
            })
            .ToLookup(
                item => item.Item1,
                item => new GeneratedMemberName<GeneratedNameOrigin>(item.Name, item.origin)
            );
    }

    private static GeneratedNameOrigin TableOrigin(Entity entity) =>
        new(GeneratedNameOriginKind.Table, entity.Id);

    private static GeneratedNameOrigin ColumnOrigin(Column column) =>
        new(GeneratedNameOriginKind.Column, column.Id);
}
