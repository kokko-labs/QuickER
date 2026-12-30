using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.Provider.Sync.State;

/// <summary>
/// 同期の計画の、制約 1 つと状態で決まる事実の述語（選択・組み立て・評価が共有する）
/// </summary>
/// <remarks>
/// 集める・足す・並べるロジックは持たない（それは選択の規則・組み立て・評価の規則の側に書く）。同期後の事実そのものは
/// <see cref="PostSyncSchema"/>、識別の入口と外部キーの名前は <see cref="PlanIdentity"/> が持つ。
/// </remarks>
internal static class PlanFacts
{
    /// <summary>表の列の名前の集合か表の有無を変える項目の種別（列の削除・列の追加・表の削除）か</summary>
    internal static bool IsColumnNameSetChange(SchemaDiffKind kind) =>
        kind is SchemaDiffKind.DropColumn or SchemaDiffKind.AddColumn or SchemaDiffKind.DropTable;

    /// <summary>
    /// 表 1 つの同期後の列の名前の並び（live の列の並びから選んだ列の削除を除き、選んだ列の追加を末尾へ足す。live に残る列と同じ名前の
    /// 追加は足さない。名前は <see cref="SchemaNames"/> の規則で比べる）
    /// </summary>
    /// <param name="live">DB の今の表</param>
    /// <param name="tableItems">その表の選んだ項目（ほかの種類の項目は読まない）</param>
    /// <remarks>
    /// 列順の同期の実効の並び（<c>ColumnReorders</c>）・列の名前の集合が変わる表の同期後の列名（<see cref="PostSyncSchema.ChangedTableColumnNames"/>）・
    /// 列が残らない表の判定（<c>SelectionRules.ExcludeDropsLeavingNoColumns</c>）が共有する。
    /// </remarks>
    internal static List<string> PostSyncColumnNames(
        Entity live,
        IEnumerable<SchemaDiffItem> tableItems
    )
    {
        var items = tableItems.ToList();
        var dropped = items
            .Where(i => i.Kind == SchemaDiffKind.DropColumn && i.ColumnName is not null)
            .Select(i => i.ColumnName!)
            .ToHashSet(SchemaNames.Comparer);
        var columns = live
            .Columns.Select(c => c.Name)
            .Where(name => !dropped.Contains(name))
            .ToList();

        foreach (
            var added in items
                .Where(i => i.Kind == SchemaDiffKind.AddColumn)
                .Select(i => i.Column?.Name ?? i.ColumnName)
        )
        {
            if (added is not null && !columns.Any(c => SchemaNames.AreSame(c, added)))
            {
                columns.Add(added);
            }
        }

        return columns;
    }

    /// <summary>
    /// テーブル再構築の方言の、表 1 つの同期後の列の並び（<see cref="PostSyncColumnNames"/> の並びを、選んだ列順の変更の目標の並びへ
    /// <see cref="OrderByReorderTarget{T}"/> で並べ替えたもの）
    /// </summary>
    /// <param name="live">DB の今の表</param>
    /// <param name="tableItems">その表の選んだ項目（ほかの種類の項目は読まない）</param>
    /// <remarks>
    /// 再構築の合成は live の列の並びに列の削除・変更・追加を当ててから列順の変更を当てる（<c>TableRebuildDefinition.ApplyReorder</c>）ので、
    /// 作り直した表の列はこの並びになる。列の位置が動く表（<see cref="PostSyncSchema.ColumnShiftedTables"/>）が読む。
    /// </remarks>
    internal static List<string> PostSyncColumnOrder(
        Entity live,
        IEnumerable<SchemaDiffItem> tableItems
    )
    {
        var items = tableItems.ToList();

        return OrderByReorderTarget(PostSyncColumnNames(live, items), name => name, items);
    }

    /// <summary>
    /// 列を、選んだ列順の変更（<see cref="SchemaDiffKind.ReorderColumns"/>）の目標の表の列の並びへ安定に並べ替える（目標に無い列は元の
    /// 相対順のまま末尾へ。列順の変更を選んでいなければ元の並びのまま）
    /// </summary>
    /// <param name="columns">並べ替える列</param>
    /// <param name="nameOf">列の名前（<see cref="SchemaNames"/> の規則で目標の列と照らす）</param>
    /// <param name="tableItems">その表の選んだ項目</param>
    /// <remarks>
    /// 再構築の合成（<c>TableRebuildDefinition.ApplyReorder</c>）と同期後の列の並び（<see cref="PostSyncColumnOrder"/>）が共有する。
    /// 写すと、作り直した表の列の並びと、位置が動く表の判定が割れる。
    /// </remarks>
    internal static List<T> OrderByReorderTarget<T>(
        IReadOnlyList<T> columns,
        Func<T, string> nameOf,
        IEnumerable<SchemaDiffItem> tableItems
    )
    {
        var reorder = tableItems.FirstOrDefault(i => i.Kind == SchemaDiffKind.ReorderColumns);

        if (reorder?.Entity is null)
        {
            return [.. columns];
        }

        var targetOrder = new Dictionary<string, int>(SchemaNames.Comparer);

        for (var i = 0; i < reorder.Entity.Columns.Count; i++)
        {
            targetOrder.TryAdd(reorder.Entity.Columns[i].Name, i);
        }

        // OrderBy は安定ソート（目標に無い列は元の相対順のまま末尾へ）
        return
        [
            .. columns
                .Select((column, index) => (column, index))
                .OrderBy(x =>
                    targetOrder.TryGetValue(nameOf(x.column), out var target)
                        ? target
                        : int.MaxValue
                )
                .ThenBy(x => x.index)
                .Select(x => x.column),
        ];
    }

    /// <summary>
    /// 列集合が live のキー（主キー・一意制約）の列集合を含み、その列がどれも live にあって型を変えないか（含む列集合の値の組は、
    /// 含まれる側が一意なので一意）
    /// </summary>
    /// <param name="liveTable">live の表（無ければ証明できない）</param>
    /// <param name="table">保存する形の表名</param>
    /// <param name="columns">新しい主キー・一意制約の構成列</param>
    /// <param name="typeDecidingColumns">この同期で型が決まる列（<see cref="PostSyncSchema.TypeDecidingColumns"/>）</param>
    /// <param name="excludeAllNullableUniques">
    /// 構成列が全部 NULL 許容の live の一意制約を証拠に使わないか（一意制約の追加で、方言が一部が NULL の行を比べる＝
    /// <see cref="SyncDialectCapabilities.UniqueConstraintComparesPartiallyNullKeys"/> のとき。主キーの付与は
    /// <see cref="PrimaryKeyHoldsInLiveRows"/> から偽で呼ぶ＝新しい主キーの列のうち計算列でない列は付与の手前で NOT NULL にし、NULL 許容の
    /// 計算列はその関数が別に数える）
    /// </param>
    /// <remarks>
    /// 一部が NULL の行を比べる方言（Oracle）は、全部が NULL の行だけを検査の外に置く。構成列が全部 NULL 許容の一意制約の下には、
    /// その列が NULL で残りの列が同じ行が何行でもありうるので、上位集合の一意制約は既存の行で断られうる（ORA-02299）。一部の列が
    /// NOT NULL の一意制約の下には一部が NULL の重複が入らないので、証拠のまま使う。主キーはどの列も NOT NULL なので常に証拠。
    /// </remarks>
    internal static bool HoldsInLiveRows(
        Entity? liveTable,
        string table,
        IReadOnlyList<string> columns,
        IReadOnlyDictionary<ColumnId, string> typeDecidingColumns,
        bool excludeAllNullableUniques
    )
    {
        if (
            liveTable is null
            || columns.Any(c =>
                !liveTable.Columns.Any(l => SchemaNames.AreSame(l.Name, c))
                || typeDecidingColumns.ContainsKey(PlanIdentity.ColumnKey(table, c))
            )
        )
        {
            return false;
        }

        var set = columns.Select(SchemaNames.Key).ToHashSet(StringComparer.Ordinal);
        var namesById = liveTable.Columns.ToDictionary(c => c.Id, c => SchemaNames.Key(c.Name));
        var nullableById = liveTable
            .Columns.Where(ColumnNullability.AllowsNull)
            .Select(c => c.Id)
            .ToHashSet();
        IEnumerable<IReadOnlyList<string>> keys =
        [
            [.. liveTable.GetPrimaryKeyColumnsInOrder().Select(c => SchemaNames.Key(c.Name))],
            .. liveTable
                .UniqueConstraints.Where(u =>
                    u.ColumnIds.All(namesById.ContainsKey)
                    && !(excludeAllNullableUniques && u.ColumnIds.All(nullableById.Contains))
                )
                .Select(u => (IReadOnlyList<string>)[.. u.ColumnIds.Select(id => namesById[id])]),
        ];

        return keys.Any(key => key.Count > 0 && key.All(set.Contains));
    }

    /// <summary>
    /// 主キーを付ける文が既存の行で断られないと証明できるか（新しい主キーの列に DB で NULL 許容の計算列が無く、列集合が DB の今のキーの
    /// 列集合を含む＝<see cref="HoldsInLiveRows"/>）
    /// </summary>
    /// <param name="liveTable">live の表（無ければ証明できない）</param>
    /// <param name="table">保存する形の表名</param>
    /// <param name="columns">新しい主キーの構成列</param>
    /// <param name="typeDecidingColumns">この同期で型が決まる列（<see cref="PostSyncSchema.TypeDecidingColumns"/>）</param>
    /// <remarks>
    /// <para>
    /// 新しい主キーの列のうち DB で NULL 許容の普通の列は、計画が付与の手前で NOT NULL にする
    /// （<see cref="Selection.PostSyncDifferenceItems.InjectPrimaryKeyNotNullChanges"/>）。NULL の行があればその文が先に断られて名指しされるので、
    /// 一意の証明は全部が NULL 許容の一意制約も証拠に使う（<c>excludeAllNullableUniques</c> は偽）。
    /// </para>
    /// <para>
    /// DB の計算列の NULL 許容を変える文は計画に無い（差分の計算列の項目は NULL 許容を運ばず、主キーの NOT NULL 化も計算列には足さない）。
    /// DB で NULL 許容の計算列を入れる付与は、その列が NULL の行で付与そのものが断られうる（計算列を主キーへ入れられる Oracle の仮想列・
    /// PostgreSQL の STORED の生成列）ので、DB の今のキーで一意と言えても証明しない。NOT NULL の計算列と、DB の今の主キーに入っている計算列
    /// （<see cref="ColumnNullability.AllowsNull"/> が偽）は数えない。
    /// </para>
    /// </remarks>
    internal static bool PrimaryKeyHoldsInLiveRows(
        Entity? liveTable,
        string table,
        IReadOnlyList<string> columns,
        IReadOnlyDictionary<ColumnId, string> typeDecidingColumns
    ) =>
        liveTable is not null
        && !liveTable.Columns.Any(l =>
            l.IsComputed
            && ColumnNullability.AllowsNull(l)
            && columns.Any(c => SchemaNames.AreSame(l.Name, c))
        )
        && HoldsInLiveRows(
            liveTable,
            table,
            columns,
            typeDecidingColumns,
            excludeAllNullableUniques: false
        );

    /// <summary>この主キー変更項目が新しい主キー列を持つか（＝付与フェーズを要するか）</summary>
    internal static bool HasNewPrimaryKeyColumns(SchemaDiffItem item) =>
        item.Entity?.Columns.Any(c => c.IsPrimaryKey) == true;

    /// <summary>
    /// 外部キーが参照先の旧主キー（live の主キー）に支えられているか（主キーを外すと巻き込まれるか）
    /// </summary>
    /// <remarks>
    /// 判定は <see cref="CanSupportForeignKey"/>（同じ列集合か、MySQL では旧主キーの先頭の列だけを参照する非標準キーの外部キーも）。
    /// 一意制約を参照する外部キーは巻き込まれない。参照先が live に無ければ支えられているとみなす。
    /// </remarks>
    internal static bool DependsOnOldPrimaryKey(
        NameLookup<Entity> liveByName,
        SyncDialectCapabilities capabilities,
        string parentTable,
        IReadOnlyList<string> referencedColumns
    )
    {
        if (!liveByName.TryGet(parentTable, out var liveParent))
        {
            return true;
        }

        return CanSupportForeignKey(
            capabilities,
            [.. liveParent.GetPrimaryKeyColumnsInOrder().Select(c => c.Name)],
            referencedColumns
        );
    }

    /// <summary>外部キーの子列が、索引の先頭の列とちょうど同じ集合か</summary>
    /// <remarks>
    /// MySQL は外部キーの子列を先頭に持つ索引を要し、それが消える索引しか無いと索引を外せない（エラー 1553）。
    /// 別の索引が支えている場合も外し直すことになるが、外部キーを外して付け直すだけなので害は無い。
    /// </remarks>
    internal static bool IsLeadingPrefix(
        IReadOnlyList<string> indexColumns,
        IReadOnlyList<ForeignKeyColumnNamePair> columnPairs
    )
    {
        if (indexColumns.Count < columnPairs.Count)
        {
            return false;
        }

        var leading = indexColumns.Take(columnPairs.Count).ToHashSet(SchemaNames.Comparer);
        return ForeignKeyColumnPairResolver.ChildColumns(columnPairs).All(leading.Contains);
    }

    /// <summary>
    /// 端の型がこの同期で決まる組のうち、同期後（その型を当てた後）の両端の型で、外部キーを足す文を DB が問題なく受けるとは言い切れない組が
    /// ある外部キーか（知らせの判定）
    /// </summary>
    /// <param name="fk">live の外部キー</param>
    /// <param name="childTable">子表</param>
    /// <param name="parentTable">親表</param>
    /// <param name="typeDecidingColumns">この同期で型が決まる列（<see cref="PostSyncSchema.TypeDecidingColumns"/>）</param>
    /// <param name="capabilities">型の比較に使う方言のケーパビリティ</param>
    /// <remarks>
    /// <para>
    /// 判定は組単位で、答えは <see cref="SyncDialectCapabilities.ForeignKeyAdditionVerdictOf"/>（受けて行も入ると測った組でなければ真）。外して
    /// 付け直してよいかは別の問いで、<see cref="CannotReaddWithPostSyncTypes"/> が答える（Oracle の CHAR の長さ違いは、知らせるが付け直せる）。
    /// </para>
    /// <para>
    /// 型の決まらない端は live の型で比べる。どちらの端の型も決まらない組は数えない（DB が今の両端の型のまま受け入れている）。
    /// 外部キー単位で見ると、複合外部キーのほかの組の型を変えたとき、DB が受け入れている型の違う組まで食い違いに数え、外部キーを
    /// 外し直さずに主キーの解除・列の変更を必ず失敗させる。
    /// </para>
    /// </remarks>
    internal static bool HasPostSyncTypeMismatch(
        ResolvedForeignKeyRelationship fk,
        string childTable,
        string parentTable,
        IReadOnlyDictionary<ColumnId, string> typeDecidingColumns,
        SyncDialectCapabilities capabilities
    ) =>
        AnyDecidedPair(
            fk,
            childTable,
            parentTable,
            typeDecidingColumns,
            (child, parent) =>
                capabilities.ForeignKeyAdditionVerdictOf(child, parent)
                != ForeignKeyAdditionVerdict.Accepts
        );

    /// <summary>
    /// 端の型がこの同期で決まる組のうち、同期後の両端の型で必ず付け直せるとは言えない組がある外部キーか
    /// （<see cref="SyncDialectCapabilities.CanReaddForeignKeyTypes"/>）
    /// </summary>
    /// <param name="fk">live の外部キー</param>
    /// <param name="childTable">子表</param>
    /// <param name="parentTable">親表</param>
    /// <param name="typeDecidingColumns">この同期で型が決まる列（<see cref="PostSyncSchema.TypeDecidingColumns"/>）</param>
    /// <param name="capabilities">方言のケーパビリティ</param>
    /// <remarks>
    /// 真の外部キーは外さない。同じ答えを、外し直し（<see cref="Scheduling.UnreaddableConstraints"/>）・外し直しの警告
    /// （<see cref="Assessment.AssessmentRules.WarnDetachedForeignKeysAtRisk"/>）・外し直す方言の必ず断られる文
    /// （<see cref="Assessment.Refusals.FindCertain"/>）が読む。3 つの答えが割れると、外さずに残した外部キーに断られる文を前寄せせず、
    /// その間に外した制約が消えたまま残る。数える組の決まりは <see cref="HasPostSyncTypeMismatch"/> と同じ。
    /// </remarks>
    internal static bool CannotReaddWithPostSyncTypes(
        ResolvedForeignKeyRelationship fk,
        string childTable,
        string parentTable,
        IReadOnlyDictionary<ColumnId, string> typeDecidingColumns,
        SyncDialectCapabilities capabilities
    ) =>
        AnyDecidedPair(
            fk,
            childTable,
            parentTable,
            typeDecidingColumns,
            (child, parent) => !capabilities.CanReaddForeignKeyTypes(child, parent)
        );

    /// <summary>live の外部キーの、端の型がこの同期で決まる組のうち、同期後の型（子・親）が条件に当たる組があるか</summary>
    private static bool AnyDecidedPair(
        ResolvedForeignKeyRelationship fk,
        string childTable,
        string parentTable,
        IReadOnlyDictionary<ColumnId, string> typeDecidingColumns,
        Func<string, string, bool> matches
    )
    {
        return fk.ColumnPairs.Any(pair =>
        {
            var child = PostSyncType(fk.Child, childTable, pair.ChildColumn);
            var parent = PostSyncType(fk.Parent, parentTable, pair.ParentColumn);

            // どちらの端の型も決まらない組は、DB が今の両端の型のまま受け入れている
            return (child.Decided || parent.Decided) && matches(child.Type, parent.Type);
        });

        (string Type, bool Decided) PostSyncType(Entity entity, string table, string name) =>
            typeDecidingColumns.TryGetValue(PlanIdentity.ColumnKey(table, name), out var decided)
                ? (decided, true)
                : (ColumnTypeOf(entity, name), false);
    }

    /// <summary>主キーが変わる表を参照する外部キーの被参照列が、同期後も候補キーであることを証明できるか</summary>
    /// <remarks>
    /// 根拠は「同期後の主キーが被参照列集合とちょうど一致」か「同期後に同じ列集合の一意制約が在る」のいずれか。
    /// 被参照列が新主キーに含まれていても他の列と複合になっていれば主キーは根拠にならない
    /// （(id) → (id, code) の拡張は 4 方言中 3 方言で再 ADD が失敗する）。
    /// 一意制約はモデルの正本（Entity.UniqueConstraints）から同期後の集合を厳密に合成して判定するため、
    /// 「自然キー UNIQUE を持つ表の主キー付け替え」は誤警告しない。証明できない構成は
    /// （一意インデックス等で実際には通ることがあっても）警告する＝実行は止めない安全側へ倒す。
    /// 比べるのは列の集合で、どの方言でも並びを問わない（参照する列の並びがキーの並びと一致しないと外部キーを作れない
    /// 方言では、計画が付け直しを参照先の同期後のキーの並びへ並べ替える＝<see cref="Scheduling.ForeignKeyPairOrder"/>）。
    /// </remarks>
    internal static bool StaysCandidateKey(
        IReadOnlyList<string>? newPkColumns,
        IReadOnlyDictionary<string, IReadOnlySet<string>> postSyncUniques,
        string parentTable,
        IReadOnlyList<string> referencedColumns
    ) =>
        (
            newPkColumns is not null
            && string.Equals(
                UniqueConstraintNaming.ColumnSetSignature(newPkColumns),
                UniqueConstraintNaming.ColumnSetSignature(referencedColumns),
                StringComparison.Ordinal
            )
        )
        || (
            postSyncUniques.TryGetValue(parentTable, out var signatures)
            && signatures.Contains(UniqueConstraintNaming.ColumnSetSignature(referencedColumns))
        );

    /// <summary>
    /// 表を作る文が作る一意制約の実効名（主キーと同じ列の一意制約を持てない方言で省く一意制約を除く）
    /// </summary>
    /// <param name="definition">作る表の定義</param>
    /// <param name="names">図全体で決めた一意制約の名前（無ければ <c>null</c>）</param>
    /// <param name="capabilities">方言の宣言</param>
    internal static IEnumerable<string> CreatedUniqueConstraintNames(
        Entity definition,
        IReadOnlyDictionary<UniqueConstraint, string>? names,
        SyncDialectCapabilities capabilities
    )
    {
        var primaryKey = definition.GetPrimaryKeyColumnsInOrder().Select(c => c.Name).ToList();

        return UniqueConstraintNaming
            .ResolveAll(definition, names, capabilities.IdentifierLengthLimit)
            .Where(u =>
                capabilities.SupportsUniqueConstraintOnPrimaryKey
                || !UniqueConstraintNaming.IsSameColumnList(primaryKey, u.ColumnNames)
            )
            .Select(u => u.Name);
    }

    /// <summary>
    /// 新しい主キーの列のうち、DB が主キーへ入れられない計算列（方言の宣言
    /// <see cref="SyncDialectCapabilities.ComputedColumnInPrimaryKey"/>。DB の今の列を返す）
    /// </summary>
    /// <param name="table">表</param>
    /// <param name="primaryKey">新しい主キーの列</param>
    /// <param name="live">DB の今の図</param>
    /// <param name="capabilities">方言の宣言</param>
    /// <param name="context">計画の文脈（仮想の生成列の事実。事実の無い生成列は数えない）</param>
    /// <remarks>DB の今の主キーに在る計算列は数えない（DB が持てている）。</remarks>
    internal static IReadOnlyList<Column> ColumnsRefusedInPrimaryKey(
        string table,
        IReadOnlyList<string> primaryKey,
        LiveSchema live,
        SyncDialectCapabilities capabilities,
        SyncPlanContext? context
    )
    {
        var treatment = capabilities.ComputedColumnInPrimaryKey;

        if (
            treatment == ComputedColumnInPrimaryKey.Accepted
            || !live.Tables.TryGet(table, out var liveTable)
        )
        {
            return [];
        }

        var current = liveTable.GetPrimaryKeyColumnsInOrder().Select(c => c.Name).ToList();

        return
        [
            .. primaryKey
                .Select(name =>
                    liveTable.Columns.FirstOrDefault(c => SchemaNames.AreSame(c.Name, name))
                )
                .OfType<Column>()
                .Where(c =>
                    c.IsComputed
                    && !current.Any(name => SchemaNames.AreSame(name, c.Name))
                    && treatment switch
                    {
                        ComputedColumnInPrimaryKey.RefusedWhenNullable =>
                            ColumnNullability.AllowsNull(c),
                        ComputedColumnInPrimaryKey.RefusedWhenVirtual =>
                            context?.VirtualGeneratedColumns.Any(v =>
                                SchemaNames.AreSame(v.TableName, table)
                                && SchemaNames.AreSame(v.ColumnName, c.Name)
                            ) == true,
                        _ => false,
                    }
                ),
        ];
    }

    /// <summary>
    /// 作れない方言で、この外部キーの付け直しが必ず失敗するか（参照アクション <c>SET NULL</c> で、子の列が同期後に NOT NULL）
    /// </summary>
    internal static bool BlocksSetNullRebuild(
        ResolvedForeignKeyRelationship fk,
        string childTable,
        SyncDialectCapabilities capabilities,
        Func<Entity, string, string, bool> postSyncNullable
    ) =>
        capabilities.SetNullRequiresNullableChildColumn
        && UsesSetNull(fk.Relationship, capabilities)
        && PostSyncNotNullChildColumns(fk, childTable, postSyncNullable).Count > 0;

    /// <summary>live の外部キーの子の列のうち、同期後に NOT NULL のもの（宣言順）</summary>
    internal static List<string> PostSyncNotNullChildColumns(
        ResolvedForeignKeyRelationship fk,
        string childTable,
        Func<Entity, string, string, bool> postSyncNullable
    ) =>
        [
            .. fk
                .ColumnPairs.Select(p => p.ChildColumn)
                .Where(column => !postSyncNullable(fk.Child, childTable, column)),
        ];

    /// <summary>方言が書く参照アクション（ON DELETE か ON UPDATE）が <c>SET NULL</c> か</summary>
    internal static bool UsesSetNull(
        Relationship relationship,
        SyncDialectCapabilities capabilities
    ) =>
        capabilities.EffectiveOnDelete(relationship.OnDelete) == ForeignKeyReferentialAction.SetNull
        || capabilities.EffectiveOnUpdate(relationship.OnUpdate)
            == ForeignKeyReferentialAction.SetNull;

    /// <summary><see cref="SyncPlanWarningKind.SetNullOnNotNullColumn"/> の警告（Detail は「制約名 (同期後に NOT NULL の子の列, …)」）</summary>
    internal static SyncPlanWarning SetNullWarning(
        string childTable,
        string constraintName,
        IReadOnlyList<string> notNullColumns
    ) =>
        new(
            SyncPlanWarningKind.SetNullOnNotNullColumn,
            childTable,
            $"{constraintName} ({string.Join(", ", notNullColumns)})"
        );

    /// <summary>2 つの列名集合が（順序・大文字小文字を無視して）ちょうど一致するか</summary>
    internal static bool IsSameColumnSet(IEnumerable<string> left, IEnumerable<string> right) =>
        string.Equals(
            UniqueConstraintNaming.ColumnSetSignature(left),
            UniqueConstraintNaming.ColumnSetSignature(right),
            StringComparison.Ordinal
        );

    /// <summary>エンティティの列の型（列名は <see cref="SchemaNames"/> の規則で引く。列が無ければ空文字列）</summary>
    /// <remarks>
    /// live の列の型（DB が今受け入れている型）・図の列の型を読む箇所が通す。この同期で型が決まる列の新しい型は
    /// <see cref="PostSyncSchema.TypeDecidingColumns"/> が決め、ここでは読まない。
    /// </remarks>
    internal static string ColumnTypeOf(Entity entity, string column) =>
        entity.Columns.FirstOrDefault(c => SchemaNames.AreSame(c.Name, column))?.DataType
        ?? string.Empty;

    /// <summary>親のキー（主キー・一意制約）が、その列を参照する外部キーを支えうるか（DB がそのキーの削除を外部キーで断るか）</summary>
    /// <param name="capabilities">方言のケーパビリティ</param>
    /// <param name="keyColumns">キーの構成列（主キーは実効順・一意制約は宣言順）</param>
    /// <param name="referencedColumns">外部キーが参照する親の列</param>
    /// <remarks>
    /// <para>
    /// 参照する列と同じ列の集合を持つキーは、どの方言でも支える。外部キーが参照先の索引の先頭の列を要する方言
    /// （<see cref="SyncDialectCapabilities.ForeignKeyRequiresLeadingIndex"/>＝MySQL）では、参照する列を先頭に並べるもっと長いキーも
    /// 支えうる（8.0 系や restrict_fk_on_non_standard_key=OFF で作れる非標準キーの外部キー。ほかに支える索引が無いと、そのキーの
    /// 削除がエラー 1553 になる）。
    /// </para>
    /// <para>
    /// 判定はここの 1 か所で、一意制約の削除の警告（<see cref="Assessment.AssessmentRules.WarnUniqueConstraintDropsBreakingForeignKeys"/>）・
    /// 主キーの変更の外し直し（<see cref="DependsOnOldPrimaryKey"/> と、新しい主キーへ付け直す一意制約の枝）が通す。写しが割れると、警告を
    /// 飛ばした外部キーを外し直しも付け直さない。前寄せ（<see cref="Assessment.Refusals.FindCertain"/>）のキーの削除の判定はこれを通さず、
    /// 方言の区分 <see cref="SyncDialectCapabilities.ForeignKeySupportAfterKeyDrop"/> だけで決める（MySQL では、参照する列 (a, b) の外部キーに
    /// 並びの違う (b, a) の削除は前寄せせず、警告だけが出る）。付け直せるか（候補キーの証明＝<see cref="StaysCandidateKey"/>）は
    /// 別の判定で、列の集合の完全一致のまま（非標準キーへの付け直しは証明しない）。
    /// </para>
    /// </remarks>
    internal static bool CanSupportForeignKey(
        SyncDialectCapabilities capabilities,
        IReadOnlyList<string> keyColumns,
        IReadOnlyList<string> referencedColumns
    ) =>
        IsSameColumnSet(keyColumns, referencedColumns)
        || capabilities.ForeignKeyRequiresLeadingIndex
            && keyColumns.Count > referencedColumns.Count
            && IsSameColumnSet(keyColumns.Take(referencedColumns.Count), referencedColumns);
}
