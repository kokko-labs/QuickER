using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider;

/// <summary>
/// 図の名前（テーブル名・列名・制約名）が DDL・同期スクリプトへ出せる形かを検証する
/// </summary>
/// <remarks>
/// <para>
/// 名前は GUI の自由入力・DB 取込・DBML/Excel 取込・MCP/AI 経由の任意文字列で、改行・制御文字を入れられる。
/// 出力側には 2 つの防壁がある——<c>--</c> 行コメントへ載せるときの <see cref="SqlComment.Sanitize"/> と、
/// 識別子として出すときの方言別 <c>Escape</c>——が、埋め込み箇所は DDL 生成・同期スクリプト生成の 5 方言に
/// 散っており、<b>1 箇所でも通し忘れるとそこが即座に武器になる</b>（コメント行の突き破りは任意 SQL の実行）。
/// </para>
/// <para>
/// そこで型表記（<see cref="SqlTypeText"/>）と同じ位置＝生成の入口で、名前の改行・制御文字を名指しで拒否する。
/// 出力側の防壁は残したうえでの二重化で、「単一の漏れが致命傷にならない」ことを構造で担保する。
/// </para>
/// <para>
/// 止めるのは改行・制御文字だけ。<c>"</c> / <c>]</c> / <c>'</c> / <c>$</c> は DB 取込で実在し得る名前で、
/// 出力側のエスケープで正しく扱えるため止める理由が無い（C# コード生成側の生成前診断と同じ線引き）。
/// </para>
/// <para>
/// 同じ入口で、空（空白だけも同じ）の表と列の名前を断る。空の識別子を書いた文は DB に断られ、DDL が暗黙コミットされる方言では、
/// 前の文で外した制約が消えたまま残る。SQLite だけは空の名前の表と列を作れるので、修飾の無い名前を通す
/// （<see cref="IdentifierLengthLimit.AcceptsBlankNames"/>）。
/// </para>
/// <para>
/// 同じ入口で、方言の識別子の長さの上限を超える名前と、方言が表せない文字（MySQL の BMP の外の文字）を含む名前も
/// 場所を名指しして拒否する（判定は <see cref="IdentifierLengthLimit.AcceptsTableName"/> /
/// <see cref="IdentifierLengthLimit.Accepts"/>＝Model の宣言 1 か所）。そのまま出すと SQL Server・MySQL・Oracle は DDL の適用で断り、
/// PostgreSQL は黙って切り詰め（取り込み直すと別の名前・上限の後ろでだけ違う 2 つの名前は同じ名前）、MySQL は BMP の外の文字を
/// 黙って <c>?</c> へ置き換える。QuickER が付ける既定名は生成のときに上限へ収めている（<see cref="IdentifierLengthLimit.Fit"/>）ので、
/// ここで断るのは利用者が付けた名前（と DB から取り込んだ名前）だけになる。
/// </para>
/// </remarks>
public static class SqlNameText
{
    /// <summary>名前が SQL へ出せる形か（改行・制御文字を含まないか）</summary>
    /// <remarks>判定規則は <see cref="SqlComment.ContainsControlCharacter"/> と共有する（片方だけ変えないこと）。</remarks>
    public static bool IsSafe(string? name) => !SqlComment.ContainsControlCharacter(name);

    /// <summary>図の全名前を検証し、出せない名前があれば名指しで例外を投げる（DDL 生成の入口）</summary>
    /// <param name="diagram">図</param>
    /// <param name="limit">DDL の方言の識別子の長さの上限（方言の識別子クラスの <c>Limit</c>）</param>
    /// <exception cref="InvalidOperationException">
    /// 改行・制御文字を含む名前、空の表か列の名前、または上限を超える・表せない文字を含む名前がある場合
    /// </exception>
    public static void Validate(ErDiagram diagram, IdentifierLengthLimit limit) =>
        Validate(DiagramNames(diagram), limit, string.Empty, string.Empty);

    /// <summary>図のスキーマの名前を検証し、出せない名前なら名指しで例外を投げる（取込と DDL 生成の入口）</summary>
    /// <param name="tableSchema">この方言で使う図のスキーマの名前（使わないなら <c>null</c>＝検証しない）</param>
    /// <param name="limit">方言の識別子の長さの上限（方言の識別子クラスの <c>Limit</c>）</param>
    /// <exception cref="InvalidOperationException">改行・制御文字か <c>.</c> を含むとき、上限を超えるとき、表せない文字を含むとき</exception>
    public static void ValidateTableSchema(string? tableSchema, IdentifierLengthLimit limit)
    {
        if (tableSchema is null)
        {
            return;
        }

        Validate(
            [new(tableSchema, NameRole.TableSchema, TableSchemaLocation)],
            limit,
            unsafeAdvice: string.Empty,
            blankAdvice: string.Empty
        );
    }

    /// <summary>実行計画が同期スクリプトへ書く全名前を検証し、出せない名前があれば名指しで例外を投げる（同期生成の入口）</summary>
    /// <remarks>
    /// <para>
    /// 同期スクリプトに書く名前だけを拾う＝文の名前のメンバーの全部（表名・列名・制約名・外部キーの親子の表と列の組。表を作る文は
    /// 表の定義の全部の名前）、テーブル再構築の合成後定義と写す列とインライン外部キー、ネイティブ列順変更の移動列。
    /// </para>
    /// <para>
    /// スクリプトに書かない名前（差分の項目が持つ表の定義の、文が書かない列・一意制約の名前など）は見ない。断る理由は「その名前を SQL に書けない」
    /// ことなので、書かない名前で同期を止めない（型の検証が型を書き出す文だけを見るのと同じ考え方）。DDL 生成の入口は図の全部の名前を見る。
    /// </para>
    /// </remarks>
    /// <param name="plan">実行計画</param>
    /// <param name="limit">同期の方言の識別子の長さの上限（方言の識別子クラスの <c>Limit</c>）</param>
    /// <exception cref="InvalidOperationException">
    /// 改行・制御文字を含む名前、空の表か列の名前、または上限を超える・表せない文字を含む名前がある場合
    /// </exception>
    public static void Validate(SyncPlan plan, IdentifierLengthLimit limit) =>
        Validate(PlanNames(plan), limit, UnsafeDatabaseNameAdvice, BlankDatabaseNameAdvice);

    /// <summary>改行・制御文字を含む名前が DB の側にあるときの直し方（付け直す主キーの名前は図に出ない）</summary>
    private const string UnsafeDatabaseNameAdvice =
        " If the name is in the database, rename it there, or deselect the changes to that table or column to run the rest.";

    /// <summary>空の名前が DB の側にあるときの直し方（図に名前を付けても、DB の表と列の名前は変わらない）</summary>
    private const string BlankDatabaseNameAdvice =
        " If the name is blank in the database, deselect the changes to that table or column to run the rest.";

    /// <summary>名前の一覧を、制御文字 → 空の名前 → スキーマの名前の <c>.</c> → 長さと文字の順に検証する（例外文は英語が正本）</summary>
    /// <remarks>
    /// 名前そのものを文面へ載せるが、表示前に制御文字を空白へ畳む（例外文を表示する側の行構造を壊さないため）。
    /// 制御文字を先に見るのは、制御文字を含む名前の長さを数えても意味が無いため。
    /// </remarks>
    /// <param name="names">検証する名前の一覧</param>
    /// <param name="limit">方言の識別子の長さの上限</param>
    /// <param name="unsafeAdvice">改行・制御文字を含む名前を断る文の末尾に足す、入口ごとの直し方（無ければ空文字列）</param>
    /// <param name="blankAdvice">空の名前を断る文の末尾に足す、入口ごとの直し方（無ければ空文字列）</param>
    private static void Validate(
        List<NameOccurrence> names,
        IdentifierLengthLimit limit,
        string unsafeAdvice,
        string blankAdvice
    )
    {
        var unsafeNames = names
            .Where(occurrence => !IsSafe(occurrence.Name))
            .Select(occurrence => occurrence.Locate(SqlComment.Sanitize(occurrence.Name)))
            .ToList();

        if (unsafeNames.Count > 0)
        {
            throw new InvalidOperationException(
                "The following names contain a line break or control character and cannot be written into SQL safely: "
                    + string.Join(", ", unsafeNames.Distinct(StringComparer.Ordinal))
                    + ". Remove the line breaks and control characters from the names in the diagram."
                    + unsafeAdvice
            );
        }

        var blankNames = names
            .Where(occurrence => IsUnusableBlank(occurrence, limit))
            .Select(occurrence => occurrence.Locate(occurrence.Name!))
            .ToList();

        if (blankNames.Count > 0)
        {
            throw new InvalidOperationException(
                "The following names are blank and cannot be used in this database: "
                    + string.Join(", ", blankNames.Distinct(StringComparer.Ordinal))
                    + ". Name the tables and columns in the diagram. In a schema-qualified table name, both sides of the first dot need a name."
                    + blankAdvice
            );
        }

        // 表の名前の前に付けた a.b.Orders は、最初の . で分けてスキーマ a の表 b.Orders と読まれ、別の表を指す
        var dottedSchema = names.FirstOrDefault(occurrence =>
            occurrence is { Role: NameRole.TableSchema, Name: { } name }
            && SchemaQualifiedName.TrySplit(name, out _, out _)
        );

        if (dottedSchema.Name is { } dotted)
        {
            throw new InvalidOperationException(
                $"The schema name of the diagram contains a dot and cannot be used: {dottedSchema.Locate(dotted)}."
                    + " A table name is split into the schema and the table at its first dot."
            );
        }

        var rejected = new List<string>();

        foreach (var occurrence in names)
        {
            if (string.IsNullOrEmpty(occurrence.Name))
            {
                continue;
            }

            if (
                limit.DescribeViolation(
                    occurrence.Name,
                    occurrence.Role is NameRole.Table or NameRole.UnwrittenTable
                ) is
                { } reason
            )
            {
                rejected.Add($"{occurrence.Locate(occurrence.Name)} {reason}");
            }
        }

        if (rejected.Count > 0)
        {
            throw new InvalidOperationException(
                "The following names cannot be used in this database: "
                    + string.Join("; ", rejected.Distinct(StringComparer.Ordinal))
                    + ". Shorten or rename them in the diagram."
            );
        }
    }

    /// <summary>空（空白だけも同じ）のために SQL に書けない名前か（名前の無い制約と、値の無い出どころは含まない）</summary>
    /// <remarks>
    /// <para>
    /// 名前の無い制約は、書き出す側が既定の名前を付ける。値の無い出どころ（null）は、名前が無いことを表す値（列順の変更の「先頭へ」など）。
    /// </para>
    /// <para>
    /// スキーマで修飾した表の名前は、最初の <c>.</c> の両側を別々に見て、片側でも空ならどの方言でも書けない。修飾の無い空の表の名前と
    /// 空の列の名前は、作れる方言（<see cref="IdentifierLengthLimit.AcceptsBlankNames"/>）では書ける。
    /// </para>
    /// <para>
    /// 制約を外す文の構成列と参照先の表（<see cref="NameRole.UnwrittenColumn"/>・<see cref="NameRole.UnwrittenTable"/>）は断らない。
    /// 空白だけの名前の列と表は DB には在りえて、図は前後の空白を除いて空の名前で持つ。外す文は制約の名前だけで書けるので、断ると
    /// 通る同期まで止まる。
    /// </para>
    /// </remarks>
    private static bool IsUnusableBlank(NameOccurrence occurrence, IdentifierLengthLimit limit)
    {
        if (
            occurrence.Name is not { } name
            || occurrence.Role
                is NameRole.Constraint
                    or NameRole.UnwrittenTable
                    or NameRole.UnwrittenColumn
        )
        {
            return false;
        }

        if (
            occurrence.Role == NameRole.Table
            && SchemaQualifiedName.TrySplit(name, out var schema, out var table)
        )
        {
            return string.IsNullOrWhiteSpace(schema) || string.IsNullOrWhiteSpace(table);
        }

        return !limit.AcceptsBlankNames && string.IsNullOrWhiteSpace(name);
    }

    /// <summary>名前の役割</summary>
    private enum NameRole
    {
        /// <summary>表の名前（最初の <c>.</c> でスキーマと表に分けて測る）</summary>
        Table,

        /// <summary>列の名前</summary>
        Column,

        /// <summary>外す外部キーの参照先の表の名前（外す文は制約の名前で外すので、空でも断らない。長さは表の名前として測る）</summary>
        UnwrittenTable,

        /// <summary>外す制約の列の名前（外す文は制約の名前で外すので、空でも断らない）</summary>
        UnwrittenColumn,

        /// <summary>一意制約か外部キーの名前（空なら、書き出す側が既定の名前を付ける）</summary>
        Constraint,

        /// <summary>図のスキーマの名前（<c>.</c> を含むと断る）</summary>
        TableSchema,
    }

    /// <summary>名前と、名前の役割・置き場所の表記</summary>
    private readonly record struct NameOccurrence(
        string? Name,
        NameRole Role,
        Func<string, string> Locate
    );

    /// <summary>図が DDL へ出す名前の一覧</summary>
    private static List<NameOccurrence> DiagramNames(ErDiagram diagram)
    {
        var names = new List<NameOccurrence>();

        foreach (var entity in diagram.Entities)
        {
            AddEntityNames(names, entity.TableName, entity);
        }

        foreach (var relationship in diagram.Relationships)
        {
            names.Add(new(relationship.ConstraintName, NameRole.Constraint, ForeignKeyLocation));
        }

        return names;
    }

    /// <summary>実行計画が同期スクリプトへ書く名前の一覧</summary>
    /// <remarks>
    /// セクションに入る文（<see cref="StepSections"/>）を文の型で振り分け、その文の名前のメンバーを全部拾う。表を作り直す文と列を動かす文は、
    /// <see cref="SyncPlan.Rebuilds"/>・<see cref="SyncPlan.Reorders"/> のループが拾う。外部キーの文の列の置き場所の表は、子の表の保存の形
    /// （<see cref="SchemaNames.ToStoredForm"/>）で書く。
    /// </remarks>
    /// <exception cref="InvalidOperationException">名前の拾い方を決めていない文の型があるとき</exception>
    private static List<NameOccurrence> PlanNames(SyncPlan plan)
    {
        var names = new List<NameOccurrence>();

        foreach (var step in StepSections.Of(plan).SelectMany(section => section.Steps))
        {
            // 計画器が付けるスキーマは 1 つの計画で同じ（外部キーの親の表のスキーマも同じ値）
            names.Add(new(step.TableSchema, NameRole.TableSchema, TableSchemaLocation));

            switch (step)
            {
                case CreateTableStep s:
                    names.Add(new(s.TableName, NameRole.Table, TableLocation));
                    AddEntityNames(names, s.TableName, s.Definition);
                    break;

                case DropTableStep s:
                    names.Add(new(s.TableName, NameRole.Table, TableLocation));
                    break;

                case AddColumnStep s:
                    names.Add(new(s.TableName, NameRole.Table, TableLocation));
                    names.Add(
                        new(
                            s.Column.Name,
                            NameRole.Column,
                            name => ColumnLocation(s.TableName, name)
                        )
                    );
                    break;

                case AlterColumnStep s:
                    names.Add(new(s.TableName, NameRole.Table, TableLocation));
                    names.Add(
                        new(
                            s.Column.Name,
                            NameRole.Column,
                            name => ColumnLocation(s.TableName, name)
                        )
                    );
                    names.Add(
                        new(
                            s.OldColumn?.Name,
                            NameRole.Column,
                            name => ColumnLocation(s.TableName, name)
                        )
                    );
                    break;

                case DropColumnStep s:
                    names.Add(new(s.TableName, NameRole.Table, TableLocation));
                    names.Add(
                        new(
                            s.ColumnName,
                            NameRole.Column,
                            name => ColumnLocation(s.TableName, name)
                        )
                    );
                    break;

                case DropPrimaryKeyStep s:
                    names.Add(new(s.TableName, NameRole.Table, TableLocation));
                    break;

                case AddPrimaryKeyStep s:
                    names.Add(new(s.TableName, NameRole.Table, TableLocation));
                    names.Add(
                        new(
                            s.Name,
                            NameRole.Constraint,
                            name => PrimaryKeyLocation(s.TableName, name)
                        )
                    );

                    foreach (var column in s.Columns)
                    {
                        names.Add(
                            new(column, NameRole.Column, name => ColumnLocation(s.TableName, name))
                        );
                    }

                    break;

                case DropUniqueConstraintStep s:
                    names.Add(new(s.TableName, NameRole.Table, TableLocation));
                    names.Add(
                        new(s.Name, NameRole.Constraint, name => UniqueLocation(s.TableName, name))
                    );

                    foreach (var column in s.Columns)
                    {
                        names.Add(
                            new(
                                column,
                                NameRole.UnwrittenColumn,
                                name => ColumnLocation(s.TableName, name)
                            )
                        );
                    }

                    break;

                case AddUniqueConstraintStep s:
                    names.Add(new(s.TableName, NameRole.Table, TableLocation));
                    names.Add(
                        new(s.Name, NameRole.Constraint, name => UniqueLocation(s.TableName, name))
                    );

                    foreach (var column in s.Columns)
                    {
                        names.Add(
                            new(column, NameRole.Column, name => ColumnLocation(s.TableName, name))
                        );
                    }

                    break;

                case DropForeignKeyStep s:
                {
                    var child = SchemaNames.ToStoredForm(s.ChildTable);

                    names.Add(new(s.ChildTable, NameRole.Table, TableLocation));
                    names.Add(new(s.ParentTable, NameRole.UnwrittenTable, TableLocation));
                    names.Add(new(s.Name, NameRole.Constraint, ForeignKeyLocation));

                    foreach (var pair in s.ColumnPairs)
                    {
                        names.Add(
                            new(
                                pair.ParentColumn,
                                NameRole.UnwrittenColumn,
                                name => ColumnLocation(child, name)
                            )
                        );
                        names.Add(
                            new(
                                pair.ChildColumn,
                                NameRole.UnwrittenColumn,
                                name => ColumnLocation(child, name)
                            )
                        );
                    }

                    break;
                }

                case AddForeignKeyStep s:
                {
                    var child = SchemaNames.ToStoredForm(s.ChildTable);

                    names.Add(new(s.ChildTable, NameRole.Table, TableLocation));
                    names.Add(new(s.ParentTable, NameRole.Table, TableLocation));
                    names.Add(new(s.Name, NameRole.Constraint, ForeignKeyLocation));

                    foreach (var pair in s.ColumnPairs)
                    {
                        names.Add(
                            new(
                                pair.ParentColumn,
                                NameRole.Column,
                                name => ColumnLocation(child, name)
                            )
                        );
                        names.Add(
                            new(
                                pair.ChildColumn,
                                NameRole.Column,
                                name => ColumnLocation(child, name)
                            )
                        );
                    }

                    break;
                }

                case SetTableDescriptionStep s:
                    names.Add(new(s.TableName, NameRole.Table, TableLocation));
                    break;

                case SetColumnDescriptionStep s:
                    names.Add(new(s.TableName, NameRole.Table, TableLocation));
                    names.Add(
                        new(
                            s.ColumnName,
                            NameRole.Column,
                            name => ColumnLocation(s.TableName, name)
                        )
                    );
                    break;

                default:
                    throw new InvalidOperationException(
                        $"The step {step.GetType().Name} has no declared name sources."
                    );
            }
        }

        foreach (var rebuild in plan.Rebuilds)
        {
            AddEntityNames(names, rebuild.TableName, rebuild.NewDefinition);
            names.Add(new(rebuild.TableName, NameRole.Table, TableLocation));

            foreach (var column in rebuild.CopyColumns)
            {
                names.Add(
                    new(column, NameRole.Column, name => ColumnLocation(rebuild.TableName, name))
                );
            }

            foreach (var foreignKey in rebuild.ForeignKeys)
            {
                names.Add(new(foreignKey.ConstraintName, NameRole.Constraint, ForeignKeyLocation));
                names.Add(new(foreignKey.ParentTable, NameRole.Table, TableLocation));

                foreach (var column in foreignKey.ChildColumns.Concat(foreignKey.ParentColumns))
                {
                    names.Add(
                        new(
                            column,
                            NameRole.Column,
                            name => ColumnLocation(rebuild.TableName, name)
                        )
                    );
                }
            }
        }

        foreach (var reorder in plan.Reorders)
        {
            names.Add(new(reorder.TableName, NameRole.Table, TableLocation));

            foreach (var move in reorder.Moves)
            {
                names.Add(
                    new(
                        move.Column.Name,
                        NameRole.Column,
                        name => ColumnLocation(reorder.TableName, name)
                    )
                );
                names.Add(
                    new(
                        move.AfterColumn,
                        NameRole.Column,
                        name => ColumnLocation(reorder.TableName, name)
                    )
                );
            }
        }

        return names;
    }

    /// <summary>エンティティのテーブル名・列名・一意制約名をまとめて足す</summary>
    private static void AddEntityNames(List<NameOccurrence> names, string tableName, Entity entity)
    {
        names.Add(new(entity.TableName, NameRole.Table, TableLocation));

        foreach (var column in entity.Columns)
        {
            names.Add(new(column.Name, NameRole.Column, name => ColumnLocation(tableName, name)));
        }

        foreach (var constraint in entity.UniqueConstraints)
        {
            names.Add(
                new(constraint.Name, NameRole.Constraint, name => UniqueLocation(tableName, name))
            );
        }
    }

    /// <summary>場所の表記（SQL の綴りを使って言語中立にする＝C# 生成前診断と同じ流儀）</summary>
    private static string TableLocation(string name) => $"TABLE '{name}'";

    /// <inheritdoc cref="TableLocation" />
    private static string ColumnLocation(string? tableName, string name) =>
        $"COLUMN '{SqlComment.Sanitize(tableName)}'.'{name}'";

    /// <inheritdoc cref="TableLocation" />
    private static string UniqueLocation(string? tableName, string name) =>
        $"UNIQUE '{SqlComment.Sanitize(tableName)}'.'{name}'";

    /// <inheritdoc cref="TableLocation" />
    private static string PrimaryKeyLocation(string tableName, string name) =>
        $"PRIMARY KEY '{SqlComment.Sanitize(tableName)}'.'{name}'";

    /// <inheritdoc cref="TableLocation" />
    private static string ForeignKeyLocation(string name) => $"FOREIGN KEY '{name}'";

    /// <summary>図のスキーマの名前の場所の書き方</summary>
    private static string TableSchemaLocation(string name) => $"SCHEMA '{name}'";
}
