using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;
using AwesomeAssertions;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>外のトランザクションで書いた行が、いつ保存前の姿へ戻るか</summary>
/// <remarks>
/// 行は、外のトランザクションが巻き戻った後に初めて読まれたときに戻る。走っている保存は、行を自分の間だけそのまま押さえる。押さえたままの
/// 行は二度と戻らないので、保存のどの抜け方でも手放す。DB を使わず、外のトランザクションで書いた記録を行へ直に持たせる。
/// </remarks>
public sealed partial class SaveHookStagesTests
{
    /// <summary>外のトランザクションの終わり方</summary>
    public enum OuterEnding
    {
        /// <summary>終わっていない</summary>
        Open,

        /// <summary>確定した</summary>
        Committed,

        /// <summary>巻き戻した</summary>
        RolledBack,

        /// <summary>時間切れで、別のスレッドが巻き戻した</summary>
        TimedOut,

        /// <summary>記録を作る前に、もう巻き戻っていた</summary>
        EndedBefore,

        /// <summary>従うトランザクション（<see cref="Transaction.DependentClone"/>）で書き、元が巻き戻った</summary>
        DependentRolledBack,

        /// <summary>別のトランザクションだけが巻き戻った</summary>
        OtherRolledBack,
    }

    /// <summary>行を押さえている保存の抜け方</summary>
    public enum HeldExit
    {
        /// <summary>成功する</summary>
        Saved,

        /// <summary>Before が例外を投げる</summary>
        BeforeThrows,

        /// <summary>After が例外を投げる</summary>
        AfterThrows,

        /// <summary>DB が行を断る</summary>
        WriteRefused,

        /// <summary>Before の間に取り消される</summary>
        CancelledInBefore,

        /// <summary>After の間に取り消される</summary>
        CancelledInAfter,

        /// <summary>始める前に取り消されている</summary>
        CancelledAtStart,

        /// <summary>フックに聞く前に、グラフを断る（同じ主キーの 2 つの新しい行）</summary>
        GraphRefused,
    }

    /// <summary>保存の入口</summary>
    public enum HeldBackend
    {
        /// <summary>QuickER 版の SQLite</summary>
        AdoSqlite,

        /// <summary>インメモリ</summary>
        InMemory,

        /// <summary>リモートのクライアント（サーバーは QuickER 版の SQLite）</summary>
        Remote,
    }

    [Theory(
        DisplayName = "[外のトランザクション] 保存した行は、そのトランザクションが巻き戻ったときだけ保存前の姿へ戻る"
    )]
    [InlineData(OuterEnding.Open, false)]
    [InlineData(OuterEnding.Committed, false)]
    [InlineData(OuterEnding.RolledBack, true)]
    [InlineData(OuterEnding.TimedOut, true)]
    [InlineData(OuterEnding.EndedBefore, true)]
    [InlineData(OuterEnding.DependentRolledBack, true)]
    [InlineData(OuterEnding.OtherRolledBack, false)]
    public async Task Row_GoesBackOnlyWhenItsTransactionRollsBack(OuterEnding ending, bool goesBack)
    {
        using var transaction =
            ending == OuterEnding.TimedOut
                ? new CommittableTransaction(TimeSpan.FromMilliseconds(200))
                : new CommittableTransaction();
        using var other = new CommittableTransaction();
        using var dependent = transaction.DependentClone(
            DependentCloneOption.RollbackIfNotComplete
        );
        var timedOut = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        if (ending == OuterEnding.EndedBefore)
        {
            transaction.Rollback();
        }

        // 記録より後に登録するので、記録が終わり方を受け取った後に呼ばれる
        var graph = HeldGraph.SavedIn(
            ending == OuterEnding.DependentRolledBack ? dependent : transaction
        );

        if (ending == OuterEnding.TimedOut)
        {
            transaction.TransactionCompleted += (_, _) => timedOut.TrySetResult();
        }

        switch (ending)
        {
            case OuterEnding.Committed:
                dependent.Complete();
                transaction.Commit();
                break;
            case OuterEnding.RolledBack or OuterEnding.DependentRolledBack:
                transaction.Rollback();
                break;
            case OuterEnding.TimedOut:
                await timedOut.Task.WaitAsync(
                    TimeSpan.FromMinutes(1),
                    TestContext.Current.CancellationToken
                );
                break;
            case OuterEnding.OtherRolledBack:
                _ = HeldGraph.SavedIn(other);
                other.Rollback();
                break;
        }

        graph.Describe().Should().Be(goesBack ? HeldGraph.WentBack : HeldGraph.AsSaved);
    }

    [Fact(
        DisplayName = "[外のトランザクション] 走っている保存は読んでも行を戻さず、どの抜け方でも行を手放す"
    )]
    public async Task RunningSave_HoldsTheRowsAndLetsThemGoOnEveryWayOut()
    {
        var problems = new List<string>();
        var cases = 0;

        foreach (var backend in Enum.GetValues<HeldBackend>())
        foreach (var exit in Enum.GetValues<HeldExit>())
        {
            cases++;
            var (expected, actual) = await RunHeldAsync(backend, exit);

            if (actual != expected)
            {
                problems.Add($"{backend} {exit} ｜ 期待：{expected} ｜ 実際：{actual}");
            }
        }

        output.WriteLine($"{cases} 組");
        problems.Should().BeEmpty();
    }

    /// <summary>前の保存のトランザクションを、次の保存の途中（フックに聞かない保存では後）で巻き戻す</summary>
    private static async Task<(string Expected, string Actual)> RunHeldAsync(
        HeldBackend backend,
        HeldExit exit
    )
    {
        var token = TestContext.Current.CancellationToken;
        using var database = new Database();
        var store = new InMemoryDataStore();

        if (backend == HeldBackend.InMemory)
        {
            await new HandwrittenRepositories.Memory<CartEntity>(store).InsertAsync(
                new CartEntity { CartId = 1, Label = "cart" },
                token
            );

            foreach (var id in new[] { 5, 6, 9 })
            {
                await new HandwrittenRepositories.Memory<ItemEntity>(store).InsertAsync(
                    new ItemEntity { ItemId = id, Label = id == 9 ? "taken" : $"stored{id}" },
                    token
                );
            }
        }
        else
        {
            database.Run(
                "INSERT INTO carts VALUES (1, 'cart'); INSERT INTO items VALUES (5, NULL, 'stored5'), (6, NULL, 'stored6'), (9, NULL, 'taken')"
            );
        }

        using var transaction = new CommittableTransaction();
        var graph = HeldGraph.SavedIn(transaction);
        graph.MarkInserted();
        graph.Root.Items.Add(
            new ItemEntity
            {
                ItemId = 5,
                CartId = 1,
                Label = exit == HeldExit.WriteRefused ? "taken" : "new5",
                RowState = RowState.Updated,
            }
        );

        if (exit == HeldExit.GraphRefused)
        {
            graph.Root.Items.Add(new ItemEntity { ItemId = 7, RowState = RowState.Added });
            graph.Root.Items.Add(new ItemEntity { ItemId = 7, RowState = RowState.Added });
        }

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);

        if (exit == HeldExit.CancelledAtStart)
        {
            await cancellation.CancelAsync();
        }

        var hook = new RollbackHook(transaction, graph, exit, cancellation.CancelAsync);
        var hooks = new SaveHookRegistry().Add<EntityBaseCore>(hook);
        string answer;

        try
        {
            CartEntity[] roots = [graph.Root];
            _ = backend switch
            {
                HeldBackend.AdoSqlite => await database
                    .Ado(hooks, isReachable: true)
                    .SaveAsync(roots, cancellationToken: cancellation.Token),
                HeldBackend.InMemory => await new HandwrittenRepositories.Memory<CartEntity>(
                    store,
                    hooks
                ).SaveAsync(roots, cancellationToken: cancellation.Token),
                _ => await HandwrittenRemote.SaveAsync(
                    database.Ado(hooks, isReachable: true),
                    roots,
                    cancellation.Token
                ),
            };
            answer = "保存";
        }
        catch (Exception ex)
            when (ex is not Xunit.Sdk.XunitException && !token.IsCancellationRequested)
        {
            answer = "失敗";
        }

        var asked = exit is not (HeldExit.CancelledAtStart or HeldExit.GraphRefused);

        if (!hook.HasRolledBack)
        {
            transaction.Rollback();
        }

        var during = asked ? HeldGraph.WhileSaving : "聞かれない";
        var after =
            exit == HeldExit.Saved
                ? HeldGraph.WentBackBesideSavedRow
                : HeldGraph.WentBackWithMarkedRow;
        return (
            $"{(exit == HeldExit.Saved ? "保存" : "失敗")}・途中 {during}・後 {after}",
            $"{answer}・途中 {hook.During ?? "聞かれない"}・後 {graph.Describe(ids: [6, 8])}"
        );
    }

    /// <summary>外のトランザクションで保存した形のグラフ（新しい行 6 を挿入し、行 8 を削除した）</summary>
    private sealed class HeldGraph
    {
        /// <summary>保存の後のまま</summary>
        public const string AsSaved = "6/Unchanged 下 6";

        /// <summary>保存前の姿</summary>
        public const string WentBack = "6/Added 下 6 8";

        /// <summary>次の保存が押さえている間（行 6 は更新の印つき）</summary>
        public const string WhileSaving = "6/Updated 下 6";

        /// <summary>次の保存が失敗し、手放した後</summary>
        public const string WentBackWithMarkedRow = "6/Added 下 6 8";

        /// <summary>次の保存が行 6 を書き終えた後（行 8 はその保存が触らないので戻る）</summary>
        public const string WentBackBesideSavedRow = "6/Unchanged 下 6 8";

        private readonly ItemEntity _inserted = new()
        {
            ItemId = 6,
            CartId = 1,
            Label = "new6",
            RowState = RowState.Added,
        };

        private HeldGraph() =>
            Root = new CartEntity
            {
                CartId = 1,
                Label = "cart",
                Items = [_inserted],
            };

        public CartEntity Root { get; }

        /// <summary>トランザクションの中で保存した形にする</summary>
        public static HeldGraph SavedIn(Transaction transaction)
        {
            var graph = new HeldGraph();
            var deleted = new ItemEntity
            {
                ItemId = 8,
                CartId = 1,
                RowState = RowState.Removed,
            };
            var trail = new SaveTrail(SaveEnlistment.For(transaction));
            trail.Keep(graph._inserted, SaveOperation.Insert, hasStoredRow: false);
            trail.Keep(deleted, SaveOperation.Delete, hasStoredRow: true);
            trail.KeepTaken(
                graph.Root,
                typeof(CartEntity).GetProperty(nameof(CartEntity.Items))!,
                graph.Root.Items,
                [(deleted, 1)]
            );
            graph._inserted.RowState = RowState.Unchanged;
            trail.Attach();
            return graph;
        }

        /// <summary>挿入した行の状態と、根の下の行（読むので、戻すときは戻る）</summary>
        /// <param name="ids">根の下の行のうち書くもの（省略すると全部）</param>
        public string Describe(IReadOnlyCollection<int>? ids = null) =>
            $"6/{_inserted.RowState} 下 "
            + string.Join(
                ' ',
                Root.EnumerateCascadeChildren()
                    .Select(row => ((ItemEntity)row).ItemId)
                    .Where(id => ids is null || ids.Contains(id))
                    .Order()
            );

        /// <summary>挿入した行に更新の印を付ける</summary>
        public void MarkInserted() => _inserted.MarkUpdated();
    }

    /// <summary>前の保存のトランザクションを巻き戻し、行を読んでから、保存を終わらせるフック</summary>
    private sealed class RollbackHook(
        CommittableTransaction transaction,
        HeldGraph graph,
        HeldExit exit,
        Func<Task> cancel
    ) : ISaveHook<EntityBaseCore>
    {
        /// <summary>巻き戻したか</summary>
        public bool HasRolledBack { get; private set; }

        /// <summary>巻き戻した後に、保存の途中で読んだ行</summary>
        public string? During { get; private set; }

        public async Task<SaveHookDecision> BeforeSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            if (!HasRolledBack)
            {
                HasRolledBack = true;
                transaction.Rollback();
                During = graph.Describe(ids: [6, 8]);
            }

            switch (exit)
            {
                case HeldExit.BeforeThrows:
                    throw new InvalidOperationException("before");
                case HeldExit.CancelledInBefore:
                    await cancel();
                    break;
            }

            return SaveHookDecision.Proceed;
        }

        public async Task AfterSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            switch (exit)
            {
                case HeldExit.AfterThrows:
                    throw new InvalidOperationException("after");
                case HeldExit.CancelledInAfter:
                    await cancel();
                    break;
            }
        }
    }
}
