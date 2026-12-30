using System;
using System.Collections.Generic;
using System.ComponentModel;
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
    /// <summary>
    /// 受け入れが、最後に保存用に組み立てた実体でない実体を断るか（Mapper の根の AcceptSaved は断り、コレクションの AcceptSaved は
    /// 要素ごとに記録で引くので、記録に無い実体の要素をそのまま残す）
    /// </summary>
    bool RefusesStaleAccept => true;

    /// <summary>根と対象の実体（名前つき。答えの書き出し <see cref="EditModelAnswers"/> が読む）</summary>
    IEnumerable<(string Name, object Item)> Subjects { get; }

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
    /// （書く行があれば必ず投げる。書く行が無ければ何も書かずに終わる）。<paramref name="rejected"/> が真なら、代わりに Before フックが
    /// 書く行ごとに断る全件必須の保存で、断りを <see cref="EmRejectedSaveFailure"/> に包んで投げる
    /// </summary>
    /// <param name="graph">組み立てた根の実体</param>
    /// <param name="rejected">全件必須の保存の断りにするか</param>
    Task SaveFailingAsync(object graph, bool rejected);

    /// <summary>組み立てた根の実体のグラフで、削除（Removed）の行（表とキー）</summary>
    /// <param name="graph">組み立てた根の実体</param>
    IReadOnlyList<(string Table, int Key)> DeletionsIn(object graph);

    /// <summary>根の実体のグラフを、削除の行ごとの Before フックが削除を飛ばす（false を返す）Repository で保存する（書き込みは通す）</summary>
    /// <param name="graph">組み立てた根の実体</param>
    Task SaveSkippingDeletesAsync(object graph);

    /// <summary>Mapper の AcceptSaved で保存の結果を受け入れる</summary>
    /// <param name="graph">保存した根の実体</param>
    /// <param name="deletionsSkipped">保存のフックが削除を飛ばしたか（根の削除を飛ばしたことを AcceptSaved の引数で渡す）</param>
    void AcceptSaved(object graph, bool deletionsSkipped);

    /// <summary>
    /// 組み立てた根のコレクションの実体を、対象の実体と、対象でない実体に分ける（段 3 の <see cref="EmAccept.AcceptSavedInTwoSaves"/>。
    /// 根のコレクションの世界だけが持つ）
    /// </summary>
    /// <param name="graph">組み立てた根の実体の並び</param>
    (object Others, object Target) SplitByTarget(object graph) =>
        throw new NotSupportedException("根のコレクションの世界だけが、保存を 2 回に分けられる");

    /// <summary>根の AcceptChanges で全部を受け入れる</summary>
    void AcceptChanges();

    /// <summary>段 4 の戻しを当てる</summary>
    /// <param name="restore">戻し</param>
    void Restore(EmRestore restore);

    /// <summary>世界の全部の表（根の表を含む）を Repository の GetAll で読む（表 → キー → 値）</summary>
    Task<IReadOnlyDictionary<string, IReadOnlyDictionary<int, string>>> ReadStoreAsync();

    /// <summary>世界の全部の行と、外部キーが指す親（どちらも <see cref="EditModelAnswerObserver.NameOfRow"/> の名前。根の表の行は null）</summary>
    Task<IReadOnlyDictionary<string, string?>> ReadParentsAsync();

    /// <summary>根の HasGraphChanges</summary>
    bool HasGraphChanges();

    /// <summary>根から辿れるコレクションと、手で持っている親・対象のコレクションの RemovedItems（表とキーと Removed か）</summary>
    IReadOnlyList<(string Table, int Key, bool IsRemoved)> RemovedItems();

    /// <summary>
    /// 画面にある行（根と、根からコレクションの要素と単一の子を辿って届く行。Removed の行とその下は辿らない）の表とキーと、
    /// Unchanged か
    /// </summary>
    IReadOnlyList<(string Table, int Key, bool Unchanged)> LiveRows();

    /// <summary>
    /// 対象の入力の列（入力の手が書く列）の入力文字列・入力のエラー・確定値と、対象の行の状態（入力の手は <see cref="Apply"/> が対象の
    /// 入力の列へ書く）
    /// </summary>
    EmInputObservation ObserveInput();

    /// <summary>対象の行の主キーの入力文字列（表明 13 が打ち直して戻す）</summary>
    string TargetKeyInput { get; set; }
}

/// <summary>対象の入力の列と行の状態の観測</summary>
/// <param name="Input">入力文字列（Binding のプロパティの値）</param>
/// <param name="Errors">入力の列の Binding の名前のエラー（GetErrors の文言を | でつないだもの。無ければ空）</param>
/// <param name="Value">確定値の文字列（null は (null)）</param>
/// <param name="RowState">対象の行の状態</param>
internal sealed record EmInputObservation(
    string Input,
    string Errors,
    string Value,
    string RowState
)
{
    /// <summary>EditModel の入力の列を観測する（フィクスチャごとに EditModel の型が違うので、共通のインターフェイスで読む）</summary>
    /// <param name="model">対象の EditModel</param>
    /// <param name="bindingName">入力の列の Binding のプロパティ名</param>
    /// <param name="input">入力文字列</param>
    /// <param name="value">確定値（値オブジェクトは中の値）</param>
    /// <param name="rowState">行の状態</param>
    public static EmInputObservation Of(
        INotifyDataErrorInfo model,
        string bindingName,
        string input,
        object? value,
        object rowState
    ) =>
        new(
            input,
            string.Join(
                "|",
                model
                    .GetErrors(bindingName)
                    .Cast<object?>()
                    .Select(error => Convert.ToString(error, CultureInfo.InvariantCulture))
            ),
            Convert.ToString(value, CultureInfo.InvariantCulture) ?? "(null)",
            rowState.ToString() ?? ""
        );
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

    /// <summary>
    /// 表明 6：最後に保存用に組み立てた実体でない実体の AcceptSaved は、根の受け入れなら投げ、コレクションの受け入れなら投げずに
    /// どの要素もそのまま残し、どちらも HasGraphChanges と RemovedItems を変えない
    /// </summary>
    public const string RefusedAccept = "refused-accept";

    /// <summary>
    /// 表明 7：最初の受け入れの前に保存用に組み立てたグラフ（最初の組み立てと位置 F の組み立て直し）の削除は、店にある行だけを名指す
    /// （受け入れの後は、削除を保存した単一の子が Removed のまま残って次の組み立てに出る＝アプリが null を代入する仕様なので見ない）
    /// </summary>
    public const string GhostDelete = "ghost-delete";

    /// <summary>表明 8：投げた保存（位置 F）は店を書かず、HasGraphChanges と RemovedItems を変えない</summary>
    public const string FailedSave = "failed-save";

    /// <summary>表明 9：受け入れの後、画面にある行（削除の印の行とその下を除く）に、キーが店に無いのに Unchanged の行が無い</summary>
    public const string MissingUnchanged = "missing-unchanged";

    /// <summary>
    /// 表明 10：受け入れが削除されたとみなした店に残る行（削除を Before フックが飛ばし、組み立ての後に削除の印を取り消した単一の子）を
    /// 挿入する次の保存は、主キーの重複を名指しして断られ、店を書かない
    /// </summary>
    public const string RefusedInsert = "refused-insert";

    /// <summary>
    /// 表明 11：段 2 が入力の手（変換できない入力・昇格させない列の編集。変換できない入力は組み立て直しの前の位置 F・R も）の列で、
    /// 最初の受け入れの後の対象の入力の列（入力文字列・入力のエラー・確定値）と行の状態と HasGraphChanges が、段 2 の手なしの同じ列の
    /// 受け入れの後に同じ手を当てた世界（保存の外の同じ入力）と一致し、変換できない入力は入力文字列と変換のエラーが残る
    /// </summary>
    public const string InputKept = "input-kept";

    /// <summary>
    /// 表明 12：判定役が断りを期待した手（同じインスタンスを 2 つの位置に入れる Add・AddRange・InsertRange）は
    /// <see cref="InvalidOperationException"/> を投げ、HasGraphChanges・RemovedItems・画面にある行の並び・店を変えない
    /// </summary>
    public const string RefusedRestore = "refused-restore";

    /// <summary>
    /// 表明 13：対象の主キーをほかの行のキー・無いキーへ打ち直すと、店にあって保存に入る行なら保存用の組み立てが
    /// <see cref="InvalidOperationException"/> で断り、店に無い行と保存に入らない行なら断らない。元のキーへ戻せば組み立てられる
    /// </summary>
    public const string KeyEdit = "key-edit";

    /// <summary>表明 14：受け入れの後、画面から届く全部の行が覚えている店の行と店での親が、本当の店と一致する（<see cref="EditModelStoredRowCheck"/>）</summary>
    public const string StoredRow = "stored-row";
}

/// <summary>位置 F の保存で、世界の Before フックが投げる例外（保存の失敗を作る）</summary>
internal sealed class EmInjectedSaveFailure() : Exception("injected save failure");

/// <summary>位置 R の保存で、世界が全件必須の保存の断り（生成物の <c>SaveOperationRejectedException</c>）を包み直す例外</summary>
/// <remarks>生成物の型は群の図ごとに別の名前空間にあるので、判定役から名指しできるこの型へ包む。</remarks>
/// <param name="rejection">保存が投げた断り</param>
internal sealed class EmRejectedSaveFailure(Exception rejection)
    : Exception("save rejected by a hook under RequireAllOperations", rejection);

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
/// 流れ：世界を作る → 段 1 → 保存用の組み立て（E1）→ 表明 7 → 段 2（A）→ 保存 → 店と判定役の比較 → 段 2（B）→ 受け入れ → 表明 3・4・5・9
/// → 段 4（とその後の手）→ 2 回目の組み立て・保存・比較 → AcceptSaved → 表明 3・4・5・9。段 3 が削除を飛ばす保存の列は、最初の保存だけを削除を飛ばす
/// Repository で保存し、受け入れが削除されたとみなした店に残る行を次の保存が挿入するなら、その保存が断られることを表明 10 で確かめて止める。
/// </para>
/// <para>
/// 段 2 が位置 F の列は、E1 の後に Before フックが投げる保存（失敗した保存）を挟み、店と表明 8 を確かめてから手を当て、保存用に
/// 組み立て直して表明 7 を確かめ、組み立て直したグラフで保存へ進む。保存の失敗の後に利用者がもう一度保存する経路で、
/// 組み立ての後に外した新しい行（追跡中の捨てる行）を次の組み立てから外す腕は、この組み立て直しにだけ現れる。
/// </para>
/// <para>
/// 段 2（B）が保存用の組み立てをもう一度行い、受け入れが AcceptSaved の列は、保存した実体の受け入れが断られることを表明 6 で確かめ、
/// 最後の組み立ての実体で受け入れ直して止める。段 3 が削除を飛ばす保存の列も同じ。
/// </para>
/// <para>
/// 段 3 が 2 回に分ける保存の列は、1 つの組み立てのうち対象でない実体を先に保存して受け入れ、続けて対象の実体を保存する。店の比較と
/// 段 2（B）と受け入れの後の表明は、2 回目の保存の後に、1 回で保存した列と同じ期待で行う（最初の受け入れが、保存に入っていない対象を
/// 決着させると、ここで食い違う）。
/// </para>
/// <para>
/// 判定役が断りを期待した手（同じインスタンスを 2 つの位置に入れる Add・範囲の操作）は、どの段でも、投げて何も変えないことを表明 12 で確かめ、
/// 列を続ける。
/// </para>
/// <para>
/// 違反を見つけたら、その列はそこで止める（後の表明は前の違反の巻き添えになるため）。
/// </para>
/// </remarks>
internal static class EditModelOpRunner
{
    /// <summary>列を流す</summary>
    /// <param name="run">列</param>
    /// <param name="answers">手ごとの答えの書き出し（書かなければ null）</param>
    /// <param name="counts">覚えている店の行の突き合わせの数を足す先（要らなければ null）</param>
    /// <returns>最初の違反（無ければ null）</returns>
    public static Task<EmViolation?> RunAsync(
        EmRun run,
        EditModelAnswers? answers = null,
        EditModelStoredRowCounts? counts = null
    )
    {
        var world = run.Group.CreateWorld();
        return RunInAsync(
            run,
            answers?.Wrap(run, world) ?? world,
            stopAfterFirstAccept: false,
            counts
        );
    }

    /// <summary>列を世界で流す</summary>
    /// <param name="run">列</param>
    /// <param name="world">新しく作った世界（流した後の状態を呼び出し側が読む）</param>
    /// <param name="stopAfterFirstAccept">最初の受け入れの後の表明で止めるか（表明 11 の比べる相手の世界を作る）</param>
    /// <returns>最初の違反（無ければ null）</returns>
    private static async Task<EmViolation?> RunInAsync(
        EmRun run,
        IEditModelOpWorld world,
        bool stopAfterFirstAccept,
        EditModelStoredRowCounts? counts = null
    )
    {
        var oracle = EmOracle.Start(run.Group.Layout);
        var stored = new EditModelStoredRowCheck(counts ?? new());
        EmViolation? Fail(string check, int round, string detail) => new(run, check, round, detail);

        foreach (var move in run.Stage1)
        {
            string? refused;

            try
            {
                refused = await ApplyAsync(world, oracle, move);
            }
            catch (Exception ex)
            {
                return Fail(EmCheck.Move, 0, Describe(ex));
            }

            if (refused is not null)
            {
                return Fail(EmCheck.RefusedRestore, 0, refused);
            }
        }

        if (RemovedStateProblem(world) is { } stage1Removed)
        {
            return Fail(EmCheck.RemovedState, 0, stage1Removed);
        }

        if (ChecksStage1KeyEdit(run) && Stage1KeyEditProblem(run) is { } stage1Key)
        {
            return Fail(EmCheck.KeyEdit, 0, stage1Key);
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

        if (EditModelOpVocabulary.AfterFailure(run.Point))
        {
            // 失敗した保存は何も書かず受け入れも走らないので、判定役には組み立ての前の手と同じに見える
            var pendingBefore = world.HasGraphChanges();
            var removedBefore = world.RemovedItems();

            try
            {
                await world.SaveFailingAsync(
                    graph,
                    rejected: run.Point == EmPoint.AfterRejectedSave
                );
            }
            catch (Exception ex) when (IsExpectedFailure(ex, run.Point)) { }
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

            string? refusedRetry = null;

            try
            {
                if (run.Stage2Move != EmMove.None)
                {
                    refusedRetry = await ApplyAsync(world, oracle, run.Stage2Move);
                }

                graph = world.BuildForSave();
            }
            catch (Exception ex)
            {
                return Fail(EmCheck.Move, 1, Describe(ex));
            }

            if (refusedRetry is not null)
            {
                return Fail(EmCheck.RefusedRestore, 1, refusedRetry);
            }

            if (await GhostDeleteProblemAsync(world, graph) is { } ghostRetry)
            {
                return Fail(EmCheck.GhostDelete, 1, ghostRetry);
            }
        }

        var skipsDeletes = EmOracle.SkipsDeletes(run);
        var snapshot = oracle.Save(skipsDeletes);

        try
        {
            if (run.Point == EmPoint.BeforeSave)
            {
                (graph, var refusedBeforeSave) = await ApplyStage2Async(run, world, oracle, graph);

                if (refusedBeforeSave is not null)
                {
                    return Fail(EmCheck.RefusedRestore, 1, refusedBeforeSave);
                }
            }
        }
        catch (Exception ex)
        {
            return Fail(EmCheck.Move, 1, Describe(ex));
        }

        // 受け入れへ渡す実体（2 回に分ける保存では、2 回目に保存した対象の実体だけ）
        var saved = graph;

        try
        {
            if (run.Accept == EmAccept.AcceptSavedInTwoSaves)
            {
                (var others, saved) = world.SplitByTarget(graph);
                await world.SaveAsync(others);
                world.AcceptSaved(others, deletionsSkipped: false);
                await world.SaveAsync(saved);
            }
            else if (skipsDeletes)
            {
                await world.SaveSkippingDeletesAsync(graph);
            }
            else
            {
                await world.SaveAsync(graph);
            }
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
                (latest, var refusedBeforeAccept) = await ApplyStage2Async(
                    run,
                    world,
                    oracle,
                    graph
                );

                if (refusedBeforeAccept is not null)
                {
                    return Fail(EmCheck.RefusedRestore, 1, refusedBeforeAccept);
                }
            }
        }
        catch (Exception ex)
        {
            return Fail(EmCheck.Move, 1, Describe(ex));
        }

        if (run.Accept != EmAccept.AcceptChanges && !ReferenceEquals(latest, graph))
        {
            return
                await RefusedAcceptProblemAsync(world, oracle, saved, latest, skipsDeletes)
                    is { } refused
                ? Fail(refused.Check, 1, refused.Detail)
                : null;
        }

        try
        {
            if (run.Accept == EmAccept.AcceptChanges)
            {
                world.AcceptChanges();
            }
            else
            {
                world.AcceptSaved(saved, skipsDeletes);
            }
        }
        catch (Exception ex)
        {
            return Fail(EmCheck.Accept, 1, Describe(ex));
        }

        oracle.Accept(snapshot);

        if (run.Accept == EmAccept.AcceptChanges)
        {
            stored.Assert(RowsOf(world).Select(EditModelAnswerObserver.NameOfRow));
        }
        else
        {
            stored.Accept(EditModelAnswerObserver.NamesIn(saved));

            if (skipsDeletes)
            {
                stored.Skip(EditModelAnswerObserver.RemovedSinglesIn(saved));
            }
        }

        if (await StoredRowProblemAsync(world, stored) is { } storedRow1)
        {
            return Fail(EmCheck.StoredRow, 1, storedRow1);
        }

        if (await AcceptedProblemAsync(world, oracle, checkPending: true) is { } accepted1)
        {
            return Fail(accepted1.Check, 1, accepted1.Detail);
        }

        if (
            EmOracle.IsInputMove(run.Stage2Move)
            && await InputKeptProblemAsync(run, world) is { } inputKept
        )
        {
            return Fail(EmCheck.InputKept, 1, inputKept);
        }

        if (stopAfterFirstAccept)
        {
            return null;
        }

        try
        {
            oracle.Restore(run.Restore);
            world.Restore(run.Restore);

            if (
                run.AfterRestore != EmMove.None
                && await ApplyAsync(world, oracle, run.AfterRestore) is { } refusedAfterRestore
            )
            {
                return Fail(EmCheck.RefusedRestore, 2, refusedAfterRestore);
            }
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

        if (oracle.ExpectedInsertRefusal() is { } refusal)
        {
            return await RefusedInsertProblemAsync(world, oracle, graph2, refusal) is { } refused2
                ? Fail(refused2.Check, 2, refused2.Detail)
                : null;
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
            world.AcceptSaved(graph2, deletionsSkipped: false);
        }
        catch (Exception ex)
        {
            return Fail(EmCheck.Accept, 2, Describe(ex));
        }

        oracle.Accept(snapshot2);
        stored.Accept(EditModelAnswerObserver.NamesIn(graph2));

        if (await StoredRowProblemAsync(world, stored) is { } storedRow2)
        {
            return Fail(EmCheck.StoredRow, 2, storedRow2);
        }

        if (await AcceptedProblemAsync(world, oracle, checkPending: true) is { } accepted2)
        {
            return Fail(accepted2.Check, 2, accepted2.Detail);
        }

        // 世界はここで捨てるので、打ち直しが行を更新の印にしてもほかの表明へ響かない
        return KeyEditProblem(world, oracle) is { } keyEdit
            ? Fail(EmCheck.KeyEdit, 2, keyEdit)
            : null;
    }

    /// <summary>画面から届く全部の行</summary>
    private static IReadOnlyList<object> RowsOf(IEditModelOpWorld world) =>
        EditModelAnswerObserver.RowsFrom(world.Subjects.Select(subject => subject.Item));

    /// <summary>表明 14 の最初の違反</summary>
    private static async Task<string?> StoredRowProblemAsync(
        IEditModelOpWorld world,
        EditModelStoredRowCheck stored
    )
    {
        var rows = RowsOf(world)
            .Select(row =>
                (Name: EditModelAnswerObserver.NameOfRow(row), EditModelStoredRow.Of(row))
            )
            .Select(row =>
                (
                    row.Name,
                    row.Item2.IsStored,
                    row.Item2.Parent is { } parent
                        ? EditModelAnswerObserver.NameOfRow(parent)
                        : null
                )
            );
        var wrong = stored.Compare(rows, await world.ReadParentsAsync());
        return wrong.Count == 0 ? null : string.Join(", ", wrong.Select(row => row.Detail));
    }

    /// <summary>段 1 の後の表明 13 を確かめる列か（段 1 が同じ列のうち 1 本だけ）</summary>
    private static bool ChecksStage1KeyEdit(EmRun run) =>
        run
            is {
                Point: EmPoint.None,
                Accept: EmAccept.AcceptSaved,
                Restore: EmRestore.None,
                AfterRestore: EmMove.None
            };

    /// <summary>段 1 の手だけを当てた新しい世界での表明 13 の違反（打ち直しは行を更新の印にするので、列の世界では確かめない）</summary>
    private static string? Stage1KeyEditProblem(EmRun run)
    {
        var world = run.Group.CreateWorld();
        var oracle = EmOracle.Start(run.Group.Layout);

        foreach (var move in run.Stage1)
        {
            var step = oracle.Apply(move);

            if (!step.Refused)
            {
                world.Apply(step);
            }
        }

        return KeyEditProblem(world, oracle);
    }

    /// <summary>表明 13 の最初の違反</summary>
    private static string? KeyEditProblem(IEditModelOpWorld world, EmOracle oracle)
    {
        var expected = oracle.KeepsStoredKey();
        var original = world.TargetKeyInput;

        foreach (var key in new[] { oracle.OtherKey(), EmOracle.AbsentKey })
        {
            world.TargetKeyInput = key.ToString(CultureInfo.InvariantCulture);
            var refused = false;

            try
            {
                world.BuildForSave();
            }
            catch (InvalidOperationException)
            {
                refused = true;
            }

            if (refused != expected)
            {
                return $"主キー {original} を {key} へ打ち直した保存用の組み立て 期待 {(expected ? "断る" : "断らない")}・実際 {(refused ? "断った" : "断らなかった")}";
            }
        }

        world.TargetKeyInput = original;

        try
        {
            world.BuildForSave();
            return null;
        }
        catch (InvalidOperationException ex)
        {
            return $"主キーを元の {original} へ戻しても保存用の組み立てが投げた: {ex.Message}";
        }
    }

    /// <summary>
    /// 位置の失敗した保存が投げるはずの例外か（位置 F は注入した失敗・位置 R は断られた保存。Repository が包んで投げ直しても中まで辿る）
    /// </summary>
    private static bool IsExpectedFailure(Exception ex, EmPoint point)
    {
        for (Exception? current = ex; current is not null; current = current.InnerException)
        {
            if (
                point == EmPoint.AfterRejectedSave
                    ? current is EmRejectedSaveFailure
                    : current is EmInjectedSaveFailure
            )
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

    /// <summary>表明 11 の最初の違反：段 2 の入力の手（組み立て直しの前の手を含む）の後の受け入れが、入力の列と行の状態を保存の外の同じ入力と同じに残すか</summary>
    /// <remarks>
    /// <para>
    /// 比べる相手は、段 2 の手なしの同じ列を新しい世界で最初の受け入れまで流し、その後に同じ入力の手を当てた世界（保存の外の同じ入力）。
    /// 入力の手は判定役の画面の意図を変えないので、受け入れの前後のどこで打っても、入力文字列・入力のエラー・確定値・行の状態・
    /// HasGraphChanges は同じになる。
    /// </para>
    /// <para>
    /// 受け入れが組み立ての後の入力文字列を戻さないと、変換できない入力の文字列と変換のエラーが読み戻しで消える。保存する組み立ての時点で
    /// 変換のエラーを持っていた列（位置 F・R の組み立て直しの前の変換できない入力）を戻さないと、同じく読み戻しで消える。戻した確定値の編集で
    /// ShouldMarkUpdated を見ずに行を昇格させると、昇格させない列だけを編集した行が Updated になる。どちらもこの表明が名指す。
    /// </para>
    /// </remarks>
    private static async Task<string?> InputKeptProblemAsync(EmRun run, IEditModelOpWorld world)
    {
        var actual = world.ObserveInput();

        if (
            run.Stage2Move == EmMove.EditUnconvertible
            && (actual.Input != EmOracle.UnconvertibleInput || actual.Errors.Length == 0)
        )
        {
            return $"変換できない入力 {EmOracle.UnconvertibleInput} と変換のエラーが受け入れの後に残っていない: {actual}";
        }

        var outside = run with
        {
            Point = EmPoint.None,
            Stage2Move = EmMove.None,
            Restore = EmRestore.None,
            AfterRestore = EmMove.None,
        };
        var outsideWorld = run.Group.CreateWorld();

        if (await RunInAsync(outside, outsideWorld, stopAfterFirstAccept: true) is { } violation)
        {
            return $"比べる相手の列 {outside.Id} が {violation.Check} で止まった: {violation.Detail}";
        }

        outsideWorld.Apply(EmOracle.InputStep(run.Stage2Move));
        var expected = outsideWorld.ObserveInput();

        if (actual != expected)
        {
            return $"受け入れの後の入力の列と行の状態 期待（保存の外の同じ入力） {expected}・実際 {actual}";
        }

        var pending = world.HasGraphChanges();
        var expectedPending = outsideWorld.HasGraphChanges();

        return pending == expectedPending
            ? null
            : $"受け入れの後の HasGraphChanges 期待（保存の外の同じ入力） {expectedPending}・実際 {pending}";
    }

    /// <summary>
    /// 段 2 の手を当て、最後に保存用に組み立てた根の実体（保存用の組み立てをもう一度なら新しい実体）と、断りを期待した手の表明 12 の
    /// 最初の違反を返す
    /// </summary>
    private static async Task<(object Graph, string? Refused)> ApplyStage2Async(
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
                return (graph, null);
            case EmMove.SaveBuild:
                return (world.BuildForSave(), null);
            default:
                return (graph, await ApplyAsync(world, oracle, run.Stage2Move));
        }
    }

    /// <summary>手を判定役と世界へ当て、判定役が断りを期待した手なら表明 12 の最初の違反を返す（ほかの例外はそのまま投げる）</summary>
    /// <remarks>
    /// 断りを期待した手は、判定役の状態を変えない。世界の手が <see cref="InvalidOperationException"/> を投げたら、手の前後で HasGraphChanges と
    /// RemovedItems と画面にある行の並びと店の中身が同じことを確かめる（位置 A では判定役の店が保存の後を表すので、判定役と比べない）。投げなければ、それ自体を違反とする（同じインスタンスが 2 つの位置に入る）。
    /// </remarks>
    private static async Task<string?> ApplyAsync(
        IEditModelOpWorld world,
        EmOracle oracle,
        EmMove move
    )
    {
        var step = oracle.Apply(move);

        if (!step.Refused)
        {
            world.Apply(step);
            return null;
        }

        var pendingBefore = world.HasGraphChanges();
        var removedBefore = world.RemovedItems();
        var screenBefore = ScreenText(world.LiveRows());
        var storeBefore = StoreText(await world.ReadStoreAsync());

        try
        {
            world.Apply(step);
        }
        catch (InvalidOperationException)
        {
            if (
                UnchangedProblem(world, pendingBefore, removedBefore, "断られた戻し") is { } changed
            )
            {
                return changed;
            }

            var screenAfter = ScreenText(world.LiveRows());

            if (screenAfter != screenBefore)
            {
                return $"断られた戻しの後の画面 期待 {screenBefore}・実際 {screenAfter}";
            }

            var storeAfter = StoreText(await world.ReadStoreAsync());

            return storeAfter == storeBefore
                ? null
                : $"断られた戻しの後の店 期待 {storeBefore}・実際 {storeAfter}";
        }

        return $"同じインスタンスを 2 つの位置に入れる {EditModelOpVocabulary.LevelOf(move)} が断られなかった";
    }

    /// <summary>保存した実体（最後の組み立てでない）の AcceptSaved の表明 6 と、最後の組み立ての実体での受け入れ直しの最初の違反</summary>
    /// <remarks>
    /// <para>
    /// 保存した実体を渡すと、根の受け入れは契約の外の呼び方として投げ、コレクションの受け入れは記録に無い実体の要素をそのまま残して
    /// 投げない。どちらも店は保存の結果のまま、EditModel は受け入れる前のまま（HasGraphChanges・RemovedItems が変わらない）であることを確かめる。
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
        object latest,
        bool deletionsSkipped
    )
    {
        var pendingBefore = world.HasGraphChanges();
        var removedBefore = world.RemovedItems();

        if (world.RefusesStaleAccept)
        {
            try
            {
                world.AcceptSaved(saved, deletionsSkipped);
                return (
                    EmCheck.RefusedAccept,
                    "最後の組み立てでない実体の AcceptSaved が投げなかった"
                );
            }
            catch (InvalidOperationException) { }
            catch (Exception ex)
            {
                return (
                    EmCheck.RefusedAccept,
                    "InvalidOperationException でない例外: " + Describe(ex)
                );
            }
        }
        else
        {
            try
            {
                // コレクションの受け入れは記録に無い実体の要素をそのまま残す（Mapper のコレクションの AcceptSaved の XmlDoc）
                world.AcceptSaved(saved, deletionsSkipped);
            }
            catch (Exception ex)
            {
                return (
                    EmCheck.RefusedAccept,
                    "記録に無い実体のコレクションの AcceptSaved が投げた: " + Describe(ex)
                );
            }
        }

        if (await StoreProblemAsync(world, oracle) is { } store)
        {
            return (EmCheck.Store, store);
        }

        // 足して消した新しい行はどの受け入れでも去るので、その行がある列は HasGraphChanges が真から偽へ変わってよい（断られた受け入れは何も変えない）
        bool ExpectedPending(bool accepted) =>
            accepted && oracle.HasDiscardedNewRow
                ? world.HasGraphChanges() && pendingBefore
                : pendingBefore;

        if (
            UnchangedProblem(
                world,
                ExpectedPending(accepted: !world.RefusesStaleAccept),
                removedBefore,
                "断った受け入れ"
            ) is
            { } refused
        )
        {
            return (EmCheck.RefusedAccept, refused);
        }

        try
        {
            // 最後の組み立ての実体は保存していないので、その削除はどれも行を消していない（飛ばした削除と同じ）
            world.AcceptSaved(latest, deletionsSkipped: true);
        }
        catch (Exception ex)
        {
            return (EmCheck.Accept, Describe(ex));
        }

        if (
            UnchangedProblem(
                world,
                ExpectedPending(accepted: true),
                removedBefore,
                "保存していない実体の受け入れ"
            ) is
            { } reaccepted
        )
        {
            return (EmCheck.RefusedAccept, reaccepted);
        }

        return await MissingUnchangedProblemAsync(world) is { } missing
            ? (EmCheck.MissingUnchanged, missing)
            : null;
    }

    /// <summary>表明 10 の最初の違反：受け入れが削除されたとみなした店に残る行を挿入する保存が、主キーの重複を名指しして断られ、店を書かない</summary>
    /// <remarks>
    /// 単一のカスケード子の削除をフックが飛ばしても、親の実体からは飛ばしたかが分からないので、Mapper の AcceptSaved は削除されたとみなす
    /// （Mapper の AcceptSaved の XmlDoc の既知の制限・docs/code-generation-saving.md「Edit model save workflow」）。組み立ての後に削除の印を取り消した子は新しい行になり、次の保存は店に残る行を
    /// 挿入しようとして主キーで断られる。黙って成功する（行を上書きする）ことも、行を失うことも無いことを確かめ、列はここで止める。
    /// </remarks>
    private static async Task<(string Check, string Detail)?> RefusedInsertProblemAsync(
        IEditModelOpWorld world,
        EmOracle oracle,
        object graph,
        EmRow refusal
    )
    {
        var key = refusal.Key.ToString(CultureInfo.InvariantCulture);

        try
        {
            await world.SaveAsync(graph);
            return (
                EmCheck.RefusedInsert,
                $"{refusal.Table}:{key} の挿入を主キーの重複で断るべき保存が成功した"
            );
        }
        catch (Exception ex) when (NamesPrimaryKeyDuplicate(ex, key)) { }
        catch (Exception ex)
        {
            return (
                EmCheck.RefusedInsert,
                $"{refusal.Table}:{key} の主キーの重複を名指さない例外: {Describe(ex)}"
            );
        }

        return await StoreProblemAsync(world, oracle) is { } store ? (EmCheck.Store, store) : null;
    }

    /// <summary>例外（包んだ内側も辿る）が、キーを名指して主キーの重複を告げるか</summary>
    private static bool NamesPrimaryKeyDuplicate(Exception ex, string key)
    {
        for (Exception? current = ex; current is not null; current = current.InnerException)
        {
            if (
                current is InvalidOperationException
                && current.Message.Contains("primary key", StringComparison.Ordinal)
                && current.Message.Contains("'" + key + "'", StringComparison.Ordinal)
            )
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>表明 9 の最初の違反：画面にある行のうち、キーが店に無いのに Unchanged の行</summary>
    private static async Task<string?> MissingUnchangedProblemAsync(IEditModelOpWorld world)
    {
        var store = await world.ReadStoreAsync();
        var missing = new List<string>();

        foreach (var (table, key, unchanged) in world.LiveRows())
        {
            var name = $"{table}:{key.ToString(CultureInfo.InvariantCulture)}";

            if (!store.TryGetValue(table, out var rows))
            {
                missing.Add(name + "（世界が表を読んでいない）");
            }
            else if (unchanged && !rows.ContainsKey(key))
            {
                missing.Add(name);
            }
        }

        return missing.Count == 0
            ? null
            : "店に無いのに Unchanged の行が画面にある: " + string.Join(", ", missing);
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

    /// <summary>画面にある行の文字列（<see cref="IEditModelOpWorld.LiveRows"/> の並びのまま「表:キー」を並べる。断られた手の前後の比較に使う）</summary>
    /// <param name="rows">画面にある行</param>
    private static string ScreenText(IReadOnlyList<(string Table, int Key, bool Unchanged)> rows) =>
        "[" + string.Join(", ", rows.Select(row => $"{row.Table}:{row.Key}")) + "]";

    /// <summary>店の中身の文字列（表とキーの順に「表:キー=値」を並べる。手の前後の比較に使う）</summary>
    private static string StoreText(
        IReadOnlyDictionary<string, IReadOnlyDictionary<int, string>> store
    ) =>
        string.Join(
            ", ",
            store
                .OrderBy(table => table.Key, StringComparer.Ordinal)
                .SelectMany(table =>
                    table
                        .Value.OrderBy(row => row.Key)
                        .Select(row =>
                            $"{table.Key}:{row.Key.ToString(CultureInfo.InvariantCulture)}={row.Value}"
                        )
                )
        );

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

    /// <summary>受け入れの後の表明 3・4・5・9 の最初の違反</summary>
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

        if (await MissingUnchangedProblemAsync(world) is { } unchangedMissing)
        {
            return (EmCheck.MissingUnchanged, unchangedMissing);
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
