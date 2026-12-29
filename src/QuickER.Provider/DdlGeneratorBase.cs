using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.Provider;

/// <summary>
/// ER 図から DB 方言別の DDL（<c>CREATE TABLE</c> / <c>ALTER TABLE ... ADD CONSTRAINT</c>）を生成する基底クラス
/// </summary>
/// <remarks>
/// <list type="bullet">
///   <item>エンティティごとに <c>CREATE TABLE</c> を出力し、PK 列は <c>CONSTRAINT PK_テーブル名 PRIMARY KEY</c>（識別子は方言のクォート方式）として末尾にまとめる（複合 PK 対応）</item>
///   <item>一意制約は PK 制約行の直後に <c>CONSTRAINT … UNIQUE (…)</c> として出力する（制約名未設定なら <see cref="UniqueConstraintNaming"/> が合成する）</item>
///   <item>1対多 / 1対1 のリレーションは <c>FOREIGN KEY</c> 制約として出力。多対多はジャンクションテーブルが必要なためコメント行のみ出力</item>
///   <item>識別子のクォート方式・エスケープ規則・FK 参照アクション句の組み立ては派生クラスが方言ごとに実装する（テンプレートメソッドパターン）</item>
/// </list>
/// </remarks>
public abstract class DdlGeneratorBase : IDdlGenerator
{
    /// <summary>ER 図定義から DDL 文字列を生成する</summary>
    /// <param name="diagram">対象の ER 図定義</param>
    /// <returns>対象方言の DDL スクリプト</returns>
    /// <remarks>
    /// 既定は「全テーブルを CREATE → FK を後段の ALTER TABLE で張る」共通経路。
    /// ALTER TABLE ADD CONSTRAINT を使えない方言（SQLite 等）は、インライン制約で組み立てるため本メソッドを上書きする。
    /// </remarks>
    public virtual string Build(ErDiagram diagram)
    {
        // DB に作らない論理の制約は、検証も DDL も見ない（DB の図を作るのは LogicalConstraints の 1 か所）
        diagram = LogicalConstraints.ForDatabase(diagram);

        // 列型は識別子でも文字列リテラルでもなく、DDL へ素通しで補間するしか無い。
        // 安全な表記だけに絞る唯一の関門がここ（不正な型は 1 行も出さずテーブル.列を名指しして失敗する）
        SqlTypeText.Validate(diagram, DialectName);

        // 名前の改行・制御文字も入口で止める（コメントのサニタイズ・識別子のエスケープとの二重化）。
        // あわせて方言の上限を超える名前・方言が表せない文字を含む名前も、場所を名指しして止める
        SqlNameText.Validate(diagram, IdentifierLimit);

        // 修飾の無い表を書くスキーマ（図が持たなければ null＝図の名前のまま書き、流す接続が決める）。付けるのは SQL に書く表の名前だけで、
        // 制約の既定名・検査・注記は図の名前で決める（同期の計画と同じ。付けた名前から作ると、既定名が同期と食い違う）
        var tableSchema = DefaultTableSchemas.Resolve(DialectName, diagram.TableSchema);
        SqlNameText.ValidateTableSchema(tableSchema, IdentifierLimit);

        string WrittenTable(Entity entity) =>
            DefaultSchemaTables.WrittenName(entity.TableName, tableSchema);

        // 列の無い表は CREATE TABLE を出せない（5 方言とも同じ判定で、表を名指しして図全体を止める）
        SqlTableShape.Validate(diagram);

        // 型の無い列は、この経路を使う 4 方言のどれも作れない（表と列を名指しして図全体を止める）
        SqlColumnTypePresence.Validate(diagram);

        // 同じ名前の表・表の中で同じ名前の列は同じものを 2 回作ることになる（名指しして図全体を止める）
        SqlNameDuplicates.Validate(diagram.Entities);
        // スキーマが決まっていれば、修飾した名前と修飾の無い名前が同じ表を指すこともある
        SqlNameDuplicates.ValidateDefaultSchema(diagram.Entities, tableSchema);

        // 一意制約の名前を図全体で 1 回だけ決める（名前の無い制約の合成名がほかの制約とぶつかれば番号つき）
        var uniqueConstraintNames = ConstraintNames.ResolveUniqueConstraintNames(
            diagram.Entities,
            diagram.Relationships,
            IdentifierLimit
        );

        // 外部キー名は同期の差分・スクリプトと同じ規則で求める（名前の無い同じ組の 2 本目は一意化される）
        var foreignKeyNames = ConstraintNames.ResolveForeignKeyNames(
            diagram.Entities,
            diagram.Relationships,
            IdentifierLimit
        );

        // 作る制約の名前が DB の範囲で重なれば、2 つ目を作る文が断られて前の文だけが適用される（名指しして図全体を止める）
        SqlNameDuplicates.ValidateConstraintNames(
            diagram,
            uniqueConstraintNames,
            foreignKeyNames,
            IdentifierLimit,
            ConstraintNameScope,
            DialectName,
            tableSchema
        );

        var sb = new StringBuilder();
        // 1 行目は QuickER の DDL の目印（上書きの判定が読む）。生成の日時は書かない（同じ図から同じバイトを出す）
        sb.AppendLine(DdlScriptFile.HeaderLine);
        sb.AppendLine();

        if (tableSchema is not null)
        {
            // スキーマを作る文は書かない（権限と所有者は利用者が決める）
            sb.AppendLine(
                $"-- Schema: {SqlComment.Sanitize(tableSchema)}. Create the schema before you run this script."
            );
            sb.AppendLine();
        }

        // 先に全テーブルを作成し、FOREIGN KEY は後段で ALTER TABLE 追加する
        // （テーブル定義順に依存せず参照整合性制約を張れるようにするため）
        foreach (var entity in diagram.Entities)
        {
            var table = entity.TableName;
            var writtenTable = WrittenTable(entity);

            // ドットを含む表名を表せない方言だけ、扱いの表のマスに従って書き添える
            SchemaQualifiedTableNameNote.Append(sb, table, DialectName);

            // 説明の BMP の外の文字を保存できない方言（MySQL）では、置き換わることを書き添える
            DescriptionCharacterNote.AppendForTable(sb, entity, IdentifierLimit);

            sb.AppendLine($"CREATE TABLE {QuoteQualifiedName(writtenTable)} (");

            // 列定義の後に続く制約行（PRIMARY KEY → UNIQUE の順）を先に組み立てる。
            // 列定義の末尾カンマ判定に「後続制約行の有無」が必要なため。
            // 組み立ては差分同期の CREATE TABLE と共有し、同じテーブルが同じ形になることを構造で担保する
            var constraintLines = TableConstraintLineBuilder.Build(
                entity,
                table,
                QuoteQualifiedName(writtenTable),
                QuoteSimpleName,
                QuoteConstraintName,
                uniqueConstraintNames,
                IdentifierLimit,
                DialectName,
                UnsupportedFeature.Ddl
            );

            for (var i = 0; i < entity.Columns.Count; i++)
            {
                var col = entity.Columns[i];

                // 計算列は式が図に無い＝ここで出すのは普通の列。手で式を足す必要があることを添える
                ComputedColumnComment.Append(sb, col, "    ");

                // 採番の定義は図に無い＝ここで出すのは普通の列。扱いの表が注記とする方言だけ書き添える
                IdentityColumnComment.Append(
                    sb,
                    col,
                    IsAutoNumberType(col.DataType),
                    "    ",
                    DialectName,
                    UnsupportedFeature.Ddl
                );

                // 説明の BMP の外の文字を保存できない方言（MySQL）では、置き換わることを書き添える
                DescriptionCharacterNote.AppendForColumn(sb, table, col, "    ", IdentifierLimit);

                // PK 列は IsNullable の設定値に関わらず NOT NULL を強制する。
                // 列定義の末尾には方言固有の句（MySQL のインライン COMMENT 等）を付ける
                var line =
                    $"    {QuoteSimpleName(col.Name)} {col.DataType}{BuildNullabilityClause(col)}{BuildColumnDefinitionSuffix(col)}";

                // 後続のカラム行、または制約行（PRIMARY KEY / UNIQUE）が続く場合は区切りのカンマを付ける
                if (i < entity.Columns.Count - 1 || constraintLines.Count > 0)
                {
                    line += ",";
                }

                sb.AppendLine(line);
            }

            TableConstraintLineBuilder.Append(sb, constraintLines);

            // 閉じ括弧の直後・文末セミコロンの前に方言固有のテーブルオプション（MySQL の COMMENT= 句等）を付ける
            sb.AppendLine($"){BuildTableOptionsSuffix(entity)};");
            AppendAfterCreateTable(sb, writtenTable, entity);
            TableConstraintLineBuilder.AppendAfterCreate(sb, constraintLines);
            sb.AppendLine();
        }

        var entitiesById = diagram.Entities.ToDictionary(entity => entity.Id);

        foreach (var rel in diagram.Relationships)
        {
            // 1対多 / 1対1 とも、親 (Source) の PK を子 (Target) が外部キーとして参照する。
            // 参照先エンティティが解決できないリレーションは出力対象外とする
            if (!entitiesById.TryGetValue(rel.SourceEntityId, out var pkEntity))
            {
                continue;
            }

            if (!entitiesById.TryGetValue(rel.TargetEntityId, out var fkEntity))
            {
                continue;
            }

            // 多対多はジャンクションテーブルが必要なのでコメントのみ出力する
            if (rel.Type == RelationshipType.ManyToMany)
            {
                sb.AppendLine(
                    // テーブル名は自由入力なので改行・制御文字を畳んでコメント行の突き破りを防ぐ
                    $"-- Many-to-many ({SqlComment.Sanitize(pkEntity.TableName)} <-> {SqlComment.Sanitize(fkEntity.TableName)}): "
                        + "define a junction table separately."
                );
                continue;
            }

            // 列ペアが外部キー定義の唯一の正本（推測フォールバックなし）。
            // ペアが 0 件、または解決できない列を含むリレーションは FK を生成できないためスキップする
            var columnPairs = ForeignKeyColumnPairResolver.Resolve(rel, pkEntity, fkEntity);

            if (columnPairs is null)
            {
                continue;
            }

            // 参照先のキーの並びを求める方言（SQL Server・MySQL）では、扱いの表のマスに従ってキーの並びへ並べ替える
            columnPairs = ForeignKeyColumnOrder.ArrangeForDdl(columnPairs, pkEntity, DialectName);

            var fkTable = WrittenTable(fkEntity);
            var pkTable = WrittenTable(pkEntity);
            // 親子を引けたリレーションは必ず名前を持つ（モデルの名前、無ければ既定名か一意化した名前）
            var constraintName = foreignKeyNames[rel];

            AppendBeforeForeignKeyStatement(sb, rel);
            ForeignKeyStatementNotes.Append(sb, rel, pkEntity, fkEntity, DialectName);

            var referentialActions = BuildReferentialActionClause(rel);

            // 複合外部キーは構成列を宣言順にカンマ区切りで並べる（単列なら従来と同一の出力）
            var fkColumnList = string.Join(
                ", ",
                ForeignKeyColumnPairResolver.ChildColumns(columnPairs).Select(QuoteSimpleName)
            );
            var pkColumnList = string.Join(
                ", ",
                ForeignKeyColumnPairResolver.ParentColumns(columnPairs).Select(QuoteSimpleName)
            );

            AppendForeignKeyStatement(
                sb,
                fkTable,
                constraintName,
                fkColumnList,
                pkTable,
                pkColumnList,
                referentialActions
            );
        }

        // 全 CREATE TABLE / FK の後に、テーブル・列の説明を方言別の構文で出力する
        // （説明を持つ図でのみ出力＝説明が無い図では 1 行も出さない）
        AppendDescriptions(sb, diagram, WrittenTable);

        return sb.ToString();
    }

    /// <summary>テーブル名を方言のクォート方式で修飾する（<c>schema.table</c> はスキーマ・テーブルを個別にクォートして分割する）</summary>
    protected abstract string QuoteQualifiedName(string name);

    /// <summary>この方言の識別子の長さの上限（既定名を縮めるのに使う＝方言の識別子クラスの <c>Limit</c> を返す）</summary>
    /// <remarks>
    /// DDL の方言は図の対象 DBMS と食い違い得るので、図からは引かずに生成器の方言の値を使う
    /// （経路の正本は <see cref="ConstraintNames"/> の XmlDoc）。抽象にして、方言が宣言を忘れたらビルドで止まる形にする。
    /// </remarks>
    protected abstract IdentifierLengthLimit IdentifierLimit { get; }

    /// <summary>この方言の DB で、制約名（主キー・一意制約・外部キー）がどの範囲で重なってはいけないか</summary>
    /// <remarks>
    /// <para>
    /// DDL の入口が、作る制約の名前がこの範囲で重なる図を、制約と表を名指しして止める（<see cref="SqlNameDuplicates.ValidateConstraintNames"/>）。
    /// 止めないと、DDL を流したときに 2 つ目の制約を作る文が DB に断られ、前の文だけが適用されて止まる。
    /// </para>
    /// <para>
    /// 同じ事実はプロバイダーの同期の宣言（<see cref="SyncDialectCapabilities.ConstraintNameScope"/>）も持つが、生成器はプロバイダーを知らない
    /// （<see cref="IdentifierLimit"/> と同じく生成器が自分の方言の値を持つ）。5 方言の値が同期の宣言と一致することは
    /// <c>IdentifierLengthLimitDeclarationTests</c> の <c>ConstraintNameScope_MatchesSyncDeclaration</c> が固定する。
    /// 抽象にして、方言が宣言を忘れたらビルドで止まる形にする。
    /// </para>
    /// </remarks>
    protected internal abstract ConstraintNameScope ConstraintNameScope { get; }

    /// <summary>この生成器が出力する方言の名前（<see cref="DialectNames"/>）</summary>
    /// <remarks>
    /// 図で表せない定義の扱い（<see cref="UnsupportedTreatments"/>）をこの方言のマスで引くのに使う。
    /// DDL の方言は図の対象 DBMS と食い違い得るので図からは引かない。抽象にして、方言が宣言を忘れたらビルドで止まる形にする。
    /// </remarks>
    protected abstract string DialectName { get; }

    /// <summary>カラム名など単一識別子を方言のクォート方式でクォートする</summary>
    protected abstract string QuoteSimpleName(string name);

    /// <summary>制約名を方言のクォート方式でクォートする（エスケープ込み）</summary>
    protected abstract string QuoteConstraintName(string constraintName);

    /// <summary><c>ON DELETE</c> / <c>ON UPDATE</c> の参照アクション句を組み立てる</summary>
    /// <remarks>既定実装は共通ヘルパーへ委譲する。方言固有の制限がある場合は派生クラスで上書きする。</remarks>
    protected virtual string BuildReferentialActionClause(Relationship relationship) =>
        ForeignKeyReferentialActionHelper.BuildReferentialActionClause(
            relationship.OnDelete,
            relationship.OnUpdate
        );

    /// <summary>外部キーを足す文を出力する</summary>
    /// <remarks>参照先の表の名前の引き方が違う方言（MySQL）だけが上書きする。</remarks>
    /// <param name="sb">出力先</param>
    /// <param name="childTable">SQL に書く子の表の名前（スキーマで修飾されうる）</param>
    /// <param name="constraintName">外部キーの名前</param>
    /// <param name="childColumns">子の列の並び（クォート済み）</param>
    /// <param name="parentTable">SQL に書く親の表の名前（スキーマで修飾されうる）</param>
    /// <param name="parentColumns">親の列の並び（クォート済み）</param>
    /// <param name="referentialActions">参照アクションの句（前置スペース込み。無ければ空）</param>
    protected virtual void AppendForeignKeyStatement(
        StringBuilder sb,
        string childTable,
        string constraintName,
        string childColumns,
        string parentTable,
        string parentColumns,
        string referentialActions
    ) =>
        sb.AppendLine(
            $"ALTER TABLE {QuoteQualifiedName(childTable)} ADD CONSTRAINT {QuoteConstraintName(constraintName)} "
                + $"FOREIGN KEY ({childColumns}) REFERENCES {QuoteQualifiedName(parentTable)} ({parentColumns}){referentialActions};"
        );

    /// <summary>FK の <c>ALTER TABLE</c> 文を出力する直前に追加行を出力するフック（既定は何もしない）</summary>
    /// <remarks>Oracle の <c>ON UPDATE</c> 非対応の注意コメントなど、方言固有の前置き出力に用いる。</remarks>
    protected virtual void AppendBeforeForeignKeyStatement(
        StringBuilder sb,
        Relationship relationship
    ) { }

    /// <summary>型の綴りだけで、DB が値を採番する列になるか（採番の略記か。PostgreSQL の <c>serial</c> など）</summary>
    /// <remarks>採番列の注記（<see cref="IdentityColumnComment"/>）が読む。抽象にして、方言が答えを忘れたらビルドで止まる形にする。</remarks>
    protected abstract bool IsAutoNumberType(string dataType);

    /// <summary>列定義の NULL 許容の句（前置スペース込み。既定は <c>NULL</c> か <c>NOT NULL</c>）</summary>
    /// <remarks>
    /// 型の綴りが NULL 許容を兼ねる方言（PostgreSQL の採番の略記）だけが上書きする。句を書かない列の NULL 許容は
    /// <see cref="AppendAfterCreateTable"/> で図に合わせる。
    /// </remarks>
    protected virtual string BuildNullabilityClause(Column column) =>
        $" {SyncScriptBuilderHelper.GetNullabilityClause(column)}";

    /// <summary><c>CREATE TABLE</c> の直後（後付けの一意制約・外部キーより前）に、表の定義を補う文を出力するフック（既定は何もしない）</summary>
    /// <param name="sb">出力先</param>
    /// <param name="writtenTable">SQL に書く表の名前（スキーマで修飾されうる。クォートの前）</param>
    /// <param name="entity">作った表</param>
    protected virtual void AppendAfterCreateTable(
        StringBuilder sb,
        string writtenTable,
        Entity entity
    ) { }

    /// <summary>列定義行の末尾（NULL 許容句の後）に付与する方言固有の句を返す（既定は空）</summary>
    /// <remarks>MySQL のインライン列 <c>COMMENT '…'</c> のように、列定義の一部として説明を書く方言で用いる。</remarks>
    protected virtual string BuildColumnDefinitionSuffix(Column column) => string.Empty;

    /// <summary><c>CREATE TABLE</c> の閉じ括弧の直後・文末セミコロンの前に付与する方言固有の句を返す（既定は空）</summary>
    /// <remarks>MySQL のテーブル <c>COMMENT='…'</c> 句のように、テーブル定義の一部として説明を書く方言で用いる。</remarks>
    protected virtual string BuildTableOptionsSuffix(Entity entity) => string.Empty;

    /// <summary>全 <c>CREATE TABLE</c> / FK の後に、テーブル・列の説明を後続の文として出力するフック（既定は何もしない）</summary>
    /// <remarks>
    /// SQL Server（拡張プロパティ）・PostgreSQL / Oracle（<c>COMMENT ON</c>）のように、説明を独立した文で表現する方言が上書きする。
    /// MySQL は列定義インラインの <c>COMMENT</c> で表現するため本フックは使わず、<see cref="BuildColumnDefinitionSuffix"/> /
    /// <see cref="BuildTableOptionsSuffix"/> を用いる。
    /// </remarks>
    /// <param name="sb">出力先</param>
    /// <param name="diagram">対象の ER 図定義</param>
    /// <param name="writtenTable">SQL に書く表の名前（スキーマで修飾されうる。クォートの前）を返す関数</param>
    protected virtual void AppendDescriptions(
        StringBuilder sb,
        ErDiagram diagram,
        Func<Entity, string> writtenTable
    ) { }

    /// <summary>説明を独立した文で出力する方言向けの共通ループ（SQL Server / PostgreSQL / Oracle が共有する）</summary>
    /// <remarks>
    /// テーブルとその列を順に走査し、空白でない説明を持つものだけ <paramref name="tableStatement"/> /
    /// <paramref name="columnStatement"/> で文へ変換して出力する。1 文でも出力する場合のみ、
    /// 直前の CREATE / FK ブロックと視覚的に区切るための空行を 1 行だけ前置する
    /// （説明を持つ図でのみ出力＝説明が無ければ本メソッドは何も書かない）。
    /// </remarks>
    /// <param name="sb">出力先</param>
    /// <param name="diagram">対象の ER 図定義</param>
    /// <param name="writtenTable">SQL に書く表の名前を返す関数</param>
    /// <param name="tableStatement">テーブルの説明文を組み立てるデリゲート（SQL に書く表の名前・説明を受け取る）</param>
    /// <param name="columnStatement">カラムの説明文を組み立てるデリゲート（SQL に書く表の名前・列を受け取る）</param>
    protected static void AppendDescriptionStatements(
        StringBuilder sb,
        ErDiagram diagram,
        Func<Entity, string> writtenTable,
        Func<string, string, string> tableStatement,
        Func<string, Column, string> columnStatement
    )
    {
        // 先に全説明文を収集し、1 件も無ければ前置の空行ごと何も出力しない
        var statements = new List<string>();

        foreach (var entity in diagram.Entities)
        {
            var table = writtenTable(entity);

            if (DescriptionText.IsPresent(entity.Description))
            {
                statements.Add(tableStatement(table, entity.Description));
            }

            foreach (var col in entity.Columns)
            {
                if (DescriptionText.IsPresent(col.Description))
                {
                    statements.Add(columnStatement(table, col));
                }
            }
        }

        if (statements.Count == 0)
        {
            return;
        }

        // 直前のブロックと区切る空行（出力がある場合のみ）
        sb.AppendLine();

        foreach (var statement in statements)
        {
            sb.AppendLine(statement);
        }
    }
}
