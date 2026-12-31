using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.State;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider.Sync.Assessment;

/// <summary>
/// 断られるとみなす文（<see cref="RefusalGrade.Presumed"/>）を先頭へ移すときの、その文の前提（元の並びで前にあり、同じキー・同じ列に触る
/// 制約を外す文）
/// </summary>
/// <remarks>
/// <para>
/// 断られるとみなす文は、元の並びなら DB が受けることがある。前提を置いて先頭へ移すと、前提の制約に阻まれて必ず断られ、通るはずの同期が
/// 止まる。前提がどれも付け直しの無い利用者の選んだ削除なら、消えたまま残ってよいので連れて先頭へ移す。付け直す前提か、計画が足した削除
/// （表・列の削除に伴う外部キーの削除など）が 1 つでもあれば移さない：先頭へ連れると、移した文が断られたときにその制約が消えたまま残る。
/// 外れる制約は、移しても移さなくても、流す前の知らせ（<see cref="DetachedConstraintNotice"/>）が全部名指しする。
/// </para>
/// <para>
/// 前提の前提は別に数えない：列の変更の前提になるキーの削除に要る、そのキーを使う外部キーの削除は、変える列を端に持つので、列の変更の前提に
/// 必ず入る。これは、列の変更を断られるとみなす方言が、列集合の同じキーだけで外部キーを支える
/// （<see cref="ForeignKeySupportAfterKeyDrop.BoundKey"/>）ことに依る。長いキーが先頭の列だけの外部キーも支える方言
/// （<see cref="ForeignKeySupportAfterKeyDrop.SameColumnsInOrder"/>）が、列の変更を断られるとみなすようになれば、前提の前提も数える。
/// </para>
/// <para>
/// 必ず断られる文（<see cref="RefusalGrade.Certain"/>）は前提を調べない：元の並びでも断られるので、先頭で断られて何も変わらないほうがよい。
/// </para>
/// </remarks>
internal static class MoveFirstPrerequisites
{
    /// <summary>
    /// 前提を先頭へ連れる判定にする（前提が無ければ受けた判定のまま。連れられない前提があれば <c>null</c>＝この文は移さない）
    /// </summary>
    /// <param name="refusal">断られるとみなす文の判定</param>
    /// <param name="walk">前寄せを当てる前の文の並びを、DB の今の図から歩いた結果</param>
    /// <param name="facts">計画の事実（DB の今の図があること）</param>
    public static CertainRefusal? Carry(
        CertainRefusal refusal,
        PlanWalk walk,
        AssessmentFacts facts
    )
    {
        var positions = walk.Positions;
        var prerequisites = positions
            .Where(p =>
                refusal.Moved.Any(target =>
                    p.Index < target && IsPrerequisite(p.Step, positions[target].Step, facts)
                )
            )
            .ToList();

        return prerequisites.All(p => IsDroppedForGood(p.Step, positions))
            ? refusal with
            {
                Moved = [.. prerequisites.Select(p => p.Index), .. refusal.Moved],
            }
            : null;
    }

    /// <summary>付け直しの無い、利用者の選んだ削除か（作り直しを展開した削除は、選んだ項目から来ても、対の付け直しを伴う）</summary>
    private static bool IsDroppedForGood(SyncStep drop, IReadOnlyList<WalkPosition> positions) =>
        drop.Origin is SelectedOrigin
        && !(
            drop.Pair is { } pair
            && positions.Any(p =>
                !ReferenceEquals(p.Step, drop) && ReferenceEquals(p.Step.Pair, pair)
            )
        );

    /// <summary>制約を外す文が、後ろの文と同じキー・同じ列に触るか</summary>
    private static bool IsPrerequisite(SyncStep drop, SyncStep target, AssessmentFacts facts) =>
        target switch
        {
            AlterColumnStep alter => DropsConstraintOnColumn(
                drop,
                ColumnId.Of(SchemaNames.ToStoredForm(alter.TableName), alter.Column.Name),
                facts
            ),
            DropUniqueConstraintStep unique => drop is DropForeignKeyStep fk
                && UsesKey(fk, unique.TableName, unique.Columns, facts),
            DropPrimaryKeyStep primary => drop is DropForeignKeyStep fk
                && UsesKey(
                    fk,
                    primary.TableName,
                    LivePrimaryKeyOf(primary.TableName, facts),
                    facts
                ),
            _ => false,
        };

    /// <summary>列を端に持つ外部キーか、列を構成列に持つキーを外す文か</summary>
    private static bool DropsConstraintOnColumn(
        SyncStep drop,
        ColumnId column,
        AssessmentFacts facts
    )
    {
        return drop switch
        {
            DropForeignKeyStep fk => fk.ColumnPairs.Any(p =>
                IsColumn(fk.ChildTable, p.ChildColumn) || IsColumn(fk.ParentTable, p.ParentColumn)
            ),
            DropUniqueConstraintStep unique => unique.Columns.Any(c =>
                IsColumn(unique.TableName, c)
            ),
            DropPrimaryKeyStep primary => LivePrimaryKeyOf(primary.TableName, facts)
                .Any(c => IsColumn(primary.TableName, c)),
            _ => false,
        };

        bool IsColumn(string table, string name) =>
            ColumnId.Of(SchemaNames.ToStoredForm(table), name) == column;
    }

    /// <summary>
    /// 外す外部キーを、このキーが支えうるか（親のキーとして支える形と、外部キーの列に先頭の索引が要る方言で子の列を先頭に持つ形）
    /// </summary>
    private static bool UsesKey(
        DropForeignKeyStep fk,
        string keyTable,
        IReadOnlyList<string> keyColumns,
        AssessmentFacts facts
    )
    {
        var capabilities = facts.Capabilities;
        var table = SchemaNames.ToStoredForm(keyTable);

        return SchemaNames.AreSame(SchemaNames.ToStoredForm(fk.ParentTable), table)
                && capabilities.ForeignKeySupportAfterKeyDrop is { } support
                && Refusals.SupportsAfterKeyDrop(
                    support,
                    keyColumns,
                    [.. fk.ColumnPairs.Select(p => p.ParentColumn)],
                    remaining: false
                )
            || capabilities.ForeignKeyRequiresLeadingIndex
                && SchemaNames.AreSame(SchemaNames.ToStoredForm(fk.ChildTable), table)
                && UniqueConstraintNaming.LeadsWith(
                    keyColumns,
                    [.. fk.ColumnPairs.Select(p => p.ChildColumn)]
                );
    }

    /// <summary>DB の今の主キーの列名（主キーの中の並びの順。表か主キーが無ければ空）</summary>
    private static IReadOnlyList<string> LivePrimaryKeyOf(string table, AssessmentFacts facts) =>
        facts.Live!.Tables.TryGet(SchemaNames.ToStoredForm(table), out var live)
            ? [.. live.GetPrimaryKeyColumnsInOrder().Select(c => c.Name)]
            : [];
}
