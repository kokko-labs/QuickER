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

    /// <summary>利用者の選んだ表か列の削除と一緒に消える（付け直さない）</summary>
    VanishesWithTableOrColumn,

    /// <summary>同じ列の新しい主キーが置き換える一意制約（付け直さない）</summary>
    ReplacedByPrimaryKey,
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
    private readonly Lazy<IReadOnlyList<PlannedConstraintDrop>> _restorableDrops;

    private PlannedConstraintChanges(
        IReadOnlyList<PlannedConstraintDrop> drops,
        IReadOnlyList<SchemaConstraint> chosenAdds,
        Func<PlannedConstraintChanges, IReadOnlyList<PlannedConstraintDrop>> findRestorable
    )
    {
        Drops = drops;
        ChosenAdds = chosenAdds;
        _restorableDrops = new(() => findRestorable(this));
    }

    /// <summary>外す制約（文の順）</summary>
    public IReadOnlyList<PlannedConstraintDrop> Drops { get; }

    /// <summary>途中で止まったら外れたまま残りうる、外す制約（文の順）</summary>
    /// <remarks>
    /// <para>
    /// 計画の文を順に当て、止まりうる位置ごとに、止まった後の一覧と同じ決まり（<see cref="ConstraintMatching"/>）で無くなった制約を集める。
    /// だから、利用者が削除だけを選んだ制約と、外したときには代わりの制約がもう付いている制約は入らない。
    /// </para>
    /// <para>
    /// 外部キーの名前だけを変える変更は、差分では削除と追加の 2 項目になる。選んだ削除でも、同じ定義の選んだ追加があって無くなりうるものは、
    /// 別の名前で付け直す制約（<see cref="PlannedConstraintDropKind.Renamed"/>）として返す。
    /// </para>
    /// </remarks>
    public IReadOnlyList<PlannedConstraintDrop> RestorableDrops => _restorableDrops.Value;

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
        var changes =
            new List<(IReadOnlyList<SchemaConstraint> Dropped, SchemaConstraint? Added)>();

        foreach (var step in plan.Steps)
        {
            if (step is RebuildTableStep { Rebuild: var rebuild })
            {
                var rebuilt = DroppedByRebuild(rebuild, before, capabilities).ToList();
                drops.AddRange(rebuilt);
                changes.Add(([.. rebuilt.Select(d => d.Constraint)], null));
                continue;
            }

            if (SchemaConstraints.AddedBy(step, capabilities) is { } addition)
            {
                changes.Add(([], addition));
                continue;
            }

            var constraint = TakeDropped(step, remaining, capabilities);

            if (constraint is null)
            {
                // 主キーの無い表へ先に付けた主キー（断られる文を先頭へ移した計画）は、後ろの解除の文が外す
                if (step is DropPrimaryKeyStep { TableName: var table })
                {
                    changes.Add(
                        (
                            [
                                .. changes
                                    .Select(c => c.Added)
                                    .OfType<SchemaConstraint>()
                                    .Where(c =>
                                        c.Kind == ConstraintNameKind.PrimaryKey
                                        && Model.SchemaNames.AreSame(c.Table, table)
                                    ),
                            ],
                            null
                        )
                    );
                }

                continue;
            }

            changes.Add(([constraint], null));
            var readded = step.Pair is { } pair ? added.GetValueOrDefault(pair) : null;
            drops.Add(
                readded switch
                {
                    null => new(
                        constraint,
                        step.Origin switch
                        {
                            SelectedOrigin => PlannedConstraintDropKind.Chosen,
                            ImplicitOrigin
                            {
                                Reason: ImplicitStepReason.UniqueConstraintReplacedByPrimaryKey
                            } => PlannedConstraintDropKind.ReplacedByPrimaryKey,
                            _ => PlannedConstraintDropKind.VanishesWithTableOrColumn,
                        },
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

        return new PlannedConstraintChanges(
            drops,
            chosenAdds,
            self => FindRestorable(self, before, changes, capabilities)
        );
    }

    /// <summary>計画の文を順に当て、止まりうる位置のどれかで無くなる制約を、外す文の順で返す</summary>
    /// <remarks>
    /// 続けて外す間は、無くなった制約が増えるだけなので、外す文の続きの終わり（次の付ける文の手前と、計画の終わり）だけを見る。外す文の時点では、
    /// 制約の表と列はまだ在る（計画は、表と列を消す文より前に制約を外す）。
    /// </remarks>
    /// <param name="self">計画が加える変更</param>
    /// <param name="before">同期の前の DB の制約</param>
    /// <param name="changes">制約を変える文ごとの、外す制約と付ける制約（文の順）</param>
    /// <param name="capabilities">方言の宣言</param>
    private static List<PlannedConstraintDrop> FindRestorable(
        PlannedConstraintChanges self,
        IReadOnlyList<SchemaConstraint> before,
        IReadOnlyList<(IReadOnlyList<SchemaConstraint> Dropped, SchemaConstraint? Added)> changes,
        SyncDialectCapabilities capabilities
    )
    {
        var present = before.ToList();
        var restorable = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var hasNewDrops = false;

        foreach (var (dropped, added) in changes)
        {
            if (added is not null)
            {
                Collect();
                present.Add(added);
                continue;
            }

            present.RemoveAll(c => dropped.Contains(c, ReferenceEqualityComparer.Instance));
            hasNewDrops = true;
        }

        Collect();

        return
        [
            .. self
                .Drops.Where(d => restorable.Contains(d.Constraint))
                .Select(d =>
                    d.Kind == PlannedConstraintDropKind.Chosen
                        ? d with
                        {
                            Kind = PlannedConstraintDropKind.Renamed,
                        }
                        : d
                ),
        ];

        void Collect()
        {
            if (!hasNewDrops)
            {
                return;
            }

            hasNewDrops = false;
            restorable.UnionWith(
                ConstraintMatching
                    .FindMissing([], before, present, self, _ => true, capabilities)
                    .Select(m => m.Constraint)
            );
        }
    }

    /// <summary>外す文が指す、DB の制約を取り出す（名前で、無ければ定義で）</summary>
    /// <returns>外す制約（外す文でないか、主キーの無い表の主キーを外す文なら <c>null</c>）</returns>
    /// <exception cref="InvalidOperationException">外す文が指す一意制約・外部キーが、同期の前の DB に無い</exception>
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

        if (found is null)
        {
            // 主キーの変更の計画は、主キーの無い表でも解除の文を持つ（在るときだけ外す文）
            if (step is DropPrimaryKeyStep)
            {
                return null;
            }

            // 黙って落とすと、外す制約が知らせと戻す SQL から抜ける
            throw new InvalidOperationException(
                $"The plan drops a constraint that is not in the database: {pattern}"
            );
        }

        remaining.Remove(found);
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
