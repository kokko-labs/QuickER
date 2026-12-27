using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.CodeGen.CSharp;

/// <summary>名前を入力した図の要素 1 つ</summary>
/// <param name="ElementId">要素の Id（表・列・一意制約・リレーション）</param>
/// <param name="OldName">
/// 変える前の名前（新しい要素と、名前の無かった制約なら <c>null</c>）。前から空だったスキーマ・表の部分を理由にしないため
/// （<see cref="NameRefusals"/>）と、制約に名前を付ける前の、ほかの制約の既定名を求めるために使う
/// </param>
public sealed record NameInputChange(Guid ElementId, string? OldName = null);

/// <summary>入力した名前を断る理由（並びは、1 つの名前に理由が複数あるときに知らせる順）</summary>
public enum NameInputRefusalReason
{
    /// <summary>空（空白だけを含む）</summary>
    Empty,

    /// <summary>テーブル名のスキーマか表の部分が空になる</summary>
    EmptyTablePart,

    /// <summary>名前に置けない文字（改行・制御文字）を含む</summary>
    ControlCharacter,

    /// <summary>同じ名前の表か、同じ表の同じ名前の列がある</summary>
    Duplicate,

    /// <summary>長さの上限（<see cref="PortableNameLimits.MaxUtf8Bytes"/>）を超える</summary>
    TooLong,

    /// <summary>MySQL の表のファイル名の上限を超える</summary>
    TableFileNameTooLong,

    /// <summary>名前として保存できない DB のある文字を含む</summary>
    UnsupportedCharacter,

    /// <summary>同期の補助の表のために予約された前置きで始まる</summary>
    SyncAuxiliaryPrefix,

    /// <summary>図のほかの制約と同じ名前になる</summary>
    ConstraintNameTaken,

    /// <summary>表の主キーの既定名が、図のほかの制約と同じ名前になる</summary>
    PrimaryKeyNameTaken,

    /// <summary>生成する C# の名前が、図のほかの要素から作る名前と重なる</summary>
    GeneratedNameTaken,

    /// <summary>生成する C# の名前を、生成コードが別の用途で使っている</summary>
    GeneratedNameReserved,
}

/// <summary>入力した名前とぶつかる相手の種類</summary>
public enum NameInputCounterpart
{
    /// <summary>相手が無い（名前だけで断る理由）</summary>
    None,

    /// <summary>表</summary>
    Table,

    /// <summary>列（<see cref="NameInputRefusal.CounterpartName"/> は、別の表の列なら <c>表.列</c>）</summary>
    Column,

    /// <summary>主キー（<see cref="NameInputRefusal.CounterpartName"/> は主キーを持つ表の名前）</summary>
    PrimaryKey,

    /// <summary>一意制約（<see cref="NameInputRefusal.CounterpartName"/> は一意制約を持つ表の名前）</summary>
    UniqueConstraint,

    /// <summary>外部キー（<see cref="NameInputRefusal.CounterpartName"/> は子の表の名前）</summary>
    ForeignKey,

    /// <summary>リレーション（<see cref="NameInputRefusal.CounterpartName"/> は相手の表の名前）</summary>
    Relationship,

    /// <summary>名前付きクエリ（<see cref="NameInputRefusal.CounterpartName"/> はクエリの名前）</summary>
    Query,

    /// <summary>生成コードが図に依らず使う名前</summary>
    GeneratedCode,
}

/// <summary>入力した名前を断る理由と、知らせる文に使う名前</summary>
/// <param name="ElementId">名前を入力した要素の Id</param>
/// <param name="Name">入力した名前</param>
/// <param name="Reason">理由</param>
/// <param name="Counterpart">ぶつかる相手の種類</param>
/// <param name="CounterpartName">ぶつかる相手の名前（無ければ <c>null</c>）</param>
/// <param name="ResultingName">重なる名前（生成する C# の名前か、相手が使っている制約名。無ければ <c>null</c>）</param>
public sealed record NameInputRefusal(
    Guid ElementId,
    string Name,
    NameInputRefusalReason Reason,
    NameInputCounterpart Counterpart = NameInputCounterpart.None,
    string? CounterpartName = null,
    string? ResultingName = null
);

/// <summary>
/// 入力した名前（表・列・一意制約・外部キー）を受け付けるかの判定の正本。対象 DBMS にも生成の設定にも依らない 1 つの一覧
/// </summary>
/// <remarks>
/// <para>
/// 画面の名前の欄・検索の置換・内蔵チャットと MCP のツールが通す。DB とファイルから取り込んだ名前と、保存済みの図の名前は通さない
/// （受け付ける）。DDL・同期・C# 生成の入口の検査は、取り込んだ名前のために、この判定と別に残る。
/// </para>
/// <para>
/// 理由ごとの判定は、それぞれの正本（<see cref="NameRefusals"/>・<see cref="SchemaNames"/>・<see cref="PortableNameLimits"/>・
/// <see cref="SyncAuxiliaryNames"/>・<see cref="ConstraintNames"/>・<see cref="GeneratedNameConflicts"/>）を呼ぶだけで、ここに写しを置かない。
/// </para>
/// <para>
/// 図の全部のぶつかりのうち、<b>入力した名前が関わるもの</b>だけを理由にする。図に前からある、関わらないぶつかりは理由にしない。
/// 入力した名前が前から当たっていたかは問わない。C# の名前のぶつかりが関わるかは、入力した名前をどれともぶつからない名前へ
/// 置き換えた図で消えるかで決める（ナビゲーションの名前は、ほかの名前とリレーションの本数で変わるため、名前から出どころを
/// 辿る計算では決まらない）。
/// </para>
/// </remarks>
public static class NameInputRules
{
    /// <summary>1 つの要素の名前を断る理由（受け付けるなら <c>null</c>）</summary>
    /// <param name="after">名前を入れた後の図</param>
    /// <param name="change">名前を入力した要素</param>
    public static NameInputRefusal? Find(ErDiagram after, NameInputChange change) =>
        FindAll(after, [change]).FirstOrDefault();

    /// <summary>図に新しく足す表の名前を断る理由（受け付けるなら <c>null</c>）</summary>
    /// <param name="diagram">足す前の図（変えない）</param>
    /// <param name="table">足す表（名前を入れた形。写した列の名前は見ない）</param>
    public static NameInputRefusal? FindForNewTable(ErDiagram diagram, Entity table)
    {
        ArgumentNullException.ThrowIfNull(diagram);
        ArgumentNullException.ThrowIfNull(table);

        return Find(
            diagram.WithEntities([.. diagram.Entities, table]),
            new NameInputChange(table.Id)
        );
    }

    /// <summary>図の表に新しく足す列の名前を断る理由（受け付けるなら <c>null</c>）</summary>
    /// <param name="diagram">足す前の図（変えない）</param>
    /// <param name="tableId">列を足す表の Id</param>
    /// <param name="column">足す列（名前を入れた形）</param>
    public static NameInputRefusal? FindForNewColumn(ErDiagram diagram, Guid tableId, Column column)
    {
        ArgumentNullException.ThrowIfNull(diagram);
        ArgumentNullException.ThrowIfNull(column);

        return Find(
            WithTable(diagram, tableId, copy => copy.Columns.Add(column)),
            new NameInputChange(column.Id)
        );
    }

    /// <summary>図の表に新しく足す一意制約の名前を断る理由（受け付けるか、名前が無ければ <c>null</c>）</summary>
    /// <param name="diagram">足す前の図（変えない）</param>
    /// <param name="tableId">一意制約を足す表の Id</param>
    /// <param name="constraint">足す一意制約（名前を入れた形）</param>
    public static NameInputRefusal? FindForNewUniqueConstraint(
        ErDiagram diagram,
        Guid tableId,
        UniqueConstraint constraint
    )
    {
        ArgumentNullException.ThrowIfNull(diagram);
        ArgumentNullException.ThrowIfNull(constraint);

        return Find(
            WithTable(diagram, tableId, copy => copy.UniqueConstraints.Add(constraint)),
            new NameInputChange(constraint.Id)
        );
    }

    /// <summary>図に新しく足すリレーションの制約名を断る理由（受け付けるか、名前が無ければ <c>null</c>）</summary>
    /// <param name="diagram">足す前の図（変えない）</param>
    /// <param name="relationship">足すリレーション（制約名を入れた形）</param>
    public static NameInputRefusal? FindForNewRelationship(
        ErDiagram diagram,
        Relationship relationship
    )
    {
        ArgumentNullException.ThrowIfNull(diagram);
        ArgumentNullException.ThrowIfNull(relationship);

        return Find(
            diagram.WithRelationships([.. diagram.Relationships, relationship]),
            new NameInputChange(relationship.Id)
        );
    }

    /// <summary>表 1 つだけを変えた図（元の図は変えない）</summary>
    private static ErDiagram WithTable(ErDiagram diagram, Guid tableId, Action<Entity> change) =>
        diagram.WithEntities([
            .. diagram.Entities.Select(entity =>
            {
                if (entity.Id != tableId)
                {
                    return entity;
                }

                var copy = entity.Clone(preserveId: true);
                change(copy);
                return copy;
            }),
        ]);

    /// <summary>図の要素 1 つの名前を変えるときに、新しい名前を断る理由（受け付けるなら <c>null</c>）</summary>
    /// <param name="diagram">名前を変える前の図（変えない）</param>
    /// <param name="elementId">名前を変える要素の Id（表・列・一意制約・リレーション）</param>
    /// <param name="newName">新しい名前</param>
    /// <remarks>名前を変えない確定は、呼び出し側が先に除く（取り込んだ使えない名前を、触っていないのに断らない）。</remarks>
    public static NameInputRefusal? FindForRename(
        ErDiagram diagram,
        Guid elementId,
        string newName
    ) =>
        FindForRenames(diagram, new Dictionary<Guid, string?> { [elementId] = newName })
            .FirstOrDefault();

    /// <summary>図の複数の要素の名前を一度に変えるときの、要素ごとの断る理由（要素ごとに最初の 1 つ。受け付ける要素は含めない）</summary>
    /// <param name="diagram">名前を変える前の図（変えない）</param>
    /// <param name="newNames">要素の Id → 新しい名前</param>
    public static IReadOnlyList<NameInputRefusal> FindForRenames(
        ErDiagram diagram,
        IReadOnlyDictionary<Guid, string?> newNames
    )
    {
        ArgumentNullException.ThrowIfNull(diagram);
        ArgumentNullException.ThrowIfNull(newNames);

        var oldNames = new Dictionary<Guid, string?>();

        foreach (var entity in diagram.Entities)
        {
            Remember(entity.Id, entity.TableName);
            entity.Columns.ForEach(column => Remember(column.Id, column.Name));
            entity.UniqueConstraints.ForEach(unique => Remember(unique.Id, unique.Name));
        }

        diagram.Relationships.ForEach(relationship =>
            Remember(relationship.Id, relationship.ConstraintName)
        );

        return FindAll(
            WithNames(diagram, newNames),
            [
                .. newNames
                    .Keys.Where(oldNames.ContainsKey)
                    .Select(id => new NameInputChange(id, oldNames[id])),
            ]
        );

        void Remember(Guid id, string? name)
        {
            if (newNames.ContainsKey(id))
            {
                oldNames.TryAdd(id, name);
            }
        }
    }

    /// <summary>複数の要素の名前を一度に変えるときの、要素ごとの断る理由（要素ごとに最初の 1 つ。受け付ける要素は含めない）</summary>
    /// <param name="after">全部の名前を入れた後の図（1 つずつ入れた途中の形は見ない）</param>
    /// <param name="changes">名前を入力した要素</param>
    public static IReadOnlyList<NameInputRefusal> FindAll(
        ErDiagram after,
        IReadOnlyCollection<NameInputChange> changes
    )
    {
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(changes);

        var refusals = new Dictionary<Guid, NameInputRefusal>();
        var changedNames = new Dictionary<Guid, string>();
        var constraintNames = new Lazy<ILookup<string, ConstraintNameHolder>>(() =>
            HoldersByName(after)
        );

        foreach (var change in changes)
        {
            if (after.Entities.Find(entity => entity.Id == change.ElementId) is { } table)
            {
                changedNames[table.Id] = table.TableName;
                Add(FindForTable(after, table, change.OldName, constraintNames));
                continue;
            }

            if (FindColumn(after, change.ElementId) is var (owner, column))
            {
                changedNames[column.Id] = column.Name;
                Add(FindForColumn(owner, column, change.OldName));
                continue;
            }

            Add(FindForConstraint(after, change.ElementId, change.OldName));
        }

        // 理由は要素ごとに最初の 1 つなので、全部の要素の理由が決まっていれば、C# の名前は集めない
        if (changedNames.Keys.Any(id => !refusals.ContainsKey(id)))
        {
            foreach (var refusal in FindGeneratedNames(after, changedNames))
            {
                refusals.TryAdd(refusal.ElementId, refusal);
            }
        }

        return
        [
            .. changes
                .Select(change => refusals.GetValueOrDefault(change.ElementId))
                .OfType<NameInputRefusal>()
                .Distinct(),
        ];

        void Add(NameInputRefusal? refusal)
        {
            if (refusal is not null)
            {
                refusals.TryAdd(refusal.ElementId, refusal);
            }
        }
    }

    /// <summary>新しい名前を、図のほかの名前に依らず断る理由（無ければ <c>null</c>）</summary>
    /// <param name="elementId">名前を変える要素の Id</param>
    /// <param name="oldName">今の名前（新しい要素なら <c>null</c>）</param>
    /// <param name="newName">新しい名前</param>
    /// <param name="isTable">テーブル名か</param>
    /// <remarks>
    /// 図全体の判定（<see cref="Find"/>）が返す理由のうち、<see cref="NameInputRefusal.Counterpart"/> が
    /// <see cref="NameInputCounterpart.None"/> のもの。ほかの名前を変えても消えないので、一括の置換が行ごとに 1 回だけ求める。
    /// </remarks>
    public static NameInputRefusal? FindByNameAlone(
        Guid elementId,
        string? oldName,
        string newName,
        bool isTable
    ) =>
        FindUnusable(elementId, newName, oldName, isTable)
        ?? FindUnportable(elementId, newName, isTable)
        ?? (isTable ? FindSyncAuxiliary(elementId, newName) : null);

    private static NameInputRefusal? FindSyncAuxiliary(Guid tableId, string name) =>
        SyncAuxiliaryNames.IsAuxiliary(SchemaQualifiedName.Split(name).Name)
            ? new NameInputRefusal(tableId, name, NameInputRefusalReason.SyncAuxiliaryPrefix)
            : null;

    private static (Entity Owner, Column Column)? FindColumn(ErDiagram diagram, Guid columnId)
    {
        foreach (var entity in diagram.Entities)
        {
            if (entity.Columns.Find(column => column.Id == columnId) is { } column)
            {
                return (entity, column);
            }
        }

        return null;
    }

    /// <summary>制約名から、その名前を使っている制約を引く表</summary>
    /// <remarks>
    /// 上限は図の対象 DBMS のもの。対象 DBMS で答えが変わるのは、縮めた既定名（長い名前＋ハッシュ 8 桁）と同じ名前を入力したときだけで、
    /// 縮めない既定名はどの DBMS でも同じになる。縮めた名前まで比べるのは、比べないと、いまの対象 DBMS の DDL に同じ名前が 2 回出るため。
    /// </remarks>
    private static ILookup<string, ConstraintNameHolder> HoldersByName(ErDiagram diagram) =>
        ConstraintNames
            .CollectHolders(diagram, IdentifierLengthLimits.ForDiagramTarget(diagram.TargetDbms))
            .ToLookup(holder => holder.Name, SchemaNames.Comparer);

    private static NameInputCounterpart CounterpartOf(ConstraintNameHolderKind kind) =>
        kind switch
        {
            ConstraintNameHolderKind.PrimaryKey => NameInputCounterpart.PrimaryKey,
            ConstraintNameHolderKind.Unique => NameInputCounterpart.UniqueConstraint,
            ConstraintNameHolderKind.ForeignKey => NameInputCounterpart.ForeignKey,
            _ => throw new InvalidOperationException($"Unknown constraint kind: {kind}."),
        };

    private static NameInputRefusal? FindForTable(
        ErDiagram after,
        Entity table,
        string? oldName,
        Lazy<ILookup<string, ConstraintNameHolder>> constraintNames
    )
    {
        var name = table.TableName;

        if (FindUnusable(table.Id, name, oldName, isTable: true) is { } unusable)
        {
            return unusable;
        }

        if (
            after.Entities.Find(other =>
                other.Id != table.Id && SchemaNames.AreSame(other.TableName, name)
            ) is
            { } same
        )
        {
            return new NameInputRefusal(
                table.Id,
                name,
                NameInputRefusalReason.Duplicate,
                NameInputCounterpart.Table,
                same.TableName
            );
        }

        if (
            (FindUnportable(table.Id, name, isTable: true) ?? FindSyncAuxiliary(table.Id, name)) is
            { } unportable
        )
        {
            return unportable;
        }

        // 表が主キーを持つかは見ない（主キーを後から付けても、名前は入力し直さない）
        var primaryKeyName = ConstraintNames.PrimaryKey(
            name,
            IdentifierLengthLimits.ForDiagramTarget(after.TargetDbms)
        );

        return
            constraintNames
                .Value[primaryKeyName]
                .FirstOrDefault(holder => holder.ElementId != table.Id)
                is { } holder
            ? new NameInputRefusal(
                table.Id,
                name,
                NameInputRefusalReason.PrimaryKeyNameTaken,
                CounterpartOf(holder.Kind),
                holder.TableName,
                primaryKeyName
            )
            : null;
    }

    private static NameInputRefusal? FindForColumn(Entity owner, Column column, string? oldName)
    {
        if (FindUnusable(column.Id, column.Name, oldName, isTable: false) is { } unusable)
        {
            return unusable;
        }

        return
            owner.Columns.Find(other =>
                other.Id != column.Id && SchemaNames.AreSame(other.Name, column.Name)
            )
                is { } same
            ? new NameInputRefusal(
                column.Id,
                column.Name,
                NameInputRefusalReason.Duplicate,
                NameInputCounterpart.Column,
                same.Name
            )
            : FindUnportable(column.Id, column.Name, isTable: false);
    }

    /// <summary>一意制約・外部キーの名前を断る理由（名前を外す＝既定名に任せるのは断らない）</summary>
    private static NameInputRefusal? FindForConstraint(
        ErDiagram after,
        Guid constraintId,
        string? oldName
    )
    {
        var unique = after
            .Entities.SelectMany(entity => entity.UniqueConstraints)
            .FirstOrDefault(constraint => constraint.Id == constraintId);
        var name = unique is null
            ? after
                .Relationships.Find(relationship => relationship.Id == constraintId)
                ?.ConstraintName
            : unique.Name;

        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        if (
            (
                FindUnusable(constraintId, name, oldName, isTable: false)
                ?? FindUnportable(constraintId, name, isTable: false)
            ) is
            { } refusal
        )
        {
            return refusal;
        }

        // 名前を付ける前の図の名前と比べる。付けた後の図では、名前の無い制約の既定名がこの名前を避けて別の名前へずれるので、
        // その制約の名前を奪ったことが見えない
        return
            HoldersByName(
                WithNames(after, new Dictionary<Guid, string?> { [constraintId] = oldName })
            )[name]
                .FirstOrDefault(holder => holder.ElementId != constraintId)
                is { } holder
            ? new NameInputRefusal(
                constraintId,
                name,
                NameInputRefusalReason.ConstraintNameTaken,
                CounterpartOf(holder.Kind),
                holder.TableName,
                holder.Name
            )
            : null;
    }

    /// <summary>要素の名前だけを替えた図（元の図は変えない。替えない要素は同じインスタンスを共有する）</summary>
    /// <param name="diagram">図</param>
    /// <param name="names">要素の Id → 名前（一意制約とリレーションは <c>null</c>＝名前なし）</param>
    private static ErDiagram WithNames(ErDiagram diagram, IReadOnlyDictionary<Guid, string?> names)
    {
        var entities = diagram.Entities.Select(entity =>
        {
            if (
                !names.ContainsKey(entity.Id)
                && !entity.Columns.Exists(column => names.ContainsKey(column.Id))
                && !entity.UniqueConstraints.Exists(unique => names.ContainsKey(unique.Id))
            )
            {
                return entity;
            }

            var copy = entity.Clone(preserveId: true);
            copy.TableName = names.GetValueOrDefault(copy.Id) ?? copy.TableName;

            foreach (var column in copy.Columns)
            {
                column.Name = names.GetValueOrDefault(column.Id) ?? column.Name;
            }

            foreach (
                var unique in copy.UniqueConstraints.Where(unique => names.ContainsKey(unique.Id))
            )
            {
                unique.Name = names[unique.Id];
            }

            return copy;
        });
        // リレーションは、名前の解決（制約名とナビゲーション）が読む値だけを写す
        var relationships = diagram.Relationships.Select(relationship =>
            names.TryGetValue(relationship.Id, out var name)
                ? new Relationship
                {
                    Id = relationship.Id,
                    SourceEntityId = relationship.SourceEntityId,
                    TargetEntityId = relationship.TargetEntityId,
                    Type = relationship.Type,
                    ColumnPairs = relationship.ColumnPairs,
                    IsLogical = relationship.IsLogical,
                    ConstraintName = name,
                }
                : relationship
        );

        return diagram.WithEntities([.. entities]).WithRelationships([.. relationships]);
    }

    private static NameInputRefusal? FindUnusable(
        Guid elementId,
        string name,
        string? oldName,
        bool isTable
    ) =>
        NameRefusals.Find(oldName, name, isTable) switch
        {
            null => null,
            NameRefusal.Empty => new(elementId, name, NameInputRefusalReason.Empty),
            NameRefusal.EmptyTablePart => new(
                elementId,
                name,
                NameInputRefusalReason.EmptyTablePart
            ),
            NameRefusal.ControlCharacter => new(
                elementId,
                name,
                NameInputRefusalReason.ControlCharacter
            ),
            var refusal => throw new InvalidOperationException($"Unknown name refusal: {refusal}."),
        };

    private static NameInputRefusal? FindUnportable(Guid elementId, string name, bool isTable) =>
        PortableNameLimits.Find(name, isTable) switch
        {
            null => null,
            PortableNameViolation.TooLong => new(elementId, name, NameInputRefusalReason.TooLong),
            PortableNameViolation.TableFileNameTooLong => new(
                elementId,
                name,
                NameInputRefusalReason.TableFileNameTooLong
            ),
            PortableNameViolation.UnsupportedCharacter => new(
                elementId,
                name,
                NameInputRefusalReason.UnsupportedCharacter
            ),
            var violation => throw new InvalidOperationException(
                $"Unknown name violation: {violation}."
            ),
        };

    /// <summary>入力した名前が関わる、C# の名前のぶつかり（要素ごとに、種類の順）</summary>
    private static IEnumerable<NameInputRefusal> FindGeneratedNames(
        ErDiagram after,
        IReadOnlyDictionary<Guid, string> changedNames
    )
    {
        var conflicts = GeneratedNameConflicts.Find(after);

        if (conflicts.Count == 0)
        {
            yield break;
        }

        var remaining = GeneratedNameConflicts.Find(Neutralize(after, [.. changedNames.Keys]));
        var withoutEach = new Dictionary<Guid, IReadOnlyList<GeneratedNameConflict>>();

        foreach (
            var conflict in conflicts.Where(conflict => !remaining.Any(conflict.IsSameAs)).ToList()
        )
        {
            foreach (var elementId in Responsible(conflict))
            {
                yield return Describe(after, conflict, elementId, changedNames[elementId]);
            }
        }

        // ぶつかりに関わる要素。出どころそのものでない要素（リレーションの両端の表と外部キーの列）は、その 1 つの名前だけを
        // 置き換えると消えるときに限る（リレーションの相手の表だけが名前を決めることがある）
        IReadOnlyList<Guid> Responsible(GeneratedNameConflict conflict)
        {
            if (changedNames.Count == 1)
            {
                return [.. changedNames.Keys];
            }

            var direct = conflict
                .Origins.Select(origin => origin.Id)
                .Where(changedNames.ContainsKey)
                .ToHashSet();
            var indirect = changedNames
                .Keys.Where(id => !direct.Contains(id))
                .Where(id => conflict.Origins.Any(origin => TouchesRelationship(after, origin, id)))
                .Where(id => VanishesWithout(conflict, id));
            List<Guid> responsible = [.. direct, .. indirect];

            // どの 1 つを置き換えても残るぶつかりは、全部の名前を合わせた結果とみなす
            return responsible.Count > 0 ? responsible : [.. changedNames.Keys];
        }

        bool VanishesWithout(GeneratedNameConflict conflict, Guid elementId)
        {
            if (!withoutEach.TryGetValue(elementId, out var others))
            {
                others = GeneratedNameConflicts.Find(Neutralize(after, [elementId]));
                withoutEach.Add(elementId, others);
            }

            return !others.Any(conflict.IsSameAs);
        }
    }

    /// <summary>要素が、出どころのリレーションの端の表か列ペアの列か</summary>
    private static bool TouchesRelationship(
        ErDiagram diagram,
        GeneratedNameOrigin origin,
        Guid elementId
    ) =>
        origin.Kind == GeneratedNameOriginKind.Relationship
        && diagram.Relationships.Find(relationship => relationship.Id == origin.Id) is { } related
        && (
            related.SourceEntityId == elementId
            || related.TargetEntityId == elementId
            || related.ColumnPairs.Exists(pair =>
                pair.SourceColumnId == elementId || pair.TargetColumnId == elementId
            )
        );

    /// <summary>要素の名前を、図のどの名前ともぶつからない名前へ置き換えた図（元の図は変えない）</summary>
    /// <param name="diagram">図</param>
    /// <param name="elementIds">置き換える表・列の Id</param>
    private static ErDiagram Neutralize(ErDiagram diagram, HashSet<Guid> elementIds)
    {
        var used = diagram
            .Entities.SelectMany(entity =>
                entity.Columns.Select(column => column.Name).Prepend(entity.TableName)
            )
            .Concat(diagram.Queries.Select(query => query.ResultTypeName))
            .Select(name => string.Concat((name ?? string.Empty).Where(char.IsLetterOrDigit)))
            .ToList();
        var stem = "zzneutral";

        while (used.Exists(name => name.Contains(stem, StringComparison.OrdinalIgnoreCase)))
        {
            stem += "z";
        }

        var number = 0;
        var entities = new List<Entity>(diagram.Entities.Count);

        foreach (var entity in diagram.Entities)
        {
            if (
                !elementIds.Contains(entity.Id)
                && !entity.Columns.Exists(column => elementIds.Contains(column.Id))
            )
            {
                entities.Add(entity);
                continue;
            }

            var copy = entity.Clone(preserveId: true);
            entities.Add(copy);

            if (elementIds.Contains(copy.Id))
            {
                copy.TableName = $"{stem}{++number}";
            }

            foreach (var column in copy.Columns.Where(column => elementIds.Contains(column.Id)))
            {
                column.Name = $"{stem}{++number}";
            }
        }

        return diagram.WithEntities(entities);
    }

    /// <summary>ぶつかりから、入力した要素の側から見た理由を作る（相手は、ほかの要素を先に、固定の名前を最後に選ぶ）</summary>
    private static NameInputRefusal Describe(
        ErDiagram diagram,
        GeneratedNameConflict conflict,
        Guid elementId,
        string name
    )
    {
        var isColumn = conflict.Origins.Any(origin =>
            origin.Id == elementId && origin.Kind == GeneratedNameOriginKind.Column
        );
        var others = conflict
            .Origins.Where(origin => origin.Id != elementId && !IsSameColumnName(origin))
            .ToList();

        // 入力した要素が出どころそのものでなければ、その要素が端にあるリレーション 1 本を自分の側とみなす
        if (!conflict.Origins.Any(origin => origin.Id == elementId))
        {
            var own = others.FindIndex(origin => TouchesRelationship(diagram, origin, elementId));

            if (own >= 0)
            {
                others.RemoveAt(own);
            }
        }

        foreach (
            var kind in (GeneratedNameOriginKind[])
                [
                    GeneratedNameOriginKind.Column,
                    GeneratedNameOriginKind.Table,
                    GeneratedNameOriginKind.Query,
                    GeneratedNameOriginKind.Relationship,
                ]
        )
        {
            var other = others.FindIndex(origin => origin.Kind == kind);

            if (other < 0)
            {
                continue;
            }

            var (counterpart, counterpartName) = Counterpart(
                diagram,
                others[other],
                conflict,
                elementId
            );

            return new NameInputRefusal(
                elementId,
                name,
                NameInputRefusalReason.GeneratedNameTaken,
                counterpart,
                counterpartName,
                conflict.Name
            );
        }

        return new NameInputRefusal(
            elementId,
            name,
            NameInputRefusalReason.GeneratedNameReserved,
            NameInputCounterpart.GeneratedCode,
            null,
            conflict.Name
        );

        // 同じ名前の列は表をまたいで 1 つの値オブジェクトの型を共有するので、相手ではない
        bool IsSameColumnName(GeneratedNameOrigin origin) =>
            isColumn
            && origin.Kind == GeneratedNameOriginKind.Column
            && string.Equals(
                FindColumn(diagram, origin.Id)?.Column.Name,
                name,
                StringComparison.Ordinal
            );
    }

    private static (NameInputCounterpart Counterpart, string? Name) Counterpart(
        ErDiagram diagram,
        GeneratedNameOrigin origin,
        GeneratedNameConflict conflict,
        Guid elementId
    )
    {
        switch (origin.Kind)
        {
            case GeneratedNameOriginKind.Column:
                return (NameInputCounterpart.Column, ColumnName());
            case GeneratedNameOriginKind.Table:
                return (NameInputCounterpart.Table, TableName(origin.Id));
            case GeneratedNameOriginKind.Query:
                return (
                    NameInputCounterpart.Query,
                    diagram.Queries.Find(query => query.Id == origin.Id)?.Name
                );
            default:
                // ナビゲーションを持つ表（ぶつかりの範囲）の、向こう側の表
                var relationship = diagram.Relationships.Find(candidate =>
                    candidate.Id == origin.Id
                );
                return (
                    NameInputCounterpart.Relationship,
                    relationship is null
                        ? null
                        : TableName(
                            relationship.SourceEntityId == conflict.ScopeId
                                ? relationship.TargetEntityId
                                : relationship.SourceEntityId
                        )
                );
        }

        // 別の表の列は、表の名前を付けて名指しする
        string? ColumnName()
        {
            if (FindColumn(diagram, origin.Id) is not var (owner, column))
            {
                return null;
            }

            return
                owner.Id == elementId
                || owner.Columns.Exists(candidate => candidate.Id == elementId)
                ? column.Name
                : $"{owner.TableName}.{column.Name}";
        }

        string? TableName(Guid id) => diagram.Entities.Find(entity => entity.Id == id)?.TableName;
    }
}
