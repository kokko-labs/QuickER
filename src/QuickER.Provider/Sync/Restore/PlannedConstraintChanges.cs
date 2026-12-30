using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider.Sync.Restore;

/// <summary>計画が外す制約の行き先</summary>
public enum PlannedConstraintDropKind
{
    /// <summary>利用者が削除を選んだ</summary>
    Chosen,

    /// <summary>ほかの文を流す間だけ外し、同じ名前と同じ定義で付け直す</summary>
    Readded,

    /// <summary>同じ定義のまま、別の名前で付け直す</summary>
    Renamed,

    /// <summary>別の定義へ変える（<see cref="PlannedConstraintDrop.NewDefinition"/>）</summary>
    Changed,

    /// <summary>計画が外し、付け直さない（表・列と一緒に消える制約と、新しい主キーが置き換える一意制約）</summary>
    NotReadded,
}

/// <summary>計画が外す制約 1 つ</summary>
/// <param name="Constraint">外す制約（同期の前の定義）</param>
/// <param name="Kind">行き先</param>
/// <param name="NewDefinition">付ける新しい定義（<see cref="PlannedConstraintDropKind.Changed"/> だけ。ほかは <c>null</c>）</param>
public sealed record PlannedConstraintDrop(
    SchemaConstraint Constraint,
    PlannedConstraintDropKind Kind,
    SchemaConstraint? NewDefinition
);

/// <summary>計画が DB の制約に加える変更（外す制約の行き先と、選んだ追加）</summary>
/// <remarks>
/// 読むのは計画の文・由来・対だけで、DB が断る理由も、差分の項目の印（<c>PlanMark</c>）も読まない。断られる理由が増えても、ここは直さなくてよい。
/// </remarks>
public sealed class PlannedConstraintChanges
{
    private PlannedConstraintChanges(
        IReadOnlyList<PlannedConstraintDrop> drops,
        IReadOnlyList<SchemaConstraint> chosenAdds
    )
    {
        Drops = drops;
        ChosenAdds = chosenAdds;
    }

    /// <summary>外す制約（文の順）</summary>
    public IReadOnlyList<PlannedConstraintDrop> Drops { get; }

    /// <summary>同期が途中で止まったら戻す対象になりうる、外す制約（文の順。利用者が削除だけを選んだ制約は含まない）</summary>
    /// <remarks>
    /// 外部キーの名前だけを変える変更は、差分では削除と追加の 2 項目になる。同じ定義の選んだ追加がある削除は、別の名前で付け直す制約として返す
    /// （止まった後の一覧が、同じ形を選んだ削除に数えないのと同じ）。
    /// </remarks>
    public IReadOnlyList<PlannedConstraintDrop> RestorableDrops
    {
        get
        {
            var adds = ChosenAdds.ToList();
            var restorable = new List<PlannedConstraintDrop>();

            foreach (var drop in Drops)
            {
                if (drop.Kind != PlannedConstraintDropKind.Chosen)
                {
                    restorable.Add(drop);
                    continue;
                }

                var index = adds.FindIndex(add => add.HasSameDefinition(drop.Constraint));

                if (index >= 0)
                {
                    adds.RemoveAt(index);
                    restorable.Add(drop with { Kind = PlannedConstraintDropKind.Renamed });
                }
            }

            return restorable;
        }
    }

    /// <summary>利用者が選んだ、制約の追加（作り直しの新しい定義を含む。表の追加と表の作り直しが作る制約は含まない）</summary>
    internal IReadOnlyList<SchemaConstraint> ChosenAdds { get; }

    /// <summary>計画の文から作る</summary>
    /// <param name="plan">計画</param>
    /// <param name="before">同期の前の DB の制約（<see cref="SchemaConstraints.Of(SchemaImportResult, SyncDialectCapabilities)"/>）</param>
    /// <param name="capabilities">方言の宣言</param>
    public static PlannedConstraintChanges Of(
        SyncPlan plan,
        IReadOnlyList<SchemaConstraint> before,
        SyncDialectCapabilities capabilities
    )
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(capabilities);

        var added = new Dictionary<ReaddPair, SchemaConstraint>(ReferenceEqualityComparer.Instance);
        var chosenAdds = new List<SchemaConstraint>();

        foreach (var step in plan.Steps)
        {
            var constraint = SchemaConstraints.AddedBy(step, capabilities);

            if (constraint is null)
            {
                continue;
            }

            if (step.Pair is { } pair)
            {
                added[pair] = constraint;
            }

            if (step.Origin is SelectedOrigin)
            {
                chosenAdds.Add(constraint);
            }
        }

        // 文が外す制約を 1 本ずつ引く（同じ定義の 2 本目を 1 本目と取り違えない）
        var remaining = before.ToList();
        var drops = new List<PlannedConstraintDrop>();

        foreach (var step in plan.Steps)
        {
            if (step is RebuildTableStep { Rebuild: var rebuild })
            {
                drops.AddRange(DroppedByRebuild(rebuild, before, capabilities));
                continue;
            }

            var constraint = TakeDropped(step, remaining, capabilities);

            if (constraint is null)
            {
                continue;
            }

            var readded = step.Pair is { } pair ? added.GetValueOrDefault(pair) : null;
            drops.Add(
                readded switch
                {
                    null => new(
                        constraint,
                        step.Origin is SelectedOrigin
                            ? PlannedConstraintDropKind.Chosen
                            : PlannedConstraintDropKind.NotReadded,
                        null
                    ),
                    _ when readded.HasSameDefinition(constraint) => new(
                        constraint,
                        readded.HasSameName(constraint)
                            ? PlannedConstraintDropKind.Readded
                            : PlannedConstraintDropKind.Renamed,
                        null
                    ),
                    _ => new(constraint, PlannedConstraintDropKind.Changed, readded),
                }
            );
        }

        return new PlannedConstraintChanges(drops, chosenAdds);
    }

    /// <summary>外す文が指す、DB の制約を取り出す（名前で、無ければ定義で。外す文でないか、指す制約が無ければ <c>null</c>）</summary>
    private static SchemaConstraint? TakeDropped(
        SyncStep step,
        List<SchemaConstraint> remaining,
        SyncDialectCapabilities capabilities
    )
    {
        var pattern = step switch
        {
            DropPrimaryKeyStep s => SchemaConstraints.AddedBy(
                new AddPrimaryKeyStep(s.Origin, s.TableName, null, []),
                capabilities
            ),
            DropUniqueConstraintStep s => SchemaConstraints.AddedBy(
                new AddUniqueConstraintStep(s.Origin, s.TableName, s.Name, s.Columns),
                capabilities
            ),
            DropForeignKeyStep s => SchemaConstraints.AddedBy(
                new AddForeignKeyStep(
                    s.Origin,
                    s.ChildTable,
                    s.ParentTable,
                    s.Name,
                    s.ColumnPairs,
                    s.OnDelete,
                    s.OnUpdate
                ),
                capabilities
            ),
            _ => null,
        };

        if (pattern is null)
        {
            return null;
        }

        // 主キーは表に 1 つなので、表だけで決まる
        var found =
            remaining.Find(c =>
                c.HasSameRole(pattern)
                && (
                    step is DropPrimaryKeyStep
                    || (pattern.Name is not null && c.HasSameName(pattern))
                )
            ) ?? remaining.Find(c => c.HasSameDefinition(pattern));

        if (found is not null)
        {
            remaining.Remove(found);
        }

        return found;
    }

    /// <summary>表の作り直しで無くなる制約（元の表の制約から、新しい定義の制約を本数で引いた残り）</summary>
    /// <remarks>
    /// 作り直しは 1 つの文で、流れれば新しい定義の全部が付く。元の表にだけ在る制約は、利用者の選んだ変更が消したもの。
    /// </remarks>
    private static IEnumerable<PlannedConstraintDrop> DroppedByRebuild(
        TableRebuildPlan rebuild,
        IReadOnlyList<SchemaConstraint> before,
        SyncDialectCapabilities capabilities
    )
    {
        var created = SchemaConstraints.Of(rebuild, capabilities).ToList();

        foreach (
            var constraint in before.Where(c =>
                Model.SchemaNames.AreSame(c.Table, rebuild.TableName)
            )
        )
        {
            var index = created.FindIndex(c => c.HasSameDefinition(constraint));

            if (index >= 0)
            {
                created.RemoveAt(index);
                continue;
            }

            yield return new(constraint, PlannedConstraintDropKind.Chosen, null);
        }
    }
}
