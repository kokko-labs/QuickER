namespace QuickER.Model;

/// <summary>グラフ保存の対象にしない印（<see cref="Relationship.ExcludeFromGraphSave"/>）を図について判定する関数の正本</summary>
public static class GraphSaveExclusions
{
    /// <summary>図がグラフ保存の対象にしない印のリレーションを持つか</summary>
    /// <param name="diagram">図</param>
    /// <remarks>
    /// 印を書けない形式（DBML・Mermaid）の欠落の告知（<c>DetectOmissions</c>）が、図の中身から判定するのに使う。
    /// </remarks>
    public static bool HasAny(ErDiagram diagram)
    {
        ArgumentNullException.ThrowIfNull(diagram);

        return diagram.Relationships.Any(relationship => relationship.ExcludeFromGraphSave);
    }
}
