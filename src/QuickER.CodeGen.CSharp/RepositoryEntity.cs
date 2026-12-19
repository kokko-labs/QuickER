using QuickER.Model;

namespace QuickER.CodeGen.CSharp;

/// <summary>生成コードが Repository を作る表かの判定の正本</summary>
/// <remarks>
/// <para>
/// 生成 Repository とその実行時の土台（<c>EntitySaveMetadata</c>）は、行を主キー 1 列で引く。複合主キー・主キーなしの表は
/// Repository を作らず、インメモリのシードも入れず、名前付きクエリの Include の行き先にもしない。
/// </para>
/// <para>
/// Repository のモデルの構築・EditModel の <c>ValidateUniquenessAsync</c>・インメモリのシード行数・Include の判定
/// （<see cref="Queries.QueryIncludeRules"/>）が同じ規則を通す。写しを作ると、Include が指せるのに実行時の土台が
/// その表を読めない組ができる。
/// </para>
/// </remarks>
internal static class RepositoryEntity
{
    /// <summary>主キーがちょうど 1 列の表か（Repository を作る表）</summary>
    /// <param name="entity">表</param>
    public static bool HasSinglePrimaryKey(Entity entity) =>
        entity.Columns.Count(column => column.IsPrimaryKey) == 1;
}
