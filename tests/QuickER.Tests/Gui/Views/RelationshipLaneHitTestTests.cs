using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using AwesomeAssertions;
using QuickER.Model;
using QuickER.ViewModels;
using static QuickER.Tests.TestSupport.WpfApplicationTestSupport;

namespace QuickER.Tests.Gui.Views;

/// <summary>同じ 2 表の間の線と自己参照のループを、実ウィンドウのキャンバスで 1 本ずつ選べることを検証するテストクラス</summary>
/// <remarks>
/// <para>
/// 行は図の形 × 線（番号）。形の図を画面外・非アクティブの実ウィンドウへ載せ、その線の上の点
/// （線は端点から 3 割の位置・ループは中心から右上 45 度の円周の上）をキャンバスで当たり判定する。
/// いちばん上の要素から祖先へたどった最初の左クリックの束縛を実行し、その線のリレーションが選ばれることを表明する。
/// </para>
/// <para>
/// 当たり判定の透明な線（幅 14px）・ラベルの枠・ループの当たり判定が隣の線に重なると、後ろの線を選べなくなる。
/// 幾何の性質（間隔・ラベルの重なり）は <c>RelationshipLaneGeometryTests</c> が窓なしで見る。ここは画面の重なりの順と束縛を見る。
/// </para>
/// </remarks>
public class RelationshipLaneHitTestTests
{
    /// <summary>図の形 × 線の行</summary>
    /// <param name="Shape">図の形（parallel-two・mixed-three-vertical・mixed-three-diagonal・self-two・self-three）</param>
    /// <param name="Lane">選ぶ線の番号（図の並びの順）</param>
    public sealed record HitRow(string Shape, int Lane)
    {
        /// <inheritdoc/>
        public override string ToString() => $"{Shape}#{Lane}";
    }

    /// <summary>図の形ごとの、表 A と B の間の線の向き（<c>ab</c>＝A から B）と表 A の自己参照の本数と B の置き方</summary>
    private static readonly Dictionary<
        string,
        (string[] Directions, int SelfLoops, Point B)
    > Shapes = new()
    {
        ["parallel-two"] = (["ab", "ab"], 0, new Point(420, 80)),
        ["mixed-three-vertical"] = (["ab", "ba", "ab"], 0, new Point(40, 400)),
        ["mixed-three-diagonal"] = (["ab", "ba", "ab"], 0, new Point(420, 360)),
        ["self-two"] = ([], 2, new Point(420, 80)),
        ["self-three"] = ([], 3, new Point(420, 80)),
    };

    /// <summary>図の形 × 線の行の表</summary>
    public static TheoryData<HitRow> Rows =>
        new()
        {
            new HitRow("parallel-two", 0),
            new HitRow("parallel-two", 1),
            new HitRow("mixed-three-vertical", 0),
            new HitRow("mixed-three-vertical", 1),
            new HitRow("mixed-three-vertical", 2),
            new HitRow("mixed-three-diagonal", 0),
            new HitRow("mixed-three-diagonal", 1),
            new HitRow("mixed-three-diagonal", 2),
            new HitRow("self-two", 0),
            new HitRow("self-two", 1),
            new HitRow("self-three", 0),
            new HitRow("self-three", 1),
            new HitRow("self-three", 2),
        };

    /// <summary>線の上の点を押すと、その線のリレーションが選ばれる</summary>
    /// <param name="row">図の形 × 線の行</param>
    [Theory(DisplayName = "同じ 2 表の間の線と自己参照のループは、実ウィンドウで 1 本ずつ選べる")]
    [MemberData(nameof(Rows))]
    public void Lane_IsSelectableOnCanvas(HitRow row)
    {
        RunInIsolatedWindow((vm, window) => AssertSelectable(vm, window, row));
    }

    /// <summary>行の形の図を載せ、線の上の点の当たり判定と左クリックの束縛でその線が選ばれることを表明する</summary>
    private static void AssertSelectable(MainViewModel vm, MainWindow window, HitRow row)
    {
        var (directions, selfLoops, bPosition) = Shapes[row.Shape];
        var tableA = NewTable("A");
        var tableB = NewTable("B");
        var relationships = directions
            .Select(direction =>
                direction == "ab"
                    ? NewRelationship(tableA, tableB)
                    : NewRelationship(tableB, tableA)
            )
            .Concat(Enumerable.Range(0, selfLoops).Select(_ => NewRelationship(tableA, tableA)))
            .ToList();

        vm.ReplaceDiagramFromModule(
            new ErDiagram { Entities = [tableA, tableB], Relationships = relationships }
        );

        var a = vm.Entities.Single(entity => entity.Id == tableA.Id);
        var b = vm.Entities.Single(entity => entity.Id == tableB.Id);
        a.X = 40;
        a.Y = 80;
        b.X = bPosition.X;
        b.Y = bPosition.Y;
        vm.ZoomLevel = 1;
        window.UpdateLayout();
        DoEvents();

        var expected = vm.Relationships[row.Lane];
        expected.LaneIndex.Should().Be(row.Lane);
        var point = PointOn(expected);

        var canvas = (FrameworkElement)window.FindName("DiagramCanvas")!;
        var hit = canvas.InputHitTest(point) as DependencyObject;
        hit.Should().NotBeNull($"{row}: 線の上の点 {point} に当たる要素がある");

        var binding = FindLeftClickBinding(hit!);
        binding.Should().NotBeNull($"{row}: 当たった要素か祖先に左クリックの束縛がある");
        binding!
            .CommandParameter.Should()
            .BeSameAs(expected, $"{row}: 当たった束縛はその線のリレーション");

        binding.Command.Execute(binding.CommandParameter);
        vm.SelectedRelationship.Should()
            .BeSameAs(expected, $"{row}: 押した線のリレーションが選ばれる");
    }

    /// <summary>線の上の点（線は起点の端点から 3 割の位置・ループは中心から右上 45 度の円周の上）</summary>
    private static Point PointOn(RelationshipViewModel relationship)
    {
        if (relationship.IsSelfRelationship)
        {
            var radius = relationship.SelfLoopWidth / 2;
            var centerX = relationship.SelfLoopLeft + radius;
            var centerY = relationship.SelfLoopTop + radius;

            return new Point(
                centerX + radius * Math.Cos(-Math.PI / 4),
                centerY + radius * Math.Sin(-Math.PI / 4)
            );
        }

        return new Point(
            relationship.X1 + (relationship.X2 - relationship.X1) * 0.3,
            relationship.Y1 + (relationship.Y2 - relationship.Y1) * 0.3
        );
    }

    /// <summary>要素から祖先へたどった最初の左クリックの束縛（無ければ null）</summary>
    private static MouseBinding? FindLeftClickBinding(DependencyObject start)
    {
        for (
            var current = start;
            current is not null;
            current = VisualTreeHelper.GetParent(current)
        )
        {
            if (current is UIElement element)
            {
                var binding = element
                    .InputBindings.OfType<MouseBinding>()
                    .FirstOrDefault(candidate =>
                        candidate.Gesture is MouseGesture { MouseAction: MouseAction.LeftClick }
                    );

                if (binding is not null)
                {
                    return binding;
                }
            }
        }

        return null;
    }

    /// <summary>列を 2 つ持つ表を作る</summary>
    private static Entity NewTable(string name) =>
        new()
        {
            TableName = name,
            Columns =
            [
                new Column
                {
                    Name = "Id",
                    DataType = "int",
                    IsPrimaryKey = true,
                },
                new Column { Name = "Name", DataType = "nvarchar(50)" },
            ],
        };

    /// <summary>列ペアを持たない 1 対多のリレーションを作る</summary>
    private static Relationship NewRelationship(Entity source, Entity target) =>
        new()
        {
            Type = RelationshipType.OneToMany,
            SourceEntityId = source.Id,
            TargetEntityId = target.Id,
        };
}
