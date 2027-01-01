using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using QuickER.Provider;

namespace QuickER.Provider.Sqlite;

/// <summary>生成済みの SQLite 同期スクリプトを単一トランザクションで実行する</summary>
/// <remarks>
/// <para>
/// <see cref="SqliteSyncScriptBuilder"/> の出力との対規約:
/// スクリプトは <c>PRAGMA foreign_keys=OFF;</c> で始まり <c>PRAGMA foreign_keys=ON;</c> で終わり、外部キーの検査の文を持たない
/// （検査は実行器が子の表ごとに行う）。実行手順は次のとおり。
/// </para>
/// <list type="number">
///   <item>
///     接続を開き <c>PRAGMA foreign_keys=OFF;</c> と <c>PRAGMA legacy_alter_table=ON;</c> を<b>トランザクション外</b>で
///     実行する。SQLite は <c>foreign_keys</c> PRAGMA をトランザクション内では no-op として無視するため、
///     再構築（旧テーブル DROP・親を後から作る等）を FK 強制なしで通すには BEGIN より前に切る必要がある。
///     <c>legacy_alter_table</c> は、作り直す表を参照するビューがあっても <c>RENAME</c> が失敗しないようにするため
///     （<see cref="SqliteSyncScriptBuilder"/> の remarks を参照）。接続はプールしない（<see cref="SqliteFileConnections"/>）ので、
///     切り替えた PRAGMA は接続を閉じると一緒に消え、元へ戻す処理は要らない。
///   </item>
///   <item>
///     BEGIN → 同期前の外部キー違反（(子表, 親表) ごとの件数）と検査できない子の表と壊れたビューと発火できないトリガーを控え、スクリプト本文を実行する
///     （Microsoft.Data.Sqlite は 1 コマンドで複数文を実行できる。本文中に埋まった PRAGMA はトランザクション内では無害）。
///   </item>
///   <item>
///     Executor 自身が子の表ごとに <c>PRAGMA foreign_key_check(表)</c> を <c>ExecuteReader</c> で実行し、同期前より違反が増えた
///     (子表, 親表) があれば ROLLBACK して子表名を <see cref="SchemaSyncResult.Error"/> に列挙する（<c>Committed=false</c>）。
///     同期前から在る違反（SQLite は既定で外部キーを検査しないので親の無い子行は珍しくない）では失敗にしない。
///     同期前から検査が断られる子の表（親の列が一意でない・無い外部キーを持つ＝「foreign key mismatch」と、親のキーが DB の外で
///     登録した照合順序を使う外部キーを持つ＝「no such collation sequence」）は、違反を比べない。代わりに、参照先に使えるキーの無い外部キー
///     （<see cref="SqliteForeignKeyTargets"/>）が同期前より増えていれば、その外部キーを名指しして ROLLBACK する。
///     同期前に検査できた子の表の検査が同期後に同じ理由で断られたら、同期が作った問題として、その子の表を名指しして ROLLBACK する。
///   </item>
///   <item>
///     同期前には読めたのに読めなくなったビュー（作り直しで消した列を参照するもの等）があれば、同じく ROLLBACK する。
///   </item>
///   <item>
///     同期前には発火できたのに発火できなくなったトリガー（作り直しで消した列・表を参照するもの等。判定は <see cref="SqliteTriggers"/>）が
///     あれば、同じく ROLLBACK する。
///   </item>
///   <item>どれも無ければ COMMIT する（<c>Committed=true</c>）。</item>
/// </list>
/// </remarks>
public sealed class SqliteSchemaSyncExecutor : ISchemaSyncExecutor
{
    /// <inheritdoc />
    public async Task<SchemaSyncResult> ExecuteAsync(
        DbConnectionSettings settings,
        string script,
        CancellationToken ct = default
    )
    {
        var result = new SchemaSyncResult();

        // 空スクリプトは no-op として成功扱い（差分ゼロ・全未選択のケース）
        if (string.IsNullOrWhiteSpace(script))
        {
            result.Committed = true;
            return result;
        }

        // 同期は既存 DB への書き込み。取込専用の ReadOnly ファクトリは使わず、存在必須の ReadWrite で開く
        // （ReadWriteCreate にすると誤パスで空 DB を生成する事故を招くため）
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = settings.FilePath,
            Mode = SqliteOpenMode.ReadWrite,
        }.ConnectionString;

        // プールしない接続なので、閉じたときにファイルも閉じ（同期の直後に利用者が移動・削除できる）、
        // 下で切り替える PRAGMA も接続と一緒に消える（後から開いた接続へ外部キー検査なしの設定が残らない）
        await using var conn = SqliteFileConnections.Create(connectionString);
        await conn.OpenAsync(ct).ConfigureAwait(false);

        // FK 強制はトランザクション外で切る（トランザクション内の同 PRAGMA は no-op のため）。
        // RENAME がスキーマ全体を検証し直さないよう旧来の動作にもする（作り直す表を参照するビューで失敗しないため）
        await ExecutePragmaAsync(
                conn,
                "PRAGMA foreign_keys=OFF; PRAGMA legacy_alter_table=ON;",
                settings.CommandTimeoutSeconds,
                ct
            )
            .ConfigureAwait(false);

        return await ExecuteInTransactionAsync(conn, settings, script, result, ct)
            .ConfigureAwait(false);
    }

    /// <summary>トランザクション内でスクリプトを実行し、外部キーとビューとトリガーを同期の前後で検査してコミットする</summary>
    /// <remarks>
    /// <para>
    /// 外部キーの違反とビュー・トリガーの破損は、同期で<b>増えたとき</b>だけ失敗にする。SQLite は既定で外部キーを検査しないため
    /// 親の無い子行を抱えた DB は珍しくなく、DB 全体の検査結果で判定すると、無関係な同期まで失敗する
    /// （壊れたビュー・トリガーを作れるのも同じ）。比べる単位は外部キー違反が (子表, 親表) ごとの件数、ビュー・トリガーが名前。
    /// </para>
    /// <para>
    /// 外部キーの検査は子の表ごとに流す。DB 全体の <c>PRAGMA foreign_key_check;</c> は、親の列が一意でない・無い外部キーが 1 つでも
    /// あると DB 全体で断られ、無関係な同期まで巻き戻す。子の表ごとなら断られるのはその子の表だけなので、同期の前から断られる子の表を
    /// 比べる対象から外す。その子の表のほかの外部キーは、参照先に使えるキーがあるかだけを前後で比べ（<see cref="SqliteForeignKeyTargets"/>）、
    /// 使えるキーの無い外部キーが増えたら失敗にする。行の新しい違反は拾わない（検査そのものが断られるため。docs の割り切り）。
    /// </para>
    /// </remarks>
    private static async Task<SchemaSyncResult> ExecuteInTransactionAsync(
        SqliteConnection conn,
        DbConnectionSettings settings,
        string script,
        SchemaSyncResult result,
        CancellationToken ct
    )
    {
        await using var tran = (SqliteTransaction)
            await conn.BeginTransactionAsync(ct).ConfigureAwait(false);

        try
        {
            // 同期前の状態（既存の外部キー違反・検査できない子の表・壊れたビュー）を控える
            var (violationsBefore, uncheckableBefore) = await CountForeignKeyViolationsAsync(
                    conn,
                    tran,
                    settings.CommandTimeoutSeconds,
                    uncheckableBefore: null,
                    ct
                )
                .ConfigureAwait(false);
            var withoutKeyBefore = SqliteForeignKeyTargets.CollectWithoutKey(
                conn,
                tran,
                uncheckableBefore.Keys,
                settings.CommandTimeoutSeconds
            );
            var brokenViewsBefore = await CollectBrokenViewsAsync(
                    conn,
                    tran,
                    settings.CommandTimeoutSeconds,
                    ct
                )
                .ConfigureAwait(false);
            var brokenTriggersBefore = SqliteTriggers.CollectBroken(
                conn,
                tran,
                settings.CommandTimeoutSeconds
            );

            // スクリプト本文（複数文）を 1 コマンドで実行し、結果を最後まで読み切る（断られた文の後ろを黙って飛ばさない＝SqliteScripts）
            await using (
                var cmd = DbCommands.Create(conn, script, settings.CommandTimeoutSeconds, tran)
            )
            {
                await SqliteScripts.RunToEndAsync(cmd, ct).ConfigureAwait(false);
            }

            // FK 整合性を実検査する（同期で違反が増えた (子表, 親表) があれば安全側にロールバックする）
            var (violationsAfter, uncheckableAfter) = await CountForeignKeyViolationsAsync(
                    conn,
                    tran,
                    settings.CommandTimeoutSeconds,
                    uncheckableBefore,
                    ct
                )
                .ConfigureAwait(false);

            // 同期前に検査できた子の表の検査が断られたらロールバックする（SQLite の文は、断られた子の表を言わないことがある）
            if (uncheckableAfter.Count > 0)
            {
                await DbTransactions.RollbackQuietlyAsync(tran).ConfigureAwait(false);
                result.Error = string.Format(
                    QuickER.Provider.Resources.Strings.Sync_Error_SqliteForeignKeyUncheckable,
                    string.Join(
                        ", ",
                        uncheckableAfter
                            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
                            .Select(entry => $"{entry.Key} ({entry.Value})")
                    )
                );
                result.Batches.Add(new SchemaSyncBatchResult(1, script, false, result.Error));
                return result;
            }

            var violatingTables = violationsAfter
                .Where(entry => entry.Value > violationsBefore.GetValueOrDefault(entry.Key))
                .Select(entry => entry.Key.Table)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (violatingTables.Count > 0)
            {
                // 結果は「FK 違反」で確定しており、後始末の失敗・キャンセルでこの報告を壊さない
                await DbTransactions.RollbackQuietlyAsync(tran).ConfigureAwait(false);
                result.Error = string.Format(
                    QuickER.Provider.Resources.Strings.Sync_Error_SqliteForeignKeyViolation,
                    string.Join(", ", violatingTables)
                );
                result.Batches.Add(new SchemaSyncBatchResult(1, script, false, result.Error));
                return result;
            }

            // 前から検査が断られる子の表は、参照先に使えるキーの無い外部キーが増えていれば（参照先のキーを外した・キーの無い列への
            // 外部キーを足した）ロールバックする
            var withoutKey = SqliteForeignKeyTargets
                .CollectWithoutKey(
                    conn,
                    tran,
                    uncheckableBefore.Keys,
                    settings.CommandTimeoutSeconds
                )
                .Where(foreignKey => !withoutKeyBefore.Contains(foreignKey))
                .Order(StringComparer.Ordinal)
                .ToList();

            if (withoutKey.Count > 0)
            {
                await DbTransactions.RollbackQuietlyAsync(tran).ConfigureAwait(false);
                result.Error = string.Format(
                    QuickER.Provider.Resources.Strings.Sync_Error_SqliteForeignKeyWithoutKey,
                    string.Join(", ", withoutKey)
                );
                result.Batches.Add(new SchemaSyncBatchResult(1, script, false, result.Error));
                return result;
            }

            // 作り直しで壊れたビュー（消した列を参照するもの等）があればロールバックする
            var newlyBrokenViews = (
                await CollectBrokenViewsAsync(conn, tran, settings.CommandTimeoutSeconds, ct)
                    .ConfigureAwait(false)
            )
                .Where(view => !brokenViewsBefore.Contains(view))
                .ToList();

            if (newlyBrokenViews.Count > 0)
            {
                await DbTransactions.RollbackQuietlyAsync(tran).ConfigureAwait(false);
                result.Error = string.Format(
                    QuickER.Provider.Resources.Strings.Sync_Error_SqliteBrokenView,
                    string.Join(", ", newlyBrokenViews)
                );
                result.Batches.Add(new SchemaSyncBatchResult(1, script, false, result.Error));
                return result;
            }

            // 作り直しで発火できなくなったトリガー（消した列・表を参照するもの等。作り直しはトリガーの本文を検証しない）があればロールバックする
            var newlyBrokenTriggers = SqliteTriggers
                .CollectBroken(conn, tran, settings.CommandTimeoutSeconds)
                .Where(trigger => !brokenTriggersBefore.Contains(trigger))
                .Order(StringComparer.Ordinal)
                .ToList();

            if (newlyBrokenTriggers.Count > 0)
            {
                await DbTransactions.RollbackQuietlyAsync(tran).ConfigureAwait(false);
                result.Error = string.Format(
                    QuickER.Provider.Resources.Strings.Sync_Error_SqliteBrokenTrigger,
                    string.Join(", ", newlyBrokenTriggers)
                );
                result.Batches.Add(new SchemaSyncBatchResult(1, script, false, result.Error));
                return result;
            }

            await tran.CommitAsync(ct).ConfigureAwait(false);
            result.Committed = true;
            result.Batches.Add(new SchemaSyncBatchResult(1, script, true, null));
        }
        catch (Exception ex)
        {
            // ロールバック済みである旨は方言差があるため、表示側の見出しではなくエラー本文へ含める
            result.Error = string.Format(
                QuickER.Provider.Resources.Strings.Sync_Error_RolledBack,
                ex.Message
            );

            // 後始末の作法（完了済みなら no-op・失敗は握りつぶし・キャンセル不可）は共有ヘルパーに集約
            await DbTransactions.RollbackQuietlyAsync(tran).ConfigureAwait(false);

            result.Batches.Add(new SchemaSyncBatchResult(1, script, false, ex.Message));
        }

        return result;
    }

    /// <summary>トランザクションの外で PRAGMA を実行する</summary>
    private static async Task ExecutePragmaAsync(
        SqliteConnection conn,
        string pragma,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        await using var cmd = DbCommands.Create(conn, pragma, commandTimeoutSeconds);
        await SqliteScripts.RunToEndAsync(cmd, ct).ConfigureAwait(false);
    }

    /// <summary>読み込めない（壊れた）ビューの名前を集める</summary>
    /// <remarks>
    /// SQLite はビューを作るときにも参照先を検証しないため、壊れたビューは既存の DB にもあり得る。
    /// 判定の文は計画のビューの判定と共有する（<see cref="SqliteViews"/>）。
    /// </remarks>
    private static async Task<HashSet<string>> CollectBrokenViewsAsync(
        SqliteConnection conn,
        SqliteTransaction tran,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        var views = new List<string>();

        await using (
            var list = DbCommands.Create(conn, SqliteViews.ListSql, commandTimeoutSeconds, tran)
        )
        await using (var reader = await list.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                views.Add(reader.GetString(0));
            }
        }

        var broken = new HashSet<string>(StringComparer.Ordinal);

        foreach (var view in views)
        {
            try
            {
                await using var probe = DbCommands.Create(
                    conn,
                    SqliteViews.ReadProbeSql(view),
                    commandTimeoutSeconds,
                    tran
                );
                await using var reader = await probe.ExecuteReaderAsync(ct).ConfigureAwait(false);
            }
            catch (SqliteException)
            {
                broken.Add(view);
            }
        }

        return broken;
    }

    /// <summary>子の表ごとの <c>PRAGMA foreign_key_check(表)</c> の違反を (子表, 親表) ごとに数える</summary>
    /// <param name="conn">接続</param>
    /// <param name="tran">トランザクション</param>
    /// <param name="commandTimeoutSeconds">コマンドのタイムアウトの秒数</param>
    /// <param name="uncheckableBefore">同期前に検査が断られた子の表（同期前の検査では <see langword="null"/>）</param>
    /// <param name="ct">取り消し</param>
    /// <returns>違反の件数と、検査が断られた子の表（値は SQLite のエラーの文）</returns>
    /// <remarks>
    /// <para>
    /// 子の表は main の普通の表（<c>pragma_table_list</c> の <c>table</c>。仮想表・付属表は外部キーを持たない）。DB の定義の問題で断られた
    /// 子の表は数えずに返し（<see cref="IsUncheckable"/>）、ほかの理由の <see cref="SqliteException"/> は投げる。同期後の検査は、同期前に
    /// 断られた子の表を流さない（返すのは、同期で検査できなくなった子の表。同期で作った表を含む）。
    /// </para>
    /// <para>
    /// 比べる対象から外す断りは、子の表が親の列が一意でない・無い外部キー（SQLite の「foreign key mismatch」）を持つときと、親のキーが
    /// DB の外で登録した照合順序を使う外部キー（実行器の接続はその照合順序を持たない＝「no such collation sequence」）を持つときのもの。
    /// 断られた文はトランザクションを終わらせないので、同期前の検査の後もスクリプトを流せる。
    /// </para>
    /// </remarks>
    private static async Task<(
        Dictionary<(string Table, string Parent), int> Counts,
        Dictionary<string, string> Uncheckable
    )> CountForeignKeyViolationsAsync(
        SqliteConnection conn,
        SqliteTransaction tran,
        int commandTimeoutSeconds,
        IReadOnlyDictionary<string, string>? uncheckableBefore,
        CancellationToken ct
    )
    {
        var counts = new Dictionary<(string Table, string Parent), int>(
            ForeignKeyViolationKeyComparer.Instance
        );
        var uncheckable = new Dictionary<string, string>(SqliteIdentifier.NameComparer);
        var tables = new List<string>();

        await using (
            var list = DbCommands.Create(
                conn,
                "SELECT name FROM pragma_table_list WHERE schema = 'main' AND type = 'table' ORDER BY name;",
                commandTimeoutSeconds,
                tran
            )
        )
        await using (var reader = await list.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                tables.Add(reader.GetString(0));
            }
        }

        foreach (var table in tables)
        {
            if (uncheckableBefore?.ContainsKey(table) == true)
            {
                continue;
            }

            try
            {
                await CountTableViolationsAsync(
                        conn,
                        tran,
                        table,
                        commandTimeoutSeconds,
                        counts,
                        ct
                    )
                    .ConfigureAwait(false);
            }
            catch (SqliteException ex) when (IsUncheckable(ex))
            {
                uncheckable.Add(table, ex.Message);
            }
        }

        return (counts, uncheckable);
    }

    /// <summary>
    /// 外部キーの検査が DB の定義の問題で断られたか（親の列の食い違い <see cref="IsForeignKeyMismatch"/> か、親のキーの照合順序が
    /// 接続に無い＝拡張のエラーコードが SQLITE_ERROR_MISSING_COLLSEQ）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 検査できない子の表と数えるのは、この 2 つの理由で断られた子の表だけ。どちらも DB の定義と接続で決まり、同期の前に断られた
    /// 子の表は同期の後も同じ理由で断られる。ロック待ち（busy）・取り消し（interrupt）など、ほかの理由で一度だけ失敗した表を外すと、
    /// その表に同期が作った新しい違反を見逃してコミットするので、ほかの理由の例外は投げ直して巻き戻す。
    /// </para>
    /// <para>
    /// アプリが登録した照合順序は DB のファイルに無く、実行器の接続は持たない。親のキー（主キー・一意制約・一意の索引）がその照合順序を
    /// 使う外部キーの子の表を検査すると、SQLite は親のキーの索引を引く段で断る。照合順序の断りは専用の拡張のエラーコードで見分ける。
    /// </para>
    /// </remarks>
    private static bool IsUncheckable(SqliteException ex) =>
        IsForeignKeyMismatch(ex) || ex.SqliteExtendedErrorCode == SqliteErrorMissingCollSeq;

    /// <summary>
    /// 外部キーの検査が親の列の食い違いで断られたか（SQLite のエラーコードが SQLITE_ERROR で、エラー文が「foreign key mismatch」を含む）
    /// </summary>
    /// <remarks>
    /// SQLite はこの断りに専用のエラーコードを持たない（SQLITE_ERROR と文だけ）ので、文の語で見分ける。
    /// </remarks>
    private static bool IsForeignKeyMismatch(SqliteException ex) =>
        ex.SqliteErrorCode == SqliteErrorCodeError
        && ex.Message.Contains("foreign key mismatch", StringComparison.Ordinal);

    /// <summary>SQLite の一般のエラーのコード（SQLITE_ERROR）</summary>
    private const int SqliteErrorCodeError = 1;

    /// <summary>照合順序が接続に無いときの拡張のエラーコード（SQLITE_ERROR_MISSING_COLLSEQ＝SQLITE_ERROR | (1 &lt;&lt; 8)）</summary>
    private const int SqliteErrorMissingCollSeq = 257;

    /// <summary>1 つの子の表の <c>PRAGMA foreign_key_check(表)</c> の違反を (子表, 親表) ごとに足す</summary>
    private static async Task CountTableViolationsAsync(
        SqliteConnection conn,
        SqliteTransaction tran,
        string table,
        int commandTimeoutSeconds,
        Dictionary<(string Table, string Parent), int> counts,
        CancellationToken ct
    )
    {
        await using var cmd = DbCommands.Create(
            conn,
            $"PRAGMA foreign_key_check({SqliteIdentifier.QuoteSimple(table)});",
            commandTimeoutSeconds,
            tran
        );
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            // foreign_key_check の列は table / rowid / parent / fkid。先頭が違反のあった子テーブル名
            if (reader.IsDBNull(0))
            {
                continue;
            }

            var key = (
                reader.GetString(0),
                reader.IsDBNull(2) ? string.Empty : reader.GetString(2)
            );
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }
    }

    /// <summary>(子表, 親表) の組を大文字小文字を無視して比べる（SQLite の表名の比較に合わせる）</summary>
    private sealed class ForeignKeyViolationKeyComparer
        : IEqualityComparer<(string Table, string Parent)>
    {
        public static readonly ForeignKeyViolationKeyComparer Instance = new();

        public bool Equals((string Table, string Parent) x, (string Table, string Parent) y) =>
            StringComparer.OrdinalIgnoreCase.Equals(x.Table, y.Table)
            && StringComparer.OrdinalIgnoreCase.Equals(x.Parent, y.Parent);

        public int GetHashCode((string Table, string Parent) obj) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Table),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Parent)
            );
    }
}
