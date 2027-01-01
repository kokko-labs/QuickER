using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Runtime;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>フックの網の期待と違った原因</summary>
internal enum HookCause
{
    /// <summary>EF Core は、Before がコレクションへ足した子を、保存の後にコレクションから外す</summary>
    EfCorePutsCollectionBack,

    /// <summary>EF Core は、別の親から移して消す行と同じキーの新しい行を保存するとき、外部キーを書かない</summary>
    EfCoreReplacementKeepsForeignKey,

    /// <summary>EF Core は、子の Before が新しい親の主キーを変えると、手元で入れた外部キーも新しい値へ書き換える</summary>
    EfCoreRewritesGivenForeignKey,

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

        if (mismatch.Judgement == HookJudgement.RefusesRekey)
        {
            return HookCause.Unexplained;
        }

        if (mismatch.Judgement == HookJudgement.KeepsGivenForeignKey)
        {
            return isEfCore ? HookCause.EfCoreRewritesGivenForeignKey : HookCause.Unexplained;
        }

        if (isEfCore && hookCase is { Timing: HookTiming.Before, Move: HookMove.AddChild })
        {
            return HookCause.EfCorePutsCollectionBack;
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

    /// <summary>一覧</summary>
    public static KnownFailureSet Set { get; } =
        new(
            EngineIds.GeneratedRuntime,
            [
                Pending(
                    "EF Core の手元で入れた外部キー",
                    HookCause.EfCoreRewritesGivenForeignKey,
                    GraphSaveRedesignSlices.EfCore
                ),
                Pending(
                    "GS3-3（EF Core の足した子）",
                    HookCause.EfCorePutsCollectionBack,
                    GraphSaveRedesignSlices.EfCore
                ),
                Pending(
                    "GS3-4（EF Core の置き換えの外部キー）",
                    HookCause.EfCoreReplacementKeepsForeignKey,
                    GraphSaveRedesignSlices.EfCore
                ),
            ]
        );

    /// <summary>普段の種で、項目ごとに当たる組の集まり（<see cref="KnownSpread"/>）</summary>
    public static IReadOnlyDictionary<string, string> Spreads { get; } =
        new Dictionary<string, string>
        {
            ["EF Core の手元で入れた外部キー"] = "4 組 e4072422d08aed35",
            ["GS3-3（EF Core の足した子）"] = "136 組 eaae2cd754b510f4",
            ["GS3-4（EF Core の置き換えの外部キー）"] = "30 組 1f953b9e9628888f",
        };

    private static KnownEntry Pending(string finding, HookCause cause, string fixedIn) =>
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
