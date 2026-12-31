using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider.Sync.State;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider.Sync.Assessment;

/// <summary>
/// 計画の文の並びのうち、計画が残す外部キーに阻まれて DB に断られる文の判定（前寄せする文を <see cref="FindCertain"/> が選ぶ）
/// </summary>
/// <remarks>
/// <para>
/// 文の並びは DB の今の図から歩いた結果（<see cref="PlanWalk"/>）で受け、同期後の事実は計画の事実（<see cref="AssessmentFacts.PostSync"/>）
/// から読む。文の並び・状態・事実を書き換えない。
/// </para>
/// <para>
/// 制約 1 つと事実で決まる述語は、選択と評価の規則と共有する（<see cref="PlanFacts.HasPostSyncTypeMismatch"/>・
/// <see cref="PlanFacts.UsesSetNull"/>・<see cref="PlanFacts.ColumnTypeOf"/>）。キーの削除の判定は、支えうるかの判定（<see cref="PlanFacts.CanSupportForeignKey"/>）を
/// 通さず、方言の区分 <see cref="SyncDialectCapabilities.ForeignKeySupportAfterKeyDrop"/> で読む <c>SupportsAfterKeyDrop</c> だけで決める。
/// </para>
/// </remarks>
internal static class Refusals
{
    /// <summary>
    /// 計画が残す外部キーに阻まれて断られる文のうち、必ず断られるものを先に、文の並びの順で最初のもの（キーの削除は、同じ外部キーを支えうるキーの削除の組）
    /// </summary>
    /// <param name="walk">文の並びを DB の今の図から歩いた結果</param>
    /// <param name="facts">計画の事実（DB の今の図があること）</param>
    /// <returns>先頭へ移す文と、その判定（断られる文が無ければ <c>null</c>）</returns>
    /// <remarks>
    /// <para>
    /// 残す外部キー：DB の今の外部キーのうち、文の並びのどの外部キーを外す文も外さないもの（外す文が外す外部キーは、その位置の状態から引く
    /// ＝<see cref="ConstraintState.FindDropped"/>）。残す外部キーが無ければ何も移さない。
    /// </para>
    /// <para>
    /// 判定は確かさ（<see cref="RefusalGrade"/>）を持つ。DB が必ず断ると分かる文は <see cref="RefusalGrade.Certain"/>、測っていない事実のために
    /// 断られるとみなす文は <see cref="RefusalGrade.Presumed"/>。選ぶ順は、必ず断られる 1 文（下の 1〜3 を並びの順）→ 必ず断られる両端の変更の組（4）→
    /// 断られるとみなす 1 文 → 断られるとみなす組。断られるとみなす文を先に移すと、それが DB で通ったときに、後ろの必ず断られる文の前で外した
    /// 制約が消えたまま残るため。断られるとみなす文は、前提（元の並びで前にある、同じキー・同じ列に触る制約を外す文）を連れて移し、連れられない
    /// 前提を持つ文は移さずに次の候補を見る（<see cref="MoveFirstPrerequisites"/>）。どれも移せなければ何も移さない。
    /// </para>
    /// <para>断られる文：</para>
    /// <list type="number">
    /// <item>
    /// キーの削除（一意制約を外す文・主キーを外す文）：残す外部キーのうち、その表を親に持ち、支えるキー（DB の今の主キーと一意制約の
    /// うち、方言の区分 <see cref="SyncDialectCapabilities.ForeignKeySupportAfterKeyDrop"/> で支えるもの＝結び付いたキー 1 つの方言は
    /// 列集合が同じキー、索引が支える方言は参照する列を同じ並びで先頭に持つキー）にこの文のキーが入るもの。支えるキー（索引が支える方言の
    /// 残るキーは、参照する列と列も並びも同じキーだけを数える）が文の並びで全部外れるなら、移すのはその外部キーを支えるキーを外す文の全部
    /// （並びの順）を、後ろで付け直すキーの削除が最後に来るように安定に並べたもの（必ず断られる）。ほかの支えるキーが残るなら、結び付いたキー
    /// 1 つの方言（<see cref="ForeignKeySupportAfterKeyDrop.BoundKey"/>）で外部キーがこの文のキーに結び付いているとき（取込の事実
    /// <see cref="SyncPlanContext.ForeignKeyBindings"/>）だけ、この文 1 つを移す（必ず断られる。事実が無ければ結び付いているとみなす＝断られるとみなす）。
    /// 外部キーの列に先頭の索引が要る方言（<see cref="SyncDialectCapabilities.ForeignKeyRequiresLeadingIndex"/>）では、残す外部キーのうち
    /// その表を子に持ち、子の列（列の組の並び）をこの文のキーが同じ並びで先頭に持ち、それを先頭に持つキーがほかに残らないものも数え、
    /// 子の列を先頭に持つその表のキーを外す文の全部を同じく並べて移す（取込が持ち帰らない一意でない索引が支えうるので、断られるとみなす）。
    /// </item>
    /// <item>
    /// 列の型の変更（この同期で型が決まる列の、列を変える文）：列の変更で外部キーを外し直す方言
    /// （<see cref="SyncDialectCapabilities.AlterColumnRequiresForeignKeyRebuild"/>）は、その列を端に持つ残す外部キーの両端が同期後に
    /// 食い違う（必ず断られる）。ほかの方言は、その列を含む組の相手の端の DB の今の型と、その列の新しい型の組の宣言の答え
    /// （<see cref="SyncDialectCapabilities.ForeignKeyTypeVerdictOf"/>）で、断る組があれば必ず断られ、分からない組だけなら断られるとみなす
    /// （受ける組＝Oracle・PostgreSQL の小数の精度の違いなどは数えない）。
    /// </item>
    /// <item>
    /// 列を変える文で、SET NULL の子の列を NOT NULL にできない方言
    /// （<see cref="SyncDialectCapabilities.SetNullRequiresNullableChildColumn"/>）の、DB の今は NULL を許し変更後は NOT NULL の列を、
    /// 残す SET NULL の外部キーが子の列に持つ（必ず断られる。同じ文の型の変更が断られるとみなす文なら、こちらを採る）。
    /// </item>
    /// <item>
    /// 列の変更で外部キーを外し直さない方言だけ：両端の変更の組（どちらも型が決まる列を変える 2 つの文で、残す外部キーの組の両端がその 2 列。
    /// 新しい型どうしの組の宣言の答えで、2 と同じく確かさを決める）。移すのはその 2 文を並びの順。
    /// </item>
    /// </list>
    /// <para>
    /// 付け直すか：外す文と同じ対（<see cref="SyncStep.Pair"/>）を持つ付ける文が並びのどこかに在るか。対は作り直しを展開した外す文と付ける文、
    /// 暗黙の外し直しと付け直し、新しい列を持つ主キーの変更の解除と付与が持つ。名前は比べない（差分の列の並びの段が畳む、名前の変わる
    /// 一意制約の作り直しも付け直す）。付与の無い主キーの解除と、利用者が別々に選んだ削除は付け直さない。
    /// </para>
    /// </remarks>
    public static CertainRefusal? FindCertain(PlanWalk walk, AssessmentFacts facts)
    {
        // 必ず断られる 1 文があればそれを、無ければ必ず断られる両端の変更の組、断られるとみなす 1 文、断られるとみなす組の順に選ぶ
        // （断られるとみなす文を先に移すと、それが DB で通ったときに後ろの必ず断られる文の前で外した制約が消えたまま残る）。断られるとみなす
        // 文は、前提の制約を外す文を連れて移せるものだけを選ぶ
        var candidates = Candidates(walk, facts);

        return candidates.Singles.FirstOrDefault(r => r.Grade == RefusalGrade.Certain)
            ?? candidates.Pairs.FirstOrDefault(r => r.Grade == RefusalGrade.Certain)
            ?? candidates
                .Singles.Concat(candidates.Pairs)
                .Where(r => r.Grade == RefusalGrade.Presumed)
                .Select(r => MoveFirstPrerequisites.Carry(r, walk, facts))
                .FirstOrDefault(r => r is not null);
    }

    /// <summary>
    /// 計画が残す外部キーに阻まれて必ず断られる列の変更の文の位置と、阻む外部キー（両端の変更の組は 2 つ目の文）
    /// </summary>
    /// <param name="walk">文の並びを DB の今の図から歩いた結果</param>
    /// <param name="facts">計画の事実（DB の今の図があること）</param>
    /// <remarks>
    /// 前寄せ（<see cref="FindCertain"/>）と同じ候補のうち、等級 <see cref="RefusalGrade.Certain"/> の列の変更の全部。
    /// </remarks>
    public static IReadOnlyDictionary<int, ResolvedForeignKeyRelationship> FindCertainColumnChanges(
        PlanWalk walk,
        AssessmentFacts facts
    )
    {
        var candidates = Candidates(walk, facts);
        var found = new Dictionary<int, ResolvedForeignKeyRelationship>();

        foreach (var refusal in candidates.Singles.Concat(candidates.Pairs))
        {
            var index = refusal.Moved[^1];

            if (
                refusal.Grade == RefusalGrade.Certain
                && refusal.BlockingForeignKey is { } blocking
                && walk.Positions[index].Step is AlterColumnStep
            )
            {
                found.TryAdd(index, blocking);
            }
        }

        return found;
    }

    /// <summary>
    /// 計画が残す外部キーに阻まれて断られる文の候補（文ごとの判定を並びの順に、両端の変更の組を組の順に。等級は問わない）
    /// </summary>
    /// <param name="walk">文の並びを DB の今の図から歩いた結果</param>
    /// <param name="facts">計画の事実（DB の今の図があること）</param>
    /// <remarks>
    /// 判定の定義は <see cref="FindCertain"/> の remarks。両端の変更の組は、列の変更で外部キーを外し直さない方言だけで数える（外し直す方言は空）。
    /// </remarks>
    private static RefusalCandidates Candidates(PlanWalk walk, AssessmentFacts facts)
    {
        var live = facts.Live!;
        var capabilities = facts.Capabilities;
        var positions = walk.Positions;

        // 前寄せはキーを 1 つずつ外す方言だけで走るので、その方言は区分を宣言する（宣言しないのはテーブル再構築の方言）
        var support =
            capabilities.ForeignKeySupportAfterKeyDrop
            ?? throw new InvalidOperationException(
                "A dialect that runs DDL without transactions must declare ForeignKeySupportAfterKeyDrop."
            );

        // 残す外部キー（文の並びのどの外す文も外さない DB の今の外部キー）
        var droppedLive = new HashSet<ResolvedForeignKeyRelationship>(
            positions
                .Where(p => p.Step is DropForeignKeyStep)
                .Select(p => p.Before.FindDropped((DropForeignKeyStep)p.Step)?.Live)
                .OfType<ResolvedForeignKeyRelationship>(),
            ReferenceEqualityComparer.Instance
        );
        var retained = live
            .ForeignKeys.Where(fk => !droppedLive.Contains(fk))
            .Select(fk => new RetainedForeignKey(
                fk,
                SchemaDiffService.NormalizeTable(fk.Child),
                SchemaDiffService.NormalizeTable(fk.Parent)
            ))
            .ToList();

        if (retained.Count == 0)
        {
            return new RefusalCandidates([], []);
        }

        var typeDecidingColumns = facts.PostSync.TypeDecidingColumns;

        // 文の並びで外れるキー（一意制約は識別・主キーは表）
        var droppedUniques = positions
            .Select(p => p.Step)
            .OfType<DropUniqueConstraintStep>()
            .Select(UniqueIdOf)
            .ToHashSet();
        var droppedPrimaryKeys = positions
            .Select(p => p.Step)
            .OfType<DropPrimaryKeyStep>()
            .Select(s => SchemaNames.ToStoredForm(s.TableName))
            .ToHashSet(SchemaNames.Comparer);

        // 文ごとの判定（並びの順）と、外し直さない方言だけの両端の変更の組
        var singles = new List<CertainRefusal>();

        foreach (var position in positions)
        {
            var refusal = position.Step switch
            {
                DropUniqueConstraintStep or DropPrimaryKeyStep => KeyDropRefusal(position),
                AlterColumnStep alter => AlterColumnRefusal(position.Index, alter),
                _ => null,
            };

            if (refusal is not null)
            {
                singles.Add(refusal);
            }
        }

        return new RefusalCandidates(
            singles,
            capabilities.AlterColumnRequiresForeignKeyRebuild ? [] : PairChangeRefusals()
        );

        // キーの削除が、残す外部キーを支えうるキーを最後まで外す組に入るなら、その組
        CertainRefusal? KeyDropRefusal(WalkPosition position)
        {
            var table = SchemaNames.ToStoredForm(
                position.Step is DropPrimaryKeyStep primary
                    ? primary.TableName
                    : ((DropUniqueConstraintStep)position.Step).TableName
            );
            var owner = live.Tables.TryGet(table, out var found) ? found : null;

            if (owner is null)
            {
                return null;
            }

            var ownerTable = SchemaDiffService.NormalizeTable(owner);
            var keys = SupportingKeyCandidates(
                owner,
                ownerTable,
                capabilities.IdentifierLengthLimit
            );
            var droppedKey = position.Step is DropUniqueConstraintStep uniqueDrop
                ? keys.FindIndex(k => !k.Primary && k.UniqueKey == UniqueIdOf(uniqueDrop))
                : keys.FindIndex(k => k.Primary);

            if (droppedKey < 0)
            {
                return null;
            }

            // 外部キーごとの答えのうち、必ず断られるものを先に選ぶ（無ければ断られるとみなす最初のもの）
            CertainRefusal? presumedDrop = null;

            foreach (var fk in retained.Where(fk => SchemaNames.AreSame(fk.Parent, ownerTable)))
            {
                var referenced = ForeignKeyColumnPairResolver
                    .ParentColumns(fk.Relationship.ColumnPairs)
                    .ToList();
                var supporters = Enumerable
                    .Range(0, keys.Count)
                    .Where(i =>
                        SupportsAfterKeyDrop(support, keys[i].Columns, referenced, remaining: false)
                    )
                    .ToList();

                if (!supporters.Contains(droppedKey))
                {
                    continue;
                }

                // 残るキーが支えるかは、外すキーが支えうるかより狭く数える（多めに数えると断られる削除を見逃す）
                var remains = Enumerable
                    .Range(0, keys.Count)
                    .Any(i =>
                        SupportsAfterKeyDrop(support, keys[i].Columns, referenced, remaining: true)
                        && (
                            keys[i].Primary
                                ? !droppedPrimaryKeys.Contains(ownerTable)
                                : !droppedUniques.Contains(keys[i].UniqueKey!)
                        )
                    );

                if (remains)
                {
                    // ほかの支えうるキーが残る：結び付いたキー 1 つが外部キーを支える方言では、この文のキーに結び付いていれば
                    // この文だけが断られる。結びの事実が無ければ結び付いているとみなす（断られるとみなす文）
                    if (support != ForeignKeySupportAfterKeyDrop.BoundKey)
                    {
                        continue;
                    }

                    var bound = BoundKeyOf(fk, keys);

                    if (bound is not null && bound != droppedKey)
                    {
                        continue;
                    }

                    var single = new CertainRefusal(
                        [position.Index],
                        fk.Relationship,
                        IsReadded(position.Step) ? 1 : 0,
                        position.Step is DropUniqueConstraintStep && IsReadded(position.Step)
                            ? position.Index
                            : null,
                        bound is null ? RefusalGrade.Presumed : RefusalGrade.Certain
                    );

                    if (single.Grade == RefusalGrade.Certain)
                    {
                        return single;
                    }

                    presumedDrop ??= single;
                    continue;
                }

                // 組：文の並びのうち、支えうるキーを外す文（一意制約を外す文と主キーを外す文）。結び付いたキー 1 つが外部キーを支える
                // 方言でも結びの事実は読まず、全部を組にする（保守側（前寄せ）。DB が断るのは結んだキーの削除だけなので、組から一意制約の
                // 作り直しを取り下げても、結んだキーが主キーなら次の周でその解除が単独で先頭へ移り、同期は何も変えずに断られる。取り下げの
                // 名指しの文面はこの場合を書く）
                var group = positions
                    .Where(p =>
                        p.Step switch
                        {
                            DropPrimaryKeyStep drop => SchemaNames.AreSame(
                                SchemaNames.ToStoredForm(drop.TableName),
                                ownerTable
                            ) && supporters.Any(i => keys[i].Primary),
                            DropUniqueConstraintStep drop => SchemaNames.AreSame(
                                SchemaNames.ToStoredForm(drop.TableName),
                                ownerTable
                            ) && supporters.Any(i => keys[i].UniqueKey == UniqueIdOf(drop)),
                            _ => false,
                        }
                    )
                    .Select(p => p.Index)
                    .ToList();

                return GroupRefusal(group, fk, RefusalGrade.Certain);
            }

            if (presumedDrop is not null || !capabilities.ForeignKeyRequiresLeadingIndex)
            {
                return presumedDrop;
            }

            // 子の端：外部キーの列に先頭の索引が要る方言で、外すキーを子の表に持つ残す外部キーの子の列（列の組の並び）を、外すキーが同じ
            // 並びで先頭に持ち、それを先頭に持つキーがほかに残らない。取込が持ち帰らない一意でない索引が支えうるので、断られるとみなす
            foreach (var fk in retained.Where(fk => SchemaNames.AreSame(fk.Child, ownerTable)))
            {
                var childColumns = fk.Relationship.ColumnPairs.Select(p => p.ChildColumn).ToList();

                if (!UniqueConstraintNaming.LeadsWith(keys[droppedKey].Columns, childColumns))
                {
                    continue;
                }

                var remains = keys.Any(k =>
                    UniqueConstraintNaming.LeadsWith(k.Columns, childColumns)
                    && (
                        k.Primary
                            ? !droppedPrimaryKeys.Contains(ownerTable)
                            : !droppedUniques.Contains(k.UniqueKey!)
                    )
                );

                if (remains)
                {
                    continue;
                }

                // 組：文の並びのうち、子の列を先頭に持つその表のキーを外す文
                var group = positions
                    .Where(p =>
                        p.Step switch
                        {
                            DropPrimaryKeyStep drop => SchemaNames.AreSame(
                                SchemaNames.ToStoredForm(drop.TableName),
                                ownerTable
                            )
                                && keys.Any(k =>
                                    k.Primary
                                    && UniqueConstraintNaming.LeadsWith(k.Columns, childColumns)
                                ),
                            DropUniqueConstraintStep drop => SchemaNames.AreSame(
                                SchemaNames.ToStoredForm(drop.TableName),
                                ownerTable
                            )
                                && keys.Any(k =>
                                    k.UniqueKey == UniqueIdOf(drop)
                                    && UniqueConstraintNaming.LeadsWith(k.Columns, childColumns)
                                ),
                            _ => false,
                        }
                    )
                    .Select(p => p.Index)
                    .ToList();

                return GroupRefusal(group, fk, RefusalGrade.Presumed);
            }

            return null;
        }

        // キーの削除の組の判定（後ろで付け直すキーの削除を最後へ安定に並べる）
        CertainRefusal GroupRefusal(
            List<int> group,
            RetainedForeignKey blocking,
            RefusalGrade grade
        )
        {
            var ordered = group.OrderBy(i => IsReadded(positions[i].Step) ? 1 : 0).ToList();
            var firstReaddedUnique = ordered.FindIndex(i =>
                positions[i].Step is DropUniqueConstraintStep && IsReadded(positions[i].Step)
            );

            return new CertainRefusal(
                ordered,
                blocking.Relationship,
                ordered.Count(i => IsReadded(positions[i].Step)),
                firstReaddedUnique < 0 ? null : ordered[firstReaddedUnique],
                grade
            );
        }

        // 外部キーが結び付いた親のキーの位置（取込の事実で引く。事実が無いか候補に無ければ null）
        int? BoundKeyOf(RetainedForeignKey fk, List<SupportingKey> keys)
        {
            var name = fk.Relationship.Relationship.ConstraintName;

            if (string.IsNullOrWhiteSpace(name) || facts.Context is null)
            {
                return null;
            }

            var binding = NameMatching.FindConstraint(
                [
                    .. facts.Context.ForeignKeyBindings.Where(b =>
                        SchemaNames.AreSame(b.ChildTableName, fk.Child)
                    ),
                ],
                b => b.ForeignKeyName,
                name
            );

            if (binding is null)
            {
                return null;
            }

            var bound =
                binding.BoundToPrimaryKey ? keys.Find(k => k.Primary)
                : binding.UniqueConstraintName is { } boundName
                    ? NameMatching.FindConstraint(
                        [.. keys.Where(k => !k.Primary)],
                        k => k.Name,
                        boundName
                    )
                : null;

            return bound is null ? null : keys.IndexOf(bound);
        }

        // 列を変える文が、残す外部キーに阻まれて必ず断られるなら、その 1 文
        CertainRefusal? AlterColumnRefusal(int index, AlterColumnStep alter)
        {
            var table = SchemaNames.ToStoredForm(alter.TableName);
            var liveTable = live.Tables.TryGet(table, out var found) ? found : null;
            var liveColumn = liveTable?.Columns.FirstOrDefault(c =>
                SchemaNames.AreSame(c.Name, alter.Column.Name)
            );

            if (liveColumn is null)
            {
                return null;
            }

            var column = ColumnId.Of(table, alter.Column.Name);

            // 残す外部キーの列の型を変える文（外し直しの方言は外部キー単位で同期後の両端、ほかの方言はその列を含む組の相手の端の今の型）。
            // 外し直しの方言でも、外部キーを張ったまま DB が受ける変更（宣言 ForeignKeyColumnWidening・取込の列の最大バイト数）は断られない
            // 外し直さない方言は組ごとの宣言の答えで、断る組があれば必ず断られ、分からない組だけなら断られるとみなす
            RefusalGrade? typeGrade = null;
            RetainedForeignKey? blocking = null;

            if (typeDecidingColumns.TryGetValue(column, out var newType))
            {
                if (capabilities.AlterColumnRequiresForeignKeyRebuild)
                {
                    blocking = capabilities.WidensForeignKeyColumnInPlace(
                        liveColumn.DataType,
                        newType,
                        OctetLengthOf(facts, table, liveColumn.Name)
                    )
                        ? null
                        : retained.Find(fk =>
                            Touches(fk, column)
                            && PlanFacts.CannotReaddWithPostSyncTypes(
                                fk.Relationship,
                                fk.Child,
                                fk.Parent,
                                typeDecidingColumns,
                                capabilities
                            )
                        );
                    typeGrade = blocking is null ? null : RefusalGrade.Certain;
                }
                else
                {
                    (typeGrade, blocking) = GradeOf(
                        retained.SelectMany(fk =>
                            OtherEnds(fk, column)
                                .Select(other =>
                                    (
                                        other.IsParent
                                            ? capabilities.ForeignKeyTypeVerdictOf(
                                                newType,
                                                other.LiveType
                                            )
                                            : capabilities.ForeignKeyTypeVerdictOf(
                                                other.LiveType,
                                                newType
                                            ),
                                        fk
                                    )
                                )
                        )
                    );
                }
            }

            if (typeGrade == RefusalGrade.Certain)
            {
                return new CertainRefusal([index], blocking!.Relationship, 0);
            }

            // 残す SET NULL の外部キーの子の列を NOT NULL にする（必ず断られるので、断られるとみなす型の変更より先に数える）
            if (
                capabilities.SetNullRequiresNullableChildColumn
                && ColumnNullability.AllowsNull(liveColumn)
                && !ColumnNullability.AllowsNull(alter.Column)
                && retained.Find(fk =>
                    PlanFacts.UsesSetNull(fk.Relationship.Relationship, capabilities)
                    && fk.Relationship.ColumnPairs.Any(p =>
                        ColumnId.Of(fk.Child, p.ChildColumn) == column
                    )
                )
                    is { } setNull
            )
            {
                return new CertainRefusal([index], setNull.Relationship, 0);
            }

            return typeGrade is null
                ? null
                : new CertainRefusal([index], null, 0, Grade: RefusalGrade.Presumed);
        }

        // 宣言の答えの並びの確かさと、断る答えの外部キー（断る答えがあれば必ず断られ、分からない答えだけなら断られるとみなし、
        // どちらも無ければ断られない）
        static (RefusalGrade? Grade, RetainedForeignKey? Blocking) GradeOf(
            IEnumerable<(ForeignKeyTypeVerdict Verdict, RetainedForeignKey ForeignKey)> answers
        )
        {
            RefusalGrade? grade = null;

            foreach (var (verdict, foreignKey) in answers)
            {
                if (verdict == ForeignKeyTypeVerdict.Refuses)
                {
                    return (RefusalGrade.Certain, foreignKey);
                }

                if (verdict == ForeignKeyTypeVerdict.Unknown)
                {
                    grade = RefusalGrade.Presumed;
                }
            }

            return (grade, null);
        }

        // 外部キーの組の両端を変える列の変更の組（断られる組と断られるとみなす組の全部を、組の順に）
        List<CertainRefusal> PairChangeRefusals()
        {
            var pairs = new List<CertainRefusal>();

            var alters = positions
                .Where(p => p.Step is AlterColumnStep)
                .Select(p =>
                    (
                        p.Index,
                        Column: ColumnId.Of(
                            SchemaNames.ToStoredForm(((AlterColumnStep)p.Step).TableName),
                            ((AlterColumnStep)p.Step).Column.Name
                        )
                    )
                )
                .ToList();

            for (var first = 0; first < alters.Count; first++)
            {
                if (!typeDecidingColumns.TryGetValue(alters[first].Column, out var firstType))
                {
                    continue;
                }

                for (var second = first + 1; second < alters.Count; second++)
                {
                    if (!typeDecidingColumns.TryGetValue(alters[second].Column, out var secondType))
                    {
                        continue;
                    }

                    var (grade, blocking) = GradeOf(
                        retained.SelectMany(fk =>
                            OtherEnds(fk, alters[first].Column)
                                .Where(other => other.Column == alters[second].Column)
                                .Select(other =>
                                    (
                                        other.IsParent
                                            ? capabilities.ForeignKeyTypeVerdictOf(
                                                firstType,
                                                secondType
                                            )
                                            : capabilities.ForeignKeyTypeVerdictOf(
                                                secondType,
                                                firstType
                                            ),
                                        fk
                                    )
                                )
                        )
                    );

                    if (grade is { } found)
                    {
                        pairs.Add(
                            new CertainRefusal(
                                [alters[first].Index, alters[second].Index],
                                blocking?.Relationship,
                                0,
                                Grade: found
                            )
                        );
                    }
                }
            }

            return pairs;
        }

        // このキーの削除を、同じ対を持つ付ける文が並びのどこかで付け直すか（名前は見ない＝名前の変わる作り直しも付け直す）
        bool IsReadded(SyncStep drop) =>
            drop.Pair is { } pair
            && positions.Any(p =>
                !ReferenceEquals(p.Step, drop) && ReferenceEquals(p.Step.Pair, pair)
            );
    }

    /// <summary>DB の今の列の最大バイト数（取込の事実。無ければ null）</summary>
    private static long? OctetLengthOf(AssessmentFacts facts, string table, string column) =>
        facts
            .Context?.ColumnByteLengths.FirstOrDefault(b =>
                SchemaNames.AreSame(SchemaNames.ToStoredForm(b.TableName), table)
                && SchemaNames.AreSame(b.ColumnName, column)
            )
            ?.OctetLength;

    /// <summary>一意制約を外す文の識別（表・DB の名前・列集合）</summary>
    private static UniqueConstraintId UniqueIdOf(DropUniqueConstraintStep drop) =>
        UniqueConstraintId.Of(SchemaNames.ToStoredForm(drop.TableName), drop.Name, drop.Columns);

    /// <summary>外部キーを支えうる親のキーの候補（DB の今の主キーと一意制約。主キーが先）</summary>
    private static List<SupportingKey> SupportingKeyCandidates(
        Entity owner,
        string table,
        IdentifierLengthLimit limit
    )
    {
        var keys = new List<SupportingKey>();
        var primaryKey = owner.GetPrimaryKeyColumnsInOrder().Select(c => c.Name).ToList();

        if (primaryKey.Count > 0)
        {
            keys.Add(new SupportingKey(true, null, null, primaryKey));
        }

        foreach (var unique in owner.UniqueConstraints)
        {
            if (UniqueConstraintNaming.TryResolveColumnNames(owner, unique, out var columns))
            {
                keys.Add(
                    new SupportingKey(
                        false,
                        UniqueConstraintId.Of(table, unique.Name, columns),
                        UniqueConstraintNaming.Resolve(unique.Name, table, columns, limit),
                        columns
                    )
                );
            }
        }

        return keys;
    }

    /// <summary>外部キーがこの列を端に持つか</summary>
    private static bool Touches(RetainedForeignKey fk, ColumnId column) =>
        fk.Relationship.ColumnPairs.Any(p =>
            ColumnId.Of(fk.Child, p.ChildColumn) == column
            || ColumnId.Of(fk.Parent, p.ParentColumn) == column
        );

    /// <summary>この列を含む組の、相手の端の列と DB の今の型と、相手の端が親か</summary>
    private static IEnumerable<(ColumnId Column, string LiveType, bool IsParent)> OtherEnds(
        RetainedForeignKey fk,
        ColumnId column
    )
    {
        foreach (var pair in fk.Relationship.ColumnPairs)
        {
            if (ColumnId.Of(fk.Child, pair.ChildColumn) == column)
            {
                yield return (
                    ColumnId.Of(fk.Parent, pair.ParentColumn),
                    PlanFacts.ColumnTypeOf(fk.Relationship.Parent, pair.ParentColumn),
                    true
                );
            }

            if (ColumnId.Of(fk.Parent, pair.ParentColumn) == column)
            {
                yield return (
                    ColumnId.Of(fk.Child, pair.ChildColumn),
                    PlanFacts.ColumnTypeOf(fk.Relationship.Child, pair.ChildColumn),
                    false
                );
            }
        }
    }

    /// <summary>残す外部キー（保存する形の子の表と親の表を添える）</summary>
    private sealed record RetainedForeignKey(
        ResolvedForeignKeyRelationship Relationship,
        string Child,
        string Parent
    );

    /// <summary>外部キーを支えうる親のキーの候補</summary>
    /// <param name="Primary">主キーか</param>
    /// <param name="UniqueKey">一意制約の識別（主キーは <c>null</c>）</param>
    /// <param name="Name">一意制約の実効名（名前の無い一意制約は DDL と同じ合成名・主キーは <c>null</c>）</param>
    /// <param name="Columns">構成列</param>
    private sealed record SupportingKey(
        bool Primary,
        UniqueConstraintId? UniqueKey,
        string? Name,
        IReadOnlyList<string> Columns
    );

    /// <summary>
    /// キーを外す文の判定で、親のキーが外部キーを支えるか（結び付いたキー 1 つの方言は列集合が同じキー。索引が支える方言は、残るキーなら
    /// 参照する列と列も並びも同じキー、外すキーなら参照する列を同じ並びで先頭に持つキー）
    /// </summary>
    /// <param name="support">方言の区分</param>
    /// <param name="keyColumns">キーの構成列</param>
    /// <param name="referencedColumns">外部キーが参照する列</param>
    /// <param name="remaining">残るキーとして数えるか（偽なら外すキーとして数える）</param>
    /// <remarks>
    /// <para>
    /// 残るキーは狭く、外すキーは広く数える。残るキーが支えるかを多めに数えると断られるキーの削除を見逃し、外すキーが支えうるかを少なめに
    /// 数えても同じく見逃す。MySQL 8.4 の既定は長いキーを残る支えに数えず（2026-12-03 の実測）、OFF や 8.0 で作った外部キーは長いキーだけに
    /// 支えられうる。
    /// </para>
    /// <para>
    /// 支えうるかの判定（<see cref="PlanFacts.CanSupportForeignKey"/>）より狭い。支えうるかを多めに数えても余分な警告・外し直しが出るだけ。
    /// </para>
    /// </remarks>
    internal static bool SupportsAfterKeyDrop(
        ForeignKeySupportAfterKeyDrop support,
        IReadOnlyList<string> keyColumns,
        IReadOnlyList<string> referencedColumns,
        bool remaining
    ) =>
        support switch
        {
            ForeignKeySupportAfterKeyDrop.BoundKey => PlanFacts.IsSameColumnSet(
                keyColumns,
                referencedColumns
            ),
            ForeignKeySupportAfterKeyDrop.SameColumnsInOrder => (
                remaining
                    ? keyColumns.Count == referencedColumns.Count
                    : keyColumns.Count >= referencedColumns.Count
            )
                && keyColumns
                    .Take(referencedColumns.Count)
                    .SequenceEqual(referencedColumns, SchemaNames.Comparer),
            _ => throw new ArgumentOutOfRangeException(nameof(support), support, null),
        };
}

/// <summary>必ず断られる文の判定</summary>
/// <param name="Moved">先頭へ移す文の位置（移す順）</param>
/// <param name="BlockingForeignKey">
/// 文を阻む残す外部キー（キーの削除の組と、必ず断られる列の変更。断られるとみなす列の変更と、ほかの理由で断られる文では <c>null</c>）
/// </param>
/// <param name="ReaddedDrops">組の中の、後ろで付け直すキーの削除の数（キーの削除でなければ 0）</param>
/// <param name="FirstReaddedUniqueDrop">
/// 組（付け直すキーの削除を最後へ並べた後）の最初の、後ろで付け直す一意制約を外す文の位置（無ければ <c>null</c>）
/// </param>
/// <param name="Grade">判定の確かさ（DB が必ず断ると分かっているか、分からない事実のために断られるとみなすか）</param>
internal sealed record CertainRefusal(
    IReadOnlyList<int> Moved,
    ResolvedForeignKeyRelationship? BlockingForeignKey,
    int ReaddedDrops,
    int? FirstReaddedUniqueDrop = null,
    RefusalGrade Grade = RefusalGrade.Certain
);

/// <summary>断られる文の候補（前寄せが選ぶ元）</summary>
/// <param name="Singles">文ごとの判定（文の並びの順。キーの削除は組で持つ）</param>
/// <param name="Pairs">両端の変更の組（組の順。列の変更で外部キーを外し直す方言では空）</param>
internal sealed record RefusalCandidates(
    IReadOnlyList<CertainRefusal> Singles,
    IReadOnlyList<CertainRefusal> Pairs
);

/// <summary>前寄せの判定の確かさ</summary>
internal enum RefusalGrade
{
    /// <summary>DB が必ず断る（測った事実か、取込の事実で分かる）</summary>
    Certain,

    /// <summary>
    /// 断られるとみなす（測っていない型の組・結びの事実の無い外部キー・取込が持ち帰らない索引が支えうる子の端のキー。前寄せした文が DB で
    /// 通っても、その前に外れる制約は、利用者が選んだ付け直しの無い削除だけ）
    /// </summary>
    Presumed,
}
