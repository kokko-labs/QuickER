using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>After が、除外した無制限バイナリ列へ手元で入れた値の行</summary>
/// <remarks>
/// 行を書いた後なので保存はその値を書かない。黙って失わせずに断り、書かれる値と、書かない行は断らない。
/// </remarks>
public sealed partial class SaveHookStagesTests
{
    /// <summary>手を入れる行と、手を入れる After</summary>
    public enum BlobRow
    {
        /// <summary>挿入した行を、その行の After で</summary>
        OwnInsert,

        /// <summary>挿入した行を、先に書いた行の After で</summary>
        LaterInsert,

        /// <summary>挿入した行を、後に書いた行の After で</summary>
        EarlierInsert,

        /// <summary>更新した行を、その行の After で</summary>
        OwnUpdate,

        /// <summary>更新した行を、先に書いた行の After で</summary>
        LaterUpdate,

        /// <summary>Before が飛ばした新しい行を、ほかの行の After で</summary>
        SkippedInsert,

        /// <summary>Before が飛ばした更新する行を、ほかの行の After で</summary>
        SkippedUpdate,

        /// <summary>消した行を、その行の After で</summary>
        OwnDelete,

        /// <summary>消した行を、先に書いた行の After で</summary>
        LaterDelete,
    }

    /// <summary>列にすること（挿入する行は値 01 を持って渡し、更新する行・消す行は読み込まずに渡す。保存先の値は 01）</summary>
    public enum BlobMove
    {
        /// <summary>何もしない</summary>
        Nothing,

        /// <summary>別の値を入れる</summary>
        Assigns,

        /// <summary>持っている配列の中身を書き換える（挿入する行だけ）</summary>
        EditsInPlace,

        /// <summary>同じ中身の別の配列を入れる（挿入する行だけ）</summary>
        AssignsSameContent,

        /// <summary>値を手放す</summary>
        Clears,

        /// <summary>コンテキストで書く</summary>
        Writes,

        /// <summary>コンテキストで書き、手元にも入れる</summary>
        WritesAndAssigns,

        /// <summary>コンテキストで別の行に書き、この行には手元で入れる</summary>
        WritesOtherRowAndAssigns,

        /// <summary>After でなく Before で別の値を入れる（挿入する行だけ）</summary>
        AssignsInBefore,
    }

    public static TheoryData<BlobRow> BlobRows => [.. Enum.GetValues<BlobRow>()];

    /// <summary>EF Core 版は、After が入れた値を断らずに失う</summary>
    private static readonly KnownCaseLedger BlobLedger = new(
        EngineIds.GeneratedRuntime,
        [
            .. from row in Enum.GetValues<BlobRow>()
            from move in new[] { BlobMove.Assigns, BlobMove.EditsInPlace }
            where IsRefused(row, move) && MovesOf(row).Contains(move)
            select KnownCaseLedger.Case(
                $"{HookBackend.EfCoreSqlite} {row} {move}",
                "After が除外したバイナリ列へ入れた値を黙って失う（EF Core）",
                GraphSaveRedesignSlices.EfCore,
                "saved ["
            ),
        ]
    );

    [Theory(
        DisplayName = "[Save フック] After が除外したバイナリ列へ手元で入れた値は、書かれないので断る。書かれる値・変わらない値・書かない行は断らない"
    )]
    [MemberData(nameof(BlobRows))]
    public async Task Save_RefusesBlobAssignedInAfter(BlobRow row)
    {
        var problems = new List<string>();

        foreach (
            var backend in new[]
            {
                HookBackend.AdoSqlite,
                HookBackend.InMemory,
                HookBackend.EfCoreSqlite,
            }
        )
        {
            foreach (var move in MovesOf(row))
            {
                // EF Core 版のコンテキストは、バイナリ列を書く口を持たない
                if (
                    backend == HookBackend.EfCoreSqlite
                    && move
                        is BlobMove.Writes
                            or BlobMove.WritesAndAssigns
                            or BlobMove.WritesOtherRowAndAssigns
                )
                {
                    continue;
                }

                var answer = await SaveBlobAsync(backend, row, move);
                BlobLedger.Run(
                    $"{backend} {row} {move}",
                    () =>
                        answer
                            .Should()
                            .Be(ExpectedOf(backend, row, move), $"{backend} {row} {move}"),
                    problems
                );
            }
        }

        KnownCaseLedger.ThrowIfAny(problems);
    }

    private static bool IsInsert(BlobRow row) =>
        row is BlobRow.OwnInsert or BlobRow.LaterInsert or BlobRow.EarlierInsert;

    private static bool IsWritten(BlobRow row) =>
        IsInsert(row) || row is BlobRow.OwnUpdate or BlobRow.LaterUpdate;

    private static BlobMove[] MovesOf(BlobRow row) =>
        IsInsert(row) ? Enum.GetValues<BlobMove>()
        : IsWritten(row)
            ?
            [
                BlobMove.Nothing,
                BlobMove.Assigns,
                BlobMove.Clears,
                BlobMove.Writes,
                BlobMove.WritesAndAssigns,
                BlobMove.WritesOtherRowAndAssigns,
            ]
        : [BlobMove.Assigns];

    private static bool IsRefused(BlobRow row, BlobMove move) =>
        IsWritten(row)
        && move is BlobMove.Assigns or BlobMove.EditsInPlace or BlobMove.WritesOtherRowAndAssigns;

    /// <summary>期待：断るか通るかと、保存先に残る値（手を入れる行は 1・手を入れない行は 2）</summary>
    private static string ExpectedOf(HookBackend backend, BlobRow row, BlobMove move)
    {
        if (IsRefused(row, move))
        {
            return IsInsert(row) ? "refused []" : "refused [1:01]";
        }

        var value = move switch
        {
            BlobMove.Writes or BlobMove.WritesAndAssigns => "09",
            BlobMove.AssignsInBefore => "07",
            // EF Core 版の更新は全列を書くので、読み込まずに渡した列は NULL になる（docs に書いた違い）
            _ => backend == HookBackend.EfCoreSqlite && IsWritten(row) && !IsInsert(row)
                ? ""
                : "01",
        };
        return row is BlobRow.SkippedInsert or BlobRow.OwnDelete or BlobRow.LaterDelete
            ? "saved [2:02]"
            : $"saved [1:{value} 2:02]";
    }

    private static async Task<string> SaveBlobAsync(HookBackend backend, BlobRow row, BlobMove move)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var database = new Database();
        var store = new InMemoryDataStore();
        var state = row switch
        {
            BlobRow.OwnUpdate or BlobRow.LaterUpdate or BlobRow.SkippedUpdate => RowState.Updated,
            BlobRow.OwnDelete or BlobRow.LaterDelete => RowState.Removed,
            _ => RowState.Added,
        };
        var target = Media(1, state == RowState.Added ? [1] : null, state);
        var other = Media(2, [2], RowState.Added);

        if (state != RowState.Added)
        {
            await Repository(null).InsertAsync(Media(1, [1], RowState.Added), cancellationToken);
        }

        var isOwn = row is BlobRow.OwnInsert or BlobRow.OwnUpdate or BlobRow.OwnDelete;
        var hooks = new SaveHookRegistry().Add<SilentMediaEntity>(
            new BlobHook(
                target,
                other,
                isOwn ? target : other,
                move,
                row is BlobRow.SkippedInsert or BlobRow.SkippedUpdate
            )
        );
        SilentMediaEntity[] roots = row
            is BlobRow.OwnInsert
                or BlobRow.EarlierInsert
                or BlobRow.OwnUpdate
            ? [target, other]
            : [other, target];
        string answer;

        try
        {
            await Repository(hooks).SaveAsync(roots, cancellationToken: cancellationToken);
            answer = "saved";
        }
        catch (SaveRefusedException ex)
            when (ex.Message.Contains("SilentMediaEntity.Body")
                && ex.Message.Contains("WriteBinaryColumnAsync")
                && target.RowState == state
                && other.RowState == RowState.Added
            )
        {
            answer = "refused";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            answer = $"{ex.GetType().Name}: {ex.Message} {target.RowState}/{other.RowState}";
        }

        return $"{answer} [{string.Join(' ', await BodiesAsync())}]";

        IRepositoryCore<SilentMediaEntity, int> Repository(ISaveHookRegistry? registry) =>
            backend switch
            {
                HookBackend.AdoSqlite => database.Ado<SilentMediaEntity>(
                    registry ?? new SaveHookRegistry()
                ),
                HookBackend.InMemory => new HandwrittenRepositories.Memory<SilentMediaEntity>(
                    store,
                    registry
                ),
                _ => database.MediaEf<SilentMediaEntity>(registry ?? new SaveHookRegistry()),
            };

        async Task<IReadOnlyList<string>> BodiesAsync()
        {
            if (backend != HookBackend.InMemory)
            {
                return database.Bodies();
            }

            var memory = new HandwrittenRepositories.Memory<SilentMediaEntity>(store);
            var bodies = new List<string>();

            foreach (var id in new[] { 1, 2 })
            {
                using var body = new MemoryStream();

                if (
                    await memory.ReadBinaryAsync(
                        nameof(SilentMediaEntity.Body),
                        id,
                        body,
                        cancellationToken
                    )
                )
                {
                    bodies.Add($"{id}:{Convert.ToHexString(body.ToArray())}");
                }
            }

            return bodies;
        }

        static SilentMediaEntity Media(int id, byte[]? body, RowState rowState) =>
            new()
            {
                MediaId = id,
                Title = $"title {id}",
                Body = body,
                RowState = rowState,
            };
    }

    /// <summary>1 つの行の After（か Before）で、手を入れる行のバイナリ列に手を入れるフック</summary>
    private sealed class BlobHook(
        SilentMediaEntity target,
        SilentMediaEntity other,
        SilentMediaEntity from,
        BlobMove move,
        bool skipsTarget
    ) : ISaveHook<SilentMediaEntity>
    {
        public Task<SaveHookDecision> BeforeSaveAsync(
            SilentMediaEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            if (move == BlobMove.AssignsInBefore)
            {
                target.Body = [7];
            }

            return Task.FromResult(
                skipsTarget && ReferenceEquals(entity, target)
                    ? SaveHookDecision.Skip()
                    : SaveHookDecision.Proceed
            );
        }

        public async Task AfterSaveAsync(
            SilentMediaEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            if (!ReferenceEquals(entity, from))
            {
                return;
            }

            if (
                move
                is BlobMove.Writes
                    or BlobMove.WritesAndAssigns
                    or BlobMove.WritesOtherRowAndAssigns
            )
            {
                using var source = new MemoryStream([9]);
                await context.WriteBinaryColumnAsync(
                    nameof(SilentMediaEntity.Body),
                    move == BlobMove.WritesOtherRowAndAssigns ? other.MediaId : target.MediaId,
                    source,
                    cancellationToken: cancellationToken
                );
            }

            switch (move)
            {
                case BlobMove.Assigns:
                case BlobMove.WritesOtherRowAndAssigns:
                    target.Body = [7];
                    break;
                case BlobMove.EditsInPlace:
                    target.Body![0] = 7;
                    break;
                case BlobMove.AssignsSameContent:
                    target.Body = [1];
                    break;
                case BlobMove.Clears:
                    target.Body = null;
                    break;
                case BlobMove.WritesAndAssigns:
                    target.Body = [9];
                    break;
            }
        }
    }
}
