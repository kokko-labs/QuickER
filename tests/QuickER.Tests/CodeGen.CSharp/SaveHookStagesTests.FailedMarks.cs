using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>失敗した保存のフックが印を外した行を、やり直しの保存が書くか</summary>
/// <remarks>
/// 印が外れたまま残ると、やり直しの保存は行を変更なしとみなし、書かないまま成功で返す。だから、失敗した保存は外れた印を戻す。
/// 新しい行は、フックが更新の印へ変えていても新しい行へ戻す（やり直しの保存が更新として書くと、行が無くて断られる）。
/// ほかの行にフックが足した印は戻さない。保存を断る形（まだ聞いていない行の印を外す）は、印を外す網（<see cref="SaveHookUnmarks"/>）が流す。
/// </remarks>
public sealed partial class SaveHookStagesTests
{
    /// <summary>印を外す時</summary>
    public enum UnmarkTime
    {
        /// <summary>その行自身の Before</summary>
        OwnBefore,

        /// <summary>先に聞かれる行の Before</summary>
        EarlierBefore,

        /// <summary>その行自身の After</summary>
        OwnAfter,
    }

    /// <summary>保存が失敗する理由</summary>
    public enum FailureCause
    {
        /// <summary>印を外したフックが、続けて例外を投げる</summary>
        SameHookThrows,

        /// <summary>最初の After が例外を投げる</summary>
        AfterThrows,

        /// <summary>DB が行を断る</summary>
        WriteRefused,

        /// <summary>After の間に取り消される（フックは例外を投げない）</summary>
        CancelledInAfter,
    }

    private const string FailedMarksScope = "failed-save-marks";

    /// <summary>既知の失敗</summary>
    private static readonly KnownFailureSet FailedMarksKnown = new(
        EngineIds.GeneratedRuntime,
        [
            new(
                "EF Core は、失敗した保存でフックが外した印を戻さない",
                KnownKind.Pending,
                GraphSaveRedesignSlices.EfCore,
                null,
                FailedMarksScope,
                KnownMatch.Predicate,
                Predicate: failure =>
                    failure.Signature.StartsWith(
                        nameof(HookBackend.EfCoreSqlite),
                        StringComparison.Ordinal
                    )
            ),
        ]
    );

    [Fact(
        DisplayName = "[Save フック] 失敗した保存でフックが外した印は戻り、やり直しの保存がその行を書く"
    )]
    public async Task Save_PutsBackMarksTakenOffInAFailedSave()
    {
        var failures = new List<EngineFailure>();
        var report = new EngineReport(EngineIds.GeneratedRuntime);
        var cases = 0;

        foreach (
            var backend in new[]
            {
                HookBackend.AdoSqlite,
                HookBackend.InMemory,
                HookBackend.EfCoreSqlite,
            }
        )
        foreach (var time in Enum.GetValues<UnmarkTime>())
        foreach (var cause in Enum.GetValues<FailureCause>())
        foreach (var mark in new[] { RowState.Added, RowState.Updated, RowState.Removed })
        foreach (var isMarkedUpdated in new[] { false, true })
        {
            // After は全部書いた後に走るので、DB の断りより前に印を外せない。書く印を先に外す形は、保存が断る
            if (
                (time == UnmarkTime.OwnAfter && cause == FailureCause.WriteRefused)
                || (time == UnmarkTime.EarlierBefore && mark != RowState.Removed)
                || (isMarkedUpdated && mark != RowState.Added)
            )
            {
                continue;
            }

            cases++;
            var (expected, actual) = await RunFailedMarksAsync(
                backend,
                time,
                cause,
                mark,
                isMarkedUpdated
            );

            if (actual == expected)
            {
                continue;
            }

            var name = $"{backend} {time} {cause} {mark}{(isMarkedUpdated ? "→Updated" : "")}";
            var failure = new EngineFailure(
                FailedMarksScope,
                name,
                $"{name} ｜ 期待：{expected} ｜ 実際：{actual}"
            );
            output.WriteLine(failure.Detail);
            failures.Add(failure);
            report.Add(failure, "同じテストを流す（決定的）");
        }

        output.WriteLine($"{cases} 組");
        var known = FailedMarksKnown.Classify(failures, scope => scope == FailedMarksScope);
        known.AssertClean("失敗した保存で外れた印", report);
        known.Matched.Should().HaveCount(cases / 3, "EF Core は、どの組でも戻さない");
    }

    /// <summary>1 回目をフックつきで失敗させ、フックの手を止めてやり直す</summary>
    private static async Task<(string Expected, string Actual)> RunFailedMarksAsync(
        HookBackend backend,
        UnmarkTime time,
        FailureCause cause,
        RowState mark,
        bool isMarkedUpdated
    )
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var database = new Database();
        var store = new InMemoryDataStore();
        var carts = new HandwrittenRepositories.Memory<CartEntity>(store);
        var items = new HandwrittenRepositories.Memory<ItemEntity>(store);
        const string taken = "taken";
        database.Run(
            "INSERT INTO carts VALUES (1, 'cart'); INSERT INTO items VALUES (5, 1, 'stored5'), (6, 1, 'stored6'), (9, NULL, 'taken')"
        );

        if (mark == RowState.Added)
        {
            database.Run("DELETE FROM items WHERE item_id = 6");
        }

        if (backend == HookBackend.InMemory)
        {
            await carts.InsertAsync(
                new CartEntity { CartId = 1, Label = "cart" },
                cancellationToken
            );

            foreach (var (id, cart) in new (int, int?)[] { (5, 1), (6, 1), (9, null) })
            {
                if (id != 6 || mark != RowState.Added)
                {
                    await items.InsertAsync(
                        new ItemEntity
                        {
                            ItemId = id,
                            CartId = cart,
                            Label = id == 9 ? taken : $"stored{id}",
                        },
                        cancellationToken
                    );
                }
            }
        }

        var target = new ItemEntity
        {
            ItemId = 6,
            CartId = 1,
            Label = "new6",
            RowState = mark,
        };
        var last = new ItemEntity
        {
            ItemId = 7,
            CartId = 1,
            Label = cause == FailureCause.WriteRefused ? taken : "new7",
            RowState = RowState.Added,
        };
        var root = new CartEntity
        {
            CartId = 1,
            Label = "cart",
            Items =
            [
                new ItemEntity
                {
                    ItemId = 5,
                    CartId = 1,
                    Label = "new5",
                    RowState = RowState.Updated,
                },
                target,
                last,
            ],
        };
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var hook = new UnmarkHook(target, time, cause, isMarkedUpdated, cancellation.CancelAsync);
        var hooks = new SaveHookRegistry().Add<EntityBaseCore>(hook);
        IRepositoryCore<CartEntity, int> repository = backend switch
        {
            HookBackend.AdoSqlite => database.Ado(hooks, isReachable: true),
            HookBackend.EfCoreSqlite => database.Ef(hooks, isReachable: true),
            HookBackend.InMemory => new HandwrittenRepositories.Memory<CartEntity>(store, hooks),
            _ => throw new InvalidOperationException($"流さない実装先 {backend}"),
        };
        var before = await StoredAsync();
        var first = await AnswerAsync(cancellation.Token);
        var isUntouched = await StoredAsync() == before;
        var marks = string.Join(' ', root.Items.Select(row => $"{row.ItemId}/{row.RowState}"));
        hook.IsDone = true;
        last.Label = "new7";
        var second = await AnswerAsync(cancellationToken);
        var written = mark == RowState.Removed ? "" : " 6=new6@1";
        return (
            $"失敗・行はそのまま・5/Updated 6/{mark} 7/Added → 3 [5=new5@1{written} 7=new7@1 9=taken@-]",
            $"{first}・{(isUntouched ? "行はそのまま" : "行が残る")}・{marks} → {second} [{await StoredAsync()}]"
        );

        async Task<string> AnswerAsync(CancellationToken token)
        {
            try
            {
                return $"{(await repository.SaveAsync(root, cancellationToken: token)).Count}";
            }
            catch (Exception ex)
                when (ex is not Xunit.Sdk.XunitException
                    && !cancellationToken.IsCancellationRequested
                )
            {
                return "失敗";
            }
        }

        async Task<string> StoredAsync() =>
            backend == HookBackend.InMemory
                ? string.Join(
                    ' ',
                    (await items.GetAllAsync(cancellationToken))
                        .OrderBy(row => row.ItemId)
                        .Select(row => $"{row.ItemId}={row.Label}@{Text(row.CartId)}")
                )
                : string.Join(' ', database.Rows().Where(row => row != "1=cart"));
    }

    /// <summary>1 つの行の印を外してから、保存を失敗させるフック</summary>
    private sealed class UnmarkHook(
        ItemEntity target,
        UnmarkTime time,
        FailureCause cause,
        bool isMarkedUpdated,
        Func<Task> cancel
    ) : ISaveHook<EntityBaseCore>
    {
        /// <summary>もう手を入れないか</summary>
        public bool IsDone { get; set; }

        public Task<SaveHookDecision> BeforeSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            var isTime = time switch
            {
                UnmarkTime.OwnBefore => ReferenceEquals(entity, target),
                UnmarkTime.EarlierBefore => entity is ItemEntity { ItemId: 5 },
                _ => false,
            };

            if (!IsDone && isTime)
            {
                Unmark();
            }

            return Task.FromResult(SaveHookDecision.Proceed);
        }

        public async Task AfterSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            if (IsDone)
            {
                return;
            }

            if (time == UnmarkTime.OwnAfter)
            {
                if (!ReferenceEquals(entity, target))
                {
                    return;
                }

                Unmark();
            }

            switch (cause)
            {
                case FailureCause.AfterThrows:
                    throw new InvalidOperationException("after");
                case FailureCause.CancelledInAfter:
                    await cancel();
                    break;
            }
        }

        private void Unmark()
        {
            target.MarkUnchanged();

            if (isMarkedUpdated)
            {
                target.MarkUpdated();
            }

            if (cause == FailureCause.SameHookThrows)
            {
                throw new InvalidOperationException("same hook");
            }
        }
    }
}
