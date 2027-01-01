using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using QuickER.Provider;
using QuickER.Provider.Sqlite;
using SQLitePCL;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>SQLite の同期の実行器が、外部キーの検査の失敗をどう知らせるかを検証するテストクラス</summary>
/// <remarks>
/// <para>
/// 検査が DB の定義の問題で断られた子の表は、表の名前と SQLite の文を並べた文で巻き戻す。取り消し・割り込み・ロック待ちの時間切れなど、
/// ほかの失敗をこの文で包むと、利用者は問題の無いキーを確かめることになる。
/// </para>
/// <para>
/// 期待の行（<c>SyncPlanExpectationRows</c>）でなく単発のテストにする理由：期待の行は、検査の途中の失敗を起こす口も、文の言語を選ぶ口も
/// 持たない。検査の途中の失敗は、文の準備のときに SQLite が呼ぶ関数（authorizer）で、検査の文に入ったときに起こす。実行器は接続を中で開くので、
/// 検査の関数を反射で呼ぶ（このアセンブリは QuickER.Provider.Sqlite の内部を見ない）。
/// </para>
/// </remarks>
[Trait("Category", "Integration")]
public sealed class SqliteForeignKeyCheckFailureIntegrationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string TablesSql =
        "CREATE TABLE \"p\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"code\" TEXT NULL);"
        + "CREATE TABLE \"c\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"p_id\" INTEGER NULL REFERENCES \"p\" (\"id\"));"
        + "INSERT INTO \"p\" VALUES (1, 'a');"
        + "INSERT INTO \"c\" VALUES (1, 1);";

    /// <summary>検査の途中で起こす失敗</summary>
    public enum CheckFailure
    {
        /// <summary>取り消し（トークン）</summary>
        Canceled,

        /// <summary>SQLite の割り込み（SQLITE_INTERRUPT）</summary>
        Interrupted,

        /// <summary>SQLite が文を認めない（SQLITE_AUTH）</summary>
        Denied,

        /// <summary>ほかの接続のロックを待つ時間切れ（SQLITE_BUSY）</summary>
        LockTimeout,

        /// <summary>対照：検査の断り（親の列が一意でない）。子の表の名前を返す</summary>
        Mismatch,
    }

    /// <summary>検査の断りでない失敗は、同期の前後どちらの検査でも、もとの例外のまま届く</summary>
    [Theory(DisplayName = "[Integration] SQLite 同期: 外部キーの検査の断りでない失敗は包まない")]
    [InlineData(CheckFailure.Canceled, false)]
    [InlineData(CheckFailure.Canceled, true)]
    [InlineData(CheckFailure.Interrupted, false)]
    [InlineData(CheckFailure.Interrupted, true)]
    [InlineData(CheckFailure.Denied, false)]
    [InlineData(CheckFailure.Denied, true)]
    [InlineData(CheckFailure.LockTimeout, false)]
    [InlineData(CheckFailure.LockTimeout, true)]
    [InlineData(CheckFailure.Mismatch, false)]
    [InlineData(CheckFailure.Mismatch, true)]
    public async Task CheckFailures_OtherThanRefusals_KeepTheirException(
        CheckFailure failure,
        bool afterSync
    )
    {
        using var db = SqliteTempDatabase.Create();
        await db.ApplyDdlAsync(
            TablesSql
                + (
                    failure == CheckFailure.Mismatch
                        ? "CREATE TABLE \"m\" (\"code\" TEXT NULL REFERENCES \"p\" (\"code\"));"
                        : string.Empty
                ),
            Ct
        );

        await using var holder = new SqliteConnection(db.ReadWriteConnectionString);
        await using var conn = new SqliteConnection(db.ReadWriteConnectionString);
        await conn.OpenAsync(Ct);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var checking = false;
        var interrupt = failure == CheckFailure.Interrupted;

        if (failure == CheckFailure.LockTimeout)
        {
            await holder.OpenAsync(Ct);
            Run(holder, "BEGIN EXCLUSIVE;");
        }

        // 検査の文の準備に入ったときに失敗を起こす
        raw.sqlite3_set_authorizer(
            conn.Handle,
            (strdelegate_authorizer)(
                (_, action, name, _, _, _) =>
                {
                    if (action != raw.SQLITE_PRAGMA || name != "foreign_key_check")
                    {
                        return raw.SQLITE_OK;
                    }

                    checking = true;

                    if (failure == CheckFailure.Canceled)
                    {
                        cancellation.Cancel();
                    }

                    return failure == CheckFailure.Denied ? raw.SQLITE_DENY : raw.SQLITE_OK;
                }
            ),
            null
        );
        raw.sqlite3_progress_handler(
            conn.Handle,
            1,
            _ =>
            {
                // 1 回だけ割り込む（後片付けの ROLLBACK は止めない）
                if (!checking || !interrupt)
                {
                    return 0;
                }

                interrupt = false;
                return 1;
            },
            null
        );

        await using var tran = conn.BeginTransaction(deferred: true);
        var check = () => CheckAsync(conn, tran, afterSync, cancellation.Token);

        switch (failure)
        {
            case CheckFailure.Canceled:
                await check.Should().ThrowAsync<OperationCanceledException>();
                break;
            case CheckFailure.Mismatch:
                var uncheckable = await check();
                uncheckable.Keys.Should().Equal("m");
                uncheckable["m"].Should().Contain("foreign key mismatch - \"m\" referencing \"p\"");
                break;
            default:
                (await check.Should().ThrowAsync<SqliteException>())
                    .Which.SqliteErrorCode.Should()
                    .Be(
                        failure switch
                        {
                            CheckFailure.Interrupted => raw.SQLITE_INTERRUPT,
                            CheckFailure.Denied => raw.SQLITE_AUTH,
                            _ => raw.SQLITE_BUSY,
                        }
                    );
                break;
        }

        // ロックは検査の前の表の一覧で待つ（一覧を読めたトランザクションは共有ロックを持ち続け、検査では待たない）
        checking.Should().Be(failure != CheckFailure.LockTimeout);
    }

    /// <summary>検査が断られた子の表は、断りの種類に依らず 1 つの文に全部並ぶ（日英）</summary>
    [Theory(
        DisplayName = "[Integration] SQLite 同期: 検査できない子の表を全部、SQLite の文と並べて知らせる"
    )]
    [InlineData(
        "ja",
        "同期の後に外部キーを検査できないテーブルがあるため、ロールバックしました。次のテーブルの外部キーが参照するキーを確かめてください: "
    )]
    [InlineData(
        "en-US",
        "The sync left tables whose foreign keys cannot be checked, so it was rolled back. Check the keys that the foreign keys of these tables refer to: "
    )]
    public async Task UncheckableTables_AreAllNamedWithTheSqliteMessage(
        string language,
        string lead
    )
    {
        using var db = SqliteTempDatabase.Create();

        await using (var conn = new SqliteConnection(db.ReadWriteCreateConnectionString))
        {
            await conn.OpenAsync(Ct);
            conn.CreateCollation("app_collation", string.CompareOrdinal);
            Run(
                conn,
                TablesSql
                    + "CREATE TABLE \"k\" (\"code\" TEXT COLLATE app_collation NOT NULL PRIMARY KEY);"
                    + "INSERT INTO \"k\" VALUES ('a');"
            );
        }

        var previous = CultureInfo.CurrentUICulture;

        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(language);
            var result = await new SqliteProvider().SyncExecutor.ExecuteAsync(
                new DbConnectionSettings { FilePath = db.FilePath },
                "CREATE TABLE \"n_mismatch\" (\"code\" TEXT NULL REFERENCES \"p\" (\"code\"));"
                    + "CREATE TABLE \"n_collation\" (\"code\" TEXT NULL REFERENCES \"k\" (\"code\"));"
                    + "INSERT INTO \"n_collation\" VALUES ('a');",
                Ct
            );

            result.Committed.Should().BeFalse();
            result
                .Error.Should()
                .Be(
                    lead
                        + "n_collation (SQLite Error 1: 'no such collation sequence: app_collation'.), "
                        + "n_mismatch (SQLite Error 1: 'foreign key mismatch - \"n_mismatch\" referencing \"p\"'.)"
                );
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>前から使えるキーの無い外部キーは、スクリプトが列の綴りの大文字小文字だけを変えても、増えたと数えない</summary>
    /// <remarks>計画の作り直しは DB の今の綴りを保つので、綴りが変わるのは手で直したスクリプトだけ（期待の行では作れない）。</remarks>
    [Fact(
        DisplayName = "[Integration] SQLite 同期: 使えるキーの無い外部キーの列の綴りだけが変わっても通す"
    )]
    public async Task ForeignKeysWithoutKey_RespelledOnlyInCase_AreNotCountedAsNew()
    {
        const string child =
            "CREATE TABLE \"c\" (\"{0}\" INTEGER NULL, \"a\" INTEGER NULL, FOREIGN KEY (\"{0}\", \"a\") REFERENCES \"p\" (\"x\", \"y\"));";
        using var db = SqliteTempDatabase.Create();
        await db.ApplyDdlAsync(
            "CREATE TABLE \"p\" (\"x\" INTEGER NULL, \"y\" INTEGER NULL);"
                + string.Format(CultureInfo.InvariantCulture, child, "B"),
            Ct
        );

        var result = await new SqliteProvider().SyncExecutor.ExecuteAsync(
            new DbConnectionSettings { FilePath = db.FilePath },
            "DROP TABLE \"c\";" + string.Format(CultureInfo.InvariantCulture, child, "b"),
            Ct
        );

        result.Error.Should().BeNull();
        result.Committed.Should().BeTrue();
    }

    /// <summary>実行器の外部キーの検査（private の <c>CountForeignKeyViolationsAsync</c>）を反射で呼び、検査が断られた子の表を返す</summary>
    private static async Task<Dictionary<string, string>> CheckAsync(
        SqliteConnection conn,
        SqliteTransaction tran,
        bool afterSync,
        CancellationToken ct
    )
    {
        var method = typeof(SqliteSchemaSyncExecutor).GetMethod(
            "CountForeignKeyViolationsAsync",
            BindingFlags.NonPublic | BindingFlags.Static
        )!;
        var task = (Task)
            method.Invoke(
                null,
                [conn, tran, 1, afterSync ? new Dictionary<string, string>() : null, ct]
            )!;
        await task;
        var result = task.GetType().GetProperty("Result")!.GetValue(task)!;
        return (Dictionary<string, string>)result.GetType().GetField("Item2")!.GetValue(result)!;
    }

    private static void Run(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();

        while (reader.NextResult()) { }
    }
}
