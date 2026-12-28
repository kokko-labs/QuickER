using System.Data.Common;
using QuickER.Provider;

namespace QuickER.Provider.PostgreSql;

/// <summary>PostgreSQL の、データベースにだけある物（インデックス・トリガー・CHECK 制約）の読み取り</summary>
/// <remarks>
/// <para>
/// 1 本の問い合わせで全部の表の分を読み、取り込んだ表の分だけを残す。<c>information_schema.triggers</c> は所有者か SELECT 以外の権限の
/// ある表の分しか返さないので、<c>pg_catalog</c> を読む。
/// </para>
/// <para>CHECK 制約・部分インデックス・式のインデックスの式は <c>SELECT</c> しない。</para>
/// </remarks>
internal static class PostgreSqlDatabaseObjectReader
{
    /// <summary>主キー・一意制約が使うもの以外のインデックスと、そのキーの列を取得するクエリ</summary>
    /// <remarks>
    /// <para>
    /// 制約が使うインデックスは <c>conindid</c> で見分け、必ず <c>contype</c> を主キーと一意制約に絞る。外部キーの行の <c>conindid</c> は
    /// 参照先の表のインデックスを指すので、絞らないと外部キーに参照される一意のインデックスが消える。
    /// </para>
    /// <para>
    /// <c>indkey</c> は 0 から始まり、先頭の <c>indnkeyatts</c> 個がキー（残りは INCLUDE の列）。0 の要素は式で、列の名前は NULL になる。
    /// </para>
    /// </remarks>
    private const string IndexesSql =
        @"
SELECT c.relname, ic.relname, a.attname, i.indisunique, i.indpred IS NOT NULL, NOT i.indisvalid
FROM pg_catalog.pg_index i
JOIN pg_catalog.pg_class c ON c.oid = i.indrelid
JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
JOIN pg_catalog.pg_class ic ON ic.oid = i.indexrelid
CROSS JOIN LATERAL generate_series(0, i.indnkeyatts - 1) AS k(pos)
LEFT JOIN pg_catalog.pg_attribute a ON a.attrelid = i.indrelid AND a.attnum = i.indkey[k.pos]
WHERE n.nspname = @schema
  AND NOT EXISTS (
      SELECT 1
      FROM pg_catalog.pg_constraint con
      WHERE con.conindid = i.indexrelid AND con.contype IN ('p', 'u')
  )
ORDER BY c.relname COLLATE ""C"", ic.relname COLLATE ""C"", k.pos;";

    /// <summary>表のトリガーを取得するクエリ（外部キーなどの制約のために PostgreSQL が作ったものを除く）</summary>
    private const string TriggersSql =
        @"
SELECT c.relname, t.tgname, t.tgenabled = 'D'
FROM pg_catalog.pg_trigger t
JOIN pg_catalog.pg_class c ON c.oid = t.tgrelid
JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
WHERE n.nspname = @schema AND NOT t.tgisinternal
ORDER BY c.relname COLLATE ""C"", t.tgname COLLATE ""C"";";

    /// <summary>CHECK 制約と、式が使う列を取得するクエリ（列を使わない制約の列は NULL）</summary>
    private const string CheckConstraintsSql =
        @"
SELECT c.relname, con.conname, a.attname
FROM pg_catalog.pg_constraint con
JOIN pg_catalog.pg_class c ON c.oid = con.conrelid
JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
LEFT JOIN pg_catalog.pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = ANY (con.conkey)
WHERE n.nspname = @schema AND con.contype = 'c'
ORDER BY c.relname COLLATE ""C"", con.conname COLLATE ""C"", a.attnum;";

    /// <summary>インデックス・トリガー・CHECK 制約を読む</summary>
    /// <param name="conn">取込の接続</param>
    /// <param name="objects">積み先</param>
    /// <param name="schema">読むスキーマ</param>
    /// <param name="commandTimeoutSeconds">カタログ照会 1 本ごとの実行タイムアウト（秒）</param>
    /// <param name="ct">キャンセルトークン</param>
    public static async Task ReadAsync(
        DbConnection conn,
        DatabaseObjectCollector objects,
        string schema,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        await using (var cmd = CreateCommand(conn, IndexesSql, schema, commandTimeoutSeconds))
        await using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                if (objects.Find(reader.GetString(0)) is { } table)
                {
                    objects.AddIndexColumn(
                        table,
                        reader.GetString(1),
                        reader.IsDBNull(2) ? null : reader.GetString(2),
                        isUnique: reader.GetBoolean(3),
                        isPartial: reader.GetBoolean(4),
                        isDisabled: reader.GetBoolean(5)
                    );
                }
            }
        }

        await using (var cmd = CreateCommand(conn, TriggersSql, schema, commandTimeoutSeconds))
        await using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                if (objects.Find(reader.GetString(0)) is { } table)
                {
                    objects.AddTrigger(table, reader.GetString(1), reader.GetBoolean(2));
                }
            }
        }

        await using (
            var cmd = CreateCommand(conn, CheckConstraintsSql, schema, commandTimeoutSeconds)
        )
        await using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                if (objects.Find(reader.GetString(0)) is { } table)
                {
                    objects.AddCheckColumn(
                        table,
                        reader.GetString(1),
                        reader.IsDBNull(2) ? null : reader.GetString(2)
                    );
                }
            }
        }
    }

    /// <summary>読むスキーマを引数に付けたコマンドを作る</summary>
    private static DbCommand CreateCommand(
        DbConnection conn,
        string sql,
        string schema,
        int commandTimeoutSeconds
    )
    {
        var cmd = DbCommands.Create(conn, sql, commandTimeoutSeconds);
        var parameter = cmd.CreateParameter();
        parameter.ParameterName = "schema";
        parameter.Value = schema;
        cmd.Parameters.Add(parameter);

        return cmd;
    }
}
