using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Runtime;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>フックの網の判定</summary>
internal enum HookJudgement
{
    /// <summary>フックが入れた手は、同じ手をフックの外で入れて保存したのと同じ結果になる</summary>
    SameAsByHand,

    /// <summary>どの実装先も QuickER 版と同じ結果になる</summary>
    SameAcrossBackends,

    /// <summary>続けて保存すると、手が残した分だけを書き、その次は何も書かない</summary>
    Settles,

    /// <summary>変更なしの行の値は、保存先の行と同じになる</summary>
    UnchangedIsStored,

    /// <summary>
    /// Before が保存済みの行の主キーを変えた保存と、After が保存の書いた行・消す行の主キーを変えた保存は、断って何も書かない。
    /// Before の例外は行を名指しし、手元の行の主キーは始めの値へ戻る
    /// </summary>
    RefusesRekey,

    /// <summary>足した子は、親のキーを持って保存される</summary>
    SavesAddedChild,

    /// <summary>子の Before が新しい親の主キーを変えても、手元で入れた子の外部キーは書き換えない</summary>
    KeepsGivenForeignKey,

    /// <summary>
    /// リモートのサーバーは子を List で持つので、手元の配列の子へサーバーのフックが付けた削除を断らずに消す。手元の配列からは外せず、
    /// 子は印の付いたまま残るので、次の保存は送る前に断る
    /// </summary>
    RemoteKeepsDeletedChildInArray,
}

/// <summary>判定から外した理由（外した組は理由ごとに数えて出力する）</summary>
internal enum HookExcuse
{
    /// <summary>フックが、この保存の書かない行に、印を付けずに値を入れた（docs：その保存では書かない）</summary>
    ValueOfUnwrittenRow,

    /// <summary>QuickER 版の答えそのものが、ほかの判定で期待と違う</summary>
    QuickErIsWrong,

    /// <summary>インメモリは外部キーを検査しない（docs のグラフ保存の節）</summary>
    InMemoryIgnoresForeignKeys,

    /// <summary>EF Core は、追跡している行の主キーの変更を断る（docs に答えが無い）</summary>
    EfCoreRefusesKeyChange,

    /// <summary>EF Core は、行の無い削除を競合として報告する（docs の行の削除の節）</summary>
    EfCoreReportsMissingRow,

    /// <summary>リモートの応答は、サーバーのフックが足した行を運ばない（docs のリモートの節）</summary>
    RemoteDropsAddedRow,

    /// <summary>リモートは、断られた保存でサーバーのフックが書いた値を返さない（docs のリモートの節）</summary>
    RemoteDropsRefusedValues,

    /// <summary>リモートの応答は、変更が無いまま親と一緒に消えた行の値を運ばない（docs のリモートの節）</summary>
    RemoteDropsCascadedValues,

    /// <summary>
    /// リモートのサーバーは子を List で持つので、手元で配列でも、サーバーのフックが付けた削除の印を断らない
    /// （答えは <see cref="HookJudgement.RemoteKeepsDeletedChildInArray"/> が確かめる）
    /// </summary>
    RemoteHoldsList,
}

/// <summary>期待と違った 1 組</summary>
/// <param name="Case">組</param>
/// <param name="Backend">実装先</param>
/// <param name="Judgement">判定</param>
/// <param name="Difference">違いの種類</param>
/// <param name="Expected">期待した様子</param>
/// <param name="Actual">実際の様子</param>
internal sealed record HookMismatch(
    HookCase Case,
    HookBackend Backend,
    HookJudgement Judgement,
    string Difference,
    string Expected,
    string Actual
);

/// <summary>1 組の判定の結果</summary>
/// <param name="Mismatches">期待と違った所</param>
/// <param name="Excused">判定から外した理由（実装先と判定ごとに 1 つ）</param>
/// <param name="Judged">比べた判定（比べるたびに 1 つ）</param>
internal sealed record HookVerdict(
    IReadOnlyList<HookMismatch> Mismatches,
    IReadOnlyList<HookExcuse> Excused,
    IReadOnlyList<HookJudgement> Judged
);

/// <summary>フックの網の判定役</summary>
/// <remarks>
/// <para>
/// 保存の結果を自分で計算しない。同じ手をフックの外で入れた保存・ほかの実装先・続けた保存と比べ、比べるだけでは全部の
/// 実装先が同じように誤る形を見逃すので、主キーの変更と足した子だけは期待を手で書く。
/// </para>
/// <para>
/// 断り方（例外の種類と文）は実装先で違ってよいので、通ったか断ったかだけを比べる。書いた行の数も、置き換えの数え方が
/// 実装先で違う（docs のグラフ保存の節）ので比べない。
/// </para>
/// </remarks>
internal sealed class SaveHookGridJudge
{
    private const int Saves = 3;

    private readonly HookCase _case;
    private readonly List<HookMismatch> _mismatches = [];
    private readonly List<HookExcuse> _excused = [];
    private readonly List<HookJudgement> _judged = [];

    private SaveHookGridJudge(HookCase hookCase) => _case = hookCase;

    /// <summary>組を全部の実装先で流し、期待と違う所を返す</summary>
    public static async Task<HookVerdict> RunAsync(
        HookWorld world,
        HookCase hookCase,
        SaveAnswerLog log,
        CancellationToken cancellationToken
    )
    {
        var judge = new SaveHookGridJudge(hookCase);
        IReadOnlyList<HookSave>? ado = null;

        foreach (var backend in SaveHookGrid.Backends)
        {
            var saves = await world.RunAsync(backend, hookCase, Saves, null, cancellationToken);
            log.Write(() => HookSave.LineOf(backend, hookCase, saves));

            if (ado is not null)
            {
                judge.CompareWithQuickEr(backend, ado, saves);
            }

            await judge.CompareWithHandAsync(world, backend, saves, cancellationToken);
            judge.JudgeSaves(backend, saves);
            await judge.JudgeRemovedFromArrayAsync(world, backend, saves, cancellationToken);
            ado ??= saves;
        }

        return new HookVerdict(judge._mismatches, judge._excused, judge._judged);
    }

    private void CompareWithQuickEr(
        HookBackend backend,
        IReadOnlyList<HookSave> ado,
        IReadOnlyList<HookSave> saves
    )
    {
        if (_mismatches.Any(mismatch => mismatch.Backend == HookBackend.AdoSqlite))
        {
            _excused.Add(HookExcuse.QuickErIsWrong);
            return;
        }

        switch (backend)
        {
            case HookBackend.Remote when RemovesFromArray:
                _excused.Add(HookExcuse.RemoteHoldsList);
                return;
            case HookBackend.InMemory
                when ado.Any(save => save.Answer == HookSave.ForeignKey)
                    || (
                        _case is { IsRekey: true, RekeysStoredBefore: false } && _case.DeletesTarget
                    ):
                _excused.Add(HookExcuse.InMemoryIgnoresForeignKeys);
                return;
            case HookBackend.EfCoreSqlite
                when _case is { IsRekey: true, RekeysStoredBefore: false }:
                _excused.Add(HookExcuse.EfCoreRefusesKeyChange);
                return;
            case HookBackend.EfCoreSqlite
                when _case is { Move: HookMove.Remove, Target: RowState.Added }:
                _excused.Add(HookExcuse.EfCoreReportsMissingRow);
                return;
        }

        Compare(HookJudgement.SameAcrossBackends, backend, ado, saves, 0);
    }

    private async Task CompareWithHandAsync(
        HookWorld world,
        HookBackend backend,
        IReadOnlyList<HookSave> saves,
        CancellationToken cancellationToken
    )
    {
        // 保存済みの行の主キーの変更は断るのが期待で、手で変えてから保存する形とは違う（期待は手で書いてある）
        if (
            _case.Timing == HookTiming.ByHand
            || _case is { IsRekey: true, Timing: HookTiming.After }
            || _case.RekeysStoredBefore
        )
        {
            return;
        }

        if (_case.IsRekey && backend == HookBackend.EfCoreSqlite)
        {
            _excused.Add(HookExcuse.EfCoreRefusesKeyChange);
            return;
        }

        // 手で変えた親と子の食い違いは書く前に断られるが、フックが変えたキーの期待は別に決まっている（手で書いてある）
        if (_case is { IsRekey: true, Place: HookPlace.Parent })
        {
            return;
        }

        if (backend == HookBackend.Remote && _case.IsDeferredChild)
        {
            _excused.Add(HookExcuse.RemoteDropsAddedRow);
            return;
        }

        if (backend == HookBackend.Remote && RemovesFromArray)
        {
            _excused.Add(HookExcuse.RemoteHoldsList);
            return;
        }

        if (
            backend == HookBackend.EfCoreSqlite
            && _case is { Move: HookMove.Remove, Target: RowState.Added, DeletesTarget: true }
        )
        {
            _excused.Add(HookExcuse.EfCoreReportsMissingRow);
            return;
        }

        // 次の保存まで残る手は、保存の後に手で入れた形と比べる
        var first = _case.LeavesWork || _case.Timing == HookTiming.After ? 1 : 0;
        var control = await world.RunAsync(backend, ByHandCase(), Saves, first, cancellationToken);

        Compare(HookJudgement.SameAsByHand, backend, control, saves, first);
    }

    /// <summary>手元で配列の子を、サーバーのフックが消したリモートの保存を確かめる（1 回目の DB の行は、子を List で持つ直結と同じ）</summary>
    private async Task JudgeRemovedFromArrayAsync(
        HookWorld world,
        HookBackend backend,
        IReadOnlyList<HookSave> saves,
        CancellationToken cancellationToken
    )
    {
        if (backend != HookBackend.Remote || !RemovesFromArray)
        {
            return;
        }

        _judged.Add(HookJudgement.RemoteKeepsDeletedChildInArray);
        var list = await world.RunAsync(
            HookBackend.AdoSqlite,
            _case with
            {
                Shape = _case.Shape with { Array = false },
            },
            1,
            null,
            cancellationToken
        );
        var (first, second) = (saves[0], saves[1]);
        var difference =
            !first.IsAccepted || !list[0].IsAccepted ? "1 回目を断る"
            : first.Stored != list[0].Stored ? "1 回目の DB の行"
            : first
                .Graph.Split(' ')
                .Count(row =>
                    row.StartsWith('c') && row.EndsWith("/Removed", StringComparison.Ordinal)
                ) != 1
                ? "消した子が手元に印付きで残らない"
            : second.Answer != HookSave.RefusedGraph || second.Stored != first.Stored
                ? "2 回目を断らない"
            : null;

        if (difference is not null)
        {
            Add(HookJudgement.RemoteKeepsDeletedChildInArray, backend, difference, list, saves);
        }
    }

    /// <summary>この保存が消す子を、残す親の配列から外せない手か（直結は断る）</summary>
    private bool RemovesFromArray =>
        _case is { Timing: HookTiming.Before, Move: HookMove.Remove, Shape.Array: true }
        && !_case.TargetIsRoot
        && !_case.DeletesTarget
        && !_case.IsDeferredRemoval;

    /// <summary>フックの外で入れる手（After が保存の書いた行の値を変えると、保存は印が無くてももう一度書く）</summary>
    private HookCase ByHandCase() =>
        _case is { Timing: HookTiming.After, Move: HookMove.Edit }
        && _case.Target != RowState.Unchanged
            ? _case with
            {
                Move = HookMove.EditMarked,
            }
            : _case;

    /// <summary>保存ごとに、通ったか・DB の行・グラフの行を比べる（最初に違った所だけを返す）</summary>
    private void Compare(
        HookJudgement judgement,
        HookBackend backend,
        IReadOnlyList<HookSave> expected,
        IReadOnlyList<HookSave> actual,
        int from
    )
    {
        _judged.Add(judgement);

        for (var index = from; index < Saves; index++)
        {
            var (left, right) = (expected[index], actual[index]);
            var graphExcuse = left.Graph == right.Graph ? null : GraphExcuse(backend, right);
            var difference =
                left.IsAccepted != right.IsAccepted ? $"{left.Answer} → {right.Answer}"
                : left.Stored != right.Stored ? "DB の行"
                : left.Graph != right.Graph && graphExcuse is null ? "グラフの行"
                : null;

            if (difference is not null)
            {
                Add(judgement, backend, $"{index + 1} 回目 {difference}", expected, actual);
                return;
            }

            if (graphExcuse is { } excuse)
            {
                // 手元のグラフが違うので、続く保存も違ってよい
                _excused.Add(excuse);
                return;
            }
        }
    }

    /// <summary>グラフの行が違ってよい理由（無ければ null）</summary>
    private HookExcuse? GraphExcuse(HookBackend backend, HookSave save) =>
        backend != HookBackend.Remote || _case.Timing == HookTiming.ByHand ? null
        : !save.IsAccepted ? HookExcuse.RemoteDropsRefusedValues
        : _case.Move == HookMove.AddChild ? HookExcuse.RemoteDropsAddedRow
        : _case is { Place: HookPlace.Child, Operation: SaveOperation.Delete }
        && _case.Target == RowState.Unchanged
            ? HookExcuse.RemoteDropsCascadedValues
        : null;

    /// <summary>1 つの実装先の続けた保存を、手で書いた期待と、続けた保存どうしで確かめる</summary>
    private void JudgeSaves(HookBackend backend, IReadOnlyList<HookSave> saves)
    {
        var (first, second, third) = (saves[0], saves[1], saves[2]);

        if (_case is { Timing: HookTiming.After, IsRekey: true } && IsWritten)
        {
            _judged.Add(HookJudgement.RefusesRekey);

            if (first.IsAccepted)
            {
                Add(HookJudgement.RefusesRekey, backend, "断らない", saves, saves);
            }
        }

        if (_case.RekeysStoredBefore)
        {
            _judged.Add(HookJudgement.RefusesRekey);
            var difference =
                first.IsAccepted ? "断らない"
                : first.Stored != first.StoredBefore ? "書いた行が残る"
                : first.Answer != RekeyAnswerOf(backend) ? $"断り方が違う {first.Answer}"
                : first
                    .Graph.Split(' ')
                    .Any(row => row.StartsWith(RekeyedRow, StringComparison.Ordinal))
                    ? "変えた主キーが手元に残る"
                : null;

            if (difference is not null)
            {
                Add(HookJudgement.RefusesRekey, backend, difference, saves, saves);
            }
        }
        else if (_case is { Timing: HookTiming.Before, IsRekey: true, Place: HookPlace.Parent })
        {
            JudgeRekeyedParent(backend, saves);
        }

        if (!first.IsAccepted)
        {
            return;
        }

        if (_case.Move == HookMove.AddChild && !_case.DeletesTarget)
        {
            JudgeAddedChild(backend, saves);
        }

        if (second.IsAccepted)
        {
            _judged.Add(HookJudgement.Settles);

            if (!_case.LeavesWork && (second.Count != 0 || second.Stored != first.Stored))
            {
                Add(HookJudgement.Settles, backend, "2 回目が書く", saves, saves);
            }
            else if (!third.IsAccepted || third.Count != 0 || third.Stored != second.Stored)
            {
                Add(HookJudgement.Settles, backend, "3 回目が書く", saves, saves);
            }
        }

        if (first.Stale > 0 && _case.LeavesUnsavedValue)
        {
            _excused.Add(HookExcuse.ValueOfUnwrittenRow);
            return;
        }

        _judged.Add(HookJudgement.UnchangedIsStored);

        if (first.Stale > 0)
        {
            Add(HookJudgement.UnchangedIsStored, backend, "変更なしの行が違う", saves, saves);
        }
    }

    private void JudgeAddedChild(HookBackend backend, IReadOnlyList<HookSave> saves)
    {
        if (backend == HookBackend.Remote && _case.IsDeferredChild)
        {
            _excused.Add(HookExcuse.RemoteDropsAddedRow);
            return;
        }

        _judged.Add(HookJudgement.SavesAddedChild);
        var saved = saves[_case.IsDeferredChild ? 1 : 0];
        var parent = _case.Place == HookPlace.LaterRoot ? 2 : 1;

        if (!saved.Stored.Split(' ').Contains($"c{HookWorld.NewChild}=new@{parent}"))
        {
            Add(
                HookJudgement.SavesAddedChild,
                backend,
                "親のキーを持って保存されない",
                saves,
                saves
            );
        }
    }

    /// <summary>Before が主キーを変えた保存済みの行を名指しして断った答え（リモートの例外はサーバーの文を運ばない）</summary>
    private string RekeyAnswerOf(HookBackend backend) =>
        backend == HookBackend.Remote
            ? "remote-500"
            : HookSave.RekeyedAnswer(
                _case.TargetIsRoot,
                HookWorld.NewKeyOf(_case.Move, _case.TargetIsRoot)
            );

    /// <summary>手の入れたキーを持つ行の、グラフの表記の始まり（始めのグラフは、このキーの行を持たない）</summary>
    private string RekeyedRow =>
        $"{(_case.TargetIsRoot ? 'p' : 'c')}{HookWorld.NewKeyOf(_case.Move, _case.TargetIsRoot)}=";

    /// <summary>子の Before が、新しい親の主キーを変えた 1 回目の保存を確かめる（子の外部キーは、どの組も手元で 1 を入れてある）</summary>
    private void JudgeRekeyedParent(HookBackend backend, IReadOnlyList<HookSave> saves)
    {
        _judged.Add(HookJudgement.KeepsGivenForeignKey);

        if (
            _case.Operation != SaveOperation.Delete
            && !saves[0]
                .Graph.Split(' ')
                .Any(row =>
                    row.StartsWith("c11=", StringComparison.Ordinal)
                    && row.Contains("@1/", StringComparison.Ordinal)
                )
        )
        {
            Add(
                HookJudgement.KeepsGivenForeignKey,
                backend,
                "手元で入れた外部キーが変わる",
                saves,
                saves
            );
        }
    }

    /// <summary>保存が、先の行に文を流すか（先の親を消す保存は、保存先に無い行には流さない）</summary>
    private bool IsWritten =>
        _case.DeletesTarget ? _case.Target != RowState.Added : _case.Target != RowState.Unchanged;

    private void Add(
        HookJudgement judgement,
        HookBackend backend,
        string difference,
        IReadOnlyList<HookSave> expected,
        IReadOnlyList<HookSave> actual
    ) =>
        _mismatches.Add(
            new HookMismatch(
                _case,
                backend,
                judgement,
                difference,
                string.Join(" ‖ ", expected),
                string.Join(" ‖ ", actual)
            )
        );
}
