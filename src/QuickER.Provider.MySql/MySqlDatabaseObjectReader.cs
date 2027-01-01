using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;
using QuickER.Provider;

namespace QuickER.Provider.MySql;

/// <summary>MySQL の、データベースにだけある物（インデックス・トリガー・CHECK 制約）の読み取り</summary>
/// <remarks>
/// <para>
/// 1 本の問い合わせで全部の表の分を読み、取り込んだ表の分だけを残す。権限の足りない物は、エラーにならずに行が返らない
/// （トリガーは、表が見えても TRIGGER 権限が無いと返らない）。
/// </para>
/// <para>CHECK 制約とインデックスの式は <c>SELECT</c> しない。</para>
/// <para>公開しているのは、古い版の DB が無くても版の判定（<see cref="HasCheckConstraints"/>）をテストから呼べるようにするため。</para>
/// </remarks>
public static partial class MySqlDatabaseObjectReader
{
    /// <summary>主キー以外のインデックスの列を取得するクエリ（関数の列の名前は NULL）</summary>
    private const string IndexesSql =
        @"
SELECT s.TABLE_NAME, s.INDEX_NAME, s.COLUMN_NAME, s.NON_UNIQUE, s.SUB_PART IS NOT NULL
FROM information_schema.STATISTICS s
WHERE s.TABLE_SCHEMA = DATABASE() AND s.INDEX_NAME <> 'PRIMARY'
ORDER BY s.TABLE_NAME, s.INDEX_NAME, s.SEQ_IN_INDEX;";

    /// <summary>表のトリガーを取得するクエリ</summary>
    private const string TriggersSql =
        @"
SELECT EVENT_OBJECT_TABLE, TRIGGER_NAME
FROM information_schema.TRIGGERS
WHERE EVENT_OBJECT_SCHEMA = DATABASE()
ORDER BY EVENT_OBJECT_TABLE, TRIGGER_NAME;";

    /// <summary>CHECK 制約を取得するクエリ（対象の列はカタログに無い）</summary>
    private const string CheckConstraintsSql =
        @"
SELECT TABLE_NAME, CONSTRAINT_NAME, ENFORCED = 'NO'
FROM information_schema.TABLE_CONSTRAINTS
WHERE TABLE_SCHEMA = DATABASE() AND CONSTRAINT_TYPE = 'CHECK'
ORDER BY TABLE_NAME, CONSTRAINT_NAME;";

    /// <summary>インデックス・トリガー・CHECK 制約を読む</summary>
    /// <param name="conn">取込の接続</param>
    /// <param name="objects">積み先</param>
    /// <param name="indexLeadingColumns">主キーのほかの索引の先頭の列の積み先（計画の材料。一意のインデックスも入れる）</param>
    /// <param name="commandTimeoutSeconds">カタログ照会 1 本ごとの実行タイムアウト（秒）</param>
    /// <param name="ct">キャンセルトークン</param>
    internal static async Task ReadAsync(
        DbConnection conn,
        DatabaseObjectCollector objects,
        List<SchemaIndexLeadingColumn> indexLeadingColumns,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        var rows = new List<IndexRow>();

        await using (var cmd = DbCommands.Create(conn, IndexesSql, commandTimeoutSeconds))
        await using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                rows.Add(
                    new IndexRow(
                        reader.GetString(0),
                        reader.GetString(1),
                        reader.IsDBNull(2) ? null : reader.GetString(2),
                        IsUnique: !IsTrue(reader, 3),
                        IsPrefix: IsTrue(reader, 4)
                    )
                );
            }
        }

        foreach (var index in rows.GroupBy(row => (row.Table, row.Name)))
        {
            var table = objects.Find(index.Key.Table);

            if (table is null)
            {
                continue;
            }

            indexLeadingColumns.Add(new(table.Entity.TableName, index.First().Column));

            // 一意のインデックスは一意制約として図に入っている。前方一致と関数のものだけは図に入らないので、ここで出す
            if (index.All(row => row is { IsUnique: true, IsPrefix: false, Column: not null }))
            {
                continue;
            }

            foreach (var row in index)
            {
                objects.AddIndexColumn(table, row.Name, row.Column, row.IsUnique);
            }
        }

        await using (var cmd = DbCommands.Create(conn, TriggersSql, commandTimeoutSeconds))
        await using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                if (objects.Find(reader.GetString(0)) is { } table)
                {
                    objects.AddTrigger(table, reader.GetString(1));
                }
            }
        }

        if (!HasCheckConstraints(conn.ServerVersion))
        {
            return;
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
                        column: null,
                        isDisabled: IsTrue(reader, 2)
                    );
                }
            }
        }
    }

    /// <summary>CHECK 制約を持つ版か（8.0.16 から）</summary>
    /// <param name="serverVersion">サーバーの版（後ろに語が付くことがある。例 <c>8.0.36-0ubuntu0.22.04.1</c>）</param>
    /// <remarks>
    /// 前の版は CHECK を構文だけ受けて保存せず、<c>TABLE_CONSTRAINTS.ENFORCED</c> の列も持たないので、問い合わせると失敗する。
    /// 読めない版は持たないとみなす。
    /// </remarks>
    public static bool HasCheckConstraints(string serverVersion) =>
        LeadingVersion().Match(serverVersion) is { Success: true } match
        && Version.TryParse(match.Value, out var version)
        && version >= new Version(8, 0, 16);

    /// <summary>先頭の 3 つの数</summary>
    [GeneratedRegex(@"^[0-9]+\.[0-9]+\.[0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingVersion();

    /// <summary>真偽を表す整数の列を読む（カタログの版で整数の幅が違う）</summary>
    private static bool IsTrue(DbDataReader reader, int ordinal) =>
        Convert.ToInt64(reader.GetValue(ordinal), CultureInfo.InvariantCulture) != 0;

    private sealed record IndexRow(
        string Table,
        string Name,
        string? Column,
        bool IsUnique,
        bool IsPrefix
    );
}
