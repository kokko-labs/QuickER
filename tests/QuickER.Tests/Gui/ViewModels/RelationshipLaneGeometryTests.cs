using AwesomeAssertions;
using QuickER.Model;
using QuickER.ViewModels;

namespace QuickER.Tests.Gui.ViewModels;

/// <summary>同じ 2 表の間の線と自己参照のループの幾何（<see cref="RelationshipViewModel"/> の番号ごとの座標）を検証するテストクラス</summary>
/// <remarks>
/// <para>
/// 図は <see cref="MainViewModel.ReplaceDiagramFromModule"/> で載せ（番号を振る入口を通す）、表の位置と幅を行の形へ置き直す。
/// 行は図の形（2 表の並び・表の大きさ・線の本数と向き・ループの本数）で、共通の表明 <see cref="AssertGeometry"/> を全行に当てる。
/// </para>
/// <para>
/// 本数 1 の線・ループは、番号を持たない式（<see cref="SingleLaneOracle"/>＝テストの写しの式）と同じ座標であることを表明する。
/// 2 本以上は、平行・中央そろえの間隔・端点が矩形の境界の上・マーカーが線の上・ラベルの枠が重ならない・同心のループの半径の差を表明する。
/// </para>
/// </remarks>
public class RelationshipLaneGeometryTests
{
    /// <summary>ラベルの枠の幅（画面の <c>TranslateTransform -15, -9</c> の 2 倍）</summary>
    private const double LabelWidth = 30;

    /// <summary>ラベルの枠の高さ</summary>
    private const double LabelHeight = 18;

    /// <summary>浮動小数点の比較の許容</summary>
    private const double Tolerance = 1e-6;

    /// <summary>図の形の行</summary>
    /// <param name="Id">行 Id</param>
    /// <param name="Arrangement">表 B の置き方（horizontal・vertical・diagonal）</param>
    /// <param name="Width">2 表の幅</param>
    /// <param name="Directions">表 A と B の間の線の向き（<c>ab</c>＝A から B・<c>ba</c>＝B から A）を図の並びの順に</param>
    /// <param name="SelfLoops">表 A の自己参照の本数</param>
    /// <param name="Spacing">2 本以上の線の間隔の期待（縮まない行は <see cref="RelationshipViewModel.LaneSpacing"/>）</param>
    public sealed record LaneRow(
        string Id,
        string Arrangement,
        double Width,
        string[] Directions,
        int SelfLoops,
        double Spacing
    )
    {
        /// <inheritdoc/>
        public override string ToString() => Id;
    }

    /// <summary>図の形の行の表</summary>
    public static TheoryData<LaneRow> Rows =>
        new()
        {
            new LaneRow("single-horizontal", "horizontal", 200, ["ab"], 0, 28),
            new LaneRow("single-vertical", "vertical", 200, ["ab"], 0, 28),
            new LaneRow("single-diagonal", "diagonal", 200, ["ab"], 0, 28),
            new LaneRow("single-reversed-diagonal", "diagonal", 200, ["ba"], 0, 28),
            new LaneRow("two-same-direction-horizontal", "horizontal", 200, ["ab", "ab"], 0, 28),
            new LaneRow("two-same-direction-vertical", "vertical", 200, ["ab", "ab"], 0, 28),
            new LaneRow("two-same-direction-diagonal", "diagonal", 200, ["ab", "ab"], 0, 28),
            new LaneRow(
                "two-opposite-directions-horizontal",
                "horizontal",
                200,
                ["ab", "ba"],
                0,
                28
            ),
            new LaneRow("three-mixed-horizontal", "horizontal", 200, ["ab", "ba", "ab"], 0, 28),
            new LaneRow("three-mixed-vertical", "vertical", 200, ["ab", "ba", "ab"], 0, 28),
            new LaneRow("three-mixed-diagonal", "diagonal", 200, ["ab", "ba", "ab"], 0, 28),
            // 幅 60 の縦の並び：線の中心が矩形に残る幅は 30 × 0.8 = 24 で、間隔が 28 から 24 へ縮む
            new LaneRow("three-small-vertical-shrinks", "vertical", 60, ["ab", "ab", "ab"], 0, 24),
            // 2 本なら外側の線のずらしは 14 で、幅 60 でも縮まない
            new LaneRow("two-small-vertical-keeps-spacing", "vertical", 60, ["ab", "ba"], 0, 28),
            new LaneRow("self-one", "horizontal", 200, [], 1, 28),
            new LaneRow("self-two", "horizontal", 200, [], 2, 28),
            new LaneRow("self-three", "horizontal", 200, [], 3, 28),
            new LaneRow("self-two-with-two-lines", "horizontal", 200, ["ab", "ab"], 2, 28),
        };

    /// <summary>どの図の形でも、番号・座標・間隔・ラベル・ループが仕様どおりになる</summary>
    /// <param name="row">図の形の行</param>
    [Theory(DisplayName = "同じ 2 表の間の線と自己参照のループは、番号ごとに重ならない位置に描く")]
    [MemberData(nameof(Rows))]
    public void Geometry_FollowsLanes(LaneRow row)
    {
        var (vm, a, b) = BuildDiagram(row);

        AssertGeometry(vm, row, a);

        // 2 表を一緒に動かした後も同じ性質が保たれる（番号は端点の追従の再計算に引き継がれる。
        // 並びの角度は変えないので、縮む行の間隔の期待も同じ）
        a.X += 37;
        b.X += 37;
        a.Y += 11;
        b.Y += 11;
        AssertGeometry(vm, row, a);
    }

    /// <summary>行の形の図を載せ、表の位置と幅を置き直す</summary>
    private static (MainViewModel Vm, EntityViewModel A, EntityViewModel B) BuildDiagram(
        LaneRow row
    )
    {
        var tableA = NewTable("A");
        var tableB = NewTable("B");
        var relationships = new List<Relationship>();

        foreach (var direction in row.Directions)
        {
            var (source, target) = direction == "ab" ? (tableA, tableB) : (tableB, tableA);
            relationships.Add(
                new Relationship
                {
                    Type = RelationshipType.OneToMany,
                    SourceEntityId = source.Id,
                    TargetEntityId = target.Id,
                }
            );
        }

        for (var i = 0; i < row.SelfLoops; i++)
        {
            relationships.Add(
                new Relationship
                {
                    Type = RelationshipType.OneToMany,
                    SourceEntityId = tableA.Id,
                    TargetEntityId = tableA.Id,
                }
            );
        }

        var vm = new MainViewModel();
        vm.ReplaceDiagramFromModule(
            new ErDiagram { Entities = [tableA, tableB], Relationships = relationships }
        );

        var a = vm.Entities.Single(entity => entity.Id == tableA.Id);
        var b = vm.Entities.Single(entity => entity.Id == tableB.Id);
        var (bx, by) = row.Arrangement switch
        {
            "horizontal" => (500.0, 100.0),
            "vertical" => (100.0, 500.0),
            "diagonal" => (500.0, 400.0),
            _ => throw new ArgumentOutOfRangeException(nameof(row), row.Arrangement, null),
        };
        a.X = 100;
        a.Y = 100;
        a.Width = row.Width;
        b.X = bx;
        b.Y = by;
        b.Width = row.Width;

        return (vm, a, b);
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

    /// <summary>共通の表明（番号・本数 1 の式・平行と間隔・端点・マーカー・ラベル・ループ）</summary>
    private static void AssertGeometry(MainViewModel vm, LaneRow row, EntityViewModel a)
    {
        var lines = vm.Relationships.Where(r => !r.IsSelfRelationship).ToList();
        var loops = vm.Relationships.Where(r => r.IsSelfRelationship).ToList();

        lines.Should().HaveCount(row.Directions.Length);
        loops.Should().HaveCount(row.SelfLoops);

        // 番号は図の並びの順・本数は組の本数
        for (var i = 0; i < lines.Count; i++)
        {
            lines[i].LaneIndex.Should().Be(i, $"{row.Id}: 線 {i} の番号");
            lines[i].LaneCount.Should().Be(lines.Count, $"{row.Id}: 線 {i} の本数");
        }

        for (var i = 0; i < loops.Count; i++)
        {
            loops[i].LaneIndex.Should().Be(i, $"{row.Id}: ループ {i} の番号");
            loops[i].LaneCount.Should().Be(loops.Count, $"{row.Id}: ループ {i} の本数");
        }

        foreach (var line in lines)
        {
            line.ShowEndpointMarkers.Should().BeTrue();
            line.ShowSelfLoop.Should().BeFalse();
            AssertOnBoundary(line.Source, line.X1, line.Y1, row.Id);
            AssertOnBoundary(line.Target, line.X2, line.Y2, row.Id);
            AssertMarkersOnLine(line, row.Id);
        }

        foreach (var loop in loops)
        {
            loop.ShowSelfLoop.Should().BeTrue();
            loop.ShowEndpointMarkers.Should().BeFalse();
        }

        if (lines.Count == 1)
        {
            SingleLaneOracle.AssertLine(lines[0], row.Id);
        }

        if (loops.Count == 1)
        {
            SingleLaneOracle.AssertLoop(loops[0], row.Id);
        }

        AssertParallelLanes(lines, row);
        AssertConcentricLoops(loops, a, row.Id);
        AssertLabelsDoNotOverlap(lines.Concat(loops).ToList(), row.Id);
    }

    /// <summary>端点が矩形の境界の上にある（矩形の中か辺の上で、どれかの辺からの距離が許容以内）</summary>
    private static void AssertOnBoundary(EntityViewModel entity, double x, double y, string rowId)
    {
        var left = entity.X;
        var right = entity.X + entity.Width;
        var top = entity.Y;
        var bottom = entity.Y + entity.DisplayHeight;

        x.Should().BeInRange(left - Tolerance, right + Tolerance, $"{rowId}: 端点の x");
        y.Should().BeInRange(top - Tolerance, bottom + Tolerance, $"{rowId}: 端点の y");

        var distanceToEdge = new[]
        {
            Math.Abs(x - left),
            Math.Abs(x - right),
            Math.Abs(y - top),
            Math.Abs(y - bottom),
        }.Min();
        distanceToEdge.Should().BeLessThan(Tolerance, $"{rowId}: 端点は矩形の辺の上");
    }

    /// <summary>マーカーの中心が線の上で端点から 12px 内側にあり、描画領域の中央にある</summary>
    private static void AssertMarkersOnLine(RelationshipViewModel line, string rowId)
    {
        var length = Math.Sqrt(Math.Pow(line.X2 - line.X1, 2) + Math.Pow(line.Y2 - line.Y1, 2));
        var ux = (line.X2 - line.X1) / length;
        var uy = (line.Y2 - line.Y1) / length;

        line.SourceMarkerX.Should().BeApproximately(line.X1 + ux * 12, Tolerance, rowId);
        line.SourceMarkerY.Should().BeApproximately(line.Y1 + uy * 12, Tolerance, rowId);
        line.TargetMarkerX.Should().BeApproximately(line.X2 - ux * 12, Tolerance, rowId);
        line.TargetMarkerY.Should().BeApproximately(line.Y2 - uy * 12, Tolerance, rowId);
        (line.SourceMarkerLeft + 12).Should().BeApproximately(line.SourceMarkerX, Tolerance, rowId);
        (line.SourceMarkerTop + 12).Should().BeApproximately(line.SourceMarkerY, Tolerance, rowId);
        (line.TargetMarkerLeft + 12).Should().BeApproximately(line.TargetMarkerX, Tolerance, rowId);
        (line.TargetMarkerTop + 12).Should().BeApproximately(line.TargetMarkerY, Tolerance, rowId);
    }

    /// <summary>2 本以上の線が平行で、隣どうしの間隔が行の期待どおりで、全体が 2 表の中心を結ぶ線の両側にそろう</summary>
    private static void AssertParallelLanes(IReadOnlyList<RelationshipViewModel> lines, LaneRow row)
    {
        if (lines.Count < 2)
        {
            return;
        }

        // 組の基準は 2 表の中心を結ぶ線（向きは Id の順に依らず、距離だけを見る）
        var first = lines[0];
        var (cax, cay) = Center(first.Source);
        var (cbx, cby) = Center(first.Target);
        var baseLength = Math.Sqrt(Math.Pow(cbx - cax, 2) + Math.Pow(cby - cay, 2));
        var bux = (cbx - cax) / baseLength;
        var buy = (cby - cay) / baseLength;

        // 基準の線からの符号つきの距離（法線の成分）を、番号の順に並べる
        var offsets = new List<double>();

        foreach (var line in lines)
        {
            // どの線も基準と平行（向きの外積が 0）
            var length = Math.Sqrt(Math.Pow(line.X2 - line.X1, 2) + Math.Pow(line.Y2 - line.Y1, 2));
            var cross = ((line.X2 - line.X1) / length) * buy - ((line.Y2 - line.Y1) / length) * bux;
            cross.Should().BeApproximately(0, Tolerance, $"{row.Id}: 線は基準と平行");

            offsets.Add((line.X1 - cax) * -buy + (line.Y1 - cay) * bux);
        }

        var ordered = lines
            .Zip(offsets, (line, offset) => (line.LaneIndex, Offset: offset))
            .OrderBy(pair => pair.LaneIndex)
            .Select(pair => pair.Offset)
            .ToList();

        for (var i = 1; i < ordered.Count; i++)
        {
            Math.Abs(ordered[i] - ordered[i - 1])
                .Should()
                .BeApproximately(row.Spacing, Tolerance, $"{row.Id}: 番号 {i - 1} と {i} の間隔");
        }

        // 番号の順に同じ側へ進み（逆向きの線も同じ基準でずれる）、全体は基準の線の両側にそろう
        var steps = ordered.Zip(ordered.Skip(1), (p, q) => Math.Sign(q - p)).Distinct().ToList();
        steps.Should().HaveCount(1, $"{row.Id}: 番号の順に同じ向きへずれる");
        (ordered.First() + ordered.Last())
            .Should()
            .BeApproximately(0, Tolerance, $"{row.Id}: ずらしは中央にそろう");
    }

    /// <summary>同じ表のループが同心で、番号ごとに直径が 40px ずつ大きい</summary>
    private static void AssertConcentricLoops(
        IReadOnlyList<RelationshipViewModel> loops,
        EntityViewModel owner,
        string rowId
    )
    {
        foreach (var loop in loops)
        {
            var centerX = loop.SelfLoopLeft + loop.SelfLoopWidth / 2;
            var centerY = loop.SelfLoopTop + loop.SelfLoopHeight / 2;

            // 中心は本数 1 のループの中心（右上の角の 8px 右）
            centerX.Should().BeApproximately(owner.X + owner.Width + 8, Tolerance, rowId);
            centerY.Should().BeApproximately(owner.Y, Tolerance, rowId);
            loop.SelfLoopWidth.Should()
                .Be(56 + 40 * loop.LaneIndex, $"{rowId}: ループ {loop.LaneIndex} の直径");
            loop.SelfLoopHeight.Should().Be(loop.SelfLoopWidth);

            if (loops.Count >= 2)
            {
                // ラベルはそのループの頂上
                loop.LabelX.Should().BeApproximately(centerX, Tolerance, rowId);
                loop.LabelY.Should().BeApproximately(loop.SelfLoopTop, Tolerance, rowId);
            }
        }
    }

    /// <summary>図の全部のラベルの枠（30×18・中心がラベルの座標）が互いに重ならない</summary>
    private static void AssertLabelsDoNotOverlap(
        IReadOnlyList<RelationshipViewModel> relationships,
        string rowId
    )
    {
        for (var i = 0; i < relationships.Count; i++)
        {
            for (var j = i + 1; j < relationships.Count; j++)
            {
                var p = relationships[i];
                var q = relationships[j];
                var overlaps =
                    Math.Abs(p.LabelX - q.LabelX) < LabelWidth
                    && Math.Abs(p.LabelY - q.LabelY) < LabelHeight;
                overlaps.Should().BeFalse($"{rowId}: ラベル {i} と {j} の枠が重なる");
            }
        }
    }

    /// <summary>表の中心</summary>
    private static (double X, double Y) Center(EntityViewModel entity) =>
        (entity.X + entity.Width / 2, entity.Y + entity.DisplayHeight / 2);

    /// <summary>番号を持たない式（本数 1 の座標の写し）</summary>
    /// <remarks>
    /// 製品の式を呼ばずに、本数 1 の線・ループの座標を独立に組む：
    /// 端点は 2 表の中心を結ぶ線と矩形の境界の交点、マーカーは端点から線の内側へ 12px、ラベルは線の中点。
    /// ループは左上が（右上の角の 20px 左, 上辺の 28px 上）で直径 56、ラベルは中心の 10px 右
    /// </remarks>
    private static class SingleLaneOracle
    {
        /// <summary>本数 1 の線の座標が写しの式と同じ</summary>
        public static void AssertLine(RelationshipViewModel line, string rowId)
        {
            var (x1, y1) = Boundary(line.Source, line.Target);
            var (x2, y2) = Boundary(line.Target, line.Source);
            var length = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
            var ux = (x2 - x1) / length;
            var uy = (y2 - y1) / length;

            line.X1.Should().BeApproximately(x1, Tolerance, rowId);
            line.Y1.Should().BeApproximately(y1, Tolerance, rowId);
            line.X2.Should().BeApproximately(x2, Tolerance, rowId);
            line.Y2.Should().BeApproximately(y2, Tolerance, rowId);
            line.SourceMarkerX.Should().BeApproximately(x1 + ux * 12, Tolerance, rowId);
            line.TargetMarkerY.Should().BeApproximately(y2 - uy * 12, Tolerance, rowId);
            line.LabelX.Should().BeApproximately((x1 + x2) / 2, Tolerance, rowId);
            line.LabelY.Should().BeApproximately((y1 + y2) / 2, Tolerance, rowId);
        }

        /// <summary>本数 1 のループの座標が写しの式と同じ</summary>
        public static void AssertLoop(RelationshipViewModel loop, string rowId)
        {
            var owner = loop.Source;

            loop.SelfLoopLeft.Should()
                .BeApproximately(owner.X + owner.Width - 20, Tolerance, rowId);
            loop.SelfLoopTop.Should().BeApproximately(owner.Y - 28, Tolerance, rowId);
            loop.SelfLoopWidth.Should().Be(56);
            loop.SelfLoopHeight.Should().Be(56);
            loop.LabelX.Should()
                .BeApproximately(owner.X + owner.Width - 20 + 28 + 10, Tolerance, rowId);
            loop.LabelY.Should().BeApproximately(owner.Y, Tolerance, rowId);
        }

        /// <summary>表の中心から相手の中心へ伸ばした線と矩形の境界の交点</summary>
        private static (double X, double Y) Boundary(EntityViewModel from, EntityViewModel to)
        {
            var (fx, fy) = Center(from);
            var (tx, ty) = Center(to);
            var dx = tx - fx;
            var dy = ty - fy;
            var scale = Math.Min(
                dx == 0 ? double.PositiveInfinity : from.Width / 2 / Math.Abs(dx),
                dy == 0 ? double.PositiveInfinity : from.DisplayHeight / 2 / Math.Abs(dy)
            );

            return (fx + dx * scale, fy + dy * scale);
        }
    }
}
