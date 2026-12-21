using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.CodeGen.CSharp.Queries;

/// <summary>名前付きクエリの Include 1 つを指す鍵（クエリ・リレーション・端）</summary>
/// <param name="QueryId">クエリの Id</param>
/// <param name="RelationshipId">Include が辿るリレーションの Id</param>
/// <param name="End">Include が辿る端</param>
public readonly record struct QueryIncludeKey(
    Guid QueryId,
    Guid RelationshipId,
    QueryIncludeEnd End
);

/// <summary>使えた Include を名指しする名前（控えた時点の図で求めたもの）</summary>
/// <param name="RelatedTableName">辿った先の表の名前</param>
/// <param name="ConstraintName">リレーションの DDL が付ける制約名</param>
public sealed record QueryIncludeLabel(string RelatedTableName, string ConstraintName);

/// <summary>図の名前付きクエリのうち、控えた時点で使えた Include の集まり</summary>
/// <remarks>
/// 図そのものは持たない。変更の後の図と比べるのに要るのは、使えた Include の鍵と、変更で消えうるリレーション・表を
/// 名指しする名前だけ（<see cref="QueryIncludeBreaks.Capture"/>）。
/// </remarks>
public sealed class QueryIncludeSnapshot
{
    /// <summary>使える Include を 1 つも持たない集まり</summary>
    public static QueryIncludeSnapshot Empty { get; } =
        new(new Dictionary<QueryIncludeKey, QueryIncludeLabel>());

    /// <summary>集まりを作る</summary>
    /// <param name="usable">使えた Include と、それを名指しする名前</param>
    internal QueryIncludeSnapshot(IReadOnlyDictionary<QueryIncludeKey, QueryIncludeLabel> usable)
    {
        Usable = usable;
    }

    /// <summary>使えた Include と、それを名指しする名前</summary>
    public IReadOnlyDictionary<QueryIncludeKey, QueryIncludeLabel> Usable { get; }
}

/// <summary>変更の前は使えて、変更の後は使えなくなった Include 1 つ</summary>
/// <param name="Query">Include を持つクエリ（変更の後の図のもの）</param>
/// <param name="End">Include が辿る端</param>
/// <param name="Label">Include を名指しする名前（変更の前の図で求めたもの）</param>
/// <param name="Kind">変更の後の違反の種類</param>
public sealed record QueryIncludeBreak(
    QueryDefinition Query,
    QueryIncludeEnd End,
    QueryIncludeLabel Label,
    QueryIncludeViolationKind Kind
);

/// <summary>
/// 図の編集で使えなくなった名前付きクエリの Include を探す（変更の前と後で、使えた Include が使えなくなったものを返す）
/// </summary>
/// <remarks>
/// <para>
/// 図の編集はクエリを書き換えない。リレーションの削除・表の削除・列の削除による列ペアのクリア・種別を多対多へ変える編集・
/// 列ペアの変更・辿った先の表の主キーを 1 列でなくす編集は、Include を書き換えずに残し、使えなくなった Include を名指しする
/// （列の削除とクエリの参照の <see cref="QueryColumnReferences"/> と同じ考え方）。生成は使えない Include を警告で外し、
/// クエリ定義ダイアログは名指しして OK を止める。
/// </para>
/// <para>
/// 使えるかの判定は <see cref="QueryIncludeRules.Resolve"/> だけを通し、写しを作らない。入口は図の編集の種類を数えず、
/// 変更の前に <see cref="Capture"/> で控えた集まりと変更の後の図を <see cref="Find"/> で比べる。MCP のツールホストと
/// 内蔵チャットのツールは呼び出しの前後で、GUI は履歴の世代が進むたびに比べる。
/// </para>
/// <para>
/// 名指しするのは、変更の後もクエリが持つ Include で、前は使えて今は使えないものだけ。表と一緒に消えたクエリ・利用者が外した
/// Include・前から使えなかった Include は数えない。変更の後に使えるようになった Include（削除の Undo など）も知らせない。
/// </para>
/// </remarks>
public static class QueryIncludeBreaks
{
    /// <summary>図の名前付きクエリのうち、使える Include を控える</summary>
    /// <param name="diagram">控える図</param>
    /// <remarks>Include を持つクエリが 1 つも無ければ、図を読まずに空の集まりを返す。</remarks>
    public static QueryIncludeSnapshot Capture(ErDiagram diagram)
    {
        ArgumentNullException.ThrowIfNull(diagram);

        return Snapshot(diagram, Evaluate(diagram));
    }

    /// <summary>控えた時点で使えて、変更の後の図で使えなくなった Include を返す（クエリの並び順・クエリの中は Include の指定順）</summary>
    /// <param name="before">変更の前に <see cref="Capture"/> で控えた集まり</param>
    /// <param name="after">変更の後の図</param>
    public static IReadOnlyList<QueryIncludeBreak> Find(
        QueryIncludeSnapshot before,
        ErDiagram after
    )
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        return before.Usable.Count == 0 ? [] : Breaks(before, Evaluate(after));
    }

    /// <summary>
    /// <see cref="Find"/> と、変更の後の図の <see cref="Capture"/> を、図の判定 1 回で返す（変更のたびに比べて控え直す入口が使う）
    /// </summary>
    /// <param name="before">前回控えた集まり</param>
    /// <param name="after">変更の後の図</param>
    public static (IReadOnlyList<QueryIncludeBreak> Breaks, QueryIncludeSnapshot After) Advance(
        QueryIncludeSnapshot before,
        ErDiagram after
    )
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        var resolved = Evaluate(after);

        return (
            before.Usable.Count == 0 ? [] : Breaks(before, resolved),
            Snapshot(after, resolved)
        );
    }

    /// <summary>判定の結果から、使える Include の集まりを作る</summary>
    private static QueryIncludeSnapshot Snapshot(
        ErDiagram diagram,
        IReadOnlyList<(QueryDefinition Query, QueryIncludeResolution Resolution)> resolved
    )
    {
        var usable = new List<(QueryIncludeKey Key, QueryIncludeTarget Target)>();

        foreach (var (query, resolution) in resolved)
        {
            foreach (var target in resolution.Targets)
            {
                usable.Add(
                    (new QueryIncludeKey(query.Id, target.Relationship.Id, target.End), target)
                );
            }
        }

        if (usable.Count == 0)
        {
            return QueryIncludeSnapshot.Empty;
        }

        var constraintNames = ConstraintNames.ResolveForeignKeyNamesById(
            diagram,
            IdentifierLengthLimits.ForDiagramTarget(diagram.TargetDbms)
        );
        var labels = new Dictionary<QueryIncludeKey, QueryIncludeLabel>();

        foreach (var (key, target) in usable)
        {
            labels.TryAdd(
                key,
                new QueryIncludeLabel(
                    target.Related.TableName,
                    constraintNames.GetValueOrDefault(target.Relationship.Id) ?? string.Empty
                )
            );
        }

        return new QueryIncludeSnapshot(labels);
    }

    /// <summary>判定の結果から、前回は使えて今は使えない Include を集める</summary>
    private static List<QueryIncludeBreak> Breaks(
        QueryIncludeSnapshot before,
        IReadOnlyList<(QueryDefinition Query, QueryIncludeResolution Resolution)> resolved
    )
    {
        var found = new List<QueryIncludeBreak>();

        foreach (var (query, resolution) in resolved)
        {
            var usableNow = resolution
                .Targets.Select(target => (target.Relationship.Id, target.End))
                .ToHashSet();
            var named = new HashSet<(Guid, QueryIncludeEnd)>();

            for (var index = 0; index < query.Includes.Count; index++)
            {
                var include = query.Includes[index];
                var pair = (include.RelationshipId, include.End);

                if (usableNow.Contains(pair) || !named.Add(pair))
                {
                    continue;
                }

                var label = before.Usable.GetValueOrDefault(
                    new QueryIncludeKey(query.Id, include.RelationshipId, include.End)
                );

                if (label is null)
                {
                    continue;
                }

                // 今使えない Include は、指定順の位置に違反を必ず持つ（使える組の重複は上で外した）
                var kind =
                    resolution
                        .Violations.FirstOrDefault(violation => violation.Index == index)
                        ?.Kind
                    ?? QueryIncludeViolationKind.UnknownRelationship;
                found.Add(new QueryIncludeBreak(query, include.End, label, kind));
            }
        }

        return found;
    }

    /// <summary>
    /// 図を変えたツールの応答へ足す英語の注意文（使えなくなった Include が無ければ null）。MCP のツールホストと内蔵チャットの
    /// ツールが同じ文を返す
    /// </summary>
    /// <param name="breaks"><see cref="Find"/> の結果</param>
    /// <param name="tableNameOf">クエリのテーブル名の引き当て（変更の後の図。引けなければクエリ名だけを書く）</param>
    public static string? Describe(
        IReadOnlyList<QueryIncludeBreak> breaks,
        Func<Guid, string?> tableNameOf
    )
    {
        ArgumentNullException.ThrowIfNull(breaks);
        ArgumentNullException.ThrowIfNull(tableNameOf);

        if (breaks.Count == 0)
        {
            return null;
        }

        var items = breaks.Select(found =>
            $"{QueryColumnReferences.QualifiedName(found.Query, tableNameOf)} includes {DescribeInclude(found)}: {DescribeReason(found)}"
        );

        return $"Named queries can no longer use these includes: {string.Join("; ", items)}. Fix them with set_query.";
    }

    /// <summary>
    /// 使えなくなった Include 1 つの短い名指し（「クエリ (辿った先の表)」。クエリは <paramref name="tableNameOf"/> で
    /// 「テーブル.クエリ」）。GUI のステータスバーがこの名前で並べる
    /// </summary>
    /// <param name="found">使えなくなった Include</param>
    /// <param name="tableNameOf">クエリのテーブル名の引き当て（引けなければクエリ名だけを書く）</param>
    public static string QualifiedName(QueryIncludeBreak found, Func<Guid, string?> tableNameOf)
    {
        ArgumentNullException.ThrowIfNull(found);
        ArgumentNullException.ThrowIfNull(tableNameOf);

        return $"{QueryColumnReferences.QualifiedName(found.Query, tableNameOf)} ({found.Label.RelatedTableName})";
    }

    /// <summary>図に Include を持つクエリがあるか</summary>
    private static bool HasIncludes(ErDiagram diagram) =>
        diagram.Queries.Any(query => query.Includes.Count > 0);

    /// <summary>Include を持ち、表が図にあるクエリごとの判定（クエリの並び順。Include を持つクエリが無ければ図を読まない）</summary>
    private static IReadOnlyList<(
        QueryDefinition Query,
        QueryIncludeResolution Resolution
    )> Evaluate(ErDiagram diagram) =>
        HasIncludes(diagram)
            ? QueryIncludeRules.ResolveAll(
                diagram.Entities,
                diagram.Relationships,
                diagram.Queries.Where(query => query.Includes.Count > 0)
            )
            : [];

    /// <summary>Include 1 つの英語の表記（「表 (parent|child, 制約名)」＝list_queries の Include と同じ形）</summary>
    private static string DescribeInclude(QueryIncludeBreak found)
    {
        var end = found.End == QueryIncludeEnd.Parent ? "parent" : "child";

        return found.Label.ConstraintName.Length == 0
            ? $"{found.Label.RelatedTableName} ({end})"
            : $"{found.Label.RelatedTableName} ({end}, {found.Label.ConstraintName})";
    }

    /// <summary>使えなくなった理由の英語の表記</summary>
    private static string DescribeReason(QueryIncludeBreak found) =>
        found.Kind switch
        {
            QueryIncludeViolationKind.UnknownRelationship => "the relationship was removed",
            QueryIncludeViolationKind.NotNavigable =>
                "the relationship no longer makes a navigation (it is many-to-many, has no single column pair, or a column of the pair is gone)",
            QueryIncludeViolationKind.RelatedKeyNotSingle =>
                $"table '{found.Label.RelatedTableName}' no longer has a single-column primary key",
            _ => "the include can no longer be used",
        };
}
