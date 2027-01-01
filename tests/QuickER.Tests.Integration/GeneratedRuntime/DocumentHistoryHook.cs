using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBinaryFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>更新の前の値と消した行の値を履歴の表へ残すフック（docs のグラフ保存の履歴の例と同じコード）</summary>
/// <remarks>docs の例との一致は、照合の表の行 <c>save-hook-history-example-en</c>・<c>save-hook-history-example-ja</c> が確かめる。</remarks>
public sealed class DocumentHistoryHook(IDocumentRepository documents) : ISaveHook<DocumentEntity>
{
    private readonly Dictionary<DocumentEntity, string> _titles = new(
        ReferenceEqualityComparer.Instance
    );

    public async Task<SaveHookDecision> BeforeSaveAsync(
        DocumentEntity entity,
        SaveOperation operation,
        CancellationToken ct = default
    )
    {
        // 前の保存が断られて残った控えを捨てる
        _titles.Remove(entity);

        // 更新・削除の前の値は、書く前に保存先から読んで控える
        if (
            operation != SaveOperation.Insert
            && await documents.GetByIdAsync(entity.DocumentId, ct) is { } stored
        )
            _titles[entity] = stored.Title;

        return SaveHookDecision.Proceed;
    }

    public async Task AfterSaveAsync(
        DocumentEntity entity,
        SaveOperation operation,
        ISaveHookContext context,
        CancellationToken ct = default
    )
    {
        if (_titles.Remove(entity, out var title))
            await context.ExecuteSqlAsync(
                "INSERT INTO document_history (document_id, title) VALUES (@id, @title)",
                new { id = entity.DocumentId, title },
                ct
            );
    }
}
