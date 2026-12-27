using System;
using System.Collections.Generic;
using QuickER.Runtime;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>フックの足した行の総当たり（<see cref="SaveHookAddedRows"/>）の既知の失敗</summary>
internal static class SaveHookAddedRowsKnownFailures
{
    /// <summary>範囲</summary>
    public const string Scope = "save-hook-added-rows";

    /// <summary>一覧</summary>
    public static KnownFailureSet Set { get; } =
        new(
            EngineIds.GeneratedRuntime,
            [
                // 直結と同じ形の欠陥（元の網の GS3-1・GS3-2）を先に採り、残りだけをリモートと EF Core の欠陥とする
                Pending(
                    "GS3-1（変更の無いルート）",
                    "round2-fixes",
                    m =>
                        m
                            is {
                                Case.Timing: HookTiming.Before,
                                Case.Place: HookPlace.LaterRoot,
                                Case.Target: RowState.Unchanged,
                                Backend: not HookBackend.EfCoreSqlite
                            }
                ),
                Pending(
                    "GS3-2（歩く途中の追加）",
                    "round2-fixes",
                    m =>
                        m
                            is {
                                Case.Timing: HookTiming.Before,
                                Case.Place: HookPlace.Parent,
                                Backend: not HookBackend.EfCoreSqlite
                            }
                        && (
                            m.Actual.Contains("Collection was modified", StringComparison.Ordinal)
                            || m.Actual.StartsWith("remote-500", StringComparison.Ordinal)
                        )
                ),
                Pending(
                    "S2RS1",
                    "round2-second-fixes",
                    m =>
                        m
                            is {
                                Backend: HookBackend.Remote or HookBackend.RemoteInMemory,
                                Case.Timing: HookTiming.Before,
                                Case.Added: { Answer: HookAnswer.Skip, RequiresAll: false }
                            }
                        && m.Actual.Contains("remote-500", StringComparison.Ordinal)
                ),
                Pending(
                    "GS3-3（EF Core の足した子）",
                    "round2-fixes",
                    m =>
                        m is { Backend: HookBackend.EfCoreSqlite, Case.Timing: HookTiming.Before }
                        && m.Difference.EndsWith("グラフの行", StringComparison.Ordinal)
                ),
                // INSERT になるのは、更新する行のフックが、後で歩くルートの下（挿入・更新）か自分の下（更新）へ足した組。ほかは EFG-16
                Pending(
                    "EFG-15（EF Core は Before が足した保存済みの行を INSERT する）",
                    "round2-fixes",
                    m =>
                        m
                            is {
                                Backend: HookBackend.EfCoreSqlite,
                                Case.Timing: HookTiming.Before,
                                Case.Added.State: RowState.Updated or RowState.Removed
                            }
                        && m.Actual.Contains("unique", StringComparison.Ordinal)
                ),
                // 断らずに成功するのに書かない。行はコレクションからも外れるので、次の保存でも書かれない
                Pending(
                    "EFG-16（EF Core は Before が足した保存済みの行の更新と削除を、書かずに成功する）",
                    "round2-fixes",
                    m =>
                        m
                            is {
                                Backend: HookBackend.EfCoreSqlite,
                                Case.Timing: HookTiming.Before,
                                Case.Added:
                                {
                                    Answer: HookAnswer.Proceed,
                                    State: RowState.Updated or RowState.Removed
                                }
                            }
                        && m.Actual.StartsWith("accepted", StringComparison.Ordinal)
                ),
                Pending(
                    "EFG-14（EF Core は Before が足した行への、飛ばす・例外・全操作必須の答えを使わない）",
                    "round2-fixes",
                    m =>
                        m is { Backend: HookBackend.EfCoreSqlite, Case.Timing: HookTiming.Before }
                        && (m.Case.Added!.Answer != HookAnswer.Proceed || m.Case.Added.RequiresAll)
                ),
            ]
        );

    /// <summary>項目ごとの、当たる組の集まり</summary>
    public static IReadOnlyDictionary<string, string> Spreads { get; } =
        new Dictionary<string, string>
        {
            ["GS3-1（変更の無いルート）"] = "304 組 e845d62d8bdad33f",
            ["GS3-2（歩く途中の追加）"] = "130 組 8144a7ad6d3e9138",
            ["S2RS1"] = "336 組 7277f09486d707f3",
            ["GS3-3（EF Core の足した子）"] = "322 組 05c9e8682956b842",
            ["EFG-15（EF Core は Before が足した保存済みの行を INSERT する）"] =
                "413 組 907d1c6f5eebd8eb",
            ["EFG-16（EF Core は Before が足した保存済みの行の更新と削除を、書かずに成功する）"] =
                "183 組 532c94ea266c017f",
            [
                "EFG-14（EF Core は Before が足した行への、飛ばす・例外・全操作必須の答えを使わない）"
            ] = "993 組 872c0d3ea9fc3a94",
        };

    private static KnownEntry Pending(
        string finding,
        string slice,
        Func<AddedRowMismatch, bool> matches
    ) =>
        new(
            finding,
            KnownKind.Pending,
            slice,
            null,
            Scope,
            KnownMatch.Predicate,
            Predicate: failure => matches((AddedRowMismatch)failure.Source!)
        );
}
