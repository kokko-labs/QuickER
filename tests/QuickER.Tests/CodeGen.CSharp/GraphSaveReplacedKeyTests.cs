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

/// <summary>同じ主キーの行を消して足し直す保存で、足した行に付けた子の答えを、実装先と外部キーの規則ごとに固定するテストクラス</summary>
/// <remarks>
/// 子の外部キーの値は、消す行も足す行も同じなので、値の前後では「子が古い行から離れる」ことを表せない。子の扱いは DB の
/// 参照アクションが決める。SQL Server は <c>GraphSaveReplacedKeySqlServerRuntimeTests</c> が流す。
/// </remarks>
public sealed class GraphSaveReplacedKeyTests(ITestOutputHelper output)
{
    private static readonly HookBackend[] _backends =
    [
        HookBackend.AdoSqlite,
        HookBackend.Remote,
        HookBackend.InMemory,
        HookBackend.EfCoreSqlite,
    ];

    public static TheoryData<string, string, bool, bool> Cases { get; } =
        new(
            ReplacedKeyCase.All.Select(replaced =>
                (
                    $"{replaced.Rule}",
                    $"{replaced.Child}",
                    replaced.DeletedFirst,
                    replaced.RefersToParent
                )
            )
        );

    [Theory(
        DisplayName = "[保存の順] 同じ主キーの置き換えで、足した行に付けた子の答えは、外部キーの規則と実装先ごとに決まっている"
    )]
    [MemberData(nameof(Cases))]
    public async Task Save_AnswersChildrenOfReplacedParents(
        string rule,
        string child,
        bool deletedFirst,
        bool refersToParent
    )
    {
        var replaced = new ReplacedKeyCase(
            Enum.Parse<GridForeignKeyRule>(rule),
            Enum.Parse<RowState>(child),
            deletedFirst,
            refersToParent
        );
        var actual = new List<string>();
        using var log = SaveAnswerLog.Open(
            $"replaced-{rule}-{child}-{deletedFirst}{(refersToParent ? "-parent" : "")}"
        );

        foreach (var backend in _backends)
        {
            var answer = await SaveAsync(backend, replaced, TestContext.Current.CancellationToken);
            log.Write(() => ($"{backend}｜{replaced}", answer, "", ""));
            actual.Add(answer);
        }

        output.WriteLine(
            $"[new(GridForeignKeyRule.{rule}, RowState.{child}, {(deletedFirst ? "true" : "false")}, {(refersToParent ? "true" : "false")})] = new(\"{string.Join("\", \"", actual)}\"),"
        );
        var expected = ReplacedKeyAnswer.All.GetValueOrDefault(replaced);
        actual
            .Should()
            .Equal(expected?.Ado, expected?.Remote, expected?.InMemory, expected?.EfCore);
    }

    /// <summary>更新した子が消えるのに、成功と答える組の既知の失敗</summary>
    /// <remarks>
    /// 直した後は、断るか、子が書いた値で残るかのどちらかになる。変更の無い子が親と一緒に消えるのは DB の連鎖の働きなので、
    /// ここには入れない。
    /// </remarks>
    private static readonly KnownCaseLedger LostChildren = new(
        EngineIds.GeneratedRuntime,
        [
            .. from deletedFirst in new[] { false, true }
            select KnownCaseLedger.Case(
                LostChildId(nameof(ReplacedKeyAnswer.EfCore), deletedFirst),
                "成功と答えたのに、更新した子が消える（EF Core の置き換え）",
                GraphSaveRedesignSlices.EfCore,
                "2 件・子は Unchanged [1=new]"
            ),
        ]
    );

    private static string LostChildId(string backend, bool deletedFirst) =>
        $"lost-updated-child-{backend}-{GridForeignKeyRule.Cascade}-{(deletedFirst ? "deleted-first" : "added-first")}";

    [Fact(
        DisplayName = "[保存の順] 同じ主キーの置き換えに成功と答える保存は、足した行に付けた新しい子と更新した子を消さない"
    )]
    public void Answers_NeverLoseWrittenChildren()
    {
        var problems = new List<string>();

        foreach (var (replaced, answer) in ReplacedKeyAnswer.All)
        {
            foreach (
                var (backend, text) in new[]
                {
                    (nameof(answer.Ado), answer.Ado),
                    (nameof(answer.Remote), answer.Remote),
                    (nameof(answer.InMemory), answer.InMemory),
                    (nameof(answer.EfCore), answer.EfCore),
                }
            )
            {
                if (replaced.Child == RowState.Unchanged || !text.Contains(" 件・"))
                {
                    continue;
                }

                var id = replaced
                    is {
                        Rule: GridForeignKeyRule.Cascade,
                        Child: RowState.Updated,
                        RefersToParent: false
                    }
                    ? LostChildId(backend, replaced.DeletedFirst)
                    : $"{backend} {replaced}";
                LostChildren.Run(id, () => text.Should().Contain("5=written@1", id), problems);
            }
        }

        KnownCaseLedger.ThrowIfAny(problems);
    }

    [Fact(DisplayName = "[保存の順] 置き換えの子の答えの表は、流す組だけを持つ")]
    public void Answers_HaveNoUnusedRow() =>
        ReplacedKeyAnswer.All.Keys.Should().BeSubsetOf(ReplacedKeyCase.All);

    private static async Task<string> SaveAsync(
        HookBackend backend,
        ReplacedKeyCase replaced,
        CancellationToken cancellationToken
    )
    {
        using var database = new Database(replaced);
        var store = new InMemoryDataStore();
        await SeedAsync(store, replaced, cancellationToken);
        var child = replaced.NewChild();
        var roots = replaced.Roots(child);
        string answer;

        try
        {
            var result = backend switch
            {
                HookBackend.AdoSqlite => await database
                    .Ado()
                    .SaveAsync(roots, cancellationToken: cancellationToken),
                HookBackend.Remote => await HandwrittenRemote.SaveAsync(
                    database.Ado(),
                    roots,
                    cancellationToken
                ),
                HookBackend.InMemory => await new HandwrittenRepositories.Memory<CartEntity>(
                    store
                ).SaveAsync(roots, cancellationToken: cancellationToken),
                HookBackend.EfCoreSqlite => await database
                    .Ef()
                    .SaveAsync(roots, cancellationToken: cancellationToken),
                _ => throw new InvalidOperationException($"流さない実装先 {backend}"),
            };
            answer = $"{result.Count} 件・子は {child.RowState}";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            answer = Database.Answer(ex);
        }

        var rows =
            backend == HookBackend.InMemory
                ? await RowsAsync(store, cancellationToken)
                : database.Rows();
        return $"{answer} [{string.Join(' ', rows)}]";
    }

    private static async Task SeedAsync(
        InMemoryDataStore store,
        ReplacedKeyCase replaced,
        CancellationToken cancellationToken
    )
    {
        await new HandwrittenRepositories.Memory<CartEntity>(store).InsertAsync(
            new CartEntity
            {
                CartId = 1,
                Label = "old",
                RowState = RowState.Added,
            },
            cancellationToken
        );

        if (replaced.IsChildStored)
        {
            await new HandwrittenRepositories.Memory<ItemEntity>(store).InsertAsync(
                new ItemEntity
                {
                    ItemId = 5,
                    CartId = 1,
                    Label = "stored",
                    RowState = RowState.Added,
                },
                cancellationToken
            );
        }
    }

    private static async Task<IReadOnlyList<string>> RowsAsync(
        InMemoryDataStore store,
        CancellationToken cancellationToken
    )
    {
        var carts = await new HandwrittenRepositories.Memory<CartEntity>(store).GetAllAsync(
            cancellationToken
        );
        var items = await new HandwrittenRepositories.Memory<ItemEntity>(store).GetAllAsync(
            cancellationToken
        );
        return
        [
            .. carts.Select(row => $"{row.CartId}={row.Label}"),
            .. items.Select(row => $"{row.ItemId}={row.Label}@{row.CartId?.ToString() ?? "-"}"),
        ];
    }

    private sealed class Database : GridDatabase
    {
        private readonly bool _cascades;

        public Database(ReplacedKeyCase replaced)
            : base(
                "CREATE TABLE carts (cart_id INTEGER PRIMARY KEY, label TEXT NOT NULL); "
                    + "CREATE TABLE items (item_id INTEGER PRIMARY KEY, "
                    + $"cart_id INTEGER REFERENCES carts (cart_id) {GridForeignKeyRules.ActionOf(replaced.Rule)}, label TEXT NOT NULL)"
            )
        {
            _cascades = replaced.Rule == GridForeignKeyRule.Cascade;
            Execute(replaced.SeedSql);
        }

        public HandwrittenRepositories.Ado<CartEntity> Ado() =>
            new(new SqlConnectionFactory(ConnectionString));

        public IRepositoryCore<CartEntity, int> Ef() =>
            _cascades
                ? new HandwrittenRepositories.Ef<CartEntity, ReplacedKeyContext<GridCascadeRule>>(
                    ConnectionString
                )
                : new HandwrittenRepositories.Ef<CartEntity, ReplacedKeyContext<GridClientRule>>(
                    ConnectionString
                );

        public IReadOnlyList<string> Rows() =>
            Query(
                "SELECT cart_id || '=' || label FROM carts UNION ALL SELECT item_id || '=' || label || '@' || COALESCE(cart_id, '-') FROM items",
                reader => reader.GetString(0)
            );

        public static string Answer(Exception thrown) =>
            thrown switch
            {
                SaveConflictException conflict => $"conflict-{conflict.Reason}",
                RemoteRepositoryException remote => $"remote-{(int?)remote.StatusCode}",
                _ => AnswerOf(thrown),
            };
    }
}
