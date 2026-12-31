using QuickER.Runtime;
using QuickER.Runtime.InMemory;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>製品の <see cref="GraphSavePlan"/> に保存を計画させ、保存が文を流す行を、流す順に読む</summary>
/// <remarks>
/// 保存と同じ入口（<see cref="GraphSaveOperations"/>）を通す。フックは呼ばず、保存先の値は呼び出し側が渡す。
/// 操作の一覧の部品は実装先ごとのパッケージが同じ文を持つので、インメモリの 1 本で見る。
/// </remarks>
internal static class PlannedSave
{
    /// <summary>保存先の値を読む行</summary>
    public static IReadOnlyList<GraphSavePlan.StoredRow> RowsToRead(
        IReadOnlyList<EntityBaseCore> roots,
        bool cascadeSave = true,
        bool cascadeDelete = true
    ) => Ask(roots, cascadeSave, cascadeDelete).StoredRowsToRead();

    /// <summary>文を流す行（流す順。消す行の下の新しい行には文を流さない）</summary>
    /// <param name="roots">保存に渡す根</param>
    /// <param name="read">保存先の値（<c>null</c> を返した行は保存先に無い）</param>
    /// <param name="cascadeSave">子も保存するか</param>
    /// <param name="cascadeDelete">消す行の子も消すか</param>
    public static IReadOnlyList<EntityBaseCore> OrderOf(
        IReadOnlyList<EntityBaseCore> roots,
        Func<GraphSavePlan.StoredRow, object?[]?> read,
        bool cascadeSave = true,
        bool cascadeDelete = true
    )
    {
        var operations = Ask(roots, cascadeSave, cascadeDelete);
        var stored = operations.StoredRowsToRead();

        foreach (var request in stored)
        {
            request.Values = read(request);
        }

        operations.Arrange(stored);

        return
        [
            .. operations
                .Operations.Where(operation =>
                    operation.Operation != SaveOperation.Delete || operation.HasStoredRow
                )
                .Select(operation => operation.Entity),
        ];
    }

    /// <summary>手元の値のまま（保存の前に書き換えていない行の値）</summary>
    public static object?[] AsHeld(GraphSavePlan.StoredRow request) =>
        [.. request.Properties.Select(property => property.GetValue(request.Row))];

    /// <summary>書く行を決める（並べる前の一覧）</summary>
    /// <remarks>フックが無いので、非同期の仕事は始まらずに終わる。</remarks>
    public static GraphSaveOperations Ask(
        IReadOnlyList<EntityBaseCore> roots,
        bool cascadeSave = true,
        bool cascadeDelete = true
    ) =>
        GraphSaveOperations
            .AskAsync(
                roots,
                cascadeSave,
                cascadeDelete,
                GraphConsistency.Check(roots, cascadeSave, cascadeDelete),
                hooks: null,
                CancellationToken.None
            )
            .GetAwaiter()
            .GetResult();
}
