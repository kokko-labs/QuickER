using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Oracle.ManagedDataAccess.Client;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Provider.Oracle;

/// <summary>Oracle のテーブル定義を取得し <see cref="Entity"/> / <see cref="Relationship"/> へ変換するインポーター</summary>
/// <remarks>
/// <para>
/// 接続ユーザーの自スキーマ（<c>user_*</c> ビュー）のみを対象とする。
/// <c>user_tables</c> / <c>user_tab_cols</c> / <c>user_constraints</c> / <c>user_cons_columns</c> /
/// <c>user_tab_comments</c> / <c>user_col_comments</c> を用い、複合主キーは順序を保持する。
/// </para>
/// <para>
/// 取り込むのは ENABLE 済みの制約だけで、DISABLE された制約は除外したことを警告で告げる
/// （無効な制約は何も強制しないので、取り込むと図が DB に無い保証を宣言することになる）。
/// 仮想列は <see cref="Column.IsComputed"/> を立てて取り込む（式は意味モデルに載らないので警告で告げる）。
/// </para>
/// <para>
/// 参照先列集合が主キーまたは一意制約と一致する場合は 1 対 1、それ以外は 1 対多と判定する
/// （PostgreSQL 版と同一の意味論）。参照アクションは <c>user_constraints.delete_rule</c> を用い、
/// Oracle に <c>ON UPDATE</c> は存在しないため <see cref="Relationship.OnUpdate"/> は常に
/// <see cref="ForeignKeyReferentialAction.NoAction"/> で取り込む。
/// </para>
/// </remarks>
public class OracleSchemaImporter : ISchemaImporter
{
    /// <summary>接続文字列で接続を開きスキーマを取得する（<see cref="ISchemaImporter"/> 実装・CLI scaffold 用）</summary>
    public async Task<SchemaImportResult> ImportAsync(
        string connectionString,
        string? tableSchema,
        int commandTimeoutSeconds,
        CancellationToken cancellationToken = default
    )
    {
        await using var conn = new OracleConnection(connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
        return await ImportAsync(conn, cancellationToken, commandTimeoutSeconds)
            .ConfigureAwait(false);
    }

    /// <summary>既に開かれた接続でスキーマを取得する（テストや接続再利用向け）</summary>
    /// <remarks>テーブル→カラム→主キー→説明→外部キーの順に段階的に補完していく。</remarks>
    /// <param name="conn">既に開かれた接続</param>
    /// <param name="ct">キャンセルトークン</param>
    /// <param name="commandTimeoutSeconds">
    /// カタログ照会 1 本ごとの実行タイムアウト（秒）。既定値付きで <paramref name="ct"/> の後ろに置くのは、
    /// 既存の位置指定呼び出し（統合テストの <c>ImportAsync(conn, ct)</c>）を壊さないため
    /// </param>
    public async Task<SchemaImportResult> ImportAsync(
        OracleConnection conn,
        CancellationToken ct = default,
        int commandTimeoutSeconds = DbCommands.DefaultTimeoutSeconds
    )
    {
        var warnings = new List<SchemaImportWarning>();
        // 名前に . を含むため取り込まなかったテーブル（そのテーブルを参照する外部キーを名指しするため）
        var excludedTables = new HashSet<string>(StringComparer.Ordinal);
        var tables = await LoadTablesAsync(
                conn,
                commandTimeoutSeconds,
                warnings,
                excludedTables,
                ct
            )
            .ConfigureAwait(false);
        await LoadExcludedObjectsAsync(conn, commandTimeoutSeconds, warnings, ct)
            .ConfigureAwait(false);
        await LoadColumnsAsync(conn, tables, warnings, commandTimeoutSeconds, ct)
            .ConfigureAwait(false);
        var primaryKeyNames = await LoadPrimaryKeysAsync(conn, tables, commandTimeoutSeconds, ct)
            .ConfigureAwait(false);
        await LoadDescriptionsAsync(conn, tables, commandTimeoutSeconds, ct).ConfigureAwait(false);
        // 一意制約は FK の 1 対 1 判定の材料になるため、外部キーより先にモデルへ載せる
        await LoadUniqueConstraintsAsync(conn, tables, commandTimeoutSeconds, ct)
            .ConfigureAwait(false);
        var bindings = new List<SchemaForeignKeyBinding>();
        var rels = await LoadForeignKeysAsync(
                conn,
                tables,
                excludedTables,
                bindings,
                commandTimeoutSeconds,
                warnings,
                ct
            )
            .ConfigureAwait(false);
        await LoadOutOfScopeForeignKeysAsync(conn, tables, commandTimeoutSeconds, warnings, ct)
            .ConfigureAwait(false);
        await LoadDisabledConstraintsAsync(conn, tables, commandTimeoutSeconds, warnings, ct)
            .ConfigureAwait(false);
        var unmodeledConstraints = await LoadUnmodeledConstraintsAsync(
                conn,
                tables,
                commandTimeoutSeconds,
                ct
            )
            .ConfigureAwait(false);
        var defaults = await LoadColumnAttributesAsync(
                conn,
                tables,
                commandTimeoutSeconds,
                warnings,
                ct
            )
            .ConfigureAwait(false);

        // 列が 1 本も取れなかったテーブルは DDL を生成できないため、黙って通さず名指しで告げる
        warnings.AddRange(
            tables
                .Values.Where(entry => entry.Entity.Columns.Count == 0)
                .Select(entry => new SchemaImportWarning(
                    SchemaImportWarningKind.TableColumnsUnavailable,
                    entry.Entity.TableName
                ))
        );

        // DDL へ出せない型表記は、後で DDL / 同期を叩いた瞬間に図全体を止める。取込完了時に名指しする
        warnings.AddRange(
            SchemaImportWarnings.DetectUnemittableColumnTypes(
                tables.Values.Select(entry => entry.Entity),
                OracleProvider.ProviderName
            )
        );

        // 前後に空白のある DB の名前は、図では空白を除いた名前になる。取込完了時に名指しする
        warnings.AddRange(SchemaImportWarnings.DetectTrimmedNames(tables.Values));

        // データベースにだけある物は、図の取込が終わった後に読む（読めなくても取込は成功にする）
        var databaseObjects = await DatabaseObjectCollector
            .ReadAsync(
                tables,
                objects =>
                {
                    objects.AddDefaults(defaults);
                    objects.AddUnmodeledConstraints(unmodeledConstraints);
                    return OracleDatabaseObjectReader.ReadAsync(
                        conn,
                        objects,
                        commandTimeoutSeconds,
                        ct
                    );
                },
                warnings,
                ct
            )
            .ConfigureAwait(false);

        return new SchemaImportResult
        {
            Entities = tables.Values.Select(t => t.Entity).ToList(),
            Relationships = rels,
            Warnings = warnings,
            ColumnDefaults = defaults,
            PrimaryKeyNames = primaryKeyNames,
            DatabaseObjects = databaseObjects,
            AutoIncrementColumns = [],
            ForeignKeyBindings = bindings,
            UnmodeledConstraints = unmodeledConstraints,
        };
    }

    // ---------------- 内部実装 ----------------

    /// <summary>自スキーマの通常テーブル一覧を取得するクエリ</summary>
    /// <remarks>
    /// <para>
    /// USER_ ビューは所有オブジェクトのみを返すため、ALL_ ビューと違い owner での絞り込みが不要。
    /// ユーザー定義テーブルに限定するため、ごみ箱の <c>BIN$...</c>（<c>dropped = 'YES'</c>）・
    /// ドメインインデックス等の二次オブジェクト（<c>secondary = 'Y'</c>）・ネステッドテーブル・
    /// IOT オーバーフローセグメント（<c>SYS_IOT_OVER_...</c>）は除外する。
    /// </para>
    /// <para>
    /// 一時表（<c>temporary = 'Y'</c>）・マテリアライズドビューのコンテナ表・マテリアライズドビューのログ表
    /// （<c>MLOG$_…</c>＝<c>user_mview_logs.log_table</c>）も除外する。
    /// どれも <c>user_tables</c> には通常テーブルとして現れるが、実体はセッション作業域・ビューの結果・
    /// ビューの更新のための変更記録で、ER 図のエンティティではない（「ビューは取り込まない」という取込範囲の宣言に実装を合わせる）。
    /// 外部テーブル（<c>user_external_tables</c>）も、データが DB の外にあり DDL・同期で作り直せないため除外する。
    /// 一時表・外部テーブル（と、ビュー・マテリアライズドビュー本体）は <see cref="ExcludedObjectsSql"/> が名指しして告げ、
    /// コンテナ表と MV ログ表は DB の内部のものとして告げない。
    /// </para>
    /// <para>
    /// 2 列目の <c>partitioned</c> はパーティション表かどうか（<c>'YES'</c> / <c>'NO'</c>）。パーティション定義は
    /// 意味モデルに無いので、取り込んだうえで <see cref="SchemaImportWarningKind.PartitionDefinitionLost"/> で告げる。
    /// </para>
    /// </remarks>
    private const string TablesSql =
        @"SELECT table_name, partitioned FROM user_tables
WHERE dropped = 'NO'
  AND secondary = 'N'
  AND nested = 'NO'
  AND temporary = 'N'
  AND (iot_type IS NULL OR iot_type = 'IOT')
  AND table_name NOT IN (SELECT mview_name FROM user_mviews)
  AND table_name NOT IN (SELECT log_table FROM user_mview_logs)
  AND table_name NOT IN (SELECT table_name FROM user_external_tables)
-- NLSSORT の BINARY 指定は、セッションの NLS_SORT 次第で DUP と 小文字の dup の順序が変わるため
-- （衝突時にどちらを採るかを決定的にする）
ORDER BY NLSSORT(table_name, 'NLS_SORT=BINARY')";

    /// <summary>自スキーマの取り込まないオブジェクト（ビュー・MV・外部テーブル・一時表）を名指しするクエリ</summary>
    /// <remarks>取込の対象（<see cref="TablesSql"/>）は変えず、告げるためだけに読む。</remarks>
    private const string ExcludedObjectsSql =
        @"SELECT name, kind FROM (
    SELECT view_name AS name, 'view' AS kind FROM user_views
    UNION ALL SELECT mview_name, 'mview' FROM user_mviews
    UNION ALL SELECT table_name, 'external' FROM user_external_tables
    UNION ALL SELECT table_name, 'temporary' FROM user_tables WHERE temporary = 'Y' AND dropped = 'NO'
)
ORDER BY NLSSORT(name, 'NLS_SORT=BINARY')";

    /// <summary>図が持たない列の属性（既定値・自動採番）を名指しするクエリ</summary>
    /// <remarks>
    /// 取込の列の読み込みは変えず、告げるためだけに読む。<c>data_default</c> は LONG 型で WHERE に書けないので、
    /// 既定値の有無は <c>default_length</c> で絞る。IDENTITY 列は <c>user_tab_identity_cols</c> の
    /// <c>generation_type</c>（<c>ALWAYS</c> / <c>BY DEFAULT</c>）で見分け、ON NULL は <c>default_on_null</c> から読む。
    /// </remarks>
    private const string ColumnAttributesSql =
        @"SELECT c.table_name, c.column_name, c.data_default, c.virtual_column, i.generation_type,
       c.default_on_null
FROM user_tab_cols c
LEFT JOIN user_tab_identity_cols i ON i.table_name = c.table_name AND i.column_name = c.column_name
WHERE c.user_generated = 'YES'
  AND (c.default_length > 0 OR i.generation_type IS NOT NULL)
ORDER BY NLSSORT(c.table_name, 'NLS_SORT=BINARY'), c.column_id";

    /// <summary>自スキーマ全テーブルのカラム定義を序数順に取得するクエリ</summary>
    /// <remarks>
    /// <para>
    /// <c>char_length</c> は CHAR / VARCHAR2 / NCHAR / NVARCHAR2 系のみ有効な文字数であり、
    /// <c>RAW</c> 等のバイト列型では常に 0 になる。バイト長が必要な型のために <c>data_length</c> も取得する。
    /// </para>
    /// <para>
    /// <c>char_used</c> は長さの単位（<c>'B'</c>=バイト / <c>'C'</c>=文字）。<c>VARCHAR2(50 CHAR)</c> と
    /// <c>VARCHAR2(50)</c> はマルチバイト文字セットでは別物なので、単位語まで含めて持ち帰る。
    /// </para>
    /// <para>
    /// 仮想列（<c>virtual_column = 'YES'</c>）を判別するため <c>user_tab_columns</c> ではなく
    /// <c>user_tab_cols</c> を引き、<b>利用者が作った列</b>（<c>user_generated = 'YES'</c>）に絞る。
    /// 除きたいのは関数インデックスがテーブルへ足すシステム生成列（<c>SYS_NC…$</c>）だけで、
    /// それらは <c>user_generated = 'NO'</c> になる（実 Oracle 23 で確認）。
    /// </para>
    /// <para>
    /// <b><c>hidden_column = 'NO'</c> で絞ってはいけない。</b>利用者が <c>INVISIBLE</c> にした列も
    /// <c>hidden_column = 'YES'</c> になるため、意図して隠した列が図から丸ごと落ちる
    /// （実測: <c>INVISIBLE</c> 列は <c>hidden_column='YES'</c> かつ <c>user_generated='YES'</c>・
    /// <c>SYS_NC…$</c> は <c>hidden_column='YES'</c> かつ <c>user_generated='NO'</c>）。
    /// なお <c>user_tab_columns</c> は隠し列を除くビューではなく、<c>INVISIBLE</c> 列も返す
    /// （返さないのは <c>SYS_NC…$</c> のほう）。
    /// </para>
    /// <para>
    /// <c>INVISIBLE</c> 列の <c>column_id</c> は <c>NULL</c> になるため、<c>ORDER BY column_id</c>
    /// では可視列の後ろへ並ぶ（Oracle の昇順は NULLS LAST・実測）。図でも末尾の列になる。
    /// <c>column_id</c> が同じ（<c>NULL</c> どうしの）<c>INVISIBLE</c> 列は、第 2 キーの
    /// <c>internal_column_id</c>（列を作った順）で決定的に並ぶ。
    /// </para>
    /// <para>
    /// 仮想列の式は <c>data_default</c>（LONG 型）。ODP.NET は既定（<c>InitialLONGFetchSize = 0</c>）では
    /// LONG を取得しないため、呼び出し側でフェッチサイズを設定する。
    /// </para>
    /// </remarks>
    private const string ColumnsSql =
        @"SELECT table_name, column_name, data_type, data_precision, data_scale, char_length, nullable, column_id, data_length, char_used, virtual_column, data_default
FROM user_tab_cols
WHERE user_generated = 'YES'
ORDER BY table_name, column_id, internal_column_id";

    /// <summary>主キー制約の構成列を序数順に取得するクエリ</summary>
    /// <remarks>
    /// <c>status = 'ENABLED'</c> で絞るのは、DISABLE された制約は実際には一意性も参照整合性も強制されず、
    /// 図へ取り込むと「DB には無い保証」を宣言してしまうため（ENABLE 済みの制約だけが実在する制約）。
    /// PK / UNIQUE / FK の 3 クエリで同じ規則を用いる。
    /// </remarks>
    private const string PrimaryKeysSql =
        @"SELECT cc.table_name, cc.column_name, cc.position, c.constraint_name
FROM user_constraints c
JOIN user_cons_columns cc ON c.constraint_name = cc.constraint_name
WHERE c.constraint_type = 'P' AND c.status = 'ENABLED'
ORDER BY cc.table_name, cc.position";

    /// <summary>UNIQUE 制約の構成列を宣言順に取得するクエリ（モデルの一意制約・1 対 1 判定に用いる）</summary>
    /// <remarks>
    /// <c>constraint_type = 'U'</c> の真の UNIQUE 制約のみを対象とする（<c>CREATE UNIQUE INDEX</c> による
    /// 素の一意インデックスは user_constraints に現れないため自然に除外される）。position が宣言順を表す。
    /// </remarks>
    private const string UniqueConstraintSql =
        @"SELECT cc.table_name, cc.constraint_name, cc.column_name, cc.position
FROM user_constraints c
JOIN user_cons_columns cc ON c.constraint_name = cc.constraint_name
WHERE c.constraint_type = 'U' AND c.status = 'ENABLED'
ORDER BY cc.table_name, cc.constraint_name, cc.position";

    /// <summary>外部キーの親子テーブル・列・削除アクションを取得するクエリ</summary>
    /// <remarks>
    /// <c>delete_rule</c> は CASCADE / SET NULL / NO ACTION を表す。
    /// 子側は <c>user_cons_columns</c>、親側は参照先制約 <c>r_constraint_name</c> の構成列を position で突き合わせる。
    /// <c>ref_type</c>・<c>ref_constraint</c> は外部キーが結び付いた親のキー（主キー <c>P</c> か一意制約 <c>U</c> とその名前）で、
    /// 同期の計画がキーを外す文が断られるかを判定する事実（<see cref="SchemaForeignKeyBinding"/>）になる。
    /// <c>status = 'ENABLED'</c> の理由は <see cref="PrimaryKeysSql"/> と同じ。
    /// </remarks>
    private const string ForeignKeysSql =
        @"SELECT
    c.constraint_name AS fk_name,
    cc.table_name AS child_table,
    cc.column_name AS child_column,
    rc.table_name AS ref_table,
    rcc.column_name AS ref_column,
    cc.position AS ordinal,
    c.delete_rule AS delete_rule,
    rc.constraint_type AS ref_type,
    rc.constraint_name AS ref_constraint
FROM user_constraints c
JOIN user_cons_columns cc ON c.constraint_name = cc.constraint_name
JOIN user_constraints rc ON c.r_constraint_name = rc.constraint_name AND c.r_owner = rc.owner
JOIN user_cons_columns rcc ON rc.constraint_name = rcc.constraint_name AND cc.position = rcc.position
WHERE c.constraint_type = 'R' AND c.status = 'ENABLED'
ORDER BY c.constraint_name, cc.position";

    /// <summary>取込範囲（接続ユーザーの自スキーマ）の外を参照する外部キーを列挙するクエリ</summary>
    /// <remarks>
    /// <see cref="ForeignKeysSql"/> は親側を <c>user_constraints</c>（＝自スキーマ）へ内部結合しているため、
    /// 他スキーマを参照する FK は結果から自然に消える。消えること自体は正しい（参照先テーブルが図に無い）が、
    /// 従来は無告知だったので、ここで拾って警告に載せる。<c>USER_</c> ビューの <c>owner</c> は常に接続ユーザー
    /// なので、<c>r_owner &lt;&gt; owner</c> がそのまま「範囲外への参照」を意味する。
    /// </remarks>
    private const string OutOfScopeForeignKeysSql =
        @"SELECT c.constraint_name, c.table_name, c.r_owner
FROM user_constraints c
WHERE c.constraint_type = 'R' AND c.status = 'ENABLED' AND c.r_owner <> c.owner
ORDER BY c.constraint_name";

    /// <summary>DISABLE された制約（PK / UNIQUE / FK）を、告知のためだけに列挙するクエリ</summary>
    /// <remarks>
    /// <see cref="PrimaryKeysSql"/> / <see cref="UniqueConstraintSql"/> / <see cref="ForeignKeysSql"/>
    /// は <c>status = 'ENABLED'</c> で無効な制約をそもそも除外しているだけで、除外した制約名を
    /// 名指しできない。ここでは <c>user_constraints.table_name</c> だけで済む軽いクエリで、
    /// 除外した制約を漏れなく告知する（既存の 3 クエリの意味は変えない）。
    /// </remarks>
    private const string DisabledConstraintsSql =
        @"SELECT table_name, constraint_name, constraint_type
FROM user_constraints
WHERE constraint_type IN ('P', 'U', 'R') AND status = 'DISABLED'
ORDER BY constraint_name";

    /// <summary>
    /// 図に入らず、キー・列・表の文を断らせる制約を列挙するクエリ（自スキーマの DISABLE された制約と、ほかのスキーマの表が持つ自スキーマの
    /// 表への外部キー。制約の列 1 本ごとに 1 行）
    /// </summary>
    /// <remarks>
    /// ほかのスキーマの外部キーは、有効か無効かに依らず断らせる。その表への権限の無い利用者には <c>all_constraints</c> に出ない。
    /// 参照先が自スキーマの外なら、参照先の表と列は NULL。
    /// </remarks>
    private const string UnmodeledConstraintsSql =
        @"SELECT NULL AS owner, c.table_name, c.constraint_name, c.constraint_type, cc.column_name,
    rc.table_name AS ref_table, rcc.column_name AS ref_column, cc.position
FROM user_constraints c
JOIN user_cons_columns cc ON cc.constraint_name = c.constraint_name
LEFT JOIN user_constraints rc ON rc.constraint_name = c.r_constraint_name AND rc.owner = c.r_owner
LEFT JOIN user_cons_columns rcc ON rcc.constraint_name = rc.constraint_name AND rcc.position = cc.position
WHERE c.constraint_type IN ('P', 'U', 'R') AND c.status = 'DISABLED'
UNION ALL
SELECT c.owner, c.table_name, c.constraint_name, c.constraint_type, cc.column_name,
    rc.table_name, rcc.column_name, cc.position
FROM all_constraints c
JOIN all_cons_columns cc ON cc.owner = c.owner AND cc.constraint_name = c.constraint_name
JOIN user_constraints rc ON rc.constraint_name = c.r_constraint_name AND rc.owner = c.r_owner
JOIN user_cons_columns rcc ON rcc.constraint_name = rc.constraint_name AND rcc.position = cc.position
WHERE c.constraint_type = 'R' AND c.owner <> USER AND c.r_owner = USER
ORDER BY 1, 2, 3, 8";

    /// <summary>テーブルコメントを取得するクエリ</summary>
    /// <remarks>COMMENT ON TABLE 未設定のテーブルは comments が NULL になるため、ここで除外する。</remarks>
    private const string TableCommentsSql =
        "SELECT table_name, comments FROM user_tab_comments WHERE comments IS NOT NULL";

    /// <summary>カラムコメントを取得するクエリ</summary>
    /// <remarks>COMMENT ON COLUMN 未設定の列は comments が NULL になるため、ここで除外する。</remarks>
    private const string ColumnCommentsSql =
        "SELECT table_name, column_name, comments FROM user_col_comments WHERE comments IS NOT NULL";

    /// <summary>テーブル一覧を読み込み、テーブル名をキーとするエントリ辞書を構築する</summary>
    /// <remarks>
    /// 辞書は 5 方言共通の大文字小文字非依存だが、Oracle は引用識別子で <c>"dup"</c> と <c>DUP</c> を
    /// 共存させられる。黙って上書きすると 1 エンティティへ潰れて両テーブルの列が混ざるため、
    /// 後着（<c>table_name</c> 昇順で後ろ）を取り込まず警告として告げる。
    /// </remarks>
    private static async Task<Dictionary<string, SchemaTableEntry>> LoadTablesAsync(
        OracleConnection conn,
        int commandTimeoutSeconds,
        List<SchemaImportWarning> warnings,
        HashSet<string> excludedTables,
        CancellationToken ct
    )
    {
        var dict = new Dictionary<string, SchemaTableEntry>(SchemaTableEntry.KeyComparer);
        await using var cmd = DbCommands.Create(conn, TablesSql, commandTimeoutSeconds);
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var name = reader.GetString(0);

            // 名前に . を含むテーブルは、図に入れる名前が別のテーブルとして読まれるので取り込まない（衝突の判定より先に見る）。
            // 取込は自スキーマの素の名前だけを返すので、同期の制約名の逆引き（表名だけで user_constraints を引く）へ
            // スキーマで修飾された名前が届く経路も、ここで塞がれる
            if (SchemaImportTableNames.ExcludeIfNotRoundTrip(name, null, name, warnings))
            {
                excludedTables.Add(name);
                continue;
            }

            if (dict.TryGetValue(name, out var existing))
            {
                warnings.Add(
                    new SchemaImportWarning(
                        SchemaImportWarningKind.TableNameCollision,
                        name,
                        name,
                        existing.Entity.TableName
                    )
                );
                continue;
            }

            dict[name] = new SchemaTableEntry
            {
                Key = name,
                Entity = new Entity { TableName = name, Columns = new List<Column>() },
            };

            // パーティション表は列・制約の宣言を持ち帰れるが、パーティション定義は意味モデルに無い
            // ＝この図から生成した DDL はパーティションされていないテーブルを作る
            if (string.Equals(reader.GetString(1), "YES", StringComparison.Ordinal))
            {
                warnings.Add(
                    new SchemaImportWarning(SchemaImportWarningKind.PartitionDefinitionLost, name)
                );
            }
        }

        return dict;
    }

    /// <summary>
    /// 値が NULL になる既定値の <c>data_default</c> の表記（外側の括弧を外した後。書いたとおりの綴りなので大文字小文字を無視して比べる）
    /// </summary>
    /// <remarks>Oracle では空文字列（<c>''</c>・<c>N''</c>）も NULL なので、値が NULL の既定値に数える。</remarks>
    private static readonly string[] NullDefaultForms = ["NULL", "''", "N''"];

    /// <summary>
    /// <c>data_default</c> の既定値の値が NULL か（<c>DEFAULT NULL</c>・<c>DEFAULT ''</c>・<c>DEFAULT (NULL)</c>・<c>DEFAULT ( '' )</c> など）
    /// </summary>
    /// <remarks>
    /// Oracle は既定値の式を書いたとおりの文字列で持つので、外側の括弧と空白を外してから比べる。
    /// 対になっていない括弧まで外しても、残りは NULL の表記にならないので判定は変わらない（<c>(a) || (b)</c> は既定値のまま）。
    /// </remarks>
    private static bool IsNullDefault(string? expression)
    {
        var text = expression?.Trim();

        while (text is ['(', .., ')'])
        {
            text = text[1..^1].Trim();
        }

        return SchemaImportWarnings.IsNullDefault(text, NullDefaultForms);
    }

    /// <summary>図が持たない列の属性を、列ごとの取込警告（段 1）で名指しし、既定値の事実を返す</summary>
    /// <remarks>
    /// IDENTITY を先に判定する（IDENTITY 列の <c>data_default</c> はシーケンスの nextval で、既定値として二重に告げない）。
    /// 指定した値を拒む <c>ALWAYS</c> は列に <see cref="Column.IsIdentity"/> の印を付けて告げる。仮想列の式と値が NULL の既定値は既定値に数えない。
    /// </remarks>
    private static async Task<List<SchemaColumnDefault>> LoadColumnAttributesAsync(
        OracleConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        int commandTimeoutSeconds,
        List<SchemaImportWarning> warnings,
        CancellationToken ct
    )
    {
        var defaults = new List<SchemaColumnDefault>();
        await using var cmd = DbCommands.Create(conn, ColumnAttributesSql, commandTimeoutSeconds);

        // data_default は LONG 型。ODP.NET は既定では LONG を取得しない（空文字が返る）
        if (cmd is OracleCommand oracleCommand)
        {
            oracleCommand.InitialLONGFetchSize = -1;
        }

        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            if (!SchemaTableEntry.TryGetExact(tables, reader.GetString(0), out var entry))
            {
                continue;
            }

            if (!entry.TryGetColumnExact(reader.GetString(1), out var column))
            {
                continue;
            }

            var table = entry.Entity.TableName;
            var expression = reader.IsDBNull(2) ? null : reader.GetString(2).Trim();
            var isVirtual = !reader.IsDBNull(3) && reader.GetString(3) == "YES";
            var generation = reader.IsDBNull(4) ? null : reader.GetString(4);

            if (generation is not null)
            {
                if (generation.StartsWith("BY DEFAULT", StringComparison.Ordinal))
                {
                    var onNull = !reader.IsDBNull(5) && reader.GetString(5) == "YES";
                    warnings.Add(
                        new SchemaImportWarning(
                            SchemaImportWarningKind.AutoIncrementLost,
                            table,
                            column.Name,
                            onNull
                                ? "GENERATED BY DEFAULT ON NULL AS IDENTITY"
                                : "GENERATED BY DEFAULT AS IDENTITY"
                        )
                    );
                }
                else
                {
                    // 指定した値を拒む ALWAYS は図に印を付けて告げる（DB が採番する事実を生成コードへ運ぶ）
                    column.IsIdentity = true;
                    warnings.Add(
                        new SchemaImportWarning(
                            SchemaImportWarningKind.IdentityColumnMarked,
                            table,
                            column.Name,
                            "GENERATED ALWAYS AS IDENTITY"
                        )
                    );
                }

                continue;
            }

            if (isVirtual || IsNullDefault(expression))
            {
                continue;
            }

            warnings.Add(
                new SchemaImportWarning(
                    SchemaImportWarningKind.ColumnDefaultLost,
                    table,
                    column.Name,
                    expression!
                )
            );
            defaults.Add(new SchemaColumnDefault(table, column.Name, expression!));
        }

        return defaults;
    }

    /// <summary>取り込まないオブジェクトを、種別ごとの取込警告（段 2）で名指しする</summary>
    private static async Task LoadExcludedObjectsAsync(
        OracleConnection conn,
        int commandTimeoutSeconds,
        List<SchemaImportWarning> warnings,
        CancellationToken ct
    )
    {
        await using var cmd = DbCommands.Create(conn, ExcludedObjectsSql, commandTimeoutSeconds);
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var name = reader.GetString(0);
            var kind = reader.GetString(1) switch
            {
                "view" => SchemaImportWarningKind.ViewExcluded,
                "mview" => SchemaImportWarningKind.MaterializedViewExcluded,
                "external" => SchemaImportWarningKind.ExternalTableExcluded,
                "temporary" => SchemaImportWarningKind.TemporaryTableExcluded,
                var other => throw new InvalidOperationException(
                    $"Unexpected object kind '{other}' for '{name}'."
                ),
            };
            warnings.Add(new SchemaImportWarning(kind, name));
        }
    }

    /// <summary>取込範囲外を参照する外部キーを拾い、除外したことを警告として積む</summary>
    /// <remarks>
    /// 取り込んだテーブル（<see cref="SchemaTableEntry.TryGetExact"/>）の外部キーだけを告げる。大文字小文字だけ違うために
    /// 衝突して捨てたテーブルや、取込から除外したテーブルの外部キーは、図に載らないので名指ししない。
    /// </remarks>
    private static async Task LoadOutOfScopeForeignKeysAsync(
        OracleConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        int commandTimeoutSeconds,
        List<SchemaImportWarning> warnings,
        CancellationToken ct
    )
    {
        await using var cmd = DbCommands.Create(
            conn,
            OutOfScopeForeignKeysSql,
            commandTimeoutSeconds
        );
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            if (!SchemaTableEntry.TryGetExact(tables, reader.GetString(1), out var entry))
            {
                continue;
            }

            warnings.Add(
                new SchemaImportWarning(
                    SchemaImportWarningKind.ForeignKeyOutsideScope,
                    entry.Entity.TableName,
                    reader.GetString(0),
                    reader.GetString(2)
                )
            );
        }
    }

    /// <summary>DISABLE された制約を洗い出し、取り込まなかったことを制約名つきで告げる</summary>
    /// <remarks>
    /// <see cref="PrimaryKeysSql"/> / <see cref="UniqueConstraintSql"/> / <see cref="ForeignKeysSql"/>
    /// の <c>status = 'ENABLED'</c> により無効な制約はそもそもモデルへ現れない。ここでは告知専用に
    /// 別途拾う（既存 3 クエリの意味は変えない）。
    /// </remarks>
    private static async Task LoadDisabledConstraintsAsync(
        OracleConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        int commandTimeoutSeconds,
        List<SchemaImportWarning> warnings,
        CancellationToken ct
    )
    {
        await using var cmd = DbCommands.Create(
            conn,
            DisabledConstraintsSql,
            commandTimeoutSeconds
        );
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var table = reader.GetString(0);

            // 衝突して捨てたテーブルの制約を、採用したほうへ付け替えない
            if (!SchemaTableEntry.TryGetExact(tables, table, out var entry))
            {
                continue;
            }

            var constraintName = reader.GetString(1);
            var constraintType = reader.GetString(2);

            warnings.Add(
                new SchemaImportWarning(
                    SchemaImportWarningKind.DisabledConstraintExcluded,
                    entry.Entity.TableName,
                    constraintName,
                    DescribeConstraintType(constraintType)
                )
            );
        }
    }

    /// <summary>キー・列・表の文を断らせる、図に入らない制約を読み込む（同期の計画へだけ渡す）</summary>
    private static async Task<IReadOnlyList<UnmodeledConstraint>> LoadUnmodeledConstraintsAsync(
        OracleConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        var builder = new UnmodeledConstraintBuilder(tables);

        await using var cmd = DbCommands.Create(
            conn,
            UnmodeledConstraintsSql,
            commandTimeoutSeconds
        );
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            builder.Add(
                reader.GetString(3) switch
                {
                    "P" => ConstraintNameKind.PrimaryKey,
                    "U" => ConstraintNameKind.UniqueConstraint,
                    _ => ConstraintNameKind.ForeignKey,
                },
                reader.IsDBNull(0) ? null : reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6)
            );
        }

        return builder.Build();
    }

    /// <summary>user_constraints.constraint_type（P / U / R）を告知用の制約種類名へ変換する</summary>
    private static string DescribeConstraintType(string constraintType) =>
        constraintType switch
        {
            "P" => "PRIMARY KEY",
            "U" => "UNIQUE",
            "R" => "FOREIGN KEY",
            _ => constraintType,
        };

    /// <summary>各テーブルへカラム定義を読み込み、型表記を整形して追加する</summary>
    private static async Task LoadColumnsAsync(
        OracleConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        List<SchemaImportWarning> warnings,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        await using var cmd = DbCommands.Create(conn, ColumnsSql, commandTimeoutSeconds);

        // data_default（仮想列の式）は LONG 型。ODP.NET は既定では LONG を取得しない（空文字が返る）
        if (cmd is OracleCommand oracleCommand)
        {
            oracleCommand.InitialLONGFetchSize = -1;
        }

        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var table = reader.GetString(0);

            if (!SchemaTableEntry.TryGetExact(tables, table, out var entry))
            {
                continue;
            }

            var colName = reader.GetString(1);

            // 同じテーブルに同じ名前（SchemaNames の規則）の列があれば、後着は取り込まずに告げる
            if (!entry.TryBeginColumn(colName, warnings))
            {
                continue;
            }
            var dataType = reader.GetString(2);
            int? dataPrecision = reader.IsDBNull(3) ? null : Convert.ToInt32(reader.GetValue(3));
            int? dataScale = reader.IsDBNull(4) ? null : Convert.ToInt32(reader.GetValue(4));
            int? charLength = reader.IsDBNull(5) ? null : Convert.ToInt32(reader.GetValue(5));
            // nullable は 'Y' / 'N'
            var isNullable = string.Equals(
                reader.GetString(6),
                "Y",
                StringComparison.OrdinalIgnoreCase
            );
            int? dataLength = reader.IsDBNull(8) ? null : Convert.ToInt32(reader.GetValue(8));
            var charUsed = reader.IsDBNull(9) ? null : reader.GetString(9);
            // virtual_column は 'YES' / 'NO'
            var isComputed =
                !reader.IsDBNull(10)
                && string.Equals(reader.GetString(10), "YES", StringComparison.OrdinalIgnoreCase);

            var col = new Column
            {
                Name = colName,
                DataType = FormatDataType(
                    dataType,
                    dataPrecision,
                    dataScale,
                    charLength,
                    dataLength,
                    charUsed
                ),
                IsNullable = isNullable,
                IsComputed = isComputed,
            };

            if (isComputed)
            {
                warnings.Add(
                    new SchemaImportWarning(
                        SchemaImportWarningKind.ComputedColumnExpressionLost,
                        entry.Entity.TableName,
                        colName,
                        // 式は警告文へそのまま載るため、行構造を壊さないよう制御文字を畳んでおく
                        SqlComment.Sanitize(
                            reader.IsDBNull(11) ? string.Empty : reader.GetString(11)
                        )
                    )
                );
            }

            entry.AddColumn(col, colName);
        }
    }

    /// <summary>主キー構成列に IsPrimaryKey を立て、NULL 不可へ補正し、構成順を記録する</summary>
    /// <remarks>
    /// 構成順はクエリの <c>ORDER BY</c>（<c>cc.position</c> 昇順）に任せ、到着順でそのまま積む。
    /// </remarks>
    /// <returns>表ごとの主キーの制約名（図には入れない）</returns>
    private static async Task<IReadOnlyList<ConstraintNameUse>> LoadPrimaryKeysAsync(
        OracleConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        var names = new HashSet<ConstraintNameUse>();
        await using var cmd = DbCommands.Create(conn, PrimaryKeysSql, commandTimeoutSeconds);
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            if (!SchemaTableEntry.TryGetExact(tables, reader.GetString(0), out var entry))
            {
                continue;
            }

            names.Add(
                new ConstraintNameUse(
                    reader.GetString(3),
                    entry.Entity.TableName,
                    ConstraintNameKind.PrimaryKey
                )
            );

            if (entry.TryGetColumnExact(reader.GetString(1), out var col))
            {
                col.IsPrimaryKey = true;
                col.IsNullable = false;
                entry.Entity.PrimaryKeyColumnIds.Add(col.Id);
            }
        }

        return [.. names];
    }

    /// <summary>テーブル・カラムのコメントを取得し、エンティティ・カラムの説明へ反映する</summary>
    private static async Task LoadDescriptionsAsync(
        OracleConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        // テーブルコメント
        await using (var cmd = DbCommands.Create(conn, TableCommentsSql, commandTimeoutSeconds))
        {
            await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                if (
                    SchemaTableEntry.TryGetExact(tables, reader.GetString(0), out var entry)
                    && !reader.IsDBNull(1)
                )
                {
                    entry.Entity.Description = reader.GetString(1);
                }
            }
        }

        // カラムコメント
        await using (var cmd = DbCommands.Create(conn, ColumnCommentsSql, commandTimeoutSeconds))
        {
            await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                if (!SchemaTableEntry.TryGetExact(tables, reader.GetString(0), out var entry))
                {
                    continue;
                }

                if (
                    !reader.IsDBNull(2) && entry.TryGetColumnExact(reader.GetString(1), out var col)
                )
                {
                    col.Description = reader.GetString(2);
                }
            }
        }
    }

    /// <summary>外部キーを読み込み、複合列を集約してリレーションへ変換する</summary>
    /// <remarks>
    /// 参照先列の集合が主キーまたは一意制約と一致する場合は 1 対 1、それ以外は 1 対多と判定する。
    /// </remarks>
    private static async Task<List<Relationship>> LoadForeignKeysAsync(
        OracleConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        HashSet<string> excludedTables,
        List<SchemaForeignKeyBinding> bindings,
        int commandTimeoutSeconds,
        List<SchemaImportWarning> warnings,
        CancellationToken ct
    )
    {
        var builder = new ForeignKeyRelationshipBuilder();
        // 複合外部キーは行が複数出るので、制約ごとに 1 度だけ告げる
        var reportedExcluded = new HashSet<string>(StringComparer.Ordinal);
        var recordedBindings = new HashSet<string>(StringComparer.Ordinal);

        await using var cmd = DbCommands.Create(conn, ForeignKeysSql, commandTimeoutSeconds);
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var fkName = reader.GetString(0);
            var childKey = reader.GetString(1); // FK 保有テーブル（子）
            var childCol = reader.GetString(2);
            var refKey = reader.GetString(3); // 参照先テーブル（親・PK 側）
            var refCol = reader.GetString(4);
            var deleteAction = MapReferentialAction(
                reader.IsDBNull(6) ? null : reader.GetString(6)
            );

            // 名前に . を含むため取り込まなかったテーブルを参照する外部キーは、リレーションにできないことを告げる
            // （取り込まなかったテーブルが子のときは、テーブルごと図に載らないので名指ししない）
            if (
                excludedTables.Contains(refKey)
                && SchemaTableEntry.TryGetExact(tables, childKey, out _)
            )
            {
                if (reportedExcluded.Add(fkName))
                {
                    warnings.Add(
                        new SchemaImportWarning(
                            SchemaImportWarningKind.ForeignKeyToExcludedTable,
                            childKey,
                            fkName,
                            refKey
                        )
                    );
                }

                continue;
            }

            // 衝突して捨てたテーブルが両端のどちらかなら、そのリレーションは作らない
            if (
                !SchemaTableEntry.TryGetExact(tables, childKey, out var childEntry)
                || !SchemaTableEntry.TryGetExact(tables, refKey, out _)
            )
            {
                continue;
            }

            // 結び付いた親のキー（R_CONSTRAINT_NAME）は外部キーごとに 1 つなので、最初の行でだけ記録する
            if (recordedBindings.Add(fkName))
            {
                var boundToPrimaryKey = reader.GetString(7) == "P";
                bindings.Add(
                    new SchemaForeignKeyBinding(
                        childEntry.Entity.TableName,
                        fkName,
                        boundToPrimaryKey,
                        boundToPrimaryKey ? null : reader.GetString(8)
                    )
                );
            }

            builder.Add(
                fkName,
                childKey,
                childCol,
                refKey,
                refCol,
                deleteAction,
                // Oracle に ON UPDATE は存在しないため常に NoAction で取り込む
                ForeignKeyReferentialAction.NoAction
            );
        }

        return builder.Build(tables);
    }

    /// <summary>UNIQUE 制約を読み込み、各エンティティの一意制約としてモデルへ載せる</summary>
    private static async Task LoadUniqueConstraintsAsync(
        OracleConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        var builder = new UniqueConstraintImportBuilder();

        await using (var cmd = DbCommands.Create(conn, UniqueConstraintSql, commandTimeoutSeconds))
        {
            await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                var key = reader.GetString(0);

                // 衝突して捨てたテーブルの制約を、採用したほうへ付け替えない
                if (!SchemaTableEntry.TryGetExact(tables, key, out _))
                {
                    continue;
                }

                var constraintName = reader.GetString(1);
                var col = reader.GetString(2);
                builder.Add(key, constraintName, col, constraintName);
            }
        }

        UniqueConstraintImportBuilder.Attach(tables, builder.Build());
    }

    /// <summary>user_constraints.delete_rule を参照アクションへ変換する</summary>
    /// <remarks>CASCADE / SET NULL / NO ACTION（既定）。Oracle に更新側のアクションは無い。</remarks>
    private static ForeignKeyReferentialAction MapReferentialAction(string? rule) =>
        ForeignKeyReferentialActionHelper.Parse(rule);

    /// <summary>長さを省いた <c>UROWID</c> の長さ（バイト）</summary>
    private const int DefaultUrowidLength = 4000;

    /// <summary>Oracle の型情報を <c>NUMBER(10,2)</c> / <c>VARCHAR2(50)</c> / <c>TIMESTAMP(6)</c> 等の表示形式へ整形する</summary>
    /// <remarks>
    /// <para>
    /// <c>user_tab_cols</c> の <c>data_type</c> と <c>data_precision</c> / <c>data_scale</c> / <c>char_length</c> から
    /// <see cref="OracleTypeCatalog"/> が解析できる表記を組み立てる。
    /// </para>
    /// <para>
    /// <c>TIMESTAMP</c> 系は <c>data_type</c> が既に <c>"TIMESTAMP(6)"</c> /
    /// <c>"TIMESTAMP(6) WITH TIME ZONE"</c> の形式を含むため、それを採用する。
    /// </para>
    /// <para>
    /// 精度を持たない <c>NUMBER</c> はスケールで分ける。スケールも無ければ素の <c>NUMBER</c>（浮動）、
    /// スケールがあれば <c>NUMBER(*,s)</c>（精度は上限なし・スケールは s）。<c>INTEGER</c> / <c>SMALLINT</c> は
    /// Oracle が精度なし・スケール 0 として保存するので <c>NUMBER(*,0)</c> になる（素の <c>NUMBER</c> にすると、
    /// その図から作り直した DDL が小数を受ける列になり、整数の制約が落ちる）。
    /// </para>
    /// <para>
    /// 組み立てた表記は <see cref="OracleTypeNotation.Normalize"/> を通す（差分の比較が図の表記に掛ける正規化と
    /// 同じ関数＝取込の出力はその不動点になる）。
    /// </para>
    /// <para>
    /// <c>char_length</c> は CHAR / VARCHAR2 / NCHAR / NVARCHAR2 系のみ有効な文字数で、
    /// <c>RAW</c> 等のバイト列型と <c>UROWID</c> では常に 0 を返すため、そちらは <paramref name="dataLength"/>（バイト長）を用いる。
    /// <c>UROWID</c> の既定の長さ（<see cref="DefaultUrowidLength"/>）は書かない。<c>ROWID</c> は構文が長さを受けないので型名のみ。
    /// </para>
    /// <para>
    /// <paramref name="charUsed"/> が <c>'C'</c>（文字単位）のとき <c>VARCHAR2</c> / <c>CHAR</c> には単位語を
    /// 付けて <c>VARCHAR2(50 CHAR)</c> と書き出す。既定の <c>'B'</c>（バイト単位）は単位語なし＝従来どおりの表記。
    /// <c>NVARCHAR2</c> / <c>NCHAR</c> は常に文字単位で <c>char_used</c> も <c>'C'</c> を返すが、
    /// Oracle の構文が単位語を受け付けないため付けない。
    /// </para>
    /// </remarks>
    public static string FormatDataType(
        string dataType,
        int? dataPrecision,
        int? dataScale,
        int? charLength,
        int? dataLength = null,
        string? charUsed = null
    )
    {
        var upper = dataType.ToUpperInvariant();

        // TIMESTAMP 系（WITH TIME ZONE 等を含む）は data_type が既に精度・修飾を持つためそのまま返す
        if (upper.StartsWith("TIMESTAMP", StringComparison.Ordinal))
        {
            return OracleTypeNotation.Normalize(dataType);
        }

        switch (upper)
        {
            case "NUMBER":
                if (dataPrecision is null)
                {
                    // NUMBER(*,s) は「精度は上限なし・スケールは s」の宣言で、data_precision が null・
                    // data_scale が非 null で返る（INTEGER / SMALLINT はスケール 0）。早期 return すると
                    // スケールが落ちて素の NUMBER（浮動）に化ける
                    return dataScale is null
                        ? "NUMBER"
                        : string.Create(CultureInfo.InvariantCulture, $"NUMBER(*,{dataScale})");
                }

                // スケール 0 と未指定は user_tab_cols 上で区別できないため精度のみ（正規化が (p,0) を (p) へ畳む）。
                // 負のスケール（NUMBER(10,-2) = 100 の倍数へ丸める）は宣言どおりに書き出す
                return OracleTypeNotation.Normalize(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"NUMBER({dataPrecision},{dataScale ?? 0})"
                    )
                );

            case "VARCHAR2":
            case "CHAR":
                if (charLength is null)
                {
                    return upper;
                }

                return string.Equals(charUsed, "C", StringComparison.OrdinalIgnoreCase)
                    ? string.Create(CultureInfo.InvariantCulture, $"{upper}({charLength} CHAR)")
                    : string.Create(CultureInfo.InvariantCulture, $"{upper}({charLength})");

            case "NVARCHAR2":
            case "NCHAR":
                return charLength is null
                    ? upper
                    : string.Create(CultureInfo.InvariantCulture, $"{upper}({charLength})");

            case "RAW":
                // char_length は RAW では常に 0 のため、バイト長 data_length を用いる
                return dataLength is null or 0
                    ? "RAW"
                    : string.Create(CultureInfo.InvariantCulture, $"RAW({dataLength})");

            case "UROWID":
                // カタログは省いた長さも 4000 で返し、書いた 4000 と区別できないので、既定の長さは書かない
                return dataLength is null or DefaultUrowidLength
                    ? "UROWID"
                    : string.Create(CultureInfo.InvariantCulture, $"UROWID({dataLength})");

            case "FLOAT":
                // FLOAT(b) は 2 進精度。精度があれば付与する（正規型では Float64 として解釈される）
                return OracleTypeNotation.Normalize(
                    dataPrecision is null
                        ? "FLOAT"
                        : string.Create(CultureInfo.InvariantCulture, $"FLOAT({dataPrecision})")
                );

            default:
                // BINARY_FLOAT / BINARY_DOUBLE / DATE / CLOB / NCLOB / BLOB / XMLTYPE 等はそのまま
                return upper;
        }
    }
}
