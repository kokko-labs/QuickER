using System.Collections.Generic;
using System.Linq;
using System.Text;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider.Oracle;

/// <summary>実行計画（<see cref="SyncPlan"/>）の文から Oracle 用の DDL バッチを生成する</summary>
/// <remarks>
/// <para>
/// 依存関係による失敗を避けるため、以下の順序で出力する。
/// <list type="number">
///   <item>AddTable</item>
///   <item>AddColumn</item>
///   <item>DropForeignKey（FK 依存列の型変更・列/テーブル削除より前に外す）</item>
///   <item>DropUniqueConstraint（構成列の定義変更・主キー変更より前に外す）</item>
///   <item>AlterPrimaryKey / Drop フェーズ（旧主キー制約の解除。旧主キー列の NULL 許容化＝ORA-01451 を通すため列定義変更より前）</item>
///   <item>AlterColumn</item>
///   <item>AlterPrimaryKey / Add フェーズ（新主キー制約の付与。新主キー列の NOT NULL 化を済ませた後に行う）</item>
///   <item>DropColumn</item>
///   <item>DropTable</item>
///   <item>AddUniqueConstraint（FK が候補キーとして参照しうるため FK 追加より前に張る）</item>
///   <item>AddForeignKey</item>
///   <item>SetTableDescription / SetColumnDescription（COMMENT ON）</item>
/// </list>
/// </para>
/// <para>
/// 文の区切りは SQL*Plus と同じにする。通常の文は <c>;</c> で終え、<c>/</c> だけの行は PL/SQL の無名ブロック
/// （<c>END;</c>）の後ろにだけ置く。SQL*Plus の <c>/</c> は直前の文をもう一度実行するため、通常の文の後ろに置くと
/// 同じ文が 2 回走る。実行側の <see cref="OracleSchemaSyncExecutor"/> も同じ規則で分割する。
/// </para>
/// </remarks>
public sealed class OracleSyncScriptBuilder : ISyncScriptBuilder
{
    /// <summary>このスクリプトが対象とする方言の名前（図で表せない定義の扱いをこの方言のマスで引くのに使う）</summary>
    private const string DialectName = OracleProvider.ProviderName;

    /// <inheritdoc/>
    public ManualRunNotes ManualRunNotes { get; } =
        new()
        {
            Comments =
            [
                "Oracle commits each DDL statement on its own. If a statement fails, the statements before it stay applied; stop at the first error (SQL*Plus: WHENEVER SQLERROR EXIT FAILURE).",
                "In SQL*Plus, run SET DEFINE OFF first; otherwise an ampersand in a name is read as a substitution variable.",
                "SQL*Plus may report SP2-0734 for the first line because of the byte order mark. Only that comment line is ignored.",
            ],
            SetupStatement = null,
        };

    /// <inheritdoc/>
    public ManualRunNotes? RestoreRunNotes { get; } =
        new()
        {
            Comments =
            [
                "In SQL*Plus, do not set WHENEVER SQLERROR EXIT; with it, SQL*Plus stops at the first refused statement.",
                "In SQL*Plus, run SET DEFINE OFF first; otherwise an ampersand in a name is read as a substitution variable.",
                "SQL*Plus may report SP2-0734 for the first line because of the byte order mark. Only that comment line is ignored.",
            ],
            SetupStatement = null,
        };

    /// <summary>実行計画を Oracle DDL へ変換する</summary>
    public string Build(SyncPlan plan)
    {
        // 列型は識別子でも文字列リテラルでもなく、SQL へ素通しで補間するしか無い（逐次 DDL 方言の基底と同じ関門）
        SqlTypeText.Validate(plan, DialectName);

        // 名前の改行・制御文字も入口で止める（コメントのサニタイズ・識別子のエスケープとの二重化）。
        // あわせて方言の上限を超える名前・方言が表せない文字を含む名前も、場所を名指しして止める
        SqlNameText.Validate(plan, OracleIdentifier.Limit);

        // 列の無い表を作る文も止める（計画は列の無い表の追加を外すので、計画を経ずに組んだ計画への二重の守り）
        SqlTableShape.Validate(plan);

        // 型の無い列を書く文も止める（計画がその項目を外すので、計画を経ずに組んだ計画への二重の守り）
        SqlColumnTypePresence.Validate(plan);

        var sb = new StringBuilder();

        // 各文（末尾 ; を含む）を蓄積し、最後に連結する（PL/SQL ブロックの後ろにだけ「/」のみの行を置く）
        var statements = new List<string>();

        // 計画の文の並びをセクションへまとめ、各セクションを順に平坦化して文へ変換する（見出しは付けない）
        foreach (var section in StepSections.Of(plan))
        {
            AppendSection(statements, section);
        }

        for (var i = 0; i < statements.Count; i++)
        {
            sb.Append(statements[i]);

            if (!statements[i].EndsWith('\n'))
            {
                sb.AppendLine();
            }

            // PL/SQL ブロックは「/」のみの行で実行させる。通常の文は ; で実行されるので置かない
            if (OracleSchemaSyncExecutor.IsPlSqlBlock(statements[i]))
            {
                sb.AppendLine("/");
            }
        }

        return sb.ToString();
    }

    /// <summary>1 セクションの各文を対応する DDL 文へ変換し、<paramref name="statements"/> へ追加する</summary>
    /// <remarks>writer が null / 空白を返した文（スキップ）は文を追加しない。</remarks>
    private static void AppendSection(List<string> statements, StepSection section)
    {
        foreach (var step in section.Steps)
        {
            var stmt = AppendStep(step);

            if (!string.IsNullOrWhiteSpace(stmt))
            {
                statements.Add(stmt);
            }
        }
    }

    /// <summary>1 つの文を文の型に応じた DDL 文へ振り分ける（スキップは null か空白）</summary>
    /// <remarks>
    /// 主キーの変更は、解除（PL/SQL ブロック）と付与が別の文で、セクションのフェーズで分かれる。
    /// </remarks>
    /// <exception cref="InvalidOperationException">セクションに入らない文の型のとき（黙って飛ばさない）</exception>
    private static string? AppendStep(SyncStep step) =>
        step switch
        {
            CreateTableStep s => AppendCreateTable(s),
            AddColumnStep s => AppendAddColumn(s),
            AlterColumnStep s => AppendAlterColumn(s),
            DropPrimaryKeyStep s => BuildDropPrimaryKey(s),
            AddPrimaryKeyStep s => BuildAddPrimaryKey(s),
            DropForeignKeyStep s => AppendDropForeignKey(s),
            AddUniqueConstraintStep s => AppendAddUniqueConstraint(s),
            DropUniqueConstraintStep s => AppendDropUniqueConstraint(s),
            DropColumnStep s => AppendDropColumn(s),
            DropTableStep s => AppendDropTable(s),
            AddForeignKeyStep s => AppendAddForeignKey(s),
            SetTableDescriptionStep s => AppendSetTableDescription(s),
            SetColumnDescriptionStep s => AppendSetColumnDescription(s),
            _ => throw new InvalidOperationException(
                $"The step {step.GetType().Name} is not rendered in a section."
            ),
        };

    // ---------------- 各種 DDL ----------------

    /// <summary>CREATE TABLE 文（主キー制約・一意制約を含む）を生成する</summary>
    /// <remarks>
    /// 制約行は DDL 生成と同じヘルパーで組み立てる（同期で作ったテーブルにだけ UNIQUE が無い、という
    /// 食い違いを構造的に防ぐ）。
    /// </remarks>
    private static string AppendCreateTable(CreateTableStep step)
    {
        var e = step.Definition;
        var sb = new StringBuilder();
        sb.AppendLine($"CREATE TABLE {OracleIdentifier.Quote(step.TableName)} (");

        // 列定義の末尾カンマ判定に「後続制約行の有無」が必要なため、制約行を先に組み立てる
        var constraintLines = TableConstraintLineBuilder.Build(
            e,
            step.TableName,
            OracleIdentifier.Quote(step.TableName),
            OracleIdentifier.QuoteSimple,
            name => $"\"{OracleIdentifier.Escape(name)}\"",
            step.UniqueConstraintNames,
            OracleIdentifier.Limit,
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
                numberedByType: false,
                "    ",
                DialectName,
                UnsupportedFeature.Sync
            );

            var line =
                $"    {OracleIdentifier.QuoteSimple(col.Name)} {col.DataType} {SyncScriptBuilderHelper.GetNullabilityClause(col)}";

            // 後続のカラム行、または制約行（PRIMARY KEY / UNIQUE）が続く場合は区切りのカンマを付ける
            if (i < e.Columns.Count - 1 || constraintLines.Count > 0)
            {
                line += ",";
            }

            sb.AppendLine(line);
        }

        TableConstraintLineBuilder.Append(sb, constraintLines);

        sb.Append(");");
        return sb.ToString();
    }

    /// <summary>ALTER TABLE ... ADD（列追加）文を生成する</summary>
    private static string AppendAddColumn(AddColumnStep step)
    {
        var col = step.Column;
        // NULL は Oracle の既定のため句を付けず、余分な空白が入らないよう組み立てる
        var nullClause = GetNullabilityClauseForAdd(col);
        var colDef = string.IsNullOrEmpty(nullClause)
            ? $"{OracleIdentifier.QuoteSimple(col.Name)} {col.DataType}"
            : $"{OracleIdentifier.QuoteSimple(col.Name)} {col.DataType} {nullClause}";
        var statement = $"ALTER TABLE {OracleIdentifier.Quote(step.TableName)} ADD ({colDef});";

        // 計算列は式が図に無い＝ここで足すのは普通の列。手で式を足す必要があることを添える
        // （Oracle は 1 文＝1 文字列で組み立てるため、コメント行は同じ文字列の先頭へ前置する）
        var notes = new[]
        {
            ComputedColumnComment.Build(col),
            IdentityColumnComment.Build(
                col,
                numberedByType: false,
                DialectName,
                UnsupportedFeature.Sync
            ),
        }.OfType<string>();

        return string.Concat(notes.Select(note => note + Environment.NewLine)) + statement;
    }

    /// <summary>ALTER TABLE ... MODIFY（列定義変更）文を生成する</summary>
    /// <remarks>
    /// <para>
    /// Oracle は型変更と NULL 制約変更を <c>MODIFY</c> 1 文で表現する。
    /// NULL / NOT NULL の句は、NULL 許容が変わるときだけ付ける（主キーの列は NOT NULL とみなす）。
    /// Oracle は今と同じ指定を拒否する（NOT NULL の列へ NOT NULL は ORA-01442、NULL 許容の列へ NULL は ORA-01451）ため、
    /// 常に付けると型だけの変更が必ず失敗する。
    /// </para>
    /// <para>
    /// 型は、NULL 許容だけが変わるときには書かない。LOB の列（CLOB・NCLOB・BLOB・BFILE）は、今と同じ型でも型を書いた <c>MODIFY</c> を
    /// 行の有無に依らず断る（ORA-22296・ORA-22859）。型が同じかは差分と同じ比べ方（<see cref="SyncDialectCapabilities.AreSameType"/>）で決める。
    /// </para>
    /// <para>
    /// 変更前の列（<see cref="AlterColumnStep.OldColumn"/>）が無い文では差が分からないため、型と句の両方を書く。
    /// </para>
    /// </remarks>
    private static string AppendAlterColumn(AlterColumnStep step)
    {
        var col = step.Column;
        var nullable = ColumnNullability.AllowsNull(col);
        var nullabilityChanged =
            step.OldColumn is not { } old || ColumnNullability.AllowsNull(old) != nullable;
        var onlyNullabilityChanged =
            nullabilityChanged
            && step.OldColumn is { } same
            && OracleProvider.Capabilities.AreSameType(same.DataType, col.DataType);
        var typeClause = onlyNullabilityChanged ? string.Empty : $" {col.DataType}";
        var nullClause = nullabilityChanged ? (nullable ? " NULL" : " NOT NULL") : string.Empty;
        return $"ALTER TABLE {OracleIdentifier.Quote(step.TableName)} "
            + $"MODIFY ({OracleIdentifier.QuoteSimple(col.Name)}{typeClause}{nullClause});";
    }

    /// <summary>主キー変更の解除フェーズ（旧主キー制約の DROP）を PL/SQL 無名ブロックとして生成する</summary>
    /// <remarks>
    /// 旧主キーの制約名は差分項目に含まれないため、テーブルの所有者と名前から <c>all_constraints</c> を逆引きする
    /// PL/SQL 無名ブロックで動的に DROP する（主キーが無ければ NO_DATA_FOUND を握り潰して何もしない）。
    /// 所有者の絞り方は <see cref="OwnerPredicate"/>。
    /// </remarks>
    private static string BuildDropPrimaryKey(DropPrimaryKeyStep step)
    {
        // 識別子はクォート付き作成のため、大文字小文字を保持した実名でカタログを照合する
        var tableName = OracleIdentifier.EscapeStringLiteral(
            OracleIdentifier.TableNameOnly(step.TableName)
        );
        // クォートした名前を EXECUTE IMMEDIATE の文字列リテラルへ埋めるため、リテラルエスケープ込みのヘルパーを通す
        var tableQuoted = OracleIdentifier.QuoteForDynamicSql(step.TableName);

        var drop = new StringBuilder();
        drop.AppendLine("DECLARE");
        drop.AppendLine("    v_name all_constraints.constraint_name%TYPE;");
        drop.AppendLine("BEGIN");
        drop.AppendLine("    SELECT c.constraint_name INTO v_name");
        drop.AppendLine("    FROM all_constraints c");
        drop.AppendLine(
            $"    WHERE c.constraint_type = 'P' AND {OwnerPredicate("c.owner", step.TableName)} AND c.table_name = '{tableName}';"
        );
        drop.AppendLine(
            $"    EXECUTE IMMEDIATE 'ALTER TABLE {tableQuoted} DROP CONSTRAINT \"' || v_name || '\"';"
        );
        drop.AppendLine("EXCEPTION");
        drop.AppendLine("    WHEN NO_DATA_FOUND THEN NULL;");
        drop.Append("END;");
        return drop.ToString();
    }

    /// <summary>主キー変更の付与フェーズ（新主キー制約の ADD）文を生成する（解除のみなら null）</summary>
    /// <remarks>
    /// 新しい主キー構成は文の主キーの列名（<see cref="AddPrimaryKeyStep.Columns"/>＝主キーの中の並びの順）で読み、
    /// 制約名は <see cref="SyncScriptBuilderHelper.PrimaryKeyNameToAdd"/>（DB の主キーの今の名前。無ければ CREATE TABLE と同じ既定名）。
    /// </remarks>
    private static string? BuildAddPrimaryKey(AddPrimaryKeyStep step)
    {
        var pks = step.Columns;

        // 新しい主キー列が無い（＝主キーの解除のみ）場合は付与文を出さない
        if (pks.Count == 0)
        {
            return null;
        }

        var pkCols = string.Join(", ", pks.Select(OracleIdentifier.QuoteSimple));
        return $"ALTER TABLE {OracleIdentifier.Quote(step.TableName)} ADD CONSTRAINT \"{OracleIdentifier.Escape(SyncScriptBuilderHelper.PrimaryKeyNameToAdd(step, OracleIdentifier.Limit))}\" "
            + $"PRIMARY KEY ({pkCols});";
    }

    /// <summary>一意制約を追加する ALTER TABLE ... ADD CONSTRAINT ... UNIQUE 文を生成する</summary>
    private static string AppendAddUniqueConstraint(AddUniqueConstraintStep step)
    {
        if (step.Columns.Count == 0)
        {
            return SyncScriptBuilderHelper.BuildUniqueConstraintSkipComment(step);
        }

        var name = UniqueConstraintNaming.Resolve(
            step.Name,
            step.TableName,
            step.Columns,
            OracleIdentifier.Limit
        );
        var cols = string.Join(", ", step.Columns.Select(OracleIdentifier.QuoteSimple));
        return $"ALTER TABLE {OracleIdentifier.Quote(step.TableName)} ADD CONSTRAINT \"{OracleIdentifier.Escape(name)}\" "
            + $"UNIQUE ({cols});";
    }

    /// <summary>一意制約を削除する ALTER TABLE ... DROP CONSTRAINT 文を生成する</summary>
    private static string AppendDropUniqueConstraint(DropUniqueConstraintStep step)
    {
        var name = UniqueConstraintNaming.Resolve(
            step.Name,
            step.TableName,
            step.Columns,
            OracleIdentifier.Limit
        );
        return $"ALTER TABLE {OracleIdentifier.Quote(step.TableName)} "
            + $"DROP CONSTRAINT \"{OracleIdentifier.Escape(name)}\";";
    }

    /// <summary>ALTER TABLE ... DROP COLUMN（列削除）文を生成する</summary>
    private static string AppendDropColumn(DropColumnStep step)
    {
        return $"ALTER TABLE {OracleIdentifier.Quote(step.TableName)} "
            + $"DROP COLUMN {OracleIdentifier.QuoteSimple(step.ColumnName)};";
    }

    /// <summary>DROP TABLE（テーブル削除）文を生成する</summary>
    private static string AppendDropTable(DropTableStep step)
    {
        return $"DROP TABLE {OracleIdentifier.Quote(step.TableName)};";
    }

    /// <summary>外部キー制約を追加する ALTER TABLE 文を生成する</summary>
    /// <remarks>Oracle は <c>ON UPDATE</c> を出力しない。指定がある場合は注意コメントを先頭に付す。</remarks>
    private static string? AppendAddForeignKey(AddForeignKeyStep step)
    {
        var columnPairs = step.ColumnPairs;

        // 構成列が特定できない場合は不正な DDL を出さず、コメントでスキップを明示する
        if (columnPairs.Count == 0)
        {
            return SyncScriptBuilderHelper.BuildForeignKeySkipComment(step);
        }

        var childTbl = SchemaDiffService.NormalizeTable(step.ChildTable);
        var parentTbl = SchemaDiffService.NormalizeTable(step.ParentTable);
        var fkName = SyncScriptBuilderHelper.ForeignKeyNameToAdd(step, OracleIdentifier.Limit);

        var sb = new StringBuilder();

        // Oracle が持たない ON UPDATE・ON DELETE SET DEFAULT を省いた旨を注意コメントで残す
        OracleReferentialAction.AppendNotes(sb, step.OnDelete, step.OnUpdate);

        var deleteClause = OracleReferentialAction.BuildOnDeleteClause(step.OnDelete);

        // 複合外部キーは構成列を宣言順にカンマ区切りで並べる（単列なら従来と同一の出力）
        var childColumnList = string.Join(
            ", ",
            ForeignKeyColumnPairResolver
                .ChildColumns(columnPairs)
                .Select(OracleIdentifier.QuoteSimple)
        );
        var parentColumnList = string.Join(
            ", ",
            ForeignKeyColumnPairResolver
                .ParentColumns(columnPairs)
                .Select(OracleIdentifier.QuoteSimple)
        );

        sb.Append(
            $"ALTER TABLE {OracleIdentifier.Quote(childTbl)} ADD CONSTRAINT \"{OracleIdentifier.Escape(fkName)}\" "
                + $"FOREIGN KEY ({childColumnList}) "
                + $"REFERENCES {OracleIdentifier.Quote(parentTbl)} ({parentColumnList}){deleteClause};"
        );
        return sb.ToString();
    }

    /// <summary>外部キー制約を削除する文を生成する</summary>
    /// <remarks>
    /// 制約名が判明していれば <c>ALTER TABLE ... DROP CONSTRAINT</c> を直接出力する。
    /// 不明な場合は親子テーブルの所有者と名前から <c>all_constraints</c> を逆引きする PL/SQL 無名ブロックで動的に削除する
    /// （子と親の所有者はそれぞれの表名から別々に決める＝子が別のスキーマで親が自スキーマの外部キーも引ける。
    /// 所有者の絞り方は <see cref="OwnerPredicate"/>）。
    /// </remarks>
    private static string AppendDropForeignKey(DropForeignKeyStep step)
    {
        var childTbl = SchemaDiffService.NormalizeTable(step.ChildTable);
        var parentTbl = SchemaDiffService.NormalizeTable(step.ParentTable);

        // 制約名が判明している場合は直接 DROP する
        if (!string.IsNullOrWhiteSpace(step.Name))
        {
            return $"ALTER TABLE {OracleIdentifier.Quote(childTbl)} "
                + $"DROP CONSTRAINT \"{OracleIdentifier.Escape(step.Name)}\";";
        }

        // 制約名不明時は親子テーブルの所有者と名前から all_constraints を逆引きして PL/SQL ブロックで削除する。
        // 識別子はクォート付き作成のため、大文字小文字を保持した実名でカタログを照合する。
        var childName = OracleIdentifier.EscapeStringLiteral(
            OracleIdentifier.TableNameOnly(childTbl)
        );
        var parentName = OracleIdentifier.EscapeStringLiteral(
            OracleIdentifier.TableNameOnly(parentTbl)
        );
        // クォートした名前を EXECUTE IMMEDIATE の文字列リテラルへ埋めるため、リテラルエスケープ込みのヘルパーを通す
        var childQuoted = OracleIdentifier.QuoteForDynamicSql(childTbl);

        var sb = new StringBuilder();
        sb.AppendLine("DECLARE");
        sb.AppendLine("    v_name all_constraints.constraint_name%TYPE;");
        sb.AppendLine("BEGIN");
        sb.AppendLine("    SELECT c.constraint_name INTO v_name");
        sb.AppendLine("    FROM all_constraints c");
        sb.AppendLine(
            "    JOIN all_constraints r ON c.r_constraint_name = r.constraint_name AND c.r_owner = r.owner"
        );
        sb.AppendLine(
            $"    WHERE c.constraint_type = 'R' AND {OwnerPredicate("c.owner", childTbl)} AND c.table_name = '{childName}'"
        );
        sb.AppendLine(
            $"        AND {OwnerPredicate("r.owner", parentTbl)} AND r.table_name = '{parentName}';"
        );
        sb.AppendLine(
            $"    EXECUTE IMMEDIATE 'ALTER TABLE {childQuoted} DROP CONSTRAINT \"' || v_name || '\"';"
        );
        sb.AppendLine("EXCEPTION");
        sb.AppendLine("    WHEN NO_DATA_FOUND THEN NULL;");
        sb.Append("END;");
        return sb.ToString();
    }

    /// <summary>実行時の逆引きで、表の所有者を絞る条件を返す</summary>
    /// <remarks>
    /// スキーマで修飾した表名ならそのスキーマ（引用識別子で作るので大文字小文字を保った名前）、修飾していなければ
    /// 現在のスキーマ（<c>SYS_CONTEXT('USERENV', 'CURRENT_SCHEMA')</c>）で絞る。修飾しない <c>ALTER TABLE "T"</c> は
    /// 現在のスキーマで名前を解決するので、逆引きも同じスキーマの表を引く（<c>ALTER SESSION SET CURRENT_SCHEMA</c> を
    /// したセッションでも食い違わない）。所有者で絞らないと、自スキーマの同じ名前の表の制約を引いて
    /// 別の表から外そうとする（ORA-02443）か、旧主キーを見つけられずに新しい主キーの追加が ORA-02260 で失敗する。
    /// </remarks>
    /// <param name="column">所有者の列（<c>c.owner</c> など）</param>
    /// <param name="tableName">図の表名（<c>スキーマ.表</c> か素の名前）</param>
    private static string OwnerPredicate(string column, string tableName)
    {
        var schema = SchemaQualifiedName.Split(tableName).Schema;
        return schema is null
            ? $"{column} = SYS_CONTEXT('USERENV', 'CURRENT_SCHEMA')"
            : $"{column} = '{OracleIdentifier.EscapeStringLiteral(schema)}'";
    }

    // ---------------- COMMENT ON (説明) ----------------

    /// <summary>テーブルの説明（COMMENT ON TABLE）設定文を生成する</summary>
    /// <remarks>
    /// Oracle は <c>IS NULL</c> 構文が使えないため、削除は空文字 <c>IS ''</c> で表現する。
    /// 改行・<c>&amp;</c> を含む説明は PL/SQL ブロックになる（<see cref="OracleCommentStatement"/>）。
    /// 文と文の間には常に「/」行が入るので、ブロックでもそのまま実行される。
    /// </remarks>
    private static string AppendSetTableDescription(SetTableDescriptionStep step) =>
        OracleCommentStatement.ForTable(
            step.TableName,
            DescriptionText.Normalize(step.NewDescription)
        );

    /// <summary>カラムの説明（COMMENT ON COLUMN）設定文を生成する</summary>
    private static string AppendSetColumnDescription(SetColumnDescriptionStep step) =>
        OracleCommentStatement.ForColumn(
            step.TableName,
            step.ColumnName,
            DescriptionText.Normalize(step.NewDescription)
        );

    /// <summary>NULL 許容句を返す（主キーまたは非 NULL 許容なら NOT NULL、それ以外は空）</summary>
    /// <remarks>Oracle の ADD 句では NULL は既定のため明示しない。</remarks>
    private static string GetNullabilityClauseForAdd(Column column) =>
        ColumnNullability.AllowsNull(column) ? string.Empty : "NOT NULL";
}
