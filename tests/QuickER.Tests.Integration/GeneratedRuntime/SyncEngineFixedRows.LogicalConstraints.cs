using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.GeneratedSyncModelFixture;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 表「同期のエンジンの決まった形の行」のうち、サーバーが断った書き込みの理由の確かめ（<c>ExplainRefusalAsync</c> の 3 つの問い）が
/// 論理の制約（DB に無い外部キー・一意制約）を数えない行と、同じ形の本物の制約の対照の行（要望 B2）。
/// 水準：問い 3 つ（一意な値を他者が持つ・親がサーバーに無い・削除する行をサーバーの行が参照する）× 制約 2 つ（論理・本物）
/// </summary>
/// <remarks>
/// <para>
/// どの行も、断られる書き込みをサーバー役の書き込みの失敗（<see cref="SyncModelFaults.ServerWriteFailure"/>）で起こす。論理の制約の行は
/// 論理の制約の 2 表（<see cref="SyncEngineFixedHarness.LogicalTables"/>）をエンジンの表に足し、その表の行の書き込みを失敗させる。
/// サーバーの状態は論理の制約で見れば断る理由に当たるが、DB はその制約を持たないので、理由の確かめは何も説明せず、元の例外で
/// 同期を終える（競合にしない）。本物の制約の行は既定の 4 表のエンジンで、同じ形のまま競合として報告する。
/// </para>
/// <para>
/// 空振りの守り：最初の同期は、理由の確かめの最初のサーバーの読み取りを失敗させる（<see cref="SyncModelFaults.FailNextServerRead"/>）。
/// 書き込みの失敗と読み取りの失敗をまとめた <see cref="AggregateException"/> で終われば、失敗の注入が狙った表の行に当たり、
/// 理由の確かめがサーバーを読みに行ったことが分かる。2 回目の同期が本当の答え（元の例外か競合）を表明する。
/// </para>
/// </remarks>
internal static partial class SyncEngineFixedRows
{
    private static IEnumerable<ScenarioRow<SyncEngineFixedCase>> LogicalConstraintRows() =>
        [
            Row(
                "refused-write-with-logical-unique-value-held-on-server-rethrows-original",
                "端末が論理の制約の子 2 を、サーバーの子 1 がもう持つ child_code（論理の一意制約の値）で挿入し、その書き込みが失敗すると、"
                    + "理由の確かめは論理の一意制約を数えず UniqueValueTakenOnServer にしない。同期は元の例外で終わり、次の同期で上がる",
                (h, ct) =>
                    RefusalExplanationAsync(h, RefusalQuestion.UniqueValue, logical: true, ct),
                LogicalRefusalTag()
            ),
            Row(
                "refused-insert-with-logical-parent-missing-on-server-rethrows-original",
                "端末が論理の外部キーの親 7（サーバーでは他者が消した）を参照する子 2 を挿入し、その書き込みが失敗すると、理由の確かめは"
                    + "論理の外部キーを数えず ParentMissingOnServer にしない。同期は元の例外で終わり、次の同期で上がる",
                (h, ct) =>
                    RefusalExplanationAsync(h, RefusalQuestion.ParentMissing, logical: true, ct),
                LogicalRefusalTag()
            ),
            Row(
                "refused-delete-of-row-referenced-through-logical-foreign-key-rethrows-original",
                "端末が論理の制約の親 1（サーバーでは他者が足した子 1 が論理の外部キーで参照する）を消し、その削除が失敗すると、"
                    + "理由の確かめは論理の外部キーを数えず DeleteRefusedOnServer にしない。同期は元の例外で終わり、次の同期で届く",
                (h, ct) =>
                    RefusalExplanationAsync(h, RefusalQuestion.DeleteReferenced, logical: true, ct),
                LogicalRefusalTag()
            ),
            Row(
                "refused-write-with-unique-value-held-on-server-is-reported-as-unique-value-taken",
                "端末が品目 1 の code をサーバーの品目 2 がもう持つ値（本物の一意制約）へ変え、その書き込みが失敗すると、"
                    + "UniqueValueTakenOnServer の競合として報告する（論理の一意制約の行の対照）",
                (h, ct) =>
                    RefusalExplanationAsync(h, RefusalQuestion.UniqueValue, logical: false, ct),
                RowTag.Control(
                    "refused-write-with-logical-unique-value-held-on-server-rethrows-original",
                    "要望 B2：同じ形の本物の一意制約は今までどおり競合として報告する（理由の確かめが数える制約の側）"
                )
            ),
            Row(
                "refused-insert-with-parent-missing-on-server-is-reported-as-parent-missing",
                "端末がフォルダー 2（サーバーでは他者が消した）を参照する品目 12 を挿入し、その書き込みが失敗すると、"
                    + "ParentMissingOnServer の競合として報告する（論理の外部キーの親の行の対照）",
                (h, ct) =>
                    RefusalExplanationAsync(h, RefusalQuestion.ParentMissing, logical: false, ct),
                RowTag.Control(
                    "refused-insert-with-logical-parent-missing-on-server-rethrows-original",
                    "要望 B2：同じ形の本物の外部キーは今までどおり競合として報告する（理由の確かめが数える制約の側）"
                )
            ),
            Row(
                "refused-delete-of-row-referenced-on-server-is-reported-as-delete-refused",
                "端末がフォルダー 1（サーバーでは他者が足した品目 21 が参照する）を消し、その削除が失敗すると、"
                    + "DeleteRefusedOnServer の競合として報告する（論理の外部キーの削除の行の対照）",
                (h, ct) =>
                    RefusalExplanationAsync(
                        h,
                        RefusalQuestion.DeleteReferenced,
                        logical: false,
                        ct
                    ),
                RowTag.Control(
                    "refused-delete-of-row-referenced-through-logical-foreign-key-rethrows-original",
                    "要望 B2：同じ形の本物の外部キーは今までどおり競合として報告する（理由の確かめが数える制約の側）"
                )
            ),
        ];

    /// <summary>論理の制約の行の札（要望 B2 の新しい機能）</summary>
    private static RowTag LogicalRefusalTag() =>
        RowTag.Reason(
            RowTagKind.NewFeature,
            "要望 B2：断られた理由の確かめは DB が持つ制約だけを数え、論理の外部キー・一意制約では競合にしない"
        );

    /// <summary>理由の確かめの問い</summary>
    private enum RefusalQuestion
    {
        /// <summary>挿入・更新の一意な値を、サーバーの別の行が持つ</summary>
        UniqueValue,

        /// <summary>挿入する行の親が、サーバーに無い</summary>
        ParentMissing,

        /// <summary>削除する行を、サーバーの行が参照する</summary>
        DeleteReferenced,
    }

    /// <summary>断られる書き込み（失敗させる行の表の型とキー・本物の制約なら報告される競合）</summary>
    private sealed record RefusedWrite(
        Type EntityType,
        int Key,
        (string Table, string Key, SyncConflictReason Reason)? Reported
    );

    private static async Task RefusalExplanationAsync(
        SyncEngineFixedHarness h,
        RefusalQuestion question,
        bool logical,
        CancellationToken ct
    )
    {
        var engine = logical
            ? h.CreateEngine(observe: null, leadingTables: h.LogicalTables())
            : h.Engine;
        var refused = logical
            ? await ArrangeLogicalRefusalAsync(h, engine, question, ct)
            : await ArrangeRealRefusalAsync(h, question, ct);

        List<Exception> failures = [];
        var lookupFailure = new InvalidOperationException("The refusal lookup failed.");
        h.Faults.ServerWriteFailure = (type, key) =>
        {
            if (type != refused.EntityType || !Equals(key, refused.Key))
            {
                return null;
            }

            var failure = new InvalidOperationException(
                $"The server refused the write of {type.Name} {key}."
            );
            failures.Add(failure);

            // 1 回目の同期だけ、断られた書き込みの次のサーバーの読み取り（＝理由の確かめの最初の読み取り）を失敗させる。
            // 同期の前に仕掛けると、取得の段のサーバーの読み取りに当たる
            if (failures.Count == 1)
            {
                h.Faults.FailNextServerRead(() => lookupFailure);
            }

            return failure;
        };

        try
        {
            // 1 回目：理由の確かめの最初のサーバーの読み取りが失敗する＝確かめが走ったことの見張り
            var probed = await Record.ExceptionAsync(() => h.SyncAsync(WithoutBlobs, ct, engine));

            failures.Should().HaveCount(1, "失敗の注入は狙った表の行の書き込みに 1 回だけ当たる");
            probed
                .Should()
                .BeOfType<AggregateException>(
                    $"書き込みの失敗の後に理由の確かめがサーバーを読みに行く（例外：{probed}）"
                )
                .Which.InnerExceptions.Should()
                .Equal([failures[0], lookupFailure]);

            // 2 回目：本当の答え
            SyncResult? result = null;
            var thrown = await Record.ExceptionAsync(async () =>
                result = await h.SyncAsync(WithoutBlobs, ct, engine)
            );

            failures.Should().HaveCount(2, "2 回目の同期も同じ行の書き込みを 1 回だけ試す");

            if (refused.Reported is { } reported)
            {
                thrown.Should().BeNull($"本物の制約の断りは競合として報告する（例外：{thrown}）");
                result!
                    .Conflicts.Select(c => (c.TableName, c.KeyText, c.Reason))
                    .Should()
                    .Equal([reported], "断られた書き込みは本物の制約の理由の競合");
            }
            else
            {
                thrown
                    .Should()
                    .BeSameAs(
                        failures[1],
                        $"論理の制約は理由を説明しないので、同期は元の例外で終わる（例外：{thrown}）"
                    );
            }

            (await engine.GetPendingChangesAsync(ct))
                .Select(p => (p.TableName, p.KeyText))
                .Should()
                .Equal(
                    [
                        (
                            ModelTables.TableOf(refused.EntityType),
                            refused.Key.ToString(CultureInfo.InvariantCulture)
                        ),
                    ],
                    "断られた書き込みは未送信のまま残る"
                );
        }
        finally
        {
            h.Faults.ServerWriteFailure = null;
            h.Faults.FailNextServerRead(null!);
        }

        if (logical)
        {
            // DB は論理の制約を持たないので、失敗が消えれば書き込みは通り、何も残らない
            var after = await h.SyncAsync(WithoutBlobs, ct, engine);
            after.Conflicts.Should().BeEmpty();
            (await engine.GetPendingChangesAsync(ct)).Should().BeEmpty("次の同期で上がる");
        }
    }

    /// <summary>
    /// 論理の制約の 2 表で、断られる書き込みの形を作る（サーバーに行を入れて端末へ降ろし、サーバーの他者と端末が書く）
    /// </summary>
    private static async Task<RefusedWrite> ArrangeLogicalRefusalAsync(
        SyncEngineFixedHarness h,
        SyncEngine engine,
        RefusalQuestion question,
        CancellationToken ct
    )
    {
        switch (question)
        {
            case RefusalQuestion.UniqueValue:
                await h.Server.LogicalParents.InsertAsync(LogicalParent(1), ct);
                await h.Server.LogicalChildren.InsertAsync(LogicalChild(1, 1, "x"), ct);
                await h.SyncAsync(WithoutBlobs, ct, engine);

                // 端末の DB にも論理の一意制約は無いので、同じ child_code の子を入れられる
                await h.ExecuteLocalAsync(
                    "INSERT INTO model_logical_children (logical_child_id, logical_parent_id, child_code) "
                        + "VALUES (2, 1, 'x')",
                    ct
                );

                return new(typeof(ModelLogicalChildrenEntity), 2, null);

            case RefusalQuestion.ParentMissing:
                await h.Server.LogicalParents.InsertAsync(LogicalParent(7), ct);
                await h.SyncAsync(WithoutBlobs, ct, engine);
                (await h.Server.LogicalParents.DeleteAsync(7, ct)).Should().BeTrue();
                await h.ExecuteLocalAsync(
                    "INSERT INTO model_logical_children (logical_child_id, logical_parent_id, child_code) "
                        + "VALUES (2, 7, 'y')",
                    ct
                );

                return new(typeof(ModelLogicalChildrenEntity), 2, null);

            default:
                await h.Server.LogicalParents.InsertAsync(LogicalParent(1), ct);
                await h.SyncAsync(WithoutBlobs, ct, engine);
                await h.Server.LogicalChildren.InsertAsync(LogicalChild(1, 1, "x"), ct);
                await h.ExecuteLocalAsync(
                    "DELETE FROM model_logical_parents WHERE logical_parent_id = 1",
                    ct
                );

                return new(typeof(ModelLogicalParentEntity), 1, null);
        }
    }

    /// <summary>既定の 4 表で、同じ形の断られる書き込みを作る（本物の一意制約・外部キー）</summary>
    private static async Task<RefusedWrite> ArrangeRealRefusalAsync(
        SyncEngineFixedHarness h,
        RefusalQuestion question,
        CancellationToken ct
    )
    {
        switch (question)
        {
            case RefusalQuestion.UniqueValue:
                await SeedItemsAsync(h, ct);
                await h.SyncAsync(WithoutBlobs, ct);
                await SetServerCodeAsync(h, 2, "c-x", ct);
                await h.ExecuteLocalAsync(
                    "UPDATE model_items SET code = 'c-x' WHERE item_id = 1",
                    ct
                );

                return new(
                    typeof(ModelItemEntity),
                    1,
                    (ModelTables.Items, "1", SyncConflictReason.UniqueValueTakenOnServer)
                );

            case RefusalQuestion.ParentMissing:
                await h.Server.Folders.InsertAsync(
                    new ModelFolderEntity { FolderId = 1, Name = "f1" },
                    ct
                );
                await h.Server.Folders.InsertAsync(
                    new ModelFolderEntity { FolderId = 2, Name = "f2" },
                    ct
                );
                await h.SyncAsync(WithoutBlobs, ct);
                (await h.Server.Folders.DeleteAsync(2, ct)).Should().BeTrue();
                await h.ExecuteLocalAsync(
                    "INSERT INTO model_items (item_id, folder_id, code, title, payload) "
                        + "VALUES (12, 2, 'c-12', 't12', X'0C')",
                    ct
                );

                return new(
                    typeof(ModelItemEntity),
                    12,
                    (ModelTables.Items, "12", SyncConflictReason.ParentMissingOnServer)
                );

            default:
                await h.Server.Folders.InsertAsync(
                    new ModelFolderEntity { FolderId = 1, Name = "f1" },
                    ct
                );
                await h.SyncAsync(WithoutBlobs, ct);
                await h.Server.Items.InsertAsync(
                    new ModelItemEntity
                    {
                        ItemId = 21,
                        FolderId = 1,
                        Code = "c-21",
                        Title = "t21",
                        Payload = [0x15],
                    },
                    ct
                );
                await h.ExecuteLocalAsync("DELETE FROM model_folders WHERE folder_id = 1", ct);

                return new(
                    typeof(ModelFolderEntity),
                    1,
                    (ModelTables.Folders, "1", SyncConflictReason.DeleteRefusedOnServer)
                );
        }
    }

    private static ModelLogicalParentEntity LogicalParent(int key) =>
        new() { LogicalParentId = key, ParentName = $"p{key}" };

    private static ModelLogicalChildrenEntity LogicalChild(int key, int parent, string code) =>
        new()
        {
            LogicalChildId = key,
            LogicalParentId = parent,
            ChildCode = code,
        };
}
