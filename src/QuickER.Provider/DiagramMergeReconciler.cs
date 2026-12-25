using QuickER.CodeGen.CSharp.Queries;
using QuickER.Model;

namespace QuickER.Provider;

/// <summary>
/// DB / Excel の再取込で、取込結果の Guid を現在図へ引き継ぐ「マージ取込」の照合処理
/// </summary>
/// <remarks>
/// <para>
/// 取込結果は毎回新規 Guid を持つため、素朴に置換すると名前付きクエリ（エンティティ・列を Guid 参照）・
/// 手配置レイアウト・Memo が全滅する。本クラスは取込結果のエンティティ・列を現在図とテーブル名・列名で
/// 照合し、一致した要素の Id を現在図の Guid へ書き換える（＝定義内容は取込結果が正・Id だけ現在図へ寄せる）。
/// これにより現在図のクエリ参照・レイアウトが取込後も温存できる。
/// </para>
/// <para>
/// 照合の規則は <see cref="NameLookup{T}"/>：名前が序数一致で双方 1 件ならそれ、無ければ大文字小文字を無視して
/// 双方 1 件ならそれ（MySQL の <c>lower_case_table_names=1</c> のように DB が小文字で返す名前でも引き継げる）。
/// 曖昧な名前（同名・大文字小文字だけ違う名前が複数）は組まず新規扱い。リネームは削除＋新規扱い。
/// 名前の表記は定義内容と同じく取込結果が正（図の <c>Orders</c> は <c>orders</c> になる）。
/// 一致エンティティの Memo は <paramref name="preserveExistingMemo"/> が真のとき現在図の値を温存する
/// （DB には対応物がないため。Excel 定義書は Memo を持つので取込値を正とする）。
/// </para>
/// <para>
/// 一致要素の説明（Description）は常に取込値が正＝現在図の値を無言で上書きする。構造署名
/// （<c>SchemaSignature</c>）は説明・Memo を含まないため、この上書きは「構造同一なら無確認」の
/// ショートカットをすり抜ける。呼び出し側が確認要否を判断できるよう、実際に値が変わる件数を
/// <see cref="DiagramMergeResult.DescriptionOverwriteCount"/> として数えて返す（<c>BrokenQueries</c> と同じ
/// 「失うものを呼び出し側へ知らせる」情報提供）。
/// </para>
/// </remarks>
public static class DiagramMergeReconciler
{
    /// <summary>取込結果の Id を現在図へ寄せ、クエリの生存/壊れを判定してマージ結果を返す</summary>
    /// <param name="current">現在の図（名前付きクエリ込み・スナップショット）</param>
    /// <param name="importedEntities">取込結果のエンティティ（Id・Memo をその場で書き換える）</param>
    /// <param name="importedRelationships">取込結果のリレーション（参照 Id をその場で書き換える）</param>
    /// <param name="preserveExistingMemo">一致エンティティの Memo に現在図の値を温存するか（DB=true / Excel=false）</param>
    /// <param name="database">
    /// 取込元の DB の宣言。DB の取込でなければ <c>null</c>（Excel 定義書と C# リバースは、図だけの印〔論理の制約・グラフ保存と同期の対象に
    /// しない印〕も書いたとおりの表の名前も自分で運ぶので、取込の値をそのまま採る）。DB の取込では、その DB が持てないものを現在図から保つ
    /// </param>
    /// <returns>Id 書換え済みのエンティティ・リレーションと、生存クエリ・壊れクエリの一覧・説明上書き件数</returns>
    public static DiagramMergeResult Reconcile(
        ErDiagram current,
        IReadOnlyList<Entity> importedEntities,
        IReadOnlyList<Relationship> importedRelationships,
        bool preserveExistingMemo,
        SyncDialectCapabilities? database
    )
    {
        // 取込結果 Id → 現在図 Id の対応表（エンティティ・列）と、Memo 温存用の現在図エンティティ参照
        var entityIdMap = new Dictionary<Guid, Guid>();
        var columnIdMap = new Dictionary<Guid, Guid>();
        var matchedCurrentEntities = new Dictionary<Guid, Entity>();

        // 一致要素のうち、説明（および Memo 上書きが有効な経路では Memo）が取込値で実際に変わる件数
        var descriptionOverwriteCount = 0;

        // 名前照合（序数一致を優先し、無ければ大文字小文字を無視して双方で一意なものだけを組む。DB の取込では既定のスキーマを読み替える）
        var entityPairs = DefaultSchemaTables.Match(
            current.Entities,
            importedEntities,
            database?.UnqualifiedTableSchema
        );

        foreach (var (currentEntity, importedEntity) in entityPairs)
        {
            // エンティティ一致: 取込結果の Id を現在図の Guid へ寄せる
            entityIdMap[importedEntity.Id] = currentEntity.Id;
            matchedCurrentEntities[importedEntity.Id] = currentEntity;

            if (database is not null)
            {
                importedEntity.TableName = DefaultSchemaTables.NameInDiagram(
                    currentEntity.TableName,
                    importedEntity.TableName,
                    database.UnqualifiedTableSchema
                );
            }

            // 説明を持てない DB の取込は、説明が無いのでなく知らないだけなので、現在図の説明を保つ
            if (database is { SupportsDescriptions: false })
            {
                importedEntity.Description = currentEntity.Description;
            }

            // 説明（と Memo）が無言で書き換わるエンティティを数える（Id 書換えより前＝現在図の値が残っている間に比較する）
            if (IsEntityTextOverwritten(currentEntity, importedEntity, preserveExistingMemo))
            {
                descriptionOverwriteCount++;
            }

            // 列も同一エンティティ内で同じ規則で照合する
            var columnPairs = NameMatching.Match(
                importedEntity.Columns,
                currentEntity.Columns,
                column => column.Name,
                column => column.Name
            );

            foreach (var (importedColumn, currentColumn) in columnPairs)
            {
                columnIdMap[importedColumn.Id] = currentColumn.Id;

                if (database is { SupportsDescriptions: false })
                {
                    importedColumn.Description = currentColumn.Description;
                }

                // 列の説明も取込値が正のため、実際に変わるものを数える
                if (
                    !string.Equals(
                        currentColumn.Description,
                        importedColumn.Description,
                        StringComparison.Ordinal
                    )
                )
                {
                    descriptionOverwriteCount++;
                }
            }
        }

        // 取込結果のエンティティ・列 Id を書き換える（定義内容はそのまま＝取込結果が正、Id だけ寄せる）
        foreach (var entity in importedEntities)
        {
            var originalId = entity.Id;

            if (entityIdMap.TryGetValue(originalId, out var mappedEntityId))
            {
                entity.Id = mappedEntityId;

                // 一致エンティティの Memo を温存する（DB には対応物がないため）
                if (
                    preserveExistingMemo
                    && matchedCurrentEntities.TryGetValue(originalId, out var currentEntity)
                )
                {
                    entity.Memo = currentEntity.Memo;
                }
            }

            foreach (var column in entity.Columns)
            {
                if (columnIdMap.TryGetValue(column.Id, out var mappedColumnId))
                {
                    column.Id = mappedColumnId;
                }
            }

            // 一意制約は構成列を Guid 参照で持つため、列 Id の書換えに追従させる
            // （追従させないと制約が解決不能になり、DDL・差分から黙って消える）
            foreach (var constraint in entity.UniqueConstraints)
            {
                for (var i = 0; i < constraint.ColumnIds.Count; i++)
                {
                    constraint.ColumnIds[i] = MapId(columnIdMap, constraint.ColumnIds[i]);
                }
            }

            // 主キーの順序も列 Id 参照のため追従させる
            // （追従させないと順序指定が解決不能になり、実効順が黙って列宣言順へ戻る）
            for (var i = 0; i < entity.PrimaryKeyColumnIds.Count; i++)
            {
                entity.PrimaryKeyColumnIds[i] = MapId(columnIdMap, entity.PrimaryKeyColumnIds[i]);
            }
        }

        // リレーションの参照 Id も対応表で追従書き換えする（両端エンティティ・両端列）
        foreach (var relationship in importedRelationships)
        {
            relationship.SourceEntityId = MapId(entityIdMap, relationship.SourceEntityId);
            relationship.TargetEntityId = MapId(entityIdMap, relationship.TargetEntityId);

            // 構成列ペアは両端の列 Id を対応表で置き換える（宣言順は保つ）
            foreach (var pair in relationship.ColumnPairs)
            {
                pair.SourceColumnId = MapId(columnIdMap, pair.SourceColumnId);
                pair.TargetColumnId = MapId(columnIdMap, pair.TargetColumnId);
            }
        }

        // 同じリレーションは現在図の Id を引き継ぐ（名前付きクエリの Include がリレーションの Id で指すため）
        var relationshipIdMap = MapRelationshipIds(current.Relationships, importedRelationships);

        // 論理の制約・多対多・列ペアの無い線・図だけの印は DB に作らないので、DB の取込には現れない。現在図のものを保つ
        // （Excel 定義書と C# リバースは自分で運ぶ・後処理で補うので、取込側をそのまま採る）
        var mergedRelationships = importedRelationships;
        IReadOnlyList<Relationship> droppedRelationships = [];
        IReadOnlyList<Entity> droppedDuplicateTables = [];
        IReadOnlyList<Relationship> retypedRelationships = [];

        if (database is not null)
        {
            KeepGraphSaveExclusions(current, importedRelationships);
            KeepSyncExclusions(current, importedEntities);
            KeepLogicalUniqueConstraints(current, importedEntities);
            KeepUniqueConstraintNames(current, importedEntities);
            KeepForeignKeyNames(current, importedEntities, importedRelationships, database);
            (mergedRelationships, droppedRelationships) = KeepDiagramOnlyRelationships(
                current,
                importedEntities,
                importedRelationships
            );
            KeepLogicalForeignKeyMarks(current, importedEntities, mergedRelationships);
            ResolveOneToOne(importedEntities, importedRelationships);
            droppedDuplicateTables = DroppedDuplicateTables(
                current,
                importedEntities,
                database.UnqualifiedTableSchema
            );
            retypedRelationships = RetypedRelationships(current, mergedRelationships);
        }

        // 現在図のクエリを、マージ後の図で Guid 参照が解決できるかで生存/壊れに振り分ける
        var (surviving, broken) = ClassifyQueries(current.Queries, importedEntities);

        return new DiagramMergeResult
        {
            Entities = importedEntities,
            Relationships = mergedRelationships,
            RelationshipIdMap = relationshipIdMap,
            SurvivingQueries = surviving,
            BrokenQueries = broken,
            DescriptionOverwriteCount = descriptionOverwriteCount,
            DroppedRelationships = droppedRelationships,
            DroppedDuplicateTables = droppedDuplicateTables,
            RetypedRelationships = retypedRelationships,
        };
    }

    /// <summary>一致エンティティの説明（と Memo 上書きが有効なときの Memo）が取込値で変わるかを判定する</summary>
    /// <remarks>
    /// 数える単位は「要素 1 件」。説明と Memo が両方変わっても 1 件として数える（確認文言の
    /// 「テーブル・列 N 件」が要素数を指すため）。<paramref name="preserveExistingMemo"/> が真の経路では
    /// Memo は温存＝上書きが起きないので比較対象から外す。
    /// </remarks>
    private static bool IsEntityTextOverwritten(
        Entity currentEntity,
        Entity importedEntity,
        bool preserveExistingMemo
    )
    {
        if (
            !string.Equals(
                currentEntity.Description,
                importedEntity.Description,
                StringComparison.Ordinal
            )
        )
        {
            return true;
        }

        return !preserveExistingMemo
            && !string.Equals(currentEntity.Memo, importedEntity.Memo, StringComparison.Ordinal);
    }

    /// <summary>現在図のクエリを、マージ後のエンティティに対する Guid 参照解決の可否で生存/壊れへ分類する</summary>
    /// <remarks>
    /// 解決の意味論はコード生成の生成前検証（<c>CollectValidQueries</c>）と揃える：
    /// クエリの <see cref="QueryDefinition.EntityId"/>・射影フィールドの <c>SourceColumnId</c>・並び順の
    /// <c>ColumnId</c> がマージ後のクエリの表の列で、パラメータの <c>SourceColumnId</c> がマージ後の図の
    /// どれかの表の列（<see cref="QueryParameterSources"/>）で解決できれば生存、1 つでも解決できなければ壊れ。
    /// </remarks>
    private static (List<QueryDefinition> Surviving, List<QueryDefinition> Broken) ClassifyQueries(
        IReadOnlyList<QueryDefinition> queries,
        IReadOnlyList<Entity> mergedEntities
    )
    {
        var surviving = new List<QueryDefinition>();
        var broken = new List<QueryDefinition>();

        // マージ後のエンティティ Id → 列 Id 集合（クエリの Guid 参照解決に使う）
        var columnsByEntity = new Dictionary<Guid, HashSet<Guid>>();

        foreach (var entity in mergedEntities)
        {
            columnsByEntity[entity.Id] = entity.Columns.Select(column => column.Id).ToHashSet();
        }

        var parameterSources = QueryParameterSources.Of(mergedEntities);

        foreach (var query in queries)
        {
            if (IsQueryResolvable(query, columnsByEntity, parameterSources))
            {
                surviving.Add(query);
            }
            else
            {
                broken.Add(query);
            }
        }

        return (surviving, broken);
    }

    /// <summary>クエリの全 Guid 参照（エンティティ・列）がマージ後の図で解決できるかを判定する</summary>
    private static bool IsQueryResolvable(
        QueryDefinition query,
        IReadOnlyDictionary<Guid, HashSet<Guid>> columnsByEntity,
        QueryParameterSources parameterSources
    )
    {
        if (!columnsByEntity.TryGetValue(query.EntityId, out var columnIds))
        {
            return false;
        }

        foreach (var parameter in query.Parameters)
        {
            if (!parameterSources.Resolves(parameter))
            {
                return false;
            }
        }

        foreach (var field in query.Fields)
        {
            if (field.SourceColumnId is { } fieldColumnId && !columnIds.Contains(fieldColumnId))
            {
                return false;
            }
        }

        foreach (var ordering in query.OrderBy)
        {
            if (!columnIds.Contains(ordering.ColumnId))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>現在図の論理の一意制約を、Id を寄せた取込側の同じ表へ写す（同じ列の並びの取込の一意制約は論理にする）</summary>
    /// <remarks>
    /// <para>
    /// 取込側に同じ列の並び（列 Id）の一意制約があれば、それを論理にする（差分は論理の一意制約と同じ列の DB の制約を
    /// 消さないので、DB に残った制約が取込に現れる）。無ければ現在図の論理の一意制約の複製を足す。
    /// </para>
    /// <para>
    /// 取込側に無い表の制約と、構成列のどれかが取込側に無い制約は落とす（取込が消した表・列を指す制約を残さない）。
    /// </para>
    /// </remarks>
    private static void KeepLogicalUniqueConstraints(
        ErDiagram current,
        IReadOnlyList<Entity> importedEntities
    )
    {
        var importedById = new Dictionary<Guid, Entity>();

        foreach (var entity in importedEntities)
        {
            importedById.TryAdd(entity.Id, entity);
        }

        foreach (var currentEntity in current.Entities)
        {
            if (!importedById.TryGetValue(currentEntity.Id, out var importedEntity))
            {
                continue;
            }

            var columnIds = importedEntity.Columns.Select(column => column.Id).ToHashSet();

            foreach (var logical in currentEntity.UniqueConstraints.Where(u => u.IsLogical))
            {
                var same = importedEntity.UniqueConstraints.FirstOrDefault(u =>
                    !u.IsLogical && u.ColumnIds.SequenceEqual(logical.ColumnIds)
                );

                if (same is not null)
                {
                    same.IsLogical = true;
                    continue;
                }

                if (logical.ColumnIds.Count > 0 && logical.ColumnIds.All(columnIds.Contains))
                {
                    importedEntity.UniqueConstraints.Add(logical.Clone(preserveId: true));
                }
            }
        }
    }

    /// <summary>名前の無い取込の一意制約に、同じ列の並びの現在図の一意制約の名前を付ける（一意制約の名前を返さない DB のため）</summary>
    /// <remarks>同じ列の並びの一意制約が複数あれば、並びの順に 1 つずつ使う（同じ名前を 2 つに付けない）。</remarks>
    private static void KeepUniqueConstraintNames(
        ErDiagram current,
        IReadOnlyList<Entity> importedEntities
    )
    {
        var currentById = CurrentById(current);

        foreach (var imported in importedEntities)
        {
            if (!currentById.TryGetValue(imported.Id, out var currentEntity))
            {
                continue;
            }

            var named = currentEntity
                .UniqueConstraints.Where(u => !u.IsLogical && !string.IsNullOrWhiteSpace(u.Name))
                .ToList();

            foreach (
                var constraint in imported.UniqueConstraints.Where(u =>
                    !u.IsLogical && string.IsNullOrWhiteSpace(u.Name)
                )
            )
            {
                var same = named.Find(u => u.ColumnIds.SequenceEqual(constraint.ColumnIds));

                if (same is not null)
                {
                    constraint.Name = same.Name;
                    named.Remove(same);
                }
            }
        }
    }

    /// <summary>外部キーの名前を返さない DB の取込で、Id を引き継いだリレーションに現在図の名前を付ける</summary>
    /// <remarks>
    /// その方言の取込が付けた名前は DB の名前でなく組み立てた名前なので、利用者が付けた名前と重なれば組み立てた側を付け直す
    /// （重なったままだと、DDL の生成が同じ名前の制約として断る）。
    /// </remarks>
    private static void KeepForeignKeyNames(
        ErDiagram current,
        IReadOnlyList<Entity> importedEntities,
        IReadOnlyList<Relationship> importedRelationships,
        SyncDialectCapabilities database
    )
    {
        if (database.PersistsForeignKeyConstraintNames)
        {
            return;
        }

        var names = new Dictionary<Guid, string>();

        foreach (var relationship in current.Relationships)
        {
            if (!string.IsNullOrWhiteSpace(relationship.ConstraintName))
            {
                names.TryAdd(relationship.Id, relationship.ConstraintName);
            }
        }

        var kept = importedRelationships.Where(r => names.ContainsKey(r.Id)).ToList();

        foreach (var relationship in kept)
        {
            relationship.ConstraintName = names[relationship.Id];
        }

        var keptNames = kept.Select(r => r.ConstraintName!).ToHashSet(SchemaNames.Comparer);

        foreach (
            var relationship in importedRelationships.Where(r =>
                !names.ContainsKey(r.Id) && r.ConstraintName is { } name && keptNames.Contains(name)
            )
        )
        {
            relationship.ConstraintName = null;
        }

        ConstraintNames.NameUnnamedForeignKeys(
            importedEntities,
            importedRelationships,
            database.IdentifierLengthLimit
        );
    }

    /// <summary>
    /// DB に作らない現在図の線（論理のリレーション・多対多・列ペアの無い線）を取込側へ保ち、保った後の並びと、保てなかった線を返す
    /// </summary>
    /// <remarks>
    /// <para>
    /// 論理のリレーションと同じ列の外部キーが DB に残っていれば（<see cref="MapRelationshipIds"/> が Id を引き継いだ取込のリレーション）、
    /// それを論理にする。引き継がれなかった線は、複製を現在図の並びで末尾に足す。
    /// </para>
    /// <para>
    /// 列ペアの無い線は、同じ親子の外部キーが取込に新しく現れていれば足さない（まだ列を決めていなかった線が、DB で外部キーになった形。
    /// 足すと線が 2 本になる）。現在図に前からある外部キーは別の線なので、隣にあっても残す。
    /// </para>
    /// <para>両端の表か列ペアの列のどれかが取込側に無い線は落とす（取込が消した表・列を指すリレーションを残さない）。</para>
    /// </remarks>
    private static (
        IReadOnlyList<Relationship> Merged,
        IReadOnlyList<Relationship> Dropped
    ) KeepDiagramOnlyRelationships(
        ErDiagram current,
        IReadOnlyList<Entity> importedEntities,
        IReadOnlyList<Relationship> importedRelationships
    )
    {
        var diagramOnly = current
            .Relationships.Where(r =>
                r.IsLogical || r.Type == RelationshipType.ManyToMany || r.ColumnPairs.Count == 0
            )
            .ToList();

        if (diagramOnly.Count == 0)
        {
            return (importedRelationships, []);
        }

        var logicalIds = diagramOnly.Where(r => r.IsLogical).Select(r => r.Id).ToHashSet();
        var currentIds = current.Relationships.Select(r => r.Id).ToHashSet();
        var importedIds = new HashSet<Guid>();
        var newForeignKeys = new HashSet<(Guid Parent, Guid Child)>();

        foreach (var imported in importedRelationships)
        {
            importedIds.Add(imported.Id);

            if (logicalIds.Contains(imported.Id))
            {
                imported.IsLogical = true;
            }

            if (!currentIds.Contains(imported.Id))
            {
                newForeignKeys.Add((imported.SourceEntityId, imported.TargetEntityId));
            }
        }

        var columnsByEntity = new Dictionary<Guid, HashSet<Guid>>();

        foreach (var entity in importedEntities)
        {
            columnsByEntity.TryAdd(
                entity.Id,
                entity.Columns.Select(column => column.Id).ToHashSet()
            );
        }

        var merged = importedRelationships.ToList();
        var dropped = new List<Relationship>();

        foreach (var line in diagramOnly.Where(r => !importedIds.Contains(r.Id)))
        {
            if (
                !columnsByEntity.TryGetValue(line.SourceEntityId, out var sourceColumns)
                || !columnsByEntity.TryGetValue(line.TargetEntityId, out var targetColumns)
                || !line.ColumnPairs.All(pair =>
                    sourceColumns.Contains(pair.SourceColumnId)
                    && targetColumns.Contains(pair.TargetColumnId)
                )
            )
            {
                dropped.Add(line);
                continue;
            }

            var becameForeignKey =
                !line.IsLogical
                && line.Type != RelationshipType.ManyToMany
                && newForeignKeys.Contains((line.SourceEntityId, line.TargetEntityId));

            if (!becameForeignKey)
            {
                merged.Add(CopyRelationship(line));
            }
        }

        return (merged, dropped);
    }

    /// <summary>論理のリレーションの子の列に、現在図の外部キーの印を付ける（印は DB の外部キーの列にだけ取込が付ける）</summary>
    private static void KeepLogicalForeignKeyMarks(
        ErDiagram current,
        IReadOnlyList<Entity> importedEntities,
        IReadOnlyList<Relationship> mergedRelationships
    )
    {
        var marked = current
            .Entities.SelectMany(entity => entity.Columns)
            .Where(column => column.IsForeignKey)
            .Select(column => column.Id)
            .ToHashSet();
        marked.IntersectWith(
            mergedRelationships
                .Where(relationship => relationship.IsLogical)
                .SelectMany(relationship => relationship.ColumnPairs)
                .Select(pair => pair.TargetColumnId)
        );

        foreach (
            var column in importedEntities
                .SelectMany(entity => entity.Columns)
                .Where(column => marked.Contains(column.Id))
        )
        {
            column.IsForeignKey = true;
        }
    }

    /// <summary>取込の 1 対多のうち、保った論理の一意制約で子の列が一意になるものを 1 対 1 にする</summary>
    /// <remarks>
    /// 取込は DB にあるキーだけで種類を決めるので（<c>ForeignKeyRelationshipBuilder</c>）、図の論理の一意制約を根拠にした 1 対 1 は
    /// 1 対多で返る。判定は取込と同じ <see cref="Entity.IsCandidateKey"/> で、論理の一意制約を保った後に当てる。
    /// </remarks>
    private static void ResolveOneToOne(
        IReadOnlyList<Entity> importedEntities,
        IReadOnlyList<Relationship> importedRelationships
    )
    {
        var importedById = new Dictionary<Guid, Entity>();

        foreach (var entity in importedEntities)
        {
            importedById.TryAdd(entity.Id, entity);
        }

        foreach (
            var relationship in importedRelationships.Where(r =>
                r.Type == RelationshipType.OneToMany
            )
        )
        {
            if (
                importedById.TryGetValue(relationship.TargetEntityId, out var child)
                && child.IsCandidateKey(
                    relationship.ColumnPairs.Select(pair => pair.TargetColumnId).ToList()
                )
            )
            {
                relationship.Type = RelationshipType.OneToOne;
            }
        }
    }

    /// <summary>現在図の表のうち、同じ DB の表を指す別の名前の表が残ったために消えるもの</summary>
    private static List<Entity> DroppedDuplicateTables(
        ErDiagram current,
        IReadOnlyList<Entity> importedEntities,
        string? defaultSchema
    )
    {
        if (defaultSchema is null)
        {
            return [];
        }

        var remainingIds = importedEntities.Select(entity => entity.Id).ToHashSet();
        var remainingTables = importedEntities
            .Select(entity =>
                DefaultSchemaTables.WithoutDefaultSchema(entity.TableName, defaultSchema)
            )
            .ToHashSet(SchemaNames.Comparer);

        return current
            .Entities.Where(entity =>
                !remainingIds.Contains(entity.Id)
                && remainingTables.Contains(
                    DefaultSchemaTables.WithoutDefaultSchema(entity.TableName, defaultSchema)
                )
            )
            .ToList();
    }

    /// <summary>種類が 1 対 1 と 1 対多の間で変わる現在図の線（同じ Id の線どうしを比べる）</summary>
    private static List<Relationship> RetypedRelationships(
        ErDiagram current,
        IReadOnlyList<Relationship> mergedRelationships
    )
    {
        var typeById = new Dictionary<Guid, RelationshipType>();

        foreach (var merged in mergedRelationships)
        {
            typeById.TryAdd(merged.Id, merged.Type);
        }

        return current
            .Relationships.Where(relationship =>
                typeById.TryGetValue(relationship.Id, out var type) && type != relationship.Type
            )
            .ToList();
    }

    private static Dictionary<Guid, Entity> CurrentById(ErDiagram current)
    {
        var byId = new Dictionary<Guid, Entity>();

        foreach (var entity in current.Entities)
        {
            byId.TryAdd(entity.Id, entity);
        }

        return byId;
    }

    /// <summary>リレーションの複製（同じ Id・列ペアは複製）</summary>
    private static Relationship CopyRelationship(Relationship relationship) =>
        new()
        {
            Id = relationship.Id,
            SourceEntityId = relationship.SourceEntityId,
            TargetEntityId = relationship.TargetEntityId,
            Type = relationship.Type,
            ColumnPairs = relationship.ColumnPairs.Select(pair => pair.Clone()).ToList(),
            ConstraintName = relationship.ConstraintName,
            OnDelete = relationship.OnDelete,
            OnUpdate = relationship.OnUpdate,
            IsLogical = relationship.IsLogical,
            ExcludeFromGraphSave = relationship.ExcludeFromGraphSave,
        };

    /// <summary>
    /// 現在図のグラフ保存の対象にしない印を、Id を引き継いだ取込のリレーションに付ける
    /// </summary>
    /// <remarks>
    /// <para>
    /// 印は DB に現れない（DB 取込は印を運ばない）ので、取り込み直すたびに
    /// 印が消えないよう、同じリレーション（<see cref="MapRelationshipIds"/> が現在図の Id へ寄せた取込のリレーション）へ
    /// 現在図の印を写す。足し戻した複製は <see cref="CopyRelationship"/> が印を写す。
    /// </para>
    /// <para>
    /// 現在図に印の無いリレーションには触らない（取込が印を運ばないので、取込の側は常に偽）。
    /// </para>
    /// </remarks>
    private static void KeepGraphSaveExclusions(
        ErDiagram current,
        IReadOnlyList<Relationship> importedRelationships
    )
    {
        var excludedIds = current
            .Relationships.Where(r => r.ExcludeFromGraphSave)
            .Select(r => r.Id)
            .ToHashSet();

        if (excludedIds.Count == 0)
        {
            return;
        }

        foreach (var imported in importedRelationships)
        {
            if (excludedIds.Contains(imported.Id))
            {
                imported.ExcludeFromGraphSave = true;
            }
        }
    }

    /// <summary>現在図の同期の対象にしない印を、Id を引き継いだ取込のテーブルに付ける</summary>
    /// <remarks>
    /// <para>
    /// 印は DB に現れない（DB 取込は印を運ばない）ので、取り込み直すたびに印が消えないよう、
    /// 同じテーブル（名前の照合で現在図の Id へ寄せた取込のテーブル）へ現在図の印を写す。
    /// </para>
    /// <para>
    /// 現在図に印の無いテーブルには触らない（取込が印を運ばないので、取込の側は常に偽）。
    /// </para>
    /// </remarks>
    private static void KeepSyncExclusions(
        ErDiagram current,
        IReadOnlyList<Entity> importedEntities
    )
    {
        var excludedIds = current
            .Entities.Where(entity => entity.ExcludeFromSync)
            .Select(entity => entity.Id)
            .ToHashSet();

        foreach (var imported in importedEntities)
        {
            if (excludedIds.Contains(imported.Id))
            {
                imported.ExcludeFromSync = true;
            }
        }
    }

    /// <summary>
    /// 取込結果のリレーションのうち、現在図の同じリレーションに当たるものの Id を現在図の Id へ書き換え、
    /// 書き換えた対応（取込の Id → 現在図の Id）を返す
    /// </summary>
    /// <remarks>
    /// <para>
    /// 同じリレーションとみなす規則は <see cref="RelationshipSignature"/> の 1 か所：表・列の Id を寄せた後の
    /// 親と子の表が同じで、列ペアの集合（親の列 Id・子の列 Id の組。並びは見ない）が同じ。種類（1 対 1・1 対多）は
    /// 比べない（同じ列で種類だけ変えたリレーションは同じものとして Id を保つ）。
    /// </para>
    /// <para>
    /// 多対多と列ペアの空のリレーションは候補にしない（C# リバースは列を解けないと空の列ペアを作り、現在図の
    /// 多対多と空の集合どうしで一致して、同じ Id が 2 つになる）。同じ署名の現在図のリレーションがちょうど 1 本、かつ
    /// 同じ署名の取込のリレーションもちょうど 1 本のときだけ寄せる。どちらかが 2 本以上なら寄せない
    /// （推測で 1 本を選ばない。寄せなかったリレーションを指す Include は生成の警告で外れる）。
    /// </para>
    /// </remarks>
    private static Dictionary<Guid, Guid> MapRelationshipIds(
        IReadOnlyList<Relationship> currentRelationships,
        IReadOnlyList<Relationship> importedRelationships
    )
    {
        var map = new Dictionary<Guid, Guid>();
        var currentBySignature = currentRelationships
            .Select(relationship =>
                (Relationship: relationship, Signature: RelationshipSignature(relationship))
            )
            .Where(item => item.Signature is not null)
            .GroupBy(item => item.Signature!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
        var importedBySignature = importedRelationships
            .Select(relationship =>
                (Relationship: relationship, Signature: RelationshipSignature(relationship))
            )
            .Where(item => item.Signature is not null)
            .GroupBy(item => item.Signature!, StringComparer.Ordinal);

        foreach (var imported in importedBySignature)
        {
            // 同じ署名がどちらの側にもちょうど 1 本のときだけ寄せる（out の変数を if の後ろで使わない＝変異テストの規則）
            var currents = currentBySignature.GetValueOrDefault(imported.Key);

            if (imported.Count() != 1 || currents is not { Count: 1 })
            {
                continue;
            }

            var relationship = imported.Single().Relationship;
            map[relationship.Id] = currents[0].Relationship.Id;
            relationship.Id = currents[0].Relationship.Id;
        }

        return map;
    }

    /// <summary>
    /// リレーションの同一性の署名（親と子の表の Id と、列ペアの集合）。多対多と列ペアの空のリレーションは null（候補にしない）
    /// </summary>
    private static string? RelationshipSignature(Relationship relationship)
    {
        if (relationship.Type == RelationshipType.ManyToMany || relationship.ColumnPairs.Count == 0)
        {
            return null;
        }

        var pairs = relationship
            .ColumnPairs.Select(pair => $"{pair.SourceColumnId:N}>{pair.TargetColumnId:N}")
            .Order(StringComparer.Ordinal);

        return $"{relationship.SourceEntityId:N}>{relationship.TargetEntityId:N}|{string.Join(",", pairs)}";
    }

    /// <summary>対応表で Guid を写す（対応がなければそのまま＝新規要素）</summary>
    private static Guid MapId(IReadOnlyDictionary<Guid, Guid> map, Guid id) =>
        map.TryGetValue(id, out var mapped) ? mapped : id;
}

/// <summary>マージ取込の結果（Id 書換え済みのスキーマと、クエリの生存/壊れ振り分け）</summary>
public sealed class DiagramMergeResult
{
    /// <summary>Id を現在図へ寄せた取込結果のエンティティ</summary>
    public required IReadOnlyList<Entity> Entities { get; init; }

    /// <summary>参照 Id を現在図へ寄せた取込結果のリレーション</summary>
    public required IReadOnlyList<Relationship> Relationships { get; init; }

    /// <summary>現在図の同じリレーションの Id へ寄せた取込のリレーションの対応（取込の Id → 寄せた Id）</summary>
    /// <remarks>
    /// 取込の Id で引く付随の情報（C# リバースの関係のメタデータ）は、この対応で鍵を付け直してから使う
    /// （<see cref="Relationships"/> の Id はもう寄せた後の値）。
    /// </remarks>
    public required IReadOnlyDictionary<Guid, Guid> RelationshipIdMap { get; init; }

    /// <summary>マージ後の図で Guid 参照がすべて解決できた（＝温存する）クエリ定義</summary>
    public required IReadOnlyList<QueryDefinition> SurvivingQueries { get; init; }

    /// <summary>Guid 参照が解決できなくなった（＝取込時に削除される）クエリ定義</summary>
    public required IReadOnlyList<QueryDefinition> BrokenQueries { get; init; }

    /// <summary>説明（Memo 上書きが有効な経路では Memo も）が取込値で実際に書き換わる一致要素の件数</summary>
    /// <remarks>
    /// 単位はテーブル・列を合わせた「要素数」（1 要素で説明と Memo が両方変わっても 1 件）。
    /// 構造署名はこれらを見ないため、呼び出し側は「構造同一かつ本件数 0」を無確認続行の条件にする。
    /// </remarks>
    public required int DescriptionOverwriteCount { get; init; }

    /// <summary>現在図にあり、DB の取込の後に残せなかった線（多対多・列ペアの無い線・論理のリレーション。現在図のインスタンス）</summary>
    /// <remarks>
    /// 両端の表か列が DB から消えた線だけ。DB の外部キーは DB が決めるので数えない。同じ親子の外部キーが新しくできて代わった
    /// 列ペアの無い線も、失われていないので数えない。DB の取込でなければ空。
    /// </remarks>
    public required IReadOnlyList<Relationship> DroppedRelationships { get; init; }

    /// <summary>同じ DB の表を指す別の名前の表が残ったために、図から消える表（<c>dbo.Orders</c> と <c>Orders</c> の片方。現在図のインスタンス）</summary>
    /// <remarks>DB から消えた表は DB が決めるので数えない。DB の取込でなければ空。</remarks>
    public required IReadOnlyList<Entity> DroppedDuplicateTables { get; init; }

    /// <summary>種類（1 対 1・1 対多）が DB のキーに合わせて変わる線（現在図のインスタンス）。DB の取込でなければ空</summary>
    public required IReadOnlyList<Relationship> RetypedRelationships { get; init; }
}
