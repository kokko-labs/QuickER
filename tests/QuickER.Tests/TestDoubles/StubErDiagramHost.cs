using QuickER.Documents;
using QuickER.Extensibility;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Tests.TestDoubles;

/// <summary>
/// フィーチャーモジュールのテスト用に、契約 <see cref="IErDiagramHost"/> をスタブ化した検証用ダブル
/// </summary>
/// <remarks>
/// 委譲の観測用に、返す値と呼び出し記録（<see cref="AutoArrangeCallCount"/> /
/// <see cref="LastToolName"/> など）を公開する。実 UI・実 ViewModel には一切依存しない。
/// </remarks>
internal sealed class StubErDiagramHost : IErDiagramHost
{
    /// <summary>プロパティ・メソッドが返す固定のダイアグラム</summary>
    public ErDiagram DiagramToReturn { get; init; } = new();

    /// <summary><see cref="IsEmpty"/> が返す値</summary>
    public bool IsEmptyToReturn { get; init; }

    /// <summary><see cref="IsDirty"/> が返す値（既定はクリーン＝false）</summary>
    public bool IsDirtyToReturn { get; init; }

    /// <summary><see cref="ExecuteTool"/> が返す結果テキストと成否</summary>
    public (string Result, bool Success) ToolResultToReturn { get; init; } = ("ok", true);

    /// <summary><see cref="Providers"/> が返すレジストリ（既定は空）</summary>
    public DatabaseProviderRegistry ProvidersToReturn { get; init; } =
        new(Array.Empty<IDatabaseProvider>());

    /// <summary><see cref="AutoArrangeNewDiagram"/> が呼ばれた回数</summary>
    public int AutoArrangeCallCount { get; private set; }

    /// <summary>直近の <see cref="ExecuteTool"/> に渡されたツール名</summary>
    public string? LastToolName { get; private set; }

    /// <summary>直近の <see cref="ExecuteTool"/> に渡された引数 JSON</summary>
    public string? LastArgumentsJson { get; private set; }

    /// <summary>直近の <see cref="ReplaceQueries"/> に渡されたクエリ一覧（未呼び出しなら null）</summary>
    public IReadOnlyList<QueryDefinition>? LastReplacedQueries { get; private set; }

    /// <summary><see cref="ReplaceQueries"/> が呼ばれた回数</summary>
    public int ReplaceQueriesCount { get; private set; }

    /// <summary>直近の <see cref="ReplaceDiagram"/> に渡された図（未呼び出しなら null）</summary>
    public ErDiagram? LastReplacedDiagram { get; private set; }

    /// <summary><see cref="TargetDbms"/> が返す識別子（テストから方言切替を模すため set 可能）</summary>
    public string TargetDbmsToReturn { get; set; } = "sqlserver";

    /// <inheritdoc />
    public event EventHandler<ColumnRenamedEventArgs>? ColumnRenamed;

    /// <inheritdoc />
    public event EventHandler? TargetDbmsChanged;

    /// <inheritdoc />
    public bool IsEmpty => IsEmptyToReturn;

    /// <inheritdoc />
    public bool IsDirty => IsDirtyToReturn;

    /// <summary><see cref="DiagramRevision"/> が返す世代（テストから図の変化を模すため set 可能）</summary>
    public long DiagramRevisionToReturn { get; set; }

    /// <inheritdoc />
    public long DiagramRevision => DiagramRevisionToReturn;

    /// <inheritdoc />
    public DatabaseProviderRegistry Providers => ProvidersToReturn;

    /// <inheritdoc />
    public ErDiagram GetDiagram() => DiagramToReturn;

    /// <inheritdoc />
    public void AutoArrangeNewDiagram() => AutoArrangeCallCount++;

    /// <inheritdoc />
    public (string Result, bool Success) ExecuteTool(string toolName, string argumentsJson)
    {
        LastToolName = toolName;
        LastArgumentsJson = argumentsJson;

        return ToolResultToReturn;
    }

    /// <inheritdoc />
    public void ReplaceQueries(IReadOnlyList<QueryDefinition> queries)
    {
        LastReplacedQueries = queries;
        ReplaceQueriesCount++;
    }

    /// <inheritdoc />
    public string QueriesSavedForm(IReadOnlyList<QueryDefinition> queries) =>
        JsonStorageService.QueriesToJson(queries);

    /// <inheritdoc />
    public void ReplaceDiagram(
        ErDiagram diagram,
        IReadOnlyDictionary<Guid, TableDatabaseObjects>? databaseObjects
    )
    {
        LastReplacedDiagram = diagram;
        LastReplacedDatabaseObjects = databaseObjects;
    }

    /// <summary>最後の <see cref="ReplaceDiagram"/> に渡された、データベースにだけある物の一覧（<c>null</c> は DB から読んでいない）</summary>
    public IReadOnlyDictionary<Guid, TableDatabaseObjects>? LastReplacedDatabaseObjects
    {
        get;
        private set;
    }

    /// <inheritdoc />
    public void UpdateDatabaseObjects(
        IReadOnlyDictionary<Guid, TableDatabaseObjects> databaseObjects
    ) => throw new NotSupportedException("物の一覧だけの差し替えは同期だけが呼ぶ");

    /// <inheritdoc />
    public string TargetDbms => TargetDbmsToReturn;

    /// <summary>テストから <see cref="ColumnRenamed"/> を発火させるためのヘルパー</summary>
    public void RaiseColumnRenamed(Guid entityId, string oldName, string newName) =>
        RaiseColumnsRenamed(new ColumnRename(entityId, oldName, newName));

    /// <summary>テストから、1 回の操作の改名をまとめた <see cref="ColumnRenamed"/> を発火させるためのヘルパー</summary>
    public void RaiseColumnsRenamed(params ColumnRename[] renames) =>
        ColumnRenamed?.Invoke(this, new ColumnRenamedEventArgs(renames));

    /// <summary>テストから <see cref="TargetDbmsChanged"/> を発火させるためのヘルパー</summary>
    public void RaiseTargetDbmsChanged() => TargetDbmsChanged?.Invoke(this, EventArgs.Empty);
}
