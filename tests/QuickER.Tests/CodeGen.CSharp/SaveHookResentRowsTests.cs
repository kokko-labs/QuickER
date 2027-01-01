using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using QuickER.Runtime.Sqlite;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>サーバーのフックが足した行を持つ保存の答えを、クライアントの側で検証するテストクラス</summary>
/// <remarks>
/// <para>
/// 飛ばした行はクライアントの送った中に無いので、応答の行の位置では名指しできない。保存が確定した後に失敗と答えると、クライアントは
/// 保存されていないと読んで送り直す。主キーをサーバーのフックが採番する形では、主キーの重複でも止まらない。
/// 主キーを DB が採番する形は、EF Core 版のサーバーだけが持つ（QuickER 版とインメモリは、アプリの決めたキーをそのまま書く）。
/// </para>
/// <para>
/// 断りの文は、出る行が全部クライアントの送った行のときだけ、サーバーの外へ出る。サーバーの中だけの行のキーは、クライアントが知らない。
/// </para>
/// </remarks>
public sealed class SaveHookResentRowsTests(ITestOutputHelper output)
{
    /// <summary>新しい根の主キーを決める所</summary>
    public enum KeySource
    {
        /// <summary>サーバーの Before フック</summary>
        Hook,

        /// <summary>クライアント</summary>
        Client,

        /// <summary>サーバーの DB（EF Core 版だけ）</summary>
        Database,
    }

    /// <summary>
    /// 行：サーバーの実装先 × 主キーを決める所 × 足す場所（変更の無いほかの根の下か）× サーバーがさらに別のサーバーへ保存を頼むか
    /// </summary>
    public static TheoryData<string, KeySource, bool, bool> Rows
    {
        get
        {
            var rows = new TheoryData<string, KeySource, bool, bool>();

            foreach (
                var backend in new[]
                {
                    HookBackend.AdoSqlite,
                    HookBackend.InMemory,
                    HookBackend.EfCoreSqlite,
                }
            )
            {
                foreach (var source in Enum.GetValues<KeySource>())
                {
                    if (source == KeySource.Database && backend != HookBackend.EfCoreSqlite)
                    {
                        continue;
                    }

                    rows.Add(backend.ToString(), source, false, false);
                    rows.Add(backend.ToString(), source, true, false);
                }

                rows.Add(backend.ToString(), KeySource.Client, false, true);
            }

            return rows;
        }
    }

    [Theory(
        DisplayName = "[Save フック] サーバーのフックが足した行を飛ばした保存は成功と答え、送り直しても行を増やさない"
    )]
    [MemberData(nameof(Rows))]
    public async Task Save_SentAgain_AddsNoRow(
        string backend,
        KeySource source,
        bool addsToOtherRoot,
        bool relays
    )
    {
        var numbersKeys = source == KeySource.Hook;
        var token = TestContext.Current.CancellationToken;
        using var database = new Database();
        var store = new InMemoryDataStore();
        var hook = new AddingHook(numbersKeys, addsToOtherRoot);
        var hooks = new SaveHookRegistry()
            .Add<EntityBaseCore>(hook)
            .Add<EntityBaseCore>(new SkippingHook());
        IRemoteRepositoryCore<CartEntity, int> repository = backend switch
        {
            nameof(HookBackend.InMemory) => new HandwrittenRepositories.Memory<CartEntity>(
                store,
                hooks
            ),
            nameof(HookBackend.EfCoreSqlite) when source == KeySource.Database =>
                database.Ef<NumberedCartContext>(hooks),
            nameof(HookBackend.EfCoreSqlite) => database.Ef<ReplacedKeyContext<GridClientRule>>(
                hooks
            ),
            _ => database.Ado(hooks),
        };
        await repository.InsertAsync(new CartEntity { CartId = 2, Label = "old" }, token);
        CartEntity[] roots =
        [
            new()
            {
                CartId = source == KeySource.Client ? 7 : 0,
                Label = "new",
                RowState = RowState.Added,
            },
            new()
            {
                CartId = 2,
                Label = "old",
                RowState = RowState.Unchanged,
            },
        ];
        var answers = new List<string>();

        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                var result = await HandwrittenRemote.SaveAsync(
                    new RootsForHook(repository, hook, relays),
                    roots,
                    token
                );
                answers.Add(
                    $"{result.Count} 件（送っていない行の飛ばし {result.UnsentSkippedCount}）"
                );
            }
            catch (RemoteRepositoryException ex)
            {
                answers.Add($"{ex.StatusCode}");
            }
        }

        var rows = await repository.GetAllAsync(token);
        var added = string.Join(' ', rows.Select(row => row.CartId).Where(id => id != 2).Order());
        var actual = $"{string.Join('・', answers)} [{added}]";
        output.WriteLine(actual);
        var key = source switch
        {
            KeySource.Hook => 100,
            KeySource.Client => 7,
            _ => 3,
        };
        // EF Core 版は、書いている行の下へ Before が足した行への「飛ばす」の答えを使わないので、数える操作が無い
        // （既知の失敗の一覧 SaveHookAddedRowsKnownFailures）
        var unsent = backend == nameof(HookBackend.EfCoreSqlite) && !addsToOtherRoot ? 0 : 1;
        actual
            .Should()
            .Be(
                $"1 件（送っていない行の飛ばし {unsent}）・0 件（送っていない行の飛ばし 0）・0 件（送っていない行の飛ばし 0）"
                    + $" [{key}]"
            );
    }

    [Theory(
        DisplayName = "[Save フック] サーバーが断ったグラフの理由は、送った行だけが文に出るときに届き（フックの入れた値も出る）、足した行が出るか行を名指ししないときは決まった文だけが届いて、理由はサーバーのログに残る"
    )]
    [MemberData(nameof(RefusedRows))]
    public async Task Save_RefusedByTheServer_NamesOnlySentRows(string backend, NamedRow named)
    {
        var token = TestContext.Current.CancellationToken;
        using var database = new Database();
        var hook = new RefusedHook(named);
        var hooks = new SaveHookRegistry().Add<EntityBaseCore>(hook);
        IRemoteRepositoryCore<CartEntity, int> repository = backend switch
        {
            nameof(HookBackend.InMemory) => new HandwrittenRepositories.Memory<CartEntity>(
                new InMemoryDataStore(),
                hooks
            ),
            nameof(HookBackend.EfCoreSqlite) => database.Ef<ReplacedKeyContext<GridClientRule>>(
                hooks
            ),
            _ => database.Ado(hooks),
        };
        await repository.InsertAsync(new CartEntity { CartId = 2, Label = "old" }, token);
        await repository.InsertAsync(new CartEntity { CartId = 3, Label = "old" }, token);
        CartEntity[] roots =
        [
            new()
            {
                CartId = 2,
                Label = "new",
                RowState = RowState.Updated,
            },
            new()
            {
                CartId = 3,
                Label = "old",
                RowState = RowState.Removed,
            },
        ];
        using var logs = new ServerLog();

        var save = () => HandwrittenRemote.SaveAsync(repository, roots, token, logs);

        var refusal = (await save.Should().ThrowAsync<SaveRefusedException>()).Which;
        output.WriteLine(refusal.Message);

        if (named != NamedRow.Sent)
        {
            refusal.Rows.Should().BeEmpty();
            refusal.Message.Should().StartWith("The save was refused: ");
            refusal
                .Message.Should()
                .NotContain(nameof(ItemEntity))
                .And.NotContain("key")
                .And.NotContain(NamelessReason);
            logs.Lines.Should().ContainSingle().Which.Should().StartWith("Warning ");
            logs.Lines[0]
                .Should()
                .Contain(named == NamedRow.Added ? "CartId of the new ItemEntity" : NamelessReason);
        }
        else
        {
            refusal.Rows.Should().ContainSingle().Which.Should().BeSameAs(roots[0]);
            refusal.Message.Should().Contain("CartEntity from 2 to 9", "9 はサーバーのフックの値");
            logs.Lines.Should().BeEmpty();
        }

        roots
            .Select(row => (row.CartId, row.RowState))
            .Should()
            .Equal((2, RowState.Updated), (3, RowState.Removed));
        (await repository.GetAllAsync(token))
            .Select(row => $"{row.CartId}={row.Label}")
            .Order()
            .Should()
            .Equal("2=old", "3=old");
    }

    /// <summary>行：サーバーの実装先 × 断りが名指しする行</summary>
    /// <remarks>
    /// 足した行を名指しする形は、EF Core 版では作らない。EF Core は登録のときに、足した明細の外部キーを持ち主のカートの値へ
    /// 合わせるので、消すカートを指さなくなって保存が通る。文を伏せる判定は、どの実装先でもサーバーの同じ所が行う。
    /// </remarks>
    public static TheoryData<string, NamedRow> RefusedRows { get; } =
        new()
        {
            { nameof(HookBackend.AdoSqlite), NamedRow.Sent },
            { nameof(HookBackend.AdoSqlite), NamedRow.Added },
            { nameof(HookBackend.AdoSqlite), NamedRow.None },
            { nameof(HookBackend.InMemory), NamedRow.Sent },
            { nameof(HookBackend.InMemory), NamedRow.Added },
            { nameof(HookBackend.InMemory), NamedRow.None },
            { nameof(HookBackend.EfCoreSqlite), NamedRow.Sent },
            { nameof(HookBackend.EfCoreSqlite), NamedRow.None },
        };

    /// <summary>サーバーの断りが名指しする行</summary>
    public enum NamedRow
    {
        /// <summary>クライアントの送った行</summary>
        Sent,

        /// <summary>サーバーのフックが足した行</summary>
        Added,

        /// <summary>無い（フックが、行を渡さずに自分で断る）</summary>
        None,
    }

    /// <summary>行を渡さない断りの理由</summary>
    private const string NamelessReason = "the hook of the server says no";

    /// <summary>
    /// 更新するカート 2 の主キーを変えるか、そのカートへ消すカート 3 を指す明細を足すか、行を渡さずに断るフック
    /// </summary>
    private sealed class RefusedHook(NamedRow named) : ISaveHook<EntityBaseCore>
    {
        public Task<SaveHookDecision> BeforeSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            if (entity is CartEntity { IsUpdated: true } cart)
            {
                if (named == NamedRow.None)
                {
                    throw new SaveRefusedException(NamelessReason, []);
                }

                if (named == NamedRow.Added)
                {
                    cart.Items.Add(
                        new ItemEntity
                        {
                            ItemId = 50,
                            CartId = 3,
                            Label = "note",
                            RowState = RowState.Added,
                        }
                    );
                }
                else
                {
                    cart.CartId = 9;
                }
            }

            return Task.FromResult(SaveHookDecision.Proceed);
        }
    }

    /// <summary>リモートのサーバーの口が書いた、情報より重いログ（「重さ 例外の文」）</summary>
    private sealed class ServerLog : ILoggerProvider, ILogger
    {
        public List<string> Lines { get; } = [];

        public ILogger CreateLogger(string categoryName) =>
            categoryName == "QuickER.RemoteServer" ? this : NullLogger.Instance;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel > LogLevel.Information;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        )
        {
            if (IsEnabled(logLevel))
            {
                Lines.Add($"{logLevel} {exception?.Message}");
            }
        }

        public void Dispose() { }
    }

    /// <summary>新しいカートに主キーを振り、そのカートか、同じ保存の変更の無いカートへ明細を足すフック</summary>
    private sealed class AddingHook(bool numbersKeys, bool addsToOtherRoot)
        : ISaveHook<EntityBaseCore>
    {
        private int _next = 100;

        /// <summary>いまの保存の根</summary>
        public IReadOnlyList<CartEntity> Roots { get; set; } = [];

        public Task<SaveHookDecision> BeforeSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            if (entity is CartEntity cart)
            {
                if (numbersKeys)
                {
                    cart.CartId = _next++;
                }

                (addsToOtherRoot ? Roots[1] : cart).Items.Add(
                    new ItemEntity
                    {
                        ItemId = 50,
                        Label = "note",
                        RowState = RowState.Added,
                    }
                );
            }

            return Task.FromResult(SaveHookDecision.Proceed);
        }
    }

    /// <summary>明細を飛ばすフック</summary>
    private sealed class SkippingHook : ISaveHook<EntityBaseCore>
    {
        public Task<SaveHookDecision> BeforeSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                entity is ItemEntity ? SaveHookDecision.Skip("no") : SaveHookDecision.Proceed
            );
    }

    /// <summary>サーバーが受け取った根を、保存の前にフックへ渡す Repository</summary>
    /// <param name="inner">保存する Repository</param>
    /// <param name="hook">根を渡すフック</param>
    /// <param name="relays">もう 1 つサーバーを立てて、そこで保存するか</param>
    private sealed class RootsForHook(
        IRemoteRepositoryCore<CartEntity, int> inner,
        AddingHook hook,
        bool relays
    ) : IRemoteRepositoryCore<CartEntity, int>
    {
        public Task<SaveResult> SaveAsync(
            CartEntity entity,
            SaveOptions? options = null,
            CancellationToken cancellationToken = default
        ) => SaveAsync([entity], options, cancellationToken);

        public Task<SaveResult> SaveAsync(
            IEnumerable<CartEntity> entities,
            SaveOptions? options = null,
            CancellationToken cancellationToken = default
        )
        {
            hook.Roots = [.. entities];
            return relays
                ? HandwrittenRemote.SaveAsync(inner, hook.Roots, cancellationToken)
                : inner.SaveAsync(hook.Roots, options, cancellationToken);
        }

        public Task<CartEntity?> GetByIdAsync(int id, CancellationToken token = default) =>
            inner.GetByIdAsync(id, token);

        public Task<IReadOnlyList<CartEntity>> GetAllAsync(CancellationToken token = default) =>
            inner.GetAllAsync(token);

        public Task InsertAsync(CartEntity entity, CancellationToken token = default) =>
            inner.InsertAsync(entity, token);

        public Task<bool> UpdateAsync(
            CartEntity entity,
            ConcurrencyMode mode = ConcurrencyMode.Optimistic,
            CancellationToken token = default
        ) => inner.UpdateAsync(entity, mode, token);

        public Task<bool> DeleteAsync(int id, CancellationToken token = default) =>
            inner.DeleteAsync(id, token);

        public Task<IReadOnlyList<UniquenessViolation>> CheckUniquenessAsync(
            CartEntity entity,
            CancellationToken token = default
        ) => inner.CheckUniquenessAsync(entity, token);

        public Task<IReadOnlyList<ForeignKeyReference>> CheckReferencesAsync(
            CartEntity entity,
            CancellationToken token = default
        ) => inner.CheckReferencesAsync(entity, token);
    }

    private sealed class Database()
        : GridDatabase(
            "CREATE TABLE carts (cart_id INTEGER PRIMARY KEY, label TEXT NOT NULL); "
                + "CREATE TABLE items (item_id INTEGER PRIMARY KEY, "
                + "cart_id INTEGER REFERENCES carts (cart_id), label TEXT NOT NULL)"
        )
    {
        public HandwrittenRepositories.Ado<CartEntity> Ado(ISaveHookRegistry hooks) =>
            new(new SqlConnectionFactory(ConnectionString), hooks);

        public HandwrittenRepositories.Ef<CartEntity, TContext> Ef<TContext>(
            ISaveHookRegistry hooks
        )
            where TContext : DbContext => new(ConnectionString, hooks);
    }

    /// <summary>根の主キーを DB が採番する文脈</summary>
    private sealed class NumberedCartContext(DbContextOptions<NumberedCartContext> options)
        : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var cart = HandwrittenRepositories.Plain(modelBuilder.Entity<CartEntity>());
            cart.HasKey(row => row.CartId);
            cart.Property(row => row.CartId).ValueGeneratedOnAdd();
            cart.HasMany(row => row.Items)
                .WithOne(row => row.Cart)
                .HasForeignKey(row => row.CartId)
                .OnDelete(DeleteBehavior.ClientNoAction);
            var item = HandwrittenRepositories.Plain(modelBuilder.Entity<ItemEntity>());
            item.HasKey(row => row.ItemId);
            item.Property(row => row.ItemId).ValueGeneratedNever();
        }
    }
}
