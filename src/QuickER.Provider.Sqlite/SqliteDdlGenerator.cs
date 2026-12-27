using System.Linq;
using System.Text;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Provider.Sqlite;

/// <summary>
/// ER 図から SQLite 向けの DDL（インライン制約付き <c>CREATE TABLE</c>）を生成する
/// </summary>
/// <remarks>
/// <para>
/// SQLite は <c>ALTER TABLE ... ADD CONSTRAINT</c> をサポートしないため、他方言（<see cref="DdlGeneratorBase"/> 派生）が
/// FK を後段の <c>ALTER TABLE</c> で張るのに対し、本ジェネレータは PRIMARY KEY / FOREIGN KEY / UNIQUE を
/// すべて <c>CREATE TABLE</c> 内のインライン制約として出力する。そのため基底の <see cref="DdlGeneratorBase.Build"/> は
/// 使わず、独自に組み立てる。ヘッダコメントは他方言と揃えるため基底と同一の文言を出力する。
/// </para>
/// <list type="bullet">
///   <item>識別子は <see cref="SqliteIdentifier"/> で二重引用符クォートする（<c>"</c> は <c>""</c> にエスケープ）</item>
///   <item>自動採番（<c>AUTOINCREMENT</c>）は出力しない。モデルに自動採番の概念がなく他方言も IDENTITY 等を
///     出力しない（アプリ側採番前提）ため。宣言型を verbatim に維持し、往復無損失を守る</item>
///   <item>PK は単一・複合とも列定義とは分離し、末尾に <c>PRIMARY KEY (...)</c> 制約としてまとめる</item>
///   <item>SQLite にはコメント構文（拡張プロパティ）が無いため、テーブル・カラムの説明は <c>--</c> の SQL コメントとして出力する</item>
///   <item>多対多はジャンクションテーブルが必要なためコメント行のみ出力する</item>
/// </list>
/// </remarks>
public sealed partial class SqliteDdlGenerator : DdlGeneratorBase
{
    /// <inheritdoc />
    protected override IdentifierLengthLimit IdentifierLimit => SqliteIdentifier.Limit;

    /// <inheritdoc/>
    protected override ConstraintNameScope ConstraintNameScope => ConstraintNameScope.None;

    /// <inheritdoc/>
    protected override string DialectName => SqliteProvider.ProviderName;

    // ---- 以下の抽象メンバは基底の共通経路向け。本クラスは Build を上書きするため直接は使わないが、
    //      契約充足のため他方言と同じ SQLite クォート方式を提供する ----

    /// <inheritdoc />
    protected override string QuoteQualifiedName(string name) => SqliteIdentifier.Quote(name);

    /// <inheritdoc />
    protected override string QuoteSimpleName(string name) => SqliteIdentifier.QuoteSimple(name);

    /// <inheritdoc />
    protected override bool IsAutoNumberType(string dataType) => false;

    /// <inheritdoc />
    protected override string QuoteConstraintName(string constraintName) =>
        $"\"{SqliteIdentifier.Escape(constraintName)}\"";

    /// <summary>ER 図定義から SQLite の DDL 文字列を生成する（すべての制約をインラインで出力する）</summary>
    /// <param name="diagram">対象の ER 図定義</param>
    /// <returns>SQLite の DDL スクリプト</returns>
    public override string Build(ErDiagram diagram)
    {
        // DB に作らない論理の制約は、検証も DDL も見ない（DB の図を作るのは LogicalConstraints の 1 か所）
        diagram = LogicalConstraints.ForDatabase(diagram);

        // 列型は識別子でも文字列リテラルでもなく、DDL へ素通しで補間するしか無い
        // （基底の Build を経由しないインライン制約方式なので、ここで同じ関門を通す。
        //  後段の FormatDeclaredType は「SQLite の型名文法に載せるためのクォート」で検証ではない）
        SqlTypeText.Validate(diagram, DialectName);

        // 名前の改行・制御文字も入口で止める（コメントのサニタイズ・識別子のエスケープとの二重化）。
        // あわせて方言の上限を超える名前・方言が表せない文字を含む名前も、場所を名指しして止める
        SqlNameText.Validate(diagram, IdentifierLimit);

        // 列の無い表は CREATE TABLE を出せない（5 方言とも同じ判定で、表を名指しして図全体を止める）
        SqlTableShape.Validate(diagram);

        // 同じ名前の表・表の中で同じ名前の列は同じものを 2 回作ることになる（名指しして図全体を止める）
        SqlNameDuplicates.Validate(diagram.Entities);

        // 基底の入口が見る制約名の重なりは見ない（SQLite は制約名を保存しない＝宣言 ConstraintNameScope が None）

        var sb = new StringBuilder();
        // ヘッダは他方言と揃える（1 行目は QuickER の DDL の目印。生成の日時は書かない）
        sb.AppendLine(DdlScriptFile.HeaderLine);
        sb.AppendLine();

        var entitiesById = diagram.Entities.ToDictionary(entity => entity.Id);

        // テーブルごとに、そのテーブルを子（FK 保有側）とするリレーションを引けるよう索引化する。
        // SQLite は FK を CREATE TABLE 内へ書くため、テーブル生成時点で FK 情報が必要になる。
        var foreignKeysByChild = BuildForeignKeyIndex(diagram, entitiesById);

        // 一意制約の名前を図全体で 1 回だけ決める（名前の無い制約の合成名がほかの制約とぶつかれば番号つき）
        var uniqueConstraintNames = ConstraintNames.ResolveUniqueConstraintNames(
            diagram.Entities,
            diagram.Relationships,
            IdentifierLimit
        );

        foreach (var entity in diagram.Entities)
        {
            AppendCreateTable(sb, entity, foreignKeysByChild, uniqueConstraintNames);
            sb.AppendLine();
        }

        // 多対多はジャンクションテーブルが必要なのでコメントのみ出力する（他方言と同挙動）
        foreach (var rel in diagram.Relationships)
        {
            if (rel.Type != RelationshipType.ManyToMany)
            {
                continue;
            }

            if (
                entitiesById.TryGetValue(rel.SourceEntityId, out var pkEntity)
                && entitiesById.TryGetValue(rel.TargetEntityId, out var fkEntity)
            )
            {
                sb.AppendLine(
                    // テーブル名は自由入力なので改行・制御文字を畳んでコメント行の突き破りを防ぐ（基底と同一規則）
                    $"-- Many-to-many ({SqlComment.Sanitize(pkEntity.TableName)} <-> {SqlComment.Sanitize(fkEntity.TableName)}): "
                        + "define a junction table separately."
                );
            }
        }

        return sb.ToString();
    }

    /// <summary>1 テーブル分の <c>CREATE TABLE</c>（インライン PK / FK / 説明コメント）を出力する</summary>
    private void AppendCreateTable(
        StringBuilder sb,
        Entity entity,
        IReadOnlyDictionary<Guid, List<ResolvedForeignKey>> foreignKeysByChild,
        IReadOnlyDictionary<UniqueConstraint, string> uniqueConstraintNames
    )
    {
        var pks = entity.GetPrimaryKeyColumnsInOrder();
        var fks = foreignKeysByChild.TryGetValue(entity.Id, out var list)
            ? list
            : new List<ResolvedForeignKey>();

        // SQLite にはコメント構文が無いため、テーブルの説明は -- コメントで前置する
        if (DescriptionText.IsPresent(entity.Description))
        {
            // テーブル名・説明とも自由入力なので改行・制御文字を畳んでコメント行の突き破りを防ぐ
            sb.AppendLine(
                $"-- {SqlComment.Sanitize(entity.TableName)}: {SqlComment.Sanitize(entity.Description)}"
            );
        }

        // ドットを含む表名は添付したデータベースの表と読まれる（扱いの表が注記とする方言だけ書き添える）
        SchemaQualifiedTableNameNote.Append(sb, entity.TableName, DialectName);

        // 外部キーの行を先に組み、子と親が違う DB の外部キーは作らずに CREATE TABLE の前へ注記する
        var foreignKeyLines = new List<string>();

        foreach (var fk in fks)
        {
            if (BuildForeignKeyConstraint(entity.TableName, fk) is { } line)
            {
                foreignKeyLines.Add(line);
            }
            else
            {
                CrossSchemaForeignKeyNote.Append(
                    sb,
                    fk.ConstraintName,
                    entity.TableName,
                    fk.ParentTableName,
                    DialectName,
                    UnsupportedFeature.Ddl
                );
            }
        }

        sb.AppendLine($"CREATE TABLE {SqliteIdentifier.Quote(entity.TableName)} (");

        // 末尾に別立てで出す制約行（PK・UNIQUE・全 FK）を収集する
        var trailingConstraints = new List<string>();

        if (pks.Count > 0)
        {
            trailingConstraints.Add(BuildPrimaryKeyConstraintLine(entity.TableName, pks));
        }

        // UNIQUE 制約は PK 行と FK 行の間に出力する（他方言の並びと揃える）。
        // 主キーと同じ列集合の一意制約は省いて注記する（扱いの表の SQLite の DDL のマス）
        var (uniques, uniqueNotes) = UniqueConstraintOnPrimaryKeyNote.Split(
            entity,
            UniqueConstraintNaming.ResolveAll(
                entity,
                uniqueConstraintNames,
                SqliteIdentifier.Limit
            ),
            DialectName,
            UnsupportedFeature.Ddl
        );

        foreach (var unique in uniques)
        {
            trailingConstraints.Add(BuildUniqueConstraintLine(unique.Name, unique.ColumnNames));
        }

        trailingConstraints.AddRange(foreignKeyLines);

        // 列定義を出力する。後続の列行または末尾制約行が続く場合はカンマで区切る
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

            var line = BuildColumnDefinition(col);

            var hasMoreColumns = i < entity.Columns.Count - 1;

            if (hasMoreColumns || trailingConstraints.Count > 0)
            {
                line += ",";
            }

            sb.AppendLine(line);

            // カラムの説明は -- コメントで各列行の直後に添える
            if (DescriptionText.IsPresent(col.Description))
            {
                // 列名・説明とも自由入力なので改行・制御文字を畳んでコメント行の突き破りを防ぐ
                sb.AppendLine(
                    $"    -- {SqlComment.Sanitize(col.Name)}: {SqlComment.Sanitize(col.Description)}"
                );
            }
        }

        foreach (var note in uniqueNotes)
        {
            sb.AppendLine(note);
        }

        // 外部キーの注記（NOT NULL の子の列への SET NULL など）は、制約行の前に字下げして書く
        foreach (var note in fks.SelectMany(fk => fk.Notes))
        {
            sb.AppendLine("    " + note);
        }

        for (var i = 0; i < trailingConstraints.Count; i++)
        {
            var isLast = i == trailingConstraints.Count - 1;
            sb.AppendLine(trailingConstraints[i] + (isLast ? string.Empty : ","));
        }

        sb.AppendLine(");");
    }

    /// <summary>主キー制約行（<c>CONSTRAINT "PK_..." PRIMARY KEY (...)</c>）を組み立てる</summary>
    /// <remarks>同期のテーブル再構築でも同じ形の PK 制約を出すため共有する（出力はここへ集約）。</remarks>
    internal static string BuildPrimaryKeyConstraintLine(
        string tableName,
        IReadOnlyList<Column> pks
    )
    {
        var pkCols = string.Join(", ", pks.Select(p => SqliteIdentifier.QuoteSimple(p.Name)));
        return $"    CONSTRAINT \"{SqliteIdentifier.Escape(ConstraintNames.PrimaryKey(tableName, SqliteIdentifier.Limit))}\" PRIMARY KEY ({pkCols})";
    }

    /// <summary>一意制約行（<c>CONSTRAINT "…" UNIQUE (…)</c>）を組み立てる</summary>
    /// <param name="constraintName">解決済みの制約名（<see cref="UniqueConstraintNaming"/> が解決したもの）</param>
    /// <param name="columnNames">構成列名（宣言順）</param>
    internal static string BuildUniqueConstraintLine(
        string constraintName,
        IReadOnlyList<string> columnNames
    )
    {
        var cols = string.Join(", ", columnNames.Select(SqliteIdentifier.QuoteSimple));
        return $"    CONSTRAINT \"{SqliteIdentifier.Escape(constraintName)}\" UNIQUE ({cols})";
    }

    /// <summary>1 列分の列定義を組み立てる（型・NULL 許容。宣言型は verbatim に維持する）</summary>
    /// <remarks>同期のテーブル再構築でも同じ列定義を出すため <c>internal</c> で共有する。</remarks>
    internal static string BuildColumnDefinition(Column col)
    {
        var nameAndType =
            $"    {SqliteIdentifier.QuoteSimple(col.Name)} {FormatDeclaredType(col.DataType)}";

        // PK 列は IsNullable の設定値に関わらず NOT NULL を強制する
        var nullClause = ColumnNullability.AllowsNull(col) ? "NULL" : "NOT NULL";
        return $"{nameAndType} {nullClause}";
    }

    /// <summary>宣言型を SQLite の CREATE TABLE で受理される形へ整形する（verbatim 往復を保ちつつ構文エラーを避ける）</summary>
    /// <remarks>
    /// SQLite の型名文法は括弧内引数を「符号付き数値（1 個または 2 個）」に限定するため、
    /// <c>NVARCHAR(MAX)</c> / <c>VARBINARY(MAX)</c> のような非数値引数はそのままだと <c>near "MAX": syntax error</c> になる。
    /// SQLite は<b>型名を二重引用符でクォートする</b>と 1 個の型名トークンとして受理し、<c>PRAGMA table_info</c> は
    /// クォートを外した文字列を verbatim に返す（<see cref="SqliteSchemaImporter"/> が元の表記どおり読み戻せる）。
    /// 2 語以上の型は、いつもクォートする（宣言型は任意の語の並びで、語の間の空白の数も含めて元の表記どおり読み戻せる）。
    /// そのまま出力するのは、1 語の型と、数値引数だけを持つ 1 語の型。型の表記から決まる列の親和性は、クォートの有無で変わらない。
    /// </remarks>
    private static string FormatDeclaredType(string dataType)
    {
        if (string.IsNullOrWhiteSpace(dataType))
        {
            return dataType;
        }

        // SQLite が素の型名として受理できる形（"名前" ＋ 省略可能な "(数値)" / "(数値,数値)"）かを判定する
        return DeclaredTypeIsParseableUnquoted(dataType)
            ? dataType
            : $"\"{SqliteIdentifier.Escape(dataType.Trim())}\"";
    }

    /// <summary>宣言型をクォートなしで書くか（1 語で、括弧内が符号付き数値のみか）</summary>
    private static bool DeclaredTypeIsParseableUnquoted(string dataType) =>
        UnquotedDeclaredTypePattern().IsMatch(dataType);

    // 1 語の型名 ＋ 省略可能な括弧引数（符号付き数値 1 個または 2 個）
    [System.Text.RegularExpressions.GeneratedRegex(
        @"^\s*[a-zA-Z_][a-zA-Z0-9_]*\s*(\(\s*[+-]?[0-9]+\s*(,\s*[+-]?[0-9]+\s*)?\))?\s*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase
            | System.Text.RegularExpressions.RegexOptions.CultureInvariant
    )]
    private static partial System.Text.RegularExpressions.Regex UnquotedDeclaredTypePattern();

    /// <summary>解決済み外部キー情報からインライン <c>FOREIGN KEY</c> 制約行を組み立てる（子と親が違う DB なら <c>null</c>）</summary>
    private static string? BuildForeignKeyConstraint(
        string childTableName,
        ResolvedForeignKey fk
    ) =>
        BuildForeignKeyConstraintLine(
            fk.ConstraintName,
            childTableName,
            fk.FkColumnNames,
            fk.ParentTableName,
            fk.PkColumnNames,
            fk.OnDelete,
            fk.OnUpdate
        );

    /// <summary>
    /// インライン <c>FOREIGN KEY</c> 制約行を各要素から組み立てる（DDL 生成と同期の表の追加・再構築で共有する）。
    /// 子と親が違う DB の表なら外部キーを作れないので <c>null</c> を返す（呼び出し側が省いて注記する）
    /// </summary>
    /// <remarks>
    /// 構成列は宣言順にカンマ区切りで並べる（単列なら従来と同一の出力）。<c>REFERENCES</c> には親の表の部分だけを書く
    /// （<see cref="SqliteIdentifier.QuoteReferencedTable"/>）。
    /// </remarks>
    internal static string? BuildForeignKeyConstraintLine(
        string constraintName,
        string childTableName,
        IReadOnlyList<string> fkColumnNames,
        string parentTableName,
        IReadOnlyList<string> pkColumnNames,
        ForeignKeyReferentialAction onDelete,
        ForeignKeyReferentialAction onUpdate
    )
    {
        if (
            SqliteIdentifier.QuoteReferencedTable(childTableName, parentTableName)
            is not { } referencedTable
        )
        {
            return null;
        }

        var referentialActions = ForeignKeyReferentialActionHelper.BuildReferentialActionClause(
            onDelete,
            onUpdate
        );
        var fkColumnList = string.Join(", ", fkColumnNames.Select(SqliteIdentifier.QuoteSimple));
        var pkColumnList = string.Join(", ", pkColumnNames.Select(SqliteIdentifier.QuoteSimple));

        return $"    CONSTRAINT \"{SqliteIdentifier.Escape(constraintName)}\" "
            + $"FOREIGN KEY ({fkColumnList}) "
            + $"REFERENCES {referencedTable} ({pkColumnList}){referentialActions}";
    }

    /// <summary>リレーション一覧を「子テーブル ID → その子が持つ FK 一覧」へ解決する</summary>
    /// <remarks>基底と同じ FK 解決規則（列ペアが唯一の正本・推測フォールバックなし）を踏襲する。</remarks>
    private static Dictionary<Guid, List<ResolvedForeignKey>> BuildForeignKeyIndex(
        ErDiagram diagram,
        IReadOnlyDictionary<Guid, Entity> entitiesById
    )
    {
        var index = new Dictionary<Guid, List<ResolvedForeignKey>>();

        // 外部キー名は同期の差分・スクリプトと同じ規則で求める（名前の無い同じ組の 2 本目は一意化される）
        var foreignKeyNames = ConstraintNames.ResolveForeignKeyNames(
            diagram.Entities,
            diagram.Relationships,
            SqliteIdentifier.Limit
        );

        foreach (var rel in diagram.Relationships)
        {
            // 多対多はコメント出力のみ（FK 制約は張らない）
            if (rel.Type == RelationshipType.ManyToMany)
            {
                continue;
            }

            // 親（PK 側 = Source）・子（FK 保有 = Target）が解決できないリレーションはスキップする
            if (!entitiesById.TryGetValue(rel.SourceEntityId, out var pkEntity))
            {
                continue;
            }

            if (!entitiesById.TryGetValue(rel.TargetEntityId, out var fkEntity))
            {
                continue;
            }

            // 列ペアが外部キー定義の唯一の正本（推測フォールバックなし）。
            // ペアが 0 件、または解決できない列を含むリレーションは FK を生成できないためスキップする
            var columnPairs = ForeignKeyColumnPairResolver.Resolve(rel, pkEntity, fkEntity);

            if (columnPairs is null)
            {
                continue;
            }

            // 親子を引けたリレーションは必ず名前を持つ（モデルの名前、無ければ既定名か一意化した名前）
            var constraintName = foreignKeyNames[rel];

            if (!index.TryGetValue(fkEntity.Id, out var list))
            {
                list = new List<ResolvedForeignKey>();
                index[fkEntity.Id] = list;
            }

            list.Add(
                new ResolvedForeignKey(
                    constraintName,
                    [.. ForeignKeyColumnPairResolver.ChildColumns(columnPairs)],
                    pkEntity.TableName,
                    [.. ForeignKeyColumnPairResolver.ParentColumns(columnPairs)],
                    rel.OnDelete,
                    rel.OnUpdate,
                    ForeignKeyStatementNotes.Lines(rel, pkEntity, fkEntity, DialectNames.Sqlite)
                )
            );
        }

        return index;
    }

    /// <summary>DDL 出力用に解決済みの外部キー 1 件</summary>
    /// <param name="ConstraintName">FK 制約名</param>
    /// <param name="FkColumnNames">子テーブル側の外部キー列名（宣言順。複合外部キーは 2 件以上）</param>
    /// <param name="ParentTableName">参照先（親）テーブル名</param>
    /// <param name="PkColumnNames">参照先（親）の被参照列名（宣言順。子側と同数・同順）</param>
    /// <param name="OnDelete">親行削除時の参照アクション</param>
    /// <param name="OnUpdate">親キー更新時の参照アクション</param>
    /// <param name="Notes">外部キーの制約行の前に書く注意コメント（<see cref="ForeignKeyStatementNotes.Lines"/>）</param>
    private sealed record ResolvedForeignKey(
        string ConstraintName,
        IReadOnlyList<string> FkColumnNames,
        string ParentTableName,
        IReadOnlyList<string> PkColumnNames,
        ForeignKeyReferentialAction OnDelete,
        ForeignKeyReferentialAction OnUpdate,
        IReadOnlyList<string> Notes
    );
}
