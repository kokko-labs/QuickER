using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.CodeGen.CSharp;
using QuickER.Tests.GeneratedConcurrencyFixture;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>SQL Server の保存の途中で行が書かれる網と、外のトランザクションの組の既知の失敗</summary>
/// <remarks>
/// 原因ごとに、起きる組の条件と答えの書き出しを書く。条件の中で起きない組も、条件の外で起きた組も、答えの違う組も赤になる。
/// </remarks>
internal static class UserTriggerSqlServerGridCauses
{
    /// <summary>EF Core 版の既知の失敗を直す区切り</summary>
    private const string EfCoreSlice = GraphSaveRedesignSlices.EfCore;

    /// <summary>トリガーと After フックの組の既知の失敗</summary>
    public static IReadOnlyList<KnownEntry> Writes { get; } =
    [
        .. from backend in Enum.GetValues<TriggerGridBackend>()
        from gridCase in TriggerGridCase.For(backend)
        let cause = CauseOf(backend, gridCase)
        where cause is not null
        select KnownCaseLedger.Case(
            TriggerGridCase.LedgerId(backend, gridCase),
            cause.Value.Finding,
            cause.Value.FixedIn,
            $"実際 {nameof(TriggerGridRun)} {{ {cause.Value.Answer}"
        ),
    ];

    /// <summary>外のトランザクションの組の既知の失敗</summary>
    public static IReadOnlyList<KnownEntry> OuterTransactions { get; } =
    [
        .. from backend in new[] { TriggerGridBackend.Ado, TriggerGridBackend.EfCore }
        from withHook in new[] { false, true }
        from outerCase in OuterTransactionCase.For(backend, withHook)
        let cause = CauseOf(backend, withHook, outerCase)
        where cause is not null
        select KnownCaseLedger.Case(
            OuterTransactionCase.LedgerId(backend, withHook, outerCase),
            cause.Value.Finding,
            cause.Value.FixedIn,
            cause.Value.Answer
        ),
    ];

    private static (string Finding, string FixedIn, string Answer)? CauseOf(
        TriggerGridBackend backend,
        TriggerGridCase gridCase
    )
    {
        const string modified =
            $"First = throws {nameof(SaveConflictException)} {nameof(SaveConflictReason.Modified)}";

        if (
            backend is TriggerGridBackend.Ado or TriggerGridBackend.RemoteAdo
            || gridCase.Writer != TriggerGridWriter.Trigger
        )
        {
            return null;
        }

        switch (gridCase.Target)
        {
            // 自分の行を消すトリガー：版を読み戻せないことを、行が無いこととみなす
            case TriggerGridTarget.OwnDelete when gridCase.Versioned:
                return (
                    "R2SV7",
                    EfCoreSlice,
                    gridCase.Statement != SaveOperation.Insert ? modified
                    : gridCase.Entry == TriggerGridEntry.Graph
                        ? $"First = throws {nameof(SaveConflictException)} {nameof(SaveConflictReason.NotFound)}"
                    : backend == TriggerGridBackend.EfCore
                        ? "First = throws DbUpdateConcurrencyException"
                    : "First = throws RemoteRepositoryException"
                );

            // 保存がまだ消していない行の版を進めるトリガー
            case TriggerGridTarget.ParentRemoved
            or TriggerGridTarget.SiblingRemoved when gridCase.Statement == SaveOperation.Delete:
                return ("7SV2", "EF Core の保存の 2 回目", modified);

            case TriggerGridTarget.ParentUpdated
            or TriggerGridTarget.SiblingUpdated:
                // EF Core は書く順を自分で決め、兄弟の挿入だけを、残す行の更新より後に書く
                return (
                    "R2SV4",
                    EfCoreSlice,
                    gridCase.Target == TriggerGridTarget.ParentUpdated
                    || gridCase.Statement != SaveOperation.Insert
                        ? modified
                        : "First = 2, "
                );

            default:
                return null;
        }
    }

    private static (string Finding, string FixedIn, string Answer)? CauseOf(
        TriggerGridBackend backend,
        bool withHook,
        OuterTransactionCase outerCase
    )
    {
        if (backend != TriggerGridBackend.EfCore)
        {
            return null;
        }

        // フックがある保存と、更新と削除の混ざる保存では、EF Core 版が自分でトランザクションを始めようとして断られる
        if (
            outerCase.Outer != OuterTransaction.Suppressed
            && (
                outerCase.Operation == OuterOperation.UpdateAndRemoveChild
                || withHook
                    && outerCase.Operation
                        is OuterOperation.Add
                            or OuterOperation.Update
                            or OuterOperation.RemoveChild
                            or OuterOperation.RemoveRoot
                            or OuterOperation.AddThenUpdate
            )
        )
        {
            return (
                "GS4-1",
                EfCoreSlice,
                "First = throws InvalidOperationException: An ambient transaction has been detected"
            );
        }

        return outerCase switch
        {
            { IsKept: true }
            or {
                Operation: OuterOperation.RemoveRoot
                    or OuterOperation.DirectInsert
                    or OuterOperation.UnversionedUpdate
                    or OuterOperation.DirectDelete
                    or OuterOperation.BulkInsert
            } => null,
            { Operation: OuterOperation.DirectUpdate } => (
                "R2CB3",
                EfCoreSlice,
                $"Again = throws {nameof(SaveConflictException)} {nameof(SaveConflictReason.Modified)}, "
            ),
            // 2 回目の保存が更新に戻した行は、巻き戻った DB に無い
            { Operation: OuterOperation.AddThenUpdate } => (
                "R2CB3",
                EfCoreSlice,
                $"Again = throws {nameof(SaveConflictException)} {nameof(SaveConflictReason.NotFound)}"
            ),
            _ => ("R2CB3", EfCoreSlice, "Again = 0, "),
        };
    }
}
