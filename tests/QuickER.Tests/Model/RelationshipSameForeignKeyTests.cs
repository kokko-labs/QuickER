using AwesomeAssertions;
using QuickER.Model;
using Xunit;

namespace QuickER.Tests.Model;

/// <summary><see cref="Relationship.FindSameForeignKey"/> の契約（同じ外部キーとみなす形・みなさない形）を検証するテストクラス</summary>
/// <remarks>
/// <para>
/// 図はメモリの上で組み、列ペアの列 Id は表に属させない（関数は Id だけを比べる）。
/// 入口（GUI の列ペアの編集・両ホストの <c>add_relationship</c>）から届かない形も、関数の契約として行に置く。
/// 入口の振る舞いは <c>UndoOperationTests</c> と <c>ToolScenarioTests</c> の行が受ける。
/// </para>
/// </remarks>
public class RelationshipSameForeignKeyTests
{
    /// <summary>行の中の名前から決まった Id を引く表（親 P・Q、子 C・D、列 p1・p2・c1・c2）</summary>
    private static readonly Dictionary<string, Guid> Ids = new[]
    {
        "P",
        "Q",
        "C",
        "D",
        "p1",
        "p2",
        "c1",
        "c2",
    }.ToDictionary(name => name, _ => Guid.NewGuid());

    /// <summary>行が組むリレーション 1 本</summary>
    /// <param name="Name">名前（期待の答えで名指す。候補と同じ名前の既存は候補と同じ Id）</param>
    /// <param name="Source">親の表（P か Q）</param>
    /// <param name="Target">子の表（C か D）</param>
    /// <param name="Pairs">列ペア（「親列>子列」の並び）</param>
    /// <param name="Type">種別</param>
    /// <param name="IsLogical">論理の印</param>
    public sealed record Spec(
        string Name,
        string Source,
        string Target,
        string[] Pairs,
        RelationshipType Type = RelationshipType.OneToMany,
        bool IsLogical = false
    );

    /// <summary>契約の行</summary>
    /// <param name="Id">行の名前</param>
    /// <param name="Existing">図の既存のリレーション（並びの順）</param>
    /// <param name="Candidate">候補（名前は cand）</param>
    /// <param name="Expected">見つかる既存の名前（見つからなければ null）</param>
    public sealed record Row(string Id, Spec[] Existing, Spec Candidate, string? Expected)
    {
        public override string ToString() => Id;
    }

    /// <summary>
    /// 契約の行。見つかる形（同じ親子・同じ集合）と、見つからない形（親・子・集合が違う・多対多・列ペアが空・候補そのもの）を並べる
    /// </summary>
    public static TheoryData<Row> Rows =>
        new()
        {
            // 同じ親子・同じ集合は見つかる
            new Row(
                "same-parent-child-same-pairs-is-found",
                [new Spec("a", "P", "C", ["p1>c1"])],
                new Spec("cand", "P", "C", ["p1>c1"]),
                "a"
            ),
            // 集合は並びを問わない
            new Row(
                "same-pairs-in-other-order-is-found",
                [new Spec("a", "P", "C", ["p1>c1", "p2>c2"])],
                new Spec("cand", "P", "C", ["p2>c2", "p1>c1"]),
                "a"
            ),
            // 種別・制約名・論理の印は見ない（既存が 1 対 1 で論理）
            new Row(
                "other-type-and-logical-flag-is-found",
                [new Spec("a", "P", "C", ["p1>c1"], RelationshipType.OneToOne, IsLogical: true)],
                new Spec("cand", "P", "C", ["p1>c1"]),
                "a"
            ),
            // 親だけ違う（列ペアの Id は同じ）
            new Row(
                "other-parent-with-same-pair-ids-is-not-found",
                [new Spec("a", "Q", "C", ["p1>c1"])],
                new Spec("cand", "P", "C", ["p1>c1"]),
                null
            ),
            // 子だけ違う（列ペアの Id は同じ）
            new Row(
                "other-child-with-same-pair-ids-is-not-found",
                [new Spec("a", "P", "D", ["p1>c1"])],
                new Spec("cand", "P", "C", ["p1>c1"]),
                null
            ),
            // 逆向き（親と子を入れ替えた、列ペアの Id は同じ）
            new Row(
                "reversed-direction-with-same-pair-ids-is-not-found",
                [new Spec("a", "C", "P", ["p1>c1"])],
                new Spec("cand", "P", "C", ["p1>c1"]),
                null
            ),
            // 部分集合・上位集合は違う外部キー
            new Row(
                "subset-of-existing-pairs-is-not-found",
                [new Spec("a", "P", "C", ["p1>c1", "p2>c2"])],
                new Spec("cand", "P", "C", ["p1>c1"]),
                null
            ),
            new Row(
                "superset-of-existing-pairs-is-not-found",
                [new Spec("a", "P", "C", ["p1>c1"])],
                new Spec("cand", "P", "C", ["p1>c1", "p2>c2"]),
                null
            ),
            // 候補が列ペアを持つ多対多（外部キーを作らない）
            new Row(
                "many-to-many-candidate-with-pairs-is-not-found",
                [new Spec("a", "P", "C", ["p1>c1"])],
                new Spec("cand", "P", "C", ["p1>c1"], RelationshipType.ManyToMany),
                null
            ),
            // 既存が列ペアを持つ多対多（手で編集した図）
            new Row(
                "many-to-many-existing-with-pairs-is-not-found",
                [new Spec("a", "P", "C", ["p1>c1"], RelationshipType.ManyToMany)],
                new Spec("cand", "P", "C", ["p1>c1"]),
                null
            ),
            // 候補も既存も列ペアが空（外部キーを作らない）
            new Row(
                "empty-pairs-on-both-sides-is-not-found",
                [new Spec("a", "P", "C", [])],
                new Spec("cand", "P", "C", []),
                null
            ),
            // 既存の並びに候補そのもの（同じ Id）がある
            new Row(
                "candidate-itself-in-existing-is-not-found",
                [new Spec("cand", "P", "C", ["p1>c1"])],
                new Spec("cand", "P", "C", ["p1>c1"]),
                null
            ),
            // 候補そのものの後ろに別の重複があれば、そちらを返す
            new Row(
                "candidate-itself-then-other-duplicate-finds-other",
                [new Spec("cand", "P", "C", ["p1>c1"]), new Spec("b", "P", "C", ["p1>c1"])],
                new Spec("cand", "P", "C", ["p1>c1"]),
                "b"
            ),
        };

    /// <summary>行の図で候補と同じ外部キーを探し、期待の既存のリレーションか null が返ることを検証する</summary>
    [Theory(DisplayName = "FindSameForeignKey は同じ親子・同じ列ペアの集合の外部キーだけを返す")]
    [MemberData(nameof(Rows))]
    public void FindSameForeignKey_ReturnsOnlySameParentChildAndPairSet(Row row)
    {
        var candidate = Build(row.Candidate, Guid.NewGuid());
        var existing = row
            .Existing.Select(spec =>
                Build(spec, spec.Name == row.Candidate.Name ? candidate.Id : Guid.NewGuid())
            )
            .ToList();

        var found = Relationship.FindSameForeignKey(existing, candidate);

        if (row.Expected is null)
        {
            found.Should().BeNull();
        }
        else
        {
            found
                .Should()
                .BeSameAs(
                    existing[Array.FindIndex(row.Existing, spec => spec.Name == row.Expected)]
                );
        }
    }

    /// <summary>行の 1 本を Id つきのリレーションに組む</summary>
    private static Relationship Build(Spec spec, Guid id) =>
        new()
        {
            Id = id,
            SourceEntityId = Ids[spec.Source],
            TargetEntityId = Ids[spec.Target],
            Type = spec.Type,
            IsLogical = spec.IsLogical,
            ColumnPairs = spec
                .Pairs.Select(pair => pair.Split('>'))
                .Select(parts => new RelationshipColumnPair(Ids[parts[0]], Ids[parts[1]]))
                .ToList(),
        };
}
