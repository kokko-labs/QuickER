using System.Collections.Generic;
using QuickER.Model;

namespace QuickER.Provider;

/// <summary>
/// DB にあるのに図に入らず、キー・列・表の文を DB に断らせる制約 1 つ（無効化された制約と、取込の範囲の外の表が持つ外部キー。
/// 取込が持ち帰る図の外の情報）
/// </summary>
/// <param name="Kind">制約の種類</param>
/// <param name="Schema">
/// 制約を持つ表のスキーマ（Oracle）・データベース（MySQL）の名前。取込の範囲の表の制約なら <c>null</c>
/// </param>
/// <param name="Table">制約を持つ表（外部キーは子の表。取込の範囲の表なら図での名前、範囲の外の表なら DB の綴り）</param>
/// <param name="Name">制約の名前（DB の綴り）</param>
/// <param name="Columns">制約の列（制約の中の並び・DB の綴り）</param>
/// <param name="ReferencedTable">外部キーの参照先の表（図での名前。ほかの種類は <c>null</c>）</param>
/// <param name="ReferencedColumns">外部キーが参照する列（参照先のキーの並び・DB の綴り。ほかの種類は空）</param>
/// <remarks>
/// <para>
/// 計画はこの制約に断られる変更を外して名指しする（<see cref="SyncPlanWarningKind.BlockedByUnmodeledConstraint"/>）。DDL を暗黙に
/// コミットする方言では、断られる前に外した外部キーが消えたまま残るため。
/// </para>
/// <para>
/// 埋めるのは Oracle（無効化された制約と、ほかのスキーマの表の外部キー）と MySQL（ほかのデータベースの表の外部キー）の取込だけ
/// （<see cref="SchemaImportResult.UnmodeledConstraints"/>）。DDL をトランザクションで流す方言は、断られれば外した制約も戻るので埋めない。
/// 接続した利用者から見えない表の外部キーは、カタログに出ないので入らない。
/// </para>
/// </remarks>
public sealed record UnmodeledConstraint(
    ConstraintNameKind Kind,
    string? Schema,
    string Table,
    string Name,
    IReadOnlyList<string> Columns,
    string? ReferencedTable,
    IReadOnlyList<string> ReferencedColumns
)
{
    /// <summary>警告に並べる名指し（「表.制約名」。取込の範囲の外の表なら「スキーマ.表.制約名」）</summary>
    public string DisplayName => Schema is null ? $"{Table}.{Name}" : $"{Schema}.{Table}.{Name}";

    /// <summary>制約を持つ表が、取込の範囲のこの表か（範囲の外の同じ名前の表は別の表）</summary>
    /// <param name="table">図の表の名前</param>
    public bool IsOn(string table) => Schema is null && SchemaNames.AreSame(Table, table);

    /// <summary>この表を参照する外部キーか</summary>
    /// <param name="table">図の表の名前</param>
    public bool References(string table) =>
        Kind == ConstraintNameKind.ForeignKey && SchemaNames.AreSame(ReferencedTable, table);
}
