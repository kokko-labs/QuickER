namespace QuickER.Provider;

/// <summary>DB の列の定義を、カタログから読んで書き直せるかを判定する入口（図の外の情報）</summary>
/// <remarks>
/// <para>
/// MySQL の列の変更は定義の全部を書き直すので、変えない部分（選択肢・既定値の式・生成列の式）もカタログから読んで書く。カタログが
/// 正しく返さない列を書き直すと、その部分が黙って壊れる。計画の段でその変更を外すために、取込がこの判定を
/// <see cref="SchemaImportResult.ColumnRewriteCheck"/> で持ち帰り、計画が <see cref="SyncPlanContext.ColumnRewriteCheck"/> で使う。
/// </para>
/// <para>どの定義が読めないかの判定は方言が持つ（判定の写しを計画に置かない）。持ち帰らない方言では <c>null</c>＝計画は何もしない。</para>
/// </remarks>
public interface IColumnRewriteCheck
{
    /// <summary>
    /// 型を図の表記で書く列の変更が、列の定義を壊すなら、読めない定義の表記を返す（壊さないなら <c>null</c>）
    /// </summary>
    /// <param name="tableName">表の名前（図での名前）</param>
    /// <param name="columnName">列の名前（図での名前）</param>
    /// <param name="writtenType">文が書く型の表記</param>
    string? UnreadablePartOfTypeChange(string tableName, string columnName, string writtenType);

    /// <summary>
    /// 定義の全部をカタログから読んで書く変更（説明・列順）が、列の定義を壊すなら、読めない定義の表記を返す（壊さないなら <c>null</c>）
    /// </summary>
    /// <param name="tableName">表の名前（図での名前）</param>
    /// <param name="columnName">列の名前（図での名前）</param>
    /// <param name="writtenType">同じ同期の先の文（表の追加・列の追加・列の変更）が書く型の表記（無ければ <c>null</c>＝列は DB の今の型のまま）</param>
    string? UnreadablePartOfRewrite(string tableName, string columnName, string? writtenType);
}
