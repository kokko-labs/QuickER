using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuickER.Db.UI.Resources;
using QuickER.Gui.Abstractions;
using QuickER.Provider;
using QuickER.Provider.Sync.Restore;

namespace QuickER.Db.UI;

/// <summary>DB の読み直しの結果</summary>
/// <param name="IsRead">DB を読めたか（読めた後に差分を作れなくても真）</param>
/// <param name="Failure">読めなかったか、差分を作れなかったときの例外（成功なら <c>null</c>）</param>
internal sealed record SchemaReread(bool IsRead, Exception? Failure);

/// <summary>外れたままの制約を戻す側から見た、同期のダイアログ</summary>
internal interface IConstraintRestoreHost
{
    /// <summary>差分計算・実行の最中か（立っている間は操作を受け付けない）</summary>
    bool IsBusy { get; set; }

    /// <summary>DB を変えている最中か（立っている間は閉じられない）</summary>
    bool IsExecuting { get; set; }

    /// <summary>ステータス行</summary>
    string StatusMessage { get; set; }

    /// <summary>保存するファイルに書く DB の名前</summary>
    string SavedDatabaseName { get; }

    /// <summary>スキーマを書いていないテーブルを比べるスキーマ（無ければ <c>null</c>）</summary>
    string? UsedTableSchema { get; }

    /// <summary>DB を読み直し、差分と、外れたままの制約の一覧を作り直す</summary>
    /// <param name="progress">読んでいる間のステータス行</param>
    Task<SchemaReread> RereadAsync(string progress);

    /// <summary>挙げたテーブルの、図に入らない設定の一覧（直近に読んだ DB から引く。出すものが無ければ空）</summary>
    /// <param name="tableNames">テーブルの名前（図の名前か、図に無いテーブルの DB の名前）</param>
    string DescribeTableObjects(IReadOnlyList<string> tableNames);
}

/// <summary>帯に出す、外れたままの制約 1 行</summary>
/// <param name="Missing">外れたままの制約</param>
/// <param name="Name">制約の名指し</param>
/// <param name="Definition">制約の定義</param>
/// <param name="Note">別の定義へ変える途中だったことの知らせ（無ければ <c>null</c>）</param>
public sealed record MissingConstraintRow(
    MissingConstraint Missing,
    string Name,
    string Definition,
    string? Note
);

/// <summary>止まった同期の後に外れたままの制約の、知らせ・一覧の帯・「元に戻す」・戻す SQL の保存</summary>
/// <remarks>
/// <para>
/// 何が外れたままかは <see cref="MissingConstraintTracker"/> だけが答える。ここは、実行の前後に控えを渡し、読み直した DB を見せ、
/// 答えを画面へ出す。
/// </para>
/// <para>
/// 一覧と控えはダイアログを閉じると失われる（ファイルへ残さない）。残っている間は、閉じる前と次の実行の前に必ず知らせる。
/// </para>
/// </remarks>
public sealed partial class ConstraintRestoreViewModel : ObservableObject
{
    private static readonly IReadOnlyDictionary<MissingConstraint, string> NoReasons =
        new Dictionary<MissingConstraint, string>();

    private readonly IConstraintRestoreHost _host;
    private readonly IDatabaseProvider _provider;
    private readonly DbConnectionSettings _settings;
    private readonly SyncDialectCapabilities _capabilities;
    private readonly IDialogService _dialogs;
    private readonly SqlFileSaver _saver;
    private readonly MissingConstraintTracker _tracker;

    /// <summary>選んだ変更の計画が外し、途中で止まると外れたまま残りうる制約（計画を作れない間は空）</summary>
    private IReadOnlyList<PlannedConstraintDrop> _plannedDrops = [];

    /// <summary>計画を作った取込の結果に在る制約（戻す外部キーの列の並びを決める材料）</summary>
    private IReadOnlyList<SchemaConstraint> _plannedFrom = [];

    internal ConstraintRestoreViewModel(
        IConstraintRestoreHost host,
        IDatabaseProvider provider,
        DbConnectionSettings settings,
        SyncDialectCapabilities capabilities,
        IDialogService dialogs,
        SqlFileSaver saver
    )
    {
        _host = host;
        _provider = provider;
        _settings = settings;
        _capabilities = capabilities;
        _dialogs = dialogs;
        _saver = saver;
        _tracker = new MissingConstraintTracker(capabilities);
    }

    /// <summary>外れたままの制約（帯に出す行）</summary>
    public ObservableCollection<MissingConstraintRow> Rows { get; } = [];

    /// <summary>外れたままの制約があるか（帯を出すか）</summary>
    [ObservableProperty]
    private bool _hasMissing;

    /// <summary>帯の見出し</summary>
    [ObservableProperty]
    private string _heading = string.Empty;

    /// <summary>外した制約を付け直す SQL を書ける方言か</summary>
    /// <remarks>
    /// 書けない方言（SQLite）は、同期が 1 つのトランザクションで巻き戻るので、止まった後の一覧も作らない。
    /// </remarks>
    public bool CanWriteRestoreSql => _provider.SyncScriptBuilder.RestoreRunNotes is not null;

    // ---------------- 同期のダイアログから呼ばれる口 ----------------

    /// <summary>流す前の確認と保存する SQL で知らせる、同期が外す制約（文の順。無ければ空）</summary>
    internal IReadOnlyList<PlannedConstraintDrop> Detached { get; private set; } = [];

    /// <summary>選んだ変更の計画が変わったとき、前もって保存する SQL の材料を作り直す</summary>
    /// <param name="plan">計画（作れなかったら <c>null</c>）</param>
    /// <param name="live">計画を作った取込の結果</param>
    internal void SetPlan(SyncPlan? plan, SchemaImportResult live)
    {
        _plannedFrom =
            plan is null || !CanWriteRestoreSql ? [] : SchemaConstraints.Of(live, _capabilities);
        var changes =
            _plannedFrom.Count == 0
                ? null
                : PlannedConstraintChanges.Of(plan!, _plannedFrom, _capabilities);
        _plannedDrops = changes?.RestorableDrops ?? [];
        Detached = changes is null ? [] : DetachedConstraintNotice.Of(changes, _capabilities);
        SavePlannedCommand.NotifyCanExecuteChanged();
    }

    /// <summary>同期を流す直前に、DB の制約と計画を控える</summary>
    internal void Begin(SchemaImportResult before, SyncPlan plan)
    {
        if (CanWriteRestoreSql)
        {
            _tracker.Begin(before, plan);
        }
    }

    /// <summary>同期が成功したことを控える</summary>
    internal void Commit() => _tracker.Commit();

    /// <summary>読み直した DB から一覧を作り直す</summary>
    internal void Observe(SchemaImportResult live)
    {
        _tracker.Observe(live);
        ShowRows();
    }

    /// <summary>最中かどうかが変わったので、ボタンの有効・無効を見直す</summary>
    internal void NotifyBusyChanged()
    {
        RestoreCommand.NotifyCanExecuteChanged();
        DismissCommand.NotifyCanExecuteChanged();
        SaveMissingCommand.NotifyCanExecuteChanged();
        SavePlannedCommand.NotifyCanExecuteChanged();
    }

    /// <summary>次の実行の確認の詳細に出す、外れたままの制約の一覧（無ければ空）</summary>
    internal string DescribeForNextSync() =>
        HasMissing
            ? Strings.SchemaSync_ExecuteConfirmMissing + Environment.NewLine + DescribeMissing()
            : string.Empty;

    /// <summary>閉じると一覧か控えを失うときだけ聞き、閉じてよいかを返す</summary>
    internal bool ConfirmClose()
    {
        if (_tracker.IsUnchecked)
        {
            return _dialogs.ConfirmWarning(
                Strings.SchemaSync_CloseConfirmUnchecked,
                Strings.Common_Confirm
            );
        }

        return !HasMissing
            || _dialogs.ConfirmWarning(
                string.Format(Strings.SchemaSync_CloseConfirmMissing, Rows.Count),
                Strings.Common_Confirm
            );
    }

    /// <summary>同期が止まった後に、DB を読み直して、外れたままの制約を添えて 1 件だけ知らせる（承知すれば戻す）</summary>
    /// <remarks>
    /// 読み直しの間も閉じられないままにする（途中で閉じると、外れた制約を知らないまま控えを失う）。読み直してから知らせるのは、
    /// 失敗の知らせと「元に戻すか」の問いを 1 件にまとめるため。
    /// </remarks>
    /// <param name="error">同期が止まった理由</param>
    /// <param name="changedTables">
    /// 流した計画が変えるテーブル（読み直すと計画を作り直すので、流す前に控えたもの）。図に入らない設定を、読み直した DB から引いて添える。
    /// 添えないなら空
    /// </param>
    internal async Task HandleStoppedAsync(string error, IReadOnlyList<string> changedTables)
    {
        SchemaReread reread;

        try
        {
            reread = await _host
                .RereadAsync(string.Format(Strings.SchemaSync_CheckingMissing, error))
                .ConfigureAwait(true);
        }
        finally
        {
            _host.IsExecuting = false;
        }

        if (!reread.IsRead)
        {
            ShowUnreadable(error);
            return;
        }

        var tableObjects = _host.DescribeTableObjects(changedTables);

        if (!HasMissing)
        {
            var message = WithAutoIncrementNote(
                string.Format(Strings.SchemaSync_StoppedNothingMissing, error)
            );

            if (tableObjects.Length == 0)
            {
                _dialogs.ShowError(message, Strings.Common_Error);
            }
            else
            {
                _dialogs.ShowErrorDetails(message, tableObjects, Strings.Common_Error);
            }

            return;
        }

        if (
            _dialogs.ConfirmWarningDetails(
                string.Format(Strings.SchemaSync_StoppedMissing, error),
                // 決めることの要る一覧（外れたままの制約）を先に置く
                tableObjects.Length == 0
                    ? DescribeMissing()
                    : DescribeMissing() + Environment.NewLine + Environment.NewLine + tableObjects,
                Strings.Common_Error
            )
        )
        {
            await RestoreAllAsync().ConfigureAwait(true);
        }
    }

    // ---------------- 元に戻す ----------------

    private bool CanChangeMissing() => HasMissing && !_host.IsBusy;

    /// <summary>外れたままの制約を元に戻す</summary>
    [RelayCommand(CanExecute = nameof(CanChangeMissing))]
    private async Task RestoreAsync()
    {
        if (!CanChangeMissing())
        {
            return;
        }

        _host.IsBusy = true;

        try
        {
            await RestoreAllAsync().ConfigureAwait(true);
        }
        finally
        {
            _host.IsBusy = false;
        }
    }

    /// <summary>読み直した一覧の制約を 1 つずつ付け、もう 1 度読み直して結果を 1 件で知らせる</summary>
    /// <remarks>
    /// 知らせを読んでいる間に、つながったままの前の文が終わっていることも、ほかの人が付けていることもある。流す前に必ず読み直す。
    /// </remarks>
    private async Task RestoreAllAsync()
    {
        var reasons = new Dictionary<MissingConstraint, string>(ReferenceEqualityComparer.Instance);
        var ran = false;
        string? stopped = null;
        SchemaReread reread;
        _host.IsExecuting = true;

        try
        {
            reread = await _host.RereadAsync(Strings.SchemaSync_Restoring).ConfigureAwait(true);

            if (reread.IsRead && HasMissing)
            {
                ran = true;
                stopped = await AddMissingAsync(reasons).ConfigureAwait(true);
                reread = await _host.RereadAsync(Strings.SchemaSync_Restoring).ConfigureAwait(true);
            }
        }
        finally
        {
            _host.IsExecuting = false;
        }

        if (!reread.IsRead)
        {
            ShowUnreadable(stopped ?? reread.Failure!.Message);
        }
        else if (HasMissing)
        {
            _dialogs.ShowErrorDetails(
                Strings.SchemaSync_RestoreIncomplete,
                ConstraintText.List(_tracker.Missing, reasons, _tracker.LostAutoIncrements),
                Strings.Common_Error
            );
        }
        else
        {
            _dialogs.ShowInformation(
                WithAutoIncrementNote(
                    ran ? Strings.SchemaSync_RestoreSucceeded : Strings.SchemaSync_RestoreNotNeeded
                ),
                Strings.Common_Complete
            );
        }
    }

    /// <summary>一覧の制約を 1 つずつ付ける（断られても次へ進み、実行器が例外で抜けたら残りを流さない）</summary>
    /// <param name="reasons">付けられなかった制約の理由を書き足す先</param>
    /// <returns>実行器が例外で抜けたときの文（抜けなければ <c>null</c>）</returns>
    private async Task<string?> AddMissingAsync(Dictionary<MissingConstraint, string> reasons)
    {
        var missing = _tracker.Missing;
        string? stopped = null;

        foreach (
            var plan in ConstraintRestorePlans.Of(
                missing.Select(m => m.Constraint),
                _tracker.Present,
                _capabilities
            )
        )
        {
            var row = missing.Single(m => ReferenceEquals(m.Constraint, plan.Constraint));

            if (stopped is not null)
            {
                reasons[row] = Strings.SchemaSync_RestoreNotRun;
                continue;
            }

            string script;

            try
            {
                script = _provider.SyncScriptBuilder.Build(plan.Plan);
            }
            catch (Exception ex)
            {
                // DB にはあるが SQL に書けない名前など。その制約だけを飛ばす
                reasons[row] = ex.Message;
                continue;
            }

            try
            {
                var result = await _provider
                    .SyncExecutor.ExecuteAsync(_settings, script)
                    .ConfigureAwait(true);

                if (!result.Committed)
                {
                    // 流すのは 1 文だけなので、何文目で止まったかを添える実行器の文でなく、DB の文だけを出す
                    reasons[row] =
                        result.Batches.LastOrDefault(b => !b.Success)?.Error
                        ?? result.Error
                        ?? string.Empty;
                }
            }
            catch (Exception ex)
            {
                stopped = ex.Message;
                reasons[row] = ex.Message;
            }
        }

        return stopped;
    }

    /// <summary>行を一覧から外す（DB は変えない）</summary>
    [RelayCommand(CanExecute = nameof(CanDismiss))]
    private void Dismiss(MissingConstraintRow? row)
    {
        if (!CanDismiss(row))
        {
            return;
        }

        _tracker.Dismiss(row!.Missing);
        ShowRows();
        _host.StatusMessage = Strings.SchemaSync_MissingDismissed;
    }

    private bool CanDismiss(MissingConstraintRow? row) => row is not null && CanChangeMissing();

    // ---------------- 戻す SQL の保存 ----------------

    /// <summary>外れたままの制約を付ける SQL を、実行せずにファイルへ保存する</summary>
    [RelayCommand(CanExecute = nameof(CanChangeMissing))]
    private void SaveMissing()
    {
        if (CanChangeMissing())
        {
            Save(isBeforeSync: false, _tracker.Missing.Select(m => m.Constraint), _tracker.Present);
        }
    }

    private bool CanSavePlanned() => _plannedDrops.Count > 0 && !_host.IsBusy;

    /// <summary>これから流す同期が外す制約を付ける SQL を、同期を流す前にファイルへ保存する</summary>
    /// <remarks>保存した同期スクリプトを別の道具で流す人のため。QuickER で流して止まれば、一覧と「元に戻す」が出る。</remarks>
    [RelayCommand(CanExecute = nameof(CanSavePlanned))]
    private void SavePlanned()
    {
        if (CanSavePlanned())
        {
            Save(isBeforeSync: true, _plannedDrops.Select(d => d.Constraint), _plannedFrom);
        }
    }

    private void Save(
        bool isBeforeSync,
        IEnumerable<SchemaConstraint> constraints,
        IReadOnlyList<SchemaConstraint> present
    )
    {
        var content = SqlFileSaver.InEnglish(() =>
            new ConstraintRestoreScriptContent
            {
                Statements =
                [
                    .. ConstraintRestorePlans
                        .Of(constraints, present, _capabilities)
                        .Select(plan => new ConstraintRestoreStatement(
                            BuildOrExplain(plan),
                            isBeforeSync && !IsReaddedAsIs(plan.Constraint)
                        )),
                ],
                DatabaseType = _provider.DisplayName,
                DatabaseName = _host.SavedDatabaseName,
                TableSchema = _host.UsedTableSchema,
                RunNotes = _provider.SyncScriptBuilder.RestoreRunNotes!,
                IsBeforeSync = isBeforeSync,
            }
        );
        _saver.Save(
            ConstraintRestoreScriptFile.DefaultFileName,
            path => ConstraintRestoreScriptFile.Write(content, path)
        );
    }

    /// <summary>計画が同じ名前・同じ定義で付け直す制約か</summary>
    private bool IsReaddedAsIs(SchemaConstraint constraint) =>
        _plannedDrops.Any(d =>
            ReferenceEquals(d.Constraint, constraint) && d.Kind == PlannedConstraintDropKind.Readded
        );

    /// <summary>付ける文（SQL に書けない名前などで組めなければ、その理由のコメント）</summary>
    private string BuildOrExplain(ConstraintRestorePlan plan)
    {
        try
        {
            return _provider.SyncScriptBuilder.Build(plan.Plan);
        }
        catch (Exception ex)
        {
            return $"-- Not written: {SqlComment.Sanitize($"{ConstraintText.Name(plan.Constraint)}: {ex.Message}")}"
                + Environment.NewLine
                + Environment.NewLine;
        }
    }

    // ---------------- 文 ----------------

    private string DescribeMissing() =>
        ConstraintText.List(_tracker.Missing, NoReasons, _tracker.LostAutoIncrements);

    private string WithAutoIncrementNote(string message) =>
        ConstraintText.AutoIncrementNote(_tracker.LostAutoIncrements) is { } note
            ? message + "\n\n" + note
            : message;

    /// <summary>止まった後に DB も読めなかったことを知らせる（巻き戻る方言では、外れたままの制約があるとは言わない）</summary>
    private void ShowUnreadable(string error) =>
        _dialogs.ShowError(
            CanWriteRestoreSql
                ? string.Format(Strings.SchemaSync_StoppedUnreadable, error)
                : Strings.SchemaSync_ExecuteFailedMessage + "\n" + error,
            Strings.Common_Error
        );

    private void ShowRows()
    {
        Rows.Clear();

        foreach (var missing in _tracker.Missing)
        {
            Rows.Add(
                new MissingConstraintRow(
                    missing,
                    ConstraintText.Name(missing.Constraint),
                    ConstraintText.Definition(missing.Constraint),
                    ConstraintText.ChangeNote(missing)
                )
            );
        }

        HasMissing = Rows.Count > 0;
        Heading = HasMissing
            ? string.Format(Strings.SchemaSync_MissingHeading, Rows.Count)
            : string.Empty;
        NotifyBusyChanged();
    }
}
