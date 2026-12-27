using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QuickER.Runtime;
using QuickER.Runtime.AspNetCore;
using QuickER.Runtime.InMemory;
using QuickER.Runtime.Sqlite;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>フックの網の実装先</summary>
internal enum HookBackend
{
    AdoSqlite,
    InMemory,
    EfCoreSqlite,

    /// <summary>サーバーが QuickER 版 SQLite で保存するリモート</summary>
    Remote,

    /// <summary>サーバーがインメモリで保存するリモート</summary>
    RemoteInMemory,
}

/// <summary>親（子の型ごとに 1 つの型になる）</summary>
[Table("parents")]
[UniqueConstraint(nameof(Code), Name = "UQ_parents_code")]
internal sealed class HookParent<TChild> : EntityBaseCore
    where TChild : HookChild, new()
{
    [Key]
    [Column("parent_id")]
    public int ParentId { get; set; }

    [Column("code")]
    public string Code { get; set; } = "";

    [NavigationReference("parents", "parent_id", "children", "parent_id", true, true, false)]
    public ICollection<TChild> Children { get; set; } = [];
}

/// <summary>子の共通の部分（外部キーの NULL の可否と等しさは、派生の型が決める）</summary>
internal abstract class HookChild : EntityBaseCore
{
    [Key]
    [Column("child_id")]
    public int ChildId { get; set; }

    [Column("code")]
    public string Code { get; set; } = "";

    public abstract int? GetParent();

    public abstract void SetParent(int? value);
}

/// <summary>NOT NULL の外部キーを持つ子</summary>
[Table("children")]
[UniqueConstraint(nameof(Code), Name = "UQ_children_code")]
internal class RequiredChild : HookChild
{
    [Column("parent_id")]
    public int ParentId { get; set; }

    public override int? GetParent() => ParentId;

    public override void SetParent(int? value) => ParentId = value ?? 0;
}

/// <summary>NULL を持てる外部キーを持つ子</summary>
[Table("children")]
[UniqueConstraint(nameof(Code), Name = "UQ_children_code")]
internal class OptionalChild : HookChild
{
    [Column("parent_id")]
    public int? ParentId { get; set; }

    public override int? GetParent() => ParentId;

    public override void SetParent(int? value) => ParentId = value;
}

/// <summary>等しさを主キーで決める、NOT NULL の外部キーを持つ子</summary>
[Table("children")]
[UniqueConstraint(nameof(Code), Name = "UQ_children_code")]
internal sealed class RequiredChildByKey : RequiredChild
{
    public override bool Equals(object? obj) =>
        obj is RequiredChildByKey other && other.ChildId == ChildId;

    public override int GetHashCode() => ChildId;
}

/// <summary>等しさを主キーで決める、NULL を持てる外部キーを持つ子</summary>
[Table("children")]
[UniqueConstraint(nameof(Code), Name = "UQ_children_code")]
internal sealed class OptionalChildByKey : OptionalChild
{
    public override bool Equals(object? obj) =>
        obj is OptionalChildByKey other && other.ChildId == ChildId;

    public override int GetHashCode() => ChildId;
}

/// <summary>1 回の保存の答えと、その後の様子</summary>
/// <param name="Answer">答えの種類</param>
/// <param name="Count">書いた行の数（失敗なら -1）</param>
/// <param name="Stored">DB の行</param>
/// <param name="Graph">グラフの行（値・操作・並び）</param>
/// <param name="Stale">変更なしなのに、DB と値が違う行の数</param>
internal sealed record HookSave(string Answer, int Count, string Stored, string Graph, int Stale)
{
    public const string Accepted = "accepted";
    public const string ForeignKey = "foreign-key";
    public const string Rejected = "rejected";

    /// <summary>飛ばした操作（呼んだ順）</summary>
    public string Skipped { get; init; } = "";

    /// <summary>保存の前の DB の行（足す行の形を持つ組だけが控える）</summary>
    public string StoredBefore { get; init; } = "";

    public bool IsAccepted => Answer == Accepted;

    public override string ToString() =>
        $"{Answer} {Count} [{Stored}] <{Graph}>{(Skipped.Length == 0 ? "" : $" 飛ばした {Skipped}")}";
}

/// <summary>フックの網を保存する世界（子の型と外部キーの規則ごとに 1 つ作る）</summary>
internal abstract class HookWorld : IAsyncDisposable
{
    /// <summary>グラフに無い保存済みの親と子のキー</summary>
    public const int OtherParent = 9;
    public const int OtherChild = 99;

    /// <summary>手が足す子と、手が入れるどの行も持たないキー</summary>
    public const int NewChild = 50;
    protected const int FreeKey = 70;

    /// <summary>形に合う世界を作る（子の並びの型は組が決めるので、世界は分けない）</summary>
    public static HookWorld Create(HookShape shape) =>
        (shape.Optional, shape.KeyEquality) switch
        {
            (false, false) => new HookWorld<RequiredChild>(shape),
            (false, true) => new HookWorld<RequiredChildByKey>(shape),
            (true, false) => new HookWorld<OptionalChild>(shape),
            (true, true) => new HookWorld<OptionalChildByKey>(shape),
        };

    /// <summary>行を入れ直し、手を時点に入れて <paramref name="saves"/> 回続けて保存する</summary>
    /// <param name="backend">実装先</param>
    /// <param name="hookCase">組</param>
    /// <param name="saves">保存の回数</param>
    /// <param name="handBefore">手をフックでなく、この番号（0 から）の保存の前にフックの外で入れる（null は組の時点のまま）</param>
    /// <param name="cancellationToken">取り消し</param>
    public abstract Task<IReadOnlyList<HookSave>> RunAsync(
        HookBackend backend,
        HookCase hookCase,
        int saves,
        int? handBefore,
        CancellationToken cancellationToken
    );

    public abstract ValueTask DisposeAsync();
}

/// <summary>子の型を決めた世界</summary>
internal sealed class HookWorld<TChild> : HookWorld
    where TChild : HookChild, new()
{
    private readonly string _connectionString =
        $"Data Source=hooks-{Guid.NewGuid():N};Mode=Memory;Cache=Shared;Foreign Keys=True";

    private readonly SqliteConnection _kept;
    private readonly HookShape _shape;
    private readonly HttpClient _client = new();
    private WebApplication? _server;

    /// <summary>今の保存の手（サーバーの Repository も読む）</summary>
    private Intervention _intervention = Intervention.None;

    /// <summary>今の組の、足す行の形（無ければ、フックは手を入れる 1 つだけ）</summary>
    private HookAddedRow? _added;

    /// <summary>サーバーがインメモリで保存するときのストア（無ければ SQLite で保存する）</summary>
    private InMemoryDataStore? _serverStore;

    public HookWorld(HookShape shape)
    {
        _shape = shape;
        _kept = new SqliteConnection(_connectionString);
        _kept.Open();
        Execute(
            "CREATE TABLE parents (parent_id INTEGER PRIMARY KEY, code TEXT NOT NULL UNIQUE); "
                + $"CREATE TABLE children (child_id INTEGER PRIMARY KEY, parent_id INTEGER {(shape.Optional ? "" : "NOT NULL")} "
                + $"REFERENCES parents (parent_id) ON DELETE {(shape.Cascade ? "CASCADE" : "NO ACTION")}, code TEXT NOT NULL UNIQUE)"
        );
    }

    public override async ValueTask DisposeAsync()
    {
        _client.Dispose();

        if (_server is not null)
        {
            await _server.DisposeAsync();
        }

        SqliteConnection.ClearPool(_kept);
        await _kept.DisposeAsync();
    }

    public override async Task<IReadOnlyList<HookSave>> RunAsync(
        HookBackend backend,
        HookCase hookCase,
        int saves,
        int? handBefore,
        CancellationToken cancellationToken
    )
    {
        var graph = new Graph(hookCase);
        var store = new InMemoryDataStore();
        var target = backend is HookBackend.InMemory or HookBackend.RemoteInMemory ? store : null;
        _serverStore = backend == HookBackend.RemoteInMemory ? store : null;
        _added = hookCase.Added;
        await SeedAsync(graph.Stored, target, cancellationToken);
        var stored = _added is null
            ? ""
            : string.Join(' ', await StoredAsync(target, cancellationToken));
        var results = new List<HookSave>();

        for (var index = 0; index < saves; index++)
        {
            var byHand = index == (handBefore ?? (hookCase.Timing == HookTiming.ByHand ? 0 : -1));

            if (byHand)
            {
                graph.ApplyByHand();
            }

            _intervention =
                index == 0 && handBefore is null && hookCase.Timing != HookTiming.ByHand
                    ? new Intervention(hookCase)
                    : Intervention.None;
            var repository = await RepositoryAsync(backend, store, cancellationToken);
            string answer;
            var count = -1;
            var skipped = "";

            if (index > 0)
            {
                graph.DropDeletedRoots();
            }

            try
            {
                var result = await repository.SaveAsync(
                    graph.Roots,
                    _added is { RequiresAll: true }
                        ? new SaveOptions { RequireAllOperations = true }
                        : null,
                    cancellationToken
                );
                count = result.Count;
                skipped = string.Join(
                    ' ',
                    result.Skipped.Select(row => $"{Text(row.Entity)}/{row.Operation}/{row.Reason}")
                );
                graph.NoteDeleted(result);
                answer = HookSave.Accepted;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                answer = AnswerOf(ex);
            }

            var rows = await StoredAsync(target, cancellationToken);
            results.Add(
                new HookSave(
                    answer,
                    count,
                    string.Join(' ', rows),
                    graph.Describe(),
                    graph.CountStale(rows)
                )
                {
                    Skipped = skipped,
                    StoredBefore = stored,
                }
            );
            stored = string.Join(' ', rows);
        }

        return results;
    }

    private static string AnswerOf(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                case SqliteException { SqliteExtendedErrorCode: 2067 or 1555 }:
                    return "unique";
                case SqliteException { SqliteExtendedErrorCode: 787 }:
                    return HookSave.ForeignKey;
                case SaveOperationRejectedException:
                    return HookSave.Rejected;
                case SaveConflictException conflict:
                    return $"conflict-{conflict.Reason}";
                case InvalidOperationException when Says("circular dependency"):
                    return GridWorld.Circular;
                case InvalidOperationException
                    when Says("violates the UNIQUE constraint") || Says("already exists"):
                    return "unique";
            }

            bool Says(string text) => current.Message.Contains(text, StringComparison.Ordinal);
        }

        return exception switch
        {
            InvalidOperationException
                when exception.Message.StartsWith(
                    "The graph cannot be saved",
                    StringComparison.Ordinal
                ) => "refused-graph",
            RemoteRepositoryException remote => $"remote-{(int?)remote.StatusCode}",
            _ => $"{exception.GetType().Name}: {exception.Message.Split('\n')[0].Trim()}",
        };
    }

    private async Task<IRemoteRepositoryCore<HookParent<TChild>, int>> RepositoryAsync(
        HookBackend backend,
        InMemoryDataStore store,
        CancellationToken cancellationToken
    )
    {
        switch (backend)
        {
            case HookBackend.AdoSqlite:
                return AdoRepository();
            case HookBackend.InMemory:
                return MemoryRepository(store);
            case HookBackend.EfCoreSqlite when _shape.Cascade:
                return new Capturing(
                    new HandwrittenRepositories.Ef<HookParent<TChild>, Context<GridCascadeRule>>(
                        _connectionString,
                        Hooks()
                    ),
                    this
                );
            case HookBackend.EfCoreSqlite:
                return new Capturing(
                    new HandwrittenRepositories.Ef<HookParent<TChild>, Context<GridClientRule>>(
                        _connectionString,
                        Hooks()
                    ),
                    this
                );
            case HookBackend.Remote or HookBackend.RemoteInMemory:
                await EnsureServerAsync(cancellationToken);
                return new RemoteRepository(_client);
            default:
                throw new InvalidOperationException($"知らない実装先 {backend}");
        }
    }

    private Capturing AdoRepository() =>
        new(
            new HandwrittenRepositories.Ado<HookParent<TChild>>(
                new SqlConnectionFactory(_connectionString),
                Hooks()
            ),
            this
        );

    private Capturing MemoryRepository(InMemoryDataStore store) =>
        new(new HandwrittenRepositories.Memory<HookParent<TChild>>(store, Hooks()), this);

    private SaveHookRegistry Hooks()
    {
        ISaveHook<EntityBaseCore>[] hooks = _added switch
        {
            null => [new Hook(this)],
            { AnswersFirst: true } => [new AnsweringHook(_added), new Hook(this)],
            _ => [new Hook(this), new AnsweringHook(_added)],
        };

        return hooks.Aggregate(
            new SaveHookRegistry(),
            (registry, hook) => registry.Add<EntityBaseCore>(hook)
        );
    }

    private async Task EnsureServerAsync(CancellationToken cancellationToken)
    {
        if (_server is not null)
        {
            return;
        }

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddScoped(_ =>
            _serverStore is { } store ? MemoryRepository(store) : AdoRepository()
        );
        _server = builder.Build();
        RemoteServerEngine.MapCrud<HookParent<TChild>, int, Capturing>(
            _server.MapGroup(RemotePaths.DefaultPrefix),
            RemoteRepository.Route
        );
        await _server.StartAsync(cancellationToken);
        _client.BaseAddress = new Uri($"{_server.Urls.First()}{RemotePaths.DefaultPrefix}/");
    }

    private void Execute(string sql)
    {
        using var command = _kept.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private async Task SeedAsync(
        IReadOnlyList<EntityBaseCore> rows,
        InMemoryDataStore? store,
        CancellationToken cancellationToken
    )
    {
        if (store is null)
        {
            Execute("DELETE FROM children; DELETE FROM parents");
        }

        foreach (var row in rows.OrderBy(row => row is TChild))
        {
            switch (row)
            {
                case HookParent<TChild> parent when store is not null:
                    await new HandwrittenRepositories.Memory<HookParent<TChild>>(store).InsertAsync(
                        parent,
                        cancellationToken
                    );
                    break;
                case TChild child when store is not null:
                    await new HandwrittenRepositories.Memory<TChild>(store).InsertAsync(
                        child,
                        cancellationToken
                    );
                    break;
                case HookParent<TChild> parent:
                    Execute(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"INSERT INTO parents VALUES ({parent.ParentId}, '{parent.Code}')"
                        )
                    );
                    break;
                case TChild child:
                    Execute(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"INSERT INTO children VALUES ({child.ChildId}, {child.GetParent()}, '{child.Code}')"
                        )
                    );
                    break;
            }
        }
    }

    private async Task<IReadOnlyList<string>> StoredAsync(
        InMemoryDataStore? store,
        CancellationToken cancellationToken
    )
    {
        if (store is not null)
        {
            var parents = await new HandwrittenRepositories.Memory<HookParent<TChild>>(
                store
            ).GetAllAsync(cancellationToken);
            var children = await new HandwrittenRepositories.Memory<TChild>(store).GetAllAsync(
                cancellationToken
            );
            return
            [
                .. parents.OrderBy(row => row.ParentId).Select(Text),
                .. children.OrderBy(row => row.ChildId).Select(Text),
            ];
        }

        var rows = new List<string>();
        using var command = _kept.CreateCommand();
        command.CommandText =
            "SELECT 'p' || parent_id || '=' || code FROM (SELECT * FROM parents ORDER BY parent_id) UNION ALL "
            + "SELECT 'c' || child_id || '=' || code || '@' || COALESCE(parent_id, '-') FROM (SELECT * FROM children ORDER BY child_id)";
        using var reader = command.ExecuteReader();

        while (reader.Read())
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }

    /// <summary>行の値（DB の行と同じ書き方）</summary>
    private static string Text(EntityBaseCore row) =>
        row switch
        {
            HookParent<TChild> parent => string.Create(
                CultureInfo.InvariantCulture,
                $"p{parent.ParentId}={parent.Code}"
            ),
            TChild child => string.Create(
                CultureInfo.InvariantCulture,
                $"c{child.ChildId}={child.Code}@{child.GetParent()?.ToString(CultureInfo.InvariantCulture) ?? "-"}"
            ),
            _ => throw new InvalidOperationException($"知らない行 {row.GetType()}"),
        };

    /// <summary>組の行を並べたグラフ</summary>
    private sealed class Graph
    {
        private readonly HookCase _case;
        private readonly EntityBaseCore _target;
        private readonly HashSet<EntityBaseCore> _deleted = new(ReferenceEqualityComparer.Instance);

        public Graph(HookCase hookCase)
        {
            _case = hookCase;
            var (first, second) = (Root(1, RowState.Unchanged), Root(2, RowState.Unchanged));
            var hook = SaveHookGrid.StateOf(hookCase.Operation);
            var target = hookCase.Target;
            List<TChild> children = [];

            switch (hookCase.Place)
            {
                case HookPlace.SelfRoot:
                    first = Root(1, target);
                    break;
                case HookPlace.SelfChild:
                    children = [Child(11, 1, target)];
                    break;
                case HookPlace.Parent:
                    first = Root(1, target);
                    children = [Child(11, 1, hook)];
                    break;
                case HookPlace.Child:
                    first = Root(1, hook);
                    children = [Child(11, 1, target)];
                    break;
                case HookPlace.EarlierSibling:
                    children = [Child(11, 1, target), Child(12, 1, hook)];
                    break;
                case HookPlace.LaterSibling:
                    children = [Child(11, 1, hook), Child(12, 1, target)];
                    break;
                case HookPlace.EarlierRoot:
                    (first, second) = (Root(1, target), Root(2, hook));
                    break;
                case HookPlace.LaterRoot:
                    (first, second) = (Root(1, hook), Root(2, target));
                    break;
            }

            var targetRoot = hookCase.Place == HookPlace.LaterRoot ? second : first;
            List<HookParent<TChild>> roots = [first, second];
            var others = new List<EntityBaseCore>
            {
                new HookParent<TChild> { ParentId = OtherParent, Code = "other" },
                NewRow(OtherChild, OtherParent, "other"),
            };
            var ahead =
                hookCase.Neighbour
                is HookNeighbour.TakesCodeAhead
                    or HookNeighbour.TakesKeyAhead
                    or HookNeighbour.ChildMovesAhead;

            switch (hookCase.Neighbour)
            {
                case HookNeighbour.TakesCodeAhead
                or HookNeighbour.TakesCodeBehind when hookCase.TargetIsRoot:
                    var taker = Root(3, RowState.Added);
                    taker.Code = StoredCode(targetRoot.ParentId);
                    roots.Insert(ahead ? 0 : roots.Count, taker);
                    break;
                case HookNeighbour.TakesCodeAhead or HookNeighbour.TakesCodeBehind:
                case HookNeighbour.TakesKeyAhead or HookNeighbour.TakesKeyBehind:
                    var replaced = children[TargetIndex(hookCase)];
                    var takesKey =
                        hookCase.Neighbour
                        is HookNeighbour.TakesKeyAhead
                            or HookNeighbour.TakesKeyBehind;
                    var replacement = NewRow(
                        takesKey ? replaced.ChildId : 13,
                        1,
                        StoredCode(replaced.ChildId)
                    );
                    replacement.RowState = RowState.Added;
                    children.Insert(ahead ? 0 : children.Count, replacement);
                    break;
                case HookNeighbour.ChildMovesAhead or HookNeighbour.ChildMovesBehind:
                    var taking = Root(3, RowState.Unchanged);
                    taking.Children = Collection([Child(31, 3, RowState.Updated)]);
                    others.Add(NewRow(31, targetRoot.ParentId, StoredCode(31)));
                    others.Add(new HookParent<TChild> { ParentId = 3, Code = StoredCode(3) });
                    roots.Insert(ahead ? 0 : roots.Count, taking);
                    break;
            }

            first.Children = Collection(children);
            Roots = roots;
            _target = Locate(hookCase, roots, ofTarget: true);
            var movedIn = first.IsAdded;
            Stored =
            [
                .. others,
                .. roots
                    .Where(root => !root.IsAdded && root.ParentId != 3)
                    .Select(root => new HookParent<TChild>
                    {
                        ParentId = root.ParentId,
                        Code = StoredCode(root.ParentId),
                    }),
                // 新しい親の下にある保存済みの子は、グラフに無い親の下から移ってくる
                .. children
                    .Where(child => !child.IsAdded)
                    .Select(child =>
                        NewRow(child.ChildId, movedIn ? OtherParent : 1, StoredCode(child.ChildId))
                    ),
            ];
        }

        public List<HookParent<TChild>> Roots { get; }

        /// <summary>保存の前の DB の行</summary>
        public IReadOnlyList<EntityBaseCore> Stored { get; }

        /// <summary>保存が消した根を、次に渡す根から外す（消した根は、保存の後も Removed のまま呼び出し側に残る）</summary>
        public void DropDeletedRoots() => Roots.RemoveAll(_deleted.Contains);

        /// <summary>保存の後に、保存が消した行を覚える</summary>
        public void NoteDeleted(SaveResult result) => _deleted.UnionWith(result.Deleted);

        /// <summary>手を、組み立てたときの先の行へ入れる（保存がコレクションから外した後でも同じ行に入れる）</summary>
        public void ApplyByHand() => Apply(_case, _target);

        /// <summary>手を、サーバー側の写しも含むグラフの先の行へ入れる</summary>
        public static void Apply(HookCase hookCase, IReadOnlyList<HookParent<TChild>> roots) =>
            Apply(hookCase, Locate(hookCase, roots, ofTarget: true));

        /// <summary>手を入れる先の行か、フックが当たる行（並びで引くので、サーバー側の写しにも使える）</summary>
        public static EntityBaseCore Locate(
            HookCase hookCase,
            IReadOnlyList<HookParent<TChild>> roots,
            bool ofTarget
        )
        {
            var shiftsRoots =
                hookCase.Neighbour == HookNeighbour.ChildMovesAhead
                || (hookCase.Neighbour == HookNeighbour.TakesCodeAhead && hookCase.TargetIsRoot);
            var shiftsChildren =
                hookCase.Neighbour == HookNeighbour.TakesKeyAhead
                || (hookCase.Neighbour == HookNeighbour.TakesCodeAhead && !hookCase.TargetIsRoot);
            var root = shiftsRoots ? 1 : 0;
            var child = shiftsChildren ? 1 : 0;
            return hookCase.Place switch
            {
                HookPlace.SelfRoot => roots[root],
                HookPlace.SelfChild => ChildAt(child),
                HookPlace.Parent => ofTarget ? roots[root] : ChildAt(child),
                HookPlace.Child => ofTarget ? ChildAt(child) : roots[root],
                HookPlace.EarlierSibling => ChildAt(ofTarget ? child : child + 1),
                HookPlace.LaterSibling => ChildAt(ofTarget ? child + 1 : child),
                HookPlace.EarlierRoot => roots[ofTarget ? root : root + 1],
                HookPlace.LaterRoot => roots[ofTarget ? root + 1 : root],
                _ => throw new InvalidOperationException($"知らない場所 {hookCase.Place}"),
            };

            TChild ChildAt(int index) => roots[root].Children.ElementAt(index);
        }

        private static void Apply(HookCase hookCase, EntityBaseCore row)
        {
            switch (hookCase.Move)
            {
                case HookMove.Remove:
                    row.MarkRemoved();
                    break;
                case HookMove.AddChild:
                    var parent = (HookParent<TChild>)row;
                    var added = AddedRow(hookCase.Added, parent);

                    if (hookCase.Shape.Array)
                    {
                        parent.Children = parent.Children.Append(added).ToArray();
                    }
                    else
                    {
                        parent.Children.Add(added);
                    }

                    break;
                case HookMove.RekeyToFree:
                    Rekey(FreeKey, FreeKey);
                    break;
                case HookMove.RekeyToOther:
                    Rekey(OtherParent, OtherChild);
                    break;
                case HookMove.EditMarked:
                    Edit();
                    row.MarkUpdated();
                    break;
                case HookMove.Edit:
                    Edit();
                    break;
                default:
                    throw new InvalidOperationException($"知らない手 {hookCase.Move}");
            }

            void Rekey(int parentKey, int childKey)
            {
                if (row is HookParent<TChild> parent)
                {
                    parent.ParentId = parentKey;
                }
                else
                {
                    ((TChild)row).ChildId = childKey;
                }
            }

            void Edit()
            {
                if (row is HookParent<TChild> parent)
                {
                    parent.Code = "edited";
                }
                else
                {
                    ((TChild)row).Code = "edited";
                }
            }
        }

        /// <summary>手が足す行（形を持たない組は、外部キーを入れていない新しい子）</summary>
        private static TChild AddedRow(HookAddedRow? form, HookParent<TChild> parent)
        {
            var row = form?.State switch
            {
                null => NewRow(NewChild, null, "new"),
                RowState.Added => NewRow(NewChild, parent.ParentId, "new"),
                RowState.Updated => NewRow(OtherChild, parent.ParentId, "edited"),
                RowState.Removed => NewRow(OtherChild, parent.ParentId, "other"),
                _ => throw new InvalidOperationException($"足さない印 {form}"),
            };
            row.RowState = form?.State ?? RowState.Added;
            return row;
        }

        /// <summary>グラフの行を、並びと操作つきで書く</summary>
        public string Describe() =>
            string.Join(' ', Rows().Select(row => $"{Text(row)}/{row.RowState}"));

        /// <summary>変更なしなのに、DB に同じ値の行が無い行を数える</summary>
        public int CountStale(IReadOnlyList<string> stored) =>
            Rows().Count(row => row.RowState == RowState.Unchanged && !stored.Contains(Text(row)));

        private IEnumerable<EntityBaseCore> Rows() =>
            Roots.SelectMany(root => root.Children.Prepend<EntityBaseCore>(root));

        private ICollection<TChild> Collection(List<TChild> children) =>
            _case.Shape.Array ? children.ToArray() : children;

        private static int TargetIndex(HookCase hookCase) =>
            hookCase.Place == HookPlace.LaterSibling ? 1 : 0;

        private static HookParent<TChild> Root(int key, RowState state) =>
            new()
            {
                ParentId = key,
                Code = state is RowState.Added or RowState.Updated ? $"w{key}" : StoredCode(key),
                RowState = state,
            };

        private static TChild Child(int key, int parent, RowState state)
        {
            var child = NewRow(
                key,
                parent,
                state is RowState.Added or RowState.Updated ? $"w{key}" : StoredCode(key)
            );
            child.RowState = state;
            return child;
        }

        private static TChild NewRow(int key, int? parent, string code)
        {
            var child = new TChild { ChildId = key, Code = code };
            child.SetParent(parent);
            return child;
        }

        private static string StoredCode(int key) => $"s{key}";
    }

    /// <summary>1 回の保存に入れる手（組が無ければ何もしない）</summary>
    private sealed class Intervention(HookCase? hookCase)
    {
        public static Intervention None { get; } = new(null);

        private IReadOnlyList<HookParent<TChild>> _roots = [];
        private EntityBaseCore? _hooked;
        private bool _done;

        /// <summary>保存が受け取った根を覚える（フックは、受け取った行からほかの根へ辿れない）</summary>
        public void Begin(IReadOnlyList<HookParent<TChild>> roots)
        {
            _roots = roots;
            _hooked = hookCase is null ? null : Graph.Locate(hookCase, roots, ofTarget: false);
        }

        public void Run(HookTiming timing, EntityBaseCore row)
        {
            if (
                _done
                || hookCase is null
                || hookCase.Timing != timing
                || !ReferenceEquals(row, _hooked)
            )
            {
                return;
            }

            _done = true;
            Graph.Apply(hookCase, _roots);
        }
    }

    private sealed class Hook(HookWorld<TChild> world) : ISaveHook<EntityBaseCore>
    {
        public Task<SaveHookDecision> BeforeSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            world._intervention.Run(HookTiming.Before, entity);
            return Task.FromResult(SaveHookDecision.Proceed);
        }

        public Task AfterSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            world._intervention.Run(HookTiming.After, entity);
            return Task.CompletedTask;
        }
    }

    /// <summary>足した行にだけ、組の決めた答えを返すフック（どの保存でも同じ答えを返す）</summary>
    private sealed class AnsweringHook(HookAddedRow added) : ISaveHook<EntityBaseCore>
    {
        public Task<SaveHookDecision> BeforeSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            entity is TChild { ChildId: NewChild or OtherChild }
                ? added.Answer switch
                {
                    HookAnswer.Proceed => Task.FromResult(SaveHookDecision.Proceed),
                    HookAnswer.Skip => Task.FromResult(
                        SaveHookDecision.Skip(HookAddedRow.SkipReason)
                    ),
                    HookAnswer.Throw => throw new TimeoutException("the hook failed"),
                    _ => throw new InvalidOperationException($"知らない答え {added.Answer}"),
                }
                : Task.FromResult(SaveHookDecision.Proceed);

        public Task AfterSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => Task.CompletedTask;
    }

    /// <summary>保存の受け取った根を手へ渡してから、元の Repository で保存する</summary>
    private sealed class Capturing(
        IRemoteRepositoryCore<HookParent<TChild>, int> inner,
        HookWorld<TChild> world
    ) : IRemoteRepositoryCore<HookParent<TChild>, int>
    {
        public Task<SaveResult> SaveAsync(
            HookParent<TChild> entity,
            SaveOptions? options = null,
            CancellationToken cancellationToken = default
        ) => SaveAsync([entity], options, cancellationToken);

        public Task<SaveResult> SaveAsync(
            IEnumerable<HookParent<TChild>> entities,
            SaveOptions? options = null,
            CancellationToken cancellationToken = default
        )
        {
            var roots = entities.ToList();
            world._intervention.Begin(roots);
            return inner.SaveAsync(roots, options, cancellationToken);
        }

        public Task<HookParent<TChild>?> GetByIdAsync(
            int id,
            CancellationToken cancellationToken = default
        ) => inner.GetByIdAsync(id, cancellationToken);

        public Task<IReadOnlyList<HookParent<TChild>>> GetAllAsync(
            CancellationToken cancellationToken = default
        ) => inner.GetAllAsync(cancellationToken);

        public Task InsertAsync(
            HookParent<TChild> entity,
            CancellationToken cancellationToken = default
        ) => inner.InsertAsync(entity, cancellationToken);

        public Task<bool> UpdateAsync(
            HookParent<TChild> entity,
            ConcurrencyMode mode = ConcurrencyMode.Optimistic,
            CancellationToken cancellationToken = default
        ) => inner.UpdateAsync(entity, mode, cancellationToken);

        public Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default) =>
            inner.DeleteAsync(id, cancellationToken);

        public Task<IReadOnlyList<UniquenessViolation>> CheckUniquenessAsync(
            HookParent<TChild> entity,
            CancellationToken cancellationToken = default
        ) => inner.CheckUniquenessAsync(entity, cancellationToken);

        public Task<IReadOnlyList<ForeignKeyReference>> CheckReferencesAsync(
            HookParent<TChild> entity,
            CancellationToken cancellationToken = default
        ) => inner.CheckReferencesAsync(entity, cancellationToken);
    }

    private sealed class RemoteRepository(HttpClient client)
        : HttpRemoteRepositoryCore<HookParent<TChild>, int>(client, Route)
    {
        public const string Route = "Parent";
    }

    /// <summary>文脈（モデルは文脈の型ごとに控えられるので、設定ごとに型を分ける）</summary>
    private sealed class Context<TRule>(DbContextOptions<Context<TRule>> options)
        : DbContext(options)
        where TRule : IGridDeleteRule
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var parent = HandwrittenRepositories.Plain(modelBuilder.Entity<HookParent<TChild>>());
            parent.Property(row => row.ParentId).ValueGeneratedNever();
            parent
                .HasMany(row => row.Children)
                .WithOne()
                .HasForeignKey("ParentId")
                .OnDelete(TRule.Behavior);
            HandwrittenRepositories
                .Plain(modelBuilder.Entity<TChild>())
                .Property(row => row.ChildId)
                .ValueGeneratedNever();
        }
    }
}
