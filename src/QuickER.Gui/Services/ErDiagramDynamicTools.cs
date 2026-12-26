using System.Text;
using System.Text.Json;
using QuickER.CodeGen.CSharp.Queries;
using QuickER.Dialects;
using QuickER.Mcp;
using QuickER.Model;
using QuickER.Resources;
using QuickER.ViewModels;
using static QuickER.Mcp.ToolArguments;

namespace QuickER.Services;

/// <summary>ER 図操作ツールの実行（VM 操作）を担うクラス。ツール定義の正本は QuickER.Mcp.ErDiagramToolCatalog が持つ</summary>
/// <remarks>各ツールの操作は Undo / Redo マネージャー経由で実行し、取り消し可能とする。結果文言は resx（表示言語に追従）で解決する。</remarks>
public static class ErDiagramDynamicTools
{
    /// <summary>dynamicTool 呼び出しを受け取り、ツール名でディスパッチして ER 図を操作する</summary>
    /// <param name="toolName">ツール名</param>
    /// <param name="arguments">引数 JSON</param>
    /// <param name="viewModel">操作対象の MainViewModel</param>
    /// <returns>実行結果テキストと成否のタプル</returns>
    public static (string Result, bool Success) Execute(
        string toolName,
        JsonElement arguments,
        MainViewModel viewModel
    )
    {
        try
        {
            // 名前に置けない文字は、どの変更よりも前に断る（MCP のホストと同じ判定と英語の文）
            if (
                NameControlCharacters.DescribeArguments(
                    ToolNameArguments.For(toolName),
                    name => GetString(arguments, name)
                ) is
                { } refusal
            )
            {
                return (refusal, false);
            }

            var diagramBefore = viewModel.ToDiagramModel();
            var namesRefusedBefore = NameLimitNotes.Find(
                diagramBefore,
                viewModel.CurrentIdentifierLimit()
            );
            var includesBefore = QueryIncludeBreaks.Capture(diagramBefore);
            var relationshipNamesBefore = RelationshipSelectionNames.Resolve(
                diagramBefore,
                viewModel.CurrentIdentifierLimit()
            );
            var (result, success) = toolName switch
            {
                "get_diagram_summary" => (BuildDiagramSummary(viewModel), true),
                "add_entity" => AddEntity(arguments, viewModel),
                "remove_entity" => RemoveEntity(arguments, viewModel),
                "add_column" => AddColumn(arguments, viewModel),
                "remove_column" => RemoveColumn(arguments, viewModel),
                "set_entity_property" => SetEntityProperty(arguments, viewModel),
                "add_relationship" => AddRelationship(arguments, viewModel),
                "remove_relationship" => RemoveRelationship(arguments, viewModel),
                "set_relationship_property" => SetRelationshipProperty(arguments, viewModel),
                "set_column_property" => SetColumnProperty(arguments, viewModel),
                "set_primary_key" => SetPrimaryKey(arguments, viewModel),
                "set_unique_constraint" => SetUniqueConstraint(arguments, viewModel),
                "remove_unique_constraint" => RemoveUniqueConstraint(arguments, viewModel),
                _ => (string.Format(Strings.Tool_Unsupported, toolName), false),
            };

            // 名前は受け付けて図へ入れる（DDL・同期の入口が断る）。この呼び出しで新しく受け付けられなくなった名前を知らせる
            if (success)
            {
                var diagram = viewModel.ToDiagramModel();

                if (
                    NameLimitNotes.Describe(
                        namesRefusedBefore,
                        NameLimitNotes.Find(
                            diagram,
                            IdentifierLengthLimits.ForDiagramTarget(diagram.TargetDbms)
                        ),
                        diagram.TargetDbms
                    ) is
                    { } nameNote
                )
                {
                    result = $"{result} {nameNote}";
                }

                // Include は書き換えずに残す。この呼び出しで使えなくなった Include を知らせる（MCP のホストと同じ文・名前の上限の後ろ）
                if (
                    QueryIncludeBreaks.Describe(
                        QueryIncludeBreaks.Find(includesBefore, diagram),
                        QueryColumnReferences.TableNameLookup(diagram.Entities)
                    ) is
                    { } includeNote
                )
                {
                    result = $"{result} {includeNote}";
                }

                // 名前の無い外部キーの名前は並び順で決まるので、この呼び出しで別の関係を指すようになった名前を知らせる
                // （MCP のホストと同じ文・最後）
                if (
                    RelationshipSelectionNames.DescribeHandovers(
                        relationshipNamesBefore,
                        RelationshipSelectionNames.Resolve(
                            diagram,
                            IdentifierLengthLimits.ForDiagramTarget(diagram.TargetDbms)
                        )
                    ) is
                    { } handoverNote
                )
                {
                    result = $"{result} {handoverNote}";
                }
            }

            return (result, success);
        }
        catch (Exception ex)
        {
            // ツール実行中の例外は AI 側へエラーテキストとして返し、アプリを落とさない
            return (string.Format(Strings.Tool_Error, ex.Message), false);
        }
    }

    /// <summary>現在の ER 図の概要（テーブル・カラム・リレーション）をテキスト化する</summary>
    private static string BuildDiagramSummary(MainViewModel vm)
    {
        var sb = new StringBuilder();

        // 型名・制約の書き方は対象 DBMS で変わるので、最初に読む要約の先頭で示す（MCP のツールと同じ）
        sb.Append(string.Format(Strings.Tool_Summary_TargetDbms, vm.CurrentProvider.Name))
            .Append('\n');
        sb.Append(string.Format(Strings.Tool_Summary_TableCount, vm.Entities.Count)).Append('\n');
        sb.Append(string.Format(Strings.Tool_Summary_RelationshipCount, vm.Relationships.Count))
            .Append('\n');
        sb.Append('\n');

        foreach (var entity in vm.Entities)
        {
            // 名前・型も利用者の文（手書きのファイル・取込）なので、記録の行ごと改行を空白へ畳む（MCP のツールと同じ）
            sb.Append(ToolResponseText.ToSingleLine($"[{entity.TableName}]"))
                .Append(entity.ExcludeFromSync ? " (no-sync)" : string.Empty)
                .Append('\n');

            if (!string.IsNullOrWhiteSpace(entity.Description))
            {
                // 説明の改行は空白へ畳む（「1 行が 1 件の記録」の要約に偽の見出し・列の行を作らない。MCP のツールと同じ）
                sb.Append(
                        $"  {string.Format(Strings.Tool_Summary_EntityDescription, ToolResponseText.ToSingleLine(entity.Description))}"
                    )
                    .Append('\n');
            }

            foreach (var col in entity.Columns)
            {
                var flags = new List<string>();

                if (col.IsPrimaryKey)
                {
                    flags.Add("PK");
                }

                if (col.IsForeignKey)
                {
                    flags.Add("FK");
                }

                if (!col.IsNullable)
                {
                    flags.Add("NOT NULL");
                }

                var flagsText = flags.Count > 0 ? $" ({string.Join(", ", flags)})" : string.Empty;
                var colDesc = !string.IsNullOrWhiteSpace(col.Description)
                    ? $" // {ToolResponseText.ToSingleLine(col.Description)}"
                    : string.Empty;
                sb.Append(
                        ToolResponseText.ToSingleLine(
                            $"  - {col.Name}: {col.DataType}{flagsText}{colDesc}"
                        )
                    )
                    .Append('\n');
            }

            AppendPrimaryKeyOrder(sb, entity);
            AppendUniqueConstraints(sb, entity);
        }

        if (vm.Relationships.Count > 0)
        {
            sb.Append('\n');
            sb.Append(Strings.Tool_Summary_RelationshipsHeader).Append('\n');
            var names = SelectionNames(vm);

            foreach (var rel in vm.Relationships)
            {
                sb.Append(
                        ToolResponseText.ToSingleLine(
                            $"  {rel.Source.TableName} → {rel.Target.TableName} ({rel.Type}{DescribeColumnPairs(rel)}{ToolResponseText.DescribeReferentialActions(rel.OnDelete.ToSqlText(), rel.OnUpdate.ToSqlText())}{(rel.IsLogical ? ", logical" : string.Empty)}{(rel.ExcludeFromGraphSave ? ", no-graph-save" : string.Empty)}) [{names.Describe(rel.Id)}]"
                        )
                    )
                    .Append('\n');
            }
        }

        return sb.ToString();
    }

    /// <summary>エンティティを追加する（初期座標は重なり回避のため件数に応じてずらす）</summary>
    /// <remarks>
    /// 空・空白だけの名前・スキーマの部分かテーブルの部分が空の名前（<see cref="NameRefusals"/>）と、既存テーブルと大文字小文字を無視して同じ名前は拒否する（MCP のツールと同じ規則）。
    /// </remarks>
    private static (string, bool) AddEntity(JsonElement args, MainViewModel vm)
    {
        var tableName = GetString(args, "table_name");
        var desc = GetString(args, "description") ?? string.Empty;

        if (string.IsNullOrWhiteSpace(tableName))
        {
            return (Strings.Tool_TableNameRequired, false);
        }

        if (NameRefusals.DescribeTableArgument("table_name", null, tableName) is { } refusal)
        {
            return (refusal, false);
        }

        if (FindEntity(vm, tableName) is { } existing)
        {
            return (string.Format(Strings.Tool_TableNameTaken, existing.TableName), false);
        }

        var model = new Entity { TableName = tableName, Description = desc };
        var layout = new Documents.EntityLayout
        {
            X = 60 + vm.Entities.Count * 30,
            Y = 60 + vm.Entities.Count * 30,
        };
        var vmEntity = new EntityViewModel(model, layout);
        vm.UndoRedo.Execute(new UndoRedo.AddEntityCommand(vm, vmEntity));
        return (string.Format(Strings.Tool_EntityAdded, tableName), true);
    }

    /// <summary>指定テーブル名のエンティティを削除する</summary>
    private static (string, bool) RemoveEntity(JsonElement args, MainViewModel vm)
    {
        var tableName = GetString(args, "table_name");

        if (string.IsNullOrWhiteSpace(tableName))
        {
            return (Strings.Tool_TableNameRequired, false);
        }

        var entity = FindEntity(vm, tableName);

        if (entity is null)
        {
            return (string.Format(Strings.Tool_TableNotFound, tableName), false);
        }

        // 削除コマンドはそのテーブルの名前付きクエリも取り除くので、応答で名指しする（MCP のツールと同じ）
        var removedQueryNames = vm
            .Queries.Where(query => query.EntityId == entity.Id)
            .Select(query => query.Name)
            .ToList();

        // ほかのテーブルのクエリが削除するテーブルの列から型を借りるパラメータ（クエリは書き換えず、応答で名指しする。
        // MCP のホストと同じ判定と英語の文。テーブル名は削除の前の図から引く）
        var borrowingNote = QueryColumnReferences.DescribeRemovedTable(
            entity.TableName,
            QueryColumnReferences.FindForRemovedTables(
                vm.Queries,
                new HashSet<Guid> { entity.Id },
                entity.Columns.Select(column => column.Id).ToHashSet()
            ),
            vm.TableNameOf
        );
        vm.UndoRedo.Execute(new UndoRedo.RemoveEntityCommand(vm, entity));

        var removed =
            removedQueryNames.Count == 0
                ? string.Format(Strings.Tool_EntityRemoved, tableName)
                : string.Format(
                    Strings.Tool_EntityRemovedWithQueries,
                    tableName,
                    string.Join(Strings.Tool_ListSeparator, removedQueryNames)
                );

        return (borrowingNote is null ? removed : $"{removed} {borrowingNote}", true);
    }

    /// <summary>指定テーブルへカラムを追加する</summary>
    private static (string, bool) AddColumn(JsonElement args, MainViewModel vm)
    {
        var tableName = GetString(args, "table_name");
        var columnName = GetString(args, "column_name");
        var dataType = GetString(args, "data_type");

        if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(columnName))
        {
            return (Strings.Tool_TableAndColumnNameRequired, false);
        }

        if (string.IsNullOrWhiteSpace(dataType))
        {
            return (Strings.Tool_DataTypeEmpty, false);
        }

        var entity = FindEntity(vm, tableName);

        if (entity is null)
        {
            return (string.Format(Strings.Tool_TableNotFound, tableName), false);
        }

        // 同じテーブルに大文字小文字だけ違う同名の列を作らない（列名で照合する他のツールから 2 本目に触れなくなる）
        if (FindColumn(entity, columnName) is { } existingColumn)
        {
            return (
                string.Format(Strings.Tool_ColumnNameTaken, entity.TableName, existingColumn.Name),
                false
            );
        }

        var isPk = GetBool(args, "is_primary_key") == true;
        var isNullable = GetBool(args, "is_nullable") != false;
        var desc = GetString(args, "description") ?? string.Empty;

        var column = new ColumnViewModel(
            new Column
            {
                Name = columnName,
                DataType = dataType,
                IsPrimaryKey = isPk,
                IsNullable = isNullable,
                Description = desc,
            }
        );
        vm.UndoRedo.Execute(new UndoRedo.AddColumnCommand(entity.Columns, column));
        var added = string.Format(Strings.Tool_ColumnAdded, tableName, columnName);

        return (
            isPk && GetBool(args, "is_nullable") == true
                ? $"{added} {string.Format(Strings.Tool_PrimaryKeyNullableIgnored, columnName)}"
                : added,
            true
        );
    }

    /// <summary>指定テーブルからカラムを削除し、外部キー列ルールを再適用する</summary>
    private static (string, bool) RemoveColumn(JsonElement args, MainViewModel vm)
    {
        var tableName = GetString(args, "table_name");
        var columnName = GetString(args, "column_name");

        if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(columnName))
        {
            return (Strings.Tool_TableAndColumnNameRequired, false);
        }

        var entity = FindEntity(vm, tableName);

        if (entity is null)
        {
            return (string.Format(Strings.Tool_TableNotFound, tableName), false);
        }

        var column = FindColumn(entity, columnName);

        if (column is null)
        {
            return (string.Format(Strings.Tool_ColumnNotFound, columnName), false);
        }

        // 削除した列を参照する名前付きクエリ（クエリは書き換えず、応答で名指しする。MCP のホストと同じ判定と英語の文）
        var queryReferences = QueryColumnReferences.Find(
            vm.Queries,
            entity.Id,
            column.Id,
            column.Name
        );

        // 削除カラムを参照する FK リレーションを収集し、Undo 時に参照を復元できるようコマンドへ渡す。列ペアをクリアするリレーションは
        // 応答で名指しする（名前は削除の後の図で求める＝次の呼び出しで選べる名前。MCP のホストと同じ判定と英語の文）
        var affected = vm.FindRelationshipsUsingColumn(column);
        var namesBefore = SelectionNames(vm);
        vm.UndoRedo.Execute(
            new UndoRedo.RemoveColumnCommand(
                entity,
                column,
                affected,
                () => vm.ApplyRelationshipColumnRules()
            )
        );

        var names = SelectionNames(vm);
        var clearedNames = affected
            .Select(relationship => names.DescribeSince(namesBefore, relationship.Id))
            .ToList();
        var removed = string.Format(Strings.Tool_ColumnRemoved, tableName, columnName);
        string?[] notes =
        [
            ToolResponseText.DescribeClearedColumnPairs(
                entity.TableName,
                column.Name,
                clearedNames
            ),
            QueryColumnReferences.DescribeRemovedColumn(
                entity.TableName,
                column.Name,
                entity.Id,
                queryReferences,
                vm.TableNameOf
            ),
        ];

        return (string.Join(" ", notes.OfType<string>().Prepend(removed)), true);
    }

    /// <summary>エンティティのテーブル名・メモ・説明のうち、指定されたものを更新する</summary>
    private static (string, bool) SetEntityProperty(JsonElement args, MainViewModel vm)
    {
        var tableName = GetString(args, "table_name");

        if (string.IsNullOrWhiteSpace(tableName))
        {
            return (Strings.Tool_TableNameRequired, false);
        }

        var entity = FindEntity(vm, tableName);

        if (entity is null)
        {
            return (string.Format(Strings.Tool_TableNotFound, tableName), false);
        }

        var changed = new List<string>();

        if (GetString(args, "new_table_name") is { } newTableName)
        {
            if (string.IsNullOrWhiteSpace(newTableName))
            {
                return (Strings.Tool_NewTableNameEmpty, false);
            }

            if (
                NameRefusals.DescribeTableArgument(
                    "new_table_name",
                    entity.TableName,
                    newTableName
                ) is
                { } refusal
            )
            {
                return (refusal, false);
            }

            // 自分自身の大文字小文字だけを変える改名は許す
            var other = vm.Entities.FirstOrDefault(candidate =>
                !ReferenceEquals(candidate, entity)
                && SchemaNames.AreSame(candidate.TableName, newTableName)
            );

            if (other is not null)
            {
                return (string.Format(Strings.Tool_TableNameTaken, other.TableName), false);
            }

            entity.TableName = newTableName;
            changed.Add(Strings.Tool_Field_TableName);
        }

        if (GetString(args, "memo") is { } memo)
        {
            entity.Memo = memo;
            changed.Add(Strings.Tool_Field_Memo);
        }

        if (GetString(args, "description") is { } description)
        {
            entity.Description = description;
            changed.Add(Strings.Tool_Field_Description);
        }

        if (GetBool(args, "exclude_from_sync") is { } excludeFromSync)
        {
            entity.ExcludeFromSync = excludeFromSync;
            changed.Add(Strings.Tool_Field_ExcludeFromSync);
        }

        if (changed.Count == 0)
        {
            return (Strings.Tool_NoPropertiesToChange, false);
        }

        return (
            string.Format(
                Strings.Tool_EntityUpdated,
                tableName,
                string.Join(Strings.Tool_ListSeparator, changed)
            ),
            true
        );
    }

    /// <summary>カラムの説明・データ型・NULL 許容のうち、指定されたものを更新する</summary>
    private static (string, bool) SetColumnProperty(JsonElement args, MainViewModel vm)
    {
        var tableName = GetString(args, "table_name");
        var columnName = GetString(args, "column_name");

        if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(columnName))
        {
            return (Strings.Tool_TableAndColumnNameRequired, false);
        }

        var entity = FindEntity(vm, tableName);

        if (entity is null)
        {
            return (string.Format(Strings.Tool_TableNotFound, tableName), false);
        }

        var column = FindColumn(entity, columnName);

        if (column is null)
        {
            return (string.Format(Strings.Tool_ColumnNotFound, columnName), false);
        }

        // 検証はどの変更よりも先に行う（変更はその場で VM へ反映されるので、途中で失敗すると一部だけ反映される）
        if (
            GetString(args, "data_type") is { } requestedDataType
            && string.IsNullOrWhiteSpace(requestedDataType)
        )
        {
            return (Strings.Tool_DataTypeEmpty, false);
        }

        var changed = new List<string>();

        if (GetString(args, "description") is { } description)
        {
            column.Description = description;
            changed.Add(Strings.Tool_Field_Description);
        }

        if (GetString(args, "data_type") is { } dataType)
        {
            column.DataType = dataType;
            changed.Add(Strings.Tool_Field_DataType);
        }

        // 主キー列は NULL 不可（ColumnViewModel が握り潰す）。NULL 許容への変更は無視し、応答でそう告げる（MCP のツールと同じ）
        var nullableIgnored = false;

        if (GetBool(args, "is_nullable") is { } isNullable)
        {
            if (column.IsPrimaryKey && isNullable)
            {
                nullableIgnored = true;
            }
            else
            {
                column.IsNullable = isNullable;
                changed.Add(Strings.Tool_Field_Nullable);
            }
        }

        var ignoredNote = string.Format(Strings.Tool_PrimaryKeyNullableIgnored, column.Name);

        if (changed.Count == 0)
        {
            return nullableIgnored
                ? (ignoredNote, true)
                : (Strings.Tool_NoColumnPropertiesToChange, false);
        }

        var updated = string.Format(
            Strings.Tool_ColumnUpdated,
            tableName,
            columnName,
            string.Join(Strings.Tool_ListSeparator, changed)
        );

        return (nullableIgnored ? $"{updated} {ignoredNote}" : updated, true);
    }

    /// <summary>2 テーブル間にリレーションを追加する</summary>
    /// <remarks>
    /// AI が source_columns / target_columns で明示した列をそのまま使用し、両方の省略時のみ
    /// 「親 PK 全列の自動ペア化」で解決する（手動作成フローと同じ意味論）。
    /// </remarks>
    private static (string, bool) AddRelationship(JsonElement args, MainViewModel vm)
    {
        var sourceTable = GetString(args, "source_table");
        var targetTable = GetString(args, "target_table");
        var typeStr = GetString(args, "relationship_type");

        if (string.IsNullOrWhiteSpace(sourceTable) || string.IsNullOrWhiteSpace(targetTable))
        {
            return (Strings.Tool_SourceAndTargetTableRequired, false);
        }

        var source = FindEntity(vm, sourceTable);
        var target = FindEntity(vm, targetTable);

        if (source is null)
        {
            return (string.Format(Strings.Tool_TableNotFound, sourceTable), false);
        }

        if (target is null)
        {
            return (string.Format(Strings.Tool_TableNotFound, targetTable), false);
        }

        if (typeStr is null)
        {
            return (
                string.Format(
                    Strings.Tool_RelationshipTypeRequired,
                    string.Join(", ", Enum.GetNames<RelationshipType>())
                ),
                false
            );
        }

        if (!RelationshipTypeNames.TryParse(typeStr, out var relType))
        {
            return (
                string.Format(
                    Strings.Tool_RelationshipTypeInvalid,
                    typeStr,
                    string.Join(", ", Enum.GetNames<RelationshipType>())
                ),
                false
            );
        }

        var (onDelete, onDeleteError) = ParseReferentialAction(args, "on_delete");

        if (onDeleteError is not null)
        {
            return (onDeleteError, false);
        }

        var (onUpdate, onUpdateError) = ParseReferentialAction(args, "on_update");

        if (onUpdateError is not null)
        {
            return (onUpdateError, false);
        }

        // 多対多は外部キーの列ペアを持たず、グラフ保存の対象にもならないので印を断る（MCP ホストと同じ位置・文）
        var excludeFromGraphSave = GetBool(args, "exclude_from_graph_save") ?? false;

        if (excludeFromGraphSave && relType == RelationshipType.ManyToMany)
        {
            return (Strings.Tool_RelationshipGraphSaveExclusionManyToMany, false);
        }

        // 多対多は外部キーを持たないので、NO ACTION でない参照アクションを断る（MCP ホストと同じ位置・文）
        if (
            relType == RelationshipType.ManyToMany
            && HasActionOtherThanNoAction(onDelete, onUpdate)
        )
        {
            return (Strings.Tool_ReferentialActionManyToMany, false);
        }

        // 多対多は列の対応を持たないので、列の指定を断る（黙って捨てない。MCP ホストと同じ位置・文）
        if (relType == RelationshipType.ManyToMany && AreColumnsGiven(args))
        {
            return (Strings.Tool_RelationshipColumnPairsManyToMany, false);
        }

        var (columnPairs, pairError) = ResolveRelationshipColumnPairs(source, target, args, vm);

        if (pairError is not null)
        {
            return (pairError, false);
        }

        // 同じ親子・同じ列ペアの外部キーを 2 本作らない（DDL に同じ外部キーが 2 本出る）。判定は Model の 1 か所
        // （MCP のツール・GUI の列ペアの編集と同じ）
        var duplicateModel = Relationship.FindSameForeignKey(
            vm.Relationships.Select(existing => existing.ToModel()),
            new Relationship
            {
                SourceEntityId = source.Id,
                TargetEntityId = target.Id,
                Type = relType,
                ColumnPairs = [.. columnPairs!],
            }
        );
        var duplicate = duplicateModel is null
            ? null
            : vm.Relationships.First(existing => existing.Id == duplicateModel.Id);

        if (duplicate is not null)
        {
            return (
                string.Format(
                    Strings.Tool_RelationshipDuplicate,
                    source.TableName,
                    target.TableName,
                    SelectionNames(vm).Describe(duplicate.Id)
                ),
                false
            );
        }

        var isLogical = GetBool(args, "is_logical") ?? false;
        string? constraintName = null;

        // 名前の無い論理のリレーションは既定名を取らない（Model の名前の解決と同じ規則・MCP ホストと揃える）。
        // 名前を指定したら衝突を検査する
        if (!isLogical || !string.IsNullOrWhiteSpace(GetString(args, "constraint_name")))
        {
            // 要約が示す選ぶための名前は、新しい制約名にしない（MCP ホストと同じ位置・文）
            if (
                SelectionNames(vm)
                    .DescribeHandleAsNewName(
                        "constraint_name",
                        GetString(args, "constraint_name")
                    ) is
                { } handleRefusal
            )
            {
                return (handleRefusal, false);
            }

            // 多対多は VM 側の整合処理が列ペアを落とすので、名前にも列を使わない（MCP ホストと揃える）
            var childColumnNames =
                relType == RelationshipType.ManyToMany
                    ? []
                    : columnPairs!
                        .Select(pair => target.Columns.First(c => c.Id == pair.TargetColumnId).Name)
                        .ToList();
            var (resolvedName, nameError) = ResolveNewForeignKeyName(
                args,
                target.TableName,
                source.TableName,
                childColumnNames,
                ConstraintNames.CollectExisting(vm.ToDiagramModel(), vm.CurrentIdentifierLimit()),
                vm.CurrentIdentifierLimit()
            );

            if (nameError is not null)
            {
                return (nameError, false);
            }

            constraintName = resolvedName;
        }

        var rel = new RelationshipViewModel(
            new Relationship
            {
                SourceEntityId = source.Id,
                TargetEntityId = target.Id,
                Type = relType,
                // 多対多では VM 側の整合処理が列ペアを落とす（中間テーブルを介する概念表現のため）
                ColumnPairs = columnPairs!,
                ConstraintName = constraintName,
                IsLogical = isLogical,
                ExcludeFromGraphSave = excludeFromGraphSave,
                OnDelete = onDelete ?? ForeignKeyReferentialAction.NoAction,
                OnUpdate = onUpdate ?? ForeignKeyReferentialAction.NoAction,
            },
            source,
            target
        );
        vm.UndoRedo.Execute(new UndoRedo.AddRelationshipCommand(vm, rel));

        var added = string.Format(
            Strings.Tool_RelationshipAdded,
            sourceTable,
            targetTable,
            SelectionNames(vm).Describe(rel.Id)
        );
        var note =
            DescribeIncompleteInferredPairs(
                args,
                relType,
                isLogical,
                source,
                target,
                columnPairs!.Count
            ) ?? (isLogical ? null : DescribeNonCandidateKeyColumns(relType, source, columnPairs));

        return (note is null ? added : $"{added} {note}", true);
    }

    /// <summary>
    /// 明示した親側の列が親の主キーとも一意制約とも一致しないときの注意文
    /// </summary>
    /// <returns>注意文。候補キーと一致する・列ペアが無い・多対多のときは null</returns>
    /// <remarks>
    /// 拒否はしない（MySQL は一意でない索引列を参照する外部キーを受け付け、DB 取込の図にもその形が入り得る）。
    /// 列を省略した推論は主キー全列から作るため、ここに来るのは列を明示したときだけ。
    /// MCP 側 <c>DocumentErDiagramToolHost.DescribeNonCandidateKeyColumns</c> と同じ判定（<see cref="Entity.IsCandidateKey"/>）を、
    /// 論理の一意制約を除いた DB の形の親（<see cref="LogicalConstraints.WithoutLogicalUniqueConstraints"/>）で行う
    /// （DB に無い一意制約は本物の外部キーの参照先にならない）。論理のリレーションは呼び出し側が対象にしない。
    /// </remarks>
    private static string? DescribeNonCandidateKeyColumns(
        RelationshipType relationshipType,
        EntityViewModel source,
        IReadOnlyList<RelationshipColumnPair> columnPairs
    )
    {
        if (relationshipType == RelationshipType.ManyToMany || columnPairs.Count == 0)
        {
            return null;
        }

        var parentColumnIds = columnPairs.Select(pair => pair.SourceColumnId).ToList();

        if (
            LogicalConstraints
                .WithoutLogicalUniqueConstraints(source.ToModel())
                .IsCandidateKey(parentColumnIds)
        )
        {
            return null;
        }

        var names = parentColumnIds.Select(id => source.Columns.First(c => c.Id == id).Name);

        return string.Format(
            Strings.Tool_RelationshipParentColumnsNotKey,
            $"({string.Join(", ", names)})",
            source.TableName
        );
    }

    /// <summary>新しいリレーションの制約名を決める（<c>constraint_name</c> の指定、無ければ衝突しない既定名）</summary>
    /// <param name="args">ツール引数</param>
    /// <param name="childTable">参照する側（子）のテーブル名</param>
    /// <param name="parentTable">参照される側（親）のテーブル名</param>
    /// <param name="childColumnNames">外部キーを構成する子の列名（宣言順）</param>
    /// <param name="existingNames">図の中の既存の制約名</param>
    /// <returns>決めた名前。指定された名前が既存と衝突するときはエラー文</returns>
    /// <remarks>規則は MCP のツールと共有する <see cref="ConstraintNames.ResolveRequestedForeignKey"/>。ここは文言だけを持つ。</remarks>
    private static (string Name, string? Error) ResolveNewForeignKeyName(
        JsonElement args,
        string childTable,
        string parentTable,
        IReadOnlyList<string> childColumnNames,
        IReadOnlySet<string> existingNames,
        IdentifierLengthLimit limit
    )
    {
        var (name, taken) = ConstraintNames.ResolveRequestedForeignKey(
            GetString(args, "constraint_name"),
            childTable,
            parentTable,
            childColumnNames,
            existingNames,
            limit
        );

        return taken
            ? (name, string.Format(Strings.Tool_RelationshipConstraintNameTaken, name))
            : (name, null);
    }

    /// <summary>
    /// <c>source_columns</c> / <c>target_columns</c>（並行配列）から列ペアを解決する。
    /// 両方が省略された場合のみ親 PK 全列の自動ペア化へフォールバックする
    /// </summary>
    private static (
        List<RelationshipColumnPair>? Pairs,
        string? Error
    ) ResolveRelationshipColumnPairs(
        EntityViewModel source,
        EntityViewModel target,
        JsonElement args,
        MainViewModel vm
    )
    {
        var (sourceNames, sourceError) = GetColumnNames(args, "source_columns");

        if (sourceError is not null)
        {
            return (null, sourceError);
        }

        var (targetNames, targetError) = GetColumnNames(args, "target_columns");

        if (targetError is not null)
        {
            return (null, targetError);
        }

        if (sourceNames is null && targetNames is null)
        {
            return (vm.BuildDefaultColumnPairs(source, target), null);
        }

        if (sourceNames is null || targetNames is null)
        {
            return (null, Strings.Tool_RelationshipColumnListsRequiredTogether);
        }

        if (sourceNames.Count != targetNames.Count)
        {
            return (
                null,
                string.Format(
                    Strings.Tool_RelationshipColumnListsLengthMismatch,
                    sourceNames.Count,
                    targetNames.Count
                )
            );
        }

        var pairs = new List<RelationshipColumnPair>();
        var usedSourceIds = new HashSet<Guid>();
        var usedTargetIds = new HashSet<Guid>();

        for (var i = 0; i < sourceNames.Count; i++)
        {
            var sourceColumn = FindColumn(source, sourceNames[i]);

            if (sourceColumn is null)
            {
                return (
                    null,
                    string.Format(
                        Strings.Tool_ColumnNotFoundInTable,
                        source.TableName,
                        sourceNames[i]
                    )
                );
            }

            if (!usedSourceIds.Add(sourceColumn.Id))
            {
                return (
                    null,
                    string.Format(
                        Strings.Tool_RelationshipDuplicateColumn,
                        sourceColumn.Name,
                        "source_columns"
                    )
                );
            }

            var targetColumn = FindColumn(target, targetNames[i]);

            if (targetColumn is null)
            {
                return (
                    null,
                    string.Format(
                        Strings.Tool_ColumnNotFoundInTable,
                        target.TableName,
                        targetNames[i]
                    )
                );
            }

            if (!usedTargetIds.Add(targetColumn.Id))
            {
                return (
                    null,
                    string.Format(
                        Strings.Tool_RelationshipDuplicateColumn,
                        targetColumn.Name,
                        "target_columns"
                    )
                );
            }

            pairs.Add(new RelationshipColumnPair(sourceColumn.Id, targetColumn.Id));
        }

        return (pairs, null);
    }

    /// <summary>列名配列の引数を取り出す（未指定は <c>null</c>・型不正や空配列はエラー）</summary>
    private static (List<string>? Names, string? Error) GetColumnNames(
        JsonElement args,
        string propertyName
    )
    {
        if (
            !args.TryGetProperty(propertyName, out var element)
            || element.ValueKind == JsonValueKind.Null
        )
        {
            return (null, null);
        }

        if (element.ValueKind != JsonValueKind.Array)
        {
            return (null, string.Format(Strings.Tool_RelationshipColumnListNotArray, propertyName));
        }

        var names = new List<string>();

        foreach (var item in element.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(item.GetString())
            )
            {
                return (
                    null,
                    string.Format(Strings.Tool_RelationshipColumnListInvalid, propertyName)
                );
            }

            names.Add(item.GetString()!);
        }

        if (names.Count == 0)
        {
            return (null, string.Format(Strings.Tool_RelationshipColumnListEmpty, propertyName));
        }

        return (names, null);
    }

    /// <summary>
    /// 列を省略して親の主キーから列ペアを推論したのに、主キー列の一部（または全部）に子列を引き当てられなかったときの注意文
    /// </summary>
    /// <returns>注意文。推論が親の主キー全列に届いた・列を明示した・多対多のときは null</returns>
    /// <remarks>MCP 側 <c>DocumentErDiagramToolHost.DescribeIncompleteInferredPairs</c> と同じ判定。</remarks>
    private static string? DescribeIncompleteInferredPairs(
        JsonElement args,
        RelationshipType relationshipType,
        bool isLogical,
        EntityViewModel source,
        EntityViewModel target,
        int pairCount
    )
    {
        var keyCount = source.Columns.Count(column => column.IsPrimaryKey);

        if (AreColumnsGiven(args) || relationshipType == RelationshipType.ManyToMany)
        {
            return null;
        }

        if (keyCount == 0)
        {
            return string.Format(
                isLogical
                    ? Strings.Tool_RelationshipParentHasNoKeyLogical
                    : Strings.Tool_RelationshipParentHasNoKey,
                source.TableName
            );
        }

        return pairCount < keyCount
            ? string.Format(
                isLogical
                    ? Strings.Tool_RelationshipPairsIncompleteLogical
                    : Strings.Tool_RelationshipPairsIncomplete,
                pairCount,
                keyCount,
                source.TableName,
                target.TableName
            )
            : null;
    }

    /// <summary>
    /// <c>set_relationship_property</c> の後の列の対応の注意文（列の対応が無い・親のキーでない列を参照する）
    /// </summary>
    /// <returns>注意文。多対多・列の対応が親の候補キーに一致する・論理で列の対応があるときは null</returns>
    /// <remarks>MCP 側 <c>DocumentErDiagramToolHost.DescribeRedefinedPairs</c> と同じ判定。</remarks>
    private static string? DescribeRedefinedPairs(RelationshipViewModel relationship)
    {
        var columnPairs = relationship.SnapshotColumnPairs();

        if (columnPairs.Count == 0 && relationship.Type != RelationshipType.ManyToMany)
        {
            return relationship.IsLogical
                ? Strings.Tool_RelationshipHasNoPairsLogical
                : Strings.Tool_RelationshipHasNoPairs;
        }

        return relationship.IsLogical
            ? null
            : DescribeNonCandidateKeyColumns(relationship.Type, relationship.Source, columnPairs);
    }

    /// <summary>テーブル名でエンティティを検索する（前後の空白を除き大文字小文字を区別しない・最初の一致）</summary>
    private static EntityViewModel? FindEntity(MainViewModel vm, string tableName) =>
        vm.Entities.FirstOrDefault(entity => SchemaNames.AreSame(entity.TableName, tableName));

    /// <summary>指定テーブルの列を名前で検索する（前後の空白を除き大文字小文字を区別しない）</summary>
    private static ColumnViewModel? FindColumn(EntityViewModel entity, string columnName) =>
        entity.Columns.FirstOrDefault(column => SchemaNames.AreSame(column.Name, columnName));

    /// <summary>指定した参照元・参照先テーブル間のリレーションを削除する</summary>
    /// <remarks>
    /// 同じ向きのテーブル対に複数のリレーションがある場合は <c>constraint_name</c> で特定する。
    /// 無指定で複数一致したときは黙って先頭を消さず、候補の制約名を挙げてエラーにする。
    /// 消したリレーションの列の対応と、同じ向きに残るリレーションの今の名前を答えに書く。
    /// </remarks>
    private static (string, bool) RemoveRelationship(JsonElement args, MainViewModel vm)
    {
        var sourceTable = GetString(args, "source_table");
        var targetTable = GetString(args, "target_table");

        if (string.IsNullOrWhiteSpace(sourceTable) || string.IsNullOrWhiteSpace(targetTable))
        {
            return (Strings.Tool_SourceAndTargetTableRequired, false);
        }

        var (relationship, error) = FindRelationship(args, vm, sourceTable, targetTable);

        if (error is not null)
        {
            return (error, false);
        }

        var before = SelectionNames(vm);
        vm.UndoRedo.Execute(new UndoRedo.RemoveRelationshipCommand(vm, relationship!));

        var removed = string.Format(
            Strings.Tool_RelationshipRemoved,
            sourceTable,
            targetTable,
            before.Describe(relationship!.Id),
            before.DescribeColumns(relationship.Id)
        );
        var remaining = SelectionNames(vm)
            .DescribeRemaining(relationship.Source.Id, relationship.Target.Id);

        return (remaining is null ? removed : $"{removed} {remaining}", true);
    }

    /// <summary>既存のリレーションの種別・列ペア・参照アクション・印・制約名のうち、指定されたものを変える</summary>
    /// <remarks>
    /// <para>
    /// 検証はどの変更よりも前に、MCP のツールと同じ順・同じ判定で行う（変えるものが無い → 種別 → ON DELETE → ON UPDATE →
    /// 多対多のグラフ保存の印 → 多対多の参照アクション → 多対多の列の指定 → 列ペア → 同じ外部キー →
    /// 選ぶための名前の指定 → 新しい制約名の重複）。
    /// </para>
    /// <para>
    /// 変更の後の定義を組んで <see cref="MainViewModel.ApplyRelationshipRedefinition"/> へ渡し、1 回の呼び出しを 1 履歴にする。
    /// 多対多なら列ペアを空・参照アクションを NO ACTION にする（GUI の種別の切り替えと同じ。グラフ保存の対象にしない印は消さない）。
    /// </para>
    /// </remarks>
    private static (string, bool) SetRelationshipProperty(JsonElement args, MainViewModel vm)
    {
        var sourceTable = GetString(args, "source_table");
        var targetTable = GetString(args, "target_table");

        if (string.IsNullOrWhiteSpace(sourceTable) || string.IsNullOrWhiteSpace(targetTable))
        {
            return (Strings.Tool_SourceAndTargetTableRequired, false);
        }

        var (found, findError) = FindRelationship(args, vm, sourceTable, targetTable);

        if (findError is not null)
        {
            return (findError, false);
        }

        var relationship = found!;
        var typeText = GetString(args, "relationship_type");
        var onDeleteText = GetString(args, "on_delete");
        var onUpdateText = GetString(args, "on_update");
        var isLogical = GetBool(args, "is_logical");
        var excludeFromGraphSave = GetBool(args, "exclude_from_graph_save");
        var newConstraintName = GetString(args, "new_constraint_name");
        var columnsGiven = AreColumnsGiven(args);

        if (
            typeText is null
            && !columnsGiven
            && onDeleteText is null
            && onUpdateText is null
            && isLogical is null
            && excludeFromGraphSave is null
            && newConstraintName is null
        )
        {
            return (Strings.Tool_NoRelationshipPropertiesToChange, false);
        }

        var type = relationship.Type;

        if (typeText is not null && !RelationshipTypeNames.TryParse(typeText, out type))
        {
            return (
                string.Format(
                    Strings.Tool_RelationshipTypeInvalid,
                    typeText,
                    string.Join(", ", Enum.GetNames<RelationshipType>())
                ),
                false
            );
        }

        var (onDelete, onDeleteError) = ParseReferentialAction(args, "on_delete");

        if (onDeleteError is not null)
        {
            return (onDeleteError, false);
        }

        var (onUpdate, onUpdateError) = ParseReferentialAction(args, "on_update");

        if (onUpdateError is not null)
        {
            return (onUpdateError, false);
        }

        var manyToMany = type == RelationshipType.ManyToMany;

        if (excludeFromGraphSave == true && manyToMany)
        {
            return (Strings.Tool_RelationshipGraphSaveExclusionManyToMany, false);
        }

        if (manyToMany && HasActionOtherThanNoAction(onDelete, onUpdate))
        {
            return (Strings.Tool_ReferentialActionManyToMany, false);
        }

        if (manyToMany && columnsGiven)
        {
            return (Strings.Tool_RelationshipColumnPairsManyToMany, false);
        }

        var source = relationship.Source;
        var target = relationship.Target;
        IReadOnlyList<RelationshipColumnPair> columnPairs = relationship.SnapshotColumnPairs();

        if (columnsGiven)
        {
            var (resolved, pairError) = ResolveRelationshipColumnPairs(source, target, args, vm);

            if (pairError is not null)
            {
                return (pairError, false);
            }

            columnPairs = resolved!;
        }

        // 多対多は列ペアを持たない（GUI の種別の切り替えと同じ）
        if (manyToMany)
        {
            columnPairs = [];
        }

        var namesBefore = SelectionNames(vm);

        if (typeText is not null || columnsGiven)
        {
            var duplicateModel = Relationship.FindSameForeignKey(
                vm.Relationships.Select(existing => existing.ToModel()),
                new Relationship
                {
                    Id = relationship.Id,
                    SourceEntityId = source.Id,
                    TargetEntityId = target.Id,
                    Type = type,
                    ColumnPairs = [.. columnPairs],
                }
            );

            if (duplicateModel is not null)
            {
                return (
                    string.Format(
                        Strings.Tool_RelationshipDuplicate,
                        source.TableName,
                        target.TableName,
                        namesBefore.Describe(duplicateModel.Id)
                    ),
                    false
                );
            }
        }

        // 空・空白だけの名前は保存された名前を外す（DDL が既定名を付ける）。前後の空白は除いて保存する（MCP のツールと同じ）
        var storedName = string.IsNullOrWhiteSpace(newConstraintName)
            ? null
            : SchemaNames.ToStoredForm(newConstraintName);

        if (
            namesBefore.DescribeHandleAsNewName("new_constraint_name", storedName) is
            { } handleRefusal
        )
        {
            return (handleRefusal, false);
        }

        if (
            storedName is not null
            && ConstraintNames.IsForeignKeyNameTaken(
                vm.ToDiagramModel(),
                storedName,
                relationship.Id,
                vm.CurrentIdentifierLimit()
            )
        )
        {
            return (
                string.Format(Strings.Tool_RelationshipNewConstraintNameTaken, storedName),
                false
            );
        }

        // 多対多で外すものは、外す前に控えて答えで名指しする（MCP のホストと同じ文）
        var reset = manyToMany
            ? ToolResponseText.DescribeManyToManyReset(
                relationship.ColumnPairs.Count == 0
                    ? null
                    : namesBefore.DescribeColumns(relationship.Id),
                relationship.OnDelete.ToSqlText(),
                relationship.OnUpdate.ToSqlText()
            )
            : null;
        vm.ApplyRelationshipRedefinition(
            relationship,
            new RelationshipRedefinition(
                type,
                columnPairs,
                newConstraintName is null ? relationship.ConstraintName : storedName,
                manyToMany
                    ? ForeignKeyReferentialAction.NoAction
                    : onDelete ?? relationship.OnDelete,
                manyToMany
                    ? ForeignKeyReferentialAction.NoAction
                    : onUpdate ?? relationship.OnUpdate,
                isLogical ?? relationship.IsLogical,
                excludeFromGraphSave ?? relationship.ExcludeFromGraphSave
            )
        );

        var changed = new List<string>();
        AddChangedField(changed, typeText is not null, Strings.Tool_Field_RelationshipType);
        AddChangedField(changed, columnsGiven, Strings.Tool_Field_ColumnPairs);
        AddChangedField(changed, onDeleteText is not null, Strings.Tool_Field_OnDelete);
        AddChangedField(changed, onUpdateText is not null, Strings.Tool_Field_OnUpdate);
        AddChangedField(changed, isLogical is not null, Strings.Tool_Field_Logical);
        AddChangedField(
            changed,
            excludeFromGraphSave is not null,
            Strings.Tool_Field_ExcludeFromGraphSave
        );
        AddChangedField(changed, newConstraintName is not null, Strings.Tool_Field_ConstraintName);

        var names = SelectionNames(vm);
        var updated = string.Format(
            Strings.Tool_RelationshipUpdated,
            source.TableName,
            target.TableName,
            string.Join(Strings.Tool_ListSeparator, changed),
            names.Describe(relationship.Id),
            names.DescribeColumns(relationship.Id)
        );

        // 列の対応の注意文は、外部キーの形に触れた呼び出しだけに付ける（MCP のホストと同じ条件）
        var pairNote =
            typeText is not null || columnsGiven || isLogical == false
                ? DescribeRedefinedPairs(relationship)
                : null;
        string?[] notes = [reset, pairNote];

        return (string.Join(" ", notes.OfType<string>().Prepend(updated)), true);
    }

    /// <summary>与えた引数の項目名を、応答の「変えた項目」の並びへ足す</summary>
    private static void AddChangedField(List<string> changed, bool given, string field)
    {
        if (given)
        {
            changed.Add(field);
        }
    }

    /// <summary><c>source_columns</c> か <c>target_columns</c> が与えられたか</summary>
    private static bool AreColumnsGiven(JsonElement args) =>
        IsColumnArgumentGiven(args, "source_columns")
        || IsColumnArgumentGiven(args, "target_columns");

    /// <summary>列名配列の引数（<c>source_columns</c>・<c>target_columns</c>）が与えられたか（null は省略と同じ）</summary>
    private static bool IsColumnArgumentGiven(JsonElement args, string propertyName)
    {
        var (names, error) = GetColumnNames(args, propertyName);

        return names is not null || error is not null;
    }

    /// <summary>参照アクションの引数を読む（省略は null・読めない値はエラー文。MCP のツールと同じ規則）</summary>
    /// <param name="args">ツール引数</param>
    /// <param name="propertyName">引数の名前（<c>on_delete</c> か <c>on_update</c>）</param>
    private static (ForeignKeyReferentialAction? Action, string? Error) ParseReferentialAction(
        JsonElement args,
        string propertyName
    )
    {
        if (GetString(args, propertyName) is not { } text)
        {
            return (null, null);
        }

        return ForeignKeyReferentialActionHelper.TryParse(text, out var action)
            ? (action, null)
            : (
                null,
                string.Format(
                    Strings.Tool_ReferentialActionInvalid,
                    propertyName,
                    text,
                    string.Join(", ", ErDiagramToolCatalog.ReferentialActionValues)
                )
            );
    }

    /// <summary>指定した参照アクションに NO ACTION でないものがあるか（省略は数えない）</summary>
    private static bool HasActionOtherThanNoAction(
        ForeignKeyReferentialAction? onDelete,
        ForeignKeyReferentialAction? onUpdate
    ) =>
        onDelete is { } deleteAction && deleteAction != ForeignKeyReferentialAction.NoAction
        || onUpdate is { } updateAction && updateAction != ForeignKeyReferentialAction.NoAction;

    /// <summary>
    /// <c>source_table</c>・<c>target_table</c>・任意の <c>constraint_name</c> で指したリレーションを 1 つ探す
    /// （<c>remove_relationship</c> と <c>set_relationship_property</c> が共有する。MCP のツールと同じ規則）
    /// </summary>
    /// <returns>見つけたリレーション。見つからない・複数が一致するときはエラー文</returns>
    /// <remarks>
    /// 無指定で複数一致したときは黙って先頭を選ばず、候補の制約名を挙げてエラーにする。
    /// 名前を持たないリレーションは <see cref="RelationshipSelectionNames"/> の名前で選べる。
    /// </remarks>
    private static (RelationshipViewModel? Relationship, string? Error) FindRelationship(
        JsonElement args,
        MainViewModel vm,
        string sourceTable,
        string targetTable
    )
    {
        var names = SelectionNames(vm);
        var matches = vm
            .Relationships.Where(r =>
                SchemaNames.AreSame(r.Source.TableName, sourceTable)
                && SchemaNames.AreSame(r.Target.TableName, targetTable)
            )
            .ToList();

        if (matches.Count == 0)
        {
            return (
                null,
                string.Format(Strings.Tool_RelationshipNotFound, sourceTable, targetTable)
            );
        }

        var constraintName = GetString(args, "constraint_name");

        if (!string.IsNullOrWhiteSpace(constraintName))
        {
            var byName = matches.Where(r => names.Selects(r.Id, constraintName)).ToList();

            if (byName.Count == 0)
            {
                return (
                    null,
                    string.Format(
                        Strings.Tool_RelationshipConstraintNotFound,
                        sourceTable,
                        targetTable,
                        constraintName,
                        names.DescribeAll(matches.Select(r => r.Id))
                    )
                );
            }

            matches = byName;
        }

        if (matches.Count > 1)
        {
            return (
                null,
                string.Format(
                    Strings.Tool_RelationshipAmbiguous,
                    sourceTable,
                    targetTable,
                    names.DescribeAll(matches.Select(r => r.Id))
                )
            );
        }

        return (matches[0], null);
    }

    /// <summary>図のリレーションの名前（要約・答え・候補の一覧が示し、<c>constraint_name</c> が選ぶ名前）</summary>
    private static RelationshipSelectionNames SelectionNames(MainViewModel vm) =>
        RelationshipSelectionNames.Resolve(vm.ToDiagramModel(), vm.CurrentIdentifierLimit());

    /// <summary>テーブルの主キーを指定列（指定順）へ置き換える</summary>
    /// <remarks>
    /// 照合キーはテーブルのみ（主キーはテーブルに高々 1 つのため常に全体置換）。膜・順序・NULL 許容の
    /// 正規化規則は <c>MainViewModel.ApplyPrimaryKey</c> が持ち、ファイル実行ホストと意味論を揃える。
    /// 履歴化は専用コマンド（<c>SetPrimaryKeyCommand</c>）が担う。
    /// </remarks>
    private static (string, bool) SetPrimaryKey(JsonElement args, MainViewModel vm)
    {
        var tableName = GetString(args, "table_name");

        if (string.IsNullOrWhiteSpace(tableName))
        {
            return (Strings.Tool_TableNameRequired, false);
        }

        var entity = FindEntity(vm, tableName);

        if (entity is null)
        {
            return (string.Format(Strings.Tool_TableNotFound, tableName), false);
        }

        var (columns, error) = ResolveConstraintColumns(entity, args);

        if (error is not null)
        {
            return (error, false);
        }

        vm.ApplyPrimaryKey(entity, columns!);

        var columnText = string.Join(", ", columns!.Select(column => column.Name));

        return (string.Format(Strings.Tool_PrimaryKeySet, entity.TableName, columnText), true);
    }

    /// <summary>一意制約を定義する（同じ列集合の制約があれば名前・列順を差し替え、無ければ追加する）</summary>
    /// <remarks>
    /// 照合キーは (テーブル, 列集合) で、列の順序・大文字小文字は問わない（UNIQUE の意味論が列の並びに
    /// 依存しないため）。既存が見つかった場合は同じ制約を再定義する（<c>set_query</c> と同じ upsert 流儀）。
    /// 再定義の名前・論理の印・構成列の並びは <see cref="MainViewModel.ApplyUniqueConstraintRedefinition"/> が、
    /// 変わる面の数に依らず 1 回の呼び出しを 1 履歴で当てる。
    /// </remarks>
    private static (string, bool) SetUniqueConstraint(JsonElement args, MainViewModel vm)
    {
        var tableName = GetString(args, "table_name");

        if (string.IsNullOrWhiteSpace(tableName))
        {
            return (Strings.Tool_TableNameRequired, false);
        }

        var entity = FindEntity(vm, tableName);

        if (entity is null)
        {
            return (string.Format(Strings.Tool_TableNotFound, tableName), false);
        }

        var (columns, error) = ResolveConstraintColumns(entity, args);

        if (error is not null)
        {
            return (error, false);
        }

        var columnIds = columns!.Select(column => column.Id).ToList();
        var name = GetString(args, "name");
        var normalizedName = string.IsNullOrWhiteSpace(name)
            ? string.Empty
            : SchemaNames.ToStoredForm(name);
        var columnText = string.Join(", ", columns!.Select(column => column.Name));
        var existing = FindUniqueConstraintByColumnSet(entity, columnIds);

        // 外部キーの名前（add_relationship）と同じ規則で、図の中の既存の制約名との衝突を断る
        if (
            normalizedName.Length > 0
            && ConstraintNames.IsTaken(
                vm.ToDiagramModel(),
                normalizedName,
                existing?.Id,
                vm.CurrentIdentifierLimit()
            )
        )
        {
            return (string.Format(Strings.Tool_UniqueConstraintNameTaken, normalizedName), false);
        }

        // 論理の印は、新しい制約では省略で false、既存の再定義では省略で今の印を保つ（MCP のツールと同じ）
        var isLogical = GetBool(args, "is_logical");

        if (existing is not null)
        {
            var nameNote = ToolResponseText.DescribeOmittedUniqueConstraintName(
                name,
                existing.Name
            );

            // 名前・印・宣言順（列集合が同じでも指定に合わせる）を、変わる面の数に依らず 1 履歴で当てる
            vm.ApplyUniqueConstraintRedefinition(
                existing,
                normalizedName,
                isLogical ?? existing.IsLogical,
                columnIds
            );

            var updated = string.Format(
                Strings.Tool_UniqueConstraintUpdated,
                entity.TableName,
                columnText
            );

            return (nameNote is null ? updated : $"{updated} {nameNote}", true);
        }

        var constraint = new UniqueConstraintViewModel(
            entity,
            new UniqueConstraint
            {
                Name = string.IsNullOrEmpty(normalizedName) ? null : normalizedName,
                ColumnIds = columnIds,
                IsLogical = isLogical ?? false,
            }
        );
        vm.UndoRedo.Execute(
            new UndoRedo.AddUniqueConstraintCommand(entity.UniqueConstraints, constraint)
        );

        return (
            string.Format(Strings.Tool_UniqueConstraintAdded, entity.TableName, columnText),
            true
        );
    }

    /// <summary>列集合で特定した一意制約を削除する</summary>
    private static (string, bool) RemoveUniqueConstraint(JsonElement args, MainViewModel vm)
    {
        var tableName = GetString(args, "table_name");

        if (string.IsNullOrWhiteSpace(tableName))
        {
            return (Strings.Tool_TableNameRequired, false);
        }

        var entity = FindEntity(vm, tableName);

        if (entity is null)
        {
            return (string.Format(Strings.Tool_TableNotFound, tableName), false);
        }

        var (columns, error) = ResolveConstraintColumns(entity, args);

        if (error is not null)
        {
            return (error, false);
        }

        var columnText = string.Join(", ", columns!.Select(column => column.Name));
        var existing = FindUniqueConstraintByColumnSet(
            entity,
            columns!.Select(column => column.Id).ToList()
        );

        if (existing is null)
        {
            return (
                string.Format(Strings.Tool_UniqueConstraintNotFound, entity.TableName, columnText),
                false
            );
        }

        vm.UndoRedo.Execute(
            new UndoRedo.RemoveUniqueConstraintCommand(entity.UniqueConstraints, existing)
        );

        return (
            string.Format(Strings.Tool_UniqueConstraintRemoved, entity.TableName, columnText),
            true
        );
    }

    /// <summary><c>columns</c> 引数（列名の配列）をエンティティのカラムへ解決する</summary>
    /// <returns>解決したカラム（宣言順）と、失敗時のエラーテキスト</returns>
    private static (List<ColumnViewModel>? Columns, string? Error) ResolveConstraintColumns(
        EntityViewModel entity,
        JsonElement args
    )
    {
        if (
            !args.TryGetProperty("columns", out var columnsEl)
            || columnsEl.ValueKind != JsonValueKind.Array
        )
        {
            return (null, Strings.Tool_UniqueConstraintColumnsRequired);
        }

        var resolved = new List<ColumnViewModel>();

        foreach (var item in columnsEl.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(item.GetString())
            )
            {
                return (null, Strings.Tool_UniqueConstraintColumnsInvalid);
            }

            var columnName = item.GetString()!;
            var column = FindColumn(entity, columnName);

            if (column is null)
            {
                return (
                    null,
                    string.Format(Strings.Tool_ColumnNotFoundInTable, entity.TableName, columnName)
                );
            }

            // 同じ列を 2 回並べた制約は意味を持たないため拒否する（DB 側でもエラーになる）
            if (resolved.Any(existing => existing.Id == column.Id))
            {
                return (
                    null,
                    string.Format(Strings.Tool_UniqueConstraintDuplicateColumn, column.Name)
                );
            }

            resolved.Add(column);
        }

        if (resolved.Count == 0)
        {
            return (null, Strings.Tool_UniqueConstraintColumnsEmpty);
        }

        return (resolved, null);
    }

    /// <summary>構成列の集合（順序を問わない）が一致する一意制約を探す</summary>
    private static UniqueConstraintViewModel? FindUniqueConstraintByColumnSet(
        EntityViewModel entity,
        IReadOnlyList<Guid> columnIds
    )
    {
        var target = new HashSet<Guid>(columnIds);

        return entity.UniqueConstraints.FirstOrDefault(constraint =>
            target.SetEquals(constraint.ColumnIds)
        );
    }

    /// <summary>要約テキストへ主キーの実効順を追記する（列宣言順と食い違うときだけ）</summary>
    /// <remarks>
    /// 判定は <see cref="EntityViewModel.GetReorderedPrimaryKeyColumnNames"/>（意味モデル側と同一）で、
    /// 文言はチャット結果の他の行と同じく resx（表示言語に追従）で解決する。
    /// </remarks>
    private static void AppendPrimaryKeyOrder(StringBuilder sb, EntityViewModel entity)
    {
        var orderedNames = entity.GetReorderedPrimaryKeyColumnNames();

        if (orderedNames is null)
        {
            return;
        }

        sb.Append(
                ToolResponseText.ToSingleLine(
                    $"  {string.Format(Strings.Tool_Summary_PrimaryKeyOrder, string.Join(", ", orderedNames))}"
                )
            )
            .Append('\n');
    }

    /// <summary>要約テキストへエンティティの一意制約（解決済み名＋構成列）を追記する</summary>
    /// <remarks>
    /// 構成列を解決できない制約（空・壊れた参照）は DDL 生成と同じ規則で読み飛ばす。名前は DDL と同じく図全体で
    /// 決めたもの（<see cref="UniqueConstraintViewModel.ResolvedName"/>）。
    /// </remarks>
    private static void AppendUniqueConstraints(StringBuilder sb, EntityViewModel entity)
    {
        var lines = new List<string>();

        foreach (var constraint in entity.UniqueConstraints)
        {
            var columnNames = constraint
                .ColumnIds.Select(columnId =>
                    entity.Columns.FirstOrDefault(column => column.Id == columnId)
                )
                .Where(column => column is not null)
                .Select(column => column!.Name)
                .ToList();

            if (columnNames.Count == 0 || columnNames.Count != constraint.ColumnIds.Count)
            {
                continue;
            }

            lines.Add(
                ToolResponseText.ToSingleLine(
                    $"    - {constraint.ResolvedName}{ToolResponseText.DescribeDefaultNameMark(constraint.Name)} ({string.Join(", ", columnNames)}){(constraint.IsLogical ? " (logical)" : string.Empty)}"
                )
            );
        }

        if (lines.Count == 0)
        {
            return;
        }

        sb.Append($"  {Strings.Tool_Summary_UniqueConstraintsHeader}").Append('\n');

        foreach (var line in lines)
        {
            sb.Append(line).Append('\n');
        }
    }

    /// <summary>要約テキスト用に外部キーの列ペアを <c>, FK: (親列 → 子列, …)</c> 形式で表す</summary>
    /// <remarks>列ペアなし（多対多・未割当）や解決できない参照を含む場合は空文字を返す。</remarks>
    private static string DescribeColumnPairs(RelationshipViewModel relationship)
    {
        if (relationship.ColumnPairs.Count == 0)
        {
            return string.Empty;
        }

        var texts = new List<string>();

        foreach (var pair in relationship.ColumnPairs)
        {
            var sourceColumn = relationship.Source.Columns.FirstOrDefault(column =>
                column.Id == pair.SourceColumnId
            );
            var targetColumn = relationship.Target.Columns.FirstOrDefault(column =>
                column.Id == pair.TargetColumnId
            );

            if (sourceColumn is null || targetColumn is null)
            {
                return string.Empty;
            }

            texts.Add($"{sourceColumn.Name} → {targetColumn.Name}");
        }

        return $", FK: ({string.Join(", ", texts)})";
    }
}
