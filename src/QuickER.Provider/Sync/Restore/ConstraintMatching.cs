using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;

namespace QuickER.Provider.Sync.Restore;

/// <summary>前に在った制約と今在る制約を 1 本ずつ組にし、無くなった制約を答える</summary>
/// <remarks>
/// 止まった後の一覧（<see cref="MissingConstraintTracker"/>）と、流す前の知らせ・戻す SQL の材料
/// （<see cref="PlannedConstraintChanges.RestorableDrops"/>）が、同じ決まりで答えるための 1 か所。別々に決めると、同じ定義の制約が 2 本ある
/// DB で、知らせと一覧が違う方を名指しする。
/// </remarks>
internal static class ConstraintMatching
{
    /// <summary>無くなった制約（前からの行が先。前からの行は、無いままなら同じインスタンスを返す）</summary>
    /// <param name="rows">前から無い制約</param>
    /// <param name="known">前に見たときに在った制約</param>
    /// <param name="present">今在る制約</param>
    /// <param name="stopped">
    /// 前に見た後で止まった同期の計画（無ければ <c>null</c>。そのとき <paramref name="known"/> から消えた制約は、消えてよかったとみなす）
    /// </param>
    /// <param name="hasColumns">制約の表と列（外部キーは親も）が今も在るか</param>
    /// <param name="capabilities">方言の宣言</param>
    public static List<MissingConstraint> FindMissing(
        IEnumerable<MissingConstraint> rows,
        IReadOnlyList<SchemaConstraint> known,
        IReadOnlyList<SchemaConstraint> present,
        PlannedConstraintChanges? stopped,
        Predicate<SchemaConstraint> hasColumns,
        SyncDialectCapabilities capabilities
    )
    {
        var earlier = rows.ToList();
        var unmatched = present.ToList();

        // 1. 名前も定義も同じ制約（前に見たときに在ったものが先）。残りが、前に見た後で新しく付いた制約
        var lost = known
            .Where(c => !Take(unmatched, p => p.HasSameName(c) && p.HasSameDefinition(c)))
            .Select(c => new MissingConstraint(
                c,
                stopped?.Drops.FirstOrDefault(d => ReferenceEquals(d.Constraint, c))?.NewDefinition
            ))
            .ToList();
        var added = unmatched.ToList();
        earlier.RemoveAll(r =>
            Take(unmatched, p => p.HasSameName(r.Constraint) && p.HasSameDefinition(r.Constraint))
        );

        // 2. 代わりとみなす定義。新しく付いた制約とだけ組にする（名前まで同じものが先）。3 より先に見る：同じ定義の 2 本の片方の定義を変え、
        //    もう片方の名前だけを変える変更で、定義を変えた方が 3 の 1 本を取ると、名前だけを変えた方が「無い」に残る
        Settle(r =>
            r.Substitutes.Any(s => Take(added, p => p.HasSameName(s) && p.HasSameDefinition(s)))
        );
        Settle(r => r.Substitutes.Any(s => Take(added, p => p.HasSameDefinition(s))));

        // 3. 名前は違うが定義は同じ制約（前に見たときに在ったものが先）。2 で組にした制約とも組にしてよい（2 つの制約が列の組を受け渡す変更では、
        //    1 本が両方の答えになる）
        lost.RemoveAll(r => Take(unmatched, p => p.HasSameDefinition(r.Constraint)));
        earlier.RemoveAll(r => Take(unmatched, p => p.HasSameDefinition(r.Constraint)));

        // 4. 表か列が無くなった制約は付けられない
        Settle(r => !hasColumns(r.Constraint));

        // 5. 選んだ削除
        if (stopped is not null)
        {
            RemoveChosenDrops(lost, stopped);
        }

        // 6. 主キーと同じ列の一意制約を持てない方言では、主キーが同じ列を持てば付けられない
        if (!capabilities.SupportsUniqueConstraintOnPrimaryKey)
        {
            Settle(r =>
                r.Constraint.Kind == ConstraintNameKind.UniqueConstraint
                && present.Any(p =>
                    p.Kind == ConstraintNameKind.PrimaryKey
                    && SchemaNames.AreSame(p.Table, r.Constraint.Table)
                    && UniqueConstraintNaming.IsSameColumnList(p.Columns, r.Constraint.Columns)
                )
            );
        }

        return stopped is null ? earlier : [.. earlier, .. lost];

        void Settle(Predicate<MissingConstraint> isSettled)
        {
            earlier.RemoveAll(isSettled);
            lost.RemoveAll(isSettled);
        }
    }

    /// <summary>
    /// 選んだ削除の分の行を引く（同じ定義の選んだ追加で埋め合わせた分を除いた本数だけ。選んだ名前の行が先）
    /// </summary>
    /// <remarks>
    /// 制約を同じ定義のまま別の名前へ変える同期は、削除と追加の両方を選ぶ。削除だけを数えると、追加の前で止まったときに漏れる。
    /// </remarks>
    /// <param name="lost">この同期で無くなった制約</param>
    /// <param name="stopped">止まった同期の計画</param>
    private static void RemoveChosenDrops(
        List<MissingConstraint> lost,
        PlannedConstraintChanges stopped
    )
    {
        var chosen = stopped
            .Drops.Where(d => d.Kind == PlannedConstraintDropKind.Chosen)
            .Select(d => d.Constraint);

        foreach (var drops in chosen.GroupBy(c => c.Definition, StringComparer.Ordinal))
        {
            var count = drops.Count() - stopped.ChosenAdds.Count(a => a.Definition == drops.Key);
            var settled = lost.Where(r => r.Constraint.Definition == drops.Key)
                .OrderBy(r => drops.Any(d => ReferenceEquals(d, r.Constraint)) ? 0 : 1)
                .Take(Math.Max(0, count))
                .ToHashSet();
            lost.RemoveAll(settled.Contains);
        }
    }

    private static bool Take(List<SchemaConstraint> source, Predicate<SchemaConstraint> match)
    {
        var index = source.FindIndex(match);

        if (index < 0)
        {
            return false;
        }

        source.RemoveAt(index);
        return true;
    }
}
