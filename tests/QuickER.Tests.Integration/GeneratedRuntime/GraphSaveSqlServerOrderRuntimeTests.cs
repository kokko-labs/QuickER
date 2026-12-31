using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using QuickER.Tests.CodeGen.CSharp;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 子が 2 つの表に分かれ、子どうしが参照し合うグラフの保存と一括の削除が、子の表の並びに依らず SQL Server で通ることを検証するテストクラス
/// </summary>
/// <remarks>
/// 書く順の総当たり（SQLite・インメモリ）が見つけた順の誤りの、いちばん小さい形を実装先ごとに流す。
/// 期待は、断られずに全部の行を書き、書いた行の数を返すこと。
/// </remarks>
[Collection(SqlServerContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(RuntimeFeatures.GraphSave, RuntimeTarget.AdoSqlServer)]
[RuntimeCell(RuntimeFeatures.GraphSave, RuntimeTarget.EfCoreSqlServer)]
[RuntimeCell(RuntimeFeatures.GraphSave, RuntimeTarget.Remote, Server = RuntimeTarget.AdoSqlServer)]
[RuntimeCell(
    RuntimeFeatures.GraphSave,
    RuntimeTarget.Remote,
    Server = RuntimeTarget.EfCoreSqlServer
)]
public sealed class GraphSaveSqlServerOrderRuntimeTests(SqlServerContainerFixture fixture)
    : IAsyncLifetime
{
    private static readonly KnownCaseLedger Ledger = new(
        nameof(GraphSaveSqlServerOrderRuntimeTests),
        [
            .. from backend in Enum.GetValues<TriggerGridBackend>()
            from orderCase in SaveOrderCase.All
            let cause = CauseOf(backend, orderCase)
            where cause is not null
            select cause.Value.Finding == GraphSaveAcceptedShapes.Finding
                ? KnownCaseLedger.Accepted(
                    $"{backend}/{orderCase.Id}",
                    cause.Value.Finding,
                    GraphSaveAcceptedShapes.Reason,
                    $"実際 {cause.Value.Answer} "
                )
                : KnownCaseLedger.Case(
                    $"{backend}/{orderCase.Id}",
                    cause.Value.Finding,
                    GraphSaveRedesignSlices.EfCore,
                    $"実際 {cause.Value.Answer} "
                ),
        ]
    );

    /// <summary>DB の連鎖が先に消した行を件数に入れるかの違い（数え方の決まりが docs に無い）</summary>
    private const string CascadedCount = "GS4-3（連鎖で消えた行の件数）";

    /// <summary>EF Core 版が、消す行の外部キーを手元の値で読む</summary>
    private const string ClearedLink = "7FC2（消す行の手元の外部キー）";

    /// <summary>EF Core 版が、手放す名前と取る名前を綴りのまま比べる</summary>
    private const string OtherCase = "7FC4（綴りだけ違う名前の受け渡し）";

    /// <summary>既知の失敗の原因と、答えの書き出し</summary>
    private static (string Finding, string Answer)? CauseOf(
        TriggerGridBackend backend,
        SaveOrderCase orderCase
    )
    {
        // グラフ保存では、EF Core が書く順を決める。DB の連鎖が消した出荷も件数に入れる
        if (backend is TriggerGridBackend.EfCore or TriggerGridBackend.RemoteEfCore)
        {
            var remote = backend == TriggerGridBackend.RemoteEfCore;

            return orderCase.Shape switch
            {
                SaveOrderShape.TakesNameOfCascadedShipment => (CascadedCount, "3"),
                SaveOrderShape.RemovedShipmentWithClearedLink => (
                    ClearedLink,
                    orderCase.Cascade ? "conflict-NotFound"
                    : remote ? "remote-500"
                    : "foreign-key"
                ),
                SaveOrderShape.TakesFreedNameInOtherCase
                or SaveOrderShape.TakesFreedNameWithTrailingSpace
                or SaveOrderShape.TakesFreedPaddedName => (
                    OtherCase,
                    remote ? "remote-500" : "unique"
                ),
                _ => null,
            };
        }

        // 連鎖で消える変更なしの出荷の名前を取る形だけが残る（docs のグラフ保存の節の制限）
        return orderCase.Shape == SaveOrderShape.TakesNameOfCascadedShipment
            ? (
                GraphSaveAcceptedShapes.Finding,
                backend == TriggerGridBackend.RemoteAdo ? "remote-500" : "unique"
            )
            : null;
    }

    public ValueTask InitializeAsync()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory(
        DisplayName = "[SQL Server の保存] 子が 2 つの表に分かれるグラフは、子の表の並びに依らず全部の行を書き、消す"
    )]
    [InlineData(TriggerGridBackend.Ado)]
    [InlineData(TriggerGridBackend.EfCore)]
    [InlineData(TriggerGridBackend.RemoteAdo)]
    [InlineData(TriggerGridBackend.RemoteEfCore)]
    public async Task Save_WritesSiblingTablesInAnyOrder(TriggerGridBackend backend)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var problems = new List<string>();
        using var log = SaveAnswerLog.Open($"order-sql-server-{backend}");

        foreach (
            var tables in SaveOrderCase.All.GroupBy(orderCase =>
                (orderCase.Cascade, orderCase.PadsNames)
            )
        )
        {
            await SaveOrderWorld.CreateTablesAsync(
                fixture,
                tables.Key.Cascade,
                tables.Key.PadsNames,
                cancellationToken
            );

            foreach (var orderCase in tables)
            {
                // 一括の削除は、リモートの口に無い
                if (
                    orderCase.Shape == SaveOrderShape.BulkDeleteWithUnsavedLink
                    && backend is TriggerGridBackend.RemoteAdo or TriggerGridBackend.RemoteEfCore
                )
                {
                    continue;
                }

                var expected = SaveOrderWorld.Expected(orderCase);
                var actual = await SaveOrderWorld.RunAsync(
                    fixture,
                    backend,
                    orderCase,
                    cancellationToken
                );
                log.Write(() => (orderCase.Id, actual, "", ""));
                Ledger.Run(
                    $"{backend}/{orderCase.Id}",
                    () => Assert.True(expected == actual, $"期待 {expected}\n  実際 {actual}"),
                    problems
                );
            }
        }

        KnownCaseLedger.ThrowIfAny(problems);
    }
}
