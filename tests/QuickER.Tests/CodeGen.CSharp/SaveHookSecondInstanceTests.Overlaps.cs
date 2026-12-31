using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>同じ行の片方のインスタンスに削除、もう片方に更新の印が付く保存を、印の出どころの組ごとに検証する部分</summary>
/// <remarks>
/// <para>
/// 決まり：同じ行を 1 回の保存で更新もし、消しもすることになる形は断る。例外は、印を付けたインスタンスを保存が通り過ぎた後に
/// 付いた印で、次の保存まで残る。
/// </para>
/// <para>
/// 印の出どころ × 印の出どころ × 更新の側の Before の答え × 並びを全部流し、答えを表と照らす。出どころのフックが呼ばれない組は
/// 「—」（作れない）として、表に載せる。
/// </para>
/// </remarks>
public sealed partial class SaveHookSecondInstanceTests
{
    /// <summary>印の出どころ</summary>
    private enum From
    {
        /// <summary>保存の前に付いている</summary>
        Start,

        /// <summary>2 つのインスタンスを聞く前に、親の Before が付ける</summary>
        Parent,

        /// <summary>もう一方のインスタンスの Before が付ける</summary>
        Other,

        /// <summary>2 つのインスタンスを通り過ぎた後に、後ろの根の Before が付ける</summary>
        Later,
    }

    /// <summary>更新を聞かれた側の Before の答え</summary>
    private enum Reply
    {
        Proceed,
        Skip,

        /// <summary>自分の更新の印を外して、続ける</summary>
        Unmark,
    }

    /// <summary>行：削除の印の出どころ・更新の印の出どころ・先に並ぶ側 → 答え（続ける・飛ばす・自分の印を外す）</summary>
    private static readonly string[] Overlaps =
    [
        "削除 Start・更新 Start・削除が先 → 断る｜断る｜断る",
        "削除 Start・更新 Start・更新が先 → 断る｜断る｜断る",
        "削除 Start・更新 Parent・削除が先 → 断る｜—｜—",
        "削除 Start・更新 Parent・更新が先 → 断る｜—｜—",
        "削除 Start・更新 Other・削除が先 → 消す・更新の印は残る｜—｜—",
        "削除 Start・更新 Other・更新が先 → 消す・更新の印は残る｜—｜—",
        "削除 Start・更新 Later・削除が先 → 消す・更新の印は残る｜—｜—",
        "削除 Start・更新 Later・更新が先 → 消す・更新の印は残る｜—｜—",
        "削除 Parent・更新 Start・削除が先 → 断る｜書かない・削除の印は残る・更新の印は残る｜断る",
        "削除 Parent・更新 Start・更新が先 → 断る｜書かない・削除の印は残る・更新の印は残る｜断る",
        "削除 Parent・更新 Parent・削除が先 → 断る｜—｜—",
        "削除 Parent・更新 Parent・更新が先 → 断る｜書かない・削除の印は残る・更新の印は残る｜断る",
        "削除 Parent・更新 Other・削除が先 → 消す・更新の印は残る｜—｜—",
        "削除 Parent・更新 Other・更新が先 → 断る｜消す・更新の印は残る｜断る",
        "削除 Parent・更新 Later・削除が先 → 消す・更新の印は残る｜—｜—",
        "削除 Parent・更新 Later・更新が先 → 断る｜消す・更新の印は残る｜断る",
        "削除 Other・更新 Start・削除が先 → 更新・削除の印は残る｜書かない・削除の印は残る・更新の印は残る｜更新・削除の印は残る",
        "削除 Other・更新 Start・更新が先 → 断る｜書かない・削除の印は残る・更新の印は残る｜断る",
        "削除 Other・更新 Parent・削除が先 → —｜—｜—",
        "削除 Other・更新 Parent・更新が先 → 断る｜書かない・削除の印は残る・更新の印は残る｜断る",
        "削除 Other・更新 Other・削除が先 → —｜—｜—",
        "削除 Other・更新 Other・更新が先 → —｜—｜—",
        "削除 Other・更新 Later・削除が先 → —｜—｜—",
        "削除 Other・更新 Later・更新が先 → 更新・削除の印は残る｜書かない・削除の印は残る・更新の印は残る｜更新・削除の印は残る",
        "削除 Later・更新 Start・削除が先 → 更新・削除の印は残る｜書かない・削除の印は残る・更新の印は残る｜更新・削除の印は残る",
        "削除 Later・更新 Start・更新が先 → 更新・削除の印は残る｜書かない・削除の印は残る・更新の印は残る｜更新・削除の印は残る",
        "削除 Later・更新 Parent・削除が先 → 書かない・削除の印は残る・更新の印は残る｜—｜—",
        "削除 Later・更新 Parent・更新が先 → 更新・削除の印は残る｜書かない・削除の印は残る・更新の印は残る｜更新・削除の印は残る",
        "削除 Later・更新 Other・削除が先 → —｜—｜—",
        "削除 Later・更新 Other・更新が先 → —｜—｜—",
        "削除 Later・更新 Later・削除が先 → 書かない・削除の印は残る・更新の印は残る｜—｜—",
        "削除 Later・更新 Later・更新が先 → 更新・削除の印は残る｜書かない・削除の印は残る・更新の印は残る｜更新・削除の印は残る",
    ];

    [Fact(
        DisplayName = "[Save フック] 同じ行を 1 回の保存で更新もし消しもする形は、印の出どころに依らず断り、通り過ぎた後の印は次の保存まで残る"
    )]
    public async Task Save_RefusesARowBothUpdatedAndDeleted()
    {
        var actual = new List<string>();

        foreach (var deletion in Enum.GetValues<From>())
        {
            foreach (var update in Enum.GetValues<From>())
            {
                foreach (var deletedFirst in new[] { true, false })
                {
                    actual.Add(await OverlapAsync(deletion, update, deletedFirst, idleAt: null));
                    output.WriteLine(actual[^1]);
                }
            }
        }

        actual.Should().Equal(Overlaps);
    }

    /// <summary>行：変更なしの 3 つめのインスタンスが並ぶ所 → 2 つのときと違う答え</summary>
    /// <remarks>
    /// どの行も、変更なしのインスタンスが先頭に並び、更新の側が 2 つめに並ぶ形。保存が最初に見るインスタンスは更新の側でなくなり、
    /// 答えは「削除が先」の行と同じになる。
    /// </remarks>
    private static readonly string[] BesideIdle =
    [
        "変更なし 0・削除 Parent・更新 Parent・更新が先 → 断る｜—｜—",
        "変更なし 0・削除 Parent・更新 Other・更新が先 → 消す・更新の印は残る｜—｜—",
        "変更なし 0・削除 Parent・更新 Later・更新が先 → 消す・更新の印は残る｜—｜—",
        "変更なし 0・削除 Other・更新 Parent・更新が先 → —｜—｜—",
        "変更なし 0・削除 Other・更新 Later・更新が先 → —｜—｜—",
        "変更なし 0・削除 Later・更新 Parent・更新が先 → 書かない・削除の印は残る・更新の印は残る｜—｜—",
        "変更なし 0・削除 Later・更新 Later・更新が先 → 書かない・削除の印は残る・更新の印は残る｜—｜—",
    ];

    [Fact(
        DisplayName = "[Save フック] 更新と削除の印が付く 2 つのインスタンスの答えは、変更なしの 3 つめが先頭に並ぶ形のほかは変わらない"
    )]
    public async Task Save_AnswersTheSameBesideAnIdleInstance()
    {
        var actual = new List<string>();

        foreach (var deletion in Enum.GetValues<From>())
        {
            foreach (var update in Enum.GetValues<From>())
            {
                foreach (var deletedFirst in new[] { true, false })
                {
                    foreach (var idleAt in new[] { 0, 1, 2 })
                    {
                        var row = await OverlapAsync(deletion, update, deletedFirst, idleAt);

                        if (!Overlaps.Contains(row))
                        {
                            actual.Add($"変更なし {idleAt}・{row}");
                            output.WriteLine(actual[^1]);
                        }
                    }
                }
            }
        }

        actual.Should().Equal(BesideIdle);
    }

    /// <summary>1 つの並びを、更新の側の答え × 実装先の全部で保存し、表の行の形で書く</summary>
    private static async Task<string> OverlapAsync(
        From deletion,
        From update,
        bool deletedFirst,
        int? idleAt
    )
    {
        var answers = new List<string>();

        foreach (var reply in Enum.GetValues<Reply>())
        {
            var byBackend = new List<string>();

            foreach (var backend in Backends)
            {
                byBackend.Add(
                    await SaveOverlapAsync(backend, deletion, update, reply, deletedFirst, idleAt)
                );
            }

            answers.Add(string.Join(" / ", byBackend.Distinct()));
        }

        return $"削除 {deletion}・更新 {update}・{(deletedFirst ? "削除" : "更新")}が先 → {string.Join("｜", answers)}";
    }

    /// <summary>1 組を保存し、答えを 1 つの句で書く（件数は、書いた行の数と食い違うときだけ書く）</summary>
    private static async Task<string> SaveOverlapAsync(
        HookBackend backend,
        From deletion,
        From update,
        Reply reply,
        bool deletedFirst,
        int? idleAt
    )
    {
        var token = TestContext.Current.CancellationToken;
        using var database = new Database();
        var store = new InMemoryDataStore();
        var items = new HandwrittenRepositories.Memory<ItemEntity>(store);
        var carts = new HandwrittenRepositories.Memory<CartEntity>(store);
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

        var deleted = Item(RowState.Unchanged);
        var updated = Item(RowState.Unchanged);
        var parent = new CartEntity
        {
            CartId = 1,
            Label = "edited",
            Items = deletedFirst ? [deleted, updated] : [updated, deleted],
            RowState = RowState.Updated,
        };

        if (idleAt is { } index)
        {
            parent.Items.Insert(index, Item(RowState.Unchanged));
        }

        var last = new CartEntity
        {
            CartId = 2,
            Label = "edited",
            RowState = RowState.Updated,
        };
        var pending = new List<(EntityBaseCore At, Action Edit)>();
        Plan(deletion, updated, deleted.MarkRemoved);
        Plan(
            update,
            deleted,
            () =>
            {
                updated.Label = "new";
                updated.MarkUpdated();
            }
        );

        if (reply == Reply.Unmark)
        {
            pending.Add((updated, updated.MarkUnchanged));
        }

        var hook = new EditingHook(pending, reply == Reply.Skip ? updated : null);
        var hooks = new SaveHookRegistry().Add<EntityBaseCore>(hook);
        IRepositoryCore<CartEntity, int> repository = backend switch
        {
            HookBackend.AdoSqlite => database.Ado(hooks),
            HookBackend.EfCoreSqlite => database.Ef(hooks),
            HookBackend.InMemory => new HandwrittenRepositories.Memory<CartEntity>(store, hooks),
            _ => throw new InvalidOperationException($"流さない実装先 {backend}"),
        };
        int? count = null;
        string? refusal = null;

        try
        {
            count = (await repository.SaveAsync([parent, last], cancellationToken: token)).Count;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            refusal =
                ex.Message.Contains("instances", StringComparison.Ordinal) ? "断る"
                : ex.Message.Contains(" mark off ", StringComparison.Ordinal) ? "断る（印を外した）"
                : $"例外 {ex.GetType().Name}";
        }

        // 保存の前に断ったときは、フックがまだ呼ばれていない
        if (hook.HasPending && !(refusal is not null && !hook.WasCalled))
        {
            return "—";
        }

        var row =
            backend == HookBackend.InMemory
                ? (await items.GetAllAsync(token)).SingleOrDefault()?.Label
                : database.Rows().SingleOrDefault()?.Split('=')[1];

        if (refusal is not null)
        {
            return row == "old" ? refusal : $"{refusal}（DB は {row}）";
        }

        var written = 2 + (row == "old" ? 0 : 1);
        return (
                row is null ? "消す"
                : row == "new" ? "更新"
                : "書かない"
            )
            + (row is not null && deleted.IsRemoved ? "・削除の印は残る" : "")
            + (updated.IsUpdated ? "・更新の印は残る" : "")
            + (count == written ? "" : $"・件数 {count}");

        void Plan(From from, EntityBaseCore other, Action edit)
        {
            if (from == From.Start)
            {
                edit();
                return;
            }

            pending.Add(
                (
                    from switch
                    {
                        From.Parent => parent,
                        From.Other => other,
                        _ => last,
                    },
                    edit
                )
            );
        }
    }

    /// <summary>名指しした行の Before で、決めた手を 1 度だけ入れるフック</summary>
    private sealed class EditingHook(
        List<(EntityBaseCore At, Action Edit)> pending,
        EntityBaseCore? skipped
    ) : ISaveHook<EntityBaseCore>
    {
        private bool _hasSkipped = skipped is null;

        /// <summary>入れていない手が残っているか</summary>
        public bool HasPending => pending.Count > 0 || !_hasSkipped;

        /// <summary>フックが 1 度でも呼ばれたか</summary>
        public bool WasCalled { get; private set; }

        public Task<SaveHookDecision> BeforeSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            WasCalled = true;

            foreach (var edit in pending.Where(edit => ReferenceEquals(edit.At, entity)).ToList())
            {
                pending.Remove(edit);
                edit.Edit();
            }

            if (!ReferenceEquals(entity, skipped))
            {
                return Task.FromResult(SaveHookDecision.Proceed);
            }

            _hasSkipped = true;
            return Task.FromResult(SaveHookDecision.Skip("beside"));
        }

        public Task AfterSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => Task.CompletedTask;
    }
}
