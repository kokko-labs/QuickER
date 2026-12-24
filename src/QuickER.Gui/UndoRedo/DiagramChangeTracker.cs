using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using QuickER.Model;
using QuickER.ViewModels;

namespace QuickER.UndoRedo;

/// <summary>
/// エンティティ・カラム・リレーションのプロパティ変更を追跡し
/// Undo / Redo 用のスナップショット差分をコマンドとして UndoRedo スタックへ積むクラス
/// </summary>
/// <remarks>
/// コレクションへの項目の出入りは所有者（<see cref="ViewModels.MainViewModel"/>）からの
/// Attach / Detach 呼び出しで通知を受ける。
/// </remarks>
public sealed class DiagramChangeTracker
{
    /// <summary>追跡対象とするエンティティのプロパティ群</summary>
    private static readonly ITrackedProperty[] TrackedEntityProperties =
    [
        new TrackedProperty<EntityViewModel>(
            nameof(EntityViewModel.TableName),
            x => x.TableName,
            (x, v) => x.ApplyTableName((string)v!)
        ),
        new TrackedProperty<EntityViewModel>(
            nameof(EntityViewModel.Memo),
            x => x.Memo,
            (x, v) => x.Memo = (string)v!
        ),
        new TrackedProperty<EntityViewModel>(
            nameof(EntityViewModel.Description),
            x => x.Description,
            (x, v) => x.Description = (string)v!
        ),
        new TrackedProperty<EntityViewModel>(
            nameof(EntityViewModel.ExcludeFromSync),
            x => x.ExcludeFromSync,
            (x, v) => x.ExcludeFromSync = (bool)v!
        ),
        new TrackedProperty<EntityViewModel>(
            nameof(EntityViewModel.TitleBackgroundColor),
            x => x.TitleBackgroundColor,
            (x, v) => x.TitleBackgroundColor = (string)v!
        ),
    ];

    /// <summary>リレーションの列ペアをスナップショットへ載せるための擬似プロパティ名</summary>
    /// <remarks>
    /// <b>実在するプロパティ名と一致させない</b>のが要件。<c>PropertyChanged</c> でこの名前が流れない限り
    /// 単発プロパティ経路（<see cref="TrackPropertyChange"/>）では拾われず、種別変更のグループ記録
    /// （<see cref="PushGroupedPropertyChanges"/>）と、内蔵チャットの <c>set_relationship_property</c> の 1 履歴
    /// （<c>MainViewModel.ApplyRelationshipRedefinition</c>）でだけ使われる。列ペアの通常の編集は専用コマンド
    /// （<see cref="ChangeRelationshipColumnPairsCommand"/>）に一本化しており、二重記録を避けるため。
    /// </remarks>
    internal const string RelationshipColumnPairsKey = "ColumnPairs(snapshot)";

    /// <summary>追跡対象とするリレーションのプロパティ群</summary>
    private static readonly ITrackedProperty[] TrackedRelationshipProperties =
    [
        new TrackedProperty<RelationshipViewModel>(
            nameof(RelationshipViewModel.Type),
            x => x.Type,
            (x, v) => x.Type = (RelationshipType)v!
        ),
        // 種別を多対多へ変えると列ペアが全クリアされるため、種別と同じ 1 履歴で往復できるよう同梱する
        new TrackedProperty<RelationshipViewModel>(
            RelationshipColumnPairsKey,
            x => x.SnapshotColumnPairs(),
            (x, v) => x.SetColumnPairs((IReadOnlyList<RelationshipColumnPair>)v!)
        ),
        new TrackedProperty<RelationshipViewModel>(
            nameof(RelationshipViewModel.ConstraintName),
            x => x.ConstraintName,
            (x, v) => x.ApplyConstraintName((string?)v)
        ),
        new TrackedProperty<RelationshipViewModel>(
            nameof(RelationshipViewModel.OnDelete),
            x => x.OnDelete,
            (x, v) => x.OnDelete = (ForeignKeyReferentialAction)v!
        ),
        new TrackedProperty<RelationshipViewModel>(
            nameof(RelationshipViewModel.OnUpdate),
            x => x.OnUpdate,
            (x, v) => x.OnUpdate = (ForeignKeyReferentialAction)v!
        ),
        new TrackedProperty<RelationshipViewModel>(
            nameof(RelationshipViewModel.IsLogical),
            x => x.IsLogical,
            (x, v) => x.IsLogical = (bool)v!
        ),
        new TrackedProperty<RelationshipViewModel>(
            nameof(RelationshipViewModel.ExcludeFromGraphSave),
            x => x.ExcludeFromGraphSave,
            (x, v) => x.ExcludeFromGraphSave = (bool)v!
        ),
    ];

    /// <summary>追跡対象とするカラムのプロパティ群</summary>
    private static readonly ITrackedProperty[] TrackedColumnProperties =
    [
        new TrackedProperty<ColumnViewModel>(
            nameof(ColumnViewModel.Name),
            x => x.Name,
            (x, v) => x.ApplyName((string)v!)
        ),
        new TrackedProperty<ColumnViewModel>(
            nameof(ColumnViewModel.DataType),
            x => x.DataType,
            (x, v) => x.DataType = (string)v!
        ),
        new TrackedProperty<ColumnViewModel>(
            nameof(ColumnViewModel.IsPrimaryKey),
            x => x.IsPrimaryKey,
            (x, v) => x.IsPrimaryKey = (bool)v!
        ),
        new TrackedProperty<ColumnViewModel>(
            nameof(ColumnViewModel.IsForeignKey),
            x => x.IsForeignKey,
            (x, v) => x.IsForeignKey = (bool)v!
        ),
        new TrackedProperty<ColumnViewModel>(
            nameof(ColumnViewModel.IsNullable),
            x => x.IsNullable,
            (x, v) => x.IsNullable = (bool)v!
        ),
        new TrackedProperty<ColumnViewModel>(
            nameof(ColumnViewModel.Description),
            x => x.Description,
            (x, v) => x.Description = (string)v!
        ),
    ];

    /// <summary>追跡対象とする一意制約のプロパティ群</summary>
    /// <remarks>
    /// 構成列（ColumnIds）は順序付きの一覧でプロパティ差分に馴染まないため、専用コマンド
    /// （<see cref="ChangeUniqueConstraintColumnsCommand"/>）で履歴化する。ここでは制約名と論理の印だけを追跡する。
    /// </remarks>
    private static readonly ITrackedProperty[] TrackedUniqueConstraintProperties =
    [
        new TrackedProperty<UniqueConstraintViewModel>(
            nameof(UniqueConstraintViewModel.Name),
            x => x.Name,
            (x, v) => x.ApplyName((string)v!)
        ),
        new TrackedProperty<UniqueConstraintViewModel>(
            nameof(UniqueConstraintViewModel.IsLogical),
            x => x.IsLogical,
            (x, v) => x.IsLogical = (bool)v!
        ),
    ];

    /// <summary>差分コマンドを積む Undo / Redo スタック</summary>
    private readonly UndoRedoManager _undoRedo;

    /// <summary>追跡対象のエンティティコレクション</summary>
    private readonly ObservableCollection<EntityViewModel> _entities;

    /// <summary>追跡対象のリレーションコレクション</summary>
    private readonly ObservableCollection<RelationshipViewModel> _relationships;

    /// <summary>リレーションに基づく外部キー列ルールを適用するアクション</summary>
    private readonly Action _applyRelationshipColumnRules;

    /// <summary>
    /// ユーザー編集でカラム名が変更されたときに通知するコールバック（カラム・旧名・新名）
    /// </summary>
    /// <remarks>
    /// 名前付きクエリ条件の列参照書き換えに用いる。カラム名の Undo / Redo でも、戻る・進む向きの新旧名で通知する
    /// （<see cref="CreateAfterPropertyApplyAction"/>）。一括置換など追跡停止中の変更では発火しない。
    /// </remarks>
    private readonly Action<ColumnViewModel, string, string> _onColumnRenamed;

    /// <summary>
    /// ユーザー編集で名前（テーブル名・カラム名・外部キーの制約名・一意制約の名前）が確定したときに発火する（対象・元の名前・新しい名前）
    /// </summary>
    /// <remarks>
    /// 履歴へ積んだ編集だけで発火する＝Undo / Redo の適用・一括置換など追跡停止中の変更では発火しない
    /// （名前の長さの警告などを、利用者が名前を確定した瞬間にだけ出すため）。カラム名では、名前付きクエリの条件が追従するより前に発火する。
    /// </remarks>
    public event Action<object, string?, string>? NameEdited;

    /// <summary>対象オブジェクトごとの直近スナップショット（プロパティ名 → 値）</summary>
    /// <remarks>変更前後の差分算出に用いる。</remarks>
    private readonly Dictionary<object, Dictionary<string, object?>> _trackedPropertySnapshots =
        new();

    /// <summary>追跡を一時停止中かどうか（Undo / Redo の再適用中に多重記録を防ぐ）</summary>
    private bool _suspendUndoTracking;

    /// <summary>主キーの切り替えの最中のカラム（連動する NULL 許容の変更を、単発の履歴にしない）</summary>
    /// <remarks>
    /// 主キー化は NULL 許容を連動して落とす。その変更は主キーの変更と同じ 1 履歴
    /// （<see cref="PushGroupedPropertyChanges"/>）に畳むので、切り替えの最中だけ単発の追跡を止める。
    /// 切り替えの外の NULL 許容の変更は単発の履歴にする。
    /// <c>IsPrimaryKeyChanging</c> と <c>IsPrimaryKeyChangeCompleted</c> は必ず対で呼ばれる前提
    /// （生成コードの <c>OnIsPrimaryKeyChanging</c> → 値の設定 → <c>OnIsPrimaryKeyChanged</c> の順で、間の例外は想定しない）。
    /// 対にならないと集合に残り、そのカラムの NULL 許容の変更が以後ずっと履歴に残らなくなる。
    /// </remarks>
    private readonly HashSet<ColumnViewModel> _columnsChangingPrimaryKey = new(
        ReferenceEqualityComparer.Instance
    );

    /// <summary>種別の変更の最中のリレーション（連動する参照アクション・列ペアの変更を、単発の履歴にしない）</summary>
    /// <remarks>
    /// 種別を多対多へ変えると参照アクションが既定値へ戻る。その変更は種別の変更と同じ 1 履歴に畳むので、
    /// 変更の最中だけ単発の追跡を止める（単発で積むと、Undo 1 回では参照アクションが戻らず、
    /// 畳んだ履歴の変更前スナップショットも書き換わる）。
    /// <c>TypeChanging</c> と <c>TypeChangeCompleted</c> は必ず対で呼ばれる前提（間の例外は想定しない）。
    /// 対にならないと集合に残り、そのリレーションの変更が以後ずっと履歴に残らなくなる。
    /// </remarks>
    private readonly HashSet<RelationshipViewModel> _relationshipsChangingType = new(
        ReferenceEqualityComparer.Instance
    );

    /// <summary><see cref="DiagramChangeTracker"/> を生成する</summary>
    /// <param name="undoRedo">Undo / Redo スタック</param>
    /// <param name="entities">追跡対象のエンティティコレクション</param>
    /// <param name="relationships">追跡対象のリレーションコレクション</param>
    /// <param name="applyRelationshipColumnRules">リレーションに基づくカラムルール適用アクション</param>
    /// <param name="onColumnRenamed">カラム名変更時に呼び出すコールバック（カラム・旧名・新名）</param>
    public DiagramChangeTracker(
        UndoRedoManager undoRedo,
        ObservableCollection<EntityViewModel> entities,
        ObservableCollection<RelationshipViewModel> relationships,
        Action applyRelationshipColumnRules,
        Action<ColumnViewModel, string, string> onColumnRenamed
    )
    {
        _undoRedo = undoRedo;
        _entities = entities;
        _relationships = relationships;
        _applyRelationshipColumnRules = applyRelationshipColumnRules;
        _onColumnRenamed = onColumnRenamed;
    }

    /// <summary>エンティティとその配下カラムの変更追跡を開始する</summary>
    public void AttachEntity(EntityViewModel entity)
    {
        entity.PropertyChanged += OnTrackedEntityPropertyChanged;
        entity.Columns.CollectionChanged += OnEntityColumnsCollectionChanged;
        entity.UniqueConstraints.CollectionChanged += OnEntityUniqueConstraintsCollectionChanged;
        CaptureTrackedProperties(entity, TrackedEntityProperties);

        foreach (var column in entity.Columns)
        {
            AttachColumn(column);
        }

        foreach (var constraint in entity.UniqueConstraints)
        {
            AttachUniqueConstraint(constraint);
        }
    }

    /// <summary>エンティティとその配下カラム・一意制約の変更追跡を終了する</summary>
    public void DetachEntity(EntityViewModel entity)
    {
        entity.PropertyChanged -= OnTrackedEntityPropertyChanged;
        entity.Columns.CollectionChanged -= OnEntityColumnsCollectionChanged;
        entity.UniqueConstraints.CollectionChanged -= OnEntityUniqueConstraintsCollectionChanged;

        foreach (var column in entity.Columns)
        {
            DetachColumn(column);
        }

        foreach (var constraint in entity.UniqueConstraints)
        {
            DetachUniqueConstraint(constraint);
        }

        _trackedPropertySnapshots.Remove(entity);
    }

    /// <summary>一意制約単体の変更追跡を開始する</summary>
    private void AttachUniqueConstraint(UniqueConstraintViewModel constraint)
    {
        constraint.PropertyChanged += OnTrackedUniqueConstraintPropertyChanged;
        CaptureTrackedProperties(constraint, TrackedUniqueConstraintProperties);
    }

    /// <summary>一意制約単体の変更追跡を終了する</summary>
    private void DetachUniqueConstraint(UniqueConstraintViewModel constraint)
    {
        constraint.PropertyChanged -= OnTrackedUniqueConstraintPropertyChanged;
        _trackedPropertySnapshots.Remove(constraint);
    }

    /// <summary>カラム単体の変更追跡を開始する</summary>
    private void AttachColumn(ColumnViewModel column)
    {
        column.IsPrimaryKeyChanging += OnColumnIsPrimaryKeyChanging;
        column.IsPrimaryKeyChangeCompleted += OnColumnIsPrimaryKeyChangeCompleted;
        column.PropertyChanged += OnTrackedColumnPropertyChanged;
        CaptureTrackedProperties(column, TrackedColumnProperties);
    }

    /// <summary>カラム単体の変更追跡を終了する</summary>
    private void DetachColumn(ColumnViewModel column)
    {
        column.IsPrimaryKeyChanging -= OnColumnIsPrimaryKeyChanging;
        column.IsPrimaryKeyChangeCompleted -= OnColumnIsPrimaryKeyChangeCompleted;
        column.PropertyChanged -= OnTrackedColumnPropertyChanged;
        _trackedPropertySnapshots.Remove(column);
        _columnsChangingPrimaryKey.Remove(column);
    }

    /// <summary>リレーションの変更追跡を開始する</summary>
    public void AttachRelationship(RelationshipViewModel relationship)
    {
        relationship.TypeChanging += OnRelationshipTypeChanging;
        relationship.TypeChangeCompleted += OnRelationshipTypeChangeCompleted;
        relationship.PropertyChanged += OnRelationshipPropertyChanged;
        CaptureTrackedProperties(relationship, TrackedRelationshipProperties);
    }

    /// <summary>リレーションの変更追跡を終了する</summary>
    public void DetachRelationship(RelationshipViewModel relationship)
    {
        relationship.TypeChanging -= OnRelationshipTypeChanging;
        relationship.TypeChangeCompleted -= OnRelationshipTypeChangeCompleted;
        relationship.PropertyChanged -= OnRelationshipPropertyChanged;
        _trackedPropertySnapshots.Remove(relationship);
        _relationshipsChangingType.Remove(relationship);
    }

    /// <summary>テスト専用: 指定対象の基準スナップショットを保持している（＝追跡中）かどうか</summary>
    /// <remarks>
    /// 図の一括置換で旧要素の追跡が終了することを、辞書の残留という形で直接観測するための内部シーム。
    /// 残留はリーク（旧 VM のプロパティ変更が生きた Undo スタックへ幽霊コマンドを積む）と同義で、
    /// ビルドでも型検査でも出ないため観測点を設ける。
    /// </remarks>
    internal bool IsTrackedForTests(object target) => _trackedPropertySnapshots.ContainsKey(target);

    /// <summary>Undo 追跡を一時停止して <paramref name="action"/> を実行し、終了後にスナップショットを更新する</summary>
    /// <param name="action">追跡を止めて実行する処理</param>
    /// <remarks>
    /// スナップショットの再取得は<b>最外側の呼び出しの終了時だけ</b>行う。入れ子の内側で取り直しても、
    /// 外側の終了時の全要素の再取得が必ず上書きするため最終状態は変わらず、追跡停止中のハンドラは
    /// スナップショットを読まない（停止中は早期 return する）。内側でも取り直すと、図の一括置換で
    /// リレーションを 1 本足すたびに全要素を取り直すことになり、開く時間が要素数の積で伸びる。
    /// 取り直しは対象を除かずに全要素へ行う（変更した対象も現在値が正しい基準になる。除くと、外側の
    /// 追跡停止が無い経路で、その対象の基準だけが変更前の値に残り、続く変更の記録を取りこぼす）。
    /// </remarks>
    public void RunWithoutTracking(Action action)
    {
        var old = _suspendUndoTracking;
        _suspendUndoTracking = true;

        try
        {
            action();
        }
        finally
        {
            _suspendUndoTracking = old;

            if (!old)
            {
                RefreshTrackedPropertySnapshots();
            }
        }
    }

    /// <summary>テスト専用: 全要素のスナップショット再取得を行った回数</summary>
    internal int SnapshotRefreshCountForTests { get; private set; }

    /// <summary>エンティティのカラム増減に追従し、出入りしたカラムの追跡を着脱する</summary>
    private void OnEntityColumnsCollectionChanged(
        object? sender,
        NotifyCollectionChangedEventArgs e
    )
    {
        if (e.OldItems is not null)
        {
            foreach (ColumnViewModel column in e.OldItems)
            {
                DetachColumn(column);
            }
        }

        if (e.NewItems is not null)
        {
            foreach (ColumnViewModel column in e.NewItems)
            {
                AttachColumn(column);
            }
        }
    }

    /// <summary>エンティティの一意制約増減に追従し、出入りした制約の追跡を着脱する</summary>
    private void OnEntityUniqueConstraintsCollectionChanged(
        object? sender,
        NotifyCollectionChangedEventArgs e
    )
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
    }

    /// <summary>一意制約のプロパティ変更（制約名）を追跡する</summary>
    private void OnTrackedUniqueConstraintPropertyChanged(
        object? sender,
        PropertyChangedEventArgs e
    )
    {
        TrackPropertyChange(sender, e, TrackedUniqueConstraintProperties);
    }

    /// <summary>IsPrimaryKey 変更直前に変更前の全プロパティスナップショットを取得する</summary>
    private void OnColumnIsPrimaryKeyChanging(object? sender, EventArgs e)
    {
        if (sender is ColumnViewModel column && !_suspendUndoTracking)
        {
            CaptureTrackedProperties(column, TrackedColumnProperties);
            _columnsChangingPrimaryKey.Add(column);
        }
    }

    /// <summary>IsPrimaryKey の連動変更完了後にスナップショット差分を Undo スタックへ Push する</summary>
    private void OnColumnIsPrimaryKeyChangeCompleted(object? sender, EventArgs e)
    {
        if (sender is ColumnViewModel changed)
        {
            _columnsChangingPrimaryKey.Remove(changed);
        }

        if (sender is ColumnViewModel column && !_suspendUndoTracking)
        {
            PushGroupedPropertyChanges(
                column,
                TrackedColumnProperties,
                afterPush: () => _applyRelationshipColumnRules()
            );
        }
    }

    /// <summary>カラムのプロパティ変更を追跡し、外部キー化に伴うルール再適用を行う</summary>
    private void OnTrackedColumnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not ColumnViewModel column)
        {
            return;
        }

        if (_suspendUndoTracking)
        {
            return;
        }

        // IsPrimaryKey の変更と、その最中の連動（NULL 許容）は IsPrimaryKeyChanging/IsPrimaryKeyChangeCompleted
        // イベントで 1 履歴に畳むためスキップする。切り替えの外の NULL 許容の変更は、ほかのプロパティと同じく単発で記録する
        if (
            e.PropertyName == nameof(ColumnViewModel.IsPrimaryKey)
            || (
                e.PropertyName == nameof(ColumnViewModel.IsNullable)
                && _columnsChangingPrimaryKey.Contains(column)
            )
        )
        {
            return;
        }

        TrackPropertyChange(sender, e, TrackedColumnProperties);

        // 外部キー化の切り替えはリレーション側の整合性に影響するためルールを再適用する
        if (e.PropertyName == nameof(ColumnViewModel.IsForeignKey))
        {
            _applyRelationshipColumnRules();
        }
    }

    /// <summary>エンティティのプロパティ変更を追跡する</summary>
    private void OnTrackedEntityPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        TrackPropertyChange(sender, e, TrackedEntityProperties);
    }

    /// <summary>Relationship.Type 変更直前に変更前の全プロパティスナップショットを取得する</summary>
    private void OnRelationshipTypeChanging(object? sender, EventArgs e)
    {
        if (sender is RelationshipViewModel relationship && !_suspendUndoTracking)
        {
            CaptureTrackedProperties(relationship, TrackedRelationshipProperties);
            _relationshipsChangingType.Add(relationship);
        }
    }

    /// <summary>Type の連動変更完了後にスナップショット差分を Undo スタックへ Push する</summary>
    private void OnRelationshipTypeChangeCompleted(object? sender, EventArgs e)
    {
        if (sender is RelationshipViewModel changed)
        {
            _relationshipsChangingType.Remove(changed);
        }

        if (sender is RelationshipViewModel relationship && !_suspendUndoTracking)
        {
            PushGroupedPropertyChanges(
                relationship,
                TrackedRelationshipProperties,
                afterPush: () => _applyRelationshipColumnRules()
            );
        }
    }

    /// <summary>リレーションのプロパティ変更を追跡し、外部キー列ルールを再適用する</summary>
    private void OnRelationshipPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not RelationshipViewModel relationship)
        {
            return;
        }

        if (_suspendUndoTracking)
        {
            return;
        }

        // Type の変更と、その最中の連動（参照アクション・列ペア）は TypeChanging/TypeChangeCompleted イベントで
        // 1 履歴に畳むためスキップする
        if (
            e.PropertyName == nameof(RelationshipViewModel.Type)
            || _relationshipsChangingType.Contains(relationship)
        )
        {
            return;
        }

        TrackPropertyChange(sender, e, TrackedRelationshipProperties);
    }

    /// <summary>プロパティが DDL の識別子になる名前か（テーブル名・カラム名・外部キーの制約名・一意制約の名前）</summary>
    private static bool IsNameProperty(object target, string propertyName) =>
        (target is EntityViewModel && propertyName == nameof(EntityViewModel.TableName))
        || (target is ColumnViewModel && propertyName == nameof(ColumnViewModel.Name))
        || (
            target is RelationshipViewModel
            && propertyName == nameof(RelationshipViewModel.ConstraintName)
        )
        || (
            target is UniqueConstraintViewModel
            && propertyName == nameof(UniqueConstraintViewModel.Name)
        );

    /// <summary>追跡一覧から名前の一致するプロパティを探す（無ければ null）</summary>
    /// <remarks>変更通知のたびに走るため、LINQ のクロージャ・列挙子を作らない。</remarks>
    private static ITrackedProperty? FindTrackedProperty(
        IReadOnlyList<ITrackedProperty> trackedProperties,
        string? propertyName
    )
    {
        for (var i = 0; i < trackedProperties.Count; i++)
        {
            if (trackedProperties[i].Name == propertyName)
            {
                return trackedProperties[i];
            }
        }

        return null;
    }

    /// <summary>単一プロパティの変更差分を <see cref="PropertyChangeCommand"/> として記録する</summary>
    private void TrackPropertyChange(
        object? sender,
        PropertyChangedEventArgs e,
        IReadOnlyList<ITrackedProperty> trackedProperties
    )
    {
        // 変更通知のたびに走る経路なので、安い判定を先にし、引き当てもクロージャを作らずに回す
        if (_suspendUndoTracking || sender is null)
        {
            return;
        }

        var property = FindTrackedProperty(trackedProperties, e.PropertyName);

        if (property is null)
        {
            return;
        }

        // スナップショット未取得時は記録せず現在値を基準として取り込み直す
        if (
            !_trackedPropertySnapshots.TryGetValue(sender, out var snapshots)
            || !snapshots.TryGetValue(property.Name, out var oldValue)
        )
        {
            CaptureTrackedProperties(sender, trackedProperties);
            return;
        }

        var newValue = property.GetValue(sender);

        // 実質的に値が変わっていなければ履歴を汚さない
        if (Equals(oldValue, newValue))
        {
            return;
        }

        _undoRedo.Push(
            new PropertyChangeCommand(
                sender,
                property,
                oldValue,
                newValue,
                CreateAfterPropertyApplyAction(sender, property.Name, oldValue, newValue)
            )
        );
        snapshots[property.Name] = newValue;

        if (newValue is string editedName && IsNameProperty(sender, property.Name))
        {
            NameEdited?.Invoke(sender, oldValue as string, editedName);
        }

        // カラム名のユーザー編集は、名前付きクエリ条件の列参照書き換えのため所有側へ通知する
        // （追跡停止中＝一括置換ではこの経路を通らないため発火しない。Undo / Redo の通知はコマンドの後処理が出す）
        if (
            sender is ColumnViewModel column
            && property.Name == nameof(ColumnViewModel.Name)
            && oldValue is string oldName
            && newValue is string newName
        )
        {
            _onColumnRenamed(column, oldName, newName);
        }
    }

    /// <summary>
    /// 変更前スナップショット全体と現在値全体を <see cref="SnapshotChangeCommand"/> として Undo スタックへ Push する
    /// </summary>
    /// <remarks>
    /// 連動変更（IsPrimaryKey ↔ IsNullable、Type ↔ 列ペア）を
    /// 1 回の Undo / Redo で往復させるために用いる。
    /// 後処理（<paramref name="afterPush"/>）は <see cref="RunWithoutTracking"/> の中で実行し、スナップショットの
    /// 再取得はその終了時の 1 回だけにする（呼び出し元は追跡中にしか呼ばないので、ここが最外側になる。
    /// 後処理の中の <see cref="RunWithoutTracking"/> は入れ子になり、取り直さない）。
    /// </remarks>
    private void PushGroupedPropertyChanges(
        object sender,
        IReadOnlyList<ITrackedProperty> trackedProperties,
        Action? afterPush = null
    )
    {
        // 変更前スナップショット未取得時は記録しない（基準は後処理の終わりの取り直しが現在値で作る）
        if (!_trackedPropertySnapshots.TryGetValue(sender, out var originalSnapshots))
        {
            RunWithoutTracking(() => afterPush?.Invoke());
            return;
        }

        // 変更後の現在値スナップショットを取得する
        var currentSnapshots = trackedProperties.ToDictionary(p => p.Name, p => p.GetValue(sender));

        var hasChange = trackedProperties.Any(p =>
            !Equals(originalSnapshots[p.Name], currentSnapshots[p.Name])
        );

        if (hasChange)
        {
            // Undo/Redo 時に RunWithoutTracking 内で全プロパティを一括セットするコマンドを登録する
            _undoRedo.Push(
                new SnapshotChangeCommand(
                    sender,
                    new Dictionary<string, object?>(originalSnapshots),
                    currentSnapshots,
                    applySnapshot: ApplySnapshot,
                    afterApply: () => _applyRelationshipColumnRules()
                )
            );
        }

        // 基準は後処理の終わりの取り直し（最外側の RunWithoutTracking）が現在値で作り直す
        RunWithoutTracking(() => afterPush?.Invoke());
    }

    /// <summary>スナップショット辞書の値を対象オブジェクトへ追跡停止下で一括設定する</summary>
    /// <remarks>
    /// <see cref="RelationshipViewModel"/> では列選択整合化処理を一時停止してから設定し、
    /// 復元中の意図しない列付け替えを防ぐ。
    /// </remarks>
    internal void ApplySnapshot(object target, IReadOnlyDictionary<string, object?> snapshot)
    {
        RunWithoutTracking(() =>
        {
            // Type 設定時に列選択整合化が走らないよう抑制する
            if (target is RelationshipViewModel rel)
            {
                rel.SuppressColumnSelectionConsistency = true;

                try
                {
                    ApplySnapshotValues(target, snapshot);
                }
                finally
                {
                    rel.SuppressColumnSelectionConsistency = false;
                }
            }
            else
            {
                ApplySnapshotValues(target, snapshot);
            }
        });
    }

    /// <summary>対象オブジェクトの型に応じた追跡プロパティ一覧を返す</summary>
    private static IReadOnlyList<ITrackedProperty> PropertiesFor(object target) =>
        target switch
        {
            EntityViewModel => TrackedEntityProperties,
            ColumnViewModel => TrackedColumnProperties,
            RelationshipViewModel => TrackedRelationshipProperties,
            UniqueConstraintViewModel => TrackedUniqueConstraintProperties,
            _ => Array.Empty<ITrackedProperty>(),
        };

    /// <summary>スナップショット辞書の各値を、追跡プロパティの宣言順に対象オブジェクトへ設定する</summary>
    /// <remarks>
    /// 当てる順は辞書の並びでなく <see cref="PropertiesFor"/> の宣言順に固定する。主キー → NULL 許容の順で
    /// 当てないと、主キーが true の間は NULL 許容の setter が値を捨てる（辞書の列挙順は仕様で決まっていない）。
    /// </remarks>
    internal static void ApplySnapshotValues(
        object target,
        IReadOnlyDictionary<string, object?> snapshot
    )
    {
        foreach (var property in PropertiesFor(target))
        {
            if (snapshot.TryGetValue(property.Name, out var value))
            {
                property.SetValue(target, value);
            }
        }
    }

    /// <summary>対象オブジェクトの現在値を差分算出の基準スナップショットとして保存する</summary>
    private void CaptureTrackedProperties(
        object target,
        IReadOnlyList<ITrackedProperty> trackedProperties
    )
    {
        var snapshots = trackedProperties.ToDictionary(p => p.Name, p => p.GetValue(target));
        _trackedPropertySnapshots[target] = snapshots;
    }

    /// <summary>全エンティティ・カラム・リレーションの基準スナップショットを現在値で取り直す</summary>
    private void RefreshTrackedPropertySnapshots()
    {
        SnapshotRefreshCountForTests++;

        foreach (var entity in _entities)
        {
            CaptureTrackedProperties(entity, TrackedEntityProperties);

            foreach (var column in entity.Columns)
            {
                CaptureTrackedProperties(column, TrackedColumnProperties);
            }

            foreach (var constraint in entity.UniqueConstraints)
            {
                CaptureTrackedProperties(constraint, TrackedUniqueConstraintProperties);
            }
        }

        foreach (var relationship in _relationships)
        {
            CaptureTrackedProperties(relationship, TrackedRelationshipProperties);
        }
    }

    /// <summary>
    /// プロパティの Undo / Redo の適用後に要る後処理を生成する（外部キー列ルールの再適用・カラム名の変更の通知）
    /// </summary>
    /// <param name="sender">プロパティを持つ対象</param>
    /// <param name="propertyName">プロパティ名</param>
    /// <param name="oldValue">変更前の値</param>
    /// <param name="newValue">変更後の値</param>
    /// <returns>後処理が不要な場合は null</returns>
    private Action? CreateAfterPropertyApplyAction(
        object sender,
        string propertyName,
        object? oldValue,
        object? newValue
    )
    {
        // カラム名の Undo / Redo も、ユーザー編集と同じく所有側へ通知する（名前付きクエリ条件の列参照を書き戻すため）。
        // 向きは適用後の現在の名前で決める（Undo なら新名 → 旧名、Redo なら旧名 → 新名）
        if (
            sender is ColumnViewModel renamedColumn
            && propertyName == nameof(ColumnViewModel.Name)
            && oldValue is string oldName
            && newValue is string newName
        )
        {
            return () =>
            {
                if (renamedColumn.Name == newName)
                {
                    _onColumnRenamed(renamedColumn, oldName, newName);
                }
                else if (renamedColumn.Name == oldName)
                {
                    _onColumnRenamed(renamedColumn, newName, oldName);
                }
            };
        }

        // 主キーの切り替えと種別の変更は、連動を含めて 1 履歴に畳む専用の経路（PushGroupedPropertyChanges）で記録し、
        // その後処理も SnapshotChangeCommand が持つ。単発の記録（ここ）には来ない
        if (sender is ColumnViewModel && propertyName == nameof(ColumnViewModel.IsForeignKey))
        {
            return () => _applyRelationshipColumnRules();
        }

        return null;
    }
}
