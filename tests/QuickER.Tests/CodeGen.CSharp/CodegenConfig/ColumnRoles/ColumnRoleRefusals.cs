using QuickER.CodeGen.CSharp.Resources;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;

/// <summary>生成が断るのが正しい組の宣言 1 つ</summary>
/// <param name="Applies">断る組か</param>
/// <param name="DiagnosticKey">診断の種類（resx のキー）</param>
/// <param name="Reason">断るのが正しい理由</param>
/// <param name="Source">根拠の節</param>
internal sealed record ColumnRoleRefusal(
    Func<ColumnRoleCell, bool> Applies,
    string DiagnosticKey,
    string Reason,
    string Source
);

/// <summary>型 × 役割の組のうち、生成が断るのが正しい組の宣言</summary>
/// <remarks>
/// <para>
/// 宣言に無い組を断ったら赤・宣言した組が通ったら赤・診断が対象の表と列を名指ししなければ赤にする（<see cref="ColumnRoleRunner"/>）。
/// 1 組にも当たらない宣言も赤にする（<c>ColumnRoleGridTests.Refusals_ApplyToSomeCell</c>）。
/// </para>
/// <para>
/// 組の述語は型と役割の水準から決め、製品の診断の判定を呼ばない。断りすぎ（使えるはずの組を断る）はここに書かず、既知の失敗に載せる。
/// </para>
/// </remarks>
internal static class ColumnRoleRefusals
{
    /// <summary>宣言</summary>
    public static IReadOnlyList<ColumnRoleRefusal> All { get; } =
    [
        new(
            cell =>
                cell.Type.Name == ColumnRoleGrid.Unbounded
                && cell.Role.IsKey
                && cell.Variant != ColumnRoleVariant.IncludeUnbounded,
            nameof(Strings.CodeGen_Error_PrimaryKeyUnboundedBinaryColumn),
            "除外した列は SELECT に入らないので、主キーを読み戻せない",
            "src/QuickER.Runtime/CLAUDE.binary-columns.md「無制限バイナリ列の除外」"
        ),
        new(
            cell => cell.Type.Name == ColumnRoleGrid.RowVersion && cell.Role.IsKey,
            nameof(Strings.CodeGen_Error_PrimaryKeyRowVersionColumn),
            "行バージョンは DB が値を作って更新のたびに変えるので、INSERT にキーを送れず、行を指せない",
            "src/QuickER.Runtime/CLAUDE.crud.md「rowversion による楽観排他」"
        ),
        new(
            cell =>
                cell.HasSync
                && cell.Type.Name
                    is ColumnRoleGrid.IpAddress
                        or ColumnRoleGrid.IpNetwork
                        or ColumnRoleGrid.Array,
            nameof(Strings.CodeGen_Error_SyncUnsupportedPrimaryKeyType),
            "同期の 2 つの DB（SQL Server と SQLite）のどちらにも無い型で、キーを両方の DB で突き合わせるテキスト形を決められない",
            "src/QuickER.CodeGen.CSharp/CLAUDE.relations.md「同期の主キーの型」"
        ),
    ];
}
