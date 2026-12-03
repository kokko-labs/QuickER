using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Selection;

internal static partial class SelectionRules
{
    /// <summary>
    /// DB のビュー・トリガーが列を位置で読み書きする表の、残る列の位置を動かす変更（列の削除・列の追加・列順の変更）を計画から外し、
    /// <see cref="SyncPlanWarningKind.TableChangeShiftsPositionalDependent"/> で表ごとに名指しする（<see cref="SyncPlanContext.LiveDependentCheck"/> が
    /// 無ければ何もしない）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 列の並びを書いた <c>SELECT *</c> のビュー・列の並びの無い <c>INSERT</c>・<c>INSERT … SELECT *</c> は列を位置で対応付けるので、列の数を
    /// 変えずに残る列の位置を動かす変更（並べ替え・真ん中の列の名前の変更）の後も読める・発火できるまま別の列を指す。読めなくなる物を
    /// 試す <see cref="ExcludeChangesBreakingLiveDependents"/> も実行器の前後の比較も拾わない。そこで 2 つの答えを合わせて原因の表を決め、
    /// 原因の表の列の削除・列の追加・列順の変更を全部外す（どれか 1 つを残すと、列の数が変わって読めなくなるか、位置が動いたまま残る）。
    /// </para>
    /// <para>
    /// 表の中で位置が動く表（<see cref="PostSyncSchema.ColumnShiftedTables"/>）は、その表を位置で読み書きする物を判定器
    /// （<see cref="ILiveDependentCheck.PositionalDependentsOf"/>）に聞く。表をまたいで列の数が打ち消し合う変更（ある表の列の削除と別の表の
    /// 列の追加）では、どの表の中でも残る列の番号は動かないので、計画全体の同期後の形で別の列を読むようになるビューを判定器
    /// （<see cref="ILiveDependentCheck.ViewsReadingOtherColumnsAfter"/>）に 1 回だけ聞き、そのビューを位置で読む変わる表
    /// （<see cref="ILiveDependentCheck.PositionalDependentsOf"/> の答えにそのビューが入る表）を原因にする。位置で読む変わる表が無いビュー
    /// （列の並びの無い <c>SELECT *</c> で 2 つの表を読み、片方に同じ名前の列を足すと最初の同じ名前の出力の列の元の列が変わる形）は、
    /// そのビューが読む表のうち変わる表を全部原因にする（保守側。黙って落とすと、別の列を読むようになったビューを名指しせずにコミットする）。
    /// 読む表に変わる表が 1 つも無いビューは判定器の答えと矛盾するので、名指しの <see cref="InvalidOperationException"/> で断る。
    /// 変わる表が無ければ判定器を呼ばない（判定器はビューが無ければ写しを作らない）。トリガーの表をまたぐ打ち消しは判定しない（判定器の限界）。
    /// </para>
    /// <para>
    /// 規則の表で <see cref="ExcludeChangesBreakingLiveDependents"/> の後に置く（列の数が変わって読めなくなる物は、先にビューの規則が名指しする。
    /// その規則がその表の項目の一部を外した後の並びで位置を判定する）。判定器へ渡す作り直す表はビューの規則と同じ先回りの並び
    /// （<see cref="SelectionState.ProjectedRebuiltTables"/>）から決める。判定がほかの規則の外す項目で変わりうる（単調でない）ので、ビューの規則の
    /// 先回りの並び（<see cref="EachRoundExceptLiveDependents"/>）から除く。
    /// </para>
    /// </remarks>
    private static IReadOnlyList<Withdrawal> ExcludeChangesShiftingPositionalDependents(
        SelectionState state,
        SelectionContext context
    )
    {
        if (
            context.PlanContext?.LiveDependentCheck is not { } check
            || context.LiveSchema is null
            || !context.IsRebuildDialect
        )
        {
            return [];
        }

        var shifted = state.PostSync.ColumnShiftedTables;
        var changes = state.PostSync.ChangedTableColumnNames;

        if (shifted.Count == 0 && changes.Count == 0)
        {
            return [];
        }

        // 表ごとの位置で読み書きする物は、表の中の位置の判定と表をまたぐビューの原因の判定で共有する（判定器は呼ぶたびに写しを作る）
        var positional = new Dictionary<string, PositionalDependents>(SchemaNames.Comparer);

        PositionalDependents PositionalOf(string table)
        {
            if (!positional.TryGetValue(table, out var dependents))
            {
                dependents = check.PositionalDependentsOf(table);
                positional[table] = dependents;
            }

            return dependents;
        }

        // 原因の表 → 名指しするビュー・トリガー
        var culpritViews = new Dictionary<string, SortedSet<string>>(SchemaNames.Comparer);
        var culpritTriggers = new Dictionary<string, SortedSet<string>>(SchemaNames.Comparer);
        var subjects = new Dictionary<string, string>(SchemaNames.Comparer);

        void Name(string table, IEnumerable<string> views, IEnumerable<string> triggers)
        {
            if (!culpritViews.TryGetValue(table, out var viewSet))
            {
                viewSet = new SortedSet<string>(StringComparer.Ordinal);
                culpritViews[table] = viewSet;
                culpritTriggers[table] = new SortedSet<string>(StringComparer.Ordinal);
                subjects[table] = table;
            }

            viewSet.UnionWith(views);
            culpritTriggers[table].UnionWith(triggers);
        }

        foreach (var table in shifted)
        {
            var dependents = PositionalOf(table);

            if (!dependents.IsEmpty)
            {
                Name(table, dependents.Views, dependents.Triggers);
            }
        }

        // 表をまたぐ打ち消し：消す表は外しても名指しの先にならない（その表のビューは同期の後に読めない＝ビューの規則の答え）ので、
        // 原因の候補は列の名前の集合が変わって残る表だけ
        var remainingChanged = changes
            .Where(c => c.Columns is not null)
            .Select(c => c.Table)
            .ToList();

        if (remainingChanged.Count > 0)
        {
            foreach (
                var reading in check.ViewsReadingOtherColumnsAfter(
                    ToTableChanges(changes),
                    state.ProjectedRebuiltTables
                )
            )
            {
                var attributed = remainingChanged
                    .Where(table =>
                        PositionalOf(table).Views.Contains(reading.View, StringComparer.Ordinal)
                    )
                    .ToList();

                if (attributed.Count == 0)
                {
                    attributed =
                    [
                        .. remainingChanged.Where(table =>
                            reading.Tables.Any(read => SchemaNames.AreSame(read, table))
                        ),
                    ];
                }

                if (attributed.Count == 0)
                {
                    throw new InvalidOperationException(
                        $"View '{reading.View}' reads other columns after the sync, but none of the tables it reads ({string.Join(", ", reading.Tables)}) changes its columns."
                    );
                }

                foreach (var table in attributed)
                {
                    Name(table, [reading.View], []);
                }
            }
        }

        if (culpritViews.Count == 0)
        {
            return [];
        }

        return
        [
            .. state
                .Items.Where(item =>
                    item.Kind
                        is SchemaDiffKind.DropColumn
                            or SchemaDiffKind.AddColumn
                            or SchemaDiffKind.ReorderColumns
                    && culpritViews.ContainsKey(SchemaNames.ToStoredForm(item.TableName))
                )
                .Select(item =>
                {
                    var table = subjects[SchemaNames.ToStoredForm(item.TableName)];

                    return new Withdrawal(
                        item,
                        [
                            new SyncPlanWarning(
                                SyncPlanWarningKind.TableChangeShiftsPositionalDependent,
                                table,
                                string.Join(
                                    ", ",
                                    culpritViews[table].Concat(culpritTriggers[table])
                                )
                            ),
                        ]
                    );
                }),
        ];
    }
}
