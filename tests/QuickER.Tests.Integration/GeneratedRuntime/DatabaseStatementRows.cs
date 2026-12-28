using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>DB に届いた後の失敗の起こし方（DB のコンテナを使う）</summary>
public enum DatabaseStatementShape
{
    /// <summary>X1：同じキーを 2 回挿入する（一意制約の違反＝サーバーが答えた失敗）</summary>
    UniqueViolation,

    /// <summary>X5：別の接続が同じキーの行を入れたトランザクションを開いたまま、コマンドのタイムアウト 1 秒で書く（ロック待ちの時間切れ）</summary>
    LockTimeout,

    /// <summary>X6：中継越しの接続で X5 と同じロック待ちの書き込みを流し、待ちの間に中継の両側をリセットする</summary>
    LockReset,

    /// <summary>X7：ロック待ちの間に、別の接続からその書き込みのセッションを殺す</summary>
    SessionKill,

    /// <summary>P1：表の AFTER INSERT のトリガーで待ち、待ちの間に中継の両側をリセットする（文が確定した後の切断）</summary>
    ResetDuringTrigger,

    /// <summary>C1：中継がクライアントの側を閉じてから COMMIT の塊を上流へ送り、送った直後に上流の側を閉じる（Oracle は COMMIT の前にテストのインターセプターが網の形の例外を投げる合成）</summary>
    ResetOnCommit,

    /// <summary>T1：外のトランザクション（<c>TransactionScope</c>）の中で X6 と同じロック待ちの書き込みを流し、中継をリセットする（scope は完了しない）</summary>
    AmbientTransaction,

    /// <summary>H1・H2：Save フックの中で中継の両側をリセットし、文脈の書き込みを流す（H1）か、フックが自分の例外を投げる（H2）</summary>
    SaveHookContext,

    /// <summary>U1：利用者が開いた接続を DbContext に渡して書く（成功する書き込み）</summary>
    UserOpenedConnection,
}

/// <summary>DB に届いた後の失敗の行で流す操作</summary>
public enum DatabaseStatementOperation
{
    /// <summary>自動コミットの書き込み（<c>InsertAsync</c>）</summary>
    Insert,

    /// <summary>明示のトランザクションの保存（<c>SaveAsync</c>。EF Core 版は何もしない Save フックを登録して明示のトランザクションの経路を通す）</summary>
    Save,

    /// <summary>Save フックの文脈の <c>ExecuteSqlAsync</c>（顧客の <c>SaveAsync</c> の After のフック）</summary>
    HookExecuteSql,

    /// <summary>Save フックの文脈の <c>WriteBinaryColumnAsync</c>（値の探りの表の <c>SaveAsync</c> の After のフック）</summary>
    HookWriteBinary,

    /// <summary>
    /// 顧客の <c>SaveAsync</c> の After のフックが中継をリセットした後、文脈を使わずに網の形の例外を投げる
    /// （巻き戻しとトランザクションの破棄は切れた接続の上で失敗し、どちらもフックの例外を置き換えない）
    /// </summary>
    HookThrow,
}

/// <summary>DB に届いた後の失敗の行の入力</summary>
/// <param name="Driver">ドライバと実装先</param>
/// <param name="Shape">起こし方</param>
/// <param name="Operation">操作</param>
public sealed record DatabaseStatementCase(
    DatabaseDriver Driver,
    DatabaseStatementShape Shape,
    DatabaseStatementOperation Operation
)
{
    /// <summary>設計の表の名前（X1・X5a・X5b・X6a・X6b・X7・P1・C1・T1・H1・H2・U1）</summary>
    public string Label =>
        (Shape, Operation) switch
        {
            (DatabaseStatementShape.SaveHookContext, DatabaseStatementOperation.HookThrow) => "H2",
            (DatabaseStatementShape.UniqueViolation, _) => "X1",
            (DatabaseStatementShape.LockTimeout, DatabaseStatementOperation.Insert) => "X5a",
            (DatabaseStatementShape.LockTimeout, _) => "X5b",
            (DatabaseStatementShape.LockReset, DatabaseStatementOperation.Insert) => "X6a",
            (DatabaseStatementShape.LockReset, _) => "X6b",
            (DatabaseStatementShape.SessionKill, _) => "X7",
            (DatabaseStatementShape.ResetDuringTrigger, _) => "P1",
            (DatabaseStatementShape.ResetOnCommit, _) => "C1",
            (DatabaseStatementShape.AmbientTransaction, _) => "T1",
            (DatabaseStatementShape.SaveHookContext, _) => "H1",
            _ => "U1",
        };

    /// <summary>別の接続が同じキーの行を入れたトランザクションを開いたまま流すか（ロック待ちの行）</summary>
    public bool WaitsOnLock =>
        Shape
            is DatabaseStatementShape.LockTimeout
                or DatabaseStatementShape.LockReset
                or DatabaseStatementShape.SessionKill
                or DatabaseStatementShape.AmbientTransaction;

    /// <summary>操作のセッションが待っているのを見てから失敗を起こすか（起こした時、文はもう DB に届いている）</summary>
    public bool FailsAfterWaitIsSeen =>
        Shape
            is DatabaseStatementShape.LockReset
                or DatabaseStatementShape.SessionKill
                or DatabaseStatementShape.ResetDuringTrigger
                or DatabaseStatementShape.AmbientTransaction;

    /// <summary>操作を中継越しの接続で流すか</summary>
    /// <remarks>Oracle の C1 は COMMIT を中継で見分けられない（ODP.NET の COMMIT は文の綴りでない）ので、中継を通さずインターセプターで起こす。</remarks>
    public bool UsesRelay =>
        Shape
            is DatabaseStatementShape.LockReset
                or DatabaseStatementShape.ResetDuringTrigger
                or DatabaseStatementShape.AmbientTransaction
                or DatabaseStatementShape.SaveHookContext
        || (Shape == DatabaseStatementShape.ResetOnCommit && !FailsCommitByInterceptor);

    /// <summary>COMMIT の失敗をテストのインターセプターで起こすか（Oracle の C1）</summary>
    public bool FailsCommitByInterceptor =>
        Shape == DatabaseStatementShape.ResetOnCommit && Driver == DatabaseDriver.OracleEfCore;

    /// <summary>呼び出し側へ届く失敗がフックの投げた例外そのものか（H2）</summary>
    public bool ExpectsHookFailure => Operation == DatabaseStatementOperation.HookThrow;

    /// <summary>操作が成功するか（U1）</summary>
    public bool ExpectsSuccess => Shape == DatabaseStatementShape.UserOpenedConnection;

    /// <summary>失敗が <c>WriteOutcomeUnknownException</c> で包まれるか（自動コミットの文か COMMIT を送った後の、届かない失敗）</summary>
    public bool ExpectsWrap =>
        Shape switch
        {
            DatabaseStatementShape.LockTimeout or DatabaseStatementShape.LockReset => Operation
                == DatabaseStatementOperation.Insert,
            DatabaseStatementShape.ResetDuringTrigger or DatabaseStatementShape.ResetOnCommit =>
                true,
            _ => false,
        };

    /// <summary>届かない判定の答え（包む行は包みの内側の失敗の答え・包まない行は投げた失敗の答え）</summary>
    /// <remarks>一意制約の違反とセッションを殺した失敗はサーバーが答えた失敗（内側に網の例外が無い）。</remarks>
    public bool ExpectsUnreachable =>
        Shape is not (DatabaseStatementShape.UniqueViolation or DatabaseStatementShape.SessionKill);

    /// <summary>持ち主を巻き戻した後（トリガーの行は待ちが終わった後）に残るそのキーの行の数（null は方言で決まらないので出力へ書くだけ）</summary>
    /// <remarks>
    /// ロック待ちの間に切れた自動コミットの文（X6a）は、PostgreSQL と Oracle は切断に気づかずロックが空くと文を終えて確定する（1）。
    /// SQL Server は、ロックが空く前に切断に気づけば文を止め（0）、気づく前にロックが空けば文を終えて確定する（1）。どちらになるかは
    /// 持ち主を巻き戻す時刻との競争で決まる（単独で流すと 0、並べて流すと 1 になった）ので、数を決めない。結果が分からないことが、
    /// この形を包む理由そのもの。確定の後の切断（P1）と COMMIT の応答の前の切断（C1）は、方言ごとに測る。
    /// </remarks>
    public int? ExpectedRows =>
        Shape switch
        {
            DatabaseStatementShape.UniqueViolation => 1,
            DatabaseStatementShape.LockReset when Operation == DatabaseStatementOperation.Insert =>
                Driver is DatabaseDriver.NpgsqlEfCore or DatabaseDriver.OracleEfCore ? 1 : null,
            DatabaseStatementShape.ResetDuringTrigger or DatabaseStatementShape.ResetOnCommit =>
                null,
            DatabaseStatementShape.UserOpenedConnection => 1,
            _ => 0,
        };
}

/// <summary>
/// DB に届いた後の失敗に対する、直結の書き込みの結果不明の包み（<c>WriteOutcomeUnknownException</c>）と届かない判定
/// （<c>RemoteConnectivity.IsUnreachable</c>）の行の表（ドライバ × 起こし方 × 操作・Docker）
/// </summary>
/// <remarks>
/// <para>
/// 包むのは、その呼び出しが自分で開いた接続の上で、自動コミットの文か自分のトランザクションの COMMIT を送った後の、届かない失敗
/// （X5a・X6a・P1・C1）。明示のトランザクションの中の文の失敗（X5b・X6b）、サーバーが答えた失敗（X1・X7）、外のトランザクションに
/// 参加した呼び出し（T1）、Save フックの文脈の書き込み（H1）は包まない。U1 は、利用者が開いた接続を書き込みの後も開いたまま残すこと
/// （EF Core は自分で開いていない接続を閉じない）を見る。
/// </para>
/// <para>
/// ロック待ちの行は、持ち主のトランザクションを巻き戻した 3 秒後にそのキーの行を数える（失敗したはずの書き込みが後で確定したか）。
/// 包む行の行の数は方言で決まる（4-5 の表）。決まらない行（P1・C1）は出力へ書くだけにする。
/// </para>
/// </remarks>
public static class DatabaseStatementRows
{
    /// <summary>新機能の行の札</summary>
    private static readonly RowTag NewFeatureTag = RowTag.Reason(
        RowTagKind.NewFeature,
        "直結の書き込みが送った後に答えを失った失敗を WriteOutcomeUnknownException で包む区切り remote-unreachable-outcome の、DB に届いた後の失敗（ドライバ × 起こし方 × 操作）ごとの包みと判定と行の数の行"
    );

    /// <summary>行を持つドライバ（生成の Repository を使う直結の 5 つ）</summary>
    private static readonly DatabaseDriver[] Drivers =
    [
        DatabaseDriver.SqlClientAdo,
        DatabaseDriver.SqlClientEfCore,
        DatabaseDriver.NpgsqlEfCore,
        DatabaseDriver.MySqlDataEfCore,
        DatabaseDriver.OracleEfCore,
    ];

    /// <summary>作らない組と理由</summary>
    public static IReadOnlyDictionary<
        (DatabaseDriver Driver, DatabaseStatementShape Shape),
        string
    > NotCreated { get; } =
        new Dictionary<(DatabaseDriver, DatabaseStatementShape), string>
        {
            [(DatabaseDriver.MySqlDataEfCore, DatabaseStatementShape.LockTimeout)] =
                "MySql.Data はロック待ちの文で 1 秒の CommandTimeout を守らず、呼び出しが戻らない（測定：15 秒の上限で見捨てた。持ち主を巻き戻した後も戻らず、文はクライアントが諦めた後に確定した）。"
                + "判定の答え以前に終わらないので、docs の残余に「CancellationToken で上限を掛ける」と書く",
            [(DatabaseDriver.OracleEfCore, DatabaseStatementShape.LockTimeout)] =
                "ODP.NET はロック待ちの文で CommandTimeout を守らず、時間切れがロックの空くまで届かない（測定）。届いた ORA-01013 は "
                + "OperationCanceledException（内側なし）で判定は偽、文は取り消しより先に確定する。docs の残余に書く",
            [(DatabaseDriver.MySqlDataEfCore, DatabaseStatementShape.LockReset)] =
                "MySql.Data の呼び出しは、中継越しの接続でのロック待ちの間のどこかで上限なしに止まった（2 回の測定とも、X6 の最初のログの行より前で止まった）。"
                + "判定の答え以前に終わらないので、docs の残余に書く",
            [(DatabaseDriver.MySqlDataEfCore, DatabaseStatementShape.SessionKill)] =
                "MySql.Data のロック待ちの行は測定で止まった（X6 と同じ回で X7 まで届かなかった）。判定の答え以前に終わらないので、docs の残余に書く",
        };

    /// <summary>行の表</summary>
    public static ScenarioTable<DatabaseStatementCase> Table { get; } =
        new("DatabaseStatement", Rows());

    /// <summary>ドライバの行の Id</summary>
    /// <param name="driver">ドライバ</param>
    public static TheoryData<string> IdsFor(DatabaseDriver driver) =>
        new(Table.Where(row => row.Input.Driver == driver).Select(row => row.Id));

    /// <summary>ドライバの行のうち、中継を通す（か通さない）行の Id</summary>
    /// <param name="driver">ドライバ</param>
    /// <param name="usesRelay">中継を通す行か</param>
    public static TheoryData<string> IdsFor(DatabaseDriver driver, bool usesRelay) =>
        new(
            Table
                .Where(row => row.Input.Driver == driver && row.Input.UsesRelay == usesRelay)
                .Select(row => row.Id)
        );

    private static IEnumerable<ScenarioRow<DatabaseStatementCase>> Rows()
    {
        foreach (var driver in Drivers)
        {
            foreach (var shape in Enum.GetValues<DatabaseStatementShape>())
            {
                if (NotCreated.ContainsKey((driver, shape)))
                {
                    continue;
                }

                foreach (var operation in OperationsOf(driver, shape))
                {
                    var input = new DatabaseStatementCase(driver, shape, operation);

                    yield return new ScenarioRow<DatabaseStatementCase>(
                        $"{Kebab(driver.ToString())}-{Kebab(shape.ToString())}-{Kebab(operation.ToString())}",
                        null,
                        Describe(input),
                        input
                    )
                    {
                        Tag = NewFeatureTag,
                    };
                }
            }
        }
    }

    /// <summary>起こし方ごとの操作（ドライバに無い起こし方は空）</summary>
    /// <remarks>
    /// 外のトランザクション（T1）は SqlClient だけ（接続文字列の <c>Enlist</c> と <c>Transaction.Current</c> で判定する所）。
    /// Save フックの文脈（H1）は QuickER 版の SQL Server だけ。利用者が開いた接続（U1）は EF Core 版の SQL Server だけ。
    /// </remarks>
    private static IEnumerable<DatabaseStatementOperation> OperationsOf(
        DatabaseDriver driver,
        DatabaseStatementShape shape
    ) =>
        shape switch
        {
            DatabaseStatementShape.UniqueViolation or DatabaseStatementShape.ResetDuringTrigger =>
            [
                DatabaseStatementOperation.Insert,
            ],
            DatabaseStatementShape.LockTimeout
            or DatabaseStatementShape.LockReset
            or DatabaseStatementShape.SessionKill =>
            [
                DatabaseStatementOperation.Insert,
                DatabaseStatementOperation.Save,
            ],
            DatabaseStatementShape.ResetOnCommit => [DatabaseStatementOperation.Save],
            DatabaseStatementShape.AmbientTransaction
                when driver is DatabaseDriver.SqlClientAdo or DatabaseDriver.SqlClientEfCore =>
            [
                DatabaseStatementOperation.Insert,
            ],
            DatabaseStatementShape.SaveHookContext when driver == DatabaseDriver.SqlClientAdo =>
            [
                DatabaseStatementOperation.HookExecuteSql,
                DatabaseStatementOperation.HookWriteBinary,
                DatabaseStatementOperation.HookThrow,
            ],
            DatabaseStatementShape.UserOpenedConnection
                when driver == DatabaseDriver.SqlClientEfCore =>
            [
                DatabaseStatementOperation.Insert,
            ],
            _ => [],
        };

    private static string Describe(DatabaseStatementCase input) =>
        input.ExpectsSuccess
            ? $"{input.Label}：{input.Driver} で利用者が開いた接続を渡した {input.Operation} は成功し、接続は開いたまま残る"
        : input.ExpectsWrap
            ? $"{input.Label}：{input.Driver} で {input.Shape} の失敗を起こした {input.Operation} は、結果不明で包まれ内側が届かないと判定される"
        : $"{input.Label}：{input.Driver} で {input.Shape} の失敗を起こした {input.Operation} は包まれず、"
            + (input.ExpectsUnreachable ? "届かないと判定される" : "届いた答えと判定される");

    private static string Kebab(string pascal) =>
        string.Concat(
            pascal.Select(
                (c, i) =>
                    char.IsUpper(c) && i > 0
                        ? "-" + char.ToLowerInvariant(c)
                        : char.ToLowerInvariant(c).ToString()
            )
        );
}
