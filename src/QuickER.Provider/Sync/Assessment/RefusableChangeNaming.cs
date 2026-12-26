using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider.Sync.Assessment;

/// <summary>
/// 既存の行や測っていない事実で断られうる文の前で外し、その文か後ろで付け直す制約を名指しする（DDL が暗黙コミットされる方言）
/// </summary>
/// <remarks>
/// <para>
/// 文の並び（前寄せを当てた後）を歩いた結果と計画の事実を受け、警告の並びを返す。列が空でないと通らない列の変更は
/// <see cref="SyncPlanWarningKind.ConstraintRebuildAroundEmptyColumnChange"/>、索引のキーか 1 行の長さの上限を超えうる文は
/// <see cref="SyncPlanWarningKind.ConstraintRebuildAroundLengthLimit"/>、ほかの既存の行で断られうる文は
/// <see cref="SyncPlanWarningKind.ConstraintRebuildAroundRowDependentChange"/> で名指しする（断られうる文は <see cref="Refusals.FindRefusable"/>）。
/// 計画が残す外部キーに阻まれて断られるとみなす文（<see cref="Refusals.FindPresumed"/>）のうち先頭へ移さなかったものは
/// <see cref="SyncPlanWarningKind.ConstraintRebuildAroundPresumedRefusal"/> で名指しする（前の 3 つに当たる位置は除く＝同じ位置を
/// 2 つの種別で名指ししない）。位置を読むので、評価の規則の表（<see cref="AssessmentRules.All"/>）には載せない。
/// </para>
/// <para>
/// 断られるとみなす文の名指しは、必ず断られる文（<see cref="RefusalGrade.Certain"/>）を前寄せした計画では行わない。同期は先頭のその文で断られ、
/// DDL が暗黙コミットされる方言でも先頭より前に流れる文は無いので何も適用されない。後ろの断られるとみなす文まで流れることは無く、その前後の
/// 名指しは当たらない警告になる。前寄せした断られるとみなす文そのもの（連れて移した前提を含む先頭の位置）も名指ししない（先頭の側で外れるのは
/// 利用者が選んだ削除だけ）。前提（<see cref="MoveFirstPrerequisites"/>）のために移さなかった文は、1 つだけでも名指しする。
/// </para>
/// <para>
/// 範囲：制約を外す文の位置から、同じ対（<see cref="SyncStep.Pair"/>）を持つ付ける文まで（名前の変わる一意制約の作り直しも、
/// 付ける文で付け直したとみなす）。列が空でないと通らない変更は
/// 両端を含まず、ほかの断られうる文と断られるとみなす文は付ける文を含む（断られうる文そのものが付け直す制約は、その文が断られると外れたまま
/// 残る）。付ける文が無ければ、利用者が選んだ削除でない限り、外す文より後ろの全部（消すはずの表・列や置き換える主キーが来ないまま外れて残る）。
/// </para>
/// <para>
/// 利用者が選んだ削除：文の由来が利用者の選んだ項目（<see cref="SelectedOrigin"/>）で、その項目が外部キー・一意制約の作り直しでない
/// （作り直しを展開した削除は付け直しを伴う）。
/// </para>
/// <para>
/// 警告の並び：外す文の位置の順に、制約ごとに列が空でないと通らない変更 → 長さの上限を超えうる文 → ほかの断られうる文 → 断られるとみなす文。
/// 表は身元の表、Detail は
/// 「制約名 (文面, …)」（文面は位置の順に重複を除いたもの。主キーの制約名は <c>PRIMARY KEY</c>）。挟む文が無ければ積まない。
/// </para>
/// </remarks>
internal static class RefusableChangeNaming
{
    /// <summary>断られうる文の前後で外れている制約を名指しする警告の並び</summary>
    /// <param name="walk">前寄せを当てた後の文の並びを、DB の今の図から歩いた結果</param>
    /// <param name="facts">計画の事実（DB の今の図があること）</param>
    /// <param name="movedFirst">前寄せした文の判定（前寄せしなければ <c>null</c>。移した文は並びの先頭のその数の位置にある）</param>
    public static IEnumerable<SyncPlanWarning> Constraints(
        PlanWalk walk,
        AssessmentFacts facts,
        CertainRefusal? movedFirst
    )
    {
        var refusable = Refusals.FindRefusable(walk, facts);
        var presumed = PresumedAfterMoveFirst(walk, facts, movedFirst, refusable);

        if (
            refusable.EmptyColumn.Count == 0
            && refusable.OverLength.Count == 0
            && refusable.RowDependent.Count == 0
            && presumed.Count == 0
        )
        {
            yield break;
        }

        var positions = walk.Positions;

        foreach (var drop in positions)
        {
            var dropped = drop.Drops;

            if (dropped is null)
            {
                continue;
            }

            var readd = -1;

            if (drop.Step.Pair is { } pair)
            {
                for (var index = drop.Index + 1; index < positions.Count; index++)
                {
                    if (ReferenceEquals(positions[index].Step.Pair, pair))
                    {
                        readd = index;
                        break;
                    }
                }
            }

            // 付け直さない削除のうち利用者が選んだものは、利用者が消すと決めた制約なので、断られうる文が後ろにあっても名指ししない
            // （名指しするのは、付け直すはずの制約と、消すはずの表・列や置き換える主キーが来ないまま外れて残る暗黙の削除）
            if (readd < 0 && IsUserSelectedDrop(drop.Step))
            {
                continue;
            }

            // 範囲：付け直すなら付ける文まで（列が空でないと通らない変更は付ける文を含まず、ほかの断られうる文と断られるとみなす文は含む）、
            // 付け直さないなら外す文より後ろの全部
            var empty = refusable.EmptyColumn.Where(c =>
                c.Index > drop.Index && (readd < 0 || c.Index < readd)
            );
            var overLength = refusable.OverLength.Where(c =>
                c.Index > drop.Index && (readd < 0 || c.Index <= readd)
            );
            var rowDependent = refusable.RowDependent.Where(c =>
                c.Index > drop.Index && (readd < 0 || c.Index <= readd)
            );
            // 断られるとみなす文は列の変更・主キーの解除・一意制約の削除だけで付ける文にならないので、範囲の終わりを付ける文の手前で
            // 止めても含めても答えは変わらない（既存の行で断られうる文と同じ「含む」にそろえる）
            var presumedBetween = presumed.Where(c =>
                c.Index > drop.Index && (readd < 0 || c.Index <= readd)
            );

            var emptyWarning = Warning(
                SyncPlanWarningKind.ConstraintRebuildAroundEmptyColumnChange,
                dropped,
                empty
            );

            if (emptyWarning is not null)
            {
                yield return emptyWarning;
            }

            var overLengthWarning = Warning(
                SyncPlanWarningKind.ConstraintRebuildAroundLengthLimit,
                dropped,
                overLength
            );

            if (overLengthWarning is not null)
            {
                yield return overLengthWarning;
            }

            var rowDependentWarning = Warning(
                SyncPlanWarningKind.ConstraintRebuildAroundRowDependentChange,
                dropped,
                rowDependent
            );

            if (rowDependentWarning is not null)
            {
                yield return rowDependentWarning;
            }

            var presumedWarning = Warning(
                SyncPlanWarningKind.ConstraintRebuildAroundPresumedRefusal,
                dropped,
                presumedBetween
            );

            if (presumedWarning is not null)
            {
                yield return presumedWarning;
            }
        }
    }

    /// <summary>
    /// 名指しする断られるとみなす文（必ず断られる文を前寄せした計画では空。前寄せした位置と、既存の行か長さの上限で断られうる文の位置を除く）
    /// </summary>
    private static List<RefusableChange> PresumedAfterMoveFirst(
        PlanWalk walk,
        AssessmentFacts facts,
        CertainRefusal? movedFirst,
        RefusableChanges refusable
    )
    {
        // 前寄せしたのが必ず断られる文なら、同期は先頭で断られて何も適用されない
        if (movedFirst?.Grade == RefusalGrade.Certain)
        {
            return [];
        }

        // 前寄せした位置を除くのは守りで、今の計画器では当たらない：範囲は外す文より後ろから始まり、前寄せの組の中で後ろに前寄せした文を
        // 持つ外す文は、名指ししない利用者の選んだ削除だけ（付け直す削除は組の最後へ回り、2 つ以上なら作り直しを取り下げる）
        // 長さの上限を超えうる文を除くのも守りで、長さの上限を持つ方言（MySQL）の断られるとみなす文はキーの削除だけなので重ならない
        var movedCount = movedFirst?.Moved.Count ?? 0;
        var refusableIndices = refusable
            .EmptyColumn.Concat(refusable.OverLength)
            .Concat(refusable.RowDependent)
            .Select(c => c.Index)
            .ToHashSet();

        return
        [
            .. Refusals
                .FindPresumed(walk, facts)
                .Where(c => c.Index >= movedCount && !refusableIndices.Contains(c.Index)),
        ];
    }

    /// <summary>利用者が選んだ削除か（作り直しを展開した削除でない、利用者の選んだ項目から来た文）</summary>
    internal static bool IsUserSelectedDrop(SyncStep step) =>
        step.Origin is SelectedOrigin selected
        && selected.Item.Kind
            is not SchemaDiffKind.AlterForeignKey
                and not SchemaDiffKind.AlterUniqueConstraint;

    /// <summary>挟む文があれば、制約 1 つの警告（無ければ <c>null</c>）</summary>
    private static SyncPlanWarning? Warning(
        SyncPlanWarningKind kind,
        ConstraintIdentity identity,
        IEnumerable<RefusableChange> between
    )
    {
        var texts = between.Select(c => c.Text).Distinct(StringComparer.Ordinal).ToList();

        return texts.Count == 0
            ? null
            : new SyncPlanWarning(
                kind,
                identity.Table,
                $"{identity.Name} ({string.Join(", ", texts)})"
            );
    }
}
