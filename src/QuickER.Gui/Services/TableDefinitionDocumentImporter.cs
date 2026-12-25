using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Resources;

namespace QuickER.Services;

/// <summary>本アプリが出力したテーブル定義書 Excel を読み込み ER 図モデルへ復元するサービス</summary>
/// <remarks>
/// <see cref="TableDefinitionDocumentExporter"/> が刻む非表示の定義名タグで役割シートを特定するため、
/// シート名がローカライズされていても（ユーザーがリネームしても）取り込める。
/// 行位置は <see cref="TableDefinitionDocumentLayout"/> をエクスポータと共有する。
/// </remarks>
public static partial class TableDefinitionDocumentImporter
{
    /// <summary>キー表記中の一意制約ラベル（<c>UQ1</c> など）に一致する正規表現</summary>
    private static readonly Regex UniqueConstraintLabelRegex = UniqueConstraintKeyLabelRegex();

    /// <summary>キー表記中の外部キーのラベル（<c>FK1</c>・<c>LFK1</c> など）に一致する正規表現</summary>
    private static readonly Regex ForeignKeyLabelRegex = ForeignKeyKeyLabelRegex();

    /// <summary>テーブル定義書ファイルを読み込み <see cref="ErDiagram" /> として返す</summary>
    /// <param name="path">読み込む Excel ファイルパス</param>
    /// <param name="fallbackTargetDbms">
    /// 定義書が対象 DBMS を宣言していないときに使う対象 DBMS（取込先の図の対象 DBMS）。返す図の
    /// <see cref="ErDiagram.TargetDbms"/> は宣言があればそれ、無ければこの値で、名前の無い外部キーに付ける名前は
    /// その DBMS の識別子の長さの上限で縮める（経路は <see cref="ConstraintNames"/> の XmlDoc）
    /// </param>
    /// <returns>復元した ER 図</returns>
    public static ErDiagram Load(string path, string fallbackTargetDbms)
    {
        using var workbook = new XLWorkbook(path);
        return Load(workbook, fallbackTargetDbms);
    }

    /// <summary>読み込み済みのブックから ER 図を復元する</summary>
    /// <param name="workbook">対象ブック</param>
    /// <param name="fallbackTargetDbms">
    /// 定義書が対象 DBMS を宣言していないときに使う対象 DBMS（取込先の図の対象 DBMS）。返す図の
    /// <see cref="ErDiagram.TargetDbms"/> は宣言があればそれ、無ければこの値で、名前の無い外部キーに付ける名前は
    /// その DBMS の識別子の長さの上限で縮める（経路は <see cref="ConstraintNames"/> の XmlDoc）
    /// </param>
    /// <returns>復元した ER 図</returns>
    /// <exception cref="InvalidDataException">必須シートの欠落や整合性不一致を検出した場合にスローする</exception>
    public static ErDiagram Load(XLWorkbook workbook, string fallbackTargetDbms)
    {
        EnsureSupportedFormatVersion(workbook);

        // テーブル一覧・リレーション一覧は必須（タグ欠落＝旧形式または他アプリ出力）
        var summarySheet =
            ResolveRoleSheet(workbook, TableDefinitionDocumentLayout.SummaryDefinedName)
            ?? throw new InvalidDataException(Strings.TableDoc_MissingRoleTag);
        var relationshipSheet =
            ResolveRoleSheet(workbook, TableDefinitionDocumentLayout.RelationshipsDefinedName)
            ?? throw new InvalidDataException(Strings.TableDoc_MissingRoleTag);

        // 一覧 2 枚以外を詳細シートとみなす（参照比較）
        var roleSheets = new HashSet<IXLWorksheet> { summarySheet, relationshipSheet };

        var summaries = ReadSummarySheet(summarySheet);
        var foreignKeyLabels = new List<ForeignKeyLabelRow>();
        var entities = ReadDetailSheets(workbook, summaries, roleSheets, foreignKeyLabels);
        var relationships = ReadRelationshipSheet(relationshipSheet, entities);
        EnsureForeignKeyLabelsMatchRelationships(foreignKeyLabels, relationships);

        // 対象 DBMS は言語非依存のカスタムプロパティから復元する（欠落・空値は取込先の図の対象 DBMS＝寛容仕様）
        var targetDbms = ReadTargetDbms(workbook) ?? fallbackTargetDbms;

        // 制約名欄が空のリレーションが同じテーブルの組に 2 行あると既定名が重なるため、ふさがった分だけ名前を付ける
        ConstraintNames.NameUnnamedForeignKeys(
            entities.Values,
            relationships,
            IdentifierLengthLimits.ForDiagramTarget(targetDbms)
        );

        return new ErDiagram
        {
            Entities = entities.Values.ToList(),
            Relationships = relationships,
            TargetDbms = targetDbms,
        };
    }

    /// <summary>ブックが宣言している対象 DBMS を読む（カスタムプロパティが無い・空なら null＝不明）</summary>
    /// <param name="workbook">対象ブック</param>
    /// <returns>前後の空白を除いた方言名。宣言が無ければ null</returns>
    /// <remarks>
    /// 他のアプリを経由して保存し直したブック（Google スプレッドシート等）はカスタムプロパティを落とすことがある。
    /// <see cref="Load(XLWorkbook)"/> はそのとき <see cref="ErDiagram"/> の既定の方言のままにするため、
    /// 「宣言が無い」ことと「既定の方言を宣言している」ことを区別したい呼び出し側（マージ取込）はこちらを見る。
    /// </remarks>
    public static string? ReadTargetDbms(XLWorkbook workbook)
    {
        var targetDbms = workbook
            .CustomProperties.FirstOrDefault(property =>
                string.Equals(
                    property.Name,
                    TableDefinitionDocumentLayout.TargetDbmsPropertyName,
                    StringComparison.Ordinal
                )
            )
            ?.Value?.ToString();

        return string.IsNullOrWhiteSpace(targetDbms) ? null : targetDbms.Trim();
    }

    /// <summary>ブックの書式バージョンが、この版の書式（<see cref="TableDefinitionDocumentLayout.FormatVersionValue"/>）かを確かめる</summary>
    /// <remarks>
    /// <para>
    /// エクスポータは書式バージョンをカスタムプロパティへ刻む。読めるのは整数として読めてこの版の値と等しいブックだけ。
    /// 新しいブックは、読めない情報を落としたまま図を作らないように断る（図ファイルの <c>IsNewerFormat</c> と同じ流儀）。
    /// </para>
    /// <para>
    /// 古いブック・書式バージョンを持たないブック・読めない値は、列の位置が違うかもしれないので断る。
    /// 古い位置のまま読むと、備考や DB の制約の列の値を別の列の値として取り違える。
    /// ほかのアプリ（Google スプレッドシートなど）で保存し直したブックはカスタムプロパティを落とすことがあり、そのブックも断る。
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidDataException">書式バージョンがこの版の値と違う・無い・読めない場合</exception>
    private static void EnsureSupportedFormatVersion(XLWorkbook workbook)
    {
        var raw = workbook
            .CustomProperties.FirstOrDefault(property =>
                string.Equals(
                    property.Name,
                    TableDefinitionDocumentLayout.FormatVersionPropertyName,
                    StringComparison.Ordinal
                )
            )
            ?.Value?.ToString();
        var supported = int.Parse(
            TableDefinitionDocumentLayout.FormatVersionValue,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture
        );

        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var version))
        {
            throw new InvalidDataException(
                string.Format(
                    CultureInfo.CurrentUICulture,
                    Strings.TableDoc_OlderFormat,
                    string.IsNullOrWhiteSpace(raw) ? Strings.TableDoc_FormatVersionNone : raw.Trim()
                )
            );
        }

        if (version > supported)
        {
            throw new InvalidDataException(
                string.Format(
                    CultureInfo.CurrentUICulture,
                    Strings.TableDoc_NewerFormat,
                    version,
                    supported
                )
            );
        }

        if (version < supported)
        {
            throw new InvalidDataException(
                string.Format(
                    CultureInfo.CurrentUICulture,
                    Strings.TableDoc_OlderFormat,
                    version.ToString(CultureInfo.InvariantCulture)
                )
            );
        }
    }

    /// <summary>テーブル一覧シートからテーブル名・説明・同期の印・備考を取得する</summary>
    private static Dictionary<string, TableSummaryRow> ReadSummarySheet(IXLWorksheet worksheet)
    {
        var summaries = new Dictionary<string, TableSummaryRow>(SchemaNames.Comparer);

        for (var row = TableDefinitionDocumentLayout.SummaryDataStartRow; ; row++)
        {
            var tableName = GetCellText(
                worksheet,
                row,
                TableDefinitionDocumentLayout.SummaryTableNameColumn
            );

            if (string.IsNullOrWhiteSpace(tableName))
            {
                EnsureTableEndsAt(
                    worksheet,
                    row,
                    TableDefinitionDocumentLayout.SummaryColumnCount,
                    string.Format(Strings.TableDoc_SummaryMissingTableName, row)
                );

                break;
            }

            if (
                !summaries.TryAdd(
                    tableName,
                    new TableSummaryRow(
                        tableName,
                        GetCellText(
                            worksheet,
                            row,
                            TableDefinitionDocumentLayout.SummaryDescriptionColumn
                        ),
                        ParseExcludeFromSync(
                            GetCellText(
                                worksheet,
                                row,
                                TableDefinitionDocumentLayout.SummarySyncColumn
                            ),
                            row
                        ),
                        GetCellText(worksheet, row, TableDefinitionDocumentLayout.SummaryMemoColumn)
                    )
                )
            )
            {
                throw new InvalidDataException(
                    string.Format(Strings.TableDoc_SummaryDuplicateTable, tableName)
                );
            }
        }

        if (summaries.Count == 0)
        {
            throw new InvalidDataException(Strings.TableDoc_SummaryNoTables);
        }

        return summaries;
    }

    /// <summary>詳細シート群からエンティティを復元する（一覧との件数の整合性を検証する）</summary>
    /// <remarks>
    /// テーブル名は詳細シートの A1（タイトルセル）から読む（シート名は 31 文字切詰め・
    /// 重複回避が入るため使わない）。説明・備考はテーブル一覧シートからのみ復元する。
    /// </remarks>
    private static Dictionary<string, Entity> ReadDetailSheets(
        XLWorkbook workbook,
        IReadOnlyDictionary<string, TableSummaryRow> summaries,
        IReadOnlySet<IXLWorksheet> roleSheets,
        List<ForeignKeyLabelRow> foreignKeyLabels
    )
    {
        var entities = new Dictionary<string, Entity>(SchemaNames.Comparer);
        // 役割シート（一覧 2 枚）以外を詳細シートとみなす（参照比較）
        var detailSheets = workbook.Worksheets.Where(sheet => !roleSheets.Contains(sheet)).ToList();

        if (detailSheets.Count != summaries.Count)
        {
            throw new InvalidDataException(Strings.TableDoc_CountMismatch);
        }

        foreach (var sheet in detailSheets)
        {
            var tableName = GetCellText(sheet, TableDefinitionDocumentLayout.DetailTitleRow, 1);

            if (string.IsNullOrWhiteSpace(tableName))
            {
                throw new InvalidDataException(
                    string.Format(
                        Strings.TableDoc_DetailMissingTableName,
                        sheet.Name,
                        TableDefinitionDocumentLayout.DetailTitleRow
                    )
                );
            }

            if (!summaries.TryGetValue(tableName, out var summary))
            {
                throw new InvalidDataException(
                    string.Format(Strings.TableDoc_DetailTableNotInSummary, sheet.Name, tableName)
                );
            }

            if (entities.ContainsKey(tableName))
            {
                throw new InvalidDataException(
                    string.Format(Strings.TableDoc_DetailDuplicateTable, tableName)
                );
            }

            var entity = new Entity
            {
                TableName = tableName,
                Description = summary.Description,
                Memo = summary.Memo,
                ExcludeFromSync = summary.ExcludeFromSync,
            };

            ReadColumns(sheet, entity, foreignKeyLabels);
            entities.Add(tableName, entity);
        }

        foreach (var summary in summaries.Keys)
        {
            if (!entities.ContainsKey(summary))
            {
                throw new InvalidDataException(
                    string.Format(Strings.TableDoc_DetailSheetNotFound, summary)
                );
            }
        }

        return entities;
    }

    /// <summary>詳細シートのカラム行を読み取り、キー表記から PK / FK / 一意制約を復元する</summary>
    /// <remarks>
    /// キー表記の <c>UQ{n}</c> は同じ番号が同じ制約を表すため、番号ごとに構成列をまとめて 1 つの
    /// <see cref="UniqueConstraint"/> へ復元する（制約名は定義書に載らないため未設定＝合成名になる）。
    /// <c>LUQ{n}</c> は DB に作らない一意制約（<see cref="UniqueConstraint.IsLogical"/>）として復元し、
    /// 同じ番号を <c>UQ{n}</c> と <c>LUQ{n}</c> の両方で書いたシートは断る。
    /// 外部キーのラベル（<c>FK{n}</c> / <c>LFK{n}</c>）は、リレーション一覧と突き合わせるために
    /// <paramref name="foreignKeyLabels"/> へ集める。
    /// </remarks>
    private static void ReadColumns(
        IXLWorksheet worksheet,
        Entity entity,
        List<ForeignKeyLabelRow> foreignKeyLabels
    )
    {
        // 一意制約の番号 → 構成列 ID（列の出現順＝宣言順）と DB に作らない制約か（LUQ{n}）
        var uniqueConstraintColumns =
            new SortedDictionary<int, (List<Guid> ColumnIds, bool IsLogical)>();

        for (var row = TableDefinitionDocumentLayout.DetailColumnDataStartRow; ; row++)
        {
            var columnName = GetCellText(worksheet, row, 2);

            if (string.IsNullOrWhiteSpace(columnName))
            {
                EnsureTableEndsAt(
                    worksheet,
                    row,
                    TableDefinitionDocumentLayout.DetailColumnCount,
                    string.Format(Strings.TableDoc_ColumnMissingName, entity.TableName, row)
                );

                break;
            }

            // 型のセルが空の行は型の無い列として読む（図は型の無い列を持て、出力は空のセルで書く。
            // 断ると自分が書いた定義書を読み戻せない）
            var dataType = GetCellText(worksheet, row, 4);

            var keyText = GetCellText(worksheet, row, 6);
            var column = new Column
            {
                Name = columnName,
                Description = GetCellText(worksheet, row, 3),
                DataType = dataType,
                IsNullable = string.IsNullOrWhiteSpace(
                    GetCellText(worksheet, row, TableDefinitionDocumentLayout.DetailRequiredColumn)
                ),
                IsPrimaryKey = keyText.Contains("PK", StringComparison.OrdinalIgnoreCase),
                IsForeignKey = keyText.Contains("FK", StringComparison.OrdinalIgnoreCase),
            };

            // 主キーの行は必須の欄が空でも NOT NULL で読む（DDL・C# 生成・ほかの取込と同じ判定）
            column.IsNullable = ColumnNullability.AllowsNull(column);

            if (entity.Columns.Any(existing => SchemaNames.AreSame(existing.Name, column.Name)))
            {
                throw new InvalidDataException(
                    string.Format(Strings.TableDoc_DuplicateColumn, entity.TableName, column.Name)
                );
            }

            entity.Columns.Add(column);

            var labels = ParseForeignKeyLabels(keyText).ToList();

            if (labels.Count > 0)
            {
                foreignKeyLabels.Add(new ForeignKeyLabelRow(entity, column, row, labels));
            }

            foreach (var (number, isLogical) in ParseUniqueConstraintLabels(keyText))
            {
                if (!uniqueConstraintColumns.TryGetValue(number, out var constraint))
                {
                    constraint = ([], isLogical);
                    uniqueConstraintColumns[number] = constraint;
                }
                else if (constraint.IsLogical != isLogical)
                {
                    // 同じ番号を UQ{n} と LUQ{n} の両方で書いた制約は、DB に作るかを決められないので断る
                    throw new InvalidDataException(
                        string.Format(
                            Strings.TableDoc_UniqueConstraintMixedLogical,
                            entity.TableName,
                            number
                        )
                    );
                }

                constraint.ColumnIds.Add(column.Id);
            }
        }

        // 列の行が 1 つも無いシートは列の無いテーブルとして受ける（モデルは許し、出力もそのまま書き出すため、
        // 断ると自分が書いた定義書を読み戻せない）

        // 番号順に制約を復元する（出力時の連番＝登場順のため、往復で制約の並びが保たれる）
        foreach (var (columnIds, isLogical) in uniqueConstraintColumns.Values)
        {
            entity.UniqueConstraints.Add(
                new UniqueConstraint { ColumnIds = columnIds, IsLogical = isLogical }
            );
        }
    }

    /// <summary>名前の無い行が表の終わりであることを確かめる（3 種類のシートが共有する）</summary>
    /// <param name="worksheet">読んでいるシート</param>
    /// <param name="row">名前の無い行</param>
    /// <param name="columnCount">表の列の数</param>
    /// <param name="missingNameMessage">その行のほかのセルに値があるときの断りの文</param>
    /// <remarks>
    /// <para>
    /// その行か、それより下の行の、表の列の範囲に値があれば断る。表の終わりとみなすと、中身を消した 1 行より下のテーブル・カラム・
    /// リレーションが黙って図から消える。空の行を読み飛ばして続けることもしない（消した行が意図した削除かを決められない）。
    /// </para>
    /// <para>No. の列は行の番号を振っただけなので数えない。表の列より右に書いた値も、表の行ではないので数えない。</para>
    /// </remarks>
    /// <exception cref="InvalidDataException">名前の無い行か、それより下の行に値がある場合</exception>
    private static void EnsureTableEndsAt(
        IXLWorksheet worksheet,
        int row,
        int columnCount,
        string missingNameMessage
    )
    {
        var lastRow = worksheet.LastRowUsed(XLCellsUsedOptions.Contents)?.RowNumber() ?? row;

        if (lastRow < row)
        {
            return;
        }

        var filledRow = worksheet
            .Range(row, 2, lastRow, columnCount)
            .CellsUsed(XLCellsUsedOptions.Contents)
            .Where(cell => !string.IsNullOrWhiteSpace(cell.GetString()))
            .Select(cell => (int?)cell.Address.RowNumber)
            .Min();

        if (filledRow == row)
        {
            throw new InvalidDataException(missingNameMessage);
        }

        if (filledRow is { } below)
        {
            throw new InvalidDataException(
                string.Format(Strings.TableDoc_ValuesBelowEmptyRow, worksheet.Name, row, below)
            );
        }
    }

    /// <summary>キー表記から一意制約のラベル（<c>UQ{n}</c> / <c>LUQ{n}</c> の n と、DB に作らない制約か）を抽出する</summary>
    /// <remarks>
    /// <para>
    /// 1 列が複数の制約に参加する場合はカンマ連結（例: <c>UQ1,LUQ2</c>）で、他のキー表記とは
    /// <c>/</c> 区切り（例: <c>PK/UQ1</c>）で並ぶ。番号なしの <c>UQ</c> は制約を特定できないため無視する。
    /// </para>
    /// <para>
    /// <c>LUQ{n}</c> は DB に作らない一意制約で、番号は <c>UQ{n}</c> と同じ並び。<c>UQ</c> の前に文字が続くラベル
    /// （<c>LUQ1</c> の中の <c>UQ1</c>・<c>XUQ1</c>）を <c>UQ{n}</c> として読まない。
    /// </para>
    /// </remarks>
    internal static IEnumerable<(int Number, bool IsLogical)> ParseUniqueConstraintLabels(
        string keyText
    )
    {
        foreach (Match match in UniqueConstraintLabelRegex.Matches(keyText))
        {
            if (
                int.TryParse(
                    match.Groups["number"].Value,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var number
                )
            )
            {
                yield return (number, match.Groups["logical"].Success);
            }
        }
    }

    /// <summary>キー表記から外部キーのラベル（<c>FK{n}</c> / <c>LFK{n}</c> の文字列と、DB に作らない外部キーのラベルか）を抽出する</summary>
    /// <remarks>
    /// 番号は読まない（突き合わせはリレーション一覧の DB の制約の欄で行い、番号に頼らない）。
    /// <c>FK</c> の前に文字が続くラベル（<c>LFK1</c> の中の <c>FK1</c>・<c>XFK1</c>）を <c>FK{n}</c> として読まない。
    /// </remarks>
    private static IEnumerable<(string Text, bool IsLogical)> ParseForeignKeyLabels(
        string keyText
    ) =>
        ForeignKeyLabelRegex
            .Matches(keyText)
            .Select(match => (match.Value, match.Groups["logical"].Success));

    /// <summary>キー欄の外部キーのラベルが、その列を子の列に持つリレーションの DB の制約の欄と食い違わないかを確かめる</summary>
    /// <remarks>
    /// <para>
    /// 列を子の列に持つリレーションが 1 本以上あるとき、<c>LFK{n}</c> があるのに DB に作らないリレーションが無い、
    /// または <c>FK{n}</c> があるのに DB に作るリレーションが無いなら、テーブル・行・ラベルを名指しして断る。
    /// キー欄とリレーション一覧の片方だけを書き換えたブックで、どちらを正とするか決められないため。
    /// </para>
    /// <para>
    /// 番号は突き合わせない（行の並べ替えで番号がずれても誤って断らない）。
    /// リレーションの無い列のラベルは、番号なしの <c>FK</c> と同じく外部キーの印だけとして読み、検査しない。
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidDataException">ラベルとリレーションが食い違う場合</exception>
    private static void EnsureForeignKeyLabelsMatchRelationships(
        IEnumerable<ForeignKeyLabelRow> labelRows,
        IReadOnlyList<Relationship> relationships
    )
    {
        foreach (var labelRow in labelRows)
        {
            var childRelationships = relationships
                .Where(relationship =>
                    relationship.TargetEntityId == labelRow.Entity.Id
                    && relationship.ColumnPairs.Any(pair =>
                        pair.TargetColumnId == labelRow.Column.Id
                    )
                )
                .ToList();

            if (childRelationships.Count == 0)
            {
                continue;
            }

            var hasLogical = childRelationships.Any(relationship => relationship.IsLogical);
            var hasPhysical = childRelationships.Any(relationship => !relationship.IsLogical);

            foreach (var (text, isLogical) in labelRow.Labels)
            {
                if (isLogical ? hasLogical : hasPhysical)
                {
                    continue;
                }

                throw new InvalidDataException(
                    string.Format(
                        Strings.TableDoc_ForeignKeyLogicalMismatch,
                        labelRow.Entity.TableName,
                        labelRow.Row,
                        text
                    )
                );
            }
        }
    }

    /// <summary>リレーション一覧シートからリレーションを復元し、参照列の外部キー化を行う</summary>
    /// <remarks>
    /// 参照元（FK 側）は子テーブル、参照先（PK 側）は親テーブルに対応する。
    /// 同じテーブルの組・同じ構成列の行が複数あっても、それぞれを 1 本のリレーションとして読む。
    /// 出力は図のリレーションを 1 行 1 本で書き出すので、断ると自分が書いた定義書を読み戻せない
    /// （DBML・Mermaid の取込と同じ扱い。名前の空いた 2 本目の名前は <see cref="ConstraintNames.NameUnnamedForeignKeys"/> が付ける）。
    /// </remarks>
    private static List<Relationship> ReadRelationshipSheet(
        IXLWorksheet worksheet,
        IReadOnlyDictionary<string, Entity> entities
    )
    {
        var relationships = new List<Relationship>();

        for (var row = TableDefinitionDocumentLayout.RelationshipDataStartRow; ; row++)
        {
            var childTableName = GetCellText(
                worksheet,
                row,
                TableDefinitionDocumentLayout.RelationshipChildTableColumn
            );
            var parentTableName = GetCellText(
                worksheet,
                row,
                TableDefinitionDocumentLayout.RelationshipParentTableColumn
            );

            if (
                string.IsNullOrWhiteSpace(childTableName)
                && string.IsNullOrWhiteSpace(parentTableName)
            )
            {
                EnsureTableEndsAt(
                    worksheet,
                    row,
                    TableDefinitionDocumentLayout.RelationshipColumnCount,
                    string.Format(Strings.TableDoc_RelMissingTableName, row)
                );

                break;
            }

            if (
                string.IsNullOrWhiteSpace(childTableName)
                || string.IsNullOrWhiteSpace(parentTableName)
            )
            {
                throw new InvalidDataException(
                    string.Format(Strings.TableDoc_RelMissingTableName, row)
                );
            }

            if (!entities.TryGetValue(parentTableName, out var parent))
            {
                throw new InvalidDataException(
                    string.Format(Strings.TableDoc_RelParentNotFound, parentTableName)
                );
            }

            if (!entities.TryGetValue(childTableName, out var child))
            {
                throw new InvalidDataException(
                    string.Format(Strings.TableDoc_RelChildNotFound, childTableName)
                );
            }

            var type = ParseRelationshipType(
                GetCellText(worksheet, row, TableDefinitionDocumentLayout.RelationshipTypeColumn),
                row
            );
            var relationship = new Relationship
            {
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
                Type = type,
                ConstraintName = NullIfWhiteSpace(
                    GetCellText(
                        worksheet,
                        row,
                        TableDefinitionDocumentLayout.RelationshipConstraintNameColumn
                    )
                ),
                OnDelete = ParseReferentialAction(
                    GetCellText(
                        worksheet,
                        row,
                        TableDefinitionDocumentLayout.RelationshipOnDeleteColumn
                    ),
                    row,
                    "ON DELETE"
                ),
                OnUpdate = ParseReferentialAction(
                    GetCellText(
                        worksheet,
                        row,
                        TableDefinitionDocumentLayout.RelationshipOnUpdateColumn
                    ),
                    row,
                    "ON UPDATE"
                ),
                IsLogical = ParseIsLogical(
                    GetCellText(
                        worksheet,
                        row,
                        TableDefinitionDocumentLayout.RelationshipDbConstraintColumn
                    ),
                    row
                ),
                ExcludeFromGraphSave = ParseExcludeFromGraphSave(
                    GetCellText(
                        worksheet,
                        row,
                        TableDefinitionDocumentLayout.RelationshipGraphSaveColumn
                    ),
                    row
                ),
            };

            // 多対多は列対応を持たない（ジャンクションテーブル前提）ため構成列は空のまま
            var childColumnNames = new List<string>();
            var parentColumnNames = new List<string>();
            var isPairless = false;

            if (type != RelationshipType.ManyToMany)
            {
                // 複合外部キーはカンマ区切りの複数列表記（単一列は列名 1 つ）
                childColumnNames = SplitColumnNames(
                    GetCellText(
                        worksheet,
                        row,
                        TableDefinitionDocumentLayout.RelationshipChildColumnsColumn
                    )
                );
                parentColumnNames = SplitColumnNames(
                    GetCellText(
                        worksheet,
                        row,
                        TableDefinitionDocumentLayout.RelationshipParentColumnsColumn
                    )
                );

                // 両欄とも空＝列の対応を持たないリレーション（出力は解決できない列ペアをこの形で書く）。
                // 片方だけ空の行は書き損じなので断る
                isPairless = childColumnNames.Count == 0 && parentColumnNames.Count == 0;

                if (!isPairless && (childColumnNames.Count == 0 || parentColumnNames.Count == 0))
                {
                    throw new InvalidDataException(
                        string.Format(Strings.TableDoc_RelMissingColumn, row)
                    );
                }

                if (childColumnNames.Count != parentColumnNames.Count)
                {
                    throw new InvalidDataException(
                        string.Format(Strings.TableDoc_RelColumnCountMismatch, row)
                    );
                }
            }

            if (type != RelationshipType.ManyToMany && !isPairless)
            {
                var pairs = new List<RelationshipColumnPair>();

                for (var i = 0; i < childColumnNames.Count; i++)
                {
                    var childColumn = child.Columns.FirstOrDefault(column =>
                        SchemaNames.AreSame(column.Name, childColumnNames[i])
                    );
                    var parentColumn = parent.Columns.FirstOrDefault(column =>
                        SchemaNames.AreSame(column.Name, parentColumnNames[i])
                    );

                    if (childColumn is null)
                    {
                        throw new InvalidDataException(
                            string.Format(
                                Strings.TableDoc_RelChildColumnNotFound,
                                child.TableName,
                                childColumnNames[i]
                            )
                        );
                    }

                    if (parentColumn is null)
                    {
                        throw new InvalidDataException(
                            string.Format(
                                Strings.TableDoc_RelParentColumnNotFound,
                                parent.TableName,
                                parentColumnNames[i]
                            )
                        );
                    }

                    childColumn.IsForeignKey = true;
                    pairs.Add(new RelationshipColumnPair(parentColumn.Id, childColumn.Id));
                }

                relationship.ColumnPairs = pairs;
            }

            relationships.Add(relationship);
        }

        return relationships;
    }

    /// <summary>定義書の関係表記（1:1 / N:1 / N:N）を内部の列挙値へ変換する</summary>
    /// <summary>参照元列・参照先列セルのカンマ区切り表記を列名一覧へ分割する（空白のみの要素は捨てる）</summary>
    private static List<string> SplitColumnNames(string text) =>
        text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

    private static RelationshipType ParseRelationshipType(string text, int row)
    {
        return text.Trim() switch
        {
            "1:1" => RelationshipType.OneToOne,
            "N:1" => RelationshipType.OneToMany,
            "N:N" => RelationshipType.ManyToMany,
            _ => throw new InvalidDataException(
                string.Format(Strings.TableDoc_RelUnknownRelation, row, text)
            ),
        };
    }

    /// <summary>リレーション一覧の ON DELETE / ON UPDATE のセルを参照アクションとして読む（空欄は NO ACTION）</summary>
    /// <param name="text">セルの文字列</param>
    /// <param name="row">シートの行番号</param>
    /// <param name="columnName">断るときに名指しする列の名前</param>
    /// <remarks>
    /// 表記ゆれ（大文字小文字・<c>_</c>・<c>-</c>）は DB の取込と同じ規則で吸収し（<see cref="ForeignKeyReferentialActionHelper.TryParse"/>）、
    /// 列挙に無い値は行と列を名指しして断る。NO ACTION へ倒すと、打ち間違えた CASCADE が黙って NO ACTION になる。
    /// </remarks>
    /// <exception cref="InvalidDataException">列挙に無い値の場合</exception>
    private static ForeignKeyReferentialAction ParseReferentialAction(
        string text,
        int row,
        string columnName
    )
    {
        if (text.Length == 0)
        {
            return ForeignKeyReferentialAction.NoAction;
        }

        if (ForeignKeyReferentialActionHelper.TryParse(text, out var action))
        {
            return action;
        }

        throw new InvalidDataException(
            string.Format(Strings.TableDoc_RelUnknownReferentialAction, row, columnName, text)
        );
    }

    /// <summary>
    /// リレーション一覧のグラフ保存のセルが、グラフ保存の対象にしないリレーションを表すか
    /// （空欄と <c>Included</c> は偽・<c>Excluded</c> は真）
    /// </summary>
    /// <remarks>
    /// 語は大文字小文字を区別しない。出力は多対多の行を空欄で書く。
    /// ほかの値は DB の制約の列と同じく行を名指しして断る（読み捨てると、グラフ保存から外すつもりの子を親と一緒に書く）。
    /// </remarks>
    private static bool ParseExcludeFromGraphSave(string text, int row) =>
        ParseFlagCell(
            text,
            TableDefinitionDocumentLayout.GraphSaveIncludedCellValue,
            TableDefinitionDocumentLayout.GraphSaveExcludedCellValue
        )
        ?? throw new InvalidDataException(
            string.Format(Strings.TableDoc_RelUnknownGraphSave, row, text)
        );

    /// <summary>
    /// テーブル一覧の同期のセルが、同期の対象にしないテーブルを表すか（空欄と <c>Included</c> は偽・<c>Excluded</c> は真）
    /// </summary>
    /// <remarks>
    /// 語は大文字小文字を区別しない。
    /// ほかの値は行を名指しして断る（読み捨てると、同期から外すつもりの表を同期の対象として取り込む）。
    /// </remarks>
    private static bool ParseExcludeFromSync(string text, int row) =>
        ParseFlagCell(
            text,
            TableDefinitionDocumentLayout.SyncIncludedCellValue,
            TableDefinitionDocumentLayout.SyncExcludedCellValue
        )
        ?? throw new InvalidDataException(
            string.Format(Strings.TableDoc_SummaryUnknownSync, row, text)
        );

    /// <summary>
    /// リレーション一覧の DB の制約のセルが、DB に作らないリレーションを表すか（空欄と <c>Physical</c> は偽・<c>Logical</c> は真）
    /// </summary>
    /// <remarks>
    /// 語は大文字小文字を区別しない。
    /// ほかの値は関係の表記と同じく行を名指しして断る（読み捨てると、DB に作らないつもりの外部キーを DB に作る）。
    /// </remarks>
    private static bool ParseIsLogical(string text, int row) =>
        ParseFlagCell(
            text,
            TableDefinitionDocumentLayout.PhysicalConstraintCellValue,
            TableDefinitionDocumentLayout.LogicalConstraintCellValue
        )
        ?? throw new InvalidDataException(
            string.Format(Strings.TableDoc_RelUnknownConstraintKind, row, text)
        );

    /// <summary>
    /// 2 つの語を持つセルの値（空欄と <paramref name="falseValue"/> は偽・<paramref name="trueValue"/> は真・ほかは null）
    /// </summary>
    /// <param name="text">セルの文字列</param>
    /// <param name="falseValue">偽を表す語</param>
    /// <param name="trueValue">真を表す語</param>
    private static bool? ParseFlagCell(string text, string falseValue, string trueValue)
    {
        if (text.Length == 0 || string.Equals(text, falseValue, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return string.Equals(text, trueValue, StringComparison.OrdinalIgnoreCase) ? true : null;
    }

    /// <summary>セル文字列を前後トリムして取得する</summary>
    private static string GetCellText(IXLWorksheet worksheet, int row, int column) =>
        worksheet.Cell(row, column).GetString().Trim();

    /// <summary>役割タグ（非表示の定義名）が指すシートを解決する（未定義・無効参照は null）</summary>
    private static IXLWorksheet? ResolveRoleSheet(XLWorkbook workbook, string definedName)
    {
        if (!workbook.DefinedNames.TryGetValue(definedName, out var defined))
        {
            return null;
        }

        // 参照先シートが削除で無効化された場合は解決不能扱いとする
        if (!defined.IsValid)
        {
            return null;
        }

        try
        {
            return defined.Ranges.FirstOrDefault()?.Worksheet;
        }
        catch (Exception)
        {
            // 無効参照（#REF!）評価中の例外も解決不能として扱う
            return null;
        }
    }

    /// <summary>空白文字列を null へ正規化する</summary>
    private static string? NullIfWhiteSpace(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    /// <summary>キー表記中の一意制約ラベル（<c>UQ{n}</c> と、DB に作らない制約の <c>LUQ{n}</c>）に一致する正規表現を生成する</summary>
    /// <remarks>
    /// 番号は ASCII の数字だけ。全角などの数字が続くラベル（<c>UQ1２</c>）は、途中までの番号として読まずに無視する。
    /// ラベルの前に文字があれば一致しない（<c>LUQ1</c> の中の <c>UQ1</c> を本物の一意制約として読まない）。
    /// </remarks>
    [GeneratedRegex(
        @"(?<!\p{L})(?<logical>L)?UQ(?<number>[0-9]+)(?!\p{Nd})",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex UniqueConstraintKeyLabelRegex();

    /// <summary>キー表記中の外部キーのラベル（<c>FK{n}</c> と、DB に作らない外部キーの <c>LFK{n}</c>）に一致する正規表現を生成する</summary>
    /// <remarks>
    /// 一意制約のラベルと同じ形。ラベルの前に文字があれば一致しない（<c>LFK1</c> の中の <c>FK1</c>・<c>XFK1</c> を読まない）。
    /// </remarks>
    [GeneratedRegex(
        @"(?<!\p{L})(?<logical>L)?FK(?<number>[0-9]+)(?!\p{Nd})",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex ForeignKeyKeyLabelRegex();

    /// <summary>詳細シートの 1 行のキー欄にあった外部キーのラベル（食い違いの検査に使う）</summary>
    /// <param name="Entity">行のテーブル</param>
    /// <param name="Column">行のカラム</param>
    /// <param name="Row">シートの行番号</param>
    /// <param name="Labels">ラベルの文字列と、DB に作らない外部キーのラベル（<c>LFK{n}</c>）か</param>
    private sealed record ForeignKeyLabelRow(
        Entity Entity,
        Column Column,
        int Row,
        IReadOnlyList<(string Text, bool IsLogical)> Labels
    );

    /// <summary>テーブル一覧シート 1 行分の情報</summary>
    private sealed record TableSummaryRow(
        string TableName,
        string Description,
        bool ExcludeFromSync,
        string Memo
    );
}
