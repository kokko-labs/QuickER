using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;
using AwesomeAssertions;
using QuickER.Tests.GeneratedSyncModelFixture;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 表「同期のエンジンの決まった形の行」のうち、実行を <see cref="TransactionScope"/> で囲む行。水準は実行の入口（同期・送信だけ・受信だけ・
/// 洗い替え）× 囲み（外のトランザクションがある・<see cref="TransactionScopeOption.Suppress"/> で外から切り離す）
/// </summary>
/// <remarks>
/// 直結のサーバーへの書き込みは外のトランザクションに加わり、端末の記録は加わらない。外を巻き戻すと、サーバーに無い変更を
/// 送信済みとして残すので、始める前に断る。
/// </remarks>
internal static partial class SyncEngineFixedRows
{
    private static IEnumerable<ScenarioRow<SyncEngineFixedCase>> OuterTransactionRows() =>
        [
            Row(
                "outer-transaction-refuses-every-entry",
                "TransactionScope の中では、同期・送信だけ・受信だけ・洗い替えのどれも InvalidOperationException で断り、何も送らず、"
                    + "何も降ろさず、行の状態の表を変えない。囲みの外の次の同期が収束する",
                OuterTransactionRefusedAsync,
                OuterTransactionTag()
            ),
            Row(
                "outer-transaction-suppressed-runs-every-entry",
                "TransactionScope の中でも、Suppress の囲みで外から切り離せば、送信だけ・受信だけ・同期・洗い替えのどれも通り、外を"
                    + "巻き戻しても、端末とサーバーは同じ内容のまま残る",
                OuterTransactionSuppressedAsync,
                OuterTransactionTag()
            ),
        ];

    private static RowTag OuterTransactionTag() =>
        RowTag.Reason(
            RowTagKind.NewFeature,
            "同期を TransactionScope で囲む呼び出しを、始める前に断る（切り離した囲みは通す）"
        );

    /// <summary>送るもの（フォルダー 1 の編集）と降ろすもの（フォルダー 2）を置く</summary>
    private static async Task SeedBothWaysAsync(SyncEngineFixedHarness h, CancellationToken ct)
    {
        await h.Server.Folders.InsertAsync(new ModelFolderEntity { FolderId = 1, Name = "f1" }, ct);
        await h.SyncAsync(null, ct);
        await h.ExecuteLocalAsync(
            "UPDATE model_folders SET name = 'local-edit' WHERE folder_id = 1",
            ct
        );
        await h.Server.Folders.InsertAsync(new ModelFolderEntity { FolderId = 2, Name = "f2" }, ct);
    }

    /// <summary>実行の入口（送信だけ・受信だけ・同期・洗い替えの順）</summary>
    private static IReadOnlyList<(string Name, Func<Task> Call)> Entries(
        SyncEngineFixedHarness h,
        CancellationToken ct
    ) =>
        [
            ("UploadAsync", () => h.Engine.UploadAsync(new SyncOptions(), [], ct)),
            ("DownloadAsync", () => h.Engine.DownloadAsync(new SyncOptions(), ct)),
            ("SyncAsync", () => h.SyncAsync(null, ct)),
            (
                "RefreshAsync",
                () =>
                    h.RefreshAsync(
                        new SyncRefreshOptions { DiscardLocalUnboundedBinaries = true },
                        ct
                    )
            ),
        ];

    private static async Task OuterTransactionRefusedAsync(
        SyncEngineFixedHarness h,
        CancellationToken ct
    )
    {
        await SeedBothWaysAsync(h, ct);
        var stateBefore = await h.ReadStateTablesAsync(ct);
        var localBefore = Describe(await h.ReadLocalAsync(ct));
        var serverBefore = Describe(await h.ReadServerAsync(ct));

        foreach (var (name, call) in Entries(h, ct))
        {
            Exception? thrown;

            using (new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
            {
                thrown = await Record.ExceptionAsync(call);
            }

            thrown
                .Should()
                .BeOfType<InvalidOperationException>($"{name} は囲みの中で断る")
                .Which.Message.Should()
                .Contain("TransactionScope");
            (await h.ReadStateTablesAsync(ct))
                .Should()
                .Equal(stateBefore, $"{name} は行の状態の表を変えない");
            Describe(await h.ReadLocalAsync(ct))
                .Should()
                .Be(localBefore, $"{name} は何も降ろさない");
            Describe(await h.ReadServerAsync(ct))
                .Should()
                .Be(serverBefore, $"{name} は何も送らない");
        }

        await h.SyncAsync(null, ct);
        await AssertBothWaysArrivedAsync(h, ct);
    }

    private static async Task OuterTransactionSuppressedAsync(
        SyncEngineFixedHarness h,
        CancellationToken ct
    )
    {
        await SeedBothWaysAsync(h, ct);

        using (new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
        {
            foreach (var (_, call) in Entries(h, ct))
            {
                using var suppressed = new TransactionScope(
                    TransactionScopeOption.Suppress,
                    TransactionScopeAsyncFlowOption.Enabled
                );
                await call();
                suppressed.Complete();
            }
        }

        await AssertBothWaysArrivedAsync(h, ct);
    }

    private static async Task AssertBothWaysArrivedAsync(
        SyncEngineFixedHarness h,
        CancellationToken ct
    )
    {
        var server = await h.ReadServerAsync(ct);
        server.Folders[1].Name.Should().Be("local-edit", "端末の編集がサーバーへ届く");
        var local = await h.ReadLocalAsync(ct);
        local.Folders[1].Name.Should().Be("local-edit");
        local.Folders[2].Name.Should().Be("f2", "サーバーの行が端末へ降りる");
        (await PendingAsync(h, ct)).Should().BeEmpty("未送信は残らない");
    }
}
