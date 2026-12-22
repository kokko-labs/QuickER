using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using QuickER.Services;
using QuickER.ViewModels;

namespace QuickER.Behaviors;

/// <summary>
/// <see cref="ScrollViewer"/> にズーム・パン操作を付与する添付ビヘイビア
/// </summary>
/// <remarks>
/// <para>操作:</para>
/// <list type="bullet">
///   <item>Ctrl+ホイール: マウス位置を中心にズーム（<see cref="ViewportCalculator.ZoomAtPoint"/> でオフセット補正）</item>
///   <item>Shift+ホイール: 横スクロール。修飾なしのホイールは既定の縦スクロールへ素通し</item>
///   <item>中ボタンドラッグ / Space+左ドラッグ: パン</item>
/// </list>
/// <para>
/// 実際のズーム倍率は <see cref="MainViewModel.ZoomLevel"/> が保持し、
/// LayoutTransform(ScaleTransform) 経由でキャンバスへ反映される。
/// パン中は <see cref="IsPanActive"/> が true になり、<see cref="DragBehavior"/> の
/// エンティティ移動を抑止する。
/// </para>
/// <para>
/// Space はウィンドウ全体で監視し、キャンバスにフォーカスが無くてもパン待機に入る。横取りしないのは次の 2 つだけ:
/// </para>
/// <list type="bullet">
///   <item>テキスト入力（TextBox / PasswordBox 等）にフォーカスがあるとき（文字の入力を壊さない）</item>
///   <item>
///     Space を押下に使うコントロール（ボタン・チェックボックス・コンボボックス・一覧の項目・グリッドのセル）に、
///     <b>Tab などキーボード操作で</b>フォーカスが移ってきたとき（キーボードだけで操作する利用者が押せるように）。
///     ただしパンの実行中（中ボタンまたは Space＋左ボタンでドラッグしている最中）は除く。その間の Space はパンのもので、
///     ボタン類へ回すとボタンが ScrollViewer からキャプチャを奪ってパンが切れ、Space の解放でボタンが押される
///   </item>
/// </list>
/// <para>
/// マウスでクリックした直後のボタンや、別のウィンドウから戻った直後（どちらの操作で来たか分からない）は
/// パンを優先する。ツールバーのボタンを押したあと Space+ドラッグで見回す操作で、そのボタンを
/// もう一度押してしまわないため。どちらの操作で来たかは、ウィンドウの入力イベントで自前に覚える
/// （<see cref="OnWindowPreviewGotKeyboardFocus"/>）。
/// </para>
/// </remarks>
public static class CanvasViewportBehavior
{
    /// <summary>1 ホイールノッチあたりの横スクロール量（px）</summary>
    private const double HorizontalScrollStep = 48.0;

    /// <summary>
    /// Space 押下中またはパン中かどうか（<see cref="DragBehavior"/> がエンティティ移動を抑止するために参照する）
    /// </summary>
    public static bool IsPanActive
    {
        get => _isPanActive;
        private set => _isPanActive = value;
    }

    /// <summary>
    /// ホイールズームがオフセットを自前補正している間、コードビハインドの中央基準補正を抑止するフラグ
    /// </summary>
    /// <remarks>
    /// ホイールズームはマウス位置を中心に補正するため、View 側のビューポート中央補正と競合させない。
    /// ボタン・キー由来のズームでは false のままとし、中央基準補正を有効にする。
    /// </remarks>
    public static bool SuppressCenterZoomCorrection
    {
        get => _suppressCenterZoomCorrection;
        set => _suppressCenterZoomCorrection = value;
    }

    // 内部状態は静的フィールドで保持する（同時にパン可能なビューは 1 つに限られる前提）。
    //
    // すべて [ThreadStatic] にしてあるのは DragBehavior / RubberBandBehavior と同じ理由で、
    // 本番は単一の UI スレッドが読み書きするため意味は変わらないが、テストは複数の STA スレッドが
    // それぞれウィンドウを表示するため、付けないとプロセス全体で状態を奪い合う
    // （src/QuickER.Gui/Behaviors/CLAUDE.md「進行中操作の静的状態は [ThreadStatic]」）。
    // [ThreadStatic] のフィールド初期化子は最初のスレッドでしか走らないため、初期値はすべて
    // 型の既定（false / 0 / null）にしてある。

    /// <summary><see cref="IsPanActive"/> の実体</summary>
    [ThreadStatic]
    private static bool _isPanActive;

    /// <summary><see cref="SuppressCenterZoomCorrection"/> の実体</summary>
    [ThreadStatic]
    private static bool _suppressCenterZoomCorrection;

    /// <summary>Space キーが押下されているかどうか</summary>
    [ThreadStatic]
    private static bool _isSpaceDown;

    /// <summary>ドラッグによるパンの実行中かどうか</summary>
    [ThreadStatic]
    private static bool _isPanning;

    /// <summary>ウィンドウが受けた直前の入力がキーボードかどうか（false＝マウス、または入力がまだ無い）</summary>
    [ThreadStatic]
    private static bool _lastInputWasKeyboard;

    /// <summary>今のキーボードフォーカスが、キーボード操作で移ってきたものかどうか</summary>
    [ThreadStatic]
    private static bool _focusArrivedByKeyboard;

    /// <summary>
    /// ウィンドウが非アクティブになってから、まだキーもマウスも受けていないかどうか
    /// （この間のフォーカス移動＝戻ったときの復元は、どちらの操作で来たか分からない）
    /// </summary>
    [ThreadStatic]
    private static bool _focusOriginUnknown;

    /// <summary>パン開始時のマウス位置（ScrollViewer 基準）</summary>
    [ThreadStatic]
    private static Point _panStartMouse;

    /// <summary>パン開始時のスクロールオフセット</summary>
    [ThreadStatic]
    private static double _panStartHorizontal;

    [ThreadStatic]
    private static double _panStartVertical;

    /// <summary>対象 ScrollViewer</summary>
    [ThreadStatic]
    private static ScrollViewer? _scrollViewer;

    /// <summary>Space 監視を張ったウィンドウ（後始末で同じウィンドウから外すために持つ）</summary>
    /// <remarks>
    /// 後始末の時点では ScrollViewer が既に視覚ツリーから外れていることがあり、
    /// <see cref="Window.GetWindow"/> は <c>null</c> を返す。張った相手を覚えていないと購読が外れない。
    /// </remarks>
    [ThreadStatic]
    private static Window? _hostWindow;

    // ---------- 添付プロパティ ----------

    /// <summary>ズーム・パン機能の有効・無効を表す添付プロパティ</summary>
    public static readonly DependencyProperty IsEnabledProperty =
        DependencyProperty.RegisterAttached(
            "IsEnabled",
            typeof(bool),
            typeof(CanvasViewportBehavior),
            new PropertyMetadata(false, OnIsEnabledChanged)
        );

    /// <summary><see cref="IsEnabledProperty"/> の値を設定する</summary>
    public static void SetIsEnabled(DependencyObject d, bool value) =>
        d.SetValue(IsEnabledProperty, value);

    /// <summary><see cref="IsEnabledProperty"/> の値を取得する</summary>
    public static bool GetIsEnabled(DependencyObject d) => (bool)d.GetValue(IsEnabledProperty);

    /// <summary>添付プロパティ変更時にハンドラの登録・解除を行う</summary>
    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ScrollViewer sv)
        {
            return;
        }

        if ((bool)e.NewValue)
        {
            _scrollViewer = sv;
            sv.PreviewMouseWheel += OnPreviewMouseWheel;
            sv.PreviewMouseDown += OnPreviewMouseDown;
            sv.PreviewMouseMove += OnPreviewMouseMove;
            sv.PreviewMouseUp += OnPreviewMouseUp;

            // パン中に他要素へキャプチャを奪われた場合に状態が残留しないようにする
            sv.LostMouseCapture += OnLostMouseCapture;

            // Space 監視はウィンドウ全体で行う（キャンバスにフォーカスがなくても効かせるため）
            sv.Loaded += OnScrollViewerLoaded;

            // 画面から外れたときも後始末する（ウィンドウを閉じても IsEnabled は false にならないため）
            sv.Unloaded += OnScrollViewerUnloaded;
        }
        else
        {
            sv.PreviewMouseWheel -= OnPreviewMouseWheel;
            sv.PreviewMouseDown -= OnPreviewMouseDown;
            sv.PreviewMouseMove -= OnPreviewMouseMove;
            sv.PreviewMouseUp -= OnPreviewMouseUp;
            sv.LostMouseCapture -= OnLostMouseCapture;
            sv.Loaded -= OnScrollViewerLoaded;
            sv.Unloaded -= OnScrollViewerUnloaded;

            Detach(sv);
        }
    }

    /// <summary>ScrollViewer が画面から外れたときの後始末</summary>
    /// <remarks>
    /// ウィンドウを閉じても添付プロパティは false にならないため、ここを持たないと
    /// ウィンドウ側の購読と <see cref="_scrollViewer"/> の参照が残り続ける。
    /// </remarks>
    private static void OnScrollViewerUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is ScrollViewer sv)
        {
            Detach(sv);
        }
    }

    /// <summary>ウィンドウ側の購読を外し、対象 ScrollViewer の参照と進行中の状態を捨てる</summary>
    /// <remarks>
    /// <para>
    /// 外すのは <see cref="OnScrollViewerLoaded"/> がウィンドウへ張った 5 つ
    /// （<c>PreviewKeyDown</c> / <c>PreviewKeyUp</c> / <c>PreviewMouseDown</c> /
    /// <c>PreviewGotKeyboardFocus</c> / <c>Deactivated</c>）。ScrollViewer 自身の
    /// 購読しか外さないと、キャンバスを無効化・破棄したあともウィンドウのキー入力を拾い続け、
    /// <see cref="_scrollViewer"/> の参照がキャンバスの視覚ツリーを掴んだまま残る。
    /// </para>
    /// <para>
    /// 参照を捨てるのは<b>自分が対象のときだけ</b>＝別のビューが既に対象になっていれば触らない。
    /// </para>
    /// </remarks>
    private static void Detach(ScrollViewer sv)
    {
        if (!ReferenceEquals(_scrollViewer, sv))
        {
            // 対象でないビューの後始末では、対象側の購読に触らない
            return;
        }

        var window = _hostWindow ?? Window.GetWindow(sv);

        if (window is not null)
        {
            UnsubscribeWindow(window);
        }

        _hostWindow = null;
        _scrollViewer = null;
        _isSpaceDown = false;
        _isPanning = false;
        _lastInputWasKeyboard = false;
        _focusArrivedByKeyboard = false;
        _focusOriginUnknown = false;
        IsPanActive = false;
    }

    /// <summary>ウィンドウへ張る購読を外す（<see cref="Detach"/> と二重登録の防止が共有する）</summary>
    private static void UnsubscribeWindow(Window window)
    {
        window.PreviewKeyDown -= OnWindowPreviewKeyDown;
        window.PreviewKeyUp -= OnWindowPreviewKeyUp;
        window.PreviewMouseDown -= OnWindowPreviewMouseDown;
        window.PreviewGotKeyboardFocus -= OnWindowPreviewGotKeyboardFocus;
        window.Deactivated -= OnWindowDeactivated;
    }

    /// <summary>ScrollViewer ロード時に所属ウィンドウへ Space キー監視を登録する</summary>
    /// <remarks>
    /// <b>対象 ScrollViewer も張り直す。</b><c>Unloaded</c> はウィンドウを閉じるときだけでなく、
    /// 親の付け替えやテンプレートの再適用でも起きる。そこで <see cref="Detach"/> が参照を捨てたあと、
    /// ここで戻さないと「添付プロパティは有効なのに対象が null」になり、Space パンと
    /// それを見る処理がエラーも出さずに効かなくなる。
    /// </remarks>
    private static void OnScrollViewerLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ScrollViewer sv)
        {
            return;
        }

        if (GetIsEnabled(sv))
        {
            _scrollViewer = sv;
        }

        var window = Window.GetWindow(sv);

        if (window is null)
        {
            return;
        }

        // 二重登録を避けるため一度解除してから登録する
        UnsubscribeWindow(window);
        window.PreviewKeyDown += OnWindowPreviewKeyDown;
        window.PreviewKeyUp += OnWindowPreviewKeyUp;
        window.PreviewMouseDown += OnWindowPreviewMouseDown;
        window.PreviewGotKeyboardFocus += OnWindowPreviewGotKeyboardFocus;
        window.Deactivated += OnWindowDeactivated;
        _hostWindow = window;
    }

    /// <summary>ウィンドウ非アクティブ化時に Space 押下状態を破棄し、フォーカスの経緯を「不明」にする</summary>
    /// <remarks>
    /// <para>
    /// Space 押下中に Alt+Tab やダイアログ表示でフォーカスを失うと KeyUp を取り逃し、
    /// パン待機状態が固着して以降の左ドラッグがすべてパン扱いになる（エンティティを動かせなくなる）。
    /// パン実行中のキャプチャ喪失は <see cref="OnLostMouseCapture"/> が後始末する。
    /// </para>
    /// <para>
    /// 戻ったときは WPF がフォーカスを復元するが、そのフォーカスはキーボードとマウスのどちらで来たとも言えない。
    /// 戻ってから最初のキーかマウスの入力までに移ったフォーカスはパン側（キーボードで来なかった側）として記録する
    /// （<see cref="OnWindowPreviewGotKeyboardFocus"/>）。判断できないときにボタンを押さない側へ倒すため。
    /// </para>
    /// </remarks>
    private static void OnWindowDeactivated(object? sender, EventArgs e)
    {
        _isSpaceDown = false;

        // 戻ったときに復元されるフォーカスは、どちらの操作で来たか分からない＝パン側へ倒す
        _focusArrivedByKeyboard = false;
        _focusOriginUnknown = true;

        if (!_isPanning)
        {
            IsPanActive = false;

            if (_scrollViewer is { } sv)
            {
                sv.Cursor = null;
            }
        }
    }

    // ---------- ズーム / 横スクロール ----------

    /// <summary>Ctrl+ホイールでズーム、Shift+ホイールで横スクロールする</summary>
    private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer sv)
        {
            return;
        }

        var modifiers = BehaviorInput.Modifiers;

        // Ctrl 押下時: マウス位置を中心にズームする
        if ((modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (sv.DataContext is not MainViewModel vm)
            {
                return;
            }

            var oldZoom = vm.ZoomLevel;

            // 1 ノッチ = 10% 刻み（10% の倍数へスナップ）。ホイールの符号で拡大・縮小を切り替える
            var newZoom =
                e.Delta > 0
                    ? ViewportCalculator.ZoomInStep(oldZoom)
                    : ViewportCalculator.ZoomOutStep(oldZoom);

            ApplyZoomAtMouse(sv, vm, oldZoom, newZoom, BehaviorInput.GetPosition(e, sv));
            e.Handled = true;
            return;
        }

        // Shift 押下時: 横スクロールへ振り替える
        if ((modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
        {
            var delta = e.Delta > 0 ? -HorizontalScrollStep : HorizontalScrollStep;
            sv.ScrollToHorizontalOffset(sv.HorizontalOffset + delta);
            e.Handled = true;
            return;
        }

        // 修飾なしは既定の縦スクロールへ素通しする
    }

    /// <summary>指定マウス位置を中心にズーム倍率とスクロールオフセットを適用する</summary>
    private static void ApplyZoomAtMouse(
        ScrollViewer sv,
        MainViewModel vm,
        double oldZoom,
        double newZoom,
        Point mouse
    )
    {
        // 倍率が変わらない（クランプ境界）なら何もしない
        if (newZoom == oldZoom)
        {
            return;
        }

        var newOffset = ViewportCalculator.ZoomAtPoint(
            oldZoom,
            newZoom,
            mouse,
            new Vector(sv.HorizontalOffset, sv.VerticalOffset)
        );

        // ホイールズーム中はコードビハインドの中央基準補正を止め、マウス位置基準の補正のみを効かせる
        SuppressCenterZoomCorrection = true;
        vm.ZoomLevel = newZoom;
        SuppressCenterZoomCorrection = false;

        // 倍率とオフセットは同一フレーム内で確定させる。遅延（BeginInvoke）で反映すると
        // 「新倍率＋旧オフセット」の中間フレームが 1 枚描画されて画面がちらつくため、
        // UpdateLayout でスクロール範囲を即時確定してから続けてオフセットを適用する
        sv.UpdateLayout();
        sv.ScrollToHorizontalOffset(newOffset.X);
        sv.ScrollToVerticalOffset(newOffset.Y);
    }

    // ---------- パン ----------

    /// <summary>中ボタン、または Space+左ボタンの押下でパンを開始する</summary>
    private static void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ScrollViewer sv)
        {
            return;
        }

        // キャンバス内にはフォーカス可能要素がなく、クリックしてもプロパティパネル等の
        // TextBox からフォーカスが戻らない。フォーカスが編集コントロールに残ったままだと
        // Space パンがテキスト入力保護（IsTextInputFocused）に阻まれて効かなくなるため、
        // キャンバスへのマウス操作を「編集を離れた」合図としてフォーカスを引き取る
        if (!sv.IsKeyboardFocusWithin)
        {
            sv.Focus();
        }

        var isMiddle = BehaviorInput.MiddleButton(e) == MouseButtonState.Pressed;
        var isSpaceLeft = _isSpaceDown && BehaviorInput.LeftButton(e) == MouseButtonState.Pressed;

        if (!isMiddle && !isSpaceLeft)
        {
            return;
        }

        _isPanning = true;
        IsPanActive = true;
        _panStartMouse = BehaviorInput.GetPosition(e, sv);
        _panStartHorizontal = sv.HorizontalOffset;
        _panStartVertical = sv.VerticalOffset;

        sv.Cursor = Cursors.ScrollAll;
        sv.CaptureMouse();
        e.Handled = true;
    }

    /// <summary>パン中はマウス移動量に応じてスクロールオフセットを直接操作する</summary>
    private static void OnPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isPanning || sender is not ScrollViewer sv)
        {
            return;
        }

        var current = BehaviorInput.GetPosition(e, sv);

        // マウスを右へ動かすと内容が右へ動く（＝オフセットは減る）ため符号を反転する
        sv.ScrollToHorizontalOffset(_panStartHorizontal - (current.X - _panStartMouse.X));
        sv.ScrollToVerticalOffset(_panStartVertical - (current.Y - _panStartMouse.Y));
        e.Handled = true;
    }

    /// <summary>ボタン解放でパンを終了する</summary>
    private static void OnPreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isPanning || sender is not ScrollViewer sv)
        {
            return;
        }

        EndPan(sv);
        e.Handled = true;
    }

    /// <summary>パン実行中にマウスキャプチャを失った場合（ポップアップ表示等）に状態を後始末する</summary>
    private static void OnLostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_isPanning && sender is ScrollViewer sv)
        {
            EndPan(sv);
        }
    }

    /// <summary>パン状態を解除し、カーソルとマウスキャプチャを元に戻す</summary>
    private static void EndPan(ScrollViewer sv)
    {
        _isPanning = false;

        // Space 押下が継続している間はパン待機カーソル（Hand）を維持する
        IsPanActive = _isSpaceDown;
        sv.Cursor = _isSpaceDown ? Cursors.Hand : null;

        if (sv.IsMouseCaptured)
        {
            sv.ReleaseMouseCapture();
        }
    }

    // ---------- Space キー監視 ----------

    /// <summary>Space 押下でパン待機状態へ入る（テキスト入力と、キーボードで移ったボタン類は横取りしない）</summary>
    /// <remarks>
    /// <para>直前の入力の種類も、Space の判定より前にすべてのキーで記録する。</para>
    /// <para>
    /// パンが持つ Space の押しっぱなしの自動リピートも処理済みにする。届けると、フォーカスのあるボタン類がリピートで
    /// 押下に入り（解放で押される・チェックが切り替わる・マウスのキャプチャを奪ってパンが切れる）、グリッドのセルは
    /// 文字の入力として編集に入る。
    /// </para>
    /// </remarks>
    private static void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        _lastInputWasKeyboard = true;
        _focusOriginUnknown = false;

        if (e.Key != Key.Space)
        {
            return;
        }

        if (_isSpaceDown)
        {
            e.Handled = true;
            return;
        }

        // テキスト入力中の Space はプロパティパネルの編集を壊さないため横取りしない
        if (IsTextInputFocused())
        {
            return;
        }

        // Tab などで移ったボタン・チェックボックス等では、Space はその押下に使わせる。
        // パンの実行中は除く（ボタンがキャプチャを奪ってパンが切れ、解放で押される。リピートの判定し直しも同じ）
        if (!_isPanning && _focusArrivedByKeyboard && IsSpaceActivatedControlFocused())
        {
            return;
        }

        _isSpaceDown = true;
        IsPanActive = true;

        // 中ボタンのパンの実行中はパンのカーソル（全方向）のまま。パン待機の手へは、中ボタンを離したときに戻る
        if (!_isPanning && _scrollViewer is { } sv)
        {
            sv.Cursor = Cursors.Hand;
        }

        // キャンバス操作としての Space はスクロール等の既定動作を抑止する
        e.Handled = true;
    }

    /// <summary>Space 解放でパン待機状態を解除する</summary>
    private static void OnWindowPreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space || !_isSpaceDown)
        {
            return;
        }

        _isSpaceDown = false;

        // ドラッグ中でなければパン状態を解除し、カーソルを戻す
        if (!_isPanning)
        {
            IsPanActive = false;

            if (_scrollViewer is { } sv)
            {
                sv.Cursor = null;
            }
        }
    }

    /// <summary>ウィンドウ内のマウス押下を、直前の入力として記録する</summary>
    /// <remarks>
    /// <para>
    /// トンネル（Preview）で受けるので、押下を受けた要素がフォーカスを取るより先に記録が済む
    /// （タッチもマウスへ昇格してここへ届く）。
    /// </para>
    /// <para>
    /// <b>キーボードで来たという記録もここで落とす。</b>フォーカスが移らないマウス操作
    /// （既にフォーカスのあるボタンをクリックする・フォーカスを取らない余白をクリックする）では
    /// <see cref="OnWindowPreviewGotKeyboardFocus"/> が走らないため、落とさないと Tab で移ったときの記録が残り、
    /// マウスでクリックした直後のボタンの上の Space がそのボタンの押下になる（最後の操作がマウスならパン側）。
    /// </para>
    /// </remarks>
    private static void OnWindowPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        _lastInputWasKeyboard = false;
        _focusArrivedByKeyboard = false;
        _focusOriginUnknown = false;
    }

    /// <summary>ウィンドウ内でフォーカスが移ったとき、キーボード操作で移ってきたかを記録する</summary>
    /// <remarks>
    /// <para>
    /// 判断の材料は直前の入力の種類（<see cref="OnWindowPreviewKeyDown"/> /
    /// <see cref="OnWindowPreviewMouseDown"/> が記録）。Tab のフォーカス移動はキーの処理の中で起き、
    /// クリックのフォーカス移動はマウス押下の処理の中で起きるので、移動の時点で直前の入力が分かる。
    /// </para>
    /// <para>
    /// <c>InputManager.MostRecentInputDevice</c> を使わないのは、テストで流す擬似入力では値が入らず、
    /// この判定をテストで駆動できないため（ウィンドウの入力イベントなら製品と同じ経路で駆動できる）。
    /// 別のウィンドウの入力・フォーカス移動は、このウィンドウへ張った購読へ届かないので記録を書き換えない。
    /// </para>
    /// </remarks>
    private static void OnWindowPreviewGotKeyboardFocus(
        object sender,
        KeyboardFocusChangedEventArgs e
    )
    {
        _focusArrivedByKeyboard = _lastInputWasKeyboard && !_focusOriginUnknown;
    }

    /// <summary>Space を押下に使うコントロールにフォーカスがあるかどうかを判定する</summary>
    /// <remarks>
    /// ボタン類（<see cref="ButtonBase"/>＝ボタン・トグル・チェックボックス・ラジオボタン）・コンボボックス・
    /// 一覧の項目（コンボボックスの項目を含む）・ツリーの項目・グリッドのセル。
    /// </remarks>
    private static bool IsSpaceActivatedControlFocused()
    {
        return Keyboard.FocusedElement
            is ButtonBase
                or ComboBox
                or ListBoxItem
                or TreeViewItem
                or DataGridCell;
    }

    /// <summary>現在のフォーカスがテキスト編集コントロールにあるかどうかを判定する</summary>
    /// <remarks>TextBoxBase（TextBox / RichTextBox）と PasswordBox のとき true を返す。</remarks>
    private static bool IsTextInputFocused()
    {
        return Keyboard.FocusedElement is TextBoxBase or PasswordBox;
    }
}
