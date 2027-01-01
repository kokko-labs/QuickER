using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Runtime;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>足した行の網の判定</summary>
internal enum AddedRowJudgement
{
    /// <summary>飛ばした行は書かれず、直結の保存は飛ばした操作として、リモートの保存は件数だけを知らせる</summary>
    SkipLeavesRow,

    /// <summary>例外と、すべての操作を必須にした保存の断りは、何も書かない</summary>
    RefusalWritesNothing,

    /// <summary>通した行は、印のとおりに書かれる</summary>
    ProceedWritesRow,

    /// <summary>消す親の子を聞き始めた後に足した行には、保存が触れない（親が消えるので、次の保存も扱わない）</summary>
    DeletedParentIgnoresRow,

    /// <summary>フックが足した行は、同じ行をフックの外で足して保存したのと同じ答え（断り方を含む）・DB の行・手元の印になる</summary>
    SameAsByHand,

    /// <summary>どの実装先も QuickER 版と同じ結果になる</summary>
    SameAcrossBackends,
}

/// <summary>期待と違った 1 組</summary>
internal sealed record AddedRowMismatch(
    HookCase Case,
    HookBackend Backend,
    AddedRowJudgement Judgement,
    string Difference,
    string Expected,
    string Actual
);

/// <summary>足した行の網の判定役</summary>
/// <remarks>
/// 期待は docs の Save フックの節から手で書く：Before は保存するすべての行について走る・飛ばした行だけが書かれない・例外は
/// 保存全体を巻き戻す・リモートは直結と同じ。リモートの応答は足した行を運ばない（docs のリモートの節）ので、リモートは
/// 1 回目の保存だけを比べ、手で足した保存とは、足した行を除いた手元の行も比べる。
/// </remarks>
internal static class SaveHookAddedRowsJudge
{
    private const int Saves = 3;

    /// <summary>組を全部の実装先で流し、期待と違う所を返す</summary>
    public static async Task<IReadOnlyList<AddedRowMismatch>> RunAsync(
        HookWorld world,
        HookCase hookCase,
        Action<AddedRowJudgement> judged,
        SaveAnswerLog log,
        CancellationToken cancellationToken
    )
    {
        var mismatches = new List<AddedRowMismatch>();
        IReadOnlyList<HookSave>? ado = null;

        // 歩き終えた親に足した行は、次の保存が扱う
        var reached = hookCase.IsDeferredChild ? 1 : 0;
        var isIgnored = IsAddedToDeletedParent(hookCase);

        foreach (var backend in SaveHookGrid.Backends.Append(HookBackend.RemoteInMemory))
        {
            var isRemote = backend is HookBackend.Remote or HookBackend.RemoteInMemory;
            var saves = await world.RunAsync(backend, hookCase, Saves, null, cancellationToken);
            log.Write(() => HookSave.LineOf(backend, hookCase, saves));

            if (!hookCase.DeletesTarget && !(isRemote && reached > 0))
            {
                JudgeAnswer(backend, saves[reached], isRemote);
            }

            if (isIgnored)
            {
                judged(AddedRowJudgement.DeletedParentIgnoresRow);
                var kept = saves.All(save => save.IsAccepted && KeepsRow(save));

                if (!kept)
                {
                    mismatches.Add(
                        new(
                            hookCase,
                            backend,
                            AddedRowJudgement.DeletedParentIgnoresRow,
                            "行に触れる",
                            "",
                            string.Join(" ‖ ", saves)
                        )
                    );
                }
            }

            if (ado is not null)
            {
                Compare(
                    AddedRowJudgement.SameAcrossBackends,
                    backend,
                    ado,
                    saves,
                    0,
                    isRemote ? 1 : Saves,
                    isRemote
                );
            }

            if (!isIgnored && !(isRemote && reached > 0))
            {
                var byHand = await world.RunAsync(
                    backend,
                    hookCase,
                    Saves,
                    reached,
                    cancellationToken
                );
                Compare(
                    AddedRowJudgement.SameAsByHand,
                    backend,
                    byHand,
                    saves,
                    reached,
                    isRemote ? 1 : Saves,
                    isRemote
                );
            }

            ado ??= saves;
        }

        return mismatches;

        void JudgeAnswer(HookBackend backend, HookSave save, bool isRemote)
        {
            var added = hookCase.Added!;
            var parent = hookCase.Place == HookPlace.LaterRoot ? 2 : 1;
            var rows = save.Stored.Split(' ');

            switch (added)
            {
                case { Answer: HookAnswer.Throw } or { RequiresAll: true }:
                    Expect(
                        AddedRowJudgement.RefusalWritesNothing,
                        !save.IsAccepted && save.Stored == save.StoredBefore,
                        save.IsAccepted ? "断らない" : "書いた行が残る"
                    );
                    break;
                case { Answer: HookAnswer.Skip }:
                    Expect(
                        AddedRowJudgement.SkipLeavesRow,
                        save.IsAccepted
                            && KeepsRow(save)
                            && (
                                isRemote
                                    ? save is { UnsentSkipped: 1, Skipped: "" }
                                    : save.UnsentSkipped == 0
                                        && save.Skipped.EndsWith(
                                            $"/{Operation(added.State)}/{HookAddedRow.SkipReason}",
                                            StringComparison.Ordinal
                                        )
                            ),
                        !save.IsAccepted ? $"accepted → {save.Answer}"
                            : isRemote && save.UnsentSkipped != 1 ? "飛ばした数"
                            : save.Skipped.Length == 0 && !isRemote ? "飛ばさない"
                            : "行が変わる"
                    );
                    break;
                default:
                    Expect(
                        AddedRowJudgement.ProceedWritesRow,
                        save.IsAccepted
                            && (
                                added.State == RowState.Updated
                                    ? rows.Contains($"c{HookWorld.OtherChild}=edited@{parent}")
                                    : !rows.Any(row =>
                                        row.StartsWith(
                                            $"c{HookWorld.OtherChild}=",
                                            StringComparison.Ordinal
                                        )
                                    )
                            ),
                        save.IsAccepted ? "書かない" : $"accepted → {save.Answer}"
                    );
                    break;
            }

            void Expect(AddedRowJudgement judgement, bool holds, string difference)
            {
                judged(judgement);

                if (!holds)
                {
                    mismatches.Add(
                        new(hookCase, backend, judgement, difference, "", save.ToString())
                    );
                }
            }
        }

        // 足した行の代わりになる、足していない側の手元の行
        static string WithoutAddedRow(string graph) =>
            string.Join(
                ' ',
                graph
                    .Split(' ')
                    .Where(row =>
                        !row.StartsWith($"c{HookWorld.OtherChild}=", StringComparison.Ordinal)
                        && !row.StartsWith($"c{HookWorld.NewChild}=", StringComparison.Ordinal)
                    )
            );

        void Compare(
            AddedRowJudgement judgement,
            HookBackend backend,
            IReadOnlyList<HookSave> expected,
            IReadOnlyList<HookSave> actual,
            int from,
            int to,
            bool isRemote
        )
        {
            judged(judgement);
            var isByHand = judgement == AddedRowJudgement.SameAsByHand;

            for (var index = from; index < to; index++)
            {
                var (left, right) = (expected[index], actual[index]);
                var isSameAnswer = isByHand
                    ? left.Answer == right.Answer
                    : left.IsAccepted == right.IsAccepted;
                var difference =
                    !isSameAnswer ? $"{left.Answer} → {right.Answer}"
                    : left.Stored != right.Stored ? "DB の行"
                    : isRemote
                        ? isByHand && WithoutAddedRow(left.Graph) != WithoutAddedRow(right.Graph)
                                ? "グラフの行"
                            : null
                    : left.Skipped != right.Skipped ? "飛ばした操作"
                    : left.Graph != right.Graph ? "グラフの行"
                    : null;

                if (difference is not null)
                {
                    mismatches.Add(
                        new(
                            hookCase,
                            backend,
                            judgement,
                            $"{index + 1} 回目 {difference}",
                            string.Join(" ‖ ", expected),
                            string.Join(" ‖ ", actual)
                        )
                    );
                    return;
                }
            }
        }
    }

    /// <summary>消す親の子を聞き始めた後に、その親へ足す手か（消す行は、子から順にフックが走る）</summary>
    private static bool IsAddedToDeletedParent(HookCase hookCase) =>
        hookCase.DeletesTarget
        && (
            hookCase.Timing == HookTiming.After
            || (
                hookCase.Operation == SaveOperation.Delete
                && hookCase.Place is HookPlace.SelfRoot or HookPlace.Parent or HookPlace.EarlierRoot
            )
        );

    /// <summary>足した行が DB へ書かれず、保存済みの行も元のままか</summary>
    private static bool KeepsRow(HookSave save)
    {
        var rows = save.Stored.Split(' ');

        return rows.Contains($"c{HookWorld.OtherChild}=other@{HookWorld.OtherParent}")
            && !rows.Any(row =>
                row.StartsWith($"c{HookWorld.NewChild}=", StringComparison.Ordinal)
            );
    }

    private static SaveOperation Operation(RowState state) =>
        state switch
        {
            RowState.Added => SaveOperation.Insert,
            RowState.Updated => SaveOperation.Update,
            _ => SaveOperation.Delete,
        };
}
