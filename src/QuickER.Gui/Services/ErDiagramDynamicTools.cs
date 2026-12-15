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
/// <remarks>各ツールの操作は Undo / Redo マネージャー経由で実行し、取り消し可能とする。結果文言は resx（表示言語に追従）で解決する</remarks>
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

            var namesRefusedBefore = NameLimitNotes.Find(
                viewModel.ToDiagramModel(),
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
            var ddlNames = DdlNames(vm);

            foreach (var rel in vm.Relationships)
            {
                sb.Append(
                        ToolResponseText.ToSingleLine(
                            $"  {rel.Source.TableName} → {rel.Target.TableName} ({rel.Type}{DescribeColumnPairs(rel)}{(rel.IsLogical ? ", logical" : string.Empty)}{(rel.ExcludeFromGraphSave ? ", no-graph-save" : string.Empty)}){DescribeConstraintName(rel, ddlNames)}"
                        )
                    )
                    .Append('\n');
            }
        }

        return sb.ToString();
    }

    /// <summary>エンティティを追加する（初期座標は重なり回避のため件数に応じてずらす）</summary>
    /// <remarks>
    /// 空・空白だけの名前と、既存テーブルと大文字小文字を無視して同じ名前は拒否する（MCP のツールと同じ規則）
    /// </remarks>
    private static (string, bool) AddEntity(JsonElement args, MainViewModel vm)
    {
        var tableName = GetString(args, "table_name");
        var desc = GetString(args, "description") ?? string.Empty;

        if (string.IsNullOrWhiteSpace(tableName))
        {
            return (Strings.Tool_TableNameRequired, false);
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
        return (string.Format(Strings.Tool_ColumnAdded, tableName, columnName), true);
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
        // 応答で名指しする（名前は削除の前の図で DDL が付ける名前。MCP のホストと同じ判定と英語の文）
        var affected = vm.FindRelationshipsUsingColumn(column);
        var ddlNames = affected.Count == 0 ? new Dictionary<Guid, string>() : DdlNames(vm);
        var clearedNames = affected
            .Select(relationship =>
                ToolResponseText.DescribeRelationshipName(
                    relationship.ConstraintName,
                    ddlNames.GetValueOrDefault(relationship.Id)
                )
            )
            .ToList();
        vm.UndoRedo.Execute(
            new UndoRedo.RemoveColumnCommand(
                entity,
                column,
                affected,
                () => vm.ApplyRelationshipColumnRules()
            )
        );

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
    /// 「親 PK 全列の自動ペア化」で解決する（手動作成フローと同じ意味論）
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

        // 多対多は外部キーの列ペアを持たず、グラフ保存の対象にもならないので印を断る（MCP ホストと同じ位置・文）
        var excludeFromGraphSave = GetBool(args, "exclude_from_graph_save") ?? false;

        if (excludeFromGraphSave && relType == RelationshipType.ManyToMany)
        {
            return (Strings.Tool_RelationshipGraphSaveExclusionManyToMany, false);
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
                    DescribeConstraintNames([duplicate], DdlNames(vm))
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
            },
            source,
            target
        );
        vm.UndoRedo.Execute(new UndoRedo.AddRelationshipCommand(vm, rel));

        var added = string.Format(
            Strings.Tool_RelationshipAdded,
            sourceTable,
            targetTable,
            ToolResponseText.DescribeRelationshipName(constraintName, null)
        );
        var note =
            DescribeIncompleteInferredPairs(args, relType, source, target, columnPairs!.Count)
            ?? (isLogical ? null : DescribeNonCandidateKeyColumns(relType, source, columnPairs));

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
    /// （DB に無い一意制約は本物の外部キーの参照先にならない）。論理のリレーションは呼び出し側が対象にしない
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
    /// <remarks>規則は MCP のツールと共有する <see cref="ConstraintNames.ResolveRequestedForeignKey"/>。ここは文言だけを持つ</remarks>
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
    /// <remarks>MCP 側 <c>DocumentErDiagramToolHost.DescribeIncompleteInferredPairs</c> と同じ判定</remarks>
    private static string? DescribeIncompleteInferredPairs(
        JsonElement args,
        RelationshipType relationshipType,
        EntityViewModel source,
        EntityViewModel target,
        int pairCount
    )
    {
        var columnsGiven =
            GetColumnNames(args, "source_columns").Names is not null
            || GetColumnNames(args, "target_columns").Names is not null;
        var keyCount = source.Columns.Count(column => column.IsPrimaryKey);

        if (columnsGiven || relationshipType == RelationshipType.ManyToMany)
        {
            return null;
        }

        if (keyCount == 0)
        {
            return string.Format(Strings.Tool_RelationshipParentHasNoKey, source.TableName);
        }

        return pairCount < keyCount
            ? string.Format(
                Strings.Tool_RelationshipPairsIncomplete,
                pairCount,
                keyCount,
                source.TableName,
                target.TableName
            )
            : null;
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
    /// 無指定で複数一致したときは黙って先頭を消さず、候補の制約名を挙げてエラーにする
    /// </remarks>
    private static (string, bool) RemoveRelationship(JsonElement args, MainViewModel vm)
    {
        var sourceTable = GetString(args, "source_table");
        var targetTable = GetString(args, "target_table");

        if (string.IsNullOrWhiteSpace(sourceTable) || string.IsNullOrWhiteSpace(targetTable))
        {
            return (Strings.Tool_SourceAndTargetTableRequired, false);
        }

        var ddlNames = DdlNames(vm);
        var matches = vm
            .Relationships.Where(r =>
                SchemaNames.AreSame(r.Source.TableName, sourceTable)
                && SchemaNames.AreSame(r.Target.TableName, targetTable)
            )
            .ToList();

        if (matches.Count == 0)
        {
            return (
                string.Format(Strings.Tool_RelationshipNotFound, sourceTable, targetTable),
                false
            );
        }

        var constraintName = GetString(args, "constraint_name");

        if (!string.IsNullOrWhiteSpace(constraintName))
        {
            var byName = matches
                .Where(r => SchemaNames.AreSame(ddlNames.GetValueOrDefault(r.Id), constraintName))
                .ToList();

            if (byName.Count == 0)
            {
                return (
                    string.Format(
                        Strings.Tool_RelationshipConstraintNotFound,
                        sourceTable,
                        targetTable,
                        constraintName,
                        DescribeConstraintNames(matches, ddlNames)
                    ),
                    false
                );
            }

            matches = byName;
        }

        if (matches.Count > 1)
        {
            return (
                string.Format(
                    Strings.Tool_RelationshipAmbiguous,
                    sourceTable,
                    targetTable,
                    DescribeConstraintNames(matches, ddlNames)
                ),
                false
            );
        }

        vm.UndoRedo.Execute(new UndoRedo.RemoveRelationshipCommand(vm, matches[0]));
        return (string.Format(Strings.Tool_RelationshipRemoved, sourceTable, targetTable), true);
    }

    /// <summary>候補リレーションの制約名を列挙する（書き方は <see cref="DescribeName"/>）</summary>
    private static string DescribeConstraintNames(
        IEnumerable<RelationshipViewModel> relationships,
        IReadOnlyDictionary<Guid, string> ddlNames
    ) =>
        string.Join(
            Strings.Tool_ListSeparator,
            relationships.Select(r => DescribeName(r, ddlNames))
        );

    /// <summary>
    /// リレーションの名前を示す（保存された名前はそのまま・名前が無ければ DDL が付ける名前に「既定の名前」を添える・
    /// 外部キーを作らない名前の無い関係は「名前なし」）。MCP のツールと同じ規則
    /// </summary>
    private static string DescribeName(
        RelationshipViewModel relationship,
        IReadOnlyDictionary<Guid, string> ddlNames
    ) =>
        !string.IsNullOrWhiteSpace(relationship.ConstraintName) ? relationship.ConstraintName!
        : ddlNames.TryGetValue(relationship.Id, out var ddlName)
            ? string.Format(Strings.Tool_RelationshipDefaultConstraintName, ddlName)
        : Strings.Tool_RelationshipUnnamedConstraint;

    /// <summary>
    /// リレーションの Id → DDL が付ける名前（名前の無いリレーションを要約に示し、その名前で選べるようにする）
    /// </summary>
    private static IReadOnlyDictionary<Guid, string> DdlNames(MainViewModel vm) =>
        ConstraintNames.ResolveForeignKeyNamesById(
            vm.ToDiagramModel(),
            vm.CurrentIdentifierLimit()
        );

    /// <summary>テーブルの主キーを指定列（指定順）へ置き換える</summary>
    /// <remarks>
    /// 照合キーはテーブルのみ（主キーはテーブルに高々 1 つのため常に全体置換）。膜・順序・NULL 許容の
    /// 正規化規則は <c>MainViewModel.ApplyPrimaryKey</c> が持ち、ファイル実行ホストと意味論を揃える。
    /// 履歴化は専用コマンド（<c>SetPrimaryKeyCommand</c>）が担う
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
    /// 名前・論理の印の片方だけの変更は変更追跡が、両方の変更は <see cref="MainViewModel.ApplyUniqueConstraintNameAndLogical"/> が
    /// 1 履歴で、構成列の差し替えは専用コマンドが履歴化する（名前と構成列を両方変えると 2 履歴）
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
            var logical = isLogical ?? existing.IsLogical;

            // 名前と印の両方が変わるなら 1 履歴にまとめ、片方だけなら代入を変更追跡が 1 履歴で記録する
            if (existing.Name != normalizedName && existing.IsLogical != logical)
            {
                vm.ApplyUniqueConstraintNameAndLogical(existing, normalizedName, logical);
            }
            else
            {
                existing.Name = normalizedName;
                existing.IsLogical = logical;
            }

            // 列集合が同じでも宣言順は指定に合わせる（順序が変わらないなら履歴を積まない）
            if (!existing.ColumnIds.SequenceEqual(columnIds))
            {
                vm.UndoRedo.Execute(
                    new UndoRedo.ChangeUniqueConstraintColumnsCommand(
                        existing,
                        existing.ColumnIds.ToList(),
                        columnIds
                    )
                );
            }

            return (
                string.Format(Strings.Tool_UniqueConstraintUpdated, entity.TableName, columnText),
                true
            );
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
    /// 文言はチャット結果の他の行と同じく resx（表示言語に追従）で解決する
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
    /// 決めたもの（<see cref="UniqueConstraintViewModel.ResolvedName"/>）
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
                    $"    - {constraint.ResolvedName} ({string.Join(", ", columnNames)}){(constraint.IsLogical ? " (logical)" : string.Empty)}"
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
    /// <remarks>列ペアなし（多対多・未割当）や解決できない参照を含む場合は空文字を返す</remarks>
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

    /// <summary>要約テキスト用に外部キー制約名を <c> [名前]</c> 形式で表す（名前も DDL が付ける名前も無ければ空文字）</summary>
    /// <remarks>
    /// 名前を持たない外部キーには DDL が付ける名前を示す（<see cref="DescribeName"/>）。<c>remove_relationship</c> へ渡す
    /// 名前を知る手段は要約しかないため
    /// </remarks>
    private static string DescribeConstraintName(
        RelationshipViewModel relationship,
        IReadOnlyDictionary<Guid, string> ddlNames
    ) =>
        string.IsNullOrWhiteSpace(relationship.ConstraintName)
        && !ddlNames.ContainsKey(relationship.Id)
            ? string.Empty
            : $" [{DescribeName(relationship, ddlNames)}]";
}
