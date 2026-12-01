using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.CodeReverse.CSharp;

/// <summary>
/// コード取込（GUI マージ）専用の後処理。コードが語っていない情報を現在図から温存する。
/// </summary>
/// <remarks>
/// <para>
/// リバース解析結果は方言中立で、多対多リレーションを持たない（コード生成が出力しないため）。
/// 外部キーメタデータ（<c>OnDelete</c> / <c>OnUpdate</c> / <c>ConstraintName</c>）は
/// <c>[NavigationReference]</c> の名前付き引数として往復するようになったが、既定値のときは冗長を避けて
/// 出力されず、旧バージョンで生成したコードには引数自体が存在しない。
/// <see cref="DiagramMergeReconciler"/> による Guid 引継の後に本後処理を挟み:
/// </para>
/// <list type="bullet">
///   <item>(a) 端点 4 つ組（両端テーブル名・列名）が一致するリレーションについて、
///     <b>コードが指定していなかったフィールドだけ</b> 現在図の値で補完する（fallback 専用＝指定があればコードが勝つ）</item>
///   <item>(b) 現在図の多対多リレーションは、両端エンティティが（Guid 引継で）生存していれば結果へ追加温存する</item>
///   <item>(c) 最後に、名前の無い外部キーの既定名が重なる関係へ一意な名前を付ける
///     （<see cref="ConstraintNames.NameUnnamedForeignKeys"/>。補完の後に行う＝補完で入った名前を先取りしない）</item>
/// </list>
/// <para>
/// コードで消えた通常（多対多以外）のリレーションは追加しない（＝図からも消える）。
/// UNIQUE 制約は <c>[UniqueConstraint]</c> でコードが完全に語れる（属性なし＝制約なし）ため温存対象外＝コードが正本。
/// </para>
/// <para>
/// 主キーの順序は別の入口 <see cref="ApplyPrimaryKeyOrder"/> が同じ「コードが指定していなければ現在図で補完する」
/// 形で温存する（<c>[DbTableMeta]</c> の <c>PrimaryKeyOrder</c> は食い違うときだけ出るため、属性が無いことは
/// 「宣言順」とも「古い生成コードで書けなかった」とも読める）。
/// </para>
/// <para>
/// 主キーの採番の印は <see cref="ApplyPrimaryKeyIdentityMarks"/> が現在図から引き継ぐ（生成コードは主キーの列に
/// <c>[IdentityColumn]</c> を刻まないため、コードからは読めない）。
/// </para>
/// <para>
/// 列の型の大小の綴りは <see cref="ApplyTypeSpellings"/> が現在図から引き継ぐ（コードは大小だけ違う綴りを刻まないため）。
/// </para>
/// </remarks>
public static class ReverseMergePostProcessor
{
    /// <summary>マージ後のリレーションへ、現在図由来の参照アクション・制約名・多対多を反映した一覧を返す</summary>
    /// <param name="current">コード取込前の現在図（多対多・未指定フィールドの供給元）</param>
    /// <param name="merged">
    /// Guid 引継済みのマージ結果（エンティティ・コード由来のリレーションは現在図の Id を引き継いでいる。
    /// リレーションの Id の対応 <see cref="DiagramMergeResult.RelationshipIdMap"/> でメタデータの鍵を付け直す）
    /// </param>
    /// <param name="codeMetadata">
    /// コードが明示していた外部キーメタデータの索引（<see cref="CodeReverseResult.RelationshipMetadata"/>。鍵は解析が
    /// 付けたリレーションの Id。<c>null</c> または未登録のリレーションは「全フィールド未指定」＝全項目を現在図から補完する）
    /// </param>
    /// <returns>未指定フィールドを補完し、生存する多対多を追加した最終リレーション一覧</returns>
    /// <remarks>
    /// マージ結果を丸ごと受けるのは、Id の対応を渡し忘れる呼び出しを作らないため（マージはリレーションの Id を
    /// 現在図の Id へ寄せるので、解析の Id のままのメタデータでは引けず、コードが指定した値が現在図の値で上書きされる）。
    /// </remarks>
    public static List<Relationship> Apply(
        ErDiagram current,
        DiagramMergeResult merged,
        IReadOnlyDictionary<Guid, ReverseRelationshipMetadata>? codeMetadata = null
    )
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(merged);

        var mergedEntities = merged.Entities;
        var mergedRelationships = merged.Relationships;

        // メタデータの鍵を、マージが寄せたリレーションの Id へ付け直す（寄せなかったリレーションは解析の Id のまま）
        if (codeMetadata is not null && merged.RelationshipIdMap.Count > 0)
        {
            codeMetadata = codeMetadata.ToDictionary(
                pair =>
                    merged.RelationshipIdMap.TryGetValue(pair.Key, out var mapped)
                        ? mapped
                        : pair.Key,
                pair => pair.Value
            );
        }

        // マージ結果・現在図それぞれの「エンティティ Id → (列 Id → 列名)」索引（端点 4 つ組の解決に使う）
        var mergedNames = BuildNameLookup(mergedEntities);
        var currentNames = BuildNameLookup(current.Entities);

        // 現在図リレーションを端点 4 つ組で引ける索引にする（参照アクション・制約名の供給元）
        var currentByEndpoints = new Dictionary<RelationshipEndpoints, Relationship>();

        foreach (var relationship in current.Relationships)
        {
            // 多対多は列ペアを持たないため端点キーが (Source, null, Target, null) へ退化し、同じ 2 エンティティ間の
            // 通常リレーション（列ペアを解決できず同じく退化したもの）と衝突する。衝突すると退化した 1 対多が
            // 多対多の制約名・参照アクションを継承し、そのうえで (b) が多対多も追加する＝同じ制約名が 2 本出る。
            // 多対多は (b) で丸ごと温存するので、補完の供給元としては索引へ入れない。
            if (relationship.Type == RelationshipType.ManyToMany)
            {
                continue;
            }

            var endpoints = ResolveEndpoints(relationship, currentNames);

            if (endpoints is { } key)
            {
                // 同一端点が複数ある場合は最初の 1 件を採用する（曖昧さは実用上まれ）
                currentByEndpoints.TryAdd(key, relationship);
            }
        }

        var result = new List<Relationship>(mergedRelationships.Count);

        // (a) コード由来リレーションの「未指定」フィールドだけ、端点一致する現在図リレーションの値で補完する
        foreach (var relationship in mergedRelationships)
        {
            var endpoints = ResolveEndpoints(relationship, mergedNames);

            if (endpoints is { } key && currentByEndpoints.TryGetValue(key, out var existing))
            {
                var specified =
                    codeMetadata is not null
                    && codeMetadata.TryGetValue(relationship.Id, out var metadata)
                        ? metadata
                        : null;

                if (specified?.OnDelete is null)
                {
                    relationship.OnDelete = existing.OnDelete;
                }

                if (specified?.OnUpdate is null)
                {
                    relationship.OnUpdate = existing.OnUpdate;
                }

                if (specified?.ConstraintName is null)
                {
                    relationship.ConstraintName = existing.ConstraintName;
                }
            }

            result.Add(relationship);
        }

        // (b) 現在図の多対多は、両端エンティティが生存していれば温存して追加する
        var survivingEntityIds = mergedEntities.Select(entity => entity.Id).ToHashSet();

        foreach (var relationship in current.Relationships)
        {
            if (
                relationship.Type == RelationshipType.ManyToMany
                && survivingEntityIds.Contains(relationship.SourceEntityId)
                && survivingEntityIds.Contains(relationship.TargetEntityId)
            )
            {
                result.Add(relationship);
            }
        }

        // (c) 補完の後で、名前の無い外部キーの既定名の重なりを解く。解析時にも同じ処理を通しているが、(a) は
        // 「コードが名前を指定していない」関係の名前を現在図の値で上書きするため、現在図の名前が null なら
        // 解析時に付けた名前は null へ戻る（この修正より前のリバースで作った図は、同じ組に名前の無い 2 本を
        // 持っているのが普通）。多対多は渡さない＝(b) で温存したインスタンスは現在図と共有しており、
        // DDL も外部キー制約として出さないため
        // マージ結果は現在図の対象 DBMS を引き継ぐので、名前もその上限で縮める（ConstraintNames の XmlDoc の経路）
        ConstraintNames.NameUnnamedForeignKeys(
            mergedEntities,
            result.Where(relationship => relationship.Type != RelationshipType.ManyToMany),
            IdentifierLengthLimits.ForDiagramTarget(current.TargetDbms)
        );

        return result;
    }

    /// <summary>
    /// コードが主キーの順序を書いていなかったエンティティへ、現在図が明示した主キーの順序を引き継ぐ
    /// </summary>
    /// <param name="current">コード取込前の現在図（順序の供給元）</param>
    /// <param name="mergedEntities">
    /// Guid 引継済みのマージ結果エンティティ（現在図の Id を引き継いでいる）。該当するものの
    /// <see cref="Entity.PrimaryKeyColumnIds"/> をその場で書き換える
    /// </param>
    /// <param name="tablesWithPrimaryKeyOrder">
    /// コードが順序を書いていたテーブル名（<see cref="CodeReverseResult.TablesWithPrimaryKeyOrder"/>）
    /// </param>
    /// <remarks>
    /// <para>
    /// 古い版の生成コード（属性に順序を持たない）をマージ取込すると、現在図が順序を持っていても
    /// 宣言順へ戻り、次の DB 同期で主キーの張り直し（AlterPrimaryKey）が出る。これを防ぐ。
    /// </para>
    /// <para>
    /// 引き継ぐのは <b>コードが順序を書いていない</b>（書いていれば不整合で採らなかった場合も含めコードが勝つ）、
    /// かつ <b>現在図に同じ Id のエンティティがある</b> ときだけ。その先の規則（現在図が明示していること・
    /// 主キー列の集合が列名で一致すること）は <see cref="Entity.InheritPrimaryKeyOrderFrom"/> が持つ
    /// （Excel 定義書のマージ取込と共有する）。
    /// </para>
    /// </remarks>
    public static void ApplyPrimaryKeyOrder(
        ErDiagram current,
        IReadOnlyList<Entity> mergedEntities,
        IReadOnlySet<string> tablesWithPrimaryKeyOrder
    )
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(mergedEntities);
        ArgumentNullException.ThrowIfNull(tablesWithPrimaryKeyOrder);

        var currentById = current.Entities.ToDictionary(entity => entity.Id);

        foreach (var entity in mergedEntities)
        {
            if (
                tablesWithPrimaryKeyOrder.Contains(entity.TableName)
                || !currentById.TryGetValue(entity.Id, out var existing)
            )
            {
                continue;
            }

            entity.InheritPrimaryKeyOrderFrom(existing);
        }
    }

    /// <summary>主キーの列の採番の印（<see cref="Column.IsIdentity"/>）を現在図の同じ列から引き継ぐ</summary>
    /// <param name="current">コード取込前の現在図（印の供給元）</param>
    /// <param name="mergedEntities">
    /// Guid 引継済みのマージ結果エンティティ（現在図の Id を引き継いでいる）。該当する列の印をその場で書き換える
    /// </param>
    /// <remarks>
    /// <para>
    /// 生成コードは主キーの採番列を書き込みから外さず、<c>[IdentityColumn]</c> も刻まない（キーをアプリが決めて
    /// 書き込む前提のため）。そのためコードからは主キーの印を読めず、取り込み直すと印が消えて
    /// 署名（<c>*IDENTITY</c>）の差として置換の確認が出る。
    /// </para>
    /// <para>
    /// 引き継ぐのは、マージ結果で主キーの列が、現在図の同じ Id の列（同じ Id のエンティティの中）でも主キーで、
    /// 印を持つときだけ。主キーでない列の印はコードの <c>[IdentityColumn]</c> が正本（属性が無ければ印なし）。
    /// </para>
    /// </remarks>
    public static void ApplyPrimaryKeyIdentityMarks(
        ErDiagram current,
        IReadOnlyList<Entity> mergedEntities
    )
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(mergedEntities);

        var currentById = current.Entities.ToDictionary(entity => entity.Id);

        foreach (var entity in mergedEntities)
        {
            if (!currentById.TryGetValue(entity.Id, out var existing))
            {
                continue;
            }

            var existingColumns = existing.Columns.ToDictionary(column => column.Id);

            foreach (var column in entity.Columns.Where(column => column.IsPrimaryKey))
            {
                if (
                    existingColumns.TryGetValue(column.Id, out var existingColumn)
                    && existingColumn.IsPrimaryKey
                    && existingColumn.IsIdentity
                )
                {
                    column.IsIdentity = true;
                }
            }
        }
    }

    /// <summary>列の型の綴りを、大文字小文字と前後の空白だけが違う現在図の同じ列から引き継ぐ</summary>
    /// <param name="current">コード取込前の現在図（綴りの供給元）</param>
    /// <param name="mergedEntities">
    /// Guid 引継済みのマージ結果エンティティ（現在図の Id を引き継いでいる）。該当する列の型をその場で書き換える
    /// </param>
    /// <remarks>
    /// <para>
    /// 生成コードの型トークンは型の意味だけを運び、リバースはトークンを対象方言の表記で書き戻す（SQLite 方言は大文字）。
    /// 生成は綴りの判定を <see cref="DbTypeText.AreEquivalent"/>（前後の空白・大小を無視）で行い、大小だけ違う列には
    /// <c>NativeType</c> を刻まない（刻むと SQLite の図の全列に出て生成物が総入れ替えになる）。そのためコードからは
    /// 大小の綴りを読めず、取り込み直すと <c>int</c> が <c>INT</c> へ変わり、構造署名の差として置換の確認も出る。
    /// </para>
    /// <para>
    /// 引き継ぐのは、現在図の同じ Id の列（同じ Id のエンティティの中）の型と <see cref="DbTypeText.AreEquivalent"/> で
    /// 同じときだけ。同じでない型はコードが正本（コードで型を変えた）。
    /// </para>
    /// </remarks>
    public static void ApplyTypeSpellings(ErDiagram current, IReadOnlyList<Entity> mergedEntities)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(mergedEntities);

        var currentById = current.Entities.ToDictionary(entity => entity.Id);

        foreach (var entity in mergedEntities)
        {
            if (!currentById.TryGetValue(entity.Id, out var existing))
            {
                continue;
            }

            var existingColumns = existing.Columns.ToDictionary(column => column.Id);

            foreach (var column in entity.Columns)
            {
                if (
                    existingColumns.TryGetValue(column.Id, out var existingColumn)
                    && DbTypeText.AreEquivalent(existingColumn.DataType, column.DataType)
                )
                {
                    column.DataType = existingColumn.DataType;
                }
            }
        }
    }

    /// <summary>エンティティ集合から「エンティティ Id → (列 Id → 列名)」の索引を作る</summary>
    private static Dictionary<Guid, Dictionary<Guid, string>> BuildNameLookup(
        IEnumerable<Entity> entities
    )
    {
        var lookup = new Dictionary<Guid, Dictionary<Guid, string>>();

        foreach (var entity in entities)
        {
            lookup[entity.Id] = entity.Columns.ToDictionary(
                column => column.Id,
                column => column.Name
            );
        }

        return lookup;
    }

    /// <summary>リレーションの端点 4 つ組（両端テーブル名・列名）を解決する（両端エンティティ不明時は <c>null</c>）</summary>
    private static RelationshipEndpoints? ResolveEndpoints(
        Relationship relationship,
        IReadOnlyDictionary<Guid, Dictionary<Guid, string>> names
    )
    {
        if (
            !names.TryGetValue(relationship.SourceEntityId, out var sourceColumns)
            || !names.TryGetValue(relationship.TargetEntityId, out var targetColumns)
        )
        {
            return null;
        }

        // C# リバースは単一キー前提のため、先頭の列ペアだけを端点として扱う
        var firstPair = relationship.ColumnPairs.FirstOrDefault();

        return new RelationshipEndpoints(
            SourceEntityId: relationship.SourceEntityId,
            SourceColumnName: ResolveColumnName(sourceColumns, firstPair?.SourceColumnId),
            TargetEntityId: relationship.TargetEntityId,
            TargetColumnName: ResolveColumnName(targetColumns, firstPair?.TargetColumnId)
        );
    }

    /// <summary>列 Id から列名を引く（未設定・未解決は <c>null</c>）</summary>
    private static string? ResolveColumnName(
        IReadOnlyDictionary<Guid, string> columns,
        Guid? columnId
    ) => columnId is { } id && columns.TryGetValue(id, out var name) ? name : null;

    /// <summary>端点一致判定用のキー（両端エンティティ Id ＋ 両端列名。エンティティ Id は Guid 引継後の共通 Id）</summary>
    private readonly record struct RelationshipEndpoints(
        Guid SourceEntityId,
        string? SourceColumnName,
        Guid TargetEntityId,
        string? TargetColumnName
    );
}
