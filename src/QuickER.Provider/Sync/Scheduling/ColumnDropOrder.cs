using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.State;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider.Sync.Scheduling;

/// <summary>
/// 列を消す文を、同じ表の中で、計算列 → 普通の列の順に並べる（計算列どうしは DB の列の順の後ろから）
/// </summary>
/// <remarks>
/// <para>
/// 計算列が読む列を先に消す文は、DB が断る。計算列がどの列を読むかは取り込まない（式を持たない）ので、読むかに依らず、同じ表の計算列を
/// 先に消す。計算列を読む計算列を作れるのは MySQL だけで、読む列は読まれる列より後ろに並ぶので、計算列どうしは後ろから消す。
/// </para>
/// <para>
/// 計算列かは DB の列で決める（図の印は、DB の列と違ってよい）。動かすのは列を消す文どうしだけで、表ごとに、その表の文が在った位置の中で
/// 並べ替える。ほかの文の位置と、普通の列どうしの順は変えない。DB の今の図が無ければ並べない。
/// </para>
/// </remarks>
internal static class ColumnDropOrder
{
    /// <summary>列を消す文を並べる</summary>
    /// <param name="steps">種類の固定の順に並べた文</param>
    /// <param name="live">DB の今の図（無ければ並べない）</param>
    /// <returns>列を消す文だけを並べ替えた並び（ほかの文の位置は変えない）</returns>
    public static List<ScheduledStep> Arrange(List<ScheduledStep> steps, LiveSchema? live)
    {
        if (live is null)
        {
            return steps;
        }

        var ordered = steps
            .Where(s => s.Step is DropColumnStep)
            .GroupBy(s => ((DropColumnStep)s.Step).TableName, SchemaNames.Comparer)
            .ToDictionary(
                table => table.Key,
                table => new Queue<ScheduledStep>(
                    table.OrderByDescending(s => ComputedPosition((DropColumnStep)s.Step, live))
                ),
                SchemaNames.Comparer
            );

        return
        [
            .. steps.Select(s =>
                s.Step is DropColumnStep drop ? ordered[drop.TableName].Dequeue() : s
            ),
        ];
    }

    /// <summary>計算列なら DB の表の中の位置、普通の列か DB に見つからない列なら -1</summary>
    private static int ComputedPosition(DropColumnStep drop, LiveSchema live) =>
        live.Tables.TryGet(SchemaDiffService.NormalizeTable(drop.TableName), out var table)
            ? table.Columns.FindIndex(c =>
                c.IsComputed && SchemaNames.AreSame(c.Name, drop.ColumnName)
            )
            : -1;
}
