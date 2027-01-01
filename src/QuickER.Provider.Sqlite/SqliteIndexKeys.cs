using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using QuickER.Provider;

namespace QuickER.Provider.Sqlite;

/// <summary>索引のキーの列 1 つ（列の名前と照合順序）</summary>
/// <param name="Name">列の名前（DB の綴り。式の列は <c>null</c>）</param>
/// <param name="Collation">キーの照合順序（列の COLLATE を継いだものも含む）</param>
internal sealed record SqliteIndexKeyColumn(string? Name, string? Collation);

/// <summary>DB の索引 1 つのキー（主キー・一意制約の自動の索引を含む）</summary>
/// <param name="Table">索引の表（DB の綴り）</param>
/// <param name="Name">索引の名前</param>
/// <param name="Origin">由来（主キーは <c>pk</c>・一意制約は <c>u</c>・索引の文は <c>c</c>）</param>
/// <param name="IsUnique">一意の索引か</param>
/// <param name="IsPartial">部分索引か</param>
/// <param name="Columns">キーの列（索引の中の並び順）</param>
internal sealed record SqliteIndexKey(
    string Table,
    string Name,
    string Origin,
    bool IsUnique,
    bool IsPartial,
    IReadOnlyList<SqliteIndexKeyColumn> Columns
)
{
    /// <summary>主キー・一意制約が作る自動の索引か（<c>sqlite_master</c> に文が無い）</summary>
    public bool IsConstraint => Origin is "pk" or "u";
}

/// <summary>
/// 取り込む DB の索引のキーと、実行器と同じ素の接続で使える照合順序（作り直しを止める物と、外部キーの検査が断られる親のキーの判定が共有する）
/// </summary>
/// <remarks>
/// 索引のキーは 1 本の問い合わせでまとめて読む（表ごと・索引ごとに問い合わせると、表の多い DB で取込が遅くなる）。索引の無い DB では、
/// 使える照合順序を調べるメモリの DB も開かない。
/// </remarks>
internal sealed class SqliteIndexKeys
{
    private readonly HashSet<string> _availableCollations;

    private SqliteIndexKeys(IReadOnlyList<SqliteIndexKey> all, HashSet<string> availableCollations)
    {
        All = all;
        _availableCollations = availableCollations;
    }

    /// <summary>すべての表の索引のキー（表の名前の順・表の中は <c>PRAGMA index_list</c> の順）</summary>
    public IReadOnlyList<SqliteIndexKey> All { get; }

    /// <summary>照合順序を、実行器と同じ素の接続で使えるか（照合順序の無い列は使えるとみなす）</summary>
    public bool IsAvailable(string? collation) =>
        collation is null || _availableCollations.Contains(collation);

    /// <summary>キーの列の照合順序のうち、使えない最初のもの（無ければ <c>null</c>）</summary>
    public string? UnavailableCollation(SqliteIndexKey key) =>
        key.Columns.Select(column => column.Collation).FirstOrDefault(c => !IsAvailable(c));

    /// <summary>DB の索引のキーを読む</summary>
    /// <param name="conn">取込の接続（利用者の DB。読むだけ）</param>
    /// <param name="commandTimeoutSeconds">カタログ照会 1 本ごとの実行タイムアウト（秒）</param>
    /// <param name="tran">接続のトランザクション（取込は使わない）</param>
    public static SqliteIndexKeys Load(
        SqliteConnection conn,
        int commandTimeoutSeconds,
        SqliteTransaction? tran = null
    )
    {
        var keys = new List<SqliteIndexKey>();
        List<SqliteIndexKeyColumn>? columns = null;
        using var cmd = DbCommands.Create(
            conn,
            """
            SELECT m.name, l.name, l.origin, l."unique", l.partial, x.name, x.coll
            FROM sqlite_master AS m
            JOIN pragma_index_list(m.name) AS l
            JOIN pragma_index_xinfo(l.name) AS x
            WHERE m.type = 'table' AND x.key = 1
            ORDER BY m.name, l.seq, x.seqno;
            """,
            commandTimeoutSeconds,
            tran
        );
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            var table = reader.GetString(0);
            var name = reader.GetString(1);

            if (columns is null || keys[^1].Table != table || keys[^1].Name != name)
            {
                columns = [];
                keys.Add(
                    new SqliteIndexKey(
                        table,
                        name,
                        reader.GetString(2),
                        reader.GetInt64(3) != 0,
                        reader.GetInt64(4) != 0,
                        columns
                    )
                );
            }

            columns.Add(
                new SqliteIndexKeyColumn(
                    reader.IsDBNull(5) ? null : reader.GetString(5),
                    reader.IsDBNull(6) ? null : reader.GetString(6)
                )
            );
        }

        return new SqliteIndexKeys(keys, keys.Count == 0 ? [] : AvailableCollations());
    }

    /// <summary>実行器と同じ素の接続で使える照合順序（組み込み＋Microsoft.Data.Sqlite が登録するもの）</summary>
    private static HashSet<string> AvailableCollations()
    {
        var names = new HashSet<string>(SqliteIdentifier.NameComparer);
        using var conn = SqliteFileConnections.Create(SqliteLiveDependentCheck.InMemory);
        conn.Open();
        using var cmd = DbCommands.Create(
            conn,
            "SELECT name FROM pragma_collation_list;",
            DbCommands.DefaultTimeoutSeconds
        );
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }
}
