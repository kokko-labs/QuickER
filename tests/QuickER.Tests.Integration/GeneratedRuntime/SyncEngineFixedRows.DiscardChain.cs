using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.GeneratedSyncModelFixture;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 表「新しいエンジンの決まった形の行」のうち、ServerWins で捨てる行（サーバーから主キーで読んで戻す行）が作る鎖の保留の行
/// </summary>
/// <remarks>
/// <para>
/// サーバーに根 1（名前 root）からの自己参照の鎖とフォルダー 50000（名前 h）を作って同期し、端末で鎖を消してフォルダー 50000 の名前を
/// root にする（どちらも未送信）。鎖の未送信だけを捨てる口で捨てると、Collect の同期は鎖を主キーで読んで戻すが、根は端末の未送信の
/// 50000 と名前が重なって保留になり、根を参照する行が違反で保留になる。保留した行を参照する行を同じ段で保留すれば、適用は鎖の深さに
/// 依らず 2 回以内の試行で確定する（1 段ずつ保留すると、深さ 200 を超える鎖は試行の上限に当たって毎回止まる）。
/// </para>
/// <para>
/// 鎖の深さは決まった水準 {50, 250} で受け、台帳の標準の軸にしない（深さが意味を持つのは鎖を歩く腕だけ）。混ざった鎖の行は、
/// 捨てる行の下にサーバーが足した行（取得した行）をつなぎ、2 つの出どころを 1 つの歩きで保留することを見る。
/// どの行も、端末の 50000 の名前を h へ戻した後の同期で、保留した鎖が降りて端末とサーバーの内容が同じになる。
/// </para>
/// </remarks>
internal static partial class SyncEngineFixedRows
{
    private static IEnumerable<ScenarioRow<SyncEngineFixedCase>> DiscardChainRows()
    {
        foreach (var depth in new[] { 50, 250 })
        {
            yield return Row(
                $"apply-attempts-discard-chain-root-held-depth-{depth}-stay-constant",
                $"捨てる口で捨てた深さ {depth} の自己参照の鎖（ServerWins で主キーで読んで戻す行）の根が、端末の未送信の行と名前が"
                    + "重なって保留されると、Collect の同期の適用は 2 回以内の試行で確定する（捨てる行も保留した行を参照する行として"
                    + "同じ段で保留する＝試行の数は鎖の深さに依らない）",
                (h, ct) => DiscardChainAttemptsAsync(h, depth, 0, ct),
                RowTag.Ledger("m6-d5")
            );
        }

        yield return Row(
            "apply-attempts-discard-chain-with-fetched-tail-depth-50-stay-constant",
            "捨てる口で捨てた深さ 25 の自己参照の鎖の下に、サーバーが深さ 25 の鎖を足してから同期すると（上半分が主キーで読んで"
                + "戻す行・下半分が取得した行）、根が名前の重なりで保留されても、Collect の同期の適用は 2 回以内の試行で確定する"
                + "（捨てる行の子として取得した行も同じ段で保留する）",
            (h, ct) => DiscardChainAttemptsAsync(h, 25, 25, ct),
            RowTag.Ledger("m6-d5")
        );
    }

    /// <summary>
    /// 捨てる行の鎖の試行の数：サーバーに根 1（名前 root）と、1 つ前の行を親にする <paramref name="discarded"/> − 1 段の鎖と、
    /// フォルダー 50000（名前 h）を作って同期する。サーバーが鎖の下に <paramref name="fetchedTail"/> 段を足し、端末で鎖を消して
    /// 50000 の名前を root にし、鎖の未送信だけを捨てて Collect の同期を流す
    /// </summary>
    private static async Task DiscardChainAttemptsAsync(
        SyncEngineFixedHarness h,
        int discarded,
        int fetchedTail,
        CancellationToken ct
    )
    {
        await InsertServerFoldersAsync(h, ct, (1, null, "root"));

        for (var id = 2; id <= discarded; id++)
        {
            await InsertServerFoldersAsync(h, ct, (id, id - 1, $"n{id}"));
        }

        await InsertServerFoldersAsync(h, ct, (50000, null, "h"));
        await h.SyncAsync(WithoutBlobs, ct);

        for (var id = discarded + 1; id <= discarded + fetchedTail; id++)
        {
            await InsertServerFoldersAsync(h, ct, (id, id - 1, $"n{id}"));
        }

        await h.ExecuteLocalAsync(
            $"DELETE FROM model_folders WHERE folder_id BETWEEN 1 AND {discarded}; "
                + "UPDATE model_folders SET name = 'root' WHERE folder_id = 50000;",
            ct
        );
        var chain = (await h.Engine.GetPendingChangesAsync(ct))
            .Where(row => row.TableName == ModelTables.Folders && row.KeyText != "50000")
            .ToList();
        chain.Should().HaveCount(discarded);
        (await h.Engine.DiscardPendingChangesAsync(chain, ct)).Should().Be(discarded);

        var engine = h.CreateEngine();
        var routes = new List<SyncDownloadRoute>();
        var attempts = new List<int>();
        engine.DownloadRouteObserved = routes.Add;
        engine.ApplyAttemptsObserved = attempts.Add;

        var thrown = await Record.ExceptionAsync(() => h.SyncAsync(WithoutBlobs, ct, engine));

        var observed =
            $"例外={thrown?.GetType().Name}: {thrown?.Message}／道={string.Join(",", routes)}"
            + $"／適用ごとの試行={string.Join(",", attempts)}";
        thrown.Should().BeNull(observed);
        routes.Should().Contain(SyncDownloadRoute.Single, observed);
        attempts.Should().NotBeEmpty(observed);
        attempts.Max().Should().BeLessThanOrEqualTo(2, observed);
        var local = await h.ReadLocalAsync(ct);
        Enumerable
            .Range(1, discarded + fetchedTail)
            .Where(local.Folders.ContainsKey)
            .Should()
            .BeEmpty("根が保留されている間、根につながる鎖は降りない（" + observed + "）");

        await h.ExecuteLocalAsync(
            "UPDATE model_folders SET name = 'h' WHERE folder_id = 50000",
            ct
        );
        await h.SyncAsync(WithoutBlobs, ct);

        Describe(await h.ReadLocalAsync(ct))
            .Should()
            .Be(
                Describe(await h.ReadServerAsync(ct)),
                "端末とサーバーの内容が同じ（" + observed + "）"
            );
    }
}
