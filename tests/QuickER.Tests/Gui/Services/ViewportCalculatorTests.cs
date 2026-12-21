using System.Windows;
using AwesomeAssertions;
using QuickER.Services;

namespace QuickER.Tests.Gui.Services;

/// <summary><see cref="ViewportCalculator"/> のズーム・fit 計算を検証するテストクラス</summary>
/// <remarks>UI に依存しない純関数のみを対象とする。</remarks>
public class ViewportCalculatorTests
{
    /// <summary>下限（50%）未満は 50% へ丸められることを検証する</summary>
    [Fact(DisplayName = "ClampZoom: 下限未満は 0.5 に丸める")]
    public void ClampZoom_BelowMin_ClampsToMin()
    {
        ViewportCalculator.ClampZoom(0.01).Should().Be(ViewportCalculator.MinZoom);
    }

    /// <summary>上限（200%）超は 200% へ丸められることを検証する</summary>
    [Fact(DisplayName = "ClampZoom: 上限超は 2.0 に丸める")]
    public void ClampZoom_AboveMax_ClampsToMax()
    {
        ViewportCalculator.ClampZoom(10.0).Should().Be(ViewportCalculator.MaxZoom);
    }

    /// <summary>範囲内の値はそのまま返ることを検証する</summary>
    [Fact(DisplayName = "ClampZoom: 範囲内はそのまま")]
    public void ClampZoom_WithinRange_ReturnsSame()
    {
        ViewportCalculator.ClampZoom(1.5).Should().Be(1.5);
    }

    /// <summary>境界値がそのまま採用されることを検証する</summary>
    [Fact(DisplayName = "ClampZoom: 境界値はそのまま採用")]
    public void ClampZoom_Boundaries_ReturnedAsIs()
    {
        ViewportCalculator.ClampZoom(ViewportCalculator.MinZoom).Should().Be(0.5);
        ViewportCalculator.ClampZoom(ViewportCalculator.MaxZoom).Should().Be(2.0);
    }

    /// <summary>NaN は既定倍率 1.0 として扱われることを検証する</summary>
    [Fact(DisplayName = "ClampZoom: NaN は 1.0 として扱う")]
    public void ClampZoom_NaN_ReturnsOne()
    {
        ViewportCalculator.ClampZoom(double.NaN).Should().Be(1.0);
    }

    /// <summary>10% の倍数からの増減が次/前の倍数へ 1 ステップだけ進むことを検証する</summary>
    [Theory(DisplayName = "ZoomInStep/ZoomOutStep: 10% の倍数から 1 ステップ進む")]
    [InlineData(1.0, 1.1, 0.9)]
    [InlineData(0.6, 0.7, 0.5)]
    [InlineData(1.9, 2.0, 1.8)]
    public void ZoomSteps_FromExactMultiple_AdvanceOneStep(
        double zoom,
        double expectedIn,
        double expectedOut
    )
    {
        ViewportCalculator.ZoomInStep(zoom).Should().BeApproximately(expectedIn, 1e-9);
        ViewportCalculator.ZoomOutStep(zoom).Should().BeApproximately(expectedOut, 1e-9);
    }

    /// <summary>中途半端な倍率が次/前の 10% の倍数へスナップすることを検証する</summary>
    [Fact(DisplayName = "ZoomInStep/ZoomOutStep: 中途半端な倍率は 10% の倍数へスナップ")]
    public void ZoomSteps_FromArbitraryZoom_SnapToMultiples()
    {
        ViewportCalculator.ZoomInStep(0.873).Should().BeApproximately(0.9, 1e-9);
        ViewportCalculator.ZoomOutStep(0.873).Should().BeApproximately(0.8, 1e-9);
    }

    /// <summary>二進浮動小数点で誤差を持つ倍数（0.1*3 等）でも 1 ステップだけ進むことを検証する</summary>
    [Fact(DisplayName = "ZoomInStep/ZoomOutStep: 浮動小数点誤差のある倍数でも 1 ステップ")]
    public void ZoomSteps_WithFloatNoise_AdvanceExactlyOneStep()
    {
        // 0.1 * 6 は 0.6000000000000001 になる（二進表現の誤差）
        var noisy = 0.1 * 6;

        ViewportCalculator.ZoomInStep(noisy).Should().BeApproximately(0.7, 1e-9);
        ViewportCalculator.ZoomOutStep(noisy).Should().BeApproximately(0.5, 1e-9);
    }

    /// <summary>上限・下限では 1 ステップ進めてもクランプで頭打ちになることを検証する</summary>
    [Fact(DisplayName = "ZoomInStep/ZoomOutStep: 上下限でクランプされる")]
    public void ZoomSteps_AtBounds_AreClamped()
    {
        ViewportCalculator.ZoomInStep(ViewportCalculator.MaxZoom).Should().Be(2.0);
        ViewportCalculator.ZoomOutStep(ViewportCalculator.MinZoom).Should().Be(0.5);
    }

    /// <summary>
    /// ズーム後、マウス直下のコンテンツ座標がズーム前と一致すること（不変量）を検証する
    /// </summary>
    [Theory(DisplayName = "ZoomAtPoint: マウス直下のコンテンツ座標が不動")]
    [InlineData(1.0, 1.1, 300, 200, 500, 400)]
    [InlineData(2.0, 1.0, 100, 150, 800, 600)]
    [InlineData(1.0, 2.0, 0, 0, 0, 0)]
    [InlineData(1.5, 0.5, 250, 250, 1000, 500)]
    public void ZoomAtPoint_ContentPointUnderMouse_IsInvariant(
        double oldZoom,
        double newZoom,
        double mouseX,
        double mouseY,
        double offsetX,
        double offsetY
    )
    {
        var mouse = new Point(mouseX, mouseY);
        var oldOffset = new Vector(offsetX, offsetY);

        var newOffset = ViewportCalculator.ZoomAtPoint(oldZoom, newZoom, mouse, oldOffset);

        // ズーム前後でマウス直下のコンテンツ座標（論理座標）を突き合わせる
        var contentBefore = new Point(
            (oldOffset.X + mouse.X) / oldZoom,
            (oldOffset.Y + mouse.Y) / oldZoom
        );
        var contentAfter = new Point(
            (newOffset.X + mouse.X) / newZoom,
            (newOffset.Y + mouse.Y) / newZoom
        );

        // 下限 0 でクランプされない範囲では厳密に一致する（本ケースはいずれも正のオフセット）
        contentAfter.X.Should().BeApproximately(contentBefore.X, 1e-9);
        contentAfter.Y.Should().BeApproximately(contentBefore.Y, 1e-9);
    }

    /// <summary>算出オフセットが負になるケースでは 0 で下限クランプされることを検証する</summary>
    [Fact(DisplayName = "ZoomAtPoint: 負オフセットは 0 に丸める")]
    public void ZoomAtPoint_NegativeOffset_ClampedToZero()
    {
        // 縮小 + 原点付近では逆算オフセットが負になり得る
        var newOffset = ViewportCalculator.ZoomAtPoint(
            2.0,
            0.5,
            new Point(10, 10),
            new Vector(0, 0)
        );

        newOffset.X.Should().BeGreaterThanOrEqualTo(0);
        newOffset.Y.Should().BeGreaterThanOrEqualTo(0);
    }

    /// <summary>コンテンツが余白込みで収まる倍率が選ばれることを検証する</summary>
    [Fact(DisplayName = "CalculateFit: 余白込みで収まる倍率を選ぶ")]
    public void CalculateFit_ChoosesFittingZoom()
    {
        // 900x800 のコンテンツ、余白 50、ビューポート 900x900
        var bounds = new Rect(100, 100, 900, 800);
        var fit = ViewportCalculator.CalculateFit(bounds, new Size(900, 900), 50);

        // 制約は幅: 900 / (900 + 100) = 0.9、高さ: 900 / (800 + 100) = 1.0 → 小さい方の 0.9
        fit.Zoom.Should().BeApproximately(0.9, 1e-9);
    }

    /// <summary>fit 後、コンテンツ中心がビューポート中央に来ることを検証する</summary>
    [Fact(DisplayName = "CalculateFit: コンテンツ中心がビューポート中央に来る")]
    public void CalculateFit_CentersContent()
    {
        // 中心 * zoom がビューポート半分を上回り、オフセットが両軸とも正になる配置を選ぶ
        var bounds = new Rect(600, 700, 400, 200);
        var viewport = new Size(1000, 1000);
        var fit = ViewportCalculator.CalculateFit(bounds, viewport, 50);

        // コンテンツ中心（論理座標）
        var centerX = bounds.X + bounds.Width / 2;
        var centerY = bounds.Y + bounds.Height / 2;

        // オフセットが正のケースなので、中心 * zoom - offset がビューポート中央に一致する
        var screenCenterX = centerX * fit.Zoom - fit.Offset.X;
        var screenCenterY = centerY * fit.Zoom - fit.Offset.Y;

        screenCenterX.Should().BeApproximately(viewport.Width / 2, 1e-6);
        screenCenterY.Should().BeApproximately(viewport.Height / 2, 1e-6);
    }

    /// <summary>ビューポートに余裕があっても fit は等倍を超えて拡大しないことを検証する</summary>
    [Fact(DisplayName = "CalculateFit: 小さい図でも 100% を超えて拡大しない")]
    public void CalculateFit_DoesNotZoomBeyondIdentity()
    {
        // 小さいコンテンツは理論上巨大な倍率で収まるが、fit は縮小専用のため等倍で頭打ち
        var bounds = new Rect(0, 0, 10, 10);
        var fit = ViewportCalculator.CalculateFit(bounds, new Size(2000, 2000), 0);

        fit.Zoom.Should().Be(1.0);
    }

    /// <summary>巨大コンテンツでも明示の「全体を表示」が下限 50% を下回らないことを検証する</summary>
    [Fact(DisplayName = "CalculateFit: 倍率は手動ズーム下限 50% でクランプ")]
    public void CalculateFit_ClampsToMinZoom()
    {
        // 理論倍率が 50% を下回る大きいコンテンツは MinZoom で頭打ち
        // （それ以上の縮小はミニマップに委ねる）
        var bounds = new Rect(0, 0, 100000, 100000);
        var fit = ViewportCalculator.CalculateFit(bounds, new Size(500, 500), 0);

        fit.Zoom.Should().Be(ViewportCalculator.MinZoom);
    }

    /// <summary>明示 fit の下限が手動ズームの下限と同じであることを固定する</summary>
    [Fact(DisplayName = "CalculateFit: 明示 fit の下限は手動ズーム下限と同じ")]
    public void ExplicitFitFloor_MatchesManualMinZoom()
    {
        // 「全体を表示」は名前どおり全体を見せるのが役目なので、手動で縮められる限界より
        // 手前で頭打ちにしない（fit 専用の下限は設けない）。自動 fit だけが別の下限を使う
        ViewportCalculator.MinZoom.Should().Be(0.5);
        ViewportCalculator.NoShrinkMinZoom.Should().BeGreaterThan(ViewportCalculator.MinZoom);
    }

    /// <summary>図が現れた経路の fit は収まらなくても縮小せず等倍のままであることを検証する</summary>
    /// <remarks>
    /// 開いた直後に縮小すると、大きい図では文字が読めない大きさで初期表示される。
    /// 下限を等倍にして「読めること」を優先し、収まらないぶんはスクロールへ委ねる。
    /// </remarks>
    [Fact(DisplayName = "CalculateFit: 自動 fit は縮小せず 100% のまま")]
    public void CalculateFit_NoShrink_KeepsIdentityZoom()
    {
        var bounds = new Rect(0, 0, 100000, 100000);

        var fit = ViewportCalculator.CalculateFit(
            bounds,
            new Size(500, 500),
            0,
            ViewportCalculator.NoShrinkMinZoom
        );

        fit.Zoom.Should().Be(1.0);
        ViewportCalculator.NoShrinkMinZoom.Should().Be(1.0);
    }

    /// <summary>収まらない軸は中央でなく余白込みの左上へ寄せることを検証する</summary>
    /// <remarks>
    /// 中央寄せのままだと、開いた直後に図の「真ん中」が映って左上から読み始められない。
    /// 縮小しない自動 fit では画面外が増えるぶん、この差がそのまま初期表示の使い勝手になる。
    /// </remarks>
    [Fact(DisplayName = "CalculateFit: 収まらない軸は左上へ寄せる")]
    public void CalculateFit_WhenContentOverflows_AlignsToTopLeft()
    {
        var bounds = new Rect(300, 400, 5000, 5000);
        const double margin = 50;

        var fit = ViewportCalculator.CalculateFit(
            bounds,
            new Size(800, 600),
            margin,
            ViewportCalculator.NoShrinkMinZoom
        );

        // 等倍なので、余白込みの左上（300-50, 400-50）がそのままスクロール位置になる
        fit.Offset.X.Should().BeApproximately(bounds.X - margin, 1e-9);
        fit.Offset.Y.Should().BeApproximately(bounds.Y - margin, 1e-9);
    }

    /// <summary>片方の軸だけ収まらない場合に、軸ごとに寄せ方が切り替わることを検証する</summary>
    [Fact(DisplayName = "CalculateFit: 収まる軸は中央・収まらない軸は先頭で独立に決まる")]
    public void CalculateFit_MixedOverflow_DecidesPerAxis()
    {
        // 幅だけ大きく、高さはビューポートに収まる配置
        var bounds = new Rect(300, 400, 5000, 100);
        const double margin = 50;
        var viewport = new Size(800, 600);

        var fit = ViewportCalculator.CalculateFit(
            bounds,
            viewport,
            margin,
            ViewportCalculator.NoShrinkMinZoom
        );

        fit.Offset.X.Should().BeApproximately(bounds.X - margin, 1e-9, "収まらない軸は先頭へ");

        var screenCenterY = (bounds.Y + bounds.Height / 2) * fit.Zoom - fit.Offset.Y;
        screenCenterY.Should().BeApproximately(viewport.Height / 2, 1e-6, "収まる軸は中央へ");
    }

    /// <summary>空図（空矩形）は等倍・原点を返すことを検証する</summary>
    [Fact(DisplayName = "CalculateFit: 空図は 100% + 原点")]
    public void CalculateFit_EmptyContent_ReturnsIdentity()
    {
        var fit = ViewportCalculator.CalculateFit(Rect.Empty, new Size(1000, 800), 80);

        fit.Zoom.Should().Be(1.0);
        fit.Offset.Should().Be(new Vector(0, 0));
    }

    /// <summary>ゼロサイズのビューポートは等倍・原点を返すことを検証する</summary>
    [Fact(DisplayName = "CalculateFit: ゼロサイズのビューポートは 100% + 原点")]
    public void CalculateFit_ZeroViewport_ReturnsIdentity()
    {
        var bounds = new Rect(0, 0, 100, 100);
        var fit = ViewportCalculator.CalculateFit(bounds, new Size(0, 0), 80);

        fit.Zoom.Should().Be(1.0);
        fit.Offset.Should().Be(new Vector(0, 0));
    }

    /// <summary>ゼロサイズのコンテンツは等倍・原点を返すことを検証する</summary>
    [Fact(DisplayName = "CalculateFit: ゼロサイズのコンテンツは 100% + 原点")]
    public void CalculateFit_ZeroSizeContent_ReturnsIdentity()
    {
        var bounds = new Rect(50, 50, 0, 0);
        var fit = ViewportCalculator.CalculateFit(bounds, new Size(1000, 800), 80);

        fit.Zoom.Should().Be(1.0);
        fit.Offset.Should().Be(new Vector(0, 0));
    }

    /// <summary>ビューポート未確定時は従来の左上カスケード配置になることを検証する</summary>
    [Fact(DisplayName = "NextEntityPosition: ビューポート未確定は従来カスケード")]
    public void NextEntityPosition_EmptyViewport_FallsBackToLegacyCascade()
    {
        var p0 = ViewportCalculator.NextEntityPosition(Rect.Empty, 0, 200);
        var p2 = ViewportCalculator.NextEntityPosition(Rect.Empty, 2, 200);

        p0.Should().Be(new Point(60, 60));
        p2.Should().Be(new Point(120, 120));
    }

    /// <summary>スクロール済みビューポートの内側（左上＋余白）へ配置されることを検証する</summary>
    [Fact(DisplayName = "NextEntityPosition: スクロール済み表示領域の内側へ配置")]
    public void NextEntityPosition_ScrolledViewport_PlacesInsideVisibleArea()
    {
        var viewport = new Rect(1000, 800, 900, 600);
        var p = ViewportCalculator.NextEntityPosition(viewport, 0, 200);

        p.Should().Be(new Point(1060, 860));
        viewport.Contains(new Rect(p.X, p.Y, 200, 100)).Should().BeTrue();
    }

    /// <summary>連続追加の斜めずらしが 8 個ごとに折り返し、表示領域内へ留まることを検証する</summary>
    [Fact(DisplayName = "NextEntityPosition: 斜めずらしは 8 個で折り返す")]
    public void NextEntityPosition_Cascade_WrapsEveryEight()
    {
        var viewport = new Rect(1000, 800, 900, 600);

        var p7 = ViewportCalculator.NextEntityPosition(viewport, 7, 200);
        var p8 = ViewportCalculator.NextEntityPosition(viewport, 8, 200);

        p7.Should().Be(new Point(1060 + 210, 860 + 210));
        p8.Should().Be(new Point(1060, 860));
    }

    /// <summary>ビューポートが狭い場合は右端・下端からはみ出さないよう内側へ寄せることを検証する</summary>
    [Fact(DisplayName = "NextEntityPosition: 狭い表示領域でははみ出さず内側へ寄せる")]
    public void NextEntityPosition_NarrowViewport_ClampsInside()
    {
        // 幅 250 のビューポートに幅 200 のエンティティ → x は Right - 200 - 20 へ寄る
        var viewport = new Rect(1000, 800, 250, 200);
        var p = ViewportCalculator.NextEntityPosition(viewport, 0, 200);

        p.X.Should().Be(1000 + 250 - 200 - 20);
        p.Y.Should().Be(800 + 200 - 160);
    }

    /// <summary>指定点が拡大後にビューポート中央へ来るオフセットを返すことを検証する</summary>
    [Fact(DisplayName = "CenterOnPoint: 点がビューポート中央へ来る")]
    public void CenterOnPoint_PlacesPointAtViewportCenter()
    {
        var contentPoint = new Point(600, 400);
        var viewport = new Size(1000, 800);
        const double zoom = 1.5;

        var offset = ViewportCalculator.CenterOnPoint(contentPoint, zoom, viewport);

        // 拡大後の点位置からオフセットを引いた画面座標がビューポート中央に一致する
        var screenX = contentPoint.X * zoom - offset.X;
        var screenY = contentPoint.Y * zoom - offset.Y;

        screenX.Should().BeApproximately(viewport.Width / 2, 1e-9);
        screenY.Should().BeApproximately(viewport.Height / 2, 1e-9);
    }

    /// <summary>倍率を変えても点が中央に来る（倍率は維持され座標系のみ拡縮する）ことを検証する</summary>
    [Theory(DisplayName = "CenterOnPoint: 任意の倍率で中央に据える")]
    [InlineData(1.0)]
    [InlineData(2.5)]
    public void CenterOnPoint_HonorsGivenZoom(double zoom)
    {
        // オフセットが両軸とも正になる（クランプされない）配置を選ぶ
        var contentPoint = new Point(800, 800);
        var viewport = new Size(1200, 900);

        var offset = ViewportCalculator.CenterOnPoint(contentPoint, zoom, viewport);

        var screenX = contentPoint.X * zoom - offset.X;
        var screenY = contentPoint.Y * zoom - offset.Y;

        screenX.Should().BeApproximately(viewport.Width / 2, 1e-9);
        screenY.Should().BeApproximately(viewport.Height / 2, 1e-9);
    }

    /// <summary>中央配置に必要なオフセットが負になるケースでは 0 で下限クランプされることを検証する</summary>
    [Fact(DisplayName = "CenterOnPoint: 負オフセットは 0 に丸める")]
    public void CenterOnPoint_NegativeOffset_ClampedToZero()
    {
        // 原点付近の点は中央に据えようとすると左上オフセットが負になり得る
        var offset = ViewportCalculator.CenterOnPoint(new Point(10, 10), 1.0, new Size(1000, 800));

        offset.X.Should().Be(0);
        offset.Y.Should().Be(0);
    }

    // ---------------- CalculateMiniMapProjection / MiniMapProjection ----------------

    /// <summary>縦横比を保つ一様スケール（横長は幅制約、縦長は高さ制約）が採用されることを検証する</summary>
    [Fact(DisplayName = "MiniMap: 一様スケール（横長は幅、縦長は高さで制約）")]
    public void MiniMapProjection_UsesUniformScale()
    {
        // 横長コンテンツ 800x200・余白 0・枠 200x140 → 幅制約 200/800=0.25、高さ制約 140/200=0.7 → 0.25
        var wide = ViewportCalculator.CalculateMiniMapProjection(
            new Rect(0, 0, 800, 200),
            new Size(200, 140),
            0
        );
        wide.Scale.Should().BeApproximately(0.25, 1e-9);

        // 縦長コンテンツ 200x800 → 幅制約 200/200=1.0、高さ制約 140/800=0.175 → 0.175
        var tall = ViewportCalculator.CalculateMiniMapProjection(
            new Rect(0, 0, 200, 800),
            new Size(200, 140),
            0
        );
        tall.Scale.Should().BeApproximately(0.175, 1e-9);
    }

    /// <summary>余白込みコンテンツがミニマップ枠の中央に収まる（中心が枠中央へ来る）ことを検証する</summary>
    [Fact(DisplayName = "MiniMap: 余白込みコンテンツを枠中央へ寄せる")]
    public void MiniMapProjection_CentersContent()
    {
        var bounds = new Rect(100, 300, 800, 200);
        var size = new Size(200, 140);
        var projection = ViewportCalculator.CalculateMiniMapProjection(bounds, size, 40);

        // コンテンツ中心（論理座標）を投影すると枠中央へ来る
        var contentCenter = new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        var mapped = projection.ToMiniMap(contentCenter);

        mapped.X.Should().BeApproximately(size.Width / 2, 1e-6);
        mapped.Y.Should().BeApproximately(size.Height / 2, 1e-6);
    }

    /// <summary>順変換→逆変換の往復で元の座標へ戻る（往復一致）ことを検証する</summary>
    [Theory(DisplayName = "MiniMap: 順→逆変換の往復一致")]
    [InlineData(150, 400)]
    [InlineData(0, 0)]
    [InlineData(900, 500)]
    public void MiniMapProjection_RoundTrips(double x, double y)
    {
        var projection = ViewportCalculator.CalculateMiniMapProjection(
            new Rect(50, 200, 900, 400),
            new Size(200, 140),
            40
        );

        var content = new Point(x, y);
        var roundTripped = projection.ToContent(projection.ToMiniMap(content));

        roundTripped.X.Should().BeApproximately(content.X, 1e-6);
        roundTripped.Y.Should().BeApproximately(content.Y, 1e-6);
    }

    /// <summary>巨大コンテンツでもスケールがクランプされず、そのまま縮小率が採用されることを検証する</summary>
    [Fact(DisplayName = "MiniMap: 巨大コンテンツでもクランプしない")]
    public void MiniMapProjection_HugeContent_NotClamped()
    {
        // 100000x100000・余白 0・枠 200x140 → 140/100000=0.0014（fit の下限 80% を大きく下回る）
        var projection = ViewportCalculator.CalculateMiniMapProjection(
            new Rect(0, 0, 100000, 100000),
            new Size(200, 140),
            0
        );

        projection.Scale.Should().BeApproximately(140.0 / 100000.0, 1e-12);
        projection.Scale.Should().BeLessThan(ViewportCalculator.MinZoom);
    }

    /// <summary>極小コンテンツでもスケールが等倍超へ拡大され、クランプされないことを検証する</summary>
    [Fact(DisplayName = "MiniMap: 極小コンテンツは等倍超へ拡大（クランプしない）")]
    public void MiniMapProjection_TinyContent_NotClamped()
    {
        // 10x10・余白 0・枠 200x140 → 幅 200/10=20、高さ 140/10=14 → 14（100% を大きく超える）
        var projection = ViewportCalculator.CalculateMiniMapProjection(
            new Rect(0, 0, 10, 10),
            new Size(200, 140),
            0
        );

        projection.Scale.Should().BeApproximately(14.0, 1e-9);
        projection.Scale.Should().BeGreaterThan(1.0);
    }

    /// <summary>空図・不正入力は等倍・原点の射影（恒等寄り）を返すことを検証する</summary>
    [Fact(DisplayName = "MiniMap: 空図・不正入力は等倍・原点の射影")]
    public void MiniMapProjection_EmptyOrInvalid_ReturnsIdentity()
    {
        var empty = ViewportCalculator.CalculateMiniMapProjection(
            Rect.Empty,
            new Size(200, 140),
            40
        );
        empty.Scale.Should().Be(1.0);
        empty.OffsetX.Should().Be(0);
        empty.OffsetY.Should().Be(0);

        var zeroSize = ViewportCalculator.CalculateMiniMapProjection(
            new Rect(0, 0, 100, 100),
            new Size(0, 0),
            40
        );
        zeroSize.Scale.Should().Be(1.0);
    }

    /// <summary>矩形の順変換が左上・寸法ともにスケール投影されることを検証する</summary>
    [Fact(DisplayName = "MiniMap: 矩形の順変換は左上・寸法ともにスケールする")]
    public void MiniMapProjection_RectForward_ScalesPositionAndSize()
    {
        var projection = new MiniMapProjection(0.5, 10, 20);

        var mapped = projection.ToMiniMap(new Rect(100, 200, 40, 60));

        mapped.X.Should().Be(100 * 0.5 + 10);
        mapped.Y.Should().Be(200 * 0.5 + 20);
        mapped.Width.Should().Be(40 * 0.5);
        mapped.Height.Should().Be(60 * 0.5);
    }
}
