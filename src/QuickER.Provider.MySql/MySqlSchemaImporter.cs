using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MySqlConnector;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Provider.MySql;

/// <summary>MySQL のテーブル定義を取得し <see cref="Entity"/> / <see cref="Relationship"/> へ変換するインポーター</summary>
/// <remarks>
/// 接続先データベース（<c>DATABASE()</c>）の通常テーブルのみを対象とする。
/// <c>information_schema</c> の TABLES / COLUMNS / KEY_COLUMN_USAGE / TABLE_CONSTRAINTS /
/// REFERENTIAL_CONSTRAINTS / STATISTICS を用い、複合主キーは順序を保持する。
/// 型は <c>COLUMN_TYPE</c> 列（<c>varchar(50)</c> / <c>tinyint(1)</c> / <c>decimal(10,2)</c> 等、
/// カタログがそのまま解析できる表記）をそのまま採用する。
/// 参照先列集合が主キーまたは一意制約と一致する場合は 1 対 1、それ以外は 1 対多と判定する。
/// <para>
/// 生成列（<c>GENERATED ALWAYS AS</c>）は <see cref="Column.IsComputed"/> を立てて取り込み、
/// パーティションを持つテーブルは親テーブルとして取り込む。どちらも意味モデルに載らないもの
/// （式・パーティション定義）があるため警告で告げる。
/// </para>
/// </remarks>
public class MySqlSchemaImporter : ISchemaImporter
{
    /// <summary>接続文字列で接続を開きスキーマを取得する（<see cref="ISchemaImporter"/> 実装・CLI scaffold 用）</summary>
    public async Task<SchemaImportResult> ImportAsync(
        string connectionString,
        string? tableSchema,
        int commandTimeoutSeconds,
        CancellationToken cancellationToken = default
    )
    {
        await using var conn = new MySqlConnection(connectionString);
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
        MySqlConnection conn,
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
        await LoadViewsAsync(conn, commandTimeoutSeconds, warnings, ct).ConfigureAwait(false);
        await LoadColumnsAsync(conn, tables, warnings, commandTimeoutSeconds, ct)
            .ConfigureAwait(false);
        await LoadPrimaryKeysAsync(conn, tables, commandTimeoutSeconds, ct).ConfigureAwait(false);
        // 一意制約は FK の 1 対 1 判定の材料になるため、外部キーより先にモデルへ載せる
        await LoadUniqueConstraintsAsync(conn, tables, commandTimeoutSeconds, ct)
            .ConfigureAwait(false);
        var rels = await LoadForeignKeysAsync(
                conn,
                tables,
                excludedTables,
                commandTimeoutSeconds,
                warnings,
                ct
            )
            .ConfigureAwait(false);
        var unmodeledConstraints = await LoadInboundForeignKeysAsync(
                conn,
                tables,
                commandTimeoutSeconds,
                ct
            )
            .ConfigureAwait(false);
        var (defaults, byteLengths, rewriteCheck, virtualColumns) = await LoadColumnAttributesAsync(
                conn,
                tables,
                commandTimeoutSeconds,
                warnings,
                ct
            )
            .ConfigureAwait(false);

        var autoIncrementColumns = await LoadAutoIncrementColumnsAsync(
                conn,
                tables,
                commandTimeoutSeconds,
                ct
            )
            .ConfigureAwait(false);

        // 列が 1 本も取れなかったテーブルは DDL を生成できないため、黙って通さず名指しで告げる
        // （information_schema.COLUMNS は MySQL でも権限でフィルタされる）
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
                MySqlProvider.ProviderName
            )
        );

        // 前後に空白のある DB の名前は、図では空白を除いた名前になる。取込完了時に名指しする
        warnings.AddRange(SchemaImportWarnings.DetectTrimmedNames(tables.Values));

        // データベースにだけある物は、図の取込が終わった後に読む（読めなくても取込は成功にする）
        var indexLeadingColumns = new List<SchemaIndexLeadingColumn>();
        var databaseObjects = await DatabaseObjectCollector
            .ReadAsync(
                tables,
                objects =>
                {
                    objects.AddDefaults(defaults);
                    objects.AddUnmodeledConstraints(unmodeledConstraints);
                    return MySqlDatabaseObjectReader.ReadAsync(
                        conn,
                        objects,
                        indexLeadingColumns,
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
            ColumnByteLengths = byteLengths,
            ColumnRewriteCheck = rewriteCheck,
            VirtualGeneratedColumns = virtualColumns,
            IndexLeadingColumns = databaseObjects is null ? null : indexLeadingColumns,
            PrimaryKeyNames = [],
            DatabaseObjects = databaseObjects,
            AutoIncrementColumns = autoIncrementColumns,
            UnmodeledConstraints = unmodeledConstraints,
        };
    }

    // ---------------- 内部実装 ----------------

    /// <summary>接続先 DB の通常テーブル一覧・テーブルコメント・パーティション有無を取得するクエリ</summary>
    /// <remarks>
    /// <para>MySQL では「スキーマ」="データベース" のため、TABLE_SCHEMA = DATABASE() で接続先 DB のみに絞る。</para>
    /// <para>
    /// パーティション有無は <c>information_schema.PARTITIONS</c> の <c>PARTITION_NAME IS NOT NULL</c> で判定する
    /// （PostgreSQL の <c>relkind = 'p'</c> と同じ「カタログの事実で判定する」流儀。非パーティション表は
    /// PARTITIONS に 1 行だけ現れ <c>PARTITION_NAME</c> が NULL になるため、<c>TABLES.CREATE_OPTIONS</c> の
    /// <c>partitioned</c> 部分一致は採らない＝将来のオプション文字列追加に弱い）。
    /// </para>
    /// </remarks>
    private const string TablesSql =
        @"
SELECT t.TABLE_NAME, t.TABLE_COMMENT,
       EXISTS (
           SELECT 1
           FROM information_schema.PARTITIONS p
           WHERE p.TABLE_SCHEMA = t.TABLE_SCHEMA
             AND p.TABLE_NAME = t.TABLE_NAME
             AND p.PARTITION_NAME IS NOT NULL
       ) AS is_partitioned
FROM information_schema.TABLES t
WHERE t.TABLE_SCHEMA = DATABASE() AND t.TABLE_TYPE = 'BASE TABLE'
-- BINARY で並べるのは、information_schema の既定照合順序が大文字小文字を区別せず
-- `Dup` と `dup` の順序が環境依存になるため（衝突時にどちらを採るかを決定的にする）
ORDER BY BINARY t.TABLE_NAME;";

    /// <summary>接続先 DB のビューを名指しするクエリ（取り込まず、告げるためだけに読む）</summary>
    private const string ViewsSql =
        @"
SELECT t.TABLE_NAME
FROM information_schema.TABLES t
WHERE t.TABLE_SCHEMA = DATABASE() AND t.TABLE_TYPE = 'VIEW'
ORDER BY BINARY t.TABLE_NAME;";

    /// <summary>全テーブルのカラム定義を序数順に取得するクエリ</summary>
    /// <remarks>
    /// <para>
    /// 型は COLUMN_TYPE（varchar(50) / tinyint(1) / decimal(10,2) 等）をそのまま採用する。
    /// information_schema のテーブル・カラム名は環境の照合順序次第で大文字小文字表記が揺れるため、
    /// 突き合わせ側の辞書は <see cref="StringComparer.OrdinalIgnoreCase"/> で受ける。
    /// </para>
    /// <para>
    /// 生成列の判定は <c>GENERATION_EXPRESSION</c> が空でないことで行う。<c>EXTRA</c> の語彙で
    /// 判定してはいけない＝部分一致（<c>LIKE '%GENERATED%'</c>）は式の既定値を持つ普通の列の
    /// <c>DEFAULT_GENERATED</c> を誤検出し、完全一致（<c>VIRTUAL GENERATED</c> / <c>STORED GENERATED</c>）は
    /// 不可視の生成列（<c>VIRTUAL GENERATED INVISIBLE</c> のような組み合わせ語）を取りこぼす。
    /// </para>
    /// </remarks>
    private const string ColumnsSql =
        @"
SELECT TABLE_NAME, COLUMN_NAME, COLUMN_TYPE, IS_NULLABLE, COLUMN_COMMENT, ORDINAL_POSITION,
       GENERATION_EXPRESSION
FROM information_schema.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
ORDER BY TABLE_NAME, ORDINAL_POSITION;";

    /// <summary>主キー制約の構成列を序数順に取得するクエリ</summary>
    private const string PrimaryKeysSql =
        @"
SELECT TABLE_NAME, COLUMN_NAME, ORDINAL_POSITION
FROM information_schema.KEY_COLUMN_USAGE
WHERE TABLE_SCHEMA = DATABASE() AND CONSTRAINT_NAME = 'PRIMARY'
ORDER BY TABLE_NAME, ORDINAL_POSITION;";

    /// <summary>UNIQUE 制約の構成列を宣言順に取得するクエリ（モデルの一意制約・1 対 1 判定に用いる）</summary>
    /// <remarks>
    /// MySQL は UNIQUE 制約と一意インデックスを区別しないため、STATISTICS の
    /// <c>NON_UNIQUE = 0</c> かつ主キー以外のインデックスを一意制約とみなす。
    /// ただし列そのものを一意にしないもの——プレフィックスインデックス（<c>SUB_PART IS NOT NULL</c>）と
    /// 関数インデックス（<c>COLUMN_NAME IS NULL</c>）——は、意味モデルの UNIQUE (列…) として
    /// 再現できないためインデックスごと除外する（1 列でも該当すればそのインデックス全体を落とす）。
    /// </remarks>
    private const string UniqueConstraintSql =
        @"
SELECT s.TABLE_NAME, s.INDEX_NAME, s.COLUMN_NAME, s.SEQ_IN_INDEX
FROM information_schema.STATISTICS s
WHERE s.TABLE_SCHEMA = DATABASE() AND s.NON_UNIQUE = 0 AND s.INDEX_NAME <> 'PRIMARY'
  AND NOT EXISTS (
      SELECT 1
      FROM information_schema.STATISTICS x
      WHERE x.TABLE_SCHEMA = s.TABLE_SCHEMA
        AND x.TABLE_NAME = s.TABLE_NAME
        AND x.INDEX_NAME = s.INDEX_NAME
        AND (x.SUB_PART IS NOT NULL OR x.COLUMN_NAME IS NULL)
  )
ORDER BY s.TABLE_NAME, s.INDEX_NAME, s.SEQ_IN_INDEX;";

    /// <summary>
    /// 生成列（<c>information_schema.COLUMNS</c> の別名 <c>c</c>）が永続（<c>STORED</c>）か。生成列でこの式が偽なら仮想（<c>VIRTUAL</c>）
    /// </summary>
    /// <remarks>
    /// <c>EXTRA</c> は <c>VIRTUAL GENERATED INVISIBLE</c> のように語を並べるので、部分一致で読む。取込の事実
    /// （<see cref="SchemaImportResult.VirtualGeneratedColumns"/>）と、同期スクリプトの列の定義の組み直しが同じ式を使う。
    /// </remarks>
    internal const string IsStoredGeneratedSql = "INSTR(c.EXTRA, 'STORED GENERATED') > 0";

    /// <summary>図が持たない列の属性（既定値・自動採番・照合順序・INVISIBLE・ON UPDATE・SRID）を名指しするクエリ</summary>
    /// <remarks>
    /// 取込の列の読み込み（<see cref="ColumnsSql"/>）は変えず、告げるためと、同期の計画の材料（既定値・文字列とバイト列の列の最大バイト数と
    /// 文字集合・仮想の生成列）のために読む。照合順序はテーブルの既定
    /// （<c>TABLES.TABLE_COLLATION</c>）と違う列だけを告げる。<c>SRS_ID</c> は MySQL 8.0 の列。
    /// </remarks>
    private const string ColumnAttributesSql =
        @"
SELECT c.TABLE_NAME, c.COLUMN_NAME, c.COLUMN_DEFAULT, c.EXTRA, c.COLLATION_NAME,
       t.TABLE_COLLATION, c.SRS_ID, c.GENERATION_EXPRESSION, c.CHARACTER_SET_NAME, c.CHARACTER_OCTET_LENGTH,
       "
        + IsStoredGeneratedSql
        + @"
FROM information_schema.COLUMNS c
JOIN information_schema.TABLES t ON t.TABLE_SCHEMA = c.TABLE_SCHEMA AND t.TABLE_NAME = c.TABLE_NAME
WHERE c.TABLE_SCHEMA = DATABASE() AND t.TABLE_TYPE = 'BASE TABLE'
ORDER BY BINARY c.TABLE_NAME, c.ORDINAL_POSITION;";

    /// <summary>
    /// 図が持たない列の属性を、列ごとの取込警告（段 1）で名指しし、既定値の事実・文字列とバイト列の列の最大バイト数の事実・列の定義を
    /// 書き直せるかの判定・仮想の生成列の事実を返す
    /// </summary>
    /// <remarks>
    /// 式の既定値（<c>DEFAULT_GENERATED</c>）は、元の式へ戻して告げる（<see cref="MySqlColumnRewriteCheck.RestoreExpression"/>。リテラルの既定値は
    /// 正しく返るので戻さない）。
    /// 自動採番の列は既定値を持たない（MySQL が断る）ので、既定値として二重に告げることはない。
    /// 値が NULL の既定値と生成列は既定値に数えない（MySQL は <c>DEFAULT NULL</c> を DB の NULL で返し、文字列の <c>NULL</c> は
    /// <c>DEFAULT 'NULL'</c> の値なので、文字列の表記で NULL とみなすものは無い）。
    /// </remarks>
    private static async Task<(
        List<SchemaColumnDefault> Defaults,
        List<SchemaColumnByteLength> ByteLengths,
        IColumnRewriteCheck RewriteCheck,
        List<SchemaVirtualGeneratedColumn> VirtualColumns
    )> LoadColumnAttributesAsync(
        MySqlConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        int commandTimeoutSeconds,
        List<SchemaImportWarning> warnings,
        CancellationToken ct
    )
    {
        var defaults = new List<SchemaColumnDefault>();
        var byteLengths = new List<SchemaColumnByteLength>();
        var virtualColumns = new List<SchemaVirtualGeneratedColumn>();
        var members = new List<(string Table, string Column, string Definition)>();
        var expressions = new List<(string Table, string Column, string Definition)>();
        await using var cmd = DbCommands.Create(conn, ColumnAttributesSql, commandTimeoutSeconds);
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
            var columnDefault = reader.IsDBNull(2) ? null : reader.GetString(2);
            var extra = reader.IsDBNull(3) ? string.Empty : reader.GetString(3);
            var collation = reader.IsDBNull(4) ? null : reader.GetString(4);
            var tableCollation = reader.IsDBNull(5) ? null : reader.GetString(5);
            var generationExpression = reader.IsDBNull(7) ? string.Empty : reader.GetString(7);
            var generated = generationExpression.Length > 0;

            if (
                generated
                && Convert.ToInt64(reader.GetValue(10), CultureInfo.InvariantCulture) == 0
            )
            {
                virtualColumns.Add(new SchemaVirtualGeneratedColumn(table, column.Name));
            }

            // 今の時刻の既定値（CURRENT_TIMESTAMP）にも DEFAULT_GENERATED が付く
            var expression =
                generated ? generationExpression
                : extra.Contains("DEFAULT_GENERATED", StringComparison.OrdinalIgnoreCase)
                    ? columnDefault
                : null;

            if (expression is not null)
            {
                var restored = MySqlColumnRewriteCheck.RestoreExpression(expression);

                if (restored is null)
                {
                    expressions.Add((table, column.Name, expression));
                }
                else if (!generated)
                {
                    columnDefault = restored;
                }
            }

            if (MySqlColumnRewriteCheck.HasUnreadableMembers(column.DataType))
            {
                members.Add((table, column.Name, column.DataType));
            }

            // 文字列・バイト列の列の最大バイト数（外部キーを張ったまま列を伸ばす変更を DB が受けるかの判定の材料。バイト列は文字集合が NULL）
            if (!reader.IsDBNull(9))
            {
                byteLengths.Add(
                    new SchemaColumnByteLength(
                        table,
                        column.Name,
                        reader.IsDBNull(8) ? null : reader.GetString(8),
                        Convert.ToInt64(reader.GetValue(9), CultureInfo.InvariantCulture)
                    )
                );
            }

            if (extra.Contains("auto_increment", StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add(
                    new SchemaImportWarning(
                        SchemaImportWarningKind.AutoIncrementLost,
                        table,
                        column.Name,
                        "AUTO_INCREMENT"
                    )
                );
            }
            else if (!generated && !SchemaImportWarnings.IsNullDefault(columnDefault, []))
            {
                warnings.Add(
                    new SchemaImportWarning(
                        SchemaImportWarningKind.ColumnDefaultLost,
                        table,
                        column.Name,
                        columnDefault!
                    )
                );
                defaults.Add(new SchemaColumnDefault(table, column.Name, columnDefault!));
            }

            if (OnUpdatePattern.Match(extra) is { Success: true } onUpdate)
            {
                warnings.Add(
                    new SchemaImportWarning(
                        SchemaImportWarningKind.ColumnOnUpdateLost,
                        table,
                        column.Name,
                        onUpdate.Groups[1].Value
                    )
                );
            }

            if (
                extra
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Contains("INVISIBLE", StringComparer.OrdinalIgnoreCase)
            )
            {
                warnings.Add(
                    new SchemaImportWarning(
                        SchemaImportWarningKind.InvisibleColumnLost,
                        table,
                        column.Name
                    )
                );
            }

            if (!reader.IsDBNull(6))
            {
                warnings.Add(
                    new SchemaImportWarning(
                        SchemaImportWarningKind.SpatialReferenceIdLost,
                        table,
                        column.Name,
                        Convert.ToString(reader.GetValue(6), CultureInfo.InvariantCulture)
                            ?? string.Empty
                    )
                );
            }

            if (
                collation is not null
                && tableCollation is not null
                && !string.Equals(collation, tableCollation, StringComparison.OrdinalIgnoreCase)
            )
            {
                warnings.Add(
                    new SchemaImportWarning(
                        SchemaImportWarningKind.ColumnCollationLost,
                        table,
                        column.Name,
                        collation
                    )
                );
            }
        }

        warnings.AddRange(
            members
                .Concat(expressions)
                .Select(fact => new SchemaImportWarning(
                    SchemaImportWarningKind.ColumnDefinitionUnreadable,
                    fact.Table,
                    fact.Column,
                    fact.Definition
                ))
        );

        return (
            defaults,
            byteLengths,
            new MySqlColumnRewriteCheck(members, expressions),
            virtualColumns
        );
    }

    /// <summary><c>EXTRA</c> の「on update 式」から式を取り出す</summary>
    private static readonly Regex OnUpdatePattern = new(
        @"\bon update (\S+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    );

    /// <summary>ビューを取込警告（段 2）で名指しする（図はビューを持たない）</summary>
    private static async Task LoadViewsAsync(
        MySqlConnection conn,
        int commandTimeoutSeconds,
        List<SchemaImportWarning> warnings,
        CancellationToken ct
    )
    {
        await using var cmd = DbCommands.Create(conn, ViewsSql, commandTimeoutSeconds);
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            warnings.Add(
                new SchemaImportWarning(SchemaImportWarningKind.ViewExcluded, reader.GetString(0))
            );
        }
    }

    /// <summary>外部キーの親子テーブル・列・参照アクションを取得するクエリ</summary>
    /// <remarks>
    /// <para>
    /// KEY_COLUMN_USAGE から列対応（複合 FK は POSITION_IN_UNIQUE_CONSTRAINT の順）を、
    /// REFERENTIAL_CONSTRAINTS から DELETE_RULE / UPDATE_RULE を取得する。
    /// </para>
    /// <para>
    /// 参照先のデータベース <c>ref_schema</c> も選ぶ。取込範囲は接続先 DB だけなので、他 DB を参照する FK は
    /// 参照先テーブルが図に無く、リレーションを作れない。クエリで落とさず C# 側で弾くのは、
    /// 「黙って消えた」ではなく警告として告げるため。
    /// </para>
    /// </remarks>
    private const string ForeignKeysSql =
        @"
SELECT
    kcu.CONSTRAINT_NAME AS fk_name,
    kcu.TABLE_NAME AS parent_table, kcu.COLUMN_NAME AS parent_column,
    kcu.REFERENCED_TABLE_NAME AS ref_table, kcu.REFERENCED_COLUMN_NAME AS ref_column,
    kcu.ORDINAL_POSITION AS ordinal,
    rc.DELETE_RULE AS delete_action,
    rc.UPDATE_RULE AS update_action,
    kcu.REFERENCED_TABLE_SCHEMA AS ref_schema,
    -- 範囲内かどうかの判定は MySQL 自身に任せる（DB 名の照合順序・大文字小文字の扱いが環境依存のため、
    -- C# 側で接続先 DB 名と文字列比較すると環境によって全 FK を取りこぼす）
    CASE WHEN kcu.REFERENCED_TABLE_SCHEMA = DATABASE() THEN 1 ELSE 0 END AS ref_in_scope
FROM information_schema.KEY_COLUMN_USAGE kcu
JOIN information_schema.REFERENTIAL_CONSTRAINTS rc
    ON rc.CONSTRAINT_SCHEMA = kcu.CONSTRAINT_SCHEMA
    AND rc.CONSTRAINT_NAME = kcu.CONSTRAINT_NAME
WHERE kcu.CONSTRAINT_SCHEMA = DATABASE() AND kcu.REFERENCED_TABLE_NAME IS NOT NULL
ORDER BY kcu.CONSTRAINT_NAME, kcu.ORDINAL_POSITION;";

    /// <summary>ほかのデータベースの表が持つ、接続先のデータベースの表への外部キーを列挙するクエリ（列 1 本ごとに 1 行）</summary>
    /// <remarks>
    /// 子の表への権限の無い利用者には行が見えない。データベースの名前は <see cref="ForeignKeysSql"/> と同じく MySQL 自身に比べさせる。
    /// </remarks>
    private const string InboundForeignKeysSql =
        @"
SELECT kcu.TABLE_SCHEMA, kcu.TABLE_NAME, kcu.CONSTRAINT_NAME, kcu.COLUMN_NAME,
    kcu.REFERENCED_TABLE_NAME, kcu.REFERENCED_COLUMN_NAME
FROM information_schema.KEY_COLUMN_USAGE kcu
WHERE kcu.REFERENCED_TABLE_SCHEMA = DATABASE() AND kcu.TABLE_SCHEMA <> DATABASE()
ORDER BY kcu.TABLE_SCHEMA, kcu.TABLE_NAME, kcu.CONSTRAINT_NAME, kcu.ORDINAL_POSITION;";

    /// <summary>テーブル一覧・テーブルコメントを読み込み、テーブル名をキーとするエントリ辞書を構築する</summary>
    /// <remarks>
    /// 辞書は 5 方言共通の大文字小文字非依存だが、MySQL も <c>lower_case_table_names = 0</c>
    /// （Linux の既定）では <c>Dup</c> と <c>dup</c> が共存する。黙って上書きすると 1 エンティティへ潰れて
    /// 両テーブルの列が混ざるため、後着（<c>BINARY TABLE_NAME</c> 昇順で後ろ）を取り込まず警告として告げる。
    /// 名前に <c>.</c> を含むテーブルは、図に入れる名前が別のテーブルとして読まれるので取り込まない
    /// （<see cref="SchemaImportTableNames"/>。衝突の判定より先に見る）。
    /// </remarks>
    private static async Task<Dictionary<string, SchemaTableEntry>> LoadTablesAsync(
        MySqlConnection conn,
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
            var comment = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);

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
                Entity = new Entity
                {
                    TableName = name,
                    Columns = new List<Column>(),
                    Description = comment,
                },
            };

            // パーティション親は列・制約の宣言を持ち帰れるが、パーティション定義は意味モデルに無い
            // ＝この図から生成した DDL はパーティションされていないテーブルを作る（PostgreSQL と同じ告知）
            if (Convert.ToInt32(reader.GetValue(2)) != 0)
            {
                warnings.Add(
                    new SchemaImportWarning(SchemaImportWarningKind.PartitionDefinitionLost, name)
                );
            }
        }

        return dict;
    }

    /// <summary>各テーブルへカラム定義を読み込み、COLUMN_TYPE をそのまま型表記として追加する</summary>
    private static async Task LoadColumnsAsync(
        MySqlConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        List<SchemaImportWarning> warnings,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        await using var cmd = DbCommands.Create(conn, ColumnsSql, commandTimeoutSeconds);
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
            var columnType = reader.GetString(2);
            var isNullable = string.Equals(
                reader.GetString(3),
                "YES",
                StringComparison.OrdinalIgnoreCase
            );
            var comment = reader.IsDBNull(4) ? string.Empty : reader.GetString(4);
            var generationExpression = reader.IsDBNull(6) ? string.Empty : reader.GetString(6);

            // 生成列の判定は式の有無で行う（EXTRA の語彙判定は誤検出と取りこぼしの両方がある＝ColumnsSql の remarks）
            var isComputed = generationExpression.Length > 0;

            var col = new Column
            {
                Name = colName,
                // COLUMN_TYPE はすでに取込の表記（既定値を補った形）。差分の比較と同じ正規化を通して不動点にする
                DataType = MySqlTypeNotation.Normalize(columnType),
                IsNullable = isNullable,
                Description = comment,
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
                        SqlComment.Sanitize(generationExpression)
                    )
                );
            }

            entry.AddColumn(col, colName);
        }
    }

    /// <summary>主キー構成列に IsPrimaryKey を立て、NULL 不可へ補正し、構成順を記録する</summary>
    /// <remarks>
    /// 構成順はクエリの <c>ORDER BY</c>（<c>ORDINAL_POSITION</c> 昇順）に任せ、到着順でそのまま積む。
    /// </remarks>
    private static async Task LoadPrimaryKeysAsync(
        MySqlConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        await using var cmd = DbCommands.Create(conn, PrimaryKeysSql, commandTimeoutSeconds);
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            if (!SchemaTableEntry.TryGetExact(tables, reader.GetString(0), out var entry))
            {
                continue;
            }

            if (entry.TryGetColumnExact(reader.GetString(1), out var col))
            {
                col.IsPrimaryKey = true;
                col.IsNullable = false;
                entry.Entity.PrimaryKeyColumnIds.Add(col.Id);
            }
        }
    }

    /// <summary>ほかのデータベースの表が持つ、取り込んだ表への外部キーを読み込む（図には入れず、同期の計画へだけ渡す）</summary>
    private static async Task<IReadOnlyList<UnmodeledConstraint>> LoadInboundForeignKeysAsync(
        MySqlConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        var builder = new UnmodeledConstraintBuilder(tables);

        await using var cmd = DbCommands.Create(conn, InboundForeignKeysSql, commandTimeoutSeconds);
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            builder.Add(
                ConstraintNameKind.ForeignKey,
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5)
            );
        }

        return builder.Build();
    }

    /// <summary>自動採番の列と、その列で始まる索引の名前を取得するクエリ</summary>
    /// <remarks>
    /// 索引は種類を問わずに読む（主キー・一意でない索引も、自動採番の列を支える）。1 つの表の自動採番の列は 1 本だけ。
    /// </remarks>
    private const string AutoIncrementColumnsSql =
        @"
SELECT c.TABLE_NAME, c.COLUMN_NAME, s.INDEX_NAME
FROM information_schema.COLUMNS c
JOIN information_schema.STATISTICS s
  ON s.TABLE_SCHEMA = c.TABLE_SCHEMA AND s.TABLE_NAME = c.TABLE_NAME
 AND s.COLUMN_NAME = c.COLUMN_NAME AND s.SEQ_IN_INDEX = 1
WHERE c.TABLE_SCHEMA = DATABASE() AND INSTR(c.EXTRA, 'auto_increment') > 0
ORDER BY BINARY c.TABLE_NAME, s.INDEX_NAME;";

    /// <summary>自動採番の列と、その列で始まる索引の事実を読む（図へは入れず、差分の材料にする）</summary>
    private static async Task<
        IReadOnlyList<SchemaAutoIncrementColumn>
    > LoadAutoIncrementColumnsAsync(
        MySqlConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        var rows = new List<(string Table, string Column, string Index)>();

        await using var cmd = DbCommands.Create(
            conn,
            AutoIncrementColumnsSql,
            commandTimeoutSeconds
        );
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            // 衝突して捨てた表と列の事実を、採用したほうへ付け替えない
            if (
                SchemaTableEntry.TryGetExact(tables, reader.GetString(0), out var entry)
                && entry.TryGetColumnExact(reader.GetString(1), out var column)
            )
            {
                rows.Add((entry.Entity.TableName, column.Name, reader.GetString(2)));
            }
        }

        return
        [
            .. rows.GroupBy(row => (row.Table, row.Column))
                .Select(g => new SchemaAutoIncrementColumn(
                    g.Key.Table,
                    g.Key.Column,
                    [.. g.Select(row => row.Index)]
                )),
        ];
    }

    /// <summary>外部キーを読み込み、複合列を集約してリレーションへ変換する</summary>
    /// <remarks>
    /// 参照先列の集合が主キーまたは一意制約と一致する場合は 1 対 1、それ以外は 1 対多と判定する。
    /// </remarks>
    private static async Task<List<Relationship>> LoadForeignKeysAsync(
        MySqlConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        HashSet<string> excludedTables,
        int commandTimeoutSeconds,
        List<SchemaImportWarning> warnings,
        CancellationToken ct
    )
    {
        var builder = new ForeignKeyRelationshipBuilder();
        // 取込範囲外・取り込まなかったテーブルを参照する FK は制約単位で 1 度だけ告げる（複合 FK は行が複数出るため）
        var reportedOutOfScope = new HashSet<string>(StringComparer.Ordinal);

        await using (var cmd = DbCommands.Create(conn, ForeignKeysSql, commandTimeoutSeconds))
        await using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                var fkName = reader.GetString(0);
                var parentKey = reader.GetString(1); // FK 保有テーブル（子）
                var parentCol = reader.GetString(2);
                var refKey = reader.GetString(3); // 参照先テーブル（親・PK 側）
                var refCol = reader.GetString(4);
                var deleteAction = ForeignKeyReferentialActionHelper.Parse(
                    reader.IsDBNull(6) ? null : reader.GetString(6)
                );
                var updateAction = ForeignKeyReferentialActionHelper.Parse(
                    reader.IsDBNull(7) ? null : reader.GetString(7)
                );

                // 参照先が接続先 DB の外＝図に親テーブルが無いのでリレーションを作れない。除外して告げる
                // （取り込まなかった子表＝大文字小文字の衝突で捨てた表の外部キーは、図に載らないので名指ししない）
                if (Convert.ToInt32(reader.GetValue(9)) == 0)
                {
                    if (
                        SchemaTableEntry.TryGetExact(tables, parentKey, out _)
                        && reportedOutOfScope.Add(fkName)
                    )
                    {
                        var refSchema = reader.IsDBNull(8) ? "" : reader.GetString(8);
                        warnings.Add(
                            new SchemaImportWarning(
                                SchemaImportWarningKind.ForeignKeyOutsideScope,
                                parentKey,
                                fkName,
                                $"{refSchema}.{refKey}"
                            )
                        );
                    }

                    continue;
                }

                // 名前に . を含むため取り込まなかったテーブルを参照する外部キーは、リレーションにできないことを告げる
                // （取り込まなかったテーブルが子のときは、テーブルごと図に載らないので名指ししない）
                if (
                    excludedTables.Contains(refKey)
                    && SchemaTableEntry.TryGetExact(tables, parentKey, out _)
                )
                {
                    if (reportedOutOfScope.Add(fkName))
                    {
                        warnings.Add(
                            new SchemaImportWarning(
                                SchemaImportWarningKind.ForeignKeyToExcludedTable,
                                parentKey,
                                fkName,
                                refKey
                            )
                        );
                    }

                    continue;
                }

                // 参照先が接続先 DB に無い表（FOREIGN_KEY_CHECKS = 0 で作った・参照先を後から落とした外部キー）なら、
                // 範囲の外を参照する外部キーと同じく除外して告げる（衝突して捨てた表は辞書の照合では見つかるので、ここへ来ない）
                if (
                    !tables.ContainsKey(refKey)
                    && SchemaTableEntry.TryGetExact(tables, parentKey, out _)
                )
                {
                    if (reportedOutOfScope.Add(fkName))
                    {
                        var refSchema = reader.IsDBNull(8) ? "" : reader.GetString(8);
                        warnings.Add(
                            new SchemaImportWarning(
                                SchemaImportWarningKind.ForeignKeyOutsideScope,
                                parentKey,
                                fkName,
                                $"{refSchema}.{refKey}"
                            )
                        );
                    }

                    continue;
                }

                // 衝突して捨てたテーブルが両端のどちらかなら、そのリレーションは作らない
                // （捨てたことは TableNameCollision が告げているので、外部キーは名指ししない）
                if (
                    !SchemaTableEntry.TryGetExact(tables, parentKey, out _)
                    || !SchemaTableEntry.TryGetExact(tables, refKey, out _)
                )
                {
                    continue;
                }

                builder.Add(
                    fkName,
                    parentKey,
                    parentCol,
                    refKey,
                    refCol,
                    deleteAction,
                    updateAction
                );
            }
        }

        return builder.Build(tables);
    }

    /// <summary>UNIQUE 制約を読み込み、各エンティティの一意制約としてモデルへ載せる</summary>
    private static async Task LoadUniqueConstraintsAsync(
        MySqlConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        var builder = new UniqueConstraintImportBuilder();

        await using (var cmd = DbCommands.Create(conn, UniqueConstraintSql, commandTimeoutSeconds))
        await using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                var key = reader.GetString(0);

                // 衝突して捨てたテーブルの制約を、採用したほうへ付け替えない
                if (!SchemaTableEntry.TryGetExact(tables, key, out _))
                {
                    continue;
                }

                var indexName = reader.GetString(1);
                var col = reader.GetString(2);
                builder.Add(key, indexName, col, indexName);
            }
        }

        UniqueConstraintImportBuilder.Attach(tables, builder.Build());
    }
}
