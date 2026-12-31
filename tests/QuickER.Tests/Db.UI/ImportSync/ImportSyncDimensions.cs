using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Db.UI.ImportSync;

/// <summary>取込と同期の表の次元表・網羅しない組の一覧・台帳の行</summary>
/// <remarks>行が宣言する（手を打つときの状態, 手の種類）を数える。網羅すべき組は状態 × 手の種類の全部。</remarks>
internal static class ImportSyncDimensions
{
    /// <summary>網羅しない組の照合の範囲</summary>
    public const string Scope = "db-import-sync";

    /// <summary>手を打つときの状態</summary>
    public const string State = "State";

    /// <summary>手の種類</summary>
    public const string Op = "Op";

    /// <summary>次元表</summary>
    public static DimensionTable Table =>
        new(
            EngineIds.Ai,
            [
                new Factor(
                    State,
                    Enum.GetValues<ImportSyncState>()
                        .Select(state => new Level(state.ToString()))
                        .ToList(),
                    "取込の図の状態・同期のコマンド・同期のダイアログの状態"
                ),
                new Factor(
                    Op,
                    Enum.GetValues<ImportSyncOp>().Select(op => new Level(op.ToString())).ToList(),
                    "手の種類"
                ),
            ]
        );

    /// <summary>網羅しない組の一覧（手で書いた静的な一覧）</summary>
    public static CoverageGapSet Gaps =>
        CoverageGap.Set(
            EngineIds.Ai,
            [
                .. Accepted(
                    [
                        ImportSyncState.ImportEmpty,
                        ImportSyncState.ImportClean,
                        ImportSyncState.ImportDirty,
                    ],
                    [
                        ImportSyncOp.Select,
                        ImportSyncOp.Refresh,
                        ImportSyncOp.Close,
                        ImportSyncOp.Save,
                        ImportSyncOp.Restore,
                        ImportSyncOp.Dismiss,
                        ImportSyncOp.SaveRestore,
                    ],
                    "DB 取込のコマンドは 1 回の取込（接続 → 取込 → 確認 → 置き換え → 通知）だけで、差分の選択・再計算・閉じる・スクリプトの保存の手を持たない（src/QuickER.Db.UI/DbImportCommandService.cs:43-143）"
                ),
                .. Accepted(
                    [ImportSyncState.ImportEmpty],
                    [ImportSyncOp.Confirm],
                    "失うものが無い図（エンティティもクエリも無く未保存でない）は、壊れるクエリも上書きする説明も無いので確認を出さない（src/QuickER.Provider/DiagramReplacementCheck.cs:30-31・:56-64）"
                ),
                .. Accepted(
                    [ImportSyncState.SyncCommand],
                    [
                        ImportSyncOp.Confirm,
                        ImportSyncOp.Fail,
                        ImportSyncOp.Select,
                        ImportSyncOp.Refresh,
                        ImportSyncOp.Close,
                        ImportSyncOp.Save,
                        ImportSyncOp.Restore,
                        ImportSyncOp.Dismiss,
                        ImportSyncOp.SaveRestore,
                    ],
                    "DB 同期のコマンドは接続ダイアログを開き、確定したら図を 1 回読んで同期のダイアログを開き、同期の後に読んだ物の一覧を図へ中継するだけで、確認・失敗の経路・差分の手を持たない（src/QuickER.Db.UI/DbSyncCommandService.cs:46-88）"
                ),
                .. Accepted(
                    [
                        ImportSyncState.SyncFresh,
                        ImportSyncState.SyncDiff,
                        ImportSyncState.SyncBusy,
                        ImportSyncState.SyncMissing,
                        ImportSyncState.SyncUnchecked,
                    ],
                    [ImportSyncOp.Pick],
                    "同期のダイアログは接続を確定した後に開くので、接続ダイアログの手を持たない（接続は DbSyncCommandService の側。src/QuickER.Db.UI/SchemaSyncDialogViewModel.cs のコンストラクタは確定した接続設定を受け取る）"
                ),
                .. Accepted(
                    [ImportSyncState.SyncBusy],
                    [ImportSyncOp.Confirm],
                    "再計算・実行の最中の実行は確認の前に抜ける（src/QuickER.Db.UI/SchemaSyncDialogViewModel.cs の ExecuteAsync）。抜けることは sync-dialog-refresh-in-progress-disables-operations-but-not-close が見る"
                ),
                .. Accepted(
                    [ImportSyncState.SyncFresh],
                    [ImportSyncOp.Restore, ImportSyncOp.Dismiss, ImportSyncOp.SaveRestore],
                    "差分を再計算する前は計画も一覧も無く、元に戻す・一覧から外す・戻す SQL の保存のどれも押せない（src/QuickER.Db.UI/ConstraintRestoreViewModel.cs の CanChangeMissing・CanSavePlanned）"
                ),
                .. Accepted(
                    [ImportSyncState.SyncDiff],
                    [ImportSyncOp.Restore, ImportSyncOp.Dismiss],
                    "外れたままの制約が無い差分では帯を出さず、元に戻す・一覧から外すを押せない（一覧があれば SyncMissing と数える。src/QuickER.Db.UI/ConstraintRestoreViewModel.cs の CanChangeMissing）"
                ),
                .. Accepted(
                    [ImportSyncState.SyncUnchecked],
                    [
                        ImportSyncOp.Confirm,
                        ImportSyncOp.Apply,
                        ImportSyncOp.Fail,
                        ImportSyncOp.Select,
                        ImportSyncOp.Save,
                    ],
                    "DB を読み直せていない間は差分もスクリプトも空で（不変条件 12）、選ぶ・実行する・同期の SQL を保存する相手が無い（src/QuickER.Db.UI/SchemaSyncDialogViewModel.cs の ClearDiffState）"
                ),
            ]
        );

    /// <summary>原理的に起こり得ない（状態, 手の種類）の項目（状態と手の種類の組ごとに 1 項目）</summary>
    private static IEnumerable<CoverageGapEntry> Accepted(
        ImportSyncState[] states,
        ImportSyncOp[] ops,
        string reason
    ) =>
        states.SelectMany(state =>
            ops.Select(op =>
                CoverageGap.AcceptedTuple(
                    Scope,
                    "P3-11b",
                    reason,
                    (State, state.ToString()),
                    (Op, op.ToString())
                )
            )
        );

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor =>
        new(
            EngineIds.Ai,
            "DbImportSync",
            "DB 取込・DB 同期のコマンドと同期のダイアログの操作の列の表（状態 × 手の種類・どの手の後にも不変条件 27 個を見張る）",
            Table,
            ImportSyncRows.Table.Count,
            [
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncDimensions.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncFakes.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncHarness.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncHarness.Selection.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.Import.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncCommand.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncExecute.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncPreview.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncSave.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncSelection.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncWaiting.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncDestructive.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncDefaultSchema.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncHarness.Restore.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncRestore.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncRestoreList.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncRestoreScript.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncDetached.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.ImportLoss.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.DatabaseObjects.cs",
                "tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncTests.cs",
            ],
            [
                "src/QuickER.Db.UI/DbImportCommandService.cs",
                "src/QuickER.Db.UI/DbSyncCommandService.cs",
                "src/QuickER.Db.UI/SchemaSyncDialogViewModel.cs",
                "src/QuickER.Db.UI/ConstraintRestoreViewModel.cs",
                "src/QuickER.Db.UI/ConstraintText.cs",
                "src/QuickER.Db.UI/SqlFileSaver.cs",
                "src/QuickER.Provider/SyncScriptFile.cs",
                "src/QuickER.Provider/ConstraintRestoreScriptFile.cs",
                "src/QuickER.Provider/Sync/Restore/ConstraintMatching.cs",
                "src/QuickER.Provider/Sync/Restore/ConstraintRestorePlans.cs",
                "src/QuickER.Provider/Sync/Restore/DetachedConstraintNotice.cs",
                "src/QuickER.Provider/Sync/Restore/MissingConstraintTracker.cs",
                "src/QuickER.Provider/Sync/Restore/PlannedConstraintChanges.cs",
                "src/QuickER.Provider/Sync/Restore/SchemaConstraint.cs",
            ]
        );

    /// <summary>行の触る組を数える</summary>
    public static void Observe(CoverageCounter counter, ImportSyncState state, ImportSyncOp op) =>
        counter.Observe(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [State] = state.ToString(),
                [Op] = op.ToString(),
            }
        );
}
