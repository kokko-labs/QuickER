using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 外のトランザクションに加わらない実装先の書き込みを <c>TransactionScope</c> で囲み、囲みを巻き戻すシナリオ（<c>outer-transaction-*</c>）：
/// 書いた行は残り、手元の行は保存した後のままで、続けた保存は囲まない保存の後と同じに通る
/// </summary>
/// <remarks>外のトランザクションに加わる SQL Server の組は、行の姿と再保存の総当たりが受け持つ。</remarks>
public static partial class BackendParityScenarios
{
    /// <summary>囲む書き込みの水準</summary>
    internal static IReadOnlyList<string> OuterTransactionWrites =>
        ["save", "insert", "update", "delete", "bulk-insert"];

    /// <summary>書き込みの水準から作る名前</summary>
    internal static string OuterTransactionName(string write) => $"outer-transaction-{write}";

    private static IEnumerable<ParityScenario> OuterTransactionScenarios() =>
        OuterTransactionWrites.Select(write =>
        {
            var name = OuterTransactionName(write);
            return new ParityScenario(name, Basic, OuterTransactionOps(name, write));
        });

    private static IReadOnlyList<ParityOp> OuterTransactionOps(string name, string write) =>
        write switch
        {
            "save" =>
            [
                new LoadOp(S, "orders", 10),
                new AttachLineOp(S, 100),
                new AttachLineOp(S, 101),
                new EditMemoOp(S, 10, "first"),
                new AddLineOp(S, new LineRow(104, 10, "new", 1)),
                new MarkRemovedOp(S, "order_lines/101"),
                new RolledBackOuterOp(new SaveOp(S)),
                ParityExpect.Outcome($"{name}-saves", "rows=3"),
                ParityExpect.StateRow($"{name}-updated", "orders/10", "memo='first'"),
                ParityExpect.StateRow($"{name}-inserted", "order_lines/104", "item=new"),
                ParityExpect.NoStateRow($"{name}-deleted", "order_lines/101"),
                ParityExpect.RootState($"{name}-state", S, RowState.Unchanged),
                new EditMemoOp(S, 10, "second"),
                new SaveOp(S),
                ParityExpect.Outcome($"{name}-saves-again", "rows=1"),
                ParityExpect.StateRow($"{name}-updated-again", "orders/10", "memo='second'"),
            ],
            "insert" =>
            [
                new RolledBackOuterOp(new InsertOp(new OrderRow(13, 1, 12.5m, "n"))),
                ParityExpect.StateRow($"{name}-stays", "orders/13", "memo='n'"),
            ],
            "update" =>
            [
                new LoadOp(S, "orders", 10),
                new EditMemoOp(S, 10, "first"),
                new RolledBackOuterOp(new UpdateOrderOp(S)),
                ParityExpect.Outcome($"{name}-updates", "updated=True"),
                ParityExpect.StateRow($"{name}-stays", "orders/10", "memo='first'"),
            ],
            "delete" =>
            [
                new RolledBackOuterOp(new DeleteOp("order_lines", 102)),
                ParityExpect.Outcome($"{name}-deletes", "deleted=True"),
                ParityExpect.NoStateRow($"{name}-stays", "order_lines/102"),
            ],
            _ =>
            [
                new RolledBackOuterOp(new BulkInsertOp([new CustomerRow(3, "Carol")])),
                ParityExpect.ForKind(
                    ParityBackendKind.Ado,
                    ParityExpect.StateRow($"{name}-stays", "customers/3", "name=Carol")
                ),
            ],
        };
}

/// <summary>中の手を <c>TransactionScope</c> で囲んで流し、囲みを確定させずに捨てる。名前・流せる実装先は中の手のもの</summary>
public sealed record RolledBackOuterOp(ParityOp Inner) : ParityOp
{
    public override string Name => Inner.Name;

    public override bool Supports(ParityBackendKind kind) => Inner.Supports(kind);

    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct) =>
        OuterScope.RunAsync(OuterTransaction.RolledBack, () => Inner.RunAsync(backend, ct), ct);
}
