namespace QuickER.Model;

/// <summary>同期の対象にしない印（<see cref="Entity.ExcludeFromSync"/>）を図について判定する関数の正本</summary>
public static class SyncExclusions
{
    /// <summary>図が同期の対象にしない印のテーブルを持つか</summary>
    /// <param name="diagram">図</param>
    /// <remarks>
    /// 印を書けない形式（DBML・Mermaid）の欠落の告知（<c>DetectOmissions</c>）が、図の中身から判定するのに使う。
    /// </remarks>
    public static bool HasAny(ErDiagram diagram)
    {
        ArgumentNullException.ThrowIfNull(diagram);

        return diagram.Entities.Any(entity => entity.ExcludeFromSync);
    }
}
