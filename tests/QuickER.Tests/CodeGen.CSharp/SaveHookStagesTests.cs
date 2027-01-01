using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using QuickER.Runtime.Sqlite;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>Save フックと保存のトランザクションの前後を、保存の終わり方ごとに検証するテストクラス</summary>
/// <remarks>
/// Before は、接続を開く前に全部走る。だから、フックの中の別の接続の書き込みと待ち合わず、接続に失敗する保存でも走り終えている。
/// 失敗した保存は、どこで失敗しても、保存が埋めた外部キーを未設定に戻し、何も書かない。SQL Server の外のトランザクションに加わる
/// 保存は、保存の途中で行が書かれる網（<c>UserTriggerSqlServerGrid</c>）がフックの有無と合わせて流す。
/// </remarks>
public sealed partial class SaveHookStagesTests(ITestOutputHelper output)
{
    /// <summary>保存の終わり方</summary>
    public enum Ending
    {
        /// <summary>子の Before が別の接続で行を書き、保存は通る</summary>
        WritesElsewhere,

        /// <summary>子の Before が例外を投げる</summary>
        BeforeThrows,

        /// <summary>子の Before の間に、保存が取り消される</summary>
        Cancelled,

        /// <summary>接続を開けない</summary>
        Unreachable,

        /// <summary>子の行を DB が断る</summary>
        WriteRefused,

        /// <summary>子の After が例外を投げる</summary>
        AfterThrows,

        /// <summary>子の After の間に、保存が取り消される（フックは例外を投げない）</summary>
        CancelledInAfter,
    }

    /// <summary>行：終わり方・実装先・期待（答え・Before と After の回数・子の外部キー・残る行）</summary>
    public static TheoryData<Ending, string, string> Rows { get; } =
        new()
        {
            {
                Ending.WritesElsewhere,
                nameof(HookBackend.AdoSqlite),
                "saved・Before 2・After 2・外部キー 1 [1=new 5=written@1 9=elsewhere@-]"
            },
            {
                Ending.WritesElsewhere,
                nameof(HookBackend.EfCoreSqlite),
                "saved・Before 2・After 2・外部キー 1 [1=new 5=written@1 9=elsewhere@-]"
            },
            {
                Ending.WritesElsewhere,
                nameof(HookBackend.InMemory),
                "saved・Before 2・After 2・外部キー 1 [1=new 5=written@1 9=elsewhere@-]"
            },
            {
                Ending.BeforeThrows,
                nameof(HookBackend.AdoSqlite),
                "failed・Before 2・After 0・外部キー - []"
            },
            {
                Ending.BeforeThrows,
                nameof(HookBackend.EfCoreSqlite),
                "failed・Before 2・After 0・外部キー - []"
            },
            {
                Ending.BeforeThrows,
                nameof(HookBackend.InMemory),
                "failed・Before 2・After 0・外部キー - []"
            },
            {
                Ending.Cancelled,
                nameof(HookBackend.AdoSqlite),
                "cancelled・Before 2・After 0・外部キー - []"
            },
            {
                Ending.Cancelled,
                nameof(HookBackend.EfCoreSqlite),
                "cancelled・Before 2・After 0・外部キー - []"
            },
            {
                Ending.Unreachable,
                nameof(HookBackend.AdoSqlite),
                "failed・Before 2・After 0・外部キー - []"
            },
            {
                Ending.Unreachable,
                nameof(HookBackend.EfCoreSqlite),
                "failed・Before 2・After 0・外部キー - []"
            },
            {
                Ending.WriteRefused,
                nameof(HookBackend.AdoSqlite),
                "failed・Before 2・After 0・外部キー - [5=taken@-]"
            },
            {
                Ending.WriteRefused,
                nameof(HookBackend.EfCoreSqlite),
                "failed・Before 2・After 0・外部キー - [5=taken@-]"
            },
            {
                Ending.WriteRefused,
                nameof(HookBackend.InMemory),
                "failed・Before 2・After 0・外部キー - [5=taken@-]"
            },
            {
                Ending.AfterThrows,
                nameof(HookBackend.AdoSqlite),
                "failed・Before 2・After 2・外部キー - []"
            },
            {
                Ending.AfterThrows,
                nameof(HookBackend.EfCoreSqlite),
                "failed・Before 2・After 2・外部キー - []"
            },
            {
                Ending.AfterThrows,
                nameof(HookBackend.InMemory),
                "failed・Before 2・After 2・外部キー - []"
            },
            {
                Ending.CancelledInAfter,
                nameof(HookBackend.AdoSqlite),
                "cancelled・Before 2・After 2・外部キー - []"
            },
            {
                Ending.CancelledInAfter,
                nameof(HookBackend.EfCoreSqlite),
                "cancelled・Before 2・After 2・外部キー - []"
            },
            {
                Ending.CancelledInAfter,
                nameof(HookBackend.InMemory),
                "cancelled・Before 2・After 2・外部キー - []"
            },
        };

    [Theory(
        DisplayName = "[Save フック] Before は接続を開く前に全部走り、失敗した保存は埋めた外部キーを戻して何も書かない"
    )]
    [MemberData(nameof(Rows))]
    public async Task Save_AsksBeforeOpeningTheConnection(
        Ending ending,
        string backendName,
        string expected
    )
    {
        var backend = Enum.Parse<HookBackend>(backendName);
        using var database = new Database();
        var store = new InMemoryDataStore();
        var items = new HandwrittenRepositories.Memory<ItemEntity>(store);

        if (ending == Ending.WriteRefused)
        {
            await WriteAsync(5, "taken");
        }

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken
        );
        var hook = new StageHook(
            ending,
            () => WriteAsync(9, "elsewhere"),
            cancellation.CancelAsync
        );
        var hooks = new SaveHookRegistry().Add<EntityBaseCore>(hook);
        var child = new ItemEntity
        {
            ItemId = 5,
            Label = "written",
            RowState = RowState.Added,
        };
        var root = new CartEntity
        {
            CartId = 1,
            Label = "new",
            Items = [child],
            RowState = RowState.Added,
        };
        var isReachable = ending != Ending.Unreachable;
        IRepositoryCore<CartEntity, int> repository = backend switch
        {
            HookBackend.AdoSqlite => database.Ado(hooks, isReachable),
            HookBackend.EfCoreSqlite => database.Ef(hooks, isReachable),
            HookBackend.InMemory => new HandwrittenRepositories.Memory<CartEntity>(store, hooks),
            _ => throw new InvalidOperationException($"流さない実装先 {backend}"),
        };
        string answer;

        try
        {
            await repository.SaveAsync(root, cancellationToken: cancellation.Token);
            answer = "saved";
        }
        catch (Exception ex)
        {
            answer = ex is OperationCanceledException ? "cancelled" : "failed";
            output.WriteLine($"{ex.GetType().Name}: {ex.Message}");
        }

        var rows = backend == HookBackend.InMemory ? await StoredAsync() : database.Rows();
        $"{answer}・Before {hook.Before}・After {hook.After}・外部キー {Text(child.CartId)} [{string.Join(' ', rows)}]"
            .Should()
            .Be(expected);

        async Task WriteAsync(int id, string label)
        {
            if (backend == HookBackend.InMemory)
            {
                await items.InsertAsync(
                    new ItemEntity { ItemId = id, Label = label },
                    TestContext.Current.CancellationToken
                );
            }
            else
            {
                await database.WriteAsync(id, label, TestContext.Current.CancellationToken);
            }
        }

        async Task<IReadOnlyList<string>> StoredAsync() =>
            [
                .. (
                    await new HandwrittenRepositories.Memory<CartEntity>(store).GetAllAsync(
                        TestContext.Current.CancellationToken
                    )
                ).Select(row => $"{row.CartId}={row.Label}"),
                .. (await items.GetAllAsync(TestContext.Current.CancellationToken))
                    .OrderBy(row => row.ItemId)
                    .Select(row => $"{row.ItemId}={row.Label}@{Text(row.CartId)}"),
            ];
    }

    /// <summary>After が空けようとする場所（After は全部の行を書いた後に走るので、DB が先に断る）</summary>
    public enum Room
    {
        /// <summary>後に挿入する行の主キー</summary>
        Key,

        /// <summary>後に挿入する行の一意な値</summary>
        UniqueValue,

        /// <summary>後に消す行を指している、グラフに無い行</summary>
        ReferringRow,

        /// <summary>後に挿入する行が指す、グラフに無い親</summary>
        MissingParent,

        /// <summary>後に更新する、保存先に無い行</summary>
        MissingTarget,

        /// <summary>後に消す行を指す記録の行（外部キーは連鎖で、記録も一緒に消える）</summary>
        NoteOfDeletedRow,

        /// <summary>後に挿入する行の、取られている一意な値（SQL でなく、手元の行の値を変える）</summary>
        EditedValue,
    }

    /// <summary>行：空ける場所・実装先・期待（答え・残る行）。インメモリは、フックの SQL を受けない</summary>
    public static TheoryData<Room, string, string> RoomRows { get; } =
        new()
        {
            { Room.Key, nameof(HookBackend.AdoSqlite), "failed [5=taken@-]" },
            { Room.UniqueValue, nameof(HookBackend.AdoSqlite), "failed [7=written@-]" },
            { Room.ReferringRow, nameof(HookBackend.AdoSqlite), "failed [2=old 8=refers@2]" },
            { Room.MissingParent, nameof(HookBackend.AdoSqlite), "failed []" },
            { Room.MissingTarget, nameof(HookBackend.AdoSqlite), "failed []" },
            { Room.NoteOfDeletedRow, nameof(HookBackend.AdoSqlite), "failed [2=old]" },
            { Room.EditedValue, nameof(HookBackend.AdoSqlite), "failed [7=later@-]" },
            { Room.Key, nameof(HookBackend.EfCoreSqlite), "failed [5=taken@-]" },
            { Room.UniqueValue, nameof(HookBackend.EfCoreSqlite), "failed [7=written@-]" },
            { Room.ReferringRow, nameof(HookBackend.EfCoreSqlite), "failed [2=old 8=refers@2]" },
            { Room.MissingParent, nameof(HookBackend.EfCoreSqlite), "failed []" },
            { Room.MissingTarget, nameof(HookBackend.EfCoreSqlite), "failed []" },
            { Room.NoteOfDeletedRow, nameof(HookBackend.EfCoreSqlite), "failed [2=old]" },
            { Room.EditedValue, nameof(HookBackend.EfCoreSqlite), "failed [7=later@-]" },
        };

    [Theory(
        DisplayName = "[Save フック] After は全部の行を書いた後に走るので、After で場所を空ける保存はどの実装先も断る"
    )]
    [MemberData(nameof(RoomRows))]
    public async Task Save_AfterSqlMakesRoomForALaterRow(
        Room room,
        string backendName,
        string expected
    )
    {
        using var database = new Database();
        database.Run(
            room switch
            {
                Room.Key => "INSERT INTO items VALUES (5, NULL, 'taken')",
                Room.UniqueValue => "INSERT INTO items VALUES (7, NULL, 'written')",
                Room.ReferringRow =>
                    "INSERT INTO carts VALUES (2, 'old'); INSERT INTO items VALUES (8, 2, 'refers')",
                Room.NoteOfDeletedRow => "INSERT INTO carts VALUES (2, 'old')",
                Room.EditedValue => "INSERT INTO items VALUES (7, NULL, 'later')",
                _ => "",
            }
        );
        var later = new ItemEntity
        {
            ItemId = 6,
            CartId = room == Room.MissingParent ? 9 : null,
            Label = "later",
            RowState = room == Room.MissingTarget ? RowState.Updated : RowState.Added,
        };
        var hooks = new SaveHookRegistry().Add<EntityBaseCore>(
            new RoomHook(
                room switch
                {
                    Room.Key => "DELETE FROM items WHERE item_id = 5",
                    Room.UniqueValue => "DELETE FROM items WHERE label = 'written'",
                    Room.ReferringRow => "DELETE FROM items WHERE item_id = 8",
                    Room.MissingParent => "INSERT INTO carts VALUES (9, 'added')",
                    Room.MissingTarget => "INSERT INTO items VALUES (6, NULL, 'stored')",
                    Room.NoteOfDeletedRow => "INSERT INTO notes VALUES (2)",
                    _ => null,
                },
                () => later.Label = "edited"
            )
        );
        var isAdo = backendName == nameof(HookBackend.AdoSqlite);
        var item = new ItemEntity
        {
            ItemId = 5,
            Label = "written",
            RowState = RowState.Added,
        };
        var cart = new CartEntity
        {
            CartId = 1,
            Label = "new",
            RowState = RowState.Added,
        };
        string answer;

        try
        {
            if (room is Room.MissingParent or Room.MissingTarget or Room.EditedValue)
            {
                await SaveAsync(
                    isAdo ? database.Ado<ItemEntity>(hooks) : database.Ef<ItemEntity>(hooks),
                    item,
                    later
                );
            }
            else if (room is Room.ReferringRow or Room.NoteOfDeletedRow)
            {
                var deleted = new CartEntity
                {
                    CartId = 2,
                    Label = "old",
                    RowState = RowState.Removed,
                };
                await SaveAsync(
                    isAdo ? database.Ado<CartEntity>(hooks) : database.Ef<CartEntity>(hooks),
                    cart,
                    deleted
                );
            }
            else
            {
                cart.Items = [item];
                await SaveAsync(
                    isAdo ? database.Ado<CartEntity>(hooks) : database.Ef<CartEntity>(hooks),
                    cart
                );
            }

            answer = "saved";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            answer = "failed";
            output.WriteLine($"{ex.GetType().Name}: {ex.Message}");
        }

        $"{answer} [{string.Join(' ', database.Rows())}]".Should().Be(expected);

        static Task SaveAsync<TEntity>(
            IRepositoryCore<TEntity, int> repository,
            params TEntity[] roots
        )
            where TEntity : EntityBaseCore, new() =>
            repository.SaveAsync(roots, cancellationToken: TestContext.Current.CancellationToken);
    }

    /// <summary>After で場所を空ける代わりに、保存に渡すか Before で済ませる形</summary>
    public enum Handover
    {
        /// <summary>同じ主キーの古い行を、削除の印を付けて一緒に渡す</summary>
        OldRowOfKey,

        /// <summary>同じ一意な値を持つ古い行を、削除の印を付けて一緒に渡す</summary>
        OldRowOfUniqueValue,

        /// <summary>消す行を指す行を、削除の印を付けて一緒に渡す</summary>
        ReferringRow,

        /// <summary>書く行が指す新しい親を一緒に渡す</summary>
        NewParent,

        /// <summary>Before が、受け取った行のコレクションへ新しい子を足す</summary>
        ChildAddedInBefore,

        /// <summary>保存先に無い行の更新を、挿入へ切り替える指定で渡す</summary>
        MissingTarget,

        /// <summary>消す行のキーの値だけを、外部キーの無い表へ After で記録する</summary>
        RecordedKey,

        /// <summary>ほかの行の値を Before で変える</summary>
        ValueEditedInBefore,
    }

    /// <summary>行：渡し方・期待（保存の後に残る行）。どの実装先も通す（SQL を流す形だけは、インメモリを除く）</summary>
    public static TheoryData<Handover, string> HandoverRows { get; } =
        new()
        {
            { Handover.OldRowOfKey, "5=written@-" },
            { Handover.OldRowOfUniqueValue, "5=written@-" },
            { Handover.ReferringRow, "1=new" },
            { Handover.NewParent, "9=added 6=later@9" },
            { Handover.ChildAddedInBefore, "1=new 6=later@1" },
            { Handover.MissingTarget, "6=later@-" },
            { Handover.RecordedKey, "1=new log@2" },
            { Handover.ValueEditedInBefore, "5=written@- 6=edited@- 7=later@-" },
        };

    /// <summary>避け方が通らない組（EF Core 版は、Before が足した子を親のキーで保存しない）</summary>
    private static readonly KnownCaseLedger HandoverLedger = new(
        EngineIds.GeneratedRuntime,
        [
            KnownCaseLedger.Case(
                $"{HookBackend.EfCoreSqlite} {Handover.ChildAddedInBefore}",
                "GS3-3（EF Core の足した子）",
                GraphSaveRedesignSlices.EfCore,
                "1=new"
            ),
        ]
    );

    [Theory(
        DisplayName = "[Save フック] After で場所を空ける代わりに、保存に渡すか Before で済ませる形は、どの実装先も通す"
    )]
    [MemberData(nameof(HandoverRows))]
    public async Task Save_AcceptsRowsHandedOverInsteadOfRoomMadeInAfter(
        Handover handover,
        string expected
    )
    {
        var cancellationToken = TestContext.Current.CancellationToken;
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
            if (backend == HookBackend.InMemory && handover == Handover.RecordedKey)
            {
                continue;
            }

            using var database = new Database();
            var store = new InMemoryDataStore();
            var later = Item(6, "later");
            var hooks = new SaveHookRegistry().Add<EntityBaseCore>(
                new HandoverHook(handover, later)
            );

            foreach (var cart in StoredCarts())
            {
                await Repository<CartEntity>(null).InsertAsync(cart, cancellationToken);
            }

            foreach (var item in StoredItems())
            {
                await Repository<ItemEntity>(null).InsertAsync(item, cancellationToken);
            }

            string answer;

            try
            {
                if (ItemRoots() is { } items)
                {
                    await Repository<ItemEntity>(hooks)
                        .SaveAsync(
                            items,
                            new SaveOptions
                            {
                                InsertWhenUpdateMissing = handover == Handover.MissingTarget,
                            },
                            cancellationToken
                        );
                }
                else
                {
                    await Repository<CartEntity>(hooks)
                        .SaveAsync(CartRoots(), cancellationToken: cancellationToken);
                }

                answer = string.Join(' ', await StoredAsync());
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                answer = $"{ex.GetType().Name}: {ex.Message}";
            }

            HandoverLedger.Run(
                $"{backend} {handover}",
                () => answer.Should().Be(expected, $"{backend}"),
                problems
            );

            CartEntity[] StoredCarts() =>
                handover is Handover.ReferringRow or Handover.RecordedKey ? [Cart(2, "old")] : [];

            ItemEntity[] StoredItems() =>
                handover switch
                {
                    Handover.OldRowOfKey => [Item(5, "taken")],
                    Handover.OldRowOfUniqueValue => [Item(7, "written")],
                    Handover.ReferringRow => [Item(8, "refers", cartId: 2)],
                    Handover.ValueEditedInBefore => [Item(7, "later")],
                    _ => [],
                };

            // 明細を直に渡す形（注文を渡す形は null）
            ItemEntity[]? ItemRoots() =>
                handover switch
                {
                    Handover.OldRowOfKey =>
                    [
                        Item(5, "written", RowState.Added),
                        Item(5, "taken", RowState.Removed),
                    ],
                    Handover.OldRowOfUniqueValue =>
                    [
                        Item(5, "written", RowState.Added),
                        Item(7, "written", RowState.Removed),
                    ],
                    Handover.MissingTarget => [Item(6, "later", RowState.Updated)],
                    Handover.ValueEditedInBefore => [Item(5, "written", RowState.Added), Added()],
                    _ => null,
                };

            CartEntity[] CartRoots() =>
                handover switch
                {
                    Handover.ReferringRow =>
                    [
                        Cart(1, "new", RowState.Added),
                        Cart(2, "old", RowState.Removed, Item(8, "refers", RowState.Removed, 2)),
                    ],
                    Handover.NewParent => [Cart(9, "added", RowState.Added, Added())],
                    Handover.RecordedKey =>
                    [
                        Cart(1, "new", RowState.Added),
                        Cart(2, "old", RowState.Removed),
                    ],
                    _ => [Cart(1, "new", RowState.Added)],
                };

            ItemEntity Added()
            {
                later.MarkAdded();
                return later;
            }

            IRepositoryCore<TEntity, int> Repository<TEntity>(ISaveHookRegistry? registry)
                where TEntity : EntityBaseCore, new() =>
                backend switch
                {
                    HookBackend.AdoSqlite => database.Ado<TEntity>(
                        registry ?? new SaveHookRegistry()
                    ),
                    HookBackend.EfCoreSqlite => database.Ef<TEntity>(
                        registry ?? new SaveHookRegistry()
                    ),
                    _ => new HandwrittenRepositories.Memory<TEntity>(
                        store,
                        registry ?? new SaveHookRegistry()
                    ),
                };

            async Task<IReadOnlyList<string>> StoredAsync() =>
                backend != HookBackend.InMemory
                    ? database.Rows()
                    :
                    [
                        .. (await Repository<CartEntity>(null).GetAllAsync(cancellationToken))
                            .OrderBy(row => row.CartId)
                            .Select(row => $"{row.CartId}={row.Label}"),
                        .. (await Repository<ItemEntity>(null).GetAllAsync(cancellationToken))
                            .OrderBy(row => row.ItemId)
                            .Select(row => $"{row.ItemId}={row.Label}@{Text(row.CartId)}"),
                    ];
        }

        KnownCaseLedger.ThrowIfAny(problems);

        static CartEntity Cart(
            int id,
            string label,
            RowState state = RowState.Unchanged,
            params ItemEntity[] items
        ) =>
            new()
            {
                CartId = id,
                Label = label,
                Items = [.. items],
                RowState = state,
            };

        static ItemEntity Item(
            int id,
            string label,
            RowState state = RowState.Unchanged,
            int? cartId = null
        ) =>
            new()
            {
                ItemId = id,
                CartId = cartId,
                Label = label,
                RowState = state,
            };
    }

    private static string Text(int? key) => key?.ToString() ?? "-";

    /// <summary>After で場所を空ける代わりの手を、Before か、外部キーの無い表への記録で入れるフック</summary>
    private sealed class HandoverHook(Handover handover, ItemEntity later)
        : ISaveHook<EntityBaseCore>
    {
        public Task<SaveHookDecision> BeforeSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            if (handover == Handover.ChildAddedInBefore && entity is CartEntity cart)
            {
                later.MarkAdded();
                cart.Items.Add(later);
            }
            else if (handover == Handover.ValueEditedInBefore)
            {
                later.Label = "edited";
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
            if (
                handover == Handover.RecordedKey
                && operation == SaveOperation.Delete
                && entity is CartEntity deleted
            )
            {
                await context.ExecuteSqlAsync(
                    "INSERT INTO deletions VALUES (@id)",
                    new { id = deleted.CartId },
                    cancellationToken
                );
            }
        }
    }

    /// <summary>最初の After だけで SQL を流す（SQL が無ければ手元の行を変える）フック</summary>
    /// <param name="sql">流す SQL</param>
    /// <param name="edit">手元の行の変え方</param>
    /// <param name="only">この行の After だけで働く（null は、最初に呼ばれた After）</param>
    private sealed class RoomHook(string? sql, Action edit, EntityBaseCore? only = null)
        : ISaveHook<EntityBaseCore>
    {
        private bool _ran;

        public async Task AfterSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            if (_ran || (only is not null && !ReferenceEquals(only, entity)))
            {
                return;
            }

            _ran = true;

            if (sql is null)
            {
                edit();
            }
            else
            {
                await context.ExecuteSqlAsync(sql, cancellationToken: cancellationToken);
            }
        }
    }

    /// <summary>子の行で、終わり方の手を入れるフック</summary>
    private sealed class StageHook(Ending ending, Func<Task> writeElsewhere, Func<Task> cancel)
        : ISaveHook<EntityBaseCore>
    {
        public int Before { get; private set; }

        public int After { get; private set; }

        public async Task<SaveHookDecision> BeforeSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            Before++;

            if (entity is ItemEntity)
            {
                switch (ending)
                {
                    case Ending.WritesElsewhere:
                        await writeElsewhere();
                        break;
                    case Ending.Cancelled:
                        await cancel();
                        break;
                    case Ending.BeforeThrows:
                        throw new InvalidOperationException("before");
                }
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
            After++;

            if (entity is ItemEntity)
            {
                switch (ending)
                {
                    case Ending.AfterThrows:
                        throw new InvalidOperationException("after");
                    case Ending.CancelledInAfter:
                        await cancel();
                        break;
                }
            }
        }
    }

    private sealed class Database()
        : GridDatabase(
            "CREATE TABLE carts (cart_id INTEGER PRIMARY KEY, label TEXT NOT NULL); "
                + "CREATE TABLE items (item_id INTEGER PRIMARY KEY, "
                + "cart_id INTEGER REFERENCES carts (cart_id), label TEXT NOT NULL UNIQUE); "
                + "CREATE TABLE notes (cart_id INTEGER REFERENCES carts (cart_id) ON DELETE CASCADE); "
                + "CREATE TABLE deletions (cart_id INTEGER NOT NULL); "
                + "CREATE TABLE media (media_id INTEGER PRIMARY KEY, title TEXT NOT NULL, "
                + "title_length INTEGER GENERATED ALWAYS AS (length(title)) VIRTUAL, body BLOB)"
        )
    {
        /// <summary>開けない接続文字列（無いファイルを読み取り専用で開く）</summary>
        private const string Unreachable =
            "Data Source=no-such-folder/no-such-file.db;Mode=ReadOnly";

        public HandwrittenRepositories.Ado<CartEntity> Ado(
            ISaveHookRegistry hooks,
            bool isReachable
        ) => new(new SqlConnectionFactory(isReachable ? ConnectionString : Unreachable), hooks);

        public HandwrittenRepositories.Ef<CartEntity, ReplacedKeyContext<GridClientRule>> Ef(
            ISaveHookRegistry hooks,
            bool isReachable
        ) => new(isReachable ? ConnectionString : Unreachable, hooks);

        public HandwrittenRepositories.Ado<TEntity> Ado<TEntity>(ISaveHookRegistry hooks)
            where TEntity : EntityBaseCore, new() =>
            new(new SqlConnectionFactory(ConnectionString), hooks);

        public HandwrittenRepositories.Ef<TEntity, ReplacedKeyContext<GridClientRule>> Ef<TEntity>(
            ISaveHookRegistry hooks
        )
            where TEntity : EntityBaseCore, new() => new(ConnectionString, hooks);

        public HandwrittenRepositories.Ef<TEntity, SilentMediaContext> MediaEf<TEntity>(
            ISaveHookRegistry hooks
        )
            where TEntity : EntityBaseCore, new() => new(ConnectionString, hooks);

        /// <summary>計算列と無制限バイナリ列のある表の行（題・計算列・16 進のバイナリ）</summary>
        public IReadOnlyList<string> MediaRows() =>
            Query(
                "SELECT 'media ' || media_id || '=' || title || '/' || title_length || '/' || CASE WHEN body IS NULL THEN '-' ELSE hex(body) END FROM media ORDER BY media_id",
                reader => reader.GetString(0)
            );

        /// <summary>無制限バイナリ列の値（キー:16 進）</summary>
        public IReadOnlyList<string> Bodies() =>
            Query(
                "SELECT media_id || ':' || hex(body) FROM media ORDER BY media_id",
                reader => reader.GetString(0)
            );

        /// <summary>保存の前の行を入れる</summary>
        public void Run(string sql)
        {
            if (sql.Length > 0)
            {
                Execute(sql);
            }
        }

        /// <summary>保存とは別の接続で、親の無い子を書く</summary>
        public Task WriteAsync(int id, string label, CancellationToken cancellationToken) =>
            new HandwrittenRepositories.Ado<ItemEntity>(
                new SqlConnectionFactory(ConnectionString)
            ).InsertAsync(new ItemEntity { ItemId = id, Label = label }, cancellationToken);

        public IReadOnlyList<string> Rows() =>
            [
                .. Query(
                    "SELECT cart_id || '=' || label FROM carts ORDER BY cart_id",
                    reader => reader.GetString(0)
                ),
                .. Query(
                    "SELECT item_id || '=' || label || '@' || COALESCE(cart_id, '-') FROM items ORDER BY item_id",
                    reader => reader.GetString(0)
                ),
                .. Query("SELECT 'note@' || cart_id FROM notes", reader => reader.GetString(0)),
                .. Query("SELECT 'log@' || cart_id FROM deletions", reader => reader.GetString(0)),
            ];
    }
}
