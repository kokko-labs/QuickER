using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の操作の列の製品の世界（フィクスチャごとのアダプタ）</summary>
/// <remarks>
/// アダプタは製品の公開の操作だけを呼び、観測を返す。判定はしない（期待は判定役が決める）。
/// </remarks>
internal interface IEditModelOpWorld
{
    /// <summary>手を対象へ加える</summary>
    /// <param name="step">手と、判定役が決めた値</param>
    void Apply(EmStep step);

    /// <summary>保存用に組み立てる（<c>includeRemoved: true</c>）</summary>
    /// <returns>組み立てた根の実体</returns>
    object BuildForSave();

    /// <summary>表示用に組み立てる（<c>includeRemoved: false</c>。実体は捨てる）</summary>
    void BuildForDisplay();

    /// <summary>根の実体のグラフを Repository で保存する</summary>
    /// <param name="graph">組み立てた根の実体</param>
    Task SaveAsync(object graph);

    /// <summary>
    /// 根の実体のグラフを、書く行ごとの Before フックが <see cref="EmInjectedSaveFailure"/> を投げる Repository で保存する
    /// （書く行があれば必ず投げる。書く行が無ければ何も書かずに終わる）
    /// </summary>
    /// <param name="graph">組み立てた根の実体</param>
    Task SaveFailingAsync(object graph);

    /// <summary>組み立てた根の実体のグラフで、削除（Removed）の行（表とキー）</summary>
    /// <param name="graph">組み立てた根の実体</param>
    IReadOnlyList<(string Table, int Key)> DeletionsIn(object graph);

    /// <summary>Mapper の AcceptSaved で保存の結果を受け入れる</summary>
    /// <param name="graph">保存した根の実体</param>
    void AcceptSaved(object graph);

    /// <summary>根の AcceptChanges で全部を受け入れる</summary>
    void AcceptChanges();

    /// <summary>段 4 の戻しを当てる</summary>
    /// <param name="restore">戻し</param>
    void Restore(EmRestore restore);

    /// <summary>比べる表を Repository の GetAll で読む（表 → キー → 値）</summary>
    Task<IReadOnlyDictionary<string, IReadOnlyDictionary<int, string>>> ReadStoreAsync();

    /// <summary>根の HasGraphChanges</summary>
    bool HasGraphChanges();

    /// <summary>根から辿れるコレクションと、手で持っている親・対象のコレクションの RemovedItems（表とキーと Removed か）</summary>
    IReadOnlyList<(string Table, int Key, bool IsRemoved)> RemovedItems();
}

/// <summary>EditModel の操作の列の表明の Id</summary>
internal static class EmCheck
{
    /// <summary>表明 1：保存用の組み立てが投げない</summary>
    public const string Build = "build";

    /// <summary>保存が投げない（判定役は保存の失敗を期待しない）</summary>
    public const string Save = "save";

    /// <summary>表明 2：保存の後の店が画面の意図と一致する</summary>
    public const string Store = "store";

    /// <summary>受け入れが投げない</summary>
    public const string Accept = "accept";

    /// <summary>表明 3：受け入れの後の HasGraphChanges が判定役の答えと一致する</summary>
    public const string Pending = "pending";

    /// <summary>表明 4：RemovedItems の要素は Removed</summary>
    public const string RemovedState = "removed-state";

    /// <summary>表明 5：受け入れの後、RemovedItems に店に無い行が無い</summary>
    public const string RemovedKey = "removed-key";

    /// <summary>段の手・戻しが投げない</summary>
    public const string Move = "move";

    /// <summary>表明 6：最後に保存用に組み立てた実体でない実体の AcceptSaved は投げ、HasGraphChanges と RemovedItems を変えない</summary>
    public const string RefusedAccept = "refused-accept";

    /// <summary>
    /// 表明 7：最初の受け入れの前に保存用に組み立てたグラフ（最初の組み立てと位置 F の組み立て直し）の削除は、店にある行だけを名指す
    /// （受け入れの後は、削除を保存した単一の子が Removed のまま残って次の組み立てに出る＝アプリが null を代入する仕様なので見ない）
    /// </summary>
    public const string GhostDelete = "ghost-delete";

    /// <summary>表明 8：投げた保存（位置 F）は店を書かず、HasGraphChanges と RemovedItems を変えない</summary>
    public const string FailedSave = "failed-save";
}

/// <summary>位置 F の保存で、世界の Before フックが投げる例外（保存の失敗を作る）</summary>
internal sealed class EmInjectedSaveFailure() : Exception("injected save failure");

/// <summary>1 本の列の最初の違反（表明・何回目の保存か・詳細）</summary>
/// <param name="Run">列</param>
/// <param name="Check">表明の Id（<see cref="EmCheck"/>）</param>
/// <param name="Round">何回目の保存の周りか（1・2。段 1 の表明は 0）</param>
/// <param name="Detail">詳細</param>
internal sealed record EmViolation(EmRun Run, string Check, int Round, string Detail)
{
    /// <summary>既知の失敗の照合の失敗</summary>
    public EngineFailure ToFailure() =>
        new(
            Run.Group.Id,
            Run.Id + "#" + Check + Round.ToString(CultureInfo.InvariantCulture),
            Detail,
            Source: this
        );
}

/// <summary>EditModel の操作の列を 1 本流し、判定役と比べて最初の違反を返す</summary>
/// <remarks>
/// <para>
/// 流れ：世界を作る → 段 1 → 保存用の組み立て（E1）→ 表明 7 → 段 2（A）→ 保存 → 店と判定役の比較 → 段 2（B）→ 受け入れ → 表明 3・4・5
/// → 段 4 → 2 回目の組み立て・保存・比較 → AcceptSaved → 表明 3・4・5。
/// </para>
/// <para>
/// 段 2 が位置 F の列は、E1 の後に Before フックが投げる保存（失敗した保存）を挟み、店と表明 8 を確かめてから手を当て、保存用に
/// 組み立て直して表明 7 を確かめ、組み立て直したグラフで保存へ進む。保存の失敗の後に利用者がもう一度保存する経路で、
/// 組み立ての後に外した新しい行（追跡中の捨てる行）を次の組み立てから外す腕は、この組み立て直しにだけ現れる。
/// </para>
/// <para>
/// 段 2（B）が保存用の組み立てをもう一度行い、受け入れが AcceptSaved の列は、保存した実体の受け入れが断られることを表明 6 で確かめ、
/// 最後の組み立ての実体で受け入れ直して止める。
/// </para>
/// <para>
/// 違反を見つけたら、その列はそこで止める（後の表明は前の違反の巻き添えになるため）。
/// </para>
/// </remarks>
internal static class EditModelOpRunner
{
    /// <summary>列を流す</summary>
    /// <param name="run">列</param>
    /// <returns>最初の違反（無ければ null）</returns>
    public static async Task<EmViolation?> RunAsync(EmRun run)
    {
        var oracle = EmOracle.Start(run.Group.Layout);
        var world = run.Group.CreateWorld();
        EmViolation? Fail(string check, int round, string detail) => new(run, check, round, detail);

        try
        {
            foreach (var move in run.Stage1)
            {
                world.Apply(oracle.Apply(move));
            }
        }
        catch (Exception ex)
        {
            return Fail(EmCheck.Move, 0, Describe(ex));
        }

        if (RemovedStateProblem(world) is { } stage1Removed)
        {
            return Fail(EmCheck.RemovedState, 0, stage1Removed);
        }

        object graph;

        try
        {
            graph = world.BuildForSave();
        }
        catch (Exception ex)
        {
            return Fail(EmCheck.Build, 1, Describe(ex));
        }

        if (await GhostDeleteProblemAsync(world, graph) is { } ghost1)
        {
            return Fail(EmCheck.GhostDelete, 1, ghost1);
        }

        if (run.Point == EmPoint.AfterFailedSave)
        {
            // 失敗した保存は何も書かず受け入れも走らないので、判定役には組み立ての前の手と同じに見える
            var pendingBefore = world.HasGraphChanges();
            var removedBefore = world.RemovedItems();

            try
            {
                await world.SaveFailingAsync(graph);
            }
            catch (Exception ex) when (IsInjected(ex)) { }
            catch (Exception ex)
            {
                return Fail(EmCheck.Save, 1, Describe(ex));
            }

            if (await StoreProblemAsync(world, oracle) is { } failedStore)
            {
                return Fail(EmCheck.Store, 1, failedStore);
            }

            if (
                UnchangedProblem(world, pendingBefore, removedBefore, "投げた保存") is
                { } failedChanged
            )
            {
                return Fail(EmCheck.FailedSave, 1, failedChanged);
            }

            try
            {
                if (run.Stage2Move != EmMove.None)
                {
                    world.Apply(oracle.Apply(run.Stage2Move));
                }

                graph = world.BuildForSave();
            }
            catch (Exception ex)
            {
                return Fail(EmCheck.Move, 1, Describe(ex));
            }

            if (await GhostDeleteProblemAsync(world, graph) is { } ghostRetry)
            {
                return Fail(EmCheck.GhostDelete, 1, ghostRetry);
            }
        }

        var snapshot = oracle.Save();

        try
        {
            if (run.Point == EmPoint.BeforeSave)
            {
                graph = ApplyStage2(run, world, oracle, graph);
            }
        }
        catch (Exception ex)
        {
            return Fail(EmCheck.Move, 1, Describe(ex));
        }

        try
        {
            await world.SaveAsync(graph);
        }
        catch (Exception ex)
        {
            return Fail(EmCheck.Save, 1, Describe(ex));
        }

        if (await StoreProblemAsync(world, oracle) is { } store1)
        {
            return Fail(EmCheck.Store, 1, store1);
        }

        var latest = graph;

        try
        {
            if (run.Point == EmPoint.BeforeAccept)
            {
                latest = ApplyStage2(run, world, oracle, graph);
            }
        }
        catch (Exception ex)
        {
            return Fail(EmCheck.Move, 1, Describe(ex));
        }

        if (run.Accept == EmAccept.AcceptSaved && !ReferenceEquals(latest, graph))
        {
            return await RefusedAcceptProblemAsync(world, oracle, graph, latest) is { } refused
                ? Fail(refused.Check, 1, refused.Detail)
                : null;
        }

        try
        {
            if (run.Accept == EmAccept.AcceptSaved)
            {
                world.AcceptSaved(graph);
            }
            else
            {
                world.AcceptChanges();
            }
        }
        catch (Exception ex)
        {
            return Fail(EmCheck.Accept, 1, Describe(ex));
        }

        oracle.Accept(snapshot);

        if (await AcceptedProblemAsync(world, oracle, checkPending: true) is { } accepted1)
        {
            return Fail(accepted1.Check, 1, accepted1.Detail);
        }

        try
        {
            oracle.Restore(run.Restore);
            world.Restore(run.Restore);
        }
        catch (Exception ex)
        {
            return Fail(EmCheck.Move, 2, Describe(ex));
        }

        object graph2;

        try
        {
            graph2 = world.BuildForSave();
        }
        catch (Exception ex)
        {
            return Fail(EmCheck.Build, 2, Describe(ex));
        }

        var snapshot2 = oracle.Save();

        try
        {
            await world.SaveAsync(graph2);
        }
        catch (Exception ex)
        {
            return Fail(EmCheck.Save, 2, Describe(ex));
        }

        if (await StoreProblemAsync(world, oracle) is { } store2)
        {
            return Fail(EmCheck.Store, 2, store2);
        }

        try
        {
            world.AcceptSaved(graph2);
        }
        catch (Exception ex)
        {
            return Fail(EmCheck.Accept, 2, Describe(ex));
        }

        oracle.Accept(snapshot2);

        if (await AcceptedProblemAsync(world, oracle, checkPending: true) is { } accepted2)
        {
            return Fail(accepted2.Check, 2, accepted2.Detail);
        }

        return null;
    }

    /// <summary>注入した保存の失敗か（Repository が包んで投げ直しても中まで辿る）</summary>
    private static bool IsInjected(Exception ex)
    {
        for (Exception? current = ex; current is not null; current = current.InnerException)
        {
            if (current is EmInjectedSaveFailure)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>表明 7 の最初の違反：組み立てたグラフの削除のうち、店に無い行</summary>
    private static async Task<string?> GhostDeleteProblemAsync(
        IEditModelOpWorld world,
        object graph
    )
    {
        var store = await world.ReadStoreAsync();
        var ghosts = world
            .DeletionsIn(graph)
            .Where(row => !store.TryGetValue(row.Table, out var rows) || !rows.ContainsKey(row.Key))
            .Select(row => row.Table + "/" + row.Key.ToString(CultureInfo.InvariantCulture))
            .ToList();

        return ghosts.Count == 0
            ? null
            : "店に無い行の削除を組み立てた: " + string.Join(", ", ghosts);
    }

    /// <summary>段 2 の手を当て、最後に保存用に組み立てた根の実体を返す（保存用の組み立てをもう一度なら新しい実体）</summary>
    private static object ApplyStage2(
        EmRun run,
        IEditModelOpWorld world,
        EmOracle oracle,
        object graph
    )
    {
        switch (run.Stage2Move)
        {
            case EmMove.DisplayBuild:
                world.BuildForDisplay();
                return graph;
            case EmMove.SaveBuild:
                return world.BuildForSave();
            default:
                world.Apply(oracle.Apply(run.Stage2Move));
                return graph;
        }
    }

    /// <summary>保存した実体（最後の組み立てでない）の AcceptSaved の表明 6 と、最後の組み立ての実体での受け入れ直しの最初の違反</summary>
    /// <remarks>
    /// <para>
    /// 保存した実体を渡すと、契約の外の呼び方として投げ、店は保存の結果のまま、EditModel は受け入れる前のまま
    /// （HasGraphChanges・RemovedItems が変わらない）であることを確かめる。
    /// </para>
    /// <para>
    /// 続けて最後の組み立ての実体で受け入れ直す。その実体は保存していないので、どの行も保存が飛ばした行の扱いになり、
    /// EditModel は受け入れる前のまま残る。ただし足して消した新しい行（印のある新しい行）は保存の結果に依らず受け入れで去るので、
    /// その行がある列だけは HasGraphChanges が偽になってよい（判定役は行ごとの行の状態を持たないので、偽になるべきかまでは言わない）。
    /// 受け入れ直した EditModel は店と食い違うので、列はここで止める。
    /// </para>
    /// </remarks>
    private static async Task<(string Check, string Detail)?> RefusedAcceptProblemAsync(
        IEditModelOpWorld world,
        EmOracle oracle,
        object saved,
        object latest
    )
    {
        var pendingBefore = world.HasGraphChanges();
        var removedBefore = world.RemovedItems();

        try
        {
            world.AcceptSaved(saved);
            return (EmCheck.RefusedAccept, "最後の組み立てでない実体の AcceptSaved が投げなかった");
        }
        catch (InvalidOperationException) { }
        catch (Exception ex)
        {
            return (EmCheck.RefusedAccept, "InvalidOperationException でない例外: " + Describe(ex));
        }

        if (await StoreProblemAsync(world, oracle) is { } store)
        {
            return (EmCheck.Store, store);
        }

        if (UnchangedProblem(world, pendingBefore, removedBefore, "断った受け入れ") is { } refused)
        {
            return (EmCheck.RefusedAccept, refused);
        }

        try
        {
            world.AcceptSaved(latest);
        }
        catch (Exception ex)
        {
            return (EmCheck.Accept, Describe(ex));
        }

        // 足して消した新しい行はどの受け入れでも去るので、その行がある列は HasGraphChanges が真から偽へ変わってよい
        var pendingExpected = oracle.HasDiscardedNewRow
            ? world.HasGraphChanges() && pendingBefore
            : pendingBefore;

        return
            UnchangedProblem(world, pendingExpected, removedBefore, "保存していない実体の受け入れ")
                is { } reaccepted
            ? (EmCheck.RefusedAccept, reaccepted)
            : null;
    }

    /// <summary>HasGraphChanges と RemovedItems が前の値から変わっていれば、その説明</summary>
    private static string? UnchangedProblem(
        IEditModelOpWorld world,
        bool pendingBefore,
        IReadOnlyList<(string Table, int Key, bool IsRemoved)> removedBefore,
        string what
    )
    {
        var pending = world.HasGraphChanges();
        var removed = world.RemovedItems();

        if (pending != pendingBefore)
        {
            return $"{what}の後の HasGraphChanges 期待 {pendingBefore}・実際 {pending}";
        }

        return removed.SequenceEqual(removedBefore)
            ? null
            : $"{what}の後の RemovedItems 期待 [{string.Join(", ", removedBefore)}]・実際 [{string.Join(", ", removed)}]";
    }

    /// <summary>店が判定役と食い違えば、その説明</summary>
    private static async Task<string?> StoreProblemAsync(IEditModelOpWorld world, EmOracle oracle)
    {
        var actual = await world.ReadStoreAsync();
        var expected = oracle.ComparedStore();
        var problems = new List<string>();

        foreach (var (table, rows) in expected)
        {
            var got = actual[table];

            foreach (var key in rows.Keys.Union(got.Keys).Order())
            {
                var want = rows.TryGetValue(key, out var w) ? w : null;
                var have = got.TryGetValue(key, out var h) ? h : null;

                if (want != have)
                {
                    problems.Add(
                        $"{table}:{key.ToString(CultureInfo.InvariantCulture)} 期待 {want ?? "（無い）"}・実際 {have ?? "（無い）"}"
                    );
                }
            }
        }

        return problems.Count == 0 ? null : string.Join("; ", problems);
    }

    /// <summary>受け入れの後の表明 3・4・5 の最初の違反</summary>
    private static async Task<(string Check, string Detail)?> AcceptedProblemAsync(
        IEditModelOpWorld world,
        EmOracle oracle,
        bool checkPending
    )
    {
        if (RemovedStateProblem(world) is { } removed)
        {
            return (EmCheck.RemovedState, removed);
        }

        var store = await world.ReadStoreAsync();
        var missing = world
            .RemovedItems()
            .Where(item => !store[item.Table].ContainsKey(item.Key))
            .Select(item => $"{item.Table}:{item.Key.ToString(CultureInfo.InvariantCulture)}")
            .ToList();

        if (missing.Count > 0)
        {
            return (
                EmCheck.RemovedKey,
                "店に無い行が RemovedItems にある: " + string.Join(", ", missing)
            );
        }

        if (checkPending && world.HasGraphChanges() != oracle.Pending)
        {
            return (
                EmCheck.Pending,
                $"HasGraphChanges 期待 {oracle.Pending}・実際 {!oracle.Pending}"
            );
        }

        return null;
    }

    /// <summary>RemovedItems に Removed でない要素があれば、その説明</summary>
    private static string? RemovedStateProblem(IEditModelOpWorld world)
    {
        var wrong = world
            .RemovedItems()
            .Where(item => !item.IsRemoved)
            .Select(item => $"{item.Table}:{item.Key.ToString(CultureInfo.InvariantCulture)}")
            .ToList();
        return wrong.Count == 0
            ? null
            : "Removed でない要素が RemovedItems にある: " + string.Join(", ", wrong);
    }

    /// <summary>例外の短い説明</summary>
    private static string Describe(Exception ex) =>
        ex is AggregateException { InnerException: { } inner }
            ? Describe(inner)
            : $"{ex.GetType().Name}: {ex.Message}";
}
