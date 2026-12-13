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
    /// <param name="importCarriesDiagramOnlyFlags">
    /// 取込側が図だけの印（論理の制約の印 <see cref="Relationship.IsLogical"/>・<see cref="UniqueConstraint.IsLogical"/> と、
    /// グラフ保存の対象にしない印 <see cref="Relationship.ExcludeFromGraphSave"/>）を運ぶか
    /// （Excel 定義書と C# リバース=true。DB=false＝現在図の印を保つ）
    /// </param>
    /// <param name="importCarriesSyncExclusion">
    /// 取込側がテーブルの同期の対象にしない印（<see cref="Entity.ExcludeFromSync"/>）を運ぶか
    /// （Excel 定義書=true。DB と C# リバース=false＝現在図の印を保つ）。
    /// 既定を false にするのは、引数を渡し忘れた取込が現在図の印を保つ側に倒れるため（true の既定は、印を運ばない取込の
    /// 偽の印で現在図の印を黙って外す）。図だけの印の引数（<paramref name="importCarriesDiagramOnlyFlags"/>）と分けるのは、
    /// C# リバースが論理の制約・グラフ保存の印を運ぶ一方で、同期の印を運ばないため
    /// </param>
    /// <returns>Id 書換え済みのエンティティ・リレーションと、生存クエリ・壊れクエリの一覧・説明上書き件数</returns>
    public static DiagramMergeResult Reconcile(
        ErDiagram current,
        IReadOnlyList<Entity> importedEntities,
        IReadOnlyList<Relationship> importedRelationships,
        bool preserveExistingMemo,
        bool importCarriesDiagramOnlyFlags = false,
        bool importCarriesSyncExclusion = false
    )
    {
        // 取込結果 Id → 現在図 Id の対応表（エンティティ・列）と、Memo 温存用の現在図エンティティ参照
        var entityIdMap = new Dictionary<Guid, Guid>();
        var columnIdMap = new Dictionary<Guid, Guid>();
        var matchedCurrentEntities = new Dictionary<Guid, Entity>();

        // 一致要素のうち、説明（および Memo 上書きが有効な経路では Memo）が取込値で実際に変わる件数
        var descriptionOverwriteCount = 0;

        // 名前照合（序数一致を優先し、無ければ大文字小文字を無視して双方で一意なものだけを組む）
        var entityPairs = NameMatching.Match(
            importedEntities,
            current.Entities,
            entity => entity.TableName,
            entity => entity.TableName
        );

        foreach (var (importedEntity, currentEntity) in entityPairs)
        {
            // エンティティ一致: 取込結果の Id を現在図の Guid へ寄せる
            entityIdMap[importedEntity.Id] = currentEntity.Id;
            matchedCurrentEntities[importedEntity.Id] = currentEntity;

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

        // 論理の制約は DB に作らないので、DB の取込には現れない。現在図の論理の制約を保つ。
        // グラフ保存の対象にしない印も DB は運ばないので、現在図の印を保つ
        // （Excel 定義書と C# リバースは両方の印を書くので、取込側の印をそのまま採る）
        var mergedRelationships = importedRelationships;

        if (!importCarriesDiagramOnlyFlags)
        {
            KeepGraphSaveExclusions(current, importedRelationships);
            KeepLogicalUniqueConstraints(current, importedEntities);
            mergedRelationships = KeepLogicalRelationships(
                current,
                importedEntities,
                importedRelationships
            );
        }

        // 同期の対象にしない印も DB は運ばないので、現在図の印を保つ（Excel 定義書だけが印を運ぶ）
        if (!importCarriesSyncExclusion)
        {
            KeepSyncExclusions(current, importedEntities);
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
    /// 取込側に無い表の制約と、構成列のどれかが取込側に無い制約は落とす（取込が消した表・列を指す制約を残さない）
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

    /// <summary>
    /// 現在図の論理のリレーションを取込側へ保ち、保った後のリレーションの並びを返す（論理が無ければ取込の並びのまま）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 同じリレーションの判定は Id の引き継ぎ（<see cref="MapRelationshipIds"/>）と同じ規則で、現在図の論理の
    /// リレーションの Id を引き継いだ取込のリレーションを論理にする（DB に同じ列の外部キーが残っていた形）。
    /// 引き継がれなかった論理のリレーションは、複製を末尾に足す。
    /// </para>
    /// <para>
    /// 両端の表か列ペアの列のどれかが取込側に無いリレーションは落とす（取込が消した表・列を指すリレーションを残さない）
    /// </para>
    /// </remarks>
    private static IReadOnlyList<Relationship> KeepLogicalRelationships(
        ErDiagram current,
        IReadOnlyList<Entity> importedEntities,
        IReadOnlyList<Relationship> importedRelationships
    )
    {
        var logicalRelationships = current.Relationships.Where(r => r.IsLogical).ToList();

        if (logicalRelationships.Count == 0)
        {
            return importedRelationships;
        }

        var logicalIds = logicalRelationships.Select(r => r.Id).ToHashSet();
        var importedIds = new HashSet<Guid>();

        foreach (var imported in importedRelationships)
        {
            importedIds.Add(imported.Id);

            if (logicalIds.Contains(imported.Id))
            {
                imported.IsLogical = true;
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

        foreach (var logical in logicalRelationships)
        {
            if (
                !importedIds.Contains(logical.Id)
                && columnsByEntity.TryGetValue(logical.SourceEntityId, out var sourceColumns)
                && columnsByEntity.TryGetValue(logical.TargetEntityId, out var targetColumns)
                && logical.ColumnPairs.All(pair =>
                    sourceColumns.Contains(pair.SourceColumnId)
                    && targetColumns.Contains(pair.TargetColumnId)
                )
            )
            {
                merged.Add(CopyRelationship(logical));
            }
        }

        return merged;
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
    /// 現在図の印を写す。論理のリレーションの足し戻しで足した複製は <see cref="CopyRelationship"/> が印を写す。
    /// </para>
    /// <para>
    /// 現在図に印の無いリレーションには触らない（取込が印を運ばないので、取込の側は常に偽）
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
}
