using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Runtime;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>計画の順が断られた原因（先に流さなければならない文が、後になった組の種類）</summary>
internal enum GridCause
{
    /// <summary>後回しの行の下の行が、消す行から離れる前に、その行の削除が走る</summary>
    BelowHeldBackLeavesDeleted,

    /// <summary>消す行の名前を取る行（後回しの行）自身が、別の消す行から離れる前に、その行の削除が走る</summary>
    HeldBackLeavesDeleted,

    /// <summary>削除より前に書く行が、後回しにする行の手放す名前を取る</summary>
    EarlyRowTakesHeldBackName,

    /// <summary>消す行を指している別の消す行（グラフで下にいない行）が、後に消される</summary>
    DeletedRowsReferenceEachOther,

    /// <summary>行が、同じ段で後に書く新しい行を参照する</summary>
    ReferenceToLaterNewRow,

    /// <summary>削除より前に書く行が、後回しにする新しい行を参照する</summary>
    ReferenceToHeldBackNewRow,

    /// <summary>行が、DB の連鎖の削除で消える変更なしの行の名前を、その削除より前に取る</summary>
    TakesNameOfCascadedRow,

    /// <summary>名前の付いていない組（新しい原因）</summary>
    Unexplained,
}

/// <summary>断られた順の 1 件（<see cref="EngineFailure.Source"/>）</summary>
/// <param name="Case">組</param>
/// <param name="Rule">外部キーの規則</param>
/// <param name="Causes">原因（断られた順の中で逆になっている組の種類の全部）</param>
internal sealed record GridRefusal(
    GridCase Case,
    GridForeignKeyRule Rule,
    IReadOnlySet<GridCause> Causes
);

/// <summary>断られた順の原因を、組のデータと保存の書いた順だけから決める</summary>
/// <remarks>
/// 段（削除より前・後回し）は グラフ保存の節（<c>docs/code-generation-saving.md</c>）の段の決まりから決め、製品の計画
/// （<see cref="GraphSaveOrder"/> の <c>HeldBack</c>・<c>Deletions</c>）は読まない。
/// </remarks>
internal static class GridCauses
{
    /// <summary>消す行の名前を取る行（後回しにする行）か</summary>
    public static bool TakesDeletedName(GridCase gridCase, int row) =>
        !gridCase.IsDeleted(row)
        && gridCase.Rows[row] is { Name: GridName.Taken, TakenFrom: var owner }
        && gridCase.IsDeleted(owner);

    /// <summary>削除の後に書く行か（後回しにする行か、その下の行）</summary>
    public static bool IsHeldBack(GridCase gridCase, int row) =>
        !gridCase.IsDeleted(row)
        && gridCase.SelfAndAbove(row).Any(at => TakesDeletedName(gridCase, at));

    /// <summary>
    /// 保存が、行を消す行 <paramref name="deleted"/> から離すか（保存先では指していて、書く値では指さない）
    /// </summary>
    public static bool Leaves(GridCase gridCase, int row, int deleted) =>
        gridCase.IsDeleted(deleted)
        && gridCase.StatementOf(row) == GridStatement.Update
        && LeftReferences(gridCase.Rows[row]).Contains(deleted);

    /// <summary>
    /// 行 <paramref name="deleted"/> の削除が先に走ると、離れる途中の行の更新が断られるか、行ごと消えるか
    /// </summary>
    /// <remarks>
    /// CASCADE では、離れる元の行が保存の文を流さない行でも、DB がその行を消す行と一緒に消すことがある。
    /// SET NULL の削除は、離れる行の外部キーを NULL にするだけで、続く更新が書き直す。
    /// </remarks>
    private static bool MustLeaveFirst(
        GridCase gridCase,
        GridForeignKeyRule rule,
        int row,
        int deleted
    ) =>
        rule switch
        {
            GridForeignKeyRule.SetNull => false,
            GridForeignKeyRule.NoAction => Leaves(gridCase, row, deleted),
            _ => gridCase.StatementOf(deleted) == GridStatement.Delete
                && gridCase.StatementOf(row) == GridStatement.Update
                && LeftReferences(gridCase.Rows[row])
                    .Any(left => DeletionsReaching(gridCase, left).Contains(deleted)),
        };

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

    /// <summary>
    /// 後回しの行の下の行（自分は後回しの原因でない）が消す行から離れ、離れる前の削除が保存を断るか行を消す組か
    /// </summary>
    public static bool MovesBelowHeldBack(GridCase gridCase, GridForeignKeyRule rule) =>
        Enumerable
            .Range(0, gridCase.Rows.Count)
            .Any(row =>
                IsHeldBack(gridCase, row)
                && !TakesDeletedName(gridCase, row)
                && Enumerable
                    .Range(0, gridCase.Rows.Count)
                    .Any(deleted => MustLeaveFirst(gridCase, rule, row, deleted))
            );

    /// <summary>順の中で逆になっている組の種類を全部集める（無ければ <see cref="GridCause.Unexplained"/>）</summary>
    public static IReadOnlySet<GridCause> Of(
        GridCase gridCase,
        GridForeignKeyRule rule,
        IReadOnlyList<int> order
    )
    {
        var rows = gridCase.Rows;
        var position = Enumerable.Repeat(-1, rows.Count).ToArray();

        for (var index = 0; index < order.Count; index++)
        {
            position[order[index]] = index;
        }

        var causes = new HashSet<GridCause>();

        for (var first = 0; first < rows.Count; first++)
        {
            for (var second = 0; second < rows.Count; second++)
            {
                // first は second より先でなければならないのに、後に流れている
                if (position[second] >= 0 && position[first] > position[second])
                {
                    Collect(first, second);
                }
            }
        }

        if (rule == GridForeignKeyRule.Cascade)
        {
            CollectCascaded();
        }

        if (causes.Count == 0)
        {
            causes.Add(GridCause.Unexplained);
        }

        return causes;

        void Collect(int first, int second)
        {
            var isStored = rows[first].StoredAbove == second || rows[first].StoredLink == second;

            if (gridCase.IsDeleted(second))
            {
                if (gridCase.IsDeleted(first) && isStored && rule == GridForeignKeyRule.NoAction)
                {
                    // 消す行の下の行は子から順に消える（docs のグラフ保存の節）ので、グラフの上の行が先に消えた順は別の原因
                    causes.Add(
                        gridCase.SelfAndAbove(first).Contains(second)
                            ? GridCause.Unexplained
                            : GridCause.DeletedRowsReferenceEachOther
                    );
                }

                if (MustLeaveFirst(gridCase, rule, first, second))
                {
                    causes.Add(
                        TakesDeletedName(gridCase, first) ? GridCause.HeldBackLeavesDeleted
                        : IsHeldBack(gridCase, first) ? GridCause.BelowHeldBackLeavesDeleted
                        : GridCause.Unexplained
                    );
                }

                return;
            }

            if (rows[second].TakenFrom == first)
            {
                causes.Add(
                    IsHeldBack(gridCase, first) && !IsHeldBack(gridCase, second)
                        ? GridCause.EarlyRowTakesHeldBackName
                        : GridCause.Unexplained
                );
            }

            if (gridCase.StatementOf(first) != GridStatement.Insert)
            {
                return;
            }

            if (rows[second].Above == first)
            {
                causes.Add(GridCause.Unexplained);
            }

            if (rows[second].Link == first)
            {
                causes.Add(
                    IsHeldBack(gridCase, first) && !IsHeldBack(gridCase, second)
                        ? GridCause.ReferenceToHeldBackNewRow
                        : GridCause.ReferenceToLaterNewRow
                );
            }
        }

        // 保存が文を流さない行（変更なし）が、保存先の外部キーを辿って消す行に着くなら、DB がその行も消す
        void CollectCascaded()
        {
            for (var taker = 0; taker < rows.Count; taker++)
            {
                var owner = rows[taker].TakenFrom;

                if (
                    owner >= 0
                    && position[taker] >= 0
                    && gridCase.StatementOf(owner) is null
                    && DeletionsReaching(gridCase, owner)
                        .Any(row => position[row] > position[taker])
                )
                {
                    causes.Add(GridCause.TakesNameOfCascadedRow);
                }
            }
        }
    }
}

/// <summary>順の総当たりの既知の失敗の一覧</summary>
internal static class GraphSaveOrderGridKnownFailures
{
    /// <summary>全部を流す組（3 行までの全部と、子が 2 つ移る 4 行の組）の範囲</summary>
    public const string AllRows = "all-rows";

    /// <summary>乱数で作る 4 行の組の範囲</summary>
    public const string RandomRows = "random-rows";

    /// <summary>直す区切り</summary>
    private const string FixSlice = "round2-fixes";

    /// <summary>
    /// 受け入れた形：削除より前に書く行が、後回しにする行の手放す名前を取る。ほかの原因が混ざった組には当たらない
    /// </summary>
    private const string AcceptedReason =
        "docs/code-generation-saving.ja.md のグラフ保存の節の制限：削除より前に書く行は削除の後ろへ移さないので、削除の後まで後回しにする行の値は取れない。QuickER 版 Repository はその保存を断る";

    /// <summary>一覧</summary>
    public static KnownFailureSet Set { get; } =
        new(
            EngineIds.GeneratedRuntime,
            [.. new[] { false, true }.SelectMany(random => Entries(random))]
        );

    /// <summary>全部を流す組で、項目ごとに当たる組の集まり（<see cref="KnownSpread"/>）</summary>
    public static IReadOnlyDictionary<string, string> AllRowsSpreads { get; } =
        new Dictionary<string, string>
        {
            ["R2EN1"] = "2512 組 644bb40873fe466e",
            ["GS2-1（後回しの行自身が離れる）"] = "7908 組 799428b79a21d361",
            ["GS2-2（後回しの新しい行への参照）"] = "792 組 25d8050ca3b3c98c",
            ["GS2-3（消す行どうしの参照）"] = "34910 組 664f51d3326d237a",
            ["GS2-4（後に書く新しい行への参照）"] = "4014 組 1d9a3e5e5824aa9f",
            ["GS2-5（連鎖で消える行の名前）"] = "156 組 660c5e42ca34a2f1",
            ["Q5"] = "13896 組 37c0807e6cf6da8f",
        };

    /// <summary>乱数で作る 4 行の組の普段の種で、項目ごとに当たる組の集まり（<see cref="KnownSpread"/>）</summary>
    public static IReadOnlyDictionary<string, string> RandomRowsSpreads { get; } =
        new Dictionary<string, string>
        {
            ["R2EN1"] = "16 組 faa4263e0533b22b",
            ["GS2-1（後回しの行自身が離れる）"] = "67 組 b8ef6fa17adab17c",
            ["GS2-2（後回しの新しい行への参照）"] = "49 組 6d0d115e19a61221",
            ["GS2-3（消す行どうしの参照）"] = "359 組 7a11bdaaef7247b0",
            ["GS2-4（後に書く新しい行への参照）"] = "82 組 84f015e2c572dcfc",
            ["GS2-5（連鎖で消える行の名前）"] = "14 組 c41f14e99d416822",
            ["Q5"] = "125 組 cbbd9e40cf5a1b75",
        };

    private static IEnumerable<KnownEntry> Entries(bool random)
    {
        yield return Pending("R2EN1", GridCause.BelowHeldBackLeavesDeleted);
        yield return Pending("GS2-1（後回しの行自身が離れる）", GridCause.HeldBackLeavesDeleted);
        yield return Pending(
            "GS2-2（後回しの新しい行への参照）",
            GridCause.ReferenceToHeldBackNewRow
        );
        yield return Pending(
            "GS2-3（消す行どうしの参照）",
            GridCause.DeletedRowsReferenceEachOther
        );
        yield return Pending("GS2-4（後に書く新しい行への参照）", GridCause.ReferenceToLaterNewRow);
        yield return Pending("GS2-5（連鎖で消える行の名前）", GridCause.TakesNameOfCascadedRow);
        yield return new KnownEntry(
            "Q5",
            KnownKind.Accepted,
            null,
            AcceptedReason,
            random ? RandomRows : AllRows,
            KnownMatch.Predicate,
            Predicate: failure =>
                CausesOf(failure).SetEquals([GridCause.EarlyRowTakesHeldBackName]),
            RandomSeeds: random
        );

        KnownEntry Pending(string finding, GridCause cause) =>
            new(
                finding,
                KnownKind.Pending,
                FixSlice,
                null,
                random ? RandomRows : AllRows,
                KnownMatch.Predicate,
                Predicate: failure =>
                    CausesOf(failure) is var causes
                    && causes.Contains(cause)
                    && !causes.Contains(GridCause.Unexplained),
                RandomSeeds: random
            );
    }

    private static IReadOnlySet<GridCause> CausesOf(EngineFailure failure) =>
        ((GridRefusal)failure.Source!).Causes;
}
