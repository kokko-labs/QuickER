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

/// <summary>同じ行の 2 つのインスタンスの片方に Before が削除の印を付ける保存を、手で印を付けた保存と比べて検証するテストクラス</summary>
/// <remarks>
/// <para>
/// 期待は、手で印を付けた保存の答え（もう一方が行を更新する形は、同じ行を 2 度書くグラフとして断られる）。保存が 2 つの
/// インスタンスを通り過ぎた後に付けた印だけは、インスタンスが 1 つのときと同じく次の保存まで残るので、印を付けない保存の
/// 答えを期待にする。次の保存がその行を消す（1 回目を DB が断ったら、次の保存は、手で印を付けた保存と同じになる）。
/// </para>
/// <para>
/// リモートは流さない。サーバーが SQLite の実装先と同じ部品で保存し、サーバーのフックは受け取った行から 2 つめのインスタンスへ
/// 辿れない。
/// </para>
/// </remarks>
public sealed partial class SaveHookSecondInstanceTests(ITestOutputHelper output)
{
    /// <summary>削除の印の付け方</summary>
    private enum Mark
    {
        None,
        ByHand,

        /// <summary>2 つのインスタンスを聞く前に、親の Before が付ける</summary>
        BeforeBoth,

        /// <summary>2 つのインスタンスを通り過ぎた後に、後ろの根の Before が付ける</summary>
        AfterBoth,
    }

    /// <summary>印を付けるインスタンスの元の印・もう一方の印</summary>
    private static readonly (RowState Marked, RowState Other)[] Pairs =
    [
        (RowState.Unchanged, RowState.Added),
        (RowState.Unchanged, RowState.Updated),
        (RowState.Unchanged, RowState.Unchanged),
        (RowState.Added, RowState.Unchanged),
        (RowState.Updated, RowState.Unchanged),
    ];

    private static readonly HookBackend[] Backends =
    [
        HookBackend.AdoSqlite,
        HookBackend.InMemory,
        HookBackend.EfCoreSqlite,
    ];

    [Fact(
        DisplayName = "[Save フック] 同じ行の 2 つのインスタンスの片方に Before が付けた削除の印は、手で付けた印と同じか、次の保存で行を消す"
    )]
    public async Task Save_TreatsTheMarkLikeOneMadeByHand()
    {
        var problems = new List<string>();

        foreach (var backend in Backends)
        {
            foreach (var (marked, other) in Pairs)
            {
                foreach (var markedFirst in new[] { true, false })
                {
                    var (byHand, _) = await SaveAsync(
                        backend,
                        marked,
                        other,
                        markedFirst,
                        Mark.ByHand
                    );
                    var (without, _) = await SaveAsync(
                        backend,
                        marked,
                        other,
                        markedFirst,
                        Mark.None
                    );

                    foreach (var mark in new[] { Mark.BeforeBoth, Mark.AfterBoth })
                    {
                        var (byHook, next) = await SaveAsync(
                            backend,
                            marked,
                            other,
                            markedFirst,
                            mark
                        );
                        var isDeferred = mark == Mark.AfterBoth;
                        var expected = isDeferred ? without : byHand;
                        var id =
                            $"{backend}-{marked}-beside-{other}-{(markedFirst ? "first" : "second")}-{mark}";
                        output.WriteLine(
                            $"{id}\t手：{byHand}\t印なし：{without}\tフック：{byHook}\t次の保存：{next}"
                        );

                        if (byHook != expected)
                        {
                            problems.Add($"{id}：期待 {expected}・実際 {byHook}");
                        }

                        var removesRow = byHook.StartsWith("saved", StringComparison.Ordinal)
                            ? next.StartsWith("saved 1 [] ", StringComparison.Ordinal)
                            : next == byHand;

                        if (isDeferred && !removesRow)
                        {
                            problems.Add($"{id}：次の保存が、残った印を使わない（{next}）");
                        }
                    }
                }
            }
        }

        problems.Should().BeEmpty();
    }

    /// <summary>親と、その下の 2 つのインスタンスを続けて 2 回保存し、それぞれの答え・DB の行・もう一方の印・親に残る子の数を書く</summary>
    /// <param name="backend">実装先</param>
    /// <param name="marked">印を付けるインスタンスの元の印</param>
    /// <param name="other">もう一方の印</param>
    /// <param name="markedFirst">印を付けるインスタンスを先に並べるか</param>
    /// <param name="mark">印の付け方</param>
    private static async Task<(string Answer, string Next)> SaveAsync(
        HookBackend backend,
        RowState marked,
        RowState other,
        bool markedFirst,
        Mark mark
    )
    {
        var token = TestContext.Current.CancellationToken;
        using var database = new Database();
        var store = new InMemoryDataStore();
        var carts = new HandwrittenRepositories.Memory<CartEntity>(store);
        var items = new HandwrittenRepositories.Memory<ItemEntity>(store);
        await carts.InsertAsync(new CartEntity { CartId = 1, Label = "old" }, token);
        await carts.InsertAsync(new CartEntity { CartId = 2, Label = "old" }, token);
        await items.InsertAsync(
            new ItemEntity
            {
                ItemId = 5,
                CartId = 1,
                Label = "old",
            },
            token
        );

        var (markedRow, otherRow) = (Item(marked), Item(other));
        var first = new CartEntity
        {
            CartId = 1,
            Label = "edited",
            Items = markedFirst ? [markedRow, otherRow] : [otherRow, markedRow],
            RowState = RowState.Updated,
        };
        var last = new CartEntity
        {
            CartId = 2,
            Label = "edited",
            RowState = RowState.Updated,
        };

        if (mark == Mark.ByHand)
        {
            markedRow.MarkRemoved();
        }

        var hooks = new SaveHookRegistry().Add<EntityBaseCore>(
            new MarkingHook(
                mark switch
                {
                    Mark.BeforeBoth => first,
                    Mark.AfterBoth => last,
                    _ => null,
                },
                markedRow
            )
        );
        IRepositoryCore<CartEntity, int> repository = backend switch
        {
            HookBackend.AdoSqlite => database.Ado(hooks),
            HookBackend.EfCoreSqlite => database.Ef(hooks),
            HookBackend.InMemory => new HandwrittenRepositories.Memory<CartEntity>(store, hooks),
            _ => throw new InvalidOperationException($"流さない実装先 {backend}"),
        };
        var answer = await SaveOnceAsync();

        if (mark != Mark.None)
        {
            markedRow.IsRemoved.Should().BeTrue();
        }

        return (answer, await SaveOnceAsync());

        async Task<string> SaveOnceAsync()
        {
            string saved;

            try
            {
                var result = await repository.SaveAsync([first, last], cancellationToken: token);
                saved = $"saved {result.Count}";
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                saved = Database.Name(ex);
            }

            var rows =
                backend == HookBackend.InMemory
                    ? (await items.GetAllAsync(token)).Select(row => $"{row.ItemId}={row.Label}")
                    : database.Rows();
            return $"{saved} [{string.Join(' ', rows)}] もう一方 {otherRow.RowState} 残る子 {first.Items.Count}";
        }
    }

    private static ItemEntity Item(RowState state) =>
        new()
        {
            ItemId = 5,
            CartId = 1,
            Label = state == RowState.Unchanged ? "old" : "new",
            RowState = state,
        };

    /// <summary>名指しした行の Before で、削除の印を 1 度だけ付けるフック</summary>
    private sealed class MarkingHook(EntityBaseCore? at, EntityBaseCore marked)
        : ISaveHook<EntityBaseCore>
    {
        public Task<SaveHookDecision> BeforeSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            if (ReferenceEquals(entity, at))
            {
                marked.MarkRemoved();
            }

            return Task.FromResult(SaveHookDecision.Proceed);
        }

        public Task AfterSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => Task.CompletedTask;
    }

    private sealed class Database()
        : GridDatabase(
            "CREATE TABLE carts (cart_id INTEGER PRIMARY KEY, label TEXT NOT NULL); "
                + "CREATE TABLE items (item_id INTEGER PRIMARY KEY, "
                + "cart_id INTEGER REFERENCES carts (cart_id), label TEXT NOT NULL); "
                + "INSERT INTO carts VALUES (1, 'old'), (2, 'old'); "
                + "INSERT INTO items VALUES (5, 1, 'old')"
        )
    {
        public HandwrittenRepositories.Ado<CartEntity> Ado(ISaveHookRegistry hooks) =>
            new(new SqlConnectionFactory(ConnectionString), hooks);

        public HandwrittenRepositories.Ef<CartEntity, ReplacedKeyContext<GridClientRule>> Ef(
            ISaveHookRegistry hooks
        ) => new(ConnectionString, hooks);

        /// <summary>断りの例外の、答えの種類</summary>
        public static string Name(Exception thrown) =>
            thrown is InvalidOperationException
            && thrown.Message.Contains("is reached through 2 instances", StringComparison.Ordinal)
                ? "断る（2 つのインスタンス）"
                : AnswerOf(thrown);

        public IReadOnlyList<string> Rows() =>
            Query(
                "SELECT item_id || '=' || label FROM items ORDER BY item_id",
                reader => reader.GetString(0)
            );
    }
}
