namespace QuickER.Extensibility;

/// <summary>
/// カラム名がユーザー編集・一括の置換・その Undo / Redo で変わったことをフィーチャーモジュールへ通知するイベント引数
/// </summary>
/// <remarks>
/// 名前付きクエリの条件式（ミニ DSL）追従など、カラム名に依存する状態を保守するモジュールが
/// <see cref="IErDiagramHost.ColumnRenamed"/> を購読して利用する。
/// </remarks>
public sealed class ColumnRenamedEventArgs : EventArgs
{
    /// <summary>1 回の操作で変わったカラム名（当てる順。1 件以上）</summary>
    /// <remarks>
    /// 購読側は並びの順に 1 件ずつ当てる。同じテーブルで <c>a1 → a2</c> と <c>a2 → a3</c> が一緒に来るときは後者が先に並ぶので、
    /// 順に当てれば、書き換えた名前がもう一度書き換わることは無い。
    /// </remarks>
    public IReadOnlyList<ColumnRename> Renames { get; }

    /// <summary><see cref="ColumnRenamedEventArgs"/> を生成する</summary>
    /// <param name="renames">1 回の操作で変わったカラム名（当てる順）</param>
    public ColumnRenamedEventArgs(IReadOnlyList<ColumnRename> renames)
    {
        Renames = renames;
    }
}

/// <summary>カラム名の変更 1 件</summary>
/// <param name="EntityId">名前が変わった列を保持するエンティティの識別子</param>
/// <param name="OldName">変更前のカラム名</param>
/// <param name="NewName">変更後のカラム名</param>
public sealed record ColumnRename(Guid EntityId, string OldName, string NewName);
