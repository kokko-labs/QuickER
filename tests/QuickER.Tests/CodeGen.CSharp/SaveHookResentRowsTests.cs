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

/// <summary>サーバーのフックが足した行を別のフックが飛ばす保存を、クライアントが送り直しても、行が増えないことを検証するテストクラス</summary>
/// <remarks>
/// 飛ばした行はクライアントの送った中に無いので、応答の行の位置では名指しできない。保存が確定した後に失敗と答えると、クライアントは
/// 保存されていないと読んで送り直す。主キーをサーバーのフックが採番する形では、主キーの重複でも止まらない。
/// </remarks>
public sealed class SaveHookResentRowsTests(ITestOutputHelper output)
{
    private const string AnswersFailure = "確定した保存に失敗と答える";
    private const string AddsRows = "確定した保存に失敗と答え、送り直すたびに行が増える";

    private static readonly KnownCaseLedger Ledger = new(
        EngineIds.GeneratedRuntime,
        [
            Known(
                "AdoSqlite-numbered-by-hook-below-itself",
                AddsRows,
                "500・500・500 [100 101 102]"
            ),
            Known(
                "AdoSqlite-numbered-by-hook-below-other-root",
                AddsRows,
                "500・500・500 [100 101 102]"
            ),
            Known(
                "InMemory-numbered-by-hook-below-itself",
                AddsRows,
                "500・500・500 [100 101 102]"
            ),
            Known(
                "InMemory-numbered-by-hook-below-other-root",
                AddsRows,
                "500・500・500 [100 101 102]"
            ),
            Known("AdoSqlite-numbered-by-client-below-itself", AnswersFailure, "500・500・500 [7]"),
            Known("InMemory-numbered-by-client-below-itself", AnswersFailure, "500・500・500 [7]"),
        ]
    );

    private static KnownEntry Known(string id, string finding, string rows) =>
        KnownCaseLedger.Case(id, $"S2RS1（{finding}）", GraphSaveRedesignSlices.Record, rows);

    [Theory(
        DisplayName = "[Save フック] サーバーのフックが足した行を飛ばした保存は成功と答え、送り直しても行を増やさない"
    )]
    [InlineData(nameof(HookBackend.AdoSqlite), true, false)]
    [InlineData(nameof(HookBackend.AdoSqlite), true, true)]
    [InlineData(nameof(HookBackend.AdoSqlite), false, false)]
    [InlineData(nameof(HookBackend.InMemory), true, false)]
    [InlineData(nameof(HookBackend.InMemory), true, true)]
    [InlineData(nameof(HookBackend.InMemory), false, false)]
    public Task Save_SentAgain_AddsNoRow(string backend, bool numbersKeys, bool addsToOtherRoot) =>
        Ledger.RunAsync(
            $"{backend}-numbered-by-{(numbersKeys ? "hook" : "client")}-below-{(addsToOtherRoot ? "other-root" : "itself")}",
            async () =>
            {
                var token = TestContext.Current.CancellationToken;
                using var database = new Database();
                var store = new InMemoryDataStore();
                var hook = new AddingHook(numbersKeys, addsToOtherRoot);
                var hooks = new SaveHookRegistry()
                    .Add<EntityBaseCore>(hook)
                    .Add<EntityBaseCore>(new SkippingHook());
                IRemoteRepositoryCore<CartEntity, int> repository =
                    backend == nameof(HookBackend.InMemory)
                        ? new HandwrittenRepositories.Memory<CartEntity>(store, hooks)
                        : database.Ado(hooks);
                await repository.InsertAsync(new CartEntity { CartId = 2, Label = "old" }, token);
                CartEntity[] roots =
                [
                    new()
                    {
                        CartId = numbersKeys ? 0 : 7,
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
                            new RootsForHook(repository, hook),
                            roots,
                            token
                        );
                        answers.Add($"{result.Count} 件");
                    }
                    catch (RemoteRepositoryException ex)
                    {
                        answers.Add($"{ex.StatusCode}");
                    }
                }

                var rows = await repository.GetAllAsync(token);
                var added = string.Join(
                    ' ',
                    rows.Select(row => row.CartId).Where(id => id != 2).Order()
                );
                var actual = $"{string.Join('・', answers)} [{added}]";
                output.WriteLine(actual);
                actual.Should().Be($"1 件・0 件・0 件 [{(numbersKeys ? 100 : 7)}]");
            }
        );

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
    private sealed class RootsForHook(IRemoteRepositoryCore<CartEntity, int> inner, AddingHook hook)
        : IRemoteRepositoryCore<CartEntity, int>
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
            return inner.SaveAsync(hook.Roots, options, cancellationToken);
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
    }
}
