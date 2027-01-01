using System.Collections.Generic;
using QuickER.Model;

namespace QuickER.Provider;

/// <summary>
/// DB にあるのに図に入らない制約 1 つ（無効化された制約と、取込の範囲の外の表が持つ外部キー）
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
/// 取込が、データベースにだけある物の一覧（<see cref="DatabaseObjectCollector.AddUnmodeledConstraints"/>）へ渡す。表示だけに使い、同期の計画は
/// 読まない（この制約のために断られる変更は、計画から外さずに流して DB に断らせる）。
/// </para>
/// <para>
/// 読むのは Oracle（無効化された制約と、ほかのスキーマの表の外部キー）と MySQL（ほかのデータベースの表の外部キー）の取込。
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
);
