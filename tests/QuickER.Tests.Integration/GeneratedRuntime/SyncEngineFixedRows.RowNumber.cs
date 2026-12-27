using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.GeneratedSyncModelFixture;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// SQLite の行の番号の別名（<c>rowid</c>・<c>oid</c>・<c>_rowid_</c>）が同じ名前の列に隠れる端末の表と、番号を持たない端末の表
/// （<c>WITHOUT ROWID</c>）で、エンジンが自分の書いた行と、外部キーに違反した子の行を取り違えない行
/// </summary>
/// <remarks>
/// <para>
/// 列は端末の表にだけあり、図には無い（端末のアプリが足した列）。値は、番号と取り違えると別の行に当たるように入れる。
/// </para>
/// <para>
/// 違反した子の行を名指しできない形（3 つの名前が全部列にある表・<c>WITHOUT ROWID</c> の表）は、行を取り違えずに例外で止まり、
/// 端末の行を変えない。
/// </para>
/// </remarks>
internal static partial class SyncEngineFixedRows
{
    private const string RowNumberTag = "m7-rowid-hidden-by-column";

    /// <summary>行の番号で行を名指せるかを決める、端末の表の形</summary>
    /// <param name="Id">行の Id に入れる名前</param>
    /// <param name="Columns">別名と同じ名前の列</param>
    /// <param name="WithoutRowid"><c>WITHOUT ROWID</c> の表か</param>
    private sealed record RowNumberShape(string Id, string[] Columns, bool WithoutRowid)
    {
        /// <summary>列が、表の行から計算する生成列か（列の一覧の <c>table_info</c> は生成列を返さない）</summary>
        public bool IsGenerated { get; init; }

        /// <summary>同期しない表の名前（<c>.</c> を含む名前も、スキーマと表に分けない）</summary>
        public string LocalTable { get; init; } = "local_notes";

        /// <summary>行の番号の別名が 1 つでも空いていて、番号がある表か</summary>
        public bool CanNameRows => !WithoutRowid && Columns.Length < 3;
    }

    // 表はもう 1 つのファイルの静的な初期化で組むので、フィールドにすると組む時点でまだ null のことがある
    private static RowNumberShape[] RowNumberShapes =>
        [
            new("rowid-column", ["rowid"], false),
            new("all-alias-columns", ["rowid", "oid", "_rowid_"], false),
            new("without-rowid", [], true),
            new("without-rowid-rowid-column", ["rowid"], true),
        ];

    /// <summary>空いた別名で子の行を名指せるかだけを見る形（別名が 1 つだけ空く表・生成列・名前に <c>.</c> のある表）</summary>
    private static RowNumberShape[] ChildOnlyShapes =>
        [
            new("no-alias-column", [], false),
            new("rowid-and-underscored-columns", ["rowid", "_rowid_"], false),
            new("rowid-and-oid-columns", ["rowid", "oid"], false),
            new("oid-and-underscored-columns", ["oid", "_rowid_"], false),
            new("mixed-case-alias-columns", ["ROWID", "_RowId_"], false),
            new("generated-alias-columns", ["rowid", "_rowid_"], false) { IsGenerated = true },
            new("dotted-table", ["rowid", "_rowid_"], false) { LocalTable = "local.notes" },
        ];

    private static IEnumerable<ScenarioRow<SyncEngineFixedCase>> RowNumberRows() =>
        [
            .. RowNumberShapes.Select(shape =>
                Row(
                    $"row-number-{shape.Id}-download-inserts-keep-unsent-edit",
                    $"端末のラベルの表が {Describe(shape)} でも、降ろした新しい 2 行の印は、その 2 行に付く。別の行の未送信の編集は消えず、"
                        + "次の同期でサーバーへ届き、降りた行の端末での編集も競合なしで届く",
                    (h, ct) => InsertedRowsAreMarkedAsync(h, shape, ct),
                    RowTag.Ledger(RowNumberTag)
                )
            ),
            .. RowNumberShapes.Select(shape =>
                Row(
                    $"row-number-{shape.Id}-download-inserts-keep-unsent-edit-versioned",
                    $"版のある表（イベント・{Describe(shape)}）でも、降ろした新しい 2 行の印は、その 2 行に付く。別の行の未送信の編集は消えず、"
                        + "次の同期で競合なしでサーバーへ届く",
                    (h, ct) => InsertedVersionedRowsAreMarkedAsync(h, shape, ct),
                    RowTag.Ledger(RowNumberTag)
                )
            ),
            .. RowNumberShapes
                .Where(shape => !shape.WithoutRowid)
                .Select(shape =>
                    Row(
                        $"row-number-{shape.Id}-existing-violation-does-not-hide-a-new-one",
                        $"同期しないローカルの表（{Describe(shape)}）に、前から親の無い子があっても、サーバーの変更で親を失う別の子を、"
                            + "前からの違反とみなさない（両方の子の列は同じ値を持つ）",
                        (h, ct) =>
                            ViolatingChildIsNamedAsync(
                                h,
                                shape,
                                synced: false,
                                ct,
                                hasOrphan: true
                            ),
                        RowTag.Ledger(RowNumberTag)
                    )
                ),
            .. ChildOnlyShapes
                .Concat(RowNumberShapes)
                .SelectMany(shape =>
                    // 同期する表の名前は図の名前なので、同期しない表だけが別の名前を持つ
                    (shape.LocalTable == "local_notes" ? new[] { false, true } : [false]).Select(
                        synced =>
                            Row(
                                $"row-number-{shape.Id}-{(synced ? "excluded" : "local")}-child-{(shape.CanNameRows ? "holds-its-own-parent" : "stops-without-changing-rows")}",
                                $"{(synced ? "その実行で除外した同期する表" : "同期しないローカルの表")}（{Describe(shape)}）の 2 行が品目 2 つの code を参照し、"
                                    + "サーバーが片方の code を変えると、"
                                    + (
                                        shape.CanNameRows
                                            ? "その品目だけが保留され、もう片方の品目の変更は降りる"
                                            : "子の行を名指しできないので同期は例外で止まり、端末の行は変わらない"
                                    ),
                                (h, ct) => ViolatingChildIsNamedAsync(h, shape, synced, ct),
                                RowTag.Ledger(RowNumberTag)
                            )
                    )
                ),
        ];

    private static string Describe(RowNumberShape shape) =>
        (shape.WithoutRowid ? "WITHOUT ROWID" : "行の番号のある表")
        + (
            shape.Columns.Length == 0
                ? ""
                : $"・{string.Join("・", shape.Columns)} という名前の{(shape.IsGenerated ? "生成列" : "列")}あり"
        );

    /// <summary>別名と同じ名前の列の定義（生成列は、品目 11 の子に 2、12 の子に 1 を答える）</summary>
    private static string AliasColumns(RowNumberShape shape) =>
        string.Concat(
            shape.Columns.Select(name =>
                shape.IsGenerated
                    ? $"\"{name}\" INTEGER GENERATED ALWAYS AS ({SwappedNumber}), "
                    : $"\"{name}\" INTEGER NOT NULL DEFAULT 0, "
            )
        );

    /// <summary>本当の番号（品目 11 の子が 1、12 の子が 2）と逆の値</summary>
    private const string SwappedNumber = "CASE item_id WHEN 11 THEN 2 ELSE 1 END";

    /// <summary>端末の空の表を、その形に作り直す（外したトリガーは、次に包んだ接続を開いたときに張り直される）</summary>
    private static async Task ReshapeAsync(
        SyncEngineFixedHarness h,
        string table,
        RowNumberShape shape,
        string extraColumns,
        CancellationToken ct
    )
    {
        var sql = (
            await h.ScalarAsync(
                $"SELECT sql FROM sqlite_master WHERE type = 'table' AND name = '{table}'",
                ct
            )
        )!;
        var open = sql.IndexOf('(', StringComparison.Ordinal) + 1;
        await h.ExecuteLocalAsync(
            $"DROP TABLE \"{table}\"; {sql[..open]} {AliasColumns(shape)}{extraColumns}{sql[open..]}{(shape.WithoutRowid ? " WITHOUT ROWID" : "")};",
            ct
        );
    }

    /// <summary>降ろした新しい行の印が、別の行に付かない</summary>
    private static async Task InsertedRowsAreMarkedAsync(
        SyncEngineFixedHarness h,
        RowNumberShape shape,
        CancellationToken ct
    )
    {
        async Task InsertServerLabelAsync(string code) =>
            await h.Server.Labels.InsertAsync(
                new ModelLabelEntity
                {
                    LabelCode = code,
                    FolderId = 1,
                    Caption = code,
                },
                ct
            );

        // ラベルは版の無い表なので、後勝ちのモードでだけ降りる
        var options = new SyncOptions { Mode = SyncMode.LastWriteWins };
        await ReshapeAsync(h, ModelTables.Labels, shape, "", ct);
        await InsertServerFoldersAsync(h, ct, (1, null, "f1"));
        await InsertServerLabelAsync("a");
        await h.SyncAsync(options, ct);

        // a の行の列に、次に入る行の番号（2）を入れる。番号の無い表は番号を進めないので、開いたばかりの接続が答える 0 を入れる
        foreach (var column in shape.Columns)
        {
            await h.ExecuteUntrackedAsync(
                $"UPDATE model_labels SET \"{column}\" = {(shape.WithoutRowid ? 0 : 2)}",
                ct
            );
        }

        await h.ExecuteLocalAsync(
            "UPDATE model_labels SET caption = 'a-edited' WHERE label_code = 'a'",
            ct
        );
        await InsertServerLabelAsync("b");
        await InsertServerLabelAsync("c");
        await h.Engine.DownloadAsync(options, ct);

        (await h.ReadLocalAsync(ct)).Labels.Keys.Should().BeEquivalentTo("a", "b", "c");
        var pending = string.Join(
            ",",
            (await h.Engine.GetPendingChangesAsync(ct)).Select(row =>
                $"{row.TableName}/{row.KeyText}"
            )
        );

        await h.ExecuteLocalAsync(
            "UPDATE model_labels SET caption = 'b-edited' WHERE label_code = 'b'",
            ct
        );
        var result = await h.SyncAsync(options, ct);

        // 印が消えた行の編集は、次の同期でサーバーの値に上書きされる。サーバーと端末の値まで見てから、1 つにまとめて比べる
        var server = (await h.ReadServerAsync(ct)).Labels;
        var local = (await h.ReadLocalAsync(ct)).Labels;
        var left = (await h.Engine.GetPendingChangesAsync(ct)).Select(row => row.KeyText);
        var observed =
            $"降ろした後の未送信=[{pending}] サーバー=[{string.Join(",", Captions(server))}]"
            + $" 端末=[{string.Join(",", Captions(local))}] 競合={result.Conflicts.Count} 残り=[{string.Join(",", left)}]";

        observed
            .Should()
            .Be(
                $"降ろした後の未送信=[{ModelTables.Labels}/a] サーバー=[a-edited,b-edited,c] 端末=[a-edited,b-edited,c] 競合=0 残り=[]",
                "実際は " + observed
            );
    }

    /// <summary>版のある表で、降ろした新しい行の印が、別の行に付かない</summary>
    private static async Task InsertedVersionedRowsAreMarkedAsync(
        SyncEngineFixedHarness h,
        RowNumberShape shape,
        CancellationToken ct
    )
    {
        async Task InsertServerEventAsync(int day) =>
            await h.Server.Events.InsertAsync(
                new ModelEventEntity
                {
                    EventAt = new DateTime(2026, 3, day, 9, 0, 0),
                    ItemId = 11,
                    Memo = $"e{day}",
                },
                ct
            );

        async Task EditAsync(int day) =>
            await h.ExecuteLocalAsync(
                $"UPDATE model_events SET memo = 'e{day}-edited' WHERE memo = 'e{day}'",
                ct
            );

        await ReshapeAsync(h, ModelTables.Events, shape, "", ct);
        await InsertServerFoldersAsync(h, ct, (1, null, "f1"));
        await h.Server.Items.InsertAsync(
            new ModelItemEntity
            {
                ItemId = 11,
                FolderId = 1,
                Code = "c-11",
                Title = "t11",
                Payload = [0x0A],
            },
            ct
        );
        await InsertServerEventAsync(1);
        await h.SyncAsync(WithoutBlobs, ct);

        // 1 日の行の列に、次に入る行の番号を入れる（番号の無い表は、上の行と同じく 0）
        foreach (var column in shape.Columns)
        {
            await h.ExecuteUntrackedAsync(
                $"UPDATE model_events SET \"{column}\" = {(shape.WithoutRowid ? 0 : 2)}",
                ct
            );
        }

        await EditAsync(1);
        await InsertServerEventAsync(2);
        await InsertServerEventAsync(3);
        await h.Engine.DownloadAsync(WithoutBlobs, ct);
        var pending = (await h.Engine.GetPendingChangesAsync(ct)).Count;

        await EditAsync(2);
        var result = await h.SyncAsync(WithoutBlobs, ct);
        var server = (await h.ReadServerAsync(ct)).Events;
        var local = (await h.ReadLocalAsync(ct)).Events;
        var left = (await h.Engine.GetPendingChangesAsync(ct)).Count;
        var observed =
            $"降ろした後の未送信={pending} サーバー=[{Memos(server)}] 端末=[{Memos(local)}] 競合={result.Conflicts.Count} 残り={left}";

        observed
            .Should()
            .Be(
                "降ろした後の未送信=1 サーバー=[e1-edited,e2-edited,e3] 端末=[e1-edited,e2-edited,e3] 競合=0 残り=0",
                "実際は " + observed
            );
    }

    private static string Memos(
        IReadOnlyDictionary<string, (DateTime At, int ItemId, string Memo)> events
    ) => string.Join(",", events.Values.OrderBy(row => row.At).Select(row => row.Memo));

    private static IEnumerable<string> Captions(
        IReadOnlyDictionary<string, (int FolderId, string Caption)> labels
    ) =>
        labels
            .OrderBy(label => label.Key, StringComparer.Ordinal)
            .Select(label => label.Value.Caption);

    /// <summary>外部キーに違反した子の行から、保留する親を正しく決める</summary>
    private static async Task ViolatingChildIsNamedAsync(
        SyncEngineFixedHarness h,
        RowNumberShape shape,
        bool synced,
        CancellationToken ct,
        bool hasOrphan = false
    )
    {
        const string reference = "item_code TEXT REFERENCES model_items(code), ";
        var table = synced ? ModelTables.Events : shape.LocalTable;

        if (synced)
        {
            await ReshapeAsync(h, table, shape, reference, ct);
        }

        await InsertServerFoldersAsync(h, ct, (1, null, "f1"));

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
            await h.Server.Events.InsertAsync(
                new ModelEventEntity
                {
                    EventAt = new DateTime(2026, 3, key, 9, 0, 0),
                    ItemId = key,
                    Memo = $"e{key}",
                },
                ct
            );
        }

        // 列の無い表は番号を引くだけなので、この同期の挿入の道は上の行が受け持つ
        await h.SyncAsync(WithoutBlobs, ct);

        if (synced)
        {
            await h.ExecuteUntrackedAsync(
                "UPDATE model_events SET item_code = 'c-' || item_id",
                ct
            );
        }
        else
        {
            await h.ExecuteLocalAsync(
                $"CREATE TABLE \"{table}\" ({AliasColumns(shape)}{reference}item_id INTEGER NOT NULL, note_key TEXT NOT NULL PRIMARY KEY){(shape.WithoutRowid ? " WITHOUT ROWID" : "")}; "
                    + $"INSERT INTO \"{table}\" (note_key, item_id, item_code) VALUES ('n1', 11, 'c-11'), ('n2', 12, 'c-12');",
                ct
            );
        }

        if (hasOrphan)
        {
            // 列の値が品目 11 の子と同じになる、親の無い子
            await h.ExecuteLocalAsync(
                $"PRAGMA foreign_keys = OFF; INSERT INTO \"{table}\" (note_key, item_id, item_code) VALUES ('n0', 11, 'gone'); PRAGMA foreign_keys = ON;",
                ct
            );
        }

        foreach (var column in shape.IsGenerated ? [] : shape.Columns)
        {
            await h.ExecuteUntrackedAsync(
                $"UPDATE \"{table}\" SET \"{column}\" = {SwappedNumber}",
                ct
            );
        }

        var item11 = (await h.Server.Items.GetByIdAsync(11, ct))!;
        item11.Code = "c-11b";
        (await h.Server.Items.UpdateAsync(item11, cancellationToken: ct)).Should().BeTrue();
        var item12 = (await h.Server.Items.GetByIdAsync(12, ct))!;
        item12.Title = "t12-server";
        (await h.Server.Items.UpdateAsync(item12, cancellationToken: ct)).Should().BeTrue();

        var options = synced
            ? new SyncOptions
            {
                IncludeUnboundedBinary = false,
                ExcludedEntityTypes = [typeof(ModelEventEntity)],
            }
            : WithoutBlobs;
        SyncResult? result = null;
        var thrown = await Record.ExceptionAsync(async () =>
            result = await h.SyncAsync(options, ct)
        );
        var local = await h.ReadLocalAsync(ct);
        var observed =
            $"例外={thrown?.GetType().Name}: {thrown?.Message}／打ち切り={string.Join(",", result?.Truncations.Select(t => $"{t.TableName}/{t.PendingKeyText}") ?? [])}"
            + $"／品目 11={local.Items[11].Code}／品目 12={local.Items[12].Title}";

        local
            .Items[11]
            .Code.Should()
            .Be("c-11", "子が参照する親は古い値のまま（" + observed + "）");

        if (!shape.CanNameRows)
        {
            thrown
                .Should()
                .BeOfType<InvalidOperationException>(observed)
                .Which.Message.Should()
                .Contain("foreign key violations it cannot explain")
                .And.Contain(
                    table + (shape.WithoutRowid ? "/?" : "/rowid:1"),
                    "取り違えた行の名前を出さない"
                );
            local.Items[12].Title.Should().Be("t12", "適用は何も残さない（" + observed + "）");

            return;
        }

        thrown.Should().BeNull(observed);
        local.Items[12].Title.Should().Be("t12-server", "ほかの行は降りる（" + observed + "）");
        result!
            .Truncations.Should()
            .ContainSingle(
                t => t.TableName == ModelTables.Items && t.PendingKeyText == "11",
                "保留した親だけが名指しされる（" + observed + "）"
            );
    }
}
