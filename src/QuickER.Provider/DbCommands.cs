using System.Data;
using System.Data.Common;

namespace QuickER.Provider;

/// <summary>
/// DB コマンドの生成を方言横断で 1 箇所に集約する共通ヘルパー
/// </summary>
/// <remarks>
/// <para>
/// スキーマ取込・スキーマ同期のコマンド生成箇所は、各方言のインポータ／同期実行器に 3〜7 箇所ずつ散在する。
/// 生成箇所ごとに <c>CommandTimeout</c> を書く形にすると、クエリを 1 本足したときに設定が静かに漏れ、
/// その箇所だけ ADO 既定の 30 秒で動いてしまう。そのため
/// 「コマンドを作る」と「タイムアウトを設定する」を分離できない形にして、設定漏れを構造的に防ぐ。
/// </para>
/// <para>
/// 戻り値は <see cref="DbCommand"/>（方言非依存）。取込・同期のクエリが使うパラメータは読むスキーマの名前だけ
/// （<see cref="CreateForSchema"/>）で、方言固有のコマンド型へキャストする必要はない。
/// </para>
/// </remarks>
public static class DbCommands
{
    /// <summary>コマンド実行タイムアウトの既定値（秒）</summary>
    /// <remarks>
    /// ADO.NET の既定は 30 秒だが、スキーマ取込・同期は 1 文が長時間かかりうる（大量テーブルのカタログ照会・
    /// テーブル再構築を伴う同期）ため、既定を 60 秒に置く（従来ハードコードされていた値と同じ）。
    /// </remarks>
    public const int DefaultTimeoutSeconds = 60;

    /// <summary>接続からコマンドを生成し、同時に実行タイムアウトを設定する</summary>
    /// <param name="connection">コマンドを生成する接続</param>
    /// <param name="commandText">実行する SQL</param>
    /// <param name="commandTimeoutSeconds">
    /// 実行タイムアウト（秒）。<c>0</c> は ADO.NET の規約どおり「無制限」を意味する。負値は不正
    /// （<see cref="ArgumentOutOfRangeException"/>）
    /// </param>
    public static DbCommand Create(
        DbConnection connection,
        string commandText,
        int commandTimeoutSeconds
    ) => Create(connection, commandText, commandTimeoutSeconds, transaction: null);

    /// <summary>読むスキーマの名前を、パラメータ <c>@schema</c> で渡すコマンドを生成する</summary>
    /// <param name="connection">コマンドを生成する接続</param>
    /// <param name="commandText">実行する SQL（<c>@schema</c> を参照する）</param>
    /// <param name="schema">スキーマの名前（<c>null</c> なら NULL を渡す）</param>
    /// <param name="commandTimeoutSeconds">実行タイムアウト（秒）</param>
    /// <remarks>名前は図のファイルに由来しうるので、SQL の文字列へ連結しない。</remarks>
    public static DbCommand CreateForSchema(
        DbConnection connection,
        string commandText,
        string? schema,
        int commandTimeoutSeconds
    )
    {
        var command = Create(connection, commandText, commandTimeoutSeconds);
        var parameter = command.CreateParameter();
        parameter.ParameterName = "schema";
        parameter.DbType = DbType.String;
        parameter.Value = (object?)schema ?? DBNull.Value;
        command.Parameters.Add(parameter);

        return command;
    }

    /// <summary>トランザクションへ参加させるコマンドを生成し、同時に実行タイムアウトを設定する</summary>
    /// <param name="connection">コマンドを生成する接続</param>
    /// <param name="commandText">実行する SQL</param>
    /// <param name="commandTimeoutSeconds">
    /// 実行タイムアウト（秒）。<c>0</c> は ADO.NET の規約どおり「無制限」を意味する。負値は不正
    /// （<see cref="ArgumentOutOfRangeException"/>）
    /// </param>
    /// <param name="transaction">参加させるトランザクション（<c>null</c> なら参加しない）</param>
    public static DbCommand Create(
        DbConnection connection,
        string commandText,
        int commandTimeoutSeconds,
        DbTransaction? transaction
    )
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentOutOfRangeException.ThrowIfNegative(commandTimeoutSeconds);

        var command = connection.CreateCommand();
        command.CommandText = commandText;
        command.CommandTimeout = commandTimeoutSeconds;

        if (transaction is not null)
        {
            command.Transaction = transaction;
        }

        return command;
    }
}
