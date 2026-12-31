using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Runtime;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>計画の順が断られた原因</summary>
internal enum GridCause
{
    /// <summary>行が、DB の連鎖の削除で消える変更なしの行の名前を、その削除より前に取る</summary>
    TakesNameOfCascadedRow,

    /// <summary>変更なしの行を指すのをやめる行が、DB の連鎖の削除でその行と一緒に、更新の前に消える</summary>
    LeavesCascadedRow,

    /// <summary>消す行を指すのをやめる行が、その行と互いを指す別の消す行の連鎖で、更新の前に消える（消す行どうしの前後は輪になる）</summary>
    LeavesRingOfDeletedRows,

    /// <summary>名前の付いていない組（新しい原因）</summary>
    Unexplained,
}

/// <summary>断られた順の 1 件（<see cref="EngineFailure.Source"/>）</summary>
/// <param name="Case">組</param>
/// <param name="Rule">外部キーの規則</param>
/// <param name="Cause">原因</param>
internal sealed record GridRefusal(GridCase Case, GridForeignKeyRule Rule, GridCause Cause);

/// <summary>断られた順の原因と、組の形を、組のデータと保存の書いた順だけから決める（製品の計画は読まない）</summary>
internal static class GridCauses
{
    /// <summary>消す行の名前を取る行か</summary>
    public static bool TakesDeletedName(GridCase gridCase, int row) =>
        !gridCase.IsDeleted(row)
        && gridCase.Rows[row] is { Name: GridName.Taken, TakenFrom: var owner }
        && gridCase.IsDeleted(owner);

    /// <summary>消す行の名前を取る行か、その下の行か</summary>
    public static bool IsAtOrBelowTaker(GridCase gridCase, int row) =>
        !gridCase.IsDeleted(row)
        && gridCase.SelfAndAbove(row).Any(at => TakesDeletedName(gridCase, at));

    /// <summary>
    /// 保存が、行を消す行 <paramref name="deleted"/> から離すか（保存先では指していて、書く値では指さない）
    /// </summary>
    public static bool Leaves(GridCase gridCase, int row, int deleted) =>
        gridCase.IsDeleted(deleted)
        && gridCase.StatementOf(row) == GridStatement.Update
        && LeftReferences(gridCase.Rows[row]).Contains(deleted);

    /// <summary>保存先では指していて、書く値では指さない行</summary>
    private static IEnumerable<int> LeftReferences(GridRow row) =>
        new[] { row.StoredAbove, row.StoredLink }.Where(at =>
            at >= 0 && at != row.Above && at != row.Link
        );

    /// <summary>
    /// 行 <paramref name="row"/> を DB が連鎖で消すことになる、消す行（自分が消す行なら自分。文を流す行の先は辿らない）
    /// </summary>
    private static HashSet<int> DeletionsReaching(GridCase gridCase, int row)
    {
        var deletions = new HashSet<int>();
        var reached = new HashSet<int>();
        var left = new Stack<int>([row]);

        while (left.TryPop(out var at))
        {
            if (at < 0 || !reached.Add(at))
            {
                continue;
            }

            switch (gridCase.StatementOf(at))
            {
                case GridStatement.Delete:
                    deletions.Add(at);
                    break;
                case null:
                    left.Push(gridCase.Rows[at].StoredAbove);
                    left.Push(gridCase.Rows[at].StoredLink);
                    break;
            }
        }

        return deletions;
    }

    /// <summary>断られた順の原因</summary>
    /// <param name="outcome">断られた文の答え（更新の前に行が消える原因は、行が無いと断られた組だけに付ける）</param>
    public static GridCause Of(
        GridCase gridCase,
        GridForeignKeyRule rule,
        IReadOnlyList<int> order,
        GridOutcome outcome
    )
    {
        if (rule != GridForeignKeyRule.Cascade)
        {
            return GridCause.Unexplained;
        }

        if (
            order
                .Where((row, at) => TakesNameOfCascadedRow(gridCase, row, order.Skip(at + 1)))
                .Any()
        )
        {
            return GridCause.TakesNameOfCascadedRow;
        }

        if (outcome != GridOutcome.MissingRow)
        {
            return GridCause.Unexplained;
        }

        if (order.Where((row, at) => LeavesCascadedRow(gridCase, row, order.Take(at))).Any())
        {
            return GridCause.LeavesCascadedRow;
        }

        return order.Where((row, at) => LeavesRing(gridCase, row, order.Take(at))).Any()
            ? GridCause.LeavesRingOfDeletedRows
            : GridCause.Unexplained;
    }

    /// <summary>更新する行が指すのをやめる変更なしの行を、行より前の削除が DB の連鎖で消すか</summary>
    private static bool LeavesCascadedRow(GridCase gridCase, int row, IEnumerable<int> earlier) =>
        gridCase.StatementOf(row) == GridStatement.Update
        && LeftReferences(gridCase.Rows[row])
            .Any(left =>
                gridCase.StatementOf(left) is null
                && DeletionsReaching(gridCase, left).Overlaps(earlier)
            );

    /// <summary>更新する行が指すのをやめる消す行と、保存先で互いを指す（消す行を通して輪になる）別の削除が、行より前にあるか</summary>
    private static bool LeavesRing(GridCase gridCase, int row, IEnumerable<int> earlier) =>
        gridCase.StatementOf(row) == GridStatement.Update
        && LeftReferences(gridCase.Rows[row])
            .Where(gridCase.IsDeleted)
            .Any(left =>
                earlier.Any(other =>
                    other != left
                    && DeletedRowsNamedBy(gridCase, left).Contains(other)
                    && DeletedRowsNamedBy(gridCase, other).Contains(left)
                )
            );

    /// <summary>消す行 <paramref name="row"/> が、保存先で消す行だけを辿って指す行の全部</summary>
    private static HashSet<int> DeletedRowsNamedBy(GridCase gridCase, int row)
    {
        var named = new HashSet<int>();
        var left = new Stack<int>([row]);

        while (left.TryPop(out var at))
        {
            foreach (
                var next in new[] { gridCase.Rows[at].StoredAbove, gridCase.Rows[at].StoredLink }
            )
            {
                if (next >= 0 && gridCase.IsDeleted(next) && named.Add(next))
                {
                    left.Push(next);
                }
            }
        }

        return named;
    }

    /// <summary>行が取る名前の持ち主が文を流さない行で、行より後の削除が DB の連鎖でそれを消すか</summary>
    private static bool TakesNameOfCascadedRow(
        GridCase gridCase,
        int row,
        IEnumerable<int> later
    ) =>
        gridCase.Rows[row].TakenFrom is >= 0 and var owner
        && gridCase.StatementOf(owner) is null
        && DeletionsReaching(gridCase, owner).Overlaps(later);
}

/// <summary>順の総当たりの既知の失敗の一覧</summary>
internal static class GraphSaveOrderGridKnownFailures
{
    /// <summary>全部を流す組（3 行までの全部と、子が 2 つ移る 4 行の組）の範囲</summary>
    public const string AllRows = "all-rows";

    /// <summary>乱数で作る 4 行の組の範囲</summary>
    public const string RandomRows = "random-rows";

    /// <summary>名前を手放す行と、子が離れる消す行が別の 4 行の組の範囲</summary>
    public const string LeavingRows = "leaving-another-row";

    /// <summary>明細どうしの名前の持ち替えを出荷が指す組の範囲</summary>
    public const string HandoverRows = "sibling-handover";

    /// <summary>一覧</summary>
    public static KnownFailureSet Set { get; } =
        new(
            EngineIds.GeneratedRuntime,
            [
                .. new[] { AllRows, RandomRows }.SelectMany(scope =>
                    new[]
                    {
                        Accepted(
                            scope,
                            GraphSaveAcceptedShapes.Finding,
                            GraphSaveAcceptedShapes.Reason,
                            GridCause.TakesNameOfCascadedRow
                        ),
                        Accepted(
                            scope,
                            GraphSaveAcceptedShapes.LeavingFinding,
                            GraphSaveAcceptedShapes.LeavingReason,
                            GridCause.LeavesCascadedRow
                        ),
                        Accepted(
                            scope,
                            GraphSaveAcceptedShapes.RingFinding,
                            GraphSaveAcceptedShapes.RingReason,
                            GridCause.LeavesRingOfDeletedRows
                        ),
                    }
                ),
            ]
        );

    /// <summary>全部を流す組で、項目ごとに当たる組の集まり（<see cref="KnownSpread"/>）</summary>
    public static IReadOnlyDictionary<string, string> AllRowsSpreads { get; } =
        new Dictionary<string, string>
        {
            [GraphSaveAcceptedShapes.Finding] = "156 組 660c5e42ca34a2f1",
            [GraphSaveAcceptedShapes.LeavingFinding] = "2 組 85c6b0c561b1230b",
            [GraphSaveAcceptedShapes.RingFinding] = "4 組 f4bbcacb87f62f49",
        };

    /// <summary>乱数で作る 4 行の組の普段の種で、項目ごとに当たる組の集まり（<see cref="KnownSpread"/>）</summary>
    public static IReadOnlyDictionary<string, string> RandomRowsSpreads { get; } =
        new Dictionary<string, string>
        {
            [GraphSaveAcceptedShapes.Finding] = "14 組 45b6d1554f7b5374",
        };

    private static KnownEntry Accepted(
        string scope,
        string finding,
        string reason,
        GridCause cause
    ) =>
        new(
            finding,
            KnownKind.Accepted,
            null,
            reason,
            scope,
            KnownMatch.Predicate,
            Predicate: failure => ((GridRefusal)failure.Source!).Cause == cause,
            RandomSeeds: scope == RandomRows,
            // 名前を取る形のほかは、4 行のつながり方が決まっていてまれなので、普段の種の数では出ない
            Reproduction: scope == RandomRows && cause != GridCause.TakesNameOfCascadedRow
                ? KnownReproduction.NightlySeeds
                : KnownReproduction.RegularSeeds
        );
}
