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
        from outerCase in OuterTransactionCase.All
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
        const string notFound =
            $"First = throws {nameof(SaveConflictException)} {nameof(SaveConflictReason.NotFound)}";
        var efCore = backend is TriggerGridBackend.EfCore or TriggerGridBackend.RemoteEfCore;
        var trigger = gridCase.Writer == TriggerGridWriter.Trigger;
        var fixedIn = efCore ? EfCoreSlice : GraphSaveRedesignSlices.Record;

        switch (gridCase.Target)
        {
            // 自分の行を消すトリガー：版を読み戻せないことを、行が無いこととみなす
            case TriggerGridTarget.OwnDelete when trigger && gridCase.Versioned:
                if (gridCase.Statement == SaveOperation.Insert)
                {
                    // QuickER 版の挿入は通る
                    return !efCore ? null
                        : gridCase.Entry == TriggerGridEntry.Graph ? ("R2SV7", fixedIn, notFound)
                        : backend == TriggerGridBackend.EfCore
                            ? ("R2SV7", fixedIn, "First = throws DbUpdateConcurrencyException")
                        : ("R2SV7", fixedIn, "First = throws RemoteRepositoryException");
                }

                return (
                    "R2SV7",
                    fixedIn,
                    efCore ? modified
                    : gridCase.Entry == TriggerGridEntry.Direct ? "First = False"
                    // トリガーが消した行を挿入し直す
                    : gridCase.Upsert
                        ? "First = 1, State = Unchanged, Stored = g1=stored n10@1=first"
                    : notFound
                );

            // 保存がまだ消していない行の版を進めるトリガー：QuickER 版は直してある
            case TriggerGridTarget.ParentRemoved
            or TriggerGridTarget.SiblingRemoved
                when trigger && efCore && gridCase.Statement == SaveOperation.Delete:
                return ("7SV2", "EF Core の保存の 2 回目", modified);

            case TriggerGridTarget.ParentUpdated
            or TriggerGridTarget.SiblingUpdated:
                // QuickER 版は、親・子の並びの順に書き、残す行を消す行より先に書く
                var writtenLater =
                    gridCase.Target == TriggerGridTarget.SiblingUpdated
                    && gridCase.Statement != SaveOperation.Delete;

                if (!trigger)
                {
                    // 書き終えた行を書く形は、次の保存が競合になるのが決まり
                    return writtenLater && !efCore ? ("R2SV4", fixedIn, modified) : null;
                }

                // EF Core 版は書く順を自分で決め、兄弟の挿入だけを、残す行の更新より後に書く
                var refused = efCore
                    ? gridCase.Target == TriggerGridTarget.ParentUpdated
                        || gridCase.Statement != SaveOperation.Insert
                    : writtenLater;
                return ("R2SV4", fixedIn, refused ? modified : "First = 2, ");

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
        // フックがある保存と、更新と削除の混ざる保存では、EF Core 版が自分でトランザクションを始めようとして断られる
        if (
            backend == TriggerGridBackend.EfCore
            && (
                outerCase.Operation == OuterOperation.UpdateAndRemoveChild
                || withHook
                    && outerCase.Operation
                        is OuterOperation.Add
                            or OuterOperation.Update
                            or OuterOperation.RemoveChild
                            or OuterOperation.RemoveRoot
            )
        )
        {
            return (
                "GS4-1",
                EfCoreSlice,
                "First = throws InvalidOperationException: An ambient transaction has been detected"
            );
        }

        var fixedIn =
            backend == TriggerGridBackend.EfCore ? EfCoreSlice : GraphSaveRedesignSlices.Record;
        return outerCase switch
        {
            { Outer: OuterTransaction.Completed }
            or {
                Operation: OuterOperation.RemoveRoot
                    or OuterOperation.DirectInsert
                    or OuterOperation.UnversionedUpdate
                    or OuterOperation.DirectDelete
                    or OuterOperation.BulkInsert
            } => null,
            { Operation: OuterOperation.DirectUpdate } => (
                "R2CB3",
                fixedIn,
                $"Again = throws {nameof(SaveConflictException)} {nameof(SaveConflictReason.Modified)}, "
            ),
            _ => ("R2CB3", fixedIn, "Again = 0, "),
        };
    }
}
