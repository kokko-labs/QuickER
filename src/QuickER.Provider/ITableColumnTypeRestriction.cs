using QuickER.Model;

namespace QuickER.Provider;

/// <summary>DB の表が、足す列の宣言の型を限る事実（図の外の情報）</summary>
/// <remarks>
/// <para>
/// 図は表のオプションを持たないので、計画は図からは表が列の型を限ることを知らない。SQLite の STRICT の表は、決まった型の名前のほかの型の
/// 列を <c>ALTER TABLE … ADD COLUMN</c> で足す文を断る（作り直しは STRICT を落とすので断られない）。計画の段でその列の追加を外すために、
/// 取込がこの事実を <see cref="SchemaImportResult.ColumnTypeRestrictions"/> で持ち帰り、計画が
/// <see cref="SyncPlanContext.ColumnTypeRestrictions"/> で使う。
/// </para>
/// <para>
/// 受ける型の判定と、同期スクリプトが書く型の表記は方言が持つ（判定の写しを計画に置かない）。持ち帰らない方言と、型を限る表の無い DB
/// では空＝計画は何もしない。
/// </para>
/// </remarks>
public interface ITableColumnTypeRestriction
{
    /// <summary>型を限る表の名前（DB の綴り）</summary>
    string TableName { get; }

    /// <summary>
    /// 足す列の、同期スクリプトが書く宣言の型を表が断るなら、その型の表記を返す（受けるなら <c>null</c>）
    /// </summary>
    /// <param name="column">足す列（図の列）</param>
    string? RefusedTypeOf(Column column);
}
