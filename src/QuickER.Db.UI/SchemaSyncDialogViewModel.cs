using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuickER.Db.UI.Resources;
using QuickER.Dialects;
using QuickER.Gui.Abstractions;
using QuickER.Gui.Common;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sqlite;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Db.UI;

/// <summary>ダイアグラムを既存 DB と同期（差分 ALTER 実行）するためのダイアログ ViewModel</summary>
public partial class SchemaSyncDialogViewModel : ObservableObject, IConstraintRestoreHost
{
    /// <summary>同期先の DB プロバイダ（取込・スクリプト生成・実行を担う）</summary>
    private readonly IDatabaseProvider _provider;

    /// <summary>同期先 DB の接続設定</summary>
    private readonly DbConnectionSettings _settings;

    /// <summary>図のスキーマの名前（指定が無ければ <c>null</c>）。取込と <see cref="_capabilities"/> の両方へ同じ値を渡す</summary>
    private readonly string? _tableSchema;

    /// <summary>図のスキーマの名前を当てた、同期の方言の宣言（差分・計画・付随情報の組み合わせが同じものを読む）</summary>
    private readonly SyncDialectCapabilities _capabilities;

    /// <summary>同期の目標とするエンティティ（ダイアグラム側の状態）</summary>
    private readonly IReadOnlyList<Entity> _targetEntities;

    /// <summary>同期の目標とするリレーション（ダイアグラム側の状態）</summary>
    private readonly IReadOnlyList<Relationship> _targetRelationships;

    /// <summary>同期が成功した後に読み直した、データベースにだけある物の一覧の渡し先（目標エンティティの Id で引く形）</summary>
    private readonly Action<IReadOnlyDictionary<Guid, TableDatabaseObjects>> _onDatabaseRead;

    /// <summary>確認・通知ダイアログの表示先（テストではスタブへ差し替える）</summary>
    private readonly IDialogService _dialogs;

    /// <summary>SQL のファイルの保存（保存先を選ばせ、結果を知らせる）</summary>
    private readonly SqlFileSaver _saver;

    /// <summary>差分から方言中立の実行計画を組み立てるプランナー</summary>
    private readonly SyncPlanner _planner = new();

    /// <summary>直近の取込の結果（計画の入力＝<see cref="SyncPlanContext.FromImport"/> の材料。取り込む前と取り直しに失敗した後は空）</summary>
    private SchemaImportResult _live = new()
    {
        PrimaryKeyNames = [],
        AutoIncrementColumns = [],
        DatabaseObjects = null,
    };

    /// <summary>直近の <see cref="UpdatePreview"/> で組み立てた実行計画（実行確認の文言分岐に用いる）</summary>
    private SyncPlan _currentPlan = new();

    /// <summary>利用者が外した変更（ダイアログを閉じるまで、差分の取り直しをまたいで残す）</summary>
    private readonly DeselectedChanges _deselected = new();

    /// <summary>直近の差分の初めの選択（待っていた追加を、待つ相手が選ばれたときに続けて選ぶ。差分が無い間は <c>null</c>）</summary>
    private InitialSelection? _initialSelection;

    /// <summary>止まった同期の後に外れたままの制約の、一覧と「元に戻す」</summary>
    public ConstraintRestoreViewModel Restore { get; }

    /// <summary>差分項目一覧（UI のチェックボックスツリー用）</summary>
    public ObservableCollection<SchemaDiffItem> DiffItems { get; } = new();

    /// <summary>選択中の差分から生成した T-SQL プレビュー</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveScriptCommand))]
    private string _scriptPreview = string.Empty;

    /// <summary>状態メッセージ</summary>
    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>差分計算・実行中かどうか</summary>
    /// <remarks>
    /// 立っている間は再計算・実行・全選択・全解除・保存を受け付けない。再計算中に実行すると古いスクリプトが流れ、
    /// 実行中に再計算すると実行中の DB を読み直すことになる。画面のボタンの無効化（CanExecute）に加えて、
    /// 各コマンドの先頭でも同じ条件で止める（直接 <c>ExecuteAsync</c> を呼ぶ経路は CanExecute を通らない）。
    /// </remarks>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExecuteCommand))]
    [NotifyCanExecuteChangedFor(nameof(SelectAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeselectAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveScriptCommand))]
    private bool _isBusy;

    partial void OnIsBusyChanged(bool value) => Restore.NotifyBusyChanged();

    /// <summary>DB を変えているか、止まった同期の後を調べている最中か（このあいだはダイアログを閉じられない）</summary>
    /// <remarks>
    /// 閉じると呼び出し側へ制御が戻り、DDL の実行がダイアログの外で走り続ける。止めるのは、実行器を待っている間と、
    /// 止まった同期の後の読み直しの間と、制約を元に戻している間。成功した後の取り直しと「差分を再計算」（DB を読むだけ）の
    /// 最中は閉じてよい。
    /// × ボタンでの閉じ方はビュー（<see cref="SchemaSyncDialog"/>）がこのフラグを見て取り消す。
    /// </remarks>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CloseCommand))]
    private bool _isExecuting;

    /// <summary>全選択・全解除・待っていた追加の選択で項目の選択をまとめて変えている最中か（項目ごとのプレビュー再生成を抑える）</summary>
    /// <remarks>
    /// 項目ごとに計画とスクリプトを作り直すと、N 件の一括変更で N 回の全再生成＝O(N²) になる。
    /// 一括変更の間は抑え、最後に 1 回だけ作り直す。
    /// </remarks>
    private bool _bulkSelecting;

    /// <summary>差分が計算済みかどうか</summary>
    [ObservableProperty]
    private bool _hasDiff;

    /// <summary>ダイアログを閉じる際に呼ぶアクション（View が注入する）</summary>
    public Action<bool>? CloseAction { get; set; }

    /// <summary>実行の確認に出す同期先の名前（方言が答える、実際につなぐ DB の名前。SQLite はファイルのパス）</summary>
    private string SyncTargetDisplayName => _provider.GetDatabaseName(_settings);

    /// <summary>スキーマを書いていないテーブルを比べるスキーマ（図がスキーマの名前を持たないか、方言が使わなければ <c>null</c>）</summary>
    private string? UsedTableSchema => DefaultTableSchemas.Resolve(_provider.Name, _tableSchema);

    /// <summary>実行の確認の文に入れる同期先（図がスキーマの名前を持てば、DB の名前の後ろに添える）</summary>
    private string SyncTargetInConfirm =>
        UsedTableSchema is { } tableSchema
            ? string.Format(Strings.SchemaSync_TargetWithSchema, SyncTargetDisplayName, tableSchema)
            : SyncTargetDisplayName;

    /// <summary>保存するファイルに書く DB の名前（SQLite はフォルダを除いたファイル名）</summary>
    /// <remarks>フルパスは利用者名を含みうるので、ほかの人へ渡すファイルには書かない。</remarks>
    private string SavedDatabaseName =>
        _provider.Name == SqliteProvider.ProviderName
            ? Path.GetFileName(SyncTargetDisplayName)
            : SyncTargetDisplayName;

    /// <summary>同期先プロバイダ・設定と目標スキーマを指定して ViewModel を生成する</summary>
    /// <param name="provider">同期先の DB プロバイダ</param>
    /// <param name="settings">同期先 DB の接続設定</param>
    /// <param name="tableSchema">図のスキーマの名前（<see cref="ErDiagram.TableSchema"/>。指定が無ければ <c>null</c>）</param>
    /// <param name="targetEntities">同期の目標エンティティ</param>
    /// <param name="targetRelationships">同期の目標リレーション</param>
    /// <param name="onDatabaseRead">同期が成功した後に読み直した、データベースにだけある物の一覧の渡し先（目標エンティティの Id で引く形）</param>
    /// <param name="dialogService">確認・通知ダイアログの表示先（省略時は MessageBox、テストではスタブを注入）</param>
    /// <param name="fileDialogService">スクリプトの保存先を選ぶダイアログ（省略時は WPF のダイアログ、テストではスタブを注入）</param>
    public SchemaSyncDialogViewModel(
        IDatabaseProvider provider,
        DbConnectionSettings settings,
        string? tableSchema,
        IReadOnlyList<Entity> targetEntities,
        IReadOnlyList<Relationship> targetRelationships,
        Action<IReadOnlyDictionary<Guid, TableDatabaseObjects>> onDatabaseRead,
        IDialogService? dialogService = null,
        IFileDialogService? fileDialogService = null
    )
    {
        _provider = provider;
        _settings = settings;
        _tableSchema = tableSchema;
        _capabilities = provider.GetSyncCapabilities(tableSchema);
        _targetEntities = targetEntities;
        _targetRelationships = targetRelationships;
        _onDatabaseRead = onDatabaseRead;
        _dialogs = dialogService ?? new MessageBoxDialogService();
        _saver = new SqlFileSaver(_dialogs, fileDialogService ?? new WpfFileDialogService());
        Restore = new ConstraintRestoreViewModel(
            this,
            provider,
            settings,
            _capabilities,
            _dialogs,
            _saver
        );
    }

    /// <inheritdoc/>
    string IConstraintRestoreHost.SavedDatabaseName => SavedDatabaseName;

    /// <inheritdoc/>
    string? IConstraintRestoreHost.UsedTableSchema => UsedTableSchema;

    /// <inheritdoc/>
    Task<SchemaReread> IConstraintRestoreHost.RereadAsync(string progress) =>
        RefreshCoreAsync(progress);

    /// <summary>差分計算・実行中でないか（再計算・実行・全選択・全解除を受け付けるか）</summary>
    private bool CanOperate() => !IsBusy;

    /// <summary>スクリプトを保存できるか（差分計算・実行中でなく、画面に SQL がある）</summary>
    /// <remarks>差分の取り直しとプレビューの生成に失敗した後は SQL が空なので、ここで止まる。</remarks>
    private bool CanSaveScript() => !IsBusy && !string.IsNullOrWhiteSpace(ScriptPreview);

    /// <summary>ダイアログを閉じられるか（DB を変えていないか、止まった同期の後を調べていない）</summary>
    private bool CanClose() => !IsExecuting;

    /// <summary>DB スキーマを取り込み、目標スキーマとの差分を再計算する</summary>
    [RelayCommand(CanExecute = nameof(CanOperate))]
    private async Task RefreshAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;

        try
        {
            await RefreshCoreAsync(Strings.SchemaSync_Fetching).ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>差分の再計算の本体（<see cref="IsBusy"/> を触らない＝実行の後の取り直しからも呼ぶ）</summary>
    /// <remarks>
    /// <para>
    /// 失敗したときは前回の差分・スクリプト・計画・取込結果をすべて捨てる。残すと、回線断などで
    /// 取り直せなかったのに古いスクリプトを実行できてしまう（MySQL / Oracle の部分適用の後に取り直しが
    /// 失敗した場合、回線が戻ってから古いスクリプトを再実行することになる）。
    /// 失敗は例外を返して呼び出し側へ知らせる。差分を空にするので、差分の件数だけでは「一致した」と区別できない
    /// （実行の後の取り直しが、失敗を差分 0 件と読んでダイアログを閉じないようにするため）。
    /// </para>
    /// <para>
    /// 外れたままの制約の一覧は、DB を読めたらすぐに作り直す。差分を作れないこと（図の名前の重なりなど）は、
    /// DB に何が在るかと関係が無いため。
    /// </para>
    /// </remarks>
    /// <param name="progress">読んでいる間のステータス行</param>
    private async Task<SchemaReread> RefreshCoreAsync(string progress)
    {
        StatusMessage = progress;
        var isRead = false;

        try
        {
            var connectionString = _provider.BuildConnectionString(_settings);
            var live = await _provider
                .SchemaImporter.ImportAsync(
                    connectionString,
                    _tableSchema,
                    _settings.CommandTimeoutSeconds
                )
                .ConfigureAwait(true);

            // rebuild 方言（SQLite）の再構築計画は「DB 現状（live）＋選択差分のみ」を合成するため、
            // 取込結果を保持して以降の UpdatePreview へ SyncPlanContext として渡せるようにする
            _live = live;
            isRead = true;
            Restore.Observe(live);

            var diff = ComputeDiff();
            // DB が断ると分かっている追加は、初めから選ばない（利用者が外した変更の控えより先に当てる）
            _initialSelection = InitialSelection.Apply(
                diff.Items,
                _capabilities,
                BuildPlanContext()
            );

            // 列順変更の扱いは方言のケーパビリティで分岐する。
            // 対応方言（MySQL=Native / SQLite=Rebuild）では Compute が選択可能な ReorderColumns 項目を生成するため、
            // ここでは何もしない（重複案内を出さない）。非対応方言（None）でのみ、検知した列順差分を
            // 選択不可の案内項目として追加する。
            if (_capabilities.ColumnReorder == ColumnReorderMode.None)
            {
                var orderChangedTables = SchemaDiffService.DetectColumnOrderChanges(
                    live.Entities,
                    _targetEntities,
                    _capabilities
                );

                foreach (var tableName in orderChangedTables)
                {
                    diff.Items.Add(
                        new SchemaDiffItem
                        {
                            Kind = SchemaDiffKind.RebuildTable,
                            TableName = tableName,
                            Description = string.Format(
                                Strings.SchemaSync_ColumnOrderNotSynced,
                                tableName
                            ),
                            IsSelected = false,
                            IsSelectable = false,
                        }
                    );
                }
            }

            DiffItems.Clear();

            foreach (var entry in diff.Items)
            {
                // 選択の購読より先に当てる（当てるたびにプレビューを作り直さない）
                _deselected.Track(entry);

                entry.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(SchemaDiffItem.IsSelected) && !_bulkSelecting)
                    {
                        UpdatePreview();
                    }
                };

                DiffItems.Add(entry);
            }

            HasDiff = DiffItems.Count > 0;

            // プレビュー生成が失敗したときは、その理由（ステータス行）を件数表示で上書きしない
            if (TryUpdatePreview())
            {
                StatusMessage = HasDiff
                    ? string.Format(Strings.SchemaSync_DiffCount, DiffItems.Count)
                    : Strings.SchemaSync_NoDiff;
            }

            return new SchemaReread(isRead, Failure: null);
        }
        catch (Exception ex)
        {
            ClearDiffState();
            StatusMessage = string.Format(Strings.SchemaSync_DiffFailed, ex.Message);
            return new SchemaReread(isRead, ex);
        }
    }

    /// <summary>直近の取込結果と図の差分を作る</summary>
    /// <remarks>対象方言のケーパビリティを渡す（SQLite は説明差分を抑止し FK 制約名を比較から除外する）。</remarks>
    private SchemaDiff ComputeDiff() =>
        new SchemaDiffService().Compute(
            _live.Entities,
            _live.Relationships,
            _targetEntities,
            _targetRelationships,
            _capabilities,
            _live.AutoIncrementColumns
        );

    /// <summary>差分・スクリプト・計画・取込結果を空にする（取り直しに失敗したとき＝実行できない状態へ戻す）</summary>
    private void ClearDiffState()
    {
        DiffItems.Clear();
        HasDiff = false;
        _initialSelection = null;
        _live = new SchemaImportResult
        {
            PrimaryKeyNames = [],
            AutoIncrementColumns = [],
            DatabaseObjects = null,
        };
        _currentPlan = new SyncPlan();
        ScriptPreview = string.Empty;
        Restore.SetPlan(null, _live);
    }

    /// <summary>直近の取込結果から、計画組み立て用の live スキーマ入力を作る</summary>
    private SyncPlanContext BuildPlanContext() => SyncPlanContext.FromImport(_live);

    /// <summary>選択中の差分から実行計画を組み立て、スクリプトプレビューを再生成する（選択変更時に呼ぶ）</summary>
    /// <remarks>
    /// rebuild 方言（SQLite）は再構築の合成に DB 現状（live）が必須で、Refresh 前に呼ばれると
    /// <see cref="SyncPlanner.BuildPlan"/> が <see cref="InvalidOperationException"/> を投げる。
    /// 取込結果を <see cref="SyncPlanContext"/> として常に渡すことで、未取込時も空の live を土台に
    /// 空プレビューへ落ち着かせる（DiffItems も Refresh 前は空のため実質何も生成しない）。
    /// </remarks>
    public void UpdatePreview() => TryUpdatePreview();

    /// <summary>計画とスクリプトプレビューを作り直し、成功したかを返す（失敗の理由はステータス行へ出す）</summary>
    private bool TryUpdatePreview()
    {
        // 計画組み立て・スクリプト生成は図の内容次第で失敗し得る（型表記・名前の入口検証など）。
        // このメソッドはチェックボックスの選択変更から直接呼ばれるため、例外を外へ出すと
        // WPF の未処理例外になりアプリごと落ちる。失敗は既存の流儀どおりステータス行で伝える。
        try
        {
            SelectReleasedAdditions();
            _currentPlan = _planner.BuildPlan(DiffItems, _capabilities, BuildPlanContext());
            ScriptPreview = _provider.SyncScriptBuilder.Build(_currentPlan);
            Restore.SetPlan(_currentPlan, _live);
            return true;
        }
        catch (Exception ex)
        {
            _currentPlan = new SyncPlan();
            ScriptPreview = string.Empty;
            Restore.SetPlan(null, _live);
            StatusMessage = string.Format(Strings.SchemaSync_PreviewFailed, ex.Message);
            return false;
        }
    }

    /// <summary>初めから選ばなかった追加のうち、いまの選択で理由が全部無くなったものを選ぶ</summary>
    /// <remarks>
    /// 利用者が外した追加は選ばない。選んだ変更を後から外しても、続けて選んだ追加は外さない（選択を自動で変えるのは入れる向きだけ）。
    /// 続けて選んだ追加が、ほかの追加の理由を無くすことがあるので、選ぶものが無くなるまで繰り返す。
    /// </remarks>
    private void SelectReleasedAdditions()
    {
        if (_initialSelection is null)
        {
            return;
        }

        var bulkSelecting = _bulkSelecting;
        _bulkSelecting = true;

        try
        {
            while (_initialSelection.ItemsToFollow(_deselected.Contains) is { Count: > 0 } released)
            {
                foreach (var item in released)
                {
                    item.IsSelected = true;
                }
            }
        }
        finally
        {
            _bulkSelecting = bulkSelecting;
        }
    }

    /// <summary>選択可能なすべての差分を選択する</summary>
    [RelayCommand(CanExecute = nameof(CanOperate))]
    private void SelectAll() => SetAllSelectable(true);

    /// <summary>選択可能なすべての差分の選択を解除する</summary>
    [RelayCommand(CanExecute = nameof(CanOperate))]
    private void DeselectAll() => SetAllSelectable(false);

    /// <summary>選択可能なすべての差分の選択をまとめて変え、プレビューを 1 回だけ作り直す</summary>
    private void SetAllSelectable(bool selected)
    {
        if (IsBusy)
        {
            return;
        }

        _bulkSelecting = true;

        try
        {
            foreach (var i in DiffItems.Where(i => i.IsSelectable))
            {
                i.IsSelected = selected;

                if (!selected && i.Holds.Count > 0)
                {
                    _deselected.Add(i);
                }
            }
        }
        finally
        {
            _bulkSelecting = false;
        }

        UpdatePreview();
    }

    /// <summary>選択中の差分スクリプトを DB に対し実行する（破壊的変更を含む場合は警告確認する）</summary>
    [RelayCommand(CanExecute = nameof(CanOperate))]
    private async Task ExecuteAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(ScriptPreview))
        {
            StatusMessage = DescribeEmptyScript();
            return;
        }

        if (!ConfirmExecution())
        {
            return;
        }

        IsBusy = true;
        StatusMessage = Strings.SchemaSync_Executing;

        try
        {
            SchemaSyncResult? result = null;
            string? stopped = null;
            IsExecuting = true;
            Restore.Begin(_live, _currentPlan);

            try
            {
                result = await _provider
                    .SyncExecutor.ExecuteAsync(_settings, ScriptPreview)
                    .ConfigureAwait(true);

                if (!result.Committed)
                {
                    stopped = result.Error ?? string.Empty;
                }
            }
            catch (Exception ex)
            {
                // 実行器が例外で抜けるのは接続断などの途中でも起き、MySQL / Oracle では部分適用の後かもしれないので、
                // Committed=false と同じに扱う
                stopped = ex.Message;
            }

            if (stopped is not null)
            {
                await Restore.HandleStoppedAsync(stopped).ConfigureAwait(true);
                return;
            }

            Restore.Commit();
            IsExecuting = false;

            // ダイアログ内は簡潔な状態表示、モーダルは結果の要約（実行バッチ数）と役割を分ける。
            // 同じ文字列を 2 箇所へ出すと重複した通知に見えるため、文言を分けて重ねる意味を持たせる
            StatusMessage = Strings.SchemaSync_ExecuteSucceededStatus;
            _dialogs.ShowInformation(
                string.Format(Strings.SchemaSync_ExecuteSucceeded, result!.Batches.Count),
                Strings.Common_Complete
            );
            // 適用後の最新状態を反映するため差分を再計算する
            var reread = await RefreshCoreAsync(Strings.SchemaSync_Fetching).ConfigureAwait(true);

            if (reread.Failure is not null)
            {
                // 取り直しの失敗は差分を空にするので、件数では「一致した」と区別できない。閉じずに、
                // 成功のモーダルの直後に失敗をモーダルで知らせる（ステータス行だけだと、成功だけが見えて
                // 図と DB が一致したと読み違える）
                _dialogs.ShowError(
                    Strings.SchemaSync_RefreshAfterCommitFailedMessage
                        + "\n"
                        + reread.Failure.Message,
                    Strings.Common_Error
                );
                return;
            }

            PassDatabaseObjects();

            if (DiffItems.Count == 0 && !Restore.HasMissing)
            {
                // 差分が完全に無くなった（案内項目すら残らない＝図と DB が一致した）ときは、
                // 役目を終えたダイアログを自動で閉じる。前の同期で外れたままの制約が残る間は、一覧を失わないよう閉じない
                CloseAction?.Invoke(true);
            }
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Strings.SchemaSync_ExecuteError, ex.Message);
        }
        finally
        {
            IsExecuting = false;
            IsBusy = false;
        }
    }

    /// <summary>同期が成功した後の取り直しで読んだ、データベースにだけある物の一覧を図へ渡す（読めなかったときは渡さず、図の一覧を残す）</summary>
    /// <remarks>
    /// 同期の作り直しは索引やトリガーを増減させるので、成功した後だけ渡す。失敗した同期と、差分を見るだけの再計算では渡さない
    /// （図を変えない操作で図を未保存にしない）。
    /// </remarks>
    private void PassDatabaseObjects()
    {
        var databaseObjects = SchemaDatabaseObjects.ForDiagramTables(
            _live.DatabaseObjects,
            _targetEntities,
            _live.Entities,
            _capabilities.UnqualifiedTableSchema,
            _provider.Name,
            _tableSchema,
            DateTimeOffset.UtcNow
        );

        if (databaseObjects is not null)
        {
            _onDatabaseRead(databaseObjects);
        }
    }

    /// <summary>流すスクリプトが無いことの知らせ（選んだ変更を計画が全部外したときは、外した変更と理由を続ける）</summary>
    private string DescribeEmptyScript()
    {
        var reasons = BuildConfirmDetails(TablesToRebuild(), DescribeStops(FindStops()));

        return reasons.Length == 0
            ? Strings.SchemaSync_NoScript
            : Strings.SchemaSync_NoScript + Environment.NewLine + reasons;
    }

    /// <summary>実行前の確認を出し、続行してよいかを返す</summary>
    /// <remarks>
    /// <para>
    /// 本文は要約（再構築の有無と破壊的変更の有無の組で文言を選ぶ。両方あれば両方を知らせる）。再構築するテーブルの一覧・
    /// 消えるテーブルと列の一覧・計画の警告は判断材料なので、あるときは <see cref="IDialogService.ConfirmWarningDetails"/> の
    /// スクロールできる詳細領域へ畳まずに全件載せる。標準 MessageBox へ連結すると、件数が多いときに
    /// OK / キャンセルが画面の外へ出る（もっとも破壊的な確認でそれが起きる）。
    /// 一覧が無い確認は従来どおり単文の <see cref="IDialogService.ConfirmWarning"/>。
    /// </para>
    /// <para>
    /// 再構築（<c>CreateOnly=false</c>）はテーブルを作り直して全行データを移し替える。新規テーブル作成のみ
    /// （<c>CreateOnly=true</c>）はデータの移し替えを伴わないため対象外。
    /// </para>
    /// </remarks>
    private bool ConfirmExecution()
    {
        var rebuildTables = TablesToRebuild();

        // 削除・型変更など破壊的変更を含む場合は、確認文言を切り替えて誤実行を防ぐ
        var destructive = PlannedDestructiveItems().Count > 0;

        string summary;

        if (rebuildTables.Count > 0)
        {
            summary = string.Format(
                destructive
                    ? Strings.SchemaSync_ExecuteConfirmRebuildDestructive
                    : Strings.SchemaSync_ExecuteConfirmRebuild,
                SyncTargetInConfirm,
                rebuildTables.Count
            );
        }
        else if (destructive)
        {
            summary = string.Format(
                Strings.SchemaSync_ExecuteConfirmDestructive,
                SyncTargetInConfirm
            );
        }
        else
        {
            summary = string.Format(Strings.SchemaSync_ExecuteConfirm, SyncTargetInConfirm);
        }

        // 前の同期で外れたままの制約は、図に無ければこの同期を流しても戻らないので、流す前に必ず見せる
        var details = string.Join(
            Environment.NewLine + Environment.NewLine,
            new[]
            {
                Restore.DescribeForNextSync(),
                BuildConfirmDetails(rebuildTables, DescribeStops(FindStops())),
            }.Where(section => section.Length > 0)
        );
        summary = WithStopsSummary(summary);

        return details.Length == 0
            ? _dialogs.ConfirmWarning(summary, Strings.Common_Confirm)
            : _dialogs.ConfirmWarningDetails(summary, details, Strings.Common_Confirm);
    }

    /// <summary>このままでは止まる変更があるとき、その件数の知らせを要約の先頭へ足す</summary>
    /// <remarks>詳細はスクロールしないと読めないことがあるので、止まることだけは要約で必ず見せる。実行・保存は止めない。</remarks>
    private string WithStopsSummary(string summary)
    {
        var count = _currentPlan.RefusedChanges.Select(refused => refused.Item).Distinct().Count();

        return count == 0
            ? summary
            : string.Format(Strings.SchemaSync_StopsSummary, count)
                + Environment.NewLine
                + Environment.NewLine
                + summary;
    }

    /// <summary>このままでは DB が必ず断って同期が止まる変更（理由と、一緒に選べば通る変更つき）</summary>
    private IReadOnlyList<StoppingChange> FindStops() =>
        _planner.ExplainRefusedChanges(_currentPlan, DiffItems, _capabilities, BuildPlanContext());

    /// <summary>このままでは止まる変更の段落（画面の言語。変更は差分一覧と同じ文で名指しする）</summary>
    private string DescribeStops(IReadOnlyList<StoppingChange> stops) =>
        ChangeRefusalText.Stops(stops, !_capabilities.TransactionalDdl, item => item.Description);

    /// <summary>このままでは止まる変更の段落（英語。保存するファイルに書く）</summary>
    /// <remarks>
    /// 差分の項目の文は、差分を作ったときの UI 言語で決まる。同じ取込結果と図から差分を英語で作り直し、同じ位置の項目の文で名指しする。
    /// </remarks>
    private string DescribeStopsInEnglish(IReadOnlyList<StoppingChange> stops) =>
        stops.Count == 0
            ? string.Empty
            : SqlFileSaver.InEnglish(() =>
            {
                var english = ComputeDiff().Items;

                return ChangeRefusalText.Stops(
                    stops,
                    !_capabilities.TransactionalDdl,
                    item => english[DiffItems.IndexOf(item)].Description
                );
            });

    /// <summary>計画が作り直すテーブルの名前（新規テーブル作成のみは含まない）</summary>
    private List<string> TablesToRebuild() =>
        _currentPlan.Rebuilds.Where(r => !r.CreateOnly).Select(r => r.TableName).ToList();

    /// <summary>選んだ破壊的変更（削除・型変更など）のうち、計画に残ったもの（差分の順）</summary>
    /// <remarks>
    /// 計画が外した変更は流れないので数えない（外した理由は計画の警告が名指しする）。列の変更は、計画が NULL 許容化だけを外して
    /// 型の変更を代わりの項目で流すことがあるので、同じ列の変更が文に残っていれば、外した項目でも残ったとみなす。
    /// </remarks>
    private List<SchemaDiffItem> PlannedDestructiveItems()
    {
        var excluded = new HashSet<SchemaDiffItem>(
            _currentPlan.ExcludedItems,
            ReferenceEqualityComparer.Instance
        );
        var alteredColumns = _currentPlan
            .Steps.SelectMany(step =>
                step.Origin switch
                {
                    SelectedOrigin selected => [selected.Item],
                    MergedOrigin merged => merged.Items,
                    _ => Enumerable.Empty<SchemaDiffItem>(),
                }
            )
            .Where(item => item.Kind == SchemaDiffKind.AlterColumn)
            .ToList();
        excluded.RemoveWhere(item =>
            item.Kind == SchemaDiffKind.AlterColumn
            && alteredColumns.Any(altered =>
                SchemaNames.AreSame(altered.TableName, item.TableName)
                && SchemaNames.AreSame(altered.ColumnName, item.ColumnName)
            )
        );

        return DiffItems
            .Where(item => item.IsSelected && item.IsDestructive && !excluded.Contains(item))
            .ToList();
    }

    /// <summary>画面のスクリプトを、実行せずに <c>.sql</c> ファイルへ保存する</summary>
    /// <remarks>
    /// <para>
    /// 実行器にも取込にも触れない。作り直し・破壊的変更・計画の警告のどれかがあれば、実行の確認と同じ詳細を
    /// 見せて確かめてから保存先を選ぶ。どれも無ければ確認を出さない。
    /// </para>
    /// <para>
    /// 書く内容（SQL・警告・破壊的変更の有無）は確認を出す前にまとめて決める。確認や保存先のダイアログが出ている間に
    /// 選択や計画が変わっても、確かめたものと書くものが同じ組になる。
    /// </para>
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanSaveScript))]
    private void SaveScript()
    {
        if (!CanSaveScript())
        {
            return;
        }

        var rebuildTables = TablesToRebuild();
        var stops = FindStops();
        var details = BuildConfirmDetails(rebuildTables, DescribeStops(stops));
        var content = new SyncScriptFileContent
        {
            Script = ScriptPreview,
            DatabaseType = _provider.DisplayName,
            DatabaseName = SavedDatabaseName,
            TableSchema = UsedTableSchema,
            ManualRunNotes = _provider.SyncScriptBuilder.ManualRunNotes,
            ContainsDestructiveChanges = PlannedDestructiveItems().Count > 0,
            Warnings = BuildEnglishDetails(rebuildTables, stops),
        };

        if (!ConfirmSave(rebuildTables.Count, content.ContainsDestructiveChanges, details))
        {
            return;
        }

        _saver.Save(SyncScriptFile.DefaultFileName, path => SyncScriptFile.Write(content, path));
    }

    /// <summary>保存の前の確認を出し、続けてよいかを返す（知らせることが無ければ確認を出さずに真）</summary>
    /// <param name="rebuildCount">作り直すテーブルの数</param>
    /// <param name="destructive">破壊的変更を含むか</param>
    /// <param name="details">作り直すテーブル・消えるテーブルと列の一覧と計画の警告（<see cref="BuildConfirmDetails"/>）</param>
    private bool ConfirmSave(int rebuildCount, bool destructive, string details)
    {
        string summary;

        if (rebuildCount > 0)
        {
            summary = string.Format(
                destructive
                    ? Strings.SchemaSync_SaveConfirmRebuildDestructive
                    : Strings.SchemaSync_SaveConfirmRebuild,
                rebuildCount
            );
        }
        else if (destructive)
        {
            summary = Strings.SchemaSync_SaveConfirmDestructive;
        }
        else if (details.Length > 0)
        {
            summary = Strings.SchemaSync_SaveConfirmWarnings;
        }
        else
        {
            return true;
        }

        // 保存した SQL は後から手で流されるので、どのスキーマの表に着くかを詳細の先頭に出す
        if (UsedTableSchema is { } tableSchema)
        {
            var schemaLine = string.Format(Strings.Db_TableSchemaLine, tableSchema);
            details =
                details.Length == 0
                    ? schemaLine
                    : schemaLine + Environment.NewLine + Environment.NewLine + details;
        }

        summary = WithStopsSummary(summary);

        return details.Length == 0
            ? _dialogs.ConfirmWarning(summary, Strings.Common_Confirm)
            : _dialogs.ConfirmWarningDetails(summary, details, Strings.Common_Confirm);
    }

    /// <summary>確認の詳細と同じ内容を英語で組み立てる（保存するファイルに書く）</summary>
    /// <remarks>
    /// SQL の中の固定文は英語が正本なので、同じ図と DB からは表示言語に依らず同じファイルを書く。文言を写さずに
    /// <see cref="BuildConfirmDetails"/> を通し、呼び出しの間だけ UI 言語を中立（resx の英語）にする。
    /// </remarks>
    private string BuildEnglishDetails(
        IReadOnlyList<string> rebuildTables,
        IReadOnlyList<StoppingChange> stops
    ) =>
        SqlFileSaver.InEnglish(() =>
            BuildConfirmDetails(rebuildTables, DescribeStopsInEnglish(stops))
        );

    /// <summary>
    /// 実行確認の詳細領域へ載せる判断材料（このままでは止まる変更・再構築するテーブルの一覧・消えるテーブルと列の一覧・計画の警告）を
    /// 整形する
    /// </summary>
    /// <param name="rebuildTables">作り直すテーブル</param>
    /// <param name="stops">このままでは止まる変更の段落（無ければ空）</param>
    /// <remarks>
    /// どれも無ければ空文字を返す（＝単文の確認にする）。文言は UI 言語追従（resx）で、
    /// スクリプト内コメント（英語固定）とは別系統である点に注意。
    /// 保存するファイルには <see cref="BuildEnglishDetails"/> が英語で書く。
    /// </remarks>
    private string BuildConfirmDetails(IReadOnlyList<string> rebuildTables, string stops)
    {
        var sections = new List<string>();

        // 流しても通らない変更は、流してよい変更の注意に混ぜずに先頭で知らせる
        if (stops.Length > 0)
        {
            sections.Add(stops);
        }

        if (rebuildTables.Count > 0)
        {
            // 対象テーブルは 1 行 1 テーブルの箇条書きで列挙する（横並びだと多テーブル時に読みづらいため）
            sections.Add(
                Strings.SchemaSync_ExecuteConfirmRebuildTablesHeader
                    + Environment.NewLine
                    + BulletList(rebuildTables)
            );
        }

        var destructive = PlannedDestructiveItems();
        AddLosses(
            Strings.SchemaSync_ExecuteConfirmDroppedTablesHeader,
            destructive
                .Where(item => item.Kind == SchemaDiffKind.DropTable)
                .Select(item => item.TableName)
        );
        AddLosses(
            Strings.SchemaSync_ExecuteConfirmDroppedColumnsHeader,
            destructive
                .Where(item => item.Kind == SchemaDiffKind.DropColumn)
                .Select(item => $"{item.TableName} / {item.ColumnName}")
        );

        // 種別を宣言順に回して網羅 switch で文言化する。個別に拾う形だと、将来 SyncPlanWarningKind へ
        // 足した種別が黙って落ちる（取込警告の文言化と同じ規則＝未知の種別は例外にする）
        foreach (var kind in Enum.GetValues<SyncPlanWarningKind>())
        {
            var warnings = _currentPlan.Warnings.Where(w => w.Kind == kind).ToList();

            if (warnings.Count > 0)
            {
                sections.Add(Describe(kind, warnings, _capabilities));
            }
        }

        return string.Join(Environment.NewLine + Environment.NewLine, sections);

        void AddLosses(string header, IEnumerable<string> names)
        {
            var bullets = BulletList(names);

            if (bullets.Length > 0)
            {
                sections.Add(header + Environment.NewLine + bullets);
            }
        }
    }

    /// <summary>1 種別ぶんの警告を、実行確認へ追記する文言へ整形する</summary>
    /// <param name="kind">警告の種別</param>
    /// <param name="warnings">その種別の警告</param>
    /// <param name="capabilities">同期する方言のケーパビリティ（方言の宣言で文言を出し分ける種別が読む）</param>
    /// <remarks>
    /// 未知の種別は <see cref="ArgumentOutOfRangeException"/>（取込警告の文言化と同じ流儀）。
    /// 黙って落とすと、新しい種別の警告が実行確認に出ないまま危険な同期が通る。
    /// </remarks>
    private static string Describe(
        SyncPlanWarningKind kind,
        IReadOnlyList<SyncPlanWarning> warnings,
        SyncDialectCapabilities capabilities
    ) =>
        kind switch
        {
            // 主キー変更に巻き込まれて自動再作成される FK（参照先が候補キーでなくなると失敗しうる）
            SyncPlanWarningKind.ForeignKeyRebuildMayLoseCandidateKey => string.Format(
                Strings.SchemaSync_ExecuteConfirmForeignKeyRebuildRisk,
                warnings.Count
            ),
            // 一意制約の削除で、その列を参照している外部キーが壊れうる
            SyncPlanWarningKind.UniqueConstraintDropMayBreakForeignKey => string.Format(
                Strings.SchemaSync_ExecuteConfirmUniqueConstraintDropRisk,
                BulletList(
                    warnings.Select(w =>
                        string.IsNullOrEmpty(w.Detail) ? w.TableName : $"{w.TableName} / {w.Detail}"
                    )
                )
            ),
            // テーブル再構築で、意味モデルに無い列レベル属性（既定値・CHECK 等）が再現されず失われる
            SyncPlanWarningKind.TableRebuildDropsColumnAttribute => string.Format(
                Strings.SchemaSync_ExecuteConfirmRebuildDropsAttributes,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // DB にある外部キーの両端の型が、同期後に食い違う（外部キーを張ったまま変える列の変更は、DB が断りうる）
            SyncPlanWarningKind.ForeignKeyColumnTypeMismatch => string.Format(
                Strings.SchemaSync_ExecuteConfirmForeignKeyTypeMismatch,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // 選んでいない表・列の追加・主キーの変更を前提にする項目は計画から外した
            SyncPlanWarningKind.SelectedItemRequiresUnselectedItem => string.Format(
                Strings.SchemaSync_ExecuteConfirmSelectedItemRequiresUnselected,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // 選んだ外部キーの追加・作り直しの参照先が、同期後に候補キーでない
            SyncPlanWarningKind.ForeignKeyNotOnCandidateKey => string.Format(
                Strings.SchemaSync_ExecuteConfirmForeignKeyNotOnCandidateKey,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // SET DEFAULT の外部キーの NOT NULL の子の列は、DB 側に DEFAULT 制約が無いと作れない（SQL Server）
            SyncPlanWarningKind.SetDefaultOnNotNullColumn => string.Format(
                Strings.SchemaSync_ExecuteConfirmSetDefaultOnNotNullColumn,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // SET NULL の外部キーの子の列が同期後に NOT NULL になる。作れない方言は DB にある外部キーを外さずに残し、作れる方言は
            // 参照される親の行の削除・更新が失敗する（方言名でなく宣言で選ぶ）
            SyncPlanWarningKind.SetNullOnNotNullColumn => string.Format(
                capabilities.SetNullRequiresNullableChildColumn
                    ? Strings.SchemaSync_ExecuteConfirmSetNullOnNotNullColumnExcluded
                    : Strings.SchemaSync_ExecuteConfirmSetNullOnNotNullColumn,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // 既定値のある列の型の種類を変えると、既定値が新しい型に合わなければ失敗する
            SyncPlanWarningKind.DefaultOnColumnTypeKindChange => string.Format(
                Strings.SchemaSync_ExecuteConfirmDefaultOnColumnTypeKindChange,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // 列が空でないと通らない列の変更（型の種類・精度の縮小）の前後で外して付け直す制約は、列の変更の失敗で外れたまま残りうる
            SyncPlanWarningKind.ConstraintRebuildAroundEmptyColumnChange => string.Format(
                Strings.SchemaSync_ExecuteConfirmConstraintRebuildAroundEmptyColumnChange,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // 既存の行で断られうる文（主キーの付与・一意制約の追加・NOT NULL 化・型の縮小・NOT NULL の列の追加・計算列の参照しうる列の変更）
            // の前後で外して付け直す制約は、その文の失敗で外れたまま残りうる
            SyncPlanWarningKind.ConstraintRebuildAroundRowDependentChange => string.Format(
                Strings.SchemaSync_ExecuteConfirmConstraintRebuildAroundRowDependentChange,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // 索引のキーか 1 行の長さの上限を超えうる文の前後で外して付け直す制約（直すのは行でなく列の長さなので、上の文と分ける）
            SyncPlanWarningKind.ConstraintRebuildAroundLengthLimit => string.Format(
                Strings.SchemaSync_ExecuteConfirmConstraintRebuildAroundLengthLimit,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // 残す外部キーのために断られるとみなす文のうち前寄せしなかったものの前後で外して付け直す制約は、その文の失敗で外れたまま残りうる
            SyncPlanWarningKind.ConstraintRebuildAroundPresumedRefusal => string.Format(
                Strings.SchemaSync_ExecuteConfirmConstraintRebuildAroundPresumedRefusal,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // ドットを含む表名は、SQLite では添付したデータベースの表と読まれる
            SyncPlanWarningKind.SchemaQualifiedTableName => string.Format(
                Strings.SchemaSync_ExecuteConfirmSchemaQualifiedTableName,
                BulletList(warnings.Select(w => w.TableName))
            ),
            // 選んだ列の削除で構成列が消える一意制約は、削除を選んでいなくても外す
            SyncPlanWarningKind.UniqueConstraintDroppedWithColumn => string.Format(
                Strings.SchemaSync_ExecuteConfirmUniqueConstraintDroppedWithColumn,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // 主キーと同じ列集合の一意制約を持てない方言（Oracle）では、同じ列へ主キーを付け替えると一意制約を外す
            SyncPlanWarningKind.UniqueConstraintReplacedByPrimaryKey => string.Format(
                Strings.SchemaSync_ExecuteConfirmUniqueConstraintReplacedByPrimaryKey,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // 説明の BMP の外の文字は、保存できない方言（MySQL）では ? として保存される
            SyncPlanWarningKind.DescriptionCharactersReplaced => string.Format(
                Strings.SchemaSync_ExecuteConfirmDescriptionCharactersReplaced,
                BulletList(warnings.Select(w => w.Detail))
            ),
            // 選んだ列の削除で表の列が 1 本も残らなくなるので、その表の列の削除を計画から外した
            SyncPlanWarningKind.TableLeftWithoutColumns => string.Format(
                Strings.SchemaSync_ExecuteConfirmTableLeftWithoutColumns,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // 図の表に列が 1 本も無いので、その表の追加を計画から外した（CREATE TABLE を出せない）
            SyncPlanWarningKind.TableWithoutColumns => string.Format(
                Strings.SchemaSync_ExecuteConfirmTableWithoutColumns,
                BulletList(warnings.Select(w => w.TableName))
            ),
            // 取込が捨てた物（図に無い列・外部キー）がある表は、作り直すと黙って消えるので、作り直す項目を計画から外した（SQLite）
            SyncPlanWarningKind.TableRebuildLosesImportDiscardedContent => string.Format(
                Strings.SchemaSync_ExecuteConfirmTableRebuildLosesImportDiscardedContent,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // 外部キーを支えうるキーを全部外し 2 つ以上を作り直す計画で、一意制約の作り直し 1 つを外して古い形のまま残した
            // （Detail は「制約名 (支える外部キーの名前)」）
            SyncPlanWarningKind.UniqueConstraintRebuildKeptForForeignKey => string.Format(
                Strings.SchemaSync_ExecuteConfirmUniqueConstraintRebuildKeptForForeignKey,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // DB のビューが読む表の列を消す・足す変更と表の削除は、ビューを読めなくして同期ごと巻き戻されるので、計画から外した（SQLite。
            // Detail は読めなくなるビューの名前）
            SyncPlanWarningKind.TableChangeBreaksDependentView => string.Format(
                Strings.SchemaSync_ExecuteConfirmTableChangeBreaksDependentView,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // DB のトリガーが参照する表の列を消す・足す変更と表の削除は、トリガーを発火できなくして同期ごと巻き戻されるので、計画から外した
            // （SQLite。Detail は発火できなくなるトリガーの名前）
            SyncPlanWarningKind.TableChangeBreaksDependentTrigger => string.Format(
                Strings.SchemaSync_ExecuteConfirmTableChangeBreaksDependentTrigger,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // 作り直す表の DB のインデックスが読む列の削除は、作り直しでインデックスを作れず同期ごと巻き戻されるので、計画から外した
            // （SQLite。Detail は作り直せなくなるインデックスの名前）
            SyncPlanWarningKind.TableChangeBreaksDependentIndex => string.Format(
                Strings.SchemaSync_ExecuteConfirmTableChangeBreaksDependentIndex,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // DB のビュー・トリガーが列を位置で読み書きする表の、残る列の位置を動かす変更は、別の列を指したまま残るので計画から外した
            // （SQLite。Detail は位置で読み書きするビュー・トリガーの名前）
            SyncPlanWarningKind.TableChangeShiftsPositionalDependent => string.Format(
                Strings.SchemaSync_ExecuteConfirmTableChangeShiftsPositionalDependent,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // DB の外で登録した照合順序・関数を使う物があって作り直せない表は、作り直しが同期ごと巻き戻されるので、作り直す項目を
            // 計画から外した（SQLite。Detail は作り直しを止める物の名指し）
            SyncPlanWarningKind.TableRebuildBlockedByExternalDefinition => string.Format(
                Strings.SchemaSync_ExecuteConfirmTableRebuildBlockedByExternalDefinition,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // 表が断る型の列の追加は、ALTER TABLE が断られるので計画から外した（SQLite の STRICT の表。Detail は「列名 (表が断る型)」）
            SyncPlanWarningKind.AddColumnTypeRefusedByTable => string.Format(
                Strings.SchemaSync_ExecuteConfirmAddColumnTypeRefusedByTable,
                BulletList(warnings.Select(w => $"{w.TableName}.{w.Detail}"))
            ),
            // DB のカタログが正しく返さない列の定義を書き直して壊す列の変更・説明・列順を計画から外した（MySQL。Detail は「列名 (カタログが返した定義)」）
            SyncPlanWarningKind.ColumnDefinitionUnreadable => string.Format(
                Strings.SchemaSync_ExecuteConfirmColumnDefinitionUnreadable,
                BulletList(warnings.Select(w => $"{w.TableName}.{w.Detail}"))
            ),
            // DB の外の照合順序を使う親のキーへの外部キーは、同期の後の外部キーの検査が断られるので計画から外した
            // （SQLite。子の表がこの同期で足す表なら表の追加ごと。Detail は「外部キーの名前 (親の表: 親のキーの名指し)」）
            SyncPlanWarningKind.ForeignKeyToUncheckableParentKey => string.Format(
                Strings.SchemaSync_ExecuteConfirmForeignKeyToUncheckableParentKey,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // 同じ定義の外部キーを外す変更と作る変更（名前の変更など）は、片方だけを流すと外部キーが消えるか 2 本になるので、片方が計画から外れたら
            // もう片方も外した（Detail は「外す外部キーの名前 → 作る外部キーの名前」。同じ名前なら名前だけ）
            SyncPlanWarningKind.ForeignKeyReplacementWithdrawn => string.Format(
                Strings.SchemaSync_ExecuteConfirmForeignKeyReplacementWithdrawn,
                BulletList(warnings.Select(w => $"{w.TableName}: {w.Detail}"))
            ),
            // 同じ列の集合の一意制約を作る変更が計画から外れ、外す変更だけを流すと一意性が消えるので、外す変更も外した
            // （Detail は「外さない一意制約の名前 (構成列, …)」）
            SyncPlanWarningKind.KeyRemovalWithdrawn => string.Format(
                Strings.SchemaSync_ExecuteConfirmKeyRemovalWithdrawn,
                BulletList(warnings.Select(w => $"{w.TableName}: {w.Detail}"))
            ),
            // 図に入らない制約（無効化された制約・ほかのスキーマやデータベースの表の外部キー）に断られる変更を計画から外した
            // （Detail は「外した対象 (断らせる制約, …)」）
            SyncPlanWarningKind.BlockedByUnmodeledConstraint => string.Format(
                Strings.SchemaSync_ExecuteConfirmBlockedByUnmodeledConstraint,
                BulletList(warnings.Select(w => $"{w.TableName}: {w.Detail}"))
            ),
            // 図で型の無い列を書く変更を計画から外した（Detail は列名）
            SyncPlanWarningKind.ColumnWithoutType => string.Format(
                Strings.SchemaSync_ExecuteConfirmColumnWithoutType,
                BulletList(warnings.Select(w => $"{w.TableName}.{w.Detail}"))
            ),
            // 足した NOT NULL の timestamp の列を、DB が既存の行の分だけ使えない日時で埋めうる（変更は流す。Detail は列名）
            SyncPlanWarningKind.AddedTimestampMayFillZeroDate => string.Format(
                Strings.SchemaSync_ExecuteConfirmAddedTimestampMayFillZeroDate,
                BulletList(warnings.Select(w => $"{w.TableName}.{w.Detail}"))
            ),
            // 同じ表の一意制約と名前を分け合う外部キーを作るので、DB が断りうる（変更は流す。Detail は「外部キーの名前 (一意制約の名前)」）
            SyncPlanWarningKind.ForeignKeySharesUniqueConstraintName => string.Format(
                Strings.SchemaSync_ExecuteConfirmForeignKeySharesUniqueName,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            // 作る外部キーの両端の型の組を、DB が断るか、後の行を断りうる（変更は流す。Detail は「外部キーの名前 (子の列 型 → 親の列 型, …)」）
            SyncPlanWarningKind.SelectedForeignKeyTypesUncertain => string.Format(
                Strings.SchemaSync_ExecuteConfirmForeignKeyTypesUncertain,
                BulletList(warnings.Select(w => $"{w.TableName} / {w.Detail}"))
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    /// <summary>項目を「  • 」付きの 1 行ずつへ並べる</summary>
    private static string BulletList(IEnumerable<string> items) =>
        string.Join(Environment.NewLine, items.Select(item => "  • " + item));

    /// <summary>ダイアログを閉じる</summary>
    /// <remarks>同期の実行中は閉じない（<see cref="IsExecuting"/>。Esc もこのコマンドのボタンを経由する）。</remarks>
    [RelayCommand(CanExecute = nameof(CanClose))]
    private void Close()
    {
        if (ConfirmClose())
        {
            CloseAction?.Invoke(true);
        }
    }

    /// <summary>閉じてよいか（DB を変えている最中は偽。外れたままの制約の一覧か控えを失うときは、聞いて答えを返す）</summary>
    /// <remarks>閉じるボタンと、ビューの × ボタン・Esc が、どれもこの 1 か所を通す。</remarks>
    public bool ConfirmClose() => CanClose() && Restore.ConfirmClose();
}
