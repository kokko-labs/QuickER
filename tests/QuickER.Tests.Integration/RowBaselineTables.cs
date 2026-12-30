using QuickER.Dialects;
using QuickER.Tests.Integration.Dialects.SyncPlanFuzz;
using QuickER.Tests.Integration.GeneratedRuntime;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration;

/// <summary>
/// Integration の札の対象の表の一覧（減るだけの写し <c>row-baseline.json</c> と照合する。tests/QuickER.Tests/TestSupport/CLAUDE.md
/// 「分岐の軸の台帳と新しい行の札」）
/// </summary>
/// <remarks>
/// <para>
/// 手で書く表は行 Id に、生成の表（形の行）は因子の水準と必ず含む行に札を付ける。表を足すときは、写しの JSON にその表の項目
/// （今の Id の全部）を手で足す（書き直しは写しに無い表を書かない）。
/// </para>
/// <para>一覧に入れない表（理由）：</para>
/// <list type="bullet">
/// <item>網羅の行の種の行（<see cref="SyncPlanCoverageRows"/> の Id に種の番号を含む行）：Id が種の番号を含み、生成器を変えるたびに選び直すので Id が安定しない。</item>
/// <item>来歴の行（<see cref="SyncPlanHistoryRows"/>・<see cref="SyncPlanScenarios"/> の <c>history-</c> の行）：全積の生成の行で、水準を足すと行が増える形。札は付けない（BX の対象外）。</item>
/// <item>同期のモデルの割り込みの全積から生成するシナリオ（<see cref="SyncModelScenarios.GeneratedInterruptNames"/>）：来歴の行と同じく全積の生成の行。</item>
/// <item>形の行の方言ごとの行（<c>d4-</c>）：生成の表なので行 Id でなく水準と必ず含む行に札を付ける。</item>
/// <item>方言の型の実 DB の表：5 方言で共有する行を基底の 1 つの Fact が回し、札を付ける行の単位が無い。</item>
/// </list>
/// </remarks>
internal static class RowBaselineTables
{
    /// <summary>写しのファイル（リポジトリの根からの相対パス）</summary>
    public const string BaselinePath = "tests/QuickER.Tests.Integration/row-baseline.json";

    /// <summary>同期の期待の行の表の名前</summary>
    public const string ExpectationRows = "SyncPlanExpectationRows";

    /// <summary>札の対象の表（今の Id と札）</summary>
    public static IReadOnlyList<BaselineTable> All() =>
        [
            BaselineTable.Of(ExpectationRows, SyncPlanExpectationRows.Table),
            BaselineTable.Of(
                BranchAxisLedgerEntries.ScenarioRows,
                SyncPlanScenarios.Table.Where(row =>
                    !row.Id.StartsWith(SyncPlanShapeRows.IdPrefix, StringComparison.Ordinal)
                    && !row.Id.StartsWith(SyncPlanHistoryRows.IdPrefix, StringComparison.Ordinal)
                )
            ),
            // 手で書いた行は網でも流す行（種の行は実 DB でだけ流す＝Net が偽）
            BaselineTable.Of(
                "SyncPlanCoverageRows",
                SyncPlanCoverageRows.Table.Where(row => row.Input.Net)
            ),
            BaselineTable.Of(SyncColumnChangeRows.TableName, SyncColumnChangeRows.Table),
            BaselineTable.Of("TranslatorParityPredicateRows", TranslatorParityPredicateRows.Table),
            BaselineTable.LevelsOf("SyncPlanShapeRows.Levels", SyncPlanShapeRows.Table),
            BaselineTable.RequiredRowsOf(
                "SyncPlanShapeRows.RequiredRows",
                SyncPlanShapeRows.RequiredRows
            ),
            BaselineTable.LevelsOf(
                "TranslatorParityBindingRows.Levels",
                TranslatorParityBindingRows.Table
            ),
            BaselineTable.RequiredRowsOf(
                "TranslatorParityBindingRows.RequiredRows",
                TranslatorParityBindingRows.RequiredRows
            ),
            // 同期のエンジンの決まった形の行（sync-engine の領域の照らす先）
            BaselineTable.Of(SyncEngineFixed, SyncEngineFixedRows.Table),
            BaselineTable.Of(SyncTriggerRecording, SyncTriggerRecordingRows.Table),
            BaselineTable.Of(SyncTriggerGuard, SyncTriggerGuardRows.Table),
            BaselineTable.Of(SyncModelCoverage, SyncModelCoverageRows.Table),
            // EF Core 版の 2 つめの文脈を戻した後の接続の持ち主（ef-core の領域）
            BaselineTable.Of(HeldBackOwnership, HeldBackOwnershipRows.Table),
            // 生 SQL の引数と結果・コマンドの形（raw-sql の領域）
            BaselineTable.Of(BranchAxisLedgerEntries.RawSqlRows, RawSqlBindingRows.Table),
            BaselineTable.Of(BranchAxisLedgerEntries.RawSqlCommands, RawSqlCommandRows.Table),
            // 列の値の読み書き（raw-sql の領域）
            BaselineTable.Of(BranchAxisLedgerEntries.SqliteColumnEdge, SqliteColumnEdgeRows.Table),
            BaselineTable.Of(BranchAxisLedgerEntries.SqliteStoredText, SqliteStoredTextRows.Table),
            BaselineTable.Of(
                BranchAxisLedgerEntries.SqliteBinaryStream,
                SqliteBinaryStreamRows.Table
            ),
            BaselineTable.Of(
                BranchAxisLedgerEntries.SqlServerTextParameter,
                SqlServerTextParameterRows.Table
            ),
            BaselineTable.Of(
                BranchAxisLedgerEntries.SqlServerCodePageText,
                CrudParityAdoSqlServerCodePageTextRuntimeTests.Table
            ),
            // EditModel の照会の実装先ごとの答え（editmodel の領域）
            BaselineTable.Of(EditModelRepositoryCheck, EditModelRepositoryCheckRows.Table),
            // サーバーに届かない判定と結果不明の包み（remote の領域）
            BaselineTable.Of(ConnectivityFailure, ConnectivityFailureRows.Table),
            BaselineTable.Of(DatabaseConnectivity, DatabaseConnectivityRows.Table),
            BaselineTable.Of(DatabaseStatement, DatabaseStatementRows.Table),
            // 条件の言い換えの規則・列・演算子・使う場所と、C# のソースに書いた条件
            BaselineTable.LevelsOf(ConditionRewriteLevels, ConditionRewriteDimensions.Table),
            new(
                ConditionRewriteSourceRowTable,
                [.. ConditionRewriteSourceRows.All.Select(row => new BaselineEntry(row.Id, null))]
            ),
            // 同期のモデルの決定的なシナリオは手で書いたものだけ（割り込みの全積の生成は外す）
            new(
                SyncModelScenarioTable,
                [
                    .. SyncModelScenarios.HandWritten.Select(scenario => new BaselineEntry(
                        scenario.Name,
                        scenario.Tag
                    )),
                ]
            ),
        ];

    /// <summary>条件の言い換えの次元表の水準の表の名前</summary>
    public const string ConditionRewriteLevels = "ConditionRewriteDimensions.Levels";

    /// <summary>条件の言い換えの、C# のソースに書いた条件の表の名前</summary>
    public const string ConditionRewriteSourceRowTable = "ConditionRewriteSourceRows";

    /// <summary>同期のエンジンの決まった形の行の表の名前</summary>
    public const string SyncEngineFixed = "SyncEngineFixedRows";

    /// <summary>トリガーの記録の表の名前</summary>
    public const string SyncTriggerRecording = "SyncTriggerRecordingRows";

    /// <summary>トリガーの守りの表の名前</summary>
    public const string SyncTriggerGuard = "SyncTriggerGuardRows";

    /// <summary>同期のモデルの網羅の行の表の名前</summary>
    public const string SyncModelCoverage = "SyncModelCoverageRows";

    /// <summary>EF Core 版の 2 つめの文脈を戻した後の接続の持ち主の表の名前</summary>
    public const string HeldBackOwnership = "HeldBackOwnershipRows";

    /// <summary>EditModel の照会の実装先ごとの答えの表の名前</summary>
    public const string EditModelRepositoryCheck = "EditModelRepositoryCheckRows";

    /// <summary>サーバーに届かない判定と結果不明の包みの表の名前</summary>
    public const string ConnectivityFailure = "ConnectivityFailureRows";

    /// <summary>DB に届かない判定の表の名前</summary>
    public const string DatabaseConnectivity = "DatabaseConnectivityRows";

    /// <summary>DB に届いた後の失敗の包みと判定の表の名前</summary>
    public const string DatabaseStatement = "DatabaseStatementRows";

    /// <summary>同期のモデルの手で書いた決定的なシナリオの表の名前</summary>
    public const string SyncModelScenarioTable = "SyncModelScenarios";

    /// <summary>
    /// 同期の期待の行で写しに無い行の方言の問題：実方言を 1 つでも持つ行は、能力の鍵の実方言（実 DB の段を持てば実 DB の段の方言も）と
    /// 札の外す方言を合わせて全実方言にする
    /// </summary>
    /// <param name="newRowIds">写しに無い期待の行の Id</param>
    public static IEnumerable<string> NewExpectationRowDialectProblems(
        IReadOnlyCollection<string> newRowIds
    )
    {
        foreach (var row in SyncPlanExpectationRows.Table.Where(row => newRowIds.Contains(row.Id)))
        {
            var excluded = (row.Tag?.Excluded ?? [])
                .Select(exclusion => exclusion.Target)
                .ToHashSet(StringComparer.Ordinal);

            foreach (
                var unknown in excluded.Where(target =>
                    !DialectNames.All.Contains(target, StringComparer.Ordinal)
                )
            )
            {
                yield return $"{ExpectationRows}: {row.Id}: 外す方言 {unknown} は実方言でない";
            }

            var netDialects = row
                .Input.Capabilities.Where(SyncPlanExpectationCapabilities.IsDialect)
                .ToHashSet(StringComparer.Ordinal);

            if (netDialects.Count == 0)
            {
                // 実方言を持たない行（合成の能力の鍵だけの網の行）は規則の外
                continue;
            }

            foreach (
                var missing in DialectNames.All.Where(dialect =>
                    !netDialects.Contains(dialect) && !excluded.Contains(dialect)
                )
            )
            {
                yield return $"{ExpectationRows}: {row.Id}: 新しい行は全実方言に流す（能力の鍵に {missing} が無い。外すなら札の Except に理由を書く）";
            }

            if (row.Input.Real is null)
            {
                continue;
            }

            var realDialects = row.Input.RealDialects.ToHashSet(StringComparer.Ordinal);

            foreach (
                var missing in DialectNames.All.Where(dialect =>
                    !realDialects.Contains(dialect) && !excluded.Contains(dialect)
                )
            )
            {
                yield return $"{ExpectationRows}: {row.Id}: 新しい行の実 DB の段は全実方言に流す（{missing} が無い。外すなら札の Except に理由を書く）";
            }
        }
    }
}
