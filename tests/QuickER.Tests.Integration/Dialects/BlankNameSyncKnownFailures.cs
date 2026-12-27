using QuickER.Dialects;
using QuickER.Tests.Provider;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>名前の無い表と列の同期（実 DB）の既知の失敗の一覧</summary>
/// <remarks>
/// 空の識別子を持つ文を DB が断る。DDL をトランザクションで戻す方言（SQL Server・PostgreSQL）では在った物が残り、暗黙に
/// コミットする方言（MySQL・Oracle）では、その文より前に外した別の表の外部キーと一意制約が消えたまま残る。主キーを外す文は、
/// 表と列を足す文より後ろに並ぶので、断られたときにはまだ外していない。
/// </remarks>
internal static class BlankNameSyncKnownFailures
{
    /// <summary>DB が断り、在った物は残った</summary>
    public const string Refused = "DB が断った（在った物は残った）";

    /// <summary>DB が断り、外した外部キーが消えたまま残った</summary>
    public const string LostForeignKey = "DB が断り、消えたまま残った：外部キー FK_Other_Master";

    /// <summary>DB が断り、外した一意制約が消えたまま残った</summary>
    public const string LostUniqueConstraint = "DB が断り、消えたまま残った：一意制約 UQ_Keyed";

    private const string RefusedFinding = "S2DD4（DB が断る）";

    private const string LostFinding = "S2DD4（外部キーが消える）";

    private const string LostUniqueFinding = "S2DD4（一意制約が消える）";

    /// <summary>方言の一覧</summary>
    /// <param name="dialect">方言名</param>
    public static KnownFailureSet For(string dialect) =>
        CommitsImplicitly(dialect)
            ? new(
                EngineIds.Dialect,
                [
                    Pending(
                        RefusedFinding,
                        Refused,
                        c => c.Rebuild is BlankNameRebuild.None or BlankNameRebuild.PrimaryKey
                    ),
                    Pending(
                        LostFinding,
                        LostForeignKey,
                        c => c.Rebuild == BlankNameRebuild.ForeignKey
                    ),
                    Pending(
                        LostUniqueFinding,
                        LostUniqueConstraint,
                        c => c.Rebuild == BlankNameRebuild.UniqueConstraint
                    ),
                ]
            )
            : new(EngineIds.Dialect, [Pending(RefusedFinding, Refused, _ => true)]);

    /// <summary>方言の項目ごとの、当たる組の集まり</summary>
    /// <param name="dialect">方言名</param>
    public static IReadOnlyDictionary<string, string> SpreadsOf(string dialect) =>
        dialect switch
        {
            DialectNames.SqlServer => new Dictionary<string, string>
            {
                [RefusedFinding] = "40 組 cf015be600053bd3",
            },
            DialectNames.PostgreSql => new Dictionary<string, string>
            {
                [RefusedFinding] = "40 組 b9f90d82acdd1646",
            },
            DialectNames.MySql => new Dictionary<string, string>
            {
                [RefusedFinding] = "20 組 db5c21948dfa8371",
                [LostFinding] = "10 組 7e344150afe54f36",
                [LostUniqueFinding] = "10 組 66f74028958f5d0c",
            },
            DialectNames.Oracle => new Dictionary<string, string>
            {
                [RefusedFinding] = "20 組 d81beb18da701650",
                [LostFinding] = "10 組 004ffb6d889aca71",
                [LostUniqueFinding] = "10 組 a968cd1a0b46efd1",
            },
            _ => throw new ArgumentOutOfRangeException(nameof(dialect), dialect, "流さない方言"),
        };

    private static bool CommitsImplicitly(string dialect) =>
        dialect is DialectNames.MySql or DialectNames.Oracle;

    private static KnownEntry Pending(
        string finding,
        string detail,
        Func<BlankNameCase, bool> matches
    ) =>
        new(
            finding,
            KnownKind.Pending,
            "round2-second-fixes",
            null,
            BlankNameSyncTestsBase.Scope,
            KnownMatch.Predicate,
            Predicate: failure =>
                failure.Source is BlankNameProblem problem
                && problem.Detail == detail
                && NameForms.IsBlank(problem.Case.Form)
                && matches(problem.Case)
        );
}
