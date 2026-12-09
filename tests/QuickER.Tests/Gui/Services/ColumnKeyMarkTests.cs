using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using AwesomeAssertions;
using QuickER.Documents;
using QuickER.Model;
using QuickER.Services;
using QuickER.ViewModels;
using static QuickER.Tests.TestSupport.WpfApplicationTestSupport;

namespace QuickER.Tests.Gui.Services;

/// <summary>
/// ER 図カードのキー標識（PK / FK / UQ）の判定と表示を 1 本化した
/// <see cref="ColumnKeyMarkPalette"/> と <see cref="ColumnViewModel"/> の派生プロパティを検証するテストクラス
/// </summary>
/// <remarks>
/// キャンバス XAML・ベクタ印刷・SVG 出力・寸法計測の 4 経路が同じ判定を共有するため、
/// 判定規則（PK &gt; FK &gt; UQ の優先度・簡易表示での可視性）をここで固定する。
/// </remarks>
public class ColumnKeyMarkTests
{
    [Theory(DisplayName = "キー標識は PK > FK > UQ の優先度で 1 つに畳まれる")]
    [InlineData(false, false, false, ColumnKeyMark.None)]
    [InlineData(true, false, false, ColumnKeyMark.PrimaryKey)]
    [InlineData(false, true, false, ColumnKeyMark.ForeignKey)]
    [InlineData(false, false, true, ColumnKeyMark.Unique)]
    [InlineData(true, true, true, ColumnKeyMark.PrimaryKey)]
    [InlineData(false, true, true, ColumnKeyMark.ForeignKey)]
    [InlineData(true, false, true, ColumnKeyMark.PrimaryKey)]
    public void Resolve_AppliesPriority(
        bool isPrimaryKey,
        bool isForeignKey,
        bool isUniqueMember,
        ColumnKeyMark expected
    )
    {
        ColumnKeyMarkPalette
            .Resolve(isPrimaryKey, isForeignKey, isUniqueMember)
            .Should()
            .Be(expected);
    }

    [Theory(DisplayName = "キー標識の表示文字はいずれも 2 文字（欄幅を変えない）")]
    [InlineData(ColumnKeyMark.None, "")]
    [InlineData(ColumnKeyMark.PrimaryKey, "PK")]
    [InlineData(ColumnKeyMark.ForeignKey, "FK")]
    [InlineData(ColumnKeyMark.Unique, "UQ")]
    public void GetText_ReturnsExpectedLabel(ColumnKeyMark mark, string expected)
    {
        ColumnKeyMarkPalette.GetText(mark).Should().Be(expected);
    }

    [Fact(DisplayName = "キー標識の配色は PK 赤・FK 青・UQ 緑")]
    public void GetColor_UsesDesignatedColors()
    {
        ColumnKeyMarkPalette.GetColor(ColumnKeyMark.PrimaryKey).Should().Be("#D93025");
        ColumnKeyMarkPalette.GetColor(ColumnKeyMark.ForeignKey).Should().Be("#1A73E8");
        ColumnKeyMarkPalette.GetColor(ColumnKeyMark.Unique).Should().Be("#188038");
    }

    [Fact(DisplayName = "簡易表示では UQ 行は畳まれる（PK/FK のみ表示）")]
    public void IsVisibleInCompactView_HidesUniqueOnlyRows()
    {
        ColumnKeyMarkPalette.IsVisibleInCompactView(ColumnKeyMark.PrimaryKey).Should().BeTrue();
        ColumnKeyMarkPalette.IsVisibleInCompactView(ColumnKeyMark.ForeignKey).Should().BeTrue();
        ColumnKeyMarkPalette.IsVisibleInCompactView(ColumnKeyMark.Unique).Should().BeFalse();
        ColumnKeyMarkPalette.IsVisibleInCompactView(ColumnKeyMark.None).Should().BeFalse();
    }

    [Fact(DisplayName = "一意制約の構成列になると ColumnViewModel の標識が UQ へ変わり通知される")]
    public void ColumnViewModel_KeyMark_FollowsUniqueMembership()
    {
        var code = new Column { Name = "Code", DataType = "nvarchar(20)" };
        var entity = new EntityViewModel(new Entity { TableName = "Customer", Columns = { code } });
        var column = entity.Columns[0];

        column.KeyMark.Should().Be(ColumnKeyMark.None);
        column.KeyMarkText.Should().BeEmpty();

        var notified = new List<string?>();
        column.PropertyChanged += (_, e) => notified.Add(e.PropertyName);

        entity.UniqueConstraints.Add(
            new UniqueConstraintViewModel(entity, new UniqueConstraint { ColumnIds = { code.Id } })
        );

        column.KeyMark.Should().Be(ColumnKeyMark.Unique);
        column.KeyMarkText.Should().Be("UQ");
        column.KeyMarkColor.Should().Be("#188038");
        notified
            .Should()
            .Contain(nameof(ColumnViewModel.KeyMarkText), "図の標識が即時更新されるための通知");
    }

    [Fact(
        DisplayName = "簡易表示の表示高さは UQ 構成列を含めても変わらない（カード高さの意味論を維持）"
    )]
    public void CompactViewHeight_IgnoresUniqueMembers()
    {
        var code = new Column { Name = "Code", DataType = "nvarchar(20)" };
        var entity = new EntityViewModel(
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
                    code,
                },
            },
            new EntityLayout { Width = 220 }
        );

        // キャッシュを介さず毎回計測し直す経路で比較する（DisplayHeight はキャッシュのため差が出ない）
        var before = DiagramMetricsService.EstimateEntityHeight(
            entity,
            showDescriptions: false,
            isCompactView: true
        );

        entity.UniqueConstraints.Add(
            new UniqueConstraintViewModel(entity, new UniqueConstraint { ColumnIds = { code.Id } })
        );

        DiagramMetricsService
            .EstimateEntityHeight(entity, showDescriptions: false, isCompactView: true)
            .Should()
            .Be(before);
    }

    /// <summary>標識 × 外部キーの状態 × 一意制約の状態の全組（論理の装いの判定の表）</summary>
    public static TheoryData<ColumnKeyMark, bool, bool> LogicalStateCombinations()
    {
        var data = new TheoryData<ColumnKeyMark, bool, bool>();

        foreach (var mark in Enum.GetValues<ColumnKeyMark>())
        {
            foreach (var foreignKey in new[] { false, true })
            {
                foreach (var unique in new[] { false, true })
                {
                    data.Add(mark, foreignKey, unique);
                }
            }
        }

        return data;
    }

    [Theory(
        DisplayName = "論理の装いは見えている標識の制約の状態だけで決まる（PK と標識なしは常に偽）"
    )]
    [MemberData(nameof(LogicalStateCombinations))]
    public void IsLogical_FollowsVisibleMarkOnly(ColumnKeyMark mark, bool foreignKey, bool unique)
    {
        var expected = mark switch
        {
            ColumnKeyMark.ForeignKey => foreignKey,
            ColumnKeyMark.Unique => unique,
            _ => false,
        };

        ColumnKeyMarkPalette.IsLogical(mark, foreignKey, unique).Should().Be(expected);
        (ColumnKeyMarkPalette.GetTextDecorations(mark, expected) is not null)
            .Should()
            .Be(expected, "下線は論理の標識にだけ当てる");
    }

    [Theory(
        DisplayName = "論理の標識の下線の幅の定数は標識の文字の幅と同じ（太字の Segoe UI 13px）"
    )]
    [InlineData(ColumnKeyMark.ForeignKey)]
    [InlineData(ColumnKeyMark.Unique)]
    public void UnderlineWidth_MatchesTextWidth(ColumnKeyMark mark)
    {
        RunSta(() =>
        {
            var text = new FormattedText(
                ColumnKeyMarkPalette.GetText(mark),
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(
                    new FontFamily("Segoe UI"),
                    FontStyles.Normal,
                    FontWeights.Bold,
                    FontStretches.Normal
                ),
                13,
                Brushes.Black,
                1.0
            );

            ColumnKeyMarkPalette
                .GetUnderlineWidth(mark)
                .Should()
                .BeApproximately(
                    text.Width,
                    0.01,
                    "SVG は文字を測れないので、印刷・SVG の幅を定数で持つ"
                );
        });
    }

    /// <summary>論理の装いを描く 4 か所の行（標識 × 論理か）</summary>
    public static TheoryData<ColumnKeyMark, bool> DecorationRows() =>
        new()
        {
            { ColumnKeyMark.ForeignKey, true },
            { ColumnKeyMark.ForeignKey, false },
            { ColumnKeyMark.Unique, true },
            { ColumnKeyMark.Unique, false },
        };

    [Theory(
        DisplayName = "論理の標識はキャンバス・印刷・SVG とも標識の色の破線の下線で描き、寸法は変えない"
    )]
    [MemberData(nameof(DecorationRows))]
    public void LogicalMark_IsDrawnAlikeEverywhere(ColumnKeyMark mark, bool isLogical)
    {
        RunSta(() =>
        {
            var vm = CreateKeyMarkDiagram(mark, isLogical);
            var column = MarkedColumn(vm, mark);
            var color = (Color)
                ColorConverter.ConvertFromString(ColumnKeyMarkPalette.GetColor(mark));

            // 派生の状態（列のルールと一意制約の構成列の再計算）
            column.KeyMark.Should().Be(mark);
            column.KeyMarkIsLogical.Should().Be(isLogical);

            // キャンバス：ベースラインの 2px 下の、標識の色・太さ 1・リレーションの線と同じ破線の下線
            if (isLogical)
            {
                var decoration = column.KeyMarkTextDecorations.Should().ContainSingle().Subject;
                decoration.Location.Should().Be(TextDecorationLocation.Baseline);
                decoration.PenOffset.Should().Be(ColumnKeyMarkPalette.LogicalUnderlineOffset);
                decoration.PenOffsetUnit.Should().Be(TextDecorationUnit.Pixel);
                AssertUnderlinePen(decoration.Pen, color);
            }
            else
            {
                column.KeyMarkTextDecorations.Should().BeNull();
            }

            // 印刷：標識の文字の後に同じペンで下線を引く（位置はベースラインの 2px 下・幅は定数）
            var drawing = DiagramVectorRenderer.RenderDiagram(vm).Drawing;
            var underlines = GeometryDrawings(drawing)
                .Where(geometryDrawing =>
                    geometryDrawing.Geometry is LineGeometry
                    && geometryDrawing.Pen?.Thickness
                        == ColumnKeyMarkPalette.LogicalUnderlineThickness
                )
                .ToList();

            if (isLogical)
            {
                var underline = underlines.Should().ContainSingle().Subject;
                AssertUnderlinePen(underline.Pen!, color);
                var line = (LineGeometry)underline.Geometry;
                (line.EndPoint.X - line.StartPoint.X)
                    .Should()
                    .Be(ColumnKeyMarkPalette.GetUnderlineWidth(mark));
                var markGlyph = GlyphRuns(drawing)
                    .Single(run =>
                        run.Characters is { } characters
                        && new string([.. characters]) == ColumnKeyMarkPalette.GetText(mark)
                    );
                line.StartPoint.Y.Should()
                    .BeApproximately(
                        markGlyph.BaselineOrigin.Y + ColumnKeyMarkPalette.LogicalUnderlineOffset,
                        0.001
                    );
            }
            else
            {
                underlines.Should().BeEmpty();
            }

            // SVG：標識の文字の後に同じ色・太さ・破線の line 要素（位置はベースラインの 2px 下・幅は定数）
            var svg = ImageExportService.BuildSvg(vm);
            var dash = $"stroke-dasharray=\"{RelationLineDash.SvgDashArray(1)}\"";
            var svgUnderlines = svg.Split('\n').Where(line => line.Contains(dash)).ToList();

            if (isLogical)
            {
                var underline = svgUnderlines.Should().ContainSingle().Subject;
                var cssClass = mark == ColumnKeyMark.ForeignKey ? "fk" : "uq";
                var baseline = Regex
                    .Match(svg, $"<text class=\"{cssClass}\" x=\"6\" y=\"([0-9.]+)\">")
                    .Groups[1]
                    .Value;
                var y = F(double.Parse(baseline, CultureInfo.InvariantCulture) + 2);
                underline
                    .Trim()
                    .Should()
                    .Be(
                        $"<line x1=\"6\" y1=\"{y}\" x2=\"{F(6 + ColumnKeyMarkPalette.GetUnderlineWidth(mark))}\" y2=\"{y}\""
                            + $" stroke=\"{ColumnKeyMarkPalette.GetColor(mark)}\" stroke-width=\"1\" {dash}/>"
                    );
            }
            else
            {
                svgUnderlines.Should().BeEmpty();
            }

            // 寸法：論理の標識でカードの高さは変わらない
            var order = vm.Entities.Single(entity => entity.TableName == "Order");
            DiagramMetricsService
                .EstimateEntityHeight(order, showDescriptions: false, isCompactView: false)
                .Should()
                .Be(
                    DiagramMetricsService.EstimateEntityHeight(
                        CreateKeyMarkDiagram(mark, !isLogical)
                            .Entities.Single(entity => entity.TableName == "Order"),
                        showDescriptions: false,
                        isCompactView: false
                    )
                );
        });
    }

    /// <summary>下線のペン（標識の色・太さ 1・リレーションの線と同じ破線・端は平ら）</summary>
    private static void AssertUnderlinePen(Pen pen, Color color)
    {
        ((SolidColorBrush)pen.Brush).Color.Should().Be(color);
        pen.Thickness.Should().Be(ColumnKeyMarkPalette.LogicalUnderlineThickness);
        pen.DashStyle.Dashes.Should().Equal(RelationLineDash.StrokeDashArray);
        pen.DashCap.Should().Be(PenLineCap.Flat);
    }

    /// <summary>標識を見る列（外部キーなら Order.CustomerId・一意制約なら Order.Code）</summary>
    private static ColumnViewModel MarkedColumn(MainViewModel vm, ColumnKeyMark mark) =>
        vm
            .Entities.Single(entity => entity.TableName == "Order")
            .Columns.Single(column =>
                column.Name == (mark == ColumnKeyMark.ForeignKey ? "CustomerId" : "Code")
            );

    /// <summary>
    /// Customer(Id) → Order(Id, Code, CustomerId) の外部キー（CustomerId）と、Order の一意制約（Code）を持つ図。
    /// <paramref name="mark"/> の制約だけ論理の印を <paramref name="isLogical"/> にし、もう一方は本物にする
    /// </summary>
    private static MainViewModel CreateKeyMarkDiagram(ColumnKeyMark mark, bool isLogical)
    {
        var vm = new MainViewModel();
        var customerKey = new Column
        {
            Name = "Id",
            DataType = "int",
            IsPrimaryKey = true,
        };
        var code = new Column { Name = "Code", DataType = "nvarchar(20)" };
        var customerId = new Column { Name = "CustomerId", DataType = "int" };
        var customer = new EntityViewModel(
            new Entity { TableName = "Customer", Columns = { customerKey } },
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
                    code,
                    customerId,
                },
                UniqueConstraints =
                {
                    new UniqueConstraint
                    {
                        ColumnIds = { code.Id },
                        IsLogical = mark == ColumnKeyMark.Unique && isLogical,
                    },
                },
            },
            new EntityLayout { X = 400, Y = 250 }
        );
        vm.Entities.Add(customer);
        vm.Entities.Add(order);
        vm.Relationships.Add(
            new RelationshipViewModel(
                new Relationship
                {
                    SourceEntityId = customer.Id,
                    TargetEntityId = order.Id,
                    Type = RelationshipType.OneToMany,
                    ColumnPairs = { new RelationshipColumnPair(customerKey.Id, customerId.Id) },
                    IsLogical = mark == ColumnKeyMark.ForeignKey && isLogical,
                },
                customer,
                order
            )
        );

        return vm;
    }

    /// <summary>SVG 出力と同じ書式（不変カルチャ・小数 2 桁まで）</summary>
    private static string F(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Drawing ツリーの <see cref="GeometryDrawing"/></summary>
    private static IEnumerable<GeometryDrawing> GeometryDrawings(Drawing? drawing) =>
        drawing switch
        {
            GeometryDrawing { Geometry: not null } geometryDrawing => [geometryDrawing],
            DrawingGroup group => group.Children.SelectMany(GeometryDrawings),
            _ => [],
        };

    /// <summary>Drawing ツリーの <see cref="GlyphRun"/></summary>
    private static IEnumerable<GlyphRun> GlyphRuns(Drawing? drawing) =>
        drawing switch
        {
            GlyphRunDrawing { GlyphRun: not null } glyph => [glyph.GlyphRun],
            DrawingGroup group => group.Children.SelectMany(GlyphRuns),
            _ => [],
        };
}
