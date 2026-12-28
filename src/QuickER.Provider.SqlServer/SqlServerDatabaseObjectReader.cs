using System.Data;
using System.Data.Common;
using QuickER.Provider;

namespace QuickER.Provider.SqlServer;

/// <summary>SQL Server の、データベースにだけある物（インデックス・トリガー・CHECK 制約・値の見えない既定値）の読み取り</summary>
/// <remarks>
/// <para>
/// 1 本の問い合わせで全部の表の分を読み、取り込んだ表の分だけを残す。表の除外の条件は写さない。権限の足りない物は、エラーにならずに
/// 行が返らない（インデックス・トリガー・CHECK 制約は、親の表が見えれば見える）。
/// </para>
/// <para>CHECK 制約とフィルターの式は <c>SELECT</c> しない。</para>
/// </remarks>
internal static class SqlServerDatabaseObjectReader
{
    /// <summary>主キー・一意制約が作るもの以外のインデックスと、そのキーの列を取得するクエリ</summary>
    /// <remarks>
    /// INCLUDE の列は返さない。キーの列を持たないインデックス（列ストア・XML・空間）は、対象の列を全部返す。
    /// ただし、パーティション表で DB が足したパーティションの列（<c>partition_ordinal > 0</c> で <c>is_included_column = 0</c>）は除く。
    /// <c>type = 0</c> はインデックスの無い表（ヒープ）、<c>is_hypothetical = 1</c> は索引のチューニングの道具が残す、実体の無いもの。
    /// </remarks>
    private const string IndexesSql =
        @"
SELECT s.name, t.name, i.name, c.name, i.is_unique, i.has_filter, i.is_disabled
FROM sys.indexes i
JOIN sys.tables t ON t.object_id = i.object_id
JOIN sys.schemas s ON s.schema_id = t.schema_id
JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE (@schema IS NULL OR s.name = @schema)
  AND i.type <> 0 AND i.is_hypothetical = 0
  AND i.is_primary_key = 0 AND i.is_unique_constraint = 0
  AND (ic.key_ordinal > 0 OR (ic.partition_ordinal = 0 OR ic.is_included_column = 1) AND NOT EXISTS (
      SELECT 1
      FROM sys.index_columns k
      WHERE k.object_id = ic.object_id AND k.index_id = ic.index_id AND k.key_ordinal > 0
  ))
ORDER BY s.name, t.name, i.name, ic.key_ordinal, ic.index_column_id;";

    /// <summary>表のトリガーを取得するクエリ</summary>
    /// <remarks>
    /// データベースのトリガー（<c>parent_id = 0</c>）とビューのトリガーは、<c>sys.tables</c> との結合で落ちる。
    /// </remarks>
    private const string TriggersSql =
        @"
SELECT s.name, t.name, tr.name, tr.is_disabled
FROM sys.triggers tr
JOIN sys.tables t ON t.object_id = tr.parent_id
JOIN sys.schemas s ON s.schema_id = t.schema_id
WHERE (@schema IS NULL OR s.name = @schema) AND tr.is_ms_shipped = 0
ORDER BY s.name, t.name, tr.name;";

    /// <summary>CHECK 制約を取得するクエリ（列は、列に書いた制約だけ分かる。表の制約は NULL）</summary>
    private const string CheckConstraintsSql =
        @"
SELECT s.name, t.name, cc.name, c.name, cc.is_disabled
FROM sys.check_constraints cc
JOIN sys.tables t ON t.object_id = cc.parent_object_id
JOIN sys.schemas s ON s.schema_id = t.schema_id
LEFT JOIN sys.columns c ON c.object_id = cc.parent_object_id AND c.column_id = cc.parent_column_id
WHERE (@schema IS NULL OR s.name = @schema)
ORDER BY s.name, t.name, cc.name;";

    /// <summary>既定値はあるが、権限が足りないために値（定義）が見えない列を取得するクエリ</summary>
    /// <remarks>
    /// 値の見える既定値は、取込が読んだ事実（<see cref="DatabaseObjectCollector.AddDefaults"/>）から足す。取込は見えない値を既定値の無い列と
    /// 同じに扱うので、表を読めるだけの利用者には、これを読まないと既定値が 1 つも無いように見える。値が見えないので、
    /// <c>DEFAULT NULL</c> の列も含む。
    /// </remarks>
    private const string HiddenDefaultsSql =
        @"
SELECT s.name, t.name, c.name
FROM sys.default_constraints dc
JOIN sys.tables t ON t.object_id = dc.parent_object_id
JOIN sys.schemas s ON s.schema_id = t.schema_id
JOIN sys.columns c ON c.object_id = dc.parent_object_id AND c.column_id = dc.parent_column_id
WHERE (@schema IS NULL OR s.name = @schema) AND dc.definition IS NULL
ORDER BY s.name, t.name, c.column_id;";

    /// <summary>インデックス・トリガー・CHECK 制約と、値の見えない既定値を読む</summary>
    /// <param name="conn">取込の接続</param>
    /// <param name="objects">積み先</param>
    /// <param name="tableKey">スキーマ・テーブル名から表のキーを組み立てる関数</param>
    /// <param name="schema">読むスキーマ（<c>null</c> なら全部）</param>
    /// <param name="commandTimeoutSeconds">カタログ照会 1 本ごとの実行タイムアウト（秒）</param>
    /// <param name="ct">キャンセルトークン</param>
    public static async Task ReadAsync(
        DbConnection conn,
        DatabaseObjectCollector objects,
        Func<string, string, string> tableKey,
        string? schema,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        await using (var cmd = CreateCommand(conn, IndexesSql, schema, commandTimeoutSeconds))
        await using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                if (objects.Find(tableKey(reader.GetString(0), reader.GetString(1))) is { } table)
                {
                    objects.AddIndexColumn(
                        table,
                        reader.GetString(2),
                        reader.GetString(3),
                        isUnique: reader.GetBoolean(4),
                        isPartial: reader.GetBoolean(5),
                        isDisabled: reader.GetBoolean(6)
                    );
                }
            }
        }

        await using (var cmd = CreateCommand(conn, TriggersSql, schema, commandTimeoutSeconds))
        await using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                if (objects.Find(tableKey(reader.GetString(0), reader.GetString(1))) is { } table)
                {
                    objects.AddTrigger(table, reader.GetString(2), reader.GetBoolean(3));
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
                if (objects.Find(tableKey(reader.GetString(0), reader.GetString(1))) is { } table)
                {
                    objects.AddCheckColumn(
                        table,
                        reader.GetString(2),
                        reader.IsDBNull(3) ? null : reader.GetString(3),
                        reader.GetBoolean(4)
                    );
                }
            }
        }

        await using (
            var cmd = CreateCommand(conn, HiddenDefaultsSql, schema, commandTimeoutSeconds)
        )
        await using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                if (objects.Find(tableKey(reader.GetString(0), reader.GetString(1))) is { } table)
                {
                    objects.AddHiddenDefault(table, reader.GetString(2));
                }
            }
        }
    }

    /// <summary>読むスキーマを引数に付けたコマンドを作る</summary>
    private static DbCommand CreateCommand(
        DbConnection conn,
        string sql,
        string? schema,
        int commandTimeoutSeconds
    )
    {
        var cmd = DbCommands.Create(conn, sql, commandTimeoutSeconds);
        var parameter = cmd.CreateParameter();
        parameter.ParameterName = "@schema";
        parameter.DbType = DbType.String;
        parameter.Value = (object?)schema ?? DBNull.Value;
        cmd.Parameters.Add(parameter);

        return cmd;
    }
}
