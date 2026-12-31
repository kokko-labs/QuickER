using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using QuickER.Runtime.Sqlite;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>Save フックと保存のトランザクションの前後を、保存の終わり方ごとに検証するテストクラス</summary>
/// <remarks>
/// Before は、接続を開く前に全部走る。だから、フックの中の別の接続の書き込みと待ち合わず、接続に失敗する保存でも走り終えている。
/// 失敗した保存は、どこで失敗しても、保存が埋めた外部キーを未設定に戻し、何も書かない。SQL Server の外のトランザクションに加わる
/// 保存は、保存の途中で行が書かれる網（<c>UserTriggerSqlServerGrid</c>）がフックの有無と合わせて流す。
/// </remarks>
public sealed class SaveHookStagesTests(ITestOutputHelper output)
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
            // QuickER 版は 1 行書くたびに After を呼ぶ
            {
                Ending.WriteRefused,
                nameof(HookBackend.AdoSqlite),
                "failed・Before 2・After 1・外部キー - [5=taken@-]"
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

    private static string Text(int? key) => key?.ToString() ?? "-";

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

        public Task AfterSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            After++;
            return entity is ItemEntity && ending == Ending.AfterThrows
                ? throw new InvalidOperationException("after")
                : Task.CompletedTask;
        }
    }

    private sealed class Database()
        : GridDatabase(
            "CREATE TABLE carts (cart_id INTEGER PRIMARY KEY, label TEXT NOT NULL); "
                + "CREATE TABLE items (item_id INTEGER PRIMARY KEY, "
                + "cart_id INTEGER REFERENCES carts (cart_id), label TEXT NOT NULL)"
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
            ];
    }
}
