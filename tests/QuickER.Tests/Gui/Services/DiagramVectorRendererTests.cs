using System.Windows;
using System.Windows.Media;
using AwesomeAssertions;
using QuickER.Documents;
using QuickER.Model;
using QuickER.Services;
using QuickER.ViewModels;
using static QuickER.Tests.TestSupport.WpfApplicationTestSupport;

namespace QuickER.Tests.Gui.Services;

/// <summary><see cref="DiagramVectorRenderer"/> のベクタ描画と範囲計算を検証するテストクラス</summary>
public class DiagramVectorRendererTests
{
    /// <summary>
    /// 描画結果に GlyphRunDrawing が含まれることを検証する
    /// （文字がビットマップ化されずベクタ（GlyphRun）で描かれている証明。
    /// XPS/PDF 出力時に Glyphs として保持される前提条件）
    /// </summary>
    [Fact(DisplayName = "RenderDiagram は文字を GlyphRunDrawing としてベクタ描画する")]
    public void RenderDiagram_ProducesGlyphRunDrawings()
    {
        RunSta(() =>
        {
            var vm = CreateViewModelWithTwoEntitiesAndRelationship();

            var drawing = DiagramVectorRenderer.RenderDiagram(vm).Drawing;

            CountGlyphRunDrawings(drawing).Should().BeGreaterThan(0);
        });
    }

    /// <summary>NULL 許容表示 ON でカラム行の文字数が増える（NULL / NOT NULL が描かれる）ことを検証する</summary>
    [Fact(DisplayName = "RenderDiagram は NULL 許容表示 ON で GlyphRunDrawing が増える")]
    public void RenderDiagram_DrawsMoreGlyphRuns_WhenNullabilityShown()
    {
        RunSta(() =>
        {
            var vmWithout = CreateViewModelWithTwoEntitiesAndRelationship();
            vmWithout.ShowNullabilityInDiagram = false;

            var vmWith = CreateViewModelWithTwoEntitiesAndRelationship();
            vmWith.ShowNullabilityInDiagram = true;

            var countWithout = CountGlyphRunDrawings(
                DiagramVectorRenderer.RenderDiagram(vmWithout).Drawing
            );
            var countWith = CountGlyphRunDrawings(
                DiagramVectorRenderer.RenderDiagram(vmWith).Drawing
            );

            countWith.Should().BeGreaterThan(countWithout);
        });
    }

    /// <summary>図の範囲が全エンティティ（位置＋サイズ）を包含することを検証する</summary>
    [Fact(DisplayName = "CalculateDiagramBounds は全エンティティを包含する")]
    public void CalculateDiagramBounds_ContainsAllEntities()
    {
        RunSta(() =>
        {
            var vm = CreateViewModelWithTwoEntitiesAndRelationship();

            var bounds = DiagramVectorRenderer.CalculateDiagramBounds(vm);

            foreach (var entity in vm.Entities)
            {
                bounds
                    .Contains(new Rect(entity.X, entity.Y, entity.Width, entity.DisplayHeight))
                    .Should()
                    .BeTrue($"エンティティ {entity.TableName} が範囲に含まれること");
            }
        });
    }

    /// <summary>エンティティ 0 件のとき既定の 800x600 が返ることを検証する</summary>
    [Fact(DisplayName = "CalculateDiagramBounds はエンティティ 0 件なら 800x600 を返す")]
    public void CalculateDiagramBounds_ReturnsDefault_WhenEmpty()
    {
        RunSta(() =>
        {
            var bounds = DiagramVectorRenderer.CalculateDiagramBounds(new MainViewModel());

            bounds.Should().Be(new Rect(0, 0, 800, 600));
        });
    }

    /// <summary>
    /// 自己参照リレーションが（両端点が同一点で消えるゼロ長の線ではなく）
    /// 画面と同じループ楕円として描かれ、論理のリレーションは同じ楕円を破線で描くことを検証する
    /// </summary>
    [Theory(
        DisplayName = "RenderDiagram は自己参照リレーションをループ楕円として描く（論理のリレーションは破線）"
    )]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 2)]
    public void RenderDiagram_DrawsSelfLoopEllipse_ForSelfRelationship(bool isLogical, int count)
    {
        RunSta(() =>
        {
            var vm = CreateViewModelWithSelfRelationship(isLogical, count);

            var drawing = DiagramVectorRenderer.RenderDiagram(vm).Drawing;

            // 同じ表の自己参照が 2 本以上なら、番号ごとの同心のループを 1 本ずつ描く
            var ellipses = EnumerateGeometries(drawing).OfType<EllipseGeometry>().ToList();
            ellipses
                .Should()
                .HaveCount(count, "自己参照 1 件につき 1 つのループ楕円が描かれること");
            ellipses
                .Select(ellipse => ellipse.RadiusX)
                .Should()
                .OnlyHaveUniqueItems("入れ子のループは大きさが違う");

            for (var i = 0; i < count; i++)
            {
                AssertSelfLoopEllipse(drawing, ellipses[i], vm.Relationships[i], isLogical);
            }

            // ゼロ長の線（X1,Y1 == X2,Y2）が描かれないこと
            EnumerateGeometries(drawing)
                .OfType<LineGeometry>()
                .Should()
                .NotContain(line => line.StartPoint == line.EndPoint);
        });
    }

    /// <summary>ループ楕円がそのリレーションの配置枠に一致し、ペンが論理の印どおりであることを表明する</summary>
    private static void AssertSelfLoopEllipse(
        Drawing drawing,
        EllipseGeometry ellipse,
        RelationshipViewModel relationship,
        bool isLogical
    )
    {
        AssertRelationPen(drawing, ellipse, isLogical);

        // 画面（MainWindow.xaml）の Ellipse は配置枠（SelfLoopLeft/Top・SelfLoopWidth/Height）へ
        // 線幅ぶん食い込んで描かれるため、中心＝枠の中心・半径＝(枠サイズ − 線幅) / 2 と一致すること
        ellipse
            .Center.X.Should()
            .BeApproximately(relationship.SelfLoopLeft + relationship.SelfLoopWidth / 2, 0.001);
        ellipse
            .Center.Y.Should()
            .BeApproximately(relationship.SelfLoopTop + relationship.SelfLoopHeight / 2, 0.001);
        ellipse
            .RadiusX.Should()
            .BeApproximately((relationship.SelfLoopWidth - RelationStrokeThickness) / 2, 0.001);
        ellipse
            .RadiusY.Should()
            .BeApproximately((relationship.SelfLoopHeight - RelationStrokeThickness) / 2, 0.001);
    }

    /// <summary>
    /// 通常リレーションが端点間の線として描かれ、論理のリレーションは同じ線（経路・太さ・色）を破線で描くことを検証する
    /// </summary>
    [Theory(
        DisplayName = "RenderDiagram は通常リレーションを線として描く（論理のリレーションは破線）"
    )]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 2)]
    public void RenderDiagram_DrawsLine_ForNormalRelationship(bool isLogical, int count)
    {
        RunSta(() =>
        {
            var vm = CreateViewModelWithTwoEntitiesAndRelationship(isLogical, count);

            var drawing = DiagramVectorRenderer.RenderDiagram(vm).Drawing;

            // 同じ 2 表の間の線が 2 本以上なら、平行にずらした線を 1 本ずつ VM の座標どおりに描く
            var lines = EnumerateGeometries(drawing).OfType<LineGeometry>().ToList();
            lines.Should().HaveCount(count);
            lines
                .Select(line => line.StartPoint)
                .Should()
                .OnlyHaveUniqueItems("平行の線は重ならない");

            for (var i = 0; i < count; i++)
            {
                var relationship = vm.Relationships[i];
                lines[i].StartPoint.Should().Be(new Point(relationship.X1, relationship.Y1));
                lines[i].EndPoint.Should().Be(new Point(relationship.X2, relationship.Y2));
                AssertRelationPen(drawing, lines[i], isLogical);
            }

            EnumerateGeometries(drawing).OfType<EllipseGeometry>().Should().BeEmpty();
        });
    }

    /// <summary>
    /// リレーションの線のペンが、太さ・色は破線に依らず同じで、論理のリレーションだけ破線（端は平ら）であることを表明する
    /// </summary>
    private static void AssertRelationPen(Drawing drawing, Geometry geometry, bool isLogical)
    {
        var pen = EnumerateGeometryDrawings(drawing)
            .Single(geometryDrawing => ReferenceEquals(geometryDrawing.Geometry, geometry))
            .Pen;

        pen.Should().NotBeNull();
        pen!.Thickness.Should().Be(RelationStrokeThickness, "破線は太さを変えない");
        ((SolidColorBrush)pen.Brush)
            .Color.ToString()
            .Should()
            .Be("#FF5F6B7A", "破線は色を変えない");

        if (isLogical)
        {
            pen.DashStyle.Dashes.Should().Equal(RelationLineDash.StrokeDashArray);
            pen.DashCap.Should().Be(PenLineCap.Flat);
        }
        else
        {
            pen.DashStyle.Dashes.Should().BeEmpty("本物のリレーションは実線");
        }
    }

    /// <summary>自己参照ループがページ端で欠けないよう、図の範囲がループ全体を含むことを検証する</summary>
    /// <param name="count">同じ表の自己参照の本数（2 本なら外側のループの方が大きい）</param>
    [Theory(DisplayName = "CalculateDiagramBounds は自己参照ループ全体を含む")]
    [InlineData(1)]
    [InlineData(2)]
    public void CalculateDiagramBounds_ContainsSelfLoop(int count)
    {
        RunSta(() =>
        {
            var vm = CreateViewModelWithSelfRelationship(count: count);

            var bounds = DiagramVectorRenderer.CalculateDiagramBounds(vm);

            foreach (var relationship in vm.Relationships)
            {
                bounds
                    .Contains(
                        new Rect(
                            relationship.SelfLoopLeft,
                            relationship.SelfLoopTop,
                            relationship.SelfLoopWidth,
                            relationship.SelfLoopHeight
                        )
                    )
                    .Should()
                    .BeTrue("自己参照ループが範囲に含まれること");
            }
        });
    }

    /// <summary>リレーション線の太さ（DiagramVectorRenderer の RelationPen と同一）</summary>
    private const double RelationStrokeThickness = 1.6;

    /// <summary>エンティティ 1 件と、それ自身を指す自己参照リレーションの VM を組み立てる</summary>
    /// <param name="isLogical">論理のリレーションか</param>
    /// <param name="count">自己参照の本数（2 本以上は番号ごとに入れ子のループになる）</param>
    private static MainViewModel CreateViewModelWithSelfRelationship(
        bool isLogical = false,
        int count = 1
    )
    {
        var vm = new MainViewModel();
        var employee = new EntityViewModel(
            new Entity
            {
                TableName = "Employee",
                Columns =
                {
                    new Column
                    {
                        Name = "Id",
                        DataType = "int",
                        IsPrimaryKey = true,
                    },
                    new Column
                    {
                        Name = "ManagerId",
                        DataType = "int",
                        IsForeignKey = true,
                        IsNullable = true,
                    },
                },
            },
            new EntityLayout { X = 200, Y = 150 }
        );

        vm.Entities.Add(employee);

        for (var i = 0; i < count; i++)
        {
            vm.Relationships.Add(
                new RelationshipViewModel(
                    new Relationship
                    {
                        SourceEntityId = employee.Id,
                        TargetEntityId = employee.Id,
                        Type = RelationshipType.OneToMany,
                        IsLogical = isLogical,
                    },
                    employee,
                    employee
                )
            );
        }

        return vm;
    }

    /// <summary>エンティティ 2 件と、その間のリレーションの VM を組み立てる</summary>
    /// <param name="isLogical">論理のリレーションか</param>
    /// <param name="count">リレーションの本数（2 本以上は番号ごとに平行にずれる）</param>
    private static MainViewModel CreateViewModelWithTwoEntitiesAndRelationship(
        bool isLogical = false,
        int count = 1
    )
    {
        var vm = new MainViewModel();
        var customer = new EntityViewModel(
            new Entity
            {
                TableName = "Customer",
                Columns =
                {
                    new Column
                    {
                        Name = "Id",
                        DataType = "int",
                        IsPrimaryKey = true,
                    },
                    new Column
                    {
                        Name = "Name",
                        DataType = "nvarchar(50)",
                        IsNullable = true,
                    },
                },
            },
            new EntityLayout { X = 0, Y = 0 }
        );
        var order = new EntityViewModel(
            new Entity
            {
                TableName = "Order",
                Columns =
                {
                    new Column
                    {
                        Name = "Id",
                        DataType = "int",
                        IsPrimaryKey = true,
                    },
                    new Column
                    {
                        Name = "CustomerId",
                        DataType = "int",
                        IsForeignKey = true,
                    },
                },
            },
            new EntityLayout { X = 400, Y = 250 }
        );

        vm.Entities.Add(customer);
        vm.Entities.Add(order);

        for (var i = 0; i < count; i++)
        {
            vm.Relationships.Add(
                new RelationshipViewModel(
                    new Relationship
                    {
                        SourceEntityId = customer.Id,
                        TargetEntityId = order.Id,
                        IsLogical = isLogical,
                    },
                    customer,
                    order
                )
            );
        }

        return vm;
    }

    /// <summary>Drawing ツリーを再帰走査し、含まれる図形ジオメトリを列挙する</summary>
    private static IEnumerable<Geometry> EnumerateGeometries(Drawing? drawing) =>
        EnumerateGeometryDrawings(drawing).Select(geometryDrawing => geometryDrawing.Geometry);

    /// <summary>Drawing ツリーを再帰走査し、ジオメトリを持つ <see cref="GeometryDrawing"/> を列挙する</summary>
    private static IEnumerable<GeometryDrawing> EnumerateGeometryDrawings(Drawing? drawing)
    {
        switch (drawing)
        {
            case GeometryDrawing geometryDrawing when geometryDrawing.Geometry is not null:
                yield return geometryDrawing;
                break;

            case DrawingGroup group:
                foreach (var child in group.Children.SelectMany(EnumerateGeometryDrawings))
                {
                    yield return child;
                }

                break;
        }
    }

    /// <summary>Drawing ツリーを再帰走査し、含まれる <see cref="GlyphRunDrawing"/> の数を数える</summary>
    private static int CountGlyphRunDrawings(Drawing? drawing) =>
        drawing switch
        {
            GlyphRunDrawing => 1,
            DrawingGroup group => group.Children.Sum(CountGlyphRunDrawings),
            _ => 0,
        };
}
