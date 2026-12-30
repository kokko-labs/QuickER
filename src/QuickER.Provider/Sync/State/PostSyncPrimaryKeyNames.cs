using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.Provider.Sync.State;

/// <summary>同期の後に主キーが持つ名前（同期が付ける主キーの名前を決める 1 か所）</summary>
/// <remarks>
/// <para>
/// DB にある表の主キーは、列の変更のための付け直しでも、主キーの変更でも、DB の今の名前のまま。図は主キーの名前を持たないので、既定名で
/// 付け直すと、利用者が付けた名前が同期で黙って変わる。主キーの無かった表へ足す主キーと、作る表の主キーは既定名
/// （<see cref="ConstraintNames.PrimaryKey"/>）。
/// </para>
/// <para>
/// 主キーを付ける文の名前と、名前の重なりの判定（<see cref="Selection.SelectionRules"/>）が共有する。割れると、計画が通した名前を DB が
/// 断り、暗黙コミットの方言では主キーが外れたまま残る。
/// </para>
/// </remarks>
internal static class PostSyncPrimaryKeyNames
{
    /// <summary>DB にある表に、同期が付ける主キーの名前</summary>
    /// <param name="tableName">表名</param>
    /// <param name="live">DB の今の図（無ければ <c>null</c>）</param>
    /// <param name="limit">既定名を縮める方言の上限</param>
    public static string OfLiveTable(
        string tableName,
        LiveSchema? live,
        IdentifierLengthLimit limit
    ) => Effective(live?.PrimaryKeyName(tableName), tableName, limit);

    /// <summary>主キーの実効名（名前があればその名前、無ければ既定名）</summary>
    /// <param name="name">主キーの名前（作る表・主キーの無かった表なら <c>null</c>）</param>
    /// <param name="tableName">表名</param>
    /// <param name="limit">既定名を縮める方言の上限</param>
    public static string Effective(string? name, string tableName, IdentifierLengthLimit limit) =>
        name ?? ConstraintNames.PrimaryKey(tableName, limit);
}
