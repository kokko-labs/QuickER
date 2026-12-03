using System;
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
/// 端末の DB に、外部キーの検査を SQLite が断る表（親の列が一意でない外部キー＝「foreign key mismatch」）がある形：適用の外部キーの
/// 検査は main の表ごとに流し、適用と関わらない表は検査から外して適用を通し、関わる表（エンジンの表か、エンジンの表を参照する表）は
/// 表を名指しした例外で止めて何も適用しない
/// </summary>
/// <remarks>
/// <para>
/// 断られる外部キーは、端末の SQLite で <c>CREATE TABLE</c>・<c>ALTER TABLE … ADD COLUMN … REFERENCES</c> を流して作る（行は入れない＝
/// 空の表でも検査は断られる）。サーバーは既存の行の変更・新しい行（塊へ入る閾値 2 を超える）・行の削除を作り、塊の道では削除の段と
/// 塊の適用の両方を通す。
/// </para>
/// <para>
/// 関わらない表の 1 つ（同期の 1 回で全部の道の行）は名前に <c>"</c> を含み、検査の文へ表の名前を引用して渡すことを確かめる（引用を
/// 外すと、その表の検査が構文の誤りで断られ、断りの見分け（「foreign key mismatch」）に当たらずに適用が止まる）。
/// </para>
/// <para>
/// 断りの見分けを全部の <c>DbException</c> へ広げる誤りは行で示さない：ほかの理由の失敗（busy・interrupt）を検査の文にだけ決定的に
/// 起こす口が無い。
/// </para>
/// </remarks>
internal static partial class SyncEngineFixedRows
{
    /// <summary>関わらない断られる表の子の表の名前（名前に引用符を含まない形）</summary>
    private const string UnrelatedChildTable = "legacy_child";

    /// <summary>関わらない断られる表の子の表の名前（名前に引用符を含む形）</summary>
    private const string QuotedUnrelatedChildTable = "legacy \"quoted\" child";

    /// <summary>適用の入口</summary>
    private enum FkCheckEntry
    {
        /// <summary>同期</summary>
        Sync,

        /// <summary>受信だけの実行</summary>
        DownloadOnly,

        /// <summary>洗い替え</summary>
        Refresh,
    }

    /// <summary>関わる表が断られる形</summary>
    private enum RelatedBrokenShape
    {
        /// <summary>同期の表（イベント）に、一意でない列を参照する外部キーの列を足す</summary>
        EngineTable,

        /// <summary>同期しない表が、エンジンの表を正しく参照し、ほかの外部キーが断られる</summary>
        ReferrerViaOtherForeignKey,

        /// <summary>同期しない表が、エンジンの表の一意でない列（品目の題名）を参照する</summary>
        ReferrerViaBrokenForeignKey,
    }

    private static IEnumerable<ScenarioRow<SyncEngineFixedCase>> ForeignKeyMismatchRows()
    {
        var tag = RowTag.Ledger("m5-sync-fk-check");

        foreach (
            var entry in new[]
            {
                FkCheckEntry.Sync,
                FkCheckEntry.DownloadOnly,
                FkCheckEntry.Refresh,
            }
        )
        {
            foreach (var chunked in new[] { false, true })
            {
                var childTable =
                    entry == FkCheckEntry.Sync && !chunked
                        ? QuotedUnrelatedChildTable
                        : UnrelatedChildTable;

                yield return Row(
                    $"fk-mismatch-unrelated-table-{EntryId(entry)}-{RouteId(chunked)}-applies",
                    $"同期と関わらない表（{childTable}）の外部キーの検査を SQLite が断る（親の列が一意でない）端末で、{Describe(entry)}の"
                        + $"{RouteText(chunked)}適用は、その表を検査から外して止まらずに終わり、変更・新しい行・削除が降りる。断られる表には触らない",
                    (h, ct) => UnrelatedBrokenTableAppliesAsync(h, entry, chunked, childTable, ct),
                    tag
                );
            }
        }

        foreach (var chunked in new[] { false, true })
        {
            yield return Row(
                $"fk-mismatch-unrelated-table-with-unique-reference-local-table-{RouteId(chunked)}-holds-parent",
                "同期と関わらない表の外部キーの検査が断られる端末でも、主キーでない一意な列を参照する同期しない表の行の違反は見つかり、"
                    + $"{RouteText(chunked)}実行はサーバーが値を変えた親を保留して終わる。子が参照を外した次の実行で親が降りる",
                (h, ct) =>
                    UniqueReferenceHoldsParentAsync(
                        h,
                        UniqueReferrer.LocalTable,
                        chunked,
                        ct,
                        brokenUnrelatedTable: true
                    ),
                tag
            );
        }

        foreach (
            var shape in new[]
            {
                RelatedBrokenShape.EngineTable,
                RelatedBrokenShape.ReferrerViaOtherForeignKey,
                RelatedBrokenShape.ReferrerViaBrokenForeignKey,
            }
        )
        {
            foreach (var chunked in new[] { false, true })
            {
                yield return RefusalRow(shape, FkCheckEntry.Sync, chunked, tag);
            }
        }

        yield return RefusalRow(RelatedBrokenShape.EngineTable, FkCheckEntry.Refresh, false, tag);
        yield return RefusalRow(
            RelatedBrokenShape.EngineTable,
            FkCheckEntry.DownloadOnly,
            false,
            tag
        );
    }

    private static ScenarioRow<SyncEngineFixedCase> RefusalRow(
        RelatedBrokenShape shape,
        FkCheckEntry entry,
        bool chunked,
        RowTag tag
    ) =>
        Row(
            $"fk-mismatch-{ShapeId(shape)}-{EntryId(entry)}-{RouteId(chunked)}-refuses-naming-table",
            $"適用と関わる表（{Describe(shape)}）の外部キーの検査を SQLite が断る端末で、{Describe(entry)}の{RouteText(chunked)}適用は"
                + "その表を名指しした InvalidOperationException（内側に SQLite の断り）で止まり、端末の行と行の状態の表を変えない。"
                + "参照される列に一意の索引を張った次の実行で変更が降りる",
            (h, ct) => RelatedBrokenTableRefusesAsync(h, shape, entry, chunked, ct),
            tag
        );

    private static string EntryId(FkCheckEntry entry) =>
        entry switch
        {
            FkCheckEntry.Sync => "sync",
            FkCheckEntry.DownloadOnly => "download-only",
            _ => "refresh",
        };

    private static string Describe(FkCheckEntry entry) =>
        entry switch
        {
            FkCheckEntry.Sync => "同期",
            FkCheckEntry.DownloadOnly => "受信だけの実行",
            _ => "洗い替え",
        };

    private static string RouteId(bool chunked) => chunked ? "chunked" : "single";

    private static string RouteText(bool chunked) =>
        chunked ? "塊ごとに確定する道の" : "1 回で全部の道の";

    private static string ShapeId(RelatedBrokenShape shape) =>
        shape switch
        {
            RelatedBrokenShape.EngineTable => "engine-table",
            RelatedBrokenShape.ReferrerViaOtherForeignKey => "referrer-via-other-fk",
            _ => "referrer-via-broken-fk",
        };

    private static string Describe(RelatedBrokenShape shape) =>
        shape switch
        {
            RelatedBrokenShape.EngineTable => "同期の表に足した、一意でない列を参照する外部キー",
            RelatedBrokenShape.ReferrerViaOtherForeignKey =>
                "エンジンの表を参照し、ほかの外部キーが断られる同期しない表",
            _ => "エンジンの表の一意でない列を参照する同期しない表",
        };

    /// <summary>SQLite の識別子の引用（<c>"</c> を重ねる）</summary>
    private static string QuoteIdentifier(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";

    /// <summary>
    /// 同期と関わらない、外部キーの検査が断られる表の組を作る：一意でない列を持つ親 <c>legacy_parent</c> と、その列を参照する子
    /// （<paramref name="childTable"/>）
    /// </summary>
    private static async Task CreateUnrelatedBrokenTablesAsync(
        SyncEngineFixedHarness h,
        string childTable,
        CancellationToken ct
    )
    {
        await h.ExecuteLocalAsync(
            "CREATE TABLE legacy_parent (parent_id INTEGER PRIMARY KEY, code TEXT)",
            ct
        );
        await h.ExecuteLocalAsync(
            $"CREATE TABLE {QuoteIdentifier(childTable)} (child_id INTEGER PRIMARY KEY, code TEXT REFERENCES legacy_parent(code))",
            ct
        );
    }

    /// <summary>
    /// サーバーに最初の行（フォルダー 1・2、品目 11・12）を作って同期で端末へ降ろす。続く <see cref="ChangeServerAsync"/> がサーバーを
    /// 変える
    /// </summary>
    private static async Task SeedFkCheckAsync(SyncEngineFixedHarness h, CancellationToken ct)
    {
        await InsertServerFoldersAsync(h, ct, (1, null, "f1"), (2, null, "f2"));

        foreach (var key in new[] { 11, 12 })
        {
            await h.Server.Items.InsertAsync(
                new ModelItemEntity
                {
                    ItemId = key,
                    FolderId = 1,
                    Code = $"c-{key}",
                    Title = $"t{key}",
                    Payload = [0x0A, (byte)key],
                },
                ct
            );
        }

        await h.SyncAsync(WithoutBlobs, ct);
    }

    /// <summary>
    /// サーバーの他者が、フォルダー 1 の名前と品目 12 の題名を変え、品目 13 を作り、フォルダー 2 を消す（取得が塊へ入る閾値 2 を超える）
    /// </summary>
    private static async Task ChangeServerAsync(SyncEngineFixedHarness h, CancellationToken ct)
    {
        await RenameServerFolderAsync(h, 1, "f1-server", ct);
        var item12 = (await h.Server.Items.GetByIdAsync(12, ct))!;
        item12.Title = "t12-server";
        (await h.Server.Items.UpdateAsync(item12, cancellationToken: ct)).Should().BeTrue();
        await h.Server.Items.InsertAsync(
            new ModelItemEntity
            {
                ItemId = 13,
                FolderId = 1,
                Code = "c-13",
                Title = "t13",
                Payload = [0x0A, 13],
            },
            ct
        );
        (await h.Server.Folders.DeleteAsync(2, ct)).Should().BeTrue();
    }

    /// <summary>適用の入口を 1 回流す</summary>
    private static async Task RunFkCheckEntryAsync(
        SyncEngineFixedHarness h,
        SyncEngine engine,
        FkCheckEntry entry,
        CancellationToken ct
    )
    {
        switch (entry)
        {
            case FkCheckEntry.Sync:
                await h.SyncAsync(WithoutBlobs, ct, engine);
                break;

            case FkCheckEntry.DownloadOnly:
                await engine.DownloadAsync(WithoutBlobs, ct);
                break;

            default:
                await h.RefreshAsync(RefreshWithBlobs, ct, engine);
                break;
        }
    }

    /// <summary>関わらない表が断られる端末で、適用が通る形（<see cref="ForeignKeyMismatchRows"/>）</summary>
    private static async Task UnrelatedBrokenTableAppliesAsync(
        SyncEngineFixedHarness h,
        FkCheckEntry entry,
        bool chunked,
        string childTable,
        CancellationToken ct
    )
    {
        await SeedFkCheckAsync(h, ct);
        await CreateUnrelatedBrokenTablesAsync(h, childTable, ct);
        await ChangeServerAsync(h, ct);

        var engine = chunked ? SmallChunks(h.CreateEngine()) : h.CreateEngine();
        var routes = new List<SyncDownloadRoute>();
        engine.DownloadRouteObserved = routes.Add;
        var thrown = await Record.ExceptionAsync(() => RunFkCheckEntryAsync(h, engine, entry, ct));
        var observed =
            $"例外={thrown?.GetType().Name}: {thrown?.Message}／道={string.Join(",", routes)}";

        thrown.Should().BeNull(observed);
        routes
            .Should()
            .Contain(chunked ? SyncDownloadRoute.Chunked : SyncDownloadRoute.Single, observed);

        var local = await h.ReadLocalAsync(ct);
        local
            .Folders.Should()
            .NotContainKey(2, "サーバーで消した行は端末からも消える（" + observed + "）");
        local.Items.Should().ContainKey(13, "新しい行が降りる（" + observed + "）");
        DescribeRows(local)
            .Should()
            .Be(
                DescribeRows(await h.ReadServerAsync(ct)),
                "端末とサーバーの内容が同じ（" + observed + "）"
            );
        (
            await h.ScalarAsync(
                "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name IN ('legacy_parent', '"
                    + childTable.Replace("'", "''")
                    + "')",
                ct
            )
        )
            .Should()
            .Be("2", "断られる表はそのまま残る");
        (
            await h.ScalarAsync(
                "SELECT count(*) FROM sqlite_master WHERE type = 'trigger' AND tbl_name IN ('legacy_parent', '"
                    + childTable.Replace("'", "''")
                    + "')",
                ct
            )
        )
            .Should()
            .Be("0", "同期しない表にトリガーを張らない");
    }

    /// <summary>関わる表が断られる端末で、適用が名指しで止まる形（<see cref="ForeignKeyMismatchRows"/>）</summary>
    private static async Task RelatedBrokenTableRefusesAsync(
        SyncEngineFixedHarness h,
        RelatedBrokenShape shape,
        FkCheckEntry entry,
        bool chunked,
        CancellationToken ct
    )
    {
        await SeedFkCheckAsync(h, ct);

        string refusedTable;
        string uniqueIndex;

        switch (shape)
        {
            case RelatedBrokenShape.EngineTable:
                await h.ExecuteLocalAsync(
                    "CREATE TABLE legacy_parent (parent_id INTEGER PRIMARY KEY, code TEXT)",
                    ct
                );
                await h.ExecuteLocalAsync(
                    "ALTER TABLE model_events ADD COLUMN legacy_code TEXT REFERENCES legacy_parent(code)",
                    ct
                );
                refusedTable = ModelTables.Events;
                uniqueIndex = "CREATE UNIQUE INDEX legacy_parent_code ON legacy_parent(code)";
                break;

            case RelatedBrokenShape.ReferrerViaOtherForeignKey:
                await h.ExecuteLocalAsync(
                    "CREATE TABLE legacy_parent (parent_id INTEGER PRIMARY KEY, code TEXT)",
                    ct
                );
                await h.ExecuteLocalAsync(
                    "CREATE TABLE local_links (link_id INTEGER PRIMARY KEY, item_id INTEGER REFERENCES model_items(item_id), "
                        + "legacy_code TEXT REFERENCES legacy_parent(code))",
                    ct
                );
                refusedTable = "local_links";
                uniqueIndex = "CREATE UNIQUE INDEX legacy_parent_code ON legacy_parent(code)";
                break;

            default:
                await h.ExecuteLocalAsync(
                    "CREATE TABLE local_links (link_id INTEGER PRIMARY KEY, item_title TEXT REFERENCES model_items(title))",
                    ct
                );
                refusedTable = "local_links";
                uniqueIndex = "CREATE UNIQUE INDEX model_items_title ON model_items(title)";
                break;
        }

        var localBefore = Describe(await h.ReadLocalAsync(ct));
        var stateBefore = await h.ReadStateTablesAsync(ct);
        await ChangeServerAsync(h, ct);

        var engine = chunked ? SmallChunks(h.CreateEngine()) : h.CreateEngine();
        var routes = new List<SyncDownloadRoute>();
        engine.DownloadRouteObserved = routes.Add;
        var thrown = await Record.ExceptionAsync(() => RunFkCheckEntryAsync(h, engine, entry, ct));
        var observed =
            $"例外={thrown?.GetType().Name}: {thrown?.Message}／内側={thrown?.InnerException?.Message}／道={string.Join(",", routes)}";

        thrown.Should().BeOfType<InvalidOperationException>(observed);
        thrown!
            .Message.Should()
            .Contain($"\"{refusedTable}\"", "断られた表を名指しする（" + observed + "）");
        thrown
            .InnerException.Should()
            .NotBeNull(observed)
            .And.Subject.As<Exception>()
            .Message.Should()
            .Contain("foreign key mismatch", "内側に SQLite の断りを持つ（" + observed + "）");
        routes
            .Should()
            .Contain(chunked ? SyncDownloadRoute.Chunked : SyncDownloadRoute.Single, observed);
        Describe(await h.ReadLocalAsync(ct))
            .Should()
            .Be(localBefore, "何も適用しない（消した行も残る）（" + observed + "）");
        (await h.ReadStateTablesAsync(ct))
            .Should()
            .Equal(stateBefore, "行の状態の表と再開点を変えない（" + observed + "）");

        // 参照される列に一意の索引を張ると、次の実行で変更が降りる
        await h.ExecuteLocalAsync(uniqueIndex, ct);
        await RunFkCheckEntryAsync(h, engine, entry, ct);

        var local = await h.ReadLocalAsync(ct);
        local.Folders.Should().NotContainKey(2, "次の実行で削除が降りる");
        DescribeRows(local)
            .Should()
            .Be(DescribeRows(await h.ReadServerAsync(ct)), "次の実行で変更が降りる");
    }
}
