namespace QuickER.Provider;

/// <summary>
/// 同期の実行器の接続では外部キーの検査が断られる親のキー 1 つ（DB の外＝アプリで登録した照合順序を使う主キー・一意制約・一意の索引。
/// 取込が持ち帰る図の外の情報）
/// </summary>
/// <remarks>
/// <para>
/// 外部キーの検査（<c>PRAGMA foreign_key_check</c>）は親のキーの索引で親の行を引くので、その索引が実行器の接続の持たない照合順序を使うと
/// <c>no such collation sequence</c> で断られる。同期の前に検査できた子の表の検査が同期の後に断られると、実行器は同期全体を巻き戻す。
/// 計画はこのキーへの外部キーを足す項目を外して名指しする（<see cref="SyncPlanWarningKind.ForeignKeyToUncheckableParentKey"/>）。
/// </para>
/// <para>
/// 埋めるのは SQLite の取込だけ（<see cref="SchemaImportResult.UncheckableParentKeys"/>）。判定は SQL もエラーの文も解析しない（方言の実装の remarks）。
/// </para>
/// </remarks>
/// <param name="Table">キーを持つ親の表（DB の綴り）</param>
/// <param name="Columns">キーの列（索引のキーの列の並び・DB の綴り）</param>
/// <param name="Detail">
/// 外部キーを外した警告に並べる名指し（主キーは <c>PRIMARY KEY (列, …) COLLATE 照合順序</c>、一意制約は <c>UNIQUE (列, …) COLLATE 照合順序</c>、
/// 一意の索引は <c>INDEX 名前 COLLATE 照合順序</c>。照合順序は使えない最初のもの）
/// </param>
public sealed record UncheckableParentKey(
    string Table,
    IReadOnlyList<string> Columns,
    string Detail
);
