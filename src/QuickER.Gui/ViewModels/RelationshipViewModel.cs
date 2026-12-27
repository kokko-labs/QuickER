using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using QuickER.CodeGen.CSharp;
using QuickER.Model;

namespace QuickER.ViewModels;

/// <summary>2 つのエンティティを接続するリレーションの ViewModel</summary>
/// <remarks>
/// 両端エンティティの位置変更を購読して線の端点を自動追従させる。
/// 線本体 (X1,Y1)-(X2,Y2) と両端マーカー描画用の補助プロパティ
/// (<see cref="SourceMarker"/> / <see cref="TargetMarker"/>) を提供する。
/// マーカー描画領域は端点（エンティティ境界）から内側へ <see cref="MarkerSize"/> 分の範囲とし、
/// 領域の外端（ローカル X = MarkerSize）が境界に一致する。鳥の足の先端をエンティティ枠へ接地させる IE 記法準拠の配置。
/// </remarks>
public partial class RelationshipViewModel : ObservableObject
{
    /// <summary>端点マーカーの描画サイズ (px)</summary>
    private const double MarkerSize = 24;

    /// <summary>自己参照ループの描画サイズ (px)</summary>
    private const double SelfLoopSize = 56;

    /// <summary>自己参照リレーションのラベルを右へ寄せる補正量 (px)</summary>
    private const double SelfLoopLabelOffsetX = 10;

    /// <summary>マーカー中心を端点から内側へ置く距離 (px) 描画領域の外端が境界に接する</summary>
    private const double MarkerOffset = MarkerSize / 2;

    /// <summary>同じ 2 表の間の線を法線の向きへずらす間隔 (px)</summary>
    /// <remarks>
    /// マーカーの描画領域 <see cref="MarkerSize"/> が隣の線のマーカーと重ならない幅で、
    /// 画面の線の当たり判定の幅（14px）の 2 倍。
    /// </remarks>
    internal const double LaneSpacing = 28;

    /// <summary>ずらした線の中心が表の矩形の中に残る幅のうち、使ってよい割合</summary>
    internal const double LaneShrinkRatio = 0.8;

    /// <summary>同じ表の自己参照のループを入れ子にするとき、1 本ごとに足す直径 (px)</summary>
    /// <remarks>半径の差 20px は、ループの当たり判定の幅（14px）とラベルの高さ（18px）より広い。</remarks>
    internal const double SelfLoopLaneStep = 40;

    /// <summary>モデルと同一の識別子</summary>
    public Guid Id { get; }

    /// <summary>リレーション種別</summary>
    [ObservableProperty]
    private RelationshipType _type;

    /// <summary>外部キーを構成する列ペア（宣言順）の正本</summary>
    /// <remarks>
    /// モデル（<see cref="Relationship.ColumnPairs"/>）と同じ表現をそのまま持ち、編集 UI の
    /// <see cref="ColumnPairRows"/>（親列＋子列のコンボボックス 1 行 ＝ 列ペア 1 組）は常にここから導出する。
    /// </remarks>
    private readonly List<RelationshipColumnPair> _columnPairs;

    /// <summary>末尾に未確定の空スロット行を出しているかどうか（ビュー状態・モデル未反映）</summary>
    private bool _hasPendingSlot;

    /// <summary>外部キー制約名の実体フィールド</summary>
    private string? _constraintName;

    /// <summary>外部キー制約名（前後の空白を除いた形で保持する。<c>null</c>・空＝名前なし＝DDL が既定名を付ける）</summary>
    /// <remarks>
    /// 図に載っている間（<see cref="NameRefusalSource"/> が設定されている間）は、名前の入力の判定（<see cref="NameInputRules"/>）が
    /// 断る名前への書き換えを受け付けず、入力欄へ元の名前を戻し、<see cref="NameChangeRejected"/> で知らせる（変更履歴にも残らない）。空への書き換えは検査しない。
    /// 元に戻す・やり直すは <see cref="ApplyConstraintName"/> を使い、検査を通さない（履歴の往復は検査の対象外）。
    /// </remarks>
    public string? ConstraintName
    {
        get => _constraintName;
        set
        {
            var stored = value is null ? null : SchemaNames.ToStoredForm(value);

            if (
                !string.IsNullOrEmpty(stored)
                && stored != _constraintName
                && NameRefusalSource?.Invoke(Id, stored) is { } refusal
            )
            {
                NameChangeRejected?.Invoke(
                    this,
                    new NameChangeRejectedEventArgs(
                        refusal,
                        _constraintName ?? string.Empty,
                        isConstraintName: true
                    )
                );
                OnPropertyChanged();

                return;
            }

            // 前後の空白を除いたときは、値が変わらなくても入力欄を保存する形へ戻す
            ApplyConstraintName(
                stored,
                notifyAlways: (stored?.Length ?? 0) != (value?.Length ?? 0)
            );
        }
    }

    /// <summary>外部キー制約名を検査なしで書き換える（元に戻す・やり直すの適用用）</summary>
    /// <param name="name">前後の空白を除いた制約名（<c>null</c>・空＝名前なし）</param>
    /// <param name="notifyAlways">値が変わらなくても入力欄へ通知する（入力された空白を取り除いた形へ戻すため）</param>
    internal void ApplyConstraintName(string? name, bool notifyAlways = false)
    {
        if (!SetProperty(ref _constraintName, name, nameof(ConstraintName)) && notifyAlways)
        {
            OnPropertyChanged(nameof(ConstraintName));
        }
    }

    /// <summary>
    /// このリレーション（第 1 引数の Id）の新しい制約名（第 2 引数）を断る理由を返す関数（<see cref="MainViewModel"/> が図へ
    /// 載せるときに渡す。図に載っていなければ <c>null</c>＝検査しない）
    /// </summary>
    internal Func<Guid, string, NameInputRefusal?>? NameRefusalSource { get; set; }

    /// <summary>外部キー制約名の書き換えを受け付けなかったときに発火する</summary>
    internal event EventHandler<NameChangeRejectedEventArgs>? NameChangeRejected;

    /// <summary>親行削除時の参照アクション</summary>
    [ObservableProperty]
    private ForeignKeyReferentialAction _onDelete;

    /// <summary>親キー更新時の参照アクション</summary>
    [ObservableProperty]
    private ForeignKeyReferentialAction _onUpdate;

    /// <summary>DB に作らない論理の外部キーか（<see cref="Relationship.IsLogical"/> を往復する）</summary>
    /// <remarks>
    /// <para>
    /// 変更は <c>DiagramChangeTracker</c> が単独の 1 履歴として追跡する（連動して変わる値は無い）。
    /// </para>
    /// <para>
    /// 名前の無い論理のリレーションは既定名を取らないので、印の変更はほかの制約の解決名を変え得る。
    /// 履歴が積まれて図の世代が進むと、<see cref="MainViewModel"/> が一意制約の解決名を捨てて表示し直す。
    /// </para>
    /// </remarks>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLineDashed))]
    private bool _isLogical;

    /// <summary>線を破線で描くか（DB に作らない論理のリレーション）</summary>
    /// <remarks>
    /// <para>
    /// 破線にするかの判定はここだけが持つ。画面のキャンバス（MainWindow.xaml の線と自己参照のループ）・
    /// 印刷（<see cref="QuickER.Services.DiagramVectorRenderer"/>）・SVG 出力（<see cref="QuickER.Services.ImageExportService.BuildSvg"/>）が
    /// これを読み、破線の形は <see cref="QuickER.Services.RelationLineDash"/> が持つ。
    /// </para>
    /// <para>
    /// 破線は線の形だけで、線の経路・位置・太さ・端点の印・ラベルは本物のリレーションと同じ。
    /// </para>
    /// </remarks>
    public bool IsLineDashed => IsLogical;

    /// <summary>親から子へのナビゲーションをグラフ保存の対象にしないか（<see cref="Relationship.ExcludeFromGraphSave"/> を往復する）</summary>
    /// <remarks>
    /// <para>
    /// 変更は <c>DiagramChangeTracker</c> が単独の 1 履歴として追跡する（連動して変わる値は無い）。線の見た目は変えない。
    /// </para>
    /// <para>
    /// 多対多では効かないので画面のチェックを無効にする（<see cref="CanExcludeFromGraphSave"/>）が、値は保つ（種類を戻せばまた効く）。
    /// </para>
    /// </remarks>
    [ObservableProperty]
    private bool _excludeFromGraphSave;

    /// <summary>グラフ保存の対象にしない印を設定できるリレーション種別か（多対多以外で有効）</summary>
    public bool CanExcludeFromGraphSave => Type != RelationshipType.ManyToMany;

    /// <summary>選択中かどうか</summary>
    [ObservableProperty]
    private bool _isSelected;

    /// <summary>関連ハイライトで減光表示するかどうか（選択状態から導出する純粋な表示状態）</summary>
    /// <remarks>
    /// 他要素の選択によって関連から外れた際に不透明度を下げるためのフラグ
    /// 選択状態から <see cref="MainViewModel"/> が再計算して設定するため、Undo 履歴・保存対象には含めない。
    /// </remarks>
    [ObservableProperty]
    private bool _isDimmed;

    /// <summary>関連ハイライトで線を強調表示するかどうか（選択エンティティに接続された線に付与する）</summary>
    /// <remarks>
    /// 選択状態から <see cref="MainViewModel"/> が再計算して設定するため、Undo 履歴・保存対象には含めない。
    /// 選択リレーション本体の青強調（IsSelected）より弱い強調を表す。
    /// </remarks>
    [ObservableProperty]
    private bool _isEmphasized;

    /// <summary>リレーションの起点エンティティ（参照される PK 側）</summary>
    public EntityViewModel Source { get; }

    /// <summary>リレーションの終点エンティティ（外部キーを持つ側）</summary>
    public EntityViewModel Target { get; }

    /// <summary>参照先列として選択可能な起点側カラム一覧（主キー列 ∪ 一意制約の構成列）</summary>
    /// <remarks>
    /// 外部キーが参照できるのは親側の候補キー（PK または UNIQUE 制約）だけなので、その両方を候補とする
    /// （<see cref="ColumnViewModel.IsUniqueConstraintMember"/> は所有エンティティが制約の増減へ追従して立てる）。
    /// </remarks>
    public IReadOnlyList<ColumnViewModel> AvailableSourceColumns =>
        Source.Columns.Where(IsCandidateKeyColumn).ToList();

    /// <summary>外部キー列として選択可能な終点側カラム一覧</summary>
    public IReadOnlyList<ColumnViewModel> AvailableTargetColumns => Target.Columns.ToList();

    /// <summary>外部キーを構成する列ペア（宣言順。複合外部キーは 2 組以上になる）</summary>
    /// <remarks>
    /// <b>この一覧の変更通知（<c>PropertyChanged</c>）は発行しない</b>。UI は行コレクション
    /// <see cref="ColumnPairRows"/> の増減で更新されるうえ、履歴化は専用コマンド
    /// （<c>ChangeRelationshipColumnPairsCommand</c>）に一本化しているため。
    /// </remarks>
    public IReadOnlyList<RelationshipColumnPair> ColumnPairs => _columnPairs;

    /// <summary>列ペアの編集行（宣言順。末尾に空スロットを 1 行だけ持てる）</summary>
    public ObservableCollection<RelationshipColumnPairViewModel> ColumnPairRows { get; } = new();

    /// <summary>列ペアを 1 行追加できるかどうか（両側に未使用の候補列があり、空スロットが出ていない）</summary>
    /// <remarks>
    /// 件数の比較でなく「どの行も使っていない候補が残っているか」で判定する。行の選択は候補キーでなくなっても
    /// 残る（<see cref="RefreshColumnPairCandidates"/>）ため、選択済みの行数と候補数は対応しない。
    /// </remarks>
    public bool CanAddColumnPair =>
        !_hasPendingSlot
        && CanSelectForeignKeyColumns
        && HasUnusedColumn(AvailableSourceColumns, row => row.SelectedSourceColumn)
        && HasUnusedColumn(AvailableTargetColumns, row => row.SelectedTargetColumn);

    /// <summary>親列が候補キー（主キーまたは一意制約の構成列）かどうかを返す</summary>
    private static bool IsCandidateKeyColumn(ColumnViewModel column) =>
        column.IsPrimaryKey || column.IsUniqueConstraintMember;

    /// <summary>候補のうち、どの列ペア行も選んでいない列が 1 つ以上あるかどうかを返す</summary>
    private bool HasUnusedColumn(
        IReadOnlyList<ColumnViewModel> candidates,
        Func<RelationshipColumnPairViewModel, ColumnViewModel?> selected
    )
    {
        var used = ColumnPairRows.Select(selected).ToHashSet();
        return candidates.Any(column => !used.Contains(column));
    }

    /// <summary>列ペア行の選択がユーザー操作で変わったときに発火する（履歴化は購読側の責務）</summary>
    /// <remarks>
    /// 未購読・未処理のまま戻ってきた場合は、正本と表示が食い違わないよう自前で確定させる
    /// （<see cref="MainViewModel"/> を伴わない VM 単体利用の経路。履歴には残らない）。
    /// </remarks>
    internal event EventHandler<RelationshipColumnPairViewModel>? ColumnPairSelectionEdited;

    /// <summary>UI 表示用の参照アクション候補一覧</summary>
    public IReadOnlyList<ForeignKeyReferentialAction> ReferentialActions { get; } =
    [
        ForeignKeyReferentialAction.NoAction,
        ForeignKeyReferentialAction.Cascade,
        ForeignKeyReferentialAction.SetNull,
        ForeignKeyReferentialAction.SetDefault,
    ];

    /// <summary>外部キー列の選択が有効なリレーション種別かどうか（多対多以外で有効）</summary>
    public bool CanSelectForeignKeyColumns => Type != RelationshipType.ManyToMany;

    /// <summary>参照アクションの設定が有効なリレーション種別かどうか（多対多以外で有効）</summary>
    public bool CanConfigureReferentialActions => Type != RelationshipType.ManyToMany;

    /// <summary>モデルと両端エンティティから ViewModel を生成し、端点追従と整合性確保を初期化する</summary>
    public RelationshipViewModel(Relationship model, EntityViewModel source, EntityViewModel target)
    {
        Id = model.Id;
        _type = model.Type;

        // 列ペアはモデルの正本をそのまま引き継ぐ（複製して外部の List と実体を共有しない）
        _columnPairs = model.ColumnPairs.Select(pair => pair.Clone()).ToList();
        _constraintName = model.ConstraintName;
        _onDelete = model.OnDelete;
        _onUpdate = model.OnUpdate;
        _isLogical = model.IsLogical;
        _excludeFromGraphSave = model.ExcludeFromGraphSave;
        Source = source;
        Target = target;

        // 購読の確立は Attach() に一本化する（幾何の初期計算も Attach() が行う）
        Attach();

        EnsureColumnSelectionConsistency();
        EnsureReferentialActionConsistency();
        SyncColumnPairRows();
    }

    /// <summary>両端カラムの増減に追従し、購読の着脱と候補・整合性の再評価を行う</summary>
    private void OnColumnsCollectionChanged(
        object? sender,
        System.Collections.Specialized.NotifyCollectionChangedEventArgs e
    )
    {
        if (e.OldItems is not null)
        {
            foreach (ColumnViewModel column in e.OldItems)
            {
                column.PropertyChanged -= OnColumnPropertyChanged;
            }
        }

        if (e.NewItems is not null)
        {
            foreach (ColumnViewModel column in e.NewItems)
            {
                column.PropertyChanged += OnColumnPropertyChanged;
            }
        }

        // 消えた列を指すペアを先に落とす。候補を先に作り直すと、行が選択中の列が候補から消え、
        // コンボボックスがその選択を落とす（null の書き戻しが利用者の編集として履歴に入る）
        EnsureColumnSelectionConsistency();
        NotifyColumnCandidatesChanged();
    }

    /// <summary>多対多では参照アクションを既定値へ戻し、設定不可状態を保つ</summary>
    private void EnsureReferentialActionConsistency()
    {
        if (!CanConfigureReferentialActions)
        {
            OnDelete = ForeignKeyReferentialAction.NoAction;
            OnUpdate = ForeignKeyReferentialAction.NoAction;
        }
    }

    /// <summary>主キー化・一意制約入り・カラム名の変更時に、選択候補と選択整合性を再評価する</summary>
    private void OnColumnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // 列名は対象にしない：候補は列そのものの集まりで（名前は表示の束縛が追う）、列の整合も名前を見ない
        if (
            e.PropertyName
            is nameof(ColumnViewModel.IsPrimaryKey)
                or nameof(ColumnViewModel.IsUniqueConstraintMember)
        )
        {
            NotifyColumnCandidatesChanged();
            EnsureColumnSelectionConsistency();
        }
    }

    /// <summary>選択候補プロパティの変更を通知し、各編集行の候補を絞り直す</summary>
    private void NotifyColumnCandidatesChanged()
    {
        OnPropertyChanged(nameof(AvailableSourceColumns));
        OnPropertyChanged(nameof(AvailableTargetColumns));

        RefreshColumnPairCandidates();
        OnPropertyChanged(nameof(CanAddColumnPair));
    }

    /// <summary>スナップショット適用中など列整合チェックを一時的に抑止するためのフラグ</summary>
    internal bool SuppressColumnSelectionConsistency { get; set; }

    /// <summary>現在の種別・両端カラムに矛盾する列ペアを解消する（多対多では全ペアをクリアする）</summary>
    /// <remarks>
    /// 落とす対象は「両端のどちらかが実在しない列を指すペア」だけに絞る。候補キー（PK / UNIQUE）から
    /// 外れただけのペアは残す＝列が生きている限りユーザーの指定を勝手に捨てない。
    /// </remarks>
    private void EnsureColumnSelectionConsistency()
    {
        if (SuppressColumnSelectionConsistency)
        {
            return;
        }

        if (!CanSelectForeignKeyColumns)
        {
            // 片側だけ選んだ空スロットも捨てる（多対多では列ペアを持たない）
            if (_columnPairs.Count > 0 || _hasPendingSlot)
            {
                SetColumnPairs([]);
            }

            return;
        }

        var survivors = _columnPairs
            .Where(pair =>
                Source.Columns.Any(column => column.Id == pair.SourceColumnId)
                && Target.Columns.Any(column => column.Id == pair.TargetColumnId)
            )
            .ToList();

        if (survivors.Count != _columnPairs.Count)
        {
            SetColumnPairs(survivors);
        }

        ClearMissingPendingSelections();
    }

    /// <summary>追加中の行の選択のうち、今の表に無い列を指す側だけを外す（行ともう片側の選択は残す）</summary>
    /// <remarks>
    /// 追加中の行の選択は列ペアに載っていないので、列ペアの整合だけでは消えた列を選んだまま残る。残すと、行を埋めたときに
    /// 図に無い列が選ばれた行が、選び終えた行に見える。
    /// </remarks>
    private void ClearMissingPendingSelections()
    {
        foreach (var row in ColumnPairRows.Where(row => row.IsPendingSlot).ToList())
        {
            row.ApplySelection(
                IsColumnOf(Source, row.SelectedSourceColumn) ? row.SelectedSourceColumn : null,
                IsColumnOf(Target, row.SelectedTargetColumn) ? row.SelectedTargetColumn : null,
                isPendingSlot: true
            );
        }
    }

    /// <summary>列が今の表にあるか（未選択は偽）</summary>
    private static bool IsColumnOf(EntityViewModel entity, ColumnViewModel? column) =>
        column is not null && entity.Columns.Contains(column);

    /// <summary>列ペア一覧を丸ごと差し替える（Undo コマンド・整合処理からの唯一の適用点）</summary>
    /// <param name="columnPairs">新しい列ペア（宣言順）</param>
    internal void SetColumnPairs(IEnumerable<RelationshipColumnPair> columnPairs)
    {
        // 引数を先に確定させる（自分の ColumnPairs を渡されたとき、消してから読むと空になる）
        var replacement = columnPairs.Select(pair => pair.Clone()).ToList();
        _columnPairs.Clear();
        _columnPairs.AddRange(replacement);

        // 正本が変わった時点で編集途中の空スロットは意味を失うため捨てる（Undo・AI ツール由来の変更も同じ扱い）
        _hasPendingSlot = false;
        SyncColumnPairRows();
    }

    /// <summary>現在の列ペアを複製して返す（履歴コマンドのスナップショット用）</summary>
    internal IReadOnlyList<RelationshipColumnPair> SnapshotColumnPairs() =>
        _columnPairs.Select(pair => pair.Clone()).ToList();

    /// <summary>2 つの列ペア一覧が並び順まで含めて等しいかどうかを判定する</summary>
    /// <remarks>履歴を汚さないための「実質的な変化なし」判定に用いる。</remarks>
    internal static bool SameColumnPairs(
        IReadOnlyList<RelationshipColumnPair> left,
        IReadOnlyList<RelationshipColumnPair> right
    ) =>
        left.Count == right.Count
        && left.Zip(right)
            .All(entry =>
                entry.First.SourceColumnId == entry.Second.SourceColumnId
                && entry.First.TargetColumnId == entry.Second.TargetColumnId
            );

    /// <summary>末尾へ未確定の空スロット行を 1 つ追加する（ビュー状態のみ・履歴に残さない）</summary>
    internal void AddPendingColumnPairSlot()
    {
        if (!CanAddColumnPair)
        {
            return;
        }

        _hasPendingSlot = true;
        SyncColumnPairRows();
    }

    /// <summary>未確定の空スロット行を破棄する（モデル未反映のためビュー状態の取り消しで足りる）</summary>
    internal void CancelPendingColumnPairSlot()
    {
        if (!_hasPendingSlot)
        {
            return;
        }

        _hasPendingSlot = false;
        SyncColumnPairRows();
    }

    /// <summary>編集行の選択を正本の列ペアへ戻す（空スロットは選択を外した空スロットのまま残す）</summary>
    /// <remarks>
    /// 行の選択から組んだ列ペアを <see cref="MainViewModel"/> が断ったときに呼ぶ。
    /// 戻した後は行から組んだ列ペアが正本と一致するので、<see cref="NotifyColumnPairSelectionEdited"/> の後段も正本を書かない。
    /// </remarks>
    internal void RevertColumnPairRowsToModel() => SyncColumnPairRows();

    /// <summary>現在の編集行の選択から列ペア一覧（宣言順）を組み立てる</summary>
    /// <param name="excluded">除外する行（行削除の適用先を組み立てる場合に指定する）</param>
    /// <remarks>
    /// <b>両側に今の表の列が選ばれている行だけ</b>を採る。片側だけ選んだ行は外部キーとして意味を成さないため、
    /// もう片方が選ばれるまでビュー状態に留める（＝モデル・履歴へ反映しない）。表に無い列の Id を採ると、
    /// 履歴のやり直しがその Id を図へ入れ、保存したファイルを読込の検査が断る。
    /// </remarks>
    internal IReadOnlyList<RelationshipColumnPair> BuildColumnPairsFromRows(
        RelationshipColumnPairViewModel? excluded = null
    ) =>
        ColumnPairRows
            .Where(row => !ReferenceEquals(row, excluded))
            .Where(row =>
                IsColumnOf(Source, row.SelectedSourceColumn)
                && IsColumnOf(Target, row.SelectedTargetColumn)
            )
            .Select(row => new RelationshipColumnPair(
                row.SelectedSourceColumn!.Id,
                row.SelectedTargetColumn!.Id
            ))
            .ToList();

    /// <summary>行の列選択がユーザー操作で変わったことを購読側（履歴化する側）へ伝える</summary>
    /// <remarks>
    /// 図から外れている間（<see cref="Detach"/> の後）の書き込みは正本を変えず、表示を正本へ戻す。
    /// 外れたリレーションのコンボボックスの後片付けが選択を落としても、Undo で戻るリレーションを欠けさせないため。
    /// 図に居る間（<see cref="Attach"/> の後。生成直後もここ）は、履歴化する受け手がいなくても正本へ反映する
    /// （図に入れずに組み立てた単独のリレーションでも、行の編集が列ペアになる）。
    /// 印は MainViewModel がリレーションを図へ出し入れするときの <see cref="Attach"/> / <see cref="Detach"/> が立てる。
    /// </remarks>
    internal void NotifyColumnPairSelectionEdited(RelationshipColumnPairViewModel row)
    {
        if (!_isAttached)
        {
            SyncColumnPairRows();

            return;
        }

        // 選択が動いた時点で他行の候補（重複除外）が変わるため、まず候補だけ整える
        RefreshColumnPairCandidates();
        OnPropertyChanged(nameof(CanAddColumnPair));

        ColumnPairSelectionEdited?.Invoke(this, row);

        // 誰も履歴化しなかった場合でも、正本と表示の食い違いは残さない
        var derived = BuildColumnPairsFromRows();

        if (!SameColumnPairs(_columnPairs, derived))
        {
            SetColumnPairs(derived);
        }
    }

    /// <summary>正本と空スロットの有無から編集行を作り直す</summary>
    /// <remarks>
    /// 行の増減は末尾でのみ吸収し、既存の行インスタンスは使い回す。ItemsControl のコンテナ再生成を避けて、
    /// コンボボックスの選択操作の途中で行の実体が差し替わらないようにするため。
    /// </remarks>
    private void SyncColumnPairRows()
    {
        // 解決できない Guid（想定外の壊れた参照）は行に出さない＝DDL 生成のスキップと同じ扱い
        var resolved = _columnPairs
            .Select(pair =>
                (
                    Source: Source.Columns.FirstOrDefault(column =>
                        column.Id == pair.SourceColumnId
                    ),
                    Target: Target.Columns.FirstOrDefault(column =>
                        column.Id == pair.TargetColumnId
                    )
                )
            )
            .Where(pair => pair.Source is not null && pair.Target is not null)
            .ToList();

        var desired = resolved.Count + (_hasPendingSlot ? 1 : 0);

        while (ColumnPairRows.Count > desired)
        {
            // 外れた行のコンボボックスが後片付けの過程で選択を落としても、正本を触らせない
            // （後片付けは行リストからの削除の通知の最中に走り得るので、削除より先に切り離す）
            var removed = ColumnPairRows[^1];
            removed.Detach();
            ColumnPairRows.RemoveAt(ColumnPairRows.Count - 1);
        }

        while (ColumnPairRows.Count < desired)
        {
            ColumnPairRows.Add(new RelationshipColumnPairViewModel(this));
        }

        // 選択を当てる前に、当てる列を各行の候補へ足す（候補に無い項目を選択に当てると、
        // コンボボックスがその選択を受け付けないか落とす）。足した分の余りは最後の絞り込みが外す
        for (var i = 0; i < ColumnPairRows.Count; i++)
        {
            ColumnPairRows[i]
                .IncludeInCandidates(
                    i < resolved.Count ? resolved[i].Source : null,
                    i < resolved.Count ? resolved[i].Target : null
                );
        }

        for (var i = 0; i < ColumnPairRows.Count; i++)
        {
            ColumnPairRows[i]
                .ApplySelection(
                    i < resolved.Count ? resolved[i].Source : null,
                    i < resolved.Count ? resolved[i].Target : null,
                    isPendingSlot: i >= resolved.Count
                );
        }

        RefreshColumnPairCandidates();
        OnPropertyChanged(nameof(CanAddColumnPair));
    }

    /// <summary>テスト専用: 列ペアの行の選択候補（<see cref="RefreshColumnPairCandidates"/>）を作り直した回数</summary>
    internal int ColumnPairCandidateRefreshCountForTests { get; private set; }

    /// <summary>各行の選択候補を「他行が使っていない列＋自行の現在選択」へ絞り込む</summary>
    /// <remarks>
    /// <para>
    /// <b>自行の現在選択は、候補キー（主キー・一意制約）でなくなっても候補に残す。</b>選択中の項目が
    /// ItemsSource から消えるとコンボボックスは <c>null</c> を書き戻し、それが利用者の編集として
    /// 列ペアを消す（一意制約の削除の Undo / Redo の最中なら、入れ子の履歴まで積む）。
    /// 列が存在する限りペアを残す <see cref="EnsureColumnSelectionConsistency"/> と同じ線引き。
    /// </para>
    /// <para>
    /// 行の列挙はコピーに対して回す。候補の入れ替えが選択の書き戻しを誘発しても、
    /// 列挙中の <see cref="ColumnPairRows"/> を書き換えないようにするため。
    /// </para>
    /// </remarks>
    private void RefreshColumnPairCandidates()
    {
        ColumnPairCandidateRefreshCountForTests++;
        var rows = ColumnPairRows.ToList();
        var usedSources = rows.Select(row => row.SelectedSourceColumn)
            .Where(column => column is not null)
            .Select(column => column!)
            .ToHashSet();
        var usedTargets = rows.Select(row => row.SelectedTargetColumn)
            .Where(column => column is not null)
            .Select(column => column!)
            .ToHashSet();

        foreach (var row in rows)
        {
            row.SyncAvailableSourceColumns(
                Source.Columns.Where(column =>
                    ReferenceEquals(column, row.SelectedSourceColumn)
                    || (IsCandidateKeyColumn(column) && !usedSources.Contains(column))
                )
            );
            row.SyncAvailableTargetColumns(
                Target.Columns.Where(column =>
                    ReferenceEquals(column, row.SelectedTargetColumn)
                    || !usedTargets.Contains(column)
                )
            );
        }
    }

    /// <summary>両端の位置・サイズ変更時に幾何情報を再計算して通知する</summary>
    private void OnEndpointChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (
            e.PropertyName
            is nameof(EntityViewModel.X)
                or nameof(EntityViewModel.Y)
                or nameof(EntityViewModel.Width)
                or nameof(EntityViewModel.DisplayHeight)
        )
        {
            UpdateGeometry();
            NotifyGeometryChanged();
        }
    }

    /// <summary>同じ 2 表の間の線の番号・本数・基準との向きを当て、変わったときだけ幾何を計算し直して通知する</summary>
    /// <param name="index">番号（図の並びの順に 0 から）</param>
    /// <param name="count">本数</param>
    /// <param name="reversed">組の基準のリレーション（番号 0）と向きが逆か</param>
    /// <remarks>
    /// <para>
    /// 振るのは <c>MainViewModel</c> だけで、リレーションの増減の後と一括更新の終わりに図の全部を振り直す。
    /// 番号・本数・向きは保存せず、履歴にも載せない（図の並びから毎回求め直す）。
    /// </para>
    /// </remarks>
    internal void SetLane(int index, int count, bool reversed)
    {
        if (index == _laneIndex && count == _laneCount && reversed == _laneReversed)
        {
            return;
        }

        _laneIndex = index;
        _laneCount = count;
        _laneReversed = reversed;
        UpdateGeometry();
        NotifyGeometryChanged();
    }

    private int _laneIndex;
    private int _laneCount = 1;
    private bool _laneReversed;

    /// <summary>同じ 2 表の間のリレーションの中での番号（図の並びの順に 0 から）</summary>
    public int LaneIndex => _laneIndex;

    /// <summary>同じ 2 表の間のリレーションの本数（自己参照はその表の自己参照の本数）</summary>
    public int LaneCount => _laneCount;

    /// <summary>
    /// 組の基準のリレーション（同じ 2 表の間で図の並びの最初のもの）と、起点 → 終点の向きが逆か（自己参照は常に偽）
    /// </summary>
    internal bool LaneReversed => _laneReversed;

    /// <summary>変化しうる幾何プロパティをまとめて再通知する</summary>
    /// <remarks>
    /// Source / Target は readonly で不変のため、それらにのみ依存する不変プロパティ
    /// (IsSelfRelationship / ShowSelfLoop / ShowEndpointMarkers) は
    /// 通知対象から除外し、無駄なバインディング再評価を避ける。
    /// ループの大きさは番号で変わるので通知する。
    /// </remarks>
    private void NotifyGeometryChanged()
    {
        OnPropertyChanged(nameof(X1));
        OnPropertyChanged(nameof(Y1));
        OnPropertyChanged(nameof(X2));
        OnPropertyChanged(nameof(Y2));
        OnPropertyChanged(nameof(SourceMarkerLeft));
        OnPropertyChanged(nameof(SourceMarkerTop));
        OnPropertyChanged(nameof(SourceMarkerX));
        OnPropertyChanged(nameof(SourceMarkerY));
        OnPropertyChanged(nameof(TargetMarkerLeft));
        OnPropertyChanged(nameof(TargetMarkerTop));
        OnPropertyChanged(nameof(TargetMarkerX));
        OnPropertyChanged(nameof(TargetMarkerY));
        OnPropertyChanged(nameof(SourceMarkerAngle));
        OnPropertyChanged(nameof(TargetMarkerAngle));
        OnPropertyChanged(nameof(LabelX));
        OnPropertyChanged(nameof(LabelY));
        OnPropertyChanged(nameof(SelfLoopLeft));
        OnPropertyChanged(nameof(SelfLoopTop));
        OnPropertyChanged(nameof(SelfLoopWidth));
        OnPropertyChanged(nameof(SelfLoopHeight));
    }

    /// <summary>種別変更直前に発火する（変更前の列選択スナップショット取得用フック）</summary>
    internal event EventHandler? TypeChanging;

    /// <summary>列整合処理を含む連動変更の完了後に発火する（Undo 記録制御に用いる）</summary>
    internal event EventHandler? TypeChangeCompleted;

    /// <summary>種別変更開始を記録し、変更直前フックを発火する</summary>
    partial void OnTypeChanging(RelationshipType value)
    {
        TypeChanging?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>種別変更後にラベル・マーカー・選択可否を再通知し、列と参照アクションの整合性を確保する</summary>
    partial void OnTypeChanged(RelationshipType value)
    {
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(SourceMarker));
        OnPropertyChanged(nameof(TargetMarker));
        OnPropertyChanged(nameof(CanSelectForeignKeyColumns));
        OnPropertyChanged(nameof(CanConfigureReferentialActions));
        OnPropertyChanged(nameof(CanExcludeFromGraphSave));
        OnPropertyChanged(nameof(CanAddColumnPair));

        EnsureColumnSelectionConsistency();
        EnsureReferentialActionConsistency();

        // 全連動変更完了後に通知する
        TypeChangeCompleted?.Invoke(this, EventArgs.Empty);
    }

    // ===== 端点座標 =====
    // 端点ごとに DisplayHeight 取得や三角関数を毎回呼ぶとドラッグ中のコストが大きいため、
    // 端点変更時に UpdateGeometry() で一括計算した値をフィールドへ保持し、getter はキャッシュを返すだけとする

    /// <summary>計算済みの端点・マーカー・ラベル座標および角度のキャッシュフィールド群</summary>
    private double _x1;
    private double _y1;
    private double _x2;
    private double _y2;
    private double _sourceMarkerX;
    private double _sourceMarkerY;
    private double _targetMarkerX;
    private double _targetMarkerY;
    private double _sourceMarkerAngle;
    private double _targetMarkerAngle;
    private double _labelX;
    private double _labelY;
    private double _selfLoopLeft;
    private double _selfLoopTop;

    /// <summary>起点エンティティ境界上の接続 X 座標</summary>
    public double X1 => _x1;

    /// <summary>起点エンティティ境界上の接続 Y 座標</summary>
    public double Y1 => _y1;

    /// <summary>終点エンティティ境界上の接続 X 座標</summary>
    public double X2 => _x2;

    /// <summary>終点エンティティ境界上の接続 Y 座標</summary>
    public double Y2 => _y2;

    /// <summary>端点座標・マーカー位置・角度・ラベル位置を一括で再計算しキャッシュへ格納する</summary>
    /// <remarks>
    /// <para>
    /// 通知はしない（端点の変更では呼び出し側の <see cref="OnEndpointChanged"/> が続けて通知する）。
    /// ミニマップが線を作る前にも呼ぶ：テーブルの位置の変更通知はミニマップの作り直しが先に受け、
    /// このリレーションの再計算はその後になるため、キャッシュのままだと 1 つ前の位置の線になる。
    /// </para>
    /// <para>
    /// 同じ 2 表の間に 2 本以上あるときは、線を <see cref="LaneOffset"/> の分だけ法線の向きへ平行にずらし、
    /// ラベルを線の向きにも散らす（<see cref="LaneLabelPosition"/>）。
    /// 自己参照のループは番号ごとに直径を <see cref="SelfLoopLaneStep"/> ずつ大きくした同心円にし、
    /// 2 本以上のときはラベルをそれぞれのループの頂上に置く。
    /// 本数 1 はずらさず、座標は番号を持たない式と同じ値になる。
    /// </para>
    /// </remarks>
    internal void UpdateGeometry()
    {
        var (offsetX, offsetY) = LaneOffset();
        (_x1, _y1) = GetBoundaryPoint(Source, Target, offsetX, offsetY);
        (_x2, _y2) = GetBoundaryPoint(Target, Source, offsetX, offsetY);

        // 線方向の単位ベクトル（マーカー中心を端点から線の内側へ MarkerOffset 移動させるのに使用）
        double ux;
        double uy;

        if (IsSelfRelationship)
        {
            (ux, uy) = (1, 0);
        }
        else
        {
            var dx = _x2 - _x1;
            var dy = _y2 - _y1;
            var len = Math.Sqrt(dx * dx + dy * dy);

            if (len < 0.0001)
            {
                len = 1;
            }

            (ux, uy) = (dx / len, dy / len);
        }

        _sourceMarkerX = _x1 + ux * MarkerOffset;
        _sourceMarkerY = _y1 + uy * MarkerOffset;
        _targetMarkerX = _x2 - ux * MarkerOffset;
        _targetMarkerY = _y2 - uy * MarkerOffset;
        _sourceMarkerAngle = Math.Atan2(uy, ux) * 180.0 / Math.PI + 180;
        _targetMarkerAngle = Math.Atan2(uy, ux) * 180.0 / Math.PI;

        // 入れ子のループは中心を保ったまま、番号の分だけ左上へ広げる
        var selfLoopInset = (SelfLoopWidth - SelfLoopSize) / 2;
        _selfLoopLeft = Source.X + Source.Width - 20 - selfLoopInset;
        _selfLoopTop = Source.Y - SelfLoopSize / 2 - selfLoopInset;

        if (IsSelfRelationship)
        {
            if (_laneCount <= 1)
            {
                _labelX = _selfLoopLeft + SelfLoopWidth / 2 + SelfLoopLabelOffsetX;
                _labelY = _selfLoopTop + SelfLoopHeight / 2;
            }
            else
            {
                _labelX = _selfLoopLeft + SelfLoopWidth / 2;
                _labelY = _selfLoopTop;
            }
        }
        else if (_laneCount <= 1)
        {
            _labelX = (_x1 + _x2) / 2;
            _labelY = (_y1 + _y2) / 2;
        }
        else
        {
            (_labelX, _labelY) = LaneLabelPosition();
        }
    }

    /// <summary>番号に応じて線を平行にずらす量（x, y）を返す</summary>
    /// <remarks>
    /// <para>
    /// 向きの基準は、組の基準のリレーション（図の並びで最初のもの）の親（起点）から子（終点）への向き。
    /// 番号が大きい線ほど、その向きの右手の側（y が下向きの画面で、親が左・子が右なら下）へずれる。
    /// 逆向きのリレーションも同じ基準でずれるので、<c>A→B</c> と <c>B→A</c> も重ならない。
    /// 基準は表の動きについて回るので、子を親の周りで回しても線は途中で入れ替わらない。
    /// </para>
    /// <para>
    /// ずらしは全体の中央にそろえ（番号 i は (i − (n − 1) / 2) × 間隔）、間隔は <see cref="LaneSpacing"/>。
    /// 外側の線の中心がどちらかの表の矩形からはみ出す（はみ出す手前の <see cref="LaneShrinkRatio"/> を超える）ときだけ、
    /// 間隔をその中へ縮める。端点は矩形の境界の上に残る。
    /// 自己参照・本数 1・2 表の中心が同じ位置のときはずらさない。
    /// </para>
    /// </remarks>
    private (double X, double Y) LaneOffset()
    {
        if (IsSelfRelationship || _laneCount <= 1)
        {
            return (0, 0);
        }

        var (parent, child) = _laneReversed ? (Target, Source) : (Source, Target);
        var dx = child.X + child.Width / 2 - (parent.X + parent.Width / 2);
        var dy = child.Y + child.DisplayHeight / 2 - (parent.Y + parent.DisplayHeight / 2);
        var len = Math.Sqrt(dx * dx + dy * dy);

        if (len < 0.0001)
        {
            return (0, 0);
        }

        // 基準の向きの右手の法線（y が下向きの画面で、右向きなら下・下向きなら左）
        var normalX = -dy / len;
        var normalY = dx / len;
        var half = (_laneCount - 1) / 2.0;
        var room =
            Math.Min(RoomAlong(parent, normalX, normalY), RoomAlong(child, normalX, normalY))
            * LaneShrinkRatio;
        var spacing = Math.Min(LaneSpacing, room / half);
        var offset = (_laneIndex - half) * spacing;

        return (normalX * offset, normalY * offset);
    }

    /// <summary>表の中心から法線の向きへ動かして矩形の中に残る距離</summary>
    private static double RoomAlong(EntityViewModel entity, double normalX, double normalY)
    {
        var byX =
            Math.Abs(normalX) < 0.0001
                ? double.PositiveInfinity
                : (entity.Width / 2) / Math.Abs(normalX);
        var byY =
            Math.Abs(normalY) < 0.0001
                ? double.PositiveInfinity
                : (entity.DisplayHeight / 2) / Math.Abs(normalY);

        return Math.Min(byX, byY);
    }

    /// <summary>本数 2 以上のラベルの位置（ずらした線の上の、番号で決まる割合の点）</summary>
    /// <remarks>
    /// 割合 t = (i + 1) / (n + 1) を、組の基準の向き（基準の親の表の端点から子の表の端点へ）で測る。
    /// 縦に近い線でラベルが横に並んで重なるのを、線の向きにも散らして避ける。
    /// </remarks>
    private (double X, double Y) LaneLabelPosition()
    {
        var (ax, ay) = _laneReversed ? (_x2, _y2) : (_x1, _y1);
        var (bx, by) = _laneReversed ? (_x1, _y1) : (_x2, _y2);
        var t = (_laneIndex + 1) / (double)(_laneCount + 1);

        return (ax + (bx - ax) * t, ay + (by - ay) * t);
    }

    /// <summary>エンティティ中心をずらした点から相手方向へ伸ばした線と矩形境界の交点を返す</summary>
    /// <param name="source">線が出る表</param>
    /// <param name="target">相手の表</param>
    /// <param name="offsetX">中心からのずらし（x）</param>
    /// <param name="offsetY">中心からのずらし（y）</param>
    /// <remarks>
    /// 線の向きは 2 表の中心を結ぶ向き（ずらしても平行なので同じ）。
    /// ずらしが 0 なら中心から出る点で、自己参照時は右辺中央を返す。
    /// </remarks>
    private static (double x, double y) GetBoundaryPoint(
        EntityViewModel source,
        EntityViewModel target,
        double offsetX,
        double offsetY
    )
    {
        if (ReferenceEquals(source, target))
        {
            return (source.X + source.Width, source.Y + source.DisplayHeight / 2);
        }

        var sourceCenterX = source.X + source.Width / 2;
        var sourceCenterY = source.Y + source.DisplayHeight / 2;
        var targetCenterX = target.X + target.Width / 2;
        var targetCenterY = target.Y + target.DisplayHeight / 2;

        var dx = targetCenterX - sourceCenterX;
        var dy = targetCenterY - sourceCenterY;

        if (Math.Abs(dx) < 0.0001 && Math.Abs(dy) < 0.0001)
        {
            return (sourceCenterX, sourceCenterY);
        }

        // ずらした点から辺までの距離は、半幅（半高）からずらしの線の向きの成分を引いたもの
        var scaleX =
            Math.Abs(dx) < 0.0001
                ? double.PositiveInfinity
                : (source.Width / 2 - offsetX * Math.Sign(dx)) / Math.Abs(dx);
        var scaleY =
            Math.Abs(dy) < 0.0001
                ? double.PositiveInfinity
                : (source.DisplayHeight / 2 - offsetY * Math.Sign(dy)) / Math.Abs(dy);
        var scale = Math.Min(scaleX, scaleY);

        return (sourceCenterX + offsetX + dx * scale, sourceCenterY + offsetY + dy * scale);
    }

    /// <summary>起点側マーカーの中心 X</summary>
    public double SourceMarkerX => _sourceMarkerX;

    /// <summary>起点側マーカー描画領域の左上 X</summary>
    public double SourceMarkerLeft => SourceMarkerX - MarkerSize / 2;

    /// <summary>起点側マーカーの中心 Y</summary>
    public double SourceMarkerY => _sourceMarkerY;

    /// <summary>起点側マーカー描画領域の左上 Y</summary>
    public double SourceMarkerTop => SourceMarkerY - MarkerSize / 2;

    /// <summary>終点側マーカーの中心 X</summary>
    public double TargetMarkerX => _targetMarkerX;

    /// <summary>終点側マーカー描画領域の左上 X</summary>
    public double TargetMarkerLeft => TargetMarkerX - MarkerSize / 2;

    /// <summary>終点側マーカーの中心 Y</summary>
    public double TargetMarkerY => _targetMarkerY;

    /// <summary>終点側マーカー描画領域の左上 Y</summary>
    public double TargetMarkerTop => TargetMarkerY - MarkerSize / 2;

    /// <summary>起点マーカーをエンティティ側へ向けて回転させる角度（度）</summary>
    public double SourceMarkerAngle => _sourceMarkerAngle;

    /// <summary>終点マーカーをエンティティ側へ向けて回転させる角度（度）</summary>
    public double TargetMarkerAngle => _targetMarkerAngle;

    /// <summary>ラベルの中心 X（本数 1 は線の中点）</summary>
    public double LabelX => _labelX;

    /// <summary>ラベルの中心 Y（本数 1 は線の中点）</summary>
    public double LabelY => _labelY;

    /// <summary>自己参照リレーションかどうか</summary>
    public bool IsSelfRelationship => Source.Id == Target.Id;

    /// <summary>自己参照リレーション描画用のループを表示するかどうか</summary>
    public bool ShowSelfLoop => IsSelfRelationship;

    /// <summary>端点マーカーを表示するかどうか</summary>
    public bool ShowEndpointMarkers => !IsSelfRelationship;

    /// <summary>自己参照ループの左上 X 座標</summary>
    public double SelfLoopLeft => _selfLoopLeft;

    /// <summary>自己参照ループの左上 Y 座標</summary>
    public double SelfLoopTop => _selfLoopTop;

    /// <summary>自己参照ループの幅（番号ごとに <see cref="SelfLoopLaneStep"/> ずつ大きい）</summary>
    public double SelfLoopWidth =>
        IsSelfRelationship ? SelfLoopSize + SelfLoopLaneStep * _laneIndex : SelfLoopSize;

    /// <summary>自己参照ループの高さ（幅と同じ）</summary>
    public double SelfLoopHeight => SelfLoopWidth;

    // ===== 種別ごとのマーカー種類 =====

    /// <summary>端点マーカーの種類</summary>
    public enum MarkerKind
    {
        /// <summary>「1」を表す（短い縦棒）</summary>
        One,

        /// <summary>「多」を表す（鳥の足 crow's foot）</summary>
        Many,
    }

    /// <summary>起点側マーカーの種類</summary>
    public MarkerKind SourceMarker =>
        Type switch
        {
            RelationshipType.OneToOne => MarkerKind.One,
            RelationshipType.OneToMany => MarkerKind.One,
            RelationshipType.ManyToMany => MarkerKind.Many,
            _ => MarkerKind.One,
        };

    /// <summary>終点側マーカーの種類</summary>
    public MarkerKind TargetMarker =>
        Type switch
        {
            RelationshipType.OneToOne => MarkerKind.One,
            RelationshipType.OneToMany => MarkerKind.Many,
            RelationshipType.ManyToMany => MarkerKind.Many,
            _ => MarkerKind.One,
        };

    /// <summary>線上に表示するラベルテキスト（種別に応じた多重度表記）</summary>
    public string Label =>
        Type switch
        {
            RelationshipType.OneToOne => "1―1",
            RelationshipType.OneToMany => "1―N",
            RelationshipType.ManyToMany => "N―N",
            _ => string.Empty,
        };

    /// <summary>現在の状態をモデルへコピーして返す</summary>
    /// <remarks>
    /// 列ペアは正本をそのまま複製して載せる（空リスト＝外部キー句を作らないリレーション）。
    /// 複合外部キーは 2 組以上のペアがそのまま往復する。
    /// </remarks>
    public Relationship ToModel() =>
        new()
        {
            Id = Id,
            SourceEntityId = Source.Id,
            TargetEntityId = Target.Id,
            Type = Type,
            ColumnPairs = _columnPairs.Select(pair => pair.Clone()).ToList(),
            ConstraintName = ConstraintName,
            OnDelete = OnDelete,
            OnUpdate = OnUpdate,
            IsLogical = IsLogical,
            ExcludeFromGraphSave = ExcludeFromGraphSave,
        };

    /// <summary>両端エンティティ・カラムへの購読状態（<see cref="Attach"/> / <see cref="Detach"/> の多重実行ガード）</summary>
    /// <remarks>
    /// 生成直後は購読済み（コンストラクタが <see cref="Attach"/> を呼ぶ）。
    /// 図への追加通知（<c>CollectionChanged</c>）でも <see cref="Attach"/> が呼ばれるため、
    /// このフラグがないと「新規生成 → コレクションへ追加」の経路で購読が二重になり通知が 2 回走る。
    /// </remarks>
    private bool _isAttached;

    /// <summary>両端エンティティ・カラムへの購読を確立する（図へ復帰したリレーションの端点追従を戻す）</summary>
    /// <remarks>
    /// <see cref="Detach"/> と対になる購読処理の単一正本で、購読済みなら何もしない（二重購読ガード）。
    /// 購読が切れている間に端点が移動している可能性があるため、幾何を計算し直して通知する。
    /// 列選択の整合化（<see cref="EnsureColumnSelectionConsistency"/>）はここでは行わない
    /// ＝ Undo による復元時に既存の列選択を消さないため（生成時のみコンストラクタが実行する）。
    /// </remarks>
    public void Attach()
    {
        if (_isAttached)
        {
            return;
        }

        _isAttached = true;

        Source.PropertyChanged += OnEndpointChanged;
        Source.Columns.CollectionChanged += OnColumnsCollectionChanged;

        foreach (var column in Source.Columns)
        {
            column.PropertyChanged += OnColumnPropertyChanged;
        }

        // 自己参照（Source と Target が同一インスタンス）では Target 側は同じ発生源のため購読しない
        // （張ると同一ハンドラが 2 本になり、端点移動 1 回で通知・幾何再計算が 2 回走る）
        if (!ReferenceEquals(Source, Target))
        {
            Target.PropertyChanged += OnEndpointChanged;
            Target.Columns.CollectionChanged += OnColumnsCollectionChanged;

            foreach (var column in Target.Columns)
            {
                column.PropertyChanged += OnColumnPropertyChanged;
            }
        }

        UpdateGeometry();
        NotifyGeometryChanged();
    }

    /// <summary>両端エンティティ・カラムへの購読をすべて解除する（画面リセットや破棄時のリーク防止）</summary>
    /// <remarks>未購読なら何もしない（<see cref="Attach"/> と対称の多重実行ガード）。</remarks>
    public void Detach()
    {
        if (!_isAttached)
        {
            return;
        }

        _isAttached = false;

        Source.PropertyChanged -= OnEndpointChanged;
        Source.Columns.CollectionChanged -= OnColumnsCollectionChanged;

        foreach (var column in Source.Columns)
        {
            column.PropertyChanged -= OnColumnPropertyChanged;
        }

        // 自己参照では Target 側を購読していないため、解除も Attach() と同じ条件で括る
        if (!ReferenceEquals(Source, Target))
        {
            Target.PropertyChanged -= OnEndpointChanged;
            Target.Columns.CollectionChanged -= OnColumnsCollectionChanged;

            foreach (var column in Target.Columns)
            {
                column.PropertyChanged -= OnColumnPropertyChanged;
            }
        }
    }
}

/// <summary>外部キーを構成する列ペア 1 組を表す編集行（親列＋子列のコンボボックス 1 行分）</summary>
/// <remarks>
/// 正本はリレーション側の列ペア一覧で、この行は導出表示にすぎない。
/// <see cref="SelectedSourceColumn"/> / <see cref="SelectedTargetColumn"/> のユーザー操作による変更だけを
/// リレーションへ通知し、正本からの反映（<see cref="ApplySelection"/>）では通知しない。
/// UNIQUE 制約の構成列行と違い <b>1 行に 2 つの選択が要る</b>ため、片側だけ選ばれた行は
/// 未確定（<see cref="IsPendingSlot"/>）のままモデルへ載らない。
/// </remarks>
public sealed class RelationshipColumnPairViewModel : ObservableObject
{
    /// <summary>この行が属するリレーション</summary>
    public RelationshipViewModel Relationship { get; }

    /// <summary>親列の選択候補（他行が使っていない候補キー列＋自行の現在選択。現在選択は候補キーでなくても残る）</summary>
    public ObservableCollection<ColumnViewModel> AvailableSourceColumns { get; } = new();

    /// <summary>子列の選択候補（他行が使っていない列＋自行の現在選択）</summary>
    public ObservableCollection<ColumnViewModel> AvailableTargetColumns { get; } = new();

    /// <summary>選択中の親（被参照）カラム</summary>
    private ColumnViewModel? _selectedSourceColumn;

    /// <summary>選択中の子（外部キー）カラム</summary>
    private ColumnViewModel? _selectedTargetColumn;

    /// <summary>正本からの反映中かどうか（この間の変更はリレーションへ通知しない）</summary>
    private bool _isApplyingModelState;

    /// <summary>行リストから外された後かどうか（外れた行の後片付けで正本を触らないためのガード）</summary>
    private bool _isDetached;

    /// <summary>まだ正本へ確定していない行かどうか</summary>
    private bool _isPendingSlot;

    /// <summary><see cref="RelationshipColumnPairViewModel"/> を生成する</summary>
    public RelationshipColumnPairViewModel(RelationshipViewModel relationship)
    {
        Relationship = relationship;
    }

    /// <summary>この行が指す親（被参照）カラム</summary>
    public ColumnViewModel? SelectedSourceColumn
    {
        get => _selectedSourceColumn;
        set
        {
            if (ReferenceEquals(_selectedSourceColumn, value))
            {
                return;
            }

            _selectedSourceColumn = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsSourceColumnUnselected));
            NotifySelectionEdited();
        }
    }

    /// <summary>この行が指す子（外部キー）カラム</summary>
    public ColumnViewModel? SelectedTargetColumn
    {
        get => _selectedTargetColumn;
        set
        {
            if (ReferenceEquals(_selectedTargetColumn, value))
            {
                return;
            }

            _selectedTargetColumn = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsTargetColumnUnselected));
            NotifySelectionEdited();
        }
    }

    /// <summary>まだ正本へ確定していない行かどうか（＋で足した空スロット。× は履歴を残さず破棄する）</summary>
    public bool IsPendingSlot => _isPendingSlot;

    /// <summary>親列が未選択かどうか（プレースホルダー表示の判定）</summary>
    public bool IsSourceColumnUnselected => _selectedSourceColumn is null;

    /// <summary>子列が未選択かどうか（プレースホルダー表示の判定）</summary>
    public bool IsTargetColumnUnselected => _selectedTargetColumn is null;

    /// <summary>ユーザー操作による選択変更をリレーションへ通知する（正本反映中・切り離し後は何もしない）</summary>
    private void NotifySelectionEdited()
    {
        if (_isApplyingModelState || _isDetached)
        {
            return;
        }

        Relationship.NotifyColumnPairSelectionEdited(this);
    }

    /// <summary>正本の列ペアをこの行へ反映する（リレーションへの通知は行わない）</summary>
    internal void ApplySelection(
        ColumnViewModel? sourceColumn,
        ColumnViewModel? targetColumn,
        bool isPendingSlot
    )
    {
        _isApplyingModelState = true;

        try
        {
            SelectedSourceColumn = sourceColumn;
            SelectedTargetColumn = targetColumn;
        }
        finally
        {
            _isApplyingModelState = false;
        }

        if (_isPendingSlot != isPendingSlot)
        {
            _isPendingSlot = isPendingSlot;
            OnPropertyChanged(nameof(IsPendingSlot));
        }
    }

    /// <summary>この行を行リストから外れたものとして無効化する</summary>
    internal void Detach() => _isDetached = true;

    /// <summary>これから当てる選択を、まだ無ければ候補へ足す（並びと余りは後の絞り込みが整える）</summary>
    internal void IncludeInCandidates(ColumnViewModel? sourceColumn, ColumnViewModel? targetColumn)
    {
        if (sourceColumn is not null && !AvailableSourceColumns.Contains(sourceColumn))
        {
            AvailableSourceColumns.Add(sourceColumn);
        }

        if (targetColumn is not null && !AvailableTargetColumns.Contains(targetColumn))
        {
            AvailableTargetColumns.Add(targetColumn);
        }
    }

    /// <summary>親列の選択候補を差分だけ入れ替える（並びは所有エンティティのカラム順）</summary>
    internal void SyncAvailableSourceColumns(IEnumerable<ColumnViewModel> columns) =>
        CandidateListSync.SyncTo(AvailableSourceColumns, columns);

    /// <summary>子列の選択候補を差分だけ入れ替える（並びは所有エンティティのカラム順）</summary>
    internal void SyncAvailableTargetColumns(IEnumerable<ColumnViewModel> columns) =>
        CandidateListSync.SyncTo(AvailableTargetColumns, columns);
}
