using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider.MySql;

/// <summary>実行計画（<see cref="SyncPlan"/>）の文から MySQL 用の DDL バッチを生成する</summary>
/// <remarks>
/// <para>
/// 依存関係による失敗を避けるため、以下の順序で出力する。文はすべて <c>;</c> で終端する。
/// <list type="number">
///   <item>AddTable</item>
///   <item>AddColumn</item>
///   <item>DropForeignKey（FK 依存列の型変更・列/テーブル削除より前に外す）</item>
///   <item>DropUniqueConstraint（構成列の定義変更・主キー変更より前に外す）</item>
///   <item>AlterPrimaryKey / Drop フェーズ（旧主キー制約の解除。旧主キー列の NULL 許容化を通すため列定義変更より前）</item>
///   <item>AlterColumn</item>
///   <item>AlterPrimaryKey / Add フェーズ（新主キー制約の付与。新主キー列の NOT NULL 化を済ませた後に行う）</item>
///   <item>DropColumn</item>
///   <item>DropTable</item>
///   <item>AddUniqueConstraint（FK が候補キーとして参照しうるため FK 追加より前に張る）</item>
///   <item>AddForeignKey</item>
///   <item>SetTableDescription / SetColumnDescription</item>
/// </list>
/// </para>
/// <para>
/// MySQL 固有の重要事項:
/// <list type="bullet">
///   <item>
///   列変更はすべて <c>MODIFY COLUMN</c> による列定義の完全再指定で行う。定義は 3 つの操作とも
///   <c>information_schema</c> から実行時点の実定義を再構成し（<c>AppendLiveColumnDefinitionLookup</c>）、変える部分だけを
///   差し替える。<b>AlterColumn</b> は型と NULL 許容（図の値）、<b>SetColumnDescription</b> は COMMENT、
///   <b>ReorderColumns</b> は位置。図に無い列属性（DEFAULT / AUTO_INCREMENT / 照合順序と文字集合 / ON UPDATE /
///   INVISIBLE / SRID / 生成列の式）は保つ。実行時に列が無ければ、AlterColumn は失敗させ、ほかの 2 つは何もしない。
///   </item>
///   <item>テーブル説明は <c>ALTER TABLE ... COMMENT = '…'</c>（削除は空文字）で設定する。</item>
///   <item>
///   DropForeignKey は制約名既知なら <c>DROP FOREIGN KEY 名前</c> で直接外す。制約名不明時は MySQL に
///   DO ブロックが無いため、<c>information_schema</c> から制約名を引いてプリペアド動的 SQL で削除する。
///   </item>
///   <item>
///   AlterPrimaryKey の <c>DROP PRIMARY KEY</c> は主キーが無いテーブルではエラーになるため、
///   <c>information_schema</c> を逆引きして主キーが在るときだけプリペアド動的 SQL で実行する。
///   付与側は MySQL の主キー名が <c>PRIMARY</c> 固定のため <c>CONSTRAINT</c> 名を指定しない。
///   </item>
/// </list>
/// </para>
/// </remarks>
public sealed class MySqlSyncScriptBuilder : SyncScriptBuilderBase
{
    /// <inheritdoc />
    protected override IdentifierLengthLimit IdentifierLimit => MySqlIdentifier.Limit;

    /// <inheritdoc/>
    protected override string DialectName => MySqlProvider.ProviderName;

    /// <inheritdoc/>
    /// <remarks>
    /// 列の定義を組み立て直す文は <c>PREPARE</c> で流す。<c>PREPARE</c> は文を接続の文字集合へ変換してから読むので、UTF-8 でない接続では、
    /// その文字集合に無い文字が <c>?</c> に替わったまま、エラーなしで既定値に書き込まれる。接続を UTF-8 にする文を、ファイルの SQL の先頭に置く。
    /// DDL のファイルでは、同じ接続の違いで、表と列の名前・説明・<c>enum</c> の選択肢がエラーなしで別の文字になる。
    /// </remarks>
    public override ManualRunNotes ManualRunNotes { get; } =
        new()
        {
            Comments =
            [
                "MySQL commits each DDL statement on its own. If a statement fails, the statements before it stay applied.",
                "Remove NO_BACKSLASH_ESCAPES from the sql_mode of the session first; with it on, text that contains backslashes or quotes is stored wrong or refused.",
            ],
            SetupStatement = "SET NAMES utf8mb4;",
        };

    /// <inheritdoc/>
    /// <remarks>
    /// <c>mysql</c> は引数を順に読み、<c>-e</c> を読むと <c>--force</c> を打ち消す。前に書いた <c>--force</c> は黙って効かず、
    /// まだ付いている制約の文が断られた所で止まって、残りの制約が戻らない。
    /// </remarks>
    public override ManualRunNotes? RestoreRunNotes { get; } =
        new()
        {
            Comments =
            [
                "Run it with mysql --force. With -e, put --force after -e: mysql -e \"source file.sql\" --force database_name",
                "Without --force, or with --force before -e, the client stops at the first refused statement.",
            ],
            SetupStatement = "SET NAMES utf8mb4;",
        };

    /// <summary>スクリプトへ書くセクション（主キーを付ける文が済ませる、計画器が足した列の NOT NULL 化を除く）</summary>
    /// <remarks>
    /// <para>
    /// <c>ADD PRIMARY KEY</c> は、列の定義のほかの部分（<c>enum</c> の選択肢・既定値の式・照合順序）の意味を変えずに列を NOT NULL にする。
    /// 列の変更の <c>MODIFY</c> は定義の全部をカタログから読んで書くので、カタログが別の文字で返す選択肢の値がある行か、元の文字へ
    /// 戻せない式で断られる（主キーは先に外してある）。
    /// </para>
    /// <para>
    /// 除くのは、計画器が足した NOT NULL 化のうち、同じ表の主キーを付ける文がその列を含むものだけ。利用者が選んだ列の変更と、
    /// 主キーを付ける文の無い NOT NULL 化は書く。計画の文と実行前の知らせは変えない。
    /// </para>
    /// </remarks>
    protected override IReadOnlyList<StepSection> SectionsToWrite(SyncPlan plan)
    {
        var addedKeys = plan.Steps.OfType<AddPrimaryKeyStep>().ToList();

        return
        [
            .. base.SectionsToWrite(plan)
                .Select(section =>
                    section.Steps.Any(IsDoneByPrimaryKey)
                        ? new StepSection
                        {
                            Kind = section.Kind,
                            PrimaryKeyPhase = section.PrimaryKeyPhase,
                            Steps = [.. section.Steps.Where(step => !IsDoneByPrimaryKey(step))],
                        }
                        : section
                )
                .Where(section => section.Steps.Count > 0),
        ];

        bool IsDoneByPrimaryKey(SyncStep step) =>
            step
                is AlterColumnStep
                {
                    Origin: ImplicitOrigin { Reason: ImplicitStepReason.PrimaryKeyColumnNotNull }
                } alter
            && addedKeys.Any(key =>
                SchemaNames.AreSame(
                    SchemaDiffService.NormalizeTable(key.TableName),
                    SchemaDiffService.NormalizeTable(alter.TableName)
                ) && key.Columns.Any(column => SchemaNames.AreSame(column, alter.Column.Name))
            );
    }

    /// <summary>
    /// <c>information_schema</c> 検索のスキーマ絞り込み述語を組み立てる
    /// </summary>
    /// <param name="schemaColumn">絞り込む列（<c>c.TABLE_SCHEMA</c> / <c>tc.CONSTRAINT_SCHEMA</c> 等）</param>
    /// <param name="tableName">操作対象のテーブル名（スキーマ修飾され得る）</param>
    /// <remarks>
    /// カタログ検索のスコープは、実際に <c>ALTER</c> する対象と同じスキーマでなければならない。
    /// 無条件に <c>DATABASE()</c> で絞ると、<c>other.t</c> を操作する文がカレント DB の同名テーブル
    /// <c>t</c> の定義（型・NULL 許容・DEFAULT）を引き当て、それを <c>other.t</c> へ焼き付けてしまう
    /// （同名が無ければ引き当て失敗＝何もせず成功報告）。
    /// </remarks>
    private static string SchemaPredicate(string schemaColumn, string tableName)
    {
        var schema = MySqlIdentifier.SchemaNameOnly(tableName);

        return schema is null
            ? $"{schemaColumn} = DATABASE()"
            : $"{schemaColumn} = '{MySqlIdentifier.EscapeStringLiteral(schema)}'";
    }

    // ---------------- 各種 DDL ----------------

    /// <summary>CREATE TABLE 文（主キー制約・一意制約を含む）を生成する</summary>
    /// <remarks>
    /// 制約行は DDL 生成と同じヘルパーで組み立てる（同期で作ったテーブルにだけ UNIQUE が無い、という
    /// 食い違いを構造的に防ぐ）。
    /// </remarks>
    protected override void AppendCreateTable(StringBuilder sb, CreateTableStep step)
    {
        var e = step.Definition;
        sb.AppendLine($"CREATE TABLE {MySqlIdentifier.Quote(step.TableName)} (");

        // 列定義の末尾カンマ判定に「後続制約行の有無」が必要なため、制約行を先に組み立てる
        var constraintLines = TableConstraintLineBuilder.Build(
            e,
            step.TableName,
            MySqlIdentifier.Quote(step.TableName),
            MySqlIdentifier.QuoteSimple,
            name => $"`{MySqlIdentifier.Escape(name)}`",
            step.UniqueConstraintNames,
            IdentifierLimit,
            DialectName,
            UnsupportedFeature.Sync
        );

        for (var i = 0; i < e.Columns.Count; i++)
        {
            var col = e.Columns[i];

            // 計算列は式が図に無い＝ここで出すのは普通の列。手で式を足す必要があることを添える
            ComputedColumnComment.Append(sb, col, "    ");

            // 採番の定義は図に無い＝ここで出すのは普通の列。扱いの表が注記とする方言だけ書き添える
            IdentityColumnComment.Append(
                sb,
                col,
                MySqlTypeNotation.IsAutoNumber(col.DataType),
                "    ",
                DialectName,
                UnsupportedFeature.Sync
            );
            var line =
                $"    {MySqlIdentifier.QuoteSimple(col.Name)} {col.DataType} {SyncScriptBuilderHelper.GetNullabilityClause(col)}";

            // 後続のカラム行、または制約行（PRIMARY KEY / UNIQUE）が続く場合は区切りのカンマを付ける
            if (i < e.Columns.Count - 1 || constraintLines.Count > 0)
            {
                line += ",";
            }

            sb.AppendLine(line);
        }

        TableConstraintLineBuilder.Append(sb, constraintLines);

        sb.AppendLine(");");
    }

    /// <summary>ALTER TABLE ... ADD COLUMN（列追加）文を生成する</summary>
    protected override void AppendAddColumn(StringBuilder sb, AddColumnStep step)
    {
        var col = step.Column;

        // 計算列は式が図に無い＝ここで足すのは普通の列。手で式を足す必要があることを添える
        ComputedColumnComment.Append(sb, col, string.Empty);

        // 採番の定義は図に無い＝ここで足すのは普通の列。扱いの表が注記とする方言だけ書き添える
        IdentityColumnComment.Append(
            sb,
            col,
            MySqlTypeNotation.IsAutoNumber(col.DataType),
            string.Empty,
            DialectName,
            UnsupportedFeature.Sync
        );
        sb.AppendLine(
            $"ALTER TABLE {MySqlIdentifier.Quote(step.TableName)} "
                + $"ADD COLUMN {MySqlIdentifier.QuoteSimple(col.Name)} {BuildColumnDefinition(col)};"
        );
    }

    /// <summary>ALTER TABLE ... MODIFY COLUMN（列定義変更）文を生成する</summary>
    /// <remarks>
    /// <para>
    /// MySQL の MODIFY は列定義の完全再指定なので、定義は実行時点のカタログから再構成し
    /// （<see cref="AppendLiveColumnDefinitionLookup(StringBuilder, string, string, bool, string?, bool?)"/>）、
    /// 型と NULL 許容だけを図の値へ差し替える。DEFAULT / AUTO_INCREMENT / 照合順序と文字集合 / ON UPDATE / INVISIBLE /
    /// SRID / 生成列の式 / COMMENT は DB のまま保つ（図はこれらを持たず、MySQL の DDL は暗黙コミットで取り消せない）。
    /// COMMENT を DB の値で書くので、説明を変えるのは説明の同期の項目（SetColumnDescription）だけになる。
    /// </para>
    /// <para>
    /// 照合順序は、新しい型が文字列型のときだけ書き添える（JSON 型などへ変えるとき <c>COLLATE</c> を付けると文が通らない。
    /// 数値型は黙って無視する＝実 DB で確認）。
    /// 保った属性が新しい型に合わない（既定値 <c>'abc'</c> のまま <c>int</c> へ変える等）と、MODIFY は MySQL のエラーで失敗する。
    /// </para>
    /// <para>
    /// 実行時に列が無ければ失敗させる（選んだ列の変更が黙って何もしないのは誤り）。説明・列順の同期は、列が無ければ
    /// 何もしない（<see cref="AppendModifyColumnStatement"/>）。
    /// </para>
    /// <para>
    /// 型が変わる文は、ほかのデータベースの外部キーがこの列を参照しているときだけ、外部キーの検査を入れて流す
    /// （<see cref="AppendWithForeignKeyChecks"/>）。検査を切ったサーバーは、参照される列の長さや文字集合の変更を通し、両端の型が食い違った
    /// 外部キーを残す。いつも入れないのは、検査を切ったサーバーで今は通る変更（親の表が無い外部キーを持つ表の列・ほかのデータベースを参照する
    /// 側の列）を断ってしまうため。図に在る外部キーは、計画が先に外すのでここには残らない。
    /// </para>
    /// <para>
    /// NULL 許容だけが変わる文は、検査の有無で答えが変わらないので、入れずに流す。型が同じかは差分と同じ比べ方
    /// （<see cref="SyncDialectCapabilities.AreSameType"/>）で決め、変更前の列（<see cref="AlterColumnStep.OldColumn"/>）が無ければ変わるとみなす。
    /// </para>
    /// </remarks>
    protected override void AppendAlterColumn(StringBuilder sb, AlterColumnStep step)
    {
        if (
            step.OldColumn is { } old
            && MySqlProvider.Capabilities.AreSameType(old.DataType, step.Column.DataType)
        )
        {
            AppendAlterColumnStatements(sb, step);
            return;
        }

        var table = MySqlIdentifier.EscapeStringLiteral(
            MySqlIdentifier.TableNameOnly(step.TableName)
        );
        var column = MySqlIdentifier.EscapeStringLiteral(step.Column.Name);
        AppendWithForeignKeyChecks(
            sb,
            "IF(EXISTS(SELECT 1 FROM information_schema.KEY_COLUMN_USAGE k "
                + $"WHERE {SchemaPredicate("k.REFERENCED_TABLE_SCHEMA", step.TableName)} "
                + $"AND k.REFERENCED_TABLE_NAME = '{table}' AND k.REFERENCED_COLUMN_NAME = '{column}' "
                + "AND k.TABLE_SCHEMA <> DATABASE()), 1, @@SESSION.foreign_key_checks)",
            () => AppendAlterColumnStatements(sb, step)
        );
    }

    /// <summary>文の間だけ、セッションの外部キーの検査（<c>foreign_key_checks</c>）を変える</summary>
    /// <param name="sb">書き出し先</param>
    /// <param name="value">文の間の値（SQL の式）</param>
    /// <param name="append">文を書き出す処理</param>
    /// <remarks>
    /// <para>
    /// 元の値は変数に控えて戻す。<c>DEFAULT</c> では戻さない：MySQL は <c>foreign_key_checks</c> の <c>DEFAULT</c> を、サーバーの値の逆で入れる。
    /// </para>
    /// <para>
    /// 入れ子にしない（同じ変数を上書きして、元の値へ戻らなくなる）。文が断られると値は戻らないまま止まるが、後から流す SQL は別のセッションで
    /// 始まる（実行器は流すたびに接続を開き直す）。
    /// </para>
    /// </remarks>
    private static void AppendWithForeignKeyChecks(StringBuilder sb, string value, Action append)
    {
        sb.AppendLine("SET @quicker_fk_checks = @@SESSION.foreign_key_checks;");
        sb.AppendLine($"SET SESSION foreign_key_checks = {value};");
        append();
        sb.AppendLine("SET SESSION foreign_key_checks = @quicker_fk_checks;");
    }

    /// <summary>列の変更の文（外部キーの検査の囲みを除く）を生成する</summary>
    private static void AppendAlterColumnStatements(StringBuilder sb, AlterColumnStep step)
    {
        var col = step.Column;

        AppendLiveColumnDefinitionLookup(
            sb,
            step.TableName,
            col.Name,
            includeAutoIncrement: true,
            typeOverride: col.DataType,
            nullableOverride: ColumnNullability.AllowsNull(col)
        );
        AppendModifyColumnStatement(
            sb,
            step.TableName,
            col.Name,
            position: null,
            missingColumnFails: true
        );
    }

    /// <summary>主キー変更の解除フェーズ（旧主キー制約の DROP）文を生成する</summary>
    /// <remarks>
    /// <para>
    /// <c>ALTER TABLE ... DROP PRIMARY KEY</c> は主キーが無いテーブルに対してエラーになるため、
    /// <c>information_schema.TABLE_CONSTRAINTS</c> を逆引きし、主キーが在るときだけプリペアド動的 SQL で
    /// 実行する（無ければ無害な <c>DO 0</c>）。
    /// </para>
    /// <para>
    /// 主キーの列に <c>AUTO_INCREMENT</c> があると、主キーを外した瞬間にその列が索引を失い、素の
    /// <c>DROP PRIMARY KEY</c> はエラー 1075 になる。そこで実行時にその列を探し、その列で始まる別の索引が無ければ、実定義から
    /// <c>AUTO_INCREMENT</c> だけを除いた <c>MODIFY</c> と <c>DROP PRIMARY KEY</c> を 1 つの <c>ALTER</c> で実行する
    /// （別の索引が在れば断られないので、<c>AUTO_INCREMENT</c> を残して素の <c>DROP PRIMARY KEY</c> を流す）。
    /// <c>AUTO_INCREMENT</c> は図が持たない属性なので付け直さない（列定義変更の <c>MODIFY</c> が図に無い属性を
    /// 落とすのと同じ扱い。スクリプトに英語の注記を出す）。
    /// </para>
    /// </remarks>
    protected override void AppendDropPrimaryKey(StringBuilder sb, DropPrimaryKeyStep step)
    {
        // クォートした名前をプリペアド動的 SQL の文字列リテラルへ埋めるため、リテラルエスケープ込みのヘルパーを通す
        var table = MySqlIdentifier.QuoteForDynamicSql(step.TableName);
        var tableName = MySqlIdentifier.EscapeStringLiteral(
            MySqlIdentifier.TableNameOnly(step.TableName)
        );

        // 主キーの有無を information_schema で確かめてからプリペアド動的 SQL で外す。
        // 接続文字列に AllowUserVariables=true が付与されている前提（Executor 側で付与）。
        // SELECT ... INTO は該当行が無いとユーザー変数を書き換えないため、事前に NULL で初期化する。
        sb.AppendLine("SET @pk = NULL;");
        sb.AppendLine("SELECT tc.CONSTRAINT_NAME INTO @pk");
        sb.AppendLine("FROM information_schema.TABLE_CONSTRAINTS tc");
        sb.AppendLine(
            $"WHERE {SchemaPredicate("tc.CONSTRAINT_SCHEMA", step.TableName)} "
                + $"AND tc.TABLE_NAME = '{tableName}' "
                + "AND tc.CONSTRAINT_TYPE = 'PRIMARY KEY' LIMIT 1;"
        );

        // 旧主キーの AUTO_INCREMENT 列を探し、在れば AUTO_INCREMENT を除いた実定義を再構成する
        sb.AppendLine(
            "-- Note: AUTO_INCREMENT on an old primary key column is removed so that the primary key can be "
                + "dropped, unless another index starts with the column (the diagram does not model AUTO_INCREMENT)."
        );
        AppendAutoIncrementColumnLookup(
            sb,
            step.TableName,
            "c.COLUMN_KEY = 'PRI'",
            droppedIndex: "PRIMARY"
        );

        // 主キーが無ければ無害な DO 0。AUTO_INCREMENT の列が無ければ素の DROP PRIMARY KEY。
        // 在れば AUTO_INCREMENT を外す MODIFY と同じ ALTER で外す（列名は実行時の値なので終端の ` を二重化して埋める）
        sb.AppendLine(
            $"SET @sql = IF(@pk IS NULL, 'DO 0', {DropIndexExpression(table, "DROP PRIMARY KEY")});"
        );
        MySqlPreparedStatement.AppendExecute(sb);
    }

    /// <summary>
    /// 索引を外すと支えを失う <c>AUTO_INCREMENT</c> の列（<c>@ai</c>）と、<c>AUTO_INCREMENT</c> を除いた実定義（<c>@def</c>・<c>@cmt</c>）を
    /// 実行時に引く文を書き出す
    /// </summary>
    /// <remarks>
    /// その列で始まる別の索引が在れば、外しても断られないので、どちらも NULL のままにする（<c>AUTO_INCREMENT</c> を残す）。
    /// </remarks>
    /// <param name="sb">書き出す先</param>
    /// <param name="tableName">表名</param>
    /// <param name="columnPredicate">列を絞る述語（<c>information_schema.COLUMNS</c> の別名は <c>c</c>）</param>
    /// <param name="droppedIndex">外す索引の名前</param>
    private static void AppendAutoIncrementColumnLookup(
        StringBuilder sb,
        string tableName,
        string columnPredicate,
        string droppedIndex
    )
    {
        var table = MySqlIdentifier.EscapeStringLiteral(MySqlIdentifier.TableNameOnly(tableName));
        var index = MySqlIdentifier.EscapeStringLiteral(droppedIndex);

        sb.AppendLine("SET @ai = NULL;");
        sb.AppendLine("SELECT c.COLUMN_NAME INTO @ai");
        sb.AppendLine("FROM information_schema.COLUMNS c");
        sb.AppendLine(
            $"WHERE {SchemaPredicate("c.TABLE_SCHEMA", tableName)} "
                + $"AND c.TABLE_NAME = '{table}' "
                + $"AND {columnPredicate} AND INSTR(c.EXTRA, 'auto_increment') > 0"
        );
        sb.AppendLine(
            "  AND NOT EXISTS (SELECT 1 FROM information_schema.STATISTICS s "
                + "WHERE s.TABLE_SCHEMA = c.TABLE_SCHEMA AND s.TABLE_NAME = c.TABLE_NAME "
                + $"AND s.COLUMN_NAME = c.COLUMN_NAME AND s.SEQ_IN_INDEX = 1 AND s.INDEX_NAME <> '{index}') LIMIT 1;"
        );
        AppendLiveColumnDefinitionLookup(sb, tableName, null, includeAutoIncrement: false);
    }

    /// <summary>
    /// 索引を外す文の式（<see cref="AppendAutoIncrementColumnLookup"/> が列を引けたら、<c>AUTO_INCREMENT</c> を外す <c>MODIFY</c> と
    /// 同じ <c>ALTER</c> で外す。列名は実行時の値なので終端の <c>`</c> を二重化して埋める）
    /// </summary>
    /// <param name="table">動的 SQL の文字列リテラルへ埋めるクォート済みの表名</param>
    /// <param name="dropClause">索引を外す句（名前は動的 SQL の文字列リテラルへ埋める形）</param>
    private static string DropIndexExpression(string table, string dropClause) =>
        $"IF(@def IS NULL, 'ALTER TABLE {table} {dropClause}', "
        + $"CONCAT('ALTER TABLE {table} MODIFY COLUMN `', REPLACE(@ai, '`', '``'), '` ', @def, "
        + $"' COMMENT ', QUOTE(@cmt), ', {dropClause}'))";

    /// <summary>主キー変更の付与フェーズ（新主キー制約の ADD）文を生成する</summary>
    /// <remarks>
    /// 新しい主キー構成は文の主キーの列名（<see cref="AddPrimaryKeyStep.Columns"/>＝主キーの中の並びの順）で読む。
    /// MySQL の主キー名は <c>PRIMARY</c> 固定のため <c>CONSTRAINT</c> 名は指定しない。
    /// 主キー列が 1 つも無い場合（主キーの解除のみ）は付与文を出さない。
    /// </remarks>
    protected override void AppendAddPrimaryKey(StringBuilder sb, AddPrimaryKeyStep step)
    {
        var pks = step.Columns;

        // 新しい主キー列が無い（＝主キーの解除のみ）場合は付与文を出さない
        if (pks.Count == 0)
        {
            return;
        }

        var pkCols = string.Join(", ", pks.Select(MySqlIdentifier.QuoteSimple));
        sb.AppendLine(
            $"ALTER TABLE {MySqlIdentifier.Quote(step.TableName)} ADD PRIMARY KEY ({pkCols});"
        );
    }

    /// <summary>一意制約を追加する ALTER TABLE ... ADD CONSTRAINT ... UNIQUE 文を生成する</summary>
    protected override void AppendAddUniqueConstraint(
        StringBuilder sb,
        AddUniqueConstraintStep step
    )
    {
        if (step.Columns.Count == 0)
        {
            sb.AppendLine(SyncScriptBuilderHelper.BuildUniqueConstraintSkipComment(step));
            return;
        }

        var name = UniqueConstraintNaming.Resolve(
            step.Name,
            step.TableName,
            step.Columns,
            IdentifierLimit
        );
        var cols = string.Join(", ", step.Columns.Select(MySqlIdentifier.QuoteSimple));
        sb.AppendLine(
            $"ALTER TABLE {MySqlIdentifier.Quote(step.TableName)} ADD CONSTRAINT `{MySqlIdentifier.Escape(name)}` "
                + $"UNIQUE ({cols});"
        );
    }

    /// <summary>一意制約を削除する ALTER TABLE ... DROP INDEX 文を生成する</summary>
    /// <remarks>
    /// MySQL の一意制約は実体が一意インデックスで、<c>DROP CONSTRAINT</c> は 8.0.19 未満で受け付けられない。
    /// どの版でも通る <c>DROP INDEX</c> 構文を使う（制約名＝インデックス名）。
    /// <para>
    /// 先頭の列が <c>AUTO_INCREMENT</c> で、その列で始まるほかの索引が無いと、素の <c>DROP INDEX</c> はエラー 1075 になる。先頭の列を
    /// 同じ同期が消すとき（<see cref="DropUniqueConstraintStep.LeadingColumnDropped"/>）は、主キーの解除と同じ形で、列の
    /// <c>AUTO_INCREMENT</c> を外す <c>MODIFY</c> と 1 つの <c>ALTER</c> で外す。列が残るときは素の <c>DROP INDEX</c> だけを書く
    /// （図が持たない <c>AUTO_INCREMENT</c> を黙って消さない）。
    /// </para>
    /// </remarks>
    protected override void AppendDropUniqueConstraint(
        StringBuilder sb,
        DropUniqueConstraintStep step
    )
    {
        var name = UniqueConstraintNaming.Resolve(
            step.Name,
            step.TableName,
            step.Columns,
            IdentifierLimit
        );

        if (step.LeadingColumnDropped)
        {
            sb.AppendLine(
                "-- Note: AUTO_INCREMENT on the first column of this index is removed so that the index can be dropped "
                    + "(this script drops the column), unless another index starts with the column."
            );
            AppendAutoIncrementColumnLookup(
                sb,
                step.TableName,
                $"c.COLUMN_NAME = '{MySqlIdentifier.EscapeStringLiteral(step.Columns[0])}'",
                name
            );
            sb.AppendLine(
                "SET @sql = "
                    + DropIndexExpression(
                        MySqlIdentifier.QuoteForDynamicSql(step.TableName),
                        $"DROP INDEX {MySqlIdentifier.QuoteSimpleForDynamicSql(name)}"
                    )
                    + ";"
            );
            MySqlPreparedStatement.AppendExecute(sb);
            return;
        }

        sb.AppendLine(
            $"ALTER TABLE {MySqlIdentifier.Quote(step.TableName)} "
                + $"DROP INDEX {MySqlIdentifier.QuoteSimple(name)};"
        );
    }

    /// <summary>ALTER TABLE ... DROP COLUMN（列削除）文を生成する</summary>
    protected override void AppendDropColumn(StringBuilder sb, DropColumnStep step)
    {
        sb.AppendLine(
            $"ALTER TABLE {MySqlIdentifier.Quote(step.TableName)} "
                + $"DROP COLUMN {MySqlIdentifier.QuoteSimple(step.ColumnName)};"
        );
    }

    /// <summary>DROP TABLE（テーブル削除）文を生成する</summary>
    /// <remarks>
    /// いつも外部キーの検査を入れて流す（<see cref="AppendWithForeignKeyChecks"/>）。検査を切ったサーバーは、ほかのデータベースの外部キーに
    /// 参照される表も黙って消し、参照先の無い外部キーを残す。参照する側の表への権限が無くても断られるように、
    /// カタログは引かない（権限の無い表の外部キーは <c>information_schema</c> に出ない）。
    /// </remarks>
    protected override void AppendDropTable(StringBuilder sb, DropTableStep step) =>
        AppendWithForeignKeyChecks(
            sb,
            "1",
            () => sb.AppendLine($"DROP TABLE {MySqlIdentifier.Quote(step.TableName)};")
        );

    /// <summary>外部キー制約を追加する ALTER TABLE 文を生成する</summary>
    protected override void AppendAddForeignKey(StringBuilder sb, AddForeignKeyStep step)
    {
        var columnPairs = step.ColumnPairs;

        // 構成列が特定できない場合は不正な DDL を出さず、コメントでスキップを明示する
        if (columnPairs.Count == 0)
        {
            sb.AppendLine(SyncScriptBuilderHelper.BuildForeignKeySkipComment(step));
            return;
        }

        var childTbl = SchemaDiffService.NormalizeTable(step.ChildTable);
        var parentTbl = SchemaDiffService.NormalizeTable(step.ParentTable);
        var fkName = SyncScriptBuilderHelper.ForeignKeyNameToAdd(step, IdentifierLimit);
        var referentialActions = MySqlReferentialAction.BuildClause(step.OnDelete, step.OnUpdate);

        // InnoDB で効かない SET DEFAULT は句を省き、その旨を残す（DDL 生成と同じ注意コメント）
        if (MySqlReferentialAction.UsesSetDefault(step.OnDelete, step.OnUpdate))
        {
            sb.AppendLine(MySqlReferentialAction.SetDefaultNote);
        }

        // 複合外部キーは構成列を宣言順にカンマ区切りで並べる（単列なら従来と同一の出力）
        var childColumnList = string.Join(
            ", ",
            ForeignKeyColumnPairResolver
                .ChildColumns(columnPairs)
                .Select(MySqlIdentifier.QuoteSimple)
        );
        var parentColumnList = string.Join(
            ", ",
            ForeignKeyColumnPairResolver
                .ParentColumns(columnPairs)
                .Select(MySqlIdentifier.QuoteSimple)
        );

        MySqlForeignKeyStatement.Append(
            sb,
            childTbl,
            fkName,
            childColumnList,
            parentTbl,
            parentColumnList,
            referentialActions
        );
    }

    /// <summary>外部キー制約を削除する ALTER TABLE ... DROP FOREIGN KEY 文を生成する</summary>
    /// <remarks>
    /// 制約名が判明していれば直接 <c>DROP FOREIGN KEY</c> する。不明な場合は MySQL に DO ブロックが無いため、
    /// <c>information_schema.REFERENTIAL_CONSTRAINTS</c> から制約名を引いてプリペアド動的 SQL で削除する。
    /// FK が見つからない場合は <c>DO 0</c> を実行して無害に済ませる。
    /// </remarks>
    protected override void AppendDropForeignKey(StringBuilder sb, DropForeignKeyStep step)
    {
        var childTbl = SchemaDiffService.NormalizeTable(step.ChildTable);
        var parentTbl = SchemaDiffService.NormalizeTable(step.ParentTable);

        // 制約名が判明している場合は直接 DROP FOREIGN KEY する
        if (!string.IsNullOrWhiteSpace(step.Name))
        {
            sb.AppendLine(
                $"ALTER TABLE {MySqlIdentifier.Quote(childTbl)} "
                    + $"DROP FOREIGN KEY {MySqlIdentifier.QuoteSimple(step.Name)};"
            );
            AppendDropForeignKeyIndex(
                sb,
                childTbl,
                $"'{MySqlIdentifier.EscapeStringLiteral(step.Name)}'"
            );
            return;
        }

        // 制約名不明時は information_schema を逆引きしてプリペアド動的 SQL で削除する。
        // 接続文字列に AllowUserVariables=true が付与されている前提（Executor 側で付与）。
        var childName = MySqlIdentifier.EscapeStringLiteral(
            MySqlIdentifier.TableNameOnly(childTbl)
        );
        var parentName = MySqlIdentifier.EscapeStringLiteral(
            MySqlIdentifier.TableNameOnly(parentTbl)
        );
        // クォートした名前を CONCAT の文字列リテラルへ埋めるため、リテラルエスケープ込みのヘルパーを通す
        var childQuoted = MySqlIdentifier.QuoteForDynamicSql(childTbl);
        // 親がスキーマ修飾されているときだけ、参照先スキーマでも絞る（無修飾時の出力は従来どおり）
        var parentSchema = MySqlIdentifier.SchemaNameOnly(parentTbl) is null
            ? string.Empty
            : $" AND {SchemaPredicate("rc.UNIQUE_CONSTRAINT_SCHEMA", parentTbl)}";

        // SELECT ... INTO は該当行が無いとユーザー変数を書き換えないため、事前に NULL で初期化する
        // （初期化しないと 2 件目以降の削除が直前の FK 名を読んで別の制約を落とす）
        sb.AppendLine("SET @fk = NULL;");
        sb.AppendLine("SELECT rc.CONSTRAINT_NAME INTO @fk");
        sb.AppendLine("FROM information_schema.REFERENTIAL_CONSTRAINTS rc");
        // 同じ親子ペアに FK が 2 本ある構成では LIMIT 1 の取り出しが不定になるため、名前順で決定化する
        sb.AppendLine(
            $"WHERE {SchemaPredicate("rc.CONSTRAINT_SCHEMA", childTbl)} "
                + $"AND rc.TABLE_NAME = '{childName}' "
                + $"AND rc.REFERENCED_TABLE_NAME = '{parentName}'{parentSchema} "
                + "ORDER BY rc.CONSTRAINT_NAME LIMIT 1;"
        );
        // FK が見つからなければ無害な DO 0 を実行する。
        // 制約名は実行時の値なので、クォートの終端文字（`）は REPLACE で二重化してから埋める
        // （`a`b` 形の名前がバッククォートを閉じて構文エラーになるのを防ぐ）
        sb.AppendLine(
            $"SET @sql = IF(@fk IS NULL, 'DO 0', CONCAT('ALTER TABLE {childQuoted} "
                + "DROP FOREIGN KEY `', REPLACE(@fk, '`', '``'), '`'));"
        );
        MySqlPreparedStatement.AppendExecute(sb);
        AppendDropForeignKeyIndex(sb, childTbl, "@fk");
    }

    /// <summary>
    /// 外部キーを外すセクションの後に、同じ子表で後から外した外部キーがある外部キーについて、同じ名前の索引を確かめ直す
    /// </summary>
    /// <remarks>
    /// MySQL は同じ列の外部キー 2 本に 1 つの索引を共有させ、名前は片方の外部キーの名前になる。その外部キーを先に外す
    /// 時点ではもう 1 本が索引を使っているので外さず、もう 1 本の名前へ付け替える（<see cref="AppendDropForeignKeyIndex"/>）。
    /// 付け替える先の名前の索引が既にあると付け替えずに残し、もう 1 本を外した後も残る。
    /// 付け直しで参照する列の並びが変わると（参照先のキーの並びへの並べ替え）、新しい列の索引を同じ名前で作ろうとして
    /// エラー 1061 になり、DDL が暗黙コミットされるので外部キーが消えたまま残る。そこで、同じ子表の外部キーを外し終えた後に、
    /// 先に外した外部キーの名前の索引を同じ条件でもう一度確かめる。名前の分からない外部キーは、実行時に引いた名前が
    /// 残らないので対象にしない。
    /// </remarks>
    protected override void AppendSectionEnd(StringBuilder sb, StepSection section)
    {
        if (section.Kind != SchemaDiffKind.DropForeignKey)
        {
            return;
        }

        var drops = section.Steps.OfType<DropForeignKeyStep>().ToList();

        for (var i = 0; i < drops.Count; i++)
        {
            var step = drops[i];

            if (string.IsNullOrWhiteSpace(step.Name))
            {
                continue;
            }

            var childTbl = SchemaDiffService.NormalizeTable(step.ChildTable);
            var droppedLaterOnSameTable = drops
                .Skip(i + 1)
                .Any(later =>
                    SchemaNames.AreSame(
                        SchemaDiffService.NormalizeTable(later.ChildTable),
                        childTbl
                    )
                );

            if (droppedLaterOnSameTable)
            {
                AppendDropForeignKeyIndex(
                    sb,
                    childTbl,
                    $"'{MySqlIdentifier.EscapeStringLiteral(step.Name)}'"
                );
            }
        }
    }

    /// <summary>
    /// 外部キーを外した後に、MySQL がその外部キーのために作った同じ名前の索引が残っていれば、外すか、
    /// その索引に支えられている外部キーがあれば別の名前へ付け替える文を書き出す
    /// </summary>
    /// <param name="sb">書き出し先</param>
    /// <param name="childTbl">子テーブル</param>
    /// <param name="nameExpression">外部キーの名前を表す SQL の式（文字列リテラルか、実行時に引いたユーザー変数）</param>
    /// <remarks>
    /// <para>
    /// MySQL は外部キーの子列を先頭に持つ索引が無いと、外部キーと同じ名前の索引を自動で作り、外部キーを外しても
    /// その索引は残る。同じ名前の外部キーを別の列へ付け直す（作り直しで参照する列が変わる）と、新しい列の索引を同じ名前で
    /// 作ろうとしてエラー 1061 になり、DDL が暗黙コミットされるので外部キーが消えたまま残った。
    /// </para>
    /// <para>
    /// 対象は、外部キーと同じ名前で一意でない索引だけ（一意制約の索引は残す）。外すと支えを失う外部キーが無ければ外す。同じ列へ付け直す
    /// 場合は付け直しのときに MySQL が索引を作り直す。
    /// </para>
    /// <para>
    /// 支えを失う外部キーは、残っている外部キーのうち、列の全部が索引の先頭に入り（<see cref="ForeignKeysUsingIndex"/>）、同じ列を同じ並びで
    /// 先頭に持つほかの索引が無いもの（<see cref="NoOtherIndexSupports"/>）。この表が子の外部キーと、この表が参照される親の外部キー（ほかの表・
    /// 自己参照）の両方を見る。先頭の列だけが同じ外部キーは自分の索引を持つので数えない：数えると要らない索引を残して、付け直しがエラー 1061 になる。
    /// 支えを失う外部キーがあるのに索引を外す文は、エラー 1553 で断られる。
    /// </para>
    /// <para>
    /// 支えを失う外部キーがあれば、名前だけを空ける（同じ名前の外部キーを別の列へ付け直せる）。付け替える名前は、この表が子の外部キーで、その名前の
    /// 索引がまだ無いものの名前（名前順で最初。同じ列の外部キー 2 本は MySQL が 1 つの索引を共有させ、外部キーの名前を付けるので、残る 1 本の名前へ戻す）。
    /// 無ければ、表の名前と索引の列から決まる名前（<c>ix_表_ハッシュ</c>。表の名前は 40 文字までにして、名前の上限に収める）。その名前の索引も既にあれば何もしない。
    /// </para>
    /// <para>
    /// 外部キーのために作った索引と手で作った索引はカタログでは区別できないので、手で作った同じ名前の索引も外すか
    /// 付け替える。該当が無ければ何もしない。
    /// </para>
    /// </remarks>
    private static void AppendDropForeignKeyIndex(
        StringBuilder sb,
        string childTbl,
        string nameExpression
    )
    {
        var childName = MySqlIdentifier.EscapeStringLiteral(
            MySqlIdentifier.TableNameOnly(childTbl)
        );
        var childQuoted = MySqlIdentifier.QuoteForDynamicSql(childTbl);

        string IndexesOf(string alias) =>
            $"information_schema.STATISTICS {alias} WHERE {SchemaPredicate($"{alias}.TABLE_SCHEMA", childTbl)} "
            + $"AND {alias}.TABLE_NAME = '{childName}'";

        // SELECT ... INTO は該当行が無いとユーザー変数を書き換えないため、事前に初期化する。
        // @needed は索引を外すと支えを失う外部キーがあるか、@to は索引を残すときに付け替える名前
        sb.AppendLine("SET @ix = NULL;");
        sb.AppendLine("SET @to = NULL;");
        sb.AppendLine("SET @needed = 0;");
        sb.AppendLine(
            $"SELECT s.INDEX_NAME, CONCAT('ix_', LEFT('{childName}', 40), '_', "
                + "LEFT(SHA2(GROUP_CONCAT(s.COLUMN_NAME ORDER BY s.SEQ_IN_INDEX), 256), 8)) INTO @ix, @to"
        );
        sb.AppendLine(
            $"FROM {IndexesOf("s")} AND s.INDEX_NAME = {nameExpression} AND s.NON_UNIQUE = 1 GROUP BY s.INDEX_NAME;"
        );
        // この表が参照される親の外部キー（名前は付け替えに使わない）
        sb.AppendLine("SELECT 1 INTO @needed FROM (");
        sb.AppendLine(
            ForeignKeysUsingIndex(
                IndexesOf("s"),
                $"{SchemaPredicate("k.REFERENCED_TABLE_SCHEMA", childTbl)} AND k.REFERENCED_TABLE_NAME = '{childName}'",
                "k.REFERENCED_COLUMN_NAME"
            )
        );
        sb.AppendLine(
            $") f WHERE {NoOtherIndexSupports(IndexesOf("o"), "k.REFERENCED_COLUMN_NAME")} LIMIT 1;"
        );
        // この表が子の外部キー。まだ索引の無い名前を先に選ぶ
        sb.AppendLine(
            $"SELECT 1, IF(EXISTS (SELECT 1 FROM {IndexesOf("x")} AND x.INDEX_NAME = f.CONSTRAINT_NAME), @to, f.CONSTRAINT_NAME) "
                + "INTO @needed, @to FROM ("
        );
        sb.AppendLine(
            ForeignKeysUsingIndex(
                IndexesOf("s"),
                $"{SchemaPredicate("k.TABLE_SCHEMA", childTbl)} AND k.TABLE_NAME = '{childName}' AND k.REFERENCED_TABLE_NAME IS NOT NULL",
                "k.COLUMN_NAME"
            )
        );
        sb.AppendLine(
            $") f WHERE {NoOtherIndexSupports(IndexesOf("o"), "k.COLUMN_NAME")} "
                + $"ORDER BY EXISTS (SELECT 1 FROM {IndexesOf("x")} AND x.INDEX_NAME = f.CONSTRAINT_NAME), f.CONSTRAINT_NAME LIMIT 1;"
        );
        // 付け替える先の名前の索引が子表に既にあれば、付け替えずに何もしない
        sb.AppendLine(
            "SET @sql = CASE WHEN @ix IS NULL THEN 'DO 0' "
                + $"WHEN @needed = 0 THEN CONCAT('ALTER TABLE {childQuoted} "
                + "DROP INDEX `', REPLACE(@ix, '`', '``'), '`') "
                + $"WHEN EXISTS (SELECT 1 FROM {IndexesOf("x")} AND x.INDEX_NAME = @to) THEN 'DO 0' "
                + $"ELSE CONCAT('ALTER TABLE {childQuoted} RENAME INDEX `', "
                + "REPLACE(@ix, '`', '``'), '` TO `', REPLACE(@to, '`', '``'), '`') END;"
        );
        MySqlPreparedStatement.AppendExecute(sb);
    }

    /// <summary>列の全部が、片付ける索引の先頭に入る外部キーを引く問い合わせ（列の並びは問わない）</summary>
    /// <param name="indexes">索引の表（<c>s</c>）と、その表の絞り込み</param>
    /// <param name="foreignKeys">外部キー（<c>k</c>）の絞り込み</param>
    /// <param name="column">外部キーの、この表の側の列</param>
    /// <remarks>
    /// 索引の列は重ならないので、外部キーの列がどれも索引に在り、その位置の最大が列の数と同じなら、索引の先頭をちょうど占める。列名は、
    /// 子の側と親の側で照合順序が違いうるので、同じ文字集合へそろえて比べる。
    /// </remarks>
    private static string ForeignKeysUsingIndex(
        string indexes,
        string foreignKeys,
        string column
    ) =>
        "SELECT k.CONSTRAINT_SCHEMA, k.TABLE_NAME, k.CONSTRAINT_NAME, COUNT(*) AS n "
        + $"FROM information_schema.KEY_COLUMN_USAGE k LEFT JOIN (SELECT s.COLUMN_NAME, s.SEQ_IN_INDEX FROM {indexes} "
        + $"AND s.INDEX_NAME = @ix) i ON {SameColumn("i.COLUMN_NAME", column)} "
        + $"WHERE {foreignKeys} GROUP BY k.CONSTRAINT_SCHEMA, k.TABLE_NAME, k.CONSTRAINT_NAME "
        + "HAVING COUNT(i.SEQ_IN_INDEX) = COUNT(*) AND MAX(i.SEQ_IN_INDEX) = COUNT(*)";

    /// <summary>外部キー（<c>f</c>）の列を、同じ並びで先頭に持つほかの索引が無いか</summary>
    /// <param name="indexes">索引の表（<c>o</c>）と、その表の絞り込み</param>
    /// <param name="column">外部キーの、この表の側の列</param>
    /// <remarks>外部キーを支えるのは、列の全体を並べる索引だけ（列の頭だけの索引・全文索引・空間索引は支えない）。</remarks>
    private static string NoOtherIndexSupports(string indexes, string column) =>
        "NOT EXISTS (SELECT o.INDEX_NAME FROM information_schema.KEY_COLUMN_USAGE k "
        + $"JOIN (SELECT o.INDEX_NAME, o.COLUMN_NAME, o.SEQ_IN_INDEX FROM {indexes} AND o.INDEX_NAME <> @ix "
        + $"AND o.SUB_PART IS NULL AND o.INDEX_TYPE = 'BTREE') o ON o.SEQ_IN_INDEX = k.ORDINAL_POSITION AND {SameColumn("o.COLUMN_NAME", column)} "
        + "WHERE k.CONSTRAINT_SCHEMA = f.CONSTRAINT_SCHEMA AND k.TABLE_NAME = f.TABLE_NAME AND k.CONSTRAINT_NAME = f.CONSTRAINT_NAME "
        + "AND k.REFERENCED_TABLE_NAME IS NOT NULL GROUP BY o.INDEX_NAME HAVING COUNT(*) = f.n)";

    /// <summary>2 つの列名が同じか（文字集合をそろえて比べる）</summary>
    private static string SameColumn(string left, string right) =>
        $"CONVERT({left} USING utf8mb4) = CONVERT({right} USING utf8mb4)";

    // ---------------- 説明 (COMMENT) ----------------

    /// <summary>テーブルの説明（ALTER TABLE ... COMMENT）設定文を生成する</summary>
    /// <remarks>新値が空なら空文字コメントを設定して説明を削除する。</remarks>
    protected override void AppendSetTableDescription(
        StringBuilder sb,
        SetTableDescriptionStep step
    )
    {
        var newVal = DescriptionText.Normalize(step.NewDescription);
        sb.AppendLine(
            $"ALTER TABLE {MySqlIdentifier.Quote(step.TableName)} "
                + $"COMMENT = '{MySqlIdentifier.EscapeStringLiteral(newVal)}';"
        );
    }

    /// <summary>カラムの説明を、実行時に再構成した列定義の MODIFY COLUMN で設定する文を生成する</summary>
    /// <remarks>
    /// 列定義はモデルからではなく <c>information_schema</c> から実行時点の実定義として再構成し
    /// （<see cref="AppendLiveColumnDefinitionLookup"/>）、末尾の COMMENT だけを新しい値へ差し替える。
    /// 新値は生成時に確定するため <c>@cmt</c> へ代入し、リテラル化は実行時の <c>QUOTE()</c> が担う。
    /// </remarks>
    protected override void AppendSetColumnDescription(
        StringBuilder sb,
        SetColumnDescriptionStep step
    )
    {
        var columnName = step.ColumnName;
        AppendLiveColumnDefinitionLookup(sb, step.TableName, columnName);

        // ライブ再構成が拾った既存コメントを、同期する新しい説明で上書きする（順序が逆だと新値が消える）。
        // QUOTE() が実行時に安全な文字列リテラルへ再引用するため、ここでのエスケープは SET 文の 1 段だけ
        var newVal = MySqlIdentifier.EscapeStringLiteral(
            DescriptionText.Normalize(step.NewDescription)
        );
        sb.AppendLine($"SET @cmt = '{newVal}';");
        AppendModifyColumnStatement(sb, step.TableName, columnName, position: null);
    }

    // ---------------- 実行時の列定義再構成（ライブ再構成） ----------------

    /// <summary>
    /// <c>information_schema.COLUMNS</c> から実行時点の列定義を再構成し、ユーザー変数
    /// <c>@def</c>（COMMENT を除く列定義）と <c>@cmt</c>（現在のコメント）へ入れる文を書き出す
    /// </summary>
    /// <remarks>
    /// <para>
    /// MySQL の <c>MODIFY COLUMN</c> は列定義の完全再指定なので、モデルが持つ型・NULL 制約だけから
    /// 復元すると実 DB にある DEFAULT / AUTO_INCREMENT / 照合順序 / ON UPDATE / INVISIBLE / SRID /
    /// 生成列が消える。MySQL の DDL は暗黙コミットで取り消せないため、実行時点のカタログから
    /// 定義を組み立て直し、変えたい末尾句（COMMENT・位置）だけを差し替える。
    /// </para>
    /// <para>
    /// <b>2 段構えの理由</b>: <c>GENERATION_EXPRESSION</c> と式既定の <c>COLUMN_DEFAULT</c> は
    /// 「文字列リテラル用にエスケープした形」（<c>'</c> → <c>\'</c>・<c>\</c> → <c>\\</c>）で格納されており、
    /// そのまま SQL へ埋めると構文エラーになる。<c>REPLACE</c> の逐次適用では
    /// <c>\\'</c> の並びを正しく解けないため、リテラルとして 1 度パースさせて復元する
    /// （サーバー自身のパーサを使うので規則が二重定義にならない）。
    /// </para>
    /// <para>
    /// 列が実行時に存在するかは <c>@exists</c> が持つ（行が引けたときだけ 1 が入る）。存在しなければ
    /// 呼び出し側が無害な <c>DO 0</c> へ分岐する（生成時の静的なスキップコメントでは実行時の存否を
    /// 語れない）。<c>@exists</c> と <c>@def</c> を分けるのは、<c>@def</c> の <c>NULL</c> だけでは
    /// 「列が無い」と「列は在るのに再構成できなかった」を区別できず、後者を無言で成功にしてしまうため。
    /// </para>
    /// </remarks>
    private static void AppendLiveColumnDefinitionLookup(
        StringBuilder sb,
        string tableName,
        string columnName
    ) => AppendLiveColumnDefinitionLookup(sb, tableName, columnName, includeAutoIncrement: true);

    /// <summary>
    /// <see cref="AppendLiveColumnDefinitionLookup(StringBuilder, string, string)"/> の本体
    /// </summary>
    /// <remarks>
    /// カタログが正しく返さない既定値（<c>@lit</c>）は、カタログの表記でなく列から読んだ値（<see cref="AppendLiteralDefaultLookup"/>）で書く。
    /// 式は、カタログが返した文字の並びを元の式へ戻してから書く（<see cref="AppendRestoreExpression"/>）。
    /// </remarks>
    /// <param name="columnName">
    /// 列名。<c>null</c> なら実行時に引いた <c>AUTO_INCREMENT</c> の列（<c>@ai</c>。既定値を持てない列なので、既定値の読み直しは書かない）
    /// </param>
    /// <param name="includeAutoIncrement">
    /// 再構成した定義に <c>AUTO_INCREMENT</c> を残すか。主キーを外す前にその列から外したいときだけ <c>false</c>
    /// </param>
    /// <param name="typeOverride">
    /// 型を DB の <c>COLUMN_TYPE</c> の代わりにこの表記にする（列の変更）。<c>null</c> なら DB の型のまま。
    /// 新しい型が文字列型でなければ照合順序を書き添えない
    /// </param>
    /// <param name="nullableOverride">NULL 許容を DB の値の代わりにこの値にする（列の変更）。<c>null</c> なら DB のまま</param>
    private static void AppendLiveColumnDefinitionLookup(
        StringBuilder sb,
        string tableName,
        string? columnName,
        bool includeAutoIncrement,
        string? typeOverride = null,
        bool? nullableOverride = null
    )
    {
        var table = MySqlIdentifier.EscapeStringLiteral(MySqlIdentifier.TableNameOnly(tableName));
        // カタログ検索は素の名前を文字列リテラルとして渡す（クォートではなくリテラルエスケープ）
        var columnNameExpression = columnName is null
            ? "@ai"
            : $"'{MySqlIdentifier.EscapeStringLiteral(columnName)}'";
        var where =
            $"WHERE {SchemaPredicate("c.TABLE_SCHEMA", tableName)} AND c.TABLE_NAME = '{table}' "
            + $"AND c.COLUMN_NAME = {columnNameExpression} LIMIT 1;";

        // SELECT ... INTO は該当行が無いとユーザー変数を書き換えないため、事前に初期化する
        // （初期化しないと 2 列目以降が直前の列の定義を読んで別の列の属性を焼き付ける）。
        // @exists はその性質をそのまま使った存在フラグ＝行が引けたときだけ 1 が書き込まれる
        sb.AppendLine("SET @gen = '';");
        sb.AppendLine("SET @dfx = '';");
        sb.AppendLine("SET @cmt = '';");
        sb.AppendLine("SET @exists = 0;");
        sb.AppendLine("SET @lit = 0;");

        // 1 段目: エスケープ済みで格納されている生成列の式・式既定と、現在のコメントを取り出す
        sb.AppendLine(
            "SELECT 1, c.GENERATION_EXPRESSION, "
                + "IF(INSTR(c.EXTRA, 'DEFAULT_GENERATED') > 0, IFNULL(c.COLUMN_DEFAULT, ''), ''), "
                + $"c.COLUMN_COMMENT, {UnreadableLiteralDefault}"
        );
        sb.AppendLine("INTO @exists, @gen, @dfx, @cmt, @lit");
        sb.AppendLine("FROM information_schema.COLUMNS c");
        sb.AppendLine(where);

        // エスケープされた 2 つの式を、文字列リテラルとして 1 度パースさせて元の SQL 片へ戻す
        sb.AppendLine(
            "SET @sql = CONCAT('SELECT ''', IFNULL(@gen, ''), ''', ''', "
                + "IFNULL(@dfx, ''), ''' INTO @gen, @dfx');"
        );
        MySqlPreparedStatement.AppendExecute(sb);
        AppendRestoreExpression(sb, "@gen");
        AppendRestoreExpression(sb, "@dfx");

        if (columnName is not null)
        {
            AppendLiteralDefaultLookup(sb, tableName, columnName);
        }

        // 2 段目: 復元した式を織り込みつつ列定義（COMMENT を除く）を組み立てる
        sb.AppendLine("SET @def = NULL;");
        sb.AppendLine("SELECT CONCAT(");
        sb.AppendLine(
            typeOverride is null ? "c.COLUMN_TYPE," : TypeOverrideExpression(typeOverride)
        );
        // 照合順序は文字列型にだけ付く（非文字列型は COLLATION_NAME が NULL）。型を変えるときは、新しい型が
        // 文字列型のときだけ書き添える（JSON 型などへ変えるときに COLLATE を付けると文が通らない）。新しい型の表記が
        // 文字集合か照合順序を書いていれば、今の照合順序はその文字集合の物と限らないので書き添えない
        sb.AppendLine(
            typeOverride is null
            || (IsStringType(typeOverride) && !SpecifiesCharacterSet(typeOverride))
                ? "IF(c.COLLATION_NAME IS NULL, '', CONCAT(' COLLATE ', c.COLLATION_NAME)),"
                : "'',"
        );
        // 生成列は式と VIRTUAL / STORED の別を復元する（DEFAULT_GENERATED とは別物なので文字列判定を分ける）
        sb.AppendLine(
            "IF(@gen = '', '', CONCAT(' GENERATED ALWAYS AS (', @gen, ') ', "
                + $"IF({MySqlSchemaImporter.IsStoredGeneratedSql}, 'STORED', 'VIRTUAL'))),"
        );
        sb.AppendLine(
            nullableOverride switch
            {
                null => "IF(c.IS_NULLABLE = 'YES', ' NULL', ' NOT NULL'),",
                true => "' NULL',",
                false => "' NOT NULL',",
            }
        );
        // 空間列は空間参照系を保つ（SRS_ID が非 NULL のときだけ SRID を付ける）
        sb.AppendLine("IF(c.SRS_ID IS NULL, '', CONCAT(' SRID ', c.SRS_ID)),");
        // DEFAULT は 4 分岐。CURRENT_TIMESTAMP の判定を DEFAULT_GENERATED より先に置くのは、
        // DEFAULT CURRENT_TIMESTAMP にも EXTRA へ DEFAULT_GENERATED が付くため（実測: 8.0.46 / 8.4）。
        // 先に判定しないと式既定として ' DEFAULT (CURRENT_TIMESTAMP(6))' の括弧付きで出力され、
        // MySQL がこれを now(6) へ正規化してカタログ上の既定表記が黙って変わる。
        // 小数秒の桁は列の型と同じでないと DB が断るので、型を変えるときは新しい型の桁で書く（式の既定値の桁は違ってよい）
        var currentTimestamp = CurrentTimestampOf(typeOverride);
        sb.AppendLine("IF(c.COLUMN_DEFAULT IS NULL, '',");
        sb.AppendLine(
            "IF(c.DATA_TYPE IN ('timestamp', 'datetime') "
                + "AND (UPPER(c.COLUMN_DEFAULT) = 'CURRENT_TIMESTAMP' "
                + "OR UPPER(c.COLUMN_DEFAULT) LIKE 'CURRENT\\_TIMESTAMP(%)'), "
                + (
                    currentTimestamp is null
                        ? "CONCAT(' DEFAULT ', c.COLUMN_DEFAULT),"
                        : $"' DEFAULT {currentTimestamp}',"
                )
        );
        sb.AppendLine(
            "IF(INSTR(c.EXTRA, 'DEFAULT_GENERATED') > 0, CONCAT(' DEFAULT (', @dfx, ')'),"
        );
        // カタログが正しく返さないリテラルは、列から読んだバイト列を 16 進で書く。文字列には列の文字集合を添える
        // （添えないとバイト列になり、数値の列へ変えるときに別の値と読まれる）。binary(n) へ変えるときは、
        // 0x00 で詰めた分を落とす（詰めたまま短い型へ書くと、既定値が長すぎるとして断られる）
        var bytes = IsFixedBinary(typeOverride) ? "TRIM(TRAILING '00' FROM @dfb)" : "@dfb";
        sb.AppendLine(
            "IF(@lit = 1, CONCAT(' DEFAULT ', IF(c.CHARACTER_SET_NAME IS NULL, '', CONCAT('_', c.CHARACTER_SET_NAME, ' ')), "
                + $"'x''', {bytes}, ''''),"
        );
        // BIT は b'1' 形で格納されているので生出力する（QUOTE すると文字列 "b'1'" に化ける）。
        // BLOB / TEXT / GEOMETRY / JSON はリテラル既定を持てず（ERROR 1101）式既定のみなので、
        // DEFAULT_GENERATED の分岐で足りる
        sb.AppendLine("IF(c.DATA_TYPE = 'bit', CONCAT(' DEFAULT ', c.COLUMN_DEFAULT),");
        sb.AppendLine("CONCAT(' DEFAULT ', QUOTE(c.COLUMN_DEFAULT))))))),");
        sb.AppendLine("IF(INSTR(c.EXTRA, 'INVISIBLE') > 0, ' INVISIBLE', ''),");
        sb.AppendLine(
            includeAutoIncrement
                ? "IF(INSTR(c.EXTRA, 'auto_increment') > 0, ' AUTO_INCREMENT', ''),"
                : "'',"
        );
        // ON UPDATE は精度込みで EXTRA から取る。EXTRA には後続の属性（INVISIBLE）が並び得るため
        // 最初の空白までで切る（ON UPDATE の値そのものは空白を含まない）
        sb.AppendLine(
            currentTimestamp is null
                ? "IF(INSTR(c.EXTRA, 'on update ') > 0, CONCAT(' ON UPDATE ', "
                    + "SUBSTRING_INDEX(SUBSTRING(c.EXTRA, INSTR(c.EXTRA, 'on update ') + 10), ' ', 1)), '')"
                : $"IF(INSTR(c.EXTRA, 'on update ') > 0, ' ON UPDATE {currentTimestamp}', '')"
        );
        sb.AppendLine(") INTO @def");
        sb.AppendLine("FROM information_schema.COLUMNS c");
        sb.AppendLine(where);
    }

    /// <summary>
    /// カタログが正しく返さないリテラルの既定値か（1 か 0。<c>information_schema.COLUMNS c</c> の行で評価する）
    /// </summary>
    /// <remarks>
    /// バイト列の既定値は最初の 0x00 で切れて返る。文字列の既定値は、基本多言語面の外の文字が <c>?</c> で返る。本当の <c>?</c> と
    /// 区別できないので、<c>?</c> を含むものは全部、列から読み直す。ほかのリテラルはカタログの表記のまま正しい。
    /// </remarks>
    private const string UnreadableLiteralDefault =
        "c.COLUMN_DEFAULT IS NOT NULL AND INSTR(c.EXTRA, 'DEFAULT_GENERATED') = 0 "
        + "AND (c.DATA_TYPE IN ('binary', 'varbinary') "
        + "OR (c.DATA_TYPE IN ('char', 'varchar', 'enum', 'set') AND INSTR(c.COLUMN_DEFAULT, '?') > 0))";

    /// <summary>カタログが返した式（ユーザー変数）を、元の式へ戻す文を書き出す</summary>
    /// <remarks>
    /// <para>
    /// <c>information_schema</c> は、既定値の式と生成列の式の UTF-8 のバイト列を、1 バイト 1 文字にして返す（<c>é</c> は 2 文字、
    /// 列名も同じ）。文字をバイトへ戻し、UTF-8 として読み直すと元の式になる。リテラルの既定値は 1 文字ずつ正しく返るので、これを通さない
    /// （本当に <c>Ã©</c> と書いた既定値を変えてしまう）。
    /// </para>
    /// <para>
    /// 1 バイトに収まらない文字があるか、UTF-8 として読めなければ NULL にする。列の定義の全体が NULL になり、書き直す文は失敗して止まる
    /// （化けた式を書き込まない）。バイト列を比べ直すのは、<c>sql_mode</c> が厳格でない接続では、読めないバイト列の変換が NULL でなく
    /// 途中で切れた文字列を返すため（切れた式の文が断られることは、実 DB で流して確かめていない）。この条件に当たる列の変更は、取込の事実から計画が前もって外す。
    /// </para>
    /// </remarks>
    /// <param name="sb">書き出し先</param>
    /// <param name="variable">式を持つユーザー変数（<c>@gen</c> / <c>@dfx</c>）</param>
    private static void AppendRestoreExpression(StringBuilder sb, string variable)
    {
        sb.AppendLine($"SET @hex = HEX(CONVERT({variable} USING utf16));");
        sb.AppendLine("SET @raw = REGEXP_REPLACE(@hex, '00(..)', '$1');");
        // どの文字も 1 バイトに収まるときだけ、長さがちょうど半分になる
        sb.AppendLine(
            $"SET {variable} = IF(LENGTH(@raw) * 2 = LENGTH(@hex), CONVERT(UNHEX(@raw) USING utf8mb4), NULL);"
        );
        sb.AppendLine($"SET {variable} = IF(HEX({variable}) = @raw, {variable}, NULL);");
    }

    /// <summary>カタログが正しく返さないリテラルの既定値（<c>@lit</c>）を、列から 16 進（<c>@dfb</c>）で読む文を書き出す</summary>
    /// <remarks>
    /// 読む形が 2 つ要るのは、行のある表と空の表の両方で正しく、行の多い表で全行を数えないため：行があれば 1 行目で読み、
    /// 無ければ（<c>@dfb</c> が NULL のまま）集計で 1 行を作って読む。
    /// </remarks>
    private static void AppendLiteralDefaultLookup(
        StringBuilder sb,
        string tableName,
        string columnName
    )
    {
        var table = MySqlIdentifier.QuoteForDynamicSql(tableName);
        var column = MySqlIdentifier.QuoteSimpleForDynamicSql(columnName);

        sb.AppendLine("SET @dfb = NULL;");
        sb.AppendLine(
            $"SET @sql = IF(@lit = 1, 'SELECT HEX(DEFAULT({column})) INTO @dfb FROM {table} LIMIT 1', 'DO 0');"
        );
        MySqlPreparedStatement.AppendExecute(sb);
        sb.AppendLine(
            "SET @sql = IF(@lit = 1 AND @dfb IS NULL, "
                + $"'SELECT HEX(ANY_VALUE(DEFAULT({column}))), COUNT(*) INTO @dfb, @n FROM {table}', 'DO 0');"
        );
        MySqlPreparedStatement.AppendExecute(sb);
    }

    /// <summary>
    /// 再構成済みの <c>@def</c> / <c>@cmt</c> から <c>MODIFY COLUMN</c> をプリペアド動的 SQL で実行する文を書き出す
    /// </summary>
    /// <param name="position">
    /// 位置指定句（<c>" AFTER `x`"</c> / <c>" FIRST"</c>。動的 SQL のリテラル内へ入るため
    /// 識別子はリテラルエスケープ済みであること）。位置を変えないときは <c>null</c>
    /// </param>
    /// <param name="missingColumnFails">
    /// 実行時に列が無いとき失敗させるか。列の変更（AlterColumn）は <c>true</c>＝選んだ変更が黙って何もしないのは誤り。
    /// 説明・列順の同期は <c>false</c>＝無害な <c>DO 0</c>（その列が無ければ変えるものも無い）
    /// </param>
    private static void AppendModifyColumnStatement(
        StringBuilder sb,
        string tableName,
        string columnName,
        string? position,
        bool missingColumnFails = false
    )
    {
        // クォートした名前を CONCAT の文字列リテラルへ埋めるため、リテラルエスケープ込みのヘルパーを通す
        var table = MySqlIdentifier.QuoteForDynamicSql(tableName);
        var column = MySqlIdentifier.QuoteSimpleForDynamicSql(columnName);
        var positionArg = position is null ? string.Empty : $", '{position}'";
        // 失敗文の本文（固定文は英語が正本）。PREPARE が構文エラーで落ちることで確実に中断させる
        var failure = MySqlIdentifier.EscapeStringLiteral(
            $"QuickER sync: {tableName}.{columnName} definition could not be rebuilt"
        );
        var missing = missingColumnFails
            ? "'"
                + MySqlIdentifier.EscapeStringLiteral(
                    $"QuickER sync: {tableName}.{columnName} does not exist"
                )
                + "'"
            : "'DO 0'";

        // 3 分岐にするのは、@def が NULL になる理由が 2 通りあり意味が正反対だから。
        //   列が実行時に無い（@exists = 0）  → 何もしないのが正しい＝無害な DO 0
        //   列は在るのに再構成できた定義が NULL（@exists = 1）→ 列順同期なら移動列の 1 本だけが
        //     畳まれて中途半端な列順のまま「成功」になる。実行できない文を組み立てて必ず失敗させる
        //     （SIGNAL はプリペアド文では使えない＝ERROR 1295。エラー文へ本文がそのまま載る形を採る）
        sb.AppendLine(
            $"SET @sql = IF(@def IS NOT NULL, CONCAT('ALTER TABLE {table} "
                + $"MODIFY COLUMN {column} ', @def, ' COMMENT ', QUOTE(@cmt){positionArg}), "
                + $"IF(@exists = 0, {missing}, '{failure}'));"
        );
        MySqlPreparedStatement.AppendExecute(sb);
    }

    // ---------------- 列順変更 (MODIFY ... AFTER) ----------------

    /// <summary>ネイティブ列順変更（<c>ALTER TABLE ... MODIFY COLUMN ... AFTER</c>）を生成する</summary>
    /// <remarks>
    /// <para>
    /// テーブルごとに見出しコメントを付け、各列を「直前に置く列の直後（先頭なら <c>FIRST</c>）」へ移す
    /// <c>MODIFY COLUMN</c> を出力する。位置しか変えない操作なので、列定義は
    /// <see cref="AppendLiveColumnDefinitionLookup"/> で実 DB から再構成し、COMMENT もライブの値
    /// （<c>@cmt</c>）を温存する（モデル再指定では図に無い列属性を落とす）。
    /// </para>
    /// <para>
    /// MySQL の <c>MODIFY</c> による位置変更は内部的にテーブルコピー（メタデータのみの高速 DDL にはならない）
    /// になり得る点に注意する。移動列数はプランナーが最長増加部分列で最小化している。
    /// </para>
    /// </remarks>
    protected override void AppendReorders(StringBuilder sb, SyncPlan plan)
    {
        foreach (var reorder in plan.Reorders)
        {
            // 見出し（固定文は英語が正本）。テーブル名は自由入力なので改行・制御文字を畳む
            sb.AppendLine(
                $"-- ===== ReorderColumns: {SqlComment.Sanitize(reorder.TableName)} ====="
            );

            foreach (var move in reorder.Moves)
            {
                // AfterColumn が null なら先頭（FIRST）、それ以外は指定列の直後（AFTER 列名）。
                // 位置句は動的 SQL のリテラル内へ入るため識別子はリテラルエスケープ込みでクォートする
                var position = move.AfterColumn is null
                    ? " FIRST"
                    : $" AFTER {MySqlIdentifier.QuoteSimpleForDynamicSql(move.AfterColumn)}";

                AppendLiveColumnDefinitionLookup(sb, reorder.TableName, move.Column.Name);
                AppendModifyColumnStatement(sb, reorder.TableName, move.Column.Name, position);
            }

            sb.AppendLine();
        }
    }

    /// <summary>列の変更で書く新しい型の式（<c>CONCAT</c> の 1 引数）</summary>
    /// <remarks>
    /// <para>
    /// 図の綴りをそのまま書く。national 系の綴り（<c>nchar</c>・<c>nvarchar</c>・<c>national char</c>・<c>national varchar</c>）だけは、
    /// 照合順序を持つ列（文字列の列）なら national の付かない同じ型（<see cref="MySqlTypeNotation.Normalize"/>）で書く。
    /// national 系は文字集合 utf8mb3 の指定を兼ねるので、続けて書く列の今の照合順序が utf8mb3 のものでなければ MySQL が文を断る。
    /// 文字集合は照合順序から決まるので、utf8mb4 の列は utf8mb4、utf8mb3 の列は utf8mb3 のまま残る。
    /// </para>
    /// <para>
    /// 照合順序を持たない列（数値など）を変えるときは、保つ文字集合が無い。図の綴りのまま書き、同じ綴りで列を作ったときと同じ
    /// utf8mb3 になる。
    /// </para>
    /// <para>
    /// 採番の略記（<c>serial</c>）は列の型の名前でない（採番と一意制約の指定を含む）ので、MySQL が作る型（<c>bigint unsigned</c>）で書く。
    /// </para>
    /// </remarks>
    private static string TypeOverrideExpression(string type)
    {
        var plain = MySqlTypeNotation.Normalize(type);
        var written = MySqlTypeNotation.IsAutoNumber(type) ? plain : type;
        var literal = $"'{MySqlIdentifier.EscapeStringLiteral(written)}'";

        return MySqlTypeNotation.IsNationalType(type) && IsStringType(plain)
            ? $"IF(c.COLLATION_NAME IS NULL, {literal}, '{MySqlIdentifier.EscapeStringLiteral(plain)}'),"
            : $"{literal},";
    }

    /// <summary>型の表記が文字列型（照合順序を持てる型）か</summary>
    /// <remarks>
    /// 判定は括弧より前の基本の名前を、空白をそろえて別名（<see cref="MySqlTypeNotation.TypeNameAliases"/>）を解いてから行う
    /// （<c>varchar(20)</c> / <c>enum('a','b')</c> / <c>national char(3)</c>）。後ろに付く <c>byte</c> は見ない
    /// （<see cref="SpecifiesCharacterSet"/> が照合順序の指定とみなす）。
    /// </remarks>
    private static bool IsStringType(string type)
    {
        var name = TypeNotationParts.NormalizeSpacing(type.Split('(')[0]).ToLowerInvariant();

        return MySqlTypeNotation.ResolveAlias(name)
            is "char"
                or "varchar"
                or "tinytext"
                or "text"
                or "mediumtext"
                or "longtext"
                or "enum"
                or "set";
    }

    /// <summary>新しい型が日時の型なら、その小数秒の桁で書いた今の時刻（ほかの型・型を変えないときは <c>null</c>）</summary>
    private static string? CurrentTimestampOf(string? type)
    {
        if (type is null || DateTimeTypePattern.Match(type) is not { Success: true } match)
        {
            return null;
        }

        var precision = match.Groups[1].Value.TrimStart('0');

        return precision.Length == 0 ? "CURRENT_TIMESTAMP" : $"CURRENT_TIMESTAMP({precision})";
    }

    /// <summary>新しい型が、短い値を 0x00 で詰めるバイト列（<c>binary(n)</c>）か</summary>
    private static bool IsFixedBinary(string? type) =>
        type is not null
        && TypeNotationParts
            .NormalizeSpacing(MySqlTypeNotation.ResolveSpelling(type).Split('(')[0])
            .Equals("binary", StringComparison.OrdinalIgnoreCase);

    /// <summary>文字列型の表記が、文字集合か照合順序を書いているか（選択肢の文字列の中は見ない）</summary>
    private static bool SpecifiesCharacterSet(string type) =>
        CharacterSetPattern.IsMatch(QuotedTextPattern.Replace(type, "''"));

    /// <summary>日時の型（1 つめの組が小数秒の桁）</summary>
    private static readonly Regex DateTimeTypePattern = new(
        @"^\s*(?:datetime|timestamp)\s*(?:\(\s*([0-9]+)\s*\))?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    );

    /// <summary>文字集合か照合順序の指定（<c>ascii</c>・<c>unicode</c>・<c>byte</c>・<c>binary</c> は文字集合の短い書き方）</summary>
    private static readonly Regex CharacterSetPattern = new(
        @"\b(?:character\s+set|char\s+set|charset|collate|ascii|unicode|byte|binary)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    );

    /// <summary>引用符で囲んだ文字列（選択肢）</summary>
    private static readonly Regex QuotedTextPattern = new(
        "'(?:[^'\\\\]|\\\\.|'')*'|\"(?:[^\"\\\\]|\\\\.|\"\")*\"",
        RegexOptions.Singleline | RegexOptions.CultureInvariant
    );

    /// <summary>モデルを正とした列定義（型・NULL 制約）を組み立てる</summary>
    /// <remarks>
    /// 列の追加（新しい列＝ライブに定義が無い）で用いる。説明（COMMENT）は書かない＝説明は説明の同期の項目
    /// （SetColumnDescription）だけが書く（ほかの方言と同じく、その項目を選ばなければ説明は入らない）。
    /// 既存の列を変える経路（AlterColumn / SetColumnDescription / ReorderColumns）では使わない
    /// ——モデルに無い列属性を落とすため、そちらはライブ再構成を通す。
    /// </remarks>
    private static string BuildColumnDefinition(Column column)
    {
        var sb = new StringBuilder();
        sb.Append(column.DataType);
        sb.Append(' ');
        sb.Append(SyncScriptBuilderHelper.GetNullabilityClause(column));
        return sb.ToString();
    }
}
