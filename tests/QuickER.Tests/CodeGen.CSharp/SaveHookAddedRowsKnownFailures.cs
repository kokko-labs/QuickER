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
                // 書いたのに失敗と答えるので、主キーをサーバーのフックが採番する形では、送り直すたびに行が増える
                // （SaveHookResentRowsTests が持つ）
                Pending(
                    "S2RS1",
                    GraphSaveRedesignSlices.Record,
                    m =>
                        m
                            is {
                                Backend: HookBackend.Remote or HookBackend.RemoteInMemory,
                                Case.Timing: HookTiming.Before,
                                Case.Added: { Answer: HookAnswer.Skip, RequiresAll: false }
                            }
                        && m.Actual.Contains("remote-500", StringComparison.Ordinal)
                ),
                // 何も書かれないのは直結と同じで、違うのは例外の種類。断られた行は、クライアントの送った行の位置では名指しできない
                Pending(
                    "S2RS1（全操作必須）",
                    GraphSaveRedesignSlices.Record,
                    m =>
                        m
                            is {
                                Backend: HookBackend.Remote or HookBackend.RemoteInMemory,
                                Case.Timing: HookTiming.Before,
                                Case.Added: { Answer: HookAnswer.Skip, RequiresAll: true }
                            }
                        && m.Difference == "1 回目 rejected → remote-500"
                ),
                Pending(
                    "GS3-3（EF Core の足した子）",
                    GraphSaveRedesignSlices.EfCore,
                    m =>
                        m is { Backend: HookBackend.EfCoreSqlite, Case.Timing: HookTiming.Before }
                        && m.Difference.EndsWith("グラフの行", StringComparison.Ordinal)
                ),
                // INSERT になるのは、更新する行のフックが、後で歩くルートの下（挿入・更新）か自分の下（更新）へ足した組。ほかは EFG-16
                Pending(
                    "EFG-15（EF Core は Before が足した保存済みの行を INSERT する）",
                    GraphSaveRedesignSlices.EfCore,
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
                    GraphSaveRedesignSlices.EfCore,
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
                    GraphSaveRedesignSlices.EfCore,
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
            ["S2RS1"] = "408 組 0b7ee93146fec5e4",
            ["S2RS1（全操作必須）"] = "156 組 a1f3036eb5b98ad5",
            ["GS3-3（EF Core の足した子）"] = "243 組 3234a7af24997691",
            ["EFG-15（EF Core は Before が足した保存済みの行を INSERT する）"] =
                "519 組 23b9802521f46aca",
            ["EFG-16（EF Core は Before が足した保存済みの行の更新と削除を、書かずに成功する）"] =
                "154 組 ea203f4599680ec0",
            [
                "EFG-14（EF Core は Before が足した行への、飛ばす・例外・全操作必須の答えを使わない）"
            ] = "896 組 9f3fffc4d7bc793c",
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
