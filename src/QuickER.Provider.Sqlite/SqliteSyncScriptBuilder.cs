using System.Collections.Generic;
using System.Linq;
using System.Text;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider.Sqlite;

/// <summary>
/// 実行計画（<see cref="SyncPlan"/>）から SQLite 用の同期スクリプトを生成する
/// </summary>
/// <remarks>
/// <para>
/// SQLite は <c>ALTER COLUMN</c> / <c>ADD・DROP CONSTRAINT</c> を持たないため、列型変更・列削除・FK 変更は
/// <see cref="SyncPlanner"/> が組み立てた <see cref="SyncPlan.Rebuilds"/>（テーブル再構築計画）を
/// 「新テーブル作成 → データ移送 → 旧 DROP → RENAME → 補助オブジェクト再作成」の手順で反映する
/// （sqlite.org の ALTER TABLE ドキュメントの推奨手順）。列追加・テーブル削除は逐次 DDL で直接出す。
/// </para>
/// <para>
/// 出力は <c>PRAGMA foreign_keys=OFF;</c> で始まり <c>PRAGMA foreign_keys=ON;</c> で終わる。外部キーの検査の文は出さず、
/// 検査は実行側（<see cref="SqliteSchemaSyncExecutor"/>）が子の表ごとに <c>PRAGMA foreign_key_check(表)</c> で行う対規約とする。
/// DB 全体の <c>PRAGMA foreign_key_check;</c> は、親の列が一意でない・無い外部キーが 1 つでもあると断られ、実行器はスクリプトを
/// 読み切るので、その文がスクリプトにあると無関係な同期まで巻き戻す。その位置には、手で流す人へ表ごとの検査を勧める英語の注釈の行を出す。
/// </para>
/// <para>
/// 既存テーブルの作り直しを含むときは、前後を <c>PRAGMA legacy_alter_table=ON;</c> / <c>OFF;</c> で挟む。
/// SQLite 3.26 以降の <c>RENAME</c> はスキーマ全体（ビュー・トリガー）を検証し直すため、作り直す表を参照する
/// ビューがあると、旧い表を消した時点で「無い表を参照するビュー」になり <c>RENAME</c> が失敗する（壊れたビューが
/// もともと 1 つあるだけでも、無関係な表の作り直しが失敗する）。旧来の動作では <c>RENAME</c> が検証しないので、
/// 同じ名前で表が戻った時点でビューもトリガーも元どおり新しい表を指す。作り直しで本当に壊れたビュー
/// （消した列を参照するもの）は、実行側が同期の前後でビューを検証して見つけ、ロールバックする。
/// </para>
/// <para>
/// <b>既知の制限</b>: NOT NULL の列追加（AddColumn）は SQLite が DEFAULT 無しの <c>ADD COLUMN ... NOT NULL</c> を
/// 受け付けないため実行時に失敗する（トランザクションはロールバックされ、データは無変更で安全）。
/// </para>
/// </remarks>
public sealed class SqliteSyncScriptBuilder : SyncScriptBuilderBase
{
    /// <inheritdoc />
    protected override IdentifierLengthLimit IdentifierLimit => SqliteIdentifier.Limit;

    /// <inheritdoc/>
    protected override string DialectName => SqliteProvider.ProviderName;

    /// <inheritdoc/>
    /// <remarks>
    /// <c>PRAGMA foreign_keys=OFF</c> はトランザクションの中では無視される。外部キーが有効な接続で全体を BEGIN で包むと、
    /// 作り直しの <c>DROP TABLE</c> が参照元の行へ ON DELETE の動作を起こし、CASCADE では行が消え、SET NULL では参照が空になる
    /// （どちらもエラーは出ない）。
    /// </remarks>
    public override ManualRunNotes ManualRunNotes { get; } =
        new()
        {
            Comments =
            [
                "Do not wrap this script in BEGIN and COMMIT. PRAGMA foreign_keys=OFF has no effect inside a transaction, so recreating a table can delete or clear the rows that reference it.",
                "Back up the database file and stop at the first error (sqlite3: -bail); if copying the rows fails and the script goes on, the original table is dropped with its data.",
                "QuickER's own checks (foreign keys, views and triggers) do not run with this file.",
            ],
            SetupStatement = null,
        };

    /// <summary>持たない（<c>ALTER TABLE</c> に制約を足す文が無く、同期は 1 つのトランザクションで巻き戻るので、外れたままの制約も残らない）</summary>
    public override ManualRunNotes? RestoreRunNotes => null;

    /// <inheritdoc />
    public override string Build(SyncPlan plan)
    {
        // 列型は識別子でも文字列リテラルでもなく、SQL へ素通しで補間するしか無い
        // （基底の Build を経由しない再構築方式なので、ここで同じ関門を通す）
        SqlTypeText.Validate(plan, DialectName);

        // 名前の改行・制御文字も入口で止める（コメントのサニタイズ・識別子のエスケープとの二重化）。
        // あわせて方言の上限を超える名前・方言が表せない文字を含む名前も、場所を名指しして止める
        SqlNameText.Validate(plan, IdentifierLimit);

        // 列の無い表を作る文も止める（計画は列の無い表の追加を外すので、計画を経ずに組んだ計画への二重の守り）
        SqlTableShape.Validate(plan);

        // 再構築が作り直す補助オブジェクトの原文が 1 つの CREATE 文でなければ止める（取込が外し、計画がその表の作り直しを外すので、
        // 取込を経ずに組んだ計画への二重の守り）
        ValidateAuxiliaryObjects(plan);

        var sections = StepSections.Of(plan);

        // 空の計画は空文字列（実行側は空スクリプトを no-op として COMMIT する）
        if (sections.Count == 0 && plan.Rebuilds.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();

        // 既存テーブルの作り直し（DROP → RENAME）を含むか
        var rebuildsExistingTables = plan.Rebuilds.Any(r => !r.CreateOnly);

        // 再構築中は FK 強制を切る（実行側がトランザクション外で実際に OFF にする。ここは対規約の明示）
        sb.AppendLine("PRAGMA foreign_keys=OFF;");

        // RENAME がスキーマ全体（ビュー・トリガー）を検証しないようにする（実行側も同じく設定する。対規約の明示）
        if (rebuildsExistingTables)
        {
            sb.AppendLine("PRAGMA legacy_alter_table=ON;");
        }

        sb.AppendLine();

        // 1. 新規テーブル（CreateOnly）＝FK 句インラインの CREATE TABLE
        foreach (var rebuild in plan.Rebuilds.Where(r => r.CreateOnly))
        {
            AppendCreateOnlyTable(sb, rebuild);
            sb.AppendLine();
        }

        // 2. 列追加セクション（SQLite は ADD COLUMN を逐次 DDL で直接扱える）
        foreach (var section in sections.Where(s => s.Kind == SchemaDiffKind.AddColumn))
        {
            AppendSection(sb, section);
        }

        // 3. 既存テーブルの再構築ブロック
        foreach (var rebuild in plan.Rebuilds.Where(r => !r.CreateOnly))
        {
            AppendRebuildBlock(sb, rebuild);
        }

        // 4. テーブル削除セクション
        foreach (var section in sections.Where(s => s.Kind == SchemaDiffKind.DropTable))
        {
            AppendSection(sb, section);
        }

        // 5. 想定外セクション（説明設定など・通常は capabilities で抑止済み）を防御的に描画する
        foreach (
            var section in sections.Where(s =>
                s.Kind != SchemaDiffKind.AddColumn && s.Kind != SchemaDiffKind.DropTable
            )
        )
        {
            AppendSection(sb, section);
        }

        // 外部キーの検査は実行側が子の表ごとに行う（DB 全体の検査の文を出すと、一意でない親を持つ外部キー 1 つで同期全体が断られる）
        sb.AppendLine(
            "-- Foreign keys: check violations with PRAGMA foreign_key_check(<table>); for each child table."
        );
        sb.AppendLine(
            "-- The database-wide PRAGMA foreign_key_check; fails as a whole when any foreign key references a non-unique or missing parent column."
        );
        sb.AppendLine("PRAGMA foreign_keys=ON;");

        if (rebuildsExistingTables)
        {
            sb.AppendLine("PRAGMA legacy_alter_table=OFF;");
        }

        return sb.ToString();
    }

    /// <summary>CreateOnly（新規テーブル）の <c>CREATE TABLE</c> を出力する（FK 句インライン）</summary>
    private void AppendCreateOnlyTable(StringBuilder sb, TableRebuildPlan rebuild)
    {
        AppendCreateTableBody(
            sb,
            SqliteIdentifier.Quote(rebuild.TableName),
            rebuild.TableName,
            rebuild.NewDefinition,
            rebuild.ForeignKeys
        );
    }

    /// <summary>1 テーブル分の再構築ブロック（新テーブル作成 → 移送 → DROP → RENAME → 補助再作成）を出力する</summary>
    private void AppendRebuildBlock(StringBuilder sb, TableRebuildPlan rebuild)
    {
        var table = rebuild.TableName;

        // ドット付きの表名（a.b）は、ほかの文と同じく添付 DB a の表 b として扱う（SchemaQualifiedName の分け方）。一時表は
        // 元の表と同じスキーマに作り（"a"."quicker_sync_rebuild_b"）、RENAME TO は表の部分だけを書く（SQLite の RENAME TO は
        // スキーマを書けず、同じ DB の中で名前を変える）。一時表を main の 1 つの識別子にすると、移送と DROP が添付 DB の表を、
        // CREATE と RENAME が main を指し、添付 DB の表を消して main へ移すことになる。一時表の名前は補助の物の前置きで始める
        // （SyncAuxiliaryNames.RebuildTable。取込が図に無い表として持ち帰らない）
        var (schema, tablePart) = SchemaQualifiedName.Split(table);
        var quotedTempTable = SqliteIdentifier.QuoteSimple(
            SyncAuxiliaryNames.RebuildTable(tablePart)
        );
        var quotedTemp = schema is null
            ? quotedTempTable
            : $"{SqliteIdentifier.QuoteSimple(schema)}.{quotedTempTable}";

        // 見出し（固定文は英語が正本）。テーブル名は自由入力なので改行・制御文字を畳んでから載せる
        // （SQLite の実行器はスクリプト全文を 1 コマンドで送るため、改行が残ると 2 行目が独立した文になる）
        sb.AppendLine($"-- ===== RebuildTable: {SqlComment.Sanitize(table)} =====");

        // 前に手で流したスクリプトが途中で落ちて残した一時表を、作る前に消す。消すのはこの表の一時表の名前 1 つだけ
        // （前置きの名前は取込が図に無い表として外すので、利用者の表として差分に出ることも無い）
        sb.AppendLine($"DROP TABLE IF EXISTS {quotedTemp};");

        // 合成後の定義で一時テーブルを作る（制約名は元テーブル名基準＝リネーム後に自然な名前になる）
        AppendCreateTableBody(sb, quotedTemp, table, rebuild.NewDefinition, rebuild.ForeignKeys);

        // データ移送（live と合成後の両方に存在する列のみ・型変更は SQLite の型親和性で変換される）
        if (rebuild.CopyColumns.Count > 0)
        {
            if (rebuild.RowidAliasNullGuardColumn is { } guarded)
            {
                AppendRowidAliasNullGuard(sb, table, guarded);
            }

            var cols = string.Join(", ", rebuild.CopyColumns.Select(SqliteIdentifier.QuoteSimple));
            sb.AppendLine(
                $"INSERT INTO {quotedTemp} ({cols}) SELECT {cols} FROM {SqliteIdentifier.Quote(table)};"
            );
        }
        else if (rebuild.NewDefinition.Columns.Count > 0)
        {
            // 写す列が無くても（元の列をすべて消して新しい列を足す）行の数は保つ＝逐次 DDL の方言と同じく行は残り、新しい列は
            // NULL になる。最初の列へ NULL を入れ、ほかの列は既定（NULL・INTEGER PRIMARY KEY は採番）に任せる。NOT NULL の
            // 新しい列は SQLite が断ってトランザクションごと巻き戻る（逐次 DDL の方言が行のある表への NOT NULL の列の追加を断るのと同じ）
            var first = SqliteIdentifier.QuoteSimple(rebuild.NewDefinition.Columns[0].Name);
            sb.AppendLine(
                $"INSERT INTO {quotedTemp} ({first}) SELECT NULL FROM {SqliteIdentifier.Quote(table)};"
            );
        }

        sb.AppendLine($"DROP TABLE {SqliteIdentifier.Quote(table)};");
        sb.AppendLine(
            $"ALTER TABLE {quotedTemp} RENAME TO {SqliteIdentifier.QuoteSimple(tablePart)};"
        );

        // 補助オブジェクト（インデックス・トリガー）を元の CREATE SQL 全文で再作成する。
        // 削除された列を参照する索引の再作成は実行時に失敗する（＝トランザクションがロールバックされ安全）。
        foreach (var aux in rebuild.AuxiliaryObjects)
        {
            var createSql = aux.CreateSql.Trim();

            if (createSql.Length == 0)
            {
                continue;
            }

            // 文末を閉じる（sqlite_master の sql はセミコロンを含まない。行コメントで終わる原文は改行を挟む＝SqliteSchemaText）
            sb.AppendLine(SqliteSchemaText.Terminate(createSql));
        }

        sb.AppendLine();
    }

    /// <summary>
    /// 再構築が作り直す補助オブジェクト（索引・トリガー）の原文が 1 つの <c>CREATE</c> 文でなければ、物を名指しして例外を投げる（例外文は英語が正本）
    /// </summary>
    /// <remarks>
    /// 原文は利用者の DB の <c>sqlite_master</c> から来る。後ろに文（<c>ATTACH</c>・<c>COMMIT</c> など）を足した原文をスクリプトへ書くと、
    /// 実行器が利用者の DB の接続で流す。取込はそうした原文を補助オブジェクトに入れず、計画はその表の作り直しを外すので、
    /// ここに届くのは取込を経ずに組んだ計画だけ（判定は <see cref="SqliteSchemaText"/>）。
    /// </remarks>
    /// <exception cref="InvalidOperationException">1 つの <c>CREATE</c> 文でない原文がある場合</exception>
    private static void ValidateAuxiliaryObjects(SyncPlan plan)
    {
        var objects = new List<string>();

        foreach (var aux in plan.Rebuilds.SelectMany(rebuild => rebuild.AuxiliaryObjects))
        {
            // 書き出す形（前後の空白を除いた原文）で判定する。空の原文は書き出さない
            var createSql = aux.CreateSql.Trim();

            if (createSql.Length == 0 || SqliteSchemaText.IsSingleCreateStatement(createSql))
            {
                continue;
            }

            var kind = aux.Kind == SchemaAuxiliaryObjectKind.Trigger ? "TRIGGER" : "INDEX";
            objects.Add($"{kind} '{aux.Name}' ON TABLE '{aux.TableName}'");
        }

        if (objects.Count > 0)
        {
            throw new InvalidOperationException(
                "The stored definitions of the following objects are not a single CREATE statement and cannot be recreated by a table rebuild: "
                    + string.Join(", ", objects)
                    + ". Recreate them in the database and import the schema again."
            );
        }
    }

    /// <summary>移送の前に NULL を断るガードの一時表の名前（固定）</summary>
    public const string RowidAliasNullGuardTable = "quicker_rowid_null_guard";

    /// <summary>
    /// rowid の別名になる写す列（<see cref="TableRebuildPlan.RowidAliasNullGuardColumn"/>）の NULL を、移送の前に断る文を書き出す
    /// </summary>
    /// <remarks>
    /// <para>
    /// 別名の列は NOT NULL を宣言しても NULL を断らず採番の値へ置き換えるので、新しい表の制約・CHECK では止められない（BEFORE INSERT
    /// のトリガーの <c>NEW</c> も別名の列では -1 になり、SQLite の文書は未定義とする）。代わりに、一時表の NOT NULL の列へ NULL の行を
    /// 1 件だけ入れて断らせる。SQLite のエラー文は「NOT NULL constraint failed: quicker_rowid_null_guard.{表}.{列}」になり、どの表の
    /// どの列かが読める（列の名前は {表}.{列} を 1 つの識別子として引用する）。INSERT と DROP は <c>temp.</c> で修飾し、同じ名前の利用者の表を指さない。
    /// </para>
    /// <para>
    /// 成功の経路は DROP で一時表を消す。失敗の経路は、実行器のトランザクションの巻き戻しが一時表の作成も取り消す（手で流すときも、
    /// 断られた後に巻き戻せば残らない）。元の表は移送の文の <c>FROM</c> と同じくスキーマ修飾の分け方で引用する。
    /// </para>
    /// </remarks>
    private static void AppendRowidAliasNullGuard(StringBuilder sb, string table, string column)
    {
        var guardColumn = SqliteIdentifier.QuoteSimple(table + "." + column);
        var source = SqliteIdentifier.QuoteSimple(column);

        // 見出し（固定文は英語が正本）。名前は自由入力なので改行・制御文字を畳んでから載せる
        sb.AppendLine(
            $"-- Check: \"{SqlComment.Sanitize(table)}\".\"{SqlComment.Sanitize(column)}\" becomes a rowid alias (a single-column INTEGER primary key), "
                + "which would replace NULL with a new row number; the sync fails if any row holds NULL"
        );
        sb.AppendLine(
            $"CREATE TEMP TABLE {SqliteIdentifier.QuoteSimple(RowidAliasNullGuardTable)} ({guardColumn} NOT NULL);"
        );
        sb.AppendLine(
            $"INSERT INTO temp.{SqliteIdentifier.QuoteSimple(RowidAliasNullGuardTable)} SELECT {source} FROM {SqliteIdentifier.Quote(table)} WHERE {source} IS NULL LIMIT 1;"
        );
        sb.AppendLine($"DROP TABLE temp.{SqliteIdentifier.QuoteSimple(RowidAliasNullGuardTable)};");
    }

    /// <summary>
    /// <c>CREATE TABLE</c> の本体（列定義 → PK → UNIQUE → FK のインライン）を書き出す。
    /// 列定義・PK 行・UNIQUE 行・FK 行は <see cref="SqliteDdlGenerator"/> と共有し、DDL 生成との整合を保つ
    /// </summary>
    /// <param name="quotedTableName">出力するテーブル名（クォート済み。再構築では一時テーブル名）</param>
    /// <param name="constraintTableName">
    /// 制約名の基にするテーブル名（再構築ではリネーム後の実テーブル名）。
    /// 一意制約の合成名（<c>UQ_{表}_{列…}</c>）にも使うため、一時テーブル名は渡さない
    /// </param>
    /// <param name="definition">合成後のテーブル定義（一意制約もここが正本）</param>
    /// <param name="foreignKeys">インライン出力する FK 仕様</param>
    private void AppendCreateTableBody(
        StringBuilder sb,
        string quotedTableName,
        string constraintTableName,
        Entity definition,
        IReadOnlyList<TableRebuildForeignKey> foreignKeys
    )
    {
        // 外部キーの行を先に組み、子と親が違う DB の外部キーは作らずに CREATE TABLE の前へ注記する（DDL 生成と同じ 1 か所の判定。
        // 子は実テーブル名＝再構築の一時表も同じ DB に作る）
        var foreignKeyLines = new List<string>();

        foreach (var fk in foreignKeys)
        {
            if (
                SqliteDdlGenerator.BuildForeignKeyConstraintLine(
                    fk.ConstraintName,
                    definition.TableName,
                    fk.ChildColumns,
                    fk.ParentTable,
                    fk.ParentColumns,
                    fk.OnDelete,
                    fk.OnUpdate
                ) is
                { } line
            )
            {
                foreignKeyLines.Add(line);
            }
            else
            {
                CrossSchemaForeignKeyNote.Append(
                    sb,
                    fk.ConstraintName,
                    definition.TableName,
                    fk.ParentTable,
                    DialectName,
                    UnsupportedFeature.Sync
                );
            }
        }

        sb.AppendLine($"CREATE TABLE {quotedTableName} (");

        // 末尾へまとめて出す制約行（PK → UNIQUE → FK）を収集する
        var trailingConstraints = new List<string>();

        var pks = definition.GetPrimaryKeyColumnsInOrder();

        if (pks.Count > 0)
        {
            trailingConstraints.Add(
                SqliteDdlGenerator.BuildPrimaryKeyConstraintLine(constraintTableName, pks)
            );
        }

        // 一意制約は合成後の定義（Entity.UniqueConstraints）から出す。構成列が解決できない制約
        // （選択した列削除で構成列が消えた等）は ResolveAll が黙って除外する。
        // 合成名 UQ_{表}_{列…} の基になるテーブル名は definition.TableName＝実テーブル名
        // （再構築の一時テーブル名ではない）ため、リネーム後に自然な制約名になる
        // 主キーと同じ列集合の一意制約は省いて注記する（扱いの表の SQLite の同期のマス）
        var (uniques, uniqueNotes) = UniqueConstraintOnPrimaryKeyNote.Split(
            definition,
            UniqueConstraintNaming.ResolveAll(definition, SqliteIdentifier.Limit),
            DialectName,
            UnsupportedFeature.Sync
        );

        foreach (var unique in uniques)
        {
            trailingConstraints.Add(
                SqliteDdlGenerator.BuildUniqueConstraintLine(unique.Name, unique.ColumnNames)
            );
        }

        trailingConstraints.AddRange(foreignKeyLines);

        // 列定義。後続の列行または末尾制約行が続く場合はカンマで区切る
        for (var i = 0; i < definition.Columns.Count; i++)
        {
            // 計算列は式が図に無い＝ここで出すのは普通の列。手で式を足す必要があることを添える
            ComputedColumnComment.Append(sb, definition.Columns[i], "    ");

            // 採番の定義は図に無い＝ここで出すのは普通の列。扱いの表が注記とする方言だけ書き添える
            IdentityColumnComment.Append(
                sb,
                definition.Columns[i],
                numberedByType: false,
                "    ",
                DialectName,
                UnsupportedFeature.Sync
            );

            var line = SqliteDdlGenerator.BuildColumnDefinition(definition.Columns[i]);
            var hasMoreColumns = i < definition.Columns.Count - 1;

            if (hasMoreColumns || trailingConstraints.Count > 0)
            {
                line += ",";
            }

            sb.AppendLine(line);
        }

        foreach (var note in uniqueNotes)
        {
            sb.AppendLine(note);
        }

        for (var i = 0; i < trailingConstraints.Count; i++)
        {
            var isLast = i == trailingConstraints.Count - 1;
            sb.AppendLine(trailingConstraints[i] + (isLast ? string.Empty : ","));
        }

        sb.AppendLine(");");
    }

    // ---------------- セクション項目のディスパッチ実装 ----------------

    /// <summary>列追加（<c>ALTER TABLE ... ADD COLUMN</c>）を出力する</summary>
    protected override void AppendAddColumn(StringBuilder sb, AddColumnStep step)
    {
        var col = step.Column;

        // 計算列は式が図に無い＝ここで足すのは普通の列。手で式を足す必要があることを添える
        ComputedColumnComment.Append(sb, col, string.Empty);

        // 採番の定義は図に無い＝ここで足すのは普通の列。扱いの表が注記とする方言だけ書き添える
        IdentityColumnComment.Append(
            sb,
            col,
            numberedByType: false,
            string.Empty,
            DialectName,
            UnsupportedFeature.Sync
        );

        // 列定義の組み立ては DDL 生成と共有する（先頭インデントのみ除去してインライン化）
        var definition = SqliteDdlGenerator.BuildColumnDefinition(col).TrimStart();
        sb.AppendLine(
            $"ALTER TABLE {SqliteIdentifier.Quote(step.TableName)} ADD COLUMN {definition};"
        );
    }

    /// <summary>テーブル削除（<c>DROP TABLE</c>）を出力する</summary>
    protected override void AppendDropTable(StringBuilder sb, DropTableStep step)
    {
        sb.AppendLine($"DROP TABLE {SqliteIdentifier.Quote(step.TableName)};");
    }

    // ---------------- 以下はプランナーが再構築へ畳めた項目では呼ばれない ----------------
    // 畳み込めなかった項目（例: 新規テーブルの AddTable が未選択のまま、そのテーブルへの AddForeignKey
    // だけが選択された場合）がセクション経由で渡されたとき、英語のスキップコメントで明示する

    /// <inheritdoc />
    protected override void AppendCreateTable(StringBuilder sb, CreateTableStep step) =>
        AppendNotApplicable(sb, SchemaDiffKind.AddTable, step.TableName);

    /// <inheritdoc />
    protected override void AppendAlterColumn(StringBuilder sb, AlterColumnStep step) =>
        AppendNotApplicable(sb, SchemaDiffKind.AlterColumn, step.TableName);

    /// <inheritdoc />
    protected override void AppendDropColumn(StringBuilder sb, DropColumnStep step) =>
        AppendNotApplicable(sb, SchemaDiffKind.DropColumn, step.TableName);

    /// <inheritdoc />
    protected override void AppendAddForeignKey(StringBuilder sb, AddForeignKeyStep step) =>
        AppendNotApplicable(
            sb,
            SchemaDiffKind.AddForeignKey,
            SchemaDiffService.NormalizeTable(step.ChildTable)
        );

    /// <inheritdoc />
    protected override void AppendDropForeignKey(StringBuilder sb, DropForeignKeyStep step) =>
        AppendNotApplicable(
            sb,
            SchemaDiffKind.DropForeignKey,
            SchemaDiffService.NormalizeTable(step.ChildTable)
        );

    /// <inheritdoc />
    protected override void AppendAddUniqueConstraint(
        StringBuilder sb,
        AddUniqueConstraintStep step
    ) => AppendNotApplicable(sb, SchemaDiffKind.AddUniqueConstraint, step.TableName);

    /// <inheritdoc />
    protected override void AppendDropUniqueConstraint(
        StringBuilder sb,
        DropUniqueConstraintStep step
    ) => AppendNotApplicable(sb, SchemaDiffKind.DropUniqueConstraint, step.TableName);

    /// <inheritdoc />
    protected override void AppendSetTableDescription(
        StringBuilder sb,
        SetTableDescriptionStep step
    ) => AppendDescriptionUnsupported(sb, step.TableName);

    /// <inheritdoc />
    protected override void AppendSetColumnDescription(
        StringBuilder sb,
        SetColumnDescriptionStep step
    ) => AppendDescriptionUnsupported(sb, step.TableName);

    /// <summary>再構築へ畳み込めなかった項目のスキップコメント（英語が正本）</summary>
    private static void AppendNotApplicable(
        StringBuilder sb,
        SchemaDiffKind kind,
        string tableName
    ) =>
        sb.AppendLine(
            // テーブル名は自由入力なので改行・制御文字を畳んでコメント行の突き破りを防ぐ
            $"-- Skipped '{kind}' on {SqlComment.Sanitize(tableName)}: the target table is not part of this "
                + "synchronization (e.g. its creation is unselected) or the reference could not be resolved."
        );

    /// <summary>説明設定は SQLite にスキーマレベルの機構が無いため出力しない（防御コメント・英語が正本）</summary>
    private static void AppendDescriptionUnsupported(StringBuilder sb, string tableName) =>
        sb.AppendLine(
            // テーブル名は自由入力なので改行・制御文字を畳んでコメント行の突き破りを防ぐ
            $"-- Skipped: SQLite has no schema-level description mechanism ({SqlComment.Sanitize(tableName)})."
        );
}
