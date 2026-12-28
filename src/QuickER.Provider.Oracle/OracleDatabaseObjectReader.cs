using System.Data.Common;
using System.Globalization;
using QuickER.Provider;

namespace QuickER.Provider.Oracle;

/// <summary>Oracle の、データベースにだけある物（インデックス・トリガー・CHECK 制約）の読み取り</summary>
/// <remarks>
/// 1 本の問い合わせで自スキーマの全部の表の分を読み、取り込んだ表の分だけを残す。<c>user_*</c> ビューだけを読むので、ほかの利用者が
/// 自スキーマの表に作ったインデックスとトリガーは返らない。
/// </remarks>
internal static class OracleDatabaseObjectReader
{
    /// <summary>主キー・一意制約が使うもの以外のインデックスと、その列を取得するクエリ</summary>
    /// <remarks>
    /// 制約が使うインデックスは <c>user_constraints.index_name</c> で見分ける（手で先に作ったものを制約が使う形も外れる）。
    /// 式の列は <c>user_ind_expressions</c> に行があるかだけを見て、式は <c>SELECT</c> しない。降順の列も Oracle は式として持つので、
    /// 列の名前が分からず、式の列と同じ扱いになる（<c>user_ind_columns</c> が返すのは隠し列の名前）。
    /// </remarks>
    private const string IndexesSql =
        @"SELECT i.table_name, i.index_name,
    CASE WHEN ie.index_name IS NULL THEN ic.column_name END AS column_name, i.uniqueness,
    CASE WHEN i.status = 'UNUSABLE' OR i.funcidx_status = 'DISABLED' THEN 1 ELSE 0 END AS is_disabled
FROM user_indexes i
JOIN user_ind_columns ic ON ic.index_name = i.index_name AND ic.table_name = i.table_name
LEFT JOIN user_ind_expressions ie ON ie.index_name = ic.index_name
    AND ie.table_name = ic.table_name AND ie.column_position = ic.column_position
WHERE i.table_owner = USER
  AND NOT EXISTS (
      SELECT 1
      FROM user_constraints c
      WHERE c.index_name = i.index_name AND c.constraint_type IN ('P', 'U')
  )
ORDER BY i.table_name, i.index_name, ic.column_position";

    /// <summary>表のトリガーを取得するクエリ</summary>
    /// <remarks><c>base_object_type</c> は後ろに空白の詰まった値が返る版があるので、空白を除いて比べる。</remarks>
    private const string TriggersSql =
        @"SELECT table_name, trigger_name, CASE WHEN status = 'DISABLED' THEN 1 ELSE 0 END AS is_disabled
FROM user_triggers
WHERE TRIM(base_object_type) = 'TABLE' AND table_owner = USER
ORDER BY table_name, trigger_name";

    /// <summary>CHECK 制約とその列を取得するクエリ（列の NOT NULL の分を除く）</summary>
    /// <remarks>
    /// Oracle は列の NOT NULL も同じ種類の制約として持ち、見分ける列が無い。条件が <c>"列" IS NOT NULL</c> とちょうど同じものを、
    /// DB の側で除く。条件の本文は <c>SELECT</c> しない。
    /// </remarks>
    private const string CheckConstraintsSql =
        @"SELECT c.table_name, c.constraint_name, cc.column_name,
    CASE WHEN c.status = 'DISABLED' THEN 1 ELSE 0 END AS is_disabled
FROM user_constraints c
LEFT JOIN user_cons_columns cc ON cc.constraint_name = c.constraint_name
WHERE c.constraint_type = 'C'
  AND NOT EXISTS (
      SELECT 1
      FROM user_cons_columns n
      WHERE n.constraint_name = c.constraint_name
        AND c.search_condition_vc = '""' || n.column_name || '"" IS NOT NULL'
  )
ORDER BY c.table_name, c.constraint_name, cc.column_name";

    /// <summary>インデックス・トリガー・CHECK 制約を読む</summary>
    /// <param name="conn">取込の接続</param>
    /// <param name="objects">積み先</param>
    /// <param name="commandTimeoutSeconds">カタログ照会 1 本ごとの実行タイムアウト（秒）</param>
    /// <param name="ct">キャンセルトークン</param>
    public static async Task ReadAsync(
        DbConnection conn,
        DatabaseObjectCollector objects,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        await using (var cmd = DbCommands.Create(conn, IndexesSql, commandTimeoutSeconds))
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
                        isUnique: reader.GetString(3) == "UNIQUE",
                        isDisabled: IsTrue(reader, 4)
                    );
                }
            }
        }

        await using (var cmd = DbCommands.Create(conn, TriggersSql, commandTimeoutSeconds))
        await using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                if (objects.Find(reader.GetString(0)) is { } table)
                {
                    objects.AddTrigger(table, reader.GetString(1), IsTrue(reader, 2));
                }
            }
        }

        await using (var cmd = DbCommands.Create(conn, CheckConstraintsSql, commandTimeoutSeconds))
        await using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                if (objects.Find(reader.GetString(0)) is { } table)
                {
                    objects.AddCheckColumn(
                        table,
                        reader.GetString(1),
                        reader.IsDBNull(2) ? null : reader.GetString(2),
                        IsTrue(reader, 3)
                    );
                }
            }
        }
    }

    /// <summary>真偽を表す数の列を読む</summary>
    private static bool IsTrue(DbDataReader reader, int ordinal) =>
        Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture) != 0;
}
