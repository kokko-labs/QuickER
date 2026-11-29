using System.Data;
using Microsoft.Data.Sqlite;

namespace QuickER.Provider.Sqlite;

/// <summary>QuickER 自身が SQLite のファイルを開く接続を作る唯一の場所（接続をプールしない・ほかの DB を添付させない）</summary>
/// <remarks>
/// <para>
/// Microsoft.Data.Sqlite は既定で接続をプールし、閉じた接続もプールに残ってファイルを開いたままにする。
/// SQLite は Windows でファイルを削除の共有なしで開くので、新規作成・取込・同期の直後に利用者がそのファイルを
/// 削除・移動・名前の変更をすると共有違反で断られる。そのため、受けた接続文字列に <c>Pooling=False</c> を立て、
/// 閉じた接続がそのままファイルを閉じるようにする（接続文字列に <c>Pooling=True</c> があっても上書きする）。
/// </para>
/// <para>
/// 新規作成・取込・同期はどれも操作 1 回で接続を 1 本しか開かないので、プールを切っても性能は変わらない。
/// 閉じた接続はプールへ戻らないので、接続に設定した PRAGMA（外部キー検査など）も接続と一緒に消え、後から開いた接続へ残らない。
/// 生成コードのランタイム（QuickER.Runtime.Sqlite）は利用者のアプリの接続なので、ここを通さない。
/// 計画の段のビュー・トリガー・索引の判定（<see cref="SqliteLiveDependentCheck"/>）が開くメモリの DB の接続も、ここで作る（作り手を 1 つに保つ）。
/// </para>
/// <para>
/// 作った接続は、開くたびに（<see cref="SqliteConnection.StateChange"/> で開いた状態へ移った直後に）添付できる DB の数の上限
/// （<c>SQLITE_LIMIT_ATTACHED</c>）を 0 にする。QuickER は <c>ATTACH</c> を使わない。利用者の DB の定義（<c>sqlite_master</c> の原文）に
/// 足した文が判定（<see cref="SqliteSchemaText"/>）をすり抜けても、利用者の DB の外のファイルを作り・書き換える文
/// （<c>ATTACH</c> と、内部で添付する <c>VACUUM INTO</c>）を接続ごと断つ多重の守り。素の <c>VACUUM</c> も内部で添付するので断られる（QuickER は使わない）。
/// 上限は接続のハンドルに掛かり、閉じると消えるので、開き直した接続にも掛け直す。
/// </para>
/// </remarks>
internal static class SqliteFileConnections
{
    /// <summary>接続文字列にプールなしを立て、開くたびに添付を断つ、まだ開いていない接続を作る</summary>
    /// <param name="connectionString">SQLite の接続文字列（<c>Pooling</c> の指定は上書きする）</param>
    public static SqliteConnection Create(string connectionString)
    {
        var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString
        );
        connection.StateChange += RefuseAttachOnOpen;
        return connection;
    }

    /// <summary>開いた状態へ移った接続の、添付できる DB の数の上限を 0 にする</summary>
    private static void RefuseAttachOnOpen(object sender, StateChangeEventArgs e)
    {
        if (
            e.CurrentState == ConnectionState.Open
            && sender is SqliteConnection { Handle: { } handle }
        )
        {
            SQLitePCL.raw.sqlite3_limit(handle, SQLitePCL.raw.SQLITE_LIMIT_ATTACHED, 0);
        }
    }
}
