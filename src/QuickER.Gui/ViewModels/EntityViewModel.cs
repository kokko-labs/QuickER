using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using QuickER.Dialects;
using QuickER.Documents;
using QuickER.Model;
using QuickER.Services;

namespace QuickER.ViewModels;

/// <summary>エンティティの表示・ドラッグ・選択をビューへ仲介する ViewModel</summary>
public partial class EntityViewModel : ObservableObject
{
    /// <summary>モデルと同一の識別子</summary>
    public Guid Id { get; }

    /// <summary>テーブル名の実体フィールド</summary>
    private string _tableName;

    /// <summary>テーブル名（前後の空白を除いた形で保持する）</summary>
    /// <remarks>
    /// 置けない名前（<see cref="NameRefusals.Find"/>）へ変えるときと、図の中にすでに同じ名前
    /// （<see cref="SchemaNames.AreSame"/> の規則）のテーブルがあるときは、書き換えを受け付けず
    /// 入力欄へ元の名前を戻し、<see cref="NameChangeRejected"/> で知らせる（変更履歴にも残らない）。
    /// 重複を調べるのは <see cref="NameScope"/> が設定されているとき（図に載っているとき）だけ。
    /// 元に戻す・やり直すは <see cref="ApplyTableName"/> を使い、検査を通さない（履歴の往復は検査の対象外）。
    /// </remarks>
    public string TableName
    {
        get => _tableName;
        set
        {
            var stored = SchemaNames.ToStoredForm(value);

            if (
                !string.Equals(stored, _tableName, StringComparison.Ordinal)
                && NameRefusals.Find(_tableName, stored, isTable: true) is { } refusal
            )
            {
                NameChangeRejected?.Invoke(
                    this,
                    NameChangeRejectedEventArgs.ForRefusal(stored, _tableName, refusal)
                );
                OnPropertyChanged();

                return;
            }

            if (
                NameScope?.FirstOrDefault(other =>
                    !ReferenceEquals(other, this) && SchemaNames.AreSame(other.TableName, stored)
                ) is
                { } clash
            )
            {
                NameChangeRejected?.Invoke(
                    this,
                    new NameChangeRejectedEventArgs(stored, clash.TableName, null)
                );
                OnPropertyChanged();

                return;
            }

            ApplyTableName(
                stored,
                notifyAlways: !string.Equals(stored, value, StringComparison.Ordinal)
            );
        }
    }

    /// <summary>テーブル名を検査なしで書き換える（元に戻す・やり直すの適用用）</summary>
    /// <param name="name">前後の空白を除いたテーブル名</param>
    /// <param name="notifyAlways">値が変わらなくても入力欄へ通知する（入力された空白を取り除いた形へ戻すため）</param>
    internal void ApplyTableName(string name, bool notifyAlways = false)
    {
        if (SetProperty(ref _tableName, name, nameof(TableName)))
        {
            NotifyUniqueConstraintNames();
        }
        else if (notifyAlways)
        {
            OnPropertyChanged(nameof(TableName));
        }
    }

    /// <summary>テーブル名を検査するときの重複の相手（図に載っているエンティティの一覧。載っていなければ <c>null</c>＝検査しない）</summary>
    internal IReadOnlyCollection<EntityViewModel>? NameScope { get; set; }

    /// <summary>
    /// 図の対象 DBMS の識別子の長さの上限を返す関数（一意制約の合成名のプレビューを DDL と同じ名前にする。
    /// 図に載っていなければ <c>null</c>＝上限なしで表示する）
    /// </summary>
    internal Func<IdentifierLengthLimit>? IdentifierLimitSource { get; set; }

    /// <summary>図の対象 DBMS の識別子の長さの上限（図に載っていなければ上限なし）</summary>
    internal IdentifierLengthLimit IdentifierLimit =>
        IdentifierLimitSource?.Invoke() ?? IdentifierLengthLimit.Unlimited;

    /// <summary>
    /// 一意制約の DDL 上の名前を図全体で決める関数（<see cref="MainViewModel"/> が図へ載せるときに渡す。
    /// 図に載っていなければ <c>null</c>＝この表だけを範囲にして決める）
    /// </summary>
    internal Func<UniqueConstraintViewModel, string?>? UniqueConstraintNameSource { get; set; }

    /// <summary>
    /// 一意制約の DDL 上の名前（名前の無い制約の合成名がほかの制約とぶつかれば番号つき＝
    /// <see cref="ConstraintNames.ResolveUniqueConstraintNames"/>）
    /// </summary>
    /// <returns>構成列を解決できない制約は <c>null</c></returns>
    internal string? ResolveUniqueConstraintName(UniqueConstraintViewModel constraint)
    {
        if (UniqueConstraintNameSource is not null)
        {
            return UniqueConstraintNameSource(constraint);
        }

        // 図に載っていない（VM 単体の利用）: この表だけを範囲にして決める
        var index = UniqueConstraints.IndexOf(constraint);

        if (index < 0)
        {
            return null;
        }

        var model = ToModel();
        var names = ConstraintNames.ResolveUniqueConstraintNames([model], [], IdentifierLimit);
        return names.TryGetValue(model.UniqueConstraints[index], out var name) ? name : null;
    }

    /// <summary>図が変わったとき・対象 DBMS が変わったとき、一意制約の名前のプレビューを更新する</summary>
    internal void NotifyUniqueConstraintNamesChanged() => NotifyUniqueConstraintNames();

    /// <summary>
    /// 一意制約へ付けようとする名前（第 1 引数）が、図の中のほかの制約名とぶつかるかを返す関数（第 2 引数は名前を付け替える
    /// 一意制約の Id。<see cref="MainViewModel"/> が図へ載せるときに渡す。図に載っていなければ <c>null</c>＝検査しない）
    /// </summary>
    internal Func<string, Guid, bool>? UniqueConstraintNameTaken { get; set; }

    /// <summary>一意制約へ付けようとする名前が、図の中のほかの制約名とぶつかるか（図に載っていなければ偽）</summary>
    internal bool IsUniqueConstraintNameTaken(string name, Guid constraintId) =>
        UniqueConstraintNameTaken?.Invoke(name, constraintId) ?? false;

    /// <summary>
    /// テーブル名・列名・一意制約の名前の書き換えを、重複のため受け付けなかったときに発火する（所有者がステータスバーで利用者へ知らせる）
    /// </summary>
    internal event EventHandler<NameChangeRejectedEventArgs>? NameChangeRejected;

    /// <summary>一意制約の名前の書き換えが拒否されたことを、そのまま転送する</summary>
    private void OnUniqueConstraintNameChangeRejected(
        object? sender,
        NameChangeRejectedEventArgs e
    ) => NameChangeRejected?.Invoke(this, e);

    /// <summary>列の名前の書き換えが拒否されたことを、このテーブル名を添えて転送する</summary>
    private void OnColumnNameChangeRejected(object? sender, NameChangeRejectedEventArgs e) =>
        NameChangeRejected?.Invoke(this, e.InTable(TableName));

    /// <summary>キャンバス上の X 座標 (px)（ドラッグで更新する）</summary>
    [ObservableProperty]
    private double _x;

    /// <summary>キャンバス上の Y 座標 (px)（ドラッグで更新する）</summary>
    [ObservableProperty]
    private double _y;

    /// <summary>カードの横幅 (px)</summary>
    [ObservableProperty]
    private double _width;

    /// <summary>ER 図上で説明表示を行うかどうかの実体フィールド</summary>
    private bool _showDescriptionsInDiagram;

    /// <summary>ER 図上で NULL 許容表示を行うかどうかの実体フィールド</summary>
    private bool _showNullabilityInDiagram;

    /// <summary>ER 図上で簡易表示（PK/FK カラムのみ）を行うかどうかの実体フィールド</summary>
    private bool _isCompactView;

    /// <summary>メモ（プロパティパネルで編集する）</summary>
    [ObservableProperty]
    private string _memo;

    /// <summary>テーブルの説明（SQL Server の拡張プロパティ <c>MS_Description</c> と同期する）</summary>
    [ObservableProperty]
    private string _description;

    /// <summary>双方向同期の対象にしないテーブルか（<see cref="Entity.ExcludeFromSync"/> を往復する）</summary>
    /// <remarks>
    /// 変更は <c>DiagramChangeTracker</c> が単独の 1 履歴として追跡する（連動して変わる値は無い）。カードの見た目は変えない。
    /// </remarks>
    [ObservableProperty]
    private bool _excludeFromSync;

    /// <summary>タイトル帯背景色の実体フィールド</summary>
    private string _titleBackgroundColor = EntityLayout.DefaultTitleBackgroundColor;

    /// <summary>選択中かどうか（枠線スタイルの切り替えに用いる）</summary>
    [ObservableProperty]
    private bool _isSelected;

    /// <summary>関連ハイライトで減光表示するかどうか（選択状態から導出する純粋な表示状態）</summary>
    /// <remarks>
    /// 他要素の選択によって関連から外れた際に不透明度を下げるためのフラグ
    /// 選択状態から <see cref="MainViewModel"/> が再計算して設定するため、Undo 履歴・保存対象には含めない。
    /// </remarks>
    [ObservableProperty]
    private bool _isDimmed;

    /// <summary>このエンティティに含まれるカラム一覧</summary>
    public ObservableCollection<ColumnViewModel> Columns { get; }

    /// <summary>このエンティティに定義された一意制約（<c>UNIQUE</c>）の一覧</summary>
    /// <remarks>
    /// 主キーは <see cref="ColumnViewModel.IsPrimaryKey"/> が表現するためここには含めない
    /// （モデル <see cref="Entity.UniqueConstraints"/> と同じ規約）。
    /// </remarks>
    public ObservableCollection<UniqueConstraintViewModel> UniqueConstraints { get; }

    /// <summary>主キー構成列の順序（意味モデル <see cref="Entity.PrimaryKeyColumnIds"/> と同じ順序の正本）</summary>
    /// <remarks>
    /// 膜（どの列が主キーか）の正本は <see cref="ColumnViewModel.IsPrimaryKey"/> で、ここは順序の上書き情報。
    /// 差し替えは <see cref="SetPrimaryKeyColumnIds"/>（Undo コマンドからの唯一の適用点）が行う。
    /// 列削除・主キー切替に合わせた掃除は行わない（読み手が
    /// <see cref="Entity.GetPrimaryKeyColumnsInOrder"/> で解決不能な ID・非主キー列を無視するため）。
    /// </remarks>
    private readonly List<Guid> _primaryKeyColumnIds;

    /// <summary>主キー構成列の順序（宣言順。読み手の <see cref="GetPrimaryKeyColumnsInOrder"/> が第 1 キーに使う）</summary>
    internal IReadOnlyList<Guid> PrimaryKeyColumnIds => _primaryKeyColumnIds;

    /// <summary>主キーの構成・並びを丸ごと差し替える（Undo コマンドからの適用点）</summary>
    /// <param name="columnIds">新しい主キー構成列の Guid（実効順）</param>
    /// <remarks>
    /// 膜（<see cref="ColumnViewModel.IsPrimaryKey"/>）は呼び出し側が別途設定する。ここが受け持つのは順序だけ。
    /// 引数は消去より先に確定させる（<see cref="PrimaryKeyColumnIds"/> は内部リストを直接返すため、
    /// それ自身が渡されると消去後に読む形になり空になる）。
    /// </remarks>
    internal void SetPrimaryKeyColumnIds(IEnumerable<Guid> columnIds)
    {
        var ids = columnIds.ToList();

        _primaryKeyColumnIds.Clear();
        _primaryKeyColumnIds.AddRange(ids);

        NotifyPrimaryKeyOrderChanged();
    }

    /// <summary>主キー構成列を実効順（DDL の <c>PRIMARY KEY</c> 句へ出力する並び）で取り出す</summary>
    /// <returns><see cref="ColumnViewModel.IsPrimaryKey"/> が <c>true</c> の列を実効順に並べたリスト</returns>
    /// <remarks>
    /// 意味モデル側の <see cref="Entity.GetPrimaryKeyColumnsInOrder"/> と同一の merge 規則
    /// （保持中の順序リスト内の位置を第 1 キー、表示順を第 2 キーとする安定ソート）で並べる。
    /// 一方だけを変えると図の見え方と DDL の並びが静かに食い違うため、規則を変えるときは両方を直す。
    /// </remarks>
    internal List<ColumnViewModel> GetPrimaryKeyColumnsInOrder()
    {
        // 列 ID → 順序リスト内の位置。重複 ID は先勝ち（先に現れた位置を採る）
        var orderById = new Dictionary<Guid, int>(_primaryKeyColumnIds.Count);

        for (var i = 0; i < _primaryKeyColumnIds.Count; i++)
        {
            orderById.TryAdd(_primaryKeyColumnIds[i], i);
        }

        return Columns
            .Where(c => c.IsPrimaryKey)
            .OrderBy(c => orderById.TryGetValue(c.Id, out var index) ? index : int.MaxValue)
            .ToList();
    }

    /// <summary>主キーの実効順が列宣言順と食い違うときに限り、実効順の主キー列名を返す</summary>
    /// <returns>食い違う場合は <see cref="GetPrimaryKeyColumnsInOrder"/> の列名一覧、一致する場合は <c>null</c></returns>
    /// <remarks>意味モデル側の <see cref="Entity.GetReorderedPrimaryKeyColumnNames"/> と同一の判定。</remarks>
    internal List<string>? GetReorderedPrimaryKeyColumnNames()
    {
        var ordered = GetPrimaryKeyColumnsInOrder();
        var declared = Columns.Where(c => c.IsPrimaryKey);

        // 実効順は表示順の安定ソートなので、参照の並びが一致するかどうかだけで食い違いを判定できる
        return ordered.SequenceEqual(declared) ? null : ordered.Select(c => c.Name).ToList();
    }

    /// <summary>主キーが複合（実効主キー列が 2 本以上）かどうか</summary>
    /// <remarks>プロパティパネルの主キー順表示の表示可否に用いる派生プロパティ。</remarks>
    public bool IsCompositePrimaryKey => GetPrimaryKeyColumnsInOrder().Count >= 2;

    /// <summary>主キー構成列の並び替え行（実効順。プロパティパネルの主キーカードが表示・操作する）</summary>
    /// <remarks>正本は膜（<see cref="ColumnViewModel.IsPrimaryKey"/>）＋順序（<see cref="PrimaryKeyColumnIds"/>）で、この行リストはその導出表示。</remarks>
    public ObservableCollection<PrimaryKeyMemberViewModel> PrimaryKeyMembers { get; }

    /// <summary>主キーの構成・並び・列名の変化を主キー順表示へ通知する</summary>
    private void NotifyPrimaryKeyOrderChanged()
    {
        OnPropertyChanged(nameof(IsCompositePrimaryKey));

        // カラム構築中（コンストラクター内）は行リストが未生成のため触らない
        if (PrimaryKeyMembers is not null)
        {
            SyncPrimaryKeyMembers();
        }
    }

    /// <summary>実効順の主キー列一覧に合わせて並び替え行を作り直す</summary>
    /// <remarks>
    /// 行の増減は末尾でのみ吸収し、既存の行インスタンスは使い回す（毎回作り直さない）。
    /// ItemsControl のコンテナ再生成を避け、クリックしたボタンのコンテナを破棄しないことで、
    /// キーボードフォーカスをカード内の有効なボタンに留める（作り直すとフォーカスがカードの外へ失われる）。
    /// 行 i は常に実効順で i 番目の列を指すため、↑ / ↓ ボタンは列でなく位置に紐づく＝
    /// 同じボタンを続けて押すと、押すたびにその時点で当該位置にある列が動く。
    /// </remarks>
    private void SyncPrimaryKeyMembers()
    {
        var columns = GetPrimaryKeyColumnsInOrder();

        while (PrimaryKeyMembers.Count > columns.Count)
        {
            PrimaryKeyMembers.RemoveAt(PrimaryKeyMembers.Count - 1);
        }

        while (PrimaryKeyMembers.Count < columns.Count)
        {
            PrimaryKeyMembers.Add(
                new PrimaryKeyMemberViewModel(this, columns[PrimaryKeyMembers.Count])
            );
        }

        for (var i = 0; i < PrimaryKeyMembers.Count; i++)
        {
            var member = PrimaryKeyMembers[i];
            member.ApplyColumn(columns[i]);
            member.CanMoveUp = i > 0;
            member.CanMoveDown = i < columns.Count - 1;
        }
    }

    /// <summary>配下の一意制約の編集行で、ユーザーが構成列を選び直したときに発火するイベント</summary>
    /// <remarks>Undo 可能なコマンドとして履歴化するのは <see cref="MainViewModel"/> の責務。</remarks>
    internal event EventHandler<UniqueConstraintMemberViewModel>? UniqueConstraintMemberSelectionEdited;

    /// <summary>図（<c>MainViewModel.Entities</c>）から外れているか（外れている間の一意制約の行の書き込みは正本を変えない）</summary>
    /// <remarks>MainViewModel がエンティティを図から外すときに立て、図へ戻すときに下ろす。単独で組み立てた VM は false のまま。</remarks>
    internal bool IsDetachedFromDiagram { get; set; }

    /// <summary>ダイアグラム上の見出し帯に表示する背景色（設定時に正規化する）</summary>
    public string TitleBackgroundColor
    {
        get => _titleBackgroundColor;
        set => SetProperty(ref _titleBackgroundColor, EntityTitleColorPalette.Normalize(value));
    }

    /// <summary>ER 図上で説明表示を行うかどうか（変更時は表示高さキャッシュを無効化する）</summary>
    public bool ShowDescriptionsInDiagram
    {
        get => _showDescriptionsInDiagram;
        set
        {
            if (SetProperty(ref _showDescriptionsInDiagram, value))
            {
                InvalidateDisplayHeight();
            }
        }
    }

    /// <summary>ER 図上で NULL 許容表示を行うかどうか</summary>
    /// <remarks>
    /// 表示の高さの見積もりは NULL 許容の表示を見ない（幅の自動調整だけが見る）ので、高さのキャッシュは捨てない。
    /// 捨てると、切り替えのたびに全テーブルの高さの通知・ミニマップの作り直しが走る。
    /// </remarks>
    public bool ShowNullabilityInDiagram
    {
        get => _showNullabilityInDiagram;
        set => SetProperty(ref _showNullabilityInDiagram, value);
    }

    /// <summary>ER 図上で簡易表示（PK/FK カラムのみ）を行うかどうか（変更時は表示高さキャッシュを無効化する）</summary>
    public bool IsCompactView
    {
        get => _isCompactView;
        set
        {
            if (SetProperty(ref _isCompactView, value))
            {
                InvalidateDisplayHeight();
            }
        }
    }

    /// <summary>表示高さ見積もりのキャッシュ（NaN は未計算を表す）</summary>
    private double _displayHeightCache = double.NaN;

    /// <summary>現在の表示状態に応じたエンティティの表示高さ</summary>
    /// <remarks>
    /// 計測（<see cref="System.Windows.Media.FormattedText"/> 生成）が高コストのため結果をキャッシュし、
    /// 高さに影響するプロパティの変更時のみ <see cref="InvalidateDisplayHeight"/> で再計算する。
    /// ドラッグ・整列時の大量再評価による性能劣化を防ぐ。
    /// </remarks>
    public double DisplayHeight
    {
        get
        {
            if (double.IsNaN(_displayHeightCache))
            {
                _displayHeightCache = DiagramMetricsService.EstimateEntityHeight(
                    this,
                    ShowDescriptionsInDiagram,
                    IsCompactView
                );
            }

            return _displayHeightCache;
        }
    }

    /// <summary>表示高さキャッシュを破棄し、<see cref="DisplayHeight"/> の変更を通知する</summary>
    private void InvalidateDisplayHeight()
    {
        _displayHeightCache = double.NaN;
        OnPropertyChanged(nameof(DisplayHeight));
    }

    /// <summary>意味モデルから ViewModel を生成する（レイアウトは既定値）。新規追加・インポート・AI 操作で使う</summary>
    public EntityViewModel(Entity model)
        : this(model, new EntityLayout()) { }

    /// <summary>意味モデルとレイアウト（視覚情報）から ViewModel を生成し、カラムの変更購読を設定する。保存文書の読込・複製で使う</summary>
    public EntityViewModel(Entity model, EntityLayout layout)
    {
        Id = model.Id;
        _tableName = model.TableName;
        _x = layout.X;
        _y = layout.Y;
        _width = layout.Width <= 0 ? 200 : layout.Width;
        _memo = model.Memo;
        _description = model.Description ?? string.Empty;
        _excludeFromSync = model.ExcludeFromSync;
        _titleBackgroundColor = EntityTitleColorPalette.Normalize(layout.TitleBackgroundColor);
        // 順序の正本はモデル側のリスト。防御コピーして保持し、編集は SetPrimaryKeyColumnIds が行う
        _primaryKeyColumnIds = new List<Guid>(model.PrimaryKeyColumnIds);
        Columns = new ObservableCollection<ColumnViewModel>(
            model.Columns.Select(c => new ColumnViewModel(c))
        );

        Columns.CollectionChanged += OnColumnsChanged;

        foreach (var column in Columns)
        {
            column.PropertyChanged += OnColumnPropertyChanged;
            column.NameScope = Columns;
            column.NameChangeRejected += OnColumnNameChangeRejected;
        }

        // 主キーの並び替え行は実効順の解決でカラム一覧を参照するため、カラムの構築後に組み立てる
        PrimaryKeyMembers = new ObservableCollection<PrimaryKeyMemberViewModel>();
        SyncPrimaryKeyMembers();

        // 一意制約は構成列候補の生成でカラム一覧を参照するため、カラムの構築後に読み込む
        UniqueConstraints = new ObservableCollection<UniqueConstraintViewModel>(
            model.UniqueConstraints.Select(constraint => new UniqueConstraintViewModel(
                this,
                constraint
            ))
        );

        UniqueConstraints.CollectionChanged += OnUniqueConstraintsChanged;

        foreach (var constraint in UniqueConstraints)
        {
            AttachUniqueConstraint(constraint);
        }

        RefreshUniqueConstraintColumnFlags();
    }

    /// <summary>内容に合わせてエンティティ幅を自動調整する</summary>
    public void AutoFitWidth()
    {
        Width = DiagramMetricsService.CalculateAutoWidth(this);
    }

    /// <summary>幅変更時に表示高さキャッシュを無効化する（折り返しで高さが変わるため）</summary>
    partial void OnWidthChanged(double value) => InvalidateDisplayHeight();

    /// <summary>説明変更時に表示高さキャッシュを無効化する</summary>
    partial void OnDescriptionChanged(string value) => InvalidateDisplayHeight();

    /// <summary>カラムの増減に追従し、購読の着脱と表示高さキャッシュの無効化を行う</summary>
    private void OnColumnsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
        {
            foreach (ColumnViewModel column in e.OldItems)
            {
                column.PropertyChanged -= OnColumnPropertyChanged;
                column.NameChangeRejected -= OnColumnNameChangeRejected;
                column.NameScope = null;
            }
        }

        if (e.NewItems is not null)
        {
            foreach (ColumnViewModel column in e.NewItems)
            {
                column.PropertyChanged += OnColumnPropertyChanged;
                column.NameScope = Columns;
                column.NameChangeRejected += OnColumnNameChangeRejected;
            }
        }

        // 一意制約の編集行・選択候補はカラム一覧から導出するため、増減・並び替えのたびに作り直す
        // （コンストラクター内のカラム構築中は制約が未生成なので触らない）
        if (UniqueConstraints is not null)
        {
            foreach (var constraint in UniqueConstraints)
            {
                constraint.SyncColumns();
            }

            RefreshUniqueConstraintColumnFlags();
        }

        // 主キー順の表示はカラムの増減・並び替えで変わる（実効順の第 2 キーが表示順のため）
        NotifyPrimaryKeyOrderChanged();

        InvalidateDisplayHeight();
    }

    /// <summary>
    /// カラムの説明変更時（簡易表示中はキー標識の変更時も）に表示高さキャッシュを無効化し、名前・主キー変更を
    /// 派生表示へ伝える
    /// </summary>
    /// <remarks>
    /// 簡易表示は PK / FK の列だけを行として数えるため、キー標識が変わると行数が変わる
    /// （通常表示では行数がキー標識に依らないので、重い再計測を避けて捨てない）。
    /// </remarks>
    private void OnColumnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (
            e.PropertyName is nameof(ColumnViewModel.Description)
            || (IsCompactView && e.PropertyName is nameof(ColumnViewModel.KeyMark))
        )
        {
            InvalidateDisplayHeight();
        }

        // 構成列名はカラム Guid 参照から解決しているため、リネームは表示だけを更新すればよい
        if (e.PropertyName is nameof(ColumnViewModel.Name))
        {
            NotifyUniqueConstraintNames();
        }

        // 主キー順の表示は構成列（PK トグル）と表示名（リネーム）の双方に追従する
        if (e.PropertyName is nameof(ColumnViewModel.IsPrimaryKey) or nameof(ColumnViewModel.Name))
        {
            NotifyPrimaryKeyOrderChanged();
        }
    }

    /// <summary>一意制約の増減に追従し、購読の着脱と構成列フラグの再計算を行う</summary>
    private void OnUniqueConstraintsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
        {
            foreach (UniqueConstraintViewModel constraint in e.OldItems)
            {
                DetachUniqueConstraint(constraint);
            }
        }

        if (e.NewItems is not null)
        {
            foreach (UniqueConstraintViewModel constraint in e.NewItems)
            {
                AttachUniqueConstraint(constraint);
            }
        }

        RefreshUniqueConstraintColumnFlags();
    }

    /// <summary>一意制約からの通知（構成列の変化・編集行の選択操作）を購読する</summary>
    private void AttachUniqueConstraint(UniqueConstraintViewModel constraint)
    {
        constraint.IsDetachedFromOwner = false;
        constraint.ColumnIdsChanged += OnUniqueConstraintColumnIdsChanged;
        constraint.MemberSelectionEdited += OnUniqueConstraintMemberSelectionEdited;
        constraint.NameChangeRejected += OnUniqueConstraintNameChangeRejected;
        constraint.PropertyChanged += OnUniqueConstraintPropertyChanged;
    }

    /// <summary>一意制約からの通知の購読を解除する</summary>
    private void DetachUniqueConstraint(UniqueConstraintViewModel constraint)
    {
        constraint.IsDetachedFromOwner = true;
        constraint.ColumnIdsChanged -= OnUniqueConstraintColumnIdsChanged;
        constraint.MemberSelectionEdited -= OnUniqueConstraintMemberSelectionEdited;
        constraint.NameChangeRejected -= OnUniqueConstraintNameChangeRejected;
        constraint.PropertyChanged -= OnUniqueConstraintPropertyChanged;
    }

    /// <summary>いずれかの一意制約の構成列が変わったときに、カラム側の標識フラグを再計算する</summary>
    private void OnUniqueConstraintColumnIdsChanged(object? sender, EventArgs e) =>
        RefreshUniqueConstraintColumnFlags();

    /// <summary>一意制約の論理の印が変わったときに、カラム側の標識フラグを再計算する</summary>
    /// <remarks>
    /// 印は変更追跡・内蔵チャットのツール・Undo / Redo のどれからも制約の VM へ直接書かれるので、制約の通知で拾う
    /// （追跡を止めて書く経路も漏らさない）。
    /// </remarks>
    private void OnUniqueConstraintPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UniqueConstraintViewModel.IsLogical))
        {
            RefreshUniqueConstraintColumnFlags();
        }
    }

    /// <summary>一意制約の編集行でユーザーが列を選び直したことを所有側（<see cref="MainViewModel"/>）へ中継する</summary>
    /// <remarks>履歴化はコマンドを持つ所有側の責務のため、ここでは素通しする。</remarks>
    private void OnUniqueConstraintMemberSelectionEdited(
        object? sender,
        UniqueConstraintMemberViewModel member
    ) => UniqueConstraintMemberSelectionEdited?.Invoke(this, member);

    /// <summary>テスト専用: 一意制約の構成列フラグ（<see cref="RefreshUniqueConstraintColumnFlags"/>）を計算し直した回数</summary>
    internal int UniqueConstraintFlagRefreshCountForTests { get; private set; }

    /// <summary>
    /// 各カラムの「一意制約の構成列か」「その一意制約が全部論理か」のフラグを現在の制約一覧から計算し直す（ER 図の UQ 標識と装いの元）
    /// </summary>
    private void RefreshUniqueConstraintColumnFlags()
    {
        UniqueConstraintFlagRefreshCountForTests++;
        var memberIds = UniqueConstraints
            .SelectMany(constraint => constraint.ColumnIds)
            .ToHashSet();
        var realMemberIds = UniqueConstraints
            .Where(constraint => !constraint.IsLogical)
            .SelectMany(constraint => constraint.ColumnIds)
            .ToHashSet();

        foreach (var column in Columns)
        {
            var isMember = memberIds.Contains(column.Id);
            column.IsUniqueConstraintMember = isMember;
            column.IsLogicalOnlyUniqueConstraintMember =
                isMember && !realMemberIds.Contains(column.Id);
        }
    }

    /// <summary>テーブル名・カラム名の変更を一意制約の表示（構成列一覧・合成名）へ伝える</summary>
    private void NotifyUniqueConstraintNames()
    {
        // カラム構築中（コンストラクター内）は制約が未生成のため何もしない
        if (UniqueConstraints is null)
        {
            return;
        }

        foreach (var constraint in UniqueConstraints)
        {
            constraint.NotifyNamesChanged();
        }
    }

    /// <summary>現在の状態を意味モデルへコピーして返す（視覚情報は含まない）</summary>
    public Entity ToModel() =>
        new()
        {
            Id = Id,
            TableName = TableName,
            Memo = Memo,
            Description = Description ?? string.Empty,
            ExcludeFromSync = ExcludeFromSync,
            Columns = Columns.Select(c => c.ToModel()).ToList(),
            UniqueConstraints = UniqueConstraints.Select(c => c.ToModel()).ToList(),
            PrimaryKeyColumnIds = _primaryKeyColumnIds.ToList(),
        };

    /// <summary>現在の視覚情報（座標・幅・色）をレイアウトへコピーして返す</summary>
    public EntityLayout ToLayout() =>
        new()
        {
            X = X,
            Y = Y,
            Width = Width,
            TitleBackgroundColor = TitleBackgroundColor,
        };
}
