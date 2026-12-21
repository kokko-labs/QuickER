using System.Collections.Generic;
using QuickER.Model;
using QuickER.ViewModels;

namespace QuickER.UndoRedo;

/// <summary>エンティティの削除に伴う名前付きクエリの退避と復元（単一削除・一括削除のコマンドが共有する）</summary>
/// <remarks>
/// <para>
/// クエリはエンティティ単位で定義されるので、エンティティを消したあとに残しても、クエリ定義ダイアログにも
/// <c>remove_query</c> ツールにも現れず、生成のたびに警告を出すだけになる。そのためエンティティと一緒に取り除き、
/// Undo で元の位置へ戻す。MCP のツール（<c>remove_entity</c>）も同じ規則でクエリを消す。
/// </para>
/// <para>
/// ほかのテーブルのクエリが削除したテーブルの列から型を借りるパラメータは書き換えず、取り除いた後にステータスバーで
/// 名指しする（<see cref="MainViewModel.NotifyQueriesBorrowingFromRemovedTables"/>）。テーブルを外す経路（削除・一括削除・
/// 削除の Redo・追加と複製の Undo）はどれもここを通るので、名指しもこの 1 か所で行う。
/// </para>
/// </remarks>
internal static class EntityQueryRemoval
{
    /// <summary>指定エンティティのクエリを取り除き、元の位置とともに返す</summary>
    /// <param name="main">クエリを持つメイン ViewModel</param>
    /// <param name="entities">削除するエンティティ（図から外した後に呼ぶ）</param>
    /// <returns>取り除いたクエリと、取り除く前の位置（昇順）</returns>
    /// <remarks>
    /// 取り除いた後に、残ったクエリのうち削除したエンティティの列から型を借りるものを名指しする（一緒に削除した
    /// エンティティのクエリは取り除き済みなので数えない）。
    /// </remarks>
    public static List<(int Index, QueryDefinition Item)> Remove(
        MainViewModel main,
        IReadOnlyCollection<EntityViewModel> entities
    )
    {
        var entityIds = entities.Select(entity => entity.Id).ToHashSet();
        var removed = IndexedRemoval.RemoveWhere(
            main.Queries,
            query => entityIds.Contains(query.EntityId)
        );
        main.NotifyQueriesBorrowingFromRemovedTables(entities);
        return removed;
    }

    /// <summary>取り除いたクエリを元の位置へ戻す</summary>
    /// <param name="main">クエリを持つメイン ViewModel</param>
    /// <param name="removed"><see cref="Remove"/> が返した一覧</param>
    /// <remarks>
    /// クエリの一覧は Undo の対象外の操作（クエリ定義ダイアログの確定など）で差し替わることがあるので、
    /// 位置は一覧の長さで頭打ちにする（<see cref="IndexedRemoval.Restore{T}"/>）。
    /// </remarks>
    public static void Restore(
        MainViewModel main,
        IReadOnlyList<(int Index, QueryDefinition Item)> removed
    ) => IndexedRemoval.Restore(main.Queries, removed);
}
