using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Runtime;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>フックの網の期待と違った原因</summary>
internal enum HookCause
{
    /// <summary>After が、保存の消す行の主キーを変えても断らない</summary>
    RekeyAfterIsAccepted,

    /// <summary>親自身の Before が足した、外部キーの無い子に、親のキーが入らない</summary>
    AddedChildHasNoKey,

    /// <summary>Before が削除の印を付けても、値を取る行・子の移り先の順が作り直されない</summary>
    OrderIsNotRebuilt,

    /// <summary>主キーで等しさを決める子は、消した子の代わりに足した同じキーの子がコレクションから外れる</summary>
    ReplacementLeavesCollection,

    /// <summary>配列で持つ子に Before が削除の印を付けると、書いて確定した後に例外になる</summary>
    FixedSizeCollection,

    /// <summary>Before が変更の無いルートに付けた印・足した子が、同じ保存で書かれない</summary>
    UnchangedRootIsLeftOut,

    /// <summary>子の Before が、歩いている途中の親のコレクションへ子を足すと、保存が例外で止まる</summary>
    CollectionChangedDuringWalk,

    /// <summary>EF Core は、Before がコレクションへ足した子を、保存の後にコレクションから外す</summary>
    EfCorePutsCollectionBack,

    /// <summary>EF Core は、別の親から移して消す行と同じキーの新しい行を保存するとき、外部キーを書かない</summary>
    EfCoreReplacementKeepsForeignKey,

    /// <summary>名前の付いていない組（新しい原因）</summary>
    Unexplained,
}

/// <summary>期待と違った組の原因を、組の因子と違いの種類の両方から決める</summary>
internal static class HookCauses
{
    /// <summary>原因（どれにも当たらなければ <see cref="HookCause.Unexplained"/>）</summary>
    public static HookCause Of(HookMismatch mismatch)
    {
        var hookCase = mismatch.Case;
        var isEfCore = mismatch.Backend == HookBackend.EfCoreSqlite;

        // 挿入・更新した行の主キーの変更は、どの実装先も断る。既知なのは消した行だけ
        if (mismatch.Judgement == HookJudgement.RefusesRekey)
        {
            return hookCase.DeletesTarget ? HookCause.RekeyAfterIsAccepted : HookCause.Unexplained;
        }

        var isRefused = mismatch.Difference.Contains("accepted → ", StringComparison.Ordinal);

        if (hookCase is { Timing: HookTiming.Before, Move: HookMove.Remove } && !hookCase.IsPassed)
        {
            if (hookCase is { TargetIsRoot: true, Target: RowState.Unchanged })
            {
                return HookCause.UnchangedRootIsLeftOut;
            }

            if (
                hookCase is { TargetIsRoot: false, Shape.Array: true }
                && (
                    mismatch.Actual.Contains("TargetInvocationException", StringComparison.Ordinal)
                    || mismatch.Actual.Contains("of a fixed size", StringComparison.Ordinal)
                    || mismatch.Actual.Contains("remote-500", StringComparison.Ordinal)
                )
            )
            {
                return HookCause.FixedSizeCollection;
            }

            if (hookCase.Neighbour != HookNeighbour.None && !hookCase.DeletesTarget && isRefused)
            {
                return HookCause.OrderIsNotRebuilt;
            }
        }

        if (hookCase is { Timing: HookTiming.Before, Move: HookMove.AddChild })
        {
            return isEfCore ? HookCause.EfCorePutsCollectionBack
                : hookCase.Place == HookPlace.Parent && isRefused
                    ? HookCause.CollectionChangedDuringWalk
                : hookCase is { Place: HookPlace.LaterRoot, Target: RowState.Unchanged }
                    ? HookCause.UnchangedRootIsLeftOut
                : hookCase is { TargetIsRoot: true, IsDeferredChild: false }
                    ? HookCause.AddedChildHasNoKey
                : HookCause.Unexplained;
        }

        if (
            hookCase is
            {
                Timing: HookTiming.Before,
                Move: HookMove.EditMarked,
                Target: RowState.Unchanged,
                Place: HookPlace.EarlierRoot or HookPlace.LaterRoot
            }
        )
        {
            return HookCause.UnchangedRootIsLeftOut;
        }

        if (
            mismatch.Judgement == HookJudgement.Settles
            && hookCase.Neighbour == HookNeighbour.TakesKeyAhead
            && hookCase.Shape is { KeyEquality: true, Array: false }
        )
        {
            return HookCause.ReplacementLeavesCollection;
        }

        return
            isEfCore
            && hookCase
                is {
                    Neighbour: HookNeighbour.TakesKeyAhead or HookNeighbour.TakesKeyBehind,
                    Place: HookPlace.Child,
                    Operation: SaveOperation.Insert
                }
            ? HookCause.EfCoreReplacementKeepsForeignKey
            : HookCause.Unexplained;
    }
}

/// <summary>フックの網の既知の失敗</summary>
internal static class SaveHookGridKnownFailures
{
    /// <summary>範囲</summary>
    public const string Scope = "save-hooks";

    /// <summary>直す区切り</summary>
    private const string FixSlice = "round2-fixes";

    /// <summary>一覧</summary>
    public static KnownFailureSet Set { get; } =
        new(
            EngineIds.GeneratedRuntime,
            [
                Pending("R2SV1", HookCause.RekeyAfterIsAccepted),
                Pending("R2SV3", HookCause.AddedChildHasNoKey),
                Pending("R2SV6", HookCause.OrderIsNotRebuilt),
                Pending("R2EN4", HookCause.ReplacementLeavesCollection),
                Pending("R2SV5", HookCause.FixedSizeCollection),
                Pending("GS3-1（変更の無いルート）", HookCause.UnchangedRootIsLeftOut),
                Pending("GS3-2（歩く途中の追加）", HookCause.CollectionChangedDuringWalk),
                Pending("GS3-3（EF Core の足した子）", HookCause.EfCorePutsCollectionBack),
                Pending(
                    "GS3-4（EF Core の置き換えの外部キー）",
                    HookCause.EfCoreReplacementKeepsForeignKey,
                    "グラフ保存の作り直しの区切り 3"
                ),
            ]
        );

    /// <summary>普段の種で、項目ごとに当たる組の集まり（<see cref="KnownSpread"/>）</summary>
    public static IReadOnlyDictionary<string, string> Spreads { get; } =
        new Dictionary<string, string>
        {
            ["R2SV1"] = "560 組 0eaf1edbb871be44",
            ["R2SV3"] = "32 組 4da29d0cbe6f5e9a",
            ["R2SV6"] = "24 組 824fd0437356103b",
            ["R2EN4"] = "188 組 cbddd0f0752cde67",
            ["R2SV5"] = "44 組 fd7b66cee49c42de",
            ["GS3-1（変更の無いルート）"] = "128 組 915c0f456b3bf4bc",
            ["GS3-2（歩く途中の追加）"] = "15 組 5dc3c5d1b7f01260",
            ["GS3-3（EF Core の足した子）"] = "131 組 f4e7b97b83af90a2",
            ["GS3-4（EF Core の置き換えの外部キー）"] = "26 組 e8eada7e7ee43481",
        };

    private static KnownEntry Pending(string finding, HookCause cause, string fixedIn = FixSlice) =>
        new(
            finding,
            KnownKind.Pending,
            fixedIn,
            null,
            Scope,
            KnownMatch.Predicate,
            Predicate: failure => HookCauses.Of((HookMismatch)failure.Source!) == cause,
            RandomSeeds: true
        );
}
