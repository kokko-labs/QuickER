using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;

/// <summary>既知の失敗の原因 1 つ（当たる組の全部で起きる）</summary>
/// <param name="Finding">指摘の番号</param>
/// <param name="FixedIn">直す区切り</param>
/// <param name="Stage">失敗の署名（<see cref="ColumnRoleRunner"/> の段の名前。コンパイルの段は診断の番号を添える）</param>
/// <param name="Applies">当たる組か</param>
/// <param name="DetailContains">失敗の文に含まれる断片（UI カルチャに依らない部分）</param>
internal sealed record ColumnRoleCause(
    string Finding,
    string FixedIn,
    string Stage,
    Func<ColumnRoleCell, bool> Applies,
    string DetailContains
);

/// <summary>型 × 役割の組の既知の失敗（原因ごとに 1 項目で書き、当たる組 1 つずつの項目へ展開して照合する）</summary>
/// <remarks>
/// 当たる組のどれか 1 つでも失敗しなくなれば赤になる（直ったのに残っている）。当たる組に無い組の失敗と、断片を含まない失敗も赤になる
/// （別の原因を同じ番号へ吸い込まない）。
/// </remarks>
internal static class ColumnRoleKnownFailures
{
    /// <summary>直す区切り：EF Core のモデル</summary>
    private const string EfCoreModelSlice = "区切り D（EF Core のモデル）";

    /// <summary>直す区切り：特別な列</summary>
    private const string SpecialColumnsSlice = "区切り H（特別な列）";

    /// <summary>原因</summary>
    /// <remarks>
    /// モデルの例外は 1 つの組で最初の 1 つだけが出る。inet・cidr の計算列が参照される組では、7FA2 の例外が v7-N1 の例外を隠す。
    /// </remarks>
    public static IReadOnlyList<ColumnRoleCause> Causes { get; } =
    [
        new(
            "7GB1",
            SpecialColumnsSlice,
            ColumnRoleRunner.CompileSignature("CS1061"),
            cell =>
                cell.Type.Name is ColumnRoleGrid.IpAddress or ColumnRoleGrid.Array
                && cell.Role.Referenced == ColumnReference.OtherUnique,
            "'Val'"
        ),
        new(
            "7FA1",
            EfCoreModelSlice,
            ColumnRoleRunner.ModelStage,
            cell => cell.Role.Referenced == ColumnReference.Narrower,
            "because it is not compatible"
        ),
        new(
            "7FA2",
            EfCoreModelSlice,
            ColumnRoleRunner.ModelStage,
            cell =>
                cell.Role.ValueSource != ColumnValueSource.User
                && cell.Role.Referenced == ColumnReference.Same,
            "its value cannot be changed after the entity has been added to the store"
        ),
        new(
            "CN-3",
            EfCoreModelSlice,
            ColumnRoleRunner.ModelStage,
            cell =>
                cell.Type.Name == ColumnRoleGrid.RowVersion
                && cell.Role
                    is {
                        IsKey: false,
                        ValueSource: ColumnValueSource.User,
                        Referenced: ColumnReference.Same
                    },
            "its value cannot be changed after the entity has been added to the store"
        ),
        new(
            "v7-N1",
            EfCoreModelSlice,
            ColumnRoleRunner.ModelStage,
            cell =>
                (
                    cell.Type.Name == ColumnRoleGrid.IpNetwork
                    || (
                        cell.Type.Name == ColumnRoleGrid.IpAddress
                        && cell.Role.Referenced != ColumnReference.OtherUnique
                    )
                )
                && (cell.Role.IsKey || cell.Role.IsUnique || cell.Role.IsUniqueWithNote)
                && !(
                    cell.Role.ValueSource != ColumnValueSource.User
                    && cell.Role.Referenced == ColumnReference.Same
                ),
            "cannot be used as a key because it has type '"
        ),
    ];

    /// <summary>一覧（原因 × 当たる組）</summary>
    public static KnownFailureSet Set { get; } =
        new(
            EngineIds.CodegenConfig,
            [
                .. from cause in Causes
                from cell in ColumnRoleGrid.RegularWithSync.Concat(ColumnRoleGrid.NightlyWithSync)
                // 同期の構成は EF Core を出さないので、モデルの段が無い
                where
                    cause.Applies(cell)
                    && !(cell.HasSync && cause.Stage == ColumnRoleRunner.ModelStage)
                select new KnownEntry(
                    cause.Finding,
                    KnownKind.Pending,
                    cause.FixedIn,
                    Reason: null,
                    cell.Id,
                    KnownMatch.ExactSignature,
                    cause.Stage,
                    ReasonContains: cause.DetailContains
                ),
            ]
        );
}
