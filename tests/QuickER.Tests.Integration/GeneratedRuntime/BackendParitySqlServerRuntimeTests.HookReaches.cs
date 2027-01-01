using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedConcurrencyFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>After フックが、同じ保存のほかの行を読み書きする保存（SQL Server の系統）</summary>
/// <remarks>
/// <para>
/// After は全部の行を書いた後に走るので、断られずに結果だけが決まる形を、版のある表で値と一緒に固定する。
/// 形は SQLite の <c>SaveHookStagesTests.Save_AfterReachesAnotherRow</c> と同じで、ここでは手元の版と、続けた保存も見る。
/// </para>
/// <para>
/// フックが自分の SQL で書いた行は、保存が返した版のまま残り、次の保存が競合を知らせる。フックが触れていない行の次の保存は通る。
/// </para>
/// </remarks>
public sealed partial class BackendParitySqlServerRuntimeTests
{
    /// <summary>先に書く行 2 の After が、後に書く行 1 にすること</summary>
    private enum HookReach
    {
        /// <summary>挿入する行を SQL で消す</summary>
        DeletesInsert,

        /// <summary>更新する行を SQL で消す</summary>
        DeletesUpdate,

        /// <summary>無ければ挿入する指定で更新する行を SQL で消す</summary>
        DeletesUpsert,

        /// <summary>挿入する行を含む表の行を SQL で数えて残す</summary>
        CountsRows,

        /// <summary>更新する行の値を SQL で写して残す</summary>
        CopiesUpdate,

        /// <summary>消す行を SQL で写して残す</summary>
        ArchivesDelete,

        /// <summary>挿入する行の除外した無制限バイナリ列に、手元で値を入れる</summary>
        AssignsBlobOfInsert,

        /// <summary>更新する行の除外した無制限バイナリ列に、手元で値を入れる</summary>
        AssignsBlobOfUpdate,

        /// <summary>更新する行の値を SQL で変える</summary>
        OverwritesUpdate,

        /// <summary>挿入する行の値を SQL で変える</summary>
        OverwritesInsert,
    }

    /// <summary>ケースの名前の前置き</summary>
    private const string HookReachPrefix = "hook-reach-sqlserver-";

    private static IReadOnlyList<string> HookReachCaseNames { get; } =
    [.. Enum.GetValues<HookReach>().Select(reach => $"{HookReachPrefix}{reach}")];

    private static HookReach? FindHookReach(string name) =>
        name.StartsWith(HookReachPrefix, StringComparison.Ordinal)
            ? Enum.Parse<HookReach>(name[HookReachPrefix.Length..])
            : null;

    /// <summary>基準の行（保存の結果・残る行・手元の版が保存先と同じか・続けた保存の結果）</summary>
    private static string[] HookReachExpectedLines(HookReach reach) =>
        reach switch
        {
            HookReach.DeletesInsert or HookReach.DeletesUpdate or HookReach.DeletesUpsert =>
            [
                "rows=2 [gadget 2=earlier/-]",
                "next throws SaveConflictException reason=NotFound",
            ],
            HookReach.CountsRows =>
            [
                "rows=2 [gadget 1=first/- gadget 2=earlier/- count 2] stored-version=True",
                "next rows=1",
            ],
            HookReach.CopiesUpdate =>
            [
                "rows=2 [gadget 1=changed/01 gadget 2=earlier/- copy changed] stored-version=True",
                "next rows=1",
            ],
            HookReach.ArchivesDelete => ["rows=2 [gadget 2=earlier/-]"],
            HookReach.AssignsBlobOfInsert => ["throws SaveRefusedException []"],
            HookReach.AssignsBlobOfUpdate => ["throws SaveRefusedException [gadget 1=first/01]"],
            HookReach.OverwritesUpdate =>
            [
                "rows=2 [gadget 1=hook/01 gadget 2=earlier/-] stored-version=False",
                $"next {ConflictLine}",
            ],
            HookReach.OverwritesInsert =>
            [
                "rows=2 [gadget 1=hook/- gadget 2=earlier/-] stored-version=False",
                $"next {ConflictLine}",
            ],
            _ => throw new InvalidOperationException($"知らない形 {reach}"),
        };

    /// <summary>行 2 と行 1 をフックの下で保存し、残った行と手元の版を読んでから、フックを止めて行 1 をもう 1 度保存する</summary>
    private async Task<IReadOnlyList<string>> HookReachAsync(
        bool efCore,
        HookReach reach,
        RemoteServer? remote = null
    )
    {
        if (remote is not null)
        {
            await _fixture.ResetSchemaAsync(Ct);
            await _fixture.ApplyDdlAsync(ConcurrencyFixtureDefinition.Build(), Ct);
        }

        var hook = new ReachOnAfter(reach);
        await using var host = remote is { } server
            ? await CompanionHost.RemoteAsync(server, _fixture.ConnectionString, [hook])
            : new CompanionHost(Build(efCore, withHooks: false, hooks: [hook]), null);
        var gadgets = host.Client.GetRequiredService<IGadgetRemoteRepository>();
        var row = NewGadget(1, "first");

        if (
            reach
            is HookReach.DeletesInsert
                or HookReach.CountsRows
                or HookReach.AssignsBlobOfInsert
                or HookReach.OverwritesInsert
        )
        {
            row.MarkAdded();
        }
        else
        {
            await _fixture.ExecuteAsync(
                "INSERT INTO gadgets (gadget_id, name, attachment) VALUES (1, N'first', 0x01)",
                Ct
            );
            row = (await gadgets.GetByIdAsync(GadgetIdValue.Create(1), Ct))!;

            if (reach == HookReach.ArchivesDelete)
            {
                row.MarkRemoved();
            }
            else
            {
                row.Name = NameValue.Create("changed");
                row.MarkUpdated();
            }
        }

        var earlier = NewGadget(2, "earlier");
        earlier.MarkAdded();
        hook.IsArmed = true;
        var outcome = await OutcomeAsync(() =>
            gadgets.SaveAsync(
                [earlier, row],
                new SaveOptions { InsertWhenUpdateMissing = reach == HookReach.DeletesUpsert },
                cancellationToken: Ct
            )
        );
        hook.IsArmed = false;
        var saved = $"{outcome} [{string.Join(' ', await ReachedRowsAsync())}]";

        if (!outcome.StartsWith("rows=", StringComparison.Ordinal) || row.IsRemoved)
        {
            return [saved];
        }

        var stored = await gadgets.GetByIdAsync(GadgetIdValue.Create(1), Ct);

        if (stored is not null)
        {
            saved +=
                $" stored-version={stored.RowVer.Value.SequenceEqual(row.RowVer?.Value ?? [])}";
        }

        row.Name = NameValue.Create("again");
        row.MarkUpdated();
        return
        [
            saved,
            $"next {await OutcomeAsync(() => gadgets.SaveAsync(row, cancellationToken: Ct))}",
        ];
    }

    /// <summary>保存先の行（gadgets の名前とバイナリの 16 進・写し・数）</summary>
    private async Task<IReadOnlyList<string>> ReachedRowsAsync()
    {
        await using var connection = new SqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new SqlCommand(
            "SELECT text FROM ("
                + "SELECT 1 AS kind, gadget_id AS id, CONCAT(N'gadget ', gadget_id, N'=', name, N'/', "
                + "COALESCE(CONVERT(nvarchar(max), attachment, 2), N'-')) AS text FROM gadgets "
                + "UNION ALL SELECT 2, kit_id, CONCAT(N'copy ', name) FROM kits "
                + "UNION ALL SELECT 3, marker_id, CONCAT(N'count ', marker_id) FROM markers"
                + ") AS rows_of_all ORDER BY kind, id",
            connection
        );
        await using var reader = await command.ExecuteReaderAsync(Ct);
        List<string> rows = [];

        while (await reader.ReadAsync(Ct))
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }

    /// <summary>行 2 の After で、行 1 を読み書きするフック</summary>
    /// <param name="reach">行 1 にすること</param>
    private sealed class ReachOnAfter(HookReach reach) : ISaveHook<GadgetEntity>
    {
        /// <summary>行 1（リモートのサーバーでは組み立て直した実体なので、Before で控える）</summary>
        private GadgetEntity? _row;

        /// <summary>働くか（2 度目の保存では止める）</summary>
        public bool IsArmed { get; set; }

        public Task<SaveHookDecision> BeforeSaveAsync(
            GadgetEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            if (entity.GadgetId.Value == 1)
            {
                _row = entity;
            }

            return Task.FromResult(SaveHookDecision.Proceed);
        }

        public async Task AfterSaveAsync(
            GadgetEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            if (!IsArmed || entity.GadgetId.Value != 2)
            {
                return;
            }

            if (reach is HookReach.AssignsBlobOfInsert or HookReach.AssignsBlobOfUpdate)
            {
                _row!.Attachment = AttachmentValue.Create([0x02]);
                return;
            }

            await context.ExecuteSqlAsync(
                reach switch
                {
                    HookReach.OverwritesUpdate or HookReach.OverwritesInsert =>
                        "UPDATE gadgets SET name = N'hook' WHERE gadget_id = 1",
                    HookReach.CountsRows =>
                        "INSERT INTO markers (marker_id) SELECT COUNT(*) FROM gadgets",
                    HookReach.CopiesUpdate or HookReach.ArchivesDelete =>
                        "INSERT INTO kits (kit_id, code, name) SELECT 100, N'copy', name FROM gadgets WHERE gadget_id = 1",
                    _ => "DELETE FROM gadgets WHERE gadget_id = 1",
                },
                null,
                cancellationToken
            );
        }
    }
}
