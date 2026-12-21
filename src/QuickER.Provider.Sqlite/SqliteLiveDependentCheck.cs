using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Provider.Sqlite;

/// <summary>
/// 取込で読んだ表・索引・ビュー・トリガーの原文から、ビューが同期後の表の形でも読めるか・トリガーが発火できるかを SQLite 自身に試させる
/// </summary>
/// <remarks>
/// <para>
/// 試すたびにメモリの DB へスキーマだけ（表・仮想表・索引・ビューの原文。行は写さない）を写し、変わる表を同期スクリプトと同じ形にする：
/// 作り直す表（製品の再構築の合成と同じ判定＝呼び出し側が渡す）は作り直しと同じ形（新しい表 → DROP → RENAME・<c>legacy_alter_table</c> は
/// ON・<c>foreign_keys</c> は OFF＝同期の実行器と同じ）で同期後の列名の表に置き換え、作り直さない表は <c>ALTER TABLE … ADD COLUMN</c>
/// （型は <c>ANY</c>＝STRICT の表も受ける。写しの DB だけの文で、利用者の DB へ流す同期スクリプトには出ない）、消す表は <c>DROP TABLE</c>。
/// 表を変える文（列の追加・置き換え）が写しで断られた表は試せないので、その表を消した形で測る（その表を読む・
/// 書くビュー・トリガーとその表のトリガーを全部壊れると数える保守側。断られた文を捨てて「壊れない」と答えると、壊れるビュー・トリガーを
/// 見逃して実行器が同期全体を巻き戻す）。
/// 計画が渡す列名（図の名前＝前後の空白を除いた名前・取込が捨てた大文字小文字だけ違う双子の列が無い）は、写しの DB の列へ
/// <see cref="SchemaNames"/> の規則で照らし、DB の綴りで残す（双子の列も残る）。前後で読めるかを実行器と同じ文
/// （<see cref="SqliteViews"/>）で、発火できるかを実行器と同じ部品（<see cref="SqliteTriggers"/>）で比べ、新しく読めなくなったビュー・
/// 発火できなくなったトリガーを返す。SQL を解析しない（<c>SELECT *</c>・列の並びを書いたビュー・入れ子のビュー・大文字小文字の違い・
/// トリガーの <c>NEW</c>／<c>OLD</c>・本文の問い合わせを SQLite がそのまま判定する）。利用者の DB には触れない。
/// </para>
/// <para>
/// 置き換えの表は、同期後の列名に加えて、今の表の主キー・一意制約のうち列がすべて残るものを写し（SQL を解析せず PRAGMA から読む）、
/// その表の索引を原文で作り直す。トリガーの <c>ON CONFLICT</c> は的のキーが要るので、名前だけの表にすると列を足すだけで偽の警告になる。
/// 同じ同期が主キー・一意制約を変える形は写さない（実行器の同期の前後の比較が巻き戻して名指しする）。
/// </para>
/// <para>
/// 原文で写せない表（DB の外で登録した照合順序・関数を使う列の COLLATE・CHECK・生成列）は、名前だけの表で置いて索引だけを判定する
/// （<see cref="SqliteReplay"/>）。その上のビュー・トリガーは、名前だけの表を置く前の写しで同期の前から読めず（発火できず）、数えない。
/// 列を読めない表（同梱の SQLite に無い仮想表のモジュール）とアプリの関数を使うビュー・トリガーも同じ。どれも実行器の同期の前後の比較が
/// 最後に拾う。例外：DB の外の関数の生成列を持つ表へ書くトリガーは、実行器の接続でも同期の前から書き込みの準備が断られて「前から壊れて
/// いる」と数えるので、前後の比較も拾わない（src/QuickER.Provider.Sqlite/CLAUDE.md「計画の段のビュー・トリガー・索引の判定」）。
/// </para>
/// </remarks>
internal sealed class SqliteLiveDependentCheck : ILiveDependentCheck
{
    /// <summary>メモリの DB の接続文字列</summary>
    internal const string InMemory = "Data Source=:memory:";

    private readonly IReadOnlyList<SqliteReplayTable> _tableSql;
    private readonly IReadOnlyList<SqliteIndexSql> _indexSql;
    private readonly IReadOnlyList<string> _viewSql;
    private readonly IReadOnlyList<SqliteTrigger> _triggers;

    /// <param name="tableSql">
    /// 写しの DB に置く表（表・仮想表の <c>CREATE</c> 文の原文と、原文で置けないときの名前だけの表の列。仮想表の付属表は含めない＝
    /// 仮想表の作成で自動でできる）
    /// </param>
    /// <param name="indexSql">索引の <c>CREATE INDEX</c> 文の原文と表（自動の索引は含めない）</param>
    /// <param name="viewSql">ビューの <c>CREATE VIEW</c> 文の原文</param>
    /// <param name="triggers">トリガー（ビューの INSTEAD OF のもの・取り込まない表のものも含む）</param>
    public SqliteLiveDependentCheck(
        IReadOnlyList<SqliteReplayTable> tableSql,
        IReadOnlyList<SqliteIndexSql> indexSql,
        IReadOnlyList<string> viewSql,
        IReadOnlyList<SqliteTrigger> triggers
    )
    {
        _tableSql = tableSql;
        _indexSql = indexSql;
        _viewSql = viewSql;
        _triggers = triggers;
    }

    /// <inheritdoc />
    public LiveDependentBreaks DependentsBrokenBy(
        IReadOnlyDictionary<string, IReadOnlyList<string>?> tablesAfterSync,
        IReadOnlySet<string> rebuiltTables
    )
    {
        ArgumentNullException.ThrowIfNull(tablesAfterSync);
        ArgumentNullException.ThrowIfNull(rebuiltTables);

        if (
            tablesAfterSync.Count == 0
            || (_viewSql.Count == 0 && _triggers.Count == 0 && _indexSql.Count == 0)
        )
        {
            return new LiveDependentBreaks([], [], []);
        }

        using var replica = OpenMeasuredReplica();
        var conn = replica.Connection;
        var indexesBefore = replica.IndexesBefore;
        var viewsBefore = replica.ViewsBefore;
        var triggersBefore = replica.TriggersBefore;

        // 原文で置けない表は名前だけの表で置き、その表の索引も判定する（作り直しも列の属性を落とすので同じ答え）
        SqliteReplay.CreateStandIns(conn, replica.Unplaced);
        CreateIndexesBefore(conn, indexesBefore);

        var (indexes, droppedTables) = ApplySync(
            conn,
            tablesAfterSync,
            rebuiltTables,
            indexesBefore
        );

        // 消した表のトリガーは表と一緒に消える（壊れたのではない）。表は SQLite の規則（ASCII だけ大文字小文字を畳む）で照らす
        var remaining = _triggers
            .Where(t => !droppedTables.Any(d => SqliteIdentifier.NameEquals(t.Table, d)))
            .ToList();

        var views = UnreadableViews(conn)
            .Where(view => !viewsBefore.Contains(view))
            .Order(StringComparer.Ordinal)
            .ToList();
        var triggers = BrokenTriggers(conn, remaining)
            .Where(trigger => !triggersBefore.Contains(trigger))
            .Order(StringComparer.Ordinal)
            .ToList();

        return new LiveDependentBreaks(
            views,
            triggers,
            [.. indexes.Distinct(SqliteIdentifier.NameComparer).Order(StringComparer.Ordinal)]
        );
    }

    /// <inheritdoc />
    public IReadOnlyList<ViewReadingOtherColumns> ViewsReadingOtherColumnsAfter(
        IReadOnlyDictionary<string, IReadOnlyList<string>?> tablesAfterSync,
        IReadOnlySet<string> rebuiltTables
    )
    {
        ArgumentNullException.ThrowIfNull(tablesAfterSync);
        ArgumentNullException.ThrowIfNull(rebuiltTables);

        if (tablesAfterSync.Count == 0 || _viewSql.Count == 0)
        {
            return [];
        }

        using var replica = OpenMeasuredReplica();
        var conn = replica.Connection;

        // 同期の前に読めるビューの出力の列の元の列を控える（名前だけの表は置かない＝原文で置けない表の上のビューは同期の前から読めない）
        var before = ViewColumnOrigins(conn);

        if (before.Count == 0)
        {
            return [];
        }

        ApplySync(conn, tablesAfterSync, rebuiltTables, replica.IndexesBefore);
        var after = ViewColumnOrigins(conn);
        var shifted = new List<ViewReadingOtherColumns>();

        foreach (var (view, columnsBefore) in before)
        {
            // 同期の後に読めないビューは DependentsBrokenBy の答え（ここでは数えない）
            if (!after.TryGetValue(view, out var columnsAfter))
            {
                continue;
            }

            var originsAfter = ByNameOccurrence(columnsAfter);

            if (
                ByNameOccurrence(columnsBefore)
                    .Any(column =>
                        originsAfter.TryGetValue(column.Key, out var listAfter)
                        && column
                            .Value.Select((origin, occurrence) => (origin, occurrence))
                            .Any(c =>
                                c.origin is { } origin
                                && c.occurrence < listAfter.Count
                                && ColumnRemains(conn, origin)
                                && !SameOrigin(listAfter[c.occurrence], origin)
                            )
                    )
            )
            {
                shifted.Add(
                    new ViewReadingOtherColumns(
                        view,
                        [
                            .. columnsBefore
                                .Where(c => c.Origin is not null)
                                .Select(c => c.Origin!.Value.Table)
                                .Distinct(SqliteIdentifier.NameComparer)
                                .Order(StringComparer.Ordinal),
                        ]
                    )
                );
            }
        }

        return [.. shifted.OrderBy(v => v.View, StringComparer.Ordinal)];
    }

    /// <summary>
    /// 写しの表を同期後の形にし、作り直した表で作れなくなった索引の名前と消した表を返す（<see cref="DependentsBrokenBy"/> と
    /// <see cref="ViewsReadingOtherColumnsAfter"/> が共有する）
    /// </summary>
    /// <param name="conn">写しの DB の接続</param>
    /// <param name="tablesAfterSync">列の名前の集合が変わる表 → 同期後の列名（<c>null</c> は表の削除）</param>
    /// <param name="rebuiltTables">作り直す表</param>
    /// <param name="indexesBefore">同期の前に作れた索引の名前</param>
    private (List<string> Indexes, List<string> DroppedTables) ApplySync(
        SqliteConnection conn,
        IReadOnlyDictionary<string, IReadOnlyList<string>?> tablesAfterSync,
        IReadOnlySet<string> rebuiltTables,
        HashSet<string> indexesBefore
    )
    {
        // 置き換えた表の索引を、作り直しと同じく原文で作り直す（消した表の索引は表と一緒に消えるので作り直さない）。同期の前に作れたのに
        // 作れない索引が、作り直しで断られる索引
        var indexes = new List<string>();
        var droppedTables = new List<string>();

        // 表名は計画の名前（図の名前）のまま引く：同期スクリプトも図の名前で表を引くので、前後に空白のある表名の表はそもそも同期に
        // 届かない（それ以外の表は DB の名前と同じ）
        foreach (var (table, columns) in tablesAfterSync)
        {
            if (columns is null)
            {
                TryRun(conn, $"DROP TABLE {SqliteIdentifier.QuoteSimple(table)};");
                droppedTables.Add(table);
                continue;
            }

            // DB の列のうち同期後の名前のどれかと同じ列（綴りは DB のまま。前後に空白のある列・取込が捨てた大文字小文字だけ違う双子の列も
            // 残る）と、どの DB の列とも同じでない同期後の名前（足す列）
            var existing = TableColumns(conn, table);
            var kept = existing.Where(c => columns.Any(n => SchemaNames.AreSame(n, c))).ToList();
            var added = columns.Where(n => !existing.Any(c => SchemaNames.AreSame(n, c))).ToList();

            // 作り直さない表（製品の再構築の合成と同じ判定。列の削除はいつも作り直す）は、同期スクリプトと同じ列の追加の文で試す。
            // 型は ANY（STRICT の表は型の無い列の追加を断り、ANY は受ける。読めるか・発火できるかに列の型は効かない）。列の属性・キー・
            // 索引はそのまま残る
            var change = !rebuiltTables.Contains(table)
                ? string.Concat(
                    added.Select(column =>
                        $"ALTER TABLE {SqliteIdentifier.QuoteSimple(table)} ADD COLUMN {SqliteIdentifier.QuoteSimple(column)} ANY;"
                    )
                )
                : ReplaceSql(conn, table, [.. kept, .. added]);

            // 写しで同期の文が断られた表は試せないので、その表を消した形で測る（その表を読む・書くビュー・トリガーとその表のトリガーを
            // 全部壊れると数える＝保守側。断られた文を捨てて「壊れない」と答えると、壊れるビュー・トリガーを見逃して実行器が同期全体を
            // 巻き戻す）。消した表の索引は作り直さないので数えない。列の追加が途中で断られても表ごと消すので、一部の列だけを
            // 足した形は測らない
            if (change.Length > 0 && !TryRun(conn, change))
            {
                TryRun(conn, $"DROP TABLE {SqliteIdentifier.QuoteSimple(table)};");
                continue;
            }

            if (!rebuiltTables.Contains(table))
            {
                continue;
            }

            foreach (var index in _indexSql.Where(i => SqliteIdentifier.NameEquals(i.Table, table)))
            {
                if (!TryRun(conn, index.Sql) && indexesBefore.Contains(index.Name))
                {
                    indexes.Add(index.Name);
                }
            }
        }

        return (indexes, droppedTables);
    }

    /// <summary>読めるビューの出力の列の名前と元の列（表と列・式の列は <c>null</c>・出力の列の順）。読めないビューは載せない</summary>
    private static Dictionary<
        string,
        List<(string Name, (string Table, string Column)? Origin)>
    > ViewColumnOrigins(SqliteConnection conn)
    {
        var origins = new Dictionary<string, List<(string, (string, string)?)>>(
            StringComparer.Ordinal
        );

        foreach (var view in ViewNames(conn))
        {
            try
            {
                using var probe = DbCommands.Create(
                    conn,
                    SqliteViews.ReadProbeSql(view),
                    DbCommands.DefaultTimeoutSeconds
                );
                using var reader = probe.ExecuteReader();
                var columns = new List<(string, (string, string)?)>();

                foreach (System.Data.DataRow row in reader.GetSchemaTable()!.Rows)
                {
                    columns.Add(
                        (
                            (string)row["ColumnName"],
                            row["BaseTableName"] is string table
                            && row["BaseColumnName"] is string column
                                ? (table, column)
                                : null
                        )
                    );
                }

                origins[view] = columns;
            }
            catch (SqliteException)
            {
                // 読めないビューは載せない（読めなくなるビューは DependentsBrokenBy の答え）
            }
        }

        return origins;
    }

    /// <summary>
    /// 出力の列を、名前（SQLite の規則で引く）ごとに、同じ名前の中の出現の順の元の列の並びにまとめる
    /// </summary>
    private static Dictionary<string, List<(string Table, string Column)?>> ByNameOccurrence(
        IReadOnlyList<(string Name, (string Table, string Column)? Origin)> columns
    )
    {
        var keyed = new Dictionary<string, List<(string Table, string Column)?>>(
            SqliteIdentifier.NameComparer
        );

        foreach (var (name, origin) in columns)
        {
            if (!keyed.TryGetValue(name, out var list))
            {
                list = [];
                keyed[name] = list;
            }

            list.Add(origin);
        }

        return keyed;
    }

    /// <summary>出力の列の元の列が同じ表と列か（SQLite の規則で照らす。元の列の無い列は違う）</summary>
    private static bool SameOrigin(
        (string Table, string Column)? after,
        (string Table, string Column) before
    ) =>
        after is { } o
        && SqliteIdentifier.NameEquals(o.Table, before.Table)
        && SqliteIdentifier.NameEquals(o.Column, before.Column);

    /// <summary>元の列が写しの DB に残るか（表と列を SQLite の規則で照らす）</summary>
    private static bool ColumnRemains(
        SqliteConnection conn,
        (string Table, string Column) origin
    ) => TableColumns(conn, origin.Table).Any(c => SqliteIdentifier.NameEquals(c, origin.Column));

    /// <inheritdoc />
    public PositionalDependents PositionalDependentsOf(string table)
    {
        ArgumentNullException.ThrowIfNull(table);

        if (_viewSql.Count == 0 && _triggers.Count == 0)
        {
            return new PositionalDependents([], []);
        }

        using var replica = OpenMeasuredReplica();
        var conn = replica.Connection;
        var quoted = SqliteIdentifier.QuoteSimple(table);

        // 表の末尾へ使われていない名前の列を 1 本足す（型は ANY＝STRICT の表も受ける）。列の数が変わって新しく読めなくなる・発火できなく
        // なる物が、位置で読み書きする物。足す文が断られた表は、表を消した形で測る（その表を読む・書く物とその表のトリガーを全部数える
        // 保守側＝DependentsBrokenBy と同じ）。原文で置けなかった表は写しに無いので何も変わらず、その上の物は同期の前から読めない
        var existing = TableColumns(conn, table);
        var probe = ProbeColumnName;

        for (var n = 2; existing.Any(c => SqliteIdentifier.NameEquals(c, probe)); n++)
        {
            probe = ProbeColumnName + "_" + n.ToString(CultureInfo.InvariantCulture);
        }

        if (
            !TryRun(
                conn,
                $"ALTER TABLE {quoted} ADD COLUMN {SqliteIdentifier.QuoteSimple(probe)} ANY;"
            )
        )
        {
            TryRun(conn, $"DROP TABLE {quoted};");
        }

        var views = UnreadableViews(conn)
            .Where(view => !replica.ViewsBefore.Contains(view))
            .Order(StringComparer.Ordinal)
            .ToList();
        var triggers = BrokenTriggers(conn, _triggers)
            .Where(trigger => !replica.TriggersBefore.Contains(trigger))
            .Order(StringComparer.Ordinal)
            .ToList();

        return new PositionalDependents(views, triggers);
    }

    /// <summary>位置で読み書きする物を測るために足す列の名前（表に同じ名前の列があれば番号を足す）</summary>
    private const string ProbeColumnName = "quicker_position_probe";

    /// <summary>
    /// 写しの DB を開き、表・ビュー・同期の前に作れる索引を置いて、同期の前に読めないビュー・発火できないトリガーを測る
    /// </summary>
    /// <remarks>
    /// <para>
    /// 順は、原文の表 → ビュー → 外部キーの検査を切る → 索引 → 同期の前の測定。外部キーの検査は実行器と同じく切る（写しの子の表は、
    /// 作り直しが暗黙に外す外部キーを持ったまま残るので、検査すると消した親を参照する子へ書くトリガーを壊れたと数える）。
    /// </para>
    /// <para>
    /// 索引は同期の前のビュー・トリガーを測る前に作る（DB と同じ形で測る。索引を作る前に測ると、表の後に作る一意索引を UPSERT の的に
    /// するトリガーを「前から壊れている」と数え、そのトリガーを壊す変更を名指しも除外もしない）。DB の外の照合順序・アプリの関数を
    /// 使う索引は作れず、後で作れなくても数えない。
    /// </para>
    /// <para>
    /// 同期の前の測定は、名前だけの表（<see cref="SqliteReplay.CreateStandIns"/>）を置く前に行う（原文で置けない表の上のビュー・
    /// トリガーは同期の前から読めず発火できないので数えない＝クラスの remarks の割り切り）。名前だけの表は呼び出し側が置く。
    /// </para>
    /// </remarks>
    private MeasuredReplica OpenMeasuredReplica()
    {
        var conn = SqliteFileConnections.Create(InMemory);

        try
        {
            conn.Open();
            var unplaced = SqliteReplay.CreateOriginals(conn, _tableSql);

            foreach (var sql in _viewSql)
            {
                TryRun(conn, sql);
            }

            Run(conn, "PRAGMA foreign_keys=OFF; PRAGMA legacy_alter_table=ON;");

            var indexesBefore = new HashSet<string>(SqliteIdentifier.NameComparer);
            CreateIndexesBefore(conn, indexesBefore);

            return new MeasuredReplica(
                conn,
                unplaced,
                indexesBefore,
                UnreadableViews(conn),
                BrokenTriggers(conn, _triggers)
            );
        }
        catch
        {
            conn.Dispose();
            throw;
        }
    }

    /// <summary>同期の前を測った写しの DB（接続は破棄で閉じる）</summary>
    /// <param name="Connection">写しの DB の接続</param>
    /// <param name="Unplaced">原文で置けなかった表</param>
    /// <param name="IndexesBefore">同期の前に作れた索引の名前</param>
    /// <param name="ViewsBefore">同期の前に読めないビューの名前</param>
    /// <param name="TriggersBefore">同期の前に発火できないトリガーの名前</param>
    private sealed record MeasuredReplica(
        SqliteConnection Connection,
        IReadOnlyList<SqliteReplayTable> Unplaced,
        HashSet<string> IndexesBefore,
        HashSet<string> ViewsBefore,
        HashSet<string> TriggersBefore
    ) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose() => Connection.Dispose();
    }

    /// <summary>まだ作っていない索引を原文で作り、作れた索引の名前を <paramref name="created"/> へ足す（作れない索引は飛ばす）</summary>
    /// <remarks>
    /// 作った索引を試さないのは手間を省くためで、答えは変わらない（2 回目で同じ索引をもう一度作ろうとしても「既にある」で断られ、数を誤らない）。
    /// </remarks>
    private void CreateIndexesBefore(SqliteConnection conn, HashSet<string> created)
    {
        foreach (var index in _indexSql.Where(i => !created.Contains(i.Name)))
        {
            if (TryRun(conn, index.Sql))
            {
                created.Add(index.Name);
            }
        }
    }

    /// <summary>写しの DB の表の列名（仮想表の隠れた列を除く・cid の順）</summary>
    private static List<string> TableColumns(SqliteConnection conn, string table)
    {
        var columns = new List<string>();
        using var cmd = (SqliteCommand)
            DbCommands.Create(
                conn,
                "SELECT name FROM pragma_table_xinfo($table) WHERE hidden <> 1 ORDER BY cid;",
                DbCommands.DefaultTimeoutSeconds
            );
        cmd.Parameters.AddWithValue("$table", table);
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            columns.Add(reader.GetString(0));
        }

        return columns;
    }

    /// <summary>表を作り直しの形に置き換える文（列名と、列がすべて残る主キー・一意制約。図に無い列の属性は落とす。一時表の名前は同期スクリプトの作り直しと同じ・前に残った同じ名前の表を先に消すのも同じ＝写しで断られるのは作り直しも断られるとき）</summary>
    private static string ReplaceSql(
        SqliteConnection conn,
        string table,
        IReadOnlyList<string> columns
    )
    {
        var quoted = SqliteIdentifier.QuoteSimple(table);
        var probe = SqliteIdentifier.QuoteSimple(SyncAuxiliaryNames.RebuildTable(table));
        var definition = string.Join(
            ", ",
            columns.Select(SqliteIdentifier.QuoteSimple).Concat(KeyClauses(conn, table, columns))
        );

        return $"DROP TABLE IF EXISTS {probe}; CREATE TABLE {probe} ({definition}); DROP TABLE {quoted}; ALTER TABLE {probe} RENAME TO {quoted};";
    }

    /// <summary>今の表の主キー・一意制約のうち列がすべて残るものを、置き換えの表の句にする（PRAGMA から読む）</summary>
    private static IEnumerable<string> KeyClauses(
        SqliteConnection conn,
        string table,
        IReadOnlyList<string> columns
    )
    {
        var clauses = new List<string>();
        var primaryKey = new List<(int Order, string Column)>();

        try
        {
            using (
                var cmd = (SqliteCommand)
                    DbCommands.Create(
                        conn,
                        "SELECT name, pk FROM pragma_table_info($table) WHERE pk > 0;",
                        DbCommands.DefaultTimeoutSeconds
                    )
            )
            {
                cmd.Parameters.AddWithValue("$table", table);
                using var reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    primaryKey.Add((reader.GetInt32(1), reader.GetString(0)));
                }
            }

            if (primaryKey.Count > 0 && primaryKey.All(p => Remains(p.Column)))
            {
                clauses.Add(
                    "PRIMARY KEY ("
                        + string.Join(
                            ", ",
                            primaryKey
                                .OrderBy(p => p.Order)
                                .Select(p => SqliteIdentifier.QuoteSimple(p.Column))
                        )
                        + ")"
                );
            }

            foreach (var index in UniqueConstraintIndexes(conn, table))
            {
                var indexColumns = IndexColumns(conn, index);

                if (indexColumns.Count > 0 && indexColumns.All(c => c is not null && Remains(c)))
                {
                    clauses.Add(
                        "UNIQUE ("
                            + string.Join(
                                ", ",
                                indexColumns.Select(c => SqliteIdentifier.QuoteSimple(c!))
                            )
                            + ")"
                    );
                }
            }
        }
        catch (SqliteException)
        {
            // 写せなかった表（キーを読めない）は名前だけで置き換える
        }

        return clauses;

        bool Remains(string column) => columns.Any(c => SqliteIdentifier.NameEquals(c, column));
    }

    /// <summary>表の制約の句が作った一意な索引（<c>UNIQUE</c> の制約。CREATE INDEX の索引は原文で作り直す）の名前</summary>
    private static List<string> UniqueConstraintIndexes(SqliteConnection conn, string table)
    {
        var names = new List<string>();
        using var cmd = (SqliteCommand)
            DbCommands.Create(
                conn,
                "SELECT name FROM pragma_index_list($table) WHERE \"unique\" = 1 AND origin = 'u';",
                DbCommands.DefaultTimeoutSeconds
            );
        cmd.Parameters.AddWithValue("$table", table);
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    /// <summary>索引の列（式の列は <c>null</c>）</summary>
    private static List<string?> IndexColumns(SqliteConnection conn, string index)
    {
        var columns = new List<string?>();
        using var cmd = (SqliteCommand)
            DbCommands.Create(
                conn,
                "SELECT name FROM pragma_index_info($index) ORDER BY seqno;",
                DbCommands.DefaultTimeoutSeconds
            );
        cmd.Parameters.AddWithValue("$index", index);
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            columns.Add(reader.IsDBNull(0) ? null : reader.GetString(0));
        }

        return columns;
    }

    /// <summary>発火できないトリガーの名前（写しにはトリガーを置かず、1 つずつ作って試す）</summary>
    private static HashSet<string> BrokenTriggers(
        SqliteConnection conn,
        IReadOnlyList<SqliteTrigger> triggers
    ) =>
        triggers.Count == 0
            ? []
            : SqliteTriggers.BrokenAmong(conn, null, DbCommands.DefaultTimeoutSeconds, triggers);

    /// <summary>写しの DB のビューの名前（<see cref="SqliteViews.ListSql"/> の順）</summary>
    private static List<string> ViewNames(SqliteConnection conn)
    {
        var views = new List<string>();
        using var list = DbCommands.Create(
            conn,
            SqliteViews.ListSql,
            DbCommands.DefaultTimeoutSeconds
        );
        using var reader = list.ExecuteReader();

        while (reader.Read())
        {
            views.Add(reader.GetString(0));
        }

        return views;
    }

    /// <summary>読めないビューの名前を集める</summary>
    private static HashSet<string> UnreadableViews(SqliteConnection conn)
    {
        var unreadable = new HashSet<string>(StringComparer.Ordinal);

        foreach (var view in ViewNames(conn))
        {
            try
            {
                using var probe = DbCommands.Create(
                    conn,
                    SqliteViews.ReadProbeSql(view),
                    DbCommands.DefaultTimeoutSeconds
                );
                using var reader = probe.ExecuteReader();
            }
            catch (SqliteException)
            {
                unreadable.Add(view);
            }
        }

        return unreadable;
    }

    /// <summary>文を流す（断られたら飛ばして false＝写せない表は試さない・断られた表を消して数える・作れない索引を数える）</summary>
    internal static bool TryRun(SqliteConnection conn, string sql)
    {
        try
        {
            Run(conn, sql);
            return true;
        }
        catch (SqliteException)
        {
            // 写せない物は数えない（クラスの remarks）
            return false;
        }
    }

    private static void Run(SqliteConnection conn, string sql)
    {
        using var cmd = DbCommands.Create(conn, sql, DbCommands.DefaultTimeoutSeconds);
        SqliteScripts.RunToEnd(cmd);
    }
}

/// <summary>DB の索引 1 つ（名前・表・<c>CREATE INDEX</c> の原文）</summary>
internal sealed record SqliteIndexSql(string Name, string Table, string Sql);
