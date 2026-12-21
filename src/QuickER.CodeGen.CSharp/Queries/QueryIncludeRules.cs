using QuickER.Model;

namespace QuickER.CodeGen.CSharp.Queries;

/// <summary>
/// 名前付きクエリの Include（一緒に取るナビゲーション）の判定の正本
/// </summary>
/// <remarks>
/// <para>
/// 3 つの入口が同じ判定を通す：生成器は違反を Warning にしてその Include だけを外し（クエリは生成する）、
/// GUI のクエリ定義ダイアログは候補（<see cref="Candidates"/>）だけを選ばせて切れた参照を名指しし、
/// MCP / 内蔵チャットの <c>set_query</c> は違反を断る。写しを作ると、選べる Include と生成される Include が食い違う。
/// </para>
/// <para>
/// 使える形は、戻り形が一覧・単一で実装方式がミニ DSL のクエリだけ（<see cref="SupportsIncludes"/>）。生 SQL は
/// SQL Server の Include が QuickER の組み立てる 1 本の SQL（FOR JSON）で、利用者の SQL と組み合わせられない。
/// 指せるのは、クエリの表から直接たどれるナビゲーション（深さ 1）だけ。ナビゲーションを作るかの判定は生成器と
/// 同じ <see cref="NavigableRelationship"/> を通し、自己参照は子の一覧だけ（親参照を作らない）。
/// </para>
/// <para>
/// 辿った先の表は主キーが 1 列でなければならない（<see cref="RepositoryEntity.HasSinglePrimaryKey"/>）。QuickER 版
/// Repository とインメモリの Include の読み込みは辿った先の行を主キー 1 列で引くので、複合主キー・主キーなしの表は
/// 実行時に必ず例外になる（EF Core だけは複合主キーの表を読めるが、Include はどの実装先でも同じ答えを返す約束）。
/// </para>
/// </remarks>
public static class QueryIncludeRules
{
    /// <summary>このクエリの形で Include を使えるか（戻り形が一覧・単一で、実装方式がミニ DSL）</summary>
    /// <remarks>集約をまとめて読む印（<see cref="QueryDefinition.IncludeGraph"/>）も同じ判定で使えるかが決まる。</remarks>
    public static bool SupportsIncludes(
        QueryReturnShape returns,
        QueryImplementationKind implementation
    ) =>
        returns is QueryReturnShape.List or QueryReturnShape.Single
        && implementation == QueryImplementationKind.Dsl;

    /// <summary>Include に指せる候補（<see cref="Navigations"/> のうち辿った先の表の主キーが 1 列のもの。図のリレーションの順）</summary>
    /// <param name="entities">図の表</param>
    /// <param name="relationships">図のリレーション</param>
    /// <param name="entity">クエリの表</param>
    public static IReadOnlyList<QueryIncludeTarget> Candidates(
        IReadOnlyList<Entity> entities,
        IReadOnlyList<Relationship> relationships,
        Entity entity
    ) =>
        Navigations(entities, relationships, entity)
            .Where(target => RepositoryEntity.HasSinglePrimaryKey(target.Related))
            .ToList();

    /// <summary>表から直接たどれるナビゲーションの一覧（辿った先の表の主キーの形を問わない。図のリレーションの順）</summary>
    /// <param name="entities">図の表</param>
    /// <param name="relationships">図のリレーション</param>
    /// <param name="entity">クエリの表</param>
    /// <remarks>
    /// <para>
    /// 指定をリレーションと端へ読み替える入口（<c>set_query</c>）が使う。候補から引くと、主キーが 1 列でない表への
    /// 指定が「リレーションが無い」と読まれ、<see cref="Resolve"/> の違反
    /// <see cref="QueryIncludeViolationKind.RelatedKeyNotSingle"/> で名指しできない。
    /// </para>
    /// </remarks>
    public static IReadOnlyList<QueryIncludeTarget> Navigations(
        IReadOnlyList<Entity> entities,
        IReadOnlyList<Relationship> relationships,
        Entity entity
    )
    {
        var entitiesById = ToLookup(entities);
        var candidates = new List<QueryIncludeTarget>();

        foreach (var relationship in relationships)
        {
            if (
                NavigableRelationship.Classify(relationship, entitiesById, out var ends)
                    != NavigableRelationshipKind.Navigable
                || ends is null
            )
            {
                continue;
            }

            // 親の端（子の一覧・1 対 1 なら単一の子）を先に、子の端（親参照）を後に並べる
            if (ends.Source.Id == entity.Id)
            {
                candidates.Add(
                    new QueryIncludeTarget(
                        relationship,
                        QueryIncludeEnd.Child,
                        ends.Target,
                        relationship.Type == RelationshipType.OneToMany
                    )
                );
            }

            if (ends.Target.Id == entity.Id && NavigableRelationship.HasParentReference(ends))
            {
                candidates.Add(
                    new QueryIncludeTarget(relationship, QueryIncludeEnd.Parent, ends.Source, false)
                );
            }
        }

        return candidates;
    }

    /// <summary>クエリの Include を判定し、使える Include（指定順・重複なし）と違反を返す</summary>
    /// <param name="entities">図の表</param>
    /// <param name="relationships">図のリレーション</param>
    /// <param name="entity">クエリの表</param>
    /// <param name="query">判定するクエリ</param>
    /// <remarks>
    /// <para>
    /// 形が使えないクエリは、全部の Include を <see cref="QueryIncludeViolationKind.UnsupportedShape"/> の違反にする。
    /// 使える形のクエリは Include を 1 件ずつ、図に無いリレーション → ナビゲーションを作らないリレーション →
    /// 端が合わない → 辿った先の表の主キーが 1 列でない → 先に出た同じ組の重複、の順に判定する。
    /// </para>
    /// <para>
    /// 集約をまとめて読む印（<see cref="QueryDefinition.IncludeGraph"/>）も同じ形の判定（<see cref="SupportsIncludes"/>）で、
    /// 使える形なら <see cref="QueryIncludeResolution.IncludeGraph"/>、使えない形なら
    /// <see cref="QueryIncludeResolution.IncludeGraphRefused"/> を立てる。印は Include を 1 つずつ名指しする違反の種類に入れない
    /// （Include を持たない、クエリにつき 1 つの指定のため）。
    /// </para>
    /// </remarks>
    public static QueryIncludeResolution Resolve(
        IReadOnlyList<Entity> entities,
        IReadOnlyList<Relationship> relationships,
        Entity entity,
        QueryDefinition query
    ) =>
        ResolveCore(() => (ToLookup(entities), ToRelationshipLookup(relationships)), entity, query);

    /// <summary>
    /// 図の名前付きクエリをまとめて判定する（表が図にあるクエリだけ・クエリの並び順。判定は <see cref="Resolve"/> と同じ）
    /// </summary>
    /// <param name="entities">図の表</param>
    /// <param name="relationships">図のリレーション</param>
    /// <param name="queries">判定するクエリ</param>
    /// <remarks>
    /// 表とリレーションを Id で引く辞書を全部のクエリで 1 つだけ作る。図の編集のたびに全部のクエリを判定する入口
    /// （<see cref="QueryIncludeBreaks"/>）が使う（クエリごとに <see cref="Resolve"/> を呼ぶと、辞書を作る手間がクエリの数だけ掛かる）。
    /// </remarks>
    public static IReadOnlyList<(
        QueryDefinition Query,
        QueryIncludeResolution Resolution
    )> ResolveAll(
        IReadOnlyList<Entity> entities,
        IReadOnlyList<Relationship> relationships,
        IEnumerable<QueryDefinition> queries
    )
    {
        var entitiesById = ToLookup(entities);
        var lookups = (entitiesById, ToRelationshipLookup(relationships));
        var resolved = new List<(QueryDefinition, QueryIncludeResolution)>();

        foreach (var query in queries)
        {
            if (entitiesById.TryGetValue(query.EntityId, out var entity))
            {
                resolved.Add((query, ResolveCore(() => lookups, entity, query)));
            }
        }

        return resolved;
    }

    /// <summary>クエリの Include を判定する本体（表とリレーションの辞書は要るときだけ <paramref name="lookups"/> から取る）</summary>
    private static QueryIncludeResolution ResolveCore(
        Func<(
            Dictionary<Guid, Entity> Entities,
            Dictionary<Guid, Relationship> Relationships
        )> lookups,
        Entity entity,
        QueryDefinition query
    )
    {
        var targets = new List<QueryIncludeTarget>();
        var violations = new List<QueryIncludeViolation>();
        var supported = SupportsIncludes(query.Returns, query.Implementation);

        QueryIncludeResolution Result() =>
            new(
                targets,
                violations,
                IncludeGraph: query.IncludeGraph && supported,
                IncludeGraphRefused: query.IncludeGraph && !supported
            );

        if (query.Includes.Count == 0)
        {
            return Result();
        }

        if (!supported)
        {
            for (var index = 0; index < query.Includes.Count; index++)
            {
                violations.Add(
                    new QueryIncludeViolation(
                        index,
                        query.Includes[index],
                        QueryIncludeViolationKind.UnsupportedShape,
                        null
                    )
                );
            }

            return Result();
        }

        var (entitiesById, relationshipsById) = lookups();
        var seen = new HashSet<(Guid, QueryIncludeEnd)>();

        for (var index = 0; index < query.Includes.Count; index++)
        {
            var include = query.Includes[index];

            if (!relationshipsById.TryGetValue(include.RelationshipId, out var relationship))
            {
                violations.Add(
                    new QueryIncludeViolation(
                        index,
                        include,
                        QueryIncludeViolationKind.UnknownRelationship,
                        null
                    )
                );
                continue;
            }

            if (
                NavigableRelationship.Classify(relationship, entitiesById, out var ends)
                    != NavigableRelationshipKind.Navigable
                || ends is null
                || (
                    include.End == QueryIncludeEnd.Parent
                    && ends.Target.Id == entity.Id
                    && !NavigableRelationship.HasParentReference(ends)
                )
            )
            {
                violations.Add(
                    new QueryIncludeViolation(
                        index,
                        include,
                        QueryIncludeViolationKind.NotNavigable,
                        relationship
                    )
                );
                continue;
            }

            var onEnd =
                include.End == QueryIncludeEnd.Parent
                    ? ends.Target.Id == entity.Id
                    : ends.Source.Id == entity.Id;

            if (!onEnd)
            {
                violations.Add(
                    new QueryIncludeViolation(
                        index,
                        include,
                        QueryIncludeViolationKind.EndMismatch,
                        relationship
                    )
                );
                continue;
            }

            var related = include.End == QueryIncludeEnd.Parent ? ends.Source : ends.Target;

            if (!RepositoryEntity.HasSinglePrimaryKey(related))
            {
                violations.Add(
                    new QueryIncludeViolation(
                        index,
                        include,
                        QueryIncludeViolationKind.RelatedKeyNotSingle,
                        relationship
                    )
                );
                continue;
            }

            if (!seen.Add((relationship.Id, include.End)))
            {
                violations.Add(
                    new QueryIncludeViolation(
                        index,
                        include,
                        QueryIncludeViolationKind.Duplicate,
                        relationship
                    )
                );
                continue;
            }

            targets.Add(
                new QueryIncludeTarget(
                    relationship,
                    include.End,
                    related,
                    include.End == QueryIncludeEnd.Child
                        && relationship.Type == RelationshipType.OneToMany
                )
            );
        }

        return Result();
    }

    /// <summary>表を Id で引く辞書（Id の重複は先勝ち。読込検査が重複を断るので、手で組んだ図への防御）</summary>
    private static Dictionary<Guid, Entity> ToLookup(IReadOnlyList<Entity> entities)
    {
        var lookup = new Dictionary<Guid, Entity>();

        foreach (var entity in entities)
        {
            lookup.TryAdd(entity.Id, entity);
        }

        return lookup;
    }

    /// <summary>リレーションを Id で引く辞書（Id の重複は先勝ち）</summary>
    private static Dictionary<Guid, Relationship> ToRelationshipLookup(
        IReadOnlyList<Relationship> relationships
    )
    {
        var lookup = new Dictionary<Guid, Relationship>();

        foreach (var relationship in relationships)
        {
            lookup.TryAdd(relationship.Id, relationship);
        }

        return lookup;
    }
}

/// <summary>Include が指すナビゲーション 1 件</summary>
/// <param name="Relationship">辿るリレーション</param>
/// <param name="End">辿る端</param>
/// <param name="Related">辿った先の表（親参照なら親の表、子の一覧なら子の表）</param>
/// <param name="IsCollection">子の一覧か（1 対多の子の端だけ真。1 対 1 の子の端と親参照は単一）</param>
public sealed record QueryIncludeTarget(
    Relationship Relationship,
    QueryIncludeEnd End,
    Entity Related,
    bool IsCollection
);

/// <summary>Include の判定の違反の種類</summary>
public enum QueryIncludeViolationKind
{
    /// <summary>クエリの形で Include を使えない（一覧・単一でない、またはミニ DSL でない）</summary>
    UnsupportedShape,

    /// <summary>図に無いリレーションを指す</summary>
    UnknownRelationship,

    /// <summary>リレーションがナビゲーションを作らない（多対多・複合・列を解決できない・自己参照の親の端）</summary>
    NotNavigable,

    /// <summary>クエリの表がリレーションの指定の端に無い</summary>
    EndMismatch,

    /// <summary>辿った先の表（親参照なら親の表、子の端なら子の表）の主キーが 1 列でない（複合主キー・主キーなし）</summary>
    RelatedKeyNotSingle,

    /// <summary>同じリレーションと端の組が 2 回以上ある（2 件目以降）</summary>
    Duplicate,
}

/// <summary>Include の判定の違反 1 件</summary>
/// <param name="Index">クエリの Include の一覧の中の位置（0 始まり）</param>
/// <param name="Include">違反した Include</param>
/// <param name="Kind">違反の種類</param>
/// <param name="Relationship">指したリレーション（図に無い・形が使えないときは null）</param>
public sealed record QueryIncludeViolation(
    int Index,
    QueryInclude Include,
    QueryIncludeViolationKind Kind,
    Relationship? Relationship
);

/// <summary>Include の判定の結果</summary>
/// <param name="Targets">使える Include（指定順・重複なし）</param>
/// <param name="Violations">違反（指定順）</param>
/// <param name="IncludeGraph">集約をまとめて読むか（印があり、クエリの形で使える）</param>
/// <param name="IncludeGraphRefused">集約をまとめて読む印を、使えない形なので外したか</param>
public sealed record QueryIncludeResolution(
    IReadOnlyList<QueryIncludeTarget> Targets,
    IReadOnlyList<QueryIncludeViolation> Violations,
    bool IncludeGraph,
    bool IncludeGraphRefused
);
