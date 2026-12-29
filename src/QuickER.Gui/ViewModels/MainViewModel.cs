using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Queries;
using QuickER.Dialects;
using QuickER.Documents;
using QuickER.Extensibility;
using QuickER.Gui.Abstractions;
using QuickER.Gui.Common;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.SqlServer;
using QuickER.Resources;
using QuickER.Services;
using QuickER.UndoRedo;

namespace QuickER.ViewModels;

/// <summary>
/// アプリケーション全体の状態を統括する中心 ViewModel（ダイアグラム編集責務を担う主 partial）
/// エンティティ・リレーションの編集、選択管理、Undo/Redo 統合、キャンバスサイズ管理を担当する
/// </summary>
/// <remarks>
/// Undo/Redo は 2 系統で履歴を構成する：
/// <list type="bullet">
/// <item>追加・削除・整列などの明示操作は <see cref="UndoRedoManager.Execute"/> にコマンドとして登録する</item>
/// <item>個々のプロパティ変更は <see cref="DiagramChangeTracker"/> が PropertyChanged を監視して自動記録する</item>
/// </list>
/// Undo/Redo の再生やダイアグラム一括置換などプログラム起点の変更は
/// <see cref="DiagramChangeTracker.RunWithoutTracking"/> で追跡を抑止し、履歴の二重登録を防ぐ
/// 入出力（保存・取込・各種生成）の責務は <c>MainViewModel.ImportExport.cs</c> 側の partial に分離する。
/// </remarks>
public partial class MainViewModel : ObservableObject, IDisposable
{
    /// <summary>Undo/Redo 履歴を管理するスタック</summary>
    public UndoRedoManager UndoRedo { get; } = new();

    /// <summary>ツールバーの設定メニュー内、言語切替用の子 ViewModel（表示言語の選択・保存）</summary>
    public LanguageSwitchViewModel LanguageSwitch { get; private set; }

    /// <summary>ツールバーの設定メニュー内、起動時更新チェックのトグル用の子 ViewModel</summary>
    public UpdateSettingsViewModel UpdateSettings { get; private set; }

    /// <summary>フィーチャーモジュールがツールバーへ寄与するボタン群（起動時にホストが設定する）</summary>
    [ObservableProperty]
    private IReadOnlyList<FeatureToolbarItem> _featureToolbarItems = [];

    /// <summary>ツールバーの折返し単位となる、グループ区切り（BeginsGroup）ごとのボタン群</summary>
    /// <remarks>
    /// WrapPanel 上で「DB 系」「AI 系」「コード生成系」のくくりを崩さず折り返すため、
    /// <see cref="FeatureToolbarItems"/> を BeginsGroup=true の直前で分割した形で公開する
    /// （View はグループごとに 1 つの ItemsControl を並べる＝1 グループが 1 つの折返し単位になる）。
    /// </remarks>
    public IReadOnlyList<IReadOnlyList<FeatureToolbarItem>> FeatureToolbarItemGroups
    {
        get;
        private set;
    } = [];

    /// <summary>ボタン群の設定時に、折返し単位のグループ分割を再計算する</summary>
    partial void OnFeatureToolbarItemsChanged(IReadOnlyList<FeatureToolbarItem> value)
    {
        FeatureToolbarItemGroups = SplitToolbarGroups(value);
        OnPropertyChanged(nameof(FeatureToolbarItemGroups));
    }

    /// <summary>ボタン列を BeginsGroup=true の直前で分割し、グループ区切り単位の入れ子リストへ変換する</summary>
    /// <remarks>先頭要素は BeginsGroup に依らず最初のグループを開始する（全体先頭は App が false へ矯正済み）。</remarks>
    internal static IReadOnlyList<IReadOnlyList<FeatureToolbarItem>> SplitToolbarGroups(
        IReadOnlyList<FeatureToolbarItem> items
    )
    {
        var groups = new List<IReadOnlyList<FeatureToolbarItem>>();
        var currentGroup = new List<FeatureToolbarItem>();

        foreach (var item in items)
        {
            if (item.BeginsGroup && currentGroup.Count > 0)
            {
                groups.Add(currentGroup);
                currentGroup = new List<FeatureToolbarItem>();
            }

            currentGroup.Add(item);
        }

        if (currentGroup.Count > 0)
        {
            groups.Add(currentGroup);
        }

        return groups;
    }

    /// <summary>カラム名がユーザー編集・一括の置換・その Undo / Redo で変わったときに、1 回の操作につき 1 回発火する（フィーチャーモジュールの条件式追従などに使用）</summary>
    /// <remarks>
    /// <see cref="NotifyColumnsRenamed"/> から、名前の変わった列があるときにのみ発火する。
    /// Undo / Redo ではカラム名が戻る・進む向きの新旧名で発火する（名前付きクエリの条件式を列名と一緒に戻すため）。
    /// 図の丸ごとの置き換えでは発火しない（列の ViewModel ごと作り直す）。
    /// </remarks>
    public event EventHandler<ColumnRenamedEventArgs>? ColumnRenamed;

    /// <summary>対象 DBMS が切り替わったときに発火する（フィーチャーモジュールのツールバー活性・ツールチップ再評価などに使用）</summary>
    public event EventHandler? TargetDbmsChanged;

    /// <summary>選択中エンティティを内部バッファへコピーするコマンド</summary>
    /// <remarks>ペースト側の実行可否が非バインド対象の内部バッファに依存するため、生成属性を使わず手動で構築する。</remarks>
    public IRelayCommand CopySelectedEntityCommand { get; }

    /// <summary>内部バッファのエンティティを複製して追加するコマンド</summary>
    public IRelayCommand PasteCopiedEntityCommand { get; }

    /// <summary>ダイアグラム上の全エンティティ</summary>
    public ObservableCollection<EntityViewModel> Entities { get; } = new();

    /// <summary>ダイアグラム上の全リレーション</summary>
    public ObservableCollection<RelationshipViewModel> Relationships { get; } = new();

    /// <summary>現在の図に付随する名前付きクエリ定義（意味モデル。キャンバスには表示しない）</summary>
    /// <remarks>
    /// エンティティ・列を Guid 参照する生モデルのまま保持する（座標などの視覚情報を持たないため
    /// ViewModel 化・ObservableCollection 化は不要）。保存文書（<see cref="ToDocument"/>）へ含め、
    /// ファイル由来の図に置き換えるときだけ復元する。ファイル由来でない置換（新規・取込・DB 取込・
    /// AI 生成）では古い図の Guid 参照が新しい図と噛み合わないため空にする（<see cref="ReplaceDiagram"/>）。
    /// エンティティ削除時の孤児クエリは v1 では削除しない（生成時に警告が出る設計のため、そこで気づける）。
    /// </remarks>
    public List<QueryDefinition> Queries { get; private set; } = new();

    /// <summary>図のスキーマの名前（<see cref="ErDiagram.TableSchema"/>。指定が無ければ <c>null</c>）</summary>
    /// <remarks>
    /// 図の値なので、ファイルを開く・再読込・復元と機能モジュールの置き換えで入れ替わり、新規の図で消える。DBML・Mermaid の取込と対象 DBMS の
    /// 切り替えでは残る。落とすと、欄に値のある図を開いて保存しただけで、別のスキーマの表を指す図になる。
    /// </remarks>
    public string? TableSchema
    {
        get => _tableSchema;
        private set => SetProperty(ref _tableSchema, value);
    }

    /// <summary><see cref="TableSchema"/> の値</summary>
    private string? _tableSchema;

    /// <summary>主選択エンティティ（未選択時は null）</summary>
    /// <remarks>
    /// 選択の正はエンティティごとの <see cref="EntityViewModel.IsSelected"/> フラグであり、
    /// <see cref="SelectedEntity"/> はそのうち「最後に操作した 1 個」＝主選択を表す。
    /// プロパティパネル・コピー・複製・関連ハイライトなど「単一対象を前提とする機能」はこの主選択に作用する。
    /// 複数選択の集合は派生ヘルパ <see cref="SelectedEntities"/> で取得する。
    /// </remarks>
    [ObservableProperty]
    private EntityViewModel? _selectedEntity;

    /// <summary>選択中のリレーション（未選択時は null）</summary>
    [ObservableProperty]
    private RelationshipViewModel? _selectedRelationship;

    /// <summary>リレーション作成モードで 1 つ目にクリックされ、接続相手を待っているエンティティ</summary>
    [ObservableProperty]
    private EntityViewModel? _pendingRelationshipSource;

    /// <summary>リレーション作成モードで追加するリレーションの種別</summary>
    [ObservableProperty]
    private RelationshipType _pendingRelationshipType;

    /// <summary>リレーション作成モード中かどうかを示す</summary>
    [ObservableProperty]
    private bool _isRelationshipMode;

    /// <summary>プロパティパネルで選択中のカラム（DataGrid の SelectedItem）</summary>
    [ObservableProperty]
    private ColumnViewModel? _selectedColumn;

    /// <summary>カラムコピーの内部バッファ（クリップボードは使用しない）</summary>
    private Column? _copiedColumn;

    /// <summary>エンティティコピーの内部バッファ（クリップボードは使用しない）</summary>
    private Entity? _copiedEntity;
    private EntityLayout? _copiedEntityLayout;

    /// <summary>同一コピー元からのペースト回数（貼り付け位置を段階的にずらすために使用）</summary>
    private int _copiedEntityPasteCount;

    /// <summary>ER 図上のカラム行に「説明」を表示するかどうか（ツールバーから切替）</summary>
    [ObservableProperty]
    private bool _showColumnDescriptionsInDiagram;

    /// <summary>プロパティパネルの UNIQUE 制約カードを開いているかどうか</summary>
    /// <remarks>
    /// 既定はエンティティ選択のたびに「制約が定義されていれば開く・なければ畳む」で決まり
    /// （<see cref="OnSelectedEntityChanged"/>）、ヘッダーのトグルで手動開閉できる。
    /// 制約の追加操作（<see cref="AddUniqueConstraintCommand"/>）でも開く。
    /// </remarks>
    [ObservableProperty]
    private bool _isUniqueConstraintCardExpanded;

    /// <summary>プロパティパネルの「データベースにだけある設定」カードの本体を展開しているか</summary>
    /// <remarks>既定は開く。選ぶテーブルが変わっても、手動で畳んだ状態を保つ（設定には保存しない）。</remarks>
    [ObservableProperty]
    private bool _isDatabaseObjectCardExpanded = true;

    /// <summary>左のツールボックスを表示するかどうか（ツールバー・F9 から切替。既定は表示）</summary>
    /// <remarks>状態は GUI 設定へ永続化し、次回起動時に復元する。</remarks>
    [ObservableProperty]
    private bool _isToolboxVisible = true;

    /// <summary>右のプロパティパネルを表示するかどうか（ツールバー・F10 から切替。既定は表示）</summary>
    /// <remarks>
    /// 非表示中にエンティティを選択しても自動では出さない（図を広く見るために畳んでいるため）。
    /// 状態は GUI 設定へ永続化し、次回起動時に復元する。
    /// </remarks>
    [ObservableProperty]
    private bool _isPropertyPanelVisible = true;

    /// <summary>右のプロパティパネルの幅の下限</summary>
    public const double MinPropertyPanelWidth = 300;

    /// <summary>右のプロパティパネルの幅のバッキングフィールド（setter で下限に収める）</summary>
    private double _propertyPanelWidth = PanelVisibilitySettings.DefaultPropertyPanelWidth;

    /// <summary>右のプロパティパネルの幅（<see cref="MinPropertyPanelWidth"/> 以上）</summary>
    /// <remarks>
    /// 状態は GUI 設定へ永続化し、次回起動時に復元する。上限は無い。窓に収まらない幅でも境界は窓の中に残るので、
    /// 利用者がドラッグで戻せる。
    /// </remarks>
    public double PropertyPanelWidth
    {
        get => _propertyPanelWidth;
        set =>
            SetProperty(
                ref _propertyPanelWidth,
                double.IsFinite(value)
                    ? Math.Max(value, MinPropertyPanelWidth)
                    : PanelVisibilitySettings.DefaultPropertyPanelWidth
            );
    }

    /// <summary>全画面表示（ウィンドウの枠を隠して画面いっぱいに広げる）かどうか（ツールバー・F11 から切替）</summary>
    /// <remarks>
    /// 隠すのはウィンドウの枠だけで、ツールバーとステータスバーは残す。パネルの表示切替（F9 / F10）と
    /// 重ねれば「キャンバスだけ」も作れるため、この 1 つで全部を隠す必要はない。ツールバーが残ることは
    /// 「表示」グループのトグルから解除できるという意味でもある（枠が消えて閉じるボタンが無くなるため）。
    /// パネルの表示状態と違い**永続化しない**＝枠の無い状態で起動すると原因が分からず戸惑うため。
    /// </remarks>
    [ObservableProperty]
    private bool _isFullScreen;

    /// <summary><see cref="ShowNullabilityInDiagram"/> のバッキングフィールド（既定は表示）</summary>
    private bool _showNullabilityInDiagram = true;

    /// <summary><see cref="IsCompactViewInDiagram"/> のバッキングフィールド（既定は簡易表示なし）</summary>
    private bool _isCompactViewInDiagram;

    /// <summary>エンティティ最右端・最下端の外側に確保する余白（エンティティを外側へ広げるためのドラッグ用スペース、論理px）</summary>
    private const double CanvasContentMargin = 100;

    /// <summary>キャンバスの動的幅（ビューポート論理幅と「エンティティ最右端 + 余白」の大きい方）</summary>
    /// <remarks>図がビューポートに収まる間はビューポートと同寸に保ち、不要な横スクロールバーを出さない。</remarks>
    public double CanvasWidth =>
        Math.Max(
            CanvasMinimumSize.Width,
            Entities.Count == 0 ? 0 : Entities.Max(e => e.X + e.Width) + CanvasContentMargin
        );

    /// <summary>キャンバスの動的高さ（ビューポート論理高さと「エンティティ最下端 + 余白」の大きい方）</summary>
    /// <remarks>図がビューポートに収まる間はビューポートと同寸に保ち、不要な縦スクロールバーを出さない。</remarks>
    public double CanvasHeight =>
        Math.Max(
            CanvasMinimumSize.Height,
            Entities.Count == 0 ? 0 : Entities.Max(e => e.Y + e.DisplayHeight) + CanvasContentMargin
        );

    /// <summary>型 ComboBox に表示する、現在方言のデータ型一覧</summary>
    public IReadOnlyList<string> AvailableDataTypes => CurrentProvider.TypeCatalog.DataTypes;

    /// <summary>エンティティ見出しの背景色プリセット一覧</summary>
    public IReadOnlyList<EntityTitleColorOption> EntityTitleColorOptions =>
        EntityTitleColorPalette.Options;

    /// <summary>確認・通知ダイアログの表示先（テストではスタブに差し替える）</summary>
    private readonly IDialogService _dialogs;

    /// <summary>アプリ固有モーダルダイアログ（印刷オプション）の表示先</summary>
    private readonly IAppDialogService _appDialogs;

    /// <summary>ファイル選択ダイアログの表示先</summary>
    private readonly IFileDialogService _files;

    /// <summary>登録済み DB プロバイダのレジストリ（現在方言の解決に用いる）</summary>
    private readonly DatabaseProviderRegistry _providers;

    /// <summary>プロパティ変更を監視して Undo/Redo 履歴へ自動登録する追跡器</summary>
    private readonly DiagramChangeTracker _changeTracker;

    /// <summary>テスト専用: 変更追跡器（一括置換で旧要素の追跡が終了することを観測するため）</summary>
    internal DiagramChangeTracker ChangeTrackerForTests => _changeTracker;

    /// <summary>図の一括更新（<see cref="RunBulkDiagramUpdate"/>）の入れ子の深さ（0＝一括更新中でない）</summary>
    private int _bulkDiagramUpdateDepth;

    /// <summary>位置・大きさの後回しの範囲（<see cref="RunDeferringLayoutRefresh"/>）の入れ子の深さ</summary>
    private int _layoutRefreshDeferDepth;

    /// <summary>後回しの範囲の中で、位置・大きさが変わったか（範囲の終わりに 1 回だけ作り直す）</summary>
    private bool _layoutRefreshPending;

    /// <summary>テスト専用: リレーション構成に基づく列ルール（<see cref="ApplyRelationshipColumnRules"/>）を適用した回数</summary>
    internal int RelationshipRuleApplicationCountForTests { get; private set; }

    /// <summary>テスト専用: ミニマップの射影と描画データを作り直した回数</summary>
    internal int MiniMapRecalculationCountForTests { get; private set; }

    /// <summary>テスト専用: キャンバスサイズの変更通知（<see cref="RefreshCanvasSize"/>）を出した回数</summary>
    internal int CanvasSizeRefreshCountForTests { get; private set; }

    /// <summary>現在の図のターゲット DBMS（プロバイダ識別名。バッキングフィールド）</summary>
    private IDatabaseProvider _currentProvider;

    /// <summary>未知の TargetDbms を SQL Server へフォールバックした旨を既に警告したか（多重表示防止）</summary>
    private bool _fallbackWarningShown;

    /// <summary>現在の図のターゲット DBMS プロバイダ</summary>
    public IDatabaseProvider CurrentProvider => _currentProvider;

    /// <summary>図の対象 DBMS の識別子の長さの上限</summary>
    internal IdentifierLengthLimit CurrentIdentifierLimit() =>
        IdentifierLengthLimits.ForDbms(_currentProvider.Name);

    /// <summary>
    /// 一意制約の名前（図全体で決めたもの・<see cref="ConstraintNames.ResolveUniqueConstraintNames"/>）。
    /// 図が変わるたびに捨て（<see cref="OnUniqueConstraintNamesMayHaveChanged"/>）、読まれたときに作り直す
    /// </summary>
    private Dictionary<UniqueConstraintViewModel, string>? _uniqueConstraintNames;

    /// <summary>一意制約の DDL 上の名前（名前の無い制約の合成名がほかの制約とぶつかれば番号つき）</summary>
    /// <returns>図全体で名前を決めた制約ならその名前。構成列を解決できない制約は <c>null</c></returns>
    internal string? ResolveUniqueConstraintName(UniqueConstraintViewModel constraint)
    {
        _uniqueConstraintNames ??= BuildUniqueConstraintNames();
        return _uniqueConstraintNames.TryGetValue(constraint, out var name) ? name : null;
    }

    /// <summary>図全体の一意制約の名前を、一意制約の ViewModel ごとに求める</summary>
    private Dictionary<UniqueConstraintViewModel, string> BuildUniqueConstraintNames()
    {
        // ToModel は一意制約を ViewModel の並びのまま写すので、並びで ViewModel と組む
        var pairs = Entities
            .Select(entity => (ViewModel: entity, Model: entity.ToModel()))
            .ToList();
        var names = ConstraintNames.ResolveUniqueConstraintNames(
            pairs.Select(pair => pair.Model),
            Relationships.Select(relationship => relationship.ToModel()),
            CurrentIdentifierLimit()
        );
        var result = new Dictionary<UniqueConstraintViewModel, string>();

        foreach (var (viewModel, model) in pairs)
        {
            for (var index = 0; index < viewModel.UniqueConstraints.Count; index++)
            {
                if (names.TryGetValue(model.UniqueConstraints[index], out var name))
                {
                    result[viewModel.UniqueConstraints[index]] = name;
                }
            }
        }

        return result;
    }

    /// <summary>
    /// 図が変わったとき（<see cref="DiagramRevision"/> が進んだとき・対象 DBMS が変わったとき）に、一意制約の名前を
    /// 捨てて表示し直す（ほかの表の制約名・外部キー名が変わると、名前の無い制約の名前の番号が変わり得る）
    /// </summary>
    private void OnUniqueConstraintNamesMayHaveChanged()
    {
        _uniqueConstraintNames = null;

        foreach (var entity in Entities)
        {
            entity.NotifyUniqueConstraintNamesChanged();
        }
    }

    /// <summary>登録済み DB プロバイダのレジストリ（モック生成の型解決など、方言別マッパ解決に用いる）</summary>
    public DatabaseProviderRegistry Providers => _providers;

    /// <summary>DBMS 切替 ComboBox の選択肢（登録済み全プロバイダ）</summary>
    public IReadOnlyList<IDatabaseProvider> AvailableProviders => _providers.All.ToList();

    /// <summary>
    /// 続行確認の応答待ちで ComboBox が暫定表示している選択項目（待ちがなければ null）
    /// </summary>
    /// <remarks>
    /// ComboBox の選択操作は、セッターが値を捨てても内部の選択状態（SelectedIndex・表示項目）だけは
    /// 切替先へ進んでしまう。値を捨てると SelectedItem が旧値のまま＝内部状態と食い違い、
    /// 後からいくら再通知しても「変化なし」と見なされて表示が戻らない。
    /// そこで選択をいったん暫定値として受け入れて SelectedItem を切替先へ実際に動かし、
    /// キャンセル時は暫定値を捨てて通知する＝バインディングが「切替先→現在方言」の実変更として
    /// 転送するため、ComboBox の内部状態ごと巻き戻る。
    /// </remarks>
    private IDatabaseProvider? _pendingProvider;

    /// <summary>DBMS 切替 ComboBox の選択項目。設定時に方言切替を実行する</summary>
    /// <remarks>
    /// 切替処理はセッター内で直接行わず、選択操作の完了後（Dispatcher 経由の <c>_uiPost</c>）に行う。
    /// セッターは ComboBox のバインディングがソース更新している最中＝選択変更処理の内側で呼ばれるため、
    /// そこでモーダル確認を開くと、確認中に回るネストしたメッセージループが選択変更処理と交錯する。
    /// 暫定値の扱いは <see cref="_pendingProvider"/> を参照。
    /// </remarks>
    public IDatabaseProvider SelectedProvider
    {
        get => _pendingProvider ?? _currentProvider;
        set
        {
            if (value is null || ReferenceEquals(value, SelectedProvider))
            {
                return;
            }

            // 選択を暫定的に受け入れる（ComboBox の内部状態と SelectedItem を一致させておく）
            _pendingProvider = value;
            OnPropertyChanged();
            _uiPost(() => ChangeTargetDbms(value));
        }
    }

    /// <summary>暫定表示している選択項目を捨て、ComboBox の表示を現在方言へ戻す</summary>
    private void ClearPendingProvider()
    {
        if (_pendingProvider is null)
        {
            return;
        }

        _pendingProvider = null;
        OnPropertyChanged(nameof(SelectedProvider));
    }

    /// <summary>SQL Server のみを登録した既定のプロバイダレジストリを生成する（テスト・既定合成点用）</summary>
    private static DatabaseProviderRegistry CreateDefaultRegistry() =>
        new(new IDatabaseProvider[] { new SqlServerProvider() });

    /// <summary>
    /// 全ダイアログ依存とプロバイダレジストリを注入するコンストラクター（DI 合成点・単体テスト用）
    /// </summary>
    /// <remarks>
    /// 全パラメーターが省略可能な単一コンストラクターへ集約している。
    /// 省略された引数は既定実装で解決する（テスト・既定合成点用）。
    /// </remarks>
    public MainViewModel(
        IDialogService? dialogService = null,
        IAppDialogService? appDialogs = null,
        IFileDialogService? files = null,
        DatabaseProviderRegistry? providers = null
    )
    {
        var resolvedFiles = files ?? new WpfFileDialogService();
        var resolvedProviders = providers ?? CreateDefaultRegistry();

        _dialogs = dialogService ?? new MessageBoxDialogService();
        _appDialogs = appDialogs ?? new WpfAppDialogService();
        _files = resolvedFiles;
        _providers = resolvedProviders;
        _currentProvider = ResolveProvider("sqlserver", warnOnFallback: false);
        _changeTracker = new DiagramChangeTracker(
            UndoRedo,
            Entities,
            Relationships,
            ApplyRelationshipColumnRules,
            OnColumnRenamed
        );
        _changeTracker.NameEdited += OnNameEdited;
        // 設定メニューの小さな VM は、図の設定と同じ保存先を使う（テストで差し替えたときも同じ先を見る）
        LanguageSwitch = new LanguageSwitchViewModel(_dialogs, _guiSettingsStore);
        UpdateSettings = new UpdateSettingsViewModel(_dialogs, _guiSettingsStore);
        CopySelectedEntityCommand = new RelayCommand(CopySelectedEntity, CanCopySelectedEntity);
        PasteCopiedEntityCommand = new RelayCommand(PasteCopiedEntity, CanPasteCopiedEntity);
        Entities.CollectionChanged += OnEntitiesCollectionChanged;
        Relationships.CollectionChanged += OnRelationshipsCollectionChanged;

        // Undo 世代の変化（＝編集の発生）を購読し、ダーティ判定とウィンドウタイトルの * 表示へ反映する
        UndoRedo.PropertyChanged += OnUndoRedoStateChanged;

        // 外部変更監視サービスの購読・期待ハッシュ供給を結線する（監視の開始は現在パス設定に追従する）
        InitializeFileWatcher();
    }

    /// <summary>前回の自動保存ファイルを復元する。アプリ起動時に 1 回だけ呼び出すこと</summary>
    public void Initialize()
    {
        RestoreLastDiagram();

        // 復元後、現ファイルが最終既知ハッシュと乖離していれば外部変更として同じ規則で反映する
        CheckExternalChangeOnStartup();
    }

    /// <summary>キャンバスサイズを再計算して変更通知を発行する。エンティティの移動・サイズ変更後に呼び出す</summary>
    /// <remarks>
    /// 図の一括更新（<see cref="RunBulkDiagramUpdate"/>）と位置・大きさの後回しの範囲（<see cref="RunDeferringLayoutRefresh"/>）の
    /// 中では通知せず、最外側の終わりに 1 回だけ通知する。
    /// </remarks>
    public void RefreshCanvasSize()
    {
        if (_bulkDiagramUpdateDepth > 0)
        {
            return;
        }

        if (_layoutRefreshDeferDepth > 0)
        {
            _layoutRefreshPending = true;

            return;
        }

        RefreshCanvasSizeCore();
    }

    /// <summary>キャンバスサイズの変更を通知する（止める判定を通らない本体）</summary>
    private void RefreshCanvasSizeCore()
    {
        CanvasSizeRefreshCountForTests++;
        OnPropertyChanged(nameof(CanvasWidth));
        OnPropertyChanged(nameof(CanvasHeight));
    }

    /// <summary>ダイアグラム全体を指定モデルの内容で置き換える</summary>
    /// <param name="clearUndoHistory"><c>true</c> の場合は置換後に Undo/Redo 履歴を破棄する</param>
    /// <param name="queries">
    /// ファイル由来の図に付随する名前付きクエリ定義。<c>null</c>（既定）はファイル由来でない置換
    /// （新規・取込・DB 取込・AI 生成）を意味し、古い図の Guid 参照を持ち越さないようクエリを空にする
    /// </param>
    /// <param name="databaseObjects">新しい図のテーブルの Id → データベースにだけある物の一覧（<c>null</c> なら、どのテーブルも持たない）</param>
    /// <remarks>
    /// 既存のエンティティ・リレーションは <see cref="ClearDiagramCollections"/> で購読解除・追跡終了を
    /// 伴って破棄し、イベントリークと幽霊 Undo コマンドを防ぐ。
    /// </remarks>
    private void ReplaceDiagram(
        IEnumerable<Entity> entities,
        IEnumerable<Relationship> relationships,
        bool clearUndoHistory,
        IReadOnlyDictionary<Guid, EntityLayout>? layout = null,
        IReadOnlyList<QueryDefinition>? queries = null,
        IReadOnlyDictionary<Guid, TableDatabaseObjects>? databaseObjects = null
    )
    {
        // 図が丸ごと入れ替わる（履歴を消さない置き換えでも、確認の前後の比較が気付けるようにする）
        _diagramRevision++;

        // 置き換えは利用者の編集ではないので、使えなくなった Include と名前のぶつかりを知らせない（終わりに控え直す）
        _usableIncludes = null;
        _relationshipNames = null;

        // 前の図の行を先に空にする（要素を外すたびに一覧から 1 行ずつ探さない）。作り直しは終わりの 1 回だけ
        _isReplacingDiagramForList = true;
        TableListItems.Clear();
        RelationshipListItems.Clear();

        try
        {
            ReplaceDiagramCore(
                entities,
                relationships,
                clearUndoHistory,
                layout,
                queries,
                databaseObjects
            );
        }
        finally
        {
            // 置き換えが途中で失敗しても残った図で控え直す（null のまま残すと、以後の編集で起きたことを知らせない）
            RecaptureUsableIncludes();
            RecaptureRelationshipNames();
            _isReplacingDiagramForList = false;
            RequestDiagramListRefresh();
        }

        // 図全体が置き換わったので fit-to-window を要求する（開く・取込・DB取込・復元の共通点）。
        // 図が現れた経路は読める大きさ（等倍）を優先する＝縮小しない
        RequestFitToWindow();
    }

    /// <summary><see cref="ReplaceDiagram"/> の本体（クエリと要素の差し替え・選択と作成モードの解除・履歴の破棄・一意制約の名前の決め直し）</summary>
    private void ReplaceDiagramCore(
        IEnumerable<Entity> entities,
        IEnumerable<Relationship> relationships,
        bool clearUndoHistory,
        IReadOnlyDictionary<Guid, EntityLayout>? layout,
        IReadOnlyList<QueryDefinition>? queries,
        IReadOnlyDictionary<Guid, TableDatabaseObjects>? databaseObjects
    )
    {
        // ファイル由来のときだけクエリを復元し、それ以外の置換ではクエリを空にする
        // （旧図のクエリが新図に残ると列・エンティティの Guid 参照が壊れるため）
        Queries = queries?.ToList() ?? new List<QueryDefinition>();

        _changeTracker.RunWithoutTracking(() =>
        {
            // 要素を 1 つ足すたびの列ルール・ハイライト・ミニマップの再計算を止め、最後に 1 回だけ流す
            RunBulkDiagramUpdate(() =>
            {
                // Clear() は Reset 通知で OldItems を持たず CollectionChanged 側の自動解除が効かないため、
                // エンティティ・リレーションとも明示的に購読解除・追跡終了を行う専用経路を通す
                ClearDiagramCollections();

                foreach (var entity in entities)
                {
                    var entityLayout =
                        layout is not null && layout.TryGetValue(entity.Id, out var found)
                            ? found
                            : new EntityLayout();
                    Entities.Add(
                        new EntityViewModel(entity, entityLayout)
                        {
                            DatabaseObjects = databaseObjects?.GetValueOrDefault(entity.Id),
                        }
                    );
                }

                foreach (var relationship in relationships)
                {
                    var src = Entities.FirstOrDefault(e => e.Id == relationship.SourceEntityId);
                    var tgt = Entities.FirstOrDefault(e => e.Id == relationship.TargetEntityId);

                    // 両端のエンティティを解決できないリレーションは不正データとして読み飛ばす
                    if (src is null || tgt is null)
                    {
                        continue;
                    }

                    Relationships.Add(new RelationshipViewModel(relationship, src, tgt));
                }
            });

            SelectedEntity = null;
            SelectedRelationship = null;
            SelectedColumn = null;

            // 作成モードは前の図の操作の続きなので、始点を選ぶ前でも解く（始点があれば、図から外れた時点で先に解けている）
            CancelRelationshipMode();
        });

        if (clearUndoHistory)
        {
            ClearUndoRedoHistory();
        }

        // 図の世代は冒頭で進めた。置き換え終わった図で一意制約の名前を決め直す
        OnUniqueConstraintNamesMayHaveChanged();
    }

    /// <summary>Undo/Redo 履歴を破棄し、ツールバーの有効状態を更新する</summary>
    private void ClearUndoRedoHistory()
    {
        UndoRedo.Clear();
        OnPropertyChanged(nameof(UndoRedo));
    }

    /// <summary>
    /// カラム名がユーザー編集・その Undo / Redo で変わったとき、その列を保持するエンティティを解決して
    /// <see cref="ColumnRenamed"/> を発火し、フィーチャーモジュールへ通知する
    /// （<see cref="DiagramChangeTracker"/> から通知される）
    /// </summary>
    /// <remarks>
    /// 通知するのはエンティティ単位（<see cref="ColumnRename.EntityId"/>）で、名前付きクエリの
    /// 条件式（ミニ DSL）の追従書き換えはコード生成フィーチャーモジュール側（QueryConditionRenameFollower）が担う。
    /// この VM は列参照の書き換えロジックを持たない。
    /// </remarks>
    private void OnColumnRenamed(ColumnViewModel column, string oldName, string newName)
    {
        // 列を保持するエンティティを特定する（他エンティティに同名列があっても巻き込まないための単位）
        var owner = Entities.FirstOrDefault(entity => entity.Columns.Contains(column));

        if (owner is null)
        {
            return;
        }

        NotifyColumnsRenamed([new ElementRename(owner, column, oldName, newName)]);
    }

    /// <summary>1 回の操作で変わったカラム名を、フィーチャーモジュールへまとめて通知する（テーブル名の変更は含めない）</summary>
    /// <param name="renames">改名（条件へ当てる順）</param>
    private void NotifyColumnsRenamed(IReadOnlyList<ElementRename> renames)
    {
        var columns = renames
            .Where(rename => rename.Column is not null)
            .Select(rename => new ColumnRename(rename.Entity.Id, rename.OldName, rename.NewName))
            .ToList();

        if (columns.Count > 0)
        {
            ColumnRenamed?.Invoke(this, new ColumnRenamedEventArgs(columns));
        }
    }

    /// <summary>名前付きクエリ定義を丸ごと差し替え、未保存変更として記録したうえで自動保存へ反映する</summary>
    /// <param name="queries">差し替える名前付きクエリ定義の一覧</param>
    /// <remarks>
    /// クエリは保存文書の一部（<see cref="ToDiagramModel"/> が含める）なので、Undo 履歴に積まなくても
    /// ダーティにはしなければならない（さもないと外部変更の自動再読込・新規作成で無警告に失われる）。
    /// 呼び出し元は「実際に変わったときだけ呼ぶ」契約（ダイアログの確定・クエリツールの成功・
    /// 条件式の追従書き換え発生時）なので、内容比較はせず呼ばれるたびに世代を進める。
    /// <see cref="ToDiagramModel"/> が返すクエリ一覧は要素を共有する浅いコピーで、呼び出し元は
    /// 定義そのものを直接書き換えてから渡してくるため、そもそも新旧の内容比較は成立しない。
    /// </remarks>
    public void ReplaceQueries(IReadOnlyList<QueryDefinition> queries)
    {
        Queries = queries.ToList();

        // Undo 非対象の変更なので、変更世代だけを進めてダーティ扱いにする
        UndoRedo.MarkChanged();
        AutoSave();
    }

    /// <summary>図を変えずに、データベースにだけある物の一覧だけを差し替える（<see cref="IErDiagramHost.UpdateDatabaseObjects"/> の実体）</summary>
    /// <param name="databaseObjects">テーブルの Id → 一覧（無いテーブルの分は消す）</param>
    /// <remarks>
    /// 変更の世代を進めずに未保存にする。世代を進めると、履歴に無い変更で <see cref="DiagramRevision"/> も進み、一意制約の名前・
    /// 使えなくなった Include・左の一覧まで、図は変わっていないのに計算し直す。
    /// </remarks>
    public void UpdateDatabaseObjects(
        IReadOnlyDictionary<Guid, TableDatabaseObjects> databaseObjects
    )
    {
        var changed = false;

        foreach (var entity in Entities)
        {
            var read = databaseObjects.GetValueOrDefault(entity.Id);
            changed |= !TableDatabaseObjects.HasSameContent(entity.DatabaseObjects, read);
            entity.DatabaseObjects = read;
        }

        if (changed)
        {
            MarkDirtyOutsideHistory();
            AutoSave();
        }
    }

    /// <summary>全エンティティの現在位置を履歴登録用にスナップショットする</summary>
    /// <returns>エンティティ ID をキーとする座標のディクショナリ</returns>
    private Dictionary<Guid, (double X, double Y)> CaptureEntityLayoutSnapshot()
    {
        return Entities.ToDictionary(entity => entity.Id, entity => (entity.X, entity.Y));
    }

    /// <summary>整列操作を適用し、移動前後の位置差分を Undo/Redo 履歴として登録する</summary>
    /// <param name="layoutAction">エンティティ位置を変更する整列処理</param>
    /// <param name="description">履歴に表示する操作名</param>
    private void ApplyLayoutWithUndo(Action layoutAction, string description)
    {
        var before = CaptureEntityLayoutSnapshot();

        // 整列による位置変更が個別のプロパティ変更履歴として二重登録されないよう追跡を抑止する。
        // 位置の 1 件ごとの再計算（ミニマップ・キャンバス）は一括更新で終わりの 1 回へまとめる
        _changeTracker.RunWithoutTracking(() => RunBulkDiagramUpdate(layoutAction));

        var after = CaptureEntityLayoutSnapshot();

        // 位置が 1 つも変わらなかった場合は空の履歴を積まない
        if (
            before.Count == after.Count
            && before.All(pair => after.TryGetValue(pair.Key, out var value) && value == pair.Value)
        )
        {
            return;
        }

        UndoRedo.Push(
            new ArrangeEntitiesCommand(Entities, before, after, RefreshCanvasSize, description)
        );
    }

    /// <summary>履歴対象外でダイアグラムを置換し、幅自動調整と必要に応じた自動レイアウトをまとめて適用する</summary>
    /// <param name="autoLayout">
    /// <c>true</c> の場合は格子整列（<see cref="AutoLayoutService.LayoutGrid(IList{EntityViewModel},
    /// IList{RelationshipViewModel}, int)"/>）を適用する。
    /// 新規作成の全経路（取込・DB 取込・コード取込・AI 生成・配置なし文書の読込）で
    /// <see cref="AutoArrangeNewDiagram"/> と同じ整列にする
    /// </param>
    /// <param name="queries">復元する名前付きクエリ定義（省略時は空。配置なし JSON の受け入れで引き継ぐ）</param>
    /// <param name="databaseObjects">データベースにだけある物の一覧（省略時は、どのテーブルも持たない）</param>
    private void ReplaceDiagramWithoutHistory(
        IEnumerable<Entity> entities,
        IEnumerable<Relationship> relationships,
        bool autoLayout,
        IReadOnlyList<QueryDefinition>? queries = null,
        IReadOnlyDictionary<Guid, TableDatabaseObjects>? databaseObjects = null
    )
    {
        ReplaceDiagram(
            entities,
            relationships,
            clearUndoHistory: true,
            queries: queries,
            databaseObjects: databaseObjects
        );

        _changeTracker.RunWithoutTracking(() =>
        {
            AutoFitEntityWidths(Entities);

            if (autoLayout)
            {
                AutoLayoutService.LayoutGrid(Entities, Relationships);
            }

            RefreshCanvasSize();
        });

        ClearUndoRedoHistory();
    }

    /// <summary>図を丸ごと差し替える（DB 取込などフィーチャーモジュールからの置換入口）</summary>
    /// <remarks>
    /// <para>方言採用の後、マージ取込（Guid 引継）に対応したレイアウト・クエリ透過ロジックで置換する。</para>
    /// <list type="bullet">
    /// <item>新図と現在図に同一 Id のエンティティが 1 件以上あれば（＝マージ取込）: 一致分の現在レイアウト
    /// （位置・色・幅）を引き継ぎ自動整列しない。新規エンティティは幅を自動調整したうえで、一致分を固定群として
    /// 空き領域へ追記配置する（<see cref="AutoLayoutService.LayoutAppend"/>＝一致分は不動・新規のみ配置）。
    /// クエリ（<see cref="ErDiagram.Queries"/>）はそのまま引き継ぐ</item>
    /// <item>一致が 1 件も無ければ（＝AI 生成・全新規取込）: 全体を自動整列する。クエリは空でも
    /// 与えられていれば引き継ぐ（新規 Guid のみの経路では通常空）</item>
    /// </list>
    /// いずれも画面フィット要求までを含む。マージ照合（Id 書換え）自体は呼び出し側（DB 取込・Excel 取込）の責務。
    /// </remarks>
    /// <param name="diagram">差し替える図の意味モデル</param>
    /// <param name="databaseObjects">
    /// データベースにだけある物の一覧（<c>null</c> は DB から読んでいないか読めなかったで、今の一覧を Id の残るテーブルの分だけ引き継ぐ）
    /// </param>
    public void ReplaceDiagramFromModule(
        ErDiagram diagram,
        IReadOnlyDictionary<Guid, TableDatabaseObjects>? databaseObjects = null
    )
    {
        databaseObjects ??= CurrentDatabaseObjects();
        SetCurrentProviderFromDbms(diagram.TargetDbms);
        TableSchema = diagram.TableSchema;

        // 新図のエンティティ Id と現在図の Id の積集合＝マージで現在図へ寄った一致エンティティ
        var currentIds = Entities.Select(entity => entity.Id).ToHashSet();
        var matchedIds = diagram
            .Entities.Select(entity => entity.Id)
            .Where(currentIds.Contains)
            .ToHashSet();

        // 一致が 1 件も無ければ全体自動整列（AI 生成・全新規取込）
        if (matchedIds.Count == 0)
        {
            ReplaceDiagramWithoutHistory(
                diagram.Entities,
                diagram.Relationships,
                autoLayout: true,
                diagram.Queries,
                databaseObjects
            );
            return;
        }

        // 一致エンティティの現在レイアウト（位置・幅・色）を採取して引き継ぐ（＝自動整列しない）
        var layout = Entities
            .Where(entity => matchedIds.Contains(entity.Id))
            .ToDictionary(entity => entity.Id, entity => entity.ToLayout());

        ReplaceDiagram(
            diagram.Entities,
            diagram.Relationships,
            clearUndoHistory: true,
            layout,
            diagram.Queries,
            databaseObjects
        );

        // 新規エンティティ（レイアウト未継承）のみ幅を自動調整し、一致分を固定群として空き領域へ追記配置する
        // （一致分の保存幅・位置は尊重し不動。新規は原点に積まず既存の隣接領域へ格子配置する）
        _changeTracker.RunWithoutTracking(() =>
        {
            var newEntities = Entities.Where(entity => !matchedIds.Contains(entity.Id)).ToList();
            AutoFitEntityWidths(newEntities);

            if (newEntities.Count > 0)
            {
                var placed = Entities.Where(entity => matchedIds.Contains(entity.Id)).ToList();
                AutoLayoutService.LayoutAppend(placed, newEntities, Relationships);
            }

            RefreshCanvasSize();
        });
    }

    /// <summary>「説明」表示の切替を全エンティティへ伝播し、キャンバスサイズを更新する</summary>
    partial void OnShowColumnDescriptionsInDiagramChanged(bool value)
    {
        foreach (var entity in Entities)
        {
            entity.ShowDescriptionsInDiagram = value;
        }

        RefreshCanvasSize();
    }

    /// <summary>左のツールボックスを畳むときは、リレーション作成モードも中断する</summary>
    /// <remarks>
    /// 作成モードであることを示すヒントと「キャンセル」ボタンはツールボックス内にしかなく、
    /// Esc も（作成途中の始点を巻き戻さないため）モードを解除しない。畳んだまま残すと、
    /// 画面のどこにも表示されないモードだけが生き続けることになる。
    /// </remarks>
    partial void OnIsToolboxVisibleChanged(bool value)
    {
        if (!value)
        {
            CancelRelationshipMode();
        }

        // 畳んでいる間は一覧を計算せず、開いたときに作る
        RefreshDiagramList();
    }

    /// <summary>左のツールボックスの表示・非表示を切り替える（F9）</summary>
    [RelayCommand]
    private void ToggleToolbox() => IsToolboxVisible = !IsToolboxVisible;

    /// <summary>右のプロパティパネルの表示・非表示を切り替える（F10）</summary>
    [RelayCommand]
    private void TogglePropertyPanel() => IsPropertyPanelVisible = !IsPropertyPanelVisible;

    /// <summary>全画面表示を切り替える（F11）</summary>
    [RelayCommand]
    private void ToggleFullScreen() => IsFullScreen = !IsFullScreen;

    /// <summary>ER 図上のカラム行に NULL 許容を表示するかどうか（ツールバーから切替）</summary>
    /// <remarks>変更時に全エンティティへ設定を伝播する必要があるため、生成属性を使わず手動実装とする。</remarks>
    public bool ShowNullabilityInDiagram
    {
        get => _showNullabilityInDiagram;
        set
        {
            if (!SetProperty(ref _showNullabilityInDiagram, value))
            {
                return;
            }

            foreach (var entity in Entities)
            {
                entity.ShowNullabilityInDiagram = value;
            }

            RefreshCanvasSize();
        }
    }

    /// <summary>ER 図上で簡易表示（PK/FK カラムのみ）を行うかどうか（ツールバーから切替）</summary>
    /// <remarks>変更時に全エンティティへ設定を伝播する必要があるため、生成属性を使わず手動実装とする。</remarks>
    public bool IsCompactViewInDiagram
    {
        get => _isCompactViewInDiagram;
        set
        {
            if (!SetProperty(ref _isCompactViewInDiagram, value))
            {
                return;
            }

            foreach (var entity in Entities)
            {
                entity.IsCompactView = value;
            }

            RefreshCanvasSize();
        }
    }

    // ---------------- Commands ----------------

    /// <summary>設定メニューの「バージョン情報」から、アプリの版と実行環境を示すダイアログを表示する</summary>
    [RelayCommand]
    private void ShowAbout() => _appDialogs.ShowAboutDialog(AboutInfo.Current());

    /// <summary>確認のうえダイアグラムを空にする</summary>
    [RelayCommand]
    private void NewDiagram()
    {
        if (
            !HasNothingToLose
            && !_dialogs.ConfirmDiscard(
                IsDirty,
                Strings.Confirm_ClearDiagram,
                Strings.Common_Confirm
            )
        )
        {
            return;
        }

        ReplaceDiagram(Array.Empty<Entity>(), Array.Empty<Relationship>(), clearUndoHistory: true);
        TableSchema = null;

        // 新規図はどのファイルにも紐付かないため、現在パス・内容ハッシュをクリアし、
        // 空の新規文書としてクリーン状態にする（ウィンドウタイトルは既定の QuickER へ戻る）
        CurrentFilePath = null;
        _lastKnownFileHash = null;
        MarkClean();
    }

    /// <summary>PK カラム付きの新規エンティティを追加して選択する（Undo 可能）</summary>
    [RelayCommand]
    private void AddEntity()
    {
        var model = new Entity
        {
            TableName = DefaultTableName,
            Columns =
            {
                new Column
                {
                    Name = "ID",
                    // 列の追加と同じく、図の対象 DBMS の既定の型（Oracle は NUMBER(10)）
                    DataType = CurrentProvider.TypeCatalog.DefaultDataType,
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
            },
        };
        var diagram = ToDiagramModel();
        model.TableName = FirstAcceptedName(
            DefaultTableName,
            name => FindRefusalInNewTable(diagram, model, name)
        );

        // 現在表示中のビューポート内へ、既存数に応じた斜めずらし付きで配置する
        // （スクロール／ズーム中でも画面外へ追加されない。View 未接続時は従来の左上カスケード）
        var layout = new EntityLayout();
        var position = ViewportCalculator.NextEntityPosition(
            ViewportContentBounds,
            Entities.Count,
            layout.Width
        );
        layout.X = position.X;
        layout.Y = position.Y;

        var vm = new EntityViewModel(model, layout);
        UndoRedo.Execute(new AddEntityCommand(this, vm));
        SelectedEntity = vm;
    }

    /// <summary>選択中のエンティティを削除する（Undo 可能）</summary>
    /// <remarks>
    /// 2 個以上選択されている場合は選択中の全エンティティ（と接続リレーション）を
    /// <see cref="UndoRedo.GroupRemoveEntitiesCommand"/> で一括削除し、Undo は複合 1 エントリとなる。
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanRemoveEntity))]
    private void RemoveSelectedEntity()
    {
        var selected = SelectedEntities;

        if (selected.Count >= 2)
        {
            // 要素の 1 件ごとの再計算（列ルール・ミニマップほか）は一括更新で終わりの 1 回へまとめる
            RunBulkDiagramUpdate(() =>
                UndoRedo.Execute(new GroupRemoveEntitiesCommand(this, selected))
            );
            SelectedEntity = null;
            return;
        }

        if (SelectedEntity is null)
        {
            return;
        }

        // 図に居ないエンティティは削除しない（履歴も積まない）。名前付きクエリは Id で取り除くため、
        // 同じ Id の生きている表のクエリまで消してしまう
        if (!Entities.Contains(SelectedEntity))
        {
            SelectedEntity = null;

            return;
        }

        var removing = SelectedEntity;
        RunBulkDiagramUpdate(() => UndoRedo.Execute(new RemoveEntityCommand(this, removing)));
        SelectedEntity = null;
    }

    /// <summary>エンティティ削除コマンドの実行可否</summary>
    private bool CanRemoveEntity() => SelectedEntity is not null;

    /// <summary>1 対 1 リレーションの作成モードを開始する</summary>
    [RelayCommand]
    private void StartAddOneToOne() => StartRelationshipMode(RelationshipType.OneToOne);

    /// <summary>1 対多リレーションの作成モードを開始する</summary>
    [RelayCommand]
    private void StartAddOneToMany() => StartRelationshipMode(RelationshipType.OneToMany);

    /// <summary>多対多リレーションの作成モードを開始する</summary>
    [RelayCommand]
    private void StartAddManyToMany() => StartRelationshipMode(RelationshipType.ManyToMany);

    /// <summary>リレーション作成モードを中断する</summary>
    [RelayCommand]
    private void CancelRelationshipMode()
    {
        IsRelationshipMode = false;
        PendingRelationshipSource = null;
    }

    /// <summary>指定種別でリレーション作成モードへ移行する。以降のエンティティクリック 2 回で接続を確定する</summary>
    private void StartRelationshipMode(RelationshipType type)
    {
        PendingRelationshipType = type;
        PendingRelationshipSource = null;
        IsRelationshipMode = true;
    }

    /// <summary>選択中のリレーションを削除する（Undo 可能）</summary>
    [RelayCommand(CanExecute = nameof(CanRemoveRelationship))]
    private void RemoveSelectedRelationship()
    {
        if (SelectedRelationship is null)
        {
            return;
        }

        UndoRedo.Execute(new RemoveRelationshipCommand(this, SelectedRelationship));
        SelectedRelationship = null;
    }

    /// <summary>リレーション削除コマンドの実行可否</summary>
    private bool CanRemoveRelationship() => SelectedRelationship is not null;

    /// <summary>Delete キーの削除対象を選択状態に応じて振り分ける（リレーション優先）</summary>
    [RelayCommand]
    private void DeleteSelected()
    {
        if (SelectedRelationship is not null)
        {
            RemoveSelectedRelationship();
            return;
        }

        if (SelectedEntity is not null)
        {
            RemoveSelectedEntity();
        }
    }

    /// <summary>選択中エンティティへ新規カラムを追加して選択する（Undo 可能）</summary>
    [RelayCommand(CanExecute = nameof(CanAddColumn))]
    private void AddColumn()
    {
        if (SelectedEntity is null)
        {
            return;
        }

        var model = new Column
        {
            Name = DefaultColumnName,
            DataType = CurrentProvider.TypeCatalog.DefaultDataType,
        };
        var diagram = ToDiagramModel();
        var tableId = SelectedEntity.Id;
        model.Name = FirstAcceptedName(
            DefaultColumnName,
            name => FindRefusalInNewColumn(diagram, tableId, model, name)
        );
        var column = new ColumnViewModel(model);

        UndoRedo.Execute(new AddColumnCommand(SelectedEntity.Columns, column));
        SelectedColumn = column;
    }

    /// <summary>カラム追加コマンドの実行可否</summary>
    private bool CanAddColumn() => SelectedEntity is not null;

    /// <summary>選択中エンティティの内容を内部バッファへコピーする</summary>
    private void CopySelectedEntity()
    {
        if (SelectedEntity is null)
        {
            return;
        }

        _copiedEntity = SelectedEntity.ToModel();
        _copiedEntityLayout = SelectedEntity.ToLayout();
        _copiedEntityPasteCount = 0;
        PasteCopiedEntityCommand.NotifyCanExecuteChanged();
    }

    /// <summary>エンティティコピーコマンドの実行可否</summary>
    private bool CanCopySelectedEntity() => SelectedEntity is not null;

    /// <summary>内部バッファのエンティティを位置をずらして複製追加し、選択する（Undo 可能）</summary>
    private void PasteCopiedEntity()
    {
        if (_copiedEntity is null)
        {
            return;
        }

        // 連続ペーストのたびにオフセットを増やし、複製同士の重なりを避ける
        _copiedEntityPasteCount++;
        var pastedEntity = CreateEntityCopy(
            _copiedEntity,
            _copiedEntityLayout ?? new EntityLayout(),
            _copiedEntityPasteCount
        );
        UndoRedo.Execute(new AddEntityCommand(this, pastedEntity));
        SelectSingleEntity(pastedEntity);
    }

    /// <summary>エンティティペーストコマンドの実行可否</summary>
    private bool CanPasteCopiedEntity() => _copiedEntity is not null;

    /// <summary>選択中カラムの内容を内部バッファへコピーする</summary>
    [RelayCommand(CanExecute = nameof(CanCopySelectedColumn))]
    private void CopySelectedColumn()
    {
        if (SelectedColumn is null)
        {
            return;
        }

        // ID を引き継ぐとリレーションの参照が複製先と衝突するため、新規 ID で複製する
        _copiedColumn = SelectedColumn.ToModel().Clone(preserveId: false);
        PasteCopiedColumnCommand.NotifyCanExecuteChanged();
    }

    /// <summary>カラムコピーコマンドの実行可否</summary>
    private bool CanCopySelectedColumn() => SelectedColumn is not null;

    /// <summary>内部バッファのカラムを選択中カラムの直下へ複製追加し、選択する（Undo 可能）</summary>
    [RelayCommand(CanExecute = nameof(CanPasteCopiedColumn))]
    private void PasteCopiedColumn()
    {
        if (SelectedEntity is null || SelectedColumn is null || _copiedColumn is null)
        {
            return;
        }

        var insertIndex = SelectedEntity.Columns.IndexOf(SelectedColumn);

        if (insertIndex < 0)
        {
            return;
        }

        var model = _copiedColumn.Clone(preserveId: false);
        var diagram = ToDiagramModel();
        var tableId = SelectedEntity.Id;

        // 使える名前はそのまま、使えない名前（同じ名前の列があるときを含む）は表の複製と同じ形の名前に直す
        if (FindRefusalInNewColumn(diagram, tableId, model, model.Name) is not null)
        {
            model.Name = CopyNames.Find(
                model.Name,
                DefaultColumnName,
                isTable: false,
                name => FindRefusalInNewColumn(diagram, tableId, model, name)
            );
        }

        var pastedColumn = new ColumnViewModel(model);
        UndoRedo.Execute(
            new AddColumnCommand(SelectedEntity.Columns, pastedColumn, insertIndex + 1)
        );
        SelectedColumn = pastedColumn;
    }

    /// <summary>カラムペーストコマンドの実行可否</summary>
    private bool CanPasteCopiedColumn() =>
        SelectedEntity is not null && SelectedColumn is not null && _copiedColumn is not null;

    /// <summary>指定カラムを選択中エンティティから削除する（行内の削除ボタン用、Undo 可能）</summary>
    /// <remarks>削除カラムを参照するリレーションを履歴コマンドへ渡し、Undo 時に参照を復元できるようにする。</remarks>
    [RelayCommand]
    private void RemoveColumn(ColumnViewModel? column)
    {
        if (SelectedEntity is null || column is null)
        {
            return;
        }

        var affected = FindRelationshipsUsingColumn(column);
        UndoRedo.Execute(
            new RemoveColumnCommand(
                SelectedEntity,
                column,
                affected,
                () => ApplyRelationshipColumnRules()
            )
        );

        if (SelectedColumn == column)
        {
            SelectedColumn = null;
        }
    }

    /// <summary>DataGrid で選択中のカラムを削除する（ツールバーボタン用、Undo 可能）</summary>
    [RelayCommand(CanExecute = nameof(CanRemoveSelectedColumn))]
    private void RemoveSelectedColumn()
    {
        if (SelectedEntity is null || SelectedColumn is null)
        {
            return;
        }

        var col = SelectedColumn;
        var affected = FindRelationshipsUsingColumn(col);
        UndoRedo.Execute(
            new RemoveColumnCommand(
                SelectedEntity,
                col,
                affected,
                () => ApplyRelationshipColumnRules()
            )
        );
        SelectedColumn = null;
    }

    /// <summary>カラム削除コマンド（ツールバー）の実行可否</summary>
    private bool CanRemoveSelectedColumn() =>
        SelectedEntity is not null && SelectedColumn is not null;

    /// <summary>選択中エンティティへ空の一意制約を追加する（Undo 可能）</summary>
    /// <remarks>構成列は追加後にカードの列行（コンボボックス）で選ぶ（＝「+ → 列行の + → 列選択」で単一列制約が作れる）。</remarks>
    [RelayCommand(CanExecute = nameof(CanAddUniqueConstraint))]
    private void AddUniqueConstraint()
    {
        if (SelectedEntity is null)
        {
            return;
        }

        var constraint = new UniqueConstraintViewModel(SelectedEntity, new UniqueConstraint());
        UndoRedo.Execute(
            new AddUniqueConstraintCommand(SelectedEntity.UniqueConstraints, constraint)
        );

        // 畳んだままだと追加した制約が見えないため、追加操作ではカードを開く
        IsUniqueConstraintCardExpanded = true;
    }

    /// <summary>一意制約追加コマンドの実行可否</summary>
    private bool CanAddUniqueConstraint() => SelectedEntity is not null;

    /// <summary>指定の一意制約を選択中エンティティから削除する（Undo 可能）</summary>
    [RelayCommand]
    private void RemoveUniqueConstraint(UniqueConstraintViewModel? constraint)
    {
        if (SelectedEntity is null || constraint is null)
        {
            return;
        }

        UndoRedo.Execute(
            new RemoveUniqueConstraintCommand(SelectedEntity.UniqueConstraints, constraint)
        );
    }

    /// <summary>一意制約へ未選択の構成列行（空スロット）を 1 つ足す</summary>
    /// <remarks>
    /// この時点ではモデルを変えないため履歴に残さない（列が選ばれた時点で
    /// <see cref="SetUniqueConstraintMemberCommand"/> が 1 回の Undo 単位として確定させる）。
    /// </remarks>
    [RelayCommand]
    private void AddUniqueConstraintMemberSlot(UniqueConstraintViewModel? constraint) =>
        constraint?.AddPendingSlot();

    /// <summary>構成列行で選ばれた列を正本へ確定する（Undo 可能）</summary>
    /// <remarks>
    /// 空スロットでの選択は末尾への追加、既存行での選択変更はその位置の差し替えになる
    /// （どちらも「行の並び＝宣言順」から新しい構成列一覧を組み立てるだけで表現できる）。
    /// </remarks>
    [RelayCommand]
    private void SetUniqueConstraintMember(UniqueConstraintMemberViewModel? member)
    {
        if (member is null)
        {
            return;
        }

        ApplyUniqueConstraintColumns(
            member.Constraint,
            member.Constraint.BuildColumnIdsFromMembers()
        );
    }

    /// <summary>構成列行を 1 つ取り除く（Undo 可能。空スロットはビュー状態の破棄のみ）</summary>
    [RelayCommand]
    private void RemoveUniqueConstraintMember(UniqueConstraintMemberViewModel? member)
    {
        if (member is null)
        {
            return;
        }

        // 空スロットはまだモデルに反映されていないため、履歴を汚さず取り消すだけでよい
        if (member.IsPendingSlot)
        {
            member.Constraint.CancelPendingSlot();
            return;
        }

        ApplyUniqueConstraintColumns(
            member.Constraint,
            member.Constraint.BuildColumnIdsFromMembers(excluded: member)
        );
    }

    /// <summary>一意制約の構成列一覧を Undo 可能な差し替えとして適用する</summary>
    private void ApplyUniqueConstraintColumns(
        UniqueConstraintViewModel constraint,
        IReadOnlyList<Guid> after
    )
    {
        var before = constraint.ColumnIds.ToList();

        // 実質的な変化がなければ履歴を汚さない
        if (before.SequenceEqual(after))
        {
            return;
        }

        UndoRedo.Execute(new ChangeUniqueConstraintColumnsCommand(constraint, before, after));
    }

    /// <summary>一意制約の名前・論理の印・構成列の並びを 1 回の履歴で差し替える</summary>
    /// <param name="constraint">対象の一意制約</param>
    /// <param name="name">新しい名前（空＝未設定）</param>
    /// <param name="isLogical">新しい論理の印</param>
    /// <param name="columnIds">新しい構成列（宣言順）</param>
    /// <remarks>
    /// <para>
    /// 内蔵チャットの <c>set_unique_constraint</c> の upsert（同じ列集合の再定義）が呼ぶ。1 回のツールの呼び出しを、
    /// 変わる面の数に依らず 1 履歴にする。何も変わらなければ履歴を積まない。
    /// </para>
    /// <para>
    /// 変わる面が 1 つなら、画面の編集と同じ履歴にする（名前・印は代入を <see cref="DiagramChangeTracker"/> が
    /// <see cref="PropertyChangeCommand"/> で、並びは <see cref="ChangeUniqueConstraintColumnsCommand"/> で積む）。
    /// 2 つ以上なら <see cref="SnapshotChangeCommand"/> 1 つで、追跡を止めて 3 つの面をまとめて当てる。
    /// </para>
    /// <para>
    /// 名前は <see cref="UniqueConstraintViewModel.ApplyName"/> で当て、検査を通さない（ツールが当てる前に
    /// 同じ判定 <see cref="NameInputRules"/> で断っている。Undo / Redo も検査の対象外）。
    /// </para>
    /// </remarks>
    internal void ApplyUniqueConstraintRedefinition(
        UniqueConstraintViewModel constraint,
        string name,
        bool isLogical,
        IReadOnlyList<Guid> columnIds
    )
    {
        // 値が変わったかは追跡と同じ Equals で見る（並びは要素の並びで比べる）
        var nameChanged = !Equals(constraint.Name, name);
        var logicalChanged = constraint.IsLogical != isLogical;
        var orderChanged = !constraint.ColumnIds.SequenceEqual(columnIds);
        var changedFaces =
            (nameChanged ? 1 : 0) + (logicalChanged ? 1 : 0) + (orderChanged ? 1 : 0);

        if (changedFaces == 0)
        {
            return;
        }

        if (changedFaces == 1)
        {
            if (orderChanged)
            {
                ApplyUniqueConstraintColumns(constraint, columnIds);
            }
            else if (nameChanged)
            {
                constraint.Name = name;
            }
            else
            {
                constraint.IsLogical = isLogical;
            }

            return;
        }

        var before = new Dictionary<string, object?>
        {
            [nameof(UniqueConstraintViewModel.Name)] = constraint.Name,
            [nameof(UniqueConstraintViewModel.IsLogical)] = constraint.IsLogical,
            [nameof(UniqueConstraintViewModel.ColumnIds)] = constraint.ColumnIds.ToList(),
        };
        var after = new Dictionary<string, object?>
        {
            [nameof(UniqueConstraintViewModel.Name)] = name,
            [nameof(UniqueConstraintViewModel.IsLogical)] = isLogical,
            [nameof(UniqueConstraintViewModel.ColumnIds)] = columnIds.ToList(),
        };

        UndoRedo.Execute(
            new SnapshotChangeCommand(
                constraint,
                before,
                after,
                applySnapshot: (target, snapshot) =>
                    _changeTracker.RunWithoutTracking(() =>
                    {
                        var applied = (UniqueConstraintViewModel)target;
                        applied.ApplyName(
                            (string)snapshot[nameof(UniqueConstraintViewModel.Name)]!
                        );
                        applied.IsLogical = (bool)
                            snapshot[nameof(UniqueConstraintViewModel.IsLogical)]!;
                        applied.SetColumnIds(
                            (List<Guid>)snapshot[nameof(UniqueConstraintViewModel.ColumnIds)]!
                        );
                    })
            )
        );
    }

    /// <summary>既存のリレーションの種別・列ペア・参照アクション・印・制約名を 1 履歴で当てる</summary>
    /// <param name="relationship">対象のリレーション</param>
    /// <param name="after">当てた後の定義（ツールが検証済みの値。多対多なら列ペアは空・参照アクションは NO ACTION）</param>
    /// <remarks>
    /// <para>
    /// 内蔵チャットの <c>set_relationship_property</c> が呼ぶ。1 回のツールの呼び出しを、変わる面の数に依らず 1 履歴にする
    /// （<see cref="ApplyUniqueConstraintRedefinition"/> と同じ形）。何も変わらなければ履歴を積まない。
    /// </para>
    /// <para>
    /// 変わる面が 1 つなら、画面の編集と同じ履歴にする（種別は変更追跡の種別の切り替えの 1 履歴、列ペアは
    /// <see cref="ChangeRelationshipColumnPairsCommand"/>、ほかは変更追跡の <see cref="PropertyChangeCommand"/>）。
    /// 多対多へ変えるときの列ペアの外しと参照アクションの戻しは種別の切り替えが連動で当てるので、面に数えない。
    /// 2 つ以上なら <see cref="SnapshotChangeCommand"/> 1 つで、追跡を止めて変更追跡と同じ当て方
    /// （<see cref="DiagramChangeTracker.ApplySnapshot"/>）でまとめて当て、列のルールを当て直す。
    /// </para>
    /// <para>
    /// 列ペアを変えるときは、子列になる列の外部キーの印を当てる前に控え、Undo で戻す
    /// （<see cref="ChangeRelationshipColumnPairsCommand"/> と同じ <see cref="ForeignKeyMarkSnapshot"/>）。
    /// 名前は検査を通さずに当てる（ツールが当てる前に同じ判定 <see cref="NameInputRules"/> で断っている）。
    /// </para>
    /// </remarks>
    internal void ApplyRelationshipRedefinition(
        RelationshipViewModel relationship,
        RelationshipRedefinition after
    )
    {
        var typeChanged = relationship.Type != after.Type;
        var pairsChanged = !RelationshipViewModel.SameColumnPairs(
            relationship.SnapshotColumnPairs(),
            after.ColumnPairs
        );
        var onDeleteChanged = relationship.OnDelete != after.OnDelete;
        var onUpdateChanged = relationship.OnUpdate != after.OnUpdate;

        // 多対多への切り替えは列ペアと参照アクションを連動で外す（種別の 1 履歴に入る）ので、面に数えない
        if (typeChanged && after.Type == RelationshipType.ManyToMany)
        {
            pairsChanged = false;
            onDeleteChanged = false;
            onUpdateChanged = false;
        }

        var logicalChanged = relationship.IsLogical != after.IsLogical;
        var graphSaveChanged = relationship.ExcludeFromGraphSave != after.ExcludeFromGraphSave;
        var nameChanged = !Equals(relationship.ConstraintName, after.ConstraintName);
        var changedFaces = new[]
        {
            typeChanged,
            pairsChanged,
            onDeleteChanged,
            onUpdateChanged,
            logicalChanged,
            graphSaveChanged,
            nameChanged,
        }.Count(changed => changed);

        if (changedFaces == 0)
        {
            return;
        }

        if (changedFaces == 1)
        {
            ApplyRelationshipFace(relationship, after, typeChanged, pairsChanged, nameChanged);

            return;
        }

        var before = new Dictionary<string, object?>
        {
            [nameof(RelationshipViewModel.Type)] = relationship.Type,
            [DiagramChangeTracker.RelationshipColumnPairsKey] = relationship.SnapshotColumnPairs(),
            [nameof(RelationshipViewModel.ConstraintName)] = relationship.ConstraintName,
            [nameof(RelationshipViewModel.OnDelete)] = relationship.OnDelete,
            [nameof(RelationshipViewModel.OnUpdate)] = relationship.OnUpdate,
            [nameof(RelationshipViewModel.IsLogical)] = relationship.IsLogical,
            [nameof(RelationshipViewModel.ExcludeFromGraphSave)] =
                relationship.ExcludeFromGraphSave,
        };
        var afterSnapshot = new Dictionary<string, object?>
        {
            [nameof(RelationshipViewModel.Type)] = after.Type,
            [DiagramChangeTracker.RelationshipColumnPairsKey] = after.ColumnPairs.ToList(),
            [nameof(RelationshipViewModel.ConstraintName)] = after.ConstraintName,
            [nameof(RelationshipViewModel.OnDelete)] = after.OnDelete,
            [nameof(RelationshipViewModel.OnUpdate)] = after.OnUpdate,
            [nameof(RelationshipViewModel.IsLogical)] = after.IsLogical,
            [nameof(RelationshipViewModel.ExcludeFromGraphSave)] = after.ExcludeFromGraphSave,
        };

        // 子列になる列の、いまの外部キーの印（Undo で戻す。手で付けた印は、子列になるとリレーションの管理に移る）
        var marks = ForeignKeyMarkSnapshot.Capture(relationship.Target, after.ColumnPairs);

        UndoRedo.Execute(
            new SnapshotChangeCommand(
                relationship,
                before,
                afterSnapshot,
                applySnapshot: (target, snapshot) =>
                    _changeTracker.RunWithoutTracking(() =>
                    {
                        _changeTracker.ApplySnapshot(target, snapshot);

                        // Undo は変更の前の辞書を当てる（SnapshotChangeCommand は受け取った辞書をそのまま渡す）
                        if (ReferenceEquals(snapshot, before))
                        {
                            marks.Restore();
                        }
                    }),
                afterApply: () => ApplyRelationshipColumnRules()
            )
        );
    }

    /// <summary>リレーションの 1 つの面だけを、画面の編集と同じ履歴で当てる</summary>
    /// <param name="relationship">対象のリレーション</param>
    /// <param name="after">当てた後の定義</param>
    /// <param name="typeChanged">種別が変わるか</param>
    /// <param name="pairsChanged">列ペアが変わるか</param>
    /// <param name="nameChanged">制約名が変わるか</param>
    private void ApplyRelationshipFace(
        RelationshipViewModel relationship,
        RelationshipRedefinition after,
        bool typeChanged,
        bool pairsChanged,
        bool nameChanged
    )
    {
        if (typeChanged)
        {
            relationship.Type = after.Type;
        }
        else if (pairsChanged)
        {
            ApplyRelationshipColumnPairs(relationship, after.ColumnPairs);
        }
        else if (nameChanged)
        {
            relationship.ConstraintName = after.ConstraintName;
        }
        else
        {
            // 同じ値の代入は変更追跡が履歴に積まないので、変わる 1 つだけが 1 履歴になる
            relationship.OnDelete = after.OnDelete;
            relationship.OnUpdate = after.OnUpdate;
            relationship.IsLogical = after.IsLogical;
            relationship.ExcludeFromGraphSave = after.ExcludeFromGraphSave;
        }
    }

    /// <summary>テーブルの主キーを指定列（指定順）へ Undo 可能な置き換えとして適用する</summary>
    /// <param name="entity">対象のエンティティ</param>
    /// <param name="ordered">新しい主キー構成列（実効順・1 列以上）</param>
    /// <remarks>
    /// 膜（<see cref="ColumnViewModel.IsPrimaryKey"/>）と順序
    /// （<see cref="EntityViewModel.PrimaryKeyColumnIds"/>）を 1 回の履歴で差し替える。
    /// 主キーへ入る列は NULL 不可へ正規化し、主キーから外れる列の NULL 許容は据え置く
    /// （外したことが NULL 許容の変更まで意味しないため。MCP のファイル実行ホストと同じ規則）。
    /// </remarks>
    internal void ApplyPrimaryKey(EntityViewModel entity, IReadOnlyList<ColumnViewModel> ordered)
    {
        var afterOrder = ordered.Select(column => column.Id).ToList();
        var keyColumnIds = new HashSet<Guid>(afterOrder);
        var before = new List<(ColumnViewModel Column, bool IsPrimaryKey, bool IsNullable)>();
        var after = new List<(ColumnViewModel Column, bool IsPrimaryKey, bool IsNullable)>();

        foreach (var column in entity.Columns)
        {
            var isPrimaryKey = keyColumnIds.Contains(column.Id);

            // 膜が動く列だけを往復対象にする（据え置きの列へ書き戻すと不要な通知が出る）
            if (isPrimaryKey == column.IsPrimaryKey)
            {
                continue;
            }

            before.Add((column, column.IsPrimaryKey, column.IsNullable));
            after.Add((column, isPrimaryKey, isPrimaryKey ? false : column.IsNullable));
        }

        var beforeOrder = entity.PrimaryKeyColumnIds.ToList();

        // 実質的な変化がなければ履歴を汚さない。比較は実効順ではなく保存中の順序リストと膜で行う
        // （実効順で比べると「順序リストが空の図へ同じ並びを明示＝ピン留め」という実変更を取りこぼす）
        if (before.Count == 0 && beforeOrder.SequenceEqual(afterOrder))
        {
            return;
        }

        UndoRedo.Execute(
            new SetPrimaryKeyCommand(
                entity,
                before,
                after,
                beforeOrder,
                afterOrder,
                action => _changeTracker.RunWithoutTracking(action)
            )
        );
    }

    /// <summary>主キー構成列を 1 つ上へ移動する（Undo 可能）</summary>
    [RelayCommand]
    private void MovePrimaryKeyColumnUp(PrimaryKeyMemberViewModel? member) =>
        MovePrimaryKeyColumn(member, -1);

    /// <summary>主キー構成列を 1 つ下へ移動する（Undo 可能）</summary>
    [RelayCommand]
    private void MovePrimaryKeyColumnDown(PrimaryKeyMemberViewModel? member) =>
        MovePrimaryKeyColumn(member, 1);

    /// <summary>主キー構成列の実効順で、指定行を <paramref name="offset"/> 分だけ入れ替える</summary>
    /// <remarks>適用先は行が持つ所有エンティティ（選択状態には依存しない）。範囲外への移動は何もしない。</remarks>
    private void MovePrimaryKeyColumn(PrimaryKeyMemberViewModel? member, int offset)
    {
        if (member is null)
        {
            return;
        }

        var entity = member.Owner;
        var ordered = entity.GetPrimaryKeyColumnsInOrder();
        var index = ordered.IndexOf(member.Column);
        var target = index + offset;

        if (index < 0 || target < 0 || target >= ordered.Count)
        {
            return;
        }

        (ordered[index], ordered[target]) = (ordered[target], ordered[index]);

        ApplyPrimaryKey(entity, ordered);
    }

    /// <summary>カラム選択の変化に応じてカラム操作系コマンドの実行可否を更新する</summary>
    partial void OnSelectedColumnChanged(ColumnViewModel? value)
    {
        RemoveSelectedColumnCommand.NotifyCanExecuteChanged();
        CopySelectedColumnCommand.NotifyCanExecuteChanged();
        PasteCopiedColumnCommand.NotifyCanExecuteChanged();
    }

    /// <summary>リレーションへ未確定の列ペア行（空スロット）を 1 つ足す</summary>
    /// <remarks>
    /// この時点ではモデルを変えないため履歴に残さない（親列・子列の<b>両方</b>が選ばれた時点で
    /// <see cref="SetRelationshipColumnPairCommand"/> が 1 回の Undo 単位として確定させる）。
    /// </remarks>
    [RelayCommand]
    private void AddRelationshipColumnPairSlot(RelationshipViewModel? relationship) =>
        relationship?.AddPendingColumnPairSlot();

    /// <summary>列ペア行で選ばれた列を正本へ確定する（Undo 可能）</summary>
    /// <remarks>
    /// 空スロットでの選択は末尾への追加、既存行での選択変更はその位置の差し替えになる
    /// （どちらも「行の並び＝宣言順」から新しい列ペア一覧を組み立てるだけで表現できる）。
    /// 片側だけ選ばれた行はまだ列ペアにならないため、この時点では履歴も動かない。
    /// </remarks>
    [RelayCommand]
    private void SetRelationshipColumnPair(RelationshipColumnPairViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        ApplyRelationshipColumnPairs(row.Relationship, row.Relationship.BuildColumnPairsFromRows());
    }

    /// <summary>列ペア行を 1 つ取り除く（Undo 可能。空スロットはビュー状態の破棄のみ）</summary>
    [RelayCommand]
    private void RemoveRelationshipColumnPair(RelationshipColumnPairViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        // 空スロットはまだモデルに反映されていないため、履歴を汚さず取り消すだけでよい
        if (row.IsPendingSlot)
        {
            row.Relationship.CancelPendingColumnPairSlot();
            return;
        }

        ApplyRelationshipColumnPairs(
            row.Relationship,
            row.Relationship.BuildColumnPairsFromRows(excluded: row)
        );
    }

    /// <summary>リレーションの列ペア一覧を Undo 可能な差し替えとして適用する</summary>
    /// <remarks>
    /// <para>
    /// 同じ親子のほかのリレーションと同じ列ペア（並びを問わない集合）になる差し替えは断る。
    /// 判定はツールの <c>add_relationship</c> と同じ <see cref="Relationship.FindSameForeignKey"/>
    /// （多対多・列ペアの無い関係・自分自身は数えない）。
    /// </para>
    /// <para>
    /// 断ったら図も履歴も変えず、行の表示を正本へ戻して（空スロットは空スロットのまま）ステータスバーで知らせる。
    /// 戻さないと、行の通知の後で <see cref="RelationshipViewModel"/> が行から組んだ列ペアを正本へ書いてしまう。
    /// 通ると DDL に同じ外部キーが 2 本出て、2 本目が DB に断られる。
    /// </para>
    /// </remarks>
    private void ApplyRelationshipColumnPairs(
        RelationshipViewModel relationship,
        IReadOnlyList<RelationshipColumnPair> after
    )
    {
        var before = relationship.SnapshotColumnPairs();

        // 実質的な変化がなければ履歴を汚さない
        if (RelationshipViewModel.SameColumnPairs(before, after))
        {
            return;
        }

        var duplicate = Relationship.FindSameForeignKey(
            Relationships.Select(existing => existing.ToModel()),
            new Relationship
            {
                Id = relationship.Id,
                SourceEntityId = relationship.Source.Id,
                TargetEntityId = relationship.Target.Id,
                Type = relationship.Type,
                ColumnPairs = [.. after],
            }
        );

        if (duplicate is not null)
        {
            relationship.RevertColumnPairRowsToModel();

            // 名乗る名前は DDL が付ける名前（名前の無いリレーションは既定名か一意化した名前）。DDL に出ない
            // 名前の無い論理のリレーションはどちらも持たないので、親と子の表で名指しする
            var hasName = ConstraintNames
                .ResolveForeignKeyNamesById(ToDiagramModel(), CurrentIdentifierLimit())
                .TryGetValue(duplicate.Id, out var duplicateName);
            NotifyStatus(
                hasName
                    ? string.Format(Strings.Status_RelationshipColumnPairsRejected, duplicateName)
                    : string.Format(
                        Strings.Status_RelationshipColumnPairsRejectedUnnamed,
                        relationship.Source.TableName,
                        relationship.Target.TableName
                    )
            );

            return;
        }

        UndoRedo.Execute(
            new ChangeRelationshipColumnPairsCommand(
                relationship,
                before,
                after,
                () => ApplyRelationshipColumnRules()
            )
        );
    }

    /// <summary>指定カラムを列ペアのいずれかで使用しているリレーション一覧を返す</summary>
    /// <remarks>カラム削除コマンドへ渡し、Undo 時に外部キー参照を復元するために用いる（UI 経由・AI ツール経由で共用）。</remarks>
    internal IReadOnlyList<RelationshipViewModel> FindRelationshipsUsingColumn(
        ColumnViewModel column
    ) =>
        Relationships
            .Where(relationship =>
                relationship.ColumnPairs.Any(pair =>
                    pair.SourceColumnId == column.Id || pair.TargetColumnId == column.Id
                )
            )
            .ToList();

    // ---------------- Selection / Click handling ----------------

    /// <summary>エンティティクリック時の処理。リレーション作成モード中は接続確定、通常時は単一選択を行う</summary>
    public void OnEntityClicked(EntityViewModel entity)
    {
        if (IsRelationshipMode)
        {
            // 1 回目のクリックは始点の確定のみ
            if (PendingRelationshipSource is null)
            {
                PendingRelationshipSource = entity;
                return;
            }

            // 同じ親子の 2 本目も作れる。既定の列ペアは既存のリレーションが使う子の列を避けて引き当てるので、
            // 同じ親子・同じ列ペアの外部キー（Relationship.FindSameForeignKey）にはならない（引き当てられなければペアなし）。
            // 参照元は始点の PK 全列、参照先は共通リゾルバの既定 FK 解決。制約名は FK_<参照側>_<被参照側> を初期値とし、
            // 図の既存の制約名と衝突するときは AI ツールと同じ規則で一意にする（別の組でも既定名が同じになり得るため）。
            // 多対多は列ペアが整合処理で落ちるので、名前にも列を使わない（AI ツールと揃える）
            var columnPairs = BuildDefaultColumnPairs(PendingRelationshipSource, entity);
            var childColumnNames =
                PendingRelationshipType == RelationshipType.ManyToMany
                    ? []
                    : columnPairs
                        .Select(pair =>
                            entity.Columns.First(column => column.Id == pair.TargetColumnId).Name
                        )
                        .ToList();
            var rel = new RelationshipViewModel(
                new Relationship
                {
                    SourceEntityId = PendingRelationshipSource.Id,
                    TargetEntityId = entity.Id,
                    Type = PendingRelationshipType,
                    ColumnPairs = columnPairs,
                    // 図へ保存する既定名なので、図の対象 DBMS の上限で縮める（ConstraintNames の XmlDoc の経路）
                    ConstraintName = ConstraintNames.UniqueForeignKey(
                        entity.TableName,
                        PendingRelationshipSource.TableName,
                        childColumnNames,
                        ConstraintNames.CollectExisting(ToDiagramModel(), CurrentIdentifierLimit()),
                        CurrentIdentifierLimit()
                    ),
                },
                PendingRelationshipSource,
                entity
            );

            UndoRedo.Execute(new AddRelationshipCommand(this, rel));

            IsRelationshipMode = false;
            PendingRelationshipSource = null;
        }
        else
        {
            SelectSingleEntity(entity);
        }
    }

    /// <summary>親の主キー全列を子の列へ自動で対応付けた、新しいリレーションの既定の列ペアを返す</summary>
    /// <remarks>
    /// 判定は MCP のツールと Mermaid の取込が共有する <see cref="ForeignKeyColumnResolver"/> に任せ、
    /// ここでは ViewModel を意味モデルへ写すだけ（列の Id はそのまま運ばれるので、返る列ペアは ViewModel の列を指す）。
    /// 既存リレーションは使用済みの子列の判定にしか使わないので、子が同じものだけを写す。
    /// リレーション作成フローと内蔵チャットの <c>add_relationship</c>（列を省略したとき）が共有する。
    /// </remarks>
    internal List<RelationshipColumnPair> BuildDefaultColumnPairs(
        EntityViewModel source,
        EntityViewModel target
    ) =>
        ForeignKeyColumnResolver.ResolveColumnPairs(
            source.ToModel(),
            target.ToModel(),
            Relationships
                .Where(relationship => ReferenceEquals(relationship.Target, target))
                .Select(relationship => relationship.ToModel())
        );

    /// <summary>リレーションクリック時の処理。対象を単一選択し、エンティティ選択を解除する</summary>
    public void OnRelationshipClicked(RelationshipViewModel rel)
    {
        foreach (var e in Entities)
        {
            e.IsSelected = false;
        }

        foreach (var r in Relationships)
        {
            r.IsSelected = (r == rel);
        }

        SelectedEntity = null;
        SelectedRelationship = rel;
    }

    /// <summary>キャンバス空白部クリック時の処理。すべての選択を解除する</summary>
    public void OnCanvasClicked()
    {
        foreach (var e in Entities)
        {
            e.IsSelected = false;
        }

        foreach (var r in Relationships)
        {
            r.IsSelected = false;
        }

        SelectedEntity = null;
        SelectedRelationship = null;
    }

    /// <summary>エンティティ選択の変化に応じてエンティティ操作系コマンドの実行可否を更新する</summary>
    partial void OnSelectedEntityChanged(EntityViewModel? value)
    {
        RemoveSelectedEntityCommand.NotifyCanExecuteChanged();
        AddColumnCommand.NotifyCanExecuteChanged();
        AddUniqueConstraintCommand.NotifyCanExecuteChanged();
        CopySelectedEntityCommand.NotifyCanExecuteChanged();
        PasteCopiedColumnCommand.NotifyCanExecuteChanged();
        DuplicateSelectedEntityCommand.NotifyCanExecuteChanged();

        // UNIQUE 制約カードの開閉既定: 制約が定義されていれば開き、なければ畳む（手動開閉は選択が変わるまで有効）
        IsUniqueConstraintCardExpanded = value is { UniqueConstraints.Count: > 0 };

        // 選択の変化に応じて関連ハイライト（減光／強調）を再計算する
        UpdateRelatedHighlights();
    }

    /// <summary>リレーション選択の変化に応じて削除コマンドの実行可否を更新する</summary>
    partial void OnSelectedRelationshipChanged(RelationshipViewModel? value)
    {
        RemoveSelectedRelationshipCommand.NotifyCanExecuteChanged();

        // 選択の変化に応じて関連ハイライト（減光／強調）を再計算する
        UpdateRelatedHighlights();
    }

    /// <summary>
    /// 現在の選択状態（エンティティ／リレーション）から各要素の関連ハイライト状態を再計算する
    /// </summary>
    /// <remarks>
    /// これらは選択状態から導出する純粋な表示状態であり、Undo 履歴・保存対象には含めない：
    /// <list type="bullet">
    /// <item>エンティティ選択時（単一・複数とも）: 選択メンバー・その接続リレーション・相手側エンティティは
    /// 通常表示、それ以外を減光。接続リレーションは強調（複数選択は単一選択の意味論を選択集合の和へ一般化）</item>
    /// <item>リレーション選択時: 選択リレーションと両端エンティティは通常表示、それ以外を減光（強調は行わず選択自体の青強調に任せる）</item>
    /// <item>未選択時: 全要素とも通常表示（減光・強調なし）</item>
    /// </list>
    /// 自己参照リレーション（Source==Target）も選択エンティティに接続していれば強調対象となる。
    /// </remarks>
    private void UpdateRelatedHighlights()
    {
        // 選択操作は必ずここを通るため、選択数・一括操作切替に関わる派生プロパティの通知もここへ集約する
        NotifySelectionChanged();

        var selectedEntities = Entities.Where(e => e.IsSelected).ToList();

        // 主選択のみ設定されるケース（プログラム操作・テスト）は単一選択として扱う
        if (selectedEntities.Count == 0 && SelectedEntity is not null)
        {
            selectedEntities.Add(SelectedEntity);
        }

        if (selectedEntities.Count > 0)
        {
            ApplyEntitySelectionHighlights(selectedEntities);
            return;
        }

        if (SelectedRelationship is not null)
        {
            ApplyRelationshipSelectionHighlights(SelectedRelationship);
            return;
        }

        ClearRelatedHighlights();
    }

    /// <summary>選択エンティティ集合を基準に、接続リレーションと相手側エンティティを通常表示に保ち他を減光する</summary>
    /// <remarks>単一選択は要素数 1 の集合として同じ規則で扱う（複数選択は関連の和集合）。</remarks>
    private void ApplyEntitySelectionHighlights(IReadOnlyList<EntityViewModel> selected)
    {
        var selectedSet = selected.ToHashSet();

        // 選択メンバーに接続するリレーションと、その相手側エンティティ群を収集する
        var relatedEntities = new HashSet<EntityViewModel>(selectedSet);

        foreach (var relationship in Relationships)
        {
            var isConnected =
                selectedSet.Contains(relationship.Source)
                || selectedSet.Contains(relationship.Target);

            // 接続線は強調・非減光、相手側エンティティは非減光対象へ加える
            relationship.IsEmphasized = isConnected;
            relationship.IsDimmed = !isConnected;

            if (isConnected)
            {
                relatedEntities.Add(relationship.Source);
                relatedEntities.Add(relationship.Target);
            }
        }

        foreach (var entity in Entities)
        {
            entity.IsDimmed = !relatedEntities.Contains(entity);
        }
    }

    /// <summary>選択リレーションを基準に、両端エンティティを通常表示に保ち他を減光する（強調は行わない）</summary>
    private void ApplyRelationshipSelectionHighlights(RelationshipViewModel selected)
    {
        foreach (var entity in Entities)
        {
            entity.IsDimmed = entity != selected.Source && entity != selected.Target;
        }

        foreach (var relationship in Relationships)
        {
            // 選択リレーション自体は青強調（IsSelected）に任せ、それ以外を減光する
            relationship.IsEmphasized = false;
            relationship.IsDimmed = relationship != selected;
        }
    }

    /// <summary>全要素の減光・強調を解除し通常表示へ戻す</summary>
    private void ClearRelatedHighlights()
    {
        foreach (var entity in Entities)
        {
            entity.IsDimmed = false;
        }

        foreach (var relationship in Relationships)
        {
            relationship.IsDimmed = false;
            relationship.IsEmphasized = false;
        }
    }

    // ---------------- Undo/Redo ----------------

    /// <summary>直前の操作を取り消す</summary>
    /// <remarks>
    /// 履歴の再生による変更が新たな履歴として記録されないよう追跡を抑止する。
    /// 要素の 1 件ごとの再計算（列ルール・ミニマップ・キャンバスほか）は一括更新で終わりの 1 回へまとめる。
    /// 一括更新は追跡の停止の内側に置く＝一括更新の終わりの列ルールの適用も追跡の外で走り、追跡の取り直しは
    /// 最外側（追跡の停止の終わり）の 1 回だけになる。
    /// </remarks>
    [RelayCommand]
    private void Undo() =>
        _changeTracker.RunWithoutTracking(() => RunBulkDiagramUpdate(() => UndoRedo.Undo()));

    /// <summary>取り消した操作をやり直す</summary>
    /// <remarks>まとめ方は <see cref="Undo"/> と同じ。</remarks>
    [RelayCommand]
    private void Redo() =>
        _changeTracker.RunWithoutTracking(() => RunBulkDiagramUpdate(() => UndoRedo.Redo()));

    /// <summary>エンティティクリックを処理するコマンド（View のイベントバインド用）</summary>
    [RelayCommand]
    private void EntityClick(EntityViewModel? entity)
    {
        if (entity is not null)
        {
            OnEntityClicked(entity);
        }
    }

    /// <summary>リレーションクリックを処理するコマンド（View のイベントバインド用）</summary>
    [RelayCommand]
    private void RelationshipClick(RelationshipViewModel? rel)
    {
        if (rel is not null)
        {
            OnRelationshipClicked(rel);
        }
    }

    /// <summary>キャンバスクリックを処理するコマンド（View のイベントバインド用）</summary>
    [RelayCommand]
    private void CanvasClick() => OnCanvasClicked();

    // ---------------- Duplicate (Ctrl+D) ----------------

    /// <summary>選択中エンティティを複製して選択する（Ctrl+D 用、Undo 可能）</summary>
    [RelayCommand(CanExecute = nameof(CanDuplicateSelectedEntity))]
    private void DuplicateSelectedEntity()
    {
        if (SelectedEntity is null)
        {
            return;
        }

        var cmd = new DuplicateEntityCommand(this, SelectedEntity);
        UndoRedo.Execute(cmd);

        if (cmd.Duplicated is not null)
        {
            SelectSingleEntity(cmd.Duplicated);
        }
    }

    /// <summary>エンティティ複製コマンドの実行可否</summary>
    private bool CanDuplicateSelectedEntity() => SelectedEntity is not null;

    // ---------------- Auto layout ----------------

    /// <summary>エンティティを格子状に整列する（リレーション線の交差をできるだけ減らす配置 Undo 可能）</summary>
    [RelayCommand]
    private void AutoLayoutGrid()
    {
        ApplyLayoutWithUndo(
            () => AutoLayoutService.LayoutGrid(Entities, Relationships),
            Strings.Toolbar_ArrangeGrid
        );

        // 整列は「並べ直した結果を確かめる」操作なので、全体が収まるまで縮小してよい
        RequestFitToWindow(allowShrink: true);
    }

    /// <summary>エンティティをリレーション階層に基づくツリー状に整列する（Undo 可能）</summary>
    [RelayCommand]
    private void AutoLayoutTree()
    {
        ApplyLayoutWithUndo(
            () => AutoLayoutService.LayoutTree(Entities, Relationships),
            Strings.Toolbar_ArrangeTree
        );

        // 整列は「並べ直した結果を確かめる」操作なので、全体が収まるまで縮小してよい
        RequestFitToWindow(allowShrink: true);
    }

    /// <summary>エンティティを力学モデルで配置し、リレーション線が水平/垂直に近づくよう整列する（Undo 可能）</summary>
    [RelayCommand]
    private void AutoLayoutForce()
    {
        ApplyLayoutWithUndo(
            () => AutoLayoutService.LayoutForceDirected(Entities, Relationships),
            Strings.Toolbar_ArrangeForce
        );

        // 整列は「並べ直した結果を確かめる」操作なので、全体が収まるまで縮小してよい
        RequestFitToWindow(allowShrink: true);
    }

    /// <summary>AI によるER図の新規生成直後に、表示幅調整と格子整列をまとめて適用する（履歴には積まない）</summary>
    /// <remarks>
    /// Codex チャットが空のキャンバスからエンティティを生成した直後の呼び出しを想定する。
    /// 個々の生成操作（add_entity 等）と一体の初期配置として扱うため、Undo 履歴へは登録しない。
    /// </remarks>
    public void AutoArrangeNewDiagram()
    {
        if (Entities.Count == 0)
        {
            return;
        }

        _changeTracker.RunWithoutTracking(() =>
            RunBulkDiagramUpdate(() =>
            {
                AutoFitEntityWidths(Entities);
                AutoLayoutService.LayoutGrid(Entities, Relationships);
            })
        );

        // 図が新しく現れた経路なので読める大きさ（等倍）を優先する＝縮小しない
        RequestFitToWindow();
    }

    /// <summary>全エンティティの表示幅を内容に合わせて自動調整する</summary>
    /// <remarks>
    /// 幅は Undo 履歴へ積まない（ドラッグでのリサイズと同じ扱い）が、保存対象
    /// （<see cref="Documents.EntityLayout.Width"/>）なので実際に変化したときは未保存変更として記録する。
    /// </remarks>
    [RelayCommand]
    private void AutoFitEntityWidths()
    {
        var changed = false;

        // 幅の 1 件ごとの再計算（ミニマップ・キャンバス）は一括更新で終わりの 1 回へまとめる
        RunBulkDiagramUpdate(() => changed = AutoFitEntityWidths(Entities));

        if (changed)
        {
            UndoRedo.MarkChanged();
        }
    }

    /// <summary>指定エンティティ群の表示幅を一括で自動調整する</summary>
    /// <returns>1 つでも幅が実際に変化した場合 true</returns>
    private static bool AutoFitEntityWidths(IEnumerable<EntityViewModel> entities)
    {
        var changed = false;

        foreach (var entity in entities)
        {
            var before = entity.Width;
            entity.AutoFitWidth();

            if (entity.Width != before)
            {
                changed = true;
            }
        }

        return changed;
    }

    /// <summary>リレーション構成に基づいて全カラムの PK/FK 編集可否と FK フラグを同期する</summary>
    /// <remarks>
    /// いったん全カラムを編集可能へリセットし、リレーション管理下の FK フラグも解除したうえで、
    /// 現存するリレーションのみを根拠にロックと FK フラグを付け直す。リレーション削除時の解除漏れを防ぐ方式。
    /// 図の一括更新（<see cref="RunBulkDiagramUpdate"/>）の中では適用せず、一括更新の終わりの 1 回に任せる
    /// （コマンドの後処理などから直接呼ばれても二重にならない）。
    /// </remarks>
    public void ApplyRelationshipColumnRules()
    {
        if (_bulkDiagramUpdateDepth > 0)
        {
            return;
        }

        ApplyRelationshipColumnRulesCore();
    }

    /// <summary>列ルールを適用する（一括更新の判定を通らない本体）</summary>
    private void ApplyRelationshipColumnRulesCore()
    {
        RelationshipRuleApplicationCountForTests++;

        _changeTracker.RunWithoutTracking(() =>
        {
            foreach (var entity in Entities)
            {
                foreach (var column in entity.Columns)
                {
                    column.IsPrimaryKeyEditable = true;
                    column.IsForeignKeyEditable = true;

                    // ユーザーが手動設定した FK は維持し、リレーション由来の FK のみ解除する
                    if (column.IsForeignKeyManagedByRelationship)
                    {
                        column.IsForeignKey = false;
                        column.IsForeignKeyManagedByRelationship = false;
                    }
                }
            }

            foreach (var relationship in Relationships)
            {
                LockRelationshipColumns(relationship);
            }
        });

        RefreshLogicalForeignKeyFlags();
    }

    /// <summary>リレーションの論理の印が変わったときに、子の列の「外部キーが全部論理か」のフラグを求め直す</summary>
    /// <remarks>
    /// 印だけの変更は列のルールを呼ばないので、ここで拾う。印は変更追跡・内蔵チャットのツール・Undo / Redo のどれからも
    /// リレーションの VM へ直接書かれるので、VM の通知で拾う（追跡を止めて書く経路も漏らさない）。一括更新の中では求めず、
    /// 終わりの列のルールに任せる。
    /// </remarks>
    private void OnRelationshipLogicalChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (
            e.PropertyName != nameof(RelationshipViewModel.IsLogical)
            || _bulkDiagramUpdateDepth > 0
        )
        {
            return;
        }

        RefreshLogicalForeignKeyFlags();
    }

    /// <summary>
    /// 各カラムの「子の列に持つリレーションが 1 つ以上あり、全部が論理か」のフラグを求め直す（ER 図の FK 標識の装いの元）
    /// </summary>
    /// <remarks>
    /// 派生の表示状態で履歴に載らないので、変更追跡は止めない（止めると追跡の基準を取り直すことになる）。
    /// 子の列の引き方は <see cref="LockRelationshipColumns"/> と同じ（列ペアの子の列＝<see cref="RelationshipViewModel.Target"/> の列）。
    /// </remarks>
    private void RefreshLogicalForeignKeyFlags()
    {
        var hasRelationship = new HashSet<ColumnViewModel>();
        var hasRealRelationship = new HashSet<ColumnViewModel>();

        foreach (var relationship in Relationships)
        {
            foreach (var pair in relationship.ColumnPairs)
            {
                var childColumn = relationship.Target.Columns.FirstOrDefault(column =>
                    column.Id == pair.TargetColumnId
                );

                if (childColumn is null)
                {
                    continue;
                }

                hasRelationship.Add(childColumn);

                if (!relationship.IsLogical)
                {
                    hasRealRelationship.Add(childColumn);
                }
            }
        }

        foreach (var entity in Entities)
        {
            foreach (var column in entity.Columns)
            {
                column.IsLogicalOnlyForeignKey =
                    hasRelationship.Contains(column) && !hasRealRelationship.Contains(column);
            }
        }
    }

    /// <summary>指定リレーションが使用する全構成列の編集をロックし、参照先カラムへ FK フラグを設定する</summary>
    /// <remarks>複合外部キーではペアの数だけ両端の列が対象になる（1 組でも同じ処理で足りる）。</remarks>
    private static void LockRelationshipColumns(RelationshipViewModel relationship)
    {
        foreach (var pair in relationship.ColumnPairs)
        {
            var sourceColumn = relationship.Source.Columns.FirstOrDefault(column =>
                column.Id == pair.SourceColumnId
            );
            var targetColumn = relationship.Target.Columns.FirstOrDefault(column =>
                column.Id == pair.TargetColumnId
            );

            if (sourceColumn is not null)
            {
                sourceColumn.IsPrimaryKeyEditable = false;
                sourceColumn.IsForeignKeyEditable = false;
            }

            if (targetColumn is not null)
            {
                targetColumn.IsPrimaryKeyEditable = false;
                targetColumn.IsForeignKeyEditable = false;
                targetColumn.IsForeignKeyManagedByRelationship = true;
                targetColumn.IsForeignKey = true;
            }
        }
    }

    /// <summary>コピー元 ViewModel から位置をずらした複製 ViewModel を生成する</summary>
    /// <param name="offsetMultiplier">位置オフセット（30px）の倍率。連続ペースト時に増やして重なりを避ける</param>
    internal EntityViewModel CreateEntityCopy(EntityViewModel source, int offsetMultiplier = 1) =>
        CreateEntityCopy(source.ToModel(), source.ToLayout(), offsetMultiplier);

    /// <summary>コピー元の意味モデルとレイアウトから位置をずらした複製 ViewModel を生成する。テーブル名は重複しない名前へ変更する</summary>
    /// <param name="offsetMultiplier">位置オフセット（30px）の倍率。1 未満は 1 に丸める</param>
    /// <remarks>
    /// 表の複製（<see cref="DuplicateEntityCommand"/>）と貼り付けの共通の入口。写した一意制約の名前が図の既存の制約名
    /// （<see cref="ConstraintNames.CollectExisting"/>＝外部キー・主キー・一意制約の DDL が付ける名前。種類をまたいで
    /// <see cref="SchemaNames"/> の規則で比べる）とぶつかるときだけ名前を外す。外した制約の名前は、DDL・生成・要約が
    /// <see cref="ConstraintNames.ResolveUniqueConstraintNames"/> で新しい表名から合成する（ぶつかれば番号つき・上限に収める）。
    /// 写したまま残すと DDL に同じ制約名が 2 回出て、制約名がスキーマ単位の方言（SQL Server・PostgreSQL・Oracle）で断られる。
    /// ぶつからない名前（元の表を消した後の貼り付けなど）は保つ。
    /// テーブル名は <see cref="CopyNames"/> が決める（複製は必ず通す）。列の名前はそのまま写す。
    /// </remarks>
    internal EntityViewModel CreateEntityCopy(
        Entity source,
        EntityLayout sourceLayout,
        int offsetMultiplier = 1
    )
    {
        var copy = source.Clone(preserveId: false);
        var normalizedOffsetMultiplier = Math.Max(1, offsetMultiplier);
        var offset = 30 * normalizedOffsetMultiplier;

        var diagram = ToDiagramModel();
        var existingConstraintNames = ConstraintNames.CollectExisting(
            diagram,
            CurrentIdentifierLimit()
        );

        foreach (var constraint in copy.UniqueConstraints)
        {
            if (
                !string.IsNullOrWhiteSpace(constraint.Name)
                && existingConstraintNames.Contains(constraint.Name)
            )
            {
                constraint.Name = null;
            }
        }

        // 制約の名前を外してから決める（写した名前が残っていると、主キーの既定名とぶつかって名前を選び直す）
        copy.TableName = CopyNames.Find(
            source.TableName,
            DefaultTableName,
            isTable: true,
            name => FindRefusalInNewTable(diagram, copy, name)
        );

        var layout = new EntityLayout
        {
            X = sourceLayout.X + offset,
            Y = sourceLayout.Y + offset,
            Width = sourceLayout.Width,
            TitleBackgroundColor = sourceLayout.TitleBackgroundColor,
        };

        return new EntityViewModel(copy, layout);
    }

    /// <summary>指定エンティティのみを選択状態にし、他の選択をすべて解除する</summary>
    private void SelectSingleEntity(EntityViewModel entity)
    {
        foreach (var currentEntity in Entities)
        {
            currentEntity.IsSelected = (currentEntity == entity);
        }

        foreach (var relationship in Relationships)
        {
            relationship.IsSelected = false;
        }

        SelectedEntity = entity;
        SelectedRelationship = null;
    }

    /// <summary>QuickER が付けるテーブル名（使えなければ番号を付ける）</summary>
    private const string DefaultTableName = "NewTable";

    /// <summary>QuickER が付ける列の名前（使えなければ番号を付ける）</summary>
    private const string DefaultColumnName = "NewColumn";

    /// <summary>新しい表に名前を付けて、断る理由を求める</summary>
    private static NameInputRefusal? FindRefusalInNewTable(
        ErDiagram diagram,
        Entity table,
        string name
    )
    {
        table.TableName = name;
        return NameInputRules.FindForNewTable(diagram, table);
    }

    /// <summary>新しい列に名前を付けて、断る理由を求める</summary>
    private static NameInputRefusal? FindRefusalInNewColumn(
        ErDiagram diagram,
        Guid tableId,
        Column column,
        string name
    )
    {
        column.Name = name;
        return NameInputRules.FindForNewColumn(diagram, tableId, column);
    }

    /// <summary>QuickER が付ける名前のうち、名前の入力の判定が受け付ける最初のもの（番号なし・2・3…の順）</summary>
    /// <param name="stem">番号の無い名前</param>
    /// <param name="findRefusal">名前を断る理由を返す関数</param>
    /// <remarks>
    /// どんな図でも止まる。番号を付けた名前は、文字・長さ・前置きの理由では断られず、判定はこの名前が関わるぶつかりだけを返す。
    /// ぶつかる相手（図の名前と生成コードの固定の名前）は有限個なので、番号を増やせばいつか無くなる。
    /// </remarks>
    private static string FirstAcceptedName(
        string stem,
        Func<string, NameInputRefusal?> findRefusal
    )
    {
        for (var number = 1; ; number++)
        {
            var name = number == 1 ? stem : $"{stem}{number}";

            if (findRefusal(name) is null)
            {
                return name;
            }
        }
    }

    // ---------------- ターゲット DBMS 切替 ----------------

    /// <summary>プロバイダ名から現在方言を解決する。未知の名前は SQL Server へフォールバックする</summary>
    /// <param name="dbms">解決するプロバイダ識別名</param>
    /// <param name="warnOnFallback"><c>true</c> かつ未知の名前だった場合に一度だけ警告を表示する</param>
    private IDatabaseProvider ResolveProvider(string dbms, bool warnOnFallback)
    {
        if (_providers.TryGet(dbms, out var provider))
        {
            return provider;
        }

        // 未知の方言は SQL Server として扱い、初回のみ警告を表示する
        if (warnOnFallback && !_fallbackWarningShown)
        {
            _fallbackWarningShown = true;
            _dialogs.ShowInformation(
                string.Format(Strings.Dbms_UnsupportedFallback, dbms),
                Strings.Dbms_Title
            );
        }

        return _providers.Get(SqlServerProvider.ProviderName);
    }

    /// <summary>読込・取込時に図の TargetDbms を現在方言へ反映する（型変換は行わない）</summary>
    /// <remarks>ファイル・DB から与えられた方言をそのまま採用し、UI の型候補・既定型を追随させる。</remarks>
    private void SetCurrentProviderFromDbms(string dbms)
    {
        _currentProvider = ResolveProvider(dbms, warnOnFallback: true);
        RaiseProviderChanged();
    }

    /// <summary>方言変更に伴う派生プロパティの変更通知をまとめて発行する</summary>
    private void RaiseProviderChanged()
    {
        // 方言が確定した以上、暫定表示は用済み（以降 SelectedProvider は確定値を返す）
        _pendingProvider = null;

        OnPropertyChanged(nameof(CurrentProvider));
        OnPropertyChanged(nameof(SelectedProvider));
        OnPropertyChanged(nameof(AvailableDataTypes));

        // 一意制約の合成名のプレビューは対象 DBMS の上限で縮めるので、方言が変われば表示し直す
        OnUniqueConstraintNamesMayHaveChanged();

        // フィーチャーモジュール（DB 同期ボタンの活性・ツールチップ再評価など）へ方言切替を通知する
        TargetDbmsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 現在の図のターゲット DBMS を切り替える。既存カラムの型をピボット変換し、
    /// 「TargetDbms 変更＋変換対象カラムの型変更」を単一の Undo 単位として適用する。
    /// 変換できないカラム・NOT NULL 解除を伴うカラムがあるときは、適用前に内容を提示して続行確認を取る
    /// </summary>
    /// <param name="target">切替先のプロバイダ</param>
    private void ChangeTargetDbms(IDatabaseProvider target)
    {
        // 同一方言なら何もしない
        if (ReferenceEquals(target, _currentProvider))
        {
            ClearPendingProvider();
            return;
        }

        // 計画を作る前の図の世代（確認の後で比べる）
        var revision = DiagramRevision;
        var from = _currentProvider;
        var plan = DiagramTypeConverter.CreatePlan(
            ToDiagramModel(),
            from.TypeCatalog,
            target.TypeCatalog
        );

        // 変換対象カラムの ViewModel を ID で引けるよう索引化する
        var columnsById = Entities
            .SelectMany(entity => entity.Columns)
            .ToDictionary(column => column.Id);

        // NOT NULL を解除するカラム（行バージョン列が行バージョンを持たない方言のただの列へ落ちる場合）を集める。
        // 主キー列は除外する＝ColumnViewModel が主キー列の IsNullable を握り潰すため、
        // 実際には NOT NULL が落ちない（変換計画側も主キーを除外するので二重の防御）
        var nullable = plan
            .Converted.Where(c =>
                c.MakeNullable
                && columnsById.TryGetValue(c.ColumnId, out var column)
                && !column.IsPrimaryKey
            )
            .ToList();

        // 桁の上限を付けて変換するカラム（精度の上限なしの整数を、精度を書かないと表せない方言へ変換する場合）を集める。
        // 変換後の列はその桁を超える値を持てないので、型の変換に成功しても確認で名指しする
        var precisionCapped = plan.Converted.Where(c => c.PrecisionCapped).ToList();

        // 採番の略記（serial など）は採番の無い整数の型へ変換する。変換後の列は DB が値を作らないので、同じ確認で名指しする
        var autoNumberLost = plan.Converted.Where(c => c.AutoNumberLost).ToList();

        // 切替先の方言が受け付けない名前（識別子の長さの上限を超える・表せない文字を含む）も同じ確認で提示する。
        // 名前は変換せずそのまま残る＝切替後に DDL・同期が断る名前を、切り替える前に知らせる
        var rejectedNames = CollectNamesRejectedBy(IdentifierLengthLimits.ForDbms(target.Name));

        // 切替先が DB の採番する列を持てない方言なら、採番の印を外す（印を残すと、生成コードはその列を書かず、
        // 切替先の DDL は普通の列を作るので、値がどこからも書かれない）。持てるかは方言の宣言が決める
        var identityMarks = IdentityColumnMarks.CanBeHeldBy(target.Name)
            ? []
            : Entities
                .SelectMany(entity => entity.Columns.Where(column => column.IsIdentity))
                .ToList();

        // 変換できないカラム・桁の上限を付けて変換するカラム・NOT NULL 解除を伴うカラム・切替先が受け付けない名前・
        // 外す採番の印・自動採番の無くなるカラムがあるときは、
        // 適用前に内容を提示して OK / キャンセルを選ばせる（クリーンに変換できる切替は従来どおり無確認で適用する）
        if (
            (
                plan.Unconverted.Count > 0
                || precisionCapped.Count > 0
                || nullable.Count > 0
                || rejectedNames.Count > 0
                || identityMarks.Count > 0
                || autoNumberLost.Count > 0
            )
            && !ConfirmTypeConversion(
                target,
                plan.Unconverted,
                precisionCapped,
                nullable,
                rejectedNames,
                identityMarks,
                autoNumberLost
            )
        )
        {
            // キャンセル: 図には何も適用しない。暫定値を捨てて ComboBox の表示を現在方言へ戻す
            // （本メソッドはバインディングの外＝uiPost 経由で呼ばれるため同期発行でよい）
            ClearPendingProvider();
            return;
        }

        // 確認の間に図が変わっていたら（確認の入れ子のメッセージループの中で走った外部変更の自動再読込・
        // AI のツールの編集など）、確認の前の図から作った計画を当てずに取りやめる。当てると、置き換わった図では
        // 方言だけが切り替わって列は古い方言の型のまま残り、編集された図では確認していない変換が適用される
        if (DiagramRevision != revision)
        {
            ClearPendingProvider();
            NotifyStatus(Strings.TypeConversion_DiagramChangedDuringConfirm);
            return;
        }

        var command = new ChangeTargetDbmsCommand(
            from,
            target,
            plan.Converted,
            columnsById,
            identityMarks,
            applyProvider: SetProviderInternal
        );

        // 型変更が個別のプロパティ変更履歴として二重登録されないよう追跡を抑止して適用し、
        // 複合コマンドのみを 1 つの Undo 単位として履歴へ積む
        _changeTracker.RunWithoutTracking(command.Execute);
        UndoRedo.Push(command);
    }

    /// <summary>方言切替の型変換内容（未変換カラム・NOT NULL 解除カラム）を適用前に提示し、切替の続行確認を取る</summary>
    /// <remarks>
    /// 2 種類の告知を 1 回の確認へまとめるのは、どちらも「方言を切り替えるとカラムがどう変わるか」という
    /// 同じ話題であり、続けて 2 回モーダルを出すと後から出た方が前の内容を押し流してしまうため。
    /// 提示は要約（導入文・不可逆の注記・続行の問い）＋スクロール可能な詳細領域（一覧）の
    /// <see cref="IDialogService.ConfirmWarningDetails"/> で行い、<b>一覧は畳まず全件</b>載せる
    /// （この画面は実行可否を判断させる確認であり、「…他 N 件」に何が含まれるか確かめられないのは
    /// 判断材料として不十分。標準 MessageBox と違いスクロールするため件数上限も不要）。
    /// 変換に成功するカラムも方言間の往復では元の型へ戻らないことがあるため、その旨の注記を常に添える
    /// （注記自体は確認のトリガーにしない＝方言をまたぐ切替では型の縮退がほぼ必ず起きるため、
    /// トリガーへ含めるとほぼ全ての切替で確認が出て形骸化する）。
    /// 切替は Undo で正確に戻せるが、履歴が消えた後は元の型を復元できないため確認は Warning 水準とする。
    /// </remarks>
    /// <param name="target">切替先のプロバイダ（導入文の表示名に用いる）</param>
    /// <param name="unconverted">変換できないカラム（元の型を保持する）</param>
    /// <param name="precisionCapped">桁の上限を付けて変換するカラム（<see cref="ColumnTypeConversion.PrecisionCapped"/>）</param>
    /// <param name="nullable">NOT NULL を解除するカラム（主キー列は除外済み）</param>
    /// <param name="rejectedNames">切替先の方言が受け付けない名前の行（<see cref="CollectNamesRejectedBy"/>）</param>
    /// <param name="identityMarks">採番の印を外す列（切替先がこの種類の列を持てないとき）</param>
    /// <param name="autoNumberLost">自動採番の無くなるカラム（<see cref="ColumnTypeConversion.AutoNumberLost"/>）</param>
    /// <returns>OK が選択された場合 true</returns>
    private bool ConfirmTypeConversion(
        IDatabaseProvider target,
        IReadOnlyList<ColumnTypeConversion> unconverted,
        IReadOnlyList<ColumnTypeConversion> precisionCapped,
        IReadOnlyList<ColumnTypeConversion> nullable,
        IReadOnlyList<string> rejectedNames,
        IReadOnlyList<ColumnViewModel> identityMarks,
        IReadOnlyList<ColumnTypeConversion> autoNumberLost
    )
    {
        var message = string.Join(
            Environment.NewLine + Environment.NewLine,
            string.Format(Strings.TypeConversion_ConfirmIntro, target.DisplayName),
            Strings.TypeConversion_ConfirmNote,
            Strings.TypeConversion_ConfirmQuestion
        );

        var sections = new List<string>();

        if (unconverted.Count > 0)
        {
            sections.Add(
                string.Format(Strings.TypeConversion_WarningHeader, target.DisplayName)
                    + Environment.NewLine
                    + BuildUnconvertedColumnList(unconverted)
            );
        }

        if (precisionCapped.Count > 0)
        {
            sections.Add(
                string.Format(
                    Strings.TypeConversion_PrecisionCappedHeader,
                    DiagramTypeConverter.CappedPrecision
                )
                    + Environment.NewLine
                    + BuildConvertedColumnList(
                        Strings.TypeConversion_PrecisionCappedLine,
                        precisionCapped
                    )
            );
        }

        if (nullable.Count > 0)
        {
            sections.Add(
                Strings.TypeConversion_NullableWarningHeader
                    + Environment.NewLine
                    + BuildNullableColumnList(nullable)
            );
        }

        if (rejectedNames.Count > 0)
        {
            sections.Add(
                string.Format(Strings.TypeConversion_NameLimitHeader, target.DisplayName)
                    + Environment.NewLine
                    + string.Join(Environment.NewLine, rejectedNames)
            );
        }

        if (identityMarks.Count > 0)
        {
            var tableByColumn = Entities
                .SelectMany(entity => entity.Columns.Select(column => (column, entity.TableName)))
                .ToDictionary(pair => pair.column, pair => pair.TableName);

            sections.Add(
                string.Format(Strings.TypeConversion_IdentityMarkHeader, target.DisplayName)
                    + Environment.NewLine
                    + string.Join(
                        Environment.NewLine,
                        identityMarks.Select(column =>
                            string.Format(
                                Strings.TypeConversion_IdentityMarkLine,
                                tableByColumn[column],
                                column.Name
                            )
                        )
                    )
            );
        }

        if (autoNumberLost.Count > 0)
        {
            sections.Add(
                string.Format(Strings.TypeConversion_AutoNumberLostHeader, target.DisplayName)
                    + Environment.NewLine
                    + BuildConvertedColumnList(
                        Strings.TypeConversion_AutoNumberLostLine,
                        autoNumberLost
                    )
            );
        }

        return _dialogs.ConfirmWarningDetails(
            message,
            string.Join(Environment.NewLine + Environment.NewLine, sections),
            Strings.TypeConversion_ConfirmTitle
        );
    }

    /// <summary>
    /// 図の名前（テーブル名・カラム名・外部キーと一意制約の保存された名前）のうち、<paramref name="limit"/> の方言が受け付けないものを
    /// 場所と理由つきの行にして返す（全件・畳まない）
    /// </summary>
    /// <remarks>
    /// 判定は DDL・同期の入口と同じ <see cref="IdentifierLengthLimit.DescribeViolation"/>。QuickER が付ける既定名は
    /// 生成のときに上限へ収めるので対象外（保存された名前だけ）。
    /// </remarks>
    private IReadOnlyList<string> CollectNamesRejectedBy(IdentifierLengthLimit limit)
    {
        var lines = new List<string>();

        string? Reason(string? name, bool isTable)
        {
            if (string.IsNullOrEmpty(name) || limit.DescribeViolation(name, isTable) is null)
            {
                return null;
            }

            return limit.CanRepresent(name)
                ? string.Format(
                    Strings.TypeConversion_NameLimitTooLong,
                    DescribeIdentifierLimit(limit)
                )
                : Strings.TypeConversion_NameLimitNotRepresentable;
        }

        foreach (var entity in Entities)
        {
            if (Reason(entity.TableName, true) is { } tableReason)
            {
                lines.Add(
                    string.Format(
                        Strings.TypeConversion_NameLimitTableLine,
                        entity.TableName,
                        tableReason
                    )
                );
            }

            foreach (var column in entity.Columns)
            {
                if (Reason(column.Name, false) is { } columnReason)
                {
                    lines.Add(
                        string.Format(
                            Strings.TypeConversion_NameLimitColumnLine,
                            entity.TableName,
                            column.Name,
                            columnReason
                        )
                    );
                }
            }

            foreach (var constraint in entity.UniqueConstraints)
            {
                if (Reason(constraint.Name, false) is { } uniqueReason)
                {
                    lines.Add(
                        string.Format(
                            Strings.TypeConversion_NameLimitUniqueLine,
                            entity.TableName,
                            constraint.Name,
                            uniqueReason
                        )
                    );
                }
            }
        }

        foreach (var relationship in Relationships)
        {
            if (Reason(relationship.ConstraintName, false) is { } foreignKeyReason)
            {
                lines.Add(
                    string.Format(
                        Strings.TypeConversion_NameLimitForeignKeyLine,
                        relationship.ConstraintName,
                        foreignKeyReason
                    )
                );
            }
        }

        return lines;
    }

    /// <summary>Undo コマンドから方言を切り替えるための内部フック（派生通知も発行する）</summary>
    private void SetProviderInternal(IDatabaseProvider provider)
    {
        _currentProvider = provider;
        RaiseProviderChanged();
    }

    /// <summary>変換できないカラムの一覧（本文のみ・見出しは含めない）を整形する（全件・畳まない）</summary>
    /// <remarks>
    /// 見出しは呼び出し側が <see cref="Strings.TypeConversion_WarningHeader"/> を先頭へ連結する。
    /// 提示先はスクロール可能な詳細領域（<see cref="IDialogService.ConfirmWarningDetails"/>）のため、
    /// 件数上限（<c>DialogItemList.Format</c>）は使わない。
    /// </remarks>
    private static string BuildUnconvertedColumnList(
        IReadOnlyList<ColumnTypeConversion> unconverted
    ) =>
        string.Join(
            Environment.NewLine,
            unconverted.Select(c =>
                string.Format(
                    Strings.TypeConversion_ColumnLine,
                    c.TableName,
                    c.ColumnName,
                    c.OldType
                )
            )
        );

    /// <summary>変換の前後の型を並べるカラムの一覧（本文のみ・見出しは含めない）を整形する（全件・畳まない）</summary>
    /// <remarks>
    /// 桁の上限を付けて変換するカラムと、自動採番の無くなるカラムが使う（変換後の型の名前は方言ごとに違う＝<c>decimal</c> /
    /// <c>numeric</c>）。
    /// 全件を畳まない理由は <see cref="BuildUnconvertedColumnList"/> と同じ。
    /// </remarks>
    /// <param name="lineFormat">行の書式（テーブル名・カラム名・変換前の型・変換後の型）</param>
    /// <param name="columns">名指すカラム</param>
    private static string BuildConvertedColumnList(
        string lineFormat,
        IReadOnlyList<ColumnTypeConversion> columns
    ) =>
        string.Join(
            Environment.NewLine,
            columns.Select(c =>
                string.Format(
                    lineFormat,
                    c.TableName,
                    c.ColumnName,
                    c.OldType,
                    c.NewType ?? c.OldType
                )
            )
        );

    /// <summary>NOT NULL を解除するカラムの一覧（本文のみ・見出しは含めない）を整形する（全件・畳まない）</summary>
    /// <remarks>
    /// 表示する型は変換後（新方言）の型。<see cref="ColumnTypeConversion.NewType"/> は
    /// <see cref="DiagramTypeConversionPlan.Converted"/> の要素では常に非 null だが、
    /// 契約上は null 許容のため変換前の型へフォールバックする。
    /// 全件を畳まない理由は <see cref="BuildUnconvertedColumnList"/> と同じ。
    /// </remarks>
    private static string BuildNullableColumnList(IReadOnlyList<ColumnTypeConversion> nullable) =>
        string.Join(
            Environment.NewLine,
            nullable.Select(c =>
                string.Format(
                    Strings.TypeConversion_NullableColumnLine,
                    c.TableName,
                    c.ColumnName,
                    c.NewType ?? c.OldType
                )
            )
        );

    // ---------------- Collection changed handlers ----------------

    /// <summary>エンティティの増減に応じてイベント購読・変更追跡・表示設定の伝播を行う</summary>
    private void OnEntitiesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
        {
            foreach (EntityViewModel entity in e.OldItems)
            {
                DetachEntityViewModel(entity);
            }
        }

        if (e.NewItems is not null)
        {
            foreach (EntityViewModel entity in e.NewItems)
            {
                // 追加されたエンティティへ現在のツールバー表示設定を引き継ぐ
                entity.ShowDescriptionsInDiagram = ShowColumnDescriptionsInDiagram;
                entity.ShowNullabilityInDiagram = ShowNullabilityInDiagram;
                entity.IsCompactView = IsCompactViewInDiagram;
                entity.PropertyChanged += OnEntityPropertyChanged;

                // 名前の書き換えは、名前の入力の判定が断れば受け付けずに戻す。戻したことをステータスバーで知らせる
                entity.NameRefusalSource = FindNameRefusal;
                entity.IdentifierLimitSource = CurrentIdentifierLimit;
                entity.UniqueConstraintNameSource = ResolveUniqueConstraintName;
                entity.NameChangeRejected += OnEntityNameChangeRejected;

                // 一意制約カードのコンボボックス操作は VM 経由で届くため、ここで履歴化の入口へ結ぶ
                entity.UniqueConstraintMemberSelectionEdited +=
                    OnUniqueConstraintMemberSelectionEdited;
                entity.IsDetachedFromDiagram = false;
                entity.Columns.CollectionChanged += OnEntityColumnsChangedForSelection;
                entity.Columns.CollectionChanged += OnEntityColumnsChangedForSearch;
                entity.Columns.CollectionChanged += OnEntityColumnsChangedForQueryReferences;
                _changeTracker.AttachEntity(entity);
            }
        }

        // 一括更新中は再計算を止める（終了時に RefreshAfterBulkDiagramUpdate が 1 回だけ流す）
        if (_bulkDiagramUpdateDepth > 0)
        {
            return;
        }

        OnPropertyChanged(nameof(Entities));
        RefreshCanvasSize();

        // エンティティの増減により関連構成が変わるため、関連ハイライトを再計算する
        UpdateRelatedHighlights();

        // エンティティの増減でミニマップの射影・描画データを作り直す
        RecalculateMiniMap();
    }

    /// <summary>エンティティ 1 件の購読解除と変更追跡の終了を行う</summary>
    /// <remarks>
    /// コレクションからの除去（<c>OldItems</c>）と一括置換（<see cref="ClearDiagramCollections"/>）の
    /// <b>唯一の解除処理</b>。2 箇所へ書き分けると、どちらか一方にだけ購読が足される乖離が静かに起きる
    /// （残った購読は旧 VM のプロパティ変更を生きた Undo スタックへ流し込む）。
    /// </remarks>
    private void DetachEntityViewModel(EntityViewModel entity)
    {
        // 作成中のリレーションの始点が図から外れたら作成モードを解く（削除・Undo・図の一括置換の全経路）。
        // 残すと図に無い VM を始点にリレーションを作れてしまう（線が追従せず、削除済みなら宙に浮いた参照を保存する）
        if (ReferenceEquals(entity, PendingRelationshipSource))
        {
            CancelRelationshipMode();
        }

        entity.PropertyChanged -= OnEntityPropertyChanged;
        entity.NameChangeRejected -= OnEntityNameChangeRejected;
        entity.NameRefusalSource = null;
        entity.IdentifierLimitSource = null;
        entity.UniqueConstraintNameSource = null;
        entity.UniqueConstraintMemberSelectionEdited -= OnUniqueConstraintMemberSelectionEdited;
        entity.IsDetachedFromDiagram = true;
        entity.Columns.CollectionChanged -= OnEntityColumnsChangedForSelection;
        entity.Columns.CollectionChanged -= OnEntityColumnsChangedForSearch;
        entity.Columns.CollectionChanged -= OnEntityColumnsChangedForQueryReferences;
        _changeTracker.DetachEntity(entity);

        // 選択・検索結果は、図に居る要素だけを指す（削除・Undo・図の一括置換の全経路）。
        // 残すと、プロパティパネルが追跡の外れた要素を編集し（履歴にも未保存にもならない）、
        // Redo で同じインスタンスが戻ると記録のない編集ごと現れ、古い検索結果から選んで削除すると
        // Id が同じ生きている表の名前付きクエリまで消える。
        if (SelectedColumn is not null && entity.Columns.Contains(SelectedColumn))
        {
            SelectedColumn = null;
        }

        if (ReferenceEquals(SelectedEntity, entity))
        {
            SelectedEntity = null;
        }

        PruneSearchResults(result => ReferenceEquals(result.Entity, entity));
        RemoveFromDiagramList(entity);
    }

    /// <summary>選択中の列が、所属するエンティティから外れたら選択を解く（列の追加の Undo など）</summary>
    /// <remarks>
    /// 並べ替え（<see cref="NotifyCollectionChangedAction.Move"/>）は列が外れないので何もしない。
    /// 列の削除コマンド自身も選択を解くが、Undo / Redo の経路にはその呼び出しがないため、ここで一元的に扱う。
    /// </remarks>
    private void OnEntityColumnsChangedForSelection(
        object? sender,
        NotifyCollectionChangedEventArgs e
    )
    {
        if (SelectedColumn is null || e.Action == NotifyCollectionChangedAction.Move)
        {
            return;
        }

        // Reset は外れた要素の一覧を持たないので、選択中の列が図のどのテーブルにも無くなったときだけ解く
        // （Reset を起こしたのが別のテーブルの列なら、選択中の列はそのまま）
        var removed =
            e.Action == NotifyCollectionChangedAction.Reset
                ? !Entities.Any(entity => entity.Columns.Contains(SelectedColumn))
                : e.OldItems?.Contains(SelectedColumn) == true;

        if (removed)
        {
            SelectedColumn = null;
        }
    }

    /// <summary>テーブルから外れた列の検索結果を取り除く（列の削除・列の追加の Undo など）</summary>
    /// <remarks>
    /// 並べ替え（<see cref="NotifyCollectionChangedAction.Move"/>）は列が外れないので何もしない。
    /// Reset は外れた要素の一覧を持たないので、列を持つテーブルに居なくなった列の結果を取り除く。
    /// </remarks>
    private void OnEntityColumnsChangedForSearch(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            PruneSearchResults(result =>
                result.Column is not null && !result.Entity.Columns.Contains(result.Column)
            );
        }
        else if (e.Action != NotifyCollectionChangedAction.Move && e.OldItems is { } removed)
        {
            PruneSearchResults(result =>
                result.Column is not null && removed.Contains(result.Column)
            );
        }
    }

    /// <summary>
    /// 列がテーブルから外れたとき、その列を参照する名前付きクエリをステータスバーの一時通知で名指しする
    /// （列の削除・列の追加の Undo・削除の Redo・内蔵チャットのツールの全経路を 1 か所で拾う）
    /// </summary>
    /// <remarks>
    /// <para>
    /// クエリは書き換えない（パラメータ・射影フィールドを消すと契約が変わり、条件から列を外すと意味が変わる）。
    /// 列が Undo で戻れば Id も名前も同じなので参照はそのまま生き返る。判定は MCP のツールと同じ
    /// <see cref="QueryColumnReferences.Find"/>（条件の読み方は名前の変更の追従と共有）。
    /// </para>
    /// <para>
    /// 知らせるのは <see cref="NotifyCollectionChangedAction.Remove"/> だけ。並べ替え（Move）は列が外れず、図の一括置換
    /// （開く・取込・外部変更の自動再読込）はテーブルの VM ごと作り直すので列の Remove を起こさない。テーブルの削除は
    /// 列のコレクションを変えず、クエリもテーブルと一緒に取り除かれる。Undo / Redo も一括更新の中を通るので、
    /// 一括更新中に黙る形にはしない。
    /// </para>
    /// </remarks>
    private void OnEntityColumnsChangedForQueryReferences(
        object? sender,
        NotifyCollectionChangedEventArgs e
    )
    {
        if (e.Action != NotifyCollectionChangedAction.Remove || e.OldItems is null)
        {
            return;
        }

        var entity = Entities.FirstOrDefault(candidate =>
            ReferenceEquals(candidate.Columns, sender)
        );

        if (entity is null)
        {
            return;
        }

        foreach (var column in e.OldItems.OfType<ColumnViewModel>())
        {
            var references = QueryColumnReferences.Find(Queries, entity.Id, column.Id, column.Name);

            if (references.Count > 0)
            {
                // そのテーブルのクエリは名前だけ、型を借りたほかのテーブルのクエリは「テーブル.クエリ」で並べる
                NotifyOperationStatus(
                    string.Format(
                        Strings.Status_RemovedColumnStillReferencedByQueries,
                        column.Name,
                        string.Join(
                            ", ",
                            references.Select(reference =>
                                QueryColumnReferences.QualifiedName(
                                    reference.Query,
                                    reference.Query.EntityId == entity.Id ? null : TableNameOf
                                )
                            )
                        )
                    )
                );
            }
        }
    }

    /// <summary>
    /// テーブルが図から外れたとき、ほかのテーブルの名前付きクエリのうちその列から型を借りるパラメータを持つものを、
    /// ステータスバーの一時通知で名指しする
    /// </summary>
    /// <param name="removed">外したテーブル（一緒に外したテーブルのクエリは取り除いた後に呼ぶ）</param>
    /// <remarks>
    /// <para>
    /// 呼ぶのはテーブルのクエリの退避（<see cref="UndoRedo.EntityQueryRemoval.Remove"/>）だけで、削除・一括削除・削除の
    /// Redo・追加と複製の Undo の全経路がそこを通る。テーブルのコレクションの購読にしないのは、一括削除はテーブルを 1 つずつ
    /// 外すので、外した瞬間には一緒に消えるテーブルのクエリがまだ残っていて、それを名指ししてしまうため。
    /// </para>
    /// <para>
    /// クエリは書き換えない（列の削除と同じ）。テーブルを Undo で戻せば列も同じ Id で戻り、参照は生き返る。判定は MCP の
    /// ツールと同じ <see cref="QueryColumnReferences.FindForRemovedTables"/>。
    /// </para>
    /// <para>
    /// 1 回の呼び出し（1 回の操作）で知らせるのは 1 つの文だけ。ステータスバーは最後の文だけが残るので、一括削除で
    /// 型を借りられたテーブルが 2 つ以上あっても、表ごとに知らせず、借りられたテーブル（外した順）とクエリ（クエリの並び順・
    /// 2 つのテーブルから借りるクエリは 1 回）を 1 つの文に並べる。借りられたテーブルが 1 つなら単数の文。
    /// </para>
    /// </remarks>
    internal void NotifyQueriesBorrowingFromRemovedTables(
        IReadOnlyCollection<EntityViewModel> removed
    )
    {
        var references = QueryColumnReferences.FindForRemovedTables(
            Queries,
            removed.Select(entity => entity.Id).ToHashSet(),
            removed.SelectMany(entity => entity.Columns).Select(column => column.Id).ToHashSet()
        );

        if (references.Count == 0)
        {
            return;
        }

        var borrowedColumnIds = references
            .SelectMany(reference => reference.Query.Parameters)
            .Select(parameter => parameter.SourceColumnId)
            .OfType<Guid>()
            .ToHashSet();
        var borrowedTables = removed
            .Where(entity => entity.Columns.Any(column => borrowedColumnIds.Contains(column.Id)))
            .Select(entity => entity.TableName)
            .ToList();
        var queryNames = string.Join(
            ", ",
            references.Select(reference =>
                QueryColumnReferences.QualifiedName(reference.Query, TableNameOf)
            )
        );

        NotifyOperationStatus(
            borrowedTables.Count == 1
                ? string.Format(
                    Strings.Status_RemovedTableStillReferencedByQueries,
                    borrowedTables[0],
                    queryNames
                )
                : string.Format(
                    Strings.Status_RemovedTablesStillReferencedByQueries,
                    string.Join(", ", borrowedTables.Select(name => $"'{name}'")),
                    queryNames
                )
        );
    }

    /// <summary>
    /// 前回の履歴の世代の時点で使えた名前付きクエリの Include（図を丸ごと置き換えている間は null）
    /// </summary>
    private QueryIncludeSnapshot? _usableIncludes = QueryIncludeSnapshot.Empty;

    /// <summary>前回の履歴の世代の後に出した、操作の中の通知（列・表の削除のクエリの参照）と、その通知の世代</summary>
    private (int StatusGeneration, string Message)? _operationStatus;

    /// <summary>
    /// 操作の中（コマンドの実行・Undo・Redo の途中）でステータスバーへ出す通知。同じ操作で Include が使えなくなるか、
    /// リレーションの名前がぶつかったら、その通知の後ろへ続ける（<see cref="NotifyChangeConsequences"/>）
    /// </summary>
    /// <param name="message">通知の文</param>
    private void NotifyOperationStatus(string message)
    {
        NotifyStatus(message);
        _operationStatus = (_statusGeneration, message);
    }

    /// <summary>
    /// 履歴の世代が進んだとき、その変更で使えなくなった Include と、新しくできたリレーションの名前のぶつかりを、ステータスバーの
    /// 一時通知 1 つで知らせる
    /// </summary>
    /// <remarks>
    /// 1 回の操作で知らせるのは 1 つの文だけ（ステータスバーは最後の文だけが残る）。同じ操作の中で列・表の削除のクエリの参照を
    /// 知らせていれば（<see cref="NotifyOperationStatus"/>）、その文の後ろへ続ける。
    /// </remarks>
    private void NotifyChangeConsequences()
    {
        var operationStatus = _operationStatus;
        _operationStatus = null;
        var diagram = new Lazy<ErDiagram>(ToDiagramModel);
        List<string> messages = [];

        if (DescribeQueryIncludesBrokenByChange(diagram) is { } includes)
        {
            messages.Add(includes);
        }

        messages.AddRange(DescribeRelationshipNameClashesByChange(diagram));

        if (messages.Count == 0)
        {
            return;
        }

        if (operationStatus is { } earlier && earlier.StatusGeneration == _statusGeneration)
        {
            messages.Insert(0, earlier.Message);
        }

        NotifyStatus(string.Join(" ", messages));
    }

    /// <summary>前回の履歴の世代の時点の、リレーションから作る C# の名前のぶつかり（図を丸ごと置き換えている間は null）</summary>
    private RelationshipNameSnapshot? _relationshipNames = RelationshipNameSnapshot.Empty;

    /// <summary><see cref="_relationshipNames"/> を控えた図の、名前とリレーションの指紋</summary>
    private int _relationshipNamesFingerprint;

    /// <summary>前回の履歴の世代の後に新しくできた、リレーションから作る C# の名前のぶつかりの文（無ければ空）</summary>
    /// <remarks>
    /// <para>
    /// リレーションを引く・消す・種類や列ペアを変える操作は断らずに通し、C# の生成がその図を断るようになったことをその場で
    /// 知らせる。入口ごとに数えず、履歴の世代ごとに見る（Undo・Redo でぶつかりが戻ったときも知らせる）。判定は MCP のツールと同じ
    /// <see cref="RelationshipNameNotes"/>。
    /// </para>
    /// <para>名前とリレーションの変わらない編集（メモ・配置など）では、図の判定を流さない。</para>
    /// </remarks>
    private IReadOnlyList<string> DescribeRelationshipNameClashesByChange(Lazy<ErDiagram> diagram)
    {
        if (
            _relationshipNames is not { } before
            || ComputeRelationshipNamesFingerprint() == _relationshipNamesFingerprint
        )
        {
            return [];
        }

        RecaptureRelationshipNames(diagram);

        return RelationshipNameNotes.Describe(
            before,
            _relationshipNames,
            diagram.Value,
            CultureInfo.CurrentUICulture
        );
    }

    /// <summary>リレーションから作る C# の名前のぶつかりを、知らせずに控え直す</summary>
    /// <param name="diagram">今の図（省略すると作る）</param>
    private void RecaptureRelationshipNames(Lazy<ErDiagram>? diagram = null)
    {
        _relationshipNamesFingerprint = ComputeRelationshipNamesFingerprint();
        _relationshipNames =
            Relationships.Count == 0
                ? RelationshipNameSnapshot.Empty
                : RelationshipNameNotes.Capture(diagram?.Value ?? ToDiagramModel());
    }

    /// <summary>リレーションから作る C# の名前を決める値（名前・リレーションの並び・種類・列ペア）の指紋</summary>
    private int ComputeRelationshipNamesFingerprint()
    {
        var hash = new HashCode();

        foreach (var entity in Entities)
        {
            hash.Add(entity.Id);
            hash.Add(entity.TableName);

            foreach (var column in entity.Columns)
            {
                hash.Add(column.Name);
            }
        }

        foreach (var relationship in Relationships)
        {
            hash.Add(relationship.Source.Id);
            hash.Add(relationship.Target.Id);
            hash.Add(relationship.Type);

            foreach (var pair in relationship.ColumnPairs)
            {
                hash.Add(pair.SourceColumnId);
                hash.Add(pair.TargetColumnId);
            }
        }

        return hash.ToHashCode();
    }

    /// <summary>
    /// 前回の履歴の世代の時点で使えた名前付きクエリの Include のうち、使えなくなったものを名指しする文（無ければ null）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 履歴の世代は、コマンドの実行・変更追跡の記録・Undo・Redo・クエリの差し替え（<see cref="ReplaceQueries"/>）の
    /// どれでも進むので、Include を使えなくする編集（リレーション・表の削除、列の削除による列ペアのクリア、種別・列ペアの
    /// 変更、主キーの編集）を入口ごとに数えない。前の図は控えず、前回の時点で使えた Include の集まりだけを持ち回る。
    /// 判定は MCP のツールと同じ <see cref="QueryIncludeBreaks.Find"/>（使えるかは <see cref="QueryIncludeRules.Resolve"/>）。
    /// </para>
    /// <para>
    /// 名指しするのは、今もクエリが持つ Include で、前回は使えて今は使えないものだけ。表と一緒に消えたクエリ・利用者が
    /// 外した Include は数えず、使えるようになった Include（削除の Undo）は知らせない。クエリは書き換えない。
    /// </para>
    /// <para>
    /// 図を丸ごと置き換える間（<see cref="ReplaceDiagram"/>）は
    /// 知らせず、置き換えの終わりに集まりを取り直す。Include を持つクエリが無ければ図のモデルを作らない。
    /// </para>
    /// </remarks>
    private string? DescribeQueryIncludesBrokenByChange(Lazy<ErDiagram> source)
    {
        if (_usableIncludes is null)
        {
            return null;
        }

        if (!Queries.Any(query => query.Includes.Count > 0))
        {
            _usableIncludes = QueryIncludeSnapshot.Empty;
            return null;
        }

        var diagram = source.Value;
        (var breaks, _usableIncludes) = QueryIncludeBreaks.Advance(_usableIncludes, diagram);

        if (breaks.Count == 0)
        {
            return null;
        }

        var tableNameOf = QueryColumnReferences.TableNameLookup(diagram.Entities);

        return string.Format(
            Strings.Status_QueryIncludesNoLongerUsable,
            string.Join(
                ", ",
                breaks.Select(found => QueryIncludeBreaks.QualifiedName(found, tableNameOf))
            )
        );
    }

    /// <summary>今の図で使える名前付きクエリの Include を、知らせずに控え直す（図を丸ごと置き換えた後）</summary>
    private void RecaptureUsableIncludes() =>
        _usableIncludes = Queries.Any(query => query.Includes.Count > 0)
            ? QueryIncludeBreaks.Capture(ToDiagramModel())
            : QueryIncludeSnapshot.Empty;

    /// <summary>図のテーブルの名前（Id のテーブルが図に無ければ null）</summary>
    /// <param name="entityId">テーブルの Id</param>
    internal string? TableNameOf(Guid entityId) =>
        Entities.FirstOrDefault(entity => entity.Id == entityId)?.TableName;

    /// <summary>
    /// 利用者がカラム名を確定したとき、名前付きクエリの条件が改名したカラムを指すようになったことを、ステータスバーの一時通知で知らせる
    /// </summary>
    /// <remarks>Undo / Redo・一括置換では発火しない（<see cref="DiagramChangeTracker.NameEdited"/>）。</remarks>
    /// <param name="target">名前を変えた要素（カラムのほかは知らせることが無い）</param>
    /// <param name="oldName">元の名前</param>
    /// <param name="name">新しい名前</param>
    private void OnNameEdited(object target, string? oldName, string name)
    {
        if (
            target is ColumnViewModel column
            && oldName is not null
            && Entities.FirstOrDefault(entity => entity.Columns.Contains(column)) is { } owner
            && DescribeColumnRename(new ElementRename(owner, column, oldName, name)) is { } message
        )
        {
            NotifyStatus(message);
        }
    }

    /// <summary>カラムの改名で、名前付きクエリの条件が改名したカラムを指すようになったことの文（無ければ null）</summary>
    /// <param name="rename">カラムの改名。条件が追従する前に呼ぶ</param>
    private string? DescribeColumnRename(ElementRename rename)
    {
        var sentences = ConditionNewReferences
            .Find([rename], Queries)
            .Select(DescribeConditionNewReference)
            .ToList();

        return sentences.Count == 0 ? null : string.Join(" ", sentences);
    }

    /// <summary>識別子の長さの上限を、UI 言語で表記する</summary>
    private static string DescribeIdentifierLimit(IdentifierLengthLimit limit) =>
        limit.Unit switch
        {
            IdentifierLengthUnit.Utf16CodeUnits => string.Format(
                Strings.IdentifierLimit_Utf16CodeUnits,
                limit.Max
            ),
            IdentifierLengthUnit.Utf8Bytes => string.Format(
                Strings.IdentifierLimit_Utf8Bytes,
                limit.Max
            ),
            IdentifierLengthUnit.Characters when limit.TableFileNameMax is { } fileMax =>
                string.Format(Strings.IdentifierLimit_CharactersWithTableFile, limit.Max, fileMax),
            IdentifierLengthUnit.Characters => string.Format(
                Strings.IdentifierLimit_Characters,
                limit.Max
            ),
            _ => limit.Describe(),
        };

    /// <summary>
    /// プロパティパネルの名前（テーブル名・列名・一意制約の名前・外部キーの制約名）の書き換えを受け付けなかったことを、
    /// ステータスバーの一時通知で知らせる
    /// </summary>
    private void OnEntityNameChangeRejected(object? sender, NameChangeRejectedEventArgs e)
    {
        var reason = NameInputMessages.Describe(e.Refusal, CultureInfo.CurrentUICulture);

        NotifyStatus(
            e.IsConstraintName ? string.Format(Strings.Status_ConstraintNameRefused, reason)
            : e.TableName is null ? string.Format(Strings.Status_TableNameRefused, reason)
            : string.Format(Strings.Status_ColumnNameRefused, reason, e.TableName, e.CurrentName)
        );
    }

    /// <summary>図の要素（テーブル・列・一意制約・リレーション）の新しい名前を断る理由（受け付けるなら <c>null</c>。ツールと同じ判定）</summary>
    /// <param name="elementId">名前を変える要素の Id</param>
    /// <param name="newName">新しい名前</param>
    private NameInputRefusal? FindNameRefusal(Guid elementId, string newName) =>
        NameInputRules.FindForRename(ToDiagramModel(), elementId, newName);

    /// <summary>リレーション 1 件の購読解除と変更追跡の終了を行う</summary>
    /// <remarks>
    /// 端点購読を解除しないと、削除済み VM が生きたエンティティのイベントから参照され続け、
    /// エンティティ移動のたびに孤児リレーションの幾何再計算・通知が走り続ける。
    /// 解除処理を 1 箇所に閉じる理由は <see cref="DetachEntityViewModel"/> と同じ。
    /// </remarks>
    private void DetachRelationshipViewModel(RelationshipViewModel relationship)
    {
        relationship.Detach();
        relationship.ColumnPairSelectionEdited -= OnRelationshipColumnPairSelectionEdited;
        relationship.PropertyChanged -= OnRelationshipLogicalChanged;
        relationship.NameRefusalSource = null;
        relationship.NameChangeRejected -= OnEntityNameChangeRejected;
        _changeTracker.DetachRelationship(relationship);

        // 選択は図に居る要素だけを指す（理由は DetachEntityViewModel と同じ）
        if (ReferenceEquals(SelectedRelationship, relationship))
        {
            SelectedRelationship = null;
        }

        RemoveFromDiagramList(relationship);
    }

    /// <summary>エンティティ・リレーションを空にし、外れた全要素の購読解除・変更追跡の終了を行う</summary>
    /// <remarks>
    /// <para>
    /// <c>ObservableCollection.Clear()</c> は Reset 通知で <c>OldItems</c> を持たないため、
    /// <c>CollectionChanged</c> 側の自動解除が<b>エンティティ・リレーションとも一切効かない</b>。
    /// 解除が漏れると <see cref="DiagramChangeTracker"/> のスナップショット辞書へ旧要素が残り続け
    /// （開く・取込・外部変更の自動再読込のたびに図 1 枚分ずつ単調増加）、生き残った購読経由で
    /// 旧 VM の変更が現在の Undo スタックへ幽霊コマンドを積む（＝クリーンな文書が無操作でダーティ化する）。
    /// </para>
    /// <para>
    /// <b>解除はクリアの「後」で行う。</b>先に解除すると、<c>Relationships.Clear()</c> が誘発する
    /// <see cref="ApplyRelationshipColumnRules"/> が <see cref="DiagramChangeTracker.RunWithoutTracking"/>
    /// を通り、その後始末（全要素のスナップショット再取得）が<b>まだコレクションに残っている旧要素</b>を
    /// 拾い直してしまう（＝解除したはずの追跡が復活する）。そのため現在の要素を退避してから
    /// クリアし、空になった後に退避分を解除する。
    /// </para>
    /// <para>
    /// 図を丸ごと入れ替える全経路（新規・開く・取込・DB 取込・AI 生成・外部変更の再読込）は
    /// <c>ReplaceDiagram</c> を通り、自前の <c>Clear()</c> ではなくこれを呼ぶ。
    /// </para>
    /// </remarks>
    internal void ClearDiagramCollections()
    {
        var relationships = Relationships.ToList();
        var entities = Entities.ToList();

        Relationships.Clear();
        Entities.Clear();

        foreach (var relationship in relationships)
        {
            DetachRelationshipViewModel(relationship);
        }

        foreach (var entity in entities)
        {
            DetachEntityViewModel(entity);
        }
    }

    /// <summary>図の要素をまとめて入れ替える処理を実行し、要素ごとの再計算を終了時の 1 回へまとめる</summary>
    /// <param name="action">エンティティ・リレーションのコレクションを入れ替える処理</param>
    /// <remarks>
    /// <para>
    /// 実行中はコレクション変更ハンドラの後段（列ルールの再適用・関連ハイライト・ミニマップ・キャンバスサイズ・
    /// 変更通知）を止め、最外側の終了時に 1 回だけ流す。止めないとリレーションを 1 本足すたびに全列のルールを
    /// 付け直すことになり、開く・取込・外部変更の自動再読込の時間がリレーション数×要素数で伸びる。
    /// 購読の着脱と変更追跡の着脱は止めない（要素ごとに必要）。
    /// </para>
    /// <para>
    /// 図を丸ごと入れ替える経路（<see cref="ReplaceDiagram"/>）が使う。
    /// </para>
    /// </remarks>
    internal void RunBulkDiagramUpdate(Action action)
    {
        _bulkDiagramUpdateDepth++;

        try
        {
            action();
        }
        finally
        {
            _bulkDiagramUpdateDepth--;

            if (_bulkDiagramUpdateDepth == 0)
            {
                RefreshAfterBulkDiagramUpdate();
            }
        }
    }

    /// <summary>同じ 2 表の間のリレーション（自己参照はその表の自己参照）に、図の並びの順の番号と本数と基準との向きを振り直す</summary>
    /// <remarks>
    /// <para>
    /// 組は 2 表の Id の組（向きを問わない）で作る。組の基準は図の並びで最初のリレーションで、
    /// その起点（親）と起点が違うリレーションを「基準と逆向き」とする（自己参照は起点と終点が同じなので逆にならない）。
    /// 番号・本数・向きのどれかが変わったリレーションだけが幾何を計算し直す（<see cref="RelationshipViewModel.SetLane"/>）。
    /// </para>
    /// <para>
    /// 基準のリレーションを消すと、次のリレーションが基準になる。残りの番号か本数も必ず変わるので、
    /// どのみち組の全部の線が置き直される。削除の Undo は元の位置へ戻すので、基準も元に戻る。
    /// </para>
    /// <para>
    /// 呼ぶのはリレーションの増減の後（<see cref="OnRelationshipsCollectionChanged"/>）と一括更新の終わり
    /// （<see cref="RefreshAfterBulkDiagramUpdate"/>）の 2 か所だけ。Undo / Redo・一括置換は一括更新の中を通るので終わりで拾う。
    /// どちらかを外すと、作成・削除・Undo の後に線が重なったまま残る。
    /// </para>
    /// </remarks>
    private void RenumberRelationshipLanes()
    {
        var groups = new Dictionary<(Guid, Guid), List<RelationshipViewModel>>();

        foreach (var relationship in Relationships)
        {
            var sourceId = relationship.Source.Id;
            var targetId = relationship.Target.Id;
            var key =
                sourceId.CompareTo(targetId) <= 0 ? (sourceId, targetId) : (targetId, sourceId);

            if (!groups.TryGetValue(key, out var group))
            {
                group = [];
                groups.Add(key, group);
            }

            group.Add(relationship);
        }

        foreach (var group in groups.Values)
        {
            var baseParentId = group[0].Source.Id;

            for (var index = 0; index < group.Count; index++)
            {
                group[index].SetLane(index, group.Count, group[index].Source.Id != baseParentId);
            }
        }
    }

    /// <summary>一括更新で止めていたコレクション変更の後段処理を 1 回だけ流す</summary>
    private void RefreshAfterBulkDiagramUpdate()
    {
        RenumberRelationshipLanes();
        ApplyRelationshipColumnRulesCore();
        OnPropertyChanged(nameof(Entities));
        OnPropertyChanged(nameof(Relationships));
        RefreshCanvasSizeCore();
        UpdateRelatedHighlights();
        RecalculateMiniMap();
        RefreshSearchAfterBulkDiagramUpdate();
        RefreshDiagramListAfterBulkDiagramUpdate();
    }

    /// <summary>位置・大きさの変更による再計算（キャンバスサイズ・ミニマップ）を、範囲の終わりの 1 回へまとめて実行する</summary>
    /// <param name="action">位置・大きさを変える処理</param>
    /// <remarks>
    /// <para>
    /// ドラッグの 1 回の移動のように、要素の出入りを伴わず何度も繰り返す操作のための軽い範囲。
    /// <see cref="RunBulkDiagramUpdate"/> は列ルールの適用と追跡の取り直しまで行うので、マウスの移動のたびには重すぎる。
    /// </para>
    /// <para>
    /// 範囲は try / finally で必ず閉じる（深さが残ると、以後キャンバスとミニマップが更新されなくなる）。
    /// </para>
    /// </remarks>
    internal void RunDeferringLayoutRefresh(Action action)
    {
        _layoutRefreshDeferDepth++;

        try
        {
            action();
        }
        finally
        {
            _layoutRefreshDeferDepth--;

            if (_layoutRefreshDeferDepth == 0 && _layoutRefreshPending)
            {
                _layoutRefreshPending = false;

                // 一括更新の中なら、その終わりがまとめて作り直す
                if (_bulkDiagramUpdateDepth == 0)
                {
                    RefreshCanvasSizeCore();
                    RecalculateMiniMap();
                }
            }
        }
    }

    /// <summary>一意制約カードの構成列行で列が選び直されたときに、Undo 可能な差し替えとして確定させる</summary>
    private void OnUniqueConstraintMemberSelectionEdited(
        object? sender,
        UniqueConstraintMemberViewModel member
    ) => SetUniqueConstraintMemberCommand.Execute(member);

    /// <summary>リレーションの列ペア行で列が選び直されたときに、Undo 可能な差し替えとして確定させる</summary>
    private void OnRelationshipColumnPairSelectionEdited(
        object? sender,
        RelationshipColumnPairViewModel row
    ) => SetRelationshipColumnPairCommand.Execute(row);

    /// <summary>エンティティの位置・サイズ変更に追従してキャンバスサイズを更新する</summary>
    private void OnEntityPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (
            e.PropertyName
            is nameof(EntityViewModel.X)
                or nameof(EntityViewModel.Y)
                or nameof(EntityViewModel.Width)
                or nameof(EntityViewModel.DisplayHeight)
        )
        {
            // 一括更新の中は、その終わりがまとめて作り直す
            if (_bulkDiagramUpdateDepth > 0)
            {
                return;
            }

            // 後回しの範囲の中は、範囲の終わりに 1 回だけ作り直す
            if (_layoutRefreshDeferDepth > 0)
            {
                _layoutRefreshPending = true;

                return;
            }

            RefreshCanvasSizeCore();

            // エンティティの移動・サイズ変更でミニマップの射影・描画データを作り直す
            RecalculateMiniMap();
        }
        else if (e.PropertyName == nameof(EntityViewModel.TitleBackgroundColor))
        {
            // ミニマップはタイトルの色で矩形を塗る（位置・大きさは変わらないのでキャンバスサイズはそのまま）
            if (_bulkDiagramUpdateDepth > 0)
            {
                return;
            }

            if (_layoutRefreshDeferDepth > 0)
            {
                _layoutRefreshPending = true;

                return;
            }

            RecalculateMiniMap();
        }
    }

    /// <summary>リレーションの増減に応じて端点購読・変更追跡を切り替え、カラムの PK/FK ルールを再適用する</summary>
    /// <remarks>
    /// <c>ObservableCollection.Clear()</c> は Reset 通知で <c>OldItems</c> を持たないため、
    /// 一括置換の経路（<see cref="ReplaceDiagram"/>）は素の Clear ではなく
    /// <see cref="ClearDiagramCollections"/> を呼ぶ（購読解除の取りこぼしを防ぐ）。
    /// </remarks>
    private void OnRelationshipsCollectionChanged(
        object? sender,
        NotifyCollectionChangedEventArgs e
    )
    {
        if (e.OldItems is not null)
        {
            foreach (RelationshipViewModel relationship in e.OldItems)
            {
                DetachRelationshipViewModel(relationship);
            }
        }

        if (e.NewItems is not null)
        {
            foreach (RelationshipViewModel relationship in e.NewItems)
            {
                // 図へ復帰したリレーションの端点購読を張り直す（Undo による削除取り消し・取込の Redo など）
                // 生成直後の VM は購読済みのため、この呼び出しは何もしない（二重購読ガード）
                relationship.Attach();

                // 列ペア行のコンボボックス操作は VM 経由で届くため、ここで履歴化の入口へ結ぶ
                // 制約名の書き換えも、名前の入力の判定が断れば受け付けずに戻す。戻したことをステータスバーで知らせる
                relationship.NameRefusalSource = FindNameRefusal;
                relationship.NameChangeRejected += OnEntityNameChangeRejected;
                relationship.ColumnPairSelectionEdited += OnRelationshipColumnPairSelectionEdited;
                relationship.PropertyChanged += OnRelationshipLogicalChanged;
                _changeTracker.AttachRelationship(relationship);
            }
        }

        // 一括更新中は再計算を止める（終了時に RefreshAfterBulkDiagramUpdate が 1 回だけ流す）
        if (_bulkDiagramUpdateDepth > 0)
        {
            return;
        }

        RenumberRelationshipLanes();
        ApplyRelationshipColumnRules();
        OnPropertyChanged(nameof(Relationships));

        // リレーションの増減により関連構成が変わるため、関連ハイライトを再計算する
        UpdateRelatedHighlights();

        // リレーションの増減でミニマップの線データを作り直す
        RecalculateMiniMap();
    }
}
