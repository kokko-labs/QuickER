using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の居場所の列の表明（番号は報告と既知の失敗の一覧で使う）</summary>
/// <remarks>
/// 店の突き合わせと変更の有無と追跡（1〜3）と、同じ行を 2 回保存しないこと（10）は、どの族も見る。ほかの表明は、見る族を各表明に書く。
/// </remarks>
internal enum PlRule
{
    /// <summary>保存の後の店が、画面の意図と一致する（画面に無い行が残らず、見えている行が消えない）</summary>
    /// <remarks>
    /// 見る族は全部。
    /// </remarks>
    StoreMatchesScreen = 1,

    /// <summary>店と違うのに「変更なし」と答えない（店にある行が Added、店に無い行が Unchanged・Updated にもならない）</summary>
    /// <remarks>
    /// 見る族は全部。
    /// </remarks>
    NoSilentDifference = 2,

    /// <summary>どの一覧でも、<c>RemovedItems</c> の行は Removed（ほかの一覧が今その行を持っている間を除く）</summary>
    /// <remarks>
    /// 見る族は全部。
    /// </remarks>
    TrackedRowsAreRemoved = 3,

    /// <summary>戻した行は、下の行ごと店へ戻る</summary>
    /// <remarks>
    /// 見る族は「移動」「受け入れの入口」「移す前の側」。「持ち主」「外している間の手」の戻す手は保存の前だけなので、戻らない行は <see cref="StoreMatchesScreen"/> で赤になる。
    /// </remarks>
    RestoredWithRowsBelow = 4,

    /// <summary>外部キーを直し忘れた移動の保存と、保存済みの行のキーを打ち替えた保存が、黙って成功しない</summary>
    /// <remarks>
    /// 見る族は「移動」（外部キー）と「外した行と下の行への手」（キー）。「持ち主」は行を別の親へ移さず、ほかの族の移す手は外部キーを
    /// 必ず直す。
    /// </remarks>
    ForgottenKeyIsRefused = 5,

    /// <summary>どの一覧の <c>RemovedItems</c> も、その一覧を保存すると消えるはずの行と一致する</summary>
    /// <remarks>
    /// 見る族は「持ち主」だけ。ほかの族は、保存と受け入れの間に行を動かすので、受け入れるまでの一覧の控えを画面の意図だけからは言えない。
    /// </remarks>
    TracksWhatItDeletes = 6,

    /// <summary>見せる一覧の <c>HasChanges</c> が、その一覧を保存すると書くか消す行の有無と一致する</summary>
    /// <remarks>
    /// 見る族は「持ち主」だけ（理由は <see cref="TracksWhatItDeletes"/> と同じ）。
    /// </remarks>
    ViewKnowsItsChanges = 7,

    /// <summary>行が Removed なのは、印を付けた行と、削除の予定の行と、削除を保存した行だけ</summary>
    /// <remarks>
    /// 見る族は「持ち主」だけ（理由は <see cref="TracksWhatItDeletes"/> と同じ）。
    /// </remarks>
    RemovedOnlyWhenAsked = 8,

    /// <summary>どの一覧も、画面の意図どおりの行を見せる（受け入れで去る行・残る行を含む）</summary>
    /// <remarks>
    /// 見る族は「持ち主」だけ（理由は <see cref="TracksWhatItDeletes"/> と同じ）。
    /// </remarks>
    ShowsWhatStays = 9,

    /// <summary>1 つの保存に、同じ行が 2 回出ない</summary>
    /// <remarks>
    /// 見る族は全部。
    /// </remarks>
    SavesEachRowOnce = 10,

    /// <summary>行が覚えている店の行と店での親が、本当の店と一致する（<see cref="EditModelStoredRowCheck"/>）</summary>
    /// <remarks>
    /// 見る族は全部。
    /// </remarks>
    KnowsItsStoredRow = 11,

    /// <summary>店から消えた行（消した行と、上の行と一緒に消えた行）は、戻すか上の行が戻るまで、どの一覧に見えていても Removed</summary>
    /// <remarks>
    /// 見る族は全部。上の行が戻った後に下の行も戻ることは <see cref="RestoredWithRowsBelow"/> と <see cref="StoreMatchesScreen"/> で見る。
    /// </remarks>
    LostRowsAreRemoved = 12,

    /// <summary>行の状態が変わったら、変わった後の状態で <c>RowState</c> の変更通知が届き、受け入れの間は 1 行に 1 回まで（<see cref="EditModelStateNotices"/>）</summary>
    /// <remarks>
    /// 見る族は全部（保存の手の間も）。
    /// </remarks>
    StateChangesAreNotified = 13,

    /// <summary>何も書き換えていない行が、店での親の下に居るのに Updated にならない（別の親へ移して戻した行も）</summary>
    /// <remarks>
    /// 見る族は全部。外部キーを書いて元へ戻した行は、値の編集として Updated のままでよいので見ない。
    /// </remarks>
    UntouchedRowIsNotUpdated = 14,

    /// <summary>保存に出していない削除の受け入れを、行のキーを名指しして断り、断った後は行も一覧も呼ぶ前のまま</summary>
    /// <remarks>
    /// 見る族は全部。断った後の手は、呼ばなかったのと同じ続きとして流す（次の保存が、消すはずの行を消す）。
    /// </remarks>
    RefusesUnsavedAcceptance = 15,
}

/// <summary>破れた表明 1 つ</summary>
/// <param name="Rule">表明</param>
/// <param name="Symptom">現れ方（<see cref="PlSymptom"/>）</param>
/// <param name="Detail">説明</param>
/// <param name="Rows">
/// 食い違った行と、その中身（消えた・残った・値が違うの別、親と値、状態）。既知の失敗の要約値が使うので、例外の文は入れない
/// </param>
internal sealed record PlBreak(
    PlRule Rule,
    string Symptom,
    string Detail,
    IReadOnlyList<string> Rows
);

/// <summary>破れた表明の現れ方の名前（既知の失敗の一覧が条件に使う）</summary>
internal static class PlSymptom
{
    /// <summary>店にあるはずの行が消えた</summary>
    public const string Vanished = "消えた";

    /// <summary>店に無いはずの行が残った</summary>
    public const string Remained = "残った";

    /// <summary>店の行の外部キーか値が違う</summary>
    public const string Changed = "値が違う";

    /// <summary>通るはずの手か保存が断られた</summary>
    public const string Refused = "断られた";

    /// <summary>断るはずの保存が成功した</summary>
    public const string Succeeded = "断らない";

    /// <summary>店と違うのに変更なしと答えた</summary>
    public const string Silent = "変更なし";

    /// <summary>受け入れの後の行の状態が店と合わない</summary>
    public const string State = "状態";

    /// <summary>最初の保存の前に、追跡する行が Removed でない</summary>
    public const string TrackedBeforeSave = "保存の前の追跡";

    /// <summary>受け入れの後と、その後の保存の前に、追跡する行が Removed でない</summary>
    public const string TrackedAfterAccept = "受け入れの後の追跡";

    /// <summary>一覧の <c>RemovedItems</c> が、消えるはずの行と違う</summary>
    public const string Tracks = "覚えた行";

    /// <summary>見せる一覧の <c>HasChanges</c> が違う</summary>
    public const string ViewChanges = "見せる一覧の変更の有無";

    /// <summary>頼んでいない行が Removed</summary>
    public const string Unasked = "頼んでいない Removed";

    /// <summary>一覧に見えている行が違う</summary>
    public const string Shown = "見えている行";

    /// <summary>1 つの保存に同じ行が 2 回出た</summary>
    public const string Twice = "2 回保存";

    /// <summary>行が覚えている店の行か店での親が、本当の店と違う</summary>
    public const string StoredRow = "覚えた店の行";

    /// <summary>店から消えた行（消した行と、上の行と一緒に消えた行）が Removed でない</summary>
    public const string NotLost = "消えた行";

    /// <summary>行の状態の変更通知が届かないか、途中の状態まで届いた</summary>
    public const string NotNotified = "状態の通知";

    /// <summary>何も書き換えていない行が Updated</summary>
    public const string Needless = "要らない更新";

    /// <summary>保存に出していない削除の受け入れを、断らないか、断ったのに行が変わったか、行を名指ししない</summary>
    public const string Forgets = "保存前の受け入れ";
}

/// <summary>列 1 本の結果</summary>
/// <param name="Run">列</param>
/// <param name="Broken">破れた表明（破れた順）</param>
/// <param name="RefusedAcceptances">断られるはずだった受け入れの数</param>
internal sealed record PlOutcome(PlRun Run, IReadOnlyList<PlBreak> Broken, int RefusedAcceptances)
{
    /// <summary>破れた表明の番号の並び（例：<c>1+3</c>）</summary>
    public string Rules =>
        string.Join("+", Broken.Select(broken => (int)broken.Rule).Distinct().Order());

    /// <summary>破れた表明の番号と現れ方（例：<c>1消えた 2変更なし</c>）</summary>
    public string Signature =>
        string.Join(
            " ",
            Broken
                .Select(broken => $"{(int)broken.Rule}{broken.Symptom}")
                .Distinct()
                .Order(StringComparer.Ordinal)
        );

    /// <summary>破れた表明ごとの、番号・現れ方・食い違った行（例：<c>1消えた[o101&gt;c1=v → o101 なし]</c>）</summary>
    /// <remarks>
    /// <see cref="Signature"/> は現れ方の種類だけなので、既に赤の列で行だけが変わる退行はこちらでしか見えない。
    /// </remarks>
    public string Evidence =>
        string.Join(
            " ",
            Broken
                .Select(broken =>
                    $"{(int)broken.Rule}{broken.Symptom}[{string.Join(", ", broken.Rows.Order(StringComparer.Ordinal))}]"
                )
                .Order(StringComparer.Ordinal)
        );

    /// <summary>この現れ方があるか</summary>
    /// <param name="symptom">現れ方</param>
    public bool Has(string symptom) => Broken.Any(broken => broken.Symptom == symptom);

    /// <summary>列の割り当ての水準</summary>
    /// <param name="factor">因子</param>
    public string this[string factor] => Run.Assignment[factor];

    /// <summary>エンジンの失敗にする（範囲は族の名前と範囲の水準）</summary>
    public EngineFailure ToFailure() =>
        new(
            PlRunner.ScopeOf(Run.Family, Run.Assignment[Run.Family.Table.Factors[0].Name]),
            "表明 " + Signature,
            string.Join(" / ", Broken.Select(broken => $"[{(int)broken.Rule}] {broken.Detail}")),
            Source: this
        );
}

/// <summary>EditModel の居場所の列を、世界と判定役の両方へ当てて比べる</summary>
internal static class PlRunner
{
    /// <summary>既知の失敗の一覧と網羅で使う範囲の名前</summary>
    /// <param name="family">族</param>
    /// <param name="level">範囲の水準</param>
    public static string ScopeOf(PlFamily family, string level) => $"{family.Name}/{level}";

    /// <summary>列を流す</summary>
    /// <param name="run">列</param>
    /// <param name="counts">覚えている店の行の突き合わせの数を足す先（要らなければ null）</param>
    public static async Task<PlOutcome> RunAsync(PlRun run, EditModelStoredRowCounts? counts = null)
    {
        var world = PlWorld.Create(run.World, run.Root);
        var oracle = new PlOracle(run.World, run.Root);
        var broken = new List<PlBreak>();
        var stored = new EditModelStoredRowCheck(counts ?? new());
        var notices = new EditModelStateNotices();
        var (saves, refusals) = (0, 0);
        IReadOnlyList<string> savedRows = [];

        if (run.NotAsserted is not null)
        {
            await WalkAsync(run, world);
            return new PlOutcome(run, broken, RefusedAcceptances: 0);
        }

        notices.Wrong(world.RowModels(), settlesOnce: false);

        foreach (var step in run.Steps)
        {
            if (step.Op is PlOp.Save or PlOp.SaveList or PlOp.SaveRow)
            {
                saves++;
                var before = oracle.Store.Keys.ToList();

                if (!await SaveAsync(run, step, world, oracle, saves, broken))
                {
                    break;
                }

                // 消した行は、保存の後の Entity から外れている。ここに来た列では、判定役の店は本当の店と同じ
                savedRows = world.WithRowsBelow(
                    world.SavedRows().Concat(before.Except(oracle.Store.Keys))
                );
                stored.Save(savedRows);
                CheckNotices(world, notices, step, broken);
                continue;
            }

            if (oracle.RefusedAcceptance(step) is { } unsaved)
            {
                refusals++;

                if (!await RefusesAcceptanceAsync(step, unsaved, world, broken))
                {
                    break;
                }

                CheckNotices(world, notices, step, broken);
                continue;
            }

            var (asserted, accepted) = SaidStored(step, world, oracle, savedRows);
            oracle.Apply(step);

            try
            {
                await world.ApplyAsync(step);
            }
            catch (Exception ex) when (IsRefusal(ex))
            {
                broken.Add(
                    new(
                        PlRule.StoreMatchesScreen,
                        PlSymptom.Refused,
                        $"手 {step.Describe()} が断られた: {ex.Message}",
                        [step.Describe()]
                    )
                );
                break;
            }

            CheckNotices(world, notices, step, broken);
            stored.Assert(asserted);
            stored.Accept(accepted);

            if (IsAcceptance(step.Op))
            {
                await CheckStoredRowsAsync(world, stored, step, broken);
                CheckLostRows(world, oracle, $"{step.Describe()} の後", broken);
                CheckUntouchedRows(world, oracle, $"{step.Describe()} の後", broken);
            }

            if (
                step.Op
                is PlOp.AcceptSaved
                    or PlOp.AcceptList
                    or PlOp.AcceptChanges
                    or PlOp.AcceptChangesOnly
            )
            {
                CheckIntents(run, world, oracle, "受け入れの後", broken);
                await CheckAcceptedAsync(world, oracle, broken);
            }
        }

        return new PlOutcome(run, broken, refusals);
    }

    /// <summary>保存に出していない削除の受け入れが断られ、行も一覧も変わらないか</summary>
    /// <returns>続きの手を流せるか（受け入れてしまった列は、もう判定役と比べられない）</returns>
    private static async Task<bool> RefusesAcceptanceAsync(
        PlStep step,
        string row,
        PlWorld world,
        List<PlBreak> broken
    )
    {
        var before = Facts();

        try
        {
            await world.ApplyAsync(step);
        }
        catch (InvalidOperationException ex)
        {
            var changed = Facts().Except(before, StringComparer.Ordinal).ToList();

            if (changed.Count > 0)
            {
                Add(
                    $"{step.Describe()} が断ったのに変わった: {string.Join(", ", changed)}",
                    changed
                );
            }

            // 消す行が幾つかあれば、どれを名指ししてもよい
            if (!world.RowModels().Any(model => NamesKey(ex.Message, PlIds.KeyOf(model.Row))))
            {
                Add(
                    $"{step.Describe()} の断りが行を名指ししていない: {ex.Message}",
                    ["名指しなし"]
                );
            }

            return changed.Count == 0;
        }

        Add($"{step.Describe()} が、保存に出していない {row} の削除を受け入れた", [row]);
        return false;

        void Add(string detail, IReadOnlyList<string> rows) =>
            broken.Add(
                new(
                    PlRule.RefusesUnsavedAcceptance,
                    PlSymptom.Forgets,
                    detail,
                    [step.Op.ToString(), .. rows]
                )
            );

        // 行の控えと、一覧の中身の全部
        List<string> Facts() =>
            [
                .. world.RowModels().Select(model => $"{model.Row}={PlRowFacts.Read(model.Model)}"),
                .. world
                    .ListStates()
                    .Select(list =>
                        $"{list.List}=[{string.Join(" ", list.Shown)}] - [{string.Join(" ", list.Removed)}]"
                    ),
            ];
    }

    /// <summary>手が、店のことを言い切る行と、保存の結果を受け入れる行（手を当てる前の画面で決める）</summary>
    /// <param name="step">手</param>
    /// <param name="world">世界</param>
    /// <param name="oracle">判定役</param>
    /// <param name="saved">最後の保存に入った行と、そのとき下に居た行（削除は下の行ごと消す）</param>
    private static (IReadOnlyList<string> Asserted, IReadOnlyList<string> Accepted) SaidStored(
        PlStep step,
        PlWorld world,
        PlOracle oracle,
        IReadOnlyList<string> saved
    ) =>
        step.Op switch
        {
            // 何もしない口は、店のことも言い切らない
            _ when oracle.IgnoresHand(step) => ([], []),
            PlOp.MarkAdded
            or PlOp.MarkUnchanged
            or PlOp.AssignAdded
            or PlOp.AssignUnchanged
            or PlOp.AssignUpdated
            or PlOp.AcceptRowChangesOnly => ([step.Row!], []),
            PlOp.AcceptRowChanges => (world.WithRowsBelow([step.Row!]), []),
            PlOp.AcceptRemoved => (world.RemovedFrom(step.List!), []),
            PlOp.AcceptChanges => (world.RowsOnScreen(), []),
            PlOp.AcceptChangesOnly => (world.RootRows(), []),
            PlOp.AcceptSaved or PlOp.AcceptList => ([], saved),
            PlOp.AcceptSavedRow => (
                [],
                [.. world.WithRowsBelow([step.Row!]).Intersect(saved, StringComparer.Ordinal)]
            ),
            _ => ([], []),
        };

    /// <summary>全部の行が覚えている店の行と店での親を、本当の店と比べる</summary>
    private static async Task CheckStoredRowsAsync(
        PlWorld world,
        EditModelStoredRowCheck stored,
        PlStep step,
        List<PlBreak> broken
    )
    {
        var store = (await world.ReadStoreAsync()).ToDictionary(
            row => row.Key,
            row => row.Value.Parent,
            StringComparer.Ordinal
        );
        var wrong = stored.Compare(world.StoredRows(), store);

        if (wrong.Count > 0)
        {
            broken.Add(
                new(
                    PlRule.KnowsItsStoredRow,
                    PlSymptom.StoredRow,
                    $"{step.Describe()} の後: {string.Join(", ", wrong.Select(row => row.Detail))}",
                    [.. wrong.Select(row => $"{step.Op} {row.Detail}")]
                )
            );
        }
    }

    /// <summary>保存の結果か画面の変更を受け入れる手か（<see cref="PlOp.AcceptRemoved"/> は一覧の削除の予定だけを受け入れるので数えない）</summary>
    private static bool IsAcceptance(PlOp op) =>
        op
            is PlOp.AcceptSaved
                or PlOp.AcceptList
                or PlOp.AcceptSavedRow
                or PlOp.AcceptRowChanges
                or PlOp.AcceptRowChangesOnly
                or PlOp.AcceptChanges
                or PlOp.AcceptChangesOnly;

    /// <summary>手の間に状態が変わった行に、変更通知が正しく届いたか</summary>
    private static void CheckNotices(
        PlWorld world,
        EditModelStateNotices notices,
        PlStep step,
        List<PlBreak> broken
    )
    {
        var wrong = notices.Wrong(world.RowModels(), settlesOnce: IsAcceptance(step.Op));

        if (wrong.Count > 0)
        {
            broken.Add(
                new(
                    PlRule.StateChangesAreNotified,
                    PlSymptom.NotNotified,
                    $"{step.Describe()} の状態の通知が正しくない: {string.Join(", ", wrong)}",
                    [.. wrong.Select(row => $"{step.Op} {row}")]
                )
            );
        }
    }

    /// <summary>店から消えて、まだ戻っていない行が Removed か</summary>
    private static void CheckLostRows(
        PlWorld world,
        PlOracle oracle,
        string when,
        List<PlBreak> broken
    )
    {
        var wrong = oracle
            .LostRows()
            .Where(row => world.StateOf(row) != "Removed")
            .Select(row => $"{row}={world.StateOf(row)}")
            .ToList();

        if (wrong.Count > 0)
        {
            broken.Add(
                new(
                    PlRule.LostRowsAreRemoved,
                    PlSymptom.NotLost,
                    $"{when}、店から消えた行が Removed でない: {string.Join(", ", wrong)}",
                    [$"{when} {string.Join(" ", wrong)}"]
                )
            );
        }
    }

    /// <summary>何も書き換えておらず、店での親の下に居る行が Updated でないか</summary>
    private static void CheckUntouchedRows(
        PlWorld world,
        PlOracle oracle,
        string when,
        List<PlBreak> broken
    )
    {
        var wrong = oracle
            .UntouchedRowsAtHome()
            .Where(row => world.StateOf(row) == "Updated")
            .ToList();

        if (wrong.Count > 0)
        {
            broken.Add(
                new(
                    PlRule.UntouchedRowIsNotUpdated,
                    PlSymptom.Needless,
                    $"{when}、何も書き換えていない行が Updated: {string.Join(", ", wrong)}",
                    [$"{when} {string.Join(" ", wrong)}"]
                )
            );
        }
    }

    /// <summary>店と突き合わせない列を、断られるまで流す（製品が、断る以外の例外を投げないことだけを見る）</summary>
    private static async Task WalkAsync(PlRun run, PlWorld world)
    {
        foreach (var step in run.Steps)
        {
            try
            {
                await world.ApplyAsync(step);
            }
            catch (Exception ex) when (IsRefusal(ex))
            {
                return;
            }
        }
    }

    /// <summary>1 つの保存に、同じ行が 2 回出ていないか</summary>
    private static void CheckSavedOnce(PlWorld world, int number, List<PlBreak> broken)
    {
        var twice = world
            .SavedRows()
            .GroupBy(row => row, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .Order(StringComparer.Ordinal)
            .ToList();

        if (twice.Count > 0)
        {
            broken.Add(
                new(
                    PlRule.SavesEachRowOnce,
                    PlSymptom.Twice,
                    $"保存 {number} に同じ行が 2 回出た: {string.Join(", ", twice)}",
                    [$"保存 {number}", .. twice]
                )
            );
        }
    }

    /// <summary>保存し、保存の前の答えと、保存の後の店を比べる</summary>
    /// <returns>続きの手を流せるか</returns>
    private static async Task<bool> SaveAsync(
        PlRun run,
        PlStep save,
        PlWorld world,
        PlOracle oracle,
        int number,
        List<PlBreak> broken
    )
    {
        CheckTracked(
            world,
            oracle,
            $"保存 {number} の前",
            number == 1 ? PlSymptom.TrackedBeforeSave : PlSymptom.TrackedAfterAccept,
            broken
        );

        CheckIntents(run, world, oracle, $"保存 {number} の前", broken);
        CheckLostRows(world, oracle, $"保存 {number} の前", broken);
        CheckUntouchedRows(world, oracle, $"保存 {number} の前", broken);
        var refused = save.Op == PlOp.Save ? oracle.RefusedRow : null;

        // 直し忘れの保存は断られるのが正しい答えなので、変更の有無でなく保存の結果で見る
        if (save.Op == PlOp.Save && refused is null && !world.HasChanges())
        {
            var pending = Differences(oracle.Expected(), oracle.Store);

            if (pending.Count > 0)
            {
                broken.Add(
                    new(
                        PlRule.NoSilentDifference,
                        PlSymptom.Silent,
                        $"保存 {number} の前に変更なしと答えたが、店と違う: {string.Join(", ", pending)}",
                        pending
                    )
                );
            }
        }

        try
        {
            await world.ApplyAsync(save);
        }
        catch (Exception ex) when (IsRefusal(ex))
        {
            if (refused is null)
            {
                broken.Add(
                    new(
                        run.RestoresTarget && number > 1
                            ? PlRule.RestoredWithRowsBelow
                            : PlRule.StoreMatchesScreen,
                        PlSymptom.Refused,
                        $"保存 {number} が断られた: {ex.Message}",
                        [$"保存 {number}", .. NamedRows(ex.Message, oracle)]
                    )
                );
            }
            else if (!NamesKey(ex.Message, PlIds.KeyOf(refused)))
            {
                broken.Add(
                    new(
                        PlRule.ForgottenKeyIsRefused,
                        PlSymptom.Refused,
                        $"保存 {number} の断りが {refused} を名指ししていない: {ex.Message}",
                        [$"保存 {number}", refused, .. NamedRows(ex.Message, oracle)]
                    )
                );
            }

            return false;
        }

        CheckSavedOnce(world, number, broken);

        if (refused is not null)
        {
            var store = Text(await world.ReadStoreAsync());
            broken.Add(
                new(
                    PlRule.ForgottenKeyIsRefused,
                    PlSymptom.Succeeded,
                    $"保存 {number} が {refused} の外部キーの直し忘れかキーの打ち替えを断らず成功した。店: {store}",
                    [$"保存 {number}", refused, store]
                )
            );
            return false;
        }

        oracle.Apply(save);
        var actual = await world.ReadStoreAsync();
        var differences = Differences(oracle.Store, actual);

        if (differences.Count == 0)
        {
            return true;
        }

        var restored =
            run.RestoresTarget
            && number > 1
            && oracle
                .Store.Where(row => !actual.TryGetValue(row.Key, out var at) || at != row.Value)
                .All(row => IsBelow(row.Key, run.Target, oracle.Store))
            && actual.Keys.All(oracle.Store.ContainsKey);
        broken.Add(
            new(
                restored ? PlRule.RestoredWithRowsBelow : PlRule.StoreMatchesScreen,
                oracle.Store.Keys.Except(actual.Keys).Any() ? PlSymptom.Vanished
                    : actual.Keys.Except(oracle.Store.Keys).Any() ? PlSymptom.Remained
                    : PlSymptom.Changed,
                $"保存 {number} の後の店が違う（期待 → 実際）: {string.Join(", ", differences)}",
                [$"保存 {number}", .. differences]
            )
        );
        return false;
    }

    /// <summary>受け入れの後の、行の状態と店を比べる</summary>
    private static async Task CheckAcceptedAsync(
        PlWorld world,
        PlOracle oracle,
        List<PlBreak> broken
    )
    {
        CheckTracked(world, oracle, "受け入れの後", PlSymptom.TrackedAfterAccept, broken);
        var stored = await world.ReadStoreAsync();

        foreach (var (row, _, underRemoved) in world.VisibleRows())
        {
            var state = world.StateOf(row);

            if (underRemoved || state == "Removed")
            {
                continue;
            }

            if ((state == "Added") == stored.ContainsKey(row))
            {
                broken.Add(
                    new(
                        PlRule.NoSilentDifference,
                        PlSymptom.State,
                        $"受け入れの後の {row} が {state} だが、店に{(stored.ContainsKey(row) ? "ある" : "無い")}",
                        [$"{row}={state}"]
                    )
                );
            }
        }
    }

    /// <summary>一覧に見えている行・覚えた行・見せる一覧の変更の有無・Removed の行が、画面の意図と一致するか（族「持ち主」だけ）</summary>
    private static void CheckIntents(
        PlRun run,
        PlWorld world,
        PlOracle oracle,
        string when,
        List<PlBreak> broken
    )
    {
        if (run.Family != PlFamilies.Owners)
        {
            return;
        }

        foreach (var (list, shown, removed, hasChanges) in world.ListStates())
        {
            var held = oracle.ItemsOf(list).Order(StringComparer.Ordinal).ToList();

            if (!oracle.HasOldRows(list) && !shown.SequenceEqual(held))
            {
                var text = $"[{string.Join(" ", held)}] → [{string.Join(" ", shown)}]";
                broken.Add(
                    new(
                        PlRule.ShowsWhatStays,
                        PlSymptom.Shown,
                        $"{when}の {list} に見えている行が違う（期待 → 実際）: {text}",
                        [$"{when} {list} {text}"]
                    )
                );
            }

            var expected = oracle.TrackedBy(list);

            if (!removed.SequenceEqual(expected))
            {
                var text = $"[{string.Join(" ", expected)}] → [{string.Join(" ", removed)}]";
                broken.Add(
                    new(
                        PlRule.TracksWhatItDeletes,
                        PlSymptom.Tracks,
                        $"{when}の {list} の RemovedItems が違う（期待 → 実際）: {text}",
                        [$"{when} {list} {text}"]
                    )
                );
            }

            if (list is PlIds.View1 or PlIds.View2 && hasChanges != oracle.ListHasChanges(list))
            {
                broken.Add(
                    new(
                        PlRule.ViewKnowsItsChanges,
                        PlSymptom.ViewChanges,
                        $"{when}の {list} の HasChanges が {hasChanges}",
                        [$"{when} {list}={hasChanges}"]
                    )
                );
            }
        }

        var unasked = world.RemovedStateRows().Where(row => !oracle.MayBeRemoved(row)).ToList();

        if (unasked.Count > 0)
        {
            broken.Add(
                new(
                    PlRule.RemovedOnlyWhenAsked,
                    PlSymptom.Unasked,
                    $"{when}に、頼んでいない行が Removed: {string.Join(", ", unasked)}",
                    [$"{when} {string.Join(" ", unasked)}"]
                )
            );
        }
    }

    /// <summary>全部の一覧の <c>RemovedItems</c> の行が Removed か</summary>
    private static void CheckTracked(
        PlWorld world,
        PlOracle oracle,
        string when,
        string symptom,
        List<PlBreak> broken
    )
    {
        foreach (var (list, row, state) in world.TrackedButNotRemoved())
        {
            // ほかの一覧が今その行を持っている間は、外した一覧が覚えるだけで、行に印は付かない
            if (oracle.IsHeldBesides(list, row))
            {
                continue;
            }

            broken.Add(
                new(
                    PlRule.TrackedRowsAreRemoved,
                    symptom,
                    $"{when}に {list} の RemovedItems の {row} が {state}",
                    [$"{when} {list} {row}={state}"]
                )
            );
        }
    }

    /// <summary>製品が手か保存を断った例外か（競合の例外は生成の名前空間ごとに型が分かれるので、名前で見る）</summary>
    private static bool IsRefusal(Exception ex) =>
        ex is InvalidOperationException || ex.GetType().Name == "SaveConflictException";

    /// <summary>文がキーを、ほかの数の一部でなく名指ししているか</summary>
    private static bool NamesKey(string message, int key) =>
        message
            .Split([.. message.Where(letter => !char.IsAsciiDigit(letter)).Distinct()])
            .Contains(key.ToString(CultureInfo.InvariantCulture));

    /// <summary>断りの文がキーで名指しした行（店か画面の意図にある行。並びは Id の順）</summary>
    private static IEnumerable<string> NamedRows(string message, PlOracle oracle) =>
        oracle
            .Store.Keys.Union(oracle.Expected().Keys)
            .Where(row => NamesKey(message, PlIds.KeyOf(row)))
            .Order(StringComparer.Ordinal);

    /// <summary>行が、店で別の行の下にあるか</summary>
    private static bool IsBelow(
        string row,
        string ancestor,
        IReadOnlyDictionary<string, PlStored> store
    )
    {
        for (
            var parent = store[row].Parent;
            parent is not null;
            parent = store.TryGetValue(parent, out var at) ? at.Parent : null
        )
        {
            if (parent == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>2 つの店の違い（外部キーを添えた「子&gt;親=値」で書く）</summary>
    private static List<string> Differences(
        IReadOnlyDictionary<string, PlStored> expected,
        IReadOnlyDictionary<string, PlStored> actual
    ) =>
        [
            .. expected
                .Keys.Union(actual.Keys)
                .Order(StringComparer.Ordinal)
                .Where(row => expected.GetValueOrDefault(row) != actual.GetValueOrDefault(row))
                .Select(row =>
                    $"{Text(row, expected.GetValueOrDefault(row))} → {Text(row, actual.GetValueOrDefault(row))}"
                ),
        ];

    /// <summary>店の中身の表記</summary>
    private static string Text(IReadOnlyDictionary<string, PlStored> store) =>
        string.Join(
            " ",
            store
                .OrderBy(row => row.Key, StringComparer.Ordinal)
                .Select(row => Text(row.Key, row.Value))
        );

    /// <summary>行の表記</summary>
    private static string Text(string row, PlStored? stored) =>
        stored is null ? $"{row} なし" : $"{row}>{stored.Parent ?? "-"}={stored.Value}";
}
