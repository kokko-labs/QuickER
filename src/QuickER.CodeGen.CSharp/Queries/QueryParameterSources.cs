using QuickER.Model;

namespace QuickER.CodeGen.CSharp.Queries;

/// <summary>名前付きクエリのパラメータが型を借りる列の引き当て（図のどの表の列でもよい）</summary>
/// <remarks>
/// <para>
/// パラメータの <see cref="QueryParameter.SourceColumnId"/> は、クエリが属する表に限らず図のどの表の列も指せる
/// （その列の生成型でパラメータを宣言する）。射影フィールドの参照元列と並び順の列は、クエリの表の列に限る。
/// 借りられる列の範囲を決めるのはこの型の 1 か所で、生成の前の検証と型付け（<c>CSharpGenerationModelBuilder</c>）・
/// マージ取込のクエリの生存の判定（<c>DiagramMergeReconciler</c>）・クエリ定義ダイアログの切れた参照の検査・
/// <c>set_query</c> と <c>list_queries</c> が通す。
/// </para>
/// <para>
/// 写しを置くと、1 か所だけクエリの表へ戻る退行（マージ取込が借りたクエリを壊れたとして捨てる、生成が借りたクエリを
/// 飛ばす）を見逃す。参照は列の Id なので、借りた列や表の名前を変えても参照は切れない。
/// </para>
/// </remarks>
public sealed class QueryParameterSources
{
    private readonly Dictionary<Guid, (Entity Entity, Column Column)> _byColumnId;

    private QueryParameterSources(Dictionary<Guid, (Entity Entity, Column Column)> byColumnId)
    {
        _byColumnId = byColumnId;
    }

    /// <summary>図の表の並びから引き当ての表を作る（同じ Id の列が 2 つあれば先の表の列）</summary>
    /// <remarks>
    /// 列の Id は図の中で重ならない前提（図の読込検査 <c>JsonStorageService.TryLoad</c> が Id の重複を断る）。
    /// 先の表を採るのは、前提の外の入力でも例外にしないため。
    /// </remarks>
    /// <param name="entities">図の表</param>
    public static QueryParameterSources Of(IEnumerable<Entity> entities)
    {
        var byColumnId = new Dictionary<Guid, (Entity Entity, Column Column)>();

        foreach (var entity in entities)
        {
            foreach (var column in entity.Columns)
            {
                byColumnId.TryAdd(column.Id, (entity, column));
            }
        }

        return new QueryParameterSources(byColumnId);
    }

    /// <summary>パラメータが型を借りる列とその表を引く（図に無い Id なら false）</summary>
    /// <param name="columnId">列の Id</param>
    /// <param name="entity">列を持つ表</param>
    /// <param name="column">列</param>
    public bool TryFind(Guid columnId, out Entity entity, out Column column)
    {
        if (_byColumnId.TryGetValue(columnId, out var found))
        {
            entity = found.Entity;
            column = found.Column;
            return true;
        }

        entity = null!;
        column = null!;
        return false;
    }

    /// <summary>パラメータの型の借り先が引けるか（列で型付けしないパラメータは真）</summary>
    /// <param name="parameter">パラメータ</param>
    public bool Resolves(QueryParameter parameter) =>
        parameter.SourceColumnId is not { } columnId || _byColumnId.ContainsKey(columnId);
}
