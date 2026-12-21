using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>EF Core のプロバイダとその ADO のドライバ</summary>
public enum HeldBackDriver
{
    /// <summary>Microsoft.Data.SqlClient（<c>UseSqlServer</c>）</summary>
    SqlClient,

    /// <summary>Microsoft.Data.Sqlite（<c>UseSqlite</c>）</summary>
    Sqlite,

    /// <summary>Npgsql（<c>UseNpgsql</c>）</summary>
    Npgsql,

    /// <summary>MySql.Data（MySql.EntityFrameworkCore の <c>UseMySQL</c>）</summary>
    MySqlData,

    /// <summary>ODP.NET（Oracle.ManagedDataAccess・<c>UseOracle</c>）</summary>
    OdpNet,
}

/// <summary>ファクトリが文脈に接続を持たせる作り方</summary>
public enum HeldBackConstruction
{
    /// <summary>オプションに接続文字列を渡す（<c>UseXxx(connectionString)</c>）</summary>
    ConnectionString,

    /// <summary>接続なしで構成し（<c>UseXxx()</c>）、作った文脈に接続文字列を付ける（<c>SetConnectionString</c>）</summary>
    RuntimeConnectionString,

    /// <summary>オプションにデータソースを渡す（<c>UseNpgsql(dataSource)</c>）</summary>
    DataSource,

    /// <summary>オプションに利用者の接続を渡す（<c>contextOwnsConnection: false</c>）</summary>
    PassedNotOwned,

    /// <summary>オプションに接続を渡し、文脈に持たせる（<c>contextOwnsConnection: true</c>）</summary>
    PassedOwned,

    /// <summary>接続なしで構成し、作った文脈に利用者の接続を付ける（<c>SetDbConnection(connection, false)</c>）</summary>
    AttachedNotOwned,

    /// <summary>接続なしで構成し、作った文脈に接続を付けて持たせる（<c>SetDbConnection(connection, true)</c>）</summary>
    AttachedOwned,
}

/// <summary>ファクトリが文脈を貸し出す形</summary>
public enum HeldBackPooling
{
    /// <summary>破棄された文脈を、破棄せずに次の貸し出しで同じインスタンスのまま返す（プールの観測できる振る舞い）</summary>
    Pooled,

    /// <summary>貸し出しのたびに新しい文脈を作る</summary>
    NotPooled,
}

/// <summary>文脈のオプションに <c>HeldBackConnectionInterceptor</c> があるか</summary>
public enum HeldBackInterception
{
    /// <summary>オプションにある（<c>AddGeneratedEfCoreRepositories</c> の形）</summary>
    Added,

    /// <summary>オプションに無い（利用者が自分で組んだオプションで足していない形）</summary>
    Absent,
}

/// <summary>2 つめの文脈を差し替えて戻す流れ</summary>
public enum HeldBackSequence
{
    /// <summary>1 回の保存で 1 回差し替えて戻す</summary>
    Once,

    /// <summary>
    /// 続けて 2 回の保存で差し替えて戻す（1 回目の保存の最初の文脈を、2 つめの文脈より先に戻す。プールするファクトリでは
    /// 2 回目の保存が同じ 2 つめの文脈をもう一度差し替える）
    /// </summary>
    TwoSaves,

    /// <summary>
    /// 2 つめの文脈の接続を EF Core が破棄しようとした最中に、同じファクトリのほかの文脈を普通に破棄し、さらに別の文脈を
    /// 差し替える（差し替えの最中という状態が文脈ごとで、ほかの文脈に混ざらない）
    /// </summary>
    Nested,
}

/// <summary>2 つめの文脈の接続の持ち主の行の入力</summary>
/// <param name="Driver">ドライバ</param>
/// <param name="Construction">文脈の作り方</param>
/// <param name="Pooling">貸し出しの形</param>
/// <param name="Interception">インターセプターがあるか</param>
/// <param name="Sequence">差し替えて戻す流れ</param>
public sealed record HeldBackOwnershipCase(
    HeldBackDriver Driver,
    HeldBackConstruction Construction,
    HeldBackPooling Pooling,
    HeldBackInterception Interception,
    HeldBackSequence Sequence
)
{
    /// <summary>利用者が持ち続ける接続を文脈に渡す作り方か（渡した接続・付けた接続で、文脈に持たせない）</summary>
    public bool UserKeepsConnection =>
        Construction
            is HeldBackConstruction.PassedNotOwned
                or HeldBackConstruction.AttachedNotOwned;

    /// <summary>文脈が自分の接続を持つ作り方か（EF Core が接続を差し替えるときに破棄しようとする）</summary>
    public bool ContextOwnsConnection => HeldBackOwnershipRows.ContextOwns(Construction);
}

/// <summary>作らない組（ドライバ × 作り方）と理由</summary>
/// <param name="Driver">ドライバ</param>
/// <param name="Construction">作り方</param>
/// <param name="Reason">作らない理由（プロバイダ・ドライバの公開の API の事実）</param>
public sealed record HeldBackExclusion(
    HeldBackDriver Driver,
    HeldBackConstruction Construction,
    string Reason
);

/// <summary>
/// EF Core 版 Repository の 2 つめの文脈（<c>EfCoreRepositoryCore.HeldBackContext</c>）を戻した後の接続の持ち主の表
/// （ドライバ × 作り方 × 貸し出しの形。DB に接続しない）
/// </summary>
/// <remarks>
/// <para>
/// 行はドライバ × 作り方 × 貸し出しの形 × インターセプターの有無 × 流れの全組から、作らない組（<see cref="Excluded"/>）と
/// 流さない流れ（<see cref="SequenceRuns"/>）を除いたもの。作らない組はプロバイダ・ドライバの公開の API に形が無いものだけで、
/// どの貸し出しの形でも作らない。全組がちょうど一方にあることは
/// <c>HeldBackOwnershipRuntimeTests.Rows_CoverEveryCombinationOrExclusion</c> が見る。
/// </para>
/// <para>
/// 行 Id は <c>{ドライバ}-{作り方}-{貸し出しの形}-{インターセプター}-{流れ}</c>（小文字のケバブ）。どの行も分岐の軸の台帳の項目
/// <c>m6-held-back-own-connection</c> の札を持つ。台帳の水準が名指す形の Id（<see cref="ShapeIdOf"/>）はインターセプターと
/// 流れを持たず、その形の全部の行の実装先をまとめる。
/// </para>
/// </remarks>
public static class HeldBackOwnershipRows
{
    /// <summary>行の札が名指す台帳の項目</summary>
    public const string LedgerItem = "m6-held-back-own-connection";

    /// <summary>作らない組（ドライバ × 作り方）</summary>
    public static IReadOnlyList<HeldBackExclusion> Excluded { get; } =
    [
        new(
            HeldBackDriver.SqlClient,
            HeldBackConstruction.DataSource,
            "Microsoft.Data.SqlClient に DbDataSource の実装が無く、UseSqlServer もデータソースを受けない"
        ),
        new(
            HeldBackDriver.Sqlite,
            HeldBackConstruction.DataSource,
            "Microsoft.Data.Sqlite に DbDataSource の実装が無く、UseSqlite もデータソースを受けない"
        ),
        new(
            HeldBackDriver.MySqlData,
            HeldBackConstruction.DataSource,
            "MySql.Data に DbDataSource の実装が無く、MySql.EntityFrameworkCore の UseMySQL もデータソースを受けない"
        ),
        new(
            HeldBackDriver.OdpNet,
            HeldBackConstruction.DataSource,
            "ODP.NET は OracleDataSource を持つが、Oracle.EntityFrameworkCore の UseOracle はデータソースを受けない"
        ),
        new(
            HeldBackDriver.MySqlData,
            HeldBackConstruction.PassedOwned,
            "MySql.EntityFrameworkCore の UseMySQL は contextOwnsConnection を受けず、オプションに渡した接続を文脈に持たせる形が無い"
        ),
    ];

    /// <summary>表</summary>
    public static ScenarioTable<HeldBackOwnershipCase> Table { get; } =
        new(
            "HeldBackOwnership",
            from driver in Enum.GetValues<HeldBackDriver>()
            from construction in Enum.GetValues<HeldBackConstruction>()
            where !IsExcluded(driver, construction)
            from interception in Enum.GetValues<HeldBackInterception>()
            from sequence in Enum.GetValues<HeldBackSequence>()
            where SequenceRuns(construction, interception, sequence)
            from pooling in Enum.GetValues<HeldBackPooling>()
            select new ScenarioRow<HeldBackOwnershipCase>(
                IdOf(driver, construction, pooling, interception, sequence),
                null,
                $"{driver} の文脈を {construction} で作り {pooling} で貸し出すファクトリ（インターセプター {interception}・流れ {sequence}）で、"
                    + "2 つめの文脈を戻した後に次に借りた文脈の接続が開け、接続文字列が借りる前と同じで、利用者の接続を破棄せず、"
                    + "インターセプターがあれば普通に破棄した文脈は自分の接続を破棄する",
                new HeldBackOwnershipCase(driver, construction, pooling, interception, sequence)
            )
            {
                Tag = RowTag.Ledger(LedgerItem),
            }
        );

    /// <summary>既知の失敗の行 → 理由（インターセプターが無い構成の割り切り。理由は docs/code-generation-backends.md「EF Core mode (GenerateEfCoreRepositories)」の節を名指す）</summary>
    /// <remarks>
    /// <para>
    /// どれもインターセプターが無く、プールするファクトリの行。プールしないファクトリは文脈ごと破棄するので、戻した接続を
    /// 次の貸し出しが使わない。Microsoft.Data.Sqlite は破棄した接続も開けるので、同じ形でも開けるかでは見分けられず、
    /// 既知の失敗に載らない（MySql.Data は渡した接続を文脈に持たせる形が無い）。
    /// </para>
    /// </remarks>
    public static IReadOnlyDictionary<string, string> Known { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [
                IdOf(
                    HeldBackDriver.SqlClient,
                    HeldBackConstruction.PassedOwned,
                    HeldBackPooling.Pooled,
                    HeldBackInterception.Absent,
                    HeldBackSequence.Once
                )
            ] = PassedOwnedReason,
            [
                IdOf(
                    HeldBackDriver.Npgsql,
                    HeldBackConstruction.PassedOwned,
                    HeldBackPooling.Pooled,
                    HeldBackInterception.Absent,
                    HeldBackSequence.Once
                )
            ] = PassedOwnedReason,
            [
                IdOf(
                    HeldBackDriver.OdpNet,
                    HeldBackConstruction.PassedOwned,
                    HeldBackPooling.Pooled,
                    HeldBackInterception.Absent,
                    HeldBackSequence.Once
                )
            ] = PassedOwnedReason,
            [
                IdOf(
                    HeldBackDriver.Npgsql,
                    HeldBackConstruction.RuntimeConnectionString,
                    HeldBackPooling.Pooled,
                    HeldBackInterception.Absent,
                    HeldBackSequence.Once
                )
            ] = SilentDisposalReason,
            [
                IdOf(
                    HeldBackDriver.Npgsql,
                    HeldBackConstruction.DataSource,
                    HeldBackPooling.Pooled,
                    HeldBackInterception.Absent,
                    HeldBackSequence.Once
                )
            ] = SilentDisposalReason,
            [
                IdOf(
                    HeldBackDriver.Npgsql,
                    HeldBackConstruction.AttachedOwned,
                    HeldBackPooling.Pooled,
                    HeldBackInterception.Absent,
                    HeldBackSequence.Once
                )
            ] = SilentDisposalReason,
            [
                IdOf(
                    HeldBackDriver.OdpNet,
                    HeldBackConstruction.RuntimeConnectionString,
                    HeldBackPooling.Pooled,
                    HeldBackInterception.Absent,
                    HeldBackSequence.Once
                )
            ] = SilentDisposalReason,
            [
                IdOf(
                    HeldBackDriver.OdpNet,
                    HeldBackConstruction.AttachedOwned,
                    HeldBackPooling.Pooled,
                    HeldBackInterception.Absent,
                    HeldBackSequence.Once
                )
            ] = SilentDisposalReason,
        };

    /// <summary>理由の末尾に添える docs の節の名指し</summary>
    private const string KnownLimitation =
        "docs/code-generation-backends.md「EF Core mode (GenerateEfCoreRepositories)」の HeldBackConnectionInterceptor を足さない構成の既知の制限";

    private const string PassedOwnedReason =
        "インターセプターが無いと、contextOwnsConnection: true で渡した接続は、2 つめの文脈が共有の接続へ差し替えた時点で EF Core が破棄し、戻せない（"
        + KnownLimitation
        + "）";

    private const string SilentDisposalReason =
        "インターセプターが無いと、文脈が実行時に持った接続を EF Core が破棄したかを Disposed で見るが、Npgsql と ODP.NET は破棄で Disposed を鳴らさないので、破棄済みの接続を戻す（"
        + KnownLimitation
        + "）";

    /// <summary>文脈が自分の接続を持つ作り方か（オプションの接続文字列・実行時の接続文字列・データソース・持たせた接続）</summary>
    /// <param name="construction">作り方</param>
    public static bool ContextOwns(HeldBackConstruction construction) =>
        construction
            is HeldBackConstruction.ConnectionString
                or HeldBackConstruction.RuntimeConnectionString
                or HeldBackConstruction.DataSource
                or HeldBackConstruction.PassedOwned
                or HeldBackConstruction.AttachedOwned;

    /// <summary>
    /// 作り方 × インターセプター × 流れの組を流すか（1 回の流れはどの組も流す。続けて 2 回と入れ子はインターセプターがある組だけ、
    /// 入れ子はさらに文脈が自分の接続を持つ作り方だけ）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 続けて 2 回と入れ子が確かめるのは、インターセプターの文脈ごとの状態（差し替えの間だけ破棄を止める・ほかの文脈に混ざらない・
    /// EF Core のロガーが 2 回目の破棄もインターセプターへ渡す）で、インターセプターが無い組はその状態を通らない。入れ子の流れは
    /// EF Core が 2 つめの文脈の接続を破棄しようとした時点（ConnectionDisposing）で始まり、EF Core がそれを呼ぶのは文脈が自分の
    /// 接続を持つときだけなので、持たない作り方では流れが始まらない。
    /// </para>
    /// </remarks>
    /// <param name="construction">作り方</param>
    /// <param name="interception">インターセプターがあるか</param>
    /// <param name="sequence">流れ</param>
    public static bool SequenceRuns(
        HeldBackConstruction construction,
        HeldBackInterception interception,
        HeldBackSequence sequence
    ) =>
        sequence switch
        {
            HeldBackSequence.Once => true,
            HeldBackSequence.TwoSaves => interception == HeldBackInterception.Added,
            HeldBackSequence.Nested => interception == HeldBackInterception.Added
                && ContextOwns(construction),
            _ => throw new ArgumentOutOfRangeException(nameof(sequence), sequence, null),
        };

    /// <summary>作らない組か</summary>
    /// <param name="driver">ドライバ</param>
    /// <param name="construction">作り方</param>
    public static bool IsExcluded(HeldBackDriver driver, HeldBackConstruction construction) =>
        Excluded.Any(exclusion =>
            exclusion.Driver == driver && exclusion.Construction == construction
        );

    /// <summary>行 Id（<c>{ドライバ}-{作り方}-{貸し出しの形}-{インターセプター}-{流れ}</c>）</summary>
    /// <param name="driver">ドライバ</param>
    /// <param name="construction">作り方</param>
    /// <param name="pooling">貸し出しの形</param>
    /// <param name="interception">インターセプターがあるか</param>
    /// <param name="sequence">流れ</param>
    public static string IdOf(
        HeldBackDriver driver,
        HeldBackConstruction construction,
        HeldBackPooling pooling,
        HeldBackInterception interception,
        HeldBackSequence sequence
    ) =>
        $"{Kebab(driver.ToString())}-{Kebab(construction.ToString())}-{Kebab(pooling.ToString())}"
        + $"-{Kebab(interception.ToString())}-{Kebab(sequence.ToString())}";

    /// <summary>ドライバを使う EF Core 版の実装先</summary>
    /// <param name="driver">ドライバ</param>
    public static RuntimeTarget TargetOf(HeldBackDriver driver) =>
        driver switch
        {
            HeldBackDriver.SqlClient => RuntimeTarget.EfCoreSqlServer,
            HeldBackDriver.Sqlite => RuntimeTarget.EfCoreSqlite,
            HeldBackDriver.Npgsql => RuntimeTarget.EfCorePostgreSql,
            HeldBackDriver.MySqlData => RuntimeTarget.EfCoreMySql,
            HeldBackDriver.OdpNet => RuntimeTarget.EfCoreOracle,
            _ => throw new ArgumentOutOfRangeException(nameof(driver), driver, null),
        };

    /// <summary>ドライバに依らない形の Id（<c>{作り方}-{貸し出しの形}</c>。その形の行を持つドライバの実装先をまとめて名指す）</summary>
    /// <param name="construction">作り方</param>
    /// <param name="pooling">貸し出しの形</param>
    public static string ShapeIdOf(HeldBackConstruction construction, HeldBackPooling pooling) =>
        $"{Kebab(construction.ToString())}-{Kebab(pooling.ToString())}";

    /// <summary>
    /// 分岐の軸の台帳の照らす先に使う Id → その Id の行が流れる実装先の名前（行 Id はドライバの実装先、ドライバに依らない形の Id はその形の行を持つドライバの実装先の和）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 2 つめの文脈の貸し出し方（プールするファクトリ・利用者の接続）は EF Core 版の 5 つの実装先に共通の分岐で、どの実装先でも、その実装先のドライバの行が流す。
    /// 台帳の水準の照らす先は 1 つの Id なので、形の Id で 5 つの実装先の行をまとめて名指す。
    /// </para>
    /// </remarks>
    public static IReadOnlyDictionary<string, IReadOnlySet<string>> LedgerTargets { get; } =
        BuildLedgerTargets();

    private static Dictionary<string, IReadOnlySet<string>> BuildLedgerTargets()
    {
        var targets = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);

        foreach (var row in Table)
        {
            var target = TargetOf(row.Input.Driver).ToString();
            targets[row.Id] = new HashSet<string>([target], StringComparer.Ordinal);

            var shape = ShapeIdOf(row.Input.Construction, row.Input.Pooling);

            if (!targets.TryGetValue(shape, out var union))
            {
                union = new HashSet<string>(StringComparer.Ordinal);
                targets[shape] = union;
            }

            ((HashSet<string>)union).Add(target);
        }

        return targets;
    }

    private static string Kebab(string name) =>
        string.Concat(
            name.Select(
                (character, index) =>
                    char.IsUpper(character) && index > 0
                        ? "-" + char.ToLowerInvariant(character)
                        : char.ToLowerInvariant(character).ToString()
            )
        );
}
