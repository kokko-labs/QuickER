using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using QuickER.UndoRedo;
using QuickER.ViewModels;

namespace QuickER.Behaviors;

/// <summary>親 <see cref="Canvas"/> 上の要素をドラッグで移動・リサイズ可能にする添付ビヘイビア</summary>
/// <remarks>
/// <para>使い方（XAML）:</para>
/// <code>
/// &lt;Border beh:DragBehavior.IsEnabled="True"
///         beh:DragBehavior.UndoRedoManager="{Binding DataContext.UndoRedo, RelativeSource={RelativeSource AncestorType=Window}}" /&gt;
/// </code>
/// <para>動作:</para>
/// <list type="number">
///   <item>マウス押下時に現在位置を保存し、対象要素へマウスをキャプチャする</item>
///   <item>マウス移動中は <see cref="EntityViewModel.X"/> / <see cref="EntityViewModel.Y"/> を直接更新する（リレーション線を追従させるため）</item>
///   <item>マウス解放時、移動量が閾値以上なら <see cref="MoveEntityCommand"/> を Undo スタックへ登録する（既に位置適用済みのため再 Execute はしない）</item>
///   <item>移動量が閾値未満ならクリックとみなし、<see cref="MainViewModel.OnEntityClicked(EntityViewModel)"/> で選択状態へ切り替える</item>
/// </list>
/// </remarks>
public static class DragBehavior
{
    /// <summary>クリック判定の許容ピクセル数（この範囲内の移動はクリック扱い）</summary>
    private const double ClickThreshold = 3.0;

    // ---------- 添付プロパティ ----------

    /// <summary>ドラッグ機能の有効・無効を表す添付プロパティ</summary>
    public static readonly DependencyProperty IsEnabledProperty =
        DependencyProperty.RegisterAttached(
            "IsEnabled",
            typeof(bool),
            typeof(DragBehavior),
            new PropertyMetadata(false, OnIsEnabledChanged)
        );

    /// <summary><see cref="IsEnabledProperty"/> の値を設定する</summary>
    public static void SetIsEnabled(DependencyObject d, bool value) =>
        d.SetValue(IsEnabledProperty, value);

    /// <summary><see cref="IsEnabledProperty"/> の値を取得する</summary>
    public static bool GetIsEnabled(DependencyObject d) => (bool)d.GetValue(IsEnabledProperty);

    /// <summary>移動コマンドの登録先 <see cref="UndoRedoManager"/> を保持する添付プロパティ</summary>
    public static readonly DependencyProperty UndoRedoManagerProperty =
        DependencyProperty.RegisterAttached(
            "UndoRedoManager",
            typeof(UndoRedoManager),
            typeof(DragBehavior),
            new PropertyMetadata(null)
        );

    /// <summary><see cref="UndoRedoManagerProperty"/> の値を設定する</summary>
    public static void SetUndoRedoManager(DependencyObject d, UndoRedoManager value) =>
        d.SetValue(UndoRedoManagerProperty, value);

    /// <summary><see cref="UndoRedoManagerProperty"/> の値を取得する</summary>
    public static UndoRedoManager? GetUndoRedoManager(DependencyObject d) =>
        (UndoRedoManager?)d.GetValue(UndoRedoManagerProperty);

    // 内部状態は静的フィールドで保持する（同時にドラッグ可能な要素は 1 つに限られる前提）。
    // 状態は UI スレッドの持ち物なので [ThreadStatic] を付ける。本番はドラッグ処理（ルーティング
    // イベント）もキャンセル（Dispatcher 経由の外部変更処理）も単一 UI スレッド上なので意味は変わらず、
    // 並列実行されるテストのスレッド間で状態を奪い合わなくなる（DragBehaviorCancelTests が固定）。

    /// <summary>ドラッグ開始時のキャンバス座標系マウス位置</summary>
    [ThreadStatic]
    private static Point _startMouse;

    /// <summary>ドラッグ開始時の対象 X 座標</summary>
    [ThreadStatic]
    private static double _startX;

    /// <summary>ドラッグ開始時の対象 Y 座標</summary>
    [ThreadStatic]
    private static double _startY;

    /// <summary>移動ドラッグ中かどうか</summary>
    [ThreadStatic]
    private static bool _isDragging;

    /// <summary>右端グリップによるリサイズ中かどうか</summary>
    [ThreadStatic]
    private static bool _isResizing;

    /// <summary>リサイズ開始時の幅</summary>
    [ThreadStatic]
    private static double _startWidth;

    /// <summary>ドラッグ中の要素</summary>
    [ThreadStatic]
    private static FrameworkElement? _draggedElement;

    /// <summary>ドラッグ中の要素を表示しているウィンドウの ViewModel（無ければ null）</summary>
    [ThreadStatic]
    private static MainViewModel? _owner;

    /// <summary>ドラッグ中要素に対応するエンティティ ViewModel</summary>
    [ThreadStatic]
    private static EntityViewModel? _draggedVm;

    /// <summary>グループ移動中かどうか（選択済みメンバーを Ctrl なしで押下したとき）</summary>
    [ThreadStatic]
    private static bool _isGroupDragging;

    /// <summary>グループ移動対象メンバーとドラッグ開始時の座標（押下対象を含む全選択メンバー）</summary>
    [ThreadStatic]
    private static List<(EntityViewModel Entity, double StartX, double StartY)>? _groupMembers;

    /// <summary>グループ移動メンバーの読み書き窓口</summary>
    /// <remarks>
    /// <see cref="ThreadStaticAttribute"/> を付けたフィールドの初期化子は最初のスレッドでしか
    /// 走らないため、フィールドは null 許容にして「null＝空」をここで吸収する。
    /// </remarks>
    private static List<(EntityViewModel Entity, double StartX, double StartY)> GroupMembers
    {
        get => _groupMembers ??= new();
        set => _groupMembers = value;
    }

    /// <summary>右端リサイズグリップの幅 (px)</summary>
    private const double GripWidth = 8;

    /// <summary>添付プロパティ <see cref="IsEnabledProperty"/> 変更時にハンドラの登録・解除を行う</summary>
    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe)
        {
            return;
        }

        if ((bool)e.NewValue)
        {
            // MouseBinding が MouseUp を Handled にする場合があるため handledEventsToo:true で登録。
            fe.AddHandler(
                UIElement.MouseLeftButtonDownEvent,
                (MouseButtonEventHandler)OnMouseDown,
                handledEventsToo: true
            );
            fe.AddHandler(
                UIElement.MouseMoveEvent,
                (MouseEventHandler)OnMouseMove,
                handledEventsToo: true
            );
            fe.AddHandler(
                UIElement.MouseLeftButtonUpEvent,
                (MouseButtonEventHandler)OnMouseUp,
                handledEventsToo: true
            );
            fe.AddHandler(
                UIElement.LostMouseCaptureEvent,
                (MouseEventHandler)OnLostCapture,
                handledEventsToo: true
            );
        }
        else
        {
            fe.RemoveHandler(
                UIElement.MouseLeftButtonDownEvent,
                (MouseButtonEventHandler)OnMouseDown
            );
            fe.RemoveHandler(UIElement.MouseMoveEvent, (MouseEventHandler)OnMouseMove);
            fe.RemoveHandler(UIElement.MouseLeftButtonUpEvent, (MouseButtonEventHandler)OnMouseUp);
            fe.RemoveHandler(UIElement.LostMouseCaptureEvent, (MouseEventHandler)OnLostCapture);
        }
    }

    /// <summary>指定要素から視覚ツリーを上方向にたどり最初に見つかった <see cref="Canvas"/> を返す</summary>
    private static Canvas? FindCanvas(DependencyObject? d) =>
        VisualAncestors.FirstOrSelf<Canvas>(d);

    /// <summary>マウス押下時にドラッグ開始位置を記録し、移動・リサイズの判定とマウスキャプチャを行う</summary>
    private static void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        // パン操作中（Space 押下 or 中ボタン等でのパン中）はエンティティ移動を発火させない
        if (CanvasViewportBehavior.IsPanActive)
        {
            return;
        }

        if (sender is not FrameworkElement fe)
        {
            return;
        }

        if (fe.DataContext is not EntityViewModel vm)
        {
            return;
        }

        var canvas = FindCanvas(fe);

        if (canvas is null)
        {
            return;
        }

        _draggedElement = fe;
        _draggedVm = vm;
        _owner = Window.GetWindow(fe)?.DataContext as MainViewModel;
        _startMouse = BehaviorInput.GetPosition(e, canvas);
        _startX = vm.X;
        _startY = vm.Y;
        _isGroupDragging = false;
        GroupMembers = new List<(EntityViewModel, double, double)>();

        // 右端グリップ範囲の押下はリサイズ、それ以外は移動として扱う
        var local = BehaviorInput.GetPosition(e, fe);

        if (local.X >= fe.ActualWidth - GripWidth && fe.ActualWidth > 0)
        {
            _isResizing = true;
            _isDragging = false;
            _startWidth = vm.Width;
        }
        else
        {
            _isDragging = true;
            _isResizing = false;

            // 選択済みメンバーを Ctrl なしで押下した場合はグループ移動へ入る
            // （Ctrl 押下時はトグル操作の意図なのでグループ移動しない）
            var isCtrlDown =
                (BehaviorInput.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;

            if (
                !isCtrlDown
                && vm.IsSelected
                && Window.GetWindow(fe)?.DataContext is MainViewModel main
                && main.SelectedEntities.Count >= 2
            )
            {
                _isGroupDragging = true;
                GroupMembers = main.SelectedEntities.Select(m => (m, m.X, m.Y)).ToList();
            }
        }

        fe.CaptureMouse();
        e.Handled = true;
    }

    /// <summary>
    /// マウス移動時に、押下前なら右端グリップ上のカーソル形状を切り替え、リサイズなら幅を、移動なら座標を
    /// ViewModel へ反映する
    /// </summary>
    /// <remarks>
    /// パンの待機中・パン中（<see cref="CanvasViewportBehavior.IsPanActive"/>）は、押下中の移動・リサイズを当てない
    /// （押した後に Space を押しても、見回しの間にカードが動かない）。Space を離せば、その後の移動から続きを当てる。
    /// </remarks>
    private static void OnMouseMove(object sender, MouseEventArgs e)
    {
        // 押下前（ドラッグ・リサイズの対象が無い）は、右端グリップ上でカーソル形状だけを切り替える
        if (_draggedElement is null || _draggedVm is null)
        {
            if (sender is FrameworkElement hovered)
            {
                hovered.Cursor = ResolveHoverCursor(hovered, BehaviorInput.GetPosition(e, hovered));
            }

            return;
        }

        if (BehaviorInput.LeftButton(e) != MouseButtonState.Pressed)
        {
            EndDrag(treatAsClick: false);
            return;
        }

        if (CanvasViewportBehavior.IsPanActive)
        {
            return;
        }

        var canvas = FindCanvas(_draggedElement);

        if (canvas is null)
        {
            return;
        }

        ApplyMove(BehaviorInput.GetPosition(e, canvas));
    }

    /// <summary>進行中のドラッグ・リサイズへ、キャンバス上のマウス位置を反映する</summary>
    /// <param name="pos">キャンバスを基準にしたマウス位置</param>
    /// <remarks>マウス入力から切り離して、テストからも 1 回の移動として呼べるようにしてある。</remarks>
    internal static void ApplyMove(Point pos)
    {
        if (_draggedVm is null)
        {
            return;
        }

        // 1 回の移動で変わる位置・幅の再計算（キャンバス・ミニマップ）は、移動ごとに 1 回へまとめる
        // （グループの移動は、まとめないとメンバー数×2 回作り直す）
        RunInLayoutScope(_owner, () => ApplyMoveCore(_draggedVm, pos));
    }

    /// <summary>位置・幅を当てる本体</summary>
    private static void ApplyMoveCore(EntityViewModel draggedVm, Point pos)
    {
        if (_isResizing)
        {
            var delta = pos.X - _startMouse.X;
            var newWidth = Math.Max(120, _startWidth + delta);
            draggedVm.Width = newWidth;
        }
        else if (_isDragging && _isGroupDragging)
        {
            // グループ移動: 全メンバーへ同一デルタを適用し相対配置を維持する。
            // 左端／上端が 0 に当たる場合はデルタごとクランプ（グループ剛体）する。
            var rawDeltaX = pos.X - _startMouse.X;
            var rawDeltaY = pos.Y - _startMouse.Y;

            var minX = GroupMembers.Min(m => m.StartX);
            var minY = GroupMembers.Min(m => m.StartY);
            var (deltaX, deltaY) = MainViewModel.ClampGroupDelta(minX, minY, rawDeltaX, rawDeltaY);

            foreach (var member in GroupMembers)
            {
                member.Entity.X = member.StartX + deltaX;
                member.Entity.Y = member.StartY + deltaY;
            }
        }
        else if (_isDragging)
        {
            var newX = _startX + (pos.X - _startMouse.X);
            var newY = _startY + (pos.Y - _startMouse.Y);
            // キャンバスは自動拡大するが負座標は許容しないため下限 0 で丸める
            draggedVm.X = Math.Max(0, newX);
            draggedVm.Y = Math.Max(0, newY);
        }
    }

    /// <summary>ウィンドウの ViewModel があれば、その位置・大きさの後回しの範囲の中で処理を実行する</summary>
    /// <remarks>範囲は <see cref="MainViewModel.RunDeferringLayoutRefresh"/> が try / finally で必ず閉じる。</remarks>
    private static void RunInLayoutScope(MainViewModel? owner, Action action)
    {
        if (owner is null)
        {
            action();

            return;
        }

        owner.RunDeferringLayoutRefresh(action);
    }

    /// <summary>グループのメンバーを開始時の位置へ戻す（クリック扱い・取り消し）</summary>
    private static void RestoreGroup(
        MainViewModel? owner,
        IReadOnlyList<(EntityViewModel Entity, double StartX, double StartY)> members
    ) =>
        RunInLayoutScope(
            owner,
            () =>
            {
                foreach (var member in members)
                {
                    member.Entity.X = member.StartX;
                    member.Entity.Y = member.StartY;
                }
            }
        );

    /// <summary>押下前のカードの上でのカーソル形状を決める（右端グリップ上ならリサイズ、それ以外は既定）</summary>
    /// <remarks>
    /// パン中は既定（null）にする。カードのカーソルは ScrollViewer に設定したパンのカーソルより優先されるため。
    /// </remarks>
    private static Cursor? ResolveHoverCursor(FrameworkElement element, Point local) =>
        !CanvasViewportBehavior.IsPanActive
        && element.ActualWidth > 0
        && local.X >= element.ActualWidth - GripWidth
            ? Cursors.SizeWE
            : null;

    /// <summary>マウス解放時に移動量からクリックかドラッグかを判定し、後処理を <see cref="EndDrag"/> へ委譲する</summary>
    private static void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging && !_isResizing)
        {
            return;
        }

        var canvas = FindCanvas(_draggedElement);
        var movedPx = double.PositiveInfinity;

        if (canvas is not null)
        {
            var pos = BehaviorInput.GetPosition(e, canvas);
            movedPx = (pos - _startMouse).Length;
        }

        EndDrag(treatAsClick: !_isResizing && movedPx <= ClickThreshold);
    }

    /// <summary>外部要因などでマウスキャプチャを失った場合に状態をリセットする</summary>
    private static void OnLostCapture(object sender, MouseEventArgs e)
    {
        if (_isDragging || _isResizing)
        {
            EndDrag(treatAsClick: false);
        }
    }

    /// <summary>ドラッグ状態を終了し、必要に応じて Undo 登録・選択処理を行う</summary>
    /// <param name="treatAsClick">true の場合は移動を取り消して ViewModel のクリックハンドラを呼ぶ</param>
    private static void EndDrag(bool treatAsClick)
    {
        var (
            element,
            vm,
            owner,
            oldX,
            oldY,
            oldWidth,
            wasResizing,
            wasGroupDragging,
            groupMembers,
            _
        ) = TakeInteraction();

        if (element is null || vm is null)
        {
            return;
        }

        if (element.IsMouseCaptured)
        {
            element.ReleaseMouseCapture();
        }

        element.Cursor = null;

        if (wasResizing)
        {
            // 幅変更は軽微なため Undo 登録は行わない。ただし保存対象なのでダーティにはする
            MarkWidthChanged(GetUndoRedoManager(element), oldWidth, vm.Width);
            return;
        }

        var isCtrlDown = (BehaviorInput.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;

        if (treatAsClick)
        {
            // クリック扱い時はドラッグ中の微小な座標変化を取り消す
            if (wasGroupDragging)
            {
                RestoreGroup(owner, groupMembers);
            }
            else
            {
                vm.X = oldX;
                vm.Y = oldY;
            }

            // Ctrl 押下時はトグル追加／除外、それ以外は単一選択へ委譲する
            // （グループのメンバーを Ctrl なしでクリックしたらその 1 個へ絞る＝Windows 標準）
            if (Window.GetWindow(element)?.DataContext is MainViewModel main)
            {
                if (isCtrlDown)
                {
                    main.ToggleEntitySelection(vm);
                }
                else
                {
                    main.OnEntityClicked(vm);
                }
            }

            return;
        }

        var mgr = GetUndoRedoManager(element);

        if (wasGroupDragging)
        {
            // グループ移動: 実際に座標が変わったメンバーがあれば複合コマンド 1 エントリで履歴登録する
            var moves = groupMembers
                .Select(m => (m.Entity, m.StartX, m.StartY, m.Entity.X, m.Entity.Y))
                .ToList();

            var hasMoved = moves.Any(m => m.Item4 != m.StartX || m.Item5 != m.StartY);

            if (hasMoved)
            {
                mgr?.Push(new GroupMoveEntitiesCommand(moves));
            }
        }
        else if (vm.X != oldX || vm.Y != oldY)
        {
            // 単一移動: 実際に座標が変わった場合のみ、適用済み移動を履歴へ登録する（再 Execute は不要）
            mgr?.Push(new MoveEntityCommand(vm, oldX, oldY, vm.X, vm.Y));
        }

        // 移動後の到達範囲に合わせてキャンバスサイズを再計算する
        if (Window.GetWindow(element)?.DataContext is MainViewModel mainVm)
        {
            mainVm.RefreshCanvasSize();
        }
    }

    /// <summary>進行中の移動・リサイズ・グループ移動をドラッグ開始時点へ戻して打ち切る</summary>
    /// <remarks>
    /// <para>
    /// 外部変更による再読込の入口（<see cref="MainViewModel"/>）から、自動再読込・確認ダイアログの
    /// どちらへ進むより前に呼ぶ。放置すると、図が置き換わったあとの <see cref="EndDrag"/> が
    /// 破棄済み要素から生きた <see cref="UndoRedoManager"/> を引いて移動コマンドを積み
    /// （＝再読込直後のクリーンな文書が即ダーティ化し幽霊 Undo が残る）、また確認ダイアログが
    /// マウスキャプチャ中に開くと <c>MouseLeftButtonUp</c> が届かず進行中状態が残る。
    /// </para>
    /// <para>
    /// <b>座標・幅は開始時点へ戻す。</b>ドラッグ中は ViewModel へ逐次反映されているため、静的状態を
    /// 落とすだけでは「位置は動いたのに Undo 履歴に無い」変更が図に残る（図が置き換わらない
    /// 「ダーティ＋続行」の経路では、その位置をユーザーが戻せない）。
    /// </para>
    /// <para>
    /// <b>コミット方式（<see cref="EndDrag"/> を走らせて履歴へ積む）は採らない。</b>クリーンな文書が
    /// コミットでダーティへ変わり、外部変更の分岐が自動再読込から確認ダイアログへ化けるため。
    /// </para>
    /// </remarks>
    internal static void CancelActiveDrag()
    {
        // 後続の MouseUp / MouseMove / LostMouseCapture を素通りさせるため、
        // キャプチャ解放より先に静的状態を落とす（EndDrag と同じ順序）
        var (
            element,
            vm,
            owner,
            startX,
            startY,
            startWidth,
            wasResizing,
            wasGroupDragging,
            groupMembers,
            wasActive
        ) = TakeInteraction();

        if (wasActive && vm is not null)
        {
            if (wasResizing)
            {
                vm.Width = startWidth;
            }
            else if (wasGroupDragging)
            {
                RestoreGroup(owner, groupMembers);
            }
            else
            {
                vm.X = startX;
                vm.Y = startY;
            }
        }

        if (element is null)
        {
            return;
        }

        if (element.IsMouseCaptured)
        {
            element.ReleaseMouseCapture();
        }

        element.Cursor = null;
    }

    /// <summary>進行中の操作を写し取ってから、静的状態を落とす（<see cref="EndDrag"/> と <see cref="CancelActiveDrag"/> が共有する）</summary>
    /// <remarks>写し取りより先に落とすと、後始末が読む開始時点の値を失う。</remarks>
    private static Interaction TakeInteraction()
    {
        var taken = new Interaction(
            _draggedElement,
            _draggedVm,
            _owner,
            _startX,
            _startY,
            _startWidth,
            _isResizing,
            _isGroupDragging,
            GroupMembers,
            _isDragging || _isResizing
        );

        _isDragging = false;
        _isResizing = false;
        _isGroupDragging = false;
        GroupMembers = new List<(EntityViewModel, double, double)>();
        _draggedElement = null;
        _draggedVm = null;
        _owner = null;
        return taken;
    }

    /// <summary>写し取った進行中の操作</summary>
    /// <param name="Element">ドラッグ中の要素</param>
    /// <param name="Vm">ドラッグ中のエンティティ</param>
    /// <param name="Owner">ドラッグ中の要素を表示しているウィンドウの ViewModel</param>
    /// <param name="StartX">開始時点の X 座標</param>
    /// <param name="StartY">開始時点の Y 座標</param>
    /// <param name="StartWidth">開始時点の幅</param>
    /// <param name="WasResizing">リサイズだったか</param>
    /// <param name="WasGroupDragging">グループ移動だったか</param>
    /// <param name="GroupMembers">グループ移動のメンバーと開始時点の座標</param>
    /// <param name="WasActive">移動かリサイズが進行中だったか</param>
    private readonly record struct Interaction(
        FrameworkElement? Element,
        EntityViewModel? Vm,
        MainViewModel? Owner,
        double StartX,
        double StartY,
        double StartWidth,
        bool WasResizing,
        bool WasGroupDragging,
        List<(EntityViewModel Entity, double StartX, double StartY)> GroupMembers,
        bool WasActive
    );

    /// <summary>テスト専用: 移動・リサイズが進行中として残っているか（後続 MouseUp のガード条件そのもの）</summary>
    internal static bool IsInteractionActiveForTests => _isDragging || _isResizing;

    /// <summary>テスト専用: 実マウス入力なしに「進行中のドラッグ」の内部状態を組み立てる</summary>
    /// <param name="target">ドラッグ対象のエンティティ</param>
    /// <param name="startX">ドラッグ開始時の X 座標</param>
    /// <param name="startY">ドラッグ開始時の Y 座標</param>
    /// <param name="startWidth">リサイズ開始時の幅（<paramref name="resizing"/> のときのみ意味を持つ）</param>
    /// <param name="resizing">true なら右端グリップによるリサイズ中として組み立てる</param>
    /// <param name="groupMembers">グループ移動中のメンバーと開始座標（null なら単一移動）</param>
    /// <param name="owner">ドラッグ中の要素を表示しているウィンドウの ViewModel（null なら持たない）</param>
    /// <remarks>
    /// 押下 → 移動 → 解放の実経路はヘッドレスでは再現できないため、キャンセルの検証だけを
    /// 静的状態の組み立て経由で行う（<see cref="MarkWidthChanged"/> と同じ切り出しの流儀）。
    /// <see cref="FrameworkElement"/> を伴わないため、キャプチャ解放は対象外になる。
    /// </remarks>
    internal static void BeginInteractionForTests(
        EntityViewModel target,
        double startX,
        double startY,
        double startWidth = 0,
        bool resizing = false,
        IReadOnlyList<(EntityViewModel Entity, double StartX, double StartY)>? groupMembers = null,
        MainViewModel? owner = null
    )
    {
        _draggedElement = null;
        _draggedVm = target;
        _owner = owner;
        _startMouse = default;
        _startX = startX;
        _startY = startY;
        _startWidth = startWidth;
        _isResizing = resizing;
        _isDragging = !resizing;
        _isGroupDragging = !resizing && groupMembers is not null;
        GroupMembers = groupMembers is null
            ? new List<(EntityViewModel, double, double)>()
            : groupMembers.Select(m => (m.Entity, m.StartX, m.StartY)).ToList();
    }

    /// <summary>リサイズ完了時に、幅が実際に変化していれば変更世代だけを進める（履歴には積まない）</summary>
    /// <param name="manager">対象の <see cref="UndoRedoManager"/>（添付プロパティ未設定なら null）</param>
    /// <param name="oldWidth">リサイズ開始時の幅</param>
    /// <param name="newWidth">リサイズ完了時の幅</param>
    /// <remarks>
    /// 幅は保存対象（<see cref="Documents.EntityLayout.Width"/>）なので、Undo 非対象でもダーティにしないと
    /// 外部変更の自動再読込・新規作成で無警告に失われる。実マウス経路はヘッドレステスト不能なため、
    /// 判定だけをこのメソッドへ切り出して単体検証可能にしている。
    /// </remarks>
    internal static void MarkWidthChanged(
        UndoRedoManager? manager,
        double oldWidth,
        double newWidth
    )
    {
        if (oldWidth == newWidth)
        {
            return;
        }

        manager?.MarkChanged();
    }
}
