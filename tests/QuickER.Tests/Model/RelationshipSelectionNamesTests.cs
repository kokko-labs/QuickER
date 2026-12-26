using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.Tests.Model;

/// <summary>リレーションを選ぶ名前（<see cref="RelationshipSelectionNames"/>）のうち、ツールの入口から届かない形を検証するテストクラス</summary>
/// <remarks>
/// 名前が操作の前後で同じ関係を指すこと・示された名前で選べることは、両ホストのツールの総当たり（<c>ToolRoundTripTests</c> の行
/// <c>relationship-names-*</c>・<c>relationship-selectable-*</c>）が見る。ここは、乱数の Id では作れないハッシュの重なりと、
/// ツールが作らない引き継ぎを見る。
/// </remarks>
public class RelationshipSelectionNamesTests
{
    /// <summary>SHA-256 の先頭 8 桁が <c>4df6f230</c> で同じになる 2 つの Id（9 桁目から 4 と 6 に分かれる）</summary>
    private static readonly Guid[] CollidingIds =
    [
        new("00000000-0000-0000-0000-000000002a70"),
        new("00000000-0000-0000-0000-000000010a81"),
    ];

    /// <summary>先頭 8 桁が <c>7ac1b8d7</c>、9 桁目が 0 の Id</summary>
    private static readonly Guid PlainId = new("00000000-0000-0000-0000-000000000001");

    [Fact(DisplayName = "選ぶための名前は Id だけで決まり、ほかの関係の有無と並びに依らない")]
    public void Handle_DependsOnlyOnId()
    {
        var alone = Resolve(Logical(PlainId));
        var last = Resolve(Logical(Guid.NewGuid()), Logical(CollidingIds[0]), Logical(PlainId));

        alone.NameOf(PlainId).Should().Be("unnamed-7ac1b8d7");
        last.NameOf(PlainId).Should().Be("unnamed-7ac1b8d7");
        alone.Describe(PlainId).Should().Be("(unnamed; select it with \"unnamed-7ac1b8d7\")");
    }

    [Fact(DisplayName = "選ぶための名前どうしがぶつかれば、両方の桁を伸ばす")]
    public void CollidingHandles_AreBothLengthened()
    {
        var names = Resolve([.. CollidingIds.Select(id => Logical(id))]);

        names.NameOf(CollidingIds[0]).Should().Be("unnamed-4df6f2304");
        names.NameOf(CollidingIds[1]).Should().Be("unnamed-4df6f2306");
        names.Selects(CollidingIds[0], "unnamed-4df6f230").Should().BeFalse("どちらか決まらない");
    }

    [Theory(
        DisplayName = "保存された名前が選ぶための名前と同じなら、選ぶための名前のほうの桁を伸ばす"
    )]
    [InlineData("unnamed-7ac1b8d7")]
    [InlineData("UNNAMED-7AC1B8D7")]
    public void StoredNameLikeHandle_LengthensHandle(string stored)
    {
        var named = Logical(CollidingIds[0], stored);
        var names = Resolve(named, Logical(PlainId));

        names.NameOf(named.Id).Should().Be(stored);
        names.NameOf(PlainId).Should().Be("unnamed-7ac1b8d70");
        names.Selects(PlainId, stored).Should().BeFalse();
        names.DescribeHandleAsNewName("name", stored).Should().BeNull("いまは保存された名前");
    }

    [Fact(DisplayName = "足された関係が前の名前を引き継いだら、その呼び出しで足したと名指しする")]
    public void Handover_ToAddedRelationship_IsNamed()
    {
        var before = Resolve(Logical(PlainId, "FK_Shared"));
        var after = Resolve(Logical(CollidingIds[0], "fk_shared"));

        RelationshipSelectionNames
            .DescribeHandovers(before, after)
            .Should()
            .Be(
                "Note: 'fk_shared' now selects 'Customer' → 'Order' (no column pairs), which this call added."
            );
        RelationshipSelectionNames.DescribeHandovers(before, before).Should().BeNull();
    }

    private static readonly Entity Parent = new() { TableName = "Customer" };

    private static readonly Entity Child = new() { TableName = "Order" };

    private static Relationship Logical(Guid id, string? name = null) =>
        new()
        {
            Id = id,
            SourceEntityId = Parent.Id,
            TargetEntityId = Child.Id,
            Type = RelationshipType.OneToMany,
            ConstraintName = name,
            IsLogical = true,
        };

    private static RelationshipSelectionNames Resolve(params Relationship[] relationships) =>
        RelationshipSelectionNames.Resolve(
            new ErDiagram { Entities = { Parent, Child }, Relationships = [.. relationships] },
            IdentifierLengthLimit.Unlimited
        );
}
